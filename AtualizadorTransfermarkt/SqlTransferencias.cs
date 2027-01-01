using System.Text;
using ControleFutebolWeb.Models;
using static AtualizadorTransfermarkt.GeradorSql;

namespace AtualizadorTransfermarkt;

/// <summary>
/// Script que leva os jogadores ao clube novo e registra na Janela de Transferências, como a
/// importação de jogos faria na estreia. Numa transação única e só com ASCII.
/// </summary>
public static class SqlTransferencias
{
    // "No time desde" de quem volta de empréstimo costuma ser o da primeira chegada.
    private const int DiasDaJanela = 200;

    // O jogador já é desse time, ou é outra pessoa com o mesmo id: não mexe.
    private const string Vale = "j.id = c.id AND j.timeid = c.origem AND NOT j.falecido AND (j.idtransfermarkt IS NULL OR j.idtransfermarkt = c.idtm)";

    public static string Gerar(IReadOnlyCollection<MudancaDeTime> lista, DateTime geradoEm)
    {
        if (lista.Count == 0) throw new ArgumentException("Nenhuma transferência para gravar.", nameof(lista));
        var hoje = DateOnly.FromDateTime(geradoEm);
        var sb = new StringBuilder();
        void L(string s = "") => sb.Append(s).Append('\n');

        L($"-- Transferencias do Transfermarkt, gerado em {geradoEm:yyyy-MM-dd HH:mm}");
        L($"-- {lista.Count} jogadores");
        L("BEGIN;");
        L();
        L("CREATE TEMP TABLE tm_transf (");
        L("    id integer PRIMARY KEY, origem integer, destino integer, idtm bigint, dia date, desde date, contratoate date,");
        L("    noclubedesde date, valor bigint, emprestadopor text, emprestadoporid integer) ON COMMIT DROP;");
        L();
        L("INSERT INTO tm_transf VALUES");
        L(string.Join(",\n", lista.Select(t =>
        {
            var e = t.NoElenco;
            var desde = e?.NoClubeDesde is DateOnly d && d <= hoje && d >= hoje.AddDays(-DiasDaJanela) ? d : hoje;
            return $"({t.Jogador!.Id}, {t.Jogador.TimeId}, {t.Para!.Id}, {t.IdTm}, {Data(hoje)}, {Data(desde)}, {Data(e?.ContratoAte)}, " +
                   $"{Data(e?.NoClubeDesde)}, {Numero(e?.ValorMercado)}, {Texto(e?.EmprestadoPor)}, {Numero(e?.EmprestadoPorId)})";
        })) + ";");
        L();
        L("-- Trava os jogadores, para uma importacao de jogo nao mudar o time no meio.");
        L("SELECT count(*) AS conferidos FROM (SELECT j.id FROM jogadores j JOIN tm_transf c ON c.id = j.id ORDER BY j.id FOR UPDATE OF j) x;");
        L();
        L("-- Pulados: mudaram de time ou ganharam outro id depois que o script foi gerado.");
        L("SELECT c.id AS pulado_id, j.nome, c.origem AS time_no_script, j.timeid AS time_atual");
        L($"FROM tm_transf c LEFT JOIN jogadores j ON j.id = c.id WHERE NOT EXISTS (SELECT 1 FROM jogadores j WHERE {Vale});");
        L();
        L("-- A data e a da chegada, menos se ele jogou depois dela: a importacao de jogos ignora os");
        L("-- jogos anteriores a ultima transferencia, e uma data antiga o devolveria ao time de antes.");
        L("INSERT INTO transferencias (jogadorid, timeorigemid, timedestinoid, jogoid, data, usuarioid)");
        L("SELECT c.id, c.origem, c.destino, NULL,");
        L("    (CASE WHEN EXISTS (SELECT 1 FROM escalacoes e JOIN jogos g ON g.id = e.jogoid WHERE e.jogadorid = c.id AND g.data >= c.desde::timestamp AT TIME ZONE 'UTC')");
        L("          THEN c.dia ELSE c.desde END)::timestamp AT TIME ZONE 'UTC', NULL");
        L($"FROM tm_transf c JOIN jogadores j ON {Vale};");
        L();
        L("-- Sem contratoatualizadoem: o time novo inteiro passaria por atualizado, e a busca de contratos o pularia.");
        L("UPDATE jogadores j SET");
        L("    timeid = c.destino, idtransfermarkt = c.idtm, contratoate = c.contratoate, noclubedesde = c.noclubedesde,");
        L("    valormercado = COALESCE(c.valor, j.valormercado), emprestadopor = c.emprestadopor, emprestadoporid = c.emprestadoporid,");
        L("    contratoatualizadoem = NULL, aposentado = false, aposentadoem = NULL, dtalt = now()");
        L($"FROM tm_transf c WHERE {Vale};");
        L();
        L("COMMIT;");
        return sb.ToString();
    }

    /// <summary>Devolve time e contrato de quem ainda está onde o script deixou, e tira o registro da Janela.</summary>
    public static string GerarDesfazer(ScriptTransferencias script, IReadOnlyCollection<Jogador> antes, DateTime geradoEm)
    {
        var sb = new StringBuilder();
        void L(string s = "") => sb.Append(s).Append('\n');
        var novos = script.Lista.ToDictionary(t => t.Jogador!.Id);
        // Quem já tinha mudado quando o script rodou foi pulado por ele: não há o que desfazer.
        var linhas = antes.Where(j => j.TimeId == novos[j.Id].Jogador!.TimeId).ToList();

        L($"-- Desfaz {Path.GetFileName(script.Sql)}, valores de {geradoEm:yyyy-MM-dd HH:mm}");
        if (linhas.Count == 0) { L("-- Nenhum jogador estava no time de origem: nada a desfazer."); return sb.ToString(); }
        L("BEGIN;");
        L("CREATE TEMP TABLE tm_antes (");
        L("    id integer PRIMARY KEY, origem integer, destino integer, idtm_novo bigint, dia date, idtm bigint, contratoate date, noclubedesde date,");
        L("    valor bigint, emprestadopor text, emprestadoporid integer, atualizadoem timestamptz, aposentado boolean, aposentadoem timestamptz) ON COMMIT DROP;");
        L("INSERT INTO tm_antes VALUES");
        L(string.Join(",\n", linhas.Select(j =>
            $"({j.Id}, {j.TimeId}, {novos[j.Id].Para!.Id}, {novos[j.Id].IdTm}, {Data(script.Dia)}, {Numero(j.IdTransfermarkt)}, {Data(j.ContratoAte)}, {Data(j.NoClubeDesde)}, " +
            $"{Numero(j.ValorMercado)}, {Texto(j.EmprestadoPor)}, {Numero(j.EmprestadoPorId)}, {Hora(j.ContratoAtualizadoEm, "+00")}, {(j.Aposentado ? "true" : "false")}, {Hora(j.AposentadoEm, "+00")})")) + ";");
        L();
        L("-- So o registro deste script: sem jogo, sem usuario, com esta origem e este destino.");
        L("DELETE FROM transferencias t USING tm_antes a, jogadores j");
        L("WHERE j.id = a.id AND j.timeid = a.destino AND j.idtransfermarkt = a.idtm_novo");
        L("  AND t.jogadorid = a.id AND t.timeorigemid = a.origem AND t.timedestinoid = a.destino AND t.jogoid IS NULL AND t.usuarioid IS NULL");
        L($"  AND t.data BETWEEN ((a.dia - {DiasDaJanela})::timestamp AT TIME ZONE 'UTC') AND (a.dia::timestamp AT TIME ZONE 'UTC');");
        L();
        L("UPDATE jogadores j SET");
        L("    timeid = a.origem, idtransfermarkt = a.idtm, contratoate = a.contratoate, noclubedesde = a.noclubedesde, valormercado = a.valor,");
        L("    emprestadopor = a.emprestadopor, emprestadoporid = a.emprestadoporid, contratoatualizadoem = a.atualizadoem,");
        L("    aposentado = a.aposentado, aposentadoem = a.aposentadoem, dtalt = now()");
        L("FROM tm_antes a WHERE j.id = a.id AND j.timeid = a.destino AND j.idtransfermarkt = a.idtm_novo;");
        L();
        L("COMMIT;");
        return sb.ToString();
    }
}
