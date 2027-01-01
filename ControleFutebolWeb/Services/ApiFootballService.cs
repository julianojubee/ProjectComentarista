using System.Text;
using System.Text.Json;
using System.Globalization;
using ControleFutebolWeb.Helpers;
using System.Text.RegularExpressions;
using ControleFutebolWeb.Data;
using ControleFutebolWeb.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace ControleFutebolWeb.Services
{
    /// <summary>
    /// Integração com api-football.com (v3.football.api-sports.io).
    /// Link da competição no banco: "apifoot:LEAGUE_ID:SEASON"  ex.: "apifoot:71:2026"
    /// </summary>
    public class ApiFootballService
    {
        private readonly HttpClient _http;
        private readonly ILogger<ApiFootballService> _logger;
        private readonly IMemoryCache _cache;
        private static readonly JsonSerializerOptions _json = new()
        {
            PropertyNameCaseInsensitive = true,
            Converters = { new AfHtmlDecodeStringConverter() },
        };

        // Legado — entradas extras não cobertas pelo CountryHelper centralizado.
        // Ao adicionar novos países, edite Helpers/CountryHelper.cs em vez daqui.
        private static readonly Dictionary<string, string> _traducaoTimes =
            new(StringComparer.OrdinalIgnoreCase)
        {
            ["South Africa"]    = "África do Sul",
            ["Egypt"]           = "Egito",
            ["Morocco"]         = "Marrocos",
            ["Nigeria"]         = "Nigéria",
            ["Cameroon"]        = "Camarões",
            ["Ivory Coast"]     = "Costa do Marfim",
            ["Senegal"]         = "Senegal",
            ["Ghana"]           = "Gana",
            ["Algeria"]         = "Argélia",
            ["Tunisia"]         = "Tunísia",
            ["Mali"]            = "Mali",
            ["DR Congo"]        = "Rep. Dem. do Congo",
            ["Zambia"]          = "Zâmbia",
            ["Zimbabwe"]        = "Zimbábue",
            ["Uganda"]          = "Uganda",
            ["Tanzania"]        = "Tanzânia",
            ["Kenya"]           = "Quênia",
            ["Ethiopia"]        = "Etiópia",
            ["Angola"]          = "Angola",
            ["Mozambique"]      = "Moçambique",
            ["Germany"]         = "Alemanha",
            ["France"]          = "França",
            ["Spain"]           = "Espanha",
            ["Italy"]           = "Itália",
            ["England"]         = "Inglaterra",
            ["Portugal"]        = "Portugal",
            ["Netherlands"]     = "Holanda",
            ["Belgium"]         = "Bélgica",
            ["Switzerland"]     = "Suíça",
            ["Croatia"]         = "Croácia",
            ["Denmark"]         = "Dinamarca",
            ["Sweden"]          = "Suécia",
            ["Norway"]          = "Noruega",
            ["Poland"]          = "Polônia",
            ["Czech Republic"]  = "República Tcheca",
            ["Czechia"]         = "República Tcheca",
            ["Slovakia"]        = "Eslováquia",
            ["Hungary"]         = "Hungria",
            ["Romania"]         = "Romênia",
            ["Serbia"]          = "Sérvia",
            ["Ukraine"]         = "Ucrânia",
            ["Austria"]         = "Áustria",
            ["Greece"]          = "Grécia",
            ["Turkey"]          = "Turquia",
            ["Türkiye"]         = "Turquia",
            ["Turkiye"]         = "Turquia",
            ["Russia"]          = "Rússia",
            ["Scotland"]        = "Escócia",
            ["Wales"]           = "País de Gales",
            ["Ireland"]         = "Irlanda",
            ["Northern Ireland"]= "Irlanda do Norte",
            ["Brazil"]          = "Brasil",
            ["Argentina"]       = "Argentina",
            ["Uruguay"]         = "Uruguai",
            ["Colombia"]        = "Colômbia",
            ["Chile"]           = "Chile",
            ["Peru"]            = "Peru",
            ["Ecuador"]         = "Equador",
            ["Bolivia"]         = "Bolívia",
            ["Venezuela"]       = "Venezuela",
            ["Paraguay"]        = "Paraguai",
            ["Mexico"]          = "México",
            ["United States"]   = "Estados Unidos",
            ["USA"]             = "Estados Unidos",
            ["Canada"]          = "Canadá",
            ["Costa Rica"]      = "Costa Rica",
            ["Honduras"]        = "Honduras",
            ["Panama"]          = "Panamá",
            ["Jamaica"]         = "Jamaica",
            ["Japan"]           = "Japão",
            ["South Korea"]     = "Coreia do Sul",
            ["Korea Republic"]  = "Coreia do Sul",
            ["China"]           = "China",
            ["Australia"]       = "Austrália",
            ["New Zealand"]     = "Nova Zelândia",
            ["Saudi Arabia"]    = "Arábia Saudita",
            ["Iran"]            = "Irã",
            ["Iraq"]            = "Iraque",
            ["Qatar"]           = "Catar",
            ["United Arab Emirates"] = "Emirados Árabes",
            ["UAE"]             = "Emirados Árabes",
            ["Israel"]          = "Israel",
            ["Jordan"]          = "Jordânia",
            ["Cape Verde"]      = "Cabo Verde",
            ["Cape Verde Islands"] = "Cabo Verde",
            ["Curacao"]         = "Curaçao",
            ["Curaçao"]         = "Curaçao",
            ["Haiti"]           = "Haiti",
            ["Suriname"]        = "Suriname",
            ["New Caledonia"]   = "Nova Caledônia",
            ["Uzbekistan"]      = "Uzbequistão",
        };

        // Status considerados "jogo finalizado"
        private static readonly HashSet<string> StatusFinalizados =
            new(StringComparer.OrdinalIgnoreCase) { "FT", "AET", "PEN" };

        // Até quantos dias depois do jogo a sincronização confere se a api-football
        // corrigiu gols e assistências (ver ReimportarGolsSeCorrigidosAsync).
        private static readonly TimeSpan JanelaConferenciaGols = TimeSpan.FromDays(3);

        // Linha do log de sincronização que registra uma correção de gols.
        private const string TipoLogEventos = "Eventos";
        private const string AcaoLogGolsCorrigidos = "Corrigidos";

        // Status de bola rolando (ou partida já iniciada e parada no meio): é a janela em
        // que o placar parcial e o relógio do card fazem sentido. Fora daqui — "NS" de
        // jogo que ainda vai começar, "PST"/"CANC" de adiado — não há parcial nenhum para
        // mostrar. 1H/2H tempos normais, HT intervalo, ET prorrogação, BT intervalo da
        // prorrogação, P disputa de pênaltis, SUSP/INT jogo parado.
        private static readonly HashSet<string> StatusEmAndamento =
            new(StringComparer.OrdinalIgnoreCase)
            { "1H", "HT", "2H", "ET", "BT", "P", "SUSP", "INT", "LIVE" };

        // Travas contra escalação corrompida na origem (ver AvaliarLineups).
        // A api-football já entregou partidas de mata-mata com as duas lineups
        // penduradas no time errado; sem trava isso reescrevia o clube de dois
        // elencos inteiros e enchia a Janela de Transferências de registros falsos.
        private const int MinIndiciosLineupCruzada = 5;   // jogadores cruzados p/ acusar troca de lados
        private const int MaxTrocasMesmoParClubes = 3;    // trocas origem→destino iguais toleradas por jogo

        public ApiFootballService(HttpClient http, IConfiguration config,
            ILogger<ApiFootballService> logger, IMemoryCache cache)
        {
            _http = http;
            _logger = logger;
            _cache = cache;

            _http.BaseAddress = new Uri("https://v3.football.api-sports.io/");
            _http.DefaultRequestHeaders.Add("x-apisports-key",
                config["ApiFootball:Key"] ?? throw new InvalidOperationException(
                    "ApiFootball:Key não configurada em appsettings.json"));
        }

        // ── Parse do link "apifoot:71:2026" ──────────────────────────────────

        public static bool IsApiFootballLink(string? link) =>
            link?.StartsWith("apifoot:", StringComparison.OrdinalIgnoreCase) == true;

        public static (int leagueId, int season) ParseLink(string link)
        {
            var parts = link.Split(':');
            if (parts.Length < 3 ||
                !int.TryParse(parts[1], out var leagueId) ||
                !int.TryParse(parts[2], out var season))
                throw new ArgumentException($"Link inválido: {link}. Formato: apifoot:LEAGUE_ID:SEASON");
            return (leagueId, season);
        }

        // ── Sincronização de uma competição ──────────────────────────────────

        public async Task<(int jogosProcessados, int timesCreados, int erros, List<string> avisos)>
            SincronizarCompeticaoAsync(
                FutebolContext context,
                Competicao competicao,
                CancellationToken ct = default,
                int? somenteTimeIdApi = null)
        {
            // somenteTimeIdApi: traz só os jogos de um time naquela liga/temporada
            // (ex.: os amistosos do Brasil, sem carregar todos os amistosos do ano).
            int jogosProcessados = 0, timesCreados = 0, erros = 0;
            var avisos = new List<string>();

            if (!IsApiFootballLink(competicao.LinkTransfermarket))
            {
                avisos.Add("Link não é do formato apifoot:LEAGUE_ID:SEASON.");
                return (0, 0, 0, avisos);
            }

            // Limpa logs anteriores desta competição e inicia novo ciclo. As correções de
            // gols ficam: são o histórico do que a api-football mudou depois do jogo.
            var logsAntigos = await context.TransfermarktSincronizacaoLogs
                .Where(l => l.CompeticaoNome == competicao.Nome &&
                            !(l.Tipo == TipoLogEventos && l.Acao == AcaoLogGolsCorrigidos))
                .ToListAsync(ct);
            context.TransfermarktSincronizacaoLogs.RemoveRange(logsAntigos);
            await context.SaveChangesAsync(ct);

            var cicloId = Guid.NewGuid();
            Log(context, cicloId, "Ciclo", "Iniciado",
                competicaoNome: competicao.Nome,
                detalhes: $"Fonte: api-football.com | Link: {competicao.LinkTransfermarket}");

            var (leagueId, season) = ParseLink(competicao.LinkTransfermarket!);
            _logger.LogInformation("[ApiFoot] Sincronizando {Nome} — league={L} season={S}",
                competicao.Nome, leagueId, season);

            var fixtures = await BuscarFixturesAsync(leagueId, season, ct, somenteTimeIdApi);
            _logger.LogInformation("[ApiFoot] {N} fixtures encontrados.", fixtures.Count);

            Log(context, cicloId, "Ciclo", "Fixtures",
                competicaoNome: competicao.Nome,
                detalhes: $"{fixtures.Count} fixtures encontrados na API");
            await context.SaveChangesAsync(ct);

            // Grupos: a api-football costuma só preencher fixture.league.group depois que
            // os jogos da fase de grupos já existem; o endpoint de standings tem o grupo
            // de cada time desde o sorteio.
            var gruposPorTime = await BuscarGruposPorTimeAsync(leagueId, season, ct);

            // Sem standings e sem fixture.league.group (Libertadores Feminina, Mundial
            // Feminino Sub-17...), os grupos são deduzidos dos próprios confrontos.
            var gruposInferidos = gruposPorTime.Count > 0
                ? new Dictionary<long, GruposInferidosHelper.Inferencia>()
                : GruposInferidosHelper.Inferir(fixtures
                    .Where(f => string.IsNullOrWhiteSpace(f.League.Group) &&
                                FaseJogoClassifier.Classificar(f.League.Round) != FaseCategoria.MataMata)
                    .Select(f => new GruposInferidosHelper.Partida(
                        f.Fixture.Id, f.Teams.Home.Id, f.Teams.Away.Id, f.Fixture.Date))
                    .ToList());
            if (gruposInferidos.Count > 0)
                Log(context, cicloId, "Ciclo", "Grupos deduzidos",
                    competicaoNome: competicao.Nome,
                    detalhes: $"API sem grupos: {gruposInferidos.Values.Select(g => g.Grupo).Distinct().Count()} grupos " +
                              "deduzidos dos confrontos (letras podem diferir do sorteio oficial)");

            foreach (var fx in fixtures)
            {
                if (ct.IsCancellationRequested) break;
                try
                {
                    AfFixture detalhado = fx;

                    if (StatusFinalizados.Contains(fx.Fixture.Status.Short) &&
                        (!fx.Lineups.Any() || !fx.Statistics.Any() || !fx.Players.Any()))
                    {
                        await Task.Delay(600, ct);
                        detalhado = await BuscarDetalhesFixtureAsync(fx.Fixture.Id, ct) ?? fx;
                    }
                    else if (!fx.Lineups.Any() && await MandoDivergeDoCadastroAsync(context, fx, ct))
                    {
                        // A lista da liga não traz lineup, e sem ela não dá para saber se
                        // o mando gravado veio de uma troca de times desfeita antes (ver
                        // CorrigirTimesTrocadosAsync). Sem esta consulta, cada sincronização
                        // da competição devolvia o jogo ao mando errado da API.
                        await Task.Delay(600, ct);
                        detalhado = await BuscarDetalhesFixtureAsync(fx.Fixture.Id, ct) ?? fx;
                    }
                    await CorrigirTimesTrocadosAsync(context, detalhado, ct);
                    await SepararIdsRepetidosAsync(context, detalhado, ct);

                    var (timeCasa, casaCriado) = await ResolverOuCriarTime(context,
                        detalhado.Teams.Home.Name, detalhado.Teams.Home.Id,
                        detalhado.Teams.Home.Logo, cicloId, ct, competicao.EhSelecaoNacional);
                    if (casaCriado) timesCreados++;

                    var (timeVis, visCriado) = await ResolverOuCriarTime(context,
                        detalhado.Teams.Away.Name, detalhado.Teams.Away.Id,
                        detalhado.Teams.Away.Logo, cicloId, ct, competicao.EhSelecaoNacional);
                    if (visCriado) timesCreados++;

                    // "Group Stage" é um texto genérico que a api-football às vezes devolve
                    // em fixture.league.group quando o grupo específico (A, B, C...) ainda
                    // não foi vinculado àquele fixture — não confiável, ignora e usa standings.
                    var grupoFixture = !string.IsNullOrWhiteSpace(detalhado.League.Group) &&
                        !detalhado.League.Group.Equals("Group Stage", StringComparison.OrdinalIgnoreCase)
                        ? detalhado.League.Group
                        : null;

                    // Só a fase de grupos resolve a letra do grupo (A, B, C...) via standings.
                    // Em qualquer outra fase (preliminares ou mata-mata: "Round of 32",
                    // "Round of 16", "Quarter-finals"...) o próprio Round é o identificador —
                    // senão um time que jogou a fase de grupos carregaria seu grupo antigo
                    // (ex.: "Group E") para o mata-mata.
                    gruposInferidos.TryGetValue(fx.Fixture.Id, out var inferido);
                    var grupo = grupoFixture
                        ?? inferido?.Grupo
                        ?? (EhFaseDeGrupos(detalhado.League.Round)
                            ? ((gruposPorTime.TryGetValue(detalhado.Teams.Home.Id, out var gCasa) ? gCasa : null)
                                ?? (gruposPorTime.TryGetValue(detalhado.Teams.Away.Id, out var gVis) ? gVis : null))
                            : detalhado.League.Round);

                    await IncluirOuAtualizarJogo(context, competicao,
                        detalhado, timeCasa, timeVis, grupo, season, cicloId, ct,
                        rodadaInferida: inferido?.Rodada ?? 0);

                    await context.SaveChangesAsync(ct);
                    jogosProcessados++;
                }
                catch (Exception ex)
                {
                    erros++;
                    var desc = $"{fx.Teams.Home.Name} x {fx.Teams.Away.Name}";
                    avisos.Add($"{desc}: {ex.Message}");
                    Log(context, cicloId, "Erro", "Fixture",
                        competicaoNome: competicao.Nome,
                        jogoDescricao: desc,
                        detalhes: ex.Message);
                    _logger.LogWarning(ex, "[ApiFoot] Erro ao processar fixture {Id}.", fx.Fixture.Id);
                }
            }

            Log(context, cicloId, "Ciclo", "Concluído",
                competicaoNome: competicao.Nome,
                detalhes: $"{jogosProcessados} jogos | {timesCreados} times criados | {erros} erros");
            await context.SaveChangesAsync(ct);

            _logger.LogInformation("[ApiFoot] Concluído: {J} jogos, {T} times criados, {E} erros.",
                jogosProcessados, timesCreados, erros);

            return (jogosProcessados, timesCreados, erros, avisos);
        }

        // ── Cache de respostas da API ─────────────────────────────────────────
        // Usado só nos endpoints "read-mostly" (dados de jogador/treinador/
        // estatísticas), consultados a cada carga de tela — economiza a cota
        // diária do plano e acelera as páginas. Os endpoints do fluxo de
        // sincronização (fixtures, standings, detalhes de fixture) NÃO passam
        // por aqui: lá o dado precisa estar fresco.
        /// <summary>Resposta guardada com a hora da busca (ver GetStringCachedAsync).</summary>
        private sealed record RespostaEmCache(string Json, DateTime BuscadaEmUtc);

        /// <summary>
        /// GET com cache. A validade é conferida também na LEITURA: quem pede com
        /// ttl menor que o da gravação recebe dado novo. É o que deixa a tela de
        /// estatísticas avançadas encurtar o cache em dia de jogo, mesmo com a
        /// entrada gravada antes com 6 h de validade.
        /// </summary>
        private async Task<string> GetStringCachedAsync(string url, TimeSpan ttl, CancellationToken ct)
        {
            var chave = "apifoot:" + url;
            if (_cache.TryGetValue(chave, out RespostaEmCache? emCache) && emCache != null &&
                DateTime.UtcNow - emCache.BuscadaEmUtc < ttl)
                return emCache.Json;

            var json = await _http.GetStringAsync(url, ct);

            // Recusa (limite de consultas, por exemplo) vem com HTTP 200. Guardar pelo
            // ttl inteiro manteria a tela sem dados por horas depois de a API voltar.
            if (LerErroApi(json) is { } recusa)
            {
                _logger.LogWarning("[ApiFootball] {Url} recusada: {Motivo}", url, recusa);
                if (ttl > ValidadeRecusa) ttl = ValidadeRecusa;
            }

            _cache.Set(chave, new RespostaEmCache(json, DateTime.UtcNow), new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = ttl,
                // O MemoryCache global tem SizeLimit em bytes (ver Program.cs),
                // então toda entrada precisa declarar Size: ~2 bytes por char.
                Size = json.Length * 2L
            });
            return json;
        }

        private static readonly TimeSpan ValidadeRecusa = TimeSpan.FromMinutes(1);

        /// <summary>
        /// Motivo da recusa no campo "errors" ("chave: texto"), ou null se a resposta é
        /// normal. Sem erro a API manda uma lista vazia; com erro, um objeto.
        /// </summary>
        public static string? LerErroApi(string json)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.ValueKind != JsonValueKind.Object ||
                    !doc.RootElement.TryGetProperty("errors", out var erros)) return null;

                var itens = erros.ValueKind switch
                {
                    JsonValueKind.Object => erros.EnumerateObject().Select(p => $"{p.Name}: {p.Value}").ToList(),
                    JsonValueKind.Array => erros.EnumerateArray().Select(e => e.ToString()).ToList(),
                    _ => new List<string>()
                };
                return itens.Count == 0 ? null : string.Join("; ", itens);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        // ── Busca de info de jogador por IdApi ───────────────────────────────

        public async Task<AfPlayerInfoResult?> BuscarInfoJogadorAsync(
            long idApi, CancellationToken ct = default)
        {
            var season = DateTime.UtcNow.Year;
            AfPlayerProfileEntry? entry = null;

            // Tenta temporada atual e anterior
            foreach (var s in new[] { season, season - 1 })
            {
                var json = await GetStringCachedAsync($"players?id={idApi}&season={s}", TimeSpan.FromHours(6), ct);
                var resp = JsonSerializer.Deserialize<ApiFootballResponse<AfPlayerProfileEntry>>(json, _json);
                entry = resp?.Response.FirstOrDefault();
                if (entry != null) break;
            }

            if (entry?.Player == null) return null;

            DateTime? dataNasc = null;
            if (!string.IsNullOrEmpty(entry.Player.Birth?.Date) &&
                DateTime.TryParse(entry.Player.Birth.Date,
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var d))
                dataNasc = d;

            return new AfPlayerInfoResult
            {
                DataNascimento = dataNasc,
                Nacionalidade  = entry.Player.Nationality,
                FotoUrl        = entry.Player.Photo,
                PrimeiroNome   = entry.Player.Firstname,
                UltimoNome     = entry.Player.Lastname,
                Altura         = ExtrairNumero(entry.Player.Height),
                Peso           = ExtrairNumero(entry.Player.Weight)
            };
        }

        // ── Perfil do jogador (players/profiles) — nacionalidade e nascimento ──
        // Não depende de temporada, ideal para atualizar dados cadastrais.
        public async Task<AfPlayerInfoResult?> BuscarPerfilJogadorAsync(
            long idApi, CancellationToken ct = default)
        {
            var json = await GetStringCachedAsync($"players/profiles?player={idApi}", TimeSpan.FromHours(24), ct);
            var resp = JsonSerializer.Deserialize<ApiFootballResponse<AfPlayerProfileEntry>>(json, _json);
            var player = resp?.Response.FirstOrDefault()?.Player;
            if (player == null) return null;

            DateTime? dataNasc = null;
            if (!string.IsNullOrEmpty(player.Birth?.Date) &&
                DateTime.TryParse(player.Birth.Date,
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var d))
            {
                dataNasc = d;
            }
            else if (player.Age is int idade && idade > 0 && idade < 120)
            {
                // Sem data de nascimento na API: estima 01/01 do ano que resulta na idade informada.
                dataNasc = new DateTime(DateTime.Today.Year - idade, 1, 1);
            }

            return new AfPlayerInfoResult
            {
                DataNascimento = dataNasc,
                Nacionalidade  = player.Nationality,
                FotoUrl        = player.Photo,
                PrimeiroNome   = player.Firstname,
                UltimoNome     = player.Lastname,
                Altura         = ExtrairNumero(player.Height),
                Peso           = ExtrairNumero(player.Weight)
            };
        }

        // A api-football retorna altura/peso como string (ex.: "181", "72 kg") — extrai só os dígitos.
        private static int? ExtrairNumero(string? valor)
        {
            if (string.IsNullOrWhiteSpace(valor)) return null;
            var digitos = new string(valor.Where(char.IsDigit).ToArray());
            return int.TryParse(digitos, out var n) && n > 0 ? n : null;
        }

        // Resolve (ou cria) a Nacionalidade a partir do nome retornado pela API.
        public static Task<Nacionalidade?> ResolverOuCriarNacionalidadePublicAsync(
            FutebolContext context, string nomeRaw, CancellationToken ct = default) =>
            ResolverOuCriarNacionalidade(context, nomeRaw, ct);

        public async Task<List<AfPlayerSeasonStats>> BuscarEstatisticasTemporadaAsync(
            long idApi, int season, CancellationToken ct = default) =>
            (await BuscarJogadorTemporadaAsync(idApi, season, TimeSpan.FromHours(6), ct))?.Statistics ?? new();

        /// <summary>
        /// players?id=&amp;season= inteiro (perfil + estatística por time/competição).
        /// Validade escolhida por quem chama: temporada encerrada não muda mais e
        /// pode ficar dias no cache.
        /// </summary>
        public async Task<AfPlayerSeasonEntry?> BuscarJogadorTemporadaAsync(
            long idApi, int season, TimeSpan validade, CancellationToken ct = default)
        {
            var json = await GetStringCachedAsync($"players?id={idApi}&season={season}", validade, ct);
            var resp = JsonSerializer.Deserialize<ApiFootballResponse<AfPlayerSeasonEntry>>(json, _json);
            return resp?.Response.FirstOrDefault();
        }

        /// <summary>Temporadas em que a api-football tem o jogador (players/seasons).</summary>
        public async Task<List<int>> BuscarTemporadasJogadorAsync(long idApi, CancellationToken ct = default)
        {
            var json = await GetStringCachedAsync($"players/seasons?player={idApi}", TimeSpan.FromHours(24), ct);
            var resp = JsonSerializer.Deserialize<ApiFootballResponse<int>>(json, _json);
            return resp?.Response ?? new();
        }

        /// <summary>
        /// Lesões, doenças e suspensões da carreira do jogador (sidelined?player=).
        /// A fonte atualiza algumas vezes por semana e recomenda 1 chamada por dia.
        /// </summary>
        public async Task<List<AfSidelined>> BuscarAfastamentosJogadorAsync(long idApi, CancellationToken ct = default)
        {
            var json = await GetStringCachedAsync($"sidelined?player={idApi}", TimeSpan.FromHours(24), ct);
            var resp = JsonSerializer.Deserialize<ApiFootballResponse<AfSidelined>>(json, _json);
            return resp?.Response ?? new();
        }

        /// <summary>Títulos e colocações do jogador (trophies?player=).</summary>
        public async Task<List<AfTrophy>> BuscarTrofeusJogadorAsync(long idApi, CancellationToken ct = default)
        {
            var json = await GetStringCachedAsync($"trophies?player={idApi}", TimeSpan.FromHours(24), ct);
            var resp = JsonSerializer.Deserialize<ApiFootballResponse<AfTrophy>>(json, _json);
            return resp?.Response ?? new();
        }

        // ── Importa o elenco completo de um time (para jogos futuros, sem lineup) ─

        /// <summary>
        /// Busca o elenco do time na api-football (players/squads) e cria os
        /// jogadores que ainda não existem no banco. Usado para listar jogadores
        /// disponíveis em jogos futuros, que ainda não têm escalação publicada
        /// (e portanto nenhum jogador foi descoberto via importação de lineup).
        /// </summary>
        public async Task<int> ImportarElencoAsync(
            FutebolContext context, Time time, CancellationToken ct = default)
        {
            if (time.IdApi <= 0) return 0;

            try
            {
                // TTL curto: importar elenco é ação explícita do usuário — o cache
                // aqui só deduplica cliques repetidos, sem esconder mudança de elenco.
                var json = await GetStringCachedAsync($"players/squads?team={time.IdApi}", TimeSpan.FromMinutes(15), ct);
                var resp = JsonSerializer.Deserialize<ApiFootballResponse<AfSquadEntry>>(json, _json);
                var jogadoresApi = resp?.Response.FirstOrDefault()?.Players ?? new();

                var idsApi = jogadoresApi.Where(p => p.Id > 0).Select(p => (long)p.Id).ToList();
                var existentes = await context.Jogadores
                    .Where(j => j.IdApi != null && idsApi.Contains(j.IdApi.Value))
                    .ToListAsync(ct);
                var idsExistentes = existentes.Select(j => j.IdApi!.Value).ToHashSet();

                // Jogadores do time salvos sem IdApi (estreantes importados da lineup
                // antes de a API atribuir o id): casa por nome para vincular em vez de duplicar.
                var pendentes = await context.Jogadores
                    .Where(j => (j.IdApi == null || j.IdApi == 0) &&
                                (j.TimeId == time.Id || j.SelecaoId == time.Id))
                    .ToListAsync(ct);

                var criados = 0;
                var vinculados = 0;
                var semAlturaPeso = new List<Jogador>();
                foreach (var p in jogadoresApi)
                {
                    if (p.Id <= 0) continue;
                    if (idsExistentes.Contains(p.Id)) continue;

                    var pendente = pendentes.FirstOrDefault(j => NomesCorrespondem(j.Nome, p.Name));
                    if (pendente != null)
                    {
                        pendente.IdApi = p.Id;
                        if (string.IsNullOrWhiteSpace(pendente.PrimeiroNome)) pendente.PrimeiroNome = p.Firstname;
                        if (string.IsNullOrWhiteSpace(pendente.UltimoNome))   pendente.UltimoNome   = p.Lastname;
                        if (string.IsNullOrWhiteSpace(pendente.FotoUrl))      pendente.FotoUrl      = p.Photo;
                        if (pendente.NumeroCamisa == null)                    pendente.NumeroCamisa = p.Number;
                        pendente.Atualizado = true;
                        pendente.DtAlt = DateTime.UtcNow;
                        pendentes.Remove(pendente);
                        if (pendente.Altura == null || pendente.Peso == null)
                            semAlturaPeso.Add(pendente);
                        vinculados++;
                        _logger.LogInformation(
                            "[ApiFoot] Jogador {Nome} vinculado ao id {Id} da API via elenco do time {Time}",
                            pendente.Nome, p.Id, time.Nome);
                        continue;
                    }

                    var jogador = new Jogador
                    {
                        Nome         = p.Name,
                        PrimeiroNome = p.Firstname,
                        UltimoNome   = p.Lastname,
                        Posicao      = MapearPosicao(p.Position),
                        NumeroCamisa = p.Number,
                        FotoUrl      = p.Photo,
                        TimeId       = time.Id,
                        SelecaoId    = time.EhSelecao ? time.Id : null,
                        IdApi        = p.Id,
                        Atualizado   = true,
                        DtInc        = DateTime.UtcNow
                    };
                    context.Jogadores.Add(jogador);
                    semAlturaPeso.Add(jogador);
                    criados++;
                }

                if (criados > 0 || vinculados > 0) await context.SaveChangesAsync(ct);

                // Jogadores já cadastrados que ainda não têm altura/peso também entram na busca.
                semAlturaPeso.AddRange(existentes.Where(j => j.Altura == null || j.Peso == null));

                // players/squads não traz altura/peso — busca em players/profiles só para
                // quem ainda não tem os dados, evitando gastar requisições à toa.
                var alterados = false;
                foreach (var jogador in semAlturaPeso)
                {
                    try
                    {
                        var info = await BuscarPerfilJogadorAsync(jogador.IdApi!.Value, ct);
                        if (info != null && (info.Altura.HasValue || info.Peso.HasValue))
                        {
                            if (info.Altura.HasValue) jogador.Altura = info.Altura;
                            if (info.Peso.HasValue) jogador.Peso = info.Peso;
                            alterados = true;
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "[ApiFoot] Não foi possível buscar altura/peso do jogador {Nome} (IdApi={Id})", jogador.Nome, jogador.IdApi);
                    }
                }

                if (alterados) await context.SaveChangesAsync(ct);
                return criados;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "[ApiFoot] Falha ao importar elenco do time IdApi={IdApi}", time.IdApi);
                return 0;
            }
        }

        // ── Reimporta escalação de um jogo ───────────────────────────────────

        public async Task<(bool ok, string msg)> ForcarReimportarEscalacaoAsync(
            FutebolContext context, int jogoId, CancellationToken ct = default)
        {
            var jogo = await context.Jogos
                .Include(j => j.TimeCasa)
                .Include(j => j.TimeVisitante)
                .FirstOrDefaultAsync(j => j.Id == jogoId, ct);

            if (jogo == null) return (false, "Jogo não encontrado.");

            if (string.IsNullOrEmpty(jogo.LinkDetalhes) ||
                !jogo.LinkDetalhes.StartsWith("apifoot:", StringComparison.OrdinalIgnoreCase))
                return (false, "Este jogo não tem link da api-football (LinkDetalhes deve ser apifoot:ID).");

            var parts = jogo.LinkDetalhes.Split(':');
            if (parts.Length < 2 || !long.TryParse(parts[1], out var fixtureId))
                return (false, "Link inválido.");

            var fx = await BuscarDetalhesCorrigidoAsync(context, fixtureId, ct);
            if (fx == null)
                return (false, "Não foi possível obter os dados da api-football.");

            // Mando e horário publicados depois do cadastro. Em mata-mata a api-football
            // costuma criar o jogo de volta antes de definir quem manda e a que horas, e
            // corrige depois — a sincronização casa esse jogo pelo link e não voltava a
            // olhar os times. Com o mando trocado a escalação da API cairia no lado
            // errado e nenhuma outra fonte (FotMob, ESPN) acharia a partida. Foi o
            // Santos x Atlético-MG da Sul-Americana de 16/09/2026: cadastrado como
            // Santos mandante às 17h, jogado na MRV Arena às 19h.
            if (await AlinharMandoAoFixtureAsync(context, jogo, fx, ct))
                await context.SaveChangesAsync(ct);

            if (fx.Fixture.Date.HasValue && jogo.Data != fx.Fixture.Date.Value.UtcDateTime)
                jogo.Data = fx.Fixture.Date.Value.UtcDateTime;

            var cicloId = Guid.NewGuid();
            await ImportarLineupEEventos(context, jogo,
                fx, jogo.TimeCasa, jogo.TimeVisitante, cicloId, ct);

            // Atualiza as formações do jogo a partir da API — antes só o fluxo de
            // sincronização fazia isso; a reimportação deixava os selects de
            // formação (Inicial/Final) sem preencher.
            var formCasaStr = fx.Lineups.FirstOrDefault(l => l.Team.Id == fx.Teams.Home.Id)?.Formation;
            var formVisStr  = fx.Lineups.FirstOrDefault(l => l.Team.Id == fx.Teams.Away.Id)?.Formation;
            if (!string.IsNullOrWhiteSpace(formCasaStr))
                jogo.FormacaoCasaId = (await ObterOuCriarFormacao(context, formCasaStr, ct)).Id;
            if (!string.IsNullOrWhiteSpace(formVisStr))
                jogo.FormacaoVisitanteId = (await ObterOuCriarFormacao(context, formVisStr, ct)).Id;

            if (fx.Statistics.Any())
                jogo.EstatisticasJson = MontarEstatisticasJson(fx);

            // Estádio e árbitro: a API só publica o árbitro (e às vezes o estádio) perto
            // da partida, então o jogo importado com dias de antecedência nasce sem eles
            // e a sincronização seguinte não volta nesse jogo. Aqui é onde eles entram —
            // só quando ainda estão em branco, para não apagar o que já está gravado.
            if (string.IsNullOrWhiteSpace(jogo.Estadio) && !string.IsNullOrWhiteSpace(fx.Fixture.Venue?.Name))
                jogo.Estadio = fx.Fixture.Venue!.Name;
            if (string.IsNullOrWhiteSpace(jogo.Arbitro) && !string.IsNullOrWhiteSpace(fx.Fixture.Referee))
                jogo.Arbitro = fx.Fixture.Referee;

            // Atualiza placar/status quando a partida já terminou na API — antes a
            // reimportação gravava gols/eventos sem atualizar o placar (ver comentário
            // em RelatoriosService.CalcularEstatisticasCompeticoesAsync). Jogo ainda em
            // andamento NÃO recebe placar: PlacarCasa preenchido é o que o resto do
            // sistema (classificação, chaveamentos, relatórios) trata como "jogo
            // realizado", e gravar um placar parcial contaria o jogo como terminado.
            var placarAtualizado = false;
            var finalizado = StatusFinalizados.Contains(fx.Fixture.Status.Short);
            if (finalizado && fx.Goals.Home.HasValue)
            {
                if (jogo.PlacarCasa != fx.Goals.Home || jogo.PlacarVisitante != fx.Goals.Away)
                {
                    jogo.PlacarCasa = fx.Goals.Home;
                    jogo.PlacarVisitante = fx.Goals.Away;
                    jogo.Atualizado = 1;
                    placarAtualizado = true;
                }

                // Placar oficial da disputa de pênaltis; quando a API não o informa,
                // preserva o que ImportarLineupEEventos derivou dos eventos de cobrança.
                if (fx.Score.Penalty.Home.HasValue)
                {
                    jogo.PenaltisCasa = fx.Score.Penalty.Home;
                    jogo.PenaltisVisitante = fx.Score.Penalty.Away;
                }

                jogo.Status = "Finalizado";

                // O placar de verdade assumiu: o parcial não tem mais para que existir e
                // deixá-lo gravado só faria a tela ao vivo competir com o resultado.
                LimparParcial(jogo);
            }
            else if (StatusEmAndamento.Contains(fx.Fixture.Status.Short))
            {
                // Jogo em andamento: o gol a gol e o relógio vão para os campos parciais,
                // lidos só pela exibição ao vivo (ver comentário em Jogo.PlacarParcialCasa).
                jogo.PlacarParcialCasa = fx.Goals.Home;
                jogo.PlacarParcialVisitante = fx.Goals.Away;
                jogo.MinutoParcial = fx.Fixture.Status.Elapsed;
                jogo.AcrescimoParcial = fx.Fixture.Status.Extra;
                jogo.StatusParcial = fx.Fixture.Status.Short;
                jogo.PlacarParcialEm = DateTime.UtcNow;
            }
            else
            {
                // Nem terminou nem começou: jogo que ainda vai rolar, adiado ou cancelado.
                // Limpar aqui é o que apaga o parcial de uma partida que foi suspensa e
                // remarcada — sem isso ela ficaria para sempre com o placar do dia em que
                // parou.
                LimparParcial(jogo);
            }

            // Desfalques da partida (aba Indisponíveis do Pré-jogo). Sai de uma rota
            // própria da API, então é uma chamada a mais — e ela vem justamente aqui,
            // no "buscar a escalação", porque é a mesma pergunta feita de outro jeito:
            // quem joga e quem não joga. Nunca derruba a reimportação: escalação sem a
            // lista de desfalques é o resultado normal em liga sem essa cobertura.
            await AtualizarIndisponiveisAsync(context, jogo, fixtureId, ct);

            await context.SaveChangesAsync(ct);

            return (true, placarAtualizado
                ? $"Escalação reimportada com sucesso. Placar atualizado: {jogo.PlacarCasa}×{jogo.PlacarVisitante}."
                : "Escalação reimportada com sucesso.");
        }

        /// <summary>
        /// Troca mandante e visitante de um jogo e tudo que depende do lado: placares,
        /// formações, cores, e o IsTimeCasa das escalações (de todos os usuários),
        /// substituições e pênaltis. Gols, cartões e assistências não guardam lado — o
        /// lado sai do time do jogador —, então não precisam de nada.
        ///
        /// Os flags são virados direto no banco (ExecuteUpdate), antes de qualquer
        /// leitura dessas linhas pelo contexto; os campos do jogo vão no SaveChanges de
        /// quem chamou.
        /// </summary>
        internal static async Task InverterMandoAsync(FutebolContext context, Jogo jogo, CancellationToken ct)
        {
            (jogo.TimeCasaId, jogo.TimeVisitanteId) = (jogo.TimeVisitanteId, jogo.TimeCasaId);
            (jogo.TimeCasa, jogo.TimeVisitante) = (jogo.TimeVisitante, jogo.TimeCasa);
            (jogo.PlacarCasa, jogo.PlacarVisitante) = (jogo.PlacarVisitante, jogo.PlacarCasa);
            (jogo.PlacarParcialCasa, jogo.PlacarParcialVisitante) = (jogo.PlacarParcialVisitante, jogo.PlacarParcialCasa);
            (jogo.PenaltisCasa, jogo.PenaltisVisitante) = (jogo.PenaltisVisitante, jogo.PenaltisCasa);
            (jogo.FormacaoCasaId, jogo.FormacaoVisitanteId) = (jogo.FormacaoVisitanteId, jogo.FormacaoCasaId);
            (jogo.CorCamisaCasa, jogo.CorCamisaVisitante) = (jogo.CorCamisaVisitante, jogo.CorCamisaCasa);
            (jogo.CorNumeroCasa, jogo.CorNumeroVisitante) = (jogo.CorNumeroVisitante, jogo.CorNumeroCasa);

            var id = jogo.Id;
            await context.Escalacoes.Where(e => e.JogoId == id)
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.IsTimeCasa, e => !e.IsTimeCasa), ct);
            await context.Substituicoes.Where(e => e.JogoId == id)
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.IsTimeCasa, e => !e.IsTimeCasa), ct);
            await context.PenaltisPerdidos.Where(e => e.JogoId == id)
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.IsTimeCasa, e => !e.IsTimeCasa), ct);
            await context.PenaltisDisputa.Where(e => e.JogoId == id)
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.IsTimeCasa, e => !e.IsTimeCasa), ct);
            await context.SimulacoesJogoUsuario.Where(e => e.JogoId == id)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(e => e.PlacarCasa, e => e.PlacarVisitante)
                    .SetProperty(e => e.PlacarVisitante, e => e.PlacarCasa), ct);
        }

        /// <summary>
        /// Zera o placar parcial e o relógio do jogo. Os campos andam sempre juntos:
        /// deixar o minuto sem o placar (ou o contrário) faria o card mostrar meia
        /// informação de uma partida que não está mais em andamento.
        /// </summary>
        internal static void LimparParcial(Jogo jogo)
        {
            jogo.PlacarParcialCasa = null;
            jogo.PlacarParcialVisitante = null;
            jogo.MinutoParcial = null;
            jogo.AcrescimoParcial = null;
            jogo.StatusParcial = null;
            jogo.PlacarParcialEm = null;
        }

        // ── Indisponíveis da partida ──────────────────────────────────────────

        /// <summary>
        /// Regrava quem está fora (ou em dúvida) para esta partida, de /injuries.
        ///
        /// Substitui a lista inteira em vez de casar linha a linha: a fonte publica só
        /// a situação de agora e ela muda até a hora do jogo — quem estava em dúvida na
        /// véspera aparece escalado no dia, e o desfalque de ontem some da resposta sem
        /// aviso. Reescrever é o que faz a lista acompanhar isso.
        ///
        /// Resposta vazia NÃO apaga o que está gravado. Vazio na api-football quer
        /// dizer as duas coisas ao mesmo tempo — "ninguém está fora" e "esta liga não
        /// tem essa cobertura" — e não dá para distinguir; apagar por causa da segunda
        /// perderia dado bom. É a mesma regra da escalação: sem dado novo, o antigo fica.
        ///
        /// Não salva: quem chamou é dono da transação.
        /// </summary>
        /// <returns>Quantos desfalques foram gravados (0 = a fonte não trouxe nada).</returns>
        public async Task<int> AtualizarIndisponiveisAsync(
            FutebolContext context, Jogo jogo, long fixtureId, CancellationToken ct = default)
        {
            List<AfInjuryEntry> entradas;
            try
            {
                var json = await _http.GetStringAsync($"injuries?fixture={fixtureId}", ct);
                entradas = JsonSerializer.Deserialize<ApiFootballResponse<AfInjuryEntry>>(json, _json)?.Response
                           ?? new List<AfInjuryEntry>();
            }
            catch (Exception ex)
            {
                // Um desfalque a menos na tela não pode custar a escalação que já foi
                // importada com sucesso.
                _logger.LogWarning(ex,
                    "[ApiFoot] Indisponíveis do fixture {Fixture} não puderam ser buscados.", fixtureId);
                return 0;
            }

            if (entradas.Count == 0) return 0;

            // A API repete o bloco inteiro (26 entradas para 13 jogadores no
            // Santos × Internacional). A chave é jogador + tipo + motivo, e não só o
            // jogador, porque o mesmo nome aparece legitimamente duas vezes com motivos
            // diferentes ("Yellow Cards" e, separado, "Questionable / Injury").
            var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var idsApi = new List<long>();
            var novos = new List<JogoIndisponivel>();

            foreach (var e in entradas)
            {
                // De que lado? A entrada traz o time; o que não for nenhum dos dois é
                // ruído da fonte e não entra.
                int timeId;
                if (e.Team.Id == jogo.TimeCasa?.IdApi) timeId = jogo.TimeCasaId;
                else if (e.Team.Id == jogo.TimeVisitante?.IdApi) timeId = jogo.TimeVisitanteId;
                else continue;

                var nome = (e.Player.Name ?? "").Trim();
                if (nome.Length == 0 && e.Player.Id is null) continue;

                var chave = $"{e.Player.Id ?? 0}|{nome}|{e.Player.Type}|{e.Player.Reason}";
                if (!vistos.Add(chave)) continue;

                var idApi = e.Player.Id > 0 ? (long?)e.Player.Id : null;
                if (idApi.HasValue) idsApi.Add(idApi.Value);

                novos.Add(new JogoIndisponivel
                {
                    JogoId = jogo.Id,
                    TimeId = timeId,
                    IdApiJogador = idApi,
                    Nome = nome,
                    FotoUrl = e.Player.Photo,
                    Tipo = e.Player.Type ?? "",
                    Motivo = e.Player.Reason ?? "",
                    AtualizadoEm = DateTime.UtcNow,
                });
            }

            if (novos.Count == 0) return 0;

            // Vínculo com o nosso cadastro, quando existe. Quem não tem (garoto da base,
            // reserva nunca importado) fica com JogadorId null e aparece pelo nome da
            // fonte — ver JogoIndisponivel.
            var locais = await context.Jogadores
                .Where(j => j.IdApi != null && idsApi.Contains(j.IdApi.Value))
                .Select(j => new { j.Id, IdApi = j.IdApi!.Value })
                .ToDictionaryAsync(j => j.IdApi, j => j.Id, ct);

            foreach (var n in novos)
                if (n.IdApiJogador.HasValue && locais.TryGetValue(n.IdApiJogador.Value, out var jid))
                    n.JogadorId = jid;

            var antigos = await context.JogosIndisponiveis
                .Where(i => i.JogoId == jogo.Id)
                .ToListAsync(ct);
            context.JogosIndisponiveis.RemoveRange(antigos);
            context.JogosIndisponiveis.AddRange(novos);

            _logger.LogInformation(
                "[ApiFoot] Jogo {Id}: {Total} indisponíveis gravados (fixture {Fixture}).",
                jogo.Id, novos.Count, fixtureId);

            return novos.Count;
        }

        // ── Busca grupo de um jogo ────────────────────────────────────────────

        public async Task<string?> BuscarGrupoDoJogoAsync(
            string? linkDetalhes, CancellationToken ct = default)
        {
            if (string.IsNullOrEmpty(linkDetalhes) ||
                !linkDetalhes.StartsWith("apifoot:", StringComparison.OrdinalIgnoreCase))
                return null;

            var parts = linkDetalhes.Split(':');
            if (parts.Length < 2 || !long.TryParse(parts[1], out var fixtureId))
                return null;

            var fx = await BuscarDetalhesFixtureAsync(fixtureId, ct);
            if (fx == null) return null;

            // "Group Stage" é um texto genérico que a api-football às vezes devolve em
            // league.group/league.round antes do grupo específico (A, B, C...) ser
            // vinculado ao fixture — não confiável, ignora e busca via standings.
            if (!string.IsNullOrWhiteSpace(fx.League.Group) &&
                !fx.League.Group.Equals("Group Stage", StringComparison.OrdinalIgnoreCase))
                return fx.League.Group;

            // Fora da fase de grupos (preliminares e mata-mata) o Round é o identificador;
            // nunca buscar standings, pois o time pode ter jogado a fase de grupos e
            // carregaria seu grupo antigo (ex.: "Group E") para o mata-mata.
            if (!EhFaseDeGrupos(fx.League.Round))
                return fx.League.Round;

            var gruposPorTime = await BuscarGruposPorTimeAsync(fx.League.Id, fx.League.Season, ct);
            if (gruposPorTime.TryGetValue(fx.Teams.Home.Id, out var gCasa)) return gCasa;
            if (gruposPorTime.TryGetValue(fx.Teams.Away.Id, out var gVis)) return gVis;

            return !string.IsNullOrWhiteSpace(fx.League.Round) &&
                !fx.League.Round.Equals("Group Stage", StringComparison.OrdinalIgnoreCase)
                ? fx.League.Round
                : null;
        }

        // ── Atualiza apenas jogos agendados (sem placar) ─────────────────────

        public async Task<(int atualizados, int erros)> AtualizarJogosAgendadosAsync(
            FutebolContext context,
            int? competicaoId = null,
            CancellationToken ct = default)
        {
            var agora = DateTime.UtcNow;

            var query = context.Jogos
                .Include(j => j.TimeCasa)
                .Include(j => j.TimeVisitante)
                .Include(j => j.Competicao)
                .Where(j =>
                    (j.PlacarCasa == null || j.PlacarVisitante == null) &&
                    j.Data.HasValue && j.Data.Value <= agora &&
                    j.LinkDetalhes != null && j.LinkDetalhes.StartsWith("apifoot:"));

            if (competicaoId.HasValue)
                query = query.Where(j => j.CompeticaoId == competicaoId.Value);

            var jogos = await query.ToListAsync(ct);

            _logger.LogInformation("[ApiFoot] {N} jogos agendados passados para verificar.", jogos.Count);

            int atualizados = 0, erros = 0;

            foreach (var jogo in jogos)
            {
                if (ct.IsCancellationRequested) break;

                try
                {
                    var parts = jogo.LinkDetalhes!.Split(':');
                    if (parts.Length < 2 || !long.TryParse(parts[1], out var fixtureId))
                        continue;

                    var fx = await BuscarDetalhesCorrigidoAsync(context, fixtureId, ct);
                    if (fx == null) continue;

                    var finalizado = StatusFinalizados.Contains(fx.Fixture.Status.Short);
                    if (!finalizado) continue;

                    if (fx.Goals.Home.HasValue && fx.Goals.Away.HasValue)
                    {
                        // Mando corrigido pela API depois do cadastro: sem isto o placar
                        // entraria com os lados trocados (ver ForcarReimportarEscalacaoAsync).
                        await AlinharMandoAoFixtureAsync(context, jogo, fx, ct);

                        jogo.PlacarCasa = fx.Goals.Home;
                        jogo.PlacarVisitante = fx.Goals.Away;
                        jogo.Status = "Finalizado";
                        jogo.Atualizado = 1;

                        if (fx.Statistics.Any())
                            jogo.EstatisticasJson = MontarEstatisticasJson(fx);

                        if (fx.Lineups.Any())
                        {
                            var temEscalacao = await context.Escalacoes
                                .AnyAsync(e => e.JogoId == jogo.Id && e.JogadorId != null, ct);
                            if (!temEscalacao)
                                await ImportarLineupEEventos(context, jogo,
                                    fx, jogo.TimeCasa, jogo.TimeVisitante, Guid.NewGuid(), ct);
                        }

                        // Sem lineup na API (ou com a escalação já preenchida por outra
                        // fonte) os lances não entravam junto — ver ImportarEventosFaltantesAsync.
                        if (jogo.TimeCasa != null && jogo.TimeVisitante != null)
                            await ImportarEventosFaltantesAsync(context, jogo.Competicao?.Nome,
                                jogo, fx, jogo.TimeCasa, jogo.TimeVisitante, Guid.NewGuid(), ct);

                        await context.SaveChangesAsync(ct);
                        atualizados++;

                        _logger.LogInformation("[ApiFoot] Placar atualizado: {C} {PC}x{PV} {V}",
                            jogo.TimeCasa?.Nome, fx.Goals.Home, fx.Goals.Away, jogo.TimeVisitante?.Nome);
                    }

                    // Pausa para respeitar rate-limit da API
                    await Task.Delay(700, ct);
                }
                catch (Exception ex)
                {
                    erros++;
                    _logger.LogWarning(ex, "[ApiFoot] Erro ao atualizar jogo id={Id}.", jogo.Id);
                }
            }

            _logger.LogInformation("[ApiFoot] Atualização concluída: {A} atualizados, {E} erros.", atualizados, erros);
            return (atualizados, erros);
        }

        // ── Chamadas HTTP ─────────────────────────────────────────────────────

        public async Task<List<AfCoachFull>> BuscarTreinadorApiAsync(
            string nome, long? teamId = null, CancellationToken ct = default)
        {
            long? team = teamId is long t && t > 0 ? t : null;

            async Task<List<AfCoachFull>> Buscar(string termo)
            {
                var url = $"coachs?search={Uri.EscapeDataString(termo)}";
                if (team is long tt) url += $"&team={tt}";
                var json = await GetStringCachedAsync(url, TimeSpan.FromHours(6), ct);
                var resp = JsonSerializer.Deserialize<ApiFootballResponse<AfCoachFull>>(json, _json);
                return resp?.Response ?? new();
            }

            var nomeTrim = (nome ?? "").Trim();

            // A api-football casa o termo de busca pelos campos name/lastname (não firstname),
            // então o nome completo ou um nome do meio às vezes não acha. Com o time informado
            // (resultado já desambiguado pelo /team), tenta o nome inteiro e depois cada parte
            // (>= 3 chars) até encontrar — ex.: "Francisco Zubeldia Luis" falha em "Luis" e
            // "Francisco", mas acha em "Zubeldia".
            var termos = new List<string>();
            if (nomeTrim.Length >= 3) termos.Add(nomeTrim);
            if (team is not null)
                foreach (var parte in nomeTrim.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                    if (parte.Length >= 3 &&
                        !termos.Contains(parte, StringComparer.OrdinalIgnoreCase))
                        termos.Add(parte);

            foreach (var termo in termos)
            {
                var resultado = await Buscar(termo);
                if (resultado.Count > 0) return resultado;
            }
            return new();
        }

        // ── Resolução treinador "stub" → registro completo ───────────────────

        // A api-football às vezes mantém DOIS registros para o mesmo treinador: um completo
        // (firstname/lastname/age/nationality/birth.date e career com todas as passagens),
        // vinculado a um clube antigo, e um "stub" criado quando ele assume um clube novo
        // (só name/photo/team/career com a passagem atual — demais campos null). Um registro
        // é considerado stub quando não tem nenhum desses três dados pessoais.
        private static bool EhStubTreinador(AfCoachFull c) =>
            string.IsNullOrEmpty(c.Birth?.Date) && string.IsNullOrEmpty(c.Nationality) && c.Age == null;

        /// <summary>
        /// Busca o treinador na api-football e resolve o caso de registro "stub" (ver
        /// <see cref="EhStubTreinador"/>), tentando localizar o registro completo do mesmo
        /// técnico via casamento de nome por tokens. Reaproveitado por BuscarFoto e pela
        /// importação de histórico via API, para os dois nunca travarem no stub por engano.
        /// </summary>
        /// <returns>
        /// Escolhido: registro a usar (completo, se resolvido; senão o melhor encontrado).
        /// RegistrosDoMesmoTecnico: registros a unir para montar o histórico de carreira
        /// (completo + stub, quando o stub foi resolvido; só o Escolhido, caso contrário).
        /// Ambiguo: true quando o escolhido é um stub e há mais de um candidato completo
        /// compatível pelo nome — nesse caso não arriscamos escolher o técnico errado, e os
        /// homônimos voltam em Candidatos para o usuário decidir qual importar.
        /// Candidatos: os registros completos homônimos (só preenchido quando Ambiguo, ou
        /// quando a ambiguidade foi resolvida por escolha explícita / IdApi já gravado).
        /// </returns>
        public async Task<(AfCoachFull? Escolhido, List<AfCoachFull> RegistrosDoMesmoTecnico, bool Ambiguo, List<AfCoachFull> Candidatos)>
            ResolverTreinadorApiAsync(
                string nome, long? teamApiId, long? idApiAtual, int? escolhidoId = null,
                CancellationToken ct = default)
        {
            var vazio = new List<AfCoachFull>();
            var resultados = await BuscarTreinadorApiAsync(nome, teamApiId, ct);

            // Fallback: se nada vier com o time, busca só pelo nome.
            if (!resultados.Any() && teamApiId is long)
                resultados = await BuscarTreinadorApiAsync(nome, null, ct);

            if (!resultados.Any())
                return (null, new List<AfCoachFull>(), false, vazio);

            // Se o treinador já tem IdApi, trava no técnico com aquele id. Senão, prefere o
            // resultado cujo time atual bate com o time cadastrado, depois o que tiver mais dados.
            var melhor = resultados
                .OrderByDescending(r => (idApiAtual != null && r.Id == idApiAtual) ? 100 : 0)
                .ThenByDescending(r => r.Team?.Id == teamApiId ? 10 : 0)
                .ThenByDescending(r => r.Age.HasValue ? 1 : 0)
                .First();

            if (!EhStubTreinador(melhor))
                return (melhor, new List<AfCoachFull> { melhor }, false, vazio);

            // O escolhido é um stub — mesmo tendo vencido pela trava do IdApi, ela não pode
            // cimentar um stub. Refaz a busca sem filtro de time e procura, entre os
            // candidatos NÃO-stub, o(s) que casam pelo nome (por tokens, sem acento).
            // A API casa o termo pelos campos name/lastname, então o nome do stub inteiro
            // às vezes não acha o registro completo (ex.: stub "Ceni Rogerio" — o completo
            // "Rogério Ceni" só aparece buscando "ceni"). Busca o nome inteiro e também
            // cada token significativo, unindo os resultados por id.
            var tokensBusca = TokensSignificativos(melhor.Name, nome);
            var candidatos = new Dictionary<int, AfCoachFull>();
            foreach (var termo in new[] { nome.Trim() }.Concat(tokensBusca)
                         .Where(t => t.Length >= 3)
                         .Distinct(StringComparer.OrdinalIgnoreCase))
            {
                foreach (var c in await BuscarTreinadorApiAsync(termo, null, ct))
                    if (c.Id is int cid) candidatos[cid] = c;
            }

            // Compatível = candidato que contém TODOS os tokens do nome do stub. Exigir todos
            // (e não qualquer um) evita que a busca por um token de primeiro nome (ex.: "rogerio")
            // marque como compatível cada "Rogério" da API — {ceni, rogerio} casa com
            // "Rogério Mücke Ceni", mas não com "Rogério Micale".
            var tokensStub = TokensSignificativos(melhor.Name);
            if (tokensStub.Count == 0) tokensStub = TokensSignificativos(nome);

            var compativeis = candidatos.Values
                .Where(c => c.Id != melhor.Id && !EhStubTreinador(c))
                .Where(c =>
                {
                    var tokensCandidato = TokensSignificativos(c.Name, c.Firstname, c.Lastname);
                    return tokensStub.All(tokensCandidato.Contains);
                })
                .ToList();

            if (compativeis.Count == 1)
            {
                var completo = compativeis[0];
                return (completo, new List<AfCoachFull> { completo, melhor }, false, vazio);
            }

            if (compativeis.Count > 1)
            {
                // Homônimos (ex.: os dois "Luís Castro" portugueses da api-football): sem
                // escolha, não dá para saber qual é o técnico certo. Mas se o usuário já
                // escolheu um deles — agora (escolhidoId) ou numa importação anterior, o que
                // ficou gravado no IdApi — a resolução trava nesse registro e o une ao stub,
                // que é quem tem a passagem no time atual.
                var alvo = escolhidoId ?? (idApiAtual is long id ? (int?)id : null);
                if (alvo is int idAlvo &&
                    compativeis.FirstOrDefault(c => c.Id == idAlvo) is AfCoachFull escolhido)
                {
                    return (escolhido, new List<AfCoachFull> { escolhido, melhor }, false, compativeis);
                }

                return (melhor, new List<AfCoachFull> { melhor }, true, compativeis);
            }

            // Nenhum candidato completo compatível encontrado — mantém o stub mesmo.
            return (melhor, new List<AfCoachFull> { melhor }, false, vazio);
        }

        /// <summary>
        /// True quando dois nomes têm exatamente os mesmos tokens significativos, em qualquer
        /// ordem e ignorando acentos — ex.: "Ceni Rogerio" (nome invertido herdado de um stub
        /// da api-football) equivale a "Rogério Ceni". Usado para decidir se o nome local pode
        /// ser corrigido pelo nome canônico da API sem sobrescrever um nome escolhido à mão.
        /// </summary>
        public static bool NomesEquivalentes(string? a, string? b)
        {
            var tokensA = TokensSignificativos(a);
            var tokensB = TokensSignificativos(b);
            return tokensA.Count > 0 && tokensA.Count == tokensB.Count &&
                   tokensA.All(tokensB.Contains);
        }

        // Tokens "significativos" de um ou mais nomes: minúsculas, sem acento, descartando
        // iniciais abreviadas (1–2 chars ou terminando em '.'). Usado para casar o nome de um
        // registro stub (ex.: "Paulo Pezzolano") com o do registro completo (ex.: "P. Pezzolano",
        // firstname/lastname "Pezzolano Suárez").
        private static List<string> TokensSignificativos(params string?[] nomes)
        {
            var tokens = new List<string>();
            foreach (var nome in nomes)
            {
                if (string.IsNullOrWhiteSpace(nome)) continue;
                foreach (var parte in nome.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (parte.EndsWith(".")) continue; // inicial abreviada, ex.: "P."
                    var normalizado = RemoverAcentos(parte).ToLowerInvariant();
                    if (normalizado.Length <= 2) continue; // inicial sem ponto, ex.: "P"
                    if (!tokens.Contains(normalizado)) tokens.Add(normalizado);
                }
            }
            return tokens;
        }

        private static string RemoverAcentos(string texto)
        {
            var decomposto = texto.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder();
            foreach (var c in decomposto)
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    sb.Append(c);
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }

        // ── União do histórico de carreira (para importação via API) ─────────

        // Uma única data "yyyy-MM-dd" (ou null = passagem atual).
        private static DateTime? ParseDataCarreira(string? data) =>
            DateTime.TryParse(data, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt)
                ? dt : null;

        /// <summary>
        /// Une o career de todos os registros do mesmo técnico (ver ResolverTreinadorApiAsync),
        /// deduplicando por time + mês/ano de início (o stub costuma repetir, com o mesmo mês,
        /// a passagem atual que às vezes falta no career do registro completo) e ordenando da
        /// passagem mais recente para a mais antiga.
        /// </summary>
        public static List<AfCoachCareerItem> UnirCarreiras(IEnumerable<AfCoachFull> registros)
        {
            var vistos = new HashSet<(int TeamId, int Ano, int Mes)>();
            var unidas = new List<AfCoachCareerItem>();

            foreach (var registro in registros)
            {
                foreach (var item in registro.Career ?? new List<AfCoachCareerItem>())
                {
                    if (item.Team == null) continue;
                    var inicio = ParseDataCarreira(item.Start);
                    // Team.Id pode vir null (seleções/clubes fora da base da API) —
                    // esses itens são só exibidos na pré-visualização, nunca salvos.
                    var chave = (item.Team.Id ?? 0, inicio?.Year ?? 0, inicio?.Month ?? 0);
                    if (!vistos.Add(chave)) continue;
                    unidas.Add(item);
                }
            }

            return unidas
                .OrderByDescending(i => ParseDataCarreira(i.Start) ?? DateTime.MinValue)
                .ToList();
        }

        /// <summary>Stats null com Erro null: a API respondeu, mas não tem números para o recorte.</summary>
        public async Task<(AfTeamSeasonStats? Stats, string? Erro)> BuscarEstatisticasTimeAsync(
            int teamId, int leagueId, int season, CancellationToken ct = default)
        {
            var url = $"teams/statistics?league={leagueId}&season={season}&team={teamId}";
            var json = await GetStringCachedAsync(url, TimeSpan.FromHours(1), ct);
            return LerEstatisticasTime(json);
        }

        public static (AfTeamSeasonStats? Stats, string? Erro) LerEstatisticasTime(string json)
        {
            if (LerErroApi(json) is { } erro) return (null, erro);

            // Sem dados, "response" vem como lista vazia ou com a liga toda nula, e não
            // como o objeto de estatísticas.
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("response", out var r) || r.ValueKind != JsonValueKind.Object ||
                !r.TryGetProperty("league", out var liga) || liga.ValueKind != JsonValueKind.Object ||
                !liga.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.Number)
                return (null, null);

            return (r.Deserialize<AfTeamSeasonStats>(_json), null);
        }

        // Transferências de um clube (/transfers?team=X). A API ignora qualquer
        // filtro de data — devolve o histórico inteiro do clube — então o recorte
        // por temporada é feito por quem consome (TimesController.TransferenciasApi).
        // Cache de 6h: é uma resposta grande (centenas de jogadores) e o mercado
        // não muda de minuto em minuto.
        public async Task<List<AfTransfersEntry>> BuscarTransferenciasTimeAsync(
            int teamId, CancellationToken ct = default)
        {
            if (teamId <= 0) return new();
            var url = $"transfers?team={teamId}";
            var json = await GetStringCachedAsync(url, TimeSpan.FromHours(6), ct);
            var resp = JsonSerializer.Deserialize<ApiFootballResponse<AfTransfersEntry>>(json, _json);
            return resp?.Response ?? new();
        }

        // Clubes de uma liga na temporada informada (/teams?league=X&season=Y).
        // Cacheado por 12h: o elenco de clubes de uma liga praticamente não muda
        // dentro da temporada e a tela de transferência manual repete a consulta.
        public async Task<List<AfTeamCatalogo>> BuscarClubesDaLigaAsync(
            int leagueId, int season, CancellationToken ct = default)
        {
            var entradas = await BuscarEntradasClubesDaLigaAsync(leagueId, season, ct);
            return entradas
                .Select(e => e.Team)
                .Where(t => !t.National)   // seleções não entram em transferência de clube
                .OrderBy(t => t.Name)
                .ToList();
        }

        // Mesma consulta, mas devolvendo a entrada completa (time + estádio).
        // Como o cache é compartilhado, aproveitar o estádio daqui não gasta
        // requisição extra depois de a lista de clubes já ter sido carregada.
        public async Task<List<AfTeamsEntry>> BuscarEntradasClubesDaLigaAsync(
            int leagueId, int season, CancellationToken ct = default)
        {
            var url = $"teams?league={leagueId}&season={season}";
            var json = await GetStringCachedAsync(url, TimeSpan.FromHours(12), ct);
            var resp = JsonSerializer.Deserialize<ApiFootballResponse<AfTeamsEntry>>(json, _json);
            return resp?.Response ?? new();
        }

        // Ficha de uma liga pelo id da api-football (/leagues?id=X). Serve para validar
        // um código que não está no dump estático de wwwroot/data — o dump é um recorte
        // e fica desatualizado, mas a API sabe de todas as ligas. Cacheado por 7 dias:
        // nome e escudo de liga não mudam, e assim revalidar não gasta requisição.
        public async Task<AfLeaguesEntry?> BuscarLigaApiAsync(int leagueId, CancellationToken ct = default)
        {
            if (leagueId <= 0) return null;
            var url = $"leagues?id={leagueId}";
            var json = await GetStringCachedAsync(url, TimeSpan.FromDays(7), ct);
            var resp = JsonSerializer.Deserialize<ApiFootballResponse<AfLeaguesEntry>>(json, _json);
            return resp?.Response?.FirstOrDefault();
        }

        // Ficha de um clube pelo id da api-football (/teams?id=X). É o único
        // endpoint que traz o estádio DO CLUBE (nó "venue"); o venue do fixture
        // é o local daquela partida. Cacheado por 7 dias: estádio quase não muda.
        public async Task<AfTeamsEntry?> BuscarTimeApiAsync(int idApi, CancellationToken ct = default)
        {
            if (idApi <= 0) return null;
            var url = $"teams?id={idApi}";
            var json = await GetStringCachedAsync(url, TimeSpan.FromDays(7), ct);
            var resp = JsonSerializer.Deserialize<ApiFootballResponse<AfTeamsEntry>>(json, _json);
            return resp?.Response?.FirstOrDefault();
        }

        // Preenche o estádio do time a partir da API, sem sobrescrever o que já
        // estiver salvo (o usuário pode ter ajustado à mão). Retorna true se
        // algo mudou — quem chamou é responsável pelo SaveChanges.
        public static bool AplicarEstadio(Time time, AfVenueCatalogo? venue)
        {
            if (venue == null || string.IsNullOrWhiteSpace(venue.Name)) return false;

            var alterado = false;

            if (string.IsNullOrWhiteSpace(time.EstadioNome))
            {
                time.EstadioNome = venue.Name!.Trim();
                alterado = true;
            }
            if (string.IsNullOrWhiteSpace(time.EstadioCidade) && !string.IsNullOrWhiteSpace(venue.City))
            {
                time.EstadioCidade = venue.City!.Trim();
                alterado = true;
            }
            if (time.EstadioCapacidade == null && venue.Capacity is > 0)
            {
                time.EstadioCapacidade = venue.Capacity;
                alterado = true;
            }
            if (string.IsNullOrWhiteSpace(time.EstadioGramado) && !string.IsNullOrWhiteSpace(venue.Surface))
            {
                time.EstadioGramado = venue.Surface!.Trim();
                alterado = true;
            }
            if (string.IsNullOrWhiteSpace(time.EstadioImagemUrl) && !string.IsNullOrWhiteSpace(venue.Image))
            {
                time.EstadioImagemUrl = venue.Image!.Trim();
                alterado = true;
            }

            // A cidade do clube nasce como "Importado" na criação automática:
            // aproveita a cidade do estádio para deixar o perfil apresentável.
            if (!string.IsNullOrWhiteSpace(time.EstadioCidade) &&
                (string.IsNullOrWhiteSpace(time.Cidade) || time.Cidade == "Importado"))
            {
                time.Cidade = time.EstadioCidade!;
                alterado = true;
            }

            return alterado;
        }

        // Traduz o nome do clube da API para o padrão usado no banco — mesma
        // regra da importação de jogos, para não criar "Al Sadd" e "Al-Sadd".
        public static string TraduzirNomeClube(string nomeOriginal) => TraduzirNomeTIme(nomeOriginal);

        public async Task<List<AfFixture>> BuscarH2HAsync(
            int teamId1, int teamId2, int last = 5, CancellationToken ct = default)
        {
            var url = $"fixtures/headtohead?h2h={teamId1}-{teamId2}&last={last}";
            var json = await GetStringCachedAsync(url, TimeSpan.FromHours(1), ct);
            var resp = JsonSerializer.Deserialize<ApiFootballResponse<AfFixture>>(json, _json);
            return resp?.Response ?? new();
        }

        // Calendário de um time na temporada, em todas as competições
        // (/fixtures?team=X&season=Y). Para seleções a temporada é o ano civil.
        public async Task<List<AfFixture>> BuscarFixturesDoTimeAsync(
            int teamIdApi, int season, CancellationToken ct = default)
        {
            var url = $"fixtures?team={teamIdApi}&season={season}";
            var json = await GetStringCachedAsync(url, TimeSpan.FromMinutes(10), ct);
            var resp = JsonSerializer.Deserialize<ApiFootballResponse<AfFixture>>(json, _json);
            return resp?.Response ?? new();
        }

        private async Task<List<AfFixture>> BuscarFixturesAsync(
            int leagueId, int season, CancellationToken ct, int? teamIdApi = null)
        {
            var url = $"fixtures?league={leagueId}&season={season}";
            if (teamIdApi > 0) url += $"&team={teamIdApi}";
            var json = await _http.GetStringAsync(url, ct);
            var resp = JsonSerializer.Deserialize<ApiFootballResponse<AfFixture>>(json, _json);
            return resp?.Response ?? new();
        }

        // Identifica se o Round pertence à fase de grupos. Só nesse caso a letra do grupo
        // (A, B, C...) é resolvida via standings; em qualquer outra fase (preliminares ou
        // mata-mata) o próprio Round é o identificador. Round vazio é tratado como fase de
        // grupos para preservar o fallback via standings de jogos sem round preenchido.
        private static bool EhFaseDeGrupos(string? round) =>
            string.IsNullOrWhiteSpace(round) ||
            round.Contains("Group", StringComparison.OrdinalIgnoreCase);

        // Mapa TeamId → nome do grupo (ex.: "Group A"), a partir do endpoint /standings.
        // Necessário porque fixtures só trazem o grupo depois que os jogos da fase
        // de grupos existem; standings tem o grupo de cada time desde o sorteio.
        private async Task<Dictionary<int, string>> BuscarGruposPorTimeAsync(
            int leagueId, int season, CancellationToken ct)
        {
            var mapa = new Dictionary<int, string>();
            try
            {
                var url = $"standings?league={leagueId}&season={season}";
                var json = await _http.GetStringAsync(url, ct);
                var resp = JsonSerializer.Deserialize<ApiFootballResponse<AfStandingsEntry>>(json, _json);
                var grupos = resp?.Response.FirstOrDefault()?.League.Standings ?? new();

                // Liga de tabela única (Bundesliga, Brasileirão...) devolve UM standings cujo
                // "group" é o nome da própria competição. Usar isso como Jogo.Grupo faria a
                // liga inteira parecer uma fase à parte — só mapeia quando há grupos de verdade.
                if (grupos.Count < 2) return mapa;

                foreach (var grupo in grupos)
                    foreach (var entrada in grupo)
                        if (entrada.Team.Id > 0 &&
                            !string.IsNullOrWhiteSpace(entrada.Group) &&
                            !entrada.Group.Equals("Group Stage", StringComparison.OrdinalIgnoreCase))
                            mapa[entrada.Team.Id] = entrada.Group!;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex,
                    "[ApiFoot] Falha ao buscar standings/grupos league={L} season={S}", leagueId, season);
            }
            return mapa;
        }

        // Serializa fx.Statistics (posse, finalizações, etc.) num JSON simples
        // [{ "TimeId": 22, "Stats": { "Ball Possession": "48%", ... } }, ...] guardado em Jogo.EstatisticasJson.
        private static string? MontarEstatisticasJson(AfFixture fx)
        {
            if (!fx.Statistics.Any()) return null;

            var lista = fx.Statistics.Select(ts => new
            {
                TimeId = ts.Team.Id,
                Stats = ts.Statistics
                    .Where(s => !string.IsNullOrWhiteSpace(s.Type))
                    .GroupBy(s => s.Type)
                    .ToDictionary(g => g.Key, g => g.First().Value)
            }).ToList();

            return JsonSerializer.Serialize(lista);
        }

        private async Task<AfFixture?> BuscarDetalhesFixtureAsync(long fixtureId, CancellationToken ct)
        {
            var url = $"fixtures?id={fixtureId}";
            var json = await _http.GetStringAsync(url, ct);
            var resp = JsonSerializer.Deserialize<ApiFootballResponse<AfFixture>>(json, _json);
            return resp?.Response.FirstOrDefault();
        }

        /// <summary>
        /// Detalhes do fixture já com a troca de identidade dos times desfeita (ver
        /// CorrigirTimesTrocadosAsync). Todo caminho que grava jogo a partir do fixture
        /// passa por aqui — senão um corrigia o mando e o seguinte desfazia.
        /// </summary>
        private async Task<AfFixture?> BuscarDetalhesCorrigidoAsync(
            FutebolContext context, long fixtureId, CancellationToken ct)
        {
            var fx = await BuscarDetalhesFixtureAsync(fixtureId, ct);
            if (fx != null)
            {
                await CorrigirTimesTrocadosAsync(context, fx, ct);
                await SepararIdsRepetidosAsync(context, fx, ct);
            }
            return fx;
        }

        /// <summary>
        /// Desfaz no fixture o id que a api-football mandou para duas pessoas (ver
        /// IdRepetidoApiFootball), antes que os números de uma sejam gravados na outra.
        /// </summary>
        private async Task SepararIdsRepetidosAsync(FutebolContext context, AfFixture fx, CancellationToken ct)
        {
            if (!fx.Lineups.Any()) return;

            var ids = fx.Lineups.SelectMany(l => l.StartXI.Concat(l.Substitutes))
                .Select(p => (long)(p.Player.Id ?? 0))
                .Concat(fx.Players.SelectMany(t => t.Players).Select(p => (long)p.Player.Id))
                .Where(id => id > 0).Distinct().ToList();
            var times = new int?[] { fx.Teams.Home.Id, fx.Teams.Away.Id };

            var cadastros = (await context.Jogadores.AsNoTracking()
                    .Where(j => (j.IdApi != null && ids.Contains(j.IdApi.Value)) ||
                                times.Contains(j.Time.IdApi) ||
                                (j.Selecao != null && times.Contains(j.Selecao.IdApi)))
                    .Select(j => new
                    {
                        j.IdApi, j.Nome, j.PrimeiroNome, j.UltimoNome, j.NumeroCamisa, j.Posicao,
                        TimeIdApi = j.Time.IdApi,
                        SelecaoIdApi = j.Selecao != null ? j.Selecao.IdApi : (int?)null
                    })
                    .ToListAsync(ct))
                .Select(j => new IdRepetidoApiFootball.Cadastro(j.IdApi, j.Nome,
                    $"{j.PrimeiroNome} {j.UltimoNome}".Trim(), j.NumeroCamisa, j.Posicao, j.TimeIdApi, j.SelecaoIdApi))
                .ToList();

            var avisos = IdRepetidoApiFootball.Separar(fx, cadastros);
            if (avisos.Count == 0) return;

            var detalhes = $"apifoot:{fx.Fixture.Id} {fx.Teams.Home.Name} × {fx.Teams.Away.Name}: {string.Join("; ", avisos)}";
            _logger.LogWarning("[ApiFoot] Id repetido na fonte: {Detalhes}", detalhes);

            // O mesmo jogo volta a cada sincronização; o aviso só precisa entrar uma vez.
            if (!await context.TransfermarktSincronizacaoLogs.AnyAsync(l =>
                    l.Tipo == LogFonteExterna.TipoApiFootball && l.Detalhes == detalhes, ct))
                await LogFonteExterna.RegistrarAsync(context, LogFonteExterna.TipoApiFootball,
                    "id repetido para dois jogadores", false, null, detalhes, ct);
        }

        /// <summary>O jogo já gravado para este fixture está com casa e visitante ao contrário do fixture?</summary>
        private static Task<bool> MandoDivergeDoCadastroAsync(FutebolContext context, AfFixture fx, CancellationToken ct)
        {
            var link = $"apifoot:{fx.Fixture.Id}";
            return context.Jogos.AnyAsync(j =>
                j.LinkDetalhes == link &&
                j.TimeCasa.IdApi == fx.Teams.Away.Id &&
                j.TimeVisitante.IdApi == fx.Teams.Home.Id, ct);
        }

        // ── Persistência ──────────────────────────────────────────────────────

        private async Task IncluirOuAtualizarJogo(
            FutebolContext context,
            Competicao competicao,
            AfFixture fx,
            Time timeCasa,
            Time timeVis,
            string? grupo,
            int season,
            Guid cicloId,
            CancellationToken ct,
            int rodadaInferida = 0)
        {
            var data = fx.Fixture.Date.HasValue
                ? fx.Fixture.Date.Value.UtcDateTime
                : (DateTime?)null;

            // Round sem número ("Group Stage") usa a rodada deduzida dos confrontos.
            var rodada = ParseRodada(fx.League.Round);
            if (rodada == 0) rodada = rodadaInferida;
            var fixtureIdStr = $"apifoot:{fx.Fixture.Id}";
            var finalizado = StatusFinalizados.Contains(fx.Fixture.Status.Short);

            // Anti-duplicata. O fixture id é único na api-football e identifica a partida
            // sozinho; o casamento por confronto só vale dentro da MESMA temporada — sem
            // isso, trocar o link da competição de 2025 para 2026 fazia o mesmo confronto
            // na mesma rodada casar com o jogo do ano anterior e reescrevê-lo como 2026.
            // E o confronto só casa com jogo que ainda não tem fixture da api-football:
            // um jogo com outro apifoot:ID já é outra partida. Amistosos vêm todos com
            // round "Friendly International" (Rodada 0), então Austrália x Brasil de 25/09
            // e de 29/09/2026 caíam no mesmo registro e o segundo nunca era criado.
            var existente = await context.Jogos
                .Where(j =>
                    j.CompeticaoId == competicao.Id &&
                    (j.LinkDetalhes == fixtureIdStr ||
                        (j.Temporada == season &&
                         j.TimeCasaId == timeCasa.Id &&
                         j.TimeVisitanteId == timeVis.Id &&
                         j.Rodada == rodada &&
                         (j.LinkDetalhes == null || !j.LinkDetalhes.StartsWith("apifoot:")))))
                .OrderByDescending(j => j.LinkDetalhes == fixtureIdStr)
                .FirstOrDefaultAsync(ct);

            if (existente != null)
            {
                // Atualiza os dados da partida mesmo que o jogo já tenha sido analisado.
                // As posições em campo (escalação) e as observações nunca são tocadas aqui.
                await AlinharMandoAoFixtureAsync(context, existente, fx, ct);
                if (data.HasValue) existente.Data = data;
                if (rodada > 0) existente.Rodada = rodada;
                existente.Temporada = season;
                existente.LinkDetalhes = fixtureIdStr;
                // Jogo de mata-mata que ficou com a letra de grupo antiga ("Group E") porque
                // a resolução anterior caía no standings da fase de grupos — auto-corrige.
                var grupoStaleDeGrupos = !EhFaseDeGrupos(fx.League.Round) &&
                    existente.Grupo != null &&
                    existente.Grupo.StartsWith("Group", StringComparison.OrdinalIgnoreCase);
                // Jogo de liga que ficou com o nome da competição em Grupo ("Bundesliga") por
                // causa do standings de tabela única — não é rodada nem grupo reconhecível,
                // então é substituído pelo round atual da API ("Regular Season - 15").
                var grupoStaleDeLiga = !string.IsNullOrWhiteSpace(existente.Grupo) &&
                    FaseJogoClassifier.Classificar(existente.Grupo) == FaseCategoria.Indefinida;
                // Jogo de grupo gravado com o round genérico ("World Cup Women U17 - 1") antes
                // de o grupo ser conhecido — troca pela letra assim que ela aparece.
                var grupoSemLetra = FaseJogoClassifier.Classificar(grupo) == FaseCategoria.Grupos &&
                    FaseJogoClassifier.Classificar(existente.Grupo) != FaseCategoria.Grupos;
                var grupoDesatualizado = string.IsNullOrWhiteSpace(existente.Grupo) ||
                    existente.Grupo.Equals("Group Stage", StringComparison.OrdinalIgnoreCase) ||
                    grupoStaleDeGrupos || grupoStaleDeLiga || grupoSemLetra;
                if (grupoDesatualizado && !string.IsNullOrWhiteSpace(grupo))
                    existente.Grupo = grupo;

                // Estádio e árbitro só costumam ficar disponíveis na API perto/depois da
                // partida — jogo criado como "Agendado" nasce sem esses dados, então
                // preenche aqui assim que a API passar a informá-los.
                if (string.IsNullOrWhiteSpace(existente.Estadio) && !string.IsNullOrWhiteSpace(fx.Fixture.Venue?.Name))
                    existente.Estadio = fx.Fixture.Venue!.Name;
                if (string.IsNullOrWhiteSpace(existente.Arbitro) && !string.IsNullOrWhiteSpace(fx.Fixture.Referee))
                    existente.Arbitro = fx.Fixture.Referee;

                if (fx.Statistics.Any())
                    existente.EstatisticasJson = MontarEstatisticasJson(fx);

                if (finalizado && fx.Goals.Home.HasValue &&
                    (existente.PlacarCasa != fx.Goals.Home ||
                     existente.PlacarVisitante != fx.Goals.Away))
                {
                    existente.PlacarCasa = fx.Goals.Home;
                    existente.PlacarVisitante = fx.Goals.Away;
                    existente.Status = "Finalizado";
                    existente.Atualizado = 1;
                }

                if (finalizado)
                {
                    // Disputa de pênaltis (mata-mata): só vem preenchida quando houve.
                    existente.PenaltisCasa = fx.Score.Penalty.Home;
                    existente.PenaltisVisitante = fx.Score.Penalty.Away;

                    // Jogo criado como "Agendado" nasceu com a formação padrão (a 1ª da tabela).
                    // Agora que a lineup real chegou, corrige a formação do jogo para bater com o
                    // campo (fonte de verdade da API). Só atualiza a formação do jogo — as posições
                    // em campo (escalação) e observações continuam preservadas.
                    if (fx.Lineups.Any())
                    {
                        var formCasaStr = fx.Lineups.FirstOrDefault(l => l.Team.Id == fx.Teams.Home.Id)?.Formation;
                        var formVisStr  = fx.Lineups.FirstOrDefault(l => l.Team.Id == fx.Teams.Away.Id)?.Formation;
                        if (!string.IsNullOrWhiteSpace(formCasaStr))
                            existente.FormacaoCasaId = (await ObterOuCriarFormacao(context, formCasaStr, ct)).Id;
                        if (!string.IsNullOrWhiteSpace(formVisStr))
                            existente.FormacaoVisitanteId = (await ObterOuCriarFormacao(context, formVisStr, ct)).Id;
                    }

                    var temEscalacao = await context.Escalacoes
                        .AnyAsync(e => e.JogoId == existente.Id && e.JogadorId != null, ct);

                    if (!temEscalacao && fx.Lineups.Any())
                    {
                        // Primeira importação: traz escalação, eventos e estatísticas.
                        await ImportarLineupEEventos(context, existente,
                            fx, timeCasa, timeVis, cicloId, ct);
                    }
                    else
                    {
                        // Escalação que veio de outra fonte (FotMob/ESPN) ou API que só
                        // publicou os lances depois: a importação acima não roda mais e o
                        // jogo ficava sem nenhum evento para sempre.
                        var eventosImportados = await ImportarEventosFaltantesAsync(context,
                            competicao.Nome, existente, fx, timeCasa, timeVis, cicloId, ct);

                        // A api-football revisa autor de gol, gol contra e assistência até
                        // um ou dois dias depois do jogo, e a importação acima só roda uma
                        // vez. Jogo recente é conferido de novo a cada sincronização.
                        if (!eventosImportados && temEscalacao && fx.Events.Any() &&
                            existente.Data >= DateTime.UtcNow - JanelaConferenciaGols)
                            await ReimportarGolsSeCorrigidosAsync(context, competicao, existente,
                                fx, timeCasa, timeVis, cicloId, ct);

                        // Jogo já escalado/analisado: atualiza só as estatísticas reais dos
                        // jogadores, preservando as posições em campo e as observações.
                        if (fx.Players.Any())
                            await SalvarEstatisticasJogadoresAsync(context, existente, fx, ct);
                    }
                }

                return;
            }

            // Novo jogo
            var formacaoCasaStr = fx.Lineups.FirstOrDefault(l => l.Team.Id == fx.Teams.Home.Id)?.Formation;
            var formacaoVisStr  = fx.Lineups.FirstOrDefault(l => l.Team.Id == fx.Teams.Away.Id)?.Formation;

            var formCasa = await ObterOuCriarFormacao(context, formacaoCasaStr, ct);
            var formVis  = await ObterOuCriarFormacao(context, formacaoVisStr, ct);

            var jogo = new Jogo
            {
                CompeticaoId      = competicao.Id,
                TimeCasa          = timeCasa,
                TimeVisitante     = timeVis,
                Data              = data,
                Rodada            = rodada,
                Temporada         = season,
                PlacarCasa        = finalizado ? fx.Goals.Home : null,
                PlacarVisitante   = finalizado ? fx.Goals.Away : null,
                PenaltisCasa      = finalizado ? fx.Score.Penalty.Home : null,
                PenaltisVisitante = finalizado ? fx.Score.Penalty.Away : null,
                Grupo             = grupo,
                Status            = finalizado ? "Finalizado" : "Agendado",
                Atualizado        = finalizado ? 1 : 0,
                FormacaoCasaId    = formCasa.Id,
                FormacaoVisitanteId = formVis.Id,
                LinkDetalhes      = fixtureIdStr,
                Estadio           = fx.Fixture.Venue?.Name,
                Arbitro           = fx.Fixture.Referee,
                EstatisticasJson  = fx.Statistics.Any() ? MontarEstatisticasJson(fx) : null
            };

            context.Jogos.Add(jogo);
            await context.SaveChangesAsync(ct);

            Log(context, cicloId, "Jogo", "Criado",
                competicaoNome: competicao.Nome,
                timeNome: $"{timeCasa.Nome} × {timeVis.Nome}",
                jogoDescricao: rodada > 0
                    ? $"Rodada {rodada} | {data?.ToString("dd/MM/yyyy") ?? "sem data"}"
                    : data?.ToString("dd/MM/yyyy") ?? "sem data",
                detalhes: finalizado
                    ? $"Placar: {fx.Goals.Home}×{fx.Goals.Away}"
                    : "Agendado");

            if (finalizado && fx.Lineups.Any())
                await ImportarLineupEEventos(context, jogo, fx, timeCasa, timeVis, cicloId, ct);
            else
                AdicionarEscalacaoVazia(context, jogo, formCasa, formVis);
        }

        /// <summary>
        /// Desfaz, no próprio fixture, a troca de identidade dos times que a api-football
        /// às vezes publica: o lado da casa inteiro — escalação, gols, cartões, placar —
        /// é de um clube, mas vem com o id e o nome do adversário. Foi a final da
        /// Libertadores Feminina de 31/10/2026 (fixture 1647773): "Cruzeiro W" mandante
        /// com Lelê, Gabi Zanotti e Tamires, todas do Corinthians, e o 3×2 do Corinthians
        /// dado ao Cruzeiro. O FotMob tinha a partida certa.
        ///
        /// Quem define o time é quem está em campo: quando as DUAS escalações têm, na
        /// maioria, jogadores cadastrados no clube do outro lado, os ids/nomes de time
        /// são trocados em tudo (times, lineups, eventos, estatísticas). Placar, gols por
        /// lado e cores ficam onde estão — pertencem aos jogadores. Daí para frente o
        /// fluxo normal resolve o resto: o mando gravado diverge do fixture e é invertido
        /// (InverterMandoAsync), e AvaliarLineups passa a ver as escalações alinhadas.
        ///
        /// Sem lineups não há como saber, e o fixture fica como veio. Lineup cruzada de
        /// um lado só continua sendo barrada em AvaliarLineups.
        /// </summary>
        /// <returns>true quando o fixture foi corrigido.</returns>
        private async Task<bool> CorrigirTimesTrocadosAsync(
            FutebolContext context, AfFixture fx, CancellationToken ct)
        {
            int casa = fx.Teams.Home.Id, fora = fx.Teams.Away.Id;
            if (casa <= 0 || fora <= 0 || casa == fora || fx.Lineups.Count < 2) return false;

            var idsApi = fx.Lineups
                .SelectMany(l => l.StartXI.Concat(l.Substitutes))
                .Select(lp => (long)(lp.Player.Id ?? 0))
                .Where(id => id > 0)
                .Distinct()
                .ToList();
            if (idsApi.Count == 0) return false;

            // IdApi do time (TimeId) de cada jogador conhecido. SelecaoId fica de fora: é
            // justamente o que uma importação cruzada anterior já pode ter estragado. E o
            // flag EhSelecao do time também — há competição de clubes marcada como de
            // seleções (Libertadores Feminina), e pular esses times era o que deixava a
            // escalação trocada passar por AvaliarLineups.
            var clubePorJogador = (await context.Jogadores
                    .Where(j => j.IdApi != null && idsApi.Contains(j.IdApi.Value))
                    .Select(j => new { IdApi = j.IdApi!.Value, ClubeApi = j.Time.IdApi })
                    .ToListAsync(ct))
                .GroupBy(j => j.IdApi)
                .ToDictionary(g => g.Key, g => g.Select(x => x.ClubeApi).ToHashSet());

            var cruzadosTotal = 0;
            foreach (var lineup in fx.Lineups)
            {
                var proprio = lineup.Team.Id;
                if (proprio != casa && proprio != fora) return false;
                var adversario = proprio == casa ? fora : casa;

                int alinhados = 0, cruzados = 0;
                foreach (var lp in lineup.StartXI.Concat(lineup.Substitutes))
                {
                    if (!clubePorJogador.TryGetValue(lp.Player.Id ?? 0, out var clubes)) continue;
                    if (clubes.Contains(proprio)) alinhados++;
                    else if (clubes.Contains(adversario)) cruzados++;
                }

                if (cruzados <= alinhados || cruzados < 2) return false;
                cruzadosTotal += cruzados;
            }
            if (cruzadosTotal < MinIndiciosLineupCruzada) return false;

            _logger.LogWarning(
                "[ApiFoot] Fixture {Id}: times trocados na api-football ({Casa} × {Fora}, {N} jogadores do outro lado) — corrigindo para {NovaCasa} × {NovoFora}.",
                fx.Fixture.Id, fx.Teams.Home.Name, fx.Teams.Away.Name, cruzadosTotal, fx.Teams.Away.Name, fx.Teams.Home.Name);

            var (idCasa, nomeCasa, logoCasa) = (fx.Teams.Home.Id, fx.Teams.Home.Name, fx.Teams.Home.Logo);
            (fx.Teams.Home.Id, fx.Teams.Home.Name, fx.Teams.Home.Logo) =
                (fx.Teams.Away.Id, fx.Teams.Away.Name, fx.Teams.Away.Logo);
            (fx.Teams.Away.Id, fx.Teams.Away.Name, fx.Teams.Away.Logo) = (idCasa, nomeCasa, logoCasa);

            // O lado não muda, só o rótulo: o que dizia o id antigo da casa passa a
            // dizer o novo mandante, e o mesmo para o visitante.
            var antigoParaNovo = new Dictionary<int, AfTeam> { [casa] = fx.Teams.Home, [fora] = fx.Teams.Away };

            void Retrocar(AfTeamRef r)
            {
                if (!antigoParaNovo.TryGetValue(r.Id, out var novo)) return;
                (r.Id, r.Name, r.Logo) = (novo.Id, novo.Name, novo.Logo);
            }
            foreach (var l in fx.Lineups) Retrocar(l.Team);
            foreach (var e in fx.Events) Retrocar(e.Team);
            foreach (var s in fx.Statistics) Retrocar(s.Team);
            foreach (var p in fx.Players) Retrocar(p.Team);

            fx.TimesTrocadosCorrigidos = true;
            return true;
        }

        /// <summary>
        /// Põe casa e visitante do jogo gravado na ordem do fixture, quando estão ao
        /// contrário. Dois casos bem diferentes:
        ///
        /// - Mando corrigido pela própria API (jogo de volta cadastrado antes de definir
        ///   quem manda): o lado de tudo que foi gravado está trocado — InverterMandoAsync.
        /// - Times trocados na API e desfeitos aqui (fx.TimesTrocadosCorrigidos): o jogo
        ///   foi gravado com o rótulo errado, mas placar, escalação e lances estão no lado
        ///   certo — são de quem estava em campo. Só os times trocam de lugar; virar o
        ///   resto devolveria o 3×2 ao Cruzeiro. E o que a importação cruzada deixou nos
        ///   jogadores é desfeito (RepararJogadoresDeImportacaoCruzadaAsync).
        /// </summary>
        /// <returns>true quando o jogo foi mexido.</returns>
        private async Task<bool> AlinharMandoAoFixtureAsync(
            FutebolContext context, Jogo jogo, AfFixture fx, CancellationToken ct)
        {
            var casa = jogo.TimeCasa ?? await context.Times.FindAsync(new object[] { jogo.TimeCasaId }, ct);
            var vis = jogo.TimeVisitante ?? await context.Times.FindAsync(new object[] { jogo.TimeVisitanteId }, ct);
            if (casa == null || vis == null) return false;
            if (casa.IdApi != fx.Teams.Away.Id || vis.IdApi != fx.Teams.Home.Id) return false;

            if (!fx.TimesTrocadosCorrigidos)
            {
                _logger.LogWarning("[ApiFoot] Jogo {Id}: mando invertido em relação à API — corrigindo para {Casa} × {Vis}.",
                    jogo.Id, fx.Teams.Home.Name, fx.Teams.Away.Name);
                await InverterMandoAsync(context, jogo, ct);
                return true;
            }

            _logger.LogWarning("[ApiFoot] Jogo {Id}: gravado com os times trocados pela api-football — corrigindo para {Casa} × {Vis}.",
                jogo.Id, vis.Nome, casa.Nome);

            (jogo.TimeCasaId, jogo.TimeVisitanteId) = (vis.Id, casa.Id);
            (jogo.TimeCasa, jogo.TimeVisitante) = (vis, casa);
            await RepararJogadoresDeImportacaoCruzadaAsync(context, jogo, fx, ct);
            await context.SaveChangesAsync(ct);

            // Escalação de cada usuário: as copiadas da importação estão no lado certo,
            // mas as montadas a partir do elenco seguiram o mandante errado. O time da
            // jogadora (já reparado acima) decide o lado de todas.
            int casaId = jogo.TimeCasaId, visId = jogo.TimeVisitanteId;
            await context.Escalacoes
                .Where(e => e.JogoId == jogo.Id && e.Jogador != null &&
                            (e.Jogador.TimeId == casaId || e.Jogador.SelecaoId == casaId) &&
                            e.Jogador.TimeId != visId && e.Jogador.SelecaoId != visId)
                .ExecuteUpdateAsync(u => u.SetProperty(e => e.IsTimeCasa, true), ct);
            await context.Escalacoes
                .Where(e => e.JogoId == jogo.Id && e.Jogador != null &&
                            (e.Jogador.TimeId == visId || e.Jogador.SelecaoId == visId) &&
                            e.Jogador.TimeId != casaId && e.Jogador.SelecaoId != casaId)
                .ExecuteUpdateAsync(u => u.SetProperty(e => e.IsTimeCasa, false), ct);
            return true;
        }

        /// <summary>
        /// Desfaz nos jogadores o que uma escalação importada com os times trocados
        /// deixou. Só acontecia quando AvaliarLineups não barrava a importação — clube
        /// marcado como seleção (competição com EhSelecaoNacional), que a trava pula:
        ///
        /// - SelecaoId apontando para o adversário (o "time seleção" em que a jogadora
        ///   apareceu escalada);
        /// - jogador sem id na API criado no time adversário;
        /// - transferência registrada por este jogo para o adversário.
        ///
        /// Mexe só em quem está nas escalações deste fixture, e só no que aponta para o
        /// outro lado DESTE jogo. Jogador sem id que já jogou outra partida pelo time em
        /// que está fica como está — aí o cadastro não veio daqui.
        /// </summary>
        private async Task RepararJogadoresDeImportacaoCruzadaAsync(
            FutebolContext context, Jogo jogo, AfFixture fx, CancellationToken ct)
        {
            var reparados = 0;
            foreach (var lineup in fx.Lineups)
            {
                var ehCasa = lineup.Team.Id == fx.Teams.Home.Id;
                var certo = ehCasa ? jogo.TimeCasa : jogo.TimeVisitante;
                var errado = ehCasa ? jogo.TimeVisitante : jogo.TimeCasa;
                int? selecaoCerta = certo.EhSelecao ? certo.Id : null;

                foreach (var lp in lineup.StartXI.Concat(lineup.Substitutes))
                {
                    var idApi = lp.Player.Id ?? 0;
                    Jogador? jogador;
                    if (idApi > 0)
                        jogador = await context.Jogadores.FirstOrDefaultAsync(j => j.IdApi == idApi, ct);
                    else if (!string.IsNullOrWhiteSpace(lp.Player.Name))
                        jogador = await context.Jogadores.FirstOrDefaultAsync(j =>
                            (j.IdApi == null || j.IdApi == 0) && j.Nome == lp.Player.Name &&
                            j.TimeId == errado.Id &&
                            !context.Escalacoes.Any(e => e.JogadorId == j.Id && e.JogoId != jogo.Id), ct);
                    else continue;
                    if (jogador == null) continue;

                    var mudou = false;
                    if (jogador.TimeId == errado.Id)
                    {
                        var transferencia = await context.Transferencias.FirstOrDefaultAsync(t =>
                            t.JogadorId == jogador.Id && t.JogoId == jogo.Id && t.TimeDestinoId == errado.Id, ct);
                        if (transferencia?.TimeOrigemId is int origem)
                        {
                            jogador.TimeId = origem;
                            context.Transferencias.Remove(transferencia);
                            mudou = true;
                        }
                        else if (idApi <= 0 && await FundirEmHomonimoAsync(context, jogo, jogador, certo, ct))
                        {
                            reparados++;
                            continue;
                        }
                        else if (idApi <= 0 || !await context.Escalacoes.AnyAsync(e =>
                                     e.JogadorId == jogador.Id && e.JogoId != jogo.Id, ct))
                        {
                            // Criado por esta partida no time errado.
                            jogador.TimeId = certo.Id;
                            mudou = true;
                        }
                    }
                    if (jogador.SelecaoId == errado.Id)
                    {
                        jogador.SelecaoId = jogador.TimeId == certo.Id ? selecaoCerta : null;
                        mudou = true;
                    }
                    if (mudou) reparados++;
                }
            }

            if (reparados > 0)
                _logger.LogWarning("[ApiFoot] Jogo {Id}: {N} jogador(es) devolvidos ao time certo após importação com os times trocados.",
                    jogo.Id, reparados);
        }

        /// <summary>
        /// Jogador sem id criado no time errado por uma importação cruzada, quando o time
        /// certo já tem um cadastro com o mesmo nome (ex.: "B. Aquino" com id no Corinthians, e uma
        /// cópia sem id no Cruzeiro). O que a cópia tem NESTA partida passa para o
        /// cadastro verdadeiro e a cópia é apagada.
        ///
        /// Só funde cópia que não tem nada além desta partida e nada escrito por usuário
        /// (nota, craque, marcação, observação, anotação, escalação padrão) — nesses
        /// casos devolve false e quem chamou só a muda de time.
        /// </summary>
        private async Task<bool> FundirEmHomonimoAsync(
            FutebolContext context, Jogo jogo, Jogador copia, Time certo, CancellationToken ct)
        {
            // Nome exato, como ResolverJogador procura no time: com nome aproximado a
            // cópia seria fundida e a importação seguinte a criaria de novo.
            var verdadeiro = await context.Jogadores.FirstOrDefaultAsync(j =>
                j.Id != copia.Id && j.Nome == copia.Nome &&
                (j.TimeId == certo.Id || j.SelecaoId == certo.Id), ct);
            if (verdadeiro == null) return false;

            int id = copia.Id, alvo = verdadeiro.Id, jogoId = jogo.Id;
            var temDadoDeUsuario =
                await context.Notas.AnyAsync(x => x.JogadorId == id, ct) ||
                await context.CraquesDaPartida.AnyAsync(x => x.JogadorId == id, ct) ||
                await context.MarcacoesVideo.AnyAsync(x => x.JogadorId == id, ct) ||
                await context.ObservacoesJogoTag.AnyAsync(x => x.JogadorId == id, ct) ||
                await context.ObservacoesJogoTagMencoes.AnyAsync(x => x.JogadorId == id, ct) ||
                await context.AnotacoesJogador.AnyAsync(x => x.JogadorId == id, ct) ||
                await context.AnotacoesTimeMencoes.AnyAsync(x => x.JogadorId == id, ct) ||
                await context.TimeEscalacaoPadrao.AnyAsync(x => x.JogadorId == id, ct) ||
                await context.Escalacoes.AnyAsync(x => x.JogadorId == id && x.JogoId != jogoId, ct);
            if (temDadoDeUsuario) return false;

            await context.Escalacoes.Where(x => x.JogoId == jogoId && x.JogadorId == id)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.JogadorId, alvo), ct);
            await context.Gols.Where(x => x.JogoId == jogoId && x.JogadorId == id)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.JogadorId, alvo), ct);
            await context.Cartoes.Where(x => x.JogoId == jogoId && x.JogadorId == id)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.JogadorId, alvo), ct);
            await context.Assistencias.Where(x => x.JogoId == jogoId && x.JogadorId == id)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.JogadorId, alvo), ct);
            await context.PenaltisPerdidos.Where(x => x.JogoId == jogoId && x.JogadorId == id)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.JogadorId, alvo), ct);
            await context.PenaltisDisputa.Where(x => x.JogoId == jogoId && x.JogadorId == id)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.JogadorId, alvo), ct);
            await context.Substituicoes.Where(x => x.JogoId == jogoId && x.JogadorEntrouId == id)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.JogadorEntrouId, alvo), ct);
            await context.Substituicoes.Where(x => x.JogoId == jogoId && x.JogadorSaiuId == id)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.JogadorSaiuId, alvo), ct);
            // Estatística é por (jogo, jogador) e volta na próxima importação — a da
            // cópia só sai, para não colidir com a do cadastro verdadeiro.
            await context.EstatisticasJogador.Where(x => x.JogadorId == id).ExecuteDeleteAsync(ct);

            // A cópia sai, mas a marcação de falecido que o admin fez nela fica.
            if (copia.Falecido && !verdadeiro.Falecido)
            {
                verdadeiro.Falecido = true;
                verdadeiro.FalecidoEm = copia.FalecidoEm;
            }

            context.Jogadores.Remove(copia);
            _logger.LogInformation("[ApiFoot] Jogador {Nome} ({Id}) era cópia sem id criada no time errado — fundido em {Alvo}.",
                copia.Nome, id, alvo);
            return true;
        }

        /// <summary>
        /// Confere as lineups da API contra os elencos já cadastrados antes de importar.
        /// Devolve <c>cruzadas</c> quando os dois times vieram com a escalação do
        /// adversário (defeito real da api-football em jogos de mata-mata) e
        /// <c>permitirTrocaClube</c> = false quando o jogo tenta mover um bolo de
        /// jogadores entre o mesmo par de clubes — sinal de dado ruim, não de mercado.
        /// </summary>
        private async Task<(bool cruzadas, bool permitirTrocaClube, string diagnostico)> AvaliarLineups(
            FutebolContext context, AfFixture fx, Time timeCasa, Time timeVis, CancellationToken ct)
        {
            // Só dá para julgar com quem já existe na base: num jogo em que todos os
            // jogadores são novos não há nada com que comparar e a importação segue.
            var idsApi = fx.Lineups
                .SelectMany(l => l.StartXI.Concat(l.Substitutes))
                .Select(lp => (long)(lp.Player.Id ?? 0))
                .Where(id => id > 0)
                .Distinct()
                .ToList();

            if (idsApi.Count == 0) return (false, true, "");

            // A base aceita mais de um cadastro com o mesmo IdApi (não há índice
            // único), então o mesmo id pode devolver vários jogadores duplicados.
            var conhecidos = (await context.Jogadores
                    .Include(j => j.Time)
                    .Where(j => j.IdApi != null && idsApi.Contains(j.IdApi.Value))
                    .ToListAsync(ct))
                .GroupBy(j => j.IdApi!.Value)
                .ToDictionary(g => g.Key, g => g.ToList());

            var alinhados = 0;
            var cruzados = 0;
            var trocasPorPar = new Dictionary<(string origem, string destino), int>();

            foreach (var lineup in fx.Lineups)
            {
                var ehCasa = lineup.Team.Id == fx.Teams.Home.Id;
                var time = ehCasa ? timeCasa : timeVis;
                var adversario = ehCasa ? timeVis : timeCasa;

                // Seleção não entra: convocado continua pertencendo ao clube dele.
                if (time.EhSelecao) continue;

                foreach (var lp in lineup.StartXI.Concat(lineup.Substitutes))
                {
                    var idApi = (long)(lp.Player.Id ?? 0);
                    if (idApi <= 0 || !conhecidos.TryGetValue(idApi, out var cadastros)) continue;

                    // Basta um dos cadastros estar no time certo para não haver indício.
                    if (cadastros.Any(j => j.TimeId == time.Id || j.SelecaoId == time.Id))
                    {
                        alinhados++;
                        continue;
                    }

                    var jogador = cadastros[0];

                    // Cadastrado só pela seleção: o clube ainda é desconhecido, então
                    // não é indício de lado trocado nem de transferência.
                    if (jogador.Time?.EhSelecao == true || jogador.SelecaoId == jogador.TimeId)
                        continue;

                    if (jogador.TimeId == adversario.Id) cruzados++;

                    var par = (jogador.Time?.Nome ?? $"time {jogador.TimeId}", time.Nome);
                    trocasPorPar[par] = trocasPorPar.GetValueOrDefault(par) + 1;
                }
            }

            if (cruzados >= MinIndiciosLineupCruzada && cruzados > alinhados)
                return (true, false,
                    $"{cruzados} jogadores escalados pelo adversário contra {alinhados} no time certo");

            foreach (var (par, qtd) in trocasPorPar.OrderByDescending(p => p.Value).Take(1))
                if (qtd > MaxTrocasMesmoParClubes)
                    return (false, false,
                        $"{qtd} jogadores mudariam de {par.origem} para {par.destino} nesta única partida");

            return (false, true, "");
        }

        private async Task ImportarLineupEEventos(
            FutebolContext context,
            Jogo jogo,
            AfFixture fx,
            Time timeCasa,
            Time timeVis,
            Guid cicloId,
            CancellationToken ct)
        {
            // Escalação da fonte conferida contra os elencos já cadastrados. Lineups
            // cruzadas (as duas no time errado) não podem ser importadas de jeito
            // nenhum: gravariam o jogo com os lados invertidos e reescreveriam o clube
            // dos dois elencos. Já um lote grande de trocas só desliga a detecção de
            // transferência — a escalação em si continua utilizável.
            var (lineupsCruzadas, permitirTrocaClube, diagnostico) =
                await AvaliarLineups(context, fx, timeCasa, timeVis, ct);

            if (lineupsCruzadas)
            {
                _logger.LogWarning(
                    "[ApiFoot] Escalação ignorada em {Casa} × {Vis}: lineups trocadas entre os times na API ({Diag})",
                    fx.Teams.Home.Name, fx.Teams.Away.Name, diagnostico);

                Log(context, cicloId, "Escalação", "Ignorada",
                    jogoDescricao: $"{fx.Teams.Home.Name} × {fx.Teams.Away.Name}",
                    detalhes: $"Lineups trocadas entre os times na api-football — {diagnostico}. " +
                              "Escalação e eventos não importados para não inverter o jogo.");
                return;
            }

            if (!permitirTrocaClube)
            {
                _logger.LogWarning(
                    "[ApiFoot] Transferências desligadas em {Casa} × {Vis}: {Diag}",
                    fx.Teams.Home.Name, fx.Teams.Away.Name, diagnostico);

                Log(context, cicloId, "Transferência", "Ignorada",
                    jogoDescricao: $"{fx.Teams.Home.Name} × {fx.Teams.Away.Name}",
                    detalhes: $"{diagnostico} — escalação importada, mas o clube dos jogadores não foi alterado.");
            }

            // Apagar o que existe é o primeiro passo de "reimportar do zero", mas SÓ
            // quando a API tem com o que repor. A partida que ela devolve vazia (comum
            // em mata-mata sul-americano) levava embora o que estava gravado e não
            // colocava nada no lugar: escalação que a ESPN tinha preenchido, e gols e
            // cartões que o analista pode ter registrado na mão durante o jogo — sem
            // backup e sem desfazer. Sem dado novo, o antigo fica.
            if (fx.Lineups.Any())
            {
                // Só as compartilhadas (UsuarioId == null); as de cada usuário ficam.
                var escalOld = await context.Escalacoes.Where(e => e.JogoId == jogo.Id && e.UsuarioId == null).ToListAsync(ct);
                context.Escalacoes.RemoveRange(escalOld);
            }

            if (fx.Events.Any())
            {
                var golsOld = await context.Gols.Where(g => g.JogoId == jogo.Id).ToListAsync(ct);
                context.Gols.RemoveRange(golsOld);
                var assistOld = await context.Assistencias.Where(a => a.JogoId == jogo.Id).ToListAsync(ct);
                context.Assistencias.RemoveRange(assistOld);
                var cartoesOld = await context.Cartoes.Where(c => c.JogoId == jogo.Id).ToListAsync(ct);
                context.Cartoes.RemoveRange(cartoesOld);
                var subsOld = await context.Substituicoes.Where(s => s.JogoId == jogo.Id).ToListAsync(ct);
                context.Substituicoes.RemoveRange(subsOld);
                var penPerdOld = await context.PenaltisPerdidos.Where(p => p.JogoId == jogo.Id).ToListAsync(ct);
                context.PenaltisPerdidos.RemoveRange(penPerdOld);
                var penDispOld = await context.PenaltisDisputa.Where(p => p.JogoId == jogo.Id).ToListAsync(ct);
                context.PenaltisDisputa.RemoveRange(penDispOld);
            }

            // Mapa: IdApi → Jogador local (para vincular eventos)
            var jogadorMap = new Dictionary<int, Jogador>();

            // Jogadores sem id na API (estreantes), chaveados por time+nome normalizado —
            // permite que eventos com nome abreviado achem o jogador criado pela lineup.
            var jogadorSemIdMap = new Dictionary<string, Jogador>();

            // Salva as cores dos uniformes vindas da lineup
            foreach (var lineup in fx.Lineups)
            {
                var cor = lineup.Team.Colors?.Player;
                if (cor != null && !string.IsNullOrWhiteSpace(cor.Primary))
                {
                    if (lineup.Team.Id == fx.Teams.Home.Id)
                    {
                        jogo.CorCamisaCasa   = cor.Primary;
                        jogo.CorNumeroCasa   = cor.Number;
                    }
                    else
                    {
                        jogo.CorCamisaVisitante   = cor.Primary;
                        jogo.CorNumeroVisitante   = cor.Number;
                    }
                }
            }

            // Desde set/2026 a api-football manda colors: null; sem isso o jogo ficava
            // com o vermelho/azul padrão. Cai para o último uniforme conhecido do time.
            await CoresUniformeHelper.PreencherFaltantesAsync(context, jogo, ct);

            // Lineups
            foreach (var lineup in fx.Lineups)
            {
                var isTimeCasa = lineup.Team.Id == fx.Teams.Home.Id;
                var time = isTimeCasa ? timeCasa : timeVis;

                await AtualizarTreinadorTime(context, time, lineup.Coach, ct);

                var formacaoNome = lineup.Formation ?? "não informada";
                _logger.LogInformation(
                    "[ApiFoot] Formação {Time}: {Formacao} (jogo: {Casa} x {Vis})",
                    lineup.Team.Name, formacaoNome,
                    fx.Teams.Home.Name, fx.Teams.Away.Name);

                Log(context, cicloId, "Formação", "Detectada",
                    jogoDescricao: $"{fx.Teams.Home.Name} × {fx.Teams.Away.Name}",
                    timeNome: lineup.Team.Name,
                    detalhes: $"Formação JSON: {formacaoNome}");

                // Carrega posições da formação cadastrada (se existir) — é o layout
                // customizado pelo usuário em /Formacoes, que deve ser respeitado.
                var formacao = !string.IsNullOrWhiteSpace(lineup.Formation)
                    ? await context.Formacoes
                        .Include(f => f.Posicoes)
                        .FirstOrDefaultAsync(f => f.Nome == lineup.Formation, ct)
                    : null;

                // API sem formação: cai para a 4-3-3 padrão, senão os titulares ficam
                // todos sem posição em campo (X/Y = 0).
                if (formacao == null && string.IsNullOrWhiteSpace(lineup.Formation))
                {
                    formacao = await context.Formacoes
                        .Include(f => f.Posicoes)
                        .FirstOrDefaultAsync(f => f.Nome == "4-3-3", ct);
                    if (formacao != null)
                        Log(context, cicloId, "Formação", "Padrão",
                            jogoDescricao: $"{fx.Teams.Home.Name} × {fx.Teams.Away.Name}",
                            timeNome: lineup.Team.Name,
                            detalhes: "Formação não informada pela API — usando 4-3-3 padrão");
                }

                // Preenche a formação do jogo (selects Inicial/Final) se ainda estiver vazia.
                if (formacao != null)
                {
                    if (isTimeCasa && jogo.FormacaoCasaId == null)
                        jogo.FormacaoCasaId = formacao.Id;
                    else if (!isTimeCasa && jogo.FormacaoVisitanteId == null)
                        jogo.FormacaoVisitanteId = formacao.Id;
                }

                var posicoes = formacao?.Posicoes?
                    .OrderBy(p => p.Ordem)
                    .ToList() ?? new();

                if (formacao == null && !string.IsNullOrWhiteSpace(lineup.Formation))
                    Log(context, cicloId, "Formação", "NãoCadastrada",
                        jogoDescricao: $"{fx.Teams.Home.Name} × {fx.Teams.Away.Name}",
                        timeNome: lineup.Team.Name,
                        detalhes: $"Formação '{lineup.Formation}' não encontrada na tabela formacoes — posições X/Y serão 0");

                // O "grid" (linha:coluna) que a api-football devolve pode ter um número de
                // linhas/colunas diferente do cadastrado em /Formacoes para a mesma formação
                // nominal (ex.: zagueiros chegando na "linha 3" em vez da "linha 2"). Por isso
                // o mapeamento linha/coluna → posição cadastrada é proporcional (não por índice
                // exato), evitando jogadores caindo fora do campo quando os grids não coincidem.
                var gridsValidos = lineup.StartXI
                    .Select(lp => ParseGrid(lp.Player.Grid))
                    .Where(g => g != null)
                    .Select(g => g!.Value)
                    .ToList();

                var totalLinhasGrid = gridsValidos.Count == 0 ? 0 : gridsValidos.Max(g => g.linha);
                var colunasPorLinhaGrid = gridsValidos
                    .GroupBy(g => g.linha)
                    .ToDictionary(g => g.Key, g => g.Max(x => x.coluna));

                // Sem nenhum grid válido (a API costuma omitir grid junto com a formação):
                // distribui os titulares na ordem da lineup (goleiro → defesa → ataque)
                // pelas posições da formação, da mais recuada (maior Y) para a frente.
                var posicoesSequenciais = gridsValidos.Count == 0 && posicoes.Count > 0
                    ? posicoes.OrderByDescending(p => p.PosicaoY).ThenBy(p => p.PosicaoX).ToList()
                    : null;

                var idxTitular = 0;
                foreach (var lp in lineup.StartXI)
                {
                    var posFormacao = posicoesSequenciais != null
                        ? (idxTitular < posicoesSequenciais.Count ? posicoesSequenciais[idxTitular] : null)
                        : ResolverPosicaoFormacao(
                            lp.Player.Grid, posicoes, totalLinhasGrid, colunasPorLinhaGrid);
                    idxTitular++;
                    await AdicionarEscalacaoJogador(context, jogo, lp.Player, time,
                        isTimeCasa, true, "INICIAL", jogadorMap, jogadorSemIdMap, posFormacao,
                        permitirTrocaClube, ct);
                }

                foreach (var lp in lineup.Substitutes)
                    await AdicionarEscalacaoJogador(context, jogo, lp.Player, time,
                        isTimeCasa, false, "INICIAL", jogadorMap, jogadorSemIdMap, null,
                        permitirTrocaClube, ct);
            }

            await context.SaveChangesAsync(ct);

            // Eventos
            var penaltisDisputaNovos = await ImportarEventosAsync(context, jogo, fx, timeCasa, timeVis,
                jogadorMap, jogadorSemIdMap, permitirTrocaClube, somenteGols: false, ct);

            // Placar da disputa de pênaltis = cobranças convertidas por lado. Sem isso,
            // Jogo.PenaltisCasa/PenaltisVisitante ficavam sempre null (nada os
            // preenchia), quebrando quem depende deles pra saber quem avançou/venceu
            // nos pênaltis (lista de Jogos, chaveamento da Copa, resumo do placar em
            // Analisar) — mesmo com as cobranças already certinhas em PenaltisDisputa.
            if (penaltisDisputaNovos.Count > 0)
            {
                jogo.PenaltisCasa = penaltisDisputaNovos.Count(p => p.IsTimeCasa && p.Convertido);
                jogo.PenaltisVisitante = penaltisDisputaNovos.Count(p => !p.IsTimeCasa && p.Convertido);
            }
            else
            {
                jogo.PenaltisCasa = null;
                jogo.PenaltisVisitante = null;
            }

            await context.SaveChangesAsync(ct);

            int gols = fx.Events.Count(e => e.Type.Equals("Goal", StringComparison.OrdinalIgnoreCase)
                && e.Detail?.Contains("Missed", StringComparison.OrdinalIgnoreCase) != true
                && e.Comments?.Contains("Shootout", StringComparison.OrdinalIgnoreCase) != true);
            int cartoes = fx.Events.Count(e => e.Type.Equals("Card", StringComparison.OrdinalIgnoreCase));
            int subs = fx.Events.Count(e => e.Type.Equals("subst", StringComparison.OrdinalIgnoreCase));
            int titulares = fx.Lineups.Sum(l => l.StartXI.Count);

            Log(context, cicloId, "Escalação", "Importada",
                jogoDescricao: $"{fx.Teams.Home.Name} × {fx.Teams.Away.Name}",
                detalhes: $"{titulares} titulares | {gols} gols | {cartoes} cartões | {subs} substituições");

            // Estatísticas individuais (para pré-preencher a nota manual)
            await SalvarEstatisticasJogadoresAsync(context, jogo, fx, ct);
        }

        /// <summary>
        /// Grava os lances de <paramref name="fx"/> no jogo. Quem chama já apagou os
        /// registros antigos. <paramref name="somenteGols"/> restringe aos lances do
        /// tipo "Goal" — é o que a conferência de eventos corrigidos reimporta, sem
        /// tocar em cartões e substituições. Devolve as cobranças da disputa de pênaltis
        /// para quem chama decidir o placar dela.
        /// </summary>
        private async Task<List<PenaltiDisputa>> ImportarEventosAsync(
            FutebolContext context,
            Jogo jogo,
            AfFixture fx,
            Time timeCasa,
            Time timeVis,
            Dictionary<int, Jogador> jogadorMap,
            Dictionary<string, Jogador> jogadorSemIdMap,
            bool permitirTrocaClube,
            bool somenteGols,
            CancellationToken ct)
        {
            var ordemPenaltiDisputa = 0;
            var penaltisDisputaNovos = new List<PenaltiDisputa>();
            foreach (var ev in fx.Events)
            {
                // Só os lances do tipo "Goal": gols, gols contra, assistências e pênaltis
                // (perdidos e da disputa). Cartões e substituições ficam como estão.
                if (somenteGols && !ev.Type.Equals("Goal", StringComparison.OrdinalIgnoreCase))
                    continue;

                var isTimeCasa = ev.Team.Id == fx.Teams.Home.Id;
                var minuto = ev.Time.Elapsed;

                switch (ev.Type.ToLowerInvariant())
                {
                    case "goal":
                    {
                        // Gol contra: a api-football manda o evento no time BENEFICIADO
                        // (quem ganhou o gol no placar) e não no time de quem marcou — o
                        // "player" do evento é do adversário. Resolver o autor pelo time do
                        // evento, como nos outros eventos, cadastrava o jogador no clube
                        // errado e ainda jogava o gol para o lado errado do placar.
                        var contra = ev.Detail?.Contains("Own", StringComparison.OrdinalIgnoreCase) == true;
                        var timeDoEvento = isTimeCasa ? timeCasa : timeVis;
                        var timeDoAutor = contra ? (isTimeCasa ? timeVis : timeCasa) : timeDoEvento;

                        // O evento de gol contra não é fonte de elenco: ele não diz o clube
                        // do autor, só o lado que pontuou. Serve para criar o jogador no
                        // time certo, nunca para mover quem já está cadastrado.
                        var jogador = await ResolverJogador(context, ev.Player.Id ?? 0,
                            ev.Player.Name ?? "", timeDoAutor, jogadorMap, ct,
                            jogo: jogo, mapSemId: jogadorSemIdMap,
                            permitirTrocaClube: !contra && permitirTrocaClube);
                        if (jogador == null) break;

                        // Cadastro que só pode ter vindo da leitura antiga deste evento: o
                        // autor de um gol contra registrado justamente no time que ganhou o
                        // gol. Corrige o clube na hora, sem passar pela Janela de
                        // Transferências — transferência nenhuma houve. Competição de
                        // seleções fica de fora: lá o vínculo do jogo é o SelecaoId, e o
                        // TimeId continua sendo o clube dele.
                        if (contra && !timeDoEvento.EhSelecao && !timeDoAutor.EhSelecao
                            && jogador.TimeId == timeDoEvento.Id)
                        {
                            _logger.LogInformation(
                                "[ApiFoot] Gol contra: {Jogador} estava cadastrado em {Errado} (time que ganhou o gol) — corrigido para {Certo}.",
                                jogador.Nome, timeDoEvento.Nome, timeDoAutor.Nome);

                            jogador.TimeId = timeDoAutor.Id;
                            await context.SaveChangesAsync(ct);
                        }

                        // Disputa de pênaltis (mata-mata): a api-football marca cada cobrança
                        // com comments "Penalty Shootout". Convertido = detail "Penalty",
                        // perdido/defendido = detail "Missed Penalty". Registra a cobrança
                        // (com a ordem) sem somar ao placar do tempo normal nem aos gols.
                        if (ev.Comments?.Contains("Shootout", StringComparison.OrdinalIgnoreCase) == true)
                        {
                            var penDisputa = new PenaltiDisputa
                            {
                                JogoId = jogo.Id, JogadorId = jogador.Id,
                                IsTimeCasa = isTimeCasa,
                                Convertido = ev.Detail?.Contains("Missed", StringComparison.OrdinalIgnoreCase) != true,
                                Ordem = ++ordemPenaltiDisputa
                            };
                            context.PenaltisDisputa.Add(penDisputa);
                            penaltisDisputaNovos.Add(penDisputa);
                            break;
                        }

                        // A api-football marca pênalti perdido/defendido como type "Goal"
                        // com detail "Missed Penalty" — NÃO é gol. Registra como evento
                        // próprio (com minuto), sem somar ao placar nem à contagem de gols.
                        if (ev.Detail?.Contains("Missed", StringComparison.OrdinalIgnoreCase) == true)
                        {
                            context.PenaltisPerdidos.Add(new PenaltiPerdido
                            {
                                JogoId = jogo.Id, JogadorId = jogador.Id,
                                Minuto = minuto, IsTimeCasa = isTimeCasa
                            });
                            break;
                        }

                        context.Gols.Add(new Gol
                        {
                            JogoId = jogo.Id, JogadorId = jogador.Id,
                            Minuto = minuto, Contra = contra
                        });

                        if (!contra && ev.Assist != null)
                        {
                            var assist = await ResolverJogador(context, ev.Assist.Id ?? 0,
                                ev.Assist.Name ?? "", isTimeCasa ? timeCasa : timeVis, jogadorMap, ct,
                                jogo: jogo, mapSemId: jogadorSemIdMap, permitirTrocaClube: permitirTrocaClube);
                            if (assist != null)
                                context.Assistencias.Add(new Assistencia
                                {
                                    JogoId = jogo.Id, JogadorId = assist.Id, Minuto = minuto
                                });
                        }
                        break;
                    }

                    case "card":
                    {
                        var jogador = await ResolverJogador(context, ev.Player.Id ?? 0,
                            ev.Player.Name ?? "", isTimeCasa ? timeCasa : timeVis, jogadorMap, ct,
                            jogo: jogo, mapSemId: jogadorSemIdMap, permitirTrocaClube: permitirTrocaClube);
                        if (jogador == null) break;

                        var tipo = ev.Detail?.Contains("Yellow", StringComparison.OrdinalIgnoreCase) == true
                            ? "Amarelo" : "Vermelho";
                        context.Cartoes.Add(new Cartao
                        {
                            JogoId = jogo.Id, JogadorId = jogador.Id,
                            Minuto = minuto, Tipo = tipo
                        });
                        break;
                    }

                    case "subst":
                    {
                        // Convenção da api-football: player = quem SAIU, assist = quem ENTROU
                        var saiu = await ResolverJogador(context, ev.Player.Id ?? 0,
                            ev.Player.Name ?? "", isTimeCasa ? timeCasa : timeVis, jogadorMap, ct,
                            jogo: jogo, mapSemId: jogadorSemIdMap, permitirTrocaClube: permitirTrocaClube);
                        if (saiu == null) break;

                        Jogador? entrou = null;
                        if (ev.Assist != null)
                            entrou = await ResolverJogador(context, ev.Assist.Id ?? 0,
                                ev.Assist.Name ?? "", isTimeCasa ? timeCasa : timeVis, jogadorMap, ct,
                                jogo: jogo, mapSemId: jogadorSemIdMap, permitirTrocaClube: permitirTrocaClube);

                        // Se quem entrou não foi resolvido, fica null — jamais usar o
                        // jogador que saiu como fallback: isso registrava "fulano entrou
                        // no lugar de fulano" e quebrava as setas ↑/↓ da tela Analisar.
                        context.Substituicoes.Add(new Substituicao
                        {
                            JogoId = jogo.Id,
                            JogadorEntrouId = entrou?.Id,
                            JogadorSaiuId = saiu.Id,
                            Minuto = minuto,
                            IsTimeCasa = isTimeCasa
                        });
                        break;
                    }
                }
            }

            return penaltisDisputaNovos;
        }

        // ── Conferência de gols corrigidos ────────────────────────────────────

        /// <summary>Um gol ou assistência reduzido ao que a correção muda: quem foi.</summary>
        internal record LanceGol(long? IdApi, string Nome, bool Contra);

        internal record ConferenciaGols(bool Divergente, string Descricao);

        /// <summary>
        /// Compara os gols (autor + gol contra) e as assistências da api-football com os
        /// gravados no jogo. O minuto fica de fora: FotMob e api-football costumam
        /// divergir em um minuto no mesmo gol, e mudança só de minuto não interessa.
        ///
        /// O jogador casa pelo id da API OU pelo nome: no futebol feminino a api-football
        /// usa nos eventos um id diferente do da escalação para a mesma jogadora (Vic
        /// Albuquerque: 77324 no gol, 591488 na lineup), e casar só por id acusaria
        /// correção em toda sincronização.
        ///
        /// Quando o gravado tem MAIS gols que a API não há divergência: veio do FotMob
        /// ou foi lançado à mão enquanto a api-football estava atrasada, e reimportar
        /// apagaria isso. Pelo mesmo motivo, assistências a mais no gravado não contam.
        /// </summary>
        internal static ConferenciaGols CompararGolsEAssistencias(
            IEnumerable<AfEvent> eventos,
            IReadOnlyList<LanceGol> golsGravados,
            IReadOnlyList<LanceGol> assistenciasGravadas)
        {
            var golsApi = new List<LanceGol>();
            var assistApi = new List<LanceGol>();

            foreach (var ev in eventos)
            {
                if (!ev.Type.Equals("Goal", StringComparison.OrdinalIgnoreCase)) continue;
                if (ev.Detail?.Contains("Missed", StringComparison.OrdinalIgnoreCase) == true) continue;
                if (ev.Comments?.Contains("Shootout", StringComparison.OrdinalIgnoreCase) == true) continue;

                var contra = ev.Detail?.Contains("Own", StringComparison.OrdinalIgnoreCase) == true;
                golsApi.Add(new LanceGol(ev.Player.Id, ev.Player.Name ?? "", contra));

                if (!contra && ev.Assist != null &&
                    (ev.Assist.Id > 0 || !string.IsNullOrWhiteSpace(ev.Assist.Name)))
                    assistApi.Add(new LanceGol(ev.Assist.Id, ev.Assist.Name ?? "", false));
            }

            var semNada = new ConferenciaGols(false, "");

            if (golsApi.Count < golsGravados.Count) return semNada;

            var partes = new List<string>();

            var (golsSairam, golsEntraram) = Diferenca(golsGravados, golsApi);
            if (golsSairam.Count + golsEntraram.Count > 0)
                partes.Add("Gols: " + Descrever(golsSairam, golsEntraram));

            if (assistApi.Count >= assistenciasGravadas.Count)
            {
                var (assistSairam, assistEntraram) = Diferenca(assistenciasGravadas, assistApi);
                if (assistSairam.Count + assistEntraram.Count > 0)
                    partes.Add("Assistências: " + Descrever(assistSairam, assistEntraram));
            }

            return partes.Count == 0 ? semNada : new ConferenciaGols(true, string.Join(" | ", partes));

            // Diferença de multiconjunto: o que só existe de um lado. Casa pelo id da
            // API e, se não, pelo nome (ver o resumo acima).
            static (List<LanceGol> sairam, List<LanceGol> entraram) Diferenca(
                IReadOnlyList<LanceGol> gravados, IReadOnlyList<LanceGol> api)
            {
                var restantes = api.ToList();
                var sairam = new List<LanceGol>();
                foreach (var g in gravados)
                {
                    var i = restantes.FindIndex(a => a.Contra == g.Contra && a.IdApi > 0 && a.IdApi == g.IdApi);
                    if (i < 0)
                        i = restantes.FindIndex(a => a.Contra == g.Contra &&
                            !string.IsNullOrWhiteSpace(a.Nome) && !string.IsNullOrWhiteSpace(g.Nome) &&
                            NomesCorrespondem(a.Nome, g.Nome));
                    if (i >= 0) restantes.RemoveAt(i);
                    else sairam.Add(g);
                }
                return (sairam, restantes);
            }

            static string Descrever(List<LanceGol> sairam, List<LanceGol> entraram) =>
                string.Join("; ", sairam.Select(l => "−" + Rotulo(l))
                    .Concat(entraram.Select(l => "+" + Rotulo(l))));

            static string Rotulo(LanceGol l) => l.Contra ? $"{l.Nome} (contra)" : l.Nome;
        }

        /// <summary>
        /// Grava os lances de um jogo finalizado que não tem NENHUM evento (gol, cartão
        /// ou substituição) quando a api-football já os publica. Os lances só entravam
        /// junto com a escalação da API: se ela veio vazia — a escalação ficou a cargo
        /// do FotMob/ESPN — ou se os eventos saíram depois da janela de conferência,
        /// o jogo ficava com placar e sem gol nenhum (Nice 2×1 Lille, Ligue 1, set/2026:
        /// sumia dos gols por intervalo). Jogo com qualquer evento fica como está: pode
        /// ser lance registrado na mão pelo analista. Devolve se importou algo.
        /// </summary>
        private async Task<bool> ImportarEventosFaltantesAsync(
            FutebolContext context,
            string? competicaoNome,
            Jogo jogo,
            AfFixture fx,
            Time timeCasa,
            Time timeVis,
            Guid cicloId,
            CancellationToken ct)
        {
            if (!fx.Events.Any()) return false;

            if (await context.Gols.AnyAsync(g => g.JogoId == jogo.Id, ct) ||
                await context.Cartoes.AnyAsync(c => c.JogoId == jogo.Id, ct) ||
                await context.Substituicoes.AnyAsync(s => s.JogoId == jogo.Id, ct))
                return false;

            // Escalação de outra fonte não é base para mover jogador de clube.
            var penaltisDisputa = await ImportarEventosAsync(context, jogo, fx, timeCasa, timeVis,
                new Dictionary<int, Jogador>(), new Dictionary<string, Jogador>(),
                permitirTrocaClube: false, somenteGols: false, ct);

            if (penaltisDisputa.Count > 0)
            {
                jogo.PenaltisCasa = penaltisDisputa.Count(p => p.IsTimeCasa && p.Convertido);
                jogo.PenaltisVisitante = penaltisDisputa.Count(p => !p.IsTimeCasa && p.Convertido);
            }

            await context.SaveChangesAsync(ct);

            var gols = await context.Gols.CountAsync(g => g.JogoId == jogo.Id, ct);
            _logger.LogInformation("[ApiFoot] Eventos que faltavam importados em {Casa} × {Vis} (jogo {Id}): {Gols} gols.",
                fx.Teams.Home.Name, fx.Teams.Away.Name, jogo.Id, gols);

            Log(context, cicloId, TipoLogEventos, "Importados",
                competicaoNome: competicaoNome,
                jogoDescricao: $"{jogo.Id}: {fx.Teams.Home.Name} × {fx.Teams.Away.Name}" +
                               (jogo.Data is DateTime d ? $" ({d.ToLocalTime():dd/MM/yyyy})" : ""),
                detalhes: $"Jogo sem nenhum evento gravado — {gols} gols e demais lances trazidos da api-football.");
            return true;
        }

        /// <summary>
        /// Reimporta só os lances de gol (gols, gols contra, assistências, pênaltis
        /// perdidos e da disputa) de um jogo já importado quando a api-football os
        /// corrigiu depois. Escalação, cartões, substituições e o que é de cada analista
        /// ficam como estão. O que mudou vai para o log da sincronização.
        /// </summary>
        private async Task ReimportarGolsSeCorrigidosAsync(
            FutebolContext context,
            Competicao competicao,
            Jogo jogo,
            AfFixture fx,
            Time timeCasa,
            Time timeVis,
            Guid cicloId,
            CancellationToken ct)
        {
            var golsGravados = await context.Gols
                .Where(g => g.JogoId == jogo.Id)
                .Select(g => new LanceGol(g.Jogador.IdApi, g.Jogador.Nome, g.Contra))
                .ToListAsync(ct);
            var assistGravadas = await context.Assistencias
                .Where(a => a.JogoId == jogo.Id)
                .Select(a => new LanceGol(a.Jogador.IdApi, a.Jogador.Nome, false))
                .ToListAsync(ct);

            var conferencia = CompararGolsEAssistencias(fx.Events, golsGravados, assistGravadas);
            if (!conferencia.Divergente) return;

            // Trava contra repetição: se a reimportação anterior gravou a mesma diferença,
            // é a comparação que não consegue casar algum jogador (id e nome distintos
            // entre evento e cadastro), não a API corrigindo de novo. Reimportar a cada
            // sincronização só encheria o log.
            var ultimaCorrecao = await context.TransfermarktSincronizacaoLogs
                .Where(l => l.Tipo == TipoLogEventos && l.Acao == AcaoLogGolsCorrigidos &&
                            l.CompeticaoNome == competicao.Nome &&
                            l.JogoDescricao != null && l.JogoDescricao.StartsWith(jogo.Id + ":"))
                .OrderByDescending(l => l.Data)
                .Select(l => l.Detalhes)
                .FirstOrDefaultAsync(ct);
            if (ultimaCorrecao == conferencia.Descricao)
            {
                _logger.LogDebug("[ApiFoot] Jogo {Id}: mesma diferença de gols da última correção — não reimporta de novo. {Desc}",
                    jogo.Id, conferencia.Descricao);
                return;
            }

            context.Gols.RemoveRange(
                await context.Gols.Where(g => g.JogoId == jogo.Id).ToListAsync(ct));
            context.Assistencias.RemoveRange(
                await context.Assistencias.Where(a => a.JogoId == jogo.Id).ToListAsync(ct));
            context.PenaltisPerdidos.RemoveRange(
                await context.PenaltisPerdidos.Where(p => p.JogoId == jogo.Id).ToListAsync(ct));
            context.PenaltisDisputa.RemoveRange(
                await context.PenaltisDisputa.Where(p => p.JogoId == jogo.Id).ToListAsync(ct));

            // Correção de lance não é fonte de transferência: não move ninguém de clube.
            var penaltisDisputa = await ImportarEventosAsync(context, jogo, fx, timeCasa, timeVis,
                new Dictionary<int, Jogador>(), new Dictionary<string, Jogador>(),
                permitirTrocaClube: false, somenteGols: true, ct);

            // Sem cobranças nos eventos fica o placar da disputa que veio de fx.Score.
            if (penaltisDisputa.Count > 0)
            {
                jogo.PenaltisCasa = penaltisDisputa.Count(p => p.IsTimeCasa && p.Convertido);
                jogo.PenaltisVisitante = penaltisDisputa.Count(p => !p.IsTimeCasa && p.Convertido);
            }

            await context.SaveChangesAsync(ct);

            _logger.LogInformation("[ApiFoot] Gols corrigidos pela API em {Casa} × {Vis} (jogo {Id}): {Desc}",
                fx.Teams.Home.Name, fx.Teams.Away.Name, jogo.Id, conferencia.Descricao);

            // Com o id do jogo e a data: esta linha não é apagada nas sincronizações
            // seguintes, então precisa se explicar sozinha depois.
            Log(context, cicloId, TipoLogEventos, AcaoLogGolsCorrigidos,
                competicaoNome: competicao.Nome,
                jogoDescricao: $"{jogo.Id}: {fx.Teams.Home.Name} × {fx.Teams.Away.Name}" +
                               (jogo.Data is DateTime d ? $" ({d.ToLocalTime():dd/MM/yyyy})" : ""),
                detalhes: conferencia.Descricao);
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private async Task AtualizarTreinadorTime(
            FutebolContext context, Time time, AfCoach? coach, CancellationToken ct)
        {
            if (coach == null || string.IsNullOrWhiteSpace(coach.Name))
                return;

            var treinador = await context.Treinadores
                .FirstOrDefaultAsync(t => t.TimeId == time.Id, ct);

            if (treinador == null)
            {
                context.Treinadores.Add(new Treinador
                {
                    TimeId = time.Id,
                    Nome = coach.Name,
                    FotoUrl = coach.Photo,
                    DtInc = DateTime.UtcNow
                });
            }
            else if (treinador.Nome != coach.Name)
            {
                treinador.Nome = coach.Name;
                if (string.IsNullOrWhiteSpace(treinador.FotoUrl))
                    treinador.FotoUrl = coach.Photo;
                treinador.DtAlt = DateTime.UtcNow;
            }
            else if (string.IsNullOrWhiteSpace(treinador.FotoUrl) && !string.IsNullOrWhiteSpace(coach.Photo))
            {
                treinador.FotoUrl = coach.Photo;
                treinador.DtAlt = DateTime.UtcNow;
            }

            await context.SaveChangesAsync(ct);
        }

        private async Task AdicionarEscalacaoJogador(
            FutebolContext context,
            Jogo jogo,
            AfLineupPlayerInfo info,
            Time time,
            bool isTimeCasa,
            bool titular,
            string fase,
            Dictionary<int, Jogador> map,
            Dictionary<string, Jogador> mapSemId,
            PosicaoFormacao? posFormacao,
            bool permitirTrocaClube,
            CancellationToken ct)
        {
            var posicao = MapearPosicao(info.Pos);

            // info.Id null = jogador ainda sem id na api-football (estreante):
            // ResolverJogador cria/casa por nome e vincula o id quando ele existir.
            var jogador = await ResolverJogador(context, info.Id ?? 0, info.Name, time, map, ct, info.Number, posicao, jogo, mapSemId,
                origemLineupConfiavel: true, permitirTrocaClube: permitirTrocaClube, idDeOutro: info.IdRepetido);
            if (jogador == null) return;

            context.Escalacoes.Add(new Escalacao
            {
                JogoId        = jogo.Id,
                JogadorId     = jogador.Id,
                IsTimeCasa    = isTimeCasa,
                Titular       = titular,
                Posicao       = posicao,
                Fonte         = FonteEscalacao.ApiFootball,
                FaseEscalacao = fase,
                PosicaoX      = posFormacao?.PosicaoX ?? 0,
                PosicaoY      = posFormacao?.PosicaoY ?? 0
            });
        }

        // Converte "linha:coluna" (ex.: "2:3") em valores numéricos, ignorando formatos inválidos.
        private static (int linha, int coluna)? ParseGrid(string? grid)
        {
            if (string.IsNullOrWhiteSpace(grid)) return null;

            var partes = grid.Split(':');
            if (partes.Length < 2 ||
                !int.TryParse(partes[0], out var linha) ||
                !int.TryParse(partes[1], out var coluna) ||
                linha < 1 || coluna < 1)
                return null;

            return (linha, coluna);
        }

        // Converte "linha:coluna" do grid da api-football para a posição cadastrada em
        // /Formacoes. As posições cadastradas são ordenadas por profundidade (PosicaoY desc)
        // e divididas em "linhas" usando o tamanho real de cada linha do grid devolvido pela
        // API (quantos jogadores ela colocou na linha 1, na linha 2, etc.) — isso é mais
        // confiável do que agrupar por valor de Y arredondado, porque o usuário pode cadastrar
        // jogadores da mesma linha tática com Y levemente diferente (ex.: laterais em Y=75 e
        // zagueiros em Y=80, que ainda são "a mesma linha de defesa"), e também tolera o grid
        // da API numerar as linhas de forma diferente do esperado para a formação nominal.
        private static PosicaoFormacao? ResolverPosicaoFormacao(
            string? grid, List<PosicaoFormacao> posicoes,
            int totalLinhasGrid, Dictionary<int, int> colunasPorLinhaGrid)
        {
            var parsed = ParseGrid(grid);
            if (parsed == null || posicoes.Count == 0) return null;
            var (linha, coluna) = parsed.Value;

            var tamanhosLinha = Enumerable.Range(1, Math.Max(totalLinhasGrid, 1))
                .Select(l => colunasPorLinhaGrid.TryGetValue(l, out var c) ? c : 0)
                .ToList();

            List<List<PosicaoFormacao>> posicoesPorLinha;

            if (tamanhosLinha.Count > 0 && tamanhosLinha.All(t => t > 0) &&
                tamanhosLinha.Sum() == posicoes.Count)
            {
                var ordenadasPorY = posicoes.OrderByDescending(p => p.PosicaoY).ToList();
                posicoesPorLinha = new List<List<PosicaoFormacao>>();
                var idx = 0;
                foreach (var tamanho in tamanhosLinha)
                {
                    posicoesPorLinha.Add(ordenadasPorY.Skip(idx).Take(tamanho)
                        .OrderBy(p => p.PosicaoX).ToList());
                    idx += tamanho;
                }
            }
            else
            {
                // Fallback: agrupamento por Y arredondado, caso os totais não combinem.
                posicoesPorLinha = posicoes
                    .GroupBy(p => Math.Round(p.PosicaoY, 0))
                    .OrderByDescending(g => g.Key)
                    .Select(g => g.OrderBy(p => p.PosicaoX).ToList())
                    .ToList();
            }

            if (posicoesPorLinha.Count == 0) return null;

            var linhaIdx = Math.Clamp(linha - 1, 0, posicoesPorLinha.Count - 1);
            var posicoesLinha = posicoesPorLinha[linhaIdx];
            if (posicoesLinha.Count == 0) return null;

            var colunaIdx = Math.Clamp(coluna - 1, 0, posicoesLinha.Count - 1);
            return posicoesLinha[colunaIdx];
        }

        /// <summary>
        /// Verdadeiro quando a partida é anterior ao que já se sabe do jogador — a
        /// última transferência registrada ou o jogo mais recente em que ele apareceu
        /// escalado. Nesses casos a escalação é histórico e não pode redefinir o
        /// clube atual (backfill de temporada antiga rodando depois do elenco de hoje).
        /// </summary>
        private static async Task<bool> JogoEhRetroativoParaJogador(
            FutebolContext context, Jogador jogador, Jogo? jogo, CancellationToken ct)
        {
            if (jogo?.Data == null) return false;

            var ultimaTransferencia = await context.Transferencias
                .Where(t => t.JogadorId == jogador.Id)
                .MaxAsync(t => (DateTime?)t.Data, ct);

            var ultimoJogo = await context.Escalacoes
                .Where(e => e.JogadorId == jogador.Id && e.Jogo.Data != null)
                .MaxAsync(e => e.Jogo.Data, ct);

            var referencia = ultimaTransferencia;
            if (ultimoJogo.HasValue && (!referencia.HasValue || ultimoJogo > referencia))
                referencia = ultimoJogo;

            return referencia.HasValue && jogo.Data < referencia.Value;
        }

        private async Task<Jogador?> ResolverJogador(
            FutebolContext context,
            int idApi,
            string nome,
            Time time,
            Dictionary<int, Jogador> map,
            CancellationToken ct,
            int? numeroCamisa = null,
            string? posicao = null,
            Jogo? jogo = null,
            Dictionary<string, Jogador>? mapSemId = null,
            bool origemLineupConfiavel = false,
            bool permitirTrocaClube = true,
            long? idDeOutro = null)
        {
            // A api-football manda jogadores estreantes sem id (id null na lineup,
            // 0 nas estatísticas) até cadastrá-los na base dela. Eles são salvos com
            // IdApi = null e vinculados ao id real depois (backfill mais abaixo).
            var semIdApi = idApi <= 0;
            if (semIdApi && string.IsNullOrWhiteSpace(nome)) return null;

            if (!semIdApi && map.TryGetValue(idApi, out var cached)) return cached;

            Jogador? jogador = null;

            if (semIdApi && mapSemId != null)
            {
                if (mapSemId.TryGetValue(ChaveSemId(time.Id, nome), out var pendente))
                    return pendente;

                // O feed de eventos abrevia o nome ("L. E. Jales do Nascimento")
                // enquanto a lineup usa o apelido ("Lucas Emanuel") — casa por
                // tolerância a abreviação entre os sem-id já vistos neste import.
                jogador = mapSemId.Values.FirstOrDefault(j =>
                    (j.TimeId == time.Id || j.SelecaoId == time.Id) &&
                    NomesCorrespondem(j.Nome, nome));
                if (jogador != null) return jogador;
            }

            // Por IdApi
            if (!semIdApi)
                jogador = await context.Jogadores
                    .Include(j => j.Time)
                    .FirstOrDefaultAsync(j => j.IdApi == idApi, ct);

            // Por nome no time
            if (jogador == null && !string.IsNullOrWhiteSpace(nome))
                jogador = await context.Jogadores
                    .Include(j => j.Time)
                    .FirstOrDefaultAsync(j => j.Nome == nome &&
                        (idDeOutro == null || j.IdApi != idDeOutro) &&
                        (j.TimeId == time.Id || j.SelecaoId == time.Id), ct);

            // Por nome aproximado entre os jogadores do time ainda sem IdApi: são os
            // cadastrados à mão (botão "+ jogador" da tela de análise) ou criados por
            // uma lineup anterior sem id. A grafia raramente bate letra a letra com a
            // da API ("Kauã Prates" x "K. Prates"), e sem esta passagem a importação
            // criava um SEGUNDO jogador em vez de completar o que já existe.
            if (jogador == null && !string.IsNullOrWhiteSpace(nome))
            {
                var semVinculo = await context.Jogadores
                    .Include(j => j.Time)
                    .Where(j => (j.IdApi == null || j.IdApi == 0)
                             && (j.TimeId == time.Id || j.SelecaoId == time.Id))
                    .ToListAsync(ct);

                jogador = semVinculo.FirstOrDefault(j => NomesCorrespondem(j.Nome, nome));

                if (jogador != null)
                    _logger.LogInformation(
                        "[ApiFoot] Jogador {Existente} ({Time}) reaproveitado para \"{DaApi}\" da API — atualizado em vez de duplicado",
                        jogador.Nome, time.Nome, nome);
            }

            // Cria se não existe e busca dados completos imediatamente
            if (jogador == null && !string.IsNullOrWhiteSpace(nome))
            {
                jogador = new Jogador
                {
                    Nome         = nome,
                    Posicao      = posicao ?? "",
                    TimeId       = time.Id,
                    SelecaoId    = time.EhSelecao ? time.Id : null,
                    IdApi        = semIdApi ? null : idApi,
                    NumeroCamisa = numeroCamisa,
                    DtInc        = DateTime.UtcNow
                };
                context.Jogadores.Add(jogador);
                await context.SaveChangesAsync(ct);

                // Busca foto, data de nascimento e nacionalidade na API no momento da importação.
                // Sem id não há o que buscar — fica Atualizado=false até o vínculo acontecer.
                if (!semIdApi)
                    await PreencherDadosApiJogadorAsync(context, jogador, idApi, ct);
                else
                    _logger.LogInformation(
                        "[ApiFoot] Jogador {Nome} ({Time}) criado sem id da API — será vinculado quando a API atribuir o id",
                        nome, time.Nome);
            }

            if (jogador != null)
            {
                var alterado = false;

                if ((jogador.IdApi == null || jogador.IdApi == 0) && idApi > 0)
                {
                    // A API atribuiu id a um jogador salvo sem vínculo: vincula e
                    // completa os dados que ficaram pendentes (foto, nascimento, etc.).
                    jogador.IdApi = idApi;
                    alterado = true;
                    if (!jogador.Atualizado)
                        await PreencherDadosApiJogadorAsync(context, jogador, idApi, ct);
                }

                if (numeroCamisa.HasValue && jogador.NumeroCamisa != numeroCamisa)
                {
                    jogador.NumeroCamisa = numeroCamisa;
                    alterado = true;
                }

                // A lineup é a única fonte que traz o "apelido" curto e legível do jogador
                // (o feed de eventos manda o nome completo/formal, ex.: "L. F. de Morais
                // Francisco" em vez de "Luiz Felipe"). Se o jogador foi cadastrado antes a
                // partir de um nome assim, corrige assim que a lineup trouxer o apelido.
                // Exceto quando o cadastro já foi sincronizado com o FotMob: aí o nome
                // de lá ("Iago Machado") vale mais que o abreviado da lineup ("I. Machado").
                if (origemLineupConfiavel && jogador.SincronizadoFotMobEm == null &&
                    !string.IsNullOrWhiteSpace(nome) && jogador.Nome != nome)
                {
                    jogador.Nome = nome;
                    alterado = true;
                }

                if (!string.IsNullOrWhiteSpace(posicao) && string.IsNullOrWhiteSpace(jogador.Posicao))
                {
                    jogador.Posicao = posicao;
                    alterado = true;
                }

                // Mantém TimeId = clube e SelecaoId = seleção, sem criar jogador duplicado
                // quando o mesmo IdApi aparece em competições de clube e de seleção. Uma
                // seleção nunca entra como origem/destino na Janela de Transferências —
                // só troca real de clube é registrada.
                if (jogador.TimeId != time.Id && jogador.SelecaoId != time.Id)
                {
                    // TimeId atual é a seleção quando: o time carregado está marcado como tal,
                    // ou (defesa extra, caso a competição da seleção não tenha o flag EhSelecao
                    // marcado) quando o SelecaoId já registrado é o próprio TimeId atual — sinal
                    // de que esse "clube" é só o placeholder criado antes de o clube ser conhecido.
                    var origemEhSelecao = (jogador.Time != null && jogador.Time.EhSelecao)
                        || (jogador.SelecaoId != null && jogador.TimeId == jogador.SelecaoId);

                    if (time.EhSelecao)
                    {
                        jogador.SelecaoId = time.Id;
                        alterado = true;
                    }
                    else if (origemEhSelecao)
                    {
                        // O TimeId atual na verdade é a seleção (criado antes do clube ser conhecido)
                        jogador.SelecaoId = jogador.TimeId;
                        jogador.TimeId = time.Id;
                        alterado = true;
                    }
                    else if (jogador.Falecido)
                    {
                        // O clube dele é o último em que jogou, e não há transferência a registrar.
                        _logger.LogInformation(
                            "[ApiFoot] Transferência ignorada (jogador falecido): {Jogador} — {Destino}", jogador.Nome, time.Nome);
                    }
                    else if (!permitirTrocaClube)
                    {
                        // O jogo já foi reprovado em AvaliarLineups: escalação aproveitada,
                        // clube do jogador preservado.
                        _logger.LogInformation(
                            "[ApiFoot] Transferência ignorada (jogo suspeito): {Jogador} — {Origem} → {Destino}",
                            jogador.Nome, jogador.Time?.Nome ?? jogador.TimeId.ToString(), time.Nome);
                    }
                    else if (await JogoEhRetroativoParaJogador(context, jogador, jogo, ct))
                    {
                        // Importação de temporada antiga rodada depois do elenco atual:
                        // o clube de hoje vale mais que o de um jogo de meses atrás. Sem
                        // esta trava, um jogo de 2025 movia o jogador para o clube da época
                        // e o próximo jogo real "devolvia" ele com a data de hoje — era isso
                        // que aparecia na Janela de Transferências como mercado de agora.
                        _logger.LogInformation(
                            "[ApiFoot] Transferência ignorada (jogo anterior ao cadastro atual): {Jogador} — {Origem} → {Destino} ({Data:dd/MM/yyyy})",
                            jogador.Nome, jogador.Time?.Nome ?? jogador.TimeId.ToString(), time.Nome, jogo?.Data);
                    }
                    else
                    {
                        // Transferência entre clubes: troca o clube e registra no
                        // histórico da Janela de Transferências.
                        context.Transferencias.Add(new Transferencia
                        {
                            JogadorId = jogador.Id,
                            TimeOrigemId = jogador.TimeId,
                            TimeDestinoId = time.Id,
                            JogoId = jogo?.Id,
                            Data = jogo?.Data ?? DateTime.UtcNow
                        });
                        _logger.LogInformation(
                            "[ApiFoot] Transferência detectada: {Jogador} — {Origem} → {Destino}",
                            jogador.Nome, jogador.Time?.Nome ?? jogador.TimeId.ToString(), time.Nome);

                        jogador.TimeId = time.Id;
                        alterado = true;
                    }
                }

                if (alterado)
                    await context.SaveChangesAsync(ct);

                if (idApi > 0)
                    map[idApi] = jogador;
                else if (mapSemId != null)
                    mapSemId[ChaveSemId(time.Id, nome)] = jogador;
            }

            return jogador;
        }

        // Busca foto, data de nascimento, nacionalidade, altura e peso na API e
        // marca o jogador como Atualizado. Usado na criação (com id) e no backfill
        // de jogadores criados sem id.
        private async Task PreencherDadosApiJogadorAsync(
            FutebolContext context, Jogador jogador, int idApi, CancellationToken ct)
        {
            try
            {
                var info = await BuscarInfoJogadorAsync(idApi, ct);
                // Cadastro sincronizado com o FotMob: foto, nascimento, nacionalidade e
                // altura de lá não são sobrescritos pela api-football.
                if (info != null && jogador.SincronizadoFotMobEm != null)
                {
                    if (!string.IsNullOrWhiteSpace(info.PrimeiroNome) && string.IsNullOrWhiteSpace(jogador.PrimeiroNome))
                        jogador.PrimeiroNome = info.PrimeiroNome;
                    if (!string.IsNullOrWhiteSpace(info.UltimoNome) && string.IsNullOrWhiteSpace(jogador.UltimoNome))
                        jogador.UltimoNome = info.UltimoNome;
                    if (info.Peso.HasValue && jogador.Peso == null) jogador.Peso = info.Peso;
                }
                else if (info != null)
                {
                    if (!string.IsNullOrEmpty(info.FotoUrl) && !Helpers.ImagemUrlHelper.EhFotoTransfermarkt(jogador.FotoUrl))
                        jogador.FotoUrl = info.FotoUrl;

                    if (info.DataNascimento.HasValue && info.DataNascimento.Value.Year > 1900)
                        jogador.DataNascimento = DateTime.SpecifyKind(info.DataNascimento.Value, DateTimeKind.Unspecified);

                    if (!string.IsNullOrWhiteSpace(info.Nacionalidade))
                    {
                        var nac = await ResolverOuCriarNacionalidade(context, info.Nacionalidade, ct);
                        if (nac != null) jogador.NacionalidadeId = nac.Id;
                    }

                    if (!string.IsNullOrWhiteSpace(info.PrimeiroNome))
                        jogador.PrimeiroNome = info.PrimeiroNome;
                    if (!string.IsNullOrWhiteSpace(info.UltimoNome))
                        jogador.UltimoNome = info.UltimoNome;

                    if (info.Altura.HasValue) jogador.Altura = info.Altura;
                    if (info.Peso.HasValue) jogador.Peso = info.Peso;
                }
                jogador.Atualizado = true;
                jogador.DtAlt = DateTime.UtcNow;
                await context.SaveChangesAsync(ct);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "[ApiFoot] Não foi possível buscar dados extras do jogador {Nome} (IdApi={Id})", jogador.Nome, idApi);
            }
        }

        // Cria um jogador que apareceu só numa transferência (ver
        // TimesController.TransferenciasApi) — ele ainda não entrou em campo por
        // nenhum clube cadastrado, então a importação de jogos nunca o criou.
        // Mesmo caminho da importação: grava o mínimo e completa foto, nascimento,
        // nacionalidade, altura e peso pela API. Salva por conta própria porque
        // o Id do jogador é necessário logo em seguida (registro da transferência).
        public async Task<Jogador?> CriarJogadorDeTransferenciaAsync(
            FutebolContext context, long idApi, string nome, Time clube,
            CancellationToken ct = default)
        {
            if (idApi <= 0 || idApi > int.MaxValue || string.IsNullOrWhiteSpace(nome))
                return null;

            var existente = await context.Jogadores
                .Include(j => j.Time)
                .FirstOrDefaultAsync(j => j.IdApi == idApi, ct);
            if (existente != null) return existente;

            var jogador = new Jogador
            {
                Nome = nome.Trim(),
                Posicao = "",
                TimeId = clube.Id,
                SelecaoId = clube.EhSelecao ? clube.Id : null,
                IdApi = idApi,
                DtInc = DateTime.UtcNow
            };
            context.Jogadores.Add(jogador);
            await context.SaveChangesAsync(ct);

            await PreencherDadosApiJogadorAsync(context, jogador, (int)idApi, ct);

            _logger.LogInformation(
                "[ApiFoot] Jogador {Nome} criado a partir de transferência (IdApi={Id}, clube inicial {Clube}).",
                jogador.Nome, idApi, clube.Nome);

            return jogador;
        }

        // ── Jogadores sem id da API ──────────────────────────────────────────

        private static string ChaveSemId(int timeId, string nome) =>
            $"{timeId}|{NormalizarNome(nome)}";

        // Comparação de nomes: implementação em NomeJogadorHelper, compartilhada com o
        // cadastro manual de jogador da tela de análise (JogosController.CriarJogadorNoTime)
        // — os dois lados precisam casar do mesmo jeito para não duplicar jogador.
        private static string NormalizarNome(string nome) => NomeJogadorHelper.Normalizar(nome);

        private static bool NomesCorrespondem(string a, string b) => NomeJogadorHelper.Corresponde(a, b);

        private static async Task<Nacionalidade?> ResolverOuCriarNacionalidade(
            FutebolContext context, string nomeRaw, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(nomeRaw)) return null;
            // A api-football devolve o país em inglês; traduz antes de buscar/criar
            // para não duplicar a nacionalidade ("Brazil" vs "Brasil") — o filtro por
            // nacionalidade em /Jogadores depende de um nome único por país.
            var nome = CountryHelper.Traduzir(nomeRaw.Trim());
            var nac = await context.Nacionalidades
                .FirstOrDefaultAsync(n => n.Nome.ToLower() == nome.ToLower(), ct);
            if (nac == null)
            {
                nac = new Nacionalidade { Nome = nome };
                context.Nacionalidades.Add(nac);
                await context.SaveChangesAsync(ct);
            }
            return nac;
        }

        private static string TraduzirNomeTIme(string nome)
        {
            // Remove duplicatas como "South Africa South Africa"
            var partes = nome.Trim().Split(' ');
            var metade = partes.Length / 2;
            if (partes.Length >= 2 && partes.Length % 2 == 0 &&
                string.Join(" ", partes[..metade]) == string.Join(" ", partes[metade..]))
                nome = string.Join(" ", partes[..metade]);

            return CountryHelper.Traduzir(nome);
        }

        private async Task<(Time time, bool criado)> ResolverOuCriarTime(
            FutebolContext context,
            string nomeOriginal,
            int idApi,
            string? escudo,
            Guid cicloId,
            CancellationToken ct,
            bool ehSelecao = false)
        {
            var nome = TraduzirNomeTIme(nomeOriginal);

            // O fallback por nome só pode casar com times ainda sem IdApi (cadastrados
            // manualmente, sem vínculo com a API) — nunca com um time já vinculado a OUTRO
            // IdApi, senão dois clubes reais de países diferentes com o mesmo nome (ex.:
            // "Athletic Club" na Espanha e no Brasil) acabam sendo tratados como o mesmo time.
            var time = await context.Times.FirstOrDefaultAsync(t => t.IdApi == idApi, ct)
                    ?? await context.Times.FirstOrDefaultAsync(t => t.IdApi == 0 && t.Nome == nome, ct)
                    ?? (nomeOriginal != nome
                        ? await context.Times.FirstOrDefaultAsync(t => t.IdApi == 0 && t.Nome == nomeOriginal, ct)
                        : null);

            if (time != null)
            {
                if (time.IdApi == 0 && idApi > 0) time.IdApi = idApi;
                if (string.IsNullOrWhiteSpace(time.EscudoUrl) && !string.IsNullOrWhiteSpace(escudo))
                    time.EscudoUrl = escudo;
                // Atualiza nome traduzido se ainda estiver em inglês
                if (nomeOriginal != nome && time.Nome == nomeOriginal)
                    time.Nome = nome;
                if (ehSelecao && !time.EhSelecao)
                    time.EhSelecao = true;
                await context.SaveChangesAsync(ct);
                return (time, false);
            }

            var formacaoPadrao = await context.Formacoes.FirstOrDefaultAsync(ct)
                ?? new Formacao { Nome = "4-3-3" };

            var novoTime = new Time
            {
                Nome             = nome,
                IdApi            = idApi,
                EscudoUrl        = escudo ?? "",
                Cidade           = "Importado",
                CorPrincipal     = "#000000",
                CorSecundaria    = "#FFFFFF",
                FormacaoPadraoId = formacaoPadrao.Id,
                EhSelecao        = ehSelecao
            };

            context.Times.Add(novoTime);
            await context.SaveChangesAsync(ct);

            Log(context, cicloId, "Time", "Criado",
                timeNome: nome,
                detalhes: $"IdApi={idApi} | Escudo={escudo ?? "sem escudo"} | NomeOriginal={nomeOriginal}");

            return (novoTime, true);
        }

        private async Task<Formacao> ObterOuCriarFormacao(
            FutebolContext context, string? nome, CancellationToken ct)
        {
            if (!string.IsNullOrWhiteSpace(nome))
            {
                var existente = await context.Formacoes
                    .FirstOrDefaultAsync(f => f.Nome == nome, ct);
                if (existente != null) return existente;

                var nova = new Formacao { Nome = nome };
                context.Formacoes.Add(nova);
                await context.SaveChangesAsync(ct);
                return nova;
            }

            return await context.Formacoes.FirstOrDefaultAsync(ct)
                ?? new Formacao { Nome = "4-3-3" };
        }

        private void AdicionarEscalacaoVazia(FutebolContext context,
            Jogo jogo, Formacao formCasa, Formacao formVis)
        {
            foreach (var (isTimeCasa, form) in new[] { (true, formCasa), (false, formVis) })
                for (int i = 0; i < 11; i++)
                    context.Escalacoes.Add(new Escalacao
                    {
                        JogoId = jogo.Id,
                        IsTimeCasa = isTimeCasa,
                        Titular = true,
                        FaseEscalacao = "INICIAL"
                    });
        }

        /// <summary>
        /// Salva as estatísticas individuais de cada jogador (fx.Players) para a partida.
        /// Não gera nota nenhuma — a nota continua sendo dada manualmente pelo analista;
        /// essas estatísticas só servem para pré-preencher o formulário de avaliação com
        /// os números reais (finalizações, passes, desarmes, etc.) em vez de partir do zero.
        /// </summary>
        private async Task SalvarEstatisticasJogadoresAsync(
            FutebolContext context, Jogo jogo, AfFixture fx, CancellationToken ct)
        {
            try
            {
                // Limpa notas automáticas de versões anteriores do critério (descontinuado)
                var notasAutomaticasAntigas = await context.Notas
                    .Include(n => n.Detalhes)
                    .Where(n => n.JogoId == jogo.Id && n.IsAutomatica)
                    .ToListAsync(ct);
                foreach (var n in notasAutomaticasAntigas)
                {
                    context.NotaDetalhes.RemoveRange(n.Detalhes);
                    context.Notas.Remove(n);
                }

                var antigas = await context.EstatisticasJogador
                    .Where(e => e.JogoId == jogo.Id)
                    .ToListAsync(ct);
                context.EstatisticasJogador.RemoveRange(antigas);

                // Notas e estatísticas do jogo mudaram: a eleição do craque de todos os
                // analistas ficou velha. Ver CraqueDaPartidaService.InvalidarJogoAsync.
                context.CraquesDaPartida.RemoveRange(
                    await context.CraquesDaPartida.Where(c => c.JogoId == jogo.Id).ToListAsync(ct));

                await context.SaveChangesAsync(ct);

                var todosJogadoresApi = fx.Players.SelectMany(t => t.Players).ToList();
                if (todosJogadoresApi.Count == 0) return;

                // id 0 = jogador ainda sem id na api-football (estreante); não entra na
                // busca por IdApi para não casar por engano com cadastros manuais.
                var idsApi = todosJogadoresApi
                    .Where(p => p.Player.Id > 0)
                    .Select(p => (long)p.Player.Id)
                    .ToList();
                var jogadoresLocais = await context.Jogadores
                    .Where(j => j.IdApi != null && idsApi.Contains(j.IdApi.Value))
                    .ToListAsync(ct);

                // Escalados do jogo carregados sob demanda — usados para casar por nome
                // os jogadores sem IdApi (salvos a partir da lineup sem id).
                List<Jogador>? escalados = null;

                foreach (var p in todosJogadoresApi)
                {
                    var jogador = p.Player.Id > 0
                        ? jogadoresLocais.FirstOrDefault(j => j.IdApi == p.Player.Id)
                        : null;

                    if (jogador == null && !string.IsNullOrWhiteSpace(p.Player.Name))
                    {
                        escalados ??= await context.Escalacoes
                            .Where(e => e.JogoId == jogo.Id && e.JogadorId != null)
                            .Select(e => e.Jogador!)
                            .Distinct()
                            .ToListAsync(ct);

                        var candidatos = escalados
                            .Where(j => (j.IdApi == null || j.IdApi == 0) &&
                                        NomesCorrespondem(j.Nome, p.Player.Name))
                            .ToList();
                        if (candidatos.Count == 1)
                        {
                            jogador = candidatos[0];
                            if (p.Player.Id > 0)
                            {
                                // A API atribuiu id a um jogador salvo sem vínculo — vincula.
                                jogador.IdApi = p.Player.Id;
                                if (string.IsNullOrWhiteSpace(jogador.FotoUrl))
                                    jogador.FotoUrl = p.Player.Photo;
                                _logger.LogInformation(
                                    "[ApiFoot] Jogador {Nome} vinculado ao id {Id} da API via estatísticas do jogo {Jogo}",
                                    jogador.Nome, p.Player.Id, jogo.Id);
                            }
                        }
                    }

                    if (jogador == null) continue;

                    var s = p.Statistics.FirstOrDefault();
                    if (s == null) continue;

                    double.TryParse(s.Games?.Rating, System.Globalization.NumberStyles.Any,
                        System.Globalization.CultureInfo.InvariantCulture, out var rating);

                    context.EstatisticasJogador.Add(new EstatisticaJogador
                    {
                        JogoId            = jogo.Id,
                        JogadorId         = jogador.Id,
                        Fonte             = FonteEstatistica.ApiFootball,
                        Minutos           = s.Games?.Minutes,
                        Rating            = rating > 0 ? rating : null,
                        Capitao           = s.Games?.Captain ?? false,
                        Offsides          = s.Offsides ?? 0,
                        FinalizacoesTotal = s.Shots?.Total ?? 0,
                        FinalizacoesNoGol = s.Shots?.On ?? 0,
                        Gols              = s.Goals?.Total ?? 0,
                        GolsSofridos      = s.Goals?.Conceded ?? 0,
                        Assistencias      = s.Goals?.Assists ?? 0,
                        Defesas           = s.Goals?.Saves ?? 0,
                        PassesTotal       = s.Passes?.Total ?? 0,
                        PassesChave       = s.Passes?.Key ?? 0,
                        PassesCertos      = s.Passes?.PassesCertos ?? 0,
                        Desarmes          = s.Tackles?.Total ?? 0,
                        Bloqueios         = s.Tackles?.Blocks ?? 0,
                        Interceptacoes    = s.Tackles?.Interceptions ?? 0,
                        DuelosTotal       = s.Duels?.Total ?? 0,
                        DuelosVencidos    = s.Duels?.Won ?? 0,
                        DriblesTentados   = s.Dribbles?.Attempts ?? 0,
                        DriblesCertos     = s.Dribbles?.Success ?? 0,
                        DriblesSofridos   = s.Dribbles?.Past ?? 0,
                        FaltasSofridas    = s.Fouls?.Drawn ?? 0,
                        FaltasCometidas   = s.Fouls?.Committed ?? 0,
                        CartoesAmarelos   = s.Cards?.Yellow ?? 0,
                        CartoesVermelhos  = s.Cards?.Red ?? 0,
                        PenaltiSofrido    = s.Penalty?.Won ?? 0,
                        PenaltiCometido   = s.Penalty?.Commited ?? 0,
                        PenaltiPerdido    = s.Penalty?.Missed ?? 0,
                        PenaltiDefendido  = s.Penalty?.Saved ?? 0,
                        PenaltiConvertido = s.Penalty?.Scored ?? 0,
                        EntrouDoBanco     = s.Games?.Substitute ?? false
                    });
                }

                await context.SaveChangesAsync(ct);

                // A fonte deixou de mandar os gols sofridos na maioria dos jogos.
                await GolsSofridosHelper.CompletarAsync(context, new[] { jogo.Id }, ct);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "[ApiFoot] Falha ao salvar estatísticas dos jogadores do jogo {Id}", jogo.Id);
            }
        }

        // ── Utilitários ───────────────────────────────────────────────────────

        // A rodada é o número do fim do round ("Regular Season - 15"); só sem ele vale o
        // primeiro número ("1/128-finals", "2nd Qualifying Round"). Pegar sempre o primeiro
        // lia "World Cup Women U17 - 1" como rodada 17.
        internal static int ParseRodada(string round)
        {
            var m = Regex.Match(round ?? "", @"-\s*(\d+)\s*$");
            if (m.Success) return int.Parse(m.Groups[1].Value);
            m = Regex.Match(round ?? "", @"\d+");
            return m.Success ? int.Parse(m.Value) : 0;
        }

        private static string MapearPosicao(string? pos) => pos?.ToUpperInvariant() switch
        {
            "G" or "GOALKEEPER"  => "Goleiro",
            "D" or "DEFENDER"    => "Defensor",
            "M" or "MIDFIELDER"  => "Meia",
            "F" or "ATTACKER"    => "Atacante",
            _    => pos ?? ""
        };

        private static void Log(
            FutebolContext context,
            Guid cicloId,
            string tipo,
            string acao,
            string? competicaoNome = null,
            string? timeNome = null,
            string? jogoDescricao = null,
            string? detalhes = null)
        {
            context.TransfermarktSincronizacaoLogs.Add(new TransfermarktSincronizacaoLog
            {
                CicloId        = cicloId,
                Data           = DateTime.UtcNow,
                Tipo           = tipo,
                Acao           = acao,
                CompeticaoNome = competicaoNome,
                TimeNome       = timeNome,
                JogoDescricao  = jogoDescricao,
                Detalhes       = detalhes
            });
        }
    }
}
