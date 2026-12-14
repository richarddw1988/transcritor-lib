"""Separa em CPU, um episódio por vez (recortes emendados, cada um com 1,5 s de folga), com o código do separador da lib."""
import sys,json,os,time,torch,soundfile,io,numpy as np,torchaudio.functional as F
sys.path.insert(0,'/app'); import servidor as S
p,n_=int(sys.argv[1]),int(sys.argv[2]); torch.set_num_threads(16//n_); assert not torch.cuda.is_available()
G=list(json.load(open('/o/sep/grupos.json')).items())[p::n_]; t=time.time()
for n,(e,ks) in enumerate(G):
    if all(os.path.exists(f'/o/sep/{k}.s.pcm') for k in ks): continue
    xs=[soundfile.read(f'/o/sep/{k}.wav',dtype='int16',always_2d=True)[0] for k in ks]; b=io.BytesIO(); soundfile.write(b,np.concatenate(xs),44100,format='WAV',subtype='PCM_16')
    y,sr=soundfile.read(io.BytesIO(S.separar(b.getvalue())),dtype='float32'); y=F.resample(torch.from_numpy(y),sr,8000).clamp(-1,1); a=0
    for k,x in zip(ks,xs): z=a+len(x); (y[round(a/44100*8000):round(z/44100*8000)]*32767).short().numpy().tofile(f'/o/sep/{k}.s.pcm'); a=z
    print(n+1,len(G),round(time.time()-t),flush=True)
print('FIM',flush=True)
