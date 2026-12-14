import re,glob,os,json,subprocess,sys,collections
from concurrent.futures import ThreadPoolExecutor
sys.stdout.reconfigure(encoding='utf-8')
SDH='F:/Projeto/transcritor-lib/dados/treinos/deteccao/risada/sdh/'; V=r'E:\Videos\How I Met Your Mother (2005) Season 1-9 S01-S09 (1080p MIXED x265 HEVC 10bit AAC 5.1 Silence)'
arq={re.search(r'S(\d\d)E(\d\d)',f).group(0).lower():f for f in glob.glob(glob.escape(V)+'/**/*.mkv',recursive=True) if re.search(r'S(\d\d)E(\d\d)',f)}