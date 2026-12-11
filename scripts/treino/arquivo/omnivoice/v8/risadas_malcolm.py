"""Bancada das risadas do Malcolm E01 (v8, 2026-12-03): as 9 risadas dos 10 min achadas no original (risadas_v7b.json,
com as medidas do ator), geradas como "[laughter]" na voz que a lib dá ao personagem hoje (trilha da v33d, fala do mesmo
falante mais perto), com a duração do ator, em 16 sementes, pelo adaptador de DUBLADOR_LORA. Mede em cada semente a
parte com tom, a duração ativa e os "ha" (como risada_v7b.py) e escolhe a semente como a lib (semelhança com o ator).
Uso (imagem do dublador): python risadas_malcolm.py <nome> <pasta do adaptador>  -> /saida/risadas_<nome>.json e /saida/trechos/<nome>/<id>.wav
"""
import base64
import io
import json
import os
import sys

import numpy as np
import soundfile

sys.path.insert(0, "/app")
sys.path.insert(0, "/v5")
os.environ.setdefault("DUBLADOR_MODELO", "edwixx/omnivoice-brpt-v15")
os.environ["DUBLADOR_LORA_MODO"] = "nunca"
import risada_v7b as V  # noqa: E402  (medir, distancia; ele fixa DUBLADOR_LORA no v7: refeito abaixo)
os.environ["DUBLADOR_LORA"] = sys.argv[2]
import servidor  # noqa: E402

servidor.LORA = sys.argv[2]
SEMENTES = 16
SOPRADA = 0.45


def wav(x, t):
    o = io.BytesIO()
    soundfile.write(o, x, t, subtype="PCM_16", format="WAV")
    return o.getvalue()


def main():
    nome = sys.argv[1]
    servidor._carregar(servidor.MODELO)
    risadas = json.load(open("/v5/risadas_v7b.json", encoding="utf-8"))
    dub = json.load(open("/v33d/e01leg_10min.v33d.pt.revisar.mkv.dublagem.json", encoding="utf-8"))
    trilha, sr = soundfile.read("/v33d/voz_guardada.wav", dtype="float32")
    if trilha.ndim > 1:
        trilha = trilha.mean(1)
    os.makedirs(f"/saida/trechos/{nome}", exist_ok=True)
    saida = []
    for r in risadas:
        ra, rb, orig = r["inicio"], r["fim"], r["original"]
        perto = min(dub, key=lambda f: min(abs(f["inicio"] - rb), abs(f["fim"] - ra)))
        ref_fala = max((f for f in dub if f["falante"] == perto["falante"] and 1.5 <= f["fim"] - f["inicio"] <= 6),
                       key=lambda f: -abs(f["inicio"] - ra), default=perto)
        ref = trilha[int(ref_fala["inicio"] * sr):int(ref_fala["fim"] * sr)]
        cands = []
        for semente in range(SEMENTES):
            dados, info = servidor.falar({"texto": "[laughter]", "referencia": base64.b64encode(wav(ref, sr)).decode(),
                                          "texto_referencia": ref_fala["texto"], "instrucao": "portuguese accent",
                                          "duracao": max(0.4, orig["duracao"]), "lora": True, "semente": semente})
            x, t = soundfile.read(io.BytesIO(dados), dtype="float32")
            m = V.medir(x, t)
            cands.append({"semente": semente, "lora": info.get("lora"), **m, "distancia": round(V.distancia(m, orig), 2), "_wav": dados})
        escolhida = min(cands, key=lambda c: c["distancia"])
        open(f"/saida/trechos/{nome}/{r['id']}.wav", "wb").write(escolhida["_wav"])
        tons = [c["tom_parte"] for c in cands]
        item = {"id": r["id"], "inicio": ra, "original": orig, "referencia": ref_fala["texto"],
                "tom_parte_mediana": round(float(np.median(tons)), 2), "sopradas": int(sum(t <= SOPRADA for t in tons)),
                "escolhida": {k: v for k, v in escolhida.items() if k != "_wav"},
                "candidatas": [{k: v for k, v in c.items() if k != "_wav"} for c in cands]}
        saida.append(item)
        print(nome, r["id"], "ator", orig["tom_parte"], "mediana", item["tom_parte_mediana"], "sopradas", item["sopradas"], "/16",
              "escolhida", escolhida["tom_parte"], escolhida["duracao"], escolhida["ha"], "lora", escolhida["lora"], flush=True)
    json.dump(saida, open(f"/saida/risadas_{nome}.json", "w", encoding="utf-8"), ensure_ascii=False, indent=1)


if __name__ == "__main__":
    main()
