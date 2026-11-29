namespace ControleFutebolWeb.Helpers
{
    // CPF, CEP e telefone do cadastro público: o formulário aceita com ou sem
    // máscara, e o banco guarda só os dígitos.
    public static class DocumentoHelper
    {
        public static string SoDigitos(string? texto) =>
            new((texto ?? "").Where(char.IsDigit).ToArray());

        // Dígitos verificadores do CPF (módulo 11). Rejeita sequências repetidas
        // (000.000.000-00, 111...), que passam na conta mas não existem.
        public static bool CpfValido(string? cpf)
        {
            var d = SoDigitos(cpf);
            if (d.Length != 11 || d.Distinct().Count() == 1) return false;

            int Digito(int tamanho)
            {
                var soma = 0;
                for (int i = 0; i < tamanho; i++)
                    soma += (d[i] - '0') * (tamanho + 1 - i);
                var resto = soma % 11;
                return resto < 2 ? 0 : 11 - resto;
            }

            return Digito(9) == d[9] - '0' && Digito(10) == d[10] - '0';
        }

        public static string FormatarCpf(string? cpf)
        {
            var d = SoDigitos(cpf);
            return d.Length == 11 ? $"{d[..3]}.{d[3..6]}.{d[6..9]}-{d[9..]}" : cpf ?? "";
        }

        public static string FormatarTelefone(string? telefone)
        {
            var d = SoDigitos(telefone);
            return d.Length switch
            {
                11 => $"({d[..2]}) {d[2..7]}-{d[7..]}",
                10 => $"({d[..2]}) {d[2..6]}-{d[6..]}",
                _ => telefone ?? ""
            };
        }

        public static string FormatarCep(string? cep)
        {
            var d = SoDigitos(cep);
            return d.Length == 8 ? $"{d[..5]}-{d[5..]}" : cep ?? "";
        }

        public static readonly string[] Ufs =
        {
            "AC", "AL", "AP", "AM", "BA", "CE", "DF", "ES", "GO", "MA", "MT", "MS", "MG", "PA",
            "PB", "PR", "PE", "PI", "RJ", "RN", "RS", "RO", "RR", "SC", "SP", "SE", "TO"
        };
    }
}
