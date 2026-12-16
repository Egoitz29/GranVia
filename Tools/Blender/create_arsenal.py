"""Las armas en primera persona de la Muerte (tarea B3), con el estilo de Docs/GuiaDeEstilo.md.

Uso:
    blender -b -P Tools/Blender/create_arsenal.py -- [carpeta_de_vistas_previas]

Escribe Assets/_Project/Resources/Arsenal/Arsenal.fbx con, para cada arma, sus piezas y las manos de hueso
(las de create_death_arm.py) ya empuñándola. WeaponView.cs las busca por estos nombres:
    Scythe  + Scythe_HandR, Scythe_HandL
    Pistol  + Pistol_Slide, Pistol_Mag, Pistol_HandR            (marcadores Pistol_Muzzle, Pistol_Eject)
    Smg     + Smg_Bolt, Smg_Mag, Smg_HandR, Smg_HandL           (marcadores Smg_Muzzle, Smg_Eject)
    Grenade + Grenade_Lever, Grenade_Pin, Grenade_HandR

Espacio de cada arma: origen en la empuñadura, +Y hacia delante, +Z arriba, +X a la derecha. Las piezas se
mueven por código (WeaponView.cs): van sueltas, con su origen donde giran o se deslizan, y sin esqueleto.

Familia del árbol de habilidades: metal oscuro con biseles que recogen la luz, cachas y tambor de hueso, ribetes
y rombos de oro, miras y runas de brasa (color de vértice g = 1: brillan; en la guadaña, con la siega), y la
calavera de la Muerte. Todo del atlas de paleta; Unity les pone el material de la Muerte (contorno de tinta).
Tope de la guía: 3.000 triángulos por arma (sin contar las manos).
"""

import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import estilo as E  # noqa: E402
import create_death_arm as M  # noqa: E402
from create_death_arm import Constructor, euler, HUESO, HUESO_CALIDO, TINTA, ORO, ORO_VIEJO, BRASA  # noqa: E402

FUNDICION, FUNDICION_LUZ, ACERO = 'fundicion', 'fundicion_luz', 'acero'
MADERA, MADERA_OSCURA, CARMESI, TINTA_PARDA = 'madera', 'madera_oscura', 'carmesi', 'tinta_parda'
BRILLAN_ARMA = {BRASA}
INCLINACION = math.tan(math.radians(14))   # de la empuñadura


# Las armas de fuego y la granada, algo más gordas que la mano grande de la guía (escala alrededor de la empuñadura).
ESCALA = {"Scythe": 1.0, "Pistol": 1.15, "Smg": 1.12, "Grenade": 1.3}
escala = 1.0


def pieza(nombre, construir, origen=(0, 0, 0), brillan=BRILLAN_ARMA):
    """Construye una pieza suelta con su origen (donde gira o se desliza) y comprueba el tope de triángulos."""
    c = Constructor(brillan, angulo=40)
    construir(c)
    o = c.unir(nombre)
    origen = Vector(origen) * escala
    o.data.transform(Matrix.Translation(-origen) @ Matrix.Scale(escala, 4))
    o.location = origen
    o['granvia_tipo'] = 'arma'
    return o


def marcador(nombre, lugar):
    e = bpy.data.objects.new(nombre, None)
    e.empty_display_size = 0.02
    e.location = Vector(lugar) * escala
    bpy.context.scene.collection.objects.link(e)
    return e


def rombo(c, centro, lado, color, eje='X', grueso=0.002, bisel=None):
    """Rombo de oro (los marcos del árbol de habilidades): una caja girada 45° plana según eje."""
    tam = {'X': (grueso, lado, lado), 'Y': (lado, grueso, lado), 'Z': (lado, lado, grueso)}[eje]
    giro = {'X': (45, 0, 0), 'Y': (0, 45, 0), 'Z': (0, 0, 45)}[eje]
    return c.caja(centro, tam, color, bisel=min(0.0012, grueso * 0.4) if bisel is None else bisel, giro=giro)


# =========================================================================================== manos
# Dedos cerrados alrededor de un mango de unos 2,2 cm de radio (grados; negativo = hacia la palma).
PUNO = {'Index': (-60, -70, -46), 'Middle': (-62, -72, -46), 'Ring': (-64, -74, -48), 'Pinky': (-64, -76, -48), 'Thumb': (-30, -38)}
GATILLO = {**PUNO, 'Index': (-50, -66, -38), 'Thumb': (14, 2)}
CUENCO = {'Index': (-32, -42, -28), 'Middle': (-36, -44, -30), 'Ring': (-38, -46, -30), 'Pinky': (-40, -48, -32), 'Thumb': (-32, -28)}

# Centro de lo que se empuña, en el espacio del brazo (palma hacia -Z).
AGARRE = Vector((0.0, 0.362, -0.036))


def mano(nombre, marco_, dedos, izquierda=False, muneca=(0, 0, 0), agarre=AGARRE):
    """Mano (con antebrazo y manga) empuñando. marco_: del espacio de la empuñadura (Z = eje que se agarra,
    Y = hacia delante; la palma queda a -X en la derecha y a +X en la izquierda) al del arma."""
    rig, cuerpo = M.construir()
    for dedo, angulos in dedos.items():
        for i, angulo in enumerate(angulos):
            b = rig.pose.bones[f'{dedo}{i + 1}']
            b.rotation_mode = 'XYZ'
            b.rotation_euler = (math.radians(angulo), 0, 0)
    b = rig.pose.bones['Hand']
    b.rotation_mode = 'XYZ'
    b.rotation_euler = tuple(math.radians(a) for a in muneca)
    bpy.context.view_layer.update()
    delta = b.matrix @ rig.data.bones['Hand'].matrix_local.inverted()
    espejo = Matrix.Diagonal((-1, 1, 1, 1)) if izquierda else Matrix.Identity(4)
    lugar = marco_ @ espejo @ Matrix.Rotation(math.pi / 2, 4, 'Y') @ Matrix.Translation(-agarre) @ delta.inverted()

    hecha = bpy.data.meshes.new_from_object(cuerpo.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    hecha.transform(lugar)
    if izquierda:
        hecha.flip_normals()
    hecha.name = nombre
    o = bpy.data.objects.new(nombre, hecha)
    bpy.context.scene.collection.objects.link(o)
    o.data.materials.clear()
    o.data.materials.append(E.material())
    bpy.data.objects.remove(cuerpo)
    bpy.data.objects.remove(rig)
    o['granvia_estilo'] = 1
    o['granvia_tipo'] = 'mano'
    return o


def marco(origen=(0, 0, 0), cabeceo=0.0, giro=0.0, alabeo=0.0):
    """Empuñadura en origen; cabeceo inclina el eje hacia delante, giro gira la mano alrededor del eje."""
    return Matrix.Translation(Vector(origen) * escala) @ Matrix.Rotation(math.radians(alabeo), 4, 'Y') @ Matrix.Rotation(math.radians(-cabeceo), 4, 'X') \
        @ Matrix.Rotation(math.radians(giro), 4, 'Z')


# =========================================================================================== calavera
def elipsoide(p, centro, radios):
    x, y, z = p.x - centro[0], p.y - centro[1], p.z - centro[2]
    a, b, c = radios
    k0 = math.sqrt((x / a) ** 2 + (y / b) ** 2 + (z / c) ** 2)
    k1 = math.sqrt((x / a ** 2) ** 2 + (y / b ** 2) ** 2 + (z / c ** 2) ** 2)
    return k0 * (k0 - 1) / k1 if k1 > 1e-6 else -min(radios)


def fundir(a, b, k):
    h = max(k - abs(a - b), 0) / k
    return min(a, b) - h * h * k * 0.25


CUENCA = ((0.235, 0.66, 0.02), (0.165, 0.30, 0.150))
NARIZ = ((0.045, 0.70, -0.25), (0.055, 0.20, 0.105))
BOCA = ((0, 0.66, -0.535), (0.24, 0.14, 0.020))


def calavera_distancia(p):
    """Calavera estilizada en volúmenes gordos (mira a +Y, medio alto ~1)."""
    q = Vector((abs(p.x), p.y, p.z))
    d = elipsoide(q, (0, -0.10, 0.20), (0.62, 0.74, 0.62))                          # cráneo
    d = fundir(d, elipsoide(q, (0, 0.26, -0.20), (0.42, 0.38, 0.40)), 0.16)         # cara
    d = fundir(d, elipsoide(q, (0.22, 0.48, 0.215), (0.22, 0.14, 0.075)), 0.09)     # ceja
    d = fundir(d, elipsoide(q, (0.40, 0.36, -0.15), (0.14, 0.25, 0.09)), 0.08)      # pómulo
    d = fundir(d, elipsoide(q, (0, 0.40, -0.46), (0.30, 0.26, 0.15)), 0.10)         # dientes
    d = fundir(d, elipsoide(q, (0, 0.28, -0.70), (0.30, 0.31, 0.13)), 0.06)         # mentón
    for centro, radios, k in ((CUENCA[0], CUENCA[1], 0.05), (NARIZ[0], NARIZ[1], 0.03), (BOCA[0], BOCA[1], 0.03)):
        d = -fundir(-d, elipsoide(q, centro, radios), k)                            # cuencas, nariz y boca
    return d


def calavera_punto(corazon, direccion):
    t = 1.35
    for _ in range(60):
        distancia = calavera_distancia(corazon + direccion * t)
        if distancia < 0.0015 or t < 0.12:
            break
        t -= distancia * 0.7
    return corazon + direccion * max(t, 0.12)


def dentro(p, elip, margen):
    (cx, cy, cz), (a, b, c) = elip
    q = Vector((abs(p.x), p.y, p.z))
    return math.sqrt(((q.x - cx) / a) ** 2 + ((q.y - cy) / b) ** 2 + ((q.z - cz) / c) ** 2) < margen


def calavera(c, centro, tam, mira='Y', columnas=22, ojos=True, color=HUESO):
    """Calavera de hueso con cuencas, nariz y boca de tinta y, si ojos, dos brasas en las cuencas."""
    giro = {'Y': 0, 'X': -90, '-X': 90, '-Y': 180}[mira] if isinstance(mira, str) else mira
    lugar = Matrix.Translation(centro) @ Matrix.Rotation(math.radians(giro), 4, 'Z') @ Matrix.Scale(tam, 4)
    filas_n = columnas * 5 // 8
    corazon = Vector((0, 0.10, -0.10))
    bm = bmesh.new()
    filas = []
    for i in range(1, filas_n):
        theta = math.pi * i / filas_n
        fila = []
        for j in range(columnas):
            u = 2 * math.pi * j / columnas
            phi = u + 0.5 * math.sin(u)  # más vértices hacia la cara
            d = Vector((math.sin(theta) * math.sin(phi), -math.sin(theta) * math.cos(phi), math.cos(theta)))
            fila.append(bm.verts.new(calavera_punto(corazon, d)))
        filas.append(fila)
    caras = []
    for a, b in zip(filas, filas[1:]):
        for s in range(columnas):
            caras.append(bm.faces.new((a[s], a[(s + 1) % columnas], b[(s + 1) % columnas], b[s])))
    caras.append(bm.faces.new(filas[0]))
    caras.append(bm.faces.new(list(reversed(filas[-1]))))
    color_de = {}
    for f in caras:
        m = f.calc_center_median()
        hueco = dentro(m, CUENCA, 1.12) or dentro(m, NARIZ, 1.25) or dentro(m, BOCA, 1.3)
        color_de[f] = TINTA if hueco else color
    t = {v: 0.35 + 0.65 * min(1.0, max(0.0, (v.co.z + 0.8) / 1.5)) for v in bm.verts}
    bmesh.ops.transform(bm, matrix=lugar, verts=bm.verts)
    c.meter(bm, color_de, t, angulo=70)
    if ojos:
        for lado in (-1, 1):
            p = lugar @ Vector((lado * 0.235, 0.50, 0.01))
            c.bola(p, (0.075 * tam, 0.06 * tam, 0.07 * tam), BRASA, u=8, v=5, giro=(0, 0, giro))


# =========================================================================================== guadaña
HOJA_RADIO, HOJA_INICIO, HOJA_BARRIDO = 0.74, 104.0, 92.0
MASTIL_ABAJO, MASTIL_ARRIBA = -0.27, 1.10


def mastil(z):
    """Eje del mástil, con una curva leve de madera vieja (recto donde se agarra)."""
    t = (z - MASTIL_ABAJO) / (MASTIL_ARRIBA - MASTIL_ABAJO)
    agarre = min(1.0, max(0.0, 1 - abs(z) / 0.10) + max(0.0, 1 - abs(z - 0.36) / 0.10))
    curva = (0.022 * math.sin(t * 3.6 + 1.5) + 0.006 * math.sin(t * 11)) * (1 - agarre)
    return Vector((curva, 0.35 * curva, z))


def hoja_punto(raiz, t, hondo, y=0.0):
    primero = math.radians(HOJA_INICIO)
    centro = raiz + Vector((-HOJA_RADIO * math.cos(primero), 0, -HOJA_RADIO * math.sin(primero)))
    a = math.radians(HOJA_INICIO + HOJA_BARRIDO * t)
    return centro + Vector(((HOJA_RADIO - hondo) * math.cos(a), y, (HOJA_RADIO - hondo) * math.sin(a)))


def hoja_ancho(t):
    return 0.135 * (1 - t) ** 0.62 * (0.72 + 0.28 * min(1, t * 6)) + 0.0015


def hoja(c, raiz):
    """Media luna que sale hacia -X y cae: lomo de oro viejo, cuerpo de fundición, filo de acero por dentro,
    y runas de brasa en rombo que arden con las mejoras de la siega."""
    n = 30
    # Sección (hondo relativo al ancho, grueso relativo al del lomo, color del tramo hacia el siguiente)
    seccion = [(0.0, 0.55, ORO_VIEJO), (0.06, 1.0, FUNDICION), (0.55, 0.78, FUNDICION), (0.80, 0.42, ACERO), (1.0, 0.0, ACERO)]
    bm = bmesh.new()
    color_de = {}
    lados = {1: [], -1: []}
    for i in range(n + 1):
        t = i / n
        grueso = 0.0062 * (1 - 0.6 * t) + 0.0012
        filo = bm.verts.new(hoja_punto(raiz, t, hoja_ancho(t), 0.0))  # el filo es de los dos lados
        for lado in (1, -1):
            lados[lado].append([bm.verts.new(hoja_punto(raiz, t, hoja_ancho(t) * h, lado * grueso * g)) for h, g, _ in seccion[:-1]] + [filo])
    for lado, filas in lados.items():
        for a, b in zip(filas, filas[1:]):
            for k in range(len(seccion) - 1):
                quad = (a[k], a[k + 1], b[k + 1], b[k]) if lado > 0 else (a[k], b[k], b[k + 1], a[k + 1])
                color_de[bm.faces.new(quad)] = seccion[k][2]
    arriba, abajo = lados[1], lados[-1]
    for a, b, p, q in zip(arriba, arriba[1:], abajo, abajo[1:]):  # el lomo
        color_de[bm.faces.new((a[0], p[0], q[0], b[0]))] = ORO_VIEJO
    for k in (0, -1):  # tapas de la raíz y de la punta
        color_de[bm.faces.new([*arriba[k], *reversed(abajo[k][:-1])])] = FUNDICION
    c.meter(bm, color_de, {v: 0.6 for v in bm.verts}, angulo=35)

    # Runas en rombo a los dos lados.
    for i in range(6):
        t = 0.10 + i * 0.105
        grueso = (0.0062 * (1 - 0.6 * t) + 0.0012) * 0.84
        lado_r = 0.020 * (1 - 0.55 * t)
        for lado in (1, -1):
            p = hoja_punto(raiz, t, hoja_ancho(t) * 0.30, lado * (grueso + 0.0006))
            rombo(c, p, lado_r, BRASA, eje='Y', grueso=0.0016, bisel=0)

    # Abrazadera: bloque de fundición con dos bandas de oro y una calavera pequeña.
    c.caja(raiz + Vector((0.004, 0, -0.034)), (0.070, 0.050, 0.064), FUNDICION_LUZ, bisel=0.008, giro=(0, 12, 0))
    for z in (-0.062, -0.008):
        c.caja(raiz + Vector((0.004 + (z + 0.034) * 0.2, 0, z)), (0.076, 0.056, 0.010), ORO, bisel=0.003, giro=(0, 12, 0), segmentos=1)


def guadana():
    def cuerpo(c):
        # Mástil de madera oscura, con dos agarres envueltos en cuero carmesí.
        zs = [MASTIL_ABAJO + 0.08 * k for k in range(4)]
        for bajo_, alto_ in ((-0.10, 0.10), (0.26, 0.46)):
            zs += [bajo_ + (alto_ - bajo_) * k / 12 for k in range(13)]
        zs += [z for z in (0.12, 0.20, 0.55, 0.65, 0.75, 0.85, 0.93, MASTIL_ARRIBA + 0.01)]
        zs = sorted(set(round(z, 4) for z in zs if MASTIL_ABAJO <= z <= MASTIL_ARRIBA + 0.01))
        def envuelto(z):
            return any(b - 1e-4 <= z <= a + 1e-4 for b, a in ((-0.10, 0.10), (0.26, 0.46)))

        camino = []
        for z in zs:
            k = round((z + 0.10) / (0.2 / 12)) if z < 0.2 else round((z - 0.26) / (0.2 / 12))
            camino.append((mastil(z), 0.0205 + (0.0018 if envuelto(z) and k % 2 == 1 else 0.0)))
        colores = [CARMESI if envuelto(a) and envuelto(b) else MADERA_OSCURA for a, b in zip(zs, zs[1:])]
        c.tubo(camino, lados=8, colores=colores, angulo=50)
        for z in (-0.10, 0.10, 0.26, 0.46):  # anillos de oro en los bordes del cuero
            c.torno(mastil(z) - Vector((0, 0, 0.005)), (0, 0, 1), [(0, 0.021, ORO), (0.0015, 0.0245, ORO), (0.0085, 0.0245, ORO),
                                                                  (0.010, 0.021, ORO)], lados=12)
        # Contera con pincho.
        c.torno(mastil(MASTIL_ABAJO) + Vector((0, 0, -0.07)), (0, 0, 1),
                [(0, 0.0, FUNDICION), (0.035, 0.012, FUNDICION), (0.040, 0.019, ORO), (0.044, 0.025, ORO), (0.052, 0.025, FUNDICION),
                 (0.056, 0.022, FUNDICION), (0.085, 0.0225, FUNDICION), (0.09, 0.0, FUNDICION)], lados=10)
        # Collar de vértebras con aros de oro.
        for i in range(3):
            z = 0.93 + i * 0.045
            c.torno(mastil(z), (0, 0, 1), [(0, 0.021, HUESO), (0.006, 0.031, HUESO), (0.026, 0.032, HUESO_CALIDO),
                                           (0.033, 0.023, HUESO)], lados=10)
            c.bola(mastil(z) + Vector((0, 0.034, 0.016)), (0.009, 0.016, 0.011), HUESO, u=6, v=4, giro=(-25, 0, 0))
            c.torno(mastil(z + 0.036), (0, 0, 1), [(0, 0.022, ORO_VIEJO), (0.004, 0.024, ORO_VIEJO), (0.0085, 0.022, ORO_VIEJO)], lados=10)
        arriba = mastil(MASTIL_ARRIBA)
        calavera(c, arriba + Vector((0.004, -0.030, 0.012)), 0.056, '-Y', columnas=18)
        hoja(c, arriba + Vector((-0.012, 0, 0.005)))

    o = pieza('Scythe', cuerpo)
    mano('Scythe_HandR', marco((0, 0, 0), giro=8), PUNO, muneca=(-14, 0, 12))
    mano('Scythe_HandL', marco((0, 0, 0), giro=-10), PUNO, izquierda=True, muneca=(-10, 0, 24))
    arriba = mastil(MASTIL_ARRIBA) + Vector((-0.012, 0, 0.005))
    lomo, punta = hoja_punto(arriba, 0.3, 0.0), hoja_punto(arriba, 1.0, 0.0)
    print(f'ARSENAL estela de la guadaña (x, y en Unity): lomo ({lomo.x:.3f}, {lomo.z:.3f}) punta ({punta.x:.3f}, {punta.z:.3f})')
    return o


# =========================================================================================== pistola
def guardamonte(c, puntos, radio, color=FUNDICION_LUZ):
    c.tubo([(p, radio) for p in puntos], lados=8, color=color, angulo=60)


def gatillo(c, y, z):
    c.perfil([(y - 0.004, z), (y + 0.004, z), (y + 0.002, z - 0.016), (y - 0.006, z - 0.020)], 0.006, ORO, bisel=0.0015)


def empunadura(c, y0, z0, color_canto, color_cacha, alto=0.10):
    """Empuñadura inclinada con cachas a los lados."""
    i = INCLINACION
    c.perfil([(y0 - 0.032, z0), (y0 + 0.024, z0), (y0 + 0.018, z0 - 0.036), (y0 + 0.016 - (alto - 0.04) * i, z0 - alto),
              (y0 - 0.040 - (alto - 0.04) * i, z0 - alto + 0.003), (y0 - 0.038, z0 - 0.050)], 0.030, color_canto, bisel=0.005,
             colores_lado=color_cacha)


def pistola():
    def armazon(c):
        c.perfil([(-0.040, 0.034), (0.024, 0.034), (0.032, 0.040), (0.150, 0.040), (0.150, 0.068), (-0.058, 0.068), (-0.066, 0.058)],
                 0.028, FUNDICION_LUZ, bisel=0.004)
        empunadura(c, 0.0, 0.042, FUNDICION_LUZ, HUESO)
        for lado in (-1, 1):  # medallón de oro en cada cacha
            rombo(c, (lado * 0.0158, -0.018, -0.016), 0.014, ORO)
            c.bola((lado * 0.0170, -0.018, -0.016), (0.0022, 0.0028, 0.0028), BRASA, u=6, v=4)
        guardamonte(c, [(0, 0.020, 0.034), (0, 0.046, 0.030), (0, 0.054, 0.016), (0, 0.044, 0.004), (0, 0.018, 0.002)], 0.0036)
        gatillo(c, 0.030, 0.034)
        c.perfil([(-0.058, 0.058), (-0.038, 0.062), (-0.050, 0.070), (-0.076, 0.064)], 0.022, FUNDICION_LUZ, bisel=0.003)  # cola
        c.caja((0, -0.064, 0.080), (0.009, 0.012, 0.018), ACERO, bisel=0.003, giro=(-22, 0, 0))                           # martillo

    def corredera(c):
        c.perfil([(-0.060, 0.068), (0.176, 0.068), (0.176, 0.097), (0.166, 0.107), (-0.052, 0.107), (-0.060, 0.099)], 0.032,
                 FUNDICION, bisel=0.0045)
        for lado in (-1, 1):
            c.caja((lado * 0.0162, 0.060, 0.090), (0.0024, 0.150, 0.0045), ORO, bisel=0.0009)            # ribete
            for i in range(4):                                                                         # estrías
                c.caja((lado * 0.0163, -0.046 + i * 0.008, 0.086), (0.0026, 0.0036, 0.026), TINTA, bisel=0.001)
        rombo(c, (-0.0168, 0.020, 0.086), 0.013, ORO)
        c.caja((0.0105, 0.040, 0.099), (0.0125, 0.040, 0.012), TINTA, bisel=0.002)                       # ventana
        c.caja((0, 0.160, 0.111), (0.005, 0.012, 0.009), ORO, bisel=0.0015)                              # mira delantera
        c.bola((0, 0.1575, 0.1155), (0.0022, 0.0022, 0.0022), BRASA, u=6, v=4)
        c.caja((0, -0.046, 0.111), (0.022, 0.009, 0.009), FUNDICION_LUZ, bisel=0.002)                    # mira trasera
        for lado in (-1, 1):
            c.bola((lado * 0.0065, -0.0505, 0.1145), (0.0019, 0.0019, 0.0019), BRASA, u=6, v=4)
        c.torno((0, 0.173, 0.085), (0, 1, 0), [(0, 0.0092, ACERO), (0.006, 0.0092, ACERO), (0.006, 0.0056, TINTA),
                                               (0.0015, 0.0056, TINTA), (0.0015, 0.0, TINTA)], lados=12)

    def cargador(c):
        i = INCLINACION
        c.perfil([(-0.030, 0.034), (0.008, 0.034), (0.008 - 0.094 * i, -0.060), (-0.030 - 0.094 * i, -0.060)], 0.020, FUNDICION,
                 bisel=0.002)
        c.perfil([(-0.054, -0.058), (-0.006, -0.060), (-0.004, -0.070), (-0.056, -0.069)], 0.032, ORO_VIEJO, bisel=0.003)
        c.torno((0, -0.026, 0.034), (0, 1, 0), [(0, 0.0045, ORO), (0.014, 0.0045, ORO), (0.021, 0.0, ORO)], lados=8)

    o = pieza('Pistol', armazon)
    pieza('Pistol_Slide', corredera, (0, 0, 0.085))
    pieza('Pistol_Mag', cargador, (0, -0.026, -0.058))
    mano('Pistol_HandR', marco((0.0, -0.014, -0.006), cabeceo=8), GATILLO, muneca=(-4, 0, -30))  # el antebrazo baja: la manga no tapa la esquina
    marcador('Pistol_Muzzle', (0, 0.182, 0.085))
    marcador('Pistol_Eject', (0.017, 0.040, 0.099))
    return o


# =========================================================================================== metralleta
def metralleta():
    def cajon(c):
        c.perfil([(-0.118, 0.040), (0.196, 0.040), (0.204, 0.050), (0.204, 0.090), (0.192, 0.102), (-0.104, 0.102), (-0.120, 0.088)],
                 0.042, FUNDICION_LUZ, bisel=0.005)
        c.perfil([(-0.090, 0.100), (0.172, 0.100), (0.168, 0.109), (-0.086, 0.109)], 0.024, FUNDICION, bisel=0.003)
        for lado in (-1, 1):
            c.caja((lado * 0.0212, 0.030, 0.074), (0.0024, 0.250, 0.005), ORO, bisel=0.0009)
            rombo(c, (lado * 0.0216, -0.060, 0.062), 0.016, ORO)
        c.caja((0, 0.160, 0.115), (0.006, 0.012, 0.012), ORO, bisel=0.0015)                              # mira delantera
        c.bola((0, 0.158, 0.1205), (0.0024, 0.0024, 0.0024), BRASA, u=6, v=4)
        c.caja((0, -0.080, 0.114), (0.024, 0.010, 0.010), FUNDICION, bisel=0.002)                        # mira trasera
        for lado in (-1, 1):
            c.bola((lado * 0.007, -0.085, 0.1175), (0.002, 0.002, 0.002), BRASA, u=6, v=4)
        # Camisa del cañón con aletas, y bocacha.
        perfil = [(0, 0.021, FUNDICION)]
        for k in range(4):
            y = 0.014 + k * 0.040
            perfil += [(y, 0.021, FUNDICION), (y + 0.003, 0.026, FUNDICION), (y + 0.012, 0.026, FUNDICION), (y + 0.015, 0.021, FUNDICION)]
        perfil += [(0.180, 0.021, ORO), (0.186, 0.023, ORO), (0.192, 0.017, ACERO), (0.214, 0.017, ACERO), (0.214, 0.010, TINTA),
                   (0.206, 0.010, TINTA), (0.206, 0.0, TINTA)]
        c.torno((0, 0.196, 0.072), (0, 1, 0), perfil, lados=10)
        empunadura(c, 0.0, 0.042, MADERA_OSCURA, MADERA)
        for lado in (-1, 1):
            c.bola((lado * 0.0158, -0.016, -0.012), (0.0025, 0.0032, 0.0032), ORO, u=6, v=4)
        guardamonte(c, [(0, 0.020, 0.040), (0, 0.046, 0.034), (0, 0.054, 0.020), (0, 0.044, 0.008), (0, 0.018, 0.006)], 0.0036)
        gatillo(c, 0.030, 0.040)
        # Puño delantero de madera, con su remate de oro.
        c.perfil([(0.196, 0.042), (0.238, 0.042), (0.234, -0.058), (0.200, -0.056)], 0.030, MADERA_OSCURA, bisel=0.006,
                 colores_lado=MADERA)
        c.perfil([(0.198, -0.052), (0.236, -0.054), (0.238, -0.066), (0.196, -0.064)], 0.034, ORO_VIEJO, bisel=0.003)
        c.caja((0, 0.120, 0.034), (0.028, 0.052, 0.022), FUNDICION, bisel=0.004)                           # brocal

    def cerrojo(c):
        c.caja((0.0215, 0.045, 0.082), (0.003, 0.052, 0.012), ACERO, bisel=0.001)
        c.torno((0.022, 0.062, 0.082), (1, 0, 0), [(0, 0.0045, ORO), (0.010, 0.0045, ORO), (0.012, 0.0072, ORO), (0.020, 0.0072, ORO),
                                                   (0.022, 0.0, ORO)], lados=10)

    def tambor(c):
        centro = Vector((0, 0.120, -0.018))
        c.torno(centro + Vector((-0.027, 0, 0)), (1, 0, 0),
                [(0, 0.0, TINTA), (0, 0.044, ORO_VIEJO), (0.003, 0.058, ORO_VIEJO), (0.009, 0.058, HUESO), (0.045, 0.058, ORO_VIEJO),
                 (0.051, 0.058, ORO_VIEJO), (0.054, 0.044, TINTA), (0.054, 0.0, TINTA)], lados=20, lado=(0, 0, 1))
        for lado in (-1, 1):
            rombo(c, centro + Vector((lado * 0.0275, 0, 0)), 0.026, ORO)
            c.bola(centro + Vector((lado * 0.029, 0, 0)), (0.003, 0.0045, 0.0045), BRASA, u=6, v=4)
            for k in range(6):
                a = math.radians(k * 60 + 30)
                c.bola(centro + Vector((lado * 0.0275, 0.050 * math.cos(a), 0.050 * math.sin(a))), (0.0024, 0.0030, 0.0030), ORO, u=6, v=4)
        c.caja((0, 0.120, 0.030), (0.026, 0.040, 0.026), FUNDICION, bisel=0.003)

    o = pieza('Smg', cajon)
    pieza('Smg_Bolt', cerrojo, (0.020, 0.045, 0.082))
    pieza('Smg_Mag', tambor, (0, 0.120, 0.040))
    mano('Smg_HandR', marco((0.0, -0.010, -0.010), cabeceo=8), GATILLO, muneca=(-4, 0, -28))
    mano('Smg_HandL', marco((0, 0.217, -0.004), cabeceo=-6, giro=-24), PUNO, izquierda=True, muneca=(-10, 0, -35))
    marcador('Smg_Muzzle', (0, 0.412, 0.072))
    marcador('Smg_Eject', (0.022, 0.050, 0.090))
    return o


# =========================================================================================== granada
def granada():
    # La cara mira al jugador; la palanca queda bajo los dedos.
    vuelta = Matrix.Translation((0, -0.004, 0)) @ Matrix.Rotation(math.radians(140), 4, 'Z') @ Matrix.Translation((0, 0.004, 0))

    def girar(c):
        for o in c.objs:
            o.data.transform(vuelta)

    def cuerpo(c):
        calavera(c, (0, 0.002, 0), 0.058, 'Y', columnas=30)
        # Fleje de hierro por detrás de la cara, con remaches de oro.
        aro = [(Vector((0.0385 * math.sin(a), -0.010, 0.0385 * math.cos(a) + 0.011)), 0.0036)
               for a in (2 * math.pi * k / 20 for k in range(20))]
        c.tubo(aro, lados=6, color=FUNDICION, cerrado=True, angulo=70)
        for k in range(0, 20, 4):
            p = aro[k][0]
            c.bola(p + (p - Vector((0, -0.010, 0.011))).normalized() * 0.0035, (0.0030, 0.0030, 0.0030), ORO, u=6, v=4)
        # Espoleta de oro.
        c.torno((0, -0.004, 0.040), (0, 0, 1), [(0, 0.020, FUNDICION), (0.006, 0.017, FUNDICION), (0.008, 0.014, ORO),
                                                (0.010, 0.016, ORO), (0.020, 0.016, ORO), (0.022, 0.012, ORO), (0.028, 0.012, ORO),
                                                (0.031, 0.0, ORO)], lados=12)
        girar(c)

    def palanca(c):
        camino = [(0.008, 0.0752), (-0.010, 0.0764), (-0.028, 0.0715), (-0.044, 0.0560), (-0.0525, 0.0330), (-0.0545, 0.0050),
                  (-0.0590, -0.0060)]
        fuera = [Vector(p) for p in camino]
        dentro_ = []
        for i, p in enumerate(fuera):
            a, b = fuera[max(i - 1, 0)], fuera[min(i + 1, len(fuera) - 1)]
            d = (b - a).normalized()
            dentro_.append(p + Vector((d.y, -d.x)) * -0.0032)
        puntos = [tuple(p) for p in fuera] + [tuple(p) for p in reversed(dentro_)]
        c.perfil(puntos, 0.015, FUNDICION_LUZ, bisel=0.0012)
        girar(c)

    def anilla(c):
        aro = [(Vector((0.0185 + 0.015 + 0.015 * math.cos(a), -0.004 + 0.003 * math.sin(a), 0.066 + 0.015 * math.sin(a))), 0.0022)
               for a in (2 * math.pi * k / 14 for k in range(14))]
        c.tubo(aro, lados=6, color=ORO, cerrado=True, angulo=70)
        c.tubo([((0.020, -0.004, 0.066), 0.0013), ((-0.016, -0.004, 0.066), 0.0013), ((-0.022, -0.004, 0.068), 0.0)], lados=6,
               color=ACERO, angulo=70)
        girar(c)

    o = pieza('Grenade', cuerpo)
    pieza('Grenade_Lever', palanca, (0, -0.010, 0.072))
    pieza('Grenade_Pin', anilla, (0.016, -0.004, 0.062))
    mano('Grenade_HandR', marco((0, 0, -0.012)), CUENCO, muneca=(0, 0, 8), agarre=Vector((0.002, 0.376, -0.054)))
    return o


# =========================================================================================== vistas y exportar
GRUPOS = ('Scythe', 'Pistol', 'Smg', 'Grenade')


def vistas(carpeta):
    sc = bpy.context.scene
    M.preparar_vista()
    sc.render.resolution_x, sc.render.resolution_y = 1000, 700
    todos = [o for o in bpy.data.objects if o.type == 'MESH']
    for grupo in GRUPOS:
        for conmanos in (False, True):
            suyos = [o for o in todos if o.name.split('_')[0] == grupo and (conmanos or '_Hand' not in o.name)]
            for o in todos:
                o.hide_render = o not in suyos
            pts = [o.matrix_world @ Vector(b) for o in suyos if '_Hand' not in o.name for b in o.bound_box]
            centro = sum(pts, Vector()) / len(pts)
            radio = max((p - centro).length for p in pts)
            for nombre, dirc in (('derecha', (1.0, -0.35, 0.35)), ('izquierda', (-1.0, -0.55, 0.45))):
                if conmanos and nombre == 'izquierda':
                    continue
                cam = bpy.data.objects.new('Camara', bpy.data.cameras.new('Camara'))
                sc.collection.objects.link(cam)
                d = Vector(dirc).normalized()
                cam.location = centro + d * radio * (4.2 if not conmanos else 5.5)
                cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
                cam.data.lens, cam.data.clip_start = 50, 0.01
                sc.camera = cam
                sc.render.filepath = os.path.join(carpeta, f'arma_{grupo}_{nombre}{"_manos" if conmanos else ""}.png')
                bpy.ops.render.render(write_still=True)
                bpy.data.objects.remove(cam)
    for o in todos:
        o.hide_render = False


def exportar(objs, ruta):
    """Los mismos ajustes que estilo.exportar (metros, Y arriba, -Z delante, normales propias, granvia_estilo)."""
    os.makedirs(os.path.dirname(ruta), exist_ok=True)
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(
        filepath=ruta, use_selection=True, object_types={'MESH', 'EMPTY'},
        axis_forward='-Z', axis_up='Y', apply_scale_options='FBX_SCALE_ALL', bake_space_transform=True,
        mesh_smooth_type='OFF', use_custom_props=True, colors_type='LINEAR', use_tspace=False,
        add_leaf_bones=False, bake_anim=False, use_mesh_modifiers=True)
    print('ARSENAL exportado', ruta)


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    E.limpiar()
    global escala
    for grupo, construir in zip(GRUPOS, (guadana, pistola, metralleta, granada)):
        escala = ESCALA[grupo]
        construir()
    for o in bpy.data.objects:
        if o.type == 'MESH':
            tope = E.PRESUPUESTO['mano' if '_Hand' in o.name else 'arma'][0]
            print(f'ARSENAL {o.name}: {E.triangulos(o)} triángulos')
    for grupo in GRUPOS:
        total = sum(E.triangulos(o) for o in bpy.data.objects if o.type == 'MESH' and o.name.split('_')[0] == grupo and '_Hand' not in o.name)
        aviso = '' if total <= E.PRESUPUESTO['arma'][0] else '  ¡SE PASA DEL TOPE!'
        print(f'ARSENAL total {grupo} sin manos: {total} (tope {E.PRESUPUESTO["arma"][0]}){aviso}')
    if argv:
        os.makedirs(argv[0], exist_ok=True)
        vistas(argv[0])
    objs = [o for o in bpy.data.objects if o.type in ('MESH', 'EMPTY')]
    exportar(objs, E.ruta_assets('Resources/Arsenal/Arsenal.fbx'))


if __name__ == '__main__':
    main()
