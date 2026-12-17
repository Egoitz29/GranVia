"""Mobiliario urbano pequeño de la Gran Vía (tarea B4): banco, bolardo, papelera, farola, jardinera, caja de
servicios, sombrilla, terraza (mesa y sillas) y carrito del café. Sigue Docs/GuiaDeEstilo.md con estilo.py y
las ayudas de calle.py.

    blender -b -P Tools/Blender/City/props.py -- [Pieza ...] [--sin-vista]

Escribe Assets/_Project/Art/City/Models/<Pieza>.fbx (con _LOD0.._LOD2) y Docs/Estilo/Calle/<Pieza>.png.
StreetArtPreparer («Gran Vía › Preparar el arte de la calle») monta los prefabs y el StreetKit.

Huellas que respeta cada pieza (StreetDresser.cs las usa para que la gente las rodee):
  Banco 3 círculos de 0,42 m a ±0,6 m a lo largo de X (frente a -Y) · Bolardo 0,16 · Papelera 0,32 ·
  Farola 0,25 (el foco de luz va a 4,75 m, CityLights.LampHeight) · Jardinera 0,6 · CajaServicios 0,5 ·
  Terraza 1,25 (la sombrilla se planta en su centro, atravesando la mesa) · CarritoCafe 1,5 (el vapor sale a
  1,55 m sobre su centro, CityLife).
"""

import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import calle as C  # noqa: E402

E = C.E
PI = math.pi
F, FL, V, VL, L, M = 'fundicion', 'fundicion_luz', 'verde_forja', 'verde_forja_luz', 'laton', 'madera'


def biselado(d):
    """Bisel de la guía en LOD0; sin bisel en los LOD lejanos."""
    return None if d == 0 else 0


# ------------------------------------------------------------------------------------------ Bolardo
def bolardo(d):
    """Bolardo de fundición engordado: plinto ancho, fuste que se estrecha, anillo de latón y cabeza en cúpula
    con botón (el de la muestra de A0)."""
    if d == 2:
        perfil = [(0.17, 0.0, F), (0.17, 0.06, F), (0.12, 0.15, F), (0.106, 0.69, L), (0.106, 0.76, F),
                  (0.06, 0.92, F), (0.0, 0.95, F)]
        return C.terminar(E.torno('Bolardo', perfil, lados=6), 0.1, 0.65)
    c = 0.012 if d == 0 else 0.0
    perfil = [(0.17, 0.0, F)]
    perfil += [(0.17, 0.06 - c, F), (0.17 - c, 0.06, F)] if c else [(0.17, 0.06, F)]
    perfil += [(0.128, 0.09, F), (0.12, 0.15, F), (0.104, 0.68, F)]
    if c:
        perfil += [(0.104 + c, 0.68 + c, L), (0.124, 0.70, L), (0.124, 0.75, L), (0.104 + c, 0.77 - c, F)]
    else:
        perfil += [(0.124, 0.69, L), (0.124, 0.76, F)]
    perfil += [(0.096, 0.79, F), (0.114, 0.81, F)]
    cupula = [(0.11, 0.845), (0.092, 0.885), (0.06, 0.915), (0.03, 0.93)]
    perfil += [(r, z, F) for r, z in (cupula if d == 0 else cupula[1::2])]
    if d == 0:
        perfil[-1] = (0.03, 0.93, L)
        perfil += [(0.034, 0.95, L), (0.0, 0.965, L)]
    else:
        perfil += [(0.0, 0.955, F)]
    return C.terminar(E.torno('Bolardo', perfil, lados=(12, 8)[d]), 0.1, 0.65)


# ----------------------------------------------------------------------------------------- Papelera
def papelera(d):
    """Papelera madrileña: cubo verde con borde y banda, colgado de un poste de fundición por detrás."""
    T = 'tinta_parda'
    py = 0.262  # poste, detrás del cubo
    if d == 0:
        cubo = [(0.15, 0.36, V), (0.20, 0.46, V), (0.205, 0.60, VL), (0.216, 0.61, VL),
                (0.216, 0.65, V), (0.207, 0.66, V), (0.212, 0.86, FL), (0.226, 0.875, FL), (0.226, 0.925, FL),
                (0.21, 0.94, T), (0.185, 0.94, T), (0.185, 0.84, T), (0.0, 0.84, T)]
    elif d == 1:
        cubo = [(0.15, 0.36, V), (0.20, 0.45, V), (0.21, 0.87, FL), (0.225, 0.88, FL), (0.225, 0.93, T),
                (0.185, 0.93, T), (0.0, 0.86, T)]
    else:
        cubo = [(0.16, 0.36, V), (0.21, 0.45, V), (0.222, 0.93, T), (0.0, 0.88, T)]
    partes = [E.torno('Cubo', cubo, lados=(12, 8, 6)[d])]
    partes.append(C.tubo('Poste', (0, py, 0), (0, py, 1.04), 0.036, F, lados=(8, 6, 4)[d]))
    if d == 0:
        pie = E.torno('Pie', [(0.065, 0.0, F), (0.065, 0.035, F), (0.036, 0.075, F)], lados=8)
        partes.append(C.transformar(pie, (0, py, 0)))
        remate = E.torno('Remate', [(0.046, 1.03, L), (0.046, 1.05, L), (0.026, 1.075, L), (0.0, 1.082, L)], lados=8)
        partes.append(C.transformar(remate, (0, py, 0)))
    for z in ((0.52, 0.80) if d == 0 else (0.66,) if d == 1 else ()):
        partes.append(C.caja_en('Abrazadera', (0.07, 0.10, 0.05), (0, 0.215, z), F, bisel=biselado(d)))
    return C.terminar(C.unir(partes, 'Papelera'))


# ------------------------------------------------------------------------------------------- Farola
FAROLA_ALTO = 5.5


def farola(d):
    """Farola de fundición de las de Madrid: plinto, fuste estriado que adelgaza con anillos de latón,
    travesaño de apoyo de escalera y farol hexagonal más ancho arriba con tejadillo y remate. El cristal va
    aparte (farola_luz)."""
    if d == 0:
        fuste = [(0.30, 0.00, F), (0.30, 0.28, F), (0.28, 0.30, F), (0.25, 0.33, F), (0.25, 0.60, F),
                 (0.23, 0.62, F), (0.17, 0.74, F), (0.155, 0.80, L), (0.175, 0.82, L), (0.175, 0.88, L),
                 (0.155, 0.90, F), (0.125, 0.96, F), (0.10, 3.40, F), (0.13, 3.44, L), (0.13, 3.52, L),
                 (0.10, 3.56, F), (0.085, 3.62, F), (0.085, 4.02, F), (0.12, 4.10, F), (0.18, 4.20, F),
                 (0.22, 4.27, L), (0.22, 4.33, L), (0.17, 4.36, L), (0.0, 4.37, L)]
        tejado = [(0.285, 5.00, F), (0.30, 5.03, F), (0.30, 5.07, F), (0.27, 5.10, F), (0.13, 5.27, F),
                  (0.07, 5.31, L), (0.07, 5.35, L), (0.04, 5.38, L), (0.055, 5.42, L), (0.0, FAROLA_ALTO, L)]
    elif d == 1:
        fuste = [(0.30, 0.00, F), (0.30, 0.30, F), (0.25, 0.33, F), (0.25, 0.62, F), (0.16, 0.78, L),
                 (0.17, 0.90, F), (0.12, 0.96, F), (0.10, 3.42, L), (0.12, 3.54, F), (0.085, 3.60, F),
                 (0.085, 4.02, F), (0.20, 4.24, L), (0.22, 4.33, L), (0.0, 4.37, L)]
        tejado = [(0.30, 5.00, F), (0.30, 5.07, F), (0.13, 5.27, F), (0.06, 5.33, L), (0.0, 5.48, L)]
    else:
        fuste = [(0.28, 0.0, F), (0.28, 0.6, F), (0.12, 0.9, F), (0.09, 4.0, F), (0.22, 4.33, F), (0.0, 4.36, F)]
        tejado = [(0.29, 5.0, F), (0.29, 5.06, F), (0.0, 5.45, F)]
    partes = [E.torno('Fuste', fuste, lados=(8, 6, 6)[d], desfase=PI / 8 if d == 0 else 0.0),
              E.torno('Tejado', tejado, lados=6)]
    if d < 2:  # travesaño de apoyo de escalera
        partes.append(C.caja_en('Travesano', (0.74, 0.05, 0.05), (0, 0, 3.86), F, bisel=biselado(d)))
    if d == 0:
        for x in (-0.39, 0.39):
            partes.append(C.bola('Pomo', (x, 0, 3.86), (0.042, 0.042, 0.042), L, subdiv=0))
        for i in range(6):  # montantes del farol, en las aristas del cristal
            a = 2 * PI * i / 6
            p = (0.18 * math.cos(a), 0.18 * math.sin(a), 4.36)
            q = (0.262 * math.cos(a), 0.262 * math.sin(a), 5.00)
            partes.append(C.caja_entre('Montante', p, q, (0.035, 0.035), F, bisel=0))
    return C.terminar(C.unir(partes, 'Farola'), 0.12, 0.7, FAROLA_ALTO)


def farola_luz(d):
    """El cristal del farol: crema de día; de noche lo enciende el material de farola (Glow) y se apaga con
    la ciudad, igual que la luz de CityLights."""
    o = E.torno('FarolaLuz', [(0.165, 4.36, 'toldo_crema'), (0.25, 5.00, 'toldo_crema'), (0.0, 5.005, 'toldo_crema')],
                lados=6)
    E.luz_propia(o, 1.0)
    return C.terminar(o, 0, 1, FAROLA_ALTO)


# -------------------------------------------------------------------------------------------- Banco
# Perfil del costado (y, z): frente a -Y. Pata delantera, arco, pata trasera, respaldo inclinado, asiento,
# reposabrazos.
COSTADO = [(-0.33, 0.00), (-0.19, 0.00), (-0.15, 0.30), (0.09, 0.30), (0.17, 0.00), (0.33, 0.00), (0.27, 0.40),
           (0.37, 0.90), (0.27, 0.92), (0.15, 0.44), (-0.24, 0.44), (-0.24, 0.64), (-0.33, 0.64), (-0.31, 0.40)]
COSTADO_SIMPLE = [(-0.33, 0.0), (-0.18, 0.0), (-0.15, 0.3), (0.1, 0.3), (0.18, 0.0), (0.33, 0.0), (0.37, 0.9),
                  (0.26, 0.92), (0.15, 0.44), (-0.31, 0.44)]
BANCO_X = 0.80          # costados
BANCO_LARGO = 1.90      # listones


def banco(d):
    """Banco de forja verde y listones de madera, gordo y con reposabrazos."""
    b = biselado(d)
    partes = []
    for x in (-BANCO_X, BANCO_X):
        partes.append(C.prisma('Costado', COSTADO if d < 2 else COSTADO_SIMPLE, 0.075, V, 'X', bisel=b, centro=x))
        if d < 2:
            partes.append(C.caja_en('Brazo', (0.09, 0.58, 0.06), (x, -0.07, 0.67), V, bisel=b))
    # Respaldo: a lo largo del canto delantero del poste del respaldo, de (0.15, 0.44) a (0.27, 0.92).
    du, dz = 0.12, 0.48
    largo = math.hypot(du, dz)
    nu, nz = -dz / largo, du / largo
    giro = (-math.atan2(du, dz), 0, 0)

    def en_respaldo(t, separa):
        return (0, 0.15 + du * t + nu * separa, 0.44 + dz * t + nz * separa)

    if d < 2:
        for y in (-0.185, -0.06, 0.065):
            partes.append(C.caja_en('Liston', (BANCO_LARGO, 0.115, 0.05), (0, y, 0.465), M, bisel=b))
        for t in (0.42, 0.78):
            partes.append(C.caja_en('Liston', (BANCO_LARGO, 0.045, 0.15), en_respaldo(t, 0.028), M, giro, bisel=b))
    else:
        partes.append(C.caja_en('Asiento', (BANCO_LARGO, 0.37, 0.05), (0, -0.055, 0.465), M, bisel=0))
        partes.append(C.caja_en('Respaldo', (BANCO_LARGO, 0.045, 0.34), en_respaldo(0.6, 0.028), M, giro, bisel=0))
    if d == 0:
        partes.append(C.tubo('Travesano', (-BANCO_X, -0.03, 0.37), (BANCO_X, -0.03, 0.37), 0.025, V, lados=6))
    return C.terminar(C.unir(partes, 'Banco'), 0.1, 0.7)


# ---------------------------------------------------------------------------------------- Jardinera
def jardinera(d):
    """Jardinera de piedra con borde claro y una mata en tres volúmenes con flores."""
    b = biselado(d)
    if d < 2:
        partes = [C.caja_en('Pie', (1.16, 0.60, 0.08), (0, 0, 0.04), 'granito_oscuro', bisel=b),
                  C.caja_en('Cuerpo', (1.08, 0.52, 0.38), (0, 0, 0.27), 'losa_oscura', bisel=b),
                  C.caja_en('Borde', (1.18, 0.62, 0.06), (0, 0, 0.47), 'cornisa', bisel=b)]
    else:
        partes = [C.caja_en('Cuerpo', (1.16, 0.60, 0.50), (0, 0, 0.25), 'losa_oscura', bisel=0)]
    if d == 0:
        partes.append(C.caja_en('Tierra', (1.02, 0.46, 0.02), (0, 0, 0.505), 'tierra', bisel=0))
        matas = [((-0.30, 0.00, 0.70), (0.33, 0.26, 0.30), 'hoja'),
                 ((0.06, 0.02, 0.78), (0.36, 0.28, 0.36), 'hoja_luz'),
                 ((0.36, -0.02, 0.68), (0.27, 0.23, 0.26), 'hoja_sombra')]
        for i, (c, r, color) in enumerate(matas):
            partes.append(C.bola('Mata', c, r, color, subdiv=1, semilla=i + 1, rugosidad=0.08))
        flores = [(-0.40, -0.70, 0.35), (-0.15, -0.55, 0.6), (0.05, -0.75, 0.25), (0.25, -0.6, 0.55),
                  (0.45, -0.72, 0.3), (-0.05, -0.2, 0.95), (0.30, 0.3, 0.8)]
        for i, (fx, fy, fz) in enumerate(flores):
            # Sobre la superficie de la mata más cercana.
            c, r, _ = min(matas, key=lambda m: abs(m[0][0] - fx))
            dx, dy, dz = (fx - c[0]) / r[0], fy, fz
            n = math.sqrt(dx * dx + dy * dy + dz * dz)
            p = (c[0] + r[0] * dx / n * 0.97, c[1] + r[1] * dy / n * 0.97, c[2] + r[2] * dz / n * 0.97)
            partes.append(C.bola('Flor', p, (0.055, 0.055, 0.05), 'flor_roja' if i % 3 else 'flor_amarilla', subdiv=0))
    elif d == 1:
        partes.append(C.bola('Mata', (-0.15, 0.0, 0.74), (0.48, 0.28, 0.34), 'hoja', subdiv=1, semilla=1, rugosidad=0.06))
        partes.append(C.bola('Mata', (0.33, -0.01, 0.69), (0.28, 0.24, 0.27), 'hoja_sombra', subdiv=1, semilla=3,
                             rugosidad=0.06))
    else:
        partes.append(C.bola('Mata', (0.0, 0.0, 0.72), (0.56, 0.29, 0.34), 'hoja', subdiv=1, semilla=1))
    return C.terminar(C.unir(partes, 'Jardinera'), 0.1, 0.7)


# ----------------------------------------------------------------------------------- Caja de servicios
def caja_servicios(d):
    """Armario de servicios: zócalo de granito, cuerpo de zinc, dos puertas de acero, tejadillo de pizarra,
    rejilla y aviso amarillo."""
    b = biselado(d)
    partes = [C.caja_en('Zocalo', (0.90, 0.42, 0.10), (0, 0, 0.05), 'granito_oscuro', bisel=b),
              C.caja_en('Cuerpo', (0.84, 0.36, 1.08), (0, 0, 0.64), 'zinc', bisel=b),
              C.caja_en('Tejado', (0.92, 0.44, 0.07), (0, 0, 1.215), 'pizarra', bisel=b)]
    if d < 2:
        for x in (-0.20, 0.20):
            partes.append(C.caja_en('Puerta', (0.37, 0.03, 0.90), (x, -0.18, 0.65), 'acero', bisel=b))
        partes.append(C.prisma('Aviso', [(-0.27, 0.95), (-0.13, 0.95), (-0.20, 1.07)], 0.01, 'cartel_amarillo', 'Y',
                               bisel=0, centro=-0.2))
    if d == 0:
        for x in (-0.06, 0.06):
            partes.append(C.caja_en('Tirador', (0.03, 0.03, 0.13), (x, -0.205, 0.72), F, bisel=0))
        for x in (-0.20, 0.20):
            for k in range(3):
                partes.append(C.caja_en('Rejilla', (0.26, 0.012, 0.024), (x, -0.198, 0.27 + 0.05 * k), F, bisel=0))
        partes.append(C.caja_en('Marca', (0.014, 0.012, 0.045), (-0.20, -0.206, 0.995), 'tinta', bisel=0))
    return C.terminar(C.unir(partes, 'CajaServicios'), 0.1, 0.7)


# ----------------------------------------------------------------------------------------- Sombrilla
def lona_redonda(nombre, sectores, perfil, grosor, faldon, colores, festones=True, por_debajo=True):
    """Toldo de sombrilla por gajos de colores alternos. perfil: [(r, z), ...] del vértice (r = 0) al borde.
    Lleva cara de abajo (se ve al pasar por debajo) y faldón con festones."""
    import bmesh
    bm = bmesh.new()
    caras = []  # (cara, color)

    def anillos(baja, encoge):
        res = []
        for r, z in perfil:
            if r <= 1e-5:
                res.append([bm.verts.new((0, 0, z - baja))] * sectores)
            else:
                rr = r * encoge
                res.append([bm.verts.new((rr * math.cos(2 * PI * i / sectores), rr * math.sin(2 * PI * i / sectores),
                                          z - baja)) for i in range(sectores)])
        return res

    def cara(vs, color, al_reves=False):
        vs = list(reversed(vs)) if al_reves else vs
        unicos = []
        for v in vs:
            if v not in unicos:
                unicos.append(v)
        caras.append((bm.faces.new(unicos), color))

    arriba = anillos(0.0, 1.0)
    abajo = anillos(grosor, 0.985) if por_debajo else None
    for i in range(sectores):
        j = (i + 1) % sectores
        color = colores[i % len(colores)]
        for k in range(len(perfil) - 1):
            cara((arriba[k][i], arriba[k + 1][i], arriba[k + 1][j], arriba[k][j]), color)
            if abajo:
                cara((abajo[k][i], abajo[k + 1][i], abajo[k + 1][j], abajo[k][j]), color, al_reves=True)
        if faldon > 0:
            for encoge, al_reves in ((1.0, False), (0.985, True)):
                r, z = perfil[-1]
                r *= encoge
                ti = (r * math.cos(2 * PI * i / sectores), r * math.sin(2 * PI * i / sectores), z)
                tj = (r * math.cos(2 * PI * j / sectores), r * math.sin(2 * PI * j / sectores), z)
                vs = [bm.verts.new(ti), bm.verts.new((ti[0], ti[1], z - faldon))]
                if festones:
                    vs.append(bm.verts.new(((ti[0] + tj[0]) / 2, (ti[1] + tj[1]) / 2, z - faldon * 1.6)))
                vs += [bm.verts.new((tj[0], tj[1], z - faldon)), bm.verts.new(tj)]
                cara(vs, color, al_reves)
    zs = [v.co.z for v in bm.verts]
    for f, color in caras:
        E._pintar_caras(bm, [f], color, min(zs), max(zs))
    o = E._objeto(nombre, bm)
    C.triangular_ngons(o)
    return o


def sombrilla(d):
    """Sombrilla de terraza: gajos crema y rojo con faldón festoneado, varillas, mástil de madera y pie de
    fundición. Se planta en el centro de la mesa de la terraza."""
    MO = 'madera_oscura'
    perfiles = ([(0, 2.64), (0.42, 2.55), (0.85, 2.42), (1.55, 2.19)], [(0, 2.64), (0.85, 2.42), (1.55, 2.19)],
                [(0, 2.64), (1.55, 2.19)])
    lona = lona_redonda('Lona', (12, 8, 8)[d], perfiles[d], 0.03, (0.12, 0.12, 0)[d], ('toldo_crema', 'toldo_rojo'),
                        festones=d == 0)
    E.viento(lona, 1.0)
    partes = [lona, C.tubo('Mastil', (0, 0, 0), (0, 0, 2.62), 0.03, M, lados=(8, 6, 4)[d])]
    if d < 2:
        partes.append(E.torno('Pie', [(0.22, 0.0, F), (0.22, 0.05, F), (0.16, 0.09, F), (0.05, 0.12, F), (0.04, 0.16, F),
                                      (0.0, 0.165, F)], lados=(10, 8)[d]))
        partes.append(E.torno('Remate', [(0.045, 2.60, MO), (0.045, 2.67, MO), (0.025, 2.71, MO), (0.0, 2.75, MO)],
                              lados=(8, 6)[d]))
    else:
        partes.append(E.torno('Pie', [(0.22, 0.0, F), (0.22, 0.06, F), (0.0, 0.14, F)], lados=6))
    if d == 0:
        partes.append(E.torno('Cubo', [(0.055, 2.28, F), (0.06, 2.32, F), (0.06, 2.38, F), (0.0, 2.40, F)], lados=8))
        for i in range(0, 12, 2):  # varillas por debajo de la lona, de dos tramos
            a = 2 * PI * i / 12
            c, s = math.cos(a), math.sin(a)
            p0, p1, p2 = (0.05 * c, 0.05 * s, 2.34), (0.83 * c, 0.83 * s, 2.37), (1.50 * c, 1.50 * s, 2.15)
            partes.append(C.tubo('Varilla', p0, p1, 0.02, M, lados=4))
            partes.append(C.tubo('Varilla', p1, p2, 0.02, M, lados=4))
    return C.terminar(C.unir(partes, 'Sombrilla'), 0.08, 0.7)


# ------------------------------------------------------------------------------------------- Terraza
def mesa(d):
    W = 'cornisa'
    if d == 0:
        tablero = [(0.355, 0.70, F), (0.385, 0.715, W), (0.385, 0.745, W), (0.37, 0.76, W), (0.0, 0.762, W)]
    elif d == 1:
        tablero = [(0.36, 0.70, F), (0.385, 0.715, W), (0.385, 0.76, W), (0.0, 0.762, W)]
    else:
        tablero = [(0.385, 0.70, W), (0.385, 0.76, W), (0.0, 0.762, W)]
    partes = [E.torno('Tablero', tablero, lados=(16, 10, 6)[d]),
              C.tubo('Pedestal', (0, 0, 0.03), (0, 0, 0.70), 0.045, F, lados=(8, 6, 4)[d])]
    if d < 2:
        for a in (PI / 4, 3 * PI / 4):
            partes.append(C.caja_en('Pie', (0.64, 0.07, 0.05), (0, 0, 0.025), F, (0, 0, a), bisel=biselado(d)))
    else:
        partes.append(E.torno('Pie', [(0.25, 0.0, F), (0.25, 0.04, F), (0.0, 0.05, F)], lados=6))
    return partes


def silla(d):
    """Silla de bistró: patas de fundición, asiento y respaldo de listones de madera. Frente a -Y."""
    b = biselado(d)
    seccion = (0.045, 0.045)
    partes = []
    for x in (-0.185, 0.185):
        partes.append(C.caja_entre('Pata', (x, -0.17, 0.0), (x, -0.16, 0.44), seccion, F, bisel=b))
        partes.append(C.caja_entre('Pata', (x, 0.15, 0.0), (x, 0.25, 0.88), seccion, F, bisel=b))
    partes.append(C.caja_en('Asiento', (0.46, 0.43, 0.045), (0, 0, 0.46), M, bisel=b))
    inclina = math.atan2(0.10, 0.88)
    for z, h in (((0.66, 0.07), (0.80, 0.07)) if d < 2 else ((0.73, 0.20),)):
        y = 0.15 + 0.10 * z / 0.88 - 0.03
        partes.append(C.caja_en('Respaldo', (0.42, 0.03, h), (0, y, z), M, (-inclina, 0, 0), bisel=b))
    return C.unir(partes, 'Silla')


# Sillas alrededor de la mesa: ángulo, distancia al centro y desvío (no están puestas con escuadra).
SILLAS = [(math.radians(20), 0.72, math.radians(8)), (math.radians(145), 0.70, math.radians(-10)),
          (math.radians(262), 0.74, math.radians(5))]


def terraza(d):
    """Mesa de velador con tablero claro y tres sillas mirándola."""
    partes = mesa(d)
    for a, dist, desvio in SILLAS:
        s = silla(d)
        partes.append(C.transformar(s, (dist * math.cos(a), dist * math.sin(a), 0), (0, 0, a - PI / 2 + desvio)))
    return C.terminar(C.unir(partes, 'Terraza'), 0.08, 0.7)


# ------------------------------------------------------------------------------------ Carrito del café
def boveda(nombre, x0, x1, tiras, arco, grosor, faldon, colores, festones=True):
    """Toldo abovedado a rayas a lo largo de X. arco: [(y, z), ...] de delante (-Y) a detrás. Cara de abajo,
    cantos en los extremos y faldones delante y detrás."""
    import bmesh
    bm = bmesh.new()
    caras = []
    xs = [x0 + (x1 - x0) * s / tiras for s in range(tiras + 1)]
    arriba = [[bm.verts.new((x, y, z)) for y, z in arco] for x in xs]
    abajo = [[bm.verts.new((x, y, z - grosor)) for y, z in arco] for x in xs]

    def cara(vs, color, al_reves=False):
        caras.append((bm.faces.new(list(reversed(vs)) if al_reves else vs), color))

    for s in range(tiras):
        color = colores[s % len(colores)]
        for k in range(len(arco) - 1):
            cara((arriba[s][k], arriba[s + 1][k], arriba[s + 1][k + 1], arriba[s][k + 1]), color)
            cara((abajo[s][k], abajo[s + 1][k], abajo[s + 1][k + 1], abajo[s][k + 1]), color, al_reves=True)
        for lado, k in ((-1, 0), (1, len(arco) - 1)):
            y, z = arco[k]
            for dentro in (False, True):
                yy = y - lado * 0.012 if dentro else y
                vs = [bm.verts.new((xs[s], yy, z)), bm.verts.new((xs[s], yy, z - faldon))]
                if festones:
                    vs.append(bm.verts.new(((xs[s] + xs[s + 1]) / 2, yy, z - faldon * 1.6)))
                vs += [bm.verts.new((xs[s + 1], yy, z - faldon)), bm.verts.new((xs[s + 1], yy, z))]
                # Delante (lado -1) mira a -Y por fuera; detrás, a +Y.
                cara(vs, color, al_reves=(lado > 0) != dentro)
    for s, al_reves in ((0, False), (tiras, True)):  # cantos de los extremos (miran a -X y a +X)
        color = colores[(0 if s == 0 else tiras - 1) % len(colores)]
        for k in range(len(arco) - 1):
            cara((arriba[s][k], arriba[s][k + 1], abajo[s][k + 1], abajo[s][k]), color, al_reves)
    zs = [v.co.z for v in bm.verts]
    for f, color in caras:
        E._pintar_caras(bm, [f], color, min(zs), max(zs))
    o = E._objeto(nombre, bm)
    C.triangular_ngons(o)
    return o


def rueda(d, x, y):
    """Rueda grande de radios rojos y llanta oscura, en el plano XZ, apoyada en el suelo."""
    lados = (16, 10, 6)[d]
    R = 'toldo_rojo'
    if d < 2:
        partes = [C.anillo('Llanta', 0.36, 0.315, 0.06, F, lados), C.anillo('Aro', 0.315, 0.285, 0.045, R, lados)]
        n = (4, 2)[d]
        for k in range(n):
            partes.append(C.caja_en('Radio', (0.60, 0.035, 0.03), (0, 0, 0), R, (0, 0, k * PI / n), bisel=0))
        partes.append(E.torno('Cubo', [(0.06, -0.04, L), (0.06, 0.05, L), (0.03, 0.075, L), (0.0, 0.08, L)], lados=8))
    else:
        partes = [E.torno('Rueda', [(0.36, -0.03, F), (0.36, 0.03, R), (0.0, 0.035, R)], lados=lados)]
    o = C.unir(partes, 'Rueda')
    # El cubo hacia fuera: +Z local pasa a -Y (rueda delantera) o a +Y (trasera).
    return C.transformar(o, (x, y, 0.36), (PI / 2 if y < 0 else -PI / 2, 0, 0))


def carrito(d):
    """Carrito del café: caja verde con moldura de latón y panel crema con una taza, mostrador de madera,
    ruedas rojas, varas para empujarlo, toldo abovedado a rayas y la cafetera de latón (de ella sale el vapor
    que pone CityLife a 1,55 m). Frente (el lado de servir) a -Y."""
    b = biselado(d)
    Cr, R, MO, W = 'toldo_crema', 'toldo_rojo', 'madera_oscura', 'cornisa'
    partes = [C.caja_en('Chasis', (1.24, 0.62, 0.06), (0, 0, 0.31), F, bisel=b),
              C.caja_en('Cuerpo', (1.30, 0.70, 0.62), (0, 0, 0.65), 'toldo_verde', bisel=b),
              C.caja_en('Mostrador', (1.42, 0.82, 0.05), (0, 0, 1.005), M, bisel=b)]
    if d < 2:
        partes.append(C.caja_en('Moldura', (1.34, 0.74, 0.04), (0, 0, 0.96), L, bisel=b))
        partes.append(C.caja_en('Panel', (0.62, 0.02, 0.36), (-0.28, -0.355, 0.64), Cr, bisel=0))
        partes.append(C.prisma('Taza', [(-0.37, 0.53), (-0.19, 0.53), (-0.17, 0.73), (-0.39, 0.73)], 0.012, MO, 'Y',
                               bisel=0, centro=-0.371))
    if d == 0:
        asa = C.anillo('Asa', 0.055, 0.03, 0.012, MO, 8)
        partes.append(C.transformar(asa, (-0.17, -0.371, 0.635), (PI / 2, 0, 0)))
        partes.append(C.caja_en('Plato', (0.30, 0.012, 0.025), (-0.28, -0.371, 0.51), MO, bisel=0))
    for y in (-0.42, 0.42):
        partes.append(rueda(d, 0.34, y))
    if d < 2:
        partes.append(C.tubo('Eje', (0.34, -0.40, 0.36), (0.34, 0.40, 0.36), 0.025, F, lados=6))
    for y in (-0.26, 0.26):
        partes.append(C.caja_en('Pata', (0.05, 0.05, 0.30), (-0.56, y, 0.15), F, bisel=0))
    if d < 2:
        for y in (-0.27, 0.27):
            partes.append(C.tubo('Vara', (-0.62, y, 0.82), (-0.98, y, 0.93), 0.022, F, lados=6))
        partes.append(C.tubo('Agarre', (-0.98, -0.33, 0.93), (-0.98, 0.33, 0.93), 0.032, M, lados=8))
    for x in (-0.64, 0.64):
        for y in (-0.34, 0.34):
            partes.append(C.tubo('Poste', (x, y, 1.03), (x, y, 2.03), 0.025, F, lados=(8, 6, 4)[d]))
    if d < 2:
        n = (7, 4)[d]
        arco = [(0.52 * math.sin(PI * (k / (n - 1) - 0.5)), 2.02 + 0.15 * math.cos(PI * (k / (n - 1) - 0.5)))
                for k in range(n)]
        toldo = boveda('Toldo', -0.78, 0.78, (10, 6)[d], arco, 0.03, 0.13, (R, Cr), festones=d == 0)
    else:
        toldo = C.caja_en('Toldo', (1.56, 1.04, 0.10), (0, 0, 2.08), R, bisel=0)
    E.viento(toldo, 1.0)
    partes.append(toldo)
    # La cafetera, en el centro del carrito: el vapor sale justo encima.
    if d == 0:
        cafetera = [(0.12, 1.03, F), (0.12, 1.07, F), (0.135, 1.08, L), (0.135, 1.30, L), (0.12, 1.33, L),
                    (0.10, 1.35, L), (0.06, 1.39, L), (0.035, 1.40, F), (0.035, 1.44, F), (0.05, 1.46, F), (0.0, 1.48, F)]
    elif d == 1:
        cafetera = [(0.12, 1.03, F), (0.135, 1.08, L), (0.135, 1.31, L), (0.07, 1.39, L), (0.04, 1.44, F), (0.0, 1.48, F)]
    else:
        cafetera = [(0.13, 1.03, L), (0.13, 1.31, L), (0.0, 1.46, L)]
    partes.append(C.transformar(E.torno('Cafetera', cafetera, lados=(10, 8, 6)[d]), (0, 0.06, 0)))
    if d == 0:
        partes.append(C.tubo('Grifo', (0, -0.06, 1.17), (0, -0.16, 1.13), 0.02, L, lados=6))
    tazas = [(0.42, -0.22), (0.53, -0.20), (0.47, -0.10), (0.58, -0.08)] if d == 0 else [(0.48, -0.18)] if d == 1 else []
    for tx, ty in tazas:
        taza = E.torno('Taza', [(0.035, 1.03, W), (0.045, 1.11, W), (0.038, 1.11, 'tinta_parda'), (0.0, 1.10, 'tinta_parda')],
                       lados=8)
        partes.append(C.transformar(taza, (tx, ty, 0)))
    return C.terminar(C.unir(partes, 'CarritoCafe'), 0.1, 0.7)


# ------------------------------------------------------------------------------------------- Piezas
PIEZAS = {
    'Bolardo': lambda: E.lods('Bolardo', bolardo, 'pequeno'),
    'Papelera': lambda: E.lods('Papelera', papelera, 'pequeno'),
    'Farola': lambda: E.lods('Farola', farola, 'mediano') + E.lods('FarolaLuz', farola_luz, 'pequeno'),
    'Banco': lambda: E.lods('Banco', banco, 'mediano'),
    'Jardinera': lambda: E.lods('Jardinera', jardinera, 'mediano'),
    'CajaServicios': lambda: E.lods('CajaServicios', caja_servicios, 'mediano'),
    'Sombrilla': lambda: E.lods('Sombrilla', sombrilla, 'mediano'),
    'Terraza': lambda: E.lods('Terraza', terraza, 'grande'),
    'CarritoCafe': lambda: E.lods('CarritoCafe', carrito, 'grande'),
}

if __name__ == '__main__':
    C.ejecutar(PIEZAS)
