"""Canal central (8 kHz, como a lib mede o ator) dos episódios de HIMYM com fala marcada como sussurro na legenda SDH, e a
lista de falas: 'suss' = (whispering) e parecidos; 'baixo' = (quietly), à parte; 'normal' = as outras falas dos mesmos episódios."""
import re,glob,os,json,subprocess,sys,collections
from concurrent.futures import ThreadPoolExecutor
sys.stdout.reconfigure(encoding='utf-8')
SDH='F:/Projeto/transcritor-lib/dados/treinos/deteccao/risada/sdh/'; V=r'E:\Videos\How I Met Your Mother (2005) Season 1-9 S01-S09 (1080p MIXED x265 HEVC 10bit AAC 5.1 Silence)'
arq={re.search(r'S(\d\d)E(\d\d)',f).group(0).lower():f for f in glob.glob(glob.escape(V)+'/**/*.mkv',recursive=True) if re.search(r'S(\d\d)E(\d\d)',f)}
T=lambda s:(lambda h,m,x:int(h)*3600+int(m)*60+float(x.replace(',','.')))(*s.split(':'))
SU=re.compile(r'[\[(][^\])]*(whisper|hushed)[^\])]*[\])]',re.I); BA=re.compile(r'[\[(]\s*(quietly|softly|sotto voce)\s*[\])]',re.I); TAG=re.compile(r'[\[(][^\])]*[\])]'); NOM=re.compile(r"^[A-Z][A-Z .'#0-9]+:|^[A-Z][a-z]+:$",re.M)
L=[]; ct=collections.Counter()
for f in sorted(glob.glob(SDH+'himym_s??e??*.srt')):
    e=re.search(r's\d\de\d\d',f).group(0); t=open(f,encoding='utf-8-sig',errors='replace').read().replace('\r','')
    if not (SU.search(t) or BA.search(t)) or e not in arq: continue
    C=[]
    for b in re.split(r'\n\s*\n',t):
        l=b.strip().split('\n'); k=next((i for i,x in enumerate(l) if '-->' in x),None)
        if k is None: continue
        a,z=[T(x.strip().split()[0]) for x in l[k].split('-->')]; C.append((a,z,re.sub(r'<[^>]+>','','\n'.join(l[k+1:]))))
    perto=set()
    for i,(a,z,x) in enumerate(C):
        tipo='suss' if SU.search(x) else 'baixo' if BA.search(x) else None
        if tipo: perto|=set(range(i-1,i+5))
        g=(SU if tipo=='suss' else BA).search(x) if tipo else None; dep=TAG.sub('',x[g.end():] if g else x); dep=re.sub(r'^\s*:','',dep); txt=re.sub(r'\s+',' ',NOM.sub('',dep)).strip(' :-'); n=len(re.findall(r"[A-Za-z']+",txt))
        multi=len(re.findall(r'^\s*-',x,re.M))>1 or '♪' in x or 'indistinct' in x.lower() or 'loudly' in x.lower() or 'voices' in x.lower() or 'echoing' in x.lower()
        antes=TAG.sub('',NOM.sub('',x[:g.start()])).strip(' :-\n') if g else ''
        if tipo: ct[tipo,'multi' if multi or antes else 'sem texto' if n<2 else 'ok']+=1
        if multi or antes or n<2 or z-a<.6 or z-a>7: continue
        if not tipo and (TAG.search(x) or '!' in x): continue
        L.append(dict(ep=e,i=i,a=a,z=z,tipo=tipo or 'normal',txt=txt,perto=False))
    for q in L:
        if q['ep']==e and q['tipo']=='normal' and q['i'] in perto: q['perto']=True
L=[q for q in L if not q['perto']]; eps=sorted({q['ep'] for q in L}); print(ct,len(eps),collections.Counter(q['tipo'] for q in L))
def ext(e):
    o=f'pcm/{e}.pcm'
    if not os.path.exists(o):
        j=json.loads(subprocess.run(['ffprobe','-v','error','-select_streams','a','-show_entries','stream=index,channels:stream_tags=language','-of','json',arq[e]],capture_output=True,text=True,encoding='utf-8').stdout)['streams']
        n=next((k for k,s in enumerate(j) if s.get('tags',{}).get('language','eng')=='eng'),0); c=j[n]['channels']
        subprocess.run(['ffmpeg','-v','error','-y','-i',arq[e],'-map',f'0:a:{n}']+(['-af','pan=mono|c0=FC'] if c>=6 else ['-ac','1'])+['-ar','8000','-f','s16le',o],check=True); return e,c
    return e,None
with ThreadPoolExecutor(4) as p: print(collections.Counter(c for _,c in p.map(ext,eps)))
json.dump(L,open('lista.json','w',encoding='utf-8'),ensure_ascii=False,indent=0)
open('lista.tsv','w',encoding='utf-8').write('\n'.join(f"{n}\tpcm/{q['ep']}.pcm\t{q['a']}\t{q['z']}" for n,q in enumerate(L)))
for q in [q for q in L if q['tipo']=='suss'][:100]: print(q['ep'],q['a'],q['txt'][:60])
