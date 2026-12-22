namespace ControleFutebolWeb.Models.ViewModels
{
    // Tela /Infos: vários clubes lado a lado com as observações mais recentes de cada um.
    public class InfosViewModel
    {
        public string? Regiao { get; set; }
        public HashSet<int> Ligas { get; set; } = new();
        public HashSet<string> Tipos { get; set; } = new();
        public string Ordem { get; set; } = "recentes";

        public List<string> OpcoesRegiao { get; set; } = new();
        public List<InfosOpcao> OpcoesLiga { get; set; } = new();
        // Times que ainda podem ser escolhidos dentro da região e das competições marcadas.
        public List<InfosOpcao> OpcoesTime { get; set; } = new();
        public List<InfosOpcao> TimesEscolhidos { get; set; } = new();
        // Todos os clubes, para o formulário de nova observação.
        public List<InfosOpcao> TodosTimes { get; set; } = new();

        public List<InfosTime> Times { get; set; } = new();
        public int QtdFavoritos { get; set; }
        // Times do filtro fora os favoritos; a tela mostra no máximo InfosService.MaximoTimes.
        public int QtdFiltro { get; set; }
        public bool TemFiltro => Regiao != null || Ligas.Count > 0 || TimesEscolhidos.Count > 0;
    }

    // Destaque = competição principal do usuário: fica como botão mesmo com a lista grande.
    public record InfosOpcao(int Id, string Nome, bool Destaque = false);

    public class InfosTime
    {
        public int Id { get; set; }
        public string Nome { get; set; } = "";
        public string? EscudoUrl { get; set; }
        public string Ligas { get; set; } = "";
        public bool Favorito { get; set; }
        public int Total { get; set; }
        public List<InfosObservacao> Observacoes { get; set; } = new();
    }

    public class InfosObservacao
    {
        public string Tipo { get; set; } = "";
        public DateTime Data { get; set; }
        public string Titulo { get; set; } = "";
        public string Texto { get; set; } = "";
        // Preenchido nas observações da análise: o título leva para o jogo.
        public int? JogoId { get; set; }
        public List<JogadorMencaoViewModel> Mencoes { get; set; } = new();
    }
}
