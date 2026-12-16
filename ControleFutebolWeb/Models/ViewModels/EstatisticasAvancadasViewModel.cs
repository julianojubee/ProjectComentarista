namespace ControleFutebolWeb.Models.ViewModels
{
    /// <summary>
    /// Tela /Jogadores/EstatisticasAvancadas/{id}: o que o FotMob publica sobre o
    /// jogador, buscado no clique e nunca gravado (ver FotMobPerfilService).
    ///
    /// Nada aqui vira registro no banco. É por isso que esta tela não pode criar
    /// divergência com o resto do sistema: não existe cópia nossa desses números para
    /// discordar deles depois.
    /// </summary>
    public class EstatisticasAvancadasViewModel
    {
        // Do NOSSO cadastro — para o cabeçalho da página e o link de volta.
        public int JogadorId { get; set; }
        public string JogadorNome { get; set; } = "";

        /// <summary>
        /// O jogador como o SISTEMA o conhece (foto, posição, idade, altura, clube,
        /// nacionalidade), para o cabeçalho ser o mesmo da página do jogador.
        ///
        /// É o nosso cadastro, e não a ficha de identificação da fonte externa — essa
        /// continua fora. A diferença é o que evita o problema de sempre: duas telas do
        /// próprio sistema mostrando o mesmo jogador com altura e país diferentes. Aqui
        /// as duas leem a mesma linha do banco, então elas não têm como discordar.
        ///
        /// Vem preenchido depois de FotMobCadastroService completar o que faltava, que
        /// é justamente o que faz este cabeçalho ter o que mostrar em quem chegou aqui
        /// sem altura nem foto.
        ///
        /// Null só se o jogador sumir entre uma consulta e outra; a view trata.
        /// </summary>
        public Jogador? Cadastro { get; set; }

        public long IdFotMob { get; set; }

        /// <summary>
        /// De onde vieram os números: "FotMob" ou "api-football". Muda os textos da
        /// tela e esconde o que só existe numa delas (botão de sincronizar com o
        /// FotMob, percentis). Ver ApiFootballPerfilService.
        /// </summary>
        public string Fonte { get; set; } = FonteFotMob;
        public const string FonteFotMob = "FotMob";
        public const string FonteApiFootball = "api-football";
        public bool DaApiFootball => Fonte == FonteApiFootball;

        /// <summary>
        /// Quantos jogadores entraram na régua dos percentis calculados aqui (fonte
        /// api-football). Null = percentil da própria fonte ou sem percentil.
        /// </summary>
        public int? ComparadosPercentil { get; set; }

        /// <summary>Nota extra sob a carreira (ex.: só as últimas N temporadas foram lidas).</summary>
        public string? NotaCarreira { get; set; }

        /// <summary>Preenchido quando a busca falhou; a view mostra o aviso e mais nada.</summary>
        public string? Erro { get; set; }

        /// <summary>
        /// Como o FotMob chama este jogador. Aparece uma vez, discreto, para o usuário
        /// confirmar que o vínculo aponta para a pessoa certa — o id foi descoberto por
        /// casamento automático, e conferir de olho custa nada.
        /// </summary>
        public string? NomeNoFotMob { get; set; }

        /// <summary>
        /// Nome completo segundo a api-football ("Oliver Robert" + "McBurnie"). Vai
        /// para o cadastro quando ele está sem — ver JogadoresController.EstatisticasAvancadas.
        /// </summary>
        public string? PrimeiroNomeFonte { get; set; }
        public string? UltimoNomeFonte { get; set; }

        /// <summary>
        /// Posição principal segundo eles. Não substitui a nossa: a página do jogador já
        /// mostra a distribuição real por jogo, e ver as duas juntas é que informa.
        /// </summary>
        public string? PosicaoPrincipal { get; set; }

        public string? ValorDeMercado { get; set; }

        /// <summary>Histórico do Transfermarkt, quando já foi buscado para este jogador.</summary>
        public HistoricoTransferencias? Transferencias { get; set; }
        public DateTime? TransferenciasEm { get; set; }

        /// <summary>
        /// Lesão em curso, quando há. Vem do mesmo perfil já buscado para montar esta
        /// tela — não custa chamada nenhuma. Aparece aqui e no cabeçalho da página do
        /// jogador porque é a informação que explica um período inteiro de números
        /// parados, e quem abre uma das duas telas precisa dela do mesmo jeito.
        /// </summary>
        public SituacaoFisicaViewModel? Situacao { get; set; }

        /// <summary>
        /// Lesões, doenças e suspensões da carreira, do mais recente para o mais
        /// antigo (api-football, endpoint sidelined). Vazio = fonte sem registro.
        /// </summary>
        public List<AfastamentoJogador> Afastamentos { get; set; } = new();

        /// <summary>
        /// Temporadas, cada uma com as competições que o jogador disputou nela. O
        /// agrupamento existe porque a lista crua é longa e repetitiva — um jogador com
        /// carreira comprida tem catorze linhas do tipo "2025/2026 · AFC Champions
        /// League", e escolher ano e competição em dois passos é bem mais legível do que
        /// varrer tudo de uma vez.
        /// </summary>
        public List<TemporadaAgrupada> Temporadas { get; set; } = new();

        /// <summary>Id (entryId) da competição em exibição.</summary>
        public string? CompeticaoSelecionada { get; set; }

        /// <summary>Nome da temporada em exibição — abre expandida na tela.</summary>
        public string? TemporadaSelecionada { get; set; }

        public List<GrupoMetricasFotMob> Grupos { get; set; } = new();
        public List<JogoFotMob> Jogos { get; set; } = new();
        public List<PassagemFotMob> Carreira { get; set; } = new();

        /// <summary>
        /// A carreira quebrada por temporada (jogos, gols e assistências de cada uma),
        /// com o detalhe por competição. Vem do mesmo bloco que monta <see cref="Carreira"/>,
        /// então o totalizador do topo consegue alternar entre "carreira toda" e uma
        /// temporada específica sem nenhuma busca nova.
        ///
        /// Não confundir com <see cref="Temporadas"/>: aquela é o seletor do bloco de
        /// desempenho, que lista entryIds para PEDIR estatística detalhada à fonte. Esta
        /// já traz os números somados e serve só para totalizar.
        /// </summary>
        public List<TemporadaCarreira> TemporadasCarreira { get; set; } = new();
        public List<TituloFotMob> Titulos { get; set; } = new();

        public bool TemDesempenho => Grupos.Count > 0;

        /// <summary>
        /// Eixos do radar de características (finalização, criação, passe, drible,
        /// duelos, defesa — ou os de goleiro). Cada eixo é a MÉDIA dos percentis das
        /// métricas dele, então o desenho puxa para o lado em que o jogador se destaca
        /// em relação à própria competição. Ver <see cref="EixoRadar.Montar"/>.
        /// </summary>
        public List<EixoRadar> Radar => EixoRadar.Montar(Grupos, EhGoleiro, SiglaPosicaoRadar);

        /// <summary>
        /// Sigla da posição que define os pesos do radar: a primeira do nosso cadastro
        /// (a mais frequente nas escalações) e, sem ela, a principal do FotMob.
        /// </summary>
        public string? SiglaPosicaoRadar
        {
            get
            {
                static string? Primeira(string? p) =>
                    ControleFutebolWeb.Helpers.PosicaoJogadorHelper.Sigla(p).Split('/')[0] is { Length: > 0 } s ? s : null;
                return Primeira(Cadastro?.Posicao) ?? Primeira(PosicaoPrincipal);
            }
        }

        /// <summary>
        /// Goleiro pelo nosso cadastro (ou pela posição principal da fonte, na falta
        /// dele). Muda o que o totalizador destaca: gols e assistências de um goleiro
        /// são dois zeros, e o número que diz algo é o de jogos.
        /// </summary>
        public bool EhGoleiro =>
            (Cadastro?.Posicao is { } p && ControleFutebolWeb.Helpers.PosicaoJogadorHelper.Sigla(p) == "GOL")
            || (PosicaoPrincipal?.Contains("Goleiro", StringComparison.OrdinalIgnoreCase) ?? false);

        /// <summary>
        /// O seletor único de temporada da tela: as do totalizador (carreira) somadas às
        /// do desempenho (as que têm competição com estatística), sem repetir, da mais
        /// recente para a mais antiga. Antes eram dois seletores que não conversavam.
        /// </summary>
        public List<string> TemporadasSeletor =>
            TemporadasCarreira.Select(t => t.Nome)
                .Concat(Temporadas.Select(t => t.Nome))
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Distinct()
                .OrderByDescending(n => n, StringComparer.Ordinal)
                .ToList();

        /// <summary>
        /// Gols e assistências somados da carreira inteira, para o topo da tela.
        ///
        /// Sai de <see cref="Carreira"/>, que já está nesta mesma página: a tela mostrava
        /// os números só dentro de uma competição de uma temporada por vez, e quem queria
        /// saber quanto o jogador fez no total tinha que somar as linhas de olho. Nenhuma
        /// busca nova — é a mesma resposta, lida de outro jeito.
        ///
        /// Clube e seleção entram separados porque somar os dois num número só apagaria a
        /// distinção que a própria tabela de carreira faz.
        /// </summary>
        public TotaisCarreira Totais => TotaisCarreira.De(Carreira);

        /// <summary>
        /// Opções do seletor do totalizador: "carreira toda" primeiro, depois uma por
        /// temporada, da mais recente para a mais antiga.
        ///
        /// Temporadas com o mesmo nome entram como uma só (quem trocou de clube no meio
        /// do ano tem duas linhas para o mesmo ano, e o total da temporada é a soma das
        /// duas) — os clubes vão no detalhe do cartão.
        /// </summary>
        public List<OpcaoTotalizador> OpcoesTotalizador
        {
            get
            {
                var opcoes = new List<OpcaoTotalizador>();

                var carreira = Totais;
                if (carreira.TemDados)
                {
                    opcoes.Add(new OpcaoTotalizador
                    {
                        Id = "carreira",
                        Rotulo = "Carreira",
                        Jogos = carreira.JogosGeral,
                        Gols = carreira.GolsGeral,
                        Assistencias = carreira.AssistenciasGeral,
                        Detalhe = "todas as passagens da carreira",
                        DetalheGols = carreira.TemSelecao
                            ? $"{carreira.Gols} por clubes, {carreira.GolsSelecao} pela seleção" : "",
                        DetalheAssistencias = carreira.TemSelecao
                            ? $"{carreira.Assistencias} por clubes, {carreira.AssistenciasSelecao} pela seleção" : "",
                    });
                }

                foreach (var grupo in TemporadasCarreira
                    .GroupBy(t => t.Nome)
                    .OrderByDescending(g => g.Key, StringComparer.Ordinal))
                {
                    var times = grupo.Select(t => t.Time)
                        .Where(t => !string.IsNullOrWhiteSpace(t))
                        .Distinct().ToList();

                    opcoes.Add(new OpcaoTotalizador
                    {
                        Id = "t:" + grupo.Key,
                        Rotulo = grupo.Key,
                        Jogos = grupo.Sum(t => t.Jogos),
                        Gols = grupo.Sum(t => t.Gols),
                        Assistencias = grupo.Sum(t => t.Assistencias),
                        Detalhe = times.Count > 0 ? string.Join(" · ", times) : "",
                        Competicoes = grupo.SelectMany(t => t.Competicoes)
                            .GroupBy(c => c.Nome)
                            .Select(g => new CompeticaoNaTemporada
                            {
                                Nome = g.Key,
                                Jogos = g.Sum(c => c.Jogos),
                                Gols = g.Sum(c => c.Gols),
                                Assistencias = g.Sum(c => c.Assistencias),
                            })
                            .OrderByDescending(c => c.Gols + c.Assistencias).ThenByDescending(c => c.Jogos)
                            .ToList(),
                        // Sem agrupar por nome: é por aqui que os cartões acham a competição
                        // escolhida, mesmo com dois times na mesma liga no ano.
                        PorCompeticao = grupo.SelectMany(t => t.Competicoes).Where(c => c.Id != null).ToList(),
                    });
                }

                return opcoes;
            }
        }
    }

    /// <summary>Uma temporada da carreira, por passagem (clube ou seleção).</summary>
    public class TemporadaCarreira
    {
        /// <summary>"2026", "2024/2025" — como a fonte nomeia a temporada.</summary>
        public string Nome { get; set; } = "";
        public string Time { get; set; } = "";
        public bool Selecao { get; set; }
        public int Jogos { get; set; }
        public int Gols { get; set; }
        public int Assistencias { get; set; }
        public List<CompeticaoNaTemporada> Competicoes { get; set; } = new();
    }

    /// <summary>
    /// Uma temporada inteira segundo o FotMob (todas as competições somadas), para a
    /// linha "Temporada" do tooltip ℹ do jogador. Ver FotMobPerfilService.TemporadaAsync.
    /// </summary>
    public class TemporadaFotMobResumo
    {
        public string Nome { get; set; } = "";
        public int Jogos { get; set; }
        public int Gols { get; set; }
        public int Assistencias { get; set; }
        public List<string> Times { get; set; } = new();
        public List<CompeticaoNaTemporada> Competicoes { get; set; } = new();
    }

    /// <summary>
    /// Médias por jogo da temporada inteira segundo o FotMob, já no formato das
    /// células do tooltip ℹ. Ver FotMobPerfilService.MediasTemporadaAsync.
    /// </summary>
    public class MediasFotMob
    {
        public int Jogos { get; set; }
        public int Minutos { get; set; }
        public int Competicoes { get; set; }
        public List<CelulaMedia> Celulas { get; set; } = new();
    }

    public class CelulaMedia
    {
        public string Valor { get; set; } = "";
        public string Rotulo { get; set; } = "";
    }

    public class CompeticaoNaTemporada
    {
        /// <summary>Mesmo Id de CompeticaoTemporada, quando a fonte tem (api-football); null no FotMob.</summary>
        public string? Id { get; set; }
        public string Nome { get; set; } = "";
        public int Jogos { get; set; }
        public int Gols { get; set; }
        public int Assistencias { get; set; }
    }

    /// <summary>Uma escolha do seletor do totalizador (a carreira toda ou uma temporada).</summary>
    public class OpcaoTotalizador
    {
        public string Id { get; set; } = "";
        public string Rotulo { get; set; } = "";
        public int Jogos { get; set; }
        public int Gols { get; set; }
        public int Assistencias { get; set; }
        public List<CompeticaoNaTemporada> PorCompeticao { get; set; } = new();
        public int Participacoes => Gols + Assistencias;

        /// <summary>Linha fina do rodapé: os clubes da temporada, ou o que a carreira soma.</summary>
        public string Detalhe { get; set; } = "";

        /// <summary>Quebra clube/seleção sob o cartão — só faz sentido na carreira inteira.</summary>
        public string DetalheGols { get; set; } = "";
        public string DetalheAssistencias { get; set; } = "";

        /// <summary>Quebra por competição — só nas temporadas.</summary>
        public List<CompeticaoNaTemporada> Competicoes { get; set; } = new();
    }

    /// <summary>
    /// Soma das passagens da carreira (jogos, gols, assistências), com clube e seleção
    /// separados. Montado em <see cref="EstatisticasAvancadasViewModel.Totais"/>.
    /// </summary>
    public class TotaisCarreira
    {
        public int Jogos { get; private set; }
        public int Gols { get; private set; }
        public int Assistencias { get; private set; }

        public int JogosSelecao { get; private set; }
        public int GolsSelecao { get; private set; }
        public int AssistenciasSelecao { get; private set; }

        public int JogosGeral => Jogos + JogosSelecao;
        public int GolsGeral => Gols + GolsSelecao;
        public int AssistenciasGeral => Assistencias + AssistenciasSelecao;

        /// <summary>Participação direta em gol: gols + assistências.</summary>
        public int ParticipacoesGeral => GolsGeral + AssistenciasGeral;

        public bool TemSelecao => JogosSelecao > 0 || GolsSelecao > 0 || AssistenciasSelecao > 0;

        /// <summary>Sem nenhuma passagem com número não há o que totalizar; a tela omite o bloco.</summary>
        public bool TemDados => JogosGeral > 0 || GolsGeral > 0 || AssistenciasGeral > 0;

        public static TotaisCarreira De(IEnumerable<PassagemFotMob> carreira)
        {
            // Passagem curta costuma vir sem número nenhum (uma volta ao clube que durou
            // uma janela, por exemplo). Nesse caso a linha não soma nada, em vez de contar
            // como zero e fingir precisão que o dado não tem.
            static int Num(string? v) =>
                int.TryParse(v, System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0;

            var t = new TotaisCarreira();
            foreach (var p in carreira)
            {
                if (p.Categoria == "Seleção")
                {
                    t.JogosSelecao += Num(p.Jogos);
                    t.GolsSelecao += Num(p.Gols);
                    t.AssistenciasSelecao += Num(p.Assistencias);
                }
                else
                {
                    t.Jogos += Num(p.Jogos);
                    t.Gols += Num(p.Gols);
                    t.Assistencias += Num(p.Assistencias);
                }
            }
            return t;
        }
    }

    /// <summary>Uma temporada e as competições disputadas nela.</summary>
    public class TemporadaAgrupada
    {
        /// <summary>"2025/2026" ou "2025", conforme a liga.</summary>
        public string Nome { get; set; } = "";
        public List<CompeticaoTemporada> Competicoes { get; set; } = new();
    }

    public class CompeticaoTemporada
    {
        /// <summary>
        /// O entryId ("1-1"), que é o que a fonte aceita para pedir as estatísticas —
        /// não o ano nem o id da liga.
        /// </summary>
        public string Id { get; set; } = "";
        public string Nome { get; set; } = "";

        /// <summary>
        /// False quando só existe o básico daquela competição. A tela marca essas para
        /// o usuário não clicar esperando o quadro completo e achar que quebrou.
        /// </summary>
        public bool TemDadosDetalhados { get; set; }
    }

    /// <summary>
    /// Um eixo do radar de características: um nome ("Finalização") e a nota de 0 a
    /// 100, que é a média dos percentis das métricas que compõem o eixo.
    ///
    /// Percentil, e não o valor cru, porque é o único número que deixa eixos
    /// diferentes na mesma régua: 3 finalizações e 40 passes por jogo não se comparam,
    /// mas "melhor que 80% da liga" em um e no outro, sim.
    /// </summary>
    public class EixoRadar
    {
        public string Nome { get; set; } = "";
        public double Nota { get; set; }

        /// <summary>As métricas que entraram na média, para o tooltip do eixo.</summary>
        public List<string> Metricas { get; set; } = new();

        // Composição por NOME traduzido da métrica (ver FotMobPerfilService.TraduzirMetrica):
        // o grupo da fonte mistura coisas (assistência fica em "passe", drible em
        // "posse"), e o radar quer as características separadas.
        private static readonly (string Eixo, string[] Metricas)[] _linha =
        {
            ("Finalização", new[] { "Gols", "Finalizações", "Finalizações no gol", "Gols esperados (xG)", "xG no alvo (xGOT)", "xG sem pênaltis" }),
            ("Criação", new[] { "Assistências", "Assistências esperadas (xA)", "Chances criadas", "Grandes chances criadas", "Cruzamentos certos" }),
            ("Passe", new[] { "Passes certos", "Precisão de passe", "Bolas longas certas", "Precisão de bola longa", "Passes" }),
            ("Drible", new[] { "Dribles certos", "Sucesso em dribles", "Toques na área adversária", "Faltas sofridas" }),
            ("Duelos", new[] { "Duelos vencidos", "Aproveitamento em duelos", "Duelos aéreos vencidos", "Aproveitamento aéreo" }),
            ("Defesa", new[] { "Ações defensivas", "Desarmes", "Interceptações", "Bolas recuperadas", "Cortes", "Finalizações bloqueadas", "Posse recuperada no último terço" }),
        };

        private static readonly (string Eixo, string[] Metricas)[] _goleiro =
        {
            ("Defesas", new[] { "Defesas", "Aproveitamento em defesas", "Defesas dentro da área" }),
            ("Gols evitados", new[] { "Gols evitados", "Gols sofridos", "xG sofrido em campo", "Gols sofridos em campo" }),
            ("Sem sofrer gol", new[] { "Jogos sem sofrer gol" }),
            ("Pênaltis", new[] { "Pênaltis defendidos" }),
            ("Saídas", new[] { "Bolas altas agarradas", "Socos na bola", "Saídas como líbero" }),
            ("Passe", new[] { "Passes certos", "Precisão de passe", "Bolas longas certas", "Precisão de bola longa", "Passes" }),
        };

        /// <summary>Percentil puro (média das métricas), antes do peso da posição.</summary>
        public double NotaBruta { get; set; }

        /// <summary>Peso da posição aplicado a este eixo (1 = característica principal).</summary>
        public double Peso { get; set; } = 1;

        // Peso de cada eixo por posição. O percentil compara o jogador com a liga
        // INTEIRA, então um centroavante que pressiona muito fica no topo de desarmes
        // e ganhava 95 de Defesa — maior que a nota da função dele. O peso desconta o
        // que não é o principal da posição: 1 = característica da função, abaixo
        // disso o eixo vale proporcionalmente menos. Posição desconhecida = sem peso.
        private static readonly Dictionary<string, Dictionary<string, double>> _pesos = new()
        {
            ["ZAG"] = new() { ["Defesa"] = 1, ["Duelos"] = 1, ["Passe"] = 0.9, ["Criação"] = 0.7, ["Drible"] = 0.65, ["Finalização"] = 0.6 },
            ["LAT"] = new() { ["Defesa"] = 1, ["Duelos"] = 0.9, ["Passe"] = 0.9, ["Criação"] = 0.95, ["Drible"] = 0.85, ["Finalização"] = 0.7 },
            ["VOL"] = new() { ["Defesa"] = 1, ["Duelos"] = 1, ["Passe"] = 1, ["Criação"] = 0.85, ["Drible"] = 0.8, ["Finalização"] = 0.7 },
            ["MEI"] = new() { ["Passe"] = 1, ["Criação"] = 1, ["Drible"] = 0.95, ["Finalização"] = 0.9, ["Duelos"] = 0.8, ["Defesa"] = 0.75 },
            ["PON"] = new() { ["Drible"] = 1, ["Criação"] = 1, ["Finalização"] = 1, ["Passe"] = 0.85, ["Duelos"] = 0.75, ["Defesa"] = 0.65 },
            ["CA"]  = new() { ["Finalização"] = 1, ["Duelos"] = 0.95, ["Criação"] = 0.9, ["Drible"] = 0.85, ["Passe"] = 0.75, ["Defesa"] = 0.6 },
        };

        private static Dictionary<string, double>? PesosDa(string? sigla) => sigla switch
        {
            "ZAG" => _pesos["ZAG"],
            "LD" or "LE" or "AD" or "AE" => _pesos["LAT"],
            "VOL" => _pesos["VOL"],
            "MEI" or "MEO" => _pesos["MEI"],
            "PD" or "PE" => _pesos["PON"],
            "CA" or "ATA" => _pesos["CA"],
            _ => null,
        };

        /// <summary>
        /// Abaixo disso a característica principal é "baixíssima": aí um eixo
        /// secundário pode passar dela (o zagueiro que é, na prática, um atacante).
        /// </summary>
        private const double PrincipalBaixa = 40;

        /// <summary>
        /// Monta os eixos com o que a competição escolhida tem de percentil. Eixo sem
        /// nenhuma métrica fica de fora (em vez de aparecer como zero e mentir que o
        /// jogador é ruim naquilo); com menos de três eixos não há polígono, e a lista
        /// volta vazia para a tela omitir o gráfico.
        ///
        /// Com a posição conhecida, cada eixo é multiplicado pelo peso dela (ver
        /// <see cref="_pesos"/>), e um eixo secundário não passa da melhor
        /// característica principal — salvo quando ela é baixíssima
        /// (<see cref="PrincipalBaixa"/>), o caso raro em que o secundário é mesmo o
        /// forte do jogador.
        /// </summary>
        public static List<EixoRadar> Montar(IEnumerable<GrupoMetricasFotMob> grupos, bool goleiro, string? siglaPosicao = null)
        {
            var porNome = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in grupos.SelectMany(g => g.Metricas))
            {
                if (m.Percentil is not double pc || porNome.ContainsKey(m.Nome)) continue;
                // Mesmo empate no zero que a view trata: zero erro é o melhor possível.
                var zero = m.MenosEhMelhor && m.Valor.Trim() is "0" or "0,0" or "0,00";
                porNome[m.Nome] = zero ? 100 : Math.Clamp(pc, 0, 100);
            }

            var eixos = new List<EixoRadar>();
            foreach (var (eixo, metricas) in goleiro ? _goleiro : _linha)
            {
                var achadas = metricas.Where(porNome.ContainsKey).ToList();
                if (achadas.Count == 0) continue;
                var bruta = achadas.Average(n => porNome[n]);
                eixos.Add(new EixoRadar
                {
                    Nome = eixo,
                    NotaBruta = bruta,
                    Nota = bruta,
                    Metricas = achadas,
                });
            }

            if (eixos.Count < 3) return new List<EixoRadar>();

            var pesos = goleiro ? null : PesosDa(siglaPosicao);
            if (pesos != null)
            {
                foreach (var e in eixos)
                {
                    e.Peso = pesos.TryGetValue(e.Nome, out var p) ? p : 1;
                    e.Nota = e.NotaBruta * e.Peso;
                }

                var principais = eixos.Where(e => e.Peso >= 1).ToList();
                if (principais.Count > 0)
                {
                    var teto = principais.Max(e => e.Nota);
                    if (teto >= PrincipalBaixa)
                        foreach (var e in eixos.Where(e => e.Peso < 1))
                            e.Nota = Math.Min(e.Nota, teto);
                }
            }

            return eixos;
        }
    }

    public class GrupoMetricasFotMob
    {
        public string Nome { get; set; } = "";
        public List<MetricaFotMob> Metricas { get; set; } = new();
    }

    public class MetricaFotMob
    {
        public string Nome { get; set; } = "";
        public string Valor { get; set; } = "";

        /// <summary>
        /// A métrica já é uma taxa (precisão de passe, duelos vencidos %). Nesse caso o
        /// valor sai com "%" e sem média por 90 — o FotMob repete a própria taxa no
        /// campo per90, e exibi-la como "84,8 por 90 minutos" seria absurdo.
        /// </summary>
        public bool EhPercentual { get; set; }

        /// <summary>
        /// Média por 90 minutos, para comparar quem jogou pouco com quem jogou muito.
        /// Null nas métricas percentuais.
        /// </summary>
        public double? Por90 { get; set; }

        /// <summary>
        /// Posição do jogador nessa métrica dentro da competição, de 0 a 100. É o dado
        /// mais valioso da tela e o único que não teríamos como calcular — depende de
        /// ter a liga inteira. Cálculo do FotMob, e a tela diz isso.
        /// </summary>
        public double? Percentil { get; set; }

        /// <summary>
        /// Número menor é o bom (gols sofridos, cartões, erros). O percentil já vem
        /// orientado; a marca é para a tela avisar o leitor e tratar o empate no zero.
        /// </summary>
        public bool MenosEhMelhor { get; set; }
    }

    /// <summary>
    /// Um jogo na base do FotMob. A lista é maior que o "Histórico por Jogo" da página
    /// do jogador porque inclui partidas que ninguém importou (seleção, outras
    /// competições) — a tela rotula a origem para que a diferença de contagem não passe
    /// por bug.
    ///
    /// Sem a nota do FotMob de propósito: a nota do site é a nota do site.
    /// </summary>
    public class JogoFotMob
    {
        public DateTime? Data { get; set; }
        public string? Competicao { get; set; }
        public string? Adversario { get; set; }

        /// <summary>Id do adversário, só para montar o escudo (/MediaProxy/Escudo/{id}).</summary>
        public long? AdversarioId { get; set; }
        public bool Mandante { get; set; }
        public string? Placar { get; set; }

        /// <summary>Gols do time do jogador e do adversário (null sem placar).</summary>
        public int? GolsTime { get; set; }
        public int? GolsAdversario { get; set; }

        /// <summary>"V", "E" ou "D" do ponto de vista do jogador; null sem placar.</summary>
        public string? Resultado => GolsTime is int t && GolsAdversario is int a
            ? (t > a ? "V" : t < a ? "D" : "E")
            : null;

        public int? Minutos { get; set; }
        public int Gols { get; set; }
        public int Assistencias { get; set; }
        public int CartoesAmarelos { get; set; }
        public int CartoesVermelhos { get; set; }
    }

    public class PassagemFotMob
    {
        public string Categoria { get; set; } = "";
        public string Time { get; set; } = "";

        /// <summary>Id do clube/seleção, só para montar o escudo.</summary>
        public long? TimeId { get; set; }

        /// <summary>URL do escudo, quando a fonte já a entrega pronta (api-football).</summary>
        public string? EscudoUrl { get; set; }
        public string Periodo { get; set; } = "";
        public string? Jogos { get; set; }
        public string? Gols { get; set; }
        public string? Assistencias { get; set; }
        public bool Atual { get; set; }
    }

    /// <summary>Uma linha da seção "Lesões e afastamentos".</summary>
    public class AfastamentoJogador
    {
        /// <summary>Motivo em português ("Lesão na virilha", "Suspenso (cartão vermelho)").</summary>
        public string Motivo { get; set; } = "";

        public DateTime Inicio { get; set; }

        /// <summary>Null quando a fonte não fechou o registro.</summary>
        public DateTime? Fim { get; set; }

        /// <summary>Afastado hoje: sem fim (e sem jogo nosso depois do início) ou com fim no futuro.</summary>
        public bool EmAberto { get; set; }

        /// <summary>Dias fora, contando início e fim. Null sem data de fim.</summary>
        public int? Dias => Fim is { } f && f >= Inicio ? (int)(f - Inicio).TotalDays + 1 : null;
    }

    public class TituloFotMob
    {
        public string Time { get; set; } = "";

        /// <summary>Id do clube/seleção, só para montar o escudo.</summary>
        public long? TimeId { get; set; }
        public string Competicao { get; set; } = "";
        public string Temporadas { get; set; } = "";
        public int Quantidade { get; set; }
    }
}
