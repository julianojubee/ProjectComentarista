using ControleFutebolWeb.Services;

namespace ControleFutebolWeb.Tests.Services
{
    public class ApiFootballEstatisticasTimeTests
    {
        [Theory]
        [InlineData("""{"errors":{"requests":"You have reached the request limit for the day"},"response":[]}""", "requests: You have reached")]
        [InlineData("""{"errors":["falha"],"response":[]}""", "falha")]
        public void Recusa_da_api_vira_erro_e_nao_excecao(string json, string esperado)
        {
            var (stats, erro) = ApiFootballService.LerEstatisticasTime(json);

            Assert.Null(stats);
            Assert.Contains(esperado, erro);
        }

        [Theory]
        [InlineData("""{"errors":[],"response":[]}""")]
        [InlineData("""{"errors":[],"response":{"league":{"id":null,"name":null},"form":null}}""")]
        public void Sem_dados_para_o_recorte_devolve_nulo_sem_erro(string json) =>
            Assert.Equal((null, null), ApiFootballService.LerEstatisticasTime(json));

        [Fact]
        public void Resposta_normal_e_lida()
        {
            var (stats, erro) = ApiFootballService.LerEstatisticasTime(
                """{"errors":[],"response":{"league":{"id":71,"name":"Serie A","season":2026},"form":"WDL","fixtures":{"played":{"home":2,"away":1,"total":3}}}}""");

            Assert.Null(erro);
            Assert.Equal("WDL", stats!.Form);
            Assert.Equal(3, stats.Fixtures.Played.Total);
        }
    }
}
