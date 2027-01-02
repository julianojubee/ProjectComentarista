using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace ControleFutebolWeb.Models
{
    public class Jogador
    {
        public int Id { get; set; }

        public string Nome { get; set; } = string.Empty;
        public string? PrimeiroNome { get; set; }
        public string? UltimoNome { get; set; }

        public string NomeExibicao =>
            (!string.IsNullOrWhiteSpace(PrimeiroNome) && !string.IsNullOrWhiteSpace(UltimoNome))
                ? $"{PrimeiroNome} {UltimoNome}"
                : Nome;

        public string Posicao { get; set; } = string.Empty;

        // Data de Nascimento (null = não informada)
        public DateTime? DataNascimento { get; set; }

        // Idade calculada dinamicamente (baseada na DataNascimento)
        public int Idade
        {
            get
            {
                if (!DataNascimento.HasValue) return 0;
                // Falecido: a idade para na data do falecimento. Sem essa data não há
                // idade para mostrar (0 é "não informada"), senão ele faria aniversário.
                if (Falecido && FalecidoEm == null) return 0;
                var hoje = Falecido ? FalecidoEm!.Value.ToDateTime(TimeOnly.MinValue) : DateTime.Today;
                var idade = hoje.Year - DataNascimento.Value.Year;
                if (DataNascimento.Value.Date > hoje.AddYears(-idade)) idade--;
                return idade;
            }
        }

        // 🔹 Novo campo: Idade extraída do Transfermarkt
        public int? IdadeTransfermarkt { get; set; }

        // 🔹 Novo campo: Flag para indicar se já foi atualizado
        public bool Atualizado { get; set; } = false;

        // 🔹 Novo campo: ID de origem da API/JSON

        public long? IdApi { get; set; }

        /// <summary>
        /// Id deste jogador no FotMob, quando conhecido. Só serve para abrir as
        /// estatísticas avançadas (ver FotMobPerfilService) — nenhum dado do FotMob é
        /// gravado a partir dele.
        ///
        /// NÃO é descoberto por busca: o nome completo do nosso cadastro não acha nada
        /// lá ("Edmilson Junior Paulo da Silva" devolve zero resultados) e o nome curto
        /// devolve homônimos. Ele nasce como subproduto da importação de estatísticas:
        /// FotMobService já casa jogador por nome E camisa dentro do elenco daquela
        /// partida — umas duas dezenas de candidatos, não o mundo inteiro —, e é esse
        /// casamento, já conferido, que fica guardado aqui.
        ///
        /// Null = jogador que ainda não apareceu em nenhum jogo importado do FotMob.
        /// </summary>
        public long? IdFotMob { get; set; }

        public int? NumeroCamisa { get; set; }

        public int? NacionalidadeId { get; set; }
        public Nacionalidade? Nacionalidade { get; set; }
        [ValidateNever]   // <- evita erro de ModelState

        public int TimeId { get; set; }
        [ValidateNever]   // <- evita erro de ModelState
        public Time Time { get; set; } = null!;

        // Seleção nacional (opcional) — permite que um jogador de clube
        // também seja utilizado em jogos de seleção sem criar cadastro duplicado.
        public int? SelecaoId { get; set; }
        [ValidateNever]
        public Time? Selecao { get; set; }

        public DateTime DtInc { get; set; }
        public DateTime? DtAlt { get; set; }

        // Altura em centímetros e peso em quilos (buscados via api-football).
        public int? Altura { get; set; }
        public int? Peso { get; set; }

        public string? FotoUrl { get; set; }
        [Column("linktransfermarket")]
        public string? LinkTransfermarket { get; set; }
        public string? Observacoes { get; set; }

        // Jogador que encerrou a carreira (marcado à mão em /Jogadores/Estatisticas →
        // "Transferências" → "Aposentou"). O TimeId continua apontando para o último
        // clube — o histórico de jogos e escalações depende dele —, essa flag é só o
        // estado atual, para não ficar parecendo que ele ainda defende aquele clube.
        public bool Aposentado { get; set; } = false;
        public DateTime? AposentadoEm { get; set; }

        // Jogador falecido (marcado pelo admin no cadastro). Ele continua nos jogos que
        // disputou e a página dele fica no ar, mas deixa de ser oferecido em escalações,
        // relatórios, rankings e buscas — o filtro é o SemFalecidos(), de
        // JogadorFalecidoHelper. Nenhuma importação grava nem limpa estes campos.
        public bool Falecido { get; set; } = false;
        /// <summary>Data do falecimento, quando informada.</summary>
        public DateOnly? FalecidoEm { get; set; }

        // Quando o cadastro foi sincronizado com o perfil do FotMob (botão da tela de
        // estatísticas avançadas, ou nome trocado ao completar a altura). Preenchido,
        // a importação de jogos não sobrescreve mais nome, foto, altura, nascimento e
        // nacionalidade — o FotMob passa a ser a fonte desses dados.
        public DateTime? SincronizadoFotMobEm { get; set; }

        // Vínculo com o clube, lido do elenco do time no Transfermarkt pela
        // ferramenta AtualizadorTransfermarkt, fora do site. Nem a api-football
        // nem o FotMob (que hoje exige autenticação) entregam o fim do contrato.
        // IdTransfermarkt é o id do jogador lá (/profil/spieler/{id}); guardado para
        // a próxima atualização casar direto, sem depender de nome e nascimento.
        public long? IdTransfermarkt { get; set; }
        public DateOnly? ContratoAte { get; set; }
        public DateOnly? NoClubeDesde { get; set; }
        /// <summary>Clube que emprestou o jogador ao time atual; aí ContratoAte é o fim do empréstimo.</summary>
        public string? EmprestadoPor { get; set; }
        /// <summary>Id desse clube no Transfermarkt, para o escudo.</summary>
        public int? EmprestadoPorId { get; set; }
        /// <summary>Valor de mercado no Transfermarkt, em euros.</summary>
        public long? ValorMercado { get; set; }
        public DateTime? ContratoAtualizadoEm { get; set; }

        /// <summary>
        /// Posição principal no Transfermarkt, com os nomes de PosicaoDetalhadaHelper
        /// ("Volante", "Meia Central", "Ponta Direita"...). Separada de Posicao, que sai
        /// das escalações e muitas vezes é só "Meia" ou "Atacante". Null = não lida.
        /// </summary>
        public string? PosicaoDetalhada { get; set; }

    }
}