"""Curva do ATOR EM INGLÊS para o treino (a entrada que a lib manda); o alvo é a fala PT profissional do mesmo título DUAL.

  .venv-medidas\\Scripts\\python scripts/treino/emocao/preparar_en.py <etapa> --saida dados/treinos/omnivoice/v22 [--titulos a b] [--reusar PASTA]

Etapas, nesta ordem:
  sincronia (CPU, ~1 min por filme) mede o atraso EN×PT pela música e pelos efeitos (sincronia.py) -> <saida>/sincronia.json
  recortar  (CPU) corta a faixa EN na janela de cada fala PT (inicio_fala..fim_fala + atraso, 0,3 s de folga) -> en_central/
  separar   (GPU, serviço separador em :8002) voz EN de cada recorte -> en_voz/
  curvas    (CPU) tom, volume e pausa por quadro (curvas.medir) -> curvas/<título>.curva.json e .pico.json
  conferir  (CPU) trava por fala: -> quarentena.json; título com falas demais fora de hora para tudo com erro

Travas (o v17 treinou 24% das falas com o ator dizendo outra coisa, sem ninguém ver): `recortar` só corta título com
sincronia aprovada; `curvas` e `conferir` recusam título cujo recorte usou outro atraso. Com --reusar (a pasta do v17), o título
cujo atraso antigo está a até 0,15 s do medido não é recortado nem separado de novo.
Títulos: <treinos>/fontes.json ({título: arquivo}), só mídias que o usuário autorizou; falas e voz PT em --dados (v21/dados).
"""
import argparse
import io
import json
import os
import subprocess
import sys
import urllib.request
import wave

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sincronia  # noqa: E402

RAIZ = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", ".."))
TREINOS = os.path.join(RAIZ, "dados", "treinos", "omnivoice")
SR, FOLGA = 44100, 0.3
IOU_FALA = 0.25        # voz do ator e da dublagem quase sem coincidir: fala em quarentena
IOU_TITULO, FORA_MAX = 0.4, 0.10  # até 5% nos 14 títulos certos; 16%, 24% e 41% nos 3 errados


def ler_json(p):
    with open(p, encoding="utf-8") as a:
        return json.load(a)


def gravar(p, x, **k):
    with open(p + ".tmp", "w", encoding="utf-8") as a:
        json.dump(x, a, ensure_ascii=False, **k)
    os.replace(p + ".tmp", p)


def faixas(arq):
    s = json.loads(subprocess.run(["ffprobe", "-v", "error", "-select_streams", "a", "-show_entries", "stream=index,channels:stream_tags=language,title",
                                   "-of", "json", arq], capture_output=True, check=True).stdout)["streams"]

    def eh(x, ling):
        t = x.get("tags", {})
        return ling in (t.get("language", "") + t.get("title", "")).lower()
    k_pt = next(i for i, x in enumerate(s) if eh(x, "por") or eh(x, "pt"))
    k_en = next((i for i, x in enumerate(s) if eh(x, "eng") or eh(x, "ingl")), None)
    if k_en is None and len(s) == 2:
        k_en = 1 - k_pt
    return k_pt, k_en, s[k_en]["channels"], s[k_pt]["channels"]


def central(arq, k, canais, sr, do_arquivo):
    """Canal do diálogo da faixa inteira. Nunca com -ss: o tempo zero tem de ser o mesmo da sincronia e das falas."""
    f = "pan=mono|c0=FC" if canais >= 3 else "pan=mono|c0=0.5*c0+0.5*c1"
    b = subprocess.run(["ffmpeg", "-v", "error", "-i", arq, "-map", f"0:a:{k}", "-af", (sincronia.INICIO if do_arquivo else "") + f, "-ar", str(sr), "-f", "s16le", "-"],
                       capture_output=True, check=True).stdout
    return np.frombuffer(b, np.int16)


def ler_wav(c):
    with wave.open(c) as w:
        x = np.frombuffer(w.readframes(w.getnframes()), np.int16).astype(np.float32) / 32768
        return x.reshape(-1, w.getnchannels()).mean(1), w.getframerate()


def wav(x, sr):
    b = io.BytesIO()
    with wave.open(b, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(sr)
        w.writeframes(x.astype(np.int16).tobytes())
    return b.getvalue()


def etapa_sincronia(a, fontes, mapa):
    for t, arq in fontes.items():
        if t in mapa:
            continue
        kp, ke, _, _ = faixas(arq)
        mapa[t] = sincronia.medir(arq, kp, ke, a.tempo_do_arquivo)
        print(t, "aprovado" if mapa[t]["aprovado"] else "REPROVADO: " + mapa[t]["motivo"], mapa[t]["atraso"], flush=True)
        gravar(a.mapa, mapa, indent=1)


def etapa_recortar(a, fontes, mapa):
    """Pasta do recorte de cada título fica em mapa[t]["recorte"], com o atraso usado."""
    antigos = ler_json(os.path.join(a.reusar, "atrasos.json")) if a.reusar else {}
    for t, arq in fontes.items():
        d = mapa[t]["atraso"]
        sincronia.exigir(mapa[t], d, t)
        if t in antigos and not antigos[t].get("fora") and abs(antigos[t]["atraso"] - d) <= sincronia.TOLERANCIA:
            mapa[t]["recorte"] = {"pasta": os.path.abspath(a.reusar), "atraso": antigos[t]["atraso"]}
            gravar(a.mapa, mapa, indent=1)
            print(t, "recorte reusado", flush=True)
            continue
        _, ke, canais, _ = faixas(arq)
        x = central(arq, ke, canais, SR, mapa[t].get("tempo") == "arquivo")
        pasta = os.path.join(a.saida, "en_central", t)
        os.makedirs(pasta, exist_ok=True)
        falas = ler_json(os.path.join(a.dados, "falas", f"{t}.json"))
        for i, f in enumerate(falas):
            ini, fim = max(0, int((f["inicio_fala"] + d - FOLGA) * SR)), int((f["fim_fala"] + d + FOLGA) * SR)
            if min(fim, len(x)) - ini > SR * 0.5:
                with open(os.path.join(pasta, f"{i}.wav"), "wb") as w:
                    w.write(wav(x[ini:fim], SR))
        mapa[t]["recorte"] = {"pasta": os.path.abspath(a.saida), "atraso": d}
        gravar(a.mapa, mapa, indent=1)
        print(t, "recortado com", d, "s", flush=True)


def etapa_separar(a, fontes, mapa):
    for t in fontes:
        if mapa[t]["recorte"]["pasta"] != os.path.abspath(a.saida):
            continue
        de, para = os.path.join(a.saida, "en_central", t), os.path.join(a.saida, "en_voz", t)
        os.makedirs(para, exist_ok=True)
        for n in sorted(os.listdir(de)):
            if os.path.exists(os.path.join(para, n)):
                continue
            with open(os.path.join(de, n), "rb") as arq:
                voz = urllib.request.urlopen(urllib.request.Request(a.separador, arq.read()), timeout=600).read()
            with open(os.path.join(para, n), "wb") as arq:
                arq.write(voz)
        print(t, "separado", flush=True)


def com_som(x, sr):
    """(início, fim) da voz no trecho, em quadros de 40 ms, ou None."""
    q = sr // 25
    n = len(x) // q
    if n < 5:
        return None
    db = 20 * np.log10(np.sqrt((x[:n * q].reshape(n, q) ** 2).mean(1)) + 1e-9)
    som = np.flatnonzero((db > db.max() - 35) & (db > np.median(db) - 18))
    return None if len(som) < 5 or db.max() < -45 else (som[0], som[-1] + 1)


def pausas(x, sr, n):
    """1 nos silêncios de 120 ms+ a 18 dB abaixo da mediana, no meio da fala (mesma conta de curvas.ritmo)."""
    q = sr // 25
    n = min(n, len(x) // q)
    db = 20 * np.log10(np.sqrt((x[:n * q].reshape(n, q) ** 2).mean(1)) + 1e-9)
    som = np.flatnonzero((db > db.max() - 35) & (db > np.median(db) - 18))
    p = np.zeros(n, int)
    for a, b in zip(som, som[1:]):
        if b - a - 1 >= 3:
            p[a + 1:b] = 1
    return p.tolist()


def recorte(mapa, t):
    r = mapa[t]["recorte"]
    sincronia.exigir(mapa[t], r["atraso"], t)  # a trava: recorte feito com outro atraso não vira curva
    return os.path.join(r["pasta"], "en_voz", t)


def etapa_curvas(a, fontes, mapa):
    import parselmouth
    from curvas import medir
    destino = os.path.join(a.saida, "curvas")
    os.makedirs(destino, exist_ok=True)
    for t in fontes:
        pasta = recorte(mapa, t)
        falas = ler_json(os.path.join(a.dados, "falas", f"{t}.json"))
        with wave.open(os.path.join(a.dados, "voz", f"{t}.wav")) as w:
            sr, picos = w.getframerate(), []
            for f in falas:
                w.setpos(min(int(f["inicio"] * sr), w.getnframes()))
                x = np.frombuffer(w.readframes(max(0, int((f["fim"] - f["inicio"]) * sr))), np.int16) / 32768
                picos.append(round(float(20 * np.log10(np.abs(x).max() + 1e-9)), 2) if len(x) else None)
        gravar(os.path.join(destino, f"{t}.pico.json"), picos)
        brutos, tons = [None] * len(falas), [None] * len(falas)
        for i in range(len(falas)):
            c = os.path.join(pasta, f"{i}.wav")
            if not os.path.exists(c):
                continue
            x, sr = ler_wav(c)
            s = com_som(x, sr)
            if s is None:
                continue
            x = x[s[0] * (sr // 25):s[1] * (sr // 25)]
            hz = parselmouth.Sound(x, sampling_frequency=sr).to_pitch(time_step=0.01, pitch_floor=75, pitch_ceiling=650).selected_array["frequency"]
            if (hz > 0).sum() >= 10:
                tons[i], brutos[i] = float(np.median(12 * np.log2(hz[hz > 0]))), (x, sr)
        pt = np.array([f.get("tom") or np.nan for f in falas], float)
        res = [None] * len(falas)
        for i, b in enumerate(brutos):
            if b is None:
                continue
            viz = [tons[k] for k in range(len(falas)) if tons[k] is not None and abs(pt[k] - pt[i]) <= 1.5]
            m = medir(*b, float(np.median(viz)) if len(viz) >= 5 else tons[i])
            if m:
                res[i] = m | {"pausa": pausas(*b, len(m["st"])), "prog": [0.0] * len(m["st"])}
        gravar(os.path.join(destino, f"{t}.curva.json"), res, separators=(",", ":"))
        print(t, f"{sum(r is not None for r in res)}/{len(res)} com curva", flush=True)


def atividade(x, sr, n):
    """Voz ligada por quadro de 40 ms (até 30 dB abaixo do pico do trecho)."""
    q = sr // 25
    x = np.pad(x, (0, max(0, n * q - len(x))))[:n * q].reshape(n, q)
    db = 20 * np.log10(np.sqrt((x ** 2).mean(1)) + 1e-9)
    return (db > db.max() - 30) & (db > -60)


def coincidencia(pt, en, falas, i, borda=0.2):
    """Fração do tempo em que o ator e a dublagem falam juntos (interseção/união), na janela da fala mais 0,2 s."""
    f = falas[i]
    borda = min(borda, f["inicio_fala"])
    d = f["fim_fala"] - f["inicio_fala"] + 2 * borda
    n = int(d * 25)
    sr = pt.getframerate()
    pt.setpos(min(int((f["inicio_fala"] - borda) * sr), pt.getnframes()))
    p = np.frombuffer(pt.readframes(int(d * sr)), np.int16).astype(np.float32) / 32768
    x, s = ler_wav(en)
    x = x[int((min(FOLGA, f["inicio_fala"]) - borda) * s):]
    u, v = atividade(p, sr, n), atividade(x, s, n)
    return float((u & v).sum() / max(1, (u | v).sum()))


def etapa_conferir(a, fontes, mapa):
    quarentena, ruins = {}, []
    for t in fontes:
        pasta = recorte(mapa, t)
        falas = ler_json(os.path.join(a.dados, "falas", f"{t}.json"))
        with wave.open(os.path.join(a.dados, "voz", f"{t}.wav")) as pt:
            v = {i: coincidencia(pt, os.path.join(pasta, f"{i}.wav"), falas, i) for i in range(len(falas)) if os.path.exists(os.path.join(pasta, f"{i}.wav"))}
        x = np.array(list(v.values()))
        quarentena[t] = [i for i, c in v.items() if c < IOU_FALA]
        fora = float((x < IOU_TITULO).mean())
        print(f"{t:26s} {len(x):5d} falas, mediana {np.median(x):.2f}, fora de hora {fora:.1%}, quarentena {len(quarentena[t])}", flush=True)
        if fora > FORA_MAX:
            ruins.append(t)
    gravar(os.path.join(a.saida, "quarentena.json"), quarentena, indent=1)
    if ruins:
        raise ValueError("falas demais fora de hora: " + ", ".join(ruins))


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    etapas = {"sincronia": etapa_sincronia, "recortar": etapa_recortar, "separar": etapa_separar, "curvas": etapa_curvas, "conferir": etapa_conferir}
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("etapa", choices=etapas)
    ap.add_argument("--saida", required=True)
    ap.add_argument("--dados", default=os.path.join(TREINOS, "v21", "dados"))
    ap.add_argument("--fontes", default=os.path.join(TREINOS, "fontes.json"))
    ap.add_argument("--reusar")
    ap.add_argument("--titulos", nargs="*")
    ap.add_argument("--tempo-do-arquivo", action="store_true", help="sincronia: título transcrito pela lib depois de 2026-12-15")
    ap.add_argument("--separador", default="http://127.0.0.1:8002/separar")
    a = ap.parse_args()
    os.makedirs(a.saida, exist_ok=True)
    a.mapa = os.path.join(a.saida, "sincronia.json")
    fontes = {t: f for t, f in ler_json(a.fontes).items() if not a.titulos or t in a.titulos}
    etapas[a.etapa](a, fontes, ler_json(a.mapa) if os.path.exists(a.mapa) else {})


if __name__ == "__main__":
    main()
