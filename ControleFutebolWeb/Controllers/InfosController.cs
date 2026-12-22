using ControleFutebolWeb.Models;
using ControleFutebolWeb.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace ControleFutebolWeb.Controllers
{
    // Infos: as últimas observações de vários clubes na mesma tela. A observação nova é
    // salva pelo /AnotacoesTime/Nova, o mesmo da tela de anotações do clube.
    [Authorize]
    public class InfosController : Controller
    {
        private readonly InfosService _infos;
        private readonly UserManager<ApplicationUser> _userManager;

        public InfosController(InfosService infos, UserManager<ApplicationUser> userManager)
        {
            _infos = infos;
            _userManager = userManager;
        }

        // GET: /Infos?regiao=Brasil&ligas=1&ligas=2&times=344&tipos=Sondagem&ordem=nome
        public async Task<IActionResult> Index(string? regiao, List<int> ligas, List<int> times,
            List<string> tipos, string? ordem) =>
            View(await _infos.MontarAsync(_userManager.GetUserId(User)!, regiao, ligas, times, tipos, ordem));

        // POST: /Infos/Favorito
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Favorito(int timeId, bool marcar) =>
            await _infos.FavoritarAsync(_userManager.GetUserId(User)!, timeId, marcar) ? NoContent() : NotFound();
    }
}
