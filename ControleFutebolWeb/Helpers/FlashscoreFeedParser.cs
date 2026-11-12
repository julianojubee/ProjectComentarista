using System.Text.RegularExpressions;

namespace ControleFutebolWeb.Helpers
{
    /// <summary>
    /// Leitura dos feeds de partida do Flashscore (flashscore.ninja/.../x/feed/...).
    ///
    /// Os feeds são texto, não JSON: registros separados por "~", campos por "¬" e
    /// chave/valor por "÷" ("AA÷OQjAtf65¬AD÷1787779800¬~..."). A mesma chave pode se
    /// repetir dentro de um registro — é assim que o Flashscore põe dois lances num só
    /// (pênalti marcado + pênalti convertido) —, então cada registro vira uma lista de
    /// pares, não um dicionário.
    ///
    /// Feeds usados (o sufixo é o id da partida, ex.: OQjAtf65):
    ///   dc_1_{id}     resumo: status (DA), placar (DG/DH), disputa de pênaltis (RPA/RPB)
    ///   df_sui_1_{id} súmula: gols, gols contra, pênaltis, cartões, por período
    ///   df_st_1_{id}  estatísticas de time, por período (fica só o jogo inteiro)
    /// </summary>
    public static class FlashscoreFeedParser
    {
        public static List<List<KeyValuePair<string, string>>> Registros(string? feed)
        {
            var registros = new List<List<KeyValuePair<string, string>>>();
            if (string.IsNullOrEmpty(feed)) return registros;

            foreach (var bruto in feed.Split('~'))
            {
                var pares = new List<KeyValuePair<string, string>>();
                foreach (var campo in bruto.Split('¬'))
                {
                    var i = campo.IndexOf('÷');
                    if (i <= 0) continue;
                    pares.Add(new(campo[..i].Trim(), campo[(i + 1)..]));
                }
                if (pares.Count > 0) registros.Add(pares);
            }

            return registros;
        }

        private static string? Valor(List<KeyValuePair<string, string>> registro, string chave) =>
            registro.FirstOrDefault(p => p.Key == chave).Value;

        private static int? Inteiro(List<KeyValuePair<string, string>> registro, string chave) =>
            int.TryParse(Valor(registro, chave), out var n) ? n : null;

        // ── Resumo (dc_1_{id}) ───────────────────────────────────────────────

        public enum SituacaoPartida { Agendada, EmAndamento, Encerrada, Outra }

        public record Resumo(
            SituacaoPartida Situacao, int? PlacarCasa, int? PlacarVisitante,
            int? PenaltisCasa, int? PenaltisVisitante);

        /// <summary>
        /// DA é o estado da partida (1 = não começou, 2 = em andamento, 3 = encerrada).
        /// O placar é DG/DH, não DE/DF: em jogo decidido nos pênaltis o Flashscore soma
        /// um gol ao vencedor em DE/DF (2×2 e 3×0 nos pênaltis aparece como DE 3, DF 2),
        /// e DG/DH guarda o placar do jogo. Na disputa, RPA/RPB.
        /// </summary>
        public static Resumo? LerResumo(string? feed)
        {
            var registro = Registros(feed).FirstOrDefault(r => r.Any(p => p.Key == "DA"));
            if (registro == null) return null;

            var situacao = Inteiro(registro, "DA") switch
            {
                1 => SituacaoPartida.Agendada,
                2 => SituacaoPartida.EmAndamento,
                3 => SituacaoPartida.Encerrada,
                _ => SituacaoPartida.Outra,
            };

            var casa = Inteiro(registro, "DG") ?? Inteiro(registro, "DE");
            var visitante = Inteiro(registro, "DH") ?? Inteiro(registro, "DF");

            return new Resumo(situacao, casa, visitante,
                Inteiro(registro, "RPA"), Inteiro(registro, "RPB"));
        }

        // ── Súmula (df_sui_1_{id}) ───────────────────────────────────────────

        public enum TipoLance { Gol, GolContra, GolPenalti, PenaltiPerdido, CartaoAmarelo, CartaoVermelho }

        /// <param name="LadoCasa">
        /// Lado do lance como o Flashscore publica (IA 1 = mandante). No gol contra é o
        /// lado BENEFICIADO — a autora é do time adversário.
        /// </param>
        /// <param name="Minuto">Minuto sem acréscimo ("90+6'" → 90); na disputa de pênaltis, a ordem da cobrança.</param>
        /// <param name="NomeDoPerfil">
        /// Nome tirado do link do perfil ("/jogador/soledad-jaimes/h2lCbrAJ/" → "soledad jaimes").
        /// A súmula às vezes traz só o primeiro nome ("Soledad"), que não casa com o
        /// cadastro abreviado da api-football ("S. Jaimes"); o link traz o nome completo.
        /// </param>
        public record Lance(
            TipoLance Tipo, bool LadoCasa, int Minuto, string? IdJogador, string Nome, bool DisputaPenaltis,
            string? NomeDoPerfil = null);

        // IE: código do lance. 5 ("Pênalti marcado") é a marcação da penalidade e fica
        // de fora — o gol ou o erro vem no código seguinte do mesmo registro.
        private const string IeCartaoAmarelo = "1";
        private const string IeCartaoVermelho = "2";
        private const string IeGol = "3";
        private const string IeGolContra = "4";
        private const string IeGolPenalti = "10";
        private const string IePenaltiPerdido = "11";

        public static List<Lance> LerLances(string? feed)
        {
            var lances = new List<Lance>();
            var disputa = false;

            foreach (var registro in Registros(feed))
            {
                // AC abre um período ("1º tempo", "2º tempo", "Prorrogação", "Pênaltis").
                var periodo = Valor(registro, "AC");
                if (periodo != null)
                {
                    disputa = periodo.Contains("nalti", StringComparison.OrdinalIgnoreCase);
                    continue;
                }

                var lado = Valor(registro, "IA");
                if (lado is not ("1" or "2")) continue;

                var minuto = MinutoDe(Valor(registro, "IB"));

                // Um registro pode trazer mais de um lance: cada IE inicia um.
                string? codigo = null, nome = null, id = null, perfil = null;
                void Fechar()
                {
                    if (codigo == null) return;

                    TipoLance? tipo = codigo switch
                    {
                        IeGol => TipoLance.Gol,
                        IeGolContra => TipoLance.GolContra,
                        IeGolPenalti => TipoLance.GolPenalti,
                        IePenaltiPerdido => TipoLance.PenaltiPerdido,
                        IeCartaoAmarelo => TipoLance.CartaoAmarelo,
                        IeCartaoVermelho => TipoLance.CartaoVermelho,
                        _ => null,
                    };

                    if (tipo != null && !string.IsNullOrWhiteSpace(nome))
                        lances.Add(new Lance(tipo.Value, lado == "1", minuto, id, nome.Trim(), disputa, perfil));
                }

                foreach (var (chave, valor) in registro)
                {
                    switch (chave)
                    {
                        case "IE":
                            Fechar();
                            codigo = valor; nome = null; id = null; perfil = null;
                            break;
                        case "IF":
                            nome ??= valor;
                            break;
                        case "IU":
                            perfil ??= NomeDoLink(valor);
                            break;
                        case "IM":
                            id ??= string.IsNullOrWhiteSpace(valor) ? null : valor;
                            break;
                    }
                }
                Fechar();
            }

            return lances;
        }

        /// <summary>"/jogador/soledad-jaimes/h2lCbrAJ/" → "soledad jaimes". Sem acento: o slug não tem.</summary>
        internal static string? NomeDoLink(string? link)
        {
            var m = Regex.Match(link ?? "", @"/jogador/([a-z0-9-]+)/");
            if (!m.Success) return null;
            var nome = m.Groups[1].Value.Replace('-', ' ').Trim();
            return nome.Length == 0 ? null : nome;
        }

        private static int MinutoDe(string? texto)
        {
            var digitos = Regex.Match(texto ?? "", @"\d+").Value;
            return int.TryParse(digitos, out var m) ? m : 0;
        }

        // ── Estatísticas (df_st_1_{id}) ──────────────────────────────────────

        /// <summary>
        /// Id da estatística no Flashscore (SD, o mesmo em qualquer idioma) → chave da
        /// api-football, que é o que Jogo.EstatisticasJson guarda e a tela sabe ler.
        /// "Faltas Cobradas" (15) e "Laterais Cobrados" (18) não têm equivalente e ficam
        /// de fora; a falta cometida é a 21.
        /// </summary>
        private static readonly Dictionary<string, (string Chave, bool Percentual)> ChavesTime = new()
        {
            ["12"] = ("Ball Possession", true),
            ["34"] = ("Total Shots", false),
            ["13"] = ("Shots on Goal", false),
            ["14"] = ("Shots off Goal", false),
            ["16"] = ("Corner Kicks", false),
            ["17"] = ("Offsides", false),
            ["21"] = ("Fouls", false),
        };

        /// <summary>
        /// Estatísticas do jogo inteiro (o primeiro bloco SE do feed; os seguintes são
        /// de cada tempo), por lado, já com as chaves da api-football.
        /// </summary>
        public static (Dictionary<string, string> Casa, Dictionary<string, string> Visitante) LerEstatisticas(string? feed)
        {
            var casa = new Dictionary<string, string>();
            var visitante = new Dictionary<string, string>();
            var blocos = 0;

            foreach (var registro in Registros(feed))
            {
                if (Valor(registro, "SE") != null)
                {
                    if (++blocos > 1) break;
                    continue;
                }

                var sd = Valor(registro, "SD");
                if (sd == null || !ChavesTime.TryGetValue(sd, out var destino)) continue;

                var h = Valor(registro, "SH");
                var a = Valor(registro, "SI");
                if (string.IsNullOrWhiteSpace(h) || string.IsNullOrWhiteSpace(a)) continue;

                casa[destino.Chave] = Formatar(h, destino.Percentual);
                visitante[destino.Chave] = Formatar(a, destino.Percentual);
            }

            return (casa, visitante);
        }

        private static string Formatar(string valor, bool percentual)
        {
            var limpo = valor.Trim();
            return percentual && !limpo.EndsWith('%') ? limpo + "%" : limpo;
        }

        // ── Página (feed_sign) ───────────────────────────────────────────────

        /// <summary>
        /// Assinatura que os feeds exigem no header x-fsign. Vem em qualquer página de
        /// partida ("feed_sign":"SW9D1eZo") e muda quando o site publica versão nova.
        /// </summary>
        public static string? LerAssinatura(string? html)
        {
            var m = Regex.Match(html ?? "", "feed_sign\"\\s*:\\s*\"([A-Za-z0-9]+)\"");
            return m.Success ? m.Groups[1].Value : null;
        }
    }
}
