"""Risadas dos próprios atores, em inglês, para o treino de emoção do OmniVoice (adaptador v9, 2026-12-04).

A escuta do v8 mostrou que a dublagem brasileira quase não tem a risada com ritmo e com ar (23 de 261): o modelo aprende
a risada seca ou cantada. Risada não tem idioma; aqui o alvo é a risada do ator no áudio original em inglês e a
referência é uma fala neutra do mesmo ator, também em inglês: o adaptador aprende a forma da risada e o timbre continua
vindo da referência (na dublagem, a voz do personagem em português).

Em cada título com voz EN separada (detecção, 16 kHz) e falas preparadas (preparar.py):
1. Candidatos e probabilidade como preparar_risadas.py (detectores v4 e v5, o menor dos dois >= 0,7).
2. A risada do ator: o trecho do candidato, ±0,1 s, separado de novo em banda cheia (Demucs htdemucs_ft no canal central
   em inglês a 44,1 kHz, voz a 24 kHz), para o alvo não sair abafado. A imagem não tem ffmpeg: o canal central vem
   extraído antes, no Windows, em /en44/<título>.flac (44,1 kHz, mono; central do 5.1 ou média de L e R):
     ffmpeg -i <vídeo> -map 0:<faixa EN> -af "pan=mono|c0=FC" -ar 44100 -c:a flac <título>.flac
3. Quem ri: a fala dublada mais perto (a dublagem segue o tempo do original). Referência: a fala neutra (etiqueta
   neutral/normal) do mesmo personagem (impressão ECAPA da voz dublada >= 0,5; com 0,6, 17 de 32 risadas de Quase Irmãos
   ficavam sem referência), de 1,5 a 8 s, mais perto no tempo; o
   mesmo trecho no inglês, em banda cheia, transcrito pelo Speaches (Whisper, inglês, com os tempos das palavras) e
   recortado da primeira à última palavra.
4. Fica de fora: referência com menos de 3 palavras ou 1,2 s; risada com tom mediano fora de -4 a +10 semitons do tom da
   referência (outra pessoa rindo, ex.: a fala mais perto é de quem perguntou).

  docker run --rm --gpus all --add-host host.docker.internal:host-gateway -v transcritor-dublador-hf:/root/.cache/huggingface \
    -v transcritor_separador-cache:/root/.cache/torch -v <dados/treinos/deteccao/risada>:/det:ro -v <dados/treinos/omnivoice/v8>:/v8:ro \
    -v <emocao-v7>:/v7:ro -v <emocao>:/v0:ro -v <pasta dos .flac>:/en44:ro -v <saída>:/saida -v <scripts/treino>:/s:ro \
    --entrypoint python transcritor/dublador:omnivoice-0.2.4 /s/emocao/preparar_risadas_en.py
Um título por arquivo em /en44. O Speaches precisa
estar no ar (http://host.docker.internal:8000). Saída por título: <título>.json (tipo, texto, inicio, fim, probabilidade,
tom_parte_original, texto_referencia, ref_inicio, ref_fim, ref_propria, repetir), <título>.tokens.pt (as risadas) e
<título>.ref.pt (as referências); resumo.json com as contagens.
"""
import io
import json
import os
import sys
import uuid
import urllib.request

import librosa
import numpy as np
import soundfile
import torch
import torchaudio.functional as F

sys.path.insert(0, "/s/emocao")
import preparar_risadas as PR  # noqa: E402  (candidatos, probabilidade, parte_com_tom; carrega /s/risada)

R = PR.R
TAXA = 24000
POR_TITULO = 40
SPEACHES = os.environ.get("SPEACHES_URL", "http://host.docker.internal:8000")
MODELO_ASR = "Systran/faster-whisper-large-v3"
REPETIR = 2


def faixa_en(arquivo, ini, fim):
    """Canal central em inglês, 44,1 kHz, do trecho (de /en44/<título>.flac)."""
    x, taxa = soundfile.read(arquivo, start=int(max(0.0, ini) * 44100), stop=int(fim * 44100), dtype="float32")
    assert taxa == 44100
    return x


class Separador:
    def __init__(self):
        from demucs.pretrained import get_model
        self.modelo = get_model("htdemucs_ft").cuda().eval()

    def voz(self, x44):
        from demucs.apply import apply_model
        m = self.modelo
        mono = F.resample(torch.from_numpy(x44), 44100, m.samplerate)
        trecho = mono.repeat(2, 1)
        media, desvio = trecho.mean(), trecho.std() + 1e-8
        torch.manual_seed(0)
        with torch.no_grad():
            fontes = apply_model(m, ((trecho - media) / desvio)[None].cuda(), split=True, overlap=0.25, shifts=1, progress=False)[0]
        voz = fontes[m.sources.index("vocals")].mean(0).cpu() * desvio + media
        return F.resample(voz, m.samplerate, TAXA).clamp(-1, 1).numpy()


def transcrever(x, taxa):
    """Speaches (Whisper), inglês, com o tempo das palavras."""
    o = io.BytesIO()
    soundfile.write(o, x, taxa, subtype="PCM_16", format="WAV")
    limite = uuid.uuid4().hex
    partes = []
    for k, v in (("model", MODELO_ASR), ("language", "en"), ("response_format", "verbose_json"), ("timestamp_granularities[]", "word")):
        partes.append(f'--{limite}\r\nContent-Disposition: form-data; name="{k}"\r\n\r\n{v}\r\n'.encode())
    partes.append(f'--{limite}\r\nContent-Disposition: form-data; name="file"; filename="a.wav"\r\nContent-Type: audio/wav\r\n\r\n'.encode()
                  + o.getvalue() + b"\r\n")
    partes.append(f"--{limite}--\r\n".encode())
    pedido = urllib.request.Request(f"{SPEACHES}/v1/audio/transcriptions", b"".join(partes),
                                    {"Content-Type": f"multipart/form-data; boundary={limite}"})
    return json.loads(urllib.request.urlopen(pedido, timeout=300).read())


def tom_mediano(x, taxa):
    x16 = librosa.resample(x, orig_sr=taxa, target_sr=16000)
    f0, voz, _ = librosa.pyin(x16, fmin=60, fmax=600, sr=16000, frame_length=1024)
    f0 = f0[voz & ~np.isnan(f0)]
    return float(np.median(f0)) if len(f0) >= 3 else None


def main():
    fontes = {a[:-5]: f"/en44/{a}" for a in os.listdir("/en44") if a.endswith(".flac")}
    redes = []
    for v in ("v4", "v5"):
        m = R.Detector()
        m.load_state_dict(torch.load(f"/det/{v}/modelo.pt", map_location="cpu", weights_only=True))
        redes.append(m.eval())
    from huggingface_hub import snapshot_download
    from transformers import AutoFeatureExtractor, HiggsAudioV2TokenizerModel
    caminho = os.path.join(snapshot_download("k2-fsa/OmniVoice"), "audio_tokenizer")
    extrator = AutoFeatureExtractor.from_pretrained(caminho)
    tokenizador = HiggsAudioV2TokenizerModel.from_pretrained(caminho, device_map="cuda:0").eval()
    separador = Separador()

    def tokens(x):
        rms = float(np.sqrt(np.mean(x ** 2)))
        x = np.clip(x * (PR.RMS_ALVO / rms) if rms > 0 else x, -1, 1)
        hop = tokenizador.config.hop_length
        x = x[: len(x) - len(x) % hop]
        entrada = extrator(raw_audio=x, sampling_rate=TAXA, return_tensors="pt").to("cuda")
        with torch.no_grad():
            return tokenizador.encode(entrada["input_values"]).audio_codes.squeeze(0).to(torch.int16).cpu()

    resumo = {"limiar": PR.LIMIAR, "por_titulo": POR_TITULO, "titulos": {}}
    for nome, fonte in sorted(fontes.items()):
        if os.path.exists(f"/saida/{nome}.json"):
            resumo["titulos"][nome] = json.load(open(f"/saida/{nome}.resumo.json", encoding="utf-8"))
            continue
        voz_en, taxa = soundfile.read(f"/det/voz/{nome}.wav", dtype="float32")
        assert taxa == R.TAXA
        falas = json.load(open(f"/v8/falas/{nome}.json", encoding="utf-8"))
        rotulos = json.load(open(f"/v8/falas/{nome}.rotulos.json", encoding="utf-8"))
        ecapa = np.load(f"/v8/falas/{nome}.ecapa.npy")
        ecapa = ecapa / (np.linalg.norm(ecapa, axis=1, keepdims=True) + 1e-9)
        trans = next(json.load(open(a, encoding="utf-8")) for a in (f"/v8/midias/{nome}.pt.mka.transcricao.json",
                     f"/v7/midias/{nome}.pt.mka.transcricao.json", f"/v0/midias/{nome}.pt.mka.transcricao.json") if os.path.exists(a))
        frases = [(f["inicio"], f["fim"]) for f in trans["frases"]]
        neutras = np.array([r.get("emocao") == "neutral" and r.get("entrega") == "normal" and 1.5 <= f["fim_fala"] - f["inicio_fala"] <= 8
                            for f, r in zip(falas, rotulos)])
        achadas = []
        for a, b in PR.candidatos(voz_en, frases):
            p = PR.probabilidade(voz_en, a, b, redes)
            if p >= PR.LIMIAR:
                achadas.append((p, a, b))
        achadas.sort(reverse=True)
        sons, t_som, t_ref, motivos = [], [], [], {"sem_referencia": 0, "referencia_curta": 0, "tom_de_outra_pessoa": 0, "erro": 0}
        for p, a, b in achadas:
            if len(sons) >= POR_TITULO:
                break
            try:
                v = min(range(len(falas)), key=lambda i: max(0.0, falas[i]["inicio_fala"] - b, a - falas[i]["fim_fala"]))
                cands = np.flatnonzero(neutras & (ecapa @ ecapa[v] >= 0.5))
                cands = [j for j in cands if falas[j]["fim_fala"] < a - 0.2 or falas[j]["inicio_fala"] > b + 0.2]
                if not cands:
                    motivos["sem_referencia"] += 1
                    continue
                j = min(cands, key=lambda i: abs(falas[i]["inicio_fala"] - a))
                ri, rf = falas[j]["inicio_fala"] - 0.4, falas[j]["fim_fala"] + 0.4
                # risada: o trecho do candidato, em banda cheia
                x = separador.voz(faixa_en(fonte, a - 2.0, b + 2.0))
                desloc = a - max(0.0, a - 2.0) - 0.1
                risada = x[int(desloc * TAXA):int((desloc + b - a + 0.2) * TAXA)]
                # referência: o mesmo trecho no inglês, da primeira à última palavra
                y = separador.voz(faixa_en(fonte, ri, rf))
                tr = transcrever(y, TAXA)
                palavras = tr.get("words") or []
                texto = (tr.get("text") or "").strip()
                if len(palavras) < 3 or palavras[-1]["end"] - palavras[0]["start"] < 1.2:
                    motivos["referencia_curta"] += 1
                    continue
                y = y[int(max(0.0, palavras[0]["start"] - 0.05) * TAXA):int((palavras[-1]["end"] + 0.15) * TAXA)]
                tr_ri, tr_ref = tom_mediano(risada, TAXA), tom_mediano(y, TAXA)
                if tr_ri and tr_ref and not (-4 <= 12 * np.log2(tr_ri / tr_ref) <= 10):
                    motivos["tom_de_outra_pessoa"] += 1
                    continue
                sons.append({"tipo": "[laughter]", "texto": "[laughter]", "inicio": round(a - 0.1, 2), "fim": round(b + 0.1, 2),
                             "probabilidade": round(p, 3), "tom_parte_original": PR.parte_com_tom(risada, TAXA),
                             "texto_referencia": texto, "ref_inicio": round(ri, 2), "ref_fim": round(rf, 2), "ref_propria": True,
                             "fala_da_dublagem": int(j), "repetir": REPETIR})
                t_som.append(tokens(risada))
                t_ref.append(tokens(y))
            except Exception as erro:  # noqa: BLE001 (um trecho ruim não para o título)
                motivos["erro"] += 1
                print(nome, a, "erro:", erro, flush=True)
        torch.save(t_som, f"/saida/{nome}.tokens.pt")
        torch.save(t_ref, f"/saida/{nome}.ref.pt")
        json.dump(sons, open(f"/saida/{nome}.json", "w", encoding="utf-8"), ensure_ascii=False, indent=0)
        r = {"risadas_no_original": len(achadas), "no_treino": len(sons), **motivos}
        json.dump(r, open(f"/saida/{nome}.resumo.json", "w", encoding="utf-8"))
        resumo["titulos"][nome] = r
        print(nome, r, flush=True)
    resumo["total"] = {k: sum(r[k] for r in resumo["titulos"].values()) for k in ("risadas_no_original", "no_treino")}
    json.dump(resumo, open("/saida/resumo.json", "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    print("total", resumo["total"], flush=True)


if __name__ == "__main__":
    main()
