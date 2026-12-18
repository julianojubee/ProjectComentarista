using ControleFutebolWeb.Models;
using ControleFutebolWeb.Services;

namespace ControleFutebolWeb.Tests.Services
{
    // Filtros de candidato da aba Similares: contrato e valor vêm do Transfermarkt,
    // e quem não tem o dado fica de fora quando o filtro está ligado.
    public class SimilaridadeJogadorFiltrosTests
    {
        private static Jogador J(DateOnly? contrato = null, long? valor = null, string? emprestadoPor = null) => new()
        {
            Nome = "Teste",
            ContratoAte = contrato,
            ValorMercado = valor,
            EmprestadoPor = emprestadoPor,
        };

        private static readonly DateOnly FimDoAno = new(2026, 12, 31);

        [Fact]
        public void SemFiltro_PassaTodos() =>
            Assert.True(SimilaridadeJogadorService.PassaFiltros(J(), new()));

        [Fact]
        public void Contrato_SoQuemTerminaAteAData()
        {
            var f = new SimilaridadeJogadorService.Filtros(ContratoAte: FimDoAno);

            Assert.True(SimilaridadeJogadorService.PassaFiltros(J(contrato: FimDoAno), f));
            Assert.False(SimilaridadeJogadorService.PassaFiltros(J(contrato: new DateOnly(2027, 6, 30)), f));
            Assert.False(SimilaridadeJogadorService.PassaFiltros(J(), f)); // sem o dado
        }

        [Fact]
        public void Valor_SoQuemValeAteOTeto()
        {
            var f = new SimilaridadeJogadorService.Filtros(ValorMax: 2_000_000);

            Assert.True(SimilaridadeJogadorService.PassaFiltros(J(valor: 2_000_000), f));
            Assert.False(SimilaridadeJogadorService.PassaFiltros(J(valor: 2_500_000), f));
            Assert.False(SimilaridadeJogadorService.PassaFiltros(J(), f));
        }

        [Fact]
        public void SemEmprestados_EscondeQuemTemClubeDono()
        {
            var f = new SimilaridadeJogadorService.Filtros(SemEmprestados: true);

            Assert.False(SimilaridadeJogadorService.PassaFiltros(J(emprestadoPor: "Palmeiras"), f));
            Assert.True(SimilaridadeJogadorService.PassaFiltros(J(), f));
        }
    }
}
