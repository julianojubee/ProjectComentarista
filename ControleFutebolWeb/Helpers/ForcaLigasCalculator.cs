using ControleFutebolWeb.Models;

namespace ControleFutebolWeb.Helpers
{
    /// <summary>
    /// Força das competições numa régua só, em gols por jogo: a média da força dos times
    /// que jogam cada uma. É o que falta a <see cref="ForcaTimesCalculator"/>, que compara
    /// times da mesma competição.
    ///
    /// Os jogos de todas as competições entram juntos, então Champions e Libertadores
    /// ligam os campeonatos de cada continente. Entre continentes não há jogo na base:
    /// quem liga é o valor do elenco. Cada time é puxado para a força que o valor dele
    /// sugere, e quanto vale um elenco mais caro sai dos próprios jogos.
    /// </summary>
    public static class ForcaLigasCalculator
    {
        /// <summary>Peso do valor do elenco, em jogos. Time com muitos jogos é definido por eles.</summary>
        public const double JogosDoValor = 2;

        /// <summary>Com menos times com valor que isto, não há como comparar os continentes.</summary>
        public const int MinTimesComValor = 30;

        private const int JogadoresDoElenco = 18, MinJogadoresComValor = 11;

        /// <summary>Valor do elenco: os 18 mais caros. Null com menos de 11 valores conhecidos.</summary>
        public static double? ValorDoElenco(IEnumerable<long> valores)
        {
            var lista = valores.Where(v => v > 0).OrderByDescending(v => v).Take(JogadoresDoElenco).ToList();
            return lista.Count < MinJogadoresComValor ? null : lista.Sum(v => (double)v);
        }

        /// <param name="jogos">De todas as competições; para usar o xG, com os times carregados.</param>
        /// <param name="valorElenco">Time → valor do elenco, em euros.</param>
        /// <returns>
        /// Competição → força. Fica de fora a competição sem nenhum time com valor.
        /// Null quando os valores não bastam.
        /// </returns>
        public static Dictionary<int, double>? Calcular(
            IEnumerable<Jogo> jogos, IReadOnlyDictionary<int, double> valorElenco)
        {
            var validos = jogos
                .Where(j => j.PlacarCasa.HasValue && j.PlacarVisitante.HasValue && j.TimeCasaId != j.TimeVisitanteId)
                .ToList();
            var ids = validos.SelectMany(j => new[] { j.TimeCasaId, j.TimeVisitanteId }).Distinct().OrderBy(x => x).ToList();
            var conhecidos = ids.Where(valorElenco.ContainsKey).Select(id => Math.Log(valorElenco[id])).OrderBy(v => v).ToList();
            if (conhecidos.Count < MinTimesComValor) return null;

            // Time sem valor é quase sempre clube pequeno de fase preliminar: entra como
            // elenco barato, com metade do peso.
            var barato = conhecidos[conhecidos.Count / 10];
            var media = conhecidos.Average();

            var indice = ids.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);
            int n = ids.Count, mando = n, porValor = n + 1;
            var a = new double[n + 2, n + 2];
            var b = new double[n + 2];

            // Uma equação por jogo: força do mandante − força do visitante + mando = saldo.
            foreach (var jogo in validos)
            {
                int c = indice[jogo.TimeCasaId], v = indice[jogo.TimeVisitanteId];
                var saldo = ForcaTimesCalculator.Saldo(jogo);
                a[c, c]++; a[v, v]++; a[c, v]--; a[v, c]--;
                a[c, mando]++; a[mando, c]++; a[v, mando]--; a[mando, v]--;
                a[mando, mando]++;
                b[c] += saldo; b[v] -= saldo; b[mando] += saldo;
            }

            // E uma por time: força = (peso do valor) × (valor do elenco acima da média).
            for (int i = 0; i < n; i++)
            {
                var temValor = valorElenco.TryGetValue(ids[i], out var valor);
                var x = (temValor ? Math.Log(valor) : barato) - media;
                var peso = temValor ? JogosDoValor : JogosDoValor / 2;
                a[i, i] += peso;
                a[i, porValor] -= peso * x; a[porValor, i] -= peso * x;
                a[porValor, porValor] += peso * x * x;
            }
            // Elencos todos do mesmo valor deixariam essa conta sem solução.
            a[porValor, porValor] += 1e-6;

            var forca = ForcaTimesCalculator.Resolver(a, b);

            return validos.GroupBy(j => j.CompeticaoId)
                .Where(g => g.Any(j => valorElenco.ContainsKey(j.TimeCasaId) || valorElenco.ContainsKey(j.TimeVisitanteId)))
                .ToDictionary(g => g.Key,
                    g => g.Average(j => (forca[indice[j.TimeCasaId]] + forca[indice[j.TimeVisitanteId]]) / 2));
        }
    }
}
