"""El peatón (tarea B1): el señor del bombín, modelado por script sobre estilo.py, sin MakeHuman ni Mixamo.

    "C:/Program Files/Blender Foundation/Blender 5.0/blender.exe" -b -P Tools/Blender/Peaton/peaton.py

Este módulo hace el modelo y el esqueleto; las animaciones (andares, huida y muertes) y la exportación de todos los
FBX están en animaciones.py (B2), que es lo que ejecuta main(). Ver README.md.

Después, en Unity: Tools > Gran Vía > Preparar el peatón (hornea las VAT y rehace el ragdoll).

API para animaciones.py:
    rig, mallas = construir()             # esqueleto y mallas atadas, en pose de reposo
    exportar_modelo(rig, mallas, andar, fotogramas)
    exportar_clip(rig, accion, fotogramas, 'Peaton_Death1')

Ejes de los huesos (ver README.md): el eje Z local de todos mira hacia delante (-Y), salvo pies y dedos, que lo
tienen hacia arriba. Girar en X positivo lleva el hueso hacia delante (piernas, brazos, columna, cabeza) y, en los
pies, sube la puntera.
"""

import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..'))
import estilo as E  # noqa: E402

ALTO = 1.82            # de la suela a lo alto del bombín (lo mismo que CrowdVatBakeSettings.DefaultHeight)
FPS = 30
CARPETA = E.ruta_assets('Art/Characters/Peaton')
DOCS = os.path.join(E.raiz_proyecto(), 'Docs', 'Estilo')

X, Y, Z = Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1))
DELANTE = Vector((0, -1, 0))   # el peatón mira a -Y en Blender (+Z en Unity)

# Colores (nombres de la paleta de estilo.py; los de la gente están en la fila 5).
TRAJE, SOLAPA, CAMISA, CORBATA = 'traje_azul', 'traje_azul_luz', 'camisa', 'corbata'
PIEL, PELO, BOMBIN, CINTA = 'piel_clara', 'pelo_castano', 'bombin', 'tinta'
ZAPATO, OJO, BOTON = 'zapato', 'tinta', 'fundicion'

# Ángulo a partir del cual una arista es viva, por LOD. Más alto que en los objetos de la calle (35/50/65): un
# tubo de 8 lados (45°) se ve redondo y de tela; solo quedan vivos el ala del bombín, los bajos y las tapas.
ANGULO = (50, 65, 70)
NIVELES = ('Cerca', 'Medio', 'Lejos')

# --------------------------------------------------------------------------------------------- Esqueleto
BRAZO_CAIDA = math.radians(55)     # brazos en A: 55° por debajo de la horizontal (pose de reposo)
LARGOS_BRAZO = (0.28, 0.26, 0.14)  # brazo, antebrazo, mano
CADERA_X = 0.105                   # separación de las piernas


def hombro(lado):
    return Vector((0.19 * lado, 0, 1.345))


def dir_brazo(lado):
    return Vector((math.cos(BRAZO_CAIDA) * lado, 0, -math.sin(BRAZO_CAIDA)))


def perp_brazo(lado):
    """Perpendicular al brazo en el plano frontal, hacia arriba y afuera (el grosor de la mano)."""
    return Vector((math.sin(BRAZO_CAIDA) * lado, 0, math.cos(BRAZO_CAIDA)))


def huesos():
    """(nombre, padre, cabeza, cola, eje Z). Nombres como los de Mixamo, sin prefijo: los esperan
    CrowdRagdollBuilder y las rutas de las animaciones."""
    h = [('Hips', None, (0, 0, 0.86), (0, 0, 0.97), DELANTE),
         ('Spine', 'Hips', (0, 0, 0.97), (0, 0, 1.09), DELANTE),
         ('Spine1', 'Spine', (0, 0, 1.09), (0, 0, 1.21), DELANTE),
         ('Spine2', 'Spine1', (0, 0, 1.21), (0, 0, 1.37), DELANTE),
         ('Neck', 'Spine2', (0, 0, 1.37), (0, -0.005, 1.45), DELANTE),
         ('Head', 'Neck', (0, -0.005, 1.45), (0, -0.005, 1.75), DELANTE),
         # El bombín: hijo de la cabeza, con pivote en el centro de su base. Acompaña al andar con un poco de
         # retraso y sale volando en las muertes (animaciones.py). El ragdoll no lo usa: lleva la malla Sombrero suelta.
         ('Hat', 'Head', SOMBRERO_PIVOTE, SOMBRERO_PIVOTE + Vector((0, 0, 0.2)), DELANTE)]
    for lado, L in ((1, 'Left'), (-1, 'Right')):
        s, d = hombro(lado), dir_brazo(lado)
        codo = s + d * LARGOS_BRAZO[0]
        muneca = codo + d * LARGOS_BRAZO[1]
        x = CADERA_X * lado
        h += [(L + 'Shoulder', 'Spine2', (0.035 * lado, 0, 1.32), s, DELANTE),
              (L + 'Arm', L + 'Shoulder', s, codo, DELANTE),
              (L + 'ForeArm', L + 'Arm', codo, muneca, DELANTE),
              (L + 'Hand', L + 'ForeArm', muneca, muneca + d * LARGOS_BRAZO[2], DELANTE),
              (L + 'UpLeg', 'Hips', (x, 0, 0.83), (x, -0.015, 0.47), DELANTE),
              (L + 'Leg', L + 'UpLeg', (x, -0.015, 0.47), (x, 0, 0.105), DELANTE),
              (L + 'Foot', L + 'Leg', (x, 0, 0.105), (x, -0.13, 0.035), Z),
              (L + 'ToeBase', L + 'Foot', (x, -0.13, 0.035), (x, -0.225, 0.035), Z)]
    return h


def esqueleto():
    datos = bpy.data.armatures.new('Armature')
    rig = bpy.data.objects.new('Armature', datos)
    bpy.context.scene.collection.objects.link(rig)
    _activar(rig)
    bpy.ops.object.mode_set(mode='EDIT')
    for nombre, padre, cabeza, cola, eje in huesos():
        b = datos.edit_bones.new(nombre)
        b.head, b.tail = Vector(cabeza), Vector(cola)
        b.align_roll(eje)
        if padre:
            b.parent = datos.edit_bones[padre]
            b.use_connect = (b.parent.tail - b.head).length < 1e-6
    bpy.ops.object.mode_set(mode='OBJECT')
    datos.display_type = 'STICK'
    for p in rig.pose.bones:
        p.rotation_mode = 'XYZ'
    return rig


# ------------------------------------------------------------------------------------------- Mallas
def mezcla(x, puntos):
    """Pesos repartidos entre huesos según x: puntos = [(x0, hueso0), (x1, hueso1), ...] en orden."""
    if (puntos[-1][0] - puntos[0][0]) < 0:
        puntos = list(reversed(puntos))
    if x <= puntos[0][0]:
        return {puntos[0][1]: 1.0}
    for (xa, ha), (xb, hb) in zip(puntos, puntos[1:]):
        if x <= xb:
            k = (x - xa) / max(xb - xa, 1e-9)
            return {ha: 1.0} if ha == hb else {ha: 1 - k, hb: k}
    return {puntos[-1][1]: 1.0}


def elipse(c, u, v, ru, rv, n, fase=None):
    """n puntos de una elipse; por defecto con una cara (no un vértice) centrada en +v. El radio se agranda
    un poco con pocos lados para que el volumen no encoja de un LOD al siguiente."""
    fase = math.pi / 2 + math.pi / n if fase is None else fase
    k = 1 + (1 / math.cos(math.pi / n) - 1) * 0.5
    return [c + u * (ru * k * math.cos(fase + 2 * math.pi * i / n)) + v * (rv * k * math.sin(fase + 2 * math.pi * i / n))
            for i in range(n)]


def rect(c, u, v, a, b, ch=0.0):
    """Rectángulo de semilados a (en u) y b (en v), con las esquinas achaflanadas ch (0 = 4 puntos)."""
    if ch <= 0:
        q = [(a, b), (-a, b), (-a, -b), (a, -b)]
    else:
        q = [(a, b - ch), (a - ch, b), (-a + ch, b), (-a, b - ch), (-a, -b + ch), (-a + ch, -b), (a - ch, -b), (a, -b + ch)]
    return [c + u * x + v * y for x, y in q]


class Malla:
    """Geometría acumulada de un nivel: piezas cerradas (o calcomanías de una cara) con un color por cara y
    pesos por vértice. Al final se convierte en un objeto con UV a la paleta y grupos de vértices."""

    def __init__(self):
        self.v, self.w, self.f, self.c, self.piezas = [], [], [], [], []

    def loft(self, anillos, colores, pesos, tapas=(True, True), color_tapas=(None, None), calcomania=False):
        """Une anillos sucesivos (todos con n puntos, o 1 = punta) con caras. colores: uno, una lista (uno por
        tramo) o una función (centro de la cara) -> color. pesos: un dict, o uno por anillo."""
        f0 = len(self.f)
        ids = []
        for k, anillo in enumerate(anillos):
            ids.append(list(range(len(self.v), len(self.v) + len(anillo))))
            self.v.extend(Vector(p) for p in anillo)
            self.w.extend([pesos[k] if isinstance(pesos, list) else pesos] * len(anillo))

        def color(k, cara):
            if callable(colores):
                return colores(sum((self.v[i] for i in cara), Vector()) / len(cara))
            if isinstance(colores, str):
                return colores
            return colores[max(0, min(k, len(colores) - 1))]

        for k in range(len(ids) - 1):
            a, b = ids[k], ids[k + 1]
            n = max(len(a), len(b))
            for j in range(n):
                jj = (j + 1) % n
                if len(a) == 1:
                    cara = (a[0], b[jj], b[j])
                elif len(b) == 1:
                    cara = (a[j], a[jj], b[0])
                else:
                    cara = (a[j], a[jj], b[jj], b[j])
                self.f.append(cara)
                self.c.append(color(k, cara))
        for extremo, cara, ct, k in ((0, tuple(reversed(ids[0])), color_tapas[0], 0),
                                     (1, tuple(ids[-1]), color_tapas[1], len(ids) - 2)):
            if tapas[extremo] and len(cara) > 2:
                self.f.append(cara)
                self.c.append(ct or color(k, cara))
        self.piezas.append((f0, len(self.f), calcomania))

    def caja(self, c, eje, u, largo, a, b, color, pesos, ch=0.0):
        """Caja a lo largo de eje (u y eje x u, los otros dos lados); con ch > 0, todas sus aristas achaflanadas."""
        eje, u = eje.normalized(), u.normalized()
        v = eje.cross(u).normalized()
        h = largo / 2
        if ch > 0:
            secciones = [(-h, a - ch, b - ch, ch * 0.5), (-h + ch, a, b, ch), (h - ch, a, b, ch), (h, a - ch, b - ch, ch * 0.5)]
        else:
            secciones = [(-h, a, b, 0), (h, a, b, 0)]
        self.loft([rect(c + eje * t, u, v, sa, sb, sc) for t, sa, sb, sc in secciones], color, pesos)

    def objeto(self, nombre):
        me = bpy.data.meshes.new(nombre)
        me.from_pydata([p[:] for p in self.v], [], self.f)
        me.update()
        o = bpy.data.objects.new(nombre, me)
        bpy.context.scene.collection.objects.link(o)
        me.materials.append(E.material())
        bm = bmesh.new()
        bm.from_mesh(me)
        bm.faces.ensure_lookup_table()
        for f0, f1, calcomania in self.piezas:
            caras = [bm.faces[i] for i in range(f0, f1)]
            if calcomania:  # de una cara: mira hacia delante
                bm.normal_update()
                bmesh.ops.reverse_faces(bm, faces=[c for c in caras if c.normal.y > 0])
            else:
                bmesh.ops.recalc_face_normals(bm, faces=caras)
        uv = bm.loops.layers.uv.new('UVMap')
        for cara in bm.faces:
            for l in cara.loops:  # degradado de la paleta repartido por la altura del personaje
                l[uv].uv = E.uv_celda(self.c[cara.index], l.vert.co.z / ALTO)
        bm.to_mesh(me)
        bm.free()
        grupos = {}
        for i, pesos in enumerate(self.w):
            total = sum(pesos.values())
            for hueso, peso in pesos.items():
                if hueso not in grupos:
                    grupos[hueso] = o.vertex_groups.new(name=hueso)
                grupos[hueso].add([i], peso / total, 'REPLACE')
        return o


# Torso (chaqueta): por anillo (z, semiancho, semifondo, desplazamiento hacia atrás). Lleva una barriguita.
TORSO = {
    0: (10, [(0.755, .196, .140, 0), (0.770, .207, .148, 0), (0.86, .200, .143, 0), (0.97, .192, .146, -.008),
             (1.09, .205, .150, -.010), (1.21, .222, .150, -.004), (1.30, .235, .142, 0), (1.355, .215, .125, .002),
             (1.39, .150, .100, .004), (1.405, .085, .075, .004)]),
    1: (8, [(0.765, .207, .148, 0), (0.97, .194, .146, -.008), (1.21, .222, .150, -.004), (1.30, .235, .142, 0),
            (1.36, .205, .120, .002), (1.405, .090, .078, .004)]),
    2: (6, [(0.765, .212, .150, 0), (1.30, .238, .145, 0), (1.40, .100, .080, .004)]),
}
COLUMNA = [(0.90, 'Hips'), (1.03, 'Spine'), (1.15, 'Spine1'), (1.27, 'Spine2')]

CABEZA = {  # (z, semiancho, semifondo, desplazamiento): hasta el ala del bombín; el cráneo solo en el muerto
    0: (10, [(1.43, .075, .080, -.020), (1.455, .103, .112, -.012), (1.51, .117, .126, -.008),
             (1.575, .121, .130, -.004), (1.635, .118, .127, 0)]),
    1: (8, [(1.43, .080, .085, -.018), (1.48, .112, .121, -.010), (1.575, .121, .130, -.004), (1.635, .118, .127, 0)]),
    2: (6, [(1.41, .090, .100, -.015), (1.50, .118, .128, -.008), (1.635, .118, .127, 0)]),
}
CRANEO = [(1.69, .103, .112, .004), (1.73, .065, .072, .006)]
CORONILLA = 1.745

B = BOMBIN
SOMBRERO = {  # torno: (radio, z, color del tramo siguiente); un 30 % más grande que uno de verdad
    0: (12, [(.122, 1.618, B), (.188, 1.606, B), (.197, 1.619, B), (.190, 1.631, B), (.137, 1.629, CINTA),
             (.131, 1.668, B), (.127, 1.705, B), (.117, 1.752, B), (.095, 1.788, B), (.058, 1.810, B), (0, 1.818, B)], True),
    1: (10, [(.122, 1.618, B), (.192, 1.608, B), (.195, 1.626, B), (.136, 1.630, CINTA), (.131, 1.668, B),
             (.124, 1.725, B), (.096, 1.785, B), (0, 1.816, B)], True),
    2: (8, [(.195, 1.612, B), (.195, 1.628, B), (.132, 1.632, B), (.120, 1.745, B), (0, 1.815, B)], False),
}
SOMBRERO_FONDO = 1.07   # algo ovalado, como la cabeza
SOMBRERO_PIVOTE = Vector((0, 0.006, 1.618))   # centro de la base del bombín (cabeza del hueso Hat)

PIERNA = {  # (z, radio); el bajo del pantalón tapa el empeine del zapato
    0: (8, [(0.86, .088), (0.76, .097), (0.62, .091), (0.47, .079), (0.30, .072), (0.15, .076), (0.10, .079), (0.09, .064)], (False, True)),
    1: (6, [(0.86, .088), (0.70, .095), (0.47, .079), (0.15, .076), (0.092, .078)], (False, True)),
    2: (4, [(0.82, .092), (0.47, .082), (0.095, .080)], (False, False)),
}
RODILLA = [(0.56, 'UpLeg'), (0.40, 'Leg')]

ZAPATO_SECCIONES = {  # (y, semiancho, alto): del talón a la puntera; un 25 % más grandes
    0: [(0.075, .040, .070), (0.055, .050, .088), (-0.10, .058, .084), (-0.18, .057, .062), (-0.225, .050, .050), (-0.24, .036, .038)],
    1: [(0.07, .048, .086), (-0.05, .056, .086), (-0.17, .057, .062), (-0.235, .045, .045)],
    2: [(0.07, .050, .088), (-0.235, .052, .055)],
}

BRAZO = {  # (t a lo largo del brazo desde el hombro, radio), colores por tramo
    0: (8, [(-0.05, .052), (0.0, .063), (0.14, .065), (0.28, .058), (0.42, .054), (0.515, .060), (0.525, .046), (0.555, .045)],
        [TRAJE] * 6 + [CAMISA], (False, True)),
    1: (6, [(-0.04, .056), (0.28, .058), (0.515, .058), (0.525, .046), (0.55, .045)], [TRAJE] * 3 + [CAMISA], (False, True)),
    2: (4, [(-0.03, .062), (0.53, .056), (0.67, .046)], [TRAJE, PIEL], (False, False)),
}
CODO = [(0.22, 'Arm'), (0.34, 'ForeArm'), (0.50, 'ForeArm'), (0.56, 'Hand')]


def _interpolar(anillos, z):
    """Parámetros (semiancho, semifondo, desplazamiento) de una pieza de anillos a la altura z."""
    if z <= anillos[0][0]:
        return anillos[0][1:]
    for a, b in zip(anillos, anillos[1:]):
        if z <= b[0]:
            k = (z - a[0]) / max(b[0] - a[0], 1e-9)
            return tuple(p + (q - p) * k for p, q in zip(a[1:], b[1:]))
    return anillos[-1][1:]


def superficie(lados, anillos, x, z):
    """y de la cara de delante de una pieza de anillos (torso, cabeza) en (x, z): para pegarle cosas encima."""
    rx, ry, yo = _interpolar(anillos, z)
    pts = elipse(Vector((0, yo, z)), X, DELANTE, rx, ry, lados)
    mejor = None
    for a, b in zip(pts, pts[1:] + pts[:1]):
        if (a.x - x) * (b.x - x) <= 0 and abs(a.x - b.x) > 1e-9:
            y = a.y + (b.y - a.y) * (x - a.x) / (b.x - a.x)
            mejor = y if mejor is None else min(mejor, y)
    return mejor


def torso(m, d):
    lados, anillos = TORSO[d]
    tapa_abajo = d < 2  # en el LOD lejano no se ve desde abajo
    m.loft([elipse(Vector((0, yo, z)), X, DELANTE, rx, ry, lados) for z, rx, ry, yo in anillos], TRAJE,
           [mezcla(z, COLUMNA) if z < 1.38 else {'Spine2': 0.6, 'Neck': 0.4} for z, *_ in anillos], tapas=(tapa_abajo, True))
    if d < 2:  # pantalón bajo la chaqueta: cierra la entrepierna
        n = TORSO[d][0]
        m.loft([elipse(Vector((0, 0, z)), X, DELANTE, rx, ry, n) for z, rx, ry in ((0.69, .155, .110), (0.71, .172, .122), (0.80, .182, .128))],
               TRAJE, {'Hips': 1.0}, tapas=(True, False))


def pechera(m, d):
    """Camisa en uve, corbata, solapas y botones, pegados al pecho."""
    lados, anillos = TORSO[d]

    def sup(x, z):
        return superficie(lados, anillos, x, z)

    arriba, abajo = 1.395, 1.10
    pesos = {'Spine2': 1.0}
    if d == 2:  # calcomanías de un triángulo
        for color, ancho, fuera, punta in ((CAMISA, 0.062, 0.004, 1.15), (CORBATA, 0.022, 0.008, 1.17)):
            pts = [Vector((x, sup(x, z) - fuera, z)) for x, z in ((-ancho, arriba), (ancho, arriba), (0, punta))]
            m.loft([pts], color, pesos, tapas=(True, False), calcomania=True)
        return
    zs = [arriba, 1.355, 1.30, 1.21, abajo] if d == 0 else [arriba, abajo]

    def media(z):
        return 0.07 * (z - abajo) / (arriba - abajo) + 0.003

    def barra(x0, x1, z, fuera, grosor=0.012):
        return [Vector((x0, sup(x0, z) - fuera, z)), Vector((x1, sup(x1, z) - fuera, z)),
                Vector((x1, sup(x1, z) + grosor, z)), Vector((x0, sup(x0, z) + grosor, z))]

    m.loft([barra(-media(z), media(z), z, 0.005) for z in zs], CAMISA, pesos)
    corbata = [(1.395, .022), (1.36, .017), (1.355, .016), (1.15, .030), (1.115, .002)] if d == 0 else \
        [(1.39, .02), (1.15, .03), (1.115, .002)]
    m.loft([[p + DELANTE * 0.012 for p in barra(-a, a, z, 0.006, 0.006)] for z, a in corbata], CORBATA, pesos)
    if d == 0:
        for lado in (1, -1):
            m.loft([barra(lado * media(z), lado * (media(z) + 0.012 + 0.024 * (z - abajo) / (arriba - abajo)), z, 0.004)
                    for z in zs], SOLAPA, pesos)
        for z in (1.025, 0.92):
            c = Vector((0, sup(0, z) - 0.002, z))
            m.caja(c, DELANTE, X, 0.012, 0.013, 0.013, BOTON, {'Spine': 0.5, 'Hips': 0.5} if z < 1 else {'Spine': 1.0})


def cuello(m, d):
    if d == 2:
        return
    n = (8, 6)[d]
    if d == 0:  # en el LOD1 el cuello de la camisa basta
        m.loft([elipse(Vector((0, -0.004, z)), X, DELANTE, 0.056, 0.056, n) for z in (1.36, 1.47)], PIEL,
               [{'Spine2': 0.3, 'Neck': 0.7}, {'Neck': 0.4, 'Head': 0.6}], tapas=(False, False))
    cuellos = [(1.375, .082, .078), (1.43, .072, .070), (1.43, .060, .058)] if d == 0 else [(1.375, .082, .078), (1.425, .072, .070)]
    m.loft([elipse(Vector((0, -0.004, z)), X, DELANTE, rx, ry, n) for z, rx, ry in cuellos], CAMISA,
           {'Spine2': 0.5, 'Neck': 0.5}, tapas=(False, False))


def cabeza(m, d, craneo):
    """La cabeza hasta la coronilla. Los vivos también la llevan (en las muertes el bombín sale volando): entera en
    el LOD0 (o con craneo, el muerto); en los otros, una punta baja sobre el último anillo, que cuesta 2 triángulos."""
    lados, anillos = CABEZA[d]
    completa = craneo or d == 0
    anillos = list(anillos) + (CRANEO if completa else [])

    def color(c):
        if c.z > 1.645:
            return PELO  # coronilla
        detras = c.y > 0.035
        patilla = abs(c.x) > 0.095 and c.y > -0.025 and c.z > 1.53
        return PELO if c.z > 1.47 and (detras or patilla) else PIEL

    secciones = [elipse(Vector((0, yo, z)), X, DELANTE, rx, ry, lados) for z, rx, ry, yo in anillos]
    secciones.append([Vector((0, 0.006, CORONILLA if completa else CORONILLA - 0.02))])
    m.loft(secciones, color, [mezcla(z, [(1.44, 'Neck'), (1.47, 'Head')]) for z, *_ in anillos] + [{'Head': 1.0}],
           tapas=(d < 2, False), color_tapas=(PIEL, PELO))


def cara(m, d):
    """Nariz, bigote, orejas y ojos: lo que da carácter de cerca. Lejos no queda nada."""
    if d == 2:
        return
    lados, anillos = CABEZA[d]

    def sup(x, z):
        return superficie(lados, anillos, x, z)

    cab = {'Head': 1.0}
    # Nariz de patata.
    s = sup(0, 1.545)
    if d == 0:
        m.loft([rect(Vector((0, y, z)), X, Z, a, b, 0) for y, z, a, b in
                ((s + 0.012, 1.548, .020, .030), (s - 0.022, 1.538, .021, .026), (s - 0.031, 1.534, .014, .017))], PIEL, cab)
    else:
        m.caja(Vector((0, s - 0.012, 1.54)), DELANTE, X, 0.04, 0.019, 0.025, PIEL, cab)
    # Bigote poblado en dos mitades caídas: se lee de lejos como una raya oscura.
    s = sup(0, 1.503)
    mitades = (1, -1) if d == 0 else (1,)
    for lado in mitades:
        if d == 0:
            puntos = [(0.0, 1.507, .016), (0.035 * lado, 1.502, .015), (0.064 * lado, 1.488, .006)]
        else:
            puntos = [(-0.062, 1.49, .007), (0.0, 1.505, .016), (0.062, 1.49, .007)]
        secciones = []
        for x, z, alto in puntos:
            y = sup(x, z) - 0.008 if abs(x) < 0.09 else s
            secciones.append(rect(Vector((x, y, z)), Y, Z, 0.011, alto, 0))
        m.loft(secciones, PELO, cab)
    if d == 0:
        for lado in (1, -1):
            m.caja(Vector((0.121 * lado, 0.012, 1.56)), Z, X, 0.064, 0.014, 0.022, PIEL, cab)       # oreja
            z = 1.578
            m.caja(Vector((0.043 * lado, sup(0.043 * lado, z) + 0.001, z)), DELANTE, X, 0.012, 0.011, 0.016, OJO, cab)


def sombrero(m, d):
    lados, perfil, tapa = SOMBRERO[d]
    secciones = []
    for r, z, _ in perfil:
        if r <= 1e-6:
            secciones.append([Vector((0, 0.006, z))])
            continue
        anillo = []
        for p in elipse(Vector((0, 0.006, z)), X, DELANTE, r, r * SOMBRERO_FONDO, lados, fase=math.pi / lados):
            if r > 0.15:  # el ala se curva hacia arriba por los lados
                q = (p.x / r) ** 2
                p = p + Z * (0.022 * q - 0.004 * (1 - q))
            anillo.append(p)
        secciones.append(anillo)
    m.loft(secciones, [c for _, _, c in perfil[:-1]], {'Hat': 1.0}, tapas=(tapa, False), color_tapas=(CINTA, None))


def pierna(m, d, lado):
    n, anillos, tapas = PIERNA[d]
    L = 'Left' if lado > 0 else 'Right'

    def centro(z):  # la rodilla un poco adelantada, como el hueso
        k = (z - 0.47) / (0.83 - 0.47) if z > 0.47 else (z - 0.47) / (0.105 - 0.47)
        return Vector((CADERA_X * lado, -0.015 * (1 - min(1.0, max(0.0, k))), z))

    m.loft([elipse(centro(z), X, DELANTE, r, r * 1.05, n) for z, r in anillos], TRAJE,
           [{L + h: p for h, p in mezcla(z, RODILLA).items()} for z, _ in anillos], tapas=tapas)


def zapato(m, d, lado):
    L = 'Left' if lado > 0 else 'Right'
    secciones = ZAPATO_SECCIONES[d]
    anillos, pesos = [], []
    for y, a, h in secciones:
        x = CADERA_X * lado + 0.012 * lado * max(0.0, -y) / 0.24  # la puntera algo abierta
        c = Vector((x, y, 0))
        if d == 0:
            cb, ct = 0.010, min(0.03, h * 0.4)
            q = [(a, cb), (a, h - ct), (a - ct, h), (-a + ct, h), (-a, h - ct), (-a, cb), (-a + cb, 0), (a - cb, 0)]
        else:
            q = [(a, 0), (a, h), (-a, h), (-a, 0)]
        anillos.append([c + X * px + Z * pz for px, pz in q])
        pesos.append({L + h_: p for h_, p in mezcla(y, [(-0.10, 'Foot'), (-0.18, 'ToeBase')]).items()})
    if d == 2:  # caja: sin la cara de abajo
        m.loft(anillos, ZAPATO, pesos)
        f0, f1, _ = m.piezas[-1]
        abajo = [i for i in range(f0, f1) if all(m.v[k].z < 1e-4 for k in m.f[i])]
        for i in reversed(abajo):
            del m.f[i], m.c[i]
        m.piezas[-1] = (f0, f1 - len(abajo), False)
    else:
        m.loft(anillos, ZAPATO, pesos)


def brazo(m, d, lado):
    n, anillos, colores, tapas = BRAZO[d]
    L = 'Left' if lado > 0 else 'Right'
    s, dd, p = hombro(lado), dir_brazo(lado), perp_brazo(lado)
    m.loft([elipse(s + dd * t, DELANTE, p, r, r, n, fase=math.pi / n) for t, r in anillos], colores,
           [{L + h: w for h, w in mezcla(t, CODO).items()} for t, _ in anillos], tapas=tapas)


def mano(m, d, lado):
    """Manopla (un 25 % más grande, sin dedos sueltos) con pulgar en el LOD0."""
    if d == 2:
        return
    L = 'Left' if lado > 0 else 'Right'
    s, dd, p = hombro(lado), dir_brazo(lado), perp_brazo(lado)
    muneca = s + dd * (LARGOS_BRAZO[0] + LARGOS_BRAZO[1])
    pesos = {L + 'Hand': 1.0}
    if d == 0:
        m.caja(muneca + dd * 0.068, dd, DELANTE, 0.13, 0.048, 0.026, PIEL, pesos, ch=0.012)
        eje = (dd + DELANTE * 0.9).normalized()
        m.caja(muneca + dd * 0.035 + DELANTE * 0.045 - p * 0.004, eje, p, 0.07, 0.016, 0.016, PIEL, pesos)
    else:
        m.caja(muneca + dd * 0.066, dd, DELANTE, 0.125, 0.046, 0.025, PIEL, pesos)


def malla(d, variante, nombre):
    """variante: 'vivo' (con bombín y sin cráneo), 'muerto' (cabeza descubierta) o 'sombrero' (solo el bombín)."""
    m = Malla()
    if variante != 'sombrero':
        torso(m, d)
        pechera(m, d)
        cuello(m, d)
        cabeza(m, d, craneo=variante == 'muerto')
        cara(m, d)
        for lado in (1, -1):
            pierna(m, d, lado)
            zapato(m, d, lado)
            brazo(m, d, lado)
            mano(m, d, lado)
    if variante != 'muerto':
        sombrero(m, d)
    o = m.objeto(nombre)
    E.normales(o, ANGULO[d])
    t = E.triangulos(o)
    if variante == 'vivo':
        tope = E.PRESUPUESTO['peaton'][d]
        print(f'peaton: {nombre} {t} triángulos (tope {tope}), {len(o.data.vertices)} vértices')
        assert t <= tope, f'{nombre}: {t} triángulos, se pasa del tope de la guía ({tope})'
    else:
        print(f'peaton: {nombre} {t} triángulos')
    return o


def atar(o, rig):
    o.parent = rig
    o.modifiers.new('Esqueleto', 'ARMATURE').object = rig


def construir():
    """Escena limpia con el esqueleto y las cinco mallas atadas, en pose de reposo."""
    E.limpiar()
    sc = bpy.context.scene
    sc.render.fps = FPS
    rig = esqueleto()
    mallas = [malla(0, 'vivo', 'Cerca'), malla(1, 'vivo', 'Medio'), malla(2, 'vivo', 'Lejos'),
              malla(0, 'muerto', 'Muerto'), malla(0, 'sombrero', 'Sombrero')]
    for o in mallas:
        atar(o, rig)
    return rig, mallas


# ---------------------------------------------------------------------------------------- Animación
def accion(rig, nombre):
    a = bpy.data.actions.new(nombre)
    rig.animation_data_create()
    rig.animation_data.action = a
    for p in rig.pose.bones:
        p.rotation_mode = 'XYZ'
        p.rotation_euler = (0, 0, 0)
        p.location = (0, 0, 0)
    return a


def clave(rig, f, giros, raiz=None):
    """Claves en el fotograma f. giros: {hueso: (x, y, z) en grados, sobre la pose de reposo}. raiz: desplazamiento
    de la cadera en metros de mundo (x, y, z); -y es hacia delante."""
    for nombre, g in giros.items():
        p = rig.pose.bones[nombre]
        p.rotation_euler = tuple(math.radians(a) for a in g)
        p.keyframe_insert('rotation_euler', frame=f)
    if raiz is not None:
        dx, dy, dz = raiz
        h = rig.pose.bones['Hips']
        h.location = (dx, dz, -dy)  # ejes locales de Hips: x = x, y = arriba, z = delante (-y)
        h.keyframe_insert('location', frame=f)


# ----------------------------------------------------------------------------------------- Exportar
def _exportar(objs, rig, accion_, fin, ruta):
    sc = bpy.context.scene
    rig.animation_data.action = accion_
    sc.frame_start, sc.frame_end = 0, fin
    sc.frame_set(0)
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = rig
    os.makedirs(os.path.dirname(ruta), exist_ok=True)
    # Sin bake_space_transform (estilo.exportar lo usa en piezas sin huesos): con esqueleto rompe la animación.
    bpy.ops.export_scene.fbx(filepath=ruta, use_selection=True, object_types={'ARMATURE', 'MESH'}, add_leaf_bones=False,
                             bake_anim=True, bake_anim_use_all_actions=False, bake_anim_use_nla_strips=False,
                             bake_anim_simplify_factor=0.0, mesh_smooth_type='OFF', use_armature_deform_only=False,
                             apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y', path_mode='STRIP',
                             use_mesh_modifiers=False, use_tspace=False, colors_type='NONE')
    print('peaton: exportado', ruta)


def exportar_modelo(rig, mallas, andar, fin):
    _exportar([rig] + mallas, rig, andar, fin, os.path.join(CARPETA, 'Peaton.fbx'))


def exportar_clip(rig, accion_, fin, nombre):
    _exportar([rig], rig, accion_, fin, os.path.join(CARPETA, nombre + '.fbx'))


# ----------------------------------------------------------------------------------- Vistas previas
def _copia(o, nombre):
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(o.evaluated_get(dg), depsgraph=dg)
    me.transform(o.matrix_world)
    c = bpy.data.objects.new(nombre, me)
    bpy.context.scene.collection.objects.link(c)
    return c


def foto(grupos, ruta, direccion, alto_px=720, separacion=0.75):
    """Render Workbench con la paleta: cada grupo de objetos (estáticos) en su sitio de una fila."""
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_WORKBENCH'
    sc.display.shading.light = 'STUDIO'
    sc.display.shading.color_type = 'TEXTURE'
    sc.display.shading.show_cavity = True
    sc.display.shading.show_shadows = True
    for im in bpy.data.images:  # el alfa del atlas es el acabado, no transparencia
        im.alpha_mode = 'NONE'
    sc.render.resolution_x, sc.render.resolution_y = int(alto_px * max(1.2, 0.55 * len(grupos))), alto_px
    if sc.world is None:
        sc.world = bpy.data.worlds.new('Fondo')
    sc.world.color = (0.62, 0.58, 0.54)
    for i, grupo in enumerate(grupos):
        for o in grupo:
            o.location.x += (i - (len(grupos) - 1) / 2) * separacion
    bpy.context.view_layer.update()
    objs = [o for g in grupos for o in g]
    ocultos = [o for o in sc.objects if o.type == 'MESH' and o not in objs and not o.hide_render]
    for o in ocultos:  # solo salen las copias (las mallas del rig se quedan en el centro)
        o.hide_render = True
    puntos = [o.matrix_world @ Vector(c) for o in objs for c in o.bound_box]
    centro = sum(puntos, Vector()) / len(puntos)
    radio = max((p - centro).length for p in puntos)
    cam = bpy.data.objects.new('Camara', bpy.data.cameras.new('Camara'))
    sc.collection.objects.link(cam)
    sc.camera = cam
    d = Vector(direccion).normalized()
    cam.location = centro + d * radio * 4.2
    cam.data.lens = 60
    cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = ruta
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam)
    for o in ocultos:
        o.hide_render = False
    print('peaton: vista previa', ruta)


def vista_reposo(rig, mallas):
    """peaton_blender.png: los tres LOD y el muerto en la pose de reposo."""
    sc = bpy.context.scene
    if rig.animation_data:
        rig.animation_data.action = None
    for p in rig.pose.bones:
        p.rotation_quaternion = (1, 0, 0, 0)
        p.rotation_euler = (0, 0, 0)
        p.location = (0, 0, 0)
    sc.frame_set(0)
    copias = [[_copia(o, o.name + '_r')] for n in NIVELES + ('Muerto',) for o in mallas if o.name == n]
    foto(copias, os.path.join(DOCS, 'peaton_blender.png'), (0.35, -1.0, 0.3))
    for grupo in copias:
        for c in grupo:
            bpy.data.objects.remove(c)


def _activar(o):
    bpy.ops.object.select_all(action='DESELECT')
    o.select_set(True)
    bpy.context.view_layer.objects.active = o


def main():
    """El modelo con todas sus animaciones: las hace animaciones.py (B2)."""
    import animaciones
    animaciones.main()


if __name__ == '__main__':
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    main()
