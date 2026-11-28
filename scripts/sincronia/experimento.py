"""Experimento de sincronia labial (LatentSync 1.5) de um vídeo dublado pela lib (medido nos 3 primeiros min do Malcolm S01E01, v21).

Etapas (cada uma guarda o resultado na pasta de trabalho e é pulada se já existe):
  preparar   -> áudios: mistura dublada, voz dublada (separador), canal central do inglês
  trechos    -> trechos de fala a partir do relatório .dublagem.json + atividade da voz dublada
  falante    -> SyncNet com o inglês original: o rosto que fala está na tela e é o maior?
  sincronizar-> LatentSync nos trechos aprovados
  medir      -> LSE-C/LSE-D antes e depois (voz dublada)
  montar     -> vídeo de 3 min em 720p com a faixa dublada
"""

import json
import os
import subprocess
import sys
import time
import urllib.request
import wave

import numpy as np

# Uso: python scripts/sincronia/experimento.py [etapas...], dentro de uma pasta de trabalho vazia (ou a de uma rodada
# anterior), com SINCRONIA_VIDEO apontando para o vídeo dublado (o .dublagem.json ao lado) e cortes.txt na pasta: os
# cortes de cena em segundos, um por linha (pts_time do ffmpeg -t 181 -i video -vf "scale=320:-2,
# select='gt(scene,0.3)',showinfo" -f null -). Precisa dos serviços separador (8002) e sincronia (8004) no ar e da GPU
# sozinha. A 1ª faixa de áudio do vídeo deve ser a dublada e a faixa 0:3, o 5.1 original (inglês).
VIDEO = os.environ["SINCRONIA_VIDEO"]
RELATORIO = VIDEO + ".dublagem.json"
TRAB = os.getcwd()
DURACAO = float(os.environ.get("SINCRONIA_SEGUNDOS", "180"))
FPS_N, FPS_D = (int(x) for x in os.environ.get("SINCRONIA_FPS", "24000/1001").split("/"))
FPS = FPS_N / FPS_D
SEPARADOR = "http://127.0.0.1:8002"
SINCRONIA = "http://127.0.0.1:8004"


def caminho(nome):
    return os.path.join(TRAB, nome)


def ffmpeg(*args):
    subprocess.run(["ffmpeg", "-v", "error", "-nostdin", "-y", *args], check=True)


def post(url, corpo, tipo="application/octet-stream", timeout=3600):
    req = urllib.request.Request(url, data=corpo, headers={"Content-Type": tipo}, method="POST")
    with urllib.request.urlopen(req, timeout=timeout) as r:
        return r.read(), dict(r.headers)


def ler_wav(caminho_wav):
    with wave.open(caminho_wav) as w:
        taxa = w.getframerate()
        dados = np.frombuffer(w.readframes(w.getnframes()), np.int16).astype(np.float32) / 32768
        if w.getnchannels() > 1:
            dados = dados.reshape(-1, w.getnchannels()).mean(axis=1)
    return dados, taxa


def preparar():
    if not os.path.exists(caminho("dub_mix.wav")):
        ffmpeg("-t", f"{DURACAO + 5}", "-i", VIDEO, "-map", "0:a:0", "-ar", "44100", "-ac", "2", caminho("dub_mix.wav"))
    if not os.path.exists(caminho("en_fc16k.wav")):
        # faixa 3 = Inglês 5.1 original; canal central = voz dos atores
        ffmpeg("-t", f"{DURACAO + 5}", "-i", VIDEO, "-map", "0:3", "-af", "pan=mono|c0=FC", "-ar", "16000",
               caminho("en_fc16k.wav"))
    if not os.path.exists(caminho("dub_voz16k.wav")):
        with open(caminho("dub_mix.wav"), "rb") as f:
            voz, _ = post(f"{SEPARADOR}/separar", f.read(), "audio/wav")
        with open(caminho("dub_voz16k.wav"), "wb") as f:
            f.write(voz)
        post(f"{SEPARADOR}/descarregar", b"")


def trechos():
    destino = caminho("trechos.json")
    if os.path.exists(destino):
        return json.load(open(destino, encoding="utf-8"))
    falas = [f for f in json.load(open(RELATORIO, encoding="utf-8")) if f["inicio"] < DURACAO]
    voz, taxa = ler_wav(caminho("dub_voz16k.wav"))
    janela = int(taxa * 0.02)
    energia = np.array([np.sqrt(np.mean(voz[i:i + janela] ** 2) + 1e-12) for i in range(0, len(voz) - janela, janela)])
    db = 20 * np.log10(energia)
    ativo = db > (np.percentile(db, 95) - 30)

    def estender(t, direcao):
        # segue a voz dublada ativa além da ponta, até 1 s
        i = int(t / 0.02)
        passos = 0
        while 0 <= i + direcao < len(ativo) and ativo[i + direcao] and passos < 50:
            i += direcao
            passos += 1
        return i * 0.02

    lista = []
    for f in falas:
        a = f["inicio"] + f["atraso"]
        b = f["fim"] + f["atraso"]
        a = min(a, estender(a, -1), f["inicio"]) - 0.25
        b = max(b, estender(b, +1), f["fim"]) + 0.25
        lista.append([max(0.0, a), min(DURACAO, b), [f["original"]], f["falante"]])
    lista.sort()
    # uma unidade por fala; onde as margens de duas falas se cruzam, corta no meio
    for i in range(1, len(lista)):
        if lista[i][0] < lista[i - 1][1]:
            meio = (lista[i - 1][1] + lista[i][0]) / 2
            lista[i - 1][1] = meio
            lista[i][0] = meio
    # e corta nos cortes de cena (o rosto muda)
    cortes = [float(x) for x in open(caminho("cortes.txt")).read().split()]
    pedacos = []
    for a, b, textos, falante in lista:
        pontos = [a] + [c for c in cortes if a < c < b] + [b]
        for x, y in zip(pontos, pontos[1:]):
            pedacos.append((x, y, textos, falante))
    resultado = []
    for a, b, textos, falante in pedacos:
        q0 = int(round(a * FPS))
        q1 = int(round(b * FPS))
        if resultado and q0 < resultado[-1]["q1"]:
            q0 = resultado[-1]["q1"]
        if q1 - q0 < 12:  # menos de 0,5 s: o SyncNet não mede e não vale a troca
            continue
        resultado.append({"id": len(resultado), "q0": q0, "q1": q1, "inicio": round(q0 / FPS, 3),
                          "fim": round(q1 / FPS, 3), "textos": textos, "falante": falante})
    json.dump(resultado, open(destino, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    return resultado


def recortar(t, audio_wav, saida, video_codec=("-c:v", "ffv1", "-level", "3")):
    """Quadros [q0, q1) do vídeo dublado + o áudio dado, com o mesmo corte de tempo."""
    if os.path.exists(saida):
        return
    inicio = t["q0"] * FPS_D / FPS_N
    n = t["q1"] - t["q0"]
    dur = n * FPS_D / FPS_N
    ffmpeg("-ss", f"{inicio - 0.001:.4f}", "-i", VIDEO, "-ss", f"{inicio:.4f}", "-t", f"{dur:.4f}", "-i", audio_wav,
           "-map", "0:v:0", "-map", "1:a:0", "-frames:v", str(n), *video_codec, "-pix_fmt", "yuv420p",
           "-c:a", "pcm_s16le", saida)


def trocar_audio(video, audio_wav, inicio, saida):
    if os.path.exists(saida):
        return
    ffmpeg("-i", video, "-ss", f"{inicio:.4f}", "-i", audio_wav, "-map", "0:v:0", "-map", "1:a:0", "-c:v", "copy",
           "-c:a", "pcm_s16le", "-shortest", saida)


def avaliar(arquivo):
    with open(arquivo, "rb") as f:
        corpo, _ = post(f"{SINCRONIA}/avaliar?min_quadros=12", f.read())
    return json.loads(corpo)["faixas"]


def main():
    etapas = sys.argv[1:] or ["preparar", "trechos", "falante", "sincronizar", "medir", "montar"]
    os.makedirs(caminho("clipes"), exist_ok=True)
    if "preparar" in etapas:
        preparar()
    lista = trechos()
    print(f"{len(lista)} trechos, {sum(t['q1'] - t['q0'] for t in lista) / FPS:.1f} s de fala")
    estado_arq = caminho("estado.json")
    estado = json.load(open(estado_arq, encoding="utf-8")) if os.path.exists(estado_arq) else {}

    def salvar():
        json.dump(estado, open(estado_arq, "w", encoding="utf-8"), ensure_ascii=False, indent=1)

    for t in lista:
        chave = str(t["id"])
        e = estado.setdefault(chave, {})
        base = caminho(os.path.join("clipes", f"t{t['id']:03d}"))
        if "falante" in etapas and "en" not in e:
            recortar(t, caminho("en_fc16k.wav"), base + ".en.mkv")
            try:
                e["en"] = avaliar(base + ".en.mkv")
            except Exception as erro:  # noqa: BLE001
                e["en"] = []
                e["erro_en"] = str(erro)
            salvar()
        if "falante" in etapas and "en" in e:
            # quem fala: rosto que o SyncNet acha em sincronia com o inglês original
            falando = [f for f in e["en"] if abs(f["deslocamento"]) <= 2 and f["lse_c"] >= 3.0]
            e["aprovado"] = bool(falando)
            if falando:
                e["alvo_x"] = max(falando, key=lambda f: f["lse_c"])["centro_x"]
            salvar()
        if "sincronizar" in etapas and "sinc" not in e and e.get("aprovado"):
            recortar(t, caminho("dub_voz16k.wav"), base + ".antes.mkv")
            with open(base + ".antes.mkv", "rb") as f:
                corpo, cab = post(f"{SINCRONIA}/sincronizar?fps={FPS_N}/{FPS_D}&borda=3&alvo_x={e['alvo_x']}", f.read())
            with open(base + ".depois_v.mkv", "wb") as f:
                f.write(corpo)
            e["sinc"] = {"segundos": float(cab["X-Segundos"]), "pico_gb": float(cab["X-Pico-GB"]),
                         "quadros": int(cab["X-Quadros"]), "com_rosto": int(cab["X-Quadros-Com-Rosto"])}
            print(t["id"], e["sinc"])
            salvar()
        if "medir" in etapas and "sinc" in e and "depois" not in e:
            trocar_audio(base + ".depois_v.mkv", caminho("dub_voz16k.wav"), t["inicio"], base + ".depois.mkv")
            e["antes"] = avaliar(base + ".antes.mkv")
            e["depois"] = avaliar(base + ".depois.mkv")
            salvar()
    if "montar" in etapas:
        montar(lista, estado)


def montar(lista, estado):
    largura, altura = 1280, 720
    tamanho = largura * altura * 3
    escala = ["-vf", f"scale={largura}:{altura}:flags=lanczos", "-f", "rawvideo", "-pix_fmt", "rgb24", "-"]
    leitor = subprocess.Popen(["ffmpeg", "-v", "error", "-nostdin", "-t", f"{DURACAO}", "-i", VIDEO, "-map", "0:v:0",
                               *escala], stdout=subprocess.PIPE)
    saida = caminho(os.path.splitext(os.path.basename(VIDEO))[0] + ".sinc.720p.mkv")
    escritor = subprocess.Popen(
        ["ffmpeg", "-v", "error", "-nostdin", "-y", "-f", "rawvideo", "-pix_fmt", "rgb24", "-s", f"{largura}x{altura}",
         "-r", f"{FPS_N}/{FPS_D}", "-i", "-", "-t", f"{DURACAO}", "-i", VIDEO, "-map", "0:v", "-map", "1:a:0",
         "-c:v", "libx264", "-crf", "18", "-preset", "medium", "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "192k",
         "-metadata:s:a:0", "language=por", "-metadata:s:a:0", "title=Português (dublado)", saida],
        stdin=subprocess.PIPE)
    trocas = {t["q0"]: t for t in lista if "sinc" in estado.get(str(t["id"]), {})}
    n = 0
    while True:
        quadro = leitor.stdout.read(tamanho)
        if len(quadro) < tamanho:
            break
        if n in trocas:
            t = trocas[n]
            clipe = caminho(os.path.join("clipes", f"t{t['id']:03d}.depois_v.mkv"))
            sub = subprocess.Popen(["ffmpeg", "-v", "error", "-nostdin", "-i", clipe, *escala], stdout=subprocess.PIPE)
            for k in range(t["q1"] - t["q0"]):
                if k > 0:
                    quadro = leitor.stdout.read(tamanho)
                    if len(quadro) < tamanho:
                        break
                novo = sub.stdout.read(tamanho)
                escritor.stdin.write(novo if len(novo) == tamanho else quadro)
                n += 1
            sub.stdout.close()
            sub.wait()
            continue
        escritor.stdin.write(quadro)
        n += 1
    escritor.stdin.close()
    escritor.wait()
    leitor.wait()
    print("montado:", saida, n, "quadros")


if __name__ == "__main__":
    t0 = time.time()
    main()
    print(f"{time.time() - t0:.1f} s")
