namespace ControleFutebolWeb.Models
{
    /// <summary>
    /// Jogador na lista de observação do usuário (/DiretorEsportivo/Observados). Guarda a
    /// nota e o valor do dia em que entrou, para mostrar se subiu ou caiu desde então.
    /// </summary>
    public class JogadorObservado
    {
        public const int MaximoComentario = 500;

        public int Id { get; set; }

        public int JogadorId { get; set; }
        public Jogador Jogador { get; set; } = null!;

        public string UsuarioId { get; set; } = "";
        public ApplicationUser Usuario { get; set; } = null!;

        public DateTime CriadoEm { get; set; }

        /// <summary>Nota por função (1 a 99); null se ele não tinha nota.</summary>
        public int? NotaInicial { get; set; }
        /// <summary>Em euros; null se o valor não era conhecido.</summary>
        public long? ValorInicial { get; set; }

        public string? Comentario { get; set; }
    }
}
