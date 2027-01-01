using ControleFutebolWeb.Data;
using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Models;
using ControleFutebolWeb.Services;
using Microsoft.EntityFrameworkCore;

namespace ControleFutebolWeb.Tests.Helpers
{
    public class JogadorFalecidoHelperTests
    {
        private static readonly Jogador Ativo = new() { Id = 1, Nome = "Ativo" };
        private static readonly Jogador Falecido = new() { Id = 2, Nome = "Falecido", Falecido = true };

        // Só gera o SQL; nenhuma conexão é aberta.
        private static FutebolContext SemConexao() => new(new DbContextOptionsBuilder<FutebolContext>()
            .UseNpgsql("Host=127.0.0.1;Database=sem_conexao").Options);

        // ── Filtro ────────────────────────────────────────────────────────────

        [Fact]
        public void SemFalecidos_TiraSoOsMarcados()
        {
            Assert.Equal(new[] { Ativo }, new[] { Ativo, Falecido }.SemFalecidos());
            Assert.Equal(new[] { Ativo }, new[] { Ativo, Falecido }.AsQueryable().SemFalecidos());
        }

        [Fact]
        public void SemFalecidosExceto_MantemQuemFoiEscaladoNoJogo()
        {
            Assert.Equal(new[] { Ativo, Falecido }, new[] { Ativo, Falecido }.SemFalecidosExceto(new[] { 2 }));
            Assert.Equal(new[] { Ativo }, new[] { Ativo, Falecido }.SemFalecidosExceto(new[] { 1 }));
        }

        [Fact]
        public void SemFalecidos_NosRegistrosDoJogo()
        {
            Assert.Single(new List<Gol> { new() { Jogador = Ativo }, new() { Jogador = Falecido } }.SemFalecidos());
            Assert.Single(new List<Assistencia> { new() { Jogador = Ativo }, new() { Jogador = Falecido } }.SemFalecidos());
            Assert.Single(new List<Cartao> { new() { Jogador = Ativo }, new() { Jogador = Falecido } }.SemFalecidos());
            Assert.Single(new List<EstatisticaJogador> { new() { Jogador = Ativo }, new() { Jogador = Falecido } }.SemFalecidos());
            // A vaga vazia não é de ninguém e continua.
            Assert.Equal(2, new List<Escalacao> { new(), new() { Jogador = Ativo }, new() { Jogador = Falecido } }.SemFalecidos().Count());
        }

        [Fact]
        public void SemFalecidos_ViraSqlEmTodasAsConsultas()
        {
            using var ctx = SemConexao();
            Assert.Contains("falecido", ctx.Jogadores.SemFalecidos().ToQueryString());
            Assert.Contains("falecido", ctx.Jogadores.SemFalecidosExceto(new List<int> { 1 }).ToQueryString());
            Assert.Contains("falecido", ctx.Gols.SemFalecidos().ToQueryString());
            Assert.Contains("falecido", ctx.Assistencias.SemFalecidos().ToQueryString());
            Assert.Contains("falecido", ctx.EstatisticasJogador.SemFalecidos().ToQueryString());
            Assert.Contains("falecido", ctx.Escalacoes.SemFalecidos().ToQueryString());
        }

        // O filtro global esconderia os jogos dele e faria a importação recriar o cadastro.
        [Fact]
        public void JogadorNaoTemFiltroGlobal()
        {
            using var ctx = SemConexao();
            Assert.DoesNotContain("falecido =", ctx.Jogadores.Where(j => j.IdApi == 1).ToQueryString());
            Assert.DoesNotContain("NOT (j.falecido)", ctx.Jogadores.Where(j => j.IdApi == 1).ToQueryString());
        }

        // ── Escalação nova ────────────────────────────────────────────────────

        [Fact]
        public void RetirarDaEscalacao_TitularViraVagaEReservaSai()
        {
            var escalacoes = new List<Escalacao>
            {
                new() { JogadorId = 1, Titular = true },
                new() { JogadorId = 2, Titular = true, Posicao = "Zagueiro", PosicaoX = 40, PosicaoY = 70, Jogador = Falecido },
                new() { JogadorId = 3, Titular = false },
                new() { JogadorId = 2, Titular = false },
                new() { JogadorId = null, Titular = true },
            };

            var retiradas = JogadorFalecidoHelper.RetirarDaEscalacao(escalacoes, new[] { 2 });

            Assert.Single(retiradas);
            Assert.Equal(new int?[] { 1, null, 3, null }, escalacoes.Select(e => e.JogadorId));
            var vaga = escalacoes[1];
            Assert.Null(vaga.Jogador);
            Assert.Equal(("Zagueiro", 40d, 70d), (vaga.Posicao, vaga.PosicaoX, vaga.PosicaoY));
        }

        // ── Data e idade ──────────────────────────────────────────────────────

        [Theory]
        [InlineData(true, null, true)]           // a data é opcional
        [InlineData(true, "2026-12-31", true)]
        [InlineData(true, "2027-01-01", true)]   // hoje vale
        [InlineData(true, "2027-01-02", false)]
        [InlineData(true, "1989-12-31", false)]
        [InlineData(false, "2030-01-01", true)]  // desmarcado: a data é descartada
        public void ValidarData(bool falecido, string? data, bool valida)
        {
            var erro = JogadorFalecidoHelper.ValidarData(falecido, data == null ? null : DateOnly.Parse(data),
                new DateTime(1990, 1, 1), new DateOnly(2027, 1, 1));
            Assert.Equal(valida, erro == null);
        }

        [Fact]
        public void Idade_ParaNaDataDoFalecimento()
        {
            var j = new Jogador { DataNascimento = new DateTime(1990, 6, 15), Falecido = true, FalecidoEm = new DateOnly(2020, 6, 14) };
            Assert.Equal(29, j.Idade);
            j.FalecidoEm = new DateOnly(2020, 6, 15);
            Assert.Equal(30, j.Idade);
            j.FalecidoEm = null;
            Assert.Equal(0, j.Idade);
            j.Falecido = false;
            Assert.True(j.Idade > 30);
        }

        // ── Importação ────────────────────────────────────────────────────────

        private static List<Jogador> Elenco(DateOnly? falecidoEm, bool comSucessor = false)
        {
            var elenco = new List<Jogador> { new() { Id = 2, Nome = "Joaquim Prado", NumeroCamisa = 4, Falecido = true, FalecidoEm = falecidoEm } };
            if (comSucessor) elenco.Add(new Jogador { Id = 5, Nome = "Tiago Mendes", NumeroCamisa = 4 });
            return elenco;
        }

        // Achar pelo nome é o que impede a importação de criar o cadastro de novo.
        [Fact]
        public void Casar_PeloNomeAindaAchaOFalecido() =>
            Assert.Equal(2, EspnEscalacaoService.Casar(Elenco(new DateOnly(2026, 12, 30)), "Joaquim Prado", 4, new DateTime(2027, 2, 1))?.Jogador.Id);

        [Theory]
        [InlineData("2026-12-30", "2027-02-01", false, null)] // camisa de outro atleta, ainda sem cadastro
        [InlineData("2026-12-30", "2026-08-01", false, 2)]    // jogo que ele disputou
        [InlineData("2026-12-30", "2027-02-01", true, 5)]
        [InlineData(null, "2027-02-01", true, 5)]
        [InlineData(null, "2027-02-01", false, 2)]
        public void Casar_SoPelaCamisa(string? falecidoEm, string dataJogo, bool comSucessor, int? esperado)
        {
            var elenco = Elenco(falecidoEm == null ? null : DateOnly.Parse(falecidoEm), comSucessor);
            Assert.Equal(esperado, EspnEscalacaoService.Casar(elenco, "Nome Diferente", 4, DateTime.Parse(dataJogo))?.Jogador.Id);
        }
    }
}
