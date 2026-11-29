# Avaliador da dublagem da Transcritor lib: Qwen2.5-Omni 7B (um modelo que ouve áudio) atrás de uma API HTTP pequena
# (servidor.py). Ouve a fala original e a dublada e devolve as notas (OpcoesDublagem.Avaliacao). Parte da imagem do
# separador para reaproveitar o torch 2.5.1 + CUDA 12.4 (docker compose build separador antes). Os pesos (~22 GB do
# repositório Qwen/Qwen2.5-Omni-7B) vão para o volume do cache do Hugging Face no 1º pedido; o serviço carrega só a parte
# que entende áudio e texto (thinker), em 4 bits.
FROM transcritor/separador:demucs-4.0.1

# transformers 5.3.0: a mesma do dublador (roda com o torch 2.5.1) e já tem o Qwen2.5-Omni; bitsandbytes para os 4 bits
# (o transformers 5.3 exige >= 0.46.1). O processador do Qwen2.5-Omni carrega também os de imagem e vídeo, que pedem
# pillow e torchvision (0.20.1 é a do torch 2.5.1).
RUN pip install transformers==5.3.0 accelerate==1.10.1 bitsandbytes==0.46.1 pillow  && pip install torchvision==0.20.1 --index-url https://download.pytorch.org/whl/cu124

WORKDIR /app
COPY servidor.py ./

EXPOSE 8005
HEALTHCHECK --interval=30s --timeout=5s --start-period=30s \
  CMD python -c "import urllib.request; urllib.request.urlopen('http://127.0.0.1:8005/health', timeout=4)"
CMD ["python", "servidor.py"]
