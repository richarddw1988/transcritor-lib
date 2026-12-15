"""Prova de ouvido para um modelo hospedado que recebe áudio (API de teste da NVIDIA, formato OpenAI).

uso (da raiz): .venv-medidas\\Scripts\\python .claude/skills/avaliar-dublagem/scripts/ouvinte_nvidia.py [--modelo ID] [--pensar]
         [--cache respostas.jsonl] [--dados dados]

Antes de deixar um modelo julgar a dublagem, ele responde pares cuja resposta já se sabe, cada par nas duas ordens:
  raiva     mesma pessoa, raiva x neutro (emoUERJ, 20 pares)
  sussurro  sussurro x voz plena (pacote teste_ouvido_sussurro, 20 pares)
  real      dublador x voz gerada na mesma frase (pacotes derry_sussurro_humano e _treino, 18 pares)
  ator      qual dublagem segue o ator: profissional x v17 com curva (Derry e Superman, 30 falas); a resposta tomada como
            certa é a profissional
Leia "firme": pares em que ele manteve a escolha com a ordem trocada, e quantos deles estão certos. Acerto perto de 0,50
com "disse a 1a" perto de 0 ou 1 é viés de posição. Só vale como juiz do que passar daqui (docs/modelos.md).

Chave: variável de usuário do Windows NVIDIA_API_KEY_TRANSCRITOR_LIB (nunca no Git). O áudio SAI da máquina e a NVIDIA
pode usá-lo para melhorar produtos (termos do teste, 3.3); uso só de avaliação (1.4), nada de rótulo de treino.
Peça a resposta em texto com "FINAL: x": com um modelo de JSON no pedido, o Nemotron Omni copiava o exemplo ("A|B")."""
import argparse
import base64
import glob
import io
import json
import os
import random
import re
import subprocess
import threading
import time
import urllib.error
import urllib.request
import wave
from concurrent.futures import ThreadPoolExecutor

import numpy as np

URL = "https://integrate.api.nvidia.com/v1/chat/completions"
NOME = "NVIDIA_API_KEY_TRANSCRITOR_LIB"
POR_MINUTO = 30  # acima disso a API responde 429
SR = 16000
FIM = (" Describe in one sentence how each one sounds. Then finish with a last line that says FINAL: first or"
       " FINAL: second.")
DOIS = "This audio has two clips separated by one second of silence. "
PERGUNTAS = {
    "raiva": DOIS + "Which clip is spoken with more anger and vocal energy?",
    "sussurro": DOIS + "Which clip is whispered (only air, vocal folds not vibrating)?",
    "real": "This audio has the same sentence twice, separated by one second of silence. One clip is a real human voice"
            " actor, the other is computer-generated speech. Which one is the real human?",
    "ator": "This audio has three clips separated by one second of silence: an actor in English, then the first and the"
            " second Brazilian Portuguese dub of that same line. Judge only the performance: emotion, energy, rhythm,"
            " intonation. Which dub follows the actor's performance better?"}
_trava, _proxima = threading.Lock(), [0.0]


def chave_api():
    if os.environ.get(NOME):
        return os.environ[NOME]
    import winreg
    with winreg.OpenKey(winreg.HKEY_CURRENT_USER, "Environment") as k:
        return winreg.QueryValueEx(k, NOME)[0]


def ler(arq, ini=None, fim=None):
    """Trecho mono 16 kHz em float, com o volume igualado (o volume da gravação não pode dar a resposta)."""
    if arq.endswith(".pcm"):  # s16le 16 kHz mono (separar_voz.py)
        m = np.memmap(arq, np.int16, "r")
        x = np.asarray(m[int((ini or 0) * SR):int(fim * SR) if fim else None], np.float32) / 32768
    else:
        c = ["ffmpeg", "-v", "error"] + (["-ss", str(ini)] if ini else []) + (["-to", str(fim)] if fim else [])
        b = subprocess.run(c + ["-i", arq, "-ac", "1", "-ar", str(SR), "-f", "s16le", "pipe:1"], capture_output=True, check=True)
        x = np.frombuffer(b.stdout, np.int16).astype(np.float32) / 32768
    x = x * 0.08 / (float(np.sqrt(np.mean(x ** 2))) or 1)
    return x / max(1, np.abs(x).max() / 0.98)


def wav64(x):
    b = io.BytesIO()
    with wave.open(b, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes((np.clip(x, -1, 1) * 32767).astype(np.int16).tobytes())
    return base64.b64encode(b.getvalue()).decode()


def perguntar(modelo, audio, pergunta, pensar=False, tentativas=6):
    """{"final": palavra depois de FINAL:, "texto": resposta} ou {"_erro": motivo}."""
    d = {"model": modelo, "max_tokens": 4000, "temperature": 0, "chat_template_kwargs": {"enable_thinking": pensar},
         "messages": [{"role": "user", "content": [
             {"type": "input_audio", "input_audio": {"data": wav64(audio), "format": "wav"}}, {"type": "text", "text": pergunta}]}]}
    corpo, erro = json.dumps(d).encode(), ""
    for n in range(tentativas):
        with _trava:
            espera = max(0.0, _proxima[0] - time.time())
            _proxima[0] = max(time.time(), _proxima[0]) + 60 / POR_MINUTO
        time.sleep(espera)
        try:
            r = urllib.request.Request(URL, corpo, {"Authorization": "Bearer " + chave_api(), "Content-Type": "application/json"})
            with urllib.request.urlopen(r, timeout=180) as s:
                t = (json.load(s)["choices"][0]["message"].get("content") or "").split("</think>")[-1]
            m = re.findall(r"FINAL\W*([A-Za-z0-9]+)", t)
            if m:
                return {"final": m[-1].lower(), "texto": t.strip()}
            erro = "sem FINAL: " + t[:200]
        except urllib.error.HTTPError as e:
            erro = f"HTTP {e.code} " + e.read()[:200].decode("utf-8", "replace")
            if e.code in (400, 401, 403, 404, 422):  # recusa do serviço: não insistir
                break
        except (OSError, ValueError) as e:
            erro = repr(e)[:200]
        time.sleep(min(60, 4 * 2 ** n))
    return {"_erro": erro}


def rodar(tarefas, cache, modelo, pensar):
    """tarefas: {id: função que devolve (áudio, pergunta)}. Retoma das respostas já gravadas em `cache`."""
    feito = {}
    if os.path.exists(cache):
        with open(cache, encoding="utf-8") as s:
            feito = {r["id"]: r["r"] for r in map(json.loads, s) if "_erro" not in r["r"]}

    def um(i):
        r = perguntar(modelo, *tarefas[i](), pensar)
        with _trava, open(cache, "a", encoding="utf-8") as s:
            s.write(json.dumps({"id": i, "r": r}, ensure_ascii=False) + "\n")
        feito[i] = r

    with ThreadPoolExecutor(3) as x:
        list(x.map(um, [i for i in tarefas if i not in feito]))
    erros = [feito[i]["_erro"] for i in tarefas if "_erro" in feito[i]]
    print(f"{len(tarefas)} pedidos, {len(erros)} com erro", *erros[:3], flush=True)
    return {i: feito[i] for i in tarefas}


def tempos(md):
    """{trecho: (início, fim)} da 1ª vez que cada trecho toca no mp3 do pacote."""
    s = lambda t: int(t.split(":")[0]) * 60 + float(t.split(":")[1])  # noqa: E731
    with open(md, encoding="utf-8") as a:
        return {m[0]: (s(m[1]), s(m[2])) for m in re.findall(r"^\| (\d\d) \| ([\d:.]+)–([\d:.]+) \|", a.read(), re.M)}


def abrir(arq):
    with open(arq, encoding="utf-8-sig") as a:
        return json.load(a)


def montar(dados):
    """(tarefas, gabarito) dos pares; semente fixa, para dois modelos responderem os mesmos."""
    rd, tarefas, certo = random.Random(7), {}, {}

    def par(tipo, nome, bom, outro, antes=None):
        for ordem in ("ab", "ba"):
            i = f"{tipo}{nome}|{ordem}"
            certo[i] = "first" if ordem == "ab" else "second"

            def pedido(ordem=ordem):
                x, y, z = ler(*bom), ler(*outro), np.zeros(SR, np.float32)
                x, y = (x, y) if ordem == "ab" else (y, x)
                return np.concatenate(([ler(*antes), z] if antes else []) + [x, z, y]), PERGUNTAS[tipo] + FIM
            tarefas[i] = pedido

    f = sorted(glob.glob(f"{dados}/conjuntos/emocao/emouerj/emoUERJ/*.wav"))
    n = os.path.basename
    for k in range(20):
        a = rd.choice([x for x in f if n(x)[3] == "a"])
        par("raiva", k, (a,), (rd.choice([x for x in f if n(x)[:3] == n(a)[:3] and n(x)[3] == "n"]),))
    pac = f"{dados}/escuta-para-ia"
    auto = f"{dados}/testes/autocorrecao"
    trecho = lambda p, t, k: (f"{pac}/{p}/{p}.mp3", *t[k])  # noqa: E731
    p, ch = "teste_ouvido_sussurro", abrir(f"{auto}/teste-ouvido/chave.json")
    t = tempos(f"{pac}/{p}/{p}.md")
    ar, plena = [k for k in ch if ch[k]["praat"] < .15], [k for k in ch if ch[k]["praat"] > .7]
    for k in range(20):
        a, b = rd.choice(ar), rd.choice(plena)
        par("sussurro", k, trecho(p, t, a), trecho(p, t, b))
    for nome, p, arq in (("humano", "derry_sussurro_humano", "chave3"), ("treino", "derry_sussurro_treino", "chave4")):
        t, ch = tempos(f"{pac}/{p}/{p}.md"), abrir(f"{auto}/so-ar/{arq}.json")
        for h in [k for k in ch if ch[k]["versao"] == "prof"]:
            g = [k for k in ch if ch[k]["versao"] != "prof" and ch[k]["t"] == ch[h]["t"]]
            if g:
                par("real", f"-{nome}{h}", trecho(p, t, h), trecho(p, t, rd.choice(g)))
    falas = []
    for tit in ("derry_10min", "superman_10min"):
        base = f"{dados}/conjuntos/referencias/{tit}"
        for i, x in enumerate(abrir(f"{base}/v28e/{tit}.v28e.pt.revisar.mkv.dublagem.json")):
            if x.get("falante") is not None and x["fim"] - x["inicio"] >= 1:
                falas.append((f"-{tit[:2]}{i}", base, x["inicio"], x["fim"]))
    rd.shuffle(falas)
    for nome, base, ini, fim in falas[:30]:
        voz = lambda v: (f"{base}/medir/voz_{v}.pcm", ini, fim)  # noqa: E731
        par("ator", nome, voz("profissional"), voz("atual"), voz("original"))
    return tarefas, certo


def main():
    a = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    a.add_argument("--modelo", default="nvidia/nemotron-3-nano-omni-30b-a3b-reasoning")
    a.add_argument("--pensar", action="store_true", help="liga o raciocínio")
    a.add_argument("--dados", default="dados")
    a.add_argument("--cache", help="respostas (padrão: dados/testes/avaliador-nvidia/<modelo>[.pensar].jsonl)")
    o = a.parse_args()
    cache = o.cache or f"{o.dados}/testes/avaliador-nvidia/{o.modelo.split('/')[-1]}{'.pensar' if o.pensar else ''}.jsonl"
    os.makedirs(os.path.dirname(os.path.abspath(cache)), exist_ok=True)
    tarefas, certo = montar(o.dados)
    r = rodar(tarefas, cache, o.modelo, o.pensar)
    ok = lambda k: r[k].get("final") == certo[k]  # noqa: E731
    for tipo in PERGUNTAS:
        ids = [k for k in tarefas if k.startswith(tipo)]
        v = [k for k in ids if r[k].get("final") in ("first", "second")]
        pares = sorted({k.split("|")[0] for k in ids})
        firmes = [x for x in pares if f"{x}|ab" in v and f"{x}|ba" in v and ok(f"{x}|ab") == ok(f"{x}|ba")]
        if v:
            print(f"{tipo:9} acerto {np.mean([ok(k) for k in v]):.2f} ({len(v)}/{len(ids)} respostas válidas)"
                  f" | disse a 1a em {np.mean([r[k]['final'] == 'first' for k in v]):.2f}"
                  f" | firme {len(firmes)}/{len(pares)}, certos {sum(ok(f'{x}|ab') for x in firmes)}")
        else:
            print(f"{tipo:9} sem resposta válida")


if __name__ == "__main__":
    main()
