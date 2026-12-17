using ControleFutebolWeb.Models;

namespace ControleFutebolWeb.Tests.Services
{
    public class TransferenciasTransfermarktTests
    {
        [Fact]
        public void Le_o_historico_gravado_no_banco()
        {
            var h = HistoricoTransferencias.DeJson("""
                {"Itens":[{"Temporada":"22/23","Data":"2023-01-24","Origem":{"Nome":"Boca Juniors","Escudo":"wappen/smallquad/189.png","Bandeira":null},
                 "Destino":{"Nome":"Al-Nassr","Escudo":null,"Bandeira":null},"ValorMercado":"€7.00mi","Quantia":null,"Futura":false}],"Total":"€3.10mi"}
                """)!;

            Assert.Equal("€3.10mi", h.Total);
            Assert.Equal((new DateOnly(2023, 1, 24), "Boca Juniors", "Al-Nassr"), (h.Itens[0].Data!.Value, h.Itens[0].Origem.Nome, h.Itens[0].Destino.Nome));
            Assert.Null(HistoricoTransferencias.DeJson("{}"));
            Assert.Null(HistoricoTransferencias.DeJson("quebrado"));
        }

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
