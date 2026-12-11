"""Teste (2026-12-04): risada escolhida também pela forma dos pulsos, como a do ator. Para as 9 risadas do Malcolm E01,
na voz da lib (trilha da v33d), com o adaptador dado, gera 32 sementes; na risada de um pulso só do ator (ex.: 1:39) pede a
duração ativa do ator, sem o mínimo de 0,4 s. Escolhe pela distância de hoje (duração, "ha", parte com tom: risada_v7b) e
pela distância com a forma dos pulsos (pulsos.py: número de pulsos, duração de cada pulso, queda depois do pico, ar
(planura espectral), parte com tom). Uso: python risadas_forma.py <nome> <pasta do adaptador>
Saída: /saida/forma_<nome>.json e /saida/trechos/forma_<nome>/<id>.wav (a escolhida pela forma)."""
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
import risada_v7b as V  # noqa: E402
import servidor  # noqa: E402

servidor.LORA = sys.argv[2]
SEMENTES = 32
codigo = open("/dados/pulsos.py", encoding="utf-8").read().split("voz, sr = soundfile.read")[0]
P = {}
exec(codigo, P)


def forma(x, sr):
    return P["resumo"](P["pulsos"](x, sr))


def dist_forma(g, a):
    if not g:
        return 99.0
    d = abs(g["pulsos"] - a["pulsos"]) / max(a["pulsos"], 1)
    d += abs(np.log(max(g["dur_ms"], 5) / max(a["dur_ms"], 5)))
    d += abs(g["queda_50ms"] - a["queda_50ms"]) / 10
    d += abs(np.log10(max(g["planura"], 1e-4) / max(a["planura"], 1e-4))) / 2
    d += abs(g["com_tom"] - a["com_tom"])
    return round(float(d), 2)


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
    voz_en, sr_en = soundfile.read("/det/voz/malcolm_e01.wav", dtype="float32")
    os.makedirs(f"/saida/trechos/forma_{nome}", exist_ok=True)
    saida = []
    for r in risadas:
        ra, rb, orig = r["inicio"], r["fim"], r["original"]
        ator = forma(voz_en[int((ra - 0.05) * sr_en):int((rb + 0.05) * sr_en)], sr_en)
        duracao = orig["duracao"] if ator["pulsos"] == 1 else max(0.4, orig["duracao"])
        perto = min(dub, key=lambda f: min(abs(f["inicio"] - rb), abs(f["fim"] - ra)))
        ref_fala = max((f for f in dub if f["falante"] == perto["falante"] and 1.5 <= f["fim"] - f["inicio"] <= 6),
                       key=lambda f: -abs(f["inicio"] - ra), default=perto)
        ref = trilha[int(ref_fala["inicio"] * sr):int(ref_fala["fim"] * sr)]
        cands = []
        for semente in range(SEMENTES):
            dados, _ = servidor.falar({"texto": "[laughter]", "referencia": base64.b64encode(wav(ref, sr)).decode(),
                                       "texto_referencia": ref_fala["texto"], "instrucao": "portuguese accent",
                                       "duracao": duracao, "lora": True, "semente": semente})
            x, t = soundfile.read(io.BytesIO(dados), dtype="float32")
            m, f = V.medir(x, t), forma(x, t)
            cands.append({"semente": semente, **m, "forma": f, "dist_hoje": round(V.distancia(m, orig), 2),
                          "dist_forma": dist_forma(f, ator), "_wav": dados})
        hoje = min(cands, key=lambda c: c["dist_hoje"])
        nova = min(cands, key=lambda c: c["dist_forma"] + c["dist_hoje"] / 2)
        open(f"/saida/trechos/forma_{nome}/{r['id']}.wav", "wb").write(nova["_wav"])
        limpo = lambda c: {k: v for k, v in c.items() if k != "_wav"}  # noqa: E731
        item = {"id": r["id"], "ator": ator, "duracao_pedida": duracao, "hoje": limpo(hoje), "forma": limpo(nova),
                "melhor_forma_possivel": min(c["dist_forma"] for c in cands),
                "candidatas": [limpo(c) for c in cands]}
        saida.append(item)
        print(nome, r["id"], "pedida", duracao, "ator", ator, "| hoje", hoje["dist_forma"], hoje["forma"],
              "| forma", nova["dist_forma"], nova["forma"], flush=True)
    json.dump(saida, open(f"/saida/forma_{nome}.json", "w", encoding="utf-8"), ensure_ascii=False, indent=1)


if __name__ == "__main__":
    main()
