using ControleFutebolWeb.Data;
using ControleFutebolWeb.Models;
using Microsoft.EntityFrameworkCore;

namespace AtualizadorTransfermarkt;

public record LigaResumo(int Id, string Nome, string Regiao, string? LogoUrl, int Temporada, int Times, int ComLink, string? CodigoTm = null);

public record TimeResumo(int Id, string Nome, string? Cidade, string? EscudoUrl, int? IdClube,
    int Jogadores, int ComContrato, DateTime? AtualizadoEm)
{
    public bool TemLink => IdClube != null;
    public string? PaginaElenco => IdClube is int id ? ControleFutebolWeb.Services.TransfermarktContratosService.EnderecoElenco(id) : null;

    /// <summary>Atualizado há poucos dias: fica de fora quando se busca a liga inteira.</summary>
    public bool Recente => AtualizadoEm > DateTime.UtcNow - PaginasElenco.Validade;
}

/// <summary>Valores de um jogador antes da atualização.</summary>
public record JogadorAnterior(int Id, int TimeId, long? IdTransfermarkt, DateOnly? ContratoAte, DateOnly? NoClubeDesde,
    DateTime? DataNascimento, int? Altura, DateTime? ContratoAtualizadoEm, string? PrimeiroNome, string? UltimoNome, string? FotoUrl, long? ValorMercado,
    string? EmprestadoPor = null, int? EmprestadoPorId = null, string? PosicaoDetalhada = null);

public record EstadoAnterior(List<JogadorAnterior> Jogadores, HashSet<int> TimesSemLink);

/// <summary>Consultas ao banco do site. Só lê times, jogadores, jogos e competicoes.</summary>
public class Leitor(string conexao)
{
    private FutebolContext Abrir() =>
        new(new DbContextOptionsBuilder<FutebolContext>().UseNpgsql(conexao).Options);

    /// <summary>Competições de clubes com jogos, na temporada mais recente de cada uma.</summary>
    public async Task<List<LigaResumo>> LigasAsync(CancellationToken ct = default)
    {
        await using var db = Abrir();
        var ligas = await db.Competicoes.AsNoTracking()
            .Where(c => !c.EhSelecaoNacional && !c.Nome.StartsWith("TESTE"))
            .Select(c => new { c.Id, c.Nome, c.Regiao, c.LogoUrl, c.IdApi })
            .ToListAsync(ct);

        var participacoes = await db.Jogos.Select(j => new { j.CompeticaoId, j.Temporada, TimeId = j.TimeCasaId })
            .Union(db.Jogos.Select(j => new { j.CompeticaoId, j.Temporada, TimeId = j.TimeVisitanteId }))
            .ToListAsync(ct);
        var clubes = await db.Times.Where(t => !t.EhSelecao)
            .Select(t => new { t.Id, TemLink = t.LinkTransfermarket != null && t.LinkTransfermarket != "" })
            .ToDictionaryAsync(t => t.Id, t => t.TemLink, ct);

        var porLiga = participacoes.Where(p => clubes.ContainsKey(p.TimeId)).ToLookup(p => p.CompeticaoId);
        return ligas.Where(l => porLiga[l.Id].Any()).Select(l =>
            {
                var temporada = porLiga[l.Id].Max(p => p.Temporada);
                var times = porLiga[l.Id].Where(p => p.Temporada == temporada).Select(p => p.TimeId).ToList();
                return new LigaResumo(l.Id, l.Nome, l.Regiao, l.LogoUrl, temporada, times.Count, times.Count(t => clubes[t]), LigasTransfermarkt.CodigoDaLiga(l.IdApi));
            })
            .OrderBy(l => l.Nome, StringComparer.Create(new("pt-BR"), ignoreCase: true))
            .ToList();
    }

    public async Task<List<TimeResumo>> TimesDaLigaAsync(int ligaId, CancellationToken ct = default)
    {
        await using var db = Abrir();
        var ids = await IdsDaLigaAsync(db, ligaId, ct);
        var times = await db.Times.AsNoTracking().Where(t => ids.Contains(t.Id))
            .Select(t => new { t.Id, t.Nome, t.Cidade, t.EscudoUrl, t.LinkTransfermarket }).ToListAsync(ct);
        var elencos = await db.Jogadores.Where(j => ids.Contains(j.TimeId)).GroupBy(j => j.TimeId)
            .Select(g => new
            {
                g.Key, Total = g.Count(), ComContrato = g.Count(j => j.ContratoAte != null),
                Em = g.Max(j => j.ContratoAtualizadoEm)
            }).ToDictionaryAsync(g => g.Key, ct);

        return times.Select(t =>
            {
                var e = elencos.GetValueOrDefault(t.Id);
                return new TimeResumo(t.Id, t.Nome, t.Cidade, t.EscudoUrl,
                    ControleFutebolWeb.Services.TransfermarktContratosService.ExtrairIdClube(t.LinkTransfermarket),
                    e?.Total ?? 0, e?.ComContrato ?? 0, e?.Em);
            })
            .OrderBy(t => t.Nome, StringComparer.Create(new("pt-BR"), ignoreCase: true)).ToList();
    }

    /// <summary>O que a procura de links precisa: id da liga na api-football e os clubes que já têm dono.</summary>
    public async Task<(int? LigaIdApi, List<int> ClubesUsados)> DadosParaLinksAsync(int? ligaId, CancellationToken ct = default)
    {
        await using var db = Abrir();
        var idApi = ligaId == null ? null
            : await db.Competicoes.Where(c => c.Id == ligaId).Select(c => c.IdApi).FirstOrDefaultAsync(ct);
        var links = await db.Times.Where(t => t.LinkTransfermarket != null).Select(t => t.LinkTransfermarket).ToListAsync(ct);
        return (idApi, links.Select(ControleFutebolWeb.Services.TransfermarktContratosService.ExtrairIdClube).OfType<int>().ToList());
    }

    /// <summary>Times do site pelo id do clube no Transfermarkt (o do link).</summary>
    public async Task<ILookup<int, Time>> TimesPorClubeAsync(CancellationToken ct = default)
    {
        await using var db = Abrir();
        var times = await db.Times.AsNoTracking().Where(t => !t.EhSelecao && t.LinkTransfermarket != null && t.LinkTransfermarket != "")
            .Select(t => new Time { Id = t.Id, Nome = t.Nome, EscudoUrl = t.EscudoUrl, LinkTransfermarket = t.LinkTransfermarket }).ToListAsync(ct);
        return times.Select(t => (Clube: ControleFutebolWeb.Services.TransfermarktContratosService.ExtrairIdClube(t.LinkTransfermarket), Time: t))
            .Where(x => x.Clube != null).ToLookup(x => x.Clube!.Value, x => x.Time);
    }

    public async Task<ILookup<long, Jogador>> JogadoresPorIdTmAsync(List<long> ids, CancellationToken ct = default)
    {
        await using var db = Abrir();
        return (await ComTimeAsync(db.Jogadores.Where(j => j.IdTransfermarkt != null && ids.Contains(j.IdTransfermarkt.Value)), ct))
            .ToLookup(j => j.IdTransfermarkt!.Value);
    }

    /// <summary>Jogadores nascidos nesses dias e ainda sem o id do Transfermarkt.</summary>
    public async Task<ILookup<DateOnly, Jogador>> JogadoresSemIdTmAsync(List<DateOnly> nascimentos, CancellationToken ct = default)
    {
        var dias = nascimentos.Select(d => d.ToDateTime(TimeOnly.MinValue)).ToList();
        await using var db = Abrir();
        return (await ComTimeAsync(db.Jogadores.Where(j => j.IdTransfermarkt == null && j.DataNascimento != null && dias.Contains(j.DataNascimento.Value.Date)), ct))
            .ToLookup(j => DateOnly.FromDateTime(j.DataNascimento!.Value));
    }

    private static Task<List<Jogador>> ComTimeAsync(IQueryable<Jogador> jogadores, CancellationToken ct) =>
        jogadores.AsNoTracking().OrderBy(j => j.Id).Select(j => new Jogador
        {
            Id = j.Id, TimeId = j.TimeId, Nome = j.Nome, PrimeiroNome = j.PrimeiroNome, UltimoNome = j.UltimoNome, DataNascimento = j.DataNascimento,
            FotoUrl = j.FotoUrl, IdTransfermarkt = j.IdTransfermarkt, Falecido = j.Falecido, Aposentado = j.Aposentado,
            Time = new Time { Id = j.Time.Id, Nome = j.Time.Nome, EscudoUrl = j.Time.EscudoUrl, EhSelecao = j.Time.EhSelecao, LinkTransfermarket = j.Time.LinkTransfermarket }
        }).ToListAsync(ct);

    /// <summary>Como estão agora os jogadores que o script de transferências vai mudar.</summary>
    public async Task<List<Jogador>> AntesDaTransferenciaAsync(List<int> ids, CancellationToken ct = default)
    {
        await using var db = Abrir();
        return await db.Jogadores.AsNoTracking().Where(j => ids.Contains(j.Id)).OrderBy(j => j.Id).Select(j => new Jogador
        {
            Id = j.Id, TimeId = j.TimeId, IdTransfermarkt = j.IdTransfermarkt, ContratoAte = j.ContratoAte, NoClubeDesde = j.NoClubeDesde,
            ValorMercado = j.ValorMercado, EmprestadoPor = j.EmprestadoPor, EmprestadoPorId = j.EmprestadoPorId,
            ContratoAtualizadoEm = j.ContratoAtualizadoEm, Aposentado = j.Aposentado, AposentadoEm = j.AposentadoEm
        }).ToListAsync(ct);
    }

    private static async Task<List<int>> IdsDaLigaAsync(FutebolContext db, int ligaId, CancellationToken ct)
    {
        var jogos = db.Jogos.Where(j => j.CompeticaoId == ligaId);
        var temporada = await jogos.MaxAsync(j => (int?)j.Temporada, ct);
        jogos = jogos.Where(j => j.Temporada == temporada);
        return await jogos.Select(j => j.TimeCasaId).Union(jogos.Select(j => j.TimeVisitanteId))
            .Where(id => db.Times.Any(t => t.Id == id && !t.EhSelecao)).ToListAsync(ct);
    }

    /// <summary>
    /// O programa e o site andam juntos: sem o deploy que cria os campos, todas as
    /// buscas falhariam com um erro do banco. Devolve o que fazer.
    /// </summary>
    public async Task<string?> OQueFaltaNoBancoAsync(CancellationToken ct = default)
    {
        await using var db = Abrir();
        var temCampos = await db.Database.SqlQueryRaw<bool>("""
            SELECT EXISTS (SELECT 1 FROM pg_attribute WHERE attrelid = to_regclass('jogadores')
                           AND attname = 'posicaodetalhada' AND NOT attisdropped) AS "Value"
            """).SingleAsync(ct);
        return temCampos ? null : "O site ainda não tem todos os campos que este programa grava. Faça o deploy dele e abra o programa de novo.";
    }

    /// <summary>Como estão agora os jogadores e times que o script vai mudar.</summary>
    public async Task<EstadoAnterior> EstadoAtualAsync(Script script, CancellationToken ct = default)
    {
        var jogadores = script.Mudancas.Select(m => m.Jogador.Id).ToList();
        var times = script.Links.Keys.ToList();
        await using var db = Abrir();
        return new EstadoAnterior(
            await db.Jogadores.AsNoTracking().Where(j => jogadores.Contains(j.Id)).OrderBy(j => j.Id)
                .Select(j => new JogadorAnterior(j.Id, j.TimeId, j.IdTransfermarkt, j.ContratoAte, j.NoClubeDesde,
                    j.DataNascimento, j.Altura, j.ContratoAtualizadoEm, j.PrimeiroNome, j.UltimoNome, j.FotoUrl, j.ValorMercado, j.EmprestadoPor, j.EmprestadoPorId, j.PosicaoDetalhada)).ToListAsync(ct),
            (await db.Times.Where(t => times.Contains(t.Id) && (t.LinkTransfermarket == null || t.LinkTransfermarket == ""))
                .Select(t => t.Id).ToListAsync(ct)).ToHashSet());
    }

    /// <summary>Times com o elenco atual do nosso cadastro, só com os campos usados na comparação.</summary>
    public async Task<List<(Time Time, List<Jogador> Elenco)>> ElencosAsync(IReadOnlyCollection<int> ids, CancellationToken ct = default)
    {
        await using var db = Abrir();
        var times = await db.Times.AsNoTracking().Where(t => !t.EhSelecao && ids.Contains(t.Id)).OrderBy(t => t.Nome)
            .Select(t => new Time { Id = t.Id, Nome = t.Nome, EscudoUrl = t.EscudoUrl, LinkTransfermarket = t.LinkTransfermarket })
            .ToListAsync(ct);
        var jogadores = (await db.Jogadores.AsNoTracking().Where(j => ids.Contains(j.TimeId))
                .Select(j => new Jogador
                {
                    Id = j.Id, TimeId = j.TimeId, Nome = j.Nome, PrimeiroNome = j.PrimeiroNome, UltimoNome = j.UltimoNome,
                    DataNascimento = j.DataNascimento, Altura = j.Altura, FotoUrl = j.FotoUrl, IdTransfermarkt = j.IdTransfermarkt,
                    ContratoAte = j.ContratoAte, NoClubeDesde = j.NoClubeDesde, ValorMercado = j.ValorMercado,
                    EmprestadoPor = j.EmprestadoPor, EmprestadoPorId = j.EmprestadoPorId, PosicaoDetalhada = j.PosicaoDetalhada
                }).ToListAsync(ct))
            .ToLookup(j => j.TimeId);
        return times.Select(t => (t, jogadores[t.Id].ToList())).ToList();
    }
}
