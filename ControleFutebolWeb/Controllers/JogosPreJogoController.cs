using ControleFutebolWeb.Authorization;
using ControleFutebolWeb.Data;
using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Models;
using ControleFutebolWeb.Models.ViewModels;
using ControleFutebolWeb.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Globalization;
using System.Text.Json;

namespace ControleFutebolWeb.Controllers
{
    /// <summary>
    /// Painéis de contexto da partida em /Jogos/Analisar: modal Pré-jogo (resumo dos
    /// times, match-up, últimos confrontos) e modal Pós-jogo (placar, notas,
    /// observações e estatísticas). Só devolvem JSON, consumido por analisar.js.
    ///
    /// Rota declarada como "Jogos/[action]/{id?}" para preservar as URLs originais,
    /// que estão escritas literalmente no JS e trazem o id no caminho
    /// (/Jogos/PosJogo/5), como fazia a rota convencional {controller}/{action}/{id?}.
    /// </summary>
    [Route("Jogos/[action]/{id?}")]
    public class JogosPreJogoController : Controller
    {
        private readonly FutebolContext _context;
        private readonly ILogger<JogosPreJogoController> _logger;
        private readonly ApiFootballService _transfermarkt;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly PainelJogoService _paineis;
        private readonly TooltipJogadorService _tooltip;
        private readonly FotMobPerfilService _fotmobPerfil;
        private readonly FotMobService _fotmob;
        private readonly ApiFootballPerfilService _apiPerfil;
        private readonly MomentumJogoService _momentum;

        public JogosPreJogoController(FutebolContext context, ILogger<JogosPreJogoController> logger,
            ApiFootballService transfermarkt, UserManager<ApplicationUser> userManager,
            PainelJogoService paineis, TooltipJogadorService tooltip, FotMobPerfilService fotmobPerfil,
            FotMobService fotmob, MomentumJogoService momentum, ApiFootballPerfilService apiPerfil)
        {
            _apiPerfil = apiPerfil;
            _momentum = momentum;
            _fotmob = fotmob;
            _context = context;
            _logger = logger;
            _transfermarkt = transfermarkt;
            _userManager = userManager;
            _paineis = paineis;
            _tooltip = tooltip;
            _fotmobPerfil = fotmobPerfil;
        }

        // URL do proxy de mídia para o PainelJogoService (que não tem IUrlHelper).
        private string? ImagemUrl(string url) => Url.Action("Imagem", "MediaProxy", new { url });

        // GET: Jogos/UltimosConfrontos/5 — últimos confrontos diretos (api-football),
        // sempre ANTES desta partida e contados do ponto de vista dos dois times dela.
        [HttpGet]
        public async Task<IActionResult> UltimosConfrontos(int id)
        {
            var jogo = await _context.Jogos
                .Include(j => j.TimeCasa)
                .Include(j => j.TimeVisitante)
                .FirstOrDefaultAsync(j => j.Id == id);

            if (jogo == null) return NotFound();

            var casa = jogo.TimeCasa!;
            var visitante = jogo.TimeVisitante!;
            if (casa.IdApi == 0 || visitante.IdApi == 0)
                return Json(new { semIdApi = true });

            List<AfFixture> confrontos;
            try
            {
                // Pede folga: a resposta traz os mais recentes, e nela podem vir esta
                // partida e as que aconteceram depois dela (análise de jogo antigo).
                confrontos = await _transfermarkt.BuscarH2HAsync(
                    casa.IdApi, visitante.IdApi, 15, HttpContext.RequestAborted);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[H2H] Erro ao buscar confrontos para jogo {Id}", id);
                return StatusCode(500, "Não foi possível consultar os confrontos na api-football.");
            }

            var finalizados = new[] { "FT", "AET", "PEN" };
            // Margem de 3 horas: a mesma partida pode vir da API com horário um pouco diferente
            var limite = jogo.Data?.AddHours(-3);
            var anteriores = confrontos
                .Where(f => finalizados.Contains(f.Fixture.Status.Short)
                         && f.Goals.Home != null && f.Goals.Away != null
                         && (limite == null || (f.Fixture.Date.HasValue && f.Fixture.Date.Value.UtcDateTime < limite)))
                .OrderByDescending(f => f.Fixture.Date)
                .Take(5)
                .ToList();

            // Nome da competição como está cadastrado aqui ("Campeonato Brasileiro", não "Serie A")
            var idsLigas = anteriores.Select(f => (int?)f.League.Id).Distinct().ToList();
            var nomesCompeticoes = await _context.Competicoes
                .Where(c => c.IdApi != null && idsLigas.Contains(c.IdApi))
                .Select(c => new { c.IdApi, c.Nome })
                .ToListAsync();

            string? Escudo(Time t) => string.IsNullOrEmpty(t.EscudoUrl) ? null : ImagemUrl(t.EscudoUrl);
            // Lado de cada time da API: o mandante desta partida é "casa", mesmo quando
            // naquele confronto ele jogou fora
            string Lado(int idApi) => idApi == casa.IdApi ? "casa" : "visitante";
            string Nome(AfTeam t) => t.Id == casa.IdApi ? casa.Nome : t.Id == visitante.IdApi ? visitante.Nome : ApiFootballService.TraduzirNomeClube(t.Name);

            int vitoriasCasa = 0, vitoriasVisitante = 0, empates = 0;
            var jogos = anteriores.Select(f =>
            {
                string vencedor = f.Teams.Home.Winner == true ? Lado(f.Teams.Home.Id)
                                : f.Teams.Away.Winner == true ? Lado(f.Teams.Away.Id)
                                : "empate";
                if (vencedor == "casa") vitoriasCasa++;
                else if (vencedor == "visitante") vitoriasVisitante++;
                else empates++;

                return new
                {
                    data = f.Fixture.Date.HasValue ? DateHelper.FormatarData(f.Fixture.Date.Value.UtcDateTime, "dd/MM/yyyy") : null,
                    competicao = nomesCompeticoes.FirstOrDefault(c => c.IdApi == f.League.Id)?.Nome ?? f.League.Name,
                    mandante = new { nome = Nome(f.Teams.Home), lado = Lado(f.Teams.Home.Id) },
                    visitante = new { nome = Nome(f.Teams.Away), lado = Lado(f.Teams.Away.Id) },
                    placarMandante = f.Goals.Home,
                    placarVisitante = f.Goals.Away,
                    penaltisMandante = f.Score.Penalty.Home,
                    penaltisVisitante = f.Score.Penalty.Away,
                    prorrogacao = f.Fixture.Status.Short == "AET",
                    vencedor
                };
            }).ToList();

            return Json(new
            {
                casa = new { nome = casa.Nome, escudo = Escudo(casa), vitorias = vitoriasCasa },
                visitante = new { nome = visitante.Nome, escudo = Escudo(visitante), vitorias = vitoriasVisitante },
                empates,
                jogos
            });
        }

        // GET: Jogos/PreJogo/5 — resumo pré-jogo (V/E/D, forma, destaques, observações)
        // dos dois times, calculado a partir do banco local (sem depender da API externa).
        [HttpGet]
        public async Task<IActionResult> PreJogo(int id)
        {
            var dados = await _paineis.PreJogoAsync(id, ImagemUrl);
            return dados == null ? NotFound() : Json(dados);
        }

        // GET: Jogos/Indisponiveis/5 — aba Indisponíveis do modal Pré-jogo.
        //
        // Lê só o banco: a busca na api-football acontece no "Reimportar dados", junto
        // com a escalação (ver ApiFootballService.AtualizarIndisponiveisAsync). Abrir o
        // modal não gasta chamada da API, e por isso pode ser aberto quantas vezes o
        // analista quiser durante a preparação do jogo.
        [HttpGet]
        public async Task<IActionResult> Indisponiveis(int id)
        {
            var jogo = await _context.Jogos
                .AsNoTracking()
                .Include(j => j.TimeCasa)
                .Include(j => j.TimeVisitante)
                .FirstOrDefaultAsync(j => j.Id == id);

            if (jogo == null) return NotFound();

            var lista = await _context.JogosIndisponiveis
                .AsNoTracking()
                .Include(i => i.Jogador)
                .Where(i => i.JogoId == id && (i.Jogador == null || !i.Jogador.Falecido))
                .ToListAsync();

            object Lado(int timeId, Time? time) => new
            {
                time = time?.Nome,
                escudo = string.IsNullOrWhiteSpace(time?.EscudoUrl) ? null : ImagemUrl(time!.EscudoUrl!),
                jogadores = lista
                    .Where(i => i.TimeId == timeId)
                    // Quem está fora antes de quem é dúvida, e dentro de cada grupo por
                    // nome: a primeira coisa que o analista procura é o desfalque certo.
                    .OrderBy(i => IndisponibilidadeHelper.EhDuvida(i.Tipo))
                    .ThenBy(i => i.Jogador != null ? i.Jogador.Nome : i.Nome)
                    .Select(i => new
                    {
                        jogadorId = i.JogadorId,
                        // Vinculado ao cadastro: vale o nosso nome, o mesmo que aparece
                        // no campinho do Analisar. Sem vínculo, o nome da fonte.
                        nome = i.Jogador != null ? i.Jogador.Nome : i.Nome,
                        foto = string.IsNullOrWhiteSpace(i.FotoUrl) ? null : ImagemUrl(i.FotoUrl!),
                        duvida = IndisponibilidadeHelper.EhDuvida(i.Tipo),
                        situacao = IndisponibilidadeHelper.Tipo(i.Tipo),
                        categoria = IndisponibilidadeHelper.Categoria(i.Motivo),
                        motivo = IndisponibilidadeHelper.Motivo(i.Motivo),
                    })
                    .ToList()
            };

            return Json(new
            {
                casa = Lado(jogo.TimeCasaId, jogo.TimeCasa),
                visitante = Lado(jogo.TimeVisitanteId, jogo.TimeVisitante),
                atualizadoEm = lista.Count > 0
                    ? lista.Max(i => i.AtualizadoEm).ToLocalTime().ToString("dd/MM/yyyy HH:mm")
                    : null,
            });
        }

        // GET: Jogos/MomentoJogadores/5 — aba Momento do modal Pré-jogo: quem entra na
        // lista, sem tocar no FotMob. Titulares = a última escalação registrada de cada
        // time (a mesma do match-up); o resto do elenco vem como banco. O resumo de
        // cada um é pedido depois, jogador a jogador, em /Jogos/MomentoJogador.
        [HttpGet]
        public async Task<IActionResult> MomentoJogadores(int id, [FromServices] PermissaoAdmin permissao)
        {
            var uid = _userManager.GetUserId(User);

            var jogo = await _context.Jogos
                .AsNoTracking()
                .Include(j => j.TimeCasa)
                .Include(j => j.TimeVisitante)
                .FirstOrDefaultAsync(j => j.Id == id);

            if (jogo == null) return NotFound();

            object Jogador(Jogador j, string? posicao) => new
            {
                id = j.Id,
                nome = j.Nome,
                numero = j.NumeroCamisa,
                sigla = PosicaoJogadorHelper.Sigla(posicao ?? j.Posicao),
                foto = string.IsNullOrEmpty(j.FotoUrl) ? null : ImagemUrl(j.FotoUrl),
                sincronizado = j.IdApi != null || (_fotmob.Ativo && j.IdFotMob != null),
            };

            async Task<object> Lado(int timeId, Time? time, bool esquerda)
            {
                var t = await MatchUpHelper.MontarTimeAsync(_context, timeId, esquerda, uid);
                return new
                {
                    time = time?.Nome,
                    escudo = string.IsNullOrWhiteSpace(time?.EscudoUrl) ? null : ImagemUrl(time!.EscudoUrl!),
                    escalacaoDe = t?.JogoOrigem?.Data == null ? null : DateHelper.FormatarData(t.JogoOrigem.Data, "dd/MM/yyyy"),
                    titulares = t?.Escalacao.Select(e => Jogador(e.Jogador, e.Posicao)).ToList() ?? new List<object>(),
                    reservas = t?.Elenco.Where(j => !j.Aposentado).OrderBy(j => j.Nome)
                        .Select(j => Jogador(j, null)).ToList() ?? new List<object>(),
                };
            }

            return Json(new
            {
                podeVincular = _fotmob.Ativo && await permissao.EhAdminAsync(),
                casa = await Lado(jogo.TimeCasaId, jogo.TimeCasa, esquerda: true),
                visitante = await Lado(jogo.TimeVisitanteId, jogo.TimeVisitante, esquerda: false),
            });
        }

        // GET: Jogos/MomentoJogador/123?jogoId=5 — resumo "como chega ao jogo" de UM
        // jogador (o id é do jogador; jogoId só serve para achar o desfalque dele neste
        // jogo). Vem da api-football pelo IdApi — o FotMob passou a responder 401 em
        // dez/2026 e só sobra como fallback de quem não tem IdApi. A aba pede um por vez.
        [HttpGet]
        public async Task<IActionResult> MomentoJogador(int id, int? jogoId, CancellationToken ct)
        {
            var ids = await _context.Jogadores
                .AsNoTracking()
                .Where(j => j.Id == id)
                .Select(j => new { j.IdApi, j.IdFotMob })
                .FirstOrDefaultAsync(ct);

            MomentoJogadorViewModel vm;
            if (ids?.IdApi is long idApi)
                vm = await _apiPerfil.MomentoAsync(idApi, id, jogoId, ct);
            else if (_fotmob.Ativo && ids?.IdFotMob is long externo)
                vm = await _fotmobPerfil.MomentoAsync(externo, ct);
            else
                return Json(new MomentoJogadorViewModel { Erro = "Não sincronizado." });

            // Escudos e símbolos da api-football passam pelo proxy de mídia.
            string? Proxy(string? url) => string.IsNullOrWhiteSpace(url) ? null : ImagemUrl(url);
            vm.ClubeEscudoUrl = Proxy(vm.ClubeEscudoUrl);
            if (vm.Temporada != null) vm.Temporada.LigaLogoUrl = Proxy(vm.Temporada.LigaLogoUrl);
            foreach (var g in vm.Jogos)
            {
                g.CompeticaoLogoUrl = Proxy(g.CompeticaoLogoUrl);
                g.AdversarioEscudoUrl = Proxy(g.AdversarioEscudoUrl);
            }

            return Json(vm);
        }

        // GET: Jogos/MomentoCandidatos/123?termo=... — busca de candidatos para vincular o
        // jogador sem sair da aba Momento. Mesma busca e mesma sugestão de termo da tela
        // /Jogadores/VincularEstatisticas; quem escolhe continua sendo uma pessoa, pelos
        // mesmos motivos (homônimos). A foto de cada candidato ajuda a conferir.
        [HttpGet]
        [Authorize(Policy = "Admin")]
        public async Task<IActionResult> MomentoCandidatos(int id, string? termo, CancellationToken ct)
        {
            var nome = await _context.Jogadores.AsNoTracking()
                .Where(j => j.Id == id).Select(j => j.Nome).FirstOrDefaultAsync(ct);
            if (nome == null) return NotFound();

            termo = string.IsNullOrWhiteSpace(termo) ? JogadoresController.TermoSugerido(nome) : termo.Trim();

            var candidatos = (await _fotmob.BuscarJogadoresAsync(termo, ct))
                .Select(c => new
                {
                    id = c.Id,
                    nome = c.Nome,
                    time = c.Time,
                    foto = Url.Action("FotoJogador", "MediaProxy", new { id = c.Id }),
                });

            return Json(new { termo, candidatos });
        }

        public class MomentoVincularRequest
        {
            public long IdExterno { get; set; }
        }

        // POST: Jogos/MomentoVincular/123 — grava o vínculo escolhido na aba Momento. É o
        // mesmo efeito do POST de /Jogadores/VincularEstatisticas, só que respondendo JSON
        // para a aba carregar o resumo na hora.
        [HttpPost]
        [Authorize(Policy = "Admin")]
        public async Task<IActionResult> MomentoVincular(int id, [FromBody] MomentoVincularRequest req, CancellationToken ct)
        {
            if (req.IdExterno <= 0) return BadRequest();

            var jogador = await _context.Jogadores.FirstOrDefaultAsync(j => j.Id == id, ct);
            if (jogador == null) return NotFound();

            jogador.IdFotMob = req.IdExterno;
            await _context.SaveChangesAsync(ct);

            return Json(new { ok = true });
        }

        // GET: Jogos/MatchUpPreJogo/5 — aba Match-up do modal Pré-jogo.
        // Mesmo esquema da aba Match Up de /Relatorios (via MatchUpHelper): última
        // escalação titular registrada de cada time no campo horizontal compartilhado,
        // com o restante do elenco no banco. Somente visual — nada é salvo.
        [HttpGet]
        public async Task<IActionResult> MatchUpPreJogo(int id)
        {
            var uid = _userManager.GetUserId(User);

            var jogo = await _context.Jogos
                .AsNoTracking()
                .Include(j => j.TimeCasa)
                .Include(j => j.TimeVisitante)
                .FirstOrDefaultAsync(j => j.Id == id);

            if (jogo == null) return NotFound();

            var t1 = await MatchUpHelper.MontarTimeAsync(_context, jogo.TimeCasaId, esquerda: true, uid);
            var t2 = await MatchUpHelper.MontarTimeAsync(_context, jogo.TimeVisitanteId, esquerda: false, uid);

            // Média, gols e assistências de cada jogador na competição/temporada DESTE
            // jogo, para o card do match-up mostrar como o cara vem no campeonato.
            var jogadorIds = new[] { t1, t2 }
                .Where(t => t != null)
                .SelectMany(t => t!.Escalacao.Select(e => e.Jogador.Id).Concat(t.Elenco.Select(j => j.Id)))
                .Distinct()
                .ToList();
            var desempenhos = await DesempenhosNaCompeticaoAsync(jogo, jogadorIds, uid);

            var inv = CultureInfo.InvariantCulture;

            DesempenhoNaCompeticao Desempenho(int jogadorId) =>
                desempenhos.TryGetValue(jogadorId, out var d) ? d : DesempenhoNaCompeticao.Vazio;
            string? Foto(string? fotoUrl) => string.IsNullOrEmpty(fotoUrl) ? null : ImagemUrl(fotoUrl);

            object? Map(MatchUpTimeViewModel? t) => t == null ? null : new
            {
                nome = t.Time.Nome,
                escudo = string.IsNullOrEmpty(t.Time.EscudoUrl)
                    ? null
                    : Url.Action("Imagem", "MediaProxy", new { url = t.Time.EscudoUrl }),
                adversario = t.JogoOrigemEhCasa ? t.JogoOrigem?.TimeVisitante?.Nome : t.JogoOrigem?.TimeCasa?.Nome,
                data = t.JogoOrigem?.Data == null ? null : DateHelper.FormatarData(t.JogoOrigem.Data, "dd/MM/yyyy"),
                escalacao = t.Escalacao.Select(e => new
                {
                    id = e.Jogador.Id,
                    numero = e.Jogador.NumeroCamisa?.ToString() ?? "",
                    nome = e.Jogador.Nome,
                    sigla = PosicaoJogadorHelper.Sigla(e.Posicao),
                    foto = Foto(e.Jogador.FotoUrl),
                    media = Desempenho(e.Jogador.Id).Media,
                    gols = Desempenho(e.Jogador.Id).Gols,
                    assistencias = Desempenho(e.Jogador.Id).Assistencias,
                    x = Math.Round(e.PosicaoX, 2),
                    y = Math.Round(e.PosicaoY, 2),
                }),
                elenco = t.Elenco.Select(j => new
                {
                    id = j.Id,
                    numero = j.NumeroCamisa?.ToString() ?? "",
                    nome = j.Nome,
                    sigla = PosicaoJogadorHelper.Sigla(j.Posicao),
                    foto = Foto(j.FotoUrl),
                    media = Desempenho(j.Id).Media,
                    gols = Desempenho(j.Id).Gols,
                    assistencias = Desempenho(j.Id).Assistencias,
                }),
            };

            // Ficha e números do ℹ para quem aparece no campo e no banco: o mapa
            // da tela de análise não cobre o elenco inteiro que o match-up traz.
            var tooltip = await _tooltip.MontarPacoteAsync(
                jogadorIds, jogo, uid ?? string.Empty, url => ImagemUrl(url!));

            return Json(new
            {
                casa = Map(t1),
                visitante = Map(t2),
                nomeCasa = jogo.TimeCasa?.Nome,
                nomeVisitante = jogo.TimeVisitante?.Nome,
                tooltip,
            });
        }

        /// <summary>Números do jogador na competição/temporada do jogo em análise.</summary>
        private sealed record DesempenhoNaCompeticao(double? Media, int Gols, int Assistencias)
        {
            public static readonly DesempenhoNaCompeticao Vazio = new(null, 0, 0);
        }

        // Nota média, gols e assistências de cada jogador na mesma competição/temporada
        // do jogo. A média sai pela régua do resto do sistema: nota manual do usuário
        // quando existe, senão a automática do motor escolhido em /CriteriosNota sobre
        // a estatística importada (ver PerfilJogadorService/EquipeDaRodada).
        private async Task<Dictionary<int, DesempenhoNaCompeticao>> DesempenhosNaCompeticaoAsync(
            Jogo jogo, IReadOnlyCollection<int> jogadorIds, string? usuarioId)
        {
            var vazio = new Dictionary<int, DesempenhoNaCompeticao>();
            if (jogadorIds.Count == 0) return vazio;

            // Só jogos já terminados: o jogo em análise (e os futuros) não têm nota.
            var jogoIds = await _context.Jogos.AsNoTracking()
                .Where(j => j.CompeticaoId == jogo.CompeticaoId
                         && j.Temporada == jogo.Temporada
                         && j.Id != jogo.Id
                         && j.PlacarCasa != null && j.PlacarVisitante != null)
                .Select(j => j.Id)
                .ToListAsync();

            if (jogoIds.Count == 0) return vazio;

            var notas = await _context.Notas.AsNoTracking()
                // Detalhes: o piso de merecimento conta os chips verdes x vermelhos.
                .Include(n => n.Detalhes)
                .Where(n => jogoIds.Contains(n.JogoId) && n.UsuarioId == usuarioId
                         && jogadorIds.Contains(n.JogadorId))
                .ToListAsync();

            // Minutos > 0 exclui o relacionado que não entrou: ele receberia a nota
            // base e puxaria a média de quem jogou pra baixo.
            var estatisticas = await _context.EstatisticasJogador.AsNoTracking()
                .Where(e => jogoIds.Contains(e.JogoId) && e.Minutos > 0
                         && jogadorIds.Contains(e.JogadorId))
                .ToListAsync();

            // Gols (sem contra) e assistências nos mesmos jogos.
            var gols = await _context.Gols.AsNoTracking()
                .Where(g => jogoIds.Contains(g.JogoId) && !g.Contra && jogadorIds.Contains(g.JogadorId))
                .GroupBy(g => g.JogadorId)
                .Select(grp => new { JogadorId = grp.Key, Total = grp.Count() })
                .ToDictionaryAsync(x => x.JogadorId, x => x.Total);

            var assistencias = await _context.Assistencias.AsNoTracking()
                .Where(a => jogoIds.Contains(a.JogoId) && jogadorIds.Contains(a.JogadorId))
                .GroupBy(a => a.JogadorId)
                .Select(grp => new { JogadorId = grp.Key, Total = grp.Count() })
                .ToDictionaryAsync(x => x.JogadorId, x => x.Total);

            if (notas.Count == 0 && estatisticas.Count == 0 && gols.Count == 0 && assistencias.Count == 0)
                return vazio;

            var criterios = CriteriosNotaHelper.MergeCriterios(
                await _context.CriteriosNota.Where(c => c.UsuarioId == null).ToListAsync(),
                await _context.CriteriosNota.Where(c => c.UsuarioId == usuarioId).ToListAsync());

            var lados = await LadoJogadorHelper.CarregarAsync(_context, jogoIds, usuarioId);
            var contextos = await ContextoNotaHelper.CarregarAsync(_context, jogoIds, usuarioId, lados);
            var calculadora = await NotaAutomaticaHelper.CarregarAsync(
                _context, jogoIds, usuarioId, criterios, lados, contextos);

            var porJogador = new Dictionary<int, List<double>>();
            void Somar(int jogadorId, double nota)
            {
                if (!porJogador.TryGetValue(jogadorId, out var lista))
                    porJogador[jogadorId] = lista = new List<double>();
                lista.Add(nota);
            }

            var comNotaManual = new HashSet<(int JogadorId, int JogoId)>();
            foreach (var n in notas)
            {
                comNotaManual.Add((n.JogadorId, n.JogoId));
                Somar(n.JogadorId, n.NotaManual.HasValue
                    ? Math.Round(Math.Max(0, Math.Min(10, n.NotaManual.Value)), 2)
                    : CriteriosNotaHelper.NotaFinal(n.Valor, criterios,
                        ContextoNotaHelper.De(contextos, n.JogadorId, n.JogoId) with
                        {
                            Acoes = CriteriosNotaHelper.ContarAcoes(n.Detalhes)
                        }));
            }

            foreach (var e in estatisticas)
            {
                if (comNotaManual.Contains((e.JogadorId, e.JogoId))) continue;
                Somar(e.JogadorId, calculadora.De(e).Nota);
            }

            return porJogador.Keys.Concat(gols.Keys).Concat(assistencias.Keys).Distinct()
                .ToDictionary(id => id, id => new DesempenhoNaCompeticao(
                    porJogador.TryGetValue(id, out var notasDoJogador) && notasDoJogador.Count > 0
                        ? Math.Round(notasDoJogador.Average(), 1)
                        : (double?)null,
                    gols.TryGetValue(id, out var g) ? g : 0,
                    assistencias.TryGetValue(id, out var a) ? a : 0));
        }

        // GET: Jogos/PosJogo/5 — resumo pós-jogo (placar, notas dos jogadores,
        // observações digitadas na partida e estatísticas), no estilo do modal Pré-jogo.
        // Abrir o pós-jogo também grava as curiosidades novas nas anotações dos
        // jogadores e clubes do usuário (categoria "Curiosidade").
        [HttpGet]
        public async Task<IActionResult> PosJogo(int id)
        {
            var usuarioId = _userManager.GetUserId(User);
            var dados = await _paineis.PosJogoAsync(id, usuarioId, ImagemUrl, registrarCuriosidades: usuarioId != null);
            return dados == null ? NotFound() : Json(dados);
        }

        // GET: Jogos/Momentum/5 — aba Momentum do pós-jogo, carregada só quando a aba
        // é aberta (a busca no FotMob pode demorar; ver MomentumJogoService).
        [HttpGet]
        public async Task<IActionResult> Momentum(int id, CancellationToken ct)
        {
            var dados = await _momentum.MontarAsync(id, _userManager.GetUserId(User), ct);
            return dados == null ? NotFound() : Json(dados);
        }
    }
}
