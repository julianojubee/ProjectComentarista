using System.Net;
using System.Reflection;
using System.Security.Claims;
using System.Text.Encodings.Web;
using ControleFutebolWeb.Authorization;
using ControleFutebolWeb.Controllers;
using ControleFutebolWeb.Models;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ControleFutebolWeb.Tests.Authorization
{
    /// <summary>
    /// Quem pode alterar os dados que todos veem. As requisições passam pelas rotas e
    /// pela policy "Admin" de verdade; um filtro responde 204 logo depois da
    /// autorização, para nenhuma action rodar nem precisar de banco.
    /// </summary>
    public class DadosCompartilhadosAdminTests : IClassFixture<DadosCompartilhadosAdminTests.Servidor>
    {
        private readonly Servidor _servidor;
        public DadosCompartilhadosAdminTests(Servidor servidor) => _servidor = servidor;

        public static TheoryData<string, string> SoAdmin()
        {
            var dados = new TheoryData<string, string>();
            void Rotas(string metodo, string controller, string actions)
            {
                foreach (var a in actions.Split(' ')) dados.Add(metodo, $"/{controller}/{a}/1");
            }

            Rotas("POST", "Times", "Edit Delete SalvarLinkTransfermarkt VincularTreinador CriarTreinador ImportarElenco AtualizarDadosJogadores AtualizarEstadio ImportarJogosTemporada AdicionarPelaApi ImportarUniforme UploadBackground SalvarHeroImagem RemoverHeroImagem DefinirFormacao SalvarEscalacaoPadrao TransferenciasApi");
            Rotas("GET", "Times", "Edit Delete JogosTemporadaApi BuscarTimeApi");
            Rotas("POST", "Jogadores", "Edit Delete VincularEstatisticas SincronizarFotMob BuscarFoto AtualizarInfo BuscarAlturaPeso AtualizarInfoTodosSemIdade SalvarLinkTransfermarkt BuscarFotosTodos");
            Rotas("GET", "Jogadores", "Edit Delete VincularEstatisticas");
            Rotas("POST", "Treinadores", "Create Edit Delete BuscarFoto LimparHistorico SalvarHistoricoApi");
            Rotas("GET", "Treinadores", "Create Edit Delete PreVisualizarHistoricoApi");
            Rotas("POST", "Competicoes", "BuscarJogos Create Edit SalvarFases SalvarLinkCompeticao SincronizarEscudos SalvarLogo");
            Rotas("GET", "Competicoes", "Create Edit");
            Rotas("POST", "Jogos", "Edit Delete LimparEstatisticas BuscarGrupo BuscarGrupoEmLote MomentoVincular");
            Rotas("GET", "Jogos", "Edit Delete MomentoCandidatos");
            Rotas("POST", "Transferencias", "TransferirManual TransferirParaClubeApi Aposentar Excluir");
            Rotas("GET", "Brasileirao", "ImportarTodosJogadores ImportarJogadores CorrigirPosicoes SalvarTimes ImportarJogos");
            Rotas("POST", "SulAmericana", "ResetarJogo");
            Rotas("POST", "Relatorios", "RecalcularNotas");
            Rotas("POST", "CriteriosNota", "CalibrarRating");
            return dados;
        }

        [Theory]
        [MemberData(nameof(SoAdmin))]
        public async Task Assinante_e_recusado_e_admin_passa(string metodo, string url)
        {
            Assert.Equal(HttpStatusCode.Forbidden, await _servidor.PedirAsync(metodo, url, "assinante"));
            Assert.Equal(HttpStatusCode.NoContent, await _servidor.PedirAsync(metodo, url, "admin"));
        }

        // O que o dono decidiu manter para o assinante.
        [Theory]
        [InlineData("POST", "/Jogos/RegistrarGol")]
        [InlineData("DELETE", "/Jogos/RemoverGol/1")]
        [InlineData("POST", "/Jogos/RegistrarCartao")]
        [InlineData("DELETE", "/Jogos/RemoverCartao/1")]
        [InlineData("POST", "/Jogos/AtualizarPlacar")]
        [InlineData("POST", "/Jogos/CriarJogadorNoTime")]
        [InlineData("POST", "/Jogos/AlterarNumeroJogador")]
        [InlineData("GET", "/Jogos/Create")]
        [InlineData("POST", "/Jogos/Create")]
        [InlineData("GET", "/Jogadores/Create")]
        [InlineData("POST", "/Jogadores/Create")]
        [InlineData("POST", "/Jogos/ReimportarEscalacao/1")]
        [InlineData("POST", "/Jogos/BuscarEscalacaoEspn/1")]
        [InlineData("POST", "/Jogos/SalvarEscalacao/1")]
        [InlineData("POST", "/Jogos/LimparEscalacoes/1")]
        [InlineData("POST", "/Notas/Salvar")]
        [InlineData("POST", "/Competicoes/ToggleHome/1")]
        [InlineData("POST", "/Competicoes/SalvarCapa/1")]
        [InlineData("POST", "/DiretorEsportivo/Observar")]
        [InlineData("POST", "/DiretorEsportivo/Comentar")]
        [InlineData("POST", "/DiretorEsportivo/Remover")]
        [InlineData("GET", "/Times/Details/1")]
        [InlineData("GET", "/Jogadores/Estatisticas/1")]
        public async Task Assinante_continua_podendo(string metodo, string url) =>
            Assert.Equal(HttpStatusCode.NoContent, await _servidor.PedirAsync(metodo, url, "assinante"));

        // Action de escrita nova nestes controllers nasce fechada ou entra aqui de propósito.
        [Fact]
        public void Escrita_sem_policy_so_a_que_foi_liberada()
        {
            string[] liberadas =
            {
                "Jogadores.Create", "Jogos.Create", "Jogos.SalvarEscalacao", "Jogos.LimparEscalacoes",
                "Jogos.ReimportarEscalacao", "Jogos.BuscarEscalacaoEspn", "Jogos.AplicarUltimaEscalacao",
                "Jogos.CriarJogadorNoTime", "Jogos.AlterarNumeroJogador",
                "JogosEventos.RegistrarGol", "JogosEventos.RemoverGol", "JogosEventos.RegistrarCartao",
                "JogosEventos.RemoverCartao", "JogosEventos.AtualizarPlacar", "JogosEventos.MarcarAnalisado",
                // Gravam por usuário.
                "Competicoes.ToggleTopTier", "Competicoes.ToggleHome", "Competicoes.SalvarCapa", "Competicoes.RemoverCapa",
            };

            var controllers = new[]
            {
                typeof(TimesController), typeof(JogadoresController), typeof(TreinadoresController),
                typeof(CompeticoesController), typeof(JogosController), typeof(JogosEventosController),
                typeof(JogosPreJogoController), typeof(TransferenciasController), typeof(SulAmericanaController),
                typeof(BrasileiraoController), typeof(RelatoriosController),
            };

            var semPolicy = controllers
                .SelectMany(c => c.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                .Where(m => m.GetCustomAttributes<HttpMethodAttribute>().Any(h => h.HttpMethods.Any(v => v != "GET")))
                .Where(m => m.GetCustomAttributes<AuthorizeAttribute>().All(a => a.Policy != "Admin"))
                .Select(m => $"{m.DeclaringType!.Name.Replace("Controller", "")}.{m.Name}")
                .Distinct().OrderBy(n => n, StringComparer.Ordinal);

            Assert.Equal(liberadas.OrderBy(n => n, StringComparer.Ordinal), semPolicy);
        }

        public sealed class Servidor : IAsyncLifetime
        {
            private WebApplication _app = null!;
            private HttpClient _http = null!;

            public async Task<HttpStatusCode> PedirAsync(string metodo, string url, string usuario)
            {
                using var pedido = new HttpRequestMessage(new HttpMethod(metodo), url);
                pedido.Headers.Add("X-Usuario", usuario);
                using var resposta = await _http.SendAsync(pedido);
                return resposta.StatusCode;
            }

            public async Task InitializeAsync()
            {
                var builder = WebApplication.CreateBuilder();
                builder.Logging.ClearProviders();
                builder.WebHost.UseUrls("http://127.0.0.1:0");
                builder.Services.AddControllersWithViews(o => o.Filters.Add(new ParaDepoisDaAutorizacao()))
                    .AddApplicationPart(typeof(TimesController).Assembly);
                builder.Services.AddAuthentication("Teste")
                    .AddScheme<AuthenticationSchemeOptions, LoginDeTeste>("Teste", null);
                builder.Services.AddAuthorization(o =>
                    o.AddPolicy("Admin", p => p.AddRequirements(new AdminRequirement())));
                builder.Services.AddIdentityCore<ApplicationUser>();
                builder.Services.AddSingleton<IUserStore<ApplicationUser>, UsuariosDeTeste>();
                builder.Services.AddScoped<IAuthorizationHandler, AdminHandler>();

                builder.Services.AddSingleton<IAntiforgery, SemAntiforgery>(); // aqui só interessa a autorização

                _app = builder.Build();
                _app.UseRouting();
                _app.UseAuthentication();
                _app.UseAuthorization();
                _app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
                await _app.StartAsync();
                _http = new HttpClient { BaseAddress = new Uri(_app.Urls.First()) };
            }

            public async Task DisposeAsync()
            {
                _http.Dispose();
                await _app.DisposeAsync();
            }
        }

        private sealed class ParaDepoisDaAutorizacao : IResourceFilter
        {
            public void OnResourceExecuting(ResourceExecutingContext context) => context.Result = new NoContentResult();
            public void OnResourceExecuted(ResourceExecutedContext context) { }
        }

        private sealed class SemAntiforgery : IAntiforgery
        {
            private static readonly AntiforgeryTokenSet Tokens = new("t", "c", "f", "h");
            public AntiforgeryTokenSet GetAndStoreTokens(HttpContext http) => Tokens;
            public AntiforgeryTokenSet GetTokens(HttpContext http) => Tokens;
            public Task<bool> IsRequestValidAsync(HttpContext http) => Task.FromResult(true);
            public Task ValidateRequestAsync(HttpContext http) => Task.CompletedTask;
            public void SetCookieTokenAndHeader(HttpContext http) { }
        }

        private sealed class LoginDeTeste : AuthenticationHandler<AuthenticationSchemeOptions>
        {
            public LoginDeTeste(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
                : base(options, logger, encoder) { }

            protected override Task<AuthenticateResult> HandleAuthenticateAsync()
            {
                var identidade = new ClaimsIdentity(
                    new[] { new Claim(ClaimTypes.NameIdentifier, Request.Headers["X-Usuario"].ToString()) }, Scheme.Name);
                return Task.FromResult(AuthenticateResult.Success(
                    new AuthenticationTicket(new ClaimsPrincipal(identidade), Scheme.Name)));
            }
        }

        private sealed class UsuariosDeTeste : IUserStore<ApplicationUser>
        {
            public Task<ApplicationUser?> FindByIdAsync(string id, CancellationToken ct) =>
                Task.FromResult<ApplicationUser?>(new ApplicationUser { Id = id, IsAdmin = id == "admin" });

            public Task<ApplicationUser?> FindByNameAsync(string nome, CancellationToken ct) => throw new NotSupportedException();
            public Task<string> GetUserIdAsync(ApplicationUser u, CancellationToken ct) => Task.FromResult(u.Id);
            public Task<string?> GetUserNameAsync(ApplicationUser u, CancellationToken ct) => Task.FromResult(u.UserName);
            public Task<string?> GetNormalizedUserNameAsync(ApplicationUser u, CancellationToken ct) => Task.FromResult(u.NormalizedUserName);
            public Task SetUserNameAsync(ApplicationUser u, string? nome, CancellationToken ct) => throw new NotSupportedException();
            public Task SetNormalizedUserNameAsync(ApplicationUser u, string? nome, CancellationToken ct) => throw new NotSupportedException();
            public Task<IdentityResult> CreateAsync(ApplicationUser u, CancellationToken ct) => throw new NotSupportedException();
            public Task<IdentityResult> UpdateAsync(ApplicationUser u, CancellationToken ct) => throw new NotSupportedException();
            public Task<IdentityResult> DeleteAsync(ApplicationUser u, CancellationToken ct) => throw new NotSupportedException();
            public void Dispose() { }
        }
    }
}
