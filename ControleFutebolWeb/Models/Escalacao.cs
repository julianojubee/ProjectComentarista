using ControleFutebolWeb.Models;
namespace ControleFutebolWeb.Models
{
    public class Escalacao
        {
            public int Id { get; set; }
            public int JogoId { get; set; }
            public Jogo Jogo { get; set; }

            public int? JogadorId { get; set; }
            public Jogador Jogador { get; set; }

            public bool Titular { get; set; }
            public string? Posicao { get; set; }

            public bool IsTimeCasa { get; set; } // true = casa, false = visitante

            // Novas propriedades para posição no campo
            public double PosicaoX { get; set; }
            public double PosicaoY { get; set; }

            // INICIAL | FINAL
            public string FaseEscalacao { get; set; } = "INICIAL";

            // De onde veio esta escalação, quando ela foi importada — ver
            // FonteEscalacao. Preenchido só nas linhas compartilhadas (UsuarioId
            // null; a exceção é LimpaPeloUsuario); null significa origem desconhecida ou escalação montada pela
            // tela, e é o que faz o selo da análise pedir conferência.
            public string? Fonte { get; set; }

            public string? UsuarioId { get; set; }
            public ApplicationUser? Usuario { get; set; }

            // Setas de movimentação do jogador no campinho tático.
            public ICollection<EscalacaoSeta> Setas { get; set; } = new List<EscalacaoSeta>();
        }
}
