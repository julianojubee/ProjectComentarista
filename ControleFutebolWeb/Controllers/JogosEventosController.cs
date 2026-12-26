using ControleFutebolWeb.Data;
using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ControleFutebolWeb.Controllers
{
    /// <summary>
    /// Eventos de uma partida em /Jogos/Analisar: gols, cartões, placar e a marcação
    /// de "analisado". Tudo por AJAX a partir de analisar.js.
    ///
    /// Rota "Jogos/[action]/{id?}" preserva as URLs originais (/Jogos/RegistrarGol,
    /// /Jogos/RemoverGol/5 ...), escritas literalmente no JS.
    /// </summary>
    [Route("Jogos/[action]/{id?}")]
    public class JogosEventosController : Controller
    {
        private readonly FutebolContext _context;
        private readonly UserManager<ApplicationUser> _userManager;

        public JogosEventosController(FutebolContext context, UserManager<ApplicationUser> userManager)
        {
            _context = context;
            _userManager = userManager;
        }

        /// <summary>
        /// Retorna gols e cartões de um jogo para popular a timeline.
        /// GET /Jogos/BuscarEventos?jogoId=X
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> BuscarEventos(int jogoId)
        {
            var jogo = await _context.Jogos
                .Include(j => j.TimeCasa)
                .Include(j => j.TimeVisitante)
                .FirstOrDefaultAsync(j => j.Id == jogoId);

            if (jogo == null) return NotFound(new { erro = "Jogo não encontrado." });

            var gols = await _context.Gols
                .Include(g => g.Jogador)
                .Where(g => g.JogoId == jogoId)
                .OrderBy(g => g.Minuto)
                .ToListAsync();

            var assistencias = await _context.Assistencias
                .Include(a => a.Jogador)
                .Where(a => a.JogoId == jogoId)
                .ToListAsync();

            var cartoes = await _context.Cartoes
                .Include(c => c.Jogador)
                .Where(c => c.JogoId == jogoId)
                .OrderBy(c => c.Minuto)
                .ToListAsync();

            // Lado de quem entrou em campo neste jogo — o gol segue a escalação, não o
            // clube atual do cadastro (que muda quando o jogador é transferido).
            var escalacoes = await LadoJogadorHelper
                .EscalacoesDosEventos(_context, new[] { jogoId },
                    gols.Select(g => g.JogadorId)
                        .Concat(assistencias.Select(a => a.JogadorId))
                        .Concat(cartoes.Select(c => c.JogadorId)))
                .ToListAsync();

            var substituicoes = await _context.Substituicoes
                .Include(s => s.JogadorEntrou)
                .Include(s => s.JogadorSaiu)
                .Where(s => s.JogoId == jogoId)
                .OrderBy(s => s.Minuto)
                .ToListAsync();

            var penaltisPerdidos = await _context.PenaltisPerdidos
                .Include(p => p.Jogador)
                .Where(p => p.JogoId == jogoId)
                .OrderBy(p => p.Minuto)
                .ToListAsync();

            var penaltisDisputa = await _context.PenaltisDisputa
                .Include(p => p.Jogador)
                .Where(p => p.JogoId == jogoId)
                .OrderBy(p => p.Ordem)
                .ToListAsync();

            var ladosEscalacao = LadoJogadorHelper.Montar(escalacoes);

            var resultado = new
            {
                placarCasa = jogo.PlacarCasa,
                placarVis = jogo.PlacarVisitante,
                penaltisCasa = jogo.PenaltisCasa,
                penaltisVis = jogo.PenaltisVisitante,

                // Lado e assistência saem do GolResumoHelper — a mesma regra que a tela
                // Jogos/Hoje usa para montar o placar dos cards.
                gols = GolResumoHelper.Montar(jogo, gols, assistencias, escalacoes).Select(g => new
                {
                    id = g.Id,
                    minuto = g.Minuto,
                    jogadorId = g.JogadorId,
                    nomeJogador = g.NomeJogador,
                    nomeAssistencia = g.NomeAssistencia,
                    contra = g.Contra,
                    timeCasaId = g.EhCasa ? (int?)jogo.TimeCasaId : null
                }),

                cartoes = cartoes.Select(c => new
                {
                    id = c.Id,
                    minuto = c.Minuto,
                    tipo = c.Tipo,
                    jogadorId = c.JogadorId,
                    nomeJogador = c.Jogador?.Nome,
                    // Mesmo critério de lado dos gols: escalação do jogo primeiro.
                    timeCasaId = LadoJogadorHelper.EhDoTimeDaCasa(c.Jogador, jogo, ladosEscalacao)
                        ? (int?)jogo.TimeCasaId : null
                }),

                substituicoes = substituicoes.Select(s => new
                {
                    id = s.Id,
                    minuto = s.Minuto,
                    entrouId = s.JogadorEntrouId,
                    saiuId = s.JogadorSaiuId,
                    nomeEntrou = s.JogadorEntrou?.Nome,
                    nomeSaiu = s.JogadorSaiu?.Nome,
                    timeCasaId = s.IsTimeCasa ? (int?)jogo.TimeCasaId : null
                }),

                penaltisPerdidos = penaltisPerdidos.Select(p => new
                {
                    id = p.Id,
                    minuto = p.Minuto,
                    jogadorId = p.JogadorId,
                    nomeJogador = p.Jogador?.Nome,
                    timeCasaId = p.IsTimeCasa ? (int?)jogo.TimeCasaId : null
                }),

                penaltisDisputa = penaltisDisputa.Select(p => new
                {
                    id = p.Id,
                    ordem = p.Ordem,
                    nomeJogador = p.Jogador?.Nome,
                    convertido = p.Convertido,
                    isCasa = p.IsTimeCasa
                })
            };

            return Ok(resultado);
        }

        public class RegistrarGolRequest
        {
            public int JogoId { get; set; }
            public int JogadorId { get; set; }
            public int? AssistenciaJogadorId { get; set; }
            public int Minuto { get; set; }
            public int Acrescimo { get; set; }
            public bool Contra { get; set; }
            public bool IsTimeCasa { get; set; }
        }

        /// <summary>
        /// Registra um gol manualmente.
        /// POST /Jogos/RegistrarGol
        /// </summary>
        [HttpPost]
        public async Task<IActionResult> RegistrarGol([FromBody] RegistrarGolRequest req)
        {
            if (req.JogadorId <= 0) return BadRequest(new { erro = "Jogador inválido." });

            var jogo = await _context.Jogos.FindAsync(req.JogoId);
            if (jogo == null) return NotFound(new { erro = "Jogo não encontrado." });

            // Gol contra conta para o adversário de quem marcou.
            bool contaParaCasa = req.IsTimeCasa != req.Contra;

            // Sem placar gravado (gols importados, jogo em andamento) a conta parte dos
            // gols já lançados. Consulta antes de incluir o novo, para não contá-lo duas vezes.
            var golsLancados = new List<GolResumo>();
            if ((contaParaCasa ? jogo.PlacarCasa : jogo.PlacarVisitante) == null)
            {
                var gols = await _context.Gols.AsNoTracking()
                    .Include(g => g.Jogador)
                    .Where(g => g.JogoId == jogo.Id)
                    .ToListAsync();
                var escalacoes = await LadoJogadorHelper
                    .EscalacoesDosEventos(_context, new[] { jogo.Id }, gols.Select(g => g.JogadorId))
                    .ToListAsync();
                golsLancados = GolResumoHelper.Montar(jogo, gols, Array.Empty<Assistencia>(), escalacoes);
            }

            var gol = new Gol
            {
                JogoId = req.JogoId,
                JogadorId = req.JogadorId,
                Minuto = req.Minuto,
                Contra = req.Contra
            };
            _context.Gols.Add(gol);

            if (req.AssistenciaJogadorId.HasValue && req.AssistenciaJogadorId > 0 && !req.Contra)
            {
                _context.Assistencias.Add(new Assistencia
                {
                    JogoId = req.JogoId,
                    JogadorId = req.AssistenciaJogadorId.Value,
                    Minuto = req.Minuto
                });
            }

            GolResumoHelper.SomarAoPlacar(jogo, golsLancados, contaParaCasa);

            await _context.SaveChangesAsync();

            return Ok(new
            {
                id = gol.Id,
                placarCasa = jogo.PlacarCasa,
                placarVis = jogo.PlacarVisitante
            });
        }

        /// <summary>
        /// Remove um gol e recalcula o placar.
        /// DELETE /Jogos/RemoverGol?id=X
        /// </summary>
        [HttpDelete]
        public async Task<IActionResult> RemoverGol(int id)
        {
            var gol = await _context.Gols
                .Include(g => g.Jogador)
                .Include(g => g.Jogo)
                .FirstOrDefaultAsync(g => g.Id == id);

            if (gol == null) return NotFound(new { erro = "Gol não encontrado." });

            var jogo = gol.Jogo;

            // Lado do autor NAQUELE jogo (escalação), não o clube atual do cadastro: para
            // um jogador transferido depois da partida, o placar era descontado do time
            // errado — e aqui o estrago fica gravado no banco.
            var atuacaoAutor = await LadoJogadorHelper.CarregarLadosAsync(
                _context, new[] { gol.JogoId }, new[] { gol.JogadorId });

            bool autorEhDaCasa = LadoJogadorHelper.EhDoTimeDaCasa(gol.Jogador, jogo, atuacaoAutor);
            // Gol contra conta para o adversário de quem marcou.
            bool contouParaCasa = autorEhDaCasa != gol.Contra;

            GolResumoHelper.DescontarDoPlacar(jogo, contouParaCasa);

            _context.Gols.Remove(gol);

            // Remove a assistência vinculada: mesmo minuto e mesmo lado do autor.
            if (!gol.Contra && gol.Jogador != null)
            {
                var candidatas = await _context.Assistencias
                    .Include(a => a.Jogador)
                    .Where(a => a.JogoId == gol.JogoId && a.Minuto == gol.Minuto && a.Jogador != null)
                    .ToListAsync();

                var atuacoesAssist = await LadoJogadorHelper.CarregarLadosAsync(
                    _context, new[] { gol.JogoId }, candidatas.Select(a => a.JogadorId));

                var assist = candidatas.FirstOrDefault(
                    a => LadoJogadorHelper.EhDoTimeDaCasa(a.Jogador, jogo, atuacoesAssist) == autorEhDaCasa);
                if (assist != null)
                    _context.Assistencias.Remove(assist);
            }

            await _context.SaveChangesAsync();

            return Ok(new
            {
                placarCasa = jogo.PlacarCasa,
                placarVis = jogo.PlacarVisitante
            });
        }

        public class RegistrarCartaoRequest
        {
            public int JogoId { get; set; }
            public int JogadorId { get; set; }
            public int Minuto { get; set; }
            public int Acrescimo { get; set; }
            public string Tipo { get; set; } = "Amarelo"; // "Amarelo" | "Vermelho"
            public bool IsTimeCasa { get; set; }
        }
        /// <summary>
        /// Registra um cartão manualmente.
        /// POST /Jogos/RegistrarCartao
        /// </summary>
        [HttpPost]
        public async Task<IActionResult> RegistrarCartao([FromBody] RegistrarCartaoRequest req)
        {
            if (req.JogadorId <= 0) return BadRequest(new { erro = "Jogador inválido." });

            var cartao = new Cartao
            {
                JogoId = req.JogoId,
                JogadorId = req.JogadorId,
                Minuto = req.Minuto,
                Tipo = req.Tipo
            };
            _context.Cartoes.Add(cartao);
            await _context.SaveChangesAsync();

            return Ok(new { id = cartao.Id });
        }

        /// <summary>
        /// Remove um cartão.
        /// DELETE /Jogos/RemoverCartao?id=X
        /// </summary>
        [HttpDelete]
        public async Task<IActionResult> RemoverCartao(int id)
        {
            var cartao = await _context.Cartoes.FindAsync(id);
            if (cartao == null) return NotFound(new { erro = "Cartão não encontrado." });

            _context.Cartoes.Remove(cartao);
            await _context.SaveChangesAsync();

            return Ok(new { removido = true });
        }

        public class AtualizarPlacarRequest
        {
            public int JogoId { get; set; }
            public int PlacarCasa { get; set; }
            public int PlacarVis { get; set; }
        }
        /// <summary>
        /// Atualiza o placar manualmente (clique nos números do placar).
        /// POST /Jogos/AtualizarPlacar
        /// </summary>
        [HttpPost]
        public async Task<IActionResult> AtualizarPlacar([FromBody] AtualizarPlacarRequest req)
        {
            var jogo = await _context.Jogos.FindAsync(req.JogoId);
            if (jogo == null) return NotFound(new { erro = "Jogo não encontrado." });

            jogo.PlacarCasa = req.PlacarCasa;
            jogo.PlacarVisitante = req.PlacarVis;
            await _context.SaveChangesAsync();

            return Ok(new
            {
                placarCasa = jogo.PlacarCasa,
                placarVis = jogo.PlacarVisitante
            });
        }

        public class MarcarAnalisadoRequest
        {
            public int JogoId { get; set; }
            public int Analisado { get; set; }
        }

        [HttpPost]
        public async Task<IActionResult> MarcarAnalisado([FromBody] MarcarAnalisadoRequest req)
        {
            var jogo = await _context.Jogos.FindAsync(req.JogoId);
            if (jogo == null) return NotFound(new { erro = "Jogo não encontrado." });

            var usuarioId = _userManager.GetUserId(User)!;
            var registro = await _context.JogosAnalisadosUsuario
                .FirstOrDefaultAsync(j => j.JogoId == req.JogoId && j.UsuarioId == usuarioId);

            // NUNCA remove a linha: ela também guarda as Observacoes da escalação
            // final (ver SalvarEscalacao). Remover apagava as observações do usuário
            // ao desmarcar "analisado" — aqui só alternamos o flag Analisado.
            if (registro == null)
                _context.JogosAnalisadosUsuario.Add(new JogoAnalisadoUsuario
                {
                    JogoId = req.JogoId,
                    UsuarioId = usuarioId,
                    Analisado = req.Analisado == 1
                });
            else
                registro.Analisado = req.Analisado == 1;

            await _context.SaveChangesAsync();
            return Ok(new { analisado = req.Analisado });
        }
    }
}
