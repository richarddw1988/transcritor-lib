# Qwen3-TTS (pacote qwen-tts, Apache-2.0) sobre a imagem do dublador (torch/CUDA que já funcionam na RTX 3060).
# O qwen-tts fixa transformers 4.57.3; o gradio da demonstração não é preciso.
#   docker build -f qwen.Dockerfile -t transcritor/comparar-qwen .
FROM transcritor/dublador:omnivoice-0.2.4
RUN pip install --no-cache-dir --no-deps qwen-tts==0.1.1 \
 && pip install --no-cache-dir transformers==4.57.3 accelerate==1.12.0 onnxruntime sox
WORKDIR /s
ENTRYPOINT ["python"]
