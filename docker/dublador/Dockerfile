# Voz da dublagem da Transcritor lib: OmniVoice (k2-fsa) atrás de uma API HTTP pequena (servidor.py).
# Parte da imagem do separador para reaproveitar o torch 2.5.1 + CUDA 12.4 já baixado (docker compose build separador
# antes). Versão fixa do OmniVoice; os pesos (~3,3 GB) vão para o volume do cache do Hugging Face no 1º pedido.
FROM transcritor/separador:demucs-4.0.1

# transformers 5.3.0 (mínima do OmniVoice) roda com o torch 2.5.1; a 5.24 quebra na importação.
RUN pip install omnivoice==0.2.1 transformers==5.3.0
# Impressão da voz (ECAPA, speechbrain/spkrec-ecapa-voxceleb, Apache-2.0, ~89 MB baixados no 1º uso): agrupa as falas
# por personagem para cada um ganhar a sua voz na dublagem.
RUN pip install speechbrain==1.1.2

WORKDIR /app
COPY servidor.py lora.py curva.py ./
# Estimador de acústica v1 (scripts/treino/acustica): pesos (4,9 MB) e o código do modelo, para POST /acustica em CPU.
COPY acustica/ ./acustica/
COPY genero/ ./genero/

EXPOSE 8003
HEALTHCHECK --interval=30s --timeout=5s --start-period=30s \
  CMD python -c "import urllib.request; urllib.request.urlopen('http://127.0.0.1:8003/health', timeout=4)"
CMD ["python", "servidor.py"]
