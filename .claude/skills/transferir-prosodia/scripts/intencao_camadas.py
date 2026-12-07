"""Análise em camadas de cada fala por um LLM do Ollama (método do usuário, 2026-12-07, seções 1–7), em JSON:
contexto, intenção (principal, secundárias, confiança em 4 níveis), emoções com intensidade 0–5, segmentos (trecho,
emoções, expressão vocal, intensidade; tempos só se o modelo os identificar), justificativa, alternativas e orientação
para a dublagem. Entrada: o roteiro da página de marcação em camadas (montar_camadas.py: conversa de ±15 s com tempos
e as palavras da fala com tempos). Com --audio, manda também a voz separada da janela (até 30 s, centrada na fala) no
campo "images" da mensagem (é por ele que o Ollama 0.40 passa áudio ao gemma4; o campo "audio" é ignorado).

  .venv-medidas/Scripts/python -X utf8 intencao_camadas.py <roteiro_camadas.json> <saida.json> --modelo gemma4:12b [--audio <pasta voz/>]
Saída: {"_modelo": {...tempo por pedido, VRAM pelo nvidia-smi}, "<id>": {...resposta...}}. Retoma se a saída existir.
Na emoUERJ, o Gemma 4 pelo áudio rotulou emoção no nível do acaso (frente do AirLLM, 2026-12-07): leia a emoção dele
pelo áudio com essa ressalva. Descarregue o modelo no fim (keep_alive 0; nunca pare o contêiner do Ollama).
"""
import base64
import json
import os
import subprocess
import sys
import time
import urllib.request

import numpy as np

AQUI = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, AQUI)
import juiz  # noqa: E402

MODELO = sys.argv[sys.argv.index("--modelo") + 1] if "--modelo" in sys.argv else "gemma3:12b"
VOZ = sys.argv[sys.argv.index("--audio") + 1] if "--audio" in sys.argv else None
ROTEIRO, SAIDA = [a for k, a in enumerate(sys.argv[1:], 1) if not a.startswith("--") and sys.argv[k - 1] not in ("--modelo", "--audio")][:2]
INTENCOES = ["sincero", "ironia", "sarcasmo", "deboche", "provocacao", "nao_sei"]
EMOCOES = ["alegria", "tristeza", "raiva", "medo", "ansiedade", "inseguranca", "surpresa", "frustracao", "irritacao", "desprezo",
           "nojo", "vergonha", "culpa", "arrependimento", "carinho", "empatia", "alivio", "entusiasmo", "resignacao", "incredulidade"]
VOCAL = ["sussurrando", "voz baixa", "voz normal", "voz elevada", "gritando", "explosão vocal repentina", "muito lenta", "lenta",
         "normal", "rápida", "acelerando progressivamente", "desacelerando", "ascendente", "descendente", "oscilante", "monótona",
         "dramática", "instável", "entonação interrogativa", "mudanças bruscas de entonação", "tremor", "voz embargada",
         "respiração ofegante", "voz comprimida ou tensa", "voz rouca", "voz soprosa", "riso durante a fala", "choro",
         "voz controlada", "voz trêmula", "articulação exagerada", "pausas intencionais", "silêncios entre palavras",
         "sílabas prolongadas", "palavras enfatizadas", "mudanças repentinas de volume", "acentuação de determinadas palavras",
         "alteração de ritmo no meio da frase", "finalização abrupta", "finalização suave"]
SISTEMA = f"""Você analisa a interpretação de uma fala de série em inglês para orientar a dublagem em português.
1. Contexto: não analise a frase isolada. Use a conversa dada (≈15 s antes e depois): o que aconteceu antes, o que discutiam,
quem fala e para quem (se for possível saber), se a fala reage a algo, o que vem depois. Não invente história; se o
contexto não basta, diga isso e use a intenção "nao_sei".
2. Separe três camadas: intenção, emoção e expressão vocal.
 Intenção (uma principal e, se houver, secundárias): sincero (diz o que pensa/sente; pode ter qualquer emoção, não precisa ser
 calmo ou positivo); ironia (sentido literal diferente da intenção, crítica ou humor, leve ou sutil; nem toda brincadeira é
 ironia); sarcasmo (ironia mordaz para criticar, ferir ou expor; pode ser dito com calma); deboche (ridicularizar, menosprezar,
 zombar; desprezo, superioridade, riso ou imitação; sem precisar de contradição literal); provocacao (instigar, desafiar,
 incomodar, provocar reação; pergunta ou fala firme não é provocação por si só); nao_sei (contexto ou áudio insuficientes,
 interpretações igualmente plausíveis, só texto). A maioria das falas de uma série é sincera.
 Emoções (várias, intensidade 0 a 5): {", ".join(EMOCOES)}.
 Expressão vocal: {", ".join(VOCAL)}. Não confunda volume com emoção.
3. Analise por partes: agrupe palavras com o mesmo comportamento (onde começa a emoção, onde muda, palavra de maior ênfase,
onde muda volume ou velocidade, como termina). Não é preciso uma emoção por palavra.
4. Não confunda o significado da frase com a interpretação do ator: palavras positivas não bastam para dizer alegria nem
ironia; palavra agressiva não basta para dizer irritação. {"Você recebe o áudio da voz: ele é a fonte principal." if VOZ else "Você só tem o texto: diga que não dá para verificar a entonação e baixe a confiança de tudo que dependa da voz."}
5. Prosódia é evidência complementar, não fórmula. Não invente medições nem tempos.
6. Confiança: alta (contexto claro, sinais consistentes), media (provável, há alternativas), baixa (poucos elementos),
insuficiente. Em dúvida, no máximo duas alternativas e o que as diferenciaria.
7. Responda só o JSON pedido. "dublagem": como começar, onde respirar, pausas, palavras a enfatizar, onde subir ou baixar o
volume, velocidade, onde mudar a entonação, como terminar (nada vago como "falar com raiva").
Seja conciso: contexto em até 2 frases, justificativa em até 3, dublagem em até 4; no máximo 4 trechos e 2 alternativas."""
ESQUEMA = {"type": "object", "required": ["contexto", "intencao", "emocoes", "segmentos", "justificativa", "alternativas", "dublagem"],
           "properties": {
               "contexto": {"type": "string", "maxLength": 300},
               "intencao": {"type": "object", "required": ["principal", "secundarias", "confianca"], "properties": {
                   "principal": {"type": "string", "enum": INTENCOES},
                   "secundarias": {"type": "array", "maxItems": 2, "items": {"type": "string", "enum": INTENCOES}},
                   "confianca": {"type": "string", "enum": ["alta", "media", "baixa", "insuficiente"]}}},
               "emocoes": {"type": "array", "maxItems": 4, "items": {"type": "object", "required": ["emocao", "intensidade"], "properties": {
                   "emocao": {"type": "string", "enum": EMOCOES}, "intensidade": {"type": "integer", "minimum": 0, "maximum": 5}}}},
               "segmentos": {"type": "array", "maxItems": 4, "items": {"type": "object", "required": ["trecho", "emocoes", "expressao_vocal", "intensidade"],
                   "properties": {"trecho": {"type": "string", "maxLength": 120}, "emocoes": {"type": "array", "maxItems": 3, "items": {"type": "string", "enum": EMOCOES}},
                                  "expressao_vocal": {"type": "array", "maxItems": 4, "items": {"type": "string", "enum": VOCAL}},
                                  "intensidade": {"type": "integer", "minimum": 0, "maximum": 5}}}},
               "justificativa": {"type": "string", "maxLength": 450},
               "alternativas": {"type": "array", "maxItems": 2, "items": {"type": "object", "properties": {
                   "intencao": {"type": "string", "enum": INTENCOES}, "o_que_diferenciaria": {"type": "string", "maxLength": 200}}}},
               "dublagem": {"type": "string", "maxLength": 500}}}


def vram_mib():
    try:
        return int(subprocess.run(["nvidia-smi", "--query-gpu=memory.used", "--format=csv,noheader,nounits"],
                                  capture_output=True, text=True, timeout=20).stdout.split()[0])
    except Exception:
        return None


def audio_janela(it):
    x, sr = juiz.ler_wav(os.path.join(VOZ, f"{it['titulo']}.wav"))
    dur = it["fim"] - it["inicio"]; folga = max(0.0, (30 - dur) / 2)
    a, b = max(0.0, it["inicio"] - folga), it["fim"] + folga
    return base64.b64encode(juiz.wav_bytes(x[int(a * sr):int(b * sr)], sr)).decode(), round(a, 2)


def usuario(it, ini_audio):
    linhas = [("→ " if l.get("esta") else "  ") + f"[{l['inicio_global']:.1f}s] " + (f"{l['falante']}: " if l.get("falante") else "") + l["texto"]
              for l in it["conversa"]]
    base = it["inicio"] - it["fala_inicio"]
    palavras = " ".join(f"{p['texto']}({base + p['inicio']:.2f}-{base + p['fim']:.2f}s)" for p in it["palavras"])
    txt = (f"Conversa (a fala analisada tem →; quem fala: {it.get('quem') or 'não identificado'}):\n" + "\n".join(linhas) +
           f"\n\nFala analisada: \"{it['texto']}\"\nPalavras com tempo no episódio: {palavras}")
    if ini_audio is not None:
        txt += f"\n\nO áudio anexado é a voz separada (sem música) da janela que começa em {ini_audio:.1f}s do episódio."
    return txt


roteiro = json.load(open(ROTEIRO, encoding="utf-8"))
itens = json.load(open(os.path.join(roteiro["saida"], "itens.json"), encoding="utf-8"))
saida = json.load(open(SAIDA, encoding="utf-8")) if os.path.exists(SAIDA) else {}
tempos = []
v0 = vram_mib()
for k, it in enumerate(itens):
    if it["id"] in saida:
        continue
    msg = {"role": "user"}
    ini_audio = None
    if VOZ:
        b64, ini_audio = audio_janela(it)
        msg["images"] = [b64]
    msg["content"] = usuario(it, ini_audio)
    corpo = {"model": MODELO, "stream": False, "think": False, "format": ESQUEMA, "options": {"temperature": 0, "num_predict": 2000, "num_ctx": 8192},
             "messages": [{"role": "system", "content": SISTEMA}, msg]}
    t0 = time.time()
    try:
        q = urllib.request.Request("http://127.0.0.1:11434/api/chat", data=json.dumps(corpo).encode(), headers={"Content-Type": "application/json"})
        saida[it["id"]] = json.loads(json.loads(urllib.request.urlopen(q, timeout=900).read())["message"]["content"])
    except Exception as e:  # resposta ilegível: fica sem análise
        saida[it["id"]] = {"erro": str(e)}
    tempos.append(time.time() - t0)
    print(MODELO, "áudio" if VOZ else "texto", k + 1, "/", len(itens), it["id"], (saida[it["id"]].get("intencao") or {}).get("principal"), flush=True)
    json.dump(saida, open(SAIDA, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
v1 = vram_mib()
saida["_modelo"] = {"nome": MODELO, "audio": bool(VOZ), "s_por_pedido_mediana": round(float(np.median(tempos[1:] or tempos)), 1) if tempos else None,
                    "primeiro_pedido_s": round(tempos[0], 1) if tempos else None,
                    "vram_mib_com_modelo": v1, "vram_mib_antes": v0}
json.dump(saida, open(SAIDA, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print(json.dumps(saida["_modelo"], ensure_ascii=False))
