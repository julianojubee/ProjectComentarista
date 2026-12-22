namespace ControleFutebolWeb.Helpers
{
    /// <summary>
    /// Observação de um time sem o texto: o bastante para escolher as mais recentes da
    /// tela /Infos. <c>DoJogo</c> separa as da análise de jogo (ObservacaoJogoTag) das
    /// anotações do clube (AnotacaoTime): são tabelas diferentes e os ids se repetem.
    /// </summary>
    public record InfoTime(int Id, int TimeId, bool DoJogo, string Tipo, DateTime Data, int Ordem = 0);

    public static class InfosHelper
    {
        public const string DoJogo = "Do jogo";
        public const string SemCategoria = "Sem categoria";

        /// <summary>Tipos do filtro "Mostrar", na ordem da tela.</summary>
        public static readonly string[] Tipos =
            { "Sondagem", "Informação", "Curiosidade", "Demissão", DoJogo, SemCategoria };

        /// <summary>Tipo da anotação no filtro; categoria vazia ou desconhecida é "Sem categoria".</summary>
        public static string TipoDaCategoria(string? categoria) =>
            categoria != DoJogo && Tipos.Contains(categoria) ? categoria! : SemCategoria;

        /// <summary>Só os tipos conhecidos; nenhum escolhido vale por todos.</summary>
        public static HashSet<string> TiposValidos(IEnumerable<string>? escolhidos)
        {
            var validos = (escolhidos ?? []).Where(t => Tipos.Contains(t)).ToHashSet();
            return validos.Count > 0 ? validos : Tipos.ToHashSet();
        }

        /// <summary>As <paramref name="quantidade"/> observações mais recentes de cada time, só dos tipos pedidos.</summary>
        public static Dictionary<int, List<InfoTime>> MaisRecentes(IEnumerable<InfoTime> infos,
            IReadOnlySet<string> tipos, int quantidade) =>
            infos.Where(i => tipos.Contains(i.Tipo))
                .GroupBy(i => i.TimeId)
                .ToDictionary(g => g.Key, g => g
                    .OrderByDescending(i => i.Data).ThenByDescending(i => i.Ordem).ThenByDescending(i => i.Id)
                    .Take(quantidade)
                    .ToList());
    }
}
