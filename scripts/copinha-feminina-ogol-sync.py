"""Copinha Feminina 2026: placares, lances e mata-mata pelo ogol.com.br.

Os jogos foram criados por copinha-feminina-2026-ogol.sql com linkdetalhes 'ogol:<id>'.
Nenhuma fonte do sistema atualiza esses jogos: o OgolService está desligado porque o
Cloudflare barra o IP do VPS. Por isso este script roda NA MÁQUINA DO ANALISTA (IP
residencial, que o ogol atende). Ele lê o ogol e escreve SQL na saída padrão, que vai
para o banco pelo ssh. No cmd (o pipe do PowerShell pode estragar os acentos), a
partir da pasta do repositório:

    python scripts\\copinha-feminina-ogol-sync.py | ssh root@76.13.160.202 "sudo -u postgres psql -d projectcomentarista -v ON_ERROR_STOP=1 -f -"

O SQL gerado pode ser rodado quantas vezes quiser:
  1. cria os jogos do mata-mata (QF/SF/F) assim que o confronto aparece no ogol;
  2. data e hora dos jogos ainda 'Agendado', se o ogol remarcou;
  3. placar, pênaltis e status 'Finalizado' dos jogos que o ogol já mostra com
     resultado. Só vale para jogo que começou há mais de 150 minutos: no jogo em
     andamento o ogol mostra o placar parcial na mesma coluna;
  4. gols, cartões e assistências dos jogos encerrados nos últimos --dias dias
     (padrão 3; --todos pega o torneio inteiro). Para cada jogo lido, o que havia
     de gol/cartão/assistência é trocado pelo que o ogol publica.
     - gols e cartões vêm da ficha da partida, com minuto e id da jogadora;
     - assistências vêm da aba "performance", que só diz QUEM deu e quantas. O
       minuto é o do gol do mesmo time ainda sem assistência (o primeiro, em
       ordem), nunca um gol marcado pela própria jogadora;
     - gols vêm da lista de autores do cabeçalho da partida (a ficha às vezes não
       desenha o ícone do gol);
     - jogadora que aparece no lance e não está no elenco importado é criada no
       time (mesma chave do copinha-feminina-jogadoras-ogol.py);
  5. escalação dos mesmos jogos (titulares nos slots da formação, reservas no banco),
     gravada como a escalação compartilhada do jogo. É dela que o botão "Última
     escalação" da análise do próximo jogo puxa o XI. Não passa por cima de uma
     escalação compartilhada vinda de outra fonte nem da análise de ninguém;
  6. número da camisa de cada jogadora que entrou na súmula: o usado na Copinha
     (jogo mais recente) substitui o do cadastro.

Só usa a biblioteca padrão do Python.
"""
import argparse
import datetime as dt
import html
import re
import sys
import time
import urllib.error
import urllib.request

EDICAO = "225399"
COMPETICAO = "Copinha Feminina"
TEMPORADA = 2026
# Chave da jogadora na base (jogadores.observacoes): este prefixo + id no ogol + ")"
OBS = "Importada do ogol (id "
UA = ("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 "
      "(KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36")
FUSO = dt.timezone(dt.timedelta(hours=-3))  # o ogol publica em horário de Brasília
INICIO_A_FIM = dt.timedelta(minutes=150)

# Id da equipe no ogol -> nome do time na base (o mesmo de copinha-feminina-2026-ogol.sql)
TIMES = {
    "385103": "Ação Sub-20 (F)",
    "340402": "Aliança Sub-20 (F)",
    "271443": "Atlético Mineiro Sub-20 (F)",
    "271444": "Botafogo Sub-20 (F)",
    "329878": "Centro Olímpico Sub-20 (F)",
    "270085": "Corinthians Sub-20 (F)",
    "349474": "Criciúma Sub-20 (F)",
    "271449": "Ferroviária Sub-20 (F)",
    "271450": "Flamengo Sub-20 (F)",
    "271451": "Fluminense Sub-20 (F)",
    "271453": "Grêmio Sub-20 (F)",
    "271454": "Internacional Sub-20 (F)",
    "329881": "Palmeiras Sub-20 (F)",
    "273287": "RB Bragantino Sub-20 (F)",
    "271458": "Santos Sub-20 (F)",
    "271115": "São Paulo Sub-20 (F)",
    "309578": "Sport Sub-20 (F)",
    "385106": "Tarumã Sub-20 (F)",
    "223774": "Vasco Sub-20 (F)",
    "301698": "Vitória Sub-20 (F)",
}

# Fase do mata-mata no ogol -> Jogo.Grupo (padrão da api-football, casado pelas fases)
MATA_MATA = {"QF": "Quarter-finals", "SF": "Semi-finals", "F": "Final"}

# "80'", "90+5'", "68' (g.c.)", "52' (pen.)" — o mesmo MinutoRegex do OgolService
MINUTO = re.compile(r"(\d+)(?:\s*\+\s*\d+)?\s*'\s*(?:\(([^)]*)\))?")

_ultima = 0.0


def baixar(rota, tentativas=3):
    """GET de uma página do ogol, no máximo uma a cada 1,5 s.

    Timeout e erro passageiro (5xx, 429, conexão caída) ganham mais duas tentativas,
    com pausa crescente: na execução agendada não há ninguém para rodar de novo.
    """
    for n in range(1, tentativas + 1):
        try:
            return _baixar(rota)
        except (TimeoutError, urllib.error.URLError, ConnectionError) as e:
            codigo = getattr(e, "code", None)
            if n == tentativas or (codigo is not None and codigo < 500 and codigo != 429):
                raise
            print(f"   aviso: {rota} falhou ({e}); nova tentativa em {10 * n}s", file=sys.stderr)
            time.sleep(10 * n)


def _baixar(rota):
    global _ultima
    espera = 1.5 - (time.monotonic() - _ultima)
    if espera > 0:
        time.sleep(espera)
    req = urllib.request.Request("https://www.ogol.com.br" + rota, headers={
        "User-Agent": UA,
        "Accept": "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8",
        "Accept-Language": "pt-BR,pt;q=0.9,en-US;q=0.8",
        "Upgrade-Insecure-Requests": "1",
        "Sec-Fetch-Dest": "document",
        "Sec-Fetch-Mode": "navigate",
        "Sec-Fetch-Site": "none",
        "Sec-Fetch-User": "?1",
    })
    try:
        with urllib.request.urlopen(req, timeout=30) as r:
            return r.read().decode("utf-8", "replace")
    finally:
        _ultima = time.monotonic()


def texto(s):
    return html.unescape(re.sub(r"<[^>]+>", "", s)).strip()


# ── Calendário ───────────────────────────────────────────────────────────────

def ler_calendario():
    jogos = {}
    for pagina in range(1, 11):
        doc = baixar(f"/edicao/-/{EDICAO}/calendario?op=calendario&page={pagina}")
        novos = 0
        for id_, linha in re.findall(
                r'<tr[^>]*id="(\d+)"[^>]*class="[^"]*parent[^"]*"[^>]*>(.*?)</tr>', doc, re.S):
            if id_ in jogos:
                continue
            tds = re.findall(r"<td([^>]*)>(.*?)</td>", linha, re.S)
            j = {"id": id_}
            for i, (attrs, conteudo) in enumerate(tds):
                m = re.search(r'class="([^"]*)"', attrs)
                cls = m.group(1) if m else ""
                if cls == "date":
                    j["dia"] = texto(conteudo)
                    j["hora"] = texto(tds[i + 1][1]) if i + 1 < len(tds) else ""
                elif cls == "text home":
                    m = re.search(r"/equipe/[^/]+/(\d+)", conteudo)
                    j["casa"] = m.group(1) if m else None
                elif cls == "text away":
                    m = re.search(r"/equipe/[^/]+/(\d+)", conteudo)
                    j["fora"] = m.group(1) if m else None
                elif cls == "phase":
                    j["fase"] = texto(conteudo)
                elif cls == "result":
                    # "2-0", "1-1(4-1 Pen.)" ou "vs" para jogo sem resultado
                    t = texto(conteudo)
                    m = re.match(r"^(\d+)\s*-\s*(\d+)", t)
                    if m:
                        j["placar"] = (int(m.group(1)), int(m.group(2)))
                    m = re.search(r"\((\d+)\s*-\s*(\d+)\s*Pen", t)
                    if m:
                        j["penaltis"] = (int(m.group(1)), int(m.group(2)))
                    m = re.search(r'href="(/jogo/[^"]+)"', conteudo)
                    j["rota"] = m.group(1) if m else f"/jogo/-/{id_}"
            jogos[id_] = j
            novos += 1
        if novos == 0:
            break
    return list(jogos.values())


def inicio(j):
    hora = j.get("hora") or "00:00"
    if not re.fullmatch(r"\d{2}:\d{2}", hora):
        hora = "00:00"
    return dt.datetime.strptime(f"{j['dia']} {hora}", "%Y-%m-%d %H:%M").replace(tzinfo=FUSO)


# ── Lances ───────────────────────────────────────────────────────────────────

def ler_ficha(doc):
    """Lances e escalação do bloco #game_report.

    Devolve (lances, atletas):
      lances  = [(lado_casa, og_id, nome, tipo, minuto)] — gols e cartões;
      atletas = [(lado_casa, og_id, nome, camisa, titular)].

    A primeira linha do bloco é a dos titulares ("zz-tpl-row game_report"), a segunda
    a dos reservas ("zz-tpl-row game_report mt") e a terceira a dos treinadores, que
    linkam /treinador/ e não entram. Cada linha tem duas colunas, casa e visitante. O
    ogol desenha os lances no cartão de cada jogadora: o ícone (span) seguido do
    minuto (div). Quem marcou duas vezes ganha um ícone só com os dois minutos.
    """
    i = doc.find('id="game_report"')
    if i < 0:
        return None
    fim = doc.find('<div class="card-data', i)
    bloco = doc[i:fim if fim > 0 else len(doc)]

    lances, atletas = [], []
    for k, linha in enumerate(re.split(r'<div class="zz-tpl-row game_report[^"]*">', bloco)[1:]):
        colunas = re.split(r'<div class="zz-tpl-col[^"]*">', linha)[1:]
        for lado_casa, coluna in zip((True, False), colunas[:2]):
            for cartao in re.split(r'<div class="player[^"]*">', coluna)[1:]:
                m = re.search(r'href="/jogador/[^/"]+/(\d+)"[^>]*>(.*?)</a>', cartao, re.S)
                ev = re.search(r'<div class="events">(.*)', cartao, re.S)
                if not m or not ev:
                    continue
                og_id, nome = m.group(1), texto(m.group(2))
                camisa = re.search(r'<div class="number[^"]*">\s*(\d+)\s*</div>', cartao)
                atletas.append((lado_casa, og_id, nome, int(camisa.group(1)) if camisa else None, k == 0))
                pendente = None
                for span, minuto in re.findall(r"(<span[^>]*>.*?</span>)|<div>(.*?)</div>", ev.group(1), re.S):
                    if span:
                        titulo = re.search(r'title="([^"]*)"', span)
                        titulo = titulo.group(1) if titulo else ""
                        pendente = {"Gols": "gol", "Amarelos": "amarelo", "Vermelhos": "vermelho"}.get(titulo)
                        continue
                    if pendente is None:
                        continue
                    for mm in MINUTO.finditer(texto(minuto)):
                        tipo = pendente
                        if tipo == "gol" and "g.c." in (mm.group(2) or "").lower():
                            tipo = "contra"
                        lances.append((lado_casa, og_id, nome, tipo, int(mm.group(1))))
                    pendente = None
    return lances, atletas


def ler_gols_cabecalho(doc):
    """Gols da lista de autores do cabeçalho: [(lado_casa, og_id, nome, tipo, minuto)].

    É a fonte dos gols porque a ficha às vezes não desenha o ícone (24/11, Flamengo x
    Vasco: o gol de Laura Mariah aos 90+3' está no cabeçalho e não no cartão dela). O
    bloco "right" é o do mandante e o "left" o do visitante. O lado devolvido é o do
    time da jogadora; no gol contra, que o ogol anota "(g.c.)", ela é do outro time.
    """
    gols = []
    achou = False
    for classe, lado_coluna in (("right", True), ("left", False)):
        m = re.search(rf'<div class="match-header-scorers {classe}">(.*?)</div>', doc, re.S)
        if not m:
            continue
        achou = True
        for og_id, nome, tempo in re.findall(
                r'href="/jogador/[^/"]+/(\d+)"[^>]*>(.*?)</a>\s*<span class="time">(.*?)</span>', m.group(1), re.S):
            for mm in MINUTO.finditer(texto(tempo)):
                contra = "g.c." in (mm.group(2) or "").lower()
                gols.append((lado_coluna != contra, og_id, texto(nome),
                             "contra" if contra else "gol", int(mm.group(1))))
    return gols if achou else None


def ler_performance(doc):
    """{lado_casa: [(og_id ou None, nome, posição, assistências)]} da aba performance.

    É a única página do ogol que diz a posição de quem jogou ("Goleiro", "Defensor",
    "Meia", "Atacante"), e a única que diz quem deu assistência.
    """
    resultado = {}
    for lado_casa, aba in ((True, "stat-tab-casa"), (False, "stat-tab-fora")):
        i = doc.find(f'data-id="{aba}"')
        if i < 0:
            return None
        tabela = re.search(r"<table[^>]*>(.*?)</table>", doc[i:], re.S)
        if not tabela:
            return None
        cab = [texto(h) for h in re.findall(r"<th[^>]*>(.*?)</th>", tabela.group(1), re.S)]
        col = next((k for k, h in enumerate(cab) if h.lower().startswith("assist")), None)
        if col is None:
            return None
        lista = []
        for linha in re.findall(r"<tr[^>]*>(.*?)</tr>", tabela.group(1), re.S):
            celulas = re.findall(r"<td[^>]*>(.*?)</td>", linha, re.S)
            if len(celulas) <= col:
                continue
            qtd = texto(celulas[col])
            qtd = int(qtd) if qtd.isdigit() else 0
            # Sem link para a jogadora nesta tabela: o id vem no nome do arquivo da foto
            foto = re.search(r"/img/jogadores/[^\"']*?/(\d+)_[^\"'/]*\.\w+", celulas[0])
            nome = re.search(r'<span style="font-weight: bold[^"]*">(.*?)</span>(?:\s*<span>(.*?)</span>)?',
                             celulas[0], re.S)
            lista.append((foto.group(1) if foto else None,
                          texto(nome.group(1)) if nome else "",
                          texto(nome.group(2)) if nome and nome.group(2) else "",
                          qtd))
        resultado[lado_casa] = lista
    return resultado


def lances_do_jogo(j):
    """Gols, cartões e assistências de um jogo encerrado, ou None se a ficha não veio."""
    rota = j["rota"].split("#")[0].rstrip("/")
    doc = baixar(rota)
    lida = ler_ficha(doc)
    if lida is None:
        return None
    ficha, atletas = lida
    perf = ler_performance(baixar(rota + "/performance")) or {True: [], False: []}
    assist = {lado: [(og, nome, qtd) for og, nome, _, qtd in lista if qtd > 0] for lado, lista in perf.items()}

    # Escalação: posição da aba performance, casada pelo id (foto) ou pelo nome
    pos_id = {(lado, og): pos for lado, lista in perf.items() for og, _, pos, _ in lista if og}
    pos_nome = {(lado, nome.lower()): pos for lado, lista in perf.items() for _, nome, pos, _ in lista}
    escalacao = [(lado, og, nome, camisa, titular,
                  pos_id.get((lado, og)) or pos_nome.get((lado, nome.lower())) or "")
                 for lado, og, nome, camisa, titular in atletas]

    # Gols do cabeçalho; os da ficha só quando o cabeçalho não veio
    cabecalho = ler_gols_cabecalho(doc)
    marcados = cabecalho if cabecalho is not None else [l for l in ficha if l[3] in ("gol", "contra")]
    cartoes = [l for l in ficha if l[3] in ("amarelo", "vermelho")]

    nomes = {(l[0], l[2].lower()): l[1] for l in ficha + marcados + escalacao}
    lances = marcados + cartoes

    # Gols de cada lado, em ordem, com quem marcou (gol contra conta para o outro lado)
    gols = {True: [], False: []}
    for lado, og, _, tipo, minuto in marcados:
        if tipo == "gol":
            gols[lado].append([minuto, og, False])
        elif tipo == "contra":
            gols[not lado].append([minuto, None, False])
    for lado in gols:
        gols[lado].sort(key=lambda g: g[0])

    sem_minuto = 0
    for lado, lista in assist.items():
        for og, nome, qtd in lista:
            og = og or nomes.get((lado, nome.lower()))
            if og is None:
                print(f"   aviso: assistência de {nome!r} sem id no ogol; ficou de fora", file=sys.stderr)
                continue
            for _ in range(qtd):
                livre = next((g for g in gols[lado] if not g[2] and g[1] != og), None)
                if livre is None:
                    sem_minuto += 1
                    minuto = 0
                else:
                    livre[2] = True
                    minuto = livre[0]
                lances.append((lado, og, nome, "assist", minuto))
    if sem_minuto:
        print(f"   aviso: {sem_minuto} assistência(s) sem gol correspondente; gravadas no minuto 0",
              file=sys.stderr)

    pc, pv = j["placar"]
    gc, gv = len(gols[True]), len(gols[False])
    if (gc, gv) != (pc, pv):
        print(f"   aviso: a ficha soma {gc}x{gv} e o placar é {pc}x{pv}", file=sys.stderr)
    for lado in (True, False):
        xi = sum(1 for e in escalacao if e[0] == lado and e[4])
        if xi != 11:
            print(f"   aviso: {'mandante' if lado else 'visitante'} com {xi} titulares na ficha", file=sys.stderr)
    return lances, escalacao


# ── SQL ──────────────────────────────────────────────────────────────────────

def s(v):
    return "null" if v is None else "'" + str(v).replace("'", "''") + "'"


def n(v):
    return "null::int" if v is None else str(v)


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--dias", type=int, default=3,
                    help="lê os lances dos jogos encerrados nos últimos N dias (padrão 3)")
    ap.add_argument("--todos", action="store_true", help="lê os lances de todos os jogos encerrados")
    args = ap.parse_args()

    jogos = ler_calendario()
    if not jogos:
        sys.exit("O calendário do ogol não trouxe nenhum jogo (bloqueio ou mudança de formato).")

    desconhecidos = sorted({t for j in jogos for t in (j.get("casa"), j.get("fora"))
                            if t and t not in TIMES})
    if desconhecidos:
        sys.exit(f"Equipe(s) do ogol fora do de-para TIMES: {', '.join(desconhecidos)}")

    agora = dt.datetime.now(FUSO)
    limite = None if args.todos else agora - dt.timedelta(days=args.dias)
    encerrados = [j for j in jogos if "placar" in j and inicio(j) + INICIO_A_FIM < agora
                  and (limite is None or inicio(j) >= limite)]

    lances = []      # (link, lado_casa, og_id, nome, tipo, minuto)
    escalacoes = []  # (link, lado_casa, og_id, nome, camisa, titular, posição)
    lidos = []   # links cujos lances foram lidos (e serão trocados)
    for j in sorted(encerrados, key=inicio):
        print(f"-- {TIMES[j['casa']]} {j['placar'][0]}x{j['placar'][1]} {TIMES[j['fora']]}", file=sys.stderr)
        do_jogo = lances_do_jogo(j)
        if do_jogo is None:
            print("   aviso: o ogol não publicou a ficha; lances ficam como estão", file=sys.stderr)
            continue
        lidos.append("ogol:" + j["id"])
        lances += [("ogol:" + j["id"],) + l for l in do_jogo[0]]
        escalacoes += [("ogol:" + j["id"],) + e for e in do_jogo[1]]

    com_placar = sum(1 for j in jogos if "placar" in j)
    print(f"-- ogol edição {EDICAO}: {len(jogos)} jogos no calendário, {com_placar} com resultado, "
          f"lances lidos de {len(lidos)}")
    print("begin;")
    print("create temp table og_cal on commit drop as select * from (values")
    linhas = []
    for j in jogos:
        pc, pv = j.get("placar", (None, None))
        pec, pev = j.get("penaltis", (None, None))
        casa = s(TIMES[j["casa"]]) if j.get("casa") else "null"
        fora = s(TIMES[j["fora"]]) if j.get("fora") else "null"
        linhas.append(f"    ({s('ogol:' + j['id'])}, timestamptz '{inicio(j).isoformat()}', "
                      f"{s(j.get('fase', ''))}, {casa}, {fora}, {n(pc)}, {n(pv)}, {n(pec)}, {n(pev)})")
    print(",\n".join(linhas))
    print(") as v(link, data, fase, casa, fora, pc, pv, pec, pev);")

    mapa_mm = ", ".join(f"({s(k)}, {s(v)})" for k, v in MATA_MATA.items())
    print(f"""
-- 1. Mata-mata: cria o jogo assim que os dois times estão definidos no ogol
insert into jogos (rodada, data, timecasaid, placarcasa, timevisitanteid, placarvisitante, grupo, status, linkdetalhes,
                   competicaoid, temporada, formacaocasaid, formacaovisitanteid, partidaapiid, eventkey, atualizado, analisado)
select 0, o.data, tc.id, null, tv.id, null, mm.grupo, 'Agendado', o.link,
       c.id, {TEMPORADA}, tc.formacaopadraoid, tv.formacaopadraoid, 0, 0, 0, 0
from og_cal o
join (values {mapa_mm}) as mm(fase, grupo) on mm.fase = o.fase
join times tc on tc.nome = o.casa
join times tv on tv.nome = o.fora
cross join (select id from competicoes where nome = {s(COMPETICAO)}) c
where not exists (select 1 from jogos j where j.linkdetalhes = o.link);

-- 2. Remarcação: data/hora de jogo ainda agendado
update jogos j set data = o.data
from og_cal o
where j.linkdetalhes = o.link and j.status = 'Agendado' and o.pc is null and j.data <> o.data;

-- 3. Placar de jogo encerrado (150 min depois do início, para não gravar parcial)
update jogos j set placarcasa = o.pc, placarvisitante = o.pv,
                   penaltiscasa = o.pec, penaltisvisitante = o.pev, status = 'Finalizado'
from og_cal o
where j.linkdetalhes = o.link and o.pc is not null
  and j.data < now() - interval '150 minutes'
  and (j.status is distinct from 'Finalizado'
       or j.placarcasa is distinct from o.pc or j.placarvisitante is distinct from o.pv
       or j.penaltiscasa is distinct from o.pec or j.penaltisvisitante is distinct from o.pev);""")

    if lidos:
        print("\n-- 4. Lances (gols, cartões, assistências) dos jogos lidos agora")
        print("create temp table og_lance on commit drop as select * from (values")
        print(",\n".join(
            f"    ({s(link)}, {'true' if lado else 'false'}, {s(OBS + og + ')')}, "
            f"{s(nome)}, {s(tipo)}, {minuto})"
            for link, lado, og, nome, tipo, minuto in lances) if lances else
            "    (null::text, null::boolean, null::text, null::text, null::text, null::int)")
        print(") as v(link, lado_casa, obs, nome, tipo, minuto)" + (";" if lances else " where false;"))
        print("create temp table og_esc on commit drop as select * from (values")
        print(",\n".join(
            f"    ({s(link)}, {'true' if lado else 'false'}, {s(OBS + og + ')')}, "
            f"{s(nome)}, {n(camisa)}, {'true' if titular else 'false'}, {s(pos)})"
            for link, lado, og, nome, camisa, titular, pos in escalacoes) if escalacoes else
            "    (null::text, null::boolean, null::text, null::text, null::int, null::boolean, null::text)")
        print(") as v(link, lado_casa, obs, nome, camisa, titular, posicao)" + (";" if escalacoes else " where false;"))
        print("create temp table og_lido on commit drop as select * from (values")
        print(",\n".join(f"    ({s(l)})" for l in lidos))
        print(") as v(link);")
        print("""
-- Jogadora do lance ou da escalação que não está no elenco importado: entra no time
-- em que jogou, com a posição da aba performance quando o ogol informa
insert into jogadores (nome, posicao, numerocamisa, timeid, observacoes, atualizado, aposentado, dtinc, dtalt)
select distinct on (q.obs) q.nome, q.posicao, q.camisa,
       case when q.lado_casa then j.timecasaid else j.timevisitanteid end,
       q.obs, false, false, now(), now()
from (select link, lado_casa, obs, nome, posicao, camisa, 0 as pref from og_esc
      union all
      select link, lado_casa, obs, nome, '', null::int, 1 from og_lance) q
join jogos j on j.linkdetalhes = q.link
where not exists (select 1 from jogadores x where x.observacoes = q.obs)
order by q.obs, q.pref;

create temp table og_lance_j on commit drop as
select j.id as jogoid, (select x.id from jogadores x where x.observacoes = l.obs order by x.id limit 1) as jogadorid,
       l.tipo, l.minuto
from og_lance l join jogos j on j.linkdetalhes = l.link;

-- Troca completa nos jogos lidos: misturar com o que existia duplicaria gol
delete from gols where jogoid in (select j.id from jogos j join og_lido o on o.link = j.linkdetalhes);
delete from cartoes where jogoid in (select j.id from jogos j join og_lido o on o.link = j.linkdetalhes);
delete from assistencias where jogoid in (select j.id from jogos j join og_lido o on o.link = j.linkdetalhes);

insert into gols (jogoid, jogadorid, minuto, contra)
select jogoid, jogadorid, minuto, tipo = 'contra' from og_lance_j where tipo in ('gol', 'contra');

insert into cartoes (jogoid, jogadorid, minuto, tipo)
select jogoid, jogadorid, minuto, case tipo when 'vermelho' then 'Vermelho' else 'Amarelo' end
from og_lance_j where tipo in ('amarelo', 'vermelho');

insert into assistencias (jogoid, jogadorid, minuto)
select jogoid, jogadorid, minuto from og_lance_j where tipo = 'assist';

-- 5. Escalação compartilhada (UsuarioId nulo, fase INICIAL, fonte 'ogol'): é a que o
-- botão "Última escalação" da análise e a tela do time usam como o último XI. Mesma
-- regra do EspnEscalacaoService.AplicarAtletasAsync, reproduzida aqui:
--   - só escreve o lado em que a escalação compartilhada está vazia ou já é do ogol
--     (não passa por cima de uma escalação importada de outra fonte);
--   - encaixa o XI nos slots da formação do jogo por LINHA (goleiro, defesa, meio,
--     ataque); quem sobra de uma linha vai para os slots que ficaram livres;
--   - quem começou no banco entra como reserva ('RES').
-- A análise pessoal de cada usuário (UsuarioId preenchido) não é tocada.
create function pg_temp.og_linha(p text) returns int language sql immutable as $f$
    select case
        when p ~* 'goleiro|goalkeeper' then 0
        when p ~* 'zagueiro|lateral|defensor|defender|back' then 1
        when p ~* 'volante|meia|meio|midfield' then 2
        when p ~* 'atacante|ponta|centroavante|forward|striker|winger' then 3
    end
$f$;

-- Ficha pela metade (o ogol preenche aos poucos depois do jogo): o lado só é gravado
-- com as 11 titulares. Com menos, sai o que este script tinha gravado antes e o lado
-- espera a próxima execução.
delete from escalacoes x
using (select j.id as jogoid, e.lado_casa
       from og_esc e join jogos j on j.linkdetalhes = e.link
       group by j.id, e.lado_casa
       having count(*) filter (where e.titular) < 11) inc
where x.jogoid = inc.jogoid and x.istimecasa = inc.lado_casa
  and x.usuarioid is null and x.fonte = 'ogol';

create temp table og_esc_lado on commit drop as
select distinct j.id as jogoid, e.link, e.lado_casa,
       case when e.lado_casa then j.formacaocasaid else j.formacaovisitanteid end as formacaoid
from og_esc e join jogos j on j.linkdetalhes = e.link
where e.titular
  and (select count(*) from og_esc t where t.link = e.link and t.lado_casa = e.lado_casa and t.titular) >= 11
  and not exists (select 1 from escalacoes x
                  where x.jogoid = j.id and x.istimecasa = e.lado_casa and x.usuarioid is null
                    and x.jogadorid is not null and x.faseescalacao = 'INICIAL'
                    and x.fonte is distinct from 'ogol');

create temp table og_slot on commit drop as
select p.formacaoid, p.ordem, p.nomeposicao, p.posicaox, p.posicaoy,
       coalesce(pg_temp.og_linha(p.nomeposicao), 3) as linha
from posicoesformacao p
where p.formacaoid in (select formacaoid from og_esc_lado);

create temp table og_tit on commit drop as
select l.jogoid, l.lado_casa, l.formacaoid, x.id as jogadorid, e.camisa, e.nome,
       coalesce(pg_temp.og_linha(e.posicao), pg_temp.og_linha(x.posicao), 2) as linha
from og_esc e
join og_esc_lado l on l.link = e.link and l.lado_casa = e.lado_casa
cross join lateral (select id, posicao from jogadores where observacoes = e.obs order by id limit 1) x
where e.titular;

-- 1º passo: cada titular no slot da sua linha, da esquerda para a direita
create temp table og_xi on commit drop as
with t as (
    select *, row_number() over (partition by jogoid, lado_casa, linha order by camisa nulls last, nome) as rn
    from og_tit),
s as (
    select l.jogoid, l.lado_casa, s.*,
           row_number() over (partition by l.jogoid, l.lado_casa, s.linha order by s.posicaox, s.ordem) as rn
    from og_esc_lado l join og_slot s on s.formacaoid = l.formacaoid)
select t.jogoid, t.lado_casa, t.jogadorid, t.camisa, t.nome, s.ordem, s.nomeposicao, s.posicaox, s.posicaoy
from t left join s on s.jogoid = t.jogoid and s.lado_casa = t.lado_casa and s.linha = t.linha and s.rn = t.rn;

-- 2º passo: quem não coube na linha vai para os slots livres, na ordem da formação
update og_xi x set ordem = f.ordem, nomeposicao = f.nomeposicao, posicaox = f.posicaox, posicaoy = f.posicaoy
from (
    select a.jogoid, a.lado_casa, a.jogadorid, b.ordem, b.nomeposicao, b.posicaox, b.posicaoy
    from (select *, row_number() over (partition by jogoid, lado_casa order by camisa nulls last, nome) as rn
          from og_xi where ordem is null) a
    join (select l.jogoid, l.lado_casa, s.*,
                 row_number() over (partition by l.jogoid, l.lado_casa order by s.ordem) as rn
          from og_esc_lado l join og_slot s on s.formacaoid = l.formacaoid
          where not exists (select 1 from og_xi y
                            where y.jogoid = l.jogoid and y.lado_casa = l.lado_casa and y.ordem = s.ordem)) b
      on b.jogoid = a.jogoid and b.lado_casa = a.lado_casa and b.rn = a.rn
) f
where x.jogoid = f.jogoid and x.lado_casa = f.lado_casa and x.jogadorid = f.jogadorid;

delete from escalacoes x using og_esc_lado l
where x.jogoid = l.jogoid and x.istimecasa = l.lado_casa and x.usuarioid is null and x.faseescalacao = 'INICIAL';

insert into escalacoes (jogoid, jogadorid, titular, posicao, istimecasa, posicaox, posicaoy, faseescalacao, fonte, usuarioid)
select jogoid, jogadorid, true, nomeposicao, lado_casa, coalesce(posicaox, 0), coalesce(posicaoy, 0), 'INICIAL', 'ogol', null
from og_xi;

insert into escalacoes (jogoid, jogadorid, titular, posicao, istimecasa, posicaox, posicaoy, faseescalacao, fonte, usuarioid)
select distinct l.jogoid, x.id, false, 'RES', l.lado_casa, 0, 0, 'INICIAL', 'ogol', null::text
from og_esc e
join og_esc_lado l on l.link = e.link and l.lado_casa = e.lado_casa
cross join lateral (select id from jogadores where observacoes = e.obs order by id limit 1) x
where not e.titular
  and not exists (select 1 from og_xi t where t.jogoid = l.jogoid and t.lado_casa = l.lado_casa and t.jogadorid = x.id);

-- 6. Camisa: o número que a jogadora usou na Copinha vale mais que o do elenco do
-- ogol (que muitas vezes vem "-" ou é de outra competição). Vale o jogo mais recente
-- entre os lidos agora. A companheira de time que tinha esse número no cadastro e
-- não o usou na Copinha fica sem número, para a tela de escalação não mostrar duas
-- camisas iguais no mesmo time.
create temp table og_camisa on commit drop as
select distinct on (x.id) x.id as jogadorid, x.timeid, e.camisa
from og_esc e
join jogos j on j.linkdetalhes = e.link
join jogadores x on x.observacoes = e.obs
where e.camisa is not null
order by x.id, j.data desc;

update jogadores y set numerocamisa = null, dtalt = now()
from og_camisa c
where y.timeid = c.timeid and y.numerocamisa = c.camisa and y.id <> c.jogadorid
  and not exists (select 1 from og_camisa c2 where c2.jogadorid = y.id);

update jogadores y set numerocamisa = c.camisa, dtalt = now()
from og_camisa c
where y.id = c.jogadorid and y.numerocamisa is distinct from c.camisa;""")

    print(f"""
-- Conferência
select to_char(j.data at time zone 'America/Sao_Paulo', 'DD/MM HH24:MI') as hora, j.grupo,
       tc.nome as casa, j.placarcasa as pc, j.placarvisitante as pv, tv.nome as fora, j.status,
       (select count(*) from gols g where g.jogoid = j.id) as gols,
       (select count(*) from assistencias a where a.jogoid = j.id) as assist,
       (select count(*) from cartoes k where k.jogoid = j.id) as cartoes,
       (select count(*) filter (where e.titular) || '+' || count(*) filter (where not e.titular)
          from escalacoes e where e.jogoid = j.id and e.usuarioid is null and e.istimecasa) as esc_casa,
       (select count(*) filter (where e.titular) || '+' || count(*) filter (where not e.titular)
          from escalacoes e where e.jogoid = j.id and e.usuarioid is null and not e.istimecasa) as esc_fora
from jogos j
join competicoes c on c.id = j.competicaoid and c.nome = {s(COMPETICAO)}
join times tc on tc.id = j.timecasaid
join times tv on tv.id = j.timevisitanteid
where j.status = 'Finalizado' or j.data < now() + interval '1 day'
order by j.data;

commit;""")


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", newline="\n")
    sys.stderr.reconfigure(encoding="utf-8")
    main()
