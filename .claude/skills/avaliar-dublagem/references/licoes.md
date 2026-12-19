# Lições das rodadas de dublagem (Malcolm S01E01, 10 min, en → pt)

Números completos em `docs/modelos.md` (seção de dublagem). Aqui, o que evita repetir erro.

## Réguas

- **Gênero e personagem se conferem no vídeo.** O modelo de idade e gênero (audeering) deu "mulher" 0,85–0,99 a 7 falas
  do Malcolm (adulto de voz clara, 120–184 Hz, e gritos a 400+ Hz) e "homem" à Lois gritando. Contar "voz concorda com o
  modelo" mede o modelo contra ele mesmo. Use `quadros.py` e conte certo/errado por personagem.
- **A dublagem profissional da própria mídia é a melhor régua de texto e de mistura.** Transcrita pela lib, mostrou que
  "não soou natural" era registro formal ("Olá, Dewey." contra "Oi, e aí?") e piada traduzida ao pé da letra.
- **chrF sozinho engana:** a reescrita livre ficou mais natural e caiu de 46 para 37. Leia as falas mudadas uma a uma.
- **Timbre se mede na voz separada ou na mistura inteira, nunca no canal central contra a mistura estéreo** (o central
  tem pouca música; a mistura dublada tem o fundo inteiro).
- **"Sem expressão" não é falta de variação dentro da fala** (igual nas três faixas): é a fala não seguir o tom do ator
  de uma fala para outra. Régua: `tom (r com a original)` no `medir.py` (profissional 0,72).
- **"Voz de microfone" tem três causas medidas:** timbre (v8, equalização), volume (v15, voz 30 dB acima do fundo) e
  sala (v18: a cauda da voz depois do fim de cada fala caía 5 a 6 dB mais rápido que a original, medida em ~200 fins
  de fala na voz separada). Uma medida antiga, em poucas falas, dizia que a sala estava certa: meça com muitas falas.
- **Erro de palavras da voz:** transcreva 3 min da faixa dublada com `transcritor arquivo` e compare com os textos do
  relatório; mudança de áudio (tom, ritmo, filtro) não pode piorar a clareza.
- **"Tirou a música" se mede no fundo, não na voz:** fundo = mistura menos voz separada, nas janelas com palavra,
  contra o da original (`medir.py`, "fundo nas falas"). A v14 ficava em −21 dB e a profissional em −1,9.
- **Som de voz sem palavra (grito, risada, canto) sai com a voz no separador:** procure janelas com voz original e sem
  palavra e compare a voz separada da dublada; antes de devolver o som original, confira que nenhuma linha da legenda
  fica fora das falas (seria fala em inglês que faltou dublar).
- **"Voz de microfone" pode ser volume:** compare o nível absoluto da voz separada da dublada com o da original (e a
  régua "voz acima do fundo"). A v15 tinha a voz 10 dB acima da original e 30 dB acima do fundo; o timbre e a sala
  estavam certos.
- **Volume da voz também é expressão:** no volume exato da voz original (9,4 dB abaixo da v15, mesmo áudio gerado),
  o usuário ouviu que a voz "perdeu a emoção". Ficou +4 dB (`VolumeVozAcimaDaOriginal`). Antes de concluir que a
  expressão mudou, compare o envelope das mesmas falas entre as versões.
- **Portão de ruído come o ambiente:** no filme, o fundo de uma cena sem música fica quase todo entre −50 e −60 dBFS
  (64% dos quadros nos 3 min). Um portão de −50 tirava esse ambiente só dentro das falas e a voz ficava seca.
- **Furo ≠ legenda sem voz:** a regra do usuário é conferir com a legenda; fala na legenda sem voz no original (música,
  fora do canal central) não é furo.

- **Nota de IA não é ouvido do usuário** (2026-11-29): o Qwen2.5-Omni 7B, calibrado no PC, não ouvia: acertou a voz
  preferida em 2 de 13 falas (o acaso), deu a mesma nota às v15–v21 e 10 à fala de sentido trocado, e "ouviu" a emoção
  que tinha sido pedida à voz. Foi trocado por medidas locais (UTMOS e sinal), que não dão nota de emoção. Antes de usar
  o `.avaliacao.json` para decidir algo, confira se ele reprova o que o usuário reprovou (v21: 0:16, emoção; fala 8 da
  comparação de vozes: todas ruins).

## Armadilhas da lib

- O `transcritor.exe` lê o `appsettings.json` da pasta de saída (`bin/.../`): mudou um padrão no appsettings do Cli,
  compile antes de dublar, senão a rodada usa o valor antigo (a v12 saiu com o tom ligado por isso).
- Voz curta numa fala com hesitação cai na pausa se começar junto com a boca: `Dublador.InicioNaBoca` escolhe o
  trecho de boca que ela cobre; `BocaOriginal.Pausas` exige margem nas pontas só para dividir.
- **A impressão de voz se mede nas palavras, não no trecho da fala:** `AjustarPelaVoz` apara a fala ao tamanho da voz
  gerada, e falas curtas da Kelly viravam recortes de 0,2–0,3 s (ruído para o ECAPA). `Dublador.TrechoDaImpressao`
  usa do começo da 1ª palavra ao fim da última. Antes de mexer em regra de agrupamento, confira o recorte.
- Para testar regra de agrupamento sem dublar 16 min: grave as impressões (vetor, F0, gênero, ligação pela legenda)
  num JSON com um trecho temporário em `FalantesAsync` e rode `Falantes.Agrupar` num teste temporário sobre ele
  (reproduz a dublagem exatamente). Apague os dois antes do commit.
- Personagem de poucas falas longas (menos de 5% das longas) não vira grupo grande, e a regra das sobras só junta a
  grande: `Falantes.JuntarPequenos` junta pequenos do mesmo gênero e da mesma cena com semelhança ≥ 0,15.
- `dublar` reaproveita `<mídia>.transcricao.json`; para retranscrever apague-o e passe `--idioma en` (sem ele escolheu a
  faixa já dublada em pt).
- Fala curta (< 1 s) tem impressão de voz fraca (semelhança 0,12–0,30): personagem dela vem da legenda (mesma legenda
  sem travessão = mesma pessoa) ou do modelo só quando a voz está em dúvida.
- Regra que junta pela legenda precisa exigir que a fala longa tenha metade das palavras da legenda: palavras soltas
  ("it", "was", "the") levavam falas da Lois para o Hal.
- Cada parte de fala dividida é gerada sozinha e termina com entonação de fim de frase; pausa curta sem pontuação no meio
  da oração soa como palavra comida. Parte que termina em palavra de ligação ("pra", "de") soa solta: ela vai para a
  parte seguinte, e o encurtamento não pode tirá-la de lá (`DivisaoFrase`).
- Boca que para no meio da fala e voz curta: o Whisper estica a palavra por cima da pausa e a frase não se divide.
  A pausa entra na pausa da própria voz (`VozGerada.ComPausa`), só com o silêncio que falta para voltar com a boca;
  a pausa inteira deixava a voz 0,5 s atrás do ator.
- O encurtamento recusado (muleta nova, curta demais) deixa a fala completa cortada no fim: confira no relatório as
  falas `cortada` e o que o modelo devolveu. Recusada, a lib pede de novo dizendo o que recusou. Mudar o pedido
  de todas as falas para isso mudou 11 de 30 encurtamentos bons, alguns para pior ("compras logo" → "compras tarde"):
  mudança no prompt muda tudo o que ele já fazia; confira as falas que mudaram de texto entre as versões.
- `separar_voz.py` precisa do serviço `separador` ligado (`docker start separador`): a lib o desliga no fim.
- O gemma3 ignora proibição de muleta em frase curta ("Eles realmente querem vir?"): proibir + exemplos de como fazer +
  recusar na lib (`RevisaoTraducao.MuletasNovas`), no alongamento, no encurtamento e no jeito falado.
- Toda reescrita do modelo precisa de trava de tamanho (a fala tem de caber na boca): 0,65–1,35× no jeito falado; com
  0,55× apareceu furo.
- O tradutor não sabe quem fala nem com quem: "tê-lo(a)", "Obrigado" — a concordância vem dos personagens
  (`RevisaoTraducao.Generos`).

## Tentado e não adotado (não repita sem fato novo)

- Deslocar o tom de cada fala pelo rubberband para seguir o ator (`SeguirTom`): a medida melhorou (r −0,05 → 0,63),
  mas o usuário ouviu "mudando para agudo, grave e desacelerando". Medida boa não basta: mande ouvir antes de dar por
  resolvido. Ficou como opção desligada.

- Abaixar o fundo 20 dB em toda palavra e compressor ratio 8 (calibrados num curso): tiravam a música das falas do
  filme. A limpeza agora só age onde o fundo é quase só resto da voz (`LimpezaFundo`).
- Desacelerar até 0,75× para a fala preencher a boca: a clareza não caía, mas o usuário ouviu "a voz mais lenta" a 0,75×
  e a 0,85×. Limite agora 0,9×.
- Banco de referências com emoção tirado da própria voz do personagem (caminho A da pesquisa de 2026-11-28): o
  emotion2vec+ deu 12 de 16 falas alegres com a referência alegre contra 4 com a neutra, mas o usuário "não sentiu
  muita diferença". Raiva não sai da voz neutra (0 de 54). Em voz sintética o emotion2vec não confere com o ouvido:
  serve para contar falas neutras da original/profissional, não para julgar a dublada.
- Pedir de novo ao modelo citando a resposta recusada faz o `gemma3:12b` repeti-la (3 de 3 no alongamento); pedir de
  novo com uma palavra a menos, sem citar, resolve. Teste o pedido direto no Ollama (um teste xUnit temporário com o
  `AdaptadorDublagemOllama` real) antes de dublar 10 min para ver o efeito.
- Pausa da boca aberta na voz sem pontuação na tradução: em 0:35 uma respiração do ator virou 0,8 s de silêncio no
  meio da frase. A regra (`VozGerada.ComPausa`) agora exige pontuação no meio da tradução e limita o silêncio à pausa.
- Impressão de voz na voz separada em vez do canal central: não junta melhor a Kelly e espalha outras falas.
- "Fala de personagem avulso entre duas falas do mesmo personagem é dele": 1 de 4 erradas (diálogo A-B-A é comum).
- "Personagem da cena" por semelhança com margem 0,1: levou "I'm happy." do Malcolm para a estagiária.
- Reescrita livre da tradução "como um estúdio de dublagem": muda sentido, encurta e põe muleta.

- Conferir com o modelo se a versão curta "diz o mesmo" (2026-11-29, `gemma3:12b`, 20 pares, 2 vezes cada): perguntar
  "mesmo sentido?" direto aceitou "Feche" por "Open"; pedir também pessoas, coisas ou tipo de frase recusou curtas boas
  (o "you" que o português põe no verbo, "chaves" para "keys", e booleanos lidos ao contrário). Ficou só a pergunta da
  ação, com a ação escrita antes do veredito (`MesmoSentidoAsync`): 17 de 20, nenhuma boa recusada. Meça um prompt novo
  num lote de pares com o modelo real (Python direto no Ollama basta) antes de dublar 10 min.

- Timbre e sotaque mudando entre falas do mesmo personagem (escuta 2026-11-29): `portuguese accent` na instrução
  piora (os sotaques do OmniVoice são para texto em inglês) e uma geração só sorteia o timbre. Sem o sotaque e com a
  melhor de 4 sementes pelo ECAPA com a amostra, "mesma voz" foi de 0,54 para 0,62 na bancada (`SementesPorFala`,
  `SotaqueNaInstrucao`). Meça timbre com `scripts/treino/emocao/bancada.py` (`BANCADA_SOTAQUE`, `BANCADA_SEMENTES`)
  antes de dublar 10 min; a voz fica ~4× mais lenta.
  Na v22 (10 min) a melhor de 4 deu só +0,011 de "mesma voz" e a 1ª passada levou ~58 min; com o avaliador
  ligado, cada reprovação refaz a dublagem inteira (127 min no total). Para medir timbre, dê `--sem-avaliacao` ou
  desligue `Avaliacao:Ligada` se a opção existir, e rode `medir.py` com `PYTHONUTF8=1` no Windows.
- "Não é a mesma voz do personagem" num tempo marcado: confira se é a 1ª fala de uma voz (personagem novo ou
  dividido). Na v22 os 7 tempos eram isso; a fala tinha a semelhança mediana do personagem, então o defeito era a voz
  inteira (idade fora da instrução, mesma pessoa em vários personagens), não a geração daquela fala.
- UTMOS na voz separada de filme não separa humano de sintético (profissional 1,93, original 2,22, lib 3,15).

- "Velocidade irregular" (v23): a lib salta menos entre falas do mesmo personagem que o original e a profissional
  (mediana 16,7% contra 27,3% e 21,7%). Antes de mexer no ritmo, meça sílabas/s e o salto contra os dois; o que difere
  é a fala não seguir o ritmo do ator (r 0,24) e 53% delas no teto de 1,15×.

- Canto: confira a legenda embutida (♪) antes de dublar; a profissional deixa o canto original (`ManterCanto`).
- "Chiado" (v24) era a cauda da sala em ruído branco, mais forte com −13 dB; meça agudo da fala e da cauda separados.
- Naturalidade: meça a faixa de tom por fala contra o ator e a profissional (v23: 5,9 contra 8,2 e 9,7 st); volume e
  pausas já batem.

- Fala curta (< 1 s) para o personagem mais parecido da cena (2026-11-30, simulado com `POST /impressao` em cada fala,
  sem dublar): 10 mudariam, 2 certas, 4 erradas. A impressão de voz não decide quem fala em fala curta; o caminho
  proposto é o vídeo (rosto que mexe a boca, docs/dublagem.md).
- Traduzir de novo com o `gemma3:12b` (com as vizinhas, avisando do erro, ou com o quadro da cena): não acerta
  "thin out" (pelos das costas do Hal) nem "Beneath me" sempre, e estraga falas boas ("I'm not afraid of you" → "Eu
  não vou ceder pra você"). Teste o pedido direto no Ollama (script curto com `/api/chat`) antes de mexer na lib.
- O "whisper" do OmniVoice com a voz clonada quase não sussurra (fração vozeada 0,88 → 0,81; sussurro real < 0,3) e o
  ganho de intensidade devolve o volume normal: o sussurro pela medida (v30) mexe pouco no que se ouve.

- Compare de ouvido com trechos montados como a lib mistura (`F:\Projeto\transcritor-lib\dados\dublagens\versoes\v30\variantes.py`: fundo
  separado + `voz_guardada.wav` + sala por `afir` + o abaixamento do fundo), sem dublar de novo; case o "atual" com a
  versão real pelas bandas antes (o filtro de timbre do filme e o ganho da voz não ficam gravados). Foi assim que o
  usuário escolheu a sala sem reflexões (v30) e a risada convertida.
- A régua da cauda (20–150 ms) não mede as reflexões curtas: tirá-las mudou o que o usuário ouviu e quase não mudou a
  régua (v31).
- O que fica do original fora das falas (risada, grito) sai com o timbre do ator: perto da voz dublada, "não bate com a
  voz". Ache pelo SDH ("[chuckles]") e pela voz separada fora das falas.

## Ainda em aberto (atualize quando resolver)

- Mesma pessoa em vários personagens (v22): Hal falando x gritando/cantando e Kelly em 3. Medido na v23 (2026-11-29):
  centróide ECAPA entre os grupos da mesma pessoa −0,12 a 0,24, entre pessoas diferentes até 0,26; idade piora (o Hal
  gritando parece 20 anos mais novo); diálogo e mesma cena não separam. Pelo áudio não dá. Agora quem ouve aponta:
  `--mesmo-personagem 5:48=0:07`. Falta pista automática fora do áudio (rosto/boca, legenda). Quem fala na videochamada com a
  família não é o Malcolm (o usuário corrigiu um diagnóstico pelos quadros): confirme quem é com ele antes de juntar.
- Kelly: "Okay, let's tidy up." é sussurrada (16,6 dB abaixo do normal dela); "Towel!" é dela (conferido no
  vídeo, 2026-11-30), mas foi para um grupo de 3 pessoas; "All right ×3" e a fala de 9:59 foram para ela sem ser dela.
  Proposta: quem fala pelo vídeo (YuNet + Light-ASD + agrupamento de rostos).
- 2:01 "thin out" → "entender": tradução errada que nem o `gemma3:12b` com a imagem acerta ("emagrecer").
- Emoção além do tom (grito, choro): treino do OmniVoice com etiquetas (skill `treinar-voz-emocao`).
- Piadas que dependem da imagem ("thin out" → "ficar ralos"; "Under growth" → "Virilhão" na profissional): o usuário
  ouviu "Em desenvolvimento" (2:11) como fala sem ligação com a anterior; a pausa é a mesma do original.
- O Whisper corta "It was lovely." em "It." + "Was lovely.".
- Encurtamento cortando demais ("Será que o Jamie vai conseguir?" → "Jamie vai dar?", "Crise evitada." → "Evitada."):
  a conferência da ação (`MesmoSentidoAsync`) pega verbo trocado (0:16, "Que que você tá olhando?" → "O que você vê?"),
  mas não sujeito ou objeto perdido ("Evitada.", "Ela quebrou." de "She broke my phone.").
  Regra sem modelo desde 2026-11-29 (`RevisaoTraducao.PontaCortada`): curta que é só um pedaço da completa sem palavra
  de conteúdo da ponta é recusada. Curta que reescreve e perde o objeto ainda passa; efeito na dublagem não medido.
- Boca aberta sem voz: 24% na v15, 17% na v17 e 20% na v18 sem a voz mudar de lugar (a régua mudou junto com o volume e o
  ambiente; investigue antes de usá-la); "…and take out this baby." e "Already got it." terminam antes da boca.
- Volume da voz: v15 30,5 dB acima do fundo ("microfone"), v17 20,7 ("perdeu a emoção"), v18 25,0 (escuta pendente).
- "Oportunidade" ouvida como "oportunidae" (0:52, 1,14×): o Whisper ouve inteiro; sem causa medida.
- Resto da voz em inglês sob a música: com a limpeza só onde o fundo é resto (limiar 30 dB), confira de ouvido.
- Escuta dos trechos do adaptador v7 (2026-12-02, Malcolm E01): Lois (2:01) melhorou; risada de 1:39 boa, de 1:22 não.
  A risada boa e o original têm pouca voz com tom (16–27%); a ruim, 69% ("cantada") e curta (0,51 s contra ~0,9 s do
  original, que começa em 81,8 s: a janela veio do vão entre falas, 82,5–83,2). Meça a risada no original (duração,
  "ha", parte com tom) antes de gerar; a escolha da semente pelo ECAPA não serve para risada (−0,1 a 0,08).
- Risada gerada (2026-12-02, 9 risadas do Malcolm E01): escolher a semente pela distância à risada do ator
  (duração ativa, "ha", parte com tom) baixou a distância média de 1,53 para 0,92. O OmniVoice entrega a risada mais curta
  que a duração pedida (~metade ativa): compare a duração ativa, não a do arquivo. Ponha a risada onde o ator ri
  (trecho medido na voz separada fora das palavras), não no vão entre as falas. Escuta dos .v7b (1:22 e 1:39): "as
  risadas ficaram ótimas"; foi para a lib como comportamento geral da emoção (sem opção). Ligada em 2026-12-03 com
  o detector v4 e v5 juntos (limiar 0,7): na escuta, confira o gemido de 0:19 do Malcolm, o falso que sobra.
- Depois de `docker compose build dublador`, recrie o contêiner (`docker compose up --no-start --force-recreate dublador`):
  a lib só dá `docker start` e roda a imagem velha (v33: risadas sem o adaptador). Na v33b (adaptador ligado) a risada
  clonada da amostra do personagem saiu "cantada" (67–90% com tom, ator 19–54%); clonando a fala dublada do personagem
  mais perto (v33c) baixou um pouco (1:22 81→71%, 1:39 90→58%), ainda longe dos .v7b aprovados (36–48%).
- Risada "cantada" (2026-12-03): a causa é a voz da referência, não a lib. Com a fala da trilha da v31 o OmniVoice
  sopra (5 de 16 sementes); com a voz da lib de hoje, 0 de 16, e nem as opções da v31 (v33e), nem a conversão de timbre,
  nem escolher outra fala resolvem. Para reproduzir um teste aprovado, guarde a referência dele (não só o texto e a
  semente) e mude uma coisa por vez; meça o "ha" do mesmo jeito nos dois lados (bordas com zeros contam um a mais).
- Detector de risada: meça como a lib usa (só os sons de voz fora das falas), não varrendo o filme; o falso que custa é
  gemido, grito e fala não transcrita (outra língua) virarem risada. Confira o `ajustes.json` (`risadas`) antes de mandar
  ouvir: cada risada com probabilidade, medidas da do ator e da escolhida.
- "Toalha" / 2:37 (2026-12-02): na legenda SDH, "Towel! Towel! Towel!" é em 2:32–2:34 e em 2:37,4 vem "[Lois] Okay,
  let's tidy up", com barbeador, a −42 a −50 dB (vizinhas −25) e 42% com tom: fala de longe. A lib marcou "whisper"
  (só pelo volume), deu ao falante 1 (o mesmo do "Hey Dewey") e montou um "Toalha!" só (os três "Towel!" da
  transcrição ficaram espremidos em 0,7 s). Antes de culpar a tradução, confira na SDH e na voz separada quem fala,
  quando e a que distância; sussurro se confirma pela parte com tom (<35%), não pelo volume.
- Escuta da v34 (2026-12-04), diagnóstico só com arquivos (sem GPU), réguas rápidas que bastaram:
  - **Pergunta sem "?"** (0:21 "You've been stealing money from the church"): o Whisper pôs ponto; a legenda tem "?" e
    o tom do ator sobe +6 st no fim (a profissional sobe também); a dublada cai −2 st. A lib não olha o tom do original
    para pontuar. Meça o contorno (autocorrelação a 16 kHz, mediana dos últimos 0,5 s menos o resto) na voz separada.
  - **Mudo**: procure silêncio digital (≤ −90 dB em janelas de 50 ms) na faixa dublada inteira: na v34 há 7 trechos
    (ex.: 176,85–177,45 s, a fala dublada acabou 0,6 s antes do ator e o fundo da cena calma foi a zero). O buraco de
    0:33 não é zero (−47 dB): a voz original some a partir de ~33,0 s e a dublada só entra em 33,29.
  - **Grito sem emoção** (0:33, 3:46): a etiqueta estava certa (angry, shouting); o tom gerado ficou −11 st (mulher,
    186 contra 362 Hz) e −5 st (Malcolm) abaixo do ator. Confira `avaliacao.json` (`medidas.dublada/original.tomMedianaHz`)
    antes de culpar a etiqueta.
  - **Timbre trocado em fala curta com emoção** (4:18 "Tá louca!", 0,7 s, angry): 216 Hz contra ~138 do mesmo
    personagem, UTMOS 1,87. E o "louca" veio do falante anterior ter saído com voz feminina (menino de 245 Hz, 4:12).
  - **Palavra deformada** ("delegácia", 3:05): o Whisper da faixa dublada já ouve errado (`medidas.transcrito`), mas a
    nota de fidelidade dá 10: a conferência por palavra não pega troca de acento.
- **v35 (2026-12-04), alongamento:** o `ajustes.json` (`adaptacoes`) diz por que cada fala que acaba antes da boca
  não foi alongada; leia antes de mexer. Medir o pedido ao gemma não precisa dublar: um teste temporário chamando
  `AdaptadorDublagemOllama.AlongarAsync` + `Dublador.AceitarLonga` nas falas do registro (temperatura 0, ~3 min).
  Citar as muletas proibidas no pedido fez o gemma usá-las mais; pedir 4 versões e ficar com a que passa subiu de 13
  para 23 das 29, mas ~10 soavam erradas ("Você andou a roubar", "É eu, de fato", "ele afirmou que disse") e o gemma
  como juiz de naturalidade cortou demais (8 de 29). Ficou 1 versão: 14 de 29.
- **Página com a voz crua engana no volume e na sala** (2026-12-07, página cega v42): as vozes saídas do dublador estão
  todas perto de −25 dB e secas; a do ator varia de −25 a −31 dB na cena e tem a sala. Onde o ator falava mais baixo
  (4:18a/b, 8:12b) a v12/v14 ficaram 3–6 dB acima e o usuário ouviu "som aberto, não parece voz do ambiente, da mesma
  altura do vídeo". Na lib isso é feito pelo `GanhoIntensidade` e pela `SalaNaVoz`: página que compara voz para decidir
  tem de tocar a voz com o ganho e a sala da lib (ou a faixa dublada), não o WAV cru.
- **Pausa do ator é parte da naturalidade** (mesma página): na 8:12b o ator para 0,92 s a 79% da fala; v12 e v14 não
  param e soaram "neutras"; a v37, que para, foi a escolhida mesmo cortada. Na 0:33 o ator fecha com três micro-pausas
  (0,12–0,14 s) e a v14 não. Na 3:46 o ator começa no nível do resto (+0,5 dB) e as geradas começam 5,8 dB acima
  ("começa baixo, a C está elevada demais").
- **Com a mixagem da lib, o "aberto" sumiu e sobrou o tempo** (2026-12-07, página cega_mix: mesmas vozes da v42 com
  ganho pela intensidade do ator e sala, `pagina-escuta-cega/scripts/mixar_como_lib.py`): na 4:18a/b o usuário passou de
  "muito aberto" para "excelente"; o "aberto" ficou só na 3:46 (começo ~6 dB acima do ator). As queixas que restaram são
  todas de tempo: pausa breve que o ator faz e a voz não ("Dexter com ela, | e dava", "simplesmente | acontecendo
  comigo", fim da 0:33), duração de sílabas/palavras e ênfase em palavras ("pelos pretos bem escuros"). Use sempre
  `mixar_como_lib.py` (ou a faixa dublada) para montar página; o próximo gargalo é pausa e ênfase por palavra, não timbre.

- **Ironia na tradução (2026-12-09): não reescreva a fala irônica.** Com a intenção do `gemma3-intencao` no pedido do
  jeito falado, 34 de 55 falas irônicas mudaram e o juiz do sentido aceitou quase todas, mas na leitura cega o usuário
  preferiu a tradução sem a intenção em 9 de 10 ("Thanks for dragging me here." → "Valeu a pena me arrastar pra cá."
  inverteu; "this floor was fine" → "não tá nada mal" enfraqueceu; "that little weirdo" → "bicho esquisito"). A ironia
  vem do literal dito com o tom: a tradução direta já a carrega. A única preferida com a intenção só trocou o registro
  ("Ah, não precisa levar tão a sério, não."). O juiz do sentido não pega ironia enfraquecida: para isso, só escuta.
  Se for mexer em ironia de novo, é na voz (tom, ênfase), não no texto.
- **Curta mal escrita passa no juiz de sentido** (2026-12-11, Derry e Superman, 10 min): "Vc me precisa.", "Onde botão?" e
  "Algumas coisas não podem usar." têm o sentido certo e saíram na dublagem. O `*.ajustes.json` mostra cada curta
  tentada: leia as aceitas antes de mandar ouvir. A nota de contexto (`EncurtarPeloContexto`, desligada) resolve parte;
  deixa passar sujeito trocado ("Sei que não direi isso.", de "Você sabe que..."). Para medir só o texto, sem dublar:
  `dados/fala-curta/medir` (chama a escolha da própria lib nas falas já encurtadas, ~15 min de GPU).
- Falas sobrepostas começam quase juntas: ao casar `ajustes.json` com `dublagem.json`, case pelo texto, não só pelo tempo.
- **Escuta do Derry (2026-12-12): nenhuma das versões atende em 14 de 14.** Queixas: sem emoção (13), texto errado (8 ou mais),
  voz fechada (5). Encurtar estraga tradução certa: ele pediu "nós vamos embora" e "pelagem negra como a meia-noite", que a
  tradução direta já trazia. Antes de melhorar a curta, veja se a completa cabe acelerada. Sussurro no original ("You need
  me.", "One by one.") saiu como fala normal; a etiqueta de "You need me." era "angry, shouting". "Mitig, what were those
  things?" perdeu o nome na transcrição. A "voz fechada" não aparece no espectro até 7,5 kHz da voz separada (a lib fica a
  1 dB da profissional no brilho do Derry): falta achar a medida.
- Página de escuta: o visualizador do aplicativo não toca `<audio>` com `data:`; use Web Audio (`dados/fala-curta/pagina.py`)
  e mande também um MP4. Ponha a dublagem profissional como referência: ele pede.
- **Frase partida no meio: olhe quem estragou antes de culpar a tradução** (2026-12-12). "Mitig, que era | aquelas coisas?" e
  "Então, que é que ele quer?" saíram certas do tradutor; o jeito falado as piorou e o corte por tempo caiu no meio da
  oração. Dos 32 cortes do Derry, Superman e Malcolm, 11 quebravam uma oração; cortar na pontuação correspondente baixou o
  Derry de 5 para 1.
- **Nota de LLM não serve de corte; comparação em pares serve** (2026-12-12): a mesma fala foi de 2,0 a 3,5 só por tirar os
  espaços do JSON. Meça com o pedido byte a byte igual ao da lib (o C# manda compacto), de preferência pela própria lib.
- **Texto melhor não baixa o "fim abrupto"** (Derry v4, 2026-12-12): com 21 falas reescritas, o juiz deixou 5 dos 14 trechos sem
  problema, como na v3 (3 melhoraram, 3 pioraram). Os textos de 08, 09 e 13 ficaram certos; fim e velocidade são outra causa.
  A revisão em 3 tentativas levou 98 min contra 67. O `julgar.py` fora da lib precisa do `.venv-medidas` (parselmouth) e de
  `avaliar-dublagem/scripts` no `PYTHONPATH` (`voz_praat`).
- **O juiz de sentido aceita curta que perde uma ação** (2026-12-13): "Vai mesmo arrastar um urso sozinho?" passou sem o
  "desmembrar". Nem palavras sumidas nem a pergunta ao gemma servem sozinhas; as duas juntas sim (`IdeiasPerdidasAsync`). Ao
  medir uma trava, valide em pares que não entraram na escolha dela. O `*.ajustes.json` diz "perdeu …" nas recusadas.
- **Emoção do ator pelo áudio** (2026-12-13): a classe do emotion2vec não serve nem relativa ao personagem; a intensidade e o
  sussurro (fração com tom do Praat abaixo de 0,3) servem. Confira pela medida antes de chamar uma fala de sussurro: "You need
  me." parecia e não é.
- **O v17 ignora "whisper" e "shouting" na etiqueta** (2026-12-13): acertar a etiqueta não muda a voz. O que faz sussurrar é
  a referência já sussurrada (`"ref_lib": "whisper"` no `gerar_com_juiz.py`). Antes de trocar a fonte de uma etiqueta, meça se
  a voz obedece a ela.
- **Referência sussurrada: a desenhada com "whisper" é outra pessoa** (2026-12-13; ECAPA 0,14 contra 0,38 da profissional, e a
  escuta disse "mais velha"). Use a amostra do próprio personagem com a vibração trocada por ar (`Sussurro`). Compare sempre
  com a profissional sussurrada: no sussurro a semelhança cai até na mesma pessoa.
- **Escolheu o melhor de vários ajustes na mesma bancada? Confirme em sementes novas** (`"semente_inicial"` no
  `gerar_com_juiz.py`): o sussurro ganhou de 37 a 32 na rodada da escolha e perdeu de 35 a 39 na confirmação.
- **UTMOS não julga sussurro:** até a profissional sussurrada leva 1,37 (2,59 na fala normal dela). "Voz pouco natural" numa
  fala sussurrada, e a queda do "geral" por isso, não são defeito; meça sempre a profissional na mesma régua.
- **`localhost` no Windows custa ~2 s por pedido** em Python (tenta IPv6 antes): use `127.0.0.1`.
- **Fim seco:** a voz gerada já cai rápido e vai a silêncio digital; não é o `AjustarFimPelaVoz` que corta a cauda. Meça a queda
  de −6 a −20 dB (profissional 65–100 ms, lib 50 ms), não só o nível da última sílaba.
- **IA que ouve áudio, de fora, não escolhe como o usuário** (2026-12-12, 104 pares já marcados): 17 e 21 de 57 pares com
  vencedor em duas rodadas (acaso 17), firme consigo mesma (87 de 104) e com viés para a letra B (76% na página grande).
  Ela ouve defeito real (um "Se" e um "E" a mais no início, que o Whisper também ouviu), mas o usuário às vezes prefere
  essa voz. Prova pronta para outra IA: `dados/testes/regua/pagina_grande_ia` (`montar.py`, `conferir.py`).
- **Sussurro: confira de onde vem o rótulo antes de calibrar** (2026-12-13). As "33 falas sussurradas marcadas" eram as que a
  própria regra marcou. Rótulo independente já existe no disco: as legendas para surdos marcam "(whispering)" (74 falas
  aproveitáveis em How I Met Your Mother). A escuta por IA disse "o ator sussurra" em 6 de 6 trechos, sem nenhum trecho de
  controle: inclua falas que o ator não sussurra. Três delas têm 89 a 93% de vibração e volume normal.
- **Sussurro gerado: o texto conta.** Fala curta quase só de sons vozeados ("Um por um.") vibra com qualquer semente da mesma
  referência; aí se troca a referência (a de mais ar), não a semente.
- **Escuta por IA: use o molde [prompt-escuta-ia.md](prompt-escuta-ia.md)** (dicas que o usuário passou em 2026-12-13). Na tabela
  vai só o texto-alvo, nunca o que cada versão diz (a IA copia a tabela em vez de ouvir); 5 a 15 trechos, ~5 min de áudio;
  o que se ouve (ar ou vibração, palavras, segundo do defeito) antes de `melhor`, que é o último campo; desempate escrito
  (sopro sem rouquidão > crepitação > voz plena, só onde o ator sussurra); voz normal do personagem e início exato de cada
  versão; `Igual` e `null` sem punição. Misture falas que o ator sussurra e que não sussurra, como controle.
- **Ritmo do sussurro:** a mesma lista sugere no máximo 6 a 7 sílabas por segundo na fala sussurrada. Não medido na lib (o
  limite geral da rodada do Derry é 8,5): meça na dublagem profissional sussurrada antes de mudar.
- **Derry v7 (sussurro ligado, 2026-12-13):** nas 21 falas que o ator sussurra, a vibração mediana da voz gerada caiu de 44%
  para 25% pelo Praat (ator 5%, profissional 24%); as graves subiram de 7 para 12 porque 5 sussurradas levaram "timbre diferente" (semelhança 0,25 a 0,43). A régua
  de timbre compara com a voz normal e cai no sussurro até na mesma pessoa (profissional 0,38): decida de ouvido, não por ela.
- **"Estalos" do juiz em fala sussurrada é falso positivo:** a regra conta diferenças > 0,3 entre amostras, e o chiado do sopro
  tem muitas (69 a 148, espalhadas por 40 a 71 ms, no máximo 14 vezes a vizinhança; nenhuma isolada).
- **Pacote v5 x v7 com os 14 trechos de sempre mede pouco quando só o sussurro muda:** a fala avaliada é outra em 4 (06, 07,
  10 e 12); nos demais é a mesma voz e vale como controle de `Igual`. Escolha os trechos pelas falas que mudaram.
- **Meça o sussurro gerado pelo Praat, não só por `FracaoComTom`:** a conta da lib (8 kHz) deu 10% onde o Praat deu 25%, e 18%
  em "o medo sem fim." onde ele deu 50%. A escolha da semente passou
  a usar `FracaoVibrando`, que erra o Praat em 0,047 (a antiga, 0,136).
- **Peça a mesma escuta à IA duas vezes:** no pacote de 15 sussurros ela repetiu o `melhor` em 8 e o `som` em 19 de 30, inverteu
  o trecho 02 e chamou de "idênticos" pares com 10 dB de diferença de ar. Só use o que sai igual nas duas.
- **Fala curta engana a detecção do sussurro:** "Guys!" (0,25 s na transcrição) é chamado, não sussurro, e foi marcada porque o
  ar alto afrouxa o limite. Nessas falas a medida muda muito com a janela:
  abaixo de 0,8 s só conta a falta de tom.
- **Todo prompt para a IA termina perguntando o que melhorar** para chegar ao resultado (pedido do usuário, 2026-12-14), depois do
  JSON, para a opinião não puxar as respostas. Trate as sugestões como hipótese: confira com a chave e com medida.
- **`inicio` e `fim` do `.dublagem.json` são os da voz dublada, não os da boca do ator** (2026-12-14): medir o ator neles fez 3
  falas em voz plena ("Oh.", "Come.", "Come on, keep up.") parecerem sussurro sem etiqueta. Para medir o ator, use os
  tempos da transcrição.
- **Teste o ouvido da IA antes de confiar no "voz plena" dela:** trechos soltos no mesmo volume, sussurros e vozes plenas
  conferidos pelo Praat no próprio recorte, repetições e a fala com e sem a cena (`dados/testes/autocorrecao/teste-ouvido`).
- **Inglês ouvido antes da voz dublada:** confira primeiro o tempo da palavra contra a legenda. O Whisper marca a palavra solta até
  1 s tarde, e fora das falas a lib devolve o original inteiro; no Derry não era resto do separador.
- **Grito que sai calmo ("Guys!"):** o ator grita a ~590 Hz (o normal dele é 230) e 5 dB acima; a lib mede a subida (o tom dela só vai
  até 450 Hz), mas o modelo de etiquetas não marcou "shouting". "Run!" tinha a etiqueta e saiu a 102 Hz: falta testar o gerador.
- **Texto estranho na fala encurtada:** a revisão de naturalidade roda antes do encurtamento; olhe `adaptacoes` no ajustes.json.
- **Fim seco:** calibre na profissional antes de reprovar (40 ms pegaria até 24% dela; 25 ms, até 4%) e compare só na mesma
  condição. Quase sempre uma das 4 sementes já acaba macio: escolha entre elas (`EvitarFimSeco`) em vez de processar o som.
  **Antes de corrigir, meça no som final** (2026-12-15): o aviso da avaliação olha a voz antes da sala e do fundo. De 43 avisos do v22 só 4 continuam
  secos na voz separada da mistura, e a lib (2,7% abaixo de 25 ms) não é mais seca que a profissional (4,5%).
- **Tradução sem sentido:** confira primeiro o inglês contra a legenda. "Encontrar os mortos" era erro do Whisper ("meet dead" no
  lugar de "the meat that"), não do tradutor; para testar uma correção, transcreva de novo (o `*.transcricao.json` guarda o erro).
- Juiz de emoção (2026-12-14): compare a voz com a profissional **dentro do personagem** (valor menos a média do
  personagem); a correlação bruta premia o timbre (a amostra fixa "segue" a profissional com 0,72). E nunca meça emoção
  numa bancada cuja amostra de voz é a própria fala profissional (`conjunto_grande` do Thunderbolts): a voz copia a
  interpretação da amostra e passa do ator (107–113%).
- Nota por palavra (2026-12-15): compare com o **ator**, nunca com a profissional: duas vozes lendo as mesmas palavras em
  português já se parecem (0,28, mais que o ator, 0,12). E desconte o que o texto já daria.
- Título que destoa dos outros numa medida (Silent Hill 0,06 contra 0,5) pede conferir os dados antes de explicar: o inglês
  estava cortado 11 s fora de hora. Confira o atraso EN×PT no título inteiro, não em 3 pontos com busca curta.
- **"A voz não diz o texto" pode ser a conferência** (2026-12-15): 14 de 19 eram grafia do Whisper ("Kwai"/"Quai"), título em
  maiúsculas ou interjeição. Antes de mexer na voz, dê ao Whisper a escolha entre o texto certo, o que ele ouviu e outras falas.
- **Compare versões com o mesmo critério e a mesma trilha:** reavalie as duas com `avaliar-dublagem`; a queda de 48 para 29 graves
  era quase toda da régua, e o ganho da voz foi de 48 para 43.
- **Refaça a transcrição antes de caçar erro de tradução** (2026-12-16): 5 das 14 falas sem sentido vinham de um JSON de
  16 dias antes, que a lib atual já transcreve certo. O JSON ao lado da mídia não diz com que versão foi feito.
- A avaliação que a `dublar` grava usa a voz antes da mixagem; a da `avaliar-dublagem`, a voz separada do filme. As contagens
  de graves das duas não se comparam (a mesma versão deu 35 e 43).
- **Furos em palavra solta** (2026-12-16): o `furos.py` pedia 0,2 s de cobertura, e "How?" tem 0,15–0,25 s de voz: 18 dos
  29 furos do v22 (Derry + Superman) eram a régua. Agora o mínimo é metade da voz original quando ela é curta (29 → 17).
  Dos que sobram, os de verdade: volume (a janela da transcrição na palavra solta cai no silêncio e a lib baixava a voz
  até 9 dB; corrigido em `Dublador.JanelaNivel`), começo da dublada uns décimos depois da boca, palavra que o Whisper
  inventou ("Kwai") e voz que o gerador não fez ("Não se preocupe", ganho pedido no teto de 15 dB).
- Para achar a causa sem GPU: `furos.py` roda na mistura dublada (faixa 0 do `.mkv`) e no canal central do original; o
  `ganho` de cada fala no `dublagem.json` mostra o volume que a lib aplicou (−9 em palavra solta = janela no silêncio).

- **Teste a régua na voz do ator antes de consertar a voz** (2026-12-16): 16 das 23 falas graves do Superman e do Derry eram erro da
  conferência. O timbre (ECAPA) abaixo de 1,8 s reprova o próprio ator em até metade das falas. Ao mudar o critério, as contagens
  antigas deixam de valer: diga que a queda é da régua.
- **Conferência com folga fixa ouve o vizinho** (2026-12-16): "Eles vão voltar?" e "Treinando" foram reprovadas ou acusadas de som a
  mais por causa da fala ao lado. Desde o critério 8 a folga para na fala vizinha. E o Whisper escreve "O que você" ou "E o que você"
  quando a voz diz "Que que você": palavra a mais no que ele ouviu não prova som a mais na voz.
- **Confira cada ponto da avaliação de outra IA** (2026-12-16) no áudio e nos dados antes de corrigir ou de dizer "confirmado": ela
  acertou a voz trocada, a raiz e o sujeito que falta; o "fazendo" cortado era do nosso recorte; o som extra existia, mas a
  transcrição não mostra isso: veja a energia do WAV gerado (ruído agudo, pausa, voz; cerca de 5% das vozes, tirado em
  `VozGerada.Aparar`); e
  decidir quem fala pelo diálogo, dica dela, piorou (21 de 33 contra 23).
- **Alongar também muda o sentido** (2026-12-16): "Aqueles olhos amarelos" virou "Aqueles são olhos amarelos". Frase sem verbo não vira
  afirmação (`RevisaoTraducao`). Compare a dublada com a cena e a legenda do vídeo, não só com a transcrição, que pode estar errada.
- Grupo de duas falas com um homem e uma mulher se separa (`Falantes`): a semelhança de um sussurro curto junta gente diferente.
- **A voz lê a abreviação como está** (2026-12-16): "Srta." saiu "Sinteta" e "EUA", "éua". Elas viram extenso em `RevisaoTraducao.ParaFala`,
  antes de contar as sílabas.
- **O JSON da transcrição já traz a tradução** (2026-12-16): regra que mexe no texto original depois da transcrição precisa apagar a
  tradução da frase (`NomesLegenda.Trocar`), senão não muda nada no que se ouve. Confira `traducao` no JSON antes de redublar.
- Fala cortada por outra pessoa para numa palavra inteira ("Não sei."), não no meio dela (`RevisaoTraducao.Interrompida`).
- **Fala encurtada à toa** (2026-12-17): antes de culpar a tradução, veja o `gatilho` em `.ajustes.json`: "Posso te entregar mais rápido
  que os outros." tinha 1,75 s de voz para 2,75 s de tempo e foi encurtada só pela conta de sílabas. Voz rápida com tempo sobrando é
  desacelerada, não encurtada.
- **Perguntar ao gemma se a fala está errada não funciona**, nem com pergunta fechada e só nas suspeitas: ele acha defeito em fala certa.
  Erro que se vê no par inglês/português vira regra em código, conferida antes contra todas as falas guardadas em `dados/`.
- **O encurtamento desfaz o que outro passo acertou** (2026-12-17): "Senhorita Lane." voltava a "Srta. Lane." e "antes de você | tomar…" virava
  "assumiu e decidiu…", com a tradução inteira certa. Erro no texto final: leia `.ajustes.json` (`adaptacoes[].tentativas`) antes de mexer
  na tradução. Só diga que está corrigido depois de ver o texto **final** no `.dublagem.json`.
- **Som a mais antes da fala** (2026-12-17): a IA ouviu "Vandô sou curandeira" e a nossa conferência já tinha ouvido "Não sou curandeira", mas a
  nota de concordância (0,95) deixava passar. Antes de duvidar da IA, leia `transcrito` no `.avaliacao.json`.
- **Regra de voz medida em Python e escrita em C#**: confira se as duas contas são a mesma (média com ou sem peso) e se a fala mudou no
  `.dublagem.json` novo. A das falas curtas foi dada como pronta e não mudou nenhuma da Lois.
- **Fala corrida com silêncio depois** (2026-12-18): procure o caso no `EncaixeTempo` antes de mexer na tradução. Terminar sempre com a boca
  acelerava 62 das 130 falas do Derry com silêncio em seguida; e a fala longa demais para a boca saía a 1,15× mesmo já passando dela.
  Para achar: `aceleracao` no `.dublagem.json` contra o `inicio` da seguinte; o fim da boca está na transcrição (`frases[i].fim`), não no relatório.
- **Pergunta que "sai como afirmação"**: na dublagem profissional (títulos do treino do v21) a pergunta de sim/não sobe no fim só em 35% das vezes
  (afirmação 23%, pergunta com "o que/onde/como" 19%). Forçar subida vai contra o profissional; sem bancada com o juiz, fica em aberto.
- **Regra recusada antes não volta sem fato novo**: leia o parágrafo da rodada anterior em `docs/modelos.md` ("Não entrou: ...") antes de
  implementar a dica da IA; a divisão "Chifres de osso afiado. Ele perfurou" já tinha sido recusada por só ocorrer nessa cena.
- **Dica da IA sobre a causa se confere medindo** (2026-12-19): ela disse que as perguntas caíam por copiar a descida do ator; na voz
  separada da nossa dublagem o fim não segue o ator (r 0,03) e as perguntas de sim ou não já sobem mais que na profissional. Meça
  ator × profissional × nossa no mesmo recorte (voz separada em `dados/conjuntos/referencias/<titulo>/medir`) antes de mexer.
