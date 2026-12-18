"""Conta em quantos títulos cada regra de texto da dublagem pega alguma fala, fora do Derry e do Superman.

Da raiz do projeto: python -X utf8 .claude/skills/avaliar-dublagem/scripts/medir_regras.py [pasta com as legendas em português]
Lê as regras do próprio RevisaoTraducao.cs. Inglês: dados/treinos/deteccao/risada/sdh. Português: legendas tiradas dos vídeos
(ffmpeg -i video.mkv -map 0:N saida.srt). Regra com zero fora dos dois títulos foi feita para uma fala só: não deve entrar.
"""
import sys
import re,glob,os,collections
I=re.I
src=open('src/Transcritor.Dublagem/RevisaoTraducao.cs',encoding='utf-8').read()
R={}
for m in re.finditer(r'\[GeneratedRegex\(\s*@"(.*?)",\s*(RegexOptions[^\]]*)\)\]\s*(?:private|internal) static partial Regex (\w+)\(',src,re.S):
    R[m[3]]=(m[1].replace('""','"'),'IgnoreCase' in m[2])
def comp(p,i):
    p=p.replace(r'\p{L}','[^\\W\\d_]').replace(r'\p{Ll}','[a-zà-ú]').replace(r'\p{Lu}','[A-ZÀ-Ú]')
    p=p.replace(r'(?<!\b[oa]s? )',r'(?<!\bo )(?<!\ba )(?<!\bos )(?<!\bas )')  # o re do Python só olha para trás com tamanho fixo
    p=re.sub(r'\(\?<(?![=!])','(?P<',p); p=re.sub(r'\[\^[^\]]*\\p[^\]]*\]','.',p)
    return re.compile(p,re.I if i else 0)
def falas(f):
    t=open(f,encoding='utf-8-sig',errors='replace').read().replace('\r','')
    for b in re.split(r'\n\s*\n',t):
        l=[x for x in b.split('\n') if x.strip() and '-->' not in x and not x.strip().isdigit()]
        s=re.sub(r'<[^>]+>|\[[^\]]*\]|\{[^}]*\}','',' '.join(l)).strip(' -')
        for x in re.split(r'(?<=[.!?…]) -?\s*',s):
            if x.strip(): yield x.strip()
EN=collections.defaultdict(list);PT=collections.defaultdict(list)
for f in glob.glob('dados/treinos/deteccao/risada/sdh/*.srt'):
    n=re.sub(r'_(s\d|e\d).*|\.srt|_TESTE','',os.path.basename(f))
    if n!='derry': EN[n]+=falas(f)
for f in glob.glob((sys.argv[1] if len(sys.argv)>1 else 'dados/testes/sentido/legendas_prova')+'/*.srt'): PT[re.sub(r'\d$','',os.path.basename(f)[:-4])]+=falas(f)
print({k:len(v) for k,v in EN.items()},{k:len(v) for k,v in PT.items()})
ING='Floresta IssoEMeu VaComNome VoceMesmo VouEmbora GerundioSolto RespostaComDo'.split()
POR='FuturoDeLegenda Futuro Murmurio GerundioPronome SoFazendo OndeEsta Enclise PronomeAntes Imperativo'.split()
for nomes,C in((ING,EN),(POR,PT)):
    for n in nomes:
        if n not in R: print('??',n); continue
        r=comp(*R[n]); h={k:[x for x in v if r.search(x)] for k,v in C.items()}; h={k:v for k,v in h.items() if v}
        ex=[x for v in h.values() for x in v[:2]][:6]
        print(f"{n:18} {sum(map(len,h.values())):5} em {len(h)} títulos |",' / '.join(x[:60] for x in ex))
