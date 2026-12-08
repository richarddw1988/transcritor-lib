"""Risadas da dublagem brasileira para o treino de emoção do OmniVoice (adaptador v8), achadas no áudio original.

Sem legenda (decisão do usuário, 2026-12-01: nada de marcar risada pela SDH). Em cada título DUAL:
1. Na voz separada em inglês (16 kHz, `scripts/treino/risada`), os candidatos são os sons de voz fora das frases, como
   `Dublador.SonsDeVoz` da lib: quadros de 20 ms a até 20 dB do p75 das frases, fora das frases ±0,1 s, pausas de até
   0,15 s juntas, de 0,25 a 2 s, a até 1,5 s de uma frase. As frases são as da transcrição PT (a dublagem segue o tempo
   do original), já que os títulos não têm transcrição em inglês.
2. O detector de risada da lib (v4 e v5 juntos: a menor das duas redes, cada uma com a maior janela de 0,96 s com o
   centro no candidato) dá a probabilidade; fica o candidato com 0,7 ou mais.
3. Na voz separada PT-BR (24 kHz, preparar.py), no mesmo trecho ±0,3 s, o som é o maior trecho com voz (até 25 dB
   abaixo do nível mediano das falas) fora das palavras da transcrição PT, de 0,25 a 2,5 s (como preparar_sons.py).
4. Claque e risada não dublada: se a risada PT é o mesmo som da voz em inglês (correlação normalizada acima de
   `MESMO_SOM` com até 50 ms de atraso), é som do original que ficou na faixa dublada (a claque das séries, ou o ator
   sem dublagem), não a risada do dublador: fica de fora.
5. Parte com tom (autocorrelação > 0,5 a 70–500 Hz nos quadros ativos, como `Risada.Medir`) na risada PT: fica a de até
   `TOM_MAX`; a soprada (até `TOM_SOPRADA`) entra `REPETIR_SOPRADA` vezes no treino (campo "repetir"). A dublagem
   profissional também canta: assim o adaptador aprende a risada soprada, como a do ator.

Imagem do dublador (tokenizador de áudio do OmniVoice), com a GPU livre:
  docker run --rm --gpus all -v transcritor-dublador-hf:/root/.cache/huggingface -v <dados/treinos/deteccao/risada>:/det:ro \
    -v <dados/treinos/omnivoice/v8>:/v8:ro -v <dados/treinos/omnivoice/v7>:/v7:ro -v <dados/treinos/omnivoice/base-v1-v4>:/v0:ro -v <saida>:/saida \
    -v <scripts/treino>:/s:ro --entrypoint python transcritor/dublador:omnivoice-0.2.4 /s/emocao/preparar_risadas.py
Os títulos: os que têm voz em inglês em /det/voz e voz PT em /v8/voz, /v7/voz ou /v0/voz (as falas vêm de /v8/falas ou
/v7/falas; /v8 é opcional).
Ficam de fora os de teste: malcolm_e01 (mídia de teste da dublagem), sorveteiro e *_TESTE.
Saída: /saida/<nome>.json (como preparar_sons.py, mais probabilidade, parte com tom e "repetir") e <nome>.tokens.pt;
/saida/resumo.json com quantas entraram por título; com a SDH em /det/sdh, a precisão do detector (só para conferir).
"""

import glob
import json
import os
import sys

import numpy as np
import soundfile
import torch

sys.path.insert(0, "/s/risada")
import risada as R  # noqa: E402

TAXA_PT = 24000
RMS_ALVO = 0.1
LIMIAR = 0.7
TOM_MAX = 0.6
TOM_SOPRADA = 0.45
REPETIR_SOPRADA = 3
MESMO_SOM = 0.5
FORA = ("malcolm_e01", "sorveteiro")


def quadros_db(x, taxa, passo=0.02):
    h = int(passo * taxa)
    n = len(x) // h
    return 10 * np.log10((x[: n * h].reshape(n, h) ** 2).mean(1) + 1e-12), np.arange(n) * passo


def trechos(mascara, t, passo=0.02, juntar=0.15):
    tr = []
    for q in np.flatnonzero(mascara):
        if tr and t[q] - tr[-1][1] <= juntar:
            tr[-1][1] = t[q] + passo
        else:
            tr.append([t[q], t[q] + passo])
    return tr


def parte_com_tom(x, taxa):
    """Como Risada.Medir (lib): quadros de 40 ms a cada 10 ms; ativos a até 20 dB do pico; tom = autocorrelação > 0,5."""
    h, fr = int(0.01 * taxa), int(0.04 * taxa)
    lo, hi = taxa // 500, taxa // 70
    db, tom = [], []
    for i in range(0, max(0, len(x) - fr), h):
        q = x[i:i + fr]
        db.append(20 * np.log10(np.sqrt(np.mean(q ** 2)) + 1e-9))
        q = q - q.mean()
        if (q ** 2).mean() < 1e-7:
            tom.append(False)
            continue
        ac = np.correlate(q, q, "full")[fr - 1:]
        k = lo + np.argmax(ac[lo:hi])
        tom.append(ac[k] / ac[0] > 0.5)
    if not db:
        return 0.0
    db, tom = np.array(db), np.array(tom)
    ativo = db > db.max() - 20
    return round(float(tom[ativo].mean()), 2)


def mesmo_som(voz_en, voz_pt, ini, fim):
    """Maior correlação normalizada entre a voz em inglês e a PT (16 kHz) no trecho, com até 50 ms de atraso."""
    import torchaudio.functional as F
    en = voz_en[int(ini * R.TAXA):int(fim * R.TAXA)]
    pt = F.resample(torch.from_numpy(voz_pt[int(ini * TAXA_PT):int(fim * TAXA_PT)].copy()), TAXA_PT, R.TAXA).numpy()
    n = min(len(en), len(pt))
    en, pt = en[:n] - en[:n].mean(), pt[:n] - pt[:n].mean()
    melhor, lag = 0.0, int(0.05 * R.TAXA)
    for d in range(-lag, lag + 1, 8):
        a, b = (en[d:], pt[:n - d]) if d >= 0 else (en[:n + d], pt[-d:])
        den = np.sqrt((a ** 2).sum() * (b ** 2).sum())
        if den > 0:
            melhor = max(melhor, float((a * b).sum() / den))
    return round(melhor, 2)


def candidatos(voz_en, frases):
    db, t = quadros_db(voz_en, R.TAXA)
    nas = np.zeros(len(t), bool)
    livre = np.ones(len(t), bool)
    for a, b in frases:
        nas |= (t >= a) & (t < b)
        livre &= ~((t >= a - 0.1) & (t < b + 0.1))
    if not nas.any():
        return []
    lim = np.percentile(db[nas], 75) - 20
    inicios = np.array([a for a, _ in frases])
    fins = np.array([b for _, b in frases])
    return [(a, b) for a, b in trechos((db >= lim) & livre, t)
            if 0.25 <= b - a <= 2 and np.any((a - fins <= 1.5) & (inicios - b <= 1.5))]


def probabilidade(voz_en, a, b, redes):
    n = int(R.JANELA * R.TAXA)
    centros = np.arange(a, b + 1e-9, R.PASSO) if b - a > R.JANELA else [(a + b) / 2]
    lote = []
    for c in centros:
        x = voz_en[max(0, int((c - R.JANELA / 2) * R.TAXA)):][:n]
        lote.append(R.logmel(np.pad(x, (0, n - len(x)))))
    lote = torch.stack(lote)
    with torch.no_grad():
        return min(float(torch.sigmoid(m(lote)).max()) for m in redes)


def risada_pt(voz_pt, db, t, limiar, livre, a, b):
    janela = (t >= a - 0.3) & (t < b + 0.3) & livre & (db >= limiar)
    tr = [x for x in trechos(janela, t) if 0.25 <= x[1] - x[0] <= 2.5]
    return max(tr, key=lambda x: x[1] - x[0]) if tr else None


def main() -> None:
    os.makedirs("/saida", exist_ok=True)
    redes = []
    for v in ("v4", "v5"):
        m = R.Detector()
        m.load_state_dict(torch.load(f"/det/{v}/modelo.pt", map_location="cpu", weights_only=True))
        redes.append(m.eval())
    from huggingface_hub import snapshot_download
    from transformers import AutoFeatureExtractor, HiggsAudioV2TokenizerModel

    torch.cuda.set_per_process_memory_fraction(11 / 12)
    caminho = os.path.join(snapshot_download("k2-fsa/OmniVoice"), "audio_tokenizer")
    extrator = AutoFeatureExtractor.from_pretrained(caminho)
    tokenizador = HiggsAudioV2TokenizerModel.from_pretrained(caminho, device_map="cuda:0").eval()

    resumo = {"limiar": LIMIAR, "tom_max": TOM_MAX, "tom_soprada": TOM_SOPRADA, "mesmo_som": MESMO_SOM, "repetir_soprada": REPETIR_SOPRADA, "titulos": {}}
    for arq_en in sorted(glob.glob("/det/voz/*.wav")):
        nome = os.path.basename(arq_en)[:-4]
        arq_falas = next((a for a in (f"/v8/falas/{nome}.json", f"/v7/falas/{nome}.json") if os.path.exists(a)), None)
        base = next((d for d in ("/v8", "/v7", "/v0") if os.path.exists(f"{d}/voz/{nome}.wav")), None)
        if nome in FORA or "_TESTE" in nome or arq_falas is None or base is None:
            continue
        voz_en, taxa = soundfile.read(arq_en, dtype="float32")
        assert taxa == R.TAXA
        voz_pt, taxa = soundfile.read(f"{base}/voz/{nome}.wav", dtype="float32")
        assert taxa == TAXA_PT
        falas = json.load(open(arq_falas, encoding="utf-8"))
        trans = json.load(open(f"{base}/midias/{nome}.pt.mka.transcricao.json", encoding="utf-8"))
        frases = [(f["inicio"], f["fim"]) for f in trans["frases"]]
        palavras = [(p["inicio"], p["fim"]) for f in trans["frases"] for p in (f.get("palavras") or [])]

        db, t = quadros_db(voz_pt, TAXA_PT)
        nas_falas = np.zeros(len(t), bool)
        for f in falas:
            nas_falas |= (t >= f["inicio_fala"]) & (t < f["fim_fala"])
        limiar_pt = np.median(db[nas_falas]) - 25
        livre = np.ones(len(t), bool)
        for a, b in palavras:
            livre &= ~((t >= a - 0.05) & (t < b + 0.05))

        cands = candidatos(voz_en, frases)
        achadas, sons, iguais = [], [], 0
        for a, b in cands:
            p = probabilidade(voz_en, a, b, redes)
            if p < LIMIAR:
                continue
            achadas.append((a, b, p))
            pt = risada_pt(voz_pt, db, t, limiar_pt, livre, a, b)
            if pt is None or (sons and pt[0] < sons[-1]["fim"]):
                continue
            ini, fim = pt
            igual = mesmo_som(voz_en, voz_pt, ini, fim)
            if igual > MESMO_SOM:
                iguais += 1
                continue
            tom_pt = parte_com_tom(voz_pt[int(ini * TAXA_PT):int(fim * TAXA_PT)], TAXA_PT)
            if tom_pt > TOM_MAX:
                continue
            vizinha = min(range(len(falas)), key=lambda i: max(0.0, falas[i]["inicio_fala"] - fim, ini - falas[i]["fim_fala"]))
            sons.append({"tipo": "[laughter]", "texto": "[laughter]", "inicio": round(float(ini), 2), "fim": round(float(fim), 2),
                         "vizinha": vizinha, "probabilidade": round(p, 3), "mesmo_som": igual,
                         "tom_parte": tom_pt, "tom_parte_original": parte_com_tom(voz_en[int(a * R.TAXA):int(b * R.TAXA)], R.TAXA),
                         "repetir": REPETIR_SOPRADA if tom_pt <= TOM_SOPRADA else 1})

        tokens = []
        with torch.no_grad():
            for s in sons:
                trecho = voz_pt[int(s["inicio"] * TAXA_PT):int(s["fim"] * TAXA_PT)]
                rms = float(np.sqrt(np.mean(trecho ** 2)))
                trecho = np.clip(trecho * (RMS_ALVO / rms) if rms > 0 else trecho, -1, 1)
                hop = tokenizador.config.hop_length
                trecho = trecho[: len(trecho) - len(trecho) % hop]
                entrada = extrator(raw_audio=trecho, sampling_rate=TAXA_PT, return_tensors="pt").to("cuda")
                tokens.append(tokenizador.encode(entrada["input_values"]).audio_codes.squeeze(0).to(torch.int16).cpu())
        torch.save(tokens, f"/saida/{nome}.tokens.pt")
        json.dump(sons, open(f"/saida/{nome}.json", "w", encoding="utf-8"), ensure_ascii=False, indent=0)

        r = {"minutos": round(len(voz_en) / R.TAXA / 60, 1), "candidatos": len(cands), "risadas_no_original": len(achadas), "som_do_original_na_dublagem": iguais,
             "no_treino": len(sons), "sopradas": sum(s["repetir"] > 1 for s in sons)}
        sdh = f"/det/sdh/{nome}.srt"
        if os.path.exists(sdh):  # só conferência: a SDH não escolhe nada
            marcas = [(x, y) for x, y, txt in R.ler_srt(sdh) if R.RISADA.search(txt)]
            r["sdh_risadas"] = len(marcas)
            r["achadas_na_sdh"] = sum(any(a < y + 0.5 and b > x - 0.5 for x, y in marcas) for a, b, _ in achadas)
        resumo["titulos"][nome] = r
        print(nome, r, flush=True)
    tot = resumo["titulos"].values()
    resumo["total"] = {k: sum(r[k] for r in tot) for k in ("risadas_no_original", "no_treino", "sopradas")}
    json.dump(resumo, open("/saida/resumo.json", "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    print("total", resumo["total"], flush=True)


if __name__ == "__main__":
    main()
