# LoRA do gemma3 12B para a intenção (ironia, sarcasmo, deboche, provocação)

O Mistral Medium 3.5 128B classifica a intenção melhor (AUC 0,86 no MUStARD++), mas roda camada a camada do disco
(6–8 s por fala). Aqui o gemma3 12B, que a lib já usa pelo Ollama, aprende a imitar as chances do Mistral nas 6
intenções (1463 falas de Malcolm E01–E04 rotuladas por ele; as 50 da marcar2 e ±15 s em volta ficaram fora).

O Ollama não treina, então usamos os pesos completos (`google/gemma-3-12b-it` pela cópia aberta `unsloth/gemma-3-12b-it`,
licença Gemma, baixada com o OK do usuário em 2026-12-08) em `D:/Projetos/transcritor-dados/modelos/gemma-3-12b-it`.
Ambiente próprio: `dados/gemma3/.venv` (torch 2.9.1 cu128, transformers 5.0, peft, bitsandbytes).

| Script | O que faz |
|---|---|
| `quantizar.py` | Uma vez: grava `<modelo>-nf4` (7,3 GB). Quantizar na hora passa de 20 GiB na placa e o Windows joga pesos na memória do sistema (80–800 s por passo). |
| `treinar_intencao.py <pasta> [--teste 20]` | QLoRA r16 nas camadas de texto (65,5 M pesos), mesmo pedido do `intencao_exemplos.py` (`intencao_formato.py`), perda KL entre a chance dos dígitos 1–6 e a do Mistral; 10% para avaliação (KL, acerto, AUC do não literal). Pico 8,9 GiB, 28 s por passo de 8 falas. |

Medir depois: `.claude/skills/transferir-prosodia/scripts/intencao_lora.py` (mesma saída do Ollama, com `--lora
<pasta>/pontos/passo-N`) e `auc_intencao.py` (MUStARD++ e as 40 marcas do usuário). Pare o Speaches e descarregue o
Ollama antes (skill `gpu-compartilhada`).

## Levar ao Ollama (`gemma3-intencao`, 2026-12-09)

O Ollama 0.40 não aceita mais `ADAPTER` e não importa o gemma3 de safetensors; o caminho é GGUF:

1. `dados/gemma3/.venv/Scripts/python -X utf8 scripts/treino/gemma3/juntar.py <pontos/passo-N> D:/Projetos/transcritor-dados/modelos/gemma-3-12b-intencao-v1`
   (W + 2·B·A, arquivo por arquivo; 24 GB em bf16, ~3 min).
2. `dados/gemma3/.venv/Scripts/python -X utf8 dados/llama.cpp/fonte-b13084/convert_hf_to_gguf.py <juntado> --outtype f16 --outfile dados/llama.cpp/tmp/gemma3-intencao-f16.gguf` (~3 min, 23,5 GB; usa o `gguf-py` que vem no código-fonte, sem pip).
3. `dados/llama.cpp/bin/llama-quantize.exe <f16.gguf> dados/llama.cpp/tmp/gemma3-intencao-q4_k_m.gguf Q4_K_M` (~4 min, 7,3 GB).
4. `docker cp` do GGUF e do `Modelfile.intencao` para `/tmp` do contêiner e `docker exec ollama ollama create gemma3-intencao -f /tmp/Modelfile.intencao`; depois apague o GGUF do `/tmp`.

O `Modelfile.intencao` usa o template do treino (sistema no 1º turno do usuário). Medido: MUStARD++ 0,79, marcas 0,92,
0,51 s por fala (`intencao_exemplos.py --modelo gemma3-intencao` + `auc_intencao.py`).
