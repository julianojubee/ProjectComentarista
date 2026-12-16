using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace AtualizadorTransfermarkt;

public enum Situacao
{
    /// <summary>O banco confirmou a gravação (COMMIT).</summary>
    Gravado,

    /// <summary>Com certeza nada foi gravado.</summary>
    NadaGravado,

    /// <summary>A conexão caiu no meio: pode ou não ter gravado.</summary>
    Incerto
}

public record Execucao(Situacao Situacao, int Jogadores, int Links, string Saida);

/// <summary>
/// Roda um script no psql, entregue pela entrada padrão: o mesmo que colar o comando no
/// PowerShell. Em produção o psql é o do servidor, pelo SSH.
/// </summary>
public class Executor(Func<ProcessStartInfo> psql, TimeSpan? limite = null)
{
    private readonly TimeSpan _limite = limite ?? TimeSpan.FromMinutes(3);

    public static Executor Producao(string destinoSsh, string banco)
    {
        if (!Regex.IsMatch(banco, "^[A-Za-z0-9_]+$")) throw new InvalidOperationException($"Nome de banco inesperado: {banco}");
        return new Executor(() => Processo("ssh",
            // BatchMode: sem a chave, falha na hora em vez de esperar uma senha.
            "-o", "BatchMode=yes", "-o", "ConnectTimeout=20", "-o", "ServerAliveInterval=15", destinoSsh,
            $"sudo -u postgres psql -X -v ON_ERROR_STOP=1 -d {banco}"));
    }

    public static ProcessStartInfo Processo(string programa, params string[] argumentos)
    {
        var info = new ProcessStartInfo(programa)
        {
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var a in argumentos) info.ArgumentList.Add(a);
        return info;
    }

    public async Task<Execucao> ExecutarAsync(string sql)
    {
        Process p;
        try { p = Process.Start(psql())!; }
        catch (Win32Exception ex) { return new Execucao(Situacao.NadaGravado, 0, 0, ex.Message); }

        using (p)
        {
            var saida = p.StandardOutput.ReadToEndAsync();
            var erros = p.StandardError.ReadToEndAsync();
            var estourou = false;
            using var prazo = new CancellationTokenSource(_limite);
            try
            {
                await p.StandardInput.WriteAsync(sql.AsMemory(), prazo.Token);
                p.StandardInput.Close();
            }
            catch (IOException) { /* o processo saiu antes de ler tudo: o código de saída explica */ }
            catch (OperationCanceledException) { estourou = true; }

            try { await p.WaitForExitAsync(prazo.Token); }
            catch (OperationCanceledException) { estourou = true; p.Kill(entireProcessTree: true); await p.WaitForExitAsync(); }

            var texto = await saida;
            var detalhe = (texto + "\n" + await erros).Trim();
            if (estourou) detalhe += "\nO servidor não respondeu a tempo.";
            return Interpretar(estourou ? -1 : p.ExitCode, texto, detalhe);
        }
    }

    public static Execucao Interpretar(int codigo, string saida, string detalhe)
    {
        var linhas = saida.Split('\n').Select(l => l.Trim()).ToList();
        if (linhas.Contains("COMMIT"))
        {
            var atualizados = linhas.Select(l => Regex.Match(l, @"^UPDATE (\d+)$")).Where(m => m.Success)
                .Select(m => int.Parse(m.Groups[1].Value)).ToList();
            // O script atualiza os links (se houver) e, por último, os jogadores.
            return new Execucao(Situacao.Gravado, atualizados.LastOrDefault(), atualizados.SkipLast(1).Sum(), detalhe);
        }

        // Sem COMMIT na resposta, só se afirma que nada foi gravado quando isso é certo: o
        // psql parou num erro do script (código 3 ou 1), ou a conexão nem chegou a abrir. O
        // BEGIN não serve de prova, porque a resposta pode se perder junto com a conexão.
        var nemConectou = Regex.IsMatch(detalhe,
            @"^(ssh: |psql: err(or|o): |sudo: |Host key verification failed|\S+: Permission denied)", RegexOptions.Multiline);
        var certeza = codigo is 1 or 3 || (codigo != -1 && saida.Trim().Length == 0 && nemConectou);
        return new Execucao(certeza ? Situacao.NadaGravado : Situacao.Incerto, 0, 0, detalhe);
    }
}
