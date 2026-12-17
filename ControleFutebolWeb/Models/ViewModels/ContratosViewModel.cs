using ControleFutebolWeb.Services;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace ControleFutebolWeb.Models.ViewModels
{
    /// <summary>Tela /Contratos: contratos de jogadores por data de término.</summary>
    public class ContratosViewModel
    {
        public List<Jogador> Itens { get; set; } = new();

        /// <summary>Nota média na temporada por id de jogador; quem não tem nota não está aqui.</summary>
        public IReadOnlyDictionary<int, DesempenhoTemporada> Desempenhos { get; set; } =
            new Dictionary<int, DesempenhoTemporada>();

        /// <summary>Data de hoje no Brasil, base das cores e do tempo restante.</summary>
        public DateOnly Hoje { get; set; }

        public int? LigaId { get; set; }
        public int? TimeId { get; set; }
        public string? Prazo { get; set; }
        public double? NotaMin { get; set; }
        public int? JogosMin { get; set; }
        public string Ordem { get; set; } = "contrato";

        public SelectList Ligas { get; set; } = null!;
        public SelectList Times { get; set; } = null!;
        public SelectList Prazos { get; set; } = null!;
        public List<SelectListItem> NotasMinimas { get; set; } = new();
        public List<SelectListItem> JogosMinimos { get; set; } = new();

        // Contagem por cor dentro dos outros filtros escolhidos, sem o filtro de prazo
        public int QtdVermelho { get; set; }
        public int QtdAmarelo { get; set; }
        public int QtdNormal { get; set; }

        public int Pagina { get; set; }
        public int TotalPaginas { get; set; }
        public int Total { get; set; }
        public int PorPagina { get; set; }

        public bool TemFiltro => LigaId.HasValue || TimeId.HasValue || Prazo != null
            || NotaMin.HasValue || JogosMin.HasValue;
    }
}
