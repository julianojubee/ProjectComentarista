using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Models;
using ControleFutebolWeb.Services;

namespace ControleFutebolWeb.Tests.Services
{
    public class CartoesOficiaisCbfServiceTests
    {
        // Trecho real do payload da tabela da CBF (Série A 2026, após a rodada 37),
        // como vem no HTML: string JS com aspas escapadas.
        private const string Payload =
            "self.__next_f.push([1,\"[{\\\"cod_time\\\":\\\"20013\\\",\\\"uf_time\\\":\\\"RS\\\",\\\"time\\\":\\\"Grêmio\\\"," +
            "\\\"escudo\\\":\\\"https://conteudo.cbf.com.br/clubes/20013/escudo.jpg\\\",\\\"evolucao\\\":\\\"-3\\\",\\\"posicao\\\":\\\"18\\\"," +
            "\\\"pontos\\\":\\\"41\\\",\\\"jogos\\\":\\\"37\\\",\\\"vitorias\\\":\\\"10\\\",\\\"empates\\\":\\\"11\\\",\\\"derrotas\\\":\\\"16\\\"," +
            "\\\"gols_pro\\\":\\\"41\\\",\\\"gols_contra\\\":\\\"50\\\",\\\"gols_saldo\\\":\\\"-9\\\",\\\"cartoes_vermelho\\\":\\\"10\\\"," +
            "\\\"cartoes_amarelo\\\":\\\"96\\\",\\\"aproveitamento\\\":\\\"36\\\",\\\"rodada\\\":\\\"37\\\",\\\"ultimos_jogos\\\":[\\\"E\\\",\\\"V\\\",\\\"D\\\"]," +
            "\\\"proximo_jogo\\\":{\\\"id\\\":\\\"20385\\\",\\\"time\\\":\\\"Mirassol - RS\\\",\\\"escudo\\\":\\\"x\\\"}}," +
            "{\\\"cod_time\\\":\\\"20385\\\",\\\"uf_time\\\":\\\"SP\\\",\\\"time\\\":\\\"Mirassol\\\",\\\"escudo\\\":\\\"x\\\",\\\"evolucao\\\":\\\"+1\\\"," +
            "\\\"posicao\\\":\\\"15\\\",\\\"pontos\\\":\\\"44\\\",\\\"jogos\\\":\\\"37\\\",\\\"vitorias\\\":\\\"11\\\",\\\"empates\\\":\\\"11\\\"," +
            "\\\"derrotas\\\":\\\"15\\\",\\\"gols_pro\\\":\\\"42\\\",\\\"gols_contra\\\":\\\"49\\\",\\\"gols_saldo\\\":\\\"-7\\\"," +
            "\\\"cartoes_vermelho\\\":\\\"10\\\",\\\"cartoes_amarelo\\\":\\\"95\\\",\\\"aproveitamento\\\":\\\"39\\\",\\\"rodada\\\":\\\"37\\\"," +
            "\\\"ultimos_jogos\\\":[\\\"E\\\",\\\"D\\\",\\\"V\\\"],\\\"proximo_jogo\\\":{\\\"id\\\":\\\"20013\\\",\\\"time\\\":\\\"Grêmio - RS\\\"}}]\"])";

        private static Time T(int id, string nome) => new() { Id = id, Nome = nome, Cidade = "" };

        [Fact]
        public void ExtrairLinhas_LeCartoesECampanhaDeCadaTime()
        {
            var linhas = CartoesOficiaisCbfService.ExtrairLinhas(Payload + Payload); // repetido no payload

            Assert.Equal(2, linhas.Count);
            var gremio = linhas.Single(l => l.Codigo == "20013");
            Assert.Equal("Grêmio", gremio.Time);
            Assert.Equal("RS", gremio.Uf);
            Assert.Equal(41, gremio.Pontos);
            Assert.Equal(10, gremio.Vitorias);
            Assert.Equal(41, gremio.GolsPro);
            Assert.Equal(50, gremio.GolsContra);
            Assert.Equal(96, gremio.Amarelos);
            Assert.Equal(10, gremio.Vermelhos);
            Assert.Equal(37, gremio.Rodada);

            var mirassol = linhas.Single(l => l.Codigo == "20385");
            Assert.Equal(95, mirassol.Amarelos);
            Assert.Equal(10, mirassol.Vermelhos);
        }

        [Fact]
        public void Corresponder_PeloNomeEPelaCampanhaQuandoONomeDifere()
        {
            var linhas = new List<CartoesOficiaisCbfService.LinhaCbf>
            {
                new("20013", "RS", "Grêmio", 41, 10, 41, 50, 10, 96, 37),
                // Nome da CBF que não bate com o cadastro ("Vasco da Gama Saf" x "Vasco"):
                // resolve pela campanha, idêntica nas duas tabelas.
                new("20020", "RJ", "Clube Desconhecido Saf", 50, 14, 49, 52, 4, 72, 37),
            };
            var nossa = new List<Classificacao>
            {
                new() { TimeId = 338, Time = T(338, "Gremio"), Pontos = 41, Vitorias = 10, GolsPro = 41, GolsContra = 50 },
                new() { TimeId = 346, Time = T(346, "Vasco da Gama"), Pontos = 50, Vitorias = 14, GolsPro = 49, GolsContra = 52 },
                new() { TimeId = 334, Time = T(334, "RB Bragantino"), Pontos = 50, Vitorias = 14, GolsPro = 46, GolsContra = 42 },
            };

            var mapa = CartoesOficiaisCbfService.Corresponder(linhas, nossa);

            Assert.Equal(338, mapa["20013"]);
            Assert.Equal(346, mapa["20020"]);
        }

        [Fact]
        public void Construir_TotalOficialSubstituiCartoesDasRodadasContadas()
        {
            var a = T(1, "A");
            var b = T(2, "B");
            var jogA = new Jogador { Id = 10, Nome = "a1", TimeId = 1 };
            var jogB = new Jogador { Id = 20, Nome = "b1", TimeId = 2 };

            var j37 = new Jogo { Id = 100, Rodada = 37, TimeCasa = a, TimeCasaId = 1, TimeVisitante = b, TimeVisitanteId = 2, PlacarCasa = 1, PlacarVisitante = 0 };
            var j38 = new Jogo { Id = 101, Rodada = 38, TimeCasa = b, TimeCasaId = 2, TimeVisitante = a, TimeVisitanteId = 1, PlacarCasa = 0, PlacarVisitante = 0 };

            var cartoes = new List<Cartao>
            {
                // Rodada 37: já contados pela CBF → descartados para quem tem total oficial.
                new() { JogoId = 100, JogadorId = 10, Jogador = jogA, Tipo = "Amarelo" },
                new() { JogoId = 100, JogadorId = 10, Jogador = jogA, Tipo = "Amarelo" },
                // Rodada 38: a CBF ainda não contou → soma por cima do oficial.
                new() { JogoId = 101, JogadorId = 10, Jogador = jogA, Tipo = "Amarelo" },
                // Time B sem total oficial: continua só com os cartões dos jogos.
                new() { JogoId = 100, JogadorId = 20, Jogador = jogB, Tipo = "Vermelho" },
            };

            var oficiais = new CartoesOficiais
            {
                PorTime = new Dictionary<int, (int, int)> { [1] = (96, 10) },
                Rodada = 37,
            };

            var dados = DadosDesempate.Construir(new[] { j37, j38 }, cartoes, null, oficiais);

            Assert.Equal(97, dados.Amarelos[1]);
            Assert.Equal(10, dados.Vermelhos[1]);
            Assert.Equal(1, dados.Vermelhos[2]);
            Assert.False(dados.Amarelos.ContainsKey(2));
        }

        [Fact]
        public void EstatisticaTime_GraficoDisciplinaUsaTotalOficial()
        {
            var a = T(345, "Mirassol");
            var b = T(338, "Gremio");
            var jogA = new Jogador { Id = 10, Nome = "a1", TimeId = 345 };
            var jogo = new Jogo { Id = 100, Rodada = 37, TimeCasa = a, TimeCasaId = 345, TimeVisitante = b, TimeVisitanteId = 338, PlacarCasa = 1, PlacarVisitante = 0 };
            var cartoes = new List<Cartao> { new() { JogoId = 100, JogadorId = 10, Jogador = jogA, Tipo = "Amarelo" } };
            var oficiais = new CartoesOficiais
            {
                PorTime = new Dictionary<int, (int, int)> { [345] = (95, 10), [338] = (96, 10) },
                Rodada = 37,
            };

            var stats = EstatisticaTimeCalculator.Calcular(new List<Jogo> { jogo }, new List<Gol>(), cartoes,
                cartoesOficiais: oficiais);

            var mirassol = stats.Single(s => s.TimeId == 345);
            Assert.Equal(95, mirassol.Amarelos);
            Assert.Equal(10, mirassol.Vermelhos);
            Assert.Equal(96, stats.Single(s => s.TimeId == 338).Amarelos);
        }

        [Fact]
        public void Ordenar_EmpateAteOsVermelhos_DecideNosAmarelosOficiais()
        {
            // Cenário da rodada 38 de 2026: Grêmio vence o Mirassol por 1 gol e os dois
            // empatam em tudo até os vermelhos (10 x 10); nos amarelos a CBF tem 96 x 95.
            var gremio = new Classificacao { TimeId = 338, Time = T(338, "Gremio"), Pontos = 44, Vitorias = 11, GolsPro = 42, GolsContra = 50 };
            var mirassol = new Classificacao { TimeId = 345, Time = T(345, "Mirassol"), Pontos = 44, Vitorias = 11, GolsPro = 42, GolsContra = 50 };
            var oficiais = new CartoesOficiais
            {
                PorTime = new Dictionary<int, (int, int)> { [338] = (96, 10), [345] = (95, 10) },
            };

            var ordem = CriteriosDesempateHelper.Ordenar(
                new[] { gremio, mirassol }, null,
                DadosDesempate.Construir(Array.Empty<Jogo>(), null, null, oficiais));

            Assert.Equal(345, ordem[0].TimeId);
            Assert.Equal(338, ordem[1].TimeId);
        }
    }
}
