# Lições do treino de emoção da voz

## Como o OmniVoice é usado na dublagem (o treino precisa imitar isto)

- A referência de cada personagem **não é a voz do ator**: é uma voz criada pelo próprio OmniVoice pela instrução
  ("male, middle-aged, portuguese accent") lendo uma frase fixa (`Dublador.AmostraVoz`). Cada fala clona essa amostra
  com a instrução `portuguese accent`. Por isso o treino usa referência **neutra** de outra fala da mesma voz.
- Na geração, a sequência é estilo (`<|denoise|>` + idioma + instrução) → texto da referência + texto → tokens da
  referência → alvo mascarado. No treino isso se consegue com `clean_start_token_idx` = tamanho da referência no
  rótulo da amostra: o processador do pacote põe o `<|denoise|>`, não calcula perda na referência e não descarta a
  condição.
- A referência é levada a RMS 0,1 na geração (`create_voice_clone_prompt`); o treino normaliza referência e alvo igual.
  O volume da fala dublada quem acerta é a lib (`SeguirIntensidade`), não o modelo.
- A biblioteca recusa instrução fora da lista dela (`_resolve_instruct`); o servidor deixa passar as etiquetas de
  emoção **na ordem do treino** (`portuguese accent, angry, shouting`) e continua conferindo o resto.

## Armadilhas

- `transcritor arquivo` grava `<mídia>.transcricao.json` **ao lado da mídia**: rodar na mídia DUAL com `--idioma pt`
  sobrescreveria a transcrição em inglês que a dublagem usa. Extraia a faixa PT para um `.pt.mka` noutra pasta.
- O serviço separador devolve a voz a **16 kHz** (serve para transcrever); para treinar voz isso ensinaria som abafado.
  `preparar.py` roda o mesmo Demucs na imagem do dublador e guarda a 24 kHz.
- Volume e tom do treino têm de ser medidos **como a lib mede na dublagem** (canal central a 8 kHz, `VozGerada.Nivel`
  e `Entonacao.Tom`, portados em `preparar.py`); com outra conta (pYIN na voz separada), o modelo de texto veria números
  diferentes no treino e no uso.
- A instrução da etiqueta existe em dois lugares (`etiquetar.py` e `AdaptadorDublagemOllama.InstrucaoEmocao`); o teste
  `Instrucao_da_etiqueta_e_a_mesma_do_treino` quebra se divergirem. Mudou a instrução: etiquete e treine de novo.
- A imagem do dublador não tem `peft` nem `tensorboard`: o LoRA é o `docker/dublador/lora.py` (sem download) e o
  `treinar.py` tira o tensorboard do `Accelerator` do `OmniTrainer`.
- Processo com CUDA + `multiprocessing` com fork pode travar: `preparar.py` usa `spawn` e só os filhos sem CUDA.
- Arquivos lidos por teste em C#: o checkout no Windows pode ter CRLF (`ReplaceLineEndings`).
- Outra sessão costuma rodar `dublar` seguidos e depois medir com o separador: combine pela mensagem "GPU livre"
  (skill `gpu-compartilhada`), não só pelo processo sumir.
