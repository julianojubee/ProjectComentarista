using System.Globalization;
using ControleFutebolWeb.Data;
using ControleFutebolWeb.Models;
using Microsoft.EntityFrameworkCore;
using ControleFutebolWeb.Models.ViewModels;

namespace ControleFutebolWeb.Services
{
    /// <summary>
    /// Monta /Jogadores/EstatisticasAvancadas com a api-football, no lugar do FotMob.
    ///
    /// Motivo: em dez/2026 o FotMob passou a responder 401 a toda chamada da API
    /// interna dele (voltou a exigir chamada assinada), e a decisão registrada em
    /// FotMobService é não contornar isso. A api-football é a fonte licenciada do
    /// projeto e já tem o jogador pelo IdApi, sem vínculo manual nenhum.
    ///
    /// Preenche o MESMO view model do FotMob, para a tela não ter duas versões. O que
    /// a api-football não publica fica vazio e a view omite o bloco: percentis (logo,
    /// o radar), lista de jogos, lesão, valor de mercado. A nota (rating) fica de fora
    /// pelo mesmo motivo de sempre: é opinião de terceiro, não fato do jogo.
    ///
    /// Custo: 1 chamada de temporadas + 1 por temporada lida (no máximo
    /// <see cref="MaxTemporadas"/>) + 1 de títulos. Tudo em cache — temporada já
    /// encerrada fica uma semana, porque não muda mais.
    /// </summary>
    public class ApiFootballPerfilService
    {
        /// <summary>Teto de temporadas lidas por jogador (cada uma é uma chamada).</summary>
        public const int MaxTemporadas = 10;

        private readonly ApiFootballService _api;
        private readonly FutebolContext _context;
        private readonly ILogger<ApiFootballPerfilService> _logger;

        public ApiFootballPerfilService(ApiFootballService api, FutebolContext context, ILogger<ApiFootballPerfilService> logger)
        {
            _api = api;
            _context = context;
            _logger = logger;
        }

        /// <param name="competicaoId">"{liga}-{temporada}-{time}", como sai em CompeticaoTemporada.Id.</param>
        public async Task<EstatisticasAvancadasViewModel> MontarAsync(
            long idApi, string? competicaoId, CancellationToken ct)
        {
            // Dado de terceiro com formato pouco confiável: qualquer surpresa vira aviso
            // na tela, nunca a página de erro.
            try
            {
                return await MontarInternoAsync(idApi, competicaoId, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                _logger.LogError(ex, "[api-football] Erro inesperado nas estatísticas avançadas do jogador {IdApi}.", idApi);
                return new EstatisticasAvancadasViewModel
                {
                    Fonte = EstatisticasAvancadasViewModel.FonteApiFootball,
                    Erro = "Não foi possível montar as estatísticas deste jogador agora.",
                };
            }
        }

        private async Task<EstatisticasAvancadasViewModel> MontarInternoAsync(
            long idApi, string? competicaoId, CancellationToken ct)
        {
            var vm = new EstatisticasAvancadasViewModel { Fonte = EstatisticasAvancadasViewModel.FonteApiFootball };

            // (temporada, estatística) de todas as temporadas lidas
            var linhas = new List<(int Season, AfPlayerSeasonStats S)>();
            string? nacionalidade = null;
            int totalTemporadas;

            try
            {
                var temporadas = (await _api.BuscarTemporadasJogadorAsync(idApi, ct))
                    .Distinct().OrderByDescending(s => s).ToList();
                totalTemporadas = temporadas.Count;

                var anoAtual = DateTime.UtcNow.Year;
                foreach (var season in temporadas.Take(MaxTemporadas))
                {
                    // Temporada corrente (ou a europeia que começou ano passado) ainda
                    // muda a cada rodada; as outras estão fechadas.
                    var validade = season >= anoAtual - 1 ? TimeSpan.FromHours(6) : TimeSpan.FromDays(7);
                    var entry = await _api.BuscarJogadorTemporadaAsync(idApi, season, validade, ct);
                    if (entry == null) continue;
                    nacionalidade ??= entry.Player?.Nationality;
                    vm.NomeNoFotMob ??= entry.Player?.Name;
                    foreach (var s in entry.Statistics ?? new())
                        if (s != null) linhas.Add((season, Normalizar(s)));
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException
                                       && !ct.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "[api-football] Falha ao montar estatísticas avançadas do jogador {IdApi}.", idApi);
                vm.Erro = "A api-football não respondeu os dados deste jogador agora. Tente de novo em alguns minutos.";
                return vm;
            }

            // Linha sem jogo nenhum é inscrição em competição que ele não disputou.
            linhas = linhas.Where(l => (l.S.Games.Appearences ?? 0) > 0 || (l.S.Games.Minutes ?? 0) > 0).ToList();

            if (linhas.Count == 0)
            {
                vm.Erro = "A api-football não tem estatísticas deste jogador.";
                return vm;
            }

            bool EhSelecao(AfPlayerSeasonStats s) =>
                !string.IsNullOrWhiteSpace(nacionalidade) &&
                (s.Team.Name.Equals(nacionalidade, StringComparison.OrdinalIgnoreCase) ||
                 s.Team.Name.StartsWith(nacionalidade + " U", StringComparison.OrdinalIgnoreCase));

            MontarTemporadas(vm, linhas, EhSelecao);
            MontarCarreira(vm, linhas, EhSelecao);

            if (totalTemporadas > MaxTemporadas)
                vm.NotaCarreira = $"Últimas {MaxTemporadas} temporadas registradas na api-football " +
                                  $"(ela tem {totalTemporadas}).";

            // Competição em exibição: a pedida, senão a de mais minutos na temporada mais recente.
            var escolhida = linhas.FirstOrDefault(l => IdCompeticao(l.Season, l.S) == competicaoId);
            if (escolhida.S == null)
            {
                var recente = linhas.Max(l => l.Season);
                escolhida = linhas.Where(l => l.Season == recente)
                    .OrderByDescending(l => l.S.Games.Minutes ?? 0).First();
            }
            vm.CompeticaoSelecionada = IdCompeticao(escolhida.Season, escolhida.S);
            vm.TemporadaSelecionada = escolhida.Season.ToString(CultureInfo.InvariantCulture);
            vm.Grupos = MontarGrupos(escolhida.S);

            // Percentis (e com eles o radar): a api-football não os publica, então
            // são calculados contra os jogadores da mesma competição na NOSSA base.
            try
            {
                await PreencherPercentisAsync(vm, escolhida.Season, escolhida.S, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                // Sem percentil a tela continua: só perde barras e radar.
                _logger.LogWarning(ex, "[api-football] Falha ao calcular percentis do jogador {IdApi}.", idApi);
            }

            // Posição principal: a da linha com mais minutos na carreira lida.
            vm.PosicaoPrincipal = TraduzirPosicao(linhas
                .OrderByDescending(l => l.S.Games.Minutes ?? 0)
                .Select(l => l.S.Games.Position)
                .FirstOrDefault(p => !string.IsNullOrWhiteSpace(p)));

            try
            {
                vm.Titulos = MontarTitulos(await _api.BuscarTrofeusJogadorAsync(idApi, ct));
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException
                                       && !ct.IsCancellationRequested)
            {
                // Títulos são o menos importante da tela: sem eles, o resto continua.
                _logger.LogInformation(ex, "[api-football] Sem títulos do jogador {IdApi}.", idApi);
            }

            return vm;
        }

        /// <summary>
        /// A api-football manda null onde o DTO espera objeto ou texto ("name": null,
        /// "team": null, blocos inteiros nulos) — o default do DTO não sobrevive a um
        /// null explícito no JSON. Deixa tudo preenchido para o resto não checar null.
        /// </summary>
        private static AfPlayerSeasonStats Normalizar(AfPlayerSeasonStats s)
        {
            s.Team ??= new();
            s.Team.Name ??= "";
            s.League ??= new();
            s.League.Name ??= "";
            s.Games ??= new();
            s.Goals ??= new();
            s.Passes ??= new();
            s.Shots ??= new();
            s.Tackles ??= new();
            s.Dribbles ??= new();
            s.Cards ??= new();
            s.Substitutes ??= new();
            s.Duels ??= new();
            s.Fouls ??= new();
            s.Penalty ??= new();
            return s;
        }

        internal static string IdCompeticao(int season, AfPlayerSeasonStats s) =>
            $"{s.League.Id}-{season}-{s.Team.Id}";

        private static string NomeCompeticao(AfPlayerSeasonStats s) =>
            string.IsNullOrWhiteSpace(s.League.Name) ? "Competição" : s.League.Name;

        private static void MontarTemporadas(EstatisticasAvancadasViewModel vm,
            List<(int Season, AfPlayerSeasonStats S)> linhas, Func<AfPlayerSeasonStats, bool> ehSelecao)
        {
            foreach (var porAno in linhas.GroupBy(l => l.Season).OrderByDescending(g => g.Key))
            {
                var nome = porAno.Key.ToString(CultureInfo.InvariantCulture);
                var porTime = porAno.GroupBy(l => l.S.Team.Id).ToList();

                vm.Temporadas.Add(new TemporadaAgrupada
                {
                    Nome = nome,
                    Competicoes = porAno
                        .OrderByDescending(l => l.S.Games.Minutes ?? 0)
                        .Select(l => new CompeticaoTemporada
                        {
                            Id = IdCompeticao(l.Season, l.S),
                            // Dois clubes na mesma liga no mesmo ano: o nome do time desfaz a dúvida.
                            Nome = porTime.Count > 1 ? $"{NomeCompeticao(l.S)} ({l.S.Team.Name})" : NomeCompeticao(l.S),
                            TemDadosDetalhados = (l.S.Games.Minutes ?? 0) > 0,
                        })
                        .ToList(),
                });

                foreach (var time in porTime)
                {
                    vm.TemporadasCarreira.Add(new TemporadaCarreira
                    {
                        Nome = nome,
                        Time = time.First().S.Team.Name,
                        Selecao = ehSelecao(time.First().S),
                        Jogos = time.Sum(l => l.S.Games.Appearences ?? 0),
                        Gols = time.Sum(l => l.S.Goals.Total ?? 0),
                        Assistencias = time.Sum(l => l.S.Goals.Assists ?? 0),
                        Competicoes = time.Select(l => new CompeticaoNaTemporada
                        {
                            Nome = NomeCompeticao(l.S),
                            Jogos = l.S.Games.Appearences ?? 0,
                            Gols = l.S.Goals.Total ?? 0,
                            Assistencias = l.S.Goals.Assists ?? 0,
                        }).ToList(),
                    });
                }
            }
        }

        private static void MontarCarreira(EstatisticasAvancadasViewModel vm,
            List<(int Season, AfPlayerSeasonStats S)> linhas, Func<AfPlayerSeasonStats, bool> ehSelecao)
        {
            var recente = linhas.Max(l => l.Season);
            var timesAtuais = linhas.Where(l => l.Season == recente).Select(l => l.S.Team.Id).ToHashSet();

            vm.Carreira = linhas
                .GroupBy(l => l.S.Team.Id)
                .Select(g =>
                {
                    var de = g.Min(l => l.Season);
                    var ate = g.Max(l => l.Season);
                    var s = g.First().S;
                    return new
                    {
                        Ate = ate,
                        P = new PassagemFotMob
                        {
                            Categoria = ehSelecao(s) ? "Seleção" : "Clube",
                            Time = s.Team.Name,
                            EscudoUrl = s.Team.Logo,
                            Periodo = de == ate ? $"{de}" : $"{de} – {ate}",
                            Jogos = g.Sum(l => l.S.Games.Appearences ?? 0).ToString(CultureInfo.InvariantCulture),
                            Gols = g.Sum(l => l.S.Goals.Total ?? 0).ToString(CultureInfo.InvariantCulture),
                            Assistencias = g.Sum(l => l.S.Goals.Assists ?? 0).ToString(CultureInfo.InvariantCulture),
                            Atual = timesAtuais.Contains(g.Key),
                        },
                    };
                })
                .OrderByDescending(x => x.Ate)
                .Select(x => x.P)
                .ToList();
        }

        private static List<GrupoMetricasFotMob> MontarGrupos(AfPlayerSeasonStats s)
        {
            var minutos = s.Games.Minutes ?? 0;
            var goleiro = string.Equals(s.Games.Position, "Goalkeeper", StringComparison.OrdinalIgnoreCase);

            // Média por 90 só com pelo menos um jogo inteiro: abaixo disso ela infla.
            double? P90(int? v) => v is int n && minutos >= 90 ? Math.Round(n * 90.0 / minutos, 2) : null;

            static string Pct(int a, int b) =>
                (100.0 * a / b).ToString("0.#", CultureInfo.GetCultureInfo("pt-BR"));

            var grupos = new List<GrupoMetricasFotMob>();
            void Grupo(string nome, params MetricaFotMob?[] metricas)
            {
                var m = metricas.Where(x => x != null).Cast<MetricaFotMob>().ToList();
                if (m.Count > 0) grupos.Add(new GrupoMetricasFotMob { Nome = nome, Metricas = m });
            }
            MetricaFotMob? Total(string nome, int? v, bool menosEhMelhor = false, bool por90 = true) =>
                v is int n ? new MetricaFotMob
                {
                    Nome = nome,
                    Valor = n.ToString(CultureInfo.InvariantCulture),
                    Por90 = por90 ? P90(n) : null,
                    MenosEhMelhor = menosEhMelhor,
                } : null;
            MetricaFotMob? Taxa(string nome, int? parte, int? todo) =>
                parte is int a && todo is int b && b > 0
                    ? new MetricaFotMob { Nome = nome, Valor = Pct(a, b), EhPercentual = true }
                    : null;

            Grupo("Participação",
                Total("Jogos", s.Games.Appearences, por90: false),
                Total("Como titular", s.Games.Lineups, por90: false),
                Total("Minutos", s.Games.Minutes, por90: false),
                Total("Entrou do banco", s.Substitutes.In, por90: false),
                Total("Substituído", s.Substitutes.Out, por90: false));

            if (goleiro)
            {
                Grupo("Goleiro",
                    Total("Defesas", s.Goals.Saves),
                    Total("Gols sofridos", s.Goals.Conceded, menosEhMelhor: true),
                    Taxa("Aproveitamento em defesas", s.Goals.Saves, (s.Goals.Saves ?? 0) + (s.Goals.Conceded ?? 0)),
                    Total("Pênaltis defendidos", s.Penalty.Saved, por90: false));
            }

            // Goleiro: ataque e drible são uma fila de zeros que só empurra o que importa.
            if (!goleiro)
            Grupo("Ataque",
                Total("Gols", s.Goals.Total),
                Total("Assistências", s.Goals.Assists),
                Total("Finalizações", s.Shots.Total),
                Total("Finalizações no gol", s.Shots.On),
                Taxa("Precisão das finalizações", s.Shots.On, s.Shots.Total),
                Total("Pênaltis convertidos", s.Penalty.Scored, por90: false),
                Total("Pênaltis perdidos", s.Penalty.Missed, menosEhMelhor: true, por90: false),
                Total("Pênaltis sofridos", s.Penalty.Won, por90: false));

            // passes.accuracy da api-football NÃO é porcentagem confiável (vem como média
            // de passes certos por jogo em boa parte das ligas) — fica de fora.
            Grupo("Passe",
                Total("Passes", s.Passes.Total),
                Total("Chances criadas", s.Passes.Key));

            if (!goleiro)
            Grupo("Drible",
                Total("Dribles tentados", s.Dribbles.Attempts),
                Total("Dribles certos", s.Dribbles.Success),
                Taxa("Sucesso em dribles", s.Dribbles.Success, s.Dribbles.Attempts),
                Total("Faltas sofridas", s.Fouls.Drawn));

            Grupo("Defesa",
                Total("Desarmes", s.Tackles.Total),
                Total("Interceptações", s.Tackles.Interceptions),
                Total("Finalizações bloqueadas", s.Tackles.Blocks),
                Total("Duelos", s.Duels.Total),
                Total("Duelos vencidos", s.Duels.Won),
                Taxa("Aproveitamento em duelos", s.Duels.Won, s.Duels.Total));

            Grupo("Disciplina",
                Total("Faltas cometidas", s.Fouls.Committed, menosEhMelhor: true),
                Total("Cartões amarelos", s.Cards.Yellow, menosEhMelhor: true, por90: false),
                Total("Vermelhos (2º amarelo)", s.Cards.Yellowred, menosEhMelhor: true, por90: false),
                Total("Cartões vermelhos", s.Cards.Red, menosEhMelhor: true, por90: false),
                Total("Pênaltis cometidos", s.Penalty.Committed, menosEhMelhor: true, por90: false));

            return grupos;
        }

        // ── Percentis contra a nossa base ─────────────────────────────────────

        /// <summary>Minutos mínimos para um jogador entrar na comparação.</summary>
        public const int MinutosMinimosComparacao = 450;

        /// <summary>Abaixo disso a comparação não diz nada e as barras ficam de fora.</summary>
        public const int MinimoComparados = 15;

        /// <summary>Somatório de um jogador numa competição/temporada, montado da nossa base.</summary>
        private sealed class Acumulado
        {
            public int Minutos, Gols, Assist, Finalizacoes, NoGol, Passes, Chaves, Desarmes, Intercept,
                Bloqueios, Duelos, DuelosV, DribT, DribC, FaltasS, FaltasC, Amarelos, Vermelhos,
                Defesas, Sofridos, PenDef, PenConv, PenPerd;
        }

        /// <summary>
        /// Preenche MetricaFotMob.Percentil comparando o jogador com quem jogou a mesma
        /// competição na mesma temporada, a partir de EstatisticasJogador. Só entram
        /// linhas da própria api-football (mesma fonte dos números da tela: ESPN e
        /// FotMob não publicam os mesmos campos, e os zeros deles derrubariam a régua),
        /// quem passou de <see cref="MinutosMinimosComparacao"/> minutos, e goleiro só
        /// contra goleiro.
        ///
        /// Competição que ninguém importou para o site fica sem percentil — e sem radar.
        /// </summary>
        private async Task PreencherPercentisAsync(
            EstatisticasAvancadasViewModel vm, int season, AfPlayerSeasonStats s, CancellationToken ct)
        {
            if (s.League.Id <= 0) return;

            var porJogador = await _context.EstatisticasJogador
                .AsNoTracking()
                .Where(e => e.Fonte == FonteEstatistica.ApiFootball
                            && e.Jogo.Temporada == season
                            && e.Jogo.Competicao != null && e.Jogo.Competicao.IdApi == s.League.Id)
                .GroupBy(e => new { e.JogadorId, e.Jogador.Posicao })
                .Select(g => new
                {
                    g.Key.Posicao,
                    A = new Acumulado
                    {
                        Minutos = g.Sum(e => e.Minutos ?? 0),
                        Gols = g.Sum(e => e.Gols),
                        Assist = g.Sum(e => e.Assistencias),
                        Finalizacoes = g.Sum(e => e.FinalizacoesTotal),
                        NoGol = g.Sum(e => e.FinalizacoesNoGol),
                        Passes = g.Sum(e => e.PassesTotal),
                        Chaves = g.Sum(e => e.PassesChave),
                        Desarmes = g.Sum(e => e.Desarmes),
                        Intercept = g.Sum(e => e.Interceptacoes),
                        Bloqueios = g.Sum(e => e.Bloqueios),
                        Duelos = g.Sum(e => e.DuelosTotal),
                        DuelosV = g.Sum(e => e.DuelosVencidos),
                        DribT = g.Sum(e => e.DriblesTentados),
                        DribC = g.Sum(e => e.DriblesCertos),
                        FaltasS = g.Sum(e => e.FaltasSofridas),
                        FaltasC = g.Sum(e => e.FaltasCometidas),
                        Amarelos = g.Sum(e => e.CartoesAmarelos),
                        Vermelhos = g.Sum(e => e.CartoesVermelhos),
                        Defesas = g.Sum(e => e.Defesas),
                        Sofridos = g.Sum(e => e.GolsSofridos),
                        PenDef = g.Sum(e => e.PenaltiDefendido),
                        PenConv = g.Sum(e => e.PenaltiConvertido),
                        PenPerd = g.Sum(e => e.PenaltiPerdido),
                    },
                })
                .ToListAsync(ct);

            var goleiro = string.Equals(s.Games.Position, "Goalkeeper", StringComparison.OrdinalIgnoreCase);
            var pares = porJogador
                .Where(x => x.A.Minutos >= MinutosMinimosComparacao)
                .Where(x => (ControleFutebolWeb.Helpers.PosicaoJogadorHelper.Sigla(x.Posicao) == "GOL") == goleiro)
                .Select(x => x.A)
                .ToList();

            if (pares.Count < MinimoComparados) return;

            // Valor do jogador = o que a tela mostra (api-football); régua = os pares.
            double? P90(int? v) => v is int n && (s.Games.Minutes ?? 0) >= 90 ? n * 90.0 / s.Games.Minutes!.Value : null;
            static double? Taxa(int? a, int? b, int minDen) => a is int x && b is int y && y >= minDen ? 100.0 * x / y : null;

            var reguas = new Dictionary<string, (double? Valor, Func<Acumulado, double?> Par)>
            {
                ["Gols"] = (P90(s.Goals.Total), a => a.Gols * 90.0 / a.Minutos),
                ["Assistências"] = (P90(s.Goals.Assists), a => a.Assist * 90.0 / a.Minutos),
                ["Finalizações"] = (P90(s.Shots.Total), a => a.Finalizacoes * 90.0 / a.Minutos),
                ["Finalizações no gol"] = (P90(s.Shots.On), a => a.NoGol * 90.0 / a.Minutos),
                ["Precisão das finalizações"] = (Taxa(s.Shots.On, s.Shots.Total, 5), a => Taxa(a.NoGol, a.Finalizacoes, 5)),
                ["Passes"] = (P90(s.Passes.Total), a => a.Passes * 90.0 / a.Minutos),
                ["Chances criadas"] = (P90(s.Passes.Key), a => a.Chaves * 90.0 / a.Minutos),
                ["Dribles tentados"] = (P90(s.Dribbles.Attempts), a => a.DribT * 90.0 / a.Minutos),
                ["Dribles certos"] = (P90(s.Dribbles.Success), a => a.DribC * 90.0 / a.Minutos),
                ["Sucesso em dribles"] = (Taxa(s.Dribbles.Success, s.Dribbles.Attempts, 5), a => Taxa(a.DribC, a.DribT, 5)),
                ["Faltas sofridas"] = (P90(s.Fouls.Drawn), a => a.FaltasS * 90.0 / a.Minutos),
                ["Desarmes"] = (P90(s.Tackles.Total), a => a.Desarmes * 90.0 / a.Minutos),
                ["Interceptações"] = (P90(s.Tackles.Interceptions), a => a.Intercept * 90.0 / a.Minutos),
                ["Finalizações bloqueadas"] = (P90(s.Tackles.Blocks), a => a.Bloqueios * 90.0 / a.Minutos),
                ["Duelos"] = (P90(s.Duels.Total), a => a.Duelos * 90.0 / a.Minutos),
                ["Duelos vencidos"] = (P90(s.Duels.Won), a => a.DuelosV * 90.0 / a.Minutos),
                ["Aproveitamento em duelos"] = (Taxa(s.Duels.Won, s.Duels.Total, 10), a => Taxa(a.DuelosV, a.Duelos, 10)),
                ["Faltas cometidas"] = (P90(s.Fouls.Committed), a => a.FaltasC * 90.0 / a.Minutos),
                ["Cartões amarelos"] = (P90(s.Cards.Yellow), a => a.Amarelos * 90.0 / a.Minutos),
                ["Cartões vermelhos"] = (P90(s.Cards.Red), a => a.Vermelhos * 90.0 / a.Minutos),
                ["Defesas"] = (P90(s.Goals.Saves), a => a.Defesas * 90.0 / a.Minutos),
                ["Gols sofridos"] = (P90(s.Goals.Conceded), a => a.Sofridos * 90.0 / a.Minutos),
                ["Aproveitamento em defesas"] = (Taxa(s.Goals.Saves, (s.Goals.Saves ?? 0) + (s.Goals.Conceded ?? 0), 10),
                                                 a => Taxa(a.Defesas, a.Defesas + a.Sofridos, 10)),
                ["Pênaltis defendidos"] = (P90(s.Penalty.Saved), a => a.PenDef * 90.0 / a.Minutos),
            };

            foreach (var m in vm.Grupos.SelectMany(g => g.Metricas))
            {
                if (!reguas.TryGetValue(m.Nome, out var r) || r.Valor is not double valor) continue;
                var regua = pares.Select(r.Par).Where(v => v.HasValue).Select(v => v!.Value).ToList();
                if (regua.Count < MinimoComparados) continue;

                // Percentil "melhor que X%": abaixo conta inteiro, empate conta meio.
                double abaixo = regua.Count(v => v < valor - 1e-9);
                double empate = regua.Count(v => Math.Abs(v - valor) <= 1e-9);
                var pc = 100.0 * (abaixo + empate / 2) / regua.Count;
                m.Percentil = Math.Round(m.MenosEhMelhor ? 100 - pc : pc, 1);
            }

            vm.ComparadosPercentil = pares.Count;
        }

        private static List<TituloFotMob> MontarTitulos(List<AfTrophy> trofeus)
        {
            var titulos = new List<TituloFotMob>();
            foreach (var g in trofeus
                .Where(t => t != null && !string.IsNullOrWhiteSpace(t.League)
                            && string.Equals(t.Place, "Winner", StringComparison.OrdinalIgnoreCase))
                .GroupBy(t => (t.League, t.Country)))
            {
                // A fonte repete o mesmo título (mesma temporada) em mais de uma linha:
                // a quantidade é a de temporadas distintas, a mesma lista que a tela mostra.
                var anos = g.Select(t => t.Season?.Trim() ?? "")
                    .Where(x => x.Length > 0)
                    .Distinct()
                    .OrderByDescending(x => x, StringComparer.Ordinal)
                    .ToList();

                titulos.Add(new TituloFotMob
                {
                    Competicao = g.Key.League,
                    // A api-football não diz por qual time; o país da competição ajuda a situar.
                    Time = g.Key.Country switch
                    {
                        "World" => "Mundial",
                        "South America" => "América do Sul",
                        "Europe" => "Europa",
                        "Asia" => "Ásia",
                        "Africa" => "África",
                        _ => g.Key.Country ?? "",
                    },
                    Quantidade = anos.Count > 0 ? anos.Count : g.Count(),
                    Temporadas = string.Join(", ", anos),
                });
            }
            return titulos;
        }

        private static string? TraduzirPosicao(string? p) => p?.ToLowerInvariant() switch
        {
            null or "" => null,
            "goalkeeper" => "Goleiro",
            "defender" => "Defensor",
            "midfielder" => "Meio-campista",
            "attacker" => "Atacante",
            _ => p,
        };
    }
}
