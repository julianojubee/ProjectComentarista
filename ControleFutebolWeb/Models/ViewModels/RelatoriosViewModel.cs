// ControleFutebolWeb/Models/ViewModels/RelatoriosViewModel.cs
using ControleFutebolWeb.Models;

namespace ControleFutebolWeb.Models.ViewModels
{
    // Base de comparação dos rankings individuais, no mesmo recorte que o
    // Sofascore chama de "Acumulado". Por90 é o padrão de scouting: sem ele um
    // reserva que entra aos 80' nunca aparece ao lado de quem joga os 90.
    public enum BaseEstatistica
    {
        Total,
        PorJogo,
        Por90
    }

    // Recorte de mando dos rankings individuais. O lado vem da escalação da
    // época, não do time atual do jogador — depois de uma transferência o time
    // atual apontaria para o lado errado nos jogos antigos.
    public enum MandoJogador
    {
        Todos,
        Casa,
        Fora
    }

    // ── ViewModel principal ──────────────────────────────────────────────────
    public class RelatoriosViewModel
    {
        // Filtro
        public List<int> CompeticaoIdsFiltro { get; set; } = new();
        public List<int> TimeIdsFiltro { get; set; } = new();
        public int? TemporadaFiltro { get; set; }
        public List<int> TemporadasDisponiveis { get; set; } = new();
        public bool IncluirNaoAnalisados { get; set; }
        // Aba "Estatísticas Jogadores": só lista jogadores com pelo menos esse número de jogos.
        // 1 = sem filtro (todo jogador com estatística já tem >= 1 jogo).
        public int MinJogos { get; set; } = 1;
        // Base e mando dos rankings individuais da aba "Estatísticas Jogadores".
        public BaseEstatistica BaseFiltro { get; set; } = BaseEstatistica.PorJogo;
        public MandoJogador MandoFiltro { get; set; } = MandoJogador.Todos;
        // true quando a competição filtrada é de seleções → exibe a seleção no lugar do clube
        public bool ExibirSelecao { get; set; }
        public List<Competicao> Competicoes { get; set; } = new();
        public List<Time> Times { get; set; } = new();

        // Totais gerais
        public int TotalJogos { get; set; }
        public int TotalGols { get; set; }
        public int TotalGolsContra { get; set; }
        public int TotalCartaoAmarelo { get; set; }
        public int TotalCartaoVermelho { get; set; }

        // Jogadores
        public List<RankingNotaItem> RankingNotas { get; set; } = new();
        public List<RankingNotaItem> RankingGoleiros { get; set; } = new();
        public List<RankingNotaItem> RankingDefensores { get; set; } = new();
        public List<RankingNotaItem> RankingMeias { get; set; } = new();
        public List<RankingNotaItem> RankingAtacantes { get; set; } = new();
        public List<JogadorEstatistica> Artilheiros { get; set; } = new();
        public List<JogadorEstatistica> GolsContraRanking { get; set; } = new();
        public List<JogadorEstatistica> Assistencias { get; set; } = new();
        public List<JogadorEstatistica> MaisPartidas { get; set; } = new();
        public List<JogadorEstatistica> MaisCartoesAmarelos { get; set; } = new();
        public List<JogadorEstatistica> MaisCartoesVermelhos { get; set; } = new();

        // Quem mais foi craque da partida (a coroa: maior nota do jogo) no recorte
        // filtrado — ver CraqueDaPartida.
        public List<JogadorEstatistica> CraquesDaPartida { get; set; } = new();

        // Times
        public List<TimeEstatistica> TimesGols { get; set; } = new();
        public List<TimeEstatistica> TimesVitorias { get; set; } = new();
        public List<TimeEstatistica> TimesMenosGolsSofridos { get; set; } = new();
        public List<TimeEstatistica> TimesAproveitamento { get; set; } = new();
        public List<TimeEstatistica> TimesMaisPontos { get; set; } = new();
        public List<TimeEstatistica> TimesVitoriasCasa { get; set; } = new();
        public List<TimeEstatistica> TimesVitoriasVisitante { get; set; } = new();

        // Rankings de estatísticas de jogo (por partida)
        public List<TimeStatJogo> TimesFinalizacoes { get; set; } = new();
        public List<TimeStatJogo> TimesFinalizacoesNoGol { get; set; } = new();
        public List<TimeStatJogo> TimesEscanteios { get; set; } = new();
        public List<TimeStatJogo> TimesPassesCertos { get; set; } = new();
        public List<TimeStatJogo> TimesPosseBola { get; set; } = new();
        public List<TimeStatJogo> TimesExpectedGoals { get; set; } = new();
        public List<TimeStatJogo> TimesGolsEvitados { get; set; } = new();

        // Demais chaves que a api-football já grava em Jogo.EstatisticasJson e que
        // não eram lidas — equivalem às abas Ataque/Distribuição/Disciplina/Goleiro
        // das estatísticas de seleção da FIFA.
        public List<TimeStatJogo> TimesChutesArea { get; set; } = new();
        public List<TimeStatJogo> TimesChutesForaArea { get; set; } = new();
        public List<TimeStatJogo> TimesPasses { get; set; } = new();
        public List<TimeStatJogo> TimesPrecisaoPasses { get; set; } = new();
        public List<TimeStatJogo> TimesDefesasGoleiro { get; set; } = new();
        public List<TimeStatJogo> TimesFaltas { get; set; } = new();
        public List<TimeStatJogo> TimesImpedimentos { get; set; } = new();

        // Rankings de estatísticas individuais de jogadores
        public List<RankingEstatJogador> RankImpedimentos { get; set; } = new();
        public List<RankingEstatJogador> RankFinalizacoesNoGol { get; set; } = new();
        public List<RankingEstatJogador> RankPassesChave { get; set; } = new();
        public List<RankingEstatJogador> RankPassesCertos { get; set; } = new();
        // Media = precisão em %, Total = passes certos no período.
        public List<RankingEstatJogador> RankPrecisaoPasses { get; set; } = new();
        public List<RankingEstatJogador> RankDesarmes { get; set; } = new();
        public List<RankingEstatJogador> RankBloqueios { get; set; } = new();
        public List<RankingEstatJogador> RankInterceptacoes { get; set; } = new();
        public List<RankingEstatJogador> RankDrilesCertos { get; set; } = new();
        public List<RankingEstatJogador> RankPenaltisDefendidos { get; set; } = new();
        public List<RankingEstatJogador> RankVezesCapitao { get; set; } = new();

        // Aba "Estatísticas Jogadores": cards com seletor de métrica.
        // MelhoresJogadores = acumulado no filtro; RecordesEmUmJogo = melhor marca
        // individual numa única partida.
        public List<MelhoresJogadoresMetrica> MelhoresJogadores { get; set; } = new();
        public List<RecordeJogoMetrica> RecordesEmUmJogo { get; set; } = new();

        // Extras
        public List<GolsPorRodada> GolsPorRodada { get; set; } = new();
        public List<MediaPosicao> MediasPorPosicao { get; set; } = new();

        // Estatísticas por competição
        public List<EstatisticaCompeticao> EstatisticasCompeticoes { get; set; } = new();

        // Match Up: só preenchido quando exatamente 2 times estão no filtro (TimeIdsFiltro.Count == 2).
        // MatchUpTime1 é o 1º time do filtro (fica na metade esquerda do campo), MatchUpTime2 o 2º (direita).
        public MatchUpTimeViewModel? MatchUpTime1 { get; set; }
        public MatchUpTimeViewModel? MatchUpTime2 { get; set; }

        // Seleção (melhor time): formação mais usada pelo filtro atual, com o
        // jogador de melhor nota em cada posição da formação.
        public SelecaoViewModel? Selecao { get; set; }
    }

    // ── Seleção: melhor XI conforme o filtro atual (competição/time/temporada) ──
    public class SelecaoViewModel
    {
        public Formacao Formacao { get; set; } = null!;
        public List<SelecaoSlotViewModel> Slots { get; set; } = new();
    }

    public class SelecaoSlotViewModel
    {
        public string NomePosicao { get; set; } = "";
        public double PosicaoX { get; set; }
        public double PosicaoY { get; set; }
        // null quando não há jogador (ranking) que case com a posição do slot
        public RankingNotaItem? Jogador { get; set; }
    }

    // ── Match Up: última escalação titular de um time, já com as coordenadas
    // transformadas para o campo único e compartilhado (dois times de frente
    // um para o outro, como numa escalação de transmissão de TV) ────────────
    public class MatchUpTimeViewModel
    {
        public Time Time { get; set; } = null!;
        // Jogo de onde a escalação foi extraída (o mais recente com titulares registrados)
        public Jogo? JogoOrigem { get; set; }
        // true = o time jogou em casa naquele jogo; false = jogou como visitante
        public bool JogoOrigemEhCasa { get; set; }
        public List<MatchUpJogadorViewModel> Escalacao { get; set; } = new();
        // Demais jogadores do elenco (fora da escalação titular exibida) — banco
        // lateral de onde dá para arrastar substituições na simulação.
        public List<Jogador> Elenco { get; set; } = new();
    }

    public class MatchUpJogadorViewModel
    {
        public Jogador Jogador { get; set; } = null!;
        // Coordenadas (% do campo do Match Up, 0-100) já transformadas para a
        // metade correta (esquerda/direita) e espelhadas quando necessário.
        public double PosicaoX { get; set; }
        public double PosicaoY { get; set; }
        // Texto original da posição (Escalacao.Posicao) — usado com PosicaoJogadorHelper.Sigla.
        public string? Posicao { get; set; }
    }

    // ── Item do ranking de notas (com métrica base-5 + resultado) ────────────
    public class RankingNotaItem
    {
        public Jogador Jogador { get; set; } = null!;
        /// <summary>Nota final clampada em [0, 10]</summary>
        public double NotaFinal { get; set; }
        /// <summary>Média das ações (pontos de avaliação / partidas)</summary>
        public double NotaBase { get; set; }
        /// <summary>Bônus médio de resultado (+1 vitória, -1 derrota, /partidas)</summary>
        public double BonusResultado { get; set; }
        public int Partidas { get; set; }
        public int Vitorias { get; set; }
        public int Derrotas { get; set; }
        public int Empates { get; set; }

        public string NotaLabel => NotaFinal switch
        {
            >= 8.5 => "Elite",
            >= 7.5 => "Ótimo",
            >= 6.5 => "Bom",
            >= 5.5 => "Regular",
            >= 4.5 => "Abaixo",
            _ => "Fraco"
        };

        public string NotaColor => NotaFinal switch
        {
            >= 8.5 => "#f59e0b",
            >= 7.5 => "#22c55e",
            >= 6.5 => "#3b82f6",
            >= 5.5 => "#6b7280",
            >= 4.5 => "#f97316",
            _ => "#ef4444"
        };
    }

    // ── Estatística genérica de jogador ──────────────────────────────────────
    public class JogadorEstatistica
    {
        public Jogador Jogador { get; set; } = null!;
        public int Valor { get; set; }
        public string Detalhe { get; set; } = "";
    }

    // ── Estatística de time ──────────────────────────────────────────────────
    public class TimeEstatistica
    {
        public Time Time { get; set; } = null!;
        public int Jogos { get; set; }
        public int Vitorias { get; set; }
        public int Empates { get; set; }
        public int Derrotas { get; set; }
        public int GolsPro { get; set; }
        public int GolsContra { get; set; }
        public int Pontos { get; set; }
        public int VitoriasCasa { get; set; }
        public int VitoriasVisitante { get; set; }
        public int SaldoGols => GolsPro - GolsContra;
        public double Aproveitamento =>
            Jogos > 0 ? Math.Round((Pontos / (double)(Jogos * 3)) * 100, 1) : 0;
    }

    // ── Gols por rodada ──────────────────────────────────────────────────────
    public class GolsPorRodada
    {
        public int Rodada { get; set; }
        public int TotalGols { get; set; }
        public int Jogos { get; set; }
        public double MediaGols => Jogos > 0 ? Math.Round((double)TotalGols / Jogos, 1) : 0;
    }

    // ── Média por posição ────────────────────────────────────────────────────
    public class MediaPosicao
    {
        public string Posicao { get; set; } = "";
        public double Media { get; set; }
        public int TotalJogadores { get; set; }
    }

    // ── Estatísticas de jogo por time (médias por partida) ───────────────────
    public class TimeStatJogo
    {
        public Time Time { get; set; } = null!;
        public int Jogos { get; set; }
        public double Valor { get; set; }
    }

    // ── "Melhores jogadores": um ranking acumulado por métrica selecionável ──
    public class MelhoresJogadoresMetrica
    {
        // Chave sem acento/espaço — usada no <select> e no id dos blocos da view.
        public string Chave { get; set; } = "";
        public string Nome { get; set; } = "";
        public List<MelhorJogadorItem> Itens { get; set; } = new();
    }

    public class MelhorJogadorItem
    {
        public Jogador Jogador { get; set; } = null!;
        public int Valor { get; set; }
        // Jogos com estatística importada; 0 quando a métrica veio só de gol/assistência.
        public int Partidas { get; set; }
        // Preenchido nas métricas de taxa ("% de vitórias"): é ele que ordena e
        // aparece; Valor fica com o numerador (vitórias).
        public double? Percentual { get; set; }
    }

    // ── "Recordes em um jogo": maiores marcas individuais numa única partida ─
    public class RecordeJogoMetrica
    {
        public string Chave { get; set; } = "";
        public string Nome { get; set; } = "";
        public List<RecordeJogoItem> Itens { get; set; } = new();
    }

    public class RecordeJogoItem
    {
        public Jogador Jogador { get; set; } = null!;
        public Jogo Jogo { get; set; } = null!;
        public int Valor { get; set; }
    }

    // ── Ranking de estatística individual de jogador ─────────────────────────
    public class RankingEstatJogador
    {
        public Jogador Jogador { get; set; } = null!;
        public int Partidas { get; set; }
        public double Media { get; set; }
        public int Total { get; set; }

        // Minutos somados no período; base do Por90 e o motivo de ele existir —
        // sem minutos não dá para comparar quem joga 90 com quem entra aos 80.
        public int Minutos { get; set; }
        public double Por90 { get; set; }

        public double Valor(BaseEstatistica b) => b switch
        {
            BaseEstatistica.Total => Total,
            BaseEstatistica.Por90 => Por90,
            _ => Media
        };
    }

    // ── Estatísticas por competição ──────────────────────────────────────────
    public class EstatisticaCompeticao
    {
        public Competicao Competicao { get; set; } = null!;
        public int TotalJogos { get; set; }
        public int JogosAnalisados { get; set; }
        public int TotalGols { get; set; }
        public int TotalGolsContra { get; set; }
        public int TotalCartaoAmarelo { get; set; }
        public int TotalCartaoVermelho { get; set; }
        public int VitoriasMandante { get; set; }
        public int VitoriasVisitante { get; set; }
        public int Empates { get; set; }
        public double MediaGolsPorJogo => TotalJogos > 0 ? Math.Round((double)(TotalGols + TotalGolsContra) / TotalJogos, 2) : 0;
        public double MediaCartoesPorJogo => TotalJogos > 0 ? Math.Round((double)(TotalCartaoAmarelo + TotalCartaoVermelho) / TotalJogos, 2) : 0;
        public double PctVitoriasMandante => TotalJogos > 0 ? Math.Round((double)VitoriasMandante / TotalJogos * 100, 1) : 0;
        public double PctVitoriasVisitante => TotalJogos > 0 ? Math.Round((double)VitoriasVisitante / TotalJogos * 100, 1) : 0;
        public double PctEmpates => TotalJogos > 0 ? Math.Round((double)Empates / TotalJogos * 100, 1) : 0;
        public string? ArtilheiroNome { get; set; }
        public int ArtilheiroId { get; set; }
        public string? ArtilheiroEscudoUrl { get; set; }
        public int ArtilheiroGols { get; set; }
        public string? AssistenteNome { get; set; }
        public int AssistenteId { get; set; }
        public string? AssistenteEscudoUrl { get; set; }
        public int AssistenciasTotal { get; set; }
        public string? TimeMaisVitorias { get; set; }
        public string? TimeMaisVitoriasEscudoUrl { get; set; }
        public int TimeMaisVitoriasQtd { get; set; }
        public string? JogoMaisGols { get; set; }
        public int JogoMaisGolsTotal { get; set; }
    }
}