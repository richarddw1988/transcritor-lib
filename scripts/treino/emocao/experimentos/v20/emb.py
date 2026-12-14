import glob,os,numpy as np,torch,wave
torch.set_num_threads(5)
from speechbrain.inference.speaker import EncoderClassifier
E=EncoderClassifier.from_hparams(source='speechbrain/spkrec-ecapa-voxceleb',savedir='/root/.cache/huggingface/ecapa',run_opts={'device':'cpu'}); R={}
for p in('suss','cand','candA'):
    for a in glob.glob(f'/v20/{p}/*.wav'):
        w=wave.open(a); y=np.frombuffer(w.readframes(w.getnframes()),np.int16).astype(np.float32)/32768
        with torch.no_grad(): v=E.encode_batch(torch.from_numpy(y)[None]).squeeze().numpy()
        R[p+'/'+os.path.basename(a)[:-4]]=v/np.linalg.norm(v)
    print(p,flush=True)
np.savez('/v20/emb.npz',**R)
