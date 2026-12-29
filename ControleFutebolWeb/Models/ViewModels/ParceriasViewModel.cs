using ControleFutebolWeb.Helpers;

namespace ControleFutebolWeb.Models.ViewModels
{
    public class ParceriasViewModel
    {
        public sealed record Companheiro(int Id, string Nome, string? FotoUrl);

        public string NomeJogador { get; set; } = "";

        // Filtros da seção: o que há para escolher e o que está valendo (null = todos).
        public sealed record Opcao(int Valor, string Rotulo);
        public List<Opcao> Times { get; set; } = new();
        public List<Opcao> Temporadas { get; set; } = new();
        public int? TimeId { get; set; }
        public int? Temporada { get; set; }

        public ParceriasHelper.Ranking Ranking { get; set; } = new([], [], [], []);
        public Dictionary<int, Companheiro> Companheiros { get; set; } = new();

        /// <summary>Dupla ou trio escolhido na tela. Null = nenhum.</summary>
        public ParceriasHelper.Parceria? Combinacao { get; set; }

        /// <summary>
        /// De onde são os jogos da combinação, para o cabeçalho do card. Time e temporada só
        /// quando são um só; com mais de um, ficam null.
        /// </summary>
        public sealed record Origem(string? Time, string? EscudoUrl, string? Cor, string? Temporada, string? Competicao);
        public Origem? OrigemDaCombinacao { get; set; }
        public string? FotoUrl { get; set; }
    }
}
