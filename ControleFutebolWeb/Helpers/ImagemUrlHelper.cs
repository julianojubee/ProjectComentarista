using Microsoft.AspNetCore.Mvc;

namespace ControleFutebolWeb.Helpers
{
    public static class ImagemUrlHelper
    {
        /// <summary>Fotos de jogador escolhidas no AtualizadorTransfermarkt.</summary>
        public const string HostFotosTransfermarkt = "img.a.transfermarkt.technology";

        /// <summary>
        /// A foto foi escolhida à mão no lugar da que a api-football dá (em geral, uma
        /// silhueta). As atualizações pela api-football não podem trazer a antiga de volta.
        /// </summary>
        public static bool EhFotoTransfermarkt(string? foto) =>
            Uri.TryCreate(foto, UriKind.Absolute, out var uri) &&
            uri.Host.Equals(HostFotosTransfermarkt, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Resolve a URL de exibição de uma foto/imagem.
        /// Hosts do api-sports passam pelo MediaProxy (que injeta a chave da API e
        /// está protegido por allowlist); URLs manuais de qualquer outro host são
        /// carregadas direto pelo navegador — o MediaProxy bloquearia hosts fora da
        /// allowlist (proteção contra SSRF), o que faria a imagem não aparecer.
        /// </summary>
        public static string? FotoSrc(this IUrlHelper url, string? foto)
        {
            if (string.IsNullOrWhiteSpace(foto)) return null;

            if (Uri.TryCreate(foto, UriKind.Absolute, out var uri) &&
                uri.Host.EndsWith("api-sports.io", StringComparison.OrdinalIgnoreCase))
                return url.Action("Imagem", "MediaProxy", new { url = foto });

            return foto;
        }

        /// <summary>
        /// Imagem para desenhar em canvas (cards para postar). O canvas só exporta imagem da
        /// mesma origem: tudo o que é de fora passa pelo MediaProxy. Host fora da lista dele
        /// falha, e o card sai sem a foto.
        /// </summary>
        public static string? ImagemParaCanvas(this IUrlHelper url, string? imagem) =>
            string.IsNullOrWhiteSpace(imagem) ? null
            : imagem.StartsWith('/') ? imagem
            : url.Action("Imagem", "MediaProxy", new { url = imagem });

        /// <summary>
        /// Mesma regra do <see cref="FotoSrc"/>, mas gera URL absoluta — necessário
        /// para as respostas da API (api/v1/*), consumidas pelo app Android, que não
        /// têm uma "página atual" para resolver uma URL relativa contra.
        /// </summary>
        public static string? FotoSrcAbsoluto(this IUrlHelper url, HttpRequest request, string? foto)
        {
            if (string.IsNullOrWhiteSpace(foto)) return null;

            if (Uri.TryCreate(foto, UriKind.Absolute, out var uri) &&
                uri.Host.EndsWith("api-sports.io", StringComparison.OrdinalIgnoreCase))
                return url.Action("Imagem", "MediaProxy", new { url = foto }, request.Scheme);

            // Caminho relativo (ex.: /Images/escudos/x.png, servido do wwwroot):
            // o app não tem página atual para resolver contra — vira absoluto aqui.
            if (foto.StartsWith('/'))
                return $"{request.Scheme}://{request.Host}{foto}";

            return foto;
        }
    }
}
