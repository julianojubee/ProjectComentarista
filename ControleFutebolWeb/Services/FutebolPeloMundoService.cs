using System.Text.Json;
using ControleFutebolWeb.Data;
using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Models.ViewModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace ControleFutebolWeb.Services
{
    /// <summary>
    /// Dados da tela /FutebolPeloMundo: o resumo que colore o mapa e o popup de cada
    /// país. Competições e jogadores vêm do banco; sedes e títulos de seleção, que o
    /// banco não tem, da lista conferida em wwwroot/data/futebol-pelo-mundo.json.
    /// </summary>
    public class FutebolPeloMundoService
    {
        private const int MaxCompeticoes = 5;
        private const int MaxJogadores = 5;
        private const int MinimoJogos = 5;

        // A nota do sistema exige carregar o jogo inteiro. Então a nota da fonte, que já
        // está no banco, escolhe poucos candidatos e só eles são calculados.
        private const int CandidatosPorVaga = 2;

        // Puxa para a média quem jogou pouco: cinco partidas ótimas não passam na frente
        // de uma temporada inteira muito boa.
        private const double NotaBase = 6.7;
        private const int PesoBase = 10;

        private static readonly TimeSpan ValidadeResumo = TimeSpan.FromHours(1);
        private static readonly TimeSpan ValidadePais = TimeSpan.FromHours(6);

        // Um país calculado por vez: o servidor de produção tem 1 CPU, e passar o mouse
        // pela Europa pediria vários ao mesmo tempo.
        private static readonly SemaphoreSlim _trava = new(1, 1);

        private readonly FutebolContext _context;
        private readonly IMemoryCache _cache;
        private readonly IWebHostEnvironment _env;

        public FutebolPeloMundoService(FutebolContext context, IMemoryCache cache, IWebHostEnvironment env)
        {
            _context = context;
            _cache = cache;
            _env = env;
        }

        private sealed record Torneio(string Nome, Dictionary<string, int[]> Sedes,
            Dictionary<string, int[]> Futuras, Dictionary<string, int[]> Campeoes);
        private sealed record ListaCurada(List<Torneio> Torneios);

        private sealed record Base(
            FutebolPeloMundoViewModel Tela,
            Dictionary<string, List<int>> Competicoes,
            Dictionary<string, List<int>> Nacionalidades,
            List<Torneio> Torneios);

        private sealed record Candidato(int JogadorId, string Nome, string? FotoUrl, string Time, int Temporada, double Pontos);

        public async Task<FutebolPeloMundoViewModel> MontarAsync(CancellationToken ct) => (await BaseAsync(ct)).Tela;

        public async Task<PaisDetalheViewModel> PaisAsync(string codigo, CancellationToken ct)
        {
            var dados = await BaseAsync(ct);
            // Código desconhecido também cai aqui, sem ocupar o cache.
            if (!dados.Tela.Paises.ContainsKey(codigo)) return PaisDetalheViewModel.Vazio;

            var chave = $"futebol-mundo:{codigo}";
            if (_cache.TryGetValue(chave, out PaisDetalheViewModel? pronto)) return pronto!;

            await _trava.WaitAsync(ct);
            try
            {
                if (_cache.TryGetValue(chave, out pronto)) return pronto!;
                // Daqui em diante termina mesmo se o mouse já saiu: o resultado serve ao próximo.
                pronto = await CalcularPaisAsync(codigo, dados);
                _cache.Set(chave, pronto, new MemoryCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = ValidadePais,
                    Size = 4096, // o cache do app tem SizeLimit em bytes
                });
                return pronto;
            }
            finally
            {
                _trava.Release();
            }
        }

        private async Task<Base> BaseAsync(CancellationToken ct)
        {
            const string chave = "futebol-mundo:base";
            if (_cache.TryGetValue(chave, out Base? dados)) return dados!;

            var competicoes = await _context.Competicoes.AsNoTracking()
                .Where(c => c.Jogos.Any())
                .OrderByDescending(c => c.TopTier).ThenByDescending(c => c.Jogos.Count).ThenBy(c => c.Nome)
                .Select(c => new { c.Id, c.Nome, c.Regiao, c.EhSelecaoNacional })
                .ToListAsync(ct);
            var nacionalidades = await _context.Nacionalidades.AsNoTracking()
                .Select(n => new { n.Id, n.Nome, Jogadores = n.Jogadores.Count(j => !j.Aposentado && !j.Falecido) })
                .Where(n => n.Jogadores > 0)
                .ToListAsync(ct);

            await using var arquivo = File.OpenRead(Path.Combine(_env.WebRootPath, "data", "futebol-pelo-mundo.json"));
            var curada = (await JsonSerializer.DeserializeAsync<ListaCurada>(arquivo, JsonSerializerOptions.Web, ct))!;

            var compPorPais = new Dictionary<string, List<int>>();
            var internacionais = new List<CompeticaoInternacional>();
            foreach (var c in competicoes)
            {
                var codigo = PaisMapaHelper.CodigoDaCompeticao(c.Nome, c.Regiao, c.EhSelecaoNacional);
                if (codigo == null) internacionais.Add(new(c.Id, c.Nome));
                else if (compPorPais.TryGetValue(codigo, out var ids)) ids.Add(c.Id);
                else compPorPais[codigo] = [c.Id];
            }

            var porNacionalidade = nacionalidades
                .Select(n => new { Codigo = PaisMapaHelper.Codigo(n.Nome), n.Id, n.Jogadores })
                .Where(n => n.Codigo != null)
                .ToLookup(n => n.Codigo!);
            var historicos = curada.Torneios
                .SelectMany(t => t.Sedes.Keys.Concat(t.Futuras.Keys).Concat(t.Campeoes.Keys))
                .ToHashSet();

            var paises = porNacionalidade.Select(g => g.Key).Concat(compPorPais.Keys).Concat(historicos).Distinct()
                .ToDictionary(c => c, c => new PaisNoMapa(
                    compPorPais.GetValueOrDefault(c)?.Count ?? 0,
                    porNacionalidade[c].Sum(n => n.Jogadores),
                    historicos.Contains(c)));

            dados = new Base(new(paises, internacionais), compPorPais,
                porNacionalidade.ToDictionary(g => g.Key, g => g.Select(n => n.Id).ToList()), curada.Torneios);
            _cache.Set(chave, dados, new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = ValidadeResumo,
                Size = 64 * 1024,
            });
            return dados;
        }

        private async Task<PaisDetalheViewModel> CalcularPaisAsync(string codigo, Base dados)
        {
            var torneios = dados.Torneios
                .Select(t => new TorneioDoPais(t.Nome,
                    t.Sedes.GetValueOrDefault(codigo) ?? [],
                    t.Futuras.GetValueOrDefault(codigo) ?? [],
                    t.Campeoes.GetValueOrDefault(codigo) ?? []))
                .Where(t => t.Sedes.Length + t.Futuras.Length + t.Titulos.Length > 0)
                .ToList();

            var competicaoIds = dados.Competicoes.GetValueOrDefault(codigo) ?? [];
            var competicoes = await CompeticoesAsync(competicaoIds.Take(MaxCompeticoes).ToList());

            var jogadores = dados.Nacionalidades.TryGetValue(codigo, out var nacionalidades)
                ? await MelhoresAsync(nacionalidades)
                : [];

            return new(torneios, competicoes, Math.Max(0, competicaoIds.Count - MaxCompeticoes),
                jogadores, dados.Tela.Paises[codigo].Jogadores);
        }

        private async Task<List<CompeticaoDoPais>> CompeticoesAsync(List<int> ids)
        {
            if (ids.Count == 0) return [];

            var cadastro = await _context.Competicoes.AsNoTracking()
                .Where(c => ids.Contains(c.Id))
                .Select(c => new { c.Id, c.Nome, c.LogoUrl, Temporada = c.Jogos.Max(j => j.Temporada) })
                .ToDictionaryAsync(c => c.Id);
            var europeu = await TemporadaHelper.CompeticoesDeCalendarioEuropeuAsync(_context, ids);
            var campeoes = await CampeoesAsync();

            var lista = new List<CompeticaoDoPais>();
            foreach (var id in ids)
            {
                var c = cadastro[id];
                var artilheiro = (await RankingCompeticaoHelper.ArtilheirosAsync(_context, id, c.Temporada, 1)).FirstOrDefault();
                lista.Add(new(id, c.Nome, c.LogoUrl, c.Temporada,
                    TemporadaHelper.Rotulo(c.Temporada, europeu.Contains(id)),
                    campeoes.GetValueOrDefault((id, c.Temporada)),
                    artilheiro?.Jogador.Id, artilheiro?.Jogador.Nome, artilheiro?.Valor ?? 0));
            }
            return lista;
        }

        // O TitulosHelper lê os jogos do banco inteiro: uma vez serve a todos os países.
        private async Task<Dictionary<(int Competicao, int Temporada), string>> CampeoesAsync()
        {
            const string chave = "futebol-mundo:campeoes";
            if (_cache.TryGetValue(chave, out Dictionary<(int, int), string>? campeoes)) return campeoes!;

            var titulos = await TitulosHelper.PorTimeAsync(_context);
            var nomes = await _context.Times.AsNoTracking()
                .Where(t => titulos.Keys.Contains(t.Id))
                .ToDictionaryAsync(t => t.Id, t => t.Nome);
            campeoes = titulos
                .SelectMany(t => t.Value.Select(v => (Chave: (v.CompeticaoId, v.Temporada), Time: nomes[t.Key])))
                .ToDictionary(x => x.Chave, x => x.Time);

            _cache.Set(chave, campeoes, new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = ValidadePais,
                Size = 1 + campeoes.Count * 100L,
            });
            return campeoes;
        }

        private async Task<List<JogadorDoPais>> MelhoresAsync(List<int> nacionalidadeIds)
        {
            // Só futebol masculino: as fontes do feminino não trazem nota, e misturar os dois
            // rankings não faria sentido. Mesmo recorte do DesempenhoTemporadaService: a temporada passada ainda vale.
            var desde = DateTime.UtcNow.Year - 1;
            var temporadas = await _context.EstatisticasJogador.AsNoTracking()
                .SemFalecidos()
                .Where(e => e.Minutos > 0 && e.Rating != null && e.Jogo.Temporada >= desde
                         && !e.Jogador.Aposentado && e.Jogador.NacionalidadeId != null
                         && nacionalidadeIds.Contains(e.Jogador.NacionalidadeId.Value))
                .GroupBy(e => new { e.JogadorId, e.Jogador.Nome, e.Jogador.FotoUrl, Time = e.Jogador.Time.Nome, e.Jogo.Temporada })
                .Select(g => new { g.Key, Jogos = g.Count(), Soma = g.Sum(e => e.Rating!.Value) })
                .Where(x => x.Jogos >= MinimoJogos)
                .ToListAsync();

            var candidatos = temporadas
                .GroupBy(t => t.Key.JogadorId)
                .Select(g => g.MaxBy(t => t.Key.Temporada)!)
                .Select(t => new Candidato(t.Key.JogadorId, t.Key.Nome, t.Key.FotoUrl, t.Key.Time, t.Key.Temporada,
                    Ponderar(t.Soma, t.Jogos)))
                .Where(c => !ModalidadeHelper.TimeFeminino(c.Time))
                .OrderByDescending(c => c.Pontos)
                .Take(MaxJogadores * CandidatosPorVaga)
                .ToList();
            var notas = await NotasAsync(candidatos);

            return candidatos
                .Where(c => notas.ContainsKey(c.JogadorId))
                .Select(c => (c, n: notas[c.JogadorId]))
                .OrderByDescending(x => Ponderar(x.n.Nota.Soma, x.n.Nota.Jogos))
                .Take(MaxJogadores)
                .Select(x => new JogadorDoPais(x.c.JogadorId, x.c.Nome, x.c.FotoUrl, x.c.Time,
                    x.n.Nota.Media, x.n.Nota.Jogos, x.n.Gols))
                .OrderByDescending(j => j.Nota)
                .ToList();
        }

        private static double Ponderar(double soma, int jogos) => (soma + NotaBase * PesoBase) / (jogos + PesoBase);

        private async Task<Dictionary<int, (NotaAcumulada Nota, int Gols)>> NotasAsync(List<Candidato> candidatos)
        {
            var resultado = new Dictionary<int, (NotaAcumulada, int)>();
            foreach (var grupo in candidatos.GroupBy(c => c.Temporada))
            {
                var ids = grupo.Select(c => c.JogadorId).ToList();
                var jogos = await _context.EstatisticasJogador.AsNoTracking()
                    .Where(e => ids.Contains(e.JogadorId) && e.Minutos > 0 && e.Jogo.Temporada == grupo.Key)
                    .Select(e => e.JogoId).Distinct().ToListAsync();
                var gols = await _context.Gols.AsNoTracking()
                    .Where(g => ids.Contains(g.JogadorId) && !g.Contra && g.Jogo.Temporada == grupo.Key)
                    .GroupBy(g => g.JogadorId)
                    .Select(g => new { g.Key, Total = g.Count() })
                    .ToDictionaryAsync(g => g.Key, g => g.Total);

                foreach (var (id, nota) in await NotaMediaHelper.SomarAsync(_context, ids, jogos, null))
                    resultado[id] = (nota, gols.GetValueOrDefault(id));
            }
            return resultado;
        }
    }
}
