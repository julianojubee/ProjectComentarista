using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ControleFutebolWeb.Models
{
    /// <summary>
    /// Histórico de transferências do jogador no Transfermarkt. Não é mais atualizado: o
    /// robots.txt de lá não permite consultar esse endereço. O que já foi gravado continua
    /// na tela. Não confundir com <see cref="Transferencia"/>, que são as
    /// mudanças de time detectadas ou registradas aqui no site.
    ///
    /// Fica fora de Jogador, e num campo só, porque é lido inteiro e apenas na tela de
    /// estatísticas avançadas: como coluna do jogador, pesaria em toda lista do site.
    /// </summary>
    public class JogadorTransferencias
    {
        [Key, DatabaseGenerated(DatabaseGeneratedOption.None)]
        public int JogadorId { get; set; }
        public Jogador Jogador { get; set; } = null!;

        [Column(TypeName = "jsonb")]
        public string Dados { get; set; } = "{}";

        public DateTime AtualizadoEm { get; set; }
    }

    /// <summary>Conteúdo de <see cref="JogadorTransferencias.Dados"/>.</summary>
    public record HistoricoTransferencias(List<HistoricoTransferencias.Item> Itens, string? Total)
    {
        public record Item(string Temporada, DateOnly? Data, Clube Origem, Clube Destino, string? ValorMercado, string? Quantia, bool Futura);

        /// <summary>Escudo e bandeira são caminhos no servidor de imagens, sem o endereço.</summary>
        public record Clube(string Nome, string? Escudo, string? Bandeira);

        public static HistoricoTransferencias? DeJson(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try { return JsonSerializer.Deserialize<HistoricoTransferencias>(json) is { Itens: not null } h ? h : null; }
            catch (JsonException) { return null; }
        }
    }

    /// <summary>Valores em euros como o Transfermarkt abrevia: "€9.00mi", "€600mil".</summary>
    public static class ValorEuros
    {
        private static readonly Regex Rx = new(@"€\s*(\d+)(?:[.,](\d+))?\s*(mil|mi|bi)?", RegexOptions.Compiled);

        public static long? Ler(string? texto)
        {
            var m = Rx.Match(texto ?? "");
            if (!m.Success) return null;
            var n = decimal.Parse($"{m.Groups[1].Value}.{(m.Groups[2].Success ? m.Groups[2].Value : "0")}", CultureInfo.InvariantCulture);
            return (long)(n * m.Groups[3].Value switch { "mil" => 1_000m, "mi" => 1_000_000m, "bi" => 1_000_000_000m, _ => 1m });
        }

        /// <summary>"€9.00mi" → "€ 9,00 mi", inclusive no meio de um texto.</summary>
        public static string Formatar(string texto) => Rx.Replace(texto, m =>
            $"€ {m.Groups[1].Value}{(m.Groups[2].Success ? "," + m.Groups[2].Value : "")}{(m.Groups[3].Success ? " " + m.Groups[3].Value : "")}");

        public static string Formatar(long valor)
        {
            var ptBr = CultureInfo.GetCultureInfo("pt-BR");
            return valor >= 1_000_000_000 ? $"€ {(valor / 1_000_000_000m).ToString("0.00", ptBr)} bi"
                : valor >= 1_000_000 ? $"€ {(valor / 1_000_000m).ToString("0.00", ptBr)} mi"
                : valor >= 1_000 ? $"€ {(valor / 1_000m).ToString("0.#", ptBr)} mil"
                : $"€ {valor}";
        }
    }
}
