"""Sincronia EN×PT dos títulos DUAL: confere, pela música e pelos efeitos, se o recorte do ator é da mesma fala da dublagem.

Por que existe: no v17 três filmes saíram com a fala errada. O atraso foi medido com `ffmpeg -ss` (tempo do arquivo) e
usado no áudio decodificado inteiro, que começa na 1ª amostra da faixa: a faixa PT que começa depois do vídeo (19,0 s,
10,5 s e 1,0 s) perde esse início. Aqui as duas faixas são decodificadas inteiras, do jeito que os recortes usam, então o
atraso medido (tempo EN = tempo PT + atraso) já vale para eles. Falas no tempo do arquivo: --tempo-do-arquivo.

  medir(arq, faixa_pt, faixa_en) -> mapa do título: atraso, resíduo (MAD), deriva, saltos, janelas confiáveis, aprovado
  exigir(mapa, usado)            -> ValueError se o mapa não for confiável ou o atraso usado fugir dele
  uso direto: python sincronia.py <mídia> [<mídia>...] [--pt 0 --en 1] [--usado 0.19]

Sinal: música e efeitos, não o canal central (lá estão justamente as vozes, que são diferentes). 5.1 = L+R+Ls+Rs; se uma das
faixas é estéreo, L−R das duas (o diálogo, no centro, se anula). Três passos: envelope do título inteiro (±120 s, com a razão entre o
1º e o 2º pico), envelope por janela de 60 s e, dentro dela, GCC-PHAT na onda. Só CPU, ~1 min por filme.
"""
import argparse
import json
import subprocess
import sys

import numpy as np

SR, Q = 8000, 100
JANELA, PASSO = 60, 30
RAZAO_GLOBAL, RAZAO_JANELA = 1.5, 1.3
TOLERANCIA = 0.15       # atraso usado pode fugir do mapa até aqui (s)
MAD_MAX, CONFIAVEIS_MIN = 0.08, 0.5
SALTO = 0.08


def canais(arq, k):
    s = json.loads(subprocess.run(["ffprobe", "-v", "error", "-select_streams", f"a:{k}", "-show_entries", "stream=channels",
                                   "-of", "json", arq], capture_output=True, check=True).stdout)["streams"][0]
    return s["channels"]


INICIO = "aresample=first_pts=0,"  # silêncio no que falta antes da 1ª amostra: tempo do arquivo, como a lib desde 2026-12-15


def efeitos(arq, k, n, estereo, sr=SR, do_arquivo=False):
    """Música e efeitos da faixa inteira. Tempo zero: a 1ª amostra da faixa ou, com do_arquivo, o início do arquivo."""
    if estereo:
        f = "pan=mono|c0=0.5*c0-0.5*c1" if n < 6 else "pan=mono|c0=0.3*c0+0.2*c4-0.3*c1-0.2*c5"
    else:
        f = "pan=mono|c0=0.25*c0+0.25*c1+0.25*c4+0.25*c5"
    b = subprocess.run(["ffmpeg", "-v", "error", "-i", arq, "-map", f"0:a:{k}", "-af", (INICIO if do_arquivo else "") + f, "-ar", str(sr), "-f", "s16le", "-"],
                       capture_output=True, check=True).stdout
    return np.frombuffer(b, np.int16).astype(np.float32) / 32768


def envelope(x):
    """Subidas de energia a 100 Hz (o ataque dos sons marca o tempo melhor que o nível)."""
    q = SR // Q
    e = np.log(np.sqrt((x[:len(x) // q * q].reshape(-1, q) ** 2).mean(1)) + 1e-4)
    return np.maximum(np.diff(e, prepend=e[:1]), 0)


def correlacao(a, b):
    """Correlação normalizada de `a` em cada posição de `b` (len(b) >= len(a))."""
    n, N = len(a), 1 << int(np.ceil(np.log2(len(a) + len(b))))
    a = (a - a.mean()) / (a.std() + 1e-9)
    c = np.fft.irfft(np.fft.rfft(b, N) * np.conj(np.fft.rfft(a, N)), N)[:len(b) - n + 1]
    s1, s2 = np.cumsum(np.r_[0, b]), np.cumsum(np.r_[0, b.astype(float) ** 2])
    var = (s2[n:] - s2[:-n]) / n - ((s1[n:] - s1[:-n]) / n) ** 2
    return c / n / np.sqrt(np.maximum(var, 1e-8))


def pico(c, fora):
    i = int(c.argmax())
    r = c.copy()
    r[max(0, i - fora):i + fora + 1] = -1
    return i, float(c[i]), float(c[i] / max(r.max(), 1e-3))


def gcc_phat(a, b, sr, maximo):
    """Atraso de b em relação a a (s), até ±maximo, e a razão entre o 1º e o 2º pico."""
    N = 1 << int(np.ceil(np.log2(len(a) + len(b))))
    R = np.fft.rfft(b, N) * np.conj(np.fft.rfft(a, N))
    r = np.fft.irfft(R / (np.abs(R) + 1e-9), N)
    m = int(maximo * sr)
    r = np.r_[r[-m:], r[:m + 1]]
    i, _, razao = pico(r, int(0.002 * sr))
    return (i - m) / sr, razao


def medir_sinais(p, e, maximo=120):
    """Mapa do título a partir dos efeitos PT e EN (SR amostras por segundo)."""
    ep, ee = envelope(p), envelope(e)
    M = maximo * Q
    c = correlacao(ep[M:len(ep) - M], np.pad(ee, (0, max(0, len(ep) - len(ee))))[:len(ep)])
    i, v, razao = pico(c, Q // 2)
    d0 = (i - M) / Q
    pts, total = [], 0
    for t in range(0, len(ep) // Q - JANELA, PASSO):
        a = ep[t * Q:(t + JANELA) * Q]
        ini = int((t + d0 - 5) * Q)
        if ini < 0 or ini + (JANELA + 10) * Q > len(ee):
            continue
        total += 1
        if a.std() < 1e-4:
            continue
        j, vj, rj = pico(correlacao(a, ee[ini:ini + (JANELA + 10) * Q]), Q // 5)
        if rj < RAZAO_JANELA or vj < 0.15:
            continue
        g = d0 - 5 + j / Q
        z = int((t + g) * SR)
        if z < 0:
            continue
        f, rf = gcc_phat(p[t * SR:(t + JANELA) * SR], e[z:z + JANELA * SR], SR, 0.1)
        pts.append((t + JANELA / 2, g + (f if rf >= RAZAO_JANELA else 0), rf >= RAZAO_JANELA))
    o = {"corr_global": round(v, 3), "razao_global": round(razao, 2), "janelas": total, "confiaveis": round(len(pts) / max(1, total), 2)}
    if len(pts) < 5:
        return o | {"atraso": round(d0, 3), "aprovado": False, "motivo": "poucas janelas confiáveis"}
    t, d = np.array([x[:2] for x in pts]).T
    med = float(np.median(d))
    # deriva robusta (Theil-Sen) e trechos de atraso constante
    ii, jj = np.triu_indices(len(t), 1)
    deriva = float(np.median((d[jj] - d[ii]) / (t[jj] - t[ii])))
    suave = np.array([np.median(d[max(0, k - 1):k + 2]) for k in range(len(d))])
    trechos = []
    for a, b in zip(t, suave):
        if trechos and abs(b - np.median(trechos[-1][2])) <= SALTO:
            trechos[-1][1] = a
            trechos[-1][2].append(b)
        else:
            trechos.append([a, a, [b]])
    trechos = [[round(a), round(b), round(float(np.median(x)), 3), len(x)] for a, b, x in trechos if len(x) >= 3]
    mad = float(1.4826 * np.median(np.abs(d - med)))
    fora = float((np.abs(d - med) > TOLERANCIA).mean())
    motivo = [m for ok, m in ((razao >= RAZAO_GLOBAL, "pico global sem destaque"), (len(pts) / max(1, total) >= CONFIAVEIS_MIN, "poucas janelas confiáveis"),
                              (mad <= MAD_MAX, "atraso muda dentro do título"), (abs(deriva) < 5e-5, "velocidades diferentes"),
                              (fora <= 0.1, "mais de 10% das janelas em outro atraso")) if not ok]
    return o | {"atraso": round(med, 3), "mad": round(mad, 4), "deriva_s_por_hora": round(deriva * 3600, 3), "fora_do_atraso": round(fora, 3),
                "precisas": round(float(np.mean([x[2] for x in pts])), 2), "trechos": trechos, "aprovado": not motivo, "motivo": "; ".join(motivo)}


def medir(arq, k_pt, k_en, do_arquivo=False):
    np_, ne = canais(arq, k_pt), canais(arq, k_en)
    est = min(np_, ne) < 6
    return medir_sinais(efeitos(arq, k_pt, np_, est, do_arquivo=do_arquivo), efeitos(arq, k_en, ne, est, do_arquivo=do_arquivo)) | {"tempo": "arquivo" if do_arquivo else "faixa"}


def exigir(mapa, usado, nome=""):
    """Trava do preparo: sem mapa confiável, ou com atraso usado longe do medido, não recorta."""
    if not mapa["aprovado"]:
        raise ValueError(f"{nome}: sincronia não confirmada ({mapa['motivo']})")
    if abs(usado - mapa["atraso"]) > TOLERANCIA:
        raise ValueError(f"{nome}: atraso usado {usado:+.2f} s, medido {mapa['atraso']:+.2f} s")


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("midias", nargs="+")
    ap.add_argument("--pt", type=int, default=0)
    ap.add_argument("--en", type=int, default=1)
    ap.add_argument("--usado", type=float)
    ap.add_argument("--tempo-do-arquivo", action="store_true", help="falas contadas do início do arquivo (transcrição da lib desde 2026-12-15)")
    a = ap.parse_args()
    ruim = False
    for m in a.midias:
        r = medir(m, a.pt, a.en, a.tempo_do_arquivo)
        print(m, json.dumps(r, ensure_ascii=False), flush=True)
        try:
            exigir(r, r["atraso"] if a.usado is None else a.usado, m)
        except ValueError as x:
            print("REPROVADO", x, flush=True)
            ruim = True
    sys.exit(ruim)


if __name__ == "__main__":
    main()
