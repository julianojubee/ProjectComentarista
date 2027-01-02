using ControleFutebolWeb.Data;
using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Models;
using Microsoft.EntityFrameworkCore;
using static ControleFutebolWeb.Helpers.DiretorEsportivoHelper;

namespace ControleFutebolWeb.Services
{
    /// <summary>
    /// Diagnóstico do elenco de um clube e reforços que cabem no orçamento. As regras são de
    /// <see cref="DiretorEsportivoHelper"/>; aqui ficam as consultas.
    /// </summary>
    public class DiretorEsportivoService
    {
        /// <summary>Posições analisadas quando o usuário não escolhe.</summary>
        public const int PosicoesPadrao = 3;

        // Formação do time: a mais usada nos últimos jogos, não a do cadastro, que quase nunca é mexida.
        private const int JogosDaFormacao = 20;

        private readonly FutebolContext _context;
        private readonly NotaFuncaoService _notas;

        public DiretorEsportivoService(FutebolContext context, NotaFuncaoService notas)
        {
            _context = context;
            _notas = notas;
        }

        /// <param name="Orcamento">Em euros, como o valor de mercado.</param>
        /// <param name="Formacao">"4-3-3"...; null = a mais usada pelo time.</param>
        /// <param name="Funcoes">Posições a reforçar (GOL, ZAG...); null = as mais fracas.</param>
        public sealed record Pedido(
            int TimeId, long Orcamento, string? Formacao = null, int? IdadeMax = null,
            PrioridadeReforco Prioridade = PrioridadeReforco.Equilibrado, IReadOnlyCollection<string>? Funcoes = null);

        /// <param name="Funcao">Null = a posição no cadastro é genérica.</param>
        public sealed record SemNota(string Nome, string? Funcao);

        /// <param name="Posicoes">Da mais fraca para a mais forte.</param>
        /// <param name="SemAvaliacao">Jogadores do elenco sem nota: poucos minutos no período ou posição genérica.</param>
        /// <param name="Contratos">Jogadores avaliados do elenco com contrato (ou empréstimo) até 6 meses do fim ou já vencido.</param>
        /// <param name="LigasAjustadas">A força da liga entrou nas notas (ver NotaFuncaoService.Resultado).</param>
        public sealed record Analise(
            int TimeId, string Time, string Formacao, IReadOnlyList<Posicao> Posicoes, IReadOnlyList<Busca> Buscas,
            IReadOnlyList<SemNota> SemAvaliacao, IReadOnlyList<Avaliado> Contratos, bool LigasAjustadas);

        /// <returns>Null se o clube não existe (seleção não contrata).</returns>
        /// <exception cref="ArgumentException">Orçamento, formação ou função inválidos.</exception>
        public async Task<Analise?> AnalisarAsync(Pedido pedido, CancellationToken ct = default)
        {
            if (pedido.Orcamento <= 0) throw new ArgumentException("Informe um orçamento maior que zero.");
            if (pedido.Formacao != null && Vagas(pedido.Formacao) == null)
                throw new ArgumentException($"Formação desconhecida: {pedido.Formacao}.");

            var time = await _context.Times.AsNoTracking().Where(t => t.Id == pedido.TimeId && !t.EhSelecao)
                .Select(t => new { t.Id, t.Nome }).FirstOrDefaultAsync(ct);
            if (time == null) return null;

            var formacao = pedido.Formacao?.Trim() ?? await FormacaoMaisUsadaAsync(time.Id, ct);
            var vagas = Vagas(formacao)!;
            if (pedido.Funcoes?.FirstOrDefault(f => !vagas.ContainsKey(f)) is { } fora)
                throw new ArgumentException($"A formação {formacao} não usa a posição {fora}.");

            var resultado = await _notas.CalcularAsync(ct: ct);
            var ids = resultado.Notas.Keys.ToList();
            var avaliados = (await _context.Jogadores.AsNoTracking().Where(j => ids.Contains(j.Id))
                    .Select(j => new { Jogador = j, Time = j.Time.Nome }).ToListAsync(ct))
                .Select(x =>
                {
                    var (j, n) = (x.Jogador, resultado.Notas[x.Jogador.Id]);
                    return new Avaliado(j.Id, j.Nome, j.TimeId, x.Time, j.Idade > 0 ? j.Idade : null, n.Funcao, n.Minutos,
                        n.Nota, j.ValorMercado, j.ContratoAte, !string.IsNullOrWhiteSpace(j.EmprestadoPor), PosicaoDetalhadaHelper.Lado(j));
                }).ToList();

            var elenco = avaliados.Where(j => j.TimeId == time.Id).ToList();
            var posicoes = Diagnosticar(elenco, vagas);
            var hoje = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow,
                TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")));

            var alvos = pedido.Funcoes is { Count: > 0 } pedidas
                ? posicoes.Where(p => pedidas.Contains(p.Funcao))
                : posicoes.Where(p => p.Nivel != null).Take(PosicoesPadrao);

            var semNota = (await _context.Jogadores.AsNoTracking()
                .Where(j => j.TimeId == time.Id && !j.Falecido && !j.Aposentado && !ids.Contains(j.Id))
                .OrderBy(j => j.Nome)
                .Select(j => new Jogador { Nome = j.Nome, Posicao = j.Posicao, PosicaoDetalhada = j.PosicaoDetalhada }).ToListAsync(ct))
                .Select(j => new SemNota(j.Nome, PosicaoDetalhadaHelper.Funcao(j))).ToList();

            return new Analise(time.Id, time.Nome, formacao, posicoes,
                alvos.Select(p => Buscar(p, avaliados, time.Id, pedido.Orcamento, hoje, pedido.IdadeMax, pedido.Prioridade)).ToList(),
                semNota,
                elenco.Where(j => j.ContratoAte is { } fim && ContratoJogadorHelper.Situacao(fim, hoje) != SituacaoContrato.Normal)
                    .OrderBy(j => j.ContratoAte).ToList(),
                resultado.ForcaLigas != null);
        }

        private async Task<string> FormacaoMaisUsadaAsync(int timeId, CancellationToken ct)
        {
            var jogos = await _context.Jogos.AsNoTracking()
                .Where(j => (j.TimeCasaId == timeId && j.FormacaoCasaId != null || j.TimeVisitanteId == timeId && j.FormacaoVisitanteId != null)
                         && j.PlacarCasa != null && j.Data != null)
                .OrderByDescending(j => j.Data).Take(JogosDaFormacao)
                .Select(j => j.TimeCasaId == timeId ? j.FormacaoCasaId : j.FormacaoVisitanteId).ToListAsync(ct);
            var nomes = await _context.Formacoes.AsNoTracking().ToDictionaryAsync(f => f.Id, f => f.Nome.Trim(), ct);

            return jogos.Select(id => nomes.GetValueOrDefault(id!.Value)).Where(n => Vagas(n) != null)
                .GroupBy(n => n!).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => g.Key).FirstOrDefault() ?? FormacaoPadrao;
        }
    }
}
