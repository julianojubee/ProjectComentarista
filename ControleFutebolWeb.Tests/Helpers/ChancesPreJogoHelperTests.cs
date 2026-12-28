using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Models;
using Xunit;

namespace ControleFutebolWeb.Tests.Helpers
{
    public class ChancesPreJogoHelperTests
    {
        private static int _id;

        private static Jogo Jogo(int casa, int visitante, int gc, int gv, string? grupo = "Regular Season - 1", string? xg = null) => new()
        {
            Id = ++_id, TimeCasaId = casa, TimeVisitanteId = visitante, PlacarCasa = gc, PlacarVisitante = gv, Grupo = grupo,
            TimeCasa = new Time { Id = casa, IdApi = casa + 1000 },
            TimeVisitante = new Time { Id = visitante, IdApi = visitante + 1000 },
            EstatisticasJson = xg == null ? null :
                $"[{{\"TimeId\":{casa + 1000},\"Stats\":{{\"expected_goals\":\"{xg}\"}}}},{{\"TimeId\":{visitante + 1000},\"Stats\":{{\"expected_goals\":\"{xg}\"}}}}]",
        };

        private static Jogo Proximo(string? grupo = "Regular Season - 9") =>
            new() { Id = -1, TimeCasaId = 1, TimeVisitanteId = 2, Grupo = grupo };

        // O time 1 vence tudo e o 2 perde tudo, contra os times 3 e 4.
        private static List<Jogo> Base(int porTime, string? xg = null, string? grupo = "Regular Season - 1") =>
            Enumerable.Range(0, porTime).SelectMany(i => new[]
            {
                i % 2 == 0 ? Jogo(1, 3, 2, 0, grupo, xg) : Jogo(3, 1, 0, 2, grupo, xg),
                i % 2 == 0 ? Jogo(2, 4, 0, 2, grupo, xg) : Jogo(4, 2, 2, 0, grupo, xg),
            }).ToList();

        [Fact]
        public void FavoritoTemMaisChance_ESomaCem()
        {
            var c = ChancesPreJogoHelper.Calcular(Proximo(), Base(5))!;

            Assert.Null(c.Motivo);
            Assert.True(c.Casa > c.Visitante);
            Assert.Equal(100, c.Casa + c.Empate + c.Visitante);
            Assert.Equal(10, c.Jogos);
        }

        [Fact]
        public void PoucosJogos_DaOMotivoEmVezDeNumero()
        {
            var c = ChancesPreJogoHelper.Calcular(Proximo(), Base(4))!;

            Assert.Contains("5 jogos", c.Motivo);
        }

        [Fact]
        public void SemNenhumJogo_NaoQuebra()
        {
            Assert.NotNull(ChancesPreJogoHelper.Calcular(Proximo(), new List<Jogo>())!.Motivo);
        }

        [Theory]
        [InlineData("Final")]
        [InlineData("Round of 16")]
        public void MataMata_NaoTemChance(string grupo)
        {
            Assert.Null(ChancesPreJogoHelper.Calcular(Proximo(grupo), Base(6)));
        }

        [Fact]
        public void JogoDeMataMata_NaoEntraNaBase()
        {
            Assert.NotNull(ChancesPreJogoHelper.Calcular(Proximo(), Base(6, grupo: "Round of 16"))!.Motivo);
        }

        [Fact]
        public void IndicaSeUsouXg()
        {
            Assert.True(ChancesPreJogoHelper.Calcular(Proximo(), Base(5, xg: "1.0"))!.ComXg);
            Assert.False(ChancesPreJogoHelper.Calcular(Proximo(), Base(5))!.ComXg);
        }

        [Fact]
        public void OProprioJogo_NaoEntraNaConta()
        {
            var jogo = Proximo();
            jogo.PlacarCasa = 0; jogo.PlacarVisitante = 9;

            Assert.Equal(ChancesPreJogoHelper.Calcular(Proximo(), Base(5)),
                ChancesPreJogoHelper.Calcular(jogo, Base(5).Append(jogo)));
        }

        [Fact]
        public void CalcularVarios_IgualAoCalculoDeCadaJogo_ComOCorteDaDataDele()
        {
            var disputados = Base(8);
            for (int i = 0; i < disputados.Count; i++) disputados[i].Data = new DateTime(2026, 1, 1).AddDays(i / 2);
            Jogo Alvo(int id, int casa, int visitante, DateTime? data, string grupo = "Regular Season - 9") =>
                new() { Id = id, TimeCasaId = casa, TimeVisitanteId = visitante, Data = data, Grupo = grupo };
            var noMeio = new DateTime(2026, 1, 6);
            var alvos = new[]
            {
                Alvo(-1, 1, 2, new DateTime(2026, 2, 1)), Alvo(-2, 4, 1, new DateTime(2026, 3, 1)),
                Alvo(-3, 1, 2, noMeio), Alvo(-4, 1, 2, null), Alvo(-5, 1, 2, null, "Final"),
            };

            var varios = ChancesPreJogoHelper.CalcularVarios(alvos, disputados);

            Assert.Equal(new[] { -4, -3, -2, -1 }, varios.Keys.Order());
            foreach (var a in alvos.Take(4))
                Assert.Equal(ChancesPreJogoHelper.Calcular(a, disputados.Where(d => a.Data == null || d.Data < a.Data)), varios[a.Id]);
            Assert.Equal(10, varios[-3].Jogos);
            Assert.Equal(16, varios[-1].Jogos);
        }

        [Theory]
        [InlineData(0.334, 0.333, 0.333, 34, 33, 33)]
        [InlineData(0.494, 0.248, 0.258, 49, 25, 26)]
        public void Arredondar_SomaCem(double a, double b, double c, int ea, int eb, int ec)
        {
            Assert.Equal((ea, eb, ec), ChancesPreJogoHelper.Arredondar(a, b, c));
        }
    }
}
