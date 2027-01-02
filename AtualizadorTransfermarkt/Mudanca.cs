using System.Text.RegularExpressions;
using ControleFutebolWeb.Helpers;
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

    /// <summary>Posição nova ou diferente. Página sem posição não apaga a que o site tem.</summary>
    public bool MudaPosicao => Tm.PosicaoDetalhada != null && Tm.PosicaoDetalhada != Jogador.PosicaoDetalhada;

    /// <summary>
    /// Nome completo para quem só tem o abreviado ("F. Abadía" → "Federico" + "Abadía").
    /// Vai em PrimeiroNome/UltimoNome, como o da api-football: o Nome, que aparece no
    /// campinho, não muda. Nome sem abreviação fica de fora, porque renomear à mão no
    /// site apaga esses campos de propósito.
    /// </summary>
    public (string Primeiro, string Ultimo)? NomeCompleto
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(Jogador.PrimeiroNome) && !string.IsNullOrWhiteSpace(Jogador.UltimoNome)) return null;
            if (!Abreviado(Jogador.Nome) || Abreviado(Tm.Nome)) return null;
            var partes = Tm.Nome.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            // Outra inicial é sinal de apelido, ou de pessoa errada com o mesmo nascimento.
            if (partes.Length < 2 || Inicial(Jogador.Nome) != Inicial(partes[0])) return null;
            return (partes[0], partes[1]);
        }
    }

    private static bool Abreviado(string nome) => Regex.IsMatch(nome.Trim(), @"^\p{L}{1,2}\.\s*\S");
    private static char Inicial(string nome) => NomeJogadorHelper.Normalizar(nome).FirstOrDefault();

    /// <summary>A foto do Transfermarkt, quando há uma e não é a que o site já usa.</summary>
    public string? FotoNova => Tm.FotoUrl != Jogador.FotoUrl ? Tm.FotoUrl : null;
    public FotoNoSite Foto { get; init; }

    /// <summary>Trocar não perde nada: no site não há foto de verdade.</summary>
    public bool SugereFoto => FotoNova != null && Foto is FotoNoSite.Vazia or FotoNoSite.Generica;

    /// <summary>Escolha de quem confere na tela; sem tela, a foto nunca é trocada.</summary>
    public bool TrocarFoto { get; init; }

    public bool TemMudanca =>
        Jogador.IdTransfermarkt != Tm.Id ||
        Jogador.ContratoAte != Tm.ContratoAte ||
        Jogador.NoClubeDesde != Tm.NoClubeDesde ||
        Jogador.EmprestadoPor != Tm.EmprestadoPor || Jogador.EmprestadoPorId != Tm.EmprestadoPorId ||
        Jogador.ValorMercado != Tm.ValorMercado ||
        MudaPosicao || PreencheNascimento || PreencheAltura || NomeCompleto != null;

    public string CasadoPor =>
        Jogador.IdTransfermarkt == Tm.Id ? "id do Transfermarkt"
        : Jogador.DataNascimento is DateTime d && Tm.Nascimento == DateOnly.FromDateTime(d) ? "nascimento"
        : "nome";
}
