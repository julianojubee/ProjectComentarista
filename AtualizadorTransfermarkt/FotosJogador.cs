using System.Security.Cryptography;

namespace AtualizadorTransfermarkt;

public enum FotoNoSite
{
    /// <summary>Não deu para conferir: não sugere a troca.</summary>
    Desconhecida,
    Vazia,

    /// <summary>A silhueta que a api-football entrega para quem ela não tem foto.</summary>
    Generica,
    Propria
}

/// <summary>Descobre quem, no site, está sem foto de verdade.</summary>
public static class FotosJogador
{
    // A silhueta é sempre o mesmo arquivo, com endereço diferente para cada jogador.
    private const string Md5Silhueta = "430D67FD79AD0A355B212D5780886E34";

    public static async Task<ResultadoTime> ConferirAsync(HttpClient http, ResultadoTime r, CancellationToken ct = default)
    {
        using var vagas = new SemaphoreSlim(6);
        var casados = await Task.WhenAll(r.Casados.Select(async m =>
        {
            if (m.FotoNova == null) return m;   // sem outra foto para oferecer, não há o que conferir
            await vagas.WaitAsync(ct);
            try { return m with { Foto = await ClassificarAsync(http, m.Jogador.FotoUrl, ct) }; }
            finally { vagas.Release(); }
        }));
        return r with { Casados = [.. casados] };
    }

    public static async Task<FotoNoSite> ClassificarAsync(HttpClient http, string? url, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(url)) return FotoNoSite.Vazia;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            !uri.Host.EndsWith(".api-sports.io", StringComparison.OrdinalIgnoreCase)) return FotoNoSite.Propria;
        try
        {
            var bytes = await http.GetByteArrayAsync(uri, ct);
            return Convert.ToHexString(MD5.HashData(bytes)) == Md5Silhueta ? FotoNoSite.Generica : FotoNoSite.Propria;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return FotoNoSite.Desconhecida;
        }
    }
}
