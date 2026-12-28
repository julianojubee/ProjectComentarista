using System.Globalization;
using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Models;
using Xunit;

namespace ControleFutebolWeb.Tests.Helpers
{
    public class ForcaTimesCalculatorTests
    {
        private static Jogo Jogo(int casa, int visitante, int? golsCasa, int? golsVisitante,
            double? xgCasa = null, double? xgVisitante = null)
        {
            string Num(double? v) => v is { } x ? $"\"{x.ToString(CultureInfo.InvariantCulture)}\"" : "null";
            return new Jogo
            {
                TimeCasaId = casa,
                TimeVisitanteId = visitante,
                // IdApi diferente do Id: o JSON usa o da api-football.
                TimeCasa = new Time { Id = casa, IdApi = casa + 1000 },
                TimeVisitante = new Time { Id = visitante, IdApi = visitante + 1000 },
                PlacarCasa = golsCasa,
                PlacarVisitante = golsVisitante,
                EstatisticasJson = xgCasa == null && xgVisitante == null ? null :
                    $"[{{\"TimeId\":{visitante + 1000},\"Stats\":{{\"expected_goals\":{Num(xgVisitante)}}}}}," +
                    $"{{\"TimeId\":{casa + 1000},\"Stats\":{{\"expected_goals\":{Num(xgCasa)}}}}}]",
            };
        }

        private static double Forca(RankingForca r, int time) => r.Times.Single(t => t.TimeId == time).Forca;

        [Fact]
        public void SemJogos_RankingVazioEPrevisaoComMandoPadrao()
        {
            var r = ForcaTimesCalculator.Calcular(new List<Jogo>());

            Assert.Empty(r.Times);
            Assert.Equal(0.35, r.MandoDeCampo, 6);
            var p = r.Prever(1, 2);
            Assert.True(p.VitoriaCasa > p.VitoriaVisitante);
        }

        [Fact]
        public void MesmoSaldo_ValeMaisContraAdversarioForte()
        {
            // 1 é forte e 2 é fraco; 3 e 4 têm o mesmo resultado, um contra cada.
            var jogos = new List<Jogo>
            {
                Jogo(1, 5, 4, 0), Jogo(5, 1, 0, 4), Jogo(2, 5, 0, 4), Jogo(5, 2, 4, 0),
                Jogo(3, 1, 1, 0), Jogo(4, 2, 1, 0),
            };
            var r = ForcaTimesCalculator.Calcular(jogos);

            Assert.True(Forca(r, 3) > Forca(r, 4));
        }

        [Fact]
        public void ForcasSomamZero_EPosicaoSegueAForca()
        {
            var r = ForcaTimesCalculator.Calcular(new[] { Jogo(1, 2, 3, 0), Jogo(2, 3, 1, 1), Jogo(3, 1, 0, 1) });

            Assert.Equal(0, r.Times.Sum(t => t.Forca), 9);
            Assert.Equal(1, r.Times[0].TimeId);
            Assert.Equal(new[] { 1, 2, 3 }, r.Times.Select(t => t.Posicao));
        }

        [Fact]
        public void XgPesaMaisQueOPlacar()
        {
            // 1 ganhou os dois jogos no placar, mas foi dominado no xG.
            var r = ForcaTimesCalculator.Calcular(new[]
            {
                Jogo(1, 2, 1, 0, 0.3, 2.8), Jogo(2, 1, 0, 1, 2.8, 0.3),
            });

            Assert.True(Forca(r, 2) > Forca(r, 1));
            Assert.Equal(2, r.JogosComXg);
        }

        [Fact]
        public void JogoSemXgDosDoisLados_EntraSoComOPlacar()
        {
            var semXg = ForcaTimesCalculator.Calcular(new[] { Jogo(1, 2, 2, 0) });
            var xgPelaMetade = ForcaTimesCalculator.Calcular(new[] { Jogo(1, 2, 2, 0, 0.1, null) });

            Assert.Equal(Forca(semXg, 1), Forca(xgPelaMetade, 1), 9);
            Assert.Equal(0, xgPelaMetade.Times[0].JogosComXg);
            Assert.Equal(1, xgPelaMetade.Times[0].Jogos);
        }

        [Fact]
        public void JogoSemPlacar_NaoConta()
        {
            var r = ForcaTimesCalculator.Calcular(new[] { Jogo(1, 2, 2, 0), Jogo(3, 1, null, null) });

            Assert.Equal(1, r.Jogos);
            Assert.DoesNotContain(r.Times, t => t.TimeId == 3);
        }

        [Fact]
        public void LerXg_UsaOIdApiENaoAOrdemDoJson()
        {
            Assert.Equal((2.08, 1.02), ForcaTimesCalculator.LerXg(Jogo(1, 2, 0, 0, 2.08, 1.02)));
        }

        [Theory]
        [InlineData("{quebrado")]
        [InlineData("{}")]
        [InlineData("[1]")]
        [InlineData("[{\"TimeId\":null,\"Stats\":{}}]")]
        public void LerXg_JsonInesperado_DevolveNull(string json)
        {
            var jogo = Jogo(1, 2, 1, 0);
            jogo.EstatisticasJson = json;

            Assert.Null(ForcaTimesCalculator.LerXg(jogo));
        }

        [Fact]
        public void Previsao_SomaUm_EMandoSomeEmCampoNeutro()
        {
            var r = ForcaTimesCalculator.Calcular(new[] { Jogo(1, 2, 1, 1), Jogo(2, 1, 1, 1) });
            var casa = r.Prever(1, 2);
            var neutro = r.Prever(1, 2, campoNeutro: true);

            Assert.Equal(1, casa.VitoriaCasa + casa.Empate + casa.VitoriaVisitante, 9);
            Assert.True(casa.VitoriaCasa > neutro.VitoriaCasa);
            Assert.Equal(neutro.VitoriaCasa, neutro.VitoriaVisitante, 6);
        }

        [Fact]
        public void FavoritoExtremo_NaoZeraOsGolsDoRival()
        {
            var goleadas = Enumerable.Range(0, 20).Select(_ => Jogo(1, 2, 9, 0));
            var p = ForcaTimesCalculator.Calcular(goleadas).Prever(1, 2);

            Assert.Equal(ForcaTimesCalculator.MinimoGolsEsperados, p.GolsVisitante);
            Assert.True(p.VitoriaVisitante > 0);
        }
    }
}
