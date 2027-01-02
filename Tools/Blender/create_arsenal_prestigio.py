"""
Genera los adornos de prestigio de las ocho armas del árbol y los exporta para Unity.

Uso (sin abrir Blender):
    blender --background --factory-startup --python Tools/Blender/create_arsenal_prestigio.py -- <raiz_del_proyecto> [Pistol,Smg,...]

Crea Assets/_Project/Resources/Arsenal/<Arma>/<Arma>Prestige.fbx: solo lo que se le añade al arma cuando se lleva puesta su
habilidad de prestigio (Docs/ArmasDePrestigio.md). El modelo de siempre no se toca: varios llevan las manos posadas a mano.

Cada pieza se llama <pieza del arma de la que cuelga>__<nombre>: PrestigeDress.cs la cuelga de ella, en su sitio, y así
se mueve con la corredera, el cargador, el tambor o los cañones sin tocar ninguna animación. Se modelan en el espacio
del arma (el agarre en el origen, +Y hacia delante, +Z arriba), con las medidas de create_arsenal_toon.py.
La pistola y la metralleta son las de «Flat Guns West»: sus medidas salen de los FBX.

Lo común a las ocho: una figura de hueso metida en el acero, latón solo en los bordes y una brasa violeta (VioletGlow) que corre por
surcos, de la figura a la boca o al filo. Lo demás cuenta lo que hace su habilidad. Para que parezcan del arma y no pegados encima, los
adornos nacen de un asiento del mismo acero que la alarga, lo encajado lleva su rendija oscura (junta, vena) y nada cuelga. Y ninguno
estorba: ni a las manos en sus tomas ni a lo que se mueve al lado.
"""

import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import create_arsenal as arsenal  # noqa: E402
import create_arsenal_toon as toon  # noqa: E402
import create_death_arm as arm  # noqa: E402

GLOW = "VioletGlow"    # Brasa violeta: late despacio (PrestigeDress).
CORE = "VioletCore"    # El centro de lo que más brilla, casi blanco.
DARK = "VioletSteel"   # Acero ahumado, entre negro y morado.

# Una gota, con la punta hacia arriba: la seña de Chaparrón.
GOTA = [(0.0, 0.0125), (0.0036, 0.0050), (0.0060, -0.0010), (0.0052, -0.0060), (0.0, -0.0086), (-0.0052, -0.0060), (-0.0060, -0.0010), (-0.0036, 0.0050)]

PROYECTO = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
MODELOS = {"Pistol": "PistolToonAnim"}  # Los demás, <Arma>Toon.

NUEVOS = {GLOW: (0.30, 0.14, 0.95), CORE: (0.85, 0.75, 1.0), DARK: (0.035, 0.022, 0.075)}


class Pieza(toon.ToonPart):
    """Un adorno: cuelga de una pieza del arma y se mueve con ella. origen: el punto sobre el que gira, si gira."""

    hechas = []

    def __init__(self, cuelga, nombre, origen=(0, 0, 0)):
        super().__init__(f"{cuelga}__{nombre}", origen)
        Pieza.hechas.append(self)

    def _merge(self, bm, material, matrix=None, *resto, **opciones):
        super()._merge(bm, material, matrix, *resto, **opciones)
        return self.derechas(-1, matrix)

    def derechas(self, desde, matriz):
        """
        El juego solo pinta las caras por fuera, y una matriz en espejo (la de «costado» en el lado izquierdo) las deja mirando
        hacia dentro: aquí se les da la vuelta.
        """
        if matriz is not None and matriz.determinant() < 0:
            for mesh in self.meshes[desde:]:
                bm = bmesh.new()
                bm.from_mesh(mesh)
                bmesh.ops.reverse_faces(bm, faces=bm.faces)
                bm.to_mesh(mesh)
                bm.free()
        return self

    def mover(self, desde, matriz):
        """Coloca lo añadido desde la forma número «desde»."""
        for mesh in self.meshes[desde:]:
            mesh.transform(matriz)
        return self.derechas(desde, matriz)

    def aro(self, centro, eje, radio, grueso, material, lados=12, alto=None):
        """Anillo de sección cuadrada: radio de fuera, grueso hacia dentro y alto a lo largo del eje."""
        alto = grueso if alto is None else alto
        bm = bmesh.new()
        filas = []
        for r, z in ((radio, -alto / 2), (radio, alto / 2), (radio - grueso, alto / 2), (radio - grueso, -alto / 2)):
            filas.append([bm.verts.new((r * math.cos(2 * math.pi * s / lados), r * math.sin(2 * math.pi * s / lados), z)) for s in range(lados)])
        for a, b in zip(filas, filas[1:] + filas[:1]):
            for s in range(lados):
                bm.faces.new((a[s], a[(s + 1) % lados], b[(s + 1) % lados], b[s]))
        return self._merge(bm, material, Matrix.Translation(centro) @ hacia(eje))

    def lamina(self, puntos, grueso, material, matriz=None, canto=0.0):
        """Silueta (a, b) en el plano XY de «matriz», con el grueso hacia su +Z."""
        desde = len(self.meshes)
        self.profile(puntos, grueso, material, canto, grueso / 2)
        tumbada = Matrix(((0, 1, 0, 0), (0, 0, 1, 0), (1, 0, 0, 0), (0, 0, 0, 1)))
        return self.mover(desde, (matriz or Matrix.Identity(4)) @ tumbada)

    def tira(self, puntos, anchos, grueso, material, matriz=None):
        """Trazo por una línea de puntos (a, b) del plano XY de «matriz», con su ancho en cada uno."""
        centro = [Vector((*p, 0)) for p in puntos]
        izquierda, derecha = [], []
        for i, (p, ancho) in enumerate(zip(centro, anchos)):
            paso = (centro[min(i + 1, len(centro) - 1)] - centro[max(i - 1, 0)]).normalized()
            lado = Vector((-paso.y, paso.x, 0)) * (ancho / 2)
            izquierda.append(p + lado)
            derecha.append(p - lado)
        bm = bmesh.new()
        filas = [[bm.verts.new((q.x, q.y, z)) for q in (a, b) for z in (0, grueso)] for a, b in zip(izquierda, derecha)]
        for a, b in zip(filas, filas[1:]):
            for s, t in ((0, 1), (1, 3), (3, 2), (2, 0)):
                bm.faces.new((a[s], a[t], b[t], b[s]))
        for fila in (filas[0], filas[-1]):
            bm.faces.new((fila[0], fila[1], fila[3], fila[2]))
        return self._merge(bm, material, matriz)

    def esquirla(self, base, punta, radio, material, lados=6, cuerpo=0.62):
        """Cristal: un prisma que se afila en los dos extremos, más por la punta."""
        base, punta = Vector(base), Vector(punta)
        largo = (punta - base).length
        return self.lathe(base, punta - base, [(0, radio * 0.45), (largo * 0.14, radio), (largo * cuerpo, radio * 0.86), (largo, 0.0002)], material, lados)

    def cuerno(self, puntos, material="Bone", lados=5):
        """Cuerno por una lista de (punto, radio), suavizada."""
        return self.sweep(arsenal.curve(puntos, 2), material, lados)

    def marco(self, puntos, ancho, grueso, material, matriz=None):
        """Cerco en relieve: la silueta por fuera y otra igual, «ancho» más adentro, de hueco. Lo de dentro queda hundido y se ve de lado."""
        dentro = encoge(puntos, ancho)
        bm = bmesh.new()
        filas = [[bm.verts.new((a, b, z)) for a, b in borde] for borde, z in ((puntos, 0), (puntos, grueso), (dentro, grueso), (dentro, 0))]
        n = len(puntos)
        for a, b in zip(filas, filas[1:] + filas[:1]):
            for s in range(n):
                bm.faces.new((a[s], a[(s + 1) % n], b[(s + 1) % n], b[s]))
        return self._merge(bm, material, matriz)

    def canto(self, puntos, mete, sale, medio, material, matriz=None, romo=0.0):
        """Filo a lo largo de una línea (a, b): entra «mete» con «medio» a cada cara y se afila «sale» hacia la izquierda de la marcha."""
        p = [Vector((*q, 0)) for q in puntos]
        bm = bmesh.new()
        filas = []
        for i, q in enumerate(p):
            paso = (p[min(i + 1, len(p) - 1)] - p[max(i - 1, 0)]).normalized()
            fuera = Vector((-paso.y, paso.x, 0))
            sube = Vector((0, 0, medio))
            crece = max(romo, min(1.0, 2.6 * min(i, len(p) - 1 - i) / len(p) + 0.12))  # Nace y muere en punta.
            filas.append([bm.verts.new(v) for v in (q - fuera * mete + sube, q + fuera * ((sale + mete) * crece - mete), q - fuera * mete - sube)])
        for a, b in zip(filas, filas[1:]):
            for s in range(3):
                bm.faces.new((a[s], a[(s + 1) % 3], b[(s + 1) % 3], b[s]))
        bm.faces.new(filas[0])
        bm.faces.new(filas[-1])
        bmesh.ops.triangulate(bm, faces=bm.faces)
        return self._merge(bm, material, matriz)

    def junta(self, puntos, matriz, ancho=0.0009, alto=0.0005):
        """La rendija oscura alrededor de lo que va encajado en el arma: sin ella parece pegado encima."""
        return self.lamina(encoge(puntos, -ancho), alto, "Hole", matriz)

    def vena(self, puntos, anchos, matriz, material=GLOW, labio=0.0008, alto=0.0010):
        """Surco encendido: el canal, oscuro y algo más ancho, y la brasa dentro. Casi a ras: las manos pueden pasar por encima."""
        self.tira(puntos, [ancho + 2 * labio for ancho in anchos], alto * 0.5, "Hole", matriz)
        return self.tira(puntos, anchos, alto, material, matriz)

    def funda(self, seccion, desde, hasta, material="Steel", crece=0.0, canto=0.0):
        """Tramo macizo que sigue la sección del arma (x, z) de «desde» a «hasta» en Y, «crece» más gordo: lo que nace de ahí parece del arma."""
        plano = Matrix(((1, 0, 0, 0), (0, 0, 1, desde), (0, 1, 0, 0), (0, 0, 0, 1)))
        return self.lamina(encoge(seccion, -crece) if crece else seccion, hasta - desde, material, plano, canto)

    def forja(self, filas, material="Steel"):
        """Cuerpo macizo entre secciones, todas con los mismos puntos: sirve para alargar el arma con su propio acero."""
        bm = bmesh.new()
        filas = [[bm.verts.new(p) for p in fila] for fila in filas]
        n = len(filas[0])
        for a, b in zip(filas, filas[1:]):
            for s in range(n):
                bm.faces.new((a[s], a[(s + 1) % n], b[(s + 1) % n], b[s]))
        bm.faces.new(filas[0])
        bm.faces.new(filas[-1])
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        return self._merge(bm, material)

    def pincho(self, base, punta, radio, material="Brass", lados=5):
        base, punta = Vector(base), Vector(punta)
        return self.lathe(base, punta - base, [(0, radio), ((punta - base).length, 0.0002)], material, lados)

    def vertebra(self, sitio, eje, fuera, tamano, espina=1.0, alas=True, material="Bone"):
        """Vértebra: el cuerpo a lo largo de «eje», la espina hacia «fuera» y un ala a cada lado."""
        eje, c, s = Vector(eje).normalized(), Vector(sitio), tamano
        fuera = (Vector(fuera) - eje * Vector(fuera).dot(eje)).normalized()
        lado = eje.cross(fuera)
        self.lathe(c - eje * s * 0.42, eje, [(0, s * 0.40), (s * 0.12, s * 0.54), (s * 0.42, s * 0.40), (s * 0.72, s * 0.54), (s * 0.84, s * 0.40)], material, 6)
        if espina:
            self.sweep([(c + fuera * s * 0.30, s * 0.26), (c + fuera * s * (0.50 + 0.35 * espina) - eje * s * 0.10, s * 0.19), (c + fuera * s * (0.62 + 0.95 * espina) - eje * s * 0.42 * espina, s * 0.02)], material, 4)
        for way in (-1, 1) if alas else ():
            self.sweep([(c + lado * way * s * 0.30, s * 0.20), (c + lado * way * s * 0.86 + fuera * s * 0.18, s * 0.14), (c + lado * way * s * 1.22 + fuera * s * 0.02 - eje * s * 0.22, s * 0.02)], material, 4)
        return self

    def pluma(self, raiz, punta, ancho, cara, material="Brass", grueso=0.0022, brasa=GLOW):
        """Pluma de metal de «raiz» a «punta», plana y mirando a «cara», con el raquis encendido."""
        raiz, punta, cara = Vector(raiz), Vector(punta), Vector(cara)
        largo, eje = (punta - raiz).length, (punta - raiz).normalized()
        cara = (cara - eje * cara.dot(eje)).normalized()
        plano = Matrix.Translation(raiz - cara * grueso / 2) @ Matrix((eje.cross(cara), eje, cara)).transposed().to_4x4()
        medio = ancho / 2
        silueta = [(-medio * 0.45, 0), (medio * 0.45, 0), (medio * 0.95, largo * 0.30), (medio, largo * 0.66), (medio * 0.62, largo * 0.90), (0, largo), (-medio * 0.70, largo * 0.80), (-medio * 0.98, largo * 0.50), (-medio * 0.85, largo * 0.22)]
        self.lamina(silueta, grueso, material, plano)
        if brasa:
            self.tira([(0, largo * 0.10), (0, largo * 0.50), (0, largo * 0.86)], [medio * 0.34, medio * 0.26, medio * 0.06], grueso + 0.0014, brasa, plano @ Matrix.Translation((0, 0, -0.0007)))
        return self

    def calavera(self, matriz, tamano, abre=0.0, ojos=GLOW, garganta=None, brillo=1.0, detalle=2, hueso="Bone"):
        """
        La calavera de create_arsenal_toon.py, mirando a +Y de «matriz», con la boca más o menos abierta (abre 0..1)
        y, si se le da, algo que brilla en la garganta. brillo: lo grandes que son las brasas de los ojos. detalle 1: para las pequeñas.
        """
        desde = len(self.meshes)
        baja = 0.42 * abre
        bm = bmesh.new()
        bmesh.ops.create_icosphere(bm, subdivisions=detalle, radius=1.0)
        for v in bm.verts:
            v.co = Vector((v.co.x * 0.74, min(v.co.y * 0.84 - 0.02, 0.70), v.co.z * 0.68 + 0.12))
        self._merge(bm, hueso)
        self.box((0, 0.36, -0.34), (0.74, 0.62, 0.34), hueso, 0.09)
        self.box((0, 0.33, -0.50 - baja / 2), (0.54, 0.56, 0.16 + baja), "Hole", 0.0)
        self.box((0, 0.35 - 0.10 * abre, -0.68 - baja), (0.62, 0.60, 0.20), hueso, 0.07)
        for lado in (-1, 1):  # Con la boca abierta, la mandíbula sigue unida por las ramas.
            if abre:
                self.box((lado * 0.29, 0.10, -0.50 - baja / 2), (0.10, 0.20, 0.30 + baja), hueso, 0.03)
        for i in range(4):
            self.box(((i - 1.5) * 0.145, 0.625, -0.50), (0.115, 0.10, 0.17), hueso, 0.0)
            if abre:
                self.box(((i - 1.5) * 0.135, 0.585 - 0.10 * abre, -0.56 - baja), (0.105, 0.09, 0.12), hueso, 0.0)
        if garganta:
            self.lathe((0, 0.40, -0.52 - baja / 2), (0, 1, 0), [(0, 0.20), (0.216, 0.20)], garganta, 6)
        for lado in (-1, 1):
            self.lathe((lado * 0.26, 0.56, 0.02), (lado * 0.38, 1, 0.02), [(0, 0.235), (0.145, 0.215), (0.146, 0.17)], "Hole", 7)
            self.gem((lado * 0.310, 0.695, 0.01), (0.085 * brillo, 0.06, 0.085 * brillo), ojos)
        self.lathe((0, 0.60, -0.23), (0, 1, 0), [(0, 0.10), (0.11, 0.085)], "Hole", 3)
        return self.mover(desde, matriz @ Matrix.Scale(tamano, 4))


def hacia(eje, giro=0.0):
    """Lleva +Z a mirar hacia «eje» (y gira «giro» grados sobre él)."""
    return Vector(eje).normalized().to_track_quat('Z', 'Y').to_matrix().to_4x4() @ Matrix.Rotation(math.radians(giro), 4, 'Z')


def en(punto, *giros):
    """Matriz que coloca en «punto» tras girar: giros = ('X', grados), ... de fuera adentro."""
    matriz = Matrix.Translation(punto)
    for eje, grados in giros:
        matriz = matriz @ Matrix.Rotation(math.radians(grados), 4, eje)
    return matriz


def costado(x, y, z, lado=-1):
    """Plano pegado al costado del arma: su X es +Y del arma, su Y es arriba y su +Z sale hacia fuera."""
    # lado -1: el izquierdo. En el derecho el dibujo sale en espejo, para que apunte igual hacia delante.
    return Matrix(((0, 0, lado, x), (1, 0, 0, y), (0, 1, 0, z), (0, 0, 0, 1)))


def ronda(cuantos, desde=0.0):
    return [2 * math.pi * k / cuantos + math.radians(desde) for k in range(cuantos)]


def encoge(puntos, cuanto):
    """La misma silueta con los lados corridos «cuanto» hacia dentro (hacia fuera, si es negativo)."""
    p = [Vector((a, b, 0)) for a, b in puntos]
    n = len(p)
    giro = 1 if sum(p[i - 1].x * p[i].y - p[i].x * p[i - 1].y for i in range(n)) > 0 else -1
    nuevos = []
    for i in range(n):
        u, v = (p[i] - p[i - 1]).normalized(), (p[(i + 1) % n] - p[i]).normalized()
        a, b = Vector((-u.y, u.x, 0)) * giro, Vector((-v.y, v.x, 0)) * giro
        q = p[i] + (a + b) * (cuanto / max(1 + a.dot(b), 0.35))
        nuevos.append((q.x, q.y))
    return nuevos


def redonda(radio, lados=12, desde=0.0, achata=1.0):
    return [(radio * math.cos(a), radio * achata * math.sin(a)) for a in ronda(lados, desde)]


def ojiva(ancho, alto):
    """Silueta de ventana gótica, con el alféizar en b = 0."""
    recto = alto - ancho * 0.86
    arco = [(ancho / 2, recto), (ancho * 0.40, recto + ancho * 0.42), (0, alto)]
    return [(-ancho / 2, 0), (ancho / 2, 0)] + arco + [(-a, b) for a, b in reversed(arco[:-1])]


def hoja_sombra(ancho, largo, curva, pua=True):
    """Silueta de una hoja de sombra: a lo largo de +b, con la punta echada hacia +a y una púa en ese lado."""
    def medio(t, w):
        return curva * largo * t * t, ancho / 2 * w
    perfil = ((0.00, 0.50), (0.12, 0.84), (0.34, 1.00), (0.58, 0.88), (0.80, 0.54))
    izquierda = [(medio(t, w)[0] - medio(t, w)[1], largo * t) for t, w in perfil]
    derecha = [(medio(t, w)[0] + medio(t, w)[1], largo * t) for t, w in perfil]
    if pua:
        derecha[2:2] = [(medio(0.13, 2.05)[0] + medio(0.13, 2.05)[1], largo * 0.13), (medio(0.25, 0.96)[0] + medio(0.25, 0.96)[1], largo * 0.25)]
    return izquierda + [(curva * largo, largo)] + derecha[::-1]


def escala(puntos, a, b, sube=0.0):
    return [(p * a, q * b + sube) for p, q in puntos]


def costado_x(punto, lado):
    """Como «costado», para lo que se ve desde los lados de la guadaña: su X es +X, su Y es arriba y su +Z sale hacia «lado» en Y."""
    return Matrix(((1, 0, 0, punto[0]), (0, 0, lado, punto[1]), (0, 1, 0, punto[2]), (0, 0, 0, 1)))


# --------------------------------------------------------------------------- lanzagranadas: la séptima trompeta

def lanzagranadas():
    """
    La séptima trompeta: la calavera alada, sentada en la tapa del cajón, sopla; su aliento corre por un surco hasta los tres pistones, que
    van sobre el cañón y se hunden al disparar, y sale por la campana, de acero con el labio de latón y sus siete piedras. En el costado, el
    agujero negro que abre cada granada: un ojo de buey recto, entre los cuatro tornillos de la chapa, del que salen la bola y su anillo. En
    el marco, los siete sellos, que se van encendiendo.
    """
    eje = toon.BORE_Z
    campana = Pieza("Launcher", "Campana")
    # Larga y abierta poco a poco: el jugador la ve por detrás, y corta parecía un plato.
    perfil = [(0.000, 0.0318), (0.006, 0.0372), (0.014, 0.0372), (0.019, 0.0338), (0.040, 0.0352), (0.058, 0.0388), (0.074, 0.0448), (0.087, 0.0528), (0.097, 0.0622), (0.103, 0.0700),
              (0.1065, 0.0735), (0.1085, 0.0730), (0.101, 0.0600), (0.085, 0.0460), (0.068, 0.0365), (0.052, 0.0335)]
    campana.lathe((0, 0.484, eje), (0, 1, 0), perfil, "Steel", 14)
    campana.lathe((0, 0.484, eje), (0, 1, 0), [(0.1015, 0.0690), (0.1030, 0.0716), (0.1065, 0.0752), (0.1100, 0.0752), (0.1112, 0.0728), (0.1085, 0.0700)], "Brass", 14)
    campana.lathe((0, 0.484, eje), (0, 1, 0), [(0.0055, 0.0374), (0.0070, 0.0384), (0.0130, 0.0384), (0.0145, 0.0374)], "Brass", 14)
    campana.aro((0, 0.484 + 0.0260, eje), (0, 1, 0), 0.0352, 0.0030, GLOW, 14, 0.0040)
    campana.lathe((0, 0.5355, eje), (0, 1, 0), [(0, 0.0325), (0.0015, 0.0325)], GLOW, 14)
    campana.lathe((0, 0.5370, eje), (0, 1, 0), [(0, 0.0262), (0.0012, 0.0262)], "Hole", 12)
    for k, a in enumerate(ronda(7, 90)):
        mayor = k == 0
        radial = Vector((math.cos(a), 0, math.sin(a)))
        punto = Vector((0, 0.484 + 0.0915, eje)) + radial * 0.0556
        fuera = Vector((math.cos(a), -0.94, math.sin(a))).normalized()
        gema = 0.0112 if mayor else 0.0082
        campana.lathe(punto - fuera * 0.0020, fuera, [(0, gema * 1.42), (0.0034, gema * 1.42), (0.0044, gema * 1.28)], "SteelWorn", 7)
        campana.lathe(punto - fuera * 0.0020, fuera, [(0, gema * 1.22), (0.0050, gema * 1.22), (0.0054, gema * 1.10)], "Brass", 7)
        desde = len(campana.meshes)
        campana.gem((0, 0, 0.0022), (gema, gema, 0.0058), CORE if mayor else GLOW)
        campana.mover(desde, Matrix.Translation(punto) @ hacia(fuera, math.degrees(a)))
        # Entre piedra y piedra, un nervio del mismo acero, con su hilo de luz al pie.
        b = a + math.pi / 7
        radial = Vector((math.cos(b), 0, math.sin(b)))
        def nervio(y, r):
            return Vector((0, 0.484 + y, eje)) + radial * r
        campana.sweep([(nervio(0.0180, 0.0335), 0.0036), (nervio(0.0560, 0.0392), 0.0040), (nervio(0.0850, 0.0530), 0.0042), (nervio(0.1000, 0.0682), 0.0030)], "SteelWorn", 5)
    # El punto de mira sube dentro de una aleta que nace de la campana.
    campana.forja([[Vector((x, y, z)) for y, z in ((0.4900, 0.1600), (0.5340, 0.1620), (0.5250, 0.1780), (0.5190, 0.1800), (0.5060, 0.1790))] for x in (-0.0040, 0.0040)])

    # Los pistones: un bloque de acero a caballo del cañón, con tres troneras encendidas a cada lado, y los tubos que le traen y le llevan el aire.
    tubo = Pieza("Launcher", "Tubo")
    def bloque(y, medio, techo):
        return [Vector((x, y, z)) for x, z in ((-medio, 0.1420), (-medio, techo - 0.0050), (-medio + 0.0040, techo), (medio - 0.0040, techo), (medio, techo - 0.0050), (medio, 0.1420))]
    tubo.forja([bloque(0.3160, 0.0130, 0.1680), bloque(0.3220, 0.0160, 0.1735), bloque(0.4280, 0.0160, 0.1735), bloque(0.4340, 0.0130, 0.1680)])
    tubo.forja([bloque(y, 0.0163 + s, 0.1738 + s) for y, s in ((0.3235, 0), (0.3240, 0.0006), (0.3262, 0.0006), (0.3267, 0))], "Brass")
    tubo.forja([bloque(y, 0.0163 + s, 0.1738 + s) for y, s in ((0.4233, 0), (0.4238, 0.0006), (0.4260, 0.0006), (0.4265, 0))], "Brass")
    valvulas = (0.3420, 0.3750, 0.4080)
    for y in valvulas:
        tubo.lathe((0, y, 0.1715), (0, 0, 1), [(0, 0.0128), (0.0026, 0.0128), (0.0036, 0.0112), (0.0100, 0.0112), (0.0112, 0.0100), (0.0112, 0.0056), (0.0060, 0.0056)], "SteelWorn", 10)
        tubo.lathe((0, y, 0.1785), (0, 0, 1), [(0, 0.0113), (0.0006, 0.0119), (0.0024, 0.0119), (0.0030, 0.0113)], "Brass", 10)
        for lado in (-1, 1):
            cara = costado(lado * 0.0160, y, 0.1528, lado)
            hueco = ojiva(0.0150, 0.0142)
            tubo.junta(hueco, cara, 0.0010, 0.0005)
            tubo.lamina(hueco, 0.0010, GLOW, cara)
            tubo.lamina([(-0.0007, 0), (0.0007, 0), (0.0007, 0.0120), (-0.0007, 0.0120)], 0.0015, "Steel", cara)
    for lado in (-1, 1):
        for a, b in ((0.2440, 0.3190), (0.4310, 0.4900)):
            tubo.sweep([((lado * 0.0066, a, 0.1630 if a < 0.3 else 0.1672), 0.0042), ((lado * 0.0066, a + 0.0100, 0.1672), 0.0042), ((lado * 0.0066, b, 0.1672), 0.0042)], "Brass", 7)
            for y in (a + 0.0200, b - 0.0140):
                tubo.lathe((lado * 0.0066, y, 0.1672), (0, 1, 0), [(0, 0.0044), (0.0008, 0.0053), (0.0044, 0.0053), (0.0052, 0.0044)], "Steel", 7)
    for i, y in enumerate(valvulas):
        piston = Pieza("Launcher", f"Piston{i + 1}", (0, y, 0.1800))
        piston.lathe((0, y, 0.1740), (0, 0, 1), [(0, 0.0042), (0.0190, 0.0042)], "SteelWorn", 7)
        piston.lathe((0, y, 0.1922), (0, 0, 1), [(0, 0.0070), (0.0014, 0.0096), (0.0042, 0.0096), (0.0050, 0.0088)], "Brass", 10)
        piston.lathe((0, y, 0.1966), (0, 0, 1), [(0, 0.0080), (0.0014, 0.0076)], GLOW, 10)

    # El agujero negro: un ojo de buey recto, encajado en la tapa del costado entre sus cuatro tornillos. De dentro sale la bola, con su
    # anillo alrededor como el de Saturno: media vuelta por fuera y la otra media por dentro del cajón.
    oy, oz, chapa = -0.0125, 0.1010, -0.0280
    boca, sale = Vector((chapa, oy, oz)), Vector((-1, 0, 0))
    ojo = costado(chapa, oy, oz)
    marco = Pieza("Launcher", "Marco", tuple(boca))
    marco.lathe(boca, sale, [(-0.0010, 0.0368), (0.0024, 0.0368), (0.0043, 0.0350), (0.0048, 0.0322), (0.0048, 0.0296), (-0.0010, 0.0294)], "Steel", 24)
    marco.lathe(boca, sale, [(-0.0010, 0.0304), (0.0052, 0.0304), (0.0058, 0.0298), (0.0058, 0.0289), (-0.0010, 0.0284)], "Brass", 24)
    marco.aro(boca + sale * 0.0014, sale, 0.0290, 0.0008, "Hole", 24, 0.0030)
    for k, a in enumerate(ronda(7, 180 - 360 / 14)):  # Por detrás, entre el primero y el segundo, entra el anillo.
        sitio = boca + sale * 0.0047 + Vector((0, 0.0334 * math.cos(a), 0.0334 * math.sin(a)))
        marco.lathe(sitio - sale * 0.0010, sale, [(0, 0.0030), (0.0014, 0.0030)], "Hole", 8)
        sello = Pieza("Launcher", f"Sello{k + 1}", tuple(sitio))
        desde = len(sello.meshes)
        sello.gem((0, 0, 0), (0.0022, 0.0022, 0.0018), CORE if k == 0 else GLOW)
        sello.mover(desde, Matrix.Translation(sitio) @ hacia(sale))
    remolino = Pieza("Launcher", "Remolino", tuple(boca))
    plano = ojo @ Matrix.Translation((0, 0, 0.0008))
    for a in ronda(4):
        camino = []
        for k in range(15):
            s = k / 14
            r, b = 0.0150 + 0.0128 * s ** 1.15, a + s * math.radians(165)
            camino.append((r * math.cos(b), r * math.sin(b)))
        remolino.tira(camino, [0.0042 * (1 - k / 14) ** 0.9 + 0.0005 for k in range(15)], 0.0007, GLOW, plano)
    remolino.aro(boca + sale * 0.0013, sale, 0.0160, 0.0022, CORE, 20, 0.0014)
    bola = Pieza("Launcher", "Bola", tuple(boca + sale * 0.0008))
    bola.lathe(boca + sale * 0.0004, sale, [(0, 0.0126), (0.0034, 0.0122), (0.0066, 0.0109), (0.0094, 0.0086), (0.0114, 0.0058), (0.0124, 0.0030), (0.0127, 0.0)], "Hole", 16)
    eje_ = Vector((-0.06, -0.16, 1)).normalized()  # Caído hacia fuera y hacia el jugador, que lo ve por arriba.
    disco = Pieza("Launcher", "Disco", tuple(boca + sale * 0.0008))
    base = Matrix.Translation(boca + sale * 0.0008) @ hacia(eje_)
    def arco(desde_, hasta, r, ancho, grueso, material, punta=0.0):
        pasos = max(4, round((hasta - desde_) / 9))
        angulos = [math.radians(desde_ + (hasta - desde_) * i / pasos) for i in range(pasos + 1)]
        anchos = [ancho * (punta + (1 - punta) * math.sin(math.pi * i / pasos) ** 0.6) + 0.0002 for i in range(pasos + 1)]
        disco.tira([(r * math.cos(b), r * math.sin(b)) for b in angulos], anchos, grueso, material, base @ Matrix.Translation((0, 0, -grueso / 2)))
    disco.aro((0, 0, 0), (0, 0, 1), 0.0232, 0.0046, GLOW, 40, 0.0011)
    disco.mover(len(disco.meshes) - 1, base)
    disco.aro((0, 0, 0), (0, 0, 1), 0.0180, 0.0010, CORE, 40, 0.0013)
    disco.mover(len(disco.meshes) - 1, base)
    for a in (0, 120, 240):
        arco(a + 8, a + 104, 0.0252, 0.0026, 0.0009, GLOW)
        arco(a + 40, a + 88, 0.0212, 0.0012, 0.0016, CORE)

    # La calavera alada asoma de una capucha de acero que nace del puente de arriba; las alas, de chapa, salen de una bisagra en el canto.
    angel = Pieza("Launcher", "Angel")
    def silla(z_, medio, atras, delante):
        c = medio * 0.34
        return [Vector((x, y_, z_)) for x, y_ in ((-medio, atras + c), (-medio, delante - c), (-medio + c, delante), (medio - c, delante), (medio, delante - c), (medio, atras + c), (medio - c, atras), (-medio + c, atras))]
    angel.forja([silla(0.1540, 0.0212, -0.0790, 0.0040), silla(0.1630, 0.0208, -0.0770, 0.0020), silla(0.1664, 0.0180, -0.0700, -0.0040)])
    angel.forja([silla(0.1606, 0.0214, -0.0782, 0.0032), silla(0.1612, 0.0219, -0.0787, 0.0037), silla(0.1624, 0.0219, -0.0786, 0.0036), silla(0.1630, 0.0213, -0.0779, 0.0029)], "Brass")
    def arco_(y_, medio, techo, suelo=0.1600, crece=0.0):
        puntos = [(-medio - crece, suelo), (-medio - crece, suelo + (techo - suelo) * 0.48)]
        for k in range(1, 6):
            a = math.pi - math.pi * k / 6
            puntos.append(((medio + crece) * math.cos(a), suelo + (techo - suelo) * 0.48 + ((techo - suelo) * 0.52 + crece) * math.sin(a) ** 0.8))
        return [Vector((x, y_, z_)) for x, z_ in puntos + [(medio + crece, suelo + (techo - suelo) * 0.48), (medio + crece, suelo)]]
    capucha_ = ((0.0560, 0.0070, 0.1632), (0.0300, 0.0110, 0.1700), (0.0060, 0.0150, 0.1840), (-0.0140, 0.0186, 0.1975), (-0.0290, 0.0204, 0.2050))
    angel.forja([arco_(*fila) for fila in capucha_])
    angel.forja([arco_(y_, 0.0205, 0.2051, crece=c) for y_, c in ((-0.0262, 0.0), (-0.0268, 0.0011), (-0.0292, 0.0011), (-0.0298, 0.0))], "Brass")
    angel.forja([arco_(-0.0290, 0.0192, 0.2036), arco_(-0.0302, 0.0188, 0.2032)], "Hole")
    for (y0, w0, z0), (y1, w1, z1) in zip(capucha_, capucha_[1:]):  # El aliento baja por el lomo de la capucha.
        for lado in (-1, 1):  # Y dos costillas a cada lado.
            if y0 < 0.05:
                m = 0.45
                a_, b_ = arco_(y0 + (y1 - y0) * m, w0 + (w1 - w0) * m, z0 + (z1 - z0) * m), None
                puntos = a_[1:4] if lado < 0 else a_[-2:-5:-1]
                angel.sweep([(p + Vector((lado * 0.0004, 0, 0.0002)), r) for p, r in zip(puntos, (0.0006, 0.0016, 0.0009))], "SteelWorn", 5)
    def cinta(medio, sube):
        return [[Vector((x, y_, z_ + h)) for x, h in ((-medio, sube), (medio, sube), (medio, -0.0020), (-medio, -0.0020))] for y_, z_ in [(0.0640, 0.1620)] + [(y_, z_) for y_, _, z_ in capucha_]]
    angel.forja(cinta(0.0032, 0.0006), "Hole")
    angel.forja(cinta(0.0022, 0.0011), GLOW)
    sitio = en((0, -0.0420, 0.1845), ('Z', 174), ('X', 10))
    angel.calavera(sitio, 0.0230, 0.30, GLOW, GLOW, 1.4)
    desde = len(angel.meshes)
    angel.gem((0, 0.0147, 0.0118), (0.0026, 0.0021, 0.0038), CORE)
    angel.mover(desde, sitio)
    borde = arco_(-0.0270, 0.0205, 0.2051)
    for k, largo in ((2, 0.0125), (3, 0.0165), (4, 0.0200), (5, 0.0165), (6, 0.0125)):  # La corona sale del borde de la capucha.
        fuera = Vector((borde[k].x, 0, borde[k].z - 0.1830)).normalized()
        angel.esquirla(borde[k] - fuera * 0.0012, borde[k] + (fuera + Vector((0, 0.42, 0))).normalized() * largo, 0.0034, GLOW, 5, 0.36)
    for lado in (-1, 1):
        def q(x, y_, z_):
            return Vector((lado * x, y_, z_))
        atras, delante = q(0.0236, -0.0620, 0.1602), q(0.0236, -0.0120, 0.1602)
        angel.lathe(atras, delante - atras, [(0, 0.0024), (0.0010, 0.0036), (0.0490, 0.0036), (0.0500, 0.0024)], "Steel", 7)
        for t in (0.12, 0.50, 0.88):
            angel.lathe(atras.lerp(delante, t - 0.045), delante - atras, [(0, 0.0040), (0.0045, 0.0040)], "Brass", 7)
        ala = Pieza("Launcher", "AlaIzquierda" if lado < 0 else "AlaDerecha", tuple(atras.lerp(delante, 0.5)))
        brazo = [q(0.0240, -0.0370, 0.1606), q(0.0300, -0.0385, 0.1745), q(0.0395, -0.0392, 0.1850), q(0.0520, -0.0392, 0.1925)]
        def en_brazo(t):
            k = min(int(t * 3), 2)
            return brazo[k].lerp(brazo[k + 1], t * 3 - k)
        cara_ = (0, -1, 0.10)
        for n, (t, grados, largo, ancho) in enumerate(((1.00, 33, 0.0420, 0.0120), (0.84, 21, 0.0490, 0.0128), (0.67, 9, 0.0500, 0.0128), (0.50, -4, 0.0455, 0.0124), (0.33, -17, 0.0370, 0.0116), (0.17, -31, 0.0250, 0.0100))):
            a = math.radians(grados)
            nace = en_brazo(t) + Vector((0, 0.0060 - 0.0024 * n, 0))
            ala.pluma(nace, nace + q(math.cos(a), 0.06, math.sin(a)) * largo, ancho, cara_, "SteelWorn", 0.0018)
        for n, (t, grados, largo) in enumerate(((0.94, 27, 0.0215), (0.74, 14, 0.0220), (0.54, 0, 0.0210), (0.34, -17, 0.0180))):  # Las cobertoras, más oscuras.
            a = math.radians(grados)
            nace = en_brazo(t) + Vector((0, -0.0066 - 0.0022 * n, 0))
            ala.pluma(nace, nace + q(math.cos(a), 0.04, math.sin(a)) * largo, 0.0104, cara_, "Steel", 0.0020, None)
        ala.sweep([(brazo[0] + Vector((0, -0.0040, 0)), 0.0042), (brazo[1] + Vector((0, -0.0060, 0)), 0.0038), (brazo[2] + Vector((0, -0.0060, 0)), 0.0034), (brazo[3] + Vector((0, -0.0040, 0)), 0.0026), (brazo[3] + q(0.0090, -0.0010, 0.0036), 0.0004)], "Brass", 6)

    # Filetes de latón embutidos en los costados y en la tapa de atrás.
    herraje = Pieza("Launcher", "Herrajes")
    herraje.marco([(-0.0505, 0.0655), (-0.0460, 0.0610), (0.0720, 0.0610), (0.0765, 0.0655), (0.0765, 0.1365), (0.0720, 0.1410), (-0.0460, 0.1410), (-0.0505, 0.1365)], 0.0011, 0.0007, "Brass", costado(0.0280, 0, 0, 1))
    # En el izquierdo rodean el ojo de buey por detrás y por delante se cierran, dejando fuera los tornillos.
    izquierda = costado(chapa, 0, 0)
    vuelta = [(oy + 0.0400 * math.cos(math.radians(g)), oz + 0.0400 * math.sin(math.radians(g))) for g in range(90, 271, 15)]
    herraje.marco(vuelta + [(0.0475, oz - 0.0400), (0.0740, oz - 0.0160), (0.0740, oz + 0.0160), (0.0475, oz + 0.0400)], 0.0011, 0.0007, "Brass", izquierda)
    herraje.lathe(boca - sale * 0.0004, sale, [(0, 0.0292), (0.0012, 0.0292)], "Hole", 24)  # El fondo: no hay fondo.
    # El cuello del ojo de buey: nace a ras junto al tambor, sube hasta tapar el cerrojo de siempre y se mete bajo el marco. Trae la luz.
    lomo = ((0.0722, 0.0036, 0.0002), (0.0620, 0.0064, 0.0024), (0.0520, 0.0110, 0.0039), (0.0440, 0.0176, 0.0043), (0.0240, 0.0176, 0.0043))
    def corte(u, medio, alto):
        borde_ = min(0.0016, medio * 0.4)
        cima = [(v, alto) for v in (borde_ - medio, -0.5 * medio, 0, 0.5 * medio, medio - borde_)]
        return [Vector((chapa - h, (oy + math.sqrt(0.0309 ** 2 - v * v)) if u is None else u, oz + v)) for v, h in [(-medio, -0.0006)] + cima + [(medio, -0.0006)]]
    herraje.forja([corte(*fila) for fila in lomo] + [corte(None, 0.0176, 0.0043)])
    for medio, material, sube in ((0.0026, "Hole", 0.0005), (0.0018, GLOW, 0.0010)):
        herraje.forja([[Vector((chapa - alto - h, u, oz + v * (0.30 + 0.70 * k / 4))) for v, h in ((-medio, sube), (medio, sube), (medio, -0.0012), (-medio, -0.0012))]
                       for k, (u, _, alto) in enumerate(((0.0712, 0, 0.0005),) + lomo[1:])], material)
    for lado in (-1, 1):
        herraje.lamina([(0.0425, oz + lado * 0.0080), (0.0405, oz + lado * 0.0108), (0.0200, oz + lado * 0.0108), (0.0200, oz + lado * 0.0080)], 0.0009, "SteelWorn", costado(chapa - 0.0043, 0, 0))
    derecha = costado(0.0280, 0, 0, 1)
    herraje.vena([(-0.0400, 0.1010), (0.0130, 0.1010), (0.0660, 0.1010)], [0.0004, 0.0050, 0.0004], derecha)
    for u in (-0.0100, 0.0360):
        herraje.vena([(u, 0.0860), (u, 0.1010), (u, 0.1160)], [0.0004, 0.0034, 0.0004], derecha)
    arriba = Matrix.Translation((0, 0, 0.1620)) @ Matrix(((0, -1, 0, 0), (1, 0, 0, 0), (0, 0, 1, 0), (0, 0, 0, 1)))
    herraje.vena([(0.0620, 0), (0.2420, 0)], [0.0044, 0.0044], arriba, GLOW, 0.0010, 0.0011)
    for lado in (-1, 1):
        herraje.tira([(0.0060, lado * 0.0094), (0.0880, lado * 0.0094)], [0.0010, 0.0010], 0.0007, "Brass", arriba)
    # El portal, hundido en la tapa de atrás: arcos y más arcos hacia dentro, y al fondo una rendija de luz.
    plano = Matrix.Translation((0, -0.0808, 0.0935)) @ Matrix(((1, 0, 0, 0), (0, -0.022, -1, 0), (0, 1, -0.022, 0), (0, 0, 0, 1)))
    portal = ojiva(0.0310, 0.0500)
    herraje.marco([(-0.0172, -0.0290), (-0.0140, -0.0320), (0.0140, -0.0320), (0.0172, -0.0290), (0.0172, 0.0480), (0.0120, 0.0552), (-0.0120, 0.0552), (-0.0172, 0.0480)], 0.0010, 0.0009, "Brass", plano)
    herraje.junta(portal, plano, 0.0010, 0.0008)
    herraje.marco(portal, 0.0026, 0.0034, "Steel", plano)
    herraje.marco(encoge(portal, 0.0022), 0.0010, 0.0031, "Brass", plano)
    for k in range(4):
        herraje.marco(encoge(portal, 0.0043 + 0.0026 * k), 0.0014, 0.0027 - 0.0004 * k, (GLOW, "Steel")[k % 2], plano)
    herraje.lamina([(-0.0013, 0.0140), (0.0013, 0.0140), (0, 0.0330)], 0.0014, CORE, plano)
    for lado in (-1, 1):  # Ranuras a los dos lados de la anilla de la correa.
        for k in range(3):
            herraje.vena([(lado * 0.0126, -0.0080 - 0.0062 * k), (lado * (0.0050 + 0.0012 * k), -0.0080 - 0.0062 * k)], [0.0018, 0.0010], plano, GLOW, 0.0007, 0.0011)

    # En el escudo del tambor, estelas: la luz de las estrellas se dobla alrededor del agujero.
    plano = Matrix.Translation((0, 0.0862, toon.CYL_Z)) @ Matrix(((1, 0, 0, 0), (0, 0, -1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))
    herraje.marco(redonda(0.0580, 24), 0.0012, 0.0010, "Brass", plano)
    for desde_, hasta, r, ancho, material in ((128, 166, 0.0520, 0.0024, GLOW), (174, 198, 0.0522, 0.0016, GLOW), (206, 233, 0.0518, 0.0024, GLOW), (139, 157, 0.0474, 0.0015, CORE), (165, 207, 0.0474, 0.0024, GLOW), (215, 227, 0.0474, 0.0015, GLOW),
                                             (144, 180, 0.0428, 0.0021, GLOW), (190, 202, 0.0428, 0.0014, CORE), (209, 221, 0.0428, 0.0018, GLOW), (152, 171, 0.0384, 0.0014, GLOW), (180, 209, 0.0384, 0.0019, GLOW)):
        for espejo in (0, 180):
            pasos = max(3, (hasta - desde_) // 9)
            arco = [math.radians(desde_ + espejo + (hasta - desde_) * i / pasos) for i in range(pasos + 1)]
            herraje.tira([(r * math.cos(b_), r * math.sin(b_)) for b_ in arco], [ancho * math.sin(math.pi * (0.10 + 0.80 * i / pasos)) for i in range(pasos + 1)], 0.0010, material, plano)

    # Tambor: brasa en el fondo de las estrías y, en cada recámara, una almendra hundida. Nada sobresale: gira pegado al puente de arriba.
    tambor = Pieza("Launcher_Cylinder", "Brasas")
    medio_y = toon.CYL_Y + toon.CYL_LENGTH / 2
    for a in ronda(6, 60):
        radio = toon.CYL_RADIUS + 0.0004
        centro = (radio * math.cos(a), medio_y, toon.CYL_Z + radio * math.sin(a))
        tambor.box(centro, (0.0046, toon.CYL_LENGTH - 0.056, 0.0016), GLOW, 0.0, (0, -math.degrees(a) + 90, 0))
    for a in ronda(6, 30):
        fuera = Vector((math.cos(a), 0, math.sin(a)))
        plano = Matrix.Translation(Vector((0, medio_y, toon.CYL_Z)) + fuera * 0.0580) @ Matrix((Vector((0, 1, 0)).cross(fuera), Vector((0, 1, 0)), fuera)).transposed().to_4x4()
        almendra = [(0, 0.0250), (0.0064, 0.0120), (0.0084, 0), (0.0064, -0.0120), (0, -0.0250), (-0.0064, -0.0120), (-0.0084, 0), (-0.0064, 0.0120)]
        tambor.junta(almendra, plano, 0.0016, 0.0006)
        tambor.marco(almendra, 0.0010, 0.0013, "Brass", plano)
        tambor.lamina(encoge(almendra, 0.0026), 0.0012, GLOW, plano)
    for avance in (0.0040, toon.CYL_LENGTH - 0.0090):
        tambor.lathe((0, toon.CYL_Y + avance, toon.CYL_Z), (0, 1, 0), [(0, 0.0602), (0.0008, 0.0609), (0.0042, 0.0609), (0.0050, 0.0602)], "Brass", 12)


# --------------------------------------------------------------------------- minigun: amén

def vidriera(pieza, plano, ancho, alto, filas=3):
    """Vidriera a ras de la chapa: el cerco de acero, su filete de latón y los vidrios, con los plomos oscuros entre uno y otro."""
    silueta, recto = ojiva(ancho, alto), alto - ancho * 0.86
    pieza.junta(silueta, plano, 0.0010, 0.0006)
    pieza.marco(silueta, 0.0020, 0.0016, "SteelWorn", plano)
    pieza.marco(encoge(silueta, 0.0018), 0.0009, 0.0020, "Brass", plano)
    pieza.lamina(encoge(silueta, 0.0026), 0.0008, "Hole", plano)
    medio, pie, arranca = ancho / 2 - 0.0033, 0.0033, recto + ancho * 0.05
    sube = (arranca - pie) / filas
    for lado in (-1, 1):
        for k in range(filas):
            a, b = pie + sube * k + 0.0005, pie + sube * (k + 1) - 0.0005
            pieza.lamina([(lado * 0.0005, a), (lado * medio, a), (lado * medio, b), (lado * 0.0005, b)], 0.0013, GLOW if (k + (lado > 0)) % 2 else "VioletWrap", plano)
        pieza.lamina([(lado * 0.0005, arranca + 0.0005), (lado * medio, arranca + 0.0005), (lado * medio * 0.82, recto + ancho * 0.38), (lado * 0.0005, alto - 0.0052)], 0.0013, GLOW, plano)
    ojo = [(a, recto + ancho * 0.33 + b) for a, b in redonda(ancho * 0.145, 8, 22.5)]
    pieza.junta(ojo, plano, 0.0007, 0.0016)
    pieza.lamina(ojo, 0.0020, CORE, plano)


def minigun():
    """
    Un altar con cañones. El collar crece en un tambor con ventanas y de él sale un costillar de hueso, con su espinazo sobre un raíl de acero,
    que guarda los cañones y la luz que corre entre ellos. Una aureola de latón gira encajada en el tambor, y otra, al revés, en el aro que
    cierra el costillar. En los costados, vidrieras a ras; en la boca, un cristal entre tres garras, del que sale el láser. La caja es un
    relicario: una mano de hueso sostiene la vidriera donde va la luz que gasta el láser, y otra, en la tapa del alimentador, marca la que queda.
    """
    eje = Vector((0, 0, toon.GUN_Z))
    boca = toon.GUN_HUB + 0.030 + toon.GUN_LENGTH
    def polar(a, r, y):
        return eje + Vector((r * math.cos(a), y, r * math.sin(a)))

    foco = Pieza("Minigun_Barrels", "Foco")
    foco.esquirla(eje + Vector((0, boca - 0.075, 0)), eje + Vector((0, boca + 0.062, 0)), 0.0175, CORE, 6, 0.50)
    foco.lathe(eje + Vector((0, boca - 0.0600, 0)), (0, 1, 0), [(0, 0.0420), (0, 0.0462), (0.0030, 0.0484), (0.0190, 0.0484), (0.0220, 0.0466), (0.0220, 0.0405)], "Steel", 12)
    foco.lathe(eje + Vector((0, boca - 0.0532, 0)), (0, 1, 0), [(0, 0.0480), (0.0006, 0.0492), (0.0080, 0.0492), (0.0086, 0.0480)], GLOW, 12)
    for avance in (-0.0572, -0.0420):
        foco.lathe(eje + Vector((0, boca + avance, 0)), (0, 1, 0), [(0, 0.0482), (0.0005, 0.0492), (0.0021, 0.0492), (0.0026, 0.0482)], "Brass", 12)
    for k, a in enumerate(ronda(6, 90)):  # Las garras: un brazo de acero que alarga el aro y, de él, la uña de hueso que se cierra sobre el cristal.
        fuera = Vector((math.cos(a), 0, math.sin(a)))
        if k % 2 == 0:
            foco.sweep([(polar(a, 0.0430, boca - 0.0600), 0.0070), (polar(a, 0.0500, boca - 0.0380), 0.0092), (polar(a, 0.0580, boca - 0.0100), 0.0088), (polar(a, 0.0605, boca + 0.0060), 0.0078)], "Steel", 6)
            foco.lathe(polar(a, 0.0600, boca + 0.0020), fuera * 0.10 + Vector((0, 1, 0)), [(0, 0.0078), (0.0010, 0.0090), (0.0050, 0.0090), (0.0060, 0.0078)], "Brass", 6)
            foco.cuerno([(polar(a, 0.0602, boca + 0.0040), 0.0074), (polar(a, 0.0585, boca + 0.0260), 0.0070), (polar(a, 0.0450, boca + 0.0540), 0.0054), (polar(a, 0.0190, boca + 0.0800), 0.0006)])
            foco.sweep([(polar(a, 0.0572, boca - 0.0400), 0.0016), (polar(a, 0.0650, boca - 0.0160), 0.0026), (polar(a, 0.0676, boca - 0.0010), 0.0012)], GLOW, 5)
        else:
            foco.esquirla(polar(a, 0.0455, boca - 0.0440), polar(a, 0.0560, boca - 0.0040), 0.0058, "SteelWorn", 5, 0.35)

    # Entre los cañones, la barra de luz; alrededor, bandas de acero con su surco encendido.
    bobinas = Pieza("Minigun_Barrels", "Bobinas")
    bobinas.lathe(eje + Vector((0, toon.GUN_HUB + 0.034, 0)), (0, 1, 0), [(0, 0.0120), (toon.GUN_LENGTH - 0.040, 0.0120)], GLOW, 8)
    for y in (0.3980, 0.5440, 0.6180):
        centro = eje + Vector((0, y, 0))
        bobinas.aro(centro, (0, 1, 0), 0.0426, 0.0040, "Steel", 12, 0.0190)
        bobinas.aro(centro, (0, 1, 0), 0.0432, 0.0040, GLOW, 12, 0.0060)
        for lado in (-1, 1):
            bobinas.aro(centro + Vector((0, lado * 0.0072, 0)), (0, 1, 0), 0.0432, 0.0040, "Brass", 12, 0.0018)

    # El tambor: crece del collar, donde acaba el cuello del cajón, y envuelve el arranque de los cañones. Doce ventanas lo rodean.
    altar = Pieza("Minigun", "Altar")
    altar.lathe(eje + Vector((0, 0.2300, 0)), (0, 1, 0), [(0.0174, 0.0470), (0.0174, 0.0545), (0.0204, 0.0580), (0.0250, 0.0580), (0.0290, 0.0562), (0.0690, 0.0562), (0.0730, 0.0590), (0.0790, 0.0590), (0.0805, 0.0545),
                                                          (0.0925, 0.0545), (0.0940, 0.0590), (0.1000, 0.0590), (0.1040, 0.0560), (0.1040, 0.0480), (0.0400, 0.0480)], "Steel", 16)
    for avance in (0.0262, 0.0705):
        altar.lathe(eje + Vector((0, 0.2300 + avance, 0)), (0, 1, 0), [(0, 0.0560), (0.0006, 0.0590), (0.0024, 0.0590), (0.0030, 0.0560)], "Brass", 16)
    for a in ronda(12, 105):
        fuera, lado = Vector((math.cos(a), 0, math.sin(a))), Vector((math.sin(a), 0, -math.cos(a)))
        plano = Matrix.Translation(polar(a, 0.0556, 0.2625)) @ Matrix((lado, Vector((0, 1, 0)), fuera)).transposed().to_4x4()
        hueco = ojiva(0.0150, 0.0340)
        altar.junta(hueco, plano, 0.0011, 0.0009)
        altar.lamina(hueco, 0.0014, GLOW, plano)
        altar.lamina([(-0.0006, 0), (0.0006, 0), (0.0006, 0.0300), (-0.0006, 0.0300)], 0.0019, "Steel", plano)
        altar.lamina([(-0.0072, 0.0165), (0.0072, 0.0165), (0.0072, 0.0177), (-0.0072, 0.0177)], 0.0019, "Steel", plano)

    def rayos(pieza, y, radio, cuantos, largos, medios):
        """Los rayos de una aureola: hojas de sección en rombo que nacen dentro del aro; las largas, de latón con su hilo encendido."""
        for k, a in enumerate(ronda(cuantos, 90)):
            n = k % len(largos)
            fuera, lado = Vector((math.cos(a), 0, math.sin(a))), Vector((-math.sin(a), 0, math.cos(a)))
            raiz, largo, medio = polar(a, radio - 0.0030, y), largos[n], medios[n]
            alto = Vector((0, 0.0032 if n == 0 else 0.0024, 0))
            pieza.forja([[raiz + lado * medio, raiz + alto, raiz - lado * medio, raiz - alto], [raiz + fuera * largo * 0.35 + lado * medio * 0.86, raiz + fuera * largo * 0.35 + alto, raiz + fuera * largo * 0.35 - lado * medio * 0.86, raiz + fuera * largo * 0.35 - alto],
                         [raiz + fuera * largo + lado * 0.0002, raiz + fuera * largo + alto * 0.06, raiz + fuera * largo - lado * 0.0002, raiz + fuera * largo - alto * 0.06]], "Brass" if n == 0 else "SteelWorn")
            if n == 0:
                for cara in (-1, 1):
                    pieza.sweep([(raiz + fuera * 0.0050 + alto * cara * 1.05, 0.0009), (raiz + fuera * largo * 0.38 + alto * cara * 1.02, 0.0012), (raiz + fuera * largo * 0.86 + alto * cara * 0.30, 0.0003)], GLOW, 4)

    y = 0.3165  # La ranura del tambor, por delante de la mano izquierda.
    aureola = Pieza("Minigun", "Aureola", tuple(eje + Vector((0, y, 0))))
    aureola.lathe(eje + Vector((0, y - 0.0046, 0)), (0, 1, 0), [(0.0010, 0.0560), (0, 0.0580), (0, 0.0690), (0.0014, 0.0712), (0.0078, 0.0712), (0.0092, 0.0690), (0.0092, 0.0580), (0.0082, 0.0560)], "SteelWorn", 24)
    for lado in (-1, 1):
        aureola.aro(eje + Vector((0, y + lado * 0.0042, 0)), (0, 1, 0), 0.0650, 0.0030, GLOW, 24, 0.0018)
        aureola.aro(eje + Vector((0, y + lado * 0.0034, 0)), (0, 1, 0), 0.0702, 0.0022, "Brass", 24, 0.0030)
    rayos(aureola, y, 0.0712, 24, (0.0440, 0.0150, 0.0260, 0.0150), (0.0078, 0.0044, 0.0056, 0.0044))

    # El costillar: el espinazo va sobre un raíl de acero, del tambor al aro de delante, y cada costilla muere en un larguero.
    altar.forja([[Vector((x, yy, z)) for x, z in ((-m, 0.1480), (-m, alto - 0.0022), (-m + 0.0026, alto), (m - 0.0026, alto), (m, alto - 0.0022), (m, 0.1480))] for yy, m, alto in ((0.2050, 0.0130, 0.1640), (0.2110, 0.0130, 0.1672), (0.2340, 0.0080, 0.1690), (0.2480, 0.0060, 0.1690), (0.3090, 0.0056, 0.1690))])
    altar.forja([[Vector((x, yy, z)) for x, z in ((-m, 0.1560), (-m, alto - 0.0020), (-m + 0.0022, alto), (m - 0.0022, alto), (m, alto - 0.0020), (m, 0.1560))] for yy, m, alto in ((0.3240, 0.0066, 0.1690), (0.3360, 0.0070, 0.1672), (0.4740, 0.0070, 0.1650))])
    arriba = Matrix.Translation((0, 0, 0.1690)) @ Matrix(((0, -1, 0, 0), (1, 0, 0, 0), (0, 0, 1, 0), (0, 0, 0, 1)))
    altar.vena([(0.2360, 0), (0.3080, 0)], [0.0040, 0.0040], arriba)
    altar.forja([[Vector((x, yy, z)) for x, z in ((-0.0030, alto - 0.002), (-0.0030, alto + 0.0005), (0.0030, alto + 0.0005), (0.0030, alto - 0.002))] for yy, alto in ((0.3260, 0.1687), (0.3360, 0.1672), (0.4680, 0.1651))], "Hole")
    altar.forja([[Vector((x, yy, z)) for x, z in ((-0.0020, alto - 0.002), (-0.0020, alto + 0.0010), (0.0020, alto + 0.0010), (0.0020, alto - 0.002))] for yy, alto in ((0.3265, 0.1687), (0.3360, 0.1672), (0.4675, 0.1651))], GLOW)
    largueros = [math.radians(g) for g in (-36, 216)]
    for a in largueros:
        altar.sweep([(polar(a, 0.0540, 0.3260), 0.0038), (polar(a, 0.0555, 0.3400), 0.0036), (polar(a, 0.0555, 0.4740), 0.0036)], "Steel", 6)
    for k, yy in enumerate((0.3500, 0.3800, 0.4100, 0.4400)):
        t = k / 3
        altar.vertebra((0, yy, 0.1665 - 0.0015 * t), (0, 1, 0), (0, 0, 1), 0.0150 - 0.0022 * t, 1.0 - 0.15 * t)
        for lado in (-1, 1):
            codo = 0.0665 - 0.0030 * t
            puntos = []
            for grados, r, sube, gordo in ((86, 0.0600, 0.0, 0.0040), (64, codo - 0.0010, 0.0016, 0.0050), (38, codo + 0.0008, 0.0060, 0.0052), (10, codo, 0.0110, 0.0046), (-16, codo - 0.0046, 0.0150, 0.0038), (-36, 0.0552, 0.0165, 0.0030)):
                a = math.radians(grados if lado > 0 else 180 - grados)
                puntos.append((polar(a, r, yy + sube), gordo))
            altar.cuerno(puntos, "Bone", 6)
            altar.lathe(polar(largueros[0] if lado > 0 else largueros[1], 0.0555, yy + 0.0165 - 0.0042), (0, 1, 0), [(0, 0.0040), (0.0010, 0.0054), (0.0074, 0.0054), (0.0084, 0.0040)], "Brass", 6)

    # El aro que cierra el costillar, con la segunda aureola encajada, que gira al revés.
    altar.lathe(eje + Vector((0, 0.4680, 0)), (0, 1, 0), [(0, 0.0505), (0, 0.0565), (0.0030, 0.0595), (0.0090, 0.0595), (0.0100, 0.0560), (0.0190, 0.0560), (0.0200, 0.0595), (0.0250, 0.0595), (0.0280, 0.0565), (0.0280, 0.0505)], "Steel", 16)
    y = 0.4825
    menor = Pieza("Minigun", "Aureola2", tuple(eje + Vector((0, y, 0))))
    menor.lathe(eje + Vector((0, y - 0.0034, 0)), (0, 1, 0), [(0.0006, 0.0572), (0, 0.0590), (0, 0.0664), (0.0012, 0.0680), (0.0056, 0.0680), (0.0068, 0.0664), (0.0068, 0.0590), (0.0062, 0.0572)], "SteelWorn", 20)
    for lado in (-1, 1):
        menor.aro(eje + Vector((0, y + lado * 0.0031, 0)), (0, 1, 0), 0.0636, 0.0022, GLOW, 20, 0.0016)
        menor.aro(eje + Vector((0, y + lado * 0.0026, 0)), (0, 1, 0), 0.0672, 0.0018, "Brass", 20, 0.0022)
    rayos(menor, y, 0.0680, 16, (0.0250, 0.0110), (0.0056, 0.0036))

    # Las vidrieras, encajadas entre los tornillos de las dos chapas de cada costado, y las branquias por las que respira el cajón.
    techo = Matrix.Translation((0, 0, 0.1520)) @ Matrix(((0, -1, 0, 0), (1, 0, 0, 0), (0, 0, 1, 0), (0, 0, 0, 1)))  # X hacia delante, Y hacia la izquierda.
    for lado in (-1, 1):
        cara = costado(lado * 0.0458, 0, 0.0610, lado)
        for y, ancho, alto, filas in ((0.0350, 0.0290, 0.0690, 4), (0.0082, 0.0215, 0.0560, 4), (0.0618, 0.0215, 0.0560, 4), (-0.0130, 0.0180, 0.0420, 3), (0.0830, 0.0180, 0.0420, 3), (0.1830, 0.0260, 0.0690, 5), (0.1612, 0.0145, 0.0500, 4), (0.2048, 0.0145, 0.0500, 4)):
            if lado < 0 or not 0.0640 - ancho / 2 < y < 0.1776 + ancho / 2:  # Detrás del alimentador, ninguna.
                vidriera(altar, cara @ Matrix.Translation((y, 0, 0)), ancho, alto, filas)
        for k in range(9):
            y = 0.2140 - 0.0270 * k
            a, b = (y, -lado * 0.0370), (y - 0.0110, -lado * 0.0165)
            altar.vena([a, b], [0.0034, 0.0024], techo, GLOW, 0.0010, 0.0010)
            altar.forja([[Vector((-v, u + s, 0.1510)), Vector((-v, u + s + 0.0044, 0.1510)), Vector((-v, u + s + 0.0030, 0.1520 + h)), Vector((-v, u + s + 0.0004, 0.1520 + h))] for (u, v), s, h in ((a, 0.0024, 0.0012), (b, 0.0019, 0.0026))])

    relicario()


def relicario():
    """La caja de la luz y la tapa del alimentador. Alma1..5 y Luz1..5 se apagan de una en una según se gasta (PrestigeDress)."""
    fuera, medio = toon.MAG_OUT, 0.1380
    caja = Pieza("Minigun_Mag", "Relicario")
    caja.box((fuera + 0.0024, medio, -0.0170), (0.0060, 0.0700, 0.0860), "Steel", 0.0016)  # Tapa los cartuchos: este no dispara plomo.
    plano = costado(fuera + 0.0054, medio, -0.0560, 1)
    ancho, alto = 0.0540, 0.0800
    silueta, recto = ojiva(ancho, alto), alto - ancho * 0.86
    caja.junta(silueta, plano, 0.0012, 0.0006)
    caja.marco(silueta, 0.0030, 0.0030, "SteelWorn", plano)
    caja.marco(encoge(silueta, 0.0026), 0.0013, 0.0036, "Brass", plano)
    caja.lamina(encoge(silueta, 0.0036), 0.0008, "VioletWrap", plano)
    dentro = encoge(ojiva(ancho, alto), 0.0046)
    cortes = [0.0046, 0.0165, 0.0284, 0.0403, 0.0540, alto]
    def ancho_en(h):
        """Lo ancho que es el hueco a esa altura."""
        xs = []
        for (a0, b0), (a1, b1) in zip(dentro, dentro[1:] + dentro[:1]):
            if (b0 - h) * (b1 - h) <= 0 and abs(b1 - b0) > 1e-7:
                xs.append(abs(a0 + (a1 - a0) * (h - b0) / (b1 - b0)))
        return max(xs, default=0.0003)
    cima = max(b for _, b in dentro)
    for k in range(5):
        bajo, arriba = cortes[k] + 0.0007, min(cortes[k + 1] - 0.0007, cima - 0.0004)
        alturas = [bajo + (arriba - bajo) * i / 4 for i in range(5)]
        derecha = [(max(ancho_en(h) - 0.0006, 0.0004), h) for h in alturas]
        alma = Pieza("Minigun_Mag", f"Alma{k + 1}", tuple(plano @ Vector((0, (bajo + arriba) / 2, 0.0008))))
        alma.lamina(derecha + [(-a, b) for a, b in reversed(derecha)], 0.0020, GLOW, plano)
        rombo, c = 0.0042 if k < 4 else 0.0030, (bajo + arriba) / 2
        alma.lamina([(0, c - rombo), (rombo, c), (0, c + rombo), (-rombo, c)], 0.0027, CORE, plano)
    for h in cortes[1:5]:  # Los plomos entre vidrio y vidrio.
        m = ancho_en(h) + 0.0006
        caja.lamina([(-m, h - 0.0006), (m, h - 0.0006), (m, h + 0.0006), (-m, h + 0.0006)], 0.0032, "SteelWorn", plano)
    for a, b in ((-0.0305, 0.0780), (0.0305, 0.0780), (-0.0305, 0.0020), (0.0305, 0.0020)):
        caja.lathe(plano @ Vector((a, b, -0.0006)), (1, 0, 0), [(0, 0.0030), (0.0012, 0.0030), (0.0020, 0.0018)], "Brass", 6)
    # La mano de hueso que la sostiene: cuatro dedos que salen de debajo del zócalo y doblan el canto.
    for y, sube in ((0.1120, -0.0560), (0.1295, -0.0520), (0.1470, -0.0520), (0.1645, -0.0560)):
        caja.cuerno([((0.0930, y, -0.0880), 0.0052), ((0.1120, y, -0.0890), 0.0056), ((0.1200, y, -0.0790), 0.0054), ((0.1225, y, -0.0680), 0.0046), ((0.1215, y, sube - 0.0010), 0.0008)], "Bone", 6)
        caja.lathe((0.1188, y, -0.0815), (0.55, 0, 0.83), [(0, 0.0052), (0.0010, 0.0064), (0.0030, 0.0064), (0.0040, 0.0052)], "Brass", 6)
    # Filetes de latón en el cerco de arriba y en el zócalo.
    for z in (0.0352, 0.0482):
        caja.profile([(0.0470, z - 0.0007), (0.1950, z - 0.0007), (0.1950, z + 0.0007), (0.0470, z + 0.0007)], 2 * (toon.MAG_OUT - toon.MAG_X) + 0.0040, "Brass", 0.0, toon.MAG_X)

    # La tapa del alimentador: cinco luces, las mismas que quedan en la caja. Es lo que se ve disparando.
    arriba, canto_ = Vector((0.0420, 0.1200, 0.1380)), Vector((0.0880, 0.1200, 0.1240))
    sigue = (canto_ - arriba).normalized()
    sale = Vector((-sigue.z, 0, sigue.x))
    tapa = Matrix((Vector((0, 1, 0)), -sigue, sale)).transposed().to_4x4()
    tapa.translation = arriba + sigue * 0.0265 + sale * 0.0036
    sagrario = Pieza("Minigun", "Sagrario")
    borde = [(-0.0350, -0.0180), (0.0350, -0.0180), (0.0350, 0.0180), (-0.0350, 0.0180)]
    sagrario.lamina(borde, 0.0012, "VioletWrap", tapa)
    sagrario.marco(borde, 0.0022, 0.0032, "Brass", tapa)
    for k in range(5):
        c = -0.0260 + 0.0130 * k
        luz = Pieza("Minigun", f"Luz{k + 1}", tuple(tapa @ Vector((c, 0, 0.0012))))
        luz.lamina([(c - 0.0052, -0.0110), (c, -0.0146), (c + 0.0052, -0.0110), (c + 0.0052, 0.0110), (c, 0.0146), (c - 0.0052, 0.0110)], 0.0014, GLOW, tapa)
        luz.lamina([(c - 0.0016, -0.0080), (c + 0.0016, -0.0080), (c + 0.0016, 0.0080), (c - 0.0016, 0.0080)], 0.0020, CORE, tapa)
        if k < 4:
            sagrario.lamina([(c + 0.0059, -0.0160), (c + 0.0071, -0.0160), (c + 0.0071, 0.0160), (c + 0.0059, 0.0160)], 0.0026, "SteelWorn", tapa)
    filete = Pieza("Minigun_Latch", "Filete")
    x, y, z = toon.LATCH
    llano = costado(x + 0.0040, 0, z, 1)
    filete.vena([(y - 0.0100, 0), (y - 0.0500, 0), (y - 0.1040, 0)], [0.0024, 0.0044, 0.0016], llano)


# --------------------------------------------------------------------------- báculo: los que vuelven

def baculo():
    """
    El rey de los que vuelven: una corona de acero clavada en la calavera, que por detrás nace de la copa, con el fuego dentro, y los ojos
    ardiendo. La garra va entera, con cuatro dedos que salen de la copa por un casquillo y acaban en uña de acero; entre falange y falange asoma
    la brasa que los mueve, y dentro dan vueltas al cristal cinco ánimas con cara.
    """
    inclina = Matrix.Rotation(math.radians(-toon.PLAGUE_TILT), 4, 'X')
    cabeza = toon.PLAGUE_HEAD
    atras = -0.0303  # El centro de la calavera: mira a -Y.

    corona = Pieza("Plague", "Corona")
    def mira(fi):
        """Hacia fuera y de lado, a «fi» grados de la frente."""
        a = math.radians(fi)
        return Vector((math.sin(a), -math.cos(a), 0)), Vector((math.cos(a), math.sin(a), 0))
    def cerco(fi, h, sale=0.0):
        """Punto de la corona: a «fi» grados de la frente, «h» por encima de su plano y «sale» hacia fuera. Va echada hacia atrás."""
        a = math.radians(fi)
        return Vector(((0.0322 + sale + 0.10 * h) * math.sin(a), atras - (0.0357 + sale + 0.10 * h) * math.cos(a), cabeza + 0.0465 + 0.0055 * math.cos(a) + h))
    giros = [-118 + 11.8 * k for k in range(21)]
    corona.forja([[cerco(fi, h, s) for h, s in ((-0.0054, -0.0030), (-0.0054, 0.0006), (-0.0036, 0.0020), (0.0040, 0.0020), (0.0054, 0.0008), (0.0054, -0.0014))] for fi in giros])
    corona.sweep([(cerco(fi, -0.0046, 0.0012), 0.0013) for fi in giros], "Brass", 5)
    corona.sweep([(cerco(fi, 0.0054, 0.0000), 0.0010) for fi in giros], "Brass", 5)
    def pico(raiz, fuera, lado, largo, medio, gordo, echa=0.16):
        """Una punta de la corona: hoja de sección en rombo, algo curva, con su hilo de luz por el lomo."""
        filas, lomo = [], []
        for t, m, g in ((0.0, 0.86, 0.90), (0.22, 1.0, 1.0), (0.58, 0.64, 0.72), (1.0, 0.02, 0.04)):
            centro = raiz + Vector((0, 0, largo * t)) + fuera * (largo * echa * t ** 1.5)
            filas.append([centro + lado * medio * m, centro + fuera * gordo * g, centro - lado * medio * m, centro - fuera * gordo * g])
            lomo.append(centro + fuera * (gordo * g + 0.0002))
        corona.forja(filas)
        corona.sweep([(lomo[0].lerp(lomo[1], 0.75), 0.0005), (lomo[1].lerp(lomo[2], 0.35), 0.0014), (lomo[2].lerp(lomo[3], 0.55), 0.0004)], GLOW, 4)
    for fi, largo, medio in ((0, 0.0400, 0.0088), (41, 0.0330, 0.0078), (-41, 0.0330, 0.0078), (82, 0.0285, 0.0072), (-82, 0.0285, 0.0072)):
        fuera, lado = mira(fi)
        pico(cerco(fi, 0.0024, -0.0002), fuera, lado, largo, medio, 0.0026)
        # La piedra, en su engaste, al pie de la punta.
        gema = 1.0 if fi == 0 else 0.66
        sitio, plano = cerco(fi, -0.0004, 0.0012), Matrix((lado, Vector((0, 0, 1)), fuera)).transposed().to_4x4()
        desde = len(corona.meshes)
        corona.lamina([(0.0072 * gema * math.cos(b), 0.0076 * gema * math.sin(b)) for b in ronda(8, 22.5)], 0.0022, "Brass", Matrix.Translation(sitio) @ plano)
        corona.gem((0, 0, 0), (0.0052 * gema, 0.0058 * gema, 0.0040 * gema), CORE if fi == 0 else GLOW)
        corona.mover(len(corona.meshes) - 1, Matrix.Translation(sitio + fuera * 0.0020) @ plano)
    for fi in (20.5, -20.5, 61.5, -61.5, 100, -100):  # Entre punta y punta, un pico corto y una muesca encendida.
        fuera, lado = mira(fi)
        corona.pincho(cerco(fi, 0.0040, 0.0002), cerco(fi, 0.0150, 0.0010), 0.0042, "SteelWorn", 4)
        plano = Matrix.Translation(cerco(fi, 0.0002, 0.0018)) @ Matrix((lado, Vector((0, 0, 1)), fuera)).transposed().to_4x4()
        corona.lamina([(0, -0.0026), (0.0038, 0), (0, 0.0026), (-0.0038, 0)], 0.0008, GLOW, plano)
    for lado_ in (-1, 1):  # Las dos de atrás salen de la copa.
        fuera = Vector((lado_ * 0.80, 0.60, 0))
        pico(Vector((lado_ * 0.0215, 0.0060, cabeza + 0.0520)), fuera, Vector((-fuera.y, fuera.x, 0)), 0.0380, 0.0076, 0.0028, 0.22)
    for x, y, largo, gordo in ((0.0000, -0.0440, 0.0250, 0.0044), (0.0150, -0.0360, 0.0220, 0.0040), (-0.0150, -0.0360, 0.0220, 0.0040), (0.0085, -0.0220, 0.0300, 0.0048), (-0.0085, -0.0220, 0.0300, 0.0048)):  # El fuego de dentro.
        nace = Vector((x, y, cabeza + 0.0560))
        corona.esquirla(nace, nace + Vector((x * 0.50, (y - atras) * 0.40 + 0.0030, largo)), gordo, GLOW, 5, 0.34)
    corona.mover(0, inclina)

    # Los ojos arden: dos llamas que lamen la ceja y se van hacia las sienes, por delante de la corona.
    for lado in (-1, 1):
        ojo = Vector((lado * 0.0143, -0.0665, cabeza + 0.0306))
        llamas = Pieza("Plague", "OjoIzquierdo" if lado < 0 else "OjoDerecho", tuple(inclina @ ojo))
        llamas.sweep([(ojo, 0.0032), (ojo + Vector((lado * 0.0030, -0.0030, 0.0042)), 0.0050), (ojo + Vector((lado * 0.0098, -0.0008, 0.0092)), 0.0033), (ojo + Vector((lado * 0.0182, 0.0070, 0.0160)), 0.0003)], GLOW, 5)
        llamas.sweep([(ojo + Vector((0, -0.0030, 0.0010)), 0.0022), (ojo + Vector((lado * 0.0026, -0.0058, 0.0042)), 0.0029), (ojo + Vector((lado * 0.0078, -0.0040, 0.0088)), 0.0003)], "Rune", 4)
        llamas.gem(ojo + Vector((0, -0.0022, 0.0006)), (0.0036, 0.0030, 0.0040), CORE)
        llamas.mover(0, inclina)

    # Dos dedos más y, en los cuatro: el casquillo por el que salen de la copa, la brasa entre falanges, un brazalete y la uña.
    dedos = Pieza("Plague", "Dedos")
    def falanges(nudos, gruesos, hueso=True):
        for (a, b), (gordo, fino) in zip(zip(nudos, nudos[1:]), zip(gruesos, gruesos[1:])):
            ultimo = fino < 0.005
            if hueso:
                dedos.sweep([(a, gordo * 0.80), (a.lerp(b, 0.12), gordo), (a.lerp(b, 0.34), gordo * 0.62), (a.lerp(b, 0.72), fino * 0.62 if not ultimo else gordo * 0.50),
                             (a.lerp(b, 0.90), fino * 0.98 if not ultimo else gordo * 0.24), (b, fino * 0.80)], "Bone", 6)
            if ultimo:
                sube = Vector((0, 0, 0.0020))
                dedos.sweep([(a.lerp(b, 0.30), gordo * 0.72), (a.lerp(b, 0.34), gordo * 0.92), (a.lerp(b, 0.52), gordo * 0.86), (a.lerp(b, 0.56), gordo * 0.70)], "SteelWorn", 7)
                for t, r in ((0.325, 0.93), (0.500, 0.90)):
                    dedos.sweep([(a.lerp(b, t), gordo * (r - 0.06)), (a.lerp(b, t + 0.010), gordo * r), (a.lerp(b, t + 0.030), gordo * r), (a.lerp(b, t + 0.040), gordo * (r - 0.06))], "Brass", 7)
                una = [(a.lerp(b, 0.46), gordo * 0.74), (a.lerp(b, 0.66), gordo * 0.68), (a.lerp(b, 0.96) + sube, gordo * 0.38), (a.lerp(b, 1.26) - sube * 0.5, 0.0005)]
                dedos.sweep(una, "Steel", 6)
                fuera = Vector((a.x, a.y, 0)).normalized()
                lomo = (fuera + Vector((0, 0, 1.3))).normalized()
                dedos.sweep([(a.lerp(b, 0.60) + lomo * gordo * 0.66, 0.0006), (a.lerp(b, 0.76) + lomo * gordo * 0.56, 0.0015), (a.lerp(b, 1.04) + sube + lomo * gordo * 0.27, 0.0004)], GLOW, 4)
        for k in (1, 2, 3):  # La brasa, en la cintura que deja cada nudillo.
            va = (nudos[k + 1] - nudos[k - 1]).normalized()
            dedos.lathe(nudos[k] - va * 0.0024, va, [(0, gruesos[k] * 0.80), (0.0010, gruesos[k] * 0.91), (0.0038, gruesos[k] * 0.91), (0.0048, gruesos[k] * 0.80)], GLOW, 12)
        a, b = nudos[1], nudos[2]
        va, r = (b - a).normalized(), gruesos[1]
        dedos.lathe(a.lerp(b, 0.50) - va * 0.0085, va, [(0, r * 0.62), (0.0016, r * 0.78), (0.0154, r * 0.78), (0.0170, r * 0.62)], "SteelWorn", 8)
        for t in (-0.0072, 0.0044):
            dedos.lathe(a.lerp(b, 0.50) + va * t, va, [(0, r * 0.76), (0.0006, r * 0.83), (0.0022, r * 0.83), (0.0028, r * 0.76)], "Brass", 8)
        dedos.lathe(a.lerp(b, 0.50) - va * 0.0022, va, [(0, r * 0.76), (0.0005, r * 0.81), (0.0039, r * 0.81), (0.0044, r * 0.76)], GLOW, 8)
        a, b = nudos[0], nudos[1]
        va, r = (b - a).normalized(), gruesos[0]
        dedos.lathe(a - va * 0.0060, va, [(0, r * 0.84), (0.0070, r * 1.14), (0.0300, r * 1.20), (0.0325, r * 1.10), (0.0325, r * 0.80)], "Steel", 9)
        dedos.lathe(a + va * 0.0222, va, [(0, r * 1.16), (0.0010, r * 1.24), (0.0030, r * 1.24), (0.0038, r * 1.14), (0.0038, r * 0.80)], "Brass", 9)
    for lado in (-1, 1):  # Los de siempre y, por delante, los nuevos.
        falanges([Vector((lado * x, 0.004, cabeza + z)) for x, z in ((0.026, 0.030), (0.074, 0.073), (0.092, 0.157), (0.064, 0.235), (0.020, 0.273))], (0.0175, 0.0170, 0.0160, 0.0135, 0.0015), False)
        fuera = Vector((math.sin(math.radians(lado * 38)), math.cos(math.radians(38)), 0))
        falanges([Vector((0, 0.004, cabeza + z)) + fuera * r for r, z in ((0.024, 0.040), (0.076, 0.088), (0.094, 0.176), (0.068, 0.262), (0.022, 0.306))], (0.0170, 0.0165, 0.0155, 0.0132, 0.0015))
    dedos.mover(0, inclina)

    # El cuello: anillos de acero con la brasa entre uno y otro, nervios que suben del capitel a los dedos y runas a ras en el astil.
    cuello = Pieza("Plague", "Cuello")
    for k in range(3):
        cuello.lathe((0, 0, 0.0812 + 0.0096 * k), (0, 0, 1), [(0, 0.0196), (0.0016, 0.0232), (0.0056, 0.0232), (0.0072, 0.0196)], "Steel", 10)
        cuello.lathe((0, 0, 0.0876 + 0.0096 * k), (0, 0, 1), [(0, 0.0206), (0.0036, 0.0206)], GLOW, 10)
    cuello.lathe((0, 0, 0.1088), (0, 0, 1), [(0, 0.0212), (0.0012, 0.0246), (0.0040, 0.0262), (0.0052, 0.0236)], "SteelWorn", 10)
    for lado in (-1, 1):
        for a, sube in ((90 - lado * 90, 0.0), (90 - lado * 38, 0.0060)):
            fuera = Vector((math.cos(math.radians(a)), math.sin(math.radians(a)), 0))
            puntos = [fuera * r + Vector((0, 0.003 * k / 2, z + sube * k / 2)) for k, (r, z) in enumerate(((0.0246, 0.1430), (0.0326, 0.1575), (0.0385, 0.1730)))]
            cuello.sweep([(p, r) for p, r in zip(puntos, (0.0050, 0.0060, 0.0072))], "Steel", 6)
            cuello.sweep([(p + fuera * s, r) for p, r, s in zip(puntos, (0.0008, 0.0016, 0.0010), (0.0046, 0.0054, 0.0064))], GLOW, 4)
    for k in range(4):
        for a in (-90, 180, 0):
            fuera = Vector((math.cos(math.radians(a)), math.sin(math.radians(a)), 0))
            plano = Matrix.Translation(fuera * 0.0156 + Vector((0, 0, -0.1000 - 0.0210 * k))) @ Matrix((Vector((0, 0, 1)).cross(fuera), Vector((0, 0, 1)), fuera)).transposed().to_4x4()
            rombo = [(0, -0.0078), (0.0036, 0), (0, 0.0078), (-0.0036, 0)]
            cuello.junta(rombo, plano, 0.0009, 0.0014)
            cuello.lamina(rombo, 0.0018, GLOW, plano)
    cuello.mover(0, inclina)

    # Ánimas: cinco cabezas que dan vueltas al cristal por dentro de la garra, cada una con su cola.
    centro = Vector((0, 0.004, toon.PLAGUE_CRYSTAL))
    animas = Pieza("Plague", "Animas", inclina @ centro)
    for k, a in enumerate(ronda(5, 20)):
        radio, alza, camino = 0.0570, (0.0120, -0.0180, 0.0020, 0.0180, -0.0300)[k], []
        for i in range(6):
            b = a - i * 0.19 - 0.10
            camino.append((centro + Vector((radio * math.cos(b), radio * math.sin(b), alza - 0.0024 * i + 0.0040 * math.sin(i * 1.9))), (0.0056, 0.0062, 0.0046, 0.0031, 0.0016, 0.0002)[i]))
        animas.sweep(camino, GLOW, 5)
        sigue, sale = Vector((-math.sin(a), math.cos(a), 0)), Vector((math.cos(a), math.sin(a), 0))
        cara = (sigue * 0.62 + sale * 0.78).normalized()  # Miran hacia delante y algo hacia fuera.
        animas.calavera(Matrix.Translation(centro + sale * radio + Vector((0, 0, alza))) @ Matrix((cara.cross(Vector((0, 0, 1))), cara, Vector((0, 0, 1)))).transposed().to_4x4(), 0.0092, 0.9, CORE, None, 1.3, 1, "Rune")
    animas.mover(0, inclina)


# --------------------------------------------------------------------------- guadaña: luna llena

def guadana():
    """
    La luna en un esqueleto: por el lomo de la hoja corre una cresta de acero con su médula encendida, las vértebras ensartadas en ella y, de
    dos en dos, costillas que enmarcan cada runa; un surco une las runas con la luna llena, hundida en el arranque de la hoja; el filo violeta
    sobresale del de siempre y dibuja la onda que lanza. Las cinco fases van en un raíl embutido en el mástil, que sigue entre las dos
    manos, y detrás de la cabeza asoma otra media luna.
    """
    raiz = toon.blade_root()
    radio, abre = arsenal.BLADE_RADIUS, arsenal.BLADE_SWEEP
    primero = math.radians(arsenal.BLADE_START)
    centro = raiz + Vector((-radio * math.cos(primero), 0, -radio * math.sin(primero)))

    def hoja(t, hondo, y=0.0):
        a = math.radians(arsenal.BLADE_START + abre * t)
        return centro + Vector(((radio - hondo) * math.cos(a), y, (radio - hondo) * math.sin(a)))

    def gordo(t, parte):
        """Medio grueso de la hoja a esa parte de su ancho."""
        lleno = 0.0115 * (1 - 0.75 * t)
        return lleno * (0.55 + 0.45 * parte / 0.22 if parte < 0.22 else 1 - 0.38 * (parte - 0.22) / 0.38)

    def filo(material, desde_, hasta, grueso):
        """Banda a lo largo del filo: de «desde_» del ancho de la hoja a «hasta» veces lo que sobresale."""
        bm = bmesh.new()
        filas = []
        tramos = 16
        for i in range(tramos + 1):
            t = 0.045 + 0.945 * i / tramos
            w = toon.blade_width(t)
            medio_ = 0.0115 * (1 - 0.75 * t) * 0.62
            sale = 0.0230 * math.sin(math.pi * min(1.0, i / tramos * 0.94 + 0.03)) ** 0.8
            dentro = w * desde_ if desde_ < 1 else w + sale * (desde_ - 1)
            fuera = w + sale * hasta
            medio = max(medio_ * (1 - (dentro / w - 0.60) / 0.40), 0.0) + grueso if dentro < w else grueso
            filas.append([bm.verts.new(p) for p in (hoja(t, dentro, medio), hoja(t, fuera), hoja(t, dentro, -medio))])
        for a, b in zip(filas, filas[1:]):
            for s in range(3):
                bm.faces.new((a[s], a[(s + 1) % 3], b[(s + 1) % 3], b[s]))
        bm.faces.new(filas[0])
        bm.faces.new(filas[-1])
        bmesh.ops.triangulate(bm, faces=bm.faces)
        media._merge(bm, material)

    media = Pieza("Scythe", "Filo")
    filo(GLOW, 0.84, 1.00, 0.0009)
    filo(CORE, 1.80, 1.14, 0.0014)

    # La cresta prolonga el lomo; las vértebras van ensartadas en su médula, entre las púas de siempre.
    espinazo = Pieza("Scythe", "Espinazo")
    filas = []
    for i in range(19):
        t = 0.055 + 0.0450 * i
        w, alza = toon.blade_width(t), 0.0100 * (1 - t) + 0.0016
        filas.append([hoja(t, w * 0.13, gordo(t, 0.13) + 0.0012), hoja(t, 0.0010, gordo(t, 0) + 0.0016), hoja(t, -alza, 0.0024), hoja(t, -alza, -0.0024), hoja(t, 0.0010, -gordo(t, 0) - 0.0016), hoja(t, w * 0.13, -gordo(t, 0.13) - 0.0012)])
    espinazo.forja(filas)
    espinazo.sweep([(hoja(t, -0.0100 * (1 - t) - 0.0018), 0.0042 * (1 - 0.6 * t)) for t in (0.060 + 0.0440 * i for i in range(19))], GLOW, 6)
    for t, abraza in ((0.078, False), (0.180, True), (0.274, True), (0.380, True), (0.432, False), (0.484, True), (0.537, False), (0.590, True), (0.643, False), (0.696, True), (0.745, False), (0.792, False), (0.834, False)):
        a = math.radians(arsenal.BLADE_START + abre * t)
        fuera, sigue = Vector((math.cos(a), 0, math.sin(a))), Vector((-math.sin(a), 0, math.cos(a)))
        talla = 0.0440 * (1 - 0.68 * t)
        espinazo.vertebra(hoja(t, -talla * 0.20), -sigue, fuera, talla, 0.85 if abraza else 0.50)
        if abraza:
            w = toon.blade_width(t + 0.02)
            for lado in (-1, 1):
                costilla = [(0.000, 0.00, 1.20), (0.004, 0.13, 0.55), (0.012, 0.30, 0.50), (0.024, 0.46, 0.40), (0.038, 0.57, 0.15)]
                radios = [talla * r for r in (0.150, 0.140, 0.120, 0.085, 0.010)]
                espinazo.sweep([(hoja(t + dt, w * hondo, lado * (gordo(t + dt, hondo) + r * sale)), r) for (dt, hondo, sale), r in zip(costilla, radios)], "Bone", 5)

    # El surco que une las runas con la luna.
    def surco(material, medio, sube):
        for lado in (-1, 1):
            filas = []
            for i in range(17):
                t = 0.096 + 0.0420 * i
                w = toon.blade_width(t)
                m = medio * (1 - 0.55 * i / 16) if i < 16 else 0.0002
                cerca, lejos = 0.33 - m / w, 0.33 + m / w
                filas.append([hoja(t, w * cerca, lado * (gordo(t, cerca) - 0.0008)), hoja(t, w * cerca, lado * (gordo(t, cerca) + sube)), hoja(t, w * lejos, lado * (gordo(t, lejos) + sube)), hoja(t, w * lejos, lado * (gordo(t, lejos) - 0.0008))])
            luna.forja(filas, material)
    luna = Pieza("Scythe", "Luna")
    surco("Hole", 0.0044, 0.0005)
    surco(GLOW, 0.0024, 0.0010)
    # La luna llena, hundida en la hoja por los dos lados y apoyada en su cara, que cae hacia el filo.
    t, e = 0.083, 0.90  # Entre la cabeza y la primera runa.
    w = toon.blade_width(t)
    for lado in (-1, 1):
        corazon = hoja(t, w * 0.40, lado * gordo(t, 0.40))
        cae = (hoja(t, w * 0.58, lado * gordo(t, 0.58)) - hoja(t, w * 0.24, lado * gordo(t, 0.24))).normalized()
        a = math.radians(arsenal.BLADE_START + abre * t)
        sigue = Vector((-math.sin(a), 0, math.cos(a)))
        alza = sigue.cross(cae).normalized()
        alza = alza if alza.y * lado > 0 else -alza
        plano = Matrix.Translation(corazon) @ Matrix((sigue, alza.cross(sigue), alza)).transposed().to_4x4()
        luna.lathe(plano @ Vector((0, 0, -0.0060)), alza, [(0, 0.0372 * e), (0.0066, 0.0372 * e), (0.0082, 0.0356 * e), (0.0082, 0.0300 * e), (0, 0.0300 * e)], "Steel", 16)
        luna.lathe(plano @ Vector((0, 0, -0.0060)), alza, [(0, 0.0322 * e), (0.0086, 0.0322 * e), (0.0092, 0.0314 * e), (0.0092, 0.0300 * e), (0, 0.0296 * e)], "Brass", 16)
        luna.lamina(redonda(0.0304 * e, 16), 0.0018, CORE, plano)
        for x, z, r in ((-0.0092, 0.0098, 0.0078), (0.0116, 0.0034, 0.0056), (-0.0030, -0.0132, 0.0066), (0.0094, -0.0150, 0.0038), (-0.0178, -0.0040, 0.0040), (0.0060, 0.0176, 0.0042)):
            luna.lamina([((x + p) * e, (z + q) * e) for p, q in redonda(r, 7, 10)], 0.0023, "VioletWrap", plano)
        # La sombra de la luna que viene: un creciente encendido por su borde.
        fuera = [(0.0296 * math.cos(g), 0.0296 * math.sin(g)) for g in (math.radians(g) for g in range(100, 261, 16))]
        dentro = [(0.0070 + 0.0296 * math.cos(g), 0.0262 * math.sin(g)) for g in (math.radians(g) for g in range(250, 109, -20))]
        luna.lamina([(p * e, q * e) for p, q in fuera + dentro], 0.0026, GLOW, plano)

    # La otra media luna, detrás de la cabeza: la guadaña se vuelve un hacha de dos filos. Sale de la misma cabeza de acero.
    alto = toon.shaft(1.10)
    corazon = alto + Vector((0.020, 0, -0.046))
    contra = Pieza("Scythe", "Contrahoja")
    def creciente(fuera_, corre, dentro_, abertura, grueso, material, tramos=12):
        bm = bmesh.new()
        filas = []
        for i in range(tramos + 1):
            u = -1 + 2 * i / tramos
            a = math.radians(abertura * u)
            p = corazon + Vector((fuera_ * math.cos(a), 0, fuera_ * math.sin(a)))
            q = corazon + Vector((corre + dentro_ * math.cos(a * 1.02), 0, dentro_ * math.sin(a * 1.02)))
            if (p - corazon).length < (q - corazon).length:
                q = p
            y = Vector((0, grueso * (1 - 0.8 * abs(u)), 0))
            filas.append([bm.verts.new(v) for v in (p, q + y, q - y)])
        for a, b in zip(filas, filas[1:]):
            for s in range(3):
                bm.faces.new((a[s], a[(s + 1) % 3], b[(s + 1) % 3], b[s]))
        bmesh.ops.triangulate(bm, faces=bm.faces)
        contra._merge(bm, material)
    creciente(0.1240, -0.0400, 0.1130, 78, 0.0105, "Steel")
    creciente(0.1350, -0.0070, 0.1240, 74, 0.0052, GLOW)
    def cuello(x, medio, arriba, abajo_):
        return [corazon + Vector((x, y, z)) for y, z in ((-medio, abajo_ + 0.006), (-medio, arriba - 0.006), (-medio + 0.004, arriba), (medio - 0.004, arriba), (medio, arriba - 0.006), (medio, abajo_ + 0.006), (medio - 0.004, abajo_), (-medio + 0.004, abajo_))]
    contra.forja([cuello(0.0040, 0.0200, 0.0330, -0.0330), cuello(0.0240, 0.0180, 0.0270, -0.0290), cuello(0.0480, 0.0140, 0.0240, -0.0260), cuello(0.0800, 0.0105, 0.0330, -0.0350)])
    contra.forja([cuello(x, 0.0192 - (x - 0.0100) * 0.07 + s, 0.0330 - (x - 0.0040) * 0.30 + s, -0.0330 + (x - 0.0040) * 0.20 - s) for x, s in ((0.0220, 0.0008), (0.0232, 0.0018), (0.0264, 0.0018), (0.0276, 0.0008))], "Brass")
    for lado in (-1, 1):  # Una brasa por las dos caras del cuello, que se afila hacia la media luna.
        for (x0, medio0), (x1, medio1), tramo, anchos in (((0.0240, 0.0180), (0.0480, 0.0140), (0.0085, 0.0240), (0.0012, 0.0040)),
                                                          ((0.0480, 0.0140), (0.0800, 0.0105), (0.0, 0.0300), (0.0040, 0.0008))):
            baja = (medio1 - medio0) / (x1 - x0)
            cara = Matrix.Translation(corazon + Vector((x0, lado * medio0, 0))) @ Matrix.Rotation(lado * math.atan(baja), 4, "Z") @ costado_x((0, 0, 0), lado)
            contra.vena([(x, -0.0010) for x in tramo], anchos, cara)

    # Las fases: un raíl de acero embutido en el mástil, del lado que se ve, que se ensancha en cinco medallones, de la luna nueva a la llena.
    fases = Pieza("Scythe", "Fases")
    mira = Vector((0.57, -0.82, 0)).normalized()
    def marco_(z):
        sube = (toon.shaft(z + 0.004) - toon.shaft(z - 0.004)).normalized()
        sale = (mira - sube * mira.dot(sube)).normalized()
        return toon.shaft(z), sube.cross(sale), sube, sale
    def carril(filas, techo, material="Steel", fondo=0.0120):
        """Filas (z, medio ancho) a lo largo del mástil."""
        cuerpo_ = []
        for z, medio in filas:
            c, ancho, _, sale = marco_(z)
            canto = min(0.0020, medio * 0.5)
            cuerpo_.append([c + ancho * b + sale * n for b, n in ((-medio, fondo), (-medio, techo - canto), (-medio + canto, techo), (medio - canto, techo), (medio, techo - canto), (medio, fondo))])
        fases.forja(cuerpo_, material)
    def chapa(z, techo):
        c, ancho, sube, sale = marco_(z)
        return Matrix.Translation(c + sale * techo) @ Matrix((ancho, sube, sale)).transposed().to_4x4()
    techo, disco = 0.0240, 0.0186
    lunas = [0.568 + 0.078 * k for k in range(5)]
    filas = [(0.4700, 0.0006), (0.4900, 0.0050), (0.5200, 0.0080), (0.5440, 0.0088)]
    for z in lunas:
        filas += [(z + disco * s, max(0.0088, disco * math.sqrt(max(0.0, 1 - s * s)))) for s in (-0.97, -0.84, -0.60, -0.30, 0.0, 0.30, 0.60, 0.84, 0.97)]
    filas += [(0.9150, 0.0090), (0.9480, 0.0100)]
    carril(filas, techo)
    for k, z in enumerate(lunas):
        plano = chapa(z, techo)
        r = 0.0136
        fases.lathe(plano @ Vector((0, 0, -0.0010)), plano.to_3x3() @ Vector((0, 0, 1)), [(0, r + 0.0016), (0.0018, r + 0.0016), (0.0024, r + 0.0008), (0.0024, r), (0, r - 0.0002)], "Brass", 14)
        fases.lamina(redonda(r + 0.0003, 14), 0.0005, "Hole", plano)
        if k == 0:
            fases.marco(redonda(r * 0.93, 14), 0.0009, 0.0011, GLOW, plano)
        else:
            borde = 1 - 2 * k / 4  # Cuánto se ve: el borde de la sombra es media elipse.
            luz = [(r * 0.92 * math.cos(a), r * 0.92 * math.sin(a)) for a in (math.radians(g) for g in range(-90, 91, 30))]
            sombra = [(r * 0.92 * borde * math.cos(a), r * 0.92 * math.sin(a)) for a in (math.radians(g) for g in range(60, -61, -30))]
            fases.lamina(luz + sombra, 0.0012, GLOW if k < 4 else CORE, plano)
    for a, b in [(0.4800, lunas[0] - disco - 0.0010)] + [(z + disco + 0.0010, y - disco - 0.0010) for z, y in zip(lunas, lunas[1:])] + [(lunas[-1] + disco + 0.0010, 0.9420)]:
        plano = chapa((a + b) / 2, techo)
        medio = (b - a) / 2
        fases.vena([(0, -medio), (0, -medio * 0.3), (0, medio)] if a < 0.5 else [(0, -medio), (0, medio)], [0.0004, 0.0030, 0.0034] if a < 0.5 else [0.0034, 0.0034], plano, GLOW, 0.0010, 0.0010)
    # Entre las manos el mismo raíl sigue, más fino, de anilla a anilla.
    carril([(0.0960, 0.0068), (0.1300, 0.0060), (0.1800, 0.0074), (0.2300, 0.0060), (0.2640, 0.0068)], 0.0222)
    for a, b in ((0.1020, 0.1480), (0.1540, 0.2060), (0.2120, 0.2580)):
        medio = (b - a) / 2
        fases.vena([(0, -medio), (0, 0), (0, medio)], [0.0010, 0.0044, 0.0010], chapa((a + b) / 2, 0.0222), GLOW, 0.0010, 0.0010)


# --------------------------------------------------------------------------- motosierra: sin frenos

def motosierra():
    """
    Un bólido sin frenos: seis escapes que salen de un colector pegado a la tapa y echan fuego violeta, dos bombonas de nitro en su cuna,
    llamas pintadas y un diente de sombra en cada eslabón. El velocímetro va hundido en un salpicadero que crece de la tapa del filtro, con
    las luces de revoluciones en el marco, y el toro es un trofeo clavado en el protector, con los cuernos tendidos por su borde.
    """
    escapes = Pieza("Chainsaw", "Escapes")
    bocas = []
    for lado in (-1, 1):
        # El colector sigue la caída de la tapa.
        filas = []
        for y, z in ((0.2440, 0.0850), (0.2640, 0.0790), (0.2860, 0.0680), (0.3080, 0.0530)):
            filas.append([Vector((lado * x, y, z + b)) for x, b in ((0.0480, -0.0110), (0.0580, -0.0110), (0.0610, -0.0070), (0.0610, 0.0060), (0.0570, 0.0100), (0.0440, 0.0100))])
        escapes.forja(filas)
        for y, z, alto in ((0.2540, 0.0820, 0.1180), (0.2750, 0.0735, 0.1310), (0.2960, 0.0610, 0.1440)):
            camino = [((lado * 0.0500, y, z), 0.0088), ((lado * 0.0690, y, z + 0.0030), 0.0088), ((lado * 0.0800, y, z + 0.0150), 0.0088), ((lado * 0.0840, y - 0.0030, z + 0.0300), 0.0088),
                      ((lado * 0.0860, y - 0.0080, alto), 0.0094)]
            escapes.sweep(camino, "SteelWorn", 8)
            escapes.lathe((lado * 0.0590, y, z + 0.0006), (lado, 0, 0.10), [(0, 0.0128), (0.0040, 0.0128), (0.0054, 0.0108)], "Steel", 6)
            punta, antes = Vector(camino[-1][0]), Vector(camino[-2][0])
            eje = (punta - antes).normalized()
            escapes.lathe(punta - eje * 0.0140, eje, [(0, 0.0094), (0.0016, 0.0112), (0.0130, 0.0122), (0.0150, 0.0122), (0.0150, 0.0092), (0.0060, 0.0092)], "Steel", 8)
            escapes.lathe(punta - eje * 0.0004, eje, [(0, 0.0124), (0.0016, 0.0126), (0.0026, 0.0118), (0.0026, 0.0094), (0, 0.0092)], "Brass", 8)
            escapes.lathe(punta - eje * 0.0060, eje, [(0, 0.0094), (0.0010, 0.0094)], GLOW, 8)
            for t in (0.18, 0.42):
                escapes.lathe(antes.lerp(punta, t), eje, [(0, 0.0092), (0.0006, 0.0098), (0.0024, 0.0098), (0.0030, 0.0092)], GLOW, 8)
            bocas.append((punta + eje * 0.0010, eje, lado, alto - 0.1180))
    for i, (boca, eje, lado, largo) in enumerate(bocas):  # Una pieza por llama: cada una crece desde su boca.
        fuego = Pieza("Chainsaw", f"Fuego{i + 1}", tuple(boca))
        tuerce = Vector((lado * 0.0040, -0.0090, 0.0040))
        alto = 0.0440 + largo * 0.4
        fuego.sweep([(boca, 0.0070), (boca + eje * alto * 0.18, 0.0092), (boca + eje * alto * 0.50 + tuerce * 0.3, 0.0064), (boca + eje * alto + tuerce, 0.0004)], GLOW, 6)
        fuego.sweep([(boca + eje * alto * 0.10 - Vector((0, 0.0046, 0)), 0.0042), (boca + eje * alto * 0.26 - Vector((0, 0.0058, 0)), 0.0050), (boca + eje * alto * 0.58 + tuerce * 0.3 - Vector((0, 0.0026, 0)), 0.0003)], CORE, 5)

    # Llamas de coche trucado: en la espada, en dos colores, y en la tapa, de los escapes hacia atrás.
    pintura = Pieza("Chainsaw", "Llamas")
    grande = [(0.352, -0.016), (0.440, -0.018), (0.505, -0.011), (0.470, -0.006), (0.560, 0.001), (0.626, 0.010), (0.552, 0.011), (0.500, 0.014), (0.590, 0.024), (0.540, 0.027),
              (0.470, 0.026), (0.500, 0.036), (0.440, 0.037), (0.352, 0.038)]
    chica = [(0.352, -0.008), (0.425, -0.010), (0.452, -0.004), (0.430, 0.000), (0.520, 0.006), (0.460, 0.010), (0.440, 0.015), (0.510, 0.021), (0.440, 0.022), (0.420, 0.029), (0.352, 0.030)]
    tapa = [(0.2520, 0.0900), (0.2520, 0.0700), (0.2280, 0.0790), (0.1780, 0.0790), (0.1440, 0.0700), (0.1250, 0.0480), (0.1230, 0.0620), (0.1060, 0.0520), (0.1130, 0.0690), (0.0900, 0.0690), (0.1150, 0.0800), (0.0960, 0.0890), (0.1400, 0.0900)]
    dentro = [(0.2520, 0.0872), (0.2520, 0.0790), (0.2280, 0.0822), (0.1800, 0.0822), (0.1420, 0.0760), (0.1280, 0.0650), (0.1300, 0.0750), (0.1120, 0.0735), (0.1310, 0.0830), (0.1180, 0.0872), (0.1500, 0.0872)]
    for lado in (-1, 1):
        toon.stain(pintura, lado * 0.0056, grande, "VioletWrap")
        toon.stain(pintura, lado * 0.0064, chica, GLOW)
        cara = costado(lado * 0.0047, 0, 0, lado)
        pintura.vena([(0.6300, 0.0120), (0.6700, 0.0120), (0.7250, 0.0120)], [0.0004, 0.0040, 0.0040], cara)
    toon.stain(pintura, -0.0576, tapa, "VioletWrap")
    toon.stain(pintura, -0.0581, dentro, GLOW)
    # Dos colmillos cortos que salen del parachoques, uno a cada lado de la espada.
    for lado, y in ((-1, 0.3330), (1, 0.3500)):
        pintura.lathe((lado * 0.0360, y - 0.0040, -0.0120), (lado * 0.16, 1, 0.02), [(0, 0.0205), (0.0080, 0.0205), (0.0110, 0.0180), (0.0190, 0.0166), (0.0210, 0.0140)], "Steel", 8)
        pintura.lathe((lado * 0.0360 + lado * 0.0026, y + 0.0118, -0.0117), (lado * 0.16, 1, 0.02), [(0, 0.0174), (0.0008, 0.0180), (0.0028, 0.0178), (0.0036, 0.0168)], "Brass", 8)
        pintura.cuerno([((lado * 0.0385, y + 0.0100, -0.0116), 0.0138), ((lado * 0.0460, y + 0.0420, -0.0080), 0.0118), ((lado * 0.0440, y + 0.0760, 0.0040), 0.0084), ((lado * 0.0340, y + 0.1040, 0.0230), 0.0044), ((lado * 0.0260, y + 0.1180, 0.0400), 0.0004)], "Bone", 6)

    # Un diente de sombra en cada eslabón. Todos iguales: la cadena corre un paso y vuelve a empezar.
    paso, eje_z = toon.SAW_PITCH, toon.SAW_Z
    arranca = toon.SAW_NOSE - toon.SAW_RUN * paso
    def diente(pieza, sitio, giro):
        plano = Matrix.Translation(sitio) @ Matrix.Rotation(giro, 4, 'X')
        desde = len(pieza.meshes)
        pieza.profile([(-0.0100, 0.0020), (0.0060, 0.0020), (0.0104, 0.0130), (0.0190, 0.0250), (0.0040, 0.0190), (-0.0060, 0.0110)], 0.0042, GLOW, 0.0)
        pieza.profile([(-0.0070, 0.0020), (0.0040, 0.0020), (0.0074, 0.0130), (0.0108, 0.0186), (0.0036, 0.0158), (-0.0034, 0.0100)], 0.0110, DARK, 0.0)
        pieza.mover(desde, plano)
    alta, baja = Pieza("Chainsaw_ChainTop", "Dientes", (0, arranca, eje_z)), Pieza("Chainsaw_ChainLow", "Dientes", (0, arranca, eje_z))
    punta_ = Pieza("Chainsaw_ChainTip", "Dientes", (0, toon.SAW_NOSE, eje_z))
    for i in range(toon.SAW_RUN):
        diente(alta, (0, arranca + i * paso, eje_z + toon.SAW_RADIUS), 0.0)
        diente(baja, (0, toon.SAW_NOSE - i * paso, eje_z - toon.SAW_RADIUS), math.pi)
    for i in range(4):
        a = math.pi * i / 4
        diente(punta_, (0, toon.SAW_NOSE + toon.SAW_RADIUS * math.sin(a), eje_z + toon.SAW_RADIUS * math.cos(a)), -a)

    # Nitro: dos bombonas medio hundidas en el hombro derecho de la tapa, en una cuna de acero, con su jaula y la manguera al filtro.
    nitro = Pieza("Chainsaw", "Nitro")
    atras, eje = 0.0700, Vector((0, 1, 0))
    ejes = ((0.0605, 0.0655), (0.0560, 0.0985))
    for x, z in ejes:
        pie = Vector((x, atras, z))
        nitro.lathe(pie, eje, [(0, 0.0140), (0.0620, 0.0140)], GLOW, 10)
        nitro.lathe(pie + eje * 0.0610, eje, [(0, 0.0150), (0.0050, 0.0150), (0.0090, 0.0128), (0.0120, 0.0070)], "Steel", 10)
        nitro.lathe(pie + eje * 0.0010, -eje, [(0, 0.0150), (0.0050, 0.0150), (0.0100, 0.0126), (0.0130, 0.0078)], "Steel", 10)
        nitro.lathe(pie - eje * 0.0016, -eje, [(0, 0.0152), (0.0005, 0.0157), (0.0017, 0.0157), (0.0022, 0.0152)], "Brass", 10)
        nitro.lathe(pie - eje * 0.0110, -eje, [(0, 0.0062), (0.0060, 0.0062), (0.0072, 0.0050), (0.0110, 0.0050), (0.0120, 0.0036)], "Brass", 6)
        for a in ronda(5, 18):  # La jaula.
            fuera = Vector((math.cos(a), 0, math.sin(a)))
            nitro.sweep([(pie + fuera * 0.0144, 0.0016), (pie + fuera * 0.0144 + eje * 0.0620, 0.0016)], "Steel", 4)
    (x1, z1), (x2, z2) = ejes
    entre = Vector((x2 - x1, 0, z2 - z1))
    de_lado = Vector((entre.z, 0, -entre.x)).normalized()
    for y in (0.0860, 0.1160):  # Dos abrazaderas, cada una de una sola pieza.
        silueta = []
        for k in range(7):
            a = math.pi * k / 6
            silueta.append(Vector((x1, y, z1)) + de_lado * 0.0176 * math.cos(a) - entre.normalized() * 0.0176 * math.sin(a))
        for k in range(7):
            a = math.pi * k / 6
            silueta.append(Vector((x2, y, z2)) - de_lado * 0.0176 * math.cos(a) + entre.normalized() * 0.0176 * math.sin(a))
        nitro.forja([[p - eje * 0.0030 for p in silueta], [p + eje * 0.0030 for p in silueta]])
    nitro.sweep([((0.0560, 0.1420, 0.0985), 0.0040), ((0.0545, 0.1490, 0.1010), 0.0040), ((0.0480, 0.1520, 0.1060), 0.0040), ((0.0380, 0.1500, 0.1080), 0.0040)], "Rubber", 6)
    nitro.lathe((0.0420, 0.1508, 0.1072), (-1, -0.16, 0.14), [(0, 0.0058), (0.0030, 0.0058)], "Brass", 6)

    # El salpicadero: crece de la tapa del filtro y mira al jugador, con el velocímetro hundido, las luces en el marco y su visera.
    mira = Vector((-0.46, -0.52, 0.72)).normalized()
    centro = Vector((-0.0020, 0.1080, 0.1370))
    arriba = (Vector((0, 0.55, 0.83)) - mira * Vector((0, 0.55, 0.83)).dot(mira)).normalized()
    cara = Matrix.Translation(centro) @ Matrix((arriba.cross(mira), arriba, mira)).transposed().to_4x4()
    reloj = Pieza("Chainsaw", "Reloj")
    vueltas = [2 * math.pi * k / 20 for k in range(20)]
    def suelo(a):
        p, q = math.cos(a), math.sin(a)
        estira = 1 / max(abs(p), abs(q)) ** 0.55  # Entre círculo y cuadrado.
        y = 0.1230 + 0.0330 * q * estira
        return Vector((0.0330 * p * estira, y, 0.1060 - max(0.0, 0.1000 - y) * 0.95))
    def corona(radio, alza):
        return [cara @ Vector((radio * math.cos(a), radio * math.sin(a), alza)) for a in vueltas]
    reloj.forja([[suelo(a) for a in vueltas], corona(0.0392, -0.0130), corona(0.0410, -0.0080), corona(0.0410, -0.0012), corona(0.0398, 0.0)])
    desde = len(reloj.meshes)
    reloj.lathe((0, 0, -0.0010), (0, 0, 1), [(0, 0.0292), (0.0036, 0.0292), (0.0044, 0.0284), (0.0044, 0.0276), (0.0030, 0.0268), (0, 0.0268)], "Brass", 20)
    reloj.lathe((0, 0, -0.0004), (0, 0, 1), [(0, 0.0274), (0.0010, 0.0274)], "Hole", 20)
    for k in range(13):
        a = math.radians(215 - 250 * k / 12)
        gordo = k % 2 == 0
        fila = Matrix.Translation((0, 0, 0.0004)) @ Matrix.Rotation(a - math.pi / 2, 4, 'Z')
        hondo, ancho = (0.0076, 0.0032) if gordo else (0.0048, 0.0019)
        reloj.lamina([(-ancho / 2, 0.0244 - hondo), (ancho / 2, 0.0244 - hondo), (ancho / 2, 0.0244), (-ancho / 2, 0.0244)], 0.0012, GLOW if k >= 7 else "Bone", fila)
    roja = [(0.0258 * math.cos(math.radians(g)), 0.0258 * math.sin(math.radians(g))) for g in range(66, -36, -10)]  # La zona de pasarse.
    reloj.tira(roja, [0.0017] * len(roja), 0.0014, CORE, Matrix.Translation((0, 0, 0.0004)))
    visera = []
    for g in range(14, 167, 8):
        a, t = math.radians(g), math.sin(math.radians((g - 14) * 180 / 152))
        sale = 0.0020 + 0.0100 * min(1.0, 1.6 * t)
        visera.append([Vector((r * math.cos(a), r * math.sin(a), z)) for r, z in ((0.0384, -0.0030), (0.0384, sale - 0.0008), (0.0402, sale), (0.0420, sale - 0.0016), (0.0420, -0.0030))])
    reloj.forja(visera)
    sitios = []
    for k in range(6):
        a = math.radians(160 - 28 * k)
        sitios.append(Vector((0.0338 * math.cos(a), 0.0338 * math.sin(a), 0.0)))
        reloj.lathe(sitios[-1] - Vector((0, 0, 0.0010)), (0, 0, 1), [(0, 0.0046), (0.0016, 0.0046)], "Hole", 8)
    for g in (200, 270, 340):
        a = math.radians(g)
        reloj.lathe((0.0342 * math.cos(a), 0.0342 * math.sin(a), -0.0010), (0, 0, 1), [(0, 0.0030), (0.0018, 0.0030), (0.0026, 0.0020)], "SteelWorn", 6)
    reloj.mover(desde, cara)
    aguja = Pieza("Chainsaw", "Aguja", tuple(cara @ Vector((0, 0, 0.0030))))
    desde = len(aguja.meshes)
    aguja.lamina([(-0.0027, -0.0070), (0.0027, -0.0070), (0.0010, 0.0212), (-0.0010, 0.0212)], 0.0012, CORE, Matrix.Translation((0, 0, 0.0024)) @ Matrix.Rotation(math.radians(-118), 4, 'Z'))
    aguja.lathe((0, 0, 0.0016), (0, 0, 1), [(0, 0.0056), (0.0030, 0.0050), (0.0040, 0.0034)], "Brass", 8)
    aguja.mover(desde, cara)
    for k, punto in enumerate(sitios):
        sitio = cara @ (punto + Vector((0, 0, 0.0010)))
        luz = Pieza("Chainsaw", f"Luz{k + 1}", tuple(sitio))
        desde = len(luz.meshes)
        luz.gem((0, 0, 0), (0.0035, 0.0035, 0.0022), CORE if k > 3 else GLOW)
        luz.mover(desde, Matrix.Translation(sitio) @ cara.to_3x3().to_4x4())

    # El trofeo: el protector es su tabla, forrada de violeta, y los cuernos van tendidos por el borde de arriba.
    medio = Vector((-0.0180, 0.2300, 0.1440))
    tabla = Matrix.Translation(medio) @ Matrix.Rotation(math.radians(-18), 4, 'X')
    atras_ = tabla @ Matrix(((1, 0, 0, 0), (0, 0, -1, -0.0050), (0, 1, 0, 0), (0, 0, 0, 1)))  # La cara que mira al jugador.
    placa = Pieza("Chainsaw", "Trofeo")
    fondo = [(-0.0600, -0.0160), (-0.0560, -0.0200), (0.0560, -0.0200), (0.0600, -0.0160), (0.0600, 0.0210), (-0.0600, 0.0210)]
    placa.marco(fondo, 0.0040, 0.0032, "Steel", atras_)
    placa.lamina(encoge(fondo, 0.0036), 0.0010, "VioletWrap", atras_)
    placa.marco(encoge(fondo, 0.0036), 0.0010, 0.0024, "Brass", atras_)
    desde = len(placa.meshes)
    placa.forja([[Vector((x, y, z)) for y, z in ((-0.0078, 0.0170), (0.0078, 0.0170), (0.0078, 0.0230), (0.0040, 0.0262), (-0.0040, 0.0262), (-0.0078, 0.0230))] for x in (-0.0630, 0.0630)])
    for lado in (-1, 1):
        placa.lathe((lado * 0.0620, 0, 0.0206), (lado, 0, 0), [(0, 0.0086), (0.0008, 0.0092), (0.0026, 0.0092), (0.0036, 0.0078)], "Brass", 8)
    placa.mover(desde, tabla)
    asiento = tabla @ Vector((0, -0.0060, 0.0250))
    toro = Pieza("Chainsaw", "Mascota", tuple(asiento))
    sitio = Matrix.Translation(asiento + Vector((0, -0.0010, 0.0090))) @ en((0, 0, 0), ('Z', 168), ('X', 6))
    toro.calavera(sitio, 0.0290, 0.0, GLOW, None, 1.3)
    desde = len(toro.meshes)
    for x, z, alto in ((-0.0122, 0.0182, 0.0175), (-0.0042, 0.0229, 0.0250), (0.0042, 0.0229, 0.0260), (0.0122, 0.0182, 0.0185)):
        nace = Vector((x, -0.0040, z))
        toro.sweep([(nace, 0.0043), (nace + Vector((x * 0.10, -0.0030, alto * 0.30)), 0.0058), (nace + Vector((x * 0.32 + 0.0014, -0.0070, alto * 0.66)), 0.0034), (nace + Vector((x * 0.30 - 0.0010, -0.0140, alto)), 0.0003)], GLOW, 5)
    toro.gem((0, 0.0212, 0.0112), (0.0032, 0.0026, 0.0050), CORE)
    toro.mover(desde, sitio)
    for lado in (-1, 1):
        def c(x, y, z):
            return asiento + Vector((lado * x, y + 0.0060, z))
        toro.cuerno([(c(0.0120, 0, 0.0090), 0.0104), (c(0.0360, 0.0020, 0.0080), 0.0098), (c(0.0580, 0.0010, 0.0160), 0.0078), (c(0.0690, -0.0050, 0.0390), 0.0048), (c(0.0630, -0.0130, 0.0620), 0.0004)], "Bone", 6)
        toro.lathe(c(0.0180, 0.0005, 0.0088), (lado, 0.08, -0.04), [(0, 0.0108), (0.0012, 0.0118), (0.0070, 0.0116), (0.0082, 0.0104)], "Steel", 7)
        toro.lathe(c(0.0465, 0.0016, 0.0114), (lado, 0, 0.34), [(0, 0.0096), (0.0010, 0.0100), (0.0040, 0.0097), (0.0050, 0.0092)], GLOW, 7)


# --------------------------------------------------------------------------- cuchillo: siete sombras

def cuchillo():
    """
    Siete hojas: la de siempre y las seis sombras que lanza, enfundadas una tras otra en un raíl del lomo, como las plumas de un ala. El
    vaceo de la hoja va encendido y de él salen las grietas que llegan al filo; la cruz es de acero, con las puntas vueltas hacia la hoja, y
    lleva un ojo hundido; y el pomo se abre en un engaste del que asoma la calavera con la cresta en llamas.
    """
    plano = costado(0, 0, 0, 1)
    hoja = Pieza("Knife", "Hoja")
    # El raíl abraza el lomo; en cada muesca encaja una sombra y, cuando se va, queda su brasa.
    def lomo(z, hondo, medio):
        return [Vector((x, y, z)) for x, y in ((-medio, -0.0108), (-medio, -0.0150), (-medio * 0.55, -hondo), (medio * 0.55, -hondo), (medio, -0.0150), (medio, -0.0108))]
    hoja.forja([lomo(-0.0720, 0.0225, 0.0062), lomo(-0.0800, 0.0210, 0.0056), lomo(-0.2250, 0.0198, 0.0046), lomo(-0.2420, 0.0160, 0.0032)])
    muescas = [-0.0860 - k * 0.0262 for k in range(6)]
    largos, anchos = (0.0700, 0.0715, 0.0690, 0.0630, 0.0545, 0.0440), (0.0108, 0.0110, 0.0108, 0.0102, 0.0094, 0.0084)
    a = math.radians(25)
    abajo, sube = Vector((0, -math.sin(a), -math.cos(a))), Vector((0, -math.cos(a), math.sin(a)))
    for k, (z, largo, ancho) in enumerate(zip(muescas, largos, anchos)):
        pie = Vector((0, -0.0176, z))
        suyo = Matrix.Translation(pie) @ Matrix((sube, abajo, Vector((1, 0, 0)))).transposed().to_4x4()
        medio = 0.0056 - 0.0010 * k / 5
        hoja.lathe(pie - abajo * 0.0030, abajo, [(0, medio * 0.70), (0.0020, medio * 1.20), (0.0070, medio * 1.20), (0.0084, medio * 0.98)], "Steel", 6)
        hoja.lathe(pie + abajo * 0.0044, abajo, [(0, medio * 1.26), (0.0012, medio * 1.26)], "Brass", 6)
        hoja.gem(tuple(pie + abajo * 0.0050), (0.0022, 0.0030, 0.0030), GLOW)
        sombra = Pieza("Knife", f"Sombra{k + 1}", tuple(pie + abajo * 0.0020))
        def puesta(alza, hondo):
            return suyo @ Matrix.Translation((0, 0.0030 + hondo, -alza / 2))
        sombra.lamina(hoja_sombra(ancho, largo, 0.15, False), 0.0026, GLOW, puesta(0.0026, -0.0010))
        sombra.lamina(hoja_sombra(ancho - 0.0040, largo * 0.90, 0.15, False), 0.0050, DARK, puesta(0.0050, -0.0016))
        nervio = [(0.15 * largo * t * t, largo * t) for t in (0.06, 0.28, 0.50, 0.70)]
        sombra.tira(nervio, [0.0010, 0.0018, 0.0013, 0.0003], 0.0058, CORE, puesta(0.0058, -0.0010))
    for lado in (-1, 1):
        flanco = costado(lado * 0.0052, 0, 0, lado)
        for k in range(5):
            z = (muescas[k] + muescas[k + 1]) / 2 + 0.0030
            hoja.vena([(-0.0134, z + 0.0052), (-0.0134, z - 0.0052)], [0.0016, 0.0016], costado(lado * (0.0055 - 0.0002 * k), 0, 0, lado), GLOW, 0.0006, 0.0007)
        cara = costado(lado * 0.0029, 0, 0, lado)
        hoja.vena([(-0.0025, -0.0900), (-0.0025, -0.1300), (-0.0025, -0.1900), (-0.0025, -0.2320)], [0.0036, 0.0042, 0.0034, 0.0003], cara, GLOW, 0.0011, 0.0012)
        # Grietas: del vaceo hacia el filo, ninguna igual, con sus ramas.
        piel = costado(lado * 0.0027, 0, 0, lado)
        for y, z, rayos in (
                (-0.0005, -0.1060, (((0, 0), (0.0120, -0.0040), (0.0150, -0.0125), (0.0260, -0.0140), (0.0320, -0.0240), (0.0430, -0.0260)), ((0.0260, -0.0140), (0.0290, -0.0070), (0.0370, -0.0040)))),
                (-0.0005, -0.1390, (((0, 0), (0.0100, -0.0080), (0.0190, -0.0070), (0.0230, -0.0180), (0.0350, -0.0190), (0.0450, -0.0280)), ((0.0230, -0.0180), (0.0200, -0.0260), (0.0270, -0.0340)))),
                (-0.0005, -0.1800, (((0, 0), (0.0150, -0.0020), (0.0180, -0.0110), (0.0300, -0.0100), (0.0460, -0.0200)), ((0.0180, -0.0110), (0.0140, -0.0190), (0.0220, -0.0270), (0.0200, -0.0350)))),
                (-0.0015, -0.2160, (((0, 0), (0.0100, -0.0090), (0.0220, -0.0080), (0.0270, -0.0200), (0.0420, -0.0250)), ((0.0100, -0.0090), (0.0070, -0.0190), (0.0140, -0.0290)))),
                (-0.0025, -0.2300, (((0, 0), (0.0020, -0.0140), (0.0085, -0.0200), (0.0125, -0.0310), (0.0245, -0.0330), (0.0325, -0.0440)), ((0.0125, -0.0310), (0.0085, -0.0410), (0.0135, -0.0510))))):
            for n, rayo in enumerate(rayos):
                gordo = 0.0034 if n == 0 else 0.0024
                hoja.tira([(y + p, z + q) for p, q in rayo], [gordo * (1 - 0.92 * i / (len(rayo) - 1)) for i in range(len(rayo))], 0.0012 - 0.0001 * n, GLOW, piel)
    hoja.canto(toon.KNIFE_EDGE, 0.0034, 0.0088, 0.0050, GLOW, plano)
    hoja.canto(toon.KNIFE_EDGE, -0.0066, 0.0108, 0.0012, CORE, plano)

    # La cruz: forra la de siempre y se alarga en dos gavilanes que se vuelven hacia la hoja, lejos de los dedos.
    guarda = Pieza("Knife", "Guarda")
    def corte(y, medio, arriba, abajo_):
        alto, c = arriba - abajo_, min(medio, (arriba - abajo_) / 2) * 0.42
        return [Vector((x, y, z)) for x, z in ((-medio, abajo_ + c), (-medio, arriba - c), (-medio + c, arriba), (medio - c, arriba), (medio, arriba - c), (medio, abajo_ + c), (medio - c, abajo_), (-medio + c, abajo_))]
    guarda.forja([corte(y, medio, arriba, abajo_) for y, medio, arriba, abajo_ in ((-0.0400, 0.0070, -0.0500, -0.0735), (-0.0300, 0.0088, -0.0488, -0.0742), (-0.0080, 0.0112, -0.0486, -0.0766), (0.0080, 0.0118, -0.0486, -0.0780),
                                                                                (0.0240, 0.0112, -0.0486, -0.0766), (0.0460, 0.0088, -0.0488, -0.0742), (0.0560, 0.0070, -0.0500, -0.0735))])
    for nace, puntos in ((0.0540, ((0.0545, -0.0618), (0.0680, -0.0650), (0.0785, -0.0755), (0.0825, -0.0900), (0.0800, -0.1060))), (-0.0380, ((-0.0385, -0.0618), (-0.0500, -0.0645), (-0.0585, -0.0735), (-0.0615, -0.0860), (-0.0590, -0.1000)))):
        radios = (0.0108, 0.0092, 0.0078, 0.0056, 0.0003)
        guarda.sweep([((0, y, z), r) for (y, z), r in zip(puntos, radios)], "Steel", 4, 0.62)
        (y1, z1), (y2, z2), (y3, z3) = puntos[2:]
        guarda.sweep([((0, y1 + (y2 - y1) * 0.45, z1 + (z2 - z1) * 0.45), 0.0076), ((0, y2, z2), 0.0064), ((0, y3, z3 - 0.0016), 0.0003)], "Brass", 4, 0.66)
        signo = 1 if nace > 0 else -1
        guarda.lathe((0, nace - signo * 0.0010, -0.0618), (0, signo, -0.10), [(0, 0.0096), (0.0010, 0.0112), (0.0030, 0.0112), (0.0040, 0.0096)], "Brass", 8)
    corazon = (0.0080, -0.0628)
    for lado in (-1, 1):
        ojo = costado(lado * 0.0112, corazon[0], corazon[1], lado)
        almendra = [(0.0178, 0), (0.0110, 0.0062), (0.0030, 0.0092), (-0.0060, 0.0084), (-0.0150, 0.0040), (-0.0200, 0), (-0.0150, -0.0040), (-0.0060, -0.0084), (0.0030, -0.0092), (0.0110, -0.0062)]
        guarda.marco(encoge(almendra, -0.0010), 0.0022, 0.0034, "Steel", ojo)
        guarda.marco(encoge(almendra, 0.0012), 0.0010, 0.0028, "Brass", ojo)
        guarda.lamina(encoge(almendra, 0.0016), 0.0014, "Hole", ojo)
        guarda.lamina(encoge(almendra, 0.0034), 0.0021, GLOW, ojo, 0.0005)
        guarda.lamina([(0.0010, 0.0052), (0.0024, 0), (0.0010, -0.0052), (-0.0004, 0)], 0.0027, "Hole", ojo)
        guarda.lamina([(0.0046, 0.0012), (0.0062, 0.0020), (0.0054, 0.0038), (0.0040, 0.0028)], 0.0027, CORE, ojo)
        # La lengüeta que baja por la cara de la hoja y mete la luz en el vaceo.
        lengua = [(-0.0098, -0.0740), (0.0060, -0.0740), (0.0066, -0.0850), (0.0036, -0.0960), (-0.0025, -0.1090), (-0.0086, -0.0960), (-0.0104, -0.0850)]
        cara = costado(lado * 0.0026, 0, 0, lado)
        guarda.junta(lengua, cara, 0.0008, 0.0006)
        guarda.lamina(lengua, 0.0026, "Steel", cara, 0.0008)
        guarda.marco(encoge(lengua, 0.0012), 0.0007, 0.0030, "Brass", cara)
        guarda.tira([(-0.0025, -0.0770), (-0.0025, -0.0900), (-0.0025, -0.1010)], [0.0036, 0.0030, 0.0008], 0.0031, GLOW, cara)

    # El pomo: el acero del mango se abre en un engaste y la calavera sale de dentro.
    pomo = Pieza("Knife", "Pomo")
    def anillo(z, mx, my):
        return [Vector((mx * x, my * y, z)) for x, y in ((1, 0.55), (0.62, 1), (-0.62, 1), (-1, 0.55), (-1, -0.55), (-0.62, -1), (0.62, -1), (1, -0.55))]
    pomo.forja([anillo(0.0560, 0.0140, 0.0208), anillo(0.0590, 0.0148, 0.0216), anillo(0.0700, 0.0148, 0.0216), anillo(0.0780, 0.0172, 0.0218), anillo(0.0830, 0.0196, 0.0222), anillo(0.0860, 0.0186, 0.0212), anillo(0.0846, 0.0160, 0.0186)], "Steel")
    pomo.forja([anillo(0.0808, 0.0191, 0.0224), anillo(0.0818, 0.0199, 0.0231), anillo(0.0838, 0.0202, 0.0230), anillo(0.0848, 0.0196, 0.0222)], "Brass")
    pomo.forja([anillo(0.0840, 0.0172, 0.0198), anillo(0.0852, 0.0172, 0.0198)], DARK)
    pomo.forja([anillo(0.0625, 0.0150, 0.0218), anillo(0.0645, 0.0150, 0.0218)], GLOW)
    sitio = en((0, -0.0010, 0.1040), ('Z', 145), ('X', -4))
    tamano = 0.0245
    pomo.calavera(sitio, tamano, 0.40, GLOW, GLOW, 1.4)
    for k, g in enumerate(ronda(8, 22.5)):  # Las uñas del engaste, que la sujetan.
        fuera = Vector((math.cos(g) * 0.90, math.sin(g), 0))
        pomo.sweep([(fuera * 0.0196 + Vector((0, 0, 0.0820)), 0.0034), (fuera * 0.0206 + Vector((0, 0, 0.0890)), 0.0028), (fuera * 0.0178 + Vector((0, 0, 0.0960)), 0.0004)], "Steel", 4)
    desde = len(pomo.meshes)
    for lado in (-1, 1):
        def c(x, y, z):
            return Vector((lado * x, y, z))
        pomo.cuerno([(c(0.0105, -0.0010, 0.0100), 0.0062), (c(0.0220, 0.0012, 0.0158), 0.0054), (c(0.0288, 0.0002, 0.0275), 0.0039), (c(0.0278, -0.0042, 0.0415), 0.0021), (c(0.0222, -0.0085, 0.0520), 0.0003)])
        pomo.lathe(c(0.0140, -0.0004, 0.0118), (lado, 0.18, 0.50), [(0, 0.0070), (0.0012, 0.0076), (0.0040, 0.0070), (0.0050, 0.0062)], "Steel", 7)
    for grados, alto in ((-56, 0.0155), (-29, 0.0215), (0, 0.0285), (29, 0.0215), (56, 0.0155)):  # La cresta en llamas, de cuerno a cuerno.
        g = math.radians(grados)
        nace = Vector((0.0140 * math.sin(g), -0.0040, 0.0040 + 0.0143 * math.cos(g)))
        echa = Vector((math.sin(g) * 0.72, -0.28, math.cos(g))).normalized()
        dobla = Vector((math.sin(g) * 0.0035 + 0.0020, -0.0040, 0))
        pomo.sweep([(nace, 0.0042), (nace + echa * alto * 0.30, 0.0053), (nace + echa * alto * 0.66 + dobla * 0.5, 0.0032), (nace + echa * alto + dobla, 0.0002)], GLOW, 5)
        pomo.sweep([(nace + Vector((0, 0.0030, 0)), 0.0028), (nace + echa * alto * 0.28 + Vector((0, 0.0032, 0)), 0.0032), (nace + echa * alto * 0.62 + dobla * 0.4 + Vector((0, 0.0015, 0)), 0.0003)], "Rune", 4)
    pomo.mover(desde, sitio)


# --------------------------------------------------------------------------- pistola: chaparrón

def pistola():
    """
    La pistola es la gárgola: el acero de la corredera se ensancha en una gola de la que salen la calavera, que muerde el cañón, y el
    espinazo; las alas nacen de una bisagra en su canto y dan el respingo con cada tiro. De la gola hacia atrás, donde la mano tira de la
    corredera, todo va a ras: la recámara encendida, las estrías, que son la lluvia, y el ojo, hundido en la tapa de atrás. Solo la cola
    asoma un poco: corre medio hundida por el costado izquierdo y acaba en una punta de flecha.
    """
    gargola = Pieza("Pistol_Slide", "Gargola")
    # La gola: la sección de la corredera, que crece hacia la boca.
    def media(y, *puntos):
        return [Vector((x, y, z)) for x, z in puntos] + [Vector((-x, y, z)) for x, z in reversed(puntos)]
    gargola.forja([media(0.1030, (0.0126, 0.0720), (0.0126, 0.0830), (0.0084, 0.0966)), media(0.1200, (0.0130, 0.0705), (0.0134, 0.0846), (0.0096, 0.1004)),
                   media(0.1400, (0.0166, 0.0700), (0.0170, 0.0880), (0.0112, 0.1072)), media(0.1500, (0.0170, 0.0700), (0.0174, 0.0890), (0.0114, 0.1088)),
                   media(0.1560, (0.0150, 0.0712), (0.0152, 0.0872), (0.0098, 0.1060))], "SteelWorn")
    gargola.forja([media(0.1425, (0.0174, 0.0696), (0.0178, 0.0886), (0.0118, 0.1088)), media(0.1450, (0.0178, 0.0694), (0.0182, 0.0890), (0.0121, 0.1096)),
                   media(0.1475, (0.0176, 0.0694), (0.0180, 0.0892), (0.0120, 0.1096))], "Brass")
    tamano = 0.0275
    cabeza = Vector((0, 0.1610, 0.1020))
    gargola.calavera(Matrix.Translation(cabeza) @ Matrix.Diagonal((1.12, 1.25, 0.90, 1)), tamano, 1.0, GLOW, None, 1.3)
    for lado in (-1, 1):
        def c(x, y, z):
            return cabeza + Vector((lado * x, y, z))
        gargola.cuerno([(c(0.0105, -0.0030, 0.0110), 0.0074), (c(0.0185, -0.0120, 0.0215), 0.0064), (c(0.0205, -0.0270, 0.0310), 0.0046), (c(0.0175, -0.0400, 0.0420), 0.0024), (c(0.0130, -0.0470, 0.0530), 0.0003)])
        gargola.lathe(c(0.0130, -0.0055, 0.0140), (lado * 0.62, -0.52, 0.62), [(0, 0.0084), (0.0010, 0.0090), (0.0038, 0.0084), (0.0048, 0.0076)], "Steel", 7)
    for k, grados in enumerate((2, 26, 50, 72)):  # La cresta, de la frente a la nuca; sigue en el espinazo.
        a = math.radians(grados)
        nace = cabeza + Vector((0, -0.0272 * math.sin(a), 0.0030 + 0.0152 * math.cos(a)))
        echa = Vector((0, -math.sin(a) - 0.55, math.cos(a) + 0.10)).normalized()
        alto = (0.0135, 0.0160, 0.0150, 0.0125)[k]
        gargola.esquirla(nace, nace + echa * alto, 0.0042, GLOW, 5, 0.42)
        gargola.esquirla(nace, nace + echa * alto * 0.66, 0.0045, CORE if k in (1, 2) else GLOW, 4, 0.40)
    for y, z, talla in ((0.1355, 0.1062, 0.0108), (0.1250, 0.1024, 0.0098), (0.1150, 0.0996, 0.0088), (0.1060, 0.0974, 0.0078)):
        gargola.vertebra((0, y, z), (0, 1, -0.34 if y > 0.11 else -0.20), (0, -0.30, 1), talla, 0.62)
    for y, z in ((0.1302, 0.1052), (0.1200, 0.1018), (0.1104, 0.0990)):
        gargola.gem((0, y, z), (0.0040, 0.0030, 0.0036), CORE)
    gargola.lathe((0, 0.1690, 0.0830), (0, 1, 0), [(0, 0.0092), (0.0120, 0.0092), (0.0125, 0.0112), (0.0165, 0.0112), (0.0170, 0.0078), (0.0140, 0.0070)], "Brass", 8)
    gargola.lathe((0, 0.1830, 0.0830), (0, 1, 0), [(0, 0.0072), (0.0008, 0.0072)], GLOW, 8)

    # La cola: sale de la gola, corre medio hundida por el costado que ve el jugador, bajo la recámara, y acaba en punta de flecha.
    # El costado de la corredera es recto hasta 0,0831 y de ahí se mete hacia arriba: la flecha va justo sobre esa arista.
    def piel(y, z, sale=0.0):
        return Vector((-0.0127 + max(0.0, z - 0.0831) * 0.370 - sale, y, z))
    nudos = [(0.1215, 0.0768, 0.0039, -0.0008), (0.1105, 0.0763, 0.0038, -0.0007), (0.0990, 0.0760, 0.0036, -0.0008), (0.0880, 0.0761, 0.0035, -0.0009), (0.0775, 0.0767, 0.0033, -0.0009),
             (0.0675, 0.0780, 0.0030, -0.0009), (0.0580, 0.0799, 0.0028, -0.0008), (0.0500, 0.0818, 0.0025, -0.0007), (0.0424, 0.0830, 0.0023, -0.0007)]
    cola = []
    for (y, z, r, sale), (v, w, s, mas) in zip(nudos, nudos[1:]):
        cola += [(piel(y, z, sale), r), (piel(y, z, sale).lerp(piel(v, w, mas), 0.34), r * 0.68), (piel(y, z, sale).lerp(piel(v, w, mas), 0.72), s * 0.72)]
    gargola.sweep(cola + [(piel(*nudos[-1][:2], nudos[-1][3]), nudos[-1][2])], "Bone", 6)
    gargola.lathe(piel(0.1262, 0.0770, -0.0012), (0, -1, -0.082), [(0, 0.0040), (0.0012, 0.0049), (0.0058, 0.0049), (0.0070, 0.0042)], "Steel", 8)  # El casquillo por el que sale.
    gargola.lathe(piel(0.1216, 0.0766, -0.0012), (0, -1, -0.082), [(0, 0.0047), (0.0004, 0.0053), (0.0018, 0.0053), (0.0022, 0.0047)], "Brass", 8)
    def flecha(contorno, alto, material, lomo=0.0, hunde=0.0006):
        """Punta de flecha sobre la arista: cada mitad va en su cara de la corredera, y entre las dos corre un lomo."""
        for lado in (-1, 1):
            borde = [(u, lado * v) for u, v in contorno]
            abajo = [piel(0.0428 - u, 0.0831 + v, -hunde) for u, v in borde]
            arriba = [piel(0.0428 - u, 0.0831 + v, alto + (lomo if abs(v) < 1e-6 else 0.0)) for u, v in borde]
            gargola.forja([abajo, arriba], material)
    flecha([(0.0008, 0), (-0.0012, 0.0028), (-0.0026, 0.0098), (0.0044, 0.0092), (0.0230, 0)], 0.0003, "Hole")
    flecha([(0.0008, 0), (-0.0004, 0.0026), (-0.0015, 0.0089), (0.0041, 0.0083), (0.0213, 0)], 0.0020, "Bone", 0.0006)
    flecha([(0.0030, 0), (0.0023, 0.0066), (0.0048, 0.0062), (0.0173, 0)], 0.0024, "Hole", 0.0006)
    flecha([(0.0038, 0), (0.0033, 0.0056), (0.0051, 0.0053), (0.0157, 0)], 0.0028, GLOW, 0.0013)

    # Las alas: la raíz corre por el canto de la gola, en su bisagra, y las puntas no pasan de donde agarra la mano.
    for lado in (-1, 1):
        def q(x, y, z):
            return Vector((lado * x, y, z))
        delante, atras = q(0.0172, 0.1400, 0.0894), q(0.0142, 0.1085, 0.0846)
        gargola.lathe(atras, delante - atras, [(0, 0.0018), (0.0008, 0.0028), (0.0325, 0.0028), (0.0333, 0.0018)], "Steel", 6)
        for t in (0.16, 0.50, 0.84):
            gargola.lathe(atras.lerp(delante, t - 0.045), delante - atras, [(0, 0.0031), (0.0028, 0.0031)], "Brass", 6)
        alas = Pieza("Pistol_Slide", "AlaIzquierda" if lado < 0 else "AlaDerecha", tuple(atras.lerp(delante, 0.5)))
        codo, muneca = q(0.0290, 0.1440, 0.1040), q(0.0370, 0.1350, 0.1210)
        dedos = [q(0.0610, 0.1160, 0.1320), q(0.0640, 0.1060, 0.1150), q(0.0530, 0.1010, 0.0995), q(0.0350, 0.1000, 0.0895)]
        alas.sweep([(delante, 0.0040), (delante.lerp(codo, 0.55), 0.0030), (codo, 0.0040), (codo.lerp(muneca, 0.5), 0.0026), (muneca, 0.0036)], "Bone", 5)
        alas.sweep([(muneca, 0.0032), (muneca + q(-0.0010, 0.0030, 0.0070), 0.0024), (muneca + q(0.0020, 0.0070, 0.0125), 0.0003)], "Bone", 5)
        for punta in dedos:
            nudillo = muneca.lerp(punta, 0.46) + q(0.0014, 0.0016, 0.0026)
            alas.sweep([(muneca, 0.0026), (muneca.lerp(nudillo, 0.6), 0.0018), (nudillo, 0.0024), (nudillo.lerp(punta, 0.5) + q(0.0004, 0.0004, 0.0006), 0.0014), (punta, 0.0002)], "Bone", 4)
        senos = [a.lerp(b, 0.5).lerp(muneca, 0.24) for a, b in zip(dedos, dedos[1:] + [atras])]
        bordes = [muneca, dedos[0]]
        for seno, b in zip(senos, dedos[1:] + [atras]):
            bordes += [seno, b]
        bordes += [delante, codo]
        # Un abanico desde la muñeca, con su grosor.
        normal = (dedos[0] - muneca).cross(dedos[2] - muneca).normalized() * 0.0007
        bm = bmesh.new()
        dos = [[bm.verts.new(p + normal * s) for p in bordes] for s in (-1, 1)]
        n = len(bordes)
        for cara in dos:
            for i in range(1, n - 1):
                bm.faces.new((cara[0], cara[i], cara[i + 1]))
        for i in range(n):
            j = (i + 1) % n
            bm.faces.new((dos[0][i], dos[0][j], dos[1][j], dos[1][i]))
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        alas._merge(bm, "VioletWrap")
        for seno in senos:  # Las venas van por las aristas del abanico: ahí la piel es recta.
            alas.sweep([(muneca.lerp(seno, 0.16), 0.0013), (muneca.lerp(seno, 0.55), 0.0011), (muneca.lerp(seno, 0.93), 0.0003)], GLOW, 4)

    # La recámara: por la ventana de la corredera se ve la carga, entre costillas de acero.
    recamara = Pieza("Pistol", "Recamara")
    techo = [(-0.0101, 0.0845), (-0.0101, 0.0860), (-0.0080, 0.0939), (-0.0062, 0.0954), (0.0062, 0.0954), (0.0080, 0.0939), (0.0101, 0.0860), (0.0101, 0.0845)]
    recamara.funda(techo, 0.0545, 0.0942, GLOW)
    for k in range(5):
        y = 0.0560 + k * 0.0083
        recamara.funda(techo, y, y + 0.0040, "Steel", 0.0009)

    # Chaparrón en las estrías de la corredera: largas y partidas, todas con la misma inclinación.
    lluvia = Pieza("Pistol_Slide", "Lluvia")
    def raya(lado, y, bajo, alto, medio, material, sale):
        def cara(z):  # El costado es recto hasta 0,083 y luego se mete hacia arriba.
            return 0.0127 - max(0.0, z - 0.0831) * 0.318
        cortes = [bajo, 0.0831, alto] if bajo < 0.0825 < 0.0837 < alto else [bajo, alto]
        filas = []
        for z in cortes:
            corre = (z - bajo) * 0.42
            filas.append([Vector((lado * (cara(z) + s), y + corre + m, z)) for s, m in ((-0.0006, -medio), (-0.0006, medio), (sale, medio), (sale, -medio))])
        lluvia.forja(filas, material)
    for lado in (-1, 1):
        for k in range(6):
            y = -0.0285 + k * 0.0074
            for bajo, alto in (((0.0725, 0.0910),), ((0.0725, 0.0780), (0.0805, 0.0910)))[k % 2]:
                corre = (bajo - 0.0725) * 0.42
                raya(lado, y + corre - 0.0003, bajo - 0.0007, alto + 0.0007, 0.0021, "Hole", 0.0003)
                raya(lado, y + corre, bajo, alto, 0.0013, GLOW, 0.0007)
    arriba = Matrix.Translation((0, 0, 0.0966)) @ Matrix(((0, -1, 0, 0), (1, 0, 0, 0), (0, 0, 1, 0), (0, 0, 0, 1)))
    lluvia.vena([(0.0500, 0), (0.0350, 0), (0.0200, 0), (0.0000, 0)], [0.0030, 0.0024, 0.0018, 0.0003], arriba)
    for lado in (-1, 1):
        lluvia.vena([(0.0500, lado * 0.0050), (0.0400, lado * 0.0050), (0.0280, lado * 0.0050)], [0.0016, 0.0013, 0.0003], arriba)

    # El ojo: la tapa de atrás de la corredera es su párpado. Esa cara se mete hacia delante según sube.
    gota = Pieza("Pistol_Slide", "Gota")
    plano = Matrix.Translation((0, -0.0310, 0.0845)) @ Matrix(((1, 0, 0, 0), (0, 0.242, -0.970, 0), (0, 0.970, 0.242, 0), (0, 0, 0, 1)))
    gota.lamina([(-0.0122, -0.0148), (0.0122, -0.0148), (0.0122, -0.0016), (0.0082, 0.0121), (-0.0082, 0.0121), (-0.0122, -0.0016)], 0.0024, "Steel", plano, 0.0009)
    baja = -0.0016
    gota.marco(escala(GOTA, 1.58, 1.08, baja), 0.0020, 0.0046, "Steel", plano)
    gota.marco(escala(GOTA, 1.28, 0.93, baja), 0.0009, 0.0041, "Brass", plano)
    gota.lamina(escala(GOTA, 1.20, 0.88, baja), 0.0027, "Hole", plano)
    gota.lamina(escala(GOTA, 0.98, 0.78, baja), 0.0036, GLOW, plano, 0.0007)
    for lado in (-1, 1):
        gota.lathe(plano @ Vector((lado * 0.0096, -0.0122, 0.0016)), plano.to_3x3() @ Vector((0, 0, 1)), [(0, 0.0018), (0.0014, 0.0018), (0.0018, 0.0012)], "Brass", 6)
    pupila = Pieza("Pistol_Slide", "Pupila", tuple(plano @ Vector((0, baja, 0))))  # Aparte: el ojo mira a un lado y a otro.
    pupila.lamina([(0, 0.0058 + baja), (0.0014, 0.0008 + baja), (0.0011, -0.0034 + baja), (0, -0.0052 + baja), (-0.0011, -0.0034 + baja), (-0.0014, 0.0008 + baja)], 0.0042, "Hole", plano)
    pupila.lamina([(0.0017, 0.0002 + baja), (0.0027, 0.0013 + baja), (0.0024, 0.0030 + baja), (0.0016, 0.0019 + baja)], 0.0044, CORE, plano)

    # Abajo, tinta en la ranura del raíl, y el talón del cargador.
    for lado in (-1, 1):
        recamara.box((lado * 0.0097, 0.1310, 0.0554), (0.0012, 0.0560, 0.0026), GLOW, 0.0)
    base = Pieza("Pistol_Mag", "Base")
    base.box((0, -0.0050, -0.0592), (0.0296, 0.0600, 0.0090), "Steel", 0.0024, (-7, 0, 0))
    base.box((0, -0.0050, -0.0592), (0.0308, 0.0612, 0.0022), "Brass", 0.0006, (-7, 0, 0))
    for lado in (-1, 1):
        base.box((lado * 0.0150, -0.0050, -0.0618), (0.0008, 0.0340, 0.0018), GLOW, 0.0, (-7, 0, 0))


# --------------------------------------------------------------------------- metralleta: el coro

def metralleta():
    """
    Un coro en su iglesia: sobre el raíl, tres capillas de acero que lo abrazan y, dentro de cada una, una calavera que canta mirando al
    jugador. La voz baja al cajón, a una galería de ventanas encajadas en la chapa, y corre por tres surcos hasta los tubos del órgano, medio
    hundidos en el guardamanos. En la culata, el canto escrito; en la boca, una trompeta.
    """
    cielo, hombro = 0.1321, 0.1186  # Lo alto del raíl y el borde del cajón, donde se apoyan las capillas.
    coro = Pieza("Smg", "Coro")
    bancada = [(-0.0146, 0.1215), (0.0146, 0.1215), (0.0146, 0.1322), (0.0118, 0.1348), (-0.0118, 0.1348), (-0.0146, 0.1322)]
    coro.funda(bancada, 0.0000, 0.1960, "Steel")
    arriba = Matrix.Translation((0, 0, 0.1348)) @ Matrix(((0, -1, 0, 0), (1, 0, 0, 0), (0, 0, 1, 0), (0, 0, 0, 1)))
    coro.vena([(0.0020, 0), (0.0980, 0), (0.1940, 0)], [0.0034] * 3, arriba)
    for i, (y, ancho, alto, tamano, abre) in enumerate(((0.0100, 0.0360, 0.0570, 0.0150, 0.75), (0.0780, 0.0384, 0.0635, 0.0164, 0.55), (0.1480, 0.0408, 0.0700, 0.0178, 0.95))):
        fondo = 0.0330 + 0.0015 * i
        plano = Matrix.Translation((0, y + fondo, hombro + 0.0004)) @ Matrix(((1, 0, 0, 0), (0, 0, -1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))
        delante = plano @ Matrix.Translation((0, 0, fondo))
        arco = ojiva(ancho, alto)
        coro.marco(arco, 0.0026, fondo, "SteelWorn", plano)
        coro.lamina(encoge(arco, 0.0010), 0.0022, "Steel", plano)
        coro.lamina(encoge(arco, 0.0022), 0.0030, DARK, plano)
        coro.marco(encoge(arco, -0.0008), 0.0018, 0.0020, "Brass", delante @ Matrix.Translation((0, 0, -0.0012)))
        coro.marco(encoge(arco, 0.0034), 0.0007, 0.0012, "Hole", delante @ Matrix.Translation((0, 0, -0.0046)))
        # El tejado: una cumbrera y su remate.
        coro.box((0, y + fondo / 2 + 0.0010, hombro + alto + 0.0002), (0.0030, fondo + 0.0010, 0.0036), "Steel", 0.0008)
        coro.lathe((0, y + 0.0010, hombro + alto - 0.0004), (0, 0, 1), [(0, 0.0026), (0.0016, 0.0030), (0.0030, 0.0018), (0.0044, 0.0024), (0.0100, 0.0003)], "Brass", 6)
        # Dos lancetas a cada lado y el zócalo que la sienta en el cajón, por encima de por donde corre la palanca del cerrojo.
        recto = alto - ancho * 0.86
        for lado in (-1, 1):
            pared = costado(lado * ancho / 2, y + fondo / 2, hombro, lado)
            for u in (-0.0074, 0.0074):
                hueco = [(u + a, b + 0.0140) for a, b in ojiva(0.0078, recto - 0.0120)]
                coro.junta(hueco, pared, 0.0008, 0.0005)
                coro.lamina(hueco, 0.0010, GLOW, pared)
            coro.forja([[Vector((lado * (ancho / 2 + s), yy, z)) for yy, z in ((y + 0.0010, hombro + 0.0004), (y + fondo - 0.0010, hombro + 0.0004), (y + fondo - 0.0010, hombro + 0.0090), (y + 0.0010, hombro + 0.0090))] for s in (-0.0030, 0.0)]
                       + [[Vector((lado * (ancho / 2 + 0.0016), yy, z)) for yy, z in ((y + 0.0024, hombro + 0.0020), (y + fondo - 0.0024, hombro + 0.0020), (y + fondo - 0.0024, hombro + 0.0074), (y + 0.0024, hombro + 0.0074))]], "Steel")
        cantor = Pieza("Smg", f"Cantor{i + 1}", (0, y + 0.0150, cielo + 0.0020))
        alza = tamano * (0.80 + 0.42 * abre) + 0.0075
        cantor.lathe((0, y + 0.0165, cielo), (0, 0, 1), [(0, tamano * 0.86), (0.0040, tamano * 0.84), (0.0075, tamano * 0.66), (0.0100, tamano * 0.44)], "VioletWrap", 9)
        cantor.lathe((0, y + 0.0165, cielo + 0.0068), (0, 0, 1), [(0, tamano * 0.70), (0.0010, tamano * 0.76), (0.0026, tamano * 0.70)], "Brass", 9)
        cantor.calavera(en((0, y + 0.0160, cielo + alza), ('Z', 180), ('X', 8)), tamano, abre, GLOW, GLOW, 1.4)
        # El nimbo es el arco encendido del fondo, que la recorta.
        coro.marco(encoge(arco, 0.0046), 0.0015, 0.0040, GLOW, plano)

    # La galería: nueve ventanas a ras de chapa, más altas en medio, con el alféizar y el gablete de latón.
    vidrieras = Pieza("Smg", "Vidrieras")
    pie, paso, medio_y = 0.0896, 0.0120, 0.0380
    altos = (0.0125, 0.0150, 0.0178, 0.0206, 0.0236, 0.0206, 0.0178, 0.0150, 0.0125)
    for lado in (-1, 1):
        cara = costado(lado * 0.0156, 0, 0, lado)
        fuera = []
        for k, alto in enumerate(altos):
            fuera.append((medio_y + (k - 4) * paso, pie + alto))
        borde = [(medio_y - 4.5 * paso - 0.0008, pie - 0.0014), (medio_y + 4.5 * paso + 0.0008, pie - 0.0014), (medio_y + 4.5 * paso + 0.0008, pie + altos[0] + 0.0004)]
        borde += [(medio_y + 0.5 * paso, pie + 0.0225), (medio_y, pie + 0.0262), (medio_y - 0.5 * paso, pie + 0.0225)] + [(medio_y - 4.5 * paso - 0.0008, pie + altos[0] + 0.0004)]
        vidrieras.junta(borde, cara, 0.0007, 0.0004)
        vidrieras.marco(borde, 0.0011, 0.0014, "Brass", cara)
        for k, (y, sube) in enumerate(fuera):
            hueco = [(y + a, pie + b) for a, b in ojiva(0.0088, altos[k])]
            vidrieras.junta(hueco, cara, 0.0007, 0.0006)
            vidrieras.lamina(hueco, 0.0011, CORE if k == 4 else GLOW, cara)
            vidrieras.lamina([(y - 0.0004, pie), (y + 0.0004, pie), (y + 0.0004, pie + altos[k] - 0.0030), (y - 0.0004, pie + altos[k] - 0.0030)], 0.0015, "Steel", cara)
        # Los tres surcos por los que la voz llega al órgano.
        for k, z in enumerate((0.0910, 0.0958, 0.1006)):
            vidrieras.vena([(0.0960 + 0.0040 * k, z), (0.1500, z), (0.2100, z)], [0.0005, 0.0016, 0.0016], cara)

    # El órgano: tres tubos a cada lado, medio hundidos en el guardamanos y en escalera.
    organo = Pieza("Smg", "Organo")
    for lado in (-1, 1):
        x, r = lado * 0.0262, 0.0046
        cara = costado(lado * 0.0256, 0, 0, lado)
        organo.junta([(0.2150, 0.0896), (0.3000, 0.0896), (0.3000, 0.0988), (0.3200, 0.0988), (0.3200, 0.1073), (0.3400, 0.1073), (0.3400, 0.1158), (0.2150, 0.1158)], cara, 0.0, 0.0005)
        for k, z in enumerate((0.0946, 0.1031, 0.1116)):
            fin = 0.2980 + 0.0200 * k
            organo.lathe((x, 0.2140, z), (0, 1, 0), [(0, 0.0014), (0.0160, r), (0.0180, r * 1.16), (0.0210, r * 1.16), (0.0222, r), (fin - 0.2140, r), (fin - 0.2140, r * 0.66), (fin - 0.2160, r * 0.66)], "Brass", 8)
            organo.lathe((x, fin - 0.0030, z), (0, 1, 0), [(0, r * 0.68), (0.0010, r * 0.68)], GLOW, 8)
            # La boca del tubo: el labio y la voz.
            organo.box((x + lado * (r - 0.0009), 0.2480, z), (0.0026, 0.0130, 0.0052), "Hole", 0.0)
            organo.box((x + lado * (r - 0.0006), 0.2472, z), (0.0026, 0.0090, 0.0034), GLOW, 0.0)
        for y in (0.2680, 0.2900):
            organo.box((lado * 0.0266, y, 0.1031), (0.0110, 0.0056, 0.0268), "Steel", 0.0016)
    organo.lathe((0, 0.3620, 0.1020), (0, 1, 0), [(0, 0.0118), (0.0050, 0.0130), (0.0080, 0.0118), (0.0220, 0.0130), (0.0320, 0.0168), (0.0390, 0.0226), (0.0412, 0.0226), (0.0370, 0.0165), (0.0260, 0.0118)], "Brass", 12)
    organo.aro((0, 0.3870, 0.1020), (0, 1, 0), 0.0146, 0.0030, GLOW, 12, 0.0026)

    # El canto escrito en la culata: una banda hundida que sigue la caída del tubo, con las notas encendidas.
    def pauta(y, sube=0.0):
        return (y, 0.1062 + (y + 0.110) * 0.150 + sube)
    for lado in (-1, 1):
        cara = costado(lado * 0.0120, 0, 0, lado)
        vidrieras.tira([pauta(y) for y in (-0.0720, -0.0780, -0.1350, -0.1920, -0.1990)], [0.0006, 0.0056, 0.0056, 0.0050, 0.0006], 0.0006, "Hole", cara)
        for sube in (-0.0021, 0.0021):
            vidrieras.tira([pauta(y, sube) for y in (-0.0780, -0.1350, -0.1930)], [0.0006, 0.0006, 0.0004], 0.0011, "Brass", cara)
        def nota(y, sube, palo, otra=None):
            """Cabeza y palo; con «otra», las dos van unidas por la barra."""
            u, v = pauta(y, sube)
            vidrieras.lamina([(u + a * 0.0015 + b * 0.0004, v + b * 0.0010) for a, b in redonda(1.0, 8)], 0.0013, GLOW, cara)
            vidrieras.lamina([(u + lado * 0.0010, v), (u + lado * 0.0015, v), (u + lado * 0.0015, v + palo), (u + lado * 0.0010, v + palo)], 0.0013, GLOW, cara)
            if otra is not None:
                w = pauta(otra, sube)[1] + palo
                a, b = sorted(((u + lado * 0.0010, v + palo), (otra + lado * 0.0015, w)))
                vidrieras.lamina([a, b, (b[0], b[1] - 0.0009), (a[0], a[1] - 0.0009)], 0.0013, GLOW, cara)
        for y, sube, otra in ((-0.0850, -0.0012, None), (-0.0930, -0.0014, -0.0990), (-0.0990, -0.0014, None), (-0.1080, -0.0008, None), (-0.1160, -0.0012, None), (-0.1240, -0.0014, -0.1300), (-0.1300, -0.0014, None), (-0.1400, -0.0006, None), (-0.1480, -0.0014, -0.1540),
                              (-0.1540, -0.0014, None), (-0.1630, -0.0010, None), (-0.1720, -0.0014, -0.1780), (-0.1780, -0.0014, None), (-0.1870, -0.0008, None)):
            nota(y, sube, 0.0034 if sube < -0.0009 else 0.0028, otra)

    cargador = Pieza("Smg_Mag", "Cargador")
    for lado in (-1, 1):  # Por debajo de la mano.
        cara = costado(lado * 0.0147, 0, 0, lado)
        for y in (0.1520, 0.1640, 0.1760):
            cargador.vena([(y, -0.1420), (y - 0.0018, -0.1210)], [0.0036, 0.0036], cara)
    cargador.box((0, 0.1600, -0.1530), (0.0340, 0.0620, 0.0090), "Steel", 0.0026, (-5, 0, 0))
    cargador.box((0, 0.1600, -0.1530), (0.0352, 0.0632, 0.0022), "Brass", 0.0006, (-5, 0, 0))


TALLER = {"Pistol": pistola, "Smg": metralleta, "Knife": cuchillo, "Chainsaw": motosierra, "Scythe": guadana, "Launcher": lanzagranadas, "Minigun": minigun, "Plague": baculo}


# --------------------------------------------------------------------------- construir y exportar

def registrar_materiales():
    toon.COLORS.update(NUEVOS)
    for nombre in ("Hole", "Paint", "Rust", "Rubber", "Tape", "Blood", "VioletWrap", "Rune") + tuple(NUEVOS):
        if nombre not in arsenal.MATERIAL_NAMES:
            arsenal.MATERIALS[nombre] = (toon.COLORS[nombre], 0.0, 1.0)
            arsenal.MATERIAL_NAMES.append(nombre)


def construir(arma):
    """Las piezas de un arma, aún sin convertir en objetos."""
    Pieza.hechas = []
    TALLER[arma]()
    return Pieza.hechas


def del_reves(objeto):
    """Cuántas de sus formas sueltas tienen las caras hacia dentro (su volumen sale negativo)."""
    bm = bmesh.new()
    bm.from_mesh(objeto.data)
    bmesh.ops.triangulate(bm, faces=bm.faces)
    cuenta, vistos = 0, set()
    for inicio in bm.verts:
        pila, caras = [] if inicio in vistos else [inicio], set()
        while pila:
            vertice = pila.pop()
            if vertice not in vistos:
                vistos.add(vertice)
                caras.update(vertice.link_faces)
                pila.extend(v for cara in vertice.link_faces for v in cara.verts)
        lados = [[v.co - inicio.co for v in cara.verts] for cara in caras]
        cuenta += sum(a.dot(b.cross(c)) for a, b, c in lados) < 0
    bm.free()
    return cuenta


def cuerpo(raiz, arma):
    """El arma de siempre, en reposo y sin manos: solo para que le haga sombra a lo que lleva encima."""
    antes = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=os.path.join(raiz, "Assets", "_Project", "Resources", "Arsenal", arma, MODELOS.get(arma, arma + "Toon") + ".fbx"), use_anim=False)
    bpy.context.view_layer.update()
    fuera = ("_Hand", "Blood", "_Shell", "_Rope")
    return [o for o in bpy.data.objects if o not in antes and o.type == 'MESH' and not any(f in o.name for f in fuera)]


def hornear(objetos, arma, alcance=0.026, rayos=40):
    """
    El hueco libre alrededor de cada vértice (ver create_death_arm.bake_light), contando con el arma y con los demás adornos: al pie de cada
    pieza queda su sombra y se ve de dónde nace. Las que se mueven hacen sombra donde están en reposo.
    """
    vertices, caras = [], []
    for objeto in objetos + arma:
        base = len(vertices)
        vertices += [objeto.matrix_world @ v.co for v in objeto.data.vertices]
        caras += [tuple(base + i for i in cara.vertices) for cara in objeto.data.polygons]
    arbol = BVHTree.FromPolygons(vertices, caras)
    vuelta = math.pi * (3 - math.sqrt(5))
    cupula = []
    for i in range(rayos):
        radio = math.sqrt((i + 0.5) / rayos)
        cupula.append(Vector((radio * math.cos(i * vuelta), radio * math.sin(i * vuelta), math.sqrt(1 - radio * radio))))
    for objeto in objetos:
        malla = objeto.data
        colores = malla.color_attributes[arm.TINT].data
        hecho = {}
        for cara in malla.polygons:  # Por cara y no por vértice: los dos lados de un canto no ven lo mismo.
            giro = cara.normal.to_track_quat('Z', 'Y')
            centro = cara.center
            for esquina in cara.loop_indices:
                v = malla.vertices[malla.loops[esquina].vertex_index].co
                clave = (malla.loops[esquina].vertex_index, tuple(round(n, 2) for n in cara.normal))
                if clave not in hecho:
                    origen = objeto.matrix_world @ (v.lerp(centro, 0.06) + cara.normal * 0.0004)
                    tapado = 0.0
                    for rayo in cupula:
                        lejos = arbol.ray_cast(origen, giro @ rayo, alcance)[3]
                        if lejos is not None:
                            tapado += 1 - 0.6 * lejos / alcance
                    hecho[clave] = 1 - tapado / rayos
                colores[esquina].color = (colores[esquina].color[0], hecho[clave], 0.0, 1.0)


def exportar(raiz, arma, objetos):
    for objeto in objetos:
        if del_reves(objeto):
            raise RuntimeError(f"{objeto.name}: {del_reves(objeto)} formas con las caras hacia dentro; en el juego se verían del revés")
    ruta = os.path.join(raiz, "Assets", "_Project", "Resources", "Arsenal", arma, f"{arma}Prestige.fbx")
    bpy.ops.object.select_all(action='DESELECT')
    for objeto in objetos:
        objeto.select_set(True)
    bpy.ops.export_scene.fbx(
        filepath=ruta, use_selection=True, object_types={'MESH'}, apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y',
        bake_anim=False, use_mesh_modifiers=True, mesh_smooth_type='FACE', colors_type='LINEAR')
    caras = sum(len(p.vertices) - 2 for o in objetos for p in o.data.polygons)
    print(f"PRESTIGIO exportado {arma}/{arma}Prestige.fbx: {len(objetos)} piezas, {caras} triángulos")


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    raiz = argv[0] if argv else os.getcwd()
    armas = argv[1].split(",") if len(argv) > 1 else list(TALLER)
    registrar_materiales()
    for arma in armas:
        arm.reset_scene()
        arsenal.build_materials()
        objetos = [pieza.finish() for pieza in construir(arma)]
        bpy.context.view_layer.update()
        hornear(objetos, cuerpo(PROYECTO, arma))
        exportar(raiz, arma, objetos)


if __name__ == "__main__":
    main()
