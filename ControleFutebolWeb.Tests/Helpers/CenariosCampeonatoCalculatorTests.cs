using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Models;
using Xunit;

namespace ControleFutebolWeb.Tests.Helpers
{
    public class CenariosCampeonatoCalculatorTests
    {
        private static Classificacao Linha(int id, string nome, int pontos, int posicao) =>
            new() { TimeId = id, Time = new Time { Id = id, Nome = nome }, Pontos = pontos, Posicao = posicao };

        // 6 times, 2 caem. Inter (4º, 30) e Mirassol (5º, 29) brigam com o Sport (6º, 20).
        private static List<Classificacao> Tabela() => new()
        {
            Linha(1, "Líder", 60, 1),
            Linha(2, "Vice", 50, 2),
            Linha(3, "Meio", 40, 3),
            Linha(4, "Inter", 30, 4),
            Linha(5, "Mirassol", 29, 5),
            Linha(6, "Sport", 20, 6),
        };

        private static readonly List<MetaCenario> Metas = CenariosCampeonatoCalculator.MetasDaCompeticao(
            new Competicao { ZonaRebaixamentoVagas = 2 }, 6);

        [Fact]
        public void Metas_UsamAsZonasDaCompeticao()
        {
            Assert.Equal(new[] { "TITULO", "REBAIX" }, Metas.Select(m => m.Codigo));
            Assert.Equal(4, Metas[1].PosicaoLimite);
        }

        [Fact]
        public void LiderComFolgaMaiorQueOsPontosEmDisputa_EhCampeao()
        {
            var jogos = new List<(int, int)> { (1, 2), (3, 4), (5, 6) };
            var r = CenariosCampeonatoCalculator.Calcular(Tabela(), jogos, new List<Jogo>(), Metas, simulacoes: 500);

            Assert.Equal(StatusCenario.Garantido, r.Times[0].Metas["TITULO"].Status);
            Assert.Equal(1.0, r.Times[0].Metas["TITULO"].Probabilidade);
            Assert.Contains(r.Destaques, d => d.Texto.Contains("Líder é campeão"));
        }

        [Fact]
        public void InterVenceTudoEMirassolPerde_MirassolCaiEInterNao()
        {
            // Antes: Inter, Mirassol e Sport ainda podem cair.
            var antes = new List<(int, int)> { (4, 1), (4, 2), (5, 3), (5, 6), (6, 1) };
            var r0 = CenariosCampeonatoCalculator.Calcular(Tabela(), antes, new List<Jogo>(), Metas, simulacoes: 500);
            Assert.NotEqual(StatusCenario.Garantido, r0.Times[3].Metas["REBAIX"].Status);
            Assert.NotEqual(StatusCenario.Eliminado, r0.Times[4].Metas["REBAIX"].Status);

            // Palpites: Inter venceu os 2 dele (+6) e Mirassol perdeu os 2 dele. Sobra Sport x Líder.
            var depois = new List<Classificacao>
            {
                Linha(1, "Líder", 60, 1), Linha(2, "Vice", 50, 2), Linha(3, "Meio", 43, 3),
                Linha(4, "Inter", 36, 4), Linha(5, "Mirassol", 29, 5), Linha(6, "Sport", 23, 6),
            };
            var r = CenariosCampeonatoCalculator.Calcular(depois, new List<(int, int)> { (6, 1) }, new List<Jogo>(), Metas, simulacoes: 500);

            Assert.Equal(StatusCenario.Garantido, r.Times[3].Metas["REBAIX"].Status);  // Inter livre
            Assert.Equal(StatusCenario.Eliminado, r.Times[4].Metas["REBAIX"].Status);  // Mirassol caiu
            Assert.Contains(r.Destaques, d => d.Texto.StartsWith("Mirassol") && d.Texto.Contains("rebaixad"));
        }

        [Fact]
        public void EmpateNoTeto_NaoCravaNada()
        {
            // Mirassol pode chegar a 32; Inter fica em 32 se perder tudo — desempate decide.
            var tabela = new List<Classificacao>
            {
                Linha(1, "A", 60, 1), Linha(2, "B", 50, 2), Linha(3, "C", 40, 3),
                Linha(4, "Inter", 32, 4), Linha(5, "Mirassol", 29, 5), Linha(6, "Sport", 10, 6),
            };
            var r = CenariosCampeonatoCalculator.Calcular(tabela, new List<(int, int)> { (5, 1), (4, 2) }, new List<Jogo>(), Metas, simulacoes: 500);

            Assert.NotEqual(StatusCenario.Garantido, r.Times[3].Metas["REBAIX"].Status);
            Assert.NotEqual(StatusCenario.Eliminado, r.Times[4].Metas["REBAIX"].Status);
        }

        [Fact]
        public void VencerOConfrontoDireto_DependeDeSi()
        {
            // Inter 30 x Mirassol 31, só falta o jogo entre eles: quem vencer fica fora do Z.
            var tabela = new List<Classificacao>
            {
                Linha(1, "A", 60, 1), Linha(2, "B", 50, 2), Linha(3, "C", 40, 3),
                Linha(5, "Mirassol", 31, 4), Linha(4, "Inter", 30, 5), Linha(6, "Sport", 10, 6),
            };
            var r = CenariosCampeonatoCalculator.Calcular(tabela, new List<(int, int)> { (4, 5) }, new List<Jogo>(), Metas, simulacoes: 500);

            var inter = r.Times.Single(t => t.TimeId == 4);
            Assert.Equal(StatusCenario.DependeDeSi, inter.Metas["REBAIX"].Status);
        }

        [Fact]
        public void SemJogosEmAberto_UsaATabelaFinal()
        {
            var r = CenariosCampeonatoCalculator.Calcular(Tabela(), new List<(int, int)>(), new List<Jogo>(), Metas);

            Assert.All(r.Times, t => Assert.Equal(t.Posicao, t.MelhorPosicao));
            Assert.Equal(StatusCenario.Eliminado, r.Times[4].Metas["REBAIX"].Status);
            Assert.Equal(StatusCenario.Garantido, r.Times[3].Metas["REBAIX"].Status);
        }

        [Fact]
        public void SegundaZona_NaoListaQuemJaGarantiuAPrincipal()
        {
            // Formato da Série B em miniatura: 1º acesso direto, 2º–3º playoff de acesso.
            var metas = CenariosCampeonatoCalculator.MetasDaCompeticao(new Competicao
            {
                ZonaTopoVagas = 2, ZonaTopoRotulo = "Acesso direto",
                ZonaTopo2Vagas = 2, ZonaTopo2Rotulo = "Playoff de acesso",
                ZonaRebaixamentoVagas = 1,
            }, 6);
            var r = CenariosCampeonatoCalculator.Calcular(Tabela(), new List<(int, int)>(), new List<Jogo>(), metas);

            var frase = Assert.Single(r.Destaques, d => d.Meta == "Playoff de acesso" && d.Texto.StartsWith("Já garantidos")).Texto;
            Assert.Equal("Já garantidos (Playoff de acesso): Meio e Inter.", frase);
            Assert.Contains(r.Destaques, d => d.Texto == "Já garantidos (Acesso direto): Líder e Vice.");
        }

        [Fact]
        public void TerceiraZona_ViraMetaENaoListaQuemJaTemASegunda()
        {
            // Brasileirão em miniatura: 1 Libertadores, 1 Pré-Libertadores, 2 Sul-Americana.
            var metas = CenariosCampeonatoCalculator.MetasDaCompeticao(new Competicao
            {
                ZonaTopoVagas = 1, ZonaTopoRotulo = "Libertadores",
                ZonaTopo2Vagas = 1, ZonaTopo2Rotulo = "Pré-Libertadores",
                ZonaTopo3Vagas = 2, ZonaTopo3Rotulo = "Sul-Americana",
                ZonaRebaixamentoVagas = 1,
            }, 6);
            Assert.Equal(new[] { "TITULO", "TOPO2", "TOPO3", "REBAIX" }, metas.Select(m => m.Codigo));
            Assert.Equal(4, metas.Single(m => m.Codigo == "TOPO3").PosicaoLimite);

            var r = CenariosCampeonatoCalculator.Calcular(Tabela(), new List<(int, int)>(), new List<Jogo>(), metas);
            Assert.Contains(r.Destaques, d => d.Texto == "Já garantidos (Pré-Libertadores): Vice.");
            Assert.Contains(r.Destaques, d => d.Texto == "Já garantidos (Sul-Americana): Meio e Inter.");
        }

        [Fact]
        public void Probabilidades_SomamOsLugaresDaFaixa()
        {
            var jogos = new List<(int, int)> { (4, 5), (5, 6), (6, 4), (1, 2), (2, 3), (3, 1) };
            var r = CenariosCampeonatoCalculator.Calcular(Tabela(), jogos, new List<Jogo>(), Metas, simulacoes: 2000);

            // Exatamente 4 times ficam fora do Z em cada sorteio.
            var soma = r.Times.Sum(t => t.Metas["REBAIX"].Probabilidade);
            Assert.InRange(soma, 3.95, 4.05);
        }

        // Inter e Mirassol empatam todos os placares; no xG, o Mirassol domina.
        private static Jogo Oficial(int casa, int visitante, bool comXg)
        {
            string Xg(int id) => id == 5 ? "3.0" : "0.4";
            return new Jogo
            {
                TimeCasaId = casa, TimeVisitanteId = visitante, PlacarCasa = 1, PlacarVisitante = 1,
                TimeCasa = new Time { Id = casa, IdApi = casa + 1000 },
                TimeVisitante = new Time { Id = visitante, IdApi = visitante + 1000 },
                EstatisticasJson = !comXg ? null :
                    $"[{{\"TimeId\":{casa + 1000},\"Stats\":{{\"expected_goals\":\"{Xg(casa)}\"}}}}," +
                    $"{{\"TimeId\":{visitante + 1000},\"Stats\":{{\"expected_goals\":\"{Xg(visitante)}\"}}}}]",
            };
        }

        private static CenariosCampeonato ComJogosOficiais(int comXg, int semXg)
        {
            var oficiais = Enumerable.Range(0, comXg + semXg)
                .Select(i => i % 2 == 0 ? Oficial(4, 5, i < comXg) : Oficial(5, 4, i < comXg)).ToList();
            var abertos = new List<(int, int)> { (4, 5), (5, 4) };
            return CenariosCampeonatoCalculator.Calcular(Tabela(), abertos, oficiais, Metas, simulacoes: 2000);
        }

        [Fact]
        public void ComXg_UsaORankingDeForca()
        {
            var com = ComJogosOficiais(comXg: 8, semXg: 0);
            var sem = ComJogosOficiais(comXg: 0, semXg: 8);

            Assert.True(com.ForcaComXg);
            Assert.False(sem.ForcaComXg);
            // Só o xG separa os dois times: a chance do Mirassol tem de subir com ele.
            double Mirassol(CenariosCampeonato c) => c.Times.Single(t => t.TimeId == 5).Metas["REBAIX"].Probabilidade;
            Assert.True(Mirassol(com) > Mirassol(sem) + 0.1);
        }

        [Theory]
        [InlineData(4, 4, true)]   // metade dos jogos com xG: já vale
        [InlineData(3, 5, false)]
        public void CoberturaDeXg_DecideOCalculo(int comXg, int semXg, bool esperado)
        {
            Assert.Equal(esperado, ComJogosOficiais(comXg, semXg).ForcaComXg);
        }

        [Fact]
        public void SemJogoOficial_FicaNoCalculoDeGols()
        {
            Assert.False(ComJogosOficiais(0, 0).ForcaComXg);
        }
    }
}
