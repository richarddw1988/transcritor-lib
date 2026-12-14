"""v20, passo 3, CPU: para cada sussurro filtrado, as falas neutras e limpas do mesmo título a até 10 min (candidatas a referência)."""
import json,wave,os,numpy as np
R='F:/Projeto/transcritor-lib/dados/treinos/omnivoice/'; TI=json.load(open('titulos.json',encoding='utf-8')); L=json.load(open(R+'sussurro/contagem.json',encoding='utf-8'))['falas']
from collections import defaultdict
P=defaultdict(list); [P[q['t']].append(k) for k,q in enumerate(L)]
def grava(n,y): w=wave.open(n,'wb'); w.setnchannels(1); w.setsampwidth(2); w.setframerate(16000); w.writeframes(y.tobytes()); w.close()
S=[]; C=set()
for t in TI['sussurro']:
    F=json.load(open(R+f'v8/falas/{t}.json',encoding='utf-8')); Ro=json.load(open(R+f'v8/falas/{t}.rotulos.json',encoding='utf-8')); x=np.memmap(f'pcm/{t}.pcm',np.int16,'r')
    boa=[k for k in P[t] if (q:=L[k])['praat'][0]>=.5 and 2.5<=q['d']<=9 and (q['res'] or -99)<=-10 and Ro[q['i']]['entrega']=='normal' and Ro[q['i']]['emocao'] in('neutral',None)]
    for k in P[t]:
        if not L[k]['certo']: continue
        c=[j for j in boa if j!=k and abs(L[j]['a']-L[k]['a'])<=600]; S.append(dict(k=k,c=c)); C|=set(c)
    for k in {j for j in C if L[j]['t']==t}|{q['k'] for q in S if L[q['k']]['t']==t}:
        f=F[L[k]['i']]; assert f['texto']==L[k]['txt'],(t,k); grava(f"{'cand' if k in C else 'suss'}/{k}.wav",np.array(x[int(f['inicio']*16000):int(f['fim']*16000)]))
json.dump(S,open('candidatas.json','w')); print(len(S),'sussurros;',len(C),'candidatas; sem candidata',sum(not q['c'] for q in S),'; mediana por fala',np.median([len(q['c']) for q in S]))
