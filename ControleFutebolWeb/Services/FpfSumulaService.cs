using System.Globalization;
using ControleFutebolWeb.Data;
using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using static ControleFutebolWeb.Helpers.FpfSumulaParser;

namespace ControleFutebolWeb.Services
{
    /// <param name="FonteFora">As súmulas não responderam: não adianta tentar o próximo jogo agora.</param>
    public record ResultadoFpf(bool Ok, string Mensagem, bool FonteFora = false);

    /// <summary>
    /// Escalação e substituições pela súmula oficial da Federação Paulista, para os
    /// torneios paulistas que só o Flashscore cobre (Paulistão Feminino). O Flashscore
    /// traz placar, lances e estatísticas, mas não publica a escalação desses jogos; a
    /// súmula da FPF tem titulares, reservas e substituições com o minuto.
    ///
    /// As súmulas são PDFs numerados em sequência ({pasta}/1.pdf, 2.pdf...), com a pasta
    /// do campeonato no de-para flashscore-{slug}.json. O jogo é achado lendo o
    /// cabeçalho de cada súmula (data e os dois times, com o nome de cada time na FPF
    /// também no de-para) — a tabela do site da FPF, que daria o número direto, fica
    /// atrás de uma verificação anti-robô do Cloudflare, e as súmulas não.
    ///
    /// Só entram as atletas que casam com o elenco que já está na base: a súmula traz o
    /// nome completo ("Gabriela Maria Zanotti Demoner") e a base o nome de jogo
    /// ("Gabi Zanotti"), e cadastrar a partir da súmula duplicaria jogadora. Quem não
    /// casa fica de fora e sai listado na mensagem. Gols e cartões continuam com o
    /// Flashscore: duas fontes gravando o mesmo lance duplicariam gol.
    ///
    /// RISCO: PDF sem contrato; mudança de layout quebra a leitura — por isso a mensagem
    /// diz quantas titulares casaram de quantas a súmula listou, de cada lado.
    /// </summary>
    public class FpfSumulaService
    {
        private static readonly SemaphoreSlim _porta = new(1, 1);
        private static readonly TimeSpan IntervaloMinimo = TimeSpan.FromMilliseconds(400);
        private static DateTimeOffset _ultimaChamada = DateTimeOffset.MinValue;

        private readonly HttpClient _http;
        private readonly IMemoryCache _cache;
        private readonly IWebHostEnvironment _env;
        private readonly EspnEscalacaoService _aplicador;
        private readonly ILogger<FpfSumulaService> _logger;

        public FpfSumulaService(
            HttpClient http, IMemoryCache cache, IWebHostEnvironment env,
            EspnEscalacaoService aplicador, ILogger<FpfSumulaService> logger)
        {
            _http = http;
            _http.Timeout = TimeSpan.FromSeconds(30);
            _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Safari/537.36");
            _cache = cache;
            _env = env;
            _aplicador = aplicador;
            _logger = logger;
        }

        /// <summary>O torneio da competição tem súmula da FPF configurada no de-para?</summary>
        public async Task<bool> CobreAsync(Competicao? competicao, CancellationToken ct = default) =>
            !string.IsNullOrWhiteSpace(
                (await DeParaFlashscore.LerAsync(_env.WebRootPath, competicao?.LinkTransfermarket, ct))?.Competicao?.Fpf?.Sumulas);

        /// <param name="usuarioId">
        /// Null = só a escalação compartilhada (sincronização da competição, sem usuário).
        /// </param>
        public async Task<ResultadoFpf> ImportarEscalacaoAsync(
            FutebolContext context, int jogoId, string? usuarioId, CancellationToken ct = default)
        {
            var jogo = await context.Jogos
                .Include(j => j.TimeCasa)
                .Include(j => j.TimeVisitante)
                .Include(j => j.Competicao)
                .FirstOrDefaultAsync(j => j.Id == jogoId, ct);
            if (jogo == null) return new(false, "Jogo não encontrado.");

            var dePara = await DeParaFlashscore.LerAsync(_env.WebRootPath, jogo.Competicao?.LinkTransfermarket, ct);
            var fpf = dePara?.Competicao?.Fpf;
            if (dePara == null || string.IsNullOrWhiteSpace(fpf?.Sumulas))
                return new(false, "A competição não tem súmula da FPF configurada.");

            // Nome de cada um dos nossos dois times na FPF.
            string? nomeFpfCasa = null, nomeFpfVisitante = null;
            foreach (var t in dePara.Times.Where(t => !string.IsNullOrWhiteSpace(t.NomeFpf)))
            {
                var nosso = await DeParaFlashscore.TimeAsync(context, t, ct);
                if (nosso?.Id == jogo.TimeCasaId) nomeFpfCasa = t.NomeFpf;
                if (nosso?.Id == jogo.TimeVisitanteId) nomeFpfVisitante = t.NomeFpf;
            }
            if (nomeFpfCasa == null || nomeFpfVisitante == null)
                return new(false, "Um dos times não tem nomeFpf no de-para da competição.");

            if (jogo.Data == null) return new(false, "O jogo está sem data.");
            var dia = DateHelper.ParaBrasilia(jogo.Data)!.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

            var (sumula, foraDoAr) = await AcharSumulaAsync(fpf.Sumulas!, dia, nomeFpfCasa, nomeFpfVisitante, ct);
            if (foraDoAr)
                return new(false, "As súmulas da FPF não responderam.", FonteFora: true);
            if (sumula == null)
                return new(false, "A FPF ainda não publicou a súmula deste jogo (ou data e times não batem).");

            // A súmula põe o mandante da FPF à esquerda; o nosso mandante pode ser o outro.
            var mandanteFpfEhNossaCasa = Mesmo(sumula.Mandante, nomeFpfCasa);

            var partes = new List<string>();
            var foraDoElenco = new List<string>();
            var porNumero = new Dictionary<(bool Casa, int Numero), int>();

            foreach (var ehCasa in new[] { true, false })
            {
                var daSumula = ehCasa == mandanteFpfEhNossaCasa ? sumula.JogadorasMandante : sumula.JogadorasVisitante;
                var time = ehCasa ? jogo.TimeCasa : jogo.TimeVisitante;
                if (daSumula.Count == 0 || time == null) continue;

                var elenco = await EspnEscalacaoService.ElencoAsync(context, time.Id, ct);
                var casadas = CasarJogadoras(elenco, daSumula);

                var entraram = sumula.Substituicoes
                    .Where(s => s.Mandante == (ehCasa == mandanteFpfEhNossaCasa))
                    .Select(s => s.NumeroEntrou).ToHashSet();

                var atletas = new List<EspnEscalacaoService.AtletaEscalado>();
                foreach (var a in daSumula)
                {
                    if (!casadas.TryGetValue(a.Numero, out var jogador))
                    {
                        foraDoElenco.Add($"{a.Nome} ({time.Nome}, {a.Numero})");
                        continue;
                    }
                    porNumero[(ehCasa, a.Numero)] = jogador.Id;
                    atletas.Add(new EspnEscalacaoService.AtletaEscalado(
                        jogador.Nome, null, jogador.Posicao ?? "", a.Titular,
                        Atuou: a.Titular || entraram.Contains(a.Numero), JogadorId: jogador.Id));
                }

                if (atletas.Count(a => a.Titular) == 0) continue;

                await _aplicador.AplicarAtletasAsync(
                    context, jogo, ehCasa, null, atletas, usuarioId, FonteEscalacao.Fpf, ct);

                partes.Add($"{time.Nome}: {atletas.Count(a => a.Titular)}/{daSumula.Count(a => a.Titular)} titulares " +
                           $"e {atletas.Count(a => !a.Titular)}/{daSumula.Count(a => !a.Titular)} reservas");
            }

            if (partes.Count == 0)
                return new(false, "Nenhuma titular da súmula da FPF casou com o elenco dos times.");

            // Substituições: troca completa, como a FIFA e a ESPN fazem — o Flashscore não
            // publica substituição neste torneio, então o que havia foi digitado ou veio
            // de uma leitura anterior desta mesma súmula.
            var subs = new List<Substituicao>();
            foreach (var s in sumula.Substituicoes)
            {
                var ehCasa = s.Mandante == mandanteFpfEhNossaCasa;
                if (porNumero.TryGetValue((ehCasa, s.NumeroSaiu), out var saiu) &&
                    porNumero.TryGetValue((ehCasa, s.NumeroEntrou), out var entrou))
                    subs.Add(new Substituicao
                    {
                        JogoId = jogo.Id, JogadorSaiuId = saiu, JogadorEntrouId = entrou,
                        Minuto = s.Minuto, IsTimeCasa = ehCasa,
                    });
            }
            if (sumula.Substituicoes.Count > 0)
            {
                context.Substituicoes.RemoveRange(
                    await context.Substituicoes.Where(x => x.JogoId == jogo.Id).ToListAsync(ct));
                context.Substituicoes.AddRange(subs);
            }

            await context.SaveChangesAsync(ct);

            var msg = $"Súmula da FPF: {string.Join("; ", partes)}; " +
                      $"{subs.Count}/{sumula.Substituicoes.Count} substituições.";
            if (foraDoElenco.Count > 0)
            {
                msg += $" Sem correspondência no elenco (ficaram de fora): {string.Join(", ", foraDoElenco)}.";
                _logger.LogInformation("[FpfSumula] Jogo {Id}: sem correspondência no elenco: {Nomes}",
                    jogo.Id, string.Join(", ", foraDoElenco));
            }
            return new(true, msg);
        }

        // ── Casamento com o elenco ───────────────────────────────────────────

        // Sobrenomes comuns demais para casar um apelido de uma palavra só ("Silva").
        private static readonly HashSet<string> SobrenomesComuns = new(StringComparer.Ordinal)
        {
            "silva", "santos", "souza", "sousa", "oliveira", "lima", "pereira", "costa", "rodrigues",
            "ferreira", "alves", "gomes", "martins", "ribeiro", "carvalho", "almeida", "barbosa",
            "araujo", "melo", "nascimento", "lopes", "moreira", "rocha", "dias", "cruz", "machado",
        };

        /// <summary>
        /// Número da camisa na súmula → jogador do elenco. Do critério mais forte para o
        /// mais fraco, cada um aplicado a todas as atletas antes do seguinte (o forte não
        /// perde a jogadora para o fraco):
        ///   1. nome do cadastro corresponde ao da súmula (NomeJogadorHelper: "Jissele" ~
        ///      "Jissele Agnes Machado", "A. Alves" ~ "Andressa Alves da Silva") — ou o
        ///      nome completo do cadastro (PrimeiroNome + UltimoNome);
        ///   2. toda palavra do cadastro aparece na súmula, por inteiro, pela inicial ou
        ///      pelas três primeiras letras ("Gabi Zanotti" ~ "Gabriela Maria Zanotti
        ///      Demoner"; o primeiro nome também pelas duas: "Je Soares" ~ "Jessica
        ///      Soares da Silva"), com a última palavra do cadastro inteira — ou o
        ///      contrário, a súmula contida no cadastro ("Ivana Fuso" ~ "Ivana Ferreira Fuso");
        ///   3. com a camisa do cadastro conferindo: apelido de uma palavra que é
        ///      sobrenome da súmula ("Lodi" ~ "Andressa Lodi"), ou a última palavra do
        ///      cadastro na súmula ("Bia Menezes" ~ "Beatriz Ferreira de Menezes");
        ///   4. o mesmo sem a camisa, para sobrenome de seis letras ou mais
        ///      ("Valverde" ~ "Laura Valverde Moreira") — a checagem de ambiguidade
        ///      descarta quando outra atleta da súmula tem o mesmo sobrenome;
        ///   5. mesma camisa e o primeiro nome começando igual ("Tainá Maranhão" ~
        ///      "Tainá Jose Lopes", "Andressinha" ~ "Andressa Cavalari Machry").
        /// Empate no mesmo critério desempata pela camisa e pelo nome exato. Jogadora
        /// cadastrada duas vezes com o mesmo nome (acontece: importações diferentes
        /// criaram a mesma atleta) não é empate de verdade: fica a que tem posição e
        /// camisa, e na igualdade a mais antiga. Outro empate fica sem par — melhor
        /// sem escalação do que com a jogadora errada.
        /// </summary>
        internal static Dictionary<int, Jogador> CasarJogadoras(List<Jogador> elenco, List<JogadoraSumula> sumula)
        {
            var resultado = new Dictionary<int, Jogador>();
            var usados = new HashSet<int>();

            var criterios = new Func<Jogador, JogadoraSumula, bool>[]
            {
                (j, a) => NomeJogadorHelper.Corresponde(j.Nome, a.Nome) ||
                          (j.NomeExibicao != j.Nome && NomeJogadorHelper.Corresponde(j.NomeExibicao, a.Nome)),
                (j, a) => PalavrasContidas(j.Nome, a.Nome) || PalavrasContidas(SemPalavraCortada(a.Nome), j.Nome),
                (j, a) => j.NumeroCamisa == a.Numero &&
                          (ApelidoSobrenome(j.Nome, a.Nome) || MesmoSobrenome(j.Nome, a.Nome)),
                (j, a) => ApelidoSobrenome(j.Nome, a.Nome, tamanhoMinimo: 6),
                (j, a) => j.NumeroCamisa == a.Numero && MesmoComecoDoNome(j.Nome, a.Nome),
            };

            foreach (var criterio in criterios)
            {
                foreach (var a in sumula)
                {
                    if (resultado.ContainsKey(a.Numero)) continue;

                    var candidatos = elenco.Where(j => !usados.Contains(j.Id) && criterio(j, a)).ToList();
                    if (candidatos.Count > 1)
                    {
                        var mesmaCamisa = candidatos.Where(j => j.NumeroCamisa == a.Numero).ToList();
                        var exatos = candidatos.Where(j =>
                            NomeJogadorHelper.Normalizar(j.NomeExibicao) == NomeJogadorHelper.Normalizar(a.Nome)).ToList();
                        candidatos = mesmaCamisa.Count > 0 ? mesmaCamisa : exatos.Count > 0 ? exatos : candidatos;
                        if (candidatos.Count > 1 && MesmaJogadoraDuplicada(candidatos, a.Numero))
                            candidatos = new() { candidatos
                                .OrderByDescending(j => !string.IsNullOrWhiteSpace(j.Posicao))
                                .ThenByDescending(j => j.NumeroCamisa != null)
                                .ThenBy(j => j.Id).First() };
                    }
                    if (candidatos.Count != 1) continue;

                    // Outra atleta da súmula também casaria com esta jogadora? Então é
                    // ambíguo (dois "Ana" na súmula e uma "Ana" no cadastro).
                    var j = candidatos[0];
                    if (sumula.Count(o => !resultado.ContainsKey(o.Numero) && o.Numero != a.Numero && criterio(j, o)) > 0 &&
                        j.NumeroCamisa != a.Numero)
                        continue;

                    resultado[a.Numero] = j;
                    usados.Add(j.Id);
                    // A cópia duplicada da mesma jogadora não pode casar com outra atleta.
                    foreach (var d in elenco.Where(d => Normal(d.Nome) == Normal(j.Nome) &&
                                                        (d.NumeroCamisa == null || j.NumeroCamisa == null ||
                                                         d.NumeroCamisa == j.NumeroCamisa)))
                        usados.Add(d.Id);
                }
            }

            return resultado;
        }

        private static string[] Palavras(string nome) =>
            NomeJogadorHelper.Normalizar(nome).Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.TrimEnd('.')).Where(p => p.Length > 0).ToArray();

        internal static bool PalavrasContidas(string cadastro, string sumula)
        {
            var c = Palavras(cadastro);
            var s = Palavras(sumula);
            if (c.Length < 2 || s.Length == 0) return false;
            if (!s.Contains(c[^1]) || c[^1].Length < 3) return false;

            // "Gabi" ~ "Gabriela": apelido que encurta o nome tem as três primeiras letras
            // dele. É frouxo de propósito — a última palavra do cadastro, inteira, é que
            // segura o casamento.
            // O primeiro nome vale também pelas duas primeiras letras do primeiro nome da
            // súmula ("Je" ~ "Jessica", "Fe" ~ "Fernanda").
            return c.Select((p, i) => (p, i)).All(x =>
                (x.i == 0 && x.p.Length == 2 && s[0].StartsWith(x.p, StringComparison.Ordinal)) ||
                s.Any(q => q == x.p || (x.p.Length == 1 && q[0] == x.p[0]) ||
                           (x.p.Length >= 3 && q.Length >= 3 && q[..3] == x.p[..3])));
        }

        private static string Normal(string nome) => NomeJogadorHelper.Normalizar(nome);

        // A súmula corta o nome em 33 caracteres ("Eduarda Aparecida da Silva dos Sa"):
        // a última palavra, pela metade, não serve para comparar.
        internal static string SemPalavraCortada(string nome)
        {
            if (nome.Length < 33) return nome;
            var i = nome.TrimEnd().LastIndexOf(' ');
            return i > 0 ? nome[..i] : nome;
        }

        internal static bool MesmoSobrenome(string cadastro, string sumula)
        {
            var c = Palavras(cadastro);
            return c.Length >= 2 && c[^1].Length >= 4 && !SobrenomesComuns.Contains(c[^1]) &&
                   Palavras(sumula).Skip(1).Contains(c[^1]);
        }

        // Mesmo nome e a camisa da súmula (ou nenhuma): é a mesma atleta cadastrada
        // duas vezes. Duas "Taina" de camisa 1 não servem para a Tainá de camisa 11 da
        // súmula — aquela é a goleira, e esta é outra jogadora.
        private static bool MesmaJogadoraDuplicada(List<Jogador> candidatos, int numeroNaSumula) =>
            candidatos.Select(j => Normal(j.Nome)).Distinct().Count() == 1 &&
            candidatos.All(j => j.NumeroCamisa == null || j.NumeroCamisa == numeroNaSumula);

        /// <summary>"Tainá Maranhão" ~ "Tainá Jose Lopes", "Isa" ~ "Isabelle Caroline":
        /// as três primeiras letras do primeiro nome. Só vale com a camisa conferindo.</summary>
        internal static bool MesmoComecoDoNome(string cadastro, string sumula)
        {
            var c = Palavras(cadastro);
            var s = Palavras(sumula);
            return c.Length > 0 && s.Length > 0 && c[0].Length >= 3 && s[0].Length >= 3 &&
                   c[0][..3] == s[0][..3];
        }

        internal static bool ApelidoSobrenome(string cadastro, string sumula, int tamanhoMinimo = 4)
        {
            var c = Palavras(cadastro);
            if (c.Length != 1 || c[0].Length < tamanhoMinimo || SobrenomesComuns.Contains(c[0])) return false;
            return Palavras(sumula).Skip(1).Contains(c[0]);
        }

        // ── Súmulas ──────────────────────────────────────────────────────────

        // Súmula lida, por URL. Publicada não muda (retificação sai em outro arquivo);
        // a que ainda não existe volta a ser procurada depois de pouco tempo.
        private sealed record Lida(Sumula? Sumula, bool Existe);

        /// <summary>
        /// Lê as súmulas da pasta em ordem (1.pdf, 2.pdf...) até achar a do jogo. Para
        /// depois de três números seguidos sem súmula: é o fim do que foi publicado.
        /// </summary>
        private async Task<(Sumula? Sumula, bool ForaDoAr)> AcharSumulaAsync(
            string pasta, string dia, string casa, string visitante, CancellationToken ct)
        {
            pasta = pasta.TrimEnd('/') + "/";
            var semSumula = 0;
            var lidas = 0;

            for (var n = 1; n <= 500 && semSumula < 3; n++)
            {
                var lida = await LerSumulaAsync($"{pasta}{n}.pdf", ct);
                if (lida == null) return (null, lidas == 0);   // erro de rede, não 404
                lidas++;

                if (!lida.Existe) { semSumula++; continue; }
                semSumula = 0;

                var s = lida.Sumula;
                if (s != null && s.Data == dia &&
                    ((Mesmo(s.Mandante, casa) && Mesmo(s.Visitante, visitante)) ||
                     (Mesmo(s.Mandante, visitante) && Mesmo(s.Visitante, casa))))
                    return (s, false);
            }

            return (null, false);
        }

        /// <returns>Null quando a FPF não respondeu (rede, 5xx).</returns>
        private async Task<Lida?> LerSumulaAsync(string url, CancellationToken ct)
        {
            var chave = "fpf:sumula:" + url;
            if (_cache.TryGetValue(chave, out Lida? emCache) && emCache != null) return emCache;

            var (status, pdf) = await BaixarAsync(url, ct);
            Lida lida;
            if (status == 404) lida = new Lida(null, false);
            else if (status != 200 || pdf == null) return null;
            else
            {
                Sumula? sumula = null;
                try { sumula = Ler(pdf); }
                catch (Exception ex) { _logger.LogWarning(ex, "[FpfSumula] Não foi possível ler {Url}.", url); }
                lida = new Lida(sumula, true);
            }

            _cache.Set(chave, lida, new MemoryCacheEntryOptions
            {
                Size = 4 * 1024,
                AbsoluteExpirationRelativeToNow = lida.Existe ? TimeSpan.FromHours(12) : TimeSpan.FromMinutes(10),
            });
            return lida;
        }

        private static bool Mesmo(string a, string b) =>
            NomeJogadorHelper.Normalizar(a) == NomeJogadorHelper.Normalizar(b);

        // ── HTTP ─────────────────────────────────────────────────────────────

        private async Task<(int Status, byte[]? Corpo)> BaixarAsync(string url, CancellationToken ct)
        {
            await _porta.WaitAsync(ct);
            try
            {
                var espera = _ultimaChamada + IntervaloMinimo - DateTimeOffset.UtcNow;
                if (espera > TimeSpan.Zero) await Task.Delay(espera, ct);

                using var resp = await _http.GetAsync(url, ct);
                _ultimaChamada = DateTimeOffset.UtcNow;
                if (!resp.IsSuccessStatusCode)
                {
                    if (resp.StatusCode != System.Net.HttpStatusCode.NotFound)
                        _logger.LogWarning("[FpfSumula] {Url} respondeu {Status}.", url, (int)resp.StatusCode);
                    return ((int)resp.StatusCode, null);
                }
                return (200, await resp.Content.ReadAsByteArrayAsync(ct));
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning(ex, "[FpfSumula] Falha em {Url}.", url);
                return (0, null);
            }
            finally
            {
                _porta.Release();
            }
        }
    }
}
