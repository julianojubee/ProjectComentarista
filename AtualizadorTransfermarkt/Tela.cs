using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace AtualizadorTransfermarkt;

/// <summary>A tela do programa: um servidor que só atende este computador e abre no navegador.</summary>
public static class Tela
{
    public static int Porta { get; set; } = 5178;

    public record PedidoBusca(List<int> Times, int? Liga, bool Historico = false);
    public record PedidoScript(List<int> Jogadores, List<int>? Fotos);
    public record PedidoExecucao(string Id);

    public static async Task AbrirAsync(Leitor leitor, Saida saida, bool local, string? destinoSsh, string banco, Executor? executor, bool abrirNavegador)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k => k.ListenLocalhost(Porta));
        var app = builder.Build();
        var busca = new BuscaEmAndamento(leitor);
        var execucoes = new Execucoes(leitor, executor);

        app.Use(async (ctx, next) =>
        {
            // Só páginas desta tela: barra outro site aberto no navegador que tente usar
            // o programa (por nome de domínio apontado para cá ou por formulário).
            var req = ctx.Request;
            if (req.Host.Value != $"localhost:{Porta}" ||
                HttpMethods.IsPost(req.Method) && req.Headers["X-Atualizador"] != "1")
            {
                ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
            ctx.Response.Headers.CacheControl = "no-cache";
            try { await next(); }
            catch (Exception ex) when (!ctx.Response.HasStarted && ex.GetBaseException() is NpgsqlException or System.Net.Sockets.SocketException or IOException or TimeoutException)
            {
                Console.Error.WriteLine($"Erro: {ex.GetBaseException().Message}");
                ctx.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                await ctx.Response.WriteAsJsonAsync(new { erro = $"Não foi possível ler o banco: {ex.GetBaseException().Message}" });
            }
        });

        var arquivos = new PhysicalFileProvider(Path.Combine(AppContext.BaseDirectory, "tela"));
        app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = arquivos });
        app.UseStaticFiles(new StaticFileOptions { FileProvider = arquivos });

        app.MapGet("/api/ambiente", () => new { local, banco });
        app.MapGet("/api/ligas", (CancellationToken ct) => leitor.LigasAsync(ct));
        app.MapGet("/api/ligas/{id:int}/times", (int id, CancellationToken ct) => leitor.TimesDaLigaAsync(id, ct));

        app.MapGet("/api/busca", () => busca.Estado());
        app.MapPost("/api/busca", (PedidoBusca p) => p.Times.Count == 0
            ? Results.BadRequest(new { erro = "Escolha pelo menos um time." })
            : busca.Iniciar(p.Times, p.Liga, p.Historico) ? Results.Ok() : Results.Conflict(new { erro = "Já existe uma busca em andamento." }));
        app.MapPost("/api/busca/parar", () => busca.Parar());

        app.MapPost("/api/script", async (PedidoScript p) =>
        {
            var resultados = busca.Resultados();
            if (busca.Rodando || resultados.Count == 0)
                return Results.Conflict(new { erro = "Espere a busca terminar para gerar o script." });

            var escolhidos = p.Jogadores.ToHashSet();
            var fotos = (p.Fotos ?? []).ToHashSet();
            resultados = [.. resultados.Select(r => r with
            {
                Casados = [.. r.Casados.Select(m => m with { TrocarFoto = m.FotoNova != null && fotos.Contains(m.Jogador.Id) })]
            })];
            var (csv, script) = await saida.GravarAsync(resultados, m => escolhidos.Contains(m.Jogador.Id));
            if (script == null) return Results.BadRequest(new { erro = "Marque pelo menos um jogador." });
            if (!execucoes.Preparar(script))
                return Results.Conflict(new { erro = "Espere a atualização em andamento terminar." });
            return Results.Ok(new
            {
                script.Id, csv, script.Sql, jogadores = script.Mudancas.Count, links = script.Links.Count, historicos = script.Mudancas.Count(m => m.Historico != null),
                fotos = script.Mudancas.Count(m => m.TrocarFoto),
                podeExecutar = executor != null, comando = Comando(script.Sql)
            });
        });

        app.MapPost("/api/script/executar", async (PedidoExecucao p) =>
        {
            var (r, desfazer, erro) = await execucoes.ExecutarAsync(p.Id);
            if (r == null) return Results.Conflict(new { erro });
            return Results.Ok(new
            {
                situacao = r.Situacao.ToString(), r.Jogadores, r.Links, r.Saida, desfazer, quando = DateTime.Now,
                comandoDesfazer = desfazer == null ? null : Comando(desfazer)
            });
        });

        string? Comando(string arquivo) => local || destinoSsh == null ? null
            : $"Get-Content '{arquivo.Replace("'", "''")}' | ssh {destinoSsh} \"sudo -u postgres psql -d {banco}\"";

        try { await app.StartAsync(); }
        catch (IOException)
        {
            throw new InvalidOperationException($"O programa já está aberto em http://localhost:{Porta} (ou outro programa usa essa porta).");
        }

        Console.WriteLine($"Tela aberta em http://localhost:{Porta}\nDeixe esta janela aberta enquanto usa. Ctrl+C encerra.");
        if (abrirNavegador) Process.Start(new ProcessStartInfo($"http://localhost:{Porta}") { UseShellExecute = true });
        await app.WaitForShutdownAsync();
    }
}

/// <summary>Executa o último script gerado: um por vez, e cada um só até dar certo.</summary>
public class Execucoes(Leitor leitor, Executor? executor)
{
    private readonly SemaphoreSlim _vez = new(1, 1);
    private Script? _script;
    private bool _incerto;   // a tentativa anterior deste script pode ter gravado

    /// <summary>Gerar outro script invalida o anterior: só vale o que está na tela.</summary>
    public bool Preparar(Script script)
    {
        if (!_vez.Wait(0)) return false;
        (_script, _incerto) = (script, false);
        _vez.Release();
        return true;
    }

    public async Task<(Execucao? Resultado, string? Desfazer, string? Erro)> ExecutarAsync(string id)
    {
        if (executor == null) return (null, null, "A execução pela tela não está configurada. Use o comando.");
        if (!await _vez.WaitAsync(0)) return (null, null, "Já existe uma atualização em andamento.");
        try
        {
            var script = Volatile.Read(ref _script);
            if (script == null || script.Id != id)
                return (null, null, "Este script já foi executado ou foi trocado por outro. Gere de novo para executar.");

            // Antes de gravar: se não der para salvar como desfazer, não executa.
            var desfazer = await Saida.GravarDesfazerAsync(script, await leitor.EstadoAtualAsync(script));
            Console.WriteLine($"{DateTime.Now:HH:mm:ss} Executando {Path.GetFileName(script.Sql)}...");
            var r = await executor.ExecutarAsync(script.Conteudo);
            Console.WriteLine($"{DateTime.Now:HH:mm:ss} {r.Situacao}: {r.Jogadores} jogadores, {r.Links} links.\n{r.Saida}\n");

            if (r.Situacao == Situacao.NadaGravado)
            {
                if (!_incerto) File.Delete(desfazer);
                return (r, _incerto ? desfazer : null, null);
            }
            _incerto = r.Situacao == Situacao.Incerto;
            if (r.Situacao == Situacao.Gravado) Interlocked.CompareExchange(ref _script, null, script);
            return (r, desfazer, null);
        }
        finally { _vez.Release(); }
    }
}

/// <summary>A busca atual (uma por vez) e o que ela já trouxe.</summary>
public class BuscaEmAndamento(Leitor leitor)
{
    private readonly object _trava = new();
    private List<ResultadoTime> _resultados = [];
    private CancellationTokenSource? _cts;
    private int _total;
    private string? _timeAtual, _erro;
    private bool _recusado, _parada;

    public bool Rodando { get { lock (_trava) return _cts != null; } }
    public List<ResultadoTime> Resultados() { lock (_trava) return [.. _resultados]; }
    public void Parar() { lock (_trava) _cts?.Cancel(); }

    public bool Iniciar(List<int> times, int? liga, bool historico)
    {
        lock (_trava)
        {
            if (_cts != null) return false;
            (_cts, _resultados, _total, _timeAtual, _erro, _recusado, _parada) = (new(), [], times.Count, null, null, false, false);
            var ct = _cts.Token;
            _ = Task.Run(() => RodarAsync(times, liga, historico, ct));
            return true;
        }
    }

    // Histórico recente não é buscado de novo, a menos que o jogador tenha trocado de clube
    // depois: assim dá para continuar uma busca que parou no meio sem gastar consultas.
    private static bool PrecisaDeHistorico(Mudanca m, Dictionary<int, DateTime> buscados) =>
        !buscados.TryGetValue(m.Jogador.Id, out var em) || em < DateTime.UtcNow.AddDays(-30) ||
        m.Tm.NoClubeDesde > DateOnly.FromDateTime(em);

    private async Task RodarAsync(List<int> ids, int? liga, bool historico, CancellationToken ct)
    {
        try
        {
            using var http = new HttpClient();
            using var httpFotos = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            var buscador = new Buscador(http);
            var times = await leitor.ElencosAsync(ids, ct);
            lock (_trava) _total = times.Count;

            var (ligaIdApi, usados) = await leitor.DadosParaLinksAsync(liga, ct);
            await buscador.PrepararLinksAsync(ligaIdApi, times.Select(t => t.Time), usados, ct);

            foreach (var (time, elenco) in times)
            {
                ct.ThrowIfCancellationRequested();
                lock (_trava) _timeAtual = time.Nome;
                var r = await FotosJogador.ConferirAsync(httpFotos, await buscador.BuscarAsync(time, elenco, ct), ct);
                if (historico && r.Falha == null)
                {
                    var buscados = await leitor.HistoricosBuscadosAsync([.. r.Casados.Select(m => m.Jogador.Id)], ct);
                    r = await buscador.ComHistoricoAsync(r, m => PrecisaDeHistorico(m, buscados),
                        (i, n) => { lock (_trava) _timeAtual = $"{time.Nome}, transferências do jogador {i} de {n}"; }, ct);
                }
                lock (_trava) { _resultados.Add(r); _recusado = buscador.Recusado; }
            }
            ct.ThrowIfCancellationRequested();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { lock (_trava) _parada = true; }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Erro na busca: {ex}");
            lock (_trava) _erro = ex.GetBaseException().Message;
        }
        finally { lock (_trava) { _cts?.Dispose(); _cts = null; _timeAtual = null; } }
    }

    public object Estado()
    {
        lock (_trava)
            return new
            {
                rodando = _cts != null, total = _total, timeAtual = _timeAtual, erro = _erro, recusado = _recusado, parada = _parada,
                times = _resultados.Select(r => new
                {
                    r.Time.Id, r.Time.Nome, r.Time.EscudoUrl, r.Falha,
                    r.HistoricosFaltando,
                    linkNovo = r.LinkNovo is { } c ? new { c.Nome, url = GeradorSql.Url(c) } : null,
                    soNoTransfermarkt = r.SoNoTransfermarkt.Select(t => t.Nome),
                    soNoSite = r.SoNoSite.Count,
                    jogadores = r.Casados.Select(m => new
                    {
                        m.Jogador.Id, m.Jogador.Nome, nomeTm = m.Tm.Nome, m.CasadoPor, m.TemMudanca,
                        contratoAntes = m.Jogador.ContratoAte, contrato = m.Tm.ContratoAte,
                        valorAntes = Euros(m.Jogador.ValorMercado), valor = Euros(m.Tm.ValorMercado), transferencias = m.Historico?.Itens.Count,
                        desde = m.Tm.NoClubeDesde, m.Tm.EmprestadoPor,
                        m.PreencheNascimento, m.PreencheAltura,
                        fotoSite = m.Jogador.FotoUrl, fotoTm = m.Tm.FotoUrl, trocaFoto = m.FotoNova != null, m.SugereFoto,
                        fotoNoSite = m.Foto.ToString(),
                        nomeCompleto = m.NomeCompleto is { } n ? $"{n.Primeiro} {n.Ultimo}" : null,
                        duplicado = m.PossivelDuplicado is { } d ? $"{d.Nome} ({d.Id})" : null
                    })
                }).ToList()
            };
    }

    private static string? Euros(long? v) => v is long n ? ControleFutebolWeb.Models.ValorEuros.Formatar(n) : null;
}
