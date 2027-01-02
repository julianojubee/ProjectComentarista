using System.Globalization;
using System.Text.Json;
using ControleFutebolWeb.Models;

namespace ControleFutebolWeb.Helpers
{
    /// <param name="Forca">Saldo de gols por jogo esperado contra um time médio da competição, em campo neutro.</param>
    /// <param name="JogosComXg">Quantos dos <paramref name="Jogos"/> tinham xG; nos outros só o placar contou.</param>
    public sealed record ForcaTime(int TimeId, int Posicao, double Forca, int Jogos, int JogosComXg);

    /// <summary>Gols esperados de cada lado e a chance (0–1) de cada resultado.</summary>
    public sealed record PrevisaoJogo(
        double GolsCasa, double GolsVisitante, double VitoriaCasa, double Empate, double VitoriaVisitante);

    public sealed class RankingForca
    {
        private readonly Dictionary<int, double> _forca;

        internal RankingForca(List<ForcaTime> times, double mando, double golsPorJogo, int jogos, int jogosComXg)
        {
            Times = times;
            MandoDeCampo = mando;
            GolsPorJogo = golsPorJogo;
            Jogos = jogos;
            JogosComXg = jogosComXg;
            _forca = times.ToDictionary(t => t.TimeId, t => t.Forca);
        }

        /// <summary>Do mais forte para o mais fraco.</summary>
        public IReadOnlyList<ForcaTime> Times { get; }

        /// <summary>Quantos gols por jogo vale jogar em casa nesta competição.</summary>
        public double MandoDeCampo { get; }

        /// <summary>Média de gols por partida, somando os dois times.</summary>
        public double GolsPorJogo { get; }

        public int Jogos { get; }
        public int JogosComXg { get; }

        /// <summary>Time fora do ranking (ainda sem jogo) entra como time médio.</summary>
        public PrevisaoJogo Prever(int casaId, int visitanteId, bool campoNeutro = false)
        {
            var saldo = _forca.GetValueOrDefault(casaId) - _forca.GetValueOrDefault(visitanteId)
                        + (campoNeutro ? 0 : MandoDeCampo);
            var casa = Math.Max(ForcaTimesCalculator.MinimoGolsEsperados, (GolsPorJogo + saldo) / 2);
            var visitante = Math.Max(ForcaTimesCalculator.MinimoGolsEsperados, (GolsPorJogo - saldo) / 2);
            return ForcaTimesCalculator.PreverPorGols(casa, visitante);
        }
    }

    /// <summary>
    /// Ranking de força dos times de uma competição (método de Massey). Cada jogo vira
    /// uma equação — força do mandante − força do visitante + mando = saldo do jogo — e
    /// os mínimos quadrados acham as forças que melhor explicam todos ao mesmo tempo. É
    /// isso que ajusta pelo adversário: o mesmo saldo vale mais contra time forte.
    ///
    /// O saldo do jogo mistura xG e gols (ver <see cref="PesoXgPadrao"/>), porque o xG
    /// oscila menos que o placar. Jogo sem xG importado entra só com o placar.
    ///
    /// A força só compara times da mesma lista de jogos: cada competição/temporada é uma
    /// régua própria.
    /// </summary>
    public static class ForcaTimesCalculator
    {
        /// <summary>Fatia do xG no saldo do jogo; o resto é o placar.</summary>
        public const double PesoXgPadrao = 0.75;

        /// <summary>
        /// Empates "fantasma" de cada time contra um adversário médio. Puxam a força para
        /// zero enquanto há poucos jogos, para uma goleada na rodada 1 não virar
        /// favoritismo absoluto.
        /// </summary>
        public const double JogosFantasmaPadrao = 2;

        /// <summary>Piso dos gols esperados: sem ele um favorito extremo zeraria o rival.</summary>
        public const double MinimoGolsEsperados = 0.2;

        // Padrão de liga misturado aos dados reais, igual ao de CenariosCampeonatoCalculator:
        // o mando e a média de gols de poucas rodadas são quase só ruído.
        private const double PadraoCasa = 1.45, PadraoFora = 1.10, PesoPadrao = 20;

        private const int MaxGols = 12;

        /// <param name="jogos">Jogos da competição; os sem placar são ignorados. Para usar o
        /// xG, precisam vir com TimeCasa e TimeVisitante carregados (o JSON usa o IdApi).</param>
        public static RankingForca Calcular(
            IEnumerable<Jogo> jogos, double pesoXg = PesoXgPadrao, double jogosFantasma = JogosFantasmaPadrao)
        {
            if (pesoXg is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(pesoXg));
            // Sem nenhum fantasma o sistema não tem solução única (só diferenças entram).
            if (jogosFantasma <= 0) throw new ArgumentOutOfRangeException(nameof(jogosFantasma));

            var validos = jogos
                .Where(j => j.PlacarCasa.HasValue && j.PlacarVisitante.HasValue && j.TimeCasaId != j.TimeVisitanteId)
                .ToList();

            var ids = validos.SelectMany(j => new[] { j.TimeCasaId, j.TimeVisitanteId }).Distinct().OrderBy(x => x).ToList();
            var indice = ids.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);
            int n = ids.Count, mando = n;

            // Equações normais: uma linha por time e a última do mando de campo.
            var a = new double[n + 1, n + 1];
            var b = new double[n + 1];
            var total = new int[n];
            var comXg = new int[n];
            double gols = (PadraoCasa + PadraoFora) * PesoPadrao;
            int jogosComXg = 0;

            for (int i = 0; i < n; i++) a[i, i] = jogosFantasma;
            a[mando, mando] = PesoPadrao;
            b[mando] = PesoPadrao * (PadraoCasa - PadraoFora);

            foreach (var jogo in validos)
            {
                int c = indice[jogo.TimeCasaId], v = indice[jogo.TimeVisitanteId];
                double saldo = jogo.PlacarCasa!.Value - jogo.PlacarVisitante!.Value;
                gols += jogo.PlacarCasa.Value + jogo.PlacarVisitante.Value;
                total[c]++; total[v]++;

                if (LerXg(jogo) is { } xg)
                {
                    saldo = pesoXg * (xg.Casa - xg.Visitante) + (1 - pesoXg) * saldo;
                    comXg[c]++; comXg[v]++; jogosComXg++;
                }

                a[c, c]++; a[v, v]++; a[c, v]--; a[v, c]--;
                a[c, mando]++; a[mando, c]++; a[v, mando]--; a[mando, v]--;
                a[mando, mando]++;
                b[c] += saldo; b[v] -= saldo; b[mando] += saldo;
            }

            var x = Resolver(a, b);

            var times = Enumerable.Range(0, n)
                .OrderByDescending(i => x[i]).ThenBy(i => ids[i])
                .Select((i, pos) => new ForcaTime(ids[i], pos + 1, x[i], total[i], comXg[i]))
                .ToList();

            return new RankingForca(times, x[mando], gols / (validos.Count + PesoPadrao), validos.Count, jogosComXg);
        }

        /// <summary>Saldo do jogo com xG e placar misturados; sem xG, só o placar.</summary>
        internal static double Saldo(Jogo jogo)
        {
            double gols = jogo.PlacarCasa!.Value - jogo.PlacarVisitante!.Value;
            return LerXg(jogo) is { } xg ? PesoXgPadrao * (xg.Casa - xg.Visitante) + (1 - PesoXgPadrao) * gols : gols;
        }

        /// <summary>
        /// xG dos dois lados em Jogo.EstatisticasJson, ou null quando falta o de algum —
        /// xG de um time só não diz o saldo.
        /// </summary>
        public static (double Casa, double Visitante)? LerXg(Jogo jogo)
        {
            if (string.IsNullOrEmpty(jogo.EstatisticasJson) || jogo.TimeCasa == null || jogo.TimeVisitante == null)
                return null;

            double? casa = null, visitante = null;
            try
            {
                using var doc = JsonDocument.Parse(jogo.EstatisticasJson);
                if (doc.RootElement.ValueKind != JsonValueKind.Array) return null;

                foreach (var lado in doc.RootElement.EnumerateArray())
                {
                    if (lado.ValueKind != JsonValueKind.Object
                        || !lado.TryGetProperty("TimeId", out var id) || !id.TryGetInt32(out var idApi)
                        || !lado.TryGetProperty("Stats", out var stats) || stats.ValueKind != JsonValueKind.Object
                        || !stats.TryGetProperty("expected_goals", out var el)) continue;

                    var texto = el.ValueKind switch
                    {
                        JsonValueKind.String => el.GetString(),
                        JsonValueKind.Number => el.GetRawText(),
                        _ => null,
                    };
                    if (!double.TryParse(texto, NumberStyles.Float, CultureInfo.InvariantCulture, out var valor)) continue;

                    if (jogo.TimeCasa.IdApi == idApi) casa = valor;
                    else if (jogo.TimeVisitante.IdApi == idApi) visitante = valor;
                }
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException)
            {
                return null; // JSON malformado: o jogo entra só com o placar
            }

            return casa.HasValue && visitante.HasValue ? (casa.Value, visitante.Value) : null;
        }

        /// <summary>Chance de cada resultado com os gols de cada lado seguindo Poisson.</summary>
        public static PrevisaoJogo PreverPorGols(double golsCasa, double golsVisitante)
        {
            var pc = Poisson(golsCasa);
            var pv = Poisson(golsVisitante);
            double casa = 0, empate = 0, visitante = 0;
            for (int i = 0; i <= MaxGols; i++)
                for (int j = 0; j <= MaxGols; j++)
                {
                    var p = pc[i] * pv[j];
                    if (i > j) casa += p; else if (i == j) empate += p; else visitante += p;
                }

            var soma = casa + empate + visitante; // falta só a cauda acima de MaxGols
            return new PrevisaoJogo(golsCasa, golsVisitante, casa / soma, empate / soma, visitante / soma);
        }

        private static double[] Poisson(double lambda)
        {
            var p = new double[MaxGols + 1];
            p[0] = Math.Exp(-lambda);
            for (int k = 1; k <= MaxGols; k++) p[k] = p[k - 1] * lambda / k;
            return p;
        }

        /// <summary>Eliminação de Gauss com pivô; a matriz é pequena (times + 1).</summary>
        internal static double[] Resolver(double[,] a, double[] b)
        {
            int n = b.Length;
            for (int col = 0; col < n; col++)
            {
                int pivo = col;
                for (int l = col + 1; l < n; l++)
                    if (Math.Abs(a[l, col]) > Math.Abs(a[pivo, col])) pivo = l;
                if (pivo != col)
                {
                    for (int k = col; k < n; k++) (a[col, k], a[pivo, k]) = (a[pivo, k], a[col, k]);
                    (b[col], b[pivo]) = (b[pivo], b[col]);
                }

                for (int l = col + 1; l < n; l++)
                {
                    var fator = a[l, col] / a[col, col];
                    if (fator == 0) continue;
                    for (int k = col; k < n; k++) a[l, k] -= fator * a[col, k];
                    b[l] -= fator * b[col];
                }
            }

            var x = new double[n];
            for (int l = n - 1; l >= 0; l--)
            {
                var soma = b[l];
                for (int k = l + 1; k < n; k++) soma -= a[l, k] * x[k];
                x[l] = soma / a[l, l];
            }
            return x;
        }
    }
}
