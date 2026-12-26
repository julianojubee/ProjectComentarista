using System.Net;
using ControleFutebolWeb.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ControleFutebolWeb.Tests.Services
{
    /// <summary>A chave FotMob:Ativo: desligada, nenhuma requisição sai do serviço.</summary>
    public class FotMobChaveTests
    {
        private sealed class ContaChamadas : HttpMessageHandler
        {
            public int Total;

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            {
                Total++;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("[]") });
            }
        }

        private sealed class Ambiente : IWebHostEnvironment
        {
            public string WebRootPath { get; set; } = Path.Combine(Path.GetTempPath(), "sem-ligas-fotmob");
            public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
            public string ApplicationName { get; set; } = "testes";
            public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
            public string ContentRootPath { get; set; } = "";
            public string EnvironmentName { get; set; } = "Testing";
        }

        private static (FotMobService Servico, ContaChamadas Http) Criar(string? ativo)
        {
            var http = new ContaChamadas();
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["FotMob:Ativo"] = ativo })
                .Build();
            return (new FotMobService(new HttpClient(http), NullLogger<FotMobService>.Instance,
                new MemoryCache(new MemoryCacheOptions()), new Ambiente(), config), http);
        }

        [Theory]
        [InlineData("false")]
        [InlineData(null)] // sem a chave na configuração
        public async Task Desligado_NaoFazNenhumaRequisicao(string? ativo)
        {
            var (servico, http) = Criar(ativo);

            Assert.False(servico.Ativo);
            Assert.Null(await servico.BuscarPerfilJogadorAsync(1));
            Assert.Empty(await servico.BuscarJogadoresAsync("Messi"));
            Assert.False(await servico.TemFotoJogadorAsync(1));
            Assert.False(servico.TemCobertura(39));

            // Recusadas antes de tocar no banco: por isso o contexto pode ser nulo.
            Assert.False((await servico.ImportarAsync(null!, 1)).Ok);
            Assert.False((await servico.ImportarElencoAsync(null!, null!, 39)).Ok);
            Assert.NotNull((await servico.AbrirPartidaAsync(null!, 1, exigeIdApi: false, default)).Erro);

            Assert.Equal(0, http.Total);
        }

        [Fact]
        public async Task Ligado_VoltaABuscar()
        {
            var (servico, http) = Criar("true");

            Assert.True(servico.Ativo);
            Assert.NotNull(await servico.BuscarPerfilJogadorAsync(1));
            Assert.Equal(1, http.Total);
        }
    }
}
