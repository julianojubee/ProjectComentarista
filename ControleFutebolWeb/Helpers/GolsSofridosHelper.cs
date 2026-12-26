using ControleFutebolWeb.Data;
using ControleFutebolWeb.Models;
using Microsoft.EntityFrameworkCore;

namespace ControleFutebolWeb.Helpers
{
    /// <summary>
    /// Completa os gols sofridos dos goleiros. Desde set/2026 a api-football manda o campo
    /// vazio na maioria dos jogos, e a importação gravava 0: o goleiro parecia não ter
    /// levado gol nenhum. O placar e os gols do jogo dizem quanto ele levou.
    /// </summary>
    public static class GolsSofridosHelper
    {
        /// <summary>A partir daqui o goleiro conta como quem jogou a partida inteira.</summary>
        private const int MinutosJogoInteiro = 85;

        public record Goleiro(int Id, int Minutos, bool Titular, int Sofridos);

        /// <summary>
        /// Gols sofridos por goleiro de UM time na partida. Devolve null quando não há o
        /// que mexer: a fonte já fecha com o placar, ou não dá para saber quem levou.
        /// </summary>
        /// <param name="minutosDosGols">Minuto de cada gol que o time levou.</param>
        public static Dictionary<int, int>? Calcular(
            IReadOnlyCollection<Goleiro> goleiros, int golsLevados, IReadOnlyCollection<int> minutosDosGols)
        {
            var emCampo = goleiros.Where(g => g.Minutos > 0)
                .OrderByDescending(g => g.Titular).ThenByDescending(g => g.Minutos).ToList();
            if (emCampo.Count is 0 or > 2 || emCampo.Sum(g => g.Sofridos) >= golsLevados) return null;

            var primeiro = emCampo[0];
            if (emCampo.Count == 1 && primeiro.Minutos >= MinutosJogoInteiro)
                return new() { [primeiro.Id] = golsLevados };

            // Daqui em diante depende do minuto de cada gol: com lista incompleta, não chuta.
            if (minutosDosGols.Count != golsLevados) return null;

            if (emCampo.Count == 2)
            {
                var antesDaTroca = minutosDosGols.Count(m => m <= primeiro.Minutos);
                return new() { [primeiro.Id] = antesDaTroca, [emCampo[1].Id] = golsLevados - antesDaTroca };
            }

            // Um goleiro só, em parte do jogo: o outro não tem estatística gravada.
            var dele = minutosDosGols.Count(m => primeiro.Titular
                ? m <= primeiro.Minutos
                : m > 90 - primeiro.Minutos);
            return dele > primeiro.Sofridos ? new() { [primeiro.Id] = dele } : null;
        }

        /// <summary>
        /// Aplica o cálculo aos jogos informados (null = todos) e apaga a eleição do craque
        /// dos que mudaram, que se refaz na próxima leitura.
        /// </summary>
        /// <returns>(linhas de goleiro corrigidas, jogos afetados)</returns>
        public static async Task<(int Goleiros, int Jogos)> CompletarAsync(
            FutebolContext context, IReadOnlyCollection<int>? jogoIds = null, CancellationToken ct = default)
        {
            var query = context.EstatisticasJogador.Where(e =>
                e.Fonte == FonteEstatistica.ApiFootball && e.Minutos > 0 &&
                e.Jogo.PlacarCasa != null && e.Jogo.PlacarVisitante != null &&
                e.Jogador.Posicao != null && e.Jogador.Posicao.StartsWith("Gol"));
            if (jogoIds != null) query = query.Where(e => jogoIds.Contains(e.JogoId));

            var linhas = await query
                .Select(e => new { Estatistica = e, e.Jogo.PlacarCasa, e.Jogo.PlacarVisitante })
                .ToListAsync(ct);
            if (linhas.Count == 0) return (0, 0);

            // Só jogos em que alguém ficou devendo: evita ler as escalações do banco inteiro.
            var ids = linhas.GroupBy(l => l.Estatistica.JogoId)
                .Where(g => g.Sum(l => l.Estatistica.GolsSofridos) < g.First().PlacarCasa + g.First().PlacarVisitante)
                .Select(g => g.Key).ToList();

            // O lado vem da escalação do jogo, porque o time atual do goleiro pode ser outro.
            // A compartilhada (sem usuário) vale mais que a cópia mexida por um analista.
            var lados = (await context.Escalacoes.AsNoTracking()
                    .Where(e => ids.Contains(e.JogoId) && e.JogadorId != null)
                    .Select(e => new { e.JogoId, JogadorId = e.JogadorId!.Value, e.IsTimeCasa, e.Titular, e.FaseEscalacao, e.UsuarioId })
                    .ToListAsync(ct))
                .GroupBy(e => (e.JogoId, e.JogadorId))
                .ToDictionary(g => g.Key, g => g
                    .OrderBy(e => e.UsuarioId == null ? 0 : 1)
                    .ThenBy(e => e.FaseEscalacao == "FINAL" ? 1 : 0)
                    .Select(e => (e.IsTimeCasa, e.Titular)).First());

            var gols = (await context.Gols.AsNoTracking()
                    .Where(g => ids.Contains(g.JogoId))
                    .Select(g => new { g.JogoId, g.JogadorId, g.Minuto, g.Contra })
                    .ToListAsync(ct))
                .ToLookup(g => g.JogoId);

            var corrigidas = 0;
            var jogosAfetados = new HashSet<int>();
            var devendo = ids.ToHashSet();

            foreach (var time in linhas
                .Where(l => devendo.Contains(l.Estatistica.JogoId)
                         && lados.ContainsKey((l.Estatistica.JogoId, l.Estatistica.JogadorId)))
                .GroupBy(l => (l.Estatistica.JogoId, Casa: lados[(l.Estatistica.JogoId, l.Estatistica.JogadorId)].IsTimeCasa)))
            {
                var levados = (time.Key.Casa ? time.First().PlacarVisitante : time.First().PlacarCasa)!.Value;

                // Levou o gol do adversário ou o gol contra de um companheiro.
                var minutos = gols[time.Key.JogoId]
                    .Where(g => lados.TryGetValue((g.JogoId, g.JogadorId), out var autor)
                             && (autor.IsTimeCasa == time.Key.Casa) == g.Contra)
                    .Select(g => g.Minuto).ToList();

                var novos = Calcular(time.Select(l => new Goleiro(
                        l.Estatistica.Id, l.Estatistica.Minutos ?? 0,
                        lados[(l.Estatistica.JogoId, l.Estatistica.JogadorId)].Titular,
                        l.Estatistica.GolsSofridos)).ToList(),
                    levados, minutos);
                if (novos == null) continue;

                foreach (var l in time)
                    if (novos.TryGetValue(l.Estatistica.Id, out var sofridos) && l.Estatistica.GolsSofridos != sofridos)
                    {
                        l.Estatistica.GolsSofridos = sofridos;
                        corrigidas++;
                        jogosAfetados.Add(time.Key.JogoId);
                    }
            }

            if (corrigidas > 0)
            {
                context.CraquesDaPartida.RemoveRange(await context.CraquesDaPartida
                    .Where(c => jogosAfetados.Contains(c.JogoId)).ToListAsync(ct));
                await context.SaveChangesAsync(ct);
            }
            return (corrigidas, jogosAfetados.Count);
        }
    }
}
