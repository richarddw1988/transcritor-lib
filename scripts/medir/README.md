# Réguas da dublagem (Fase 0)

Medidas por fala, personagem e cena da voz dublada contra a voz original e, nos títulos DUAL, contra a dublagem
profissional. Voz e fundo são medidos separados (a razão voz/fundo engana com a sala ligada).

1. `python scripts/medir/preparar.py --pasta P --midia ORIGINAL.mkv --faixa-original 1 --faixa-profissional 0 --dublada SAIDA.mkv --rotulo v28e`
   (com o contêiner `separador` ligado; ver a skill gpu-compartilhada)
2. `python scripts/medir/reguas.py --pasta P --dublagem SAIDA.mkv.dublagem.json --rotulo v28e --json P/reguas_v28e.json`

Réguas: banda por personagem (60 Hz a 8 kHz, além da média do filme), cauda 20/50/100/150 ms e RT60 (filme e cenas),
nível da voz por fala e do fundo fora das falas, começos secos por minuto e sincronia (início e fim da voz contra o
original). Conjuntos da linha de base (docs/modelos.md, "Linha de base da arquitetura de áudio"): Malcolm S01E01 (10 min,
validação) e os testes nunca vistos Welcome to Derry S00E01 (5:00–15:00) e Superman 2025 (20:00–30:00), fora do treino do estimador de acústica (o adaptador de emoção v4 treinou com os dois títulos inteiros: ver
[docs/treino.md](../../docs/treino.md), seção 3).
