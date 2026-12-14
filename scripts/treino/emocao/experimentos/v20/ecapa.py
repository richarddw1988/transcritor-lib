"""v20, passo 2, só CPU (imagem do dublador sem --gpus): impressão ECAPA de cada fala no canal central a 16 kHz.
O resíduo (<= -10 dB) escolhe depois as falas em que o central é quase só a voz."""
import json,os,sys,numpy as np,torch
torch.set_num_threads(10)
from speechbrain.inference.speaker import EncoderClassifier
E=EncoderClassifier.from_hparams(source='speechbrain/spkrec-ecapa-voxceleb',savedir='/root/.cache/huggingface/ecapa',run_opts={'device':'cpu'})
for t in json.load(open('/v20/titulos.json',encoding='utf-8'))['fontes']:
    o=f'/v20/falas/{t}.ecapa.npy'
    if os.path.exists(o): continue
    x=np.memmap(f'/v20/pcm/{t}.pcm',np.int16,'r'); F=json.load(open(f'/v8/falas/{t}.json',encoding='utf-8')); V=np.zeros((len(F),192),np.float32)
    ordem=sorted(range(len(F)),key=lambda i:F[i]['fim']-F[i]['inicio'])
    with torch.no_grad():
        for k in range(0,len(ordem),16):
            ii=ordem[k:k+16]; ys=[np.array(x[int(F[i]['inicio']*16000):int(F[i]['fim']*16000)],np.float32)/32768 for i in ii]; ys=[y if len(y)>1600 else np.zeros(1600,np.float32) for y in ys]
            n=max(map(len,ys)); v=E.encode_batch(torch.from_numpy(np.stack([np.pad(y,(0,n-len(y))) for y in ys])),torch.tensor([len(y)/n for y in ys])).squeeze(1).numpy()
            V[ii]=v/(np.linalg.norm(v,axis=1,keepdims=True)+1e-9)
    np.save(o,V); print(t,len(F),flush=True)
print('fim')
