"""Copinha masculina 2027: elencos sub-20 pela página de cada equipe no ogol.com.br.

Mesma leitura e mesmo SQL do copinha-feminina-jogadoras-ogol.py (ver a explicação lá).
Roda na máquina do analista, no cmd, a partir da pasta do repositório:

    python scripts\\copinha-masculina-jogadores-ogol.py | ssh root@76.13.160.202 "sudo -u postgres psql -d projectcomentarista -v ON_ERROR_STOP=1 -f -"

Diferenças para a feminina:
  - lê duas temporadas, 2027 e 2026. Em dezembro a de 2027 está quase vazia no ogol e o
    elenco vem da de 2026; rodar de novo quando os clubes forem inscritos completa;
  - quem aparece em mais de um clube entra uma vez só, no da temporada 2027 se houver
    (a chave é o id do jogador, e sem isto ele seria criado duas vezes);
  - clube pequeno sem elenco no ogol vira aviso, não erro: os jogadores dele entram
    pela súmula, no copinha-masculina-ogol-sync.py.
Leva uns 7 minutos: 256 páginas, uma a cada 1,5 s.
"""
import importlib.util
import os
import sys

AQUI = os.path.dirname(os.path.abspath(__file__))


def _carregar(nome, arquivo):
    spec = importlib.util.spec_from_file_location(nome, os.path.join(AQUI, arquivo))
    modulo = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(modulo)
    return modulo


sync = _carregar("sync_masculina", "copinha-masculina-ogol-sync.py").sync
elenco = _carregar("elenco_feminina", "copinha-feminina-jogadoras-ogol.py")
elenco.sync = sync
elenco.baixar = sync.baixar  # já espera 1,5 s entre páginas e repete em erro passageiro

EPOCAS = ("156", "155")  # epoca_id de 2027 e de 2026 no ogol, na ordem de preferência


def ler_elencos():
    times = sorted(sync.TIMES.items(), key=lambda kv: kv[1])
    por_time = {nome: [] for _, nome in times}
    vistos = set()
    for epoca in EPOCAS:
        elenco.EPOCA = epoca
        for id_equipe, nome in times:
            lidos = elenco.ler_elenco(id_equipe)
            print(f"-- {epoca} {nome}: {len(lidos)}", file=sys.stderr, flush=True)
            for j in lidos:
                if j["id"] in vistos:
                    continue
                vistos.add(j["id"])
                j["numero"] = j["numero"] or None  # o ogol usa 0 para "sem número"
                por_time[nome].append(j)
    for nome, jogadores in por_time.items():
        if not jogadores:
            print(f"   aviso: {nome} sem elenco no ogol", file=sys.stderr)
    return list(por_time.items())


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", newline="\n")
    elenco.gravar(ler_elencos())
