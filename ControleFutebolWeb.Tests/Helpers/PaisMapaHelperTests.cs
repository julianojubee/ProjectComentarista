using System.Text.Json;
using ControleFutebolWeb.Helpers;

namespace ControleFutebolWeb.Tests.Helpers;

public class PaisMapaHelperTests
{
    [Theory]
    [InlineData("Brasil", "br")]
    [InlineData("Italia", "it")]
    [InlineData("Ucrânia", "ua")]
    [InlineData("Inglaterra", "gb-eng")]
    [InlineData("Republic of Ireland", "ie")]
    [InlineData("Faroe Islands", "fo")]
    [InlineData("Países Baixos", "nl")]
    [InlineData("EUA", "us")]
    [InlineData("South-Africa", "za")]
    [InlineData("Europa", null)]
    [InlineData("World", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Codigo_ConverteONomeDoCadastro(string? nome, string? esperado) =>
        Assert.Equal(esperado, PaisMapaHelper.Codigo(nome));

    [Theory]
    [InlineData("Premier League", "Inglaterra", false, "gb-eng")]
    [InlineData("Copa do Brasil", "America do Sul", false, "br")]
    [InlineData("Bundesliga", "Europa", false, "de")]
    [InlineData("Bundesliga", "Áustria", false, "at")]
    [InlineData("Major League Soccer", "EUA", false, "us")]
    [InlineData("Campeonto Russo", "Europa", false, "ru")]
    [InlineData("Campeonato Ucraniano Segunda divisão", "Europa", false, "ua")]
    [InlineData("SulAmericana", "Brasil", false, null)]
    [InlineData("Champions League", "Europa", false, null)]
    [InlineData("Copa do Mundo", "Mundo", true, null)]
    public void CodigoDaCompeticao_CorrigeRegiaoTrocada(string nome, string regiao, bool selecoes, string? esperado) =>
        Assert.Equal(esperado, PaisMapaHelper.CodigoDaCompeticao(nome, regiao, selecoes));

    // A lista curada é editada à mão: código que não existe no mapa sumiria sem aviso.
    [Fact]
    public void ListaCurada_SoUsaPaisesDoMapa_EUmCampeaoPorEdicao()
    {
        using var mapa = Abrir("mapa-mundi.json");
        using var curada = Abrir("futebol-pelo-mundo.json");
        var codigos = mapa.RootElement.GetProperty("paises").EnumerateArray()
            .Select(p => p.GetProperty("c").GetString()!).ToHashSet();

        foreach (var torneio in curada.RootElement.GetProperty("torneios").EnumerateArray())
        {
            foreach (var campo in new[] { "sedes", "futuras", "campeoes" })
                Assert.All(torneio.GetProperty(campo).EnumerateObject(), p => Assert.Contains(p.Name, codigos));

            // A Copa América teve duas edições em 1959.
            var anos = torneio.GetProperty("campeoes").EnumerateObject()
                .SelectMany(p => p.Value.EnumerateArray().Select(a => a.GetInt32())).Where(a => a != 1959).ToList();
            Assert.Equal(anos.Count, anos.Distinct().Count());
        }
    }

    private static JsonDocument Abrir(string arquivo)
    {
        var pasta = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(pasta!.FullName, "ControleFutebolWeb", "wwwroot"))) pasta = pasta.Parent;
        return JsonDocument.Parse(File.ReadAllText(Path.Combine(pasta.FullName, "ControleFutebolWeb", "wwwroot", "data", arquivo)));
    }
}
