using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ControleFutebolWeb.Services;

namespace AtualizadorTransfermarkt;

/// <summary>
/// Monta o script para rodar em produção. Só ASCII, para não depender da codificação
/// do terminal, e numa transação única: ou entra tudo, ou não entra nada.
/// </summary>
public static class GeradorSql
{
    /// <summary>Endereço do clube, só com o que cabe num endereço (o slug vem de fora).</summary>
    public static string Url(TransfermarktContratosService.ClubeTM c) =>
        $"{TransfermarktContratosService.Base}{(Regex.IsMatch(c.Slug, "^[a-z0-9-]+$") ? c.Slug : "-")}/startseite/verein/{c.Id}";

    public static string Gerar(IReadOnlyCollection<Mudanca> mudancas, DateTime geradoEm,
        IReadOnlyDictionary<int, TransfermarktContratosService.ClubeTM>? links = null)
    {
        if (mudancas.Count == 0) throw new ArgumentException("Nenhum jogador para atualizar.", nameof(mudancas));

        var sb = new StringBuilder();
        void L(string s = "") => sb.Append(s).Append('\n');

        L($"-- Contratos e dados do Transfermarkt, gerado em {geradoEm:yyyy-MM-dd HH:mm}");
        L($"-- {mudancas.Count} jogadores de {mudancas.Select(m => m.Time.Id).Distinct().Count()} times");
        L("BEGIN;");
        L();
        L("CREATE TEMP TABLE tm_carga (");
        L("    id integer PRIMARY KEY, timeid integer, idtm bigint, contratoate date,");
        L("    noclubedesde date, nascimento date, altura integer, primeiro text, ultimo text, foto text, valor bigint, emprestadopor text, emprestadoporid integer) ON COMMIT DROP;");
        L();
        L("INSERT INTO tm_carga VALUES");
        L(string.Join(",\n", mudancas.Select(m =>
            $"({m.Jogador.Id}, {m.Time.Id}, {m.Tm.Id}, {Data(m.Tm.ContratoAte)}, {Data(m.Tm.NoClubeDesde)}, " +
            $"{Data(m.Tm.Nascimento)}, {m.Tm.Altura?.ToString(CultureInfo.InvariantCulture) ?? "NULL"}, " +
            $"{Texto(m.NomeCompleto?.Primeiro)}, {Texto(m.NomeCompleto?.Ultimo)}, {Texto(m.TrocarFoto ? m.FotoNova : null)}, {Numero(m.Tm.ValorMercado)}, {Texto(m.Tm.EmprestadoPor)}, {Numero(m.Tm.EmprestadoPorId)})")) + ";");
        L();
        L("-- Pulados: mudaram de time ou ganharam outro id depois que o script foi gerado.");
        L("SELECT c.id AS pulado_id, j.nome, c.timeid AS time_no_script, j.timeid AS time_atual");
        L("FROM tm_carga c LEFT JOIN jogadores j ON j.id = c.id");
        L("WHERE j.id IS NULL OR j.timeid <> c.timeid OR (j.idtransfermarkt IS NOT NULL AND j.idtransfermarkt <> c.idtm);");
        L();
        if (links is { Count: > 0 })
        {
            L($"-- Link do Transfermarkt de {links.Count} times que estavam sem.");
            L("UPDATE times t SET linktransfermarket = l.link FROM (VALUES");
            L(string.Join(",\n", links.Select(l => $"({l.Key}, '{Url(l.Value)}')")));
            L(") AS l(id, link) WHERE t.id = l.id AND COALESCE(t.linktransfermarket, '') = '';");
            L();
        }
        L("UPDATE jogadores j SET");
        L("    idtransfermarkt = c.idtm,");
        L("    contratoate = c.contratoate,");
        L("    noclubedesde = c.noclubedesde,");
        L("    valormercado = c.valor,");
        L("    emprestadopor = c.emprestadopor, emprestadoporid = c.emprestadoporid,");
        L("    datanascimento = COALESCE(j.datanascimento, c.nascimento::timestamp),");
        L("    altura = COALESCE(j.altura, c.altura),");
        L($"    primeironome = CASE WHEN {FaltaNome} THEN c.primeiro ELSE j.primeironome END,");
        L($"    ultimonome = CASE WHEN {FaltaNome} THEN c.ultimo ELSE j.ultimonome END,");
        L("    fotourl = COALESCE(c.foto, j.fotourl),");
        L("    contratoatualizadoem = now(),");
        L("    dtalt = CASE WHEN (j.idtransfermarkt, j.contratoate, j.noclubedesde, j.valormercado, j.emprestadopor, j.emprestadoporid) IS DISTINCT FROM (c.idtm, c.contratoate, c.noclubedesde, c.valor, c.emprestadopor, c.emprestadoporid)");
        L("                   OR (j.datanascimento IS NULL AND c.nascimento IS NOT NULL)");
        L("                   OR (j.altura IS NULL AND c.altura IS NOT NULL)");
        L($"                   OR ({FaltaNome})");
        L("                   OR (c.foto IS NOT NULL AND c.foto IS DISTINCT FROM j.fotourl)");
        L("                 THEN now() ELSE j.dtalt END");
        L("FROM tm_carga c");
        L("WHERE j.id = c.id AND j.timeid = c.timeid");
        L("  AND (j.idtransfermarkt IS NULL OR j.idtransfermarkt = c.idtm);");
        L();
        var historicos = mudancas.Where(m => m.Historico != null).ToList();
        if (historicos.Count > 0)
        {
            L($"-- Transferencias de {historicos.Count} jogadores, so de quem foi atualizado acima.");
            L("INSERT INTO jogadorestransferencias (jogadorid, dados, atualizadoem)");
            L("SELECT h.id, h.dados::jsonb, now() FROM (VALUES");
            L(string.Join(",\n", historicos.Select(m => $"({m.Jogador.Id}, {Texto(m.Historico!.ParaJson())})")));
            L(") AS h(id, dados) JOIN tm_carga c ON c.id = h.id");
            L("JOIN jogadores j ON j.id = c.id AND j.timeid = c.timeid AND j.idtransfermarkt = c.idtm");
            L("ON CONFLICT (jogadorid) DO UPDATE SET dados = EXCLUDED.dados, atualizadoem = EXCLUDED.atualizadoem;");
            L();
        }
        L("COMMIT;");
        return sb.ToString();
    }

    /// <summary>
    /// Script que devolve os valores anteriores. Só mexe em quem ainda está como a
    /// atualização deixou: se o jogador mudou de time ou ganhou outro id, fica como está.
    /// </summary>
    public static string GerarDesfazer(Script script, EstadoAnterior antes, DateTime geradoEm)
    {
        var sb = new StringBuilder();
        void L(string s = "") => sb.Append(s).Append('\n');
        var idTm = script.Mudancas.ToDictionary(m => m.Jogador.Id, m => m.Tm.Id);

        L($"-- Desfaz {Path.GetFileName(script.Sql)}, valores de {geradoEm:yyyy-MM-dd HH:mm}");
        L("BEGIN;");
        L("CREATE TEMP TABLE tm_antes (");
        L("    id integer PRIMARY KEY, timeid integer, idtm_novo bigint, idtm bigint, contratoate date, noclubedesde date,");
        L("    nascimento timestamp, altura integer, atualizadoem timestamptz,");
        L("    primeiro text, ultimo text, foto text, valor bigint, emprestadopor text, emprestadoporid integer) ON COMMIT DROP;");
        L("INSERT INTO tm_antes VALUES");
        L(string.Join(",\n", antes.Jogadores.Select(j =>
            $"({j.Id}, {j.TimeId}, {idTm[j.Id]}, {j.IdTransfermarkt?.ToString(CultureInfo.InvariantCulture) ?? "NULL"}, " +
            $"{Data(j.ContratoAte)}, {Data(j.NoClubeDesde)}, {Hora(j.DataNascimento, "")}, " +
            $"{j.Altura?.ToString(CultureInfo.InvariantCulture) ?? "NULL"}, {Hora(j.ContratoAtualizadoEm, "+00")}, " +
            $"{Texto(j.PrimeiroNome)}, {Texto(j.UltimoNome)}, {Texto(j.FotoUrl)}, {Numero(j.ValorMercado)}, {Texto(j.EmprestadoPor)}, {Numero(j.EmprestadoPorId)})")) + ";");
        L();
        var links = script.Links.Where(l => antes.TimesSemLink.Contains(l.Key)).ToList();
        if (links.Count > 0)
        {
            L("UPDATE times t SET linktransfermarket = NULL FROM (VALUES");
            L(string.Join(",\n", links.Select(l => $"({l.Key}, '{Url(l.Value)}')")));
            L(") AS l(id, link) WHERE t.id = l.id AND t.linktransfermarket = l.link;");
            L();
        }
        L("UPDATE jogadores j SET");
        L("    idtransfermarkt = a.idtm, contratoate = a.contratoate, noclubedesde = a.noclubedesde,");
        L("    datanascimento = a.nascimento, altura = a.altura, contratoatualizadoem = a.atualizadoem,");
        L("    primeironome = a.primeiro, ultimonome = a.ultimo, fotourl = a.foto, valormercado = a.valor, emprestadopor = a.emprestadopor, emprestadoporid = a.emprestadoporid, dtalt = now()");
        L("FROM tm_antes a");
        L("WHERE j.id = a.id AND j.timeid = a.timeid AND j.idtransfermarkt = a.idtm_novo;");
        L();
        var historicos = script.Mudancas.Where(m => m.Historico != null).Select(m => m.Jogador.Id).ToList();
        if (historicos.Count > 0)
        {
            L($"DELETE FROM jogadorestransferencias WHERE jogadorid IN ({string.Join(", ", historicos)});");
            if (antes.Historicos.Count > 0)
            {
                L("INSERT INTO jogadorestransferencias (jogadorid, dados, atualizadoem)");
                L("SELECT h.id, h.dados::jsonb, h.em::timestamptz FROM (VALUES");
                L(string.Join(",\n", antes.Historicos.Select(h => $"({h.JogadorId}, {Texto(h.Dados)}, {Hora(h.AtualizadoEm, "+00")})")));
                L(") AS h(id, dados, em) JOIN jogadores j ON j.id = h.id;");
            }
            L();
        }
        L("COMMIT;");
        return sb.ToString();
    }

    private static string Numero(long? n) => n?.ToString(CultureInfo.InvariantCulture) ?? "NULL";

    private const string FaltaNome =
        "c.primeiro IS NOT NULL AND (COALESCE(j.primeironome, '') = '' OR COALESCE(j.ultimonome, '') = '')";

    /// <summary>Texto que vem de fora, entre aspas e só com ASCII ("Abad\u00ED").</summary>
    private static string Texto(string? s)
    {
        if (s == null) return "NULL";
        var sb = new StringBuilder("E'");
        foreach (var c in s)
            sb.Append(c is >= ' ' and <= '~' and not '\'' and not '\\' ? c.ToString() : $"\\u{(int)c:X4}");
        return sb.Append('\'').ToString();
    }

    private static string Hora(DateTime? d, string fuso) =>
        d == null ? "NULL" : $"'{d.Value.ToString("yyyy-MM-dd HH:mm:ss.ffffff", CultureInfo.InvariantCulture)}{fuso}'";

    private static string Data(DateOnly? d) =>
        d == null ? "NULL" : $"'{d.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}'";
}
