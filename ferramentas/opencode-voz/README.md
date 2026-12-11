# Conversar por voz com o OpenCode (mãos-livres)

Ferramenta pessoal, fora da lib: um botão **Conversar** no OpenCode Desktop que deixa o microfone aberto, percebe
sozinho quando você para de falar, envia a fala como mensagem para a sessão aberta, lê a resposta em voz alta enquanto
o modelo ainda escreve e volta a ouvir. Falar por cima da leitura interrompe a voz. Tudo local e **só na CPU**: a GPU
fica para o Qwen do Magnitude.

```
microfone (janela do OpenCode) ── detector de fala ──► Whisper small (CPU) ──► mensagem na sessão
alto-falante ◄── Kokoro pt-BR (CPU), frase a frase ◄── resposta do modelo, em fluxo
```

| Peça | Onde | O que faz |
|---|---|---|
| Serviço de voz | `docker-compose.yml` + `servidor/voz.py`, contêiner `opencode-voz`, `http://127.0.0.1:8010` | `POST /ouvir` (WAV 16 kHz → texto, Whisper `Systran/faster-whisper-small` int8, 6 threads, beam 1, filtro de silêncio), `POST /falar` (texto → WAV: Kokoro 82M ONNX `pf_dora`/`pm_alex`, ou Piper pt-BR `piper:faber`/`piper:cadu`/`piper:jeff`) |
| Plugin | `plugin/` (registrado em `C:\Users\<você>\.config\opencode\opencode.jsonc`) | `src/index.ts`: parte do servidor do OpenCode, repassa o áudio ao serviço, fala com as vozes do Edge (`edge:pt-BR-FranciscaNeural` etc., pacote `msedge-tts`) e grava o registro; `dist/gui-experimental.cjs`: o botão, o microfone, o detector de fala e a leitura |

A imagem é a do Speaches da lib (`transcritor/speaches:0.8.3-descarregar`, já traz faster-whisper e kokoro-onnx),
rodando o `voz.py` no lugar do servidor do Speaches, e o cache de modelos é o mesmo volume
(`transcritor_hf-cache-speaches`). Não baixa imagem nova.

## Usar

1. Docker Desktop aberto (o contêiner tem `restart: unless-stopped`, liga junto).
2. No OpenCode Desktop, abra uma sessão e clique em **Conversar** (acima da caixa de mensagem), ou `/conversar`, ou
   `Ctrl+Shift+Espaço`. Na primeira vez o Windows pede o microfone.
3. Fale normalmente. O botão mostra o estado: **Ouvindo… → Escutando você… → Entendendo… → Pensando… → Falando…**
4. Para desligar: clique no botão (menu) → **Desligar conversa**, ou diga "desligar a conversa". "Pode parar" ou
   "silêncio" calam a voz; o menu também troca a voz (feminina/masculina), a espera depois da fala (0,7 a 2 s) e se
   falar por cima interrompe.

Enquanto a conversa está ligada, a sessão recebe uma instrução extra (respostas curtas, faladas, sem markdown nem
código em voz alta); ela sai quando você desliga.

## Instalar do zero

```powershell
docker compose -f ferramentas/opencode-voz/docker-compose.yml up -d
```

Os dois modelos precisam estar no cache (o serviço roda offline). Se faltarem, baixe pelo Speaches da lib:

```powershell
docker compose up -d speaches
```

```powershell
curl.exe -X POST http://localhost:8000/v1/models/Systran/faster-whisper-small
```

```powershell
curl.exe -X POST http://localhost:8000/v1/models/speaches-ai/Kokoro-82M-v1.0-ONNX
```

No `opencode.jsonc` global, em `"plugins"` (o `options` vazio é obrigatório: sem ele o OpenCode 2.5 não carrega o
plugin):

```jsonc
{ "package": "F:\\Projeto\\transcritor-lib\\ferramentas\\opencode-voz\\plugin", "options": {} }
```

Na pasta `plugin`, rode `npm install` uma vez (instala o `msedge-tts`, para as vozes do Edge; `node_modules` fica fora do Git).

O OpenCode recarrega o plugin sozinho quando o arquivo muda; não precisa reiniciar o app.

## Vozes

Padrão: **Edge Francisca** (escolha do usuário em 2026-12-11, junto com Antonio e Thalita, que vêm logo depois no menu). Sem internet, a fala cai sozinha para a Piper Cadu, local. O menu do botão troca a voz (ela se apresenta ao trocar). Comparação de 2026-12-11, mesma frase de 150 letras:

| Voz | Onde roda | Tempo da frase | Observação |
|---|---|---|---|
| Kokoro `pf_dora`, `pm_alex` | CPU, contêiner | ~2 s | sotaque de inglês: o Kokoro não foi treinado em pt-BR |
| Piper Faber, Cadu, Jeff | CPU, contêiner | ~0,5 s | pt-BR nativo, mais robótico; ~60 MB cada (`rhasspy/piper-voices`) |
| Edge Francisca, Antonio, Thalita | internet (Microsoft) | ~3 s | as mais naturais; o texto da resposta sai do PC |

A voz da dublagem (OmniVoice pt-BR) soaria melhor, mas pede ~2,2 GB de VRAM e o Qwen já ocupa ~11 dos 12 GB.

## Medido (2026-12-11, Ryzen 7 5700G, com o Qwen4 35B-A3B carregado)

- Entender 7 s de fala: ~2,3–2,9 s (Whisper small int8, 6 threads). O servidor do Speaches levava ~6 s com o mesmo
  modelo, por isso o `voz.py`. O `large-v3-turbo` na CPU levou ~8 s: lento demais para conversa.
- Falar: frase curta (23 letras) 0,5–0,8 s; frase de 105 letras ~2,2 s (Kokoro na CPU). A primeira frase da resposta
  começa a tocar enquanto o modelo ainda escreve o resto.
- Memória: ~1,3 GB de RAM no contêiner; 0 de VRAM.

## Ajustar

- `dados\opencode-voz\registro.log`: níveis do microfone a cada ~2 s, início e fim de cada fala, o que o Whisper
  entendeu e o que a voz leu. É por ele que se acertam os limiares.
- O detector é por energia, com piso de ruído medido no primeiro meio segundo e ajustado depois. Barulho que não é fala
  (música, teclado, a própria voz pelas caixas) passa do limiar: depois de 1,3 s gravando, o Whisper ouve o começo e,
  se não for fala, a gravação é descartada e o piso sobe até o nível desse barulho. Só fala confirmada interrompe a
  leitura.
- Sensibilidade (`sensibilidade`, padrão 15 dB acima do piso) e os outros ajustes ficam no `localStorage` da janela
  (`conversa-voz.prefs`).

## Limites conhecidos

- Só funciona numa sessão já aberta (num rascunho de sessão nova o OpenCode ainda não tem para onde enviar).
- A API de plugin de janela do OpenCode é experimental (`gui-experimental`) e pode mudar entre versões; testado na 2.5.1.
- Com caixas de som em volume alto, sem fone, o cancelamento de eco do Chromium pode deixar passar a voz lida; o filtro de
  eco descarta frases que repetem o que acabou de ser lido.
