"""Peatón, paso 1: el señor del bombín. Cuerpo, traje y zapatos de MakeHuman (CC0) con MPFB2; bombín propio.

Uso (ver README.md):  blender -b --python 1_personaje.py -- CARPETA
CARPETA contiene data/ (paquetes de MakeHuman descomprimidos) y recibe base.blend.
"""
import bpy, bmesh, sys, glob, math, importlib, os
import numpy as np
from mathutils import Vector, Matrix

W = sys.argv[sys.argv.index('--') + 1].rstrip('/') + '/'
D = W + 'data/'
for o in list(bpy.data.objects):
    bpy.data.objects.remove(o)
mpfb = [k for k in sys.modules if k.endswith('.mpfb')][0]
HS = importlib.import_module(mpfb + '.services.humanservice').HumanService
TS = importlib.import_module(mpfb + '.services.targetservice').TargetService


def asset(kind, name, ext='mhclo'):
    return glob.glob(f'{D}{kind}/{name}/*.{ext}')[0]


# ---------------------------------------------------------------- Cuerpo
macro = TS.get_default_macro_info_dict()
macro.update(gender=1.0, age=0.66, muscle=0.48, weight=0.60, proportions=0.55, height=0.56)
macro['race'] = {'asian': 0.0, 'caucasian': 1.0, 'african': 0.0}
body = HS.create_human(macro_detail_dict=macro)
HS.set_character_skin(asset('skins', 'middleage_caucasian_male', 'mhmat'), body, skin_type='GAMEENGINE')
rig = HS.add_builtin_rig(body, 'mixamo')
parts = {'cuerpo': body}
for key, kind, name, kind_name in (
        ('traje', 'clothes', 'toigo_male_suit_3', 'Clothes'),
        ('zapatos', 'clothes', 'shoes01', 'Clothes'),
        ('ojos', 'eyes', 'low-poly', 'Eyes'),
        ('cejas', 'eyebrows', 'eyebrow001', 'Eyebrows')):
    parts[key] = HS.add_mhclo_asset(asset(kind, name), body, asset_type=kind_name, subdiv_levels=0, material_type='GAMEENGINE')


def activate(obj):
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj


# ---------------------------------------------------------------- Pose en T (la de reposo de las animaciones)
bpy.context.view_layer.update()
activate(rig)
bpy.ops.object.mode_set(mode='POSE')
for side, sign in (('Left', 1), ('Right', -1)):
    for bone, next_bone in (('Arm', 'ForeArm'), ('ForeArm', 'Hand'), ('Hand', 'HandMiddle1')):
        pose = next(p for p in rig.pose.bones if p.name.split(':')[-1] == side + bone)
        child = next(p for p in rig.pose.bones if p.name.split(':')[-1] == side + next_bone)
        direction = (child.head - pose.head).normalized()
        turn = direction.rotation_difference(Vector((sign, 0, 0))).to_matrix().to_4x4()
        pose.matrix = Matrix.Translation(pose.head) @ turn @ Matrix.Translation(-pose.head) @ pose.matrix
        bpy.context.view_layer.update()
    for bone, next_bone in (('UpLeg', 'Leg'), ('Leg', 'Foot')):
        pose = next(p for p in rig.pose.bones if p.name.split(':')[-1] == side + bone)
        child = next(p for p in rig.pose.bones if p.name.split(':')[-1] == side + next_bone)
        d = child.head - pose.head
        turn = d.normalized().rotation_difference(Vector((0, d.y, d.z)).normalized()).to_matrix().to_4x4()
        pose.matrix = Matrix.Translation(pose.head) @ turn @ Matrix.Translation(-pose.head) @ pose.matrix
        bpy.context.view_layer.update()
bpy.ops.object.mode_set(mode='OBJECT')

# Mallas definitivas: formas, máscaras y pose aplicadas.
graph = bpy.context.evaluated_depsgraph_get()
for key, obj in parts.items():
    evaluated = obj.evaluated_get(graph)
    mesh = bpy.data.meshes.new_from_object(evaluated, preserve_all_data_layers=True, depsgraph=graph)
    mesh.transform(obj.matrix_world)
    new = bpy.data.objects.new(key, mesh)
    bpy.context.scene.collection.objects.link(new)
    for group in obj.vertex_groups:
        if group.name not in new.vertex_groups:
            new.vertex_groups.new(name=group.name)
    parts[key] = new
activate(rig)
bpy.ops.object.mode_set(mode='POSE')
bpy.ops.pose.armature_apply(selected=False)
bpy.ops.object.mode_set(mode='OBJECT')
keep = set(parts.values()) | {rig}
for obj in list(bpy.data.objects):
    if obj not in keep:
        bpy.data.objects.remove(obj)
rig.name = 'Esqueleto'
for bone in rig.data.bones:
    bone.name = 'mixamorig:' + bone.name.split(':')[-1]
for obj in parts.values():
    for group in obj.vertex_groups:
        short = 'mixamorig:' + group.name.split(':')[-1]
        if short in rig.data.bones:
            group.name = short
    for group in list(obj.vertex_groups):
        if group.name not in rig.data.bones:
            obj.vertex_groups.remove(group)

# ---------------------------------------------------------------- Solo la piel que se ve: cabeza, cuello y manos
body = parts['cuerpo']
bones = rig.data.bones
neck = bones['mixamorig:Neck'].head_local.z
wrist = abs(bones['mixamorig:LeftHand'].head_local.x)
mesh = bmesh.new()
mesh.from_mesh(body.data)
mesh.faces.ensure_lookup_table()
doomed = [f for f in mesh.faces if not (
    f.calc_center_median().z > neck - 0.05 and abs(f.calc_center_median().x) < 0.16 or abs(f.calc_center_median().x) > wrist - 0.05)]
bmesh.ops.delete(mesh, geom=doomed, context='FACES')
mesh.to_mesh(body.data)
mesh.free()

# ---------------------------------------------------------------- Bombín: perfil de revolución con el ala curvada
head = np.array([v.co[:] for v in body.data.vertices if v.co.z > neck + 0.12 and abs(v.co.x) < 0.2])
top = head[:, 2].max()
band = head[(head[:, 2] > top - 0.095) & (head[:, 2] < top - 0.06)]
cx, cy = 0.0, (band[:, 1].min() + band[:, 1].max()) / 2
rx, ry = (band[:, 0].max() - band[:, 0].min()) / 2 + 0.007, (band[:, 1].max() - band[:, 1].min()) / 2 + 0.007
base = top - 0.087
print('cabeza', top, 'radio', rx, ry, 'base', base)
profile = [  # (radio añadido al de la cabeza, altura, es cinta)
    (-0.012, 0.002), (0.0, 0.000), (0.030, -0.003), (0.047, 0.004), (0.054, 0.016), (0.051, 0.0195), (0.044, 0.010),
    (0.028, 0.004), (0.0065, 0.005), (0.0062, 0.028), (0.004, 0.0295), (0.003, 0.050), (0.0005, 0.072), (-0.007, 0.092),
    (-0.021, 0.108), (-0.041, 0.1185), (-0.064, 0.1235)]
# La copa, redondeada: puntos intermedios con una curva que pasa por los del perfil.
crown = profile[11:]
curve = []
for i in range(len(crown) - 1):
    p0, p1, p2, p3 = (np.array(crown[min(max(i + k, 0), len(crown) - 1)]) for k in (-1, 0, 1, 2))
    for t in (0.0, 0.5):
        curve.append(tuple(0.5 * (2 * p1 + (p2 - p0) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (3 * p1 - p0 - 3 * p2 + p3) * t ** 3)))
profile = profile[:11] + curve + [crown[-1]]
segments = 44
verts, faces, uvs = [], [], []
for i, (r, h) in enumerate(profile):
    for s in range(segments):
        a = 2 * math.pi * s / segments
        # El ala se levanta a los lados y baja delante y detrás.
        lift = 0.010 * max(0.0, (r - 0.02) / 0.034) * abs(math.cos(a)) ** 2 if i < 8 else 0.0
        verts.append((cx + (rx + r) * math.cos(a), cy + (ry + r) * math.sin(a), base + h + lift))
verts.append((cx, cy, base + 0.1245))
for i in range(len(profile) - 1):
    for s in range(segments):
        t = (s + 1) % segments
        faces.append((i * segments + s, i * segments + t, (i + 1) * segments + t, (i + 1) * segments + s))
        v0, v1 = i / len(profile), (i + 1) / len(profile)
        uvs += [(s / segments, v0), ((s + 1) / segments, v0), ((s + 1) / segments, v1), (s / segments, v1)]
last = (len(profile) - 1) * segments
for s in range(segments):
    faces.append((last + s, last + (s + 1) % segments, len(verts) - 1))
    uvs += [(s / segments, 0.94), ((s + 1) / segments, 0.94), ((s + 0.5) / segments, 1.0)]
hat_mesh = bpy.data.meshes.new('bombin')
hat_mesh.from_pydata(verts, [], faces)
hat_mesh.uv_layers.new(name='UVMap').data.foreach_set('uv', np.array(uvs, np.float32).ravel())
hat = bpy.data.objects.new('bombin', hat_mesh)
bpy.context.scene.collection.objects.link(hat)
# Ligeramente ladeado hacia la frente.
pivot = Vector((cx, cy, base))
hat_mesh.transform(Matrix.Translation(pivot) @ Matrix.Rotation(math.radians(1.5), 4, 'X') @ Matrix.Translation(-pivot))
hat.vertex_groups.new(name='mixamorig:Head').add(range(len(verts)), 1.0, 'REPLACE')
felt = bpy.data.materials.new('Fieltro')
felt.use_nodes = True
ribbon = bpy.data.materials.new('Cinta')
ribbon.use_nodes = True
hat_mesh.materials.append(felt)
hat_mesh.materials.append(ribbon)
for f, polygon in enumerate(hat_mesh.polygons):
    polygon.use_smooth = True
    polygon.material_index = 1 if f // segments in (8, 9) else 0
# El cráneo que tapa el sombrero se marca: solo lo lleva el muerto, que lo pierde al caer.
skull = body.data.attributes.new('craneo', 'INT', 'FACE')
skull.data.foreach_set('value', [int(p.center[2] > base + 0.028) for p in body.data.polygons])

for obj in list(parts.values()) + [hat]:
    obj.parent = rig
    obj.modifiers.new('Esqueleto', 'ARMATURE').object = rig
    for p in obj.data.polygons:
        p.use_smooth = True
    print(obj.name, len(obj.data.vertices), sum(len(p.vertices) - 2 for p in obj.data.polygons), [m.name for m in obj.data.materials],
          [u.name for u in obj.data.uv_layers], len(obj.vertex_groups))
bpy.ops.wm.save_as_mainfile(filepath=W + 'base.blend')
