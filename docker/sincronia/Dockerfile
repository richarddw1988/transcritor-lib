# Sincronia labial da Transcritor lib: LatentSync 1.5 (ByteDance) atrás de uma API HTTP pequena (servidor.py).
# Redesenha a boca de quem fala para acompanhar a voz dublada. Parte da imagem do separador para reaproveitar o
# torch 2.5.1 + CUDA 12.4 já baixado (docker compose build separador antes).
# Código: Apache-2.0, fixado no commit a229c39 (o main do repositório é o 1.6, mas roda os pesos do 1.5 com a
# configuração de 256 px). Pesos do 1.5 (OpenRAIL++, ~5,2 GB), VAE sd-vae-ft-mse (MIT, ~0,33 GB) e detector de rosto
# InsightFace buffalo_l (só uso não comercial, ~0,3 GB) são baixados no 1º pedido para o volume.
FROM transcritor/separador:demucs-4.0.1

RUN apt-get update \
 && apt-get install -y --no-install-recommends ffmpeg git g++ libgl1 libglib2.0-0 \
 && rm -rf /var/lib/apt/lists/*

# Versões do requirements.txt do LatentSync, menos o que só o treino e a interface usam (gradio, mediapipe, lpips).
# numpy fica no 1.x (o opencv 4.9 e o decord quebram com o 2.x, que as dependências do insightface puxariam).
RUN echo "numpy==1.26.4" > /tmp/restricoes.txt && export PIP_CONSTRAINT=/tmp/restricoes.txt \
 && pip install cython numpy==1.26.4 \
 && pip install torchvision==0.20.1 --index-url https://download.pytorch.org/whl/cu124 \
 && pip install diffusers==0.32.2 transformers==4.48.0 decord==0.6.0 accelerate==0.26.1 einops==0.7.0 \
      omegaconf==2.3.0 opencv-python-headless==4.9.0.80 python_speech_features==0.6 librosa==0.10.1 \
      scenedetect==0.6.1 ffmpeg-python==0.2.0 imageio==2.31.1 imageio-ffmpeg==0.5.1 huggingface-hub==0.30.2 kornia==0.8.0 \
      insightface==0.7.3 onnxruntime-gpu==1.21.0 DeepCache==0.1.1 matplotlib scipy

RUN git clone https://github.com/bytedance/LatentSync.git /opt/LatentSync \
 && git -C /opt/LatentSync checkout a229c39 \
 && rm -rf /opt/LatentSync/.git /opt/LatentSync/assets \
 && ln -s /pesos/checkpoints /opt/LatentSync/checkpoints

ENV HF_HOME=/pesos/hf
WORKDIR /opt/LatentSync
COPY servidor.py .

EXPOSE 8004
HEALTHCHECK --interval=30s --timeout=5s --start-period=30s \
  CMD python -c "import urllib.request; urllib.request.urlopen('http://127.0.0.1:8004/health', timeout=4)"
CMD ["python", "servidor.py"]
