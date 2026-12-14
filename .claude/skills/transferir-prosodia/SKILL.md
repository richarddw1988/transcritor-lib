---
name: transferir-prosodia
description: Fazer a voz dublada da transcritor-lib seguir a interpretação do ator original dentro da frase (curva de tom, volume, ênfase em palavras, pausas), não só uma etiqueta de emoção por fala. Use quando o usuário disser que a raiva/emoção "não cresce", "falta ênfase na palavra", "tons alternados na discussão", "analise o áudio em inglês", pedir ProsodyTrack, transferência de prosódia/estilo, comparar curva do ator com a dublagem, ou propor motor novo (F5-TTS, StyleTTS 2) para expressão. Use também para ritmo e pausas por palavra ("picotou", "atropelou", "a palavra fica lenta"), para o adaptador de curva/ritmo (v12, v13) e SEMPRE que um script gerar vozes de teste pelo dublador: o juiz (scripts/juiz.py) e o gerador com juiz (scripts/gerar_com_juiz.py) vêm daqui, antes de qualquer página de escuta.
---

# Transferência de prosódia (inglês → dublagem PT-BR)

Fale em português do Brasil. Esta skill nasceu da escuta da v37 (dez/2026) e de uma proposta do ChatGPT que o usuário
trouxe; ela guarda só o que foi conferido com a lib. Complementa `avaliar-dublagem` (rodada de escuta e régua geral) e
`treinar-voz-emocao` (adaptador LoRA de emoção).

## O problema, em uma frase

A lib manda **uma etiqueta de emoção por fala** ao OmniVoice ("raiva", "grito"). A curva dentro da frase — raiva que
cresce no fim, pico no começo e queda, ênfase numa palavra — se perde. Uma descrição (JSON, texto) não obriga o
gerador a obedecer: a informação precisa entrar como condição que o modelo usa, ou ser imposta e medida.

## Regras que valem aqui

- Modelos acima de regras: nada de flag/opção nova por cenário (ver CLAUDE.md e a memória "dublagem-sem-bypass").
  Um caminho que funcionar entra na lib como comportamento medido, depois da escuta do usuário.
- **Treinar antes de baixar.** Ordem obrigatória para fazer a voz seguir a curva:
  1. o que o OmniVoice já aceita (texto, sementes, referência, curva imposta e medida);
  2. adaptador LoRA do OmniVoice **condicionado na curva por palavra**, treinado com as dublagens profissionais DUAL;
  3. só então motor novo (F5-TTS, StyleTTS 2): antes de baixar, mostre tamanho, licença e VRAM contra 12 GB junto
     com os outros, e espere o OK.
- Não simular emoção só com volume ou velocidade; não confundir voz naturalmente aguda com emoção (sempre semitons
  relativos à mediana **do próprio falante**).
- Não escreva número não medido. O número orienta; **quem aprova é o ouvido do usuário** (página às cegas).
- GPU: siga `gpu-compartilhada`. Ollama nunca é parado.

## Passo 1 — medir o original por palavra (ProsodyTrack)

Para cada fala do trecho, na voz separada do inglês:
- palavras com início/fim (tempos de palavra do Whisper da lib);
- F0 pelo Praat (`praat-parselmouth`, janela ~10 ms) em **semitons relativos à mediana do falante**:
  `st = 12·log2(F0 / mediana(F0))`; por palavra: média, máximo e inclinação;
- volume RMS em dB por palavra, normalizado pela média da fala (o volume da gravação não é a emoção);
- duração da palavra, pausa depois dela, faixa de tom da fala (p95 − p5 em st);
- **ênfase**: palavras com tom e/ou volume bem acima da fala (marcar as 1–3 maiores).

Formato (um JSON por trecho, em `dados/testes/<rodada>/`, fora do Git até virar estrutura da lib):

```json
{ "fala": 12, "falante": "9", "inicio": 258.4, "fim": 261.1,
  "faixa_st": 13.2,
  "palavras": [ { "en": "quarter", "ini": 259.8, "fim": 260.2, "st": 7.9, "st_max": 10.1,
                  "db": 3.2, "pausa": 0.0, "enfase": 0.9, "pt": "quarto" } ] }
```

## Passo 2 — mapear para o português e conferir a tradução

- Cada palavra enfatizada no inglês precisa ter a palavra equivalente na fala PT (gemma ou posição relativa). Se a
  palavra da ênfase **sumiu da tradução**, isso é erro de tradução, não de voz (caso real: "And now THIS ONCE" perdeu
  o "desta vez"). Corrija pela régua da `avaliar-dublagem`.
- A curva não se copia sílaba a sílaba: o alvo é **forma e posição do pico** na palavra PT equivalente, adaptada à
  duração das palavras em português.

## Passo 3 — gerar com três braços (ablação)

Sempre compare, nos mesmos trechos:
- **A** sem emoção (adaptador padrão, sem etiqueta);
- **B** etiqueta de emoção como hoje;
- **C** condicionado na curva do ator (o caminho em teste).

O que já foi medido (Malcolm S01E01, 0:33/3:46/4:18/8:12, dez/2026), r = correlação da curva de tom com a do ator:
- v37 (etiqueta, adaptador v10): metade da faixa de tom do ator e pico no lugar errado, r −0,21 a 0,4;
- dublagem profissional BR: r 0,5–0,84 (dá para chegar lá);
- 1ª rodada (marcas no texto, melhor de 8 sementes, curva imposta): **gerada sem o modelo pt-BR** (o script não mandava
  `"modelo"` ao dublador, que caiu no OmniVoice puro); os números dela não valem, refeitos na v38 abaixo;
- **v38 (2026-12-06, modelo certo), 6 trechos, r médio com o ator**: sem emoção −0,01; etiqueta (v10) +0,18; adaptador
  **v11** (marcas `palavra^+2` / `*ênfase*` no texto, tiradas do inglês pela posição relativa) −0,03; curva do ator
  imposta pelo Praat sobre o v10: 0,95 (copia a curva), HNR 10–15 dB. Página `dados/testes/escuta-dublagem/entonacao-v38/`. **Escuta: a curva imposta (D) não foi
  escolhida em nenhum trecho** (8:12b "picotado e desregulado"); C (v11) 1×, v37 2×, v10 1×, sem emoção 1×; "melhorou,
  mas ainda não está próximo do real". Curva imposta por PSOLA está descartada;
- bancada do v11 fora do treino (marcas da própria dublagem profissional): r 0,46 com marcas, 0,38 sem, v10 0,42 — o
  modelo quase não obedece às marcas no texto (4.505 pares, 1.500 passos). Próximo passo de treino, se a escuta pedir:
  condição contínua (embedding da curva somado à condição) em vez de marcas no texto.
Atualize esta lista a cada rodada.

## Passo 4 — avaliar

Por fala, original × dublagem, nas palavras mapeadas:
- correlação da curva de tom (r) e do volume;
- faixa de tom (st) comparada à do ator;
- o pico cai na palavra PT equivalente? (sim/não);
- duração relativa e posição das pausas;
- qualidade da voz (HNR, jitter, shimmer pelo Praat) não pode cair; timbre (ECAPA) não pode cair;
- emotion2vec como vetor (similaridade), nunca como aprovação sozinho (acerto medido 0,79 na emoUERJ).
**Juiz obrigatório antes de qualquer página** (`scripts/juiz.py`). Para gerar e julgar, use
`scripts/gerar_com_juiz.py roteiro.json` (formato no começo do script: modelo explícito, referência com o texto real,
braço que só julga a versão atual); ele grava `<saida>/juiz.json` no formato que `montar_pagina.py` pede. Origem e
validação: `dados/testes/entonacao/gerar_v40.py` e `validar_juiz.py`. **Bancada de números** (sem escuta) também passa: `juiz.bancada(y, sr, texto, texto_ref)` por voz, média só das aprovadas e as reprovadas contadas (`bancada_atuacao.py`). `scripts/checar_scripts.py` acusa script que gera voz sem juiz ou sem o modelo explícito (roda sozinho no gancho de Write/Edit do projeto; script feito por heredoc no Bash, rode à mão). Pedido do usuário (2026-12-07) depois da v39,
que foi para a escuta com frases inventadas, fim cortado e voz de mulher num homem:
1. Gere N sementes por fala (8) **como a lib**: duração natural (sem `duracao`), encaixe na janela por mudança de
   ritmo do ffmpeg (0,9–1,3×), referência com o texto que ela diz de verdade, `"modelo": "edwixx/omnivoice-brpt-v15"`.
2. `juiz.barreira` em cada uma (Speaches ligado; dublador ligado para o gênero): reprova palavra a mais (vazamento do
   texto da referência), palavra a menos, fim cortado ou seco, gênero errado, mais de 25 estalos, saturação (pico a
   −0,5 dBFS ou mais, ou 3+ amostras cortadas: o v16 saturava e passava), voz falhada
   (HNR/jitter fora da referência), atropelo (> 8 sílabas/s), pausa > 0,7 s no meio, **picote** (silêncio ≥ 0,25 s
   onde o texto não tem pontuação), voz > 1,2× a janela. Pausa e picote são medidos pela energia (`juiz.silencios`):
   o Whisper estica as palavras sobre o silêncio e a pausa entre os tempos dele dá 0 — foi assim que a v37 do 8:12b,
   cortada em dois pedaços ("…simplesmente | acontecerem … | comigo"), passou na v40 e o usuário ouviu o picote.
   Aviso sem reprovar: `medidas.pausas_faltando` (pausa do ator ≥ 0,2 s sem silêncio na voz a até 1 palavra do mesmo
   lugar). Reprovar tiraria 4 das 15 vozes escolhidas: a ordem das palavras EN e PT difere e a posição erra.
3. Entre as aprovadas, a de maior `juiz.nota` — desde 2026-12-09 é só o r do tom por palavra contra o ator (`r_tom`);
   as outras partes vêm em `partes`, sem peso. Grave o relatório `{"versoes": {nome: {trecho: {"problemas": [...], ...}}}}`.
4. A página (`pagina-escuta-cega`) só monta com o relatório e todas as versões aprovadas; a versão atual da lib pode
   entrar reprovada com `"atual": true` (diga o problema dela na mensagem).
Validação nas escutas do usuário (v38 e v39, 10 trechos com escolha): a barreira pegou 10 dos 12 defeitos que ele
anotou; a nota acertou a versão escolhida em 3 de 10 (2 de 10 sem a barreira) — serve para ordenar sementes da mesma
versão, não para decidir entre versões. Quem decide é a escuta.
Depois, página de escuta às cegas: original fixo + versões sorteadas (A/B/C e a versão atual), o usuário escolhe e
salva o JSON. Nada vira padrão sem essa escuta.

**Medida de versão (2026-12-10): cosseno emotion2vec relativo ao personagem, na média.** emotion2vec+ large
(congelado, 5 trechos por fala, `dados/treinos/juiz/v2/extrair_prova.py`), ator e voz cada um menos o normal do seu
grupo, cosseno médio dos trechos. Nas marcas do usuário foi a única régua que pôs o v17 à frente (v17 0,37, v14 0,27,
v7 0,25, v15 0,22, como na escuta) e deu nota menor ao "nenhuma atende" que à escolhida (pares: 0,11 × 0,16); nos
pares DUAL separa a dublagem verdadeira da trocada com AUC 0,64 (melhor que tom 0,57 e volume 0,61). **Fala a fala
não serve**: acerta 3/11 escolhas, 23/49 par a par, 14/24 pares (acaso). Use para comparar versões ou passos na média
de muitas falas (sempre só as aprovadas pela barreira), nunca para escolher a voz de uma fala. Réguas que **não**
acompanham o ouvido (`docs/treino.md`, 4e): tom como o ator, tom como a dublagem profissional (40/69), juiz v1 (curva
prevista) e juiz v2 (cabeça treinada sobre o emotion2vec).

## Armadilhas já encontradas

- Chamando o dublador direto (scripts de teste), mande `"modelo": "edwixx/omnivoice-brpt-v15"` como a lib manda: sem
  isso o servidor gera com o `k2-fsa/OmniVoice` puro e o adaptador nem carrega (a 1ª rodada de testes se perdeu assim;
  sinal: todos os braços com números idênticos).

- Voz errada (mulher num homem de voz aguda): o gênero é votado pela média do grupo do personagem; quando o grupo
  junta duas pessoas, o voto sai errado. Conserto proposto: votar por fala quando o grupo diverge. Confira o gênero
  antes de medir a curva, senão a comparação não vale.
- Mixagem que iguala o ganho por fala apaga o volume extra de um grito; meça o volume depois da mixagem final.
- Tradução que troca o sentido ("fan" → "torcida" em vez de "ventilador") estraga a ênfase antes da voz.
- Duração forçada na janela da dublagem com texto longo (125 letras em 7,4 s) sai atropelada ("picotado e
  desregulado", v38 8:12b): gere como a lib (duração natural limitada a 0,9–1,15 da janela) e encurte o texto que não
  cabe. A duração natural do OmniVoice conta as marcas `^+2`/`*palavra*` como letras: com marcas, meça sem elas.
- Conte os saltos de amostra (|Δ| > 0,3) de cada voz gerada antes de mandar ouvir: o PSOLA (curva imposta) e alguns
  gritos do adaptador abrem estalos.

- **Texto da referência errado = frase inventada.** Na v38/v39 a referência (arquivo do cache da v37, que era uma fala e
  não a amostra desenhada) ia com o texto da `AmostraVoz` ("…adquirir os materiais opcionais do curso"): o OmniVoice
  falava o pedaço que "faltava" no começo da fala ("Os materiais do curso, você vai…"). Transcreva a referência e mande
  o texto dela; o juiz pega o vazamento e a lib também (`CriterioAvaliacao.VazamentoReferencia`).
- Duração pedida maior que a natural abre espaço para o modelo continuar o texto da referência: encaixe pelo ffmpeg.
- **A pausa pedida pela curva cai ±1 palavra (v15, 8:12b, 2026-12-08).** O braço `pausa` põe a pausa do ator no limite
  de palavra PT pela fração das letras, mas a voz a solta mais tarde (caiu antes de "comigo", não depois de
  "simplesmente"). Nem `alinhar_pausa` (fim das palavras pelo Whisper numa geração sem pausa: saiu idêntico), nem
  `desloca_pausa` −0,10/−0,15, nem reticências no texto puseram o silêncio entre "simplesmente" e "acontecendo": caiu
  dentro de "acontecendo" ou antes de "comigo". O juiz aprovou várias porque aceita qualquer pausa perto de uma pausa do
  ator: **confira a palavra antes e depois do silêncio** (Whisper + `juiz.silencios`) antes de dizer que a pausa entrou.
  As pausas do ator na voz separada saem com `pausas_do_ator` (18 dB abaixo do p90); `juiz.silencios` (40 dB abaixo do
  pico) não as acha.
- **Pausa pelo condicionamento do LoRA melhora a medida, não o ouvido (cega_v43, 2026-12-08).** A v15 subiu a bancada
  (pausa r 0,67→0,79), mas na escuta: 0:33 escolheu a v15 e 4:18a a v14, as duas com "ainda não está do jeito que
  pedi"; 3:46 nenhuma; 4:18b a v14. O OmniVoice só recebe a duração total da fala: o tempo de cada palavra e as
  micropausas do ator (0:33 "take <0,12 s> out <0,12 s> this <0,11 s> baby"; 8:12b "just <0,46 s> happen <0,49 s> to
  me") não têm por onde entrar. Próximo passo escolhido pelo usuário: levantar um motor que aceite duração por
  sílaba/fonema (tamanho, licença e VRAM antes de baixar). Escolhas em `dados/testes/entonacao/v14/cega_v43/escolhas.json`.
- **MOSS-TTS v1.5: pausa escrita no texto cai na palavra (2026-12-08).** `scripts/moss_gerar.py` gera o braço
  `{"moss": true}` (texto com `[pause 0.4s]` em `"texto_moss"`; `"tokens": true` = duração total da janela) no ambiente
  `dados/moss-tts/.venv`; o `gerar_com_juiz.py` só lê e julga. Rode os dois em sequência (o MOSS usa 8 GB: desligue o
  Speaches antes e ligue para o juiz). Pausas na palavra certa: 5 de 9 (a 8:12b acertou), contra ±1 palavra do v15. O
  Whisper estica a palavra por cima do silêncio: para saber depois de que palavra caiu, transcreva só o pedaço até o
  meio do silêncio (`dados/testes/entonacao/moss/conferir_pausas.py`). Pausa curta pedida (≤ 0,15 s) às vezes some ou
  cai uma palavra depois; e o MOSS troca palavras em fala longa (4:18b).
- **Escuta da cega_v48 (2026-12-08): pausas boas, intensidade fora do lugar.** "As variações não batem nos momentos
  corretos": o pico de volume não cai na palavra/sílaba que o ator acentua. Régua: `intensidade_mapa.py` (dB e tom por
  palavra nas correspondentes EN→PT do `"mapa"` da fala; r por semente e as 2 palavras mais fortes). r(dB) médio das
  aprovadas, base MOSS / MAIÚSCULAS / instrução "Stress these words" / v14: 0:33 −0,06 / — / −0,13 / 0,28; 3:46 0,26 /
  0,40 / 0,61 / 0,24; 4:18a 0,20 / 0,35 / 0,14 / 0,24; 8:12b 0,57 / 0,36 / 0,74 / 0,80. Marca no texto não põe a ênfase
  no lugar de forma confiável (e as MAIÚSCULAS cortaram o fim de todas as 0:33). O MOSS devolve silêncio digital
  (−160 dB) na pausa: com a palavra antes esticada, a pausa da 8:12b (0,36 s) não foi ouvida como pausa.
- Juiz: `fim abrupto` (última sílaba no volume normal da voz até sumir, fala sem "!") pega o corte que o "termina seco"
  deixava passar (MOSS v48 3:46 "fluentemente.").
- Juiz: `fim seco` (2026-12-13) = a voz cai de 6 a 20 dB em menos de 25 ms no fim, fala sem "!". Não suba para 40 ms: até 24% das
  falas da dublagem profissional ficam abaixo disso. Meça na mesma condição (voz crua contra voz crua): a separada cai mais devagar.

- **Curva do ator no MOSS por LoRA (v1-curva-ator, 2026-12-08): ignorada.** Somar a curva de tom/volume à entrada
  de cada quadro do transformer global e treinar 3000 passos não mudou a perda (com 4,815 × sem 4,815) e a voz gerada
  seguiu o ator um pouco menos (r tom 0,49 contra 0,60 sem treino). Antes de outro treino assim, rode só o codificador
  (LoRA congelado) umas centenas de passos e veja se a perda com curva cai; se não cair, o sinal não chega ao modelo.
  Medida direta para esses testes: `partes.r_tom`/`r_volume` do juiz.<braço>.json nas aprovadas (curva x ator).
  Teste feito (v2-so-curva): só o codificador, 400 passos: com a curva certa 4,824, sem 4,815, curva de outra fala
  4,830. O sinal não chega: não insista no MOSS para a ênfase por curva somada à entrada.

- **Qual régua segue a escolha do usuário (2026-12-09, `dados/testes/regua/medir_escolhas.py`):** nas 15 escolhas das
  páginas cegas da voz do Malcolm (v12/v14/v37, mix, v15, MOSS; acaso 4,8), o r do tom por palavra contra o ator
  (`juiz.nota`, parte `r_tom`) acerta 10; r(st) no mapa EN→PT 8,2; a nota total do juiz 6, r do volume 6, r(dB) no
  mapa 5,2; pico, ênfase, pausas e faixa no acaso; velocidade abaixo (2,5). Para escolher entre versões, use o r do tom
  por palavra, não a nota total. Amostra pequena (as páginas repetem as mesmas vozes).
  Por isso a nota virou só o `r_tom` (escolher pesos ou regra deixando uma página de fora ficou instável: 8 e 6,25 de
  15). Nas escolhas independentes da v38/v39 (10, entre aprovadas; acaso 4,9): r_tom 6, nota antiga 5.
  Semelhança de emoção com o ator (emotion2vec+ large, cosseno do embedding da fala inteira e em terços;
  `dados/testes/regua/emocao_semelhanca.py`, na imagem do separador): 1 e 3 de 15 sozinha, 5,7 e 6,8 somada ao r_tom
  (contra 10 do r_tom sozinho). Não use: a voz gerada parece "mais neutra" para ele sem relação com a escolha.
  Próximo passo pedido pelo usuário: juiz pareado treinado com ~60 pares A/B marcados por ele
  (`pagina-escuta-cega/scripts/montar_pares.py`). As marcas dos pares e das páginas cegas foram apagadas em 2026-12-14:
  as contas acima não se refazem.

## Resultados até aqui (2026-12-06)

- v11, marcas por palavra no texto: bancada r 0,46 (v10 0,42); nos 6 trechos da escuta, com marcas do inglês, r −0,03
  na v38 e 0,20 na v39. Escolhido só em 0:33.
- Curva do ator imposta pelo Praat (PSOLA) depois da geração: copia a curva, mas nunca foi escolhida na escuta. Descartada.
- v12, curva contínua (tom e volume a cada 40 ms) por um codificador somado à entrada (`docker/dublador/curva.py`,
  campo `curva` do `/falar`): bancada r 0,47 e pico certo 0,73 (sem curva 0,35); nos 6 trechos r 0,24 e a faixa de tom
  mais larga (9,6 st). Escuta da v39 pendente (`dados/testes/escuta-dublagem/entonacao-v39`).

## Referências (para estudo, não para baixar)

- Emotion2Vec (Findings ACL 2024) — representação emocional do áudio.
- StyleTTS 2 — separação de estilo/prosódia e conteúdo.
- F5-TTS (ACL 2025) — geração por flow matching, candidato a motor.
- Federico et al., Interspeech 2020 — alinhamento prosódico na dublagem.
- "Dubbing in Practice" (TACL 2023) — transferência de emoção e ênfase em dublagens humanas.
- "The Sound of Emotional Prosody" (2023) — não há mapeamento universal acústica → emoção; combinar evidências.

## Intenção pragmática (ironia, sarcasmo...) — 2026-12-07
Análise à parte da emoção e do jeito de falar (`MapaDeAtuacao.Intencao`, manual 5.8); a combinação das três só no fim.
Primeira versão sem baixar nada: o gemma3 lê a fala e as vizinhas e dá a chance de não literal, o tipo sugerido e a
valência literal (`PistasIntencaoTexto`); a voz dá a pista vocal (ênfase forte, palavra alongada, tom fora do normal) e
o emotion2vec a valência da voz; o descompasso texto × voz pesa. **Nenhuma pista decide sozinha** (só texto, ou só voz =
indeterminado). Limites provisórios até calibrar com as falas que o usuário marca de ouvido (página de ironia, também
sarcasmo/deboche/provocação/sincero); meça os falsos positivos: modelos com áudio marcam sarcasmo demais ("When Models
Hear What They Expect", 2026, arXiv 2608.30204). Na tradução a intenção entra no pedido ao gemma e a entrega irônica vem
da curva/qualidade da voz do ator (v13/v14). Alternativas que exigem download (para o usuário decidir): Gemma 4
E2B/E4B/12B ouvem áudio (Apache 2.0; no Ollama o áudio só consta no motor MLX, Windows/CUDA não confirmado; não cabem
junto do gemma3:12b em 12 GB); MUStARD++ (1.202 clipes de sitcom, uso de pesquisa) como régua externa.

**Régua e método (2026-12-07).** As 40 marcas do usuário (v1; 16 não literais) foram apagadas em 2026-12-14, a pedido
dele: os números com elas abaixo são históricos, e a régua de intenção é só o MUStARD++. Ficou a
página em camadas `marcar2/` (vídeo ±15 s, intenção principal/secundária + confiança em 4 níveis, emoções 0–5 e expressão vocal por trecho; pendentes ficam fora do treino; monta com `pagina-escuta-cega/scripts/marcar_camadas.py`).
- Pistas só de CPU nas 40: pista vocal AUC 0,31 (abaixo do acaso: as ironias do Malcolm saem secas), valência da voz
  0,38, palavra positiva acha 6 de 16 com 10 de 24 falsos. **Não confirme ironia pela voz sozinha.**
- `intencao_camadas.py`: o método do usuário (seções 1–7) em JSON por um LLM do Ollama; `--audio <voz/>` manda a voz
  separada (≤ 30 s) no campo `images` (é por ele que o gemma4 recebe áudio no Ollama 0.40; `audio` é ignorado).
  O gemma4 pelo áudio rotulou emoção da emoUERJ no acaso (8 de 32): não use a emoção dele pelo áudio sem conferir.
- `comparar_intencao.py`: acertos e falsos positivos contra as marcas (não literal × sincero) e grava o `analise.js`
  que a página mostra depois que o usuário conclui a fala.
- **Sem marcação humana (pedido do usuário, 2026-12-07):** `expressao_automatica.py` (expressão vocal pelas medidas,
  trechos cortados nas pausas, emoção sugerida pelo emotion2vec; só CPU) + `anotador_automatico.py` (junta
  emotion2vec, gemma3, gemma4 e gemma4 com áudio: rótulo só onde ≥ 2 concordam, o resto fica pendente e fora do treino;
  compara a intenção com as marcas do usuário). `emocao_bases_llm.py` mede a emoção do gemma4 pelo áudio na emoUERJ e
  na CREMA-D (o emotion2vec dá 0,79 e 0,87). A régua do que a voz deve fazer continua
  sendo a dublagem profissional DUAL.

**Rótulos do Mistral e o gemma3 com exemplos (caminho b, 2026-12-08).** O Mistral 128B rotulou 1.463 falas de Malcolm
E01–E04 (fora as 50 da `marcar2` e ±15 s em volta) em `dados/testes/intencao/rotulos_mistral/`. `intencao_exemplos.py`
pergunta ao gemma3 no mesmo formato do Mistral (resposta de um dígito, chance pelos `logprobs` do Ollama) com 0, 7 ou 13
exemplos de rótulo "alta" do Mistral. AUC MUStARD++ / 40 marcas: Mistral 0,88 / 0,84; gemma3 sem exemplo 0,67 / **0,86**
(corte 0,2: 14/16 com 11 falsas); com 7 exemplos 0,79 / 0,77 (7/16 sem falsas no padrão); com 13, 0,76 / 0,72. O formato
dígito + logprob sozinho já ordena as marcas como o Mistral; os exemplos ajudam no MUStARD e deixam o gemma3 mais
conservador nas marcas. **LoRA do gemma3 (v1-ironia-mistral, 2026-12-08):** pesos completos (cópia
unsloth, nf4), perda KL contra as chances do Mistral, 2,8 h. AUC MUStARD++ / marcas: 0,78 / **0,91** (Mistral 0,86 /
0,84; sem LoRA 0,68 / 0,82), 1,6 s por fala. `intencao_lora.py` mede, `auc_intencao.py` é a régua. Cuidado: quantizar
na hora passa de 20 GiB e vaza para a memória do sistema; use a cópia `-nf4` (`scripts/treino/gemma3/quantizar.py`).
