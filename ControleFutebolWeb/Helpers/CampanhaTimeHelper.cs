using ControleFutebolWeb.Models;

namespace ControleFutebolWeb.Helpers
{
    /// <summary>Jogos, resultados e gols de um time num conjunto de partidas.</summary>
    public class Campanha
    {
        public int Vitorias { get; init; }
        public int Empates { get; init; }
        public int Derrotas { get; init; }
        public int GolsPro { get; init; }
        public int GolsContra { get; init; }

        public int Jogos => Vitorias + Empates + Derrotas;

        /// <summary>Pontos ganhos sobre os disputados, em %.</summary>
        public int Aproveitamento => Jogos == 0
            ? 0
            : (int)Math.Round((Vitorias * 3 + Empates) * 100.0 / (Jogos * 3), MidpointRounding.AwayFromZero);
    }

    /// <param name="Temporada">0 = todas as temporadas.</param>
    /// <param name="Competicao">Vazio = todas as competições.</param>
    public record RecorteCampanha(int Temporada, string Competicao, Campanha Total, Campanha Casa, Campanha Fora);

    /// <summary>
    /// A campanha do time no topo da página do clube: total e cada combinação de temporada
    /// e competição, prontas para os filtros da tela não refazerem a conta no navegador.
    /// Jogo decidido nos pênaltis conta como empate.
    /// </summary>
    public static class CampanhaTimeHelper
    {
        public static bool TemPlacar(Jogo jogo) => jogo.PlacarCasa.HasValue && jogo.PlacarVisitante.HasValue;

        /// <summary>"V", "E" ou "D" do ponto de vista do time.</summary>
        public static string Resultado(int timeId, Jogo jogo)
        {
            var (pro, contra) = Gols(timeId, jogo);
            return pro > contra ? "V" : pro < contra ? "D" : "E";
        }

        // Pelo nome, e não pelo id: a mesma competição pode ter um cadastro por temporada.
        public static string NomeCompeticao(Jogo jogo) =>
            CompeticaoHelper.GetNomeCompeticao(jogo.CompeticaoId, jogo.Competicao?.Nome);

        public static Campanha Somar(int timeId, IEnumerable<Jogo> jogos)
        {
            int v = 0, e = 0, d = 0, pro = 0, contra = 0;
            foreach (var jogo in jogos.Where(TemPlacar))
            {
                var gols = Gols(timeId, jogo);
                pro += gols.Pro;
                contra += gols.Contra;
                if (gols.Pro > gols.Contra) v++;
                else if (gols.Pro < gols.Contra) d++;
                else e++;
            }
            return new Campanha { Vitorias = v, Empates = e, Derrotas = d, GolsPro = pro, GolsContra = contra };
        }

        /// <summary>O primeiro recorte é sempre o total; combinação sem jogo não entra.</summary>
        public static List<RecorteCampanha> Recortes(int timeId, IEnumerable<Jogo> jogos)
        {
            var realizados = jogos.Where(TemPlacar).ToList();
            var temporadas = realizados.Select(j => j.Temporada).Where(t => t > 0).Distinct().OrderByDescending(t => t);
            // Da competição com mais jogos para a com menos: é a ordem dos filtros na tela.
            var competicoes = realizados.GroupBy(NomeCompeticao)
                .OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Select(g => g.Key).ToList();

            var recortes = new List<RecorteCampanha>();
            foreach (var temporada in temporadas.Prepend(0))
            {
                foreach (var competicao in competicoes.Prepend(""))
                {
                    var doRecorte = realizados
                        .Where(j => temporada == 0 || j.Temporada == temporada)
                        .Where(j => competicao == "" || NomeCompeticao(j) == competicao)
                        .ToList();
                    if (doRecorte.Count == 0 && (temporada != 0 || competicao != "")) continue;

                    recortes.Add(new RecorteCampanha(temporada, competicao,
                        Somar(timeId, doRecorte),
                        Somar(timeId, doRecorte.Where(j => j.TimeCasaId == timeId)),
                        Somar(timeId, doRecorte.Where(j => j.TimeCasaId != timeId))));
                }
            }
            return recortes;
        }

        private static (int Pro, int Contra) Gols(int timeId, Jogo jogo) => jogo.TimeCasaId == timeId
            ? (jogo.PlacarCasa ?? 0, jogo.PlacarVisitante ?? 0)
            : (jogo.PlacarVisitante ?? 0, jogo.PlacarCasa ?? 0);
    }
}
