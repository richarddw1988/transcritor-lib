# LoRA do gemma3 12B para a intenção (ironia, sarcasmo, deboche, provocação)

O Mistral Medium 3.5 128B classifica a intenção melhor (AUC 0,86 no MUStARD++), mas roda camada a camada do disco
(6–8 s por fala). Aqui o gemma3 12B, que a lib já usa pelo Ollama, aprende a imitar as chances do Mistral nas 6
intenções (1463 falas de Malcolm E01–E04 rotuladas por ele; as 50 da marcar2 e ±15 s em volta ficaram fora).

O Ollama não treina, então usamos os pesos completos (`google/gemma-3-12b-it` pela cópia aberta `unsloth/gemma-3-12b-it`,
licença Gemma, baixada com o OK do usuário em 2026-12-08). Desde 2026-12-14 tudo roda no contêiner `treino-gemma3` e os
pesos ficam só no volume `treino-gemma3-pesos`: a cópia do `D:` e o ambiente do Windows (`dados/gemma3/.venv`, torch 2.9.1
cu128, transformers 5.0, peft, bitsandbytes) foram apagados com o OK do usuário. O volume é a única cópia:
uma limpeza de volumes sem uso no Docker o apaga (refazer = baixar 23 GB).

| Script | O que faz |
|---|---|
| `quantizar.py` | Uma vez: grava `<modelo>-nf4` (7,3 GB). Quantizar na hora passa de 20 GiB na placa e o Windows joga pesos na memória do sistema (80–800 s por passo). |
| `treinar_intencao.py <pasta> [--retomar] [--guardar 352] [--teste 20]` | Desde o v2 soma os rótulos do Mistral (1.463 falas) e os do Nemotron 3 Ultra (4.758). A cada 25 passos grava `estado.pt`; o arquivo `PAUSAR` na pasta do treino solta a GPU e `--retomar` continua do mesmo passo. QLoRA r16 nas camadas de texto (65,5 M pesos), mesmo pedido do `intencao_exemplos.py` (`intencao_formato.py`), perda KL entre a chance dos dígitos 1–6 e a do Mistral; 10% para avaliação (KL, acerto, AUC do não literal). Pico 8,9 GiB, 28 s por passo de 8 falas. |

Medir depois: `.claude/skills/transferir-prosodia/scripts/intencao_lora.py` (mesma saída do Ollama, com `--lora
<pasta>/pontos/passo-N`) e `auc_intencao.py` (MUStARD++). Pare o Speaches e descarregue o
Ollama antes (skill `gpu-compartilhada`).

## No Docker (`treino-gemma3`)

Para ver o treino no Docker Desktop, com o andamento na aba de logs. Mesmas versões do ambiente do Windows que treinou o
v2. Não é serviço da lib: projeto próprio do compose, nunca liga sozinho. Os comandos rodam nesta pasta
(`scripts/treino/gemma3`), no PowerShell.

Os pesos ficam num volume (`treino-gemma3-pesos`, 30 GB), não numa pasta do Windows: medido em
2026-12-14, o volume lê a 0,52 GB/s e a pasta do Windows montada no contêiner, a 0,15 GB/s. A imagem tem 11,9 GB. No contêiner o passo leva 26,4 s
(25,5 s no Windows), com pico de 8,94 GiB.

Preparo (já feito nesta máquina; só se o volume sumir), no Git Bash. Baixe antes `unsloth/gemma-3-12b-it` (23 GB) para
`D:/Projetos/transcritor-dados/modelos/gemma-3-12b-it`; depois da cópia, a pasta do `D:` pode sair:

```bash
docker compose build
docker volume create treino-gemma3-pesos
cd /d/Projetos/transcritor-dados/modelos && tar cf - --exclude=.cache gemma-3-12b-it | \
  MSYS_NO_PATHCONV=1 docker run --rm -i -v treino-gemma3-pesos:/pesos alpine tar xf - -C /pesos
```

Falta a cópia em 4 bits (`gemma-3-12b-it-nf4`, 7,3 GB), que o `quantizar.py` grava ao lado dos pesos. O compose monta
`/pesos` só para leitura no treino, então rode com o volume montado para escrita (este comando não foi testado; no
Windows levou ~5 min):

```bash
MSYS_NO_PATHCONV=1 docker run --rm --gpus all -v treino-gemma3-pesos:/pesos -v "$(pwd -W):/codigo:ro" \
  --entrypoint python transcritor/treino-gemma3:torch2.9.1 -X utf8 /codigo/quantizar.py
```

Antes de treinar, libere a GPU (skill `gpu-compartilhada`). A versão é o nome da pasta em `dados/treinos/gemma3`:

```powershell
$env:VERSAO = 'v3'; docker compose up -d
```

- **Pausar:** botão de parar do Docker Desktop ou `docker stop treino-gemma3`. Ele termina o passo, salva e sai (até
  ~1 min; até ~12 min se estiver numa avaliação). O arquivo `dados/treinos/gemma3/<versão>/PAUSAR` também vale, mas só a
  cada 25 passos (~11 min).
- **Continuar:** `docker start treino-gemma3` (apague o `PAUSAR` antes, se usou).
- **Resultado:** o treino grava no volume `treino-gemma3-treinos`; ao parar ou terminar, pontos, logs e avaliação são
  copiados para `dados/treinos/gemma3/<versão>`.
- **Teste curto:** `$env:VERSAO = 'teste'; $env:OPCOES = '--teste 20'; docker compose up`.
- **Numa worktree**, `dados/` fica em outro lugar: defina `$env:TRANSCRITOR_DADOS = 'F:/Projeto/transcritor-lib/dados'`.

### Medir e converter no contêiner

Medir um ponto (GPU, ~2 min; em 2026-12-14 deu os mesmos números do
Windows):

```powershell
docker compose run --rm treino python -X utf8 /repo/.claude/skills/transferir-prosodia/scripts/intencao_lora.py /saida/v2-nemotron/resultados/1405.json /intencao/mustard/roteiro.json --lora /saida/v2-nemotron/pontos/passo-1405
```

Para levar ao Ollama, juntar o LoRA aos pesos e converter para GGUF f16 (só CPU, ~7 min); o GGUF sai em `dados/llama.cpp/tmp`:

```powershell
docker compose run --rm -e CUDA_VISIBLE_DEVICES=-1 -v "F:/Projeto/transcritor-lib/dados/llama.cpp:/llama" treino bash -c "mkdir -p /llama/tmp && python -X utf8 /repo/scripts/treino/gemma3/juntar.py /saida/v2-nemotron/pontos/passo-1405 /treinos/juntado && python -X utf8 /llama/fonte-b13084/convert_hf_to_gguf.py /treinos/juntado --outtype f16 --outfile /llama/tmp/gemma3-intencao-f16.gguf && rm -r /treinos/juntado"
```

## Levar ao Ollama (`gemma3-intencao`, 2026-12-09)

O Ollama 0.40 não aceita mais `ADAPTER` e não importa o gemma3 de safetensors; o caminho é GGUF:

1. No contêiner (segundo comando da seção anterior): `juntar.py` (W + 2·B·A, arquivo por arquivo; 24 GB em bf16, ~3 min)
   e `convert_hf_to_gguf.py` (~4 min, 23,5 GB; usa o `gguf-py` que vem no código-fonte, sem pip).
2. `dados/llama.cpp/bin/llama-quantize.exe <f16.gguf> dados/llama.cpp/tmp/gemma3-intencao-q4_k_m.gguf Q4_K_M` (~4 min, 7,3 GB).
3. `docker cp` do GGUF e do `Modelfile.intencao` para `/tmp` do contêiner e `docker exec ollama ollama create gemma3-intencao -f /tmp/Modelfile.intencao`; depois apague o GGUF do `/tmp`.

O `Modelfile.intencao` usa o template do treino (sistema no 1º turno do usuário). Medido: MUStARD++ 0,79, marcas 0,92,
0,51 s por fala (`intencao_exemplos.py --modelo gemma3-intencao` + `auc_intencao.py`).
