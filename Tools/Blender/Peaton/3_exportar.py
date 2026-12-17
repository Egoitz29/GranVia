"""Peatón, paso 3: niveles de detalle, animaciones pasadas a su esqueleto y FBX para Unity.

blender -b --python 3_exportar.py -- CARPETA PROYECTO
Lee unido.blend y los FBX de animación que ya estaban en Art/Characters. Escribe Art/Characters/Peaton/.
"""
import bpy, bmesh, sys, os, math, shutil
import numpy as np
from mathutils import Matrix, Vector, Quaternion
from mathutils.bvhtree import BVHTree

W, PROJECT = [a.rstrip('/') + '/' for a in sys.argv[sys.argv.index('--') + 1:][:2]]
SOURCE = PROJECT + 'Assets/_Project/Art/Characters/'
OUT = SOURCE + 'Peaton/'
LEVELS = (('Cerca', 17000), ('Medio', 3600), ('Lejos', 0))     # Lejos se construye aparte (silueta)
CLIPS = (('Peaton', 'Walking.fbx'), ('Peaton_Death1', 'Dying.fbx'), ('Peaton_Death2', 'Falling Back Death.fbx'),
         ('Peaton_Death3', 'Two Handed Sword Death.fbx'))
os.makedirs(OUT, exist_ok=True)

bpy.ops.wm.open_mainfile(filepath=W + 'unido.blend')
scene = bpy.context.scene
scene.render.fps = 30
rig, man = bpy.data.objects['Esqueleto'], bpy.data.objects['Peaton']
rig.name = 'Armature'


def activate(objs, active):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = active


def triangles(mesh):
    return sum(len(p.vertices) - 2 for p in mesh.polygons)


# ---------------------------------------------------------------- Niveles de detalle
def silhouette():
    """El peatón de lejos (unos 400 triángulos): tubos alrededor de los huesos, medidos sobre el cuerpo de verdad.

    Reducir la malla completa a ese tamaño la rompía (mangas pegadas al cuerpo, sombrero en punta).
    """
    mesh = man.data
    names = {g.index: g.name.split(':')[-1] for g in man.vertex_groups}
    piece = [v.value for v in mesh.attributes['pieza'].data]          # 0 piel, 1 traje, 2 zapatos, 3 ojos, 4 bombín
    main = [names[max(v.groups, key=lambda g: g.weight).group] if v.groups else 'Hips' for v in mesh.vertices]
    co = [v.co.copy() for v in mesh.vertices]
    joint = {b.name.split(':')[-1]: b.head_local.copy() for b in rig.data.bones}

    image = bpy.data.images.load(W + 'Peaton_Color.png', check_existing=True)
    size = image.size[0]
    texture = np.empty(size * size * 4, np.float32)
    image.pixels.foreach_get(texture)
    texture = texture.reshape(size, size, 4)
    uv = mesh.uv_layers[0].data
    face_uv = [sum((uv[l].uv for l in p.loop_indices), Vector((0, 0))) / len(p.loop_indices) for p in mesh.polygons]
    face_color = [texture[min(int(c.y * size), size - 1), min(int(c.x * size), size - 1), :3] for c in face_uv]
    # Pocos colores: los vértices solo se duplican donde cambia.
    palette = {'traje': (78, 98, 132), 'camisa': (225, 225, 220), 'corbata': (180, 34, 40), 'piel': (226, 170, 140), 'pelo': (60, 40, 28),
               'zapato': (70, 45, 34), 'bombin': (44, 39, 43)}
    allowed = {0: ('piel', 'pelo'), 1: ('traje', 'camisa', 'corbata'), 2: ('zapato',), 3: ('piel',), 4: ('bombin',)}
    # El color de cada zona es la media de lo que se ve de cerca: así no cambia al pasar de un nivel a otro.
    sums = {key: np.zeros(4) for key in palette}
    for p in mesh.polygons:
        if p.area < 2e-5:
            continue
        key = min(allowed[piece[p.index]], key=lambda k: float(np.abs(face_color[p.index] - np.array(palette[k]) / 255).sum()))
        sums[key] += np.append(face_color[p.index] * p.area, p.area)
    sums['corbata'] = np.append(np.array([0.62, 0.10, 0.13]) , 1.0)      # Pocas caras: se mezclaría con la sombra del traje.
    palette = {key: tuple(value[:3] / max(value[3], 1e-9) * 255) for key, value in sums.items()}
    spot = {}
    for key, color in palette.items():
        best = None
        for p in mesh.polygons:
            if key not in allowed[piece[p.index]] or p.area < 2e-5:
                continue
            error = float(np.abs(face_color[p.index] - np.array(color) / 255).sum())
            if best is None or error < best[0]:
                best = (error, p.index)
        spot[key] = face_uv[best[1]].copy()
        print('  color lejano', key, np.round(face_color[best[1]] * 255), 'error', round(best[0], 2))

    def tree(bones, pieces):
        faces = [p.index for p in mesh.polygons if piece[p.index] in pieces and main[p.vertices[0]] in bones]
        return BVHTree.FromPolygons(co, [list(mesh.polygons[f].vertices) for f in faces]), faces

    verts, polys, keys = [], [], []

    def color_at(group, point):
        bvh, faces = group
        f = faces[bvh.find_nearest(point)[2]]
        if piece[f] == 0 and point.y < joint['Head'].y - 0.01:
            return 'piel'      # Ni la boca ni las cejas cuentan como pelo.
        return min(allowed[piece[f]], key=lambda k: float(np.abs(face_color[f] - np.array(palette[k]) / 255).sum()))

    def tube(group, centers, axis_u, axis_v, sides, limit, close=(True, True), fixed=None):
        rings = []
        for c in centers:
            ring = []
            for i in range(sides):
                a = 2 * math.pi * (i + 0.5) / sides
                d = axis_u * math.cos(a) + axis_v * math.sin(a)
                # Desde fuera hacia dentro: la capa exterior.
                hit = group[0].ray_cast(c + d * limit, -d, limit)[0]
                if hit is None:
                    near = group[0].find_nearest(c + d * limit * 0.5)[0]
                    hit = c + d * max((near - c).dot(d), 0.02)
                ring.append(len(verts))
                verts.append(hit)
            rings.append(ring)
        for a, b in zip(rings, rings[1:]):
            for i in range(sides):
                f = (a[i], a[(i + 1) % sides], b[(i + 1) % sides], b[i])
                polys.append(f)
                keys.append(fixed or color_at(group, sum((verts[k] for k in f), Vector()) / 4))
        for wanted, ring in zip(close, (rings[0], rings[-1])):
            if wanted:
                polys.append(tuple(ring))
                keys.append(fixed or keys[-1])

    X, Y, Z = Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1))
    everything = set(names.values())
    torso = tree({'Hips', 'Spine', 'Spine1', 'Spine2', 'LeftShoulder', 'RightShoulder', 'Neck', 'LeftUpLeg', 'RightUpLeg'}, {1})
    neck_z, hip_z = joint['Neck'].z, joint['LeftUpLeg'].z
    cy = joint['Spine1'].y
    tube(torso, [Vector((0, cy, z)) for z in (hip_z - 0.125, hip_z + 0.10, hip_z + 0.26, neck_z - 0.16, neck_z - 0.07)] + [Vector((0, joint['Neck'].y, neck_z + 0.015))],
         X, Y, 12, 0.24, (True, True), 'traje')
    skin_group = tree({'Head', 'Neck'}, {0})
    # Pechera y corbata: dos triángulos justo delante del pecho.
    front = lambda x, z: (torso[0].ray_cast(Vector((x, cy - 0.5, z)), Y)[0] or Vector((x, cy - 0.12, z))) + Vector((0, -0.018, 0))
    for key, shape, forward in (('camisa', ((-0.062, neck_z + 0.005), (0.062, neck_z + 0.005), (0, neck_z - 0.22)), 0.0),
                                ('corbata', ((-0.018, neck_z - 0.01), (0.018, neck_z - 0.01), (0.026, neck_z - 0.14), (0, neck_z - 0.20), (-0.026, neck_z - 0.14)), 0.022)):
        start = len(verts)
        verts.extend(front(x, z) + Vector((0, -forward, 0)) for x, z in shape)
        polys.append(tuple(range(start, start + len(shape))))
        keys.append(key)
    hat_co = np.array([co[v][:] for p in mesh.polygons if piece[p.index] == 4 for v in p.vertices])
    lo, hi = hat_co.min(0), hat_co.max(0)
    chin = joint['Head'].z
    tube(skin_group, [Vector((0, joint['Neck'].y, neck_z)), Vector((0, (lo[1] + hi[1]) / 2, chin + 0.02)),
                      Vector((0, (lo[1] + hi[1]) / 2, (chin + lo[2]) / 2 + 0.02)), Vector((0, (lo[1] + hi[1]) / 2, lo[2] + 0.012))], X, Y, 8, 0.2, (False, False))
    for side in ('Left', 'Right'):
        leg = tree({side + 'UpLeg', side + 'Leg', side + 'Foot', 'Hips'}, {1})
        a, b, c = joint[side + 'UpLeg'], joint[side + 'Leg'], joint[side + 'Foot']
        tube(leg, [a.lerp(b, 0.22), b, b.lerp(c, 0.55), c + Vector((0, 0, -0.01))], X, Y, 6, 0.115, (True, True), 'traje')
        arm = tree({side + 'Arm', side + 'ForeArm', side + 'Shoulder', side + 'Hand'}, {1})
        a, b, c = joint[side + 'Arm'], joint[side + 'ForeArm'], joint[side + 'Hand']
        inner = Vector((a.x * 0.62, a.y, a.z - 0.015))     # Entra en el pecho: al bajar el brazo no se abre el hombro.
        tube(arm, [inner, a, b, c], Y, Z, 6, 0.10, (True, True), 'traje')
        sign = 1 if side == 'Left' else -1
        hand = [co[v] for p in mesh.polygons if piece[p.index] == 0 for v in p.vertices if main[v].startswith(side + 'Hand')]
        shoe = [co[v] for p in mesh.polygons if piece[p.index] == 2 for v in p.vertices if co[v].x * sign > 0 and co[v].z < 0.105]
        for cloud, key, squeeze in ((hand, 'piel', 0.8), (shoe, 'zapato', 1.0)):
            q = np.array([v[:] for v in cloud])
            l, h = q.min(0), q.max(0)
            m = (l + h) / 2
            start = len(verts)
            if key == 'zapato':     # Suela entera; arriba, solo el talón.
                heel = l[1] + (h[1] - l[1]) * 0.45
                for x in (l[0], h[0]):
                    verts.extend([Vector((x, l[1], l[2])), Vector((x, h[1], l[2])), Vector((x, h[1], h[2])), Vector((x, heel, h[2])), Vector((x, l[1], l[2] + 0.045))])
                n = 5
            else:
                for x in (l[0], h[0]):
                    verts.extend([Vector((x, m[1] + sy * (h[1] - l[1]) / 2 * squeeze, m[2] + sz * (h[2] - l[2]) / 2 * squeeze)) for sy, sz in ((-1, -1), (1, -1), (1, 1), (-1, 1))])
                n = 4
            polys.append(tuple(start + i for i in range(n)))
            polys.append(tuple(start + n + i for i in range(n)))
            polys.extend((start + i, start + (i + 1) % n, start + n + (i + 1) % n, start + n + i) for i in range(n))
            keys.extend([key] * (n + 2))
    center, half, height = (lo + hi) / 2, (hi - lo) / 2, hi[2] - lo[2]
    start, sides = len(verts), 9
    rings = ((1.0, 0.14), (0.64, 0.10), (0.63, 0.62), (0.40, 0.95))
    for r, h in rings:
        for i in range(sides):
            a = 2 * math.pi * i / sides
            verts.append(Vector((center[0] + half[0] * r * math.cos(a), center[1] + half[1] * r * math.sin(a), lo[2] + height * h)))
    for k in range(len(rings) - 1):
        polys.extend((start + k * sides + i, start + k * sides + (i + 1) % sides, start + (k + 1) * sides + (i + 1) % sides, start + (k + 1) * sides + i) for i in range(sides))
    polys.append(tuple(start + 3 * sides + i for i in range(sides)))
    polys.append(tuple(start + i for i in range(sides)))
    keys.extend(['bombin'] * (3 * sides + 2))

    data = bpy.data.meshes.new('Lejos')
    data.from_pydata([v[:] for v in verts], [], polys)
    layer = data.uv_layers.new(name=mesh.uv_layers[0].name)
    for p, key in zip(data.polygons, keys):
        for l in p.loop_indices:
            layer.data[l].uv = spot[key]
        p.use_smooth = True
    data.materials.append(mesh.materials[0])
    o = bpy.data.objects.new('Lejos', data)
    scene.collection.objects.link(o)
    # Pesos: los del punto más cercano del cuerpo.
    for g in man.vertex_groups:
        o.vertex_groups.new(name=g.name)
    whole = BVHTree.FromPolygons(co, [list(p.vertices) for p in mesh.polygons])
    for i, v in enumerate(verts):
        f = mesh.polygons[whole.find_nearest(v)[2]]
        near = min(f.vertices, key=lambda k: (co[k] - v).length)
        for g in mesh.vertices[near].groups:
            o.vertex_groups[g.group].add([i], g.weight, 'REPLACE')
    activate([o], o)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.mesh.quads_convert_to_tris()
    bpy.ops.mesh.normals_make_consistent(inside=False)
    bpy.ops.object.mode_set(mode='OBJECT')
    bm = bmesh.new()      # Las piezas planas de la pechera, mirando hacia delante.
    bm.from_mesh(o.data)
    bm.normal_update()
    tie_uvs = (spot['camisa'], spot['corbata'])
    uv_layer = bm.loops.layers.uv.active
    flat_faces = [f for f in bm.faces if any((f.loops[0][uv_layer].uv - u).length < 1e-5 for u in tie_uvs) and f.normal.y > 0.3
                  and f.calc_center_median().y < cy]
    bmesh.ops.reverse_faces(bm, faces=flat_faces)
    bm.to_mesh(o.data)
    bm.free()
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.object.mode_set(mode='OBJECT')
    return o


def without(name, unwanted):
    """Copia del peatón sin las caras que cumplen unwanted(pieza, cráneo)."""
    o = man.copy()
    o.data = man.data.copy()
    o.name = o.data.name = name
    scene.collection.objects.link(o)
    bm = bmesh.new()
    bm.from_mesh(o.data)
    piece, skull = bm.faces.layers.int['pieza'], bm.faces.layers.int['craneo']
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if unwanted(f[piece], f[skull])], context='FACES')
    bm.to_mesh(o.data)
    bm.free()
    return o


def seam_vertices(mesh):
    """Vértices donde se corta la UV del traje: ahí van pintadas las costuras."""
    uv = mesh.uv_layers[0].data
    piece = mesh.attributes['pieza'].data
    first, seams = {}, set()
    for p in mesh.polygons:
        if piece[p.index].value != 1:
            continue
        loops = list(p.loop_indices)
        for a, b in zip(loops, loops[1:] + loops[:1]):
            va, vb = mesh.loops[a].vertex_index, mesh.loops[b].vertex_index
            ends = {va: uv[a].uv.copy(), vb: uv[b].uv.copy()}
            key = (min(va, vb), max(va, vb))
            if key not in first:
                first[key] = ends
            elif any((first[key][v] - ends[v]).length > 1e-5 for v in key):
                seams.update(key)
    return sorted(seams)


# El muerto (ragdoll) va con la cabeza descubierta y su sombrero suelto; los vivos, sin el cráneo que no se ve.
dead = without('Muerto', lambda piece, skull: piece == 4)
dead_hat = without('Sombrero', lambda piece, skull: piece != 4)
living = without('Vivo', lambda piece, skull: skull == 1)
bpy.data.objects.remove(man)
man = living
levels = [dead, dead_hat]
for name, target in LEVELS:
    if name == 'Lejos':
        o = silhouette()
        target = triangles(o.data)
    else:
        o = man.copy()
        o.data = man.data.copy()
        scene.collection.objects.link(o)
    o.name = o.data.name = name
    o.modifiers.clear()
    activate([o], o)
    if name == 'Medio':     # Vértices sueltos entre piezas pegadas: se sueldan para que no se abran al reducir.
        bpy.ops.object.mode_set(mode='EDIT')
        bpy.ops.mesh.select_all(action='SELECT')
        bpy.ops.mesh.remove_doubles(threshold=0.0015)
        bpy.ops.object.mode_set(mode='OBJECT')
    ratio = target / triangles(o.data)
    if ratio < 1:
        m = o.modifiers.new('Reducir', 'DECIMATE')
        m.ratio = ratio
        if name == 'Cerca':     # Las costuras se respetan: si se reducen, la raya de la espalda sale en zigzag.
            guard = o.vertex_groups.new(name='costura')
            guard.add(seam_vertices(o.data), 1.0, 'REPLACE')
            m.vertex_group = guard.name
            m.invert_vertex_group = True
            m.vertex_group_factor = 4.0
        m.use_collapse_triangulate = True
        bpy.ops.object.modifier_apply(modifier=m.name)
        if 'costura' in o.vertex_groups:
            o.vertex_groups.remove(o.vertex_groups['costura'])
    activate([o], o)
    bpy.ops.object.vertex_group_limit_total(group_select_mode='ALL', limit=4)
    bpy.ops.object.vertex_group_normalize_all(lock_active=False)
    o.parent = rig
    o.modifiers.new('Esqueleto', 'ARMATURE').object = rig
    levels.append(o)
    print(name, triangles(o.data), 'triángulos', len(o.data.vertices), 'vértices')
bpy.data.objects.remove(man)


# ---------------------------------------------------------------- Animaciones
def short(name):
    return name.split(':')[-1]


order = []          # De la cadera a los dedos, padres antes que hijos.
def walk(bone):
    order.append(bone.name)
    for child in bone.children:
        walk(child)
for bone in rig.data.bones:
    if bone.parent is None:
        walk(bone)

rest = {b.name: b.matrix_local.copy() for b in rig.data.bones}
hips_name = next(n for n in order if short(n) == 'Hips')


def foot_height(armature_bones, matrix, prefix=''):
    return min((matrix @ b.head_local).z for b in armature_bones if short(b.name) in ('LeftToeBase', 'RightToeBase', 'LeftFoot', 'RightFoot'))


for clip_name, file in CLIPS:
    before = set(bpy.data.objects)
    actions = set(bpy.data.actions)
    bpy.ops.import_scene.fbx(filepath=SOURCE + file, use_anim=True)
    imported = [o for o in bpy.data.objects if o not in before]
    source = next(o for o in imported if o.type == 'ARMATURE')
    action = source.animation_data.action
    first, last = (int(round(v)) for v in action.frame_range)
    world = source.matrix_world.copy()
    rotation = world.to_quaternion()
    src_rest = {short(b.name): (world @ b.matrix_local) for b in source.data.bones}
    src_hips_rest = src_rest['Hips'].translation.copy()
    leg = lambda head, a, b: (head[a] - head[b]).length
    src_leg = (src_rest['LeftUpLeg'].translation - src_rest['LeftFoot'].translation).length
    tgt = {short(n): rest[n].translation for n in order}
    scale = (tgt['LeftUpLeg'] - tgt['LeftFoot']).length / src_leg
    # Ajuste de reposo: los huesos del original y los nuestros no apuntan exactamente igual en la pose en T.
    align = {}
    chain = {'LeftArm': 'LeftForeArm', 'LeftForeArm': 'LeftHand', 'RightArm': 'RightForeArm', 'RightForeArm': 'RightHand',
             'LeftUpLeg': 'LeftLeg', 'LeftLeg': 'LeftFoot', 'RightUpLeg': 'RightLeg', 'RightLeg': 'RightFoot'}
    for a, b in chain.items():
        d_src = (src_rest[b].translation - src_rest[a].translation).normalized()
        d_tgt = (tgt[b] - tgt[a]).normalized()
        align[a] = d_tgt.rotation_difference(d_src)
    new = bpy.data.actions.new(clip_name)
    rig.animation_data_create()
    rig.animation_data.action = new
    for p in rig.pose.bones:
        p.rotation_mode = 'QUATERNION'
    previous = {}
    for f in range(first, last + 1):
        scene.frame_set(f)
        pose = {}
        for p in source.pose.bones:
            pose[short(p.name)] = world @ p.matrix
        result = {}
        for name in order:
            s = short(name)
            bone = rig.data.bones[name]
            r_rest = rest[name].to_quaternion()
            if s in pose:
                delta = pose[s].to_quaternion() @ src_rest[s].to_quaternion().inverted()
                q = delta @ align.get(s, Quaternion()) @ r_rest
            else:
                q = result[bone.parent.name].to_quaternion() @ (rest[bone.parent.name].to_quaternion().inverted() @ r_rest)
            if bone.parent is None:
                t = rest[name].translation + (pose[s].translation - src_hips_rest) * scale
                local_rest = rest[name]
            else:
                parent = result[bone.parent.name]
                t = parent @ (rest[bone.parent.name].inverted() @ rest[name].translation)
                local_rest = parent @ rest[bone.parent.name].inverted() @ rest[name]
            result[name] = Matrix.Translation(t) @ q.to_matrix().to_4x4()
            basis = local_rest.inverted() @ result[name]
            p = rig.pose.bones[name]
            bq = basis.to_quaternion()
            if name in previous and previous[name].dot(bq) < 0:
                bq.negate()
            previous[name] = bq
            p.rotation_quaternion = bq
            p.keyframe_insert('rotation_quaternion', frame=f - first)
            if bone.parent is None:
                p.location = basis.translation
                p.keyframe_insert('location', frame=f - first)
    for o in imported:
        bpy.data.objects.remove(o)
    for a in list(bpy.data.actions):
        if a not in actions and a != new:
            bpy.data.actions.remove(a)
    scene.frame_start, scene.frame_end = 0, last - first
    scene.frame_set(0)
    print(clip_name, 'fotogramas', last - first + 1, 'escala', round(scale, 4))
    objs = [rig] + (levels if clip_name == 'Peaton' else [])
    activate(objs, rig)
    for a in list(bpy.data.actions):
        if a != new:
            a.use_fake_user = False
    bpy.ops.export_scene.fbx(filepath=OUT + clip_name + '.fbx', use_selection=True, object_types={'ARMATURE', 'MESH'},
                             add_leaf_bones=False, bake_anim=True, bake_anim_use_all_actions=False, bake_anim_use_nla_strips=False,
                             bake_anim_simplify_factor=0.0, mesh_smooth_type='OFF', use_armature_deform_only=False,
                             apply_scale_options='FBX_SCALE_ALL', path_mode='STRIP', use_mesh_modifiers=False)
    if clip_name == 'Peaton':
        bpy.ops.wm.save_as_mainfile(filepath=W + 'final.blend', copy=True)
for image_name in ('Peaton_Color.png', 'Peaton_Detail.png'):
    shutil.copy(W + image_name, OUT + image_name)
