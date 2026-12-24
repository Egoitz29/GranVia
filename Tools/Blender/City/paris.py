"""Mobiliario propio de los Campos Elíseos: farola con corona, banco de listones verdes, papelera de aro con bolsa,
macetero de Versalles, bolardo de bola, marquesina de abanico, quiosco de bulbo, boca de metro modernista, velador con
sillas de mimbre, sombrilla y carrito de crepes. Sigue Docs/GuiaDeEstilo.md con estilo.py, calle.py y las piezas de la
Gran Vía (props.py y landmarks.py), de las que toma las medidas.

    blender -b -P Tools/Blender/City/paris.py -- [Pieza ...] [--sin-vista]

Escribe Assets/_Project/Art/City/Models/<Pieza>.fbx y Docs/Estilo/Calle/<Pieza>.png. El menú «Gran Vía › Preparar los
muebles de París» monta los prefabs y Resources/StreetKitParis, que es el que carga ese mapa.

Cada pieza ocupa lo mismo que la suya de la Gran Vía (huellas en props.py y landmarks.py) y guarda la altura de los
asientos, el foco de las farolas (4,75 m) y el vapor del carrito: StreetDresser y StreetPlaces no distinguen mapas.
"""

import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import calle as C  # noqa: E402
import landmarks as LM  # noqa: E402
import props as P  # noqa: E402

E = C.E
PI = math.pi
F, L, M, MO = 'fundicion', 'laton', 'madera', 'madera_oscura'
V, VL, VP = 'verde_forja', 'verde_forja_luz', 'toldo_verde'     # VP: el verde de los quioscos y los bancos
CR, W, AZ, R = 'toldo_crema', 'cornisa', 'traje_azul', 'toldo_rojo'
biselado = P.biselado


def curva(nombre, puntos, radio, color, lados=6, radio2=None):
    """Tallo de varios tramos rectos que se va afinando de radio a radio2."""
    radio2 = radio if radio2 is None else radio2
    n = len(puntos) - 1
    partes = []
    for i, (p, q) in enumerate(zip(puntos, puntos[1:])):
        r0, r1 = radio + (radio2 - radio) * i / n, radio + (radio2 - radio) * (i + 1) / n
        partes.append(C.tubo(nombre, p, q, r0, color, lados=lados, radio2=r1))
    return C.unir(partes, nombre)


def disco(y, z, r, n=10, aplasta=1.0):
    return [(y + r * math.cos(2 * PI * (k + 0.5) / n), z + r * aplasta * math.sin(2 * PI * (k + 0.5) / n)) for k in range(n)]


def recuadro(y, z, ancho, alto):
    return [(y - ancho / 2, z - alto / 2), (y + ancho / 2, z - alto / 2), (y + ancho / 2, z + alto / 2), (y - ancho / 2, z + alto / 2)]


# ------------------------------------------------------------------------------------------- Farola
def farola(d):
    """Farola parisina: verde oscuro, basa redonda con guirnalda, fuste fino, travesaño de escalera y un solo farol
    redondo con corona de puntas de latón."""
    n = (8, 6, 4)[d]
    if d == 0:
        fuste = [(0.32, 0.0, V), (0.32, 0.12, V), (0.25, 0.20, V), (0.21, 0.50, V), (0.25, 0.72, L), (0.27, 0.76, L),
                 (0.25, 0.84, V), (0.13, 1.02, V), (0.12, 1.45, L), (0.16, 1.49, L), (0.16, 1.55, V), (0.095, 1.62, V),
                 (0.08, 3.70, L), (0.13, 3.76, L), (0.13, 3.84, V), (0.08, 3.92, V), (0.09, 4.12, V), (0.22, 4.27, L),
                 (0.24, 4.34, L), (0.0, 4.37, L)]
        tejado = [(0.34, 4.99, V), (0.36, 5.03, L), (0.36, 5.08, L), (0.27, 5.13, V), (0.20, 5.24, V), (0.09, 5.31, L),
                  (0.11, 5.38, L), (0.0, 5.50, L)]
    elif d == 1:
        fuste = [(0.32, 0.0, V), (0.31, 0.14, V), (0.22, 0.48, V), (0.26, 0.76, L), (0.25, 0.84, V), (0.13, 1.02, V),
                 (0.08, 3.74, L), (0.12, 3.82, V), (0.08, 4.10, V), (0.23, 4.30, L), (0.0, 4.37, L)]
        tejado = [(0.36, 5.0, L), (0.36, 5.08, V), (0.20, 5.24, V), (0.0, 5.48, L)]
    else:
        fuste = [(0.30, 0.0, V), (0.25, 0.8, V), (0.11, 1.0, V), (0.08, 4.1, V), (0.23, 4.33, V), (0.0, 4.36, V)]
        tejado = [(0.32, 5.0, V), (0.32, 5.07, V), (0.0, 5.45, V)]
    partes = [E.torno('Fuste', fuste, lados=n), E.torno('Tejado', tejado, lados=n)]
    if d < 2:
        partes.append(C.caja_en('Travesano', (0.62, 0.055, 0.055), (0, 0, 3.80), V, bisel=0))
    if d == 0:
        for x in (-0.33, 0.33):
            partes.append(C.bola('Pomo', (x, 0, 3.80), (0.06, 0.06, 0.06), L, subdiv=0))
        for i in range(8):
            a = 2 * PI * i / 8
            c, s = math.cos(a), math.sin(a)
            partes.append(C.tubo('Corona', (0.33 * c, 0.33 * s, 5.05), (0.40 * c, 0.40 * s, 5.21), 0.045, L, lados=4, radio2=0.012))
            if i % 2 == 0:
                partes.append(C.caja_entre('Montante', (0.18 * c, 0.18 * s, 4.35), (0.29 * c, 0.29 * s, 5.0), (0.045, 0.045), V, bisel=0))
                partes.append(C.bola('Guirnalda', (0.235 * c, 0.235 * s, 0.58), (0.085, 0.085, 0.075), L, subdiv=0))
    return C.terminar(C.unir(partes, 'FarolaParis'), 0.12, 0.7, P.FAROLA_ALTO)


def farola_luz(d):
    perfil = [(0.17, 4.36, CR), (0.28, 4.75, CR), (0.30, 5.0, CR), (0.0, 5.005, CR)] if d == 0 else \
             [(0.17, 4.36, CR), (0.30, 5.0, CR), (0.0, 5.005, CR)]
    o = E.torno('FarolaParisLuz', perfil, lados=(8, 6, 4)[d])
    E.luz_propia(o, 1.0)
    return C.terminar(o, 0, 1, P.FAROLA_ALTO)


# -------------------------------------------------------------------------------------------- Banco
def banco(d):
    """Banco de los bulevares: todo verde, patas de fundición en arco con medallón, sin brazos, respaldo de dos tablas
    entre montantes que rematan en bola."""
    b = biselado(d)
    X, LARGO = P.BANCO_X - 0.06, P.BANCO_LARGO
    partes = []
    pata = [(-0.34, 0.0), (-0.22, 0.0), (-0.15, 0.24), (0.0, 0.32), (0.13, 0.24), (0.20, 0.0), (0.34, 0.0), (0.25, 0.36),
            (0.18, 0.44), (-0.25, 0.44), (-0.28, 0.34)]
    for x in (-X, X):
        partes.append(C.prisma('Pata', pata if d < 2 else P.COSTADO_SIMPLE[:4] + [(0.18, 0.0), (0.33, 0.0), (0.2, 0.44), (-0.28, 0.44)],
                               0.12, V, 'X', bisel=b, centro=x))
        partes.append(C.caja_entre('Montante', (x, 0.17, 0.40), (x, 0.29, 0.95), (0.09, 0.08), V, bisel=0))
        if d < 2:
            partes.append(C.bola('Bola', (x, 0.30, 0.99), (0.075, 0.075, 0.075), L, subdiv=0))
        if d == 0:
            partes.append(C.tubo('Medallon', (x - 0.085, 0.0, 0.385), (x + 0.085, 0.0, 0.385), 0.055, L, lados=8))
            for y in (-0.28, 0.27):
                partes.append(C.caja_en('Taco', (0.18, 0.16, 0.05), (x, y, 0.025), V, bisel=0))
    giro = (-math.atan2(0.12, 0.55), 0, 0)
    if d == 0:
        for y in (-0.235, -0.125, -0.015, 0.095):
            partes.append(C.caja_en('Liston', (LARGO, 0.092, 0.07), (0, y, 0.47), VP, bisel=0.014))
        for y, z in ((0.165, 0.63), (0.205, 0.83)):
            partes.append(C.caja_en('Tabla', (LARGO, 0.06, 0.15), (0, y, z), VP, giro, bisel=0.014))
        partes.append(C.caja_en('Placa', (0.24, 0.05, 0.08), (0, 0.18, 0.835), L, giro, bisel=0))
        partes.append(C.tubo('Travesano', (-X, 0.0, 0.385), (X, 0.0, 0.385), 0.035, V, lados=6))
    else:
        for y, ancho in (((-0.185, 0.18), (0.035, 0.18)) if d == 1 else ((-0.07, 0.40),)):
            partes.append(C.caja_en('Liston', (LARGO, ancho, 0.07), (0, y, 0.47), VP, bisel=0))
        for y, z, alto in (((0.165, 0.63, 0.15), (0.205, 0.83, 0.15)) if d == 1 else ((0.19, 0.74, 0.32),)):
            partes.append(C.caja_en('Tabla', (LARGO, 0.06, alto), (0, y, z), VP, giro, bisel=0))
    return C.terminar(C.unir(partes, 'BancoParis'), 0.1, 0.7)


# ----------------------------------------------------------------------------------------- Papelera
def papelera(d):
    """La papelera de París: un aro verde con tapa sobre un poste y la bolsa colgando, medio llena."""
    n = (8, 6, 5)[d]
    B, BL = 'salvia', 'marca_verde'
    py = 0.262
    bolsa = [(0.10, 0.30, B), (0.21, 0.36, B), (0.24, 0.52, B), (0.205, 0.74, BL), (0.22, 0.90, BL), (0.17, 0.90, 'tinta_parda'),
             (0.0, 0.86, 'tinta_parda')] if d < 2 else [(0.18, 0.32, B), (0.23, 0.90, B), (0.0, 0.9, 'tinta_parda')]
    saco = E.torno('Bolsa', bolsa, lados=n)
    if d == 0:  # arrugas
        rnd = random.Random(4)
        for v in saco.data.vertices:
            if v.co.z < 0.8 and v.co.xy.length > 0.05:
                f = rnd.uniform(0.92, 1.1)
                v.co.x *= f
                v.co.y *= f
    partes = [saco, C.tubo('Poste', (0, py, 0), (0, py, 1.12), 0.055, V, lados=(6, 6, 4)[d])]
    partes.append(C.transformar(C.anillo('Aro', 0.262, 0.205, 0.08, V, n), (0, 0, 0.90)))
    tapa = [(0.27, 1.10, V), (0.27, 1.15, V), (0.13, 1.21, V), (0.0, 1.22, V)] if d == 0 else [(0.27, 1.10, V), (0.0, 1.21, V)]
    partes.append(C.transformar(E.torno('Tapa', tapa, lados=n), (0, 0.02, 0)))
    if d < 2:
        partes.append(E.torno('Pomo', [(0.05, 1.20, L), (0.07, 1.26, L), (0.0, 1.32, L)], lados=6))
    if d == 0:
        partes.append(C.transformar(E.torno('Pie', [(0.12, 0.0, V), (0.12, 0.06, V), (0.055, 0.13, V)], lados=6), (0, py, 0)))
        # Media baguette, un vaso y papeles.
        partes.append(C.tubo('Baguette', (0.06, -0.05, 0.84), (0.13, -0.10, 1.05), 0.042, 'ocre', lados=6, radio2=0.03))
        partes.append(C.bola('Papel', (-0.07, 0.03, 0.90), (0.085, 0.08, 0.07), W, subdiv=0))
        partes.append(C.tubo('Vaso', (-0.03, -0.12, 0.86), (-0.05, -0.14, 0.98), 0.035, R, lados=6, radio2=0.045))
    return C.terminar(C.unir(partes, 'PapeleraParis'))


# ---------------------------------------------------------------------------------------- Macetero
def macetero(d):
    """Cajón de naranjo de Versalles, de madera verde con cantoneras y bolas blancas, y dos bojes recortados."""
    b = biselado(d)
    partes = [C.caja_en('Cajon', (1.06, 0.52, 0.42), (0, 0, 0.29), VP, bisel=0)]
    if d < 2:
        for z in (0.12, 0.47):
            partes.append(C.caja_en('Marco', (1.12, 0.58, 0.08), (0, 0, z), W, bisel=b))
        for x in (-0.54, 0.54):
            for y in (-0.27, 0.27):
                partes.append(C.caja_en('Poste', (0.10, 0.10, 0.55), (x, y, 0.275), W, bisel=0))
                partes.append(C.bola('Bola', (x, y, 0.60), (0.07, 0.07, 0.07), W, subdiv=0))
    if d == 0:
        partes.append(C.caja_en('Tierra', (0.98, 0.46, 0.02), (0, 0, 0.51), 'tierra', bisel=0))
        for x in (-0.25, 0.25):
            for y in (-0.275, 0.275):
                partes.append(C.prisma('Rombo', [(x - 0.12, 0.295), (x, 0.215), (x + 0.12, 0.295), (x, 0.375)], 0.05, W, 'Y',
                                       bisel=0, centro=y))
    for i, x in enumerate((-0.26, 0.26)):
        partes.append(C.bola('Boj', (x, 0, 0.79), (0.29, 0.27, 0.30), ('hoja', 'hoja_sombra')[i], subdiv=(2, 1, 0)[d], semilla=i + 1,
                             rugosidad=0.02))
    if d == 0:
        for i, x in enumerate((-0.44, -0.18, 0.02, 0.20, 0.42)):
            for y in (-0.21, 0.21):
                partes.append(C.bola('Flor', (x, y, 0.56), (0.07, 0.06, 0.06), W if i % 2 else 'flor_roja', subdiv=0))
    return C.terminar(C.unir(partes, 'JardineraParis'), 0.1, 0.7)


# ----------------------------------------------------------------------------------------- Bolardo
def bolardo(d):
    """Bolardo parisino: fino, verde oscuro, con anillo blanco y bola arriba."""
    n = (8, 6, 5)[d]
    perfil = [(0.13, 0.0, V), (0.13, 0.10, V), (0.075, 0.17, V), (0.065, 0.66, W), (0.075, 0.67, W), (0.075, 0.75, V), (0.05, 0.79, V)]
    if d == 2:
        perfil = [(0.13, 0.0, V), (0.075, 0.17, V), (0.06, 0.79, V)]
    bola = [(0.05, 0.78, V), (0.105, 0.84, V), (0.115, 0.90, V), (0.08, 0.98, V), (0.0, 1.01, V)] if d < 2 else \
           [(0.05, 0.78, V), (0.115, 0.89, V), (0.0, 1.01, V)]
    return C.terminar(E.torno('BolardoParis', perfil + bola[1:], lados=n), 0.1, 0.65)


# ----------------------------------------------------------------------------------------- Marquesina
def marquesina(d):
    """Parada de autobús modernista: columnas verdes que se abren como tallos, tejado de abanico con faldón de ondas de
    cristal pintado, banco verde, plano del metro y, a un lado, el cartel iluminado («Luz»)."""
    b = biselado(d)
    Wd, Y = LM.MQ_ANCHO, LM.MQ_FONDO
    partes = []
    # Tejado: una concha de gajos que sube hacia la calzada.
    n = (10, 6, 2)[d]
    y0, y1, z0, z1 = 0.80, -0.98, 2.52, 2.86
    ancho = (Wd + 0.4) / n
    for i in range(n):
        x = -(Wd + 0.4) / 2 + (i + 0.5) * ancho
        color = (VP, VL)[i % 2] if d < 2 else VP
        partes.append(C.caja_entre('Gajo', (x, y0, z0), (x, y1, z1), (0.07, ancho), color, bisel=0))
        if d < 2:  # onda del borde
            partes.append(C.prisma('Onda', [(x - ancho / 2, z1 + 0.05), (x - ancho / 2, z1 - 0.12), (x, z1 - 0.24), (x + ancho / 2, z1 - 0.12),
                                            (x + ancho / 2, z1 + 0.05)], 0.05, (CR, 'mostaza')[i % 2], 'Y', bisel=0, centro=y1))
    partes.append(C.caja_en('Canto', (Wd + 0.48, 0.10, 0.09), (0, y1, z1 + 0.07), V, bisel=0))
    xs = (-Wd / 2, 0.0, Wd / 2) if d < 2 else (-Wd / 2, Wd / 2)
    for x in xs:
        partes.append(C.tubo('Columna', (x, Y + 0.06, 0), (x, Y + 0.06, 2.55), 0.075, V, lados=(8, 6, 4)[d]))
        if d < 2:
            # El tallo que se abre hasta el borde del tejado.
            tallo = [(x, Y + 0.02, 1.95), (x, 0.30, 2.33), (x, -0.20, 2.55), (x, -0.80, 2.76)]
            partes.append(curva('Tallo', tallo if d == 0 else [tallo[0], tallo[2], tallo[3]], 0.06, V, 6 if d == 0 else 4, 0.04))
        if d == 0:
            partes.append(C.transformar(E.torno('Basa', [(0.16, 0.0, V), (0.16, 0.10, V), (0.10, 0.24, L), (0.11, 0.28, L), (0.075, 0.30, V)],
                                                lados=8), (x, Y + 0.06, 0)))
            partes.append(C.transformar(E.torno('Nudo', [(0.075, 1.86, L), (0.12, 1.92, L), (0.075, 2.0, L)], lados=8), (x, Y + 0.06, 0)))
    if d < 2:
        for z in (0.3, 2.3):
            partes.append(C.caja_en('Larguero', (Wd, 0.08, 0.08), (0, Y + 0.06, z), V, bisel=0))
        for x in (-1.0, 1.0):
            partes.append(C.caja_en('Apoyo', (0.1, 0.42, 0.09), (x, Y - 0.17, 0.41), V, bisel=0))
        for y in ((-0.03, 0.09, 0.21) if d == 0 else (0.09,)):
            partes.append(C.caja_en('Liston', (2.6, 0.105 if d == 0 else 0.36, 0.07), (0, Y - 0.37 + y, 0.47), VP, bisel=b))
        partes.append(C.caja_en('Respaldo', (2.6, 0.07, 0.20), (0, Y - 0.03, 0.78), VP, bisel=b))
    if d == 0:
        partes.append(C.caja_en('Plano', (0.92, 0.05, 0.66), (-1.05, Y - 0.02, 1.55), W, bisel=0))
        rio = [(-1.44, 1.42), (-1.2, 1.62), (-0.95, 1.60), (-0.66, 1.40)]     # el Sena y dos líneas de metro
        for (xa, za), (xb, zb) in zip(rio, rio[1:]):
            partes.append(C.caja_entre('Rio', (xa, Y - 0.05, za), (xb, Y - 0.05, zb), (0.07, 0.04), 'agua', bisel=0))
        for (xa, za), (xb, zb), color in (((-1.42, 1.72), (-0.70, 1.52), R), ((-1.10, 1.28), (-0.98, 1.82), 'cartel_amarillo')):
            partes.append(C.caja_entre('Linea', (xa, Y - 0.065, za), (xb, Y - 0.065, zb), (0.04, 0.04), color, bisel=0))
    mx, my = Wd / 2 + 0.17, Y - 0.62
    partes.append(C.caja_en('Mupi', (0.24, 1.3, 2.0), (mx, my, 1.2), V, bisel=b))
    if d < 2:
        partes.append(C.caja_en('MupiPie', (0.32, 1.2, 0.2), (mx, my, 0.1), V, bisel=b))
        copete = [(my - 0.66, 2.18), (my + 0.66, 2.18), (my + 0.62, 2.28), (my + 0.30, 2.34), (my, 2.50), (my - 0.30, 2.34), (my - 0.62, 2.28)]
        partes.append(C.prisma('Copete', copete, 0.30, V, 'X', bisel=0, centro=mx))
    # Poste de la parada: disco verde con el autobús.
    px, py = -Wd / 2 - 0.42, -0.62
    partes.append(C.tubo('PosteParada', (px, py, 0), (px, py, 3.22), 0.06, V, lados=(6, 6, 4)[d]))
    partes.append(C.prisma('Disco', disco(py, 2.92, 0.36, (12, 8, 6)[d]), 0.10, VP, 'X', bisel=0, centro=px))
    if d < 2:
        partes.append(C.caja_en('Autobus', (0.15, 0.44, 0.26), (px, py, 2.94), W, bisel=0))
        partes.append(C.caja_en('Horario', (0.15, 0.42, 0.48), (px, py, 1.55), V, bisel=0))
        partes.append(C.caja_en('Horario', (0.19, 0.34, 0.40), (px, py, 1.55), W, bisel=0))
    if d == 0:
        for y in (-0.135, 0.0, 0.135):
            partes.append(C.caja_en('Ventanilla', (0.19, 0.10, 0.09), (px, py + y, 2.99), VP, bisel=0))
        for y in (-0.12, 0.12):
            rueda = E.torno('Rueda', [(0.05, -0.095, F), (0.05, 0.095, F)], lados=6)
            partes.append(C.transformar(rueda, (px, py + y, 2.81), (0, PI / 2, 0)))
        partes.append(C.transformar(E.torno('Pie', [(0.16, 0.0, V), (0.16, 0.07, V), (0.065, 0.18, V)], lados=8), (px, py, 0)))
        partes.append(C.transformar(E.torno('Remate', [(0.05, 3.26, L), (0.085, 3.33, L), (0.0, 3.42, L)], lados=6), (px, py, 0)))
        for z in (1.66, 1.56, 1.46):
            partes.append(C.caja_en('Renglon', (0.225, 0.22, 0.03), (px, py, z), VP, bisel=0))
    return C.terminar(C.unir(partes, 'MarquesinaParis'), 0.1, 0.7)


def marquesina_cristal(d):
    o = LM.marquesina_cristal(d)
    o.name = 'MarquesinaParisCristal'
    return o


def marquesina_luz(d):
    """El cartel del cabaré: la calavera con boina, bigote y pañuelo ante la torre. Como el de la Gran Vía, cada pieza
    atraviesa la caja y se ve por las dos caras."""
    x0, y0 = LM.MQ_ANCHO / 2 + 0.17, LM.MQ_FONDO - 0.62
    H, T = 'hueso_calido', 'tinta'

    def capa(puntos, grosor, color):
        return C.prisma('Capa', [(y0 + y, z) for y, z in puntos], grosor, color, 'X', bisel=0, centro=x0)

    partes = [capa(recuadro(0, 1.25, 1.12, 1.78), 0.29, 'mostaza')]
    if d < 2:
        torre = [(-0.50, 0.98), (-0.30, 0.98), (-0.19, 1.18), (0.19, 1.18), (0.30, 0.98), (0.50, 0.98), (0.20, 1.50), (0.06, 2.10),
                 (-0.06, 2.10), (-0.20, 1.50)]
        boina = [(-0.36, 1.62), (0.30, 1.62), (0.34, 1.70), (0.20, 1.82), (-0.12, 1.86), (-0.38, 1.76)]
        partes += [capa(torre, 0.305, 'salmon'),
                   capa(disco(0, 1.45, 0.25, 8, 0.95), 0.32, H), capa(recuadro(0, 1.21, 0.27, 0.17), 0.32, H),
                   capa(boina, 0.335, R),
                   capa([(-0.24, 1.08), (0.24, 1.08), (0.10, 0.93), (-0.10, 0.93)], 0.335, R),        # pañuelo
                   capa(recuadro(0, 0.73, 0.92, 0.20), 0.305, AZ), capa(recuadro(0, 0.53, 0.64, 0.06), 0.305, AZ)]
    if d == 0:
        bigote = [(-0.25, 1.39), (-0.21, 1.31), (-0.08, 1.27), (0.0, 1.31), (0.08, 1.27), (0.21, 1.31), (0.25, 1.39), (0.13, 1.345), (0.0, 1.36),
                  (-0.13, 1.345)]
        partes += [capa(disco(-0.105, 1.48, 0.072, 6), 0.335, T), capa(disco(0.105, 1.48, 0.072, 6), 0.335, T),
                   capa(bigote, 0.35, T), capa(recuadro(0.0, 1.88, 0.045, 0.09), 0.335, R)]
        partes += [capa(recuadro(y, 1.185, 0.022, 0.09), 0.335, T) for y in (-0.065, 0.0, 0.065)]
        partes += [capa(recuadro(y, 0.73, w, 0.10), 0.32, H) for y, w in ((-0.29, 0.20), (0.0, 0.24), (0.29, 0.20))]
    o = C.unir(partes, 'MarquesinaParisLuz')
    E.luz_propia(o, 1.0)
    return C.terminar(o, 0, 1, facetas=False)


# ------------------------------------------------------------------------------------------ Quiosco
def quiosco(d):
    """Quiosco de los bulevares: verde vivo, toldillo a rayas sobre la ventanilla, friso crema con medallones, cúpula de
    bulbo con nervios de latón y aguja. Vende periódicos y postales. La ventanilla mira a -Y."""
    lados = 8
    RQ = LM.QUIOSCO_R
    if d == 0:
        cuerpo = [(1.70, 0.0, V), (1.70, 0.12, V), (1.56, 0.18, VP), (1.50, 0.24, VP), (1.50, 0.86, V), (1.62, 0.90, V), (1.62, 0.98, V),
                  (1.42, 1.02, VP), (1.42, 2.36, L), (1.56, 2.40, L), (1.56, 2.45, CR), (1.56, 2.74, V), (1.88, 2.84, V), (1.88, 2.94, V), (0.0, 2.96, V)]
        bulbo = [(1.78, 2.94, VP), (1.72, 3.10, VP), (1.46, 3.42, VP), (1.02, 3.70, VP), (0.58, 3.92, VP), (0.34, 4.14, L), (0.42, 4.18, L),
                 (0.42, 4.24, V), (0.30, 4.42, V), (0.10, 4.62, L), (0.14, 4.70, L), (0.05, 4.80, L), (0.0, 5.25, L)]
    elif d == 1:
        cuerpo = [(1.70, 0.0, V), (1.68, 0.14, VP), (1.50, 0.24, VP), (1.50, 0.86, V), (1.62, 0.94, VP), (1.42, 1.02, VP), (1.42, 2.36, L),
                  (1.56, 2.45, CR), (1.56, 2.74, V), (1.88, 2.88, V), (0.0, 2.96, V)]
        bulbo = [(1.78, 2.92, VP), (1.46, 3.42, VP), (0.58, 3.92, VP), (0.34, 4.14, L), (0.42, 4.22, V), (0.10, 4.62, L), (0.0, 5.25, L)]
    else:
        cuerpo = [(1.70, 0.0, VP), (1.5, 0.95, 'pergamino'), (1.45, 2.36, CR), (1.6, 2.74, V), (1.85, 2.86, V)]
        bulbo = [(1.78, 2.92, VP), (1.46, 3.42, VP), (0.50, 3.95, VP), (0.36, 4.3, L), (0.0, 5.1, L)]
    partes = [E.torno('Cuerpo', cuerpo, lados=lados), E.torno('Bulbo', bulbo, lados=lados if d < 2 else 6)]
    if d == 2:
        return C.terminar(C.unir(partes, 'QuioscoParis'), 0.12, 0.7)

    def en_cara(o, a, r, t=0.0, z=0.0):
        """La pieza, hecha en el origen mirando a +X, sobre la cara de ángulo a."""
        return C.transformar(o, (r * math.cos(a) - t * math.sin(a), r * math.sin(a) + t * math.cos(a), z), (0, 0, a))

    rnd = random.Random(11)
    portadas = (AZ, R, 'cartel_amarillo', 'pergamino', 'salmon', W, 'niebla')
    for k in range(lados):
        a0 = 2 * PI * k / lados
        c, s = math.cos(a0), math.sin(a0)
        partes.append(C.tubo('Columna', (1.47 * c, 1.47 * s, 0.98), (1.47 * c, 1.47 * s, 2.40), 0.075, V, lados=(6, 4)[d]))
        if d == 0:
            nervio = [(1.80, 2.96), (1.74, 3.11), (1.47, 3.45), (1.02, 3.73), (0.52, 3.98)]
            for (ra, za), (rb, zb) in zip(nervio, nervio[1:]):
                partes.append(C.caja_entre('Nervio', (ra * c, ra * s, za), (rb * c, rb * s, zb), (0.07, 0.07), L, bisel=0))
            partes.append(C.bola('Pina', (1.84 * c, 1.84 * s, 3.03), (0.09, 0.09, 0.13), L, subdiv=0))
        a, apo, ancho = LM.cara_octogono(k, 1.42, lados)
        if d == 0:
            partes.append(en_cara(C.tubo('Medallon', (-0.03, 0, 0), (0.04, 0, 0), 0.10, L, lados=8), a, 1.56 * math.cos(PI / 8), 0, 2.60))
        if k == 6:
            continue
        if d == 1:
            partes.append(en_cara(C.caja_en('Portada', (0.05, ancho - 0.3, 1.1), (0, 0, 0), portadas[k % 7], bisel=0), a, apo, 0, 1.68))
            continue
        for f in range(2):
            for t in (-0.215, 0.215):
                caja = C.caja_en('Portada', (0.05, 0.36, 0.48), (0, 0, 0), rnd.choice(portadas), (rnd.uniform(-0.05, 0.05), 0, 0), bisel=0)
                partes.append(en_cara(caja, a, apo + 0.01, t, 1.38 + 0.56 * f))
            titulo = C.caja_en('Titulo', (0.05, 0.28, 0.07), (0, 0, 0), ('tinta', R)[(k + f) % 2], bisel=0)
            partes.append(en_cara(titulo, a, apo + 0.03, (-0.215, 0.215)[(k + f) % 2], 1.52 + 0.56 * f))
    # Ventanilla: hueco oscuro, mostrador, periódicos y toldillo a rayas.
    a, apo, ancho = LM.cara_octogono(6, 1.42, lados)
    partes.append(en_cara(C.caja_en('Ventana', (0.05, ancho - 0.2, 1.1), (0, 0, 0), 'tinta_parda', bisel=0), a, apo, 0, 1.72))
    partes.append(en_cara(C.caja_en('Mostrador', (0.46, ancho + 0.1, 0.09), (0, 0, 0), M, bisel=biselado(d)), a, 1.42, 0, 1.05))
    n = (6, 3)[d]
    w = (ancho + 0.16) / n
    for i in range(n):
        t = (i - (n - 1) / 2) * w
        tira = C.caja_entre('Toldillo', (0, 0, 0.32), (0.52, 0, 0), (0.05, w), (R, CR)[i % 2], bisel=0)
        partes.append(en_cara(tira, a, apo + 0.02, t, 2.12))
    if d == 0:
        for i, (t, h, color) in enumerate(((-0.33, 0.13, 'pergamino'), (0.0, 0.08, W), (0.32, 0.11, 'salmon'))):
            partes.append(en_cara(C.caja_en('Periodicos', (0.27, 0.23, h), (0, 0, 0), color, (0, 0, 0.12 * (i - 1)), bisel=0), a, 1.47, t, 1.095 + h / 2))
    return C.terminar(C.unir(partes, 'QuioscoParis'), 0.12, 0.7)


# ------------------------------------------------------------------------------------ Boca de metro
LETRAS = {  # trazos (x, z) en una celda de 1 x 1
    'M': [((0, 0), (0, 1)), ((0, 1), (0.5, 0.4)), ((0.5, 0.4), (1, 1)), ((1, 1), (1, 0))],
    'E': [((0, 0), (0, 1)), ((0, 1), (0.8, 1)), ((0, 0.5), (0.65, 0.5)), ((0, 0), (0.8, 0))],
    'T': [((0.5, 0), (0.5, 1)), ((0, 1), (1, 1))],
    'R': [((0, 0), (0, 1)), ((0, 1), (0.8, 0.9)), ((0.8, 0.9), (0.8, 0.55)), ((0.8, 0.55), (0, 0.45)), ((0.3, 0.48), (0.9, 0))],
    'O': [((0.15, 0), (0, 0.5)), ((0, 0.5), (0.15, 1)), ((0.15, 1), (0.85, 1)), ((0.85, 1), (1, 0.5)), ((1, 0.5), (0.85, 0)), ((0.85, 0), (0.15, 0))],
}


def tallo_metro(x, y):
    """El recorrido del tallo de la entrada: sube, se abre y se dobla hacia dentro como una planta."""
    s = 1 if x > 0 else -1
    return [(x, y, 0.0), (x, y, 1.6), (x + 0.10 * s, y, 2.5), (x + 0.06 * s, y - 0.05, 3.15), (x - 0.16 * s, y - 0.14, 3.55),
            (x - 0.44 * s, y - 0.25, 3.62)]


def boca_metro(d):
    """Boca de metro modernista: zócalo bajo de piedra, barandilla verde de cartelas ovaladas y dos tallos que se
    doblan con su farol naranja («Luz») sosteniendo el cartel amarillo del METRO."""
    b = biselado(d)
    L_, Wd = LM.METRO_L, LM.METRO_W
    y0, y1 = -L_ / 2, L_ / 2
    G = VL
    muro = 0.30
    partes = []
    yf = y1 - muro / 2
    for x in (-Wd / 2, Wd / 2):
        partes.append(C.caja_en('Zocalo', (muro, L_, 0.30), (x, 0, 0.15), 'granito', bisel=b))
    partes.append(C.caja_en('Zocalo', (Wd, muro, 0.30), (0, yf, 0.15), 'granito', bisel=b))
    tramos = [((-Wd / 2, y0 + 0.2), (-Wd / 2, yf)), ((Wd / 2, y0 + 0.2), (Wd / 2, yf)), ((-Wd / 2, yf), (Wd / 2, yf))]
    for (xa, ya), (xb, yb) in tramos:
        largo = math.hypot(xb - xa, yb - ya)
        ux, uy = (xb - xa) / largo, (yb - ya) / largo
        ang = math.atan2(uy, ux)
        partes.append(C.caja_entre('Pasamanos', (xa, ya, 1.14), (xb, yb, 1.14), (0.12, 0.10), G, bisel=b))
        if d == 2:
            partes.append(C.caja_entre('Reja', (xa, ya, 0.7), (xb, yb, 0.7), (0.8, 0.04), V, bisel=0))
            continue
        partes.append(C.caja_entre('Riel', (xa, ya, 0.40), (xb, yb, 0.40), (0.08, 0.07), G, bisel=0))
        n = max(2, round(largo / 0.95))
        for i in range(n):
            t = (i + 0.5) * largo / n
            # Cartela: un escudo ovalado con botón, entre montantes.
            esc = [(-0.26, 0.92), (-0.15, 1.08), (0.15, 1.08), (0.26, 0.92), (0.22, 0.62), (0.0, 0.44), (-0.22, 0.62)] if d == 0 else \
                  [(-0.26, 1.0), (0.26, 1.0), (0.0, 0.44)]
            o = C.prisma('Cartela', esc, 0.06, V, 'Y', bisel=0)
            partes.append(C.transformar(o, (xa + ux * t, ya + uy * t, 0), (0, 0, ang)))
            if d == 0:
                o = C.prisma('Boton', disco(0, 0.80, 0.12, 6), 0.10, 'salvia', 'Y', bisel=0)
                partes.append(C.transformar(o, (xa + ux * t, ya + uy * t, 0), (0, 0, ang)))
        for i in range(n + 1):
            t = min(max(i * largo / n, 0.04), largo - 0.04)
            partes.append(C.caja_en('Montante', (0.08, 0.08, 0.86), (xa + ux * t, ya + uy * t, 0.71), G, bisel=0))
    ye = y0 + 0.15
    for x in (-Wd / 2, Wd / 2):
        t = tallo_metro(x, ye)
        partes.append(curva('Tallo', t if d == 0 else [t[0], t[2], t[3], t[5]], 0.12, G, (7, 5, 4)[d], 0.05))
        if d < 2:
            pie = [(0.26, 0.0, G), (0.26, 0.16, G), (0.17, 0.34, G), (0.13, 0.62, G)]
            partes.append(C.transformar(E.torno('Pie', pie, lados=7 if d == 0 else 5), (x, ye, 0)))
        if d == 0:  # yemas y hojas del tallo
            s = 1 if x > 0 else -1
            for z, r in ((1.60, 0.15), (2.48, 0.135)):
                partes.append(C.bola('Nudo', (x + (0.10 * s if z > 2 else 0), ye, z), (r, r, 0.10), 'salvia', subdiv=0))
            partes.append(C.tubo('Hoja', (x + 0.10 * s, ye, 2.5), (x + 0.36 * s, ye, 2.86), 0.07, G, lados=4, radio2=0.012))
            partes.append(C.tubo('Caliz', (x - 0.44 * s, ye - 0.25, 3.66), (x - 0.44 * s, ye - 0.25, 3.50), 0.07, G, lados=6, radio2=0.17))
    # El cartel, colgado entre los dos tallos.
    zc, alto = 2.62, 0.52
    cartel = [(-Wd / 2, zc - alto / 2 + 0.06), (Wd / 2, zc - alto / 2 + 0.06), (Wd / 2 + 0.05, zc + alto / 2 - 0.10), (Wd / 2 - 0.35, zc + alto / 2),
              (0.0, zc + alto / 2 + 0.10), (-Wd / 2 + 0.35, zc + alto / 2), (-Wd / 2 - 0.05, zc + alto / 2 - 0.10)]
    partes.append(C.prisma('Cartel', cartel, 0.12, G, 'Y', bisel=0, centro=ye))
    partes.append(C.prisma('Fondo', [(x * 0.90, zc + (z - zc) * 0.78) for x, z in cartel], 0.17, 'mostaza', 'Y', bisel=0, centro=ye))
    if d < 2:
        celda, hueco = 0.24, 0.13
        ancho = 5 * celda + 4 * hueco
        for i, letra in enumerate('METRO'):
            if d == 1:
                partes.append(C.caja_en('Letra', (0.20, 0.21, 0.24), (-ancho / 2 + celda / 2 + i * (celda + hueco), ye, zc + 0.02), V, bisel=0))
                continue
            for cara in (-1, 1):  # por detrás, girado para que también se lea
                for (ax, az), (bx, bz) in LETRAS[letra]:
                    p, q = [(-cara * (-ancho / 2 + i * (celda + hueco) + u * celda), ye + cara * 0.09, zc - 0.10 + v * 0.26)
                            for u, v in ((ax, az), (bx, bz))]
                    partes.append(C.caja_entre('Letra', p, q, (0.05, 0.05), V, bisel=0))
    # La escalera, como la de la Gran Vía: peldaños cada vez más oscuros.
    hueco = Wd - muro
    colores = ('losa', 'losa_oscura', 'granito', 'granito_oscuro', 'fundicion_luz', 'tapa_registro', F, 'tinta_parda')
    n = len(colores) if d < 2 else 3
    paso = (L_ - muro - 0.15) / (n + 2)
    for i in range(n):
        color = colores[i] if d < 2 else colores[i * 3]
        partes.append(C.caja_en('Peldano', (hueco, paso, 0.02), (0, y0 + 0.1 + (i + 0.5) * paso, 0.012), color, bisel=0))
    fondo = y0 + 0.1 + n * paso
    partes.append(C.caja_en('Fondo', (hueco, y1 - muro - fondo, 0.02), (0, (fondo + y1 - muro) / 2, 0.012), 'tinta', bisel=0))
    return C.terminar(C.unir(partes, 'BocaMetroParis'), 0.1, 0.7)


def boca_metro_luz(d):
    """Los dos faroles naranjas, como capullos."""
    partes = []
    ye = -LM.METRO_L / 2 + 0.15
    for x in (-LM.METRO_W / 2, LM.METRO_W / 2):
        fx, fy, fz = tallo_metro(x, ye)[-1]
        capullo = [(0.0, -0.32, 'brasa_viva'), (0.12, -0.18, 'brasa_viva'), (0.17, -0.02, 'farola'), (0.10, 0.10, 'farola'), (0.0, 0.11, 'farola')]
        partes.append(C.transformar(E.torno('Farol', capullo if d < 2 else capullo[::2], lados=(8, 6, 4)[d]), (fx, fy, fz - 0.12)))
    o = C.unir(partes, 'BocaMetroParisLuz')
    E.luz_propia(o, 1.0)
    return C.terminar(o, 0, 1)


# ------------------------------------------------------------------------------- Sombrilla y terraza
def sombrilla(d):
    """Sombrilla de café parisino: lona azul marino lisa, con el borde y el faldón crema."""
    G = 'granito_oscuro'
    if d == 0:
        lona = P.lona_tensa('Lona', 8, [(0, 2.66), (0.80, 2.45), (1.36, 2.255)], 0.05, 0, (AZ,))
        borde = P.lona_tensa('Borde', 8, [(1.36, 2.255), (1.55, 2.19)], 0.05, 0.13, (CR,), hueco=0.95)
        telas = [lona, borde]
    else:
        telas = [P.lona_redonda('Lona', 8, [(0, 2.66), (1.40, 2.24)], 0.05, 0, (AZ,)),
                 P.lona_redonda('Borde', 8, [(1.40, 2.24), (1.55, 2.19)], 0.05, (0.15, 0)[d - 1], (CR,), festones=False, por_debajo=d == 1)]
        if d == 2:
            telas = [P.lona_redonda('Lona', 8, [(0, 2.66), (1.55, 2.19)], 0.05, 0, (AZ,))]
    for tela in telas:
        E.viento(tela, 1.0)
    partes = telas + [C.tubo('Mastil', (0, 0, 0), (0, 0, 2.70 if d < 2 else 2.62), 0.05, W, lados=(6, 6, 4)[d])]
    partes.append(E.torno('Pie', [(0.29, 0.0, G), (0.29, 0.07, G), (0.09, 0.13, V), (0.0, 0.14, V)], lados=(8, 6, 5)[d]))
    if d < 2:
        partes.append(E.torno('Remate', [(0.06, 2.63, L), (0.10, 2.70, L), (0.06, 2.80, L), (0.0, 2.88, L)], lados=6))
    if d == 0:
        partes.append(E.torno('Collarin', [(0.09, 2.08, L), (0.09, 2.16, L), (0.0, 2.18, L)], lados=6))
        for i in range(8):
            a = 2 * PI * i / 8
            c, s = math.cos(a), math.sin(a)
            medio = (0.80 * c, 0.80 * s, 2.385)
            partes.append(C.tubo('Varilla', medio, (1.50 * c, 1.50 * s, 2.145), 0.028, W, lados=4))
            if i % 2 == 0:
                partes.append(C.tubo('Tirante', (0.07 * c, 0.07 * s, 2.12), medio, 0.026, W, lados=4))
    return C.terminar(C.unir(partes, 'SombrillaParis'), 0.08, 0.7)


def silla(d):
    """Silla de mimbre de bistró: patas y arco de caña dorada, asiento y respaldo tejidos en crema y azul. Frente a -Y."""
    K = 'mostaza'
    b = 0
    g = (0.055, 0.055)
    partes = []
    for x in (-1, 1):
        partes.append(C.caja_entre('Pata', (0.20 * x, -0.20, 0.0), (0.18 * x, -0.16, 0.43), g, K, bisel=b))
        partes.append(C.caja_entre('Pata', (0.20 * x, 0.20, 0.0), (0.18 * x, 0.155, 0.44), g, K, bisel=b))
    partes.append(C.caja_en('Asiento', (0.47, 0.44, 0.07), (0, 0, 0.455), CR if d else K, bisel=biselado(d)))
    inclina = 0.22

    def atras(x, z):
        return (x, 0.175 + inclina * (z - 0.44), z)

    def tejido(nombre, puntos, grosor, color, y=0.0):
        o = C.prisma(nombre, puntos, grosor, color, 'Y', bisel=0)
        for v in o.data.vertices:
            v.co.y += y + 0.175 + inclina * (v.co.z - 0.44)
        return o

    panel = [(-0.17, 0.48), (0.17, 0.48), (0.19, 0.70), (0.11, 0.85), (-0.11, 0.85), (-0.19, 0.70)]
    if d == 2:
        partes.append(tejido('Respaldo', [(-0.2, 0.46), (0.2, 0.46), (0.2, 0.72), (0.0, 0.89), (-0.2, 0.72)], 0.05, CR))
        return C.unir(partes, 'Silla')
    partes.append(tejido('Respaldo', panel, 0.035, CR))
    arco = [(-0.18, 0.44), (-0.215, 0.70), (-0.13, 0.875), (0.13, 0.875), (0.215, 0.70), (0.18, 0.44)]
    for p, q in zip(arco, arco[1:]):
        partes.append(C.caja_entre('Arco', atras(*p), atras(*q), g, K, bisel=0))
    if d == 0:
        partes.append(C.caja_en('Tejido', (0.38, 0.35, 0.02), (0, -0.01, 0.488), CR, bisel=0))
        for x in (-0.115, 0.0, 0.115):
            partes.append(C.caja_en('Raya', (0.045, 0.35, 0.02), (x, -0.01, 0.494), AZ, bisel=0))
            partes.append(tejido('Raya', recuadro(x, 0.66, 0.045, 0.34), 0.055, AZ))
        for x in (-1, 1):
            partes.append(C.caja_entre('Riostra', (0.19 * x, -0.18, 0.18), (0.18 * x, 0.10, 0.42), (0.04, 0.04), K, bisel=0))
    return C.unir(partes, 'Silla')


def terraza(d):
    """Velador de bistró con canto de latón y tres sillas de mimbre. De cerca, el desayuno: café, cruasán, vino y flores."""
    TP = 'tinta_parda'
    if d == 2:
        partes = [E.torno('Tablero', [(0.40, 0.69, L), (0.40, 0.76, W), (0.0, 0.762, W)], lados=6),
                  C.tubo('Pedestal', (0, 0, 0.03), (0, 0, 0.70), 0.065, V, lados=4)]
    else:
        partes = [E.torno('Tablero', [(0.36, 0.68, L), (0.41, 0.69, L), (0.41, 0.75, L), (0.375, 0.767, W), (0.0, 0.767, W)], lados=(12, 8)[d]),
                  C.tubo('Pedestal', (0, 0, 0.12), (0, 0, 0.70), 0.06, V, lados=6)]
        for k in range(3):
            a = PI / 3 + k * 2 * PI / 3 + 0.35
            c, s = math.cos(a), math.sin(a)
            partes.append(C.caja_entre('Pata', (0.03 * c, 0.03 * s, 0.24), (0.31 * c, 0.31 * s, 0.04), (0.07, 0.07), V, bisel=0))
    if d == 0:
        taza = C.unir([E.torno('Plato', [(0.05, 0.0, W), (0.085, 0.018, W), (0.0, 0.02, W)], lados=8),
                       E.torno('Taza', [(0.035, 0.02, R), (0.052, 0.085, R), (0.04, 0.085, TP), (0.0, 0.075, TP)], lados=6)], 'Cafe')
        partes.append(P.en_mesa(taza, 20, 0.27))
        plato = [E.torno('Plato', [(0.07, 0.0, W), (0.105, 0.02, W), (0.0, 0.022, W)], lados=8)]
        for x, y, r, giro in ((-0.055, 0.018, 0.028, 0.6), (0.0, -0.012, 0.04, 0.0), (0.055, 0.018, 0.028, -0.6)):
            plato.append(C.transformar(C.bola('Cruasan', (0, 0, 0), (0.042, r, r), 'ocre', subdiv=0), (x, y, 0.045), (0, 0, -giro)))
        partes.append(P.en_mesa(C.unir(plato, 'Cruasan'), 150, 0.24, 0.5))
        copa = E.torno('Copa', [(0.035, 0.0, 'cristal'), (0.01, 0.012, 'cristal'), (0.01, 0.07, 'cristal'), (0.04, 0.10, 'corbata'),
                                (0.038, 0.145, 'corbata'), (0.0, 0.14, 'corbata')], lados=6)
        partes.append(P.en_mesa(copa, 262, 0.25))
        flor = [E.torno('Jarron', [(0.028, 0.0, AZ), (0.036, 0.05, AZ), (0.02, 0.10, AZ), (0.0, 0.10, AZ)], lados=6),
                C.bola('Flor', (0.0, 0.0, 0.17), (0.05, 0.05, 0.045), 'flor_roja', subdiv=0),
                C.bola('Hojas', (0.0, 0.0, 0.115), (0.045, 0.045, 0.03), 'hoja', subdiv=0)]
        partes.append(P.en_mesa(C.unir(flor, 'Flor'), 85, 0.17))
    for a, dist, desvio in P.SILLAS:
        partes.append(C.transformar(silla(d), (dist * math.cos(a), dist * math.sin(a), 0), (0, 0, a - PI / 2 + desvio)))
    return C.terminar(C.unir(partes, 'TerrazaParis'), 0.08, 0.7)


# --------------------------------------------------------------------------------- Carrito de crepes
def carrito(d):
    """Carrito de crepes: caja azul marino con panel crema y una crepe pintada, plancha redonda con la crepe haciéndose
    (de ella sale el vapor de CityLife), botes de crema y toldo a rayas azul y crema. Frente a -Y."""
    b = biselado(d)
    partes = [C.caja_en('Chasis', (1.24, 0.62, 0.06), (0, 0, 0.31), F, bisel=b),
              C.caja_en('Cuerpo', (1.30, 0.70, 0.62), (0, 0, 0.65), AZ, bisel=b),
              C.caja_en('Mostrador', (1.44, 0.84, 0.08), (0, 0, 0.99), W, bisel=b)]
    if d < 2:
        partes.append(C.caja_en('Moldura', (1.36, 0.76, 0.07), (0, 0, 0.915), L, bisel=b))
        partes.append(C.caja_en('Panel', (0.74, 0.05, 0.40), (-0.22, -0.355, 0.65), CR, bisel=0))
        # La crepe doblada en cucurucho, con su papel.
        partes.append(C.prisma('Crepe', [(-0.22, 0.48), (-0.05, 0.76), (-0.14, 0.82), (-0.30, 0.82), (-0.39, 0.76)], 0.05, 'ocre', 'Y', bisel=0, centro=-0.385))
        partes.append(C.prisma('Papel', [(-0.22, 0.475), (-0.13, 0.625), (-0.31, 0.625)], 0.05, R, 'Y', bisel=0, centro=-0.40))
        partes.append(C.tubo('Eje', (0.34, -0.40, 0.36), (0.34, 0.40, 0.36), 0.045, F, lados=6))
        for y in (-0.27, 0.27):
            partes.append(C.tubo('Vara', (-0.62, y, 0.82), (-0.98, y, 0.93), 0.036, F, lados=6))
        partes.append(C.tubo('Agarre', (-0.98, -0.33, 0.93), (-0.98, 0.33, 0.93), 0.045, M, lados=6))
    for y in (-0.42, 0.42):
        partes.append(P.rueda(d, 0.34, y))
    for y in (-0.26, 0.26):
        partes.append(C.caja_en('Pata', (0.085, 0.085, 0.30), (-0.56, y, 0.15), F, bisel=0))
    for x in (-0.64, 0.64):
        for y in (-0.34, 0.34):
            partes.append(C.tubo('Poste', (x, y, 1.03), (x, y, 2.03), 0.042, W, lados=(6, 4, 4)[d]))
    if d < 2:
        n = (5, 4)[d]
        arco = [(0.52 * math.sin(PI * (k / (n - 1) - 0.5)), 2.02 + 0.15 * math.cos(PI * (k / (n - 1) - 0.5))) for k in range(n)]
        toldo = P.boveda('Toldo', -0.78, 0.78, 6, arco, 0.05, 0.18, (AZ, CR), festones=d == 0)
    else:
        toldo = C.caja_en('Toldo', (1.56, 1.04, 0.10), (0, 0, 2.08), AZ, bisel=0)
    E.viento(toldo, 1.0)
    partes.append(toldo)
    plancha = [(0.27, 1.03, F), (0.29, 1.10, F), (0.29, 1.15, F), (0.255, 1.155, 'ocre'), (0.24, 1.175, 'mostaza'), (0.0, 1.18, 'mostaza')]
    partes.append(E.torno('Plancha', plancha if d < 2 else plancha[1::2], lados=(12, 8, 6)[d]))
    if d == 0:
        partes.append(C.caja_entre('Rastrillo', (0.05, -0.05, 1.20), (0.36, -0.20, 1.27), (0.035, 0.03), M, bisel=0))
        partes.append(C.caja_en('Rastrillo', (0.05, 0.22, 0.035), (0.05, -0.05, 1.20), M, (0, 0, -0.4), bisel=0))
        for x, y, color in ((-0.50, -0.12, 'traje_pardo'), (-0.50, 0.08, R), (-0.50, 0.27, 'cartel_amarillo')):
            bote = [(0.065, 1.03, color), (0.065, 1.18, W), (0.07, 1.185, W), (0.07, 1.23, W), (0.0, 1.235, W)]
            partes.append(C.transformar(E.torno('Bote', bote, lados=6), (x, y, 0)))
        for i in range(3):  # crepes hechas, en su plato
            partes.append(C.transformar(E.torno('Crepe', [(0.12 - 0.008 * i, 0, 'ocre'), (0.115 - 0.008 * i, 0.022, 'mostaza'), (0.0, 0.024, 'mostaza')], lados=8),
                                        (0.49, 0.14, 1.03 + 0.022 * i)))
    return C.terminar(C.unir(partes, 'CarritoCrepes'), 0.1, 0.7)


# ------------------------------------------------------------------------------------------- Piezas
def con_luz(nombre, pieza, tipo, luz):
    return lambda: E.lods(nombre, pieza, tipo) + E.lods(nombre + 'Luz', luz, 'pequeno')


PIEZAS = {
    'FarolaParis': con_luz('FarolaParis', farola, 'mediano', farola_luz),
    'BancoParis': lambda: E.lods('BancoParis', banco, 'mediano'),
    'PapeleraParis': lambda: E.lods('PapeleraParis', papelera, 'pequeno'),
    'JardineraParis': lambda: E.lods('JardineraParis', macetero, 'mediano'),
    'BolardoParis': lambda: E.lods('BolardoParis', bolardo, 'pequeno'),
    'MarquesinaParis': lambda: (E.lods('MarquesinaParis', marquesina, 'grande')
                                + E.lods('MarquesinaParisCristal', marquesina_cristal, 'pequeno')
                                + E.lods('MarquesinaParisLuz', marquesina_luz, 'pequeno')),
    'QuioscoParis': lambda: E.lods('QuioscoParis', quiosco, 'grande'),
    'BocaMetroParis': con_luz('BocaMetroParis', boca_metro, 'grande', boca_metro_luz),
    'SombrillaParis': lambda: E.lods('SombrillaParis', sombrilla, 'mediano'),
    'TerrazaParis': lambda: E.lods('TerrazaParis', terraza, 'grande'),
    'CarritoCrepes': lambda: E.lods('CarritoCrepes', carrito, 'grande'),
}

if __name__ == '__main__':
    C.ejecutar(PIEZAS)
