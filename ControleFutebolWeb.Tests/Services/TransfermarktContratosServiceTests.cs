using System.Net;
using ControleFutebolWeb.Models;
using ControleFutebolWeb.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ControleFutebolWeb.Tests.Services
{
    public class TransfermarktContratosServiceTests
    {
        // Recorte real de /-/kader/verein/5/plus/1 (AC Milan, dez/2026), sem imagens.
        private const string ElencoHtml = """
<div id="yw1" class="grid-view"> <div class="summary"></div> <table class="items"> <thead> <tr> <th class="zentriert" id="yw1_c0"><a class="sort-link asc" href="/-/kader/verein/5/plus/1/sort/trikotNumber.desc">#</a></th><th id="yw1_c1"><a class="sort-link" href="/-/kader/verein/5/plus/1/sort/name">Jogadores</a></th><th class="zentriert" id="yw1_c2"><a class="sort-link" href="/-/kader/verein/5/plus/1/sort/dateOfBirthTimestamp">Nasc./Idade</a></th><th class="zentriert" id="yw1_c3">Nac.</th><th class="zentriert" id="yw1_c4"><a class="sort-link" href="/-/kader/verein/5/plus/1/sort/size.desc">Altura</a></th><th class="zentriert" id="yw1_c5"><a class="sort-link" href="/-/kader/verein/5/plus/1/sort/foot.desc">Pé</a></th><th class="zentriert" id="yw1_c6"><a class="sort-link" href="/-/kader/verein/5/plus/1/sort/teamMemberSinceTimestamp">No time desde</a></th><th class="zentriert" id="yw1_c7">Anterior</th><th class="zentriert" id="yw1_c8"><a class="sort-link" href="/-/kader/verein/5/plus/1/sort/contractEndTimestamp">Contrato</a></th><th class="rechts" id="yw1_c9"><a class="sort-link desc" href="/-/kader/verein/5/plus/1/sort/marketValueRaw">Valor de mercado </a></th></tr> </thead> <tbody> <tr class="odd"> <td class="zentriert rueckennummer bg_Torwart" title="Goleiro"><div class=rn_nummer>16</div></td><td class="posrela"> <table class="inline-table"> <tr> <td rowspan="2"> </td> <td class="hauptlink"> <a href="/mike-maignan/profil/spieler/182906"> Mike Maignan<span title="Capitão do time" class="kapitaenicon-table icons_sprite">&nbsp;</span>            </a> </td> </tr> <tr> <td> Goleiro        </td> </tr> </table> </td><td class="zentriert">03/07/1995 (31)</td><td class="zentriert"><br /></td><td class="zentriert">1,91m</td><td class="zentriert">direito</td><td class="zentriert">01/07/2021</td><td class="zentriert"><a title="LOSC Lille: Ablöse €16.40mi" href="/losc-lille/startseite/verein/1082/saison_id/2021"></a></td><td class="zentriert">30/06/2031</td><td class="rechts hauptlink"><a href="/mike-maignan/marktwertverlauf/spieler/182906">€20.00mi</a></td></tr>
<tr class="even"> <td class="zentriert rueckennummer bg_Torwart" title="Goleiro"><div class=rn_nummer>96</div></td><td class="posrela"> <table class="inline-table"> <tr> <td rowspan="2"> </td> <td class="hauptlink"> <a href="/lorenzo-torriani/profil/spieler/939745"> Lorenzo Torriani            </a> </td> </tr> <tr> <td> Goleiro        </td> </tr> </table> </td><td class="zentriert">31/01/2005 (21)</td><td class="zentriert"></td><td class="zentriert">1,97m</td><td class="zentriert">direito</td><td class="zentriert">01/07/2024</td><td class="zentriert"><a title="AC Milan U20: Ablöse -" href="/ac-mailand-u19/startseite/verein/10958/saison_id/2024"></a></td><td class="zentriert">30/06/2030</td><td class="rechts hauptlink"><a href="/lorenzo-torriani/marktwertverlauf/spieler/939745">€2.00mi</a></td></tr>
<tr class="odd"> <td class="zentriert rueckennummer bg_Torwart" title="Goleiro"><div class=rn_nummer>1</div></td><td class="posrela"> <table class="inline-table"> <tr> <td rowspan="2"> </td> <td class="hauptlink"> <a href="/pietro-terracciano/profil/spieler/96254"> Pietro Terracciano            </a> </td> </tr> <tr> <td> Goleiro        </td> </tr> </table> </td><td class="zentriert">08/03/1990 (36)</td><td class="zentriert"></td><td class="zentriert">1,93m</td><td class="zentriert">direito</td><td class="zentriert">18/07/2025</td><td class="zentriert"><a title="ACF Fiorentina: Ablöse custo zero" href="/ac-florenz/startseite/verein/430/saison_id/2025"></a></td><td class="zentriert">30/06/2027</td><td class="rechts hauptlink"><a href="/pietro-terracciano/marktwertverlauf/spieler/96254">€900mil</a></td></tr> </tbody></table></div>
""";

        private const string BuscaHtml = """
<div id="club-grid" class="grid-view"><table class="items"><tbody>
<tr class="odd"><td class="zentriert suche-vereinswappen"></td><td><table class="inline-table"><tr><td class="hauptlink"><a title="AC Milan" href="/ac-mailand/startseite/verein/5">AC Milan</a></td></tr><tr><td><a title="Serie A" href="/serie-a/startseite/wettbewerb/IT1">Serie A</a></td></tr></table></td></tr>
<tr class="even"><td class="zentriert suche-vereinswappen"></td><td><table class="inline-table"><tr><td class="hauptlink"><a title="Milan Futuro" href="/ac-mailand-weitere/startseite/verein/41107">Milan Futuro</a></td></tr></table></td></tr>
</tbody></table></div>
""";

        [Fact]
        public void LerElenco_le_id_nome_camisa_datas_e_altura()
        {
            var elenco = TransfermarktContratosService.LerElenco(ElencoHtml);

            Assert.Equal(3, elenco.Count);
            var maignan = elenco[0];
            Assert.Equal(182906, maignan.Id);
            Assert.Equal("Mike Maignan", maignan.Nome);
            Assert.Equal(16, maignan.Camisa);
            Assert.Equal(new DateOnly(1995, 7, 3), maignan.Nascimento);
            Assert.Equal(191, maignan.Altura);
            Assert.Equal(new DateOnly(2021, 7, 1), maignan.NoClubeDesde);
            Assert.Equal(new DateOnly(2031, 6, 30), maignan.ContratoAte);
            Assert.Equal(new DateOnly(2027, 6, 30), elenco[2].ContratoAte);
        }

        [Theory]
        [InlineData("Emprestado do: Atl&eacute;tico Mineiro; At&eacute;: 31/12/2026", "Atlético Mineiro")]   // Fausto Vera no River Plate
        [InlineData("Transfer&ecirc;ncia: CA River Plate II; Data: 01/07/2026", null)]
        public void LerElenco_le_o_clube_que_emprestou(string dica, string? esperado)
        {
            var html = ElencoHtml.Replace("<td class=\"posrela\">", $"<td class=\"posrela\"><a title=\"{dica}\" href=\"/x\"></a>");

            Assert.All(TransfermarktContratosService.LerElenco(html), j => Assert.Equal(esperado, j.EmprestadoPor));
            Assert.All(TransfermarktContratosService.LerElenco(ElencoHtml), j => Assert.Null(j.EmprestadoPor));
        }

        [Theory]
        [InlineData(null, 31, "Contrato até")]
        [InlineData(null, 1, "Contrato encerrado em")]
        [InlineData("Santos", 31, "Emprestado por Santos até")]
        [InlineData("Santos", 1, "Empréstimo (Santos) encerrado em")]
        public void Rotulo_diz_quando_e_emprestimo(string? dono, int dia, string esperado) =>
            Assert.Equal(esperado, ControleFutebolWeb.Helpers.ContratoJogadorHelper.Rotulo(dono, new DateOnly(2026, 12, dia), new DateOnly(2026, 12, 17)));

        [Fact]
        public void LerBuscaClubes_devolve_id_nome_e_slug_na_ordem()
        {
            var clubes = TransfermarktContratosService.LerBuscaClubes(BuscaHtml);

            Assert.Equal(2, clubes.Count);
            Assert.Equal(new TransfermarktContratosService.ClubeTM(5, "AC Milan", "ac-mailand"), clubes[0]);
            Assert.Equal(41107, clubes[1].Id);
        }

        [Theory]
        [InlineData("https://www.transfermarkt.com.br/ac-mailand/startseite/verein/5", 5)]
        [InlineData("https://www.transfermarkt.com/se-palmeiras/kader/verein/1023/saison_id/2025", 1023)]
        [InlineData("fifa:1888561", null)]
        [InlineData(null, null)]
        public void ExtrairIdClube_aceita_qualquer_pagina_do_clube(string? link, int? esperado) =>
            Assert.Equal(esperado, TransfermarktContratosService.ExtrairIdClube(link));

        private static Jogador J(string nome, DateTime? nascimento = null, long? idTm = null) =>
            new() { Nome = nome, DataNascimento = nascimento, IdTransfermarkt = idTm };

        [Fact]
        public void Casar_por_nascimento_unico_mesmo_com_nome_diferente()
        {
            var elenco = new List<Jogador> { J("M. Maignan", new DateTime(1995, 7, 3)), J("Torriani", new DateTime(2005, 1, 31)) };
            var pares = TransfermarktContratosService.Casar(elenco, TransfermarktContratosService.LerElenco(ElencoHtml));

            Assert.Equal(2, pares.Count);
            Assert.Contains(pares, p => p.Jogador.Nome == "M. Maignan" && p.Tm.Id == 182906);
        }

        [Fact]
        public void Casar_nao_junta_nascimentos_diferentes_mesmo_com_nome_igual()
        {
            var elenco = new List<Jogador> { J("Mike Maignan", new DateTime(1996, 7, 3)) };
            var pares = TransfermarktContratosService.Casar(elenco, TransfermarktContratosService.LerElenco(ElencoHtml));

            Assert.Empty(pares);
        }

        [Fact]
        public void Casar_tolera_um_dia_de_diferenca_se_o_nome_confere()
        {
            var elenco = new List<Jogador> { J("M. Maignan", new DateTime(1995, 7, 2)), J("L. Torriani", new DateTime(2005, 1, 29)) };
            var pares = TransfermarktContratosService.Casar(elenco, TransfermarktContratosService.LerElenco(ElencoHtml));

            Assert.Single(pares);
            Assert.Equal(182906, pares[0].Tm.Id);
        }

        [Fact]
        public void Casar_por_nome_quando_falta_nascimento_e_pelo_id_ja_gravado()
        {
            var elenco = new List<Jogador> { J("Pietro Terracciano"), J("Goleiro Qualquer", idTm: 939745) };
            var pares = TransfermarktContratosService.Casar(elenco, TransfermarktContratosService.LerElenco(ElencoHtml));

            Assert.Equal(2, pares.Count);
            Assert.Contains(pares, p => p.Jogador.Nome == "Pietro Terracciano" && p.Tm.Id == 96254);
            Assert.Contains(pares, p => p.Jogador.Nome == "Goleiro Qualquer" && p.Tm.Id == 939745);
        }

        private sealed class RespostaFixa(HttpStatusCode status, string corpo) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) =>
                Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(corpo) });
        }

        [Theory]
        [InlineData(HttpStatusCode.Forbidden, "", "HTTP 403")]
        [InlineData(HttpStatusCode.Accepted, "", "HTTP 202")]
        [InlineData(HttpStatusCode.OK, "<html><title>Human Verification</title></html>", "Human Verification")]
        public async Task Falha_ao_ler_elenco_diz_o_que_o_site_respondeu(HttpStatusCode status, string corpo, string esperado)
        {
            var servico = new TransfermarktContratosService(new HttpClient(new RespostaFixa(status, corpo)),
                NullLogger<TransfermarktContratosService>.Instance);

            var elenco = await servico.BuscarElencoAsync(614);

            Assert.True(elenco == null || elenco.Count == 0);
            Assert.Contains(esperado, servico.UltimaFalha);
        }
    }
}
