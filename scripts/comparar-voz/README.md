# Comparação de vozes com emoção

15 falas com emoção do Malcolm S01E01 (`falas.json`: tempo na mídia, original, texto em português, emoção para a
direção de ator, `etiqueta` no vocabulário do adaptador do OmniVoice e `voz` do personagem) geradas por:

| Variante | Como |
|---|---|
| `omnivoice-base`, `omnivoice-v4` | `scripts/treino/emocao/bancada.py` (amostra de voz por gênero, como a lib; v4 = adaptador do serviço) |
| `qwen-design` | Qwen3-TTS 12Hz 1.7B VoiceDesign: "A middle-aged man/woman … Brazilian accent" + direção de emoção |
| `qwen-custom` | Qwen3-TTS 12Hz 1.7B CustomVoice: falante pronto (Ryan / Serena) + a mesma direção |
| `chatterbox`, `chatterbox-neutro` | Chatterbox pt-BR dedicado clonando a amostra da bancada; exaggeration 0,7 / cfg 0,3 e o neutro 0,5 / 0,5 |

A `voz` foi decidida pelo tom mediano do original (`medir.py genero`) e conferida em quadros do vídeo: grito puxa o
tom de homem para 250–440 Hz (falas 1, 7–9), então o tom sozinho erra.

Os modelos novos ficam no volume `transcritor-comparar-voz-hf` (não no do dublador). `$S` = pasta de saída
(ex.: `dados\testes\escuta-emocao\comparacao-vozes`), `$C` = esta pasta, `$R` = raiz do repositório. Antes de usar a GPU,
siga a skill `gpu-compartilhada`.

```powershell
python $C\recortar.py "<Malcolm S01E01 ... DUAL 5.1.mkv>" $C\falas.json $S
docker run --rm -v ${S}:/saida -v ${C}:/s --entrypoint python transcritor/dublador:omnivoice-0.2.4 /s/medir.py bancada /s/falas.json /saida
docker run --rm --gpus all -e BANCADA_LIMITE_VRAM=0.9167 -v transcritor-dublador-hf:/root/.cache/huggingface -v $R\scripts\treino\emocao:/s -v $R\docker\dublador:/app -v ${S}:/saida --entrypoint python transcritor/dublador:omnivoice-0.2.4 /s/bancada.py /saida/falas_bancada.json /saida omnivoice-base omnivoice-v4=/root/.cache/huggingface/emocao/v4
docker build -f $C\qwen.Dockerfile -t transcritor/comparar-qwen $C
docker run --rm --gpus all -v transcritor-comparar-voz-hf:/root/.cache/huggingface -v ${C}:/s -v ${S}:/saida transcritor/comparar-qwen /s/qwen.py design /s/falas.json /saida
docker run --rm --gpus all -v transcritor-comparar-voz-hf:/root/.cache/huggingface -v ${C}:/s -v ${S}:/saida transcritor/comparar-qwen /s/qwen.py custom /s/falas.json /saida
docker build -f $C\chatterbox.Dockerfile -t transcritor/comparar-chatterbox $C
docker run --rm --gpus all -e HF_HUB_DISABLE_XET=1 -v transcritor-comparar-voz-hf:/root/.cache/huggingface -v ${C}:/s -v ${S}:/saida transcritor/comparar-chatterbox /s/chatterbox_ptbr.py /s/falas.json /saida
docker run --rm -v transcritor-dublador-hf:/root/.cache/huggingface:ro -v ${S}:/saida -v ${C}:/s --entrypoint python transcritor/dublador:omnivoice-0.2.4 /s/medir.py medidas /s/falas.json /saida original omnivoice-base omnivoice-v4 qwen-design qwen-custom chatterbox chatterbox-neutro
docker run --rm --gpus all -e HF_HUB_OFFLINE=1 -v transcritor-dublador-hf:/root/.cache/huggingface:ro -v $R\docker\dublador:/app -v ${S}:/saida -v ${C}:/s --entrypoint python transcritor/dublador:omnivoice-0.2.4 /s/medir.py impressao /s/falas.json /saida original omnivoice-base omnivoice-v4 qwen-design qwen-custom chatterbox chatterbox-neutro
python $C\pagina.py $C\falas.json $S $S\escuta-vozes.html omnivoice-base omnivoice-v4 qwen-design qwen-custom chatterbox chatterbox-neutro
```

`HF_HUB_DISABLE_XET=1`: o download pelo Xet falhou por rede uma vez; pelo caminho antigo passou. Pico de VRAM: cada
script grava `torch.cuda.max_memory_allocated` (`tempos.json` / `medidas.json`); o do `nvidia-smi` sai de um laço
`nvidia-smi --query-gpu=memory.used --format=csv,noheader,nounits -lms 500` durante a execução.

Sotaque na instrução (só OmniVoice sem adaptador): as 15 falas mais as 4 de `falas-marcas.json` (101–104, com
`[sigh]`/`[laughter]`) num `falas.json` só, no formato da bancada (`emocao` = `etiqueta`), geradas duas vezes —
como está e com `-e BANCADA_SOTAQUE=` — e juntas numa página (`original/` das 101–104 = recorte das falas 15, 11, 4 e 2):

```powershell
python $C\pagina.py $S\falas.json $S\wavs $S\escuta-sotaque.html com-sotaque sem-sotaque
```

Timbre do mesmo personagem entre as falas (2026-11-29; o usuário ouviu o timbre mudar de uma fala para outra): as
mesmas 19 falas geradas de novo com `-e BANCADA_SEMENTES=4` (cada fala com 4 sementes; fica a de timbre mais perto
da amostra pelo ECAPA), com e sem sotaque. As amostras `ref_*.wav` saem iguais (hash) às da rodada do sotaque, e onde
ganha a semente 0 a fala sai igual à da rodada de 1 semente; por isso as de 1 semente foram reaproveitadas. A medida
`medidas` agora grava também `mesma_voz_dp`, o desvio da semelhança entre falas da mesma voz. Na página, `--ordem=pagina`
deixa a mesma versão na mesma coluna em todas as falas, para ouvir em sequência as falas de um personagem:

```powershell
docker run --rm --gpus all -e BANCADA_LIMITE_VRAM=0.9167 -e HF_HUB_OFFLINE=1 -e BANCADA_SEMENTES=4 -e BANCADA_SOTAQUE= -v transcritor-dublador-hf:/root/.cache/huggingface:ro -v $R\scripts\treino\emocao:/s -v $R\docker\dublador:/app -v $T\sem-sotaque-4s:/saida --entrypoint python transcritor/dublador:omnivoice-0.2.4 /s/bancada.py /saida/falas.json /saida base
docker run --rm -v transcritor-dublador-hf:/root/.cache/huggingface:ro -v $T\sem-sotaque-4s:/saida -v ${C}:/s --entrypoint python transcritor/dublador:omnivoice-0.2.4 /s/medir.py medidas /saida/falas.json /saida base
python $C\pagina.py $T\falas.json $T\wavs $T\escuta-timbre.html --ordem=pagina "--titulo=..." "--aviso=..." com-sotaque sem-sotaque sem-sotaque-4s
```

| Variante (19 falas) | ECAPA com a amostra (média / pior) | Mesma voz (média ± desvio) | Tempo por fala |
|---|---|---|---|
| com sotaque, 1 semente (lib hoje) | 0,667 / 0,485 | 0,537 ± 0,122 | 2,28 s |
| sem sotaque, 1 semente | 0,684 / 0,527 | 0,578 ± 0,105 | 2,09 s |
| com sotaque, melhor de 4 | 0,715 / 0,563 | 0,595 ± 0,106 | 8,76 s |
| sem sotaque, melhor de 4 | 0,713 / 0,587 | 0,621 ± 0,106 | 8,24 s |

Tempo por fala inclui o ECAPA de cada candidata; pico de VRAM 3438 MiB em todas. Gênero da impressão igual ao do
personagem em todas as falas das 4 variantes.
