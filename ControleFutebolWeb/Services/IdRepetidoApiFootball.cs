using ControleFutebolWeb.Helpers;

namespace ControleFutebolWeb.Services
{
    /// <summary>
    /// A api-football às vezes manda o MESMO id para duas pessoas da partida: gêmeos do
    /// mesmo clube (Jesús e José Sagredo), o goleiro e um meia (Richard e Melk) ou
    /// homônimos de clubes diferentes (os dois Y. Quiñónez). Como tudo é gravado pelo id,
    /// os números dos dois iam para um cadastro só.
    ///
    /// Aqui o fixture é corrigido antes de qualquer gravação: cada id fica com o dono do
    /// cadastro e a outra pessoa recebe o id dela (ou nenhum, e aí segue o caminho normal
    /// de jogador sem id). Linha de estatística que não dá para atribuir com segurança é
    /// descartada: falta de número se nota, número de outro jogador não.
    /// </summary>
    internal static class IdRepetidoApiFootball
    {
        internal record Cadastro(
            long? IdApi, string Nome, string? NomeCompleto, int? Numero, string? Posicao,
            int? TimeIdApi, int? SelecaoIdApi = null)
        {
            public bool EhDoTime(int time) => TimeIdApi == time || SelecaoIdApi == time;
        }

        // Um escalado como veio da API. Jogador.Id pode mudar; IdOriginal não.
        private sealed class Escalado(int time, int idOriginal, bool titular, AfLineupPlayerInfo jogador)
        {
            public int Time { get; } = time;
            public int IdOriginal { get; } = idOriginal;
            public bool Titular { get; } = titular;
            public AfLineupPlayerInfo Jogador { get; } = jogador;
            public bool Trocado => (Jogador.Id ?? 0) != IdOriginal;
        }

        // Diferença de minutos aceita entre a estatística e o que as trocas indicam.
        private const int ToleranciaMinutos = 2;

        /// <summary>Corrige o fixture no lugar e devolve o que foi feito, para o log.</summary>
        internal static List<string> Separar(AfFixture fx, IReadOnlyList<Cadastro> cadastros)
        {
            var avisos = new List<string>();
            var escalados = fx.Lineups
                .SelectMany(l => l.StartXI.Select(p => new Escalado(l.Team.Id, p.Player.Id ?? 0, true, p.Player))
                    .Concat(l.Substitutes.Select(p => new Escalado(l.Team.Id, p.Player.Id ?? 0, false, p.Player))))
                .ToList();
            if (escalados.Count == 0) return avisos;

            // Lidas antes da escalação mudar: as trocas ainda usam os ids da fonte.
            var minutos = escalados.ToDictionary(e => e, e => MinutosEsperados(fx, escalados, e));

            SepararEscalacao(escalados, cadastros, avisos);
            SepararEventos(fx, escalados);
            foreach (var time in fx.Players)
                SepararEstatisticas(time, escalados, minutos, cadastros, avisos);

            return avisos;
        }

        // ── Escalação ─────────────────────────────────────────────────────────

        private static void SepararEscalacao(
            List<Escalado> escalados, IReadOnlyList<Cadastro> cadastros, List<string> avisos)
        {
            foreach (var grupo in escalados.Where(e => e.IdOriginal > 0).GroupBy(e => e.IdOriginal).ToList())
            {
                var dono = cadastros.FirstOrDefault(c => c.IdApi == grupo.Key);
                if (dono == null) continue;

                List<Escalado> outros;
                if (grupo.Count() > 1)
                {
                    var donoEscalado = MelhorUnico(grupo, e =>
                        4 * NotaNome(e.Jogador.Name, dono) +
                        (dono.EhDoTime(e.Time) ? 2 : 0) +
                        (dono.Numero != null && dono.Numero == e.Jogador.Number ? 1 : 0));
                    if (donoEscalado == null) continue;
                    outros = grupo.Where(e => !ReferenceEquals(e, donoEscalado)).ToList();
                }
                else
                {
                    // Sozinho com o id, mas num clube que não é o do dono e que já tem outro
                    // jogador com esse nome e número: é ele, não uma transferência. O prenome
                    // tem de ser outro, senão pode ser um cadastro duplicado do próprio dono.
                    var unico = grupo.Single();
                    if (dono.EhDoTime(unico.Time) ||
                        Outro(unico, dono, escalados, cadastros, exigeNome: true) is not { IdApi: > 0 } homonimo ||
                        !PrenomeDiferente(homonimo, dono))
                        continue;
                    outros = new List<Escalado> { unico };
                }

                foreach (var e in outros)
                {
                    // Quando a fonte repete também o nome do dono, sobra o número da camisa.
                    var outro = Outro(e, dono, escalados, cadastros, exigeNome: NotaNome(e.Jogador.Name, dono) == 0);

                    // Mesmo nome, mesmo clube e nenhum outro cadastro: pode ser a mesma
                    // pessoa listada duas vezes. Fica como veio, sem criar jogador novo.
                    if (outro == null && dono.EhDoTime(e.Time) && NotaNome(e.Jogador.Name, dono) > 0) continue;

                    e.Jogador.Id = (int?)outro?.IdApi;
                    e.Jogador.IdRepetido = grupo.Key;
                    avisos.Add($"id {grupo.Key} é de {dono.Nome}; {e.Jogador.Name} (camisa {e.Jogador.Number}) " +
                               (outro == null ? "importado sem id" : $"importado como {outro.Nome}"));
                }
            }
        }

        private static Cadastro? Outro(Escalado e, Cadastro dono, List<Escalado> escalados,
            IReadOnlyList<Cadastro> cadastros, bool exigeNome)
        {
            var candidatos = cadastros.Where(c =>
                !ReferenceEquals(c, dono) && c.EhDoTime(e.Time) &&
                c.Numero != null && c.Numero == e.Jogador.Number &&
                (e.Jogador.Pos == null || string.IsNullOrEmpty(c.Posicao) || (e.Jogador.Pos == "G") == (c.Posicao == "Goleiro")) &&
                (!exigeNome || NotaNome(e.Jogador.Name, c) > 0) &&
                !JaEscalado(c, escalados)).Take(2).ToList();
            return candidatos.Count == 1 ? candidatos[0] : null;
        }

        private static bool JaEscalado(Cadastro c, List<Escalado> escalados) =>
            c.IdApi > 0 && escalados.Any(x => x.IdOriginal == c.IdApi || x.Jogador.Id == c.IdApi);

        // ── Eventos ───────────────────────────────────────────────────────────

        private static void SepararEventos(AfFixture fx, List<Escalado> escalados)
        {
            foreach (var ev in fx.Events)
            {
                Corrigir(ev.Player, ev.Team.Id);
                if (ev.Assist != null) Corrigir(ev.Assist, ev.Team.Id);
            }

            void Corrigir(AfPlayerRef r, int time)
            {
                if (!(r.Id > 0)) return;
                var donos = escalados.Where(e => e.Time == time && e.IdOriginal == r.Id).ToList();
                if (!donos.Any(e => e.Trocado)) return;

                if (donos.Count > 1)
                    donos = donos.Where(e => NomeJogadorHelper.Corresponde(e.Jogador.Name, r.Name ?? "")).ToList();

                // Nomes iguais: o lance não diz de qual dos dois é, e fica como veio.
                if (donos.Count != 1 || !donos[0].Trocado) return;
                r.Id = donos[0].Jogador.Id;
                r.Name = donos[0].Jogador.Name;
            }
        }

        // ── Estatísticas ──────────────────────────────────────────────────────

        private static void SepararEstatisticas(
            AfPlayerTeam time, List<Escalado> escalados, Dictionary<Escalado, int?> minutos,
            IReadOnlyList<Cadastro> cadastros, List<string> avisos)
        {
            var doTime = escalados.Where(e => e.Time == time.Team.Id).ToList();
            if (doTime.Count == 0) return;

            var idsComLinha = time.Players.Select(p => p.Player.Id).ToHashSet();

            foreach (var linhas in time.Players.Where(p => p.Player.Id > 0).GroupBy(p => p.Player.Id).ToList())
            {
                var id = linhas.Key;
                var comEsseId = doTime.Where(e => e.IdOriginal == id).ToList();

                if (linhas.Count() == 1)
                {
                    if (comEsseId.Count == 1 && comEsseId[0].Trocado)
                        Atribuir(linhas.Single(), comEsseId[0]);
                    continue;
                }

                var cadastroDono = cadastros.FirstOrDefault(c => c.IdApi == id);
                var dono = comEsseId.FirstOrDefault(e => !e.Trocado);

                // Quem pode ser a outra pessoa: os demais com o mesmo id na escalação ou,
                // se a escalação só tem um, quem foi escalado e ficou sem estatística.
                var outros = comEsseId.Where(e => !ReferenceEquals(e, dono)).ToList();
                if (outros.Count == 0)
                    outros = doTime.Where(e => e.IdOriginal != id && !idsComLinha.Contains(e.IdOriginal)).ToList();

                var linhaDono = LinhaDoDono(linhas.ToList(), dono, cadastroDono, minutos);
                if (linhaDono == null)
                {
                    foreach (var l in linhas) time.Players.Remove(l);
                    avisos.Add($"id {id} ({linhas.First().Player.Name}): {linhas.Count()} estatísticas no mesmo jogo " +
                               $"({string.Join(" e ", linhas.Select(l => $"{Minutos(l)} min"))}) sem como saber de quem é cada uma; nenhuma gravada");
                    continue;
                }

                foreach (var l in linhas.Where(l => !ReferenceEquals(l, linhaDono)))
                {
                    var possiveis = outros.Where(o => minutos[o] is not int m || Math.Abs(m - Minutos(l)) <= ToleranciaMinutos).ToList();
                    if (possiveis.Count > 1)
                    {
                        var peloNome = possiveis.Where(o => NomeJogadorHelper.Corresponde(o.Jogador.Name, l.Player.Name)).ToList();
                        if (peloNome.Count == 1) possiveis = peloNome;
                    }

                    if (possiveis.Count == 1)
                    {
                        avisos.Add($"id {id}: estatística de {Minutos(l)} min gravada para {possiveis[0].Jogador.Name}, não para {linhaDono.Player.Name}");
                        Atribuir(l, possiveis[0]);
                        outros.Remove(possiveis[0]);
                        continue;
                    }

                    // Fora da escalação da fonte (ela também funde os dois): vale o cadastro
                    // do clube com o nome completo que a estatística traz.
                    var pelosCadastros = cadastros.Where(c =>
                        c.IdApi > 0 && c.IdApi != id && c.EhDoTime(time.Team.Id) &&
                        !JaEscalado(c, escalados) && !idsComLinha.Contains((int)c.IdApi.Value) &&
                        NotaNome(l.Player.Name, c) == 2).Take(2).ToList();
                    if (pelosCadastros.Count == 1 &&
                        (cadastroDono == null || NotaNome(l.Player.Name, cadastroDono) < 2))
                    {
                        avisos.Add($"id {id}: estatística de {Minutos(l)} min gravada para {l.Player.Name}, não para {cadastroDono?.Nome}");
                        l.Player.Id = (int)pelosCadastros[0].IdApi!.Value;
                        continue;
                    }

                    time.Players.Remove(l);
                    avisos.Add($"id {id}: segunda estatística ({Minutos(l)} min) sem dono identificado; não gravada");
                }
            }
        }

        private static void Atribuir(AfPlayerStats linha, Escalado e)
        {
            linha.Player.Id = e.Jogador.Id ?? 0;
            linha.Player.Name = e.Jogador.Name;
        }

        // Em ordem de confiança: defesas (só o goleiro tem), minutos e nome.
        private static AfPlayerStats? LinhaDoDono(
            List<AfPlayerStats> linhas, Escalado? dono, Cadastro? cadastro,
            Dictionary<Escalado, int?> minutos)
        {
            if (cadastro?.Posicao == "Goleiro")
            {
                var comDefesa = linhas.Where(l => l.Statistics.FirstOrDefault()?.Goals?.Saves > 0).ToList();
                if (comDefesa.Count == 1) return comDefesa[0];
            }

            if (dono != null && minutos[dono] is int esperado)
            {
                var porMinuto = MelhorUnico(linhas, l => -Math.Abs(Minutos(l) - esperado));
                if (porMinuto != null && Math.Abs(Minutos(porMinuto) - esperado) <= ToleranciaMinutos)
                    return porMinuto;
            }

            return cadastro == null ? null : MelhorUnico(linhas, l =>
                2 * NotaNome(l.Player.Name, cadastro) +
                (cadastro.Numero != null && l.Statistics.FirstOrDefault()?.Games?.Number == cadastro.Numero ? 1 : 0));
        }

        // Até 90: os acréscimos contam em alguns jogos e em outros não.
        private static int Minutos(AfPlayerStats l) =>
            Math.Min(90, l.Statistics.FirstOrDefault()?.Games?.Minutes ?? 0);

        /// <summary>Minutos em campo pela escalação e pelas trocas; null quando não dá para saber.</summary>
        private static int? MinutosEsperados(AfFixture fx, List<Escalado> escalados, Escalado e)
        {
            var trocas = fx.Events.Where(ev => ev.Type.Equals("subst", StringComparison.OrdinalIgnoreCase)).ToList();
            if (e.IdOriginal <= 0 || trocas.Count == 0) return null;

            var dele = trocas.Where(ev => ev.Player.Id == e.IdOriginal || ev.Assist?.Id == e.IdOriginal).ToList();
            if (dele.Count == 0)
                return e.Titular ? 90 : 0;

            // Mais de uma troca no mesmo id, ou id de dois escalados: a troca pode ser do outro.
            if (dele.Count > 1 || escalados.Count(x => x.IdOriginal == e.IdOriginal) > 1) return null;

            // Titular só pode sair e reserva só pode entrar, seja qual for o lado em que
            // a fonte o colocou no lance.
            var minuto = dele[0].Time.Elapsed;
            return e.Titular ? Math.Min(90, minuto) : Math.Max(0, 90 - minuto);
        }

        // ── Nomes ─────────────────────────────────────────────────────────────

        // 2 = bate com o nome completo; 1 = só com o nome de tela, que a escalação
        // abrevia ("J. Sagredo" serve para os dois irmãos); 0 = não bate.
        private static int NotaNome(string nome, Cadastro c)
        {
            if (!string.IsNullOrWhiteSpace(c.NomeCompleto) && CabeNoCompleto(nome, c.NomeCompleto)) return 2;
            if (!NomeJogadorHelper.Corresponde(nome, c.Nome)) return InicialESobrenome(nome, c.Nome) ? 1 : 0;
            return NomeJogadorHelper.Normalizar(nome) == NomeJogadorHelper.Normalizar(c.Nome) && !c.Nome.Contains('.') ? 2 : 1;
        }

        private static bool PrenomeDiferente(Cadastro a, Cadastro b) =>
            !string.IsNullOrWhiteSpace(a.NomeCompleto) && !string.IsNullOrWhiteSpace(b.NomeCompleto) &&
            NomeJogadorHelper.Normalizar(a.NomeCompleto).Split(' ')[0] != NomeJogadorHelper.Normalizar(b.NomeCompleto).Split(' ')[0];

        // "Yimar Parra" x "Y. A. Parra".
        private static bool InicialESobrenome(string a, string b)
        {
            var x = NomeJogadorHelper.Normalizar(a).Split(' ');
            var y = NomeJogadorHelper.Normalizar(b).Split(' ');
            return x.Length > 1 && y.Length > 1 && x[0][0] == y[0][0] && x[^1] == y[^1] &&
                   (x[0].TrimEnd('.').Length == 1 || y[0].TrimEnd('.').Length == 1);
        }

        private static bool CabeNoCompleto(string nome, string completo)
        {
            var partes = NomeJogadorHelper.Normalizar(nome).Split(' ').Select(p => p.TrimEnd('.')).ToList();
            var todas = NomeJogadorHelper.Normalizar(completo).Split(' ');
            if (partes[0].Length == 0) return false;
            var primeiroBate = partes[0].Length == 1 ? todas[0][0] == partes[0][0] : todas[0] == partes[0];
            return primeiroBate && partes.Skip(1).All(p =>
                p.Length == 1 ? todas.Skip(1).Any(t => t[0] == p[0]) : todas.Contains(p));
        }

        private static T? MelhorUnico<T>(IEnumerable<T> itens, Func<T, int> nota) where T : class
        {
            var ordem = itens.Select(i => (Item: i, Nota: nota(i))).OrderByDescending(x => x.Nota).Take(2).ToList();
            return ordem.Count == 1 || (ordem.Count == 2 && ordem[0].Nota > ordem[1].Nota) ? ordem[0].Item : null;
        }
    }
}
