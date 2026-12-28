using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Models;
using Xunit;

namespace ControleFutebolWeb.Tests.Helpers;

public class CampanhaTimeHelperTests
{
    private const int Time = 10;

    private static Jogo J(bool casa, int? pro, int? contra, int temporada = 2026, string comp = "Brasileiro", int compId = 1) => new()
    {
        TimeCasaId = casa ? Time : 99,
        TimeVisitanteId = casa ? 99 : Time,
        PlacarCasa = casa ? pro : contra,
        PlacarVisitante = casa ? contra : pro,
        Temporada = temporada,
        CompeticaoId = compId,
        Competicao = new Competicao { Id = compId, Nome = comp },
    };

    private static readonly Jogo[] Jogos =
    {
        J(true, 3, 0),
        J(false, 1, 2),
        J(false, 2, 2),
        J(true, 0, 0, comp: "Libertadores", compId: 2),
        J(false, 4, 1, temporada: 2025, comp: "Libertadores", compId: 7), // outro cadastro, mesmo nome
        J(true, null, null),
    };

    [Fact]
    public void Somar_ContaDoPontoDeVistaDoTime_EIgnoraJogoSemPlacar()
    {
        var c = CampanhaTimeHelper.Somar(Time, Jogos);
        Assert.Equal((5, 2, 2, 1), (c.Jogos, c.Vitorias, c.Empates, c.Derrotas));
        Assert.Equal((10, 5), (c.GolsPro, c.GolsContra));
        Assert.Equal(53, c.Aproveitamento); // 8 de 15 pontos
    }

    [Fact]
    public void Recortes_ComecaPeloTotal_ESeparaCasaEFora()
    {
        var total = CampanhaTimeHelper.Recortes(Time, Jogos)[0];
        Assert.Equal((0, ""), (total.Temporada, total.Competicao));
        Assert.Equal(5, total.Total.Jogos);
        Assert.Equal((2, 1, 1), (total.Casa.Jogos, total.Casa.Vitorias, total.Casa.Empates));
        Assert.Equal((3, 1, 1, 1), (total.Fora.Jogos, total.Fora.Vitorias, total.Fora.Empates, total.Fora.Derrotas));
    }

    [Fact]
    public void Recortes_JuntaCompeticaoDeMesmoNome_ESoTrazCombinacaoComJogo()
    {
        var r = CampanhaTimeHelper.Recortes(Time, Jogos);
        int De(int temporada, string comp) =>
            r.SingleOrDefault(x => x.Temporada == temporada && x.Competicao == comp)?.Total.Jogos ?? 0;

        Assert.Equal(2, De(0, "Libertadores"));
        Assert.Equal(1, De(2025, "Libertadores"));
        Assert.Equal(3, De(2026, "Brasileiro"));
        Assert.DoesNotContain(r, x => x.Temporada == 2025 && x.Competicao == "Brasileiro");
        Assert.Equal(De(0, ""), De(2025, "") + De(2026, ""));
    }

    private static Jogo Em(DateTime utc, int pro, int contra)
    {
        var jogo = J(true, pro, contra);
        jogo.Data = utc;
        return jogo;
    }

    [Fact]
    public void PorMes_AcumulaPontos_EMantemMesSemJogo()
    {
        var meses = CampanhaTimeHelper.PorMes(Time, new[]
        {
            Em(new DateTime(2027, 1, 20), 2, 0),
            Em(new DateTime(2026, 10, 10), 1, 0),
            Em(new DateTime(2026, 10, 17), 1, 1),
            Em(new DateTime(2026, 11, 5), 0, 1),
            J(true, 5, 0), // sem data
        });

        Assert.Equal(
            new[] { (2026, 10, 4, 4), (2026, 11, 0, 4), (2026, 12, 0, 4), (2027, 1, 3, 7) },
            meses.Select(m => (m.Ano, m.Mes, m.Total.Pontos, m.Acumulado)));
        Assert.Equal(1, meses[1].Total.Jogos);
        Assert.Equal(0, meses[2].Total.Jogos);
    }

    [Fact]
    public void PorMes_UsaOHorarioDeBrasilia()
    {
        // 1h de 1/9 em UTC ainda são 22h de 31/8 no Brasil
        var mes = Assert.Single(CampanhaTimeHelper.PorMes(Time, new[] { Em(new DateTime(2026, 9, 1, 1, 0, 0), 1, 0) }));
        Assert.Equal(8, mes.Mes);
    }

    [Fact]
    public void TimeSemJogos_TemTotalZerado()
    {
        var total = Assert.Single(CampanhaTimeHelper.Recortes(Time, Array.Empty<Jogo>()));
        Assert.Equal(0, total.Total.Jogos);
        Assert.Equal(0, total.Total.Aproveitamento);
        Assert.Empty(total.Meses);
    }

    [Theory]
    [InlineData(true, 2, 1, "V")]
    [InlineData(false, 2, 1, "V")]
    [InlineData(false, 0, 1, "D")]
    [InlineData(true, 1, 1, "E")]
    public void Resultado_ValeParaMandanteEVisitante(bool casa, int pro, int contra, string esperado) =>
        Assert.Equal(esperado, CampanhaTimeHelper.Resultado(Time, J(casa, pro, contra)));
}
