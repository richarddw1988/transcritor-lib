#!/bin/bash
# Entrada do contêiner treino-gemma3: treina a versão VERSAO (retomando do estado salvo, se houver) e copia os pontos, a
# avaliação e os logs para dados/treinos/gemma3/<VERSAO>. `docker stop` ou o arquivo PAUSAR salvam o estado e param;
# `docker start treino-gemma3` continua do mesmo passo.
set -u
V=${VERSAO:?defina VERSAO, por exemplo v3}
T=/treinos/$V; S=/saida/$V
export ARQUIVO_PAUSAR=$S/PAUSAR
mkdir -p "$T" "$S"
if grep -q "fim treinar" "$T/logs/treinar.log" 2>/dev/null; then echo "O treino $V já terminou: use outra VERSAO."; exit 0; fi
if [ -f "$ARQUIVO_PAUSAR" ]; then echo "Há um arquivo PAUSAR em dados/treinos/gemma3/$V: apague-o para treinar."; exit 0; fi
if [ ! -f "$GEMMA3_PESOS-nf4/config.json" ]; then echo "Faltam os pesos no volume (ver README, 'No Docker')."; exit 1; fi
python -X utf8 -u /repo/scripts/treino/gemma3/treinar_intencao.py "$T" --retomar ${OPCOES:-} & p=$!
trap 'echo "parando: termina o passo e salva"; kill -TERM $p' TERM INT
wait $p; c=$?
while kill -0 $p 2>/dev/null; do wait $p; c=$?; done
cp -r "$T/logs" "$S/"; [ -f "$T/avaliacao.json" ] && cp "$T/avaliacao.json" "$S/"; [ -d "$T/pontos" ] && cp -r "$T/pontos" "$S/"
echo "saída $c; copiado para dados/treinos/gemma3/$V"
[ $c -eq 3 ] && exit 0  # pausa pedida
exit $c
