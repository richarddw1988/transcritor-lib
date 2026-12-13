"""Juiz automático da voz dublada contra o ator, para rodar ANTES de mandar qualquer coisa para o usuário ouvir.

1) Barreira (`barreira`): reprova a geração (gere outra semente) se
   - o Whisper da lib (Speaches, porta 8000) ouvir palavra a mais (vazamento do texto da referência: o OmniVoice
     continua falando o texto da amostra quando sobra duração), palavra a menos ou o fim cortado;
   - o gênero da voz (detector do dublador, /impressao) não for o do personagem;
   - houver estalos (saltos de amostra > 0,3) ou saturação (pico a −0,5 dBFS ou mais, ou 3+ amostras cortadas);
   - a voz sair falhada (HNR bem abaixo / jitter bem acima da referência);
   - a fala sair atropelada (sílabas por segundo), com pausa longa no meio (> 0,7 s) ou picotada (silêncio ≥ 0,25 s
     onde o texto não tem pontuação). Silêncio medido pela energia: o Whisper estica as palavras sobre o silêncio e a
     pausa entre os tempos dele dá 0 (assim a v37 do 8:12b, cortada em dois pedaços, passou na v40).
   Aviso, sem reprovar: `pausas_faltando` (pausa do ator de 0,2 s ou mais sem silêncio na voz a até 1 palavra do
   mesmo lugar; o ator pela energia relativa, `pausas_do_ator`).
2) Nota de interpretação (`nota`), palavra a palavra contra o ator em inglês (palavras mapeadas pela posição relativa no
   tempo): a nota é o r do tom por palavra (0 a 1), a única parte que seguiu as escolhas do usuário (2026-12-09);
   as outras partes (volume, pico, ênfase, velocidade, faixa) vêm junto, sem peso.

Precisa do Speaches (docker start speaches) e, para o gênero, do dublador (porta 8003). Dependências: .venv-medidas
(parselmouth, numpy). Uso como módulo (ver dados/testes/entonacao/validar_juiz.py e gerar_v40.py).

3) Bancadas de números (sem escuta) também passam pela barreira: `bancada(x, sr, texto, texto_referencia)` dá
   {"aprovada", "problemas"} por voz; a média da bancada é só das aprovadas, com o número de reprovadas ao lado (uma
   voz com vazamento ou picote distorce faixa de tom, pausa e destaque). Conferido por checar_scripts.py.
"""
import difflib
import io
import json
import os
import re
import subprocess
import tempfile
import time
import unicodedata
import urllib.request
import wave

import numpy as np

SPEACHES = "http://127.0.0.1:8000"
DUBLADOR = "http://127.0.0.1:8003"
MODELO_WHISPER = "Systran/faster-whisper-large-v3"
SALTO, MAX_SALTOS = 0.3, 25  # grito tem frente de onda íngreme; o PSOLA e o fim picotado passam de 60
MAX_SILABAS_S = 8.0  # fala corrida em PT fica em 5-7
PAUSA_MAX = 0.7  # s de silêncio no meio da fala (medido pela energia: o Whisper estica as palavras sobre o silêncio)
PICOTE_MIN = 0.25  # s de silêncio no meio da fala onde o texto não tem pontuação = fala picotada
SILENCIO_DB = 40  # dB abaixo do pico = silêncio
# Nota = r do tom por palavra contra o ator (2026-12-09): nas escolhas do usuário foi a única parte acima do acaso
# (v40-v48: 10 de 15, acaso 4,8; v38/v39, fora da escolha da regra: 6 de 10 entre as aprovadas, a nota antiga 5).
# As outras partes continuam medidas e devolvidas, sem peso. Pesos antigos: tom 0,3, volume 0,1, pico/ênfase/
# velocidade/faixa 0,15 (6 de 15).
PESOS = {"r_tom": 1.0}
PICO_MAX_DB = -0.5  # pico a partir disto (dBFS) é saturação: o v16 chegou a 0 dBFS na 4:18a com estalos
QUEDA_SECA = 25  # ms de -6 a -20 dB do normal da voz no fim; abaixo disto ficam 0 a 4% das falas profissionais (2026-12-13)
CORTADAS_MAX = 3  # amostras a 0,98 ou mais (cortadas no limite)
PAUSA_ATOR_MIN = 0.2  # s: pausa do ator que a voz precisa ter (4:18a "Dexter with her, | and": 0,23 s)
PAUSA_VOZ_MIN = 0.12  # s de silêncio (energia) que contam como pausa na voz


# ---------------------------------------------------------------- áudio
def wav_bytes(x, sr):
    o = io.BytesIO(); w = wave.open(o, "wb"); w.setnchannels(1); w.setsampwidth(2); w.setframerate(sr)
    w.writeframes((np.clip(x, -1, 1) * 32767).astype(np.int16).tobytes()); w.close(); return o.getvalue()


def ler_wav(caminho):
    with wave.open(caminho) as w:
        sr = w.getframerate()
        x = np.frombuffer(w.readframes(w.getnframes()), np.int16).astype(np.float64) / 32768
        if w.getnchannels() > 1:
            x = x.reshape(-1, w.getnchannels()).mean(1)
    return x, sr


# ---------------------------------------------------------------- texto
def normalizar(t):
    t = unicodedata.normalize("NFD", t.lower())
    t = "".join(c for c in t if unicodedata.category(c) != "Mn")
    t = re.sub(r"[\^][+-]\d|\*", " ", t)  # marcas do v11
    return re.findall(r"[a-z0-9]+", t)


def silabas(palavras):
    return sum(max(1, len(re.findall(r"[aeiouy]+", p))) for p in palavras)


def transcrever(x, sr, idioma="pt"):
    """Palavras ouvidas pelo Whisper da lib: [{"texto", "inicio", "fim"}]."""
    with tempfile.NamedTemporaryFile(suffix=".wav", delete=False) as f:
        f.write(wav_bytes(x, sr)); nome = f.name
    try:
        for tentativa in range(30):  # Speaches recém-ligado devolve vazio/erro até carregar o Whisper
            r = subprocess.run(["curl", "-s", f"{SPEACHES}/v1/audio/transcriptions", "-F", f"file=@{nome}",
                                "-F", f"model={MODELO_WHISPER}", "-F", f"language={idioma}", "-F", "response_format=verbose_json",
                                "-F", "timestamp_granularities[]=word", "-F", "temperature=0"],
                               capture_output=True, timeout=600)
            try:
                j = json.loads(r.stdout.decode("utf-8"))
                if "words" in j or "text" in j:
                    break
            except ValueError:
                pass
            if tentativa == 29:
                raise RuntimeError(f"Speaches não transcreveu: {r.stdout[:200]!r}")
            time.sleep(10)
    finally:
        os.unlink(nome)
    return [{"texto": w["word"].strip(), "inicio": w["start"], "fim": w["end"]} for w in j.get("words", [])]


def conferir_texto(pedido, ouvido, texto_referencia=""):
    """Compara palavra a palavra. Devolve (problemas, alinhamento) — número escrito por extenso conta como o número."""
    a, b = normalizar(pedido), normalizar(" ".join(w["texto"] for w in ouvido))
    sm = difflib.SequenceMatcher(None, a, b, autojunk=False)
    a_mais, a_menos = [], []
    for op, i1, i2, j1, j2 in sm.get_opcodes():
        if op == "equal":
            continue
        pa, pb = a[i1:i2], b[j1:j2]
        if any(p.isdigit() for p in pa) or any(p.isdigit() for p in pb):
            continue  # "2015" x "dois mil e quinze"
        if op == "replace" and len(pa) == len(pb):
            parecidas = [difflib.SequenceMatcher(None, x, y).ratio() >= 0.6 for x, y in zip(pa, pb)]
            pa = [x for x, ok in zip(pa, parecidas) if not ok]; pb = [y for y, ok in zip(pb, parecidas) if not ok]
        a_menos += pa; a_mais += pb
    problemas = []
    ref = set(normalizar(texto_referencia)) - set(a)
    vazou = [p for p in a_mais if p in ref and len(p) > 2]
    if vazou:
        problemas.append(f"vazou o texto da referência: {' '.join(vazou)}")
    if len(a_mais) - len(vazou) >= 2:
        problemas.append(f"palavras a mais: {' '.join(p for p in a_mais if p not in vazou)}")
    if a_menos:
        fim = a[-2:]
        if any(p in a_menos for p in fim[-1:]):
            problemas.append(f"fim cortado (falta '{a[-1]}')")
        if len(a_menos) >= 2 or not any(p in a_menos for p in fim[-1:]):
            problemas.append(f"palavras a menos: {' '.join(a_menos)}")
    return problemas, {"pedido": a, "ouvido": b, "a_mais": a_mais, "a_menos": a_menos}


# ---------------------------------------------------------------- barreira
def queda_final(x, sr, isolada=True):
    """ms que a voz leva, no fim, para cair de 6 a 20 dB abaixo da mediana dela (quadros de 10 ms a cada 5 ms); None se
    não cai. Mesma conta da lib (VozGerada.QuedaFinal). isolada: depois do áudio só há silêncio."""
    h = sr // 200; x = np.append(x, np.zeros(10 * h)) if isolada else np.asarray(x)
    c = np.concatenate([[0.0], np.cumsum(x ** 2)]); i = np.arange(0, len(x) - 2 * h, h)
    if len(i) < 10:
        return None
    d = 10 * np.log10(np.maximum(c[i + 2 * h] - c[i], 0) / (2 * h) + 1e-18); m = np.median(d[d > d.max() - 30])
    alto = int(np.where(d > m - 6)[0][-1]); baixo = np.where(d[alto:] < m - 20)[0]
    return int(baixo[0]) * 5 if len(baixo) else None


def silencios(x, sr):
    """Silêncios no meio da fala, pela energia em quadros de 5 ms: [(início s, duração s)] com ≥ 0,15 s abaixo de
    SILENCIO_DB do pico entre o primeiro e o último quadro com voz (> pico − 30 dB)."""
    q = int(0.005 * sr); n = len(x) // q
    if n < 4:
        return []
    db = 20 * np.log10(np.sqrt((x[: n * q].reshape(n, q) ** 2).mean(1)) + 1e-9); db -= db.max()
    voz = np.where(db > -30)[0]
    if len(voz) < 2:
        return []
    baixo = db[voz[0]:voz[-1]] < -SILENCIO_DB
    saida, i = [], 0
    while i < len(baixo):
        if baixo[i]:
            j = i
            while j < len(baixo) and baixo[j]:
                j += 1
            if (j - i) * q / sr >= 0.15:
                saida.append(((voz[0] + i) * q / sr, (j - i) * q / sr))
            i = j
        else:
            i += 1
    return saida


def _pontuado_antes(t, ouvido, pedido):
    """O texto tem pontuação (vírgula, ponto, travessão...) no ponto do tempo t? Pela palavra do Whisper que acaba antes
    de t e pela mesma posição no texto pedido (alinhado pelo difflib)."""
    k = sum(1 for w in ouvido if (w["inicio"] + w["fim"]) / 2 < t)  # palavras ouvidas antes do silêncio
    if k == 0 or k >= len(ouvido):
        return True  # borda: não é meio de fala
    if re.search(r"[,.;:!?…\-—]$", ouvido[k - 1]["texto"]):
        return True
    brutas = pedido.split()
    norm = [" ".join(normalizar(b)) for b in brutas]
    ouv = [" ".join(normalizar(w["texto"])) for w in ouvido]
    sm = difflib.SequenceMatcher(None, norm, ouv, autojunk=False)
    for a, b, tam in sm.get_matching_blocks():
        if b <= k - 1 < b + tam:
            return bool(re.search(r"[,.;:!?…\-—]$", brutas[a + (k - 1 - b)]))
    return False


def _vizinhas(t, ouvido):
    k = sum(1 for w in ouvido if (w["inicio"] + w["fim"]) / 2 < t)
    return " ".join(w["texto"] for w in ouvido[max(0, k - 1):k + 1])


def impressao(x, sr):
    q = urllib.request.Request(f"{DUBLADOR}/impressao", data=wav_bytes(x, sr), method="POST")
    return json.loads(urllib.request.urlopen(q, timeout=300).read())


def barreira(x, sr, pedido, genero=None, texto_referencia="", ref_qualidade=None, ouvido=None, janela=None, pausas_ator=None):
    """Problemas que reprovam a voz (lista vazia = passou) e as medidas. genero: "homem"/"mulher" ou None.
    ref_qualidade: voz_praat.medidas da referência (hnr_db, jitter). ouvido: transcrição já feita (senão transcreve).
    pausas_ator: pausas_relativas() da fala do ator/profissional: silêncio da voz perto (±0,12 da fala) de uma pausa
    do ator, até 1,5 x a dele + 0,2 s, é interpretação e não picote."""
    import voz_praat

    ouvido = transcrever(x, sr) if ouvido is None else ouvido
    problemas, alinh = conferir_texto(pedido, ouvido, texto_referencia)
    med = {"ouvido": " ".join(w["texto"] for w in ouvido)}
    saltos = int(np.sum(np.abs(np.diff(x)) > SALTO)); pico = float(np.abs(x).max())
    med.update(saltos=saltos, pico=round(pico, 3))
    if saltos > MAX_SALTOS:
        problemas.append(f"{saltos} estalos")
    cortadas = int(np.sum(np.abs(x) >= 0.98)); med["cortadas"] = cortadas
    if 20 * np.log10(pico + 1e-9) >= PICO_MAX_DB or cortadas >= CORTADAS_MAX:
        problemas.append(f"saturada (pico {20 * np.log10(pico + 1e-9):.1f} dBFS, {cortadas} amostras cortadas)")
    # fim seco: a voz ainda alta nos últimos 30 ms (cortada no meio da palavra)
    q = int(0.03 * sr); fim_db = 20 * np.log10(np.sqrt(np.mean(x[-q:] ** 2)) + 1e-9) - 20 * np.log10(pico + 1e-9)
    med["fim_db"] = round(float(fim_db), 1)
    if fim_db > -18:
        problemas.append(f"termina seco ({fim_db:.0f} dB do pico nos últimos 30 ms)")
    # fim abrupto: a última sílaba (fala sem "!") fica no volume normal da voz até sumir, em vez de cair (corte no meio
    # da vogal que o "termina seco" não pega quando os últimos 10-20 ms já caíram; MOSS v48 3:46 "fluentemente.")
    q10 = int(0.01 * sr); nq = len(x) // q10
    if nq > 20:
        d10 = 20 * np.log10(np.sqrt((x[: nq * q10].reshape(nq, q10) ** 2).mean(1)) + 1e-9)
        ult = int(np.where(d10 > d10.max() - 40)[0][-1])
        if ult >= 10:
            fim_rel = float(d10[ult - 8:ult - 2].mean() - np.median(d10[d10 > d10.max() - 30]))
            med["fim_rel"] = round(fim_rel, 1)
            if fim_rel > -4 and not pedido.rstrip().endswith("!"):
                problemas.append(f"fim abrupto (última sílaba a {fim_rel:.0f} dB do normal da voz até sumir)")
    queda = queda_final(x, sr); med["queda_ms"] = queda
    if queda is not None and queda < QUEDA_SECA and not pedido.rstrip().endswith("!"):
        problemas.append(f"fim seco (a voz some em {queda} ms)")
    if ouvido:
        dur = ouvido[-1]["fim"] - ouvido[0]["inicio"]
        sps = silabas(alinh["pedido"]) / max(dur, 0.3)
        sil = silencios(x, sr)
        med.update(silabas_s=round(sps, 1), maior_pausa=round(max((d for _, d in sil), default=0), 2),
                   silencios=[[round(t, 2), round(d, 2)] for t, d in sil])
        if sps > MAX_SILABAS_S:
            problemas.append(f"atropelada ({sps:.1f} sílabas/s)")
        ini, fim = ouvido[0]["inicio"], max(ouvido[-1]["fim"], ouvido[0]["inicio"] + 0.3)
        for t, d in sil:
            pos = (t + d / 2 - ini) / (fim - ini)
            if any(abs(pos - pa) <= 0.12 and d <= 1.5 * da + 0.2 for pa, da in (pausas_ator or [])):
                continue
            if d > PAUSA_MAX:
                problemas.append(f"pausa de {d:.1f} s no meio ({t:.1f} s, '{_vizinhas(t + d / 2, ouvido)}')")
            elif d >= PICOTE_MIN and not _pontuado_antes(t + d / 2, ouvido, pedido):
                problemas.append(f"picotada: silêncio de {d:.2f} s sem pontuação ({t:.1f} s, '{_vizinhas(t + d / 2, ouvido)}')")
        # pausa do ator que a voz não fez: só aviso (reprovar tiraria 4 das 15 vozes escolhidas nas páginas v40-v48;
        # a ordem das palavras EN e PT difere e a posição relativa erra, como no 3:46 "loud, | I")
        if pausas_ator:
            med["pausas_faltando"] = pausas_faltando(x, sr, ouvido, pausas_ator)
    if janela and len(x) / sr > 1.2 * janela:
        problemas.append(f"longa demais ({len(x) / sr:.1f} s para {janela:.1f} s)")
    q_ = voz_praat.medidas(x, sr)
    med.update(hnr=q_["hnr_db"], jitter=q_["jitter"])
    if ref_qualidade and q_["hnr_db"] is not None and ref_qualidade.get("hnr_db") is not None:
        if q_["hnr_db"] < ref_qualidade["hnr_db"] - 6 or (q_["jitter"] or 0) > max(3.0, 2.5 * (ref_qualidade.get("jitter") or 1)):
            problemas.append(f"voz falhada (HNR {q_['hnr_db']} x {ref_qualidade['hnr_db']}, jitter {q_['jitter']})")
    if genero:
        try:
            g = impressao(x, sr)["genero"]
            med["genero"] = {k: round(v, 2) for k, v in g.items()}
            outro = "mulher" if genero == "homem" else "homem"
            if g.get(outro, 0) > g.get(genero, 0):
                problemas.append(f"voz de {outro} (P={g[outro]:.2f})")
        except Exception as e:  # dublador desligado: sem a checagem
            med["genero"] = f"sem medida ({e.__class__.__name__})"
    return problemas, med


def pausas_faltando(x, sr, ouvido, pausas_ator, minimo=PAUSA_ATOR_MIN):
    """Pausas do ator (pausas_relativas, ≥ `minimo` s) sem silêncio na voz (≥ PAUSA_VOZ_MIN, pela energia) numa fronteira
    de palavra do Whisper a até 1 palavra do mesmo lugar relativo. Devolve [(posição 0-1, duração do ator, palavras)]."""
    if not ouvido or len(ouvido) < 2:
        return []
    ini, fim = ouvido[0]["inicio"], max(ouvido[-1]["fim"], ouvido[0]["inicio"] + 0.3)
    fronteiras = [((a["fim"] + b["inicio"]) / 2 - ini) / (fim - ini) for a, b in zip(ouvido, ouvido[1:])]
    sil = silencios_relativos(x, sr)
    faltam = []
    for pa, da in pausas_ator:
        if da < minimo or not 0.05 < pa < 0.97:
            continue
        k = int(np.argmin([abs(f - pa) for f in fronteiras]))
        perto = [fronteiras[j] for j in range(max(0, k - 1), min(len(fronteiras), k + 2))]
        lim = (min(perto) - 0.04, max(perto) + 0.04)
        if not any(lim[0] <= (t + d / 2 - ini) / (fim - ini) <= lim[1] for t, d in sil):
            faltam.append((round(pa, 2), round(da, 2), f"{ouvido[k]['texto']} | {ouvido[k + 1]['texto']}"))
    return faltam


def silencios_relativos(x, sr, minimo=PAUSA_VOZ_MIN, abaixo=18):
    """Silêncios [(início s, duração s)] de `minimo` s ou mais entre a 1ª e a última voz, com o volume `abaixo` dB sob a
    mediana da fala (quadros de 10 ms). Serve para a voz separada do ator, cujo chão fica a −25/−35 dB do pico e nunca
    chega ao silêncio de silencios() (lição de 2026-12-07), e para a voz mixada da página."""
    q = int(0.01 * sr); n = len(x) // q
    if n < 4:
        return []
    db = 20 * np.log10(np.sqrt((x[: n * q].reshape(n, q) ** 2).mean(1)) + 1e-9)
    fala = db > db.max() - 35
    if fala.sum() < 3:
        return []
    voz = np.where(fala)[0]
    baixo = db[voz[0]:voz[-1]] < np.median(db[fala]) - abaixo
    saida, i = [], 0
    while i < len(baixo):
        if baixo[i]:
            j = i
            while j < len(baixo) and baixo[j]:
                j += 1
            if (j - i) * q / sr >= minimo:
                saida.append(((voz[0] + i) * q / sr, (j - i) * q / sr))
            i = j
        else:
            i += 1
    return saida


def pausas_do_ator(x, sr, ouvido, minimo=PAUSA_ATOR_MIN):
    """Pausas do ator (voz separada) como [(posição 0-1 entre a 1ª e a última palavra, duração s)], pela energia
    relativa (silencios_relativos)."""
    if not ouvido:
        return []
    ini, fim = ouvido[0]["inicio"], max(ouvido[-1]["fim"], ouvido[0]["inicio"] + 0.3)
    return [((t + d / 2 - ini) / (fim - ini), d) for t, d in silencios_relativos(x, sr, minimo) if ini < t + d / 2 < fim]


def pausas_relativas(x, sr, ouvido):
    """Pausas de uma fala (ator ou profissional) como [(posição 0-1 entre a 1ª e a última palavra, duração s)]."""
    if not ouvido:
        return []
    ini, fim = ouvido[0]["inicio"], max(ouvido[-1]["fim"], ouvido[0]["inicio"] + 0.3)
    return [((t + d / 2 - ini) / (fim - ini), d) for t, d in silencios(x, sr) if d >= PICOTE_MIN]


def bancada(x, sr, texto, texto_referencia="", ouvido=None, pausas_ator=None):
    """Barreira para bancada de números (sem gênero nem qualidade da referência): {"aprovada", "problemas"}.
    pausas_ator: pausas_relativas() da fala profissional/do ator (pausa de interpretação não reprova)."""
    problemas, _ = barreira(x, sr, texto, texto_referencia=texto_referencia, ouvido=ouvido, pausas_ator=pausas_ator)
    return {"aprovada": not problemas, "problemas": problemas}


AMOSTRA_LIB = "Portanto, se você gosta do conteúdo aqui, a melhor forma de nos apoiar é adquirir os materiais opcionais do curso."
NIVEIS_TOM = ["very low pitch", "low pitch", "moderate pitch", "high pitch", "very high pitch"]


def amostra_lib(genero, tom_hz=None, numero=0, modelo="edwixx/omnivoice-brpt-v15", estilo=None):
    """Referência do personagem como a lib faz (Dublador.ReferenciasPorFalanteAsync): voz desenhada pela instrução
    ("male|female, <nível de tom>, portuguese accent") lendo a frase fixa AMOSTRA_LIB, sem clonar ninguém; troca de
    semente/nível até o gênero bater e o tom ficar a ≤ 1 st de tom_hz (até 5 tentativas). genero: "homem"/"mulher".
    Devolve (wav float, sr, texto, instrucao). Use como braço "referência da lib" (a real superestima: 2026-12-07)."""
    nivel, melhor = 2, None
    for tentativa in range(5):
        ins = ("female" if genero == "mulher" else "male") + (f", {NIVEIS_TOM[nivel]}" if tom_hz else "") + ", portuguese accent" + (f", {estilo}" if estilo else "")
        pedido = {"texto": AMOSTRA_LIB, "idioma": "pt", "instrucao": ins, "semente": numero + tentativa * 1000, "modelo": modelo}
        q = urllib.request.Request(f"{DUBLADOR}/falar", data=json.dumps(pedido).encode(), method="POST", headers={"Content-Type": "application/json"})
        w = wave.open(io.BytesIO(urllib.request.urlopen(q, timeout=600).read()))
        x = np.frombuffer(w.readframes(w.getnframes()), np.int16).astype(np.float64) / 32768; sr = w.getframerate()
        imp = impressao(x, sr)
        g = imp.get("genero") or {}
        certa = (g.get("mulher", 0) > g.get("homem", 0)) == (genero == "mulher")
        d = 12 * np.log2(tom_hz / imp["f0"]) if tom_hz and imp.get("f0") else 0.0
        nota = (0 if certa else 100) + abs(d)
        if melhor is None or nota < melhor[0]:
            melhor = (nota, x, sr, ins)
        if certa and (not tom_hz or abs(d) <= 1):
            break
        if certa and tom_hz:
            novo = int(np.clip(nivel + np.sign(d), 0, 4))
            if novo == nivel:
                break
            nivel = novo
    _, x, sr, ins = melhor
    return x, sr, AMOSTRA_LIB, ins


# ---------------------------------------------------------------- nota contra o ator
def _por_palavra(x, sr, palavras):
    import parselmouth

    st, db, dur = [], [], []
    for p in palavras:
        s = x[int(p["inicio"] * sr):int(p["fim"] * sr)]
        dur.append(p["fim"] - p["inicio"])
        if len(s) < sr * 0.04:
            st.append(np.nan); db.append(np.nan); continue
        f = parselmouth.Sound(s, sampling_frequency=sr).to_pitch(time_step=0.01, pitch_floor=75, pitch_ceiling=650).selected_array["frequency"]
        f = f[f > 0]
        st.append(float(np.median(12 * np.log2(f))) if len(f) >= 3 else np.nan)
        db.append(float(20 * np.log10(np.sqrt(np.mean(s ** 2)) + 1e-9)))
    st = np.array(st); ok = ~np.isnan(st)
    if ok.sum() >= 2:  # salto de oitava do detector
        med = np.median(st[ok]); longe = ok & (np.abs(st - med) > 9)
        st[longe] -= 12 * np.round((st[longe] - med) / 12)
    return st, np.array(db), np.array(dur)


def _r(a, b):
    ok = ~np.isnan(a) & ~np.isnan(b)
    if ok.sum() < 4 or np.std(a[ok]) == 0 or np.std(b[ok]) == 0:
        return np.nan
    return float(np.corrcoef(a[ok], b[ok])[0, 1])


def _z(v):
    return (v - np.nanmean(v)) / (np.nanstd(v) + 1e-6)


def perfil_ator(x_en, sr_en, palavras_en):
    """Medidas por palavra do ator (calcule uma vez por fala)."""
    st, db, dur = _por_palavra(x_en, sr_en, palavras_en)
    t0, t1 = palavras_en[0]["inicio"], palavras_en[-1]["fim"]
    pos = np.array([((p["inicio"] + p["fim"]) / 2 - t0) / (t1 - t0) for p in palavras_en])
    sil = np.array([silabas(normalizar(p["texto"]) or ["a"]) for p in palavras_en], float)
    return {"st": st, "db": db, "dur": dur, "pos": pos, "sil": sil, "t0": t0, "t1": t1,
            "texto": " ".join(p["texto"] for p in palavras_en)}


def _velocidade(pos, sil, dur, bins=4):
    """Sílabas por segundo em `bins` partes iguais da fala (pela posição relativa)."""
    v = []
    for k in range(bins):
        m = (pos >= k / bins) & (pos < (k + 1) / bins)
        v.append(sil[m].sum() / dur[m].sum() if m.any() and dur[m].sum() > 0 else np.nan)
    return np.array(v)


def nota(x, sr, ouvido, ator):
    """Nota de interpretação 0-1 da voz gerada (com as palavras do Whisper) contra o perfil do ator, e as partes."""
    if len(ouvido) < 3:
        return 0.0, {"erro": "poucas palavras"}
    st, db, dur = _por_palavra(x, sr, ouvido)
    t0, t1 = ouvido[0]["inicio"], ouvido[-1]["fim"]
    pos = np.array([((p["inicio"] + p["fim"]) / 2 - t0) / max(t1 - t0, 1e-3) for p in ouvido])
    # para cada palavra PT, a palavra EN mais forte no mesmo trecho relativo da fala
    bordas = np.concatenate([[0], (pos[1:] + pos[:-1]) / 2, [1.0001]])
    en_st, en_db = [], []
    for k in range(len(ouvido)):
        m = (ator["pos"] >= bordas[k]) & (ator["pos"] < bordas[k + 1])
        idx = np.flatnonzero(m) if m.any() else [int(np.argmin(np.abs(ator["pos"] - pos[k])))]
        en_st.append(np.nanmax(ator["st"][idx]) if np.any(~np.isnan(ator["st"][idx])) else np.nan)
        en_db.append(np.nanmax(ator["db"][idx]) if np.any(~np.isnan(ator["db"][idx])) else np.nan)
    en_st, en_db = np.array(en_st), np.array(en_db)
    p = {}
    r = _r(st, en_st); p["r_tom"] = 0.5 if np.isnan(r) else (r + 1) / 2
    r = _r(db, en_db); p["r_volume"] = 0.5 if np.isnan(r) else (r + 1) / 2
    # pico de tom no mesmo lugar
    if np.any(~np.isnan(st)) and np.any(~np.isnan(ator["st"])):
        d = abs(pos[int(np.nanargmax(st))] - ator["pos"][int(np.nanargmax(ator["st"]))])
        p["pico"] = float(max(0.0, 1 - d / 0.3))
    else:
        p["pico"] = 0.5
    # ênfase: a palavra que o ator destaca (tom + volume + duração por sílaba) também se destaca no PT?
    ze = np.nan_to_num(_z(ator["st"])) + np.nan_to_num(_z(ator["db"])) + np.nan_to_num(_z(ator["dur"] / ator["sil"]))
    alvo = ator["pos"][int(np.argmax(ze))]
    k = int(np.argmin(np.abs(pos - alvo)))
    sil_pt = np.array([silabas(normalizar(w["texto"]) or ["a"]) for w in ouvido], float)
    zp = np.nan_to_num(_z(st)) + np.nan_to_num(_z(db)) + np.nan_to_num(_z(dur / sil_pt))
    vizinhas = zp[max(0, k - 1):k + 2]
    p["enfase"] = float(np.clip((vizinhas.max() + 0.5) / 3.5, 0, 1))
    # velocidade: perfil de sílabas/s ao longo da fala
    r = _r(_velocidade(pos, sil_pt, dur), _velocidade(ator["pos"], ator["sil"], ator["dur"]))
    p["velocidade"] = 0.5 if np.isnan(r) else (r + 1) / 2
    fx = lambda v: np.nanpercentile(v, 90) - np.nanpercentile(v, 10) if np.sum(~np.isnan(v)) >= 3 else np.nan
    a, b = fx(st), fx(ator["st"])
    p["faixa"] = 0.5 if np.isnan(a) or np.isnan(b) or b <= 0 else float(min(1.0, a / b))
    total = sum(PESOS[k_] * p[k_] for k_ in PESOS)
    return round(float(total), 3), {k_: round(float(v), 3) for k_, v in p.items()}
