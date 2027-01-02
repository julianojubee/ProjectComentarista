using ControleFutebolWeb.Data;
using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Models.ViewModels;
using ControleFutebolWeb.Services;
using ControleFutebolWeb.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace ControleFutebolWeb.Controllers
{
    // Diretor esportivo: o usuário escolhe o clube e o orçamento e recebe as posições
    // mais fracas do elenco, um plano de compras e as opções de cada posição. Pode simular
    // vendas, que entram no orçamento. As regras estão em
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

        // Em meses. Com 6 o jogador já pode assinar pré-contrato.
        private static readonly Dictionary<int, string> PrazosContrato = new()
        {
            [6] = "Vencido ou até 6 meses",
            [12] = "Vencido ou até 1 ano",
        };

        private readonly FutebolContext _context;
        private readonly DiretorEsportivoService _diretor;
        private readonly ObservadosService _observados;
        private readonly UserManager<ApplicationUser> _userManager;

        public DiretorEsportivoController(FutebolContext context, DiretorEsportivoService diretor,
            ObservadosService observados, UserManager<ApplicationUser> userManager)
        {
            _context = context;
            _diretor = diretor;
            _observados = observados;
            _userManager = userManager;
        }

        // GET: /DiretorEsportivo?timeId=2&orcamento=5.5&formacao=4-3-3&idadeMax=29&prioridade=Promessa&funcoes=VOL&funcoes=PON&competicoes=1&competicoes=90&nacionalidades=1&contrato=6&vendas=10&vendas=11
        public async Task<IActionResult> Index([FromQuery] DiretorEsportivoFiltro filtro, CancellationToken ct) =>
            View(await MontarAsync(filtro, ct));

        // GET: /DiretorEsportivo/Relatorio — mesmos parâmetros, numa folha para imprimir ou salvar em PDF
        public async Task<IActionResult> Relatorio([FromQuery] DiretorEsportivoFiltro filtro, CancellationToken ct)
        {
            var vm = await MontarAsync(filtro, ct);
            // Sem análise não há relatório: a tela mostra o formulário e o erro.
            return vm.Analise == null ? Redirect(Url.Action(nameof(Index)) + Request.QueryString) : View(vm);
        }

        private async Task<DiretorEsportivoViewModel> MontarAsync(DiretorEsportivoFiltro filtro, CancellationToken ct)
        {
            var (timeId, orcamento, idadeMax) = (filtro.TimeId, filtro.Orcamento, filtro.IdadeMax);
            // Só clubes com estatística no período da nota: nos outros não há o que analisar.
            var inicio = DateTime.UtcNow.AddYears(-1);
            var recentes = _context.Jogos.AsNoTracking()
                .Where(j => j.Data >= inicio && !j.Competicao!.EhSelecaoNacional
                    && _context.EstatisticasJogador.Any(e => e.JogoId == j.Id && e.Minutos > 0));
            var times = await _context.Times.AsNoTracking()
                .Where(t => !t.EhSelecao
                    && recentes.Select(j => j.TimeCasaId).Union(recentes.Select(j => j.TimeVisitanteId)).Contains(t.Id))
                .OrderBy(t => t.Nome).Select(t => new { t.Id, t.Nome, t.EscudoUrl }).ToListAsync(ct);

            var ligas = await _diretor.LigasAsync(ct);
            var paises = await _diretor.NacionalidadesAsync(ct);

            var prioridade = Enum.IsDefined(filtro.Prioridade) ? filtro.Prioridade : PrioridadeReforco.Equilibrado;
            var formacao = string.IsNullOrWhiteSpace(filtro.Formacao) ? null : filtro.Formacao;

            var vm = new DiretorEsportivoViewModel
            {
                TimeId = timeId,
                Orcamento = orcamento,
                Formacao = formacao,
                IdadeMax = idadeMax,
                Prioridade = prioridade,
                Funcoes = filtro.Funcoes.Where(f => !string.IsNullOrEmpty(f)).Distinct().ToList(),
                Competicoes = filtro.Competicoes.Distinct().ToList(),
                Nacionalidades = filtro.Nacionalidades.Distinct().ToList(),
                Contrato = filtro.Contrato,
                Ligas = ligas,
                Paises = paises,
                Contratos = new SelectList(PrazosContrato, "Key", "Value", filtro.Contrato),
                Times = new SelectList(times, "Id", "Nome", timeId),
                Formacoes = new SelectList(DiretorEsportivoHelper.FormacoesConhecidas.Order(StringComparer.Ordinal), formacao),
                Prioridades = new SelectList(Prioridades, "Key", "Value", prioridade),
            };

            // Primeira visita: só o formulário.
            if (Request.Query.Count == 0) return vm;

            vm.Erro = !ModelState.IsValid ? "Confira os campos: algum valor não é um número válido."
                : times.All(t => t.Id != timeId) ? "Escolha um time da lista."
                : orcamento is not (>= 0.1m and <= OrcamentoMaximo) ? "Informe um orçamento entre 0,1 e 1.000 milhões de euros."
                : idadeMax is < 16 or > 45 ? "A idade máxima vai de 16 a 45 anos."
                : vm.Contrato is int meses && !PrazosContrato.ContainsKey(meses) ? "Escolha um prazo de contrato da lista."
                : vm.Competicoes.Any(id => ligas.All(l => l.Id != id)) ? "Alguma competição escolhida não está mais na lista. Escolha de novo."
                : vm.Nacionalidades.Any(id => paises.All(p => p.Id != id)) ? "Alguma nacionalidade escolhida não está mais na lista. Escolha de novo."
                : null;
            if (vm.Erro != null) return vm;

            try
            {
                vm.Analise = await _diretor.AnalisarAsync(new(timeId!.Value, (long)(orcamento!.Value * 1_000_000), formacao,
                    idadeMax, prioridade, vm.Funcoes.Count > 0 ? vm.Funcoes : null, filtro.Vendas,
                    vm.Competicoes.Count > 0 ? ligas.Where(l => vm.Competicoes.Contains(l.Id)).SelectMany(l => l.Clubes).ToHashSet() : null,
                    vm.Contrato, vm.Nacionalidades.Count > 0 ? vm.Nacionalidades : null), ct);
            }
            catch (ArgumentException ex)
            {
                // Formação desconhecida ou posição que ela não usa.
                vm.Erro = ex.Message;
                return vm;
            }

            vm.Escudo = times.First(t => t.Id == timeId).EscudoUrl;
            vm.Cor = await CoresUniformeHelper.CorDoTimeAsync(_context, timeId.Value, ct);
            var ids = vm.Analise!.Buscas.SelectMany(b => b.Reforcos)
                .Concat(vm.Analise.Plano.Compras.Select(c => c.Reforco)).Select(r => r.Jogador.Id).Distinct().ToList();
            vm.Imagens = (await _context.Jogadores.AsNoTracking().Where(j => ids.Contains(j.Id))
                    .Select(j => new { j.Id, j.FotoUrl, j.Time.EscudoUrl }).ToListAsync(ct))
                .ToDictionary(j => j.Id, j => (j.FotoUrl, j.EscudoUrl));
            vm.Observados = await _observados.IdsAsync(UsuarioId, ct);
            return vm;
        }

        private string UsuarioId => _userManager.GetUserId(User)!;

        // GET: /DiretorEsportivo/Observados
        public async Task<IActionResult> Observados(CancellationToken ct) =>
            View(await _observados.ListarAsync(UsuarioId, ct));

        // POST: /DiretorEsportivo/Observar — botão dos cartões, por fetch
        [HttpPost]
        public async Task<IActionResult> Observar(int jogadorId, bool marcar, int? nota) =>
            await _observados.ObservarAsync(UsuarioId, jogadorId, marcar, nota) ? NoContent() : NotFound();

        // POST: /DiretorEsportivo/Comentar
        [HttpPost]
        public async Task<IActionResult> Comentar(int id, string? comentario) =>
            await _observados.ComentarAsync(UsuarioId, id, comentario) ? RedirectToAction(nameof(Observados)) : NotFound();

        // POST: /DiretorEsportivo/Remover
        [HttpPost]
        public async Task<IActionResult> Remover(int jogadorId)
        {
            await _observados.ObservarAsync(UsuarioId, jogadorId, marcar: false, nota: null);
            return RedirectToAction(nameof(Observados));
        }
    }
}
