using ControleFutebolWeb.Services;
using Cadastro = ControleFutebolWeb.Services.IdRepetidoApiFootball.Cadastro;

namespace ControleFutebolWeb.Tests.Services
{
    // A api-football manda o mesmo id para duas pessoas da partida; os números de uma iam
    // para o cadastro da outra. Os casos vêm de jogos reais de 2026.
    public class IdRepetidoApiFootballTests
    {
        private const int Time = 1, Rival = 2;

        private static AfLineupPlayer P(int? id, string nome, int numero, string? pos = "M") =>
            new() { Player = new AfLineupPlayerInfo { Id = id, Name = nome, Number = numero, Pos = pos } };

        private static AfPlayerStats E(int id, string nome, int? numero, int? minutos, int defesas = 0) => new()
        {
            Player = new AfPlayerInfo { Id = id, Name = nome },
            Statistics = { new AfPlayerStatEntry
            {
                Games = new AfGames { Number = numero, Minutes = minutos },
                Goals = new AfPlayerGoals { Saves = defesas }
            } }
        };

        private static AfEvent Troca(int minuto, int sai, int entra, string nomeSai = "", string nomeEntra = "") => new()
        {
            Type = "subst", Team = new AfTeamRef { Id = Time }, Time = new AfEventTime { Elapsed = minuto },
            Player = new AfPlayerRef { Id = sai, Name = nomeSai }, Assist = new AfPlayerRef { Id = entra, Name = nomeEntra }
        };

        private static AfFixture Jogo(AfLineupPlayer[] titulares, AfLineupPlayer[] reservas,
            AfPlayerStats[] stats, params AfEvent[] eventos) => new()
        {
            Lineups = { new AfLineup { Team = new AfTeamRef { Id = Time }, StartXI = titulares.ToList(), Substitutes = reservas.ToList() } },
            Players = { new AfPlayerTeam { Team = new AfTeamRef { Id = Time }, Players = stats.ToList() } },
            Events = eventos.ToList()
        };

        private static readonly Cadastro Richard = new(80184, "Richard", "Richard de Oliveira Costa", 1, "Goleiro", Time);
        private static readonly Cadastro Melk = new(610986, "Melk", "", 40, "Meia", Time);
        private static readonly Cadastro Jesus = new(65657, "J. Sagredo", "Jesús Manuel Sagredo Chávez", 2, "Defensor", Time);
        private static readonly Cadastro Jose = new(65995, "J. Sagredo", "José Manuel Sagredo Chávez", 4, "Defensor", Time);
        private static readonly Cadastro Moreno = new(538281, "Y. Moreno", "", 31, "Meia", Time);
        private static readonly Cadastro Parra = new(538333, "Y. A. Parra", "", 21, "Atacante", Time);

        private static int IdDe(AfFixture fx, int minutos) =>
            fx.Players[0].Players.Single(p => p.Statistics[0].Games!.Minutes == minutos).Player.Id;

        [Fact]
        public void JogoNormal_NaoMexe()
        {
            var fx = Jogo(new[] { P(80184, "Richard", 1, "G"), P(610986, "Melk", 40) }, Array.Empty<AfLineupPlayer>(),
                new[] { E(80184, "Richard", 1, 90, 3), E(610986, "Melk", 40, 88) });

            Assert.Empty(IdRepetidoApiFootball.Separar(fx, new[] { Richard, Melk }));
            Assert.Equal(610986, IdDe(fx, 88));
        }

        [Fact]
        public void Goleiro_FicaComALinhaDasDefesas_EOutraVaiParaQuemEstaSemEstatistica()
        {
            var fx = Jogo(new[] { P(80184, "Richard", 1, "G"), P(610986, "Melk", 40) }, new[] { P(5, "Reserva", 15) },
                new[] { E(80184, "Richard", 1, 90, 3), E(80184, "Richard", 1, 78) },
                Troca(78, 610986, 7));

            IdRepetidoApiFootball.Separar(fx, new[] { Richard, Melk });

            Assert.Equal(80184, IdDe(fx, 90));
            Assert.Equal(610986, IdDe(fx, 78));
        }

        [Fact]
        public void SemDefesas_DecidePelosMinutosDasTrocas()
        {
            var fx = Jogo(new[] { P(80184, "Richard", 1, "G"), P(610986, "Melk", 40) }, Array.Empty<AfLineupPlayer>(),
                new[] { E(80184, "Richard", 1, 73), E(80184, "Richard", 1, 90) },
                Troca(73, 610986, 7));

            IdRepetidoApiFootball.Separar(fx, new[] { Richard, Melk });

            Assert.Equal(610986, IdDe(fx, 73));
            Assert.Equal(80184, IdDe(fx, 90));
        }

        [Fact]
        public void EscalacaoRepeteNomeEId_DecidePelaCamisa()
        {
            // O goleiro Matheus Nogueira também tem a 40 no cadastro e não pode ser o meia.
            var goleiro40 = new Cadastro(9229, "Matheus Nogueira", "", 40, "Goleiro", Time);
            var fx = Jogo(new[] { P(80184, "Richard", 1, "G"), P(80184, "Richard", 40, "F") }, Array.Empty<AfLineupPlayer>(),
                Array.Empty<AfPlayerStats>());

            IdRepetidoApiFootball.Separar(fx, new[] { Richard, Melk, goleiro40 });

            Assert.Equal(new int?[] { 80184, 610986 }, fx.Lineups[0].StartXI.Select(p => p.Player.Id));
        }

        [Fact]
        public void Irmaos_ForaDaEscalacao_ValeONomeCompletoDaEstatistica()
        {
            var fx = Jogo(new[] { P(65657, "J. Sagredo", 4, "D") }, Array.Empty<AfLineupPlayer>(),
                new[] { E(65657, "Jesús Sagredo", 2, 64), E(65657, "José Sagredo", 4, 95) },
                Troca(64, 65657, 7));

            IdRepetidoApiFootball.Separar(fx, new[] { Jesus, Jose });

            Assert.Equal(65657, IdDe(fx, 64));
            Assert.Equal(65995, IdDe(fx, 95));
        }

        [Fact]
        public void DoisNaEscalacaoComOMesmoId_SeparaEscalacaoEventosEEstatisticas()
        {
            var fx = Jogo(Array.Empty<AfLineupPlayer>(), new[] { P(538281, "Y. A. Parra", 21), P(538281, "Y. Moreno", 31) },
                new[] { E(538281, "Yoimar Moreno", 31, 34), E(538281, "Yimar Parra", 21, 33) },
                Troca(56, 8, 538281, nomeEntra: "Y. Moreno"), Troca(57, 9, 538281, nomeEntra: "Y. A. Parra"));

            IdRepetidoApiFootball.Separar(fx, new[] { Moreno, Parra });

            Assert.Equal(new int?[] { 538333, 538281 }, fx.Lineups[0].Substitutes.Select(p => p.Player.Id));
            Assert.Equal(new int?[] { 538281, 538333 }, fx.Events.Select(e => e.Assist!.Id));
            Assert.Equal(538281, IdDe(fx, 34));
            Assert.Equal(538333, IdDe(fx, 33));
        }

        [Fact]
        public void SemComoSaber_NaoGravaNenhumaEAvisa()
        {
            var mena = new Cadastro(408370, "J. Mena", "Jeison David Mena Victoria", 10, "Meia", Time);
            var fx = Jogo(new[] { P(408370, "J. Mena", 10), P(125678, "J. Diaz", 28), P(3, "Outro", 3) }, Array.Empty<AfLineupPlayer>(),
                new[] { E(408370, "J. Mena", 10, 77), E(408370, "J. Mena", 10, 77), E(3, "Outro", 3, 90) },
                Troca(77, 408370, 7), Troca(77, 125678, 8));

            var avisos = IdRepetidoApiFootball.Separar(fx, new[] { mena });

            Assert.Equal(3, Assert.Single(fx.Players[0].Players).Player.Id);
            Assert.Contains("nenhuma gravada", Assert.Single(avisos));
        }

        [Fact]
        public void Homonimo_SozinhoEmOutroClube_VaiParaOCadastroDoClube()
        {
            var yerlin = new Cadastro(392640, "Y. Quinonez", "Yerlin Josué Quiñónez Nazareno", 23, "Meia", Rival);
            var yerman = new Cadastro(414453, "Y. Quinonez", "Yermán Quiñonez Estupiñán", 18, "Defensor", Time);
            var fx = Jogo(new[] { P(392640, "Y. Quinonez", 18, "D") }, Array.Empty<AfLineupPlayer>(),
                new[] { E(392640, "Yerlin Quinonez", 18, 79) });

            IdRepetidoApiFootball.Separar(fx, new[] { yerlin, yerman });

            Assert.Equal(414453, fx.Lineups[0].StartXI[0].Player.Id);
            Assert.Equal(414453, IdDe(fx, 79));
        }

        [Fact]
        public void Transferencia_ComCadastroDuplicadoNoClubeNovo_NaoTrocaOId()
        {
            var dono = new Cadastro(10, "K. Catano", "Kevin Cataño Jiménez", 33, "Goleiro", Rival);
            var duplicado = new Cadastro(11, "K. Catano", "Kevin Cataño", 44, "Goleiro", Time);
            var fx = Jogo(new[] { P(10, "K. Catano", 44, "G") }, Array.Empty<AfLineupPlayer>(), Array.Empty<AfPlayerStats>());

            Assert.Empty(IdRepetidoApiFootball.Separar(fx, new[] { dono, duplicado }));
            Assert.Equal(10, fx.Lineups[0].StartXI[0].Player.Id);
        }

        [Fact]
        public void MesmaPessoaListadaDuasVezes_NaoViraJogadorNovo()
        {
            var fx = Jogo(new[] { P(538281, "Y. Moreno", 31) }, new[] { P(538281, "Y. Moreno", 13) }, Array.Empty<AfPlayerStats>());

            Assert.Empty(IdRepetidoApiFootball.Separar(fx, new[] { Moreno }));
            Assert.Equal(538281, fx.Lineups[0].Substitutes[0].Player.Id);
        }
    }
}
