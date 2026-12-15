"""Conjunto grande do juiz de emoção: pares ator em inglês × dublagem profissional da mesma fala, de vários títulos DUAL.

uso: .venv-medidas\\Scripts\\python conjunto_juiz.py [--por-titulo 150] [--saida dados/conjuntos/juiz-emocao]

Só CPU e só leitura dos dados do treino: voz PT separada (v21/dados/voz), voz EN separada por fala (v17/en_voz, recortada
com o atraso EN×PT de cada título e 0,3 s de folga), textos e tempos (v8/falas) e o resíduo (*.residuo.json).
Personagem = grupo de voz PT (impressão ECAPA, v21/grupos). Entra a fala de 1 a 8 s com resíduo <= -10 dB, de grupo com 8
falas ou mais, em que o ator e a dublagem falam ao mesmo tempo (sobreposição da voz >= 0,6): a escolha não olha emoção.
Até N falas por título, sorteadas por grupo (semente fixa). Grava <saida>/<titulo>.{original,profissional}.pcm (16 kHz) e
conjunto.json, o manifesto do juiz_emocao.py. Para julgar uma versão, acrescente a voz dela em "vozes" de cada fala.
"""
import argparse
import collections
import json
import os
import wave

import numpy as np
from scipy.signal import resample_poly

RAIZ = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "..", ".."))
FOLGA, SR = 0.3, 16000
# Recorte em inglês do v17 (en_voz) fora de hora, medido em janelas de 60 s do título inteiro (2026-12-15): a fala do ator
# é outra. Para usar estes títulos, recorte e separe o inglês de novo.
FORA_DE_HORA = {"truque_de_mestre3": 19.1, "silent_hill_regresso": 11.1, "se_beber_1": 0.9}


def atividade(x, n):
    """Voz ligada por quadro de 40 ms (até 30 dB abaixo do pico do trecho)."""
    q = SR // 25
    x = np.pad(x, (0, max(0, n * q - len(x))))[:n * q].reshape(n, q)
    db = 20 * np.log10(np.sqrt((x ** 2).mean(1)) + 1e-9)
    return (db > db.max() - 30) & (db > -60)


def trecho(w, a, z):
    sr = w.getframerate()
    w.setpos(min(max(0, int(a * sr)), w.getnframes()))
    x = np.frombuffer(w.readframes(int((z - a) * sr)), np.int16).astype(np.float32) / 32768
    x = x.reshape(-1, w.getnchannels()).mean(1)
    g = np.gcd(sr, SR)
    return x if sr == SR else resample_poly(x, SR // g, sr // g).astype(np.float32)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--treinos", default=os.path.join(RAIZ, "dados", "treinos", "omnivoice"))
    ap.add_argument("--saida", default=os.path.join(RAIZ, "dados", "conjuntos", "juiz-emocao"))
    ap.add_argument("--por-titulo", type=int, default=150)
    ap.add_argument("--sobreposicao", type=float, default=0.6)
    a = ap.parse_args()
    T = a.treinos
    ler = lambda p: json.load(open(p, encoding="utf-8"))  # noqa: E731
    rng = np.random.default_rng(0)
    os.makedirs(a.saida, exist_ok=True)
    conjunto = []
    for t in sorted(f[:-5] for f in os.listdir(f"{T}/v21/grupos")):
        falas, grupos = ler(f"{T}/v8/falas/{t}.json"), ler(f"{T}/v21/grupos/{t}.json")
        arq = f"{T}/v8/falas/{t}.residuo.json"
        residuo = ler(arq) if os.path.exists(arq) else [None] * len(falas)
        pt = wave.open(f"{T}/v21/dados/voz/{t}.wav")
        motivos, boas = collections.Counter(), collections.defaultdict(list)
        for i, f in enumerate(falas):
            ini, fim, en = f["inicio_fala"], f["fim_fala"], f"{T}/v17/en_voz/{t}/{i}.wav"
            if not 1 <= fim - ini <= 8:
                motivos["duração"] += 1
            elif residuo[i] is not None and residuo[i] > -10:
                motivos["resíduo"] += 1
            elif not os.path.exists(en):
                motivos["sem inglês"] += 1
            else:
                p = trecho(pt, ini, fim)
                with wave.open(en) as w:
                    folga = min(FOLGA, ini)
                    e = trecho(w, folga, folga + fim - ini)
                n = int((fim - ini) * 25)
                ap_, ae = atividade(p, n), atividade(e, n)
                s = (ap_ & ae).sum() / max(1, (ap_ | ae).sum())
                if s < a.sobreposicao:
                    motivos["fora de hora"] += 1
                else:
                    boas[grupos[i]].append((i, p, e, round(float(s), 2)))
        pool = {g: v for g, v in boas.items() if len(v) >= 8}
        motivos["grupo pequeno"] = sum(len(v) for v in boas.values()) - sum(len(v) for v in pool.values())
        total = sum(len(v) for v in pool.values())
        if not total:
            print(t, "sem falas", dict(motivos), flush=True)
            continue
        fracao = min(1, a.por_titulo / total)
        escolhidas = []
        for g, v in sorted(pool.items()):
            k = max(8, round(len(v) * fracao))
            escolhidas += [(g, v[j]) for j in sorted(rng.choice(len(v), min(k, len(v)), replace=False))]
        if t in FORA_DE_HORA:  # só depois do sorteio: os outros títulos continuam com as mesmas falas
            print(f"{t}: fora, inglês {FORA_DE_HORA[t]} s adiantado", flush=True)
            continue
        escolhidas.sort(key=lambda q: q[1][0])
        pos, saidas = 0.0, {"original": [], "profissional": []}
        for g, (i, p, e, s) in escolhidas:
            m = min(len(p), len(e))
            saidas["profissional"].append(p[:m])
            saidas["original"].append(e[:m])
            fim = pos + m / SR
            conjunto.append({"titulo": t, "id": i, "inicio": falas[i]["inicio_fala"], "personagem": f"{t}:{g}", "texto": falas[i]["texto"],
                             "original": "", "sobreposicao": s,
                             "vozes": {v: [os.path.join(os.path.abspath(a.saida), f"{t}.{v}.pcm").replace(os.sep, "/"), round(pos, 4), round(fim, 4)] for v in saidas}})
            pos = fim
        for v, xs in saidas.items():
            (np.clip(np.concatenate(xs), -1, 1) * 32767).astype(np.int16).tofile(f"{a.saida}/{t}.{v}.pcm")
        print(f"{t}: {len(escolhidas)} de {total} boas, {len(pool)} personagens; fora: {dict(motivos)}", flush=True)
    json.dump(conjunto, open(f"{a.saida}/conjunto.json", "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    print(len(conjunto), "falas,", len({f["personagem"] for f in conjunto}), "personagens")


if __name__ == "__main__":
    main()
