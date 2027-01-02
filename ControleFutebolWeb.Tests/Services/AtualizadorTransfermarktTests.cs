using AtualizadorTransfermarkt;
using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Models;
using Xunit;
using static ControleFutebolWeb.Services.TransfermarktContratosService;

namespace ControleFutebolWeb.Tests.Services
{
    public class AtualizadorTransfermarktTests : IDisposable
    {
        private static readonly Time Flamengo = new() { Id = 344, Nome = "Flamengo" };
        private static readonly JogadorTM Rossi = new(352324, "Agustín Rossi", 1, new DateOnly(1995, 8, 21), 193,
            new DateOnly(2023, 7, 1), new DateOnly(2027, 12, 31));

        [Fact]
        public void Sql_usa_id_e_time_do_site_datas_iso_e_so_ascii()
        {
            var sql = GeradorSql.Gerar([
                new Mudanca(Flamengo, new Jogador { Id = 10, Nome = "Agustín Rossi" }, Rossi),
                new Mudanca(Flamengo, new Jogador { Id = 11 }, new JogadorTM(5, "X", null, null, null, null, null, EmprestadoPor: "Atlético Mineiro", EmprestadoPorId: 330, PosicaoDetalhada: "Volante")),
            ], new DateTime(2026, 12, 16));

            Assert.Contains("(10, 344, 352324, '2027-12-31', '2023-07-01', '1995-08-21', 193, NULL, NULL, NULL, NULL, NULL, NULL, NULL)", sql);
            Assert.Contains("(11, 344, 5, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, E'Atl\\u00E9tico Mineiro', 330, E'Volante');", sql);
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
            Assert.True(new Mudanca(Flamengo, igual, Rossi with { EmprestadoPor = "Santos" }).TemMudanca);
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

        private sealed class Recusa(int status) : HttpMessageHandler
        {
            public int Chamadas;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
            {
                Chamadas++;
                var resp = new HttpResponseMessage((System.Net.HttpStatusCode)status);
                if (status != 403) resp.Headers.Add("x-amzn-waf-action", "captcha");
                return Task.FromResult(resp);
            }
        }

        private sealed class Responde(string html) : HttpMessageHandler
        {
            public int Chamadas;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
            {
                Chamadas++;
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(html) });
            }
        }

        private readonly string _pasta = Path.Combine(Path.GetTempPath(), "atualizador-testes-" + Guid.NewGuid().ToString("N"));
        private PaginasElenco Paginas() => new(_pasta);
        public void Dispose() { if (Directory.Exists(_pasta)) Directory.Delete(_pasta, true); }

        private static readonly Time Clube614 = new() { Id = 1, Nome = "X", LinkTransfermarket = "https://www.transfermarkt.com.br/x/startseite/verein/614" };

        private static List<Jogador> Elenco3() => [.. Enumerable.Range(1, 3).Select(i => new Jogador { Id = i, Nome = $"Jogador{i} Sobrenome{i}" })];

        // Como o navegador salva: endereços completos e o clube da página na etiqueta canonical.
        private static string Pagina(string cabeca, string contrato = "31/12/2027") => $"""
            <!DOCTYPE html>{cabeca}<a href="https://www.transfermarkt.com.br/outro/startseite/verein/999">Outro</a>
            <div id="yw1"><table class="items"><thead><tr><th>Jogador</th><th>Contrato</th></tr></thead><tbody>
            {string.Concat(Enumerable.Range(1, 3).Select(i => $"""<tr class="odd"><td class="hauptlink"><a href="https://www.transfermarkt.com.br/j/profil/spieler/{i}">Jogador{i} Sobrenome{i}</a></td><td>{contrato}</td></tr>"""))}
            </tbody></table></div>
            """;
        private const string Canonical = """<link rel="canonical" href="https://www.transfermarkt.com.br/cr-flamengo/kader/verein/614/saison_id/2026/plus/1">""";

        [Theory]
        [InlineData(Canonical)]
        [InlineData("""<link href="https://www.transfermarkt.com.br/x/kader/verein/614" rel="canonical">""")]
        [InlineData("""<meta property="og:url" content="https://www.transfermarkt.com.br/x/kader/verein/614/plus/1">""")]
        [InlineData("<!-- saved from url=(0062)https://www.transfermarkt.com.br/-/kader/verein/614/plus/1 -->")]
        public async Task Pagina_salva_pelo_navegador_dispensa_a_consulta(string cabeca)
        {
            Assert.Equal((614, null), await Paginas().ReceberAsync(Pagina(cabeca)));

            var site = new Recusa(405);
            var r = await new Buscador(new HttpClient(site), Paginas(), intervalo: TimeSpan.Zero).BuscarAsync(Clube614, Elenco3());

            Assert.Null(r.Falha);
            Assert.NotNull(r.PaginaDe);
            Assert.All(r.Casados, m => Assert.Equal(new DateOnly(2027, 12, 31), m.Tm.ContratoAte));
            Assert.Equal(0, site.Chamadas);
        }

        [Fact]
        public async Task Pagina_salva_de_time_sem_link_descobre_o_link()
        {
            var html = Pagina("<title>CR Flamengo - Plantel detalhado 2026 (Visão detalhada) | Transfermarkt</title>" + Canonical);
            var certo = Elenco3();
            certo.ForEach(j => j.IdTransfermarkt = j.Id);
            var time = new Time { Id = 7, Nome = "Flamengo" };
            var paginas = Paginas();
            await paginas.ReceberAsync(html);

            // Só o nome igual não confirma o clube.
            Assert.Contains("não bateu", paginas.Reconhecer(html, [(new Time { Id = 8, Nome = "Outro" }, Elenco3())]).Erro);
            Assert.Contains("mais de um", paginas.Reconhecer(html, [(time, certo), (new Time { Id = 9, Nome = "Repetido" }, certo)]).Erro);
            Assert.Null(paginas.Reconhecido(7));

            Assert.Equal((7, null), paginas.Reconhecer(html, [(new Time { Id = 8, Nome = "Outro" }, Elenco3()), (time, certo)]));

            var site = new Recusa(405);
            var buscador = new Buscador(new HttpClient(site), paginas, intervalo: TimeSpan.Zero);
            await buscador.PrepararLinksAsync(71, [time], []);
            var r = await buscador.BuscarAsync(time, certo);

            Assert.Null(r.Falha);
            Assert.Equal(new ControleFutebolWeb.Services.TransfermarktContratosService.ClubeTM(614, "CR Flamengo", "cr-flamengo"), r.LinkNovo);
            Assert.Equal(0, site.Chamadas);
        }

        [Fact]
        public async Task Pagina_salva_errada_nao_e_guardada()
        {
            Assert.Contains("tabela do elenco", (await Paginas().ReceberAsync("<html>Human Verification</html>")).Erro);
            Assert.Contains("visão simples", (await Paginas().ReceberAsync(Pagina(Canonical, contrato: ""))).Erro);
            Assert.Contains("de que clube", (await Paginas().ReceberAsync(Pagina(""))).Erro);
            Assert.False(Directory.Exists(_pasta));
        }

        [Fact]
        public async Task Elenco_baixado_fica_guardado_ate_vencer_ou_pedir_de_novo()
        {
            var site = new Responde(Pagina(Canonical));
            Task<ResultadoTime> Buscar(bool usarGuardadas = true) =>
                new Buscador(new HttpClient(site, false), Paginas(), usarGuardadas, TimeSpan.Zero).BuscarAsync(Clube614, Elenco3());

            Assert.Null((await Buscar()).PaginaDe);
            Assert.NotNull((await Buscar()).PaginaDe);
            Assert.Equal(1, site.Chamadas);

            await Buscar(usarGuardadas: false);
            Assert.Equal(2, site.Chamadas);

            File.SetLastWriteTimeUtc(Directory.GetFiles(_pasta).Single(), DateTime.UtcNow.AddDays(-4));
            await Buscar();
            Assert.Equal(3, site.Chamadas);
        }

        [Fact]
        public async Task Time_sem_link_nao_e_procurado_pelo_nome()
        {
            var site = new Recusa(403);
            var elenco = Elenco3();
            elenco.ForEach(j => j.IdTransfermarkt = j.Id);

            var r = await new Buscador(new HttpClient(site), Paginas(), intervalo: TimeSpan.Zero).BuscarAsync(new Time { Id = 1, Nome = "Flamengo" }, elenco);

            Assert.Contains("cadastre o link", r.Falha);
            Assert.Equal(0, site.Chamadas);
        }

        [Theory]
        [InlineData(403, "403")]
        [InlineData(405, "verificação humana")]
        [InlineData(202, "verificação humana")]
        public async Task Depois_de_uma_recusa_nao_consulta_mais_nenhum_time(int status, string motivo)
        {
            var site = new Recusa(status);
            var buscador = new Buscador(new HttpClient(site), Paginas(), intervalo: TimeSpan.Zero);
            var time = new Time { Id = 1, Nome = "X", LinkTransfermarket = "https://www.transfermarkt.com.br/x/startseite/verein/614" };

            var primeiro = await buscador.BuscarAsync(time, []);
            var segundo = await buscador.BuscarAsync(time, []);

            Assert.Contains(motivo, primeiro.Falha);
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
        [InlineData(0, "BEGIN\nUPDATE 2\nUPDATE 24\nINSERT 0 20\nCOMMIT\n", "", Situacao.Gravado, 24, 2)]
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
                [new(10, 344, null, new DateOnly(2026, 12, 31), null, new DateTime(1995, 8, 21), 193, new DateTime(2026, 12, 1, 8, 30, 0, DateTimeKind.Utc), null, "D'Ávila", "/a.png", 9000000, "River", 209, "Ponta Direita")],
                [344]);

            var sql = GeradorSql.GerarDesfazer(script, antes, new DateTime(2026, 12, 16));

            Assert.Contains($"(10, 344, {Rossi.Id}, NULL, '2026-12-31', NULL, '1995-08-21 00:00:00.000000', 193, '2026-12-01 08:30:00.000000+00', NULL, E'D\\u0027\\u00C1vila', E'/a.png', 9000000, E'River', 209, E'Ponta Direita')", sql);
            Assert.Contains("(344, '", sql);
            Assert.DoesNotContain("(5, '", sql);
            Assert.Contains("j.idtransfermarkt = a.idtm_novo", sql);
        }

        [Theory]
        [InlineData("F. Abadía", null, null, "Federico Abadía", "Federico|Abadía")]
        [InlineData("N. de la Cruz", "", "", "Nicolás de la Cruz", "Nicolás|de la Cruz")]
        [InlineData("E. Millot", null, "Millot", "Énzo Millot", "Énzo|Millot")]
        [InlineData("F. Abadía", "Federico", "Abadía", "Federico Abadía", null)]     // já tem
        [InlineData("Federico Abadía", null, null, "Federico Abadía", null)]          // não é abreviado
        [InlineData("A. da Silva Ventura", null, null, "Andrew", null)]               // lá só tem o apelido
        [InlineData("J. Silva", null, null, "Pedro Silva", null)]                     // outra inicial
        [InlineData("J. Silva", null, null, "J. Silva", null)]
        public void Nome_completo_so_entra_em_quem_esta_abreviado(string nome, string? primeiro, string? ultimo, string nomeTm, string? esperado)
        {
            var m = new Mudanca(Flamengo, new Jogador { Id = 1, Nome = nome, PrimeiroNome = primeiro, UltimoNome = ultimo },
                new JogadorTM(1, nomeTm, null, null, null, null, null));

            Assert.Equal(esperado, m.NomeCompleto is { } n ? $"{n.Primeiro}|{n.Ultimo}" : null);
        }

        [Fact]
        public void Sql_escreve_o_nome_em_ascii_e_sem_escapar_das_aspas()
        {
            var tm = new JogadorTM(9, "Iñaki O'Neil\\'; DROP TABLE times;--", null, null, null, null, null);
            var sql = GeradorSql.Gerar([new Mudanca(Flamengo, new Jogador { Id = 10, Nome = "I. O'Neil" }, tm)], new DateTime(2026, 12, 16));

            Assert.Contains(@"E'I\u00F1aki', E'O\u0027Neil\u005C\u0027; DROP TABLE times;--', NULL, NULL, NULL, NULL, NULL)", sql);
            Assert.All(sql, c => Assert.True(c < 128));
        }

        private const string FotoTm = "https://img.a.transfermarkt.technology/portrait/big/670569-1556628592.png";

        [Theory]
        [InlineData(null, FotoTm, FotoNoSite.Vazia, true)]
        [InlineData("https://media.api-sports.io/football/players/1.png", FotoTm, FotoNoSite.Generica, true)]
        [InlineData("https://media.api-sports.io/football/players/1.png", FotoTm, FotoNoSite.Propria, false)]
        [InlineData("https://media.api-sports.io/football/players/1.png", FotoTm, FotoNoSite.Desconhecida, false)]
        [InlineData(null, null, FotoNoSite.Vazia, false)]
        [InlineData(FotoTm, FotoTm, FotoNoSite.Propria, false)]
        public void Foto_so_e_sugerida_quando_o_site_nao_tem_uma_de_verdade(string? noSite, string? noTm, FotoNoSite situacao, bool sugere)
        {
            var m = new Mudanca(Flamengo, new Jogador { Id = 1, Nome = "X", FotoUrl = noSite }, Rossi with { FotoUrl = noTm }) { Foto = situacao };

            Assert.Equal(sugere, m.SugereFoto);
        }

        [Fact]
        public void Foto_so_vai_para_o_script_de_quem_foi_marcado()
        {
            var m = new Mudanca(Flamengo, new Jogador { Id = 1, Nome = "X" }, Rossi with { FotoUrl = FotoTm }) { Foto = FotoNoSite.Vazia };

            Assert.DoesNotContain(FotoTm, GeradorSql.Gerar([m], new DateTime(2026, 12, 16)));
            Assert.Contains($"E'{FotoTm}', NULL, NULL, NULL, NULL)", GeradorSql.Gerar([m with { TrocarFoto = true }], new DateTime(2026, 12, 16)));
        }

        [Theory]
        [InlineData("""<img src="data:image/gif;base64,R0" data-src="https://img.a.transfermarkt.technology/portrait/medium/670569-1556628592.png?lm=4711" />""", FotoTm)]
        [InlineData("""<img data-src="https://img.a.transfermarkt.technology/portrait/medium/default.jpg?lm=4711" />""", null)]
        [InlineData("""<img data-src="https://outro.site/portrait/medium/1.png" />""", null)]
        [InlineData("", null)]
        public void Elenco_le_a_foto_grande_e_ignora_a_silhueta_de_la(string img, string? esperada)
        {
            var elenco = LerElenco($"""
                <div id="yw1"><table class="items"><tbody><tr class="odd"><td>{img}</td>
                <td class="hauptlink"><a href="/x/profil/spieler/670569">Federico Abadía</a></td></tr></tbody></table></div>
                """);

            Assert.Equal(esperada, Assert.Single(elenco).FotoUrl);
        }

        [Theory]
        [InlineData("Lateral Esq.", "Lateral Esquerdo")]
        [InlineData("Ponta-Direita", "Ponta Direita")]
        [InlineData("Seg. Atacante", "Segundo Atacante")]
        [InlineData("Meio-Campo", null)]   // genéricos: não dizem a função
        [InlineData("Atacante", null)]
        public void Elenco_le_a_posicao_embaixo_do_nome(string rotulo, string? esperada)
        {
            var elenco = LerElenco($"""
                <div id="yw1"><table class="items"><tbody><tr class="odd"><td><table class="inline-table">
                <tr><td rowspan="2"><img /></td><td class="hauptlink"><a href="/x/profil/spieler/1">Fulano de Tal</a></td></tr>
                <tr><td>
                    {rotulo}        </td></tr></table></td></tr></tbody></table></div>
                """);

            Assert.Equal(esperada, Assert.Single(elenco).PosicaoDetalhada);
        }

        [Fact]
        public void Posicao_nova_e_mudanca_mas_pagina_sem_posicao_nao_apaga()
        {
            var j = new Jogador
            {
                Id = 1, IdTransfermarkt = Rossi.Id, ContratoAte = Rossi.ContratoAte, NoClubeDesde = Rossi.NoClubeDesde,
                DataNascimento = new DateTime(1995, 8, 21), Altura = 193, PosicaoDetalhada = "Goleiro"
            };

            Assert.False(new Mudanca(Flamengo, j, Rossi).TemMudanca);
            Assert.False(new Mudanca(Flamengo, j, Rossi with { PosicaoDetalhada = "Goleiro" }).TemMudanca);
            Assert.True(new Mudanca(Flamengo, j, Rossi with { PosicaoDetalhada = "Zagueiro" }).TemMudanca);
            Assert.Contains("posicaodetalhada = COALESCE(c.posicao, j.posicaodetalhada)",
                GeradorSql.Gerar([new Mudanca(Flamengo, j, Rossi)], new DateTime(2027, 1, 2)));
        }

        [Fact]
        public void Foto_do_transfermarkt_e_reconhecida_pelo_host_exato()
        {
            Assert.True(ImagemUrlHelper.EhFotoTransfermarkt(FotoTm));
            Assert.False(ImagemUrlHelper.EhFotoTransfermarkt("https://media.api-sports.io/football/players/1.png"));
            Assert.False(ImagemUrlHelper.EhFotoTransfermarkt("https://img.a.transfermarkt.technology.evil.com/1.png"));
            Assert.False(ImagemUrlHelper.EhFotoTransfermarkt(null));
        }

    }
}
