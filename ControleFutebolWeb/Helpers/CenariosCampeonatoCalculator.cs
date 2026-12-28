using ControleFutebolWeb.Models;

namespace ControleFutebolWeb.Helpers
{
    /// <summary>
    /// Uma faixa da tabela que interessa: título, vaga continental, permanência.
    /// Tudo vira "terminar até a posição <see cref="PosicaoLimite"/>" — o rebaixamento
    /// é o mesmo cálculo visto do avesso (<see cref="Ruim"/> = ficar FORA da faixa é o problema).
    /// </summary>
    public sealed record MetaCenario(string Codigo, string Rotulo, int PosicaoLimite, bool Ruim);

    public enum StatusCenario
    {
        /// <summary>Termina dentro da faixa em qualquer combinação de resultados.</summary>
        Garantido,
        /// <summary>Não alcança a faixa nem vencendo tudo.</summary>
        Eliminado,
        /// <summary>Vencendo todos os jogos que faltam, garante — não precisa de ninguém.</summary>
        DependeDeSi,
        /// <summary>Ainda alcança, mas só com ajuda (tropeço de rival).</summary>
        DependeDeOutros,
    }

    public class CenarioMetaTime
    {
        /// <summary>Chance (0–1) de terminar até a posição limite, pelo Monte Carlo.</summary>
        public double Probabilidade { get; set; }
        public StatusCenario Status { get; set; }

        /// <summary>
        /// Pontos a mais que bastam para garantir, aconteça o que acontecer com os rivais.
        /// Nulo = não existe conta assim (já garantido, eliminado, ou nem vencendo tudo).
        /// </summary>
        public int? PontosParaGarantir { get; set; }
    }

    public class CenarioTime
    {
        public int TimeId { get; set; }
        public Time? Time { get; set; }
        public int Posicao { get; set; }
        public int Pontos { get; set; }
        public int JogosRestantes { get; set; }
        public int PontosMaximos => Pontos + 3 * JogosRestantes;

        // Faixa matematicamente possível. É conservadora: empate em pontos conta
        // como "pode ficar dos dois lados", porque o desempate ainda não está decidido.
        public int MelhorPosicao { get; set; }
        public int PiorPosicao { get; set; }

        public Dictionary<string, CenarioMetaTime> Metas { get; set; } = new();
    }

    public sealed record DestaqueCenario(string Meta, string Tom, string Texto);

    public class CenariosCampeonato
    {
        public List<MetaCenario> Metas { get; set; } = new();
        public List<CenarioTime> Times { get; set; } = new();
        public List<DestaqueCenario> Destaques { get; set; } = new();
        public int JogosEmAberto { get; set; }
        public int Simulacoes { get; set; }

        /// <summary>
        /// O sorteio usou o ranking de força com xG (<see cref="ForcaTimesCalculator"/>);
        /// false = só os gols marcados e sofridos.
        /// </summary>
        public bool ForcaComXg { get; set; }
    }

    /// <summary>
    /// Cenários de fim de campeonato: quem já é campeão, quem já caiu, quem depende
    /// só de si e quantos pontos bastam — mais a chance de cada desfecho.
    ///
    /// Duas camadas:
    ///  • Matemática (certeza): limites de pontos. Um time está garantido numa faixa se
    ///    nem o pior cenário o tira de lá, e eliminado se nem o melhor o leva. É uma conta
    ///    CONSERVADORA — nunca afirma algo falso, mas pode demorar uma rodada a mais que a
    ///    imprensa para cravar (não explora que dois rivais que se enfrentam não podem
    ///    ambos vencer).
    ///  • Monte Carlo (chance): sorteia os jogos em aberto milhares de vezes com um
    ///    modelo de Poisson. A força dos times vem do ForcaTimesCalculator quando a
    ///    competição tem xG (ver <see cref="CoberturaMinimaXg"/>) e, sem xG, do
    ///    ataque/defesa em gols nos jogos oficiais.
    ///
    /// Os palpites do simulador entram como resultado já acontecido: é assim que o
    /// usuário pergunta "e se o Inter vencer os 4 e o Mirassol perder 2?".
    /// </summary>
    public static class CenariosCampeonatoCalculator
    {
        public const int SimulacoesPadrao = 4000;

        /// <summary>
        /// Fatia dos jogos oficiais que precisa ter xG para o sorteio usar o ranking de
        /// força. A vantagem dele vem do xG: refazendo o Brasileirão 2026, só com gols ele
        /// empatou com o cálculo de ataque/defesa.
        /// </summary>
        public const double CoberturaMinimaXg = 0.5;

        /// <summary>Monta as faixas a partir das zonas cadastradas na competição.</summary>
        public static List<MetaCenario> MetasDaCompeticao(Competicao? competicao, int totalTimes)
        {
            var metas = new List<MetaCenario>();
            if (totalTimes < 2) return metas;

            metas.Add(new MetaCenario("TITULO", "Título", 1, false));

            int topo = competicao?.ZonaTopoVagas ?? 0;
            int topo2 = competicao?.ZonaTopo2Vagas ?? 0;
            int topo3 = competicao?.ZonaTopo3Vagas ?? 0;
            int playoff = competicao?.ZonaPlayoffVagas ?? 0;
            int rebaix = competicao?.ZonaRebaixamentoVagas ?? 0;

            if (topo > 1 && topo < totalTimes)
                metas.Add(new MetaCenario("TOPO", competicao!.ZonaTopoRotulo ?? $"G{topo}", topo, false));

            if (topo2 > 0 && topo + topo2 < totalTimes)
                metas.Add(new MetaCenario("TOPO2", competicao!.ZonaTopo2Rotulo ?? $"G{topo + topo2}", topo + topo2, false));

            var g3 = topo + topo2 + topo3;
            if (topo3 > 0 && g3 < totalTimes)
                metas.Add(new MetaCenario("TOPO3", competicao!.ZonaTopo3Rotulo ?? $"G{g3}", g3, false));

            if (playoff > 0 && totalTimes - rebaix - playoff >= 1)
                metas.Add(new MetaCenario("PLAYOFF", "Playoff", totalTimes - rebaix - playoff, true));

            if (rebaix > 0 && totalTimes - rebaix >= 1)
                metas.Add(new MetaCenario("REBAIX", "Rebaixamento", totalTimes - rebaix, true));

            return metas;
        }

        /// <param name="tabela">Classificação atual, já ordenada (oficial + palpites).</param>
        /// <param name="jogosEmAberto">Jogos sem resultado nem palpite: (casa, visitante).</param>
        /// <param name="jogosOficiais">Jogos com placar oficial — base da força dos times.</param>
        /// <param name="criterios">Critérios de desempate da competição.</param>
        public static CenariosCampeonato Calcular(
            IReadOnlyList<Classificacao> tabela,
            IReadOnlyList<(int CasaId, int VisitanteId)> jogosEmAberto,
            IReadOnlyList<Jogo> jogosOficiais,
            IReadOnlyList<MetaCenario> metas,
            IReadOnlyList<string>? criterios = null,
            int simulacoes = SimulacoesPadrao,
            int semente = 20261105)
        {
            var n = tabela.Count;
            var indice = new Dictionary<int, int>();
            for (int i = 0; i < n; i++) indice[tabela[i].TimeId] = i;

            // Só jogos entre times da tabela — um jogo com time fora dela não muda nada aqui.
            var jogos = jogosEmAberto
                .Where(j => indice.ContainsKey(j.CasaId) && indice.ContainsKey(j.VisitanteId) && j.CasaId != j.VisitanteId)
                .Select(j => (Casa: indice[j.CasaId], Vis: indice[j.VisitanteId]))
                .ToList();

            var restantes = new int[n];
            foreach (var (c, v) in jogos) { restantes[c]++; restantes[v]++; }

            // Jogos que faltam entre cada par — para tirar do rival os pontos que ele só
            // faria em cima do time que está "vencendo tudo".
            var confrontos = new int[n, n];
            foreach (var (c, v) in jogos) { confrontos[c, v]++; confrontos[v, c]++; }

            var pts = tabela.Select(t => t.Pontos).ToArray();
            var max = Enumerable.Range(0, n).Select(i => pts[i] + 3 * restantes[i]).ToArray();

            var resultado = new CenariosCampeonato
            {
                Metas = metas.ToList(),
                JogosEmAberto = jogos.Count,
            };

            var acabou = jogos.Count == 0;

            for (int i = 0; i < n; i++)
            {
                var ct = new CenarioTime
                {
                    TimeId = tabela[i].TimeId,
                    Time = tabela[i].Time,
                    Posicao = tabela[i].Posicao,
                    Pontos = pts[i],
                    JogosRestantes = restantes[i],
                };

                if (acabou)
                {
                    // Sem jogo em aberto a tabela é a final, desempate incluso.
                    ct.MelhorPosicao = ct.PiorPosicao = tabela[i].Posicao;
                }
                else
                {
                    // À frente com certeza: já tem mais do que eu posso chegar.
                    int certosAcima = 0, possiveisAcima = 0, acimaSeEuVencerTudo = 0;
                    for (int j = 0; j < n; j++)
                    {
                        if (j == i) continue;
                        if (pts[j] > max[i]) certosAcima++;
                        if (max[j] >= pts[i]) possiveisAcima++;
                        if (max[j] - 3 * confrontos[i, j] >= max[i]) acimaSeEuVencerTudo++;
                    }
                    ct.MelhorPosicao = 1 + certosAcima;
                    ct.PiorPosicao = 1 + possiveisAcima;

                    foreach (var meta in metas)
                    {
                        var cm = new CenarioMetaTime();
                        if (ct.PiorPosicao <= meta.PosicaoLimite) cm.Status = StatusCenario.Garantido;
                        else if (ct.MelhorPosicao > meta.PosicaoLimite) cm.Status = StatusCenario.Eliminado;
                        else if (1 + acimaSeEuVencerTudo <= meta.PosicaoLimite) cm.Status = StatusCenario.DependeDeSi;
                        else cm.Status = StatusCenario.DependeDeOutros;

                        if (cm.Status is StatusCenario.DependeDeSi or StatusCenario.DependeDeOutros)
                            cm.PontosParaGarantir = PontosParaGarantir(i, meta.PosicaoLimite, pts, max);

                        ct.Metas[meta.Codigo] = cm;
                    }
                    resultado.Times.Add(ct);
                    continue;
                }

                foreach (var meta in metas)
                {
                    var dentro = ct.Posicao <= meta.PosicaoLimite;
                    ct.Metas[meta.Codigo] = new CenarioMetaTime
                    {
                        Status = dentro ? StatusCenario.Garantido : StatusCenario.Eliminado,
                        Probabilidade = dentro ? 1 : 0,
                    };
                }
                resultado.Times.Add(ct);
            }

            if (!acabou && metas.Count > 0 && simulacoes > 0)
            {
                MonteCarlo(resultado, tabela, jogos, jogosOficiais, metas, criterios, simulacoes, semente);
                resultado.Simulacoes = simulacoes;
            }

            // Certeza matemática manda sobre o sorteio: 4000 sorteios podem não cair
            // no único caminho de 0,01%, mas aí o número tem de dizer 0% / 100% com razão.
            foreach (var ct in resultado.Times)
                foreach (var cm in ct.Metas.Values)
                {
                    if (cm.Status == StatusCenario.Garantido) cm.Probabilidade = 1;
                    else if (cm.Status == StatusCenario.Eliminado) cm.Probabilidade = 0;
                    else cm.Probabilidade = Math.Clamp(cm.Probabilidade, 0.0005, 0.9995);
                }

            resultado.Destaques = MontarDestaques(resultado);
            return resultado;
        }

        /// <summary>
        /// Menor ganho de pontos que garante a faixa contra o pior cenário: o time precisa
        /// passar do teto do rival que fecha a faixa. Conta "suficiente", não "necessária".
        /// </summary>
        private static int? PontosParaGarantir(int i, int limite, int[] pts, int[] max)
        {
            var tetosRivais = max.Where((_, j) => j != i).OrderByDescending(x => x).ToList();
            var alvo = tetosRivais.Count >= limite ? tetosRivais[limite - 1] + 1 : 0;
            var falta = Math.Max(0, alvo - pts[i]);
            return pts[i] + falta <= max[i] ? falta : null;
        }

        // ── Monte Carlo ──────────────────────────────────────────────────────

        private static void MonteCarlo(
            CenariosCampeonato resultado,
            IReadOnlyList<Classificacao> tabela,
            List<(int Casa, int Vis)> jogos,
            IReadOnlyList<Jogo> jogosOficiais,
            IReadOnlyList<MetaCenario> metas,
            IReadOnlyList<string>? criterios,
            int simulacoes, int semente)
        {
            var n = tabela.Count;
            var lambdas = GolsEsperados(resultado, tabela, jogos, jogosOficiais);

            var baseP = tabela.Select(t => t.Pontos).ToArray();
            var baseV = tabela.Select(t => t.Vitorias).ToArray();
            var baseGp = tabela.Select(t => t.GolsPro).ToArray();
            var baseGc = tabela.Select(t => t.GolsContra).ToArray();

            var p = new int[n]; var v = new int[n]; var gp = new int[n]; var gc = new int[n];
            var sorteio = new double[n];
            var ordem = new int[n];
            var contagem = new int[metas.Count, n];

            // Só os critérios que se resolvem com números da linha; confronto direto e
            // cartões viram sorteio — no agregado de milhares de cenários pouco importa.
            var chaves = (criterios ?? CriteriosDesempateHelper.Padrao)
                .Where(c => c is CriteriosDesempateHelper.Vitorias or CriteriosDesempateHelper.SaldoGols
                            or CriteriosDesempateHelper.GolsPro or CriteriosDesempateHelper.GolsContra)
                .ToArray();

            var rnd = new Random(semente);

            int Comparar(int a, int b)
            {
                if (p[a] != p[b]) return p[b].CompareTo(p[a]);
                foreach (var c in chaves)
                {
                    int r = c switch
                    {
                        CriteriosDesempateHelper.Vitorias => v[b].CompareTo(v[a]),
                        CriteriosDesempateHelper.SaldoGols => (gp[b] - gc[b]).CompareTo(gp[a] - gc[a]),
                        CriteriosDesempateHelper.GolsPro => gp[b].CompareTo(gp[a]),
                        CriteriosDesempateHelper.GolsContra => gc[a].CompareTo(gc[b]),
                        _ => 0,
                    };
                    if (r != 0) return r;
                }
                return sorteio[a].CompareTo(sorteio[b]);
            }

            for (int s = 0; s < simulacoes; s++)
            {
                Array.Copy(baseP, p, n); Array.Copy(baseV, v, n);
                Array.Copy(baseGp, gp, n); Array.Copy(baseGc, gc, n);

                for (int k = 0; k < jogos.Count; k++)
                {
                    var (c, f) = jogos[k];
                    var gc1 = Poisson(rnd, lambdas[k].Casa);
                    var gf1 = Poisson(rnd, lambdas[k].Vis);
                    gp[c] += gc1; gc[c] += gf1; gp[f] += gf1; gc[f] += gc1;
                    if (gc1 > gf1) { p[c] += 3; v[c]++; }
                    else if (gc1 < gf1) { p[f] += 3; v[f]++; }
                    else { p[c]++; p[f]++; }
                }

                for (int i = 0; i < n; i++) { ordem[i] = i; sorteio[i] = rnd.NextDouble(); }
                Array.Sort(ordem, Comparar);

                for (int pos = 0; pos < n; pos++)
                    for (int m = 0; m < metas.Count; m++)
                        if (pos + 1 <= metas[m].PosicaoLimite) contagem[m, ordem[pos]]++;
            }

            for (int i = 0; i < n; i++)
                for (int m = 0; m < metas.Count; m++)
                    resultado.Times[i].Metas[metas[m].Codigo].Probabilidade = contagem[m, i] / (double)simulacoes;
        }

        /// <summary>Gols esperados de cada lado nos jogos em aberto, na ordem de <paramref name="jogos"/>.</summary>
        private static (double Casa, double Vis)[] GolsEsperados(
            CenariosCampeonato resultado, IReadOnlyList<Classificacao> tabela,
            List<(int Casa, int Vis)> jogos, IReadOnlyList<Jogo> jogosOficiais)
        {
            var idsTabela = tabela.Select(t => t.TimeId).ToHashSet();
            var ranking = ForcaTimesCalculator.Calcular(jogosOficiais
                .Where(j => idsTabela.Contains(j.TimeCasaId) && idsTabela.Contains(j.TimeVisitanteId)));

            resultado.ForcaComXg = ranking.Jogos > 0
                && ranking.JogosComXg >= CoberturaMinimaXg * ranking.Jogos;

            if (resultado.ForcaComXg)
                return jogos
                    .Select(j => ranking.Prever(tabela[j.Casa].TimeId, tabela[j.Vis].TimeId))
                    .Select(p => (p.GolsCasa, p.GolsVisitante))
                    .ToArray();

            var forca = Forca.Calcular(tabela, jogosOficiais);
            return jogos
                .Select(j => (
                    forca.MediaCasa * forca.Ataque[j.Casa] * forca.Defesa[j.Vis],
                    forca.MediaFora * forca.Ataque[j.Vis] * forca.Defesa[j.Casa]))
                .ToArray();
        }

        private static int Poisson(Random rnd, double lambda)
        {
            var limite = Math.Exp(-lambda);
            int k = 0;
            double prod = rnd.NextDouble();
            while (prod > limite) { k++; prod *= rnd.NextDouble(); }
            return k;
        }

        /// <summary>
        /// Força de ataque e defesa relativa à média da liga, nos jogos oficiais. Encolhida
        /// para a média com alguns jogos "fantasma" para o começo de temporada não
        /// transformar um 4 a 0 na rodada 1 em favoritismo absoluto.
        /// </summary>
        private sealed class Forca
        {
            public double MediaCasa, MediaFora;
            public double[] Ataque = Array.Empty<double>();
            public double[] Defesa = Array.Empty<double>();

            private const double JogosFantasma = 6;

            public static Forca Calcular(IReadOnlyList<Classificacao> tabela, IReadOnlyList<Jogo> oficiais)
            {
                var n = tabela.Count;
                var idx = new Dictionary<int, int>();
                for (int i = 0; i < n; i++) idx[tabela[i].TimeId] = i;

                var validos = oficiais
                    .Where(j => j.PlacarCasa.HasValue && j.PlacarVisitante.HasValue
                                && idx.ContainsKey(j.TimeCasaId) && idx.ContainsKey(j.TimeVisitanteId))
                    .ToList();

                double golsCasa = validos.Sum(j => j.PlacarCasa!.Value);
                double golsFora = validos.Sum(j => j.PlacarVisitante!.Value);

                // Padrão de liga de futebol (≈1,45 x 1,10) misturado aos dados reais.
                const double PadraoCasa = 1.45, PadraoFora = 1.10, PesoPadrao = 20;
                var f = new Forca
                {
                    MediaCasa = (golsCasa + PadraoCasa * PesoPadrao) / (validos.Count + PesoPadrao),
                    MediaFora = (golsFora + PadraoFora * PesoPadrao) / (validos.Count + PesoPadrao),
                    Ataque = new double[n],
                    Defesa = new double[n],
                };
                var media = (f.MediaCasa + f.MediaFora) / 2;

                var pro = new double[n]; var contra = new double[n]; var jogos = new int[n];
                foreach (var j in validos)
                {
                    int c = idx[j.TimeCasaId], v = idx[j.TimeVisitanteId];
                    pro[c] += j.PlacarCasa!.Value; contra[c] += j.PlacarVisitante!.Value; jogos[c]++;
                    pro[v] += j.PlacarVisitante!.Value; contra[v] += j.PlacarCasa!.Value; jogos[v]++;
                }

                for (int i = 0; i < n; i++)
                {
                    f.Ataque[i] = (pro[i] + JogosFantasma * media) / (jogos[i] + JogosFantasma) / media;
                    f.Defesa[i] = (contra[i] + JogosFantasma * media) / (jogos[i] + JogosFantasma) / media;
                }
                return f;
            }
        }

        // ── Frases ───────────────────────────────────────────────────────────

        private static List<DestaqueCenario> MontarDestaques(CenariosCampeonato c)
        {
            var lista = new List<DestaqueCenario>();
            if (c.Times.Count == 0) return lista;

            string Nome(CenarioTime t) => t.Time?.Nome ?? $"#{t.TimeId}";
            string Jogos(int q) => q == 1 ? "o jogo que falta" : $"os {q} jogos que faltam";
            string Pts(int q) => q == 1 ? "+1 ponto" : $"+{q} pontos";
            string Juntar(IEnumerable<string> nomes)
            {
                var l = nomes.ToList();
                return l.Count <= 1 ? string.Join("", l) : string.Join(", ", l.Take(l.Count - 1)) + " e " + l[^1];
            }

            foreach (var meta in c.Metas)
            {
                var status = c.Times.Select(t => (Time: t, Cm: t.Metas[meta.Codigo])).ToList();
                var garantidos = status.Where(s => s.Cm.Status == StatusCenario.Garantido).Select(s => s.Time).ToList();
                var eliminados = status.Where(s => s.Cm.Status == StatusCenario.Eliminado).Select(s => s.Time).ToList();
                var abertos = status
                    .Where(s => s.Cm.Status is StatusCenario.DependeDeSi or StatusCenario.DependeDeOutros)
                    .ToList();

                if (meta.Codigo == "TITULO")
                {
                    if (garantidos.Count > 0)
                    {
                        lista.Add(new(meta.Rotulo, "ouro", $"{Nome(garantidos[0])} é campeão matematicamente."));
                        continue;
                    }
                    var porChance = abertos.OrderByDescending(a => a.Cm.Probabilidade).ToList();
                    if (porChance.Count > 6)
                        lista.Add(new(meta.Rotulo, "neutro",
                            $"{porChance.Count} times ainda podem ser campeões. Favoritos: " +
                            Juntar(porChance.Take(3).Select(a => $"{Nome(a.Time)} ({a.Cm.Probabilidade * 100:0}%)")) + "."));
                    else if (porChance.Count > 1)
                        lista.Add(new(meta.Rotulo, "neutro", $"Ainda brigam pelo título: {Juntar(porChance.Select(a => Nome(a.Time)))}."));
                    foreach (var a in porChance.Where(a => RetaFinal(a.Time)).Take(4))
                        lista.Add(new(meta.Rotulo, "ouro", FraseAberto(a.Time, a.Cm, "é campeão", Nome, Jogos, Pts)));
                    continue;
                }

                if (!meta.Ruim)
                {
                    // A segunda e a terceira zona são cumulativas ("até o G6", "até o G12"):
                    // quem já garantiu a zona de cima também está dentro delas, mas não vai
                    // para lá (na Série B quem subiu direto não joga o playoff; no Brasileirão
                    // quem tem Libertadores não vai à Sul-Americana) — sai da frase.
                    if (meta.Codigo is "TOPO2" or "TOPO3")
                    {
                        var acima = c.Metas.TakeWhile(m => m != meta).LastOrDefault(m => !m.Ruim);
                        if (acima != null)
                            garantidos = garantidos.Where(t => t.Metas[acima.Codigo].Status != StatusCenario.Garantido).ToList();
                    }
                    if (garantidos.Count > 0)
                        lista.Add(new(meta.Rotulo, "ok", $"Já garantidos ({meta.Rotulo}): {Juntar(garantidos.Select(Nome))}."));
                    foreach (var a in abertos.Where(a => a.Cm.Probabilidade >= 0.01 && RetaFinal(a.Time)).OrderBy(a => a.Time.Posicao).Take(8))
                        lista.Add(new(meta.Rotulo, "neutro", FraseAberto(a.Time, a.Cm, "garante a vaga", Nome, Jogos, Pts)));
                    continue;
                }

                // Faixa ruim (Z / playoff): ficar fora da faixa "boa" é cair.
                var verbo = meta.Codigo == "REBAIX" ? "rebaixado" : "no playoff";

                // A faixa do playoff é "playoff ou pior": quem já caiu direto não está
                // "no playoff" — sai da frase, que fica só com quem vai disputá-lo.
                if (meta.Codigo == "PLAYOFF" && c.Metas.Any(m => m.Codigo == "REBAIX"))
                    eliminados = eliminados.Where(t => t.Metas["REBAIX"].Status != StatusCenario.Eliminado).ToList();
                if (eliminados.Count > 0)
                    lista.Add(new(meta.Rotulo, "ruim",
                        eliminados.Count == 1
                            ? $"{Nome(eliminados[0])} está {verbo} matematicamente."
                            : $"{Juntar(eliminados.Select(Nome))} estão {(meta.Codigo == "REBAIX" ? "rebaixados" : "no playoff")} matematicamente."));

                foreach (var a in abertos.Where(a => RetaFinal(a.Time)).OrderByDescending(a => a.Time.Posicao))
                {
                    if (a.Cm.Probabilidade >= 0.999 && a.Time.Posicao <= meta.PosicaoLimite - 3) continue;
                    lista.Add(new(meta.Rotulo, a.Time.Posicao > meta.PosicaoLimite ? "ruim" : "neutro",
                        FraseAberto(a.Time, a.Cm, meta.Codigo == "REBAIX" ? "escapa do rebaixamento" : "escapa do playoff", Nome, Jogos, Pts)));
                }

                var livres = garantidos.Count;
                if (livres > 0 && livres < c.Times.Count)
                    lista.Add(new(meta.Rotulo, "ok",
                        $"{livres} {(livres == 1 ? "time já não pode" : "times já não podem")} mais {(meta.Codigo == "REBAIX" ? "cair" : "ir ao playoff")}."));
            }

            return lista;
        }

        // "Garante com +74 pontos" na rodada 13 é verdade, mas não diz nada: as contas
        // time a time só aparecem quando faltam poucos jogos.
        private const int JogosRetaFinal = 10;
        private static bool RetaFinal(CenarioTime t) => t.JogosRestantes <= JogosRetaFinal;

        private static string FraseAberto(CenarioTime t, CenarioMetaTime cm, string objetivo,
            Func<CenarioTime, string> nome, Func<int, string> jogos, Func<int, string> pts)
        {
            if (cm.PontosParaGarantir is int falta && falta < 3 * t.JogosRestantes)
            {
                var vitorias = (int)Math.Ceiling(falta / 3.0);
                var extra = vitorias > 0 && vitorias < t.JogosRestantes
                    ? $" ({vitorias} {(vitorias == 1 ? "vitória" : "vitórias")} em {t.JogosRestantes})"
                    : "";
                return $"{nome(t)} {objetivo} com {pts(falta)}{extra}, aconteça o que acontecer.";
            }

            if (cm.Status == StatusCenario.DependeDeSi)
                return $"{nome(t)} {objetivo} se vencer {jogos(t.JogosRestantes)}.";

            return $"{nome(t)} não depende só de si: vencendo tudo chega a {t.PontosMaximos} pts e precisa de tropeço dos rivais.";
        }
    }
}
