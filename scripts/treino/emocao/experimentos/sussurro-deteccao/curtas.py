"""Falas curtas: o gabarito SDH quase não tem falas abaixo de 0,8 s; mede pedaços de 0,3/0,5/0,7 s no trecho mais alto (voz separada) das mesmas falas."""
import json,subprocess,os,numpy as np,sys
sys.stdout.reconfigure(encoding='utf-8')
L=json.load(open('lista.json',encoding='utf-8')); r={int(k):v for k,v in json.load(open('sep/lista.json')).items()}; X=os.path.abspath('bin/Transcritor.Tests.exe'); y=np.array([L[i]['tipo']=='suss' for i in r])
for d in(.3,.5,.7):
    J={}
    for i,o in r.items():
        x=np.fromfile(f'sep/{i}.s.pcm',np.int16)/32768; a=int(o*8000); z=min(len(x),a+int((L[i]['z']-L[i]['a'])*8000)); e=np.cumsum(np.r_[0,x[a:z]**2]); n=int(d*8000); J[i]=(a+(int(np.argmax(e[n:]-e[:-n])) if len(e)>n else 0))/8000
    for v,nome in(('c','central'),('s','separada')):
        open('sep/t.tsv','w').write('\n'.join(f'{i}\tsep/{i}.{v}.pcm\t{j:.3f}\t{j+d:.3f}\t0' for i,j in J.items())); subprocess.run([X,'medir','sep/t.tsv','sep/t.o'],check=True)
        f=np.array([float(l.split('\t')[1]) for l in open('sep/t.o')]); nulo=np.isnan(f); 
        print(d,nome,'nulos suss/normal %d/%d'%((nulo&y).sum(),(nulo&~y).sum()),' '.join('<%.2f: %d/%d falsos %.1f%%'%(l,(f[y]<l).sum(),y.sum(),100*(f[~y]<l).mean()) for l in(.05,.07,.1,.15,.2)))
