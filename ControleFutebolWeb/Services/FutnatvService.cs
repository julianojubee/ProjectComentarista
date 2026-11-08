using System.Text.Json;
using System.Text.RegularExpressions;

namespace ControleFutebolWeb.Services
{
    // Lê a grade do futnatv.net (jogos do dia com a plataforma de transmissão de cada um).
    //
    // Até nov/2026 havia uma API pública (GET /api/futebol?data=yyyy-MM-dd). Ela foi
    // tirada do ar (404) e a grade passou a vir embutida no HTML da página do dia, num
    // <script id="futnatv-initial-schedule">window.__FUTNATV_INITIAL_SCHEDULE__={...}</script>
    // com o MESMO payload de antes ({sport, dateKey, payload: {schedule: [...]}}).
    // As páginas são relativas a hoje (fuso de Brasília): "/", "/amanha", "/ontem",
    // "/d2", "/d-3"... até 7 dias para cada lado. O basquete usa o prefixo "/basquete/".
    public partial class FutnatvService
    {
        private readonly HttpClient _http;
        private readonly ILogger<FutnatvService> _logger;

        private static readonly TimeZoneInfo FusoBrasil =
            TimeZoneInfo.FindSystemTimeZoneById(
                OperatingSystem.IsWindows() ? "E. South America Standard Time" : "America/Sao_Paulo");

        public FutnatvService(HttpClient http, ILogger<FutnatvService> logger)
        {
            _http = http;
            _http.BaseAddress = new Uri("https://futnatv.net/");
            _http.Timeout = TimeSpan.FromSeconds(15);
            _logger = logger;
        }

        public const string Futebol = "futebol";
        public const string Basquete = "basquete";

        // O site só publica 7 dias para cada lado de hoje.
        public const int JanelaDias = 7;

        // "Hoje" no fuso do site. Substituível nos testes, que usam datas fixas.
        public Func<DateOnly> Hoje { get; set; } =
            () => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, FusoBrasil));

        // Caminho da página do dia, ou null se a data estiver fora da janela do site.
        public static string? CaminhoDoDia(string esporte, DateOnly dia, DateOnly hoje)
        {
            var offset = dia.DayNumber - hoje.DayNumber;
            if (Math.Abs(offset) > JanelaDias) return null;

            var baseEsporte = esporte == Futebol ? "" : $"{esporte}/";
            var slug = offset switch
            {
                0 => "",
                -1 => "ontem",
                1 => "amanha",
                _ => $"d{offset}",
            };
            return baseEsporte + slug;
        }

        [GeneratedRegex(
            @"<script[^>]*\bid\s*=\s*[""']futnatv-initial-schedule[""'][^>]*>(?<json>.*?)</script>",
            RegexOptions.Singleline | RegexOptions.IgnoreCase)]
        private static partial Regex ScriptGrade();

        private const string PrefixoGrade = "window.__FUTNATV_INITIAL_SCHEDULE__=";

        private class GradeInicial
        {
            [System.Text.Json.Serialization.JsonPropertyName("payload")]
            public FutnatvResponse? Payload { get; set; }
        }

        // Extrai o payload da grade embutida no HTML. Null se a página não trouxer o script.
        public static FutnatvResponse? ExtrairGrade(string html)
        {
            var m = ScriptGrade().Match(html);
            if (!m.Success) return null;

            var fonte = m.Groups["json"].Value.Trim();
            if (!fonte.StartsWith(PrefixoGrade, StringComparison.Ordinal)) return null;

            var json = fonte[PrefixoGrade.Length..].TrimEnd().TrimEnd(';');
            return JsonSerializer.Deserialize<GradeInicial>(json)?.Payload;
        }

        // dataBrasilia: data (sem hora) no fuso de referência do site.
        // Não engole erro: quem chama decide como logar/monitorar a falha (ver AtualizarTransmissoesService).
        public async Task<FutnatvResultado> BuscarJogosDoDiaAsync(
            DateOnly dataBrasilia, CancellationToken ct = default, string esporte = Futebol)
        {
            var chaveData = dataBrasilia.ToString("yyyy-MM-dd");
            var caminho = CaminhoDoDia(esporte, dataBrasilia, Hoje());
            if (caminho == null)
                return new FutnatvResultado(false, $"{esporte} {chaveData}", new List<FutnatvJogo>(),
                    $"Data fora da janela de {JanelaDias} dias publicada pelo futnatv.");

            var url = "/" + caminho;
            try
            {
                var html = await _http.GetStringAsync(caminho, ct);
                var grade = ExtrairGrade(html);
                if (grade == null)
                    return new FutnatvResultado(false, url, new List<FutnatvJogo>(),
                        "Página sem a grade embutida (futnatv-initial-schedule) — o site mudou de formato?");

                var dia = grade.Schedule?.FirstOrDefault(d => d.Key == chaveData);
                if (dia == null)
                    // Virada de dia entre o nosso relógio e o do site: "/" já é outro dia.
                    return new FutnatvResultado(false, url, new List<FutnatvJogo>(),
                        $"Página trouxe {string.Join(", ", grade.Schedule?.Select(d => d.Key) ?? [])} em vez de {chaveData}.");

                return new FutnatvResultado(true, url, dia.Games ?? new List<FutnatvJogo>(), null);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or NotSupportedException or JsonException)
            {
                _logger.LogWarning(ex, "[Futnatv] Falha ao buscar jogos de {Esporte} de {Data}.", esporte, chaveData);
                return new FutnatvResultado(false, url, new List<FutnatvJogo>(), ex.Message);
            }
        }
    }
}
