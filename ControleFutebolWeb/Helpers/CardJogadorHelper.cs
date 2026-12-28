using System.Text.Json;
using ControleFutebolWeb.Models.ViewModels;

namespace ControleFutebolWeb.Helpers
{
    /// <summary>
    /// Números do card do jogador (botão "Gerar card" de /Jogadores/Estatisticas).
    /// O desenho é feito no navegador, em js/jogador-card.js; aqui só se escolhe o que
    /// entra, a partir do que a própria página já mostra.
    /// </summary>
    public static class CardJogadorHelper
    {
        public record Numero(string Nome, string Valor);
        /// <summary>Pct: percentil na liga (0 a 100); null = sem comparação, sem barra.</summary>
        public record Destaque(string Nome, string Valor, double? Pct);
        public record Eixo(string Nome, double Nota);
        public record Dados(string Periodo, string RotuloDestaques,
            List<Numero> Numeros, List<Destaque> Destaques, List<Eixo> Eixos);

        public const int MaximoDestaques = 5;

        private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

        public static string Json(object dados) => JsonSerializer.Serialize(dados, _json);

        /// <summary>Card da competição aberta no Desempenho; null quando ela não tem números.</summary>
        public static Dados? DaCompeticao(EstatisticasAvancadasViewModel vm, string periodo)
        {
            if (!vm.TemDesempenho) return null;

            var todas = vm.Grupos.SelectMany(g => g.Metricas).ToList();
            string[] principais = vm.EhGoleiro
                ? new[] { "Jogos", "Minutos", "Defesas", "Gols sofridos" }
                : new[] { "Jogos", "Minutos", "Gols", "Assistências" };

            var numeros = principais
                .Select(n => todas.FirstOrDefault(m => m.Nome == n))
                .Where(m => m != null)
                .Select(m => new Numero(m!.Nome, m.Valor))
                .ToList();

            // "Menos é melhor" fica de fora: "zero cartões" não é número de card. As
            // tentativas também, porque o card já mostra as que deram certo; e o que está zerado.
            string[] tentativas = { "Dribles tentados", "Duelos" };
            var candidatas = vm.Grupos
                .Where(g => g.Nome is not ("Participação" or "Disciplina"))
                .SelectMany(g => g.Metricas)
                .Where(m => !m.MenosEhMelhor && !principais.Contains(m.Nome) && !tentativas.Contains(m.Nome)
                    && m.Valor.Trim() is not ("0" or "0,0" or "0,00"))
                .ToList();
            var comparadas = candidatas.Where(m => m.Percentil != null)
                .OrderByDescending(m => m.Percentil).ToList();

            var destaques = (comparadas.Count > 0 ? comparadas : candidatas)
                .Take(MaximoDestaques)
                .Select(m => new Destaque(m.Nome, m.Valor + (m.EhPercentual ? "%" : ""),
                    m.Percentil is double p ? Math.Round(Math.Clamp(p, 0, 100)) : null))
                .ToList();

            return new Dados(periodo,
                comparadas.Count > 0 ? "Melhor que (% da liga)" : "Números na competição",
                numeros, destaques,
                vm.Radar.Select(e => new Eixo(e.Nome, Math.Round(e.Nota))).ToList());
        }
    }
}
