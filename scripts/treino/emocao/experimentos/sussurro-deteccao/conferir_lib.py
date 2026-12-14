import json,subprocess,sys
sys.stdout.reconfigure(encoding='utf-8'); X=__import__('os').path.abspath('bin2/Transcritor.Tests.exe')
def roda(l): open('sep/l.tsv','w').write('\n'.join('\t'.join(map(str,q)) for q in l)); subprocess.run([X,'sep/l.tsv','sep/l.o'],check=True); return [q.rstrip('\n').split('\t')[1:] for q in open('sep/l.o')]
L=json.load(open('lista.json',encoding='utf-8')); r={int(k):v for k,v in json.load(open('sep/lista.json')).items()}; E=sorted({q['ep'] for q in L})
o=roda([(i,f'sep/{i}.s.pcm',8000,f'{a:.3f}',f"{a+L[i]['z']-L[i]['a']:.3f}",E.index(L[i]['ep']),f'sep/{i}.c.pcm') for i,a in r.items()]); y=[L[i]['tipo']=='suss' for i in r]
print('HIMYM, código da lib: acha %d/%d, marca %d/%d das outras'%(sum(q[3]=='1' for q,k in zip(o,y) if k),sum(y),sum(q[3]=='1' for q,k in zip(o,y) if not k),len(y)-sum(y)))
D='../derry8/'; F=json.load(open(D+'derry_10min.v8.pt.revisar.mkv.dublagem.json',encoding='utf-8-sig')); T=json.load(open(D+'derry_10min.mkv.transcricao.json',encoding='utf-8-sig')); T=T.get('frases') or T['Frases']; fal={i:f for f in F for i in f['frases']}
I=sorted(fal); V='../../../conjuntos/referencias/derry_10min/medir/voz_original.pcm'; n=[(T[i]['inicio'],T[i]['fim'],T[i]['texto'],fal[i]) for i in I]+[(369.95,370.55,'that could stop it.',F[[f['inicio'] for f in F].index(369.95)])]
o=roda([(k,V,16000,a,z,f['falante'],D+'medidas/ator.pcm') for k,(a,z,_,f) in enumerate(n)]); print('Derry: marca',sum(q[3]=='1' for q in o),'de',len(o))
for q,(a,z,t,f) in zip(o,n):
    w='whisper' in (f['emocao'] or '')
    if (q[3]=='1')!=w or q[3]=='1': print('=' if w==(q[3]=='1') else ('+' if q[3]=='1' else '-'),a,round(z-a,2),t[:45],q[:3])
