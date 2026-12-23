using ControleFutebolWeb.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ControleFutebolWeb.Controllers
{
    // Futebol pelo mundo: mapa-múndi com um popup por país. A página só leva as contagens
    // que colorem o mapa; o conteúdo do popup é pedido quando o país é aberto.
    [Authorize]
    public class FutebolPeloMundoController : Controller
    {
        private readonly FutebolPeloMundoService _servico;

        public FutebolPeloMundoController(FutebolPeloMundoService servico) => _servico = servico;

        // GET: /FutebolPeloMundo
        public async Task<IActionResult> Index(CancellationToken ct) => View(await _servico.MontarAsync(ct));

        // GET: /FutebolPeloMundo/Pais/br
        public async Task<IActionResult> Pais(string id, CancellationToken ct)
        {
            try
            {
                return PartialView("_Pais", await _servico.PaisAsync(id ?? "", ct));
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return new EmptyResult(); // o mouse saiu do país antes da resposta
            }
        }
    }
}
