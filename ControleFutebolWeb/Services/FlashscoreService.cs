using System.Text.Json;
using System.Text.RegularExpressions;
using ControleFutebolWeb.Data;
using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using static ControleFutebolWeb.Helpers.FlashscoreFeedParser;

namespace ControleFutebolWeb.Services
{
    public record ResultadoFlashscore(bool Ok, string Mensagem);

    /// <summary>
    /// "Reimportar dados" dos jogos que vieram do Flashscore (LinkDetalhes
    /// "flashscore:{id}"), hoje só o Paulistão Feminino — nem a api-football nem o
    /// FotMob cobrem o torneio (de-para em wwwroot/data/flashscore-paulista-feminino.json).
    ///
    /// Traz placar, lances (gols, gols contra, pênaltis, cartões, disputa de pênaltis)
    /// e as estatísticas de time. Escalação e substituição não: o Flashscore não publica
    /// a escalação desse torneio.
    ///
    /// RISCO: fonte de terceiro sem licença; os feeds são internos do site e exigem o
    /// header x-fsign, que é lido de uma página de partida e muda quando o site publica
    /// versão nova (a assinatura é relida uma vez quando o feed recusa a antiga).
    /// </summary>
    public class FlashscoreService
    {
        public const string PrefixoLink = "flashscore:";

        private const string Site = "https://www.flashscore.com.br/";
        private const string Feeds = "https://401.flashscore.ninja/401/x/feed/";

        // Uma requisição por vez para o host, como no FotMob: o botão é manual, mas o
        // site não é nosso e não há por que bater nele em paralelo.
        private static readonly SemaphoreSlim _porta = new(1, 1);
        private static readonly TimeSpan IntervaloMinimo = TimeSpan.FromMilliseconds(500);
        private static DateTimeOffset _ultimaChamada = DateTimeOffset.MinValue;

        private readonly HttpClient _http;
        private readonly IMemoryCache _cache;
        private readonly ILogger<FlashscoreService> _logger;

        public FlashscoreService(HttpClient http, IMemoryCache cache, ILogger<FlashscoreService> logger)
        {
            _http = http;
            _http.Timeout = TimeSpan.FromSeconds(20);
            _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Safari/537.36");
            _http.DefaultRequestHeaders.TryAddWithoutValidation("Referer", Site);
            _cache = cache;
            _logger = logger;
        }

        /// <summary>Id da partida no Flashscore, a partir de Jogo.LinkDetalhes ("flashscore:OQjAtf65").</summary>
        public static string? IdDaPartida(string? linkDetalhes)
        {
            if (string.IsNullOrWhiteSpace(linkDetalhes) ||
                !linkDetalhes.StartsWith(PrefixoLink, StringComparison.OrdinalIgnoreCase)) return null;

            var id = linkDetalhes[PrefixoLink.Length..].Trim();
            return Regex.IsMatch(id, "^[A-Za-z0-9]{6,12}$") ? id : null;
        }

        public async Task<ResultadoFlashscore> ImportarAsync(
            FutebolContext context, int jogoId, CancellationToken ct = default)
        {
            var jogo = await context.Jogos
                .Include(j => j.TimeCasa)
                .Include(j => j.TimeVisitante)
                .FirstOrDefaultAsync(j => j.Id == jogoId, ct);
            if (jogo == null) return new(false, "Jogo não encontrado.");

            var idPartida = IdDaPartida(jogo.LinkDetalhes);
            if (idPartida == null)
                return new(false, "Este jogo não tem link do Flashscore (LinkDetalhes deve ser flashscore:ID).");

            var resumo = LerResumo(await FeedAsync($"dc_1_{idPartida}", idPartida, ct));
            if (resumo == null)
                return new(false, "O Flashscore não respondeu com os dados desta partida.");

            if (resumo.Situacao == SituacaoPartida.Agendada)
                return new(true, "O Flashscore ainda não tem dados desta partida: ela não começou.");

            var partes = new List<string>();

            // ── Placar ──
            // Só com a partida encerrada, como a FIFA: é PlacarCasa preenchido que o
            // resto do sistema lê como "jogo realizado", e gravar o parcial faria o jogo
            // em andamento contar na classificação.
            if (resumo.Situacao == SituacaoPartida.Encerrada &&
                resumo.PlacarCasa is int pc && resumo.PlacarVisitante is int pv)
            {
                jogo.PlacarCasa = pc;
                jogo.PlacarVisitante = pv;
                jogo.PenaltisCasa = resumo.PenaltisCasa;
                jogo.PenaltisVisitante = resumo.PenaltisVisitante;
                jogo.Status = "Finalizado";
                jogo.Atualizado = 1;
                partes.Add(resumo.PenaltisCasa != null
                    ? $"Placar {pc}×{pv} ({resumo.PenaltisCasa}×{resumo.PenaltisVisitante} nos pênaltis)."
                    : $"Placar {pc}×{pv}.");
            }
            else if (resumo.Situacao == SituacaoPartida.EmAndamento)
            {
                partes.Add("Partida em andamento: o placar só é gravado no fim.");
            }

            // ── Lances ──
            var lances = LerLances(await FeedAsync($"df_sui_1_{idPartida}", idPartida, ct));
            partes.Add(await GravarLancesAsync(context, jogo, lances, ct));

            // ── Estatísticas de time ──
            partes.Add(GravarEstatisticas(jogo, await FeedAsync($"df_st_1_{idPartida}", idPartida, ct)));

            await context.SaveChangesAsync(ct);

            return new(true, "Flashscore: " + string.Join(" ", partes.Where(p => p.Length > 0)));
        }

        // ── Lances ───────────────────────────────────────────────────────────

        private async Task<string> GravarLancesAsync(
            FutebolContext context, Jogo jogo, List<Lance> lances, CancellationToken ct)
        {
            var elencos = new Dictionary<bool, List<Jogador>>
            {
                [true] = await EspnEscalacaoService.ElencoAsync(context, jogo.TimeCasaId, ct),
                [false] = await EspnEscalacaoService.ElencoAsync(context, jogo.TimeVisitanteId, ct),
            };

            var naoResolvidos = new List<string>();

            // Quem é do Flashscore: as jogadoras cadastradas a partir de lá guardam o id
            // em Observacoes ("Importada do Flashscore (id xpCVpM6M)"); as demais casam
            // pelo nome, como na FIFA — primeiro o da súmula, depois o do link do perfil,
            // que é o nome completo quando a súmula traz só o primeiro ("Soledad" ×
            // "S. Jaimes" no cadastro da api-football). Ninguém é criado aqui — o lance
            // traz só o nome abreviado ("Lodi A."), e cadastrar a partir dele duplicaria
            // jogadora.
            Jogador? Resolver(Lance lance, bool ehCasa)
            {
                var elenco = elencos[ehCasa];
                var achado = lance.IdJogador == null ? null
                    : elenco.FirstOrDefault(j => j.Observacoes != null &&
                        j.Observacoes.Contains($"(id {lance.IdJogador})", StringComparison.Ordinal));
                achado ??= EspnEscalacaoService.Casar(elenco, lance.Nome, null)?.Jogador;
                if (achado == null && lance.NomeDoPerfil != null)
                    achado = EspnEscalacaoService.Casar(elenco, lance.NomeDoPerfil, null)?.Jogador;

                if (achado == null) naoResolvidos.Add(lance.Nome);
                return achado;
            }

            var gols = new List<Gol>();
            var cartoes = new List<Cartao>();
            var perdidos = new List<PenaltiPerdido>();
            var disputa = new List<PenaltiDisputa>();

            foreach (var lance in lances)
            {
                if (lance.DisputaPenaltis)
                {
                    if (lance.Tipo is not (TipoLance.GolPenalti or TipoLance.PenaltiPerdido)) continue;

                    var cobradora = Resolver(lance, lance.LadoCasa);
                    if (cobradora == null) continue;

                    disputa.Add(new PenaltiDisputa
                    {
                        JogoId = jogo.Id, JogadorId = cobradora.Id, IsTimeCasa = lance.LadoCasa,
                        Convertido = lance.Tipo == TipoLance.GolPenalti,
                        Ordem = disputa.Count + 1,
                    });
                    continue;
                }

                switch (lance.Tipo)
                {
                    case TipoLance.Gol:
                    case TipoLance.GolPenalti:
                    {
                        var autora = Resolver(lance, lance.LadoCasa);
                        if (autora != null)
                            gols.Add(new Gol { JogoId = jogo.Id, JogadorId = autora.Id, Minuto = lance.Minuto });
                        break;
                    }
                    case TipoLance.GolContra:
                    {
                        // O Flashscore põe o gol contra no lado BENEFICIADO; a autora é
                        // do outro time, e é dele que ela sai no nosso modelo (Contra).
                        var autora = Resolver(lance, !lance.LadoCasa);
                        if (autora != null)
                            gols.Add(new Gol { JogoId = jogo.Id, JogadorId = autora.Id, Minuto = lance.Minuto, Contra = true });
                        break;
                    }
                    case TipoLance.PenaltiPerdido:
                    {
                        var cobradora = Resolver(lance, lance.LadoCasa);
                        if (cobradora != null)
                            perdidos.Add(new PenaltiPerdido
                            {
                                JogoId = jogo.Id, JogadorId = cobradora.Id,
                                Minuto = lance.Minuto, IsTimeCasa = lance.LadoCasa,
                            });
                        break;
                    }
                    case TipoLance.CartaoAmarelo:
                    case TipoLance.CartaoVermelho:
                    {
                        var punida = Resolver(lance, lance.LadoCasa);
                        if (punida != null)
                            cartoes.Add(new Cartao
                            {
                                JogoId = jogo.Id, JogadorId = punida.Id, Minuto = lance.Minuto,
                                Tipo = lance.Tipo == TipoLance.CartaoVermelho ? "Vermelho" : "Amarelo",
                            });
                        break;
                    }
                }
            }

            if (lances.Count == 0)
                return "O Flashscore não publicou lances desta partida.";

            // Troca completa, como na FIFA e na api-football: misturar com o que existia
            // duplicaria gol. Assistência e substituição não são tocadas — o Flashscore
            // não publica nenhuma das duas neste torneio, e o que houver foi digitado.
            context.Gols.RemoveRange(await context.Gols.Where(g => g.JogoId == jogo.Id).ToListAsync(ct));
            context.Cartoes.RemoveRange(await context.Cartoes.Where(c => c.JogoId == jogo.Id).ToListAsync(ct));
            context.PenaltisPerdidos.RemoveRange(await context.PenaltisPerdidos.Where(p => p.JogoId == jogo.Id).ToListAsync(ct));
            context.PenaltisDisputa.RemoveRange(await context.PenaltisDisputa.Where(p => p.JogoId == jogo.Id).ToListAsync(ct));

            context.Gols.AddRange(gols);
            context.Cartoes.AddRange(cartoes);
            context.PenaltisPerdidos.AddRange(perdidos);
            context.PenaltisDisputa.AddRange(disputa);

            var partes = new List<string> { $"{gols.Count} gol(s)" };
            if (cartoes.Count > 0) partes.Add($"{cartoes.Count} cartão(ões)");
            if (perdidos.Count > 0) partes.Add($"{perdidos.Count} pênalti(s) perdido(s)");
            if (disputa.Count > 0) partes.Add($"{disputa.Count} cobrança(s) na disputa de pênaltis");

            var msg = $"Lances: {string.Join(", ", partes)}.";
            if (naoResolvidos.Count > 0)
            {
                var nomes = naoResolvidos.Distinct().ToList();
                // Nome abreviado do Flashscore já termina em ponto ("Benitez Cabrera D. E.").
                msg += $" Sem correspondência no elenco (ficaram de fora): {string.Join(", ", nomes).TrimEnd('.')}.";
                _logger.LogInformation("[Flashscore] Jogo {Id}: nome(s) sem correspondência no elenco: {Nomes}",
                    jogo.Id, string.Join(", ", nomes));
            }

            return msg;
        }

        // ── Estatísticas ─────────────────────────────────────────────────────

        private static string GravarEstatisticas(Jogo jogo, string? feed)
        {
            var (casa, visitante) = LerEstatisticas(feed);
            if (casa.Count == 0 && visitante.Count == 0)
                return "O Flashscore não publicou estatísticas desta partida.";

            // EstatisticasJson é indexado pelo IdApi da api-football — é por ele que a
            // tela sabe de quem é cada coluna. Times sem IdApi (Taubaté W, Mirassol W)
            // ficam sem estatística de time, como as seleções da FIFA.
            if (jogo.TimeCasa is not { IdApi: > 0 } || jogo.TimeVisitante is not { IdApi: > 0 })
                return "Estatísticas não gravadas: um dos times está sem IdApi da api-football.";

            jogo.EstatisticasJson = JsonSerializer.Serialize(new[]
            {
                new { TimeId = jogo.TimeCasa.IdApi,      Stats = casa },
                new { TimeId = jogo.TimeVisitante.IdApi, Stats = visitante },
            });

            return $"Estatísticas: {casa.Count} indicador(es) por time.";
        }

        // ── HTTP ─────────────────────────────────────────────────────────────

        private const string ChaveAssinatura = "flashscore:fsign";

        /// <summary>
        /// Baixa um feed. Resposta vazia ou de erro com a assinatura em cache é tratada
        /// como assinatura vencida: relê da página da partida e tenta uma vez mais.
        /// </summary>
        private async Task<string?> FeedAsync(string nome, string idPartida, CancellationToken ct)
        {
            for (var tentativa = 0; tentativa < 2; tentativa++)
            {
                var assinatura = await AssinaturaAsync(idPartida, renovar: tentativa > 0, ct);
                if (assinatura == null) return null;

                using var req = new HttpRequestMessage(HttpMethod.Get, Feeds + nome);
                req.Headers.TryAddWithoutValidation("x-fsign", assinatura);

                var (ok, corpo) = await EnviarAsync(req, ct);
                if (ok && corpo != null && corpo.Contains('÷')) return corpo;

                _logger.LogWarning("[Flashscore] Feed {Feed} sem dados (tentativa {N}).", nome, tentativa + 1);
            }

            return null;
        }

        private async Task<string?> AssinaturaAsync(string idPartida, bool renovar, CancellationToken ct)
        {
            if (!renovar && _cache.TryGetValue(ChaveAssinatura, out string? emCache) && emCache != null)
                return emCache;

            using var req = new HttpRequestMessage(HttpMethod.Get, $"{Site}jogo/futebol/{idPartida}/");
            var (_, html) = await EnviarAsync(req, ct);
            var assinatura = LerAssinatura(html);

            if (assinatura == null)
            {
                _logger.LogWarning("[Flashscore] feed_sign não encontrado na página da partida {Id}.", idPartida);
                return null;
            }

            _cache.Set(ChaveAssinatura, assinatura, new MemoryCacheEntryOptions
            {
                Size = 64,
                AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(6),
            });
            return assinatura;
        }

        private async Task<(bool Ok, string? Corpo)> EnviarAsync(HttpRequestMessage req, CancellationToken ct)
        {
            await _porta.WaitAsync(ct);
            try
            {
                var espera = _ultimaChamada + IntervaloMinimo - DateTimeOffset.UtcNow;
                if (espera > TimeSpan.Zero) await Task.Delay(espera, ct);

                using var resp = await _http.SendAsync(req, ct);
                _ultimaChamada = DateTimeOffset.UtcNow;
                return (resp.IsSuccessStatusCode, await resp.Content.ReadAsStringAsync(ct));
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning(ex, "[Flashscore] Falha em {Url}.", req.RequestUri);
                return (false, null);
            }
            finally
            {
                _porta.Release();
            }
        }
    }
}
