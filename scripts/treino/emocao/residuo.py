"""Resíduo por fala: quanto do canal central sobra fora da voz separada (música, efeitos, multidão), para deixar fora
do treino as falas em que o Demucs não limpou bem.

Para cada fala de falas/<título>.json, no trecho da fala (inicio_fala → fim_fala): o canal central (central/<título>.wav,
44,1 kHz) é levado a 24 kHz com a mesma conta do preparar.py e subtraído da voz separada (voz/<título>.wav); o resíduo é
10·log10(energia(central − voz) / energia(voz)), em dB. Grava falas/<título>.residuo.json (lista na ordem das falas,
None nas sem voz) e imprime a distribuição. Só CPU; roda na imagem do separador:

  docker run --rm -v DADOS:/dados -v ${PWD}\\scripts\\treino\\emocao:/s --entrypoint python \\
    transcritor/separador:demucs-4.0.1 /s/residuo.py /dados

Um segundo argumento opcional é outra pasta onde procurar central/ e voz/ (só leitura; ex.: títulos antigos preparados
em outro lugar). `treinar.py --residuo-max DB` deixa de fora as falas com resíduo acima de DB.
"""
import glob
import json
import os
import sys

import numpy as np
import soundfile
import torch
import torchaudio.functional as F

TAXA = 24000


def main() -> None:
    pasta = sys.argv[1]
    audios = sys.argv[2:] + [pasta]
    todos = []
    for caminho in sorted(glob.glob(os.path.join(pasta, "falas", "*.json"))):
        nome = os.path.basename(caminho)[:-len(".json")]
        if "." in nome:
            continue
        saida = os.path.join(pasta, "falas", f"{nome}.residuo.json")
        if os.path.exists(saida):
            todos += [r for r in json.load(open(saida, encoding="utf-8")) if r is not None]
            continue
        base = next((a for a in audios if os.path.exists(os.path.join(a, "voz", f"{nome}.wav"))), pasta)
        central_arq, voz_arq = os.path.join(base, "central", f"{nome}.wav"), os.path.join(base, "voz", f"{nome}.wav")
        if not (os.path.exists(central_arq) and os.path.exists(voz_arq)):
            print(nome, "sem central ou voz: pulado", flush=True)
            continue
        falas = json.load(open(caminho, encoding="utf-8"))
        voz, _ = soundfile.read(voz_arq, dtype="float32")
        info = soundfile.info(central_arq)
        res = []
        for f in falas:
            a, b = f["inicio_fala"], f["fim_fala"]
            c, _ = soundfile.read(central_arq, start=int(a * info.samplerate), stop=int(b * info.samplerate),
                                  dtype="float32", always_2d=True)
            c = F.resample(torch.from_numpy(c.mean(axis=1)), info.samplerate, TAXA).numpy()
            v = voz[int(a * TAXA):int(a * TAXA) + len(c)]
            n = min(len(c), len(v))
            ev = float((v[:n] ** 2).sum())
            if n < TAXA // 4 or ev <= 1e-6:
                res.append(None)
                continue
            res.append(round(10 * np.log10(float(((c[:n] - v[:n]) ** 2).sum()) / ev + 1e-12), 2))
        json.dump(res, open(saida, "w", encoding="utf-8"))
        validos = [r for r in res if r is not None]
        todos += validos
        print(f"{nome}: {len(validos)} falas, resíduo mediano {np.median(validos):.1f} dB", flush=True)
    t = np.array(todos)
    print(f"total {len(t)} falas; resíduo (dB) p10 {np.percentile(t, 10):.1f}, mediana {np.median(t):.1f}, "
          f"p90 {np.percentile(t, 90):.1f}", flush=True)
    for limite in (-20, -15, -10, -6, -3, 0):
        print(f"  acima de {limite} dB: {(t > limite).sum()} ({(t > limite).mean():.1%})", flush=True)


if __name__ == "__main__":
    main()
