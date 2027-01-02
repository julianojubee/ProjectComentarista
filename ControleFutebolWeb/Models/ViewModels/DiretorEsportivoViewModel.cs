using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Services;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace ControleFutebolWeb.Models.ViewModels
{
    /// <summary>Tela /DiretorEsportivo: diagnóstico do elenco e reforços por orçamento.</summary>
    public class DiretorEsportivoViewModel
    {
        public int? TimeId { get; set; }
        /// <summary>Em milhões de euros, como é digitado.</summary>
        public decimal? Orcamento { get; set; }
        public string? Formacao { get; set; }
        public int? IdadeMax { get; set; }
        public PrioridadeReforco Prioridade { get; set; }
        public List<string> Funcoes { get; set; } = new();

        public SelectList Times { get; set; } = null!;
        public SelectList Formacoes { get; set; } = null!;
        public SelectList Prioridades { get; set; } = null!;

        public string? Erro { get; set; }

        /// <summary>Null enquanto o usuário não pediu uma análise.</summary>
        public DiretorEsportivoService.Analise? Analise { get; set; }
        public string? Escudo { get; set; }
        /// <summary>Cor do clube, para o card das redes sociais.</summary>
        public string? Cor { get; set; }
        /// <summary>Foto do jogador e escudo do clube dele, só dos reforços mostrados.</summary>
        public Dictionary<int, (string? Foto, string? Escudo)> Imagens { get; set; } = new();
        /// <summary>Jogadores na lista de observação do usuário → tem comentário.</summary>
        public Dictionary<int, bool> Observados { get; set; } = new();
    }
}
