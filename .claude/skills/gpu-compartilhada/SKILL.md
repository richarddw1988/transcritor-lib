---
name: gpu-compartilhada
description: Dividir a GPU de 12 GB (RTX 3060) da transcritor-lib entre sessões do Claude e serviços (Speaches, separador, dublador, Ollama, treinos em contêiner). Use antes de qualquer coisa que ponha a GPU para trabalhar — `transcritor arquivo`/`dublar`/`tempo-real`, ligar um contêiner, treinar ou medir um modelo, rodar `preparar-ambiente.ps1` — e sempre que algo ficar lento ou parado sem motivo, a VRAM aparecer cheia, ou outra sessão avisar que vai usar ou liberou a GPU.
---

# GPU compartilhada

Uma GPU só (12 GB) e várias sessões trabalhando no mesmo projeto. Regra do usuário: **não usar a GPU se outra sessão
estiver usando**. No Windows, passar de 12 GB não dá erro: transborda para a memória comum e fica ~10x mais lento — dois
trabalhos juntos parecem travados (a separação de voz ficou em 0% por 15 min com o `gemma3:12b` de outra sessão
carregado).

## Antes de usar

```powershell
powershell -File .claude/skills/gpu-compartilhada/scripts/gpu.ps1
```

Mostra a memória usada, os contêineres ligados, os modelos carregados no Ollama e cada `transcritor.exe` com a pasta
(worktree) de onde roda — é assim que se sabe **de qual sessão** é o trabalho. A sessão de origem e as irmãs aparecem
na nota "Linked sessions" e em `list_sessions {"linked": true}`.

- **Livre** (nenhum `transcritor.exe`, menos de 2 GB usados): avise as sessões ligadas que podem querer a GPU
  (`SendMessage`, uma mensagem: o que vai rodar e por quanto tempo) e comece.
- **Ocupada por outra sessão:** não dispute. Pare o que for seu (`TaskStop` na sua tarefa em segundo plano; matar
  processo de outra sessão nunca), mande uma mensagem curta dizendo o que você precisa e espere a resposta "GPU livre",
  ou espere sem gastar turnos:
  `powershell -File .claude/skills/gpu-compartilhada/scripts/gpu.ps1 -Esperar` em segundo plano (volta quando ficar livre
  por 2 min). Uma `dublar` termina e logo outra começa: depois de uma rodada a outra sessão costuma medir (separador),
  então prefira o aviso dela ao "ficou livre por 2 min".
- **Ocupada por você mesmo** (contêiner que ficou ligado): a lib liga e desliga os serviços sozinha; fora dela, deixe
  um serviço de GPU por vez (`docker stop` no seu, nunca no que outra sessão está usando).
- **Ollama** (desde 2026-12-03): é compartilhado com outros programas da máquina (ia-english), compose próprio
  (`docker/ollama/docker-compose.yml`, projeto `ollama`) e fica sempre no ar. Nunca dê `docker stop ollama`: para liberar
  a GPU, tire o modelo (`curl.exe http://localhost:11434/api/generate -d '{"model":"<modelo>","keep_alive":0}'`,
  ou `transcritor liberar-gpu`); sem modelo carregado ele não ocupa a placa.

## Enquanto usa

- Trabalho longo (treino, lote de transcrição): rode em segundo plano e confira entre as fases se alguém pediu a GPU;
  pare entre fases, não no meio de um passo que não retoma.
- Limite cada processo PyTorch a 11 GB: `torch.cuda.set_per_process_memory_fraction(11 / 12)`.
- Meça e registre o pico de VRAM (`torch.cuda.max_memory_allocated`) do que for novo, em `docs/modelos.md`.

## Ao terminar ou pausar

Desligue o que você ligou fora da lib e avise as sessões que estavam esperando ("GPU livre: ... parados, X MiB em
uso"). Uma sessão que prometeu não usar a GPU até o seu aviso fica parada sem ele.

Depois, a limpeza (CLAUDE.md, "Como trabalhar"): ao fim de cada rodada, rode `.\scripts\checar-espaco.ps1`, deixe o que a rodada criou na pasta do assunto dentro de `dados\` (ver `docs/manual.md`, seção 3, "A pasta dados"), remova os contêineres parados e as imagens de teste daquela rodada e liste ao usuário o que sobrou e quanto ocupa; apagar o que custa horas para refazer, ou um modelo, continua pedindo o OK dele. `docker rm` nos contêineres de teste que você
criou (bancada, treino, medida); os serviços do compose ficam.
