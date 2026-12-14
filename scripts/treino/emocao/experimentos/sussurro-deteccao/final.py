"""Conferência pelo código da lib (EmocaoFalas.Sussurra): HIMYM (calibração), Derry e Superman (fora dela)."""
import json,subprocess,sys,numpy as np,os
sys.stdout.reconfigure(encoding='utf-8'); X=os.path.abspath('bin/Transcritor.Tests.exe'); D='F:/Projeto/transcritor-lib/dados/'
def roda(n,l):
    open(n+'.tsv','w').write('\n'.join('\t'.join(map(str,q)) for q in l)); subprocess.run([X,'medir',n+'.tsv',n+'.fim.tsv'],check=True); return np.array([[float(v) for v in q.split('\t')[1:]] for q in open(n+'.fim.tsv')])
L=json.load(open('lista.json',encoding='utf-8')); ep=sorted({q['ep'] for q in L}); r=roda('himym',[(i,f"pcm/{q['ep']}.pcm",q['a'],q['z'],ep.index(q['ep'])) for i,q in enumerate(L)]); t=np.array([q['tipo'] for q in L])
for k in('suss','baixo','normal'): q=(t==k)&~np.isnan(r[:,0]); print('HIMYM',k,'antes %d depois %d de %d (%.1f%% -> %.1f%%)'%((r[q,0]<.2).sum(),r[q,2].sum(),q.sum(),100*(r[q,0]<.2).mean(),100*r[q,2].mean()))
S=json.load(open('../derry5/emocao/sussurro.json')); pr={(s['t'],round(s['i'],2)):s for s in S}
for n,p in(('derry',D+'testes/autocorrecao/derry5/derry_10min.v5.pt.revisar.mkv.dublagem.json'),('superman',D+'conjuntos/referencias/superman_10min/atual/superman_10min.atual.pt.revisar.mkv.dublagem.json')):
    F=json.load(open(p,encoding='utf-8-sig')); r=roda(n+'F',[(i,f'pcm/{n}.pcm',f['inicio'],f['fim'],f['falante'] or 0) for i,f in enumerate(F)]); a=r[:,0]<.2; b=r[:,2]>0; print(n,len(F),'antes',a.sum(),'depois',b.sum(),'nas duas',(a&b).sum())
    P=[pr.get((n,round(f['inicio'],2))) for f in F]
    for nome,g in(('antes',a),('depois',b)): q=[x for x,y in zip(P,g) if y and x]; print('  ',nome,'com a profissional também sussurrando (<0,3 no Praat): %d de %d; ator <0,3 no Praat: %d'%(sum(x['profissional']<.3 for x in q),len(q),sum(x['original']<.3 for x in q)))
    for i in np.where(a!=b)[0]: print('   ','ENTRA' if b[i] else 'SAI  ',F[i]['inicio'],'tom %.2f ar %+.1f'%tuple(r[i,:2]),F[i]['original'][:45],'| prof %s'%(round(P[i]['profissional'],2) if P[i] else None))
    if n=='derry':
        for i in(10,54,57,65,85,86,89): print('   escuta',F[i]['inicio'],'tom %.2f ar %+.1f'%tuple(r[i,:2]),'MARCA' if b[i] else 'não marca',F[i]['original'][:30])
