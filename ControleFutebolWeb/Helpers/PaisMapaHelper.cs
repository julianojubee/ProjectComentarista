using System.Globalization;
using System.Text;

namespace ControleFutebolWeb.Helpers
{
    /// <summary>
    /// Liga os nomes de país do cadastro (Nacionalidade.Nome e Competicao.Regiao) ao
    /// código usado no mapa de /FutebolPeloMundo: ISO 3166 minúsculo, com o Reino Unido
    /// separado como no futebol (gb-eng, gb-sct, gb-wls, gb-nir).
    /// </summary>
    public static class PaisMapaHelper
    {
        // Nomes que existem no cadastro (ou podem vir da api-football) e o FlagHelper não conhece.
        private static readonly Dictionary<string, string> _extras = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Ucrânia"] = "ua",
            ["Andorra"] = "ad",
            ["San Marino"] = "sm",
            ["Liechtenstein"] = "li",
            ["Faroe Islands"] = "fo",
            ["Ilhas Faroé"] = "fo",
            ["Republic of Ireland"] = "ie",
            ["Países Baixos"] = "nl",
            ["Catar"] = "qa",
            ["Tchéquia"] = "cz",
            ["Central African Republic"] = "cf",
            ["República Centro-Africana"] = "cf",
            ["South Sudan"] = "ss",
            ["Sudão do Sul"] = "ss",
            ["Rwanda"] = "rw",
            ["Ruanda"] = "rw",
            ["Eritrea"] = "er",
            ["Eritreia"] = "er",
            ["Somalia"] = "so",
            ["Somália"] = "so",
            ["Bangladesh"] = "bd",
            ["Myanmar"] = "mm",
            ["Mianmar"] = "mm",
            ["Cambodia"] = "kh",
            ["Camboja"] = "kh",
            ["Laos"] = "la",
            ["Nepal"] = "np",
            ["Sri Lanka"] = "lk",
            ["Mongolia"] = "mn",
            ["Mongólia"] = "mn",
            ["Belize"] = "bz",
            ["Barbados"] = "bb",
            ["Antigua and Barbuda"] = "ag",
            ["Antígua e Barbuda"] = "ag",
            ["Saint Lucia"] = "lc",
            ["Santa Lúcia"] = "lc",
            ["São Tomé e Príncipe"] = "st",
            ["Lesotho"] = "ls",
            ["Lesoto"] = "ls",
            ["Mauritius"] = "mu",
        };

        // Torneio de vários países: não pertence a nenhum, mesmo quando o cadastro diz o
        // contrário (a Sul-Americana está com a região "Brasil" no banco dev).
        private static readonly string[] _internacionais =
        {
            "libertadores", "sul-americana", "sulamericana", "sudamericana", "champions league",
            "europa league", "conference league", "copa do mundo", "mundial", "eliminatorias",
            "eurocopa", "copa america", "nations league", "amistosos internacionais",
        };

        /// <summary>Código do país no mapa, ou null quando o nome não é de país conhecido.</summary>
        public static string? Codigo(string? nome)
        {
            var pais = RegiaoCompeticaoHelper.Normalizar(nome);
            if (pais == "") return null;
            if (_extras.TryGetValue(pais, out var codigo)) return codigo;

            // ".../h24/br.png" → "br": o FlagHelper já resolve o código de cada nome.
            var bandeira = FlagHelper.GetFlagImageUrl(pais);
            return bandeira == null ? null : Path.GetFileNameWithoutExtension(bandeira);
        }

        /// <summary>
        /// País em que a competição é disputada, ou null se ela é continental ou mundial.
        /// Vale a região do cadastro; quando ela traz o continente no lugar do país
        /// ("Bundesliga" em "Europa"), decide o nome.
        /// </summary>
        public static string? CodigoDaCompeticao(string nome, string? regiao, bool selecoes)
        {
            var chave = SemAcento(nome);
            if (selecoes || _internacionais.Any(chave.Contains)) return null;
            if (Codigo(regiao) is { } codigo) return codigo;
            if (chave == "bundesliga") return "de";
            if (chave.Contains("ucranian")) return "ua";
            if (chave.Contains("russo")) return "ru";
            return chave.Contains("do brasil") || chave.Contains("brasileir") ? "br" : null;
        }

        private static string SemAcento(string s) =>
            string.Concat(s.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD)
                .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));
    }
}
