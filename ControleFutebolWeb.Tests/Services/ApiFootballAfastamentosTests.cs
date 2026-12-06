using System.Text.Json;
using ControleFutebolWeb.Services;

namespace ControleFutebolWeb.Tests.Services
{
    /// <summary>
    /// Seção "Lesões e afastamentos" das estatísticas avançadas, montada do endpoint
    /// sidelined da api-football. JSON sintético com a estrutura real da resposta.
    /// </summary>
    public class ApiFootballAfastamentosTests
    {
        private static readonly DateTime Hoje = new(2026, 12, 6);

        private static List<AfSidelined?> Ler(string json) =>
            JsonSerializer.Deserialize<List<AfSidelined?>>(json)!;

        [Fact]
        public void Ordena_do_mais_recente_traduz_e_conta_os_dias()
        {
            var lista = ApiFootballPerfilService.MontarAfastamentos(Ler("""
                [
                  {"type":"Groin Injury","start":"2024-04-24","end":"2024-05-18"},
                  {"type":"Illness","start":"2025-01-03","end":"2025-01-07"}
                ]
                """), Hoje, ultimoJogo: new DateTime(2026, 12, 1));

            Assert.Equal(2, lista.Count);
            Assert.Equal("Doença", lista[0].Motivo);
            Assert.Equal(5, lista[0].Dias);
            Assert.Equal("Lesão na virilha", lista[1].Motivo);
            Assert.Equal(25, lista[1].Dias);
            Assert.All(lista, a => Assert.False(a.EmAberto));
        }

        // Sem data de fim e sem jogo nosso depois do início: afastado hoje, e o selo
        // do cabeçalho aparece.
        [Fact]
        public void Sem_fim_e_sem_jogo_depois_fica_em_aberto()
        {
            var lista = ApiFootballPerfilService.MontarAfastamentos(Ler("""
                [{"type":"Thigh Injury","start":"2026-11-20","end":null}]
                """), Hoje, ultimoJogo: new DateTime(2026, 11, 15));

            Assert.True(lista[0].EmAberto);
            Assert.Null(lista[0].Dias);
            var situacao = ApiFootballPerfilService.SituacaoAtual(lista);
            Assert.NotNull(situacao);
            Assert.Equal("Lesão na coxa", situacao!.Lesao);
            Assert.Equal("desde 20/11/2026", situacao.Retorno);
        }

        // A fonte às vezes nunca fecha o registro: se ele jogou depois, já voltou.
        [Fact]
        public void Sem_fim_mas_jogou_depois_nao_esta_afastado()
        {
            var lista = ApiFootballPerfilService.MontarAfastamentos(Ler("""
                [{"type":"Thigh Injury","start":"2026-10-01","end":null}]
                """), Hoje, ultimoJogo: new DateTime(2026, 11, 30));

            Assert.False(lista[0].EmAberto);
            Assert.Null(ApiFootballPerfilService.SituacaoAtual(lista));
        }

        // Registro aberto há mais de um ano é lixo da fonte, não lesão atual.
        [Fact]
        public void Sem_fim_ha_mais_de_um_ano_nao_conta_como_atual()
        {
            var lista = ApiFootballPerfilService.MontarAfastamentos(Ler("""
                [{"type":"Thigh Injury","start":"2025-09-19","end":null}]
                """), Hoje, ultimoJogo: null);

            Assert.False(lista[0].EmAberto);
        }

        [Fact]
        public void Fim_no_futuro_vira_retorno_previsto()
        {
            var lista = ApiFootballPerfilService.MontarAfastamentos(Ler("""
                [{"type":"Red Card","start":"2026-12-01","end":"2026-12-14"}]
                """), Hoje, ultimoJogo: null);

            var situacao = ApiFootballPerfilService.SituacaoAtual(lista);
            Assert.Equal("Suspenso (cartão vermelho)", situacao!.Lesao);
            Assert.Equal("retorno previsto: 14/12/2026", situacao.Retorno);
        }

        [Fact]
        public void Ignora_nulos_data_invalida_e_repeticao()
        {
            var lista = ApiFootballPerfilService.MontarAfastamentos(Ler("""
                [
                  null,
                  {"type":"Knock","start":"","end":null},
                  {"type":"Knock","start":"2026-02-10","end":"2026-02-12"},
                  {"type":"Knock","start":"2026-02-10","end":"2026-02-12"}
                ]
                """), Hoje, ultimoJogo: null);

            var unico = Assert.Single(lista);
            Assert.Equal("Pancada", unico.Motivo);
        }

        [Theory]
        [InlineData("Ankle Injury", "Lesão no tornozelo")]
        [InlineData("Yellow Cards", "Suspenso (cartões amarelos)")]
        [InlineData("Virus", "Virose")]
        [InlineData("", "Motivo não informado")]
        public void Traduz_motivo(string tipo, string esperado) =>
            Assert.Equal(esperado, ApiFootballPerfilService.TraduzirMotivo(tipo));
    }
}
