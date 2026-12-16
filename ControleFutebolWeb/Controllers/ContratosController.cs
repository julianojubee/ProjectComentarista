using ControleFutebolWeb.Data;
using ControleFutebolWeb.Models;
using ControleFutebolWeb.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace ControleFutebolWeb.Controllers
{
    // Contratos acabando: quem está ou vai ficar livre e quem já pode assinar
    // pré-contrato. Só lê o que o Transfermarkt trouxe (Jogador.ContratoAte e
    // Jogador.ValorMercado); jogador sem data de contrato não aparece.
    [Authorize]
    public class ContratosController : Controller
    {
        private const int PorPagina = 50;

        private static readonly Dictionary<string, string> Prazos = new()
        {
            ["encerrado"] = "Já encerrado",
            ["1mes"] = "Até 1 mês ou encerrado",
            ["6meses"] = "Até 6 meses",
            ["1ano"] = "Até 1 ano",
            ["mais1ano"] = "Mais de 1 ano",
        };

        private readonly FutebolContext _context;

        public ContratosController(FutebolContext context)
        {
            _context = context;
        }

        // GET: /Contratos?ligaId=1&timeId=2&prazo=6meses&ordem=valor_desc&pagina=1
        public async Task<IActionResult> Index(int? ligaId, int? timeId, string? prazo, string? ordem, int pagina = 1)
        {
            var fusoBrasil = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
            var hoje = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, fusoBrasil));
            var em1Mes = hoje.AddMonths(1);
            var em6Meses = hoje.AddMonths(6);
            var em1Ano = hoje.AddYears(1);

            if (prazo == null || !Prazos.ContainsKey(prazo)) prazo = null;

            var query = _context.Jogadores.AsNoTracking()
                .Where(j => j.ContratoAte != null && !j.Aposentado);

            // Combos: só ligas e times que têm algum contrato conhecido.
            var times = await _context.Times.AsNoTracking()
                .Where(t => query.Any(j => j.TimeId == t.Id))
                .OrderBy(t => t.Nome)
                .Select(t => new { t.Id, t.Nome })
                .ToListAsync();
            var timesPorLiga = await TimesPorLigaAsync();
            var idsTimes = times.Select(t => t.Id).ToHashSet();
            var idsLigas = timesPorLiga.Where(l => l.Value.Overlaps(idsTimes)).Select(l => l.Key).ToList();
            var ligas = await _context.Competicoes.AsNoTracking()
                .Where(c => idsLigas.Contains(c.Id))
                .OrderByDescending(c => c.TopTier).ThenBy(c => c.Nome)
                .Select(c => new { c.Id, c.Nome })
                .ToListAsync();

            if (ligaId.HasValue && !idsLigas.Contains(ligaId.Value)) ligaId = null;
            if (ligaId.HasValue)
            {
                var daLiga = timesPorLiga[ligaId.Value];
                times = times.Where(t => daLiga.Contains(t.Id)).ToList();
                query = query.Where(j => daLiga.Contains(j.TimeId));
            }

            // Trocou de liga com um time de outra escolhido: vale a liga.
            if (timeId.HasValue && times.All(t => t.Id != timeId)) timeId = null;
            if (timeId.HasValue)
                query = query.Where(j => j.TimeId == timeId);

            var vermelhos = await query.CountAsync(j => j.ContratoAte <= em1Mes);
            var ate6Meses = await query.CountAsync(j => j.ContratoAte <= em6Meses);
            var todos = await query.CountAsync();

            query = prazo switch
            {
                "encerrado" => query.Where(j => j.ContratoAte < hoje),
                "1mes" => query.Where(j => j.ContratoAte <= em1Mes),
                "6meses" => query.Where(j => j.ContratoAte <= em6Meses),
                "1ano" => query.Where(j => j.ContratoAte <= em1Ano),
                "mais1ano" => query.Where(j => j.ContratoAte > em1Ano),
                _ => query
            };

            // Sem valor de mercado vai sempre para o fim, nas duas direções.
            var ordenada = ordem switch
            {
                "contrato_desc" => query.OrderByDescending(j => j.ContratoAte)
                    .ThenBy(j => j.ValorMercado == null).ThenByDescending(j => j.ValorMercado),
                "valor_desc" => query.OrderBy(j => j.ValorMercado == null).ThenByDescending(j => j.ValorMercado)
                    .ThenBy(j => j.ContratoAte),
                "valor" => query.OrderBy(j => j.ValorMercado == null).ThenBy(j => j.ValorMercado)
                    .ThenBy(j => j.ContratoAte),
                // Vermelhos, depois amarelos, depois o resto; em cada cor, os mais caros primeiro.
                "acabando_valor" => query
                    .OrderBy(j => j.ContratoAte <= em1Mes ? 0 : j.ContratoAte <= em6Meses ? 1 : 2)
                    .ThenBy(j => j.ValorMercado == null).ThenByDescending(j => j.ValorMercado)
                    .ThenBy(j => j.ContratoAte),
                _ => query.OrderBy(j => j.ContratoAte)
                    .ThenBy(j => j.ValorMercado == null).ThenByDescending(j => j.ValorMercado)
            };
            if (ordem is not ("contrato_desc" or "valor_desc" or "valor" or "acabando_valor")) ordem = "contrato";

            var total = await query.CountAsync();
            var totalPaginas = Math.Max(1, (int)Math.Ceiling(total / (double)PorPagina));
            pagina = Math.Clamp(pagina, 1, totalPaginas);

            return View(new ContratosViewModel
            {
                Itens = await ordenada.ThenBy(j => j.Nome).ThenBy(j => j.Id)
                    .Include(j => j.Time)
                    .Skip((pagina - 1) * PorPagina).Take(PorPagina)
                    .ToListAsync(),
                Hoje = hoje,
                LigaId = ligaId,
                TimeId = timeId,
                Prazo = prazo,
                Ordem = ordem,
                Ligas = new SelectList(ligas, "Id", "Nome", ligaId),
                Times = new SelectList(times, "Id", "Nome", timeId),
                Prazos = new SelectList(Prazos, "Key", "Value", prazo),
                QtdVermelho = vermelhos,
                QtdAmarelo = ate6Meses - vermelhos,
                QtdNormal = todos - ate6Meses,
                Pagina = pagina,
                TotalPaginas = totalPaginas,
                Total = total,
                PorPagina = PorPagina,
            });
        }

        /// <summary>
        /// Clubes de cada liga (pontos corridos), pela temporada mais recente com jogos:
        /// o time não guarda a liga dele, e quem foi rebaixado não pode continuar nela.
        /// </summary>
        private async Task<Dictionary<int, HashSet<int>>> TimesPorLigaAsync()
        {
            var jogos = _context.Jogos.AsNoTracking()
                .Where(j => !j.Competicao!.EhSelecaoNacional
                    && (j.Competicao.Tipo == "PONTOS_CORRIDOS" || j.Competicao.Fases.Any(f => f.Tipo == "PONTOS_CORRIDOS")));

            var participacoes = await jogos.Select(j => new { j.CompeticaoId, j.Temporada, TimeId = j.TimeCasaId })
                .Union(jogos.Select(j => new { j.CompeticaoId, j.Temporada, TimeId = j.TimeVisitanteId }))
                .ToListAsync();

            return participacoes.GroupBy(p => p.CompeticaoId).ToDictionary(g => g.Key, g =>
            {
                var ultima = g.Max(p => p.Temporada);
                return g.Where(p => p.Temporada == ultima).Select(p => p.TimeId).ToHashSet();
            });
        }
    }
}
