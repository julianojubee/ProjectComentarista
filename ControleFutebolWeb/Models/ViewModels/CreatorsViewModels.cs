using ControleFutebolWeb.Models;

namespace ControleFutebolWeb.Models.ViewModels
{
    // Telas públicas de /creators. Só o que a página precisa desenhar antes de o
    // JavaScript entrar em ação — o que o creator monta na tela não volta para
    // o servidor, então não há modelo de entrada aqui.

    // Janela "Imagem para postar" (_ImagemParaPostar): o que muda de uma
    // ferramenta para a outra. O valor das opções é a chave de CR_FORMATOS e
    // CR_TEMAS, em js/creators-arte.js.
    public class CreatorsArteViewModel
    {
        // Amostra: a proporção do formato ("4/5") ou a cor do tema.
        public record Opcao(string Valor, string Rotulo, string Amostra);

        public static readonly Opcao Feed = new("feed", "Feed", "4/5");
        public static readonly Opcao Stories = new("stories", "Stories", "9/16");
        public static readonly Opcao Quadrado = new("quadrado", "Quadrado", "1");
        public static readonly Opcao Largo = new("largo", "YouTube", "16/9");

        public string Ferramenta { get; set; } = "";
        public string Titulo { get; set; } = "";
        public List<Opcao> Formatos { get; set; } = new() { Feed, Stories, Quadrado };
        public string RotuloTemas { get; set; } = "Cor do campo";
        public List<Opcao> Temas { get; set; } = new()
        {
            new("verde", "Verde", "#1f7040"), new("azul", "Azul", "#17356a"), new("claro", "Claro", "#e3e9f0"),
        };
    }

    public class CreatorsTierListViewModel
    {
        public List<Competicao> Competicoes { get; set; } = new();
        public int? CompeticaoId { get; set; }

        public List<int> Temporadas { get; set; } = new();
        public int Temporada { get; set; }

        public List<Time> Times { get; set; } = new();

        public CreatorsArteViewModel Arte { get; } = new()
        {
            Ferramenta = "tier-list",
            Titulo = "Minha tier list",
            Formatos = new() { CreatorsArteViewModel.Feed, CreatorsArteViewModel.Stories, CreatorsArteViewModel.Largo },
            RotuloTemas = "Fundo",
            Temas = new() { new("azul", "Escuro", "#101f38"), new("claro", "Claro", "#e3e9f0") },
        };
    }

    public class CreatorsEscalacaoViewModel
    {
        // Competições que têm escalação registrada; filtrar por uma delas encurta
        // a lista de times, que sozinha passa de quatrocentos nomes.
        public List<Competicao> Competicoes { get; set; } = new();
        public int? CompeticaoId { get; set; }

        public List<Time> Times { get; set; } = new();

        // O título é preenchido no navegador, com o confronto aberto
        public CreatorsArteViewModel Arte { get; } = new()
        {
            Ferramenta = "escalacao",
            Formatos = new() { CreatorsArteViewModel.Largo, CreatorsArteViewModel.Feed, CreatorsArteViewModel.Stories },
        };
    }

    // Hub /creators: resumo dos jogos de hoje para a faixa do topo
    public class CreatorsHubViewModel
    {
        public int JogosHoje { get; set; }
        public int AoVivo { get; set; }
        // "15:45", horário de Brasília do próximo jogo de hoje a começar; null se não há
        public string? ProximoJogo { get; set; }
    }

    public class CreatorsSelecaoViewModel
    {
        public List<Competicao> Competicoes { get; set; } = new();
        public int? CompeticaoId { get; set; }

        public List<int> Temporadas { get; set; } = new();
        public int Temporada { get; set; }

        // Times que disputaram a competição na temporada: são as fontes de
        // jogadores para a barra lateral.
        public List<Time> Times { get; set; } = new();

        public List<Formacao> Formacoes { get; set; } = new();
        public int? FormacaoId { get; set; }

        public CreatorsArteViewModel Arte { get; } = new()
        {
            Ferramenta = "selecao", Titulo = "Minha seleção do campeonato",
        };

        public Formacao? Formacao => Formacoes.FirstOrDefault(f => f.Id == FormacaoId);
    }

    public class CreatorsTabelaViewModel
    {
        public List<Competicao> Competicoes { get; set; } = new();
        public int? CompeticaoId { get; set; }
        public Competicao? Competicao { get; set; }

        public List<int> Temporadas { get; set; } = new();
        public int Temporada { get; set; }

        // Painel montado pelo formato da competição (pontos corridos, grupos,
        // mata-mata ou fases declaradas) — o mesmo builder da tela interna.
        public Helpers.CompeticaoPainelBuilder.Painel Painel { get; set; } = new();
        public int TotalJogos { get; set; }

        public bool TemAlgoParaMostrar =>
            Painel.Fases.Any() || Painel.Classificacao.Any()
            || Painel.Grupos.Any() || Painel.FasesMataMata.Any();
    }

    // Corpo do POST /creators/simulador/tabela: a competição, a temporada e todos
    // os placares imaginados pelo visitante. Vai e volta a cada mudança porque na
    // área pública não há onde guardar palpite — ele vive no navegador.
    public class SimuladorPalpitesRequest
    {
        public int Competicao { get; set; }
        public int? Temporada { get; set; }
        public List<SimuladorPalpiteDto> Palpites { get; set; } = new();
    }

    public class SimuladorPalpiteDto
    {
        public int JogoId { get; set; }
        // Nulos = jogo sem palpite; o par incompleto é descartado.
        public int? Casa { get; set; }
        public int? Visitante { get; set; }
    }
}
