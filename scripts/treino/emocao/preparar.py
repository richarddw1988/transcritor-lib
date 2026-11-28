"""Falas da dublagem brasileira para o treino de emoção do OmniVoice: voz separada, recorte por frase e medidas.

Roda na imagem do dublador (OmniVoice, Demucs e speechbrain já instalados), com a GPU livre:

  docker run --rm --gpus all -v transcritor-dublador-hf:/root/.cache/huggingface \
    -v transcritor_separador-cache:/root/.cache/torch -v F:\\...\\dados\\treino-emocao:/dados \
    -v ${PWD}\\scripts\\treino\\emocao:/s --entrypoint python transcritor/dublador:omnivoice-0.2.4 /s/preparar.py /dados

Entrada em /dados (ver README.md): central/<nome>.wav (canal central da faixa PT-BR, 44,1 kHz mono) e
midias/<nome>.pt.mka.transcricao.json (transcrição da lib, `transcritor arquivo ... --idioma pt`).
Saída em /dados/falas/: <nome>.json (uma entrada por frase: texto, tempos, nível e tom medidos no canal central a
8 kHz como a lib mede a original na dublagem), <nome>.tokens.pt
(tokens de áudio do OmniVoice, int16 [8, T]) e <nome>.ecapa.npy (impressão da voz, 192 números normalizados).
A voz separada fica em /dados/voz/<nome>.wav (24 kHz); um título já pronto é pulado.
"""

import glob
import json
import os
import sys
import multiprocessing

import numpy as np
import soundfile
import torch
import torchaudio.functional as F

TAXA = 24000  # a do tokenizador de áudio do OmniVoice
MIN_DURACAO = 1.0
MAX_DURACAO = 15.0
MIN_CONFIANCA = 0.55  # média das palavras na transcrição da lib: abaixo disso o texto costuma estar errado
RMS_ALVO = 0.1  # o OmniVoice sobe a referência para RMS 0,1 na geração; treino igual
BORDA_ANTES = 0.10
BORDA_DEPOIS = 0.15


def separar(entrada: str, saida: str) -> None:
    """Voz do canal central pelo Demucs (htdemucs_ft, o mesmo do serviço separador), mantida a 24 kHz."""
    from demucs.apply import apply_model
    from demucs.pretrained import get_model

    modelo = get_model("htdemucs_ft").cuda().eval()
    dados, taxa = soundfile.read(entrada, dtype="float32", always_2d=True)
    mono = torch.from_numpy(dados.mean(axis=1))
    if taxa != modelo.samplerate:
        mono = F.resample(mono, taxa, modelo.samplerate)
    partes = []
    passo = modelo.samplerate * 600  # 10 min por vez (mesmo tamanho que a lib manda ao serviço)
    torch.manual_seed(0)
    with torch.no_grad():
        for i in range(0, len(mono), passo):
            trecho = mono[i:i + passo].repeat(2, 1)
            media, desvio = trecho.mean(), trecho.std() + 1e-8
            fontes = apply_model(modelo, ((trecho - media) / desvio)[None].cuda(), split=True, overlap=0.25, shifts=1,
                                 progress=False)[0]
            voz = fontes[modelo.sources.index("vocals")].mean(0).cpu() * desvio + media
            partes.append(F.resample(voz, modelo.samplerate, TAXA))
            print(f"  separado {min(i + passo, len(mono)) / modelo.samplerate / 60:.0f} min", flush=True)
    del modelo
    torch.cuda.empty_cache()
    soundfile.write(saida, torch.cat(partes).clamp(-1, 1).numpy(), TAXA, subtype="PCM_16")


def recortes(transcricao: dict, duracao_total: float) -> list[dict]:
    """Frases da transcrição que servem para o treino, com as bordas presas no meio do caminho até as vizinhas."""
    frases = transcricao["frases"]
    lista = []
    for i, f in enumerate(frases):
        texto = (f.get("texto") or "").strip()
        dur = f["fim"] - f["inicio"]
        palavras = f.get("palavras") or []
        conf = float(np.mean([p.get("confianca") or 0.5 for p in palavras])) if palavras else 0.0
        if not any(c.isalpha() for c in texto) or not MIN_DURACAO <= dur <= MAX_DURACAO or conf < MIN_CONFIANCA:
            continue
        antes = frases[i - 1]["fim"] if i > 0 else 0.0
        depois = frases[i + 1]["inicio"] if i + 1 < len(frases) else duracao_total
        ini = max(f["inicio"] - BORDA_ANTES, (antes + f["inicio"]) / 2, 0.0)
        fim = min(f["fim"] + BORDA_DEPOIS, (f["fim"] + depois) / 2, duracao_total)
        lista.append({"indice": i, "texto": texto, "inicio": round(ini, 3), "fim": round(fim, 3),
                      "inicio_fala": f["inicio"], "fim_fala": f["fim"], "confianca": round(conf, 3)})
    return lista


def nivel(amostras: np.ndarray, taxa: int) -> float | None:
    """Igual a VozGerada.Nivel da lib: dB da energia média da metade mais forte dos quadros de 20 ms."""
    h = max(1, int(0.02 * taxa))
    q = len(amostras) // h
    if q == 0:
        return None
    energia = np.sort(np.mean((amostras[: q * h].reshape(q, h).astype(np.float64)) ** 2, axis=1))
    media = energia[q // 2:].mean()
    return None if media <= 0 else float(10 * np.log10(media))


def tom(x: np.ndarray, sr: int = 8000) -> float | None:
    """Igual a Entonacao.Tom da lib: semitons acima de 1 Hz, mediana dos quadros vozeados (autocorrelação em quadros de
    40 ms a cada 10 ms, 70-450 Hz, pico > 0,5 da energia); nulo com menos de 10 quadros vozeados."""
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
    tons.sort()
    return float(tons[len(tons) // 2])


def medir(trecho8k: np.ndarray) -> tuple[float | None, float | None]:
    """Tom (semitons) e nível (dB) da fala no canal central a 8 kHz, como a lib mede a original na dublagem."""
    return tom(trecho8k), nivel(trecho8k, 8000)


def preparar_titulo(nome: str, pasta: str, ecapa, extrator, tokenizador) -> None:
    saida_json = os.path.join(pasta, "falas", f"{nome}.json")
    if os.path.exists(saida_json):
        print(f"{nome}: já pronto", flush=True)
        return
    voz = os.path.join(pasta, "voz", f"{nome}.wav")
    if not os.path.exists(voz):
        print(f"{nome}: separando a voz", flush=True)
        separar(os.path.join(pasta, "central", f"{nome}.wav"), voz)
    audio, taxa = soundfile.read(voz, dtype="float32")
    assert taxa == TAXA
    with open(os.path.join(pasta, "midias", f"{nome}.pt.mka.transcricao.json"), encoding="utf-8") as arq:
        transcricao = json.load(arq)
    falas = recortes(transcricao, len(audio) / TAXA)
    trechos = [audio[int(f["inicio"] * TAXA):int(f["fim"] * TAXA)] for f in falas]
    central, taxa_central = soundfile.read(os.path.join(pasta, "central", f"{nome}.wav"), dtype="float32")
    central8k = F.resample(torch.from_numpy(central), taxa_central, 8000).numpy()
    trechos8k = [central8k[int(f["inicio_fala"] * 8000):int(f["fim_fala"] * 8000)] for f in falas]
    print(f"{nome}: {len(falas)} falas; medindo tom e volume", flush=True)
    with multiprocessing.get_context("spawn").Pool(12) as pool:  # filhos sem CUDA
        medidas = pool.map(medir, trechos8k, chunksize=8)

    import librosa

    vetores, tokens = [], []
    with torch.no_grad():
        for n, trecho in enumerate(trechos):
            vetor = ecapa.encode_batch(torch.from_numpy(librosa.resample(trecho, orig_sr=TAXA, target_sr=16000))[None])
            vetor = vetor.squeeze().cpu().numpy()
            vetores.append(vetor / (np.linalg.norm(vetor) + 1e-9))
            rms = float(np.sqrt(np.mean(trecho ** 2)))
            normal = trecho * (RMS_ALVO / rms) if rms > 0 else trecho
            normal = np.clip(normal, -1, 1)
            hop = tokenizador.config.hop_length
            normal = normal[: len(normal) - len(normal) % hop]
            entrada = extrator(raw_audio=normal, sampling_rate=TAXA, return_tensors="pt").to("cuda")
            codigos = tokenizador.encode(entrada["input_values"]).audio_codes.squeeze(0)
            tokens.append(codigos.to(torch.int16).cpu())
            if (n + 1) % 500 == 0:
                print(f"  {n + 1}/{len(trechos)}", flush=True)

    for f, (st, db), t in zip(falas, medidas, tokens):
        f["tom"] = round(st, 2) if st is not None else None
        f["db"] = round(db, 2) if db is not None else None
        f["letras"] = sum(c.isalnum() for c in f["texto"])
        f["tokens"] = int(t.shape[1])
    torch.save(tokens, os.path.join(pasta, "falas", f"{nome}.tokens.pt"))
    np.save(os.path.join(pasta, "falas", f"{nome}.ecapa.npy"), np.stack(vetores).astype(np.float32))
    with open(saida_json + ".tmp", "w", encoding="utf-8") as arq:
        json.dump(falas, arq, ensure_ascii=False, indent=0)
    os.replace(saida_json + ".tmp", saida_json)
    print(f"{nome}: pronto ({len(falas)} falas, {sum(t.shape[1] for t in tokens) / 25 / 60:.0f} min)", flush=True)


def main() -> None:
    torch.cuda.set_per_process_memory_fraction(11 / 12)  # no Windows passar de 12 GB transborda para a RAM e fica 10x lento
    pasta = sys.argv[1]
    so = set(sys.argv[2:])
    os.makedirs(os.path.join(pasta, "voz"), exist_ok=True)
    os.makedirs(os.path.join(pasta, "falas"), exist_ok=True)
    nomes = sorted(os.path.basename(c)[: -len(".pt.mka.transcricao.json")]
                   for c in glob.glob(os.path.join(pasta, "midias", "*.pt.mka.transcricao.json")))
    nomes = [n for n in nomes if not so or n in so]

    from huggingface_hub import snapshot_download
    from speechbrain.inference.speaker import EncoderClassifier
    from transformers import AutoFeatureExtractor, HiggsAudioV2TokenizerModel

    ecapa = EncoderClassifier.from_hparams(source="speechbrain/spkrec-ecapa-voxceleb",
                                           savedir="/root/.cache/huggingface/ecapa", run_opts={"device": "cuda:0"})
    caminho = os.path.join(snapshot_download("k2-fsa/OmniVoice"), "audio_tokenizer")
    extrator = AutoFeatureExtractor.from_pretrained(caminho)
    tokenizador = HiggsAudioV2TokenizerModel.from_pretrained(caminho, device_map="cuda:0").eval()
    for nome in nomes:
        preparar_titulo(nome, pasta, ecapa, extrator, tokenizador)
    print(f"pico de VRAM: {torch.cuda.max_memory_allocated() / 2**30:.2f} GB", flush=True)


if __name__ == "__main__":
    main()
