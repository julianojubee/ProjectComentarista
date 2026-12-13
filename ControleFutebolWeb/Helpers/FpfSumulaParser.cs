using System.Text.RegularExpressions;
using UglyToad.PdfPig;

namespace ControleFutebolWeb.Helpers
{
    /// <summary>
    /// Leitura da súmula oficial da Federação Paulista de Futebol (PDF de texto,
    /// conteudo.fpf.org.br/sumulas/{ano}/{categoria}{campeonato}/{numero}.pdf).
    ///
    /// Lê só o que nenhuma outra fonte do Paulistão Feminino publica:
    ///   - "Relação de Jogadores": duas colunas lado a lado (mandante à esquerda), uma
    ///     linha por atleta com Nº, nome completo, T/R (titular/reserva), P/A e registro;
    ///   - "Substituições": equipe, Nº e nome de quem saiu, Nº e nome de quem entrou,
    ///     tempo e sigla do período. O nome vem cortado ("Tamires Cassia Dias de Britt..."),
    ///     então quem conta é o número da camisa, que casa com a relação de jogadores.
    ///
    /// O PDF não tem tabela de verdade: são palavras soltas com posição. As linhas saem
    /// agrupando palavras de altura parecida (o registro às vezes fica um ponto acima do
    /// resto da linha) e as colunas, pela posição dos cabeçalhos.
    /// </summary>
    public static class FpfSumulaParser
    {
        /// <summary>Palavra da página. Y cresce para cima, como no PDF.</summary>
        public record Palavra(string Texto, double X, double Y);

        public record JogadoraSumula(int Numero, string Nome, bool Titular);

        /// <param name="Minuto">Minuto do jogo; intervalo = 46, acréscimo = fim do tempo (45 ou 90).</param>
        public record SubstituicaoSumula(bool Mandante, int NumeroSaiu, int NumeroEntrou, int Minuto);

        /// <param name="Data">Data do jogo como a súmula escreve ("22/11/2026"); null se não achou.</param>
        public record Sumula(
            string? Data, string Mandante, string Visitante,
            List<JogadoraSumula> JogadorasMandante, List<JogadoraSumula> JogadorasVisitante,
            List<SubstituicaoSumula> Substituicoes);

        public static Sumula? Ler(byte[] pdf)
        {
            using var doc = PdfDocument.Open(pdf);
            var paginas = doc.GetPages()
                .Select(p => p.GetWords()
                    .Select(w => new Palavra(w.Text, w.BoundingBox.Left, w.BoundingBox.Bottom))
                    .ToList())
                .ToList();
            return Ler(paginas);
        }

        public static Sumula? Ler(IReadOnlyList<IReadOnlyList<Palavra>> paginas)
        {
            // Página após página, de cima para baixo: a relação de jogadores e as
            // substituições podem atravessar a quebra de página.
            var linhas = paginas.SelectMany(Linhas).ToList();

            var iRelacao = linhas.FindIndex(l => Texto(l).StartsWith("Relação de Jogadores", StringComparison.Ordinal));
            if (iRelacao < 0 || iRelacao + 2 >= linhas.Count) return null;

            // Cabeçalho "Nº Nome Completo do Jogador T/R P/A Registro" duas vezes: o
            // segundo "Nº" é onde começa a coluna do visitante.
            var iCabecalho = linhas.FindIndex(iRelacao, l => l.Count(p => p.Texto == "Nº") == 2 && l.Any(p => p.Texto == "T/R"));
            if (iCabecalho < 0) return null;
            var corte = linhas[iCabecalho].Where(p => p.Texto == "Nº").Max(p => p.X) - 8;

            // Os nomes dos times ficam entre o título e o cabeçalho.
            var nomes = linhas[iCabecalho - 1];
            var mandante = Juntar(nomes.Where(p => p.X < corte));
            var visitante = Juntar(nomes.Where(p => p.X >= corte));
            if (mandante.Length == 0 || visitante.Length == 0) return null;

            var daCasa = new List<JogadoraSumula>();
            var deFora = new List<JogadoraSumula>();
            var i = iCabecalho + 1;
            for (; i < linhas.Count; i++)
            {
                var texto = Texto(linhas[i]);
                if (texto.StartsWith("T = Titular", StringComparison.Ordinal)) break;
                if (LerJogadora(Juntar(linhas[i].Where(p => p.X < corte))) is { } c) daCasa.Add(c);
                if (LerJogadora(Juntar(linhas[i].Where(p => p.X >= corte))) is { } f) deFora.Add(f);
            }

            var substituicoes = new List<SubstituicaoSumula>();
            for (; i < linhas.Count; i++)
            {
                var cab = linhas[i];
                if (!(cab.Any(p => p.Texto == "Saiu") && cab.Any(p => p.Texto == "Entrou") &&
                      cab.Any(p => p.Texto == "Tempo"))) continue;

                var colunas = ColunasSubstituicao(cab);
                if (colunas == null) continue;

                for (var j = i + 1; j < linhas.Count; j++)
                {
                    var s = LerSubstituicao(linhas[j], colunas.Value, mandante, visitante);
                    if (s == null) break;
                    substituicoes.Add(s);
                    i = j;
                }
            }

            // "Data: 22/11/2026 Horário: 11:00 Estádio: ..."
            var data = linhas.Select(Texto)
                .Select(t => Regex.Match(t, @"^Data:\s*(\d{2}/\d{2}/\d{4})"))
                .FirstOrDefault(m => m.Success)?.Groups[1].Value;

            return new Sumula(data, mandante, visitante, daCasa, deFora, substituicoes);
        }

        // "10 Gabriela Maria Zanotti Demoner T P 636697/26" — o nome pode terminar numa
        // letra solta quando a súmula corta ("Karol Stefani Bermudez da Costa M").
        private static readonly Regex LinhaJogadora = new(
            @"^(\d{1,3})\s+(.+?)\s+([TR])\s+[PA](?:\s+\d+/\d+)?$", RegexOptions.Compiled);

        private static JogadoraSumula? LerJogadora(string texto)
        {
            var m = LinhaJogadora.Match(texto);
            return m.Success
                ? new JogadoraSumula(int.Parse(m.Groups[1].Value), m.Groups[2].Value.Trim(), m.Groups[3].Value == "T")
                : null;
        }

        private record struct Colunas(double NumSaiu, double Saiu, double NumEntrou, double Entrou, double Tempo, double Sigla);

        /// <summary>
        /// Início de cada coluna pelo cabeçalho "Equipe Nº Saiu Nº Entrou Tempo Sigla",
        /// que é alinhado à esquerda como os dados; a folga cobre o número de um dígito,
        /// que vem dois pontos mais à direita que o de dois.
        /// </summary>
        private static Colunas? ColunasSubstituicao(List<Palavra> cab)
        {
            var nums = cab.Where(p => p.Texto == "Nº").OrderBy(p => p.X).ToList();
            var saiu = cab.FirstOrDefault(p => p.Texto == "Saiu");
            var entrou = cab.FirstOrDefault(p => p.Texto == "Entrou");
            var tempo = cab.FirstOrDefault(p => p.Texto == "Tempo");
            var sigla = cab.FirstOrDefault(p => p.Texto == "Sigla");
            if (nums.Count != 2 || saiu == null || entrou == null || tempo == null || sigla == null) return null;

            return new Colunas(nums[0].X - 6, saiu.X - 3, nums[1].X - 6, entrou.X - 3, tempo.X - 8, sigla.X - 6);
        }

        private static SubstituicaoSumula? LerSubstituicao(
            List<Palavra> linha, Colunas c, string mandante, string visitante)
        {
            string Entre(double de, double ate) => Juntar(linha.Where(p => p.X >= de && p.X < ate));

            var equipe = Entre(double.MinValue, c.NumSaiu);
            if (!int.TryParse(Entre(c.NumSaiu, c.Saiu), out var numSaiu) ||
                !int.TryParse(Entre(c.NumEntrou, c.Entrou), out var numEntrou)) return null;

            bool ehMandante;
            if (MesmoTime(equipe, mandante)) ehMandante = true;
            else if (MesmoTime(equipe, visitante)) ehMandante = false;
            else return null;

            var minuto = Minuto(Entre(c.Tempo, c.Sigla), Entre(c.Sigla, double.MaxValue));
            return minuto == null ? null : new SubstituicaoSumula(ehMandante, numSaiu, numEntrou, minuto.Value);
        }

        /// <summary>
        /// "57:00" + 2T = 57 (o tempo já é o do jogo, não do período); "+ 7" + 2T = 90 e
        /// + 1T = 45 (acréscimo vai para o fim do tempo, como nas outras fontes);
        /// "-" + INT = 46 (troca no intervalo, como a api-football registra).
        /// </summary>
        internal static int? Minuto(string tempo, string sigla)
        {
            if (sigla == "INT") return 46;

            var m = Regex.Match(tempo, @"^(\d{1,3}):\d{2}$");
            if (m.Success) return int.Parse(m.Groups[1].Value);

            if (tempo.StartsWith('+'))
                return sigla switch { "1T" => 45, "2T" => 90, "1P" => 105, "2P" => 120, _ => null };

            return null;
        }

        private static bool MesmoTime(string a, string b) =>
            NomeJogadorHelper.Normalizar(a) == NomeJogadorHelper.Normalizar(b);

        // ── Linhas ──────────────────────────────────────────────────────────

        /// <summary>
        /// Agrupa as palavras em linhas, de cima para baixo. Tolerância de 3 pontos: o
        /// registro da jogadora sai um ponto acima do nome, e uma linha da tabela fica a
        /// ~13 pontos da seguinte.
        /// </summary>
        private static IEnumerable<List<Palavra>> Linhas(IReadOnlyList<Palavra> pagina)
        {
            List<Palavra>? atual = null;
            double y = 0;
            foreach (var p in pagina.OrderByDescending(p => p.Y))
            {
                if (atual == null || y - p.Y > 3)
                {
                    if (atual != null) yield return atual.OrderBy(x => x.X).ToList();
                    atual = new List<Palavra>();
                    y = p.Y;
                }
                atual.Add(p);
            }
            if (atual != null) yield return atual.OrderBy(x => x.X).ToList();
        }

        private static string Texto(List<Palavra> linha) => Juntar(linha);

        private static string Juntar(IEnumerable<Palavra> palavras) =>
            string.Join(' ', palavras.OrderBy(p => p.X).Select(p => p.Texto)).Trim();
    }
}
