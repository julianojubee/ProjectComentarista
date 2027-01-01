using ControleFutebolWeb.Data;
using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Models;
using Microsoft.EntityFrameworkCore;
using System.Globalization;

namespace ControleFutebolWeb.Services
{
    /// <summary>
    /// Carrega o grupo de comparação da aba Similares do Scout e devolve o JSON da
    /// tela. A conta em si é de <see cref="SimilaridadeJogadorHelper"/>; aqui fica só
    /// o recorte (temporada, competição, função, minutos) e a formatação.
    ///
    /// EstatisticaJogador é global, então o resultado não depende do usuário — a nota
    /// fica de fora de propósito: ela muda com os critérios de cada um e o "parecido"
    /// tem que ser o mesmo para todo mundo.
    /// </summary>
    public class SimilaridadeJogadorService
    {
        private readonly FutebolContext _context;

        public SimilaridadeJogadorService(FutebolContext context)
        {
            _context = context;
        }

        /// <summary>Minutos mínimos para alguém entrar no grupo de comparação (5 jogos).</summary>
        public const int MinMinutosPadrao = 450;

        /// <summary>
        /// Filtros que só recortam quem aparece no resultado (nunca o grupo de
        /// referência dos percentis). Contrato e valor vêm do Transfermarkt
        /// (Jogador.ContratoAte / ValorMercado): com o filtro ligado, quem não tem o
        /// dado fica de fora, porque "não sei" não é "contrato no fim" nem "barato".
        /// </summary>
        /// <param name="Foco">Grupo de métricas com peso maior (ver SimilaridadeJogadorHelper.Focos).</param>
        /// <param name="ContratoAte">Só quem tem contrato (ou empréstimo) terminando até esta data.</param>
        /// <param name="ValorMax">Valor de mercado máximo, em euros.</param>
        /// <param name="SemEmprestados">Esconde quem está emprestado (o clube atual não é o dono).</param>
        public sealed record Filtros(
            int? IdadeMax = null, string? Foco = null, DateOnly? ContratoAte = null,
            long? ValorMax = null, bool SemEmprestados = false);

        /// <summary>O jogador passa nos filtros de candidato (idade, contrato, valor, empréstimo)?</summary>
        public static bool PassaFiltros(Jogador j, Filtros f)
        {
            if (f.IdadeMax is > 0 && !(j.Idade > 0 && j.Idade <= f.IdadeMax)) return false;
            if (f.ContratoAte is { } ate && !(j.ContratoAte is { } fim && fim <= ate)) return false;
            if (f.ValorMax is > 0 && !(j.ValorMercado is { } v && v <= f.ValorMax)) return false;
            if (f.SemEmprestados && !string.IsNullOrWhiteSpace(j.EmprestadoPor)) return false;
            return true;
        }

        /// <summary>
        /// Cadastros e linhas de estatística do grupo de comparação: quem é da função e
        /// tem o piso de minutos no recorte, mais o alvo.
        /// </summary>
        private async Task<(Dictionary<int, Jogador> Cadastros, Dictionary<int, List<EstatisticaJogador>> Linhas)> CarregarGrupoAsync(
            IQueryable<EstatisticaJogador> query, string funcao, int piso, int alvoId, CancellationToken ct)
        {
            // Corte de minutos no banco: quem não chega ao piso nem é carregado. O
            // alvo entra de qualquer jeito — o aviso de amostra curta é dele.
            var elegiveis = await query
                .GroupBy(e => e.JogadorId)
                .Where(g => g.Sum(e => e.Minutos!.Value) >= piso || g.Key == alvoId)
                .Select(g => g.Key)
                .ToListAsync(ct);

            var cadastros = await _context.Jogadores.AsNoTracking()
                .Include(j => j.Time)
                .Where(j => elegiveis.Contains(j.Id) && (!j.Falecido || j.Id == alvoId))
                .ToDictionaryAsync(j => j.Id, ct);

            // Mesmo grupo de função do alvo ("Lateral Direito/Zagueiro" serve para LAT
            // e para ZAG). Idade só filtra candidatos, nunca o alvo.
            var grupo = cadastros.Values
                .Where(j => j.Id == alvoId || PerfilJogadorService.RolesJogador(j.Posicao).Contains(funcao))
                .Select(j => j.Id)
                .ToHashSet();

            var linhas = await query.Where(e => grupo.Contains(e.JogadorId)).ToListAsync(ct);
            return (cadastros, linhas.GroupBy(e => e.JogadorId).ToDictionary(g => g.Key, g => g.ToList()));
        }

        /// <summary>
        /// Percentis da aba Comparar: cada jogador contra os da mesma função dele, na
        /// competição em que mais jogou ou em todas as da base.
        /// </summary>
        /// <param name="selecoes">Jogador e temporada (null = todas); o mesmo jogador pode vir em duas temporadas.</param>
        public async Task<object?> PercentisComparacaoAsync(
            IReadOnlyList<(int Id, int? Temporada)> selecoes, bool todasCompeticoes, CancellationToken ct = default)
        {
            var ptBr = CultureInfo.GetCultureInfo("pt-BR");
            var ids = selecoes.Select(x => x.Id).Distinct().ToList();
            var alvos = await _context.Jogadores.AsNoTracking()
                .Where(j => ids.Contains(j.Id)).ToDictionaryAsync(j => j.Id, ct);
            if (alvos.Count != ids.Count) return null;

            var jogadores = new List<object>();
            var usadas = new List<SimilaridadeJogadorHelper.Metrica>();
            foreach (var (id, temporada) in selecoes)
            {
                var funcao = PerfilJogadorService.RolesJogador(alvos[id].Posicao)[0];
                var metricas = SimilaridadeJogadorHelper.MetricasDaFuncao(funcao);
                var query = _context.EstatisticasJogador.AsNoTracking()
                    .Where(e => e.Minutos > 0 && (temporada == null || e.Jogo.Temporada == temporada));

                string? competicao = null;
                if (!todasCompeticoes)
                {
                    var principal = await query.Where(e => e.JogadorId == id)
                        .GroupBy(e => new { e.Jogo.CompeticaoId, e.Jogo.Competicao!.Nome })
                        .Select(g => new { g.Key.CompeticaoId, g.Key.Nome, Minutos = g.Sum(e => e.Minutos!.Value) })
                        .OrderByDescending(g => g.Minutos).ThenBy(g => g.CompeticaoId)
                        .FirstOrDefaultAsync(ct);
                    if (principal != null)
                    {
                        competicao = principal.Nome;
                        query = query.Where(e => e.Jogo.CompeticaoId == principal.CompeticaoId);
                    }
                }

                var (_, porJogador) = await CarregarGrupoAsync(query, funcao, MinMinutosPadrao, id, ct);
                var perfis = porJogador.ToDictionary(
                    kv => kv.Key, kv => SimilaridadeJogadorHelper.Perfil(kv.Value, metricas));
                var posicoes = SimilaridadeJogadorHelper.Posicionar(id, perfis, metricas);
                var minutos = porJogador.TryGetValue(id, out var linhas) ? linhas.Sum(e => e.Minutos!.Value) : 0;

                usadas.AddRange(metricas.Where(m => posicoes.ContainsKey(m.Id) && usadas.All(u => u.Id != m.Id)));

                string? aviso = null;
                if (minutos == 0) aviso = "sem estatística importada no recorte";
                else if (posicoes.Count == 0) aviso = $"só {minutos} minutos no recorte, pouco para calcular";
                else if (posicoes.Values.All(p => p.Percentil == null))
                    aviso = $"grupo com menos de {SimilaridadeJogadorHelper.MinGrupoPercentil} jogadores, sem percentil";
                else if (minutos < MinMinutosPadrao) aviso = $"amostra curta, {minutos} minutos";

                jogadores.Add(new
                {
                    id,
                    nome = alvos[id].Nome,
                    temporada,
                    funcao = PerfilJogadorService.RoleInfo(funcao).Nome,
                    competicao,
                    grupo = perfis.Count(p => p.Key != id),
                    minutos,
                    aviso,
                    metricas = posicoes.ToDictionary(p => p.Key, p => new
                    {
                        valor = metricas.First(m => m.Id == p.Key).EhTaxa
                            ? p.Value.Valor.ToString("0", ptBr) + "%" : p.Value.Valor.ToString("0.00", ptBr),
                        percentil = p.Value.Percentil is { } v ? (int?)Math.Round(v) : null,
                    }),
                });
            }

            return new
            {
                minMinutos = MinMinutosPadrao,
                eixosRadar = SimilaridadeJogadorHelper.EixosRadar(
                    ids.Select(id => PerfilJogadorService.RolesJogador(alvos[id].Posicao)).ToList()),
                metricas = usadas.Select(m => new { id = m.Id, rotulo = m.Rotulo, menosEhMelhor = m.MenosEhMelhor }).ToList(),
                jogadores,
            };
        }

        /// <param name="temporada">Null = a temporada mais recente do jogador; 0 = todas.</param>
        public async Task<object?> SimilaresAsync(
            int jogadorId, int? temporada, int? competicaoId, int? minMinutos, Filtros filtros,
            Func<string, string?> imagemUrl, CancellationToken ct = default)
        {
            var alvo = await _context.Jogadores.AsNoTracking()
                .Include(j => j.Time)
                .FirstOrDefaultAsync(j => j.Id == jogadorId, ct);
            if (alvo == null) return null;

            if (temporada == null)
                temporada = await _context.EstatisticasJogador
                    .Where(e => e.JogadorId == jogadorId && e.Minutos > 0)
                    .MaxAsync(e => (int?)e.Jogo.Temporada, ct);
            var todas = temporada is null or 0;

            var funcao = PerfilJogadorService.RolesJogador(alvo.Posicao)[0];
            var metricas = SimilaridadeJogadorHelper.MetricasDaFuncao(funcao);
            var piso = Math.Max(SimilaridadeJogadorHelper.MinMinutosMetrica, minMinutos ?? MinMinutosPadrao);

            var query = _context.EstatisticasJogador.AsNoTracking().Where(e => e.Minutos > 0);
            if (!todas) query = query.Where(e => e.Jogo.Temporada == temporada);
            if (competicaoId is > 0) query = query.Where(e => e.Jogo.CompeticaoId == competicaoId);

            var (cadastros, porJogador) = await CarregarGrupoAsync(query, funcao, piso, jogadorId, ct);

            var perfis = porJogador.ToDictionary(
                kv => kv.Key, kv => SimilaridadeJogadorHelper.Perfil(kv.Value, metricas));
            var percentis = SimilaridadeJogadorHelper.Percentis(perfis, metricas);

            // Filtros de candidato depois dos percentis: o grupo de referência não muda
            // conforme quem o usuário quer ver no resultado.
            var candidatos = percentis
                .Where(kv => kv.Key == jogadorId || PassaFiltros(cadastros[kv.Key], filtros))
                .ToDictionary(kv => kv.Key, kv => kv.Value);
            var pesos = SimilaridadeJogadorHelper.Pesos(filtros.Foco, metricas);
            var similares = SimilaridadeJogadorHelper.Ranquear(jogadorId, candidatos, pesos: pesos);

            var ptBr = CultureInfo.GetCultureInfo("pt-BR");
            var rotulos = metricas.ToDictionary(m => m.Id, m => m.Rotulo);
            var minutosAlvo = porJogador.TryGetValue(jogadorId, out var la) ? la.Sum(e => e.Minutos!.Value) : 0;
            var perfilAlvo = perfis.GetValueOrDefault(jogadorId) ?? new();
            var percAlvo = percentis.GetValueOrDefault(jogadorId) ?? new();

            string Valor(SimilaridadeJogadorHelper.Metrica m, double v) =>
                m.EhTaxa ? v.ToString("0", ptBr) + "%" : v.ToString("0.00", ptBr);

            object Cabecalho(Jogador j, int minutos) => new
            {
                id = j.Id,
                nome = j.Nome,
                foto = string.IsNullOrEmpty(j.FotoUrl) ? null : imagemUrl(j.FotoUrl),
                posicao = j.Posicao,
                sigla = PosicaoJogadorHelper.Sigla(j.Posicao),
                idade = j.Idade > 0 ? j.Idade : (int?)null,
                clube = j.Time?.Nome,
                escudo = string.IsNullOrEmpty(j.Time?.EscudoUrl) ? null : imagemUrl(j.Time.EscudoUrl),
                minutos,
                contratoAte = j.ContratoAte?.ToString("dd/MM/yyyy", ptBr),
                emprestadoPor = string.IsNullOrWhiteSpace(j.EmprestadoPor) ? null : j.EmprestadoPor,
                valor = j.ValorMercado is long v ? ValorEuros.Formatar(v) : null,
            };

            string? aviso = null;
            if (perfilAlvo.Count == 0)
                aviso = minutosAlvo == 0
                    ? "O jogador não tem estatística importada nesse recorte."
                    : $"Só {minutosAlvo} minutos com estatística nesse recorte — pouco para montar o perfil.";
            else if (minutosAlvo < piso)
                aviso = $"Amostra curta: {minutosAlvo} minutos. O perfil pode mudar bastante com mais jogos.";
            else if (similares.Count == 0)
                aviso = filtros.ContratoAte != null || filtros.ValorMax is > 0 || filtros.SemEmprestados || filtros.IdadeMax is > 0
                    ? "Ninguém do grupo passa nos filtros de idade, contrato ou valor. Contrato e valor só existem para quem foi atualizado pelo Transfermarkt."
                    : "Ninguém no grupo divide métricas suficientes com o jogador. Tente outra temporada ou tire o filtro de competição.";

            return new
            {
                alvo = Cabecalho(alvo, minutosAlvo),
                funcao = PerfilJogadorService.RoleInfo(funcao).Nome,
                temporada = todas ? null : temporada,
                grupo = percentis.Count - (percentis.ContainsKey(jogadorId) ? 1 : 0),
                minMinutos = piso,
                foco = pesos == null ? null
                    : SimilaridadeJogadorHelper.Focos.First(f => f.Id == filtros.Foco).Rotulo,
                aviso,
                metricas = metricas
                    .Where(m => perfilAlvo.ContainsKey(m.Id))
                    .Select(m => new
                    {
                        id = m.Id,
                        rotulo = m.Rotulo,
                        valor = Valor(m, perfilAlvo[m.Id]),
                        percentil = (int)Math.Round(percAlvo[m.Id]),
                    }).ToList(),
                similares = similares.Select(s =>
                {
                    var j = cadastros[s.JogadorId];
                    var perfil = perfis[s.JogadorId];
                    return new
                    {
                        jogador = Cabecalho(j, porJogador[s.JogadorId].Sum(e => e.Minutos!.Value)),
                        similaridade = s.Similaridade,
                        similaridadeFmt = s.Similaridade.ToString("0", ptBr) + "%",
                        comparadas = s.Diferencas.Count,
                        parecidos = s.Diferencas.Take(3).Select(d => rotulos[d.Id]).ToList(),
                        // Só diferença que separa de verdade (20 pontos de percentil);
                        // abaixo disso "mais desarmes" seria ruído da amostra.
                        diferencas = s.Diferencas.AsEnumerable().Reverse()
                            .Where(d => Math.Abs(d.Delta) >= 20)
                            .Take(2)
                            .Select(d => new { rotulo = rotulos[d.Id], mais = d.Delta > 0 })
                            .ToList(),
                        percentis = s.Diferencas.ToDictionary(d => d.Id, d => (int)Math.Round(percAlvo[d.Id] + d.Delta)),
                        valores = metricas.Where(m => perfil.ContainsKey(m.Id))
                            .ToDictionary(m => m.Id, m => Valor(m, perfil[m.Id])),
                    };
                }).ToList(),
            };
        }
    }
}
