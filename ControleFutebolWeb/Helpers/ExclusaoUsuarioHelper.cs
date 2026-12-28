using ControleFutebolWeb.Data;
using Microsoft.EntityFrameworkCore;

namespace ControleFutebolWeb.Helpers
{
    /// <summary>
    /// Dados pessoais que o banco não apaga sozinho junto com a conta. O resto sai pelo
    /// cascade das FKs. Linhas compartilhadas (UsuarioId null) nunca entram: o filtro é
    /// sempre pelo id do usuário.
    /// </summary>
    public static class ExclusaoUsuarioHelper
    {
        /// <summary>Chamar dentro da mesma transação que exclui o usuário.</summary>
        public static async Task ApagarDadosPessoaisAsync(FutebolContext ctx, string usuarioId, CancellationToken ct = default)
        {
            // FK sem cascade: enquanto existirem, a exclusão da conta falha.
            await ctx.Escalacoes.Where(e => e.UsuarioId == usuarioId).ExecuteDeleteAsync(ct);
            await ctx.CriteriosNota.Where(c => c.UsuarioId == usuarioId).ExecuteDeleteAsync(ct);
            await ctx.AnotacoesTime.Where(a => a.UsuarioId == usuarioId).ExecuteDeleteAsync(ct);
            await ctx.AnotacoesJogador.Where(a => a.UsuarioId == usuarioId).ExecuteDeleteAsync(ct);
            await ctx.AnotacoesTreinador.Where(a => a.UsuarioId == usuarioId).ExecuteDeleteAsync(ct);
            await ctx.AnotacoesCompeticao.Where(a => a.UsuarioId == usuarioId).ExecuteDeleteAsync(ct);

            // Não barram, mas sobrariam: a nota ficaria sem dono (SetNull) e a seleção
            // da Copa, que não tem FK, apontaria para uma conta que não existe.
            await ctx.Notas.Where(n => n.UsuarioId == usuarioId).ExecuteDeleteAsync(ct);
            await ctx.SelecoesCopaUsuario.Where(s => s.UsuarioId == usuarioId).ExecuteDeleteAsync(ct);
        }
    }
}
