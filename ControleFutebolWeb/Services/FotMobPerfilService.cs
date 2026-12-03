using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using ControleFutebolWeb.Models.ViewModels;

namespace ControleFutebolWeb.Services
{
    /// <summary>
    /// Monta a tela de estatísticas avançadas de um jogador com o que o FotMob publica
    /// na página dele (fotmob.com/players/{id}).
    ///
    /// SÓ EXIBE — não grava nada. Toda a informação daqui vive na requisição e morre
    /// com ela. Isso não é economia de esquema: é o que garante que nenhum número do
    /// FotMob possa divergir de um número nosso guardado em outro lugar, porque não
    /// existe número nosso guardado a partir daqui. A única coisa persistida no fluxo
    /// todo é Jogador.IdFotMob, que é o endereço, não o dado.
    ///
    /// A chamada acontece quando o usuário clica, nunca antes — a tela do jogador
    /// carrega sem tocar no FotMob.
    ///
    /// O QUE FICA DE FORA, DE PROPÓSITO:
    ///
    /// 1. A nota do jogador (FotMob rating), tanto a da temporada quanto a de cada
    ///    jogo. É a mesma decisão da importação (ver FotMobService): é a opinião do
    ///    modelo deles, e exibi-la ao lado da nota do site significaria mostrar dois
    ///    julgamentos concorrentes sobre a mesma partida. No jogo Al-Duhail 2x0
    ///    Al-Sailiya o site dá 10,0 ao Edmílson e o FotMob dá 9,39 — os dois estão
    ///    "certos" nas suas réguas, e o produto aqui é a régua do site.
    ///
    /// 2. O cabeçalho de identificação (nome, altura, nacionalidade, clube). O cadastro
    ///    já diverge hoje — o nosso diz 182 cm e Brasil, o deles diz 181 cm e Catar — e
    ///    repeti-lo faria o mesmo jogador aparecer com dados diferentes em duas telas do
    ///    próprio sistema. Quem chega aqui veio da página do jogador e já sabe quem é.
    ///
    /// Em compensação entra tudo que é só deles e não temos como calcular: xG, xGOT,
    /// xA e o percentil de cada métrica contra os outros jogadores da liga.
    /// </summary>
    public class FotMobPerfilService
    {
        private readonly FotMobService _fotmob;
        private readonly ILogger<FotMobPerfilService> _logger;

        public FotMobPerfilService(FotMobService fotmob, ILogger<FotMobPerfilService> logger)
        {
            _fotmob = fotmob;
            _logger = logger;
        }

        /// <param name="temporadaId">
        /// O "entryId" da temporada (ex.: "1-1"), como vem em statSeasons. NÃO é o ano:
        /// é um identificador opaco do FotMob que combina temporada e competição, e é a
        /// única forma aceita por playerStats. Null carrega a primeira da lista, que é a
        /// mais recente.
        /// </param>
        public async Task<EstatisticasAvancadasViewModel> MontarAsync(
            long idFotMob, string? temporadaId, CancellationToken ct = default)
        {
            var vm = new EstatisticasAvancadasViewModel { IdFotMob = idFotMob };

            using var perfil = await _fotmob.BuscarPerfilJogadorAsync(idFotMob, ct);
            if (perfil == null)
            {
                vm.Erro = "O FotMob não respondeu os dados deste jogador.";
                return vm;
            }

            var raiz = perfil.RootElement;

            vm.NomeNoFotMob = Texto(raiz, "name");
            vm.PosicaoPrincipal = PosicaoPrincipal(raiz);
            vm.Temporadas = LerTemporadas(raiz).ToList();
            vm.ValorDeMercado = ValorAtual(raiz);
            vm.Carreira = LerCarreira(raiz).ToList();
            vm.TemporadasCarreira = LerTemporadasDaCarreira(raiz).ToList();
            vm.Titulos = LerTitulos(raiz).ToList();
            vm.Jogos = LerJogos(raiz).ToList();
            vm.Situacao = LerLesao(raiz);

            // Sem competição escolhida usa a primeira da temporada mais recente, que é
            // a ordem em que a fonte já devolve. Jogador sem nenhuma não tem o bloco de
            // desempenho, mas o resto da tela continua valendo.
            var escolhida = vm.Temporadas
                .SelectMany(t => t.Competicoes.Select(c => (Temporada: t, Competicao: c)))
                .FirstOrDefault(x => x.Competicao.Id == temporadaId);

            if (escolhida.Competicao == null)
                escolhida = vm.Temporadas
                    .SelectMany(t => t.Competicoes.Select(c => (Temporada: t, Competicao: c)))
                    .FirstOrDefault();

            if (escolhida.Competicao == null) return vm;

            vm.CompeticaoSelecionada = escolhida.Competicao.Id;
            vm.TemporadaSelecionada = escolhida.Temporada.Nome;

            using var stats = await _fotmob.BuscarEstatisticasJogadorAsync(
                idFotMob, escolhida.Competicao.Id, ct);
            if (stats == null)
            {
                _logger.LogInformation(
                    "[FotMobPerfil] Jogador {Id}: sem estatísticas para a competição {Competicao}.",
                    idFotMob, escolhida.Competicao.Id);
                return vm;
            }

            vm.Grupos = LerDesempenho(stats.RootElement).ToList();
            return vm;
        }

        /// <summary>
        /// Totais de UMA temporada em todas as competições que o FotMob conhece —
        /// inclusive as que não estão cadastradas aqui (estaduais, supercopas, jogos de
        /// seleção). É o mesmo recorte do totalizador da tela de estatísticas avançadas
        /// (ver OpcoesTotalizador): passagens com o mesmo nome de temporada somadas.
        ///
        /// <paramref name="temporada"/> é o rótulo do sistema e <paramref name="europeu"/>
        /// diz o calendário da competição do jogo. Entram as passagens que TERMINAM no
        /// mesmo ano, igual à linha "Temporada" da base local (TooltipJogadorService):
        /// europeia 2026 = "2026/2027" + "2027"; ano civil 2026 = "2026" + "2025/2026".
        ///
        /// Antes tentava "2026" primeiro em qualquer caso, e num jogador de clube
        /// europeu essa é só a temporada da SELEÇÃO (Copa + amistosos): o Morgan Rogers
        /// aparecia com 0 gols na temporada e 4 na Premier League.
        ///
        /// Null quando o perfil não veio ou a temporada não existe nele.
        /// </summary>
        public async Task<TemporadaFotMobResumo?> TemporadaAsync(
            long idFotMob, int temporada, bool europeu, CancellationToken ct = default)
        {
            using var perfil = await _fotmob.BuscarPerfilJogadorAsync(idFotMob, ct);
            if (perfil == null) return null;

            var nomes = NomesDaTemporada(temporada, europeu);
            var grupo = LerTemporadasDaCarreira(perfil.RootElement)
                .Where(t => nomes.Contains(t.Nome))
                .ToList();
            if (grupo.Count == 0) return null;

            return new TemporadaFotMobResumo
            {
                Nome = Helpers.TemporadaHelper.Rotulo(temporada, europeu),
                Jogos = grupo.Sum(t => t.Jogos),
                Gols = grupo.Sum(t => t.Gols),
                Assistencias = grupo.Sum(t => t.Assistencias),
                Times = grupo.Select(t => t.Time).Where(t => !string.IsNullOrWhiteSpace(t)).Distinct().ToList(),
                Competicoes = grupo.SelectMany(t => t.Competicoes)
                    .GroupBy(c => c.Nome)
                    .Select(g => new CompeticaoNaTemporada
                    {
                        Nome = g.Key,
                        Jogos = g.Sum(c => c.Jogos),
                        Gols = g.Sum(c => c.Gols),
                        Assistencias = g.Sum(c => c.Assistencias),
                    })
                    .OrderByDescending(c => c.Jogos).ThenByDescending(c => c.Gols + c.Assistencias)
                    .ToList(),
            };
        }

        /// <summary>
        /// Nomes de temporada do FotMob que terminam no mesmo ano que a temporada
        /// <paramref name="temporada"/> do sistema, a principal primeiro: europeia
        /// (rótulo = ano de início) "2026/2027" e o ano civil "2027"; de ano civil,
        /// "2026" e a europeia "2025/2026".
        /// </summary>
        private static string[] NomesDaTemporada(int temporada, bool europeu) => europeu
            ? new[] { $"{temporada}/{temporada + 1}", $"{temporada + 1}" }
            : new[] { $"{temporada}", $"{temporada - 1}/{temporada}" };

        /// <summary>
        /// Médias por jogo da temporada inteira segundo o FotMob, para o tooltip ℹ —
        /// somando TODAS as competições do ano que têm estatística detalhada, e não só
        /// os jogos importados aqui.
        ///
        /// Custa uma chamada de playerStats por competição (cache de 6h cada), por isso
        /// o tooltip só pede ao passar o mouse e cancela se o mouse sai antes.
        ///
        /// A média é total ÷ jogos, igual à conta da base local. As porcentagens não são
        /// tiradas da média das porcentagens: cada competição tem um peso diferente, então
        /// as tentativas são reconstruídas (certos ÷ taxa) e a taxa é recalculada no fim.
        /// </summary>
        public async Task<MediasFotMob?> MediasTemporadaAsync(
            long idFotMob, int temporada, bool europeu, CancellationToken ct = default)
        {
            List<string> ids;
            using (var perfil = await _fotmob.BuscarPerfilJogadorAsync(idFotMob, ct))
            {
                if (perfil == null) return null;
                // Mesmo recorte da linha "Temporada" (ver TemporadaAsync).
                var nomes = NomesDaTemporada(temporada, europeu);
                ids = LerTemporadas(perfil.RootElement)
                    .Where(t => nomes.Contains(t.Nome))
                    .SelectMany(t => t.Competicoes)
                    .Where(c => c.TemDadosDetalhados)
                    .Select(c => c.Id).Distinct().ToList();
                if (ids.Count == 0) return null;
            }

            var soma = new Dictionary<string, double>();
            void Somar(string chave, double v) => soma[chave] = soma.GetValueOrDefault(chave) + v;
            int competicoes = 0;

            foreach (var id in ids)
            {
                using var stats = await _fotmob.BuscarEstatisticasJogadorAsync(idFotMob, id, ct);
                if (stats == null || stats.RootElement.ValueKind != JsonValueKind.Object) continue;

                var valores = new Dictionary<string, double>();
                IEnumerable<JsonElement> Metricas(JsonElement bloco) =>
                    Lista(bloco, "items", out var itens) ? itens.EnumerateArray() : Enumerable.Empty<JsonElement>();

                if (Bloco(stats.RootElement, "topStatCard", out var topo))
                    foreach (var m in Metricas(topo)) Ler(m);
                if (Bloco(stats.RootElement, "statsSection", out var secao))
                    foreach (var g in Metricas(secao))
                        foreach (var m in Metricas(g)) Ler(m);

                void Ler(JsonElement m)
                {
                    var chave = Texto(m, "localizedTitleId");
                    if (chave != null && double.TryParse(Texto(m, "statValue"), NumberStyles.Float,
                            CultureInfo.InvariantCulture, out var v))
                        valores[chave] = v;
                }

                var jogos = valores.GetValueOrDefault("matches_uppercase");
                if (jogos <= 0) continue;
                competicoes++;

                foreach (var (k, v) in valores) Somar(k, v);

                // Tentativas a partir de certos ÷ taxa, para recalcular a taxa no total.
                void Tentativas(string certos, string taxa, string destino)
                {
                    var t = valores.GetValueOrDefault(taxa);
                    if (t > 0) Somar(destino, valores.GetValueOrDefault(certos) / (t / 100));
                }
                Tentativas("dribbles_succeeded", "won_contest_subtitle", "#dribles");
                Tentativas("duel_won", "duel_won_percent", "#duelos");
                Tentativas("successful_passes", "successful_passes_accuracy", "#passes");
                Tentativas("long_balls_accurate", "long_ball_succeeeded_accuracy", "#bolas_longas");
                Tentativas("saves", "save_percentage", "#chutes_no_gol");
            }

            var totalJogos = (int)soma.GetValueOrDefault("matches_uppercase");
            if (totalJogos == 0) return null;

            string PorJogo(string chave) =>
                (soma.GetValueOrDefault(chave) / totalJogos).ToString("0.#", CultureInfo.InvariantCulture);
            int Pct(double certos, double total) => total > 0 ? (int)Math.Round(100 * certos / total) : 0;
            double S(string chave) => soma.GetValueOrDefault(chave);

            var celulas = new List<CelulaMedia>();
            void Cel(string valor, string rotulo) => celulas.Add(new CelulaMedia { Valor = valor, Rotulo = rotulo });

            if (soma.ContainsKey("saves"))
            {
                Cel(PorJogo("saves"), $"Defesas · {Pct(S("saves"), S("#chutes_no_gol"))}%");
                Cel(PorJogo("goals_conceded"), "Gols sofr.");
                Cel(PorJogo("keeper_sweeper"), "Saídas do gol");
                Cel(PorJogo("keeper_high_claim"), "Saídas p/ alto");
                Cel(PorJogo("#passes"), $"Passes · {Pct(S("successful_passes"), S("#passes"))}% certos");
                Cel(PorJogo("#bolas_longas"), $"Bolas longas · {Pct(S("long_balls_accurate"), S("#bolas_longas"))}%");
            }
            else
            {
                Cel(PorJogo("shots"), $"Finaliz. · {Pct(S("ShotsOnTarget"), S("shots"))}% gol");
                Cel(PorJogo("#dribles"), $"Dribles · {Pct(S("dribbles_succeeded"), S("#dribles"))}% certos");
                Cel(PorJogo("#duelos"), $"Duelos · {Pct(S("duel_won"), S("#duelos"))}% venc.");
                Cel(PorJogo("#passes"), $"Passes · {Pct(S("successful_passes"), S("#passes"))}% certos");
                Cel(PorJogo("chances_created"), "Passes-chave");
                Cel((S("expected_goals") / totalJogos).ToString("0.00", CultureInfo.InvariantCulture), "xG");
                Cel((S("expected_assists") / totalJogos).ToString("0.00", CultureInfo.InvariantCulture), "xA");
                Cel(PorJogo("matchstats.headers.tackles"), "Desarmes");
                Cel(PorJogo("interceptions"), "Intercept.");
                Cel(PorJogo("recoveries"), "Recuperações");
                Cel(PorJogo("fouls_won"), "Faltas sofr.");
                Cel(PorJogo("fouls"), "Faltas com.");
            }

            return new MediasFotMob
            {
                Jogos = totalJogos,
                Minutos = (int)S("minutes_played"),
                Competicoes = competicoes,
                Celulas = celulas,
            };
        }

        // ── Leitura do perfil ─────────────────────────────────────────────────

        private static string? Texto(JsonElement e, string propriedade) =>
            e.ValueKind == JsonValueKind.Object &&
            e.TryGetProperty(propriedade, out var v) && v.ValueKind == JsonValueKind.String
                ? v.GetString() : null;

        /// <summary>
        /// Sub-bloco que deveria ser um objeto.
        ///
        /// Existe porque o FotMob manda NULL no lugar do bloco inteiro quando o jogador
        /// nao tem aquele dado - um garoto de 19 anos vem com "trophies": null, e nao
        /// com uma lista vazia. E JsonElement.TryGetProperty num null LANCA em vez de
        /// devolver false, entao a leitura encadeada derrubava a tela justamente para
        /// quem tem menos historia. Toda descida de um nivel passa por aqui.
        /// </summary>
        private static bool Bloco(JsonElement pai, string propriedade, out JsonElement filho)
        {
            filho = default;
            return pai.ValueKind == JsonValueKind.Object &&
                   pai.TryGetProperty(propriedade, out filho) &&
                   filho.ValueKind == JsonValueKind.Object;
        }

        /// <summary>Sub-bloco que deveria ser uma lista - mesma armadilha do null.</summary>
        private static bool Lista(JsonElement pai, string propriedade, out JsonElement itens)
        {
            itens = default;
            return pai.ValueKind == JsonValueKind.Object &&
                   pai.TryGetProperty(propriedade, out itens) &&
                   itens.ValueKind == JsonValueKind.Array;
        }

        /// <summary>
        /// A posição que o FotMob considera principal. Serve de conferência contra a
        /// nossa: a tela do jogador já mostra a distribuição por jogo ("PD 75%, CA
        /// 25%"), e ver as duas concordando (ou não) é informação de verdade.
        /// </summary>
        internal static string? PosicaoPrincipal(JsonElement raiz)
        {
            if (!Bloco(raiz, "positionDescription", out var pd) ||
                !Lista(pd, "positions", out var posicoes)) return null;

            foreach (var p in posicoes.EnumerateArray())
            {
                if (p.ValueKind != JsonValueKind.Object) continue;

                if (!p.TryGetProperty("isMainPosition", out var principal) ||
                    principal.ValueKind != JsonValueKind.True) continue;

                if (Bloco(p, "strPos", out var s))
                    return TraduzirPosicao(Texto(s, "key"), Texto(s, "label"));
            }

            // Nenhuma marcada como principal: a de mais ocorrências é o melhor palpite.
            return posicoes.EnumerateArray()
                .OrderByDescending(p => Inteiro(p, "occurences") ?? 0)
                .Select(p => Bloco(p, "strPos", out var s)
                    ? TraduzirPosicao(Texto(s, "key"), Texto(s, "label"))
                    : null)
                .FirstOrDefault();
        }

        /// <summary>
        /// Nome da posição em português. O de-para é pela key do FotMob
        /// ("rightmidfielder"), que não muda com o idioma da resposta — esta rota
        /// responde em inglês mesmo quando se pede pt-BR. Se a key não for conhecida,
        /// tenta o rótulo em inglês ("Keeper", "Right Back") normalizado.
        /// </summary>
        private static string? TraduzirPosicao(string? key, string? original)
        {
            static string? Normalizar(string? s) => string.IsNullOrWhiteSpace(s) ? null
                : Regex.Replace(s.ToLowerInvariant(), "[^a-z]", "");

            return PosicaoPtBr(Normalizar(key)) ?? PosicaoPtBr(Normalizar(original)) ?? original;
        }

        private static string? PosicaoPtBr(string? key) => key switch
        {
            "keeper" or "goalkeeper" => "Goleiro",
            "rightback" => "Lateral direito",
            "leftback" => "Lateral esquerdo",
            "centerback" or "centreback" => "Zagueiro",
            "rightwingback" => "Ala direito",
            "leftwingback" => "Ala esquerdo",
            "defensivemidfielder" => "Volante",
            "centermidfielder" or "centremidfielder" => "Meia central",
            "centerattackingmidfielder" or "attackingmidfielder" => "Meia atacante",
            "centerdefensivemidfielder" => "Volante",
            "rightmidfielder" => "Meia direito",
            "leftmidfielder" => "Meia esquerdo",
            "rightwinger" => "Ponta direita",
            "leftwinger" => "Ponta esquerda",
            "striker" or "centerforward" or "centreforward" or "forward" => "Centroavante",
            "defender" => "Defensor",
            "midfielder" => "Meio-campista",
            _ => null,
        };

        /// <summary>
        /// Temporadas com estatística, cada uma com as competições disputadas nela.
        ///
        /// A fonte já entrega nessa forma (temporada -> torneios) e a ordem que ela usa
        /// é da mais recente para a mais antiga, que é a útil aqui — por isso nada é
        /// reordenado.
        /// </summary>
        internal static IEnumerable<TemporadaAgrupada> LerTemporadas(JsonElement raiz)
        {
            if (!Lista(raiz, "statSeasons", out var temporadas)) yield break;

            foreach (var t in temporadas.EnumerateArray())
            {
                var nome = Texto(t, "seasonName");
                if (nome == null) continue;

                if (!Lista(t, "tournaments", out var torneios)) continue;

                var competicoes = new List<CompeticaoTemporada>();

                foreach (var c in torneios.EnumerateArray())
                {
                    // Sem entryId não dá para pedir as estatísticas: é o único
                    // identificador que a rota de desempenho aceita.
                    var id = Texto(c, "entryId");
                    if (id == null) continue;

                    competicoes.Add(new CompeticaoTemporada
                    {
                        Id = id,
                        Nome = Texto(c, "name") ?? "Competição",
                        TemDadosDetalhados = c.TryGetProperty("hasDeepStats", out var d) &&
                                             d.ValueKind == JsonValueKind.True,
                    });
                }

                // Temporada sem nenhuma competição utilizável vira um botão que não
                // leva a lugar nenhum; melhor não existir.
                if (competicoes.Count == 0) continue;

                yield return new TemporadaAgrupada { Nome = nome, Competicoes = competicoes };
            }
        }

        private static string? ValorAtual(JsonElement raiz)
        {
            if (!Lista(raiz, "playerInformation", out var info)) return null;

            foreach (var item in info.EnumerateArray())
            {
                if (Texto(item, "translationKey") != "transfer_value") continue;
                if (Bloco(item, "value", out var v)) return Texto(v, "fallback");
            }

            return null;
        }

        /// <summary>
        /// Clubes e seleção, com jogos/gols/assistências em cada um. Não conflita com a
        /// nossa base: aqui está a carreira inteira do jogador, enquanto o site só tem
        /// os jogos que alguém importou.
        /// </summary>
        internal static IEnumerable<PassagemFotMob> LerCarreira(JsonElement raiz)
        {
            if (!Bloco(raiz, "careerHistory", out var carreira) ||
                !Bloco(carreira, "careerItems", out var itens)) yield break;

            foreach (var bloco in itens.EnumerateObject())
            {
                if (!Lista(bloco.Value, "teamEntries", out var passagens)) continue;

                foreach (var p in passagens.EnumerateArray())
                {
                    var time = Texto(p, "team");
                    if (time == null) continue;

                    yield return new PassagemFotMob
                    {
                        // "senior" / "national team" — o nome do bloco é a categoria.
                        Categoria = bloco.Name == "national team" ? "Seleção" : "Clube",
                        Time = time,
                        TimeId = Id64(p, "teamId"),
                        Periodo = Periodo(p),
                        Jogos = Texto(p, "appearances"),
                        Gols = Texto(p, "goals"),
                        Assistencias = Texto(p, "assists"),
                        Atual = p.TryGetProperty("active", out var a) && a.ValueKind == JsonValueKind.True,
                    };
                }
            }
        }

        /// <summary>
        /// A mesma carreira, mas quebrada por temporada — é o bloco irmão de
        /// "teamEntries" dentro de careerItems, e traz os números de cada ano já somados,
        /// com o detalhe por competição.
        ///
        /// Sai da resposta que já foi buscada para montar a tela: alternar o totalizador
        /// entre "carreira toda" e uma temporada não custa chamada nenhuma.
        /// </summary>
        internal static IEnumerable<TemporadaCarreira> LerTemporadasDaCarreira(JsonElement raiz)
        {
            if (!Bloco(raiz, "careerHistory", out var carreira) ||
                !Bloco(carreira, "careerItems", out var itens)) yield break;

            foreach (var bloco in itens.EnumerateObject())
            {
                if (!Lista(bloco.Value, "seasonEntries", out var temporadas)) continue;

                foreach (var t in temporadas.EnumerateArray())
                {
                    var nome = Texto(t, "seasonName");
                    if (nome == null) continue;

                    var competicoes = new List<CompeticaoNaTemporada>();
                    if (Lista(t, "tournamentStats", out var torneios))
                    {
                        foreach (var c in torneios.EnumerateArray())
                        {
                            var nomeComp = Texto(c, "leagueName");
                            if (nomeComp == null) continue;

                            competicoes.Add(new CompeticaoNaTemporada
                            {
                                Nome = nomeComp,
                                Jogos = NumeroTexto(c, "appearances"),
                                Gols = NumeroTexto(c, "goals"),
                                Assistencias = NumeroTexto(c, "assists"),
                            });
                        }
                    }

                    yield return new TemporadaCarreira
                    {
                        Nome = nome,
                        Time = Texto(t, "team") ?? "",
                        Selecao = bloco.Name == "national team",
                        Jogos = NumeroTexto(t, "appearances"),
                        Gols = NumeroTexto(t, "goals"),
                        Assistencias = NumeroTexto(t, "assists"),
                        Competicoes = competicoes,
                    };
                }
            }
        }

        /// <summary>
        /// Contagem que vem como TEXTO neste bloco ("76"), e às vezes como a string
        /// literal "undefined" nas competições antigas — que aqui vale zero, não erro.
        /// </summary>
        private static int NumeroTexto(JsonElement e, string propriedade) =>
            int.TryParse(Texto(e, propriedade), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out var n) ? n : 0;

        private static string Periodo(JsonElement passagem)
        {
            var inicio = Data(Texto(passagem, "startDate"));
            var fim = Data(Texto(passagem, "endDate")) ?? "hoje";
            return inicio == null ? fim : $"{inicio} — {fim}";
        }

        private static string? Data(string? iso) =>
            DateTime.TryParse(iso, CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal, out var d)
                ? d.ToString("MM/yyyy", CultureInfo.InvariantCulture) : null;

        internal static IEnumerable<TituloFotMob> LerTitulos(JsonElement raiz)
        {
            if (!Bloco(raiz, "trophies", out var trofeus) ||
                !Lista(trofeus, "playerTrophies", out var porTime)) yield break;

            foreach (var time in porTime.EnumerateArray())
            {
                if (!Lista(time, "tournaments", out var competicoes)) continue;

                foreach (var c in competicoes.EnumerateArray())
                {
                    var temporadas = Lista(c, "seasonsWon", out var w)
                        ? w.EnumerateArray()
                            .Where(x => x.ValueKind == JsonValueKind.String)
                            .Select(x => x.GetString()).ToList()
                        : new List<string?>();

                    // Vice não entra: a tela é de títulos, e o FotMob mistura os dois
                    // no mesmo bloco.
                    if (temporadas.Count == 0) continue;

                    yield return new TituloFotMob
                    {
                        Time = Texto(time, "teamName") ?? "",
                        TimeId = Id64(time, "teamId"),
                        Competicao = Texto(c, "leagueName") ?? "",
                        Temporadas = string.Join(" · ", temporadas),
                        Quantidade = temporadas.Count,
                    };
                }
            }
        }

        /// <summary>
        /// Últimos jogos segundo o FotMob — SEM a nota que ele dá a cada um.
        ///
        /// Vale a pena mesmo o site tendo o próprio histórico: aqui aparecem as partidas
        /// que ninguém importou (jogos de seleção, outras competições), então a lista é
        /// bem maior. Por isso ela é rotulada como sendo do FotMob na tela: ver "42
        /// jogos" aqui e "4 jogos" na página do jogador não é divergência, é recorte
        /// diferente — e o usuário precisa saber disso olhando.
        /// </summary>
        internal static IEnumerable<JogoFotMob> LerJogos(JsonElement raiz)
        {
            if (!Lista(raiz, "recentMatches", out var jogos)) yield break;

            foreach (var j in jogos.EnumerateArray())
            {
                if (j.ValueKind != JsonValueKind.Object) continue;

                if (j.TryGetProperty("playedInMatch", out var jogou) &&
                    jogou.ValueKind == JsonValueKind.False) continue;

                var casa = j.TryGetProperty("isHomeTeam", out var h) && h.ValueKind == JsonValueKind.True;
                var golsCasa = Inteiro(j, "homeScore");
                var golsFora = Inteiro(j, "awayScore");

                DateTime? data = null;
                if (Bloco(j, "matchDate", out var md) &&
                    DateTime.TryParse(Texto(md, "utcTime"), CultureInfo.InvariantCulture,
                        DateTimeStyles.AdjustToUniversal, out var d)) data = d;

                yield return new JogoFotMob
                {
                    Data = data,
                    Competicao = Texto(j, "leagueName"),
                    Adversario = Texto(j, "opponentTeamName"),
                    AdversarioId = Id64(j, "opponentTeamId"),
                    Mandante = casa,
                    Placar = golsCasa == null || golsFora == null ? null : $"{golsCasa} x {golsFora}",
                    // Do ponto de vista do time do jogador, para a tela dizer V/E/D.
                    GolsTime = casa ? golsCasa : golsFora,
                    GolsAdversario = casa ? golsFora : golsCasa,
                    Minutos = Inteiro(j, "minutesPlayed"),
                    Gols = Inteiro(j, "goals") ?? 0,
                    Assistencias = Inteiro(j, "assists") ?? 0,
                    CartoesAmarelos = Inteiro(j, "yellowCards") ?? 0,
                    CartoesVermelhos = Inteiro(j, "redCards") ?? 0,
                };
            }
        }

        /// <summary>
        /// Id de time. Vem ora como número, ora como texto conforme o bloco do payload,
        /// e é o que monta o escudo na tela (/MediaProxy/Escudo/{id}).
        /// </summary>
        private static long? Id64(JsonElement e, string propriedade)
        {
            if (e.ValueKind != JsonValueKind.Object ||
                !e.TryGetProperty(propriedade, out var v)) return null;

            return v.ValueKind switch
            {
                JsonValueKind.Number => v.GetInt64(),
                JsonValueKind.String => long.TryParse(v.GetString(), out var n) ? n : null,
                _ => null,
            };
        }

        private static int? Inteiro(JsonElement e, string propriedade) =>
            e.ValueKind == JsonValueKind.Object &&
            e.TryGetProperty(propriedade, out var v) && v.ValueKind == JsonValueKind.Number &&
            v.TryGetInt32(out var n) ? n : null;

        // ── Leitura do desempenho na temporada ────────────────────────────────

        /// <summary>
        /// O bloco "Desempenho na temporada": grupos (finalização, passe, posse, defesa,
        /// disciplina) com valor total, média por 90 minutos e o percentil do jogador
        /// naquela métrica dentro da competição.
        ///
        /// O percentil é o que essa tela tem de mais valioso e é impossível de reproduzir
        /// com a nossa base: ele compara o jogador com todos os outros da liga. Por ser
        /// cálculo do FotMob (e não fato da partida), a tela o identifica como tal.
        /// </summary>
        internal static IEnumerable<GrupoMetricasFotMob> LerDesempenho(JsonElement raiz)
        {
            if (!Bloco(raiz, "statsSection", out var secao) ||
                !Lista(secao, "items", out var grupos)) yield break;

            foreach (var g in grupos.EnumerateArray())
            {
                if (!Lista(g, "items", out var metricas)) continue;

                var linhas = new List<MetricaFotMob>();

                foreach (var m in metricas.EnumerateArray())
                {
                    var titulo = Texto(m, "title");
                    if (titulo == null) continue;

                    // statFormat "percent" muda como a linha é lida: o valor já é uma
                    // taxa, então "84,8 por 90 minutos" não quer dizer nada — o FotMob
                    // repete a própria taxa no per90, e mostrá-la seria ruído.
                    var percentual = Texto(m, "statFormat") == "percent";

                    var idMetrica = Texto(m, "localizedTitleId");
                    linhas.Add(new MetricaFotMob
                    {
                        Nome = TraduzirMetrica(idMetrica, titulo),
                        MenosEhMelhor = MenosEhMelhor(idMetrica, titulo),
                        Valor = ComVirgula(Texto(m, "statValue")),
                        EhPercentual = percentual,
                        Por90 = percentual ? null : Numero(m, "per90"),
                        Percentil = Numero(m, "percentileRank"),
                    });
                }

                if (linhas.Count == 0) continue;

                yield return new GrupoMetricasFotMob
                {
                    Nome = TraduzirGrupo(Texto(g, "localizedTitleId")),
                    Metricas = linhas,
                };
            }
        }

        /// <summary>
        /// O statValue vem como texto já formatado pelo FotMob, com ponto decimal
        /// ("87.6"). A tela é em português: só o separador muda, o número não é
        /// reformatado — arredondar de novo poderia discordar do que eles mostram.
        /// </summary>
        private static string ComVirgula(string? valor) =>
            string.IsNullOrWhiteSpace(valor) ? "—" : valor.Replace('.', ',');

        private static double? Numero(JsonElement e, string propriedade) =>
            e.ValueKind == JsonValueKind.Object &&
            e.TryGetProperty(propriedade, out var v) && v.ValueKind == JsonValueKind.Number
                ? v.GetDouble() : null;

        // O FotMob responde os títulos em inglês mesmo com lang=pt-BR nesta rota. O
        // de-para é por localizedTitleId (id estável do payload, conferido contra as
        // temporadas reais deste jogador), com o título original de reserva — métrica
        // nova aparece em inglês em vez de sumir da tela.
        private static string TraduzirMetrica(string? id, string original) => id switch
        {
            // Finalização
            "goals" => "Gols",
            "shots" => "Finalizações",
            "ShotsOnTarget" => "Finalizações no gol",
            "expected_goals" => "Gols esperados (xG)",
            "expected_goals_on_target" => "xG no alvo (xGOT)",
            "non_penalty_xg" => "xG sem pênaltis",

            // Passe e criação
            "assists" => "Assistências",
            "expected_assists" => "Assistências esperadas (xA)",
            "successful_passes" => "Passes certos",
            "successful_passes_accuracy" => "Precisão de passe",
            "long_balls_accurate" => "Bolas longas certas",
            "long_ball_succeeeded_accuracy" => "Precisão de bola longa",
            "chances_created" => "Chances criadas",
            "big_chance_created_team_title" => "Grandes chances criadas",
            "crosses_succeeeded" => "Cruzamentos certos",
            "crosses_succeeeded_accuracy" => "Precisão de cruzamento",

            // Posse
            "dribbles_succeeded" => "Dribles certos",
            "won_contest_subtitle" => "Sucesso em dribles",
            "duel_won" => "Duelos vencidos",
            "duel_won_percent" => "Aproveitamento em duelos",
            "aerials_won" => "Duelos aéreos vencidos",
            "aerials_won_percent" => "Aproveitamento aéreo",
            "touches" => "Toques",
            "touches_opp_box" => "Toques na área adversária",
            "dispossessed" => "Perdas de posse",
            "fouls_won" => "Faltas sofridas",
            "penalty_won_title" => "Pênaltis sofridos",

            // Defesa
            "defensive_actions" => "Ações defensivas",
            "matchstats.headers.tackles" => "Desarmes",
            "interceptions" => "Interceptações",
            "blocked_shots" => "Finalizações bloqueadas",
            "fouls" => "Faltas cometidas",
            "recoveries" => "Bolas recuperadas",
            "poss_won_att_3rd_team_title" => "Posse recuperada no último terço",
            "dribbled_past" => "Dribles sofridos",
            "clearances" => "Cortes",
            "clean_sheet_team_title" => "Jogos sem sofrer gol",
            "goals_conceded_while_on_pitch" => "Gols sofridos em campo",
            "expected_goals_against_while_on_pitch" => "xG sofrido em campo",

            // Disciplina
            "yellow_cards" => "Cartões amarelos",
            "red_cards" => "Cartões vermelhos",

            _ => TraduzirPorTitulo(original),
        };

        /// <summary>
        /// Reserva do de-para por id: o título em inglês que o FotMob manda. Cobre as
        /// métricas cujo localizedTitleId ainda não foi conferido num payload real —
        /// as de goleiro, sobretudo, que apareciam em inglês na tela ("Saves", "High
        /// claims"). O que não estiver em nenhum dos dois continua no original, para
        /// métrica nova aparecer em vez de sumir.
        /// </summary>
        private static string TraduzirPorTitulo(string original) =>
            _metricasPorTitulo.TryGetValue(original.Trim(), out var pt) ? pt : original;

        private static readonly Dictionary<string, string> _metricasPorTitulo =
            new(StringComparer.OrdinalIgnoreCase)
            {
                // Goleiro
                ["Saves"] = "Defesas",
                ["Save percentage"] = "Aproveitamento em defesas",
                ["Goals conceded"] = "Gols sofridos",
                ["Goals prevented"] = "Gols evitados",
                ["Clean sheets"] = "Jogos sem sofrer gol",
                ["Error led to goal"] = "Erros que viraram gol",
                ["Errors led to goal"] = "Erros que viraram gol",
                ["Acted as sweeper"] = "Saídas como líbero",
                ["High claims"] = "Bolas altas agarradas",
                ["Punches"] = "Socos na bola",
                ["Penalties saved"] = "Pênaltis defendidos",
                ["Penalties faced"] = "Pênaltis enfrentados",
                ["Penalty goals conceded"] = "Gols de pênalti sofridos",
                ["Saves inside box"] = "Defesas dentro da área",
                ["Throws"] = "Reposições com a mão",
                ["Goal kicks"] = "Tiros de meta",

                // Linha
                ["Headed shots"] = "Finalizações de cabeça",
                ["Penalty goals"] = "Gols de pênalti",
                ["Big chances missed"] = "Grandes chances perdidas",
                ["Shots off target"] = "Finalizações para fora",
                ["Hit woodwork"] = "Bolas na trave",
                ["Offsides"] = "Impedimentos",
                ["Fouls committed"] = "Faltas cometidas",
                ["Was fouled"] = "Faltas sofridas",
                ["Possession won final 3rd"] = "Posse recuperada no último terço",

                // Físico (grupo physical_metrics)
                ["Top Speed"] = "Velocidade máxima (km/h)",
                ["Total Distance Covered"] = "Distância percorrida (m)",
                ["Distance Covered"] = "Distância percorrida (m)",
                ["Walking"] = "Caminhando (m)",
                ["Jogging"] = "Trotando (m)",
                ["Running"] = "Correndo (m)",
                ["High Speed Running"] = "Corrida em alta velocidade (m)",
                ["High Intensity Running"] = "Corrida em alta intensidade (m)",
                ["Sprinting"] = "Em sprint (m)",
                ["Number of Sprints"] = "Número de sprints",
                ["Sprints"] = "Número de sprints",
            };

        /// <summary>
        /// Métricas em que um número MENOR é o bom (gols sofridos, erros, cartões,
        /// perdas de posse...). O percentil do FotMob já vem orientado ("melhor que X%"
        /// também nelas: quem não leva cartão fica perto de 100), então a barra não é
        /// invertida — a marca serve à tela para avisar o leitor de que ali menos é
        /// melhor e para tratar o empate no zero (ver a view).
        /// </summary>
        internal static bool MenosEhMelhor(string? id, string titulo) =>
            id is "yellow_cards" or "red_cards" or "dispossessed" or "fouls" or "dribbled_past"
                or "goals_conceded_while_on_pitch" or "expected_goals_against_while_on_pitch"
            || _menosEhMelhorTitulos.Contains(titulo.Trim());

        private static readonly HashSet<string> _menosEhMelhorTitulos =
            new(StringComparer.OrdinalIgnoreCase)
            {
                "Goals conceded", "Error led to goal", "Errors led to goal",
                "Penalty goals conceded", "Big chances missed", "Fouls committed",
            };

        // ── Situação física ───────────────────────────────────────────────────

        /// <summary>
        /// Lesão atual do jogador, para o selo no cabeçalho de /Jogadores/Estatisticas.
        ///
        /// É a única informação do FotMob que aparece fora da tela de estatísticas
        /// avançadas, e entra por um motivo diferente do resto: não é um número que
        /// concorra com um número nosso — não temos cadastro de lesão nenhum —, é um
        /// fato sobre o jogador que muda como se lê a página inteira. Uma média que
        /// parou de subir em setembro se explica sozinha quando o cabeçalho diz que ele
        /// rompeu o cruzado em setembro.
        ///
        /// Continua sem gravar nada, pelo motivo explicado em SituacaoFisicaViewModel.
        /// Null = jogador sem lesão informada (o caso normal) ou fonte fora do ar; a
        /// tela simplesmente não mostra o selo, nunca um erro.
        /// </summary>
        public async Task<SituacaoFisicaViewModel?> SituacaoFisicaAsync(
            long idFotMob, CancellationToken ct = default)
        {
            using var perfil = await _fotmob.BuscarPerfilJogadorAsync(idFotMob, ct);
            return perfil == null ? null : LerLesao(perfil.RootElement);
        }

        /// <summary>
        /// A leitura em si, separada da busca porque as duas telas chegam aqui por
        /// caminhos diferentes: a de estatísticas avançadas já tem o perfil na mão
        /// (MontarAsync acabou de buscá-lo) e não pode gastar uma segunda chamada só
        /// para repetir o mesmo bloco.
        /// </summary>
        private static SituacaoFisicaViewModel? LerLesao(JsonElement raiz)
        {
            // Jogador sem lesão vem com "injuryInformation": null — daí Bloco(), que já
            // existe justamente porque TryGetProperty num null lança.
            if (!Bloco(raiz, "injuryInformation", out var lesao)) return null;

            var nome = Texto(lesao, "name");
            if (string.IsNullOrWhiteSpace(nome)) return null;

            return new SituacaoFisicaViewModel
            {
                Lesao = TraduzirLesao(nome),
                Retorno = Retorno(lesao),
                AtualizadoEm = AtualizadoEm(lesao),
            };
        }

        /// <summary>
        /// Previsão de retorno. O FotMob manda uma chave de tradução, uma data opcional
        /// e um texto pronto em inglês; a data, quando existe, é a informação mais útil
        /// e por isso vem antes da chave.
        /// </summary>
        private static string? Retorno(JsonElement lesao)
        {
            if (!Bloco(lesao, "expectedReturn", out var retorno)) return null;

            var data = Texto(retorno, "expectedReturnDateParam");
            if (!string.IsNullOrWhiteSpace(data) &&
                DateTime.TryParse(data, CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var quando))
                return $"Retorno esperado: {quando.ToLocalTime():dd/MM/yyyy}";

            return Texto(retorno, "expectedReturnKey") switch
            {
                "expected_return_date_out_for_season" => "Fora por toda a temporada",
                "expected_return_date_unknown" => "Retorno sem previsão",
                "expected_return_date_doubtful" => "Presença em dúvida",
                // Chave nova da fonte: tenta traduzir o texto pronto deles ("Late
                // September 2026"); o que não casar sai como veio.
                _ => TraduzirRetorno(Texto(retorno, "expectedReturnFallback")),
            };
        }

        private static readonly string[] _meses =
        {
            "january", "february", "march", "april", "may", "june",
            "july", "august", "september", "october", "november", "december",
        };

        private static readonly string[] _mesesPt =
        {
            "janeiro", "fevereiro", "março", "abril", "maio", "junho",
            "julho", "agosto", "setembro", "outubro", "novembro", "dezembro",
        };

        /// <summary>"Early/Mid/Late {mês} {ano}" e "{mês} {ano}" em português.</summary>
        internal static string? TraduzirRetorno(string? texto)
        {
            if (string.IsNullOrWhiteSpace(texto)) return null;

            var m = Regex.Match(texto.Trim(),
                @"^(?:(early|mid|middle of|late|end of|beginning of)\s+)?([a-z]+)\s*(\d{4})?$",
                RegexOptions.IgnoreCase);
            if (!m.Success) return texto;

            var mes = Array.IndexOf(_meses, m.Groups[2].Value.ToLowerInvariant());
            if (mes < 0) return texto;

            var periodo = m.Groups[1].Value.ToLowerInvariant() switch
            {
                "early" or "beginning of" => "início de ",
                "mid" or "middle of" => "meados de ",
                "late" or "end of" => "fim de ",
                _ => "",
            };
            var ano = m.Groups[3].Success ? $" de {m.Groups[3].Value}" : "";

            return $"Retorno previsto para {periodo}{_mesesPt[mes]}{ano}";
        }

        private static DateTime? AtualizadoEm(JsonElement lesao)
        {
            if (!Bloco(lesao, "lastUpdated", out var bloco)) return null;
            var utc = Texto(bloco, "utcTime");
            return DateTime.TryParse(utc, CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var quando)
                ? quando.ToLocalTime() : null;
        }

        /// <summary>
        /// Nome da lesão em português.
        ///
        /// A rota de dados responde sempre em inglês, então a tradução é nossa, em duas
        /// camadas: os nomes inteiros mais comuns, e depois a montagem "tipo + parte do
        /// corpo" ("Hamstring strain" = estiramento + na posterior da coxa), que cobre
        /// as combinações que nenhuma lista fechada acompanharia. O que não casar em
        /// nenhuma sai como veio — ainda informa mais do que um selo vazio.
        /// </summary>
        internal static string TraduzirLesao(string nome)
        {
            var n = Regex.Replace(nome.Trim().ToLowerInvariant(), @"\s+", " ");

            if (_lesoes.TryGetValue(n, out var inteira)) return inteira;

            // "torn/broken/fractured {parte}" vira "{parte} rupture/fracture".
            foreach (var (prefixo, sufixo) in new[] { ("torn ", " rupture"), ("broken ", " fracture"), ("fractured ", " fracture") })
                if (n.StartsWith(prefixo)) { n = n[prefixo.Length..] + sufixo; break; }

            // Entre as leituras possíveis vale a de parte do corpo mais longa:
            // "cruciate ligament injury" é lesão + no ligamento cruzado, e não
            // lesão de ligamento + "cruciate".
            var leitura = _tiposLesao
                .Where(t => n.EndsWith(" " + t.Tipo))
                .Select(t => (t.Pt, Parte: n[..^(t.Tipo.Length + 1)].Trim()))
                .Where(x => _partesCorpo.ContainsKey(x.Parte))
                .OrderByDescending(x => x.Parte.Length)
                .FirstOrDefault();

            return leitura.Pt != null ? $"{leitura.Pt} {_partesCorpo[leitura.Parte]}" : nome;
        }

        private static readonly Dictionary<string, string> _lesoes = new()
        {
            ["muscle injury"] = "Lesão muscular",
            ["muscular injury"] = "Lesão muscular",
            ["muscle problems"] = "Problemas musculares",
            ["muscular problems"] = "Problemas musculares",
            ["muscle fatigue"] = "Fadiga muscular",
            ["muscle strain"] = "Estiramento muscular",
            ["muscle tear"] = "Ruptura muscular",
            ["head injury"] = "Pancada na cabeça",
            ["concussion"] = "Concussão",
            ["fracture"] = "Fratura",
            ["broken bone"] = "Fratura",
            ["illness"] = "Doença",
            ["virus"] = "Virose",
            ["flu"] = "Gripe",
            ["cold"] = "Resfriado",
            ["fever"] = "Febre",
            ["covid-19"] = "Covid-19",
            ["corona virus"] = "Covid-19",
            ["knock"] = "Pancada",
            ["bruise"] = "Contusão",
            ["contusion"] = "Contusão",
            ["fitness"] = "Condicionamento físico",
            ["lack of fitness"] = "Falta de ritmo",
            ["rest"] = "Poupado",
            ["surgery"] = "Cirurgia",
            ["inflammation"] = "Inflamação",
            ["infection"] = "Infecção",
            ["personal reasons"] = "Motivos pessoais",
            ["family reasons"] = "Motivos familiares",
            ["unknown injury"] = "Lesão não especificada",
            ["injury"] = "Lesão",
            ["minor injury"] = "Lesão leve",
            ["suspended"] = "Suspenso",
            ["suspension"] = "Suspenso",
            ["red card suspension"] = "Suspenso (cartão vermelho)",
            ["yellow card suspension"] = "Suspenso (cartões amarelos)",
            ["heart problems"] = "Problemas cardíacos",
            ["dehydration"] = "Desidratação",
            ["pubalgia"] = "Pubalgia",
            ["pubitis"] = "Pubalgia",
            ["plantar fasciitis"] = "Fascite plantar",
            ["tendinitis"] = "Tendinite",
            ["sprain"] = "Entorse",
        };

        // Do mais específico para o mais genérico: "ligament rupture" antes de "rupture".
        private static readonly (string Tipo, string Pt)[] _tiposLesao =
        {
            ("ligament rupture", "Ruptura de ligamento"),
            ("ligament injury", "Lesão de ligamento"),
            ("ligament tear", "Ruptura de ligamento"),
            ("muscle strain", "Estiramento muscular"),
            ("muscle injury", "Lesão muscular"),
            ("muscle tear", "Ruptura muscular"),
            ("tendon rupture", "Ruptura de tendão"),
            ("tendon injury", "Lesão de tendão"),
            ("tendon problems", "Problemas de tendão"),
            ("injury", "Lesão"),
            ("problems", "Problemas"),
            ("problem", "Problema"),
            ("strain", "Estiramento"),
            ("sprain", "Entorse"),
            ("fracture", "Fratura"),
            ("rupture", "Ruptura"),
            ("tear", "Ruptura"),
            ("surgery", "Cirurgia"),
            ("operation", "Cirurgia"),
            ("bruise", "Contusão"),
            ("contusion", "Contusão"),
            ("knock", "Pancada"),
            ("inflammation", "Inflamação"),
            ("pain", "Dores"),
            ("cut", "Corte"),
            ("dislocation", "Luxação"),
            ("edema", "Edema"),
        };

        private static readonly Dictionary<string, string> _partesCorpo = new()
        {
            ["knee"] = "no joelho",
            ["cruciate"] = "no ligamento cruzado",
            ["cruciate ligament"] = "no ligamento cruzado",
            ["anterior cruciate ligament"] = "no ligamento cruzado anterior",
            ["medial collateral ligament"] = "no ligamento colateral medial",
            ["collateral ligament"] = "no ligamento colateral",
            ["ligament"] = "no ligamento",
            ["meniscus"] = "no menisco",
            ["patellar tendon"] = "no tendão patelar",
            ["ankle"] = "no tornozelo",
            ["foot"] = "no pé",
            ["toe"] = "no dedo do pé",
            ["metatarsal"] = "no metatarso",
            ["heel"] = "no calcanhar",
            ["achilles"] = "no tendão de Aquiles",
            ["achilles tendon"] = "no tendão de Aquiles",
            ["tendon"] = "no tendão",
            ["shin"] = "na canela",
            ["leg"] = "na perna",
            ["calf"] = "na panturrilha",
            ["hamstring"] = "na posterior da coxa",
            ["thigh"] = "na coxa",
            ["thigh muscle"] = "na coxa",
            ["quadriceps"] = "no quadríceps",
            ["groin"] = "na virilha",
            ["adductor"] = "no adutor",
            ["hip"] = "no quadril",
            ["pelvis"] = "na pelve",
            ["back"] = "nas costas",
            ["lower back"] = "na lombar",
            ["abdominal"] = "no abdômen",
            ["abdomen"] = "no abdômen",
            ["chest"] = "no peito",
            ["rib"] = "na costela",
            ["ribs"] = "nas costelas",
            ["shoulder"] = "no ombro",
            ["collarbone"] = "na clavícula",
            ["arm"] = "no braço",
            ["elbow"] = "no cotovelo",
            ["wrist"] = "no punho",
            ["hand"] = "na mão",
            ["finger"] = "no dedo",
            ["thumb"] = "no polegar",
            ["neck"] = "no pescoço",
            ["head"] = "na cabeça",
            ["face"] = "no rosto",
            ["facial"] = "no rosto",
            ["nose"] = "no nariz",
            ["jaw"] = "na mandíbula",
            ["cheekbone"] = "na maçã do rosto",
            ["eye"] = "no olho",
        };

        // ── Momento (aba "Momento" do modal Pré-jogo) ─────────────────────────

        /// <summary>
        /// Como o jogador chega ao jogo: o que a aba "About" do FotMob resume, em
        /// português e sem a nota deles. Sai inteiro do playerData — a mesma chamada
        /// (e o mesmo cache de 6h) da tela de estatísticas avançadas.
        /// </summary>
        public async Task<MomentoJogadorViewModel> MomentoAsync(long idFotMob, CancellationToken ct = default)
        {
            using var perfil = await _fotmob.BuscarPerfilJogadorAsync(idFotMob, ct);
            if (perfil == null)
                return new MomentoJogadorViewModel { Erro = "Não foi possível carregar os dados deste jogador." };

            var raiz = perfil.RootElement;
            var (grupo, destaques) = LerDestaques(raiz);
            var jogos = LerJogosMomento(raiz).Take(10).ToList();

            return new MomentoJogadorViewModel
            {
                Posicao = PosicaoPrincipal(raiz),
                Pe = PePreferido(raiz),
                Clube = Clube(raiz),
                ClubeId = Bloco(raiz, "primaryTeam", out var time) ? Id64(time, "teamId") : null,
                Lesao = LerLesao(raiz),
                Temporada = LerTemporadaAtual(raiz),
                GrupoComparacao = grupo,
                Destaques = destaques,
                Jogos = jogos,
                Sequencia = Sequencia(jogos),
            };
        }

        private static string? PePreferido(JsonElement raiz)
        {
            if (!Lista(raiz, "playerInformation", out var info)) return null;

            foreach (var item in info.EnumerateArray())
            {
                if (Texto(item, "translationKey") != "preferred_foot") continue;
                if (!Bloco(item, "value", out var v)) return null;

                return Texto(v, "key") switch
                {
                    "right" => "Destro",
                    "left" => "Canhoto",
                    "both" => "Ambidestro",
                    _ => Texto(v, "fallback"),
                };
            }

            return null;
        }

        private static string? Clube(JsonElement raiz)
        {
            if (!Bloco(raiz, "primaryTeam", out var time)) return null;
            var nome = Texto(time, "teamName");
            if (nome == null) return null;

            return time.TryGetProperty("onLoan", out var e) && e.ValueKind == JsonValueKind.True
                ? $"{nome} (emprestado)" : nome;
        }

        /// <summary>
        /// Números da liga principal na temporada atual (bloco "mainLeague"). A nota
        /// ("rating") vem no mesmo bloco e é ignorada, pelo motivo do topo da classe.
        /// </summary>
        private static TemporadaMomento? LerTemporadaAtual(JsonElement raiz)
        {
            if (!Bloco(raiz, "mainLeague", out var liga) ||
                !Lista(liga, "stats", out var stats)) return null;

            var nome = Texto(liga, "leagueName");
            if (nome == null) return null;

            var valores = new Dictionary<string, int>();
            foreach (var s in stats.EnumerateArray())
            {
                var id = Texto(s, "localizedTitleId");
                if (id != null && Inteiro(s, "value") is int n) valores[id] = n;
            }

            if (valores.Count == 0) return null;

            int V(string id) => valores.GetValueOrDefault(id);

            return new TemporadaMomento
            {
                Liga = nome,
                LigaId = Id64(liga, "leagueId"),
                Temporada = Texto(liga, "season"),
                Jogos = V("matches_uppercase"),
                Titular = V("started"),
                Minutos = V("minutes_played"),
                Gols = V("goals"),
                Assistencias = V("assists"),
                Amarelos = V("yellow_cards"),
                Vermelhos = V("red_cards"),
            };
        }

        /// <summary>
        /// Bloco "traits": onde o jogador se situa (0 a 1) contra os da mesma função.
        /// Só entra o que passa de 70% — a aba é para o comentarista saber em que o
        /// cara é forte, não para listar em que ele é mediano.
        /// </summary>
        private static (string? Grupo, List<DestaqueMomento> Destaques) LerDestaques(JsonElement raiz)
        {
            if (!Bloco(raiz, "traits", out var traits) ||
                !Lista(traits, "items", out var itens)) return (null, new());

            var grupo = Texto(traits, "key") switch
            {
                "stats_comparison_forwards" => "atacantes",
                "stats_comparison_midfielders" => "meio-campistas",
                "stats_comparison_defenders" => "defensores",
                "stats_comparison_keepers" or "stats_comparison_goalkeepers" => "goleiros",
                _ => "jogadores da mesma função",
            };

            var destaques = itens.EnumerateArray()
                .Select(i => (Nome: TraduzirTrait(Texto(i, "key"), Texto(i, "title")), Valor: Numero(i, "value")))
                .Where(x => x.Nome != null && x.Valor >= 0.7)
                .OrderByDescending(x => x.Valor)
                .Select(x => new DestaqueMomento
                {
                    Nome = x.Nome!,
                    Percentil = (int)Math.Round(x.Valor!.Value * 100),
                })
                .ToList();

            return (grupo, destaques);
        }

        /// <summary>
        /// Nome do trait em português. Tenta a chave e, se ela não for conhecida (o
        /// FotMob usa chaves diferentes por posição, sobretudo nos goleiros), o título
        /// em inglês normalizado ("High claims" → "high_claims"). Só cai no original
        /// quando nenhum dos dois bate.
        /// </summary>
        private static string? TraduzirTrait(string? key, string? original)
        {
            static string? Normalizar(string? s) => string.IsNullOrWhiteSpace(s) ? null
                : Regex.Replace(s.Trim().ToLowerInvariant(), "[^a-z0-9]+", "_").Trim('_');

            return (Normalizar(key) is string k && TraitsPtBr.TryGetValue(k, out var porChave)) ? porChave
                : (Normalizar(original) is string t && TraitsPtBr.TryGetValue(t, out var porTitulo)) ? porTitulo
                : original;
        }

        private static readonly Dictionary<string, string> TraitsPtBr = new()
        {
            // Linha
            ["goals"] = "Gols",
            ["shot_attempts"] = "Finalizações",
            ["shots"] = "Finalizações",
            ["chances_created"] = "Chances criadas",
            ["aerials_won"] = "Duelos aéreos",
            ["aerial_duels_won"] = "Duelos aéreos",
            ["defensive_actions"] = "Ações defensivas",
            ["defensive_contributions"] = "Ações defensivas",
            ["touches"] = "Toques na bola",
            ["touches_in_opposition_box"] = "Toques na área adversária",
            ["assists"] = "Assistências",
            ["dribbles"] = "Dribles",
            ["successful_dribbles"] = "Dribles",
            ["passes"] = "Passes certos",
            ["accurate_passes"] = "Passes certos",
            ["pass_accuracy"] = "Precisão de passe",
            ["long_balls"] = "Bolas longas",
            ["accurate_long_balls"] = "Bolas longas",
            ["crosses"] = "Cruzamentos",
            ["recoveries"] = "Recuperações de bola",
            ["interceptions"] = "Interceptações",
            ["tackles"] = "Desarmes",
            ["duels_won"] = "Duelos ganhos",
            ["xg"] = "Gols esperados (xG)",
            ["expected_goals"] = "Gols esperados (xG)",
            ["xa"] = "Assistências esperadas (xA)",
            ["expected_assists"] = "Assistências esperadas (xA)",
            // Goleiros
            ["saves"] = "Defesas",
            ["save_percentage"] = "Aproveitamento de defesas",
            ["clean_sheets"] = "Jogos sem sofrer gol",
            ["goals_prevented"] = "Gols evitados",
            ["goals_conceded"] = "Gols sofridos",
            ["high_claims"] = "Saídas pelo alto",
            ["high_claim"] = "Saídas pelo alto",
            ["keeper_high_claim"] = "Saídas pelo alto",
            ["keeper_sweeper"] = "Saídas do gol (líbero)",
            ["sweeper_actions"] = "Saídas do gol (líbero)",
            ["sweeper_action"] = "Saídas do gol (líbero)",
            ["long_ball_percentage"] = "Precisão nas bolas longas",
            ["long_ball_accuracy"] = "Precisão nas bolas longas",
            ["punches"] = "Socos na bola",
        };

        /// <summary>
        /// Os mesmos recentMatches de LerJogos, mas incluindo os jogos em que ficou no
        /// banco sem entrar — no pré-jogo "não saiu do banco nos dois últimos" é
        /// informação, não ruído — e com o resultado já do ponto de vista do time dele.
        /// </summary>
        internal static IEnumerable<JogoMomento> LerJogosMomento(JsonElement raiz)
        {
            if (!Lista(raiz, "recentMatches", out var jogos)) yield break;

            foreach (var j in jogos.EnumerateArray())
            {
                if (j.ValueKind != JsonValueKind.Object) continue;

                var casa = j.TryGetProperty("isHomeTeam", out var h) && h.ValueKind == JsonValueKind.True;
                var golsCasa = Inteiro(j, "homeScore");
                var golsFora = Inteiro(j, "awayScore");

                string? placar = null, resultado = null;
                if (golsCasa is int gc && golsFora is int gf)
                {
                    var (pro, contra) = casa ? (gc, gf) : (gf, gc);
                    placar = $"{pro}-{contra}";
                    resultado = pro > contra ? "V" : pro < contra ? "D" : "E";
                }

                DateTime? data = null;
                if (Bloco(j, "matchDate", out var md) &&
                    DateTime.TryParse(Texto(md, "utcTime"), CultureInfo.InvariantCulture,
                        DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d))
                    data = d.ToLocalTime();

                yield return new JogoMomento
                {
                    Data = data,
                    Competicao = Texto(j, "leagueName"),
                    CompeticaoId = Id64(j, "leagueId"),
                    Adversario = Texto(j, "opponentTeamName"),
                    AdversarioId = Id64(j, "opponentTeamId"),
                    Mandante = casa,
                    Placar = placar,
                    Resultado = resultado,
                    Jogou = !(j.TryGetProperty("playedInMatch", out var jogou) && jogou.ValueKind == JsonValueKind.False),
                    Reserva = j.TryGetProperty("onBench", out var b) && b.ValueKind == JsonValueKind.True,
                    Minutos = Inteiro(j, "minutesPlayed"),
                    Gols = Inteiro(j, "goals") ?? 0,
                    Assistencias = Inteiro(j, "assists") ?? 0,
                    Amarelos = Inteiro(j, "yellowCards") ?? 0,
                    Vermelhos = Inteiro(j, "redCards") ?? 0,
                };
            }
        }

        /// <summary>
        /// Uma frase sobre os últimos 5 jogos em que entrou: participações em gol,
        /// minutagem e quantas vezes começou no banco. É o que o comentarista lê em voz
        /// alta ("chega com 4 participações em gol nos últimos 5").
        /// </summary>
        internal static string? Sequencia(List<JogoMomento> jogos)
        {
            var jogados = jogos.Where(j => j.Jogou).Take(5).ToList();
            if (jogados.Count == 0) return null;

            var gols = jogados.Sum(j => j.Gols);
            var assist = jogados.Sum(j => j.Assistencias);
            var minutos = jogados.Sum(j => j.Minutos ?? 0);
            var reserva = jogados.Count(j => j.Reserva);

            var partes = new List<string>
            {
                gols + assist == 0
                    ? "sem participação em gol"
                    : $"{Plural(gols, "gol", "gols")} e {Plural(assist, "assistência", "assistências")}",
                $"{minutos / jogados.Count} min por jogo",
            };
            if (reserva > 0) partes.Add($"começou {Plural(reserva, "vez", "vezes")} no banco");

            return $"Últimos {jogados.Count} jogos: {string.Join(", ", partes)}.";
        }

        private static string Plural(int n, string um, string varios) => $"{n} {(n == 1 ? um : varios)}";

        private static string TraduzirGrupo(string? id) => id switch
        {
            "shooting" => "Finalização",
            "passing" => "Passe e criação",
            "possession" => "Posse",
            "defending" => "Defesa",
            "discipline" => "Disciplina",
            "goalkeeping" => "Goleiro",
            "distribution" => "Distribuição",
            "physical_metrics" or "physical" => "Físico",
            _ => id ?? "Outras",
        };
    }
}
