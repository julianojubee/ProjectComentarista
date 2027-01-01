using ControleFutebolWeb.Data;
using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Models;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace ControleFutebolWeb.Services
{
    /// <summary>
    /// Monta os painéis de contexto de uma partida (pré-jogo e pós-jogo) no
    /// formato consumido pelo JS (wwwroot/js/painel-jogo.js).
    ///
    /// Vive fora do controller porque dois caminhos diferentes montam os mesmos
    /// dados: a tela logada (/Jogos/Analisar, via JogosPreJogoController) e a
    /// página pública somente-leitura (/analise/{token}, via
    /// AnalisePublicaController). O usuário dono da análise entra por parâmetro
    /// — no caminho público ele vem do token, não de HttpContext.User.
    ///
    /// As URLs de imagem passam por um delegate (<c>imagemUrl</c>) porque só o
    /// controller sabe gerar link para o MediaProxy.
    /// </summary>
    public class PainelJogoService
    {
        private readonly FutebolContext _context;

        public PainelJogoService(FutebolContext context)
        {
            _context = context;
        }

        /// <summary>
        /// Resumo pós-jogo: placar, notas dos jogadores, escalação inicial em
        /// campo, observações e estatísticas. Devolve null quando o jogo não
        /// existe (o controller traduz para 404).
        ///
        /// <paramref name="registrarCuriosidades"/>: grava as curiosidades do jogo
        /// como anotação no perfil dos jogadores/clubes do usuário. Só a tela logada
        /// liga — a página pública é de quem assiste, não do dono da análise.
        /// </summary>
        public async Task<object?> PosJogoAsync(int jogoId, string? usuarioId, Func<string, string?> imagemUrl, bool registrarCuriosidades = false)
        {
            var id = jogoId;

            var jogo = await _context.Jogos
                .Include(j => j.TimeCasa)
                .Include(j => j.TimeVisitante)
                .Include(j => j.Competicao)
                .FirstOrDefaultAsync(j => j.Id == id);

            if (jogo == null) return null;

            // ── Notas dos jogadores (do usuário dono da análise) ───────────────
            // Nota "oficial" do jogador é sempre a calculada nos rankings (base fixa +
            // ações), nunca a manual. Quando o usuário nunca abriu a avaliação desse
            // jogador nessa partida (não existe linha em Notas), o ranking em
            // JogadoresController ainda mostra uma "nota automática" calculada em cima
            // das estatísticas importadas (EstatisticaJogador) — reproduz o mesmo
            // fallback aqui, senão jogadores só com estatística importada (ex.: Harry
            // Kane num jogo nunca avaliado manualmente) ficam sem nota no pós-jogo.
            var criteriosCompartilhados = await _context.CriteriosNota.Where(c => c.UsuarioId == null).ToListAsync();
            var criteriosUsuario = await _context.CriteriosNota.Where(c => c.UsuarioId == usuarioId).ToListAsync();
            var criteriosBanco = CriteriosNotaHelper.MergeCriterios(criteriosCompartilhados, criteriosUsuario);
            var notaBase = CriteriosNotaHelper.NotaBase(criteriosBanco);

            // Minutos e goleiro decisivo por jogador nessa partida — os ajustes de
            // participação curta e de 100% de defesas dependem deles.
            var contextos = await ContextoNotaHelper.CarregarAsync(_context, new[] { id }, usuarioId);

            // Detalhes: o piso de merecimento conta os chips verdes x vermelhos.
            double NotaFinal(double notaValor, int jogadorId, IEnumerable<Notadetalhe>? detalhes) =>
                CriteriosNotaHelper.NotaFinalComBase(notaValor, notaBase,
                    ContextoNotaHelper.De(contextos, jogadorId, id) with
                    {
                        Acoes = CriteriosNotaHelper.ContarAcoes(detalhes)
                    }, 1);

            var notas = await _context.Notas
                .Include(n => n.Detalhes)
                .Where(n => n.JogoId == id && n.UsuarioId == usuarioId)
                .ToListAsync();
            var notasPorJogador = notas.ToDictionary(n => n.JogadorId, n => NotaFinal(n.Valor, n.JogadorId, n.Detalhes));

            // A api-football importa uma linha de EstatisticaJogador pra todo o elenco
            // relacionado, inclusive quem ficou no banco o jogo inteiro (com Minutos
            // zerado/nulo) — só entra no fallback quem de fato jogou, senão reservas
            // que não entraram apareceriam com nota (4,0, só a base) igual quem jogou.
            var jogadorIdsComNotaManual = notasPorJogador.Keys.ToHashSet();
            var estatisticasJogo = await _context.EstatisticasJogador
                // Jogo e Jogador: usados pelo bônus "não sofreu gol" (CriteriosNotaHelper).
                .Include(e => e.Jogo)
                .Include(e => e.Jogador)
                .Where(e => e.JogoId == id && !jogadorIdsComNotaManual.Contains(e.JogadorId) && e.Minutos > 0)
                .ToListAsync();
            if (estatisticasJogo.Count > 0)
            {
                // Lado (casa/visitante) pela escalação da época — o bônus "não sofreu
                // gol" erraria o placar para quem já trocou de time desde então.
                var lados = await LadoJogadorHelper.CarregarAsync(_context, new[] { id }, usuarioId);

                // Motor da nota automática escolhido em /CriteriosNota.
                var calculadora = await NotaAutomaticaHelper.CarregarAsync(
                    _context, new[] { id }, usuarioId, criteriosBanco, lados, contextos);

                foreach (var e in estatisticasJogo)
                    // 1 casa: a régua desta tela sempre exibiu assim.
                    notasPorJogador[e.JogadorId] = Math.Round(calculadora.De(e).Nota, 1);
            }

            double? NotaDe(int? jogadorId) =>
                jogadorId.HasValue && notasPorJogador.TryGetValue(jogadorId.Value, out var v) ? v : (double?)null;

            // ── Cartões, substituições, gols e assistências (ícones de evento) ──
            var cartoes = await _context.Cartoes.Where(c => c.JogoId == id).ToListAsync();
            var substituicoes = await _context.Substituicoes.Where(s => s.JogoId == id).ToListAsync();
            var golsJogo = await _context.Gols.Where(g => g.JogoId == id && !g.Contra).ToListAsync();
            var assistsJogo = await _context.Assistencias.Where(a => a.JogoId == id).ToListAsync();

            // ── Escalação inicial — usada tanto na lista (com os eventos ocorridos
            // durante a partida) quanto no campinho, que mostra a formação de quem
            // começou o jogo, não a formação final pós-substituições. ──
            var escInicial = await _context.Escalacoes
                .Include(e => e.Jogador)
                .Where(e => e.JogoId == id && e.UsuarioId == usuarioId && e.FaseEscalacao == "INICIAL")
                .ToListAsync();

            // Posição granular (ex.: "Lateral Direito") a partir da coordenada do slot
            // na formação usada nesse jogo — mesma lógica do histórico de jogador em
            // /Jogadores/Estatisticas. Cai pra categoria ampla (Escalacao.Posicao,
            // "Goleiro"/"Defensor"/...) quando não dá pra casar com uma formação.
            var slotsPorFormacao = (await _context.PosicoesFormacao.ToListAsync())
                .GroupBy(p => p.FormacaoId)
                .ToDictionary(g => g.Key, g => g.ToList());
            string? PosicaoGranularDe(Escalacao e)
            {
                var formacaoId = e.IsTimeCasa ? jogo.FormacaoCasaId : jogo.FormacaoVisitanteId;
                if (formacaoId == null || !slotsPorFormacao.TryGetValue(formacaoId.Value, out var slots))
                    return null;
                return PosicaoJogadorHelper.PosicaoGranular(slots, e.PosicaoX, e.PosicaoY);
            }

            object MontarJogadorLista(Escalacao e)
            {
                var j = e.Jogador!;
                return new
                {
                    jogadorId = j.Id,
                    nome = j.Nome,
                    numero = j.NumeroCamisa,
                    titular = e.Titular,
                    posicao = PosicaoGranularDe(e) ?? e.Posicao,
                    nota = NotaDe(j.Id),
                    gols = golsJogo.Count(g => g.JogadorId == j.Id),
                    assistencias = assistsJogo.Count(a => a.JogadorId == j.Id),
                    cartoesAmarelos = cartoes.Where(c => c.JogadorId == j.Id && c.Tipo == "Amarelo").Select(c => c.Minuto).OrderBy(m => m).ToList(),
                    cartaoVermelho = cartoes.Where(c => c.JogadorId == j.Id && c.Tipo == "Vermelho").Select(c => (int?)c.Minuto).FirstOrDefault(),
                    saiuMinuto = substituicoes.Where(s => s.JogadorSaiuId == j.Id).Select(s => (int?)s.Minuto).FirstOrDefault(),
                    entrouMinuto = substituicoes.Where(s => s.JogadorEntrouId == j.Id).Select(s => (int?)s.Minuto).FirstOrDefault()
                };
            }

            object MontarJogadorCampo(Escalacao e)
            {
                var j = e.Jogador!;
                return new
                {
                    jogadorId = j.Id,
                    nome = j.Nome,
                    numero = j.NumeroCamisa,
                    // O campinho mostra a foto do jogador; o número é o fallback
                    // de quem não tem foto cadastrada.
                    foto = string.IsNullOrEmpty(j.FotoUrl) ? null : imagemUrl(j.FotoUrl),
                    posicaoX = e.PosicaoX,
                    posicaoY = e.PosicaoY,
                    nota = NotaDe(j.Id),
                    gols = golsJogo.Count(g => g.JogadorId == j.Id),
                    assistencias = assistsJogo.Count(a => a.JogadorId == j.Id)
                };
            }

            // Lista ordenada por posição em campo (goleiro → defensor → meia →
            // atacante), como num escrete real — Escalacao.Posicao guarda essas
            // categorias amplas ("Goleiro"/"Defensor"/"Meia"/"Atacante").
            int OrdemPosicao(Escalacao e) => (e.Posicao ?? "").Trim().ToUpperInvariant() switch
            {
                "GOLEIRO" => 0,
                "DEFENSOR" => 1,
                "MEIA" => 2,
                "ATACANTE" => 3,
                _ => 4,
            };
            int Numero(Escalacao e) => e.Jogador?.NumeroCamisa ?? 999;

            var lineup = new
            {
                casaTitulares = escInicial.Where(e => e.IsTimeCasa && e.Titular && e.Jogador != null).OrderBy(OrdemPosicao).ThenBy(Numero).Select(MontarJogadorLista).ToList(),
                casaReservas = escInicial.Where(e => e.IsTimeCasa && !e.Titular && e.Jogador != null).OrderBy(OrdemPosicao).ThenBy(Numero).Select(MontarJogadorLista).ToList(),
                visTitulares = escInicial.Where(e => !e.IsTimeCasa && e.Titular && e.Jogador != null).OrderBy(OrdemPosicao).ThenBy(Numero).Select(MontarJogadorLista).ToList(),
                visReservas = escInicial.Where(e => !e.IsTimeCasa && !e.Titular && e.Jogador != null).OrderBy(OrdemPosicao).ThenBy(Numero).Select(MontarJogadorLista).ToList(),
            };

            // ── Média de nota dos titulares (cabeçalho do painel) ───────────────
            double? Media(IEnumerable<Escalacao> titulares)
            {
                var valores = titulares.Select(e => NotaDe(e.Jogador?.Id)).Where(n => n.HasValue).Select(n => n!.Value).ToList();
                return valores.Count > 0 ? Math.Round(valores.Average(), 1) : (double?)null;
            }
            var mediaCasa = Media(escInicial.Where(e => e.IsTimeCasa && e.Titular && e.Jogador != null));
            var mediaVisitante = Media(escInicial.Where(e => !e.IsTimeCasa && e.Titular && e.Jogador != null));

            // ── Forma recente (últimos 5 jogos até esta partida, na mesma
            // competição/temporada) — mesmo padrão do painel Pré-jogo. ──────────
            async Task<List<string>> FormaRecenteAsync(int timeId)
            {
                var jogosTime = await _context.Jogos
                    .Where(j => j.CompeticaoId == jogo.CompeticaoId
                             && j.Temporada == jogo.Temporada
                             && j.Id != id
                             && (j.TimeCasaId == timeId || j.TimeVisitanteId == timeId)
                             && j.PlacarCasa != null && j.PlacarVisitante != null
                             && (jogo.Data == null || j.Data <= jogo.Data))
                    .OrderByDescending(j => j.Data)
                    .Take(5)
                    .Select(j => new { j.TimeCasaId, j.PlacarCasa, j.PlacarVisitante })
                    .ToListAsync();

                var resultado = jogosTime.Select(j =>
                {
                    bool ehCasa = j.TimeCasaId == timeId;
                    int golsTime = (ehCasa ? j.PlacarCasa : j.PlacarVisitante) ?? 0;
                    int golsOpp = (ehCasa ? j.PlacarVisitante : j.PlacarCasa) ?? 0;
                    return golsTime > golsOpp ? "V" : golsTime == golsOpp ? "E" : "D";
                }).ToList();
                resultado.Reverse();
                return resultado;
            }
            var formaCasa = await FormaRecenteAsync(jogo.TimeCasaId);
            var formaVisitante = await FormaRecenteAsync(jogo.TimeVisitanteId);

            var campo = new
            {
                casa = escInicial.Where(e => e.IsTimeCasa && e.Titular && e.Jogador != null).Select(MontarJogadorCampo).ToList(),
                visitante = escInicial.Where(e => !e.IsTimeCasa && e.Titular && e.Jogador != null).Select(MontarJogadorCampo).ToList(),
            };

            // ── Observações digitadas na partida (tags do dono da análise) ─────
            var observacoes = await _context.ObservacoesJogoTag
                .Include(o => o.Jogador)
                .Where(o => o.JogoId == id && o.UsuarioId == usuarioId)
                .OrderBy(o => o.Ordem)
                .Select(o => new { id = o.Id, tipo = o.Tipo, jogadorId = o.JogadorId, jogadorNome = o.Jogador != null ? o.Jogador.Nome : null, texto = o.Texto })
                .ToListAsync();

            // ── Estatísticas da partida (mesma fonte usada no painel de Estatísticas) ──
            var statsCasa = new Dictionary<string, string>();
            var statsVis = new Dictionary<string, string>();
            if (!string.IsNullOrWhiteSpace(jogo.EstatisticasJson))
            {
                try
                {
                    using var doc = JsonDocument.Parse(jogo.EstatisticasJson);
                    foreach (var item in doc.RootElement.EnumerateArray())
                    {
                        var timeId = item.GetProperty("TimeId").GetInt32();
                        var stats = new Dictionary<string, string>();
                        if (item.TryGetProperty("Stats", out var statsEl))
                        {
                            foreach (var prop in statsEl.EnumerateObject())
                                stats[prop.Name] = prop.Value.ValueKind == JsonValueKind.Null
                                    ? "0" : (prop.Value.GetString() ?? "0");
                        }

                        if (timeId == jogo.TimeCasa?.IdApi) statsCasa = stats;
                        else if (timeId == jogo.TimeVisitante?.IdApi) statsVis = stats;
                    }
                }
                catch { /* JSON inválido/antigo — ignora */ }
            }

            string Pegar(Dictionary<string, string> s, string k) => s.TryGetValue(k, out var v) ? v : "0";

            var metricas = new (string label, string chave)[]
            {
                ("Posse de bola", "Ball Possession"),
                ("Finalizações totais", "Total Shots"),
                ("Finalizações no gol", "Shots on Goal"),
                ("Escanteios", "Corner Kicks"),
                ("Faltas", "Fouls"),
                ("Cartões amarelos", "Yellow Cards"),
                ("Cartões vermelhos", "Red Cards"),
                ("Defesas do goleiro", "Goalkeeper Saves"),
            };

            var estatisticas = metricas
                .Where(m => statsCasa.ContainsKey(m.chave) || statsVis.ContainsKey(m.chave))
                .Select(m => new { label = m.label, casa = Pegar(statsCasa, m.chave), vis = Pegar(statsVis, m.chave) })
                .ToList();

            // ── Estatísticas por jogador (destaque de cada time por métrica) ────
            // Mesma fonte da nota automática (EstatisticaJogador, importada da
            // api-football) — para cada métrica, pega quem mais se destacou em cada
            // time e compara os dois, igual ao painel "Estatísticas Jogador".
            var estatisticasJogadores = await _context.EstatisticasJogador
                .Include(e => e.Jogador)
                .Where(e => e.JogoId == id)
                .ToListAsync();

            // GroupBy, não ToDictionary direto: escalação importada pode trazer o mesmo
            // jogador duas vezes (ex.: jogo 15936) e a chave repetida derrubava o pós-jogo.
            var isCasaPorJogador = escInicial
                .Where(e => e.JogadorId.HasValue)
                .GroupBy(e => e.JogadorId!.Value)
                .ToDictionary(g => g.Key, g => g.First().IsTimeCasa);
            bool EhCasaJogador(Jogador j) =>
                isCasaPorJogador.TryGetValue(j.Id, out var isCasa) ? isCasa : (j.TimeId == jogo.TimeCasaId || j.SelecaoId == jogo.TimeCasaId);

            var metricasJogador = new (string label, Func<EstatisticaJogador, int> valor)[]
            {
                ("Chutes", e => e.FinalizacoesTotal),
                ("Chutes a gol", e => e.FinalizacoesNoGol),
                ("Duelos disputados", e => e.DuelosTotal),
                ("Duelos ganhos", e => e.DuelosVencidos),
                ("Passes", e => e.PassesTotal),
                ("Passes-chave", e => e.PassesChave),
                ("Defesas", e => e.Defesas),
                ("Faltas cometidas", e => e.FaltasCometidas),
                ("Faltas sofridas", e => e.FaltasSofridas),
            };

            object? MelhorJogadorDaMetrica(IEnumerable<EstatisticaJogador> lista, Func<EstatisticaJogador, int> valor)
            {
                var melhor = lista.OrderByDescending(valor).FirstOrDefault();
                if (melhor == null || valor(melhor) <= 0) return null;
                return new
                {
                    jogadorId = melhor.JogadorId,
                    nome = melhor.Jogador.Nome,
                    foto = string.IsNullOrEmpty(melhor.Jogador.FotoUrl) ? null : imagemUrl(melhor.Jogador.FotoUrl),
                    valor = valor(melhor)
                };
            }

            var estatJogadoresCasa = estatisticasJogadores.Where(e => EhCasaJogador(e.Jogador)).ToList();
            var estatJogadoresVis = estatisticasJogadores.Where(e => !EhCasaJogador(e.Jogador)).ToList();

            var estatisticasJogador = metricasJogador
                .Select(m => new
                {
                    label = m.label,
                    casa = MelhorJogadorDaMetrica(estatJogadoresCasa, m.valor),
                    vis = MelhorJogadorDaMetrica(estatJogadoresVis, m.valor),
                })
                .Where(x => x.casa != null || x.vis != null)
                .ToList();

            var curiosidades = await CuriosidadesAsync(jogo, estatisticasJogadores, EhCasaJogador, imagemUrl,
                registrarCuriosidades ? usuarioId : null);

            // ── Resumo textual automático ──────────────────────────────────────
            var totalGols = await _context.Gols.CountAsync(g => g.JogoId == id && !g.Contra);
            var cartoesAmarelos = await _context.Cartoes.CountAsync(c => c.JogoId == id && c.Tipo == "Amarelo");
            var cartoesVermelhos = await _context.Cartoes.CountAsync(c => c.JogoId == id && c.Tipo == "Vermelho");

            var resumo = new List<string>();
            if (jogo.PlacarCasa.HasValue && jogo.PlacarVisitante.HasValue)
            {
                if (jogo.PlacarCasa > jogo.PlacarVisitante)
                    resumo.Add($"{jogo.TimeCasa?.Nome} venceu {jogo.TimeVisitante?.Nome} por {jogo.PlacarCasa} a {jogo.PlacarVisitante}.");
                else if (jogo.PlacarVisitante > jogo.PlacarCasa)
                    resumo.Add($"{jogo.TimeVisitante?.Nome} venceu {jogo.TimeCasa?.Nome} por {jogo.PlacarVisitante} a {jogo.PlacarCasa}.");
                else
                    resumo.Add($"Empate entre {jogo.TimeCasa?.Nome} e {jogo.TimeVisitante?.Nome} em {jogo.PlacarCasa} a {jogo.PlacarVisitante}.");
            }
            if (totalGols > 0 || cartoesAmarelos > 0 || cartoesVermelhos > 0)
            {
                var partes = new List<string> { $"{totalGols} gol{(totalGols != 1 ? "s" : "")}" };
                if (cartoesAmarelos > 0) partes.Add(cartoesAmarelos == 1 ? "1 cartão amarelo" : $"{cartoesAmarelos} cartões amarelos");
                if (cartoesVermelhos > 0) partes.Add(cartoesVermelhos == 1 ? "1 cartão vermelho" : $"{cartoesVermelhos} cartões vermelhos");
                resumo.Add(string.Join(", ", partes) + " na partida.");
            }

            return new
            {
                placarCasa = jogo.PlacarCasa,
                placarVisitante = jogo.PlacarVisitante,
                penaltisCasa = jogo.PenaltisCasa,
                penaltisVisitante = jogo.PenaltisVisitante,
                competicao = jogo.Competicao?.Nome,
                rodada = jogo.Rodada > 0 ? jogo.Rodada : (int?)null,
                data = jogo.Data.HasValue ? DateHelper.FormatarData(jogo.Data, "dd/MM/yyyy 'às' HH:mm") : null,
                casa = new { nome = jogo.TimeCasa?.Nome, escudo = string.IsNullOrEmpty(jogo.TimeCasa?.EscudoUrl) ? null : imagemUrl(jogo.TimeCasa.EscudoUrl) },
                visitante = new { nome = jogo.TimeVisitante?.Nome, escudo = string.IsNullOrEmpty(jogo.TimeVisitante?.EscudoUrl) ? null : imagemUrl(jogo.TimeVisitante.EscudoUrl) },
                mediaCasa,
                mediaVisitante,
                formaCasa,
                formaVisitante,
                resumo,
                lineup,
                campo,
                observacoes,
                estatisticas,
                estatisticasJogador,
                curiosidades
            };
        }

        /// <summary>
        /// Aba "Curiosidades" do pós-jogo: gera as curiosidades, grava para o
        /// usuário quando pedido e devolve no formato do JS.
        /// </summary>
        private async Task<List<object>> CuriosidadesAsync(Jogo jogo, List<EstatisticaJogador> estatisticasJogo,
            Func<Jogador, bool> ehCasaJogador, Func<string, string?> imagemUrl, string? usuarioRegistrar)
        {
            var (lista, jogadores) = await GerarCuriosidadesAsync(jogo, estatisticasJogo, j => ehCasaJogador(j));

            if (usuarioRegistrar != null)
                await RegistrarCuriosidadesAsync(jogo, lista, new[] { usuarioRegistrar });

            return lista.Select(c =>
            {
                Jogador? j = c.JogadorId.HasValue && jogadores.TryGetValue(c.JogadorId.Value, out var x) ? x : null;
                return (object)new
                {
                    tipo = c.Tipo,
                    titulo = c.Titulo,
                    texto = c.Texto,
                    lado = c.Casa == null ? null : c.Casa.Value ? "casa" : "vis",
                    jogadorId = j?.Id,
                    jogadorNome = j?.Nome,
                    foto = string.IsNullOrEmpty(j?.FotoUrl) ? null : imagemUrl(j.FotoUrl)
                };
            }).ToList();
        }

        /// <summary>
        /// Caminho do serviço de fundo (GerarCuriosidadesService): gera as
        /// curiosidades de um jogo encerrado e grava para todos os usuários.
        /// Sem usuário não há escalação salva para saber o lado de cada jogador —
        /// e não faz falta: curiosidade de jogador vai para o perfil dele, e a de
        /// time já sabe o clube pelo placar.
        /// </summary>
        /// <returns>Anotações criadas e se alguma gravação esbarrou em outra ao mesmo
        /// tempo (o usuário abrindo o pós-jogo) — nesse caso vale tentar de novo.</returns>
        public async Task<(int Criadas, bool Conflito)> ProcessarCuriosidadesAsync(int jogoId, IReadOnlyCollection<string> usuarios)
        {
            var jogo = await _context.Jogos
                .AsNoTracking()
                .Include(j => j.TimeCasa)
                .Include(j => j.TimeVisitante)
                .Include(j => j.Competicao)
                .FirstOrDefaultAsync(j => j.Id == jogoId);
            if (jogo == null) return (0, false);

            var estatisticasJogo = await _context.EstatisticasJogador
                .AsNoTracking()
                .Where(e => e.JogoId == jogoId)
                .ToListAsync();

            var (lista, _) = await GerarCuriosidadesAsync(jogo, estatisticasJogo, _ => null);
            return await RegistrarCuriosidadesAsync(jogo, lista, usuarios);
        }

        /// <summary>
        /// Carrega o que a partida precisa ser comparada (o campeonato e a temporada
        /// antes dela) e deixa as regras com CuriosidadesJogoHelper.
        /// </summary>
        private async Task<(List<CuriosidadesJogoHelper.Curiosidade> Lista, Dictionary<int, Jogador> Jogadores)> GerarCuriosidadesAsync(
            Jogo jogo, List<EstatisticaJogador> estatisticasJogo, Func<Jogador, bool?> ladoJogador)
        {
            var id = jogo.Id;

            // Mesmo corte do pré-jogo: só o que aconteceu antes desta partida.
            var jogosCampeonato = await _context.Jogos
                .AsNoTracking()
                .Where(j => j.CompeticaoId == jogo.CompeticaoId && j.Temporada == jogo.Temporada
                         && (j.Id == id || (j.PlacarCasa != null && j.PlacarVisitante != null
                                            && (jogo.Data == null || j.Data < jogo.Data))))
                .Select(j => new CuriosidadesJogoHelper.JogoResumo(j.Id, j.Data, j.TimeCasaId, j.TimeVisitanteId, j.PlacarCasa, j.PlacarVisitante))
                .ToListAsync();
            var idsAnteriores = jogosCampeonato.Where(j => j.Id != id).Select(j => j.Id).ToList();

            var historicoCampeonato = await _context.EstatisticasJogador
                .AsNoTracking()
                .Where(e => idsAnteriores.Contains(e.JogoId))
                .ToListAsync();

            var jogadoresIds = estatisticasJogo.Select(e => e.JogadorId).Distinct().ToList();
            var historicoTemporada = await _context.EstatisticasJogador
                .AsNoTracking()
                .Where(e => jogadoresIds.Contains(e.JogadorId)
                         && e.JogoId != id
                         && e.Jogo.Temporada == jogo.Temporada
                         && (jogo.Data == null || e.Jogo.Data < jogo.Data))
                .ToListAsync();

            var golsCampeonato = await _context.Gols
                .AsNoTracking()
                .Where(g => !g.Contra && (g.JogoId == id || idsAnteriores.Contains(g.JogoId)))
                .Select(g => new CuriosidadesJogoHelper.GolCampeonato(g.JogoId, g.JogadorId, g.Minuto))
                .ToListAsync();

            // Jejuns dos dois times em qualquer competição (últimos 4 anos basta).
            var historicoTimes = new List<CuriosidadesJogoHelper.JogoTime>();
            if (jogo.Data is DateTime dataJogo)
            {
                var desde = dataJogo.AddYears(-4);
                var times = new[] { jogo.TimeCasaId, jogo.TimeVisitanteId };
                historicoTimes = await _context.Jogos
                    .AsNoTracking()
                    .Where(j => j.Id != id && (times.Contains(j.TimeCasaId) || times.Contains(j.TimeVisitanteId))
                             && j.PlacarCasa != null && j.PlacarVisitante != null
                             && j.Data < dataJogo && j.Data >= desde)
                    .Select(j => new CuriosidadesJogoHelper.JogoTime(j.Id, j.Data, j.TimeCasaId, j.TimeVisitanteId,
                        j.PlacarCasa!.Value, j.PlacarVisitante!.Value,
                        j.TimeCasa!.Nome, j.TimeVisitante!.Nome, j.Competicao!.Nome))
                    .ToListAsync();
            }

            // Nome e foto: quem fez gol pode não ter linha de estatística no jogo.
            var idsComNome = jogadoresIds.Concat(golsCampeonato.Where(g => g.JogoId == id).Select(g => g.JogadorId)).Distinct().ToList();
            var jogadores = await _context.Jogadores
                .AsNoTracking()
                .Where(j => idsComNome.Contains(j.Id))
                .ToDictionaryAsync(j => j.Id);

            var lista = CuriosidadesJogoHelper.Gerar(new CuriosidadesJogoHelper.Entrada
            {
                JogoId = id,
                TimeCasaId = jogo.TimeCasaId,
                TimeVisitanteId = jogo.TimeVisitanteId,
                NomeCasa = jogo.TimeCasa?.Nome ?? "",
                NomeVisitante = jogo.TimeVisitante?.Nome ?? "",
                EstatisticasJogo = estatisticasJogo,
                HistoricoCampeonato = historicoCampeonato,
                HistoricoTemporada = historicoTemporada,
                JogosCampeonato = jogosCampeonato,
                GolsCampeonato = golsCampeonato,
                HistoricoTimes = historicoTimes,
                DataJogo = jogo.Data,
                NomeJogador = jid => jogadores.TryGetValue(jid, out var j) ? j.Nome : "",
                LadoJogador = jid => jogadores.TryGetValue(jid, out var j) ? ladoJogador(j) : null,
            });

            return (lista, jogadores);
        }

        /// <summary>
        /// Jogo encerrado o bastante para gravar curiosidade: no meio da partida
        /// "chegou a 4 vitórias seguidas" ou "maior goleada" ainda podem deixar de ser
        /// verdade. Jogo cadastrado à mão nem sempre ganha Status, então placar + 3h
        /// depois do início também vale.
        /// </summary>
        public static bool EncerradoParaCuriosidades(Jogo jogo) =>
            jogo.Status == "Finalizado"
            || (jogo.PlacarCasa != null && jogo.PlacarVisitante != null
                && jogo.Data.HasValue && jogo.Data.Value < DateTime.UtcNow.AddHours(-3));

        /// <summary>
        /// Grava cada curiosidade nova como anotação de categoria "Curiosidade",
        /// para cada usuário: a de jogador em /AnotacoesJogador, a de time em
        /// /AnotacoesTime. Cada chave entra uma vez por jogo por usuário
        /// (CuriosidadeRegistrada) — se o usuário excluir a anotação, ela não volta.
        /// </summary>
        private async Task<(int Criadas, bool Conflito)> RegistrarCuriosidadesAsync(Jogo jogo,
            List<CuriosidadesJogoHelper.Curiosidade> lista, IReadOnlyCollection<string> usuarios)
        {
            var comChave = lista.Where(c => !string.IsNullOrEmpty(c.Chave)).ToList();
            if (!EncerradoParaCuriosidades(jogo) || comChave.Count == 0 || usuarios.Count == 0) return (0, false);

            var jaRegistradas = (await _context.CuriosidadesRegistradas
                    .Where(c => c.JogoId == jogo.Id)
                    .Select(c => new { c.UsuarioId, c.Chave })
                    .ToListAsync())
                .GroupBy(c => c.UsuarioId)
                .ToDictionary(g => g.Key, g => g.Select(c => c.Chave).ToHashSet());

            // Referência da partida no fim do texto: na tela de anotações a
            // curiosidade aparece solta, longe do jogo.
            var partes = new List<string>
            {
                $"{jogo.TimeCasa?.Nome} {jogo.PlacarCasa} x {jogo.PlacarVisitante} {jogo.TimeVisitante?.Nome}"
            };
            var competicao = string.Join(" ", new[] { jogo.Competicao?.Nome, jogo.Temporada > 0 ? jogo.Temporada.ToString() : null }.Where(x => !string.IsNullOrEmpty(x)));
            if (competicao.Length > 0) partes.Add(competicao);
            if (jogo.Rodada > 0) partes.Add($"rodada {jogo.Rodada}");
            if (jogo.Data.HasValue) partes.Add(DateHelper.FormatarData(jogo.Data, "dd/MM/yyyy"));
            var referencia = $" ({string.Join(", ", partes)})";

            int criadas = 0;
            bool conflito = false;

            // Um SaveChanges por usuário: se a gravação de um esbarrar em outra (ele
            // abriu o pós-jogo no mesmo instante), só o lote dele se perde.
            foreach (var usuarioId in usuarios)
            {
                var minhas = jaRegistradas.GetValueOrDefault(usuarioId);
                var novas = comChave.Where(c => minhas == null || !minhas.Contains(c.Chave)).ToList();
                if (novas.Count == 0) continue;

                int criadasUsuario = 0;
                foreach (var c in novas)
                {
                    var conteudo = c.Texto + referencia;
                    if (c.JogadorId is int jogadorId)
                    {
                        _context.AnotacoesJogador.Add(new AnotacaoJogador
                        {
                            JogadorId = jogadorId,
                            Titulo = c.Titulo,
                            Conteudo = conteudo,
                            Categoria = "Curiosidade",
                            UsuarioId = usuarioId
                        });
                        criadasUsuario++;
                    }
                    else
                    {
                        var times = new List<int>();
                        if (c.Casa == true || c.Casa == null || c.AmbosTimes) times.Add(jogo.TimeCasaId);
                        if (c.Casa == false || c.Casa == null || c.AmbosTimes) times.Add(jogo.TimeVisitanteId);
                        foreach (var timeId in times)
                        {
                            _context.AnotacoesTime.Add(new AnotacaoTime
                            {
                                TimeId = timeId,
                                Titulo = c.Titulo,
                                Conteudo = conteudo,
                                Categoria = "Curiosidade",
                                UsuarioId = usuarioId
                            });
                            criadasUsuario++;
                        }
                    }

                    _context.CuriosidadesRegistradas.Add(new CuriosidadeRegistrada { JogoId = jogo.Id, UsuarioId = usuarioId, Chave = c.Chave });
                }

                try
                {
                    await _context.SaveChangesAsync();
                    criadas += criadasUsuario;
                }
                catch (DbUpdateException)
                {
                    // O índice único barrou: outra gravação registrou essas chaves
                    // primeiro (o serviço e o pós-jogo ao mesmo tempo). Descarta o
                    // lote deste usuário e segue.
                    _context.ChangeTracker.Clear();
                    conflito = true;
                }
            }

            return (criadas, conflito);
        }

        /// <summary>
        /// Resumo pré-jogo dos dois times (V/E/D, forma, destaques, observações),
        /// calculado a partir do banco local. Null quando o jogo não existe.
        /// </summary>
        public async Task<object?> PreJogoAsync(int jogoId, Func<string, string?> imagemUrl)
        {
            var jogo = await _context.Jogos
                .Include(j => j.TimeCasa)
                .Include(j => j.TimeVisitante)
                .Include(j => j.Competicao)
                .FirstOrDefaultAsync(j => j.Id == jogoId);

            if (jogo == null) return null;

            var casa = await MontarResumoPreJogoAsync(jogo, jogo.TimeCasaId, jogo.TimeCasa, imagemUrl);
            var visitante = await MontarResumoPreJogoAsync(jogo, jogo.TimeVisitanteId, jogo.TimeVisitante, imagemUrl);

            // Base das chances: a competição inteira (a força de um time depende dos
            // adversários dos adversários), com o mesmo corte por data do resumo.
            var anteriores = await JogosDisputados(jogo.CompeticaoId, jogo.Temporada)
                .Where(j => j.Id != jogo.Id && (jogo.Data == null || j.Data < jogo.Data))
                .ToListAsync();
            var chances = ChancesPreJogoHelper.Calcular(jogo, anteriores);

            return new { casa, visitante, chances, competicao = jogo.Competicao?.Nome, temporada = jogo.Temporada > 0 ? jogo.Temporada : (int?)null };
        }

        /// <summary>
        /// Chances de vitória de vários jogos de uma vez (lista de jogos), iguais às do
        /// Pré-jogo. Uma consulta por competição/temporada, e não por jogo.
        /// </summary>
        public async Task<Dictionary<int, ChancesPreJogo>> ChancesAsync(IEnumerable<Jogo> jogos)
        {
            var saida = new Dictionary<int, ChancesPreJogo>();
            foreach (var grupo in jogos.GroupBy(j => (j.CompeticaoId, j.Temporada)))
            {
                var disputados = await JogosDisputados(grupo.Key.CompeticaoId, grupo.Key.Temporada).ToListAsync();
                foreach (var (id, chances) in ChancesPreJogoHelper.CalcularVarios(grupo, disputados))
                    saida[id] = chances;
            }
            return saida;
        }

        // Só as colunas que a conta das chances usa.
        private IQueryable<Jogo> JogosDisputados(int competicaoId, int temporada) =>
            _context.Jogos
                .AsNoTracking()
                .Where(j => j.CompeticaoId == competicaoId
                         && j.Temporada == temporada
                         && j.PlacarCasa >= 0 && j.PlacarVisitante >= 0)
                .Select(j => new Jogo
                {
                    Id = j.Id,
                    Data = j.Data,
                    Grupo = j.Grupo,
                    TimeCasaId = j.TimeCasaId,
                    TimeVisitanteId = j.TimeVisitanteId,
                    PlacarCasa = j.PlacarCasa,
                    PlacarVisitante = j.PlacarVisitante,
                    EstatisticasJson = j.EstatisticasJson,
                    TimeCasa = new Time { Id = j.TimeCasaId, IdApi = j.TimeCasa!.IdApi },
                    TimeVisitante = new Time { Id = j.TimeVisitanteId, IdApi = j.TimeVisitante!.IdApi },
                });

        // Resumo de um time para o painel Pré-jogo, restrito à mesma competição/temporada do jogo.
        private async Task<object> MontarResumoPreJogoAsync(Jogo jogo, int timeId, Time? time, Func<string, string?> imagemUrl)
        {
            // Jogos finalizados do time na mesma competição/temporada ANTES desta partida
            // (mais recentes primeiro). Sem o corte por data, o pré-jogo de uma rodada
            // antiga contava os jogos que vieram depois dela.
            var jogosTime = await _context.Jogos
                .Where(j => j.CompeticaoId == jogo.CompeticaoId
                         && j.Temporada == jogo.Temporada
                         && j.Id != jogo.Id
                         && (j.TimeCasaId == timeId || j.TimeVisitanteId == timeId)
                         && j.PlacarCasa != null && j.PlacarVisitante != null
                         && (jogo.Data == null || j.Data < jogo.Data))
                .OrderByDescending(j => j.Data)
                .Select(j => new
                {
                    j.TimeCasaId, j.PlacarCasa, j.PlacarVisitante, j.Data,
                    Casa = j.TimeCasa!.Nome, Visitante = j.TimeVisitante!.Nome
                })
                .ToListAsync();

            int v = 0, e = 0, d = 0, golsPro = 0, golsContra = 0;
            var form = new List<string>();
            // Legenda de cada quadradinho da forma: "2 x 1 contra Santos, em casa, 12/08"
            var formJogos = new List<string>();
            foreach (var j in jogosTime)
            {
                bool ehCasa = j.TimeCasaId == timeId;
                int golsTime = (ehCasa ? j.PlacarCasa : j.PlacarVisitante) ?? 0;
                int golsOpp = (ehCasa ? j.PlacarVisitante : j.PlacarCasa) ?? 0;
                golsPro += golsTime;
                golsContra += golsOpp;

                string r = golsTime > golsOpp ? "V" : golsTime == golsOpp ? "E" : "D";
                if (r == "V") v++; else if (r == "E") e++; else d++;
                if (form.Count < 5)
                {
                    form.Add(r);
                    var quando = j.Data.HasValue ? DateHelper.FormatarData(j.Data, "dd/MM") : null;
                    formJogos.Add($"{golsTime} x {golsOpp} contra {(ehCasa ? j.Visitante : j.Casa)}, {(ehCasa ? "em casa" : "fora")}"
                        + (string.IsNullOrEmpty(quando) ? "" : $", {quando}"));
                }
            }
            // Mais antigo à esquerda, mais recente à direita, como no pós-jogo
            var formaExibida = form.AsEnumerable().Reverse().ToList();
            formJogos.Reverse();
            int total = v + e + d;
            int aproveitamento = total > 0 ? (int)Math.Round((v * 3 + e) * 100.0 / (total * 3)) : 0;

            // Artilheiros e assistentes do time na competição/temporada. O gol conta para
            // o time pelo qual o jogador entrou em campo NAQUELE jogo (escalação): pelo
            // clube do cadastro, um jogador transferido chegava com os gols que fez pelo
            // clube anterior na mesma competição.
            var jogosDoTime = await _context.Jogos
                .Where(j => j.CompeticaoId == jogo.CompeticaoId
                         && j.Temporada == jogo.Temporada
                         && j.Id != jogo.Id
                         && (jogo.Data == null || j.Data < jogo.Data)
                         && (j.TimeCasaId == timeId || j.TimeVisitanteId == timeId))
                .Select(j => new { j.Id, j.TimeCasaId, j.TimeVisitanteId })
                .ToListAsync();

            var idsJogosDoTime = jogosDoTime.Select(j => j.Id).ToList();
            var ehCasaNoJogo = jogosDoTime.ToDictionary(j => j.Id, j => j.TimeCasaId == timeId);

            var golsDoTime = await _context.Gols
                .AsNoTracking()
                .Include(g => g.Jogador)
                .Where(g => idsJogosDoTime.Contains(g.JogoId) && !g.Contra)
                .ToListAsync();

            var assistsDoTime = await _context.Assistencias
                .AsNoTracking()
                .Include(a => a.Jogador)
                .Where(a => idsJogosDoTime.Contains(a.JogoId))
                .ToListAsync();

            var ladosDoTime = await LadoJogadorHelper.CarregarLadosAsync(
                _context, idsJogosDoTime,
                golsDoTime.Select(g => g.JogadorId).Concat(assistsDoTime.Select(a => a.JogadorId)));

            // Sem escalação salva, o fallback do helper é o clube do cadastro — que para
            // quem segue no elenco continua sendo a resposta certa.
            bool EhDoTime(int jogoIdEvento, Jogador? autor)
            {
                if (autor == null) return false;
                if (ladosDoTime.TryGetValue((autor.Id, jogoIdEvento), out var atuacao))
                    return atuacao.IsTimeCasa == ehCasaNoJogo[jogoIdEvento];

                return autor.TimeId == timeId || autor.SelecaoId == timeId;
            }

            var artilheiros = golsDoTime.SemFalecidos()
                .Where(g => EhDoTime(g.JogoId, g.Jogador))
                .GroupBy(g => new { g.JogadorId, g.Jogador!.Nome, g.Jogador.FotoUrl })
                .Select(grp => new { grp.Key.JogadorId, grp.Key.Nome, grp.Key.FotoUrl, Gols = grp.Count() })
                .OrderByDescending(x => x.Gols)
                .Take(5)
                .ToList();

            var assistsLista = assistsDoTime.SemFalecidos()
                .Where(a => EhDoTime(a.JogoId, a.Jogador))
                .GroupBy(a => new { a.JogadorId, a.Jogador!.Nome, a.Jogador.FotoUrl })
                .Select(grp => new { grp.Key.JogadorId, grp.Key.Nome, grp.Key.FotoUrl, Assists = grp.Count() })
                .OrderByDescending(x => x.Assists)
                .ToList();
            var assistsMap = assistsLista.ToDictionary(x => x.JogadorId, x => x.Assists);

            // Destaques: artilheiros + até 2 maiores assistentes que ainda não apareceram
            var idsArtilheiros = artilheiros.Select(a => a.JogadorId).ToHashSet();
            var destaques = artilheiros
                .Select(a => new
                {
                    jogadorId = a.JogadorId,
                    nome = a.Nome,
                    foto = string.IsNullOrEmpty(a.FotoUrl) ? null : imagemUrl(a.FotoUrl),
                    gols = a.Gols,
                    assists = assistsMap.TryGetValue(a.JogadorId, out var asi) ? asi : 0
                })
                .Concat(assistsLista
                    .Where(a => !idsArtilheiros.Contains(a.JogadorId))
                    .Take(2)
                    .Select(a => new
                    {
                        jogadorId = a.JogadorId,
                        nome = a.Nome,
                        foto = string.IsNullOrEmpty(a.FotoUrl) ? null : imagemUrl(a.FotoUrl),
                        gols = 0,
                        assists = a.Assists
                    }))
                .ToList();

            // Observações automáticas a partir dos números. V/E/D e aproveitamento já
            // aparecem nos quadros do topo, então aqui só o que eles não contam.
            var observacoes = new List<string>();
            if (total > 0)
            {
                int saldo = golsPro - golsContra;
                observacoes.Add($"{golsPro} {(golsPro == 1 ? "gol marcado" : "gols marcados")} e {golsContra} {(golsContra == 1 ? "sofrido" : "sofridos")}, saldo de {(saldo > 0 ? "+" : "")}{saldo}.");
                observacoes.Add($"Média de {(golsPro / (double)total).ToString("0.0", new System.Globalization.CultureInfo("pt-BR"))} gols marcados e {(golsContra / (double)total).ToString("0.0", new System.Globalization.CultureInfo("pt-BR"))} sofridos por jogo.");

                // Sequência atual (a partir do jogo mais recente)
                if (form.Count > 0)
                {
                    string atual = form[0];
                    int seq = 0;
                    foreach (var f in form) { if (f == atual) seq++; else break; }
                    if (seq > 1)
                    {
                        string plural = atual == "V" ? "vitórias" : atual == "E" ? "empates" : "derrotas";
                        observacoes.Add($"Vem de {seq} {plural} {(atual == "E" ? "seguidos" : "seguidas")}.");
                    }
                }
            }

            return new
            {
                nome = time?.Nome,
                escudo = string.IsNullOrEmpty(time?.EscudoUrl) ? null : imagemUrl(time!.EscudoUrl),
                vitorias = v,
                empates = e,
                derrotas = d,
                jogos = total,
                golsPro,
                golsContra,
                aproveitamento,
                form = formaExibida,
                formJogos,
                destaques,
                observacoes
            };
        }
    }
}
