using System.Text;
using System.Text.RegularExpressions;
using ControleFutebolWeb.Services;

namespace AtualizadorTransfermarkt;

/// <summary>
/// Páginas de elenco guardadas no disco: as que o programa baixou e as que a pessoa salvou
/// pelo navegador. Enquanto valem, o time não gera nenhuma consulta ao Transfermarkt.
/// </summary>
public class PaginasElenco(string pasta)
{
    public static readonly TimeSpan Validade = TimeSpan.FromDays(3);

    private string Caminho(int idClube) => Path.Combine(pasta, $"elenco-{idClube}.html");

    public async Task<(string Html, DateTime Em)?> LerAsync(int idClube, CancellationToken ct = default)
    {
        var arquivo = new FileInfo(Caminho(idClube));
        if (!arquivo.Exists || arquivo.LastWriteTimeUtc < DateTime.UtcNow - Validade) return null;
        return (await File.ReadAllTextAsync(arquivo.FullName, ct), arquivo.LastWriteTime);
    }

    public async Task GuardarAsync(int idClube, string html)
    {
        Directory.CreateDirectory(pasta);
        await File.WriteAllTextAsync(Caminho(idClube), html, Encoding.UTF8);
    }

    /// <summary>Guarda uma página salva pelo navegador, se for mesmo um elenco detalhado.</summary>
    public async Task<(int? IdClube, string? Erro)> ReceberAsync(string html)
    {
        var elenco = TransfermarktContratosService.LerElenco(html);
        if (elenco.Count == 0)
            return (null, "não tem a tabela do elenco. Abra o link do time, espere carregar e salve a página como HTML");
        // A visão simples do elenco não traz o contrato: usada, apagaria os do site.
        if (elenco.All(j => j.ContratoAte == null))
            return (null, "é a visão simples do elenco, sem os contratos. Salve a página aberta pelo link do time");
        if (IdDoClube(html) is not int id)
            return (null, "não diz de que clube é. Salve a página de novo pelo link do time");

        await GuardarAsync(id, html);
        return (id, null);
    }

    // O endereço da própria página: na etiqueta canonical ou og:url, ou no comentário que o
    // Chrome escreve ao salvar. Os outros links não servem, porque citam outros clubes.
    public static int? IdDoClube(string html)
    {
        foreach (var rx in EnderecoDaPagina)
        {
            var m = rx.Match(html);
            if (m.Success && Regex.Match(m.Value, @"/verein/(\d+)") is { Success: true } id && int.TryParse(id.Groups[1].Value, out var n))
                return n;
        }
        return null;
    }

    private static readonly Regex[] EnderecoDaPagina =
    [
        new(@"<!-- saved from url=\(\d+\)\S+", RegexOptions.IgnoreCase),
        new(@"<link\b[^>]*\brel=[""']?canonical\b[^>]*>", RegexOptions.IgnoreCase),
        new(@"<meta\b[^>]*\bog:url\b[^>]*>", RegexOptions.IgnoreCase),
    ];
}
