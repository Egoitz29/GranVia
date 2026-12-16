import json,urllib.request,os,sys
from concurrent.futures import ThreadPoolExecutor
out=sys.argv[1]
H={'User-Agent':'Mozilla/5.0 asset-fetch'}
def get(u): return urllib.request.urlopen(urllib.request.Request(u,headers=H),timeout=120).read()
jobs=[]
models=['horse_statue_01','gothic_statue','jacaranda_tree']  # El mobiliario pequeño ya no se descarga: es propio (props.py).
tex=['concrete_pavement','granite_tile','clean_asphalt','marble_01','plastered_wall_04','grey_roof_tiles_02','floor_pavement','rectangular_paving']
for m in models:
    f=json.loads(get('https://api.polyhaven.com/files/'+m))
    g=f['gltf']['1k']['gltf']
    jobs.append((g['url'],f'{out}/{m}/{m}.gltf'))
    for k,v in g['include'].items(): jobs.append((v['url'],f'{out}/{m}/{k}'))
for t in tex:
    f=json.loads(get('https://api.polyhaven.com/files/'+t))
    res='2k' if t in('concrete_pavement','clean_asphalt','marble_01','plastered_wall_04') else '1k'
    for key in ('Diffuse','nor_gl','arm','Displacement'):
        if key in f: jobs.append((f[key][res]['jpg']['url'],f'{out}/tex/{t}_{key}.jpg'))
def run(j):
    u,p=j; os.makedirs(os.path.dirname(p),exist_ok=True)
    b=get(u); open(p,'wb').write(b); return len(b)
with ThreadPoolExecutor(12) as ex: print(len(jobs),sum(ex.map(run,jobs))/1e6,'MB')
