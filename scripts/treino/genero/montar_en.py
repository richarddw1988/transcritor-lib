"""2ª página de marcação (2026-12-04): falas da voz ORIGINAL em inglês separada (dados/treinos/deteccao/risada/voz, 16 kHz),
150-350 Hz, para menino/menina/homem/mulher/não sei. Malcolm E01-E04 pelas frases da transcrição EN (E01 é a mídia de
teste da dublagem: marcado "teste"), Derry pela legenda SDH, HIMYM T1 só a abertura (os filhos do Ted no sofá).
Sorteio estratificado pelo tom, com o dobro de peso acima de 220 Hz (onde estão os meninos)."""
import json, os, re, random, subprocess, wave
import numpy as np

R = "F:/Projeto/transcritor-lib/dados/treinos/deteccao/risada"
S = "F:/Projeto/transcritor-lib/dados/testes/marcar-genero/en"
os.makedirs(S + "/audio", exist_ok=True)
random.seed(4)


def tom(x, sr=8000):  # igual a preparar.py / Entonacao.Tom: semitons acima de 1 Hz
    quadro, salto = int(0.04 * sr), int(0.01 * sr)
    menor, maior = int(sr / 450), int(sr / 70)
    tons = []
    for i in range(0, len(x) - quadro + 1, salto):
        q = x[i:i + quadro] - x[i:i + quadro].mean()
        ac0 = float(q @ q)
        if ac0 / quadro < 1e-5:
            continue
        lags = np.arange(menor, min(maior, quadro))
        ac = np.array([q[: quadro - l] @ q[l:] for l in lags])
        k = int(np.argmax(ac))
        if lags[k] > 0 and ac[k] / ac0 > 0.5:
            tons.append(12 * np.log2(sr / lags[k]))
    if len(tons) < 10:
        return None
    return float(sorted(tons)[len(tons) // 2])


def srt(p, ate=None):
    blocos = open(p, encoding="utf-8-sig", errors="replace").read().replace("\r", "").split("\n\n")
    for b in blocos:
        l = b.strip().split("\n")
        if len(l) < 3 or "-->" not in l[1]:
            continue
        a, c = [sum(float(x) * m for x, m in zip(t.replace(",", ".").split(":"), (3600, 60, 1))) for t in l[1].split(" --> ")]
        texto = " ".join(l[2:])
        if ate and a > ate:
            break
        if texto.lstrip().startswith("-") or "♪" in texto:
            continue
        texto = re.sub(r"\([^)]*\)|\[[^]]*\]|^[A-Z][A-Z .']+:", "", texto).strip()
        if len(texto) >= 4:
            yield a, c, texto


def fontes():
    for e in ("e01", "e02", "e03", "e04"):
        d = json.load(open(f"{R}/transcricoes/malcolm_{e}.json", encoding="utf-8"))
        yield f"malcolm_{e}", 22, [(f["inicio"], f["fim"], f["texto"]) for f in d["frases"]]
    yield "derry_e00", 18, list(srt(f"{R}/sdh/derry_e00.srt"))
    himym = []
    for e in range(1, 23):
        himym += [(f"himym_s01e{e:02d}",) + x for x in srt(f"{R}/sdh/himym_s01e{e:02d}.srt", ate=60)]
    yield "himym_s01", 14, himym


def ler(nome):
    w = wave.open(f"{R}/voz/{nome}.wav")
    x = np.frombuffer(w.readframes(w.getnframes()), dtype=np.int16).astype(np.float32) / 32768
    return x, w.getframerate()


itens, cache = [], {}
for grupo, cota, frases in fontes():
    cand = []
    for f in frases:
        nome, (a, c, texto) = (f[0], f[1:]) if len(f) == 4 else (grupo, f)
        if not 0.8 <= c - a <= 6:
            continue
        if nome not in cache:
            cache = {nome: ler(nome)}
        x, sr = cache[nome]
        tr = x[int(a * sr):int(c * sr)]
        t = tom(tr[: len(tr) // 2 * 2].reshape(-1, 2).mean(1)) if sr == 16000 else None
        if t is None:
            continue
        hz = 2 ** (t / 12)
        if 150 <= hz <= 350:
            cand.append((nome, a, c, texto, hz))
    altos = [x for x in cand if x[4] >= 220]
    baixos = [x for x in cand if x[4] < 220]
    na = min(len(altos), round(cota * 2 / 3))
    esc = random.sample(altos, na) + random.sample(baixos, min(len(baixos), cota - na))
    print(grupo, "candidatas", len(cand), "(", len(altos), "≥220 Hz )", "escolhidas", len(esc), flush=True)
    for nome, a, c, texto, hz in sorted(esc, key=lambda y: (y[0], y[1])):
        x, sr = ler(nome) if nome not in cache else cache[nome]
        ini, fim = max(0.0, a - 0.15), c + 0.15
        id_ = f"{nome}_{int(a * 100):06d}"
        tmp = f"{S}/audio/{id_}.wav"
        with wave.open(tmp, "wb") as o:
            o.setnchannels(1); o.setsampwidth(2); o.setframerate(sr)
            o.writeframes((x[int(ini * sr):int(fim * sr)] * 32767).astype(np.int16).tobytes())
        subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", tmp, "-af", "loudnorm=I=-20", "-c:a", "aac", "-b:a", "96k",
                        f"{S}/audio/{id_}.m4a"], check=True)
        os.remove(tmp)
        itens.append({"id": id_, "titulo": nome, "inicio": round(a, 2), "fim": round(c, 2), "texto": texto,
                      "hz": round(hz), "teste": nome == "malcolm_e01", "audio": f"audio/{id_}.m4a"})

random.shuffle(itens)  # títulos misturados: não marcar por hábito
json.dump(itens, open(f"{S}/falas.json", "w", encoding="utf-8"), ensure_ascii=False, indent=1)
html = open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "modelo.html"), encoding="utf-8").read()
html = html.replace("/*FALAS*/[]", json.dumps(itens, ensure_ascii=False)).replace('"marcar-genero-v1"', '"marcar-genero-en-v1"')
html = html.replace('pagina: "marcar-genero"', 'pagina: "marcar-genero-en"').replace("Quem está falando?", "Quem está falando? (inglês)")
open(f"{S}/index.html", "w", encoding="utf-8").write(html)
print("total", len(itens))
