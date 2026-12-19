# Treino de emoção do OmniVoice (adaptador LoRA)

Ensina o fine-tune pt-BR do OmniVoice (`edwixx/omnivoice-brpt-v15`, a voz da dublagem) a seguir uma etiqueta de emoção
na instrução: `portuguese accent, angry, shouting`, `portuguese accent, sad`, `portuguese accent, whisper`... Os dados
são as falas da **dublagem brasileira** dos títulos DUAL de `dados/videos`. Dos dados, só o adaptador adotado vai para o
Git (`modelos/emocao-v22`, padrão desde 2026-12-15, com a curva e o nível da fala do ator; `modelos/emocao-v17`, o anterior; as falas ficam em `dados/treinos/omnivoice/`). Nunca use `dados/gravacoes` (voz do usuário). Números e decisão:
[docs/modelos.md](../../../docs/modelos.md) e [docs/dublagem.md](../../../docs/dublagem.md).

| Arquivo | O que faz |
|---|---|
| `preparar.py` | Voz separada (Demucs `htdemucs_ft`, 24 kHz), recorte por frase da transcrição da lib até o primeiro silêncio depois da última palavra (`fim_limpo`; `--fins` só conta), nível e tom no canal central a 8 kHz (as mesmas contas da lib), impressão da voz (ECAPA) e tokens de áudio do OmniVoice |
| `etiquetar.py` | Emoção (neutral, happy, sad, angry, scared, surprised) e entrega (normal, shouting, whisper) de cada fala pelo `gemma3:12b`, com o texto, as vizinhas e o volume/tom em relação às falas de voz parecida. A instrução é a mesma de `AdaptadorDublagemOllama.InstrucaoEmocao` (um teste confere) |
| `rotular_audio.py` | Emoção de cada fala pelo áudio (emotion2vec+ large, na CPU): `falas/<título>.emo2vec.json`. Rótulo da 2ª rodada (`treinar.py --rotulos audio`) |
| `treinar.py` | `--prosodia PASTA` (v11) troca o texto do alvo pelo texto marcado de `prosodia.py` (`--sem-marca 0.2`: fração sem as marcas). Pares (referência neutra da mesma voz → fala com emoção) e treino LoRA com o código do pacote (`omnivoice.training`: construtor, processador, colador, `OmniTrainer`); `--teste N` só mede memória e tempo; `--raiva-forte DB ST` (v10) põe nos reforços (repetidos `--repetir-reforco` vezes) as raivas e gritos com volume ≥ DB e tom ≥ ST acima do normal da voz, e passa a neutra a raiva sem grito com volume e tom ≤ 0 |
| `bancada.py` | As mesmas falas sem adaptador e com cada adaptador, em vozes criadas pela instrução: timbre (ECAPA com a amostra), tom, dinâmica; para escolher o passo antes de dublar |
| `preparar_sons.py` | Risadas e suspiros da dublagem (adaptador v5): onde a legenda SDH em inglês marca [laughs]/[sighs], o maior trecho de voz fora das palavras na voz separada PT (0,25–2,5 s) vira alvo com o texto `[laughter]`/`[sigh]`; a fala mais perto diz de quem é a voz. Legenda com `_TESTE` no nome é pulada. `treinar.py --sons PASTA --repetir-sons 3 --excluir sorveteiro --neutras 2` |
| `preparar_risadas.py` | Risadas do v8 achadas pelo **áudio original em inglês**, não pela legenda: na voz separada EN, trechos fora das frases (0,25–2 s) com probabilidade ≥ 0,7 nos detectores v4 e v5 (`dados/treinos/deteccao/risada`, o menor dos dois); o maior trecho de voz fora das palavras PT ao redor vira alvo `[laughter]` com referência neutra da mesma voz. Fica fora a risada PT com parte com tom > 0,6 (cantada) ou com o mesmo som da voz EN (correlação > 0,5: claque ou ator sem dublagem); a soprada (tom ≤ 0,45) é repetida 3×. A SDH só confere. `treinar.py --sons dados/treinos/omnivoice/v8/risadas` (o campo `repetir` de cada som multiplica `--repetir-sons`) |
| `filtrar_risadas.py` | Risadas de `preparar_risadas.py` filtradas pela forma dos pulsos (v9): ficam as de 3 ou mais pulsos a até 250 ms um do outro com queda de 5 dB ou mais (risada ligada, com respiro), as com ar (planura ≥ 0,01) repetidas 3×; rajada única, cantada e suspiro saem. No v8: 80 de 274, 23 com ar. `python filtrar_risadas.py <risadas> <bases com voz/...> <saída>` |
| `preparar_risadas_en.py` | Risadas dos **próprios atores, em inglês** (v9): candidatos e probabilidade como `preparar_risadas.py`; o alvo é a risada separada de novo em banda cheia do canal central EN (`/en44/<título>.flac`, extraído antes com ffmpeg no Windows: a imagem não tem ffmpeg) e a referência é uma fala neutra do mesmo personagem (ECAPA ≥ 0,5), o mesmo trecho em inglês transcrito pelo Speaches e recortado da 1ª à última palavra. Fica fora referência com menos de 3 palavras ou 1,2 s e risada com tom fora de −4 a +10 semitons da referência (outra pessoa rindo). Grava `<título>.ref.pt` além dos tokens; `treinar.py` usa o par como está (`ref_propria`) |
| `pulsos_risada.py` | Forma da risada: pulsos (picos a até 14 dB do topo, vale de 5 dB), duração a −10 dB, ataque, queda em 50 ms, intervalo, parte com tom, planura espectral (ar) e variação do tom. Usado por `filtrar_risadas.py` e nas medidas das risadas geradas |
| `prosodia.py` | Curva por palavra das falas (v11): tom de cada palavra (Praat) em relação ao normal da voz (mediana das falas de ECAPA parecida) e volume em relação à fala; grava o texto marcado (`preço^+2`, `*quarto*`) em `<saída>/<título>.prosodia.json`. `marcar()` é a mesma para marcar a partir do inglês do ator. Só CPU (`.venv-medidas`) |
| `bancada_prosodia.py` | A voz obedece às marcas? No sorveteiro (fora do treino), gera cada fala com o texto marcado pela curva da dublagem profissional e mede o r do tom por palavra, faixa, pico na palavra certa, HNR e ECAPA. Fala com o dublador ligado; manda `"modelo": "edwixx/omnivoice-brpt-v15"` (sem isto o servidor usa o OmniVoice puro) |
| `reforco_volume.py` | v16: em cada alvo dos pares (`treinar.py --so-pares --salvar-pares alvos.json`), uma palavra (200–440 ms) sobe 5–8 dB e vira tokens de novo; grava `<título>.volume.pt/.json` com o trecho. `treinar.py --volume PASTA --fracao-volume 0.5 --peso-volume 3` soma o ganho na curva só ali e pesa a perda desses quadros. Na imagem do dublador, GPU, ~5 min para 3 mil alvos. Resultado em `docs/treino.md` (satura nas falas do ator) |
| `curvas.py` | Curva por quadro de 40 ms das falas (v12): tom (Praat) em semitons acima do normal da voz (o de `prosodia.py`) e volume em dB em relação à fala, no mesmo recorte dos tokens do alvo; grava `<saída>/<título>.curva.json`. `treinar.py --curvas PASTA` a passa pelo codificador de `docker/dublador/curva.py` (`--sem-curva 0.2`, `--deformar 0.15`, `--lr-curva 1e-3`); `bancada_prosodia.py --curva` manda a curva da própria fala profissional no campo `curva`. Com a transcrição em `midias/`, também o ritmo (v13): `prog` (fração das letras já faladas por quadro) e `pausa` (silêncio de 120 ms+ a 18 dB abaixo da mediana); `treinar.py --ritmo` usa o codificador de 6 entradas (`--sem-ritmo 0.2`); com `--so-pausa` (v15) só a pausa entra e o progresso fica em zero (`bancada_atuacao.py --curva v15`) e `--tons PASTA_PROSODIA` faz a curva relativa à referência do par. v18: `alongamentos(x, sr, n)` marca a vogal esticada (voz com tom e timbre parados 280 ms+) e `treinar.py --alonga PASTA` a põe no canal do progresso. v19: `treinar.py --emo PASTA` (vetor de atuação do ator, `dados/treinos/omnivoice/v19/emo_pca.py`; codificador de 19 entradas), `--emo-sem-rotulo`, `--sem-emo 0.2`. Só CPU (`.venv-medidas`), ~1 min |
| `sincronia.py` | Atraso EN×PT de um título DUAL pela música e pelos efeitos (não pelas vozes): envelope do filme inteiro, janelas de 60 s e GCC-PHAT na onda. Dá o atraso em ms, a deriva, os saltos e `aprovado`; `exigir` recusa atraso fora de 0,15 s. `python sincronia.py filme.mkv`. ~1 min por filme, só CPU |
| `preparar_en.py` | Curva do ator em inglês (entrada do v17 em diante), com trava por título (`sincronia.py`) e por fala (coincidência da voz do ator com a da dublagem: quarentena). Etapas `sincronia`, `recortar`, `separar` (GPU), `curvas`, `conferir`. Título novo, transcrito depois de 2026-12-15: `--tempo-do-arquivo` (a lib passou a contar o tempo do arquivo; os 17 antigos contam da 1ª amostra da faixa) |
| `treinar.py --ref-contraste` | v23: com `--grupos` e `--nivel`, a referência sai da metade das candidatas do grupo com o nível mais oposto ao do alvo (não adotado: ver `docs/treino.md`) |
| `treinar.py --calmas-ativacao JSON LIMITE VEZES` | v24: alvos com ativação (msp-dim, `dados/leitura-voz/dim_medir.py`, chave `título|índice`) até LIMITE entram VEZES a mais (não adotado: ver `docs/treino.md`) |
| `preparar_nivel.py` | v21: grupo de voz de cada fala (aglomeração ECAPA, semelhança 0,35), nível da fala do ator em dB acima do normal do grupo e curvas com o tom relativo ao grupo; grava `grupos/`, `nivel/` e `curvas/`. `treinar.py --nivel PASTA --grupos PASTA --curvas PASTA` treina com 21 entradas e sorteia a referência dentro do grupo (a mais parecida pela ECAPA já entregava o nível do alvo: correlação 0,40; sorteada, −0,04) |
| `alvos_volume.py` | v22: regrava os tokens dos alvos com o volume da fala em relação ao normal do personagem (a referência continua em RMS 0,1) e o nível PT de cada fala, que é a entrada do treino. `treinar.py --alvos PASTA --nivel nivel_pt --quarentena quarentena.json`. Roda depois do `preparar_nivel.py`, na imagem do dublador: 5,5 min para 17 títulos |
| `treinar_util.py` | Contas do treino sem torch (`relativa_referencia`: curva relativa ao tom e ao nível da referência do par), usadas pelo `treinar.py` e pelas bancadas |
| `auditoria_emocao.py` | Onde a emoção se perde no gerador (sorveteiro, falas com raiva/grito): referência neutra × emotiva da mesma voz, adaptador desligado, sem curva e CFG 3; mede subida de tom e de volume contra a referência e faixas, contra a profissional. Dublador com o v12 |
| `conjunto_atuacao.py` | Conjunto de teste de 11 tipos (neutra, raiva, grito, sussurro, tristeza, medo, ironia — vazio, sem medida —, normal→grito, pausas, palavra lenta, ênfase) escolhido pelas medidas nos títulos fora do treino; grava `conjunto.json` |
| `bancada_atuacao.py` | Gera o conjunto com a voz da dublagem (curva da profissional, `--curva v12` ou `v13`) e compara com a profissional tipo a tipo: subida de tom/volume contra a referência, maior pausa, palavra mais lenta e se a palavra de maior destaque é a mesma |
| `residuo.py` | Resíduo por fala (canal central menos voz separada, dB) em `falas/<título>.residuo.json`, só CPU; `treinar.py --residuo-max -10` deixa de fora as falas sujas (alvo e referência). Segundo argumento: outra pasta com `central/` e `voz/` (só leitura) |
| `../../../docker/dublador/lora.py` | O adaptador (sem `peft`): o treino salva `lora.safetensors` + `lora.json`; o servidor carrega e liga por pedido |

## Passo a passo

Rode com a GPU livre (nenhum outro serviço nem outra sessão usando). `DADOS` = `F:\Projeto\transcritor-lib\dados\treinos\omnivoice\base-v1-v4`.

```powershell
# 1. Faixa PT-BR de cada título (S01E01 fica de fora: é a mídia de teste da dublagem)
ffmpeg -i "dados\videos\Malcolm ... S01E02 ... DUAL 5.1.mkv" -map 0:a:0 -c copy DADOS\midias\malcolm_e02.pt.mka   # idem para os outros

# 2. Transcrição em português pela lib (grava DADOS\midias\<nome>.pt.mka.transcricao.json)
transcritor arquivo DADOS\midias\*.pt.mka --idioma pt --saida Portugues

# 3. Canal central de cada faixa
ffmpeg -i DADOS\midias\malcolm_e02.pt.mka -af "aresample=first_pts=0,pan=mono|c0=FC" -ar 44100 -c:a pcm_s16le DADOS\central\malcolm_e02.wav

# 4. Preparo (separação, recorte, medidas, tokens)
docker run --rm --gpus all -v transcritor-dublador-hf:/root/.cache/huggingface -v transcritor_separador-cache:/root/.cache/torch `
  -v DADOS:/dados -v ${PWD}\scripts\treino\emocao:/s --entrypoint python transcritor/dublador:omnivoice-0.2.4 /s/preparar.py /dados

# 5. Etiquetas (Ollama ligado com gemma3:12b; docker compose up -d ollama)
python scripts\treino\emocao\etiquetar.py DADOS

# 6. Treino (não pare o Ollama: só descarregue o gemma3:12b, que ocupa ~8 GB de VRAM)
Invoke-RestMethod http://localhost:11434/api/generate -Method Post -Body '{"model":"gemma3:12b","keep_alive":0}'
docker run --rm --gpus all --shm-size 4g -e PYTORCH_CUDA_ALLOC_CONF=expandable_segments:True `
  -v transcritor-dublador-hf:/root/.cache/huggingface -v DADOS:/dados `
  -v ${PWD}\scripts\treino\emocao:/s -v ${PWD}\docker\dublador:/app --entrypoint python transcritor/dublador:omnivoice-0.2.4 `
  /s/treinar.py /dados /dados/lora
```

2ª rodada (rótulo pelo áudio, ramo sem condição do CFG; adaptador v3):

```powershell
# 5b. Rótulo pelo áudio (CPU, ~28 min; o volume emocao-cache guarda o emotion2vec e o pip)
docker run --rm -v emocao-cache:/root/.cache -v DADOS:/dados -v ${PWD}\scripts\treino\emocao:/s `
  --entrypoint bash transcritor/separador:demucs-4.0.1 -c "pip install -q funasr && python /s/rotular_audio.py /dados"

# 6b. Treino (v3: 1.000 passos, 90 min, pico 3,30 GB; v4, com os recortes terminando em silêncio: 700 passos, 53 min)
docker run ... (como no passo 6) /s/treinar.py /dados /dados/lora-v3 --rotulos audio --por-classe 500 `
  --passos 1000 --lr 2e-4 --guardar 500 --sem-condicao 0.1

# 7. Bancada (GPU; ~15 min por variante, quase tudo no pYIN): falas.json = lista de {id, texto, voz, emocao}
docker run --rm --gpus all -v transcritor-dublador-hf:/root/.cache/huggingface -v DADOS:/dados `
  -v ${PWD}\scripts\treino\emocao:/s -v ${PWD}\docker\dublador:/app -v SAIDA:/saida --entrypoint python `
  transcritor/dublador:omnivoice-0.2.4 /s/bancada.py /saida/falas.json /saida base v3=/dados/lora-v3/passo-1000
```

O treino salva `DADOS\lora-v4\passo-N\` (a pasta de saída do `treinar.py`; `lora.safetensors`, `lora.json`). Para o dublador usar, copie a pasta para o volume
do serviço e aponte `DUBLADOR_LORA` para ela (ver `docker-compose.yml`):

```powershell
docker run --rm -v transcritor-dublador-hf:/hf -v DADOS\lora-v4\passo-350:/de alpine sh -c "mkdir -p /hf/emocao/v4 && cp /de/* /hf/emocao/v4/"
```
