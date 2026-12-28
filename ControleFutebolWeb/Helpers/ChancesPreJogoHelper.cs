using ControleFutebolWeb.Models;

namespace ControleFutebolWeb.Helpers
{
    /// <summary>
    /// Chances de vitória, empate e derrota no Pré-jogo, em % inteiros que somam 100.
    /// Com <paramref name="Motivo"/> preenchido não há conta: a tela mostra o motivo.
    /// </summary>
    /// <param name="ComXg">False = a força dos times saiu só do placar.</param>
    /// <param name="Jogos">Jogos da competição que entraram na conta.</param>
    public sealed record ChancesPreJogo(
        int Casa, int Empate, int Visitante, double GolsCasa, double GolsVisitante,
        bool ComXg, int Jogos, string? Motivo = null);

    /// <summary>
    /// Aplica o <see cref="ForcaTimesCalculator"/> a uma partida, com os jogos da mesma
    /// competição e temporada disputados antes dela.
    /// </summary>
    public static class ChancesPreJogoHelper
    {
        /// <summary>
        /// Jogos que cada time precisa ter. O modelo foi testado a partir da 5ª rodada;
        /// antes disso a chance seria quase só o mando de campo.
        /// </summary>
        public const int MinimoJogos = 5;

        /// <summary>
        /// Só com placar os números oscilam mais, e a força precisa de mais freio: 6 foi o
        /// melhor valor nas ligas europeias (com xG, 2).
        /// </summary>
        public const double JogosFantasmaSemXg = 6;

        /// <param name="anteriores">Jogos anteriores da competição/temporada, com TimeCasa e
        /// TimeVisitante carregados. Os de mata-mata são descartados aqui.</param>
        /// <returns>Null em jogo eliminatório: mando neutro, prorrogação e adversários de
        /// outro grupo ficam fora do que o modelo mede.</returns>
        public static ChancesPreJogo? Calcular(Jogo jogo, IEnumerable<Jogo> anteriores)
        {
            if (EhMataMata(jogo)) return null;
            var (ranking, comXg) = MontarRanking(anteriores.Where(j => j.Id != jogo.Id));
            return Prever(jogo, ranking, comXg);
        }

        /// <summary>
        /// Chances de vários jogos da MESMA competição e temporada, com o resultado de
        /// <see cref="Calcular"/> em cada um. Jogos com a mesma base (todos os futuros, em
        /// geral) aproveitam o mesmo ranking. Os de mata-mata ficam fora do dicionário.
        /// </summary>
        /// <param name="disputados">Jogos já disputados; cada partida só usa os anteriores a ela.</param>
        public static Dictionary<int, ChancesPreJogo> CalcularVarios(
            IEnumerable<Jogo> jogos, IReadOnlyCollection<Jogo> disputados)
        {
            var saida = new Dictionary<int, ChancesPreJogo>();
            var alvos = jogos.Where(j => !EhMataMata(j))
                .Select(j => (Jogo: j, Base: disputados
                    .Where(d => d.Id != j.Id && (j.Data == null || d.Data < j.Data)).ToList()))
                .GroupBy(x => string.Join(',', x.Base.Select(d => d.Id)));
            foreach (var grupo in alvos)
            {
                var (ranking, comXg) = MontarRanking(grupo.First().Base);
                foreach (var (jogo, _) in grupo) saida[jogo.Id] = Prever(jogo, ranking, comXg);
            }
            return saida;
        }

        private static (RankingForca Ranking, bool ComXg) MontarRanking(IEnumerable<Jogo> anteriores)
        {
            var liga = anteriores.Where(j => !EhMataMata(j)).ToList();
            var ranking = ForcaTimesCalculator.Calcular(liga);
            var comXg = ranking.Jogos > 0
                && ranking.JogosComXg >= CenariosCampeonatoCalculator.CoberturaMinimaXg * ranking.Jogos;
            if (!comXg)
                ranking = ForcaTimesCalculator.Calcular(liga, pesoXg: 0, jogosFantasma: JogosFantasmaSemXg);
            return (ranking, comXg);
        }

        private static ChancesPreJogo Prever(Jogo jogo, RankingForca ranking, bool comXg)
        {
            int JogosDe(int timeId) => ranking.Times.FirstOrDefault(t => t.TimeId == timeId)?.Jogos ?? 0;
            if (Math.Min(JogosDe(jogo.TimeCasaId), JogosDe(jogo.TimeVisitanteId)) < MinimoJogos)
                return new ChancesPreJogo(0, 0, 0, 0, 0, comXg, ranking.Jogos,
                    $"As chances aparecem quando os dois times tiverem {MinimoJogos} jogos na competição.");

            var p = ranking.Prever(jogo.TimeCasaId, jogo.TimeVisitanteId);
            var (casa, empate, visitante) = Arredondar(p.VitoriaCasa, p.Empate, p.VitoriaVisitante);
            return new ChancesPreJogo(casa, empate, visitante,
                Math.Round(p.GolsCasa, 1), Math.Round(p.GolsVisitante, 1), comXg, ranking.Jogos);
        }

        /// <summary>Arredonda para inteiros que somam 100 (as maiores sobras levam o que falta).</summary>
        public static (int, int, int) Arredondar(double a, double b, double c)
        {
            var valores = new[] { a * 100, b * 100, c * 100 };
            var inteiros = valores.Select(v => (int)Math.Floor(v)).ToArray();
            foreach (var i in Enumerable.Range(0, 3)
                         .OrderByDescending(i => valores[i] - inteiros[i])
                         .Take(100 - inteiros.Sum()))
                inteiros[i]++;
            return (inteiros[0], inteiros[1], inteiros[2]);
        }

        private static bool EhMataMata(Jogo jogo) =>
            FaseJogoClassifier.Classificar(jogo.Grupo) == FaseCategoria.MataMata;
    }
}
