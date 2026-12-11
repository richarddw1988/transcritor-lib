"""Voz separada (serviço separador, Demucs) do canal central em inglês de cada título, 16 kHz, em pedaços de 5 min.
Faixa estéreo: média de L e R. E:\\Videos: só as pastas que o usuário autorizou (2026-12-03)."""
import glob, io, os, subprocess, sys, urllib.request, wave
import numpy as np
V = r"F:\Projeto\transcritor-lib\dados\videos"
E = r"E:\Videos"


def um(padrao):
    return sorted(glob.glob(os.path.join(E, padrao)))[0]


# nome: (arquivo, índice da faixa em inglês)
T = {"malcolm_e01": (os.path.join(V, "Malcolm - A Vida Continua Injusta S01E01 WEB-DL 1080p x264 DUAL 5.1.mkv"), 2),
     "malcolm_e02": (os.path.join(V, "Malcolm - A Vida Continua Injusta S01E02 WEB-DL 1080p x264 DUAL 5.1.mkv"), 2),
     "malcolm_e03": (os.path.join(V, "Malcolm - A Vida Continua Injusta S01E03 WEB-DL 1080p x264 DUAL 5.1.mkv"), 2),
     "malcolm_e04": (os.path.join(V, "Malcolm - A Vida Continua Injusta S01E04 WEB-DL 1080p x264 DUAL 5.1.mkv"), 2),
     "mortal_kombat2": (os.path.join(V, "Mortal Kombat 2 2026 WEB-DL 1080p x264 DUAL 5.1.mkv"), 2),
     "sorveteiro": (os.path.join(V, "O.Sorveteiro.2026.1080p.WEB-DL.DUAL.5.1.mkv"), 2),
     "derry_e00": (os.path.join(V, "IT Welcome to Derry S00E01 1080p AMZN WEB-DL DDP5 1 H 264 DUAL-BiOMA.mkv"), 2),
     "superman": (os.path.join(V, "Superman.2025.1080p.WEB-DL.DUAL.5.1.mkv"), 2),
     "quando_o_ceu": (os.path.join(V, "Quando.o.Céu.se.Engana.2025.1080p.WEB-DL.DUAL.5.1.mkv"), 2),
     "truque_de_mestre3": (os.path.join(V, "Truque.de.Mestre.O.3.Ato.2025.WEB-DL.1080p.x264.DUAL.5.1-SF.mkv"), 2),
     "capitao_america": (um("Capitão.América*/*.mkv"), 2),
     "origem_s04e02": (um("Origem.S04E01-02*/*E02*.mkv"), 2),
     "origem_s04e04": (um("Origem S04E04*/*.mkv"), 2),
     "quase_irmaos": (um("Quase Irmãos*/*.mkv"), 2),
     "lugar_silencioso": (um("Um Lugar Silencioso 2018*/Um.Lugar*.mkv"), 2),
     "lugar_silencioso_dia_um": (um("Um.Lugar.Silencioso.Dia.Um*/*.mkv"), 3),
     "silent_hill_regresso": (um("Terror.em.Silent.Hill*/*.mkv"), 2)}
for k, arq in enumerate(sorted(glob.glob(os.path.join(E, "Trilogia - Se Beber*", "*", "*.mp4"))), 1):
    T[f"se_beber_{k}"] = (arq, 2)

PASTA = r"F:\Projeto\transcritor-lib\dados\treinos\deteccao\risada\voz"
os.makedirs(PASTA, exist_ok=True)
for nome, (arq, faixa) in T.items():
    saida = os.path.join(PASTA, nome + ".wav")
    if os.path.exists(saida): continue
    canais = int(subprocess.run(["ffprobe", "-v", "error", "-select_streams", str(faixa), "-show_entries",
                                 "stream=channels", "-of", "csv=p=0", arq], capture_output=True, text=True).stdout.strip().split(",")[0] or 2)
    filtro = "pan=mono|c0=FC" if canais >= 6 else "pan=mono|c0=0.5*c0+0.5*c1"
    b = subprocess.run(["ffmpeg", "-v", "error", "-i", arq, "-map", f"0:{faixa}", "-af", filtro, "-ar", "44100", "-f", "s16le", "-"],
                       capture_output=True, check=True).stdout
    partes, passo = [], 44100 * 2 * 300
    for i in range(0, len(b), passo):
        o = io.BytesIO()
        with wave.open(o, "wb") as w:
            w.setnchannels(1); w.setsampwidth(2); w.setframerate(44100); w.writeframes(b[i:i + passo])
        r = urllib.request.urlopen(urllib.request.Request("http://127.0.0.1:8002/separar", o.getvalue()), timeout=1800).read()
        with wave.open(io.BytesIO(r)) as w:
            sr = w.getframerate(); partes.append(np.frombuffer(w.readframes(w.getnframes()), np.int16))
    with wave.open(saida + ".parcial", "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(sr); w.writeframes(np.concatenate(partes).tobytes())
    os.replace(saida + ".parcial", saida)
    print(nome, canais, sr, flush=True)
