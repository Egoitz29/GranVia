# Modelos de la calle: los CC0 de Poly Haven aligerados y con LOD, y piezas propias (arboles, quiosco, marquesina...).
import bpy,bmesh,sys,os,math,random
from mathutils import Vector,Matrix,Quaternion
a=sys.argv[sys.argv.index('--')+1:]; dl,out=a[0],a[1]; only=a[2:] 
def reset(): bpy.ops.wm.read_factory_settings(use_empty=True)
def mat(n,c=(0.8,0.8,0.8)):
    m=bpy.data.materials.get(n) or bpy.data.materials.new(n); m.diffuse_color=(*c,1); return m
def obj(name,me):
    o=bpy.data.objects.new(name,me); bpy.context.scene.collection.objects.link(o); return o
def join(objs,name):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active=objs[0]
    bpy.ops.object.transform_apply(location=True,rotation=True,scale=True)
    if len(objs)>1: bpy.ops.object.join()
    o=bpy.context.view_layer.objects.active; o.name=name; o.data.name=name; return o
def tris(o): return sum(len(p.vertices)-2 for p in o.data.polygons)
def lod(o,name,target):
    d=o.copy(); d.data=o.data.copy(); d.name=name; d.data.name=name; bpy.context.scene.collection.objects.link(d)
    r=min(1,target/max(1,tris(o)))
    if r<1:
        m=d.modifiers.new('d','DECIMATE'); m.ratio=r; m.use_collapse_triangulate=True
        bpy.ops.object.select_all(action='DESELECT'); d.select_set(True); bpy.context.view_layer.objects.active=d
        bpy.ops.object.modifier_apply(modifier='d')
    return d
def export(name,objs):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs: o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=f'{out}/Models/{name}.fbx',use_selection=True,object_types={'MESH'},axis_forward='-Z',axis_up='Y',apply_scale_options='FBX_SCALE_ALL',bake_space_transform=True,mesh_smooth_type='OFF',use_tspace=False,bake_anim=False,colors_type='LINEAR')
    print('OK',name,[ (o.name,tris(o),[round(x,2) for x in o.dimensions]) for o in objs])
    preview(name,objs[0])
def preview(name,o):
    for x in bpy.data.objects: x.hide_render=x is not o
    sc=bpy.context.scene; sc.render.engine='BLENDER_WORKBENCH'; sc.display.shading.light='STUDIO'; sc.display.shading.color_type='MATERIAL'; sc.display.shading.show_cavity=True
    sc.render.resolution_x=sc.render.resolution_y=400
    bb=[o.matrix_world@Vector(c) for c in o.bound_box]; c=sum(bb,Vector())/8; r=max((b-c).length for b in bb)
    cam=bpy.data.objects.new('c',bpy.data.cameras.new('c')); sc.collection.objects.link(cam); sc.camera=cam
    d=Vector((0.8,-1.2,0.45)).normalized(); cam.location=c+d*r*3.1; cam.rotation_euler=(-d).to_track_quat('-Z','Y').to_euler(); cam.data.clip_end=1000
    sc.render.filepath=f'{out}/../prev/{name}.png'; bpy.ops.render.render(write_still=True)
def imp(m):
    bpy.ops.import_scene.gltf(filepath=f'{dl}/{m}/{m}.gltf'); return [o for o in bpy.data.objects if o.type=='MESH']
def rename(o,mp):
    for s in o.material_slots:
        for k,v in mp.items():
            if s.material and s.material.name.split('.')[0]==k: s.material=mat(v)
# --- primitivas
class B:
    def __init__(s): s.bm=bmesh.new(); s.mats=[]; s.uv=s.bm.loops.layers.uv.new('UVMap')
    def _m(s,n):
        if n not in s.mats: s.mats.append(n)
        return s.mats.index(n)
    def add(s,geom,m,M=Matrix(),smooth=False):
        vs,fs=geom; v=[s.bm.verts.new(M@Vector(p)) for p in vs]; mi=s._m(m)
        for f in fs:
            try: fc=s.bm.faces.new([v[i] for i in f])
            except ValueError: continue
            fc.material_index=mi; fc.smooth=smooth
    def box(s,c,d,m,rot=0,tilt=0):
        x,y,z=[q/2 for q in d]; v=[(i*x,j*y,k*z) for i in(-1,1) for j in(-1,1) for k in(-1,1)]
        f=[(0,1,3,2),(4,6,7,5),(0,4,5,1),(2,3,7,6),(0,2,6,4),(1,5,7,3)]
        s.add((v,f),m,Matrix.Translation(c)@Matrix.Rotation(rot,4,'Z')@Matrix.Rotation(tilt,4,'X'))
    def lathe(s,prof,m,n=16,c=(0,0,0),smooth=True,rot=0):
        v=[];f=[]
        for r,z in prof:
            for i in range(n):
                t=2*math.pi*i/n+rot; v.append((r*math.cos(t),r*math.sin(t),z))
        for k in range(len(prof)-1):
            for i in range(n): j=(i+1)%n; f.append((k*n+i,k*n+j,(k+1)*n+j,(k+1)*n+i))
        f.append(tuple(range((len(prof)-1)*n,len(prof)*n)))
        s.add((v,f),m,Matrix.Translation(c),smooth)
    def tube(s,p,q,r,m,n=8,r2=None):
        p,q=Vector(p),Vector(q); d=q-p; L=d.length; M=Matrix.Translation(p)@d.to_track_quat('Z','Y').to_matrix().to_4x4()
        r2=r if r2 is None else r2; v=[];f=[]
        for R,z in((r,0),(r2,L)):
            for i in range(n): t=2*math.pi*i/n; v.append((R*math.cos(t),R*math.sin(t),z))
        for i in range(n): j=(i+1)%n; f.append((i,j,n+j,n+i))
        f+= [tuple(range(n,2*n)),tuple(reversed(range(n)))]
        s.add((v,f),m,M,True)
    def sphere(s,c,r,m,n=12,sz=1):
        s.lathe([(max(1e-4,r*math.sin(math.pi*k/(n//2))),-r*sz*math.cos(math.pi*k/(n//2))) for k in range(n//2+1)],m,n,c)
    def done(s,name):
        me=bpy.data.meshes.new(name)
        for f in s.bm.faces:   # UV en metros segun la cara
            nrm=f.normal if f.normal.length>0 else Vector((0,0,1)); f.normal_update(); nrm=f.normal
            ax=max(range(3),key=lambda i:abs(nrm[i]))
            for l in f.loops:
                p=l.vert.co; l[s.uv].uv=((p.y,p.z),(p.x,p.z),(p.x,p.y))[ax]
        s.bm.to_mesh(me); s.bm.free()
        for n in s.mats: me.materials.append(mat(n,COL.get(n,(0.7,0.7,0.7))))
        return obj(name,me)
COL=dict(IronGreen=(0.03,0.12,0.08),Iron=(0.05,0.05,0.06),Stone=(0.7,0.65,0.55),Glass=(0.5,0.7,0.8),LampGlow=(1,0.8,0.4),Paper=(0.9,0.88,0.8),PosterA=(0.8,0.2,0.15),PosterB=(0.1,0.3,0.6),Brass=(0.8,0.6,0.2),Canvas=(0.85,0.82,0.74),CanvasRed=(0.5,0.08,0.07),Water=(0.2,0.45,0.5),Bark=(0.45,0.4,0.33),Leaves=(0.25,0.45,0.12),Metal=(0.6,0.62,0.65),Wood=(0.5,0.3,0.15),Zinc=(0.35,0.4,0.42),MetroRed=(0.75,0.08,0.06))
# ------------------------------------------------------------------ Poly Haven
def ph_lamp():
    reset(); o=join(imp('street_lamp_01'),'StreetLamp'); rename(o,{'street_lamp_01':'street_lamp_01','street_lamp_01_glass':'Glass','street_lamp_01_bulb':'LampGlow'})
    o.scale=(1.35,)*3; join([o],'full'); export('StreetLamp',[lod(o,'StreetLamp_LOD0',7000),lod(o,'StreetLamp_LOD1',1300),lod(o,'StreetLamp_LOD2',350)])
def ph_bench():
    reset(); objs={o.name.split('.')[0]:o for o in imp('modular_street_seating')}
    P=[]
    def put(n,x=0,y=0,z=0,keep=False):
        o=objs[n]; c=o.copy(); c.data=o.data.copy(); bpy.context.scene.collection.objects.link(c); c.location=o.location+Vector((x,y,z)); P.append(c)
    for n in('seat','seat_back','back_support_l','back_support_r','legs_single','arm_rest_01','crossbar','suspended_support_01'): put(n)
    put('legs_single',2.32); put('arm_rest_01',2.32)
    for o in objs.values(): bpy.data.objects.remove(o)
    for p in P: p.location.x+=1.16
    o=join(P,'full')
    for s in o.material_slots: s.material=mat(s.material.name.split('.')[0])
    export('Bench',[lod(o,'Bench_LOD0',5000),lod(o,'Bench_LOD1',900)])
def ph_terrace():
    reset(); L=imp('outdoor_table_chair_set_01'); n={o.name:o for o in L}
    print({k:list(v.location) for k,v in n.items()})
    ch1=n['outdoor_table_chair_set_01_chair_01']; ch2=n['outdoor_table_chair_set_01_chair_02']; t=n['outdoor_table_chair_set_01_table']
    o=join([ch1,ch2,t],'full'); export('TerraceSet',[lod(o,'TerraceSet_LOD0',7000),lod(o,'TerraceSet_LOD1',1300)])
def ph_simple(src,name,targets,scale=1):
    reset(); L=imp(src); o=join(L,'full'); o.scale=(scale,)*3; join([o],'full')
    for s in o.material_slots: s.material=mat(s.material.name.split('.')[0])
    export(name,[lod(o,f'{name}_LOD{i}',t) for i,t in enumerate(targets)])
def fountain():
    reset(); s=join(imp('gothic_statue'),'st'); s.scale=(2.3,)*3; s.location=(0,0,0)
    bpy.context.view_layer.update(); join([s],'st'); zmin=min(v.co.z for v in s.data.vertices); cx=sum(v.co.x for v in s.data.vertices)/len(s.data.vertices); cy=sum(v.co.y for v in s.data.vertices)/len(s.data.vertices)
    for v in s.data.vertices: v.co-=Vector((cx,cy,zmin-2.9))
    s1=lod(s,'s1',12000); s2=lod(s,'s2',2500); bpy.data.objects.remove(s)
    def base(n):
        b=B()
        b.lathe([(6.2,-0.5),(6.2,0.12),(5.95,0.14),(5.95,0.28),(5.6,0.3),(5.6,0.72),(5.75,0.8),(5.75,0.92),(5.2,0.92),(5.15,0.8),(5.15,0.3)],'Stone',n)
        b.lathe([(5.17,0.62),(0.01,0.62)],'Water',n)
        b.lathe([(1.5,0.2),(1.5,0.9),(1.7,1.0),(1.7,1.1),(1.25,1.25),(1.1,2.3),(1.35,2.5),(1.75,2.65),(1.75,2.9),(0.01,2.9)],'Stone',n)
        for k in range(4):
            t=math.pi/4+k*math.pi/2; b.lathe([(0.35,0.5),(0.35,0.8),(0.2,0.95),(0.2,1.05),(0.55,1.2),(0.75,1.38),(0.72,1.42),(0.45,1.3),(0.01,1.28)],'Stone',max(8,n//3),(3.0*math.cos(t),3.0*math.sin(t),0))
        return b
    o0=join([base(40).done('b'),s1],'Fountain_LOD0'); o1=join([base(16).done('b2'),s2],'Fountain_LOD1'); export('Fountain',[o0,o1])
def horse():
    reset(); L=imp('horse_statue_01'); [x.shape_key_clear() for x in L]; s=join(L,'st'); s.scale=(14,)*3; join([s],'st')
    for m in s.material_slots: m.material=mat('horse_statue_01')
    zmin=min(v.co.z for v in s.data.vertices)
    for v in s.data.vertices: v.co.z-=zmin-3.2
    s1=lod(s,'s1',9000); s2=lod(s,'s2',1800); bpy.data.objects.remove(s)
    def base():
        b=B()
        for d,z,h in((4.6,0,0.2),(4.0,0.2,0.2),(3.4,0.4,0.2),(2.6,0.6,0.35),(2.2,0.95,1.75),(2.6,2.7,0.22),(2.9,2.92,0.28)): b.box((0,0,z+h/2),(d,d*0.8,h),'Stone')
        b.box((0,-0.895,1.85),(1.2,0.04,0.8),'Brass'); b.box((0,0,-0.25),(4.6,3.68,0.5),'Stone'); return b
    export('HorseMonument',[join([base().done('b'),s1],'HorseMonument_LOD0'),join([base().done('b2'),s2],'HorseMonument_LOD1')])
# ------------------------------------------------------------------ propios
def parasol():
    reset(); R=[]
    for l,n in enumerate((8,8)):
        b=B(); b.tube((0,0,0),(0,0,2.65),0.025,'Wood',6); b.box((0,0,0.04),(0.55,0.55,0.08),'Stone')
        prof=[(1.55,2.12),(1.55,2.22),(1.5,2.26),(0.8,2.5),(0.04,2.68)] ; b.lathe(prof,'Canvas',n,smooth=False)
        b.lathe([(0.04,2.6),(0.8,2.44),(1.5,2.2),(1.55,2.12)][::-1][::-1],'Canvas',n,smooth=False); b.sphere((0,0,2.72),0.05,'Wood',8)
        if l==0:
            for i in range(8): t=2*math.pi*i/8; b.tube((0,0,2.2),(0.8*math.cos(t),0.8*math.sin(t),2.42),0.012,'Wood',4)
        R.append(b.done(f'Parasol_LOD{l}'))
    export('Parasol',R)
def kiosk():
    reset(); b=B(); n=8; rot=math.pi/8
    b.lathe([(1.75,-0.3),(1.75,0.18),(1.6,0.2),(1.6,0.95),(1.66,0.98),(1.66,1.08),(1.55,1.1)],'IronGreen',n,smooth=False,rot=rot)
    b.lathe([(1.42,1.0),(1.42,2.35)],'Paper',n,smooth=False,rot=rot)
    for i in range(n):
        t=rot+2*math.pi*i/n; b.tube((1.55*math.cos(t),1.55*math.sin(t),1.05),(1.55*math.cos(t),1.55*math.sin(t),2.4),0.06,'IronGreen',8)
        t2=2*math.pi*(i+0.5)/n+rot; r=1.47*math.cos(math.pi/8)+0.02
        # revistas
        rnd=random.Random(i)
        for c in range(4):
            for q in range(3):
                off=(c-1.5)*0.26; p=Vector((r*math.cos(t2)-off*math.sin(t2),r*math.sin(t2)+off*math.cos(t2),1.3+q*0.36)); b.box(p,(0.03,0.22,0.3),rnd.choice(['PosterA','PosterB','Paper','Canvas','Brass']),t2)
    b.lathe([(1.62,2.35),(1.75,2.42),(1.75,2.62),(1.9,2.66),(2.15,2.7),(2.15,2.78),(1.7,2.95),(1.5,3.2),(1.1,3.55),(0.6,3.75),(0.3,3.82),(0.3,4.0),(0.14,4.1),(0.1,4.4),(0.01,4.75)],'IronGreen',n,smooth=False,rot=rot)
    for i in range(n):
        t2=2*math.pi*(i+0.5)/n+rot; r=1.76*math.cos(math.pi/8)+0.01; b.box((r*math.cos(t2),r*math.sin(t2),2.52),(0.02,1.05,0.14),'Brass',t2)
    b.sphere((0,0,4.78),0.09,'Brass',10)
    o=b.done('Kiosk_LOD0'); export('Kiosk',[o,lod(o,'Kiosk_LOD1',700)])
def busstop():
    reset(); b=B(); W,D=4.4,1.5
    for x in(-W/2,-W/6,W/6,W/2): b.box((x,D/2-0.05,1.25),(0.07,0.07,2.5),'Iron')
    for x in(-W/2,W/2): b.box((x,-D/2+0.1,1.25),(0.07,0.07,2.5),'Iron')
    b.box((0,0,2.56),(W+0.3,D+0.3,0.1),'Iron'); b.box((0,0,2.49),(W-0.3,0.12,0.03),'LampGlow')
    for x in(-W/3,0,W/3): b.box((x,D/2-0.05,1.3),(W/3-0.1,0.015,2.0),'Glass')
    b.box((-0.3,D/2-0.42,0.45),(3.2,0.38,0.05),'Wood'); 
    for x in(-1.7,-0.3,1.1): b.box((x,D/2-0.42,0.22),(0.05,0.3,0.44),'Iron')
    b.box((W/2+0.02,0,1.25),(0.16,1.25,1.9),'Iron'); b.box((W/2+0.105,0,1.25),(0.01,1.1,1.7),'PosterGlow'); b.box((W/2-0.065,0,1.25),(0.01,1.1,1.7),'PosterGlow')
    b.box((0,-D/2-0.16,2.56),(2.2,0.02,0.16),'PosterB')
    o=b.done('BusStop_LOD0'); export('BusStop',[o])
def metro():
    reset(); b=B(); L,W=6.2,3.2
    for y in(-W/2,W/2): b.box((0,y,0.5),(L,0.22,1.0),'Stone'); b.box((0,y,1.06),(L+0.1,0.34,0.12),'Stone')
    b.box((L/2-0.11,0,0.5),(0.22,W,1.0),'Stone'); b.box((L/2-0.11,0,1.06),(0.34,W+0.34,0.12),'Stone')
    for i in range(10): b.box((-L/2+0.2+i*0.4,0,0.02-0.0*i),(0.02,W-0.3,0.02),'Metal')
    b.box((0.1,0,0.015),(L-0.5,W-0.25,0.02),'Void')
    for x in(-L/2+0.2,L/2-0.2):
        for y in(-W/2,W/2):
            b.box((x,y,0.75),(0.42,0.42,1.5),'Stone'); b.sphere((x,y,1.78),0.2,'LampGlow',12); b.lathe([(0.12,1.5),(0.07,1.6)],'Iron',8,(x,y,0))
    for y in(-W/2,W/2):
        for k in range(22): x=-L/2+0.55+k*(L-1.1)/21; b.tube((x,y,1.12),(x,y,1.42),0.012,'Iron',4)
        b.box((0,y,1.43),(L-0.8,0.05,0.03),'Iron')
    b.tube((-L/2-0.1,-W/2-0.45,0),(-L/2-0.1,-W/2-0.45,3.3),0.06,'Iron',10); 
    c=(-L/2-0.1,-W/2-0.45,3.6)
    b.box(c,(0.12,1.5,0.5),'MetroRed'); b.box((c[0],c[1],c[2]),(0.135,1.56,0.06),'Paper')
    o=b.done('MetroEntrance_LOD0'); export('MetroEntrance',[o])
def bollard():
    reset(); b=B(); b.lathe([(0.11,-0.1),(0.11,0.08),(0.08,0.12),(0.07,0.62),(0.1,0.66),(0.1,0.7),(0.06,0.74),(0.09,0.84),(0.05,0.93),(0.001,0.96)],'Iron',12); o=b.done('Bollard_LOD0'); export('Bollard',[o,lod(o,'Bollard_LOD1',90)])
def litter():
    reset(); b=B(); b.tube((0,0,0),(0,0,1.15),0.035,'Iron',8); b.lathe([(0.17,0.42),(0.2,0.45),(0.23,0.98),(0.25,1.0),(0.25,1.03),(0.2,1.03),(0.19,0.9),(0.01,0.9)],'IronGreen',14,(0.27,0,0)); b.box((0.1,0,0.8),(0.2,0.04,0.04),'Iron'); b.lathe([(0.12,0),(0.12,0.03),(0.04,0.06)],'Iron',10); export('LitterBin',[b.done('LitterBin_LOD0')])
def cards(verts_fn,me_list): pass
def leafmesh(name,cards):
    """cards: (centro, normal, giro, tam, centro_copa, viento). Normales esfericas para que la copa se ilumine como un volumen."""
    me=bpy.data.meshes.new(name); V=[];F=[];UV=[];N=[];C=[]
    rnd=random.Random(3)
    for c,nr,g,s,cc,w in cards:
        q=nr.to_track_quat('Z','Y')@Quaternion((0,0,1),g); i=len(V); cell=rnd.randrange(4); u0,v0=(cell%2)*0.5,(cell//2)*0.5; ph=rnd.random()
        bend=0.18*s
        for x,y in((-1,-1),(1,-1),(1,1),(-1,1)):
            p=c+q@Vector((x*s/2,y*s/2,-bend*0.5)); V.append(p); UV.append((u0+(x+1)*0.25,v0+(y+1)*0.25)); n=((p-cc)+nr*0.35).normalized(); n=(n+Vector((0,0,0.25))).normalized(); N.append(n); C.append((w,ph,min(1,max(0,0.35+0.65*(p-cc).length/2.6)),1))
        V.append(c+q@Vector((0,0,bend*0.5))); UV.append((u0+0.25,v0+0.25)); n=((c-cc)+Vector((0,0,0.5))).normalized(); N.append(n); C.append((w,ph,1,1))
        for k in range(4): F.append((i+k,i+(k+1)%4,i+4))
    me.from_pydata(V,[],F); uv=me.uv_layers.new(name='UVMap'); col=me.color_attributes.new('Col','FLOAT_COLOR','POINT')
    for l in me.loops: uv.data[l.index].uv=UV[l.vertex_index]
    for i,c in enumerate(C): col.data[i].color=c
    for p in me.polygons: p.use_smooth=True
    me.normals_split_custom_set_from_vertices(N); me.materials.append(mat('Leaves',COL['Leaves'])); return obj(name,me)
def tree(name,seed,H,spread):
    reset(); r=random.Random(seed); segs=[]; tips=[]
    def grow(p,d,L,rad,depth,dist):
        n=3 if depth<2 else 2; q=p
        for k in range(n):
            d=(d+Vector((r.uniform(-1,1),r.uniform(-1,1),r.uniform(-0.3,0.5)))*0.16+Vector((0,0,0.05))).normalized(); e=q+d*L/n; r1=rad*(1-0.35*k/n); r2=rad*(1-0.35*(k+1)/n); segs.append((q,e,r1,r2,depth,dist)); q=e
        if depth>=2: tips.append((q,d,depth))
        if depth==3: return
        m=r.choice((4,5)) if depth==0 else r.choice((3,3,4))
        t0=r.uniform(0,6.28)
        for k in range(m):
            t=t0+6.283*k/m+r.uniform(-0.3,0.3); up=(0.75 if depth==0 else 0.45)+r.uniform(-0.15,0.25); ax=d.orthogonal().normalized(); ax.rotate(Quaternion(d,t)); nd=(d*up+ax*spread).normalized(); grow(q-d*r.uniform(0,0.25)*L/n,nd,L*(0.62 if depth==0 else 0.66)*r.uniform(0.85,1.15),rad*0.58,depth+1,dist+L)
    grow(Vector((0,0,0)),Vector((0,0,1)),H*0.42,0.21,0,0)
    cc=Vector((0,0,0)); 
    for t in tips: cc+=t[0]
    cc/=len(tips)
    def trunk(lv):
        b=B(); nn=(9,6,4)[lv]; md=(3,2,1)[lv]
        for p,q,r1,r2,dp,ds in segs:
            if dp>md: continue
            n=max(3,nn-dp*2); 
            if ds==0 and p.z<0.01: b.tube(p-Vector((0,0,0.4)),p+Vector((0,0,0.35)),r1*1.55,'Bark',n,r1)
            b.tube(p,q,r1,'Bark',n,r2)
        o=b.done('tr'); col=o.data.color_attributes.new('Col','FLOAT_COLOR','POINT')
        for v in o.data.vertices: col.data[v.index].color=(min(1,max(0,(v.co.z-1.5)/H)*0.35),0.5,1,1)
        return o
    base=[]
    for p,d,dp in tips:
        for k in range(7 if dp==3 else 3):
            off=Vector((r.gauss(0,1),r.gauss(0,1),r.gauss(0,0.8)))*0.5; c=p+off; nr=((c-cc).normalized()+Vector((r.uniform(-1,1),r.uniform(-1,1),r.uniform(-0.2,1)))*0.75).normalized()
            if c.z<3.5: continue
            base.append((c,nr,r.uniform(0,6.28),r.uniform(0.95,1.45),cc,min(1,0.35+0.65*(c-cc).length/3)))
    R=[]
    for lv,(frac,sc) in enumerate(((1,1),(0.42,1.5),(0.13,2.6))):
        r2=random.Random(9); cs=[(c,n,g,s*sc,q,w) for c,n,g,s,q,w in base if r2.random()<frac]
        o=join([trunk(lv),leafmesh('lf',cs)],f'{name}_LOD{lv}'); R.append(o)
    export(name,R)
def planter():
    reset(); L=imp('planter_box_01'); o=join(L,'full'); o.scale=(1.9,1.7,1.35); join([o],'full')
    for s in o.material_slots: s.material=mat('planter_box_01')
    r=random.Random(4); cs=[]
    for x in(-0.55,0,0.55):
        cc=Vector((x,0,0.72))
        for k in range(26):
            v=Vector((r.gauss(0,1),r.gauss(0,1),r.gauss(0,1))).normalized(); v.z=abs(v.z)*1.0-0.15; c=cc+Vector((v.x*0.34,v.y*0.28,v.z*0.4)); cs.append((c,(v+Vector((0,0,0.2))).normalized(),r.uniform(0,6),r.uniform(0.32,0.5),cc,0.25))
    def mk(t,f,n):
        rr=random.Random(1); body=lod(o,'bd',t); ca=body.data.color_attributes.new('Col','FLOAT_COLOR','POINT'); return join([body,leafmesh('l',[(c,nn,g,s*(1 if f==1 else 1.5),q,w) for c,nn,g,s,q,w in cs if rr.random()<f])],n)
    A=mk(2200,1,'Planter_LOD0'); C=mk(300,0.4,'Planter_LOD1'); export('Planter',[A,C])
J=dict(lamp=ph_lamp,bench=ph_bench,terrace=ph_terrace,utility=lambda:ph_simple('utility_box_02','UtilityBox',(2500,400)),cart=lambda:ph_simple('CoffeeCart_01','CoffeeCart',(9000,1500)),fountain=fountain,horse=horse,parasol=parasol,kiosk=kiosk,busstop=busstop,metro=metro,bollard=bollard,litter=litter,planter=planter,
 treeA=lambda:tree('TreeA',11,9.5,0.85),treeB=lambda:tree('TreeB',23,8.2,1.0),treeC=lambda:tree('TreeC',37,10.5,0.75))
os.makedirs(out+'/../prev',exist_ok=True)
for k,f in J.items():
    if only and k not in only: continue
    try: f()
    except Exception as e:
        import traceback; print('FALLO',k); traceback.print_exc()
