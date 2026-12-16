using ControleFutebolWeb.Models;
using ControleFutebolWeb.Services;
using Microsoft.Extensions.Logging.Abstractions;
using static ControleFutebolWeb.Services.TransfermarktContratosService;

namespace AtualizadorTransfermarkt;

/// <summary>O que saiu da busca de um time. Com Falha, as listas vêm vazias.</summary>
public record ResultadoTime(Time Time, string? Falha, List<Mudanca> Casados, List<JogadorTM> SoNoTransfermarkt, List<Jogador> SoNoSite)
{
    /// <summary>Clube achado pelo programa para um time sem link; vai para o script.</summary>
    public ClubeTM? LinkNovo { get; init; }

    /// <summary>Históricos de transferências pedidos que não vieram.</summary>
    public int HistoricosFaltando { get; init; }

    public static ResultadoTime ComFalha(Time t, string motivo) => new(t, motivo, [], [], []);
}

public class Buscador(HttpClient http)
{
    private readonly TransfermarktContratosService _tm = new(http, NullLogger<TransfermarktContratosService>.Instance);

    // Quantos clubes da busca por nome chegam a ter o elenco baixado para conferir.
    private const int CandidatosPorNome = 2;

    private Dictionary<int, ClubeTM> _daLiga = [];
    private HashSet<int> _clubesUsados = [];

    /// <summary>
    /// Prepara a procura dos links que faltam: numa consulta só, traz os clubes da liga e
    /// pareia pelo nome. Clube que já é de outro time do site não é candidato.
    /// </summary>
    public async Task PrepararLinksAsync(int? ligaIdApi, IEnumerable<Time> times, IEnumerable<int> clubesUsados, CancellationToken ct = default)
    {
        _clubesUsados = clubesUsados.ToHashSet();
        var semLink = times.Where(t => ExtrairIdClube(t.LinkTransfermarket) == null).ToList();
        if (semLink.Count == 0 || LigasTransfermarkt.Pagina(ligaIdApi) is not { } pagina) return;

        var clubes = await _tm.BuscarClubesDaCompeticaoAsync(pagina, ct);
        Recusado = _tm.Recusado;
        _daLiga = LigasTransfermarkt.Parear(semLink, clubes.Where(c => !_clubesUsados.Contains(c.Id)).ToList());
    }

    /// <summary>O Transfermarkt recusou a última consulta; os times seguintes não são consultados.</summary>
    public bool Recusado { get; private set; }

    public async Task<ResultadoTime> BuscarAsync(Time time, List<Jogador> elenco, CancellationToken ct = default)
    {
        if (Recusado)
            return ResultadoTime.ComFalha(time, "não consultado, porque o Transfermarkt recusou a consulta anterior");
        if (ExtrairIdClube(time.LinkTransfermarket) is not int idClube)
            return await ProcurarClubeAsync(time, elenco, ct);

        var plantel = await _tm.BuscarElencoAsync(idClube, ct);
        Recusado = _tm.Recusado;
        return plantel is { Count: > 0 }
            ? Comparar(time, elenco, plantel)
            : ResultadoTime.ComFalha(time, _tm.UltimaFalha ?? "elenco vazio");
    }

    /// <summary>
    /// Traz o histórico de transferências de quem precisa, uma consulta por jogador. Se o
    /// Transfermarkt recusar, ou a busca for parada, devolve com o que já veio.
    /// </summary>
    public async Task<ResultadoTime> ComHistoricoAsync(ResultadoTime r, Func<Mudanca, bool> precisa,
        Action<int, int> andamento, CancellationToken ct = default)
    {
        var fila = r.Casados.Where(m => m.PossivelDuplicado == null && precisa(m)).ToList();
        var lidos = new Dictionary<int, HistoricoTransferencias>();
        for (var i = 0; i < fila.Count && !Recusado && !ct.IsCancellationRequested; i++)
        {
            andamento(i + 1, fila.Count);
            try
            {
                if (await _tm.BuscarTransferenciasAsync(fila[i].Tm.Id, ct) is { } h) lidos[fila[i].Jogador.Id] = h;
                Recusado = _tm.Recusado;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
        }
        return r with
        {
            Casados = [.. r.Casados.Select(m => lidos.TryGetValue(m.Jogador.Id, out var h) ? m with { Historico = h } : m)],
            HistoricosFaltando = fila.Count - lidos.Count
        };
    }

    private async Task<ResultadoTime> ProcurarClubeAsync(Time time, List<Jogador> elenco, CancellationToken ct)
    {
        // Sem nascimentos no cadastro não há como confirmar o clube: nem consulta.
        if (elenco.Count(j => j.DataNascimento != null || j.IdTransfermarkt != null) < MinimoParaConfirmar)
            return ResultadoTime.ComFalha(time, "sem link, e o elenco do site tem poucas datas de nascimento para confirmar o clube");

        var testados = new HashSet<int>();
        if (_daLiga.GetValueOrDefault(time.Id) is { } daLiga && await TestarAsync(daLiga) is { } achado) return achado;

        if (!Recusado)
        {
            var porNome = await _tm.BuscarClubesAsync(time.Nome, ct);
            Recusado = _tm.Recusado;
            foreach (var clube in porNome.Where(c => !_clubesUsados.Contains(c.Id) && !testados.Contains(c.Id))
                         .OrderByDescending(c => TimeNomeMatcher.SaoMesmoTime(time.Nome, c.Nome)).Take(CandidatosPorNome))
                if (!Recusado && await TestarAsync(clube) is { } r) return r;
        }

        return ResultadoTime.ComFalha(time, Recusado
            ? _tm.UltimaFalha ?? "o Transfermarkt recusou a consulta"
            : "clube não encontrado no Transfermarkt; cadastre o link no site");

        async Task<ResultadoTime?> TestarAsync(ClubeTM clube)
        {
            testados.Add(clube.Id);
            var plantel = await _tm.BuscarElencoAsync(clube.Id, ct);
            Recusado = _tm.Recusado;
            if (plantel is not { Count: > 0 }) return null;

            var r = Comparar(time, elenco, plantel);
            if (!ConfirmaClube(r)) return null;
            _clubesUsados.Add(clube.Id);
            return r with { LinkNovo = clube };
        }
    }

    private const int MinimoParaConfirmar = 3;

    /// <summary>Nome de clube e apelido de jogador se repetem; data de nascimento, não.</summary>
    public static bool ConfirmaClube(ResultadoTime r) =>
        r.Falha == null && r.Casados.Count(m => m.CasadoPor != "nome") >= MinimoParaConfirmar;

    public static ResultadoTime Comparar(Time time, List<Jogador> elenco, List<JogadorTM> plantel)
    {
        var pares = Casar(elenco, plantel);

        // Link trocado casaria quase ninguém: melhor não mexer no time.
        if (pares.Count < Math.Max(3, plantel.Count / 4))
            return ResultadoTime.ComFalha(time, $"só {pares.Count} de {plantel.Count} jogadores casaram; confira se o link é do clube certo");

        var soNoSite = elenco.Where(j => pares.All(p => p.Jogador != j)).ToList();
        var casados = pares.Select(p =>
        {
            var m = new Mudanca(time, p.Jogador, p.Tm);
            return m.CasadoPor != "nome" ? m : m with
            {
                PossivelDuplicado = soNoSite.FirstOrDefault(j => MesmoNome(j, p.Tm.Nome) || MesmoNome(j, p.Jogador.Nome))
            };
        }).ToList();

        return new ResultadoTime(time, null, casados,
            plantel.Where(t => pares.All(p => p.Tm.Id != t.Id)).ToList(), soNoSite);
    }
}
