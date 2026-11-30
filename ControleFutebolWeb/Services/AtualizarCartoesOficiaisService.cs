using ControleFutebolWeb.Data;
using Microsoft.EntityFrameworkCore;

namespace ControleFutebolWeb.Services
{
    // Sincroniza os cartões oficiais (tabela da CBF) das competições com
    // Competicao.CbfTabela preenchida, na temporada mais recente de cada uma.
    // A CBF atualiza a tabela depois das súmulas, então o ciclo é espaçado; os
    // cartões de jogos de rodadas que a CBF ainda não contou continuam vindo da
    // api-football até o próximo ciclo (ver DadosDesempate.Construir).
    public class AtualizarCartoesOficiaisService : BackgroundService
    {
        public const string Chave = "AtualizarCartoesOficiais";

        private readonly IServiceProvider _serviceProvider;
        private readonly ILogger<AtualizarCartoesOficiaisService> _logger;
        private readonly ServicoMonitor _monitor;

        private static readonly TimeSpan IntervaloEntreCiclos = TimeSpan.FromHours(6);

        public AtualizarCartoesOficiaisService(
            IServiceProvider serviceProvider,
            ILogger<AtualizarCartoesOficiaisService> logger,
            ServicoMonitor monitor)
        {
            _serviceProvider = serviceProvider;
            _logger = logger;
            _monitor = monitor;
            _monitor.Registrar(Chave,
                "Atualizar Cartões Oficiais (CBF)",
                "Lê CA/CV de cada time na tabela da CBF e grava em CartoesOficiaisTimes (usados no desempate).");
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _monitor.Atualizar(Chave, s =>
            {
                s.Estado = EstadoServico.Aguardando;
                s.IniciadoEm = DateTime.Now;
                s.UltimaAtividade = "Aguardando 60s para iniciar...";
            });

            await Task.Delay(TimeSpan.FromSeconds(60), stoppingToken);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await ExecutarCiclo(stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "[CartoesCBF] Erro inesperado no ciclo.");
                    _monitor.Atualizar(Chave, s => s.UltimaAtividade = $"Erro: {ex.Message}");
                }

                if (stoppingToken.IsCancellationRequested) break;

                var proximo = DateTime.Now.Add(IntervaloEntreCiclos);
                _monitor.Atualizar(Chave, s =>
                {
                    s.Estado = EstadoServico.Aguardando;
                    s.ProximoCicloEm = proximo;
                });

                await Task.Delay(IntervaloEntreCiclos, stoppingToken);
            }

            _monitor.Atualizar(Chave, s =>
            {
                s.Estado = EstadoServico.Parado;
                s.ProximoCicloEm = null;
            });
        }

        private async Task ExecutarCiclo(CancellationToken ct)
        {
            _monitor.Atualizar(Chave, s =>
            {
                s.Estado = EstadoServico.Rodando;
                s.UltimoCicloEm = DateTime.Now;
                s.UltimaAtividade = "Lendo a tabela da CBF...";
            });

            using var scope = _serviceProvider.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<FutebolContext>();
            var cbf = scope.ServiceProvider.GetRequiredService<CartoesOficiaisCbfService>();

            var competicoes = await context.Competicoes.AsNoTracking()
                .Where(c => c.CbfTabela != null && c.CbfTabela != "")
                .ToListAsync(ct);

            var resumo = new List<string>();
            foreach (var competicao in competicoes)
            {
                var temporada = await context.Jogos
                    .Where(j => j.CompeticaoId == competicao.Id)
                    .MaxAsync(j => (int?)j.Temporada, ct);
                if (temporada == null) continue;

                try
                {
                    var r = await cbf.SincronizarAsync(competicao, temporada.Value, ct);
                    resumo.Add($"{competicao.Nome} {temporada}: {r.Gravados}/{r.LidosNaFonte} times (rodada {r.Rodada})");
                    _logger.LogInformation("[CartoesCBF] {Comp} {Temp}: {G}/{L} times gravados, rodada {R}.",
                        competicao.Nome, temporada, r.Gravados, r.LidosNaFonte, r.Rodada);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    resumo.Add($"{competicao.Nome}: erro ({ex.Message})");
                    _logger.LogError(ex, "[CartoesCBF] Falha ao sincronizar {Comp} {Temp}.", competicao.Nome, temporada);
                }
            }

            _monitor.Atualizar(Chave, s =>
            {
                s.CiclosCompletos++;
                s.UltimaAtividade = resumo.Count == 0
                    ? "Nenhuma competição com tabela da CBF configurada."
                    : string.Join(" · ", resumo);
            });
        }
    }
}
