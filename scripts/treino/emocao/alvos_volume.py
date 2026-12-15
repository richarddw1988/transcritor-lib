"""Tokens do ALVO com o volume da fala em relação ao normal do personagem (v22). Antes toda fala era igualada a RMS 0,1 (preparar.py) e nenhum
adaptador via uma fala mais forte ou mais fraca que a outra. A referência continua igualada a RMS 0,1, como o OmniVoice faz na geração.

uso, na imagem do dublador (GPU): alvos_volume.py DADOS GRUPOS SAIDA [--so-medir] [título ...]
  DADOS: pasta com voz/<t>.wav e falas/<t>.json e .rotulos.json; GRUPOS: pasta grupos/ de preparar_nivel.py (<t>.json)
  SAIDA: alvos/<t>.tokens.pt (None = fala sem normal do grupo) e nivel_pt/<t>.json (dB acima do normal, já com o limite de pico)

Volume = preparar.nivel (metade mais forte dos quadros de 20 ms) da voz PT separada. Normal = mediana das falas neutras e normais do mesmo
grupo, com no mínimo 5 outras falas. O ganho para no pico de PICO_MAX e o nível gravado é o que ficou no áudio, não o que se queria.
"""
import json
import os
import sys

import numpy as np
import soundfile

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from preparar import RMS_ALVO, TAXA, nivel  # noqa: E402

PICO_MAX = 10 ** (-1 / 20)
FOLGA = 4.0  # dB: o normal do personagem fica este tanto abaixo da referência; sem isso 43% dos alvos (e quase todos os fortes) batiam no pico
FAIXA = 15.0  # dB: o que passa disso costuma ser erro de separação
MIN_NORMAL = 5


def ganhos(trechos: list, rotulos: list[dict], grupo: list) -> list:
    """Por fala: (ganho linear, nível pedido, nível com o limite de pico), ou None sem normal do grupo."""
    rms = [float(np.sqrt(np.mean(x ** 2))) if len(x) else 0.0 for x in trechos]
    bruto = [nivel(x, TAXA) if r > 0 else None for x, r in zip(trechos, rms)]
    igual = [None if b is None else b + 20 * np.log10(RMS_ALVO / r) for b, r in zip(bruto, rms)]  # volume depois de igualar a RMS 0,1
    saida = []
    for i, x in enumerate(trechos):
        normais = [k for k in range(len(trechos)) if k != i and grupo[k] is not None and grupo[k] == grupo[i] and bruto[k] is not None
                   and rotulos[k]["emocao"] == "neutral" and rotulos[k]["entrega"] == "normal"]
        if bruto[i] is None or len(normais) < MIN_NORMAL:
            saida.append(None)
            continue
        pedido = float(np.clip(bruto[i] - np.median([bruto[k] for k in normais]), -FAIXA, FAIXA))
        alvo = float(np.median([igual[k] for k in normais])) - FOLGA + pedido
        g = 10 ** ((alvo - bruto[i]) / 20)
        limitado = min(g, PICO_MAX / max(float(np.abs(x).max()), 1e-6))
        saida.append((limitado, pedido, pedido + 20 * float(np.log10(limitado / g))))
    return saida


def ler(caminho: str):
    with open(caminho, encoding="utf-8") as arq:
        return json.load(arq)


def main() -> None:
    dados, grupos, saida = sys.argv[1:4]
    so_medir = "--so-medir" in sys.argv
    titulos = [a for a in sys.argv[4:] if not a.startswith("--")] or sorted(f[:-5] for f in os.listdir(grupos) if f.endswith(".json"))
    for p in ("alvos", "nivel_pt"):
        os.makedirs(os.path.join(saida, p), exist_ok=True)
    if not so_medir:
        import torch
        from huggingface_hub import snapshot_download
        from transformers import AutoFeatureExtractor, HiggsAudioV2TokenizerModel

        torch.cuda.set_per_process_memory_fraction(11 / 12)
        caminho = os.path.join(snapshot_download("k2-fsa/OmniVoice"), "audio_tokenizer")
        extrator = AutoFeatureExtractor.from_pretrained(caminho)
        tokenizador = HiggsAudioV2TokenizerModel.from_pretrained(caminho, device_map="cuda:0").eval()
        hop = tokenizador.config.hop_length
    todos, perdidos = [], []
    for t in titulos:
        falas, rotulos, grupo = ler(f"{dados}/falas/{t}.json"), ler(f"{dados}/falas/{t}.rotulos.json"), ler(f"{grupos}/{t}.json")
        voz, taxa = soundfile.read(f"{dados}/voz/{t}.wav", dtype="float32")
        assert taxa == TAXA and len(falas) == len(rotulos) == len(grupo)
        trechos = [voz[int(f["inicio"] * TAXA):int(f["fim"] * TAXA)] for f in falas]
        g = ganhos(trechos, rotulos, grupo)
        with open(f"{saida}/nivel_pt/{t}.json", "w") as arq:
            json.dump([None if x is None else round(x[2], 2) for x in g], arq)
        ok = [x for x in g if x]
        todos += [x[2] for x in ok]
        perdidos += [x[1] - x[2] for x in ok]
        if not so_medir:
            tokens = []
            with torch.no_grad():
                for x, gi in zip(trechos, g):
                    if gi is None:
                        tokens.append(None)
                        continue
                    x = (x * gi[0])[: len(x) - len(x) % hop]
                    entrada = extrator(raw_audio=x, sampling_rate=TAXA, return_tensors="pt").to("cuda")
                    tokens.append(tokenizador.encode(entrada["input_values"]).audio_codes.squeeze(0).to(torch.int16).cpu())
            errados = sum(abs(x.shape[1] - f["tokens"]) > 1 for x, f in zip(tokens, falas) if x is not None)
            assert not errados, f"{t}: {errados} falas com outro número de tokens"
            torch.save(tokens, f"{saida}/alvos/{t}.tokens.pt")
        print(f"{t}: {len(ok)} de {len(falas)} falas com normal do personagem; desvio {np.std([x[2] for x in ok]):.1f} dB", flush=True)
    p = np.percentile(todos, [5, 25, 50, 75, 95]).round(1).tolist()
    lim = np.array(perdidos)
    print(f"total {len(todos)}: desvio {np.std(todos):.2f} dB, p5 a p95 {p}; limitadas pelo pico {np.mean(lim > 0.1):.0%}, "
          f"perda mediana delas {np.median(lim[lim > 0.1]) if (lim > 0.1).any() else 0:.1f} dB; mais de 3 dB {np.mean(lim > 3):.1%}", flush=True)


if __name__ == "__main__":
    main()
