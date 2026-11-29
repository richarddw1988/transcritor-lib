# Chatterbox pt-BR (ResembleAI/Chatterbox-Multilingual-pt-br, MIT) sobre a imagem do dublador.
# O pacote chatterbox-tts do PyPI (0.1.7) só carrega o multilíngue v2; o carregador do pt-BR dedicado (T3 pt_br +
# S3Gen v3) está no código do Space oficial da Resemble, fixado aqui numa revisão.
#   docker build -f chatterbox.Dockerfile -t transcritor/comparar-chatterbox .
FROM transcritor/dublador:omnivoice-0.2.4
RUN pip install --no-cache-dir transformers==4.46.3 diffusers==0.29.0 resemble-perth==1.0.1 conformer==0.3.2 \
      s3tokenizer omegaconf resampy \
 && python -c "from huggingface_hub import snapshot_download as d; d('ResembleAI/Chatterbox-Multilingual-TTS-pt-br', repo_type='space', revision='9e515821e826e207cd617a0fdd0223899ed108ea', allow_patterns=['chatterbox/*'], local_dir='/opt/cbx')"
ENV PYTHONPATH=/opt/cbx
WORKDIR /s
ENTRYPOINT ["python"]
