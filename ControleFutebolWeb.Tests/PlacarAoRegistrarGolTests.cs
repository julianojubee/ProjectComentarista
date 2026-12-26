using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Models;
using Xunit;

namespace ControleFutebolWeb.Tests;

/// <summary>
/// Registrar um gol à mão num jogo sem placar gravado: a conta tem de partir dos gols já
/// lançados. Antes começava do zero, e um 2 a 0 virava 1 a 0.
/// </summary>
public class PlacarAoRegistrarGolTests
{
    // 2 a 1: um gol da casa, um gol contra a favor da casa e um do visitante
    private static readonly GolResumo[] Lancados =
    {
        new(1, 16, "N. Jackson", null, false, true),
        new(2, 28, "I. Gruev", null, true, true),
        new(3, 50, "H. Wilson", null, false, false),
    };

    [Fact]
    public void SemPlacarGravado_SomaAosGolsLancadosDaqueleLado()
    {
        var casa = new Jogo();
        GolResumoHelper.SomarAoPlacar(casa, Lancados, contaParaCasa: true);
        Assert.Equal(3, casa.PlacarCasa);
        Assert.Null(casa.PlacarVisitante); // jogo não passa a constar como encerrado

        var visitante = new Jogo();
        GolResumoHelper.SomarAoPlacar(visitante, Lancados, contaParaCasa: false);
        Assert.Equal(2, visitante.PlacarVisitante);
        Assert.Null(visitante.PlacarCasa);
    }

    [Fact]
    public void ComPlacarGravado_OPlacarMandaMesmoSeFaltarGolLancado()
    {
        var jogo = new Jogo { PlacarCasa = 4, PlacarVisitante = 0 };
        GolResumoHelper.SomarAoPlacar(jogo, Lancados, contaParaCasa: true);
        Assert.Equal(5, jogo.PlacarCasa);
        Assert.Equal(0, jogo.PlacarVisitante);
    }

    [Fact]
    public void SemPlacarESemGols_PrimeiroGolValeUm()
    {
        var jogo = new Jogo();
        GolResumoHelper.SomarAoPlacar(jogo, Array.Empty<GolResumo>(), contaParaCasa: true);
        Assert.Equal(1, jogo.PlacarCasa);
    }

    [Fact]
    public void RemoverSemPlacarGravado_NaoGravaZero()
    {
        var jogo = new Jogo();
        GolResumoHelper.DescontarDoPlacar(jogo, contouParaCasa: true);
        GolResumoHelper.DescontarDoPlacar(jogo, contouParaCasa: false);
        Assert.Null(jogo.PlacarCasa);
        Assert.Null(jogo.PlacarVisitante);
    }

    [Fact]
    public void RemoverComPlacarGravado_DescontaSoDaqueleLadoESemFicarNegativo()
    {
        var jogo = new Jogo { PlacarCasa = 2, PlacarVisitante = 0 };
        GolResumoHelper.DescontarDoPlacar(jogo, contouParaCasa: true);
        GolResumoHelper.DescontarDoPlacar(jogo, contouParaCasa: false);
        Assert.Equal(1, jogo.PlacarCasa);
        Assert.Equal(0, jogo.PlacarVisitante);
    }
}
