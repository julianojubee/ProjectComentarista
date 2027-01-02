using ControleFutebolWeb.Models;

namespace ControleFutebolWeb.Helpers
{
    public enum PrioridadeReforco
    {
        /// <summary>Nota, com alguma vantagem para quem é mais novo e mais barato.</summary>
        Equilibrado,
        /// <summary>Só a nota de hoje.</summary>
        ProntoParaJogar,
        /// <summary>Até 23 anos.</summary>
        Promessa,
        /// <summary>Gastar pouco do orçamento pesa bastante.</summary>
        CustoBeneficio,
    }

    /// <summary>
    /// Diretor esportivo: onde o elenco é mais fraco e quem cabe no orçamento para
    /// melhorar. Regras fixas sobre a nota por função (<see cref="NotaFuncaoHelper"/>);
    /// aqui fica só a conta, sem banco.
    /// </summary>
    public static class DiretorEsportivoHelper
    {
        /// <summary>Pontos de nota que o reforço precisa ter a mais que quem ele substitui. Menos que isso é ruído.</summary>
        public const int GanhoMinimo = 5;

        public const int IdadePromessa = 23;

        /// <summary>
        /// Quanto se paga em relação ao valor de mercado: metade das compras fica nesta
        /// faixa. Medido em jan/2027 em 3.078 transferências pagas desde 2023 do histórico do
        /// Transfermarkt (JogadorTransferencias).
        /// </summary>
        public const double PrecoMinimo = 0.55, PrecoMaximo = 1.33;

        public const string FormacaoPadrao = "4-3-3";

        /// <summary>
        /// Vagas de cada função por formação. Não sai dos slots de PosicaoFormacao porque
        /// o nome deles não diz a função: "Meia Direita" é o homem de lado no 4-2-3-1 e o
        /// meia por dentro no 4-3-3.
        /// </summary>
        private static readonly Dictionary<string, Dictionary<string, int>> Formacoes = new[]
        {
            // formação, ZAG, LAT, VOL, MC, MEI, PON, ATA
            ("4-3-3",     2, 2, 1, 2, 0, 2, 1),
            ("4-1-2-3",   2, 2, 1, 2, 0, 2, 1),
            ("4-2-3-1",   2, 2, 1, 1, 1, 2, 1),
            ("4-2-1-3",   2, 2, 1, 1, 1, 2, 1),
            ("4-1-4-1",   2, 2, 1, 2, 0, 2, 1),
            ("4-5-1",     2, 2, 1, 2, 0, 2, 1),
            ("4-4-2",     2, 2, 1, 1, 0, 2, 2),
            ("4-4-1-1",   2, 2, 1, 1, 1, 2, 1),
            ("4-1-3-2",   2, 2, 1, 0, 1, 2, 2),
            ("4-2-2-2",   2, 2, 1, 1, 2, 0, 2),
            ("4-3-1-2",   2, 2, 1, 2, 1, 0, 2),
            ("4-1-2-1-2", 2, 2, 1, 2, 1, 0, 2),
            ("4-3-2-1",   2, 2, 1, 2, 2, 0, 1),
            ("3-4-3",     3, 2, 1, 1, 0, 2, 1),
            ("3-4-2-1",   3, 2, 1, 1, 2, 0, 1),
            ("3-4-1-2",   3, 2, 1, 1, 1, 0, 2),
            ("3-5-2",     3, 2, 1, 1, 1, 0, 2),
            ("3-5-1-1",   3, 2, 1, 2, 1, 0, 1),
            ("3-1-4-2",   3, 2, 1, 2, 0, 0, 2),
            ("3-2-4-1",   3, 0, 1, 1, 2, 2, 1),
            ("3-3-3-1",   3, 2, 1, 0, 1, 2, 1),
            ("3-3-1-3",   3, 2, 1, 0, 1, 2, 1),
            ("5-4-1",     3, 2, 1, 1, 0, 2, 1),
            ("5-2-3",     3, 2, 1, 1, 0, 2, 1),
            ("5-3-2",     3, 2, 1, 2, 0, 0, 2),
        }.ToDictionary(f => f.Item1, f => new Dictionary<string, int>
        {
            ["GOL"] = 1, ["ZAG"] = f.Item2, ["LAT"] = f.Item3, ["VOL"] = f.Item4,
            ["MC"] = f.Item5, ["MEI"] = f.Item6, ["PON"] = f.Item7, ["ATA"] = f.Item8,
        });

        public static IReadOnlyCollection<string> FormacoesConhecidas => Formacoes.Keys;

        /// <summary>Função → vagas, só as que a formação usa; null se ela for desconhecida.</summary>
        public static IReadOnlyDictionary<string, int>? Vagas(string? formacao) =>
            formacao != null && Formacoes.TryGetValue(formacao.Trim(), out var v)
                ? v.Where(x => x.Value > 0).ToDictionary(x => x.Key, x => x.Value) : null;

        public static string NomeFuncao(string funcao) => funcao switch
        {
            "GOL" => "goleiro", "ZAG" => "zagueiro", "LAT" => "lateral", "VOL" => "volante",
            "MC" => "meia central", "MEI" => "meia ofensivo", "PON" => "ponta", _ => "centroavante",
        };

        /// <summary>NomeFuncao com inicial maiúscula, para título e tabela.</summary>
        public static string TituloFuncao(string funcao)
        {
            var nome = NomeFuncao(funcao);
            return char.ToUpperInvariant(nome[0]) + nome[1..];
        }

        /// <summary>"+5", "−3" ou vazio quando não mudou ou falta um dos lados.</summary>
        public static string Variacao(int? antes, int? depois) =>
            (depois - antes) switch { null or 0 => "", > 0 and var d => $"+{d}", var d => $"−{-d}" };

        /// <summary>Contrato que já venceu ou acaba em até tantos meses; sem data conhecida, não entra.</summary>
        public static bool ContratoAcabaEm(DateOnly? fim, DateOnly hoje, int meses) => fim <= hoje.AddMonths(meses);

        // Quem cobre a vaga quando falta jogador da função. Goleiro e defesa não têm.
        private static readonly Dictionary<string, string[]> Vizinhas = new()
        {
            ["VOL"] = ["MC"], ["MC"] = ["VOL", "MEI"], ["MEI"] = ["MC", "PON"], ["PON"] = ["MEI", "ATA"], ["ATA"] = ["PON"],
        };

        /// <summary>Jogador com nota por função e o que interessa numa contratação.</summary>
        /// <param name="Lado">'E', 'D' ou null. Só conta para lateral: ponta troca de lado, lateral não.</param>
        /// <param name="Emprestado">O clube atual não é o dono: não pode vender.</param>
        public sealed record Avaliado(
            int Id, string Nome, int TimeId, string Time, int? Idade, string Funcao, int Minutos,
            NotaFuncaoHelper.Nota Nota, long? Valor, DateOnly? ContratoAte, bool Emprestado, char? Lado = null, int? NacionalidadeId = null);

        /// <param name="Improvisado">
        /// É de uma função vizinha. A nota é a da função dele, então não entra no nível da
        /// posição nem serve de comparação para um reforço: são filas diferentes.
        /// </param>
        public sealed record Titular(Avaliado Jogador, bool Improvisado);

        /// <param name="Nivel">Nota média dos titulares da função; null = ninguém da função avaliado.</param>
        /// <param name="Vagas">Vagas da formação. Menos titulares que vagas = falta jogador avaliado.</param>
        public sealed record Posicao(
            string Funcao, int Vagas, int? Nivel, IReadOnlyList<Titular> Titulares, IReadOnlyList<Avaliado> Reservas);

        /// <param name="Ganho">Pontos a mais que Busca.Substitui; null quando não há com quem comparar.</param>
        public sealed record Reforco(
            Avaliado Jogador, int? Ganho, long PrecoDe, long PrecoAte, bool CabeComFolga,
            SituacaoContrato? Contrato, IReadOnlyList<string> Motivos, IReadOnlyList<string> Atencao);

        /// <param name="Substitui">
        /// Contra quem o ganho é medido: o titular mais fraco ou, se houver, a solução do
        /// próprio elenco. Null quando há vaga sem jogador avaliado: o reforço a ocupa.
        /// </param>
        /// <param name="SolucaoNoElenco">Reserva com nota bem melhor que o titular mais fraco: testar antes de comprar.</param>
        public sealed record Busca(string Funcao, Avaliado? Substitui, Avaliado? SolucaoNoElenco, int Candidatos, IReadOnlyList<Reforco> Reforcos);

        /// <param name="Substitui">Ver Busca.Substitui.</param>
        public sealed record Compra(string Funcao, Avaliado? Substitui, Reforco Reforco);

        /// <param name="Custo">Soma dos valores de mercado das compras.</param>
        /// <param name="PrecoDe">Soma dos preços prováveis, do menor ao maior.</param>
        /// <param name="SemCompra">Posições buscadas que ficaram sem reforço: nada melhor coube.</param>
        public sealed record Plano(
            IReadOnlyList<Compra> Compras, long Orcamento, long Custo, long PrecoDe, long PrecoAte,
            IReadOnlyList<string> SemCompra)
        {
            public long Sobra => Orcamento - Custo;
            public bool CabeComFolga => PrecoAte <= Orcamento;
        }

        /// <summary>
        /// Posições da formação, da mais fraca para a mais forte; as sem ninguém avaliado
        /// vão para o fim. Titular é quem mais jogou no período da nota.
        /// </summary>
        public static IReadOnlyList<Posicao> Diagnosticar(
            IReadOnlyCollection<Avaliado> elenco, IReadOnlyDictionary<string, int> vagas)
        {
            var porMinutos = elenco.OrderByDescending(j => j.Minutos).ThenBy(j => j.Id).ToList();
            var livres = porMinutos.ToHashSet();
            var titulares = new Dictionary<string, List<Titular>>();

            // Primeiro todos na própria função; só depois a sobra cobre as vizinhas.
            foreach (var (funcao, n) in vagas)
            {
                var daFuncao = porMinutos.Where(j => j.Funcao == funcao).ToList();
                // Um lateral de cada lado; dois do mesmo lado só se faltar o outro.
                if (funcao == "LAT")
                    daFuncao = daFuncao.OrderBy(j => j.Lado != null && daFuncao.First(o => o.Lado == j.Lado) != j).ToList();
                titulares[funcao] = daFuncao.Take(n).Select(j => new Titular(j, false)).ToList();
                foreach (var t in titulares[funcao]) livres.Remove(t.Jogador);
            }
            foreach (var (funcao, n) in vagas)
                foreach (var vizinha in Vizinhas.GetValueOrDefault(funcao, []))
                    foreach (var j in porMinutos.Where(j => j.Funcao == vizinha && livres.Contains(j)).Take(n - titulares[funcao].Count).ToList())
                    {
                        titulares[funcao].Add(new Titular(j, true));
                        livres.Remove(j);
                    }

            return vagas.Select(v => new Posicao(v.Key, v.Value, Media(titulares[v.Key]),
                    titulares[v.Key], porMinutos.Where(j => j.Funcao == v.Key && livres.Contains(j)).ToList()))
                .OrderBy(p => p.Nivel == null).ThenBy(p => p.Nivel).ThenBy(p => p.Funcao, StringComparer.Ordinal).ToList();
        }

        /// <summary>
        /// Reforços para uma posição: da função, de outro clube, com valor de mercado dentro
        /// do orçamento e nota acima de quem ele substituiria. Sem valor conhecido fica fora,
        /// porque "não sei" não é "cabe".
        /// </summary>
        public static Busca Buscar(
            Posicao posicao, IEnumerable<Avaliado> mercado, int timeId, long orcamento, DateOnly hoje,
            int? idadeMax = null, PrioridadeReforco prioridade = PrioridadeReforco.Equilibrado, int top = 5)
        {
            var (substitui, emCasa, candidatos) = Selecionar(posicao, mercado, timeId, orcamento, idadeMax, prioridade);
            return new Busca(posicao.Funcao, substitui, emCasa, candidatos.Count,
                candidatos.Take(top).Select(j => Montar(j, substitui, orcamento, hoje)).ToList());
        }

        // Quem sai do time se chegar um reforço; null se ele entra numa vaga aberta.
        private static Avaliado? MaisFraco(Posicao posicao)
        {
            var daFuncao = posicao.Titulares.Where(t => !t.Improvisado).Select(t => t.Jogador).ToList();
            return daFuncao.Count < posicao.Vagas ? null : daFuncao.MinBy(j => j.Nota.Valor);
        }

        private static (Avaliado? Substitui, Avaliado? EmCasa, List<Avaliado> Candidatos) Selecionar(
            Posicao posicao, IEnumerable<Avaliado> mercado, int timeId, long orcamento,
            int? idadeMax, PrioridadeReforco prioridade)
        {
            var fraco = MaisFraco(posicao);
            char? lado = null;
            if (posicao.Funcao == "LAT")
            {
                // Só há lateral de um lado (o outro foi vendido, por exemplo): falta o outro.
                var lados = posicao.Titulares.Where(t => !t.Improvisado).Select(t => t.Jogador.Lado).Distinct().ToList();
                lado = lados is [{ } unico] && posicao.Vagas > 1 ? (unico == 'E' ? 'D' : 'E') : fraco?.Lado;
            }
            bool MesmoLado(Avaliado j) => lado == null || j.Lado == null || j.Lado == lado;
            var emCasa = fraco == null ? null : posicao.Reservas
                .Where(j => MesmoLado(j) && j.Nota.Valor >= fraco.Nota.Valor + GanhoMinimo).MaxBy(j => j.Nota.Valor);
            // Comprar alguém pior que o reserva seria gastar à toa.
            var substitui = emCasa ?? fraco;
            var limite = prioridade == PrioridadeReforco.Promessa ? Math.Min(idadeMax ?? IdadePromessa, IdadePromessa) : idadeMax;

            var candidatos = mercado.Where(j => j.Funcao == posicao.Funcao && j.TimeId != timeId && !j.Emprestado && MesmoLado(j)
                    && j.Valor > 0 && j.Valor <= orcamento
                    && (limite == null || j.Idade <= limite)
                    && (substitui == null || j.Nota.Valor >= substitui.Nota.Valor + GanhoMinimo))
                .OrderByDescending(j => Pontos(j, orcamento, prioridade))
                .ThenByDescending(j => j.Nota.Valor).ThenBy(j => j.Id).ToList();
            return (substitui, emCasa, candidatos);
        }

        // Régua de quem ocupa uma vaga sem ninguém avaliado: um titular fraco. Com zero, a
        // vaga aberta levaria todo o dinheiro.
        private const int NotaDaVagaAberta = 35;

        /// <summary>
        /// Divide o orçamento: no máximo uma compra por posição, na combinação que soma mais
        /// pontos de ganho sem passar do valor. Cada compra custa o valor de mercado.
        /// </summary>
        public static Plano Planejar(
            IEnumerable<Posicao> posicoes, IReadOnlyCollection<Avaliado> mercado, int timeId, long orcamento, DateOnly hoje,
            int? idadeMax = null, PrioridadeReforco prioridade = PrioridadeReforco.Equilibrado)
        {
            // Mochila com um item por grupo. Guarda só as combinações que nenhuma outra bate em
            // custo e pontos; com os pontos em décimos, são no máximo alguns milhares.
            var fronteira = new List<Combinacao> { new(0, 0, null, null, null, null) };
            var buscadas = new List<string>();
            foreach (var posicao in posicoes)
            {
                buscadas.Add(posicao.Funcao);
                var (substitui, _, candidatos) = Selecionar(posicao, mercado, timeId, orcamento, idadeMax, prioridade);
                var regua = substitui?.Nota.Valor ?? NotaDaVagaAberta;
                var opcoes = SemDominadas(candidatos
                    .Select(j => new Combinacao(j.Valor!.Value, (int)Math.Round(10 * (Pontos(j, orcamento, prioridade) - regua)), null, posicao.Funcao, substitui, j))
                    .Where(o => o.Pontos > 0));
                fronteira = SemDominadas(fronteira.Concat(
                    from anterior in fronteira
                    from o in opcoes
                    where anterior.Custo + o.Custo <= orcamento
                    select o with { Custo = anterior.Custo + o.Custo, Pontos = anterior.Pontos + o.Pontos, Anterior = anterior }));
            }

            var compras = new List<Compra>();
            for (var c = fronteira[^1]; c?.Jogador != null; c = c.Anterior)
                compras.Insert(0, new Compra(c.Funcao!, c.Substitui, Montar(c.Jogador, c.Substitui, orcamento, hoje)));

            return new Plano(compras, orcamento, compras.Sum(c => c.Reforco.Jogador.Valor!.Value),
                compras.Sum(c => c.Reforco.PrecoDe), compras.Sum(c => c.Reforco.PrecoAte),
                buscadas.Except(compras.Select(c => c.Funcao)).ToList());
        }

        private sealed record Combinacao(long Custo, int Pontos, Combinacao? Anterior, string? Funcao, Avaliado? Substitui, Avaliado? Jogador);

        // Do mais barato ao mais caro, só quem rende mais que todos os mais baratos.
        private static List<Combinacao> SemDominadas(IEnumerable<Combinacao> combinacoes)
        {
            var ficam = new List<Combinacao>();
            foreach (var c in combinacoes.OrderBy(c => c.Custo).ThenByDescending(c => c.Pontos))
                if (ficam.Count == 0 || c.Pontos > ficam[^1].Pontos) ficam.Add(c);
            return ficam;
        }

        /// <summary>A posição com o reforço já titular, no lugar do mais fraco ou na vaga aberta.</summary>
        public static Posicao ComReforco(Posicao posicao, Avaliado reforco)
        {
            var titulares = posicao.Titulares.ToList();
            var reservas = posicao.Reservas.ToList();
            if (MaisFraco(posicao) is { } sai)
            {
                titulares.RemoveAll(t => t.Jogador == sai);
                reservas.Insert(0, sai);
            }
            else if (titulares.Count >= posicao.Vagas)
                titulares.Remove(titulares.Last(t => t.Improvisado));
            titulares.Insert(0, new Titular(reforco, false));
            return posicao with { Titulares = titulares, Reservas = reservas, Nivel = Media(titulares) };
        }

        /// <summary>Nota média dos titulares avaliados na própria função; null se não há nenhum.</summary>
        public static int? NivelDoTime(IEnumerable<Posicao> posicoes) => Media(posicoes.SelectMany(p => p.Titulares));

        private static int? Media(IEnumerable<Titular> titulares) =>
            titulares.Where(t => !t.Improvisado).Select(t => (double?)t.Jogador.Nota.Valor).Average() is { } media
                ? (int)Math.Round(media) : null;

        // Ordem da lista. A nota manda; o resto são poucos pontos, na mesma escala dela.
        private static double Pontos(Avaliado j, long orcamento, PrioridadeReforco prioridade)
        {
            var economia = 1 - (double)j.Valor!.Value / orcamento;
            return j.Nota.Valor + prioridade switch
            {
                PrioridadeReforco.Equilibrado => 5 * economia + Math.Clamp(28 - (j.Idade ?? 28), 0, 5),
                PrioridadeReforco.CustoBeneficio => 20 * economia,
                _ => 0,
            };
        }

        // Ninguém é melhor que 100%: o grupo inclui o próprio jogador.
        private static string Pct(NotaFuncaoHelper.Parcela p) => Math.Min(p.Percentil, 99).ToString("0");

        private static string Rotulo(NotaFuncaoHelper.Parcela p) => p.Rotulo.Replace(" /90", " por 90 min");

        private static Reforco Montar(Avaliado j, Avaliado? substitui, long orcamento, DateOnly hoje)
        {
            var valor = j.Valor!.Value;
            var motivos = new List<string>();
            var atencao = new List<string>();

            var atual = substitui?.Nota.Parcelas.ToDictionary(p => p.Id);
            if (atual != null)
                motivos.AddRange(j.Nota.Parcelas
                    .Where(p => atual.TryGetValue(p.Id, out var a) && p.Percentil - a.Percentil >= 20)
                    .OrderByDescending(p => (p.Percentil - atual[p.Id].Percentil) * p.Peso).Take(3)
                    .Select(p => $"{Rotulo(p)}: melhor que {Pct(p)}% da posição ({substitui!.Nome}: {Pct(atual[p.Id])}%)"));
            if (motivos.Count == 0)
                motivos.AddRange(j.Nota.Parcelas.Where(p => p.Percentil >= 60).Take(3)
                    .Select(p => $"{Rotulo(p)}: melhor que {Pct(p)}% da posição"));

            atencao.AddRange(j.Nota.Parcelas.Where(p => p.Percentil <= 25)
                .OrderByDescending(p => (50 - p.Percentil) * p.Peso).Take(2)
                .Select(p => $"{Rotulo(p)}: " + (p.Percentil < 1 ? "entre os piores da posição" : $"melhor que só {Pct(p)}% da posição")));

            SituacaoContrato? contrato = j.ContratoAte is { } fim ? ContratoJogadorHelper.Situacao(fim, hoje) : null;
            if (contrato is SituacaoContrato.Acabando or SituacaoContrato.NoFim)
                motivos.Add($"Contrato até {j.ContratoAte:dd/MM/yyyy}: já pode assinar pré-contrato");
            else if (contrato == SituacaoContrato.Encerrado)
                atencao.Add($"Contrato terminou em {j.ContratoAte:dd/MM/yyyy} no cadastro: conferir se renovou");

            var ate = (long)(valor * PrecoMaximo);
            if (ate > orcamento) atencao.Add("Pode passar do orçamento: o preço pedido costuma variar em torno do valor de mercado");

            return new Reforco(j, j.Nota.Valor - substitui?.Nota.Valor, (long)(valor * PrecoMinimo), ate,
                ate <= orcamento, contrato, motivos, atencao);
        }
    }
}
