"""El ropero de los peatones: caras, pelo, barbas, sombreros y ropa por piezas sueltas, para que el juego monte gente distinta.

Uso:  blender -b --factory-startup --python peaton_vario.py -- C:/GranVia [CARPETA_DE_IMÁGENES]
Parte del peatón del bombín (../PeatonToon/peaton_toon.py: mismo esqueleto, mismas animaciones, mismas proporciones) y
escribe Art/Characters/PeatonVario. Después, en Unity: Tools > Gran Vía > Preparar los peatones variados.

Cada pieza es una malla por nivel de detalle: «Cerca_Sombrero_Gorra», «Medio_Sombrero_Gorra», «Lejos_Sombrero_Gorra».
 - El segundo nombre es el hueco (solo una pieza por hueco) y el tercero, la pieza. Las de «Cuerpo» van siempre.
 - Una pieza nueva se añade a PIEZAS y se vuelve a preparar; qué se combina con qué está en CrowdLookRecipes.cs.
 - Cada cara apunta a una ZONA de color, no a un color: el color lo pone el juego por persona (CrowdLookPalette.cs).
"""
import bpy, math, os, sys
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'PeatonToon'))
import peaton_toon as base
from peaton_toon import Builder, HEAD, HEAD_W, JACKET, hem, mix, profile

NOMBRE = 'PeatonVario'
base.OUT = OUT = base.PROJECT + 'Assets/_Project/Art/Characters/' + NOMBRE + '/'
os.makedirs(OUT, exist_ok=True)

# Zonas de color, en columnas del atlas. El orden es el de CrowdLookZone (C#): las nuevas, al final.
ZONAS = {
    'piel': (236, 180, 134), 'nariz': (226, 138, 112), 'pelo': (92, 56, 36), 'ojo': (252, 250, 242), 'pupila': (26, 22, 26),
    'boca': (112, 34, 42), 'sombrero': (56, 47, 56), 'cinta': (158, 42, 48), 'torso': (62, 99, 160), 'torso2': (86, 126, 188),
    'camisa': (244, 238, 222), 'acento': (214, 52, 46), 'piernas': (46, 72, 122), 'media': (236, 180, 134), 'zapato': (104, 60, 38),
    'suela': (54, 38, 30), 'boton': (34, 50, 84), 'gafa': (34, 30, 36), 'bolso': (150, 96, 58), 'bufanda': (201, 128, 95),
    'bolso2': (94, 58, 38), 'hebilla': (232, 206, 148),
    # Solo las usan los cameos (../Cameos).
    'raya': (116, 179, 220), 'numero': (31, 40, 64), 'diente': (252, 250, 242), 'oro': (217, 166, 62), 'guante': (252, 250, 242),
    'baston': (138, 90, 52), 'banda': (246, 243, 236), 'flor': (200, 69, 58),
}
CLAVES = list(ZONAS)
COLUMNAS = 32
X, Y, Z = Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1))
# Las piezas prestadas del peatón del bombín usan sus nombres de color.
ALIAS = {'traje': 'torso', 'solapa': 'torso2', 'corbata': 'acento', 'pantalon': 'piernas', 'bombin': 'sombrero'}
base.swatch = lambda key: ((CLAVES.index(ALIAS.get(key, key)) + 0.5) / COLUMNAS, 0.5)


def atlas(path):
    """Los colores de fábrica (el señor de azul): los usa la vista previa y quien dibuje el modelo sin el ropero del juego."""
    cell = 16
    image = bpy.data.images.new(NOMBRE + '_Color', COLUMNAS * cell, cell)
    row = []
    for k in range(COLUMNAS):
        color = ZONAS[CLAVES[k]] if k < len(CLAVES) else (255, 0, 255)
        row += [color[0] / 255, color[1] / 255, color[2] / 255, 1.0] * cell
    image.pixels = row * cell
    image.filepath_raw, image.file_format = path, 'PNG'
    image.save()


# ------------------------------------------------------------------ Herramientas

SIDES, LIMB = (6, 10, 10), (4, 5, 7)     # Por nivel: 0 = lejos, 1 = medio, 2 = cerca.


def head_rows(q):
    return HEAD if q else [HEAD[i] for i in (0, 2, 4, 6)]


def face_y(q, z):
    """Dónde está la cara (Y) a esa altura."""
    _, _, ry, cy = profile(head_rows(q), z)
    return cy - ry * math.cos(math.pi / SIDES[q])


def rot(angle, axis):
    return Matrix.Rotation(angle, 3, axis)


def shell(b, q, rows, start, end, color, lift=0.0, depth=0.86, n=7, edge=None, weights=None):
    """Lámina curva alrededor de la cabeza (pelo, barba). rows: (z, rx, ry, cy). Ángulos en grados: 90 = nuca, 270 = cara.
    lift: cuánto suben las puntas de abajo. edge(i, ángulo): (cuánto sube, cuánto se abre) cada punta del borde de abajo.
    weights: los huesos de cada fila (si no, la cabeza)."""
    n = n if q else max(3, n // 2 + 1)
    angles = [math.radians(start + (end - start) * i / (n - 1)) for i in range(n)]

    def sheet(k):
        points = []
        for r, (z, rx, ry, cy) in enumerate(rows):
            for i, a in enumerate(angles):
                up, out = edge(i, a) if edge and r == 0 else (0.0, 1.0)
                up += lift if r == 0 and i in (0, n - 1) else 0.0
                points.append((math.cos(a) * rx * k * out, cy + math.sin(a) * ry * k * out, z + up))
        return points
    bones = [w for w in weights or [HEAD_W] * len(rows) for _ in range(n)]
    outer = sheet(1.0)
    count, faces = len(outer), []
    for r in range(len(rows) - 1):
        faces += [(r * n + i, r * n + i + 1, (r + 1) * n + i + 1, (r + 1) * n + i) for i in range(n - 1)]
    if not q:
        middle = math.radians((start + end) / 2)
        b.piece(outer, bones, faces, [color] * len(faces), (math.cos(middle), math.sin(middle), 0.01))
        return
    faces += [tuple(count + k for k in reversed(f)) for f in faces]
    for r in range(len(rows) - 1):
        faces += [(r * n + i, (r + 1) * n + i, count + (r + 1) * n + i, count + r * n + i) for i in (0, n - 1)]
    for r in (0, len(rows) - 1):
        faces += [(r * n + i, r * n + i + 1, count + r * n + i + 1, count + r * n + i) for i in range(n - 1)]
    b.piece(outer + sheet(depth), bones * 2, faces, [color] * len(faces))


def locks(q, up=0.016, out=1.03, base=None):
    """Borde de abajo del pelo: de cerca, en mechones (una punta sí y otra no). base(ángulo): cuánto sube además."""
    def edge(i, a):
        rise = base(a) if base else 0.0
        if q != 2:
            return rise, 1.0
        return (rise + up, 1.0) if i % 2 else (rise, out)
    return edge


def cap(b, q, rows, color='pelo', tilt=0.03):
    """Casquete cerrado sobre la cabeza; tilt sube el borde de delante (la línea del pelo)."""
    b.tube([((0, cy, z), X * rx, Y * ry - Z * (tilt if i == 0 else 0), HEAD_W) for i, (z, rx, ry, cy) in enumerate(rows)],
           color, SIDES[q], jitter=0.02 if q == 2 else 0, half=False)


def skirt_w(hips):
    """Faldas y faldones: cada lado sigue a su pierna y el centro, a las dos."""
    def weights(angle):
        left = 0.5 + 0.5 * math.cos(angle)
        return {'Hips': hips, 'LeftUpLeg': (1 - hips) * left, 'RightUpLeg': (1 - hips) * (1 - left)}
    return weights


def chest_w(z):
    return {'Spine2': 1.0} if z > 1.33 else {'Spine1': 1.0} if z > 1.18 else {'Hips': 0.4, 'Spine': 0.6} if z > 1.05 else {'Hips': 1.0}


def trunk(b, q, rows, color):
    b.tube([((0, cy, z), X * rx, Y * ry, w or hem) for z, rx, ry, cy, w in rows], color, SIDES[q], jitter=0.018 if q == 2 else 0, half=False)


def band(b, q, rows, color, weights=None, caps=False):
    """Aro alrededor del cuerpo (cinturón, franja, ribete). rows: (z, rx, ry, cy)."""
    b.tube([((0, cy, z), X * rx, Y * ry, weights or chest_w(z)) for z, rx, ry, cy in rows], color, SIDES[q], (caps, caps), half=False)


def grow(rows, dx, dy):
    return [(z, rx + dx, ry + dy, cy, w) for z, rx, ry, cy, w in rows]


def dense(rows, step):
    """Más anillos (uno cada step metros) para los estampados: los pesos se mezclan como la tela."""
    out = [rows[0]]
    for a, c in zip(rows, rows[1:]):
        n = max(1, round((c[0] - a[0]) / step))
        for k in range(1, n + 1):
            t = k / n
            w = {key: a[4].get(key, 0) * (1 - t) + c[4].get(key, 0) * t for key in {**a[4], **c[4]}}
            out.append(tuple(a[i] + (c[i] - a[i]) * t for i in range(4)) + (w,))
    return out


def plaid(ring, side):
    """Cuadros escoceses: fondo, franjas cruzadas del segundo tono y, donde se cruzan, el oscuro."""
    across, down = ring % 2, side % 2
    return 'boton' if across and down else 'torso2' if across or down else 'torso'


def belt(b, q, z, rx, ry, cy, strap='bolso2', metal='hebilla', weights=None):
    """Cinturón: una tira alrededor y, delante, la hebilla (de cerca, un marco con la punta del cinturón)."""
    w = weights or {'Hips': 0.8, 'Spine': 0.2}
    band(b, q, [(z - 0.021, rx, ry, cy), (z + 0.021, rx, ry, cy)], strap, w)
    front = cy - ry * math.cos(math.pi / SIDES[q]) - 0.004
    if q == 2:
        for dx, dz, sx, sz in ((-0.021, 0, 0.008, 0.044), (0.021, 0, 0.008, 0.044), (0, 0.019, 0.050, 0.007), (0, -0.019, 0.050, 0.007)):
            b.box((dx, front, z + dz), (sx, 0.010, sz), metal, w)
        b.box((0.004, front - 0.002, z), (0.006, 0.010, 0.032), metal, w)
    elif q == 1:
        b.box((0, front, z), (0.048, 0.010, 0.044), metal, w)


def lite(q, rows):
    """En la versión lejana sobra la mitad de los anillos (siempre quedan el primero y el último)."""
    return rows if q else [r for i, r in enumerate(rows) if i % 2 == 0 or i == len(rows) - 1]


def chest(rows, q, x, z, gap):
    """Punto justo delante del pecho, siguiendo la prenda."""
    _, rx, ry, cy = profile(rows, z)
    edge = rx * math.sin(math.pi / SIDES[q])
    return Vector((x, cy - ry * math.cos(math.pi / SIDES[q]) - gap + max(abs(x) - edge, 0) * 0.55, z))


def strip(b, q, rows, left, right, color, gap, levels):
    """Tira vertical pegada al pecho (camisa, corbata, tirantes, cremallera)."""
    points, weights = [], []
    gap += 0.0 if q else 0.012
    for z in levels:
        points += [chest(rows, q, left(z), z, gap), chest(rows, q, right(z), z, gap)]
        weights += [chest_w(z)] * 2
    b.plate(points, [(2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2) for i in range(len(levels) - 1)], color, weights)


def back(rows, q, x, z, gap):
    """Punto justo detrás de la espalda, siguiendo la prenda (lo mismo que chest() por detrás)."""
    _, rx, ry, cy = profile(rows, z)
    edge = rx * math.sin(math.pi / SIDES[q])
    return Vector((x, cy + ry * math.cos(math.pi / SIDES[q]) + gap - max(abs(x) - edge, 0) * 0.55, z))


def back_strip(b, q, rows, half, color, gap, levels, weights=None):
    """Tira vertical pegada a la espalda (costuras, aberturas)."""
    points, bones = [], []
    for z in levels:
        points += [back(rows, q, -half, z, gap), back(rows, q, half, z, gap)]
        bones += [weights or chest_w(z)] * 2
    b.plate(points, [(2 * i + 1, 2 * i, 2 * i + 2, 2 * i + 3) for i in range(len(levels) - 1)], color, bones, (0, 1, 0))


def pocket(b, q, rows, x, z, width, color, flap=0.024, weights=None):
    """Solapa de bolsillo: un listón de tela por delante, algo levantado."""
    b.box(chest(rows, q, x, z, 0.006), (width, 0.014, flap), color, weights or chest_w(z))


BOTH = ((1, 'Left'), (-1, 'Right'))


def long_sleeves(b, q, color, cuff=None, fat=1.0):
    for s, side in BOTH:
        shoulder, arm, fore, hand = side + 'Shoulder', side + 'Arm', side + 'ForeArm', side + 'Hand'
        rings = [(0.150, 0.070, 1.440, {shoulder: 0.5, 'Spine2': 0.5}), (0.215, 0.076, 1.446, mix(shoulder, arm, 0.7)), (0.330, 0.064, 1.449, {arm: 1.0}),
                 (0.425, 0.057, 1.449, mix(arm, fore, 0.25)), (0.480, 0.056, 1.449, mix(arm, fore, 0.75)), (0.690, 0.064, 1.449, {fore: 1.0})]
        if q == 0:
            rings = [rings[0], rings[2], (0.453, 0.057, 1.449, mix(arm, fore, 0.5)), rings[5]]
        b.tube([((s * x, -0.018, z), Y * r * fat, Z * r * fat, w) for x, r, z, w in rings], color, LIMB[q])
        if q and cuff:
            b.tube([((s * x, -0.018, 1.449), Y * 0.052 * fat, Z * 0.052 * fat, {fore: 0.5, hand: 0.5}) for x in (0.680, 0.716)], cuff, LIMB[q])


def short_sleeves(b, q, color, end=0.40):
    """Manga corta (o remangada) y el brazo al aire."""
    for s, side in BOTH:
        shoulder, arm, fore = side + 'Shoulder', side + 'Arm', side + 'ForeArm'
        sleeve = [(0.150, 0.070, 1.440, {shoulder: 0.5, 'Spine2': 0.5}), (0.215, 0.078, 1.446, mix(shoulder, arm, 0.7)),
                  (end, 0.070, 1.449, {arm: 1.0} if end < 0.42 else mix(arm, fore, 0.5))]
        b.tube([((s * x, -0.018, z), Y * r, Z * r, w) for x, r, z, w in (sleeve if q else (sleeve[0], sleeve[2]))], color, LIMB[q])
        bare = [(0.453, 0.046, mix(arm, fore, 0.5)), (0.715, 0.040, {fore: 1.0})]
        if end < 0.42:
            bare.insert(0, (end - 0.03, 0.048, {arm: 1.0}))
        b.tube([((s * x, -0.018, 1.449), Y * r, Z * r, w) for x, r, w in bare], 'piel', LIMB[q])


# ------------------------------------------------------------------ Cuerpo (siempre)

def cuerpo(b, q):
    """Cabeza, orejas y manos."""
    b.tube([((0, cy, z), X * rx, Y * ry, HEAD_W) for z, rx, ry, cy in head_rows(q)], 'piel', SIDES[q], jitter=0.012 if q == 2 else 0, half=False)
    for s, side in BOTH:
        hand, finger = side + 'Hand', side + 'HandMiddle1'
        mitten = [(0.700, 0.034, 0.030, {hand: 1.0}), (0.770, 0.060, 0.040, {hand: 1.0}), (0.850, 0.062, 0.040, mix(hand, finger, 0.5)), (0.915, 0.036, 0.026, {finger: 1.0})]
        if q != 1:      # De cerca la palma acaba en tres dedos; de lejos sobra un anillo.
            mitten = mitten[:3] if q else [mitten[0], mitten[1], mitten[3]]
        b.tube([((s * x, -0.018, 1.445), Y * w, Z * t, bones) for x, w, t, bones in mitten], 'piel', (4, 6, 6)[q])
        if q == 2:
            for y, reach in ((-0.036, 0.072), (0.0, 0.082), (0.036, 0.070)):
                b.box((s * (0.838 + reach / 2), -0.018 + y, 1.443), (reach, 0.033, 0.050), 'piel', {finger: 1.0}, rot(0 if s > 0 else math.pi, 'Z'), 0.72)
            thumb = [Vector((s * x, y, z)) for x, y, z in ((0.758, -0.058, 1.443), (0.798, -0.106, 1.441), (0.828, -0.130, 1.436))]
            along = (thumb[2] - thumb[0]).normalized()
            b.tube([(p, along.cross(Z) * r, Z * r, {hand: 1.0}) for p, r in zip(thumb, (0.022, 0.024, 0.013))], 'piel', 5)
            b.ball((s * 0.158, -0.028, 1.765), 0.036, 'nariz', HEAD_W, 6, 4, (0.42, 0.80, 1.08), rot(s * 0.35, 'Z'))
        elif q:
            b.box((s * 0.160, -0.030, 1.765), (0.030, 0.046, 0.072), 'nariz', HEAD_W)
            turn = rot(-0.9, 'Z') if s > 0 else rot(math.pi + 0.9, 'Z')
            b.box((s * 0.795, -0.094, 1.440), (0.084, 0.036, 0.040), 'piel', {hand: 1.0}, turn, 0.7)


# ------------------------------------------------------------------ Cara

EYE_Z = 1.800


def eye_center(q, s):
    return Vector((s * 0.060, face_y(q, EYE_Z) - 0.010, EYE_Z + s * 0.004))


def eyes(b, q, left, right, look, spot=0.019):
    for s, radius in ((1, left), (-1, right)):
        center = eye_center(q, s)
        if not q:
            b.box(center, (radius * 1.7,) * 3, 'ojo', HEAD_W)
            b.box(center + Vector((0, -radius * 0.89, 0)), (0.034, 0.012, 0.034), 'pupila', HEAD_W)
            continue
        b.ball(center, radius, 'ojo', HEAD_W, (0, 7, 9)[q], (0, 4, 6)[q])
        direction = Vector((s * 0.12 + look[0], -1, look[1])).normalized()
        turn = Vector((0, -1, 0)).rotation_difference(direction).to_matrix()
        b.ball(center + direction * radius * 0.965, spot, 'pupila', HEAD_W, 7 if q == 2 else 5, 4, (1, 0.55, 1), turn)


def ojos_susto(b, q):
    eyes(b, q, 0.056, 0.051, (-0.04, -0.07))


def ojos_tranquilos(b, q):
    """Ojos más pequeños con el párpado a media asta."""
    eyes(b, q, 0.047, 0.047, (0.0, -0.10), 0.021)
    for s in (1, -1) if q else ():
        b.tube([(eye_center(q, s) + Z * z, X * r, Y * r, HEAD_W) for z, r in ((0.010, 0.053), (0.030, 0.045), (0.050, 0.020))], 'nariz', 8 if q == 2 else 6)


def ojos_pestanas(b, q):
    eyes(b, q, 0.050, 0.050, (0.03, 0.02), 0.024)
    for s in (1, -1) if q else ():
        b.box(eye_center(q, s) + Vector((s * 0.010, -0.032, 0.040)), (0.092, 0.040, 0.016), 'pupila', HEAD_W, rot(-s * 0.22, 'Y'))


def ojos_muertos(b, q):
    """Solo los lleva el cuerpo caído: ojos en aspa."""
    for s in (1, -1) if q == 2 else ():
        center = eye_center(q, s)
        b.ball(center, 0.053, 'ojo', HEAD_W, 9, 6)
        for turn in (-1, 1):
            b.box(center + Vector((0, -0.053, 0)), (0.076, 0.014, 0.016), 'pupila', HEAD_W, rot(turn * math.pi / 4, 'Y'))


def brows(turn, z=1.872, thick=0.021):
    def build(b, q):
        for s in (1, -1) if q else ():
            if q == 2:      # De cerca, arqueada: gruesa por dentro y afilada hacia la sien.
                m = rot(s * turn, 'Y')
                center = Vector((s * 0.066, face_y(q, 1.870) - 0.034, z))
                arc = ((-0.041, -0.003, 0.46), (0.008, 0.004, 0.56), (0.043, -0.004, 0.22))
                b.tube([(center + m @ Vector((s * x, 0.10 * max(x, 0), up)), Y * 0.016, m @ Z * thick * k * 1.25, HEAD_W) for x, up, k in arc], 'pelo', 4)
                continue
            b.box((s * 0.066, face_y(q, 1.870) - 0.034, z), (0.082, 0.024, thick), 'pelo', HEAD_W, rot(s * turn, 'Y'))
    return build


def nariz_patata(b, q):
    y = face_y(q, 1.735)
    if q:
        b.ball((0, y - 0.034, 1.733), 0.036, 'nariz', HEAD_W, 7 if q == 2 else 5, 5 if q == 2 else 4, (0.95, 1.35, 1.0))
    else:
        b.box((0, y - 0.028, 1.735), (0.056, 0.070, 0.056), 'nariz', HEAD_W)


def nariz_larga(b, q):
    y = face_y(q, 1.735)
    b.tube([((0, y + dy, z), X * rx, Z * rz, HEAD_W) for dy, z, rx, rz in ((0.020, 1.765, 0.020, 0.024), (-0.055, 1.738, 0.027, 0.030), (-0.100, 1.715, 0.016, 0.018))],
           'nariz', 5 if q else 4)


def nariz_chata(b, q):
    y = face_y(q, 1.735)
    if q:
        b.ball((0, y - 0.016, 1.728), 0.034, 'nariz', HEAD_W, 7 if q == 2 else 5, 4, (1.45, 0.85, 0.75))
    else:
        b.box((0, y - 0.014, 1.728), (0.084, 0.044, 0.042), 'nariz', HEAD_W)


def boca_susto(b, q):
    if q:
        b.ball((0.004, face_y(q, 1.628) - 0.001, 1.626), 0.030, 'boca', HEAD_W, 7, 4, (1.0, 0.35, 0.80))


def boca_sonrisa(b, q):
    """Media luna con dientes."""
    if not q:
        return
    y = face_y(q, 1.635) - 0.010
    b.plate([(-0.052, y + 0.004, 1.648), (0.052, y + 0.004, 1.648), (0.030, y, 1.616), (0.0, y, 1.606), (-0.030, y, 1.616)], [(0, 1, 2, 3, 4)], 'boca', [HEAD_W] * 5)
    b.plate([(-0.040, y - 0.004, 1.647), (0.040, y - 0.004, 1.647), (0.032, y - 0.006, 1.634), (-0.032, y - 0.006, 1.634)], [(0, 1, 2, 3)], 'ojo', [HEAD_W] * 4)


def boca_seria(b, q):
    if q:
        b.box((0.006, face_y(q, 1.630) - 0.002, 1.630), (0.070, 0.018, 0.014), 'boca', HEAD_W, rot(0.08, 'Y'))


def boca_morro(b, q):
    """Morritos: los labios fruncidos y adelantados, como quien va a soltar «tremendo»."""
    if not q:
        return
    y = face_y(q, 1.630)
    b.ball((0.0, y - 0.012, 1.630), 0.030, 'boca', HEAD_W, 7 if q == 2 else 5, 4, (1.0, 0.75, 0.62))
    b.ball((0.0, y - 0.030, 1.630), 0.012, 'pupila', HEAD_W, 5, 3, (1.0, 0.5, 0.8))


def barba_bigote(b, q):
    for s in (1, -1):
        b.box((s * 0.046, face_y(q, 1.690) - 0.018, 1.681), (0.100, 0.034, 0.044), 'pelo', HEAD_W, rot(0.42 if s > 0 else math.pi - 0.42, 'Y'), 0.45)


def barba_manillar(b, q):
    """Bigote con las puntas hacia arriba."""
    y = face_y(q, 1.690) - 0.018
    for s in (1, -1):
        b.box((s * 0.040, y, 1.680), (0.086, 0.034, 0.034), 'pelo', HEAD_W, rot(0.10 if s > 0 else math.pi - 0.10, 'Y'), 0.7)
        if q:
            b.box((s * 0.094, y + 0.008, 1.696), (0.056, 0.022, 0.022), 'pelo', HEAD_W, rot(-0.9 if s > 0 else math.pi + 0.9, 'Y'), 0.4)


def barba_perilla(b, q):
    y = face_y(q, 1.590)
    b.tube([((0, y + dy, z), X * rx, Y * ry, HEAD_W) for dy, z, rx, ry in ((-0.004, 1.606, 0.036, 0.028), (-0.014, 1.576, 0.034, 0.028), (-0.024, 1.540, 0.010, 0.009))],
           'pelo', 6 if q else 4)


def barba_poblada(b, q):
    rows = [(1.528, 0.086, 0.082, -0.066), (1.565, 0.132, 0.126, -0.052), (1.612, 0.150, 0.142, -0.046), (1.690, 0.166, 0.150, -0.042)]
    # Por debajo de la boca, toda la mandíbula; hasta las orejas solo por los lados.
    shell(b, q, rows[:3], 172, 368, 'pelo', 0.0, 0.80, 9)
    for start, end in ((172, 222), (318, 368)):
        shell(b, q, rows[2:], start, end, 'pelo', 0.0, 0.86, 3)
    barba_bigote(b, q)


# ------------------------------------------------------------------ Pelo

CROWN = [(1.700, 0.160, 0.152, -0.036), (1.790, 0.160, 0.156, -0.030), (1.885, 0.138, 0.142, -0.024)]
TOP = [(1.872, 0.141, 0.143, -0.024), (1.945, 0.117, 0.122, -0.022), (2.002, 0.062, 0.066, -0.020)]


def coronilla_pelo(b, q):
    """Lo alto del pelo, aparte: bajo el sombrero no se dibuja, y quien se queda sin ella es calvo."""
    if q != 2:
        cap(b, q, TOP)
        return
    # De cerca monta sobre los lados (sin escalón), nace en mechones y acaba redonda.
    first = len(b.verts)
    cap(b, q, [(1.868, 0.147, 0.149, -0.024), TOP[1], (2.000, 0.066, 0.070, -0.020), (2.019, 0.026, 0.028, -0.018)])
    for i in range(SIDES[q]):
        b.verts[first + i].z += 0.011 if i % 2 else -0.009


def pelo_corto(b, q):
    """La nuca y los lados."""
    shell(b, q, CROWN, -18, 198, 'pelo', 0.045, n=9 if q == 2 else 7, edge=locks(q, 0.020))


def pelo_tupe(b, q):
    pelo_corto(b, q)
    quiff = (((0.0, -0.085, 1.930), 0.112, 0.070), ((0.010, -0.112, 1.995), 0.104, 0.074), ((0.026, -0.088, 2.052), 0.060, 0.044))
    b.tube([(c, X * rx, Y * ry, HEAD_W) for c, rx, ry in quiff], 'pelo', 7 if q else 4)


def pelo_barrido(b, q):
    """Cardado rubio: nuca y lados, el casquete hinchado y una ola que barre de una sien a la otra y cae sobre la frente."""
    pelo_corto(b, q)
    cap(b, q, [(z + 0.012, rx + 0.022, ry + 0.024, cy - 0.004) for z, rx, ry, cy in TOP], tilt=0.0)
    wave = (((0.128, -0.070, 1.900), 0.040, 0.044), ((0.080, -0.118, 1.950), 0.070, 0.062), ((0.000, -0.142, 1.968), 0.082, 0.066),
            ((-0.080, -0.146, 1.948), 0.074, 0.058), ((-0.138, -0.118, 1.900), 0.046, 0.044), ((-0.160, -0.080, 1.858), 0.018, 0.020))
    b.tube([(c, Y * ry, Z * rz, HEAD_W) for c, ry, rz in (wave if q else wave[::2] + wave[-1:])], 'pelo', 7 if q else 4)


def pelo_melena(b, q):
    """Hasta los hombros: por los lados acaba encima de ellos y por detrás cae por fuera de la ropa. Las puntas siguen a
    medias al cuello, así que al girar la cabeza no se clavan en la espalda."""
    rows = [(1.472, 0.180, 0.156, 0.000), (1.600, 0.190, 0.172, -0.018), (1.760, 0.186, 0.168, -0.030), (1.885, 0.142, 0.146, -0.024)]
    weights = [{'Head': 0.5, 'Neck': 0.2, 'Spine2': 0.3}, {'Head': 0.85, 'Neck': 0.15}, HEAD_W, HEAD_W]
    keep = (0, 1, 2, 3) if q else (0, 2, 3)
    shell(b, q, [rows[i] for i in keep], -28, 208, 'pelo', 0.012, 0.84, 13 if q == 2 else 9,
          locks(q, 0.022, base=lambda a: 0.066 * (1 - max(0.0, math.sin(a)))), [weights[i] for i in keep])


BOB = [(1.612, 0.192, 0.174, -0.024), (1.760, 0.191, 0.168, -0.030), (1.885, 0.142, 0.146, -0.024)]
BOB_W = [{'Head': 0.8, 'Neck': 0.2}, HEAD_W, HEAD_W]


def pelo_melena_corta(b, q):
    """La melena de quien lleva algo en el cuello o la espalda (bufanda, capucha, cuello vuelto, mochila): acaba encima."""
    shell(b, q, BOB, -28, 208, 'pelo', 0.012, 0.84, 11 if q == 2 else 9, locks(q, 0.022, 1.04), BOB_W)


def pelo_flequillo(b, q):
    """Media melena recta con flequillo."""
    shell(b, q, BOB, -38, 218, 'pelo', 0.0, 0.84, 11 if q == 2 else 9, locks(q, 0.010, 1.01), BOB_W)
    if q == 2:      # De cerca, el flequillo va en mechones que siguen la frente.
        shell(b, q, [(1.878, 0.152, 0.158, -0.026), (1.935, 0.124, 0.131, -0.023)], 220, 320, 'pelo', 0.0, 0.88, 8, locks(q, 0.014, 1.03))
        return
    b.box((0, face_y(q, 1.885) - 0.012, 1.892), (0.200, 0.040, 0.050), 'pelo', HEAD_W)


def pelo_coleta(b, q):
    pelo_corto(b, q)
    tail = (((0, 0.118, 1.830), 0.026, 0.6), ((0, 0.172, 1.815), 0.050, 0.6), ((0, 0.202, 1.712), 0.052, 0.0), ((0, 0.202, 1.592), 0.016, 0.0))
    b.tube([(c, X * r, Y * r * 0.9 + Z * r * slope, HEAD_W) for c, r, slope in tail], 'pelo', 6 if q else 4)
    if q:
        b.box((0, 0.142, 1.826), (0.052, 0.022, 0.056), 'acento', HEAD_W)


def pelo_mono(b, q):
    pelo_corto(b, q)
    if q:
        b.ball((0, 0.050, 2.030), 0.074, 'pelo', HEAD_W, 8 if q == 2 else 6, 5, (1, 1, 0.9))
        b.tube([((0, y, z), X * 0.056, Y * 0.056, HEAD_W) for y, z in ((0.036, 1.968), (0.042, 1.990))], 'acento', 8)
    else:
        b.box((0, 0.050, 2.030), (0.125, 0.125, 0.115), 'pelo', HEAD_W)


def pelo_afro(b, q):
    b.ball((0, 0.034, 1.905), 0.205, 'pelo', HEAD_W, (6, 9, 11)[q], (4, 6, 7)[q], (1.08, 0.94, 0.92))


def pelo_cresta(b, q):
    spikes = ((-0.095, 1.945, 0.090, 0.55), (-0.040, 1.995, 0.130, 0.22), (0.025, 1.995, 0.135, -0.18), (0.080, 1.945, 0.115, -0.65), (0.112, 1.870, 0.090, -1.1))
    for k, (y, z, h, turn) in enumerate(spikes):
        if q or k in (1, 2, 3):     # El extremo +X de la caja (el que se afila) mira hacia fuera de la cabeza.
            b.box((0, y, z), (h * 1.3, 0.080, 0.052), 'pelo', HEAD_W, rot(turn, 'X') @ rot(-math.pi / 2, 'Y'), 0.45)


# ------------------------------------------------------------------ El político (segundo personaje especial)

def pelo_raya(b, q):
    """Canoso, peinado de lado: entradas altas y el tupé barrido desde la raya (lado +X) hacia el otro lado."""
    pelo_corto(b, q)
    # Casquete bajo y echado hacia atrás: la frente queda despejada (las entradas).
    cap(b, q, [(z + 0.004, rx + 0.006, ry + 0.004, cy + 0.016) for z, rx, ry, cy in TOP], tilt=0.075)
    # El volumen barrido: nace en la raya (lado +X) y cae hacia el otro lado, un poco por encima de la sien.
    sweep = (((0.072, -0.060, 1.985), 0.016, 0.020), ((0.030, -0.098, 1.990), 0.050, 0.036), ((-0.040, -0.104, 1.972), 0.058, 0.036),
             ((-0.104, -0.082, 1.936), 0.044, 0.030), ((-0.140, -0.046, 1.892), 0.016, 0.016))
    b.tube([(c, Y * ry, Z * rz, HEAD_W) for c, ry, rz in (sweep if q else sweep[::2])], 'pelo', 7 if q else 4)


def orejas_grandes(b, q):
    """Orejas de soplillo: grandes, despegadas y con el lóbulo caído. Tapan las pequeñas del cuerpo."""
    for s in (1, -1):
        turn = rot(s * 0.55, 'Z')
        if q:
            b.ball((s * 0.172, -0.012, 1.758), 0.048, 'nariz', HEAD_W, 8 if q == 2 else 6, 5, (0.36, 0.95, 1.55), turn)
            b.ball((s * 0.166, -0.022, 1.705), 0.024, 'nariz', HEAD_W, 6, 4, (0.55, 0.9, 1.0), turn)
        else:
            b.box((s * 0.170, -0.012, 1.750), (0.034, 0.080, 0.140), 'nariz', HEAD_W, turn)


def cejas_pobladas(b, q):
    """Cejas espesas y caídas por fuera, que dan cara de preocupación grave."""
    for s in (1, -1) if q else ():
        y = face_y(q, 1.870) - 0.036
        b.box((s * 0.060, y, 1.878), (0.070, 0.030, 0.032), 'pelo', HEAD_W, rot(s * 0.10, 'Y'), 0.8)
        b.box((s * 0.108, y + 0.010, 1.862), (0.046, 0.028, 0.026), 'pelo', HEAD_W, rot(s * 0.55, 'Y'), 0.6)


def cara_papada(b, q):
    """Papada y carrillos: la mandíbula se ensancha y cuelga un poco sobre el cuello de la camisa."""
    if not q:
        return
    y = face_y(q, 1.600)
    b.ball((0.0, y + 0.020, 1.575), 0.090, 'piel', HEAD_W, 9 if q == 2 else 7, 5, (1.25, 0.95, 0.55))
    for s in (1, -1):
        b.ball((s * 0.096, face_y(q, 1.650) + 0.046, 1.636), 0.044, 'piel', HEAD_W, 7, 5, (0.75, 0.7, 0.9))


# ------------------------------------------------------------------ El líder (tercer personaje especial)

def pelo_rapado(b, q):
    """Rapado por los lados y la nuca; arriba, un bloque de pelo con volumen echado hacia atrás."""
    top = [(1.905, 0.122, 0.132, -0.030), (1.965, 0.118, 0.130, -0.028), (2.020, 0.098, 0.112, -0.024), (2.052, 0.050, 0.060, -0.020)]
    cap(b, q, top if q else [top[0], top[2], top[3]], tilt=0.0)
    if q:       # El tupé de delante, un poco levantado.
        b.box((0.0, -0.118, 1.990), (0.200, 0.060, 0.060), 'pelo', HEAD_W, rot(0.35, 'X'), 0.85)


def torso_mao(b, q):
    """Chaqueta Mao: cerrada hasta el cuello, cuello alto, botonadura al centro y cuatro bolsillos con solapa."""
    rows = lite(q, JACKET)
    trunk(b, q, rows, 'torso')
    long_sleeves(b, q, 'torso')
    neck = {'Spine2': 0.5, 'Neck': 0.5}
    band(b, q, [(1.515, 0.096, 0.090, -0.030), (1.548, 0.086, 0.082, -0.030), (1.582, 0.082, 0.078, -0.030)], 'torso', neck)
    strip(b, q, rows, lambda z: -0.006, lambda z: 0.006, 'torso2', 0.008, (1.50, 1.26, 0.99) if q else (1.50, 0.99))
    buttons(b, q, rows, (1.47, 1.36, 1.25, 1.14, 1.03), 'boton', 0.022)
    if q == 2:
        for s in (-1, 1):
            pocket(b, q, rows, s * 0.105, 1.370, 0.072, 'torso2', 0.028)
            pocket(b, q, rows, s * 0.112, 1.020, 0.086, 'torso2', 0.030)
        back_strip(b, q, rows, 0.004, 'torso2', 0.009, (1.40, 0.97), {'Hips': 0.5, 'Spine2': 0.5})


# ------------------------------------------------------------------ Sombreros

HAT_SIDES = (6, 10, 12)


def ring_maker(origin, tilt_y=0.0, tilt_x=0.0):
    tilt = rot(tilt_y, 'Y') @ rot(tilt_x, 'X')
    origin = Vector(origin)

    def at(x, y, z):
        return origin + tilt @ Vector((x, y, z))

    def ring(z, r, ry=None):
        return at(0, 0, z), tilt @ Vector((r, 0, 0)), tilt @ Vector((0, ry or r * 1.06, 0)), HEAD_W
    return ring, at


def sombrero_bombin(b, q):
    base.hat(b, q)


def sombrero_chistera(b, q):
    ring, _ = ring_maker((0, -0.028, 1.888), 0.06, -0.05)
    n = HAT_SIDES[q]
    if q:
        b.tube([ring(-0.004, 0.130), ring(0.006, 0.190), ring(0.026, 0.198), ring(0.014, 0.130)], 'sombrero', n)
        b.tube([ring(0.008, 0.143), ring(0.056, 0.142)], 'cinta', n)
        b.tube([ring(0.054, 0.134), ring(0.170, 0.132), ring(0.255, 0.148), ring(0.266, 0.138)], 'sombrero', n)
    else:
        b.tube([ring(0.0, 0.192), ring(0.024, 0.192)], 'sombrero', n)
        b.tube([ring(0.022, 0.138), ring(0.262, 0.144)], 'sombrero', n)


def sombrero_panama(b, q):
    """Ala ancha y caída por delante, copa hundida."""
    ring, _ = ring_maker((0, -0.026, 1.892), -0.07, -0.10)
    n = HAT_SIDES[q]
    if q:
        b.tube([ring(0.000, 0.132), ring(-0.006, 0.236, 0.240), ring(0.012, 0.242, 0.246), ring(0.018, 0.132)], 'sombrero', n)
        b.tube([ring(0.010, 0.145), ring(0.052, 0.140)], 'cinta', n)
        b.tube([ring(0.050, 0.134), ring(0.128, 0.112, 0.130), ring(0.142, 0.072, 0.104), ring(0.118, 0.034, 0.070)], 'sombrero', n)
    else:
        b.tube([ring(0.0, 0.236), ring(0.016, 0.236)], 'sombrero', n)
        b.tube([ring(0.014, 0.142), ring(0.132, 0.104, 0.122)], 'sombrero', n)


def sombrero_pamela(b, q):
    """La de ala enorme."""
    ring, at = ring_maker((0, -0.010, 1.895), 0.10, 0.06)
    n = (8, 12, 14)[q]
    if q:
        b.tube([ring(-0.032, 0.140), ring(-0.026, 0.316), ring(-0.012, 0.322), ring(0.022, 0.134)], 'sombrero', n)
        b.tube([ring(0.010, 0.150), ring(0.050, 0.146)], 'cinta', n)
        b.tube([ring(0.048, 0.138), ring(0.092, 0.118), ring(0.118, 0.062)], 'sombrero', n)
        b.ball(at(0.135, -0.060, 0.040), 0.036, 'cinta', HEAD_W, 6, 4)
    else:
        b.tube([ring(-0.022, 0.316), ring(0.024, 0.140), ring(0.112, 0.080)], 'sombrero', n)


def sombrero_gorra(b, q):
    """De béisbol, con visera."""
    ring, at = ring_maker((0, -0.026, 1.878), 0.0, 0.06)
    n = HAT_SIDES[q]
    crown = (ring(0.0, 0.152), ring(0.060, 0.150), ring(0.118, 0.116), ring(0.146, 0.048)) if q else (ring(0.0, 0.152), ring(0.066, 0.148), ring(0.140, 0.062))
    b.tube(crown, 'sombrero', n)
    verts = []
    for y, w, z in ((-0.120, 0.128, 0.006), (-0.225, 0.112, -0.006), (-0.282, 0.062, -0.018)):
        verts += [at(-w, y, z), at(w, y, z), at(w, y, z + 0.018), at(-w, y, z + 0.018)]
    faces = [(r * 4 + i, r * 4 + (i + 1) % 4, r * 4 + 4 + (i + 1) % 4, r * 4 + 4 + i) for r in range(2) for i in range(4)] + [(0, 1, 2, 3), (8, 9, 10, 11)]
    b.piece(verts, [HEAD_W] * 12, faces, ['cinta'] * len(faces))
    if q:
        b.ball(at(0, 0, 0.150), 0.017, 'cinta', HEAD_W, 6, 4, (1, 1, 0.7))


def sombrero_boina(b, q):
    """Txapela: ancha, caída a un lado y con su rabito."""
    ring, _ = ring_maker((0, -0.022, 1.896), 0.13, 0.03)
    n = HAT_SIDES[q]
    # Lo de arriba tiene que quedar por encima de la coronilla (1,985 m), también por el lado caído.
    disc = (ring(-0.034, 0.142), ring(0.018, 0.206), ring(0.054, 0.200), ring(0.106, 0.092)) if q else (ring(-0.034, 0.142), ring(0.034, 0.206), ring(0.106, 0.092))
    b.tube(disc, 'sombrero', n)
    if q:
        b.tube([ring(0.104, 0.010), ring(0.136, 0.008)], 'sombrero', 5)


def sombrero_gorro(b, q):
    """De lana, con vuelta y pompón."""
    ring, at = ring_maker((0, -0.026, 1.872), 0.05, -0.08)
    n = HAT_SIDES[q]
    fold = (ring(-0.004, 0.156), ring(0.010, 0.164), ring(0.046, 0.164), ring(0.060, 0.152)) if q else (ring(-0.004, 0.158), ring(0.056, 0.158))
    b.tube(fold, 'cinta', n)
    b.tube([ring(0.050, 0.148), ring(0.118, 0.124), ring(0.172, 0.052)], 'sombrero', n)
    if q:
        b.ball(at(0, 0, 0.196), 0.044, 'cinta', HEAD_W, 7 if q == 2 else 6, 5 if q == 2 else 4)
    else:
        b.box(at(0, 0, 0.196), (0.072, 0.072, 0.072), 'cinta', HEAD_W)


# ------------------------------------------------------------------ Gafas

def gafas(dark):
    def build(b, q):
        y = face_y(q, EYE_Z) - 0.078
        for s in (1, -1):
            center = Vector((s * 0.062, y, EYE_Z))
            if dark:
                b.box(center, (0.108, 0.018, 0.078), 'gafa', HEAD_W, rot(-s * 0.05, 'Y'))
            elif q:         # Montura redonda, abierta: se ven los ojos.
                ring = [(center + Y * dy, X * r, Z * r, HEAD_W) for dy, r in ((0.0, 0.050), (0.0, 0.064), (0.014, 0.064), (0.014, 0.050))]
                b.tube(ring, 'gafa', 10 if q == 2 else 8, (False, False))
            if q:           # Patilla hasta la oreja.
                b.box((s * 0.142, (y - 0.030) / 2, EYE_Z + 0.004), (0.016, abs(y + 0.030), 0.018), 'gafa', HEAD_W, rot(-s * 0.22, 'Z'))
        if q:
            b.box((0, y + 0.002, EYE_Z + 0.008), (0.030, 0.014, 0.014), 'gafa', HEAD_W)
    return build


# ------------------------------------------------------------------ Torsos

def lapel(z):
    return 0.062 * (z - 1.19) / 0.335


def suit_front(b, q, rows, tie):
    levels = (1.535, 1.50, 1.41, 1.26, 1.19) if q else (1.525, 1.41, 1.19)
    strip(b, q, rows, lambda z: -lapel(z) - 0.002, lambda z: lapel(z) + 0.002, 'camisa', 0.010, levels)
    if tie:
        half = lambda z: 0.013 + 0.016 * (1.50 - z) / 0.26
        strip(b, q, rows, lambda z: -half(z), half, 'acento', 0.017, (1.50, 1.41, 1.26) if q else (1.50, 1.41, 1.24))
        if q:
            tip = [chest(rows, q, x, z, 0.017) for x, z in ((-half(1.26), 1.26), (half(1.26), 1.26), (0, 1.215))]
            b.plate(tip, [(0, 1, 2)], 'acento', [chest_w(1.2)] * 3)
            b.box(chest(rows, q, 0, 1.512, 0.020), (0.040, 0.026, 0.034), 'acento', {'Spine2': 1.0})
    for s in (-1, 1) if q else ():
        strip(b, q, rows, lambda z: s * lapel(z), lambda z: s * (lapel(z) + 0.012 + 0.034 * (z - 1.19) / 0.335), 'torso2', 0.016, levels)


def buttons(b, q, rows, heights, color='boton', size=0.024):
    for z in heights if q == 2 else ():
        b.box(chest(rows, q, 0, z, 0.006), (size, 0.014, size), color, chest_w(z))


def collar(b, q, color='camisa'):
    for s in (-1, 1) if q == 2 else ():
        b.box((s * 0.034, -0.086, 1.552), (0.050, 0.016, 0.034), color, {'Spine2': 0.6, 'Neck': 0.4}, rot(s * 0.5, 'Y'))


def torso_traje(b, q):
    rows = lite(q, JACKET)
    trunk(b, q, rows, 'torso')
    suit_front(b, q, rows, True)
    buttons(b, q, rows, (1.10, 0.99))
    collar(b, q)
    long_sleeves(b, q, 'torso', 'camisa')
    if q == 2:      # Bolsillo de pecho con pañuelo, bolsillos con solapa y, por detrás, costura y abertura.
        pocket(b, q, rows, 0.112, 1.355, 0.066, 'torso2', 0.012)
        b.box(chest(rows, q, 0.104, 1.372, 0.004), (0.030, 0.012, 0.030), 'camisa', chest_w(1.37), rot(0.78, 'Y'))
        for s in (-1, 1):
            pocket(b, q, rows, s * 0.112, 1.010, 0.080, 'torso2')
        back_strip(b, q, rows, 0.004, 'boton', 0.009, (1.12, 0.97), {'Hips': 0.8, 'Spine': 0.2})


def torso_abrigo(b, q):
    """Hasta las rodillas, con cinturón y dos filas de botones."""
    rows = lite(q, [(0.50, 0.262, 0.236, -0.018, skirt_w(0.15)), (0.70, 0.246, 0.214, -0.016, skirt_w(0.30)), (0.90, 0.226, 0.190, -0.016, skirt_w(0.65))]
                + grow(JACKET[2:], 0.012, 0.012))
    trunk(b, q, rows, 'torso')
    suit_front(b, q, rows, False)
    if q:
        band(b, q, [(1.050, 0.222, 0.196, -0.022), (1.095, 0.220, 0.196, -0.022)], 'torso2', {'Hips': 0.4, 'Spine': 0.6})
        if q == 2:
            front = -0.022 - 0.196 * math.cos(math.pi / SIDES[q]) - 0.006
            for dx, dz, sx, sz in ((-0.020, 0, 0.008, 0.040), (0.020, 0, 0.008, 0.040), (0, 0.017, 0.048, 0.007), (0, -0.017, 0.048, 0.007)):
                b.box((dx, front, 1.0725 + dz), (sx, 0.010, sz), 'hebilla', {'Hips': 0.4, 'Spine': 0.6})
    for z in (1.16, 0.98, 0.86) if q == 2 else ():
        for s in (-1, 1):
            b.box(chest(rows, q, s * 0.045, z, 0.006), (0.026, 0.014, 0.026), 'boton', chest_w(z))
    if q == 2:      # Bolsillos con solapa y, por detrás, abertura y dos botones en el cinturón.
        for s in (-1, 1):
            pocket(b, q, rows, s * 0.128, 0.940, 0.090, 'torso2', 0.026, {'Hips': 0.8, 'Spine': 0.2})
            b.box(back(rows, q, s * 0.060, 1.072, 0.010), (0.026, 0.014, 0.026), 'boton', {'Hips': 0.4, 'Spine': 0.6})
        back_strip(b, q, rows, 0.004, 'boton', 0.009, (0.90, 0.70, 0.52), {'Hips': 0.5, 'LeftUpLeg': 0.25, 'RightUpLeg': 0.25})
    long_sleeves(b, q, 'torso', 'torso2', 1.10)


SHIRT = [(0.93, 0.190, 0.156, -0.016, {'Hips': 1.0}), (1.02, 0.192, 0.164, -0.020, {'Hips': 0.8, 'Spine': 0.2})] + grow(JACKET[2:], -0.008, -0.006)


def ring_w(rows, z):
    """Los pesos del tronco a esa altura: lo que va pegado encima se dobla igual que la tela y no se hunde al andar."""
    for (z0, *_, a), (z1, *_, c) in zip(rows, rows[1:]):
        if z0 <= z <= z1:
            t = (z - z0) / (z1 - z0)
            return {k: a.get(k, 0) * (1 - t) + c.get(k, 0) * t for k in {**a, **c}}
    return rows[0][4] if z < rows[0][0] else rows[-1][4]


def braces(b, q, rows, color, tabs, metal):
    """Tirantes de elástico: del pantalón al hombro por delante y, por la espalda, en Y hasta una pieza de cuero."""
    tree = BVHTree.FromPolygons([tuple(v) for v in b.verts], b.faces)

    def skin(x, z, side):
        """Punto de la prenda visto de frente (-1) o de espaldas (1); sin z, el alto del hombro."""
        if z is None:
            return tree.ray_cast(Vector((x, side, 2.0)), -Z)[0]
        return tree.ray_cast(Vector((x, side * 0.6, z)), Vector((0, -side, 0)))[0]

    def ribbon(path, wide, thick, paint, lift=0.0):
        """path: (x, z, lado). Apoya los dos bordes en la tela, así que gira con el cuerpo."""
        spots = [(skin(x - wide / 2, z, side), skin(x + wide / 2, z, side)) for x, z, side in path]
        middle = [(l + r) / 2 for l, r in spots]
        ends = []
        for i, (l, r) in enumerate(spots):
            along = middle[min(i + 1, len(path) - 1)] - middle[max(i - 1, 0)]
            across = (r - l) - along * ((r - l).dot(along) / along.length_squared)
            out = across.cross(along).normalized()
            if out.dot(middle[i] - Vector((middle[i].x, -0.015, 1.25))) < 0:
                out = -out
            ends.append((middle[i] + out * (thick / 2 + lift), across, out, wide, thick, ring_w(rows, middle[i].z)))
        strap(b, ends, paint)

    wide, thick = 0.036, 0.016
    top = [(1.47, -1), (None, -0.055), (None, -0.012), (None, 0.035), (1.47, 1)]
    for s in (-1, 1):
        front = [(s * x, z, -1) for x, z in ((0.084, 1.05), (0.084, 1.11), (0.085, 1.185), (0.087, 1.26), (0.089, 1.335), (0.090, 1.41))]
        over = [(s * x, z, side) for x, (z, side) in zip((0.090, 0.090, 0.089, 0.087, 0.078), top)]
        behind = [(s * 0.056, 1.39, 1), (s * 0.034, 1.31, 1), (s * 0.014, 1.265, 1)]
        path = front + over + behind
        ribbon(path if q == 2 else [path[i] for i in (0, 3, 5, 7, 9, 10, 11, 13)], wide, thick, color)
    ribbon([(0, z, 1) for z in ((1.25, 1.185, 1.11, 1.05) if q == 2 else (1.25, 1.11, 1.05))], wide + 0.004, thick, color)

    def patch(x, z, side, corners, paint, lift, thick, spin=0.0):
        """Pieza de cuero o metal plana sobre la tela."""
        normal = Vector((0, side, 0))
        hit, facing = tree.ray_cast(Vector((x, side * 0.6, z)), -normal)[:2]
        facing = facing if facing.y * side > 0 else -facing
        turn = normal.rotation_difference(facing).to_matrix() @ rot(spin, 'Y')
        points = [hit + turn @ Vector((px, side * d, pz)) + facing * lift for d in (0, thick) for px, pz in corners]
        n = len(corners)
        faces = [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)]
        b.piece(points, [ring_w(rows, z)] * (2 * n), faces, [paint] * len(faces))

    def box(w, h):
        return [(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)]

    patch(0, 1.262, 1, [(-0.022, -0.046), (0.022, -0.046), (0.046, 0.030), (0.030, 0.050), (-0.030, 0.050), (-0.046, 0.030)], tabs, thick * 0.7, 0.014)
    for x, side in ((-0.084, -1), (0.084, -1), (0, 1)):
        # La pinza, y de ella dos lengüetas de cuero abotonadas al pantalón.
        patch(x, 1.066, side, box(0.052, 0.034), metal, thick * 0.7, 0.014)
        for lean in (-1, 1) if q == 2 else ():
            patch(x + lean * 0.016, 1.022, side, box(0.020, 0.070), tabs, 0.012, 0.010, -lean * 0.32)
            patch(x + lean * 0.024, 1.000, side, box(0.014, 0.014), metal, 0.020, 0.008, math.pi / 4)
        if q == 1:
            patch(x, 1.022, side, box(0.052, 0.066), tabs, 0.012, 0.010)
    if q == 2:      # Los reguladores, a media altura del pecho.
        for s in (-1, 1):
            patch(s * 0.0885, 1.315, -1, box(0.050, 0.030), metal, thick * 0.7, 0.012)


def torso_camisa(b, q):
    """Camisa remangada y metida por dentro del pantalón, con tirantes."""
    waist = 1.035
    rows = [(0.93, 0.190, 0.156, -0.016, {'Hips': 1.0}), (waist, 0.190, 0.163, -0.021, {'Hips': 0.75, 'Spine': 0.25})] + SHIRT[2:]
    if not q:       # De lejos, la cintura es el primer anillo pintado de pantalón y los tirantes, dos tiras por delante y la Y detrás.
        rows = [rows[i] for i in (0, 1, 3, 4, 6)]
        trunk(b, q, rows, lambda ring, side: 'piernas' if ring == 0 else 'torso')
        short_sleeves(b, q, 'torso', 0.47)
        for s in (-1, 1):
            strip(b, q, rows, lambda z: s * 0.068, lambda z: s * 0.106, 'acento', 0.010, (1.45, 1.20, waist))
        points = [(x, profile(rows, z)[3] + profile(rows, z)[2] * math.cos(math.pi / SIDES[q]) + 0.016, z)
                  for x, z in ((-0.106, 1.47), (-0.062, 1.47), (0.062, 1.47), (0.106, 1.47), (0.022, 1.23), (-0.022, 1.23), (0.022, waist), (-0.022, waist))]
        b.plate(points, [(0, 1, 4, 5), (2, 3, 4, 5), (5, 4, 6, 7)], 'acento', [ring_w(rows, p[2]) for p in points], (0, 1, 0))
        return
    trunk(b, q, rows, 'torso')
    short_sleeves(b, q, 'torso', 0.47)
    # La pretina va encima de la camisa: los tirantes se apoyan en las dos.
    b.tube([((0, cy, z), X * (rx + 0.009), Y * (ry + 0.009), ring_w(rows, z)) for z, rx, ry, cy, _ in rows[:2]], 'piernas', SIDES[q], half=False)
    braces(b, q, rows, 'acento', 'bolso2', 'hebilla')
    buttons(b, q, rows, (1.44, 1.33, 1.22, 1.11), 'boton', 0.018)
    collar(b, q, 'torso2')
    if q == 2:      # Bolsillo de pecho, por fuera de los tirantes.
        b.box(chest(rows, q, 0.140, 1.305, 0.004), (0.054, 0.012, 0.072), 'torso2', chest_w(1.31))
        pocket(b, q, rows, 0.140, 1.345, 0.060, 'torso2', 0.018)


def torso_camiseta(b, q):
    """De manga corta, con una franja en el pecho."""
    rows = lite(q, [(0.88, 0.200, 0.164, -0.014, {'Hips': 0.9, 'LeftUpLeg': 0.05, 'RightUpLeg': 0.05})] + SHIRT[1:])
    trunk(b, q, rows, 'torso')
    stripe = []
    for z in (1.27, 1.36):
        _, rx, ry, cy = profile(rows, z)
        stripe.append((z, rx + 0.006, ry + 0.006, cy))
    band(b, q, stripe, 'torso2')
    short_sleeves(b, q, 'torso')
    if q:           # Otra franja más abajo y cuello de canalé.
        low = []
        for z in (1.11, 1.17):
            _, rx, ry, cy = profile(rows, z)
            low.append((z, rx + 0.006, ry + 0.006, cy))
        band(b, q, low, 'torso2')
        band(b, q, [(1.525, 0.084, 0.080, -0.014), (1.565, 0.078, 0.076, -0.016)], 'torso2', {'Spine2': 0.6, 'Neck': 0.4}, True)


def torso_jersey(b, q):
    """Jersey gordo de cuello vuelto."""
    rows = lite(q, [(0.90, 0.200, 0.168, -0.016, {'Hips': 1.0}), (0.96, 0.214, 0.182, -0.018, {'Hips': 1.0})] + grow(JACKET[2:], 0.010, 0.012))
    trunk(b, q, rows, 'torso')
    neck = {'Spine2': 0.5, 'Neck': 0.5}
    band(b, q, [(1.530, 0.098, 0.092, -0.014), (1.585, 0.092, 0.090, -0.020)], 'torso2', neck, True)
    if q:           # Elástico de abajo y dibujo de rombos.
        band(b, q, [(0.890, 0.210, 0.178, -0.016), (0.945, 0.217, 0.186, -0.017)], 'torso2', {'Hips': 1.0})
        for x in (-0.056, 0.0, 0.056):
            points = [chest(rows, q, x + dx, 1.30 + dz, 0.010) for dx, dz in ((-0.026, 0), (0, -0.042), (0.026, 0), (0, 0.042))]
            b.plate(points, [(0, 1, 2, 3)], 'acento', [chest_w(1.30)] * 4)
    long_sleeves(b, q, 'torso', 'torso2', 1.12)
    for s, side in BOTH if q == 2 else ():     # Coderas de cuero.
        b.box((s * 0.452, 0.048, 1.449), (0.080, 0.012, 0.056), 'bolso2', mix(side + 'Arm', side + 'ForeArm', 0.5))


def torso_sudadera(b, q):
    """Con capucha, cremallera y bolsillos."""
    rows = lite(q, [(0.88, 0.206, 0.172, -0.016, {'Hips': 1.0})] + grow(JACKET[1:], 0.010, 0.010))
    trunk(b, q, rows, 'torso')
    strip(b, q, rows, lambda z: -0.010, lambda z: 0.010, 'camisa', 0.010, (1.48, 1.41, 1.26, 1.11, 0.92) if q else (1.46, 1.20, 0.92))
    hood = {'Spine2': 0.8, 'Neck': 0.2}
    band(b, q, [(1.450, 0.134, 0.122, 0.030), (1.512, 0.156, 0.136, 0.042), (1.568, 0.120, 0.106, 0.026)], 'torso2', hood, True)
    for s in (-1, 1) if q else ():
        points = [chest(rows, q, s * x, z, 0.012) for x, z in ((0.024, 0.97), (0.125, 0.97), (0.100, 1.08), (0.024, 1.08))]
        b.plate(points, [(0, 1, 2, 3)], 'torso2', [{'Hips': 0.7, 'Spine': 0.3}] * 4)
        b.box(chest(rows, q, s * 0.036, 1.435, 0.014), (0.012, 0.012, 0.110), 'camisa', {'Spine2': 1.0})
    long_sleeves(b, q, 'torso', 'torso2', 1.10)
    if q:           # Elástico de abajo.
        band(b, q, [(0.875, 0.212, 0.178, -0.016), (0.925, 0.214, 0.180, -0.016)], 'torso2', {'Hips': 1.0})


def torso_cuadros(b, q):
    """Camisa de cuadros por fuera, de manga larga, con cuello y botones."""
    rows = [(0.90, 0.200, 0.166, -0.016, {'Hips': 1.0})] + SHIRT[1:]
    trunk(b, q, dense(rows, 0.062) if q == 2 else lite(q, rows), plaid if q else 'torso')
    long_sleeves(b, q, plaid if q else 'torso', 'torso')
    collar(b, q, 'torso')
    buttons(b, q, rows, (1.44, 1.32, 1.20, 1.08, 0.96), 'boton', 0.016)


def torso_marinera(b, q):
    """Jersey marinero de rayas, manga larga."""
    rows = [(0.88, 0.202, 0.168, -0.016, {'Hips': 1.0})] + SHIRT[1:]
    stripes = (lambda ring, side: 'camisa' if ring % 2 else 'torso') if q else 'torso'
    trunk(b, q, dense(rows, 0.052) if q == 2 else lite(q, rows), stripes)
    long_sleeves(b, q, stripes, 'torso')
    band(b, q, [(1.525, 0.086, 0.082, -0.014), (1.570, 0.080, 0.078, -0.016)], 'torso', {'Spine2': 0.6, 'Neck': 0.4}, True)


def torso_polo(b, q):
    """Polo metido por dentro del pantalón, con cinturón."""
    waist = 1.035
    rows = [(0.93, 0.190, 0.156, -0.016, {'Hips': 1.0}), (waist, 0.190, 0.163, -0.021, {'Hips': 0.75, 'Spine': 0.25})] + SHIRT[2:]
    if not q:
        rows = [rows[i] for i in (0, 1, 3, 4, 6)]
    trunk(b, q, rows, lambda ring, side: 'piernas' if ring == 0 else 'torso')
    short_sleeves(b, q, 'torso', 0.36)
    belt(b, q, 0.985, 0.199, 0.169, -0.019, weights={'Hips': 1.0})
    collar(b, q, 'torso2')
    if q:
        strip(b, q, rows, lambda z: -0.016, lambda z: 0.016, 'torso2', 0.008, (1.50, 1.38))
    buttons(b, q, rows, (1.47, 1.41), 'boton', 0.014)


BODICE = [(1.04, 0.168, 0.146, -0.022, {'Hips': 0.6, 'Spine': 0.4}), (1.13, 0.164, 0.146, -0.022, {'Spine': 1.0}), (1.28, 0.186, 0.158, -0.022, {'Spine1': 1.0})] + grow(JACKET[4:], -0.012, -0.006)


def skirt(b, q, color, bottom, wide, trim):
    middle = (wide + 0.185) / 2
    trunk(b, q, [(bottom, wide, wide * 0.92, -0.016, skirt_w(0.15)), ((bottom + 1.0) / 2, middle + 0.014, middle, -0.018, skirt_w(0.35)), (1.06, 0.176, 0.154, -0.022, {'Hips': 1.0})], color)
    if q:
        band(b, q, [(z, wide + 0.005, wide * 0.92 + 0.005, -0.016) for z in (bottom + 0.002, bottom + 0.040)], trim, skirt_w(0.15))


def torso_vestido(b, q, color='torso'):
    """Vestido de vuelo con cinturón."""
    trunk(b, q, lite(q, BODICE), color)
    skirt(b, q, color, 0.56, 0.290, 'torso2')
    belt(b, q, 1.060, 0.184, 0.162, -0.022, 'acento', 'hebilla', {'Hips': 0.7, 'Spine': 0.3})
    short_sleeves(b, q, 'torso', 0.33)
    collar(b, q, 'camisa')      # Cuello blanco y botones hasta el cinturón.
    buttons(b, q, lite(q, BODICE), (1.42, 1.31, 1.20), 'boton', 0.018)


def torso_vestido_rayas(b, q):
    """El mismo vestido, a rayas verticales (de lejos, liso)."""
    torso_vestido(b, q, (lambda ring, side: 'camisa' if side % 2 else 'torso') if q else 'torso')


def torso_falda(b, q):
    """Blusa de manga larga con lazo y falda recta."""
    rows = lite(q, BODICE)
    trunk(b, q, rows, 'camisa')
    skirt(b, q, 'piernas', 0.60, 0.222, 'torso2')
    belt(b, q, 1.058, 0.182, 0.160, -0.022)
    long_sleeves(b, q, 'camisa', 'torso2')
    for s in (-1, 1) if q else ():
        b.box(chest(rows, q, s * 0.036, 1.506, 0.018), (0.064, 0.022, 0.036), 'acento', {'Spine2': 1.0}, rot(0.25 if s > 0 else math.pi - 0.25, 'Y'), 1.4)
    buttons(b, q, rows, (1.40, 1.28, 1.16), 'boton', 0.016)


# ------------------------------------------------------------------ Piernas y pies

def leg_tubes(b, q, color, table):
    for s, side in BOTH:
        up, low = side + 'UpLeg', side + 'Leg'
        bones = {'cadera': {up: 0.6, 'Hips': 0.4}, 'muslo': {up: 1.0}, 'rodilla1': mix(up, low, 0.25), 'rodilla': mix(up, low, 0.5), 'rodilla2': mix(up, low, 0.75), 'pierna': {low: 1.0}}
        b.tube([((s * 0.108, y, z), X * r, Y * r * 1.08, bones[w]) for z, r, y, w in table], color, LIMB[q])


TROUSERS = [(0.93, 0.080, 0.006, 'cadera'), (0.72, 0.082, -0.016, 'muslo'), (0.565, 0.075, -0.030, 'rodilla1'), (0.49, 0.073, -0.030, 'rodilla2'), (0.28, 0.076, -0.020, 'pierna'), (0.075, 0.086, -0.014, 'pierna')]
SLIM = [(0.93, 0.080, 0.006, 'cadera'), (0.72, 0.074, -0.014, 'muslo'), (0.565, 0.062, -0.028, 'rodilla1'), (0.49, 0.060, -0.028, 'rodilla2'), (0.150, 0.054, -0.014, 'pierna')]
BARE = [(0.80, 0.062, -0.010, 'muslo'), (0.565, 0.052, -0.028, 'rodilla1'), (0.49, 0.050, -0.028, 'rodilla2'), (0.30, 0.054, -0.018, 'pierna'), (0.050, 0.040, -0.012, 'pierna')]


def far(q, table, radius):
    """De lejos bastan los extremos y la rodilla."""
    return table if q else [table[0], (0.527, radius, -0.029, 'rodilla'), table[-1]]


def piernas_pantalon(b, q):
    leg_tubes(b, q, 'piernas', far(q, TROUSERS, 0.078))


def piernas_pitillo(b, q):
    """Estrecho y con el bajo vuelto: se ve el calcetín."""
    leg_tubes(b, q, 'piernas', far(q, SLIM, 0.064))
    leg_tubes(b, q, 'media', [(0.170, 0.042, -0.012, 'pierna'), (0.050, 0.042, -0.012, 'pierna')])
    if q:
        leg_tubes(b, q, 'torso2', [(0.190, 0.060, -0.014, 'pierna'), (0.140, 0.061, -0.014, 'pierna')])


def piernas_corto(b, q):
    """Bermudas."""
    shorts = [(0.93, 0.084, 0.006, 'cadera'), (0.72, 0.088, -0.016, 'muslo'), (0.57, 0.092, -0.026, 'rodilla1')]
    leg_tubes(b, q, 'piernas', shorts if q else [shorts[0], shorts[2]])
    leg_tubes(b, q, 'piel', far(q, [(0.62, 0.054, -0.024, 'muslo')] + BARE[1:], 0.051))
    if q:
        leg_tubes(b, q, 'camisa', [(0.200, 0.053, -0.016, 'pierna'), (0.055, 0.046, -0.012, 'pierna')])


def piernas_medias(b, q):
    leg_tubes(b, q, 'media', far(q, BARE, 0.051))


def feet(b, q, sole, height, rise=1.0, toe='zapato'):
    for s, side in BOTH:
        foot, tip = side + 'Foot', side + 'ToeBase'
        shoe = [(0.070, 0.050, 0.070, {foot: 1.0}), (-0.040, 0.062, 0.098, {foot: 1.0}), (-0.170, 0.074, 0.076, mix(foot, tip, 0.5)), (-0.262, 0.050, 0.046, {tip: 1.0})]
        if q == 0:
            shoe = [shoe[0], shoe[2], shoe[3]]
        elif q == 2:    # Punta redonda, sin alargar el zapato: más largo, pisa más abajo al andar y la gente flota.
            shoe[-1:] = [(-0.244, 0.054, 0.050, {tip: 1.0}), (-0.262, 0.034, 0.030, {tip: 1.0})]
        toe_from = len(shoe) - (3 if q == 2 else 2)
        verts, weights, faces, colors = [], [], [], []
        for y, w, h, bones in shoe:
            c = s * (0.110 + 0.10 * max(0, -y) * 0.5)
            h = max(h * rise, height + 0.012)
            verts += [(c - w, y, -0.008), (c + w, y, -0.008), (c + w, y, height), (c + w * 0.7, y, h), (c - w * 0.7, y, h), (c - w, y, height)]
            weights += [bones] * 6
        for r in range(len(shoe) - 1):
            for i in range(6):
                faces.append((r * 6 + i, r * 6 + (i + 1) % 6, (r + 1) * 6 + (i + 1) % 6, (r + 1) * 6 + i))
                colors.append(sole if i in (0, 1, 5) else toe if r >= toe_from else 'zapato')
        n = (len(shoe) - 1) * 6
        faces += [tuple(range(6)), tuple(range(n, n + 6))]
        colors += ['zapato', toe]
        b.piece(verts, weights, faces, colors)


def laces(b, q, rise, color, wide=0.040):
    """Cordones sobre el empeine: una lengüeta inclinada como la caña del zapato."""
    for s, side in BOTH if q == 2 else ():
        y = -0.100
        c = s * (0.110 + 0.05 * -y)
        b.box((c, y, 0.088 * rise + 0.003), (wide, 0.090, 0.008), color, {side + 'Foot': 1.0}, rot(0.17, 'X'))


def zapatos_zapato(b, q):
    feet(b, q, 'suela', 0.016)
    laces(b, q, 1.0, 'suela', 0.032)


def zapatos_deportiva(b, q):
    """Suela y puntera blancas, cordones y una franja a cada lado."""
    feet(b, q, 'camisa', 0.034, 1.08, 'camisa')
    laces(b, q, 1.08, 'camisa')
    for s, side in BOTH if q == 2 else ():
        y = -0.100
        c = s * (0.110 + 0.05 * -y)
        for out in (-1, 1):
            turn = rot(out * s * -0.36, 'Y') @ rot(-0.10, 'X')
            b.box((c + out * 0.060, y, 0.066), (0.008, 0.100, 0.020), 'acento', {side + 'Foot': 1.0}, turn)


def zapatos_bota(b, q):
    feet(b, q, 'suela', 0.026, 1.10)
    leg_tubes(b, q, 'zapato', [(0.250, 0.068, -0.014, 'pierna'), (0.060, 0.062, -0.010, 'pierna')])
    if q:
        leg_tubes(b, q, 'suela', [(0.258, 0.073, -0.014, 'pierna'), (0.222, 0.072, -0.014, 'pierna')])
    laces(b, q, 1.10, 'suela', 0.034)
    for s, side in BOTH if q == 2 else ():      # La caña se ata por delante.
        front = -0.014 - 0.066 * 1.08 - 0.004
        b.box((s * 0.108, front, 0.140), (0.030, 0.008, 0.150), 'suela', {side + 'Leg': 1.0})
        for z in (0.090, 0.140, 0.190):
            b.box((s * 0.108, front - 0.004, z), (0.040, 0.006, 0.008), 'hebilla', {side + 'Leg': 1.0})


# ------------------------------------------------------------------ Complementos

# Dos vueltas al cuello (dos rollos con una hendidura) que bajan por delante: (z, medio ancho, medio fondo).
SCARF_WRAP = [(1.488, 0.128, 0.114), (1.510, 0.160, 0.140), (1.538, 0.140, 0.126), (1.566, 0.146, 0.132), (1.598, 0.112, 0.104)]
SCARF_TILT = 0.024      # Cuánto más baja por delante que por detrás.
SCARF_W = {'Spine2': 0.6, 'Neck': 0.4}
# Las puntas se apoyan sobre la prenda más gruesa (el abrigo) para no hundirse en ninguna.
SCARF_CHEST = grow(JACKET[1:], 0.012, 0.012)


def scarf_end(b, q, x0, x1, top, bottom, gap, fringe):
    """Una punta: cinta gruesa pegada al pecho, con dos rayas al final y, de cerca, flecos."""
    stripe = 0.018
    zs = [top, top - 0.07, bottom + 5 * stripe] + [bottom + k * stripe for k in (4, 3, 2, 1)] + [bottom] if q else [top, bottom]
    colors = ['bufanda', 'bufanda', 'bufanda', 'acento', 'bufanda', 'acento', 'bufanda'] if q else ['bufanda']
    rows = []
    for z in zs:
        t = (top - z) / (top - bottom)
        x = x0 + (x1 - x0) * t
        p = chest(SCARF_CHEST, q, x, z, gap)
        w = {'Spine2': 0.8, 'Neck': 0.2} if z > 1.44 else ring_w(SCARF_CHEST, z)
        rows.append((p, (1, 0, 0.08 * (x1 - x0) / 0.02), (0, -1, 0), 0.074, 0.024 if q else 0.030, w))
    k = math.sqrt(0.5)
    b.tube([(p, Vector(side).normalized() * wide * k, Vector(out).normalized() * thick * k, w) for p, side, out, wide, thick, w in rows],
           lambda r, i: colors[r], 4)
    if fringe:
        for dx in (-0.024, -0.008, 0.008, 0.024):
            p = chest(SCARF_CHEST, q, x1 + dx, bottom - 0.016, gap)
            b.box(p, (0.010, 0.010, 0.032), 'bufanda', ring_w(SCARF_CHEST, bottom))


def extra_corbata(b, q):
    """Corbata larguísima, por debajo del cinturón, encima de la del traje."""
    rows = lite(q, JACKET)
    half = lambda z: 0.020 + 0.020 * (1.50 - z) / 0.50
    levels = (1.50, 1.41, 1.26, 1.11, 0.99) if q else (1.50, 1.26, 0.99)
    strip(b, q, rows, lambda z: -half(z), half, 'acento', 0.022, levels)
    if q:
        tip = [chest(rows, q, x, z, 0.022) for x, z in ((-half(0.99), 0.99), (half(0.99), 0.99), (0, 0.935))]
        b.plate(tip, [(0, 1, 2)], 'acento', [{'Hips': 1.0}] * 3)
        b.box(chest(rows, q, 0, 1.512, 0.024), (0.052, 0.030, 0.040), 'acento', {'Spine2': 1.0})


def extra_bufanda(b, q):
    """Bufanda de lana: dos vueltas al cuello, nudo a un lado y dos puntas de distinto largo con rayas."""
    wrap = SCARF_WRAP if q else [SCARF_WRAP[i] for i in (0, 1, 3, 4)]
    b.tube([((0, -0.020, z), X * rx, Y * ry + Z * SCARF_TILT, SCARF_W) for z, rx, ry in wrap], 'bufanda', (6, 10, 12)[q],
           jitter=0.03 if q == 2 else 0, half=False)
    if q:   # El nudo, de donde salen las dos puntas.
        b.box((0.058, -0.166, 1.474), (0.074, 0.046, 0.058), 'bufanda', {'Spine2': 0.8, 'Neck': 0.2}, rot(0.25, 'Y') @ rot(-0.35, 'X'))
        scarf_end(b, q, 0.066, 0.086, 1.462, 1.170, 0.018, q == 2)
        scarf_end(b, q, 0.030, 0.008, 1.452, 1.268, 0.034, q == 2)
    else:
        scarf_end(b, q, 0.055, 0.065, 1.470, 1.210, 0.022, False)


BAG_BACK = 0.136        # Donde la mochila se apoya en la espalda (Y).
# Perfil de la mochila: altura, medio ancho, medio fondo. Por arriba se cierra en arco.
BAG = [(1.012, 0.126, 0.072), (1.034, 0.150, 0.092), (1.095, 0.158, 0.102), (1.280, 0.156, 0.098), (1.372, 0.142, 0.086), (1.428, 0.110, 0.066), (1.456, 0.058, 0.036)]
BAG_W = {'Spine1': 0.5, 'Spine2': 0.5}


def squircle(angle, power=0.62):
    """Contorno de rectángulo con las esquinas redondeadas."""
    c, s = math.cos(angle), math.sin(angle)
    return math.copysign(abs(c) ** power, c), math.copysign(abs(s) ** power, s)


def bag_point(z, angle, out=0.0):
    """Punto de la superficie de la mochila. angle: 90 = lo que se ve desde atrás, 0 = su izquierda."""
    for a, b in zip(BAG, BAG[1:]):
        if a[0] <= z <= b[0]:
            break
    t = (z - a[0]) / (b[0] - a[0])
    rx, ry = (a[i] + (b[i] - a[i]) * t for i in (1, 2))
    x, y = squircle(math.radians(angle))
    return Vector((x * (rx + out), BAG_BACK + ry + y * (ry + out), z))


def pouch(b, sides, rows, color, w=BAG_W):
    """Bolsa de esquinas redondas. rows: (z, cx, cy, medio ancho, medio fondo). color: texto o función(anillo, lado)."""
    verts, faces, colors = [], [], []
    paint = color if callable(color) else lambda r, i: color
    for z, cx, cy, rx, ry in rows:
        for i in range(sides):
            x, y = squircle(2 * math.pi * (i + 0.5) / sides)
            verts.append((cx + x * rx, cy + y * ry, z))
    for r in range(len(rows) - 1):
        for i in range(sides):
            j = (i + 1) % sides
            faces.append((r * sides + i, r * sides + j, (r + 1) * sides + j, (r + 1) * sides + i))
            colors.append(paint(r, i))
    for r, ring in ((0, 0), (len(rows) - 1, len(rows) - 2)):
        faces.append(tuple(r * sides + i for i in range(sides)))
        colors.append(paint(ring, 0))
    b.piece(verts, [w] * len(verts), faces, colors)


def strap(b, rows, color):
    """Cinta con grosor. rows: (punto, hacia el lado, hacia fuera, ancho, grueso, pesos)."""
    k = math.sqrt(0.5)
    b.tube([(p, Vector(side).normalized() * wide * k, Vector(out).normalized() * thick * k, w) for p, side, out, wide, thick, w in rows], color, 4)


def extra_mochila(b, q):
    """Mochila de calle: fondo reforzado, cremallera en arco, bolsillo con tapa y hebilla, botella y tirantes acolchados."""
    sides = (4, 8, 12)[q]
    rows = BAG if q == 2 else [BAG[i] for i in ((0, 2, 3, 4, 6) if q else (0, 3, 5))]
    pouch(b, sides, [(z, 0, BAG_BACK + ry, rx, ry) for z, rx, ry in rows],
          (lambda r, i: 'bolso2' if rows[r + 1][0] < 1.10 else 'bolso') if q else 'bolso')
    if not q:
        b.box((0, 0.345, 1.140), (0.200, 0.050, 0.170), 'bolso2', BAG_W)
        return

    # Bolsillo de fuera, con la tapa encima.
    front = BAG_BACK + 2 * 0.100
    pocket = [(1.062, 0.092, 0.030), (1.084, 0.108, 0.042), (1.190, 0.108, 0.042), (1.222, 0.100, 0.034)]
    pouch(b, 8, [(z, 0, front - 0.004, rx, ry) for z, rx, ry in (pocket if q == 2 else pocket[1:])], 'bolso')
    lid = [(front - 0.004, 1.246, 0.104), (front + 0.036, 1.236, 0.114), (front + 0.050, 1.205, 0.114), (front + 0.047, 1.172, 0.100)]
    strap(b, [((0, y, z), X, out, wide * 2, 0.012, BAG_W) for (y, z, wide), out in zip(lid, ((0, 0.2, 1), (0, 0.7, 1), (0, 1, 0.3), (0, 1, 0)))], 'bolso2')
    b.box((0, front + 0.053, 1.150), (0.026, 0.012, 0.074), 'bolso2', BAG_W)
    b.box((0, front + 0.060, 1.158), (0.042, 0.012, 0.030), 'hebilla', BAG_W)

    # Bolsillos de los lados; en uno, la botella de agua.
    for s in (-1, 1):
        x, y = s * 0.158, BAG_BACK + 0.104
        pouch(b, (4, 6, 8)[q], [(1.046, x - s * 0.012, y, 0.022, 0.046), (1.070, x, y, 0.032, 0.056), (1.158, x, y, 0.034, 0.058)], 'bolso2')
    side = 6 if q == 1 else 8
    bottle = [(1.100, 0.028), (1.222, 0.028), (1.246, 0.015)]
    b.tube([((0.166, BAG_BACK + 0.104, z), X * r, Y * r, BAG_W) for z, r in bottle], 'acento', side)
    b.tube([((0.166, BAG_BACK + 0.104, z), X * r, Y * r, BAG_W) for z, r in ((1.242, 0.018), (1.268, 0.017))], 'camisa', side)

    if q == 2:
        # Cremallera: sube por un lado, pasa por arriba y baja por el otro.
        levels = (1.150, 1.215, 1.280, 1.372, 1.420)
        arch = [(z, 52) for z in levels] + [(1.438, 90)] + [(z, 128) for z in reversed(levels)]
        ends = []
        for i, (z, a) in enumerate(arch):
            p = bag_point(z, a, 0.003)
            ahead = bag_point(*arch[min(i + 1, len(arch) - 1)]) - bag_point(*arch[max(i - 1, 0)])
            out = Vector((p.x * 0.8, 0.14, max(z - 1.28, 0) * 0.9))
            ends.append((p, ahead.cross(out), out, 0.015, 0.010, BAG_W))
        strap(b, ends, 'bolso2')
        b.box(bag_point(1.290, 52, 0.012) + Vector((0, 0, -0.018)), (0.014, 0.012, 0.044), 'hebilla', BAG_W)
        # Cinta con el parche, entre la tapa y la cremallera.
        b.box((0, bag_point(1.318, 90).y + 0.002, 1.318), (0.070, 0.012, 0.044), 'acento', BAG_W, rot(0.14, 'X'))
        # Asa para colgarla.
        loop = ((-0.040, 1.436), (-0.032, 1.474), (0.0, 1.486), (0.032, 1.474), (0.040, 1.436))
        strap(b, [((x, 0.170, z), Y, (x * 10, 0, 0.3), 0.022, 0.010, BAG_W) for x, z in loop], 'bolso2')

    # Tirantes: acolchados de la espalda al pecho; luego, cinta fina por debajo del brazo hasta el fondo de la mochila.
    over = [(0.180, 1.395, 0.080, (0, 0.4, 1)), (0.110, 1.505, 0.090, (0, 0.7, 1)), (0.030, 1.556, 0.102, (0, 0.1, 1)), (-0.066, 1.538, 0.112, (0, -0.7, 1)),
            (-0.138, 1.450, 0.116, (0, -1, 0.5)), (-0.176, 1.350, 0.118, (0, -1, 0.1)), (-0.188, 1.262, 0.122, (0, -1, 0))]
    over = over if q == 2 else [over[i] for i in (0, 2, 3, 4, 6)]
    around = [(-57, 1.275), (-28, 1.200), (8, 1.130), (38, 1.085)]
    for s in (-1, 1):
        strap(b, [((s * x, y, z), X, out, 0.048, 0.020, BAG_W if i == 0 else {'Spine2': 1.0}) for i, (y, z, x, out) in enumerate(over)], 'bolso')
        if q == 2:
            web = []
            for a, z in around:
                c, n = math.cos(math.radians(a)), math.sin(math.radians(a))
                web.append(((s * 0.220 * c, -0.016 + 0.180 * n, z), Z, (s * c, n, 0), 0.022, 0.008, {'Spine1': 1.0}))
            web.append(((s * 0.146, 0.165, 1.060), Z, (s, 0.3, 0), 0.022, 0.008, BAG_W))
            strap(b, web, 'bolso2')
            b.box((s * 0.122, -0.200, 1.268), (0.056, 0.014, 0.024), 'hebilla', {'Spine2': 0.5, 'Spine1': 0.5})
            strap(b, [((s * x, y - 0.013, z), X, (0, -1, 0.3), 0.014, 0.006, {'Spine2': 1.0}) for y, z, x, _ in over[3:6]], 'bolso2')
    if q == 2:      # La cinta del pecho, con su cierre.
        b.box((0, -0.184, 1.375), (0.200, 0.008, 0.018), 'bolso2', {'Spine2': 1.0})
        b.box((0, -0.190, 1.375), (0.038, 0.012, 0.028), 'hebilla', {'Spine2': 1.0})


PIEZAS = {
    'Cuerpo_Base': cuerpo,
    'Ojos_Susto': ojos_susto, 'Ojos_Tranquilos': ojos_tranquilos, 'Ojos_Pestanas': ojos_pestanas, 'Ojos_Muertos': ojos_muertos,
    'Cejas_Preocupadas': brows(0.38), 'Cejas_Enfadadas': brows(-0.34, 1.866, 0.024), 'Cejas_Rectas': brows(0.04, 1.878, 0.018),
    'Nariz_Patata': nariz_patata, 'Nariz_Larga': nariz_larga, 'Nariz_Chata': nariz_chata,
    'Boca_Susto': boca_susto, 'Boca_Sonrisa': boca_sonrisa, 'Boca_Seria': boca_seria, 'Boca_Morro': boca_morro,
    'Barba_Bigote': barba_bigote, 'Barba_Manillar': barba_manillar, 'Barba_Perilla': barba_perilla, 'Barba_Poblada': barba_poblada,
    'Coronilla_Pelo': coronilla_pelo, 'Pelo_Corto': pelo_corto, 'Pelo_Tupe': pelo_tupe, 'Pelo_Melena': pelo_melena, 'Pelo_Flequillo': pelo_flequillo, 'Pelo_MelenaCorta': pelo_melena_corta,
    'Pelo_Coleta': pelo_coleta, 'Pelo_Mono': pelo_mono, 'Pelo_Afro': pelo_afro, 'Pelo_Cresta': pelo_cresta, 'Pelo_Barrido': pelo_barrido,
    'Sombrero_Bombin': sombrero_bombin, 'Sombrero_Chistera': sombrero_chistera, 'Sombrero_Panama': sombrero_panama,
    'Sombrero_Pamela': sombrero_pamela, 'Sombrero_Gorra': sombrero_gorra, 'Sombrero_Boina': sombrero_boina, 'Sombrero_Gorro': sombrero_gorro,
    'Gafas_Redondas': gafas(False), 'Gafas_Sol': gafas(True),
    'Torso_Traje': torso_traje, 'Torso_Abrigo': torso_abrigo, 'Torso_Camisa': torso_camisa, 'Torso_Camiseta': torso_camiseta,
    'Torso_Jersey': torso_jersey, 'Torso_Sudadera': torso_sudadera, 'Torso_Vestido': torso_vestido, 'Torso_Falda': torso_falda,
    'Torso_Cuadros': torso_cuadros, 'Torso_Marinera': torso_marinera, 'Torso_Polo': torso_polo, 'Torso_VestidoRayas': torso_vestido_rayas,
    'Piernas_Pantalon': piernas_pantalon, 'Piernas_Pitillo': piernas_pitillo, 'Piernas_Corto': piernas_corto, 'Piernas_Medias': piernas_medias,
    'Zapatos_Zapato': zapatos_zapato, 'Zapatos_Deportiva': zapatos_deportiva, 'Zapatos_Bota': zapatos_bota,
    'Extra_Bufanda': extra_bufanda, 'Extra_Mochila': extra_mochila, 'Extra_Corbata': extra_corbata,
    'Pelo_Raya': pelo_raya, 'Orejas_Grandes': orejas_grandes, 'Cejas_Pobladas': cejas_pobladas, 'Cara_Papada': cara_papada,
    'Pelo_Rapado': pelo_rapado, 'Torso_Mao': torso_mao,
}

MUESTRA = (     # Para la vista previa.
    'Ojos_Susto Cejas_Preocupadas Nariz_Patata Boca_Susto Barba_Bigote Pelo_Corto Sombrero_Bombin Torso_Traje Piernas_Pantalon Zapatos_Zapato',
    'Ojos_Pestanas Cejas_Rectas Nariz_Chata Boca_Sonrisa Pelo_Melena Sombrero_Pamela Torso_Vestido Piernas_Medias Zapatos_Zapato',
    'Ojos_Tranquilos Cejas_Enfadadas Nariz_Larga Boca_Seria Pelo_Corto Sombrero_Gorra Torso_Camiseta Piernas_Corto Zapatos_Deportiva Extra_Mochila',
    'Ojos_Susto Cejas_Rectas Nariz_Patata Boca_Seria Barba_Poblada Pelo_Corto Sombrero_Gorro Torso_Abrigo Piernas_Pantalon Zapatos_Bota Extra_Bufanda',
    'Ojos_Pestanas Cejas_Preocupadas Nariz_Larga Boca_Susto Pelo_Afro Gafas_Redondas Torso_Jersey Piernas_Pitillo Zapatos_Deportiva',
    'Ojos_Tranquilos Cejas_Rectas Nariz_Chata Boca_Sonrisa Barba_Manillar Pelo_Corto Sombrero_Boina Torso_Camisa Piernas_Pantalon Zapatos_Zapato',
    'Ojos_Pestanas Cejas_Rectas Nariz_Patata Boca_Seria Coronilla_Pelo Pelo_Mono Gafas_Sol Torso_Falda Piernas_Medias Zapatos_Bota',
    'Ojos_Susto Cejas_Enfadadas Nariz_Larga Boca_Susto Barba_Perilla Pelo_Cresta Torso_Sudadera Piernas_Pitillo Zapatos_Bota',
    'Ojos_Tranquilos Cejas_Rectas Nariz_Larga Boca_Seria Barba_Poblada Pelo_Corto Sombrero_Chistera Torso_Traje Piernas_Pantalon Zapatos_Zapato',
    'Ojos_Pestanas Cejas_Preocupadas Nariz_Chata Boca_Sonrisa Pelo_Coleta Sombrero_Panama Torso_Sudadera Piernas_Corto Zapatos_Deportiva',
    'Ojos_Susto Cejas_Rectas Nariz_Chata Boca_Sonrisa Coronilla_Pelo Pelo_Flequillo Torso_Abrigo Piernas_Medias Zapatos_Bota Extra_Bufanda',
    'Ojos_Muertos Cejas_Enfadadas Nariz_Patata Boca_Seria Barba_Perilla Coronilla_Pelo Pelo_Tupe Torso_Jersey Piernas_Pantalon Zapatos_Zapato Extra_Mochila',
    'Ojos_Tranquilos Cejas_Rectas Nariz_Larga Boca_Sonrisa Barba_Poblada Pelo_Corto Torso_Cuadros Piernas_Pantalon Zapatos_Bota',
    'Ojos_Susto Cejas_Preocupadas Nariz_Chata Boca_Seria Pelo_Corto Sombrero_Gorra Torso_Marinera Piernas_Pitillo Zapatos_Deportiva',
    'Ojos_Tranquilos Cejas_Enfadadas Nariz_Patata Boca_Sonrisa Barba_Bigote Pelo_Tupe Coronilla_Pelo Torso_Polo Piernas_Pantalon Zapatos_Zapato',
    'Ojos_Pestanas Cejas_Rectas Nariz_Chata Boca_Sonrisa Pelo_Coleta Coronilla_Pelo Torso_VestidoRayas Piernas_Medias Zapatos_Zapato',
    'Ojos_Tranquilos Cejas_Pobladas Nariz_Patata Boca_Seria Pelo_Raya Orejas_Grandes Cara_Papada Torso_Traje Piernas_Pantalon Zapatos_Zapato',
    'Ojos_Tranquilos Cejas_Rectas Nariz_Chata Boca_Sonrisa Pelo_Rapado Cara_Papada Torso_Mao Piernas_Pantalon Zapatos_Zapato',
)


def build_all(rig):
    made = {}
    for level, q in (('Cerca', 2), ('Medio', 1), ('Lejos', 0)):
        for name, build in PIEZAS.items():
            b = Builder()
            build(b, q)
            if b.faces:         # Si no, en ese nivel no se aprecia y no la lleva.
                made[f'{level}_{name}'] = b.mesh(f'{level}_{name}', rig, smooth=q == 0)
    for level in ('Cerca', 'Medio', 'Lejos'):
        totals = [sum(len(made[f'{level}_{p}'].data.polygons) for p in ['Cuerpo_Base'] + look.split() if f'{level}_{p}' in made) for look in MUESTRA]
        print('TOTAL', level, totals)
    return made


def preview(rig, made):
    scene = bpy.context.scene
    paint = bpy.data.materials.new('Paleta')
    paint.use_nodes = True
    nodes, links = paint.node_tree.nodes, paint.node_tree.links
    shader = next(n for n in nodes if n.type == 'BSDF_PRINCIPLED')
    shader.inputs['Roughness'].default_value = 0.9
    texture = nodes.new('ShaderNodeTexImage')
    texture.image, texture.interpolation = bpy.data.images.load(OUT + NOMBRE + '_Color.png'), 'Closest'
    links.new(texture.outputs['Color'], shader.inputs['Base Color'])
    rows = {}
    for level in ('Cerca', 'Medio', 'Lejos'):
        for i, look in enumerate(MUESTRA):
            scene.frame_set(1 + (i * 5) % 30)
            graph = bpy.context.evaluated_depsgraph_get()
            hips = rig.matrix_world @ rig.pose.bones['mixamorig:Hips'].head
            for piece in ['Cuerpo_Base'] + look.split():
                o = made.get(f'{level}_{piece}')
                if o is None:
                    continue
                mesh = bpy.data.meshes.new_from_object(o.evaluated_get(graph))
                mesh.materials.clear()
                mesh.materials.append(paint)
                copy = bpy.data.objects.new('Muestra', mesh)
                copy.matrix_world = Matrix.Translation((i * 0.85 - hips.x, -hips.y, 0)) @ o.matrix_world
                rows.setdefault(level, []).append(copy)
                scene.collection.objects.link(copy)
    for o in made.values():
        o.hide_render = True
    world = bpy.data.worlds.new('Cielo')
    world.use_nodes = True
    world.node_tree.nodes['Background'].inputs[0].default_value = (0.42, 0.60, 0.85, 1)
    world.node_tree.nodes['Background'].inputs[1].default_value = 0.8
    scene.world = world
    sun = bpy.data.objects.new('Sol', bpy.data.lights.new('Sol', 'SUN'))
    sun.data.energy, sun.data.color, sun.rotation_euler = 3.0, (1, 0.93, 0.80), (0.75, 0.0, -0.65)
    scene.collection.objects.link(sun)
    camera = bpy.data.objects.new('Camara', bpy.data.cameras.new('Camara'))
    scene.collection.objects.link(camera)
    scene.camera = camera
    engines = [e.identifier for e in scene.render.bl_rna.properties['engine'].enum_items]
    scene.render.engine = next((e for e in ('BLENDER_EEVEE', 'BLENDER_EEVEE_NEXT') if e in engines), 'CYCLES')
    scene.view_settings.view_transform = 'Standard'
    scene.render.resolution_x, scene.render.resolution_y = 1800, 900

    def shot(name, level, target, position, lens):
        for key, objs in rows.items():
            for o in objs:
                o.hide_render = key != level
        camera.data.lens = lens
        camera.location = position
        camera.rotation_euler = (Vector(target) - Vector(position)).to_track_quat('-Z', 'Y').to_euler()
        scene.render.filepath = base.PREVIEW + name + '.png'
        bpy.ops.render.render(write_still=True)

    for half, x in (('a', 2.1), ('b', 7.2), ('c', 12.3)):
        shot('cuerpo_' + half, 'Cerca', (x, 0, 1.05), (x + 0.6, -7.5, 1.7), 48)
        shot('cara_' + half, 'Cerca', (x, 0, 1.70), (x + 0.4, -6.0, 1.9), 46)
    for name, k in (('politico', 2), ('lider', 1)):     # Los especiales, al final de la fila: de frente y de lado.
        x = (len(MUESTRA) - k) * 0.85
        shot(name + '_cara', 'Cerca', (x, 0, 1.78), (x + 0.3, -2.6, 1.88), 50)
        shot(name + '_lado', 'Cerca', (x, 0, 1.78), (x - 2.2, -1.4, 1.95), 50)
        shot(name + '_cuerpo', 'Cerca', (x, 0, 1.10), (x + 0.4, -4.6, 1.5), 45)
    shot('espalda', 'Cerca', (4.7, 0, 1.05), (4.0, 13.0, 2.0), 46)
    shot('medio', 'Medio', (4.7, 0, 1.05), (5.2, -13.0, 2.0), 46)
    shot('lejos', 'Lejos', (4.7, 0, 1.05), (5.2, -13.0, 2.0), 46)


def main():
    for clip in ('Peaton_Death1', 'Peaton_Death2', 'Peaton_Death3'):
        rig = base.load(clip)
        base.export(clip.replace('Peaton', NOMBRE), [], rig)
    rig = base.load('Peaton')
    atlas(OUT + NOMBRE + '_Color.png')
    made = build_all(rig)
    here = os.path.dirname(os.path.abspath(__file__))
    sys.path[:0] = [here, os.path.join(here, '..', 'Cameos')]
    import para_el_juego
    made.update(para_el_juego.piezas(rig))     # Los famosos: sus piezas propias («Cameo_…») y su lista en C#.
    base.export(NOMBRE, list(made.values()), rig)
    if base.PREVIEW:
        os.makedirs(base.PREVIEW, exist_ok=True)
        preview(rig, made)


if __name__ == '__main__':
    main()
