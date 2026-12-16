"""
Los árboles y las jardineras de la calle en low poly.

Uso:
    blender --background --factory-startup --python Tools/Blender/City/trees_toon.py -- <raiz_del_proyecto> [carpeta_renders]

Crea Assets/_Project/Art/City/Models/TreeToonA, B y C y PlanterToon.fbx, con tres niveles de detalle (dos la jardinera).
Después, en Unity: "Gran Vía/Preparar los árboles low poly".

La copa son bolas facetadas en la punta de las ramas. Datos que lee FoliageToon.shader en cada vértice:
    color r = cuánto se mece la bola, g = su turno para caerse (0 = la primera), b = luz que le llega
    uv0 y uv1.x = centro de la bola en el espacio de Unity: al morir la ciudad encoge hacia ahí y deja la rama pelada
"""

import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Matrix, Quaternion, Vector

COLORS = {"LeavesToon": (0.13, 0.30, 0.055), "HedgeToon": (0.10, 0.25, 0.06), "BarkToon": (0.16, 0.085, 0.045), "PlanterWood": (0.30, 0.14, 0.06)}


def material(name):
    made = bpy.data.materials.get(name)
    if made is None:
        made = bpy.data.materials.new(name)
        made.use_nodes = True
        bsdf = made.node_tree.nodes["Principled BSDF"]
        bsdf.inputs["Base Color"].default_value = (*COLORS[name], 1)
        bsdf.inputs["Roughness"].default_value = 0.9
    return made


class Builder:
    def __init__(self, materials):
        self.bm = bmesh.new()
        self.uv0, self.uv1 = self.bm.loops.layers.uv.new("UVMap"), self.bm.loops.layers.uv.new("Centro")
        self.color = self.bm.verts.layers.float_color.new("Col")
        self.materials = materials

    def _paint(self, faces, name, center=Vector()):
        for face in faces:
            face.material_index = self.materials.index(name)
            face.smooth = False
            for loop in face.loops:  # De Blender (x, y, z) a Unity (-x, z, -y).
                loop[self.uv0].uv = (-center.x, center.z)
                loop[self.uv1].uv = (-center.y, 0)

    def tube(self, path, name, sides):
        """Tubo de pocas caras por una lista de (punto, radio)."""
        rows, normal = [], None
        for i, (point, radius) in enumerate(path):
            tangent = (path[min(i + 1, len(path) - 1)][0] - path[max(i - 1, 0)][0]).normalized()
            normal = tangent.orthogonal().normalized() if normal is None else (normal - tangent * normal.dot(tangent)).normalized()
            side = tangent.cross(normal)
            row = []
            for s in range(sides):
                angle = 2 * math.pi * s / sides
                vertex = self.bm.verts.new(point + (normal * math.cos(angle) + side * math.sin(angle)) * radius)
                vertex[self.color] = (0, 1, 1, 1)
                row.append(vertex)
            rows.append(row)
        faces = [self.bm.faces.new((a[s], a[(s + 1) % sides], b[(s + 1) % sides], b[s])) for a, b in zip(rows, rows[1:]) for s in range(sides)]
        faces += [self.bm.faces.new(rows[0][::-1]), self.bm.faces.new(rows[-1])]
        self._paint(faces, name)

    def blob(self, center, size, name, detail, seed, sway, order, low, high):
        """Bola facetada y algo irregular, más plana por debajo."""
        made = bmesh.ops.create_icosphere(self.bm, subdivisions=detail, radius=1.0)["verts"]
        turn = Quaternion((0, 0, 1), seed * 2.4)
        for vertex in made:
            p = turn @ vertex.co
            p *= 1 + 0.11 * math.sin(3.3 * p.x + seed) * math.cos(2.9 * p.y - 2 * seed) + 0.08 * math.sin(4.1 * p.z + 3 * seed)
            p = Vector((p.x * size.x, p.y * size.y, (p.z if p.z > 0 else p.z * 0.72) * size.z))
            vertex.co = center + p
            light = min(1.0, max(0.0, 0.25 + 0.75 * (vertex.co.z - low) / (high - low)))
            vertex[self.color] = (sway, order, light, 1)
        self._paint({f for v in made for f in v.link_faces}, name, center)

    def box(self, center, size, name):
        made = bmesh.ops.create_cube(self.bm, size=1.0, matrix=Matrix.Translation(center) @ Matrix.Diagonal((*size, 1)))["verts"]
        for vertex in made:
            vertex[self.color] = (0, 1, 1, 1)
        self._paint({f for v in made for f in v.link_faces}, name)

    def done(self, name):
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
        bmesh.ops.triangulate(self.bm, faces=self.bm.faces)
        mesh = bpy.data.meshes.new(name)
        self.bm.to_mesh(mesh)
        self.bm.free()
        for slot in self.materials:
            mesh.materials.append(material(slot))
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.scene.collection.objects.link(obj)
        return obj


def tree(name, seed, height, spread, limbs):
    """Tronco corto y torcido, unas cuantas ramas gordas que se abren en dos y una bola de hojas en cada punta."""
    rng = random.Random(seed)
    fork = height * 0.34
    lean = Vector((rng.uniform(-0.18, 0.18), rng.uniform(-0.18, 0.18), 0))
    trunk = [(Vector((0, 0, -0.4)), 0.54), (Vector((0, 0, 0.05)), 0.47), (Vector((0, 0, 0.45)), 0.32), (lean * 0.6 + Vector((0, 0, fork * 0.55)), 0.27), (lean + Vector((0, 0, fork)), 0.30)]
    top = trunk[-1][0]
    branches, blobs = [], []
    start = rng.uniform(0, 6.28)
    for i in range(limbs):
        angle = start + 2 * math.pi * i / limbs + rng.uniform(-0.2, 0.2)
        out = Vector((math.cos(angle), math.sin(angle), 0))
        knee = top + out * spread * 0.42 + Vector((0, 0, height * rng.uniform(0.11, 0.16)))
        tip = top + out * spread * rng.uniform(0.88, 1.05) + Vector((0, 0, height * rng.uniform(0.21, 0.31)))
        branches.append(([(top - Vector((0, 0, 0.15)), 0.20), (knee, 0.145), (tip, 0.07)], 1))
        turn = Quaternion((0, 0, 1), rng.choice((-1, 1)) * rng.uniform(0.6, 0.9)) @ out
        twig = knee + turn * spread * 0.45 + Vector((0, 0, height * rng.uniform(0.20, 0.26)))
        branches.append(([(knee, 0.085), (twig, 0.04)], 2))
        branches.append(([(knee.lerp(tip, 0.55), 0.06), (knee.lerp(tip, 0.55) + out * 0.5 - turn * 0.5 + Vector((0, 0, 0.9)), 0.025)], 3))
        blobs.append((tip + Vector((0, 0, 0.25)), rng.uniform(1.45, 1.85)))
        if i % 2 == 0:
            blobs.append((twig + Vector((0, 0, 0.35)), rng.uniform(1.35, 1.65)))
    crown = top + Vector((rng.uniform(-0.4, 0.4), rng.uniform(-0.4, 0.4), height * 0.46))
    branches.append(([(top - Vector((0, 0, 0.1)), 0.16), (top.lerp(crown, 0.5) + Vector((0.12, -0.08, 0)), 0.10), (crown, 0.045)], 1))
    blobs.append((crown + Vector((0, 0, 0.1)), 2.05))
    low, high = min(c.z - r * 0.6 for c, r in blobs), max(c.z + r * 0.85 for c, r in blobs)
    order = list(range(len(blobs)))
    rng.shuffle(order)
    levels = []
    for level, (detail, depth, sides) in enumerate(((2, 3, (7, 5)), (2, 2, (5, 4)), (1, 1, (4, 3)))):
        part = Builder(["BarkToon", "LeavesToon"])
        part.tube(trunk if level < 2 else [trunk[1], trunk[-1]], "BarkToon", sides[0])
        for path, rank in branches:
            if rank <= depth:
                part.tube(path if level < 2 else [path[0], path[-1]], "BarkToon", sides[1])
        for i, (center, radius) in enumerate(blobs):
            grow = 1.0 if level < 2 else 1.12  # Con veinte caras la bola encoge: se compensa.
            size = Vector((radius, radius * 0.96, radius * 0.90)) * grow
            part.blob(center, size, "LeavesToon", detail, seed + i * 1.7, 0.35 + 0.65 * (center - top).length / spread * 0.8, (order[i] + 0.5) / len(blobs), low, high)
        levels.append(part.done(f"{name}_LOD{level}"))
    return levels


def planter():
    """Cajón de tablas con tres matas redondas."""
    levels = []
    for level, detail in enumerate((2, 1)):
        part = Builder(["PlanterWood", "HedgeToon"])
        if level == 0:
            for side in (-1, 1):
                for i in range(3):
                    part.box(Vector((0, side * 0.36, 0.14 + i * 0.20)), (1.84, 0.07, 0.175), "PlanterWood")
                    part.box(Vector((side * 0.92, 0, 0.14 + i * 0.20)), (0.07, 0.66, 0.175), "PlanterWood")
                for other in (-1, 1):
                    part.box(Vector((side * 0.93, other * 0.37, 0.34)), (0.13, 0.13, 0.68), "PlanterWood")
            part.box(Vector((0, 0, 0.32)), (1.80, 0.66, 0.46), "PlanterWood")
        else:
            part.box(Vector((0, 0, 0.33)), (1.94, 0.82, 0.66), "PlanterWood")
        for i, (x, r) in enumerate(((-0.57, 0.43), (0.02, 0.50), (0.59, 0.41))):
            part.blob(Vector((x, 0.02 * (-1) ** i, 0.70)), Vector((r, 0.40, r * 0.95)), "HedgeToon", detail, 3 + i * 2.1, 0.2, 1.0, 0.45, 1.2)
        levels.append(part.done(f"PlanterToon_LOD{level}"))
    return levels


def render(folder, name, levels):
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
    scene.collection.objects.link(sun)
    camera = bpy.data.objects.new("Camara", bpy.data.cameras.new("Camara"))
    scene.collection.objects.link(camera)
    scene.camera = camera
    size = max(levels[0].dimensions)
    for i, obj in enumerate(levels):
        obj.location.x = i * size * 1.1
    middle = Vector((size * 1.1 * (len(levels) - 1) / 2, 0, size * 0.42))
    camera.location = middle + Vector((0.15, -1, 0.02)) * size * 4.2
    camera.rotation_euler = (middle - camera.location).to_track_quat('-Z', 'Y').to_euler()
    scene.render.filepath = os.path.join(folder, name + ".png")
    bpy.ops.render.render(write_still=True)


def main():
    argv = sys.argv[sys.argv.index("--") + 1:]
    folder = os.path.join(argv[0], "Assets", "_Project", "Art", "City", "Models")
    for name, build in (
        ("TreeToonA", lambda: tree("TreeToonA", 11, 9.2, 3.1, 5)),
        ("TreeToonB", lambda: tree("TreeToonB", 23, 8.2, 3.4, 5)),
        ("TreeToonC", lambda: tree("TreeToonC", 37, 10.2, 2.7, 4)),
        ("PlanterToon", planter),
    ):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        levels = build()
        print(f"ARBOL {name}: {[len(o.data.polygons) for o in levels]} triángulos, {[round(d, 2) for d in levels[0].dimensions]} m")
        bpy.ops.object.select_all(action='SELECT')
        bpy.ops.export_scene.fbx(
            filepath=os.path.join(folder, name + ".fbx"), use_selection=True, object_types={'MESH'}, axis_forward='-Z', axis_up='Y',
            apply_scale_options='FBX_SCALE_ALL', bake_space_transform=True, mesh_smooth_type='FACE', bake_anim=False, colors_type='LINEAR')
        if len(argv) > 1:
            os.makedirs(argv[1], exist_ok=True)
            render(argv[1], name, levels)


if __name__ == "__main__":
    main()
