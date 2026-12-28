using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Models;

namespace ControleFutebolWeb.Tests.Helpers
{
    /// <summary>
    /// "Limpar escalação": cada um mexe no que é seu, e a importada só sai pela mão do
    /// admin. A escalação pessoal de outro usuário nunca entra na conta.
    /// </summary>
    public class EscalacaoLimpezaHelperTests
    {
        private static readonly Escalacao[] Banco =
        {
            new() { Id = 1, JogoId = 10, UsuarioId = "ana", FaseEscalacao = "INICIAL" },
            new() { Id = 2, JogoId = 10, UsuarioId = "bia", FaseEscalacao = "INICIAL" },
            new() { Id = 3, JogoId = 10, UsuarioId = null, FaseEscalacao = "INICIAL" },
            new() { Id = 4, JogoId = 10, UsuarioId = "ana", FaseEscalacao = "FINAL" },
            new() { Id = 5, JogoId = 11, UsuarioId = "ana", FaseEscalacao = "INICIAL" },
            new() { Id = 6, JogoId = 10, UsuarioId = "ana", FaseEscalacao = null! },
        };

        private static int[] Ids(bool ehAdmin) => EscalacaoLimpezaHelper
            .ParaLimpar(Banco.AsQueryable(), 10, "ana", "INICIAL", ehAdmin)
            .Select(e => e.Id).ToArray();

        [Fact]
        public void Assinante_limpa_so_a_propria() => Assert.Equal(new[] { 1, 6 }, Ids(ehAdmin: false));

        [Fact]
        public void Admin_limpa_a_propria_e_a_importada_mas_nao_a_de_outro() =>
            Assert.Equal(new[] { 1, 3, 6 }, Ids(ehAdmin: true));

        [Fact]
        public void Campo_vazio_de_antes_da_importacao_espera_a_importada() =>
            Assert.True(EscalacaoLimpezaHelper.EsperandoImportacao(new[] { new Escalacao(), new Escalacao() }));

        [Fact]
        public void Campo_que_o_usuario_limpou_continua_vazio()
        {
            var slots = new[] { new Escalacao(), new Escalacao() };
            EscalacaoLimpezaHelper.MarcarLimpa(slots);
            Assert.False(EscalacaoLimpezaHelper.EsperandoImportacao(slots));
        }

        [Fact]
        public void Campo_com_jogador_ou_sem_slots_nao_espera_importacao()
        {
            Assert.False(EscalacaoLimpezaHelper.EsperandoImportacao(new[] { new Escalacao(), new Escalacao { JogadorId = 7 } }));
            Assert.False(EscalacaoLimpezaHelper.EsperandoImportacao(Array.Empty<Escalacao>()));
        }
    }
}
