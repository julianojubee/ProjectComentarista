namespace ControleFutebolWeb.Helpers
{
    /// <summary>
    /// Separa futebol masculino do feminino pelo nome, já que nem Competicao nem
    /// Jogador têm campo de gênero. Os nomes seguem um padrão estável: competições
    /// "Brasileirão Feminino", "Libertadores Feminina", "Champions League Women";
    /// times da api-football com sufixo " W" ("Flamengo W"), seleções "Brasil Feminino"
    /// e times da FIFA marcados com "(F)".
    /// </summary>
    public static class ModalidadeHelper
    {
        public const string Masculino = "M";
        public const string Feminino = "F";

        /// <summary>"M", "F" ou null (todas), aceitando também o nome por extenso.</summary>
        public static string? Normalizar(string? modalidade) =>
            modalidade?.Trim().ToUpperInvariant() switch
            {
                "M" or "MASCULINO" => Masculino,
                "F" or "FEMININO" => Feminino,
                _ => null,
            };

        public static bool CompeticaoFeminina(string? nome) =>
            !string.IsNullOrWhiteSpace(nome) && (
                nome.Contains("Feminin", StringComparison.OrdinalIgnoreCase) ||
                nome.Contains("Women", StringComparison.OrdinalIgnoreCase) ||
                nome.Contains(" Fem ", StringComparison.OrdinalIgnoreCase) ||
                nome.EndsWith(" Fem", StringComparison.OrdinalIgnoreCase));

        public static bool TimeFeminino(string? nome) =>
            !string.IsNullOrWhiteSpace(nome) && (
                nome.TrimEnd().EndsWith(" W", StringComparison.Ordinal) ||
                nome.Contains("(F)", StringComparison.Ordinal) ||
                CompeticaoFeminina(nome));
    }
}
