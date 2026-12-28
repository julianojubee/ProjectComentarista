using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;

namespace ControleFutebolWeb.Authorization
{
    /// <summary>
    /// Responde às views e actions se quem está logado é admin, pela mesma policy
    /// "Admin" que protege as actions: o botão some exatamente para quem a action
    /// recusaria. Esconder o botão é só cortesia; quem protege é o [Authorize].
    /// </summary>
    public class PermissaoAdmin
    {
        private readonly IAuthorizationService _autorizacao;
        private readonly IHttpContextAccessor _http;
        private bool? _ehAdmin;

        public PermissaoAdmin(IAuthorizationService autorizacao, IHttpContextAccessor http)
        {
            _autorizacao = autorizacao;
            _http = http;
        }

        // Uma consulta por requisição, mesmo com várias partials perguntando.
        public async Task<bool> EhAdminAsync() =>
            _ehAdmin ??= (await _autorizacao.AuthorizeAsync(
                _http.HttpContext?.User ?? new ClaimsPrincipal(), "Admin")).Succeeded;
    }
}
