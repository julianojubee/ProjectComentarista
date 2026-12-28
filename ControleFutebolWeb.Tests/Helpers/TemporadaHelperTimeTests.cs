using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Models;
using Xunit;

namespace ControleFutebolWeb.Tests.Helpers;

public class TemporadaHelperTimeTests
{
    private const int LaLiga = 1, Mundial = 2, Brasileiro = 3;
    private static readonly int[] Europeias = { LaLiga };

    [Theory]
    [InlineData(new[] { LaLiga, LaLiga, Mundial }, "2026/27")] // Mundial não muda o clube europeu
    [InlineData(new[] { Brasileiro, Brasileiro, LaLiga }, "2026")]
    [InlineData(new int[0], "2026")]
    public void RotuloDoTime_SegueOCalendarioDaMaioriaDosJogos(int[] competicoes, string esperado)
    {
        var jogos = competicoes.Select(c => new Jogo { CompeticaoId = c }).ToList();
        Assert.Equal(esperado, TemporadaHelper.Rotulo(2026, TemporadaHelper.TimeCruzaAno(jogos, Europeias)));
    }
}
