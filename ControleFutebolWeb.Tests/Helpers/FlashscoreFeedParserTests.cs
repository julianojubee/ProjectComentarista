using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Services;
using static ControleFutebolWeb.Helpers.FlashscoreFeedParser;

namespace ControleFutebolWeb.Tests.Helpers
{
    // Feeds do Flashscore usados no "Reimportar dados" do Paulistão Feminino. Os
    // trechos são reais (Corinthians 6×2 Taubaté, 26/08/2026, e Taubaté 2×2 Santos
    // decidido nos pênaltis, Copa Paulista 2025).
    public class FlashscoreFeedParserTests
    {
        [Fact]
        public void LerResumo_EncerradoUsaDgDh()
        {
            var r = LerResumo("DA÷3¬DZ÷3¬DB÷3¬DC÷1787779800¬DE÷6¬DF÷2¬DG÷6¬DH÷2¬DI÷-1¬A1÷¬~")!;

            Assert.Equal(SituacaoPartida.Encerrada, r.Situacao);
            Assert.Equal(6, r.PlacarCasa);
            Assert.Equal(2, r.PlacarVisitante);
            Assert.Null(r.PenaltisCasa);
        }

        [Fact]
        public void LerResumo_DisputaDePenaltisNaoSomaGolAoVencedor()
        {
            // DE/DF trazem 3×2 (gol "extra" do vencedor); o placar do jogo é DG/DH.
            var r = LerResumo("DA÷3¬DB÷11¬DE÷3¬DF÷2¬DG÷2¬DH÷2¬RPA÷3¬RPB÷0¬A1÷¬~")!;

            Assert.Equal(2, r.PlacarCasa);
            Assert.Equal(2, r.PlacarVisitante);
            Assert.Equal(3, r.PenaltisCasa);
            Assert.Equal(0, r.PenaltisVisitante);
        }

        [Fact]
        public void LerResumo_AgendadoSemPlacar()
        {
            var r = LerResumo("DA÷1¬DZ÷1¬DB÷1¬DC÷1794952800¬DM÷Jogo de ida.¬A1÷¬~")!;

            Assert.Equal(SituacaoPartida.Agendada, r.Situacao);
            Assert.Null(r.PlacarCasa);
        }

        [Fact]
        public void LerResumo_FeedVazio()
        {
            Assert.Null(LerResumo(""));
            Assert.Null(LerResumo("0"));
        }

        private const string Sumula =
            "AC÷1º tempo¬IG÷2¬IH÷1¬~" +
            "III÷APl2esX7¬IA÷2¬IB÷10'¬IE÷3¬INX÷0¬IOX÷1¬IF÷Jissele¬IU÷/jogador/jissele/xpCVpM6M/¬ICT÷¬IK÷Gol¬IM÷xpCVpM6M¬~" +
            "III÷vDfqKuSb¬IA÷1¬IB÷16'¬IE÷3¬INX÷1¬IOX÷1¬IF÷Ariel¬IU÷/jogador/ariel/n9WdwFjH/¬ICT÷¬IK÷Gol¬IM÷n9WdwFjH¬~" +
            "AC÷2º tempo¬IG÷4¬IH÷1¬~" +
            "III÷AJeUvWSh¬IA÷2¬IB÷73'¬IE÷4¬INX÷1¬IOX÷3¬IF÷Simeia¬IU÷/jogador/simeia/CEI2uwXo/¬ICT÷¬IK÷Gol contra¬IM÷CEI2uwXo¬~" +
            "III÷x1¬IA÷1¬IB÷80'¬IE÷1¬IF÷Tamires¬IK÷Cartão Amarelo¬IM÷W6Y1Dptq¬~" +
            "III÷2wOKaQmT¬IA÷2¬IB÷90+6'¬ID÷6¬IE÷5¬IF÷Baiana¬IU÷/jogador/yolanda/jqtwdfam/¬ICT÷¬IK÷Pênalti marcado¬IM÷jqtwdfam¬" +
                "IE÷10¬INX÷6¬IOX÷2¬IF÷Baiana¬IU÷/jogador/yolanda/jqtwdfam/¬ICT÷¬IK÷Pênalti¬IM÷jqtwdfam¬~" +
            "MIT÷VEN¬MIV÷Neo Química Arena¬A1÷¬~";

        [Fact]
        public void LerLances_GolsCartaoEPenaltiDoMesmoRegistro()
        {
            var lances = LerLances(Sumula);

            Assert.Equal(5, lances.Count);

            Assert.Equal(new Lance(TipoLance.Gol, false, 10, "xpCVpM6M", "Jissele", false, "jissele"), lances[0]);
            Assert.Equal(new Lance(TipoLance.Gol, true, 16, "n9WdwFjH", "Ariel", false, "ariel"), lances[1]);
            Assert.Equal(TipoLance.GolContra, lances[2].Tipo);
            Assert.Equal(TipoLance.CartaoAmarelo, lances[3].Tipo);
            Assert.Null(lances[3].NomeDoPerfil); // lance sem link do perfil

            // "Pênalti marcado" (IE 5) é a marcação e fica de fora; o gol vem no IE 10,
            // e o acréscimo some do minuto.
            Assert.Equal(new Lance(TipoLance.GolPenalti, false, 90, "jqtwdfam", "Baiana", false, "yolanda"), lances[4]);
        }

        [Fact]
        public void LerLances_NomeDoPerfilCasaComCadastroAbreviado()
        {
            // Flamengo 1×3 Internacional, final da Copa do Brasil Feminina: a súmula diz
            // só "Soledad"; o cadastro (api-football) é "S. Jaimes". O link do perfil
            // tem o nome completo, e é ele que casa.
            const string feed =
                "III÷0KdFkC3l¬IA÷2¬IB÷81'¬IE÷3¬INX÷1¬IOX÷3¬IF÷Soledad¬IU÷/jogador/soledad-jaimes/h2lCbrAJ/¬ICT÷¬IK÷Gol¬IM÷h2lCbrAJ¬~";

            var gol = LerLances(feed).Single();

            Assert.Equal("Soledad", gol.Nome);
            Assert.Equal("soledad jaimes", gol.NomeDoPerfil);
            Assert.False(NomeJogadorHelper.Corresponde("S. Jaimes", gol.Nome));
            Assert.True(NomeJogadorHelper.Corresponde("S. Jaimes", gol.NomeDoPerfil!));
        }

        [Fact]
        public void LerLances_GolContraFicaNoLadoBeneficiado()
        {
            // Mirassol 1×4 Corinthians: Simeia (Mirassol) marcou contra; IA 2 é o
            // Corinthians. Quem inverte o lado para achar a autora é o serviço.
            var contra = LerLances(Sumula).Single(l => l.Tipo == TipoLance.GolContra);

            Assert.False(contra.LadoCasa);
            Assert.Equal("Simeia", contra.Nome);
        }

        [Fact]
        public void LerLances_DisputaDePenaltisUsaAOrdemComoMinuto()
        {
            const string feed =
                "AC÷2º tempo¬IG÷1¬IH÷1¬~" +
                "AC÷Pênaltis¬IG÷3¬IH÷0¬~" +
                "III÷a¬IA÷1¬IB÷1¬IE÷5¬IF÷Lene¬IK÷Pênalti marcado¬IM÷Mcev0P1D¬IE÷11¬IF÷Lene¬IK÷Pênalti perdido¬IM÷Mcev0P1D¬~" +
                "III÷b¬IA÷1¬IB÷2¬IE÷5¬IF÷Andressa Soares¬IK÷Pênalti marcado¬IM÷ShcZPD1Q¬IE÷10¬IF÷Andressa Soares¬IK÷Pênalti¬IM÷ShcZPD1Q¬~";

            var lances = LerLances(feed);

            Assert.Equal(2, lances.Count);
            Assert.All(lances, l => Assert.True(l.DisputaPenaltis));
            Assert.Equal(TipoLance.PenaltiPerdido, lances[0].Tipo);
            Assert.Equal(TipoLance.GolPenalti, lances[1].Tipo);
            Assert.Equal(2, lances[1].Minuto);
        }

        [Fact]
        public void LerEstatisticas_SoOJogoInteiroComChavesDaApiFootball()
        {
            const string feed =
                "SE÷Jogo¬~SF÷Destaques¬~" +
                "SD÷12¬SG÷Posse de bola¬SH÷67%¬SI÷33%¬~" +
                "SD÷34¬SG÷Total de finalizações¬SH÷28¬SI÷5¬~" +
                "SD÷13¬SG÷Finalizações no alvo¬SH÷17¬SI÷5¬~" +
                "SD÷15¬SG÷Faltas Cobradas¬SH÷16¬SI÷9¬~" +
                "SD÷21¬SG÷Faltas¬SH÷8¬SI÷13¬~" +
                "SE÷1º tempo¬~SF÷Destaques¬~" +
                "SD÷12¬SG÷Posse de bola¬SH÷68%¬SI÷32%¬~" +
                "A1÷¬~";

            var (casa, visitante) = LerEstatisticas(feed);

            Assert.Equal("67%", casa["Ball Possession"]);
            Assert.Equal("33%", visitante["Ball Possession"]);
            Assert.Equal("28", casa["Total Shots"]);
            Assert.Equal("5", visitante["Shots on Goal"]);
            Assert.Equal("13", visitante["Fouls"]);
            Assert.Equal(4, casa.Count); // "Faltas Cobradas" não tem equivalente
        }

        [Fact]
        public void LerAssinatura_DaPaginaDaPartida()
        {
            Assert.Equal("SW9D1eZo", LerAssinatura("...\"feed_sign\":\"SW9D1eZo\",\"x\":1..."));
            Assert.Null(LerAssinatura("<html></html>"));
        }

        [Theory]
        [InlineData("flashscore:OQjAtf65", "OQjAtf65")]
        [InlineData("FLASHSCORE:dSvnR2Kj", "dSvnR2Kj")]
        [InlineData("apifoot:1451156", null)]
        [InlineData("flashscore:", null)]
        [InlineData(null, null)]
        public void IdDaPartida_SoParaLinkDoFlashscore(string? link, string? esperado)
        {
            Assert.Equal(esperado, FlashscoreService.IdDaPartida(link));
        }

        // Trecho real da página resultados/ do Paulistão Feminino (12/12/2026): cabeçalho
        // do torneio, a semifinal Ferroviária 2×0 Bragantino e a volta das quartas
        // Corinthians × Bragantino, decidida nos pênaltis.
        private const string PaginaResultados =
            "<script>cjs.initialFeeds['results'] = {\n data: `SA÷1¬~ZA÷BRASIL: Paulista Feminino - Playoffs¬ZEE÷rZtAtvJ3¬~" +
            "AA÷CIiNWKDs¬AD÷1797084000¬AB÷3¬CR÷3¬AC÷3¬ER÷Semifinais¬PX÷ObnQqNUk¬AE÷Ferroviária F¬PY÷lhPk8MMq¬AF÷Bragantino F¬AG÷2¬AH÷0¬~" +
            "AA÷0dgGWOdT¬AD÷1795356000¬AB÷3¬CR÷3¬AC÷11¬ER÷Quartas de final¬PX÷GM2EGpIu¬AE÷Corinthians F¬PY÷lhPk8MMq¬AF÷Bragantino F¬AG÷3¬AH÷2¬~" +
            "AA÷EPx4RPy2¬AD÷1797188400¬AB÷1¬ER÷Semifinais¬PX÷GKpN8J07¬AE÷Palmeiras F¬PY÷QNUAmMz8¬AF÷São Paulo F¬~" +
            "AA÷OQjAtf65¬AD÷1787779800¬AB÷3¬ER÷Rodada 7¬PX÷GM2EGpIu¬AE÷Corinthians F¬PY÷Q9LkDTIK¬AF÷Taubaté F¬~`,\n allEventsCount: 4 };</script>";

        [Fact]
        public void LerListaPartidas_DaPaginaDoTorneio()
        {
            var feed = LerFeedInicial(PaginaResultados, "results");
            Assert.NotNull(feed);
            Assert.Null(LerFeedInicial(PaginaResultados, "fixtures"));

            var partidas = LerListaPartidas(feed);

            Assert.Equal(4, partidas.Count);
            var semi = partidas[0];
            Assert.Equal("CIiNWKDs", semi.Id);
            Assert.Equal(new DateTime(2026, 12, 12, 14, 0, 0, DateTimeKind.Utc), semi.InicioUtc);
            Assert.Equal(SituacaoPartida.Encerrada, semi.Situacao);
            Assert.Equal("Semifinais", semi.Rodada);
            Assert.Equal("ObnQqNUk", semi.IdCasa);
            Assert.Equal("Ferroviária F", semi.NomeCasa);
            Assert.Equal("lhPk8MMq", semi.IdVisitante);

            Assert.Equal(SituacaoPartida.Agendada, partidas[2].Situacao);
        }

        [Theory]
        [InlineData("Rodada 7", 7, "Regular Season - 7")]
        [InlineData("Quartas de final", 0, "Quarter-finals")]
        [InlineData("Semifinais", 0, "Semi-finals")]
        [InlineData("Final", 0, "Final")]
        [InlineData("Oitavas de final", 0, "Round of 16")]
        [InlineData("128 avos de final", 0, "1/128-finals")]
        [InlineData("Fase preliminar", 0, "Fase preliminar")]
        [InlineData(null, 0, null)]
        public void FaseDaRodada_SegueOsRoundsDaApiFootball(string? rotulo, int rodada, string? grupo)
        {
            Assert.Equal((rodada, grupo), FaseDaRodada(rotulo));
        }

        [Theory]
        [InlineData("flashscore:paulista-feminino", "paulista-feminino")]
        [InlineData("flashscore:copa-do-brasil-feminina", "copa-do-brasil-feminina")]
        [InlineData("flashscore:../segredo", null)]
        [InlineData("flashscore:", null)]
        [InlineData("apifoot:74:2026", null)]
        [InlineData(null, null)]
        public void SlugDaCompeticao_SoAceitaSlugSimples(string? link, string? esperado)
        {
            Assert.Equal(esperado, FlashscoreService.SlugDaCompeticao(link));
        }
    }
}
