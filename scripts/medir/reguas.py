"""Réguas da dublagem por fala, personagem e cena, contra o original e (títulos DUAL) a dublagem profissional.

Mede sempre a VOZ e o FUNDO separados (Demucs, a mesma separação nos três lados), nunca a razão voz/fundo: com a sala
ligada o Demucs põe a parte "molhada" da voz dublada no fundo, e a razão chegou a errar 10 dB (Malcolm, v28e).

Uso (PASTA = a pasta de avaliação de scripts/medir/preparar.py):
    python scripts/medir/reguas.py --pasta PASTA --dublagem SAIDA.mkv.dublagem.json --rotulo v28e [--json saida.json]

Arquivos lidos em PASTA (PCM 16 kHz mono s16le): voz_original.pcm, mix_original.pcm, voz_<rotulo>.pcm, dub_<rotulo>.pcm
e, se existirem, voz_profissional.pcm e mix_profissional.pcm. As janelas são as falas do relatório da dublagem (o mesmo
trecho nos três lados: a profissional fala no mesmo tempo da original).

Réguas:
  banda     espectro da voz em 60–150, 150–300, 300–1k, 1–3k, 3–6k e 6–8k Hz (dB, normalizado em 300–3000 Hz), por
            personagem; "além do filme" = o do personagem menos o do filme todo
  cauda     nível 20/50/100/150 ms depois do fim de cada fala na voz separada e RT60 estimado (inclinação de 50 a
            150 ms), no filme e por cena
  nivel     nível da voz em cada fala (dB rms) e nível do fundo fora das falas; diferença dublada − original por fala
            (mediana, p10, p90) e por personagem
  secos     começos de fala que saem do silêncio (subida de 20 dB em 5 ms) por minuto
  sincronia início e fim da voz em cada fala (energia da voz separada) contra os do original: |Δ| mediano e fração
            a menos de 0,1 s
"""
import argparse
import json
import os
import statistics

import numpy as np

TAXA = 16000
BANDAS = [(60, 150), (150, 300), (300, 1000), (1000, 3000), (3000, 6000), (6000, 8000)]


def pcm(caminho):
    return np.fromfile(caminho, np.int16).astype(np.float64) / 32768 if os.path.exists(caminho) else None


def db(x):
    return 20 * np.log10(np.sqrt(np.mean(x ** 2)) + 1e-9) if len(x) else float("nan")


def espectro(x, trechos):
    """Espectro médio (dB por banda, normalizado em 300–3000 Hz) nos trechos."""
    n = 2048
    fr = np.fft.rfftfreq(n, 1 / TAXA)
    e = np.zeros(n // 2 + 1)
    for a, b in trechos:
        s = x[int(a * TAXA):int(b * TAXA)]
        k = len(s) // n
        if k:
            e += (np.abs(np.fft.rfft(s[:k * n].reshape(k, n) * np.hanning(n), axis=1)) ** 2).sum(0)
        elif len(s) > n // 4:
            z = np.zeros(n)
            z[:len(s)] = s * np.hanning(len(s))
            e += np.abs(np.fft.rfft(z)) ** 2
    ref = e[(fr >= 300) & (fr < 3000)].sum() + 1e-12
    return np.array([10 * np.log10(e[(fr >= lo) & (fr < hi)].sum() / ref + 1e-12) for lo, hi in BANDAS])


def quadros(x, h):
    q = x[:len(x) // h * h].reshape(-1, h)
    return 10 * np.log10((q ** 2).mean(1) + 1e-12)


def cauda(x, a=0.0, b=None):
    """Mediana do nível 20/50/100/150 ms depois dos fins de fala (contra os 60 ms antes) e RT60 estimado."""
    v = x[int(a * TAXA):int(b * TAXA) if b else None]
    d = quadros(v, 160)
    res = [[d[i + k] - d[i - 6:i].mean() for k in (2, 5, 10, 15)] for i in range(10, len(d) - 40)
           if d[i - 6:i].min() > -50 and d[i + 3:i + 25].max() < d[i - 6:i].mean() - 12 and d[i] < d[i - 1] - 3]
    if not res:
        return None
    m = np.median(res, 0)
    inclin = (m[3] - m[1]) / 0.1
    return {"cauda_db": [round(float(x), 1) for x in m], "rt60_s": round(-60 / inclin, 2) if inclin < 0 else None, "n": len(res)}


def secos(x, a=0.0, b=None):
    v = x[int(a * TAXA):int(b * TAXA) if b else None]
    d = quadros(v, 80)
    n = sum(1 for i in range(12, len(d) - 4) if d[i] > -40 and d[i - 12:i].mean() < d[i] - 20 and d[i - 1] < d[i] - 6)
    return round(n / (len(v) / TAXA / 60), 1)


def bordas(x, a, b, folga=0.4):
    """Início e fim da voz (energia acima de pico − 25 dB) na janela [a − folga, b + folga]; None sem voz."""
    i0 = max(0, int((a - folga) * TAXA))
    v = x[i0:int((b + folga) * TAXA)]
    if len(v) < 800:
        return None
    d = quadros(v, 160)
    ativo = np.where(d > max(d.max() - 25, -50))[0]
    if not len(ativo):
        return None
    return i0 / TAXA + ativo[0] * 0.01, i0 / TAXA + (ativo[-1] + 1) * 0.01


def cenas(falas, pausa=3.0):
    res = []
    for f in sorted(falas, key=lambda f: f["inicio"]):
        if res and f["inicio"] - res[-1][1] < pausa:
            res[-1][1] = max(res[-1][1], f["fim"])
        else:
            res.append([f["inicio"], f["fim"]])
    return [(a, b) for a, b in res if b - a >= 8]


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--pasta", required=True)
    p.add_argument("--dublagem", required=True)
    p.add_argument("--rotulo", required=True)
    p.add_argument("--json")
    a = p.parse_args()
    falas = json.load(open(a.dublagem, encoding="utf-8"))
    P = lambda n: os.path.join(a.pasta, n)
    lados = {"original": (pcm(P("voz_original.pcm")), pcm(P("mix_original.pcm"))),
             "profissional": (pcm(P("voz_profissional.pcm")), pcm(P("mix_profissional.pcm"))),
             a.rotulo: (pcm(P(f"voz_{a.rotulo}.pcm")), pcm(P(f"dub_{a.rotulo}.pcm")))}
    lados = {k: v for k, v in lados.items() if v[0] is not None and v[1] is not None}
    n = min(min(len(v[0]), len(v[1])) for v in lados.values())
    lados = {k: (v[0][:n], v[1][:n]) for k, v in lados.items()}
    jan = [(f["inicio"], f["fim"]) for f in falas if f["fim"] * TAXA <= n]
    personagens = {}
    for f in falas:
        personagens.setdefault(f["falante"], []).append((f["inicio"], f["fim"]))
    r = {"rotulo": a.rotulo, "lados": list(lados)}

    # banda
    filme = {k: espectro(v, jan) for k, (v, _) in lados.items()}
    r["banda_filme"] = {k: [round(float(x), 1) for x in e] for k, e in filme.items()}
    r["banda_personagem"] = {}
    for p_, tr in sorted(personagens.items()):
        if sum(b - a_ for a_, b in tr) < 5:
            continue
        r["banda_personagem"][str(p_)] = {k: [round(float(x), 1) for x in espectro(v, tr) - filme[k]] for k, (v, _) in lados.items()}

    # cauda e secos, filme e cenas
    r["cauda_filme"] = {k: cauda(v) for k, (v, _) in lados.items()}
    r["secos_por_min"] = {k: secos(v) for k, (v, _) in lados.items()}
    r["cenas"] = []
    for c0, c1 in cenas(falas):
        r["cenas"].append({"inicio": round(c0, 1), "fim": round(c1, 1),
                           **{k: {"cauda": cauda(v, c0, c1), "secos_por_min": secos(v, c0, c1)} for k, (v, _) in lados.items()}})

    # nível da voz por fala e do fundo fora das falas
    fala_mask = np.zeros(n, bool)
    for a_, b in jan:
        fala_mask[int(a_ * TAXA):int(b * TAXA)] = True
    r["nivel"] = {}
    for k, (v, m) in lados.items():
        niveis = np.array([db(v[int(a_ * TAXA):int(b * TAXA)]) for a_, b in jan])
        fundo = m - v
        q = fundo[:len(fundo) // 8000 * 8000].reshape(-1, 8000)
        mq = fala_mask[:len(fundo) // 8000 * 8000].reshape(-1, 8000).any(1)
        r["nivel"][k] = {"voz_mediana_db": round(float(np.median(niveis)), 1),
                         "fundo_fora_das_falas_db": round(float(np.median(20 * np.log10(np.sqrt((q[~mq] ** 2).mean(1)) + 1e-9))), 1),
                         "_por_fala": niveis}
    for k in lados:
        if k == "original":
            continue
        d = r["nivel"][k]["_por_fala"] - r["nivel"]["original"]["_por_fala"]
        d = d[np.isfinite(d)]
        r["nivel"][k]["menos_original_db"] = {"mediana": round(float(np.median(d)), 1), "p10": round(float(np.percentile(d, 10)), 1),
                                              "p90": round(float(np.percentile(d, 90)), 1)}
        porp = {}
        for p_, tr in personagens.items():
            idx = [i for i, w in enumerate(jan) if w in tr]
            if len(idx) >= 3:
                dd = r["nivel"][k]["_por_fala"][idx] - r["nivel"]["original"]["_por_fala"][idx]
                porp[str(p_)] = round(float(np.median(dd)) - r["nivel"][k]["menos_original_db"]["mediana"], 1)
        r["nivel"][k]["personagem_alem_do_filme_db"] = porp
    for k in lados:
        del r["nivel"][k]["_por_fala"]

    # sincronia contra a voz original
    vo = lados["original"][0]
    r["sincronia"] = {}
    for k, (v, _) in lados.items():
        if k == "original":
            continue
        di, df = [], []
        for a_, b in jan:
            bo, bd = bordas(vo, a_, b), bordas(v, a_, b)
            if bo and bd:
                di.append(abs(bd[0] - bo[0])); df.append(abs(bd[1] - bo[1]))
        r["sincronia"][k] = {"inicio_mediana_s": round(float(statistics.median(di)), 3), "inicio_a_menos_de_0_1": round(float(np.mean(np.array(di) < 0.1)), 2),
                             "fim_mediana_s": round(float(statistics.median(df)), 3), "fim_a_menos_de_0_1": round(float(np.mean(np.array(df) < 0.1)), 2),
                             "falas": len(di)}

    texto = json.dumps(r, ensure_ascii=False, indent=1)
    if a.json:
        open(a.json, "w", encoding="utf-8").write(texto)
    imprimir(r)


def imprimir(r):
    lados = r["lados"]
    print("banda do filme (60–150 | 150–300 | 300–1k | 1–3k | 3–6k | 6–8k, dB contra 300–3000 Hz)")
    for k in lados:
        print(f"  {k:13s} " + " ".join(f"{x:6.1f}" for x in r["banda_filme"][k]))
    print("banda por personagem, além do filme")
    for p_, d in r["banda_personagem"].items():
        print(f"  personagem {p_:>3s}: " + " | ".join(f"{k} " + " ".join(f"{x:+.1f}" for x in d[k]) for k in lados))
    print("cauda 20/50/100/150 ms e RT60; começos secos por minuto")
    for k in lados:
        c = r["cauda_filme"][k]
        print(f"  {k:13s} {c['cauda_db'] if c else '-'} RT60 {c['rt60_s'] if c else '-'} s | secos/min {r['secos_por_min'][k]}")
    print("nível")
    for k in lados:
        nv = r["nivel"][k]
        print(f"  {k:13s} voz {nv['voz_mediana_db']} dB, fundo fora das falas {nv['fundo_fora_das_falas_db']} dB"
              + (f", fala − original {nv['menos_original_db']}" if "menos_original_db" in nv else ""))
    print("sincronia contra a voz original")
    for k, s in r["sincronia"].items():
        print(f"  {k:13s} {s}")


if __name__ == "__main__":
    main()
