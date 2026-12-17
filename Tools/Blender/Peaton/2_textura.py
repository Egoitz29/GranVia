"""Peatón, paso 2: une las piezas, reparte la UV en un solo atlas y hornea color + sombras de contacto.

blender -b --python 2_textura.py -- CARPETA   (lee base.blend, escribe unido.blend, Peaton_Color.png y Peaton_Detail.png)
Colores del traje: cambiar SUIT, TIE, SHIRT, FELT... y volver a lanzar.
"""
import bpy, bmesh, sys, math, os
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

W = sys.argv[sys.argv.index('--') + 1].rstrip('/') + '/'
SIZE = 4096
SUIT = (70, 92, 130)      # Azul del traje (sRGB)
TIE = (186, 34, 40)
SHIRT = (240, 240, 236)
HAIR = (66, 44, 31)
FELT = (46, 41, 45)
RIBBON = (20, 17, 20)
SHOES = (74, 42, 27)

bpy.ops.wm.open_mainfile(filepath=W + 'base.blend')
scene = bpy.context.scene
srgb = lambda c: np.array(c, np.float32) / 255


def lum(a):
    return a[..., :3] @ np.array([0.299, 0.587, 0.114], np.float32)


def smooth(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def image_of(obj, word=None):
    for m in obj.data.materials:
        for n in m.node_tree.nodes:
            if n.type == 'TEX_IMAGE' and n.image and (word is None or word in n.image.filepath.lower()) and 'norm' not in n.image.filepath.lower() and 'spec' not in n.image.filepath.lower():
                return n.image
    raise SystemExit(f'sin textura: {obj.name}')


def pixels(img):
    a = np.empty(img.size[0] * img.size[1] * 4, np.float32)
    img.pixels.foreach_get(a)
    return a.reshape(img.size[1], img.size[0], 4).copy()


def new_image(name, a):
    img = bpy.data.images.new(name, a.shape[1], a.shape[0], alpha=True)
    img.pixels.foreach_set(a.astype(np.float32).ravel())
    img.update()
    return img


def emission(obj, img, alpha=False):
    m = bpy.data.materials.new('hornear ' + obj.name)
    m.use_nodes = True
    t = m.node_tree
    t.nodes.clear()
    out, em, tex = t.nodes.new('ShaderNodeOutputMaterial'), t.nodes.new('ShaderNodeEmission'), t.nodes.new('ShaderNodeTexImage')
    tex.image = img
    uv = t.nodes.new('ShaderNodeUVMap')
    uv.uv_map = 'UVMap'
    t.links.new(uv.outputs[0], tex.inputs[0])
    t.links.new(tex.outputs['Color'], em.inputs[0])
    t.links.new(em.outputs[0], out.inputs[0])
    return m


def flat(name, color):
    a = np.ones((8, 8, 4), np.float32)
    a[..., :3] = srgb(color)
    return new_image(name, a)


O = bpy.data.objects
# ---------------------------------------------------------------- Traje: color nuevo, la raya y la trama del original
suit = O['traje']
a = pixels(image_of(suit))
import glob
normal_path = glob.glob(W + 'data/clothes/toigo_male_suit_3/*norm*')[0]
normal = pixels(bpy.data.images.load(normal_path))
if normal.shape != a.shape:
    ni = bpy.data.images.load(normal_path)
    ni.scale(a.shape[1], a.shape[0])
    normal = pixels(ni)
L = lum(a)
red = (a[..., 0] > a[..., 2] + 0.12) | ((a[..., 0] > 0.55) & (a[..., 0] >= a[..., 2] - 0.02) & (a[..., 1] < a[..., 0] - 0.05))
light = (L > 0.5) & ~red
dark = ~red & ~light
relief = np.clip(1 + 0.9 * ((normal[..., 0] - 0.5) + (normal[..., 1] - 0.5)), 0.6, 1.35)
base = np.median(L[dark])
weave = np.clip(1 + 2.2 * (L - base), 0.72, 1.7)
rng = np.random.default_rng(4)
grain = 1 + 0.05 * rng.standard_normal(L.shape).astype(np.float32)
out = a.copy()
out[..., :3] = np.where(dark[..., None], srgb(SUIT) * (weave * relief * grain)[..., None], out[..., :3])
shirt_shade = np.clip(L / np.median(L[light]), 0.8, 1.06) * np.clip(relief, 0.85, 1.1)
out[..., :3] = np.where(light[..., None], srgb(SHIRT) * shirt_shade[..., None], out[..., :3])
tie_shade = np.clip(0.72 + 0.55 * (L - 0.25), 0.7, 1.25) * relief
out[..., :3] = np.where(red[..., None], srgb(TIE) * tie_shade[..., None], out[..., :3])
suit_image = new_image('traje_color', np.clip(out, 0, 1))

# ---------------------------------------------------------------- Piel: pelo corto donde el original lleva el rapado, mejillas
body = O['cuerpo']
skin = pixels(image_of(body))
h, w = skin.shape[:2]
co = np.array([v.co[:] for v in body.data.vertices])
tris_uv, tris_hair = [], []
uv = body.data.uv_layers[0].data
top = O['bombin'].data.vertices
hat_base = min(v.co.z for v in top)
head = co[(co[:, 2] > hat_base - 0.22) & (abs(co[:, 0]) < 0.2)]
face_front, back = head[:, 1].min(), head[:, 1].max()
ear_x = abs(head[:, 0]).max()
mask = np.zeros((h, w), np.float32)
weight = np.zeros(len(co), np.float32)
for i, p in enumerate(co):
    if abs(p[0]) > 0.2 or p[2] < hat_base - 0.25:
        continue
    depth = (p[1] - face_front) / (back - face_front)      # 0 cara, 1 nuca
    height = p[2] - hat_base                              # respecto al ala
    nape = smooth(-0.125, -0.095, np.float32(height)) * smooth(0.60, 0.67, np.float32(depth))
    side = smooth(-0.046, -0.030, np.float32(height)) * smooth(0.455, 0.49, np.float32(depth))   # patilla
    ear = smooth(ear_x - 0.012, ear_x - 0.004, np.float32(abs(p[0]))) * (1 - smooth(0.62, 0.66, np.float32(depth)))
    crown = smooth(0.034, 0.050, np.float32(height)) * smooth(0.06, 0.12, np.float32(depth))   # bajo el sombrero
    weight[i] = max(max(nape, side) * (1 - ear), crown)
for poly in body.data.polygons:
    loops = list(poly.loop_indices)
    for k in range(1, len(loops) - 1):
        ids = (loops[0], loops[k], loops[k + 1])
        ws = [weight[body.data.loops[l].vertex_index] for l in ids]
        if max(ws) <= 0:
            continue
        q = np.array([[uv[l].uv[0] * w, uv[l].uv[1] * h] for l in ids])
        x0, y0 = np.maximum(np.floor(q.min(0)).astype(int) - 1, 0)
        x1, y1 = np.ceil(q.max(0)).astype(int) + 2
        xs, ys = np.meshgrid(np.arange(x0, min(x1, w)), np.arange(y0, min(y1, h)))
        d = (q[1, 0] - q[0, 0]) * (q[2, 1] - q[0, 1]) - (q[2, 0] - q[0, 0]) * (q[1, 1] - q[0, 1])
        if abs(d) < 1e-6:
            continue
        b1 = ((xs - q[0, 0]) * (q[2, 1] - q[0, 1]) - (q[2, 0] - q[0, 0]) * (ys - q[0, 1])) / d
        b2 = ((q[1, 0] - q[0, 0]) * (ys - q[0, 1]) - (xs - q[0, 0]) * (q[1, 1] - q[0, 1])) / d
        inside = (b1 >= -0.05) & (b2 >= -0.05) & (b1 + b2 <= 1.05)
        value = ws[0] * (1 - b1 - b2) + ws[1] * b1 + ws[2] * b2
        mask[ys[inside], xs[inside]] = np.maximum(mask[ys[inside], xs[inside]], value[inside])
noise = rng.standard_normal((h, w)).astype(np.float32)
strands = (noise + np.roll(noise, 1, 0) + np.roll(noise, 2, 0) + np.roll(noise, 3, 0)) / 2
edge = np.clip(mask + 0.16 * strands * (mask > 0.02), 0, 1)
hair = srgb(HAIR) * (1 + 0.28 * strands)[..., None]
skin[..., :3] = np.clip(skin[..., :3] * np.array([1.0, 0.97, 0.95]) * 1.02, 0, 1)
k = smooth(0.3, 0.62, edge)[..., None]
skin[..., :3] = np.clip(skin[..., :3] * (1 - k) + hair * k, 0, 1)
skin_image = new_image('piel_color', skin)
# El pelo abulta un poco.
normals = [v.normal.copy() for v in body.data.vertices]
for i, v in enumerate(body.data.vertices):
    v.co += normals[i] * (0.0055 * float(weight[i]))

shoes = pixels(image_of(O['zapatos']))
sl = lum(shoes)
shoes[..., :3] = np.clip(srgb(SHOES) * np.clip(sl / max(np.median(sl[shoes[..., 3] > 0.5]), 0.05), 0.3, 1.7)[..., None] ** 0.8, 0, 1)
brows = pixels(image_of(O['cejas']))
brow_alpha = brows[..., 3:4]
brow_image = new_image('cejas_color', brows)

# ---------------------------------------------------------------- Cejas: pintadas en la piel (sus tarjetas necesitan transparencia)
body.data.materials.clear()
body.data.materials.append(emission(body, skin_image))
eyebrow = O['cejas']
m = emission(eyebrow, brow_image)
tree = m.node_tree
mix, clear = tree.nodes.new('ShaderNodeMixShader'), tree.nodes.new('ShaderNodeBsdfTransparent')
tex = next(n for n in tree.nodes if n.type == 'TEX_IMAGE')
em = next(n for n in tree.nodes if n.type == 'EMISSION')
for link in list(em.inputs[0].links):
    tree.links.remove(link)
em.inputs[0].default_value = (*[(min(c * 1.5, 255) / 255) ** 2.2 for c in HAIR], 1)
tree.links.new(tex.outputs['Alpha'], mix.inputs[0])
tree.links.new(clear.outputs[0], mix.inputs[1])
tree.links.new(em.outputs[0], mix.inputs[2])
tree.links.new(mix.outputs[0], next(n for n in tree.nodes if n.type == 'OUTPUT_MATERIAL').inputs[0])
eyebrow.data.materials.clear()
eyebrow.data.materials.append(m)
# Ojos: el castaño del original sale rojo con la luz de la calle.
eyes = pixels(image_of(O['ojos']))
el = lum(eyes)[..., None]
iris = smooth(0.08, 0.3, eyes[..., 0:1] - eyes[..., 2:3])
eyes[..., :3] = np.clip(eyes[..., :3] * (1 - iris) + iris * el * np.array([1.55, 1.12, 0.72]) * 1.15, 0, 1)
for obj, img in ((suit, suit_image), (O['zapatos'], new_image('zapatos_color', shoes)), (O['ojos'], new_image('ojos_color', eyes))):
    obj.data.materials.clear()
    obj.data.materials.append(emission(obj, img))
hat = O['bombin']
hat.data.materials[0] = emission(hat, flat('fieltro', FELT))
hat.data.materials[1] = emission(hat, flat('cinta', RIBBON))


def activate(objs, active):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = active


# ---------------------------------------------------------------- Faldones: que sigan a las dos piernas a la vez, y el pantalón por dentro
mesh = suit.data
neighbours = [[] for _ in mesh.vertices]
for e in mesh.edges:
    neighbours[e.vertices[0]].append(e.vertices[1])
    neighbours[e.vertices[1]].append(e.vertices[0])
component = np.full(len(mesh.vertices), -1)
count = 0
for start in range(len(mesh.vertices)):
    if component[start] >= 0:
        continue
    stack = [start]
    component[start] = count
    while stack:
        for n in neighbours[stack.pop()]:
            if component[n] < 0:
                component[n] = count
                stack.append(n)
    count += 1
P3 = np.array([v.co[:] for v in mesh.vertices])
trousers = np.zeros(len(P3), bool)
for c in range(count):
    members = component == c
    if P3[members, 2].min() < 0.5:
        trousers |= members
rig = O['Esqueleto']
hip_z = rig.data.bones['mixamorig:LeftUpLeg'].head_local.z
jacket = ~trousers & (P3[:, 2] < hip_z + 0.16) & (abs(P3[:, 0]) < 0.3)
hem = P3[jacket, 2].min()
print('piezas del traje', count, 'pantalón', int(trousers.sum()), 'faldón', int(jacket.sum()), 'cadera', round(hip_z, 3), 'bajo', round(hem, 3))
groups = {n: suit.vertex_groups['mixamorig:' + n] for n in ('Hips', 'LeftUpLeg', 'RightUpLeg', 'Spine')}
for i in np.nonzero(jacket)[0]:
    z = P3[i, 2]
    t = float(smooth(hip_z + 0.06, hem, np.float32(z))) * 0.82
    up = float(smooth(hip_z + 0.04, hip_z + 0.16, np.float32(z)))
    left = float(smooth(-0.085, 0.085, np.float32(P3[i, 0])))
    old = {g.group: g.weight for g in mesh.vertices[i].groups}
    new = {groups['Hips'].index: 1 - t, groups['LeftUpLeg'].index: t * left, groups['RightUpLeg'].index: t * (1 - left)}
    for k in set(old) | set(new):
        suit.vertex_groups[k].add([int(i)], old.get(k, 0) * up + new.get(k, 0) * (1 - up), 'REPLACE')
# El pantalón, donde lo tapa la chaqueta, se mueve exactamente como el faldón: si cada uno siguiera a un hueso
# distinto, al dar la zancada el muslo atravesaba la tela. Por debajo del bajo vuelve poco a poco a su pierna.
for i in np.nonzero(trousers)[0]:
    z = P3[i, 2]
    k = float(smooth(hem - 0.13, hem - 0.005, np.float32(z)))
    if k <= 0:
        continue
    t = float(smooth(hip_z + 0.06, hem, np.float32(z))) * 0.82
    left = float(smooth(-0.085, 0.085, np.float32(P3[i, 0])))
    old = {g.group: g.weight for g in mesh.vertices[i].groups}
    new = {groups['Hips'].index: 1 - t, groups['LeftUpLeg'].index: t * left, groups['RightUpLeg'].index: t * (1 - left)}
    for g in set(old) | set(new):
        suit.vertex_groups[g].add([int(i)], old.get(g, 0) * (1 - k) + new.get(g, 0) * k, 'REPLACE')
normals3 = np.array([v.normal[:] for v in mesh.vertices])
for i in np.nonzero(trousers)[0]:      # El pantalón se mete hacia dentro donde lo tapa la chaqueta.
    inside = float(smooth(hem - 0.01, hem + 0.07, np.float32(P3[i, 2])))
    mesh.vertices[i].co -= Vector(normals3[i]) * (0.020 * inside)
bm = bmesh.new()
bm.from_mesh(mesh)
bm.verts.ensure_lookup_table()
bmesh.ops.delete(bm, geom=[f for f in bm.faces if all(trousers[v.index] for v in f.verts) and min(v.co.z for v in f.verts) > hem + 0.11], context='FACES')
bm.to_mesh(mesh)
bm.free()

# ---------------------------------------------------------------- Fuera lo que nunca se ve (boca por dentro, forros, interior de los zapatos)
visible_parts = [O[n] for n in ('cuerpo', 'traje', 'zapatos', 'ojos', 'bombin')]
points, polygons = [], []
for o in visible_parts:
    start = len(points)
    points += [v.co.copy() for v in o.data.vertices]
    polygons += [[start + i for i in p.vertices] for p in o.data.polygons]
tree = BVHTree.FromPolygons(points, polygons)
rays = []
for i in range(160):     # Espiral de Fibonacci: direcciones repartidas por la esfera.
    z = 1 - 2 * (i + 0.5) / 160
    a = i * 2.399963
    rays.append(Vector((math.sqrt(1 - z * z) * math.cos(a), math.sqrt(1 - z * z) * math.sin(a), z)))
for o in visible_parts:
    mesh = bmesh.new()
    mesh.from_mesh(o.data)
    candidates = set()
    for f in mesh.faces:
        c = f.calc_center_median() + f.normal * 0.002
        if all(d.dot(f.normal) < 0.05 or tree.ray_cast(c, d, 3.0)[0] is not None for d in rays):
            candidates.add(f)
    # Solo las que están lejos de algo visible: al andar, los bordes se mueven y asomaría el hueco.
    for ring in range(2):
        candidates = {f for f in candidates if all(g in candidates for v in f.verts for g in v.link_faces)}
    skull = mesh.faces.layers.int.get('craneo')
    hidden = [f for f in candidates if skull is None or not (f[skull] or f.calc_center_median().z > hat_base - 0.03)]   # la cabeza, entera
    print(o.name, 'caras ocultas', len(hidden), 'de', len(mesh.faces))
    bmesh.ops.delete(mesh, geom=hidden, context='FACES')
    mesh.to_mesh(o.data)
    mesh.free()

# ---------------------------------------------------------------- Unir (menos las cejas) y repartir el atlas
sources = [O[n] for n in ('cuerpo', 'traje', 'zapatos', 'ojos', 'bombin')]
importance = {'cuerpo': 1.5, 'traje': 1.0, 'zapatos': 0.8, 'ojos': 2.4, 'bombin': 0.75}
copies = []
for o in sources:
    c = o.copy()
    c.data = o.data.copy()
    scene.collection.objects.link(c)
    atlas = c.data.uv_layers.new(name='Atlas')
    c.data.uv_layers.active = atlas
    part = c.data.attributes.new('pieza', 'INT', 'FACE')
    part.data.foreach_set('value', [list(importance).index(o.name)] * len(c.data.polygons))
    copies.append(c)
    activate([c], c)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.select_all(action='SELECT')
    if o.name == 'bombin':
        bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.002)
    bpy.ops.uv.average_islands_scale()
    bpy.ops.object.mode_set(mode='OBJECT')
    # Misma densidad en todas las piezas (texel por metro), por su importancia.
    data = c.data
    area3 = sum(p.area for p in data.polygons)
    u = np.empty(len(data.loops) * 2, np.float32)
    atlas = data.uv_layers['Atlas']
    atlas.data.foreach_get('uv', u)
    u = u.reshape(-1, 2)
    area2 = 0.0
    for p in data.polygons:
        q = u[list(p.loop_indices)]
        area2 += 0.5 * abs(np.sum(q[:, 0] * np.roll(q[:, 1], -1) - np.roll(q[:, 0], -1) * q[:, 1]))
    factor = np.full(len(u), math.sqrt(area3 / max(area2, 1e-9)) * importance[o.name])
    if o.name == 'cuerpo':   # La cara, con más detalle que las manos.
        for p in data.polygons:
            if abs(p.center[0]) < 0.2:
                factor[list(p.loop_indices)] *= 1.9
    atlas.data.foreach_set('uv', (u * factor[:, None] + copies.index(c) * 20).ravel())
activate(copies, copies[0])
bpy.ops.object.join()
man = copies[0]
man.name = 'Peaton'
man.data.name = 'Peaton'
man.data.uv_layers.active = man.data.uv_layers['Atlas']
bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.select_all(action='SELECT')
bpy.ops.uv.pack_islands(rotate=True, margin_method='FRACTION', margin=0.0025)
bpy.ops.object.mode_set(mode='OBJECT')

# ---------------------------------------------------------------- Hornear
scene.render.engine = 'CYCLES'
scene.cycles.device = 'CPU'
scene.view_settings.view_transform = 'Standard'


def bake(kind, samples, name, **options):
    img = bpy.data.images.new(name, SIZE, SIZE, alpha=True, float_buffer=False)
    for m in man.data.materials:
        node = m.node_tree.nodes.get('destino') or m.node_tree.nodes.new('ShaderNodeTexImage')
        node.name = 'destino'
        node.image = img
        m.node_tree.nodes.active = node
    scene.cycles.samples = samples
    man.data.uv_layers.active = man.data.uv_layers['Atlas']
    bpy.ops.object.bake(type=kind, margin=8, use_clear=options.pop('use_clear', True), **options)
    return pixels(img)


for o in sources:
    o.hide_render = True
activate([man], man)
eyebrow.hide_render = True
color = bake('EMIT', 4, 'color')
world = bpy.data.worlds.new('blanco')
scene.world = world
world.light_settings.distance = 0.16
ao = bake('AO', 64, 'ao')[..., :1]
world.light_settings.distance = 0.018      # Rendijas: solapas, bolsillos, cuello, dedos.
crease = bake('AO', 48, 'rendijas')[..., :1]
world.light_settings.distance = 0.16
# La piel y el pelo, también sin el sombrero: el muerto lo pierde y debajo no debe quedar una mancha negra.
everyone, bare = man, man.copy()
bare.data = man.data.copy()
scene.collection.objects.link(bare)
bm = bmesh.new()
bm.from_mesh(bare.data)
layer = bm.faces.layers.int['pieza']
bmesh.ops.delete(bm, geom=[f for f in bm.faces if f[layer] != 0], context='FACES')
bm.to_mesh(bare.data)
bm.free()
man.hide_render = True
man = bare
activate([man], man)
ao = np.maximum(ao, bake('AO', 64, 'ao sin sombrero')[..., :1] * 0.82)
man = everyone
man.hide_render = False
bpy.data.objects.remove(bare)
activate([man], man)
# Cejas: las tarjetas sobre la cara, con lo de debajo como fondo.
for m in man.data.materials:
    if 'cuerpo' in m.name:
        pass
eyebrow.hide_render = False
man_only = man.copy()
man_only.data = man.data.copy()
scene.collection.objects.link(man_only)
man_only.name = 'fondo'
bm = bmesh.new()      # Sin sombrero: el ala está tan cerca de la frente que se colaría en el horneado.
bm.from_mesh(man_only.data)
layer = bm.faces.layers.int['pieza']
bmesh.ops.delete(bm, geom=[f for f in bm.faces if f[layer] == 4], context='FACES')
bm.to_mesh(man_only.data)
bm.free()
for i, m in enumerate(man_only.data.materials):
    man_only.data.materials[i] = m.copy()
activate([man_only, eyebrow, man], man)
with_brows = bake('EMIT', 8, 'con cejas', use_selected_to_active=True, cage_extrusion=0.008, max_ray_distance=0.02)
bpy.data.objects.remove(man_only)
# Solo se aceptan cambios en la zona de las cejas.
index = list(importance).index('cuerpo')
diff = np.abs(with_brows[..., :3] - color[..., :3]).max(-1)
zone = np.zeros((SIZE, SIZE), bool)
brow_co = np.array([v.co[:] for v in eyebrow.data.vertices])
lo, hi = brow_co.min(0) - 0.006, brow_co.max(0) + 0.006
uvs = man.data.uv_layers['Atlas'].data
for p in man.data.polygons:
    c = p.center
    if all(lo[i] - 0.006 <= c[i] <= hi[i] + 0.006 for i in range(3)) and man.data.attributes['pieza'].data[p.index].value == index:
        q = np.array([uvs[l].uv[:] for l in p.loop_indices]) * SIZE
        x0, y0 = np.floor(q.min(0)).astype(int) - 1
        x1, y1 = np.ceil(q.max(0)).astype(int) + 1
        zone[y0:y1, x0:x1] = True
color[..., :3] = np.where(zone[..., None] & (with_brows[..., 3:4] > 0.5), with_brows[..., :3], color[..., :3])
print('cejas: texeles', int((zone & (diff > 0.05)).sum()))
exec(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'relieve.py'), encoding='utf8').read())
shade = (0.42 + 0.58 * np.clip(ao, 0, 1) ** 0.8) * (0.62 + 0.38 * np.clip(crease, 0, 1)) * cavity[..., None]
final = np.clip(color[..., :3] * shade, 0, 1)


def fill(colors, known):
    """Rellena los huecos del atlas con los colores de alrededor: de lejos, los mipmaps no meten negro."""
    if colors.shape[0] == 1:
        return colors
    n = colors.shape[0] // 2
    weight = known.reshape(n, 2, n, 2).sum((1, 3))
    small = (colors * known[..., None]).reshape(n, 2, n, 2, 3).sum((1, 3)) / np.maximum(weight, 1e-6)[..., None]
    small = fill(small, np.minimum(weight, 1.0))
    return np.where(known[..., None] > 0, colors, np.repeat(np.repeat(small, 2, 0), 2, 1))


final = fill(final.astype(np.float32), (color[..., 3] > 0.5).astype(np.float32))
out = np.ones((SIZE, SIZE, 4), np.float32)
out[..., :3] = final
img = new_image('Peaton_Color', out)
img.filepath_raw = W + 'Peaton_Color.png'
img.file_format = 'PNG'
img.save()

# ---------------------------------------------------------------- Queda una malla, una UV y un material
for o in sources + [eyebrow]:
    bpy.data.objects.remove(o)
man.data.uv_layers.remove(man.data.uv_layers['UVMap'])
man.data.materials.clear()
m = bpy.data.materials.new('Peaton')
m.use_nodes = True
tex = m.node_tree.nodes.new('ShaderNodeTexImage')
tex.image = bpy.data.images.load(W + 'Peaton_Color.png')
bsdf = m.node_tree.nodes['Principled BSDF']
bsdf.inputs['Roughness'].default_value = 0.75
m.node_tree.links.new(tex.outputs[0], bsdf.inputs['Base Color'])
man.data.materials.append(m)
for p in man.data.polygons:
    p.material_index = 0
bpy.ops.outliner.orphans_purge(do_recursive=True)
bpy.ops.wm.save_as_mainfile(filepath=W + 'unido.blend')
