using System.Globalization;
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
        private readonly ILogger<ApiFootballPerfilService> _logger;

        public ApiFootballPerfilService(ApiFootballService api, ILogger<ApiFootballPerfilService> logger)
        {
            _api = api;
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
                Total("Passes decisivos", s.Passes.Key));

            if (!goleiro)
            Grupo("Drible",
                Total("Dribles tentados", s.Dribbles.Attempts),
                Total("Dribles certos", s.Dribbles.Success),
                Taxa("Sucesso em dribles", s.Dribbles.Success, s.Dribbles.Attempts),
                Total("Faltas sofridas", s.Fouls.Drawn));

            Grupo("Defesa",
                Total("Desarmes", s.Tackles.Total),
                Total("Interceptações", s.Tackles.Interceptions),
                Total("Bloqueios", s.Tackles.Blocks),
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
