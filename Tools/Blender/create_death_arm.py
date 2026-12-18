"""
Genera el brazo en primera persona de la Muerte (T6b) y lo exporta para Unity.

Uso (sin abrir Blender):
    blender --background --factory-startup --python Tools/Blender/create_death_arm.py -- <raiz_del_proyecto> [render.png]

Crea:
  - Tools/Blender/DeathArm.blend                        (para retocarlo a mano en Blender)
  - Assets/_Project/Resources/DeathArm/DeathArm.fbx     (modelo + rig + animaciones "Idle" y "Touch")
  - opcionalmente un render de comprobación.

Brazo derecho, esqueleto estilizado: manga oscura de túnica, antebrazo de hueso (cúbito y
radio), carpo, metacarpos y falanges largas. Cada pieza va pegada al 100 % a un hueso del rig
(piel rígida), lo más robusto para exportar e importar.

Convención en Blender: el brazo apunta a +Y, arriba es +Z y el pulgar queda a -X (mano derecha
con la palma hacia abajo). En Unity se orienta en tiempo de ejecución a partir de los huesos,
así que no depende de la conversión de ejes del FBX.

Animaciones (30 fps):
  - Idle  (0-60, en bucle): respiración suave y dedos que se mueven un poco.
  - Touch (0-21): recoge un poco el brazo, lo estira, el índice se adelanta y TOCA en el
    fotograma CONTACT_FRAME; luego vuelve. Unity mata al peatón en ese instante.
"""

import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

FPS = 30
IDLE_END = 60
TOUCH_END = 21
CONTACT_FRAME = 9  # Debe coincidir con DeathArmView.ContactTime en Unity (9 / 30 = 0,3 s).

BONE_COLOR = (0.86, 0.83, 0.75, 1.0)
CLOTH_COLOR = (0.035, 0.035, 0.045, 1.0)

# --------------------------------------------------------------------------- utilidades


def args():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    root = argv[0] if argv else os.getcwd()
    render = argv[1] if len(argv) > 1 else None
    return root, render


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.fps = FPS
    scene.unit_settings.system = 'METRIC'
    return scene


def make_material(name, color, roughness):
    material = bpy.data.materials.new(name)
    material.use_nodes = True
    bsdf = material.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = color
    bsdf.inputs["Roughness"].default_value = roughness
    material.diffuse_color = color
    return material


# Datos que lee WeaponSurface.shader en cada vértice:
#   UV0 (u, v) y UV1 (u) = coordenadas en metros del material: dos a lo ancho y la tercera a lo largo de la veta.
#   Color R = canto que se gasta; G = luz que llega al rincón (1 = despejado).
GRAIN0, GRAIN1, TINT = "Veta0", "Veta1", "Desgaste"


def bake_light(objects, reach=0.03, rays=40):
    """Escribe en el verde del color cuánto hueco libre tiene cada vértice alrededor (sombra de rincón)."""
    vertices, polygons = [], []
    for obj in objects:
        base = len(vertices)
        vertices += [obj.matrix_world @ v.co for v in obj.data.vertices]
        polygons += [tuple(base + i for i in p.vertices) for p in obj.data.polygons]
    tree = BVHTree.FromPolygons(vertices, polygons)
    golden = math.pi * (3 - math.sqrt(5))
    dome = []
    for i in range(rays):  # Semiesfera con peso de coseno.
        radius = math.sqrt((i + 0.5) / rays)
        dome.append(Vector((radius * math.cos(i * golden), radius * math.sin(i * golden), math.sqrt(1 - radius * radius))))
    for obj in objects:
        mesh = obj.data
        light = []
        for vertex in mesh.vertices:
            normal = (obj.matrix_world.to_3x3() @ vertex.normal).normalized()
            turn = normal.to_track_quat('Z', 'Y')
            origin = obj.matrix_world @ vertex.co + normal * 0.0004
            blocked = 0.0
            for ray in dome:
                hit = tree.ray_cast(origin, turn @ ray, reach)
                if hit[0] is not None:
                    blocked += 1 - 0.6 * hit[3] / reach
            light.append(1 - blocked / rays)
        colors = mesh.color_attributes[TINT].data
        for loop in mesh.loops:
            red = colors[loop.index].color[0]
            colors[loop.index].color = (red, light[loop.vertex_index], 0.0, 1.0)


class PartBuilder:
    """Acumula piezas en un solo bmesh, cada una con su grupo de vértices (hueso) y material."""

    def __init__(self):
        self.bm = bmesh.new()
        self.deform = self.bm.verts.layers.deform.verify()
        self.grain0 = self.bm.loops.layers.uv.new(GRAIN0)
        self.grain1 = self.bm.loops.layers.uv.new(GRAIN1)
        self.tint = self.bm.loops.layers.float_color.new(TINT)
        self.pieces = 0
        self.groups = []

    def _group_index(self, bone):
        if bone not in self.groups:
            self.groups.append(bone)
        return self.groups.index(bone)

    def _finish(self, verts, bone, material_index, grain, wear=None):
        """grain: de vértice a coordenadas de veta; wear: de vértice a desgaste (0..1)."""
        group = self._group_index(bone)
        self.pieces += 1
        shift = Vector((0.37 * self.pieces % 3, 0, 0.71 * self.pieces % 5))
        for vertex in verts:
            vertex[self.deform][group] = 1.0
        for face in {f for v in verts for f in v.link_faces}:
            face.material_index = material_index
            face.smooth = True
            for loop in face.loops:
                point = grain[loop.vert] + shift
                loop[self.grain0].uv = (point.x, point.y)
                loop[self.grain1].uv = (point.z, 0)
                value = wear[loop.vert] if wear else 0.0
                loop[self.tint] = (value, 1, 0, 1)

    def _rings(self, rows, close=True):
        """Une filas de puntos en un tubo (con tapas) y devuelve los vértices por filas."""
        made = [[self.bm.verts.new(p) for p in row] for row in rows]
        count = len(rows[0])
        for a, b in zip(made, made[1:]):
            for i in range(count):
                self.bm.faces.new((a[i], a[(i + 1) % count], b[(i + 1) % count], b[i]))
        if close:
            self.bm.faces.new(made[0][::-1])
            self.bm.faces.new(made[-1])
        return made

    def long_bone(self, start, end, radius_start, radius_end, bone, material_index, segments=12, tip=False):
        """Hueso largo: cabeza redonda, caña estrecha y dos cóndilos en la otra punta (o punta de dedo)."""
        start, end = Vector(start), Vector(end)
        axis = (end - start).normalized()
        length = (end - start).length
        side = Vector((1, 0, 0))
        side = (side - axis * side.dot(axis)).normalized()
        up = side.cross(axis)
        a, b = radius_start * 1.22, radius_end * 1.22
        # (avance, radio, cóndilos)
        rings = [(-0.95 * a, 0.28 * a, 0), (-0.78 * a, 0.62 * a, 0), (-0.42 * a, 0.90 * a, 0), (0.0, a, 0), (0.55 * a, 0.97 * a, 0),
                 (1.15 * a, 0.80 * a, 0), (1.8 * a, 0.66 * a, 0), (length * 0.5, 0.56 * (a + b) * 0.5 + 0.03 * a, 0)]
        if tip:
            rings += [(length - 1.3 * b, 0.62 * b, 0), (length - 0.6 * b, 0.74 * b, 0.1), (length, 0.80 * b, 0.1), (length + 0.5 * b, 0.60 * b, 0),
                      (length + 0.85 * b, 0.26 * b, 0)]
        else:
            rings += [(length - 1.7 * b, 0.68 * b, 0.1), (length - 0.95 * b, 0.86 * b, 0.6), (length - 0.35 * b, b, 1), (length + 0.2 * b, 0.97 * b, 1),
                      (length + 0.62 * b, 0.72 * b, 0.8), (length + 0.86 * b, 0.34 * b, 0.3)]
        points, grain, wear = [], [], []
        for along, radius, lobes in rings:
            row, row_grain = [], []
            for s in range(segments):
                angle = 2 * math.pi * s / segments
                x, z = math.cos(angle), math.sin(angle)
                # Dos bultos a los lados y un surco en medio, por donde iría el tendón.
                r = radius * (1 + lobes * (0.20 * abs(x) - 0.20 * (1 - abs(x)) ** 2))
                # La palma es algo más plana que el dorso.
                r *= 1 - 0.12 * max(0.0, -z)
                row.append(start + axis * along + side * (r * x) + up * (r * z))
                row_grain.append(Vector((r * x, r * z, along)))
            points.append(row)
            grain.append(row_grain)
            wear.append(min(1.0, radius / max(a, b)) ** 3)
        made = self._rings(points)
        flat = [v for row in made for v in row]
        self._finish(flat, bone, material_index, {v: g for row, g_row in zip(made, grain) for v, g in zip(row, g_row)},
                     {v: w for row, w in zip(made, wear) for v in row})

    def pebble(self, center, scale, bone, material_index, seed):
        """Huesecillo del carpo: una esfera irregular."""
        result = bmesh.ops.create_uvsphere(self.bm, u_segments=12, v_segments=8, radius=1.0)
        grain, center = {}, Vector(center)
        for vertex in result["verts"]:
            p = vertex.co.copy()
            p *= 1 + 0.11 * math.sin(3.1 * p.x + seed) * math.cos(2.7 * p.y - seed) + 0.07 * math.sin(4.3 * p.z + 2 * seed)
            local = Vector((p.x * scale[0], p.y * scale[1], p.z * scale[2]))
            vertex.co = center + local
            grain[vertex] = local
        self._finish(result["verts"], bone, material_index, grain, {v: 0.5 for v in result["verts"]})

    def sleeve(self, bone, material_index):
        """Manga de túnica: tubo abierto con pliegues que se abren hacia la muñeca y el borde hecho jirones."""
        # Muy larga hacia atrás: cuando el brazo se estira para tocar a alguien lejos, la manga sigue
        # saliendo de fuera de la pantalla en vez de verse cortada.
        profile = [(-2.4, 0.085), (-1.2, 0.080), (-0.60, 0.077), (-0.40, 0.075), (-0.30, 0.074), (-0.22, 0.071), (-0.16, 0.069), (-0.11, 0.066),
                   (-0.07, 0.063), (-0.035, 0.0605), (0.0, 0.0585), (0.03, 0.0575), (0.055, 0.057), (0.074, 0.0575), (0.084, 0.0595), (0.092, 0.0595), (0.104, 0.0575)]
        segments = 60
        outer, inner, grain_outer = [], [], []
        for ring, (y, radius) in enumerate(profile):
            row, lining, row_grain = [], [], []
            near = max(0.0, min(1.0, (y + 0.45) / 0.5))
            last = ring == len(profile) - 1
            for s in range(segments):
                angle = 2 * math.pi * s / segments
                # Pliegues largos que se cruzan despacio, más hondos por abajo, donde cuelga la tela.
                fold = 0.0050 * math.sin(5 * angle + 5 * y + 0.8) + 0.0032 * math.sin(9 * angle - 11 * y) + 0.0018 * math.sin(16 * angle + 17 * y + 2)
                crease = 0.0030 * math.sin(62 * y + 2.2 * math.sin(angle + 0.5)) * max(0.0, 1 - abs(y + 0.09) / 0.12)
                r = radius + (fold * (1 + 0.5 * max(0.0, -math.sin(angle))) + crease) * near
                y_ring = y
                if last:  # Jirones: picos desiguales y algún desgarrón.
                    y_ring += 0.016 * math.sin(angle * 3 + 0.7) + 0.009 * math.sin(angle * 7) + 0.007 * math.sin(angle * 13 + 1) + 0.006 * (-1) ** s
                    y_ring -= 0.040 * max(0.0, math.cos(angle - 2.0)) ** 14 + 0.030 * max(0.0, math.cos(angle - 4.4)) ** 18
                    r *= 1.01
                flat = Vector((r * 1.1 * math.cos(angle), y_ring, r * 0.92 * math.sin(angle) - 0.008))
                row.append(flat)
                lining.append(Vector((flat.x * 0.95, min(y_ring, 0.101) if not last else y_ring, (flat.z + 0.008) * 0.95 - 0.008)))
                row_grain.append(Vector((radius * angle, 0.0, y_ring)))
            outer.append(row)
            inner.append(lining)
            grain_outer.append(row_grain)
        rows = outer + inner[::-1]
        made = self._rings(rows, close=False)
        grain = {v: g for row, g_row in zip(made, grain_outer + grain_outer[::-1]) for v, g in zip(row, g_row)}
        hem = {v: (1.0 if abs(i - (len(profile) - 0.5)) < 1 else 0.35 if abs(i - (len(profile) - 2.5)) < 1 else 0.0)
               for i, row in enumerate(made) for v in row}
        self._finish([v for row in made for v in row], bone, material_index, grain, hem)

    def to_object(self, name, materials, armature):
        mesh = bpy.data.meshes.new(name)
        self.bm.to_mesh(mesh)
        self.bm.free()
        for material in materials:
            mesh.materials.append(material)
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        for bone in self.groups:
            obj.vertex_groups.new(name=bone)
        obj.parent = armature
        modifier = obj.modifiers.new("Armature", 'ARMATURE')
        modifier.object = armature
        return obj


# --------------------------------------------------------------------------- rig

FINGERS = {
    # nombre: (base del metacarpo en la muñeca, nudillo, dirección, longitudes de las falanges, radio)
    "Index": ((-0.016, 0.300, 0.004), (-0.027, 0.372, 0.006), (-0.08, 1.0, 0.0), (0.050, 0.034, 0.028), 0.0068),
    "Middle": ((-0.004, 0.302, 0.006), (-0.008, 0.378, 0.008), (0.0, 1.0, 0.0), (0.055, 0.037, 0.029), 0.0070),
    "Ring": ((0.008, 0.300, 0.004), (0.011, 0.372, 0.006), (0.07, 1.0, -0.02), (0.050, 0.034, 0.027), 0.0064),
    "Pinky": ((0.019, 0.296, 0.000), (0.028, 0.360, 0.000), (0.16, 1.0, -0.05), (0.038, 0.026, 0.022), 0.0056),
}
THUMB = ((-0.022, 0.296, -0.004), (-0.045, 0.325, -0.012), (-0.62, 0.78, -0.10), (0.040, 0.032), 0.0074)


# Un hueso por metacarpo (Meta<Dedo>, de la muñeca al nudillo) para posar la palma a mano; el brazo animado no los lleva.
METACARPALS = False


def build_armature():
    data = bpy.data.armatures.new("DeathArmRig")
    armature = bpy.data.objects.new("DeathArmRig", data)
    bpy.context.collection.objects.link(armature)
    bpy.context.view_layer.objects.active = armature
    bpy.ops.object.mode_set(mode='EDIT')
    edit = data.edit_bones

    def bone(name, head, tail, parent=None, connect=False):
        b = edit.new(name)
        b.head, b.tail = Vector(head), Vector(tail)
        b.roll = 0.0
        if parent:
            b.parent = edit[parent]
            b.use_connect = connect
        return b

    bone("Arm", (0, 0, 0), (0, 0.27, 0))
    bone("Hand", (0, 0.27, 0), (0, 0.30, 0), "Arm", True)
    for name, (base, knuckle, direction, lengths, _) in FINGERS.items():
        d = Vector(direction).normalized()
        point = Vector(knuckle)
        parent = "Hand"
        if METACARPALS:
            bone(f"Meta{name}", base, knuckle, "Hand")
            parent = f"Meta{name}"
        for i, length in enumerate(lengths):
            end = point + d * length
            bone(f"{name}{i + 1}", point, end, parent, i > 0)
            parent = f"{name}{i + 1}"
            point = end
    base, knuckle, direction, lengths, _ = THUMB
    d = Vector(direction).normalized()
    point = Vector(knuckle)
    parent = "Hand"
    if METACARPALS:
        bone("MetaThumb", base, knuckle, "Hand")
        parent = "MetaThumb"
    for i, length in enumerate(lengths):
        end = point + d * length
        bone(f"Thumb{i + 1}", point, end, parent, i > 0)
        parent = f"Thumb{i + 1}"
        point = end

    bpy.ops.object.mode_set(mode='OBJECT')
    return armature


def build_mesh(armature, bone_material, cloth_material):
    parts = PartBuilder()
    bones = armature.data.bones
    BONE, CLOTH = 0, 1

    parts.sleeve("Arm", CLOTH)
    # Cúbito y radio asomando de la manga hasta la muñeca.
    parts.long_bone((-0.013, 0.02, 0.004), (-0.011, 0.262, 0.002), 0.0105, 0.0088, "Arm", BONE, segments=16)
    parts.long_bone((0.014, 0.02, -0.004), (0.011, 0.260, -0.002), 0.0095, 0.0078, "Arm", BONE, segments=16)

    # Carpo: dos filas de huesecillos encajados.
    for i, (x, y, z, r) in enumerate(((-0.015, 0.277, 0.002, 0.0098), (-0.001, 0.277, 0.004, 0.0092), (0.012, 0.278, 0.002, 0.0090), (0.021, 0.283, -0.002, 0.0068),
                                      (-0.021, 0.291, -0.002, 0.0085), (-0.009, 0.291, 0.004, 0.0085), (0.003, 0.292, 0.005, 0.0088), (0.016, 0.292, 0.001, 0.0088))):
        parts.pebble((x, y, z), (r, r * 0.92, r * 0.85), "Hand", BONE, i * 1.7)

    # Metacarpos (palma) y falanges.
    for name, (base, knuckle, _, _, radius) in FINGERS.items():
        parts.long_bone(base, knuckle, radius * 1.0, radius * 0.98, f"Meta{name}" if METACARPALS else "Hand", BONE)
        for i in range(3):
            b = bones[f"{name}{i + 1}"]
            taper = 0.94 - 0.12 * i
            parts.long_bone(b.head_local, b.tail_local, radius * taper, radius * (taper - 0.10), b.name, BONE, tip=i == 2)
    base, knuckle, _, _, radius = THUMB
    parts.long_bone(base, knuckle, radius, radius * 0.95, "MetaThumb" if METACARPALS else "Hand", BONE)
    for i in range(2):
        b = bones[f"Thumb{i + 1}"]
        parts.long_bone(b.head_local, b.tail_local, radius * (0.96 - 0.12 * i), radius * (0.86 - 0.12 * i), b.name, BONE, tip=i == 1)
    bmesh.ops.recalc_face_normals(parts.bm, faces=parts.bm.faces)

    return parts.to_object("DeathArm", [bone_material, cloth_material], armature)


# --------------------------------------------------------------------------- animación

# Curvatura (grados, alrededor del eje X local del hueso; negativo = hacia la palma) por falange.
RELAXED = {"Index": (-14, -16, -10), "Middle": (-18, -20, -12), "Ring": (-22, -24, -14), "Pinky": (-26, -26, -16),
           "Thumb": (-8, -12)}
POINTING = {"Index": (2, 0, 0), "Middle": (-70, -85, -40), "Ring": (-75, -90, -45), "Pinky": (-78, -90, -45),
            "Thumb": (-25, -40)}


def pose_fingers(armature, curls, frame, scale=1.0):
    pose = armature.pose.bones
    for name, angles in curls.items():
        for i, angle in enumerate(angles):
            bone = pose[f"{name}{i + 1}"]
            bone.rotation_mode = 'XYZ'
            bone.rotation_euler = (math.radians(angle * scale), 0.0, 0.0)
            bone.keyframe_insert("rotation_euler", frame=frame)


def pose_bone(armature, name, frame, location=(0, 0, 0), rotation=(0, 0, 0)):
    bone = armature.pose.bones[name]
    bone.rotation_mode = 'XYZ'
    bone.location = location
    bone.rotation_euler = tuple(math.radians(a) for a in rotation)
    bone.keyframe_insert("location", frame=frame)
    bone.keyframe_insert("rotation_euler", frame=frame)


def new_action(armature, name):
    action = bpy.data.actions.new(name)
    action.use_fake_user = True
    if armature.animation_data is None:
        armature.animation_data_create()
    armature.animation_data.action = action
    return action


def build_idle(armature):
    action = new_action(armature, "Idle")
    for frame, phase in ((0, 0.0), (15, 0.5), (30, 1.0), (45, 0.5), (60, 0.0)):
        # Respira: el brazo sube y baja un par de milímetros y la muñeca cede un poco.
        pose_bone(armature, "Arm", frame, location=(0, 0, 0.004 * phase), rotation=(1.5 * phase, 0, 0))
        pose_bone(armature, "Hand", frame, rotation=(-4 + 3 * phase, 0, 2 * phase))
        pose_fingers(armature, RELAXED, frame, 1.0 + 0.15 * phase)
    return action


def build_touch(armature):
    action = new_action(armature, "Touch")
    # (fotograma, avance del brazo en su eje Y, cabeceo del brazo, muñeca, mezcla hacia "señalar")
    keys = (
        (0, 0.00, 0, -4, 0.0),
        (4, -0.04, -6, -10, 0.6),           # Recoge un poco.
        (CONTACT_FRAME, 0.16, 4, 6, 1.0),   # Estirado: el dedo toca.
        (13, 0.15, 3, 4, 1.0),              # Se mantiene un instante.
        (TOUCH_END, 0.00, 0, -4, 0.0),      # Vuelve al reposo.
    )
    for frame, reach, pitch, wrist, point in keys:
        pose_bone(armature, "Arm", frame, location=(0, reach, 0), rotation=(pitch, 0, 0))
        pose_bone(armature, "Hand", frame, rotation=(wrist, 0, 0))
        blended = {name: tuple(r + (p - r) * point for r, p in zip(RELAXED[name], POINTING[name])) for name in RELAXED}
        pose_fingers(armature, blended, frame)
    return action


# --------------------------------------------------------------------------- exportar


def export(root, armature, mesh, actions, name="DeathArm"):
    blend_path = os.path.join(root, "Tools", "Blender", "DeathArm.blend")
    fbx_dir = os.path.join(root, "Assets", "_Project", "Resources", "DeathArm")
    os.makedirs(fbx_dir, exist_ok=True)
    fbx_path = os.path.join(fbx_dir, name + ".fbx")

    # Cada animación como pista NLA: el exportador crea una toma por pista con su nombre.
    armature.animation_data.action = None
    for action in actions:
        track = armature.animation_data.nla_tracks.new()
        track.name = action.name
        strip = track.strips.new(action.name, int(action.frame_range[0]), action)
        strip.name = action.name
    if name == "DeathArm":
        bpy.ops.wm.save_as_mainfile(filepath=blend_path)

    bpy.ops.object.select_all(action='DESELECT')
    armature.select_set(True)
    mesh.select_set(True)
    bpy.ops.export_scene.fbx(
        filepath=fbx_path,
        use_selection=True,
        object_types={'ARMATURE', 'MESH'},
        apply_scale_options='FBX_SCALE_UNITS',
        axis_forward='-Z',
        axis_up='Y',
        add_leaf_bones=False,
        bake_anim=True,
        bake_anim_use_all_bones=True,
        bake_anim_use_nla_strips=True,
        bake_anim_use_all_actions=False,
        bake_anim_force_startend_keying=True,
        bake_anim_simplify_factor=0.0,
        mesh_smooth_type='FACE',
        colors_type='LINEAR',
    )
    print(f"DeathArm: guardado {fbx_path}")
    return fbx_path


PREVIEW_VIEWS = {
    # Como en el juego: la cámara (los ojos) un poco a la izquierda y por encima del codo.
    "fps": ((-0.14, -0.06, 0.11), (84, 0, 0), 30),
    # De lado y algo por encima, para ver la forma de la mano.
    "side": ((0.42, 0.30, 0.16), (72, 0, 95), 50),
}


def render_preview(path, armature, frame, view="fps"):
    scene = bpy.context.scene
    scene.frame_set(frame)
    scene.render.engine = 'BLENDER_WORKBENCH'
    scene.display.shading.light = 'STUDIO'
    scene.display.shading.color_type = 'MATERIAL'
    scene.render.resolution_x = 900
    scene.render.resolution_y = 600
    scene.render.filepath = path
    world = bpy.data.worlds.new("World")
    world.color = (0.35, 0.38, 0.42)
    scene.world = world

    camera_data = bpy.data.cameras.new("PreviewCamera")
    location, rotation, lens = PREVIEW_VIEWS[view]
    camera_data.lens = lens
    camera_data.clip_start = 0.01
    camera = bpy.data.objects.new("PreviewCamera", camera_data)
    bpy.context.collection.objects.link(camera)
    camera.location = location
    camera.rotation_euler = tuple(math.radians(a) for a in rotation)
    scene.camera = camera
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(camera)


def main():
    root, render = args()
    reset_scene()
    bone_material = make_material("DeathBone", BONE_COLOR, 0.55)
    cloth_material = make_material("DeathCloth", CLOTH_COLOR, 0.95)
    armature = build_armature()
    mesh = build_mesh(armature, bone_material, cloth_material)
    bake_light([mesh])
    idle = build_idle(armature)
    touch = build_touch(armature)

    if render:
        base, ext = os.path.splitext(render)
        for view in PREVIEW_VIEWS:
            armature.animation_data.action = idle
            render_preview(f"{base}_{view}_idle{ext}", armature, 0, view)
            armature.animation_data.action = touch
            render_preview(f"{base}_{view}_touch{ext}", armature, CONTACT_FRAME, view)

    export(root, armature, mesh, [idle, touch])


if __name__ == "__main__":
    main()
