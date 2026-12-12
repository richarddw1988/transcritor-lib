"""Dados do detector de risada v5 (todos os episódios de HIMYM com legenda em texto) (só leitura dos vídeos em E:\\Videos; tudo gravado em F:\\Projeto\\detector-risada):
voz separada (serviço separador, Demucs) do canal central da faixa em inglês e legenda SDH em inglês de cada episódio.

How I Met Your Mother: 5 episódios de cada temporada com legenda em texto (a T4 tem legenda em imagem e fica de fora);
de teste, fora do treino: S02E01 e S07E01 (nome com "_TESTE"). Mais Spider-Noir T1 (8) e Quarteto Fantástico.
"""
import glob
import io
import json
import os
import subprocess
import urllib.request
import wave

import numpy as np

E = r"E:\Videos"
SAIDA = r"F:\Projeto\detector-risada"
HIMYM = os.path.join(E, "How I Met Your Mother (2005) Season 1-9 S01-S09 (1080p MIXED x265 HEVC 10bit AAC 5.1 Silence)")
TESTE = {"S02E01", "S07E01"}


def faixas(arq):
    r = subprocess.run(["ffprobe", "-v", "error", "-show_entries", "stream=index,codec_type,codec_name,channels:stream_tags=language,title",
                        "-of", "json", arq], capture_output=True, text=True)
    return json.loads(r.stdout)["streams"]


def episodios():
    lista = []
    for t in (1, 2, 3, 5, 6, 7, 8, 9):
        eps = sorted(glob.glob(os.path.join(HIMYM, f"Season {t} (*", "*.mkv")))
        escolhidos = list(eps)
        for teste in TESTE:
            if teste.startswith(f"S0{t}"):
                escolhidos += [e for e in eps if teste in e and e not in escolhidos]
        for e in escolhidos:
            cod = os.path.basename(e).split(" - ")[1]
            lista.append((("himym_" + cod.lower()) + ("_TESTE" if cod in TESTE else ""), e))
    for e in sorted(glob.glob(os.path.join(E, "Spider-Noir S01*", "*.mkv"))):
        lista.append(("spider_noir_" + os.path.basename(e).split(" ")[1].lower(), e))
    lista += [("quarteto_fantastico", glob.glob(os.path.join(E, "Quarteto Fantástico*", "*.mkv"))[0])]
    return lista


def main():
    os.makedirs(os.path.join(SAIDA, "voz"), exist_ok=True)
    os.makedirs(os.path.join(SAIDA, "sdh"), exist_ok=True)
    for nome, arq in episodios():
        st = faixas(arq)
        audio = [s for s in st if s["codec_type"] == "audio"]
        en = next((s for s in audio if s.get("tags", {}).get("language", "").startswith("en")), audio[0])
        subs = [s for s in st if s["codec_type"] == "subtitle" and s.get("tags", {}).get("language", "eng").startswith("en")
                and s.get("codec_name") in ("subrip", "ass", "mov_text", "webvtt")]
        sub = next((s for s in subs if "sdh" in s.get("tags", {}).get("title", "").lower()), subs[-1] if subs else None)
        if sub is None:
            print(nome, "sem legenda em texto em inglês: pulado", flush=True)
            continue
        srt = os.path.join(SAIDA, "sdh", f"{nome}.srt")
        if not os.path.exists(srt):
            subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", arq, "-map", f"0:{sub['index']}", srt], check=True)
        voz = os.path.join(SAIDA, "voz", f"{nome.replace('_TESTE', '')}.wav")
        if os.path.exists(voz):
            continue
        filtro = "pan=mono|c0=FC" if (en.get("channels") or 2) >= 6 else "pan=mono|c0=0.5*c0+0.5*c1"
        b = subprocess.run(["ffmpeg", "-v", "error", "-i", arq, "-map", f"0:{en['index']}", "-af", filtro, "-ar", "44100", "-f", "s16le", "-"],
                           capture_output=True, check=True).stdout
        partes, passo, sr = [], 44100 * 2 * 300, 16000
        for i in range(0, len(b), passo):
            o = io.BytesIO()
            with wave.open(o, "wb") as w:
                w.setnchannels(1); w.setsampwidth(2); w.setframerate(44100); w.writeframes(b[i:i + passo])
            r = urllib.request.urlopen(urllib.request.Request("http://127.0.0.1:8002/separar", o.getvalue()), timeout=1800).read()
            with wave.open(io.BytesIO(r)) as w:
                sr = w.getframerate()
                partes.append(np.frombuffer(w.readframes(w.getnframes()), np.int16))
        with wave.open(voz, "wb") as w:
            w.setnchannels(1); w.setsampwidth(2); w.setframerate(sr); w.writeframes(np.concatenate(partes).tobytes())
        print(nome, round(len(b) / 88200 / 60, 1), "min", flush=True)


if __name__ == "__main__":
    main()
