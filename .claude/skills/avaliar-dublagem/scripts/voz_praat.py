"""Qualidade da voz pelo Praat (praat-parselmouth): sopro, aspereza e voz apertada, sem confundir com volume.

Mede num trecho de voz (de preferência a voz separada, sem fundo):
  hnr_db     harmônicos sobre ruído (Harmonicity cc, mediana dos quadros vozeados). Baixo = soprado/áspero (risada com
             ar, sussurro, grito rasgado); alto = voz limpa e cheia. Fala normal ~10-20 dB.
  jitter     variação do período de um ciclo para o outro (local, %); sobe na voz tremida, no choro e no grito.
  shimmer    variação da amplitude de um ciclo para o outro (local, %); sobe na voz soprada e áspera.
  vozeado    fração do trecho com tom (0-1); a risada soprada do ator fica perto de 0,2-0,3.
  tom_hz     tom mediano (Hz) dos quadros vozeados.
Jitter e shimmer saem nulos com menos de 0,1 s de voz (não dá para medir).

Ambiente: .venv-medidas na raiz do repositório (python -m venv --system-site-packages .venv-medidas e
pip install praat-parselmouth). Uso:
  .venv-medidas\\Scripts\\python voz_praat.py arquivo.wav [inicio fim]
"""
import json
import sys
import wave

import numpy as np
import parselmouth
from parselmouth.praat import call


def ler(caminho: str, inicio: float | None = None, fim: float | None = None) -> tuple[np.ndarray, int]:
    with wave.open(caminho) as w:
        sr, canais = w.getframerate(), w.getnchannels()
        n = w.getnframes()
        if inicio is not None:
            w.setpos(int(inicio * sr))
            n = int((fim - inicio) * sr) if fim is not None else n - int(inicio * sr)
        x = np.frombuffer(w.readframes(n), dtype=np.int16).astype(np.float64) / 32768
    return x.reshape(-1, canais).mean(axis=1), sr


def medidas(x: np.ndarray, sr: int, tom_min: float = 75, tom_max: float = 600) -> dict:
    som = parselmouth.Sound(x, sampling_frequency=sr)
    pitch = som.to_pitch(time_step=0.01, pitch_floor=tom_min, pitch_ceiling=tom_max)
    f0 = pitch.selected_array["frequency"]
    vozeado = float(np.mean(f0 > 0)) if len(f0) else 0.0
    harm = som.to_harmonicity_cc(time_step=0.01, minimum_pitch=tom_min)
    h = harm.values[0]
    h = h[h > -100]  # -200 = quadro sem voz
    saida = {"duracao": round(len(x) / sr, 3), "vozeado": round(vozeado, 3),
             "tom_hz": round(float(np.median(f0[f0 > 0])), 1) if np.any(f0 > 0) else None,
             "hnr_db": round(float(np.median(h)), 2) if len(h) else None, "jitter": None, "shimmer": None}
    if np.sum(f0 > 0) * 0.01 >= 0.1:
        pontos = call(som, "To PointProcess (periodic, cc)", tom_min, tom_max)
        jit = call(pontos, "Get jitter (local)", 0, 0, 0.0001, 0.02, 1.3)
        shi = call([som, pontos], "Get shimmer (local)", 0, 0, 0.0001, 0.02, 1.3, 1.6)
        saida["jitter"] = round(jit * 100, 3) if np.isfinite(jit) else None
        saida["shimmer"] = round(shi * 100, 3) if np.isfinite(shi) else None
    return saida


if __name__ == "__main__":
    ini = float(sys.argv[2]) if len(sys.argv) > 3 else None
    fim = float(sys.argv[3]) if len(sys.argv) > 3 else None
    x, sr = ler(sys.argv[1], ini, fim)
    print(json.dumps(medidas(x, sr), ensure_ascii=False))
