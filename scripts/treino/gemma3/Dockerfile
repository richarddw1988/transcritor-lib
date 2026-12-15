# Treino do gemma3 12B (QLoRA da intenção) num contêiner, com o andamento na aba de logs do Docker Desktop.
# Mesmas versões do ambiente do Windows que treinou o v2 (2026-12-13). Os pesos ficam num volume, não na imagem.
FROM python:3.12-slim

ENV PIP_DISABLE_PIP_VERSION_CHECK=1 PIP_NO_CACHE_DIR=1 PYTHONUNBUFFERED=1 PYTHONDONTWRITEBYTECODE=1 \
    HF_HUB_OFFLINE=1 TZ=America/Sao_Paulo GEMMA3_PESOS=/pesos/gemma-3-12b-it INTENCAO_DADOS=/intencao

RUN apt-get update && apt-get install -y --no-install-recommends tzdata && rm -rf /var/lib/apt/lists/*
RUN pip install torch==2.9.1 --index-url https://download.pytorch.org/whl/cu128 \
 && pip install transformers==5.0.0 peft==0.22.0 bitsandbytes==0.51.0 accelerate==1.16.0 numpy==2.5.5 sentencepiece==0.2.3

WORKDIR /repo
CMD ["bash", "/repo/scripts/treino/gemma3/entrada.sh"]
