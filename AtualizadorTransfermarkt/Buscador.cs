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

    /// <summary>De quando é a página usada, se ela já estava guardada.</summary>
    public DateTime? PaginaDe { get; init; }

    public static ResultadoTime ComFalha(Time t, string motivo) => new(t, motivo, [], [], []);
}

/// <param name="usarGuardadas">Falso para baixar de novo mesmo quem tem página guardada.</param>
public class Buscador(HttpClient http, PaginasElenco paginas, bool usarGuardadas = true, TimeSpan? intervalo = null)
{
    // Devagar de propósito: o volume de consultas já fez o site pedir verificação humana.
    public static readonly TimeSpan IntervaloPadrao = TimeSpan.FromSeconds(10);

    private readonly TransfermarktContratosService _tm =
        new(http, NullLogger<TransfermarktContratosService>.Instance) { Intervalo = intervalo ?? IntervaloPadrao };

    private readonly Dictionary<int, ClubeTM> _daLiga = [];

    /// <summary>
    /// Prepara a procura dos links que faltam: numa consulta só, traz os clubes da liga e
    /// pareia pelo nome. Clube que já é de outro time do site não é candidato.
    /// </summary>
    public async Task PrepararLinksAsync(int? ligaIdApi, IEnumerable<Time> times, IEnumerable<int> clubesUsados, CancellationToken ct = default)
    {
        var deOutros = clubesUsados.ToHashSet();
        var semLink = new List<Time>();
        foreach (var t in times.Where(t => ExtrairIdClube(t.LinkTransfermarket) == null))
        {
            // Reconhecido pela página salva: não precisa da consulta à página da liga.
            if (paginas.Reconhecido(t.Id) is { } clube && deOutros.Add(clube.Id)) _daLiga[t.Id] = clube;
            else semLink.Add(t);
        }
        if (semLink.Count == 0 || LigasTransfermarkt.Pagina(ligaIdApi) is not { } pagina) return;

        var clubes = await _tm.BuscarClubesDaCompeticaoAsync(pagina, ct);
        Recusado = _tm.Recusado;
        foreach (var (timeId, clube) in LigasTransfermarkt.Parear(semLink, clubes.Where(c => !deOutros.Contains(c.Id)).ToList()))
            _daLiga[timeId] = clube;
    }

    /// <summary>O Transfermarkt recusou a última consulta; os times seguintes não são consultados.</summary>
    public bool Recusado { get; private set; }

    public async Task<ResultadoTime> BuscarAsync(Time time, List<Jogador> elenco, CancellationToken ct = default)
    {
        if (ExtrairIdClube(time.LinkTransfermarket) is not int idClube)
            return await ProcurarClubeAsync(time, elenco, ct);

        var (plantel, em, falha) = await ElencoAsync(idClube, ct);
        return plantel == null ? ResultadoTime.ComFalha(time, falha!) : Comparar(time, elenco, plantel) with { PaginaDe = em };
    }

    /// <summary>Elenco da página guardada ou, sem ela, do site. Depois de uma recusa, só das guardadas.</summary>
    public async Task<(List<JogadorTM>? Plantel, DateTime? Em, string? Falha)> ElencoAsync(int idClube, CancellationToken ct, bool baixarDeNovo = false)
    {
        if (usarGuardadas && !baixarDeNovo && await paginas.LerAsync(idClube, ct) is { } guardada && LerElenco(guardada.Html) is { Count: > 0 } lido)
            return (lido, guardada.Em, null);
        if (Recusado) return (null, null, NaoConsultado);

        var html = await _tm.BaixarPaginaElencoAsync(idClube, ct);
        Recusado = _tm.Recusado;
        if (html == null) return (null, null, _tm.UltimaFalha ?? "o site não respondeu");

        var plantel = LerElenco(html);
        if (plantel.Count == 0) return (null, null, DescreverPaginaSemElenco(html));
        await paginas.GuardarAsync(idClube, html);
        return (plantel, null, null);
    }

    public async Task<(string? Html, string? Falha)> BaixarTransferenciasAsync(string codigoLiga, CancellationToken ct)
    {
        var html = await _tm.BaixarPaginaTransferenciasAsync(codigoLiga, ct);
        Recusado = _tm.Recusado;
        return (html, html == null ? _tm.UltimaFalha ?? "o site não respondeu" : null);
    }

    private const string NaoConsultado = "não consultado, porque o Transfermarkt recusou a consulta anterior";

    private async Task<ResultadoTime> ProcurarClubeAsync(Time time, List<Jogador> elenco, CancellationToken ct)
    {
        // Sem nascimentos no cadastro não há como confirmar o clube: nem consulta.
        if (elenco.Count(j => j.DataNascimento != null || j.IdTransfermarkt != null) < MinimoParaConfirmar)
            return ResultadoTime.ComFalha(time, "sem link, e o elenco do site tem poucas datas de nascimento para confirmar o clube");

        // Só o clube da página salva ou os da página da liga: a busca por nome fica fora, porque o
        // robots.txt do Transfermarkt não permite.
        if (_daLiga.GetValueOrDefault(time.Id) is not { } clube)
            return ResultadoTime.ComFalha(time, Recusado ? NaoConsultado : "sem link, e o clube não foi achado na página da liga; cadastre o link no site");

        var (plantel, em, falha) = await ElencoAsync(clube.Id, ct);
        if (plantel == null) return ResultadoTime.ComFalha(time, falha!);

        var r = Comparar(time, elenco, plantel);
        if (!ConfirmaClube(r))
            return ResultadoTime.ComFalha(time, $"sem link, e o elenco de {clube.Nome} não confirmou que é o mesmo clube; cadastre o link no site");
        return r with { LinkNovo = clube, PaginaDe = em };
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
