using ControleFutebolWeb.Models;
using ControleFutebolWeb.Models.ViewModels;

namespace ControleFutebolWeb.Helpers
{
    /// <summary>
    /// O que a página da competição mostra além da tabela pronta: o destaque do topo
    /// (campeão, líder ou fase) e, por time, a forma recente e os números em casa e fora.
    /// </summary>
    public static class CompeticaoResumoHelper
    {
        private const int JogosDaForma = 5;

        /// <param name="jogos">Os mesmos jogos que formaram a tabela.</param>
        public static Dictionary<int, RecortesTime> Recortes(IReadOnlyCollection<Jogo> jogos, IReadOnlyList<string>? criterios = null)
        {
            var realizados = jogos.Where(CampanhaTimeHelper.TemPlacar).OrderBy(j => j.Data).ToList();
            var times = realizados.SelectMany(j => new[] { j.TimeCasaId, j.TimeVisitanteId }).Distinct().ToList();
            var casa = TabelaPorMando(realizados, times, emCasa: true, criterios);
            var fora = TabelaPorMando(realizados, times, emCasa: false, criterios);

            return times.ToDictionary(id => id, id => new RecortesTime(
                casa[id],
                fora[id],
                Forma(id, realizados.Where(j => j.TimeCasaId == id || j.TimeVisitanteId == id)),
                Forma(id, realizados.Where(j => j.TimeCasaId == id)),
                Forma(id, realizados.Where(j => j.TimeVisitanteId == id))));
        }

        private static string Forma(int timeId, IEnumerable<Jogo> emOrdem) =>
            string.Concat(emOrdem.TakeLast(JogosDaForma).Select(j => CampanhaTimeHelper.Resultado(timeId, j)));

        private static Dictionary<int, Classificacao> TabelaPorMando(
            List<Jogo> jogos, List<int> times, bool emCasa, IReadOnlyList<string>? criterios)
        {
            var linhas = times.Select(id =>
            {
                var c = CampanhaTimeHelper.Somar(id, jogos.Where(j => (emCasa ? j.TimeCasaId : j.TimeVisitanteId) == id));
                return new Classificacao
                {
                    TimeId = id,
                    Jogos = c.Jogos,
                    Vitorias = c.Vitorias,
                    Empates = c.Empates,
                    Derrotas = c.Derrotas,
                    GolsPro = c.GolsPro,
                    GolsContra = c.GolsContra,
                    Saldo = c.GolsPro - c.GolsContra,
                    Pontos = c.Vitorias * 3 + c.Empates,
                };
            });
            return CriteriosDesempateHelper.Ordenar(
                    linhas, criterios ?? CriteriosDesempateHelper.Padrao, DadosDesempate.Construir(jogos))
                .ToDictionary(c => c.TimeId);
        }

        /// <summary>
        /// Só chama de campeão quem venceu a final do título ou liderou uma tabela de turno
        /// e returno completa. Na dúvida (importação parcial, playoff pela frente, dois
        /// torneios no ano) mostra o líder ou a fase.
        /// </summary>
        public static DestaqueCompeticao? Destaque(
            CompeticaoPainelBuilder.Painel painel, PainelJogosRodadasViewModel rodadas, bool tudoRealizado)
        {
            var tabelas = painel.Fases.Where(f => f.Classificacao.Any()).ToList();
            var tabela = painel.Classificacao.Any() ? painel.Classificacao : tabelas.FirstOrDefault()?.Classificacao ?? new();
            var naTabela = tabela.Select(c => c.TimeId).ToHashSet();
            var variosTorneios = painel.Fases.Count(f => f.Fase.Tipo == "PONTOS_CORRIDOS") > 1;

            var mataMata = painel.FasesMataMata.Concat(painel.Fases.SelectMany(f => f.FasesMataMata)).ToList();
            // O playoff de rebaixamento também tem "Final", contra um time de outra divisão
            bool ValeTitulo(ConfrontoViewModel c) =>
                naTabela.Count == 0 || (c.TimeA != null && c.TimeB != null && naTabela.Contains(c.TimeA.Id) && naTabela.Contains(c.TimeB.Id));
            var tituloNoMataMata = mataMata.Any(f => f.Confrontos.Any(ValeTitulo));

            var finais = mataMata.Where(f => f.DecideTitulo && f.Confrontos.Count == 1).ToList();
            if (!variosTorneios && finais.Count == 1 && ValeTitulo(finais[0].Confrontos[0]))
            {
                var final = finais[0].Confrontos[0];
                var campeao = final.VenceA ? final.TimeA : final.VenceB ? final.TimeB : null;
                if (campeao != null)
                    return new DestaqueCompeticao(campeao, campeao.Nome, "campeão");
            }

            if (tabela.Count > 1 && tabela[0].Jogos > 0 && (variosTorneios || !tituloNoMataMata))
            {
                var lider = tabela[0];
                var turnoEReturno = 2 * (tabela.Count - 1);
                var acabou = tudoRealizado && !variosTorneios && tabela.All(c => c.Jogos == turnoEReturno);
                return new DestaqueCompeticao(lider.Time, lider.Time?.Nome ?? "",
                    $"{(acabou ? "campeão" : "líder")}, {lider.Pontos} {(lider.Pontos == 1 ? "ponto" : "pontos")}");
            }

            if (rodadas.Rodadas.Count == 0) return null;
            var atual = rodadas.Rodadas[Math.Clamp(rodadas.Atual, 0, rodadas.Rodadas.Count - 1)].Rotulo;
            var nadaRealizado = !rodadas.Rodadas.Any(r => r.Jogos.Any(CampanhaTimeHelper.TemPlacar));
            return new DestaqueCompeticao(null, atual,
                nadaRealizado ? "próximos jogos" : tudoRealizado ? "última fase disputada" : "fase atual");
        }

        /// <summary>"Pedro", "Pedro e K. Viveros" ou "Pedro e outros", conforme o empate no topo.</summary>
        public static string NomesNoTopo(IReadOnlyList<(string Nome, int Gols)> ranking)
        {
            var topo = ranking.Where(r => r.Gols == ranking[0].Gols).Select(r => r.Nome).ToList();
            return topo.Count switch
            {
                0 => "",
                1 => topo[0],
                2 => $"{topo[0]} e {topo[1]}",
                _ => $"{topo[0]} e outros",
            };
        }
    }
}
