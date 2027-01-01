using System.Collections.Concurrent;
using ControleFutebolWeb.Data;
using ControleFutebolWeb.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace ControleFutebolWeb.Services
{
    /// <summary>Nota média de um jogador na temporada mais recente em que ele jogou.</summary>
    public sealed record DesempenhoTemporada(int Temporada, double NotaMedia, int Jogos);

    /// <summary>
    /// Desempenho na temporada de todos os jogadores com contrato conhecido, para a
    /// tela /Contratos filtrar e ordenar por nota. A nota não existe no banco (é
    /// calculada jogo a jogo pelos critérios do usuário), então o mapa inteiro é
    /// montado de uma vez e fica em cache.
    /// </summary>
    public class DesempenhoTemporadaService
    {
        // A escalação completa de cada jogo é carregada para o cálculo: a temporada
        // inteira não cabe numa consulta só.
        private const int JogosPorLote = 250;

        // Passada a validade, a tela ainda recebe o mapa antigo enquanto o novo é
        // calculado em segundo plano (leva segundos). Só espera quem filtra ou ordena
        // por nota sem mapa nenhum: site recém-iniciado ou ninguém abriu a tela no
        // último dia.
        private static readonly TimeSpan Validade = TimeSpan.FromMinutes(30);
        private static readonly TimeSpan Descarte = TimeSpan.FromHours(24);

        private sealed record Entrada(IReadOnlyDictionary<int, DesempenhoTemporada> Mapa, DateTime CalculadoEm)
        {
            public bool Vencida => DateTime.UtcNow - CalculadoEm > Validade;
        }

        // Um cálculo por vez: quem chega junto espera e aproveita o resultado.
        private readonly SemaphoreSlim _trava = new(1, 1);
        private readonly ConcurrentDictionary<string, byte> _renovando = new();

        private readonly IServiceScopeFactory _scopes;
        private readonly IMemoryCache _cache;
        private readonly ILogger<DesempenhoTemporadaService> _logger;

        public DesempenhoTemporadaService(IServiceScopeFactory scopes, IMemoryCache cache,
            ILogger<DesempenhoTemporadaService> logger)
        {
            _scopes = scopes;
            _cache = cache;
            _logger = logger;
        }

        /// <summary>Por id de jogador. Quem não tem jogo com nota fica fora do mapa.</summary>
        public async Task<IReadOnlyDictionary<int, DesempenhoTemporada>> CarregarAsync(string? usuarioId)
        {
            if (usuarioId != null && !await TemNotaPropriaAsync(usuarioId)) usuarioId = null;

            var chave = $"desempenho-temporada:{usuarioId}";
            if (!_cache.TryGetValue(chave, out Entrada? entrada))
                return (await RenovarAsync(chave, usuarioId)).Mapa;

            if (entrada!.Vencida) RenovarEmSegundoPlano(chave, usuarioId);
            return entrada.Mapa;
        }

        /// <summary>
        /// Só para os jogadores de uma página, quando nada é filtrado nem ordenado por
        /// nota. Sem mapa em cache, calcula apenas os jogos deles em vez de fazer a tela
        /// esperar por todos; o mapa completo fica pronto em segundo plano.
        /// </summary>
        public async Task<IReadOnlyDictionary<int, DesempenhoTemporada>> CarregarParaAsync(
            string? usuarioId, IReadOnlyCollection<int> jogadorIds)
        {
            if (usuarioId != null && !await TemNotaPropriaAsync(usuarioId)) usuarioId = null;

            var chave = $"desempenho-temporada:{usuarioId}";
            if (_cache.TryGetValue(chave, out Entrada? entrada))
            {
                if (entrada!.Vencida) RenovarEmSegundoPlano(chave, usuarioId);
                return entrada.Mapa;
            }

            using var scope = _scopes.CreateScope();
            var mapa = await CalcularAsync(scope.ServiceProvider.GetRequiredService<FutebolContext>(), usuarioId, jogadorIds);
            // Só depois: os dois cálculos juntos disputariam o processador do servidor.
            RenovarEmSegundoPlano(chave, usuarioId);
            return mapa;
        }

        private void RenovarEmSegundoPlano(string chave, string? usuarioId)
        {
            if (!_renovando.TryAdd(chave, 0)) return;
            _ = Task.Run(async () =>
            {
                try { await RenovarAsync(chave, usuarioId); }
                catch (Exception ex) { _logger.LogError(ex, "Falha ao renovar o desempenho da temporada"); }
                finally { _renovando.TryRemove(chave, out _); }
            });
        }

        // Quem não avaliou jogo, não mexeu em critério nem em escalação vê as mesmas
        // notas que todo mundo: divide um mapa só em vez de calcular o dele.
        private async Task<bool> TemNotaPropriaAsync(string usuarioId)
        {
            using var scope = _scopes.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<FutebolContext>();
            return await context.Notas.AnyAsync(n => n.UsuarioId == usuarioId)
                || await context.CriteriosNota.AnyAsync(c => c.UsuarioId == usuarioId)
                || await context.Escalacoes.AnyAsync(e => e.UsuarioId == usuarioId);
        }

        private async Task<Entrada> RenovarAsync(string chave, string? usuarioId)
        {
            await _trava.WaitAsync();
            try
            {
                if (_cache.TryGetValue(chave, out Entrada? entrada) && !entrada!.Vencida) return entrada;

                using var scope = _scopes.CreateScope();
                var mapa = await CalcularAsync(scope.ServiceProvider.GetRequiredService<FutebolContext>(), usuarioId);
                entrada = new Entrada(mapa, DateTime.UtcNow);
                _cache.Set(chave, entrada, new MemoryCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = Descarte,
                    Size = 1 + mapa.Count * 100L, // o cache do app tem SizeLimit em bytes
                });
                return entrada;
            }
            finally
            {
                _trava.Release();
            }
        }

        private static async Task<Dictionary<int, DesempenhoTemporada>> CalcularAsync(
            FutebolContext context, string? usuarioId, IReadOnlyCollection<int>? jogadorIds = null)
        {
            // Temporada passada ainda vale: o campeonato europeu 2026/27 é "2026" até
            // maio, e em janeiro os estaduais do ano novo ainda não começaram.
            var desde = DateTime.UtcNow.Year - 1;

            var jogos = context.EstatisticasJogador.SemFalecidos()
                .Where(e => e.Minutos > 0 && e.Jogo.Temporada >= desde
                         && e.Jogador.ContratoAte != null && !e.Jogador.Aposentado)
                .Select(e => new { e.JogadorId, e.JogoId, e.Jogo.Temporada });
            if (usuarioId != null)
                jogos = jogos.Union(context.Notas
                    .Where(n => n.UsuarioId == usuarioId && n.Jogo.Temporada >= desde
                             && n.Jogador.ContratoAte != null && !n.Jogador.Aposentado && !n.Jogador.Falecido)
                    .Select(n => new { n.JogadorId, n.JogoId, n.Jogo.Temporada }));

            if (jogadorIds != null) jogos = jogos.Where(j => jogadorIds.Contains(j.JogadorId));

            var participacoes = await jogos.Distinct().ToListAsync();
            var temporadaDoJogador = participacoes.GroupBy(p => p.JogadorId)
                .ToDictionary(g => g.Key, g => g.Max(p => p.Temporada));

            var somas = new Dictionary<int, NotaAcumulada>();
            foreach (var temporada in participacoes
                         .Where(p => p.Temporada == temporadaDoJogador[p.JogadorId])
                         .GroupBy(p => p.Temporada))
            {
                var daTemporada = temporada.Select(p => p.JogadorId).Distinct().ToList();
                foreach (var lote in temporada.Select(p => p.JogoId).Distinct().Order().Chunk(JogosPorLote))
                    foreach (var (jogadorId, soma) in await NotaMediaHelper.SomarAsync(context, daTemporada, lote, usuarioId))
                        somas[jogadorId] = somas.GetValueOrDefault(jogadorId) + soma;
            }

            return somas.ToDictionary(s => s.Key, s =>
                new DesempenhoTemporada(temporadaDoJogador[s.Key], s.Value.Media, s.Value.Jogos));
        }
    }
}
