using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Models;

namespace ControleFutebolWeb.Tests.Helpers
{
    public class ForcaLigasCalculatorTests
    {
        private static Jogo J(int liga, int casa, int fora, int gc, int gf) =>
            new() { CompeticaoId = liga, TimeCasaId = casa, TimeVisitanteId = fora, PlacarCasa = gc, PlacarVisitante = gf };

        // Liga de 20 times em turno e returno, todos os jogos 1 a 1.
        private static IEnumerable<Jogo> Liga(int liga, int primeiro) =>
            from c in Enumerable.Range(primeiro, 20) from f in Enumerable.Range(primeiro, 20) where c != f select J(liga, c, f, 1, 1);

        private static Dictionary<int, double> Valores(double daLiga1, double daLiga2) =>
            Enumerable.Range(1, 40).ToDictionary(t => t, t => (t <= 20 ? daLiga1 : daLiga2) * (1 + t % 20 / 100.0));

        [Fact]
        public void Ligas_sem_jogo_entre_si_sao_comparadas_pelo_valor_quando_ele_explica_os_resultados()
        {
            // Dentro da liga 1, o elenco caro ganha: é daí que sai quanto vale o dinheiro.
            var valores = Enumerable.Range(1, 40).ToDictionary(t => t, t => t <= 10 ? 400e6 : t <= 20 ? 100e6 : 20e6);
            var jogos = (from c in Enumerable.Range(1, 20) from f in Enumerable.Range(1, 20) where c != f
                         select J(1, c, f, c <= 10 && f > 10 ? 2 : 0, f <= 10 && c > 10 ? 2 : 0)).Concat(Liga(2, 21));

            var r = ForcaLigasCalculator.Calcular(jogos, valores)!;

            Assert.True(r[1] > r[2] + 0.5);
        }

        [Fact]
        public void Confronto_entre_as_ligas_manda_mais_que_o_valor()
        {
            var copa = from a in Enumerable.Range(1, 20) from b in Enumerable.Range(21, 20)
                       from jogo in new[] { J(3, a, b, 0, 2), J(3, b, a, 2, 0) } select jogo;

            var r = ForcaLigasCalculator.Calcular(Liga(1, 1).Concat(Liga(2, 21)).Concat(copa), Valores(200e6, 100e6))!;

            Assert.Equal(2, r[2] - r[1], 0.3);
            Assert.InRange(r[3], r[1], r[2]);
        }

        [Fact]
        public void Sem_valores_suficientes_nao_ha_comparacao()
        {
            var poucos = Valores(1e6, 1e6).Take(ForcaLigasCalculator.MinTimesComValor - 1).ToDictionary(p => p.Key, p => p.Value);
            Assert.Null(ForcaLigasCalculator.Calcular(Liga(1, 1).Concat(Liga(2, 21)), poucos));
        }

        [Fact]
        public void Competicao_sem_nenhum_time_com_valor_fica_de_fora()
        {
            var r = ForcaLigasCalculator.Calcular(Liga(1, 1).Concat(Liga(2, 21)).Concat(Liga(4, 101)), Valores(2e6, 1e6))!;

            Assert.Equal([1, 2], r.Keys.Order());
        }

        [Fact]
        public void Elenco_precisa_de_onze_valores_e_conta_os_dezoito_mais_caros()
        {
            Assert.Null(ForcaLigasCalculator.ValorDoElenco(Enumerable.Repeat(5L, 10)));
            Assert.Equal(18 * 5, ForcaLigasCalculator.ValorDoElenco(Enumerable.Repeat(5L, 18).Concat(Enumerable.Repeat(1L, 9))));
        }
    }
}
