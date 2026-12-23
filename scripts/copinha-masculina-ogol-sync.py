"""Copinha masculina 2027: placares, lances, escalações e mata-mata pelo ogol.com.br.

Mesma leitura e mesmo SQL do copinha-feminina-ogol-sync.py (ver a explicação lá); aqui
só mudam a edição, os times e as fases. Os jogos da fase de grupos foram criados por
copinha-masculina-2027-ogol.sql. Roda na máquina do analista, no cmd, a partir da pasta
do repositório:

    python scripts\\copinha-masculina-ogol-sync.py | ssh root@76.13.160.202 "sudo -u postgres psql -d projectcomentarista -v ON_ERROR_STOP=1 -f -"

Aceita --dias N (padrão 3) e --todos, como o da feminina. São até 30 jogos por dia e
duas páginas por jogo: a execução leva alguns minutos na fase de grupos.
"""
import importlib.util
import os
import sys

AQUI = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("sync_feminina", os.path.join(AQUI, "copinha-feminina-ogol-sync.py"))
sync = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(sync)

sync.EDICAO = "229489"
sync.COMPETICAO = "Copinha"
sync.TEMPORADA = 2027
sync.OBS = "Importado do ogol (id "

# Fase no ogol (códigos da edição 2026) -> Jogo.Grupo. Na 2ª fase são 64 times.
sync.MATA_MATA = {"2F": "Round of 64", "3F": "Round of 32", "1/8": "Round of 16",
                  "QF": "Quarter-finals", "SF": "Semi-finals", "F": "Final"}

# Id da equipe no ogol -> nome do time na base (o mesmo de copinha-masculina-2027-ogol.sql)
sync.TIMES = {
    "322216": "Amadense Sub-20",
    "36886": "America-RJ Sub-20",
    "26870": "América Mineiro Sub-20",
    "85696": "América-RN Sub-20",
    "48415": "América-SP Sub-20",
    "293136": "Araucária EC Sub-20",
    "37454": "Athletic-MG Sub-20",
    "41599": "Atlético Goianiense Sub-20",
    "278995": "Atlético Guaratinguetá Sub-20",
    "27015": "Atlético Mineiro Sub-20",
    "36428": "Avaí Sub-20",
    "31184": "Bahia Sub-20",
    "27274": "Bangu Sub-20",
    "92993": "Barra-SC Sub-20",
    "297529": "Batalhão Sub-20",
    "27004": "Botafogo Sub-20",
    "34261": "Botafogo-SP Sub-20",
    "38634": "Brasiliense Sub-20",
    "84013": "CA Votuporanguense Sub-20",
    "38725": "CRB Sub-20",
    "58444": "CSA Sub-20",
    "58446": "CSE Sub-20",
    "261265": "Camaçariense Sub-20",
    "324161": "Campo Grande-MS Sub-20",
    "237395": "Canaã Sub-20",
    "244653": "Capitão Poço Sub-20",
    "36275": "Capivariano Sub-20",
    "50944": "Ceará Sub-20",
    "345872": "Centro Olímpico Sub-20",
    "274372": "Cerrado EC Sub-20",
    "60537": "Chapecoense Sub-20",
    "93630": "Coimbra-MG Sub-20",
    "43169": "Comercial Sub-20",
    "271108": "Comercial Tietê Sub-20",
    "27018": "Corinthians Sub-20",
    "31824": "Coritiba Sub-20",
    "299459": "Cosmopolitano Sub-20",
    "31189": "Criciúma Sub-20",
    "27021": "Cruzeiro Sub-20",
    "38723": "Cuiabá Sub-20",
    "34452": "EC São Bernardo Sub-20",
    "331655": "EC Tailândia Sub-20",
    "83768": "EC Água Santa Sub-20",
    "271668": "FC Cascavel Sub-20",
    "102412": "Fast Clube Sub-20",
    "34108": "Ferroviária Sub-20",
    "34272": "Flamengo-SP Sub-20",
    "27025": "Fluminense Sub-20",
    "58451": "Fluminense de Feira Sub-20",
    "248814": "Fluminense-PI Sub-20",
    "58110": "Fortaleza Sub-20",
    "84014": "Francana Sub-20",
    "100028": "GAS Sub-20",
    "31192": "Goiás Sub-20",
    "27012": "Grêmio Sub-20",
    "60195": "Grêmio Novorizontino Sub-20",
    "94297": "Grêmio Prudente Sub-20",
    "233757": "Grêmio São-Carlense Sub-20",
    "31183": "Guarani Sub-20",
    "332285": "I9 FC Sub-20",
    "262229": "Ibrachina FC Sub-20",
    "103157": "Independência-AC Sub-20",
    "26825": "Internacional Sub-20",
    "60118": "Itabaiana Sub-20",
    "347087": "Itaquaquecetuba Athletico Sub-20",
    "43683": "Ituano Sub-20",
    "84959": "Ji-Paraná Sub-20",
    "36269": "José Bonifácio Sub-20",
    "27035": "Juventude Sub-20",
    "255588": "Juventude-MA Sub-20",
    "34264": "Juventus-SP Sub-20",
    "262339": "Macapá Sub-20",
    "27265": "Madureira Sub-20",
    "360436": "Meia Noite Sub-20",
    "44049": "Mirassol Sub-20",
    "327569": "Monte Roraima Sub-20",
    "34277": "Nacional-SP Sub-20",
    "59709": "Noroeste Sub-20",
    "31187": "Náutico Sub-20",
    "34103": "Olímpia Sub-20",
    "60124": "Olímpico Sub-20",
    "34289": "Osasco Sporting Sub-20",
    "31182": "Palmeiras Sub-20",
    "271671": "Patriotas-PR Sub-20",
    "332103": "Paulinense Sub-20",
    "272058": "Paulistano-MT Sub-20",
    "50935": "Paysandu Sub-20",
    "115453": "Pinheiro-MA Sub-20",
    "43685": "Ponte Preta Sub-20",
    "264032": "Porto Vitória Sub-20",
    "34267": "Portuguesa Sub-20",
    "34274": "Portuguesa Santista Sub-20",
    "326826": "QFC Sub-20",
    "349320": "Quixadá Sub-20",
    "34143": "RB Bragantino Sub-20",
    "365776": "Real Soccer Sub-20",
    "314084": "Referência FC Sub-20",
    "78683": "Remo Sub-20",
    "243009": "Retrô FC Sub-20",
    "58753": "Rio Branco-ES Sub-20",
    "327020": "Rio Grande SAF Sub-20",
    "59499": "Sampaio Corrêa-RJ Sub-20",
    "59978": "Santa Cruz Sub-20",
    "34270": "Santo André Sub-20",
    "31186": "Santos Sub-20",
    "55038": "Sertãozinho Sub-20",
    "299295": "Sfera FC Sub-20",
    "270993": "Sobradinho Sub-20",
    "38477": "Sport Sub-20",
    "34268": "São Bernardo Sub-20",
    "34263": "São José Sub-20",
    "38488": "São José-RS Sub-20",
    "26824": "São Paulo Sub-20",
    "58427": "São Paulo-AP Sub-20",
    "36291": "Taubaté Sub-20",
    "388050": "Terceiro Milênio Sub-20",
    "229345": "Tirol Sub-20",
    "295737": "Treze Sub-20",
    "298283": "União Atlético Sub-20",
    "34283": "União Mogi Sub-20",
    "55042": "União São João Sub-20",
    "248816": "União-MS Sub-20",
    "101298": "VOCEM Sub-20",
    "27266": "Vasco Sub-20",
    "27009": "Vila Nova Sub-20",
    "27029": "Vitória Sub-20",
    "34109": "XV de Jaú Sub-20",
    "34262": "XV de Piracicaba Sub-20",
}

_ler_calendario = sync.ler_calendario


def ler_calendario():
    """O da feminina, avisando se o ogol usar um código de fase fora do MATA_MATA."""
    jogos = _ler_calendario()
    fases = {j.get("fase", "") for j in jogos}
    novas = sorted(f for f in fases if not f.isdigit() and f not in sync.MATA_MATA)
    if novas:
        print(f"   aviso: fase(s) desconhecida(s) no ogol, jogos não criados: {novas}", file=sys.stderr)
    return jogos


sync.ler_calendario = ler_calendario


def main():
    sync.main()
    # O elenco importado é em parte o da temporada 2026: quem trocou de clube na virada
    # do ano passa para o time sub-20 pelo qual entrou em campo. Só mexe em quem ainda
    # está num time da Copinha (promovido ao profissional fica como está).
    print(f"""
begin;
create temp table cop_time on commit drop as
select distinct x.t as id from jogos j
cross join lateral (values (j.timecasaid), (j.timevisitanteid)) x(t)
where j.competicaoid = (select id from competicoes where nome = {sync.s(sync.COMPETICAO)});

update jogadores y set timeid = u.timeid, dtalt = now()
from (select distinct on (e.jogadorid) e.jogadorid,
             case when e.istimecasa then j.timecasaid else j.timevisitanteid end as timeid
      from escalacoes e join jogos j on j.id = e.jogoid
      where j.competicaoid = (select id from competicoes where nome = {sync.s(sync.COMPETICAO)})
        and j.temporada = {sync.TEMPORADA} and e.usuarioid is null and e.fonte = 'ogol'
      order by e.jogadorid, j.data desc) u
where y.id = u.jogadorid and y.observacoes like {sync.s(sync.OBS + '%')}
  and y.timeid <> u.timeid and y.timeid in (select id from cop_time);
commit;""")


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", newline="\n")
    main()
