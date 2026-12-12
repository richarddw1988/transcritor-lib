"""Reforço de volume do adaptador v16: a mesma fala com uma palavra mais forte, e a curva dizendo onde.

O v15 deixou de ir ao contrário do ator no volume (r −0,25 → −0,01), mas ainda não o segue: nos dados reais o volume da
palavra anda junto com o texto e o tom, e o modelo acerta o alvo sem olhar a coluna de volume da curva. Aqui o volume
vira causa: em cada alvo dos pares do treino, um trecho com voz do tamanho de uma palavra (200–440 ms, longe das
pontas) sobe GANHO dB (rampas de 80 ms), a fala é normalizada como no preparar.py (RMS 0,1) e vira tokens de novo; o
trecho vai junto para o treinar.py (--volume), que soma o ganho na curva do alvo só ali e pesa a perda desses quadros.

Entrada: a lista de alvos (treinar.py --so-pares --salvar-pares alvos.json), as falas de v8 (falas/<título>.json com
inicio/fim no voz/<título>.wav, 24 kHz) e as curvas do v13 (onde há voz em cada quadro de 40 ms).
Saída em <saída>/<título>.volume.pt: {índice da fala: tokens int16 [8, T]} e <título>.volume.json: {índice: {"ini",
"fim" (quadros), "ganho" (dB)}}. Roda na imagem do dublador, com a GPU livre:

  docker run --rm --gpus all -v transcritor-dublador-hf:/root/.cache/huggingface -v F:/.../dados/treinos/omnivoice:/t \\
    -v F:/.../scripts/treino/emocao:/s:ro --entrypoint python transcritor/dublador:omnivoice-0.2.4 \\
    /s/reforco_volume.py /t/v16/alvos.json /t/v8 /t/v13/curvas /t/v16/volume
"""
import json
import os
import sys

import numpy as np
import soundfile
import torch

TAXA, QPS = 24000, 25
Q = TAXA // QPS  # amostras por quadro (40 ms)
RMS_ALVO = 0.1  # como preparar.py
GANHO = (5.0, 8.0)  # dB, sorteado por fala
LARGURA = (5, 11)  # quadros do trecho (200–440 ms: uma palavra)
RAMPA = 2  # quadros de subida e descida (80 ms)
MARGEM = 0.12  # fração da fala nas pontas onde o trecho não começa


def escolher(db, rng):
    """(ini, fim) em quadros de um trecho com voz do tamanho de uma palavra, longe das pontas; None se não houver."""
    n = len(db)
    voz = np.array([d is not None and d > -12 for d in db])
    a, b = int(n * MARGEM), int(n * (1 - MARGEM))
    centros = [c for c in range(a, b) if voz[c]]
    if len(centros) < 3:
        return None
    for _ in range(20):
        c = int(rng.choice(centros))
        w = int(rng.integers(LARGURA[0], LARGURA[1] + 1))
        ini, fim = max(a, c - w // 2), min(b, c - w // 2 + w)
        if fim - ini >= LARGURA[0] and voz[ini:fim].mean() >= 0.6:
            return ini, fim
    return None


def subir(x, ini, fim, ganho):
    """x com o trecho [ini, fim) quadros ganho dB acima, rampas de RAMPA quadros dentro do trecho."""
    g = np.ones(len(x))
    alto = 10 ** (ganho / 20)
    a, b = ini * Q, min(len(x), fim * Q)
    r = min(RAMPA * Q, (b - a) // 2)
    g[a:b] = alto
    meia = 0.5 - 0.5 * np.cos(np.linspace(0, np.pi, r))
    g[a:a + r] = 1 + (alto - 1) * meia
    g[b - r:b] = 1 + (alto - 1) * meia[::-1]
    return x * g


def main() -> None:
    alvos_json, v8, curvas, saida = sys.argv[1:5]
    os.makedirs(saida, exist_ok=True)
    alvos: dict[str, set] = {}
    for t, i in json.load(open(alvos_json, encoding="utf-8")):
        if isinstance(i, int):  # sons (risadas) ficam de fora
            alvos.setdefault(t, set()).add(i)
    torch.cuda.set_per_process_memory_fraction(11 / 12)
    from huggingface_hub import snapshot_download
    from transformers import AutoFeatureExtractor, HiggsAudioV2TokenizerModel

    caminho = os.path.join(snapshot_download("k2-fsa/OmniVoice"), "audio_tokenizer")
    extrator = AutoFeatureExtractor.from_pretrained(caminho)
    tok = HiggsAudioV2TokenizerModel.from_pretrained(caminho, device_map="cuda:0").eval()
    hop = tok.config.hop_length
    rng = np.random.default_rng(16)
    raiz = os.path.dirname(v8.rstrip("/"))
    total = 0
    for t in sorted(alvos):
        if os.path.exists(f"{saida}/{t}.volume.json"):
            continue
        falas = json.load(open(f"{v8}/falas/{t}.json", encoding="utf-8"))
        cv = json.load(open(f"{curvas}/{t}.curva.json", encoding="utf-8"))
        voz = next(p for p in (f"{raiz}/{d}/voz/{t}.wav" for d in ("base-v1-v4", "v7", "v8")) if os.path.exists(p))
        x, sr = soundfile.read(voz, dtype="float32")
        assert sr == TAXA
        tokens_orig = torch.load(f"{v8}/falas/{t}.tokens.pt")
        meta, toks = {}, {}
        with torch.no_grad():
            for i in sorted(alvos[t]):
                if not cv[i]:
                    continue
                f = falas[i]
                trecho = x[int(f["inicio"] * TAXA):int(f["fim"] * TAXA)].astype(np.float64)
                n = tokens_orig[i].shape[1]
                db = cv[i]["db"]
                span = escolher(db, rng)
                if span is None:
                    continue
                # quadros da curva -> quadros dos tokens (podem diferir em 1)
                ini, fim = round(span[0] * n / len(db)), round(span[1] * n / len(db))
                ganho = float(rng.uniform(*GANHO))
                y = subir(trecho, ini, fim, ganho)
                rms = float(np.sqrt(np.mean(y ** 2)))
                y = np.clip(y * (RMS_ALVO / rms), -1, 1).astype(np.float32)
                y = y[: len(y) - len(y) % hop]
                entrada = extrator(raw_audio=y, sampling_rate=TAXA, return_tensors="pt").to("cuda")
                c = tok.encode(entrada["input_values"]).audio_codes.squeeze(0).to(torch.int16).cpu()
                if c.shape[1] != n:  # o par usa o tamanho do original
                    continue
                toks[i] = c
                meta[i] = {"ini": ini, "fim": fim, "ganho": round(ganho, 2), "ini_curva": span[0], "fim_curva": span[1]}
        torch.save(toks, f"{saida}/{t}.volume.pt")
        json.dump(meta, open(f"{saida}/{t}.volume.json", "w", encoding="utf-8"))
        total += len(meta)
        print(f"{t}: {len(meta)} de {len(alvos[t])} alvos", flush=True)
    print(f"fim reforço de volume: {total} alvos; pico de VRAM {torch.cuda.max_memory_allocated() / 2**30:.2f} GB", flush=True)


if __name__ == "__main__":
    main()
