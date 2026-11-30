using System.Text.RegularExpressions;
using ControleFutebolWeb.Data;
using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Models;
using Microsoft.EntityFrameworkCore;

namespace ControleFutebolWeb.Services
{
    /// <summary>
    /// Lê da tabela pública da CBF (cbf.com.br/futebol-brasileiro/tabelas/{Competicao.CbfTabela}/{ano})
    /// os cartões amarelos (CA) e vermelhos (CV) de cada time e grava em CartoesOficiaisTimes.
    ///
    /// Por que não somar os cartões dos jogos: a api-football só traz cartões de jogadores,
    /// com falhas e sobras, e a CBF conta também técnico e comissão. Nem a soma das súmulas
    /// da própria CBF bate com a tabela dela em todos os times (há ajustes no total de
    /// amarelos), então a fonte do desempate é a tabela publicada.
    ///
    /// A página é renderizada no servidor e traz, no payload do Next.js, um objeto por
    /// time: {"cod_time":"20013","uf_time":"RS","time":"Grêmio",...,"pontos":"41",
    /// "vitorias":"10",...,"gols_pro":"41","gols_contra":"50",...,"cartoes_vermelho":"10",
    /// "cartoes_amarelo":"96",...,"rodada":"37",...}.
    /// </summary>
    public class CartoesOficiaisCbfService
    {
        private const string UrlBase = "https://www.cbf.com.br/futebol-brasileiro/tabelas/";

        private readonly HttpClient _http;
        private readonly FutebolContext _context;
        private readonly ILogger<CartoesOficiaisCbfService> _logger;

        public CartoesOficiaisCbfService(HttpClient http, FutebolContext context, ILogger<CartoesOficiaisCbfService> logger)
        {
            _http = http;
            _context = context;
            _logger = logger;
        }

        public record LinhaCbf(
            string Codigo, string Uf, string Time, int Pontos, int Vitorias,
            int GolsPro, int GolsContra, int Vermelhos, int Amarelos, int? Rodada);

        public record Resultado(int Gravados, int LidosNaFonte, IReadOnlyList<string> SemCorrespondencia, int? Rodada);

        // [^{}]*? mantém cada captura dentro do objeto do próprio time.
        private static readonly Regex RegexTime = new(
            "\\{\"cod_time\":\"(?<cod>\\d+)\",\"uf_time\":\"(?<uf>[A-Z]*)\",\"time\":\"(?<time>[^\"]+)\"" +
            "[^{}]*?\"pontos\":\"(?<pts>-?\\d+)\"" +
            "[^{}]*?\"vitorias\":\"(?<v>\\d+)\"" +
            "[^{}]*?\"gols_pro\":\"(?<gp>\\d+)\",\"gols_contra\":\"(?<gc>\\d+)\"" +
            "[^{}]*?\"cartoes_vermelho\":\"(?<cv>\\d+)\",\"cartoes_amarelo\":\"(?<ca>\\d+)\"" +
            "(?:[^{}]*?\"rodada\":\"(?<rod>\\d+)\")?",
            RegexOptions.Compiled);

        /// <summary>Extrai as linhas da tabela do HTML da página (um registro por clube).</summary>
        public static List<LinhaCbf> ExtrairLinhas(string html)
        {
            // O payload vem como string JS escapada: \" → ".
            var texto = html.Replace("\\\"", "\"");
            var linhas = new Dictionary<string, LinhaCbf>();

            foreach (Match m in RegexTime.Matches(texto))
            {
                var cod = m.Groups["cod"].Value;
                if (linhas.ContainsKey(cod)) continue; // o payload repete o objeto

                linhas[cod] = new LinhaCbf(
                    cod,
                    m.Groups["uf"].Value,
                    DecodificarUnicode(m.Groups["time"].Value),
                    int.Parse(m.Groups["pts"].Value),
                    int.Parse(m.Groups["v"].Value),
                    int.Parse(m.Groups["gp"].Value),
                    int.Parse(m.Groups["gc"].Value),
                    int.Parse(m.Groups["cv"].Value),
                    int.Parse(m.Groups["ca"].Value),
                    m.Groups["rod"].Success ? int.Parse(m.Groups["rod"].Value) : null);
            }

            return linhas.Values.ToList();
        }

        private static string DecodificarUnicode(string s)
            => Regex.Replace(s, @"\\u([0-9a-fA-F]{4})", m => ((char)Convert.ToInt32(m.Groups[1].Value, 16)).ToString());

        /// <summary>
        /// Casa cada linha da CBF com um time da competição: primeiro pelo nome
        /// (TimeNomeMatcher, com e sem a sigla do estado) e, se o nome não resolver
        /// sozinho, pela campanha (pontos, vitórias, gols pró e contra), que é a mesma
        /// nas duas tabelas. Só aceita correspondência única.
        /// </summary>
        public static Dictionary<string, int> Corresponder(
            IReadOnlyList<LinhaCbf> linhas, IReadOnlyList<Classificacao> nossaTabela)
        {
            var resultado = new Dictionary<string, int>();
            var usados = new HashSet<int>();

            foreach (var l in linhas)
            {
                var porNome = nossaTabela
                    .Where(c => c.Time != null && (TimeNomeMatcher.SaoMesmoTime(c.Time.Nome, l.Time)
                                                   || TimeNomeMatcher.SaoMesmoTime(c.Time.Nome, $"{l.Time}-{l.Uf}")))
                    .ToList();

                var porCampanha = nossaTabela
                    .Where(c => c.Pontos == l.Pontos && c.Vitorias == l.Vitorias
                                && c.GolsPro == l.GolsPro && c.GolsContra == l.GolsContra)
                    .ToList();

                Classificacao? escolhido = null;
                if (porNome.Count == 1) escolhido = porNome[0];
                else if (porCampanha.Count == 1) escolhido = porCampanha[0];
                else if (porNome.Count > 1)
                {
                    var ambos = porNome.Intersect(porCampanha).ToList();
                    if (ambos.Count == 1) escolhido = ambos[0];
                }

                if (escolhido != null && usados.Add(escolhido.TimeId))
                    resultado[l.Codigo] = escolhido.TimeId;
            }

            return resultado;
        }

        public static string UrlDa(Competicao competicao, int temporada)
            => $"{UrlBase}{competicao.CbfTabela!.Trim().Trim('/')}/{temporada}";

        /// <summary>Busca a tabela da CBF e regrava os cartões oficiais da competição/temporada.</summary>
        public async Task<Resultado> SincronizarAsync(Competicao competicao, int temporada, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(competicao.CbfTabela))
                throw new InvalidOperationException($"A competição {competicao.Nome} não tem a tabela da CBF configurada.");

            var url = UrlDa(competicao, temporada);
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.UserAgent.ParseAdd("Mozilla/5.0 (compatible; AnaliseDeCraque/1.0)");
            using var resp = await _http.SendAsync(req, ct);
            resp.EnsureSuccessStatusCode();
            var html = await resp.Content.ReadAsStringAsync(ct);

            var linhas = ExtrairLinhas(html);
            if (linhas.Count == 0)
                throw new InvalidOperationException($"Nenhum time encontrado na tabela da CBF ({url}). O formato da página mudou?");

            var jogos = await _context.Jogos.AsNoTracking()
                .Include(j => j.TimeCasa).Include(j => j.TimeVisitante)
                .Where(j => j.CompeticaoId == competicao.Id && j.Temporada == temporada
                            && j.PlacarCasa != null && j.PlacarVisitante != null)
                .ToListAsync(ct);
            var nossaTabela = ClassificacaoCalculator.Calcular(jogos);

            var correspondencia = Corresponder(linhas, nossaTabela);
            var semCorrespondencia = linhas
                .Where(l => !correspondencia.ContainsKey(l.Codigo))
                .Select(l => $"{l.Time} ({l.Uf})")
                .ToList();

            var existentes = await _context.CartoesOficiaisTimes
                .Where(c => c.CompeticaoId == competicao.Id && c.Temporada == temporada)
                .ToListAsync(ct);
            var agora = DateTime.UtcNow;

            foreach (var l in linhas)
            {
                if (!correspondencia.TryGetValue(l.Codigo, out var timeId)) continue;

                var linha = existentes.FirstOrDefault(e => e.TimeId == timeId);
                if (linha == null)
                {
                    linha = new CartaoOficialTime { CompeticaoId = competicao.Id, Temporada = temporada, TimeId = timeId };
                    _context.CartoesOficiaisTimes.Add(linha);
                }

                linha.Amarelos = l.Amarelos;
                linha.Vermelhos = l.Vermelhos;
                linha.Rodada = l.Rodada;
                linha.CodigoFonte = l.Codigo;
                linha.Fonte = "CBF";
                linha.AtualizadoEm = agora;
            }

            await _context.SaveChangesAsync(ct);

            if (semCorrespondencia.Count > 0)
                _logger.LogWarning("[CartoesCBF] {Comp} {Temp}: sem correspondência para {Times}.",
                    competicao.Nome, temporada, string.Join(", ", semCorrespondencia));

            var rodada = linhas.Select(l => l.Rodada).Where(r => r != null).DefaultIfEmpty().Max();
            return new Resultado(correspondencia.Count, linhas.Count, semCorrespondencia, rodada);
        }

        /// <summary>Totais oficiais gravados para a competição/temporada (null = nenhum).</summary>
        public static async Task<CartoesOficiais?> CarregarAsync(FutebolContext context, int competicaoId, int? temporada)
        {
            if (temporada == null) return null;
            var linhas = await context.CartoesOficiaisTimes.AsNoTracking()
                .Where(c => c.CompeticaoId == competicaoId && c.Temporada == temporada)
                .ToListAsync();
            return CartoesOficiais.De(linhas);
        }

        public static CartoesOficiais? Carregar(FutebolContext context, int competicaoId, int? temporada)
        {
            if (temporada == null) return null;
            var linhas = context.CartoesOficiaisTimes.AsNoTracking()
                .Where(c => c.CompeticaoId == competicaoId && c.Temporada == temporada)
                .ToList();
            return CartoesOficiais.De(linhas);
        }
    }
}
