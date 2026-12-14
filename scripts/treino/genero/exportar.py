"""Exporta a calibração de gênero (calibrar.py: regressão logística no embedding médio de 1024 que a cabeça de gênero da
audeering já usa, treinada nas marcas do usuário sem o Malcolm E01) para o dublador: docker/dublador/genero/calibracao.json
({"media", "escala", "coef", "intercepto", "C", ...}). O servidor (/impressao) devolve então "genero_calibrado" e a lib
usa com OpcoesDublagem.GeneroCalibrado. Roda na imagem do dublador (sem GPU: os embeddings ficam em cache):
  docker run --rm -v <dados/testes/marcar-genero>:/m -v <scripts/treino/genero>:/s:ro -v <docker/dublador/genero>:/saida \
    --entrypoint python transcritor/dublador:omnivoice-0.2.4 /s/exportar.py /m /saida
Precisa de marcas novas (as usadas foram apagadas em 2026-12-14, ver calibrar.py): não rode só para refazer o arquivo.
"""
import json
import sys

sys.path.insert(0, "/s")
saida = sys.argv[2]
sys.argv = [sys.argv[0], sys.argv[1]]
import calibrar as c  # noqa: E402  (imprime a medida: grupo de fora e E01; deixa c.m treinado sem o E01)

escalador, logistica = c.m.steps[0][1], c.m.steps[1][1]
json.dump({"modelo": "audeering/wav2vec2-large-robust-24-ft-age-gender", "camada": "media do wav2vec2 (1024)",
           "classe_1": "homem", "C": c.C, "marcas": int(len(c.y)), "sem": "malcolm_e01",
           "media": [round(float(v), 6) for v in escalador.mean_], "escala": [round(float(v), 6) for v in escalador.scale_],
           "coef": [round(float(v), 6) for v in logistica.coef_[0]], "intercepto": round(float(logistica.intercept_[0]), 6)},
          open(f"{saida}/calibracao.json", "w"), indent=0)
print("exportado", saida)
