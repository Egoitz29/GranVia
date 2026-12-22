import os,sys,math; sys.path.insert(0,os.environ['SAL']); sys.dont_write_bytecode=True
import bpy; from objetos import *; from mathutils import Vector
import objetos as O
for o in list(bpy.data.objects): bpy.data.objects.remove(o)
sc=bpy.context.scene; mats={}
def mat(h):
    if h not in mats:
        m=bpy.data.materials.new(h); m.use_nodes=True; s=next(n for n in m.node_tree.nodes if n.type=='BSDF_PRINCIPLED'); s.inputs['Base Color'].default_value=[(int(h[i:i+2],16)/255)**2.2 for i in(0,2,4)]+[1]; s.inputs['Roughness'].default_value=.85; mats[h]=m
    return mats[h]
def pon(m,T):
    me=bpy.data.meshes.new('o'); me.from_pydata(m.v,[],m.f); ks=sorted(set(m.c)); [me.materials.append(mat(h)) for h in ks]
    for p,c in zip(me.polygons,m.c): p.material_index=ks.index(c)
    o=bpy.data.objects.new('o',me); o.matrix_world=T; sc.collection.objects.link(o); return o
def rot(t,x,z,s,y=-1.2):
    cu=bpy.data.curves.new('t','FONT'); cu.body=t; cu.size=s; cu.align_x='CENTER'; o=bpy.data.objects.new('t',cu); o.location=(x,y,z); o.rotation_euler=(math.pi/2,0,0); cu.materials.append(mat('171112')); sc.collection.objects.link(o)
cual=os.environ['CUAL']; res=(2000,1000)
if cual=='perros':
    G=1.06; W=5*G
    for i,(n,c) in enumerate(zip(O.RAZAS,['3E5E96','C8453A','E07A8A','C8453A','3F7A5A','DB3324','7A4E9A','C8453A','3E5E96','3F7A5A'])):
        x,f=(i%5)*G,i//5; m=perro(n,c,.18); print('TRI',n,m.tris()); z=(1-f)*1.32; pon(m,Tr(x,0,z)@Ro(-48,'Z')); rot(n,x,z-.20,.085)
        b=Malla(); b.caja((x,0,z-.03),(G,1.0,.06),'E4D8BF',bisel=0); pon(b,Matrix())
    c=(2*G,1.02); ancho=5.35; res=(2000,1060)
else:
    L=[('Móviles',movil,(0,1,2),1.9),('Cafés',cafe,(0,1,3),1.75),('Bolsas de compras',bolsa,(0,1,4),1.0),('La compra',bolsa,(3,),1.15),('Cámara de fotos',camara,(0,),1.75),('Cámara instantánea',polaroid,(1,),1.7),
       ('Mapa por fuera',mapa,(0,),.95),('Mapa por dentro',lambda v:Malla().une(mapa(v),Ro(180,'Z')),(1,),.95),('Periódico',periodico,(0,),.95),('Guitarra',guitarra,(0,),.75),('Megáfono',megafono,(0,),1.35),('Helados y polos',helado,(0,1,3),1.6),
       ('Pelotas y mazas',lambda v:pelota(v) if v<2 else maza(v),(0,1,2),1.5),('Reloj',reloj,(0,),3.6),('Otro periódico',periodico,(1,),.95),('Funda con propinas',funda,(0,),.62),('Gorra con propinas',gorra_monedas,(0,),1.4),('Antorcha y tablilla',lambda v:antorcha() if v==0 else tablilla(),(0,1),1.3)]
    G=1.0
    for i,(n,f,vs,k) in enumerate(L):
        x,z=(i%6)*G,(2-i//6)*1.0
        for j,v in enumerate(vs):
            m=f(v); print('TRI',n,v,m.tris()); lo=[min(p[a] for p in m.v) for a in range(3)]; hi=[max(p[a] for p in m.v) for a in range(3)]; mid=-(V(lo)+V(hi))/2
            g={'Megáfono':-52,'Cámara de fotos':-24,'Guitarra':-10,'Banco de la calle':-30,'Funda con propinas':-12,'Cámara instantánea':-24}.get(n,-14)
            T=Tr(x+(j-(len(vs)-1)/2)*.90/len(vs),0,z)@Matrix.Scale(k,4)@(Ro(62,'X') if n=='Reloj' else Ro(26,'X') if n in('Funda con propinas','Gorra con propinas') else Matrix())@Ro(g,'Z')@Matrix.Translation(mid); pon(m,T)
            if n=='Móviles' and j==2: pass
        rot(n,x,z-.47,.060,-.5)
    c=(2.5*G,.96); ancho=6.1; res=(2100,1060)
W=bpy.data.worlds.new('W'); W.use_nodes=True; bg=W.node_tree.nodes['Background']; bg.inputs[0].default_value=(.62,.72,.86,1); bg.inputs[1].default_value=.85; sc.world=W
sun=bpy.data.objects.new('S',bpy.data.lights.new('S','SUN')); sun.data.energy=3; sun.data.color=(1,.93,.8); sun.rotation_euler=(.75,0,-.45); sc.collection.objects.link(sun)
cam=bpy.data.objects.new('C',bpy.data.cameras.new('C')); sc.collection.objects.link(cam); sc.camera=cam; cam.data.type='ORTHO'; cam.data.ortho_scale=ancho; e=.16 if cual=='perros' else .10; cam.location=(c[0],-12,c[1]+12*e); cam.rotation_euler=(V((c[0],0,c[1]))-cam.location).to_track_quat('-Z','Y').to_euler()
E=[e.identifier for e in sc.render.bl_rna.properties['engine'].enum_items]; sc.render.engine=next(x for x in('BLENDER_EEVEE','BLENDER_EEVEE_NEXT') if x in E); sc.view_settings.view_transform='Standard'; sc.render.resolution_x,sc.render.resolution_y=res; sc.render.filepath=os.environ['SAL']+f'/hoja_{cual}.png'; bpy.ops.render.render(write_still=True)
