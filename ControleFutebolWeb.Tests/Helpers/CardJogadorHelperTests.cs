using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Models;
using ControleFutebolWeb.Models.ViewModels;
using Xunit;

namespace ControleFutebolWeb.Tests.Helpers
{
    public class CardJogadorHelperTests
    {
        private static MetricaFotMob M(string nome, string valor, double? pct = null, bool menos = false, bool taxa = false) =>
            new() { Nome = nome, Valor = valor, Percentil = pct, MenosEhMelhor = menos, EhPercentual = taxa };

        private static EstatisticasAvancadasViewModel Vm(string posicao, params (string Grupo, MetricaFotMob[] M)[] grupos) => new()
        {
            Cadastro = new Jogador { Nome = "Fulano", Posicao = posicao },
            Grupos = grupos.Select(g => new GrupoMetricasFotMob { Nome = g.Grupo, Metricas = g.M.ToList() }).ToList(),
        };

        [Fact]
        public void SemDesempenho_NaoTemCard() =>
            Assert.Null(CardJogadorHelper.DaCompeticao(new EstatisticasAvancadasViewModel(), "Liga"));

        [Fact]
        public void Destaques_SaoOsMelhoresPercentis_SemRepetirNumerosNemDisciplina()
        {
            var card = CardJogadorHelper.DaCompeticao(Vm("Centroavante",
                ("Participação", new[] { M("Jogos", "30"), M("Minutos", "2500") }),
                ("Ataque", new[] { M("Gols", "12", 95), M("Finalizações", "70", 60), M("Precisão das finalizações", "45", 88.6, taxa: true),
                    M("Pênaltis perdidos", "0", 100, menos: true) }),
                ("Defesa", new[] { M("Desarmes", "10", 20), M("Interceptações", "0", 50) }),
                ("Disciplina", new[] { M("Faltas cometidas", "9", 99) })), "Série A, 2026")!;

            Assert.Equal(new[] { "Jogos", "Minutos", "Gols" }, card.Numeros.Select(n => n.Nome));
            Assert.Equal(new[] { "Precisão das finalizações", "Finalizações", "Desarmes" }, card.Destaques.Select(d => d.Nome));
            Assert.Equal("45%", card.Destaques[0].Valor);
            Assert.Equal(89, card.Destaques[0].Pct);
        }

        [Fact]
        public void SemPercentil_MostraONumeroSemComparacao()
        {
            var card = CardJogadorHelper.DaCompeticao(Vm("Meia",
                ("Passe", new[] { M("Passes", "900"), M("Chances criadas", "40") })), "Copa")!;

            Assert.All(card.Destaques, d => Assert.Null(d.Pct));
            Assert.Equal("Números na competição", card.RotuloDestaques);
        }

        [Fact]
        public void Goleiro_TrocaGolsPorDefesas()
        {
            var card = CardJogadorHelper.DaCompeticao(Vm("Goleiro",
                ("Participação", new[] { M("Jogos", "30"), M("Minutos", "2700") }),
                ("Goleiro", new[] { M("Defesas", "90", 70), M("Gols sofridos", "28", 65, menos: true) })), "Série A")!;

            Assert.Equal(new[] { "Jogos", "Minutos", "Defesas", "Gols sofridos" }, card.Numeros.Select(n => n.Nome));
        }
    }
}
