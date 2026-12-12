---
name: retomar-apos-queda
description: Roteiro para conferir e retomar o trabalho da transcritor-lib depois de queda de energia, reinício do Windows, Docker Desktop que caiu ou sessão do Claude que morreu no meio de um treino, dublagem ou cadeia longa. Use quando o usuário disser "caiu a energia", "reiniciou", "veja onde parou", quando um log terminar com "unexpected EOF"/"error waiting for container", quando uma cadeia com nohup não tiver a linha final, ou ao voltar a uma sessão e não saber se o que estava rodando terminou.
---

# Retomar depois de uma queda

Fale em português do Brasil. Primeiro descubra **o que parou e onde**; só depois religue algo, e um trabalho de GPU por vez
(skill `gpu-compartilhada`).

## 1. O que aconteceu

```powershell
(Get-CimInstance Win32_OperatingSystem).LastBootUpTime     # a máquina reiniciou?
docker ps -a --format "{{.Names}} {{.Status}}"              # o que caiu (Exited 137 = morto pela queda) e há quanto tempo
```

- Log de contêiner terminando em `error waiting for container: unexpected EOF` = o Docker caiu, não o script.
- Uma cadeia (`dados/<assunto>/cadeia.sh`) escreve uma linha por etapa no `cadeia.log`: a última linha diz onde parou.
  Cuidado ao esperar por "falhou" num log antigo: compare só as linhas depois do último "cadeia começa".

## 2. Docker Desktop

- Se não subiu, abra o Docker Desktop (só abrir; não mexa nas configurações).
- Confira que os discos do WSL continuam no F::
  `Select-String CustomWslDistroDir $env:APPDATA\Docker\settings-store.json` → `F:\\Docker\\wsl`.
  Se tiver voltado para o C:, **não troque pela tela nem pelo arquivo**: avise o usuário (mudar a configuração do Docker
  pede a frase escrita dele). O `docker_data.vhdx` vazio em `C:\Users\richa\AppData\Local\Docker\wsl\disk` não se apaga
  sem a frase dele.
- `docker images` e `docker volume ls`: as imagens `transcritor/*` e os volumes (`transcritor-dublador-hf`,
  `emocao-cache`, `transcritor_separador-cache`...) devem estar lá; se sumiram, o disco do WSL não foi achado — pare e avise.

## 3. Ollama

- O contêiner `ollama` tem `restart: unless-stopped` e sobe sozinho; os modelos ficam em `D:\Projetos\ollama\models`.
  Confira `curl http://127.0.0.1:11434/api/tags` (deve listar `gemma3:12b`). Se o D: não montou, o Ollama sobe vazio:
  avise, não baixe de novo.
- **Nunca** `docker stop`/`rm` no `ollama`; para liberar VRAM, só descarregar (`keep_alive: 0`).

## 4. Retomar o que estava rodando

- **Treino** (`treinar.py`): veja o último `passo-N` salvo (`--guardar`). Retome com `--inicial <pasta>/passo-N`
  `--passos <o que falta>` e `--lr` no valor em que a programação estava (o log mostra `lr=` no passo da queda), saída em
  outra pasta (`lora2/`), e anote isso no script da cadeia e no `docs/treino.md`. Recomeçar do zero só se não houver passo salvo.
- **Dublagem** (`transcritor dublar`): rode o mesmo `rodar.cmd` da versão; o cache (`PastaCache`) guarda o que já foi
  gerado, então ela retoma rápido. Lance desacoplado da sessão:
  `Start-Process -WindowStyle Hidden cmd.exe -ArgumentList '/c','<rodar.cmd>'`.
- **Cadeias** (`cadeia.sh`): são feitas para retomar (pulam etapas com saída pronta); relance com
  `nohup bash cadeia.sh > cadeia.saida.log 2>&1 &` de dentro da pasta.
- Contêiner de teste que ficou recriado com outro adaptador (`compose.vN.yml`): confira com
  `docker inspect dublador` (variável `DUBLADOR_LORA`) e volte ao `docker-compose.yml` quando a rodada acabar.

## 5. Git e arquivos

```powershell
git status
git fsck --no-dangling      # repositório inteiro depois de queda
git stash list
```

Arquivos de resultado pela metade (JSON truncado, mkv sem fim) se refazem; não confie neles.

## 6. Avisar

Diga ao usuário em poucas linhas: o que parou, a hora e o motivo (do log), o que foi retomado e de onde, e a nova previsão.

## 7. Vigiar sozinho (pedido do usuário, 2026-12-07)

O usuário não quer ter que perguntar "como está". Enquanto algo longo roda (cadeia, treino, download, bancada):
- deixe uma espera em segundo plano (Monitor no log da cadeia ou `until` com teto) que acorde **a cada 20–30 min** e
  rearme ao expirar; a cada acordada, leia o fim do log, a VRAM e os processos;
- falha com conserto conhecido (serviço reiniciando, JSON truncado, erro de script): conserte e retome sozinho, sem
  repetir trabalho que já terminou, e anote no fim;
- avise o usuário **só** no fim, numa falha que você não consegue consertar ou quando precisar de uma decisão dele;
  no meio, só o checklist de progresso (que não acorda ninguém).
