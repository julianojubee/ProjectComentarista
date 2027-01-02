using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Models;

namespace ControleFutebolWeb.Tests.Helpers
{
    public class NotaFuncaoHelperTests
    {
        [Theory]
        // O Transfermarkt manda: o cadastro só dizia "Meia" e ele é volante.
        [InlineData("Meia", "Volante", "VOL")]
        [InlineData("Ponta Direita", "Meia Central", "MC")]
        // "Meia Direita" lá é o homem de lado; nas nossas formações é o meia por dentro.
        [InlineData("Meia", "Meia Direita", "PON")]
        [InlineData("Meia Direita/Volante", null, "MC")]
        [InlineData("Lateral Direito/Zagueiro", null, "LAT")]
        [InlineData("Ala Esquerdo", null, "LAT")]
        [InlineData("Centroavante", null, "ATA")]
        [InlineData("Meia", null, null)]
        [InlineData("Defensor", null, null)]
        [InlineData("Atacante", null, null)]
        [InlineData("", null, null)]
        public void Funcao_vem_da_posicao_detalhada_e_nao_chuta_na_generica(string posicao, string? detalhada, string? esperada) =>
            Assert.Equal(esperada, PosicaoDetalhadaHelper.Funcao(new Jogador { Posicao = posicao, PosicaoDetalhada = detalhada }));

        [Fact]
        public void Pesos_so_usam_metricas_que_existem_na_funcao() =>
            Assert.All(NotaFuncaoHelper.Pesos, f => Assert.Equal(f.Value.Count, NotaFuncaoHelper.Metricas(f.Key).Count));

        // Grupo de 20 em que todas as métricas crescem com o id.
        private static Dictionary<int, Dictionary<string, double>> Grupo(string funcao) =>
            Enumerable.Range(1, 20).ToDictionary(i => i,
                i => NotaFuncaoHelper.Metricas(funcao).ToDictionary(m => m.Id, _ => (double)i));

        [Fact]
        public void Gol_pesa_mais_que_passe_para_o_centroavante()
        {
            var grupo = Grupo("ATA");
            foreach (var p in grupo.Values) foreach (var k in p.Keys) p[k] = 10;
            grupo[1]["gols"] = 20;
            grupo[2]["passes_chave"] = 20;

            var notas = NotaFuncaoHelper.Calcular("ATA", grupo);

            Assert.True(notas[1].Valor > notas[2].Valor);
            Assert.True(notas[2].Valor > notas[3].Valor);
            Assert.Equal("gols", notas[1].Parcelas[0].Id);
        }

        [Fact]
        public void Gols_sofridos_a_menos_sobem_a_nota_do_goleiro()
        {
            var grupo = Grupo("GOL");
            foreach (var p in grupo.Values) foreach (var k in p.Keys) p[k] = 1;
            grupo[1]["gols_sofridos"] = 0.5;

            var notas = NotaFuncaoHelper.Calcular("GOL", grupo);

            Assert.True(notas[1].Valor > notas[2].Valor);
        }

        [Fact]
        public void Nota_fica_entre_1_e_99_e_segue_a_ordem()
        {
            var notas = NotaFuncaoHelper.Calcular("VOL", Grupo("VOL"));

            Assert.Equal(20, notas.Count);
            Assert.All(notas.Values, n => Assert.InRange(n.Valor, 1, 99));
            Assert.True(notas[20].Valor > notas[10].Valor && notas[10].Valor > notas[1].Valor);
        }

        [Fact]
        public void Sem_dado_suficiente_nao_ha_nota()
        {
            var grupo = Grupo("VOL");
            grupo[5] = new() { ["passes"] = 5 };

            Assert.False(NotaFuncaoHelper.Calcular("VOL", grupo).ContainsKey(5));
        }

        [Fact]
        public void Liga_mais_forte_soma_e_mais_fraca_desconta_contra_a_media_do_grupo()
        {
            var grupo = Grupo("VOL");
            foreach (var p in grupo.Values) foreach (var k in p.Keys) p[k] = 10;   // todos iguais: nota 50
            var forcas = grupo.Keys.Where(i => i != 20).ToDictionary(i => i, i => i == 1 ? 1.0 : i == 2 ? -1.0 : 0.0);

            var notas = NotaFuncaoHelper.Calcular("VOL", grupo, forcas);

            Assert.Equal(50 + NotaFuncaoHelper.PontosPorForca, notas[1].Valor);
            Assert.Equal(50 - NotaFuncaoHelper.PontosPorForca, notas[2].Valor);
            Assert.Equal((50, 0.0), (notas[3].Valor, notas[3].AjusteLiga));
            Assert.Equal((50, null), (notas[20].Valor, notas[20].AjusteLiga));   // liga sem força conhecida
        }

        [Fact]
        public void Grupo_pequeno_nao_tem_nota() =>
            Assert.Empty(NotaFuncaoHelper.Calcular("PON", Grupo("PON").Take(10).ToDictionary(p => p.Key, p => p.Value)));
    }
}
