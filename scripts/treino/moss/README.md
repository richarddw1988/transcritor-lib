# Treino do MOSS-TTS v1.5 com a curva do ator

Teste (2026-12-08): o MOSS-TTS-Local-Transformer-v1.5 acerta as pausas escritas no texto, mas a intensidade não cai
na palavra certa (escuta cega_v48). Este treino ensina o modelo a seguir uma curva de tom e volume por quadro (80 ms):
na geração entra a curva do ator, alinhada pela duração pedida (`tokens`).

Roda no ambiente próprio do MOSS (`dados/moss-tts/.venv`, Transformers 5 + torch 2.9 cu128); o modelo e o codec ficam
em `D:/Projetos/transcritor-dados/modelos/moss-tts`. Os dados e os pontos vão para `dados/treinos/moss/<versão>/`.

| Script | O que faz |
|---|---|
| `preparar.py [saida]` | Pega as falas da dublagem brasileira já recortadas para o OmniVoice (`dados/treinos/omnivoice/v8/falas`, vozes de `base-v1-v4`, `v7`, `v8`, curvas de `v13/curvas`), filtra (fim limpo, resíduo ≤ −10 dB, 1–8 s, ≥ 5 falas da mesma voz), escolhe a referência (outra fala da mesma voz, ECAPA ≥ 0,6, 2–8 s) e codifica tudo com o codec. Grava `dados/codigos/<título>.pt`, `pares.json`, `resumo.json`. |
| `lora_curva.py` | LoRA escrito à mão (sem peft) em q/k/v/o do transformer global e o codificador da curva (3 → 256 → 2560, começa em zero). `salvar`/`carregar` para o treino e para a geração. |
| `treinar.py <pasta> [--teste 20]` | Treino: modelo congelado em bf16, LoRA r16 + codificador; 20% das amostras sem curva. Grava `pontos/passo-N` e a perda de avaliação com a curva, sem ela e com a curva de outra fala. `--retomar pontos/passo-N` continua de onde parou; `--so-curva --partir <ponto> --dados <pasta>` treina só o codificador (teste do sinal). |

Gerar com o ponto treinado: `.claude/skills/transferir-prosodia/scripts/moss_gerar.py` com o braço
`{"moss": true, "ref_lib": true, "tokens": true, "lora": "<pasta>/pontos/passo-N", "curva": true}` e a curva do ator
calculada por `curvas_do_ator.py` (mesma pasta de scripts). Depois, como sempre, `gerar_com_juiz.py` com o braço `moss`.

Cuidados medidos no teste de memória (`dados/moss-tts/teste_lora_curva.py`):
- o checkpointing do próprio MOSS dá gradiente NaN: fica desligado, por isso as falas vão até 8 s;
- LoRA só na atenção: 0,35 s/passo, pico 9,9 GiB (10,4 reservado) com até 239 linhas; atenção + MLP enche os 12 GB;
- ocupa a GPU sozinho: descarregue o Ollama (`keep_alive 0`) e pare os serviços da lib antes (skill `gpu-compartilhada`).
