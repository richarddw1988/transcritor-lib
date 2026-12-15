"""Mede a prova do sussurro: por versão, aprovadas no juiz, vibração, agudo, semelhança com a voz normal do personagem (ECAPA)."""
import sys,glob,os,json,numpy as np
sys.stdout.reconfigure(encoding='utf-8'); R='F:/Projeto/transcritor-lib/'; sys.path[:0]=[R+'dados/testes/autocorrecao/humano',R+'dados/testes/autocorrecao/teste-ouvido',R+'.claude/skills/transferir-prosodia/scripts']
sys.path.insert(0,R+'dados/testes/autocorrecao/humano'); from medir import um,juiz
r=json.load(open('prova/suss_v17.json',encoding='utf-8')); vec=lambda p:np.array(juiz.impressao(*juiz.ler_wav(p))['vetor']); N={k:vec(v['arquivo']) for k,v in r['referencias'].items()}; X=[]
V=[v for v in('v17','v20_500','v20_1000','v20_1500') if os.path.exists(f'prova/suss.{v}.ok')]
for v in V:
    for p in sorted(glob.glob(f'prova/sussurro/{v}/aprovadas/*.wav')):
        t=os.path.basename(p).split('_s')[0]; X.append(dict(v=v,t=t,p=p,sim=float(vec(p)@N[r['falas'][t]['ref']]),**um(*juiz.ler_wav(p))))
json.dump(X,open('prova/medidas_sussurro.json','w'),default=float)
comuns=set.intersection(*[{x['t'] for x in X if x['v']==v} for v in V]); print('falas com aprovada em todas:',len(comuns))
for v in V:
    q=[x for x in X if x['v']==v]; n=len(q); q=[x for x in q if x['t'] in comuns]; ts=sorted(comuns)
    md=lambda k:np.median([np.median([x[k] for x in q if x['t']==t]) for t in ts]); me=[min((x for x in q if x['t']==t),key=lambda x:x['praat']) for t in ts]
    print(f"{v:9} aprovadas {n}/{len(r['falas'])*r['sementes']} | todas: vibra %.2f cpps %.1f agudo %.1f grave %.1f sim %.2f | a que menos vibra: vibra %.2f cpps %.1f sim %.2f"%(*[md(k) for k in('praat','cpps','agudo','grave','sim')],*[np.median([x[k] for x in me]) for k in('praat','cpps','sim')]))
