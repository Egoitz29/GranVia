"""Peatón low poly (prueba de estilo): el mismo señor del bombín, facetado y con colores planos.

Uso:  blender -b --factory-startup --python peaton_toon.py -- C:/GranVia [CARPETA_DE_IMÁGENES]
Aprovecha el esqueleto y las animaciones de Art/Characters/Peaton (no hace falta nada más) y escribe
Art/Characters/PeatonToon. Con una carpeta de imágenes, deja además unas vistas previas.
Este peatón ya no sale en el juego: sus piezas las aprovecha ../PeatonVario/peaton_vario.py.
"""
import bpy, bmesh, math, os, random, sys
from mathutils import Matrix, Vector

ARGS = sys.argv[sys.argv.index('--') + 1:]
PROJECT = ARGS[0].rstrip('/') + '/'
PREVIEW = ARGS[1].rstrip('/') + '/' if len(ARGS) > 1 else None
SOURCE = PROJECT + 'Assets/_Project/Art/Characters/Peaton/'
OUT = PROJECT + 'Assets/_Project/Art/Characters/PeatonToon/'
os.makedirs(OUT, exist_ok=True)

PALETTE = {  # Color de cada pieza (sRGB)
    'traje': (62, 99, 160), 'solapa': (86, 126, 188), 'pantalon': (46, 72, 122), 'camisa': (244, 238, 222),
    'corbata': (214, 52, 46), 'piel': (236, 180, 134), 'nariz': (226, 138, 112), 'pelo': (92, 56, 36),
    'ojo': (252, 250, 242), 'pupila': (26, 22, 26), 'boca': (112, 34, 42), 'bombin': (56, 47, 56),
    'cinta': (158, 42, 48), 'zapato': (104, 60, 38), 'suela': (54, 38, 30), 'boton': (34, 50, 84),
}
KEYS = list(PALETTE)
GRID, CELL = 4, 32          # Paleta: cuadrícula de muestras lisas.


def palette_image(path):
    size = GRID * CELL
    image = bpy.data.images.new('PeatonToon_Color', size, size)
    pixels = [0.0] * (size * size * 4)
    for y in range(size):
        for x in range(size):
            k = (y // CELL) * GRID + x // CELL
            color = PALETTE[KEYS[k]]
            i = (y * size + x) * 4
            pixels[i:i + 4] = [color[0] / 255, color[1] / 255, color[2] / 255, 1.0]
    image.pixels = pixels
    image.filepath_raw = path
    image.file_format = 'PNG'
    image.save()
    return image


def swatch(key):
    k = KEYS.index(key)
    return ((k % GRID + 0.5) / GRID, (k // GRID + 0.5) / GRID)


def mix(a, b, t):
    return {a: 1 - t, b: t} if a != b else {a: 1.0}


# Perfil de la chaqueta: altura, medio ancho, medio fondo, centro en Y, pesos
JACKET = [
    (0.83, 0.214, 0.168, -0.012, None),             # El bajo sigue a las piernas: ver hem().
    (0.97, 0.200, 0.166, -0.018, {'Hips': 1.0}),
    (1.11, 0.196, 0.172, -0.026, {'Hips': 0.4, 'Spine': 0.6}),
    (1.26, 0.196, 0.150, -0.014, {'Spine1': 1.0}),
    (1.41, 0.205, 0.124, -0.008, {'Spine2': 1.0}),
    (1.50, 0.150, 0.098, -0.010, {'Spine2': 1.0}),
    (1.555, 0.072, 0.070, -0.014, {'Spine2': 0.6, 'Neck': 0.4}),
]
# La cabeza: ancha de mofletes y estrecha de frente.
HEAD = [(1.545, 0.070, 0.070, -0.030), (1.600, 0.128, 0.122, -0.040), (1.680, 0.156, 0.148, -0.042), (1.770, 0.147, 0.142, -0.036),
        (1.860, 0.128, 0.130, -0.030), (1.940, 0.104, 0.110, -0.026), (1.985, 0.056, 0.060, -0.024)]


def profile(table, z):
    for a, b in zip(table, table[1:]):
        if a[0] <= z <= b[0]:
            t = (z - a[0]) / (b[0] - a[0])
            return [a[i] + (b[i] - a[i]) * t for i in range(4)]
    return table[0] if z < table[0][0] else table[-1]


class Builder:
    """Junta piezas: vértices con sus pesos y caras con su color."""

    def __init__(self):
        self.verts, self.weights, self.faces, self.colors = [], [], [], []
        self.random = random.Random(7)

    def piece(self, verts, weights, faces, colors, outward=None):
        """outward: para placas abiertas, hacia dónde miran; si no, se orienta como sólido cerrado."""
        bm = bmesh.new()
        made = [bm.verts.new(v) for v in verts]
        index = {v: i for i, v in enumerate(made)}
        order = {}
        for f, c in zip(faces, colors):
            order[bm.faces.new([made[i] for i in f])] = c
        if outward is None:
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        else:
            for f in bm.faces:
                f.normal_update()
                if f.normal.dot(Vector(outward)) < 0:
                    f.normal_flip()
        base = len(self.verts)
        self.verts += [Vector(v) for v in verts]
        self.weights += weights
        for f, c in order.items():
            self.faces.append([base + index[v] for v in f.verts])
            self.colors.append(c)
        bm.free()

    def tube(self, rings, color, sides, caps=(True, True), jitter=0.0, half=True):
        """rings: (centro, eje_u, eje_v, pesos). color: texto o función(anillo, lado)."""
        verts, weights, faces, colors = [], [], [], []
        for center, u, v, w in rings:
            for i in range(sides):
                a = 2 * math.pi * (i + (0.5 if half else 0.0)) / sides
                k = 1 + self.random.uniform(-jitter, jitter)
                verts.append(Vector(center) + (Vector(u) * math.cos(a) + Vector(v) * math.sin(a)) * k)
                weights.append(w(a) if callable(w) else w)
        for r in range(len(rings) - 1):
            for i in range(sides):
                j = (i + 1) % sides
                faces.append((r * sides + i, r * sides + j, (r + 1) * sides + j, (r + 1) * sides + i))
                colors.append(color(r, i) if callable(color) else color)
        for wanted, r in zip(caps, (0, len(rings) - 1)):
            if wanted:
                faces.append(tuple(r * sides + i for i in range(sides)))
                colors.append(color(0, 0) if callable(color) else color)
        self.piece(verts, weights, faces, colors)

    def ball(self, center, radius, color, w, sides, rings, stretch=(1, 1, 1), matrix=None):
        table = []
        for r in range(1, rings):
            a = math.pi * r / rings
            table.append((math.cos(a), math.sin(a)))
        verts = [Vector((0, 0, 1))]
        for c, s in table:
            verts += [Vector((s * math.cos(2 * math.pi * i / sides), s * math.sin(2 * math.pi * i / sides), c)) for i in range(sides)]
        verts.append(Vector((0, 0, -1)))
        m = matrix or Matrix.Identity(3)
        verts = [Vector(center) + m @ Vector((v.x * stretch[0], v.y * stretch[1], v.z * stretch[2])) * radius for v in verts]
        faces = [(0, 1 + i, 1 + (i + 1) % sides) for i in range(sides)]
        for r in range(len(table) - 1):
            a, b = 1 + r * sides, 1 + (r + 1) * sides
            faces += [(a + i, a + (i + 1) % sides, b + (i + 1) % sides, b + i) for i in range(sides)]
        last, a = len(verts) - 1, 1 + (len(table) - 1) * sides
        faces += [(last, a + i, a + (i + 1) % sides) for i in range(sides)]
        self.piece(verts, [w] * len(verts), faces, [color] * len(faces))

    def box(self, center, size, color, w, matrix=None, taper=1.0):
        """taper: estrecha el extremo +X."""
        m = matrix or Matrix.Identity(3)
        verts = []
        for x in (-1, 1):
            k = taper if x > 0 else 1.0
            for y, z in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
                verts.append(Vector(center) + m @ Vector((x * size[0] / 2, y * size[1] / 2 * k, z * size[2] / 2 * k)))
        faces = [(0, 1, 2, 3), (4, 5, 6, 7)] + [(i, (i + 1) % 4, 4 + (i + 1) % 4, 4 + i) for i in range(4)]
        self.piece(verts, [w] * 8, faces, [color] * 6)

    def plate(self, points, faces, color, weights, outward=(0, -1, 0)):
        self.piece([Vector(p) for p in points], weights, faces, [color] * len(faces), outward)

    def mesh(self, name, rig, smooth=False):
        """smooth: comparte vértices entre caras (un tercio de vértices). Para la versión lejana, donde no se ven las facetas."""
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(self.verts, [], self.faces)
        layer = mesh.uv_layers.new(name='Atlas')
        for polygon, color in zip(mesh.polygons, self.colors):
            polygon.use_smooth = smooth
            for loop in polygon.loop_indices:
                layer.data[loop].uv = swatch(color)
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.scene.collection.objects.link(obj)
        groups = {}
        for i, weights in enumerate(self.weights):
            for bone, value in weights.items():
                full = 'mixamorig:' + bone
                assert full in rig.data.bones, full
                group = groups.get(full) or groups.setdefault(full, obj.vertex_groups.new(name=full))
                if value > 0:
                    group.add([i], value, 'REPLACE')
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.triangulate(bm, faces=bm.faces, quad_method='SHORT_EDGE')
        bm.to_mesh(mesh)
        bm.free()
        obj.parent = rig
        obj.modifiers.new('Esqueleto', 'ARMATURE').object = rig
        print(name, len(mesh.polygons), 'triángulos')
        return obj


HEAD_W = {'Head': 1.0}


def hem(angle):
    side = math.cos(angle)
    left = 0.30 + 0.30 * side
    return {'Hips': 0.40, 'LeftUpLeg': left, 'RightUpLeg': 0.60 - left}


def body(b, q, dead=False):
    """q: 2 = cerca, 1 = medio, 0 = lejos."""
    sides = (6, 10, 10)[q]
    limb = (4, 5, 7)[q]
    X, Y, Z = Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1))
    rows = JACKET if q else [JACKET[i] for i in (0, 2, 4, 6)]
    front_side = {6: 4, 10: 7}[sides]       # La cara que mira al frente; arriba es el cuello de la camisa.
    cloth = lambda r, i: 'camisa' if q and i == front_side and r == len(rows) - 2 else 'traje'
    b.tube([((0, cy, z), X * rx, Y * ry, w or hem) for z, rx, ry, cy, w in rows], cloth, sides, jitter=0.018 if q == 2 else 0, half=False)

    # Camisa, corbata y solapas: placas justo delante del pecho, siguiendo la chaqueta.
    flat = math.cos(math.pi / sides)
    def front(x, z, gap):
        _, rx, ry, cy = profile(rows, z)
        edge = rx * math.sin(math.pi / sides)
        back = max(abs(x) - edge, 0) * 0.55         # Pasada la cara plana del pecho, la chaqueta se va hacia atrás.
        return Vector((x, cy - ry * flat - gap + back, z))
    chest = lambda z: {'Spine2': 1.0} if z > 1.33 else {'Spine1': 1.0}
    levels = (1.535, 1.50, 1.41, 1.26, 1.19) if q else (1.525, 1.41, 1.19)
    width = lambda z: 0.062 * (z - 1.19) / 0.335
    def strip(left, right, color, gap, zs):
        points, weights, faces = [], [], []
        for z in zs:
            points += [front(left(z), z, gap), front(right(z), z, gap)]
            weights += [chest(z)] * 2
        for i in range(len(zs) - 1):
            faces.append((2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2))
        b.plate(points, faces, color, weights)
    strip(lambda z: -width(z) - 0.002, lambda z: width(z) + 0.002, 'camisa', 0.010, levels)
    tie = lambda z: 0.013 + 0.016 * (1.50 - z) / 0.26
    strip(lambda z: -tie(z), lambda z: tie(z), 'corbata', 0.017, (1.50, 1.41, 1.26) if q else (1.50, 1.41, 1.24))
    if q:
        tip = [front(-tie(1.26), 1.26, 0.017), front(tie(1.26), 1.26, 0.017), front(0, 1.215, 0.017)]
        b.plate(tip, [(0, 1, 2)], 'corbata', [chest(1.2)] * 3)
        b.box(front(0, 1.512, 0.020), (0.040, 0.026, 0.034), 'corbata', {'Spine2': 1.0})
        for s in (-1, 1):
            strip(lambda z: s * width(z), lambda z: s * (width(z) + 0.012 + 0.034 * (z - 1.19) / 0.335), 'solapa', 0.016, levels)
    if q == 2:
        for z in (1.10, 0.99):
            _, _, ry, cy = profile(rows, z)
            b.box((0, cy - ry * flat - 0.006, z), (0.024, 0.014, 0.024), 'boton', {'Hips': 0.4, 'Spine': 0.6} if z > 1.05 else {'Hips': 1.0})
        for s in (-1, 1):       # Cuello de la camisa.
            b.box((s * 0.034, -0.086, 1.552), (0.050, 0.016, 0.034), 'camisa', {'Spine2': 0.6, 'Neck': 0.4}, Matrix.Rotation(s * 0.5, 3, 'Y'))
        b.plate([front(0.080, 1.405, 0.012), front(0.125, 1.405, 0.012), front(0.104, 1.445, 0.012)], [(0, 1, 2)], 'corbata', [{'Spine2': 1.0}] * 3)

    for s, side in ((1, 'Left'), (-1, 'Right')):
        up, low, foot, toe = side + 'UpLeg', side + 'Leg', side + 'Foot', side + 'ToeBase'
        # Pernera ancha, un poco acampanada.
        leg = [(0.93, 0.080, 0.006, {up: 0.6, 'Hips': 0.4}), (0.72, 0.082, -0.016, {up: 1.0}), (0.565, 0.075, -0.030, mix(up, low, 0.25)),
               (0.49, 0.073, -0.030, mix(up, low, 0.75)), (0.28, 0.076, -0.020, {low: 1.0}), (0.075, 0.086, -0.014, {low: 1.0})]
        if q == 0:
            leg = [leg[i] for i in (0, 2, 5)]
            leg[1] = (0.527, 0.078, -0.030, mix(up, low, 0.5))
        b.tube([((s * 0.108, y, z), X * r, Y * r * 1.08, w) for z, r, y, w in leg], 'pantalon', limb)
        # Zapatón.
        shoe = [(0.070, 0.050, 0.070, {foot: 1.0}), (-0.040, 0.062, 0.098, {foot: 1.0}), (-0.170, 0.074, 0.076, mix(foot, toe, 0.5)), (-0.262, 0.050, 0.046, {toe: 1.0})]
        if q == 0:
            shoe = [shoe[0], shoe[2], shoe[3]]
        verts, weights, faces, colors = [], [], [], []
        for y, w, h, bones in shoe:
            c = s * (0.110 + 0.10 * max(0, -y) * 0.5)
            row = [(c - w, y, -0.008), (c + w, y, -0.008), (c + w, y, 0.016), (c + w * 0.7, y, h), (c - w * 0.7, y, h), (c - w, y, 0.016)]
            verts += row
            weights += [bones] * 6
        for r in range(len(shoe) - 1):
            for i in range(6):
                faces.append((r * 6 + i, r * 6 + (i + 1) % 6, (r + 1) * 6 + (i + 1) % 6, (r + 1) * 6 + i))
                colors.append('suela' if i in (0, 1, 5) else 'zapato')
        n = (len(shoe) - 1) * 6
        faces += [tuple(range(6)), tuple(range(n, n + 6))]
        colors += ['zapato', 'zapato']
        b.piece(verts, weights, faces, colors)

        # Manga en tubo, puño y manopla (pose en T: el brazo va por X).
        shoulder, arm, fore, hand, finger = side + 'Shoulder', side + 'Arm', side + 'ForeArm', side + 'Hand', side + 'HandMiddle1'
        sleeve = [(0.150, 0.070, 1.440, {shoulder: 0.5, 'Spine2': 0.5}), (0.215, 0.076, 1.446, mix(shoulder, arm, 0.7)), (0.330, 0.064, 1.449, {arm: 1.0}), (0.425, 0.057, 1.449, mix(arm, fore, 0.25)),
                  (0.480, 0.056, 1.449, mix(arm, fore, 0.75)), (0.690, 0.064, 1.449, {fore: 1.0})]
        if q == 0:
            sleeve = [sleeve[0], sleeve[2], (0.453, 0.057, 1.449, mix(arm, fore, 0.5)), sleeve[5]]
        b.tube([((s * x, -0.018, z), Y * r, Z * r, w) for x, r, z, w in sleeve], 'traje', limb)
        if q:
            b.tube([((s * x, -0.018, 1.449), Y * 0.052, Z * 0.052, {fore: 0.5, hand: 0.5}) for x in (0.680, 0.716)], 'camisa', limb)
        mitten = [(0.700, 0.034, 0.030, {hand: 1.0}), (0.770, 0.060, 0.040, {hand: 1.0}), (0.850, 0.062, 0.040, mix(hand, finger, 0.5)), (0.915, 0.036, 0.026, {finger: 1.0})]
        if q == 0:
            mitten = [mitten[0], mitten[1], mitten[3]]
        b.tube([((s * x, -0.018, 1.445), Y * w, Z * t, bones) for x, w, t, bones in mitten], 'piel', (4, 6, 6)[q])
        if q:
            turn = Matrix.Rotation(-s * 0.9, 3, 'Z') if s > 0 else Matrix.Rotation(math.pi + 0.9, 3, 'Z')
            b.box((s * 0.795, -0.094, 1.440), (0.084, 0.036, 0.040), 'piel', {hand: 1.0}, turn, 0.7)

    face(b, q, dead)


def face(b, q, dead):
    X, Y = Vector((1, 0, 0)), Vector((0, 1, 0))
    sides = (6, 10, 10)[q]
    rows = HEAD if q else [HEAD[i] for i in (0, 2, 4, 6)]
    b.tube([((0, 0.0 + cy, z), X * rx, Y * ry, HEAD_W) for z, rx, ry, cy in rows], 'piel', sides, jitter=0.012 if q == 2 else 0, half=False)
    flat = math.cos(math.pi / sides)
    def front(z):
        _, _, ry, cy = profile(rows, z)
        return cy - ry * flat
    # Pelo: una corona por detrás y los lados; arriba, calvo.
    hair = [(1.700, 0.160, 0.152, -0.036), (1.790, 0.160, 0.156, -0.030), (1.885, 0.138, 0.142, -0.024)]
    n = 7 if q else 4
    verts, faces = [], []
    for z, rx, ry, cy in hair:
        for i in range(n):
            a = math.radians(-18 + 216 * i / (n - 1))
            z2 = z + (0.045 if z < 1.75 and i in (0, n - 1) else 0)
            verts.append((math.cos(a) * rx, cy + math.sin(a) * ry, z2))
    inner = len(verts)
    for z, rx, ry, cy in hair:
        for i in range(n):
            a = math.radians(-18 + 216 * i / (n - 1))
            verts.append((math.cos(a) * rx * 0.86, cy + math.sin(a) * ry * 0.86, z + (0.045 if z < 1.75 and i in (0, n - 1) else 0)))
    for r in range(2):
        for i in range(n - 1):
            q4 = (r * n + i, r * n + i + 1, (r + 1) * n + i + 1, (r + 1) * n + i)
            faces += [q4, tuple(inner + k for k in reversed(q4))] if q else [q4]
        for i in (0, n - 1) if q else ():
            faces.append((r * n + i, (r + 1) * n + i, inner + (r + 1) * n + i, inner + r * n + i))
    for r in (0, 2) if q else ():
        for i in range(n - 1):
            faces.append((r * n + i, r * n + i + 1, inner + r * n + i + 1, inner + r * n + i))
    if q:
        b.piece(verts, [HEAD_W] * len(verts), faces, ['pelo'] * len(faces))
    else:
        b.piece(verts[:inner], [HEAD_W] * inner, faces, ['pelo'] * len(faces), (0, 1, 0.01))

    eye_z = 1.800
    for s in (-1, 1):
        center = Vector((s * 0.060, front(eye_z) - 0.010, eye_z + (0.004 if s > 0 else -0.004)))
        radius = 0.056 if s > 0 else 0.051          # Uno algo mayor que el otro.
        if q:
            b.ball(center, radius, 'ojo', HEAD_W, (0, 7, 9)[q], (0, 4, 6)[q])
        else:
            b.box(center, (0.094, 0.094, 0.094), 'ojo', HEAD_W)
        out = center + Vector((0, -radius - 0.003 if q else -0.050, 0))
        if dead and q == 2:                         # Al morir, ojos en aspa.
            for turn in (-1, 1):
                b.box(out + Vector((0, 0.003, 0)), (0.076, 0.014, 0.016), 'pupila', HEAD_W, Matrix.Rotation(turn * math.pi / 4, 3, 'Y'))
        else:
            # Pupilas pequeñas y un poco desparejadas: mirada de susto.
            direction = Vector((s * 0.16 - 0.04, -1, -0.02 - 0.10 * (s < 0))).normalized()
            spot = center + direction * (radius * (0.965 if q else 0.95))
            if q:
                m = Vector((0, -1, 0)).rotation_difference(direction).to_matrix()
                b.ball(spot, 0.019, 'pupila', HEAD_W, 7 if q == 2 else 5, 4, (1, 0.55, 1), m)
            else:
                b.box(out, (0.034, 0.012, 0.034), 'pupila', HEAD_W)
        if q:
            # Cejas de preocupación, flotando sobre los ojos.
            b.box((s * 0.066, front(1.870) - 0.034, 1.872), (0.082, 0.024, 0.021), 'pelo', HEAD_W, Matrix.Rotation(s * 0.38, 3, 'Y'))
            b.box((s * 0.160, -0.030, 1.765), (0.030, 0.046, 0.072), 'nariz', HEAD_W)
        # Bigote en dos alas caídas.
        wing = Matrix.Rotation((0.42 if s > 0 else math.pi - 0.42), 3, 'Y')
        b.box((s * 0.046, front(1.690) - 0.018, 1.681), (0.100, 0.034, 0.044), 'pelo', HEAD_W, wing, 0.45)
    # Nariz de patata.
    if q:
        b.ball((0, front(1.735) - 0.034, 1.733), 0.036, 'nariz', HEAD_W, 7 if q == 2 else 5, 5 if q == 2 else 4, (0.95, 1.35, 1.0))
        b.ball((0.004, front(1.628) - 0.001, 1.626), 0.030, 'boca', HEAD_W, 7, 4, (1.0, 0.35, 0.80))
    else:
        b.box((0, front(1.735) - 0.028, 1.735), (0.056, 0.070, 0.056), 'nariz', HEAD_W)
    if dead and q == 2:        # Sin sombrero se descubre su único pelo.
        for k, (x, z, turn) in enumerate(((0.0, 2.005, -0.3), (0.014, 2.040, 0.9))):
            b.box((x, -0.024, z), (0.012, 0.012, 0.050), 'pelo', HEAD_W, Matrix.Rotation(turn, 3, 'Y'))


def hat(b, q):
    """Bombín, un poco pequeño y ladeado."""
    sides = (6, 10, 12)[q]
    tilt = Matrix.Rotation(0.09, 3, 'Y') @ Matrix.Rotation(-0.07, 3, 'X')
    base = Vector((0, -0.028, 1.888))
    def ring(z, r, ry=None):
        return (base + tilt @ Vector((0, 0, z)), tilt @ Vector((r, 0, 0)), tilt @ Vector((0, ry or r * 1.06, 0)), HEAD_W)
    if q:
        b.tube([ring(-0.004, 0.132), ring(0.010, 0.198), ring(0.030, 0.206), ring(0.020, 0.184), ring(0.012, 0.130)], 'bombin', sides, (True, True))
        b.tube([ring(0.008, 0.146), ring(0.046, 0.145)], 'cinta', sides)
        b.tube([ring(0.044, 0.138), ring(0.096, 0.134), ring(0.142, 0.106), ring(0.166, 0.050)], 'bombin', sides)
    else:
        b.tube([ring(0.0, 0.200), ring(0.026, 0.200)], 'bombin', sides)
        b.tube([ring(0.024, 0.140), ring(0.110, 0.130), ring(0.164, 0.062)], 'bombin', sides)


def activate(objs, active):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = active


def load(name):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.render.fps = 30
    bpy.ops.import_scene.fbx(filepath=SOURCE + name + '.fbx', use_anim=True)
    rig = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
    rig.name = 'Armature'
    for o in [o for o in bpy.data.objects if o.type == 'MESH']:
        bpy.data.objects.remove(o)
    first, last = (int(round(v)) for v in rig.animation_data.action.frame_range)
    bpy.context.scene.frame_start, bpy.context.scene.frame_end = first, last
    bpy.context.scene.frame_set(first)
    return rig


def export(name, objs, rig):
    activate([rig] + objs, rig)
    bpy.ops.export_scene.fbx(filepath=OUT + name + '.fbx', use_selection=True, object_types={'ARMATURE', 'MESH'},
                             add_leaf_bones=False, bake_anim=True, bake_anim_use_all_actions=False, bake_anim_use_nla_strips=False,
                             bake_anim_simplify_factor=0.0, mesh_smooth_type='FACE', use_armature_deform_only=False,
                             apply_scale_options='FBX_SCALE_ALL', path_mode='STRIP', use_mesh_modifiers=False)


def preview(rig, objs):
    scene = bpy.context.scene
    material = bpy.data.materials.new('Paleta')
    material.use_nodes = True
    nodes, links = material.node_tree.nodes, material.node_tree.links
    shader = next(n for n in nodes if n.type == 'BSDF_PRINCIPLED')
    shader.inputs['Roughness'].default_value = 0.9
    texture = nodes.new('ShaderNodeTexImage')
    texture.image = bpy.data.images.load(OUT + 'PeatonToon_Color.png')
    texture.interpolation = 'Closest'
    links.new(texture.outputs['Color'], shader.inputs['Base Color'])
    for o in objs.values():
        o.data.materials.append(material)
    world = bpy.data.worlds.new('Cielo')
    world.use_nodes = True
    world.node_tree.nodes['Background'].inputs[0].default_value = (0.42, 0.60, 0.85, 1)
    world.node_tree.nodes['Background'].inputs[1].default_value = 0.75
    scene.world = world
    sun = bpy.data.objects.new('Sol', bpy.data.lights.new('Sol', 'SUN'))
    sun.data.energy, sun.data.color, sun.rotation_euler = 3.2, (1, 0.93, 0.80), (0.75, 0.0, -0.65)
    scene.collection.objects.link(sun)
    floor = bpy.data.meshes.new('Suelo')
    floor.from_pydata([(-30, -30, -0.01), (30, -30, -0.01), (30, 30, -0.01), (-30, 30, -0.01)], [], [(0, 1, 2, 3)])
    ground = bpy.data.objects.new('Suelo', floor)
    sand = bpy.data.materials.new('Arena')
    sand.use_nodes = True
    sand.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (0.55, 0.47, 0.36, 1)
    floor.materials.append(sand)
    scene.collection.objects.link(ground)
    camera = bpy.data.objects.new('Camara', bpy.data.cameras.new('Camara'))
    scene.collection.objects.link(camera)
    scene.camera = camera
    engines = [e.identifier for e in scene.render.bl_rna.properties['engine'].enum_items]
    scene.render.engine = next((e for e in ('BLENDER_EEVEE', 'BLENDER_EEVEE_NEXT') if e in engines), 'CYCLES')
    scene.view_settings.view_transform = 'Standard'
    scene.render.resolution_x, scene.render.resolution_y = 640, 800

    def shot(name, visible, target, position, lens, frame=1):
        scene.frame_set(frame)
        for key, o in objs.items():
            o.hide_render = key not in visible
        camera.data.lens = lens
        camera.location = position
        camera.rotation_euler = (Vector(target) - Vector(position)).to_track_quat('-Z', 'Y').to_euler()
        scene.render.filepath = PREVIEW + name + '.png'
        bpy.ops.render.render(write_still=True)

    root = rig.pose.bones['mixamorig:Hips']
    for name, frame, visible, offset, lens, height in (
            ('1_frente', 8, ['Cerca'], (0.5, -4.2, 1.5), 60, 1.0), ('2_lado', 14, ['Cerca'], (4.0, -1.6, 1.5), 60, 1.0),
            ('3_cara', 8, ['Cerca'], (0.40, -1.7, 1.75), 60, 1.72), ('4_muerto', 8, ['Muerto'], (0.40, -1.9, 1.85), 60, 1.75),
            ('5_medio', 8, ['Medio'], (0.5, -4.2, 1.5), 60, 1.0), ('6_lejos', 8, ['Lejos'], (0.5, -4.2, 1.5), 60, 1.0),
            ('7_espalda', 20, ['Cerca'], (-2.0, 3.8, 1.5), 60, 1.0)):
        scene.frame_set(frame)
        hips = rig.matrix_world @ root.head
        shot(name, visible, (hips.x, hips.y, height), (hips.x + offset[0], hips.y + offset[1], offset[2]), lens, frame)


def main():
    palette = OUT + 'PeatonToon_Color.png'
    for clip in ('Peaton_Death1', 'Peaton_Death2', 'Peaton_Death3'):
        rig = load(clip)
        export(clip.replace('Peaton', 'PeatonToon'), [], rig)
    rig = load('Peaton')
    palette_image(palette)
    objects = {}
    for name, q in (('Cerca', 2), ('Medio', 1), ('Lejos', 0)):
        builder = Builder()
        body(builder, q)
        hat(builder, q)
        objects[name] = builder.mesh(name, rig, smooth=q == 0)
    builder = Builder()
    body(builder, 2, dead=True)
    objects['Muerto'] = builder.mesh('Muerto', rig)
    builder = Builder()
    hat(builder, 2)
    objects['Sombrero'] = builder.mesh('Sombrero', rig)
    export('PeatonToon', list(objects.values()), rig)
    if PREVIEW:
        os.makedirs(PREVIEW, exist_ok=True)
        preview(rig, objects)


if __name__ == '__main__':     # PeatonVario/peaton_vario.py lo importa para aprovechar sus piezas.
    main()
