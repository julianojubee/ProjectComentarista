using System.Globalization;
using System.Text;
using ControleFutebolWeb.Models;
using ControleFutebolWeb.Services;
using static ControleFutebolWeb.Services.TransfermarktContratosService;

namespace AtualizadorTransfermarkt;

/// <summary>Acha, entre os clubes de uma competição no Transfermarkt, os que faltam no cadastro.</summary>
public static class LigasTransfermarkt
{
    // Id da competição na api-football → página dela no Transfermarkt. Quem não está
    // aqui também funciona, só que procurando cada clube pelo nome (mais consultas).
    private static readonly Dictionary<int, string> Paginas = new()
    {
        [71] = "startseite/wettbewerb/BRA1",
        [72] = "startseite/wettbewerb/BRA2",
        [39] = "startseite/wettbewerb/GB1",
        [140] = "startseite/wettbewerb/ES1",
        [135] = "startseite/wettbewerb/IT1",
        [78] = "startseite/wettbewerb/L1",
        [61] = "startseite/wettbewerb/FR1",
        [128] = "startseite/wettbewerb/AR1N",
        [305] = "startseite/wettbewerb/QSL",
        [2] = "teilnehmer/pokalwettbewerb/CL",
        [13] = "teilnehmer/pokalwettbewerb/CLI",
        [11] = "teilnehmer/pokalwettbewerb/CS",
        [73] = "teilnehmer/pokalwettbewerb/BRC",
    };

    public static string? Pagina(int? idApi) => idApi is int id ? Paginas.GetValueOrDefault(id) : null;

    /// <summary>Código da liga ("BRA1"). Copa não tem: a página de transferências é por liga.</summary>
    public static string? CodigoDaLiga(int? idApi) =>
        Pagina(idApi) is { } p && p.StartsWith("startseite/wettbewerb/") ? p.Split('/')[^1] : null;

    /// <summary>
    /// Liga cada time ao clube de nome mais parecido. É só um palpite: quem confirma é a
    /// comparação do elenco, então aqui vale arriscar, mas nunca no empate.
    /// </summary>
    public static Dictionary<int, ClubeTM> Parear(IReadOnlyCollection<Time> times, IReadOnlyCollection<ClubeTM> clubes)
    {
        var achados = new Dictionary<int, ClubeTM>();
        var usados = new HashSet<int>();
        var notas = times.SelectMany(t => clubes.Select(c => (Time: t, Clube: c, Nota: Nota(t.Nome, c))))
            .Where(x => x.Nota >= 0.3).ToList();

        foreach (var nivel in notas.GroupBy(x => x.Nota).OrderByDescending(g => g.Key))
        {
            var livres = nivel.Where(x => !achados.ContainsKey(x.Time.Id) && !usados.Contains(x.Clube.Id)).ToList();
            foreach (var x in livres)
                if (livres.Count(y => y.Time.Id == x.Time.Id) == 1 && livres.Count(y => y.Clube.Id == x.Clube.Id) == 1)
                    achados[x.Time.Id] = x.Clube;
            usados.UnionWith(achados.Values.Select(c => c.Id));
        }
        return achados;
    }

    private static double Nota(string nome, ClubeTM clube)
    {
        if (TimeNomeMatcher.SaoMesmoTime(nome, clube.Nome)) return 2;
        var nosso = Palavras(nome);
        // O endereço da página costuma trazer a cidade, que o nome às vezes não tem.
        return Math.Max(Semelhanca(nosso, Palavras(clube.Nome)), 0.9 * Semelhanca(nosso, Palavras(clube.Slug)));
    }

    private static double Semelhanca(HashSet<string> a, HashSet<string> b)
    {
        if (a.Count == 0 || b.Count == 0) return 0;
        var comuns = a.Count(x => b.Any(y => x == y || (Math.Min(x.Length, y.Length) >= 4 && (x.StartsWith(y) || y.StartsWith(x)))));
        return Math.Round((double)comuns / Math.Max(a.Count, b.Count), 3);
    }

    private static readonly HashSet<string> Genericas =
        ["fc", "cf", "sc", "ac", "ec", "cd", "ca", "cr", "se", "afc", "fk", "sk", "rc", "ud", "sv", "club", "clube", "de", "da", "do", "la", "el", "the"];

    private static HashSet<string> Palavras(string s)
    {
        var sb = new StringBuilder();
        foreach (var c in s.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        var todas = sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var uteis = todas.Where(p => !Genericas.Contains(p)).ToHashSet();
        return uteis.Count > 0 ? uteis : todas;
    }
}
