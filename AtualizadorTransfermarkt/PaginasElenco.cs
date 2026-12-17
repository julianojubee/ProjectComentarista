using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using ControleFutebolWeb.Models;
using ControleFutebolWeb.Services;
using static ControleFutebolWeb.Services.TransfermarktContratosService;

namespace AtualizadorTransfermarkt;

/// <summary>
/// Páginas de elenco guardadas no disco: as que o programa baixou e as que a pessoa salvou
/// pelo navegador. Enquanto valem, o time não gera nenhuma consulta ao Transfermarkt.
/// </summary>
public class PaginasElenco(string pasta)
{
    public static readonly TimeSpan Validade = TimeSpan.FromDays(3);

    // Time sem link → clube da página salva, até o script gravar o link.
    private readonly ConcurrentDictionary<int, ClubeTM> _reconhecidos = new();

    public ClubeTM? Reconhecido(int timeId) => _reconhecidos.GetValueOrDefault(timeId);

    /// <summary>
    /// Descobre de que time é uma página já recebida, entre os que estão sem link. Quem
    /// confirma são as datas de nascimento do elenco, como na procura pela página da liga.
    /// </summary>
    public (int? TimeId, string? Erro) Reconhecer(string html, IEnumerable<(Time Time, List<Jogador> Elenco)> semLink)
    {
        if (ClubeDaPagina(html) is not { } clube) return (null, "não diz de que clube é");

        var plantel = TransfermarktContratosService.LerElenco(html);
        var achados = semLink.Where(x => Buscador.ConfirmaClube(Buscador.Comparar(x.Time, x.Elenco, plantel))).Select(x => x.Time).ToList();
        if (achados.Count == 0)
            return (null, $"o elenco de {clube.Nome} não bateu com nenhum time sem link desta liga. Se o time é desta liga, cadastre o link no site");
        if (achados.Count > 1)
            return (null, $"o elenco de {clube.Nome} bateu com mais de um time sem link ({string.Join(", ", achados.Select(t => t.Nome))}). Cadastre o link no site");

        _reconhecidos[achados[0].Id] = clube;
        return (achados[0].Id, null);
    }

    public static ClubeTM? ClubeDaPagina(string html)
    {
        if (IdDoClube(html) is not int id) return null;
        // "EC Bahia - Plantel detalhado 2026 (Visão detalhada) | Transfermarkt"
        var titulo = WebUtility.HtmlDecode(Regex.Match(html, @"<title>\s*(.*?)\s*</title>", RegexOptions.Singleline).Groups[1].Value);
        var nome = titulo.Split(" - ")[0].Trim();
        var slug = Regex.Match(html, $@"transfermarkt\.[a-z.]+/([a-z0-9][a-z0-9-]*)/kader/verein/{id}\b").Groups[1].Value;
        return new ClubeTM(id, nome.Length > 0 ? nome : $"Clube {id}", slug.Length > 0 ? slug : "-");
    }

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
