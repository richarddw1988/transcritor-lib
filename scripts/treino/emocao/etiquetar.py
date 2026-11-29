"""Etiqueta de emoção de cada fala (gemma3:12b no Ollama) pelo texto, pelas falas vizinhas e pelo volume e tom medidos.

uso: python scripts/treino/emocao/etiquetar.py DADOS [nome ...]

Lê DADOS/falas/<nome>.json e .ecapa.npy (de preparar.py) e grava DADOS/falas/<nome>.rotulos.json: para cada fala,
emocao (neutral, happy, sad, angry, scared, surprised), entrega (normal, shouting, whisper) e as medidas relativas que
foram ao modelo. O volume e o tom são relativos ao "jeito normal" de quem fala: mediana das falas com voz parecida
(impressão ECAPA >= 0,55) no mesmo título. O mesmo pedido (instrução, esquema e medidas) é o que a lib faz na dublagem
(Transcritor.Dublagem, EmocaoFalas): treino e uso precisam ver a mesma coisa. Precisa do Ollama ligado com gemma3:12b
(e da GPU livre de outros serviços).
"""

import json
import os
import sys
import time
import urllib.request

import numpy as np

OLLAMA = os.environ.get("OLLAMA_URL", "http://127.0.0.1:11434")
MODELO = "gemma3:12b"
POR_PEDIDO = 12  # falas etiquetadas por pedido
CONTEXTO = 3  # falas vizinhas mandadas antes e depois só como contexto
SEMELHANCA_FALANTE = 0.55
MIN_VIZINHOS = 5
# O modelo de texto marca grito e sussurro só pelas palavras com frequência (sussurro em fala de volume normal); a
# entrega só fica se a medida confirmar. As mesmas réguas estão em EmocaoFalas (lib); um teste confere.
SUSSURRO_MAX_DB = -4.0
GRITO_MIN_DB = 1.5
GRITO_MIN_TOM = 4.0

EMOCOES = ["neutral", "happy", "sad", "angry", "scared", "surprised"]
ENTREGAS = ["normal", "shouting", "whisper"]

INSTRUCAO = (
    "You label how each line of a film or TV dialogue is acted, for dubbing it into another language. The user sends "
    "JSON with numbered lines (\"falas\") and a few lines before and after for context. Each numbered line has its text "
    "and measurements of how the actor said it: \"volume_db\" and \"tom_st\" are the loudness (dB) and pitch "
    "(semitones) relative to the same actor's usual voice, \"ritmo\" is the speed relative to normal speech (1 = "
    "normal); null means not measured. For each numbered line choose \"emocao\": neutral, happy, sad, angry, scared or "
    "surprised; and \"entrega\": normal, shouting or whisper. The mix is compressed, so loudness varies little: use "
    "shouting only when the words are a yell and the volume is above the actor's usual (+2 dB or more) or the pitch is "
    "clearly higher; whisper only when the words fit and it is clearly quieter (-4 dB or less). Most lines of a "
    "conversation are neutral and normal: choose another emotion only when the words, "
    "the context or the measurements show it. Reply only with JSON: {\"falas\": [{\"n\": 1, \"emocao\": \"...\", "
    "\"entrega\": \"...\"}, ...]} with one item per numbered line."
)

ESQUEMA = {
    "type": "object",
    "properties": {
        "falas": {
            "type": "array",
            "items": {
                "type": "object",
                "properties": {
                    "n": {"type": "integer"},
                    "emocao": {"type": "string", "enum": EMOCOES},
                    "entrega": {"type": "string", "enum": ENTREGAS},
                },
                "required": ["n", "emocao", "entrega"],
            },
        }
    },
    "required": ["falas"],
}


def relativas(falas: list[dict], ecapa: np.ndarray) -> list[dict]:
    """Volume (dB) e tom (semitons) relativos à mediana das falas da mesma voz (ou do título, se a voz tem poucas
    falas), e ritmo (letras/s) relativo ao do título. A lib faz igual com os personagens (EmocaoFalas.Medidas)."""
    sem = ecapa @ ecapa.T
    tom = np.array([np.nan if f["tom"] is None else f["tom"] for f in falas], dtype=float)
    db = np.array([np.nan if f["db"] is None else f["db"] for f in falas], dtype=float)
    ritmo = np.array([f["letras"] / max(0.3, f["fim_fala"] - f["inicio_fala"]) for f in falas])
    tom_titulo, db_titulo, ritmo_titulo = np.nanmedian(tom), np.nanmedian(db), np.median(ritmo)
    saida = []
    for i in range(len(falas)):
        vizinhos = np.flatnonzero(sem[i] >= SEMELHANCA_FALANTE)
        tom_base, db_base = tom_titulo, db_titulo
        if len(vizinhos) > MIN_VIZINHOS:
            if np.sum(~np.isnan(tom[vizinhos])) >= 3:
                tom_base = np.nanmedian(tom[vizinhos])
            if np.sum(~np.isnan(db[vizinhos])) >= 3:
                db_base = np.nanmedian(db[vizinhos])
        saida.append({
            "volume_db": None if np.isnan(db[i]) else round(float(db[i] - db_base), 1),
            "tom_st": None if np.isnan(tom[i]) else round(float(tom[i] - tom_base), 1),
            "ritmo": round(float(ritmo[i] / ritmo_titulo), 2),
            "vizinhos": int(len(vizinhos) - 1),
        })
    return saida


def conferir_entrega(entrega: str, volume_db: float | None, tom_st: float | None) -> str:
    """Grito só com volume acima do normal ou tom bem mais alto; sussurro só com volume bem abaixo; senão normal."""
    if entrega == "whisper" and (volume_db is None or volume_db > SUSSURRO_MAX_DB):
        return "normal"
    if entrega == "shouting" and not ((volume_db or 0) >= GRITO_MIN_DB or (tom_st or 0) >= GRITO_MIN_TOM):
        return "normal"
    return entrega


def pedir(corpo: dict) -> dict:
    # Igual ao ClienteOllama da lib: temperatura 0, teto de tokens, JSON compacto, sem mexer no contexto.
    pedido = {
        "model": MODELO,
        "stream": False,
        "format": ESQUEMA,
        "keep_alive": "10m",
        "options": {"temperature": 0, "num_predict": 100 + 40 * len(corpo["falas"])},
        "messages": [
            {"role": "system", "content": INSTRUCAO},
            {"role": "user", "content": json.dumps(corpo, ensure_ascii=False, separators=(",", ":"))},
        ],
    }
    for tentativa in range(3):
        try:
            req = urllib.request.Request(OLLAMA + "/api/chat", json.dumps(pedido).encode("utf-8"),
                                         {"Content-Type": "application/json"})
            resposta = json.loads(urllib.request.urlopen(req, timeout=600).read())
            return json.loads(resposta["message"]["content"])
        except (OSError, ValueError, KeyError) as erro:
            print(f"  falhou ({erro}); de novo", flush=True)
            time.sleep(5)
    return {"falas": []}


def etiquetar(pasta: str, nome: str) -> None:
    saida = os.path.join(pasta, "falas", f"{nome}.rotulos.json")
    if os.path.exists(saida):
        print(f"{nome}: já etiquetado", flush=True)
        return
    with open(os.path.join(pasta, "falas", f"{nome}.json"), encoding="utf-8") as arq:
        falas = json.load(arq)
    medidas = relativas(falas, np.load(os.path.join(pasta, "falas", f"{nome}.ecapa.npy")))
    rotulos: list[dict | None] = [None] * len(falas)
    t0 = time.time()
    for ini in range(0, len(falas), POR_PEDIDO):
        bloco = range(ini, min(ini + POR_PEDIDO, len(falas)))
        corpo = {
            "antes": [falas[j]["texto"] for j in range(max(0, ini - CONTEXTO), ini)],
            "falas": [{"n": k + 1, "texto": falas[j]["texto"], "volume_db": medidas[j]["volume_db"],
                       "tom_st": medidas[j]["tom_st"], "ritmo": medidas[j]["ritmo"]} for k, j in enumerate(bloco)],
            "depois": [falas[j]["texto"] for j in range(bloco.stop, min(len(falas), bloco.stop + CONTEXTO))],
        }
        for item in pedir(corpo).get("falas", []):
            k = item.get("n", 0) - 1
            if 0 <= k < len(bloco) and item.get("emocao") in EMOCOES and item.get("entrega") in ENTREGAS:
                m = medidas[bloco[k]]
                rotulos[bloco[k]] = {"emocao": item["emocao"],
                                     "entrega": conferir_entrega(item["entrega"], m["volume_db"], m["tom_st"]),
                                     "entrega_modelo": item["entrega"]}
        if (ini // POR_PEDIDO) % 20 == 0:
            print(f"  {nome}: {bloco.stop}/{len(falas)} ({time.time() - t0:.0f} s)", flush=True)
    resultado = [dict(r or {"emocao": None, "entrega": None}, **m) for r, m in zip(rotulos, medidas)]
    with open(saida, "w", encoding="utf-8") as arq:
        json.dump(resultado, arq, ensure_ascii=False, indent=0)
    contagem: dict[str, int] = {}
    for r in resultado:
        chave = f"{r['emocao']}/{r['entrega']}"
        contagem[chave] = contagem.get(chave, 0) + 1
    print(f"{nome}: {len(falas)} falas em {time.time() - t0:.0f} s; {sorted(contagem.items(), key=lambda x: -x[1])}",
          flush=True)


def main() -> None:
    pasta = sys.argv[1]
    nomes = sys.argv[2:] or sorted(os.path.basename(c)[:-5] for c in os.listdir(os.path.join(pasta, "falas"))
                                   if c.endswith(".json") and "." not in c[:-5])  # sem .rotulos.json, .emo2vec.json
    for nome in nomes:
        etiquetar(pasta, nome.removesuffix(".json"))


if __name__ == "__main__":
    main()
