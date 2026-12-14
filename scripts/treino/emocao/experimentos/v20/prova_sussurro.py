"""v20, prova 1: roteiro das falas que o ator sussurra no Derry (nenhuma entrou no treino novo; o v17, ponto de partida, viu o
episódio), com a referência sussurrada da lib (n2) e a janela folgada, igual para todas as versões."""
import json
T='F:/Projeto/transcritor-lib/dados/testes/autocorrecao/'; O='F:/Projeto/transcritor-lib/dados/treinos/omnivoice/v20/prova/'
a=json.load(open(T+'humano/roteiro2.json',encoding='utf-8')); b=json.load(open(T+'derry6/roteiro.json',encoding='utf-8')); n2=dict(b['bracos']['n2']['refs'])
F=dict(a['falas'])
for k,d in (('03',1.5),('08',1.6),('09',1.4),('11',1.1)):
    f=dict(b['falas'][k]); f['janela']=[f['janela'][0],round(f['janela'][0]+max(d,f['janela'][1]-f['janela'][0]),3)]; f['en']=[f['en'][0]-.2,f['en'][1]+.2]; F[k]=f
r={k:a[k] for k in('modelo','guardar_aprovadas','ator')}; r.update(sementes=6,referencias={k:b['referencias'][k] for k in n2},falas=F,saida=O+'sussurro')
for v in('v17','v20_500','v20_1000','v20_1500'): json.dump({**r,'bracos':{v:dict(refs=n2)}},open(f'{O}suss_{v}.json','w',encoding='utf-8'),ensure_ascii=False,indent=1)
g=json.load(open('F:/Projeto/transcritor-lib/dados/testes/regua/conjunto_grande/roteiro_v17_1500.json',encoding='utf-8'))
for v in('v17','v20_500','v20_1000','v20_1500'): json.dump({**g,'saida':O+'grande','bracos':{v:g['bracos']['v17_1500']}},open(f'{O}grande_{v}.json','w',encoding='utf-8'),ensure_ascii=False,indent=1)
print(len(F),'sussurros',len(g['falas']),'falas do resto',g['sementes'])
