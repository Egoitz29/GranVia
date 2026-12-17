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


def shell(b, q, rows, start, end, color, lift=0.0, depth=0.86, n=7):
    """Lámina curva alrededor de la cabeza (pelo, barba). rows: (z, rx, ry, cy). Ángulos en grados: 90 = nuca, 270 = cara.
    lift: cuánto suben las puntas de abajo."""
    n = n if q else max(3, n // 2 + 1)
    angles = [math.radians(start + (end - start) * i / (n - 1)) for i in range(n)]

    def sheet(k):
        return [(math.cos(a) * rx * k, cy + math.sin(a) * ry * k, z + (lift if r == 0 and i in (0, n - 1) else 0.0))
                for r, (z, rx, ry, cy) in enumerate(rows) for i, a in enumerate(angles)]
    outer = sheet(1.0)
    count, faces = len(outer), []
    for r in range(len(rows) - 1):
        faces += [(r * n + i, r * n + i + 1, (r + 1) * n + i + 1, (r + 1) * n + i) for i in range(n - 1)]
    if not q:
        middle = math.radians((start + end) / 2)
        b.piece(outer, [HEAD_W] * count, faces, [color] * len(faces), (math.cos(middle), math.sin(middle), 0.01))
        return
    faces += [tuple(count + k for k in reversed(f)) for f in faces]
    for r in range(len(rows) - 1):
        faces += [(r * n + i, (r + 1) * n + i, count + (r + 1) * n + i, count + r * n + i) for i in (0, n - 1)]
    for r in (0, len(rows) - 1):
        faces += [(r * n + i, r * n + i + 1, count + r * n + i + 1, count + r * n + i) for i in range(n - 1)]
    b.piece(outer + sheet(depth), [HEAD_W] * (2 * count), faces, [color] * len(faces))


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
        if q == 0:
            mitten = [mitten[0], mitten[1], mitten[3]]
        b.tube([((s * x, -0.018, 1.445), Y * w, Z * t, bones) for x, w, t, bones in mitten], 'piel', (4, 6, 6)[q])
        if q:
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
    b.tube([((0, y + dy, z), X * rx, Y * ry, HEAD_W) for dy, z, rx, ry in ((-0.004, 1.600, 0.036, 0.028), (-0.012, 1.560, 0.034, 0.030), (-0.020, 1.505, 0.010, 0.010))],
           'pelo', 6 if q else 4)


def barba_poblada(b, q):
    rows = [(1.500, 0.070, 0.072, -0.062), (1.560, 0.132, 0.126, -0.052), (1.612, 0.150, 0.142, -0.046), (1.690, 0.166, 0.150, -0.042)]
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
    cap(b, q, TOP)


def pelo_corto(b, q):
    """La nuca y los lados."""
    shell(b, q, CROWN, -18, 198, 'pelo', 0.045)


def pelo_tupe(b, q):
    pelo_corto(b, q)
    quiff = (((0.0, -0.085, 1.930), 0.112, 0.070), ((0.010, -0.112, 1.995), 0.104, 0.074), ((0.026, -0.088, 2.052), 0.060, 0.044))
    b.tube([(c, X * rx, Y * ry, HEAD_W) for c, rx, ry in quiff], 'pelo', 7 if q else 4)


def pelo_melena(b, q):
    rows = [(1.470, 0.176, 0.150, -0.004), (1.600, 0.186, 0.168, -0.018), (1.760, 0.172, 0.164, -0.030), (1.885, 0.140, 0.144, -0.024)]
    shell(b, q, rows if q else [rows[0], rows[2], rows[3]], -28, 208, 'pelo', 0.03, 0.84, 9)


def pelo_flequillo(b, q):
    """Media melena recta con flequillo."""
    rows = [(1.600, 0.186, 0.172, -0.024), (1.760, 0.174, 0.166, -0.030), (1.885, 0.142, 0.146, -0.024)]
    shell(b, q, rows, -38, 218, 'pelo', 0.0, 0.84, 9)
    b.box((0, face_y(q, 1.885) - 0.012, 1.892), (0.200, 0.040, 0.050), 'pelo', HEAD_W)


def pelo_coleta(b, q):
    pelo_corto(b, q)
    tail = (((0, 0.118, 1.830), 0.026, 0.6), ((0, 0.172, 1.815), 0.050, 0.6), ((0, 0.196, 1.700), 0.052, 0.0), ((0, 0.180, 1.560), 0.018, 0.0))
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
        b.tube([ring(0.004, 0.130), ring(-0.026, 0.316), ring(-0.012, 0.322), ring(0.022, 0.134)], 'sombrero', n)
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
    ring, _ = ring_maker((0, -0.020, 1.900), 0.20, 0.04)
    n = HAT_SIDES[q]
    disc = (ring(-0.012, 0.136), ring(0.022, 0.206), ring(0.052, 0.200), ring(0.078, 0.110)) if q else (ring(-0.012, 0.140), ring(0.034, 0.206), ring(0.076, 0.110))
    b.tube(disc, 'sombrero', n)
    if q:
        b.tube([ring(0.076, 0.010), ring(0.112, 0.008)], 'sombrero', 5)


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


def torso_abrigo(b, q):
    """Hasta las rodillas, con cinturón y dos filas de botones."""
    rows = lite(q, [(0.50, 0.262, 0.236, -0.018, skirt_w(0.15)), (0.70, 0.246, 0.214, -0.016, skirt_w(0.30)), (0.90, 0.226, 0.190, -0.016, skirt_w(0.65))]
                + grow(JACKET[2:], 0.012, 0.012))
    trunk(b, q, rows, 'torso')
    suit_front(b, q, rows, False)
    if q:
        band(b, q, [(1.050, 0.222, 0.196, -0.022), (1.095, 0.220, 0.196, -0.022)], 'torso2', {'Hips': 0.4, 'Spine': 0.6})
    for z in (1.16, 0.98, 0.86) if q == 2 else ():
        for s in (-1, 1):
            b.box(chest(rows, q, s * 0.045, z, 0.006), (0.026, 0.014, 0.026), 'boton', chest_w(z))
    long_sleeves(b, q, 'torso', 'torso2', 1.10)


SHIRT = [(0.93, 0.190, 0.156, -0.016, {'Hips': 1.0}), (1.02, 0.192, 0.164, -0.020, {'Hips': 0.8, 'Spine': 0.2})] + grow(JACKET[2:], -0.008, -0.006)


def torso_camisa(b, q):
    """Camisa remangada con tirantes."""
    rows = lite(q, SHIRT)
    trunk(b, q, rows, 'torso')
    short_sleeves(b, q, 'torso', 0.47)
    for s in (-1, 1):
        strip(b, q, rows, lambda z: s * 0.072, lambda z: s * 0.104, 'acento', 0.010, (1.49, 1.41, 1.26, 1.11, 0.96) if q else (1.45, 1.20, 0.96))
        if q:
            back = ((1.49, 0.085), (1.41, 0.112), (1.26, 0.142), (1.11, 0.152), (0.96, 0.142))
            points = [p for z, y in back for p in ((s * 0.066, y + 0.012, z), (s * 0.098, y + 0.004, z))]
            b.plate(points, [(2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2) for i in range(4)], 'acento', [chest_w(z) for z, _ in back for _ in (0, 1)], (0, 1, 0))
    buttons(b, q, rows, (1.44, 1.33, 1.22, 1.11), 'boton', 0.018)
    collar(b, q, 'torso2')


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


def torso_sudadera(b, q):
    """Con capucha, cremallera y bolsillos."""
    rows = lite(q, [(0.88, 0.206, 0.172, -0.016, {'Hips': 1.0})] + grow(JACKET[1:], 0.010, 0.010))
    trunk(b, q, rows, 'torso')
    strip(b, q, rows, lambda z: -0.010, lambda z: 0.010, 'camisa', 0.010, (1.48, 1.41, 1.26, 1.11, 0.92) if q else (1.46, 1.20, 0.92))
    hood = {'Spine2': 0.8, 'Neck': 0.2}
    band(b, q, [(1.470, 0.130, 0.118, 0.030), (1.535, 0.152, 0.136, 0.044), (1.590, 0.118, 0.108, 0.030)], 'torso2', hood, True)
    for s in (-1, 1) if q else ():
        points = [chest(rows, q, s * x, z, 0.012) for x, z in ((0.024, 0.97), (0.125, 0.97), (0.100, 1.08), (0.024, 1.08))]
        b.plate(points, [(0, 1, 2, 3)], 'torso2', [{'Hips': 0.7, 'Spine': 0.3}] * 4)
        b.box(chest(rows, q, s * 0.036, 1.435, 0.014), (0.012, 0.012, 0.110), 'camisa', {'Spine2': 1.0})
    long_sleeves(b, q, 'torso', 'torso2', 1.10)


BODICE = [(1.04, 0.168, 0.146, -0.022, {'Hips': 0.6, 'Spine': 0.4}), (1.13, 0.164, 0.146, -0.022, {'Spine': 1.0}), (1.28, 0.186, 0.158, -0.022, {'Spine1': 1.0})] + grow(JACKET[4:], -0.012, -0.006)


def skirt(b, q, color, bottom, wide, trim):
    middle = (wide + 0.185) / 2
    trunk(b, q, [(bottom, wide, wide * 0.92, -0.016, skirt_w(0.15)), ((bottom + 1.0) / 2, middle + 0.014, middle, -0.018, skirt_w(0.35)), (1.06, 0.176, 0.154, -0.022, {'Hips': 1.0})], color)
    if q:
        band(b, q, [(z, wide + 0.005, wide * 0.92 + 0.005, -0.016) for z in (bottom + 0.002, bottom + 0.040)], trim, skirt_w(0.15))


def torso_vestido(b, q):
    """Vestido de vuelo con cinturón."""
    trunk(b, q, lite(q, BODICE), 'torso')
    skirt(b, q, 'torso', 0.56, 0.290, 'torso2')
    band(b, q, [(1.035, 0.184, 0.162, -0.022), (1.085, 0.182, 0.162, -0.022)], 'acento', {'Hips': 0.7, 'Spine': 0.3}, True)
    short_sleeves(b, q, 'torso', 0.33)


def torso_falda(b, q):
    """Blusa de manga larga con lazo y falda recta."""
    rows = lite(q, BODICE)
    trunk(b, q, rows, 'camisa')
    skirt(b, q, 'piernas', 0.60, 0.222, 'torso2')
    long_sleeves(b, q, 'camisa', 'torso2')
    for s in (-1, 1) if q else ():
        b.box(chest(rows, q, s * 0.036, 1.490, 0.022), (0.064, 0.022, 0.040), 'acento', {'Spine2': 1.0}, rot(0.25 if s > 0 else math.pi - 0.25, 'Y'), 1.4)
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
        verts, weights, faces, colors = [], [], [], []
        for y, w, h, bones in shoe:
            c = s * (0.110 + 0.10 * max(0, -y) * 0.5)
            h = max(h * rise, height + 0.012)
            verts += [(c - w, y, -0.008), (c + w, y, -0.008), (c + w, y, height), (c + w * 0.7, y, h), (c - w * 0.7, y, h), (c - w, y, height)]
            weights += [bones] * 6
        for r in range(len(shoe) - 1):
            for i in range(6):
                faces.append((r * 6 + i, r * 6 + (i + 1) % 6, (r + 1) * 6 + (i + 1) % 6, (r + 1) * 6 + i))
                colors.append(sole if i in (0, 1, 5) else toe if r == len(shoe) - 2 else 'zapato')
        n = (len(shoe) - 1) * 6
        faces += [tuple(range(6)), tuple(range(n, n + 6))]
        colors += ['zapato', toe]
        b.piece(verts, weights, faces, colors)


def zapatos_zapato(b, q):
    feet(b, q, 'suela', 0.016)


def zapatos_deportiva(b, q):
    """Suela y puntera blancas."""
    feet(b, q, 'camisa', 0.034, 1.08, 'camisa')


def zapatos_bota(b, q):
    feet(b, q, 'suela', 0.026, 1.10)
    leg_tubes(b, q, 'zapato', [(0.250, 0.068, -0.014, 'pierna'), (0.060, 0.062, -0.010, 'pierna')])
    if q:
        leg_tubes(b, q, 'suela', [(0.258, 0.073, -0.014, 'pierna'), (0.222, 0.072, -0.014, 'pierna')])


# ------------------------------------------------------------------ Complementos

def extra_bufanda(b, q):
    rolls = [(1.508, 0.118, 0.112, -0.018), (1.535, 0.138, 0.134, -0.020), (1.575, 0.130, 0.126, -0.022), (1.596, 0.100, 0.098, -0.024)]
    band(b, q, rolls if q else rolls[1:3], 'bufanda', {'Spine2': 0.6, 'Neck': 0.4}, True)
    hang = rot(-0.10, 'Y') @ rot(-0.10, 'X')
    b.box((0.060, -0.186, 1.385), (0.076, 0.034, 0.280), 'bufanda', {'Spine2': 1.0}, hang)
    if q:
        b.box((0.071, -0.200, 1.262), (0.080, 0.036, 0.034), 'acento', {'Spine2': 1.0}, hang)


def extra_mochila(b, q):
    back = {'Spine1': 0.5, 'Spine2': 0.5}
    bag = [(1.030, 0.130, 0.084), (1.060, 0.168, 0.108), (1.330, 0.160, 0.104), (1.430, 0.104, 0.070)]
    b.tube([((0, 0.232, z), X * rx, Y * ry, back) for z, rx, ry in (bag if q else bag[1:])], 'bolso', 8 if q else 4)
    if q:
        b.box((0, 0.338, 1.150), (0.190, 0.040, 0.130), 'acento', back)
        for s in (-1, 1):       # Tirantes: por encima del hombro y por delante.
            path = ((0.130, 1.440), (0.040, 1.552), (-0.062, 1.532), (-0.168, 1.430), (-0.212, 1.280))
            points = [p for y, z in path for p in ((s * 0.092, y, z), (s * 0.134, y, z - 0.012))]
            b.plate(points, [(2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2) for i in range(4)], 'bolso', [{'Spine2': 1.0}] * 10, (0, -0.6, 1))


PIEZAS = {
    'Cuerpo_Base': cuerpo,
    'Ojos_Susto': ojos_susto, 'Ojos_Tranquilos': ojos_tranquilos, 'Ojos_Pestanas': ojos_pestanas, 'Ojos_Muertos': ojos_muertos,
    'Cejas_Preocupadas': brows(0.38), 'Cejas_Enfadadas': brows(-0.34, 1.866, 0.024), 'Cejas_Rectas': brows(0.04, 1.878, 0.018),
    'Nariz_Patata': nariz_patata, 'Nariz_Larga': nariz_larga, 'Nariz_Chata': nariz_chata,
    'Boca_Susto': boca_susto, 'Boca_Sonrisa': boca_sonrisa, 'Boca_Seria': boca_seria,
    'Barba_Bigote': barba_bigote, 'Barba_Manillar': barba_manillar, 'Barba_Perilla': barba_perilla, 'Barba_Poblada': barba_poblada,
    'Coronilla_Pelo': coronilla_pelo, 'Pelo_Corto': pelo_corto, 'Pelo_Tupe': pelo_tupe, 'Pelo_Melena': pelo_melena, 'Pelo_Flequillo': pelo_flequillo,
    'Pelo_Coleta': pelo_coleta, 'Pelo_Mono': pelo_mono, 'Pelo_Afro': pelo_afro, 'Pelo_Cresta': pelo_cresta,
    'Sombrero_Bombin': sombrero_bombin, 'Sombrero_Chistera': sombrero_chistera, 'Sombrero_Panama': sombrero_panama,
    'Sombrero_Pamela': sombrero_pamela, 'Sombrero_Gorra': sombrero_gorra, 'Sombrero_Boina': sombrero_boina, 'Sombrero_Gorro': sombrero_gorro,
    'Gafas_Redondas': gafas(False), 'Gafas_Sol': gafas(True),
    'Torso_Traje': torso_traje, 'Torso_Abrigo': torso_abrigo, 'Torso_Camisa': torso_camisa, 'Torso_Camiseta': torso_camiseta,
    'Torso_Jersey': torso_jersey, 'Torso_Sudadera': torso_sudadera, 'Torso_Vestido': torso_vestido, 'Torso_Falda': torso_falda,
    'Piernas_Pantalon': piernas_pantalon, 'Piernas_Pitillo': piernas_pitillo, 'Piernas_Corto': piernas_corto, 'Piernas_Medias': piernas_medias,
    'Zapatos_Zapato': zapatos_zapato, 'Zapatos_Deportiva': zapatos_deportiva, 'Zapatos_Bota': zapatos_bota,
    'Extra_Bufanda': extra_bufanda, 'Extra_Mochila': extra_mochila,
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

    for half, x in (('a', 2.1), ('b', 7.2)):
        shot('cuerpo_' + half, 'Cerca', (x, 0, 1.05), (x + 0.6, -7.5, 1.7), 48)
        shot('cara_' + half, 'Cerca', (x, 0, 1.70), (x + 0.4, -6.0, 1.9), 46)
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
    base.export(NOMBRE, list(made.values()), rig)
    if base.PREVIEW:
        os.makedirs(base.PREVIEW, exist_ok=True)
        preview(rig, made)


if __name__ == '__main__':
    main()
