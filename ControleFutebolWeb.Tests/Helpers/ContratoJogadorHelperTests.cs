using ControleFutebolWeb.Helpers;

namespace ControleFutebolWeb.Tests.Helpers
{
    public class ContratoJogadorHelperTests
    {
        private static readonly DateOnly Hoje = new(2026, 12, 16);

        [Theory]
        [InlineData("2026-12-15", SituacaoContrato.Encerrado)]
        [InlineData("2026-12-16", SituacaoContrato.NoFim)]
        [InlineData("2027-01-16", SituacaoContrato.NoFim)]
        [InlineData("2027-01-17", SituacaoContrato.Acabando)]
        [InlineData("2027-06-16", SituacaoContrato.Acabando)]
        [InlineData("2027-06-17", SituacaoContrato.Normal)]
        [InlineData("2028-12-31", SituacaoContrato.Normal)]
        public void Situacao_PorFaixaDeTempo(string fim, SituacaoContrato esperada) =>
            Assert.Equal(esperada, ContratoJogadorHelper.Situacao(DateOnly.Parse(fim), Hoje));

        [Theory]
        [InlineData("2026-12-15", "Encerrado")]
        [InlineData("2026-12-16", "Acaba hoje")]
        [InlineData("2026-12-17", "1 dia")]
        [InlineData("2026-12-31", "15 dias")]
        [InlineData("2027-01-16", "1 mês")]
        [InlineData("2027-06-30", "6 meses e 14 dias")]
        [InlineData("2027-12-16", "1 ano")]
        [InlineData("2029-01-31", "2 anos e 1 mês")]
        public void TempoRestante_EmTexto(string fim, string esperado) =>
            Assert.Equal(esperado, ContratoJogadorHelper.TempoRestante(DateOnly.Parse(fim), Hoje));
    }
}
