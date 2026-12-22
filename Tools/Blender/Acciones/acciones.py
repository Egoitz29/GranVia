import os,sys,math,random
CAM='C:/GranVia/Tools/Blender/Cameos/'; sys.path[:0]=[CAM,CAM+'../PeatonVario']
__file__=CAM+'cien.py'
ns={'__file__':__file__,'__name__':'cien'}
exec(open(__file__,encoding='utf8').read().split("\nrig = base.load('Peaton')")[0],ns)
import bpy
from mathutils import Matrix,Quaternion,Vector as V
import gestos as G
from gestos import SPINE,NECK
import peaton_vario as vario
BASE,CLAVES,COL,Builder=ns['BASE'],ns['CLAVES'],ns['COLUMNAS'],ns['Builder']
cast={n:(p,c) for n,p,c in ns['CAMEOS']}; cast.update({n:(p,c) for n,p,c,_ in ns['LISTA']})
p=G.Puppet(); rig=p.rig; scene=bpy.context.scene
act=bpy.data.actions; walk=max(act,key=lambda a:len(a.name)*0+a.frame_range[1]) if len(act)==1 else act[0]
rig.animation_data.action=walk
try: rig.animation_data.action_slot=walk.slots[0]
except Exception as e: print(e)
f0,f1=walk.frame_range; pasos=[]
for i in range(20):
    f=f0+(f1-f0)*i/20; scene.frame_set(int(f),subframe=f%1); pasos.append({b.name:b.matrix_basis.copy() for b in rig.pose.bones})
rig.animation_data.action=None
def anda(k):
    for b in rig.pose.bones: b.matrix_basis=pasos[int(k*20)%20][b.name]
    p.update()
X=lambda s:1 if s=='Left' else -1
def at(name,x=0,y=0,z=0): return p.head(name)+V((x,y,z))
def mano(s,t,e=(.5,.3,-1)): p.reach(s,V(t),V((X(s)*e[0],e[1],e[2])))
def dedos(s,d): p.aim(s+'Hand',V(d).normalized())
def abre(*ss):
    for s in ss:
        d=p.direction(s+'Hand')
        for b in [b.name.split(':')[1] for b in rig.pose.bones if s+'Hand' in b.name and b.name[-1].isdigit() and 'Thumb' not in b.name]: p.aim(b,d)
def palma(s): return p.head(s+'Hand')+p.direction(s+'Hand')*.085
def pierna(s,ank,rod=(.1,-1,.1),pie=None):
    h=p.head(s+'UpLeg'); a=(p.head(s+'Leg')-h).length; b=(p.head(s+'Foot')-p.head(s+'Leg')).length
    l=V(ank)-h; d=min(l.length,(a+b)*.998); l.normalize(); al=(a*a-b*b+d*d)/(2*d); hh=math.sqrt(max(a*a-al*al,0))
    q=V((X(s)*rod[0],rod[1],rod[2])); q=(q-l*q.dot(l)).normalized(); k=h+l*al+q*hh
    p.aim(s+'UpLeg',(k-h).normalized()); p.aim(s+'Leg',(h+l*d-k).normalized())
    r=rig.data.bones['mixamorig:'+s+'Foot']; p.aim(s+'Foot',V(pie).normalized() if pie else (r.tail_local-r.head_local).normalized())
mats={}
def color(h):
    if h not in mats:
        m=bpy.data.materials.new(h); m.use_nodes=True; s=next(n for n in m.node_tree.nodes if n.type=='BSDF_PRINCIPLED')
        s.inputs['Base Color'].default_value=[(int(h[i:i+2],16)/255)**2.2 for i in (0,2,4)]+[1]; s.inputs['Roughness'].default_value=.9; mats[h]=m
    return mats[h]
props=[]
def obj(verts,faces,h,M=Matrix()):
    m=bpy.data.meshes.new('o'); m.from_pydata(verts,[],faces); m.materials.append(color(h)); o=bpy.data.objects.new('o',m); o.matrix_world=M; props.append(o); scene.collection.objects.link(o)
def marco(o,z,y=(0,-1,0)):
    z=V(z).normalized(); y=V(y); y=(y-z*y.dot(z)); y=y.normalized() if y.length>1e-3 else z.orthogonal().normalized(); x=y.cross(z)
    return Matrix.Translation(o)@Matrix((x,y,z)).transposed().to_4x4()
def caja(o,s,h,z=(0,0,1),y=(0,-1,0)):
    a,b,c=[k/2 for k in s]; v=[(i*a,j*b,k*c) for k in(-1,1) for i,j in((-1,-1),(1,-1),(1,1),(-1,1))]
    obj(v,[(3,2,1,0),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)],h,marco(o,z,y))
def tubo(a,b,r,h,r2=None,n=7):
    a,b=V(a),V(b); r2=r if r2 is None else r2; L=(b-a).length
    v=[(q*math.cos(6.2832*i/n),q*math.sin(6.2832*i/n),z) for z,q in((0,r),(L,r2)) for i in range(n)]
    obj(v,[tuple(range(n))[::-1],tuple(range(n,2*n))]+[(i,(i+1)%n,n+(i+1)%n,n+i) for i in range(n)],h,marco(a,b-a))
def bola(c,r,h):
    m=bpy.data.meshes.new('b'); import bmesh; bm=bmesh.new(); bmesh.ops.create_icosphere(bm,subdivisions=1,radius=r); bm.to_mesh(m); m.materials.append(color(h)); o=bpy.data.objects.new('b',m); o.location=c; props.append(o); scene.collection.objects.link(o)
def movil(s,d=(0,.55,.85),n=(0,1,-.4)): caja(palma(s)+V((0,-.02,.05)),(.085,.016,.165),'17151C',d,n)
def cara(x=0,y=-.2,z=.08): return p.head('Head')+V((x,y,z))
def pecho(x=0,y=-.32,z=0): return p.head('Spine2')+V((x,y,z))
sys.path.insert(0,os.environ['SAL']); sys.dont_write_bytecode=True
import objetos as O
from objetos import Tr,Ro
def pon(m,M=Matrix()):
    me=bpy.data.meshes.new('p'); me.from_pydata(m.v,[],m.f); ks=sorted(set(m.c)); [me.materials.append(color(h)) for h in ks]
    for q,c in zip(me.polygons,m.c): q.material_index=ks.index(c)
    o=bpy.data.objects.new('p',me); o.matrix_world=M; props.append(o); scene.collection.objects.link(o)
def ejes(o,x,y):
    x=V(x).normalized(); y=V(y); y=(y-x*y.dot(x)).normalized(); return Matrix.Translation(o)@Matrix((x,y,x.cross(y))).transposed().to_4x4()
# ------------------------------------------------ acciones
def a_movil(k):
    anda(k); p.spread(NECK,pitch=30); mano('Right',pecho(-.05,-.30,.02),(.5,.1,-1)); dedos('Right',(.25,-.5,.8)); pon(O.movil(0),marco(palma('Right')+V((.02,.0,.05)),(0,-.62,.78),(0,-.78,-.62)))
def a_llama(k):
    anda(k); p.spread(NECK,roll=-7); h=cara(-.17,-.05,.03); mano('Right',h+V((-.03,-.03,-.09)),(1,-.35,-.8)); dedos('Right',(.2,.15,1)); pon(O.movil(5),marco(h+V((-.015,-.02,.03)),(0,.18,1),(-1,0,0))); mano('Left',pecho(.30,-.28,-.02)); dedos('Left',(.5,-.6,.5))
def a_cafe(k):
    anda(k); mano('Right',pecho(-.18,-.28,-.10),(.5,.3,-1)); dedos('Right',(.3,-1,.1)); c=palma('Right')+V((.03,-.03,0)); pon(O.cafe(0),Matrix.Translation(c))
def bolsa(s,h,h2):
    c=palma(s); caja(c+V((0,0,-.27)),(.13,.28,.32),h); caja(c+V((0,0,-.27)),(.136,.12,.10),h2)
    for y in(-.06,.06): tubo(c+V((0,y,-.12)),c+V((0,y*.3,.01)),.007,h2)
def a_compras(k):
    anda(k)
    for s,h,i in(('Left','D8455A','F6F3EC'),('Right','F2C14E','2E6FB0')): mano(s,at(s+'Arm',X(s)*.15,-.10 if s=='Left' else .02,-.50),(.8,.4,-.4)); dedos(s,(0,0,-1)); pon(O.bolsa(0 if s=='Left' else 3),Matrix.Translation(palma(s))@Ro(68*X(s),'Z'))
def a_corre(k):
    p.move_hips(p.hips+V((0,0,-.05))); p.spread(SPINE,pitch=13); p.spread(NECK,pitch=-8); h=p.head('Hips')
    pierna('Left',V((h.x+.10,h.y-.34,p.ankle+.03)),pie=(0,-1,.05)); pierna('Right',h+V((-.10,.62,-.52)),pie=(0,-.25,-1))
    mano('Right',pecho(-.10,-.34,.06),(.5,.8,-1)); mano('Left',at('LeftArm',.10,.10,-.34),(.4,1,.1))
def a_perro(k):
    raza,col,k=k if isinstance(k,tuple) else ('Labrador','3E5E96',k); anda(k); mano('Right',pecho(-.26,-.36,-.26)); dedos('Right',(0,-1,-.2)); a=palma('Right'); m=O.perro(raza,col,.2); D=Tr(a.x-.20,a.y-.52,0)@Ro(8,'Z'); pon(m,D); e=D@m.correa; q=O.Malla(); q.tubo([a+V((0,.03,.03)),a,a.lerp(e,.35)+V((0,0,-.10)),a.lerp(e,.7)+V((0,0,-.09)),e],.011,col,n=5); q.torno([(.020,-.03),(.030,-.02),(.030,.02),(.020,.03)],'171112',Matrix.Translation(a),n=7); pon(q)
# de pie
def a_selfie(k):
    p.spread(SPINE,roll=5,pitch=-4); p.spread(NECK,yaw=-14,pitch=-8,roll=8); mano('Right',at('RightArm',-.20,-.50,.27),(1,.2,-1)); dedos('Right',(-.1,-.3,1)); pon(O.movil(3),marco(palma('Right')+V((0,.0,.08)),(0,.1,1),(-.35,-1,.15))); mano('Left',cara(.27,-.16,-.02),(1,.2,-1)); dedos('Left',(.1,-.1,1))
def a_foto(k):
    p.spread(NECK,pitch=-3); c=cara(0,-.30,.05)
    for s in('Left','Right'): mano(s,c+V((X(s)*.13,.04,-.09)),(1,-.1,-.8)); dedos(s,(-X(s)*.35,-.2,1))
    pon(O.camara(0),Matrix.Translation(c+V((0,-.01,.0))))
def a_saluda(k): p.spread(SPINE,roll=-4); p.spread(NECK,yaw=-10); mano('Right',at('RightArm',-.24,-.10,.42),(1,.1,-.6)); dedos('Right',(-.35,0,1)); abre('Right')
def a_senala(k):
    p.spread(SPINE,yaw=14); p.spread(NECK,yaw=26,pitch=-6); mano('Left',at('LeftArm',.36,-.36,.20),(.3,.2,-1)); dedos('Left',(.7,-.7,.35)); abre('Left'); mano('Right',at('Hips',-.24,-.02,.12),(1,.6,.1)); dedos('Right',(.7,-.4,-.5))
def a_cruzado(k):
    p.spread(SPINE,pitch=-4); p.spread(NECK,yaw=-18,pitch=4,roll=4); mano('Left',pecho(-.10,-.23,-.09),(1,.1,-.7)); dedos('Left',(-1,.55,.1)); mano('Right',pecho(.10,-.29,-.05),(1,.1,-.7)); dedos('Right',(1,.55,.15)); abre('Left','Right')
def a_reloj(k): p.spread(NECK,pitch=24,yaw=12); mano('Left',pecho(.02,-.36,.02),(1,.1,-.5)); dedos('Left',(-1,-.1,0)); w=p.head('LeftHand'); d=p.direction('LeftHand'); z=V((0,-.75,.75)); pon(O.reloj(0),ejes(w+d*.012,d,z.cross(d))@Matrix.Scale(1.45,4)); mano('Right',at('Hips',-.24,-.02,.12),(1,.6,.1)); dedos('Right',(.7,-.4,-.5))
# espectáculo
def a_baila(k):
    p.move_hips(p.hips+V((.09,0,-.07))); h=p.head('Hips'); pierna('Left',V((h.x+.15,p.center.y,p.ankle)),(.5,-1,0)); pierna('Right',V((h.x-.42,p.center.y-.05,p.ankle)),(.6,-1,0)); p.spread(SPINE,roll=-13,yaw=10); p.spread(NECK,roll=11); mano('Left',at('LeftArm',.27,-.12,.42),(1,0,-.4)); dedos('Left',(.3,-.2,1)); mano('Right',at('RightArm',-.36,-.22,-.16),(1,.2,-.3)); dedos('Right',(-.7,-.5,-.3))
def a_guitarra(k):
    p.spread(NECK,pitch=14,yaw=14); c=at('Spine',-.06,-.27,.03); d=V((.80,-.12,.36)).normalized(); n=(0,-1,.1)
    pon(O.guitarra(0,False),ejes(c+V((0,-.03,0)),d,(0,1,-.05))); y=p.center.y; pon(O.funda(),Tr(c.x+.10,y-.62,0)@Ro(-10,'Z')@Matrix.Scale(.86,4))
    mano('Left',c+d*.43+V((.02,-.03,-.11)),(.8,.1,-1)); dedos('Left',(-.1,-.75,.9)); mano('Right',c-d*.02+V((-.12,-.16,.06)),(1,.2,.0)); dedos('Right',(1,-.02,-.45))
VIV={'D8455A':0,'F2C14E':3,'2E9FB0':5,'6DB34F':1,'B45AC0':4}
def a_malabar(k):
    p.spread(NECK,pitch=-20)
    for s,z in(('Left',.02),('Right',.12)): mano(s,pecho(X(s)*.28,-.34,z-.10),(.5,.3,-1)); dedos(s,(0,-1,.35))
    a,b=palma('Left')+V((0,-.02,.07)),palma('Right')+V((0,-.02,.07))
    for q,h in((V(a),'D8455A'),(V(b),'F2C14E'),(cara(.22,-.30,.24),'2E9FB0'),(cara(0,-.32,.46),'6DB34F'),(cara(-.22,-.30,.24),'B45AC0')): pon(O.pelota(VIV[h]),Matrix.Translation(q)@Ro(35,'X')@Ro(40,'Z'))
def a_estatua(k):
    c=V((p.center.x,p.center.y,0)); pon(O.peana(),Matrix.Translation(c+V((0,0,-.20)))@Matrix.Diagonal((1,1,.89,1))); pon(O.gorra_monedas(),Matrix.Translation(c+V((.42,-.42,-.20))))
    p.spread(NECK,yaw=20,pitch=-10); mano('Right',at('RightArm',-.24,-.14,.40),(1,0,-.2)); dedos('Right',(0,-.2,1)); a=palma('Right'); pon(O.antorcha(),Matrix.Translation(a+V((0,0,.04)))); mano('Left',pecho(.16,-.26,-.12)); dedos('Left',(-.5,-.3,.8)); pon(O.tablilla(),marco(pecho(.10,-.31,-.02),(.15,0,1),(0,1,0)))
def a_aplaude(k):
    p.spread(NECK,pitch=-6)
    for s in('Left','Right'): mano(s,pecho(X(s)*.13,-.36,-.02),(1,.1,-.7)); dedos(s,(-X(s)*.22,-.45,1)); abre(s)
def a_predica(k):
    p.spread(NECK,yaw=0)
    c=pecho(.12,-.33,.14); mano('Right',at('RightArm',-.26,-.22,.40),(1,.1,-.5)); dedos('Right',(-.2,-.3,1)); mano('Left',cara(.045,-.27,-.21),(1,-.1,-.6)); dedos('Left',(-.4,-.25,1)); p.spread(NECK,pitch=-6); m=cara(0,-.20,-.03); pon(O.megafono(0),Matrix.Translation(m+V((0,-.01,0)))@Ro(4,'X'))
# vida diaria
def a_helado(k): p.spread(NECK,pitch=8); m=cara(-.02,-.25,-.06); mano('Right',m+V((-.05,-.02,-.17)),(1,.1,-.9)); dedos('Right',(.2,-.2,1)); pon(O.helado(0),Matrix.Translation(m+V((0,-.05,-.13)))@Ro(-10,'X'))
def a_cordon(k):
    y=p.center.y; p.move_hips(V((p.hips.x,y+.12,.50))); pierna('Left',V((p.hips.x+.12,y-.18,p.ankle)),(.1,-1,.4)); pierna('Right',V((p.hips.x-.12,y+.42,p.ankle+.06)),(.1,-1,-.6),(0,-.45,-1)); p.spread(SPINE,pitch=42); p.spread(NECK,pitch=6)
    for s in('Left','Right'): mano(s,V((p.hips.x+.12+X(s)*.06,y-.26,.20)),(.9,-.1,.3)); dedos(s,(-X(s)*.2,-.3,-1))
def a_mapa(k):
    p.spread(NECK,pitch=20,yaw=8); c=pecho(0,-.40,.03)
    for s in('Left','Right'): mano(s,c+V((X(s)*.30,.05,-.05))); dedos(s,(0,-.6,.7))
    pon(O.mapa(0),marco(c+V((0,-.05,.05)),(0,-.38,1),(0,1,.38)))
def silla():
    h=p.head('Hips'); y=p.center.y; k=1/.858; w='8A5A34'
    pon(O.banco(),Tr(h.x,y+.40*k,0))
def a_periodico(k):
    G.seated(p); silla(); p.spread(NECK,pitch=16); c=pecho(0,-.38,-.05)
    for s in('Left','Right'): mano(s,c+V((X(s)*.27,.04,-.02))); dedos(s,(-X(s)*.1,-.5,.8))
    pon(O.periodico(0),marco(c+V((0,-.09,.08)),(0,-.30,1),(0,1,.3)))
def a_duerme(k): G.seated(p,0,-10); silla(); p.spread(NECK,pitch=34,roll=22); mano('Left',at('Spine',.09,-.22,.02),(1,.1,-.6)); dedos('Left',(-1,.05,-.1)); mano('Right',at('Spine',-.06,-.26,.05),(1,.1,-.6)); dedos('Right',(1,.1,-.1)); abre('Left','Right')
def a_estira(k):
    p.spread(SPINE,pitch=-12); p.spread(NECK,pitch=-16)
    for s in('Left','Right'): mano(s,at(s+'Arm',X(s)*.22,.02,.46),(1,.1,.2)); dedos(s,(X(s)*.15,.1,1)); abre(s)
# al ver a la Muerte
def a_cabeza(k):
    p.spread(SPINE,pitch=-6)
    for s in('Left','Right'): mano(s,cara(X(s)*.20,.02,.13),(1,-.35,-.3)); dedos(s,(-X(s)*.75,.1,.6))
def a_graba(k):
    p.spread(SPINE,pitch=-5); c=cara(0,-.40,.00)
    for s in('Left','Right'): mano(s,c+V((X(s)*.20,.06,-.06)),(1,-.1,-.8)); dedos(s,(-X(s)*.45,-.3,.8))
    pon(O.movil(1),marco(c+V((0,-.03,.05)),(1,0,0),(0,-1,0))@Matrix.Scale(1.15,4))
def a_reza(k):
    y=p.center.y; p.move_hips(V((p.hips.x,y+.10,.55)))
    for s in('Left','Right'): pierna(s,V((p.hips.x+X(s)*.11,y+.50,.10)),(.1,-1,-.9),(0,.3,-1))
    p.spread(SPINE,pitch=6); p.spread(NECK,pitch=-14)
    for s in('Left','Right'): mano(s,pecho(X(s)*.055,-.34,.10),(1,.2,-.8)); dedos(s,(-X(s)*.08,-.3,1)); abre(s)
def a_senalate(k):
    p.spread(SPINE,pitch=-10,yaw=8); p.spread(NECK,pitch=4); h=p.head('Hips'); pierna('Left',V((h.x+.12,p.center.y+.30,p.ankle)),(.2,-1,0)); mano('Right',at('RightArm',.04,-.52,.04),(.6,.1,-1)); dedos('Right',(.05,-1,.05)); abre('Right'); mano('Left',cara(.07,-.21,-.09),(1,-.1,-.8)); dedos('Left',(-.8,-.1,.5))
def a_escudo(k):
    y=p.center.y; p.move_hips(V((p.hips.x,y+.22,.52)))
    for s in('Left','Right'): pierna(s,V((p.hips.x+X(s)*.13,y,p.ankle)),(.35,-1,.3))
    p.spread(SPINE,pitch=34); p.spread(NECK,pitch=16)
    for s in('Left','Right'): mano(s,cara(X(s)*.10,-.10,.20),(1,-.6,-.4)); dedos(s,(-X(s)*.7,.5,.4))
HOJAS=[('Andando',[('Mirando el móvil',a_movil,.0),('Hablando por teléfono',a_llama,.3),('Café para llevar',a_cafe,.55),('De compras',a_compras,.05),('Haciendo footing',a_corre,0),('Paseando al perro',a_perro,.5)]),
('De pie',[('Selfie',a_selfie,0),('Foto a la ciudad',a_foto,0),('Saludar',a_saluda,0),('Señalar algo',a_senala,0),('Esperar de brazos cruzados',a_cruzado,0),('Mirar la hora',a_reloj,0)]),
('Espectáculo',[('Bailar',a_baila,0),('Tocar la guitarra',a_guitarra,0),('Malabares',a_malabar,0),('Estatua viviente',a_estatua,0),('Aplaudir',a_aplaude,0),('Megáfono',a_predica,0)]),
('Vida diaria',[('Comer un helado',a_helado,0),('Atarse los cordones',a_cordon,0),('Mirar un mapa',a_mapa,0),('Leer el periódico',a_periodico,0),('Dormirse en el banco',a_duerme,0),('Estirarse',a_estira,0)]),
('Al verte',[None,('Manos a la cabeza',a_cabeza,0),('Grabarte con el móvil',a_graba,0),('Suplicar de rodillas',a_reza,0),('Señalarte',a_senalate,0),('Hacerse un ovillo',a_escudo,0)]),
('Perros',[(r,a_perro,(r,c,k)) for r,c,k in (('Salchicha','3E5E96',.1),('Caniche','E07A8A',.5),('Bulldog francés','C8453A',.8),('Dálmata','C8453A',.3),('Husky','3F7A5A',.0),('Corgi','7A4E9A',.6))])]
FAM={'Selfie':'Einstein_no','Tocar la guitarra':'Elvus','Bailar':'Maikel','Mirar la hora':'Alberto','Megáfono':'Freddie','Señalar algo':'Napo'}
PIEL=['ECB486','C98A5C','8A5636','F2C9A4','6B4028']; PELO=['5C3824','1F1A1C','D9A441','8C3A1E','B9B4AE']; ROPA=['3E63A0','C8503E','3F8A5C','E0A93A','7A4E9A','2FA3A8','E88AA8','F0E8D6','44424E']; PAN=['2E487A','3A3640','8A7A5C','5A3F2E','6C7A8C']
def persona(nombre,i):
    for n,(pz,c) in cast.items():
        if nombre in FAM and FAM[nombre] in n: return n,pz,{**BASE,**c}
    r=random.Random(i*7+3); t=vario.MUESTRA[i%len(vario.MUESTRA)].split(); piel=PIEL[i%5]
    esc=lambda h,k:''.join('%02X'%min(255,int(int(h[j:j+2],16)*k)) for j in(0,2,4)); to,pa=ROPA[(i*4+1)%9],PAN[(i*3)%5]
    return '',[vario.PIEZAS[x] for x in ['Cuerpo_Base']+t if x in vario.PIEZAS],{**BASE,'piel':piel,'nariz':esc(piel,.88),'media':piel,'pelo':PELO[(i*3)%5],'torso':to,'torso2':esc(to,1.2),'piernas':pa,'sombrero':ROPA[(i*2+3)%9]}
h=int(os.environ['H']); titulo,filas=HOJAS[h]; GAP=1.28
from bpy_extras import object_utils
for j,fila in enumerate(filas):
    if fila is None: continue     # Descartada: nada que haga huir de la Muerte. Las demás conservan su número.
    nom,f,k=fila
    p.reset(); n0=len(props); f(k); p.update(); fam,parts,pal=persona(nom,{21:4,22:16,30:3,31:9,32:12,33:1,34:6,35:15,20:26,24:31}.get(h*6+j,h*6+j)); nm=nom+fam
    img=bpy.data.images.new(nm,COL,1); px=[]
    for c in range(COL): v=pal[CLAVES[c]] if c<len(CLAVES) else 'FF00FF'; px+=[int(v[q:q+2],16)/255 for q in(0,2,4)]+[1.]
    if f is a_estatua: px=[x for c in range(COL) for x in ([sum(px[c*4:c*4+3])/3*.35+.45]*3+[1.])]
    img.pixels=px; img.pack(); m=bpy.data.materials.new(nm); m.use_nodes=True; N=m.node_tree; s=next(n for n in N.nodes if n.type=='BSDF_PRINCIPLED'); s.inputs['Roughness'].default_value=.9; tx=N.nodes.new('ShaderNodeTexImage'); tx.image,tx.interpolation=img,'Closest'; N.links.new(tx.outputs['Color'],s.inputs['Base Color'])
    b=Builder()
    for q in parts: q(b,2)
    o=b.mesh('c%d'%j,rig); p.update(); g=bpy.context.evaluated_depsgraph_get(); me=bpy.data.meshes.new_from_object(o.evaluated_get(g)); me.materials.clear(); me.materials.append(m); o.hide_render=True
    hip=p.head('Hips'); T=Matrix.Translation((j*GAP,0,.20 if f is a_estatua else 0))@Matrix.Rotation({'Megáfono':-.95,'Señalarte':-.35,'Haciendo footing':.8,'Aplaudir':.5,'Huir con manos arriba':.55}.get(nom,.38 if h==5 or j%2==0 else -.42),4,'Z')@Matrix.Translation((-hip.x,-hip.y,0))
    c=bpy.data.objects.new('M',me); c.matrix_world=T@o.matrix_world; scene.collection.objects.link(c)
    for q in props[n0:]: q.matrix_world=T@(q.matrix_world if q.name[0]!='b' else Matrix.Translation(q.location))
    cu=bpy.data.curves.new('t','FONT'); cu.body=nom if h==5 else f'{h*6+j+1}. {nom}'; cu.size=.105 if len(nom)<20 else .088; cu.align_x='CENTER'; t=bpy.data.objects.new('t',cu); t.location=(j*GAP,-1.0,-.17); t.rotation_euler=(math.pi/2,0,0); cu.materials.append(color('17151C')); scene.collection.objects.link(t)
obj([(-3,-.95,-.004),(10,-.95,-.004),(10,3,-.004),(-3,3,-.004)],[(0,1,2,3)],'CDBFA6')
W=bpy.data.worlds.new('W'); W.use_nodes=True; bg=W.node_tree.nodes['Background']; bg.inputs[0].default_value=(.62,.72,.86,1); bg.inputs[1].default_value=.85; scene.world=W
sun=bpy.data.objects.new('S',bpy.data.lights.new('S','SUN')); sun.data.energy=3; sun.data.color=(1,.93,.8); sun.rotation_euler=(.75,0,-.45); scene.collection.objects.link(sun)
cam=bpy.data.objects.new('C',bpy.data.cameras.new('C')); scene.collection.objects.link(cam); scene.camera=cam; mid=(2.5+.5*(filas[0] is None))*GAP; cam.data.sensor_fit='HORIZONTAL'; cam.data.lens=50; cam.location=(mid,-11.2,2.1); cam.rotation_euler=(V((mid,0,.93))-cam.location).to_track_quat('-Z','Y').to_euler()
E=[e.identifier for e in scene.render.bl_rna.properties['engine'].enum_items]; scene.render.engine=next((e for e in('BLENDER_EEVEE','BLENDER_EEVEE_NEXT') if e in E),'CYCLES'); scene.view_settings.view_transform='Standard'; scene.render.resolution_x,scene.render.resolution_y=2000,760; scene.render.resolution_percentage=100
scene.render.filepath=os.environ['SAL']+f'/acciones_{h+1}.png'; bpy.ops.render.render(write_still=True); print('LISTA',h+1)
