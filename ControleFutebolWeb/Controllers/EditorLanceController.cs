using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ControleFutebolWeb.Controllers
{
    /// <summary>
    /// Editor de lance (/EditorLance): o usuário abre um vídeo do próprio computador,
    /// corta o trecho, congela a imagem, desenha a análise por cima e baixa o MP4.
    ///
    /// O servidor só entrega a página. O vídeo é lido, desenhado e codificado no
    /// navegador (wwwroot/js/editor-lance*.js) e nunca é enviado para cá: não há
    /// custo de disco nem cópia de imagem de transmissão guardada no site.
    ///
    /// Não aceita link do YouTube de propósito: o navegador não deixa ler a imagem
    /// do player embutido, e as regras do YouTube proíbem baixar o vídeo.
    /// </summary>
    // Restrito ao admin enquanto é a primeira versão.
    [Authorize(Policy = "Admin")]
    public class EditorLanceController : Controller
    {
        // GET: /EditorLance
        public IActionResult Index() => View();
    }
}
