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
- Dublagem (ouvir, medir, corrigir, dublar de novo): siga a skill do projeto `.claude/skills/avaliar-dublagem`
  (roteiro, réguas e scripts de medida) e atualize as lições dela ao fim de cada rodada.
- Engenharia do resto da lib (ASR, tradução, contrato JSON, API, serviços, modelo novo): siga a skill
  `.claude/skills/transcritor-lib-engineer` (regras, mapa do código e o que já foi testado).
