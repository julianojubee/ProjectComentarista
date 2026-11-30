namespace ControleFutebolWeb.Models
{
    // Pedido de cancelamento dentro da garantia de 7 dias. O PIX da assinatura
    // é estático (sem gateway), então a devolução é feita pelo admin no banco
    // ("devolver PIX" na transação recebida, ou para a chave informada aqui) e
    // confirmada em /Account/Usuarios, o que avisa o cliente por e-mail.
    public class CancelamentoAssinatura
    {
        public int Id { get; set; }

        public string UsuarioId { get; set; } = "";
        public ApplicationUser Usuario { get; set; } = null!;

        public DateTime DataSolicitacao { get; set; }

        // Soma dos pagamentos lançados desde a ativação (normalmente só o PIX
        // da ativação): é o que precisa voltar para o cliente.
        public decimal Valor { get; set; }

        // Opcional: sem chave, o admin devolve para a conta de origem do PIX.
        public string? ChavePix { get; set; }
        public string? Motivo { get; set; }

        public DateTime? DevolvidoEm { get; set; }
        public string? DevolvidoPor { get; set; }
    }

    // Regras da garantia num lugar só (controller, views e e-mails).
    public static class GarantiaAssinatura
    {
        public const int Dias = 7;

        public static DateTime? PrazoAte(ApplicationUser u) => u.DataAtivacao?.AddDays(Dias);

        // Cliente comum, ativado pelo cadastro público, ainda não cancelou e o
        // pedido chega antes de completar 7 dias (168 h) da ativação.
        public static bool PodeCancelar(ApplicationUser u, DateTime agoraUtc) =>
            !u.IsAdmin && u.CanceladoEm == null && !u.CadastroPendente &&
            u.DataAtivacao.HasValue && agoraUtc <= u.DataAtivacao.Value.AddDays(Dias);

        // Datas guardadas em UTC; o cliente lê no horário de Brasília.
        public static DateTime Brasilia(DateTime utc) => utc.AddHours(-3);
    }
}
