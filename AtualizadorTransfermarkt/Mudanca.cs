using ControleFutebolWeb.Models;
using static ControleFutebolWeb.Services.TransfermarktContratosService;

namespace AtualizadorTransfermarkt;

/// <summary>Um jogador nosso casado com o do Transfermarkt.</summary>
public record Mudanca(Time Time, Jogador Jogador, JogadorTM Tm)
{
    /// <summary>
    /// Outro cadastro do mesmo time que parece ser a mesma pessoa. Só é procurado em
    /// quem casou pelo nome: aí o contrato pode estar indo para a ficha errada.
    /// </summary>
    public Jogador? PossivelDuplicado { get; init; }

    // Nascimento e altura só completam o que falta; contrato é sempre o de lá
    // (mesma regra do botão "Atualizar dados dos jogadores").
    public bool PreencheNascimento => Jogador.DataNascimento == null && Tm.Nascimento != null;
    public bool PreencheAltura => Jogador.Altura == null && Tm.Altura != null;

    public bool TemMudanca =>
        Jogador.IdTransfermarkt != Tm.Id ||
        Jogador.ContratoAte != Tm.ContratoAte ||
        Jogador.NoClubeDesde != Tm.NoClubeDesde ||
        PreencheNascimento || PreencheAltura;

    public string CasadoPor =>
        Jogador.IdTransfermarkt == Tm.Id ? "id do Transfermarkt"
        : Jogador.DataNascimento is DateTime d && Tm.Nascimento == DateOnly.FromDateTime(d) ? "nascimento"
        : "nome";
}
