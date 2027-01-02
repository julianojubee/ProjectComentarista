using ControleFutebolWeb.Data;
using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Models;
using Microsoft.EntityFrameworkCore;

namespace ControleFutebolWeb.Services
{
    /// <summary>
    /// Nota por função de todos os jogadores com minutos suficientes num período (ver
    /// <see cref="NotaFuncaoHelper"/>). Período, e não temporada, porque o calendário
    /// brasileiro e o europeu não coincidem: em janeiro a temporada 2026 é um ano
    /// inteiro aqui e meia temporada lá.
    /// </summary>
    public class NotaFuncaoService
    {
        /// <summary>Dez jogos inteiros: abaixo disso a fila muda a cada rodada.</summary>
        public const int MinMinutosPadrao = 900;

        private readonly FutebolContext _context;

        public NotaFuncaoService(FutebolContext context)
        {
            _context = context;
        }

        public sealed record NotaJogador(int JogadorId, string Funcao, int Minutos, NotaFuncaoHelper.Nota Nota);

        /// <param name="SemFuncao">Têm os minutos, mas a posição é só "Meia", "Defensor" ou "Atacante".</param>
        /// <param name="ForcaLigas">Competição → força; null = poucos valores de mercado no banco, notas sem ajuste.</param>
        public sealed record Resultado(IReadOnlyDictionary<int, NotaJogador> Notas, IReadOnlyList<int> SemFuncao,
            IReadOnlyDictionary<int, double>? ForcaLigas);

        /// <param name="desde">Início do período, em UTC; null = últimos 12 meses.</param>
        public async Task<Resultado> CalcularAsync(
            DateTime? desde = null, int minMinutos = MinMinutosPadrao, CancellationToken ct = default)
        {
            var inicio = desde ?? DateTime.UtcNow.AddYears(-1);
            var query = _context.EstatisticasJogador.AsNoTracking()
                .Where(e => e.Minutos > 0 && e.Jogo.Data >= inicio && !e.Jogo.Competicao!.EhSelecaoNacional
                         && !e.Jogador.Falecido && !e.Jogador.Aposentado);

            // Somado no banco: são dezenas de milhares de linhas. Fonte e "tem passes
            // certos" ficam na chave porque é por elas que o Perfil descarta linhas; com
            // os dois separados, somar antes dá o mesmo resultado.
            var somas = await query
                .GroupBy(e => new { e.JogadorId, e.Fonte, TemPasses = e.PassesCertos > 0 })
                .Select(g => new EstatisticaJogador
                {
                    JogadorId = g.Key.JogadorId,
                    Fonte = g.Key.Fonte,
                    Minutos = g.Sum(e => e.Minutos),
                    Gols = g.Sum(e => e.Gols),
                    Assistencias = g.Sum(e => e.Assistencias),
                    FinalizacoesTotal = g.Sum(e => e.FinalizacoesTotal),
                    FinalizacoesNoGol = g.Sum(e => e.FinalizacoesNoGol),
                    PassesTotal = g.Sum(e => e.PassesTotal),
                    PassesCertos = g.Sum(e => e.PassesCertos),
                    PassesChave = g.Sum(e => e.PassesChave),
                    DriblesCertos = g.Sum(e => e.DriblesCertos),
                    Desarmes = g.Sum(e => e.Desarmes),
                    Interceptacoes = g.Sum(e => e.Interceptacoes),
                    Bloqueios = g.Sum(e => e.Bloqueios),
                    DuelosTotal = g.Sum(e => e.DuelosTotal),
                    DuelosVencidos = g.Sum(e => e.DuelosVencidos),
                    FaltasSofridas = g.Sum(e => e.FaltasSofridas),
                    Defesas = g.Sum(e => e.Defesas),
                    GolsSofridos = g.Sum(e => e.GolsSofridos),
                })
                .ToListAsync(ct);

            var linhas = somas.GroupBy(e => e.JogadorId)
                .Where(g => g.Sum(e => e.Minutos!.Value) >= minMinutos)
                .ToDictionary(g => g.Key, g => g.ToList());

            var ids = linhas.Keys.ToList();
            var funcoes = (await _context.Jogadores.AsNoTracking().Where(j => ids.Contains(j.Id))
                    .Select(j => new Jogador { Id = j.Id, Posicao = j.Posicao, PosicaoDetalhada = j.PosicaoDetalhada })
                    .ToListAsync(ct))
                .ToDictionary(j => j.Id, PosicaoDetalhadaHelper.Funcao);

            var minutos = await query.GroupBy(e => new { e.JogadorId, e.Jogo.CompeticaoId })
                .Select(g => new { g.Key.JogadorId, g.Key.CompeticaoId, Minutos = g.Sum(e => e.Minutos!.Value) })
                .ToListAsync(ct);
            var ligas = await ForcaLigasAsync(minutos.Select(m => m.CompeticaoId).Distinct().ToList(), ct);
            // Quem jogou em mais de uma competição fica com a média, pesada pelos minutos.
            var forcas = ligas == null ? null : minutos.Where(m => linhas.ContainsKey(m.JogadorId))
                .GroupBy(m => m.JogadorId).Where(g => g.All(m => ligas.ContainsKey(m.CompeticaoId)))
                .ToDictionary(g => g.Key, g => g.Sum(m => ligas[m.CompeticaoId] * m.Minutos) / g.Sum(m => m.Minutos));

            var notas = new Dictionary<int, NotaJogador>();
            foreach (var grupo in funcoes.Where(f => f.Value != null).GroupBy(f => f.Value!, f => f.Key))
            {
                var metricas = NotaFuncaoHelper.Metricas(grupo.Key);
                var perfis = grupo.ToDictionary(id => id, id => SimilaridadeJogadorHelper.Perfil(linhas[id], metricas));
                foreach (var (id, nota) in NotaFuncaoHelper.Calcular(grupo.Key, perfis, forcas))
                    notas[id] = new NotaJogador(id, grupo.Key, linhas[id].Sum(e => e.Minutos!.Value), nota);
            }

            return new Resultado(notas, funcoes.Where(f => f.Value == null).Select(f => f.Key).ToList(), ligas);
        }

        // Dois anos de jogos, e não só o período da nota: quanto mais confrontos entre
        // ligas, mais firme a comparação. Só as competições em que os jogadores atuaram.
        private async Task<Dictionary<int, double>?> ForcaLigasAsync(List<int> competicoes, CancellationToken ct)
        {
            var valores = (await _context.Jogadores.AsNoTracking()
                    .Where(j => j.ValorMercado != null && !j.Falecido && !j.Aposentado)
                    .Select(j => new { j.TimeId, Valor = j.ValorMercado!.Value }).ToListAsync(ct))
                .GroupBy(j => j.TimeId)
                .Select(g => (g.Key, Valor: ForcaLigasCalculator.ValorDoElenco(g.Select(j => j.Valor))))
                .Where(x => x.Valor != null).ToDictionary(x => x.Key, x => x.Valor!.Value);
            if (valores.Count < ForcaLigasCalculator.MinTimesComValor) return null;

            var inicio = DateTime.UtcNow.AddYears(-2);
            var jogos = await _context.Jogos.AsNoTracking()
                .Where(j => competicoes.Contains(j.CompeticaoId) && j.Data >= inicio && j.PlacarCasa != null && j.PlacarVisitante != null)
                .Select(j => new Jogo
                {
                    Id = j.Id, CompeticaoId = j.CompeticaoId, TimeCasaId = j.TimeCasaId, TimeVisitanteId = j.TimeVisitanteId,
                    PlacarCasa = j.PlacarCasa, PlacarVisitante = j.PlacarVisitante, EstatisticasJson = j.EstatisticasJson,
                    TimeCasa = new Time { Id = j.TimeCasaId, IdApi = j.TimeCasa.IdApi },
                    TimeVisitante = new Time { Id = j.TimeVisitanteId, IdApi = j.TimeVisitante.IdApi },
                }).ToListAsync(ct);
            return ForcaLigasCalculator.Calcular(jogos, valores);
        }
    }
}
