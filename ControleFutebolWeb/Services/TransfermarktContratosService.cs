using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using ControleFutebolWeb.Data;
using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Models;
using HtmlAgilityPack;

namespace ControleFutebolWeb.Services
{
    /// <summary>
    /// Período de contrato dos jogadores, lido do elenco do clube no Transfermarkt.
    ///
    /// Nem a api-football nem o FotMob (que em dez/2026 passou a exigir chamada
    /// assinada) entregam o fim do contrato. A página de elenco detalhada do
    /// Transfermarkt (/kader/verein/{id}/plus/1) traz "No time desde" e "Contrato"
    /// de todo o plantel numa requisição só — bem mais barato e menos agressivo com o
    /// site do que abrir o perfil de cada jogador.
    ///
    /// O clube é identificado pelo "Link do Transfermarkt" do cadastro do time. Sem
    /// link, busca pelo nome e só aceita o resultado cujo elenco de fato bate com o
    /// nosso (jogadores com mesmo nascimento); aí grava o link no time, para a
    /// próxima vez ir direto e para dar como corrigir na edição se precisar.
    /// </summary>
    public class TransfermarktContratosService
    {
        public const string Base = "https://www.transfermarkt.com.br/";

        // Quantos clubes da busca por nome chegam a ter o elenco baixado para conferir.
        private const int CandidatosConferidos = 3;

        private static readonly TimeSpan IntervaloMinimo = TimeSpan.FromMilliseconds(1500);
        private static readonly SemaphoreSlim _porta = new(1, 1);
        private static DateTimeOffset _ultimaChamada = DateTimeOffset.MinValue;

        private static readonly Regex RxIdClube = new(@"transfermarkt\.[a-z.]+/.*?/verein/(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxIdClubeHref = new(@"/verein/(\d+)", RegexOptions.Compiled);
        private static readonly Regex RxIdJogador = new(@"/spieler/(\d+)", RegexOptions.Compiled);
        private static readonly Regex RxData = new(@"\d{2}/\d{2}/\d{4}", RegexOptions.Compiled);
        private static readonly Regex RxAltura = new(@"(\d)[,.](\d{2})\s*m", RegexOptions.Compiled);

        private readonly HttpClient _http;
        private readonly ILogger<TransfermarktContratosService> _log;

        // Por que a última página não serviu (status HTTP, tempo esgotado, página sem
        // elenco). Vai para a mensagem e para /TransfermarktLogs: sem isso, "o site
        // recusou o servidor" e "o link está errado" ficam iguais na tela.
        public string? UltimaFalha { get; private set; }

        /// <summary>O site recusou a consulta (403/429): insistir só prolonga o bloqueio.</summary>
        public bool Recusado { get; private set; }

        public TransfermarktContratosService(HttpClient http, ILogger<TransfermarktContratosService> log)
        {
            _http = http;
            _log = log;
            _http.BaseAddress = new Uri(Base);
            _http.Timeout = TimeSpan.FromSeconds(25);
            _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
            _http.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml;q=0.9,*/*;q=0.8");
            _http.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "pt-BR,pt;q=0.9");
        }

        // ── Fluxo do botão ────────────────────────────────────────────────────

        public record Resultado(bool Ok, string Mensagem, int Atualizados = 0, int NoElencoTm = 0, int SemCorrespondencia = 0);

        /// <summary>
        /// Atualiza contrato (e, de carona, nascimento/altura que estiverem faltando)
        /// dos jogadores do time. Não chama SaveChanges: quem chama decide, junto com o
        /// que mais tiver alterado.
        /// </summary>
        public async Task<Resultado> AtualizarContratosAsync(
            FutebolContext context, Time time, List<Jogador> elenco, CancellationToken ct = default)
        {
            if (time.EhSelecao)
                return new Resultado(false, "Seleção não tem contrato: o período de contrato é buscado só para clubes.");

            List<JogadorTM>? plantel = null;
            int? idClube = ExtrairIdClube(time.LinkTransfermarket);
            var origem = "link do cadastro";

            if (idClube != null)
            {
                plantel = await BuscarElencoAsync(idClube.Value, ct);
            }
            else
            {
                origem = "busca por nome";
                foreach (var candidato in (await BuscarClubesAsync(time.Nome, ct))
                             .OrderByDescending(c => TimeNomeMatcher.SaoMesmoTime(time.Nome, c.Nome))
                             .Take(CandidatosConferidos))
                {
                    var elencoTm = await BuscarElencoAsync(candidato.Id, ct);
                    if (elencoTm == null || elencoTm.Count == 0) continue;

                    // O nome sozinho engana ("Milan" x "Milan Futuro", "Internacional"
                    // de Porto Alegre x de Limeira). Confirma pelo elenco.
                    var casados = Casar(elenco, elencoTm).Count;
                    if (casados >= Math.Max(3, elencoTm.Count / 4))
                    {
                        idClube = candidato.Id;
                        plantel = elencoTm;
                        if (string.IsNullOrWhiteSpace(time.LinkTransfermarket))
                            time.LinkTransfermarket = $"{Base}{candidato.Slug}/startseite/verein/{candidato.Id}";
                        break;
                    }
                }

                if (idClube == null)
                {
                    var msg = $"Clube \"{time.Nome}\" não encontrado no Transfermarkt pelo nome. " +
                              (UltimaFalha == null ? "" : $"Motivo: {UltimaFalha}. ") +
                              "Informe o link do clube em Editar time (campo Link do Transfermarkt).";
                    await RegistrarAsync(context, false, time, msg, ct);
                    return new Resultado(false, msg);
                }
            }

            if (plantel == null || plantel.Count == 0)
            {
                var msg = $"Não foi possível ler o elenco do clube {idClube} no Transfermarkt ({origem})." +
                          (UltimaFalha == null ? "" : $" Motivo: {UltimaFalha}.");
                await RegistrarAsync(context, false, time, msg, ct);
                return new Resultado(false, msg);
            }

            var pares = Casar(elenco, plantel);
            var agora = DateTime.UtcNow;
            var atualizados = 0;

            foreach (var (jogador, tm) in pares)
            {
                var alterado = false;

                if (jogador.IdTransfermarkt != tm.Id) { jogador.IdTransfermarkt = tm.Id; alterado = true; }
                if (jogador.ContratoAte != tm.ContratoAte) { jogador.ContratoAte = tm.ContratoAte; alterado = true; }
                if (jogador.NoClubeDesde != tm.NoClubeDesde) { jogador.NoClubeDesde = tm.NoClubeDesde; alterado = true; }
                if (jogador.ValorMercado != tm.ValorMercado) { jogador.ValorMercado = tm.ValorMercado; alterado = true; }
                if (jogador.EmprestadoPor != tm.EmprestadoPor) { jogador.EmprestadoPor = tm.EmprestadoPor; alterado = true; }
                if (jogador.EmprestadoPorId != tm.EmprestadoPorId) { jogador.EmprestadoPorId = tm.EmprestadoPorId; alterado = true; }

                if (jogador.DataNascimento == null && tm.Nascimento is DateOnly nasc)
                {
                    jogador.DataNascimento = nasc.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
                    alterado = true;
                }

                if (jogador.Altura == null && tm.Altura != null)
                {
                    jogador.Altura = tm.Altura;
                    alterado = true;
                }

                jogador.ContratoAtualizadoEm = agora;
                if (alterado)
                {
                    jogador.DtAlt = agora;
                    atualizados++;
                }
            }

            var semPar = plantel.Count - pares.Count;
            var detalhe = $"Clube {idClube} ({origem}): {plantel.Count} no elenco do Transfermarkt, " +
                          $"{pares.Count} casados com o nosso cadastro, {atualizados} com dado novo.";
            await RegistrarAsync(context, true, time, detalhe, ct);

            return new Resultado(true, detalhe, atualizados, plantel.Count, semPar);
        }

        private static Task RegistrarAsync(FutebolContext context, bool ok, Time time, string detalhes, CancellationToken ct) =>
            LogFonteExterna.RegistrarAsync(context, LogFonteExterna.TipoTransfermarkt,
                $"Contratos do elenco ({time.Nome})", ok, null, detalhes, ct);

        // ── Casamento ─────────────────────────────────────────────────────────

        /// <summary>
        /// Pareia o elenco do Transfermarkt com o nosso. Ordem de confiança: id já
        /// gravado; mesmo nascimento (único no elenco, ou desempatado pelo nome); e só
        /// por nome quando um dos lados não tem nascimento (ou difere em 1 dia).
        /// Nascimentos mais distantes nunca casam, por mais parecido que seja o nome.
        /// </summary>
        public static List<(Jogador Jogador, JogadorTM Tm)> Casar(IReadOnlyList<Jogador> elenco, IReadOnlyList<JogadorTM> plantel)
        {
            var pares = new List<(Jogador, JogadorTM)>();
            var usados = new HashSet<Jogador>();
            var pendentes = new List<JogadorTM>();

            foreach (var tm in plantel)
            {
                var porId = elenco.FirstOrDefault(j => j.IdTransfermarkt == tm.Id && !usados.Contains(j));
                if (porId != null) { pares.Add((porId, tm)); usados.Add(porId); }
                else pendentes.Add(tm);
            }

            foreach (var tm in pendentes)
            {
                Jogador? escolhido = null;

                if (tm.Nascimento is DateOnly nasc)
                {
                    var mesmoDia = elenco
                        .Where(j => !usados.Contains(j) && j.IdTransfermarkt == null && j.DataNascimento.HasValue &&
                                    DateOnly.FromDateTime(j.DataNascimento.Value) == nasc)
                        .ToList();
                    var tmMesmoDia = plantel.Count(p => p.Nascimento == nasc);

                    if (mesmoDia.Count == 1 && tmMesmoDia == 1)
                        escolhido = mesmoDia[0];
                    else if (mesmoDia.Count > 0)
                        escolhido = UnicoPorNome(mesmoDia, tm.Nome);
                }

                if (escolhido == null)
                {
                    // Sem nascimento de um dos lados, ou com 1 dia de diferença: parte
                    // do nosso cadastro veio com a data um dia antes (fuso na
                    // importação). Aí o nome precisa confirmar.
                    var semData = elenco
                        .Where(j => !usados.Contains(j) && j.IdTransfermarkt == null &&
                                    (j.DataNascimento == null || tm.Nascimento == null ||
                                     Math.Abs(DateOnly.FromDateTime(j.DataNascimento.Value).DayNumber -
                                              tm.Nascimento.Value.DayNumber) <= 1))
                        .ToList();
                    escolhido = UnicoPorNome(semData, tm.Nome);
                }

                if (escolhido != null) { pares.Add((escolhido, tm)); usados.Add(escolhido); }
            }

            return pares;
        }

        private static Jogador? UnicoPorNome(List<Jogador> candidatos, string nomeTm)
        {
            var achados = candidatos.Where(j => MesmoNome(j, nomeTm)).Take(2).ToList();
            return achados.Count == 1 ? achados[0] : null;
        }

        public static bool MesmoNome(Jogador j, string nomeTm)
        {
            foreach (var nome in new[] { j.Nome, j.NomeExibicao })
            {
                if (string.IsNullOrWhiteSpace(nome)) continue;
                var a = NomeJogadorHelper.Normalizar(nome);
                var b = NomeJogadorHelper.Normalizar(nomeTm);
                if (a == b || NomeJogadorHelper.Corresponde(a, b)) return true;

                // "Maignan" ↔ "Mike Maignan", "M. Maignan" ↔ "Mike Maignan": mesmo
                // último sobrenome e, se os dois têm prenome, mesma inicial.
                var ta = a.Split(' ');
                var tb = b.Split(' ');
                if (ta[^1].Length >= 4 && ta[^1] == tb[^1] &&
                    (ta.Length == 1 || tb.Length == 1 || ta[0][0] == tb[0][0]))
                    return true;
            }
            return false;
        }

        // ── Leitura das páginas ───────────────────────────────────────────────

        public record ClubeTM(int Id, string Nome, string Slug);

        public record JogadorTM(
            long Id, string Nome, int? Camisa, DateOnly? Nascimento, int? Altura,
            DateOnly? NoClubeDesde, DateOnly? ContratoAte, string? FotoUrl = null, long? ValorMercado = null,
            string? EmprestadoPor = null, int? EmprestadoPorId = null);

        /// <summary>Id do clube num link do Transfermarkt (".../verein/5").</summary>
        public static int? ExtrairIdClube(string? link)
        {
            if (string.IsNullOrWhiteSpace(link)) return null;
            var m = RxIdClube.Match(link);
            return m.Success && int.TryParse(m.Groups[1].Value, out var id) ? id : null;
        }

        public async Task<List<ClubeTM>> BuscarClubesAsync(string nome, CancellationToken ct = default)
        {
            var html = await BaixarAsync("schnellsuche/ergebnis/schnellsuche?query=" + Uri.EscapeDataString(nome), ct);
            return html == null ? new List<ClubeTM>() : LerBuscaClubes(html);
        }

        /// <summary>
        /// Clubes de uma competição. O caminho é o da página no site, ex.:
        /// "startseite/wettbewerb/GB1" (liga) ou "teilnehmer/pokalwettbewerb/CL" (copa).
        /// </summary>
        public async Task<List<ClubeTM>> BuscarClubesDaCompeticaoAsync(string caminho, CancellationToken ct = default)
        {
            var html = await BaixarAsync("-/" + caminho, ct);
            return html == null ? new List<ClubeTM>() : LerClubes(html, "//table[contains(@class,'items')]");
        }

        /// <summary>Histórico de transferências de um jogador; null se não deu para ler.</summary>
        public async Task<HistoricoTransferencias?> BuscarTransferenciasAsync(long idJogador, CancellationToken ct = default)
        {
            var json = await BaixarAsync($"ceapi/transferHistory/list/{idJogador}", ct);
            if (json == null) return null;

            var historico = LerTransferencias(json);
            if (historico == null) UltimaFalha = "o histórico de transferências veio num formato inesperado";
            return historico;
        }

        public async Task<List<JogadorTM>?> BuscarElencoAsync(int idClube, CancellationToken ct = default)
        {
            // Sem saison_id o Transfermarkt devolve o elenco atual; o slug não importa.
            var html = await BaixarAsync($"-/kader/verein/{idClube}/plus/1", ct);
            if (html == null) return null;

            var elenco = LerElenco(html);
            if (elenco.Count == 0) UltimaFalha = DescreverPaginaSemElenco(html);
            return elenco;
        }

        public static List<ClubeTM> LerBuscaClubes(string html) => LerClubes(html, "//div[@id='club-grid']");

        public static List<ClubeTM> LerClubes(string html, string onde)
        {
            var doc = new HtmlDocument();
            doc.LoadHtml(html);

            var lista = new List<ClubeTM>();
            var links = doc.DocumentNode.SelectNodes(
                onde + "//td[contains(@class,'hauptlink')]/a[contains(@href,'/startseite/verein/')]");
            if (links == null) return lista;

            foreach (var a in links)
            {
                var href = a.GetAttributeValue("href", "");
                var m = RxIdClubeHref.Match(href);
                if (!m.Success || !int.TryParse(m.Groups[1].Value, out var id)) continue;
                if (lista.Any(c => c.Id == id)) continue;

                var nome = WebUtility.HtmlDecode(a.GetAttributeValue("title", a.InnerText)).Trim();
                if (nome.Length == 0) continue;
                var slug = href.TrimStart('/').Split('/')[0];
                lista.Add(new ClubeTM(id, nome, slug));
            }
            return lista;
        }

        /// <summary>
        /// Tabela "items" da página de elenco detalhada. As colunas são achadas pelo
        /// cabeçalho, não pela posição, porque a ordem muda entre as versões do site
        /// (e a página de seleção não tem a coluna de contrato).
        /// </summary>
        public static List<JogadorTM> LerElenco(string html)
        {
            var doc = new HtmlDocument();
            doc.LoadHtml(html);

            var lista = new List<JogadorTM>();
            var tabela = doc.DocumentNode.SelectSingleNode("//div[@id='yw1']//table[contains(@class,'items')]")
                         ?? doc.DocumentNode.SelectSingleNode("//table[contains(@class,'items')]");
            if (tabela == null) return lista;

            var cabecalho = tabela.SelectNodes("./thead/tr/th")?
                .Select(th => NomeJogadorHelper.Normalizar(WebUtility.HtmlDecode(th.InnerText)))
                .ToList() ?? new List<string>();

            int Coluna(params string[] chaves) =>
                cabecalho.FindIndex(t => chaves.Any(c => t.Contains(c)));

            var colNasc = Coluna("nasc", "birth");
            var colAltura = Coluna("altura", "height");
            var colDesde = Coluna("desde", "joined", "since");
            var colContrato = Coluna("contrato", "contract");
            var colValor = Coluna("valor de mercado", "market value");

            var linhas = tabela.SelectNodes("./tbody/tr[contains(@class,'odd') or contains(@class,'even')]");
            if (linhas == null) return lista;

            foreach (var tr in linhas)
            {
                var tds = tr.Elements("td").ToList();
                var link = tr.SelectSingleNode(".//td[contains(@class,'hauptlink')]/a[contains(@href,'/profil/spieler/')]");
                if (link == null) continue;

                var m = RxIdJogador.Match(link.GetAttributeValue("href", ""));
                if (!m.Success || !long.TryParse(m.Groups[1].Value, out var id)) continue;

                string Celula(int i) => i >= 0 && i < tds.Count ? WebUtility.HtmlDecode(tds[i].InnerText).Trim() : "";

                var camisa = tr.SelectSingleNode(".//div[contains(@class,'rn_nummer')]")?.InnerText.Trim();

                var (dono, idDono) = EmprestadoPor(tr);

                lista.Add(new JogadorTM(
                    id,
                    WebUtility.HtmlDecode(link.InnerText).Trim(),
                    int.TryParse(camisa, out var n) ? n : null,
                    Data(Celula(colNasc)),
                    Altura(Celula(colAltura)),
                    Data(Celula(colDesde)),
                    Data(Celula(colContrato)),
                    Foto(tr),
                    ValorEuros.Ler(Celula(colValor)),
                    dono, idDono));
            }

            return lista;
        }

        public static HistoricoTransferencias? LerTransferencias(string json)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                var itens = doc.RootElement.GetProperty("transfers").EnumerateArray().Select(t => new HistoricoTransferencias.Item(
                    Texto(t, "season") ?? "",
                    DateOnly.TryParseExact(Texto(t, "dateUnformatted"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null,
                    Clube(t.GetProperty("from")), Clube(t.GetProperty("to")),
                    Texto(t, "marketValue"), Texto(t, "fee"),
                    t.TryGetProperty("upcoming", out var futura) && futura.ValueKind == JsonValueKind.True)).ToList();
                var total = Texto(doc.RootElement, "formattedFeeSum");
                return new HistoricoTransferencias(itens, ValorEuros.Ler(total) > 0 ? total : null);
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException) { return null; }

            static HistoricoTransferencias.Clube Clube(JsonElement c) => new(
                Texto(c, "clubName") ?? "Não informado", Caminho(Texto(c, "clubEmblem-2x")), Caminho(Texto(c, "countryFlag")));

            // "Valor de empréstimo:<br /><i>€1.20mi</i>" → "Valor de empréstimo: €1.20mi"; "-" e "?" são vazio.
            static string? Texto(JsonElement e, string campo)
            {
                if (!e.TryGetProperty(campo, out var v) || v.ValueKind != JsonValueKind.String) return null;
                var s = Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(v.GetString()!, "<[^>]+>", " ")), @"\s+", " ").Trim();
                return s is "" or "-" or "?" ? null : s;
            }

            static string? Caminho(string? url)
            {
                var m = Regex.Match(url ?? "", $@"^https://{Regex.Escape(ImagemUrlHelper.HostFotosTransfermarkt)}/((?:wappen|flagge)/\w+/[\w-]+\.(?:png|jpg|svg))");
                return m.Success ? m.Groups[1].Value : null;
            }
        }

        /// <summary>Página que veio com sucesso mas sem elenco: em geral, verificação antirrobô.</summary>
        internal static string DescreverPaginaSemElenco(string html)
        {
            if (string.IsNullOrWhiteSpace(html)) return "o site respondeu com uma página vazia";

            var doc = new HtmlDocument();
            doc.LoadHtml(html);
            var titulo = WebUtility.HtmlDecode(doc.DocumentNode.SelectSingleNode("//title")?.InnerText ?? "").Trim();
            if (titulo.Length > 100) titulo = titulo[..100];
            return $"a página veio sem a tabela do elenco ({html.Length} caracteres, título \"{titulo}\")";
        }

        // O retrato do elenco vem pequeno ("/medium/"); o mesmo arquivo existe em "/big/".
        // Quem não tem foto vem com "default.jpg", a silhueta de lá.
        private static string? Foto(HtmlNode linha)
        {
            foreach (var img in linha.SelectNodes(".//img") ?? Enumerable.Empty<HtmlNode>())
            {
                var m = RxFoto.Match(img.GetAttributeValue("data-src", "") + " " + img.GetAttributeValue("src", ""));
                if (m.Success)
                    return m.Groups[1].Value.StartsWith("default", StringComparison.OrdinalIgnoreCase) ? null
                        : $"https://{ImagemUrlHelper.HostFotosTransfermarkt}/portrait/big/{m.Groups[1].Value}";
            }
            return null;
        }

        // Quem está emprestado ao clube tem um ícone com a dica "Emprestado do: Atlético Mineiro; Até: 31/12/2026".
        private static (string? Clube, int? Id) EmprestadoPor(HtmlNode linha)
        {
            foreach (var a in linha.SelectNodes(".//a[@title]") ?? Enumerable.Empty<HtmlNode>())
            {
                var m = RxEmprestimo.Match(WebUtility.HtmlDecode(a.GetAttributeValue("title", "")));
                if (m.Success) return (m.Groups[1].Value, int.TryParse(RxIdClubeHref.Match(a.GetAttributeValue("href", "")).Groups[1].Value, out var id) ? id : null);
            }
            return (null, null);
        }

        private static readonly Regex RxEmprestimo = new(@"^\s*Emprestad[oa] (?:d[oae]s?|por):\s*([^;]*[^;\s])\s*(?:;|$)", RegexOptions.IgnoreCase);

        private static readonly Regex RxFoto = new(@"https://img\.a\.transfermarkt\.technology/portrait/\w+/([\w.-]+\.(?:jpe?g|png|webp))", RegexOptions.IgnoreCase);

        private static DateOnly? Data(string texto)
        {
            var m = RxData.Match(texto);
            return m.Success && DateOnly.TryParseExact(m.Value, "dd/MM/yyyy", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var d) ? d : null;
        }

        private static int? Altura(string texto)
        {
            var m = RxAltura.Match(texto);
            return m.Success ? int.Parse(m.Groups[1].Value + m.Groups[2].Value) : null;
        }

        /// <summary>
        /// Uma requisição por vez ao site, com intervalo mínimo entre elas. Null em
        /// qualquer falha: quem chama transforma em mensagem para a tela.
        /// </summary>
        private async Task<string?> BaixarAsync(string url, CancellationToken ct)
        {
            await _porta.WaitAsync(ct);
            UltimaFalha = null;
            Recusado = false;
            try
            {
                var desde = DateTimeOffset.UtcNow - _ultimaChamada;
                if (desde < IntervaloMinimo) await Task.Delay(IntervaloMinimo - desde, ct);

                using var resp = await _http.GetAsync(url, ct);
                _ultimaChamada = DateTimeOffset.UtcNow;

                if (resp.StatusCode != HttpStatusCode.OK)
                {
                    Recusado = resp.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests;
                    UltimaFalha = $"o site respondeu HTTP {(int)resp.StatusCode}";
                    _log.LogWarning("[TransfermarktContratos] {Status} em {Url}", (int)resp.StatusCode, url);
                    return null;
                }
                return await resp.Content.ReadAsStringAsync(ct);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                UltimaFalha = ex is TaskCanceledException ? "o site não respondeu a tempo" : $"falha de conexão ({ex.Message})";
                _log.LogWarning(ex, "[TransfermarktContratos] Falha em {Url}", url);
                return null;
            }
            finally
            {
                _porta.Release();
            }
        }
    }
}
