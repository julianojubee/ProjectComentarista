using AtualizadorTransfermarkt;
using ControleFutebolWeb.Models;
using Xunit;
using static ControleFutebolWeb.Services.TransfermarktContratosService;

namespace ControleFutebolWeb.Tests.Services
{
    public class AtualizadorTransfermarktTests
    {
        private static readonly Time Flamengo = new() { Id = 344, Nome = "Flamengo" };
        private static readonly JogadorTM Rossi = new(352324, "Agustín Rossi", 1, new DateOnly(1995, 8, 21), 193,
            new DateOnly(2023, 7, 1), new DateOnly(2027, 12, 31));

        [Fact]
        public void Sql_usa_id_e_time_do_site_datas_iso_e_so_ascii()
        {
            var sql = GeradorSql.Gerar([
                new Mudanca(Flamengo, new Jogador { Id = 10, Nome = "Agustín Rossi" }, Rossi),
                new Mudanca(Flamengo, new Jogador { Id = 11 }, new JogadorTM(5, "X", null, null, null, null, null)),
            ], new DateTime(2026, 12, 16));

            Assert.Contains("(10, 344, 352324, '2027-12-31', '2023-07-01', '1995-08-21', 193)", sql);
            Assert.Contains("(11, 344, 5, NULL, NULL, NULL, NULL);", sql);
            Assert.Contains("j.timeid = c.timeid", sql);
            Assert.All(sql, c => Assert.True(c < 128));
        }

        [Fact]
        public void Mudanca_nao_troca_nascimento_nem_altura_ja_preenchidos()
        {
            var igual = new Jogador
            {
                IdTransfermarkt = Rossi.Id, ContratoAte = Rossi.ContratoAte, NoClubeDesde = Rossi.NoClubeDesde,
                DataNascimento = new DateTime(1995, 8, 20), Altura = 190
            };

            Assert.False(new Mudanca(Flamengo, igual, Rossi).TemMudanca);
            igual.Altura = null;
            Assert.True(new Mudanca(Flamengo, igual, Rossi).TemMudanca);
        }

        [Fact]
        public void Casado_so_pelo_nome_aponta_outro_cadastro_da_mesma_pessoa()
        {
            var nasc = new DateOnly(1997, 6, 17);
            var plantel = new List<JogadorTM>
            {
                new(643832, "Luan Ribeiro", null, nasc, 190, null, null),
                new(2, "Caio Maia", null, new DateOnly(2004, 1, 2), null, null, null),
                new(3, "Heron", null, new DateOnly(1992, 1, 3), null, null, null),
            };
            var elenco = new List<Jogador>
            {
                new() { Id = 32827, Nome = "Luan Ribeiro" },
                new() { Id = 22748, Nome = "L. Ribeiro", DataNascimento = new DateTime(1997, 6, 10) },
                new() { Id = 12, Nome = "Caio Maia", DataNascimento = new DateTime(2004, 1, 2) },
                new() { Id = 13, Nome = "Heron", DataNascimento = new DateTime(1992, 1, 3) },
            };

            var r = Buscador.Comparar(Flamengo, elenco, plantel);

            Assert.Null(r.Falha);
            Assert.Equal(3, r.Casados.Count);
            Assert.Equal(22748, r.Casados.Single(m => m.Jogador.Id == 32827).PossivelDuplicado?.Id);
            Assert.All(r.Casados.Where(m => m.Jogador.Id != 32827), m => Assert.Null(m.PossivelDuplicado));
        }

        private sealed class Recusa : HttpMessageHandler
        {
            public int Chamadas;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
            {
                Chamadas++;
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.Forbidden));
            }
        }

        [Fact]
        public async Task Depois_de_um_403_nao_consulta_mais_nenhum_time()
        {
            var site = new Recusa();
            var buscador = new Buscador(new HttpClient(site));
            var time = new Time { Id = 1, Nome = "X", LinkTransfermarket = "https://www.transfermarkt.com.br/x/startseite/verein/614" };

            var primeiro = await buscador.BuscarAsync(time, []);
            var segundo = await buscador.BuscarAsync(time, []);

            Assert.Contains("403", primeiro.Falha);
            Assert.Contains("não consultado", segundo.Falha);
            Assert.True(buscador.Recusado);
            Assert.Equal(1, site.Chamadas);
        }

        private static Time T(int id, string nome) => new() { Id = id, Nome = nome };

        [Fact]
        public void Parear_acha_o_clube_pelo_nome_e_nao_chuta_no_empate()
        {
            var clubes = new List<ClubeTM>
            {
                new(1237, "Brighton & Hove Albion", "brighton-amp-hove-albion"), new(399, "Leeds United FC", "leeds-united"),
                new(10, "CD Universidad Católica", "cd-universidad-catolica"), new(11, "CD Universidad Católica", "universidad-catolica"),
            };

            var r = LigasTransfermarkt.Parear([T(1, "Brighton"), T(2, "Leeds"), T(3, "U. Catolica"), T(4, "Wolfsburg")], clubes);

            Assert.Equal(1237, r[1].Id);
            Assert.Equal(399, r[2].Id);
            Assert.False(r.ContainsKey(4));
        }

        [Fact]
        public void Link_novo_so_vale_com_tres_nascimentos_iguais()
        {
            var plantel = Enumerable.Range(1, 4)
                .Select(i => new JogadorTM(i, $"Jogador{i} Sobrenome{i}", null, new DateOnly(2000, 1, i), null, null, null)).ToList();
            List<Jogador> Elenco(int comNascimento) => plantel.Select((p, i) => new Jogador
            {
                Id = i + 1, Nome = p.Nome, DataNascimento = i < comNascimento ? p.Nascimento!.Value.ToDateTime(default) : null
            }).ToList();

            Assert.True(Buscador.ConfirmaClube(Buscador.Comparar(Flamengo, Elenco(3), plantel)));
            Assert.False(Buscador.ConfirmaClube(Buscador.Comparar(Flamengo, Elenco(2), plantel)));
        }

        [Fact]
        public void Sql_grava_link_so_em_time_sem_link_e_nao_aceita_slug_estranho()
        {
            var sql = GeradorSql.Gerar([new Mudanca(Flamengo, new Jogador { Id = 10 }, Rossi)], new DateTime(2026, 12, 16),
                new Dictionary<int, ClubeTM> { [344] = new(614, "CR Flamengo", "flamengo-rio"), [5] = new(7, "X", "a'; DROP TABLE times;--") });

            Assert.Contains("(344, 'https://www.transfermarkt.com.br/flamengo-rio/startseite/verein/614')", sql);
            Assert.Contains("(5, 'https://www.transfermarkt.com.br/-/startseite/verein/7')", sql);
            Assert.Contains("COALESCE(t.linktransfermarket, '') = ''", sql);
            Assert.DoesNotContain("DROP TABLE", sql);
        }

        [Theory]
        [InlineData(0, "BEGIN\r\nINSERT 0 24\r\nUPDATE 3\r\nUPDATE 24\r\nCOMMIT\r\n", "", Situacao.Gravado, 24, 3)]
        [InlineData(0, "BEGIN\nUPDATE 24\nCOMMIT\n", "", Situacao.Gravado, 24, 0)]
        [InlineData(3, "BEGIN\n", "ERROR:  syntax error", Situacao.NadaGravado, 0, 0)]
        [InlineData(255, "", "root@1.2.3.4: Permission denied (publickey).", Situacao.NadaGravado, 0, 0)]
        [InlineData(255, "", "ssh: connect to host x port 22: Connection timed out", Situacao.NadaGravado, 0, 0)]
        // A conexão caiu: mesmo sem resposta nenhuma, não dá para afirmar que nada foi gravado.
        [InlineData(255, "", "Connection to 1.2.3.4 closed by remote host.", Situacao.Incerto, 0, 0)]
        [InlineData(255, "BEGIN\nUPDATE 24\n", "client_loop: send disconnect: Connection reset", Situacao.Incerto, 0, 0)]
        [InlineData(-1, "", "", Situacao.Incerto, 0, 0)]
        [InlineData(0, "BEGIN\nROLLBACK\n", "", Situacao.Incerto, 0, 0)]
        public void Execucao_so_diz_que_gravou_com_commit(int codigo, string saida, string erro, Situacao esperada, int jogadores, int links)
        {
            var r = Executor.Interpretar(codigo, saida, saida + "\n" + erro);

            Assert.Equal((esperada, jogadores, links), (r.Situacao, r.Jogadores, r.Links));
        }

        [Fact]
        public void Desfazer_devolve_os_valores_anteriores_e_so_tira_link_que_nao_existia()
        {
            var links = new Dictionary<int, ClubeTM> { [344] = new(614, "CR Flamengo", "flamengo"), [5] = new(7, "X", "x") };
            var script = new Script("a", "a.csv", "a.sql", "", [new Mudanca(Flamengo, new Jogador { Id = 10 }, Rossi)], links);
            var antes = new EstadoAnterior(
                [new(10, 344, null, new DateOnly(2026, 12, 31), null, new DateTime(1995, 8, 21), 193, new DateTime(2026, 12, 1, 8, 30, 0, DateTimeKind.Utc))],
                [344]);

            var sql = GeradorSql.GerarDesfazer(script, antes, new DateTime(2026, 12, 16));

            Assert.Contains($"(10, 344, {Rossi.Id}, NULL, '2026-12-31', NULL, '1995-08-21 00:00:00.000000', 193, '2026-12-01 08:30:00.000000+00')", sql);
            Assert.Contains("(344, '", sql);
            Assert.DoesNotContain("(5, '", sql);
            Assert.Contains("j.idtransfermarkt = a.idtm_novo", sql);
        }
    }
}
