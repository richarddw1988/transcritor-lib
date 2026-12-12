"""Adaptador v7: faixa PT-BR (dublagem profissional) de cada título novo (só leitura de E:\\Videos) em midias/<nome>.pt.mka
(cópia da faixa, para a transcrição da lib) e canal central (ou a média de L e R em faixa estéreo) a 44,1 kHz mono em
central/<nome>.wav (para preparar.py). Teste, fora do treino: Thunderbolts (nome com _TESTE)."""
import glob
import json
import os
import subprocess

E = r"E:\Videos"
D = r"F:\Projeto\treino-emocao-v7"


def titulos():
    t = []
    for k, arq in enumerate(sorted(glob.glob(os.path.join(E, "Trilogia - Se Beber*", "*", "*.mp4"))), 1):
        t.append((f"se_beber_{k}", arq))
    for arq in sorted(glob.glob(os.path.join(E, "Como Eu Conheci*", "*.mkv"))):
        t.append(("himym_" + arq.split("Mother.")[1][:6].lower(), arq))
    for arq in sorted(glob.glob(os.path.join(E, "Spider-Noir S01*", "*.mkv"))):
        t.append(("spider_noir_" + os.path.basename(arq).split(" ")[1].lower(), arq))
    t.append(("quarteto_fantastico", glob.glob(os.path.join(E, "Quarteto Fantástico*", "*.mkv"))[0]))
    t.append(("capitao_america", glob.glob(os.path.join(E, "Capitão.América*", "*.mkv"))[0]))
    t.append(("thunderbolts_TESTE", glob.glob(os.path.join(E, "Thunderbolts*", "*.mkv"))[0]))
    for arq in sorted(glob.glob(os.path.join(E, "Origem*", "*.mkv"))):
        t.append(("origem_" + ("s04e04" if "E04" in arq else "s04e02" if "E02" in arq else "s04e01"), arq))
    t.append(("quase_irmaos", glob.glob(os.path.join(E, "Quase Irmãos*", "*.mkv"))[0]))
    return t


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
