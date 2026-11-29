using System.Net;
using System.Text;
using ControleFutebolWeb.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace ControleFutebolWeb.Tests.Services
{
    /// <summary>
    /// Leitura da grade do futnatv depois que a API /api/futebol saiu do ar (404) e a
    /// grade passou a vir embutida no HTML de "/", "/amanha", "/d2"... Sem isso nenhum
    /// jogo ganhava canal — o sintoma que apareceu foi a Série A (Genoa x Milan).
    /// </summary>
    public class FutnatvServiceTests
    {
        // Trecho real da página de 08/11/2026 (só o essencial ao redor do script).
        private const string PaginaHoje = """
        <html><head>
        <script>var outro = 1;</script>
        <script id="futnatv-initial-schedule">window.__FUTNATV_INITIAL_SCHEDULE__={"sport":"futebol","dateKey":"2026-11-08","payload":{"schedule":[{"key":"2026-11-08","games":[{"sport":"futebol","time":"11h00","competition":"Campeonato Italiano","round":"11ª Rodada","home":"Genoa","away":"Milan","broadcast":"SportyNet, YouTube (SportyNet) e Disney+","odds":["-","-","-"],"youtubeUrl":"https://www.youtube.com/watch?v=YH8UjtXOfHs","iconEmoji":"⚽"}]}]}};</script>
        </head><body></body></html>
        """;

        private sealed class SiteFalso(string html) : HttpMessageHandler
        {
            public List<string> Pedidos { get; } = new();

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            {
                Pedidos.Add(request.RequestUri!.AbsolutePath);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(html, Encoding.UTF8, "text/html"),
                });
            }
        }

        private static (FutnatvService Servico, SiteFalso Http) Criar(string html, DateOnly hoje)
        {
            var http = new SiteFalso(html);
            var servico = new FutnatvService(new HttpClient(http), NullLogger<FutnatvService>.Instance)
            {
                Hoje = () => hoje,
            };
            return (servico, http);
        }

        [Theory]
        [InlineData("futebol", 0, "")]
        [InlineData("futebol", 1, "amanha")]
        [InlineData("futebol", -1, "ontem")]
        [InlineData("futebol", 2, "d2")]
        [InlineData("futebol", -3, "d-3")]
        [InlineData("basquete", 0, "basquete/")]
        [InlineData("basquete", 1, "basquete/amanha")]
        [InlineData("basquete", 7, "basquete/d7")]
        public void Caminho_do_dia_e_relativo_a_hoje(string esporte, int offset, string esperado)
        {
            var hoje = new DateOnly(2026, 11, 8);
            Assert.Equal(esperado, FutnatvService.CaminhoDoDia(esporte, hoje.AddDays(offset), hoje));
        }

        [Fact]
        public void Fora_da_janela_de_7_dias_nao_tem_caminho()
        {
            var hoje = new DateOnly(2026, 11, 8);
            Assert.Null(FutnatvService.CaminhoDoDia("futebol", hoje.AddDays(8), hoje));
            Assert.Null(FutnatvService.CaminhoDoDia("futebol", hoje.AddDays(-8), hoje));
        }

        [Fact]
        public async Task Le_a_grade_embutida_e_casa_Genoa_x_Milan()
        {
            var (servico, http) = Criar(PaginaHoje, new DateOnly(2026, 11, 8));

            var r = await servico.BuscarJogosDoDiaAsync(new DateOnly(2026, 11, 8));

            Assert.True(r.Sucesso, r.Erro);
            Assert.Equal(new[] { "/" }, http.Pedidos);
            var jogo = Assert.Single(r.Jogos);
            Assert.Equal("SportyNet, YouTube (SportyNet) e Disney+", jogo.Broadcast);
            // O cadastro guarda a Série A como "Serie A".
            Assert.True(TimeNomeMatcher.SaoMesmaCompeticao("Serie A", jogo.Competition));
            Assert.True(TimeNomeMatcher.SaoMesmoTime("Genoa", jogo.Home));
            Assert.True(TimeNomeMatcher.SaoMesmoTime("AC Milan", jogo.Away));
        }

        [Fact]
        public async Task Pagina_de_outro_dia_nao_vira_grade_do_dia_pedido()
        {
            // Virada de meia-noite: o nosso relógio já está em 09/11, mas o "/" ainda é 08/11.
            var (servico, _) = Criar(PaginaHoje, new DateOnly(2026, 11, 9));

            var r = await servico.BuscarJogosDoDiaAsync(new DateOnly(2026, 11, 9));

            Assert.False(r.Sucesso);
            Assert.Empty(r.Jogos);
        }

        [Fact]
        public async Task Pagina_sem_o_script_e_falha_e_nao_lista_vazia()
        {
            var (servico, _) = Criar("<html><body>manutenção</body></html>", new DateOnly(2026, 11, 8));

            var r = await servico.BuscarJogosDoDiaAsync(new DateOnly(2026, 11, 8));

            Assert.False(r.Sucesso);
            Assert.Contains("futnatv-initial-schedule", r.Erro);
        }
    }
}
