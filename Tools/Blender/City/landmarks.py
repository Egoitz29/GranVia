"""Piezas grandes y árboles de la Gran Vía (tarea B5): quiosco de prensa, marquesina del autobús, boca de metro,
fuente de la plaza, monumento ecuestre y los tres árboles de la calle. Sigue Docs/GuiaDeEstilo.md con estilo.py y
las ayudas de calle.py, igual que props.py (B4).

    blender -b -P Tools/Blender/City/landmarks.py -- [Pieza ...] [--sin-vista]

Escribe Assets/_Project/Art/City/Models/<Pieza>.fbx (con _LOD0.._LOD2) y Docs/Estilo/Calle/<Pieza>.png.
StreetArtPreparer («Gran Vía › Preparar el arte de la calle») monta los prefabs y el StreetKit.

Son las piezas que dan carácter a la calle: se reconocen como madrileñas (el quiosco verde de forja, la boca de
metro con balaustrada y farolas, la fuente de tazas, el jinete de bronce sobre pedestal, los plátanos de sombra)
sin copiar ningún monumento ni ninguna marca reales.

Huellas que respeta cada pieza (StreetDresser.cs las usa para que la gente las rodee; entre paréntesis, el giro
con que se coloca):
  Quiosco 1,9 m de radio (90°) · Marquesina 5 círculos de 0,75 m a lo largo de X, de -1,9 a +1,9 m; el lado
  abierto mira a la calzada · BocaMetro 5 círculos de 1,6 m cada 1,15 m a lo largo del mundo X (90°): la pieza
  es larga en Y de Blender · Fuente 6,5 m; los 12 chorros salen del borde del vaso a 5,1 m del centro y 0,75 m de
  alto, hacia dentro (CityLife) · Monumento 2,9 m (90°) · Árboles 0,32 m el tronco; la copa, por encima de 3 m.

Los árboles llevan dos mallas por LOD: el tronco (material de la paleta) y la copa («Copa» en el nombre:
StreetArtPreparer le pone el material de follaje, GranVia/City/Foliage). La copa son 3–5 volúmenes redondeados y
facetados, no tarjetas de hojas. Color de vértice de la copa: r = oclusión, g = orden en que se seca y cae cada
volumen, b = viento, a = distancia al centro de su volumen / 4 m; la normal de la copa apunta desde ese centro,
así el shader encoge cada volumen hacia su centro cuando cae (y facetea la luz con las derivadas).
"""

import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import calle as C  # noqa: E402

E = C.E
PI = math.pi
F, FL, V, VL, L, M = 'fundicion', 'fundicion_luz', 'verde_forja', 'verde_forja_luz', 'laton', 'madera'


def biselado(d):
    """Bisel de la guía en LOD0; sin bisel en los LOD lejanos."""
    return None if d == 0 else 0


def polar(r, a, z=0.0):
    return (r * math.cos(a), r * math.sin(a), z)


def en_anillo(objs_fn, n, r, z=0.0, desfase=0.0, mira=True):
    """Copias de una pieza alrededor de Z: objs_fn(i) crea la pieza en el origen mirando a +X."""
    partes = []
    for i in range(n):
        a = desfase + 2 * PI * i / n
        o = objs_fn(i)
        partes.append(C.transformar(o, polar(r, a, z), (0, 0, a if mira else 0)))
    return partes


# =============================================================================================== Árboles
# Cada especie: tronco hasta la horquilla, ramas hacia los volúmenes de la copa y los volúmenes
# (centro, radios, color, orden de caída). La g alta cae la última; por encima de _Shed (0,85) no cae.
ESPECIES = {
    # Plátano de sombra: el árbol del paseo. Tronco claro y una copa ancha de cinco volúmenes.
    'ArbolA': dict(
        tronco='tronco_luz', base=0.25, horquilla=2.8, alto_tronco=3.3, ladeo=(0.08, 0.03),
        volumenes=[((0.0, 0.0, 6.6), (2.5, 2.35, 1.9), 'hoja_luz', 0.82),
                   ((1.85, 0.6, 5.2), (1.85, 1.7, 1.45), 'hoja', 0.35),
                   ((-1.55, 1.35, 5.4), (1.8, 1.7, 1.45), 'hoja', 0.58),
                   ((-0.9, -1.75, 5.0), (1.75, 1.6, 1.4), 'hoja_sombra', 0.2),
                   ((1.05, -1.25, 6.45), (1.55, 1.5, 1.3), 'hoja_luz', 0.7)],
        lod2=((0.0, 0.0, 5.85), (3.4, 3.2, 2.4), 'hoja')),
    # Castaño: copa redonda y oscura, más baja, que se abre en dos ramas.
    'ArbolB': dict(
        tronco='tronco', base=0.27, horquilla=2.3, alto_tronco=2.8, ladeo=(-0.05, 0.07),
        volumenes=[((0.0, 0.1, 5.8), (2.6, 2.5, 2.2), 'hoja', 0.8),
                   ((1.7, -0.7, 4.6), (1.75, 1.65, 1.4), 'hoja_sombra', 0.28),
                   ((-1.65, -0.5, 4.75), (1.8, 1.65, 1.45), 'hoja_sombra', 0.5),
                   ((0.1, 1.7, 4.65), (1.65, 1.6, 1.35), 'hoja', 0.15)],
        lod2=((0.0, 0.1, 5.3), (3.2, 3.05, 2.5), 'hoja_sombra')),
    # Olmo alto y estrecho: tres volúmenes apilados, el más claro arriba.
    'ArbolC': dict(
        tronco='tronco', base=0.23, horquilla=3.4, alto_tronco=7.6, ladeo=(0.04, -0.04),
        volumenes=[((0.1, 0.05, 8.5), (1.6, 1.55, 1.75), 'hoja_luz', 0.78),
                   ((0.5, -0.3, 6.85), (1.9, 1.8, 1.6), 'hoja', 0.45),
                   ((-0.55, 0.4, 6.3), (1.6, 1.5, 1.45), 'hoja', 0.6),
                   ((-0.1, 0.1, 5.0), (1.95, 1.85, 1.35), 'hoja_sombra', 0.22)],
        lod2=((0.0, 0.0, 6.6), (2.2, 2.1, 3.4), 'hoja')),
}


def volumen(nombre, centro, radios, color, subdiv, semilla, orden, rugosidad=0.07, aplasta=0.62):
    """Un volumen de la copa: icosfera algo irregular con la panza aplanada (como una nube). Normales
    radiales desde su centro y, en el color de vértice, oclusión (más oscuro abajo), orden de caída, viento y
    distancia al centro: lo necesita Foliage.shader para encogerlo al caer."""
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=1.0)
    rnd = random.Random(semilla)
    cx, cy, cz = centro
    for v in bm.verts:
        f = 1.0 + rnd.uniform(-rugosidad, rugosidad)
        x, y, z = v.co.x * radios[0] * f, v.co.y * radios[1] * f, v.co.z * radios[2] * f
        if z < 0:
            z *= aplasta
        v.co = Vector((cx + x, cy + y, cz + z))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    zs = [v.co.z for v in bm.verts]
    E._pintar_caras(bm, bm.faces[:], color, min(zs), max(zs))
    o = E._objeto(nombre, bm)
    o['centro'] = centro
    o['orden'] = orden
    return o


def islas_de(o, centros):
    """A qué volumen pertenece cada vértice: cada volumen es una isla de la malla; se le asigna el centro más
    cercano a su centroide."""
    me = o.data
    vecinos = [[] for _ in me.vertices]
    for e in me.edges:
        a, b = e.vertices
        vecinos[a].append(b)
        vecinos[b].append(a)
    isla = [-1] * len(me.vertices)
    for inicio in range(len(me.vertices)):
        if isla[inicio] >= 0:
            continue
        grupo, pila = [], [inicio]
        isla[inicio] = 0
        while pila:
            v = pila.pop()
            grupo.append(v)
            for w in vecinos[v]:
                if isla[w] < 0:
                    isla[w] = 0
                    pila.append(w)
        centroide = sum((me.vertices[v].co for v in grupo), Vector()) / len(grupo)
        k = min(range(len(centros)), key=lambda i: (centros[i] - centroide).length)
        for v in grupo:
            isla[v] = k
    return isla


def datos_copa(o):
    """Tras las normales de estilo (que aquí no valen): normal radial desde el centro de cada volumen y color
    de vértice. Los volúmenes ya están unidos: cada vértice sabe de cuál es por la isla (lista 'islas')."""
    me = o.data
    islas = islas_de(o, [Vector(c) for c in o['centros']])
    capa = me.color_attributes.get('Color')
    normales = []
    for l in me.loops:
        p = me.vertices[l.vertex_index].co
        i = islas[l.vertex_index]
        c = Vector(o['centros'][i])
        d = p - c
        normales.append(d.normalized() if d.length > 1e-5 else Vector((0, 0, 1)))
        alto = o['altos'][i]
        t = max(0.0, min(1.0, (p.z - (c.z - alto)) / (2 * alto)))
        capa.data[l.index].color = (0.62 + 0.38 * t ** 0.7, o['ordenes'][i], 1.0, min(1.0, d.length / 4.0))
    me.normals_split_custom_set(normales)
    return o


def copa(nombre, vols, subdivs):
    """Une los volúmenes y guarda de qué volumen es cada vértice."""
    objs = [volumen('Volumen', c, r, color, subdivs[k], 7 + 13 * k, orden) for k, (c, r, color, orden) in enumerate(vols)]
    o = E.unir(objs, nombre)
    o['centros'] = [tuple(c) for c, _, _, _ in vols]
    o['altos'] = [r[2] for _, r, _, _ in vols]
    o['ordenes'] = [orden for _, _, _, orden in vols]
    return o


def rama(p, q, r1, r2, color, lados):
    return C.tubo('Rama', p, q, r1, color, lados=lados, radio2=r2)


def tronco(d, esp):
    """Tronco engordado con su pie ensanchado, la horquilla y una rama hacia cada volumen de la copa (acaban
    dentro, y se ven cuando la copa se cae). En LOD0 y LOD1, el alcorque de granito con tierra."""
    e = ESPECIES[esp]
    T = e['tronco']
    lados = (8, 6, 5)[d]
    b = e['base']
    lx, ly = e['ladeo']
    h = e['horquilla']
    tope = Vector((lx * h, ly * h, h))
    partes = []
    if d < 2:
        pie = [(b * 1.55, 0.0, T), (b * 1.3, 0.12, T), (b * 1.08, 0.35, T), (b, 0.6, T)]
        partes.append(E.torno('Pie', pie + [(b * 0.98, 0.62, T)], lados=lados))
        partes.append(rama((0, 0, 0.6), tope, b, b * 0.82, T, lados))
    else:
        partes.append(rama((0, 0, 0), tope, b * 1.2, b * 0.8, T, lados))
    vols = e['volumenes'] if d < 2 else [(e['lod2'][0], e['lod2'][1], None, 0)]
    if e['alto_tronco'] > h + 0.5:  # el olmo sigue recto por dentro de la copa
        arriba = Vector((lx * 0.3, ly * 0.3, e['alto_tronco']))
        partes.append(rama(tope, arriba, b * 0.82, b * 0.4, T, lados))
    for k, (c, r, _, _) in enumerate(vols):
        c = Vector(c)
        destino = tope + (c - tope) * 0.82
        if d == 2 and k > 0:
            break
        if d == 0:
            # Un codo a media altura: las ramas no salen rectas como palos.
            codo = tope + (destino - tope) * 0.45 + Vector((0, 0, 0.35))
            partes.append(rama(tope, codo, b * 0.62, b * 0.45, T, max(4, lados - 2)))
            partes.append(rama(codo, destino, b * 0.45, b * 0.2, T, max(4, lados - 2)))
            # Una ramita que asoma hacia fuera.
            fuera = Vector((c.x, c.y, 0)).normalized() if Vector((c.x, c.y)).length > 0.1 else Vector((1, 0, 0))
            ramita = codo + (destino - codo) * 0.5
            partes.append(rama(ramita, ramita + fuera * 0.9 + Vector((0, 0, 0.6)), b * 0.22, b * 0.1, T, 4))
        elif d == 1:
            partes.append(rama(tope, destino, b * 0.55, b * 0.25, T, 4))
        else:
            partes.append(rama(tope, destino, b * 0.75, b * 0.3, T, lados))
    if d < 2:
        borde = 0.13
        for k in range(4):
            a = k * PI / 2
            tramo = C.caja_en('Alcorque', (1.4, borde, 0.05), (0, 0.7 - borde / 2, 0.025), 'granito_oscuro', bisel=biselado(d))
            partes.append(C.transformar(tramo, (0, 0, 0), (0, 0, a)))
        partes.append(C.caja_en('Tierra', (1.4 - 2 * borde, 1.4 - 2 * borde, 0.02), (0, 0, 0.01), 'tierra', bisel=0))
    return C.terminar(C.unir(partes, esp), 0.18, 0.6)


def arbol_copa(d, esp):
    e = ESPECIES[esp]
    if d == 0:
        vols = e['volumenes']
        # Los dos mayores, más redondos; el resto, con el detalle justo.
        mayores = sorted(range(len(vols)), key=lambda k: -vols[k][1][0] * vols[k][1][1] * vols[k][1][2])[:2]
        return copa(f'{esp}Copa', vols, [3 if k in mayores else 2 for k in range(len(vols))])
    if d == 1:
        return copa(f'{esp}Copa', e['volumenes'], [2] * len(e['volumenes']))
    c, r, color = e['lod2']
    return copa(f'{esp}Copa', [(c, r, color, 0.6)], [2])


def arbol(esp):
    def hacer():
        troncos = E.lods(esp, lambda d: tronco(d, esp), 'arbol')
        copas = E.lods(f'{esp}Copa', lambda d: arbol_copa(d, esp), 'arbol')
        for o in copas:
            datos_copa(o)
            for k in list(o.keys()):
                if not k.startswith('granvia'):
                    del o[k]
        for t, c in zip(troncos, copas):
            total = E.triangulos(t) + E.triangulos(c)
            print(f'  {t.name} + {c.name}: {total} triángulos')
        return troncos + copas
    return hacer


# =============================================================================================== Quiosco
QUIOSCO_R = 1.5          # radio (a los vértices) del cuerpo octogonal
PORTADAS = ('cartel_azul', 'toldo_rojo', 'cartel_amarillo', 'pergamino', 'toldo_verde', 'cornisa', 'terracota')


def cara_octogono(k, r, lados=8):
    """Centro (ángulo y apotema) y ancho de la cara k de un polígono de radio r a los vértices."""
    a = 2 * PI * (k + 0.5) / lados
    return a, r * math.cos(PI / lados), 2 * r * math.sin(PI / lados)


def quiosco(d):
    """Quiosco de prensa de forja verde: zócalo de granito, mostrador, columnillas con capitel de latón, las
    portadas de las revistas colgadas en cada cara, friso crema y cúpula con faldón festoneado y remate.
    La ventanilla del vendedor mira a -Y."""
    import props
    lados = 8
    R = QUIOSCO_R
    if d == 0:
        cuerpo = [(1.70, 0.0, 'granito_oscuro'), (1.70, 0.10, 'granito_oscuro'), (1.66, 0.14, V), (1.56, 0.16, V),
                  (1.52, 0.22, V), (1.50, 0.88, VL), (1.64, 0.92, VL), (1.64, 1.00, V), (1.50, 1.04, 'tinta_parda'),
                  (1.42, 1.06, V), (1.42, 2.30, V), (1.56, 2.33, 'toldo_crema'), (1.56, 2.62, L),
                  (1.62, 2.66, L), (1.62, 2.72, V), (0.0, 2.74, V)]
    elif d == 1:
        cuerpo = [(1.70, 0.0, 'granito_oscuro'), (1.70, 0.12, V), (1.52, 0.16, V), (1.50, 0.88, VL), (1.64, 0.92, V),
                  (1.64, 1.0, V), (1.42, 1.06, V), (1.42, 2.30, V), (1.56, 2.33, 'toldo_crema'),
                  (1.56, 2.66, L), (1.62, 2.72, V), (0.0, 2.74, V)]
    else:
        cuerpo = [(1.70, 0.0, V), (1.6, 0.95, 'pergamino'), (1.45, 1.05, 'pergamino'), (1.45, 2.30, 'toldo_crema'),
                  (1.6, 2.35, 'toldo_crema'), (1.6, 2.7, V), (0.0, 2.74, V)]
    partes = [E.torno('Cuerpo', cuerpo, lados=lados)]
    # Cúpula: un tejado de zinc pintado con faldón festoneado; encima, linterna y remate de latón.
    perfiles = ([(0.0, 4.05), (0.45, 3.92), (1.05, 3.55), (1.6, 3.05), (2.0, 2.72)],
                [(0.0, 4.05), (1.05, 3.55), (2.0, 2.72)], [(0.0, 4.0), (2.0, 2.72)])
    tejado = props.lona_redonda('Tejado', lados * (2 if d == 0 else 1), perfiles[d], 0.09, (0.26, 0.26, 0)[d],
                                (V, V) if d else (V, VL), festones=d == 0)
    partes.append(tejado)
    if d < 2:
        linterna = [(0.34, 3.90, V), (0.34, 4.25, 'toldo_crema'), (0.40, 4.28, L), (0.40, 4.34, L), (0.24, 4.50, V),
                    (0.08, 4.62, L), (0.10, 4.70, L), (0.0, 4.95, L)]
        partes.append(E.torno('Linterna', linterna if d == 0 else linterna[::2] + [linterna[-1]], lados=lados))
    else:
        partes.append(E.torno('Linterna', [(0.3, 3.9, V), (0.0, 4.9, L)], lados=4))
    if d < 2:
        # Columnillas en las esquinas, del mostrador a la cornisa, con capitel y basa de latón.
        for k in range(lados):
            a = 2 * PI * k / lados
            p = polar(R - 0.03, a)
            partes.append(C.tubo('Columna', (p[0], p[1], 1.0), (p[0], p[1], 2.33), 0.085, V, lados=(6, 4)[d]))
            if d == 0:
                for z in (1.02, 2.18):
                    partes.append(C.tubo('Capitel', (p[0], p[1], z), (p[0], p[1], z + 0.13), 0.125, L, lados=6))
        # Portadas: revistas colgadas en las caras, salvo la ventanilla (cara que mira a -Y).
        rnd = random.Random(5)
        for k in range(lados):
            a, apo, ancho = cara_octogono(k, R - 0.08, lados)
            if abs(math.sin(a) + 1) < 0.1:  # cara de -Y: ventanilla con mostrador
                continue
            cols, filas = (2, 2) if d == 0 else (1, 1)
            w = (ancho - 0.26) / cols
            for f in range(filas):
                for c in range(cols):
                    color = rnd.choice(PORTADAS)
                    if d == 1:
                        color = PORTADAS[k % len(PORTADAS)]
                    alto = 1.05 / filas
                    t = (c - (cols - 1) / 2) * w
                    z = 1.22 + (f + 0.5) * (1.0 / filas) if d == 0 else 1.7
                    caja = C.caja_en('Portada', (0.05, w - 0.07, alto - 0.09 if d == 0 else 1.0), (0, 0, 0), color,
                                     (0, rnd.uniform(-0.06, 0.06) if d == 0 else 0, 0), bisel=0)
                    partes.append(C.transformar(caja, (apo * math.cos(a) - t * math.sin(a), apo * math.sin(a) + t * math.cos(a), z),
                                                (0, 0, a)))
            if d == 0:  # pinzas de la cuerda de cada fila
                for f in range(filas):
                    z = 1.22 + (f + 1) * (1.0 / filas) - 0.03
                    cuerda = C.caja_en('Cuerda', (0.045, ancho - 0.2, 0.045), (0, 0, 0), F, bisel=0)
                    partes.append(C.transformar(cuerda, (apo * math.cos(a) + 0.03 * math.cos(a), apo * math.sin(a) + 0.03 * math.sin(a), z), (0, 0, a)))
        # Ventanilla: interior oscuro, mostrador de madera y un montón de periódicos.
        a, apo, ancho = cara_octogono(6, R, lados)  # la cara 6 mira a -Y
        ventana = C.caja_en('Ventana', (0.04, ancho - 0.2, 1.05), (0, 0, 0), 'tinta_parda', bisel=0)
        partes.append(C.transformar(ventana, (apo * math.cos(a) * 0.93, apo * math.sin(a) * 0.93, 1.68), (0, 0, a)))
        mostrador = C.caja_en('Mostrador', (0.46, ancho + 0.1, 0.1), (0, 0, 0), M, bisel=biselado(d))
        partes.append(C.transformar(mostrador, (apo * math.cos(a), apo * math.sin(a), 1.05), (0, 0, a)))
        if d == 0:
            for i, (dt, h, color) in enumerate(((-0.25, 0.12, 'pergamino'), (0.05, 0.08, 'cornisa'), (0.3, 0.1, 'pergamino'))):
                pila = C.caja_en('Periodicos', (0.3, 0.22, h), (0, 0, 0), color, (0, 0, 0.15 * (i - 1)), bisel=0)
                partes.append(C.transformar(pila, (apo * math.cos(a) * 1.04 - dt * math.sin(a),
                                                   apo * math.sin(a) * 1.04 + dt * math.cos(a), 1.1 + h / 2), (0, 0, a)))
    return C.terminar(C.unir(partes, 'Quiosco'), 0.12, 0.7)


# ============================================================================================ Marquesina
MQ_ANCHO = 4.2      # a lo largo de X
MQ_FONDO = 0.62     # y del cristal trasero (el lado abierto mira a -Y)


def marquesina(d):
    """Marquesina del autobús: techo abovedado verde con canto de latón y su franja azul de línea, postes de fundición
    con basa y anillo, banco de listones con reposabrazos, panel trasero y lateral de cristal (aparte: «Cristal») y, al
    otro lado, el mupi iluminado con el cartel del teatro (aparte: «Luz»). Delante, el poste de la parada con el autobús."""
    b = biselado(d)
    W, Y = MQ_ANCHO, MQ_FONDO
    V, L, A, Cr = 'verde_forja', 'laton', 'cartel_azul', 'cornisa'
    partes = []
    # Techo: una bóveda rebajada (perfil a lo hondo), más alta en el centro.
    n = (7, 5, 3)[d]
    arriba = [(-0.95 + 1.9 * k / (n - 1), 2.68 + 0.26 * math.sin(PI * k / (n - 1))) for k in range(n)]
    abajo = [(y * 0.97, z - 0.09) for y, z in reversed(arriba)]
    partes.append(C.prisma('Techo', arriba + abajo, W + 0.3, V, 'X', bisel=0))
    partes.append(C.caja_en('Franja', (W + 0.36, 0.09, 0.22), (0, -0.95, 2.63), A, bisel=b))
    if d < 2:
        for z in (2.50, 2.76):
            partes.append(C.caja_en('Canto', (W + 0.40, 0.12, 0.045), (0, -0.95, z), L, bisel=0))
        partes.append(C.caja_en('Rotulo', (1.5, 0.06, 0.12), (-0.9, -1.0, 2.63), Cr, bisel=0))
        partes.append(C.caja_en('Numero', (0.34, 0.06, 0.15), (1.55, -1.0, 2.63), 'cartel_amarillo', bisel=0))
    # Postes traseros y sus ménsulas bajo el techo.
    xs = (-W / 2, 0.0, W / 2) if d < 2 else (-W / 2, W / 2)
    for x in xs:
        partes.append(C.caja_en('Poste', (0.13, 0.13, 2.66), (x, Y + 0.06, 1.33), F, bisel=b))
        if d < 2:
            partes.append(C.caja_entre('Mensula', (x, Y + 0.02, 2.15), (x, -0.62, 2.62), (0.09, 0.09), F, bisel=0))
        if d == 0:
            partes.append(C.caja_en('Basa', (0.24, 0.24, 0.16), (x, Y + 0.06, 0.08), F, bisel=b))
            partes.append(C.caja_en('Anillo', (0.19, 0.19, 0.07), (x, Y + 0.06, 2.08), L, bisel=0))
    if d < 2:
        for z in (0.3, 2.3):
            partes.append(C.caja_en('Larguero', (W, 0.1, 0.1), (0, Y + 0.06, z), F, bisel=0))
        # Banco de listones sobre dos ménsulas.
        for x in (-1.0, 1.0):
            partes.append(C.caja_en('Apoyo', (0.1, 0.42, 0.09), (x, Y - 0.17, 0.41), F, bisel=0))
        for y in ((-0.03, 0.09, 0.21) if d == 0 else (0.09,)):
            partes.append(C.caja_en('Liston', (2.6, 0.105 if d == 0 else 0.36, 0.07), (0, Y - 0.37 + y, 0.47), M, bisel=b))
        for z in ((0.68, 0.83) if d == 0 else (0.75,)):
            partes.append(C.caja_en('Respaldo', (2.6, 0.07, 0.11 if d == 0 else 0.24), (0, Y - 0.03, z), M, bisel=b))
    if d == 0:
        for x in (-1.24, 0.0, 1.24):  # reposabrazos
            partes.append(C.caja_en('Brazo', (0.07, 0.36, 0.06), (x, Y - 0.23, 0.70), F, bisel=0))
            partes.append(C.caja_en('Brazo', (0.07, 0.06, 0.22), (x, Y - 0.38, 0.59), F, bisel=0))
        partes.append(C.caja_en('Plano', (0.9, 0.05, 0.62), (-1.05, Y - 0.02, 1.55), 'pergamino', bisel=0))
        for (y0, z0), (y1, z1), color in (((-1.40, 1.38), (-0.72, 1.72), 'toldo_rojo'), ((-1.40, 1.68), (-0.70, 1.42), A)):
            partes.append(C.caja_entre('Linea', (y0, Y - 0.055, z0), (y1, Y - 0.055, z1), (0.045, 0.04), color, bisel=0))
    # Lateral del mupi (+X): caja de fundición; la cara luminosa va aparte.
    mx, my = W / 2 + 0.17, Y - 0.62
    partes.append(C.caja_en('Mupi', (0.24, 1.3, 2.0), (mx, my, 1.2), F, bisel=b))
    if d < 2:
        partes.append(C.caja_en('MupiPie', (0.32, 1.1, 0.2), (mx, my, 0.1), FL, bisel=b))
        partes.append(C.prisma('Copete', [(my - 0.68, 2.18), (my + 0.68, 2.18), (my + 0.50, 2.32), (my - 0.50, 2.32)], 0.30, V, 'X',
                               bisel=0, centro=mx))
    # Poste de la parada, delante a la izquierda: placa azul con el autobús (atraviesa la placa: se ve por las dos caras).
    px, py = -W / 2 - 0.40, -0.62
    partes.append(C.tubo('PosteParada', (px, py, 0), (px, py, 3.34), 0.065, F, lados=(6, 6, 4)[d]))
    partes.append(C.caja_en('Placa', (0.09, 0.66, 0.60), (px, py, 2.90), A, bisel=b))
    if d < 2:
        partes.append(C.caja_en('Autobus', (0.15, 0.46, 0.28), (px, py, 2.93), Cr, bisel=0))
        partes.append(C.caja_en('Horario', (0.15, 0.42, 0.44), (px, py, 1.55), F, bisel=0))
        partes.append(C.caja_en('Horario', (0.20, 0.34, 0.36), (px, py, 1.55), 'pergamino', bisel=0))
        partes.append(C.caja_en('Linea', (0.13, 0.66, 0.14), (px, py, 2.50), 'toldo_rojo', bisel=0))
    if d == 0:
        for y in (-0.14, 0.0, 0.14):
            partes.append(C.caja_en('Ventanilla', (0.20, 0.105, 0.10), (px, py + y, 2.98), A, bisel=0))
        for y in (-0.13, 0.13):
            rueda = E.torno('Rueda', [(0.055, -0.10, F), (0.055, 0.10, F)], lados=6)
            partes.append(C.transformar(rueda, (px, py + y, 2.785), (0, PI / 2, 0)))
        partes.append(C.transformar(E.torno('Pie', [(0.17, 0.0, F), (0.17, 0.07, F), (0.07, 0.18, F)], lados=6), (px, py, 0)))
        partes.append(C.transformar(E.torno('Remate', [(0.09, 3.32, L), (0.09, 3.38, L), (0.0, 3.47, L)], lados=6), (px, py, 0)))
        for z in (1.65, 1.56, 1.47):
            partes.append(C.caja_en('Renglon', (0.235, 0.22, 0.03), (px, py, z), A, bisel=0))
    return C.terminar(C.unir(partes, 'Marquesina'), 0.1, 0.7)


def marquesina_cristal(d):
    """Cristal trasero y lateral (StreetArtPreparer le pone el material de cristal transparente)."""
    W, Y = MQ_ANCHO, MQ_FONDO
    partes = [C.caja_en('Cristal', (W - 0.1, 0.03, 1.95), (0, Y + 0.06, 1.3), 'cristal', bisel=0),
              C.caja_en('Cristal', (0.03, 1.15, 1.95), (-W / 2, Y - 0.55, 1.3), 'cristal', bisel=0)]
    return C.terminar(C.unir(partes, 'MarquesinaCristal'), 0, 1)


def marquesina_luz(d):
    """Las dos caras del mupi: el cartel de una función de la Muerte (calavera con bombín ante la luna), que se enciende
    de noche. Cada pieza atraviesa la caja y asoma por los dos lados; va sin facetar para que las capas no se crucen."""
    W, Y = MQ_ANCHO, MQ_FONDO
    x0, y0 = W / 2 + 0.17, Y - 0.62
    H, T, R = 'hueso_calido', 'tinta', 'toldo_rojo'

    def redondel(r, z, y=0.0, n=10, aplasta=1.0):
        return [(y0 + y + r * math.cos(2 * PI * (k + 0.5) / n), z + r * aplasta * math.sin(2 * PI * (k + 0.5) / n)) for k in range(n)]

    def capa(puntos, grosor, color):
        return C.prisma('Capa', puntos, grosor, color, 'X', bisel=0, centro=x0)

    def recuadro(y, z, ancho, alto):
        return [(y0 + y - ancho / 2, z - alto / 2), (y0 + y + ancho / 2, z - alto / 2), (y0 + y + ancho / 2, z + alto / 2),
                (y0 + y - ancho / 2, z + alto / 2)]

    partes = [capa(recuadro(0, 1.25, 1.12, 1.78), 0.29, 'cartel_azul')]
    if d < 2:
        partes += [capa(redondel(0.46, 1.52, n=(12, 8)[d]), 0.305, 'cartel_amarillo'),
                   capa(redondel(0.25, 1.50, n=8, aplasta=0.95), 0.32, H),                  # cráneo
                   capa(recuadro(0, 1.27, 0.26, 0.17), 0.32, H),                            # mandíbula
                   capa(recuadro(0, 1.70, 0.72, 0.07), 0.335, T),                           # ala del bombín
                   capa([(y0 - 0.25, 1.72), (y0 + 0.25, 1.72), (y0 + 0.22, 1.90), (y0 + 0.12, 1.99), (y0 - 0.12, 1.99),
                         (y0 - 0.22, 1.90)], 0.335, T),
                   capa(recuadro(0, 0.88, 0.90, 0.20), 0.305, R),                           # título y renglones
                   capa(recuadro(0, 0.66, 0.66, 0.07), 0.305, H)]
    if d == 0:
        partes += [capa(recuadro(0, 1.765, 0.50, 0.06), 0.35, R),                           # cinta del bombín
                   capa(redondel(0.075, 1.50, -0.105, 6), 0.335, T), capa(redondel(0.075, 1.50, 0.105, 6), 0.335, T),
                   capa([(y0 - 0.035, 1.38), (y0 + 0.035, 1.38), (y0, 1.44)], 0.335, T)]
        partes += [capa(recuadro(y, 1.235, 0.022, 0.10), 0.335, T) for y in (-0.065, 0.0, 0.065)]   # dientes
        partes += [capa(recuadro(y, 0.88, w, 0.10), 0.32, H) for y, w in ((-0.27, 0.22), (0.0, 0.20), (0.27, 0.22))]
        partes.append(capa(recuadro(0, 0.54, 0.44, 0.05), 0.305, H))
    o = C.unir(partes, 'MarquesinaLuz')
    E.luz_propia(o, 1.0)
    return C.terminar(o, 0, 1, facetas=False)


# ========================================================================================== Boca de metro
METRO_L, METRO_W = 6.2, 2.9      # largo (Y) y ancho (X) del cerco; la entrada, en -Y


def boca_metro(d):
    """Boca de metro: pretil de granito con albardilla clara y barandilla de forja verde alrededor de la
    escalera, que se hunde en la oscuridad (peldaños cada vez más oscuros); dos pilares con farolas de globo
    en la entrada (los globos van aparte, «Luz») y el poste con el cartel rojo."""
    b = biselado(d)
    L_, W = METRO_L, METRO_W
    y0, y1 = -L_ / 2, L_ / 2
    G, GO, CO = 'granito', 'granito_oscuro', 'cornisa'
    partes = []
    # Pretil en U (lados en ±X y fondo en +Y), con albardilla.
    muro, alto = 0.32, 0.62
    for x in (-W / 2, W / 2):
        partes.append(C.caja_en('Pretil', (muro, L_, alto), (x, 0, alto / 2), G, bisel=b))
        partes.append(C.caja_en('Albardilla', (muro + 0.14, L_ + 0.1, 0.13), (x, 0, alto + 0.045), CO, bisel=b))
    partes.append(C.caja_en('Pretil', (W, muro, alto), (0, y1 - muro / 2, alto / 2), G, bisel=b))
    partes.append(C.caja_en('Albardilla', (W + 0.1, muro + 0.14, 0.13), (0, y1 - muro / 2, alto + 0.045), CO, bisel=b))
    if d < 2:
        partes.append(C.caja_en('Zocalo', (W + 0.2, L_ + 0.1, 0.1), (0, 0.05, 0.05), GO, bisel=b))
    # Barandilla sobre el pretil.
    zr0, zr1 = alto + 0.09, alto + 0.09 + 0.48
    tramos = [((-W / 2, y0 + 0.5), (-W / 2, y1 - muro / 2 + 0.06)), ((W / 2, y0 + 0.5), (W / 2, y1 - muro / 2 + 0.06)),
              ((-W / 2 + 0.05, y1 - muro / 2), (W / 2 - 0.05, y1 - muro / 2))]
    for (xa, ya), (xb, yb) in tramos:
        largo = math.hypot(xb - xa, yb - ya)
        partes.append(C.caja_entre('Pasamanos', (xa, ya, zr1), (xb, yb, zr1), (0.12, 0.1), V, bisel=b))
        if d == 0:
            partes.append(C.caja_entre('Riel', (xa, ya, zr0 + 0.06), (xb, yb, zr0 + 0.06), (0.07, 0.07), V, bisel=0))
            n = int(largo / 0.36)
            for i in range(1, n):
                t = i / n
                x, y = xa + (xb - xa) * t, ya + (yb - ya) * t
                partes.append(C.caja_en('Barrote', (0.08, 0.08, zr1 - zr0), (x, y, (zr0 + zr1) / 2), V, bisel=0))
                if i % 3 == 0:  # un adorno de latón cada pocos barrotes
                    partes.append(C.caja_en('Adorno', (0.13, 0.13, 0.13), (x, y, zr0 + 0.28), L, (PI / 4, 0, PI / 4), bisel=0))
        elif d == 1:
            panel = C.caja_entre('Reja', (xa, ya, (zr0 + zr1) / 2), (xb, yb, (zr0 + zr1) / 2), (0.03, zr1 - zr0), V, bisel=0)
            partes.append(panel)
    # Pilares de la entrada con su farola (el globo va aparte).
    for x in (-W / 2, W / 2):
        partes.append(C.caja_en('Pilar', (0.46, 0.46, 1.25), (x, y0 + 0.23, 0.625), G, bisel=b))
        partes.append(C.caja_en('Capitel', (0.6, 0.6, 0.16), (x, y0 + 0.23, 1.3), CO, bisel=b))
        if d < 2:
            partes.append(C.caja_en('Basa', (0.56, 0.56, 0.14), (x, y0 + 0.23, 0.07), GO, bisel=b))
            pie = [(0.17, 1.36, F), (0.09, 1.48, F), (0.08, 1.66, L), (0.13, 1.74, F), (0.0, 1.76, F)]
            partes.append(C.transformar(E.torno('PieFarola', pie, lados=6), (x, y0 + 0.23, 0)))
        else:
            partes.append(C.tubo('PieFarola', (x, y0 + 0.23, 1.35), (x, y0 + 0.23, 1.75), 0.06, F, lados=4))
    # La escalera: peldaños pintados, cada vez más oscuros, hasta la tinta del fondo.
    hueco = W - 2 * muro
    colores = ('losa', 'losa_oscura', 'granito', 'granito_oscuro', 'fundicion_luz', 'tapa_registro', 'fundicion', 'tinta_parda')
    n = len(colores) if d < 2 else 3
    paso = (L_ - muro - 0.15) / (n + 2)
    for i in range(n):
        color = colores[i] if d < 2 else colores[i * 3]
        partes.append(C.caja_en('Peldano', (hueco, paso, 0.02), (0, y0 + 0.1 + (i + 0.5) * paso, 0.012), color, bisel=0))
        if d == 0 and i < 5:  # mamperlán claro en el borde de cada peldaño
            partes.append(C.caja_en('Mamperlan', (hueco, 0.04, 0.012), (0, y0 + 0.1 + i * paso + 0.02, 0.026), 'losa', bisel=0))
    fondo = y0 + 0.1 + n * paso
    partes.append(C.caja_en('Fondo', (hueco, y1 - muro - fondo, 0.02), (0, (fondo + y1 - muro) / 2, 0.012), 'tinta', bisel=0))
    # Poste del cartel, junto a la entrada.
    px, py = W / 2 - 0.05, y0 - 0.3
    partes.append(C.tubo('PosteCartel', (px, py, 0), (px, py, 3.1), 0.085, F, lados=(6, 6, 4)[d]))
    if d < 2:
        partes.append(E.torno('Basa', [(0.18, 0.0, F), (0.18, 0.14, F), (0.09, 0.24, F), (0.0, 0.25, F)], lados=6))
        partes[-1] = C.transformar(partes[-1], (px, py, 0))
    # El cartel: rojo con marco de fundición (la franja crema va aparte y se enciende).
    cartel = [(-0.48, 2.78), (0.48, 2.78), (0.56, 2.98), (0.48, 3.18), (-0.48, 3.18), (-0.56, 2.98)]
    partes.append(C.prisma('Cartel', [(px + x - 0.0, z) for x, z in cartel], 0.16, 'toldo_rojo', 'Y', bisel=b, centro=py))
    return C.terminar(C.unir(partes, 'BocaMetro'), 0.1, 0.7)


def boca_metro_luz(d):
    """Globos de las farolas y la franja del cartel: se encienden de noche."""
    L_, W = METRO_L, METRO_W
    y0 = -L_ / 2
    partes = []
    for x in (-W / 2, W / 2):
        if d < 2:
            partes.append(C.bola('Globo', (x, y0 + 0.23, 1.92), (0.21, 0.21, 0.21), 'toldo_crema', subdiv=1))
        else:
            partes.append(C.caja_en('Globo', (0.26, 0.26, 0.28), (x, y0 + 0.23, 1.9), 'toldo_crema', bisel=0))
    px, py = W / 2 - 0.05, y0 - 0.3
    partes.append(C.caja_en('Franja', (1.0, 0.19, 0.15), (px, py, 2.98), 'toldo_crema', bisel=0))
    o = C.unir(partes, 'BocaMetroLuz')
    E.luz_propia(o, 1.0)
    return C.terminar(o, 0, 1)


# ================================================================================================ Fuente
CHORROS = 12          # CityLife.JetCount: a (k + 0,5)·30° y 5,1 m del centro, 0,75 m de alto
AGUA = 0.55           # altura del agua del vaso


def rana(d):
    """Rana de bronce que escupe el chorro, mirando a +X (hacia el centro, al colocarla)."""
    P, PL = 'verde_forja', 'verde_forja_luz'
    partes = [C.bola('Cuerpo', (0, 0, 0.1), (0.27, 0.22, 0.17), PL, subdiv=1, semilla=3),
              C.bola('Cabeza', (0.16, 0, 0.25), (0.16, 0.18, 0.12), PL, subdiv=1, semilla=4)]
    if d == 0:
        for y in (-0.07, 0.07):
            partes.append(C.bola('Ojo', (0.18, y * 1.4, 0.37), (0.065, 0.065, 0.065), P, subdiv=0))
            partes.append(C.bola('Pata', (-0.02, y * 3.0, 0.06), (0.15, 0.08, 0.08), P, subdiv=0))
    return C.unir(partes, 'Rana')


def fuente(d):
    """Fuente de la plaza: vaso redondo de piedra con borde ancho de cornisa y agua, doce ranas de bronce en
    el borde (de ellas salen los chorros de CityLife), y en medio un pedestal con volutas y dos tazas
    superpuestas con su agua, rematado por una piña de latón."""
    lados = (16, 12, 10)[d]
    G, GO, CR, CO, A = 'granito', 'granito_oscuro', 'crema', 'cornisa', 'agua'
    if d < 2:
        vaso = [(6.25, 0.0, GO), (6.25, 0.1, GO), (6.05, 0.13, CR), (6.0, 0.70, CR), (6.12, 0.74, CO), (6.14, 0.86, CO),
                (6.06, 0.92, CO), (5.60, 0.92, CO), (5.52, 0.86, G), (5.50, AGUA, A), (0.0, AGUA, A)]
    else:
        vaso = [(6.25, 0.0, CR), (6.1, 0.9, CO), (5.5, 0.9, A), (5.5, AGUA, A), (0.0, AGUA, A)]
    partes = [E.torno('Vaso', vaso, lados=lados, desfase=PI / lados)]
    # Pedestal central y dos tazas.
    if d == 0:
        centro = [(1.5, 0.3, GO), (1.5, 0.9, G), (1.6, 0.95, CO), (1.6, 1.05, CO), (1.0, 1.12, CR), (0.55, 1.3, CR),
                  (0.42, 1.6, CR), (0.5, 1.75, CO), (0.5, 1.82, CO), (0.36, 1.9, CR), (0.3, 2.15, CR),
                  # taza baja
                  (0.6, 2.25, CR), (1.5, 2.45, CR), (1.95, 2.6, CO), (1.95, 2.72, CO), (1.82, 2.76, A), (0.0, 2.7, A)]
        alta = [(0.26, 2.7, CR), (0.2, 3.0, CR), (0.28, 3.15, CO), (0.22, 3.25, CR), (0.18, 3.45, CR),
                (0.4, 3.55, CR), (0.92, 3.72, CO), (1.0, 3.8, CO), (0.9, 3.84, A), (0.0, 3.8, A)]
        pina = [(0.16, 3.8, CR), (0.12, 3.95, CR), (0.2, 4.05, L), (0.24, 4.2, L), (0.2, 4.4, L), (0.12, 4.55, L),
                (0.04, 4.65, L), (0.0, 4.75, L)]
    elif d == 1:
        centro = [(1.5, 0.3, G), (1.6, 1.0, CO), (0.5, 1.3, CR), (0.42, 1.8, CR), (0.3, 2.15, CR), (1.5, 2.45, CR),
                  (1.95, 2.72, CO), (0.0, 2.7, A)]
        alta = [(0.24, 2.7, CR), (0.18, 3.45, CR), (0.92, 3.72, CO), (1.0, 3.82, A), (0.0, 3.8, A)]
        pina = [(0.18, 3.8, L), (0.22, 4.25, L), (0.0, 4.75, L)]
    else:
        centro = [(1.5, 0.3, G), (1.5, 1.0, CR), (0.4, 1.3, CR), (0.3, 2.2, CR), (1.95, 2.6, CO), (1.95, 2.72, A), (0.0, 2.72, A)]
        alta = [(0.22, 2.7, CR), (0.95, 3.75, CO), (0.0, 3.82, A)]
        pina = [(0.2, 3.8, L), (0.0, 4.75, L)]
    partes.append(E.torno('Centro', centro, lados=(10, 10, 8)[d]))
    partes.append(E.torno('Alta', alta, lados=(8, 8, 6)[d]))
    partes.append(E.torno('Pina', pina, lados=(6, 6, 4)[d]))
    if d < 2:
        # Volutas en cruz alrededor del pie: perfil de ese curvado, de canto.
        voluta = [(0.3, 1.05), (0.95, 1.05), (1.05, 1.15), (1.0, 1.28), (0.85, 1.3), (0.75, 1.22), (0.55, 1.4), (0.42, 1.9),
                  (0.3, 1.95)] if d == 0 else [(0.3, 1.05), (1.0, 1.05), (0.95, 1.3), (0.4, 1.95)]
        for k in range(4):
            v = C.prisma('Voluta', voluta, 0.28, CO, 'Y', bisel=biselado(d))
            partes.append(C.girar_z(v, PI / 4 + k * PI / 2))
        # Ranas en el borde interior, mirando al centro, con la boca a 5,1 m del eje.
        for k in range(CHORROS):
            a = (k + 0.5) * 2 * PI / CHORROS + PI
            r = C.transformar(rana(d), (0, 0, 0), (0, 0, PI))  # mira a -X, y luego hacia el centro
            partes.append(C.transformar(r, polar(5.38, a, 0.66), (0, 0, a)))
    return C.terminar(C.unir(partes, 'Fuente'), 0.12, 0.7)


# ======================================================================================= Monumento ecuestre
Z0 = 2.92   # alto del pedestal: el caballo pisa aquí
BR, BRL = 'verde_forja', 'verde_forja_luz'     # bronce con pátina


def pedestal(d):
    """Gradas y pedestal de piedra con molduras, placa de latón delante (-Y) y guirnaldas en los costados."""
    b = biselado(d)
    G, GO, CR, CO = 'granito', 'granito_oscuro', 'arena', 'cornisa'
    partes = [C.caja_en('Grada', (4.0, 3.2, 0.18), (0, 0, 0.09), GO, bisel=b),
              C.caja_en('Grada', (3.5, 2.7, 0.18), (0, 0, 0.27), G, bisel=b),
              C.caja_en('Grada', (3.0, 2.2, 0.18), (0, 0, 0.45), G, bisel=b)]
    if d < 2:
        partes += [C.caja_en('Basa', (2.5, 1.7, 0.22), (0, 0, 0.65), GO, bisel=b),
                   C.caja_en('Basa', (2.34, 1.54, 0.1), (0, 0, 0.81), CO, bisel=b),
                   C.caja_en('Dado', (2.2, 1.4, 1.75), (0, 0, 1.735), CR, bisel=b),
                   C.caja_en('Cornisa', (2.4, 1.6, 0.1), (0, 0, 2.66), CO, bisel=b),
                   C.caja_en('Cornisa', (2.55, 1.75, 0.14), (0, 0, 2.78), CO, bisel=b),
                   C.caja_en('Losa', (2.35, 1.55, 0.07), (0, 0, 2.885), G, bisel=b),
                   C.caja_en('Placa', (1.1, 0.1, 0.55), (0, -0.72, 1.85), L, bisel=b)]
        if d == 0:
            partes.append(C.caja_en('Marco', (1.3, 0.06, 0.75), (0, -0.7, 1.85), 'fundicion', bisel=0))
            for y in (-1, 1):  # corona de laurel en los costados
                corona = C.anillo('Corona', 0.38, 0.22, 0.09, BRL, 8, bisel=0.01)
                partes.append(C.transformar(corona, (1.125 * y, 0, 1.85), (0, PI / 2, 0)))
                cinta = C.caja_en('Cinta', (0.05, 0.12, 0.34), (1.12 * y, 0.0, 1.46), BR, bisel=0)
                partes.append(cinta)
            for x in (-1.0, 1.0):  # pilastras en las esquinas del dado
                for y in (-0.6, 0.6):
                    partes.append(C.caja_en('Pilastra', (0.2, 0.2, 1.75), (x, y, 1.735), CO, bisel=b))
    else:
        partes += [C.caja_en('Dado', (2.4, 1.6, 2.35), (0, 0, 1.715), CR, bisel=0),
                   C.caja_en('Cornisa', (2.55, 1.75, 0.2), (0, 0, 2.82), CO, bisel=0)]
    return partes


def pieza(p, q, r1, r2, color, lados):
    return C.tubo('Bronce', p, q, r1, color, lados=lados, radio2=r2)


def caballo(d):
    """Caballo al paso, con la mano izquierda alzada, y su jinete con capa señalando adelante con el bastón.
    Formas engordadas de bronce, facetadas; el frente mira a -Y."""
    z = Z0
    s = (2, 1, 1)[d]       # subdivisión de los volúmenes
    t = (6, 6, 4)[d]       # lados de los tubos
    partes = [C.bola('Barril', (0, 0.1, z + 1.42), (0.44, 0.95, 0.47), BRL, subdiv=s, semilla=1),
              C.bola('Pecho', (0, -0.68, z + 1.5), (0.42, 0.42, 0.5), BRL, subdiv=s, semilla=2),
              C.bola('Grupa', (0, 0.8, z + 1.55), (0.47, 0.5, 0.5), BRL, subdiv=s, semilla=3)]
    # Cuello y cabeza (mirando algo hacia abajo).
    partes.append(pieza((0, -0.78, z + 1.7), (0, -1.18, z + 2.4), 0.3, 0.19, BRL, t))
    partes.append(C.bola('Cabeza', (0, -1.38, z + 2.36), (0.17, 0.33, 0.17), BRL, subdiv=max(1, s - 1), semilla=4))
    partes.append(pieza((0, -1.48, z + 2.33), (0, -1.66, z + 2.1), 0.14, 0.11, BRL, t))
    if d < 2:
        crin = [(-0.73, 1.95), (-1.15, 2.62), (-1.28, 2.58), (-1.0, 2.2), (-0.68, 1.85)]
        partes.append(C.prisma('Crin', [(y, z + h) for y, h in crin], 0.14, BR, 'X', bisel=0))
        for x in (-0.08, 0.08):
            partes.append(C.tubo('Oreja', (x, -1.2, z + 2.5), (x * 1.3, -1.17, z + 2.68), 0.045, BR, lados=4, radio2=0.01))
    # Patas: (cadera, rodilla, casco).
    patas = [((0.22, -0.7, 1.3), (0.24, -0.75, 0.75), (0.24, -0.72, 0.06)),          # mano derecha, apoyada
             ((-0.22, -0.7, 1.3), (-0.24, -1.15, 1.0), (-0.24, -1.05, 0.62)),        # mano izquierda, alzada
             ((0.24, 0.85, 1.35), (0.26, 1.05, 0.78), (0.24, 0.95, 0.06)),           # pie derecho
             ((-0.24, 0.85, 1.35), (-0.26, 0.75, 0.75), (-0.24, 0.55, 0.06))]        # pie izquierdo, adelantado
    for cadera, rodilla, casco in patas:
        a, b, c = (Vector((p[0], p[1], z + p[2])) for p in (cadera, rodilla, casco))
        partes.append(pieza(a, b, 0.2, 0.13, BRL, t))
        partes.append(pieza(b, c, 0.12, 0.1, BRL, t))
        if d < 2:
            partes.append(C.tubo('Casco', c - Vector((0, 0, 0.06)), c + Vector((0, 0, 0.09)), 0.16, BR, lados=t, radio2=0.12))
    # Cola.
    partes.append(pieza((0, 1.22, z + 1.7), (0, 1.5, z + 1.2), 0.11, 0.13, BR, t))
    if d < 2:
        partes.append(pieza((0, 1.5, z + 1.2), (0, 1.45, z + 0.7), 0.13, 0.05, BR, t))
    # Jinete: manta, piernas, torso, cabeza con sombrero, capa y brazos.
    if d < 2:
        partes.append(C.caja_en('Manta', (0.98, 0.8, 0.06), (0, 0.05, z + 1.86), BR, (0.05, 0, 0), bisel=0))
    for x in (-1, 1):
        cad, rod, pie = Vector((0.2 * x, 0.08, z + 2.05)), Vector((0.42 * x, -0.32, z + 1.8)), Vector((0.4 * x, -0.15, z + 1.3))
        partes.append(pieza(cad, rod, 0.13, 0.1, BRL, t))
        partes.append(pieza(rod, pie, 0.09, 0.075, BRL, t))
        if d < 2:
            partes.append(C.caja_en('Bota', (0.13, 0.26, 0.1), (pie.x, pie.y - 0.05, pie.z - 0.02), BR, bisel=0))
    partes.append(pieza((0, 0.08, z + 2.0), (0, 0.0, z + 2.72), 0.24, 0.27, BRL, t))
    partes.append(C.bola('Hombros', (0, 0.0, z + 2.68), (0.32, 0.2, 0.12), BRL, subdiv=max(1, s - 1), semilla=5))
    partes.append(C.bola('CabezaJinete', (0, -0.02, z + 3.02), (0.2, 0.21, 0.23), BRL, subdiv=max(1, s - 1), semilla=6))
    # Sombrero de ala ancha con copa.
    partes.append(C.transformar(E.torno('Sombrero', [(0.0, 3.12, BR), (0.4, 3.12, BR), (0.4, 3.2, BR), (0.2, 3.22, BR),
                                                     (0.18, 3.46, BR), (0.0, 3.48, BR)], lados=t), (0, -0.02, z - 0.0)))
    # Capa al viento por la espalda.
    capa = [(0.05, 2.75), (0.2, 2.7), (0.75, 2.05), (0.95, 1.95), (0.55, 1.95), (0.15, 2.2)]
    partes.append(C.prisma('Capa', [(y, z + h) for y, h in capa], 0.5, BR, 'X', bisel=0))
    # Brazo derecho alzado con el bastón; el izquierdo, a las riendas.
    hom, codo, mano = Vector((0.3, 0.0, z + 2.66)), Vector((0.52, -0.3, z + 2.88)), Vector((0.55, -0.6, z + 3.2))
    partes.append(pieza(hom, codo, 0.09, 0.08, BRL, t))
    partes.append(pieza(codo, mano, 0.08, 0.065, BRL, t))
    partes.append(pieza(mano, Vector((0.6, -1.0, z + 3.62)), 0.06, 0.05, L, t))
    hom, codo, mano = Vector((-0.3, 0.0, z + 2.66)), Vector((-0.38, -0.2, z + 2.3)), Vector((-0.15, -0.5, z + 2.2))
    partes.append(pieza(hom, codo, 0.09, 0.08, BRL, t))
    partes.append(pieza(codo, mano, 0.08, 0.065, BRL, t))
    if d < 2:
        partes.append(pieza(mano, Vector((0, -1.35, z + 2.2)), 0.04, 0.04, BR, 4))  # riendas
    return partes


def monumento(d):
    return C.terminar(C.unir(pedestal(d) + caballo(d), 'Monumento'), 0.12, 0.7)


# ============================================================================================== Piezas
PIEZAS = {
    'Quiosco': lambda: E.lods('Quiosco', quiosco, 'grande'),
    'Marquesina': lambda: (E.lods('Marquesina', marquesina, 'grande') + E.lods('MarquesinaCristal', marquesina_cristal, 'pequeno')
                           + E.lods('MarquesinaLuz', marquesina_luz, 'pequeno')),
    'BocaMetro': lambda: E.lods('BocaMetro', boca_metro, 'grande') + E.lods('BocaMetroLuz', boca_metro_luz, 'pequeno'),
    'Fuente': lambda: E.lods('Fuente', fuente, 'hito'),
    'Monumento': lambda: E.lods('Monumento', monumento, 'hito'),
    'ArbolA': arbol('ArbolA'),
    'ArbolB': arbol('ArbolB'),
    'ArbolC': arbol('ArbolC'),
}

_vista = C.vista


def vista_facetada(objs, nombre):
    """La vista previa, con la copa facetada como la pinta Foliage.shader (ya exportada: se puede tocar)."""
    for o in objs:
        if 'Copa' in o.name:
            me = o.data
            if 'custom_normal' in me.attributes:
                me.attributes.remove(me.attributes['custom_normal'])
            me.shade_flat()
    _vista(objs, nombre)


C.vista = vista_facetada

if __name__ == '__main__':
    C.ejecutar(PIEZAS)
