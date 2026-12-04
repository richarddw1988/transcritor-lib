"""Contorno de tom e medidas do fim da frase, iguais às da lib (Transcritor.Dublagem.Entonacao / PerguntaPeloTom).

Tom por autocorrelação a 8 kHz (média de amostras), quadros de 40 ms a cada 10 ms, 70 a 450 Hz, vozeado com
autocorrelação normalizada > 0,5; em semitons acima de 1 Hz. Mudar aqui exige mudar no C# (e o contrário).
"""
import numpy as np

TAXA = 8000
QUADRO = 0.04
SALTO = 0.01
MINIMO_VOZEADOS = 10
FIM_FRACAO = 0.3
FIM_MINIMO = 5
ULTIMOS = 5
JANELA_ANTES = (0.6, 0.3)


def contorno(x, taxa):
    """(tempos, semitons) dos quadros vozeados de x (float, -1..1), tempos em segundos desde o começo de x."""
    passo = max(1, round(taxa / TAXA))
    n = len(x) // passo
    y = x[:n * passo].reshape(n, passo).mean(1)
    sr = taxa / passo
    q, s = int(QUADRO * sr), int(SALTO * sr)
    menor, maior = int(sr / 450), int(sr / 70)
    tempos, tons = [], []
    for i in range(0, len(y) - q + 1, s):
        f = y[i:i + q]
        f = f - f.mean()
        ac0 = float(np.dot(f, f))
        if ac0 / q < 1e-5:
            continue
        acs = np.array([np.dot(f[:q - l], f[l:]) for l in range(menor, min(maior, q))])
        k = int(np.argmax(acs))
        lag = menor + k
        if lag > 0 and acs[k] / ac0 > 0.5:
            tempos.append(i / sr)
            tons.append(12 * np.log2(sr / lag))
    return np.array(tempos), np.array(tons)


FORMA_SEGUNDOS = 0.8
FORMA_PARTES = 8


def forma(tempos, tons):
    """Tom dos últimos FORMA_SEGUNDOS de voz em FORMA_PARTES partes iguais (mediana de cada uma, menos a mediana da
    frase; parte sem quadro vozeado repete a anterior); nulo sem quadros suficientes."""
    if len(tons) < MINIMO_VOZEADOS:
        return None
    mediana = float(np.median(tons))
    fim = tempos[-1] + SALTO
    saida, ultimo = [], 0.0
    for k in range(FORMA_PARTES):
        a = fim - FORMA_SEGUNDOS + k * FORMA_SEGUNDOS / FORMA_PARTES
        sel = tons[(tempos >= a) & (tempos < a + FORMA_SEGUNDOS / FORMA_PARTES)]
        ultimo = float(np.median(sel)) - mediana if len(sel) else ultimo
        saida.append(ultimo)
    return saida


def medidas(tempos, tons):
    """Medidas do fim da frase (semitons); nulo com menos de MINIMO_VOZEADOS quadros vozeados.
    fim: mediana do último 30% dos quadros vozeados (pelo menos 5) menos a mediana da frase;
    subida: mediana dos 5 últimos menos a dos quadros de 0,6 a 0,3 s antes do último (os 5 primeiros, sem eles);
    maximo_fim: o maior dos últimos 30% menos a mediana."""
    if len(tons) < MINIMO_VOZEADOS:
        return None
    mediana = float(np.median(tons))
    k = max(FIM_MINIMO, int(round(FIM_FRACAO * len(tons))))
    fim = tons[-k:]
    ultimo = tempos[-1]
    antes = tons[(tempos >= ultimo - JANELA_ANTES[0]) & (tempos <= ultimo - JANELA_ANTES[1])]
    if len(antes) == 0:
        antes = tons[:ULTIMOS]
    return {"fim": float(np.median(fim)) - mediana, "subida": float(np.median(tons[-ULTIMOS:])) - float(np.median(antes)),
            "maximo_fim": float(np.max(fim)) - mediana}
