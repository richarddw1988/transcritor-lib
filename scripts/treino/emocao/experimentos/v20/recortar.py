"""v20, passo 7, CPU: canal central PT a 44,1 kHz só das falas que entram (±1,5 s), emendadas por título em rec/<título>.wav + .json."""
import json,os,subprocess,sys,wave,numpy as np
from concurrent.futures import ThreadPoolExecutor
sys.stdout.reconfigure(encoding='utf-8'); R='F:/Projeto/transcritor-lib/dados/treinos/omnivoice/'; sys.path.insert(0,R+'v17'); import preparar_en as pe
src=json.load(open('titulos.json',encoding='utf-8'))['fontes']; N={t:set(v) for t,v in json.load(open('mistura.json')).items()}
for p in json.load(open('pares_sussurro.json')): N.setdefault(p['t'],set()).update((p['i'],p['iref']))
os.makedirs('rec',exist_ok=True); SR=44100
def um(t):
    if os.path.exists(f'rec/{t}.json'): return t,'já'
    F=json.load(open(R+f'v8/falas/{t}.json',encoding='utf-8')); B=[]
    for i in sorted(N[t],key=lambda i:F[i]['inicio']):
        a,z=max(0,F[i]['inicio']-1.5),F[i]['fim']+1.5
        if B and a<=B[-1][1]: B[-1][1]=max(z,B[-1][1]); B[-1][2].append(i)
        else: B.append([a,z,[i]])
    kp,_,_,cp=pe.faixas(src[t]); x=np.frombuffer(subprocess.run(['ffmpeg','-v','error','-i',src[t],'-map',f'0:a:{kp}','-af','pan=mono|c0='+('FC' if cp>=3 else '0.5*c0+0.5*c1'),'-ar',str(SR),'-f','s16le','-'],capture_output=True,check=True).stdout,np.int16)
    out=[];n=0;J=[]
    for a,z,ii in B:
        y=x[int(a*SR):int(z*SR)]; J.append(dict(a=int(a*SR)/SR,pos=n/SR,dur=len(y)/SR,falas=ii)); out+=[y,np.zeros(SR//2,np.int16)]; n+=len(y)+SR//2
    w=wave.open(f'rec/{t}.wav','wb'); w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes(np.concatenate(out).tobytes()); w.close(); json.dump(J,open(f'rec/{t}.json','w')); return t,len(N[t]),'falas',round(n/SR/60,1),'min'
with ThreadPoolExecutor(3) as p:
    for r in p.map(um,N): print(*r,flush=True)
