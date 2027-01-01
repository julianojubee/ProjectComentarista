using System.Globalization;
using ControleFutebolWeb.Data;
using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Models;
using ControleFutebolWeb.Models.ViewModels;
using ControleFutebolWeb.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace ControleFutebolWeb.Controllers
{
    // Contratos acabando: quem está ou vai ficar livre e quem já pode assinar
    // pré-contrato. Contrato e valor são os do Transfermarkt (Jogador.ContratoAte e
    // Jogador.ValorMercado); o desempenho é a nota média do sistema na temporada.
    // Jogador sem data de contrato não aparece. Para o emprestado a data é a da volta ao
    // clube dono, não a de ficar livre: fica fora das cores e tem contagem própria.
    [Authorize]
    public class ContratosController : Controller
    {
        private const int PorPagina = 50;
        // Sem filtro a lista para nos primeiros da ordem escolhida.
        private const int MaximoSemFiltro = 100;

        private static readonly Dictionary<string, string> Prazos = new()
        {
            ["encerrado"] = "Já encerrado",
            ["1mes"] = "Até 1 mês ou encerrado",
            ["6meses"] = "Até 6 meses",
            ["1ano"] = "Até 1 ano",
            ["mais1ano"] = "Mais de 1 ano",
        };

        private static readonly Dictionary<string, string> Vinculos = new()
        {
            ["contrato"] = "Só contratos",
            ["emprestimo"] = "Só empréstimos",
        };

        private static readonly double[] NotasMinimas = { 8, 7.5, 7, 6.5, 6 };
        private static readonly int[] JogosMinimos = { 5, 10, 20, 30 };

        private readonly FutebolContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly DesempenhoTemporadaService _desempenho;

        public ContratosController(FutebolContext context, UserManager<ApplicationUser> userManager,
            DesempenhoTemporadaService desempenho)
        {
            _context = context;
            _userManager = userManager;
            _desempenho = desempenho;
        }

        // GET: /Contratos?regiao=Europa&ligaId=1&timeId=2&prazo=6meses&vinculo=contrato&notaMin=7&jogosMin=10&ordem=desempenho_desc&pagina=1
        public async Task<IActionResult> Index(string? regiao, int? ligaId, int? timeId, string? prazo, string? vinculo,
            double? notaMin, int? jogosMin, string? ordem, int pagina = 1)
        {
            var fusoBrasil = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
            var hoje = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, fusoBrasil));
            var em1Mes = hoje.AddMonths(1);
            var em6Meses = hoje.AddMonths(6);
            var em1Ano = hoje.AddYears(1);

            if (prazo == null || !Prazos.ContainsKey(prazo)) prazo = null;
            if (vinculo == null || !Vinculos.ContainsKey(vinculo)) vinculo = null;
            if (notaMin.HasValue && !NotasMinimas.Contains(notaMin.Value)) notaMin = null;
            if (jogosMin.HasValue && !JogosMinimos.Contains(jogosMin.Value)) jogosMin = null;

            var query = _context.Jogadores.AsNoTracking()
                .SemFalecidos()
                .Where(j => j.ContratoAte != null && !j.Aposentado);

            // Combos: só regiões, ligas e times que têm algum contrato conhecido.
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
                .Select(c => new { c.Id, c.Nome, c.Regiao })
                .ToListAsync();

            // Mesmos blocos da tela de Competições (Brasil, América do Sul, Europa...).
            var regioes = ligas.Select(l => RegiaoCompeticaoHelper.Bloco(l.Regiao)).Distinct()
                .OrderBy(RegiaoCompeticaoHelper.OrdemBloco).ThenBy(r => r)
                .ToList();
            if (regiao == null || !regioes.Contains(regiao)) regiao = null;
            if (regiao != null)
            {
                ligas = ligas.Where(l => RegiaoCompeticaoHelper.Bloco(l.Regiao) == regiao).ToList();
                var daRegiao = ligas.SelectMany(l => timesPorLiga[l.Id]).ToHashSet();
                times = times.Where(t => daRegiao.Contains(t.Id)).ToList();
                query = query.Where(j => daRegiao.Contains(j.TimeId));
            }

            // Trocou de região com uma liga de outra escolhida: vale a região.
            if (ligaId.HasValue && ligas.All(l => l.Id != ligaId)) ligaId = null;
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

            if (ordem is not ("contrato_desc" or "valor_desc" or "valor" or "acabando_valor"
                or "desempenho_desc" or "desempenho")) ordem = "contrato";

            // As notas de todos só são necessárias para filtrar ou ordenar por elas;
            // senão bastam as dos jogadores da página, carregadas no fim.
            var usuarioId = _userManager.GetUserId(User);
            IReadOnlyDictionary<int, DesempenhoTemporada> desempenhos = new Dictionary<int, DesempenhoTemporada>();
            var precisaDeTodos = notaMin.HasValue || jogosMin.HasValue || ordem is "desempenho" or "desempenho_desc";
            if (precisaDeTodos) desempenhos = await _desempenho.CarregarAsync(usuarioId);
            if (notaMin.HasValue || jogosMin.HasValue)
            {
                var aprovados = desempenhos
                    .Where(d => d.Value.NotaMedia >= (notaMin ?? 0) && d.Value.Jogos >= (jogosMin ?? 0))
                    .Select(d => d.Key)
                    .ToList();
                query = query.Where(j => aprovados.Contains(j.Id));
            }

            var vermelhos = await query.CountAsync(j => j.EmprestadoPor == null && j.ContratoAte <= em1Mes);
            var ate6Meses = await query.CountAsync(j => j.EmprestadoPor == null && j.ContratoAte <= em6Meses);
            var contratos = await query.CountAsync(j => j.EmprestadoPor == null);
            var emprestimos = await query.CountAsync(j => j.EmprestadoPor != null);

            if (vinculo != null)
                query = query.Where(j => (j.EmprestadoPor != null) == (vinculo == "emprestimo"));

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
                // Vermelhos, depois amarelos, depois o resto (com os empréstimos); em cada cor, os mais caros primeiro.
                "acabando_valor" => query
                    .OrderBy(j => j.EmprestadoPor != null ? 2 : j.ContratoAte <= em1Mes ? 0 : j.ContratoAte <= em6Meses ? 1 : 2)
                    .ThenBy(j => j.ValorMercado == null).ThenByDescending(j => j.ValorMercado)
                    .ThenBy(j => j.ContratoAte),
                _ => query.OrderBy(j => j.ContratoAte)
                    .ThenBy(j => j.ValorMercado == null).ThenByDescending(j => j.ValorMercado)
            };

            var encontrados = await query.CountAsync();
            var temFiltro = regiao != null || ligaId.HasValue || timeId.HasValue || prazo != null || vinculo != null
                || notaMin.HasValue || jogosMin.HasValue;
            var total = temFiltro ? encontrados : Math.Min(encontrados, MaximoSemFiltro);
            var totalPaginas = Math.Max(1, (int)Math.Ceiling(total / (double)PorPagina));
            pagina = Math.Clamp(pagina, 1, totalPaginas);

            ordenada = ordenada.ThenBy(j => j.Nome).ThenBy(j => j.Id);
            List<Jogador> itens;
            if (ordem is "desempenho" or "desempenho_desc")
            {
                // A nota não está no banco: ordena os ids aqui e busca só os da página.
                // Sem nota vai sempre para o fim; empate segue a ordem por contrato.
                var ids = await ordenada.Select(j => j.Id).ToListAsync();
                var comNota = ids.Where(desempenhos.ContainsKey);
                comNota = ordem == "desempenho"
                    ? comNota.OrderBy(id => desempenhos[id].NotaMedia)
                    : comNota.OrderByDescending(id => desempenhos[id].NotaMedia);
                var daPagina = comNota.Concat(ids.Where(id => !desempenhos.ContainsKey(id)))
                    .Skip((pagina - 1) * PorPagina).Take(PorPagina)
                    .ToList();
                itens = (await query.Where(j => daPagina.Contains(j.Id)).Include(j => j.Time).ToListAsync())
                    .OrderBy(j => daPagina.IndexOf(j.Id))
                    .ToList();
            }
            else
            {
                itens = await ordenada.Include(j => j.Time)
                    .Skip((pagina - 1) * PorPagina).Take(PorPagina)
                    .ToListAsync();
            }

            if (!precisaDeTodos)
                desempenhos = await _desempenho.CarregarParaAsync(usuarioId, itens.Select(j => j.Id).ToList());

            var ptBR = new CultureInfo("pt-BR");
            return View(new ContratosViewModel
            {
                Itens = itens,
                Desempenhos = desempenhos,
                Hoje = hoje,
                Regiao = regiao,
                LigaId = ligaId,
                TimeId = timeId,
                Prazo = prazo,
                Vinculo = vinculo,
                NotaMin = notaMin,
                JogosMin = jogosMin,
                Ordem = ordem,
                Regioes = new SelectList(regioes, regiao),
                Ligas = new SelectList(ligas, "Id", "Nome", ligaId),
                Times = new SelectList(times, "Id", "Nome", timeId),
                Prazos = new SelectList(Prazos, "Key", "Value", prazo),
                Vinculos = new SelectList(Vinculos, "Key", "Value", vinculo),
                // Valor com ponto: é assim que o filtro volta na URL.
                NotasMinimas = NotasMinimas.Select(n => new SelectListItem(
                    $"{n.ToString("0.0", ptBR)} ou mais", n.ToString(CultureInfo.InvariantCulture), n == notaMin)).ToList(),
                JogosMinimos = JogosMinimos.Select(n => new SelectListItem(
                    $"{n} ou mais", n.ToString(), n == jogosMin)).ToList(),
                QtdVermelho = vermelhos,
                QtdAmarelo = ate6Meses - vermelhos,
                QtdNormal = contratos - ate6Meses,
                QtdEmprestimo = emprestimos,
                Pagina = pagina,
                TotalPaginas = totalPaginas,
                Total = total,
                Encontrados = encontrados,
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
