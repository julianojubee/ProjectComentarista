using ControleFutebolWeb.Models;
using static ControleFutebolWeb.Helpers.SimilaridadeJogadorHelper;

namespace ControleFutebolWeb.Helpers
{
    /// <summary>
    /// Nota por função (1 a 99): onde o jogador está na fila dos que fazem a mesma
    /// função. É a média dos percentis das métricas da função, com peso: gol vale mais
    /// para o centroavante, desarme para o volante. Não é a nota da partida
    /// (CriteriosNotaHelper/RatingAutomaticoHelper), que avalia um jogo.
    ///
    /// A força da liga entra como acréscimo ou desconto (<see cref="PontosPorForca"/>).
    /// Limite: quem joga em time que domina faz menos ações defensivas.
    /// </summary>
    public static class NotaFuncaoHelper
    {
        /// <summary>Fatia do peso da função que precisa ter dado para haver nota.</summary>
        public const double CoberturaMinima = 0.6;

        /// <summary>
        /// Pontos de nota por unidade de força da liga (ForcaLigasCalculator, em gols por
        /// jogo). Medido em jan/2027 de dois jeitos que bateram: 81 jogadores com 600
        /// minutos em duas ligas perderam 9,3 pontos (erro 3,1) por unidade ao subir, e
        /// dentro de uma mesma liga cada unidade a mais do time vale 8,9 (erro 0,5).
        /// </summary>
        public const double PontosPorForca = 9;

        // Ids de SimilaridadeJogadorHelper.MetricasLinha/MetricasGoleiro.
        public static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> Pesos =
            new Dictionary<string, IReadOnlyDictionary<string, double>>
            {
                ["GOL"] = new Dictionary<string, double>
                    { ["defesas_precisao"] = 4, ["gols_sofridos"] = 3, ["defesas"] = 1, ["passes_precisao"] = 1 },
                ["ZAG"] = new Dictionary<string, double>
                    { ["duelos_precisao"] = 3, ["interceptacoes"] = 3, ["desarmes"] = 2, ["bloqueios"] = 2, ["duelos"] = 2, ["passes_precisao"] = 2, ["passes"] = 1 },
                ["LAT"] = new Dictionary<string, double>
                    { ["desarmes"] = 2, ["interceptacoes"] = 2, ["duelos_precisao"] = 2, ["passes_chave"] = 2, ["assistencias"] = 2, ["duelos"] = 1, ["dribles"] = 1, ["passes"] = 1, ["passes_precisao"] = 1 },
                ["VOL"] = new Dictionary<string, double>
                    { ["desarmes"] = 3, ["interceptacoes"] = 3, ["duelos"] = 2, ["duelos_precisao"] = 2, ["passes"] = 2, ["passes_precisao"] = 2, ["passes_chave"] = 1 },
                ["MC"] = new Dictionary<string, double>
                    { ["passes"] = 2, ["passes_precisao"] = 2, ["passes_chave"] = 2, ["desarmes"] = 2, ["interceptacoes"] = 1, ["duelos"] = 1, ["duelos_precisao"] = 1, ["dribles"] = 1, ["gols"] = 1, ["assistencias"] = 1 },
                ["MEI"] = new Dictionary<string, double>
                    { ["passes_chave"] = 4, ["assistencias"] = 3, ["gols"] = 2, ["dribles"] = 2, ["finalizacoes_alvo"] = 1, ["passes"] = 1, ["passes_precisao"] = 1, ["faltas_sofridas"] = 1 },
                ["PON"] = new Dictionary<string, double>
                    { ["gols"] = 3, ["assistencias"] = 3, ["dribles"] = 3, ["passes_chave"] = 3, ["finalizacoes_alvo"] = 2, ["faltas_sofridas"] = 1 },
                ["ATA"] = new Dictionary<string, double>
                    { ["gols"] = 6, ["finalizacoes_alvo"] = 3, ["assistencias"] = 2, ["finalizacoes"] = 1, ["passes_chave"] = 1, ["duelos"] = 1 },
            };

        public static IReadOnlyList<Metrica> Metricas(string funcao) =>
            MetricasDaFuncao(funcao).Where(m => Pesos[funcao].ContainsKey(m.Id)).ToList();

        /// <param name="Percentil">Alto é sempre bom, também em gols sofridos.</param>
        public sealed record Parcela(string Id, string Rotulo, double Valor, double Percentil, double Peso);

        /// <param name="Valor">A nota, já com o ajuste da liga.</param>
        /// <param name="Parcelas">O que formou a nota, da que mais pesou a favor à que menos pesou.</param>
        /// <param name="AjusteLiga">Pontos somados pela força da liga; null = força desconhecida, nota sem ajuste.</param>
        public sealed record Nota(int Valor, IReadOnlyList<Parcela> Parcelas, double? AjusteLiga = null);

        /// <summary>
        /// Nota de cada jogador do grupo, que já deve ser de uma função só e ter passado
        /// pelo piso de minutos. Fica sem nota quem não tem dado suficiente; métrica que
        /// poucos do grupo têm (<see cref="MinGrupoPercentil"/>) não conta para ninguém.
        /// </summary>
        /// <param name="forcaLiga">
        /// Jogador → força da liga em que jogou. O ajuste é contra a média do grupo, para a
        /// nota continuar sendo um lugar na fila, e não crescer para todos.
        /// </param>
        public static Dictionary<int, Nota> Calcular(
            string funcao, IReadOnlyDictionary<int, Dictionary<string, double>> perfis,
            IReadOnlyDictionary<int, double>? forcaLiga = null)
        {
            var pesos = Pesos[funcao];
            var metricas = Metricas(funcao)
                .Where(m => perfis.Values.Count(p => p.ContainsKey(m.Id)) >= MinGrupoPercentil).ToList();
            var percentis = Percentis(perfis, metricas);
            var total = pesos.Values.Sum();

            var conhecidas = perfis.Keys.Where(id => forcaLiga?.ContainsKey(id) == true).Select(id => forcaLiga![id]).ToList();
            var referencia = conhecidas.Count > 0 ? conhecidas.Average() : 0;

            var notas = new Dictionary<int, Nota>();
            foreach (var (id, p) in percentis)
            {
                var parcelas = metricas.Where(m => p.ContainsKey(m.Id))
                    .Select(m => new Parcela(m.Id, m.Rotulo, perfis[id][m.Id],
                        m.MenosEhMelhor ? 100 - p[m.Id] : p[m.Id], pesos[m.Id]))
                    .OrderByDescending(x => x.Percentil * x.Peso).ToList();
                var coberto = parcelas.Sum(x => x.Peso);
                if (coberto < CoberturaMinima * total) continue;

                var media = parcelas.Sum(x => x.Percentil * x.Peso) / coberto;
                double? ajuste = forcaLiga != null && forcaLiga.TryGetValue(id, out var forca)
                    ? PontosPorForca * (forca - referencia) : null;
                notas[id] = new Nota((int)Math.Clamp(Math.Round(media + (ajuste ?? 0)), 1, 99), parcelas, ajuste);
            }
            return notas;
        }
    }
}
