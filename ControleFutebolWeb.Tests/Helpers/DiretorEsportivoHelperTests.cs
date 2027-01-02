using ControleFutebolWeb.Helpers;
using static ControleFutebolWeb.Helpers.DiretorEsportivoHelper;

namespace ControleFutebolWeb.Tests.Helpers
{
    public class DiretorEsportivoHelperTests
    {
        private static readonly DateOnly Hoje = new(2027, 1, 2);

        private static Avaliado J(int id, string funcao, int nota, int minutos = 2000, int time = 1, long? valor = 1_000_000,
            int? idade = 25, DateOnly? contrato = null, bool emprestado = false, double desarmes = 50, char? lado = null) =>
            new(id, $"J{id}", time, $"T{time}", idade, funcao, minutos,
                new NotaFuncaoHelper.Nota(nota, [new("desarmes", "Desarmes /90", 2, desarmes, 3)]), valor, contrato, emprestado, lado);

        private static Posicao Volante(params Avaliado[] titulares) =>
            new("VOL", 1, 40, titulares.Select(t => new Titular(t, false)).ToList(), []);

        [Fact]
        public void Toda_formacao_tem_onze_jogadores() =>
            Assert.All(FormacoesConhecidas, f => Assert.Equal(11, Vagas(f)!.Values.Sum()));

        [Fact]
        public void Formacao_desconhecida_nao_vira_padrao()
        {
            Assert.Null(Vagas("9-0-1"));
            Assert.Null(Vagas(null));
        }

        [Fact]
        public void Diagnostico_comeca_pela_mais_fraca_e_titular_e_quem_mais_jogou()
        {
            var r = Diagnosticar([J(1, "ZAG", 70), J(2, "ZAG", 60), J(3, "ZAG", 99, minutos: 950), J(4, "ATA", 30)], Vagas("4-3-3")!);

            Assert.Equal(("ATA", 30), (r[0].Funcao, r[0].Nivel));
            var zaga = r.Single(p => p.Funcao == "ZAG");
            Assert.Equal(65, zaga.Nivel);
            Assert.Equal(3, Assert.Single(zaga.Reservas).Id);
            // Sem ninguém avaliado não é "fraca": é "não sei", e vai para o fim.
            Assert.All(r.Skip(2), p => Assert.Null(p.Nivel));
        }

        [Fact]
        public void Sobra_de_uma_funcao_cobre_a_vizinha_sem_tirar_titular_de_ninguem()
        {
            var r = Diagnosticar([J(1, "MC", 60, 3000), J(2, "MC", 50, 2500), J(3, "MC", 40, 2000)], Vagas("4-3-3")!);

            Assert.Equal([1, 2], r.Single(p => p.Funcao == "MC").Titulares.Select(t => t.Jogador.Id));
            var volante = r.Single(p => p.Funcao == "VOL");
            Assert.True(Assert.Single(volante.Titulares).Improvisado);
            Assert.Equal(3, volante.Titulares[0].Jogador.Id);
            Assert.Null(volante.Nivel);   // a nota de meia central não diz o nível do volante
            Assert.Empty(r.Single(p => p.Funcao == "MC").Reservas);
        }

        [Fact]
        public void Busca_respeita_orcamento_idade_funcao_emprestimo_e_ganho_minimo()
        {
            var mercado = new[]
            {
                J(10, "VOL", 60, time: 2),
                J(11, "VOL", 90, time: 2, valor: 6_000_000),     // caro
                J(12, "VOL", 90, time: 2, valor: null),          // valor desconhecido
                J(13, "VOL", 90, time: 2, idade: 31),            // velho
                J(14, "VOL", 90, time: 2, idade: null),          // idade desconhecida
                J(15, "VOL", 90, time: 2, emprestado: true),
                J(16, "ZAG", 90, time: 2),
                J(17, "VOL", 90, time: 1),                       // já é do clube
                J(18, "VOL", 44, time: 2),                       // ganho pequeno
            };

            var r = Buscar(Volante(J(1, "VOL", 40)), mercado, 1, 5_000_000, Hoje, idadeMax: 30);

            Assert.Equal(10, Assert.Single(r.Reforcos).Jogador.Id);
            Assert.Equal((1, 20), (r.Substitui!.Id, r.Reforcos[0].Ganho));
        }

        [Theory]
        [InlineData(PrioridadeReforco.ProntoParaJogar, 1)]
        [InlineData(PrioridadeReforco.CustoBeneficio, 2)]
        [InlineData(PrioridadeReforco.Promessa, 3)]
        public void Prioridade_muda_quem_vem_primeiro(PrioridadeReforco prioridade, int esperado)
        {
            var mercado = new[]
            {
                J(1, "VOL", 80, time: 2, valor: 10_000_000, idade: 30),
                J(2, "VOL", 75, time: 2, valor: 500_000, idade: 30),
                J(3, "VOL", 60, time: 2, valor: 5_000_000, idade: 20),
            };

            Assert.Equal(esperado, Buscar(Volante(J(9, "VOL", 40)), mercado, 1, 10_000_000, Hoje, prioridade: prioridade).Reforcos[0].Jogador.Id);
        }

        [Fact]
        public void Motivo_compara_com_o_titular_e_avisa_de_contrato_e_preco()
        {
            var mercado = new[]
            {
                J(1, "VOL", 80, time: 2, valor: 4_000_000, desarmes: 90, contrato: new DateOnly(2027, 6, 30)),
                J(2, "VOL", 70, time: 2, valor: 1_000_000, desarmes: 10, contrato: new DateOnly(2026, 12, 31)),
            };

            var r = Buscar(Volante(J(9, "VOL", 40, desarmes: 30)), mercado, 1, 5_000_000, Hoje, prioridade: PrioridadeReforco.ProntoParaJogar).Reforcos;

            Assert.Contains("Desarmes por 90 min: melhor que 90% da posição (J9: 30%)", r[0].Motivos[0]);
            Assert.Contains(r[0].Motivos, m => m.Contains("pré-contrato"));
            Assert.Equal((2_200_000, 5_320_000, false), (r[0].PrecoDe, r[0].PrecoAte, r[0].CabeComFolga));
            Assert.Contains(r[0].Atencao, a => a.Contains("passar do orçamento"));

            Assert.Contains(r[1].Atencao, a => a.Contains("conferir se renovou"));
            Assert.Contains(r[1].Atencao, a => a.Contains("só 10%"));
            Assert.True(r[1].CabeComFolga);
        }

        [Fact]
        public void Posicao_sem_ninguem_avaliado_ainda_pode_ser_buscada()
        {
            var r = Buscar(new Posicao("VOL", 1, null, [], []), [J(1, "VOL", 20, time: 2)], 1, 5_000_000, Hoje);

            Assert.Null(r.Substitui);
            Assert.Null(Assert.Single(r.Reforcos).Ganho);
        }

        [Theory]
        [InlineData("2026-12-31", 6, true)]   // já venceu
        [InlineData("2027-07-02", 6, true)]   // no último dia do prazo
        [InlineData("2027-07-03", 6, false)]
        [InlineData("2027-07-03", 12, true)]
        [InlineData(null, 12, false)]         // sem data não é "acabando"
        public void Filtro_de_contrato_pega_vencido_e_quem_acaba_no_prazo(string? fim, int meses, bool esperado) =>
            Assert.Equal(esperado, ContratoAcabaEm(fim == null ? null : DateOnly.Parse(fim), Hoje, meses));

        [Theory]
        [InlineData(40, 45, "+5")]
        [InlineData(45, 40, "−5")]
        [InlineData(40, 40, "")]
        [InlineData(null, 40, "")]
        [InlineData(40, null, "")]
        public void Variacao_so_aparece_quando_mudou(int? antes, int? depois, string esperado) =>
            Assert.Equal(esperado, Variacao(antes, depois));

        private static Posicao P(string funcao, int nota, int id) =>
            new(funcao, 1, nota, [new Titular(J(id, funcao, nota), false)], []);

        [Fact]
        public void Plano_divide_o_dinheiro_pela_soma_dos_ganhos_e_nao_gasta_tudo_no_melhor()
        {
            var mercado = new[]
            {
                J(10, "VOL", 90, time: 2, valor: 10_000_000), J(11, "VOL", 75, time: 2, valor: 5_000_000),
                J(20, "ATA", 70, time: 2, valor: 5_000_000), J(21, "ATA", 60, time: 2, valor: 1_000_000),
            };

            var r = Planejar([P("VOL", 40, 1), P("ATA", 40, 2)], mercado, 1, 10_000_000, Hoje, prioridade: PrioridadeReforco.ProntoParaJogar);

            Assert.Equal([11, 20], r.Compras.Select(c => c.Reforco.Jogador.Id));   // 35 + 30 > 50
            Assert.Equal((10_000_000, 0, false), (r.Custo, r.Sobra, r.CabeComFolga));
            Assert.Empty(r.SemCompra);
        }

        [Fact]
        public void Plano_bate_com_a_forca_bruta()
        {
            var sorte = new Random(7);
            for (var rodada = 0; rodada < 40; rodada++)
            {
                var funcoes = new[] { "VOL", "ATA", "ZAG", "MEI" };
                var mercado = funcoes.SelectMany((f, i) => Enumerable.Range(0, 7).Select(n =>
                    J(100 * i + n + 10, f, sorte.Next(30, 99), time: 2, valor: sorte.Next(1, 90) * 100_000))).ToList();
                const long orcamento = 12_000_000;

                var r = Planejar(funcoes.Select((f, i) => P(f, 40, i + 1)), mercado, 1, orcamento, Hoje, prioridade: PrioridadeReforco.ProntoParaJogar);

                var somas = new List<(long Custo, int Ganho)> { (0, 0) };
                foreach (var f in funcoes)
                    somas = somas.Concat(from s in somas from j in mercado
                                         where j.Funcao == f && j.Nota.Valor >= 40 + GanhoMinimo
                                         select (s.Custo + j.Valor!.Value, s.Ganho + j.Nota.Valor - 40)).ToList();
                Assert.Equal(somas.Where(s => s.Custo <= orcamento).Max(s => s.Ganho), r.Compras.Sum(c => c.Reforco.Ganho!.Value));
                Assert.True(r.Custo <= orcamento);
            }
        }

        [Fact]
        public void Plano_diz_qual_posicao_ficou_sem_compra()
        {
            var r = Planejar([P("VOL", 40, 1), P("ATA", 95, 2)], [J(10, "VOL", 60, time: 2), J(20, "ATA", 96, time: 2)], 1, 5_000_000, Hoje);

            Assert.Equal("VOL", Assert.Single(r.Compras).Funcao);
            Assert.Equal(["ATA"], r.SemCompra);
            Assert.Empty(Planejar([P("VOL", 40, 1)], [], 1, 5_000_000, Hoje).Compras);
        }

        [Fact]
        public void Reforco_entra_no_lugar_do_mais_fraco_ou_na_vaga_aberta()
        {
            var novo = J(10, "ZAG", 80, time: 2);
            var cheia = new Posicao("ZAG", 2, 50, [new Titular(J(1, "ZAG", 60), false), new Titular(J(2, "ZAG", 40), false)], []);
            var aberta = new Posicao("PON", 2, 60, [new Titular(J(3, "PON", 60), false), new Titular(J(4, "ATA", 10), true)], []);

            var r = ComReforco(cheia, novo);
            Assert.Equal([10, 1], r.Titulares.Select(t => t.Jogador.Id));
            Assert.Equal((70, 2), (r.Nivel, r.Reservas[0].Id));

            // O improvisado sai, e não o ponta de verdade.
            Assert.Equal([10, 3], ComReforco(aberta, novo).Titulares.Select(t => t.Jogador.Id));
            Assert.Equal(67, NivelDoTime([r, aberta]));   // (80 + 60 + 60) / 3
        }

        [Fact]
        public void Sem_lateral_de_um_lado_a_busca_e_pelo_lado_que_falta()
        {
            var so = new Posicao("LAT", 2, 60, [new Titular(J(1, "LAT", 60, lado: 'D'), false)], []);

            var r = Buscar(so, [J(10, "LAT", 90, time: 2, lado: 'D'), J(11, "LAT", 50, time: 2, lado: 'E')], 1, 5_000_000, Hoje);

            Assert.Null(r.Substitui);
            Assert.Equal(11, Assert.Single(r.Reforcos).Jogador.Id);
        }

        [Fact]
        public void Improvisado_nao_serve_de_comparacao()
        {
            var ponta = new Posicao("PON", 1, null, [new Titular(J(1, "ATA", 12), true)], []);

            var r = Buscar(ponta, [J(2, "PON", 70, time: 2)], 1, 5_000_000, Hoje);

            Assert.Null(r.Substitui);
            Assert.Null(r.Reforcos[0].Ganho);
        }

        [Fact]
        public void Reserva_melhor_que_o_titular_vira_a_regua_da_compra()
        {
            var posicao = new Posicao("VOL", 1, 33, [new Titular(J(1, "VOL", 33), false)], [J(2, "VOL", 57), J(3, "VOL", 36)]);

            var r = Buscar(posicao, [J(10, "VOL", 60, time: 2), J(11, "VOL", 70, time: 2)], 1, 5_000_000, Hoje);

            Assert.Equal((2, 2), (r.SolucaoNoElenco!.Id, r.Substitui!.Id));
            Assert.Equal((11, 13), (Assert.Single(r.Reforcos).Jogador.Id, r.Reforcos[0].Ganho));
        }

        [Fact]
        public void Lateral_e_escalado_e_contratado_pelo_lado()
        {
            var elenco = new[] { J(1, "LAT", 70, 3000, lado: 'D'), J(2, "LAT", 65, 2500, lado: 'D'), J(3, "LAT", 30, 1000, lado: 'E') };
            var laterais = Diagnosticar(elenco, Vagas("4-3-3")!).Single(p => p.Funcao == "LAT");
            Assert.Equal([1, 3], laterais.Titulares.Select(t => t.Jogador.Id));

            var r = Buscar(laterais, [J(10, "LAT", 90, time: 2, lado: 'D'), J(11, "LAT", 60, time: 2, lado: 'E')], 1, 5_000_000, Hoje);

            Assert.Null(r.SolucaoNoElenco);   // o reserva é do outro lado
            Assert.Equal(11, Assert.Single(r.Reforcos).Jogador.Id);
        }
    }
}
