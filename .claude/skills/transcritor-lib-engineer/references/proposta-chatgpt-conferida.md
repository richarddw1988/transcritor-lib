# Proposta do ChatGPT conferida contra o repositório (05/12/2026)

O pacote original (`transcritor-lib-engineer.zip`: SKILL.md, 4 referências, schema JSON, CSV de benchmark e um script
PowerShell) foi escrito sem ver o código. Cada afirmação foi conferida; ficou na skill só o que bate ou acrescenta.

## O que já existe na lib (a proposta pedia para criar)

| Proposta | Na lib |
|---|---|
| `IGpuResourceCoordinator`, fila com uma carga pesada por vez | `VezGpu` (trava entre processos, prioridade do tempo real) + `CoordenadorGpu` + `IDescarregavel` (`DescarregarModelosEntreEtapas = true`) + skill `gpu-compartilhada` |
| Worker Python isolado por contrato local | contêineres Docker por HTTP em 127.0.0.1 (Speaches, separador, dublador, avaliador, sincronia) |
| `ITranscriptionEngine` | `IMotorTranscricao` (com contexto e temperatura) |
| `ITranslationAdapter`, `IDubbingCoordinator` | `ITradutor`, `AdaptadorDublagemOllama`, `IDublador` |
| Glossário de nomes próprios | `Vocabulario` (lista de nomes) e `Glossario` da tradução |
| Confiança e palavras incertas | `confianca` por palavra no JSON; `ouvida` quando a correção trocou |
| Áudio 5.1: não fazer downmix cego | canal central do 5.1 + Demucs (`SepararVoz = Filmes`): 15,5% → 11,1% → 9,7–10,7% no filme |
| Chunks com offset absoluto, deduplicar na junção | `PedacosAudio` (30 s) e junção dos pedaços colados |
| Retomada / cache por hash | `Cache/` por SHA-256 do arquivo + identificador do motor |
| Diarização | agrupamento das falas por ECAPA + modelo de idade/gênero (`Falantes`, na dublagem) |
| Diagnóstico do ambiente (script PowerShell) | `scripts/preparar-ambiente.ps1`, `transcritor servicos` e `gpu.ps1` da skill `gpu-compartilhada` |

## Cortado por não bater com o projeto

- **Schema JSON novo (`schemaVersion`, `segments`, `startMs`...)**: o contrato já é o `ResultadoTranscricao`
  (`versao` = 2, `arquivo.faixa`, frases e palavras em segundos), lido pelo player. Um segundo formato quebraria o app.
- **Interfaces em inglês** (`IAudioExtractor`, `IModelRegistry`...): o código e os nomes são em português e os
  contratos equivalentes já existem.
- **"Modelos para benchmark" como se fossem novos**: Qwen3-ASR-1.7B + ForcedAligner-0.6B e o `large-v3-turbo` no arquivo
  já foram medidos (25/11 e 23/11) e não adotados — ver `docs/modelos.md`, "Modelos testados".
- **Segundo ASR só nos trechos incertos**: a variante com amostras do mesmo Whisper foi medida e não adotada (custa duas
  transcrições para pegar 1 de 4–5 erros); ROVER com outro modelo precisa de um sistema de qualidade parecida, e o único
  testado no filme (Qwen3-ASR) erra quase o dobro. Continua como ideia, não como arquitetura.
- **emotion2vec e Praat como avaliadores do pipeline; UTMOS "informativo"**: o UTMOS está certo (só informa). O emotion2vec
  é usado para **etiquetar o treino** de emoção, e na voz gerada quase não acha emoção (não decidir por ele); Praat
  (parselmouth) foi aprovado pelo Richardd em 05/12 para o medidor, ainda não entrou no código.
- **Instalação em `%USERPROFILE%\.claude\skills`**: as skills do projeto ficam versionadas em `.claude/skills/` do repo.
- **Script `diagnose-local-env.ps1`**: não copiado (repete o que já existe; não foi executado).
- **Avisos genéricos de licença dos filmes**: os dados de treino são títulos DUAL do próprio Richardd, de uso pessoal e
  local; os pesos que já têm licença não comercial estão anotados em `docs/modelos.md`.

## Mantido (e reescrito em português do projeto)

Princípios de ASR (áudio é a verdade, ASR separado da tradução, não inventar tempo por palavra, alinhamento forçado não
valida texto, incerteza visível, nada de degradação silenciosa) e o método de comparar modelos no áudio real com a mesma
normalização, olhando VRAM e tempo.

## Ideias novas que valem proposta (pedir OK antes de baixar ou medir)

1. **IBM Granite Speech 5.0 2B** (lançado em 21–22/10/2026; português e inglês, lista de termos, robustez a ruído).
   É o único candidato de ASR da proposta ainda não testado aqui. Antes: conferir licença, tamanho, VRAM em bf16, se
   devolve tempo por palavra (se não, precisa de alinhador depois, e o Qwen3-ForcedAligner já foi medido) e se roda num
   contêiner com a versão de torch que temos. Medir pela régua da skill (filme e episódio pela lib inteira primeiro).
   Fontes: https://huggingface.co/blog/ibm-granite/granite-speech-5 e
   https://www.marktechpost.com/2026/10/22/ibm-granite-speech-5-0-2b-release/
   **Levantado em 05/12/2026 (sem baixar):** Apache 2.0; 2 bi de parâmetros (codificador Conformer + granite-4.0-1b
   com LoRA); BF16 em safetensors (tamanho não publicado, ~4–5 GB estimados por 2 bi × 2 bytes), Q8_0 com 3,2–3,3 GB
   (Ollama `ibm/granite5-speech:2b`, llama.cpp); **não devolve tempo por palavra nem confiança**; trechos de até ~2 min;
   WER em português não publicado (só pontuação no CommonVoice PT); inglês 5,06% de média no Open ASR Leaderboard.
   VRAM: não publicada, não medida. Fonte: cartão em https://huggingface.co/ibm-granite/granite-speech-5.0-2b e
   https://ollama.com/ibm/granite5-speech.
   **Decisão do Richardd (05/12/2026): não testar agora.** Rever se sair versão com tempo por palavra ou WER em português.
2. **Treinar o large-v3 de novo, com trechos sem fala de texto vazio e mais títulos DUAL** — é o "treinar antes de
   baixar" e já está anotado em `docs/modelos.md` como o caminho para tentar de novo o LoRA do Whisper.
3. **Exportar WebVTT** além do SRT (`transcritor legenda`): pequeno, sem modelo novo; só se o player ou outro uso pedir.
