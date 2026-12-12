"""Dados da v2 do estimador: (a) voz sintética passada pelo separador e (b) pares inglês × dublagem profissional.

uso: python preparar_v2.py --dados PASTA_DADOS --videos dados/videos --treino-emocao dados/treinos/omnivoice/base-v1-v4 [--minutos 20]
Precisa do contêiner `separador` ligado (POST /fundo) e da GPU livre (skill gpu-compartilhada).

(a) separados: recortes de treino.npy e retido.npy (dados.py) passam pelo canal sorteado (canal.py), são misturados
    com um fundo real (música e efeitos dos títulos de treino, fora das falas, a uma relação voz/fundo de −5 a 15 dB) e
    separados pelo Demucs como a lib separa (mistura menos o fundo). O alvo continua sendo o canal sorteado. Grava
    sep_treino/sep_retido (.npy de recortes 24 kHz float16 + .json com início, fim e parâmetros).
(b) pares: nos títulos de treino DUAL, a mesma fala (janelas das frases da transcrição pt) na voz separada do inglês e
    da dublagem profissional, 1 a 4 s. Sem rótulo: o estúdio casou a acústica das duas, então o estimador deve dar o
    mesmo canal. Grava pares.npy (inglês e português lado a lado) e pares.json.
Malcolm E01, Welcome to Derry e Superman ficam de fora.
"""
import argparse
import io
import json
import os
import subprocess
import urllib.request
import wave

import numpy as np
from scipy.signal import resample_poly

from canal import TAXA, aplicar

TITULOS = {  # nome em treino-emocao → vídeo DUAL (faixa 0 = pt, 1 = inglês)
    "malcolm_e02": "Malcolm - A Vida Continua Injusta S01E02 WEB-DL 1080p x264 DUAL 5.1.mkv",
    "malcolm_e03": "Malcolm - A Vida Continua Injusta S01E03 WEB-DL 1080p x264 DUAL 5.1.mkv",
    "malcolm_e04": "Malcolm - A Vida Continua Injusta S01E04 WEB-DL 1080p x264 DUAL 5.1.mkv",
    "mortal_kombat2": "Mortal Kombat 2 2026 WEB-DL 1080p x264 DUAL 5.1.mkv",
    "sorveteiro": "O.Sorveteiro.2026.1080p.WEB-DL.DUAL.5.1.mkv",
    "quando_o_ceu": "Quando.o.Céu.se.Engana.2025.1080p.WEB-DL.DUAL.5.1.mkv",
}
T44 = 44100


def ffmono(midia, faixa, ini, dur, taxa=T44):
    b = subprocess.run(["ffmpeg", "-v", "error", "-ss", str(ini), "-t", str(dur), "-i", midia, "-map", f"0:a:{faixa}", "-ac", "1", "-ar", str(taxa),
                        "-f", "s16le", "-"], capture_output=True, check=True).stdout
    return np.frombuffer(b, np.int16).astype(np.float32) / 32768


def fundo_demucs(x):
    """Fundo do separador (POST /fundo) de um sinal mono a 44,1 kHz, em pedaços de 5 min."""
    saida = []
    for i in range(0, len(x), T44 * 300):
        parte = x[i:i + T44 * 300]
        o = io.BytesIO()
        with wave.open(o, "wb") as w:
            w.setnchannels(1); w.setsampwidth(2); w.setframerate(T44); w.writeframes((np.clip(parte, -1, 1) * 32767).astype(np.int16).tobytes())
        r = urllib.request.urlopen(urllib.request.Request("http://127.0.0.1:8002/fundo", o.getvalue()), timeout=1800).read()
        with wave.open(io.BytesIO(r)) as w:
            f = np.frombuffer(w.readframes(w.getnframes()), np.int16).reshape(-1, w.getnchannels()).astype(np.float32).mean(1) / 32768
        f = np.pad(f, (0, max(0, len(parte) - len(f))))[:len(parte)]
        saida.append(f)
    return np.concatenate(saida)


def voz_separada(x44):
    return x44 - fundo_demucs(x44)


def para24(x):
    return resample_poly(x, 160, 294).astype(np.float32)


def frases_pt(te, nome):
    return json.load(open(os.path.join(te, "midias", nome + ".pt.mka.transcricao.json"), encoding="utf-8"))["frases"]


def fundos(videos, te, n, rng, minutos):
    """n trechos de 4,3 s do inglês dos títulos de treino fora das falas: música e efeitos reais."""
    pool = []
    for nome, video in TITULOS.items():
        x = ffmono(os.path.join(videos, video), 1, 0, minutos * 60)
        fala = np.zeros(len(x) // T44 + 1, bool)
        for f in frases_pt(te, nome):
            fala[int(f["inicio"]):int(f["fim"]) + 1] = True
        livres = [s for s in range(0, len(fala) - 5) if not fala[s:s + 5].any()]
        for s in rng.choice(livres, size=min(len(livres), n // len(TITULOS) + 1), replace=False) if livres else []:
            pool.append(x[s * T44:s * T44 + int(4.3 * T44)])
    return pool


def separados(dados, conj, quantos, pool, rng, lote=400):
    x = np.load(os.path.join(dados, conj + ".npy"), mmap_mode="r")
    metas = json.load(open(os.path.join(dados, conj + ".json"), encoding="utf-8"))
    vozes, pedacos, ini = [], [], 0
    for inicio_lote in range(0, quantos, lote):
        mix, rotulos = [], []
        for _ in range(min(lote, quantos - inicio_lote)):
            m = metas[int(rng.integers(len(metas)))]
            s = np.asarray(x[m["a"]:m["b"]], np.float32)
            d = int(rng.uniform(1.0, 4.0) * TAXA)
            if len(s) > d:
                i = int(rng.integers(0, len(s) - d)); s = s[i:i + d]
            y, p = aplicar(s, rng)
            y44 = resample_poly(y, 294, 160).astype(np.float32)
            b = pool[int(rng.integers(len(pool)))][:len(y44)]
            b = np.pad(b, (0, len(y44) - len(b)))
            snr = rng.uniform(-5, 15)
            rb, ry = np.sqrt((b ** 2).mean()) + 1e-9, np.sqrt((y44 ** 2).mean()) + 1e-9
            mix.append(y44 + b * ry / rb * 10 ** (-snr / 20))
            mix.append(np.zeros(int(0.3 * T44), np.float32))
            rotulos.append(p.tolist())
        longo = np.concatenate(mix)
        escala = 0.5 / (np.abs(longo).max() + 1e-9)
        v = para24(voz_separada(longo * escala) / escala)
        pos = 0
        for k in range(len(rotulos)):
            n24 = int(round((len(mix[2 * k]) + len(mix[2 * k + 1])) * TAXA / T44))
            trecho = v[pos:pos + n24]
            trecho = np.pad(trecho, (0, n24 - len(trecho)))
            vozes.append(trecho.astype(np.float16))
            pedacos.append({"a": ini, "b": ini + n24, "parametros": rotulos[k]})
            ini += n24; pos += n24
        print("sep_" + conj, len(pedacos), "de", quantos, flush=True)
    np.save(os.path.join(dados, "sep_" + conj + ".npy"), np.concatenate(vozes))
    json.dump(pedacos, open(os.path.join(dados, "sep_" + conj + ".json"), "w"))


def pares(dados, videos, te, minutos):
    en_all, pt_all, metas, ini = [], [], [], 0
    for nome, video in TITULOS.items():
        caminho = os.path.join(videos, video)
        en = para24(voz_separada(ffmono(caminho, 1, 0, minutos * 60)))
        pt = para24(voz_separada(ffmono(caminho, 0, 0, minutos * 60)))
        for f in frases_pt(te, nome):
            if 1.0 <= f["fim"] - f["inicio"] <= 4.0 and f["fim"] + 0.3 < minutos * 60:
                a, b = int(f["inicio"] * TAXA), int((f["fim"] + 0.3) * TAXA)
                if np.sqrt((en[a:b] ** 2).mean()) > 1e-3 and np.sqrt((pt[a:b] ** 2).mean()) > 1e-3:
                    en_all.append(en[a:b]); pt_all.append(pt[a:b])
                    metas.append({"titulo": nome, "inicio": f["inicio"], "a": ini, "b": ini + b - a}); ini += b - a
        print(nome, sum(1 for m in metas if m["titulo"] == nome), "pares", flush=True)
    np.save(os.path.join(dados, "pares.npy"), np.stack([np.concatenate(en_all), np.concatenate(pt_all)]).astype(np.float16))
    json.dump(metas, open(os.path.join(dados, "pares.json"), "w"))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--dados", required=True)
    ap.add_argument("--videos", required=True)
    ap.add_argument("--treino-emocao", required=True)
    ap.add_argument("--minutos", type=float, default=20)
    ap.add_argument("--sep-treino", type=int, default=4000)
    ap.add_argument("--sep-retido", type=int, default=1000)
    a = ap.parse_args()
    rng = np.random.default_rng(11)
    pool = fundos(a.videos, a.treino_emocao, 1200, rng, a.minutos)
    print("fundos", len(pool), flush=True)
    separados(a.dados, "treino", a.sep_treino, pool, rng)
    separados(a.dados, "retido", a.sep_retido, pool, rng)
    pares(a.dados, a.videos, a.treino_emocao, a.minutos)


if __name__ == "__main__":
    main()
