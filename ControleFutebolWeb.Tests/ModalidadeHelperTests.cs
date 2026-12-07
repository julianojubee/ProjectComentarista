using ControleFutebolWeb.Helpers;
using Xunit;

namespace ControleFutebolWeb.Tests;

public class ModalidadeHelperTests
{
    [Theory]
    [InlineData("Brasileirão Feminino", true)]
    [InlineData("Libertadores Feminina", true)]
    [InlineData("Copinha Feminina", true)]
    [InlineData("Mundial Sub-20 Feminino", true)]
    [InlineData("Champions League Women", true)]
    [InlineData("TESTE Mundial Sub-20 Fem 2024", true)]
    [InlineData("Campeonato Brasileiro", false)]
    [InlineData("Libertadores", false)]
    [InlineData("Amistosos Internacionais", false)]
    public void CompeticaoFeminina(string nome, bool esperado) =>
        Assert.Equal(esperado, ModalidadeHelper.CompeticaoFeminina(nome));

    [Theory]
    [InlineData("Flamengo W", true)]
    [InlineData("Brasil Feminino", true)]
    [InlineData("Brasil Sub-20 (F)", true)]
    [InlineData("Flamengo", false)]
    [InlineData("Brasil", false)]
    [InlineData(null, false)]
    public void TimeFeminino(string? nome, bool esperado) =>
        Assert.Equal(esperado, ModalidadeHelper.TimeFeminino(nome));

    [Theory]
    [InlineData("m", "M")]
    [InlineData("Feminino", "F")]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Normalizar(string? entrada, string? esperado) =>
        Assert.Equal(esperado, ModalidadeHelper.Normalizar(entrada));
}
