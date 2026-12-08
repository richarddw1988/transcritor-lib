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
