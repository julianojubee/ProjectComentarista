"""Copinha Feminina 2026: data de nascimento e nome completo pelo censo da FPF.

O censo oficial das inscritas (https://conteudo.futebolpaulista.com.br/censo/copinhafpetrobras2027,
que a FPF chama de edição 2027) traz, para as 555 jogadoras dos 20 clubes: nome
completo, apelido, clube, data de nascimento e naturalidade. Não traz número nem
posição — o número vem da súmula, pelo copinha-feminina-ogol-sync.py.

O script casa cada inscrita com uma jogadora da base (as importadas do ogol, chave
"Importada do ogol (id ...)") DENTRO do mesmo clube, pelo nome, do mais forte para
o mais fraco: apelido igual ao cadastro; cadastro igual ao nome completo; todas as
palavras do cadastro no nome completo; nome encurtado ("Mari" ~ "Marina"); apelido
que é sobrenome do cadastro ("Papel" ~ "Ana Papel"); cadastro de uma palavra igual
ao primeiro nome; sobrenome do cadastro no nome completo. Empate no mesmo nível =
sem par: melhor deixar sem dado do que gravar na jogadora errada.

Quem já entrou numa súmula da Copinha e não casou (apelido que o censo não usa,
como "Bibi") é procurada pela página dela no ogol, que tem o nome completo e a data
de nascimento: o nome completo do ogol casa com o do censo; sem censo, a data do
ogol é usada.

Grava: data de nascimento (o censo é a fonte oficial e passa por cima) e o nome
completo em PrimeiroNome/UltimoNome, só onde estão vazios (a busca de jogadoras
procura neles, e a lista ordena pelo UltimoNome). O Nome não muda: é o que aparece
no campinho e nas telas. Ninguém é criado: inscrita sem par só aparece no relatório
(se ela jogar, o sync cria a jogadora pelo ogol, e rodar este script de novo completa).

Lê as jogadoras de produção pelo ssh (somente leitura) e escreve SQL na saída padrão.
No cmd, a partir da pasta do repositório:

    python scripts\\copinha-feminina-censo-fpf.py | ssh root@76.13.160.202 "sudo -u postgres psql -d projectcomentarista -v ON_ERROR_STOP=1 -f -"

Para testar contra outra base, --base aceita um CSV com as colunas da consulta
BASE_SQL abaixo. O relatório do casamento sai na saída de erro.
"""
import argparse
import collections
import csv
import html
import importlib.util
import io
import os
import re
import subprocess
import sys
import unicodedata
import urllib.request

AQUI = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("sync", os.path.join(AQUI, "copinha-feminina-ogol-sync.py"))
sync = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(sync)

CENSO = "https://conteudo.futebolpaulista.com.br/censo/copinhafpetrobras2027"
SSH = ["ssh", "-o", "BatchMode=yes", "root@76.13.160.202"]
BASE_SQL = (
    "select j.observacoes, j.nome, t.nome as time, "
    "exists(select 1 from escalacoes e where e.jogadorid = j.id and e.usuarioid is null) as sumula "
    "from jogadores j join times t on t.id = j.timeid "
    "where j.observacoes like 'Importada do ogol (id %'")

# Clube como o censo escreve -> time na base
CLUBES = {
    "Ação (MT)": "Ação Sub-20 (F)", "AD Centro Olimpico": "Centro Olímpico Sub-20 (F)",
    "Aliança (GO)": "Aliança Sub-20 (F)", "Atlético Mineiro SAF (MG)": "Atlético Mineiro Sub-20 (F)",
    "Corinthians": "Corinthians Sub-20 (F)", "Criciúma (SC)": "Criciúma Sub-20 (F)",
    "EC Tarumã (AM)": "Tarumã Sub-20 (F)", "Ferroviária": "Ferroviária Sub-20 (F)",
    "Flamengo (RJ)": "Flamengo Sub-20 (F)", "Fluminense (RJ)": "Fluminense Sub-20 (F)",
    "Grêmio (RS)": "Grêmio Sub-20 (F)", "Internacional (RS)": "Internacional Sub-20 (F)",
    "Palmeiras": "Palmeiras Sub-20 (F)", "Red Bull Bragantino": "RB Bragantino Sub-20 (F)",
    "SAF Botafogo (RJ)": "Botafogo Sub-20 (F)", "Santos": "Santos Sub-20 (F)",
    "São Paulo": "São Paulo Sub-20 (F)", "Sport Recife (PE)": "Sport Sub-20 (F)",
    "Vasco da Gama SAF (RJ)": "Vasco Sub-20 (F)", "Vitória (BA)": "Vitória Sub-20 (F)",
}


def norm(s):
    s = unicodedata.normalize("NFKD", s or "").encode("ascii", "ignore").decode().lower()
    return re.sub(r"[^a-z0-9 ]", " ", s).split()


def texto(x):
    return html.unescape(re.sub(r"<!-- -->", "", re.sub(r"<[^>]+>", "", x))).strip()


def ler_censo():
    req = urllib.request.Request(CENSO, headers={"User-Agent": sync.UA, "Accept": "text/html",
                                                 "Accept-Language": "pt-BR,pt;q=0.9"})
    with urllib.request.urlopen(req, timeout=60) as r:
        doc = r.read().decode("utf-8", "replace")
    i = doc.find("<tbody>", doc.find("Ordenar por naturalidade"))
    atletas = []
    for linha in re.findall(r'<tr class="border-b[^"]*">(.*?)</tr>', doc[i:], re.S):
        c = [texto(x) for x in re.findall(r"<td[^>]*>(.*?)</td>", linha, re.S)]
        if len(c) < 8:
            continue
        if c[3] not in CLUBES:
            sys.exit(f"Clube do censo fora do de-para CLUBES: {c[3]!r}")
        d, m, a = c[4].split("/")
        atletas.append({"completo": c[1], "apelido": c[2], "time": CLUBES[c[3]], "nasc": f"{a}-{m}-{d}"})
    m = re.search(r"([\d.]+)\s*</[^>]+>\s*<[^>]+>\s*Jogadoras inscritas", doc)
    if m and int(m.group(1).replace(".", "")) != len(atletas):
        sys.exit(f"O censo anuncia {m.group(1)} inscritas e a tabela trouxe {len(atletas)}.")
    if not atletas:
        sys.exit("O censo não trouxe nenhuma inscrita (a página mudou de formato?).")
    return atletas


def ler_base(caminho):
    if caminho:
        dados = open(caminho, encoding="utf-8").read()
    else:
        cmd = f'sudo -u postgres psql -d projectcomentarista -c "copy ({BASE_SQL}) to stdout with csv header"'
        dados = subprocess.run(SSH + [cmd], capture_output=True, check=True).stdout.decode("utf-8")
    base = list(csv.DictReader(io.StringIO(dados)))
    if not base:
        sys.exit("Nenhuma jogadora importada do ogol na base.")
    return base


def pontua(cadastro, a):
    """Força do casamento entre o nome do cadastro e uma inscrita (0 = não casa)."""
    b, ap, comp = norm(cadastro), norm(a["apelido"]), norm(a["completo"])
    if not b or not comp:
        return 0
    if b == ap:
        return 100
    if b == comp:
        return 95
    if len(b) > 1 and all(x in comp for x in b):
        return 90  # "Laura Mariah" dentro de "Laura Mariah da Silva"
    if len(ap) > 1 and all(x in b for x in ap):
        return 80
    if len(b) > 1 and b[0] in ap and all(x in comp for x in b[1:]):
        return 75

    def bate(x, y):
        return x == y or (len(x) >= 3 and y.startswith(x))
    if len(b) > 1 and bate(b[0], comp[0]) and all(any(bate(x, y) for y in comp) for x in b):
        return 70  # "Mari Kaminscki" ~ "Marina Isabela Kaminscki"
    if len(ap) == 1 and len(ap[0]) >= 4 and ap[0] in b[1:]:
        return 65  # apelido "Papel" ~ "Ana Papel"
    if len(b) == 1 and b[0] == comp[0]:
        return 60  # "Ludmila" ~ "Ludmila Santos Fortes da Silva"
    if len(b) > 1 and len(b[-1]) >= 4 and b[-1] in comp[1:]:
        return 55  # "Dudinha Freitas" ~ "... Freitas"
    return 0


def casar(atletas, base):
    por_time = collections.defaultdict(list)
    for j in base:
        por_time[j["time"]].append(j)

    pares = {}  # observacoes -> (atleta, força)
    disputa = collections.defaultdict(list)
    for a in atletas:
        cand = sorted(((pontua(j["nome"], a), j) for j in por_time[a["time"]]), key=lambda x: -x[0])
        cand = [c for c in cand if c[0] > 0]
        if not cand or (len(cand) > 1 and cand[0][0] == cand[1][0]):
            continue
        disputa[cand[0][1]["observacoes"]].append((a, cand[0][0]))

    for obs, lista in disputa.items():
        lista.sort(key=lambda x: -x[1])
        # duas inscritas para a mesma jogadora: só fica se uma for claramente mais forte
        if len(lista) == 1 or lista[0][1] > lista[1][1]:
            pares[obs] = lista[0]
    return pares


def ficha_ogol(obs):
    """Nome completo e data de nascimento da página da jogadora no ogol."""
    og = re.search(r"\(id (\d+)\)", obs).group(1)
    doc = sync.baixar(f"/jogador/-/{og}")

    def valor(rotulo):
        m = re.search(rf'<span class="card-data__label">{rotulo}</span>\s*<span class="card-data__value">(.*?)</span>',
                      doc, re.S)
        return texto(m.group(1)) if m else None
    nome = valor("Nome")
    nasc = valor("Data de Nascimento")
    nasc = re.match(r"\d{4}-\d{2}-\d{2}", nasc).group(0) if nasc and re.match(r"\d{4}-\d{2}-\d{2}", nasc) else None
    return nome, nasc


def s(v):
    return "null" if v is None else "'" + str(v).replace("'", "''") + "'"


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--base", help="CSV das jogadoras (padrão: lê de produção pelo ssh)")
    args = ap.parse_args()

    atletas = ler_censo()
    base = ler_base(args.base)
    pares = casar(atletas, base)
    casadas = {id(a) for a, _ in pares.values()}

    # Quem jogou e não casou: página da jogadora no ogol
    extras = {}  # observacoes -> (nome completo, nascimento)
    livres = collections.defaultdict(list)
    for a in atletas:
        if id(a) not in casadas:
            livres[a["time"]].append(a)
    for j in base:
        if j["sumula"] != "t" or j["observacoes"] in pares:
            continue
        completo, nasc = ficha_ogol(j["observacoes"])
        alvo = norm(completo)
        achada = [a for a in livres[j["time"]] if alvo and norm(a["completo"]) == alvo]
        if len(achada) == 1:
            pares[j["observacoes"]] = (achada[0], 50)
            livres[j["time"]].remove(achada[0])
        elif completo or nasc:
            extras[j["observacoes"]] = (completo, nasc)

    print(f"-- censo: {len(atletas)} inscritas; casadas {len(pares)}; "
          f"só pelo ogol {len(extras)}; sem par {sum(len(v) for v in livres.values())}", file=sys.stderr)
    for t in sorted(livres):
        for a in livres[t]:
            print(f"   sem par: {t} — {a['apelido']} ({a['completo']})", file=sys.stderr)

    linhas = []
    for obs, (a, forca) in pares.items():
        linhas.append((obs, a["nasc"], a["completo"], forca))
    for obs, (completo, nasc) in extras.items():
        linhas.append((obs, nasc, completo, 0))

    print(f"-- censo da FPF: {len(pares)} jogadoras casadas, {len(extras)} completadas pelo ogol")
    print("begin;")
    print("create temp table og_censo on commit drop as select * from (values")
    print(",\n".join(
        f"    ({s(obs)}, {'null::date' if not nasc else 'date ' + s(nasc)}, {s(completo)}, {forca})"
        for obs, nasc, completo, forca in linhas))
    print(") as v(obs, nasc, completo, forca);")
    print("""
-- Data de nascimento: a do censo é a oficial e passa por cima; a do ogol só preenche vazio
update jogadores j set datanascimento = c.nasc, dtalt = now()
from og_censo c
where j.observacoes = c.obs and c.nasc is not null
  and (c.forca > 0 and j.datanascimento is distinct from c.nasc
       or c.forca = 0 and j.datanascimento is null);

-- Nome completo em PrimeiroNome/UltimoNome, só onde estão vazios. O Nome não muda.
update jogadores j set primeironome = split_part(btrim(c.completo), ' ', 1),
                       ultimonome = nullif(btrim(substr(btrim(c.completo), length(split_part(btrim(c.completo), ' ', 1)) + 1)), ''),
                       dtalt = now()
from og_censo c
where j.observacoes = c.obs and c.completo is not null and btrim(c.completo) <> ''
  and coalesce(j.primeironome, '') = '' and coalesce(j.ultimonome, '') = '';

-- Conferência
select t.nome as time, count(*) as jogadoras,
       count(*) filter (where j.datanascimento is not null) as com_nascimento,
       count(*) filter (where coalesce(j.ultimonome, j.primeironome) is not null) as com_nome_completo,
       count(*) filter (where j.numerocamisa is not null) as com_numero
from jogadores j join times t on t.id = j.timeid
where j.observacoes like 'Importada do ogol (id %'
group by t.nome order by t.nome;

commit;""")


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", newline="\n")
    sys.stderr.reconfigure(encoding="utf-8")
    main()
