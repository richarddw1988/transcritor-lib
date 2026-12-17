---
name: avaliar-dublagem
description: Rodada de melhoria da dublagem da transcritor-lib (comando `dublar`, projeto Transcritor.Dublagem) com régua medida. Use sempre que o usuário ouvir um trecho dublado e listar problemas por tempo ("0:19 trocou a voz", "1:06 fica mudo", "voz de microfone", "não soou natural", "melhorou muito, mas…"), pedir para dublar ou redublar a mídia de teste, comparar com a dublagem profissional ou com a legenda, medir furos, sincronia, gênero das vozes, volume, timbre ou naturalidade da tradução (inclusive testar outra instrução/LLM de adaptação: gênero de quem fala e de quem ouve, ênfase, sílabas por trecho), ou mexer em qualquer coisa de Transcritor.Dublagem que mude o que se ouve — mesmo que ele não fale em "avaliar".
---

# Rodada de avaliação da dublagem

O ciclo que funciona: o usuário ouve 3 min e aponta problemas por tempo → para cada ponto, descobrir a causa **medindo**
(não chutando) → corrigir na lib com teste do caso real → dublar de novo os 10 min de teste → medir com as réguas abaixo
→ mandar o trecho de 3 min para ele ouvir → registrar números em `docs/modelos.md`. O ouvido do usuário é a régua final;
as medidas servem para achar a causa, não piorar o resto e não depender só da escuta.

Fale em português do Brasil. Leia `references/licoes.md` antes de diagnosticar: ali estão as armadilhas já pagas.

## 1. Preparar a mídia de teste (uma vez por mídia)

A mídia ideal tem faixa original 5.1 (canal central = diálogo), **dublagem profissional** (faixa dupla) e legenda no
idioma original. Confira as faixas com `ffprobe` e rode:

```
python .claude/skills/avaliar-dublagem/scripts/preparar.py --midia M.mkv --pasta AVAL --faixa-original 1 --faixa-profissional 0 --legenda 0
transcritor arquivo AVAL/profissional.wav --idioma pt --saida Portugues --json AVAL/profissional.json
```

Use a pasta de rascunho da sessão (scratchpad) para AVAL e para as saídas: mídia de teste não vai para o Git. A
transcrição da profissional é régua de texto (o que o dublador disse em cada ponto), não verdade absoluta: ele muda o
sentido para caber na boca.

## 2. Entender cada ponto que o usuário ouviu

```
python .claude/skills/avaliar-dublagem/scripts/pontos.py --pasta AVAL --dublada AVAL/M.vN.pt.mkv 0:59 2:13 171.3
python .claude/skills/avaliar-dublagem/scripts/quadros.py --midia M.mkv --saida AVAL/tira.jpg 152.3 156.2
```

`pontos.py` mostra lado a lado a legenda, a profissional e as falas da lib (personagem, voz, aceleração, ganho, se foi
alongada/encurtada/cortada, original → texto). `quadros.py` monta os quadros do vídeo para ver **quem fala** — é a régua
de personagem e gênero (ver lições). O trecho que o usuário ouve começa no 0 da mídia; se for recorte, some o início.

Para cada ponto, escreva a causa em uma frase antes de mexer no código. Se a causa for uma regra que pode errar em
outros lugares, simule a regra nova nos 10 min (os JSONs e PCMs da pasta bastam, sem GPU) e liste o que mudaria: só
adote se as mudanças forem as certas.

## 3. Corrigir na lib

- Teste xUnit com os números do caso real (tempos, textos, semelhanças), comentário dizendo de onde vieram.
- Constante nova com `<summary>` que diz o que foi medido e por que esse valor.
- Documentação no mesmo commit (tabela do `CLAUDE.md`): `docs/manual.md` (seções 4 e 6), `appsettings.json` do Cli
  para opção nova, `docs/modelos.md`, README se mudar o uso de um modelo.
- `dotnet build` sem avisos e `dotnet test` passando.

## 4. Dublar os 10 min de teste

```
src/Transcritor.Cli/bin/Debug/net10.0-windows/transcritor.exe dublar M.mkv --para pt --idioma en --saida AVAL/M.vN.pt.mkv
```

Rode em segundo plano (8–15 min). A lib reaproveita `M.mkv.transcricao.json` ao lado da mídia; para transcrever de
novo, apague-o e passe `--idioma` (sem ele a lib pode escolher a faixa já dublada). A lib liga e desliga os serviços;
para medidas fora dela (separador, Ollama, dublador) deixe só um serviço de GPU ligado por vez (12 GB) e não use a GPU se
outra sessão estiver usando (skill `gpu-compartilhada`: quem está usando, como combinar e esperar).

## 5. Medir

```
docker start separador   (a lib desliga o separador no fim da dublagem; docker stop separador depois)
python .claude/skills/avaliar-dublagem/scripts/separar_voz.py --pasta AVAL --midia M.mkv --faixa 1 --nome original   (uma vez)
python .claude/skills/avaliar-dublagem/scripts/separar_voz.py --pasta AVAL --midia M.mkv --faixa 0 --nome profissional (uma vez)
python .claude/skills/avaliar-dublagem/scripts/separar_voz.py --pasta AVAL --midia AVAL/M.vN.pt.mkv --nome vN
python .claude/skills/avaliar-dublagem/scripts/medir.py --pasta AVAL --transcricao M.mkv.transcricao.json vANTES=AVAL/M.vA.pt.mkv vN=AVAL/M.vN.pt.mkv
.venv-medidas\Scripts\python .claude/skills/avaliar-dublagem/scripts/voz_praat.py AVAL/voz_vN.wav 33.3 36.0   (um trecho)
.venv-medidas\Scripts\python .claude/skills/avaliar-dublagem/scripts/juiz_emocao.py --titulo AVAL AVAL/M.vA.pt.mkv.dublagem.json --versoes vA vN --palavras --json AVAL/juiz_emocao.json
```

Emoção sem escuta (título DUAL, CPU, ~4 min por versão de 10 min): `juiz_emocao.py` diz se a voz sobe e desce junto com
a dublagem profissional da mesma fala (ativação, dominância, tom, fração com tom e HNR, tudo relativo ao personagem), com
o ator original como teto, o sorteio como acaso, a diferença pareada entre versões e a lista de falas "calma/intensa
demais". Ativação e dominância vêm do WavLM do Odyssey 2024 (`ativacao_odyssey.py`); `--medidor msp` usa o msp-dim antigo,
com cache próprio: nunca compare notas de medidores diferentes. Use 100 falas ou mais (Derry + Superman juntos); diferença abaixo de ~0,08 é ruído. Com `--manifesto` mede
bancadas de falas soltas, mas nunca uma bancada cuja amostra de voz é a própria fala profissional (a voz copia a
interpretação e passa do ator). Com `--palavras` sai também a nota por palavra (`juiz_palavra.py`, Whisper small na CPU pela
imagem do Speaches): o destaque cai na palavra que o ator destacou? Ali o teto é a profissional contra o ator, e só vale a
média: use Derry + Superman + Malcolm E01 e compare com a margem impressa. `conjunto_juiz.py` refaz o conjunto
de 2.046 pares de 13 títulos (valida a régua; sem versões, só o teto). Números e validação: docs/modelos.md, "Juiz de emoção contra a dublagem profissional".

O que cada régua diz (e o que não diz):

| Régua | Mede | Cuidado |
|---|---|---|
| furos | fala da legenda com voz original e sem voz dublada (sem fala, cobertura < 50% ou sem som) | legenda sem fala no canal central não conta |
| boca aberta sem voz / voz de boca fechada | quadro a quadro contra a voz original | a profissional fica em ~14% / 24%: não persiga 0% |
| chrF e marcas escrita/fala | texto contra a transcrição da profissional, por janelas de 10 s | chrF penaliza reescrita boa; use junto com a leitura das falas |
| adaptadas com muleta | "né", "viu", "realmente"… nas falas encurtadas/alongadas | o usuário ouve como fala estranha |
| volume (inclinação, salto) | quanto a voz segue o volume da original | profissional ~0,40; 1 = copia tudo |
| timbre 1-3k/3-6k/6-8k | espectro da mistura nas falas, contra original e profissional | a mistura inclui o fundo |
| tom (r com a original) | se o tom de cada fala sobe e desce com o do ator | profissional 0,72; deslocar o tom fala a fala foi rejeitado de ouvido |
| tom do personagem x ator (st) | distância entre o tom mediano de cada personagem dublado e o do ator | média ponderada pelas falas; a profissional tem outro elenco |
| fundo nas falas (dB) | quanto o fundo (mistura menos voz) cai nas palavras contra o da original | profissional −1,9; muito abaixo = "a música some e os personagens só conversam" |
| voz acima do fundo (dB) | voz separada menos fundo, nas palavras | original 15, profissional 17; 30 = "como se estivesse sendo gravado no microfone" |
| cauda da voz (dB) | nível 20/50/100/150 ms depois do fim de cada fala na voz separada  | original −16/−23/−29/−29; voz seca cai 5 dB mais rápido = "microfone" |
| emoção contra a profissional (`juiz_emocao.py`) | se a voz acompanha a interpretação profissional fala a fala, dentro do personagem; nota 0 a 1, % do ator | medidor odyssey: ator 0,66, lib atual 0,22, v28e 0,18, acaso até 0,09 (2026-12-14; com o msp-dim, de antes: 0,62, 0,15 e 0,17); não diz se soa natural nem acha defeito de texto |
| ênfase por palavra (`juiz_emocao.py --palavras`) | se a voz destaca (tom e volume) as palavras que o ator destacou | Derry + Superman + Malcolm E01: profissional 0,19, v28e 0,07, acaso até 0,06 (2026-12-15); sinal fraco, só na média de 270 falas ou mais |
| sopro e aspereza (`voz_praat.py`: HNR, jitter, shimmer, vozeado; para uma análise completa de um trecho — curva de tom e intensidade, pausas, roteiro de escuta e de correção do TTS — veja a skill `voice-performance-lab`) | quanto ar e ruído há na voz de um trecho, sem confundir com volume | use na voz separada; risadas do Malcolm E01: ator HNR 3,5 dB × v7 9,2 × v8 1800 6,0 (a geração ri "limpo" demais); ambiente `.venv-medidas` na raiz |

Avaliação automática (`dublar` já roda; para uma versão gravada: `transcritor avaliar-dublagem M.mkv AVAL/M.vN.pt.mkv`):
medidas locais (UTMOS, faixa de tom e de intensidade contra o ator, ritmo e pausas, gênero e timbre, transcrição contra o
texto, sentido pelo `gemma3:12b`) gravadas em `AVAL/M.vN.pt.mkv.avaliacao.json`, fala por fala, com as medidas cruas em
`notas.medidas`. Não dá nota de emoção. Enquanto o critério não estiver calibrado (docs/modelos.md, "Avaliação
automática da dublagem"), é mais uma régua, não o veredito: compare as falas que ela reprova com o que o usuário ouviu e
registre se bateu. Dublagem não liberada sai como `M.vN.pt.revisar.mkv`: passe `--saida` com o nome da versão e procure
o `.revisar` se o arquivo não aparecer. A liberação é pelos problemas graves (as notas só informam); liberada sem emoção avaliada é `aprovadaAcustica`, não `aprovada`.

Gênero e personagem: confira no vídeo (`quadros.py`) as falas em dúvida e conte certas/erradas por personagem; o modelo
de idade e gênero **não** é régua (erra adultos de voz clara e gritos).

**Tradução/adaptação** (trocar a instrução ou o LLM da adaptação, passar ao LLM o que foi medido no ator):
`scripts/traducao_medida.py` compara a versão nova com a da lib nas mesmas falas — ênfase preservada (e a posição dela
contra o inglês), erro de gênero de quem ouve, sílabas por segundo contra o ator, sílabas por trecho entre pausas e
fidelidade (`InstrucaoSentido` da lib). O LLM recebe medidas, não decide atuação. O "guia" do LLM (equivalente a uma skill para ele) são pares reais inglês → dublagem profissional de um episódio fora do teste (`scripts/exemplos_adaptacao.py`), passados como exemplos com `--exemplos`; só entra na lib se os números melhorarem e o usuário ouvir. Gemma é uma tarefa de GPU: siga
`gpu-compartilhada` e descarregue com keep_alive 0 no fim.

## 6. Entregar

- **IA que ouve só julga depois da prova de ouvido**: `scripts/ouvinte_nvidia.py --modelo ID` faz pares com resposta
  conhecida nas duas ordens. O Nemotron 3 Nano Omni não passou (2026-12-14: só acerta raiva × neutro); para intensidade,
  use o `juiz_emocao.py`. O áudio sai da máquina.
- **Nunca mande página de escuta sem o juiz aprovar** (skill `transferir-prosodia`, `scripts/juiz.py`: transcrição
  palavra a palavra contra o texto, gênero, estalos, voz falhada, atropelo): o `montar_pagina.py` se recusa sem o
  relatório. Conte os estalos e confira o texto ouvido antes de qualquer envio. Scripts que chamam o dublador por fora
  da lib mandam `"modelo": "edwixx/omnivoice-brpt-v15"` e a referência com o texto que ela diz de verdade.

- Trecho para ouvir (3 min, 720p):
  `ffmpeg -v error -y -i AVAL/M.vN.pt.mkv -t 180 -map 0:v:0 -map 0:a:0 -vf scale=-2:720 -c:v libx264 -preset medium -crf 27 -c:a aac -b:a 128k AVAL/trecho.vN.720p.mkv`
  e mande com a ferramenta de envio de arquivo. Apague as versões e PCMs de rodadas anteriores que não forem mais
  comparadas.
- `docs/modelos.md`: seção nova com data, régua, tabela antes/agora (só números medidos; o resto "não medido"), o que
  mudou e "O que sobra"; atualize "Escuta" da seção anterior com o que o usuário relatou.
- Commit em português, com os números no corpo. Push só se o usuário pedir.
- Responda ponto a ponto do que o usuário apontou (o que mudou, o que não deu e por quê), com os números da tabela.

**Todo áudio de antes/depois da nossa dublagem vai em pacote** (regra do usuário, 2026-12-16, sem ele precisar pedir):
um áudio do original em inglês e da dublagem profissional, um da nossa dublagem antes e depois, e um prompt com o mapa
dos dois que pede dicas de correção. Gere com `scripts/pacote_antes_depois.py` (formato do pedido no começo do script),
leia o prompt antes de mandar. O prompt pede dicas para os pontos que continuam errados (`abertos`, um por um) e lista o que já
foi testado e falhou (`testados`), para a IA não repetir (pedido do usuário, 2026-12-17). Confira no áudio cada ponto que a IA apontar antes de corrigir.

**Regra de texto vale para qualquer vídeo, nunca para uma fala** (regra do usuário, 2026-12-17: "genérico, nada engessado"). Antes de
pôr uma troca em `RevisaoTraducao`, rode `scripts/medir_regras.py`: ele conta cada regra nas legendas de outros títulos. A que só pega a
cena que a originou não entra; o ponto fica em aberto e é dito ao usuário.

## 7. Limpar

Ao fim de cada rodada (CLAUDE.md, "Como trabalhar"): ao fim de cada rodada, rode `.\scripts\checar-espaco.ps1`, deixe o que a rodada criou na pasta do assunto dentro de `dados\` (ver `docs/manual.md`, seção 3, "A pasta dados"), remova os contêineres parados e as imagens de teste daquela rodada e liste ao usuário o que sobrou e quanto ocupa; apagar o que custa horas para refazer, ou um modelo, continua pedindo o OK dele. As versões dubladas ficam em
`dados\dublagens\versoes\<versão>` e o cache de vozes em `dados\dublagens\cache`; quando o usuário decidir uma
escuta, proponha apagar os `.mkv` das versões descartadas (os `.json` ficam).

## 8. Atualizar esta skill

Ao fim de cada rodada, se aprendeu algo que pouparia tempo na próxima (armadilha, régua nova, script que teve de
escrever à mão), acrescente em `references/licoes.md` ou nos scripts e faça o commit junto.
