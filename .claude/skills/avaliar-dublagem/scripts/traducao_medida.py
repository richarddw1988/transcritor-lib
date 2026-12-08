"""Teste: tradução da dublagem pelo gemma3:12b recebendo o que foi MEDIDO no áudio do ator (não decide atuação):
gênero de quem fala e de quem ouve (separados), a palavra que o ator enfatiza e os trechos entre pausas com o tempo de
cada um. Comparado com o texto da v37 (o que a lib gerou) nas falas do Malcolm S01E01 (fora do treino da voz).

Réguas (as mesmas para as duas versões):
  - ênfase preservada: um pedido à parte acha no PT a palavra equivalente à enfatizada (null = perdeu) e a posição
    relativa dela contra a do inglês;
  - gênero: um pedido à parte diz se o PT tem adjetivo/particípio sobre quem ouve e de que gênero; erro = contra o
    gênero de quem ouve (quando conhecido);
  - sílabas por segundo contra o ator (razão) e, na versão nova, a parte de sílabas de cada trecho contra a parte de
    tempo do ator (erro médio);
  - fidelidade: a conferência de sentido da lib (AdaptadorDublagemOllama.InstrucaoSentido).
Precisa do Ollama (11434) com gemma3:12b (o Speaches não: o tempo vem da energia e da transcrição do inglês).
Uso: .venv-medidas/Scripts/python -X utf8 .claude/skills/avaliar-dublagem/scripts/traducao_medida.py <saida.json> [PASSO] [--modelo gemma4:12b]
(uma fala a cada PASSO; 7 pedidos por fala, ~1 min cada no gemma3:12b com temperatura 0). Descarregue o gemma no fim
(keep_alive 0; nunca pare o contêiner do Ollama). Para outra mídia, troque as três entradas abaixo (voz separada do
inglês, transcrição com palavras e o .dublagem.json da versão a comparar).
--exemplos <json> (de exemplos_adaptacao.py) acrescenta a versão "guia": o mesmo pedido da "medida" com pares reais
inglês -> dublagem profissional antes (few-shot). Os pares passam antes pela conferência de sentido; ficam até 6.
--intencao <json> (candidatas.json de transferir-prosodia/scripts/intencao_candidatas.py): as versões novas recebem
"intent" (o tipo, quando a chance de não literal do texto for ≥ 0,5; senão "literal"), para preservar a intenção.
"""
import json
import re
import sys
import urllib.request

import numpy as np

import os
R = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "..", "..")).replace("\\", "/")
for c in (".claude/skills/transferir-prosodia/scripts", ".claude/skills/avaliar-dublagem/scripts"):
    sys.path.insert(0, f"{R}/{c}")
import juiz  # noqa: E402

MODELO = sys.argv[sys.argv.index("--modelo") + 1] if "--modelo" in sys.argv else "gemma3:12b"
TEMPOS = []
SENTIDO = ("You check a film dub. Given an original line and the line that was dubbed in another language, decide whether the "
           "dubbed line keeps the meaning and intent of the original: the same speech act (question, order, insult, joke...) "
           "and the same content. It may be shorter, colloquial or drop filler words. It fails if it says something "
           "different, asks a different question, inverts the meaning or loses the main point. "
           "Reply only JSON: {\"same_meaning\": true|false, \"reason\": \"<a few words>\"}.")
TRADUZIR = (
    "You translate film dialogue from English to Brazilian Portuguese for dubbing. The acting comes from the actor's voice; "
    "you only get facts measured from the audio, to write a line that an actor can say in the same way. Rules: keep the "
    "meaning and intent; natural, colloquial Brazilian Portuguese. Grammatical gender: adjectives and participles about "
    "the SPEAKER agree with speaker_gender; about the LISTENER ('you') agree with listener_gender; if listener_gender is "
    "unknown, prefer a natural construction without gender. Keep an equivalent of emphasized_word, the word the actor "
    "stresses, preferably in the same part of the line. The line is said in segments separated by pauses: write the "
    "translation in the same segments, joined by ' | ', each roughly as long to say as its seconds (do not force the "
    "same number of syllables); if a pause falls inside a name or a fixed expression, keep it whole in one segment. If intent is given and is not literal (irony, sarcasm, mockery...), keep that intent in Portuguese: the line must work said the same way (e.g. 'Oh, that is just GREAT!' -> 'Nossa, que MARAVILHA!'), even if the construction changes. Reply only JSON: {\"translation\": \"...\", \"emphasis\": \"<the Portuguese word "
    "carrying the emphasis>\"}.")


def ollama(sistema, usuario, esquema=None, tokens=200, antes=()):
    corpo = {"model": MODELO, "stream": False, "think": False, "options": {"temperature": 0, "num_predict": tokens}, "format": esquema or "json",
             "messages": [{"role": "system", "content": sistema}, *antes, {"role": "user", "content": json.dumps(usuario, ensure_ascii=False)}]}
    q = urllib.request.Request("http://127.0.0.1:11434/api/chat", data=json.dumps(corpo).encode(), headers={"Content-Type": "application/json"})
    import time
    t0 = time.time()
    try:
        r = json.loads(json.loads(urllib.request.urlopen(q, timeout=300).read())["message"]["content"])
        TEMPOS.append(time.time() - t0)
        return r
    except Exception as e:  # resposta ilegível
        return {"erro": str(e)}


en, sr = juiz.ler_wav(f"{R}/dados/treinos/deteccao/risada/voz/malcolm_e01.wav")
tr = json.load(open(f"{R}/dados/treinos/deteccao/risada/transcricoes/malcolm_e01.json", encoding="utf-8"))
pal = [w for f in tr["frases"] for w in f["palavras"]]
f37 = json.load(open(f"{R}/dados/dublagens/versoes/v37/e01leg_10min.v37.pt.revisar.mkv.dublagem.json", encoding="utf-8"))
GEN = {"male": "male", "female": "female"}


def silabas_pt(t):
    return juiz.silabas(juiz.normalizar(t.replace("|", " ")))


def segmentos(f, ws):
    """Trechos entre pausas (silêncio pela energia, juiz.silencios) do inglês: [(texto, segundos)]."""
    a = ws[0]["inicio"]; b = ws[-1]["fim"]
    x = en[int(a * sr):int(b * sr)]
    cortes = [a + t + d / 2 for t, d in juiz.silencios(x, sr) if d >= 0.2]
    grupos, atual = [], []
    for w in ws:
        if cortes and w["inicio"] > cortes[0] and atual:
            grupos.append(atual); atual = []
            cortes.pop(0)
        atual.append(w)
    grupos.append(atual)
    return [(" ".join(w["texto"] for w in g), round(g[-1]["fim"] - g[0]["inicio"], 2)) for g in grupos]


ARGS = [a for a in sys.argv[1:]]
EXEMPLOS = ARGS.pop(ARGS.index("--exemplos") + 1) if "--exemplos" in ARGS else None
INTENCAO = ARGS.pop(ARGS.index("--intencao") + 1) if "--intencao" in ARGS else None
if "--modelo" in ARGS:
    ARGS.pop(ARGS.index("--modelo") + 1)
ARGS = [a for a in ARGS if a not in ("--exemplos", "--intencao", "--modelo")]
INTENCOES = [i for i in json.load(open(INTENCAO, encoding="utf-8"))["todas"] if i["titulo"] == "malcolm_e01"] if INTENCAO else []


def intencao_de(f):
    perto = [i for i in INTENCOES if i["inicio"] < f["fim"] and i["fim"] > f["inicio"]]
    if not perto:
        return None
    i = max(perto, key=lambda i: i["nao_literal"])
    return i["tipo"] if i["nao_literal"] >= 0.5 and i.get("tipo") not in (None, "literal") else "literal"
SAIDA = ARGS[0]
PASSO = int(ARGS[1]) if len(ARGS) > 1 else 1
GUIA = []
if EXEMPLOS:
    for ex in json.load(open(EXEMPLOS, encoding="utf-8"))["exemplos"]:
        ok = ollama(SENTIDO, {"original_language": "en", "original": ex["original"], "dub_language": "pt", "dub": ex["dub"]}, tokens=80)
        if ok.get("same_meaning") is True and len(GUIA) < 12:
            GUIA += [{"role": "user", "content": json.dumps({"original": ex["original"], "speaker_gender": "unknown", "listener_gender": "unknown",
                                                              "emphasized_word": ex["emphasized_word"], "segments": ex["segments"]}, ensure_ascii=False)},
                     {"role": "assistant", "content": json.dumps({"translation": ex["dub"], "emphasis": None}, ensure_ascii=False)}]
    print(f"guia: {len(GUIA) // 2} exemplos aprovados", flush=True)
resultado = []
anterior = None
for k, f in enumerate(f37):
    if k % PASSO:
        anterior = f; continue
    ws = [w for w in pal if f["inicio"] - 0.1 <= w["inicio"] < f["fim"]]
    if len(ws) < 3 or not f.get("original"):
        anterior = f; continue
    ator = juiz.perfil_ator(en, sr, ws)
    ze = np.nan_to_num(juiz._z(ator["st"])) + np.nan_to_num(juiz._z(ator["db"])) + np.nan_to_num(juiz._z(ator["dur"] / ator["sil"]))
    ie = int(np.argmax(ze)); enfase, pos_en = ws[ie]["texto"].strip(".,!?"), float(ator["pos"][ie])
    fala_g = GEN.get(f.get("voz"), "unknown")
    ouve_g = GEN.get(anterior.get("voz"), "unknown") if anterior and anterior.get("falante") != f.get("falante") else "unknown"
    seg = segmentos(f, ws)
    dur_en = ws[-1]["fim"] - ws[0]["inicio"]
    ctx_antes = [g["original"] for g in f37[max(0, k - 3):k]]; ctx_dep = [g["original"] for g in f37[k + 1:k + 3]]
    nova = ollama(TRADUZIR, {"original": f["original"], "previous_lines": ctx_antes, "next_lines": ctx_dep,
                             "speaker_gender": fala_g, "listener_gender": ouve_g, "emphasized_word": enfase,
                             "segments": [{"text": t, "seconds": d} for t, d in seg], **({"intent": intencao_de(f)} if intencao_de(f) else {})}, tokens=250)
    versoes = {"v37": f["texto"], "medida": (nova.get("translation") or "").strip()}
    if GUIA:
        com_guia = ollama(TRADUZIR, {"original": f["original"], "previous_lines": ctx_antes, "next_lines": ctx_dep,
                                     "speaker_gender": fala_g, "listener_gender": ouve_g, "emphasized_word": enfase,
                                     "segments": [{"text": t, "seconds": d} for t, d in seg], **({"intent": intencao_de(f)} if intencao_de(f) else {})},
                                    tokens=250, antes=GUIA)
        versoes["guia"] = (com_guia.get("translation") or "").strip()
    linha = {"inicio": f["inicio"], "original": f["original"], "falante": fala_g, "ouvinte": ouve_g, "enfase_en": enfase,
             "pos_en": round(pos_en, 2), "segmentos": seg, "versoes": {}}
    for nome, txt in versoes.items():
        limpo = txt.replace(" | ", " ").replace("|", " ")
        m = {"texto": txt}
        e = ollama("You align a translation. Reply only JSON {\"word\": \"<the word in the Portuguese line that translates the "
                   "given English word, exactly as written there>\"} or {\"word\": null} if no word carries its meaning.",
                   {"english_line": f["original"], "english_word": enfase, "portuguese_line": limpo}, tokens=40)
        w = e.get("word")
        palavras = limpo.split()
        idx = next((i for i, p in enumerate(palavras) if w and juiz.normalizar(p) == juiz.normalizar(w)), None)
        m["enfase_pt"] = w if idx is not None else None
        m["dist_pos"] = None if idx is None else round(abs((idx + 0.5) / len(palavras) - pos_en), 2)
        g = ollama("You read Brazilian Portuguese. Reply only JSON {\"listener_gender\": \"male\"|\"female\"|\"none\"}: the "
                   "grammatical gender of any adjective, participle or noun in the line that refers to the person being "
                   "spoken to ('você'/'tu'); 'none' if there is none.", {"line": limpo}, tokens=20)
        m["genero_ouvinte_pt"] = g.get("listener_gender")
        m["erro_genero"] = (ouve_g != "unknown" and m["genero_ouvinte_pt"] in ("male", "female") and m["genero_ouvinte_pt"] != ouve_g)
        m["silabas_s_razao"] = round(silabas_pt(limpo) / max(dur_en, 0.3) / max(juiz.silabas(juiz.normalizar(f["original"])) / max(dur_en, 0.3), 0.1), 2)
        if nome != "v37" and "|" in txt and len(seg) > 1:
            partes = [p for p in txt.split("|")]
            if len(partes) == len(seg):
                sp = np.array([silabas_pt(p) for p in partes], float); te = np.array([d for _, d in seg], float)
                m["erro_trechos"] = round(float(np.abs(sp / sp.sum() - te / te.sum()).mean()), 3)
            else:
                m["erro_trechos"] = "trechos diferentes"
        s = ollama(SENTIDO, {"original_language": "en", "original": f["original"], "dub_language": "pt", "dub": limpo}, tokens=80)
        m["mesmo_sentido"] = s.get("same_meaning")
        linha["versoes"][nome] = m
    resultado.append(linha)
    print(round(f["inicio"], 1), enfase, "|", {n: (v["texto"][:70], v["enfase_pt"], v["mesmo_sentido"], v["erro_genero"]) for n, v in linha["versoes"].items()}, flush=True)
    anterior = f

resumo = {}
for nome in ("v37", "medida", *(["guia"] if GUIA else [])):
    v = [ln["versoes"][nome] for ln in resultado]
    gen = [x for x, ln in zip(v, resultado) if ln["ouvinte"] != "unknown" and x["genero_ouvinte_pt"] in ("male", "female")]
    resumo[nome] = {"falas": len(v), "enfase_preservada": round(np.mean([x["enfase_pt"] is not None for x in v]), 3),
                    "dist_posicao_enfase": round(float(np.mean([x["dist_pos"] for x in v if x["dist_pos"] is not None])), 3),
                    "falas_com_genero_do_ouvinte": len(gen), "erros_de_genero": sum(x["erro_genero"] for x in v),
                    "silabas_s_razao_mediana": round(float(np.median([x["silabas_s_razao"] for x in v])), 2),
                    "mesmo_sentido": round(np.mean([x["mesmo_sentido"] is True for x in v]), 3)}
    if nome != "v37":
        e = [x["erro_trechos"] for x in v if isinstance(x.get("erro_trechos"), float)]
        resumo[nome]["erro_trechos_medio"] = round(float(np.mean(e)), 3) if e else None
        resumo[nome]["falas_com_trechos"] = len(e)
print(json.dumps(resumo, indent=1, ensure_ascii=False))
try:
    ps = json.loads(urllib.request.urlopen("http://127.0.0.1:11434/api/ps", timeout=10).read())["models"]
    vram = {m["name"]: round(m.get("size_vram", 0) / 2**30, 2) for m in ps}
except Exception:
    vram = None
resumo["_modelo"] = {"nome": MODELO, "s_por_pedido_mediana": round(float(np.median(TEMPOS)), 2) if TEMPOS else None, "vram_gb": vram}
print(json.dumps(resumo["_modelo"], ensure_ascii=False))
json.dump({"resumo": resumo, "falas": resultado}, open(SAIDA, "w", encoding="utf-8"),
          ensure_ascii=False, indent=1, default=float)
