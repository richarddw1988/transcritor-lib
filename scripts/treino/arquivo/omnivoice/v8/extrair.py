"""Adaptador v8 (filmes de sussurro e medo; leitura só das pastas de E:\Videos que o usuário autorizou em 2026-12-03): faixa PT-BR (dublagem profissional) de cada título novo (só leitura de E:\\Videos) em midias/<nome>.pt.mka
(cópia da faixa, para a transcrição da lib) e canal central (ou a média de L e R em faixa estéreo) a 44,1 kHz mono em
central/<nome>.wav (para preparar.py)."""
import glob
import json
import os
import subprocess

E = r"E:\Videos"
D = r"F:\Projeto\transcritor-lib\dados\treinos\omnivoice\v8"


def titulos():
    return [("lugar_silencioso", glob.glob(os.path.join(E, "Um Lugar Silencioso 2018*", "Um.Lugar*.mkv"))[0]),
            ("lugar_silencioso_dia_um", glob.glob(os.path.join(E, "Um.Lugar.Silencioso.Dia.Um*", "*.mkv"))[0]),
            ("silent_hill_regresso", glob.glob(os.path.join(E, "Terror.em.Silent.Hill*", "*.mkv"))[0])]


def faixa_pt(arq):
    r = subprocess.run(["ffprobe", "-v", "error", "-select_streams", "a", "-show_entries", "stream=index,channels:stream_tags=language",
                        "-of", "json", arq], capture_output=True, text=True)
    s = json.loads(r.stdout)["streams"]
    return next((x for x in s if x.get("tags", {}).get("language", "").startswith("por")), s[0])


def main():
    os.makedirs(os.path.join(D, "midias"), exist_ok=True)
    os.makedirs(os.path.join(D, "central"), exist_ok=True)
    for nome, arq in titulos():
        f = faixa_pt(arq)
        mka = os.path.join(D, "midias", f"{nome}.pt.mka")
        if not os.path.exists(mka):
            subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", arq, "-map", f"0:{f['index']}", "-c", "copy", mka], check=True)
        wav = os.path.join(D, "central", f"{nome}.wav")
        if not os.path.exists(wav):
            filtro = "pan=mono|c0=FC" if (f.get("channels") or 2) >= 6 else "pan=mono|c0=0.5*c0+0.5*c1"
            subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", arq, "-map", f"0:{f['index']}", "-af", filtro, "-ar", "44100",
                            "-c:a", "pcm_s16le", wav], check=True)
        print(nome, f.get("channels"), flush=True)


if __name__ == "__main__":
    main()
