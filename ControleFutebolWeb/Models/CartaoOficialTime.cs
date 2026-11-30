namespace ControleFutebolWeb.Models
{
    /// <summary>
    /// Total de cartões de um time numa competição/temporada segundo a entidade
    /// organizadora (hoje: a tabela pública da CBF, colunas CA e CV).
    ///
    /// Existe porque a tabela Cartoes vem da api-football e só tem cartões de
    /// jogadores, com falhas e sobras: a CBF conta também técnico e comissão e é
    /// ela que vale para o desempate (Brasileirão, critérios 5 e 6). Quando há linha
    /// aqui, o desempate usa este total no lugar da soma dos cartões dos jogos até
    /// <see cref="Rodada"/> (ver DadosDesempate.Construir).
    /// </summary>
    public class CartaoOficialTime
    {
        public int Id { get; set; }

        public int CompeticaoId { get; set; }
        public Competicao Competicao { get; set; } = null!;

        public int Temporada { get; set; }

        public int TimeId { get; set; }
        public Time Time { get; set; } = null!;

        public int Amarelos { get; set; }
        public int Vermelhos { get; set; }

        /// <summary>Última rodada que a fonte já tinha contabilizado (null = desconhecida).</summary>
        public int? Rodada { get; set; }

        /// <summary>Código do clube na fonte (cod_time da CBF), para conferência.</summary>
        public string? CodigoFonte { get; set; }

        public string Fonte { get; set; } = "CBF";
        public DateTime AtualizadoEm { get; set; }
    }
}
