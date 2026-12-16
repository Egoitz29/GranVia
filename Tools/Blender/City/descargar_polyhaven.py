import json,urllib.request,os,sys
from concurrent.futures import ThreadPoolExecutor
out=sys.argv[1]
H={'User-Agent':'Mozilla/5.0 asset-fetch'}
def get(u): return urllib.request.urlopen(urllib.request.Request(u,headers=H),timeout=120).read()
jobs=[]
models=['street_lamp_01','modular_street_seating','outdoor_table_chair_set_01','planter_box_01','jacaranda_tree','horse_statue_01','gothic_statue','metal_trash_can','utility_box_02','covered_car','water_manhole_cover','CoffeeCart_01','potted_plant_04']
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
