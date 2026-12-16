# Instruções do projeto transcritor-lib

## Idioma
Fale com o usuário em português do Brasil. Código, nomes e documentação também em português.

## Escopo
A lib faz só o trabalho pesado (transcrição, tradução, análise, dados). Interface — player, legenda na tela,
clique na palavra — é outro projeto que consome a lib; não ponha nada de UI aqui.

## Documentação sempre atualizada (obrigatório)
Toda mudança que afete o que está abaixo atualiza os documentos **no mesmo commit**:

| Se mudar... | Atualize |
|---|---|
| Um modelo de IA (padrão, troca, novo teste ou medição) | `docs/modelos.md` (tabelas "em uso" e "testados", data no topo), README (tabela de serviços), `appsettings.json` do Cli, padrões em `Opcoes*.cs`, `scripts/preparar-ambiente.ps1` |
| Imagem Docker, porta ou comando de serviço | `docker-compose.yml`, `docs/modelos.md`, `docs/manual.md` (seções 3, 6 e 9), README |
| Pré-requisito ou passo de instalação | `docs/manual.md` (seções 2 e 3), `scripts/preparar-ambiente.ps1` (checagem correspondente), README (começo rápido) |
| Comando ou opção do Cli | `docs/manual.md` (seção 4) — confira com `transcritor <comando> --help` |
| API pública da lib | `docs/manual.md` (seção 5) e `tests/Transcritor.Tests/ExemplosDoManualTests.cs` (os exemplos precisam compilar) |
| Opção de configuração | `docs/manual.md` (seção 6) e `appsettings.json` do Cli |
| Requisito de hardware/VRAM medido | `docs/modelos.md` (requisitos e VRAM) |

Antes de dizer que o ambiente está pronto para outra pessoa, teste num clone limpo:
`git clone` numa pasta temporária, `dotnet build`, `dotnet test` e `.\scripts\preparar-ambiente.ps1 -SemTempoReal`
(preparo completo: gera `dados/`, que não vem no clone; `-SemTempoReal` evita recriar o WhisperLiveKit apontando para
o clone, porque o projeto do compose tem nome fixo). Deve terminar com "Ambiente pronto".

## Como trabalhar
- Antes de trocar um modelo padrão, meça (qualidade e tempo) e registre os números em `docs/modelos.md`;
  não escreva número que não foi medido — diga "não medido".
- Antes de baixar um modelo ou imagem nova, veja se dá para **treinar (fine-tune/LoRA) um dos modelos que já usamos**
  para a mesma coisa (a lib já tem `scripts/treino/` e o OmniVoice traz o código de treino); se der, proponha isso
  primeiro. Ao propor ou baixar um modelo novo, confira se ele **cabe na GPU junto com os outros** (12 GB; VRAM de cada
  um na tabela de `docs/modelos.md`) ou se a lib precisa descarregar os outros antes dele, e diga isso ao usuário.
- A solução compila sem avisos (`TreatWarningsAsErrors`) e os testes passam antes de cada commit.
- Commits com mensagem descritiva em português; push para `origin/main` quando o usuário pedir ou já tiver
  combinado.
- Mídias de teste e `*.transcricao.json` não vão para o Git (`.gitignore`).
- Limpeza depois de cada trabalho (pedido do usuário, 2026-12-03): ao fim de cada rodada, rode `.\scripts\checar-espaco.ps1`, deixe o que a rodada criou na pasta do assunto dentro de `dados\` (ver `docs/manual.md`, seção 3, "A pasta dados"), remova os contêineres parados e as imagens de teste daquela rodada e liste ao usuário o que sobrou e quanto ocupa; apagar o que custa horas para refazer, ou um modelo, continua pedindo o OK dele. Nada de pasta de trabalho
  solta em `F:\Projeto`: tudo fica em `dados\` (fora do Git).
- Dublagem (ouvir, medir, corrigir, dublar de novo): siga a skill do projeto `.claude/skills/avaliar-dublagem`
  (roteiro, réguas e scripts de medida) e atualize as lições dela ao fim de cada rodada.
- Engenharia do resto da lib (ASR, tradução, contrato JSON, API, serviços, modelo novo): siga a skill
  `.claude/skills/transcritor-lib-engineer` (regras, mapa do código e o que já foi testado).
- Outras skills do projeto (`.claude/skills`, versionadas): `gpu-compartilhada` (dividir a GPU), `treinar-voz-emocao`
  (adaptador de emoção), `pagina-escuta-cega` (mandar versões para o usuário ouvir e decidir), `retomar-apos-queda`
  (queda de energia/Docker/sessão), `voice-performance-lab` (análise acústica de um trecho de voz: Praat, curva de tom,
  roteiro de correção do TTS; dependências em `.venv-medidas`, ver `.claude/skills/avaliar-dublagem/scripts/voz_praat.py`).
  O usuário liberou criar skills novas que ajudem no projeto (2026-12-05): em português, curtas, com os scripts que já usamos.

## Qual skill usar

| Situação | Skill |
|---|---|
| Ouviu a dublagem e listou problemas; dublar/redublar; medir furos, sincronia, gênero, volume | `avaliar-dublagem` |
| Entonação, ênfase na palavra, curva, ritmo/pausas, picote; qualquer script que gere vozes de teste pelo dublador | `transferir-prosodia` (juiz e `gerar_com_juiz.py`) |
| Bancada de números que gera vozes (sem escuta): adaptador, curva, conjunto de 11 tipos | `transferir-prosodia` (`juiz.bancada`: média só das aprovadas) e `treinar-voz-emocao` (bancadas de `scripts/treino/emocao`) |
| Medir a atuação do ator (tom, volume, ênfase, pausas, ritmo; mapa de atuação) | `transferir-prosodia` (`juiz.perfil_ator`, `conjunto_atuacao.py`, `bancada_atuacao.py`; na lib, `MapaDeAtuacao`) |
| Avaliar a emoção da dublagem sem ouvir (contra a dublagem profissional da mesma fala; por palavra, contra o ator) | `avaliar-dublagem` (`scripts/juiz_emocao.py`, `--palavras`) |
| Tradução/adaptação para a dublagem: gênero de quem fala e de quem ouve, ênfase, sílabas por trecho, testar outro LLM ou instrução | `avaliar-dublagem` (`scripts/traducao_medida.py`) |
| Mandar um antes/depois da nossa dublagem (sempre em pacote: original inglês + profissional, nossa antes + depois, prompt com mapa) | `avaliar-dublagem` (`scripts/pacote_antes_depois.py`) |
| Mandar qualquer coisa para o usuário ouvir e escolher | `pagina-escuta-cega` (só depois do juiz) |
| Treinar/medir adaptador de emoção, curva ou ritmo do OmniVoice | `treinar-voz-emocao` |
| Antes de pôr a GPU para trabalhar (serviço, treino, dublagem, medição) | `gpu-compartilhada` |
| Transcrição, alinhamento, tradução, contrato JSON, API, Cli, serviços; avaliar modelo novo | `transcritor-lib-engineer` |
| Queda de energia, Docker caído, sessão morta, log sem linha final | `retomar-apos-queda` |
| Análise acústica de um trecho de voz (Praat, tom, roteiro de correção) | `voice-performance-lab` |

Regras que valem para todas:
- **Página de escuta só depois do juiz** (`transferir-prosodia/scripts/juiz.py`): o `montar_pagina.py` recusa sem o
  relatório ou com versão reprovada (a versão atual da lib entra com `"atual": true`).
- **Scripts de teste geram como a lib**: pelo dublador com `"modelo": "edwixx/omnivoice-brpt-v15"` explícito, a
  referência com o texto que ela diz de verdade e o encaixe na janela pelo ritmo do ffmpeg (use `gerar_com_juiz.py`).
- **Bancada também passa pelo juiz**: toda voz gerada para medir número vai por `juiz.bancada` (ou `juiz.barreira`);
  a média sai só das aprovadas, com o número de reprovadas ao lado. Voz com vazamento ou picote distorce a média.
- **Antes de escrever script novo**, procure um que já faça (scripts das skills e `scripts/treino/emocao/README.md`) e
  estenda. Script de teste que fica fora do Git (`dados/testes`) e vira ferramenta vai para a pasta `scripts/` da skill.
- **Conferência automática**: `transferir-prosodia/scripts/checar_scripts.py` acusa script que gera voz sem o juiz
  ou sem o modelo explícito; o gancho do projeto (`.claude/settings.json`) roda isso em cada Write/Edit. Script escrito
  pelo Bash (heredoc) não passa pelo gancho: rode `python .claude/skills/transferir-prosodia/scripts/checar_scripts.py`
  antes de executar.
