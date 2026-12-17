using System.Text;
using AtualizadorTransfermarkt;
using ControleFutebolWeb.Data;
using Microsoft.Extensions.Configuration;
using Npgsql;

const string Ajuda = """
    Lê os times e jogadores do banco do site, busca os elencos no Transfermarkt e gera
    um script SQL + relatório. A leitura usa uma conexão que não grava; o banco só muda
    quando você executa o script, pelo botão da tela ou pelo terminal.

      AtualizadorTransfermarkt                     abre a tela no navegador
      AtualizadorTransfermarkt --competicao 1,90   sem tela: times dessas competições
      AtualizadorTransfermarkt --time 344          sem tela: só esses times
      --local                                      usa o banco de desenvolvimento
      --baixar-de-novo                             ignora as páginas guardadas nos últimos 3 dias
      --saida <pasta>                              onde gravar (padrão: saida-transfermarkt)
      --sem-navegador                              não abre o navegador sozinho
      --porta <número>                             porta da tela (padrão: 5178)

    Configuração da produção: ver LEIA-ME.md.
    """;

Console.OutputEncoding = Encoding.UTF8;
var codigo = 1;
try { codigo = await ExecutarAsync(args); }
catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or NpgsqlException)
{
    Console.Error.WriteLine($"\nErro: {ex.GetBaseException().Message}");
    // Aberto com dois cliques, a janela fecharia antes de dar para ler o erro.
    if (args.Length == 0 && !Console.IsInputRedirected)
    {
        Console.Write("\nEnter para fechar.");
        Console.ReadLine();
    }
}
return codigo;

static async Task<int> ExecutarAsync(string[] args)
{
    List<int> competicoes = [], times = [];
    bool local = false, navegador = true, novo = false;
    var pasta = Saida.PastaPadrao();

    for (var i = 0; i < args.Length; i++)
    {
        string Valor() => ++i < args.Length ? args[i] : throw new ArgumentException($"Falta o valor de {args[i - 1]}.");
        switch (args[i])
        {
            case "--competicao": competicoes = LerIds(Valor()); break;
            case "--time": times = LerIds(Valor()); break;
            case "--baixar-de-novo": novo = true; break;
            case "--local": local = true; break;
            case "--sem-navegador": navegador = false; break;
            case "--porta": Tela.Porta = int.TryParse(Valor(), out var porta) ? porta : throw new ArgumentException("Porta inválida."); break;
            case "--saida": pasta = Valor(); break;
            case "--ajuda" or "--help" or "-h": Console.WriteLine(Ajuda); return 0;
            default: throw new ArgumentException($"Opção desconhecida: {args[i]}. Use --ajuda.");
        }
    }

    // ── Conexão ──────────────────────────────────────────────────────────────
    var config = new ConfigurationBuilder()
        .AddUserSecrets(local ? typeof(FutebolContext).Assembly : typeof(Mudanca).Assembly)
        .AddEnvironmentVariables("ATUALIZADOR_")
        .Build();
    var conexao = config[local ? "ConnectionStrings:DefaultConnection" : "Producao:Conexao"]
        ?? throw new InvalidOperationException("Conexão com o banco não configurada. Veja o LEIA-ME.md do programa.");

    var pg = new NpgsqlConnectionStringBuilder(conexao)
    {
        // O próprio Postgres recusa qualquer gravação nesta conexão.
        Options = "-c default_transaction_read_only=on"
    };

    var destinoSsh = local ? null : config["Producao:Ssh"];
    if (destinoSsh != null) Console.WriteLine("Abrindo o túnel SSH...");
    using var tunel = destinoSsh == null ? null : await Tunel.AbrirAsync(destinoSsh, pg.Port);

    await using (var teste = new NpgsqlConnection(pg.ConnectionString)) await teste.OpenAsync();
    Console.WriteLine($"Banco: {pg.Database} ({(local ? "desenvolvimento" : "PRODUÇÃO")}), só leitura.\n");

    var leitor = new Leitor(pg.ConnectionString);
    if (await leitor.OQueFaltaNoBancoAsync() is { } falta) throw new InvalidOperationException(falta);
    var saida = new Saida(pasta, local);

    if (competicoes.Count == 0 && times.Count == 0)
    {
        var executor = destinoSsh != null ? Executor.Producao(destinoSsh, pg.Database!) : local ? ExecutorLocal(pg) : null;
        await Tela.AbrirAsync(leitor, saida, local, destinoSsh, pg.Database!, executor, navegador);
        return 0;
    }

    // ── Sem tela ─────────────────────────────────────────────────────────────
    foreach (var c in competicoes)
    {
        var daLiga = await leitor.TimesDaLigaAsync(c);
        times.AddRange(daLiga.Where(t => !t.Recente).Select(t => t.Id));
        if (daLiga.Count(t => t.Recente) is > 0 and var pulados)
            Console.WriteLine($"Competição {c}: {pulados} times pulados, atualizados há menos de {PaginasElenco.Validade.Days} dias. Use --time para incluir.");
    }
    var elencos = await leitor.ElencosAsync(times);
    if (elencos.Count == 0) throw new InvalidOperationException("Nenhum time para buscar nessa escolha.");

    using var http = new HttpClient();
    var buscador = new Buscador(http, saida.Paginas, usarGuardadas: !novo);
    // Com mais de uma competição, os times sem link não são procurados.
    var (ligaIdApi, usados) = await leitor.DadosParaLinksAsync(competicoes.Count == 1 ? competicoes[0] : null);
    await buscador.PrepararLinksAsync(ligaIdApi, elencos.Select(e => e.Time), usados);
    var resultados = new List<ResultadoTime>();
    foreach (var (time, elenco) in elencos)
    {
        var r = await buscador.BuscarAsync(time, elenco);
        resultados.Add(r);
        Console.WriteLine(r.Falha != null
            ? $"  {time.Nome}: NÃO PROCESSADO, {r.Falha}"
            : $"  {time.Nome}: {r.Casados.Count} de {r.Casados.Count + r.SoNoTransfermarkt.Count} casados, {r.Casados.Count(m => m.TemMudanca)} com dado novo{(r.LinkNovo is { } c ? $", link encontrado: {c.Nome}" : "")}");
    }

    var duplicados = resultados.SelectMany(r => r.Casados).Where(m => m.PossivelDuplicado != null).ToList();
    var (csv, script) = await saida.GravarAsync(resultados, m => m.PossivelDuplicado == null);

    Console.WriteLine($"\nTimes: {resultados.Count(r => r.Falha == null)} processados, {resultados.Count(r => r.Falha != null)} não processados.");
    if (buscador.Recusado) Console.WriteLine("O Transfermarkt recusou a consulta e a busca parou. Espere algumas horas antes de tentar de novo.");
    foreach (var m in duplicados)
        Console.WriteLine($"Fora do script, possível duplicado: {m.Time.Nome}, {m.Jogador.Nome} ({m.Jogador.Id}) e {m.PossivelDuplicado!.Nome} ({m.PossivelDuplicado.Id})");
    Console.WriteLine($"Relatório: {csv}");
    Console.WriteLine(script == null ? "Nenhum jogador casado: script não gerado." : $"Script:    {script.Sql} ({script.Mudancas.Count} jogadores, {script.Links.Count} links de time)");
    return script == null ? 1 : 0;
}

// Banco de desenvolvimento: usa o psql instalado nesta máquina, se houver.
static Executor? ExecutorLocal(NpgsqlConnectionStringBuilder pg)
{
    var raiz = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PostgreSQL");
    var psql = !Directory.Exists(raiz) ? null : Directory.GetDirectories(raiz)
        .Select(d => Path.Combine(d, "bin", "psql.exe")).Where(File.Exists).Order().LastOrDefault();
    if (psql == null || pg.Host is not ("localhost" or "127.0.0.1")) return null;
    return new Executor(() =>
    {
        var info = Executor.Processo(psql, "-X", "-v", "ON_ERROR_STOP=1", "-h", pg.Host, "-p", pg.Port.ToString(), "-U", pg.Username!, "-d", pg.Database!);
        info.Environment["PGPASSWORD"] = pg.Password;
        info.Environment["PGCLIENTENCODING"] = "UTF8";
        return info;
    });
}

static List<int> LerIds(string texto) => texto
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
    .Select(s => int.TryParse(s, out var id) ? id : throw new ArgumentException($"Id inválido: {s}"))
    .ToList();
