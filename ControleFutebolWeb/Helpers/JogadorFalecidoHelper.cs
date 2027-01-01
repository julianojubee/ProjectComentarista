using ControleFutebolWeb.Models;

namespace ControleFutebolWeb.Helpers
{
    /// <summary>
    /// Regra única dos jogadores falecidos: quem monta escalação nova, relatório,
    /// ranking, destaque ou busca de jogador passa a lista por <c>SemFalecidos()</c>.
    ///
    /// Não é um HasQueryFilter de propósito. O filtro global também esconderia a
    /// escalação, os gols e os cartões dos jogos que ele disputou, e os importadores
    /// deixariam de achar o cadastro e o criariam de novo como jogador ativo.
    /// </summary>
    public static class JogadorFalecidoHelper
    {
        // ── Consultas ao banco ───────────────────────────────────────────────
        public static IQueryable<Jogador> SemFalecidos(this IQueryable<Jogador> q) => q.Where(j => !j.Falecido);
        public static IQueryable<Gol> SemFalecidos(this IQueryable<Gol> q) => q.Where(g => !g.Jogador.Falecido);
        public static IQueryable<Assistencia> SemFalecidos(this IQueryable<Assistencia> q) => q.Where(a => !a.Jogador.Falecido);
        public static IQueryable<EstatisticaJogador> SemFalecidos(this IQueryable<EstatisticaJogador> q) => q.Where(e => !e.Jogador.Falecido);

        /// <summary>Slot sem jogador continua: vaga vazia no campinho não é de ninguém.</summary>
        public static IQueryable<Escalacao> SemFalecidos(this IQueryable<Escalacao> q) =>
            q.Where(e => e.JogadorId == null || !e.Jogador.Falecido);

        /// <summary>
        /// Sem os falecidos, a não ser os desta lista: na análise de um jogo que ele
        /// disputou, quem foi escalado continua aparecendo.
        /// </summary>
        public static IQueryable<Jogador> SemFalecidosExceto(this IQueryable<Jogador> q, IReadOnlyCollection<int> ids) =>
            q.Where(j => !j.Falecido || ids.Contains(j.Id));

        // ── Listas já carregadas (com o Jogador incluído) ─────────────────────
        public static IEnumerable<Jogador> SemFalecidos(this IEnumerable<Jogador> lista) => lista.Where(j => !j.Falecido);
        public static IEnumerable<Gol> SemFalecidos(this IEnumerable<Gol> lista) => lista.Where(g => g.Jogador?.Falecido != true);
        public static IEnumerable<Assistencia> SemFalecidos(this IEnumerable<Assistencia> lista) => lista.Where(a => a.Jogador?.Falecido != true);
        public static IEnumerable<Cartao> SemFalecidos(this IEnumerable<Cartao> lista) => lista.Where(c => c.Jogador?.Falecido != true);
        public static IEnumerable<Escalacao> SemFalecidos(this IEnumerable<Escalacao> lista) => lista.Where(e => e.Jogador?.Falecido != true);

        public static IEnumerable<EstatisticaJogador> SemFalecidos(this IEnumerable<EstatisticaJogador> lista) => lista.Where(e => e.Jogador?.Falecido != true);
        public static IEnumerable<Jogador> SemFalecidosExceto(this IEnumerable<Jogador> lista, IReadOnlyCollection<int> ids) =>
            lista.Where(j => !j.Falecido || ids.Contains(j.Id));

        public const string ForaDaComparacao = "Jogador falecido não entra em comparações.";

        /// <summary>
        /// Esvazia a vaga dos titulares falecidos e tira da lista os reservas. Devolve as
        /// linhas de reserva retiradas.
        /// </summary>
        public static List<Escalacao> RetirarDaEscalacao(List<Escalacao> escalacoes, IReadOnlyCollection<int> falecidos)
        {
            var atingidas = escalacoes.Where(e => e.JogadorId is int id && falecidos.Contains(id)).ToList();
            foreach (var e in atingidas.Where(e => e.Titular))
            {
                e.JogadorId = null;
                e.Jogador = null!;
            }

            var reservas = atingidas.Where(e => !e.Titular).ToList();
            escalacoes.RemoveAll(reservas.Contains);
            return reservas;
        }

        /// <summary>O jogador já tinha falecido na data do jogo? Falso quando falta uma das datas.</summary>
        public static bool FaleceuAntesDe(Jogador j, DateTime? data) =>
            j.Falecido && j.FalecidoEm is { } em && data is { } d && DateOnly.FromDateTime(d) > em;

        /// <summary>
        /// Confere a data do falecimento digitada na edição. Devolve a mensagem de erro,
        /// ou null quando está tudo certo (sem data também vale: ela é opcional).
        /// </summary>
        public static string? ValidarData(bool falecido, DateOnly? data, DateTime? nascimento, DateOnly hoje)
        {
            if (!falecido || data == null) return null;
            if (data > hoje) return "A data do falecimento não pode ser no futuro.";
            if (nascimento != null && data < DateOnly.FromDateTime(nascimento.Value))
                return "A data do falecimento não pode ser antes do nascimento.";
            return null;
        }
    }
}
