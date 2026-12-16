"""La mano de la Muerte en primera persona (tarea B3), con el estilo de Docs/GuiaDeEstilo.md.

Uso (sin abrir Blender):
    blender -b -P Tools/Blender/create_death_arm.py -- [carpeta_de_vistas_previas]

Escribe Assets/_Project/Resources/DeathArm/DeathArm.fbx (malla + esqueleto + animaciones), que carga
DeathArmView.cs, y, si se da una carpeta, vistas previas en PNG.

Brazo derecho de hueso estilizado: cúbito y radio gruesos, carpo de guijarros, metacarpos y falanges marcadas
con las puntas mojadas en tinta, un anillo de oro con una brasa, y una manga de tela pesada que cae en cuatro
pliegues grandes, con ribete de oro viejo y el bajo empapado de tinta que gotea. Todo sale del atlas de paleta
(estilo.py): UV a la celda del color, color de vértice r = oclusión y g = brilla (el hueso: DeathArmView lo
enciende al recoger almas). Unity le pone el material de la Muerte (paleta con contorno de tinta).

Cada pieza va pegada al 100 % a un hueso (piel rígida). Nombres de huesos que usa el código: Arm, Hand,
Index1..3, Middle1..3, Ring1..3, Pinky1..3, Thumb1..2 (DeathArmView orienta el brazo con Arm, Hand, Index1 y
Thumb1 y mide la punta del dedo con Index2 e Index3).

Convención en Blender: el brazo apunta a +Y, arriba es +Z, el pulgar queda a -X (mano derecha, palma abajo).

Animaciones (30 fps), cada una como toma del FBX:
  - Idle  (0-90, bucle): respira, la muñeca cede tarde y los dedos ondulan de meñique a índice.
  - Walk  (0-30, bucle de una zancada = dos pasos): el brazo cae en cada paso, se mece y la mano llega tarde.
  - Touch (0-21): anticipación (recoge, cierra el puño y amartilla el índice), golpe seco con el índice,
    contacto en CONTACT_FRAME, rebote, pausa y vuelta con un pequeño sobrepaso. DeathArmView mata al peatón
    en ContactTime = CONTACT_FRAME / 30 y empieza a soltar el estirón en HOLD_END.
"""

import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import estilo as E  # noqa: E402

FPS = 30
IDLE_END = 90
WALK_END = 30
TOUCH_END = 21
CONTACT_FRAME = 9   # = DeathArmView.ContactTime * 30
HOLD_END = 13       # = DeathArmView.HoldEnd * 30

HUESO, HUESO_CALIDO, HUESO_APAGADO = 'hueso', 'hueso_calido', 'hueso_apagado'
TINTA, ORO, ORO_VIEJO, BRASA = 'tinta', 'oro', 'oro_viejo', 'brasa'
TELA, TELA_LUZ = 'tela_muerte', 'tela_muerte_luz'

# Colores que se encienden (color de vértice g = 1) cuando DeathArmView hace brillar la mano.
BRILLAN_MANO = {HUESO, HUESO_CALIDO, HUESO_APAGADO, BRASA}


# =========================================================================================== constructor
def marco(eje, lado=Vector((1, 0, 0))):
    """Base ortonormal (lado, arriba) perpendicular a eje; arriba = eje x lado (las caras salen hacia fuera)."""
    eje = Vector(eje).normalized()
    lado = Vector(lado) - eje * Vector(lado).dot(eje)
    if lado.length < 1e-6:
        lado = eje.orthogonal()
    lado.normalize()
    return lado, eje.cross(lado)


def euler(grados):
    """Giro en grados: primero X, luego Y, luego Z."""
    return Matrix.Rotation(math.radians(grados[2]), 4, 'Z') @ Matrix.Rotation(math.radians(grados[1]), 4, 'Y') \
        @ Matrix.Rotation(math.radians(grados[0]), 4, 'X')


class Constructor:
    """Va sumando piezas (cada una un objeto con su color, degradado, oclusión y aristas vivas) y al final
    las une en uno con normales ponderadas. Con hueso puesto, las piezas nuevas van pegadas a ese hueso."""

    def __init__(self, brillan=(), angulo=50):
        self.objs = []
        self.hueso = None
        self.brillan = set(brillan)
        self.angulo = angulo

    # ------------------------------------------------------------------------------------- núcleo
    def meter(self, bm, color, t=None, r=1.0, angulo=None, recalcular=True):
        """color: nombre o {cara: nombre}; t: {vértice: 0..1} o None (por altura); r: oclusión (número o dict)."""
        if recalcular:
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        uv, col = E._capas(bm)
        zs = [v.co.z for v in bm.verts]
        zmin, alto = min(zs), max(max(zs) - min(zs), 1e-4)
        for f in bm.faces:
            nombre = color.get(f, next(iter(color.values()))) if isinstance(color, dict) else color
            g = 1.0 if nombre in self.brillan else 0.0
            f.smooth = True
            for l in f.loops:
                tt = t.get(l.vert, 1.0) if isinstance(t, dict) else (l.vert.co.z - zmin) / alto
                rr = r.get(l.vert, 1.0) if isinstance(r, dict) else r
                l[uv].uv = E.uv_celda(nombre, tt)
                l[col] = (rr, g, 0.0, 1.0)
        limite = math.radians(self.angulo if angulo is None else angulo)
        for e in bm.edges:
            if len(e.link_faces) == 2 and e.calc_face_angle(0) > limite:
                e.smooth = False
        o = E._objeto('pieza', bm)
        if self.hueso:
            o.vertex_groups.new(name=self.hueso).add(range(len(o.data.vertices)), 1.0, 'REPLACE')
        self.objs.append(o)
        return o

    def rejilla(self, filas, colores, ts=None, rs=None, tapas=True, angulo=None, recalcular=True):
        """Une filas de puntos en un tubo. Una fila de un solo punto es una punta. colores[k] pinta el tramo entre
        la fila k y la k+1 (o es un callable(k, i) por cara). ts y rs: degradado y oclusión por fila."""
        bm = bmesh.new()
        hechas = [[bm.verts.new(p) for p in fila] for fila in filas]
        color_de, t_de, r_de = {}, {}, {}
        for k, fila in enumerate(hechas):
            for v in fila:
                t_de[v] = ts[k] if ts else k / max(len(hechas) - 1, 1)
                r_de[v] = rs[k] if rs else 1.0
        for k, (a, b) in enumerate(zip(hechas, hechas[1:])):
            n = max(len(a), len(b))
            for i in range(n):
                j = (i + 1) % n
                if len(a) == 1:
                    f = bm.faces.new((a[0], b[j], b[i]))
                elif len(b) == 1:
                    f = bm.faces.new((a[i], a[j], b[0]))
                else:
                    f = bm.faces.new((a[i], a[j], b[j], b[i]))
                color_de[f] = colores(k, i) if callable(colores) else colores[k] if isinstance(colores, (list, tuple)) else colores
        if tapas:
            if len(hechas[0]) > 2:
                f = bm.faces.new(list(reversed(hechas[0])))
                color_de[f] = color_de[next(iter(color_de))]
            if len(hechas[-1]) > 2:
                f = bm.faces.new(hechas[-1])
                color_de[f] = list(color_de.values())[-1]
        return self.meter(bm, color_de, t_de, r_de, angulo, recalcular)

    # ------------------------------------------------------------------------------------- formas
    def torno(self, origen, eje, perfil, lados=12, lado=(1, 0, 0), angulo=None, desfase=0.0):
        """Pieza de revolución: perfil = [(avance, radio, color), ...]; el color pinta hasta el siguiente punto."""
        origen, eje = Vector(origen), Vector(eje).normalized()
        s, u = marco(eje, Vector(lado))
        filas = []
        for avance, radio, _ in perfil:
            c = origen + eje * avance
            if radio <= 1e-6:
                filas.append([c])
            else:
                filas.append([c + (s * math.cos(desfase + 2 * math.pi * i / lados) + u * math.sin(desfase + 2 * math.pi * i / lados)) * radio
                              for i in range(lados)])
        n = len(perfil)
        return self.rejilla(filas, [p[2] for p in perfil[:-1]], [k / max(n - 1, 1) for k in range(n)], angulo=angulo)

    def bola(self, centro, radios, color, u=8, v=6, giro=(0, 0, 0), r=1.0):
        bm = bmesh.new()
        bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=1.0)
        bmesh.ops.transform(bm, matrix=Matrix.Translation(centro) @ euler(giro) @ Matrix.Diagonal((*radios, 1)), verts=bm.verts)
        return self.meter(bm, color, r=r)

    def caja(self, centro, tam, color, bisel=None, giro=(0, 0, 0), segmentos=2, r=1.0, angulo=None):
        """Caja con bisel de 2 segmentos (mano y armas, según la guía). bisel None = el de la guía."""
        bm = bmesh.new()
        bmesh.ops.create_cube(bm, size=1.0, matrix=Matrix.Diagonal((*tam, 1)))
        ancho = E.bisel_para(tam) if bisel is None else bisel
        if min(tam) < 0.008:  # detalles pequeños: un segmento basta y ahorra triángulos
            segmentos = 1
        if ancho > 0:
            bmesh.ops.bevel(bm, geom=bm.edges[:], offset=min(ancho, 0.45 * min(tam)), segments=segmentos, profile=0.5,
                            affect='EDGES', clamp_overlap=True)
        bmesh.ops.transform(bm, matrix=Matrix.Translation(centro) @ euler(giro), verts=bm.verts)
        return self.meter(bm, color, r=r, angulo=angulo)

    def perfil(self, puntos, ancho, color, bisel=0.003, x=0.0, segmentos=2, r=1.0, angulo=None, colores_lado=None):
        """Silueta vista de lado (puntos Y, Z, en sentido antihorario) con grosor en X, biselada."""
        bm = bmesh.new()
        cara = bm.faces.new([bm.verts.new((x - ancho / 2, y, z)) for y, z in puntos])
        hecho = bmesh.ops.extrude_face_region(bm, geom=[cara])
        bmesh.ops.translate(bm, vec=(ancho, 0, 0), verts=[v for v in hecho['geom'] if isinstance(v, bmesh.types.BMVert)])
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        if bisel > 0:
            bmesh.ops.bevel(bm, geom=bm.edges[:], offset=min(bisel, ancho * 0.45), segments=segmentos, profile=0.5,
                            affect='EDGES', clamp_overlap=True)
        if colores_lado:  # {'lados': color de las dos caras grandes}
            bm.normal_update()
            color = {f: (colores_lado if abs(f.normal.x) > 0.9 else color) for f in bm.faces}
        return self.meter(bm, color, r=r, angulo=angulo)

    def tubo(self, camino, lados=8, colores=None, color=HUESO, lado=(1, 0, 0), puntas=False, cerrado=False, ts=None, rs=None,
             achatar=1.0, angulo=None):
        """Tubo por [(punto, radio), ...] con marco que se transporta. puntas: cierra en punta los dos extremos."""
        pts = [Vector(p) for p, _ in camino]
        n = len(pts)
        filas = []
        normal = None
        for i, (_, radio) in enumerate(camino):
            if cerrado:
                tangente = (pts[(i + 1) % n] - pts[i - 1]).normalized()
            else:
                tangente = (pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]).normalized()
            if normal is None:
                normal, _ = marco(tangente, Vector(lado))
            normal = (normal - tangente * normal.dot(tangente)).normalized()
            arriba = tangente.cross(normal)
            if radio <= 1e-6:
                filas.append([pts[i]])
            else:
                filas.append([pts[i] + normal * radio * math.cos(2 * math.pi * k / lados) + arriba * radio * achatar * math.sin(2 * math.pi * k / lados)
                              for k in range(lados)])
        if cerrado:
            filas.append(filas[0])
            bm = bmesh.new()
            hechas = [[bm.verts.new(p) for p in f] for f in filas[:-1]]
            hechas.append(hechas[0])
            for a, b in zip(hechas, hechas[1:]):
                for k in range(lados):
                    bm.faces.new((a[k], a[(k + 1) % lados], b[(k + 1) % lados], b[k]))
            return self.meter(bm, color, angulo=angulo)
        return self.rejilla(filas, colores or color, ts, rs, angulo=angulo)

    def unir(self, nombre):
        o = E.unir(self.objs, nombre)
        self.objs = []
        # Normales ponderadas por área respetando las aristas vivas marcadas en cada pieza.
        m = o.modifiers.new('Normales', 'WEIGHTED_NORMAL')
        m.keep_sharp = True
        m.weight = 50
        E._aplicar(o, m)
        o['granvia_estilo'] = 1
        return o


# =========================================================================================== esqueleto
# Mano un 25 % más grande que la real y de huesos gruesos (guía, punto 3).
DEDOS = {
    # nombre: (base del metacarpo, nudillo, dirección, largos de las falanges, radio)
    'Index': ((-0.019, 0.302, 0.002), (-0.031, 0.380, 0.006), (-0.08, 1.0, 0.0), (0.046, 0.032, 0.028), 0.0102),
    'Middle': ((-0.005, 0.304, 0.004), (-0.009, 0.386, 0.008), (0.0, 1.0, 0.0), (0.050, 0.035, 0.029), 0.0106),
    'Ring': ((0.010, 0.302, 0.002), (0.014, 0.381, 0.005), (0.07, 1.0, -0.02), (0.046, 0.032, 0.027), 0.0099),
    'Pinky': ((0.024, 0.298, -0.002), (0.036, 0.368, 0.000), (0.16, 1.0, -0.05), (0.036, 0.026, 0.023), 0.0088),
}
PULGAR = ((-0.026, 0.292, -0.006), (-0.051, 0.324, -0.014), (-0.62, 0.78, -0.10), (0.038, 0.031), 0.0110)
LARGO_PUNTA = DEDOS['Index'][3][2]  # DeathArmView.LastPhalanxLength (la punta sobresale algo más)


def esqueleto():
    data = bpy.data.armatures.new('DeathArmRig')
    rig = bpy.data.objects.new('DeathArmRig', data)
    bpy.context.scene.collection.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode='EDIT')
    edit = data.edit_bones

    def hueso(nombre, cabeza, cola, padre=None, unido=False):
        b = edit.new(nombre)
        b.head, b.tail = Vector(cabeza), Vector(cola)
        b.roll = 0.0
        if padre:
            b.parent = edit[padre]
            b.use_connect = unido
        return b

    hueso('Arm', (0, 0, 0), (0, 0.27, 0))
    hueso('Hand', (0, 0.27, 0), (0, 0.30, 0), 'Arm', True)
    for nombre, (_, nudillo, direccion, largos, _) in list(DEDOS.items()) + [('Thumb', PULGAR)]:
        d = Vector(direccion).normalized()
        punto = Vector(nudillo)
        padre = 'Hand'
        for i, largo in enumerate(largos):
            fin = punto + d * largo
            hueso(f'{nombre}{i + 1}', punto, fin, padre, i > 0)
            padre = f'{nombre}{i + 1}'
            punto = fin
    bpy.ops.object.mode_set(mode='OBJECT')
    return rig


# =========================================================================================== malla
def hueso_largo(c, a, b, r0, r1, lados=8, punta=False, hueco=0.0, nudos=(0.14, 0.2), color=HUESO, tinta=False):
    """Hueso estilizado de a a b: cabeza redonda, caña estrecha y cóndilos anchos (o punta de dedo).
    hueco: lo que se separa de la articulación (las falanges se ven sueltas). tinta: punta mojada en tinta."""
    a, b = Vector(a), Vector(b)
    eje = (b - a).normalized()
    L = (b - a).length
    s, u = marco(eje)
    h = hueco * r0
    anillos = [(h, 0.0, 0), (h + 0.14 * r0, 0.66 * r0, 0), (h + 0.42 * r0, 0.98 * r0, nudos[0]), (h + 0.95 * r0, 0.86 * r0, 0),
               (L * 0.52, 0.64 * (r0 + r1) / 2 + 0.06 * r0, 0)]
    if punta:
        anillos += [(L - 0.15 * r1, 0.74 * r1, 0), (L + 0.45 * r1, 0.70 * r1, 0.05), (L + 0.95 * r1, 0.46 * r1, 0), (L + 1.25 * r1, 0.0, 0)]
    else:
        anillos += [(L - 1.05 * r1, 0.80 * r1, 0), (L - 0.55 * r1, 1.0 * r1, nudos[1]), (L - 0.12 * r1, 0.86 * r1, nudos[1] * 0.6),
                    (L + 0.1 * r1 - h, 0.0, 0)]
    filas, ts = [], []
    for avance, radio, lobulo in anillos:
        centro = a + eje * avance
        ts.append(0.45 + 0.55 * min(1.0, max(0.0, avance / L)))
        if radio <= 0:
            filas.append([centro])
            continue
        fila = []
        for i in range(lados):
            ang = 2 * math.pi * i / lados
            ca, sa = math.cos(ang), math.sin(ang)
            rr = radio * (1 + lobulo * (abs(ca) - 0.45))
            off = s * ca * rr + u * sa * rr
            if off.z < 0:  # la cara de la palma, algo más plana
                off.z *= 0.86
            fila.append(centro + off)
        filas.append(fila)
    colores = []
    for k in range(len(anillos) - 1):
        if tinta and anillos[k][0] > L * 0.5:
            colores.append(TINTA)
        elif anillos[k][2] or anillos[k + 1][2]:
            colores.append(HUESO_CALIDO if color == HUESO else color)
        else:
            colores.append(color)
    return c.rejilla(filas, colores, ts, tapas=False, angulo=60)


def manga(c):
    """Manga de túnica: campana de tela pesada, cuatro pliegues grandes que cuelgan, ribete de oro viejo y el bajo
    empapado de tinta. Muy larga hacia atrás: con el brazo estirado sigue saliendo de fuera de la pantalla."""
    lados = 28

    def caida(a):          # 0 arriba, 1 en lo más bajo
        return max(0.0, -math.sin(a)) ** 1.3

    def pliegue(a):        # cuatro pliegues, más hondos abajo
        return math.sin(4 * a + 0.7) * (0.35 + 0.65 * max(0.0, -math.sin(a) + 0.2))

    def bajo(a):           # y del borde: abajo cuelga más y sigue los pliegues
        return 0.155 + 0.040 * caida(a) + 0.008 * math.sin(4 * a + 0.7)

    def punto(a, y, radio, cerca, dentro=False):
        f = pliegue(a) * (0.005 + 0.014 * cerca)
        rr = radio + (f * 0.6 if dentro else f)
        x = rr * 1.06 * math.cos(a)
        z = rr * 0.94 * math.sin(a) - 0.006 - 0.016 * caida(a) * cerca
        return Vector((x, y, z))

    perfil = [(-2.4, 0.078), (-1.1, 0.076), (-0.45, 0.073), (-0.22, 0.071), (-0.08, 0.072), (0.0, 0.075), (0.05, 0.078), (0.09, 0.081)]
    filas, colores_filas, ts, rs = [], [], [], []
    angulos = [-2 * math.pi * i / lados for i in range(lados)]  # descendentes: las caras miran hacia fuera

    def cerca_de(y):
        return min(1.0, max(0.0, (y + 0.35) / 0.42))

    for y, radio in perfil:
        filas.append([punto(a, y, radio, cerca_de(y)) for a in angulos])
        ts.append(min(1.0, max(0.0, (y + 0.6) / 0.65)))
        rs.append(0.72 + 0.28 * cerca_de(y))
    # El bajo sigue la curva de caída: (retroceso desde el borde, radio, quién pinta el tramo siguiente).
    borde = [(0.048, 0.083, 'tela'), (0.032, 0.086, 'oro'), (0.029, 0.090, 'oro'), (0.017, 0.090, 'oro'), (0.014, 0.087, 'tela'),
             (0.004, 0.089, 'bajo'), (-0.002, 0.086, 'bajo')]
    for atras, radio, _ in borde:
        filas.append([punto(a, bajo(a) - atras, radio, 1.0) for a in angulos])
        ts.append(1.0)
        rs.append(1.0)
    # Forro: vuelve hacia dentro, cada vez más oscuro.
    forro = [(0.004, 0.080, 0.6), (0.030, 0.075, 0.45), (0.12, 0.070, 0.3), (0.40, 0.066, 0.15), (0.46, 0.0, 0.1)]
    for atras, radio, oclusion in forro:
        filas.append([punto(a, bajo(a) - atras if atras < 0.1 else 0.11 - atras, radio, 1.0 if atras < 0.1 else 0.5, dentro=True)
                      for a in angulos])
        ts.append(0.5)
        rs.append(oclusion)
    tramos = ['tela'] * (len(perfil) - 1) + ['tela'] + [b[2] for b in borde] + ['forro'] * (len(forro) - 1)
    # Un tramo menos que filas: el primero de 'borde' une el perfil con el bajo.
    tramos = tramos[:len(filas) - 1]

    def color(k, i):
        a = -2 * math.pi * (i + 0.5) / lados
        tipo = tramos[k]
        if tipo == 'oro':
            return ORO_VIEJO
        if tipo == 'forro':
            return TINTA
        if tipo == 'bajo':
            return TINTA if caida(a) > 0.45 else TELA
        return TELA_LUZ if pliegue(a) > 0.25 else TELA

    c.rejilla(filas, color, ts, rs, tapas=False, angulo=70, recalcular=False)

    # Goterones de tinta que cuelgan del bajo empapado.
    for a, largo, grueso in ((-1.83, 0.050, 1.0), (-1.22, 0.034, 0.85), (-2.25, 0.026, 0.75)):
        p = punto(a, bajo(a) - 0.004, 0.086, 1.0)
        cuelga = [(p + Vector((0, -0.003, 0.004)), 0.0), (p + Vector((0, -0.001, 0.0)), 0.0070 * grueso),
                  (p + Vector((0, 0.002, -0.35 * largo)), 0.0050 * grueso), (p + Vector((0, 0.004, -0.72 * largo)), 0.0058 * grueso),
                  (p + Vector((0, 0.005, -0.92 * largo)), 0.0068 * grueso), (p + Vector((0, 0.005, -1.05 * largo)), 0.0048 * grueso),
                  (p + Vector((0, 0.005, -1.13 * largo)), 0.0)]
        c.tubo(cuelga, lados=7, color=TINTA, angulo=80)


def malla(rig):
    """El brazo entero, cada pieza en su hueso."""
    c = Constructor(BRILLAN_MANO, angulo=55)
    huesos = rig.data.bones

    c.hueso = 'Arm'
    manga(c)
    # Cúbito y radio: gruesos, cruzados un poco, con la cabeza ancha en la muñeca.
    hueso_largo(c, (-0.017, -0.02, 0.002), (-0.014, 0.262, 0.002), 0.0145, 0.0158, lados=10, nudos=(0.1, 0.25))
    hueso_largo(c, (0.017, -0.02, -0.006), (0.013, 0.260, -0.003), 0.0155, 0.0122, lados=10, nudos=(0.1, 0.18))

    c.hueso = 'Hand'
    # Carpo: dos filas de guijarros.
    for i, (x, y, z, r) in enumerate(((-0.017, 0.276, 0.000, 0.0108), (-0.001, 0.275, 0.004, 0.0102), (0.015, 0.276, 0.000, 0.0100),
                                      (-0.020, 0.291, -0.003, 0.0094), (-0.006, 0.292, 0.004, 0.0096), (0.010, 0.291, 0.003, 0.0098),
                                      (0.024, 0.286, -0.004, 0.0082))):
        c.bola((x * 1.1, y, z), (r * 1.18, r * 1.08, r * 0.98), HUESO_APAGADO if i % 3 == 1 else HUESO, u=8, v=6, giro=(0, 0, 25 * i), r=0.82)
    for nombre, (base, nudillo, _, _, radio) in DEDOS.items():
        hueso_largo(c, base, nudillo, radio * 0.98, radio * 1.02, nudos=(0.1, 0.22))
    base, nudillo, _, _, radio = PULGAR
    hueso_largo(c, base, nudillo, radio, radio * 0.98)

    for nombre, (_, _, _, largos, radio) in list(DEDOS.items()) + [('Thumb', (None, None, None, PULGAR[3], PULGAR[4]))]:
        for i in range(len(largos)):
            b = huesos[f'{nombre}{i + 1}']
            c.hueso = b.name
            ultimo = i == len(largos) - 1
            afina = 1.0 - 0.10 * i
            hueso_largo(c, b.head_local, b.tail_local, radio * afina, radio * (afina - 0.09), punta=ultimo, hueco=0.12 if i else 0.0,
                        tinta=ultimo)
            if nombre == 'Ring' and i == 0:  # Anillo de oro con una brasa engastada.
                eje = (b.tail_local - b.head_local).normalized()
                centro = b.head_local + eje * (b.length * 0.42)
                c.torno(centro - eje * 0.0045, eje, [(0, radio * 1.02, ORO), (0.0015, radio * 1.32, ORO), (0.0075, radio * 1.32, ORO),
                                                     (0.009, radio * 1.02, ORO)], lados=10)
                c.bola(centro + Vector((0, 0, radio * 1.38)), (0.0042, 0.0046, 0.0034), BRASA, u=6, v=4)
    o = c.unir('DeathArm')
    o.parent = rig
    mod = o.modifiers.new('Armature', 'ARMATURE')
    mod.object = rig
    return o


def construir():
    """Esqueleto y malla en reposo (lo usa también create_arsenal.py para las manos que empuñan)."""
    rig = esqueleto()
    return rig, malla(rig)


# =========================================================================================== animación
RELAJADA = {'Index': (-12, -14, -9), 'Middle': (-17, -19, -12), 'Ring': (-21, -23, -13), 'Pinky': (-25, -26, -15), 'Thumb': (-8, -12)}
SENALA = {'Index': (3, 1, 0), 'Middle': (-72, -88, -42), 'Ring': (-78, -92, -46), 'Pinky': (-80, -92, -46), 'Thumb': (-28, -42)}
PUNO = {'Index': (-40, -52, -30), 'Middle': (-62, -78, -40), 'Ring': (-68, -84, -44), 'Pinky': (-70, -86, -44), 'Thumb': (-30, -36)}
ORDEN = ('Index', 'Middle', 'Ring', 'Pinky', 'Thumb')


def mezcla(a, b, t):
    return {n: tuple(x + (y - x) * t for x, y in zip(a[n], b[n])) for n in a}


def poner(rig, fotograma, brazo_loc=(0, 0, 0), brazo_rot=(0, 0, 0), mano_rot=(0, 0, 0), dedos=RELAJADA, extra=None):
    """Pone y fija la pose: extra = {dedo: grados que se suman a todas sus falanges}."""
    pb = rig.pose.bones
    for nombre, loc, rot in (('Arm', brazo_loc, brazo_rot), ('Hand', (0, 0, 0), mano_rot)):
        b = pb[nombre]
        b.rotation_mode = 'XYZ'
        b.location = loc
        b.rotation_euler = tuple(math.radians(x) for x in rot)
        b.keyframe_insert('location', frame=fotograma)
        b.keyframe_insert('rotation_euler', frame=fotograma)
    for nombre, angulos in dedos.items():
        for i, angulo in enumerate(angulos):
            b = pb[f'{nombre}{i + 1}']
            b.rotation_mode = 'XYZ'
            b.location = (0, 0, 0)
            b.rotation_euler = (math.radians(angulo + (extra or {}).get(nombre, 0.0) * (1 - 0.2 * i)), 0, 0)
            b.keyframe_insert('location', frame=fotograma)
            b.keyframe_insert('rotation_euler', frame=fotograma)


def accion(rig, nombre):
    a = bpy.data.actions.new(nombre)
    a.use_fake_user = True
    if rig.animation_data is None:
        rig.animation_data_create()
    rig.animation_data.action = a
    return a


def lineal(a):
    """Las claves son densas (cada fotograma o cada dos): interpolación lineal, sin sobrepasos de Bézier."""
    try:
        curvas = a.fcurves
    except AttributeError:  # Blender 4.4+: acciones por capas
        curvas = [fc for capa in a.layers for tira in capa.strips for bolsa in tira.channelbags for fc in bolsa.fcurves]
    for fc in curvas:
        for k in fc.keyframe_points:
            k.interpolation = 'LINEAR'


def reposo():
    """Pose de reposo (fotograma 0 de Idle): Touch empieza y acaba aquí."""
    return dict(brazo_loc=(0, 0, 0), brazo_rot=(0, 0, 0), mano_rot=(-6, 0, 0), dedos=RELAJADA)


def idle(rig):
    a = accion(rig, 'Idle')
    for f in range(0, IDLE_END + 1, 2):
        w = 2 * math.pi * f / IDLE_END
        aire = 0.5 - 0.5 * math.cos(w)                     # 0 al soltar el aire, 1 lleno
        extra = {n: -7 * (0.5 - 0.5 * math.cos(w - 0.55 * k)) - 2.5 * math.sin(2 * w - 1.1 * k) for k, n in enumerate(reversed(ORDEN[:4]))}
        extra['Thumb'] = -4 * (0.5 - 0.5 * math.cos(w - 0.8))
        poner(rig, f, brazo_loc=(0.0015 * math.sin(w), 0, 0.0055 * aire), brazo_rot=(2.2 * aire, 0, 0.9 * math.sin(w + 0.4)),
              mano_rot=(-6 + 4.0 * (0.5 - 0.5 * math.cos(w - 0.9)), 0.8 * math.sin(2 * w), 1.6 * math.sin(w - 0.5)), extra=extra)
    lineal(a)
    return a


def walk(rig):
    a = accion(rig, 'Walk')
    for f in range(0, WALK_END + 1):
        w = 2 * math.pi * f / WALK_END                      # una zancada
        paso = 0.5 - 0.5 * math.cos(2 * w)                   # 0 apoyo, 1 en el aire (dos por zancada)
        retraso = 0.5 - 0.5 * math.cos(2 * w - 1.3)          # la mano llega tarde
        extra = {n: -9 * (0.5 - 0.5 * math.cos(2 * w - 1.7 - 0.35 * k)) for k, n in enumerate(ORDEN[:4])}
        extra['Thumb'] = -5 * retraso
        poner(rig, f, brazo_loc=(0.006 * math.sin(w), 0.004 * math.cos(2 * w), -0.010 * (1 - paso)),
              brazo_rot=(-2.2 * (1 - paso), 0, 3.0 * math.sin(w)),
              mano_rot=(-6 + 9 * retraso - 4, 0, 3.5 * math.sin(w - 0.9)), extra=extra)
    lineal(a)
    return a


def suave(t):
    t = min(1.0, max(0.0, t))
    return t * t * (3 - 2 * t)


def touch(rig):
    """Anticipación, golpe, contacto, rebote, pausa y vuelta con sobrepaso, por tramos y clave en cada fotograma."""
    a = accion(rig, 'Touch')
    # Claves de pose: (fotograma, avance y, alto z, cabeceo, guiñada, muñeca, 0 = relajada .. 1 = puño .. 2 = señala)
    claves = [(0, 0.000, 0.000, 0, 0, -6, 0.0),
              (4, -0.055, 0.014, -9, 3, 14, 1.0),      # recoge, sube y amartilla
              (5, -0.058, 0.015, -10, 3, 16, 1.0),     # aguanta un instante
              (8, 0.175, -0.004, 7, -2, -10, 2.0),     # golpe seco (se pasa un poco)
              (9, 0.165, 0.000, 5, -1, -4, 2.0),       # contacto
              (11, 0.138, 0.006, 1, 0, 6, 2.0),        # rebote: el dedo se queda, la muñeca se dobla
              (13, 0.150, 0.002, 3, 0, 0, 2.0),        # se asienta
              (18, -0.012, -0.003, -2, 0, -9, 0.15),   # vuelve y se pasa
              (21, 0.000, 0.000, 0, 0, -6, 0.0)]
    for f in range(TOUCH_END + 1):
        k = max(i for i, c in enumerate(claves) if c[0] <= f)
        if k == len(claves) - 1:
            pose = claves[k][1:]
        else:
            f0, f1 = claves[k][0], claves[k + 1][0]
            t = (f - f0) / (f1 - f0)
            t = t * t if k == 2 else suave(t)        # el golpe acelera hasta el final
            pose = [x + (y - x) * t for x, y in zip(claves[k][1:], claves[k + 1][1:])]
        y, z, cabeceo, guinada, muneca, gesto = pose
        dedos = mezcla(RELAJADA, PUNO, gesto) if gesto <= 1 else mezcla(PUNO, SENALA, gesto - 1)
        poner(rig, f, brazo_loc=(0, y, z), brazo_rot=(cabeceo, 0, guinada), mano_rot=(muneca, 0, 0), dedos=dedos)
    lineal(a)
    return a


# =========================================================================================== exportar
def exportar(rig, malla_obj, acciones, ruta):
    os.makedirs(os.path.dirname(ruta), exist_ok=True)
    rig.animation_data.action = None
    for a in acciones:  # Cada acción como pista NLA: el exportador hace una toma por pista con su nombre.
        pista = rig.animation_data.nla_tracks.new()
        pista.name = a.name
        tira = pista.strips.new(a.name, int(a.frame_range[0]), a)
        tira.name = a.name
    bpy.ops.object.select_all(action='DESELECT')
    rig.select_set(True)
    malla_obj.select_set(True)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.export_scene.fbx(
        filepath=ruta, use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_scale_options='FBX_SCALE_UNITS',
        axis_forward='-Z', axis_up='Y', add_leaf_bones=False, use_custom_props=True,
        bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=True, bake_anim_use_all_actions=False,
        bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0,
        mesh_smooth_type='OFF', colors_type='LINEAR', use_tspace=False, use_mesh_modifiers=True)
    print(f'DeathArm: {E.triangulos(malla_obj)} triángulos (tope {E.PRESUPUESTO["mano"][0]}) -> {ruta}')


VISTAS = {
    # Como en el juego: los ojos un poco a la izquierda y por encima del codo.
    'fps': ((-0.15, -0.07, 0.12), (84, 0, 0), 28),
    # De lado y algo por encima, para ver la forma de la mano.
    'lado': ((0.44, 0.30, 0.17), (72, 0, 95), 45),
    # Desde abajo y delante: la caída de la manga y los goterones.
    'manga': ((0.10, 0.50, -0.16), (100, 0, 165), 40),
}


def preparar_vista():
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_WORKBENCH'
    sc.display.shading.light = 'STUDIO'
    sc.display.shading.color_type = 'TEXTURE'
    sc.display.shading.show_cavity = True
    sc.display.shading.show_object_outline = True
    sc.display.shading.object_outline_color = E.rgb('tinta')
    sc.render.resolution_x, sc.render.resolution_y = 900, 600
    if sc.world is None:
        sc.world = bpy.data.worlds.new('Fondo')
    sc.world.color = (0.62, 0.58, 0.54)
    for img in bpy.data.images:  # el alfa de la paleta es el acabado, no transparencia
        img.alpha_mode = 'NONE'


def vista(ruta, vista_):
    sc = bpy.context.scene
    preparar_vista()
    cam = bpy.data.objects.new('Camara', bpy.data.cameras.new('Camara'))
    sc.collection.objects.link(cam)
    pos, rot, lente = VISTAS[vista_]
    cam.location, cam.rotation_euler = pos, tuple(math.radians(x) for x in rot)
    cam.data.lens, cam.data.clip_start = lente, 0.01
    sc.camera = cam
    sc.render.filepath = ruta
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam)


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    previas = argv[0] if argv else None
    E.limpiar()
    sc = bpy.context.scene
    sc.render.fps = FPS
    rig, cuerpo = construir()
    acciones = [idle(rig), walk(rig), touch(rig)]
    if previas:
        os.makedirs(previas, exist_ok=True)
        for a, fotogramas in ((acciones[0], (0,)), (acciones[2], (5, CONTACT_FRAME))):
            rig.animation_data.action = a
            for f in fotogramas:
                sc.frame_set(f)
                for v in VISTAS:
                    vista(os.path.join(previas, f'mano_{a.name}_{f}_{v}.png'), v)
    exportar(rig, cuerpo, acciones, E.ruta_assets('Resources/DeathArm/DeathArm.fbx'))


if __name__ == '__main__':
    main()
