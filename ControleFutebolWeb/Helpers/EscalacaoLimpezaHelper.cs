using ControleFutebolWeb.Models;

namespace ControleFutebolWeb.Helpers
{
    /// <summary>
    /// Regras do "Limpar escalação" da tela Analisar: o que cada um pode apagar e como
    /// a tela sabe que o campo está vazio de propósito.
    /// </summary>
    public static class EscalacaoLimpezaHelper
    {
        /// <summary>
        /// Linhas da fase que saem ao limpar: as do próprio usuário e, para o admin,
        /// também as importadas (UsuarioId null). Nunca as pessoais de outro usuário.
        /// </summary>
        public static IQueryable<Escalacao> ParaLimpar(
            IQueryable<Escalacao> escalacoes, int jogoId, string usuarioId, string fase, bool ehAdmin) =>
            escalacoes.Where(e => e.JogoId == jogoId
                && (e.FaseEscalacao == fase || (fase == "INICIAL" && e.FaseEscalacao == null))
                && (e.UsuarioId == usuarioId || (ehAdmin && e.UsuarioId == null)));

        /// <summary>
        /// Cópia pessoal com todos os slots vazios porque o jogo foi aberto antes de a
        /// importação chegar: deve ser trocada pela importada. Se foi o usuário quem
        /// limpou, fica como está.
        /// </summary>
        public static bool EsperandoImportacao(IReadOnlyCollection<Escalacao> pessoais) =>
            pessoais.Count > 0 && pessoais.All(e =>
                e.JogadorId == null && e.Fonte != FonteEscalacao.LimpaPeloUsuario);

        /// <summary>Marca os slots como esvaziados pelo próprio usuário.</summary>
        public static void MarcarLimpa(IEnumerable<Escalacao> slots)
        {
            foreach (var slot in slots) slot.Fonte = FonteEscalacao.LimpaPeloUsuario;
        }
    }
}
