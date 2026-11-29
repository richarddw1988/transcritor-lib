# Medidor da dublagem da Transcritor lib (servidor.py): qualidade acústica pelo UTMOS22 strong (código em utmos22/, do
# SpeechMOS v1.2.0, MIT) e prosódia pelo Praat (praat-parselmouth): tom, intensidade, pausas e ritmo da voz original e
# da dublada. Tudo local. Parte da imagem do separador para reaproveitar o torch 2.5.1 + CUDA 12.4 (docker compose build
# separador antes). Os pesos do UTMOS (411 MB, release v1.0.0 do SpeechMOS) vão para o volume no 1º pedido.
FROM transcritor/separador:demucs-4.0.1

RUN pip install praat-parselmouth==0.4.7

WORKDIR /app
COPY servidor.py ./
COPY utmos22 ./utmos22

ENV AVALIADOR_PESOS=/root/.cache/avaliador
EXPOSE 8005
HEALTHCHECK --interval=30s --timeout=5s --start-period=30s \
  CMD python -c "import urllib.request; urllib.request.urlopen('http://127.0.0.1:8005/health', timeout=4)"
CMD ["python", "servidor.py"]
