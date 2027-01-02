using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Services;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace ControleFutebolWeb.Models.ViewModels
{
    /// <summary>O que o usuário pediu, como vem na URL.</summary>
    public class DiretorEsportivoFiltro
    {
        public int? TimeId { get; set; }
        /// <summary>Em milhões de euros, como é digitado.</summary>
        public decimal? Orcamento { get; set; }
        public string? Formacao { get; set; }
        public int? IdadeMax { get; set; }
        public PrioridadeReforco Prioridade { get; set; }
        public List<string> Funcoes { get; set; } = new();
        /// <summary>Ligas de onde podem vir os reforços; vazio = todas.</summary>
        public List<int> Competicoes { get; set; } = new();
        /// <summary>Com alguma marcada, o reforço pode vir de qualquer liga e Competicoes não conta.</summary>
        public List<int> Nacionalidades { get; set; } = new();
        /// <summary>Contrato do reforço vencido ou acabando em até tantos meses; null = qualquer um.</summary>
        public int? Contrato { get; set; }
        public List<int> Vendas { get; set; } = new();
    }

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
        public List<int> Competicoes { get; set; } = new();
        public List<int> Nacionalidades { get; set; } = new();
        public int? Contrato { get; set; }

        public IReadOnlyList<DiretorEsportivoService.Liga> Ligas { get; set; } = [];
        public IReadOnlyList<DiretorEsportivoService.Pais> Paises { get; set; } = [];
        public SelectList Contratos { get; set; } = null!;
        public SelectList Times { get; set; } = null!;
        public SelectList Formacoes { get; set; } = null!;
        public SelectList Prioridades { get; set; } = null!;

        /// <summary>"Campeonato Brasileiro e Brasileirão - Série B", "5 competições"; null = todas ou sem efeito.</summary>
        public string? TextoCompeticoes =>
            Nacionalidades.Count > 0 ? null : Resumir(Ligas.Where(l => Competicoes.Contains(l.Id)).Select(l => l.Nome), "competições");

        /// <summary>Null = qualquer uma.</summary>
        public string? TextoNacionalidades =>
            Resumir(Paises.Where(p => Nacionalidades.Contains(p.Id)).Select(p => p.Nome), "nacionalidades");

        // O mesmo resumo é refeito em diretor-esportivo.js quando o usuário marca.
        private static string? Resumir(IEnumerable<string> nomes, string plural) => nomes.ToList() switch
        {
            [] => null,
            { Count: > 3 } lista => $"{lista.Count} {plural}",
            var lista => string.Join(", ", lista),
        };

        /// <summary>Null = qualquer contrato.</summary>
        public string? TextoContrato => Contrato is int meses ? $"vencido ou até {meses} meses do fim" : null;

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
