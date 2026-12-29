using ControleFutebolWeb.Helpers;

namespace ControleFutebolWeb.Models.ViewModels
{
    public class ParceriasViewModel
    {
        public sealed record Companheiro(int Id, string Nome, string? FotoUrl);

        public string NomeJogador { get; set; } = "";
        public int TotalJogos { get; set; }
        public ParceriasHelper.Ranking Ranking { get; set; } = new([], [], [], []);
        public Dictionary<int, Companheiro> Companheiros { get; set; } = new();

        /// <summary>Dupla ou trio escolhido na tela. Null = nenhum.</summary>
        public ParceriasHelper.Parceria? Combinacao { get; set; }
    }
}
