using AtualizadorTransfermarkt;
using ControleFutebolWeb.Models;
using Xunit;
using static ControleFutebolWeb.Services.TransfermarktContratosService;

namespace ControleFutebolWeb.Tests.Services
{
    public class TransferenciasDaLigaTests
    {
        private static readonly DateOnly Hoje = new(2027, 1, 2);
        private static readonly PontaTM Bahia = new(10010, "EC Bahia"), SaoPaulo = new(585, "São Paulo FC"), Crb = new(11449, "CRB"), SemClube = new(515, "Sem clube");
        private static readonly Time TBahia = Time(1, "Bahia", 10010), TSaoPaulo = Time(2, "São Paulo", 585), TCrb = Time(3, "CRB", 11449);

        private static Time Time(int id, string nome, int tm) => new() { Id = id, Nome = nome, LinkTransfermarket = $"https://www.transfermarkt.com.br/x/startseite/verein/{tm}" };
        private static MovimentoTM Mov(PontaTM de, PontaTM para, string tipo = "?", DateOnly? em = null) => new(7, "Iago Silva", 24, de, para, tipo, em);
        private static Jogador NoSite(Time t, long? idTm = 7, int id = 70) => new()
        {
            Id = id, Nome = "Iago Silva", TimeId = t.Id, Time = t, IdTransfermarkt = idTm, DataNascimento = new DateTime(2002, 5, 4)
        };
        private static JogadorTM Linha(DateOnly? desde = null) => new(7, "Iago Silva", null, new DateOnly(2002, 5, 4), null, desde, new DateOnly(2028, 12, 31));
        private static Dictionary<int, ElencoTM> Elencos(params (PontaTM Clube, bool Tem)[] e) =>
            e.ToDictionary(x => x.Clube.Id!.Value, x => new ElencoTM(x.Tem ? [Linha()] : [], Hoje.ToDateTime(TimeOnly.MinValue)));

        private static MudancaDeTime Concluir(Jogador[] site, Dictionary<int, ElencoTM> elencos, params MovimentoTM[] movs) =>
            Cruzamento.Concluir(7, movs, elencos,
                new[] { TBahia, TSaoPaulo, TCrb }.ToLookup(t => ExtrairIdClube(t.LinkTransfermarket)!.Value),
                site.Where(j => j.IdTransfermarkt != null).ToLookup(j => j.IdTransfermarkt!.Value),
                site.Where(j => j.IdTransfermarkt == null).ToLookup(j => DateOnly.FromDateTime(j.DataNascimento!.Value)));

        private static string Secao(int id, string nome, string entradas, string saidas) => $"""
            <div class="box"><h2 id="to-{id}"><a title="{nome}" href="/x/transfers/verein/{id}/saison_id/2026">{nome}</a></h2>
            <table><thead><tr><th>Entradas</th></tr></thead><tbody>{entradas}</tbody></table>
            <table><thead><tr><th>Saídas</th></tr></thead><tbody>{saidas}</tbody></table></div>
            """;
        private static string Linha(int jogador, string outro, string tipo) => $"""
            <tr><td><a title="J{jogador}" href="/j/profil/spieler/{jogador}">J{jogador}</a></td><td class="alter-transfer-cell">24</td><td>{outro}</td><td><a href="/jumplist/transfers/spieler/{jogador}/transfer_id/9{jogador}">{tipo}</a></td></tr>
            """;
        private static string Clube(int id, string nome) => $"""<a title="{nome}" href="/x/transfers/verein/{id}/saison_id/2026">{nome}</a>""";

        [Fact]
        public void Pagina_le_entradas_e_saidas_sem_repetir_o_negocio_entre_dois_clubes_da_liga()
        {
            var html = """<form action="/campeonato/transfers/wettbewerb/BRA1/plus/" method="get"></form>"""
                + Secao(10010, "EC Bahia", Linha(1, Clube(585, "São Paulo FC"), "€3.50mi"), Linha(2, "Fim de carreira", "-"))
                + Secao(585, "São Paulo FC", Linha(3, Clube(11449, "CRB"), "Fim do empréstimo<br /><i>31/12/2026</i>"), Linha(1, Clube(10010, "EC Bahia"), "€3.50mi"));

            var (clubes, movs) = PaginaTransferencias.Ler(html);

            Assert.Equal("BRA1", PaginaTransferencias.CodigoDaPagina(html));
            Assert.Equal([10010, 585], clubes.Keys);
            Assert.Equal(3, movs.Count);
            Assert.Equal((585, 10010, 24), (movs[0].De.Id, movs[0].Para.Id, movs[0].Idade));
            Assert.True(movs[1].Para.SemClube);
            Assert.Equal(("Fim do empréstimo 31/12/2026", new DateOnly(2026, 12, 31)), (movs[2].Tipo, movs[2].Em));
        }

        [Fact]
        public void Fim_de_emprestimo_que_ainda_nao_chegou_fica_de_fora() =>
            Assert.Empty(Cruzamento.JaValendo([Mov(Bahia, SaoPaulo, em: new(2027, 3, 31))], Hoje));

        [Fact]
        public void Chegada_confirmada_pelo_elenco_traz_o_contrato()
        {
            var t = Concluir([NoSite(TSaoPaulo)], Elencos((Bahia, true)), Mov(SaoPaulo, Bahia));

            Assert.Equal((SituacaoTransferencia.Confirmada, 2, 1), (t.Situacao, t.De!.Id, t.Para!.Id));
            Assert.Equal(new DateOnly(2028, 12, 31), t.NoElenco!.ContratoAte);
        }

        [Fact]
        public void Sem_elenco_que_confirme_fica_para_conferir()
        {
            Assert.Equal(SituacaoTransferencia.Conferir, Concluir([NoSite(TSaoPaulo)], [], Mov(SaoPaulo, Crb)).Situacao);
            var t = Concluir([NoSite(TSaoPaulo)], Elencos((SaoPaulo, true)), Mov(SaoPaulo, Crb));
            Assert.Equal(SituacaoTransferencia.Conferir, t.Situacao);
            Assert.Contains("ainda aparece no elenco de São Paulo", t.Observacao);
        }

        [Fact]
        public void Quem_foi_e_voltou_fica_onde_o_elenco_diz()
        {
            MovimentoTM[] ida = [Mov(SaoPaulo, Bahia, "Fim do empréstimo 31/12/2026", new(2026, 12, 31)), Mov(Bahia, SaoPaulo, "Empréstimo")];

            Assert.Equal(1, Concluir([NoSite(TSaoPaulo)], Elencos((Bahia, true), (SaoPaulo, false)), ida).Para!.Id);
            Assert.Equal(SituacaoTransferencia.JaNoClube, Concluir([NoSite(TSaoPaulo)], Elencos((Bahia, false), (SaoPaulo, true)), ida).Situacao);
            // Só dá para eliminar um dos lados: sugere o outro, sem confirmar.
            Assert.Equal((SituacaoTransferencia.Conferir, 1), (Concluir([NoSite(TSaoPaulo)], Elencos((SaoPaulo, false)), ida) is var t ? (t.Situacao, t.Para!.Id) : default));
            Assert.Equal(SituacaoTransferencia.Indefinida, Concluir([NoSite(TSaoPaulo)], [], ida).Situacao);
        }

        [Fact]
        public void Nao_muda_nada_sem_clube_sem_link_ou_sem_cadastro_certo()
        {
            Assert.Equal(SituacaoTransferencia.SemClube, Concluir([NoSite(TBahia)], [], Mov(Bahia, SemClube)).Situacao);
            Assert.Equal(SituacaoTransferencia.ClubeSemLigacao, Concluir([NoSite(TBahia)], [], Mov(Bahia, new(99, "Outro"))).Situacao);
            var semLink = new Time { Id = 8, Nome = "Fiorentina" };
            Assert.Equal(SituacaoTransferencia.JaNoClube, Concluir([NoSite(semLink)], [], Mov(Bahia, new(430, "Fiorentina"))).Situacao);
            Assert.Equal(SituacaoTransferencia.JogadorNaoEncontrado, Concluir([], [], Mov(Bahia, Crb)).Situacao);
            Assert.Equal(SituacaoTransferencia.JogadorNaoEncontrado, Concluir([NoSite(TBahia), NoSite(TCrb, id: 71)], [], Mov(Bahia, SaoPaulo)).Situacao);
            Assert.False(Concluir([NoSite(new Time { Id = 9, Nome = "Brasil", EhSelecao = true })], Elencos((Bahia, true)), Mov(Crb, Bahia)).PodeEntrar);
        }

        [Fact]
        public void Sem_id_do_transfermarkt_acha_pelo_nascimento_e_nome()
        {
            var t = Concluir([NoSite(TSaoPaulo, idTm: null)], Elencos((Bahia, true)), Mov(SaoPaulo, Bahia));

            Assert.Equal((SituacaoTransferencia.Confirmada, true), (t.Situacao, t.PorNascimento));
        }

        [Fact]
        public void Elenco_guardado_antes_da_mudanca_e_baixado_de_novo()
        {
            ElencoTM De(int dia, bool tem) => new(tem ? [Linha()] : [], new DateTime(2026, 12, dia));
            MovimentoTM[] chegada = [Mov(SaoPaulo, Bahia)];

            Assert.True(Cruzamento.ElencoVelho(De(30, false), 10010, 7, chegada, Hoje));
            Assert.False(Cruzamento.ElencoVelho(De(30, true), 10010, 7, chegada, Hoje));
            Assert.True(Cruzamento.ElencoVelho(De(30, true), 10010, 7, [Mov(Bahia, SaoPaulo, em: new(2026, 12, 31))], Hoje));
            Assert.False(Cruzamento.ElencoVelho(Elencos((Bahia, false))[10010], 10010, 7, chegada, Hoje));
        }

        [Theory]
        [InlineData("2027-01-01", "'2027-01-01'")]
        [InlineData("2023-07-01", "'2027-01-02'")]   // volta de empréstimo: lá consta a primeira chegada
        public void Sql_so_mexe_em_quem_ainda_esta_no_time_de_origem(string desde, string esperada)
        {
            var t = Concluir([NoSite(TSaoPaulo)], Elencos((Bahia, true)), Mov(SaoPaulo, Bahia)) with { NoElenco = Linha(DateOnly.Parse(desde)) };
            var sql = SqlTransferencias.Gerar([t], Hoje.ToDateTime(TimeOnly.MinValue));

            Assert.Contains($"(70, 2, 1, 7, '2027-01-02', {esperada}, '2028-12-31', '{desde}',", sql);
            Assert.Contains("j.timeid = c.origem", sql);
            Assert.All(sql, c => Assert.True(c < 128));
        }
    }
}
