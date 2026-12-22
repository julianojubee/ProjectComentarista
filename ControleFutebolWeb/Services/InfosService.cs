using ControleFutebolWeb.Data;
using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Models;
using ControleFutebolWeb.Models.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace ControleFutebolWeb.Services
{
    /// <summary>
    /// Monta a tela /Infos: os times do filtro (e os favoritos, sempre) com as observações
    /// mais recentes do usuário, juntando as anotações do clube e as da análise de jogo.
    /// </summary>
    public class InfosService
    {
        public const int PorTime = 5;
        // Região inteira sem competição escolhida passa de centenas de clubes.
        public const int MaximoTimes = 60;

        private readonly FutebolContext _context;

        public InfosService(FutebolContext context) => _context = context;

        public async Task<InfosViewModel> MontarAsync(string usuarioId, string? regiao, IEnumerable<int> ligas,
            IEnumerable<int> times, IEnumerable<string>? tipos, string? ordem)
        {
            if (ordem != "nome") ordem = "recentes";
            var tiposValidos = InfosHelper.TiposValidos(tipos);

            var timesPorLiga = await TimesPorLigaAsync();
            var principais = await _context.CompeticoesTopTierUsuario
                .Where(t => t.UsuarioId == usuarioId).Select(t => t.CompeticaoId).ToListAsync();
            var idsLigas = timesPorLiga.Keys.ToList();
            var todasLigas = (await _context.Competicoes.AsNoTracking()
                    .Where(c => idsLigas.Contains(c.Id))
                    .Select(c => new { c.Id, c.Nome, c.Regiao })
                    .ToListAsync())
                .Select(c => new { c.Id, c.Nome, Bloco = RegiaoCompeticaoHelper.Bloco(c.Regiao), Principal = principais.Contains(c.Id) })
                .OrderByDescending(c => c.Principal).ThenBy(c => c.Nome)
                .ToList();

            var regioes = todasLigas.Select(l => l.Bloco).Distinct()
                .OrderBy(RegiaoCompeticaoHelper.OrdemBloco).ThenBy(r => r).ToList();
            if (regiao == null || !regioes.Contains(regiao)) regiao = null;

            // Trocou de região com uma liga de outra marcada: vale a região.
            var ligasDaRegiao = todasLigas.Where(l => regiao == null || l.Bloco == regiao).ToList();
            var escolhidas = ligas.ToHashSet();
            escolhidas.IntersectWith(ligasDaRegiao.Select(l => l.Id));

            var clubes = await _context.Times.AsNoTracking()
                .Where(t => !t.EhSelecao)
                .OrderBy(t => t.Nome)
                .Select(t => new { t.Id, t.Nome, t.EscudoUrl })
                .ToListAsync();
            var idsClubes = clubes.Select(c => c.Id).ToHashSet();

            // Sem região nem competição não há universo: só os times escolhidos e os favoritos.
            var fontes = escolhidas.Count > 0 ? escolhidas
                : regiao != null ? ligasDaRegiao.Select(l => l.Id).ToHashSet() : new HashSet<int>();
            var universo = fontes.SelectMany(id => timesPorLiga[id]).Where(idsClubes.Contains).ToHashSet();
            var permitidos = fontes.Count > 0 ? universo : idsClubes;
            var timesEscolhidos = times.Where(permitidos.Contains).ToHashSet();

            var favoritos = (await _context.TimesFavoritosUsuario
                    .Where(f => f.UsuarioId == usuarioId).Select(f => f.TimeId).ToListAsync())
                .ToHashSet();
            var doFiltro = (timesEscolhidos.Count > 0 ? timesEscolhidos : universo).Except(favoritos).ToHashSet();

            var infos = (await InfosDoUsuarioAsync(usuarioId))
                .Where(i => favoritos.Contains(i.TimeId) || doFiltro.Contains(i.TimeId))
                .ToList();
            var totais = infos.GroupBy(i => i.TimeId).ToDictionary(g => g.Key, g => g.Count());
            var recentes = InfosHelper.MaisRecentes(infos, tiposValidos, PorTime);

            // Já vem por nome; "recentes" põe antes quem tem a observação mais nova.
            var ordenados = clubes.AsEnumerable();
            if (ordem == "recentes")
                ordenados = ordenados.OrderByDescending(c =>
                    recentes.TryGetValue(c.Id, out var r) ? r[0].Data : DateTime.MinValue);
            var lista = ordenados.ToList();
            var naTela = lista.Where(c => favoritos.Contains(c.Id))
                .Concat(lista.Where(c => doFiltro.Contains(c.Id)).Take(MaximoTimes))
                .ToList();

            var textos = await TextosAsync(naTela
                .SelectMany(c => recentes.GetValueOrDefault(c.Id) ?? new List<InfoTime>()).ToList());
            var ligasPorTime = todasLigas
                .SelectMany(l => timesPorLiga[l.Id].Select(t => new { TimeId = t, l.Nome }))
                .ToLookup(x => x.TimeId, x => x.Nome);

            return new InfosViewModel
            {
                Regiao = regiao,
                Ligas = escolhidas,
                Tipos = tiposValidos,
                Ordem = ordem,
                OpcoesRegiao = regioes,
                OpcoesLiga = ligasDaRegiao.Select(l => new InfosOpcao(l.Id, l.Nome, l.Principal)).ToList(),
                OpcoesTime = clubes.Where(c => permitidos.Contains(c.Id) && !timesEscolhidos.Contains(c.Id))
                    .Select(c => new InfosOpcao(c.Id, c.Nome)).ToList(),
                TimesEscolhidos = clubes.Where(c => timesEscolhidos.Contains(c.Id))
                    .Select(c => new InfosOpcao(c.Id, c.Nome)).ToList(),
                TodosTimes = clubes.Select(c => new InfosOpcao(c.Id, c.Nome)).ToList(),
                QtdFavoritos = naTela.Count(c => favoritos.Contains(c.Id)),
                QtdFiltro = doFiltro.Count,
                Times = naTela.Select(c => new InfosTime
                {
                    Id = c.Id,
                    Nome = c.Nome,
                    EscudoUrl = c.EscudoUrl,
                    Ligas = string.Join(", ", ligasPorTime[c.Id]),
                    Favorito = favoritos.Contains(c.Id),
                    Total = totais.GetValueOrDefault(c.Id),
                    Observacoes = (recentes.GetValueOrDefault(c.Id) ?? new List<InfoTime>())
                        .Where(i => textos.ContainsKey((i.DoJogo, i.Id)))
                        .Select(i => textos[(i.DoJogo, i.Id)])
                        .ToList()
                }).ToList()
            };
        }

        /// <summary>Marca ou desmarca o favorito; false se o time não existe.</summary>
        public async Task<bool> FavoritarAsync(string usuarioId, int timeId, bool marcar)
        {
            if (!await _context.Times.AnyAsync(t => t.Id == timeId)) return false;

            var registro = await _context.TimesFavoritosUsuario
                .FirstOrDefaultAsync(f => f.UsuarioId == usuarioId && f.TimeId == timeId);
            if (marcar && registro == null)
                _context.TimesFavoritosUsuario.Add(new TimeFavoritoUsuario { TimeId = timeId, UsuarioId = usuarioId });
            else if (!marcar && registro != null)
                _context.TimesFavoritosUsuario.Remove(registro);

            await _context.SaveChangesAsync();
            return true;
        }

        // Só o necessário para ordenar; os textos vêm depois, das que vão para a tela.
        private async Task<List<InfoTime>> InfosDoUsuarioAsync(string usuarioId)
        {
            var anotacoes = await _context.AnotacoesTime.AsNoTracking()
                .Where(a => a.UsuarioId == usuarioId)
                .Select(a => new { a.Id, a.TimeId, a.Categoria, a.DtInc })
                .ToListAsync();

            // A observação da análise não tem data própria: vale a do jogo.
            var doJogo = await _context.ObservacoesJogoTag.AsNoTracking()
                .Where(o => o.UsuarioId == usuarioId && (o.Tipo == "MANDANTE" || o.Tipo == "VISITANTE"))
                .Select(o => new
                {
                    o.Id,
                    TimeId = o.Tipo == "MANDANTE" ? o.Jogo.TimeCasaId : o.Jogo.TimeVisitanteId,
                    o.Jogo.Data,
                    o.Ordem
                })
                .ToListAsync();

            return anotacoes
                .Select(a => new InfoTime(a.Id, a.TimeId, false, InfosHelper.TipoDaCategoria(a.Categoria), a.DtInc))
                .Concat(doJogo.Select(o => new InfoTime(o.Id, o.TimeId, true, InfosHelper.DoJogo, o.Data ?? DateTime.MinValue, o.Ordem)))
                .ToList();
        }

        private async Task<Dictionary<(bool DoJogo, int Id), InfosObservacao>> TextosAsync(List<InfoTime> infos)
        {
            var textos = new Dictionary<(bool, int), InfosObservacao>();
            var idsAnotacoes = infos.Where(i => !i.DoJogo).Select(i => i.Id).ToList();
            var idsJogo = infos.Where(i => i.DoJogo).Select(i => i.Id).ToList();

            foreach (var a in await _context.AnotacoesTime.AsNoTracking()
                         .Where(a => idsAnotacoes.Contains(a.Id)).ToListAsync())
                textos[(false, a.Id)] = new InfosObservacao
                {
                    Tipo = InfosHelper.TipoDaCategoria(a.Categoria),
                    Data = a.DtInc,
                    Titulo = a.Titulo,
                    Texto = a.Conteudo
                };

            foreach (var o in await _context.ObservacoesJogoTag.AsNoTracking()
                         .Where(o => idsJogo.Contains(o.Id))
                         .Select(o => new
                         {
                             o.Id, o.Texto, o.JogoId, o.Jogo.Data, o.Jogo.PlacarCasa, o.Jogo.PlacarVisitante,
                             Casa = o.Jogo.TimeCasa.Nome, Visitante = o.Jogo.TimeVisitante.Nome
                         })
                         .ToListAsync())
                textos[(true, o.Id)] = new InfosObservacao
                {
                    Tipo = InfosHelper.DoJogo,
                    Data = o.Data ?? DateTime.MinValue,
                    Titulo = $"{o.Casa} {o.PlacarCasa} x {o.PlacarVisitante} {o.Visitante}".Replace("  ", " "),
                    Texto = o.Texto,
                    JogoId = o.JogoId
                };

            var mencoesAnotacao = await _context.AnotacoesTimeMencoes.AsNoTracking()
                .Where(m => idsAnotacoes.Contains(m.AnotacaoTimeId))
                .Select(m => new { Id = m.AnotacaoTimeId, m.Jogador }).ToListAsync();
            var mencoesJogo = await _context.ObservacoesJogoTagMencoes.AsNoTracking()
                .Where(m => idsJogo.Contains(m.ObservacaoJogoTagId))
                .Select(m => new { Id = m.ObservacaoJogoTagId, m.Jogador }).ToListAsync();

            foreach (var (chave, jogador) in mencoesAnotacao.Select(m => ((false, m.Id), m.Jogador))
                         .Concat(mencoesJogo.Select(m => ((true, m.Id), m.Jogador))))
                if (textos.TryGetValue(chave, out var obs))
                    obs.Mencoes.Add(new JogadorMencaoViewModel { Id = jogador.Id, Nome = jogador.NomeExibicao });

            return textos;
        }

        /// <summary>
        /// Clubes de cada competição na temporada mais recente com jogos: o time não guarda
        /// a liga dele, e quem foi rebaixado não pode continuar nela.
        /// </summary>
        private async Task<Dictionary<int, HashSet<int>>> TimesPorLigaAsync()
        {
            var jogos = _context.Jogos.AsNoTracking().Where(j => !j.Competicao!.EhSelecaoNacional);
            var participacoes = await jogos.Select(j => new { j.CompeticaoId, j.Temporada, TimeId = j.TimeCasaId })
                .Union(jogos.Select(j => new { j.CompeticaoId, j.Temporada, TimeId = j.TimeVisitanteId }))
                .ToListAsync();

            return participacoes.GroupBy(p => p.CompeticaoId).ToDictionary(g => g.Key, g =>
            {
                var ultima = g.Max(p => p.Temporada);
                return g.Where(p => p.Temporada == ultima).Select(p => p.TimeId).ToHashSet();
            });
        }
    }
}
