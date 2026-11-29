using System.ComponentModel.DataAnnotations;

namespace ControleFutebolWeb.Models.ViewModels
{
    // Formulário público de cadastro (/Account/Cadastro). CPF, CEP e telefone
    // chegam com máscara; o controller valida e guarda só os dígitos.
    public class CadastroViewModel
    {
        [Required(ErrorMessage = "Informe seu nome completo.")]
        [StringLength(100, ErrorMessage = "Nome muito longo (máximo 100 caracteres).")]
        public string Nome { get; set; } = "";

        [Required(ErrorMessage = "Informe o CPF.")]
        public string Cpf { get; set; } = "";

        [Required(ErrorMessage = "Informe a data de nascimento.")]
        [DataType(DataType.Date)]
        public DateTime? DataNascimento { get; set; }

        [Required(ErrorMessage = "Informe o e-mail.")]
        [EmailAddress(ErrorMessage = "E-mail inválido.")]
        [StringLength(150)]
        public string Email { get; set; } = "";

        [Required(ErrorMessage = "Informe o celular.")]
        public string Telefone { get; set; } = "";

        [Required(ErrorMessage = "Escolha um login.")]
        [RegularExpression(@"^[a-zA-Z0-9._-]{3,30}$",
            ErrorMessage = "O login deve ter de 3 a 30 caracteres: letras sem acento, números, ponto, hífen ou sublinhado.")]
        public string UserName { get; set; } = "";

        [Required(ErrorMessage = "Crie uma senha.")]
        [DataType(DataType.Password)]
        public string Senha { get; set; } = "";

        [Required(ErrorMessage = "Repita a senha.")]
        [DataType(DataType.Password)]
        [Compare(nameof(Senha), ErrorMessage = "As senhas não conferem.")]
        public string ConfirmarSenha { get; set; } = "";

        [Required(ErrorMessage = "Informe o CEP.")]
        public string Cep { get; set; } = "";

        [Required(ErrorMessage = "Informe o endereço.")]
        [StringLength(150)]
        public string Logradouro { get; set; } = "";

        [Required(ErrorMessage = "Informe o número.")]
        [StringLength(20)]
        public string NumeroEndereco { get; set; } = "";

        [StringLength(60)]
        public string? Complemento { get; set; }

        [Required(ErrorMessage = "Informe o bairro.")]
        [StringLength(80)]
        public string Bairro { get; set; } = "";

        [Required(ErrorMessage = "Informe a cidade.")]
        [StringLength(80)]
        public string Cidade { get; set; } = "";

        [Required(ErrorMessage = "Informe o estado.")]
        public string Uf { get; set; } = "";

        [Range(typeof(bool), "true", "true", ErrorMessage = "Para continuar, aceite os termos de uso.")]
        public bool AceitoTermos { get; set; }

        // Armadilha para robô: campo escondido que gente de verdade não preenche.
        public string? Site { get; set; }
    }
}
