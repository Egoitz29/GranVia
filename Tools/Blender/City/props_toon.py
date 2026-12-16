"""
El mobiliario de la calle en low poly: farola, banco, bolardo, papelera, armario eléctrico, quiosco, marquesina,
boca de metro, carrito de café, mesa con sillas, sombrilla, fuente y monumento ecuestre.

Uso:
    blender --background --factory-startup --python Tools/Blender/City/props_toon.py -- <raiz_del_proyecto> [carpeta_renders] [pieza...]

Crea Assets/_Project/Art/City/Models/<Pieza>Toon.fbx. Después, en Unity: "Gran Vía/Preparar el mobiliario low poly".

Cada pieza ocupa lo mismo y mira hacia el mismo lado que la detallada (models.py), porque StreetDresser las coloca igual.
Casi todo va con un solo material, PropToon, que lee el color del vértice (lineal); su alfa dice el acabado:
    1 = mate, 0.6 = esmaltado, 0.2 = agua
Los cristales con luz y los carteles usan los materiales de siempre (LampGlow, PosterA, PosterB, PosterGlow, Glass).
"""

import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector

MATTE, GLOSS, WATER = 1.0, 0.6, 0.2
TEAL = (0.13, 0.42, 0.38)
TEAL_DARK = (0.09, 0.29, 0.28)
NAVY = (0.19, 0.21, 0.31)
WOOD = (0.78, 0.47, 0.25)
WOOD_DARK = (0.52, 0.29, 0.17)
STONE = (0.83, 0.76, 0.66)
STONE_LIGHT = (0.91, 0.86, 0.77)
STONE_DARK = (0.62, 0.55, 0.50)
RED = (0.84, 0.22, 0.18)
CREAM = (0.95, 0.89, 0.75)
GOLD = (0.94, 0.69, 0.22)
BRONZE = (0.45, 0.70, 0.60)
BRONZE_DARK = (0.27, 0.48, 0.43)
COFFEE = (0.30, 0.17, 0.11)
BLACK = (0.07, 0.07, 0.10)
BLUE = (0.20, 0.45, 0.72)
PURPLE = (0.45, 0.28, 0.58)
ORANGE = (0.93, 0.50, 0.22)
PINK = (0.90, 0.55, 0.62)
AQUA = (0.22, 0.58, 0.68)
GREY = (0.62, 0.66, 0.68)
GLOW_PREVIEW = {
    "LampGlow": (1, 0.75, 0.35), "PosterA": (0.7, 0.1, 0.1), "PosterB": (0.05, 0.28, 0.2),
    "PosterGlow": (0.1, 0.5, 0.7), "Glass": (0.6, 0.8, 0.9),
}


def linear(color):
    return [c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4 for c in color]


def material(name):
    made = bpy.data.materials.get(name)
    if made is None:
        made = bpy.data.materials.new(name)
        made.use_nodes = True
        nodes, links = made.node_tree.nodes, made.node_tree.links
        bsdf = nodes["Principled BSDF"]
        bsdf.inputs["Roughness"].default_value = 0.9
        if name == "PropToon":
            attribute = nodes.new("ShaderNodeVertexColor")
            attribute.layer_name = "Col"
            links.new(attribute.outputs["Color"], bsdf.inputs["Base Color"])
        else:
            bsdf.inputs["Base Color"].default_value = (*GLOW_PREVIEW[name], 1)
    return made


class Builder:
    def __init__(self, seed=1):
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.new("UVMap")
        self.color = self.bm.loops.layers.float_color.new("Col")
        self.materials = []
        self.rng = random.Random(seed)
        self.at = Matrix()  # Dónde se pone lo siguiente.

    def paint(self, faces, color, finish=MATTE, name="PropToon"):
        if name not in self.materials:
            self.materials.append(name)
        base = linear(color)
        for face in faces:
            face.material_index = self.materials.index(name)
            face.smooth = False
            tone = self.rng.uniform(0.95, 1.05)  # Cada cara, un pelo distinta.
            for loop in face.loops:
                loop[self.color] = (*(min(1, c * tone) for c in base), finish)

    def _close(self, verts, color, finish, name):
        faces = list(dict.fromkeys(f for v in verts for f in v.link_faces))
        bmesh.ops.recalc_face_normals(self.bm, faces=faces)
        self.paint(faces, color, finish, name)

    def _place(self, center, turn):
        return self.at @ Matrix.Translation(center) @ Euler([math.radians(a) for a in turn]).to_matrix().to_4x4()

    def box(self, center, size, color, turn=(0, 0, 0), finish=MATTE, taper=1.0, bevel=0.0, name="PropToon"):
        """Caja; taper estrecha la cara de arriba y bevel mata las aristas."""
        verts = bmesh.ops.create_cube(self.bm, size=1.0)["verts"]
        for v in verts:
            k = taper if v.co.z > 0 else 1.0
            v.co = Vector((v.co.x * size[0] * k, v.co.y * size[1] * k, v.co.z * size[2]))
        if bevel:
            edges = list(dict.fromkeys(e for v in verts for e in v.link_edges))
            verts = bmesh.ops.bevel(self.bm, geom=edges, offset=bevel, segments=1, affect='EDGES')["verts"]
        bmesh.ops.transform(self.bm, matrix=self._place(center, turn), verts=verts)
        self._close(verts, color, finish, name)

    def lathe(self, profile, sides, color, center=(0, 0, 0), turn=(0, 0, 0), finish=MATTE, ring=False, offset=0.0, name="PropToon"):
        """Gira un perfil de (radio, altura). Con ring el perfil es un anillo cerrado; si no, lleva tapas."""
        place, rows = self._place(center, turn), []
        for radius, z in profile:
            if radius < 1e-3:
                rows.append([self.bm.verts.new(place @ Vector((0, 0, z)))])
                continue
            angles = [2 * math.pi * (i + offset) / sides for i in range(sides)]
            rows.append([self.bm.verts.new(place @ Vector((radius * math.cos(a), radius * math.sin(a), z))) for a in angles])
        for a, b in list(zip(rows, rows[1:])) + ([(rows[-1], rows[0])] if ring else []):
            for i in range(sides):
                j = (i + 1) % sides
                corners = [a[0]] if len(a) == 1 else [a[i], a[j]]
                corners += [b[0]] if len(b) == 1 else [b[j], b[i]]
                self.bm.faces.new(corners)
        if not ring:
            for row in (rows[0], rows[-1]):
                if len(row) > 1:
                    self.bm.faces.new(row)
        self._close([v for row in rows for v in row], color, finish, name)

    def tube(self, path, sides, color, finish=MATTE, name="PropToon"):
        """Tubo de pocas caras por una lista de (punto, radio)."""
        path = [(Vector(p), r) for p, r in path]
        rows, normal = [], None
        for i, (point, radius) in enumerate(path):
            tangent = (path[min(i + 1, len(path) - 1)][0] - path[max(i - 1, 0)][0]).normalized()
            normal = tangent.orthogonal().normalized() if normal is None else (normal - tangent * normal.dot(tangent)).normalized()
            side = tangent.cross(normal)
            angles = [2 * math.pi * s / sides for s in range(sides)]
            rows.append([self.bm.verts.new(self.at @ (point + (normal * math.cos(a) + side * math.sin(a)) * radius)) for a in angles])
        for a, b in zip(rows, rows[1:]):
            for s in range(sides):
                self.bm.faces.new((a[s], a[(s + 1) % sides], b[(s + 1) % sides], b[s]))
        self.bm.faces.new(rows[0])
        self.bm.faces.new(rows[-1])
        self._close([v for row in rows for v in row], color, finish, name)

    def ball(self, center, size, color, detail=1, finish=MATTE, name="PropToon"):
        size = (size,) * 3 if isinstance(size, (int, float)) else size
        verts = bmesh.ops.create_icosphere(self.bm, subdivisions=detail, radius=1.0)["verts"]
        bmesh.ops.transform(self.bm, matrix=self.at @ Matrix.Translation(center) @ Matrix.Diagonal((*size, 1)), verts=verts)
        self._close(verts, color, finish, name)

    def quad(self, center, right, width, height, name):
        """Lámina de pie con la imagen entera; se ve desde el lado en que right queda a la derecha."""
        center, right, up = Vector(center), Vector(right).normalized() * width / 2, Vector((0, 0, height / 2))
        corners = ((-1, -1), (1, -1), (1, 1), (-1, 1))
        face = self.bm.faces.new([self.bm.verts.new(self.at @ (center + right * x + up * y)) for x, y in corners])
        self.paint([face], (1, 1, 1), name=name)
        for loop, (x, y) in zip(face.loops, corners):
            loop[self.uv].uv = (0.5 + 0.495 * x, 0.5 + 0.495 * y)

    def awning(self, count, inner, outer, high, low, skirt, sag=0.0, thick=0.05):
        """Toldo redondo de gajos rojos y crema, con su faldón. Cada gajo va sin tapas: las cubre el vecino."""
        outline = [(inner, high), (outer, low), (outer, low - skirt), (outer - thick, low - skirt), (outer - thick, low - thick), (inner, high - thick)]
        if sag:
            middle = ((inner + outer) / 2, (high + low) / 2 + sag)
            outline = [outline[0], middle, *outline[1:5], (middle[0], middle[1] - thick), outline[5]]
        for i in range(count):
            a0, a1 = 2 * math.pi * i / count, 2 * math.pi * (i + 1) / count
            rows = [[self.bm.verts.new(self.at @ Vector((r * math.cos(a), r * math.sin(a), z))) for r, z in outline] for a in (a0, a1)]
            # El contorno va de dentro a fuera por arriba: con este orden las caras miran hacia fuera del toldo.
            n = len(outline)
            faces = [self.bm.faces.new((rows[0][k], rows[0][(k + 1) % n], rows[1][(k + 1) % n], rows[1][k])) for k in range(n)]
            self.paint(faces, (RED, CREAM)[i % 2])

    def done(self, name):
        bmesh.ops.triangulate(self.bm, faces=self.bm.faces)
        mesh = bpy.data.meshes.new(name)
        self.bm.to_mesh(mesh)
        self.bm.free()
        for slot in self.materials:
            mesh.materials.append(material(slot))
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.scene.collection.objects.link(obj)
        return obj


def around(count, radius, offset=0.0):
    """Puntos en círculo: (ángulo, x, y)."""
    for i in range(count):
        angle = 2 * math.pi * (i + offset) / count
        yield angle, radius * math.cos(angle), radius * math.sin(angle)


# ---------------------------------------------------------------- Piezas pequeñas


def street_lamp(b, near):
    # CityLights pone la luz a 4,75 m: en medio del cristal.
    sides = 8 if near else 5
    b.lathe([(0.34, -0.1), (0.34, 0.16), (0.24, 0.26), (0.22, 0.62), (0.13, 0.80)], sides, TEAL, finish=GLOSS)
    b.lathe([(0.105, 0.78), (0.075, 4.25)], 6 if near else 4, TEAL, finish=GLOSS)
    b.lathe([(0.10, 4.15), (0.27, 4.36), (0.27, 4.42)], 6, TEAL, finish=GLOSS)
    b.lathe([(0.20, 4.42), (0.33, 4.96)], 6, CREAM, name="LampGlow")
    b.lathe([(0.45, 4.95), (0.45, 5.02), (0.20, 5.26), (0.09, 5.32)], 6, TEAL, finish=GLOSS)
    if near:
        b.lathe([(0.17, 0.80), (0.17, 0.90)], 8, GOLD, finish=GLOSS)
        b.lathe([(0.13, 3.72), (0.13, 3.84)], 6, GOLD, finish=GLOSS)
        b.tube([((-0.52, 0, 3.95), 0.035), ((0.52, 0, 3.95), 0.035)], 4, TEAL, GLOSS)
        for side in (-1, 1):
            b.ball((side * 0.54, 0, 3.95), 0.075, GOLD, finish=GLOSS)
        for _, x, y in around(6, 1.0):
            b.tube([((0.21 * x, 0.21 * y, 4.40), 0.024), ((0.345 * x, 0.345 * y, 4.97), 0.024)], 4, TEAL, GLOSS)
        b.ball((0, 0, 5.40), 0.10, GOLD, finish=GLOSS)


def bench(b, near):
    for i in range(3):
        b.box((0, -0.20 + i * 0.19, 0.46), (2.36, 0.165, 0.075), WOOD)
    for i in range(2):
        b.box((0, 0.30 + i * 0.055, 0.66 + i * 0.20), (2.36, 0.07, 0.165), WOOD, turn=(-14, 0, 0))
    for x in (-0.98, 0.98):
        b.box((x, 0.03, 0.39), (0.12, 0.60, 0.08), TEAL, finish=GLOSS)
        b.box((x, -0.20, 0.18), (0.12, 0.12, 0.40), TEAL, turn=(8, 0, 0), finish=GLOSS)
        b.box((x, 0.27, 0.18), (0.12, 0.12, 0.40), TEAL, turn=(-10, 0, 0), finish=GLOSS)
        b.box((x, 0.365, 0.68), (0.12, 0.06, 0.60), TEAL, turn=(-14, 0, 0), finish=GLOSS)
        if near:
            b.box((x, -0.24, 0.57), (0.10, 0.08, 0.20), TEAL, finish=GLOSS)
            b.box((x, -0.01, 0.69), (0.13, 0.58, 0.06), TEAL, finish=GLOSS)


def bollard(b, near):
    sides = 7 if near else 5
    b.lathe([(0.15, -0.1), (0.15, 0.10), (0.11, 0.16), (0.095, 0.66)], sides, NAVY, finish=GLOSS)
    b.lathe([(0.125, 0.64), (0.125, 0.74)], sides, GOLD, finish=GLOSS)
    b.lathe([(0.10, 0.74), (0.14, 0.84), (0.08, 0.95), (0, 0.97)], sides, NAVY, finish=GLOSS)


def litter_bin(b, near):
    sides = 8 if near else 6
    b.lathe([(0.24, 0), (0.24, 0.07), (0.20, 0.09)], sides, NAVY)
    b.lathe([(0.24, 0.09), (0.30, 0.82)], sides, TEAL, finish=GLOSS)
    b.lathe([(0.325, 0.80), (0.325, 0.90)], sides, CREAM)
    b.lathe([(0.24, 0.90), (0.24, 1.06)], sides, BLACK)
    b.lathe([(0.35, 1.06), (0.33, 1.13), (0.17, 1.24), (0, 1.27)], sides, TEAL, finish=GLOSS)
    if near:
        for angle, x, y in around(4, 0.27, 0.5):
            b.box((x, y, 0.98), (0.05, 0.05, 0.18), TEAL, turn=(0, 0, math.degrees(angle)))
        b.ball((0.06, -0.24, 0.94), (0.10, 0.08, 0.07), CREAM)  # Un papel que no cabe.


def utility_box(b, near):
    b.box((0, 0, 0.06), (0.98, 0.50, 0.14), STONE_DARK)
    b.box((0, 0, 0.58), (0.90, 0.42, 0.92), GREY, finish=GLOSS)
    b.box((0, -0.02, 1.08), (1.00, 0.54, 0.09), TEAL_DARK, turn=(5, 0, 0))
    if near:
        for x in (-0.22, 0.22):
            b.box((x, -0.215, 0.58), (0.39, 0.03, 0.78), (0.70, 0.74, 0.75), finish=GLOSS)
            for i in range(3):
                b.box((x, -0.235, 0.30 + i * 0.07), (0.26, 0.02, 0.03), NAVY)
        b.box((0.06, -0.245, 0.62), (0.04, 0.04, 0.14), NAVY)
        b.lathe([(0.15, 0), (0.15, 0.02)], 3, GOLD, (-0.22, -0.23, 0.70), (90, 0, 0), offset=0.75)
        b.box((-0.205, -0.255, 0.735), (0.03, 0.02, 0.085), BLACK, turn=(0, 25, 0))
        b.box((-0.225, -0.255, 0.675), (0.03, 0.02, 0.085), BLACK, turn=(0, 25, 0))
        b.box((0.26, -0.235, 0.80), (0.17, 0.02, 0.12), RED, turn=(0, 9, 0))  # Una pegatina torcida.


# ---------------------------------------------------------------- Piezas grandes


def kiosk(b, near):
    b.lathe([(1.78, -0.3), (1.78, 0.16), (1.62, 0.20), (1.62, 0.92)], 8, TEAL, finish=GLOSS, offset=0.5)
    b.lathe([(1.80, 0.92), (1.80, 1.06)], 8, WOOD, offset=0.5)
    b.lathe([(1.40, 1.06), (1.40, 2.45)], 8, CREAM, offset=0.5)
    shown = (RED, GOLD, BLUE, PURPLE, CREAM, TEAL, ORANGE, PINK)
    inner = 1.40 * math.cos(math.pi / 8)
    for i, (angle, x, y) in enumerate(around(8, 1.0)):
        out, along, turn = Vector((x, y, 0)), Vector((-y, x, 0)), (0, 0, math.degrees(angle))
        middle = Vector((0, 0, 1.74))
        if i % 2 == 1:  # Cartel en una cara sí y otra no.
            b.box(out * (inner + 0.02) + middle, (0.06, 0.74, 1.30), NAVY, turn)
            b.quad(out * (inner + 0.06) + middle, along, 0.62, 1.20, "PosterA" if i % 4 == 1 else "PosterB")
            continue
        b.box(out * (inner + 0.01) + middle, (0.05, 0.98, 1.30), WOOD_DARK, turn)
        for row in range(2):  # Revistas.
            for column in range(3):
                at = out * (inner + 0.07) + along * (column - 1) * 0.31 + Vector((0, 0, 1.43 + row * 0.62))
                b.box(at, (0.05, 0.25, 0.46), shown[(i * 5 + row * 3 + column) % len(shown)], turn)
                if near:
                    b.box(at + out * 0.03 + Vector((0, 0, 0.14)), (0.02, 0.19, 0.08), STONE_LIGHT, turn)
        if near:
            for column in (-0.5, 0.5):  # Pilas de periódicos en el mostrador.
                b.box(out * 1.52 + along * column * 0.62 + Vector((0, 0, 1.12)), (0.22, 0.40, 0.12), STONE_LIGHT, turn)
    if near:
        for _, x, y in around(8, 1.52, 0.5):
            b.tube([((x, y, 1.02), 0.075), ((x, y, 2.50), 0.075)], 5, TEAL, GLOSS)
    b.awning(16, 1.45, 2.06, 2.72, 2.36, 0.16)
    b.lathe([(1.62, 2.62), (1.62, 3.00), (1.72, 3.04), (1.72, 3.12)], 8, TEAL, finish=GLOSS, offset=0.5)
    for angle, x, y in around(8, 1.62 * math.cos(math.pi / 8)):
        b.box((x, y, 2.84), (0.05, 0.80, 0.16), GOLD, (0, 0, math.degrees(angle)), GLOSS)
    b.lathe([(1.62, 3.10), (1.48, 3.48), (1.00, 3.92), (0.34, 4.16)], 8, TEAL, finish=GLOSS, offset=0.5)
    b.lathe([(0.36, 4.12), (0.36, 4.24), (0.20, 4.32), (0.07, 4.70)], 8, GOLD, finish=GLOSS, offset=0.5)
    b.ball((0, 0, 4.76), 0.13, GOLD, finish=GLOSS)


def bus_stop(b, near):
    width, depth = 4.4, 1.5
    back = depth / 2 - 0.06
    for x in (-width / 2 + 0.06, -width / 6, width / 6, width / 2 - 0.06):
        b.box((x, back, 1.24), (0.12, 0.12, 2.5), NAVY, finish=GLOSS)
    b.box((-width / 2 + 0.06, -depth / 2 + 0.15, 1.24), (0.12, 0.12, 2.5), NAVY, finish=GLOSS)
    b.box((0, 0, 2.56), (width + 0.4, depth + 0.35, 0.20), RED, finish=GLOSS, bevel=0.06 if near else 0)
    b.box((0, 0, 2.69), (width - 0.1, depth - 0.2, 0.10), CREAM)
    b.box((0, -0.05, 2.45), (width - 0.6, 0.22, 0.05), CREAM, name="LampGlow")
    for x in (-width / 3, 0, width / 3):
        b.quad((x, back, 1.35), (1, 0, 0), width / 3 - 0.12, 1.85, "Glass")
        b.quad((x, back + 0.01, 1.35), (-1, 0, 0), width / 3 - 0.12, 1.85, "Glass")
        b.box((x, back, 0.38), (width / 3 - 0.10, 0.07, 0.10), NAVY)
    for i in range(2):
        b.box((-0.35, back - 0.52 + i * 0.20, 0.47), (3.1, 0.175, 0.08), WOOD)
    for x in (-1.6, 0.9):
        b.box((x, back - 0.42, 0.22), (0.12, 0.34, 0.44), NAVY)
    end = width / 2 + 0.02
    b.box((end, 0, 1.27), (0.20, 1.24, 2.30), NAVY, finish=GLOSS)
    b.quad((end + 0.105, 0, 1.32), (0, 1, 0), 1.00, 1.95, "PosterGlow")
    b.quad((end - 0.105, 0, 1.32), (0, -1, 0), 1.00, 1.95, "PosterGlow")
    # La señal: un autobús en un disco amarillo, sobre el tejado.
    b.at = Matrix.Translation((-width / 2 + 0.75, -0.2, 3.22))
    b.box((0, 0, -0.45), (0.10, 0.10, 0.35), NAVY)
    b.lathe([(0.42, -0.05), (0.42, 0.05)], 10, GOLD, turn=(90, 0, 0), finish=GLOSS, offset=0.5)
    for side in (-1, 1):
        b.box((0, side * 0.06, 0.03), (0.46, 0.04, 0.30), NAVY)
        if near:
            for x in (-0.14, 0, 0.14):
                b.box((x, side * 0.085, 0.08), (0.10, 0.02, 0.10), CREAM)
            for x in (-0.13, 0.13):
                b.lathe([(0.06, -0.03), (0.06, 0.03)], 6, NAVY, (x, side * 0.07, -0.14), (90, 0, 0))
    b.at = Matrix()


def metro_entrance(b, near):
    length, width = 6.2, 3.2
    for y in (-width / 2, width / 2):
        b.box((0, y, 0.42), (length, 0.30, 1.0), STONE)
        b.box((0, y, 0.97), (length + 0.1, 0.42, 0.14), STONE_LIGHT)
    b.box((length / 2 - 0.15, 0, 0.42), (0.30, width, 1.0), STONE)
    b.box((length / 2 - 0.15, 0, 0.97), (0.42, width + 0.42, 0.14), STONE_LIGHT)
    # La escalera no puede hundirse en el suelo: peldaños planos, cada vez más oscuros.
    steps = 9
    run = (length - 0.35) / steps
    for i in range(steps):
        shade = 0.80 * (1 - i / (steps - 1)) ** 1.5
        b.box((-length / 2 + (i + 0.5) * run, 0, 0.015), (run, width - 0.3, 0.05), tuple(c * shade + 0.012 for c in STONE))
        if near and i < steps - 3:
            b.box((-length / 2 + i * run + 0.05, 0, 0.045), (0.09, width - 0.3, 0.02), tuple(c * (shade + 0.15) for c in GOLD))
    for x in (-length / 2 + 0.2, length / 2 - 0.2):
        for y in (-width / 2, width / 2):
            b.box((x, y, 0.72), (0.52, 0.52, 1.5), STONE, taper=0.86)
            b.box((x, y, 1.50), (0.56, 0.56, 0.12), STONE_LIGHT)
            b.lathe([(0.12, 1.55), (0.08, 1.66)], 6, NAVY, (x, y, 0))
            b.ball((x, y, 1.88), 0.26, CREAM, name="LampGlow")
    bars = 9 if near else 4
    for y in (-width / 2, width / 2):
        for k in range(bars):
            x = -length / 2 + 0.75 + k * (length - 1.5) / (bars - 1)
            b.box((x, y, 1.20), (0.06, 0.06, 0.36), TEAL, finish=GLOSS)
        b.box((0, y, 1.40), (length - 0.9, 0.11, 0.08), TEAL, finish=GLOSS)
    # El cartel: una M en un cuadro rojo, a lo alto de un poste.
    x, y = -length / 2 - 0.1, -width / 2 - 0.55
    b.lathe([(0.20, -0.1), (0.20, 0.14), (0.085, 0.24), (0.075, 2.85)], 6, NAVY, (x, y, 0), finish=GLOSS)
    b.at = Matrix.Translation((x, y, 3.35))
    b.box((0, 0, 0), (0.16, 1.14, 1.14), CREAM)
    b.box((0, 0, 0), (0.22, 0.98, 0.98), RED, finish=GLOSS)
    for side in (-1, 1):
        for leg in (-1, 1):
            b.box((side * 0.12, leg * 0.27, 0), (0.04, 0.14, 0.60), CREAM)
            b.box((side * 0.12, leg * 0.125, 0.08), (0.04, 0.13, 0.46), CREAM, turn=(-leg * 32, 0, 0))
    b.at = Matrix()


def coffee_cart(b, near):
    for i in range(6):  # Costados a rayas.
        b.box((-0.625 + i * 0.25, 0, 0.66), (0.25, 0.84, 0.56), (RED, CREAM)[i % 2])
    b.box((0, 0, 0.36), (1.56, 0.90, 0.10), WOOD_DARK)
    b.box((0, 0, 0.98), (1.66, 1.02, 0.10), WOOD)
    for side in (-1, 1):  # Dos ruedas grandes.
        hub = (0.28, side * 0.52, 0.36)
        b.lathe([(0.36, -0.045), (0.36, 0.045), (0.27, 0.045), (0.27, -0.045)], 10 if near else 7, NAVY, hub, (90, 0, 0), ring=True)
        b.lathe([(0.08, -0.06), (0.08, 0.06)], 6, GOLD, hub, (90, 0, 0), finish=GLOSS)
        for spoke in range(3):
            b.box(hub, (0.60, 0.04, 0.05), GOLD, (0, spoke * 60, 0))
        b.box((-0.62, side * 0.34, 0.17), (0.09, 0.09, 0.36), WOOD_DARK)
        b.tube([((-0.70, side * 0.34, 0.82), 0.04), ((-1.28, side * 0.34, 0.98), 0.04)], 4, WOOD_DARK)
    b.tube([((-1.27, -0.40, 0.98), 0.045), ((-1.27, 0.40, 0.98), 0.045)], 5, GOLD, GLOSS)
    # La cafetera: CityLife echa el vapor a 1,55 m, sobre el origen.
    b.lathe([(0.25, 1.03), (0.25, 1.10), (0.21, 1.13), (0.23, 1.34), (0.17, 1.43), (0.07, 1.47), (0.07, 1.55)], 8, GOLD, finish=GLOSS)
    if near:
        b.lathe([(0.245, 1.19), (0.245, 1.24)], 8, RED, finish=GLOSS)
        for side in (-1, 1):
            b.tube([((0, side * 0.20, 1.20), 0.03), ((0, side * 0.33, 1.20), 0.025)], 4, NAVY)
        cup = [(0.05, 0), (0.07, 0.10)]
        for x, y, z in ((0.42, 0.24, 1.03), (0.42, 0.24, 1.115), (0.42, 0.24, 1.20), (0.60, 0.22, 1.03), (0.42, -0.28, 1.03), (0.60, -0.28, 1.03)):
            b.lathe(cup, 6, STONE_LIGHT, (x, y, z))
        b.lathe([(0.10, 0), (0.10, 0.24), (0.06, 0.28)], 6, COFFEE, (-0.40, 0.26, 1.03))
        b.box((-0.50, -0.16, 1.05), (0.44, 0.34, 0.04), NAVY)
        for x, y in ((-0.60, -0.23), (-0.42, -0.22), (-0.52, -0.08)):  # Bollos.
            b.ball((x, y, 1.11), (0.09, 0.07, 0.055), (0.86, 0.56, 0.24))


def terrace_set(b, near):
    b.lathe([(0.40, 0.70), (0.42, 0.73), (0.40, 0.77)], 8 if near else 6, CREAM, finish=GLOSS)
    b.lathe([(0.055, 0.05), (0.055, 0.72)], 5, NAVY)
    for side in (-1, 1):
        b.at = Matrix.Rotation(0 if side > 0 else math.pi, 4, 'Z') @ Matrix.Translation((0, 0.66, 0))
        b.box((0, 0, 0.45), (0.42, 0.40, 0.07), RED)
        if near:
            for i in range(2):
                b.box((0, 0.20 + i * 0.025, 0.68 + i * 0.16), (0.42, 0.05, 0.12), RED, turn=(-9, 0, 0))
            b.lathe([(0.10, 0.77), (0.11, 0.79)], 6, STONE_LIGHT, (-0.08, -0.44, 0))
            b.lathe([(0.04, 0.79), (0.06, 0.88)], 6, STONE_LIGHT, (-0.08, -0.44, 0))
        else:
            b.box((0, 0.21, 0.76), (0.42, 0.05, 0.28), RED, turn=(-9, 0, 0))
        for x in (-0.17, 0.17):
            b.box((x, -0.15, 0.21), (0.06, 0.06, 0.44), NAVY)
            b.box((x, 0.20, 0.44), (0.06, 0.06, 0.90), NAVY, turn=(-5, 0, 0))
    b.at = Matrix()


def parasol(b, near):
    b.lathe([(0.30, 0), (0.30, 0.07), (0.12, 0.13)], 8 if near else 5, STONE_DARK)
    b.lathe([(0.04, 0.10), (0.04, 2.70)], 5 if near else 4, WOOD)
    b.awning(8, 0.02, 1.60, 2.78, 2.26, 0.14, sag=0.06)
    b.ball((0, 0, 2.82), 0.08, GOLD, finish=GLOSS)


# ---------------------------------------------------------------- Monumentos


def fountain(b, near):
    b.lathe([(6.2, -0.5), (6.2, 0.16), (5.70, 0.18), (5.70, -0.5)], 12, STONE_DARK, ring=True)
    b.lathe([(5.72, 0.1), (5.62, 0.70), (5.80, 0.74), (5.80, 0.94), (5.18, 0.94), (5.18, 0.10)], 12, STONE, ring=True)
    b.lathe([(5.3, 0.30), (5.3, 0.62)], 12, AQUA, finish=WATER)
    for angle, x, y in around(12, 5.25, 0.5):  # Los caños: CityLife echa el agua desde aquí.
        b.lathe([(0.17, 0.90), (0.12, 1.06)], 5, GOLD, (x, y, 0), (0, 0, math.degrees(angle)), GLOSS)
    for angle, x, y in around(12, 5.62):
        b.box((x, y, 0.58), (0.42, 0.50, 0.92), STONE_LIGHT, (0, 0, math.degrees(angle)))
    b.lathe([(1.75, 0.2), (1.75, 0.86), (1.45, 0.98), (0.80, 1.14), (0.66, 1.72), (1.00, 1.92)], 8, STONE)
    b.lathe([(1.00, 1.88), (2.25, 2.22), (2.42, 2.28), (2.42, 2.46), (2.10, 2.46), (2.10, 2.30)], 8, STONE_LIGHT)
    b.lathe([(2.12, 2.28), (2.12, 2.39)], 8, AQUA, finish=WATER)
    b.lathe([(0.95, 2.30), (0.95, 2.78), (1.12, 2.84), (1.12, 3.00)], 8, STONE)
    for angle, x, y in around(4, 3.35, 0.5):  # Cuatro peces que asoman del agua.
        b.at = Matrix.Translation((x, y, 0.62)) @ Matrix.Rotation(angle, 4, 'Z')
        b.tube([((-0.75, 0, -0.10), 0.10), ((-0.50, 0, 0.35), 0.24), ((0, 0, 0.62), 0.36), ((0.42, 0, 0.60), 0.26), ((0.58, 0, 0.58), 0.17)], 6, BRONZE, GLOSS)
        b.box((-0.05, 0, 1.02), (0.42, 0.07, 0.30), BRONZE_DARK, (0, -18, 0), taper=0.5)
        if near:
            for side in (-1, 1):
                b.ball((0.30, side * 0.24, 0.76), 0.10, STONE_LIGHT)
                b.ball((0.37, side * 0.30, 0.77), 0.05, BLACK)
                b.box((-0.05, side * 0.38, 0.50), (0.30, 0.26, 0.06), BRONZE_DARK, (side * -30, 0, 0))
    b.at = Matrix.Translation((0, 0, 3.0))  # El ángel, que levanta un reloj de arena.
    b.lathe([(0.86, 0), (0.60, 0.65), (0.42, 1.35), (0.50, 1.85), (0.20, 2.14)], 7, STONE_LIGHT)
    b.ball((0, 0, 2.38), (0.27, 0.27, 0.31), STONE_LIGHT)
    b.ball((0, 0.06, 2.50), (0.31, 0.31, 0.27), STONE)
    b.lathe([(0.45, 1.30), (0.47, 1.42)], 7, GOLD, finish=GLOSS)
    for side in (-1, 1):
        b.tube([((side * 0.40, 0, 1.88), 0.16), ((side * 0.62, -0.12, 2.42), 0.12), ((side * 0.24, -0.16, 3.02), 0.10)], 5, STONE_LIGHT)
        for i, (lean, size) in enumerate(((28, 1.75), (55, 1.60), (84, 1.25))):  # Plumas, en abanico desde la espalda.
            a = math.radians(lean)
            at = (side * (0.10 + math.sin(a) * size / 2), 0.40 + 0.06 * i, 1.55 + math.cos(a) * size / 2)
            b.box(at, (0.46, 0.11, size), STONE, (0, side * lean, 0), taper=0.35)
        b.box((0, -0.16, 3.24 + side * 0.27), (0.46, 0.46, 0.09), GOLD, finish=GLOSS)
    b.lathe([(0.19, -0.23), (0.04, 0), (0.19, 0.23)], 6, AQUA, (0, -0.16, 3.24), finish=GLOSS)
    b.at = Matrix()


def horse_monument(b, near):
    for size, z, height, color in ((4.6, -0.5, 0.75, STONE_DARK), (3.9, 0.25, 0.28, STONE), (3.2, 0.53, 0.32, STONE_LIGHT)):
        b.box((0, 0, z + height / 2), (size, size * 0.8, height), color)
    b.box((0, 0, 1.78), (2.5, 1.95, 1.90), STONE, taper=0.88)
    b.box((0, 0, 2.80), (2.65, 2.10, 0.20), STONE_LIGHT)
    b.box((0, 0, 3.05), (2.95, 2.35, 0.30), STONE)
    for side in (-1, 1):
        b.box((0, side * 0.925, 1.80), (1.30, 0.06, 0.82), GOLD, (side * 3.5, 0, 0), GLOSS)
        if near:
            for i in range(3):
                b.box((0, side * (0.95 + 0.011 * i), 1.98 - i * 0.18), (1.0 - 0.18 * i, 0.04, 0.07), WOOD_DARK, (side * 3.5, 0, 0))
    b.at = Matrix.Translation((0.1, 0, 3.2)) @ Matrix.Scale(1.12, 4)
    sides = 7 if near else 5
    b.box((0.1, 0, 0.05), (1.9, 1.2, 0.12), BRONZE_DARK)
    b.tube([((0.86, 0, 0.98), 0.24), ((0.58, 0, 1.08), 0.45), ((0.10, 0, 1.42), 0.43), ((-0.36, 0, 1.82), 0.43), ((-0.56, 0, 2.02), 0.27)], sides, BRONZE)
    b.tube([((-0.34, 0, 1.82), 0.34), ((-0.66, 0, 2.38), 0.24), ((-0.78, 0, 2.78), 0.19)], sides, BRONZE)
    b.tube([((-0.62, 0, 2.80), 0.17), ((-0.88, 0, 2.74), 0.22), ((-1.22, 0, 2.52), 0.14), ((-1.38, 0, 2.42), 0.15)], 6, BRONZE)
    for i in range(5):  # La crin.
        t = i / 4
        b.box((-0.16 - 0.44 * t, 0, 2.18 + 0.78 * t), (0.26, 0.11, 0.30), BRONZE_DARK, (0, 25, 0), taper=0.7)
    b.tube([((0.94, 0, 1.10), 0.10), ((1.26, 0, 1.12), 0.17), ((1.40, 0, 0.62), 0.15), ((1.30, 0, 0.22), 0.04)], 5, BRONZE_DARK)
    for side in (-1, 1):
        y, lift = side * 0.27, side * 0.16
        b.box((-0.62, side * 0.11, 3.05), (0.10, 0.08, 0.22), BRONZE, taper=0.3)
        b.tube([((0.60, y, 1.02), 0.28), ((0.40, y, 0.62), 0.17), ((0.72, y, 0.42), 0.11), ((0.60, y, 0.14), 0.09)], 5, BRONZE)
        b.lathe([(0.15, 0.08), (0.10, 0.24)], 5, BRONZE_DARK, (0.58, y, 0))
        b.tube([((-0.42, y, 1.84), 0.20), ((-0.98, y, 1.90 + lift), 0.12), ((-1.06, y, 1.50 + lift), 0.08)], 5, BRONZE)
        b.box((-1.07, y, 1.44 + lift), (0.18, 0.17, 0.14), BRONZE_DARK)
        # Piernas del jinete.
        b.tube([((0.16, side * 0.20, 1.98), 0.18), ((-0.20, side * 0.50, 1.80), 0.15), ((-0.02, side * 0.54, 1.28), 0.10)], 5, BRONZE_DARK)
        b.box((-0.09, side * 0.54, 1.22), (0.34, 0.15, 0.13), BRONZE_DARK)
        if near:
            b.ball((-0.98, side * 0.19, 2.80), 0.055, GOLD, finish=GLOSS)
    # El jinete: un señor con bombín y bigote, como todos los de la calle, que saluda con el bastón.
    b.tube([((0.18, 0, 1.86), 0.27), ((0.16, 0, 2.30), 0.32), ((0.12, 0, 2.62), 0.28), ((0.10, 0, 2.76), 0.12)], 6, BRONZE_DARK)
    b.ball((0.06, 0, 2.98), (0.21, 0.20, 0.25), BRONZE, 2 if near else 1)
    b.box((-0.16, 0, 2.90), (0.08, 0.28, 0.07), BRONZE_DARK)
    b.ball((-0.17, 0, 2.99), 0.06, BRONZE)
    b.lathe([(0.37, 3.10), (0.37, 3.15)], 9, BRONZE_DARK, (0.06, 0, 0))
    b.lathe([(0.245, 3.15), (0.25, 3.30), (0.17, 3.42), (0, 3.45)], 8, BRONZE_DARK, (0.06, 0, 0))
    b.tube([((0.12, -0.28, 2.58), 0.11), ((-0.10, -0.42, 2.28), 0.09), ((-0.44, -0.16, 2.36), 0.08)], 5, BRONZE_DARK)
    b.tube([((0.12, 0.28, 2.58), 0.11), ((0.06, 0.62, 2.80), 0.09), ((-0.06, 0.62, 3.24), 0.08)], 5, BRONZE_DARK)
    b.tube([((0.28, 0.62, 3.02), 0.035), ((-0.62, 0.62, 3.60), 0.035)], 4, GOLD, GLOSS)
    b.at = Matrix()


PIECES = {
    "StreetLamp": street_lamp, "Bench": bench, "Bollard": bollard, "LitterBin": litter_bin, "UtilityBox": utility_box,
    "Kiosk": kiosk, "BusStop": bus_stop, "MetroEntrance": metro_entrance, "CoffeeCart": coffee_cart,
    "TerraceSet": terrace_set, "Parasol": parasol, "Fountain": fountain, "HorseMonument": horse_monument,
}


def render(folder, name, obj):
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_EEVEE'
    scene.render.resolution_x = scene.render.resolution_y = 560
    scene.view_settings.view_transform = 'Standard'
    world = bpy.data.worlds.new("World")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.45, 0.50, 0.58, 1)
    scene.world = world
    sun = bpy.data.objects.new("Sol", bpy.data.lights.new("Sol", 'SUN'))
    sun.data.energy = 3
    sun.data.use_shadow = True
    sun.rotation_euler = (math.radians(48), 0, math.radians(-35))
    scene.collection.objects.link(sun)
    camera = bpy.data.objects.new("Camara", bpy.data.cameras.new("Camara"))
    scene.collection.objects.link(camera)
    scene.camera = camera
    corners = [Vector(c) for c in obj.bound_box]
    middle = sum(corners, Vector()) / 8
    away = Vector((-0.75, -1.1, 0.5)).normalized()
    camera.location = middle + away * max((c - middle).length for c in corners) * 3.0
    camera.rotation_euler = (-away).to_track_quat('-Z', 'Y').to_euler()
    scene.render.filepath = os.path.join(folder, name + ".png")
    bpy.ops.render.render(write_still=True)


def main():
    argv = sys.argv[sys.argv.index("--") + 1:]
    folder = os.path.join(argv[0], "Assets", "_Project", "Art", "City", "Models")
    for piece, build in PIECES.items():
        if argv[2:] and piece not in argv[2:]:
            continue
        bpy.ops.wm.read_factory_settings(use_empty=True)
        levels = []
        for level in range(2):
            part = Builder()
            build(part, level == 0)
            levels.append(part.done(f"{piece}Toon_LOD{level}"))
        print(f"PIEZA {piece}: {[len(o.data.polygons) for o in levels]} triángulos, {[round(d, 2) for d in levels[0].dimensions]} m")
        bpy.ops.object.select_all(action='SELECT')
        bpy.ops.export_scene.fbx(
            filepath=os.path.join(folder, piece + "Toon.fbx"), use_selection=True, object_types={'MESH'}, axis_forward='-Z', axis_up='Y',
            apply_scale_options='FBX_SCALE_ALL', bake_space_transform=True, mesh_smooth_type='FACE', bake_anim=False, colors_type='LINEAR')
        if len(argv) > 1:
            os.makedirs(argv[1], exist_ok=True)
            levels[1].hide_render = True
            render(argv[1], piece, levels[0])


if __name__ == "__main__":
    main()
