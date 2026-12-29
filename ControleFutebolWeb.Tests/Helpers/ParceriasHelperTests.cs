using ControleFutebolWeb.Helpers;
using static ControleFutebolWeb.Helpers.ParceriasHelper;

namespace ControleFutebolWeb.Tests.Helpers;

public class ParceriasHelperTests
{
    private const int Ana = 1, Bia = 2;
    private static int _id;

    private static JogoDoJogador J(int pro, int contra, double? nota, int time = 10, int temporada = 2026,
        params (int Id, int De, int Ate)[] com) =>
        new(++_id, time, temporada, pro, contra, nota, 0, 0, new Intervalo(0, 90),
            com.ToDictionary(c => c.Id, c => new Intervalo(c.De, c.Ate)), new Dictionary<int, int>());

    private static IEnumerable<JogoDoJogador> Varios(int n, Func<JogoDoJogador> criar) =>
        Enumerable.Range(0, n).Select(_ => criar());

    [Theory]
    [InlineData(true, 90, null, null, 0, 90)]
    [InlineData(true, 60, null, 60, 0, 60)]
    [InlineData(true, 40, null, null, 0, 40)]    // expulso
    [InlineData(false, 25, 65, null, 65, 90)]
    [InlineData(false, 25, null, null, 65, 90)]  // entrada sem a troca registrada
    [InlineData(true, 120, null, null, 0, 120)]  // prorrogação
    [InlineData(true, null, null, 70, 0, 70)]    // jogo sem estatística
    public void EmCampo_calcula_o_trecho(bool titular, int? minutos, int? entrou, int? saiu, int de, int ate) =>
        Assert.Equal(new Intervalo(de, ate), EmCampo(titular, minutos, entrou, saiu));

    [Theory]
    [InlineData(false, null)]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    public void EmCampo_reserva_que_nao_entrou(bool titular, int? minutos) =>
        Assert.Null(EmCampo(titular, minutos, null, null));

    [Fact]
    public void Avaliar_separa_com_sem_e_ignora_pouco_tempo_junto()
    {
        var p = Avaliar(new[]
        {
            J(2, 0, 8, com: (Ana, 0, 90)),
            J(1, 1, 7, com: (Ana, 60, 90)),
            J(0, 5, 3, com: (Ana, 80, 90)), // dez minutos: fora dos dois lados
            J(0, 1, 5),
        }, new[] { Ana });

        Assert.Equal(2, p.Com.Jogos);
        Assert.Equal(1, p.Sem.Jogos);
        Assert.Equal(120, p.Minutos);
        Assert.Equal(7.5, p.Com.Nota);
        Assert.Equal(2, p.Com.Pontos);
        Assert.Equal(5, p.Sem.Nota);
        Assert.Null(p.Forca); // amostra pequena
    }

    [Fact]
    public void Avaliar_nao_compara_com_outro_time_nem_outra_temporada()
    {
        var p = Avaliar(new[]
        {
            J(2, 0, 8, com: (Ana, 0, 90)),
            J(0, 1, 4, time: 99),
            J(0, 1, 4, temporada: 2025),
        }, new[] { Ana });

        Assert.Equal(1, p.Com.Jogos);
        Assert.Equal(0, p.Sem.Jogos);
    }

    [Fact]
    public void Avaliar_trio_exige_todos_ao_mesmo_tempo()
    {
        var p = Avaliar(new[]
        {
            J(1, 0, 7, com: new[] { (Ana, 0, 90), (Bia, 0, 90) }),
            J(1, 0, 7, com: new[] { (Ana, 0, 50), (Bia, 50, 90) }), // um no lugar do outro
            J(1, 0, 7, com: (Ana, 0, 90)),
        }, new[] { Ana, Bia });

        Assert.Equal(1, p.Com.Jogos);
        Assert.Equal(1, p.Sem.Jogos);
    }

    [Fact]
    public void Montar_poe_cada_parceria_no_lado_certo()
    {
        var jogos = Varios(10, () => J(2, 0, 8, com: (Ana, 0, 90)))
            .Concat(Varios(10, () => J(0, 2, 5, com: (Bia, 0, 90)))).ToList();

        var r = Montar(jogos);

        Assert.Equal(Ana, Assert.Single(r.Melhores).Companheiros[0]);
        Assert.Equal(Bia, Assert.Single(r.Piores).Companheiros[0]);
        Assert.Equal(Confianca.SinalForte, r.Melhores[0].Confianca);
        Assert.Empty(r.SemComparacao);
    }

    [Fact]
    public void Montar_mesma_diferenca_com_mais_jogos_vem_antes()
    {
        // Mesmas médias com e sem; Ana em 20 jogos, Bia em 5.
        var jogos = Varios(20, () => J(1, 0, 7, com: (Ana, 0, 90)))
            .Concat(Varios(20, () => J(0, 0, 6)))
            .Concat(Varios(5, () => J(1, 0, 7, time: 20, com: (Bia, 0, 90))))
            .Concat(Varios(5, () => J(0, 0, 6, time: 20))).ToList();

        Assert.Equal(new[] { Ana, Bia }, Montar(jogos).Melhores.Select(p => p.Companheiros[0]));
    }

    [Fact]
    public void Montar_quem_joga_sempre_junto_fica_sem_comparacao()
    {
        var r = Montar(Varios(16, () => J(2, 0, 7, com: (Ana, 0, 90))).ToList());

        Assert.Empty(r.Melhores);
        Assert.Empty(r.Piores);
        Assert.Equal(16, Assert.Single(r.SemComparacao).Com.Jogos);
    }

    [Fact]
    public void Poucos_jogos_nao_passam_de_indicio()
    {
        var jogos = Varios(5, () => J(3, 0, 9, com: (Ana, 0, 90))).Concat(Varios(3, () => J(0, 3, 4))).ToList();

        var p = Avaliar(jogos, new[] { Ana });

        Assert.True(p.Forca > 2);
        Assert.Equal(Confianca.Indicio, p.Confianca);
    }

    [Theory]
    [InlineData(null, null, 4, null, null)]
    [InlineData(20, null, 2, 20, null)]
    [InlineData(20, 2026, 1, 20, 2026)]
    [InlineData(null, 2025, 2, null, 2025)]
    [InlineData(20, 2024, 2, 20, null)]  // temporada que só existe no outro time
    [InlineData(99, null, 4, null, null)] // time em que não jogou
    public void Filtrar_por_time_e_temporada(int? time, int? temporada, int total, int? timeVale, int? temporadaVale)
    {
        var jogos = new[]
        {
            J(1, 0, 7, time: 10, temporada: 2024), J(1, 0, 7, time: 10, temporada: 2025),
            J(1, 0, 7, time: 20, temporada: 2025), J(1, 0, 7, time: 20, temporada: 2026),
        };

        var r = Filtrar(jogos, time, temporada);

        Assert.Equal((total, timeVale, temporadaVale), (r.Jogos.Count, r.TimeId, r.Temporada));
    }

    [Fact]
    public void Sem_notas_a_forca_usa_so_o_time()
    {
        var jogos = Varios(6, () => J(1, 0, null, com: (Ana, 0, 90))).Concat(Varios(6, () => J(0, 1, null))).ToList();

        var p = Avaliar(jogos, new[] { Ana });

        Assert.Null(p.Com.Nota);
        Assert.True(p.Forca > 2);
    }
}
