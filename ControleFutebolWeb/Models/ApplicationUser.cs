using Microsoft.AspNetCore.Identity;

namespace ControleFutebolWeb.Models
{
    public class ApplicationUser : IdentityUser
    {
        public string Nome { get; set; } = string.Empty;
        public bool IsAdmin { get; set; } = false;

        // Autor do blog público (/blog/admin). Marcado pelo admin na tela de
        // usuários. Admin sempre pode escrever, independente desta flag
        // (ver política "BlogEscrever" em Program.cs / BlogAutorHandler).
        public bool EhAutorBlog { get; set; } = false;

        // Atualizado a cada requisição autenticada (ver AtividadeUsuarioFilter),
        // com throttling de 1 min para não martelar o banco a cada clique.
        public DateTime? UltimoAcesso { get; set; }

        // Controle de cobrança manual (ver PagamentosController/AssinaturaFilter).
        // null = usuário sem cobrança (nunca é bloqueado). Com valor, o acesso é
        // bloqueado quando a data (ancorada ao meio-dia UTC) fica no passado.
        // Admins nunca são bloqueados, independente deste campo.
        public DateTime? AcessoPagoAte { get; set; }

        // Valor da mensalidade deste usuário (usado no QR PIX da tela de bloqueio
        // e como sugestão ao registrar pagamento). null = usa Pix:ValorPadrao.
        public decimal? ValorMensalidade { get; set; }

        // Módulos contratados. Quem já existia fica com Analise (o sistema de
        // hoje) pelo default da coluna; admin ignora e acessa tudo.
        public Campeonatos.ModuloSistema Modulos { get; set; } = Campeonatos.ModuloSistema.Analise;

        // ── Cadastro público (/Account/Cadastro) ──────────────────────────
        // Conta criada pelo próprio visitante fica "sob análise" até o admin
        // confirmar o PIX e ativar (Account/AtivarCadastro). Enquanto isso o
        // AssinaturaFilter só deixa ver /Account/AguardandoPagamento.
        // Quem foi criado pelo admin (ou já existia) fica com false.
        public bool CadastroPendente { get; set; } = false;
        public DateTime? DataCadastro { get; set; }

        // Instante (UTC) em que o admin confirmou o PIX e liberou a conta. Abre a
        // garantia de 7 dias (ver GarantiaAssinatura): até lá o próprio cliente
        // cancela em /Account/MinhaAssinatura e o valor é devolvido.
        public DateTime? DataAtivacao { get; set; }

        // Cliente cancelou pela garantia: o acesso acaba na hora e o
        // AssinaturaFilter só deixa ver /Account/AssinaturaCancelada.
        public DateTime? CanceladoEm { get; set; }

        // CPF só com dígitos (11). Único quando informado (índice filtrado).
        public string? Cpf { get; set; }
        public DateTime? DataNascimento { get; set; }
        public string? Telefone { get; set; }

        public string? Cep { get; set; }
        public string? Logradouro { get; set; }
        public string? NumeroEndereco { get; set; }
        public string? Complemento { get; set; }
        public string? Bairro { get; set; }
        public string? Cidade { get; set; }
        public string? Uf { get; set; }
    }
}
