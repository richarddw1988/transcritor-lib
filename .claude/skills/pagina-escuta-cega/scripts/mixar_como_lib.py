"""Aplica às vozes de uma página de escuta o que a lib faz na mixagem (Dublador.cs): ganho pela intensidade do ator
(VozGerada.GanhoIntensidade, variação 9 dB, proporção 0,4), volume geral da voz igual ao do original
(GanhoVolumeVoz, acima 0) e a sala (Sala.Resposta: 0,35 s, -16 dB, corte 4 kHz, sem reflexões; afir sem normalizar).
Só CPU.

  .venv-medidas/Scripts/python -X utf8 mixar_como_lib.py <roteiro da página.json> <pasta de saída>
Grava <saída>/<versão>/<trecho>.wav e niveis.json; aponte as "pasta" do roteiro para lá e monte a página com o mesmo
juiz (as palavras não mudam). Nível medido como VozGerada.Nivel; o original é a 1ª "fixas" recortada em cada trecho."""
import json, os, sys, wave
import numpy as np

def ler(c):
    with wave.open(c) as w:
        return np.frombuffer(w.readframes(w.getnframes()), np.int16).astype(np.float64), w.getframerate()

def escrever(c, x, sr):
    os.makedirs(os.path.dirname(c), exist_ok=True)
    with wave.open(c, "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(sr)
        w.writeframes(np.clip(np.round(x), -32768, 32767).astype(np.int16).tobytes())

def nivel(x, sr):  # VozGerada.Nivel: média de energia da metade mais forte dos quadros de 20 ms
    h = max(1, int(0.02 * sr)); q = len(x) // h
    e = np.sort((x[:q * h].reshape(q, h) ** 2).mean(1))[::-1][:max(1, q // 2)]
    return 10 * np.log10(e.mean() / 32768 ** 2 + 1e-12)

def ganho(x, db):  # VozGerada.Ganho: pico até -1 dBFS
    if abs(db) < 0.1: return x
    return x * min(10 ** (db / 20), 0.89 * 32767 / max(1, np.abs(x).max()))

def sala(sr, rev=0.35, niv=-16, corte=4000):
    n = int(0.6 * sr); rng = np.random.default_rng(1)
    c = np.zeros(n); i = np.arange(int(0.005 * sr), n)
    c[i] = rng.standard_normal(len(i)) * np.exp(-6.9078 * i / sr / rev)
    a = 1 - np.exp(-2 * np.pi * corte / sr); f = 0.0
    for k in range(n):
        f += a * (c[k] - f); c[k] = f
    c *= 10 ** (niv / 20) / np.sqrt((c ** 2).sum())
    c[0] = 1.0
    return np.round(c * 32767) / 32767  # como o WAV de 16 bits que vai para o afir

def mixar(x, sr, ganho_db):
    """A voz como a lib a põe na trilha: ganho (pico até -1 dBFS) e a sala. x em escala int16."""
    y = ganho(x, ganho_db)
    s_ = sala(sr); n_ = len(y) + len(s_) - 1
    return np.fft.irfft(np.fft.rfft(y, n_) * np.fft.rfft(s_, n_), n_)[:len(y) + int(0.6 * sr)]


if __name__ == "__main__":
    pag = json.load(open(sys.argv[1], encoding="utf-8"))
    SAIDA = sys.argv[2]
    orig, sro = ler(pag["fixas"][0]["arquivo"])
    trechos = pag["trechos"]
    nori = {t["id"]: nivel(orig[int(t["inicio"] * sro):int(t["fim"] * sro)], sro) for t in trechos}
    med_o = float(np.median(list(nori.values())))
    rel = {"original": nori}
    for v in pag["versoes"]:
        vozes = {t["id"]: ler(os.path.join(v["pasta"], t["id"] + ".wav")) for t in trechos}
        ndub = {k: nivel(x, sr) for k, (x, sr) in vozes.items()}
        med_d = float(np.median(list(ndub.values())))
        geral = med_o - med_d  # GanhoVolumeVoz: a trilha dublada no nível da voz original
        rel[v["nome"]] = {}
        for k, (x, sr) in vozes.items():
            g = min(15, med_d + np.clip(0.4 * (nori[k] - med_o), -9, 9) - ndub[k]) + geral
            y = mixar(x, sr, g)
            escrever(os.path.join(SAIDA, v["nome"], k + ".wav"), y, sr)
            rel[v["nome"]][k] = {"nivel_bruto": round(ndub[k], 1), "ganho_db": round(float(g), 1),
                                 "nivel_final": round(nivel(y, sr), 1), "pico": int(np.abs(y).max())}
    json.dump(rel, open(os.path.join(SAIDA, "niveis.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    print(json.dumps(rel, ensure_ascii=False, indent=1))
