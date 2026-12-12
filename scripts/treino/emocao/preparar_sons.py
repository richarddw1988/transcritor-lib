"""Sons sem palavra (risada, suspiro) da dublagem brasileira para o treino de emoção do OmniVoice (adaptador v5).

A legenda SDH em inglês de cada título marca onde há risada ([laughs], [chuckles], (LAUGHS)...) e suspiro ([sighs]).
Dentro de cada marca (com 0,3 s de folga), na voz separada da faixa PT-BR (/dados/voz/<nome>.wav, 24 kHz, de
preparar.py), o som é o maior trecho com voz (quadros de 20 ms a até 25 dB abaixo do nível mediano das falas do título)
fora das palavras da transcrição PT, de 0,25 a 2,5 s, juntando pausas de até 0,15 s. O texto do alvo é a marca não
verbal do OmniVoice ("[laughter]" ou "[sigh]"); a fala mais perto no tempo diz de quem é a voz (o treino escolhe a
referência neutra pela impressão dela).

Roda na imagem do dublador (tokenizador de áudio do OmniVoice), com a GPU livre:
  docker run --rm --gpus all -v transcritor-dublador-hf:/root/.cache/huggingface -v <dados/treinos/omnivoice/base-v1-v4>:/dados:ro \
    -v <sdh>:/sdh:ro -v <saida>:/saida -v <scripts/treino/emocao>:/s --entrypoint python \
    transcritor/dublador:omnivoice-0.2.4 /s/preparar_sons.py /dados /sdh /saida
Entrada: /sdh/<nome>.srt (legenda SDH em inglês do título; o arquivo com "_TESTE" no nome é pulado: título de teste).
Saída: /saida/<nome>.json (um item por som: tipo, texto, início, fim, fala vizinha) e /saida/<nome>.tokens.pt.
"""

import glob
import json
import os
import re
import sys

import numpy as np
import soundfile
import torch

TAXA = 24000
RMS_ALVO = 0.1  # como preparar.py
FOLGA = 0.3
ABAIXO_DB = 25.0
MIN_SOM, MAX_SOM = 0.25, 2.5
JUNTAR = 0.15
RISADA = re.compile(r"[\[(][^\])]*(laugh|chuckl|giggl)[^\])]*[\])]", re.I)
SUSPIRO = re.compile(r"[\[(][^\])]*sigh[^\])]*[\])]", re.I)


def ler_srt(caminho: str) -> list[tuple[float, float, str]]:
    texto = open(caminho, encoding="utf-8-sig").read().replace("\r", "")
    itens = []
    for bloco in texto.split("\n\n"):
        linhas = bloco.strip().split("\n")
        if len(linhas) < 3:
            continue
        m = re.findall(r"(\d+):(\d+):(\d+)[,.](\d+)", linhas[1])
        if len(m) != 2:
            continue
        a, b = [int(h) * 3600 + int(mi) * 60 + int(s) + int(ms) / 1000 for h, mi, s, ms in m]
        itens.append((a, b, " ".join(linhas[2:])))
    return itens


def sons_do_titulo(nome: str, dados: str, sdh: str) -> list[dict]:
    audio, taxa = soundfile.read(os.path.join(dados, "voz", f"{nome}.wav"), dtype="float32")
    assert taxa == TAXA
    with open(os.path.join(dados, "falas", f"{nome}.json"), encoding="utf-8") as arq:
        falas = json.load(arq)
    with open(os.path.join(dados, "midias", f"{nome}.pt.mka.transcricao.json"), encoding="utf-8") as arq:
        palavras = [(p["inicio"], p["fim"]) for fr in json.load(arq)["frases"] for p in fr.get("palavras", [])]
    h = int(0.02 * TAXA)
    n = len(audio) // h
    db = 10 * np.log10((audio[:n * h].reshape(n, h) ** 2).mean(1) + 1e-12)
    t = np.arange(n) * 0.02
    nas_falas = np.zeros(n, bool)
    for f in falas:
        nas_falas |= (t >= f["inicio_fala"]) & (t < f["fim_fala"])
    limiar = np.median(db[nas_falas]) - ABAIXO_DB
    livre = np.ones(n, bool)
    for a, b in palavras:
        livre &= ~((t >= a - 0.05) & (t < b + 0.05))
    sons = []
    for a, b, txt in ler_srt(sdh):
        tipo = "[laughter]" if RISADA.search(txt) else "[sigh]" if SUSPIRO.search(txt) else None
        if tipo is None:
            continue
        janela = (t >= a - FOLGA) & (t < b + FOLGA) & livre & (db >= limiar)
        trechos = []
        for q in np.flatnonzero(janela):
            if trechos and t[q] - trechos[-1][1] <= JUNTAR:
                trechos[-1][1] = t[q] + 0.02
            else:
                trechos.append([t[q], t[q] + 0.02])
        trechos = [x for x in trechos if MIN_SOM <= x[1] - x[0] <= MAX_SOM]
        if not trechos:
            continue
        ini, fim = max(trechos, key=lambda x: x[1] - x[0])
        if sons and ini < sons[-1]["fim"]:
            continue  # duas marcas no mesmo som
        vizinha = min(range(len(falas)), key=lambda i: max(0.0, falas[i]["inicio_fala"] - fim, ini - falas[i]["fim_fala"]))
        sons.append({"tipo": tipo, "texto": tipo, "inicio": round(float(ini), 2), "fim": round(float(fim), 2),
                     "vizinha": vizinha, "legenda": txt[:80]})
    return sons


def main() -> None:
    dados, sdh, saida = sys.argv[1:4]
    os.makedirs(saida, exist_ok=True)
    torch.cuda.set_per_process_memory_fraction(11 / 12)
    from huggingface_hub import snapshot_download
    from transformers import AutoFeatureExtractor, HiggsAudioV2TokenizerModel

    caminho = os.path.join(snapshot_download("k2-fsa/OmniVoice"), "audio_tokenizer")
    extrator = AutoFeatureExtractor.from_pretrained(caminho)
    tokenizador = HiggsAudioV2TokenizerModel.from_pretrained(caminho, device_map="cuda:0").eval()
    for arquivo in sorted(glob.glob(os.path.join(sdh, "*.srt"))):
        nome = os.path.basename(arquivo)[:-4]
        if "_TESTE" in nome:
            print(f"{nome}: título de teste, fora do treino", flush=True)
            continue
        sons = sons_do_titulo(nome, dados, arquivo)
        audio, _ = soundfile.read(os.path.join(dados, "voz", f"{nome}.wav"), dtype="float32")
        tokens = []
        with torch.no_grad():
            for s in sons:
                trecho = audio[int(s["inicio"] * TAXA):int(s["fim"] * TAXA)]
                rms = float(np.sqrt(np.mean(trecho ** 2)))
                trecho = np.clip(trecho * (RMS_ALVO / rms) if rms > 0 else trecho, -1, 1)
                hop = tokenizador.config.hop_length
                trecho = trecho[: len(trecho) - len(trecho) % hop]
                entrada = extrator(raw_audio=trecho, sampling_rate=TAXA, return_tensors="pt").to("cuda")
                tokens.append(tokenizador.encode(entrada["input_values"]).audio_codes.squeeze(0).to(torch.int16).cpu())
        torch.save(tokens, os.path.join(saida, f"{nome}.tokens.pt"))
        with open(os.path.join(saida, f"{nome}.json"), "w", encoding="utf-8") as arq:
            json.dump(sons, arq, ensure_ascii=False, indent=0)
        tipos = {k: sum(s["tipo"] == k for s in sons) for k in ("[laughter]", "[sigh]")}
        print(f"{nome}: {len(sons)} sons {tipos}", flush=True)
    print(f"pico de VRAM: {torch.cuda.max_memory_allocated() / 2**30:.2f} GB", flush=True)


if __name__ == "__main__":
    main()
