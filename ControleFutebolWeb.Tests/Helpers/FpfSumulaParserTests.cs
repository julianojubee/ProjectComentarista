using ControleFutebolWeb.Helpers;
using ControleFutebolWeb.Models;
using ControleFutebolWeb.Services;
using static ControleFutebolWeb.Helpers.FpfSumulaParser;

namespace ControleFutebolWeb.Tests.Helpers
{
    /// <summary>
    /// Leitura da súmula da FPF e casamento das atletas com o elenco. A súmula é um PDF
    /// de palavras soltas com posição; os testes montam páginas sintéticas com a mesma
    /// geometria observada nas súmulas do Paulistão Feminino 2026 (colunas do mandante
    /// e do visitante, registro um ponto acima do nome, número de um dígito dois pontos
    /// à direita) e nomes inventados — a súmula real não entra no repositório.
    /// </summary>
    public class FpfSumulaParserTests
    {
        private static IEnumerable<Palavra> Linha(double y, params (string Texto, double X)[] palavras) =>
            palavras.Select(p => new Palavra(p.Texto, p.X, y));

        // Palavras de um trecho de texto a partir de x, ~6 pontos por letra.
        private static IEnumerable<(string, double)> Frase(string texto, double x)
        {
            foreach (var p in texto.Split(' '))
            {
                yield return (p, x);
                x += p.Length * 6 + 4;
            }
        }

        private static IEnumerable<Palavra> Jogadoras(double y, (int Num, string Nome, string TR, string Reg)? casa,
            (int Num, string Nome, string TR, string Reg)? fora)
        {
            var palavras = new List<(string, double)>();
            if (casa is { } c)
            {
                palavras.Add((c.Num.ToString(), c.Num < 10 ? 53 : 51));
                palavras.AddRange(Frase(c.Nome, 69));
                palavras.Add((c.TR, 220));
                palavras.Add(("P", 241));
            }
            if (fora is { } f)
            {
                palavras.Add((f.Num.ToString(), f.Num < 10 ? 308 : 306));
                palavras.AddRange(Frase(f.Nome, 323));
                palavras.Add((f.TR, 474));
                palavras.Add(("A", 495));
            }
            var linha = Linha(y, palavras.ToArray()).ToList();
            // Registro um ponto acima, como sai no PDF.
            if (casa is { } c2) linha.Add(new Palavra(c2.Reg, 259, y + 1));
            if (fora is { } f2) linha.Add(new Palavra(f2.Reg, 514, y + 1));
            return linha;
        }

        private static IEnumerable<Palavra> Substituicao(double y, string equipe, int saiu, string nomeSaiu,
            int entrou, string nomeEntrou, string tempo, string sigla)
        {
            var palavras = Frase(equipe, 48).ToList();
            palavras.Add((saiu.ToString(), saiu < 10 ? 176 : 174));
            palavras.AddRange(Frase(nomeSaiu, 192));
            palavras.Add((entrou.ToString(), entrou < 10 ? 333 : 331));
            palavras.AddRange(Frase(nomeEntrou, 349));
            if (tempo == "-") palavras.Add(("-", 498));
            else if (tempo.StartsWith('+')) { palavras.Add(("+", 487)); palavras.Add((tempo[1..].Trim(), 494)); }
            else palavras.Add((tempo, 490));
            palavras.Add((sigla, sigla == "INT" ? 527 : 529));
            return Linha(y, palavras.ToArray());
        }

        private static List<IReadOnlyList<Palavra>> Sumula()
        {
            var p1 = new List<Palavra>();
            p1.AddRange(Linha(724, Frase("Jogo: Leoas do Vale X Estrela Azul", 48).ToArray()));
            p1.AddRange(Linha(710, Frase("Data: 22/11/2026 Horário: 11:00 Estádio: Estádio Teste / Cidade", 48).ToArray()));
            p1.AddRange(Linha(451, Frase("Relação de Jogadores", 258).ToArray()));
            p1.AddRange(Linha(437, Frase("Leoas do Vale", 151).Concat(Frase("Estrela Azul", 389)).ToArray()));
            p1.AddRange(Linha(423, Frase("Nº Nome Completo do Jogador", 51)
                .Append(("T/R", 216)).Append(("P/A", 237)).Append(("Registro", 260))
                .Concat(Frase("Nº Nome Completo do Jogador", 306))
                .Append(("T/R", 470)).Append(("P/A", 491)).Append(("Registro", 514)).ToArray()));
            p1.AddRange(Jogadoras(409, (1, "Marta Teste Goleira", "T", "111111/25"), (12, "Rita de Souza Lima", "T", "222222/26")));
            p1.AddRange(Jogadoras(396, (7, "Gabriela Maria Pena Duarte", "T", "111112/25"), (5, "Karol Stefani da Costa M", "T", "222223/26")));
            p1.AddRange(Jogadoras(382, (10, "Joana Lodi", "R", "111113/24"), (9, "Bia Santos Rocha", "R", "222224/25")));
            p1.AddRange(Jogadoras(368, (20, "Paula Andrea Garcia", "R", "111114/26"), null));
            p1.AddRange(Linha(94, Frase("T = Titular | R = Reserva", 50).ToArray()));

            var p2 = new List<Palavra>();
            p2.AddRange(Linha(663, ("Substituições", 271)));
            p2.AddRange(Linha(649, ("Equipe", 93), ("Nº", 174), ("Saiu", 192), ("Nº", 331), ("Entrou", 349), ("Tempo", 486), ("Sigla", 524)));
            p2.AddRange(Substituicao(635, "Leoas do Vale", 7, "Gabriela Maria Pena...", 10, "Joana Lodi", "-", "INT"));
            p2.AddRange(Substituicao(621, "Estrela Azul", 5, "Karol Stefani da Co...", 9, "Bia Santos Rocha", "57:00", "2T"));
            p2.AddRange(Substituicao(608, "Leoas do Vale", 1, "Marta Teste Goleira", 20, "Paula Andrea Ga...", "+ 4", "2T"));
            p2.AddRange(Linha(441, Frase("Substituições por concussão", 242).ToArray()));
            p2.AddRange(Linha(427, Frase("NÃO HOUVE SUBSTITUIÇÕES", 233).ToArray()));
            p2.AddRange(Linha(398, ("Gols", 289)));

            return new List<IReadOnlyList<Palavra>> { p1, p2 };
        }

        [Fact]
        public void Ler_SeparaMandanteEVisitanteTitularesEReservas()
        {
            var s = Ler(Sumula())!;

            Assert.Equal("22/11/2026", s.Data);
            Assert.Equal("Leoas do Vale", s.Mandante);
            Assert.Equal("Estrela Azul", s.Visitante);

            Assert.Equal(new[] { 1, 7, 10, 20 }, s.JogadorasMandante.Select(j => j.Numero));
            Assert.Equal("Gabriela Maria Pena Duarte", s.JogadorasMandante[1].Nome);
            Assert.True(s.JogadorasMandante[1].Titular);
            Assert.False(s.JogadorasMandante[2].Titular);

            Assert.Equal(new[] { 12, 5, 9 }, s.JogadorasVisitante.Select(j => j.Numero));
            // Nome cortado pela súmula termina numa letra solta.
            Assert.Equal("Karol Stefani da Costa M", s.JogadorasVisitante[1].Nome);
        }

        [Fact]
        public void Ler_SubstituicoesPeloNumeroEComMinutoDoJogo()
        {
            var s = Ler(Sumula())!;

            Assert.Equal(3, s.Substituicoes.Count);
            Assert.Equal(new SubstituicaoSumula(true, 7, 10, 46), s.Substituicoes[0]);
            Assert.Equal(new SubstituicaoSumula(false, 5, 9, 57), s.Substituicoes[1]);
            Assert.Equal(new SubstituicaoSumula(true, 1, 20, 90), s.Substituicoes[2]);
        }

        [Fact]
        public void Ler_SemRelacaoDeJogadores()
        {
            Assert.Null(Ler(new List<IReadOnlyList<Palavra>> { Linha(700, ("Súmula", 50)).ToList() }));
        }

        [Theory]
        [InlineData("57:00", "2T", 57)]
        [InlineData("36:00", "1T", 36)]
        [InlineData("-", "INT", 46)]
        [InlineData("+ 7", "2T", 90)]
        [InlineData("+ 2", "1T", 45)]
        [InlineData("", "2T", null)]
        public void Minuto_DoTempoEDaSigla(string tempo, string sigla, int? esperado)
        {
            Assert.Equal(esperado, Minuto(tempo, sigla));
        }

        // ── Casamento com o elenco ──────────────────────────────────────────

        private static Jogador J(int id, string nome, int? camisa = null, string? primeiro = null, string? ultimo = null) =>
            new() { Id = id, Nome = nome, NumeroCamisa = camisa, PrimeiroNome = primeiro, UltimoNome = ultimo };

        [Fact]
        public void CasarJogadoras_DoMaisForteAoMaisFraco()
        {
            var elenco = new List<Jogador>
            {
                J(1, "Marta"),                          // apelido = primeiro nome
                J(2, "Gabi Duarte"),                    // começo de palavra + sobrenome
                J(3, "Lodi", camisa: 10),               // apelido = sobrenome, com camisa
                J(4, "P. Garcia"),                      // inicial + sobrenome
                J(5, "Zica"),                           // ninguém na súmula
            };
            var sumula = new List<JogadoraSumula>
            {
                new(1, "Marta Teste Goleira", true),
                new(7, "Gabriela Maria Pena Duarte", true),
                new(10, "Joana Lodi", false),
                new(20, "Paula Andrea Garcia", false),
                new(30, "Fulana de Tal", false),
            };

            var r = FpfSumulaService.CasarJogadoras(elenco, sumula);

            Assert.Equal(1, r[1].Id);
            Assert.Equal(2, r[7].Id);
            Assert.Equal(3, r[10].Id);
            Assert.Equal(4, r[20].Id);
            Assert.False(r.ContainsKey(30));
        }

        [Fact]
        public void CasarJogadoras_UsaNomeCompletoDoCadastro()
        {
            var elenco = new List<Jogador> { J(1, "Baiana", primeiro: "Iolanda", ultimo: "Ramos Santos") };
            var r = FpfSumulaService.CasarJogadoras(elenco, new() { new(1, "Iolanda Ramos Santos", true) });
            Assert.Equal(1, r[1].Id);
        }

        [Fact]
        public void CasarJogadoras_AmbiguoFicaSemPar()
        {
            // Duas jogadoras diferentes que servem e nada que desempate: melhor sem
            // escalação que errada. (O mesmo nome duas vezes é cadastro duplicado.)
            var elenco = new List<Jogador> { J(1, "Ana Lima"), J(2, "A. Lima") };
            var r = FpfSumulaService.CasarJogadoras(elenco, new() { new(8, "Ana Lima Souza", true) });
            Assert.Empty(r);
        }

        [Fact]
        public void CasarJogadoras_EmpateDesfeitoPelaCamisa()
        {
            var elenco = new List<Jogador> { J(1, "Ana Lima", camisa: 4), J(2, "Ana Lima", camisa: 8) };
            var r = FpfSumulaService.CasarJogadoras(elenco, new() { new(8, "Ana Lima Souza", true) });
            Assert.Equal(2, r[8].Id);
        }

        [Fact]
        public void CasarJogadoras_ApelidoSobrenomeComumNaoCasa()
        {
            var elenco = new List<Jogador> { J(1, "Silva", camisa: 9) };
            var r = FpfSumulaService.CasarJogadoras(elenco, new() { new(9, "Maria da Silva", true) });
            Assert.Empty(r);
        }

        [Theory]
        [InlineData("Je Soares", "Jessica Soares da Silva")]   // primeiro nome pelas duas letras
        [InlineData("Ivana Ferreira Fuso", "Ivana Fuso")]       // súmula contida no cadastro
        [InlineData("Valverde", "Laura Valverde Moreira")]      // sobrenome longo, sem camisa
        public void CasarJogadoras_CasosDoPaulistaoFeminino(string cadastro, string naSumula)
        {
            var r = FpfSumulaService.CasarJogadoras(new List<Jogador> { J(1, cadastro) },
                new() { new(5, naSumula, true), new(8, "Fulana de Tal", true) });
            Assert.Equal(1, Assert.Single(r).Value.Id);
            Assert.Equal(5, r.Keys.Single());
        }

        [Fact]
        public void CasarJogadoras_SobrenomeLongoRepetidoNaSumulaFicaSemPar()
        {
            var r = FpfSumulaService.CasarJogadoras(new List<Jogador> { J(1, "Valverde") },
                new() { new(5, "Laura Valverde Moreira", true), new(8, "Ana Valverde", false) });
            Assert.Empty(r);
        }

        [Fact]
        public void CasarJogadoras_CadastroDuplicadoComAMesmaCamisaFicaComUmaSo()
        {
            var elenco = new List<Jogador>
            {
                new() { Id = 1, Nome = "Bruna Calderan", NumeroCamisa = 2 },
                new() { Id = 2, Nome = "Bruna Calderan", NumeroCamisa = 2, Posicao = "ZAG" },
            };
            var r = FpfSumulaService.CasarJogadoras(elenco, new() { new(2, "Bruna Rafagnin Calderan", true) });
            Assert.Equal(2, r[2].Id);   // a que tem posição
        }

        [Fact]
        public void CasarJogadoras_DuplicadaDeOutraCamisaNaoPegaAJogadoraErrada()
        {
            // Duas "Taina" de camisa 1 (a goleira, cadastrada duas vezes) e a Tainá
            // Maranhão de camisa 11: a Tainá 11 da súmula é a Maranhão.
            var elenco = new List<Jogador>
            {
                new() { Id = 1, Nome = "Taina", NumeroCamisa = 1 },
                new() { Id = 2, Nome = "Taina", NumeroCamisa = 1 },
                new() { Id = 3, Nome = "Taina Maranhao", NumeroCamisa = 11 },
            };
            var r = FpfSumulaService.CasarJogadoras(elenco, new() { new(11, "Tainá Jose Lopes", true) });
            Assert.Equal(3, r[11].Id);
        }

        [Fact]
        public void CasarJogadoras_NomeCortadoNaSumulaETrechoDoSobrenomeComCamisa()
        {
            var elenco = new List<Jogador>
            {
                new() { Id = 1, Nome = "Eduarda Aparecida da Silva dos Santos" },
                new() { Id = 2, Nome = "Bia Menezes", NumeroCamisa = 23 },
                new() { Id = 3, Nome = "Andressinha", NumeroCamisa = 20 },
            };
            var r = FpfSumulaService.CasarJogadoras(elenco, new()
            {
                new(27, "Eduarda Aparecida da Silva dos Sa", true),
                new(23, "Beatriz Ferreira de Menezes", false),
                new(20, "Andressa Cavalari Machry", true),
            });
            Assert.Equal(1, r[27].Id);
            Assert.Equal(2, r[23].Id);
            Assert.Equal(3, r[20].Id);
        }

        [Fact]
        public void CasarJogadoras_DuasLetrasSoValemParaOPrimeiroNome()
        {
            var r = FpfSumulaService.CasarJogadoras(new List<Jogador> { J(1, "Ana So Lima") },
                new() { new(5, "Ana Maria Lima", true) });
            Assert.Empty(r);
        }
    }
}
