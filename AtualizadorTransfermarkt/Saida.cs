using System.Text;

namespace AtualizadorTransfermarkt;

/// <summary>O que a execução precisa saber de um script, seja de contratos ou de transferências.</summary>
public interface IScript
{
    string Id { get; }
    string Sql { get; }
    string Conteudo { get; }

    /// <summary>Lê os valores de agora e grava, ao lado do script, o arquivo que volta a eles.</summary>
    Task<string> GravarDesfazerAsync(Leitor leitor);
}

/// <summary>Um script gerado, guardado na memória para ser executado exatamente como foi conferido.</summary>
public record Script(string Id, string Csv, string Sql, string Conteudo, IReadOnlyList<Mudanca> Mudancas,
    IReadOnlyDictionary<int, ControleFutebolWeb.Services.TransfermarktContratosService.ClubeTM> Links) : IScript
{
    public async Task<string> GravarDesfazerAsync(Leitor leitor) => await Saida.GravarDesfazerAsync(this, await leitor.EstadoAtualAsync(this));
}

public record ScriptTransferencias(string Id, string Csv, string Sql, string Conteudo, IReadOnlyList<MudancaDeTime> Lista, DateOnly Dia) : IScript
{
    public async Task<string> GravarDesfazerAsync(Leitor leitor)
    {
        var antes = await leitor.AntesDaTransferenciaAsync([.. Lista.Select(t => t.Jogador!.Id)]);
        return await Saida.GravarDesfazerAsync(Sql, () => SqlTransferencias.GerarDesfazer(this, antes, DateTime.Now));
    }
}

/// <summary>Grava o relatório e o script na pasta de saída.</summary>
public class Saida(string pasta, bool local)
{
    public PaginasElenco Paginas { get; } = new(Path.Combine(pasta, "paginas"));
    public PaginaTransferencias Transferencias { get; } = new(Path.Combine(pasta, "paginas"));

    public async Task<(string Csv, Script? Script)> GravarAsync(
        IReadOnlyCollection<ResultadoTime> resultados, Func<Mudanca, bool> incluir)
    {
        var agora = DateTime.Now;
        Directory.CreateDirectory(pasta);
        var nome = Path.Combine(Path.GetFullPath(pasta), $"{Prefixo("transfermarkt")}{agora:yyyyMMdd-HHmmss}");

        await File.WriteAllTextAsync(nome + ".csv", Relatorio.De(resultados, incluir).ToString(), new UTF8Encoding(true));

        var mudancas = resultados.SelectMany(r => r.Casados).Where(incluir).ToList();
        if (mudancas.Count == 0) return (nome + ".csv", null);

        // Time com todos os jogadores desmarcados também fica sem o link.
        var comJogador = mudancas.Select(m => m.Time.Id).ToHashSet();
        var links = resultados.Where(r => r.LinkNovo != null && comJogador.Contains(r.Time.Id))
            .ToDictionary(r => r.Time.Id, r => r.LinkNovo!);

        var conteudo = GeradorSql.Gerar(mudancas, agora, links);
        await File.WriteAllTextAsync(nome + ".sql", conteudo, new UTF8Encoding(false));
        return (nome + ".csv", new Script(Guid.NewGuid().ToString("N"), nome + ".csv", nome + ".sql", conteudo, mudancas, links));
    }

    private string Prefixo(string tipo) => $"{tipo}-{(local ? "local-" : "")}";

    public async Task<(string Csv, ScriptTransferencias? Script)> GravarTransferenciasAsync(IReadOnlyCollection<MudancaDeTime> lista, Func<MudancaDeTime, bool> incluir)
    {
        var agora = DateTime.Now;
        Directory.CreateDirectory(pasta);
        var nome = Path.Combine(Path.GetFullPath(pasta), $"{Prefixo("transferencias")}{agora:yyyyMMdd-HHmmss}");
        var escolhidas = lista.Where(t => t.PodeEntrar && incluir(t)).ToList();

        await File.WriteAllTextAsync(nome + ".csv", Relatorio.DeTransferencias(lista, escolhidas.Contains), new UTF8Encoding(true));
        if (escolhidas.Count == 0) return (nome + ".csv", null);

        var conteudo = SqlTransferencias.Gerar(escolhidas, agora);
        await File.WriteAllTextAsync(nome + ".sql", conteudo, new UTF8Encoding(false));
        return (nome + ".csv", new ScriptTransferencias(Guid.NewGuid().ToString("N"), nome + ".csv", nome + ".sql", conteudo, escolhidas, DateOnly.FromDateTime(agora)));
    }

    /// <summary>Grava, ao lado do script, o que devolve os valores que estão no banco agora.</summary>
    public static Task<string> GravarDesfazerAsync(Script script, EstadoAnterior antes) =>
        GravarDesfazerAsync(script.Sql, () => GeradorSql.GerarDesfazer(script, antes, DateTime.Now));

    public static async Task<string> GravarDesfazerAsync(string sql, Func<string> conteudo)
    {
        var caminho = Path.ChangeExtension(sql, null) + "-desfazer.sql";
        // Já existe quando a tentativa anterior caiu no meio. Ela pode ter gravado, e aí os
        // valores de agora já seriam os novos: vale o arquivo da primeira vez.
        if (File.Exists(caminho)) return caminho;
        await File.WriteAllTextAsync(caminho, conteudo(), new UTF8Encoding(false));
        return caminho;
    }

    /// <summary>Pasta padrão: na raiz do projeto, mesmo aberto com dois cliques dentro de bin/.</summary>
    public static string PastaPadrao()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "ControleFutebolWeb.sln")))
                return Path.Combine(d.FullName, "saida-transfermarkt");
        return Path.GetFullPath("saida-transfermarkt");
    }
}
