"""Bancada do adaptador de emoção: as mesmas falas geradas sem adaptador e com cada adaptador, como na dublagem.

Para escolher o passo do treino e ver se a voz muda de timbre antes de dublar um episódio inteiro. Roda na imagem do
dublador (usa o `falar` do servidor, o mesmo caminho da lib):

  docker run --rm --gpus all -v transcritor-dublador-hf:/root/.cache/huggingface -v F:\\...\\dados\\treinos\\omnivoice\\base-v1-v4:/dados \
    -v ${PWD}\\scripts\\treino\\emocao:/s -v ${PWD}\\docker\\dublador:/app -v <saida>:/saida --entrypoint python \
    transcritor/dublador:omnivoice-0.2.4 /s/bancada.py /saida/falas.json /saida base v4=/dados/lora-v4/passo-350 novo=/dados/lora-v5/passo-500

`falas.json`: lista de {"id", "texto", "voz": "male"|"female", "emocao": "angry, shouting"|null} (ex.: tirada do
relatório de uma dublagem com --emocao). Cada voz é uma amostra criada pela instrução lendo a frase fixa da lib
(`Dublador.AmostraVoz`), como os personagens da dublagem; cada fala clona essa amostra com "portuguese accent" e a
etiqueta. Sem adaptador ("base"), o servidor tira da instrução as etiquetas que só o adaptador conhece.

Grava `<saida>/<variante>/<id>.wav` e `<saida>/medidas.json`: por fala, semelhança ECAPA com a amostra (timbre), tom
mediano e variação de tom (semitons), dinâmica de volume (p90 − p10, dB), nível do fim da fala (últimos 40 ms contra
o da fala: perto de 0 = termina seco), duração e tempo de geração.

Roda no contêiner, sem o Speaches: antes de tirar conclusão (ou mandar ouvir), julgue as vozes gravadas no host com
`gerar_com_juiz.py` (braço só de juiz: {"pasta": "<saida>/<variante>", "textos": {...}}; skill transferir-prosodia).
"""
# juiz: dispensa (roda no contêiner; as vozes gravadas passam pelo gerar_com_juiz.py no host, ver acima)

import base64
import io
import json
import os
import sys
import time

import numpy as np
import soundfile
import torch

LIMITE = os.environ.get("BANCADA_LIMITE_VRAM")
if LIMITE and torch.cuda.is_available():
    torch.cuda.set_per_process_memory_fraction(float(LIMITE))

sys.path.insert(0, "/app")
os.environ.setdefault("DUBLADOR_MODELO", "edwixx/omnivoice-brpt-v15")
variantes = [(v.split("=", 1)[0], v.split("=", 1)[1] if "=" in v else None) for v in sys.argv[3:]]
primeiro = next((p for _, p in variantes if p), None)
if primeiro:
    os.environ["DUBLADOR_LORA"] = primeiro
    os.environ["DUBLADOR_LORA_MODO"] = "nunca"  # cada pedido diz se liga

import librosa  # noqa: E402
import servidor  # noqa: E402

AMOSTRA = "Portanto, se você gosta do conteúdo aqui, a melhor forma de nos apoiar é adquirir os materiais opcionais do curso."
falas = json.load(open(sys.argv[1], encoding="utf-8"))
saida = sys.argv[2]
modelo = servidor._carregar(servidor.MODELO)
ecapa = servidor._carregar_ecapa()


def ler(wav: bytes, taxa: int = 16000) -> np.ndarray:
    x, sr = soundfile.read(io.BytesIO(wav), dtype="float32")
    return librosa.resample(x, orig_sr=sr, target_sr=taxa) if sr != taxa else x


def vetor(x16: np.ndarray) -> np.ndarray:
    e = ecapa.encode_batch(torch.from_numpy(x16)[None].to(ecapa.device))[0, 0].float().cpu().numpy()
    return e / np.linalg.norm(e)


def medidas(wav: bytes, ref: np.ndarray) -> dict:
    x = ler(wav)
    f0, voz, _ = librosa.pyin(x, fmin=60, fmax=500, sr=16000, frame_length=1024)
    f0 = f0[voz & ~np.isnan(f0)]
    st = 12 * np.log2(f0 / 100) if len(f0) else np.array([])
    rms = librosa.feature.rms(y=x, frame_length=800, hop_length=160)[0]
    db = 20 * np.log10(rms[rms > rms.max() * 0.03] + 1e-9)
    # Fim da fala: nível dos últimos 40 ms contra o da fala (p75 dos quadros de 20 ms). Sem adaptador termina em
    # silêncio (-42 dB); um adaptador treinado com recortes cortados na voz termina seco (-17 dB: "cortes no final").
    quadros = np.array([np.sqrt(np.mean(x[i:i + 320] ** 2)) for i in range(0, len(x) - 319, 320)])
    fim = 20 * np.log10(np.mean(quadros[-2:]) / np.percentile(quadros, 75) + 1e-6) if len(quadros) > 12 else None
    return {"ecapa": round(float(vetor(x) @ ref), 4), "tom": round(float(np.median(st)), 2) if len(st) else None,
            "fim": round(float(fim), 1) if fim is not None else None,
            "tom_dp": round(float(np.std(st)), 2) if len(st) > 5 else None,
            "dinamica": round(float(np.percentile(db, 90) - np.percentile(db, 10)), 2) if len(db) > 5 else None,
            "duracao": round(len(x) / 16000, 3)}


# Sotaque da instrução. A lib manda "portuguese accent" em toda fala, mas na documentação do OmniVoice os sotaques são
# para texto em inglês; BANCADA_SOTAQUE="" gera sem ele, para comparar de ouvido se o sotaque oscila menos.
SOTAQUE = os.environ.get("BANCADA_SOTAQUE", "portuguese accent").strip()
SEMENTES = max(1, int(os.environ.get("BANCADA_SEMENTES", "1")))


def com_sotaque(*itens: str) -> str:
    return ", ".join(i for i in (*itens, SOTAQUE) if i)


# A amostra de cada voz confere o gênero como a lib (Dublador.AmostraCerta, modelo de idade e gênero): com semente
# fixa e sem conferir, a amostra "female" da comparação de vozes de 2026-11-29 saiu 94% homem (186 Hz).
refs = {}
for i, voz in enumerate(sorted({f["voz"] for f in falas})):
    for tentativa in range(8):
        wav, _ = servidor.falar({"texto": AMOSTRA, "instrucao": com_sotaque(voz, "moderate pitch"),
                                 "semente": i + 1 + tentativa * 1000, "lora": False})
        g = servidor.impressao(wav)["genero"]
        if (g["mulher"] > g["homem"]) == (voz == "female"):
            break
    print(f"amostra {voz}: tentativa {tentativa + 1}, mulher {g['mulher']:.2f} / homem {g['homem']:.2f}", flush=True)
    open(os.path.join(saida, f"ref_{voz}.wav"), "wb").write(wav)
    refs[voz] = (base64.b64encode(wav).decode(), vetor(ler(wav)))

resultado = {}
for nome, pasta in variantes:
    if pasta and pasta != primeiro:
        from safetensors.torch import load_file

        pesos = load_file(os.path.join(pasta, "lora.safetensors"))
        modelo.load_state_dict({n: p.to(next(modelo.parameters()).device) for n, p in pesos.items()}, strict=False)
    os.makedirs(os.path.join(saida, nome), exist_ok=True)
    resultado[nome] = {}
    for f in falas:
        instrucao = com_sotaque() + (f", {f['emocao']}" if f.get("emocao") else "")
        instrucao = instrucao.strip(", ") or None
        t0 = time.perf_counter()
        # BANCADA_SEMENTES=N gera a fala com N sementes e fica com a de timbre mais perto da amostra (ECAPA): o usuário
        # ouviu o timbre do mesmo personagem mudar entre as falas (2026-11-29).
        candidatas = []
        for semente in range(SEMENTES):
            wav, info = servidor.falar({"texto": f["texto"], "referencia": refs[f["voz"]][0], "texto_referencia": AMOSTRA,
                                        "instrucao": instrucao, "lora": pasta is not None, "semente": semente})
            candidatas.append((float(vetor(ler(wav)) @ refs[f["voz"]][1]), semente, wav, info))
        _, semente, wav, info = max(candidatas, key=lambda c: c[0])
        open(os.path.join(saida, nome, f"{f['id']}.wav"), "wb").write(wav)
        geracao = round(time.perf_counter() - t0, 2)
        resultado[nome][f["id"]] = {**medidas(wav, refs[f["voz"]][1]), "vram_mib": info["vram_mib"], "geracao_s": geracao,
                                    "semente": semente, "ecapa_sementes": [round(c[0], 4) for c in candidatas]}
    com = [m for f, m in zip(falas, resultado[nome].values()) if f.get("emocao")]
    sem = [m for f, m in zip(falas, resultado[nome].values()) if not f.get("emocao")]
    media = lambda ms, k: np.mean([m[k] for m in ms if m[k] is not None])  # noqa: E731
    print(f"{nome}: ECAPA com etiqueta {media(com, 'ecapa'):.3f} / neutras {media(sem, 'ecapa'):.3f}; "
          f"variação de tom {media(com, 'tom_dp'):.2f} / {media(sem, 'tom_dp'):.2f} st; dinâmica {media(com, 'dinamica'):.1f} / "
          f"{media(sem, 'dinamica'):.1f} dB; fim da fala {np.median([m['fim'] for m in com if m['fim'] is not None]):.0f} / "
          f"{np.median([m['fim'] for m in sem if m['fim'] is not None]):.0f} dB; pico {max(m['vram_mib'] for m in resultado[nome].values())} MiB", flush=True)
    if pasta:
        primeiro = None  # da próxima com pasta em diante, troca os pesos
json.dump(resultado, open(os.path.join(saida, "medidas.json"), "w", encoding="utf-8"), indent=1)
