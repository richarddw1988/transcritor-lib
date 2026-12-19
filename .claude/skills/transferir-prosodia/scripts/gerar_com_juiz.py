"""Gera versões de teste de falas dubladas pelo dublador (porta 8003) e passa cada uma pelo juiz (juiz.py) — o caminho
padrão para qualquer teste de voz que vá para uma página de escuta (skill pagina-escuta-cega, montar_pagina.py exige o
relatório que este script grava).

Para cada braço e fala: N sementes, encaixe na janela pelo ritmo (ffmpeg atempo 0,9–1,3×, como a lib), barreira do
juiz (texto, vazamento da referência, fim cortado, picote, gênero, estalos...) e nota contra o ator; fica a aprovada
de maior nota. Braço com "pasta" só julga WAVs prontos (<fala>.wav, ex.: a versão atual da lib).

Uso (no .venv-medidas, com Speaches e dublador ligados):
  python gerar_com_juiz.py roteiro.json [braço ...]      (sem braço = todos; junta tudo em <saida>/juiz.json)

roteiro.json:
{
  "saida": "F:/.../dados/testes/<assunto>/v41",
  "sementes": 8,
  "modelo": "edwixx/omnivoice-brpt-v15",            (obrigatório: sem ele o servidor usa o k2-fsa e o adaptador não carrega)
  "ator": {"audio": ".../voz/malcolm_e01.wav", "transcricao": ".../transcricoes/malcolm_e01.json"},   (voz EN 16 kHz)
  "referencias": {"3": {"arquivo": ".../ref.wav", "texto": "o que a referência DIZ de verdade", "genero": "mulher"}},
  "falas": {"0m33": {"ref": "3", "en": [32.84, 37.6], "janela": [33.29, 37.67], "texto": "...",
                     "instrucao": "angry, shouting", "normal_en": [[30.1, 31.0], [32.84, 37.6]]}},
  "bracos": {"E": {"curva": true, "escala": 1.0}, "B": {}, "atual": {"pasta": ".../vozes_v37", "atual": true}}
}
"texto" da referência errado faz o OmniVoice continuar falando o resto dela (vazamento): confira com o Whisper.
"normal_en": janelas do mesmo personagem para o tom normal da voz (padrão: a própria janela "en").
"escala": multiplica a curva do ator (tom e volume) antes de mandar; 1 = como medida.
"ritmo": true (adaptador v13): manda também o ritmo do ator (progresso das letras e pausas por quadro, curvas.ritmo).
"nivel": true (v13, treinado com a curva relativa à referência): o volume vai relativo ao nível normal do personagem
(mediana das janelas "normal_en"), não à própria fala.
"nivel_fala": true (adaptador v21): manda o nível da fala do ator ("nivel_db" da fala no roteiro, dB acima do normal do
personagem); um número manda esse valor em todas as falas (para medir se a voz obedece).
"guia": força do CFG (padrão 2,0).
"pausa": true (adaptador v15): manda só as pausas do ator (sem o progresso quadro a quadro), cada uma levada ao limite de
palavra do texto PT mais perto da mesma fração das letras já faladas (pontuação ganha empate); `pausas_no_pt`.
"alinhar_pausa": true (com "pausa"): gera antes uma voz sem pausa (semente 0), acha pelo Whisper onde cada palavra PT
termina nela e põe a pausa nessa fração do tempo, não na das letras (na 8:12b a voz fala o fim mais devagar e a pausa
pela conta das letras caía antes de "comigo", não depois de "simplesmente").
"desloca_pausa": fração da fala para mover as pausas pedidas (negativo = mais cedo), para medir quanto a voz atrasa.
"emo": true (adaptador v19): manda o vetor de atuação do ator ("emo" da fala no roteiro: [5][8], v19/emo_prova.py).
"alonga": true (adaptador v18): o canal do progresso leva só a vogal que o ator estica (curvas.alongamentos).
"qualidade": true (adaptador v14): manda também a qualidade da voz do ator (esforço, hnr, tremor; qualidade.py) relativa
ao normal dele (medianas das janelas "normal_en").
"moss": true: não chama o dublador; julga as vozes que o moss_gerar.py (MOSS-TTS v1.5, pausas escritas em "texto_moss",
"[pause 0.4s]") gravou em <saida>/<braço>/bruto/<fala>_s<semente>.wav. Rode o moss_gerar.py antes, com o mesmo roteiro.
"duracao": true: a voz que sai maior que a janela é pedida de novo com a duração da janela (sem passar de 7,5 sílabas/s),
em vez de só acelerada pelo ffmpeg (o sussurro gasta no ar a duração que o modelo estima pelo texto).
"refs": {ref: {"arquivo", "texto", "genero"}}: troca as referências só neste braço.
"curva_fixa": {fala: {"st", "db", "pausa"}} (no braço): manda essa curva pronta em vez de medir a do ator (ex.: a curva que
uma versão da lib mandava, para comparar com a de outra); fala ausente = sem curva.
"semente_inicial": n (no roteiro): sementes n a n+N-1, para confirmar em sementes que não serviram para escolher.
"guardar_aprovadas": true (no roteiro): grava também todas as sementes aprovadas em <saida>/<braço>/aprovadas/.
"ref_lib": true (ou um estilo, ex. "sad", "whisper": vai no fim da instrução do desenho da voz): em vez da referência real, a do jeito da lib (juiz.amostra_lib: voz desenhada pela instrução lendo a
frase fixa, gênero da referência, tom do ator nas janelas "normal_en"); gravada em <saida>/ref_lib/<ref>.wav. A real
superestima o que a lib entrega (2026-12-07): ponha sempre um braço com ela antes de concluir.
"""
import base64
import io
import json
import os
import subprocess
import sys
import tempfile
import urllib.request
import wave

import numpy as np

AQUI = os.path.dirname(os.path.abspath(__file__))
RAIZ = os.path.abspath(os.path.join(AQUI, "..", "..", "..", ".."))
for c in (AQUI, os.path.join(RAIZ, ".claude/skills/avaliar-dublagem/scripts"), os.path.join(RAIZ, "scripts/treino/emocao")):
    sys.path.insert(0, c)
import juiz  # noqa: E402
import voz_praat  # noqa: E402
from curvas import alongamentos, medir as medir_curva  # noqa: E402
import qualidade as medir_qualidade  # noqa: E402
from prosodia import medir_palavras  # noqa: E402

def pausas_no_pt(curva, texto_pt, fim_palavras=None):
    """Pausas do ator (curvas.ritmo, quadros na linha do tempo EN) para o texto PT: cada pausa vai para o limite de palavra
    PT cuja fração de letras já faladas fica mais perto da do ator naquele ponto (pontuação no fim da palavra conta 0,05 a
    favor); a fala PT é tomada como letras por igual nos quadros sem pausa. Devolve a curva sem "prog" e com a "pausa" nova."""
    import re
    prog, pausa = curva.get("prog"), curva.get("pausa")
    if not prog or not pausa or not any(pausa):
        return {k: v for k, v in curva.items() if k != "prog"}
    n = len(pausa)
    corridas, k = [], 0
    while k < n:
        if pausa[k]:
            j = k
            while j < n and pausa[j]:
                j += 1
            f = prog[k - 1] if k > 0 else 0.0
            corridas.append((f, j - k)); k = j
        else:
            k += 1
    pal = texto_pt.split()
    letras = [len(re.findall(r"\w", w)) or 1 for w in pal]
    acum = np.cumsum(letras) / sum(letras)
    if fim_palavras is not None and len(fim_palavras) == len(pal):
        acum = np.asarray(fim_palavras, float)
    limites = [(float(acum[m]), pal[m].rstrip()[-1:] in ",.;:?!") for m in range(len(pal) - 1)]
    fala = n - sum(d for _, d in corridas)
    novas = []
    for f, d in corridas:
        if not limites or not 0.03 < f < 0.97:
            continue
        b = min(limites, key=lambda l: abs(l[0] - f) - (0.05 if l[1] else 0))
        novas.append((b[0], d))
    saida, feito = [], 0
    for fb, d in sorted(novas):
        alvo = int(round(fb * fala))
        saida += [0] * max(0, alvo - feito) + [1] * d; feito = max(feito, alvo)
    saida += [0] * max(0, n - len(saida))
    return {**{k: v for k, v in curva.items() if k != "prog"}, "pausa": saida[:n]}


r = json.load(open(sys.argv[1], encoding="utf-8"))
if not r.get("modelo"):
    sys.exit('Recusado: o roteiro precisa de "modelo" (ex.: "edwixx/omnivoice-brpt-v15").')
for k, ref in r["referencias"].items():
    if not ref.get("texto"):
        sys.exit(f'Recusado: a referência {k} precisa de "texto" (o que ela diz de verdade).')
SAIDA, SEMENTES = r["saida"], r.get("sementes", 8)
DUBLADOR = r.get("dublador", juiz.DUBLADOR)
bracos = {k: v for k, v in r["bracos"].items() if len(sys.argv) < 3 or k in sys.argv[2:]}

en, sr_en = juiz.ler_wav(r["ator"]["audio"])
tr = json.load(open(r["ator"]["transcricao"], encoding="utf-8"))
pal_en = [w for f in tr["frases"] for w in f["palavras"]]


def palavras_en(janelas):
    return [w for w in pal_en if any(a - 0.05 <= w["inicio"] < b for a, b in janelas)]


def normal_ator(fala):
    st, _ = medir_palavras(en, sr_en, palavras_en(fala.get("normal_en") or [fala["en"]]))
    st = [s for s in st if s is not None]
    return float(np.median(st)) if st else 0.0


def nivel(x):
    """Nível médio (dB) dos quadros de 40 ms com som (até 35 dB abaixo do pico), como curvas.medir."""
    q = sr_en // 25; n = len(x) // q
    if n < 1:
        return None
    db = 20 * np.log10(np.sqrt((x[: n * q].reshape(n, q) ** 2).mean(1)) + 1e-9)
    return float(db[db > db.max() - 35].mean())


def nivel_normal(fala):
    v = [nivel(en[int(a * sr_en):int(b * sr_en)]) for a, b in (fala.get("normal_en") or [fala["en"]])]
    v = [a for a in v if a is not None]
    return float(np.median(v)) if v else 0.0


REFS_LIB = {}


def referencia_lib(fala, estilo=None):
    """(arquivo, texto) da referência do jeito da lib para a referência desta fala (uma por referência, em cache).
    estilo: acrescentado à instrução do desenho da voz ("sad", "whisper"...; teste da voz limpa demais, 2026-12-10)."""
    k = fala["ref"] if not estilo else f"{fala['ref']}_{estilo.replace(', ', '-')}"
    if k not in REFS_LIB:
        d = os.path.join(SAIDA, "ref_lib"); os.makedirs(d, exist_ok=True)
        arq = os.path.join(d, f"{k}.wav")
        if not os.path.exists(arq):
            trechos = [en[int(a * sr_en):int(z * sr_en)] for a, z in (fala.get("normal_en") or [fala["en"]])]
            tom = juiz.impressao(np.concatenate(trechos), sr_en).get("f0")
            ref0 = r["referencias"][fala["ref"]]
            x, sr_a, _, ins = juiz.amostra_lib(ref0.get("genero"), tom, int(fala["ref"]) if str(fala["ref"]).isdigit() else 0, r["modelo"], estilo)
            open(arq, "wb").write(juiz.wav_bytes(x, sr_a))
            print(f"ref_lib {k}: {ins}, tom do ator {tom}", flush=True)
        REFS_LIB[k] = {"arquivo": arq, "texto": juiz.AMOSTRA_LIB, "genero": r["referencias"][fala["ref"]].get("genero")}
        ref_q[f"lib:{k}"] = voz_praat.medidas(*juiz.ler_wav(arq))
    return REFS_LIB[k]


def estilo_ref(b):
    return b.get("ref_lib") if isinstance(b.get("ref_lib"), str) else None


def ref_da(fala, b):
    if fala["ref"] in b.get("refs", {}):
        ref = b["refs"][fala["ref"]]
        if ref["arquivo"] not in ref_q:
            ref_q[ref["arquivo"]] = voz_praat.medidas(*juiz.ler_wav(ref["arquivo"]))
        return ref
    return referencia_lib(fala, estilo_ref(b)) if b.get("ref_lib") else r["referencias"][fala["ref"]]


def falar(fala, semente, curva, guia=None, b=None, duracao=None):
    ref = ref_da(fala, b or {})
    pedido = {"texto": fala["texto"], "idioma": "pt", "referencia": base64.b64encode(open(ref["arquivo"], "rb").read()).decode(),
              "texto_referencia": ref["texto"], "semente": semente, "lora": (b or {}).get("lora", True), "modelo": r["modelo"],
              "instrucao": "portuguese accent" + (f", {fala['instrucao']}" if fala.get("instrucao") else "")}
    if curva:
        pedido["curva"] = curva
    if guia:
        pedido["guia"] = guia
    if duracao:
        pedido["duracao"] = duracao
    q = urllib.request.Request(f"{DUBLADOR}/falar", data=json.dumps(pedido).encode(), method="POST",
                               headers={"Content-Type": "application/json"})
    w = wave.open(io.BytesIO(urllib.request.urlopen(q, timeout=600).read()))
    x = np.frombuffer(w.readframes(w.getnframes()), np.int16).astype(np.float64) / 32768
    return x, w.getframerate()


def aparar(x, sr):
    q = int(0.01 * sr); n = len(x) // q
    db = 20 * np.log10(np.sqrt((x[: n * q].reshape(n, q) ** 2).mean(1)) + 1e-9)
    on = np.where(db > db.max() - 40)[0]
    return x[max(0, on[0] - 2) * q:(on[-1] + 3) * q] if len(on) else x


def ritmo(x, sr, fator):
    """Muda o ritmo sem mudar o tom (ffmpeg atempo), como o encaixe da lib."""
    if abs(fator - 1) < 0.03:
        return x
    with tempfile.TemporaryDirectory() as d:
        open(f"{d}/a.wav", "wb").write(juiz.wav_bytes(x, sr))
        subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", f"{d}/a.wav", "-filter:a", f"atempo={fator:.3f}", f"{d}/b.wav"], check=True)
        return juiz.ler_wav(f"{d}/b.wav")[0]


def pausas_do_ator(x, sr, palavras, minimo=0.15):
    """Pausas da voz separada do ator como [(posição 0-1 entre a 1ª e a última palavra, duração)]: quadros de 5 ms 18 dB
    abaixo do percentil 90. O silêncio do juiz (relativo ao pico) não acha a pausa do ator na voz separada, onde sobra
    som da cena: na 8:12b os 0,94 s entre "just" e "happen" não contavam."""
    if not palavras:
        return []
    q = int(0.005 * sr); n = len(x) // q
    db = 20 * np.log10(np.sqrt((x[: n * q].reshape(n, q) ** 2).mean(1)) + 1e-9)
    baixo = db < np.percentile(db, 90) - 18
    ini, fim = palavras[0]["inicio"], max(palavras[-1]["fim"], palavras[0]["inicio"] + 0.3)
    saida, i = [], int(ini / 0.005)
    while i < min(n, int(fim / 0.005)):
        if baixo[i]:
            j = i
            while j < n and baixo[j]:
                j += 1
            if (j - i) * 0.005 >= minimo:
                saida.append((((i + j) / 2 * 0.005 - ini) / (fim - ini), (j - i) * 0.005))
            i = j
        else:
            i += 1
    return saida


def julgar(x, sr, fala, ator, janela, b=None):
    ref = ref_da(fala, b or {})
    ouvido = juiz.transcrever(x, sr)
    e = estilo_ref(b or {})
    chave = (f"lib:{fala['ref']}" + (f"_{e.replace(', ', '-')}" if e else "")) if (b or {}).get("ref_lib") else fala["ref"]
    if fala["ref"] in (b or {}).get("refs", {}):
        chave = ref["arquivo"]
    # pausa de interpretação no mesmo ponto da fala do ator não reprova (como em juiz.bancada)
    a, z = fala["en"]
    pal_a = [{"texto": w["texto"], "inicio": w["inicio"] - a, "fim": w["fim"] - a} for w in palavras_en([fala["en"]])]
    pausas_ator = pausas_do_ator(en[int(a * sr_en):int(z * sr_en)], sr_en, pal_a)
    prob, med = juiz.barreira(x, sr, fala["texto"], ref.get("genero"), ref["texto"], ref_q[chave], ouvido, janela, pausas_ator)
    n, partes = juiz.nota(x, sr, ouvido, ator)
    return {"problemas": prob, "nota": n, "partes": partes, "medidas": med}


ref_q = {k: voz_praat.medidas(*juiz.ler_wav(v["arquivo"])) for k, v in r["referencias"].items()}
for nome_b, b in bracos.items():
    pasta = os.path.join(SAIDA, nome_b); os.makedirs(pasta, exist_ok=True)
    relatorio = {}
    for nome, fala in r["falas"].items():
        janela = fala["janela"][1] - fala["janela"][0]
        ator = juiz.perfil_ator(en, sr_en, palavras_en([fala["en"]]))
        if "pasta" in b:  # só julga; "textos": {fala: o que essa versão fala} quando o texto dela é outro
            if not os.path.exists(os.path.join(b["pasta"], f"{nome}.wav")):
                continue
            x, sr = juiz.ler_wav(os.path.join(b["pasta"], f"{nome}.wav"))
            f_b = fala | {"texto": b.get("textos", {}).get(nome, fala["texto"])}
            relatorio[nome] = julgar(x, sr, f_b, ator, janela) | {"texto": f_b["texto"]}
            print(nome_b, nome, relatorio[nome]["nota"], relatorio[nome]["problemas"], flush=True)
            continue
        curva = b["curva_fixa"].get(nome) if "curva_fixa" in b else None
        if b.get("curva") and "curva_fixa" not in b:
            a, z = fala["en"]
            trecho = en[int(a * sr_en):int(z * sr_en)]
            pal = [(w["texto"], w["inicio"] - a, w["fim"] - a) for w in palavras_en([fala["en"]])] if b.get("ritmo") or b.get("pausa") else None
            curva = medir_curva(trecho, sr_en, normal_ator(fala), pal)
            if curva:  # nula = fala sem tom nenhum (sussurro); a lib também não manda curva
                k = b.get("escala", 1.0)
                d_db = (nivel(trecho) - nivel_normal(fala)) if b.get("nivel") else 0.0
                curva = {**curva, "st": [None if v is None else v * k for v in curva["st"]],
                         "db": [None if v is None else (v + d_db) * k for v in curva["db"]]}
                if b.get("pausa"):
                    fins = None
                    if b.get("alinhar_pausa"):
                        x0, sr0 = falar(fala, 0, {k: v for k, v in curva.items() if k not in ("prog", "pausa")}, b.get("guia"), b)
                        ouv = juiz.transcrever(aparar(x0, sr0), sr0)
                        if len(ouv) == len(fala["texto"].split()):
                            t0, t1 = ouv[0]["inicio"], ouv[-1]["fim"]
                            fins = [(w["fim"] - t0) / max(t1 - t0, 1e-3) for w in ouv]
                        print(nome_b, nome, "alinhar pausa:", "pelo Whisper" if fins else "palavras não batem, pelas letras", flush=True)
                    curva = pausas_no_pt(curva, fala["texto"], fins)
                    if b.get("desloca_pausa"):  # fração da fala (negativo = antes): a voz põe a pausa depois do quadro pedido
                        d = int(round(b["desloca_pausa"] * len(curva["pausa"])))
                        pz = np.roll(np.asarray(curva["pausa"]), d); pz[:max(0, d)] = 0; pz[len(pz) + min(0, d):] = 0
                        curva["pausa"] = [int(v) for v in pz]
                if b.get("alonga"):  # v18: canal do progresso = vogal esticada do ator (curvas.alongamentos), 0/1 por quadro
                    curva["prog"] = [float(v) for v in alongamentos(trecho, sr_en, len(curva["st"]))]
                    curva.setdefault("pausa", [0] * len(curva["st"]))
                if b.get("emo") and fala.get("emo"):  # v19: vetor de atuação do ator por trecho, calculado antes (v19/emo_prova.py)
                    curva["emo"] = fala["emo"]
                if b.get("nivel_fala") is not None and b.get("nivel_fala") is not False:
                    v = fala.get("nivel_db") if b["nivel_fala"] is True else float(b["nivel_fala"])
                    if v is not None:
                        curva["nivel"] = round(float(v), 2)
                if b.get("qualidade"):
                    q = medir_qualidade.medir(trecho, sr_en)
                    normais = [medir_qualidade.medir(en[int(x0 * sr_en):int(x1 * sr_en)], sr_en) for x0, x1 in (fala.get("normal_en") or [fala["en"]])]
                    med = {c: float(np.median([m["med"][c] for m in normais if m and m["med"].get(c) is not None] or [0.0])) for c in ("incl", "hnr", "trem")}
                    rel = medir_qualidade.relativa(q, med)
                    if rel:
                        curva.update(rel)
        if curva:  # a curva enviada, para conferir depois (ex.: onde a pausa foi pedida)
            os.makedirs(os.path.join(SAIDA, "curvas"), exist_ok=True)
            json.dump(curva, open(os.path.join(SAIDA, "curvas", f"{nome_b}_{nome}.json"), "w", encoding="utf-8"))
        tentativas = []
        for sem in range(r.get("semente_inicial", 0), r.get("semente_inicial", 0) + SEMENTES):
            if b.get("moss"):  # gerado antes pelo moss_gerar.py (ambiente do MOSS); aqui só encaixa e julga
                arq = os.path.join(pasta, "bruto", f"{nome}_s{sem}.wav")
                if not os.path.exists(arq):
                    continue
                x, sr = juiz.ler_wav(arq)
            else:
                x, sr = falar(fala, sem, curva, b.get("guia"), b)
            x = aparar(x, sr)
            if b.get("duracao") and len(x) / sr > 1.03 * janela:
                alvo = max(janela, juiz.silabas(juiz.normalizar(fala["texto"])) / 7.5)
                if alvo < len(x) / sr:
                    x, sr = falar(fala, sem, curva, b.get("guia"), b, round(alvo, 3))
                    x = aparar(x, sr)
            fator = float(np.clip(len(x) / sr / janela, 0.9, 1.3))
            x = ritmo(x, sr, fator)
            t = julgar(x, sr, fala, ator, janela, b) | {"semente": sem, "ritmo": round(fator, 2)}
            tentativas.append((t, x, sr))
            print(nome_b, nome, sem, t["nota"], t["problemas"], "|", t["medidas"]["ouvido"], flush=True)
        aprovadas = [t for t in tentativas if not t[0]["problemas"]]
        if r.get("guardar_aprovadas"):  # todas as aprovadas (pares para a escuta, juiz treinado): <braço>/aprovadas/
            os.makedirs(os.path.join(pasta, "aprovadas"), exist_ok=True)
            for t_, x_, sr_ in tentativas:
                if not t_["problemas"]:
                    open(os.path.join(pasta, "aprovadas", f"{nome}_s{t_['semente']}.wav"), "wb").write(juiz.wav_bytes(x_, sr_))
        melhor, x, sr = max(aprovadas or tentativas, key=lambda t: (not t[0]["problemas"], t[0]["nota"]))
        open(os.path.join(pasta, f"{nome}.wav"), "wb").write(juiz.wav_bytes(x, sr))
        relatorio[nome] = melhor | {"texto": fala["texto"], "aprovadas": len(aprovadas), "de": len(tentativas),
                                    "tentativas": [t for t, _, _ in tentativas]}
        print(f"== {nome_b} {nome}: {len(aprovadas)}/{len(tentativas)} aprovadas; semente {melhor['semente']} "
              f"nota {melhor['nota']} {melhor['problemas']}", flush=True)
    json.dump(relatorio, open(os.path.join(SAIDA, f"juiz.{nome_b}.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1, default=float)

# junta os braços já julgados no formato que montar_pagina.py pede
versoes = {}
for nome_b, b in r["bracos"].items():
    arq = os.path.join(SAIDA, f"juiz.{nome_b}.json")
    if os.path.exists(arq):
        versoes[nome_b] = json.load(open(arq, encoding="utf-8"))
json.dump({"versoes": versoes}, open(os.path.join(SAIDA, "juiz.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1, default=float)
print(os.path.join(SAIDA, "juiz.json"))
