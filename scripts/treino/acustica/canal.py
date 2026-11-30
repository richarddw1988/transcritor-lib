"""Canal sintético (sala, aparelho, equalização) aplicado a uma voz seca, com os parâmetros que o estimador aprende.

Parâmetros (o alvo do estimador; são do canal, não de quem fala):
  ganho_*      ganho do canal (dB) nas bandas 60–150, 150–300, 1–3k, 3–6k e 6–10k Hz, relativo a 300–1000 Hz
               (a banda de referência fica em 0; equivale a normalizar em 300–3000 a menos de um deslocamento)
  corte_baixo  corte de graves do aparelho (Hz; 40 = sem corte), telefone/computador
  corte_alto   corte de agudos do aparelho (Hz; 12000 = sem corte)
  rt60         tempo de reverberação (s; 0 = seca)
  nivel_cauda  energia da reverberação em relação ao som direto (dB; −40 = sem sala)
"""
import numpy as np
from scipy.signal import butter, fftconvolve, sosfilt

TAXA = 24000
CENTROS = [95, 212, 548, 1732, 4243, 7746]  # médias geométricas das bandas; 548 Hz = referência (0 dB)
NOMES = ["ganho_60_150", "ganho_150_300", "ganho_1k_3k", "ganho_3k_6k", "ganho_6k_10k", "corte_baixo", "corte_alto", "rt60", "nivel_cauda"]
SEM_CORTE_BAIXO, SEM_CORTE_ALTO, SEM_SALA = 40.0, 12000.0, -40.0


def equalizar(x, ganhos):
    """Curva suave (interpolada em log-frequência entre os centros) aplicada em fase zero."""
    g = [ganhos[0], ganhos[1], 0.0, ganhos[2], ganhos[3], ganhos[4]]
    n = 1 << int(np.ceil(np.log2(len(x) + 1)))
    f = np.fft.rfftfreq(n, 1 / TAXA)
    lf = np.log(np.maximum(f, 20))
    curva = np.interp(lf, np.log(CENTROS), g, left=g[0], right=g[-1])
    return np.fft.irfft(np.fft.rfft(x, n) * 10 ** (curva / 20), n)[:len(x)]


def sala(rt60, nivel, corte, reflexoes, rng):
    n = int(min(1.5, rt60 * 1.2 + 0.1) * TAXA)
    t = np.arange(n) / TAXA
    cauda = rng.standard_normal(n) * np.exp(-6.9078 * t / rt60)
    cauda[: int(0.003 * TAXA)] = 0
    cauda = sosfilt(butter(1, corte, "low", fs=TAXA, output="sos"), cauda)
    cauda *= 10 ** (nivel / 20) / np.sqrt((cauda ** 2).sum() + 1e-12)
    for ms, db in reflexoes:
        cauda[int(ms * TAXA / 1000)] += 10 ** (db / 20)
    cauda[0] = 1.0
    return cauda


def aplicar(x, rng):
    """Sorteia um canal, aplica em x (24 kHz, seca) e devolve (sinal, parâmetros na ordem de NOMES)."""
    ganhos = [float(rng.uniform(-12, 12)) if rng.random() < 0.8 else 0.0 for _ in range(5)]
    y = equalizar(x, ganhos)
    corte_b, corte_a = SEM_CORTE_BAIXO, SEM_CORTE_ALTO
    r = rng.random()
    if r < 0.1:  # telefone
        corte_b, corte_a = float(rng.uniform(250, 400)), float(rng.uniform(3000, 3800))
    else:
        if rng.random() < 0.25:  # alto-falante pequeno, notebook
            corte_b = float(np.exp(rng.uniform(np.log(120), np.log(500))))
        if rng.random() < 0.25:
            corte_a = float(np.exp(rng.uniform(np.log(2800), np.log(9000))))
    if corte_b > SEM_CORTE_BAIXO:
        y = sosfilt(butter(2, corte_b, "high", fs=TAXA, output="sos"), y)
    if corte_a < SEM_CORTE_ALTO:
        y = sosfilt(butter(4, corte_a, "low", fs=TAXA, output="sos"), y)
    rt60, nivel = 0.0, SEM_SALA
    if rng.random() < 0.75:
        rt60 = float(rng.uniform(0.15, 1.2))
        nivel = float(rng.uniform(-25, -3))
        refl = [(float(rng.uniform(3, 40)), float(rng.uniform(-18, -6))) for _ in range(int(rng.integers(0, 6)))]
        y = fftconvolve(y, sala(rt60, nivel, float(rng.uniform(2000, 8000)), refl, rng))[:len(y) + int(0.3 * TAXA)]
    if rng.random() < 0.15:  # codec ou banda estreita de transmissão (incômodo, não é alvo)
        if rng.random() < 0.5:
            mu = 255
            q = np.sign(y) * np.log1p(mu * np.minimum(np.abs(y) / (np.abs(y).max() + 1e-9), 1)) / np.log1p(mu)
            q = np.round(q * 127) / 127
            y = np.sign(q) * np.expm1(np.abs(q) * np.log1p(mu)) / mu * (np.abs(y).max() + 1e-9)
        else:
            y = np.repeat(y[::2], 2)[:len(y)]
    if rng.random() < 0.5:
        snr = rng.uniform(25, 50)
        y = y + rng.standard_normal(len(y)) * np.sqrt((y ** 2).mean() / 10 ** (snr / 10))
    y = y * 10 ** (rng.uniform(-20, 6) / 20) / (np.sqrt((y ** 2).mean()) * 10 + 1e-9)
    return y.astype(np.float32), np.array(ganhos + [corte_b, corte_a, rt60, nivel], np.float32)
