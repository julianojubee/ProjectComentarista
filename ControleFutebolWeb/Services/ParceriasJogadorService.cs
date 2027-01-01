using ControleFutebolWeb.Data;
using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Models;
using ControleFutebolWeb.Models.ViewModels;
using Microsoft.EntityFrameworkCore;
using static ControleFutebolWeb.Helpers.ParceriasHelper;

namespace ControleFutebolWeb.Services
{
    /// <summary>
    /// Carrega os jogos do jogador com quem esteve em campo ao lado dele e entrega ao
    /// <see cref="ParceriasHelper"/>, que faz a conta.
    /// </summary>
    public class ParceriasJogadorService
    {
        public const int MaximoCompanheiros = 3;

        private readonly FutebolContext _context;

        public ParceriasJogadorService(FutebolContext context) => _context = context;

        public async Task<ParceriasViewModel?> MontarAsync(
            int jogadorId, string? uid, int? competicaoId, int? timeId, int? temporada,
            IReadOnlyCollection<int> combinacao, CancellationToken ct = default)
        {
            var jogador = await _context.Jogadores.Where(j => j.Id == jogadorId).Select(j => new { j.Nome, j.FotoUrl }).FirstOrDefaultAsync(ct);
            if (jogador == null) return null;

            var todos = await CarregarJogosAsync(jogadorId, uid, competicaoId, ct);
            var (jogos, timeValido, temporadaValida) = Filtrar(todos, timeId, temporada);
            var ranking = Montar(jogos);

            var ids = ranking.Todas.Select(p => p.Companheiros[0]).ToList();
            var companheiros = await _context.Jogadores.AsNoTracking()
                .Where(j => ids.Contains(j.Id))
                .Select(j => new ParceriasViewModel.Companheiro(j.Id, j.Nome, j.FotoUrl))
                .ToDictionaryAsync(c => c.Id, ct);

            // Só quem de fato jogou com ele nos jogos do filtro.
            var escolhidos = combinacao.Distinct().Where(companheiros.ContainsKey).Take(MaximoCompanheiros).ToList();

            var vm = new ParceriasViewModel
            {
                NomeJogador = jogador.Nome,
                FotoUrl = jogador.FotoUrl,
                Times = await TimesAsync(todos, ct),
                Temporadas = await TemporadasAsync(todos.Where(j => timeValido == null || j.TimeId == timeValido).ToList(), ct),
                TimeId = timeValido,
                Temporada = temporadaValida,
                Ranking = ranking,
                Companheiros = companheiros,
                Combinacao = escolhidos.Count > 0 ? Avaliar(jogos, escolhidos) : null,
            };
            if (vm.Combinacao is { Com.Jogos: > 0 })
                vm.OrigemDaCombinacao = await OrigemAsync(jogos, escolhidos, vm.Temporadas, competicaoId, ct);
            return vm;
        }

        private async Task<ParceriasViewModel.Origem> OrigemAsync(
            List<JogoDoJogador> jogos, List<int> companheiros, List<ParceriasViewModel.Opcao> temporadas,
            int? competicaoId, CancellationToken ct)
        {
            var juntos = jogos.Where(j => companheiros.All(j.Companheiros.ContainsKey)).ToList();
            var times = juntos.Select(j => j.TimeId).Distinct().ToList();
            var anos = juntos.Select(j => j.Temporada).Distinct().ToList();

            var time = times.Count != 1 ? null : await _context.Times.AsNoTracking()
                .Where(t => t.Id == times[0]).Select(t => new { t.Nome, t.EscudoUrl }).FirstOrDefaultAsync(ct);
            var cor = time == null ? null : await CoresUniformeHelper.CorDoTimeAsync(_context, times[0], ct);
            var competicao = competicaoId == null ? null : await _context.Competicoes
                .Where(c => c.Id == competicaoId).Select(c => c.Nome).FirstOrDefaultAsync(ct);

            return new ParceriasViewModel.Origem(time?.Nome, time?.EscudoUrl, cor,
                anos.Count == 1 ? temporadas.FirstOrDefault(t => t.Valor == anos[0])?.Rotulo : null, competicao);
        }

        // O time em que ele jogou por último vem primeiro.
        private async Task<List<ParceriasViewModel.Opcao>> TimesAsync(List<JogoDoJogador> jogos, CancellationToken ct)
        {
            var ids = jogos.Select(j => j.TimeId).Distinct().ToList();
            var nomes = await _context.Times.AsNoTracking()
                .Where(t => ids.Contains(t.Id)).Select(t => new { t.Id, t.Nome }).ToDictionaryAsync(t => t.Id, t => t.Nome, ct);
            return jogos.GroupBy(j => j.TimeId)
                .OrderByDescending(g => g.Max(j => j.Temporada)).ThenByDescending(g => g.Count())
                .Select(g => new ParceriasViewModel.Opcao(g.Key, nomes.GetValueOrDefault(g.Key, "Time")))
                .ToList();
        }

        // Rótulo "2025/26" ou "2025" pela maioria dos jogos dele na temporada.
        private async Task<List<ParceriasViewModel.Opcao>> TemporadasAsync(List<JogoDoJogador> jogos, CancellationToken ct)
        {
            var ids = jogos.Select(j => j.JogoId).ToList();
            var competicoes = await _context.Jogos.AsNoTracking()
                .Where(j => ids.Contains(j.Id)).Select(j => new { j.Id, j.CompeticaoId }).ToDictionaryAsync(j => j.Id, j => j.CompeticaoId, ct);
            var europeias = await TemporadaHelper.CompeticoesDeCalendarioEuropeuAsync(
                _context, competicoes.Values.Distinct().ToList());
            return jogos.GroupBy(j => j.Temporada).OrderByDescending(g => g.Key)
                .Select(g => new ParceriasViewModel.Opcao(g.Key, TemporadaHelper.Rotulo(g.Key,
                    g.Count(j => europeias.Contains(competicoes[j.JogoId])) * 2 >= g.Count())))
                .ToList();
        }

        private async Task<List<JogoDoJogador>> CarregarJogosAsync(
            int jogadorId, string? uid, int? competicaoId, CancellationToken ct)
        {
            var jogos = await _context.Jogos.AsNoTracking()
                .Where(j => j.PlacarCasa != null && j.PlacarVisitante != null
                         && (competicaoId == null || j.CompeticaoId == competicaoId)
                         && (_context.EstatisticasJogador.Any(e => e.JogoId == j.Id && e.JogadorId == jogadorId && e.Minutos > 0)
                          || _context.Escalacoes.Any(e => e.JogoId == j.Id && e.JogadorId == jogadorId && e.UsuarioId == null)))
                .Select(j => new { j.Id, j.TimeCasaId, j.TimeVisitanteId, j.Temporada, Casa = j.PlacarCasa!.Value, Visitante = j.PlacarVisitante!.Value })
                .ToListAsync(ct);
            if (jogos.Count == 0) return new();
            var ids = jogos.Select(j => j.Id).ToList();

            // Quem jogou é fato da partida: vale a escalação compartilhada, não a cópia
            // que um analista mexeu.
            var escalados = (await _context.Escalacoes.AsNoTracking()
                    .Where(e => ids.Contains(e.JogoId) && e.JogadorId != null && e.UsuarioId == null
                             && (!e.Jogador.Falecido || e.JogadorId == jogadorId))
                    .Select(e => new { e.JogoId, JogadorId = e.JogadorId!.Value, e.IsTimeCasa, e.Titular, e.FaseEscalacao })
                    .ToListAsync(ct))
                .GroupBy(e => (e.JogoId, e.JogadorId))
                .Select(g => g.OrderBy(e => e.FaseEscalacao == "FINAL" ? 1 : 0).First())
                .ToLookup(e => e.JogoId);

            var minutos = (await _context.EstatisticasJogador.AsNoTracking()
                    .Where(e => ids.Contains(e.JogoId))
                    .Select(e => new { e.JogoId, e.JogadorId, e.Minutos })
                    .ToListAsync(ct))
                .GroupBy(e => (e.JogoId, e.JogadorId))
                .ToDictionary(g => g.Key, g => g.Max(e => e.Minutos ?? 0));
            var comMinutos = minutos.Where(m => m.Value > 0).Select(m => m.Key.JogoId).ToHashSet();

            var trocas = await _context.Substituicoes.AsNoTracking()
                .Where(s => ids.Contains(s.JogoId))
                .Select(s => new { s.JogoId, s.JogadorEntrouId, s.JogadorSaiuId, s.Minuto })
                .ToListAsync(ct);
            var entradas = trocas.Where(s => s.JogadorEntrouId != null)
                .GroupBy(s => (s.JogoId, s.JogadorEntrouId!.Value)).ToDictionary(g => g.Key, g => g.Min(s => s.Minuto));
            var saidas = trocas.Where(s => s.JogadorSaiuId != null)
                .GroupBy(s => (s.JogoId, s.JogadorSaiuId!.Value)).ToDictionary(g => g.Key, g => g.Max(s => s.Minuto));

            var gols = (await _context.Gols.AsNoTracking()
                    .Where(g => ids.Contains(g.JogoId) && !g.Contra)
                    .Select(g => new { g.JogoId, g.JogadorId, g.Minuto }).ToListAsync(ct))
                .ToLookup(g => g.JogoId);
            var assistencias = (await _context.Assistencias.AsNoTracking()
                    .Where(a => ids.Contains(a.JogoId))
                    .Select(a => new { a.JogoId, a.JogadorId, a.Minuto }).ToListAsync(ct))
                .ToLookup(a => a.JogoId);

            var notas = await CarregarNotasAsync(jogadorId, uid, ids, ct);

            var lista = new List<JogoDoJogador>();
            foreach (var jogo in jogos)
            {
                Intervalo? Trecho(int id, bool titular)
                {
                    var chave = (jogo.Id, id);
                    // Jogo com estatística: quem não tem minutos não entrou.
                    int? min = comMinutos.Contains(jogo.Id) ? minutos.GetValueOrDefault(chave) : null;
                    return EmCampo(titular, min,
                        entradas.TryGetValue(chave, out var e) ? e : null,
                        saidas.TryGetValue(chave, out var s) ? s : null);
                }

                // Sem a escalação não se sabe de que lado ele estava.
                var ele = escalados[jogo.Id].FirstOrDefault(e => e.JogadorId == jogadorId);
                if (ele == null || Trecho(jogadorId, ele.Titular) is not Intervalo dele) continue;

                var companheiros = new Dictionary<int, Intervalo>();
                foreach (var c in escalados[jogo.Id].Where(e => e.IsTimeCasa == ele.IsTimeCasa && e.JogadorId != jogadorId))
                    if (Trecho(c.JogadorId, c.Titular) is Intervalo trecho) companheiros[c.JogadorId] = trecho;

                // O passe e o gol só se ligam pelo minuto. Com mais de um gol no mesmo
                // minuto (acréscimos) não dá para saber qual passe é de qual gol.
                var juntos = new Dictionary<int, int>();
                foreach (var gol in gols[jogo.Id].GroupBy(g => g.Minuto).Where(g => g.Count() == 1).Select(g => g.First()))
                {
                    var passes = assistencias[jogo.Id].Where(a => a.Minuto == gol.Minuto).ToList();
                    if (passes.Count != 1) continue;
                    var parceiro = gol.JogadorId == jogadorId ? passes[0].JogadorId
                        : passes[0].JogadorId == jogadorId ? gol.JogadorId : 0;
                    if (companheiros.ContainsKey(parceiro)) juntos[parceiro] = juntos.GetValueOrDefault(parceiro) + 1;
                }

                lista.Add(new JogoDoJogador(jogo.Id,
                    ele.IsTimeCasa ? jogo.TimeCasaId : jogo.TimeVisitanteId, jogo.Temporada,
                    ele.IsTimeCasa ? jogo.Casa : jogo.Visitante,
                    ele.IsTimeCasa ? jogo.Visitante : jogo.Casa,
                    notas.TryGetValue(jogo.Id, out var nota) ? nota : null,
                    gols[jogo.Id].Count(g => g.JogadorId == jogadorId),
                    assistencias[jogo.Id].Count(a => a.JogadorId == jogadorId),
                    dele, companheiros, juntos));
            }
            return lista;
        }

        /// <summary>
        /// Nota de cada jogo com a régua de /Jogadores/Estatisticas: a manual do usuário
        /// quando existe; senão a automática sobre a estatística importada.
        /// </summary>
        private async Task<Dictionary<int, double>> CarregarNotasAsync(
            int jogadorId, string? uid, List<int> ids, CancellationToken ct)
        {
            var manuais = await _context.Notas.AsNoTracking().Include(n => n.Detalhes)
                .Where(n => n.JogadorId == jogadorId && n.UsuarioId == uid && ids.Contains(n.JogoId))
                .ToListAsync(ct);
            // Jogo e Jogador: o bônus "não sofreu gol" lê o placar e a posição.
            var estatisticas = await _context.EstatisticasJogador.AsNoTracking()
                .Include(e => e.Jogo).Include(e => e.Jogador)
                .Where(e => e.JogadorId == jogadorId && e.Minutos > 0 && ids.Contains(e.JogoId))
                .ToListAsync(ct);

            var criterios = CriteriosNotaHelper.MergeCriterios(
                await _context.CriteriosNota.AsNoTracking().Where(c => c.UsuarioId == null).ToListAsync(ct),
                await _context.CriteriosNota.AsNoTracking().Where(c => c.UsuarioId == uid).ToListAsync(ct));

            var jogoIds = manuais.Select(n => n.JogoId).Concat(estatisticas.Select(e => e.JogoId)).Distinct().ToList();
            var lados = await LadoJogadorHelper.CarregarAsync(_context, jogoIds, uid, new[] { jogadorId }, ct);
            var contextos = await ContextoNotaHelper.CarregarAsync(_context, jogoIds, uid, ct: ct);
            var calculadora = await NotaAutomaticaHelper.CarregarAsync(_context, jogoIds, uid, criterios, lados, contextos, ct);

            var notas = estatisticas.GroupBy(e => e.JogoId)
                .ToDictionary(g => g.Key, g => calculadora.De(g.ToList(), jogadorId, g.Key).Nota);
            foreach (var n in manuais)
                notas[n.JogoId] = n.NotaManual is double manual
                    ? Math.Round(Math.Clamp(manual, 0, 10), 2)
                    : CriteriosNotaHelper.NotaFinal(n.Valor, criterios,
                        ContextoNotaHelper.De(contextos, jogadorId, n.JogoId) with { Acoes = CriteriosNotaHelper.ContarAcoes(n.Detalhes) });
            return notas;
        }
    }
}
