using ControleFutebolWeb.Data;
using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Models;
using Microsoft.EntityFrameworkCore;

namespace ControleFutebolWeb.Services
{
    /// <summary>Lista de observação do usuário. Toda consulta filtra pelo dono da lista.</summary>
    public class ObservadosService
    {
        private readonly FutebolContext _context;
        private readonly NotaFuncaoService _notas;

        public ObservadosService(FutebolContext context, NotaFuncaoService notas)
        {
            _context = context;
            _notas = notas;
        }

        /// <param name="Nota">Nota de hoje; null = sem minutos suficientes ou com posição genérica.</param>
        public sealed record Observado(JogadorObservado Registro, Jogador Jogador, string? Funcao, int? Nota);

        /// <summary>Id do jogador → tem comentário.</summary>
        public Task<Dictionary<int, bool>> IdsAsync(string usuarioId, CancellationToken ct = default) =>
            _context.JogadoresObservados.AsNoTracking().Where(o => o.UsuarioId == usuarioId)
                .ToDictionaryAsync(o => o.JogadorId, o => o.Comentario != null, ct);

        /// <summary>Do mais recente para o mais antigo.</summary>
        public async Task<IReadOnlyList<Observado>> ListarAsync(string usuarioId, CancellationToken ct = default)
        {
            var registros = await _context.JogadoresObservados.AsNoTracking()
                .Where(o => o.UsuarioId == usuarioId)
                .Include(o => o.Jogador).ThenInclude(j => j.Time)
                .OrderByDescending(o => o.CriadoEm).ThenByDescending(o => o.Id).ToListAsync(ct);
            // A nota depende de todos os jogadores da função: lista vazia não paga essa conta.
            if (registros.Count == 0) return [];

            var notas = (await _notas.CalcularAsync(ct: ct)).Notas;
            return registros.Select(o => new Observado(o, o.Jogador, PosicaoDetalhadaHelper.Funcao(o.Jogador),
                notas.TryGetValue(o.JogadorId, out var n) ? n.Nota.Valor : null)).ToList();
        }

        /// <param name="nota">A que estava na tela; recalcular só para salvar levaria mais de um segundo.</param>
        /// <returns>False se o jogador não existe.</returns>
        public async Task<bool> ObservarAsync(string usuarioId, int jogadorId, bool marcar, int? nota, CancellationToken ct = default)
        {
            if (!marcar)
            {
                await _context.JogadoresObservados.Where(o => o.UsuarioId == usuarioId && o.JogadorId == jogadorId).ExecuteDeleteAsync(ct);
                return true;
            }

            var jogador = await _context.Jogadores.AsNoTracking().Where(j => j.Id == jogadorId)
                .Select(j => new { j.ValorMercado }).FirstOrDefaultAsync(ct);
            if (jogador == null) return false;
            if (await JaObservaAsync(usuarioId, jogadorId, ct)) return true;

            _context.JogadoresObservados.Add(new JogadorObservado
            {
                JogadorId = jogadorId, UsuarioId = usuarioId, CriadoEm = DateTime.UtcNow,
                NotaInicial = nota is >= 1 and <= 99 ? nota : null, ValorInicial = jogador.ValorMercado,
            });
            try { await _context.SaveChangesAsync(ct); }
            catch (DbUpdateException)
            {
                // Dois cliques ao mesmo tempo: o índice único barrou o segundo e ele já está na lista.
                _context.ChangeTracker.Clear();
                if (!await JaObservaAsync(usuarioId, jogadorId, ct)) throw;
            }
            return true;
        }

        /// <returns>False se o registro não é do usuário ou não existe.</returns>
        public async Task<bool> ComentarAsync(string usuarioId, int id, string? texto, CancellationToken ct = default)
        {
            texto = string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
            if (texto?.Length > JogadorObservado.MaximoComentario) texto = texto[..JogadorObservado.MaximoComentario];
            return await _context.JogadoresObservados.Where(o => o.Id == id && o.UsuarioId == usuarioId)
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.Comentario, texto), ct) > 0;
        }

        private Task<bool> JaObservaAsync(string usuarioId, int jogadorId, CancellationToken ct) =>
            _context.JogadoresObservados.AnyAsync(o => o.UsuarioId == usuarioId && o.JogadorId == jogadorId, ct);
    }
}
