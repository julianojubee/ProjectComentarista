using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Models;
using ControleFutebolWeb.Models.ViewModels;
using Xunit;

namespace ControleFutebolWeb.Tests.Helpers;

public class CompeticaoResumoHelperTests
{
    private static int _id;

    private static Jogo J(int casa, int fora, int? gc, int? gf, string? grupo = null, int dia = 1) => new()
    {
        Id = ++_id,
        TimeCasaId = casa,
        TimeVisitanteId = fora,
        TimeCasa = new Time { Id = casa, Nome = "T" + casa },
        TimeVisitante = new Time { Id = fora, Nome = "T" + fora },
        PlacarCasa = gc,
        PlacarVisitante = gf,
        Grupo = grupo,
        Rodada = dia,
        Data = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddDays(dia),
    };

    private static DestaqueCompeticao? Destaque(string tipo, params Jogo[] jogos) => Destaque(tipo, new List<CompeticaoFase>(), jogos);

    private static DestaqueCompeticao? Destaque(string tipo, List<CompeticaoFase> fases, params Jogo[] jogos)
    {
        var painel = CompeticaoPainelBuilder.Montar(new Competicao { Tipo = tipo }, fases, jogos.ToList());
        return CompeticaoResumoHelper.Destaque(painel, PainelJogosRodadasHelper.Montar(jogos), jogos.All(CampanhaTimeHelper.TemPlacar));
    }

    [Fact]
    public void PreliminarDaChampions_NaoEntraNaTabela()
    {
        var painel = CompeticaoPainelBuilder.Montar(new Competicao { Tipo = "PONTOS_CORRIDOS" }, new(), new List<Jogo>
        {
            J(1, 9, 3, 0, "2nd Qualifying Round"),
            J(1, 2, 1, 0, "League Stage - 1"),
        });

        Assert.Equal(new[] { 1, 2 }, painel.Classificacao.Select(c => c.TimeId));
        Assert.Equal((1, 3), (painel.Classificacao[0].Jogos, painel.Classificacao[0].Pontos));
        Assert.Equal("2ª fase eliminatória", Assert.Single(painel.FasesMataMata).Nome);
    }

    [Fact]
    public void Recortes_SeparamCasaEFora_EDaoAFormaDoMaisAntigoAoMaisNovo()
    {
        var r = CompeticaoResumoHelper.Recortes(new[]
        {
            J(1, 2, 0, 1, dia: 6),
            J(1, 2, 2, 0, dia: 1),
            J(2, 1, 1, 1, dia: 2),
            J(1, 2, null, null, dia: 9),
        });

        Assert.Equal("VED", r[1].Forma);
        Assert.Equal(("VD", "E"), (r[1].FormaCasa, r[1].FormaFora));
        Assert.Equal((2, 3, 1), (r[1].Casa.Jogos, r[1].Casa.Pontos, r[1].Casa.SaldoGols));
        Assert.Equal((1, 1), (r[1].Fora.Jogos, r[1].Fora.Pontos));
        Assert.Equal(1, r[1].Casa.Posicao);
        Assert.Equal(1, r[2].Fora.Posicao); // 3 pontos fora, contra 1 do outro
    }

    [Fact]
    public void Forma_ParaNosUltimosCinco()
    {
        var jogos = Enumerable.Range(1, 7).Select(d => J(1, 2, d <= 2 ? 0 : 1, d <= 2 ? 1 : 0, dia: d)).ToList();
        Assert.Equal("VVVVV", CompeticaoResumoHelper.Recortes(jogos)[1].Forma);
    }

    [Fact]
    public void TurnoEReturnoCompletos_DaoCampeao_ComJogoFaltandoELider()
    {
        Assert.Equal("campeão, 6 pontos", Destaque("PONTOS_CORRIDOS", J(1, 2, 1, 0), J(2, 1, 0, 1, dia: 2))!.Legenda);
        Assert.Equal("líder, 3 pontos", Destaque("PONTOS_CORRIDOS", J(1, 2, 1, 0), J(2, 1, null, null, dia: 2))!.Legenda);
        // Só o turno importado: não dá para garantir que acabou
        Assert.Equal("líder, 3 pontos", Destaque("PONTOS_CORRIDOS", J(1, 2, 1, 0))!.Legenda);
    }

    [Fact]
    public void PlayoffDeRebaixamento_NaoTiraOTituloDoLider()
    {
        var d = Destaque("PONTOS_CORRIDOS", J(1, 2, 1, 0), J(2, 1, 0, 1, dia: 2), J(2, 50, 0, 3, "Final", 5));
        Assert.Equal(("T1", "campeão, 6 pontos"), (d!.Texto, d.Legenda));
    }

    [Fact]
    public void FinalEntreTimesDaTabela_DecideOTitulo()
    {
        var liga = new[] { J(1, 2, 1, 0), J(2, 1, 0, 1, dia: 2) };
        Assert.Equal(("T2", "campeão"), Par(Destaque("PONTOS_CORRIDOS", liga.Append(J(1, 2, 0, 1, "Final", 5)).ToArray())));
        Assert.Equal(("Final", "fase atual"), Par(Destaque("PONTOS_CORRIDOS", liga.Append(J(1, 2, null, null, "Final", 4000)).ToArray())));
    }

    [Fact]
    public void MataMata_MostraAFaseOuOCampeao()
    {
        var semis = new[] { J(1, 2, 1, 0, "Semi-finals"), J(3, 4, 2, 0, "Semi-finals") };
        Assert.Equal("última fase disputada", Destaque("MATA_MATA", semis)!.Legenda);
        Assert.Equal("próximos jogos", Destaque("MATA_MATA", J(1, 2, null, null, "Semi-finals", 4000))!.Legenda);
        Assert.Equal(("T3", "campeão"), Par(Destaque("MATA_MATA", semis.Append(J(1, 3, 0, 1, "Final", 4)).ToArray())));
    }

    [Fact]
    public void DoisTorneiosNoAno_FicaComOLiderDaTabelaAnual()
    {
        var fases = new List<CompeticaoFase>
        {
            new() { Id = 1, Nome = "Apertura", Tipo = "PONTOS_CORRIDOS", Ordem = 1, RoundsPattern = "Apertura" },
            new() { Id = 2, Nome = "Mata-mata", Tipo = "MATA_MATA", Ordem = 2, RoundsPattern = "Final" },
            new() { Id = 3, Nome = "Clausura", Tipo = "PONTOS_CORRIDOS", Ordem = 3, RoundsPattern = "Clausura" },
        };
        var d = Destaque("PONTOS_CORRIDOS", fases,
            J(1, 2, 1, 0, "Apertura - 1"), J(1, 2, 0, 1, "Final", 2), J(1, 2, 2, 0, "Clausura - 1", 3));
        Assert.Equal(("T1", "líder, 6 pontos"), Par(d));
    }

    [Fact]
    public void NomesNoTopo_TrataEmpate()
    {
        Assert.Equal("A", CompeticaoResumoHelper.NomesNoTopo(new[] { ("A", 3), ("B", 2) }));
        Assert.Equal("A e B", CompeticaoResumoHelper.NomesNoTopo(new[] { ("A", 3), ("B", 3), ("C", 1) }));
        Assert.Equal("A e outros", CompeticaoResumoHelper.NomesNoTopo(new[] { ("A", 3), ("B", 3), ("C", 3) }));
    }

    private static (string, string) Par(DestaqueCompeticao? d) => (d!.Texto, d.Legenda);
}
