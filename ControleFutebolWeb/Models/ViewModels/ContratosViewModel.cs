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

        /// <summary>Bloco de ligas da tela de Competições ("Europa", "América do Sul"...).</summary>
        public string? Regiao { get; set; }
        public int? LigaId { get; set; }
        public int? TimeId { get; set; }
        public string? Prazo { get; set; }
        /// <summary>"contrato", "emprestimo" ou null para os dois.</summary>
        public string? Vinculo { get; set; }
        public double? NotaMin { get; set; }
        public int? JogosMin { get; set; }
        public string Ordem { get; set; } = "contrato";

        public SelectList Regioes { get; set; } = null!;
        public SelectList Ligas { get; set; } = null!;
        public SelectList Times { get; set; } = null!;
        public SelectList Prazos { get; set; } = null!;
        public SelectList Vinculos { get; set; } = null!;
        public List<SelectListItem> NotasMinimas { get; set; } = new();
        public List<SelectListItem> JogosMinimos { get; set; } = new();

        // Contagem por cor dentro dos outros filtros escolhidos, sem os de prazo e vínculo.
        // Empréstimo não entra em cor nenhuma.
        public int QtdVermelho { get; set; }
        public int QtdAmarelo { get; set; }
        public int QtdNormal { get; set; }
        public int QtdEmprestimo { get; set; }

        public int Pagina { get; set; }
        public int TotalPaginas { get; set; }
        public int Total { get; set; }
        /// <summary>Maior que Total quando a lista sem filtro foi limitada aos primeiros.</summary>
        public int Encontrados { get; set; }
        public int PorPagina { get; set; }

        public bool TemFiltro => Regiao != null || LigaId.HasValue || TimeId.HasValue || Prazo != null || Vinculo != null
            || NotaMin.HasValue || JogosMin.HasValue;
    }
}
