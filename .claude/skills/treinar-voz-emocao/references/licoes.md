# Lições do treino de emoção da voz

## Como o OmniVoice é usado na dublagem (o treino precisa imitar isto)

- A referência de cada personagem **não é a voz do ator**: é uma voz criada pelo próprio OmniVoice pela instrução
  ("male, middle-aged, portuguese accent") lendo uma frase fixa (`Dublador.AmostraVoz`). Cada fala clona essa amostra
  com a instrução `portuguese accent`. Por isso o treino usa referência **neutra** de outra fala da mesma voz.
- Na geração, a sequência é estilo (`<|denoise|>` + idioma + instrução) → texto da referência + texto → tokens da
  referência → alvo mascarado. No treino isso se consegue com `clean_start_token_idx` = tamanho da referência no
  rótulo da amostra: o processador do pacote põe o `<|denoise|>`, não calcula perda na referência e não descarta a
  condição.
- A referência é levada a RMS 0,1 na geração (`create_voice_clone_prompt`); o treino normaliza referência e alvo igual.
  O volume da fala dublada quem acerta é a lib (`SeguirIntensidade`), não o modelo.
- A biblioteca recusa instrução fora da lista dela (`_resolve_instruct`); o servidor deixa passar as etiquetas de
  emoção **na ordem do treino** (`portuguese accent, angry, shouting`) e continua conferindo o resto.

## Armadilhas

- `transcritor arquivo` grava `<mídia>.transcricao.json` **ao lado da mídia**: rodar na mídia DUAL com `--idioma pt`
  sobrescreveria a transcrição em inglês que a dublagem usa. Extraia a faixa PT para um `.pt.mka` noutra pasta.
- O serviço separador devolve a voz a **16 kHz** (serve para transcrever); para treinar voz isso ensinaria som abafado.
  `preparar.py` roda o mesmo Demucs na imagem do dublador e guarda a 24 kHz.
- Volume e tom do treino têm de ser medidos **como a lib mede na dublagem** (canal central a 8 kHz, `VozGerada.Nivel`
  e `Entonacao.Tom`, portados em `preparar.py`); com outra conta (pYIN na voz separada), o modelo de texto veria números
  diferentes no treino e no uso.
- A instrução da etiqueta existe em dois lugares (`etiquetar.py` e `AdaptadorDublagemOllama.InstrucaoEmocao`); o teste
  `Instrucao_da_etiqueta_e_a_mesma_do_treino` quebra se divergirem. Mudou a instrução: etiquete e treine de novo.
- A imagem do dublador não tem `peft` nem `tensorboard`: o LoRA é o `docker/dublador/lora.py` (sem download) e o
  `treinar.py` tira o tensorboard do `Accelerator` do `OmniTrainer`.
- Processo com CUDA + `multiprocessing` com fork pode travar: `preparar.py` usa `spawn` e só os filhos sem CUDA.
- Arquivos lidos por teste em C#: o checkout no Windows pode ter CRLF (`ReplaceLineEndings`).
- A mixagem dos filmes é comprimida: o volume das falas em relação ao normal da voz quase não passa de ±4 dB (Malcolm
  S01E02: 2% a 98% entre −6 e +3,6 dB). Com a instrução pedindo "+6 dB para grito, −8 dB para sussurro", o gemma
  ignorava os números e marcava sussurro pelas palavras (59 de 317 falas, várias com volume acima do normal). Por isso
  a entrega passa por uma régua medida (`conferir_entrega` / `EmocaoFalas.ConferirEntrega`: sussurro só com ≤ −4 dB;
  grito só com ≥ +1,5 dB ou tom ≥ +4 st), a mesma no treino e na lib (um teste confere). `entrega_modelo` no
  `.rotulos.json` guarda o que o modelo disse.
- Rodar algo em segundo plano com `( ... ) &` dentro do Bash solta o processo do controle de tarefas: o `TaskStop` não
  o para mais, e a GPU fica presa até ele acabar. Rode o comando direto com `run_in_background`.
- Esperar uma fase pelo log: confira a **última** linha de progresso, não "alguma linha" (as linhas de cache do começo
  da transcrição casaram com o padrão e a pausa matou o MK2 no meio, ~10 min perdidos). E `tr` no meio de um
  `tail -F | ... | grep` segura a saída (sem `--line-buffered`): ponha o `grep --line-buffered -a` direto no `tail`.
- Tempos medidos (RTX 3060): transcrição PT dos 3 filmes (5 h 40 min de mídia) ~1 h 40 min; `preparar.py` nos 7
  títulos (9 h de mídia → 4.766 falas, ~200 min de voz) ~1 h, pico 5,02 GB; `etiquetar.py` ~0,75 s por fala.
- Outra sessão costuma rodar `dublar` seguidos e depois medir com o separador: combine pela mensagem "GPU livre"
  (skill `gpu-compartilhada`), não só pelo processo sumir.
- O `OmniTrainer` com lotes de 6.000 tokens passou de 11 GB só de ativações (OOM com o limite de 11/12): com
  `modelo.llm.gradient_checkpointing_enable(use_reentrant=False)` o pico caiu para 3,27 GB e o passo ficou em ~4,9 s.
- Rodada v1 (2026-11-28): 2.305 pares, 4 épocas = 214 passos, 17,5 min; perda de avaliação 5,21 → 4,94 (ruidosa:
  mascaramento sorteado e só 58 amostras; não decida por ela). Na dublagem, r do tom 0,63 → 0,67, erro de palavras
  5,1% → 4,5%, mesma voz igual. Números completos em `docs/modelos.md` ("Emoção na voz").
- Para testar sem mexer no contêiner `dublador` de outra sessão: crie um contêiner à parte (`docker create --name
  dublador-emocao --gpus all -p 127.0.0.1:8003:8003 -v transcritor-dublador-hf:/root/.cache/huggingface -e
  DUBLADOR_LORA=... transcritor/dublador:omnivoice-0.2.4`) e rode a lib com
  `TRANSCRITOR_Transcritor__Dublagem__ConteinerDublador=dublador-emocao`. Apague-o no fim.
- A comparação de tempo total entre rodadas engana: a lib reaproveita do cache as vozes já geradas (mesmo texto e
  instrução). O custo da etapa de emoção sai do log do serviço (`docker logs -t`: intervalo entre a última `/impressao`
  e a primeira `/falar`, ~3,7 min nos 10 min).
- Escuta da v1 (2026-11-28): "as vozes ficaram estranhas", com r do tom, erro de palavras e mesma voz iguais ou
  melhores. As réguas não pegam estranheza de timbre/prosódia: não ligue por padrão só porque não pioraram. Antes da
  próxima rodada, ouça as falas com etiqueta uma a uma contra as neutras e compare com a dublagem mais nova (sem emoção)
  da outra sessão, não com uma versão antiga.
- 2ª rodada (2026-11-28), rótulo pelo áudio: o emotion2vec+ na voz da dublagem profissional chama 31% das falas de
  "angry", também frases calmas no texto (nota 1,0), mas a classe separa a voz (+1,3 dB e +2,5 st contra −0,6 dB e
  −1,3 st das neutras) sem ver essas medidas; o gemma via os números no pedido, então a separação dele é circular. Rótulo
  relativo ao normal de cada voz separou menos. Na CPU leva ~28 min para 4.766 falas (não precisa da GPU).
- O CFG do OmniVoice (escala 2) compara com um ramo que só tem os tokens da fala; o adaptador fica ligado nele. O
  processador do pacote nunca tira a condição de amostra com `clean_start_token_idx`: para treinar esse ramo, mande
  amostras só com o alvo e `drop_cond_ratio = 1` (`--sem-condicao`). A v3 (com isso e lr 2e-4) foi a que mais mexeu no
  tom; a v2 (lr 5e-5, sem isso) quase não mudou nada.
- Na bancada, o pYIN leva quase todo o tempo (~15 min por variante de 127 falas); a geração é ~1 s por fala.
- O emotion2vec na voz gerada quase não muda entre versões (falas neutras na dublagem: 55 sem e 56 com emoção): régua
  da original e da profissional, não da saída.
- Usar de novo as faixas dos dubladores profissionais (sem consentimento deles) precisa ser dito ao usuário.
- Escuta fala a fala: página HTML com MP3 embutido (original em inglês + versões em ordem sorteada por fala, "qual é
  qual" escondido); `trecho.*.mkv` e `escuta-emocao-*.html` ficam fora do Git.
- Escuta da 2ª rodada (2026-11-28): "nenhum convence" (página fala a fala com v2 e v3, e 3 min da v21 com e sem
  emoção). Ganhos de régua de 0,04 no r do tom e 0,06 na inclinação do volume não se ouvem. Antes de outra rodada,
  mude algo que dê diferença grande na bancada (tom das falas com emoção vários semitons acima ou abaixo das neutras,
  na direção certa também na tristeza) e mande a página fala a fala antes de dublar o episódio.
- Na mesma escuta: cortes no fim das frases com etiqueta (0:51–0:53, 0:58–0:59, 1:36–1:37, 1:45–1:46), sem a lib cortar nada; a voz do
  adaptador termina mais seca. Os recortes do treino terminam ~0,15 s depois do fim da fala: na próxima rodada, recorte
  com mais cauda (ou confira o fim) e meça na bancada a queda do volume nos últimos 100 ms contra a versão sem adaptador.
- 3ª rodada (2026-11-28): a causa dos cortes era o dado. Recortes a 0,15 s do fim marcado pelo Whisper terminam com a
  voz soando (−12 dB nos últimos 40 ms; a voz segue 0,28 s além do fim marcado). Com o fim no primeiro silêncio e só
  esses recortes como alvo (49% deles), a bancada volta de −17 para −41 dB. Confira o fim dos recortes
  (`preparar.py --fins`) antes de treinar, e a régua "fim da fala" da bancada antes de dublar.
- Os gritos quase nunca terminam em silêncio (angry+shouting: 49 → 18 pares): para treinar grito é preciso outro
  jeito de fechar o recorte (ex.: não contar a perda nos últimos quadros dos alvos sem silêncio), não testado.
- A chave do cache de vozes da lib não inclui o adaptador: ao comparar adaptadores com `dublar`, use
  `TRANSCRITOR_Transcritor__Dublagem__PastaCache` com uma pasta por adaptador, senão a rodada reaproveita as vozes do
  adaptador anterior.
- Refazer os recortes de um título: mova `falas/<nome>.json`, `.tokens.pt` e `.ecapa.npy` (os `.rotulos.json` e
  `.emo2vec.json` continuam alinhados, a lista de falas é a mesma); a voz separada é reaproveitada (9 títulos em 17 min).
- `etiquetar.py` sem nomes pegava `*.emo2vec.json` como título (corrigido); a régua "maior queda em 20 ms" na voz
  separada da faixa dublada não distingue fim seco (a v21 também dá 10–15 dB).
- Escuta do v4 (2026-11-28): "cortes sumiram"; a emoção "ainda não convence", "mas melhorou um pouco". O que a régua
  "fim da fala" da bancada mostrou (−17 → −41 dB) o usuário confirmou no episódio. O v4 virou o adaptador do serviço e o
  v1 foi apagado; a opção segue desligada. Para a emoção convencer falta diferença grande na bancada (o tom da raiva só
  sobe 0,3 st acima das neutras) e os gritos, que quase não entram no treino.
- Na mesma escuta, 0:17 "dublou errado": a voz com etiqueta passou do tempo, a lib encurtou a fala e o modelo trocou o
  verbo ("Que que você tá olhando?" → "O que você vê?"). Antes de mandar ouvir uma rodada com emoção, compare no relatório
  as falas `encurtada` com as da rodada sem emoção e leia as que mudaram de texto: troca de sentido na curta aparece
  como defeito da dublagem com emoção, embora seja do encurtamento.
- v7 (2026-12-02): 41 títulos dublados novos (29,4 h) somados aos 9 antigos deram 4.066 pares (v5: 1.238); o ganho na
  bancada foi pequeno (pergunta −1,2 st, afirmação −2,7, risada com voz 0,70; timbre 0,657 contra 0,680 do v5) e o
  sussurro seguiu sem efeito: 559 falas etiquetadas "whisper" viraram só 31 pares (falta referência neutra da mesma
  voz). Mais horas de comédia e ação só trazem raiva e alegria; para sussurro e medo, escolha terror, suspense e drama.
  Escuta: Lois melhor, risada 1:39 boa, 1:22 não; adotado pelo usuário no lugar do v4. Resíduo por fala (`residuo.py`):
  11,7% das falas acima de −10 dB (Origem E02, Se Beber 3, Quarteto, Mortal Kombat 2); proposto cortar no v8.
- **v8 (2026-12-03):** filmes de terror com pouca fala (Um Lugar Silencioso, Dia Um) quase não dão pares: 504 falas,
  25 com emoção depois dos cortes; para sussurro, procure drama/suspense com muito diálogo baixo e limpo. Risadas pelo
  áudio EN (detectores v4+v5) rendem 1–30 por título (comédias de cinema: Quase Irmãos 27, Se Beber 9–16) e o filtro de
  mesmo som nas duas faixas tira pouco (claque das séries quase não passa pelo Demucs). Escolha o passo pela bancada:
  o último (2400) inverteu pergunta e afirmação. Para dublar com outro adaptador, use cache novo sem os WAV (a chave da
  voz não tem o adaptador). Na cadeia, `grep falhou` no log pega falhas de rodadas antigas: conte só as novas. O ffprobe
  em .mp4 devolve "6," (campo vazio no fim): leia só o número.
- **v9 (2026-12-04):** risada do ator em inglês como alvo (82, com referência neutra dele) não deu ar nem forma: no
  nível do v8 1800 e com menos sementes sopradas. Poucas contra ~4 mil falas; meça a forma (`pulsos_risada.py`) das
  risadas que entram antes de treinar. A imagem do dublador não tem ffmpeg: extraia o canal EN no Windows (FLAC 44,1
  kHz) e leia por trecho. Faixa EN estéreo (Quase Irmãos, Origem, Um Lugar Silencioso): `pan=FC` dá silêncio; confira
  os canais antes. A referência neutra pela ECAPA da voz dublada a 0,6 deixou metade sem referência; 0,5 serviu.
  Treino longo: o Windows pode reiniciar à noite e o Docker Desktop voltar com o disco no padrão (C:); ver
  `CustomWslDistroDir` em `%APPDATA%\Docker\settings-store.json` (o nosso: F:\Docker\wsl).
- Teste direto no dublador (bancada própria, scripts de rodada): o pedido precisa de `"modelo": "edwixx/omnivoice-brpt-v15"`;
  sem ele o servidor usa o `k2-fsa/OmniVoice` puro e o adaptador não carrega (lora.json pede o modelo pt-BR). Sinal:
  braços com adaptadores diferentes dando números idênticos (2026-12-06, perdeu uma bancada inteira).
- v11 (marcas de tom/ênfase por palavra no texto): o modelo aprende pouco a obedecer (r 0,38 → 0,46 na bancada, v10 0,42).
  A espera longa de treino deve acordar a cada ≤45 min: o Remote Control encerra a sessão parada há 60 min.
- v12 (curva contínua por um codificador): módulo novo junto do LoRA salvo pelo `lora.parametros` (nome `lora_curva.`);
  começando de um adaptador antigo, o `--inicial` não exige os pesos dele; última camada em zero e lr próprio (1e-3) ou
  ele não sai do lugar. Confira a norma dos pesos dele no 1º passo salvo (no v12: 0 → 1,9 em 500 passos). A perda de
  avaliação oscila ±0,2 entre medições (113 pares, máscara sorteada): não decida por ela. Teste a geração com o
  codificador em CPU com pesos aleatórios antes do treino longo (pega erro do servidor sem gastar GPU).
- **Auditoria do "não ouço emoção" (2026-12-07, antes do v13):**
  - a curva do treino precisa ser relativa à **referência do par** (`treinar.py --tons`). O "normal" de `prosodia.py`
    (mediana das falas de voz parecida pela ECAPA) junta falas com a mesma emoção e apaga a subida: nos gritos/raiva,
    0,01 st acima do "normal", contra 1,04 st (p75 3,7) acima da referência neutra; e o volume da curva era relativo à
    própria fala. A dublagem manda a curva do ator relativa ao normal dele: o modelo nunca tinha visto isso;
  - ampliar a curva na geração (1,5×, 2×) abre a faixa mas quebra a voz (estalos, picote; 0 de 8 sementes no 8:12b):
    o modelo só obedece dentro do que treinou;
  - referência emotiva da mesma voz não mudou a subida (0,80 contra 0,67 st, 6 falas) e CFG 3 não ajudou (0,11 st):
    não vale trocar a referência da lib por isso; adaptador ligado × desligado: 0,67 × 0,48 st, faixa 7,2 × 6,1 st;
  - dentro da fala, a faixa de tom do treino BR é a mesma em raiva e neutra (7,5 × 7,4 st): a emoção da dublagem BR
    aparece no nível (tom/volume da fala), não na faixa; o ator EN do Malcolm tem 8,3 st;
  - a perda do OmniVoice é a média por camada de código (`OmniVoice.forward`); dá para pesar quadros (o v13 usa
    `--peso-enfase 1`: peso 2 onde a curva sai ±3 st ou +4 dB) calculando a perda no `forward_com_curva`;
  - pausa e duração de palavra pelos tempos do Whisper não servem (ele estica a palavra sobre o silêncio): meça pela
    energia; na voz separada o chão fica a −25/−35 dB do pico, use 18 dB abaixo da mediana da fala.

## "Não ouço emoção" — o que o treino errava (2026-12-07, medido na v37 e nos rótulos do treino)
- v37 (182 falas, tom relativo ao normal do personagem): nos 28 gritos o original sobe +4,8 st e a dublada +0,3 st;
  nas 45 falas com emoção sem grito nem o ator muda o tom (−0,1 st). Meça sempre "o grito sobe?" antes de adotar.
- A referência do treino (fala neutra REAL do dublador) não é a da lib (amostra sintética desenhada lendo a frase fixa
  `Dublador.AmostraVoz`, a mesma para todas as falas do personagem). Bancadas e páginas com referência real medem um
  cenário melhor que o da lib: ponha sempre um braço com a referência da lib.
- Nos alvos BR, raiva/tristeza/alegria "normal" quase não mudam tom e volume (+0,6 / −0,7 / +1,8 st; ~0 dB); só o
  grito muda (+6,6 st). Essas emoções estão na qualidade da voz (tensão, ar, rouquidão) e no ritmo: a curva sem
  qualidade de voz não dá ao adaptador como aprendê-las.
- Rótulo do treino vem do áudio (emotion2vec); o da lib, do gemma lendo o texto. Concordância não medida.

- **Reforço de volume sintético (v16, 2026-12-09):** subir 5–8 dB numa palavra do alvo (áudio retokenizado + curva) faz o
  modelo seguir o volume da curva na bancada (destaque certo 0,48 → 0,60), mas com a curva do ator em fala alta a voz
  satura e estala (juiz 16 de 40 contra 29 do v15; 4:18a 0 de 8 mesmo com a curva a 0,7 ou no passo 1000). Antes de
  repetir: limite o ganho total da fala (normalizar o pico, não só o RMS, no `reforco_volume.py`), reforce também
  palavras para baixo (−dB), e rode as 5 falas do ator pelo juiz já no passo 500, não só a bancada.
- A bancada usa a curva da própria profissional; as falas do ator usam a curva EN levada ao PT. Ganho numa não garante
  na outra: meça sempre as duas antes de treinar mais.
- Saturação da 4:18a no v16 (2026-12-09, medida nos WAV finais): a fala já é a mais alta do conjunto (RMS −19 dBFS contra
  −23,5 das outras; pico −2,7 dBFS no v14/v15). O v16 sobe o pico para 0 dBFS (0,3‰ das amostras cortadas; passo 1000:
  0,03‰) e também levanta os picos de 8m12b (−4,8 → −2,8) e 4m18b. A curva do ator na 4:18a não é mais extrema que a
  das outras (volume p95 10,9 dB, máx. 13,3; 8m12b: 11,5 e 13,4): quem satura é o modelo, somando o reforço de +5–8 dB
  do treino a uma fala já alta. Próximo reforço: limitar o ganho para o pico do alvo ficar abaixo de −3 dBFS.

- **Sussurro real (v20, 2026-12-14):** não ponha silêncio à mão no alvo que não termina em silêncio: 51 de 98 alvos assim e os fins
  abruptos foram de 6 para 20 em 66. Melhor perder o alvo. A vibração da profissional sussurrando é 0,43, igual à do v17: meça também
  agudo, grave e o fim, e decida a naturalidade na escuta.
- Voz e tokens apagados não obrigam a separar tudo de novo: a ECAPA sai do canal central na CPU (~25 min, 34 títulos), `montar_pares`
  roda com tokens de mentira do tamanho certo e só as falas escolhidas (~4 h de 29 h) vão ao Demucs (`experimentos/v20`).
- Cadeia longa: um processo aberto com `nohup` ou `Start-Process` pela sessão pode morrer sem aviso, e abrir outro sem conferir deixou
  dois rodando. Trava por pasta, etapas que pulam o que está pronto e o treino dentro do Docker (`docker run -d`).
- **Sincronia EN×PT (2026-12-15):** nunca meça o atraso com `ffmpeg -ss` e corte no áudio decodificado inteiro: a faixa que começa
  depois do vídeo perde o início (24% dos pares do v17 saíram com o ator dizendo outra coisa). Use `scripts/treino/emocao/preparar_en.py`,
  que trava por título e por fala, e confira por música e efeitos, não pelas vozes.
- **Volume do alvo (2026-12-15):** `preparar.py` iguala toda fala a RMS 0,1; com isso não adianta dar o volume do ator como entrada. Para
  ensinar volume, o alvo precisa guardar o volume relativo ao personagem (o tokenizador guarda).
- **Confirmado no v22 (2026-12-15):** com o alvo no volume certo (`alvos_volume.py`) e o nível da própria dublagem como entrada, a voz passou a
  seguir 4,8 dos 5,7 dB pedidos e a ativação subiu junto (+0,079; v21 +0,003). Antes de culpar a entrada ou o ganho, veja se o alvo ainda tem o
  que ela deveria explicar. Deixe folga de pico (alvo 4 dB abaixo da referência), senão as falas fortes são achatadas.
- Meça também em título que não estava no treino (Thunderbolts): o ganho de Derry e Superman (+0,156) caiu para +0,043 lá.
- **Comparar adaptadores pela lib (2026-12-15):** a chave do cache de vozes não sabe qual adaptador está no serviço; sem uma `PastaCache` por
  versão a segunda dublagem pode reaproveitar vozes da primeira. Confira também o log do `dublador` (`nível +N dB`) antes de medir.
- **Nível da fala do ator (v21, 2026-12-15):** confira o alinhamento EN×PT de cada título antes de treinar: três do v17 tinham a voz em inglês
  de outra fala (24% dos pares). Sinal barato: Spearman da ativação EN × PT por título; os dois piores deram 0,07 e 0,19, os alinhados 0,24 a 0,64.
- A referência não pode entregar a resposta: escolhida pela ECAPA, já tinha o nível do alvo (0,40); sorteada no grupo de voz, perto de zero.
- "Normal do personagem" por tom parecido apaga o sinal: o tom das curvas do v17 acompanhava a ativação da profissional em 0,08; relativo ao
  grupo de voz, 0,48.
- Portão com 10 falas é pequeno: a média subiu nos três níveis por acaso (5 falas comparáveis). Use umas 48, com o critério escrito antes e a
  margem de alto − baixo acima de zero. Entrada fraca não é entrada morta: teste extremos e o ganho na entrada (2x, 3x) antes de treinar mais.
