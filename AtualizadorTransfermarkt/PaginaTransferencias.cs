using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using HtmlAgilityPack;

namespace AtualizadorTransfermarkt;

/// <summary>Ponta de um movimento. Id nulo: fim de carreira, que lá não é um clube.</summary>
public record PontaTM(int? Id, string Nome)
{
    // Clubes que o Transfermarkt inventa para quem ficou sem nenhum.
    public bool SemClube => Id is null or 515 or 75 or 123;
}

/// <param name="Em">Só o fim de empréstimo traz data; os outros movimentos vêm sem.</param>
public record MovimentoTM(long IdJogador, string Jogador, int? Idade, PontaTM De, PontaTM Para, string Tipo, DateOnly? Em);

/// <summary>
/// Página "Transferências" de uma liga no Transfermarkt: entradas e saídas de todos os
/// clubes da temporada numa consulta só. Fica guardada por um dia.
/// </summary>
public class PaginaTransferencias(string pasta)
{
    public static readonly TimeSpan Validade = TimeSpan.FromDays(1);

    private string Caminho(string codigo) => Path.Combine(pasta, $"transferencias-{codigo}.html");

    public async Task<(string Html, DateTime Em)?> LerAsync(string codigo, CancellationToken ct = default)
    {
        var arquivo = new FileInfo(Caminho(codigo));
        if (!arquivo.Exists || arquivo.LastWriteTimeUtc < DateTime.UtcNow - Validade) return null;
        return (await File.ReadAllTextAsync(arquivo.FullName, ct), arquivo.LastWriteTime);
    }

    public async Task GuardarAsync(string codigo, string html)
    {
        Directory.CreateDirectory(pasta);
        await File.WriteAllTextAsync(Caminho(codigo), html, Encoding.UTF8);
    }

    /// <summary>Guarda a página salva pelo navegador. Devolve o que há de errado com ela, se houver.</summary>
    public async Task<string?> ReceberAsync(string codigo, string html)
    {
        if (Ler(html).Movimentos.Count == 0)
            return "não tem a lista de transferências. Abra o link da liga, espere carregar e salve a página como HTML";
        if (CodigoDaPagina(html) != codigo) return "é de outra liga";
        await GuardarAsync(codigo, html);
        return null;
    }

    /// <summary>Código da liga ("BRA1"), pelo formulário de filtros da própria página.</summary>
    public static string? CodigoDaPagina(string html) =>
        Regex.Match(html, @"<form\b[^>]*\baction=""[^""]*/transfers/wettbewerb/(\w+)") is { Success: true } m ? m.Groups[1].Value : null;

    public static (Dictionary<int, string> Clubes, List<MovimentoTM> Movimentos) Ler(string html)
    {
        var doc = new HtmlDocument();
        doc.LoadHtml(html);
        var clubes = new Dictionary<int, string>();
        var movimentos = new List<MovimentoTM>();
        var vistos = new HashSet<string>();

        foreach (var titulo in doc.DocumentNode.SelectNodes("//h2[starts-with(@id,'to-')]") ?? Enumerable.Empty<HtmlNode>())
        {
            if (!int.TryParse(titulo.GetAttributeValue("id", "")[3..], out var idClube)) continue;
            var clube = new PontaTM(idClube, Texto(titulo));
            clubes[idClube] = clube.Nome;

            foreach (var tabela in titulo.ParentNode.SelectNodes(".//table") ?? Enumerable.Empty<HtmlNode>())
            {
                // "Entradas" ou "Saídas", no cabeçalho da primeira coluna.
                var cabeca = Texto(tabela.SelectSingleNode(".//th"));
                var entrada = cabeca.StartsWith("Entrada", StringComparison.OrdinalIgnoreCase);
                if (!entrada && !cabeca.StartsWith("Sa", StringComparison.OrdinalIgnoreCase)) continue;

                foreach (var tr in tabela.SelectNodes(".//tr[td]") ?? Enumerable.Empty<HtmlNode>())
                {
                    var link = tr.SelectSingleNode(".//a[contains(@href,'/profil/spieler/')]");
                    var tds = tr.Elements("td").ToList();
                    if (link == null || tds.Count < 3) continue;
                    if (!long.TryParse(Regex.Match(link.GetAttributeValue("href", ""), @"/spieler/(\d+)").Groups[1].Value, out var id)) continue;

                    var outro = tds[^2].SelectSingleNode(".//a[contains(@href,'/verein/')]");
                    var ponta = outro == null ? new PontaTM(null, Texto(tds[^2]))
                        : new PontaTM(int.Parse(Regex.Match(outro.GetAttributeValue("href", ""), @"/verein/(\d+)").Groups[1].Value), Titulo(outro));
                    var (de, para) = entrada ? (ponta, clube) : (clube, ponta);

                    // Negócio entre dois clubes da liga aparece duas vezes: na saída de um e na entrada do outro.
                    var idNegocio = Regex.Match(tds[^1].InnerHtml, @"/transfer_id/(\d+)").Groups[1].Value;
                    if (!vistos.Add(idNegocio.Length > 0 ? idNegocio : $"{id}|{de.Id}|{para.Id}")) continue;

                    var tipo = Texto(tds[^1]);
                    var idade = tr.SelectSingleNode("./td[contains(@class,'alter')]");
                    movimentos.Add(new MovimentoTM(id, Titulo(link), int.TryParse(Texto(idade), out var n) ? n : null, de, para, tipo, Data(tipo)));
                }
            }
        }
        return (clubes, movimentos);
    }

    private static string Titulo(HtmlNode a)
    {
        var t = WebUtility.HtmlDecode(a.GetAttributeValue("title", "")).Trim();
        return t.Length > 0 ? t : Texto(a);
    }

    private static string Texto(HtmlNode? n) =>
        n == null ? "" : Regex.Replace(WebUtility.HtmlDecode(
            // Um espaço entre as etiquetas: "Fim do empréstimo<br><i>31/12/2026</i>".
            string.Join(' ', n.DescendantsAndSelf().Where(x => x.NodeType == HtmlNodeType.Text).Select(x => x.InnerText))), @"\s+", " ").Trim();

    private static DateOnly? Data(string tipo) =>
        DateOnly.TryParseExact(Regex.Match(tipo, @"\d{2}/\d{2}/\d{4}").Value, "dd/MM/yyyy", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var d) ? d : null;
}
