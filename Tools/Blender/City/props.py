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
    return C.terminar(E.torno('Bolardo', perfil, lados=(8, 6)[d]), 0.1, 0.65)


# ----------------------------------------------------------------------------------------- Papelera
def papelera(d):
    """Papelera madrileña: cubo verde con dos aros de latón y el escudo delante, colgado de un poste de fundición por
    detrás que sube hasta una tapa en cúpula. De cerca, con papeles asomando."""
    T = 'tinta_parda'
    py = 0.262  # poste, detrás del cubo
    if d == 0:
        cubo = [(0.13, 0.34, V), (0.19, 0.42, V), (0.196, 0.47, L), (0.212, 0.475, L), (0.214, 0.52, V), (0.203, 0.525, V),
                (0.212, 0.78, L), (0.226, 0.785, L), (0.23, 0.83, VL), (0.245, 0.86, VL), (0.245, 0.90, VL),
                (0.20, 0.91, T), (0.18, 0.82, T), (0.0, 0.82, T)]
    elif d == 1:
        cubo = [(0.14, 0.34, V), (0.20, 0.44, V), (0.212, 0.78, L), (0.228, 0.83, VL), (0.245, 0.90, T), (0.0, 0.84, T)]
    else:
        cubo = [(0.16, 0.34, V), (0.24, 0.90, T), (0.0, 0.86, T)]
    partes = [E.torno('Cubo', cubo, lados=(8, 6, 6)[d])]
    partes.append(C.tubo('Poste', (0, py, 0), (0, py, 1.16), 0.055, F, lados=(6, 6, 4)[d]))
    tapa = [(0.25, 1.10, V), (0.25, 1.14, V), (0.15, 1.22, V), (0.04, 1.25, L), (0.0, 1.31, L)] if d == 0 else \
           [(0.25, 1.10, V), (0.25, 1.14, V), (0.0, 1.27, V)]
    partes.append(C.transformar(E.torno('Tapa', tapa, lados=(8, 6, 6)[d]), (0, 0.04, 0)))
    if d < 2:
        partes.append(C.caja_en('Abrazadera', (0.1, 0.12, 0.08), (0, 0.215, 0.66), F, bisel=0))
    if d == 0:
        partes.append(C.transformar(E.torno('Pie', [(0.12, 0.0, F), (0.12, 0.06, F), (0.055, 0.13, F)], lados=6), (0, py, 0)))
        escudo = [(-0.075, 0.74), (-0.075, 0.64), (0.0, 0.57), (0.075, 0.64), (0.075, 0.74)]
        partes.append(C.prisma('Escudo', escudo, 0.05, L, 'Y', bisel=0, centro=-0.205))
        partes.append(C.bola('Papel', (0.07, -0.05, 0.90), (0.085, 0.08, 0.075), 'cornisa', subdiv=0))
        partes.append(C.bola('Papel', (-0.08, 0.02, 0.885), (0.075, 0.075, 0.07), 'pergamino', subdiv=0))
        lata = C.tubo('Lata', (-0.02, -0.12, 0.85), (-0.05, -0.15, 0.99), 0.035, 'toldo_rojo', lados=6)
        partes.append(lata)
    return C.terminar(C.unir(partes, 'Papelera'))


# ------------------------------------------------------------------------------------------- Farola
FAROLA_ALTO = 5.5


def cesta(d, x):
    """Cesta de flores que cuelga del brazo de la farola, en x."""
    z = 3.20
    partes = [E.torno('Cesta', [(0.07, z, 'madera_oscura'), (0.20, z + 0.17, 'madera_oscura'), (0.0, z + 0.18, 'madera_oscura')], lados=6),
              C.bola('Mata', (x * 0, 0, z + 0.25), (0.29, 0.29, 0.19), 'hoja', subdiv=1 if d == 0 else 0, semilla=3, rugosidad=0.1)]
    if d == 0:
        partes.append(C.tubo('Cadena', (0, 0, z + 0.36), (0, 0, 3.80), 0.022, F, lados=4))
        for k, (a, dz, color) in enumerate([(0.4, 0.33, 'flor_roja'), (1.7, 0.30, 'flor_amarilla'), (2.9, 0.33, 'flor_roja'),
                                            (4.1, 0.29, 'flor_roja'), (5.3, 0.32, 'flor_amarilla')]):
            partes.append(C.bola('Flor', (0.23 * math.cos(a), 0.23 * math.sin(a), z + dz), (0.075, 0.075, 0.065), color, subdiv=0))
    return C.transformar(C.unir(partes, 'Cesta'), (x, 0, 0))


def farola(d):
    """Farola de fundición de las de Madrid: basa escalonada, fuste que adelgaza con anillos de latón, dos brazos con
    su cesta de flores y farol hexagonal más ancho arriba con tejadillo y remate. El cristal va aparte (farola_luz)."""
    if d == 0:
        fuste = [(0.33, 0.00, F), (0.33, 0.14, F), (0.27, 0.19, F), (0.27, 0.52, L), (0.30, 0.55, L), (0.30, 0.62, F),
                 (0.17, 0.78, F), (0.15, 0.98, L), (0.19, 1.01, L), (0.19, 1.08, F), (0.13, 1.13, F),
                 (0.11, 3.36, L), (0.17, 3.42, L), (0.17, 3.52, L), (0.11, 3.60, F), (0.10, 4.02, F),
                 (0.20, 4.20, F), (0.25, 4.25, L), (0.25, 4.34, L), (0.0, 4.37, L)]
        tejado = [(0.30, 4.99, F), (0.35, 5.02, F), (0.35, 5.09, F), (0.24, 5.19, F), (0.13, 5.27, L),
                  (0.09, 5.33, L), (0.12, 5.40, L), (0.0, FAROLA_ALTO, L)]
    elif d == 1:
        fuste = [(0.33, 0.00, F), (0.33, 0.14, F), (0.27, 0.19, F), (0.28, 0.60, F), (0.16, 0.78, F), (0.12, 1.10, F),
                 (0.10, 3.40, L), (0.15, 3.50, F), (0.09, 3.60, F), (0.09, 4.02, F), (0.22, 4.28, L), (0.0, 4.37, L)]
        tejado = [(0.32, 5.00, F), (0.33, 5.08, F), (0.13, 5.27, L), (0.0, 5.48, L)]
    else:
        fuste = [(0.30, 0.0, F), (0.28, 0.6, F), (0.12, 0.9, F), (0.09, 4.0, F), (0.22, 4.33, F), (0.0, 4.36, F)]
        tejado = [(0.29, 5.0, F), (0.29, 5.06, F), (0.0, 5.45, F)]
    partes = [E.torno('Fuste', fuste, lados=6 if d < 2 else 4), E.torno('Tejado', tejado, lados=6 if d < 2 else 4)]
    if d == 2:
        for x in (-0.5, 0.5):
            partes.append(C.bola('Mata', (x, 0, 3.42), (0.27, 0.27, 0.2), 'hoja', subdiv=0))
    else:
        partes.append(C.caja_en('Brazo', (1.06, 0.07, 0.07), (0, 0, 3.84), F, bisel=0))
        for x in (-1, 1):
            partes.append(C.caja_entre('Tornapunta', (0.08 * x, 0, 3.58), (0.36 * x, 0, 3.82), (0.05, 0.05), F, bisel=0))
            partes.append(cesta(d, 0.5 * x))
    if d == 0:
        for x in (-0.56, 0.56):
            partes.append(C.bola('Pomo', (x, 0, 3.84), (0.07, 0.07, 0.07), L, subdiv=0))
        for i in range(6):  # montantes del farol, en las aristas del cristal
            a = 2 * PI * i / 6
            p = (0.18 * math.cos(a), 0.18 * math.sin(a), 4.36)
            q = (0.262 * math.cos(a), 0.262 * math.sin(a), 5.00)
            partes.append(C.caja_entre('Montante', p, q, (0.055, 0.055), F, bisel=0))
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
    """Banco de forja verde y listones de madera: costados con voluta y roseta de latón bajo el reposabrazos, tres
    listones de respaldo y la placa del ayuntamiento."""
    b = biselado(d)
    partes = []
    for x in (-BANCO_X, BANCO_X):
        partes.append(C.prisma('Costado', COSTADO if d < 2 else COSTADO_SIMPLE, 0.11, V, 'X', bisel=b, centro=x))
        if d < 2:
            partes.append(C.caja_en('Brazo', (0.13, 0.56, 0.07), (x, -0.05, 0.675), V, bisel=b))
            partes.append(C.tubo('Voluta', (x - 0.075, -0.335, 0.655), (x + 0.075, -0.335, 0.655), 0.062, V, lados=6))
        if d == 0:
            partes.append(C.caja_en('Taco', (0.16, 0.17, 0.05), (x, -0.26, 0.025), V, bisel=0))
            partes.append(C.caja_en('Taco', (0.16, 0.18, 0.05), (x, 0.25, 0.025), V, bisel=0))
            aro = C.anillo('Aro', 0.105, 0.065, 0.05, V, 6)
            partes.append(C.transformar(aro, (x, -0.10, 0.55), (0, PI / 2, 0)))
            partes.append(C.tubo('Roseta', (x - 0.075, -0.335, 0.655), (x + 0.085 * (1 if x > 0 else -1), -0.335, 0.655), 0.03, L, lados=6))
    # Respaldo: a lo largo del canto delantero del poste del respaldo, de (0.15, 0.44) a (0.27, 0.92).
    du, dz = 0.12, 0.48
    largo = math.hypot(du, dz)
    nu, nz = -dz / largo, du / largo
    giro = (-math.atan2(du, dz), 0, 0)

    def en_respaldo(t, separa):
        return (0, 0.15 + du * t + nu * separa, 0.44 + dz * t + nz * separa)

    if d == 0:
        for y, color in ((-0.215, 'madera_oscura'), (-0.12, M), (-0.025, M), (0.07, M)):
            partes.append(C.caja_en('Liston', (BANCO_LARGO, 0.08, 0.07), (0, y, 0.47), color, bisel=0.012))
        for t, alto, color in ((0.30, 0.10, M), (0.58, 0.10, M), (0.90, 0.13, 'madera_oscura')):
            partes.append(C.caja_en('Liston', (BANCO_LARGO, 0.065, alto), en_respaldo(t, 0.036), color, giro, bisel=0.012))
        partes.append(C.caja_en('Placa', (0.26, 0.05, 0.075), en_respaldo(0.90, 0.062), L, giro, bisel=0))
        partes.append(C.tubo('Travesano', (-BANCO_X, -0.03, 0.37), (BANCO_X, -0.03, 0.36), 0.04, V, lados=6))
    elif d == 1:
        for y in (-0.185, -0.06, 0.065):
            partes.append(C.caja_en('Liston', (BANCO_LARGO, 0.108, 0.075), (0, y, 0.47), M, bisel=0))
        for t, color in ((0.42, M), (0.86, 'madera_oscura')):
            partes.append(C.caja_en('Liston', (BANCO_LARGO, 0.07, 0.17), en_respaldo(t, 0.036), color, giro, bisel=0))
    else:
        partes.append(C.caja_en('Asiento', (BANCO_LARGO, 0.37, 0.05), (0, -0.055, 0.465), M, bisel=0))
        partes.append(C.caja_en('Respaldo', (BANCO_LARGO, 0.045, 0.38), en_respaldo(0.62, 0.028), M, giro, bisel=0))
    return C.terminar(C.unir(partes, 'Banco'), 0.1, 0.7)


# ---------------------------------------------------------------------------------------- Jardinera
def jardinera(d):
    """Jardinera de piedra con borde claro y una mata en tres volúmenes con flores."""
    b = biselado(d)
    if d < 2:
        partes = [C.caja_en('Pie', (1.16, 0.60, 0.08), (0, 0, 0.04), 'granito_oscuro', bisel=b),
                  C.caja_en('Cuerpo', (1.08, 0.52, 0.38), (0, 0, 0.27), 'terracota', bisel=b),
                  C.caja_en('Borde', (1.2, 0.64, 0.1), (0, 0, 0.46), 'cornisa', bisel=b)]
    else:
        partes = [C.caja_en('Cuerpo', (1.16, 0.60, 0.50), (0, 0, 0.25), 'terracota', bisel=0)]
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
            partes.append(C.bola('Flor', p, (0.085, 0.085, 0.075), 'flor_roja' if i % 3 else 'flor_amarilla', subdiv=0))
    elif d == 1:
        partes.append(C.bola('Mata', (-0.15, 0.0, 0.74), (0.48, 0.28, 0.34), 'hoja', subdiv=1, semilla=1, rugosidad=0.06))
        partes.append(C.bola('Mata', (0.33, -0.01, 0.69), (0.28, 0.24, 0.27), 'hoja_sombra', subdiv=1, semilla=3,
                             rugosidad=0.06))
    else:
        partes.append(C.bola('Mata', (0.0, 0.0, 0.72), (0.56, 0.29, 0.34), 'hoja', subdiv=1, semilla=1))
    return C.terminar(C.unir(partes, 'Jardinera'), 0.1, 0.7)


# ----------------------------------------------------------------------------------- Caja de servicios
def caja_servicios(d):
    """Armario de la luz: zócalo de granito, cuerpo verde con dos puertas claras de rejilla, tejadillo a dos aguas, el
    aviso amarillo con su rayo y, de cerca, carteles pegados en la puerta y en los costados."""
    b = biselado(d)
    tejado = [(-0.26, 1.16), (-0.26, 1.21), (0.0, 1.32), (0.26, 1.21), (0.26, 1.16)]
    partes = [C.caja_en('Zocalo', (0.92, 0.44, 0.12), (0, 0, 0.06), 'granito_oscuro', bisel=b),
              C.caja_en('Cuerpo', (0.84, 0.36, 1.06), (0, 0, 0.64), V, bisel=b),
              C.prisma('Tejado', tejado, 0.98, V, 'X', bisel=b)]
    if d < 2:
        for x in (-0.20, 0.20):
            partes.append(C.caja_en('Puerta', (0.36, 0.06, 0.92), (x, -0.18, 0.65), VL, bisel=b))
        partes.append(C.prisma('Aviso', [(-0.32, 0.80), (-0.08, 0.80), (-0.20, 1.02)], 0.05, 'cartel_amarillo', 'Y',
                               bisel=0, centro=-0.215))
        partes.append(C.caja_en('Cartel', (0.25, 0.05, 0.34), (0.20, -0.215, 0.84), 'pergamino', (0, 0.07, 0), bisel=0))
    if d == 0:
        rayo = [(-0.185, 0.965), (-0.235, 0.88), (-0.205, 0.88), (-0.225, 0.815), (-0.165, 0.90), (-0.195, 0.90)]
        partes.append(C.prisma('Rayo', rayo, 0.05, 'tinta', 'Y', bisel=0, centro=-0.24))
        # El cartel de la puerta: sol, y dos renglones.
        partes.append(C.prisma('Dibujo', [(0.20 + 0.075 * math.cos(k * PI / 4), 0.90 + 0.075 * math.sin(k * PI / 4)) for k in range(8)],
                               0.05, 'toldo_rojo', 'Y', bisel=0, centro=-0.24))
        for z, ancho in ((0.77, 0.17), (0.715, 0.12)):
            partes.append(C.caja_en('Renglon', (ancho, 0.05, 0.03), (0.20, -0.24, z), 'cartel_azul', (0, 0.07, 0), bisel=0))
        for x in (-0.05, 0.05):
            partes.append(C.caja_en('Tirador', (0.045, 0.07, 0.14), (x, -0.225, 0.62), L, bisel=0))
        for x in (-0.20, 0.20):
            for k in range(3):
                partes.append(C.caja_en('Rejilla', (0.26, 0.05, 0.04), (x, -0.205, 0.28 + 0.08 * k), F, (0.5, 0, 0), bisel=0))
        partes.append(C.caja_en('Pegatina', (0.05, 0.22, 0.30), (0.42, 0.02, 0.80), 'cartel_amarillo', (-0.08, 0, 0), bisel=0))
        partes.append(C.caja_en('Pegatina', (0.05, 0.16, 0.08), (0.44, 0.02, 0.84), 'toldo_rojo', (-0.08, 0, 0), bisel=0))
        partes.append(C.caja_en('Pegatina', (0.05, 0.20, 0.26), (-0.42, -0.03, 0.72), 'pergamino', (0.10, 0, 0), bisel=0))
        partes.append(C.caja_en('Pegatina', (0.05, 0.14, 0.12), (-0.44, -0.03, 0.75), 'toldo_verde', (0.10, 0, 0), bisel=0))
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


def lona_tensa(nombre, gajos, perfil, grosor, faldon, colores, hueco=0.95, caida=0.03):
    """Lona de sombrilla tirante entre varillas: entre una y otra el borde se mete hacia dentro y la tela baja un poco.
    perfil: [(r, z), ...] del vértice (r = 0) al borde. Lleva cara de abajo y faldón con una onda por medio gajo."""
    import bmesh
    bm = bmesh.new()
    caras = []  # (cara, color)
    n = gajos * 2
    borde = perfil[-1][0]

    def punto(i, r, z, encoge=1.0):
        a = 2 * PI * i / n
        t = r / borde
        if i % 2:  # a medio gajo: la cuerda entre varillas, algo más metida cuanto más cerca del borde
            r *= math.cos(PI / gajos) * (1 - (1 - hueco) * t)
            z -= caida * t
        return (r * encoge * math.cos(a), r * encoge * math.sin(a), z)

    def cara(ps, color, al_reves=False):
        vs = [bm.verts.new(p) for p in ps]
        caras.append((bm.faces.new(list(reversed(vs)) if al_reves else vs), color))

    for i in range(n):
        j = (i + 1) % n
        color = colores[(i // 2) % len(colores)]
        for (r0, z0), (r1, z1) in zip(perfil, perfil[1:]):
            for baja, encoge, al_reves in ((0.0, 1.0, False), (grosor, 0.985, True)):
                ps = [punto(i, r0, z0 - baja, encoge), punto(i, r1, z1 - baja, encoge), punto(j, r1, z1 - baja, encoge)]
                if r0 > 1e-5:
                    ps.append(punto(j, r0, z0 - baja, encoge))
                cara(ps, color, al_reves)
        if faldon > 0:
            for encoge, al_reves in ((1.0, False), (0.985, True)):
                a, b = punto(i, *perfil[-1], encoge), punto(j, *perfil[-1], encoge)
                medio = ((a[0] + b[0]) / 2, (a[1] + b[1]) / 2, (a[2] + b[2]) / 2 - faldon * 1.5)
                cara([a, (a[0], a[1], a[2] - faldon), medio, (b[0], b[1], b[2] - faldon), b], color, al_reves)
    zs = [v.co.z for v in bm.verts]
    for f, color in caras:
        E._pintar_caras(bm, [f], color, min(zs), max(zs))
    o = E._objeto(nombre, bm)
    C.triangular_ngons(o)
    return o


def sombrilla(d):
    """Sombrilla de terraza: lona tirante de gajos crema y rojo con faldón de ondas, capuchón de respiro, ocho
    varillas, mástil de madera con collarín de latón y pie de granito. Se planta en el centro de la mesa."""
    MO, G = 'madera_oscura', 'granito_oscuro'
    Cr, R = 'toldo_crema', 'toldo_rojo'
    if d == 0:
        lona = lona_tensa('Lona', 8, [(0, 2.66), (0.80, 2.45), (1.55, 2.19)], 0.05, 0.13, (Cr, R))
    else:
        lona = lona_redonda('Lona', 8, [[(0, 2.66), (0.80, 2.45), (1.55, 2.19)], [(0, 2.66), (1.55, 2.19)]][d - 1], 0.05,
                            (0.15, 0)[d - 1], (Cr, R), festones=False)
    telas = [lona]
    if d < 2:
        telas.append(lona_redonda('Capuchon', 8, [(0, 2.84), (0.40, 2.66)], 0.03, 0.07 if d == 0 else 0, (R, Cr),
                                  festones=False, por_debajo=d == 0))
    for tela in telas:
        E.viento(tela, 1.0)
    partes = telas + [C.tubo('Mastil', (0, 0, 0), (0, 0, 2.80 if d < 2 else 2.62), 0.05, M, lados=(6, 6, 4)[d])]
    if d < 2:
        partes.append(E.torno('Pie', [(0.29, 0.0, G), (0.29, 0.07, G), (0.24, 0.11, F), (0.09, 0.14, F), (0.08, 0.26, L),
                                      (0.0, 0.265, L)], lados=8))
        partes.append(E.torno('Remate', [(0.05, 2.80, L), (0.075, 2.86, L), (0.05, 2.92, L), (0.0, 2.98, L)], lados=6))
    else:
        partes.append(E.torno('Pie', [(0.25, 0.0, G), (0.25, 0.06, G), (0.0, 0.14, F)], lados=6))
    if d == 0:
        partes.append(E.torno('Collarin', [(0.09, 2.08, L), (0.09, 2.16, L), (0.0, 2.18, L)], lados=6))
        for i in range(8):  # varillas en las costuras de la lona, y un tirante sí y otro no hasta el collarín
            a = 2 * PI * i / 8
            c, s = math.cos(a), math.sin(a)
            medio = (0.80 * c, 0.80 * s, 2.385)
            partes.append(C.tubo('Varilla', medio, (1.50 * c, 1.50 * s, 2.145), 0.03, MO, lados=4))
            if i % 2 == 0:
                partes.append(C.tubo('Tirante', (0.07 * c, 0.07 * s, 2.12), medio, 0.028, MO, lados=4))
    return C.terminar(C.unir(partes, 'Sombrilla'), 0.08, 0.7)


# ------------------------------------------------------------------------------------------- Terraza
def en_mesa(o, grados, dist, giro=0.0):
    """Lleva una pieza hecha en el origen a su sitio del tablero (el centro es del mástil de la sombrilla)."""
    a = math.radians(grados)
    return C.transformar(o, (dist * math.cos(a), dist * math.sin(a), 0.767), (0, 0, giro))


def mesa(d):
    """Velador: tablero de mármol con canto de latón, columna torneada y cuatro patas arqueadas. De cerca, servida:
    dos cafés, una botella, un vaso y la carta."""
    W, TP, VB = 'cornisa', 'tinta_parda', 'toldo_verde'
    if d == 2:
        return [E.torno('Tablero', [(0.40, 0.69, W), (0.40, 0.76, W), (0.0, 0.762, W)], lados=6),
                C.tubo('Pedestal', (0, 0, 0.03), (0, 0, 0.70), 0.065, F, lados=4),
                E.torno('Pie', [(0.25, 0.0, F), (0.25, 0.04, F), (0.0, 0.05, F)], lados=6)]
    if d == 1:
        partes = [E.torno('Tablero', [(0.36, 0.69, L), (0.405, 0.70, L), (0.405, 0.73, W), (0.39, 0.765, W), (0.0, 0.767, W)],
                          lados=8), C.tubo('Pedestal', (0, 0, 0.08), (0, 0, 0.70), 0.065, F, lados=6)]
    else:
        partes = [E.torno('Tablero', [(0.35, 0.68, L), (0.405, 0.69, L), (0.405, 0.73, W), (0.385, 0.765, W),
                                      (0.0, 0.767, W)], lados=12),
                  E.torno('Columna', [(0.10, 0.10, F), (0.065, 0.18, F), (0.06, 0.34, L), (0.09, 0.37, L), (0.09, 0.42, F),
                                      (0.06, 0.46, F), (0.065, 0.58, F), (0.16, 0.68, F)], lados=6)]
    for k in range(4):
        a = PI / 4 + k * PI / 2
        c, s = math.cos(a), math.sin(a)
        partes.append(C.caja_entre('Pata', (0.04 * c, 0.04 * s, 0.17), (0.29 * c, 0.29 * s, 0.045), (0.075, 0.07), F, bisel=0))
        if d == 0:
            partes.append(C.caja_en('Taco', (0.10, 0.09, 0.05), (0.31 * c, 0.31 * s, 0.025), F, (0, 0, a), bisel=0))
    if d == 0:
        for grados, dist in ((20, 0.27), (150, 0.25)):  # delante de dos de las sillas
            taza = C.unir([E.torno('Plato', [(0.05, 0.0, W), (0.085, 0.018, W), (0.0, 0.02, W)], lados=8),
                           E.torno('Taza', [(0.035, 0.02, W), (0.052, 0.085, W), (0.04, 0.085, TP), (0.0, 0.075, TP)], lados=6),
                           C.caja_en('Asa', (0.04, 0.02, 0.035), (0.062, 0, 0.055), W, bisel=0)], 'Cafe')
            partes.append(en_mesa(taza, grados, dist, math.radians(grados + 60)))
        partes.append(en_mesa(E.torno('Botella', [(0.045, 0.0, VB), (0.047, 0.13, VB), (0.02, 0.19, VB), (0.02, 0.24, L),
                                                  (0.024, 0.265, L), (0.0, 0.268, L)], lados=6), 85, 0.22))
        partes.append(en_mesa(E.torno('Vaso', [(0.03, 0.0, 'cristal'), (0.042, 0.10, 'cristal'), (0.0, 0.085, 'cristal')],
                                      lados=6), 290, 0.24))
        carta = C.prisma('Carta', [(-0.05, 0.0), (0.05, 0.0), (0.0, 0.17)], 0.13, 'corbata', 'X', bisel=0)
        partes.append(en_mesa(carta, 215, 0.22, math.radians(35)))
    return partes


def silla(d):
    """Silla de café: patas de fundición, asiento de madera con cojín y respaldo en arco con rejilla. Frente a -Y."""
    if d == 2:
        partes = []
        for x in (-0.185, 0.185):
            partes.append(C.caja_entre('Pata', (x, -0.17, 0.0), (x, -0.16, 0.44), (0.062, 0.062), F, bisel=0))
            partes.append(C.caja_entre('Pata', (x, 0.15, 0.0), (x, 0.24, 0.80), (0.062, 0.062), F, bisel=0))
        partes.append(C.caja_en('Asiento', (0.47, 0.44, 0.07), (0, 0, 0.45), 'toldo_verde', bisel=0))
        partes.append(C.caja_en('Respaldo', (0.43, 0.055, 0.28), (0, 0.22, 0.75), M, (-0.11, 0, 0), bisel=0))
        return C.unir(partes, 'Silla')
    b = biselado(d)
    grueso = (0.06, 0.06)
    partes = []
    for x in (-1, 1):
        partes.append(C.caja_entre('Pata', (0.205 * x, -0.20, 0.0), (0.175 * x, -0.16, 0.42), grueso, F, bisel=b))
        partes.append(C.caja_entre('Pata', (0.20 * x, 0.19, 0.0), (0.18 * x, 0.155, 0.44), grueso, F, bisel=b))
    partes.append(C.caja_en('Asiento', (0.47, 0.44, 0.06), (0, 0, 0.43), M, bisel=b))
    partes.append(C.caja_en('Cojin', (0.41, 0.38, 0.05), (0, -0.01, 0.468), 'toldo_verde', bisel=0.02 if d == 0 else 0))
    # El arco del respaldo, inclinado hacia atrás.
    arco = [(-0.20, 0.44), (-0.205, 0.70), (-0.13, 0.86), (0.13, 0.86), (0.205, 0.70), (0.20, 0.44)]

    def atras(x, z):
        return (x, 0.165 + 0.22 * (z - 0.44), z)

    for p, q in zip(arco, arco[1:]):
        partes.append(C.caja_entre('Arco', atras(*p), atras(*q), grueso, M, bisel=0))
    partes.append(C.prisma('Rejilla', [(-0.18, 0.56), (0.18, 0.56), (0.18, 0.70), (0.115, 0.84), (-0.115, 0.84), (-0.18, 0.70)],
                           0.03, 'toldo_crema', 'Y', bisel=0))
    C.transformar(partes[-1], (0, 0.165 - 0.22 * 0.44, 0))
    for v in partes[-1].data.vertices:
        v.co.y += 0.22 * v.co.z
    if d == 0:
        partes.append(C.caja_entre('Travesano', atras(-0.2, 0.56), atras(0.2, 0.56), (0.05, 0.05), M, bisel=0))
        for x in (-0.19, 0.19):
            partes.append(C.caja_entre('Liston', (x, -0.18, 0.20), (x, 0.17, 0.20), (0.045, 0.045), F, bisel=0))
    return C.unir(partes, 'Silla')


# Sillas alrededor de la mesa: ángulo, distancia al centro y desvío (no están puestas con escuadra).
SILLAS = [(math.radians(20), 0.72, math.radians(8)), (math.radians(145), 0.70, math.radians(-10)),
          (math.radians(262), 0.74, math.radians(5))]


def terraza(d):
    """Velador servido y tres sillas de café mirándolo."""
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
    lados = (10, 8, 6)[d]
    R = 'toldo_rojo'
    if d < 2:
        partes = [C.anillo('Llanta', 0.36, 0.30, 0.09, F, lados), C.anillo('Aro', 0.30, 0.245, 0.07, R, lados)]
        n = (3, 2)[d]
        for k in range(n):
            partes.append(C.caja_en('Radio', (0.56, 0.06, 0.05), (0, 0, 0), R, (0, 0, k * PI / n), bisel=0))
        partes.append(E.torno('Cubo', [(0.09, -0.05, L), (0.09, 0.06, L), (0.0, 0.10, L)], lados=6))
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
              C.caja_en('Mostrador', (1.44, 0.84, 0.08), (0, 0, 0.99), M, bisel=b)]
    if d < 2:
        partes.append(C.caja_en('Moldura', (1.36, 0.76, 0.07), (0, 0, 0.915), L, bisel=b))
        partes.append(C.caja_en('Panel', (0.62, 0.05, 0.36), (-0.28, -0.355, 0.64), Cr, bisel=0))
        partes.append(C.prisma('Taza', [(-0.37, 0.53), (-0.19, 0.53), (-0.17, 0.73), (-0.39, 0.73)], 0.04, MO, 'Y',
                               bisel=0, centro=-0.385))
    if d == 0:
        asa = C.anillo('Asa', 0.07, 0.03, 0.035, MO, 6)
        partes.append(C.transformar(asa, (-0.17, -0.387, 0.635), (PI / 2, 0, 0)))
        partes.append(C.caja_en('Plato', (0.32, 0.04, 0.04), (-0.28, -0.385, 0.505), MO, bisel=0))
    for y in (-0.42, 0.42):
        partes.append(rueda(d, 0.34, y))
    if d < 2:
        partes.append(C.tubo('Eje', (0.34, -0.40, 0.36), (0.34, 0.40, 0.36), 0.045, F, lados=6))
    for y in (-0.26, 0.26):
        partes.append(C.caja_en('Pata', (0.085, 0.085, 0.30), (-0.56, y, 0.15), F, bisel=0))
    if d < 2:
        for y in (-0.27, 0.27):
            partes.append(C.tubo('Vara', (-0.62, y, 0.82), (-0.98, y, 0.93), 0.036, F, lados=6))
        partes.append(C.tubo('Agarre', (-0.98, -0.33, 0.93), (-0.98, 0.33, 0.93), 0.045, M, lados=6))
    for x in (-0.64, 0.64):
        for y in (-0.34, 0.34):
            partes.append(C.tubo('Poste', (x, y, 1.03), (x, y, 2.03), 0.042, F, lados=(6, 4, 4)[d]))
    if d < 2:
        n = (5, 4)[d]
        arco = [(0.52 * math.sin(PI * (k / (n - 1) - 0.5)), 2.02 + 0.15 * math.cos(PI * (k / (n - 1) - 0.5)))
                for k in range(n)]
        toldo = boveda('Toldo', -0.78, 0.78, (6, 6)[d], arco, 0.05, 0.18, (R, Cr), festones=d == 0)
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
    partes.append(C.transformar(E.torno('Cafetera', cafetera, lados=(8, 6, 6)[d]), (0, 0.06, 0)))
    if d == 0:
        partes.append(C.tubo('Grifo', (0, -0.06, 1.17), (0, -0.17, 1.13), 0.035, L, lados=6))
    tazas = [(0.42, -0.22), (0.53, -0.20), (0.47, -0.10), (0.58, -0.08)] if d == 0 else [(0.48, -0.18)] if d == 1 else []
    for tx, ty in tazas:
        taza = E.torno('Taza', [(0.045, 1.03, W), (0.06, 1.13, W), (0.045, 1.13, 'tinta_parda'), (0.0, 1.115, 'tinta_parda')],
                       lados=6)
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
