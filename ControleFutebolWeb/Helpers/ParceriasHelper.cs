namespace ControleFutebolWeb.Helpers
{
    /// <summary>
    /// Parcerias de um jogador: como ele e o time se saem com um companheiro (ou um
    /// trio) em campo, comparado aos jogos do mesmo time em que faltou alguém.
    ///
    /// A diferença "com × sem" tem muito acaso. No estudo que definiu esta conta
    /// (dez/2026, 16 mil duplas da base), a diferença medida em metade dos jogos quase
    /// não se repetia na outra metade. Por isso a ordem não é pela diferença bruta, que
    /// poria no topo quem fez cinco jogos felizes: é pela <see cref="Parceria.Forca"/>,
    /// que desconta amostra pequena, e a tela diz quando o resultado pode ser acaso.
    /// </summary>
    public static class ParceriasHelper
    {
        /// <summary>Minutos lado a lado para o jogo contar como "juntos".</summary>
        public const int MinutosJuntos = 30;

        // Mínimo de jogos de cada lado para a dupla entrar no ranking.
        public const int MinimoCom = 5;
        public const int MinimoSem = 3;

        /// <summary>Jogos de cada lado para a confiança passar de "indício".</summary>
        public const int MinimoSinalForte = 10;

        // Variação normal de jogo para jogo. A do time é a dos pontos (0, 1 ou 3).
        private const double DesvioPontos = 1.3;
        private const double DesvioNotaMinimo = 0.3;

        // Nota do jogador e resultado do time andam juntos (correlação de 0,3 no estudo):
        // somar as duas forças sem descontar isso contaria parte da evidência duas vezes.
        private static readonly double DivisorConjunto = Math.Sqrt(2 * (1 + 0.3));

        /// <summary>Trecho do jogo em que o jogador esteve em campo, em minutos.</summary>
        public readonly record struct Intervalo(int Inicio, int Fim);

        public sealed record JogoDoJogador(
            int JogoId, int TimeId, int Temporada, int GolsPro, int GolsContra,
            double? Nota, int Gols, int Assistencias, Intervalo EmCampo,
            IReadOnlyDictionary<int, Intervalo> Companheiros,
            IReadOnlyDictionary<int, int> GolsJuntos)
        {
            public int Pontos => GolsPro > GolsContra ? 3 : GolsPro == GolsContra ? 1 : 0;
        }

        public sealed record Numeros(
            int Jogos, int JogosComNota, double? Nota, double Participacoes,
            double Pontos, double GolsPro, double GolsContra)
        {
            public double Saldo => GolsPro - GolsContra;
        }

        public enum Confianca { PodeSerAcaso, Indicio, SinalForte }

        /// <param name="Forca">
        /// Quantos desvios a diferença está acima (ou abaixo) do que o acaso explicaria,
        /// juntando nota dele e pontos do time. Null = sem jogos suficientes para comparar.
        /// </param>
        /// <param name="GolsJuntos">Gols em que um marcou e o outro deu a assistência.</param>
        public sealed record Parceria(
            IReadOnlyList<int> Companheiros, Numeros Com, Numeros Sem,
            int Minutos, int GolsJuntos, double? Forca)
        {
            public Confianca Confianca => Math.Abs(Forca ?? 0) switch
            {
                >= 2 when Math.Min(Com.Jogos, Sem.Jogos) >= MinimoSinalForte => Confianca.SinalForte,
                >= 1 => Confianca.Indicio,
                _ => Confianca.PodeSerAcaso,
            };
        }

        public sealed record Ranking(
            IReadOnlyList<Parceria> Melhores, IReadOnlyList<Parceria> Piores,
            IReadOnlyList<Parceria> SemComparacao, IReadOnlyList<Parceria> Todas);

        /// <summary>
        /// Entrada e saída de campo. Null quando ele não jogou. <paramref name="minutos"/>
        /// é null nos jogos sem estatística, em que só a escalação e as trocas informam.
        /// </summary>
        public static Intervalo? EmCampo(bool titular, int? minutos, int? entrou, int? saiu)
        {
            if (minutos is null && !titular && entrou is null) return null;
            if (minutos is <= 0) return null;

            var fimDoJogo = Math.Max(90, minutos ?? 90);
            var inicio = entrou ?? (titular ? 0 : Math.Max(0, 90 - (minutos ?? 90)));
            // Titular que não foi trocado mas jogou menos que o jogo todo: expulsão ou
            // troca que a fonte não registrou.
            var fim = saiu ?? (titular && entrou is null && minutos is < 85 ? minutos.Value : fimDoJogo);
            return new Intervalo(inicio, Math.Max(inicio, fim));
        }

        /// <summary>
        /// Recorta os jogos por time e temporada. Time em que ele não jogou, ou temporada
        /// que não existe naquele time (sobra da escolha anterior), vira "todos" em vez de
        /// deixar a tela vazia. Devolve os filtros que valeram.
        /// </summary>
        public static (List<JogoDoJogador> Jogos, int? TimeId, int? Temporada) Filtrar(
            IReadOnlyCollection<JogoDoJogador> jogos, int? timeId, int? temporada)
        {
            if (!jogos.Any(j => j.TimeId == timeId)) timeId = null;
            var doTime = jogos.Where(j => timeId == null || j.TimeId == timeId).ToList();
            if (!doTime.Any(j => j.Temporada == temporada)) temporada = null;
            return (doTime.Where(j => temporada == null || j.Temporada == temporada).ToList(), timeId, temporada);
        }

        /// <summary>Avalia o jogador com TODOS os companheiros informados em campo.</summary>
        public static Parceria Avaliar(IReadOnlyCollection<JogoDoJogador> jogos, IReadOnlyList<int> companheiros)
        {
            // Só compara dentro do time e da temporada que todos dividiram: os jogos de
            // antes de o companheiro chegar, ou de outro clube, medem outra equipe.
            var elencos = jogos.GroupBy(j => (j.TimeId, j.Temporada))
                .Where(g => companheiros.All(c => g.Any(j => j.Companheiros.ContainsKey(c))))
                .SelectMany(g => g);

            var com = new List<JogoDoJogador>();
            var sem = new List<JogoDoJogador>();
            var minutos = 0;
            foreach (var jogo in elencos)
            {
                if (!companheiros.All(jogo.Companheiros.ContainsKey)) { sem.Add(jogo); continue; }

                var trechos = companheiros.Select(c => jogo.Companheiros[c]).Append(jogo.EmCampo).ToList();
                var juntos = trechos.Min(t => t.Fim) - trechos.Max(t => t.Inicio);
                if (juntos < MinutosJuntos) continue; // pouco tempo: não serve a nenhum dos lados

                com.Add(jogo);
                minutos += juntos;
            }

            var golsJuntos = jogos.Sum(j => companheiros.Sum(c => j.GolsJuntos.GetValueOrDefault(c)));
            return new Parceria(companheiros, Resumir(com), Resumir(sem), minutos, golsJuntos, CalcularForca(com, sem));
        }

        /// <param name="limite">Quantas duplas em cada ponta do ranking.</param>
        public static Ranking Montar(IReadOnlyCollection<JogoDoJogador> jogos, int limite = 5)
        {
            var todas = jogos.SelectMany(j => j.Companheiros.Keys).Distinct()
                .Select(c => Avaliar(jogos, new[] { c }))
                .Where(p => p.Com.Jogos > 0)
                .OrderByDescending(p => p.Com.Jogos).ThenByDescending(p => p.Minutos)
                .ToList();

            return new Ranking(
                todas.Where(p => p.Forca > 0).OrderByDescending(p => p.Forca).Take(limite).ToList(),
                todas.Where(p => p.Forca < 0).OrderBy(p => p.Forca).Take(limite).ToList(),
                // Jogou (quase) sempre com ele: não há "sem" para comparar.
                todas.Where(p => p.Com.Jogos >= MinimoCom && p.Sem.Jogos < MinimoSem).ToList(),
                todas);
        }

        private static Numeros Resumir(IReadOnlyCollection<JogoDoJogador> jogos)
        {
            if (jogos.Count == 0) return new Numeros(0, 0, null, 0, 0, 0, 0);
            var notas = Notas(jogos);
            return new Numeros(jogos.Count, notas.Count, notas.Count > 0 ? notas.Average() : null,
                jogos.Average(j => (double)(j.Gols + j.Assistencias)),
                jogos.Average(j => (double)j.Pontos),
                jogos.Average(j => (double)j.GolsPro),
                jogos.Average(j => (double)j.GolsContra));
        }

        private static List<double> Notas(IEnumerable<JogoDoJogador> jogos) =>
            jogos.Where(j => j.Nota.HasValue).Select(j => j.Nota!.Value).ToList();

        private static double? CalcularForca(List<JogoDoJogador> com, List<JogoDoJogador> sem)
        {
            if (com.Count < MinimoCom || sem.Count < MinimoSem) return null;

            var time = Desvios(com.Average(j => j.Pontos) - sem.Average(j => j.Pontos), DesvioPontos, com.Count, sem.Count);

            var (notasCom, notasSem) = (Notas(com), Notas(sem));
            if (notasCom.Count < MinimoCom || notasSem.Count < MinimoSem) return time;

            var todas = notasCom.Concat(notasSem).ToList();
            var media = todas.Average();
            var desvio = Math.Max(DesvioNotaMinimo, Math.Sqrt(todas.Average(n => (n - media) * (n - media))));
            var dele = Desvios(notasCom.Average() - notasSem.Average(), desvio, notasCom.Count, notasSem.Count);

            return (dele + time) / DivisorConjunto;
        }

        // Diferença entre as médias dividida pela variação esperada só por acaso.
        private static double Desvios(double diferenca, double desvio, int n, int m) =>
            diferenca / (desvio * Math.Sqrt(1.0 / n + 1.0 / m));
    }
}
