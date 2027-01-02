using System.Text;
using ControleFutebolWeb.Models;
using static ControleFutebolWeb.Services.TransfermarktContratosService;

namespace AtualizadorTransfermarkt;

/// <summary>Planilha de conferência (CSV com ";", que o Excel em português abre direto).</summary>
public class Relatorio
{
    private readonly StringBuilder _sb = new();

    private Relatorio(params object?[] cabecalho) => Linha(cabecalho);

    public static string DeTransferencias(IEnumerable<MudancaDeTime> lista, Func<MudancaDeTime, bool> incluida)
    {
        var r = new Relatorio("No script", "Situação", "Id no site", "Nome no site", "Nome no Transfermarkt", "Id no Transfermarkt",
            "Time no site", "Destino", "Movimentos na página", "Contrato até", "No clube desde", "Observação");
        foreach (var t in lista)
            r.Linha(incluida(t) ? "Sim" : "Não", t.Situacao, t.Jogador?.Id, t.Jogador?.Nome, t.NomeTm, t.IdTm, t.De?.Nome, t.Para?.Nome ?? t.Destino,
                string.Join(" | ", t.Movimentos.Select(m => $"{m.De.Nome} > {m.Para.Nome} ({m.Tipo})")),
                t.NoElenco?.ContratoAte, t.NoElenco?.NoClubeDesde, t.Observacao);
        return r.ToString();
    }

    public Relatorio() => Linha("Time", "Situação", "Id no site", "Nome no site", "Nome no Transfermarkt",
        "Id no Transfermarkt", "Casado por", "Contrato no site", "Contrato no Transfermarkt",
        "No clube desde (site)", "No clube desde (Transfermarkt)", "Observação");

    public static Relatorio De(IEnumerable<ResultadoTime> resultados, Func<Mudanca, bool> incluir)
    {
        var r = new Relatorio();
        foreach (var t in resultados)
        {
            if (t.Falha != null) r.TimeIgnorado(t.Time, t.Falha);
            if (t.LinkNovo != null) r.LinkAchado(t.Time, t.LinkNovo);
            foreach (var m in t.Casados) r.Casado(m, incluir(m));
            foreach (var tm in t.SoNoTransfermarkt) r.SoNoTransfermarkt(t.Time, tm);
            foreach (var j in t.SoNoSite) r.SoNoSite(t.Time, j);
        }
        return r;
    }

    private void Casado(Mudanca m, bool incluido) => Linha(m.Time.Nome,
        !incluido ? "Retirado do script" : m.TemMudanca || m.TrocarFoto ? "Atualizar" : "Sem mudança",
        m.Jogador.Id, m.Jogador.Nome, m.Tm.Nome, m.Tm.Id, m.CasadoPor,
        m.Jogador.ContratoAte, m.Tm.ContratoAte, m.Jogador.NoClubeDesde, m.Tm.NoClubeDesde,
        string.Join(", ", new[] { m.PreencheNascimento ? "preenche nascimento" : "", m.PreencheAltura ? "preenche altura" : "",
                m.NomeCompleto is { } n ? $"nome completo: {n.Primeiro} {n.Ultimo}" : "",
                m.Tm.ValorMercado is long v && v != m.Jogador.ValorMercado ? $"valor de mercado: {ValorEuros.Formatar(v)}" : "",
                m.Tm.EmprestadoPor != m.Jogador.EmprestadoPor ? m.Tm.EmprestadoPor is { } dono ? $"emprestado por {dono}" : "não está mais emprestado" : "",
                m.MudaPosicao ? $"posição: {m.Tm.PosicaoDetalhada}" : "",
                incluido && m.TrocarFoto ? "troca a foto" : "",
                m.PossivelDuplicado is { } d ? $"possível duplicado de {d.Nome} ({d.Id})" : "" }
            .Where(s => s != "")));

    private void LinkAchado(Time t, ClubeTM c) => Linha(t.Nome, "Link encontrado", null, null, c.Nome, c.Id,
        null, null, null, null, null, GeradorSql.Url(c));

    private void SoNoTransfermarkt(Time t, JogadorTM tm) => Linha(t.Nome, "Só no Transfermarkt", null, null, tm.Nome, tm.Id,
        null, null, tm.ContratoAte, null, tm.NoClubeDesde, null);

    private void SoNoSite(Time t, Jogador j) => Linha(t.Nome, "Só no site", j.Id, j.Nome, null, j.IdTransfermarkt,
        null, j.ContratoAte, null, j.NoClubeDesde, null, null);

    private void TimeIgnorado(Time t, string motivo) => Linha(t.Nome, "Time não processado", null, null, null, null,
        null, null, null, null, null, motivo);

    private void Linha(params object?[] campos) => _sb.AppendLine(string.Join(';', campos.Select(c =>
    {
        var s = c is DateOnly d ? d.ToString("dd/MM/yyyy") : c?.ToString() ?? "";
        return s.IndexOfAny([';', '"', '\n', '\r']) < 0 ? s : $"\"{s.Replace("\"", "\"\"")}\"";
    })));

    public override string ToString() => _sb.ToString();
}
