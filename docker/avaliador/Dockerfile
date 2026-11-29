# Medidor da dublagem da Transcritor lib: medidas acústicas locais, sem modelo de linguagem (servidor.py). A naturalidade
# vem do UTMOS22 strong (tarepan/SpeechMOS, MIT); tom, intensidade e pausas são medidos no sinal com o librosa. Não dá
# nota de emoção. Parte da imagem do separador para reaproveitar o torch 2.5.1 + torchaudio + CUDA 12.4 (docker compose
# build separador antes). O código e os pesos do UTMOS (~400 MB, GitHub) vão para o volume no 1º pedido (TORCH_HOME).
FROM transcritor/separador:demucs-4.0.1

RUN pip install librosa==0.10.2.post1

ENV TORCH_HOME=/root/.cache/medidor/torch
WORKDIR /app
COPY servidor.py ./

EXPOSE 8005
HEALTHCHECK --interval=30s --timeout=5s --start-period=30s \
  CMD python -c "import urllib.request; urllib.request.urlopen('http://127.0.0.1:8005/health', timeout=4)"
CMD ["python", "servidor.py"]
