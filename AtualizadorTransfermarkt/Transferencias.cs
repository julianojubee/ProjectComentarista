using ControleFutebolWeb.Models;
using ControleFutebolWeb.Services;
using static ControleFutebolWeb.Services.TransfermarktContratosService;

namespace AtualizadorTransfermarkt;

public enum SituacaoTransferencia
{
    /// <summary>O elenco do clube novo já tem o jogador.</summary>
    Confirmada,

    /// <summary>A página diz que foi, mas nenhum elenco confirma: só entra no script se a pessoa marcar.</summary>
    Conferir,

    /// <summary>Sem clube, parou de jogar ou destino desconhecido: o site exige um time, então nada muda.</summary>
    SemClube,

    /// <summary>O clube de destino não está ligado a nenhum time do site.</summary>
    ClubeSemLigacao,

    /// <summary>Não está no site, ou não deu para saber qual cadastro é.</summary>
    JogadorNaoEncontrado,

    /// <summary>Foi e voltou, e os elencos não dizem onde ficou.</summary>
    Indefinida,

    JaNoClube
}

/// <summary>O que se conclui dos movimentos de um jogador.</summary>
public record MudancaDeTime(long IdTm, string NomeTm, SituacaoTransferencia Situacao, IReadOnlyList<MovimentoTM> Movimentos)
{
    public Jogador? Jogador { get; init; }
    public Time? De { get; init; }
    public Time? Para { get; init; }
    public string? Destino { get; init; }

    /// <summary>Linha do jogador no elenco do clube novo, com o contrato. Só nas confirmadas.</summary>
    public JogadorTM? NoElenco { get; init; }
    public bool PorNascimento { get; init; }
    public string? Observacao { get; init; }

    public bool PodeEntrar => Situacao is SituacaoTransferencia.Confirmada or SituacaoTransferencia.Conferir;
}

public record ElencoTM(List<JogadorTM> Jogadores, DateTime Em);

/// <summary>Cruza os movimentos da página com os elencos e com o cadastro do site.</summary>
public static class Cruzamento
{
    /// <summary>Movimentos que já valem: o fim de empréstimo marcado para depois de hoje fica de fora.</summary>
    public static ILookup<long, MovimentoTM> JaValendo(IEnumerable<MovimentoTM> movimentos, DateOnly hoje) =>
        movimentos.Where(m => m.Em == null || m.Em <= hoje).ToLookup(m => m.IdJogador);

    /// <summary>
    /// Onde o jogador pode ter terminado. Um só: o clube em que entrou e do qual não saiu.
    /// Vários: foi e voltou, e a página não traz as datas para pôr em ordem.
    /// </summary>
    public static List<PontaTM> Destinos(IEnumerable<MovimentoTM> movimentos)
    {
        var lista = movimentos.ToList();
        var entrou = lista.Select(m => m.Para).DistinctBy(p => p.Id).ToList();
        var ficou = entrou.Where(p => lista.All(m => m.De.Id != p.Id)).ToList();
        return ficou.Count == 1 ? ficou : entrou;
    }

    /// <summary>A página guardada do elenco pode ser de antes da mudança.</summary>
    public static bool ElencoVelho(ElencoTM elenco, int clube, long idTm, IReadOnlyCollection<MovimentoTM> movimentos, DateOnly hoje)
    {
        var em = DateOnly.FromDateTime(elenco.Em);
        if (em >= hoje) return false;
        return movimentos.Any(m => m.Em >= em) ||
               Destinos(movimentos).Any(d => d.Id == clube) && elenco.Jogadores.All(j => j.Id != idTm);
    }

    /// <param name="elencos">Elencos disponíveis, pelo id do clube no Transfermarkt.</param>
    /// <param name="ligados">Times do site, pelo id do clube no Transfermarkt.</param>
    /// <param name="porId">Cadastros do site que já têm o id do Transfermarkt.</param>
    /// <param name="semId">Cadastros sem esse id, para achar pela data de nascimento.</param>
    public static MudancaDeTime Concluir(long idTm, IReadOnlyList<MovimentoTM> movimentos, IReadOnlyDictionary<int, ElencoTM> elencos,
        ILookup<int, Time> ligados, ILookup<long, Jogador> porId, ILookup<DateOnly, Jogador> semId)
    {
        var destinos = Destinos(movimentos);
        var t = new MudancaDeTime(idTm, movimentos[0].Jogador, SituacaoTransferencia.Indefinida, movimentos);

        var clubes = movimentos.SelectMany(m => new[] { m.De.Id, m.Para.Id }).OfType<int>().Distinct();
        var presente = clubes.Where(c => elencos.TryGetValue(c, out var e) && e.Jogadores.Any(j => j.Id == idTm)).ToList();
        var nosElencos = presente.Select(c => elencos[c].Jogadores.First(j => j.Id == idTm)).ToList();

        // Quem é no site.
        var cadastros = porId[idTm].ToList();
        var porNascimento = false;
        if (cadastros.Count == 0 && nosElencos.Count > 0 && nosElencos[0].Nascimento is DateOnly nasc)
        {
            cadastros = [.. semId[nasc].Where(j => MesmoNome(j, nosElencos[0].Nome))];
            porNascimento = true;
        }
        if (cadastros.Count != 1)
            return t with
            {
                Situacao = SituacaoTransferencia.JogadorNaoEncontrado, Destino = Nomes(destinos),
                Observacao = cadastros.Count == 0 ? null : $"mais de um cadastro no site: {string.Join(", ", cadastros.Select(j => $"{j.Nome} ({j.Id})"))}"
            };
        t = t with { Jogador = cadastros[0], De = cadastros[0].Time, PorNascimento = porNascimento };
        if (t.De?.EhSelecao == true)
            return t with { Destino = Nomes(destinos), Observacao = $"no site o time dele é a seleção ({t.De.Nome}); acerte o clube no cadastro" };

        // Onde ele está.
        PontaTM destino;
        JogadorTM? noElenco = null;
        string? obs = null;
        if (presente.Count == 1 && destinos.FirstOrDefault(d => d.Id == presente[0]) is { } achado)
            (destino, noElenco) = (achado, nosElencos[0]);
        else if (destinos.Count == 1)
        {
            destino = destinos[0];
            if (presente.Count > 0) obs = $"ainda aparece no elenco de {string.Join(" e ", presente.Select(c => Nome(movimentos, c)))}";
        }
        else
        {
            // Os elencos eliminam os clubes em que ele não está.
            var restam = presente.Count > 0 ? [] : destinos.Where(d => d.Id is not int c || !elencos.ContainsKey(c)).ToList();
            if (restam.Count != 1) return t with { Destino = Nomes(destinos), Observacao = "foi e voltou, e os elencos não dizem onde ficou" };
            destino = restam[0];
            obs = "foi e voltou; não está no elenco dos outros clubes";
        }

        t = t with { Destino = destino.Nome, Observacao = obs };
        if (destino.SemClube) return t with { Situacao = SituacaoTransferencia.SemClube };

        var times = ligados[destino.Id!.Value].ToList();
        if (times.Any(x => x.Id == t.Jogador.TimeId)) return t with { Situacao = SituacaoTransferencia.JaNoClube };
        // Sem link, o nome basta para ver que ele já está lá, mas não para mudar alguém de time.
        if (times.Count == 0 && t.De != null && TimeNomeMatcher.SaoMesmoTime(t.De.Nome, destino.Nome))
            return t with { Situacao = SituacaoTransferencia.JaNoClube };
        if (times.Count != 1)
            return t with
            {
                Situacao = SituacaoTransferencia.ClubeSemLigacao,
                Observacao = times.Count == 0 ? obs : $"mais de um time do site com o link desse clube: {string.Join(", ", times.Select(x => $"{x.Nome} ({x.Id})"))}"
            };

        t = t with { Para = times[0], NoElenco = noElenco };
        if (noElenco != null) return t with { Situacao = SituacaoTransferencia.Confirmada };

        // O site pode estar mais adiantado que a página: a importação de um jogo já o levou adiante.
        var idAtual = ExtrairIdClube(t.De?.LinkTransfermarket);
        if (obs == null && movimentos.All(m => m.De.Id != idAtual))
            obs = $"no site ele está em {t.De?.Nome}, que não aparece nestes movimentos";
        return t with { Situacao = SituacaoTransferencia.Conferir, Observacao = obs ?? "o elenco do clube novo não foi consultado ou ainda não tem o jogador" };
    }

    private static string Nomes(IEnumerable<PontaTM> pontas) => string.Join(" ou ", pontas.Select(p => p.Nome));
    private static string Nome(IEnumerable<MovimentoTM> ms, int clube) =>
        ms.SelectMany(m => new[] { m.De, m.Para }).First(p => p.Id == clube).Nome;
}

/// <summary>Resultado da busca de transferências de uma liga.</summary>
public record ResultadoTransferencias(List<MudancaDeTime> Lista, int Futuras, DateTime? PaginaDe, string? Falha, int ElencosQueFaltaram);

public class BuscadorTransferencias(Leitor leitor, Buscador buscador, PaginasElenco elencos, PaginaTransferencias paginas)
{
    /// <param name="andamento">Recebe quantos elencos já foram vistos, de quantos, e qual é o da vez.</param>
    public async Task<ResultadoTransferencias> BuscarAsync(string codigo, bool novo, Action<int, int, string?> andamento, CancellationToken ct = default)
    {
        andamento(0, 0, "página de transferências");
        var guardada = novo ? null : await paginas.LerAsync(codigo, ct);
        if (guardada == null)
        {
            var (html, falha) = await buscador.BaixarTransferenciasAsync(codigo, ct);
            if (html == null) return new([], 0, null, falha, 0);
            if (PaginaTransferencias.Ler(html).Movimentos.Count == 0) return new([], 0, null, DescreverPaginaSemElenco(html), 0);
            await paginas.GuardarAsync(codigo, html);
            guardada = (html, DateTime.Now);
        }

        var hoje = DateOnly.FromDateTime(DateTime.Now);
        var (daLiga, movimentos) = PaginaTransferencias.Ler(guardada.Value.Html);
        var porJogador = Cruzamento.JaValendo(movimentos, hoje);
        var ligados = await leitor.TimesPorClubeAsync(ct);
        var porId = await leitor.JogadoresPorIdTmAsync(porJogador.Select(g => g.Key).ToList(), ct);

        // Elenco só dos clubes da liga que decidem algum caso: quem já está no clube certo não precisa.
        var vistos = new Dictionary<int, ElencoTM>();
        var porClube = porJogador.Where(g => !Resolvido(g)).SelectMany(g => Cruzamento.Destinos(g).Select(d => (d.Id, Jogador: g.Key)))
            .Where(x => x.Id is int c && daLiga.ContainsKey(c)).ToLookup(x => x.Id!.Value, x => x.Jogador);
        var (feitos, faltaram) = (0, 0);
        foreach (var clube in porClube)
        {
            ct.ThrowIfCancellationRequested();
            andamento(feitos++, porClube.Count, daLiga[clube.Key]);
            var (plantel, em, _) = await buscador.ElencoAsync(clube.Key, ct);
            if (plantel != null && em is DateTime quando &&
                clube.Any(j => Cruzamento.ElencoVelho(new(plantel, quando), clube.Key, j, porJogador[j].ToList(), hoje)))
            {
                var (atual, _, _) = await buscador.ElencoAsync(clube.Key, ct, baixarDeNovo: true);
                if (atual != null) (plantel, em) = (atual, null);
                else { faltaram++; continue; }   // velho demais para confirmar alguém
            }
            if (plantel == null) faltaram++;
            else vistos[clube.Key] = new(plantel, em ?? DateTime.Now);
        }

        // Clubes de fora da liga: só se o elenco já estiver guardado, para não multiplicar as consultas.
        foreach (var c in porJogador.SelectMany(g => g).SelectMany(m => new[] { m.De, m.Para }).Where(p => !p.SemClube).Select(p => p.Id!.Value).Distinct())
        {
            if (vistos.ContainsKey(c) || await elencos.LerAsync(c, ct) is not { } pagina) continue;
            var e = new ElencoTM(LerElenco(pagina.Html), pagina.Em);
            var envolvidos = porJogador.Where(g => g.Any(m => m.De.Id == c || m.Para.Id == c));
            if (e.Jogadores.Count > 0 && !envolvidos.Any(g => Cruzamento.ElencoVelho(e, c, g.Key, g.ToList(), hoje))) vistos[c] = e;
        }
        andamento(porClube.Count, porClube.Count, null);

        var semCadastro = porJogador.Where(g => !porId[g.Key].Any()).Select(g => g.Key).ToHashSet();
        var nascimentos = vistos.Values.SelectMany(e => e.Jogadores).Where(j => semCadastro.Contains(j.Id)).Select(j => j.Nascimento).OfType<DateOnly>().Distinct().ToList();
        var semId = await leitor.JogadoresSemIdTmAsync(nascimentos, ct);

        var lista = porJogador.Select(g => Cruzamento.Concluir(g.Key, g.ToList(), vistos, ligados, porId, semId))
            .Where(t => t.Jogador?.Falecido != true)
            .OrderBy(t => t.Para?.Nome ?? t.Destino).ThenBy(t => t.NomeTm).ToList();

        // O mesmo cadastro achado para dois jogadores de lá: pelo menos um está errado.
        var repetidos = lista.Where(t => t.PodeEntrar).GroupBy(t => t.Jogador!.Id).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        lista = [.. lista.Select(t => t.PodeEntrar && repetidos.Contains(t.Jogador!.Id)
            ? t with { Situacao = SituacaoTransferencia.JogadorNaoEncontrado, Observacao = "o mesmo cadastro do site serviu para dois jogadores" } : t)];

        return new(lista, movimentos.Count(m => m.Em > hoje), guardada.Value.Em, null, faltaram);

        bool Resolvido(IGrouping<long, MovimentoTM> g)
        {
            var destinos = Cruzamento.Destinos(g);
            return destinos.Count == 1 && destinos[0].Id is int c && porId[g.Key].Any(j => ligados[c].Any(t => t.Id == j.TimeId));
        }
    }
}
