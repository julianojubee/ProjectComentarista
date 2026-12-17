using ControleFutebolWeb.Data;
using ControleFutebolWeb.Models;
using Microsoft.EntityFrameworkCore;

namespace ControleFutebolWeb.Helpers
{
    /// <summary>Soma das notas de um jogador e em quantos jogos ela foi feita.</summary>
    public readonly record struct NotaAcumulada(double Soma, int Jogos)
    {
        public double Media => Jogos > 0 ? Math.Round(Soma / Jogos, 2) : 0;

        public static NotaAcumulada operator +(NotaAcumulada a, NotaAcumulada b) =>
            new(a.Soma + b.Soma, a.Jogos + b.Jogos);
    }

    /// <summary>
    /// Nota média do sistema por jogador, nos jogos informados — mesma régua do
    /// Scout/Relatórios: nota manual quando o usuário avaliou o jogo (com o override
    /// de nota final, se houver) e nota automática (motor escolhido em /CriteriosNota)
    /// quando só existe a estatística importada. Jogos sem nenhum dos dois ficam fora
    /// da média em vez de virar zero.
    /// </summary>
    public static class NotaMediaHelper
    {
        /// <summary>
        /// Devolve a soma e não a média pronta para quem percorre a temporada em lotes
        /// de jogos poder juntar os lotes.
        /// </summary>
        public static async Task<Dictionary<int, NotaAcumulada>> SomarAsync(
            FutebolContext context, IReadOnlyCollection<int> jogadorIds,
            IReadOnlyCollection<int> jogoIds, string? usuarioId)
        {
            var resultado = new Dictionary<int, NotaAcumulada>();
            if (jogadorIds.Count == 0 || jogoIds.Count == 0) return resultado;

            var notas = await context.Notas
                .AsNoTracking()
                .Include(n => n.Detalhes)
                .Where(n => jogoIds.Contains(n.JogoId) && jogadorIds.Contains(n.JogadorId)
                         && n.UsuarioId == usuarioId)
                .ToListAsync();

            // Reservas não utilizados (Minutos 0/null) ficam de fora: a API-Football
            // grava uma linha para todo o elenco relacionado, mesmo quem não entrou.
            var estatisticas = await context.EstatisticasJogador
                .AsNoTracking()
                // Jogo e Jogador alimentam o bônus "não sofreu gol" do CriteriosNotaHelper.
                .Include(e => e.Jogo)
                .Include(e => e.Jogador)
                .Where(e => jogoIds.Contains(e.JogoId) && jogadorIds.Contains(e.JogadorId)
                         && e.Minutos != null && e.Minutos > 0)
                .ToListAsync();

            if (notas.Count == 0 && estatisticas.Count == 0) return resultado;

            var criterios = CriteriosNotaHelper.MergeCriterios(
                await context.CriteriosNota.AsNoTracking().Where(c => c.UsuarioId == null).ToListAsync(),
                usuarioId == null
                    ? new List<CriterioNota>()
                    : await context.CriteriosNota.AsNoTracking().Where(c => c.UsuarioId == usuarioId).ToListAsync());

            var lados = await LadoJogadorHelper.CarregarAsync(context, jogoIds, usuarioId);
            var contextos = await ContextoNotaHelper.CarregarAsync(context, jogoIds, usuarioId, lados);
            var calculadora = await NotaAutomaticaHelper.CarregarAsync(
                context, jogoIds, usuarioId, criterios, lados, contextos);

            // Uma nota por jogo: mais de uma linha do mesmo jogo (importação em
            // partes, avaliação regravada) não pode pesar duas vezes na média.
            var notasPorJogo = notas.GroupBy(n => (n.JogadorId, n.JogoId)).ToDictionary(g => g.Key, g => g.ToList());
            var estatsPorJogo = estatisticas.GroupBy(e => (e.JogadorId, e.JogoId)).ToDictionary(g => g.Key, g => g.ToList());

            foreach (var chave in notasPorJogo.Keys.Union(estatsPorJogo.Keys))
            {
                var (jogadorId, jogoId) = chave;
                double nota;
                if (notasPorJogo.TryGetValue(chave, out var avaliacoes))
                {
                    var manuais = avaliacoes.Where(n => n.NotaManual.HasValue).ToList();
                    nota = manuais.Count > 0
                        ? Math.Round(Math.Clamp(manuais.Average(n => n.NotaManual!.Value), 0, 10), 2)
                        : CriteriosNotaHelper.NotaFinal(avaliacoes.Average(n => n.Valor), criterios,
                            ContextoNotaHelper.De(contextos, jogadorId, jogoId) with
                            {
                                Acoes = CriteriosNotaHelper.ContarAcoes(avaliacoes.SelectMany(n => n.Detalhes).ToList())
                            });
                }
                else
                {
                    nota = calculadora.De(estatsPorJogo[chave], jogadorId, jogoId).Nota;
                }

                resultado[jogadorId] = resultado.GetValueOrDefault(jogadorId) + new NotaAcumulada(nota, 1);
            }

            return resultado;
        }
    }
}
