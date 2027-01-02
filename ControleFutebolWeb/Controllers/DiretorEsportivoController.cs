using ControleFutebolWeb.Data;
using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Models.ViewModels;
using ControleFutebolWeb.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace ControleFutebolWeb.Controllers
{
    // Diretor esportivo: o usuário escolhe o clube e o orçamento e recebe as posições
    // mais fracas do elenco e reforços que cabem no bolso. As regras estão em
    // DiretorEsportivoHelper e as consultas em DiretorEsportivoService.
    [Authorize]
    public class DiretorEsportivoController : Controller
    {
        /// <summary>Em milhões de euros; folga sobre a maior compra da história.</summary>
        private const decimal OrcamentoMaximo = 1000;

        private static readonly Dictionary<PrioridadeReforco, string> Prioridades = new()
        {
            [PrioridadeReforco.Equilibrado] = "Equilibrado",
            [PrioridadeReforco.ProntoParaJogar] = "Pronto para jogar",
            [PrioridadeReforco.Promessa] = $"Promessa (até {DiretorEsportivoHelper.IdadePromessa} anos)",
            [PrioridadeReforco.CustoBeneficio] = "Custo-benefício",
        };

        private readonly FutebolContext _context;
        private readonly DiretorEsportivoService _diretor;

        public DiretorEsportivoController(FutebolContext context, DiretorEsportivoService diretor)
        {
            _context = context;
            _diretor = diretor;
        }

        // GET: /DiretorEsportivo?timeId=2&orcamento=5.5&formacao=4-3-3&idadeMax=29&prioridade=Promessa&funcoes=VOL&funcoes=PON
        public async Task<IActionResult> Index(int? timeId, decimal? orcamento, string? formacao, int? idadeMax,
            PrioridadeReforco prioridade = PrioridadeReforco.Equilibrado, [FromQuery] List<string>? funcoes = null,
            CancellationToken ct = default)
        {
            // Só clubes com estatística no período da nota: nos outros não há o que analisar.
            var inicio = DateTime.UtcNow.AddYears(-1);
            var recentes = _context.Jogos.AsNoTracking()
                .Where(j => j.Data >= inicio && !j.Competicao!.EhSelecaoNacional
                    && _context.EstatisticasJogador.Any(e => e.JogoId == j.Id && e.Minutos > 0));
            var times = await _context.Times.AsNoTracking()
                .Where(t => !t.EhSelecao
                    && recentes.Select(j => j.TimeCasaId).Union(recentes.Select(j => j.TimeVisitanteId)).Contains(t.Id))
                .OrderBy(t => t.Nome).Select(t => new { t.Id, t.Nome, t.EscudoUrl }).ToListAsync(ct);

            if (!Enum.IsDefined(prioridade)) prioridade = PrioridadeReforco.Equilibrado;
            if (string.IsNullOrWhiteSpace(formacao)) formacao = null;

            var vm = new DiretorEsportivoViewModel
            {
                TimeId = timeId,
                Orcamento = orcamento,
                Formacao = formacao,
                IdadeMax = idadeMax,
                Prioridade = prioridade,
                Funcoes = (funcoes ?? new()).Where(f => !string.IsNullOrEmpty(f)).Distinct().ToList(),
                Times = new SelectList(times, "Id", "Nome", timeId),
                Formacoes = new SelectList(DiretorEsportivoHelper.FormacoesConhecidas.Order(StringComparer.Ordinal), formacao),
                Prioridades = new SelectList(Prioridades, "Key", "Value", prioridade),
            };

            // Primeira visita: só o formulário.
            if (Request.Query.Count == 0) return View(vm);

            vm.Erro = !ModelState.IsValid ? "Confira os campos: algum valor não é um número válido."
                : times.All(t => t.Id != timeId) ? "Escolha um time da lista."
                : orcamento is not (>= 0.1m and <= OrcamentoMaximo) ? "Informe um orçamento entre 0,1 e 1.000 milhões de euros."
                : idadeMax is < 16 or > 45 ? "A idade máxima vai de 16 a 45 anos."
                : null;
            if (vm.Erro != null) return View(vm);

            try
            {
                vm.Analise = await _diretor.AnalisarAsync(new(timeId!.Value, (long)(orcamento!.Value * 1_000_000), formacao,
                    idadeMax, prioridade, vm.Funcoes.Count > 0 ? vm.Funcoes : null), ct);
            }
            catch (ArgumentException ex)
            {
                // Formação desconhecida ou posição que ela não usa.
                vm.Erro = ex.Message;
                return View(vm);
            }

            vm.Escudo = times.First(t => t.Id == timeId).EscudoUrl;
            var ids = vm.Analise!.Buscas.SelectMany(b => b.Reforcos).Select(r => r.Jogador.Id).ToList();
            vm.Imagens = (await _context.Jogadores.AsNoTracking().Where(j => ids.Contains(j.Id))
                    .Select(j => new { j.Id, j.FotoUrl, j.Time.EscudoUrl }).ToListAsync(ct))
                .ToDictionary(j => j.Id, j => (j.FotoUrl, j.EscudoUrl));
            return View(vm);
        }
    }
}
