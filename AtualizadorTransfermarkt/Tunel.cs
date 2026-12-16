using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace AtualizadorTransfermarkt;

/// <summary>
/// Túnel SSH até o Postgres do servidor, que só aceita conexão local. Usa o ssh do
/// Windows no mesmo console, então senha ou chave são pedidas normalmente.
/// </summary>
public sealed class Tunel : IDisposable
{
    private readonly Process _ssh;

    private Tunel(Process ssh) => _ssh = ssh;

    public static async Task<Tunel> AbrirAsync(string destino, int portaLocal)
    {
        // Sem isto, um túnel ou banco já aberto na porta seria usado no lugar do novo.
        if (await RespondeAsync(portaLocal))
            throw new InvalidOperationException($"A porta {portaLocal} já está em uso. O programa já deve estar aberto em outra janela.");

        var info = new ProcessStartInfo("ssh") { UseShellExecute = false };
        foreach (var a in new[] { "-N", "-o", "ExitOnForwardFailure=yes", "-o", "ServerAliveInterval=30", "-L", $"127.0.0.1:{portaLocal}:localhost:5432", destino })
            info.ArgumentList.Add(a);

        var tunel = new Tunel(Process.Start(info) ?? throw new InvalidOperationException("Não foi possível iniciar o ssh."));
        try
        {
            for (var i = 0; i < 240; i++)
            {
                if (tunel._ssh.HasExited) throw new InvalidOperationException("O ssh encerrou sem abrir o túnel.");
                if (await RespondeAsync(portaLocal)) return tunel;
                await Task.Delay(500);
            }
            throw new InvalidOperationException("O túnel SSH não abriu em 2 minutos.");
        }
        catch { tunel.Dispose(); throw; }
    }

    private static async Task<bool> RespondeAsync(int porta)
    {
        try
        {
            using var c = new TcpClient();
            await c.ConnectAsync(IPAddress.Loopback, porta);
            return true;
        }
        catch (SocketException) { return false; }
    }

    public void Dispose()
    {
        if (!_ssh.HasExited) _ssh.Kill();
        _ssh.Dispose();
    }
}
