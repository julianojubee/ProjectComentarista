"""Copinha Feminina 2026: elencos sub-20 pela página de cada equipe no ogol.com.br.

Lê o bloco "elenco" (#team_squad) da temporada 2026 (epoca_id=155) dos 20 times
criados por copinha-feminina-2026-ogol.sql e escreve SQL na saída padrão. Roda na
máquina do analista pelo mesmo motivo do copinha-feminina-ogol-sync.py (o ogol
barra o IP do VPS):

    python scripts/copinha-feminina-jogadoras-ogol.py | ssh root@76.13.160.202 "sudo -u postgres psql -d projectcomentarista -v ON_ERROR_STOP=1 -f -"

O que vai para cada jogadora: nome, posição (seção do elenco), número da camisa,
nacionalidade (pelo nome do país, quando ele existe em nacionalidades) e foto.
O ogol só mostra a idade, então a data de nascimento fica vazia.
Chave: observacoes = 'Importada do ogol (id <id da jogadora>)'. Rodar de novo não
duplica ninguém; só cria quem entrou no elenco depois, atualiza a foto e preenche o
número de quem está sem (o número usado na Copinha, que o sync grava, prevalece).
O elenco é o da temporada inteira das categorias sub-20 (estadual incluído), não
só a inscrição da Copinha.
"""
import html
import importlib.util
import os
import re
import sys
import time
import urllib.request

AQUI = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("sync", os.path.join(AQUI, "copinha-feminina-ogol-sync.py"))
sync = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(sync)

EPOCA = "155"  # temporada 2026 no ogol (é o epoca_id dos links do calendário)

POSICOES = {
    "Goleiro": "Goleiro",
    "Defensor": "Defensor",
    "Meia": "Meia",
    "Atacante": "Atacante",
    "Jogador de Campo": "",  # o ogol não diz a posição
}


def baixar(rota):
    req = urllib.request.Request("https://www.ogol.com.br" + rota, headers={
        "User-Agent": sync.UA,
        "Accept": "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8",
        "Accept-Language": "pt-BR,pt;q=0.9,en-US;q=0.8",
        "Upgrade-Insecure-Requests": "1",
        "Sec-Fetch-Dest": "document",
        "Sec-Fetch-Mode": "navigate",
        "Sec-Fetch-Site": "none",
        "Sec-Fetch-User": "?1",
    })
    with urllib.request.urlopen(req, timeout=30) as r:
        return r.read().decode("utf-8", "replace")


def texto(s):
    return html.unescape(re.sub(r"<[^>]+>", "", s)).strip()


def ler_elenco(id_equipe):
    doc = baixar(f"/equipe/-/{id_equipe}?epoca_id={EPOCA}")
    i = doc.find('id="team_squad"')
    if i < 0:
        return []
    fim = doc.find('<div class="card-data ', i)
    bloco = doc[i:fim if fim > 0 else len(doc)]

    jogadoras, vistas = [], set()
    # Cada seção ("Goleiro", "Defensor"...) vem seguida das suas jogadoras.
    partes = re.split(r'<div class="section">([^<]*)</div>', bloco)
    for secao, conteudo in zip(partes[1::2], partes[2::2]):
        secao = texto(secao)
        if secao not in POSICOES:
            print(f"   aviso: seção de elenco desconhecida no ogol: {secao!r} (equipe {id_equipe}); entra sem posição",
                  file=sys.stderr)
        for staff in re.split(r'<div class="staff">', conteudo)[1:]:
            m = re.search(r'href="/jogador/[^/"]+/(\d+)[^"]*">(.*?)</a>', staff, re.S)
            if not m or m.group(1) in vistas:
                continue
            vistas.add(m.group(1))
            num = re.search(r'<div class="number">\s*(\d+)\s*</div>', staff)
            foto = re.search(r"background-image:\s*url\('([^']+)'\)", staff)
            pais = re.search(r'<a title="([^"]+)" href="/pais/', staff)
            foto_url = foto.group(1) if foto else None
            if foto_url and ("/jogadores/" not in foto_url or not foto_url.startswith("https://")):
                foto_url = None  # silhueta padrão do site, não é foto da jogadora
            jogadoras.append({
                "id": m.group(1),
                "nome": texto(m.group(2)),
                "posicao": POSICOES.get(secao, ""),
                "numero": int(num.group(1)) if num else None,
                "foto": foto_url,
                "pais": html.unescape(pais.group(1)) if pais else None,
            })
    return jogadoras


def s(v):
    return "null" if v is None else "'" + str(v).replace("'", "''") + "'"


def ler_elencos():
    """[(nome do time na base, jogadoras)] de todos os times."""
    elencos = []
    for n, (id_equipe, time_nome) in enumerate(sorted(sync.TIMES.items(), key=lambda kv: kv[1])):
        if n:
            time.sleep(1.5)
        elenco = ler_elenco(id_equipe)
        print(f"-- {time_nome}: {len(elenco)} jogadoras", file=sys.stderr)
        if not elenco:
            raise SystemExit(f"{time_nome}: o ogol não trouxe elenco (bloqueio ou mudança de formato).")
        elencos.append((time_nome, elenco))
    return elencos


def gravar(elencos):
    """Escreve o SQL. Também usado por copinha-masculina-jogadores-ogol.py."""
    linhas = []
    for time_nome, elenco in elencos:
        for j in elenco:
            linhas.append(
                f"    ({s(time_nome)}, {s(j['nome'])}, {s(j['posicao'])}, "
                f"{'null::int' if j['numero'] is None else j['numero']}, {s(j['pais'])}, {s(j['foto'])}, "
                f"{s(sync.OBS + j['id'] + ')')})")

    if not linhas:
        raise SystemExit("O ogol não trouxe elenco nenhum (bloqueio ou mudança de formato).")

    print(f"-- ogol: elencos dos {len(sync.TIMES)} times da {sync.COMPETICAO}, {len(linhas)} atletas")
    print("begin;")
    print("create temp table og_jog on commit drop as select * from (values")
    print(",\n".join(linhas))
    print(") as v(time_nome, nome, posicao, numero, pais, foto, obs);")
    print("""
do $$
declare faltando text;
begin
    select string_agg(distinct o.time_nome, ', ') into faltando
    from og_jog o where not exists (select 1 from times t where t.nome = o.time_nome);
    if faltando is not null then
        raise exception 'Time(s) sem cadastro: %', faltando;
    end if;
end $$;

-- Novas jogadoras
insert into jogadores (nome, posicao, numerocamisa, nacionalidadeid, fotourl, timeid, observacoes,
                       atualizado, aposentado, dtinc, dtalt)
select o.nome, o.posicao, o.numero, n.id, o.foto,
       (select t.id from times t where t.nome = o.time_nome order by t.id limit 1),
       o.obs, false, false, now(), now()
from og_jog o
left join lateral (select id from nacionalidades where nome = o.pais order by id limit 1) n on true
where not exists (select 1 from jogadores j where j.observacoes = o.obs);

-- Quem já existe: foto do ogol, e o número do elenco só para quem está sem. O número
-- que vale é o usado na Copinha, gravado pelo copinha-feminina-ogol-sync.py; o do
-- elenco é de qualquer competição da temporada e não passa por cima dele. A posição
-- pode ter sido ajustada à mão e não é tocada.
update jogadores j set numerocamisa = coalesce(j.numerocamisa, o.numero),
                       fotourl = coalesce(o.foto, j.fotourl), dtalt = now()
from og_jog o
where j.observacoes = o.obs
  and ((j.numerocamisa is null and o.numero is not null and not exists (
            select 1 from jogadores k where k.timeid = j.timeid and k.numerocamisa = o.numero))
       or (o.foto is not null and j.fotourl is distinct from o.foto));

-- Conferência
select t.nome as time, count(*) as jogadoras,
       count(*) filter (where j.fotourl is not null) as com_foto,
       count(*) filter (where j.nacionalidadeid is null) as sem_nacionalidade
from jogadores j join times t on t.id = j.timeid
where j.observacoes like '__OBS__%'
group by t.nome order by t.nome;

commit;""".replace("__OBS__", sync.OBS))


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", newline="\n")
    gravar(ler_elencos())
