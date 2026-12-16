using ControleFutebolWeb.Models;
using ControleFutebolWeb.Services;

namespace ControleFutebolWeb.Tests.Services
{
    public class TransferenciasTransfermarktTests
    {
        // Recorte da resposta real do histórico do A. Rossi (id 352324).
        private const string Json = """
            {"transfers":[
              {"from":{"clubEmblem-2x":"https://img.a.transfermarkt.technology/wappen/smallquad/189.png?lm=1","clubName":"Boca Juniors","countryFlag":"https://img.a.transfermarkt.technology/flagge/verysmall/9.png?lm=1"},
               "to":{"clubEmblem-2x":"https://outro.site/wappen/smallquad/1.png","clubName":"Al-Nassr","countryFlag":""},
               "dateUnformatted":"2023-01-24","upcoming":false,"season":"22/23","marketValue":"€7.00mi",
               "fee":"Valor de empr\u00e9stimo:<br /><i class=\"normaler-text\">€1.20mi</i>"},
              {"from":{"clubName":"Chacarita II"},"to":{"clubName":"Chacarita Jrs."},
               "dateUnformatted":"0000-00-00","upcoming":true,"season":"13/14","marketValue":"-","fee":"?"}],
             "formattedFeeSum":"€3.10mi"}
            """;

        [Fact]
        public void Le_a_resposta_e_sobrevive_a_gravacao()
        {
            var h = HistoricoTransferencias.DeJson(TransfermarktContratosService.LerTransferencias(Json)!.ParaJson())!;

            Assert.Equal("€3.10mi", h.Total);
            var t = h.Itens[0];
            Assert.Equal(("22/23", new DateOnly(2023, 1, 24), "€7.00mi", "Valor de empréstimo: €1.20mi", false),
                (t.Temporada, t.Data!.Value, t.ValorMercado, t.Quantia, t.Futura));
            Assert.Equal(new HistoricoTransferencias.Clube("Boca Juniors", "wappen/smallquad/189.png", "flagge/verysmall/9.png"), t.Origem);
            Assert.Equal(new HistoricoTransferencias.Clube("Al-Nassr", null, null), t.Destino);

            Assert.Equal((null, null, null, true), (h.Itens[1].Data, h.Itens[1].ValorMercado, h.Itens[1].Quantia, h.Itens[1].Futura));
        }

        [Theory]
        [InlineData("<html>bloqueado</html>")]
        [InlineData("{}")]
        [InlineData("[]")]
        [InlineData("{\"transfers\":null}")]
        public void Formato_inesperado_nao_vira_historico_vazio(string json) =>
            Assert.Null(TransfermarktContratosService.LerTransferencias(json));

        [Theory]
        [InlineData("€9.00mi", 9_000_000L, "€ 9,00 mi")]
        [InlineData("€600mil", 600_000L, "€ 600 mil")]
        [InlineData("€1.20bi", 1_200_000_000L, "€ 1,20 bi")]
        [InlineData("-", null, "-")]
        public void Valor_em_euros(string texto, long? valor, string formatado)
        {
            Assert.Equal(valor, ValorEuros.Ler(texto));
            Assert.Equal(formatado, ValorEuros.Formatar(texto));
            if (valor is long v) Assert.Equal(formatado, ValorEuros.Formatar(v));
        }
    }
}
