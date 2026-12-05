---
name: transcritor-lib-engineer
description: Engenharia da transcritor-lib fora dos fluxos que já têm skill própria — transcrição (ASR), alinhamento, tradução, contrato JSON, API pública, Cli, serviços Docker, coordenação da GPU — e avaliação de modelo novo (ASR, alinhador, TTS). Use ao projetar, implementar, revisar ou depurar código da lib, ao propor arquitetura ou ao comparar/propor um modelo de IA, mesmo que o usuário não fale em "engenharia".
---

# Engenharia da transcritor-lib

Fale em português do Brasil. Esta skill é o mapa de entrada: diz como a lib é **de verdade**, as regras do Richardd e
o que já foi testado, para não propor de novo o que já foi medido e reprovado. O `CLAUDE.md` do repositório continua
valendo inteiro (documentação no mesmo commit, sem avisos, testes passando).

Origem: proposta do ChatGPT (05/12/2026), conferida contra o código e reescrita. O que foi cortado e por quê está em
`references/proposta-chatgpt-conferida.md`.

## Qual skill usar

| Trabalho | Skill |
|---|---|
| Ouvir, medir, corrigir e redublar (`dublar`, Transcritor.Dublagem) | `avaliar-dublagem` |
| Treinar o adaptador de emoção da voz (LoRA do OmniVoice) | `treinar-voz-emocao` |
| Qualquer coisa que use a GPU (rodar, treinar, medir, ligar contêiner) | `gpu-compartilhada` — **antes** de começar |
| O resto da lib: ASR, tradução, contratos, Cli, serviços, modelos novos | esta |

## Regras do Richardd (não negociáveis)

- **Tudo local, sem API paga, nenhum áudio sai da máquina.** Inclui avaliação e juiz automático.
- **Nada de opção, flag ou remendo por cena/cenário.** Quando um caso falha, ele vira dado de treino ou de validação;
  correção de expressão (risada, sussurro, entonação, grito) vem de **treino com as dublagens profissionais dos títulos
  DUAL**, não de regra de pós-processamento. Proponha treino antes de regra nova. Mudança estrutural e treino esperam o OK dele.
- **A escuta dele decide a adoção** de tudo o que muda o que se ouve. Medida serve para achar a causa e não piorar o resto.
- **Juízes reprovados:** Qwen2.5-Omni 7B (acertou 2 de 13, o acaso) e UTMOS (1 de 13, Spearman −0,09). Não proponha
  "IA que dá nota" sem calibrar contra as escolhas dele; o UTMOS fica só informativo.
- **Ollama nunca é desligado** (compartilhado com o ia-english; no PC ele já roda num compose próprio). A lib só tira o
  modelo da VRAM (`IDescarregavel`), nunca dá `docker stop` nele.
- **Treinar antes de baixar:** antes de modelo/imagem nova, veja se dá para fine-tune/LoRA de um modelo que já usamos.
  Ao propor um modelo novo, diga tamanho, licença, VRAM e se cabe nos 12 GB junto com os outros. **Não baixe nem rode
  benchmark sem o OK dele.**
- **Dados pesados só em `F:\Projeto\transcritor-lib\dados\<assunto>\`** (fora do Git), nada solto em `F:\Projeto`.
  Ao terminar: espaço em disco, apagar sobras (rascunhos, contêineres e imagens de teste), dizer o que sobrou; apagar
  algo caro de refazer pede OK.
- **Escopo:** a lib faz o trabalho pesado; player, legenda na tela e clique na palavra são outro projeto (WPF + LibVLC).
- **Número só medido.** Sem medida, escreva "não medido". Benchmark de fabricante não vale como medida nossa.
- Nunca use `dados/gravacoes` (voz do usuário) como referência de voz.

## Como a lib é hoje (confira no código antes de afirmar)

Projetos em `src/`:
- **Transcritor.Core** — contratos (`Contratos/`), modelos do JSON (`Modelos/ResultadoTranscricao.cs`), `JsonTranscricao`,
  `Gpu/VezGpu.cs` (vez na GPU entre processos por arquivo de trava), `Legendas/LegendaSrt.cs`.
- **Transcritor.Arquivo** — `TranscritorArquivo`: extração e conversão por ffmpeg (`Midia/`), separação da voz
  (Demucs, canal central do 5.1), pedaços de áudio (`PedacosAudio`), reparo de trechos em loop (`ReparadorTrechos`),
  lacunas e legenda (`Lacunas*`), vocabulário/lista de nomes (`Vocabulario`), conferência de idioma, cache por hash
  (`Cache/`), `CoordenadorGpu` (uma etapa por vez, para o tempo real ocioso).
- **Transcritor.TempoReal** + **Captura** — microfone/sistema (WASAPI) → WhisperLiveKit.
- **Transcritor.Traducao** — Ollama (`translategemma`, `gemma3`), glossário, correção, homófonos (BERT ONNX na CPU),
  análise de sentido, adaptação para dublagem.
- **Transcritor.Dublagem** — tradução falada, encaixe no tempo, falantes (ECAPA + idade/gênero), OmniVoice, avaliação.
- **Transcritor.Dicionario** — Wiktionary em SQLite. **Transcritor.Cli** — comandos (`transcritor <comando> --help`).

Contratos que já existem (use-os; não crie interface paralela): `IMotorTranscricao` (WAV 16 kHz mono → texto com tempo
por palavra, contexto e temperatura), `ITranscritorArquivo`, `ITradutor`, `ICorretorTranscricao`, `IAnalisadorSentido`,
`IDublador`, `IAvaliacaoDublagem`, `IDescarregavel` (tira o modelo da GPU entre etapas), `IServicoVerificavel`,
`IPreparavelTempoReal`.

Serviços (Docker, `docker-compose.yml`; modelos e VRAM em `docs/modelos.md`): Speaches (`faster-whisper-large-v3`,
arquivo), WhisperLiveKit (`large-v3-turbo`, tempo real), separador (Demucs), dublador (OmniVoice + fine-tune pt-BR +
adaptador de emoção), avaliador (medidas de sinal), sincronia e Ollama. Os modelos Python rodam nesses
contêineres e a lib fala com eles por HTTP local — o "worker isolado" já é assim.

**Contrato JSON:** é o `ResultadoTranscricao` (`versao`, `arquivo{hash, duracao, idioma, faixa}`, `frases[]{inicio,
fim, texto, traducao, palavras[]{texto, inicio, fim, confianca, ouvida}, sentido, blocos}`), tempos em segundos, camelCase.
A dublagem grava o seu relatório (`.dublagem.json`, `JsonDublagem`). **Não crie outro schema.** Campo novo: opcional
(nulo nos JSON antigos), sobe `JsonTranscricao.VersaoFormato` com uma linha dizendo o que entrou, atualiza o manual
(seção 5) e `tests/Transcritor.Tests/ExemplosDoManualTests.cs`.

## Princípios de transcrição (valem para qualquer mudança no ASR)

- O áudio é a verdade; legenda e contexto ajudam a grafar (nomes), não a inventar fala. A lib já usa a legenda para
  corrigir o que o Whisper ouviu: essa correção precisa casar com o áudio.
- ASR e tradução são etapas separadas: transcreva no idioma falado, traduza depois.
- Não invente tempo por palavra (dividir a frase pelo número de palavras). Alinhamento forçado só alinha: texto errado
  ganha tempo bonito.
- Incerteza visível: a `confianca` por palavra já vai no JSON (< 0,5 marca ~1% das palavras e acerta metade).
- Nada de degradação silenciosa: modelo menor, CPU, idioma forçado ou alinhamento que falhou aparecem no resultado ou no log.
- Áudio longo vai em pedaços (o arquivo inteiro de uma vez deu 55% de erro no filme: loops e falas puladas).

## Avaliar um modelo novo (ASR, alinhador, voz)

1. Leia "Modelos testados" em `docs/modelos.md` e `docs/pesquisa-asr.md`. Resumo do ASR em 05/12/2026: **em uso**
   `faster-whisper-large-v3` (arquivo) e `large-v3-turbo` (tempo real). **Já testados e não adotados no arquivo:**
   `large-v3-turbo` (WER 8,1% x 6,0%, pulou frase), Qwen3-ASR-1.7B + Qwen3-ForcedAligner-0.6B (melhor em frases curtas,
   quase o dobro do erro no filme: 17,7–20,7% x 10,1%; inventou grunhidos), LoRA do large-v3 nas legendas (inventou
   texto em trecho sem fala). Só pesquisa: Voxtral, Parakeet TDT v3, Canary-1B-v2, Granite 4.0 Speech.
2. Testar de novo um reprovado só com motivo novo (versão nova, outro uso) e dizendo isso.
3. Proponha antes de baixar: nome, origem, tamanho, licença, VRAM, se cabe junto com os outros ou se a lib precisa
   descarregar os outros, e o que se espera ganhar. Espere o OK.
4. Régua de transcrição do projeto, sempre contra o modelo em uso, mesma normalização de texto:
   - **o uso real primeiro:** filme de 2 h e episódio do Malcolm contra a legenda SDH (`scripts/treino/filme_wer.py`,
     erro por trecho, nomes certos, palavras fora de qualquer legenda) **passando pela lib inteira** (pedaços, voz
     separada, reparo), não em trechos recortados;
   - frases curtas: FLEURS pt/en, CORAA (português espontâneo), AMI (reunião), gravações do usuário (`avaliar-fala`);
   - tempo total, pico de VRAM (`torch.cuda.max_memory_allocated` ou `nvidia-smi`), falhas.
   Modelo que ganha nas frases curtas e perde no filme não é adotado (foi o caso do Qwen3-ASR).
5. Registre tudo em `docs/modelos.md` (tabelas e data no topo) no mesmo commit, adotado ou não, e como testar de novo.
6. Limpe: imagens e pesos do teste saem do disco, salvo se ele quiser guardar.

## Antes de dar por pronto

- `dotnet build` sem avisos e `dotnet test` passando; testes do caso real, não um `if` para a cena.
- Documentos do quadro do `CLAUDE.md` atualizados no mesmo commit.
- Diga o que foi medido e o que não foi; liste o que ficou no disco e o que foi apagado.
