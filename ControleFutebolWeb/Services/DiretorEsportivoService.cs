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

        /// <param name="Orcamento">Em euros, como o valor de mercado. Total para todas as compras, sem contar as vendas.</param>
        /// <param name="Formacao">"4-3-3"...; null = a mais usada pelo time.</param>
        /// <param name="Funcoes">Posições a reforçar (GOL, ZAG...); null = as mais fracas e as que perderem titular nas vendas.</param>
        /// <param name="Vendas">Jogadores do elenco a vender pelo valor de mercado; quem não pode ser vendido é ignorado.</param>
        public sealed record Pedido(
            int TimeId, long Orcamento, string? Formacao = null, int? IdadeMax = null,
            PrioridadeReforco Prioridade = PrioridadeReforco.Equilibrado, IReadOnlyCollection<string>? Funcoes = null,
            IReadOnlyCollection<int>? Vendas = null);

        /// <param name="Funcao">Null = a posição no cadastro é genérica.</param>
        public sealed record SemNota(string Nome, string? Funcao);

        /// <summary>Jogador do clube com valor de mercado e que não está emprestado por outro.</summary>
        public sealed record Vendavel(int Id, string Nome, string? Funcao, int? Nota, long Valor, bool Vendido);

        /// <param name="Posicoes">Da mais fraca para a mais forte, já sem os vendidos.</param>
        /// <param name="Antes">As mesmas posições com o elenco de hoje, antes de vender e comprar.</param>
        /// <param name="Depois">As mesmas posições sem os vendidos e com as compras do plano.</param>
        /// <param name="SemAvaliacao">Jogadores do elenco sem nota: poucos minutos no período ou posição genérica.</param>
        /// <param name="Contratos">Jogadores avaliados do elenco com contrato (ou empréstimo) até 6 meses do fim ou já vencido.</param>
        /// <param name="LigasAjustadas">A força da liga entrou nas notas (ver NotaFuncaoService.Resultado).</param>
        public sealed record Analise(
            int TimeId, string Time, string Formacao, IReadOnlyList<Posicao> Posicoes, IReadOnlyList<Busca> Buscas,
            Plano Plano, IReadOnlyList<Posicao> Antes, IReadOnlyList<Posicao> Depois, IReadOnlyList<Vendavel> Vendaveis,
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
            var antes = Diagnosticar(elenco, vagas);
            var hoje = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow,
                TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")));

            var semNota = (await _context.Jogadores.AsNoTracking()
                .Where(j => j.TimeId == time.Id && !j.Falecido && !j.Aposentado && !ids.Contains(j.Id))
                .OrderBy(j => j.Nome)
                .Select(j => new Jogador
                {
                    Id = j.Id, Nome = j.Nome, Posicao = j.Posicao, PosicaoDetalhada = j.PosicaoDetalhada,
                    ValorMercado = j.ValorMercado, EmprestadoPor = j.EmprestadoPor,
                }).ToListAsync(ct))
                .Select(j => (j.Id, j.Nome, Funcao: PosicaoDetalhadaHelper.Funcao(j), Valor: j.ValorMercado, Emprestado: !string.IsNullOrWhiteSpace(j.EmprestadoPor)))
                .ToList();

            var vendaveis = elenco.Select(j => (j.Id, j.Nome, Funcao: (string?)j.Funcao, Nota: (int?)j.Nota.Valor, j.Valor, j.Emprestado))
                .Concat(semNota.Select(j => (j.Id, j.Nome, j.Funcao, Nota: (int?)null, j.Valor, j.Emprestado)))
                .Where(j => j.Valor > 0 && !j.Emprestado)
                .Select(j => new Vendavel(j.Id, j.Nome, j.Funcao, j.Nota, j.Valor!.Value, pedido.Vendas?.Contains(j.Id) == true))
                .OrderByDescending(j => j.Valor).ThenBy(j => j.Nome).ToList();
            var vendidos = vendaveis.Where(v => v.Vendido).Select(v => v.Id).ToHashSet();
            var orcamento = pedido.Orcamento + vendaveis.Where(v => v.Vendido).Sum(v => v.Valor);

            elenco = elenco.Where(j => !vendidos.Contains(j.Id)).ToList();
            var posicoes = Diagnosticar(elenco, vagas);
            // Quem vende um titular precisa repor, mesmo que a posição não esteja entre as mais fracas.
            var desfalcadas = antes.Where(p => p.Titulares.Any(t => vendidos.Contains(t.Jogador.Id))).Select(p => p.Funcao);
            var funcoes = (pedido.Funcoes is { Count: > 0 } pedidas ? pedidas
                : posicoes.Where(p => p.Nivel != null).Take(PosicoesPadrao).Select(p => p.Funcao).Concat(desfalcadas)).ToHashSet();
            var alvos = posicoes.Where(p => funcoes.Contains(p.Funcao)).ToList();

            var plano = Planejar(alvos, avaliados, time.Id, orcamento, hoje, pedido.IdadeMax, pedido.Prioridade);
            var compras = plano.Compras.ToDictionary(c => c.Funcao, c => c.Reforco.Jogador);

            return new Analise(time.Id, time.Nome, formacao, posicoes,
                alvos.Select(p => Buscar(p, avaliados, time.Id, orcamento, hoje, pedido.IdadeMax, pedido.Prioridade)).ToList(),
                plano, antes,
                posicoes.Select(p => compras.TryGetValue(p.Funcao, out var j) ? ComReforco(p, j) : p).ToList(),
                vendaveis,
                semNota.Where(j => !vendidos.Contains(j.Id)).Select(j => new SemNota(j.Nome, j.Funcao)).ToList(),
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
