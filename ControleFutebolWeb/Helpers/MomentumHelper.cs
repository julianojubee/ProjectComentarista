using System.Text.Json;
using System.Text.RegularExpressions;

namespace ControleFutebolWeb.Helpers
{
    /// <summary>
    /// Curva de momentum da partida (aba Momentum do Pós-jogo): quem estava em cima
    /// a cada minuto, de -100 (visitante pressionando) a +100 (mandante).
    ///
    /// Duas origens, na ordem em que o MomentumJogoService tenta:
    ///  1. o FotMob, que publica a própria curva no matchDetails
    ///     (content.momentum.main.data) — modelo deles, sobre todos os lances;
    ///  2. o lance a lance da ESPN (commentary do resumo da partida): finalizações,
    ///     escanteios, faltas sofridas e impedimentos, cada um com minuto e time —
    ///     curva montada aqui, como a do vídeo abaixo;
    ///  3. a marcação por vídeo do usuário (/MarcacaoVideo/Marcar), para os jogos
    ///     que fonte nenhuma cobre. Aí a curva é montada aqui: cada ação ofensiva
    ///     vale um peso que decai com o tempo, e a diferença entre os dois lados é
    ///     normalizada pelo pico do jogo — mesma leitura da curva do FotMob, que
    ///     também é relativa à partida e não absoluta.
    /// </summary>
    public static class MomentumHelper
    {
        /// <param name="Minuto">Pode ser fracionário: o FotMob põe acréscimo em 45,5 / 90,5.</param>
        public sealed record Ponto(double Minuto, int Valor);

        public sealed record Acao(int Minuto, bool Casa, double Peso);

        /// <summary>
        /// Peso de cada ação da marcação por vídeo (AcoesMarcacaoVideo). Só entra o
        /// que é ameaça de quem ataca; ação defensiva fica de fora porque desarme no
        /// próprio campo não é sinal de que o time estava por cima.
        /// </summary>
        public static readonly IReadOnlyDictionary<string, double> PesoAcao = new Dictionary<string, double>
        {
            ["gol"] = 5,
            ["finalizacao_gol"] = 3,
            ["finalizacao_fora"] = 2,
            ["penalti_sofrido"] = 3,
            ["passe_chave"] = 1.5,
            ["drible_certo"] = 1,
            ["falta_sofrida"] = 0.5,
            ["impedimento"] = 0.5,
        };

        /// <summary>
        /// Peso de cada tipo de lance do commentary da ESPN (play.type.type), na mesma
        /// régua de PesoAcao. Gol entra por prefixo ("goal---header", "goal---free-kick").
        /// Falta é tratada à parte: o time do lance é quem COMETEU, e o peso vai para
        /// quem sofreu.
        /// </summary>
        public static readonly IReadOnlyDictionary<string, double> PesoLanceEspn = new Dictionary<string, double>
        {
            ["shot-on-target"] = 3,
            ["shot-off-target"] = 2,
            ["shot-blocked"] = 2,
            ["shot-hit-woodwork"] = 2.5,
            ["penalty---scored"] = 5,
            ["penalty---missed"] = 3,
            ["penalty---saved"] = 3,
            ["corner-awarded"] = 1.5,
            ["offside"] = 0.5,
        };

        /// <summary>
        /// Ações do commentary da ESPN. <paramref name="ladoDoTime"/> diz se o nome do
        /// time (play.team.displayName) é o mandante; null descarta o lance.
        /// O minuto é o do relógio sem o acréscimo ("45'+2'" → 45), mesma convenção
        /// de Gol.Minuto.
        /// </summary>
        public static List<Acao> AcoesEspn(JsonElement raiz, Func<string?, bool?> ladoDoTime)
        {
            var acoes = new List<Acao>();
            if (!raiz.TryGetProperty("commentary", out var lista) || lista.ValueKind != JsonValueKind.Array) return acoes;

            foreach (var item in lista.EnumerateArray())
            {
                if (!item.TryGetProperty("play", out var lance) || lance.ValueKind != JsonValueKind.Object) continue;

                var tipo = lance.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.Object &&
                           t.TryGetProperty("type", out var tt) && tt.ValueKind == JsonValueKind.String
                    ? tt.GetString() : null;
                if (string.IsNullOrEmpty(tipo)) continue;

                var time = lance.TryGetProperty("team", out var tm) && tm.ValueKind == JsonValueKind.Object &&
                           tm.TryGetProperty("displayName", out var dn) && dn.ValueKind == JsonValueKind.String
                    ? dn.GetString() : null;
                if (ladoDoTime(time) is not bool casa) continue;

                var relogio = lance.TryGetProperty("clock", out var c) && c.ValueKind == JsonValueKind.Object &&
                              c.TryGetProperty("displayValue", out var d) && d.ValueKind == JsonValueKind.String
                    ? d.GetString() : null;
                if (!int.TryParse(Regex.Match(relogio ?? "", @"\d+").Value, out var minuto)) continue;

                if (tipo == "foul")
                    acoes.Add(new Acao(minuto, !casa, PesoAcao["falta_sofrida"]));
                else if (tipo == "goal" || tipo.StartsWith("goal---"))
                    acoes.Add(new Acao(minuto, casa, PesoAcao["gol"]));
                else if (PesoLanceEspn.TryGetValue(tipo, out var peso))
                    acoes.Add(new Acao(minuto, casa, peso));
            }

            return acoes;
        }

        /// <summary>Minutos para o peso de uma ação cair pela metade.</summary>
        public const double MeiaVida = 3;

        /// <summary>
        /// Curva minuto a minuto a partir das ações. Vazia quando não há ação que
        /// pese — "jogo sem lance marcado" não é "jogo equilibrado".
        /// </summary>
        public static List<Ponto> DeAcoes(IEnumerable<Acao> acoes, int duracao = 90)
        {
            var lista = acoes.Where(a => a.Peso > 0 && a.Minuto >= 0).ToList();
            if (lista.Count == 0) return new();
            duracao = Math.Max(duracao, lista.Max(a => a.Minuto));

            var diferencas = new double[duracao + 1];
            for (var m = 0; m <= duracao; m++)
            {
                double casa = 0, visitante = 0;
                foreach (var a in lista)
                {
                    if (a.Minuto > m) continue;
                    var peso = a.Peso * Math.Pow(0.5, (m - a.Minuto) / MeiaVida);
                    if (a.Casa) casa += peso; else visitante += peso;
                }
                diferencas[m] = casa - visitante;
            }

            var pico = diferencas.Max(Math.Abs);
            if (pico <= 0) return new();
            return diferencas
                .Select((d, m) => new Ponto(m, (int)Math.Round(100 * d / pico)))
                .ToList();
        }

        /// <summary>
        /// Curva do matchDetails do FotMob, ou null quando a partida não tem (jogo
        /// sem cobertura ao vivo, ou ainda não começou).
        /// </summary>
        public static List<Ponto>? LerFotMob(JsonElement raiz)
        {
            if (!raiz.TryGetProperty("content", out var conteudo) ||
                conteudo.ValueKind != JsonValueKind.Object ||
                !conteudo.TryGetProperty("momentum", out var momentum) ||
                momentum.ValueKind != JsonValueKind.Object ||
                !momentum.TryGetProperty("main", out var principal) ||
                principal.ValueKind != JsonValueKind.Object ||
                !principal.TryGetProperty("data", out var dados) ||
                dados.ValueKind != JsonValueKind.Array) return null;

            var pontos = new List<Ponto>();
            foreach (var p in dados.EnumerateArray())
            {
                if (!p.TryGetProperty("minute", out var mEl) || mEl.ValueKind != JsonValueKind.Number ||
                    !p.TryGetProperty("value", out var vEl) || vEl.ValueKind != JsonValueKind.Number) continue;
                pontos.Add(new Ponto(mEl.GetDouble(), (int)Math.Clamp(Math.Round(vEl.GetDouble()), -100, 100)));
            }

            // Só o ponto zero (ou nada) é curva vazia: o FotMob publica o bloco antes
            // do apito e só depois vai preenchendo.
            return pontos.Count(p => p.Valor != 0) == 0 ? null : pontos.OrderBy(p => p.Minuto).ToList();
        }

        /// <param name="Casa">Ponto acima da linha: o mandante estava em cima.</param>
        public sealed record Periodo(double Inicio, double Fim, bool Casa);

        /// <summary>
        /// Fatia do domínio de cada lado: área acima da linha sobre a área total.
        /// Devolve o percentual do mandante (0–100), ou null sem curva.
        /// </summary>
        public static int? DominioCasa(IReadOnlyList<Ponto> pontos)
        {
            double casa = pontos.Where(p => p.Valor > 0).Sum(p => p.Valor);
            double total = pontos.Sum(p => Math.Abs(p.Valor));
            return total > 0 ? (int)Math.Round(100 * casa / total) : null;
        }

        /// <summary>
        /// Trechos em que um lado ficou em cima com força (|valor| ≥ <paramref name="limiar"/>)
        /// por pelo menos <paramref name="minimo"/> pontos seguidos — os "momentos de
        /// pressão" que a tela lista embaixo do gráfico. Os mais intensos primeiro.
        /// </summary>
        public static List<Periodo> Periodos(IReadOnlyList<Ponto> pontos, int limiar = 50, int minimo = 3, int maximo = 4)
        {
            var trechos = new List<(Periodo P, double Intensidade)>();
            var i = 0;
            while (i < pontos.Count)
            {
                if (Math.Abs(pontos[i].Valor) < limiar) { i++; continue; }
                var casa = pontos[i].Valor > 0;
                var j = i;
                while (j + 1 < pontos.Count && Math.Abs(pontos[j + 1].Valor) >= limiar && pontos[j + 1].Valor > 0 == casa) j++;
                if (j - i + 1 >= minimo)
                    trechos.Add((new Periodo(pontos[i].Minuto, pontos[j].Minuto, casa),
                        pontos.Skip(i).Take(j - i + 1).Sum(p => Math.Abs(p.Valor))));
                i = j + 1;
            }
            return trechos.OrderByDescending(t => t.Intensidade).Take(maximo)
                .Select(t => t.P).OrderBy(p => p.Inicio).ToList();
        }
    }
}
