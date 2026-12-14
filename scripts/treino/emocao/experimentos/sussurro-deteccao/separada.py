"""Detecção do sussurro no canal central x na voz separada (Demucs da lib, em CPU), nas mesmas falas com gabarito SDH de HIMYM.
passo 1 (Windows): recorta. passo 2 (docker, sem GPU): separar_cpu.py. passo 3 (Windows): medir."""
import json,subprocess,sys,os,re,glob,random,numpy as np
from concurrent.futures import ThreadPoolExecutor
sys.stdout.reconfigure(encoding='utf-8'); M=1.5; POR=8
L=json.load(open('lista.json',encoding='utf-8')); rd=random.Random(1); V=r'E:\Videos\How I Met Your Mother (2005) Season 1-9 S01-S09 (1080p MIXED x265 HEVC 10bit AAC 5.1 Silence)'
arq={re.search(r'S(\d\d)E(\d\d)',f).group(0).lower():f for f in glob.glob(glob.escape(V)+'/**/*.mkv',recursive=True) if re.search(r'S(\d\d)E(\d\d)',f)}
esc=[]
for e in sorted({q['ep'] for q in L}):
    I=[i for i,q in enumerate(L) if q['ep']==e]; esc+=[i for i in I if L[i]['tipo']=='suss']; n=[i for i in I if L[i]['tipo']=='normal']; esc+=rd.sample(n,min(POR,len(n)))
def corta(i):
    q=L[i]; a=max(0,q['a']-M); d=q['z']+M-a
    j=json.loads(subprocess.run(['ffprobe','-v','error','-select_streams','a','-show_entries','stream=index,channels:stream_tags=language','-of','json',arq[q['ep']]],capture_output=True,text=True,encoding='utf-8').stdout)['streams']; n=next((k for k,s in enumerate(j) if s.get('tags',{}).get('language','eng')=='eng'),0); c=j[n]['channels']
    subprocess.run(['ffmpeg','-v','error','-y','-ss',str(a),'-i',arq[q['ep']],'-t',str(d),'-map',f'0:a:{n}','-ac','2','-ar','44100',f'sep/{i}.wav','-map',f'0:a:{n}']+(['-af','pan=mono|c0=FC'] if c>=6 else ['-ac','1'])+['-ar','8000','-f','s16le',f'sep/{i}.c.pcm'],check=True); return i,q['a']-a
if sys.argv[1]=='cortar':
    with ThreadPoolExecutor(6) as p: r=dict(p.map(corta,esc))
    json.dump(r,open('sep/lista.json','w')); print(len(r),sum(L[i]['tipo']=='suss' for i in r),'min %.1f'%(sum(L[i]['z']-L[i]['a']+2*M for i in r)/60))
else:
    r={int(k):v for k,v in json.load(open('sep/lista.json')).items() if os.path.exists(f'sep/{k}.s.pcm')}; X=os.path.abspath('bin/Transcritor.Tests.exe'); E=sorted({q['ep'] for q in L}); y=np.array([L[i]['tipo']=='suss' for i in r]); R={}
    # base normal igual para as duas: só as falas comuns sorteadas e as sussurradas do episódio
    for v in('c','s'):
        open(f'sep/{v}.tsv','w').write('\n'.join(f"{i}\tsep/{i}.{v}.pcm\t{o:.3f}\t{o+L[i]['z']-L[i]['a']:.3f}\t{E.index(L[i]['ep'])}" for i,o in r.items())); subprocess.run([X,'medir',f'sep/{v}.tsv',f'sep/{v}.o'],check=True); R[v]=np.array([[float(z) for z in l.split('\t')[1:]] for l in open(f'sep/{v}.o')])
    for v,n in(('c','central'),('s','separada')):
        f,a,m=R[v].T; m=m>0; print(n,'regra da lib: acha %d/%d, falsos %d/%d (%.1f%%)'%(m[y].sum(),y.sum(),m[~y].sum(),(~y).sum(),100*m[~y].mean()),'| tom mediano suss %.2f normal %.2f'%(np.nanmedian(f[y]),np.nanmedian(f[~y])))
        f=np.nan_to_num(f,nan=1);a=np.nan_to_num(a)
        for K in(20,30,40): 
            sc=np.maximum(a/K,.05)-f; t=np.sort(sc[~y])[::-1]; print('   ar/%d'%K,' '.join('com %.1f%% de falsos acha %d'%(100*p,(sc[y]>t[int(p*len(t))]).sum()) for p in(.01,.02,.037,.05,.08)))
    u=R['c'][:,2]>0;w=R['s'][:,2]>0
    for n,m in(('as duas',u&w),('uma ou outra',u|w)): print(n,'acha %d falsos %d (%.1f%%)'%(m[y].sum(),m[~y].sum(),100*m[~y].mean()))
    print('só separada acha:',[L[i]['txt'][:30] for i,q,z,s in zip(r,y,u,w) if q and s and not z],'\nsó central acha:',[L[i]['txt'][:30] for i,q,z,s in zip(r,y,u,w) if q and z and not s])
