namespace ControleFutebolWeb.Models.ViewModels
{
    /// <summary>O que o mapa precisa para colorir um país; o resto vem ao abrir o popup.</summary>
    public sealed record PaisNoMapa(int Competicoes, int Jogadores, bool Historico);

    public sealed record CompeticaoInternacional(int Id, string Nome);

    public sealed record FutebolPeloMundoViewModel(
        IReadOnlyDictionary<string, PaisNoMapa> Paises,
        IReadOnlyList<CompeticaoInternacional> Internacionais);

    /// <summary>Conteúdo do popup de um país.</summary>
    public sealed record PaisDetalheViewModel(
        IReadOnlyList<TorneioDoPais> Torneios,
        IReadOnlyList<CompeticaoDoPais> Competicoes,
        int OutrasCompeticoes,
        IReadOnlyList<JogadorDoPais> Jogadores,
        int TotalJogadores)
    {
        public static readonly PaisDetalheViewModel Vazio = new([], [], 0, [], 0);

        public bool SemDados => Torneios.Count == 0 && Competicoes.Count == 0 && TotalJogadores == 0;
    }

    public sealed record TorneioDoPais(string Nome, int[] Sedes, int[] Futuras, int[] Titulos);

    public sealed record CompeticaoDoPais(
        int Id, string Nome, string? LogoUrl, int TemporadaAtual, string Temporada, string? Campeao,
        int? ArtilheiroId, string? Artilheiro, int GolsArtilheiro);

    public sealed record JogadorDoPais(
        int Id, string Nome, string? FotoUrl, string Time, double Nota, int Jogos, int Gols);
}
