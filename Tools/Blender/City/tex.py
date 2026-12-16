# Empaqueta las texturas ARM (ao, rough, metal) como mascara URP (R metal, G ao, A suavidad) y pinta el atlas de hojas.
import bpy,sys,os,shutil,math
import numpy as np
a=sys.argv[sys.argv.index('--')+1:]; dl,out=a
def load(p):
    im=bpy.data.images.load(p); im.colorspace_settings.name='Non-Color'; w,h=im.size
    px=np.empty(w*h*4,np.float32); im.pixels.foreach_get(px); bpy.data.images.remove(im); return px.reshape(h,w,4)
def save(p,px):
    h,w=px.shape[:2]; im=bpy.data.images.new('t',w,h,alpha=True); im.colorspace_settings.name='Non-Color'; im.alpha_mode='CHANNEL_PACKED'
    im.pixels.foreach_set(px.astype(np.float32).ravel()); im.filepath_raw=p; im.file_format='PNG'; im.save(); bpy.data.images.remove(im)
def pack(src,dst):
    s=load(src); o=np.zeros_like(s); o[...,0]=s[...,2]; o[...,1]=s[...,0]; o[...,3]=1-s[...,1]; save(dst,o)
T=out+'/Textures'
for f in sorted(os.listdir(dl+'/tex')):
    n=f[:-4]
    if n.endswith('_arm'): pack(f'{dl}/tex/{f}',f'{T}/{n[:-4]}_Mask.png')
    elif n.endswith('_Diffuse'): shutil.copy(f'{dl}/tex/{f}',f'{T}/{n[:-8]}_Color.jpg')
    elif n.endswith('_nor_gl'): shutil.copy(f'{dl}/tex/{f}',f'{T}/{n[:-7]}_Normal.jpg')
use=['gothic_statue','horse_statue_01','outdoor_table_chair_set_01','planter_box_01','street_lamp_01','utility_box_02','modular_street_seating','water_manhole_cover','CoffeeCart_01','jacaranda_tree']
for m in use:
    for f in sorted(os.listdir(f'{dl}/{m}/textures')):
        if 'connectors' in f or 'leaves' in f or 'branches' in f: continue
        n=f.replace('_1k.jpg','')
        if n.endswith('_arm'): pack(f'{dl}/{m}/textures/{f}',f'{T}/{n[:-4]}_Mask.png')
        elif n.endswith('_diff'): shutil.copy(f'{dl}/{m}/textures/{f}',f'{T}/{n[:-5]}_Color.jpg')
        elif n.endswith('_nor_gl'): shutil.copy(f'{dl}/{m}/textures/{f}',f'{T}/{n[:-7]}_Normal.jpg')
# Atlas de hojas: 2x2 ramilletes de platano de sombra (hoja de 5 lobulos).
rng=np.random.default_rng(5); N=1024; H=N//2
img=np.zeros((N,N,4),np.float32); img[...,:3]=(0.20,0.27,0.09)
def leaf(cx,cy,r,rot,col,ox,oy):
    x0,x1=int(max(0,cx-r*1.1)),int(min(H,cx+r*1.1)); y0,y1=int(max(0,cy-r*1.1)),int(min(H,cy+r*1.1))
    if x1<=x0 or y1<=y0: return
    yy,xx=np.mgrid[y0:y1,x0:x1]; dx=(xx-cx)/r; dy=(yy-cy)/r
    c,s=math.cos(rot),math.sin(rot); u=dx*c+dy*s; v=-dx*s+dy*c
    th=np.arctan2(u,v); rad=np.hypot(u,v)
    lob=np.abs(np.cos(th*2.5*0.8))  # lobulos
    edge=0.42+0.5*lob**0.8*(0.65+0.35*np.cos(th)) + 0.03*np.sin(th*23)
    m=rad<edge
    vein=np.zeros_like(rad)
    for k in (-1.256*1.0,-0.0,1.256,2.3,-2.3):
        d=np.abs(np.sin(th-k))*rad; vein=np.maximum(vein,((d<0.018)&(np.cos(th-k)>0)).astype(np.float32))
    sh=0.82+0.3*(1-rad)+0.12*np.sign(np.sin(th*2.5))*0.5
    tile=img[oy+y0:oy+y1,ox+x0:ox+x1]
    cc=np.array(col)[None,None,:]*sh[...,None]; cc=cc*(1-0.0*vein[...,None])+vein[...,None]*0.07
    tile[m,:3]=np.clip(cc,0,1)[m]; tile[m,3]=1
for q in range(4):
    ox,oy=(q%2)*H,(q//2)*H
    layers=34 if q<3 else 22
    for i in range(layers):
        t=i/layers; a=rng.uniform(0,2*math.pi); R=H*0.36*math.sqrt(rng.uniform(0,1))*(1.1-0.45*t)
        g=rng.uniform(-1,1); b=0.55+0.5*t
        col=((0.33+0.07*g)*b,(0.45+0.05*g)*b,(0.13+0.03*g)*b)
        leaf(H/2+R*math.cos(a),H/2+R*math.sin(a),H*rng.uniform(0.10,0.145),rng.uniform(0,2*math.pi),col,ox,oy)
save(f'{T}/Leaves_Color.png',img)
