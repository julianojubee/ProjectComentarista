using ControleFutebolWeb.Models;

namespace ControleFutebolWeb.Helpers
{
    /// <summary>
    /// Posição principal do Transfermarkt (Jogador.PosicaoDetalhada) e a função que a
    /// nota por função usa para escolher o grupo de comparação.
    ///
    /// As funções são as de PerfilJogadorService.OrdemRoles mais "MC": o meio-campista
    /// central não é nem volante nem armador, e comparado com qualquer um dos dois
    /// grupos sairia com nota errada.
    /// </summary>
    public static class PosicaoDetalhadaHelper
    {
        // Rótulo do site, normalizado → (nome gravado, função). "Meio-Campo", "Atacante"
        // e "Defensores" também aparecem lá, mas não dizem a função: ficam de fora.
        private static readonly Dictionary<string, (string Nome, string Funcao)> Transfermarkt =
            new (string Rotulo, string Nome, string Funcao)[]
            {
                ("Goleiro", "Goleiro", "GOL"),
                ("Zagueiro", "Zagueiro", "ZAG"),
                ("Lateral Dir.", "Lateral Direito", "LAT"),
                ("Lateral Esq.", "Lateral Esquerdo", "LAT"),
                ("Volante", "Volante", "VOL"),
                ("Meia Central", "Meia Central", "MC"),
                ("Meia Ofensivo", "Meia Ofensivo", "MEI"),
                // Lá é o homem de lado da linha de quatro, não o meia por dentro.
                ("Meia Direita", "Meia Direita", "PON"),
                ("Meia Esquerda", "Meia Esquerda", "PON"),
                ("Ponta-Direita", "Ponta Direita", "PON"),
                ("Ponta-Esquerda", "Ponta Esquerda", "PON"),
                ("Seg. Atacante", "Segundo Atacante", "ATA"),
                ("Centroavante", "Centroavante", "ATA"),
            }.ToDictionary(x => Chave(x.Rotulo), x => (x.Nome, x.Funcao));

        private static readonly Dictionary<string, string> FuncaoPorNome =
            Transfermarkt.Values.ToDictionary(x => x.Nome, x => x.Funcao);

        private static string Chave(string s) =>
            string.Concat(s.Where(char.IsLetter)).ToLowerInvariant();

        /// <summary>Nome gravado para o rótulo do Transfermarkt; null se ele for genérico ou desconhecido.</summary>
        public static string? DoTransfermarkt(string? rotulo) =>
            rotulo != null && Transfermarkt.TryGetValue(Chave(rotulo), out var p) ? p.Nome : null;

        /// <summary>Lado em que joga ('E' ou 'D'), pela mesma posição que dá a função; null se ela não diz.</summary>
        public static char? Lado(Jogador j)
        {
            var posicao = j.PosicaoDetalhada ?? (j.Posicao ?? "").Split('/')[0];
            return posicao.Contains("Esquerd") ? 'E' : posicao.Contains("Direit") ? 'D' : null;
        }

        /// <summary>
        /// Função do jogador: a da posição detalhada ou, sem ela, a da posição das
        /// escalações quando é específica. Null para "Meia", "Defensor" e "Atacante":
        /// chutar poria um volante para ser medido como armador.
        /// </summary>
        public static string? Funcao(Jogador j)
        {
            if (j.PosicaoDetalhada != null && FuncaoPorNome.TryGetValue(j.PosicaoDetalhada, out var funcao)) return funcao;

            // A primeira é a mais frequente (ver PosicaoJogadorHelper.RecalcularAsync).
            var principal = (j.Posicao ?? "").Split('/')[0].Trim().ToLowerInvariant();
            if (principal.StartsWith("goleiro")) return "GOL";
            if (principal.StartsWith("zagueiro")) return "ZAG";
            if (principal.StartsWith("lateral") || principal.StartsWith("ala ")) return "LAT";
            if (principal.StartsWith("volante")) return "VOL";
            if (principal.StartsWith("meia ofensiv")) return "MEI";
            // Nas nossas formações, "Meia Direita/Esquerda/Central" é o meia por dentro.
            if (principal.StartsWith("meia ")) return "MC";
            if (principal.StartsWith("ponta")) return "PON";
            if (principal.StartsWith("centroavante")) return "ATA";
            return null;
        }
    }
}
