using ControleFutebolWeb.Helpers;

namespace ControleFutebolWeb.Tests.Helpers;

public class InfosHelperTests
{
    private static readonly DateTime Dia = new(2026, 12, 1);

    private static InfoTime Info(int id, int time, int dia, string tipo = "Sondagem", bool doJogo = false, int ordem = 0) =>
        new(id, time, doJogo, tipo, Dia.AddDays(dia), ordem);

    [Fact]
    public void MaisRecentes_JuntaAnotacaoEJogoELimitaPorTime()
    {
        var infos = Enumerable.Range(1, 7).Select(i => Info(i, 10, i))
            .Append(Info(3, 10, 20, InfosHelper.DoJogo, doJogo: true))
            .Append(Info(99, 20, 1));

        var r = InfosHelper.MaisRecentes(infos, InfosHelper.TiposValidos(null), 5);

        Assert.Equal(new[] { 3, 7, 6, 5, 4 }, r[10].Select(i => i.Id));
        Assert.True(r[10][0].DoJogo);
        Assert.Single(r[20]);
    }

    [Fact]
    public void MaisRecentes_FiltraOTipoAntesDeLimitar()
    {
        // Cinco curiosidades automáticas mais novas não podem esconder a sondagem.
        var infos = Enumerable.Range(1, 5).Select(i => Info(i, 10, 10 + i, "Curiosidade")).Append(Info(6, 10, 1));

        var r = InfosHelper.MaisRecentes(infos, InfosHelper.TiposValidos(["Sondagem"]), 5);

        Assert.Equal(6, Assert.Single(r[10]).Id);
    }

    [Fact]
    public void MaisRecentes_NoMesmoJogo_UltimaEscritaVemPrimeiro()
    {
        var infos = new[] { Info(8, 10, 1, InfosHelper.DoJogo, true, 1), Info(4, 10, 1, InfosHelper.DoJogo, true, 2) };

        var r = InfosHelper.MaisRecentes(infos, InfosHelper.TiposValidos(null), 5);

        Assert.Equal(new[] { 4, 8 }, r[10].Select(i => i.Id));
    }

    [Theory]
    [InlineData("Demissão", "Demissão")]
    [InlineData(null, InfosHelper.SemCategoria)]
    [InlineData("", InfosHelper.SemCategoria)]
    [InlineData("Outra", InfosHelper.SemCategoria)]
    [InlineData(InfosHelper.DoJogo, InfosHelper.SemCategoria)]
    public void TipoDaCategoria(string? categoria, string esperado) =>
        Assert.Equal(esperado, InfosHelper.TipoDaCategoria(categoria));

    [Fact]
    public void TiposValidos_SemNenhumConhecidoValemTodos()
    {
        Assert.Equal(InfosHelper.Tipos.Length, InfosHelper.TiposValidos(["xyz"]).Count);
        Assert.Equal(new[] { "Sondagem" }, InfosHelper.TiposValidos(["Sondagem", "xyz"]));
    }
}
