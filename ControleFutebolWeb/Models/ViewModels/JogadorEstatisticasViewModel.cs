using ControleFutebolWeb.Helpers;

namespace ControleFutebolWeb.Models.ViewModels
{
    public class JogadorEstatisticasViewModel
    {
        public Jogador Jogador { get; set; }
        public double MediaNotas { get; set; }
        public int TotalJogos { get; set; }          // jogos analisados
        public int TotalJogosParticipados { get; set; } // total com escalação (inclui banco)
        public int TotalMinutos { get; set; }     // soma dos minutos das estatísticas importadas (respeita os filtros)

        /// <summary>
        /// Jogos em que entrou em campo — o "Jogos" do resumo. TotalJogosParticipados
        /// conta também as partidas em que ficou só no banco, e "30 jogos e 272 minutos"
        /// fazia parecer que ele jogava 9 minutos por partida.
        /// </summary>
        public int JogosEmCampo => NotasPorJogo?.Count(x => x.EntrouEmCampo) ?? 0;

        /// <summary>Minutos por jogo, só sobre os jogos que têm minutagem importada.</summary>
        public int? MinutosPorJogo
        {
            get
            {
                var comMinutos = NotasPorJogo?.Count(x => x.Minutos is > 0) ?? 0;
                return comMinutos > 0 ? (int)Math.Round((double)TotalMinutos / comMinutos) : null;
            }
        }
        /// <summary>Cor da camisa do clube ("#rrggbb"), para o topo da ficha. Null sem cor aproveitável.</summary>
        public string? CorDoClube { get; set; }

        /// <summary>Histórico do Transfermarkt, quando já foi buscado para este jogador.</summary>
        public HistoricoTransferencias? Transferencias { get; set; }
        public DateTime? TransferenciasEm { get; set; }

        public int TotalGols { get; set; }
        public int TotalAssistencias { get; set; }
        public List<NotaJogoItem> NotasPorJogo { get; set; }

        // Posições em que o jogador foi escalado (agregado das escalações do usuário).
        public List<PosicaoJogadaItem> PosicoesJogadas { get; set; } = new();

        // Um ponto (PosicaoX/Y) por jogo em que o jogador foi titular com coordenada
        // real salva — base do mapa de calor de posições (histórico completo, não só
        // o agregado por categoria de PosicoesJogadas).
        public List<PontoHeatmap> PontosHeatmap { get; set; } = new();

        // Médias por jogo a partir das estatísticas importadas (null = sem dados).
        public MediasPorJogo? Medias { get; set; }
    }

    // Uma posição ocupada pelo jogador: rótulo, nº de jogos, % e o ponto médio
    // no campinho (coordenadas % — mesmo sistema de Escalacao.PosicaoX/Y).
    public class PosicaoJogadaItem
    {
        public string Posicao { get; set; } = "";
        public int Jogos { get; set; }
        public double Pct { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
    }

    public class PontoHeatmap
    {
        public double X { get; set; }
        public double Y { get; set; }

        // 1.0 = posição titular salva na escalação do jogo; menor (ex.: 0.45) =
        // destino de seta de movimentação — mesmo critério do mapa de calor de
        // /Jogos/Analisar, pra pesar menos "lugares por onde passou".
        public double Peso { get; set; } = 1.0;
    }

    // Médias por jogo (estatísticas importadas da api-football). Os pares
    // "tentados/certos" viram donuts de aproveitamento na tela.
    public class MediasPorJogo
    {
        public int Jogos { get; set; }

        public double Passes { get; set; }
        public double PassesChave { get; set; }

        public double Finalizacoes { get; set; }
        public int FinalizacoesPct { get; set; }     // % no gol

        public double Dribles { get; set; }
        public int DriblesPct { get; set; }          // % certos

        public double Duelos { get; set; }
        public int DuelosPct { get; set; }           // % vencidos

        public double Desarmes { get; set; }
        public double Interceptacoes { get; set; }
        public double Bloqueios { get; set; }
        public double Defesas { get; set; }          // relevante para goleiros

        public double FaltasSofridas { get; set; }
        public double FaltasCometidas { get; set; }

        // Catálogo de métricas já ordenado do melhor para o pior desempenho do
        // jogador (ver JogadoresController.MontarMetricas). A tela usa as 3
        // primeiras como donuts de destaque e o restante como chips — assim um
        // zagueiro mostra desarmes/interceptações no lugar de dribles.
        // Só é preenchido na tela de estatísticas do jogador.
        public List<MetricaJogador> Metricas { get; set; } = new();
    }

    // Uma métrica do jogador com o desempenho já normalizado (0 a 1) contra uma
    // referência de "nível de destaque", pra permitir comparar coisas de
    // naturezas diferentes (ex.: 2,8 desarmes/jogo vs. 62% de duelos vencidos).
    public class MetricaJogador
    {
        public string Rotulo { get; set; } = "";
        public string Cor { get; set; } = "";

        public double Media { get; set; }            // média por jogo
        public int? Pct { get; set; }                // aproveitamento (null = métrica só de volume)
        public string SufixoPct { get; set; } = "";  // ex.: "% no gol", "% certos"

        public int PreenchimentoPct { get; set; }    // quanto do anel fica pintado (0-100)
        public double Score { get; set; }            // 0 a 1 — só pra ordenar
    }

    public class NotaJogoItem
    {
        public Jogo Jogo { get; set; }
        public bool Analisado { get; set; }          // false = sem nota, só participou
        public double Nota { get; set; }
        public string Comentario { get; set; }
        public string? Posicao { get; set; }         // posição escalada nesse jogo (fase INICIAL, ou FINAL se só entrou depois)
        public int? Minutos { get; set; }            // minutos jogados (só quando há estatística importada)

        /// <summary>
        /// Entrou em campo neste jogo: tem minutos, ou (sem estatística importada) foi
        /// escalado numa posição ou recebeu nota. Fica de fora quem só estava no banco
        /// — o histórico lista toda partida com escalação, inclusive essas.
        /// </summary>
        public bool EntrouEmCampo => Minutos is int m
            ? m > 0
            : !string.IsNullOrWhiteSpace(Posicao) || Analisado;
        public int Gols { get; set; }
        public int Assistencias { get; set; }
        public int Cartoes { get; set; }
        public string Resultado { get; set; }        // "V", "E", "D", "?" (sem placar)

        // Levou a coroa de craque da partida neste jogo (maior nota do jogo na régua
        // do usuário) — ver CraqueDaPartida.
        public bool Craque { get; set; }

        // De que lado o jogador estava NESTE jogo (da escalação da época, não do
        // time atual — após uma transferência o time atual inverteria o histórico).
        public bool IsCasa { get; set; }
        public double BonusResultado { get; set; }
        public double NotaFinal { get; set; }
        public List<Notadetalhe> Detalhes { get; set; } = new();
        public int GolsPro { get; set; }
        public int GolsContra { get; set; }
        public double NotaBaseFixa { get; set; }     // peso inicial do usuário (padrão 4.0) — ponto de partida da nota

        // Parcelas do cálculo (pisos e bônus aplicados sobre "base + ações"), para a
        // tela conseguir mostrar a composição da nota. Só preenchida em nota calculada.
        public CriteriosNotaHelper.ComposicaoNota Composicao { get; set; }
        public bool OrigemManual { get; set; }       // true = nota dada por um analista
        public double? NotaManual { get; set; }      // nota final informada manualmente (override)

        // Observações marcadas com a tag "Jogador" (ObservacaoJogoTag) para esse jogo.
        public List<string> ObservacoesJogador { get; set; } = new();
    }
}
