using ControleFutebolWeb.Models;

namespace ControleFutebolWeb.Models.ViewModels
{
    // Observações com a tag Competição feitas na tela de analisar de um jogo específico.
    public class ObservacaoJogoCompeticaoViewModel
    {
        public Jogo Jogo { get; set; } = null!;
        public List<string> Observacoes { get; set; } = new();
    }
}
