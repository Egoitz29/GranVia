"""
Genera las armas en primera persona de la Muerte y las exporta para Unity.

Uso:
    blender --background --factory-startup --python Tools/Blender/create_arsenal.py -- <raiz_del_proyecto> [armas...] [carpeta_renders]

    armas: Scythe, Pistol, Smg y/o Grenade; sin ninguna se hacen todas. Así se rehace un arma sin tocar
    los FBX de las demás.

Crea un FBX por arma, Assets/_Project/Resources/Arsenal/<Arma>/<Arma>.fbx, con sus piezas y las manos de
hueso (las mismas de create_death_arm.py) ya empuñándola:
    Scythe  + Scythe_HandR, Scythe_HandL
    Pistol  + Pistol_Slide, Pistol_Mag, Pistol_Trigger, Pistol_Hammer, Pistol_HandR, Pistol_HandR_Index  (Pistol_Muzzle, Pistol_Eject)
    Smg     + Smg_Bolt, Smg_Mag, Smg_HandR, Smg_HandL           (Smg_Muzzle, Smg_Eject)
    Grenade + Grenade_Lever, Grenade_Pin, Grenade_HandR

Espacio de cada arma: origen en la empuñadura, +Y hacia delante, +Z arriba, +X a la derecha.
Todo el diseño es propio; ninguna copia un modelo real. Las piezas se mueven por código
(Scripts/Gameplay/Arsenal/Weapons/<Arma>/), por eso van sueltas y sin esqueleto.
"""

import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import create_death_arm as arm  # noqa: E402

MATERIALS = {  # nombre: (color, metálico, rugosidad)
    "Steel": ((0.055, 0.058, 0.066), 0.9, 0.38),
    "SteelWorn": ((0.21, 0.21, 0.23), 1.0, 0.34),
    "Edge": ((0.78, 0.80, 0.84), 1.0, 0.16),
    "Wood": ((0.085, 0.042, 0.022), 0.0, 0.55),
    "Bone": ((0.86, 0.83, 0.75), 0.0, 0.55),
    "Cloth": ((0.035, 0.035, 0.045), 0.0, 0.95),
    "Wrap": ((0.17, 0.022, 0.026), 0.0, 0.85),
    "Brass": ((0.55, 0.36, 0.13), 1.0, 0.3),
    "Ember": ((1.0, 0.12, 0.05), 0.0, 0.5),
}
MATERIAL_NAMES = list(MATERIALS)


def build_materials():
    for name, (color, metallic, roughness) in MATERIALS.items():
        material = bpy.data.materials.new(name)
        material.use_nodes = True
        bsdf = material.node_tree.nodes.get("Principled BSDF")
        bsdf.inputs["Base Color"].default_value = (*color, 1)
        bsdf.inputs["Metallic"].default_value = metallic
        bsdf.inputs["Roughness"].default_value = roughness
        tint = material.node_tree.nodes.new("ShaderNodeVertexColor")
        tint.layer_name = arm.TINT
        split = material.node_tree.nodes.new("ShaderNodeSeparateColor")
        shade = material.node_tree.nodes.new("ShaderNodeMix")
        shade.data_type, shade.blend_type = 'RGBA', 'MULTIPLY'
        shade.inputs["Factor"].default_value = 1.0
        shade.inputs["A"].default_value = (*color, 1)
        for socket in shade.inputs:
            if socket.name == "A" and socket.type == 'RGBA':
                socket.default_value = (*color, 1)
        target = [s for s in shade.inputs if s.name == "B" and s.type == 'RGBA'][0]
        output = [s for s in shade.outputs if s.type == 'RGBA'][0]
        links = material.node_tree.links
        links.new(tint.outputs["Color"], split.inputs["Color"])
        links.new(split.outputs["Green"], target)
        links.new(output, bsdf.inputs["Base Color"])
        if name == "Ember":
            bsdf.inputs["Emission Color"].default_value = (*color, 1)
            bsdf.inputs["Emission Strength"].default_value = 3.0


class Part:
    """Una pieza: se le van sumando formas y al final se convierte en objeto."""

    def __init__(self, name, origin=(0, 0, 0)):
        self.name, self.origin, self.meshes = name, Vector(origin), []

    def _merge(self, bm, material, matrix=None, smooth=True, grain=None, wear=None, along='Z', outward=None):
        """
        Guarda una forma con su material, sus coordenadas de veta y los cantos que se gastan.
        grain: {vértice: (a, b, largo)}; si no se da, salen de la posición, con la veta según along.
        """
        if outward is not None:  # Lámina abierta: cada lado mira hacia su costado (outward = Y del centro).
            for face in bm.faces:
                face.normal_update()
                if abs(face.normal.y) > 0.2 and face.normal.y * (face.calc_center_median().y - outward) < 0:
                    face.normal_flip()
        else:
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        uv0, uv1 = bm.loops.layers.uv.new(arm.GRAIN0), bm.loops.layers.uv.new(arm.GRAIN1)
        tint = bm.loops.layers.float_color.new(arm.TINT)
        seed = len(self.meshes) * 0.618 + len(self.name) * 0.37
        shift = Vector((seed % 1.7, (seed * 1.9) % 2.3, (seed * 3.1) % 4.1))
        index = MATERIAL_NAMES.index(material) if material else None
        for face in bm.faces:
            if index is not None:
                face.material_index = index
            face.smooth = smooth
            for loop in face.loops:
                p = loop.vert.co
                point = Vector(grain[loop.vert]) if grain else Vector((p.y, p.z, p.x) if along == 'X' else (p.x, p.z, p.y) if along == 'Y' else p)
                point = point + shift
                loop[uv0].uv = (point.x, point.y)
                loop[uv1].uv = (point.z, 0)
                loop[tint] = (wear.get(loop.vert, 0.0) if wear else 0.0, 1, 0, 1)
        if matrix is not None:
            bmesh.ops.transform(bm, matrix=matrix, verts=bm.verts)
        mesh = bpy.data.meshes.new("pieza")
        bm.to_mesh(mesh)
        bm.free()
        self.meshes.append(mesh)
        return self

    @staticmethod
    def _bevel(bm, width, segments, angle=0.6):
        """Redondea los cantos y devuelve sus vértices de en medio: ahí se gasta la pintura."""
        wear = {}
        if width > 0:
            edges = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > angle]
            made = bmesh.ops.bevel(bm, geom=edges, offset=width, segments=max(segments, 2), profile=0.6, affect='EDGES', clamp_overlap=True)
            faces = set(made["faces"])
            for vertex in made["verts"]:
                if vertex.is_valid and all(f in faces for f in vertex.link_faces):
                    wear[vertex] = 1.0
        return wear

    def box(self, center, size, material, bevel=0.0015, rotation=(0, 0, 0)):
        bm = bmesh.new()
        bmesh.ops.create_cube(bm, size=1.0, matrix=Matrix.Diagonal((*size, 1)))
        wear = self._bevel(bm, bevel, 2)
        longest = 'XYZ'[max(range(3), key=lambda i: size[i])]
        return self._merge(bm, material, Matrix.Translation(center) @ euler(rotation), wear=wear, along=longest)

    def profile(self, points, width, material, bevel=0.0015, x=0.0, segments=2, along='Y', bulge=0.0):
        """Silueta vista de lado (puntos Y, Z) con grosor en X. bulge: cuánto se abomban los costados."""
        bm = bmesh.new()
        face = bm.faces.new([bm.verts.new((-width / 2, y, z)) for y, z in points])
        moved = bmesh.ops.extrude_face_region(bm, geom=[face])
        bmesh.ops.translate(bm, vec=(width, 0, 0), verts=[v for v in moved["geom"] if isinstance(v, bmesh.types.BMVert)])
        wear = self._bevel(bm, bevel, segments)
        if bulge:
            ys, zs = [p[0] for p in points], [p[1] for p in points]
            middle, half = (min(ys) + max(ys)) / 2, (max(ys) - min(ys)) / 2
            sides = [f for f in bm.faces if abs(f.normal.x) > 0.9 and len(f.verts) > 4 or abs(f.normal.x) > 0.99]
            made = bmesh.ops.inset_region(bm, faces=sides, thickness=min(half * 0.45, 0.008), depth=0.0)
            del made
            for f in sides:
                for v in f.verts:
                    v.co.x += math.copysign(bulge, v.co.x)
        return self._merge(bm, material, Matrix.Translation((x, 0, 0)), wear=wear, along=along)

    def lathe(self, start, axis, rings, material, segments=24, smooth=True, round_edges=True):
        """Pieza de torno: rings = [(avance, radio)...] a lo largo de axis desde start."""
        marks = [0.0] * len(rings)
        if round_edges and len(rings) > 2:
            soft, marks = [rings[0]], [0.0]
            for before, here, after in zip(rings, rings[1:], rings[2:]):
                a, p, b = Vector(before), Vector(here), Vector(after)
                d1, d2 = p - a, b - p
                if d1.length < 1e-6 or d2.length < 1e-6:
                    continue
                cut = min(0.0007, d1.length * 0.3, d2.length * 0.3)
                cross = d1.normalized().x * d2.normalized().y - d1.normalized().y * d2.normalized().x
                if abs(cross) < 0.35:
                    soft.append(here)
                    marks.append(0.0)
                    continue
                p1, p2 = p - d1.normalized() * cut, p + d2.normalized() * cut
                soft += [tuple(p1), tuple((p1 + p2) / 2 * 0.6 + p * 0.4), tuple(p2)]
                marks += [0.0, 1.0 if cross < 0 else 0.0, 0.0]
            soft.append(rings[-1])
            marks.append(0.0)
            rings = soft
        bm = bmesh.new()
        rows, grain, wear = [], {}, {}
        for (along, radius), mark in zip(rings, marks):
            row = []
            for s in range(segments):
                angle = 2 * math.pi * s / segments
                r = max(radius, 1e-5)
                vertex = bm.verts.new((r * math.cos(angle), r * math.sin(angle), along))
                # El torno deja marcas en redondo: la veta va alrededor.
                grain[vertex] = (along, radius, 0.02 * math.cos(angle)) if material != "Wood" else tuple(vertex.co)
                if mark:
                    wear[vertex] = mark
                row.append(vertex)
            rows.append(row)
        for a, b in zip(rows, rows[1:]):
            for s in range(segments):
                bm.faces.new((a[s], a[(s + 1) % segments], b[(s + 1) % segments], b[s]))
        bm.faces.new(rows[0])
        bm.faces.new(rows[-1])
        turn = Vector(axis).normalized().to_track_quat('Z', 'Y').to_matrix().to_4x4()
        return self._merge(bm, material, Matrix.Translation(start) @ turn, smooth, grain, wear)

    def sweep(self, path, material, segments=12, flat=1.0, shape=None, closed=False):
        """Tubo por una lista de (punto, radio). flat aplasta la sección; shape(ángulo, avance) la deforma."""
        bm = bmesh.new()
        points = [Vector(p) for p, _ in path]
        count = len(points)
        rows, grain = [], {}
        normal, length = None, 0.0
        for i, (_, radius) in enumerate(path):
            if closed:
                tangent = (points[(i + 1) % count] - points[i - 1]).normalized()
            else:
                tangent = (points[min(i + 1, count - 1)] - points[max(i - 1, 0)]).normalized()
            if normal is None:
                normal = tangent.orthogonal().normalized()
            normal = (normal - tangent * normal.dot(tangent)).normalized()
            side = tangent.cross(normal)
            length += (points[i] - points[i - 1]).length if i else 0.0
            row = []
            for s in range(segments):
                angle = 2 * math.pi * s / segments
                r = radius * (shape(angle, length) if shape else 1.0)
                vertex = bm.verts.new(points[i] + r * math.cos(angle) * normal + r * flat * math.sin(angle) * side)
                grain[vertex] = (r * math.cos(angle), r * math.sin(angle), length)
                row.append(vertex)
            rows.append(row)
        pairs = list(zip(rows, rows[1:])) + ([(rows[-1], rows[0])] if closed else [])
        for a, b in pairs:
            for s in range(segments):
                bm.faces.new((a[s], a[(s + 1) % segments], b[(s + 1) % segments], b[s]))
        if not closed:
            bm.faces.new(rows[0])
            bm.faces.new(rows[-1])
        return self._merge(bm, material, grain=grain)

    def ribbon(self, path, height, thick, axis, material):
        """Cinta enrollada: sección ovalada, alta a lo largo del eje axis(z) y fina hacia fuera."""
        bm = bmesh.new()
        rows, grain, wear, length = [], {}, {}, 0.0
        for i, (point, _) in enumerate(path):
            point = Vector(point)
            out = (point - axis(point.z)).normalized()
            length += (point - Vector(path[i - 1][0])).length if i else 0.0
            row = []
            for k in range(8):
                angle = 2 * math.pi * k / 8
                a, b = height * math.cos(angle), thick * math.sin(angle)
                vertex = bm.verts.new(point + Vector((0, 0, a)) + out * b)
                grain[vertex] = (a, b, length)
                wear[vertex] = 0.8 if k in (1, 3) else 0.0
                row.append(vertex)
            rows.append(row)
        for a, b in zip(rows, rows[1:]):
            for s in range(8):
                bm.faces.new((a[s], a[(s + 1) % 8], b[(s + 1) % 8], b[s]))
        bm.faces.new(rows[0])
        bm.faces.new(rows[-1])
        return self._merge(bm, material, grain=grain, wear=wear)

    def ball(self, center, scale, material, rotation=(0, 0, 0), detail=16):
        bm = bmesh.new()
        bmesh.ops.create_uvsphere(bm, u_segments=detail, v_segments=max(detail * 5 // 8, 6), radius=1.0)
        bmesh.ops.transform(bm, matrix=Matrix.Diagonal((*scale, 1)), verts=bm.verts)
        return self._merge(bm, material, Matrix.Translation(center) @ euler(rotation))

    # ---- adornos

    def screw(self, center, axis, radius, material="SteelWorn", turn=30):
        """Tornillo avellanado con su ranura."""
        axis = Vector(axis).normalized()
        self.lathe(center, axis, [(-0.001, radius * 1.18), (0.0003, radius * 1.18), (0.0004, radius)], "Steel", 16)
        self.lathe(center, axis, [(0, radius), (radius * 0.28, radius * 0.94), (radius * 0.36, radius * 0.7)], material, 16)
        slot = axis.to_track_quat('Z', 'Y').to_matrix().to_4x4() @ Matrix.Rotation(math.radians(turn), 4, 'Z')
        bm = bmesh.new()
        bmesh.ops.create_cube(bm, size=1.0, matrix=Matrix.Diagonal((radius * 1.5, radius * 0.26, radius * 0.12, 1)))
        return self._merge(bm, "Cloth", Matrix.Translation(Vector(center) + axis * radius * 0.35) @ slot)

    def scroll(self, x, start, end, size, turns, material="Brass", radius=0.0005):
        """Grabado: un tallo ondulado con volutas a los lados, en el costado x (puntos Y, Z)."""
        a, b = Vector(start), Vector(end)
        along = (b - a).normalized()
        up = Vector((-along.y, along.x))
        stem = []
        for i in range(turns * 8 + 1):
            t = i / (turns * 8)
            p = a.lerp(b, t) + up * (size * 0.35 * math.sin(t * turns * math.pi))
            stem.append(((x, p.x, p.y), radius * (1 - 0.4 * t)))
        self.sweep(stem, material, 5)
        for k in range(turns):
            t = (k + 0.5) / turns
            way = 1 if k % 2 == 0 else -1
            root = a.lerp(b, t) + up * (size * 0.35 * way)
            heart = root - up * (way * size * 0.48) + along * size * 0.12
            curl = []
            for i in range(19):
                u = i / 18
                angle = math.pi * 2.6 * u
                r = size * 0.50 * (1 - u) ** 0.8 + size * 0.05
                d = up * (way * math.cos(angle)) + along * math.sin(angle)
                p = heart + d * r
                curl.append(((x, p.x, p.y), radius * (0.9 - 0.45 * u)))
            curl[0] = ((x, root.x, root.y), radius * 0.9)
            self.sweep(curl, material, 5)
            self.ball((x, heart.x, heart.y), (radius * 1.2, radius * 2, radius * 2), material, detail=8)
        return self

    def chain(self, path, size, material="SteelWorn"):
        """Eslabones ovalados por una lista de puntos, cada uno girado respecto al anterior."""
        for i, (a, b) in enumerate(zip(path, path[1:])):
            a, b = Vector(a), Vector(b)
            frame_ = (b - a).to_track_quat('Z', 'Y').to_matrix() @ Matrix.Rotation(math.radians(90 * (i % 2) + 20), 3, 'Z')
            middle, half = (a + b) / 2, (b - a).length * 0.5 + size * 0.55
            ring = []
            for k in range(14):
                angle = 2 * math.pi * k / 14
                ring.append((middle + frame_ @ Vector((size * 1.35 * math.sin(angle), 0, half * math.cos(angle))), size * 0.42))
            self.sweep(ring, material, 6, closed=True)
        return self

    def vertebra(self, center, size, axis=(0, 0, 1), back=(0, -1, 0)):
        """Vértebra: cuerpo con cintura, dos alas y la espina hacia atrás."""
        axis, back = Vector(axis).normalized(), Vector(back).normalized()
        side = axis.cross(back)
        place = Matrix.Translation(center) @ Matrix((side, back, axis)).transposed().to_4x4()
        s = size
        body = [(-0.42 * s, 0.50 * s), (-0.34 * s, 0.62 * s), (-0.10 * s, 0.48 * s), (0.10 * s, 0.48 * s), (0.34 * s, 0.62 * s), (0.42 * s, 0.50 * s)]
        first = len(self.meshes)
        self.lathe((0, 0, 0), (0, 0, 1), body, "Bone", 16, round_edges=False)
        self.sweep([((0, 0.40 * s, 0), 0.22 * s), ((0, 0.85 * s, -0.10 * s), 0.17 * s), ((0, 1.25 * s, -0.30 * s), 0.11 * s), ((0, 1.48 * s, -0.46 * s), 0.05 * s)], "Bone", 8, 1.5)
        for way in (-1, 1):
            self.sweep([((way * 0.35 * s, 0.22 * s, 0), 0.17 * s), ((way * 0.80 * s, 0.34 * s, 0.05 * s), 0.12 * s), ((way * 1.10 * s, 0.50 * s, 0.02 * s), 0.12 * s),
                        ((way * 1.20 * s, 0.55 * s, 0.0), 0.06 * s)], "Bone", 8)
        for mesh in self.meshes[first:]:
            mesh.transform(place)
        return self

    def skull(self, center, size, facing='Y', eyes="Ember", detail=56, teeth=True):
        """Calavera esculpida. Mira hacia +Y, +X o -X. size = medio alto aproximado."""
        turn = {'Y': 0, 'X': -90, '-X': 90, '-Y': 180}[facing]
        place = Matrix.Translation(center) @ Matrix.Rotation(math.radians(turn), 4, 'Z') @ Matrix.Scale(size, 4)
        first = len(self.meshes)
        bm = bmesh.new()
        columns, rows_count = detail, detail * 5 // 8
        heart = Vector((0, 0.10, -0.10))
        grain, wear, rows = {}, {}, []
        for i in range(1, rows_count):
            theta = math.pi * i / rows_count
            row = []
            for j in range(columns):
                u = 2 * math.pi * j / columns
                phi = u + 0.55 * math.sin(u)  # Más vértices hacia la cara (phi = pi).
                d = Vector((math.sin(theta) * math.sin(phi), -math.sin(theta) * math.cos(phi), math.cos(theta)))
                point = skull_surface(heart, d)
                vertex = bm.verts.new(point)
                grain[vertex] = tuple(point * size)
                wear[vertex] = 0.45
                row.append(vertex)
            rows.append(row)
        for a, b in zip(rows, rows[1:]):
            for s in range(columns):
                bm.faces.new((a[s], a[(s + 1) % columns], b[(s + 1) % columns], b[s]))
        bm.faces.new(rows[0])
        bm.faces.new(rows[-1])
        self._merge(bm, "Bone", grain=grain, wear=wear)
        for way in (-1, 1):
            if eyes:
                self.ball((way * 0.235, 0.42, 0.02), (0.060, 0.05, 0.060), eyes, detail=10)
        if teeth:
            for row, (z, high, count, width) in enumerate(((-0.475, 0.115, 8, 0.066), (-0.600, 0.10, 8, 0.060))):
                for i in range(count):
                    k = i - (count - 1) / 2
                    y = 0.625 - 0.0125 * k * k - 0.035 * row
                    bm = bmesh.new()
                    bmesh.ops.create_cube(bm, size=1.0, matrix=Matrix.Diagonal((width * 0.90, 0.09, high * (1 - 0.03 * abs(k)), 1)))
                    marks = self._bevel(bm, 0.018, 2)
                    self._merge(bm, "Bone", Matrix.Translation((k * width, y, z)) @ euler((0, 0, -k * 6)), wear=marks)
        for mesh in self.meshes[first:]:
            mesh.transform(place)
        return self

    def finish(self):
        objects = []
        for mesh in self.meshes:
            for name in MATERIAL_NAMES:
                mesh.materials.append(bpy.data.materials[name])
            obj = bpy.data.objects.new(self.name, mesh)
            bpy.context.collection.objects.link(obj)
            objects.append(obj)
        bpy.ops.object.select_all(action='DESELECT')
        for obj in objects:
            obj.select_set(True)
        obj = objects[0]
        bpy.context.view_layer.objects.active = obj
        if len(objects) > 1:
            bpy.ops.object.join()
        obj.name = obj.data.name = self.name
        obj.data.transform(Matrix.Translation(-self.origin))
        obj.location = self.origin
        # Normales ponderadas: caras planas lisas y cantos redondeados, sin sombras raras.
        modifier = obj.modifiers.new("Normales", 'WEIGHTED_NORMAL')
        modifier.keep_sharp = True
        obj.data.set_sharp_from_angle(angle=math.radians(50))
        return obj


def euler(rotation):
    """Giro en grados: primero X, luego Y, luego Z."""
    return Matrix.Rotation(math.radians(rotation[2]), 4, 'Z') @ Matrix.Rotation(math.radians(rotation[1]), 4, 'Y') \
        @ Matrix.Rotation(math.radians(rotation[0]), 4, 'X')


def curve(points, steps=6):
    """Suaviza una lista de (punto, radio) con Catmull-Rom."""
    out = []
    for i in range(len(points) - 1):
        around = [points[max(i - 1, 0)], points[i], points[i + 1], points[min(i + 2, len(points) - 1)]]
        p = [Vector((*q, r)) for q, r in around]
        for k in range(steps):
            t = k / steps
            v = 0.5 * (2 * p[1] + (p[2] - p[0]) * t + (2 * p[0] - 5 * p[1] + 4 * p[2] - p[3]) * t * t + (3 * p[1] - p[0] - 3 * p[2] + p[3]) * t ** 3)
            out.append((tuple(v[:3]), v[3]))
    return out + [points[-1]]


def ellipsoid(p, center, radii):
    x, y, z = p.x - center[0], p.y - center[1], p.z - center[2]
    a, b, c = radii
    k0 = math.sqrt((x / a) ** 2 + (y / b) ** 2 + (z / c) ** 2)
    k1 = math.sqrt((x / a ** 2) ** 2 + (y / b ** 2) ** 2 + (z / c ** 2) ** 2)
    return k0 * (k0 - 1) / k1 if k1 > 1e-6 else -min(radii)


def blend(a, b, k):
    h = max(k - abs(a - b), 0) / k
    return min(a, b) - h * h * k * 0.25


def skull_distance(p):
    q = Vector((abs(p.x), p.y, p.z))
    d = ellipsoid(q, (0, -0.10, 0.20), (0.60, 0.74, 0.60))                         # Cráneo.
    d = blend(d, ellipsoid(q, (0, 0.26, -0.20), (0.40, 0.38, 0.40)), 0.16)          # Cara.
    d = blend(d, ellipsoid(q, (0.21, 0.50, 0.215), (0.21, 0.13, 0.065)), 0.09)      # Arco de la ceja.
    d = blend(d, ellipsoid(q, (0.40, 0.36, -0.15), (0.13, 0.25, 0.085)), 0.08)      # Pómulo.
    d = blend(d, ellipsoid(q, (0, 0.40, -0.44), (0.27, 0.24, 0.13)), 0.10)          # Encía de arriba.
    d = blend(d, ellipsoid(q, (0, 0.30, -0.70), (0.29, 0.31, 0.12)), 0.06)          # Mentón.
    d = blend(d, ellipsoid(q, (0.31, 0.06, -0.50), (0.07, 0.17, 0.30)), 0.07)       # Rama de la mandíbula.
    d = blend(d, ellipsoid(q, (0, 0.62, -0.06), (0.05, 0.10, 0.12)), 0.06)          # Puente de la nariz.
    for center, radii, k in (((0.235, 0.66, 0.02), (0.165, 0.30, 0.150), 0.05), ((0.045, 0.70, -0.25), (0.055, 0.20, 0.105), 0.03),
                             ((0.66, 0.26, 0.06), (0.16, 0.22, 0.20), 0.12), ((0.42, 0.32, -0.40), (0.14, 0.20, 0.12), 0.08),
                             ((0, 0.66, -0.535), (0.24, 0.14, 0.020), 0.03)):
        d = -blend(-d, ellipsoid(q, center, radii), k)                              # Cuencas, nariz, sienes, mejillas y boca.
    return d


def skull_surface(heart, direction):
    """Primer punto de la calavera viniendo de fuera hacia el centro."""
    t = 1.35
    for _ in range(70):
        distance = skull_distance(heart + direction * t)
        if distance < 0.0012 or t < 0.12:
            break
        t -= distance * 0.7
    return heart + direction * max(t, 0.12)


def marker(name, location):
    empty = bpy.data.objects.new(name, None)
    empty.empty_display_size = 0.02
    empty.location = location
    bpy.context.collection.objects.link(empty)


# --------------------------------------------------------------------------- manos

# Dedos cerrados alrededor de un cilindro de unos 2 cm de radio (grados; negativo = hacia la palma).
FIST = {"Index": (-62, -72, -48), "Middle": (-64, -74, -48), "Ring": (-66, -76, -50), "Pinky": (-66, -78, -50), "Thumb": (-30, -38)}
TRIGGER = {**FIST, "Index": (-26, -48, -30), "Thumb": (16, 4)}
CUP = {"Index": (-34, -44, -30), "Middle": (-38, -46, -32), "Ring": (-40, -48, -32), "Pinky": (-42, -50, -34), "Thumb": (-34, -30)}

# Todos los huesos que se mueven solos en una toma de sacar el arma (tomas.py): la palma se queda con los metacarpos de los dedos.
HUESOS = ("Arm", "MetaThumb", "Thumb1", "Thumb2") + tuple(f"{finger}{i}" for finger in ("Index", "Middle", "Ring", "Pinky") for i in (1, 2, 3))

# Centro de lo que se empuña, en el espacio del brazo (palma hacia -Z).
GRIP_CENTER = Vector((0.0, 0.352, -0.030))


def hand(name, frame, curls, left=False, wrist=(0, 0, 0), thumb_spread=0.0, grip=GRIP_CENTER, split=(), fit=None, fit_fingers=None, finger_trees=None, spreads=None,
         keep_rig=False):
    """
    Mano (con antebrazo y manga) empuñando. frame: del espacio de la empuñadura (Z = eje que se agarra,
    Y = hacia delante, la palma queda a +X en la derecha y a -X en la izquierda) al del arma.
    split: dedos (o huesos: HUESOS) que salen como pieza aparte (<name>_<Dedo>, con el origen en el nudillo) para moverlos en el juego.
    fit: BVHTree del arma (en su espacio): los dedos de fit_fingers (todos si no se dice) se cierran desde estirados,
    falange a falange, hasta tocarla, en vez de quedarse con los ángulos de curls. finger_trees: lo que toca algún dedo
    en vez del arma entera (el índice, solo el gatillo: así no se queda en el guardamonte). spreads: cuánto se abre
    cada dedo hacia un lado antes de cerrarlo (grados).
    """
    rig = arm.build_armature()
    mesh = arm.build_mesh(rig, bpy.data.materials["Bone"], bpy.data.materials["Cloth"])
    for finger, angles in curls.items():
        for i, angle in enumerate(angles):
            bone = rig.pose.bones[f"{finger}{i + 1}"]
            bone.rotation_mode = 'XYZ'
            bone.rotation_euler = (math.radians(angle), 0, math.radians(thumb_spread) if finger == "Thumb" and i == 0 else 0)
    bone = rig.pose.bones["Hand"]
    bone.rotation_mode = 'XYZ'
    bone.rotation_euler = tuple(math.radians(a) for a in wrist)
    bpy.context.view_layer.update()
    delta = bone.matrix @ rig.data.bones["Hand"].matrix_local.inverted()
    mirror = Matrix.Diagonal((-1, 1, 1, 1)) if left else Matrix.Identity(4)
    place = frame @ mirror @ Matrix.Rotation(math.pi / 2, 4, 'Y') @ Matrix.Translation(-grip) @ delta.inverted()
    if fit is not None:
        place = rest_against(rig, place, fit)
        for finger in fit_fingers or curls:
            spread = (spreads or {}).get(finger, thumb_spread if finger == "Thumb" else 0.0)
            close_on(rig, place, (finger_trees or {}).get(finger, fit), finger, spread)

    if keep_rig:
        # Para editar la postura a mano en Blender: el esqueleto queda colocado y la malla lo sigue.
        # bake_rigged (o rig_flat_gun_hands.py export) la convierte después en la pieza fija del juego.
        rig.matrix_world = place
        rig.name = name + "_Rig"
        rig.show_in_front = True
        rig["split"] = ",".join(split)
        mesh.name = name
        return mesh
    rig.matrix_world = place
    return bake_rigged(rig, mesh, name, split)


def bake_rigged(rig, mesh, name, split=(), align_split=False):
    """
    La mano con su postura, fija en el espacio del arma, y lo de split como piezas aparte; borra el esqueleto. En split,
    dedos enteros ("Index") o huesos sueltos ("Index2"; "Arm", con el origen en la muñeca): ver HUESOS.
    align_split: cada dedo suelto lleva el giro de su primera falange, así su eje x es el del nudillo y en el juego
    se dobla como un dedo (WeaponPart.Turn gira en el eje x de la pieza); sin él, la pieza va sin girar.
    """
    bpy.context.view_layer.update()
    place = rig.matrix_world.copy()
    baked = bpy.data.meshes.new_from_object(mesh.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    baked.transform(place)
    if place.determinant() < 0:  # La izquierda es la derecha en espejo.
        baked.flip_normals()
    groups = {g.index: g.name for g in mesh.vertex_groups}
    first = {finger: rig.pose.bones.get(finger) or rig.pose.bones[f"{finger}1"] for finger in split}
    knuckles = {finger: place @ (bone.tail if finger == "Arm" else bone.head) for finger, bone in first.items()}
    turns = {finger: (place @ bone.matrix).to_3x3().normalized() if align_split else None for finger, bone in first.items()}
    if place.determinant() < 0 and align_split:  # En espejo no es un giro: con el eje x al revés sí, y el dedo se dobla hacia el mismo lado.
        turns = {finger: turn @ Matrix.Diagonal((-1, 1, 1)) for finger, turn in turns.items()}
    bpy.data.objects.remove(mesh)
    bpy.data.objects.remove(rig)
    baked.name = name
    obj = bpy.data.objects.new(name, baked)
    bpy.context.collection.objects.link(obj)
    for finger in split:
        # Cada falange va entera con un hueso: el dedo se separa sin cortar caras.
        verts = {v.index for v in baked.vertices if any(groups[g.group].startswith(finger) and g.weight > 0.5 for g in v.groups)}
        split_off(obj, verts, f"{name}_{finger}", knuckles[finger], turns[finger])
    return obj


# Hasta dónde se puede cerrar cada falange al ajustar los dedos (grados, hacia la palma).
CLOSE_LIMITS = {"Thumb": (-45, -60), "Index": (-85, -95, -70)}
CLOSE_LIMIT = (-90, -100, -75)


def finger_points(rig, place, finger):
    """Puntos a lo largo de los huesos del dedo, en el espacio del arma."""
    for bone in rig.pose.bones:
        if bone.name.startswith(finger) and bone.name[len(finger):].isdigit():
            head, tail = place @ bone.head, place @ bone.tail
            for k in range(6):
                yield head.lerp(tail, k / 5)


def rest_against(rig, place, tree, fingers=("Middle", "Ring", "Pinky"), contact=0.0015):
    """Con los dedos estirados, aparta la mano del arma lo justo para que la palma quede apoyada sin hundirse."""
    for finger in fingers:
        for bone in rig.pose.bones:
            if bone.name.startswith(finger) and bone.name[len(finger):].isdigit():
                bone.rotation_mode = 'XYZ'
                bone.rotation_euler = (0, 0, 0)
    bpy.context.view_layer.update()
    for _ in range(12):
        push = Vector()
        for finger in fingers:
            need = arm.FINGERS[finger][-1] + contact
            for point in finger_points(rig, place, finger):
                nearest = tree.find_nearest(point)[0]
                if nearest is not None and (point - nearest).length < need:
                    away = (point - nearest).normalized() * (need - (point - nearest).length)
                    if away.length > push.length:
                        push = away
        if push.length < 1e-5:
            break
        place = Matrix.Translation(push * 1.05) @ place
    return place


def close_on(rig, place, tree, finger, spread=0.0, step=3.0, contact=0.0035):
    """Cierra el dedo desde estirado hasta que toca lo que hay en tree (contact: holgura sobre el grosor del hueso)."""
    bones = [b for b in rig.pose.bones if b.name.startswith(finger) and b.name[len(finger):].isdigit()]
    bones.sort(key=lambda b: b.name)
    radius = (arm.THUMB if finger == "Thumb" else arm.FINGERS[finger])[-1] + contact

    def touches(chain):
        for bone in chain:
            head, tail = place @ bone.head, place @ bone.tail
            for k in range(6):
                if tree.find_nearest(head.lerp(tail, k / 5), radius)[0] is not None:
                    return True
        return False

    for bone in bones:
        bone.rotation_mode = 'XYZ'
        bone.rotation_euler = (0, 0, math.radians(spread) if bone is bones[0] else 0)
    bpy.context.view_layer.update()
    limits = CLOSE_LIMITS.get(finger, CLOSE_LIMIT)
    angles = [0.0] * len(bones)
    # Como un dedo de verdad: se doblan todas las falanges a la vez; cuando toca, siguen solo las de más allá.
    for first in range(len(bones)):
        chain = bones[first:]
        if touches(chain):
            break
        while True:
            moved = False
            for i in range(first, len(bones)):
                if angles[i] - step >= limits[i]:
                    angles[i] -= step
                    moved = True
            if not moved:
                break
            for i in range(first, len(bones)):
                bones[i].rotation_euler[0] = math.radians(angles[i])
            bpy.context.view_layer.update()
            if touches(chain):
                for i in range(first, len(bones)):
                    angles[i] = min(angles[i] + step, 0.0)
                    bones[i].rotation_euler[0] = math.radians(angles[i])
                bpy.context.view_layer.update()
                break
    if os.environ.get("HAND_DEBUG"):
        print(f"DEBUG {finger}: {angles}")


def split_off(obj, verts, name, origin, turn=None):
    """Saca esos vértices de obj a un objeto nuevo con el origen en origin (y girado como turn, si se da)."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    piece = bm.copy()
    bm.verts.ensure_lookup_table()
    bmesh.ops.delete(bm, geom=[bm.verts[i] for i in verts], context='VERTS')
    bm.to_mesh(obj.data)
    bm.free()
    piece.verts.index_update()
    bmesh.ops.delete(piece, geom=[v for v in piece.verts if v.index not in verts], context='VERTS')
    bmesh.ops.translate(piece, vec=-Vector(origin), verts=piece.verts)
    if turn is not None:
        bmesh.ops.rotate(piece, cent=(0, 0, 0), matrix=turn.inverted(), verts=piece.verts)
    data = bpy.data.meshes.new(name)
    piece.to_mesh(data)
    piece.free()
    for material in obj.data.materials:
        data.materials.append(material)
    child = bpy.data.objects.new(name, data)
    child.location = origin
    if turn is not None:
        child.rotation_euler = turn.to_euler()
    bpy.context.collection.objects.link(child)
    return child


def frame(origin=(0, 0, 0), pitch=0.0, yaw=0.0, roll=0.0):
    """Empuñadura en origin; pitch inclina el eje hacia delante, yaw gira la mano alrededor del eje."""
    return Matrix.Translation(origin) @ Matrix.Rotation(math.radians(roll), 4, 'Y') @ Matrix.Rotation(math.radians(-pitch), 4, 'X') \
        @ Matrix.Rotation(math.radians(yaw), 4, 'Z')


# --------------------------------------------------------------------------- guadaña

BLADE_RADIUS, BLADE_START, BLADE_SWEEP = 0.74, 104.0, 92.0


def build_scythe():
    part = Part("Scythe")
    rng = random.Random(7)
    knots = [(-0.17, 0.5), (0.19, 2.6), (0.56, 4.4), (0.71, 1.2), (0.86, 3.4)]

    def shaft(z):
        t = (z + 0.27) / 1.37
        grip = min(1.0, max(0.0, 1 - abs(z) / 0.10) + max(0.0, 1 - abs(z - 0.36) / 0.10))
        bend = (0.028 * math.sin(t * 4.1 + 1.6) + 0.010 * math.sin(t * 13)) * (1 - grip)
        return Vector((bend, 0.4 * bend, z))

    # Mástil de madera vieja: torcido, con surcos que giran despacio y nudos.
    def bark(angle, length):
        z = length - 0.27
        r = 1 + 0.035 * math.sin(3 * angle + 9 * z) + 0.022 * math.sin(7 * angle - 6 * z) + 0.014 * math.sin(11 * angle + 23 * z)
        for height, side in knots:
            near = math.exp(-((z - height) / 0.018) ** 2)
            r += near * (0.10 + 0.22 * max(0.0, math.cos(angle - side)) ** 3)
        return r

    part.sweep([(shaft(-0.27 + 1.37 * i / 150), 0.0158 + 0.0007 * math.sin(i * 0.31)) for i in range(151)], "Wood", 22, shape=bark)
    bottom, top = shaft(-0.27), shaft(1.10)

    # Tiras de cuero enrolladas donde se agarra, con el cabo colgando.
    for low, high in ((-0.088, 0.088), (0.272, 0.448)):
        turns = int((high - low) / 0.0100)
        wrap = []
        for i in range(turns * 16 + 1):
            t = i / (turns * 16)
            angle = 2 * math.pi * turns * t
            z = low + (high - low) * t
            r = 0.0170 + 0.0006 * math.sin(angle * 0.37)
            wrap.append((shaft(z) + Vector((r * math.cos(angle), r * math.sin(angle), 0)), 0.0026))
        # La tira es una cinta: alta a lo largo del mástil y fina hacia fuera.
        part.ribbon(wrap, 0.0054, 0.0017, shaft, "Wrap")
        for z in (low - 0.001, high + 0.001):
            part.lathe(shaft(z) - Vector((0, 0, 0.004)), (0, 0, 1), [(0, 0.0165), (0.0008, 0.0205), (0.0072, 0.0205), (0.008, 0.0165)], "Brass", 22)
    tail = shaft(0.272) + Vector((0.016, -0.010, 0.0))
    part.sweep(curve([(tail, 0.0030), (tail + Vector((0.010, -0.004, -0.022)), 0.0030), (tail + Vector((0.007, -0.008, -0.050)), 0.0028),
                      (tail + Vector((0.012, -0.006, -0.078)), 0.0016)]), "Wrap", 8, 0.35)

    # Contera con pincho y estrías.
    part.lathe(bottom + Vector((0, 0, -0.055)), (0, 0, 1), [(0, 0.0006), (0.018, 0.0055), (0.032, 0.0095), (0.034, 0.0125), (0.038, 0.0125), (0.040, 0.0100), (0.046, 0.0185),
                                                           (0.052, 0.0200), (0.084, 0.0205), (0.086, 0.0222), (0.092, 0.0222), (0.094, 0.0165)], "SteelWorn", 24)
    for k in range(6):
        angle = math.radians(60 * k)
        part.ball(bottom + Vector((0.0203 * math.cos(angle), 0.0203 * math.sin(angle), 0.013)), (0.0024, 0.0024, 0.0024), "Brass", detail=8)

    # Cuello: casquillo de acero, aros de latón, espinazo y cadena.
    part.lathe(top + Vector((0, 0, -0.150)), (0, 0, 1), [(0, 0.0165), (0.002, 0.0235), (0.010, 0.0245), (0.012, 0.0215), (0.016, 0.0215), (0.018, 0.0245), (0.026, 0.0235), (0.028, 0.0165)], "Brass", 28)
    part.lathe(top + Vector((0, 0, -0.124)), (0, 0, 1), [(0, 0.0180), (0.004, 0.0240), (0.030, 0.0215), (0.034, 0.0250), (0.042, 0.0250), (0.046, 0.0222), (0.110, 0.0255),
                                                        (0.122, 0.0285), (0.134, 0.0285), (0.140, 0.0240), (0.158, 0.0180), (0.172, 0.0085), (0.186, 0.0100), (0.196, 0.0062), (0.222, 0.0006)], "Steel", 28)
    for i in range(6):
        z = 0.880 - i * 0.030
        part.vertebra(shaft(z) + Vector((0, -0.0205, 0)), 0.0155 * (1 - 0.07 * i))
    links = []
    for i in range(30):
        angle = 2.2 + i * 0.62
        z = 0.925 + 0.0016 * i
        links.append(shaft(z) + Vector((0.0245 * math.cos(angle), 0.0245 * math.sin(angle), 0)))
    part.chain(links, 0.0030)
    start = links[0]
    fall = [start + Vector((0.004 * math.sin(i * 0.5), -0.004 - 0.0006 * i, -0.0125 * i)) for i in range(9)]
    part.chain(fall, 0.0030)
    part.skull(fall[-1] + Vector((0, 0, -0.018)), 0.0150, detail=24, eyes=None, teeth=False)
    part.skull(top + Vector((0.004, -0.031, -0.002)), 0.052, '-Y', detail=72)
    for way in (-1, 1):  # Cuernecillos de acero que abrazan la calavera.
        part.sweep(curve([(top + Vector((way * 0.020, 0.004, 0.018)), 0.0062), (top + Vector((way * 0.040, -0.008, 0.030)), 0.0054),
                          (top + Vector((way * 0.052, -0.020, 0.052)), 0.0036), (top + Vector((way * 0.046, -0.034, 0.076)), 0.0006)]), "Steel", 10)

    build_blade(part, top + Vector((-0.012, 0, 0.005)), rng)
    part.finish()
    hand("Scythe_HandR", frame((0, 0, 0), yaw=8), FIST, wrist=(-14, 0, 12))
    hand("Scythe_HandL", frame((0, 0, 0), yaw=-10), FIST, left=True, wrist=(-10, 0, 24))


def build_blade(part, root, rng):
    """Media luna que sale hacia la izquierda (-X) y cae; filo por dentro, acanaladura y lomo con púas."""
    first = math.radians(BLADE_START)
    center = root + Vector((-BLADE_RADIUS * math.cos(first), 0, -BLADE_RADIUS * math.sin(first)))

    def at(t, depth, y=0.0):
        angle = math.radians(BLADE_START + BLADE_SWEEP * t)
        return center + Vector(((BLADE_RADIUS - depth) * math.cos(angle), y, (BLADE_RADIUS - depth) * math.sin(angle)))

    def width(t):
        return 0.122 * (1 - t) ** 0.62 * (0.70 + 0.30 * min(1, t * 6)) + 0.0008

    count = 120
    notch = {rng.randrange(20, 112): rng.uniform(0.0015, 0.0045) for _ in range(9)}  # Mellas del filo.
    shape = ((0.00, 0.35), (0.018, 0.90), (0.10, 1.0), (0.20, 1.0), (0.235, 0.52), (0.40, 0.46), (0.435, 0.92), (0.66, 0.86), (0.685, 0.70), (0.90, 0.24), (1.0, 0.0))
    for name, low, high in (("Steel", 0, 8), ("Edge", 8, 10)):
        bm = bmesh.new()
        grain, wear, sides = {}, {}, {1: [], -1: []}
        for i in range(count + 1):
            t = i / count
            thick = 0.0056 * (1 - 0.72 * t)
            for way in (1, -1):
                row = []
                for k in range(low, high + 1):
                    depth, fat = shape[k]
                    if 0.20 < depth < 0.45:
                        fade = min(1.0, max(0.0, (0.78 - t) / 0.12)) * min(1.0, max(0.0, (t - 0.07) / 0.03))
                        fat = fat + (0.95 - fat) * (1 - fade)
                    reach = width(t) * depth - (notch.get(i, 0) * (1 - 0.6 * t) if depth == 1.0 else 0)
                    point = at(t, reach, way * thick * fat)
                    vertex = bm.verts.new(point)
                    grain[vertex] = (reach, 0.3 * way, t * BLADE_RADIUS * math.radians(BLADE_SWEEP))
                    wear[vertex] = {1: 1.0, 2: 0.5, 7: 0.5, 8: 0.8, 10: 1.0}.get(k, 0.0)
                    row.append(vertex)
                sides[way].append(row)
        for way, rows in sides.items():
            for a, b in zip(rows, rows[1:]):
                for s in range(high - low):
                    bm.faces.new((a[s], a[s + 1], b[s + 1], b[s]))
        if low == 0:
            for a, b, c, d in zip(sides[1], sides[1][1:], sides[-1], sides[-1][1:]):
                bm.faces.new((a[0], b[0], d[0], c[0]))
            bm.faces.new([*sides[1][0], *reversed(sides[-1][0])])
        part._merge(bm, name, grain=grain, wear=wear, outward=root.y)

    for i in range(4):  # Púas del lomo.
        t = 0.055 + i * 0.062
        size = 1 - 0.17 * i
        a, b, tip = at(t, 0.006), at(t + 0.040 * size, 0.006), at(t + 0.050 * size, -0.034 * size)
        bm = bmesh.new()
        thick = 0.0042
        ring = [bm.verts.new(v) for v in (a + Vector((0, thick, 0)), b + Vector((0, thick, 0)), b - Vector((0, thick, 0)), a - Vector((0, thick, 0)))]
        middle = [bm.verts.new(v) for v in (at(t + 0.020 * size, -0.013 * size, 0.0028), at(t + 0.043 * size, -0.013 * size, 0.0024),
                                            at(t + 0.043 * size, -0.013 * size, -0.0024), at(t + 0.020 * size, -0.013 * size, -0.0028))]
        point = bm.verts.new(tip)
        for s in range(4):
            bm.faces.new((ring[s], ring[(s + 1) % 4], middle[(s + 1) % 4], middle[s]))
            bm.faces.new((middle[s], middle[(s + 1) % 4], point))
        bm.faces.new(ring)
        part._merge(bm, "SteelWorn", wear={point: 1.0, **{v: 0.6 for v in middle}})

    # Runas talladas en la acanaladura: se encienden con las mejoras de la siega.
    runes = (((0, -1), (0, 1), (0.7, 0.4)), ((-0.5, -1), (0.1, 1), (0.6, -1)), ((0, 1), (0, -1), (0.6, -0.3), (0, 0.2)), ((-0.5, 1), (0.5, 0), (-0.5, -1)),
             ((0, -1), (0, 1), (-0.6, 0.3)), ((-0.5, -0.8), (0.5, -0.8), (0, 1), (-0.5, -0.8)), ((-0.5, 1), (-0.1, -1), (0.5, 0.6)), ((0, -1), (0, 1)), ((0.4, 1), (-0.4, 0.1), (0.4, -1)))
    for i, rune in enumerate(runes):
        t = 0.13 + i * 0.067
        high = width(t) * 0.072
        deep = width(t) * 0.318
        thick = 0.0056 * (1 - 0.72 * t)
        for way in (1, -1):
            stroke = [(at(t + u * high * 0.62 / (BLADE_RADIUS * math.radians(BLADE_SWEEP)), deep - v * high, way * thick * 0.49), 0.0012 * (1 - 0.05 * i)) for u, v in rune]
            part.sweep(stroke, "Ember", 5)

    # Abrazadera con remaches.
    part.box(root + Vector((0.006, 0, -0.036)), (0.064, 0.046, 0.058), "Steel", 0.006, (0, 12, 0))
    for z in (-0.061, -0.011):
        part.box(root + Vector((0.006 + (z + 0.036) * 0.2, 0, z)), (0.070, 0.052, 0.0085), "Brass", 0.002, (0, 12, 0))
    for way in (-1, 1):
        for dx, dz in ((-0.013, -0.036), (0.020, -0.036)):
            part.screw(root + Vector((dx, way * 0.0232, dz)), (0, way, 0), 0.0062, "Brass", 25 + 50 * dx * 1000)


# --------------------------------------------------------------------------- pistola

def trigger_guard(part, points, radius):
    part.sweep(curve([(p, radius) for p in points], 5), "Steel", 10, 1.5)


PISTOL_TRIGGER_PIVOT = (0, 0.046, 0.052)
PISTOL_HAMMER_PIVOT = (0, -0.050, 0.063)


def build_pistol():
    tilt = math.tan(math.radians(14))
    part = Part("Pistol")
    # Armazón: carril, empuñadura inclinada y cola de castor sobre la mano.
    part.profile([(-0.030 + 0.030 * tilt, 0.030), (0.020, 0.034), (0.030, 0.050), (0.146, 0.050), (0.150, 0.054), (0.150, 0.066), (-0.050, 0.066),
                  (-0.064, 0.059), (-0.060, 0.052), (-0.044, 0.046)], 0.0240, "Steel", 0.0020, segments=3)
    part.profile([(-0.026, 0.040), (0.022, 0.040), (0.019, 0.012), (0.013, 0.002), (0.013 - 0.030 * tilt, -0.028), (0.014 - 0.085 * tilt, -0.062), (-0.034 - 0.085 * tilt, -0.058),
                  (-0.035 - 0.030 * tilt, -0.020), (-0.030, 0.010)], 0.0240, "Steel", 0.0045, segments=3, along='Z')
    for i in range(9):  # Estrías delante y detrás de la empuñadura.
        z = -0.006 - i * 0.0054
        front = 0.0130 + (z - 0.002) * (0.25 if z > -0.028 else 0.373) + (0.0 if z > -0.028 else 0.0037)
        part.box((0, front, z), (0.013, 0.0022, 0.0020), "Steel", 0.0006)
        part.box((0, -0.0350 + z * tilt, z), (0.014, 0.0022, 0.0020), "Steel", 0.0006)
    for way in (-1, 1):  # Cachas de hueso talladas como un costillar, con una calavera en medio.
        part.profile([(-0.0195, 0.031), (0.0145, 0.031), (0.0115, 0.004), (0.0085 - 0.030 * tilt, -0.022), (0.0085 - 0.078 * tilt, -0.049), (-0.0270 - 0.078 * tilt, -0.047),
                      (-0.0275 - 0.030 * tilt, -0.020), (-0.0225, 0.010)], 0.0052, "Bone", 0.0016, way * 0.0136, along='Z')
        x = way * 0.0163
        for i in range(5):
            z = -0.0135 - i * 0.0070
            middle = -0.0075 + z * tilt
            for side in (-1, 1):
                part.sweep(curve([((x, middle + side * 0.0012, z), 0.0011), ((x + way * 0.0006, middle + side * 0.0070, z + 0.0022), 0.0012), ((x, middle + side * 0.0128, z - 0.0020), 0.0006)], 4), "Bone", 6)
        part.sweep([((x, -0.0075 + z * tilt, z), 0.0013 + 0.0004 * (i % 2)) for i, z in enumerate([-0.0095 - 0.0018 * k for k in range(20)])], "Bone", 6)
        part.lathe((way * 0.0155, -0.0045, 0.0075), (way, 0, 0), [(0, 0.0112), (0.0012, 0.0112), (0.0016, 0.0100), (0.0011, 0.0096), (0.0011, 0.001)], "Brass", 28)
        part.skull((way * 0.0150, -0.0045, 0.0085), 0.0078, 'X' if way > 0 else '-X', detail=32, teeth=False)
        part.screw((way * 0.0160, -0.0035, 0.0265), (way, 0, 0), 0.0024, "Brass", 20)
        part.screw((way * 0.0160, -0.0225, -0.0425), (way, 0, 0), 0.0024, "Brass", 70)
        # Pasadores y tornillos del armazón.
        part.lathe((way * 0.0115, 0.034, 0.0575), (way, 0, 0), [(0, 0.0026), (0.0012, 0.0026), (0.0015, 0.0018)], "SteelWorn", 14)
        part.lathe((way * 0.0115, -0.034, 0.0560), (way, 0, 0), [(0, 0.0022), (0.0012, 0.0022), (0.0015, 0.0015)], "SteelWorn", 14)
        part.screw((way * 0.0120, 0.134, 0.0575), (way, 0, 0), 0.0028, "SteelWorn", 10)
        part.scroll(way * 0.01205, (0.062, 0.0580), (0.124, 0.0580), 0.0075, 5)
    trigger_guard(part, [(0, 0.024, 0.050), (0, 0.0275, 0.030), (0, 0.036, 0.0175), (0, 0.054, 0.0155), (0, 0.069, 0.0200), (0, 0.0765, 0.034), (0, 0.078, 0.052)], 0.0026)
    # Palancas: retén de la corredera y seguro; botón del cargador.
    part.profile([(0.014, 0.0585), (0.044, 0.0600), (0.044, 0.0640), (0.018, 0.0645)], 0.0022, "SteelWorn", 0.0006, -0.0130)
    for i in range(4):
        part.box((-0.0143, 0.0185 + 0.0024 * i, 0.0615), (0.0010, 0.0010, 0.0048), "Steel", 0.0003)
    part.lathe((-0.0115, -0.047, 0.0600), (-1, 0, 0), [(0, 0.0048), (0.0022, 0.0048), (0.0026, 0.0038)], "SteelWorn", 18)
    part.profile([(-0.048, 0.0580), (-0.030, 0.0600), (-0.029, 0.0640), (-0.046, 0.0645)], 0.0022, "SteelWorn", 0.0006, -0.0135)
    part.lathe((-0.0115, 0.0235, 0.0330), (-1, 0, 0), [(0, 0.0038), (0.0026, 0.0038), (0.0030, 0.0030)], "SteelWorn", 16)
    # Carril de abajo con muescas.
    part.profile([(0.094, 0.0405), (0.142, 0.0405), (0.144, 0.0440), (0.144, 0.0515), (0.090, 0.0515), (0.090, 0.0440)], 0.0190, "Steel", 0.0012)
    for i in range(4):
        part.box((0, 0.1005 + i * 0.0110, 0.0405), (0.0200, 0.0042, 0.0026), "Cloth", 0.0005)
    # Cañón hueco, coronado.
    part.lathe((0, 0.090, 0.085), (0, 1, 0), [(0, 0.0082), (0.084, 0.0082), (0.086, 0.0098), (0.0905, 0.0098), (0.092, 0.0086), (0.0965, 0.0086), (0.0985, 0.0076), (0.0985, 0.0056),
                                              (0.0960, 0.0050), (0.066, 0.0048)], "SteelWorn", 28)
    part.lathe((0, 0.156, 0.085), (0, 1, 0), [(0, 0.0047), (0.002, 0.0047)], "Cloth", 14)
    part.finish()

    # El gatillo y el martillo van aparte, con el origen en su eje, para moverlos al disparar.
    trigger = Part("Pistol_Trigger", PISTOL_TRIGGER_PIVOT)
    trigger.sweep(curve([((0, 0.046, 0.052), 0.0030), ((0, 0.0505, 0.041), 0.0029), ((0, 0.0495, 0.031), 0.0025), ((0, 0.0530, 0.023), 0.0016)]), "Brass", 10, 1.5)
    trigger.finish()
    hammer = Part("Pistol_Hammer", PISTOL_HAMMER_PIVOT)  # Con agujero.
    ring = [((0, -0.0590 + 0.0055 * math.cos(a), 0.0800 + 0.0055 * math.sin(a)), 0.0023) for a in (2 * math.pi * k / 18 for k in range(18))]
    hammer.sweep(ring, "SteelWorn", 8, closed=True)
    hammer.box((0, -0.0555, 0.0690), (0.0060, 0.0060, 0.0150), "SteelWorn", 0.001, (-14, 0, 0))
    hammer.box((0, -0.0650, 0.0845), (0.0072, 0.0060, 0.0028), "SteelWorn", 0.0008, (28, 0, 0))
    hammer.finish()

    slide = Part("Pistol_Slide", (0, 0, 0.085))
    slide.profile([(-0.056, 0.0670), (0.172, 0.0670), (0.172, 0.0900), (0.1600, 0.1005), (-0.047, 0.1005), (-0.056, 0.0930)], 0.0262, "SteelWorn", 0.0030, segments=3)
    slide.profile([(-0.047, 0.0990), (0.158, 0.0990), (0.150, 0.1035), (-0.044, 0.1035)], 0.0110, "SteelWorn", 0.0010)  # Lomo plano.
    for i in range(26):
        slide.box((0, -0.028 + i * 0.0066, 0.1036), (0.0088, 0.0016, 0.0009), "Steel", 0.0002)
    for way in (-1, 1):
        for i in range(8):  # Estrías para tirar, detrás y delante.
            slide.box((way * 0.0130, -0.0475 + i * 0.0046, 0.0820), (0.0018, 0.0022, 0.0250), "Steel", 0.0005, (14, 0, 0))
        for i in range(5):
            slide.box((way * 0.0130, 0.1370 + i * 0.0046, 0.0800), (0.0018, 0.0022, 0.0200), "Steel", 0.0005, (14, 0, 0))
        slide.profile([(-0.006, 0.0700), (0.1320, 0.0700), (0.1320, 0.0712), (-0.006, 0.0712)], 0.0010, "Brass", 0.0002, way * 0.0130)
        slide.profile([(-0.006, 0.0905), (0.1320, 0.0905), (0.1320, 0.0917), (-0.006, 0.0917)], 0.0010, "Brass", 0.0002, way * 0.0130)
    slide.scroll(-0.01315, (0.000, 0.0808), (0.128, 0.0808), 0.0150, 7, radius=0.00065)
    slide.scroll(0.01315, (0.066, 0.0808), (0.128, 0.0808), 0.0150, 4, radius=0.00065)
    # Ventana de expulsión: hueco oscuro, recámara y uña extractora.
    slide.box((0.0095, 0.040, 0.0945), (0.0110, 0.0380, 0.0145), "Cloth", 0.0008)
    slide.lathe((0.0040, 0.0215, 0.0880), (0, 1, 0), [(0, 0.0105), (0.0350, 0.0105), (0.0360, 0.0098)], "Edge", 24)
    slide.box((0.0134, 0.0110, 0.0880), (0.0014, 0.0170, 0.0040), "Steel", 0.0005)
    # Miras con puntos de brasa.
    slide.profile([(0.1500, 0.1030), (0.1630, 0.1010), (0.1610, 0.1105), (0.1560, 0.1105)], 0.0034, "Steel", 0.0006)
    slide.ball((0, 0.1553, 0.1080), (0.0012, 0.0012, 0.0012), "Ember", detail=8)
    for way in (-1, 1):
        slide.profile([(-0.0510, 0.1005), (-0.0340, 0.1030), (-0.0410, 0.1105), (-0.0500, 0.1105)], 0.0062, "Steel", 0.0008, way * 0.0052)
        slide.ball((way * 0.0048, -0.0503, 0.1078), (0.0010, 0.0010, 0.0010), "Ember", detail=8)
    slide.lathe((0, -0.0552, 0.0790), (0, -1, 0), [(0, 0.0042), (0.0012, 0.0042), (0.0014, 0.0016), (0.0024, 0.0014)], "Steel", 16)
    slide.finish()

    mag = Part("Pistol_Mag", (0, -0.026, -0.058))
    mag.profile([(-0.034, 0.0), (0.005, 0.0), (0.010 - 0.088 * tilt, -0.066), (-0.036 - 0.088 * tilt, -0.063)], 0.0165, "SteelWorn", 0.0012, along='Z')
    mag.profile([(-0.064, -0.0600), (-0.012, -0.0630), (-0.008, -0.0680), (-0.010, -0.0725), (-0.058, -0.0700), (-0.066, -0.0665)], 0.0275, "Steel", 0.0026, segments=3)
    for i in range(5):  # Testigos: se ven las balas.
        z = -0.010 - i * 0.0100
        for way in (-1, 1):
            mag.lathe((way * 0.0078, -0.016 + z * tilt, z), (way, 0, 0), [(0, 0.0024), (0.0006, 0.0024)], "Cloth", 10)
            mag.ball((way * 0.0081, -0.016 + z * tilt, z), (0.0008, 0.0018, 0.0018), "Brass", detail=8)
    mag.finish()
    hand("Pistol_HandR", frame((0.0, -0.010, 0.010), pitch=8), TRIGGER, wrist=(-4, 0, 8), split=("Index",))
    marker("Pistol_Muzzle", (0, 0.192, 0.085))
    marker("Pistol_Eject", (0.016, 0.040, 0.096))


# --------------------------------------------------------------------------- metralleta

def build_smg():
    part = Part("Smg")
    # Cajón con tapa, placas laterales y empuñadura de madera con dedos marcados.
    part.profile([(-0.115, 0.040), (0.175, 0.040), (0.185, 0.050), (0.185, 0.088), (0.172, 0.100), (-0.100, 0.100), (-0.118, 0.085)],
                 0.0390, "Steel", 0.0045, segments=3)
    part.profile([(-0.096, 0.0975), (0.168, 0.0975), (0.160, 0.1035), (-0.090, 0.1035)], 0.0250, "Steel", 0.0016)
    for i in range(12):  # Aletas de ventilación sobre la recámara.
        part.box((0, 0.056 + i * 0.0084, 0.1040), (0.0230, 0.0030, 0.0040), "Steel", 0.0006)
    part.profile([(-0.060, 0.1030), (0.044, 0.1030), (0.040, 0.1062), (-0.056, 0.1062)], 0.0080, "Brass", 0.0008)
    part.profile([(-0.026, 0.044), (0.023, 0.044), (0.018, 0.026), (0.011, 0.020), (0.015, 0.008), (0.007, -0.002), (0.010, -0.014), (0.002, -0.024), (0.005, -0.036), (-0.001, -0.046),
                  (0.002, -0.062), (-0.041, -0.060), (-0.037, -0.030), (-0.030, 0.010)], 0.0300, "Wood", 0.0070, segments=4, along='Z')
    part.profile([(0.003, -0.0600), (-0.042, -0.0580), (-0.043, -0.0640), (0.003, -0.0660)], 0.0310, "SteelWorn", 0.0016)
    trigger_guard(part, [(0, 0.020, 0.042), (0, 0.0255, 0.024), (0, 0.036, 0.0125), (0, 0.056, 0.0110), (0, 0.072, 0.0165), (0, 0.080, 0.028), (0, 0.082, 0.044)], 0.0029)
    part.sweep(curve([((0, 0.046, 0.044), 0.0031), ((0, 0.0510, 0.034), 0.0030), ((0, 0.0500, 0.024), 0.0026), ((0, 0.0535, 0.015), 0.0017)]), "Brass", 10, 1.5)
    # Culata de madera con carrillera, cantonera atornillada y anilla.
    part.profile([(-0.112, 0.092), (-0.112, 0.050), (-0.135, 0.040), (-0.165, 0.031), (-0.250, -0.002), (-0.330, -0.032), (-0.341, 0.000), (-0.344, 0.036), (-0.340, 0.072), (-0.260, 0.080),
                  (-0.200, 0.085), (-0.150, 0.083), (-0.128, 0.090)], 0.0310, "Wood", 0.0095, segments=4)
    part.profile([(-0.327, -0.036), (-0.337, -0.036), (-0.350, 0.000), (-0.354, 0.036), (-0.349, 0.076), (-0.338, 0.076), (-0.343, 0.036), (-0.340, 0.000)], 0.0330, "SteelWorn", 0.0020)
    part.profile([(-0.104, 0.094), (-0.104, 0.047), (-0.118, 0.043), (-0.122, 0.090)], 0.0400, "SteelWorn", 0.0020)
    for way in (-1, 1):
        part.screw((way * 0.0155, -0.140, 0.062), (way, 0, 0), 0.0040, "Brass", 35)
        part.lathe((way * 0.0150, -0.235, 0.045), (way, 0, 0), [(0, 0.0165), (0.0014, 0.0165), (0.0019, 0.0150), (0.0012, 0.0144), (0.0012, 0.001)], "Brass", 32)
        part.skull((way * 0.0135, -0.235, 0.046), 0.0112, 'X' if way > 0 else '-X', detail=32, teeth=False)
    part.sweep([((0.011 * math.cos(a), -0.285, -0.026 + 0.009 * math.sin(a)), 0.0017) for a in (2 * math.pi * k / 18 for k in range(18))], "SteelWorn", 7, closed=True)
    # Cañón dentro de una camisa perforada, con aros.
    part.lathe((0, 0.180, 0.072), (0, 1, 0), [(0, 0.0225), (0.006, 0.0235), (0.012, 0.0225), (0.014, 0.0178), (0.100, 0.0178), (0.101, 0.0192), (0.106, 0.0192), (0.107, 0.0178), (0.194, 0.0178),
                                              (0.196, 0.0208), (0.206, 0.0208), (0.209, 0.0185), (0.210, 0.0125)], "Steel", 32)
    for row in range(8):
        for k in range(6):
            angle = math.radians(k * 60 + (30 if row % 2 else 0))
            direction = Vector((math.cos(angle), 0, math.sin(angle)))
            spot = Vector((0, 0.2035 + (row % 4) * 0.0205 + (0.0935 if row > 3 else 0), 0.072)) + direction * 0.0171
            part.lathe(spot, direction, [(0, 0.0068), (0.0011, 0.0068), (0.0013, 0.0058), (0.0007, 0.0052), (0.0007, 0.0005)], "SteelWorn", 14)
            part.lathe(spot, direction, [(0, 0.0050), (0.00085, 0.0050)], "Cloth", 12, False)
    part.lathe((0, 0.385, 0.072), (0, 1, 0), [(0, 0.0105), (0.026, 0.0105), (0.029, 0.0150), (0.034, 0.0165), (0.068, 0.0165), (0.074, 0.0178), (0.078, 0.0168), (0.078, 0.0105), (0.072, 0.0078),
                                              (0.040, 0.0070)], "SteelWorn", 32)
    part.lathe((0, 0.426, 0.072), (0, 1, 0), [(0, 0.0069), (0.002, 0.0069)], "Cloth", 14)
    for i in range(3):
        for k in range(5):
            angle = math.radians(18 + 36 * k)
            direction = Vector((math.cos(angle), 0, math.sin(angle)))
            part.box(Vector((0, 0.4245 + i * 0.0105, 0.072)) + direction * 0.0156, (0.0040, 0.0048, 0.0062), "Cloth", 0.0006, (0, -math.degrees(angle), 0))
    # Empuñadura delantera torneada.
    part.profile([(0.194, 0.060), (0.248, 0.060), (0.244, 0.046), (0.236, 0.041), (0.206, 0.041), (0.198, 0.046)], 0.0290, "Steel", 0.0026, segments=3)
    part.lathe((0, 0.221, 0.046), (0, -0.10, -1), [(0, 0.0120), (0.003, 0.0150), (0.008, 0.0150), (0.010, 0.0132)], "Brass", 24)
    part.lathe((0, 0.221, 0.040), (0, -0.10, -1), [(0, 0.0128), (0.008, 0.0156), (0.018, 0.0166), (0.026, 0.0152), (0.034, 0.0165), (0.044, 0.0150), (0.052, 0.0163), (0.062, 0.0149), (0.072, 0.0168),
                                                  (0.088, 0.0180), (0.096, 0.0168), (0.100, 0.0110)], "Wood", 24, round_edges=False)
    part.lathe((0, 0.2115, -0.0560), (0, -0.10, -1), [(0, 0.0125), (0.003, 0.0125), (0.0055, 0.0085)], "Brass", 20)
    # Miras: alza con orejas y punto con aro.
    part.box((0, -0.078, 0.1065), (0.0240, 0.0240, 0.0070), "SteelWorn", 0.0015)
    for way in (-1, 1):
        part.profile([(-0.090, 0.108), (-0.068, 0.108), (-0.073, 0.1215), (-0.085, 0.1215)], 0.0038, "SteelWorn", 0.0010, way * 0.0085)
        part.ball((way * 0.0085, -0.0872, 0.1150), (0.0011, 0.0011, 0.0011), "Ember", detail=8)
    part.lathe((0, -0.0800, 0.1150), (0, 1, 0), [(0, 0.0052), (0.004, 0.0052), (0.004, 0.0030), (0, 0.0030)], "Steel", 20)
    part.profile([(0.3765, 0.090), (0.3890, 0.090), (0.3850, 0.1080), (0.3800, 0.1080)], 0.0034, "Steel", 0.0007)
    for way in (-1, 1):
        part.profile([(0.3745, 0.090), (0.3910, 0.090), (0.3880, 0.1120), (0.3780, 0.1120)], 0.0026, "Steel", 0.0007, way * 0.0082)
    part.ball((0, 0.3793, 0.1055), (0.0013, 0.0013, 0.0013), "Ember", detail=8)
    # Costados: molduras, grabado, remaches, selector y placa.
    for way in (-1, 1):
        for low in (0.0455, 0.0925):
            part.profile([(-0.098, low), (0.172, low), (0.172, low + 0.0014), (-0.098, low + 0.0014)], 0.0012, "Brass", 0.0003, way * 0.0195)
        for y in (-0.092, 0.168):
            for z in (0.0530, 0.0865):
                part.screw((way * 0.0195, y, z), (way, 0, 0), 0.0030, "SteelWorn", y * 900 + z * 3000)
        part.lathe((way * 0.0190, -0.066, 0.0700), (way, 0, 0), [(0, 0.0160), (0.0014, 0.0160), (0.0020, 0.0145), (0.0012, 0.0138), (0.0012, 0.001)], "Brass", 32)
        part.skull((way * 0.0180, -0.066, 0.0712), 0.0108, 'X' if way > 0 else '-X', detail=36, teeth=False)
    part.scroll(-0.0196, (-0.042, 0.0700), (0.160, 0.0700), 0.0260, 7, radius=0.0009)
    part.scroll(0.0196, (0.086, 0.0700), (0.160, 0.0700), 0.0250, 3, radius=0.0009)
    part.lathe((-0.0190, 0.010, 0.0520), (-1, 0, 0), [(0, 0.0058), (0.0024, 0.0058), (0.0030, 0.0045)], "SteelWorn", 20)
    part.box((-0.0222, 0.018, 0.0530), (0.0026, 0.0200, 0.0044), "SteelWorn", 0.0010, (8, 0, 0))
    part.ball((-0.0196, 0.034, 0.0560), (0.0006, 0.0016, 0.0016), "Ember", detail=8)
    part.box((0.0186, 0.045, 0.0820), (0.0030, 0.0620, 0.0180), "Cloth", 0.0006)
    part.profile([(0.012, 0.0905), (0.078, 0.0905), (0.078, 0.0935), (0.012, 0.0935)], 0.0030, "SteelWorn", 0.0007, 0.0198)
    part.profile([(0.088, 0.030), (0.152, 0.030), (0.156, 0.042), (0.084, 0.042)], 0.0360, "SteelWorn", 0.0020)  # Brocal del tambor.
    part.finish()

    bolt = Part("Smg_Bolt", (0.020, 0.045, 0.082))
    bolt.box((0.0186, 0.045, 0.082), (0.0044, 0.0540, 0.0150), "Edge", 0.0012)
    for i in range(5):
        bolt.box((0.0208, 0.027 + i * 0.0042, 0.082), (0.0008, 0.0015, 0.0115), "Steel", 0.0002)
    bolt.lathe((0.019, 0.062, 0.082), (1, 0.15, 0.1), [(0, 0.0048), (0.003, 0.0048), (0.004, 0.0036), (0.015, 0.0036), (0.017, 0.0070), (0.020, 0.0082), (0.027, 0.0082), (0.030, 0.0066), (0.031, 0.0040)], "Brass", 20)
    bolt.finish()

    # Tambor: carcasa con nervios, remaches, radios y una calavera en la tapa.
    mag = Part("Smg_Mag", (0, 0.120, 0.040))
    heart = Vector((0, 0.120, -0.018))
    mag.lathe(heart + Vector((-0.027, 0, 0)), (1, 0, 0), [(0, 0.0500), (0.002, 0.0550), (0.005, 0.0570), (0.009, 0.0570), (0.011, 0.0548), (0.0245, 0.0548), (0.0255, 0.0562), (0.0285, 0.0562), (0.0295, 0.0548),
                                                          (0.043, 0.0548), (0.045, 0.0570), (0.049, 0.0570), (0.052, 0.0550), (0.054, 0.0500)], "SteelWorn", 48)
    for way in (-1, 1):
        mag.lathe(heart + Vector((way * 0.0255, 0, 0)), (way, 0, 0), [(0, 0.0480), (0.0022, 0.0470), (0.0026, 0.0440), (0.0012, 0.0430), (0.0012, 0.0210), (0.0030, 0.0200), (0.0042, 0.0185), (0.0030, 0.0172), (0.0030, 0.001)], "Steel", 40)
        for k in range(12):
            angle = math.radians(k * 30 + 15)
            mag.ball(heart + Vector((way * 0.0274, 0.0455 * math.cos(angle), 0.0455 * math.sin(angle))), (0.0013, 0.0019, 0.0019), "Brass", detail=8)
            mag.box(heart + Vector((way * 0.0268, 0.0320 * math.cos(angle), 0.0320 * math.sin(angle))), (0.0024, 0.0200, 0.0030 if k % 2 else 0.0046), "Brass" if k % 2 else "SteelWorn", 0.0008, (math.degrees(angle), 0, 0))
        mag.skull(heart + Vector((way * 0.0250, 0, 0.0020)), 0.0145, 'X' if way > 0 else '-X', detail=40, teeth=False)
    mag.box((0, 0.120, 0.034), (0.0270, 0.0460, 0.0260), "SteelWorn", 0.0020)
    mag.finish()
    hand("Smg_HandR", frame((0.0, -0.006, 0.004), pitch=8), TRIGGER, wrist=(-4, 0, 8))
    hand("Smg_HandL", frame((0, 0.216, 0.000), pitch=-6, yaw=-24), FIST, left=True, wrist=(-10, 0, -16))
    marker("Smg_Muzzle", (0, 0.468, 0.072))
    marker("Smg_Eject", (0.024, 0.048, 0.084))


# --------------------------------------------------------------------------- granada

def build_grenade():
    part = Part("Grenade")
    part.skull((0, 0.002, 0), 0.058, detail=110)
    # Fleje de acero con remaches que cierra el cráneo, por detrás de la cara.
    band = []
    for k in range(48):
        angle = 2 * math.pi * k / 48
        direction = Vector((math.sin(angle), -0.16, math.cos(angle)))
        point = skull_surface(Vector((0, -0.16, 0.10)), direction.normalized())
        band.append((Vector((0, 0.002, 0)) + point * 0.058 * 1.004, 0.0034))
    part.sweep(band, "SteelWorn", 8, closed=True)
    for k in range(0, 48, 6):
        point = band[k][0]
        part.ball(point + (point - Vector((0, -0.007, 0.006))).normalized() * 0.0030, (0.0022, 0.0022, 0.0022), "Brass", detail=8)
    # Espoleta de latón moleteada.
    part.lathe((0, -0.004, 0.036), (0, 0, 1), [(0, 0.0250), (0.004, 0.0235), (0.007, 0.0200), (0.010, 0.0190)], "Steel", 28)
    part.lathe((0, -0.004, 0.043), (0, 0, 1), [(0, 0.0170), (0.002, 0.0178), (0.009, 0.0178), (0.011, 0.0165), (0.012, 0.0125), (0.024, 0.0125), (0.025, 0.0108), (0.030, 0.0108), (0.0315, 0.0090)], "Brass", 28)
    for k in range(24):
        angle = 2 * math.pi * k / 24
        part.box((0.0178 * math.cos(angle), -0.004 + 0.0178 * math.sin(angle), 0.0485), (0.0014, 0.0022, 0.0062), "Brass", 0.0005, (0, 0, math.degrees(angle)))
    part.lathe((0, -0.004, 0.0610), (0, 0, 1), [(0, 0.0128), (0.0006, 0.0136), (0.0020, 0.0136), (0.0026, 0.0128)], "Wrap", 24)
    # La cara mira al jugador; la palanca queda bajo los dedos.
    turn = Matrix.Translation((0, -0.004, 0)) @ Matrix.Rotation(math.radians(140), 4, 'Z') @ Matrix.Translation((0, 0.004, 0))
    for mesh in part.meshes:
        mesh.transform(turn)
    part.finish()
    lever = Part("Grenade_Lever", (0, -0.010, 0.072))
    path = curve([((0, 0.008, 0.0752), 1), ((0, -0.010, 0.0764), 1), ((0, -0.028, 0.0715), 1), ((0, -0.044, 0.0560), 1), ((0, -0.0525, 0.0330), 1), ((0, -0.0545, 0.0050), 1), ((0, -0.0590, -0.0060), 1)], 6)
    outside = [Vector(p) for p, _ in path]
    lever.profile([(p.y, p.z) for p in outside] + [(p.y + 0.0020 * n[0], p.z + 0.0020 * n[1]) for p, n in reversed([(p, lever_normal(outside, i)) for i, p in enumerate(outside)])], 0.0135, "SteelWorn", 0.0006)
    for way in (-1, 1):  # Nervios estampados.
        lever.sweep([((way * 0.0040, p.y - 0.0002 * n[0], p.z - 0.0002 * n[1]), 0.0010) for p, n in ((p, lever_normal(outside, i)) for i, p in enumerate(outside)) if -0.052 < p.y < -0.012], "SteelWorn", 6)
    for mesh in lever.meshes:
        mesh.transform(turn)
    lever.finish()
    pin = Part("Grenade_Pin", (0.016, -0.004, 0.062))
    for dy in (-0.0009, 0.0009):  # Pasador de dos patas, abiertas al final.
        pin.sweep(curve([((0.0185, -0.004 + dy * 0.6, 0.066), 0.0010), ((-0.0150, -0.004 + dy, 0.066), 0.0010), ((-0.0210, -0.004 + dy * 4, 0.066 + dy * 2), 0.0008)], 4), "Edge", 7)
    ring = [((0.0185 + 0.0145 + 0.0145 * math.cos(a), -0.004 + 0.0035 * math.sin(a), 0.066 + 0.0145 * math.sin(a)), 0.0016) for a in (2 * math.pi * k / 30 for k in range(30))]
    pin.sweep(ring, "Edge", 8, closed=True)
    pin.sweep([((0.0185 + 0.0026 * math.cos(a), -0.004, 0.066 + 0.0026 * math.sin(a)), 0.0010) for a in (2 * math.pi * k / 12 for k in range(12))], "Edge", 6, closed=True)
    pin.finish()
    # La palma debajo y detrás, los dedos alrededor.
    hand("Grenade_HandR", frame((0, 0, -0.010), yaw=0), CUP, wrist=(0, 0, 8), grip=Vector((0.002, 0.368, -0.047)))


def lever_normal(points, i):
    """Hacia dentro (hacia la granada) en el plano Y-Z."""
    tangent = (points[min(i + 1, len(points) - 1)] - points[max(i - 1, 0)]).normalized()
    return (-tangent.z, tangent.y)


# --------------------------------------------------------------------------- comprobación y exportación

GROUPS = ("Scythe", "Pistol", "Smg", "Grenade")
VIEWS = {  # arma: lista de (posición de cámara, punto al que mira, focal)
    "Scythe": [((-0.5, 3.4, 0.9), (-0.25, 0, 0.55), 50), ((0.15, -0.62, 0.45), (0.0, 0.2, 0.2), 28)],
    "Pistol": [((-0.42, 0.16, 0.06), (0, 0.04, 0.03), 50), ((-0.10, -0.40, 0.21), (0, 0.15, 0.04), 35)],
    "Smg": [((-0.78, 0.22, 0.22), (0, 0.06, 0.02), 42), ((-0.12, -0.55, 0.26), (0, 0.2, 0.02), 35)],
    "Grenade": [((-0.20, 0.34, 0.13), (0, 0, 0.0), 50), ((-0.10, -0.40, 0.21), (0, 0.10, 0.0), 45)],
}


def render_previews(folder, weapons=GROUPS):
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_EEVEE'
    scene.render.resolution_x, scene.render.resolution_y = 900, 640
    world = bpy.data.worlds.new("World")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.45, 0.50, 0.58, 1)
    scene.world = world
    sun = bpy.data.objects.new("Sol", bpy.data.lights.new("Sol", 'SUN'))
    sun.data.energy = 4
    sun.rotation_euler = (math.radians(48), 0, math.radians(-35))
    bpy.context.collection.objects.link(sun)
    camera = bpy.data.objects.new("Camara", bpy.data.cameras.new("Camara"))
    camera.data.clip_start = 0.01
    bpy.context.collection.objects.link(camera)
    scene.camera = camera
    for group, views in VIEWS.items():
        if group not in weapons:
            continue
        for obj in bpy.data.objects:
            if obj.type == 'MESH':
                obj.hide_render = obj.name.split("_")[0] != group
        for i, (position, target, lens) in enumerate(views):
            camera.location = position
            camera.data.lens = lens
            camera.rotation_euler = (Vector(target) - Vector(position)).to_track_quat('-Z', 'Y').to_euler()
            scene.render.filepath = os.path.join(folder, f"{group}_{i}.png")
            bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(camera)
    bpy.data.objects.remove(sun)


def bake_hands(meshes):
    for obj in meshes:
        if obj.name.endswith(("_HandR", "_HandL")):
            arm.bake_light([obj] + [o for o in meshes if o.name.startswith(obj.name + "_")])


def parse_args():
    """<raiz> [armas...] [carpeta_renders] -> (raiz, armas, carpeta_renders o None)."""
    argv = sys.argv[sys.argv.index("--") + 1:]
    weapons = [a for a in argv[1:] if a in GROUPS]
    others = [a for a in argv[1:] if a not in GROUPS]
    return argv[0], weapons or list(GROUPS), others[0] if others else None


def export_weapons(root, weapons, suffix="", smooth='OFF'):
    """Un FBX por arma con sus piezas, sus manos y sus marcas, en Resources/Arsenal/<Arma>/."""
    for group in weapons:
        folder = os.path.join(root, "Assets", "_Project", "Resources", "Arsenal", group)
        os.makedirs(folder, exist_ok=True)
        bpy.ops.object.select_all(action='DESELECT')
        for obj in bpy.data.objects:
            obj.select_set(obj.type in {'MESH', 'EMPTY'} and obj.name.split("_")[0] == group)
        bpy.ops.export_scene.fbx(
            filepath=os.path.join(folder, f"{group}{suffix}.fbx"), use_selection=True, object_types={'EMPTY', 'MESH'},
            apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y', bake_anim=False,
            use_mesh_modifiers=True, mesh_smooth_type=smooth, colors_type='LINEAR')
        print(f"ARSENAL exportado {group}/{group}{suffix}.fbx")


def main():
    root, weapons, renders = parse_args()
    builders = {"Scythe": build_scythe, "Pistol": build_pistol, "Smg": build_smg, "Grenade": build_grenade}
    arm.reset_scene()
    build_materials()
    for group in weapons:
        builders[group]()
    meshes = [obj for obj in bpy.data.objects if obj.type == 'MESH']
    bpy.context.view_layer.update()
    for group in weapons:  # Sombra de rincón: las piezas de un arma entre sí; cada mano (con sus dedos sueltos) por su cuenta.
        arm.bake_light([o for o in meshes if o.name.split("_")[0] == group and "_Hand" not in o.name])
    bake_hands(meshes)
    for obj in bpy.data.objects:
        if obj.type == 'MESH':
            print(f"ARSENAL {obj.name}: {sum(len(p.vertices) - 2 for p in obj.data.polygons)} triángulos")
    if renders:
        os.makedirs(renders, exist_ok=True)
        render_previews(renders, weapons)
    export_weapons(root, weapons)


if __name__ == "__main__":
    main()
