"""
Las armas de la Muerte en low poly, con las manos low poly ya empuñándolas.

Uso:
    blender --background --factory-startup --python Tools/Blender/create_arsenal_toon.py -- <raiz_del_proyecto> [armas...] [carpeta_renders]

    armas: Scythe, ScytheBlood (solo sus manchas de sangre, en Scythe/ScytheBlood.fbx), Pistol, Smg, Grenade, Chainsaw, Knife, Minigun, Launcher y/o Plague; sin ninguna se hacen todas.
    --sin-exportar: solo las vistas previas (para ver un diseño sin meterlo en el proyecto).

Crea Assets/_Project/Resources/Arsenal/<Arma>/<Arma>Toon.fbx con las mismas piezas, nombres, orígenes y marcas
que <Arma>.fbx (create_arsenal.py): el código de cada arma las mueve sin saber cuál está puesta. Formas gruesas, caras planas
y un color por material; el brillo y el color de verdad los pone WeaponSurface.cs. Diseño propio.
"""

import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import create_arsenal as arsenal  # noqa: E402
import create_death_arm as arm  # noqa: E402
import create_hands_toon as hands  # noqa: E402
import empunar  # noqa: E402

COLORS = {  # Parecidos a los de WeaponSurface.cs, para las vistas previas.
    "Steel": (0.052, 0.058, 0.105), "SteelWorn": (0.20, 0.23, 0.34), "Edge": (0.72, 0.78, 0.88), "Wood": (0.23, 0.075, 0.025),
    "Bone": (0.60, 0.48, 0.27), "Cloth": (0.05, 0.033, 0.107), "Wrap": (0.34, 0.023, 0.03), "Brass": (0.84, 0.39, 0.04),
    "Ember": (1.0, 0.12, 0.05), "Hole": (0.008, 0.007, 0.012),
    "Paint": (0.75, 0.16, 0.02), "Blood": (0.74, 0.075, 0.065), "Rust": (0.20, 0.06, 0.025), "Rubber": (0.03, 0.03, 0.04), "Tape": (0.42, 0.44, 0.47),
    "VioletWrap": (0.15, 0.07, 0.42), "Rune": (0.42, 0.22, 1.0),
}


class ToonPart(arsenal.Part):
    """Las formas de create_arsenal.py con chaflanes de un corte y sin suavizar."""

    def _merge(self, bm, material, matrix=None, smooth=True, grain=None, wear=None, along='Z', outward=None):
        return super()._merge(bm, material, matrix, False, None, None, along, outward)

    @staticmethod
    def _bevel(bm, width, segments, angle=0.6):
        if width > 0:
            edges = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > angle]
            bmesh.ops.bevel(bm, geom=edges, offset=width, segments=1, profile=0.5, affect='EDGES', clamp_overlap=True)
        return {}

    def lathe(self, start, axis, rings, material, segments=8, smooth=False, round_edges=False):
        return super().lathe(start, axis, rings, material, segments, False, False)

    def sweep(self, path, material, segments=6, flat=1.0, shape=None, closed=False):
        return super().sweep(path, material, segments, flat, shape, closed)

    def gem(self, center, scale, material, rotation=(0, 0, 0)):
        """Rombo de ocho caras."""
        bm = bmesh.new()
        bmesh.ops.create_icosphere(bm, subdivisions=1, radius=1.0)
        bm.clear()
        x, y, z = scale
        tips = [bm.verts.new(p) for p in ((x, 0, 0), (0, y, 0), (-x, 0, 0), (0, -y, 0))]
        up, down = bm.verts.new((0, 0, z)), bm.verts.new((0, 0, -z))
        for i in range(4):
            bm.faces.new((tips[i], tips[(i + 1) % 4], up))
            bm.faces.new((tips[(i + 1) % 4], tips[i], down))
        return self._merge(bm, material, Matrix.Translation(center) @ arsenal.euler(rotation))

    def skull(self, center, size, facing='Y', detail=2, eyes="Ember"):
        """Calavera de dibujos: cráneo gordo, cuencas hundidas en negro con brasas y dos filas de dientes."""
        turn = {'Y': 0, 'X': -90, '-X': 90, '-Y': 180}[facing]
        place = Matrix.Translation(center) @ Matrix.Rotation(math.radians(turn), 4, 'Z') @ Matrix.Scale(size, 4)
        first = len(self.meshes)
        bm = bmesh.new()
        bmesh.ops.create_icosphere(bm, subdivisions=detail, radius=1.0)
        for v in bm.verts:
            v.co = Vector((v.co.x * 0.74, v.co.y * 0.84 - 0.02, v.co.z * 0.68 + 0.12))
            v.co.y = min(v.co.y, 0.70)  # Cara plana.
        self._merge(bm, "Bone")
        self.box((0, 0.36, -0.34), (0.74, 0.62, 0.34), "Bone", 0.09)           # Pómulos y maxilar.
        self.box((0, 0.33, -0.50), (0.56, 0.56, 0.16), "Hole", 0.0)             # Boca.
        self.box((0, 0.35, -0.68), (0.62, 0.60, 0.20), "Bone", 0.07)            # Mandíbula.
        for i in range(4):
            x = (i - 1.5) * 0.145
            self.box((x, 0.625, -0.50), (0.115, 0.10, 0.17), "Bone", 0.0)
        for way in (-1, 1):
            axis = Vector((way * 0.38, 1, 0.02))
            self.lathe((way * 0.26, 0.56, 0.02), axis, [(0, 0.235), (0.145, 0.215), (0.146, 0.17)], "Hole", 7)
            self.gem((way * 0.310, 0.695, 0.01), (0.085, 0.06, 0.085), eyes)
        self.lathe((0, 0.60, -0.23), (0, 1, 0), [(0, 0.10), (0.11, 0.085)], "Hole", 3)
        for mesh in self.meshes[first:]:
            mesh.transform(place)
        return self

    def finish(self):
        obj = super().finish()
        obj.modifiers.clear()
        for face in obj.data.polygons:
            face.use_smooth = False
        return obj


# --------------------------------------------------------------------------- guadaña

def shaft(z):
    grip = min(1.0, max(0.0, 1 - max(0.0, abs(z) - 0.10) / 0.08) + max(0.0, 1 - max(0.0, abs(z - 0.36) - 0.10) / 0.08))
    bend = (0.030 * math.sin((z + 0.27) * 3.0 + 1.6) + 0.012 * math.sin((z + 0.27) * 10)) * (1 - grip)
    return Vector((bend, 0.4 * bend, z))


def blade_root():
    return shaft(1.10) + Vector((-0.012, 0, 0.005))


def build_scythe():
    part = ToonPart("Scythe")
    marks = (-0.27, -0.19, -0.10, 0.10, 0.18, 0.26, 0.46, 0.55, 0.64, 0.74, 0.84, 0.95, 1.10)
    part.sweep([(shaft(z), 0.0165 if z in (-0.10, 0.10, 0.26, 0.46) else 0.0185 + 0.0022 * (i % 2)) for i, z in enumerate(marks)], "Wood", 6)
    for z in (0.60, 0.80):  # Muñones de rama.
        side = 1 if z < 0.7 else -1
        part.sweep([(shaft(z), 0.013), (shaft(z) + Vector((side * 0.030, -0.006, 0.014)), 0.009)], "Wood", 5)
    for low, high in ((-0.085, 0.085), (0.275, 0.445)):  # Vendas donde se agarra.
        count = 10
        part.sweep([(shaft(low + (high - low) * i / count), 0.0225 if i % 2 else 0.0198) for i in range(count + 1)], "Wrap", 8)
        for z in (low - 0.008, high + 0.008):
            part.lathe(shaft(z) - Vector((0, 0, 0.007)), (0, 0, 1), [(0, 0.0235), (0.003, 0.0265), (0.011, 0.0265), (0.014, 0.0235)], "Brass", 8)

    bottom, top = shaft(-0.27), shaft(1.10)
    part.lathe(bottom + Vector((0, 0, -0.065)), (0, 0, 1), [(0, 0.001), (0.045, 0.017), (0.050, 0.026), (0.095, 0.026), (0.102, 0.021)], "SteelWorn", 6)
    part.lathe(top + Vector((0, 0, -0.155)), (0, 0, 1), [(0, 0.024), (0.006, 0.030), (0.026, 0.030), (0.032, 0.024)], "Brass", 8)
    part.lathe(top + Vector((0, 0, -0.125)), (0, 0, 1), [(0, 0.026), (0.05, 0.029), (0.125, 0.034), (0.150, 0.026), (0.165, 0.014), (0.225, 0.001)], "Steel", 8)
    part.skull(top + Vector((0.004, -0.036, 0.000)), 0.062, '-Y')
    for way in (-1, 1):  # Cuernos.
        part.sweep([(top + Vector((way * 0.026, -0.010, 0.030)), 0.013), (top + Vector((way * 0.060, -0.018, 0.048)), 0.0105), (top + Vector((way * 0.074, -0.026, 0.080)), 0.0065),
                    (top + Vector((way * 0.064, -0.034, 0.112)), 0.0008)], "Bone", 5)
    build_blade(part, blade_root())
    part.finish()
    arsenal.hand("Scythe_HandR", arsenal.frame((0, 0, 0), yaw=8), arsenal.FIST, wrist=(-14, 0, 12))
    arsenal.hand("Scythe_HandL", arsenal.frame((0, 0, 0), yaw=-10), arsenal.FIST, left=True, wrist=(-10, 0, 24))


def build_scythe_blood():
    """
    La sangre se va acumulando como en el cuchillo: un nivel por muerte (ScytheRig.cs enciende Scythe_Blood1, 2...).
    Va en su propio FBX, ScytheBlood.fbx: el de la guadaña lleva las manos posadas a mano con rig_flat_gun_hands.py y
    volver a exportarlo desde aquí las pisaría.
    """
    root = blade_root()
    for level, stains in enumerate(SCYTHE_BLOOD, 1):
        blood = ToonPart(f"Scythe_Blood{level}")
        for place, points in stains:
            if place == "blade":
                for way in (-1, 1):
                    blade_stain(blood, root, way, 0.0014 + 0.0002 * level, points)
            else:
                shaft_stain(blood, 0.0022 + 0.0002 * level, points)
        blood.finish()


BLADE_ROWS = 10  # Tramos rectos de la hoja.


def blade_width(t):
    return 0.158 * (1 - t) ** 0.62 * (0.72 + 0.28 * min(1, t * 6)) + 0.001


def blade_notch(row):
    return 0.010 * (1 - row / BLADE_ROWS) if row in (4, 7) else 0.0  # Dos mellas.


# Manchas de sangre por nivel. En la hoja, (a lo largo: 0 el talón, 1 la punta; a lo ancho: 0 el lomo, 1 el filo) y salen
# en las dos caras. En el mástil, (grados alrededor, altura).
SCYTHE_BLOOD = [
    [("blade", [(1.000, 0.30), (0.965, 0.10), (0.930, 0.42), (0.895, 0.36), (0.870, 0.74), (0.845, 1.03), (0.930, 1.03), (1.000, 1.00)])],
    [("blade", [(0.835, 1.03), (0.842, 0.62), (0.815, 0.40), (0.790, 0.70), (0.765, 0.58), (0.735, 0.86), (0.700, 1.03)])],
    [("blade", [(0.640, 1.03), (0.625, 0.72), (0.600, 0.80), (0.575, 0.46), (0.548, 0.76), (0.520, 0.70), (0.490, 1.03)]),
     ("blade", [(0.910, 0.12), (0.885, 0.05), (0.850, 0.14), (0.862, 0.30), (0.890, 0.26)])],
    [("blade", [(0.440, 1.03), (0.425, 0.78), (0.395, 0.66), (0.372, 0.84), (0.345, 0.74), (0.318, 0.90), (0.290, 1.03)]),
     ("blade", [(0.700, 0.52), (0.672, 0.40), (0.655, 0.58), (0.670, 0.74), (0.692, 0.70)])],
    [("blade", [(0.800, 0.06), (0.755, 0.03), (0.700, 0.12), (0.715, 0.30), (0.742, 0.24), (0.752, 0.48), (0.775, 0.44), (0.788, 0.22)]),
     ("blade", [(0.482, 0.52), (0.458, 0.44), (0.442, 0.60), (0.455, 0.80), (0.474, 0.72)])],
    [("shaft", [(-150, 0.932), (150, 0.932), (150, 0.900), (110, 0.888), (75, 0.904), (40, 0.862), (5, 0.880), (-30, 0.896), (-60, 0.846), (-95, 0.880), (-125, 0.898)]),
     ("blade", [(0.255, 1.03), (0.240, 0.76), (0.215, 0.84), (0.190, 0.62), (0.165, 0.86), (0.140, 1.03)])],
    [("blade", [(0.652, 0.24), (0.632, 0.10), (0.594, 0.06), (0.574, 0.20), (0.584, 0.40), (0.600, 0.34), (0.614, 0.52), (0.634, 0.46)]),
     ("blade", [(0.700, 1.03), (0.690, 0.88), (0.665, 0.92), (0.640, 1.03)])],
    [("blade", [(0.440, 0.36), (0.426, 0.18), (0.386, 0.14), (0.366, 0.30), (0.376, 0.50), (0.394, 0.42), (0.408, 0.60), (0.428, 0.54)]),
     ("blade", [(0.490, 1.03), (0.480, 0.88), (0.460, 0.92), (0.440, 1.03)])],
    [("blade", [(0.230, 0.38), (0.216, 0.20), (0.176, 0.14), (0.157, 0.30), (0.164, 0.52), (0.184, 0.44), (0.200, 0.62), (0.221, 0.56)]),
     ("shaft", [(60, 0.826), (110, 0.834), (125, 0.796), (105, 0.748), (90, 0.782), (70, 0.774)])],
    [("blade", [(0.110, 1.03), (0.098, 0.70), (0.070, 0.78), (0.050, 0.48), (0.028, 0.66), (0.020, 1.03)]),
     ("shaft", [(-110, 0.822), (-60, 0.834), (-40, 0.790), (-62, 0.716), (-78, 0.764), (-98, 0.752)]),
     ("shaft", [(150, 0.735), (190, 0.728), (185, 0.690), (165, 0.672), (155, 0.700)])],
]


def wrapped_stain(points, cuts, place):
    """
    Mancha del cuchillo (lámina irregular con canto), pero ceñida a una superficie que no es plana: el dibujo se parte por
    los cortes (eje, valor) donde la superficie se dobla y place(a, b, fuera) lo pone encima (fuera=False, en la superficie).
    """
    bm = bmesh.new()
    bm.faces.new([bm.verts.new((a, b, 0)) for a, b in points])
    bmesh.ops.triangulate(bm, faces=bm.faces)
    for axis, value in cuts:
        normal = (1, 0, 0) if axis == 0 else (0, 1, 0)
        bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], dist=1e-6, plane_co=Vector(normal) * value, plane_no=normal)
    bmesh.ops.triangulate(bm, faces=bm.faces)
    rim = [e for e in bm.edges if len(e.link_faces) == 1]
    under = {}
    for edge in rim:
        for v in edge.verts:
            if v not in under:
                under[v] = bm.verts.new(v.co)
    walls = [bm.faces.new((edge.verts[0], edge.verts[1], under[edge.verts[1]], under[edge.verts[0]])) for edge in rim]
    low = set(under.values())
    for v in bm.verts:
        v.co = place(v.co.x, v.co.y, v not in low)
    bmesh.ops.triangulate(bm, faces=walls)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm


def outward(bm, reference):
    """Con la lámina abierta por debajo, recalcular las normales puede dejarla del revés: que mire hacia fuera."""
    if sum(f.normal.dot(reference(f.calc_center_median())) * f.calc_area() for f in bm.faces) < 0:
        bmesh.ops.reverse_faces(bm, faces=bm.faces)
    return bm


def blade_stain(part, root, way, lift, points):
    radius = arsenal.BLADE_RADIUS
    first = math.radians(arsenal.BLADE_START)
    center = root + Vector((-radius * math.cos(first), 0, -radius * math.sin(first)))

    def row_point(row, u):
        """La cara de la hoja en una de sus filas (ver build_blade)."""
        t = row / BLADE_ROWS
        fat, w = 0.0115 * (1 - 0.75 * t), blade_width(t)
        if u <= 0.22:
            y = fat * (0.55 + 0.45 * u / 0.22)
        elif u <= 0.60:
            y = fat * (1 - 0.38 * (u - 0.22) / 0.38)
        else:
            y = fat * 0.62 * max(0.0, 1 - (u - 0.60) / 0.40)
        depth = w * u if u <= 0.60 else w * 0.60 + (w * 0.40 - blade_notch(row)) * (u - 0.60) / 0.40
        angle = math.radians(arsenal.BLADE_START + arsenal.BLADE_SWEEP * t)
        return center + Vector(((radius - depth) * math.cos(angle), way * y, (radius - depth) * math.sin(angle)))

    def place(t, u, out):
        row = min(BLADE_ROWS - 1, int(t * BLADE_ROWS + 1e-6))
        point = row_point(row, u).lerp(row_point(row + 1, u), t * BLADE_ROWS - row)
        return point + Vector((0, way * lift if out else 0, 0))

    cuts = [(0, i / BLADE_ROWS) for i in range(1, BLADE_ROWS)] + [(1, 0.22), (1, 0.60)]
    bm = wrapped_stain(points, cuts, place)
    part._merge(outward(bm, lambda _: Vector((0, way, 0))), "Blood")


def shaft_stain(part, lift, points):
    def place(degrees, z, out):
        angle, r = math.radians(degrees), 0.0205 + (lift if out else -0.004)
        return shaft(z) + Vector((r * math.cos(angle), r * math.sin(angle), 0))

    bm = wrapped_stain(points, [(0, a) for a in range(-150, 211, 30)] + [(1, z) for z in (0.74, 0.84)], place)

    def away(point):
        axis = shaft(point.z)
        return Vector((point.x - axis.x, point.y - axis.y, 0))
    part._merge(outward(bm, away), "Blood")


def build_blade(part, root):
    """La misma media luna (la estela y la punta no se mueven), más ancha y en diez tramos rectos."""
    radius, sweep = arsenal.BLADE_RADIUS, arsenal.BLADE_SWEEP
    first = math.radians(arsenal.BLADE_START)
    center = root + Vector((-radius * math.cos(first), 0, -radius * math.sin(first)))

    def at(t, depth, y=0.0):
        angle = math.radians(arsenal.BLADE_START + sweep * t)
        return center + Vector(((radius - depth) * math.cos(angle), y, (radius - depth) * math.sin(angle)))

    width, count = blade_width, BLADE_ROWS
    for material, low, high in (("Steel", 0.0, 0.60), ("Edge", 0.60, 1.0)):
        bm = bmesh.new()
        rows = []
        for i in range(count + 1):
            t = i / count
            fat = 0.0115 * (1 - 0.75 * t)
            w = width(t)
            if low == 0:  # Lomo plano, cara abombada hasta donde empieza el filo.
                ring = [at(t, 0, fat * 0.55), at(t, w * 0.22, fat), at(t, w * high, fat * 0.62), at(t, w * high, -fat * 0.62), at(t, w * 0.22, -fat), at(t, 0, -fat * 0.55)]
            else:
                ring = [at(t, w * low, fat * 0.62), at(t, w - blade_notch(i), 0), at(t, w * low, -fat * 0.62)]
            rows.append([bm.verts.new(p) for p in ring])
        sides = len(rows[0])
        for a, b in zip(rows, rows[1:]):
            for s in range(sides):
                bm.faces.new((a[s], a[(s + 1) % sides], b[(s + 1) % sides], b[s]))
        bm.faces.new(rows[0])
        bm.faces.new(rows[-1])
        bmesh.ops.triangulate(bm, faces=bm.faces)
        part._merge(bm, material)
    for i, t in enumerate((0.10, 0.20, 0.30)):  # Púas del lomo.
        size = 1 - 0.2 * i
        bm = bmesh.new()
        base = [bm.verts.new(at(t + dt, 0.012, y)) for dt, y in ((0, 0.007), (0.055 * size, 0.007), (0.055 * size, -0.007), (0, -0.007))]
        tip = bm.verts.new(at(t + 0.060 * size, -0.046 * size))
        bm.faces.new(base)
        for s in range(4):
            bm.faces.new((base[s], base[(s + 1) % 4], tip))
        part._merge(bm, "SteelWorn")
    for i in range(6):  # Runas: rombos que se encienden con las mejoras de la siega.
        t = 0.14 + i * 0.105
        angle = math.degrees(math.radians(arsenal.BLADE_START + sweep * t))
        size = width(t)
        part.gem(at(t, size * 0.33), (size * 0.115, 0.0115 * (1 - 0.75 * t) * 1.45, size * 0.24), "Ember", (0, -angle, 0))
    part.box(root + Vector((0.004, 0, -0.036)), (0.080, 0.060, 0.062), "Steel", 0.010, (0, 12, 0))
    for z in (-0.066, -0.006):
        part.box(root + Vector((0.004 + (z + 0.036) * 0.2, 0, z)), (0.088, 0.068, 0.014), "Brass", 0.004, (0, 12, 0))
    for way in (-1, 1):
        part.lathe(root + Vector((-0.016, way * 0.029, -0.036)), (0, way, 0), [(0, 0.011), (0.004, 0.011), (0.007, 0.006)], "Brass", 6)


# --------------------------------------------------------------------------- pistola

def build_pistol():
    tilt = math.tan(math.radians(14))
    part = ToonPart("Pistol")
    part.profile([(-0.026, 0.034), (0.022, 0.034), (0.032, 0.048), (0.150, 0.048), (0.156, 0.056), (0.156, 0.068), (-0.052, 0.068), (-0.072, 0.060), (-0.046, 0.044)], 0.0290, "Steel", 0.0040)
    part.profile([(-0.028, 0.044), (0.022, 0.044), (0.016, 0.004), (0.015 - 0.090 * tilt, -0.064), (-0.036 - 0.090 * tilt, -0.060), (-0.032, 0.008)], 0.0260, "Steel", 0.0050, along='Z')
    for way in (-1, 1):  # Cachas de hueso con una calavera.
        part.profile([(-0.022, 0.032), (0.0155, 0.032), (0.011, 0.004), (0.010 - 0.080 * tilt, -0.050), (-0.029 - 0.080 * tilt, -0.048), (-0.0265, 0.008)], 0.0080, "Bone", 0.0025, way * 0.0130, along='Z')
        for i in range(3):  # Tres costillas.
            z = -0.016 - i * 0.0125
            part.box((way * 0.0170, -0.0085 + z * tilt, z), (0.0030, 0.0250, 0.0050), "Steel", 0.0, (way * 0 + 12, 0, 0))
        part.lathe((way * 0.0160, -0.004, 0.013), (way, 0, 0), [(0, 0.0130), (0.0025, 0.0130), (0.0035, 0.0105)], "Brass", 8)
        part.lathe((way * 0.0130, 0.128, 0.058), (way, 0, 0), [(0, 0.0058), (0.0035, 0.0058), (0.0045, 0.0035)], "Brass", 6)
        part.lathe((way * 0.0130, 0.034, 0.058), (way, 0, 0), [(0, 0.0052), (0.0035, 0.0052), (0.0045, 0.0030)], "SteelWorn", 6)
    part.sweep([(p, 0.0046) for p in ((0, 0.022, 0.050), (0, 0.028, 0.026), (0, 0.042, 0.0150), (0, 0.066, 0.0165), (0, 0.080, 0.030), (0, 0.083, 0.052))], "Steel", 5, 1.3)
    part.profile([(-0.004, 0.058), (0.020, 0.058), (0.016, 0.066), (-0.004, 0.066)], 0.0050, "SteelWorn", 0.0, -0.0155)
    part.profile([(0.094, 0.036), (0.142, 0.036), (0.148, 0.042), (0.148, 0.052), (0.088, 0.052), (0.088, 0.042)], 0.0220, "SteelWorn", 0.0020)
    part.lathe((0, 0.090, 0.085), (0, 1, 0), [(0, 0.0105), (0.084, 0.0105), (0.085, 0.0150), (0.1020, 0.0150), (0.1021, 0.0085), (0.098, 0.0080)], "Brass", 8)
    part.lathe((0, 0.185, 0.085), (0, 1, 0), [(0, 0.0086), (0.0045, 0.0086)], "Hole", 8)
    part.finish()

    trigger = ToonPart("Pistol_Trigger", arsenal.PISTOL_TRIGGER_PIVOT)
    trigger.sweep([((0, 0.046, 0.052), 0.0046), ((0, 0.0515, 0.038), 0.0044), ((0, 0.0530, 0.024), 0.0024)], "Brass", 5, 1.3)
    trigger.finish()
    hammer = ToonPart("Pistol_Hammer", arsenal.PISTOL_HAMMER_PIVOT)
    hammer.profile([(-0.046, 0.062), (-0.056, 0.066), (-0.074, 0.092), (-0.066, 0.097), (-0.052, 0.080)], 0.0090, "SteelWorn", 0.0015)
    hammer.finish()

    slide = ToonPart("Pistol_Slide", (0, 0, 0.085))
    slide.profile([(-0.056, 0.0685), (0.172, 0.0685), (0.172, 0.0950), (0.1600, 0.1060), (-0.046, 0.1060), (-0.056, 0.0960)], 0.0330, "SteelWorn", 0.0060)
    for way in (-1, 1):
        for i in range(4):  # Estrías para tirar.
            slide.box((way * 0.0163, -0.043 + i * 0.0105, 0.0850), (0.0030, 0.0048, 0.0260), "Steel", 0.0, (14, 0, 0))
        for i in range(2):
            slide.box((way * 0.0163, 0.1420 + i * 0.0105, 0.0830), (0.0030, 0.0048, 0.0200), "Steel", 0.0, (14, 0, 0))
        slide.box((way * 0.0163, 0.064 if way < 0 else 0.094, 0.0750), (0.0030, 0.128 if way < 0 else 0.068, 0.0045), "Brass", 0.0)
        for i in range(4 if way < 0 else 2):  # Rombos en vez del grabado.
            slide.gem((way * 0.0166, 0.016 + i * 0.032 + (0.064 if way > 0 else 0), 0.0880), (0.0020, 0.0115, 0.0062), "Brass")
    slide.box((0.0105, 0.040, 0.0980), (0.0140, 0.0400, 0.0180), "Hole", 0.0)
    slide.box((0.0075, 0.040, 0.0930), (0.0130, 0.0300, 0.0180), "Edge", 0.0)
    slide.profile([(0.1460, 0.1040), (0.1660, 0.1010), (0.1610, 0.1170), (0.1540, 0.1170)], 0.0060, "Steel", 0.0)
    slide.box((0, 0.1535, 0.1130), (0.0040, 0.0030, 0.0045), "Ember", 0.0)
    for way in (-1, 1):
        slide.profile([(-0.0520, 0.1030), (-0.0320, 0.1030), (-0.0390, 0.1165), (-0.0500, 0.1165)], 0.0085, "Steel", 0.0, way * 0.0085)
        slide.box((way * 0.0085, -0.0510, 0.1120), (0.0036, 0.0030, 0.0045), "Ember", 0.0)
    slide.finish()

    mag = ToonPart("Pistol_Mag", (0, -0.026, -0.058))
    mag.profile([(-0.034, 0.0), (0.005, 0.0), (0.010 - 0.088 * tilt, -0.066), (-0.036 - 0.088 * tilt, -0.063)], 0.0180, "SteelWorn", 0.0, along='Z')
    mag.profile([(-0.066, -0.0580), (-0.008, -0.0620), (-0.002, -0.0720), (-0.006, -0.0780), (-0.060, -0.0750), (-0.072, -0.0680)], 0.0330, "SteelWorn", 0.0040)
    for i in range(3):
        z = -0.014 - i * 0.0150
        for way in (-1, 1):
            mag.box((way * 0.0090, -0.016 + z * tilt, z), (0.0016, 0.0110, 0.0060), "Brass", 0.0)
    mag.finish()
    arsenal.hand("Pistol_HandR", arsenal.frame((0.0, -0.010, 0.010), pitch=8), arsenal.TRIGGER, wrist=(-4, 0, 8), split=("Index",))
    arsenal.marker("Pistol_Muzzle", (0, 0.192, 0.085))
    arsenal.marker("Pistol_Eject", (0.016, 0.040, 0.096))


# --------------------------------------------------------------------------- metralleta

def build_smg():
    part = ToonPart("Smg")
    part.profile([(-0.116, 0.040), (0.176, 0.040), (0.190, 0.052), (0.190, 0.090), (0.174, 0.104), (-0.100, 0.104), (-0.120, 0.086)], 0.0440, "Steel", 0.0080)
    for i in range(5):  # Aletas.
        part.box((0, 0.066 + i * 0.0200, 0.1060), (0.0260, 0.0090, 0.0090), "SteelWorn", 0.0)
    part.box((0, -0.010, 0.1050), (0.0130, 0.0900, 0.0070), "Brass", 0.0)
    part.profile([(-0.028, 0.046), (0.024, 0.046), (0.014, 0.018), (0.016, 0.000), (0.006, -0.030), (0.004, -0.064), (-0.044, -0.060), (-0.038, -0.028), (-0.032, 0.010)], 0.0320, "Wood", 0.0080, along='Z')
    part.profile([(0.006, -0.0600), (-0.046, -0.0560), (-0.047, -0.0680), (0.006, -0.0720)], 0.0350, "Brass", 0.0030)
    part.sweep([(p, 0.0050) for p in ((0, 0.018, 0.042), (0, 0.027, 0.020), (0, 0.042, 0.0105), (0, 0.068, 0.0130), (0, 0.083, 0.026), (0, 0.086, 0.044))], "Steel", 5, 1.3)
    part.sweep([((0, 0.046, 0.044), 0.0048), ((0, 0.0520, 0.030), 0.0046), ((0, 0.0535, 0.016), 0.0025)], "Brass", 5, 1.3)
    # Culata.
    part.profile([(-0.108, 0.096), (-0.108, 0.046), (-0.165, 0.028), (-0.330, -0.036), (-0.345, 0.000), (-0.345, 0.074), (-0.250, 0.084), (-0.150, 0.084)], 0.0360, "Wood", 0.0100)
    part.profile([(-0.326, -0.042), (-0.342, -0.042), (-0.360, 0.000), (-0.360, 0.080), (-0.338, 0.080), (-0.342, 0.004)], 0.0400, "SteelWorn", 0.0040)
    part.profile([(-0.102, 0.100), (-0.102, 0.041), (-0.124, 0.036), (-0.128, 0.096)], 0.0470, "Brass", 0.0030)
    # Camisa del cañón, de ocho caras, con agujeros en rombo.
    part.lathe((0, 0.182, 0.072), (0, 1, 0), [(0, 0.0285), (0.016, 0.0285), (0.020, 0.0225), (0.190, 0.0225)], "SteelWorn", 8)
    for y in (0.2850, 0.3640):
        part.lathe((0, y, 0.072), (0, 1, 0), [(0, 0.0225), (0.002, 0.0262), (0.012, 0.0262), (0.014, 0.0225)], "Brass", 8)
    for row, y in enumerate((0.218, 0.242, 0.266, 0.314, 0.338)):
        for k in range(8):
            if (k + row) % 2:
                continue
            angle = 2 * math.pi * (k + 0.5) / 8
            direction = Vector((math.cos(angle), 0, math.sin(angle)))
            part.gem(Vector((0, y, 0.072)) + direction * 0.0207, (0.0022, 0.0115, 0.0062), "Hole", (0, -math.degrees(angle), 0))
    part.lathe((0, 0.370, 0.072), (0, 1, 0), [(0, 0.0130), (0.040, 0.0130), (0.044, 0.0215), (0.085, 0.0215), (0.098, 0.0260), (0.0981, 0.0150), (0.090, 0.0130)], "Steel", 8)
    part.lathe((0, 0.457, 0.072), (0, 1, 0), [(0, 0.0152), (0.0065, 0.0152)], "Hole", 8)
    for k in range(3):  # Ventanas del apagallamas.
        part.box((0, 0.4340, 0.072), (0.0440, 0.0180, 0.0075), "Hole", 0.0, (0, 60 * k + 22.5, 0))
    # Puño delantero.
    part.profile([(0.192, 0.060), (0.250, 0.060), (0.242, 0.038), (0.200, 0.038)], 0.0340, "Steel", 0.0040)
    part.lathe((0, 0.221, 0.046), (0, -0.10, -1), [(0, 0.0150), (0.004, 0.0185), (0.012, 0.0185), (0.014, 0.0150)], "Brass", 8)
    part.lathe((0, 0.221, 0.036), (0, -0.10, -1), [(0, 0.0150), (0.018, 0.0185), (0.040, 0.0160), (0.062, 0.0165), (0.084, 0.0205), (0.100, 0.0150)], "Wood", 8)
    # Miras.
    part.box((0, -0.078, 0.1080), (0.0300, 0.0280, 0.0110), "SteelWorn", 0.0020)
    for way in (-1, 1):
        part.profile([(-0.092, 0.110), (-0.064, 0.110), (-0.072, 0.1290), (-0.086, 0.1290)], 0.0070, "SteelWorn", 0.0, way * 0.0110)
        part.box((way * 0.0110, -0.0890, 0.1230), (0.0040, 0.0040, 0.0050), "Ember", 0.0)
    part.profile([(0.3660, 0.092), (0.3860, 0.092), (0.3820, 0.1180), (0.3720, 0.1180)], 0.0070, "Steel", 0.0)
    part.box((0, 0.3715, 0.1130), (0.0045, 0.0035, 0.0055), "Ember", 0.0)
    # Costados: dos listones, calavera y rombos.
    for way in (-1, 1):
        for z in (0.0530, 0.0920):
            part.box((way * 0.0217, 0.034, z), (0.0030, 0.2500, 0.0040), "Brass", 0.0)
        part.lathe((way * 0.0205, -0.066, 0.0725), (way, 0, 0), [(0, 0.0190), (0.0035, 0.0190), (0.0045, 0.0165)], "Brass", 8)
        part.skull((way * 0.0190, -0.066, 0.0735), 0.0150, 'X' if way > 0 else '-X', 1)
        for i in range(5 if way < 0 else 2):
            part.gem((way * 0.0218, -0.022 + i * 0.038 + (0.118 if way > 0 else 0), 0.0725), (0.0028, 0.0150, 0.0090), "Brass")
    part.box((0.0212, 0.045, 0.0790), (0.0034, 0.0700, 0.0200), "Hole", 0.0)
    part.profile([(0.086, 0.028), (0.154, 0.028), (0.160, 0.044), (0.080, 0.044)], 0.0400, "SteelWorn", 0.0030)  # Brocal del tambor.
    part.finish()

    bolt = ToonPart("Smg_Bolt", (0.020, 0.045, 0.082))
    bolt.box((0.0215, 0.045, 0.079), (0.0050, 0.0560, 0.0150), "Edge", 0.0)
    bolt.lathe((0.022, 0.062, 0.080), (1, 0.15, 0.1), [(0, 0.0055), (0.014, 0.0050), (0.016, 0.0100), (0.027, 0.0100), (0.032, 0.0060)], "Brass", 6)
    bolt.finish()

    # Tambor de doce caras.
    mag = ToonPart("Smg_Mag", (0, 0.120, 0.040))
    heart = Vector((0, 0.120, -0.020))
    mag.lathe(heart + Vector((-0.030, 0, 0)), (1, 0, 0), [(0, 0.0500), (0.006, 0.0580), (0.054, 0.0580), (0.060, 0.0500)], "SteelWorn", 12)
    mag.lathe(heart + Vector((-0.006, 0, 0)), (1, 0, 0), [(0, 0.0605), (0.012, 0.0605)], "Brass", 12)
    for way in (-1, 1):
        mag.lathe(heart + Vector((way * 0.0295, 0, 0)), (way, 0, 0), [(0, 0.0450), (0.0025, 0.0430)], "Steel", 12)
        for k in range(6):
            angle = math.radians(k * 60 + 30)
            mag.box(heart + Vector((way * 0.0320, 0.0310 * math.cos(angle), 0.0310 * math.sin(angle))), (0.0040, 0.0180, 0.0065), "Brass", 0.0, (math.degrees(angle), 0, 0))
        mag.skull(heart + Vector((way * 0.0300, 0, 0.0010)), 0.0190, 'X' if way > 0 else '-X', 1)
    mag.box((0, 0.120, 0.036), (0.0300, 0.0500, 0.0300), "SteelWorn", 0.0)
    mag.finish()
    arsenal.hand("Smg_HandR", arsenal.frame((0.0, -0.006, 0.004), pitch=8), arsenal.TRIGGER, wrist=(-4, 0, 8))
    arsenal.hand("Smg_HandL", arsenal.frame((0, 0.216, 0.000), pitch=-6, yaw=-24), arsenal.FIST, left=True, wrist=(-10, 0, -16))
    arsenal.marker("Smg_Muzzle", (0, 0.468, 0.072))
    arsenal.marker("Smg_Eject", (0.024, 0.048, 0.084))


# --------------------------------------------------------------------------- granada

PIN_RING = Vector((-0.0360, -0.004, 0.066))  # El centro de la anilla de la granada.


def build_grenade():
    # La cara mira al jugador; la palanca queda bajo los dedos.
    turn = Matrix.Translation((0, -0.004, 0)) @ Matrix.Rotation(math.radians(140), 4, 'Z') @ Matrix.Translation((0, 0.004, 0))
    part = ToonPart("Grenade")
    part.skull((0, 0.002, 0), 0.058)
    part.lathe((0, -0.004, 0.034), (0, 0, 1), [(0, 0.0290), (0.006, 0.0270), (0.011, 0.0200)], "Steel", 8)
    part.lathe((0, -0.004, 0.044), (0, 0, 1), [(0, 0.0185), (0.003, 0.0210), (0.011, 0.0210), (0.014, 0.0140), (0.027, 0.0140), (0.032, 0.0100)], "Brass", 8)
    part.lathe((0, -0.004, 0.0590), (0, 0, 1), [(0, 0.0155), (0.005, 0.0155)], "Wrap", 8)
    for mesh in part.meshes:
        mesh.transform(turn)
    part.finish()
    lever = ToonPart("Grenade_Lever", (0, -0.010, 0.072))
    outside = [Vector(p) for p in ((0, 0.010, 0.0770), (0, -0.014, 0.0785), (0, -0.036, 0.0680), (0, -0.0530, 0.0430), (0, -0.0560, 0.0080), (0, -0.0620, -0.0060))]
    inside = [(p.y + 0.0042 * n[0], p.z + 0.0042 * n[1]) for p, n in ((p, arsenal.lever_normal(outside, i)) for i, p in enumerate(outside))]
    lever.profile([(p.y, p.z) for p in outside] + inside[::-1], 0.0170, "SteelWorn", 0.0)
    for mesh in lever.meshes:
        mesh.transform(turn)
    lever.finish()
    # La anilla, hacia la izquierda: tira de ella el índice de la otra mano.
    pin = ToonPart("Grenade_Pin", PIN_RING)
    pin.sweep([((0.0200, -0.004, 0.066), 0.0022), ((-0.0200, -0.004, 0.066), 0.0022)], "Edge", 5)
    pin.sweep([(PIN_RING + Vector((0.0160 * math.cos(a), 0, 0.0160 * math.sin(a))), 0.0029) for a in (2 * math.pi * k / 10 for k in range(10))], "Edge", 5, closed=True)
    pin.finish()
    # La palma por detrás de la calavera, los dedos por encima de la palanca y el pulgar sobre la frente.
    grab("Grenade", "R", (0.42, -0.45, 0.10), center=(0, 0, -0.008), fingers=(-0.10, 0.85, 0.45), palm=(-0.98, -0.10, 0.10), grip=(0, 0.352, -0.060),
         thumb=(-0.030, -0.010, 0.030), split=arsenal.HUESOS)
    spare("Grenade")


# --------------------------------------------------------------------------- manos que empuñan (ver empunar.py)

# Cómo se lleva cada arma en reposo: restPosition y restRotation de su <Arma>Motion (Unity, cámara de brazos). Solo sirve para
# saber por dónde queda el codo y que el antebrazo salga hacia él. Si se cambia mucho la postura, conviene volver a exportar.
EN_MANO = {
    "Grenade": ((0.14, -0.13, 0.42), (0, -6, 0)),
    "Chainsaw": ((0.23, -0.30, 0.36), (-15, -24, 8)),
    "Knife": ((0.20, -0.08, 0.46), (-32, -10, -8)),
    "Minigun": ((0.24, -0.40, 0.48), (-3, -14, 6)),
    "Launcher": ((0.165, -0.228, 0.37), (-2, -3, 2)),
    "Plague": ((0.23, -0.25, 0.46), (0, -6, 5)),
}
LIBRES = ("Hand", "Blood", "Rope", "Hinge", "Crane", "Round", "Shell")  # Lo que no cuenta como arma al cerrar los dedos sobre ella.


def grab(weapon, side, elbow, **how):
    """La mano side ("R" o "L") del arma, empuñando; elbow: el codo, visto desde la cámara de brazos (x derecha, y arriba, z delante)."""
    bpy.context.view_layer.update()
    gun = empunar.arbol([o for o in bpy.data.objects if o.type == 'MESH' and o.name.split("_")[0] == weapon
                         and not any(word in o.name for word in LIBRES)])
    empunar.empunar(f"{weapon}_Hand{side}", elbow=empunar.codo(EN_MANO[weapon], elbow), gun=gun, left=side == "L", **how)


def spare(weapon):
    """La izquierda de un arma que se lleva con una mano: solo sale en sus tomas (tomas_<arma>.py). Quieta, abajo, donde no se ve."""
    away = empunar.codo(EN_MANO[weapon], (-0.26, -0.52, 0.24))
    grab(weapon, "L", (-0.34, -0.60, 0.02), center=away, fingers=(0.40, 0.70, 0.60), palm=(0.80, -0.30, 0.10), rest_palm=False, split=arsenal.HUESOS)


# --------------------------------------------------------------------------- motosierra (arma de prueba)

# La cadena son tres piezas con los dientes repartidos por igual: el tramo de arriba avanza, la punta gira y el de abajo
# vuelve. Al correr un paso justo, cada tramo queda como estaba: ChainsawRig.cs los mueve en bucle sin que se note.
SAW_Z = 0.012        # Altura del eje de la espada.
SAW_RADIUS = 0.036   # Medio alto de la espada (y radio de la punta).
SAW_NOSE = 0.735     # Centro de la punta (Y).
SAW_PITCH = math.pi * SAW_RADIUS / 4
SAW_RUN = 13         # Pasos de cada tramo recto.


def saw_tooth(part, at, turn, index):
    """Un eslabón con su diente de gubia; turn: giro alrededor de X (0 = tramo de arriba, avanzando hacia +Y)."""
    place = Matrix.Translation(at) @ Matrix.Rotation(turn, 4, 'X')
    first = len(part.meshes)
    part.box((0, 0, -0.001), (0.0125, SAW_PITCH * 0.86, 0.0080), "Steel", 0.0)
    side = 0.0022 if index % 2 else -0.0022
    part.profile([(-0.0090, 0.002), (0.0085, 0.002), (0.0100, 0.0155), (-0.0060, 0.0090)], 0.0080, "Edge", 0.0, side)
    for mesh in part.meshes[first:]:
        mesh.transform(place)


def stain(part, x, points, material):
    """Mancha o desconchón: una lámina irregular pegada al costado x (puntos Y, Z)."""
    part.profile(points, 0.0016, material, 0.0, x)


def stain_on(part, center, pitch, points, material):
    """Mancha tumbada sobre una cara inclinada: puntos (X, a lo largo) desde center; pitch: 0 mira arriba, 90 hacia atrás."""
    first = len(part.meshes)
    part.profile(points, 0.0016, material, 0.0)
    lay = Matrix(((0, 1, 0, 0), (0, 0, 1, 0), (1, 0, 0, 0), (0, 0, 0, 1)))  # El grosor, hacia arriba.
    for mesh in part.meshes[first:]:
        mesh.transform(Matrix.Translation(center) @ Matrix.Rotation(math.radians(pitch), 4, 'X') @ lay)


# Manchas de sangre por nivel, como las del cuchillo: en los dos costados de la espada (puntos Y, Z), de la punta hacia atrás.
SAW_BLOOD_BAR = [
    [[(0.684, 0.043), (0.738, 0.043), (0.757, 0.032), (0.764, 0.014), (0.748, 0.004), (0.734, 0.016), (0.718, 0.012), (0.708, 0.027), (0.692, 0.024)]],
    [[(0.628, -0.019), (0.688, -0.019), (0.706, -0.010), (0.694, 0.004), (0.672, -0.002), (0.656, 0.010), (0.640, -0.004)],
     [(0.716, -0.018), (0.738, -0.019), (0.746, -0.010), (0.730, -0.004)]],
    [[(0.566, 0.043), (0.640, 0.043), (0.656, 0.030), (0.638, 0.015), (0.622, 0.026), (0.604, 0.006), (0.588, 0.024), (0.572, 0.028)]],
    [[(0.508, -0.019), (0.584, -0.019), (0.598, -0.006), (0.576, 0.004), (0.556, -0.006), (0.540, 0.010), (0.522, -0.004)],
     [(0.660, 0.012), (0.676, 0.016), (0.684, 0.008), (0.670, 0.003)]],
    [[(0.462, 0.043), (0.530, 0.043), (0.544, 0.032), (0.526, 0.018), (0.508, 0.028), (0.494, 0.008), (0.478, 0.026)]],
    [[(0.420, -0.019), (0.480, -0.019), (0.492, -0.008), (0.474, 0.006), (0.456, -0.004), (0.436, 0.004)],
     [(0.548, 0.016), (0.566, 0.022), (0.574, 0.012), (0.558, 0.006)]],
    [[(0.374, 0.043), (0.436, 0.043), (0.448, 0.032), (0.428, 0.016), (0.412, 0.026), (0.396, 0.010), (0.380, 0.024)]],
    [[(0.372, -0.019), (0.404, -0.019), (0.412, -0.004), (0.394, 0.004), (0.376, -0.002)],
     [(0.612, -0.004), (0.626, 0.002), (0.630, -0.008), (0.618, -0.014)]],
]

# En la carcasa: nivel -> [(costado x, puntos Y, Z)].
SAW_BLOOD_SIDE = {
    2: [(-0.0576, [(0.286, 0.074), (0.302, 0.060), (0.314, 0.046), (0.300, 0.036), (0.288, 0.048), (0.276, 0.058)])],
    4: [(-0.0576, [(0.232, 0.096), (0.268, 0.088), (0.276, 0.074), (0.258, 0.078), (0.248, 0.072), (0.238, 0.082)]),
        (0.0708, [(0.300, 0.054), (0.326, 0.052), (0.344, 0.036), (0.344, 0.004), (0.328, 0.014), (0.318, 0.000), (0.306, 0.026)])],
    5: [(-0.0722, [(0.214, 0.060), (0.236, 0.050), (0.248, 0.034), (0.234, 0.020), (0.222, 0.034), (0.208, 0.038)])],
    7: [(-0.0722, [(0.222, -0.006), (0.246, 0.002), (0.248, -0.012), (0.230, -0.028), (0.216, -0.022)]),
        (-0.0576, [(0.104, 0.086), (0.142, 0.094), (0.150, 0.080), (0.132, 0.070), (0.124, 0.054), (0.112, 0.068)]),
        (0.0708, [(0.206, 0.054), (0.270, 0.055), (0.264, 0.036), (0.246, 0.042), (0.234, 0.018), (0.220, 0.036)])],
}

# Y tumbadas, donde las ve el jugador: nivel -> [(centro, inclinación, puntos X, a lo largo)].
SAW_BLOOD_TOP = {
    3: [((0.0, 0.2246, 0.1459), 72, [(-0.064, 0.018), (-0.030, 0.018), (-0.026, 0.004), (-0.038, 0.008), (-0.046, -0.010), (-0.056, 0.002)])],
    6: [((0.0, 0.138, 0.1218), 5, [(-0.030, 0.030), (-0.004, 0.030), (0.004, 0.014), (-0.008, 0.002), (-0.016, 0.012), (-0.024, -0.010), (-0.032, 0.006)]),
        ((0.0, 0.2246, 0.1459), 72, [(-0.012, 0.018), (0.024, 0.018), (0.030, 0.006), (0.014, -0.012), (0.004, 0.004), (-0.006, 0.000)])],
    8: [((0.0, 0.0832, 0.0795), 67, [(-0.044, 0.016), (-0.014, 0.016), (-0.018, 0.002), (-0.028, 0.006), (-0.034, -0.014), (-0.042, -0.002)]),
        ((0.0, 0.138, 0.1218), 5, [(0.010, 0.006), (0.030, 0.010), (0.032, -0.014), (0.022, -0.024), (0.016, -0.008)])],
}

# En la cadena, la misma en todos los eslabones: al dar la vuelta cada paso no se nota. Centradas, porque los dientes
# alternan de lado. Nivel -> (ancho, puntos a lo largo y hacia fuera, como en saw_tooth).
SAW_BLOOD_CHAIN = {
    1: (0.0136, [(-0.0118, -0.0046), (-0.0030, -0.0054), (0.0000, -0.0010), (-0.0040, 0.0038), (-0.0118, 0.0036)]),
    3: (0.0130, [(0.0010, 0.0112), (0.0104, 0.0160), (0.0099, 0.0090), (0.0060, 0.0098), (0.0040, 0.0074)]),
    6: (0.0140, [(0.0030, -0.0056), (0.0120, -0.0050), (0.0120, 0.0036), (0.0060, 0.0040), (0.0040, 0.0000)]),
}


def saw_blood():
    """
    La sangre se va acumulando: un nivel por muerte (ChainsawRig.cs enciende Chainsaw_Blood1, 2...). La de la cadena va
    aparte (Chainsaw_Blood1_ChainTop...), con el origen de su tramo, para que corra con él. Cada nivel, algo más separado.
    """
    start = SAW_NOSE - SAW_RUN * SAW_PITCH
    for level, bar in enumerate(SAW_BLOOD_BAR, 1):
        lift = 0.0003 * level
        blood = ToonPart(f"Chainsaw_Blood{level}")
        for points in bar:
            for way in (-1, 1):
                stain(blood, way * (0.0052 + lift), points, "Blood")
        for x, points in SAW_BLOOD_SIDE.get(level, ()):
            stain(blood, x + math.copysign(lift, x), points, "Blood")
        for center, pitch, points in SAW_BLOOD_TOP.get(level, ()):
            stain_on(blood, center, pitch, points, "Blood")
        blood.finish()
        if level not in SAW_BLOOD_CHAIN:
            continue

        width, points = SAW_BLOOD_CHAIN[level]
        runs = {
            "ChainTop": (start, [((0, start + i * SAW_PITCH, SAW_Z + SAW_RADIUS), 0.0) for i in range(SAW_RUN)]),
            "ChainLow": (start, [((0, SAW_NOSE - i * SAW_PITCH, SAW_Z - SAW_RADIUS), math.pi) for i in range(SAW_RUN)]),
            "ChainTip": (SAW_NOSE, [((0, SAW_NOSE + SAW_RADIUS * math.sin(a), SAW_Z + SAW_RADIUS * math.cos(a)), -a) for a in (math.pi * i / 4 for i in range(4))]),
        }
        for run, (origin, links) in runs.items():
            blood = ToonPart(f"Chainsaw_Blood{level}_{run}", (0, origin, SAW_Z))
            for at, turn in links:
                first = len(blood.meshes)
                blood.profile(points, width, "Blood", 0.0)
                for mesh in blood.meshes[first:]:
                    mesh.transform(Matrix.Translation(at) @ Matrix.Rotation(turn, 4, 'X'))
            blood.finish()


def build_chainsaw():
    part = ToonPart("Chainsaw")
    # Cárter y carcasa naranja.
    part.profile([(0.085, -0.070), (0.315, -0.070), (0.335, -0.048), (0.335, 0.030), (0.085, 0.030)], 0.1000, "Steel", 0.0080)
    part.profile([(0.080, 0.010), (0.318, 0.010), (0.322, 0.052), (0.270, 0.098), (0.170, 0.112), (0.092, 0.098), (0.076, 0.060)], 0.1120, "Paint", 0.0120)
    part.profile([(0.084, 0.088), (0.176, 0.104), (0.172, 0.124), (0.104, 0.118), (0.086, 0.104)], 0.0780, "Rubber", 0.0060)  # Filtro.
    part.lathe((0, 0.136, 0.116), (0, -0.1, 1), [(0, 0.0130), (0.010, 0.0130), (0.013, 0.0090)], "SteelWorn", 6)
    for i in range(4):  # Aletas del cilindro, en lo alto.
        part.box((0, 0.200 + i * 0.0165, 0.1080 - i * 0.0052), (0.0700, 0.0070, 0.0120), "Hole", 0.0, (-14, 0, 0))
    # Arranque: tapa redonda con rejilla en el lado que ve el jugador.
    heart = Vector((-0.050, 0.205, 0.016))
    part.lathe(heart, (-1, 0, 0), [(0, 0.0620), (0.014, 0.0600), (0.020, 0.0520)], "Paint", 12)
    part.lathe(heart + Vector((-0.019, 0, 0)), (-1, 0, 0), [(0, 0.0180), (0.006, 0.0180), (0.008, 0.0130)], "Steel", 8)
    for k in range(8):
        angle = 2 * math.pi * (k + 0.5) / 8
        part.box(heart + Vector((-0.0195, 0.0350 * math.cos(angle), 0.0350 * math.sin(angle))), (0.0040, 0.0240, 0.0075), "Hole", 0.0, (math.degrees(angle), 0, 0))
    part.lathe((-0.054, 0.104, 0.044), (-1, 0, 0), [(0, 0.0120), (0.009, 0.0110), (0.012, 0.0070)], "Steel", 8)  # Casquillo de la cuerda.
    for y in (0.112, 0.298):  # Tapones de gasolina y aceite.
        part.lathe((-0.049, y, -0.042), (-1, 0, 0), [(0, 0.0190), (0.011, 0.0190), (0.014, 0.0150)], "Rubber", 8)
        part.box((-0.0640, y, -0.042), (0.0050, 0.0260, 0.0060), "SteelWorn", 0.0, (25, 0, 0))
    # Tapa del embrague, sin pintura ya, con sus dos tuercas.
    part.profile([(0.150, -0.050), (0.330, -0.044), (0.352, -0.020), (0.352, 0.044), (0.330, 0.060), (0.170, 0.060), (0.140, 0.020)], 0.0240, "Paint", 0.0050, 0.0580)
    for y in (0.262, 0.300):
        part.lathe((0.069, y, 0.012), (1, 0, 0), [(0, 0.0095), (0.009, 0.0095)], "SteelWorn", 6)
    # Escape oxidado, delante.
    part.box((-0.020, 0.342, 0.056), (0.0620, 0.0420, 0.0520), "Rust", 0.0060)
    part.lathe((-0.034, 0.352, 0.066), (-0.75, 0.6, 0.35), [(0, 0.0120), (0.034, 0.0120), (0.0341, 0.0085), (0.028, 0.0085)], "Rust", 8)
    part.lathe(Vector((-0.034, 0.352, 0.066)) + Vector((-0.75, 0.6, 0.35)).normalized() * 0.0290, (-0.75, 0.6, 0.35), [(0, 0.0086), (0.002, 0.0086)], "Hole", 8)
    # Garras de apoyo.
    for x in (-0.024, 0.030):
        part.profile([(0.330, -0.062), (0.345, -0.062), (0.368, -0.056), (0.350, -0.044), (0.372, -0.032), (0.350, -0.022), (0.366, -0.008), (0.330, -0.004)], 0.0060, "SteelWorn", 0.0, x)
    # Asa trasera: empuñadura inclinada, gatillo y el aro de abajo.
    grip = [((0, 0.100, 0.076), 0.0200), ((0, 0.052, 0.074), 0.0190), ((0, 0.022, 0.052), 0.0185), ((0, 0.000, 0.000), 0.0185), ((0, -0.020, -0.056), 0.0190), ((0, -0.016, -0.078), 0.0150)]
    part.sweep(grip, "Rubber", 8, 0.9)
    part.sweep([((0, -0.016, -0.076), 0.0135), ((0, 0.030, -0.086), 0.0110), ((0, 0.095, -0.062), 0.0130)], "Paint", 6, 1.5)
    # Asa delantera: un tubo que rodea el cuerpo, remendado con cinta. Por la izquierda va separado para que quepan los dedos.
    bar = [(-0.058, 0.170, -0.052), (-0.101, 0.166, -0.030), (-0.111, 0.164, 0.050), (-0.101, 0.164, 0.130), (-0.072, 0.164, 0.158), (0.050, 0.164, 0.158), (0.078, 0.166, 0.130), (0.076, 0.170, 0.030)]
    part.sweep([(p, 0.0135) for p in bar], "Rubber", 8)
    part.sweep([((0.016, 0.164, 0.158), 0.0165), ((0.036, 0.164, 0.158), 0.0175), ((0.054, 0.164, 0.156), 0.0165)], "Tape", 8)
    part.sweep([((-0.110, 0.164, 0.020), 0.0165), ((-0.111, 0.164, 0.044), 0.0170)], "Tape", 8)
    # Protector de la mano.
    part.box((-0.018, 0.230, 0.144), (0.1200, 0.0100, 0.0420), "Rubber", 0.0040, (-18, 0, 0))
    for way in (-1, 1):
        part.box((-0.018 + way * 0.052, 0.226, 0.104), (0.0150, 0.0100, 0.0560), "Rubber", 0.0, (-6, 0, 0))
    # Espada.
    nose = [(SAW_NOSE + SAW_RADIUS * 0.90 * math.sin(a), SAW_Z + SAW_RADIUS * 0.90 * math.cos(a)) for a in (math.pi * k / 8 for k in range(9))]
    part.profile([(0.300, SAW_Z - SAW_RADIUS * 0.90), (0.300, SAW_Z + SAW_RADIUS * 0.90)] + nose, 0.0090, "SteelWorn", 0.0)
    part.profile([(0.395, SAW_Z - 0.006), (0.395, SAW_Z + 0.006), (0.600, SAW_Z + 0.006), (0.600, SAW_Z - 0.006)], 0.0100, "Steel", 0.0)
    part.lathe((-0.0055, SAW_NOSE, SAW_Z), (1, 0, 0), [(0, 0.0110), (0.0110, 0.0110)], "Steel", 8)
    # Mugre: óxido en la espada; desconchones, grasa y hollín en la carcasa. La sangre va aparte (saw_blood).
    for way in (-1, 1):
        stain(part, way * 0.0046, [(0.420, 0.044), (0.470, 0.044), (0.486, 0.030), (0.455, 0.022), (0.430, 0.028)], "Rust")
        stain(part, way * 0.0046, [(0.610, -0.018), (0.665, -0.018), (0.690, -0.004), (0.650, 0.006), (0.622, -0.002)], "Rust")
    stain(part, -0.0565, [(0.094, 0.080), (0.128, 0.088), (0.122, 0.072), (0.134, 0.060), (0.104, 0.056)], "Rust")
    stain(part, -0.0565, [(0.262, 0.078), (0.282, 0.076), (0.306, 0.050), (0.290, 0.046), (0.276, 0.058)], "Rust")
    stain(part, -0.0565, [(0.215, 0.096), (0.246, 0.092), (0.256, 0.082), (0.232, 0.080)], "SteelWorn")
    stain(part, -0.0565, [(0.288, 0.036), (0.314, 0.040), (0.314, 0.018), (0.284, 0.016)], "Hole")
    stain(part, 0.0705, [(0.180, 0.050), (0.232, 0.052), (0.222, 0.030), (0.198, 0.036), (0.186, 0.022)], "Rust")
    stain(part, -0.0565, [(0.076, 0.052), (0.100, 0.050), (0.126, 0.034), (0.148, 0.020), (0.086, 0.012)], "Hole")
    part.box((-0.034, 0.128, 0.1065), (0.0300, 0.0440, 0.0030), "Rust", 0.0, (10, 0, 18))
    part.box((0.044, 0.116, 0.1040), (0.0200, 0.0380, 0.0030), "Hole", 0.0, (10, 0, -8))
    part.box((0.030, 0.0790, 0.0600), (0.0340, 0.0030, 0.0300), "Rust", 0.0, (0, 20, 0))
    part.box((0.020, 0.262, 0.1010), (0.0500, 0.0360, 0.0030), "Rust", 0.0, (-25, 0, 12))
    part.box((-0.030, 0.296, 0.0770), (0.0260, 0.0300, 0.0030), "Hole", 0.0, (-41, 0, -15))
    part.finish()

    trigger = ToonPart("Chainsaw_Trigger", (0, 0.030, 0.050))
    trigger.sweep([((0, 0.030, 0.050), 0.0055), ((0, 0.036, 0.030), 0.0052), ((0, 0.031, 0.012), 0.0030)], "Wrap", 5, 1.3)
    trigger.finish()

    start = SAW_NOSE - SAW_RUN * SAW_PITCH
    top = ToonPart("Chainsaw_ChainTop", (0, start, SAW_Z))
    low = ToonPart("Chainsaw_ChainLow", (0, start, SAW_Z))
    tip = ToonPart("Chainsaw_ChainTip", (0, SAW_NOSE, SAW_Z))
    for i in range(SAW_RUN):
        saw_tooth(top, (0, start + i * SAW_PITCH, SAW_Z + SAW_RADIUS), 0.0, i)
        saw_tooth(low, (0, SAW_NOSE - i * SAW_PITCH, SAW_Z - SAW_RADIUS), math.pi, i)
    for i in range(4):
        a = math.pi * i / 4
        saw_tooth(tip, (0, SAW_NOSE + SAW_RADIUS * math.sin(a), SAW_Z + SAW_RADIUS * math.cos(a)), -a, i)
    for piece in (top, low, tip):
        piece.finish()
    saw_blood()

    # Tirador del arranque, separado de la carcasa para que quepan los dedos por detrás, y su cuerda, que sale del casquillo (largo 1
    # hacia delante: el juego la apunta al tirador y la estira).
    pull = ToonPart("Chainsaw_Pull", (-0.086, 0.104, 0.044))
    pull.box((-0.086, 0.104, 0.044), (0.0150, 0.0150, 0.0560), "Wrap", 0.0040)
    pull.finish()
    rope = ToonPart("Chainsaw_Rope", (-0.064, 0.104, 0.044))
    rope.box((-0.064, 0.604, 0.044), (0.0045, 1.0, 0.0045), "Bone", 0.0)
    rope.finish()

    # Cada mano se cierra solo sobre su asa (un tubo): estirados, los dedos tropezaban antes con el cuerpo.
    rear = empunar.tubo([((0, 0.045, 0.070), 0.0180), ((0, 0.022, 0.052), 0.0178), ((0, 0, 0), 0.0178), ((0, -0.020, -0.056), 0.0180), ((0, -0.022, -0.075), 0.0180)])
    front = empunar.tubo([((-0.107, 0.165, 0.000), 0.0135), ((-0.111, 0.164, 0.050), 0.0135), ((-0.101, 0.164, 0.130), 0.0130), ((-0.072, 0.164, 0.158), 0.0130)])
    grab("Chainsaw", "R", (0.34, -0.55, -0.05), center=(0, -0.004, -0.006), fingers=(0.22, 0.95, 0), palm=(-0.97, 0.22, 0), held=rear,
         trigger=(0, 0.047, 0.028), thumb="Middle2", split=arsenal.HUESOS)
    grab("Chainsaw", "L", (-0.12, -0.55, 0.10), center=(-0.107, 0.164, 0.104), fingers=(0.10, 0.97, 0.25), palm=(0.98, -0.10, -0.12), held=front,
         thumb="Index3", split=arsenal.HUESOS)
    arsenal.marker("Chainsaw_Exhaust", (-0.060, 0.374, 0.080))
    arsenal.marker("Chainsaw_Bite", (0, 0.640, 0.012))


# --------------------------------------------------------------------------- cuchillo de caza (arma de prueba)

# Se empuña al revés: el mango va de pie (Z), el pulgar arriba junto al pomo y la hoja sale por debajo del meñique.
# El filo mira hacia delante (+Y), el lomo hacia atrás, y la punta se curva con un contrafilo. Diseño propio.
KNIFE_EDGE = [(0.034, -0.080), (0.041, -0.100), (0.045, -0.140), (0.047, -0.190), (0.046, -0.235), (0.041, -0.272), (0.032, -0.303),
              (0.019, -0.327), (0.004, -0.346)]
KNIFE_SPINE = [(0.004, -0.346), (0.001, -0.318), (-0.004, -0.290), (-0.010, -0.264), (-0.014, -0.244), (-0.014, -0.068)]


# Manchas de sangre por nivel: (separación de la cara de la hoja, guarda o mango; puntos Y, Z).
KNIFE_BLOOD = [
    [(0.0040, [(0.006, -0.300), (0.020, -0.296), (0.028, -0.306), (0.016, -0.326), (0.006, -0.336), (0.002, -0.318)])],
    [(0.0040, [(-0.002, -0.268), (0.014, -0.262), (0.030, -0.272), (0.034, -0.292), (0.022, -0.300), (0.010, -0.298), (0.000, -0.290)]),
     (0.0040, [(0.036, -0.236), (0.042, -0.240), (0.040, -0.258), (0.035, -0.252)])],
    [(0.0040, [(0.016, -0.205), (0.030, -0.200), (0.043, -0.214), (0.044, -0.250), (0.036, -0.262), (0.026, -0.246), (0.018, -0.232), (0.022, -0.218)]),
     (0.0040, [(-0.008, -0.240), (0.004, -0.236), (0.006, -0.256), (-0.004, -0.262), (-0.011, -0.252)])],
    [(0.0040, [(0.010, -0.150), (0.020, -0.146), (0.022, -0.180), (0.018, -0.196), (0.012, -0.186)]),
     (0.0040, [(0.030, -0.140), (0.044, -0.142), (0.045, -0.180), (0.038, -0.190), (0.032, -0.170)]),
     (0.0040, [(-0.012, -0.170), (-0.004, -0.166), (-0.006, -0.205), (-0.012, -0.212)])],
    [(0.0040, [(0.000, -0.080), (0.030, -0.080), (0.040, -0.104), (0.030, -0.120), (0.018, -0.112), (0.008, -0.126), (-0.002, -0.110)]),
     (0.0040, [(-0.012, -0.100), (-0.004, -0.098), (-0.005, -0.140), (-0.012, -0.146)])],
    [(0.0080, [(0.004, -0.071), (0.036, -0.071), (0.044, -0.066), (0.030, -0.060), (0.012, -0.062)]),
     (0.0150, [(0.004, -0.056), (0.018, -0.056), (0.016, -0.030), (0.010, -0.036), (0.006, -0.046)])],
]


def build_knife():
    part = ToonPart("Knife")
    # Hoja ancha: talón recto, filo con barriga que sube a la punta y contrafilo curvo en el lomo.
    part.profile([(-0.014, -0.068), (0.034, -0.068)] + KNIFE_EDGE + KNIFE_SPINE[1:-1], 0.0052, "SteelWorn", 0.0010)
    for way in (-1, 1):
        x = way * 0.0029
        inner = [(0.026, -0.086), (0.033, -0.104), (0.037, -0.140), (0.038, -0.190), (0.037, -0.233), (0.032, -0.267), (0.024, -0.295), (0.013, -0.318)]
        stain(part, x, KNIFE_EDGE + inner[::-1], "Edge")                                                             # Filo.
        stain(part, x, [(-0.010, -0.250), (-0.004, -0.275), (0.001, -0.300), (0.004, -0.334), (-0.003, -0.300), (-0.008, -0.276), (-0.013, -0.252)], "Edge")  # Contrafilo.
        stain(part, x, [(-0.008, -0.088), (0.003, -0.088), (0.003, -0.205), (-0.0025, -0.218), (-0.008, -0.205)], "Steel")  # Vaceo.
    # Guarda de acero: sale más hacia el filo, con la punta de atrás doblada hacia el pomo.
    part.profile([(-0.026, -0.072), (0.046, -0.072), (0.052, -0.066), (0.044, -0.058), (-0.020, -0.058), (-0.032, -0.050), (-0.036, -0.056)],
                 0.0150, "Steel", 0.0020)
    # Mango oscuro con cuatro dedos marcados por delante.
    grip = [(-0.017, -0.058), (0.017, -0.058), (0.020, -0.046), (0.015, -0.032), (0.020, -0.018), (0.015, -0.005), (0.020, 0.009), (0.015, 0.022),
            (0.019, 0.038), (0.017, 0.054), (-0.015, 0.054), (-0.019, 0.030), (-0.017, 0.000), (-0.019, -0.032)]
    part.profile(grip, 0.0290, "Rubber", 0.0050)
    for way in (-1, 1):  # Remaches y un fleje de acero en cada cacha.
        for z in (-0.034, 0.026):
            part.lathe((way * 0.0142, 0.0, z), (way, 0, 0), [(0, 0.0045), (0.0018, 0.0045), (0.0026, 0.0030)], "SteelWorn", 6)
        part.box((way * 0.0138, -0.0165, -0.002), (0.0030, 0.0036, 0.108), "Steel", 0.0)
    # Pomo: un casquete de acero con su agujero para el cordón.
    part.profile([(-0.018, 0.054), (0.018, 0.054), (0.020, 0.062), (0.012, 0.074), (-0.012, 0.074), (-0.020, 0.062)], 0.0260, "Steel", 0.0030)
    part.lathe((-0.0135, 0.0, 0.064), (1, 0, 0), [(0, 0.0042), (0.027, 0.0042)], "Hole", 6)
    part.finish()

    # La sangre se va acumulando: un nivel por muerte (KnifeRig.cs enciende Knife_Blood1, 2...). Cada nivel algo
    # más separado de la hoja que el anterior, para que no se peleen donde se pisan.
    for level, stains in enumerate(KNIFE_BLOOD, 1):
        blood = ToonPart(f"Knife_Blood{level}")
        for way in (-1, 1):
            for x, points in stains:
                stain(blood, way * (x + 0.0003 * level), points, "Blood")
        blood.finish()

    # Puño cerrado sobre el mango, con el pulgar cruzado por encima del índice.
    grab("Knife", "R", (0.40, -0.42, 0.15), center=(0, 0, -0.002), fingers=(0.10, 0.99, 0.15), palm=(-0.99, 0.10, 0), thumb="Index3", split=arsenal.HUESOS)
    arsenal.marker("Knife_Tip", (0, 0.004, -0.346))


# --------------------------------------------------------------------------- minigun (arma de prueba)

# Como la pistola y el subfusil del juego (Flat Guns West): un arma de verdad, acero negro con detalles en gris, sin
# adornos. Seis cañones que giran juntos (Minigun_Barrels, con su origen en el eje: el rig los hace girar sobre Y),
# motor detrás, alimentador en el costado derecho (un cajón inclinado, atornillado al arma, con la cinta a la vista) y, encajada en
# él por debajo, la caja de munición (Minigun_Mag) con su asa: la cierra la palanca del alimentador (Minigun_Latch),
# empuñadura con gatillo, asa arriba (ahí la lleva la derecha, a la cadera) y puño delantero para la izquierda. Debajo del motor y a la izquierda de la
# caja no hay nada: por ahí van los antebrazos hacia los hombros.
GUN_Z = 0.105        # Altura del eje de los cañones.
GUN_HUB = 0.262      # Donde empiezan los cañones (Y).
GUN_RING = 0.030     # Distancia de cada cañón al eje.
GUN_LENGTH = 0.470   # Largo de los cañones.


FEED_X = 0.112       # El costado de fuera del alimentador.
MAG_X = 0.084        # El centro de la caja, y su costado de fuera.
MAG_OUT = 0.114
MAG_WAIST = 0.100    # Detrás es más estrecha: ahí va el asa, y caben los dedos.
MAG_GRIP = (0.1580, 0.0720)  # La barra del asa de la caja (X, Y); va de pie.
LATCH = (0.1175, 0.1600, 0.0820)  # El gozne de la palanca: se levanta, girando sobre X.
LATCH_BAR = (0.1230, 0.1860, 0.0390)  # Su tirador: de qué X a qué X sale del costado, y su Y.


def slab(part, points, start, end, material, bevel=0.0):
    """Silueta vista de frente (X, Z), a lo largo de Y."""
    bm = bmesh.new()
    face = bm.faces.new([bm.verts.new((x, start, z)) for x, z in points])
    moved = bmesh.ops.extrude_face_region(bm, geom=[face])
    bmesh.ops.translate(bm, vec=(0, end - start, 0), verts=[v for v in moved["geom"] if isinstance(v, bmesh.types.BMVert)])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    part._bevel(bm, bevel, 1, 0.3)
    return part._merge(bm, material)


def loft(part, rows, material):
    """Cuerpo macizo entre secciones, todas con los mismos puntos."""
    bm = bmesh.new()
    rows = [[bm.verts.new(p) for p in row] for row in rows]
    for a, b in zip(rows, rows[1:]):
        for s in range(len(a)):
            bm.faces.new((a[s], a[(s + 1) % len(a)], b[(s + 1) % len(a)], b[s]))
    bm.faces.new(rows[0])
    bm.faces.new(rows[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return part._merge(bm, material)


def round_(part, x, y, z, length, radius=0.0050):
    """Un cartucho tumbado hacia delante: culote, vaina, cuello y bala."""
    part.lathe((x, y, z), (0, 1, 0), [(0, radius), (length * 0.05, radius), (length * 0.06, radius * 0.82), (length * 0.09, radius * 0.82), (length * 0.10, radius), (length * 0.62, radius), (length * 0.70, radius * 0.66)], "Brass", 7)
    part.lathe((x, y + length * 0.68, z), (0, 1, 0), [(0, radius * 0.60), (length * 0.14, radius * 0.56), (length * 0.32, radius * 0.08)], "SteelWorn", 7)


def build_feeder(part):
    """El alimentador: nace del costado del cajón y tapa la boca de la caja, así que la caja no cuelga de nada."""
    top, edge = (0.0420, 0.1380), (0.0880, 0.1240)
    slab(part, [(0.0400, 0.0560), (FEED_X, 0.0560), (FEED_X, 0.0980), edge, top, (0.0400, 0.1380)], 0.0640, 0.1760, "Steel", 0.0022)
    for y in (0.0640, 0.1700):  # Los dos zunchos que lo abrazan.
        slab(part, [(0.0400, 0.0550), (FEED_X + 0.0016, 0.0550), (FEED_X + 0.0016, 0.0988), (edge[0] + 0.0008, edge[1] + 0.0018), (top[0], top[1] + 0.0018)], y - 0.0015, y + 0.0075, "SteelWorn", 0.0006)
        for x, z in ((FEED_X + 0.0016, 0.0620), (FEED_X + 0.0016, 0.0930)):
            part.lathe((x, y + 0.0030, z), (1, 0, 0), [(0, 0.0032), (0.0014, 0.0032), (0.0020, 0.0022)], "Steel", 6)
    part.box(((0.0400 + FEED_X) / 2, 0.1200, 0.0552), (0.0620, 0.0960, 0.0016), "Hole", 0.0)  # La boca, debajo.
    part.lathe((0.0455, 0.0780, 0.1395), (0, 1, 0), [(0, 0.0036), (0.0840, 0.0036)], "SteelWorn", 7)  # El gozne de la tapa.
    # La tapa lleva una ranura por la que se ve pasar la cinta.
    angle = math.degrees(math.atan2(edge[1] - top[1], edge[0] - top[0]))
    along = Vector((edge[0] - top[0], 0, edge[1] - top[1])).normalized()
    up = Vector((-along.z, 0, along.x))
    def on(t, y, lift):
        return tuple(Vector((top[0], y, top[1])) + along * t + up * lift)
    part.box(on(0.0265, 0.1200, 0.0002), (0.0360, 0.0680, 0.0012), "Hole", 0.0, (0, -angle, 0))
    for k in range(4):  # Sueltos: MinigunRig los hace entrar según se dispara. El cuarto espera debajo del borde.
        x, _, z = on(0.0147 + 0.0118 * k, 0, -0.0010 if k < 3 else -0.0120)
        belt = ToonPart(f"Minigun_Round{k + 1}", (x, 0.1200, z))
        round_(belt, x, 0.0870, z, 0.0660, 0.0053)
        belt.finish()
    for t, y, size in ((0.0070, 0.1200, (0.0030, 0.0740, 0.0052)), (0.0460, 0.1200, (0.0030, 0.0740, 0.0052)), (0.0265, 0.0845, (0.0420, 0.0030, 0.0052)), (0.0265, 0.1555, (0.0420, 0.0030, 0.0052))):
        part.box(on(t, y, 0.0014), size, "SteelWorn", 0.0006, (0, -angle, 0))
    slope = math.degrees(math.atan2(0.0980 - edge[1], FEED_X - edge[0]))
    for y in (0.0950, 0.1200, 0.1450):
        part.box((0.1004, y, 0.1114), (0.0240, 0.0060, 0.0030), "Steel", 0.0008, (0, -slope, 0))
    # La corredera por la que sube la caja, pegada al costado del arma.
    part.box((0.0490, 0.1200, 0.0140), (0.0070, 0.1040, 0.0900), "Steel", 0.0016)
    for y in (0.0760, 0.1640):
        part.box((0.0530, y, 0.0120), (0.0040, 0.0080, 0.0860), "SteelWorn", 0.0008)
    # El soporte del gozne de la palanca.
    part.box((0.1130, LATCH[1], LATCH[2]), (0.0060, 0.0150, 0.0240), "SteelWorn", 0.0012)


def build_latch():
    latch = ToonPart("Minigun_Latch", LATCH)
    x, y, z = LATCH
    latch.lathe((x + 0.0015, y, z - 0.0100), (0, 0, 1), [(0, 0.0046), (0.0200, 0.0046)], "SteelWorn", 8)
    latch.profile([(y - 0.0010, z - 0.0070), (y - 0.0010, z + 0.0070), (y - 0.0500, z + 0.0085), (y - 0.1120, z + 0.0055), (y - 0.1120, z - 0.0055), (y - 0.0500, z - 0.0085)], 0.0052, "Steel", 0.0014, x + 0.0015)
    latch.box((x + 0.0044, y - 0.0320, z), (0.0016, 0.0300, 0.0060), "SteelWorn", 0.0004)
    # El tirador: una barra que sale del costado, a la medida del puño, con su tope en la punta.
    x0, x1, bar = LATCH_BAR
    latch.lathe((x - 0.0010, bar, z), (1, 0, 0), [(0, 0.0100), (0.0050, 0.0100), (0.0065, 0.0080)], "Steel", 8)
    latch.lathe((x0, bar, z), (1, 0, 0), [(0, 0.0066), (0.0030, 0.0076), (x1 - x0 - 0.0060, 0.0076), (x1 - x0 - 0.0050, 0.0066)], "Rubber", 8)
    for k in range(3):
        latch.lathe((x0 + 0.0130 + 0.0150 * k, bar, z), (1, 0, 0), [(0, 0.0082), (0.0026, 0.0082)], "Steel", 8)
    latch.lathe((x1 - 0.0060, bar, z), (1, 0, 0), [(0, 0.0090), (0.0015, 0.0102), (0.0055, 0.0102), (0.0070, 0.0086)], "SteelWorn", 8)
    latch.finish()


def build_magazine():
    mag = ToonPart("Minigun_Mag", (MAG_X, 0.120, 0.044))
    width = 2 * (MAG_OUT - MAG_X)
    # El cuerpo, con las esquinas comidas y el cuello que entra en el alimentador.
    thin, waist = MAG_WAIST - 2 * MAG_X + MAG_OUT, (MAG_WAIST + 2 * MAG_X - MAG_OUT) / 2
    mag.profile([(0.0520, 0.0530), (0.1800, 0.0530), (0.1800, -0.0780), (0.1700, -0.0850), (0.0760, -0.0850), (0.0460, -0.0560), (0.0460, 0.0440)], thin, "Steel", 0.0036, waist)
    mag.profile([(0.1015, 0.0400), (0.1960, 0.0400), (0.1960, -0.0480), (0.1740, -0.0850), (0.1100, -0.0850), (0.1015, -0.0760)], width, "Steel", 0.0036, MAG_X)
    mag.box((MAG_X - 0.0020, 0.1200, 0.0600), (0.0460, 0.0920, 0.0200), "SteelWorn", 0.0020)
    # Cerco del borde, zócalo y dos nervios que lo rodean.
    mag.profile([(0.0500, 0.0490), (0.1900, 0.0490), (0.1972, 0.0400), (0.1972, 0.0350), (0.0448, 0.0350), (0.0448, 0.0420)], width + 0.0030, "SteelWorn", 0.0008, MAG_X)
    mag.profile([(0.0800, -0.0800), (0.1700, -0.0800), (0.1680, -0.0910), (0.0830, -0.0910)], thin - 0.0040, "SteelWorn", 0.0020, waist)
    for y in (0.0600, 0.1850):
        low = -0.0650 if y < 0.1 else -0.0630
        mag.box((waist if y < 0.1 else MAG_X, y, (0.0350 + low) / 2), ((thin if y < 0.1 else width) + 0.0024, 0.0060, 0.0350 - low), "Steel", 0.0008)
    # La ventana del costado, con los cartuchos apilados detrás.
    z0, z1, y0, y1 = -0.0560, 0.0220, 0.1060, 0.1700
    mag.box((MAG_OUT, (y0 + y1) / 2, (z0 + z1) / 2), (0.0010, y1 - y0, z1 - z0), "Hole", 0.0)
    stack = []
    for k in range(7):  # Sueltos, de abajo arriba: MinigunRig los quita según se gasta la caja.
        level = ToonPart(f"Minigun_Stack{k + 1}", (MAG_OUT, (y0 + y1) / 2, z0 + 0.0060 + 0.0110 * k))
        round_(level, MAG_OUT - 0.0012, y0 + 0.0020, z0 + 0.0060 + 0.0110 * k, 0.0600, 0.0050)
        if k == 6:
            for i in range(3):  # Los primeros de la cinta, asomando por el cuello: los últimos en irse.
                round_(level, MAG_X - 0.0140 + 0.0110 * i, 0.0880, 0.0715, 0.0640, 0.0048)
        stack.append(level.finish())
    for y, z, size in (((y0 + y1) / 2, z1 + 0.0015, (0.0060, y1 - y0 + 0.0080, 0.0042)), ((y0 + y1) / 2, z0 - 0.0015, (0.0060, y1 - y0 + 0.0080, 0.0042)),
                       (y0 - 0.0015, (z0 + z1) / 2, (0.0060, 0.0042, z1 - z0 + 0.0040)), (y1 + 0.0015, (z0 + z1) / 2, (0.0060, 0.0042, z1 - z0 + 0.0040))):
        mag.box((MAG_OUT + 0.0008, y, z), size, "SteelWorn", 0.0008)
    mag.box((MAG_OUT + 0.0036, (y0 + y1) / 2, (z0 + z1) / 2), (0.0030, 0.0040, z1 - z0), "Steel", 0.0)  # El travesaño que los sujeta.
    for y, z in ((y0 - 0.0015, z0 - 0.0015), (y0 - 0.0015, z1 + 0.0015), (y1 + 0.0015, z0 - 0.0015), (y1 + 0.0015, z1 + 0.0015)):
        mag.lathe((MAG_OUT + 0.0036, y, z), (1, 0, 0), [(0, 0.0026), (0.0010, 0.0026), (0.0016, 0.0016)], "Steel", 6)
    # El asa: una barra de pie, separada lo justo para los dedos, con sus dos brazos atornillados a la caja.
    x, y = MAG_GRIP
    for z, way in ((-0.0600, -1), (0.0200, 1)):
        mag.sweep([((MAG_WAIST - 0.0020, y + 0.0040, z), 0.0066), ((MAG_WAIST + 0.0400, y + 0.0030, z), 0.0060), ((x - 0.0040, y + 0.0010, z), 0.0060), ((x, y, z - way * 0.0050), 0.0060)], "Steel", 6)
        mag.box((MAG_WAIST + 0.0010, y + 0.0040, z), (0.0040, 0.0200, 0.0190), "SteelWorn", 0.0012)
    mag.lathe((x, y, -0.0560), (0, 0, 1), [(0, 0.0068), (0.0030, 0.0078), (0.0690, 0.0078), (0.0720, 0.0068)], "Rubber", 8)
    for k in range(4):
        mag.lathe((x, y, -0.0440 + 0.0150 * k), (0, 0, 1), [(0, 0.0084), (0.0030, 0.0084)], "Steel", 8)
    can = mag.finish()
    bpy.context.view_layer.update()
    for level in stack:
        level.parent = can
        level.matrix_parent_inverse = can.matrix_world.inverted()


def build_minigun():
    part = ToonPart("Minigun")
    # Cajón con los cantos achaflanados y paneles un poco salidos en los costados, con sus tornillos.
    part.profile([(-0.060, 0.040), (0.231, 0.040), (0.231, 0.152), (-0.050, 0.152), (-0.060, 0.142)], 0.0860, "Steel", 0.0040)
    # El cuello: pasa de la sección del cajón a la del collar, que así no se cruzan.
    square = [(0.043, 0.1149), (0.043, 0.148), (0.039, 0.152), (0.0099, 0.152), (-0.0099, 0.152), (-0.039, 0.152), (-0.043, 0.148), (-0.043, 0.1149),
              (-0.043, 0.0951), (-0.043, 0.044), (-0.039, 0.040), (-0.0099, 0.040), (0.0099, 0.040), (0.039, 0.040), (0.043, 0.044), (0.043, 0.0951)]
    circle = [(0.0505 * math.cos(math.radians(11.25 + 22.5 * k)), GUN_Z + 0.0505 * math.sin(math.radians(11.25 + 22.5 * k))) for k in range(16)]
    loft(part, [[(x + (u - x) * t, y, z + (w - z) * t) for (x, z), (u, w) in zip(square, circle)] for y, t in ((0.2270, 0.0), (0.2490, 1.0))], "Steel")
    for way in (-1, 1):
        part.profile([(-0.040, 0.058), (0.110, 0.058), (0.122, 0.070), (0.122, 0.134), (-0.040, 0.134)], 0.0040, "Steel", 0.0010, way * 0.0440)
        part.profile([(0.140, 0.062), (0.226, 0.062), (0.226, 0.132), (0.140, 0.132)], 0.0040, "Steel", 0.0010, way * 0.0440)
        for y, z in ((-0.030, 0.066), (-0.030, 0.126), (0.100, 0.066), (0.100, 0.126), (0.150, 0.070), (0.216, 0.070), (0.150, 0.124), (0.216, 0.124)):
            part.lathe((way * 0.0460, y, z), (way, 0, 0), [(0, 0.0040), (0.0018, 0.0040), (0.0024, 0.0028)], "SteelWorn", 6)
    part.box((0, 0.180, 0.0390), (0.0240, 0.0500, 0.0030), "Hole", 0.0)  # Ventana de expulsión, debajo.
    # Raíl de arriba y asa de transporte.
    part.box((0, 0.080, 0.1570), (0.0240, 0.2600, 0.0080), "Steel", 0.0010)
    for i in range(14):
        part.box((0, -0.040 + i * 0.0185, 0.1630), (0.0240, 0.0090, 0.0050), "Steel", 0.0)
    part.sweep([((0, 0.040, 0.160), 0.0085), ((0, 0.052, 0.200), 0.0085), ((0, 0.074, 0.214), 0.0085), ((0, 0.150, 0.214), 0.0085), ((0, 0.172, 0.200), 0.0085),
                ((0, 0.184, 0.160), 0.0085)], "Steel", 6, 1.6)
    part.box((0, 0.112, 0.2160), (0.0170, 0.0700, 0.0080), "SteelWorn", 0.0010)  # Goma del asa.
    # Collar delante, donde gira la cabeza de los cañones, con un aro gris donde acaba el cuello.
    part.lathe((0, 0.248, GUN_Z), (0, 1, 0), [(0, 0.0500), (0.001, 0.0520), (0.012, 0.0520), (0.014, 0.0480)], "Steel", 16)
    part.lathe((0, 0.2476, GUN_Z), (0, 1, 0), [(0, 0.0505), (0.0006, 0.0536), (0.0036, 0.0536), (0.0042, 0.0505)], "SteelWorn", 16)
    # Motor detrás: tambor con aletas y tapa gris, y un cable hasta el cajón por arriba.
    part.lathe((0, -0.058, GUN_Z), (0, -1, 0), [(0, 0.0420), (0.004, 0.0460), (0.100, 0.0460), (0.110, 0.0390), (0.118, 0.0240)], "Steel", 16)
    for y in (-0.074, -0.088, -0.102, -0.116, -0.130):
        part.lathe((0, y, GUN_Z), (0, -1, 0), [(0, 0.0490), (0.005, 0.0490)], "Steel", 16)
    part.lathe((0, -0.168, GUN_Z), (0, -1, 0), [(0, 0.0300), (0.008, 0.0300), (0.012, 0.0180)], "SteelWorn", 16)
    part.sweep([((0.030, -0.150, 0.140), 0.0045), ((0.036, -0.120, 0.156), 0.0045), ((0.034, -0.080, 0.158), 0.0045), ((0.030, -0.050, 0.150), 0.0045)], "Steel", 5)
    # Empuñadura con estrías, guardamonte y gatillo (como el subfusil).
    part.profile([(-0.028, 0.046), (0.024, 0.046), (0.014, 0.018), (0.016, 0.000), (0.006, -0.030), (0.004, -0.064), (-0.044, -0.060), (-0.038, -0.028), (-0.032, 0.010)],
                 0.0320, "Steel", 0.0060, along='Z')
    part.profile([(0.006, -0.0600), (-0.046, -0.0560), (-0.047, -0.0680), (0.006, -0.0720)], 0.0350, "Steel", 0.0030)
    for way in (-1, 1):
        for i in range(4):
            z = -0.010 - i * 0.012
            part.box((way * 0.0165, -0.020 + z * 0.12, z), (0.0020, 0.0280, 0.0040), "SteelWorn", 0.0)
    part.sweep([(p, 0.0050) for p in ((0, 0.018, 0.042), (0, 0.027, 0.020), (0, 0.042, 0.0105), (0, 0.068, 0.0130), (0, 0.083, 0.026), (0, 0.086, 0.044))], "Steel", 5, 1.3)
    # Puño delantero bajo el morro: su zócalo sube hasta el cuello y el collar.
    part.profile([(0.222, 0.044), (0.236, 0.057), (0.259, 0.057), (0.276, 0.044), (0.270, 0.030), (0.228, 0.030)], 0.0300, "Steel", 0.0030)
    part.lathe((0, 0.252, 0.034), (0, -0.10, -1), [(0, 0.0150), (0.018, 0.0170), (0.090, 0.0160), (0.100, 0.0130)], "Steel", 10)
    for t in (0.030, 0.048, 0.066):
        part.lathe((0, 0.252 - 0.10 * t, 0.034 - t), (0, -0.10, -1), [(0, 0.0172), (0.004, 0.0172)], "SteelWorn", 10)
    build_feeder(part)
    part.finish()

    trigger = ToonPart("Minigun_Trigger", (0, 0.046, 0.044))
    trigger.sweep([((0, 0.046, 0.044), 0.0048), ((0, 0.0520, 0.030), 0.0046), ((0, 0.0535, 0.016), 0.0025)], "Steel", 5, 1.3)
    trigger.finish()

    # Los seis cañones (grises) con su cabeza, el eje y dos abrazaderas negras.
    barrels = ToonPart("Minigun_Barrels", (0, GUN_HUB, GUN_Z))
    barrels.lathe((0, GUN_HUB, GUN_Z), (0, 1, 0), [(0, 0.0460), (0.034, 0.0460), (0.040, 0.0400)], "Steel", 16)
    barrels.lathe((0, GUN_HUB, GUN_Z), (0, 1, 0), [(0, 0.0090), (GUN_LENGTH - 0.010, 0.0090)], "Steel", 8)
    for k in range(6):
        angle = 2 * math.pi * k / 6 + math.pi / 6
        offset = Vector((GUN_RING * math.cos(angle), 0, GUN_RING * math.sin(angle)))
        start = Vector((0, GUN_HUB + 0.030, GUN_Z)) + offset
        barrels.lathe(start, (0, 1, 0), [(0, 0.0100), (GUN_LENGTH - 0.030, 0.0100), (GUN_LENGTH - 0.028, 0.0088), (GUN_LENGTH, 0.0088)], "SteelWorn", 8)
        barrels.lathe(start + Vector((0, GUN_LENGTH, 0)), (0, 1, 0), [(0, 0.0055), (0.0010, 0.0055)], "Hole", 8)
    for y, width in ((GUN_HUB + 0.200, 0.016), (GUN_HUB + GUN_LENGTH - 0.040, 0.026)):
        barrels.lathe((0, y, GUN_Z), (0, 1, 0), [(0, 0.0420), (0.003, 0.0445), (width - 0.003, 0.0445), (width, 0.0420)], "Steel", 12)
        barrels.box((0, y + width / 2, GUN_Z + 0.044), (0.0100, width * 0.7, 0.0060), "Steel", 0.0)  # Tornillo de la abrazadera.
    barrels.finish()

    build_latch()
    build_magazine()

    # Se lleva a la cadera: la derecha agarra el asa de arriba desde la derecha (la palma contra la goma, los dedos por encima y
    # cerrados por la izquierda, el pulgar por detrás) y el antebrazo cae recto hacia la esquina de abajo a la derecha; la
    # izquierda, el puño delantero. La derecha se cierra solo sobre la barra: con el arma entera tocaba antes el cajón de debajo.
    bar = empunar.tubo([((0, 0.050, 0.213), 0.0095), ((0, 0.180, 0.213), 0.0095)])
    grab("Minigun", "R", (0.44, -0.42, 0.48), center=(0, 0.112, 0.214), fingers=(-0.62, 0.25, 0.68), palm=(-0.74, 0, -0.60), held=bar, thumb="Index2", split=arsenal.HUESOS)
    grab("Minigun", "L", (-0.20, -0.55, 0.20), center=(0, 0.247, -0.018), fingers=(0.25, 0.95, 0.15), palm=(0.97, -0.25, 0), thumb="Middle2", split=arsenal.HUESOS)
    arsenal.marker("Minigun_Muzzle", (0, GUN_HUB + 0.030 + GUN_LENGTH, GUN_Z))
    arsenal.marker("Minigun_Eject", (0, 0.180, 0.034))
    arsenal.marker("Minigun_Motor", (0, -0.182, GUN_Z))


# --------------------------------------------------------------------------- lanzagranadas (arma de prueba)

# Lanzagranadas de tambor, en el estilo de la minigun: acero negro, detalles grises y nada de adornos. El tambor de
# seis recámaras (Launcher_Cylinder, con su origen en el eje: el rig lo hace girar sobre Y un sexto por disparo) va
# entre el escudo de atrás y la placa de delante; el cañón sale del collar de delante, a la altura de la recámara de arriba.
# Empuñadura y gatillo como la minigun, puño delantero bajo el cañón y, como la minigun, nada
# detrás del cajón (solo una tapa con la anilla de la correa): por ahí va el antebrazo.
CYL_Z = 0.090        # Altura del eje del tambor.
CYL_Y = 0.102        # Donde empieza el tambor (Y).
CYL_LENGTH = 0.134   # Largo del tambor.
CYL_RADIUS = 0.060   # Radio del tambor.
CYL_RING = 0.038     # Distancia de cada recámara al eje.
CYL_HINGE = (-0.0350, 0.0300)   # La bisagra del tambor (X, Z), abajo a la izquierda: gira ahí, con su brazo, y sale por la izquierda.
CYL_OPEN = 88.0      # Grados que se abre.
BORE_Z = CYL_Z + CYL_RING   # Altura del eje del cañón (la recámara de arriba).
BARREL_Y = 0.252     # Donde empieza el cañón.
BARREL_LENGTH = 0.282


def launcher_open(point, degrees=CYL_OPEN):
    """Donde queda, con el tambor abierto, un punto de lo que gira con él."""
    hinge = Vector((CYL_HINGE[0], 0, CYL_HINGE[1]))
    return Matrix.Rotation(math.radians(-degrees), 3, 'Y') @ (Vector(point) - hinge) + hinge


def launcher_seat():
    """La recámara por la que se recarga (arriba a la izquierda del tambor abierto): el culote de la granada metida."""
    angle = math.pi / 2 + 2 * math.pi * 5 / 6
    return launcher_open((CYL_RING * math.cos(angle), CYL_Y, CYL_Z + CYL_RING * math.sin(angle)))


def shell_base(part, base):
    """El culote de una granada, mirando hacia atrás: el reborde y el fulminante."""
    part.lathe(base + Vector((0, 0.0005, 0)), (0, -1, 0), [(0, 0.0172), (0.0032, 0.0172), (0.0042, 0.0160)], "Brass", 10)
    part.lathe(base - Vector((0, 0.0037, 0)), (0, -1, 0), [(0, 0.0062), (0.0010, 0.0062)], "SteelWorn", 8)


def build_launcher():
    part = ToonPart("Launcher")
    # Cajón con paneles y tornillos, como la minigun pero más corto.
    part.profile([(-0.070, 0.040), (0.092, 0.040), (0.092, 0.150), (0.080, 0.162), (-0.058, 0.162), (-0.070, 0.150)], 0.0500, "Steel", 0.0040)
    for way in (-1, 1):
        part.profile([(-0.054, 0.058), (0.070, 0.058), (0.080, 0.068), (0.080, 0.144), (-0.054, 0.144)], 0.0040, "Steel", 0.0010, way * 0.0260)
        for y, z in ((-0.044, 0.068), (-0.044, 0.134), (0.064, 0.068), (0.064, 0.134)):
            part.lathe((way * 0.0280, y, z), (way, 0, 0), [(0, 0.0040), (0.0018, 0.0040), (0.0024, 0.0028)], "SteelWorn", 6)
    part.box((-0.0290, 0.030, 0.110), (0.0060, 0.0260, 0.0140), "SteelWorn", 0.0010)  # Cierre del tambor (lado izquierdo).
    # Escudo de atrás y, delante, el buje del eje y el collar del cañón, unidos por arriba con una barra; el eje asoma por delante.
    part.lathe((0, CYL_Y - 0.016, CYL_Z), (0, 1, 0), [(0, 0.0560), (0.003, 0.0640), (0.013, 0.0640), (0.016, 0.0600)], "Steel", 16)
    part.lathe((0, CYL_Y + CYL_LENGTH, CYL_Z), (0, 1, 0), [(0, 0.0240), (0.003, 0.0270), (0.013, 0.0270), (0.016, 0.0240)], "Steel", 10)  # Buje.
    part.box((0, CYL_Y + CYL_LENGTH + 0.008, (CYL_Z + BORE_Z) / 2), (0.0300, 0.0160, CYL_RING), "Steel", 0.0015)               # Puente.
    part.lathe((0, CYL_Y + CYL_LENGTH, BORE_Z), (0, 1, 0), [(0, 0.0320), (0.003, 0.0350), (0.016, 0.0350)], "Steel", 12)        # Collar del cañón.
    part.box((0, CYL_Y + CYL_LENGTH / 2, 0.157), (0.0300, CYL_LENGTH + 0.030, 0.0100), "Steel", 0.0015)
    part.lathe((0, CYL_Y + CYL_LENGTH + 0.016, CYL_Z), (0, 1, 0), [(0, 0.0120), (0.006, 0.0120), (0.009, 0.0070)], "SteelWorn", 8)
    # Alza de escalera (abatida hacia arriba) sobre la barra y punto de mira al final del cañón.
    for way in (-1, 1):
        part.profile([(0.160, 0.162), (0.190, 0.162), (0.186, 0.194), (0.176, 0.194)], 0.0040, "Steel", 0.0, way * 0.0110)
    part.box((0, 0.181, 0.190), (0.0260, 0.0060, 0.0080), "SteelWorn", 0.0)
    part.box((0, 0.181, 0.1940), (0.0060, 0.0062, 0.0040), "Hole", 0.0)
    part.profile([(BARREL_Y + 0.250, BORE_Z + 0.026), (BARREL_Y + 0.268, BORE_Z + 0.026), (BARREL_Y + 0.264, BORE_Z + 0.058), (BARREL_Y + 0.256, BORE_Z + 0.058)], 0.0070, "Steel", 0.0)
    # Cañón gordo con su boca y un raíl encima.
    end = BARREL_LENGTH
    part.lathe((0, BARREL_Y, BORE_Z), (0, 1, 0), [(0, 0.0300), (0.020, 0.0300), (0.024, 0.0270), (end - 0.030, 0.0270), (end - 0.026, 0.0310), (end - 0.002, 0.0310),
                                                  (end, 0.0230)], "Steel", 12)
    part.lathe((0, BARREL_Y + end - 0.004, BORE_Z), (0, 1, 0), [(0, 0.0225), (0.0045, 0.0225)], "Hole", 12)
    part.box((0, BARREL_Y + 0.125, BORE_Z + 0.029), (0.0220, 0.1700, 0.0080), "Steel", 0.0010)
    for i in range(9):
        part.box((0, BARREL_Y + 0.052 + i * 0.0185, BORE_Z + 0.0345), (0.0220, 0.0090, 0.0045), "Steel", 0.0)
    for way in (-1, 1):  # Respiraderos a los lados del cañón.
        for i in range(4):
            part.box((way * 0.0262, BARREL_Y + 0.070 + i * 0.030, BORE_Z), (0.0030, 0.0180, 0.0070), "SteelWorn", 0.0)
    # Empuñadura con estrías, guardamonte y gatillo (como la minigun).
    part.profile([(-0.028, 0.046), (0.024, 0.046), (0.014, 0.018), (0.016, 0.000), (0.006, -0.030), (0.004, -0.064), (-0.044, -0.060), (-0.038, -0.028), (-0.032, 0.010)],
                 0.0320, "Steel", 0.0060, along='Z')
    part.profile([(0.006, -0.0600), (-0.046, -0.0560), (-0.047, -0.0680), (0.006, -0.0720)], 0.0350, "Steel", 0.0030)
    for way in (-1, 1):
        for i in range(4):
            z = -0.010 - i * 0.012
            part.box((way * 0.0165, -0.020 + z * 0.12, z), (0.0020, 0.0280, 0.0040), "SteelWorn", 0.0)
    part.sweep([(p, 0.0050) for p in ((0, 0.018, 0.042), (0, 0.027, 0.020), (0, 0.042, 0.0105), (0, 0.068, 0.0130), (0, 0.083, 0.026), (0, 0.086, 0.044))], "Steel", 5, 1.3)
    # Puño delantero bajo el cañón.
    grip_y = 0.380
    part.box((0, grip_y, BORE_Z - 0.030), (0.0300, 0.0560, 0.0160), "Steel", 0.0020)
    part.lathe((0, grip_y, BORE_Z - 0.036), (0, -0.10, -1), [(0, 0.0150), (0.018, 0.0170), (0.090, 0.0160), (0.100, 0.0130)], "Steel", 10)
    for t in (0.030, 0.048, 0.066):
        part.lathe((0, grip_y - 0.10 * t, BORE_Z - 0.036 - t), (0, -0.10, -1), [(0, 0.0172), (0.004, 0.0172)], "SteelWorn", 10)
    # Tapa de atrás con la anilla de la correa.
    part.profile([(-0.070, 0.048), (-0.080, 0.056), (-0.082, 0.150), (-0.070, 0.158)], 0.0440, "Steel", 0.0030)
    part.sweep([((0.0, -0.081 - 0.012 * (1 - math.cos(a)), 0.072 + 0.012 * math.sin(a)), 0.0026) for a in (math.pi * k / 6 for k in range(7))], "SteelWorn", 5)
    part.finish()

    # La bisagra del tambor: dos orejas, una en el escudo y otra en el buje. Aparte para que los dedos no la cuenten al cerrarse (LIBRES).
    hinge = Vector((CYL_HINGE[0], 0, CYL_HINGE[1]))
    lugs = ToonPart("Launcher_Hinge")
    for y in (CYL_Y - 0.014, CYL_Y + CYL_LENGTH + 0.0085):
        inner = Vector((-0.022, y, 0.052)) if y < CYL_Y else Vector((-0.012, y, 0.076))
        lugs.sweep([(inner, 0.0085), (hinge + Vector((0, y, 0)), 0.0075)], "Steel", 6)
        lugs.lathe(hinge + Vector((0, y - 0.0055, 0)), (0, 1, 0), [(0, 0.0070), (0.0012, 0.0082), (0.0098, 0.0082), (0.011, 0.0070)], "SteelWorn", 8)
    lugs.finish()

    trigger = ToonPart("Launcher_Trigger", (0, 0.046, 0.044))
    trigger.sweep([((0, 0.046, 0.044), 0.0048), ((0, 0.0520, 0.030), 0.0046), ((0, 0.0535, 0.016), 0.0025)], "Steel", 5, 1.3)
    trigger.finish()

    # Tambor de doce caras con estrías entre las recámaras; por delante se ven las seis bocas con el culote de latón.
    cylinder = ToonPart("Launcher_Cylinder", (0, CYL_Y, CYL_Z))
    cylinder.lathe((0, CYL_Y, CYL_Z), (0, 1, 0), [(0, 0.0560), (0.004, CYL_RADIUS), (CYL_LENGTH - 0.004, CYL_RADIUS), (CYL_LENGTH, 0.0560)], "SteelWorn", 12)
    for k in range(6):
        angle = math.pi / 2 + 2 * math.pi * k / 6
        mouth = Vector((CYL_RING * math.cos(angle), CYL_Y + CYL_LENGTH, CYL_Z + CYL_RING * math.sin(angle)))
        cylinder.lathe(mouth - Vector((0, 0.001, 0)), (0, 1, 0), [(0, 0.0185), (0.0015, 0.0185)], "Brass", 10)
        cylinder.lathe(mouth, (0, 1, 0), [(0, 0.0140), (0.0012, 0.0140)], "Hole", 10)
        back = mouth - Vector((0, CYL_LENGTH, 0))  # Por detrás, la recámara: se ve con el tambor abierto.
        cylinder.lathe(back + Vector((0, 0.001, 0)), (0, -1, 0), [(0, 0.0182), (0.0016, 0.0182)], "Steel", 10)
        cylinder.lathe(back, (0, -1, 0), [(0, 0.0158), (0.0010, 0.0158)], "Hole", 10)
        between = angle + math.pi / 6
        cylinder.box((CYL_RADIUS * math.cos(between), CYL_Y + CYL_LENGTH / 2, CYL_Z + CYL_RADIUS * math.sin(between)), (0.0120, CYL_LENGTH - 0.030, 0.0060),
                     "Steel", 0.0, (0, -math.degrees(between) + 90, 0))
    cylinder.finish()

    # Lo que se ve al abrirlo: el brazo de la bisagra con la varilla del extractor, el culote de lo que hay en cada recámara
    # (Launcher_Round0..5: el rig enseña las cargadas) y las dos granadas que lleva la izquierda (Launcher_Shell y Shell2, que vienen
    # metidas en la recámara de recargar, con el tambor abierto).
    front = CYL_Y + CYL_LENGTH + 0.0035
    crane = ToonPart("Launcher_Crane", hinge + Vector((0, CYL_Y, 0)))
    crane.sweep([(hinge + Vector((0, front, 0)), 0.0080), (Vector((-0.012, front, 0.056)), 0.0095), (Vector((0, front, CYL_Z)), 0.0110)], "SteelWorn", 6, 0.34, None)
    crane.lathe((0, front - 0.003, CYL_Z), (0, 1, 0), [(0, 0.0100), (0.006, 0.0100), (0.0065, 0.0050), (0.034, 0.0050), (0.0345, 0.0085), (0.040, 0.0085), (0.042, 0.0060)], "SteelWorn", 8)
    crane.sweep([(hinge + Vector((0, CYL_Y - 0.004, 0)), 0.0042), (hinge + Vector((0, front + 0.002, 0)), 0.0042)], "SteelWorn", 6)
    crane.finish()
    for k in range(6):
        angle = math.pi / 2 + 2 * math.pi * k / 6
        base = Vector((CYL_RING * math.cos(angle), CYL_Y, CYL_Z + CYL_RING * math.sin(angle)))
        round_ = ToonPart(f"Launcher_Round{k}", base)
        shell_base(round_, base)
        round_.finish()
    seat = launcher_seat()
    for name in ("Shell", "Shell2"):
        shell = ToonPart(f"Launcher_{name}", seat)
        shell_base(shell, seat)
        shell.lathe(seat, (0, 1, 0), [(0, 0.0150), (0.046, 0.0150)], "Brass", 10)
        shell.lathe(seat + Vector((0, 0.046, 0)), (0, 1, 0), [(0, 0.0162), (0.006, 0.0162)], "Steel", 10)
        shell.lathe(seat + Vector((0, 0.052, 0)), (0, 1, 0), [(0, 0.0150), (0.016, 0.0140), (0.028, 0.0100), (0.034, 0.0045)], "Paint", 10)
        shell.finish()

    # El índice, en el gatillo; el corazón, justo debajo del guardamonte.
    grab("Launcher", "R", (0.30, -0.50, -0.05), center=(0, -0.010, -0.028), fingers=(0.16, 0.97, 0.14), palm=(-0.97, 0.16, 0), trigger=(0, 0.062, 0.028),
         thumb=(-0.026, 0.012, 0.012), split=arsenal.HUESOS)
    grab("Launcher", "L", (-0.18, -0.55, 0.15), center=(0, grip_y - 0.005, 0.030), fingers=(0.25, 0.95, 0.10), palm=(0.97, -0.25, 0), thumb="Middle2", split=arsenal.HUESOS)
    arsenal.marker("Launcher_Muzzle", (0, BARREL_Y + BARREL_LENGTH, BORE_Z))
    arsenal.marker("Launcher_Eject", (0, CYL_Y + CYL_LENGTH / 2, CYL_Z))


# --------------------------------------------------------------------------- báculo de la plaga (arma de prueba)

# Báculo de la plaga encadenada: un asta oscura con vendas violetas, una calavera que mira al jugador y, sobre ella, dos
# dedos de hueso que se cierran alrededor de un cristal de tinta que flota (Plague_Crystal: el rig lo gira y lo enciende).
# Es corto y se lleva erguido en la derecha, como una antorcha: con las dos manos los antebrazos tapaban la vista.
# Se modela de pie (a lo largo de Z, como la guadaña) y se inclina hacia delante PLAGUE_TILT grados sobre la mano.
PLAGUE_TILT = 24.0
PLAGUE_HEAD = 0.150                      # Donde acaba el asta y empieza la calavera.
PLAGUE_CRYSTAL = PLAGUE_HEAD + 0.165     # Centro del cristal.


def build_plague():
    tilt = Matrix.Rotation(math.radians(-PLAGUE_TILT), 4, 'X')

    def finish(part):
        for mesh in part.meshes:
            mesh.transform(tilt)
        return part.finish()

    def shaft(z):
        # Recta donde se agarra y algo torcida por debajo.
        grip = max(1 - max(0.0, abs(z) - 0.07) / 0.05, 0.0)
        return Vector((0.007 * math.sin(z * 21 + 0.8) * (1 - grip), 0.004 * math.sin(z * 27) * (1 - grip), z))

    part = ToonPart("Plague")
    marks = (-0.190, -0.150, -0.105, -0.070, 0.070, 0.107, PLAGUE_HEAD)
    part.sweep([(shaft(z), 0.0155 + 0.0020 * (i % 2)) for i, z in enumerate(marks)], "Steel", 7)
    low, high, count = -0.068, 0.068, 9  # Vendas donde se agarra, entre dos aros.
    part.sweep([(shaft(low + (high - low) * i / count), 0.0218 if i % 2 else 0.0194) for i in range(count + 1)], "VioletWrap", 8)
    for z in (low - 0.007, high + 0.007):
        part.lathe(shaft(z) - Vector((0, 0, 0.006)), (0, 0, 1), [(0, 0.0215), (0.003, 0.0245), (0.009, 0.0245), (0.012, 0.0215)], "Brass", 8)
    # Contera: aro de latón y una punta de hueso.
    part.lathe((0, 0, -0.205), (0, 0, 1), [(0, 0.0200), (0.004, 0.0250), (0.018, 0.0250), (0.022, 0.0200)], "Brass", 8)
    part.lathe((0, 0, -0.262), (0, 0, 1), [(0, 0.0010), (0.030, 0.0130), (0.048, 0.0190), (0.058, 0.0170)], "Bone", 6)
    # Copa: capitel facetado del que salen los dedos, con piedras que brillan con el disparo.
    part.lathe((0, 0, PLAGUE_HEAD - 0.040), (0, 0, 1), [(0, 0.0215), (0.010, 0.0290), (0.026, 0.0290), (0.034, 0.0240)], "Brass", 8)
    part.lathe((0, 0, PLAGUE_HEAD - 0.006), (0, 0, 1), [(0, 0.0230), (0.030, 0.0340), (0.052, 0.0360), (0.066, 0.0250), (0.074, 0.0120)], "Steel", 8)
    for k in range(4):
        angle = math.pi / 4 + math.pi / 2 * k
        part.gem((0.0290 * math.cos(angle), 0.0290 * math.sin(angle), PLAGUE_HEAD - 0.022), (0.0075, 0.0075, 0.0095), "Rune")
    part.skull((0, -0.034, PLAGUE_HEAD + 0.030), 0.046, '-Y', eyes="Rune")
    # Dos dedos de hueso: falanges con los nudillos gordos, que se cierran sobre el cristal sin llegar a tocarse.
    for way in (-1, 1):
        joints = [(0.026, 0.004, 0.030), (0.074, 0.004, 0.073), (0.092, 0.004, 0.157), (0.064, 0.004, 0.235), (0.020, 0.004, 0.273)]
        joints = [Vector((way * x, y, PLAGUE_HEAD + z)) for x, y, z in joints]
        sizes = (0.0175, 0.0170, 0.0160, 0.0135, 0.0015)
        for (a, b), (thick, thin) in zip(zip(joints, joints[1:]), zip(sizes, sizes[1:])):
            last = thin < 0.005
            part.sweep([(a, thick * 0.80), (a.lerp(b, 0.12), thick), (a.lerp(b, 0.34), thick * 0.62), (a.lerp(b, 0.72), thin * 0.62 if not last else thick * 0.50),
                        (a.lerp(b, 0.90), thin * 0.98 if not last else thick * 0.24), (b, thin * 0.80)], "Bone", 6)
    finish(part)

    # El cristal: un rombo alto con dos esquirlas al lado, con el origen en su centro.
    center = Vector((0, 0.004, PLAGUE_CRYSTAL))
    crystal = ToonPart("Plague_Crystal", tilt @ center)
    crystal.gem(center, (0.0270, 0.0270, 0.0560), "Rune")
    crystal.gem(center + Vector((0.040, 0.0, 0.022)), (0.0070, 0.0070, 0.0150), "Rune", (0, 14, 0))
    crystal.gem(center + Vector((-0.036, 0.012, -0.026)), (0.0060, 0.0060, 0.0120), "Rune", (0, -18, 0))
    finish(crystal)

    grab("Plague", "R", (0.42, -0.52, 0.10), center=(0, 0, -0.002), fingers=(-0.10, 0.98, 0.12), palm=(-0.98, -0.10, 0), thumb="Index3", split=arsenal.HUESOS)
    spare("Plague")
    arsenal.marker("Plague_Muzzle", tilt @ Vector((0, 0.004, PLAGUE_HEAD + 0.295)))


# --------------------------------------------------------------------------- comprobación y exportación

def render_previews(folder, weapons):
    for name, color in COLORS.items():
        tree = bpy.data.materials[name].node_tree
        bsdf = tree.nodes["Principled BSDF"]
        for link in list(bsdf.inputs["Base Color"].links):
            tree.links.remove(link)
        bsdf.inputs["Base Color"].default_value = (*color, 1)
        bsdf.inputs["Metallic"].default_value = 0.0
        bsdf.inputs["Roughness"].default_value = 0.8
    os.makedirs(folder, exist_ok=True)
    arsenal.render_previews(folder, weapons)


def export_scythe_blood(root):
    """Como arsenal.export_weapons, pero solo las manchas y junto a la guadaña; luego se quitan para que no vayan en su FBX."""
    stains = [o for o in bpy.data.objects if o.name.startswith("Scythe_Blood")]
    bpy.ops.object.select_all(action='DESELECT')
    for obj in stains:
        obj.select_set(True)
    bpy.ops.export_scene.fbx(
        filepath=os.path.join(root, "Assets", "_Project", "Resources", "Arsenal", "Scythe", "ScytheBlood.fbx"), use_selection=True,
        object_types={'MESH'}, apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y', bake_anim=False,
        use_mesh_modifiers=True, mesh_smooth_type='FACE', colors_type='LINEAR')
    for obj in stains:
        bpy.data.objects.remove(obj)
    print("ARSENAL exportado Scythe/ScytheBlood.fbx")


def main():
    preview_only = "--sin-exportar" in sys.argv  # Solo las vistas previas: no escribe nada en el proyecto.
    if preview_only:
        sys.argv.remove("--sin-exportar")
    arsenal.GROUPS += ("ScytheBlood", "Chainsaw", "Knife", "Minigun", "Launcher", "Plague")  # Solo existen en low poly.
    arsenal.VIEWS["Chainsaw"] = [((-1.0, 0.10, 0.42), (0, 0.30, 0.02), 38), ((-0.22, -0.55, 0.42), (0, 0.3, 0.02), 30), ((0.9, 0.75, 0.35), (0, 0.30, 0.02), 38)]
    arsenal.VIEWS["Knife"] = [((-0.75, 0.05, -0.10), (0, 0.0, -0.13), 40), ((0.7, 0.10, -0.05), (0, 0.0, -0.13), 40), ((-0.25, -0.55, 0.20), (0, 0.0, -0.10), 35)]
    arsenal.VIEWS["Minigun"] = [((-1.15, 0.20, 0.42), (0, 0.30, 0.06), 36), ((-0.24, -0.58, 0.40), (0, 0.32, 0.08), 30), ((0.95, 0.95, 0.38), (0, 0.30, 0.06), 36),
                                ((-0.45, 1.25, 0.20), (0, 0.45, 0.10), 34), ((0.30, -0.10, 0.42), (0, 0.11, 0.20), 45), ((-0.32, 0.16, 0.30), (0, 0.11, 0.20), 45)]
    arsenal.VIEWS["Launcher"] = [((-1.15, 0.15, 0.30), (0, 0.15, 0.08), 36), ((-0.24, -0.58, 0.40), (0, 0.25, 0.10), 30), ((0.95, 0.85, 0.32), (0, 0.15, 0.08), 36),
                                 ((-0.40, 1.10, 0.25), (0, 0.30, 0.10), 34), ((-0.30, 0.02, 0.02), (0, 0.02, 0.0), 40), ((0.30, 0.05, 0.0), (0, 0.02, 0.0), 40),
                                 ((-0.30, 0.40, 0.06), (0, 0.38, 0.05), 40), ((0.28, 0.42, 0.02), (0, 0.38, 0.05), 40)]
    arsenal.VIEWS["Plague"] = [((-0.9, 0.10, 0.25), (0, 0.05, 0.08), 38), ((-0.20, -0.44, 0.26), (-0.20, 1.0, 0.26), 24), ((-0.05, -0.55, 0.45), (0, 0.10, 0.20), 40),
                               ((0.35, 0.18, 0.06), (0, 0.0, 0.0), 40)]
    root, weapons, renders = arsenal.parse_args()
    builders = {"Scythe": build_scythe, "ScytheBlood": build_scythe_blood, "Pistol": build_pistol, "Smg": build_smg, "Grenade": build_grenade, "Chainsaw": build_chainsaw, "Knife": build_knife, "Minigun": build_minigun, "Launcher": build_launcher,
                "Plague": build_plague}
    arm.PartBuilder = hands.ToonBuilder
    for name in ("Hole", "Paint", "Rust", "Rubber", "Tape", "Blood", "VioletWrap", "Rune"):  # Agujeros, los colores de la motosierra, la sangre del cuchillo, la guadaña y la motosierra y el violeta de la plaga.
        arsenal.MATERIALS[name] = (COLORS[name], 0.0, 1.0)
        arsenal.MATERIAL_NAMES.append(name)
    arm.reset_scene()
    arsenal.build_materials()
    for group in weapons:
        builders[group]()
    bpy.context.view_layer.update()
    arsenal.bake_hands([obj for obj in bpy.data.objects if obj.type == 'MESH'])
    for obj in bpy.data.objects:
        if obj.type == 'MESH':
            print(f"ARSENAL {obj.name}: {sum(len(p.vertices) - 2 for p in obj.data.polygons)} triángulos")
    if renders:
        render_previews(renders, weapons)
    if not preview_only:
        if "ScytheBlood" in weapons:
            export_scythe_blood(root)
        arsenal.export_weapons(root, [w for w in weapons if w != "ScytheBlood"], suffix="Toon", smooth='FACE')


if __name__ == "__main__":
    main()
