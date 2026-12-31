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

Lo común a las ocho: hueso y latón, que en las de siempre solo tienen la guadaña y el báculo, y una brasa violeta
(VioletGlow) en detalles pequeños. Lo demás cuenta lo que hace su habilidad.
"""

import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import create_arsenal as arsenal  # noqa: E402
import create_arsenal_toon as toon  # noqa: E402
import create_death_arm as arm  # noqa: E402

GLOW = "VioletGlow"    # Brasa violeta: late despacio (PrestigeDress).
CORE = "VioletCore"    # El centro de lo que más brilla, casi blanco.
DARK = "VioletSteel"   # Acero ahumado, entre negro y morado.

# De lo que cuelga: el arriba de la pantalla y hacia dónde queda el ojo, en el espacio de cada arma en reposo.
COLGAR = {
    "Knife": ((-0.118, 0.530, 0.840), (-0.601, -0.597, 0.532)), "Pistol": ((0.035, 0.017, 0.999), (-0.339, -0.914, 0.221)),
    "Smg": ((0.000, 0.026, 1.000), (-0.389, -0.892, 0.229)), "Chainsaw": ((0.134, 0.259, 0.957), (-0.585, -0.576, 0.571)),
    "Scythe": ((-0.526, -0.831, 0.181), (0.321, -0.459, -0.828)), "Launcher": ((0.035, 0.035, 0.999), (-0.346, -0.892, 0.289)),
    "Minigun": ((0.104, 0.052, 0.993), (-0.410, -0.792, 0.453)), "Plague": ((0.087, 0.000, 0.996), (-0.440, -0.889, 0.127)),
}

# Una gota, con la punta hacia arriba: la seña de Chaparrón.
GOTA = [(0.0, 0.0125), (0.0036, 0.0050), (0.0060, -0.0010), (0.0052, -0.0060), (0.0, -0.0086), (-0.0052, -0.0060), (-0.0060, -0.0010), (-0.0036, 0.0050)]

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

    def espejo(self, desde):
        """Repite al otro lado (X) lo añadido desde «desde»."""
        for mesh in list(self.meshes[desde:]):
            bm = bmesh.new()
            bm.from_mesh(mesh)
            for v in bm.verts:
                v.co.x = -v.co.x
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
            copia = bpy.data.meshes.new("pieza")
            bm.to_mesh(copia)
            bm.free()
            self.meshes.append(copia)
        return self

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

    def pincho(self, base, punta, radio, material="Brass", lados=5):
        base, punta = Vector(base), Vector(punta)
        return self.lathe(base, punta - base, [(0, radio), ((punta - base).length, 0.0002)], material, lados)

    def cadena(self, puntos, grueso, material="Brass", ancho=0.60):
        """Eslabones por una línea de puntos, uno por tramo, cada uno girado un cuarto de vuelta respecto al anterior."""
        for i, (a, b) in enumerate(zip(puntos, puntos[1:])):
            a, b = Vector(a), Vector(b)
            base = (b - a).to_track_quat('Z', 'Y').to_matrix() @ Matrix.Rotation(math.radians(90 * (i % 2) + 25), 3, 'Z')
            medio, largo = (a + b) / 2, (b - a).length / 2 + grueso * 0.9
            aro = [(medio + base @ Vector((largo * ancho * math.sin(t), 0, largo * math.cos(t))), grueso) for t in ronda(6)]
            self.sweep(aro, material, 4, closed=True)
        return self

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

    def mano(self, pie, sube, fuera, lado, tamano=1.0, garra=1.0, abre=1.0):
        """
        Mano de hueso que sale de «pie» hacia «sube»: antebrazo, palma, cuatro dedos que se cierran contra «fuera» y el pulgar hacia
        «lado». Con garra y abre a 0, los dedos van rectos y juntos.
        """
        pie, sube, fuera, lado, t = Vector(pie), Vector(sube).normalized(), Vector(fuera).normalized(), Vector(lado).normalized(), tamano
        muneca = pie + (fuera * 0.012 + sube * 0.036) * t
        palma = muneca + (fuera * 0.003 + sube * 0.011) * t
        self.sweep([(pie, 0.0046 * t), (pie.lerp(muneca, 0.5), 0.0032 * t), (muneca, 0.0044 * t)], "Bone", 5)
        self.sweep([(muneca, 0.0040 * t), (palma - sube * 0.003 * t, 0.0066 * t), (palma + sube * 0.004 * t, 0.0062 * t)], "Bone", 5, 0.6)
        for ancho, largo in ((-0.0066, 0.012), (-0.0024, 0.016), (0.0024, 0.016), (0.0066, 0.013)):
            raiz = palma + (lado * ancho * 0.8 + sube * 0.003) * t
            medio = raiz + (lado * ancho * 0.7 * abre + fuera * 0.004 * (0.4 + 0.6 * abre) + sube * largo * 0.62) * t
            self.sweep([(raiz, 0.0022 * t), (medio, 0.0021 * t), (medio + (sube * largo * 0.46 - fuera * 0.0050 * garra) * t, 0.0005 * t)], "Bone", 4)
        pulgar = palma + (lado * 0.0070 - sube * 0.002) * t
        self.sweep([(pulgar, 0.0022 * t), (pulgar + (lado * (0.0025 + 0.0045 * abre) + sube * 0.0050) * t, 0.0018 * t), (pulgar + (lado * (0.0020 + 0.0055 * abre) + sube * 0.0115) * t, 0.0005 * t)], "Bone", 4)
        return self

    def voluta(self, centro, radio, desde, vueltas, ancho, grueso, material="Brass", matriz=None):
        """Rizo de filigrana en el plano XY de «matriz»: nace a «radio» de «centro», en el ángulo «desde», y se enrosca hacia él."""
        pasos = max(7, round(abs(vueltas) * 11))
        camino, anchos = [], []
        for k in range(pasos + 1):
            t = k / pasos
            a, r = math.radians(desde) + vueltas * 2 * math.pi * t, radio * (0.16 + 0.84 * (1 - t) ** 0.85)
            camino.append((centro[0] + r * math.cos(a), centro[1] + r * math.sin(a)))
            anchos.append(ancho * (1 - 0.50 * t))
        return self.tira(camino, anchos, grueso, material, matriz)

    def capucha(self, matriz, tamano, tela="VioletWrap", ribete="Brass"):
        """Capucha de monje para una calavera que mira a +Y de «matriz»: abierta por delante, caída sobre los hombros y con el ribete de latón."""
        # Alto, radio, hacia dónde se corre y cuánto se abre por delante (grados a cada lado).
        filas = ((1.34, 0.05, -0.34, 4), (1.12, 0.46, -0.16, 30), (0.76, 0.80, -0.03, 47), (0.26, 0.96, 0.02, 52), (-0.30, 0.94, 0.02, 50), (-0.84, 0.98, 0.0, 40), (-1.22, 1.22, 0.0, 26))
        columnas = 9
        bm = bmesh.new()
        capas = []
        for grueso in (0.0, 0.10):
            capa = []
            for z, r, corre, abre in filas:
                fila = []
                for j in range(columnas):
                    u = -1 + 2 * j / (columnas - 1)
                    a = math.radians((180 - abre) * u)
                    radio = max(r * (1 + 0.10 * abs(u) ** 3) - grueso, 0.01)
                    fila.append(bm.verts.new((radio * 0.90 * math.sin(a), -radio * math.cos(a) + corre, z - grueso * 0.6)))
                capa.append(fila)
            capas.append(capa)
        fuera, dentro = capas
        n = len(filas)
        for capa in capas:
            for i in range(n - 1):
                for j in range(columnas - 1):
                    bm.faces.new((capa[i][j], capa[i][j + 1], capa[i + 1][j + 1], capa[i + 1][j]))
        for i in range(n - 1):
            for j in (0, columnas - 1):
                bm.faces.new((fuera[i][j], fuera[i + 1][j], dentro[i + 1][j], dentro[i][j]))
        for i in (0, n - 1):
            for j in range(columnas - 1):
                bm.faces.new((fuera[i][j], fuera[i][j + 1], dentro[i][j + 1], dentro[i][j]))
        borde = [Vector(fuera[i][0].co) for i in range(n - 1, 0, -1)] + [Vector(fuera[i][columnas - 1].co) for i in range(1, n)]
        bmesh.ops.triangulate(bm, faces=bm.faces)
        final = matriz @ Matrix.Scale(tamano, 4)
        self._merge(bm, tela, final)
        desde = len(self.meshes)
        self.sweep([(p, 0.075) for p in borde], ribete, 4)
        return self.mover(desde, final)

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

    def vela(self, pie, alto, radio, gotas=2):
        """Cirio: platillo de latón, cera chorreada y el pabilo. La llama va aparte, para que tiemble. Devuelve dónde nace."""
        pie = Vector(pie)
        self.lathe(pie, (0, 0, 1), [(0, radio * 1.1), (radio * 0.35, radio * 1.75), (radio * 0.75, radio * 1.75), (radio * 0.80, radio * 1.1)], "Brass", 7)
        self.lathe(pie + Vector((0, 0, radio * 0.4)), (0, 0, 1), [(0, radio), (alto * 0.86, radio * 0.90), (alto, radio * 0.98), (alto - radio * 0.3, radio * 0.62)], "Bone", 7)
        for k in range(gotas):
            a = math.radians(200 + 95 * k)
            borde = pie + Vector((radio * 0.88 * math.cos(a), radio * 0.88 * math.sin(a), alto + radio * 0.3))
            self.sweep([(borde, radio * 0.30), (borde - Vector((0, 0, alto * (0.30 + 0.16 * k))), radio * 0.24), (borde - Vector((0, 0, alto * (0.40 + 0.18 * k))), radio * 0.34), (borde - Vector((0, 0, alto * (0.46 + 0.18 * k))), radio * 0.05)], "Bone", 4)
        return pie + Vector((0, 0, alto + radio * 0.3))

    def llama(self, pie, alto, material=GLOW, dobla=(0, 0, 0)):
        pie, dobla = Vector(pie), Vector(dobla)
        return self.sweep([(pie, alto * 0.10), (pie + Vector((0, 0, alto * 0.24)), alto * 0.20), (pie + Vector((0, 0, alto * 0.55)) + dobla * alto * 0.3, alto * 0.13), (pie + Vector((0, 0, alto)) + dobla * alto, alto * 0.006)], material, 5)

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


def percha(arma, pivote):
    """
    Marco de un colgante de «arma» en su sitio: el arriba de la pantalla es su +Y y mira al jugador por su +Z. Se modela colgando hacia
    -Y y PrestigeDress.cs lo balancea desde ahí (las piezas «Cuelga...»).
    """
    arriba, ojo = (Vector(v) for v in COLGAR[arma])
    arriba.normalize()
    ojo = (ojo - arriba * ojo.dot(arriba)).normalized()
    return Matrix.Translation(pivote) @ Matrix((arriba.cross(ojo), arriba, ojo)).transposed().to_4x4()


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


# --------------------------------------------------------------------------- lanzagranadas: la séptima trompeta

def lanzagranadas():
    """
    La séptima trompeta: la campana, ahora con siete nervios de hueso acabados en púa y sus siete piedras, el tubo en su vuelta y los
    tres pistones, que se hunden al disparar. Encima del cajón, la calavera alada de las lápidas; en el costado, el agujero
    negro que abre cada granada, con su disco, que sobresale, y los siete sellos alrededor, que se van encendiendo.
    """
    eje = toon.BORE_Z
    campana = Pieza("Launcher", "Campana")
    # Larga y abierta poco a poco: el jugador la ve por detrás, y corta parecía un plato.
    perfil = [(0.000, 0.0318), (0.006, 0.0372), (0.014, 0.0372), (0.019, 0.0338), (0.040, 0.0352), (0.058, 0.0388), (0.074, 0.0448), (0.087, 0.0528), (0.097, 0.0622), (0.103, 0.0700),
              (0.1065, 0.0745), (0.1105, 0.0745), (0.1120, 0.0712), (0.101, 0.0600), (0.085, 0.0460), (0.068, 0.0365), (0.052, 0.0335)]
    campana.lathe((0, 0.484, eje), (0, 1, 0), perfil, "Brass", 14)
    campana.aro((0, 0.484 + 0.0745, eje), (0, 1, 0), 0.0480, 0.0050, DARK, 14, 0.0040)
    campana.aro((0, 0.484 + 0.0290, eje), (0, 1, 0), 0.0368, 0.0040, GLOW, 14, 0.0040)
    campana.lathe((0, 0.5355, eje), (0, 1, 0), [(0, 0.0325), (0.0015, 0.0325)], GLOW, 14)
    campana.lathe((0, 0.5370, eje), (0, 1, 0), [(0, 0.0262), (0.0012, 0.0262)], "Hole", 12)
    for k, a in enumerate(ronda(7, 90)):
        mayor = k == 0
        radial = Vector((math.cos(a), 0, math.sin(a)))
        punto = Vector((0, 0.484 + 0.0915, eje)) + radial * 0.0570
        fuera = Vector((math.cos(a), -0.94, math.sin(a))).normalized()
        gema = 0.0125 if mayor else 0.0084
        campana.lathe(punto - fuera * 0.002, fuera, [(0, gema * 1.30), (0.0046, gema * 1.14)], "Brass", 6)
        desde = len(campana.meshes)
        campana.gem((0, 0, 0.003), (gema, gema, 0.0090 if mayor else 0.0070), CORE if mayor else GLOW)
        campana.mover(desde, Matrix.Translation(punto) @ hacia(fuera, math.degrees(a)))
        # Entre piedra y piedra, un nervio de hueso que se aferra a la campana y asoma por el borde.
        b = a + math.pi / 7
        radial = Vector((math.cos(b), 0, math.sin(b)))
        def nervio(y, r):
            return Vector((0, 0.484 + y, eje)) + radial * r
        campana.cuerno([(nervio(0.0220, 0.0350), 0.0042), (nervio(0.0560, 0.0412), 0.0048), (nervio(0.0860, 0.0560), 0.0050), (nervio(0.1010, 0.0740), 0.0044), (nervio(0.0900, 0.0850), 0.0005)])

    # El tubo da la vuelta por el costado izquierdo, por encima de la mano, y los pistones lo cruzan.
    tubo = Pieza("Launcher", "Tubo")
    x, bajo, alto_, atras, delante = -0.0440, 0.1030, 0.1430, 0.2900, 0.4560
    radio = (alto_ - bajo) / 2
    vuelta = []
    for k in range(5):
        a = -math.pi / 2 + math.pi * k / 4
        vuelta.append(((x, delante + radio * math.cos(a), bajo + radio + radio * math.sin(a)), 0.0064))
    for k in range(5):
        a = math.pi / 2 + math.pi * k / 4
        vuelta.append(((x, atras + radio * math.cos(a), bajo + radio + radio * math.sin(a)), 0.0064))
    tubo.sweep(vuelta, "Brass", 6, closed=True)
    tubo.sweep([((x, delante - 0.004, alto_), 0.0064), ((-0.034, delante + 0.026, alto_ - 0.004), 0.0068), ((-0.024, delante + 0.046, eje), 0.0074)], "Brass", 6)
    for y in (0.306, 0.436):  # Abrazaderas al cañón.
        tubo.sweep([((-0.022, y, eje - 0.006), 0.0036), ((x, y, bajo + radio), 0.0036)], "Brass", 5)
        for z in (bajo, alto_):
            tubo.lathe((x, y - 0.0040, z), (0, 1, 0), [(0, 0.0070), (0.0010, 0.0084), (0.0070, 0.0084), (0.0080, 0.0070)], GLOW, 7)
    for y in (0.338, 0.371, 0.404):
        tubo.lathe((x - 0.0010, y, 0.0860), (0, 0, 1), [(0, 0.0040), (0.002, 0.0078), (0.006, 0.0116), (0.068, 0.0116), (0.069, 0.0134), (0.076, 0.0134), (0.078, 0.0094)], "Brass", 8)
        for z in (0.0980, 0.1360):
            tubo.lathe((x - 0.0010, y, z), (0, 0, 1), [(0, 0.0127), (0.005, 0.0127)], DARK, 8)
        for z in (0.1100, 0.1205):  # Troneras: se ve la tinta.
            tubo.lamina(ojiva(0.0084, 0.0094), 0.0030, GLOW, costado(x - 0.0106, y, z, -1))

    for i, y in enumerate((0.338, 0.371, 0.404)):
        piston = Pieza("Launcher", f"Piston{i + 1}", (x - 0.0010, y, 0.1640))
        piston.lathe((x - 0.0010, y, 0.1560), (0, 0, 1), [(0, 0.0042), (0.024, 0.0042)], "SteelWorn", 6)
        piston.lathe((x - 0.0010, y, 0.1785), (0, 0, 1), [(0, 0.0088), (0.0025, 0.0120), (0.0055, 0.0120)], "Brass", 8)
        piston.lathe((x - 0.0010, y, 0.1835), (0, 0, 1), [(0, 0.0096), (0.0040, 0.0074)], GLOW, 8)

    # El agujero negro del cajón: un ojo de buey de latón con la bola negra, su remolino y el disco, que sobresale hacia el jugador.
    y, z, cara = 0.0130, 0.1010, -0.0290
    marco = Pieza("Launcher", "Marco")
    marco.lathe((-0.0250, y, z), (-1, 0, 0), [(0, 0.0445), (0.0070, 0.0445), (0.0095, 0.0425), (0.0095, 0.0335), (0.0060, 0.0325), (0.0055, 0.0)], "Brass", 18)
    marco.lathe((-0.0300, y, z), (-1, 0, 0), [(0, 0.0326), (0.0014, 0.0326)], "Hole", 14)
    sellos = ronda(7, 90)
    for k, a in enumerate(sellos):
        sitio = Vector((-0.0335, y + 0.0386 * math.cos(a), z + 0.0386 * math.sin(a)))
        marco.lathe(sitio, (-1, 0, 0), [(0, 0.0052), (0.0024, 0.0052), (0.0025, 0.0036), (0.0012, 0.0036)], DARK, 8)
        sello = Pieza("Launcher", f"Sello{k + 1}", tuple(sitio - Vector((0.0016, 0, 0))))
        sello.gem(tuple(sitio - Vector((0.0016, 0, 0))), (0.0040, 0.0042, 0.0042), CORE if k == 0 else GLOW)
        b = a + math.pi / 7
        punta = Vector((-0.0290, y + 0.0530 * math.cos(b), z + 0.0530 * math.sin(b)))
        marco.pincho(Vector((-0.0295, y + 0.0430 * math.cos(b), z + 0.0430 * math.sin(b))), punta, 0.0046, "Brass", 4)
    remolino = Pieza("Launcher", "Remolino", (-0.0320, y, z))
    plano = costado(-0.0316, y, z)
    for a in ronda(3):
        camino, anchos = [], []
        for k in range(11):
            t = k / 10
            r = 0.0145 + 0.0165 * t
            b = a + t * math.radians(230)
            camino.append((r * math.cos(b), r * math.sin(b)))
            anchos.append(0.0070 * (1 - t) ** 0.8 + 0.0010)
        remolino.tira(camino, anchos, 0.0016, GLOW, plano)
    remolino.aro((-0.0328, y, z), (1, 0, 0), 0.0162, 0.0030, CORE, 12, 0.0026)
    bola = Pieza("Launcher", "Bola", (-0.0340, y, z))
    bola.lathe((-0.0310, y, z), (-1, 0, 0), [(0, 0.0138), (0.0050, 0.0132), (0.0100, 0.0100), (0.0135, 0.0052), (0.0146, 0.0)], "Hole", 10)
    inclina = Vector((0.30, -0.16, 1)).normalized()
    centro = Vector((-0.0350, y, z))
    disco = Pieza("Launcher", "Disco", tuple(centro))
    base = Matrix.Translation(centro) @ hacia(inclina)
    for desde_, hasta, r, ancho, material in ((0, 74, 0.0250, 0.0056, GLOW), (92, 150, 0.0240, 0.0040, GLOW), (166, 262, 0.0255, 0.0062, GLOW), (280, 344, 0.0244, 0.0044, GLOW), (20, 58, 0.0212, 0.0018, CORE), (186, 244, 0.0214, 0.0018, CORE), (110, 142, 0.0300, 0.0014, CORE), (300, 340, 0.0304, 0.0014, CORE)):
        pasos = max(3, (hasta - desde_) // 14)
        arco = [math.radians(desde_ + (hasta - desde_) * i / pasos) for i in range(pasos + 1)]
        disco.tira([(r * math.cos(b), r * math.sin(b)) for b in arco], [ancho * math.sin(math.pi * (0.12 + 0.76 * i / pasos)) for i in range(pasos + 1)], 0.0018, material, base @ Matrix.Translation((0, 0, -0.0009)))

    # Encima del cajón, la calavera alada mirando al jugador, con las plumas de latón.
    angel = Pieza("Launcher", "Angel")
    cabeza = Vector((0, -0.0380, 0.1830))
    angel.lathe((0, -0.0360, 0.1590), (0, 0, 1), [(0, 0.0180), (0.0040, 0.0190), (0.0070, 0.0150), (0.0110, 0.0100)], "Brass", 8)
    sitio = en(cabeza, ('Z', 172), ('X', 12))
    angel.calavera(sitio, 0.0205, 0.30, GLOW, GLOW, 1.4)
    desde = len(angel.meshes)
    angel.aro((0, -0.0060, 0.0290), (0, 0.35, 1), 0.0180, 0.0026, "Brass", 12, 0.0026)  # El nimbo.
    angel.gem((0, 0.0130, 0.0105), (0.0024, 0.0020, 0.0036), CORE)
    angel.mover(desde, sitio)
    for lado in (-1, 1):
        ala = Pieza("Launcher", "AlaIzquierda" if lado < 0 else "AlaDerecha", (lado * 0.0100, -0.0340, 0.1770))
        def q(x, y, z):
            return Vector((lado * x, y, z))
        cara_ = (0, -1, 0.10)
        for n, (grados, largo, ancho, x) in enumerate(((8, 0.0640, 0.0120, 0.0250), (-6, 0.0600, 0.0120, 0.0230), (-21, 0.0520, 0.0115, 0.0205), (-37, 0.0420, 0.0110, 0.0175), (-54, 0.0320, 0.0100, 0.0145))):
            a = math.radians(grados)
            nace = q(x, -0.0335 - 0.0022 * n, 0.1800 - 0.0022 * n)
            ala.pluma(nace, nace + q(math.cos(a), 0.10, math.sin(a)) * largo, ancho, cara_, "Brass", 0.0020)
        for n, (grados, largo) in enumerate(((14, 0.0300), (-4, 0.0290), (-24, 0.0260), (-44, 0.0210))):  # Las cobertoras, de hueso.
            a = math.radians(grados)
            nace = q(0.0150 + 0.0020 * (3 - n), -0.0385 - 0.0018 * n, 0.1815 - 0.0026 * n)
            ala.pluma(nace, nace + q(math.cos(a), 0.06, math.sin(a)) * largo, 0.0110, cara_, "Bone", 0.0022, None)
        ala.sweep([(q(0.0090, -0.0360, 0.1780), 0.0044), (q(0.0200, -0.0390, 0.1870), 0.0040), (q(0.0330, -0.0390, 0.1880), 0.0032), (q(0.0460, -0.0360, 0.1900), 0.0005)], "Bone", 5)

    # Cantoneras del cajón, con sus remaches, y la filigrana de las esquinas.
    herraje = Pieza("Launcher", "Herrajes")
    for lado in (-1, 1):
        herraje.sweep([((lado * 0.0262, -0.0540, 0.1505), 0.0024), ((lado * 0.0262, 0.0830, 0.1505), 0.0024)], "Brass", 4)
        herraje.sweep([((lado * 0.0262, -0.0540, 0.0510), 0.0024), ((lado * 0.0262, 0.0830, 0.0510), 0.0024)], "Brass", 4)
        for y_ in (-0.0545, 0.0815):
            for z_ in (0.0515, 0.1500):
                herraje.lathe((lado * 0.0255, y_, z_), (lado, 0, 0.35 if z_ > 0.1 else -0.35), [(0, 0.0068), (0.0030, 0.0068), (0.0055, 0.0040)], "Brass", 6)
                herraje.gem((lado * 0.0312, y_, z_ + (0.0020 if z_ > 0.1 else -0.0020)), (0.0026, 0.0030, 0.0030), GLOW)
        plano = costado(lado * 0.0277, 0, 0, lado)
        for u, v, r, desde_, vueltas in ((-0.0420, 0.1370, 0.0098, 20, 1.15), (-0.0420, 0.0650, 0.0098, -20, -1.15), (0.0690, 0.1370, 0.0098, 160, -1.15), (0.0690, 0.0650, 0.0098, 200, 1.15)):
            herraje.voluta((u, v), r, desde_, vueltas, 0.0026, 0.0014, "Brass", plano)
            herraje.lamina([(u + a, v + b) for a, b in redonda(0.0022, 6)], 0.0020, GLOW, plano)
    # En la tapa de atrás, que el jugador tiene delante, un portal: arcos y más arcos hacia dentro, y al fondo una rendija de luz.
    plano = Matrix.Translation((0, -0.0800, 0.0935)) @ Matrix(((1, 0, 0, 0), (0, 0.020, -1, 0), (0, 1, 0.020, 0), (0, 0, 0, 1)))
    portal = ojiva(0.0330, 0.0530)
    herraje.marco(portal, 0.0030, 0.0056, "Brass", plano)
    herraje.lamina(encoge(portal, 0.0015), 0.0010, "Hole", plano)
    for k in range(4):
        herraje.marco(encoge(portal, 0.0037 + 0.0027 * k), 0.0014, 0.0046 - 0.0008 * k, ("Brass", GLOW)[k % 2 == 0], plano)
    herraje.lamina([(-0.0013, 0.0150), (0.0013, 0.0150), (0, 0.0345)], 0.0018, CORE, plano)
    herraje.gem(tuple(plano @ Vector((0, 0.0562, 0.0030))), (0.0036, 0.0030, 0.0046), GLOW)
    for lado in (-1, 1):  # Pináculos a los lados y un peldaño.
        herraje.pincho(plano @ Vector((lado * 0.0190, 0.0300, 0.0020)), plano @ Vector((lado * 0.0190, 0.0470, 0.0020)), 0.0026, "Brass", 4)
        herraje.lamina([(lado * 0.0190 - 0.0018, -0.0010), (lado * 0.0190 + 0.0018, -0.0010), (lado * 0.0190 + 0.0018, 0.0300), (lado * 0.0190 - 0.0018, 0.0300)], 0.0040, "Brass", plano)
    herraje.lamina([(-0.0222, -0.0050), (0.0222, -0.0050), (0.0222, -0.0010), (-0.0222, -0.0010)], 0.0062, "Brass", plano)

    # En el escudo del tambor, estelas: la luz de las estrellas se dobla alrededor del agujero.
    plano = Matrix.Translation((0, 0.0862, toon.CYL_Z)) @ Matrix(((1, 0, 0, 0), (0, 0, -1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))
    herraje.marco(redonda(0.0580, 24), 0.0030, 0.0030, "Brass", plano)
    for desde_, hasta, r, ancho, material in ((128, 166, 0.0520, 0.0024, GLOW), (174, 198, 0.0522, 0.0016, GLOW), (206, 233, 0.0518, 0.0024, GLOW), (139, 157, 0.0474, 0.0015, CORE), (165, 207, 0.0474, 0.0024, GLOW), (215, 227, 0.0474, 0.0015, GLOW),
                                             (144, 180, 0.0428, 0.0021, GLOW), (190, 202, 0.0428, 0.0014, CORE), (209, 221, 0.0428, 0.0018, GLOW), (152, 171, 0.0384, 0.0014, GLOW), (180, 209, 0.0384, 0.0019, GLOW)):
        for espejo in (0, 180):
            pasos = max(3, (hasta - desde_) // 9)
            arco = [math.radians(desde_ + espejo + (hasta - desde_) * i / pasos) for i in range(pasos + 1)]
            herraje.tira([(r * math.cos(b_), r * math.sin(b_)) for b_ in arco], [ancho * math.sin(math.pi * (0.10 + 0.80 * i / pasos)) for i in range(pasos + 1)], 0.0014, material, plano)

    # Tambor: brasa en el fondo de las estrías, aros de latón, un rosetón en cada recámara y garras que lo ciñen por detrás.
    tambor = Pieza("Launcher_Cylinder", "Brasas")
    medio_y = toon.CYL_Y + toon.CYL_LENGTH / 2
    for a in ronda(6, 60):
        radio = toon.CYL_RADIUS + 0.0032
        centro = (radio * math.cos(a), medio_y, toon.CYL_Z + radio * math.sin(a))
        tambor.box(centro, (0.0046, toon.CYL_LENGTH - 0.056, 0.0016), GLOW, 0.0, (0, -math.degrees(a) + 90, 0))
    for a in ronda(6, 30):
        fuera, lado_ = Vector((math.cos(a), 0, math.sin(a))), Vector((-math.sin(a), 0, math.cos(a)))
        plano = Matrix.Translation(Vector((0, medio_y, toon.CYL_Z)) + fuera * 0.0574) @ Matrix((Vector((0, 1, 0)).cross(fuera), Vector((0, 1, 0)), fuera)).transposed().to_4x4()
        tambor.marco([(p, q_ * 1.7) for p, q_ in redonda(0.0128, 10, 18)], 0.0026, 0.0046, "Brass", plano)
        tambor.lamina([(p, q_ * 1.7) for p, q_ in redonda(0.0108, 10, 18)], 0.0026, "Hole", plano)
        tambor.gem(tuple(plano @ Vector((0, 0, 0.0026))), (0.0050, 0.0110, 0.0050), GLOW, (0, -math.degrees(a), 0))
    for avance in (0.004, toon.CYL_LENGTH - 0.013):
        tambor.lathe((0, toon.CYL_Y + avance, toon.CYL_Z), (0, 1, 0), [(0, 0.0605), (0.0015, 0.0622), (0.0075, 0.0622), (0.0090, 0.0605)], "Brass", 12)

    # Un sello de lacre con sus cintas, colgado de la cantonera de atrás.
    pivote = (-0.0310, -0.0545, 0.1500)
    cuelga = Pieza("Launcher", "Cuelga1", pivote)
    base = percha("Launcher", pivote)
    for x_, largo, tela in ((-0.0030, 0.0420, "VioletWrap"), (0.0036, 0.0520, "Cloth")):
        cuelga.lamina([(x_ - 0.0034, 0.0020), (x_ + 0.0034, 0.0020), (x_ + 0.0042, -largo), (x_, -largo + 0.0060), (x_ - 0.0042, -largo - 0.0030)], 0.0010, tela, base @ Matrix.Translation((0, 0, 0.0010 if tela == "Cloth" else 0.0022)) @ Matrix.Rotation(math.radians(5 if x_ > 0 else -6), 4, 'Z'))
    lacre = base @ Matrix.Translation((0, -0.0190, 0.0026))
    cuelga.lamina([(r_ * math.cos(a), r_ * math.sin(a)) for a, r_ in zip(ronda(11), (0.0098, 0.0106, 0.0094, 0.0104, 0.0100, 0.0092, 0.0106, 0.0098, 0.0103, 0.0093, 0.0104))], 0.0034, "VioletWrap", lacre, 0.0010)
    cuelga.marco(redonda(0.0070, 10), 0.0012, 0.0042, GLOW, lacre)
    cuelga.lamina([(-0.0010, -0.0044), (0.0010, -0.0044), (0.0010, 0.0016), (0.0038, 0.0044), (-0.0038, 0.0044), (-0.0010, 0.0016)], 0.0044, CORE, lacre)


# --------------------------------------------------------------------------- minigun: amén

def ventana(pieza, x, y, z, ancho, alto, lado, cristal=GLOW):
    """Ventana gótica en el costado: el cerco de latón sobresale y, hundidos, van el fondo, dos lancetas, el rosetón y los emplomados."""
    plano = costado(x, y, z, lado)
    silueta, recto = ojiva(ancho, alto), alto - ancho * 0.86
    pieza.marco(silueta, ancho * 0.115, 0.0042, "Brass", plano)
    pieza.lamina(encoge(silueta, ancho * 0.05), 0.0010, "Hole", plano)
    for u in (-0.180, 0.180):
        w, sube = ancho * 0.135, recto + ancho * 0.13
        pieza.lamina([(ancho * u - w, ancho * 0.16), (ancho * u + w, ancho * 0.16), (ancho * u + w, sube - w * 1.1), (ancho * u, sube), (ancho * u - w, sube - w * 1.1)], 0.0022, cristal, plano)
    pieza.lamina([(a, recto + ancho * 0.36 + b) for a, b in redonda(ancho * 0.145, 8, 22.5)], 0.0024, CORE, plano)
    for t in (0.34, 0.62):
        pieza.lamina([(-ancho * 0.39, recto * t), (ancho * 0.39, recto * t), (ancho * 0.39, recto * t + 0.0016), (-ancho * 0.39, recto * t + 0.0016)], 0.0031, "Brass", plano)
    pieza.lamina([(-0.0009, ancho * 0.10), (0.0009, ancho * 0.10), (0.0009, recto + ancho * 0.15), (-0.0009, recto + ancho * 0.15)], 0.0031, "Brass", plano)
    pieza.lamina([(-ancho * 0.60, -0.0044), (ancho * 0.60, -0.0044), (ancho * 0.56, 0.0008), (-ancho * 0.56, 0.0008)], 0.0056, "Brass", plano)


def minigun():
    """
    Un altar con cañones. Sobre el cajón rezan dos manos de hueso, con la aureola de latón detrás y otra menor que gira al revés; por el
    borde arden cinco cirios que chorrean cera; en los costados, vidrieras; de un pináculo cuelga el rosario, y en la boca, un
    cristal entre garras de hueso del que sale el láser. Entre los cañones corren bobinas violetas.
    """
    eje = Vector((0, 0, toon.GUN_Z))
    boca = toon.GUN_HUB + 0.030 + toon.GUN_LENGTH

    foco = Pieza("Minigun_Barrels", "Foco")
    foco.esquirla(eje + Vector((0, boca - 0.075, 0)), eje + Vector((0, boca + 0.062, 0)), 0.0175, CORE, 6, 0.50)
    foco.aro(eje + Vector((0, boca - 0.030, 0)), (0, 1, 0), 0.0225, 0.0060, "Brass", 12, 0.0060)
    for k, a in enumerate(ronda(6, 90)):  # Garras: salen de la abrazadera de delante y se cierran sobre el cristal; entre ellas, espolones de latón.
        fuera = Vector((math.cos(a), 0, math.sin(a)))
        def p(r, y):
            return eje + fuera * r + Vector((0, y, 0))
        if k % 2 == 0:
            foco.cuerno([(p(0.045, boca - 0.062), 0.0122), (p(0.068, boca - 0.030), 0.0122), (p(0.070, boca + 0.014), 0.0102), (p(0.050, boca + 0.054), 0.0070), (p(0.018, boca + 0.086), 0.0008)])
            foco.lathe(p(0.044, boca - 0.070), fuera + Vector((0, 0.5, 0)), [(0, 0.0134), (0.010, 0.0134), (0.013, 0.0108)], "Brass", 6)
            foco.gem(tuple(p(0.0745, boca - 0.006)), (0.0060, 0.0100, 0.0060), GLOW, (0, -math.degrees(a), 0))
        else:
            foco.pincho(p(0.044, boca - 0.058), p(0.070, boca - 0.012), 0.0084, "Brass", 5)

    bobinas = Pieza("Minigun_Barrels", "Bobinas")
    bobinas.lathe(eje + Vector((0, toon.GUN_HUB + 0.034, 0)), (0, 1, 0), [(0, 0.0120), (toon.GUN_LENGTH - 0.040, 0.0120)], GLOW, 8)
    for n, y in enumerate((toon.GUN_HUB + 0.115, toon.GUN_HUB + 0.255, toon.GUN_HUB + 0.345)):
        centro = eje + Vector((0, y, 0))
        bobinas.aro(centro, (0, 1, 0), 0.0425, 0.0048, "Brass", 12, 0.0130)
        bobinas.aro(centro, (0, 1, 0), 0.0434, 0.0030, GLOW, 12, 0.0050)
        for a in ronda(6, 30 * n):
            fuera = Vector((math.cos(a), 0, math.sin(a)))
            bobinas.pincho(centro + fuera * 0.0415, centro + fuera * 0.0560 - Vector((0, 0.0060, 0)), 0.0046, "Bone", 4)

    y = 0.3060  # Por delante de la mano izquierda: gira sin tocarla.
    aureola = Pieza("Minigun", "Aureola", tuple(eje + Vector((0, y, 0))))
    aureola.aro(eje + Vector((0, y, 0)), (0, 1, 0), 0.0905, 0.0080, "Brass", 24, 0.0064)
    aureola.aro(eje + Vector((0, y - 0.0005, 0)), (0, 1, 0), 0.0795, 0.0038, GLOW, 24, 0.0054)
    for k, a in enumerate(ronda(24, 90)):
        fuera, lado = Vector((math.cos(a), 0, math.sin(a))), Vector((-math.sin(a), 0, math.cos(a)))
        largo, medio = ((0.0430, 0.0082), (0.0150, 0.0050), (0.0250, 0.0062), (0.0150, 0.0050))[k % 4]
        matriz = Matrix.Translation(eje + Vector((0, y - 0.0022, 0)) + fuera * 0.0885) @ Matrix((lado, fuera, Vector((0, 1, 0)))).transposed().to_4x4()
        aureola.lamina([(-medio, 0), (medio, 0), (0, largo)], 0.0044, "Brass", matriz)
        if k % 4 == 0:
            aureola.lamina([(-medio * 0.42, 0.0040), (medio * 0.42, 0.0040), (0, largo * 0.72)], 0.0060, GLOW, matriz @ Matrix.Translation((0, 0, -0.0008)))
            aureola.gem(tuple(eje + Vector((0, y, 0)) + fuera * 0.0865), (0.0056, 0.0066, 0.0056), CORE, (0, -math.degrees(a), 0))
    for a in ronda(4, 45):  # Los brazos que la sujetan al collar.
        fuera = Vector((math.cos(a), 0, math.sin(a)))
        aureola.sweep([(eje + fuera * 0.049 + Vector((0, 0.246, 0)), 0.0042), (eje + fuera * 0.083 + Vector((0, y, 0)), 0.0036)], "Brass", 5)
    y = 0.4560  # La segunda flota sola más adelante y gira al revés.
    menor = Pieza("Minigun", "Aureola2", tuple(eje + Vector((0, y, 0))))
    menor.aro(eje + Vector((0, y, 0)), (0, 1, 0), 0.0660, 0.0062, "Brass", 18, 0.0056)
    menor.aro(eje + Vector((0, y - 0.0005, 0)), (0, 1, 0), 0.0590, 0.0028, GLOW, 18, 0.0046)
    for k, a in enumerate(ronda(12, 90)):
        fuera, lado = Vector((math.cos(a), 0, math.sin(a))), Vector((-math.sin(a), 0, math.cos(a)))
        matriz = Matrix.Translation(eje + Vector((0, y - 0.0018, 0)) + fuera * 0.0645) @ Matrix((lado, fuera, Vector((0, 1, 0)))).transposed().to_4x4()
        menor.lamina([(-0.0056, 0), (0.0056, 0), (0, 0.0260 if k % 2 == 0 else 0.0130)], 0.0036, "Brass", matriz)

    altar = Pieza("Minigun", "Altar")
    for lado in (-1, 1):
        for y, ancho, alto in ((0.1600, 0.0240, 0.0560), (0.1900, 0.0320, 0.0700), (0.2200, 0.0240, 0.0560), (0.0180, 0.0260, 0.0560), (0.0520, 0.0340, 0.0700), (0.0860, 0.0260, 0.0560)):
            ventana(altar, lado * 0.0455, y, 0.0620, ancho, alto, lado)
        # Pináculos en las esquinas de delante, con su cruz de brotes.
        pie = Vector((lado * 0.0440, 0.2480, 0.1290))
        altar.box(tuple(pie + Vector((0, 0, 0.0080))), (0.0170, 0.0170, 0.0300), "Brass", 0.0022)
        altar.lathe(pie + Vector((0, 0, 0.0230)), (0, 0, 1), [(0, 0.0128), (0.0040, 0.0128), (0.0070, 0.0088), (0.0420, 0.0004)], "Brass", 4)
        for z in (0.0330, 0.0430, 0.0530):
            r = 0.0088 * (0.0650 - z) / 0.0350 + 0.0016
            for a in ronda(4, 45):
                altar.gem((pie.x + r * math.cos(a), pie.y + r * math.sin(a), pie.z + z), (0.0026, 0.0026, 0.0026), "Brass")
        altar.gem(tuple(pie + Vector((0, 0, 0.0690))), (0.0040, 0.0040, 0.0060), GLOW)
        for lejos, mira in (((lado * 0.0086, 0, 0.0080), (lado, 0, 0)), ((0, -0.0086, 0.0080), (0, -1, 0))):
            altar.gem(tuple(pie + Vector(lejos)), (0.0030, 0.0030, 0.0060), GLOW)

    # Las manos que rezan, palma con palma, con los puños de tela y el rosario de cuentas enrollado en las muñecas.
    for lado in (-1, 1):
        altar.mano((lado * 0.0330, 0.2290, 0.1500), (0, 0.09, 1), (-lado, 0, 0), (0, -1, 0), 1.80, 0.0, 0.25)
        altar.sweep([((lado * 0.0400, 0.2270, 0.1400), 0.0165), ((lado * 0.0325, 0.2290, 0.1600), 0.0140), ((lado * 0.0262, 0.2310, 0.1790), 0.0172)], "VioletWrap", 7)
        altar.lathe((lado * 0.0268, 0.2308, 0.1770), (-lado * 0.36, 0.10, 1), [(0, 0.0165), (0.0012, 0.0184), (0.0044, 0.0184), (0.0056, 0.0165)], "Brass", 7)
    for k, a in enumerate(ronda(14)):
        altar.gem((0.0190 * math.cos(a), 0.2350 + 0.0135 * math.sin(a), 0.2130 + 0.0060 * math.sin(a)), (0.0040, 0.0040, 0.0040), GLOW if k % 7 == 3 else "Brass")

    # Los cirios del borde.
    for k, (y, alto) in enumerate(((0.2130, 0.0310), (0.1740, 0.0430), (0.1340, 0.0350), (0.0940, 0.0480), (0.0540, 0.0380))):
        mecha = altar.vela((-0.0395, y, 0.1480), alto, 0.0072)
        altar.lathe(mecha - Vector((0, 0, 0.0030)), (0, 0, 1), [(0, 0.0010), (0.0070, 0.0008)], "Hole", 4)
        llama = Pieza("Minigun", f"Llama{k + 1}", tuple(mecha + Vector((0, 0, 0.0010))))
        llama.llama(mecha + Vector((0, 0, 0.0010)), 0.0270, GLOW, (0.02, -0.10, 0))
        llama.llama(mecha + Vector((-0.0006, -0.0020, 0.0016)), 0.0150, "Rune", (0.02, -0.06, 0))
        for corre, baja, gordo in ((-0.0052, (0.0100, 0.0160, 0.0070)[k % 3], 0.0030), (0.0040, (0.0170, 0.0080, 0.0140)[k % 3], 0.0025)):  # La cera, que rebosa del platillo.
            pie = Vector((-0.0484, y + corre, 0.1520))
            altar.sweep([(pie, gordo * 0.9), (pie - Vector((0, 0, baja * 0.55)), gordo * 0.72), (pie - Vector((0, 0, baja * 0.86)), gordo), (pie - Vector((0, 0, baja + 0.0040)), gordo * 0.15)], "Bone", 5)

    # El rosario, colgado del pináculo.
    pivote = (-0.0530, 0.2420, 0.1400)
    rosario = Pieza("Minigun", "Cuelga1", pivote)
    marco = percha("Minigun", pivote)
    rosario.lathe(marco @ Vector((0, 0.0030, 0)), marco.to_3x3() @ Vector((0, -1, 0)), [(0, 0.0016), (0.0010, 0.0040), (0.0040, 0.0040), (0.0050, 0.0016)], "Brass", 6)
    for k in range(9):
        rosario.gem(tuple(marco @ Vector((0, -0.0070 - 0.0078 * k, 0))), (0.0042, 0.0042, 0.0042), GLOW if k % 4 == 3 else "Bone")
    rosario.sweep([(marco @ Vector((0, 0, 0)), 0.0010), (marco @ Vector((0, -0.0760, 0)), 0.0010)], "Brass", 4)
    rosario.calavera(marco @ Matrix.Translation((0, -0.0880, 0)) @ Matrix(((1, 0, 0, 0), (0, 0, 1, 0), (0, 1, 0, 0), (0, 0, 0, 1))), 0.0115, 0.0, GLOW, None, 1.5, 1)


# --------------------------------------------------------------------------- báculo: los que vuelven

def baculo():
    """
    El rey de los que vuelven: corona con piedras y fuego dentro, los ojos ardiendo y un manto hecho jirones por el que asoman las manos de
    los que se levantan. Dos dedos más, con uñas de latón, cierran la garra sobre el cristal; le dan vueltas cinco ánimas con
    cara, y por fuera, al revés, una nube de esquirlas. De los nudillos cuelgan dos cabezas reducidas.
    """
    inclina = Matrix.Rotation(math.radians(-toon.PLAGUE_TILT), 4, 'X')
    cabeza = toon.PLAGUE_HEAD

    corona = Pieza("Plague", "Corona")
    puntas = 7
    cx, cy, cz = 0.0, -0.0345, cabeza + 0.0490
    rx, ry = 0.0330, 0.0360
    echada = en((cx, cy, cz), ('X', -9))
    bm = bmesh.new()
    lados = puntas * 4
    filas = [[], [], [], []]
    for s in range(lados):
        a = 2 * math.pi * s / lados - math.pi / 2
        pico = (0.0330, 0.0140, 0.0100, 0.0140)[s % 4] + (0.0080 if s == 0 else 0.0)
        abre = 1.0 + (0.20 if s % 4 == 0 else 0.07)
        c, n = math.cos(a), math.sin(a)
        for fila, (mas, z, k) in zip(filas, ((0.0, -0.0050, 1.0), (0.0, pico, abre), (-0.0034, pico * 0.94, abre), (-0.0034, -0.0050, 1.0))):
            fila.append(bm.verts.new(((rx * k + mas) * c, (ry * k + mas) * n, z)))
    for a, b in zip(filas, filas[1:] + filas[:1]):
        for s in range(lados):
            bm.faces.new((a[s], a[(s + 1) % lados], b[(s + 1) % lados], b[s]))
    bmesh.ops.triangulate(bm, faces=bm.faces)
    corona._merge(bm, "Brass", echada)
    desde = len(corona.meshes)
    aro = [(Vector((rx * 1.03 * math.cos(a), ry * 1.03 * math.sin(a), -0.0040)), 0.0030) for a in ronda(16)]
    corona.sweep(aro, "Brass", 4, closed=True)
    for s in range(puntas):
        a = 2 * math.pi * s / puntas - math.pi / 2
        punta = Vector((rx * 1.20 * math.cos(a), ry * 1.20 * math.sin(a), 0.0330 + (0.0080 if s == 0 else 0.0)))
        corona.gem(tuple(punta), (0.0036, 0.0036, 0.0046), "Rune")
        b = a + math.pi / puntas  # El fuego de dentro, una lengua entre pico y pico.
        alto = 0.0400 + 0.0070 * math.sin(s * 2.3)
        nace = Vector((rx * 0.70 * math.cos(b), ry * 0.70 * math.sin(b), -0.0020))
        echa = Vector((0.10 * math.cos(b), 0.10 * math.sin(b) + 0.16, 1))
        corona.sweep([(nace, 0.0056), (nace + echa * alto * 0.28, 0.0080), (nace + echa * alto * 0.62 + Vector((0.0020, 0, 0)), 0.0050), (nace + echa * alto, 0.0004)], GLOW, 5)
        if math.sin(b) < 0.3:
            corona.sweep([(nace + Vector((0, -0.0050, 0)), 0.0036), (nace + echa * alto * 0.26 + Vector((0, -0.0056, 0)), 0.0046), (nace + echa * alto * 0.60 + Vector((0.0010, -0.0024, 0)), 0.0003)], "Rune", 4)
    corona.mover(desde, echada)
    for s in range(puntas):
        a = 2 * math.pi * s / puntas - math.pi / 2
        fuera = Vector((ry * math.cos(a), rx * math.sin(a), 0)).normalized()
        punto = Vector((rx * math.cos(a), ry * math.sin(a), 0.0050 if s else 0.0076)) + fuera * 0.0012
        desde = len(corona.meshes)
        medida = (0.0080, 0.0104, 0.0058) if s == 0 else (0.0046, 0.0060, 0.0040)
        corona.gem((0, 0, 0), medida, CORE if s == 0 else GLOW)
        # De pie sobre la frente: el alto de la piedra, hacia arriba.
        base = Matrix((Vector((0, 0, 1)).cross(fuera), Vector((0, 0, 1)), fuera)).transposed().to_4x4()
        corona.mover(desde, echada @ Matrix.Translation(punto) @ base)
    corona.mover(0, inclina)

    # Los ojos arden: dos llamas que se van hacia atrás.
    for lado in (-1, 1):
        ojo = Vector((lado * 0.0140, -0.0665, cabeza + 0.0310))
        llamas = Pieza("Plague", "OjoIzquierdo" if lado < 0 else "OjoDerecho", tuple(inclina @ ojo))
        llamas.sweep([(ojo, 0.0032), (ojo + Vector((lado * 0.0022, -0.0030, 0.0056)), 0.0052), (ojo + Vector((lado * 0.0075, -0.0020, 0.0140)), 0.0034),
                      (ojo + Vector((lado * 0.0120, 0.0020, 0.0250)), 0.0003)], GLOW, 5)
        llamas.sweep([(ojo + Vector((0, -0.0030, 0.0010)), 0.0022), (ojo + Vector((lado * 0.0020, -0.0060, 0.0056)), 0.0030), (ojo + Vector((lado * 0.0058, -0.0044, 0.0140)), 0.0003)], "Rune", 4)
        llamas.gem(ojo + Vector((0, -0.0022, 0.0010)), (0.0036, 0.0030, 0.0040), CORE)
        llamas.mover(0, inclina)

    # Dos dedos más y, en los cuatro, uñas de latón y un aro en el nudillo.
    dedos = Pieza("Plague", "Dedos")
    def falanges(nudos, gruesos, hueso=True):
        for (a, b), (gordo, fino) in zip(zip(nudos, nudos[1:]), zip(gruesos, gruesos[1:])):
            ultimo = fino < 0.005
            if hueso:
                dedos.sweep([(a, gordo * 0.80), (a.lerp(b, 0.12), gordo), (a.lerp(b, 0.34), gordo * 0.62), (a.lerp(b, 0.72), fino * 0.62 if not ultimo else gordo * 0.50),
                             (a.lerp(b, 0.90), fino * 0.98 if not ultimo else gordo * 0.24), (b, fino * 0.80)], "Bone", 6)
            if ultimo:
                dedos.sweep([(a.lerp(b, 0.36), gordo * 0.74), (a.lerp(b, 0.44), gordo * 0.86), (a.lerp(b, 0.66), gordo * 0.70), (a.lerp(b, 0.96) + Vector((0, 0, 0.0020)), gordo * 0.36), (a.lerp(b, 1.24) - Vector((0, 0, 0.0010)), 0.0006)], "Brass", 6)
                dedos.sweep([(a.lerp(b, 0.30), gordo * 0.70), (a.lerp(b, 0.34), gordo * 0.80), (a.lerp(b, 0.385), gordo * 0.72)], GLOW, 6)
        for medio, gordo in ((nudos[1].lerp(nudos[2], 0.40), gruesos[1] * 0.80), (nudos[2].lerp(nudos[3], 0.40), gruesos[2] * 0.78)):
            tramo = (nudos[2] - nudos[1]) if medio.z < nudos[2].z else (nudos[3] - nudos[2])
            dedos.lathe(medio - tramo.normalized() * 0.0036, tramo, [(0, gordo * 0.86), (0.0012, gordo), (0.0060, gordo), (0.0072, gordo * 0.86)], "Brass", 7)
    for azimut in (-38, 38):
        fuera = Vector((math.sin(math.radians(azimut)), math.cos(math.radians(azimut)), 0))
        falanges([Vector((0, 0.004, cabeza + z)) + fuera * r for r, z in ((0.024, 0.040), (0.076, 0.088), (0.094, 0.176), (0.068, 0.262), (0.022, 0.306))], (0.0170, 0.0165, 0.0155, 0.0132, 0.0015))
    for lado in (-1, 1):  # Los de siempre.
        falanges([Vector((lado * x, 0.004, cabeza + z)) for x, z in ((0.026, 0.030), (0.074, 0.073), (0.092, 0.157), (0.064, 0.235), (0.020, 0.273))], (0.0175, 0.0170, 0.0160, 0.0135, 0.0015), False)
    dedos.mover(0, inclina)

    # Las manos de los que se levantan: salen del capitel y se estiran hacia el cristal.
    alzados = Pieza("Plague", "Alzados")
    for angulo, talla, vuelto in ((8, 1.25, 1), (172, 1.10, -1), (-30, 0.95, 1), (210, 1.05, -1), (42, 1.50, 1), (138, 1.42, -1), (-62, 0.80, 1), (240, 0.74, -1)):
        a = math.radians(angulo)
        fuera = Vector((math.cos(a), math.sin(a), 0))
        alzados.mano(fuera * 0.0260 + Vector((0, 0, cabeza - 0.0300)), (0, 0, 1), fuera, Vector((-math.sin(a), math.cos(a), 0)) * vuelto, talla)
    alzados.mover(0, inclina)

    # El manto: dos capas de tela rota que caen del capitel hacia la mano, sin llegar a ella.
    manto = Pieza("Plague", "Manto")
    for tela, ancho, sube, cae, columnas, fase in (("Cloth", 0.92, 0.0000, 0.0060, 16, 0.0), ("VioletWrap", 1.0, 0.0020, 0.0, 14, 0.7)):
        filas_ = ((0.1130, 0.0225), (0.1080, 0.0262), (0.0960, 0.0290), (0.0800, 0.0345), (0.0640, 0.0405))
        bm = bmesh.new()
        capas = []
        for grueso in (0.0, 0.0018):
            capa = []
            for i, (z, r) in enumerate(filas_ + ((0.0500, 0.0440),)):
                fila = []
                for j in range(columnas):
                    a = 2 * math.pi * j / columnas + fase
                    pliegue = 1 + (0.02 + 0.020 * i) * (1 if j % 2 else -1)
                    baja = (0.0 if i < 5 else (0.0150, 0.0000, 0.0070, -0.0060, 0.0110, 0.0030, 0.0140, -0.0040)[(j * 3 + int(fase * 5)) % 8] - 0.0030) - cae * i / 5
                    fila.append(bm.verts.new(((r * ancho * pliegue - grueso) * math.cos(a), (r * ancho * pliegue - grueso) * math.sin(a), z + sube + baja)))
                capa.append(fila)
            capas.append(capa)
        fuera_, dentro_ = capas
        n = len(fuera_)
        for capa in capas:
            for i in range(n - 1):
                for j in range(columnas):
                    bm.faces.new((capa[i][j], capa[i][(j + 1) % columnas], capa[i + 1][(j + 1) % columnas], capa[i + 1][j]))
        for i in (0, n - 1):
            for j in range(columnas):
                bm.faces.new((fuera_[i][j], fuera_[i][(j + 1) % columnas], dentro_[i][(j + 1) % columnas], dentro_[i][j]))
        bmesh.ops.triangulate(bm, faces=bm.faces)
        manto._merge(bm, tela)
    manto.lathe((0, 0, 0.1080), (0, 0, 1), [(0, 0.0250), (0.0016, 0.0282), (0.0060, 0.0282), (0.0076, 0.0250)], "Brass", 10)
    for a in ronda(5, -90):  # El broche y las tachuelas del cuello.
        fuera = Vector((math.cos(a), math.sin(a), 0))
        manto.gem(tuple(fuera * 0.0280 + Vector((0, 0, 0.1118))), (0.0044, 0.0044, 0.0052) if math.sin(a) < -0.9 else (0.0030, 0.0030, 0.0034), CORE if math.sin(a) < -0.9 else GLOW)
    manto.mover(0, inclina)

    # Ánimas: cinco cabezas que dan vueltas al cristal, cada una con su cola.
    centro = Vector((0, 0.004, toon.PLAGUE_CRYSTAL))
    animas = Pieza("Plague", "Animas", inclina @ centro)
    for k, a in enumerate(ronda(5, 20)):
        radio, alza, camino = 0.0570, (0.0180, -0.0160, 0.0040, 0.0260, -0.0280)[k], []
        for i in range(6):
            b = a - i * 0.19 - 0.10
            camino.append((centro + Vector((radio * math.cos(b), radio * math.sin(b), alza - 0.0024 * i + 0.0040 * math.sin(i * 1.9))), (0.0056, 0.0062, 0.0046, 0.0031, 0.0016, 0.0002)[i]))
        animas.sweep(camino, GLOW, 5)
        sigue, sale = Vector((-math.sin(a), math.cos(a), 0)), Vector((math.cos(a), math.sin(a), 0))
        cara = (sigue * 0.62 + sale * 0.78).normalized()  # Miran hacia delante y algo hacia fuera.
        animas.calavera(Matrix.Translation(centro + sale * radio + Vector((0, 0, alza))) @ Matrix((cara.cross(Vector((0, 0, 1))), cara, Vector((0, 0, 1)))).transposed().to_4x4(), 0.0092, 0.9, CORE, None, 1.3, 1, "Rune")
    animas.mover(0, inclina)

    # Por fuera de la garra, esquirlas que giran al revés.
    esquirlas = Pieza("Plague", "Esquirlas", inclina @ centro)
    for k, a in enumerate(ronda(11, 5)):
        lejos, alto, largo = 0.1150 + 0.0070 * math.sin(k * 2.1), 0.0340 * math.sin(k * 1.7 + 0.6) - 0.0100, 0.0190 + 0.0080 * math.sin(k * 3.1)
        medio = centro + Vector((lejos * math.cos(a), lejos * math.sin(a), alto))
        eje = Vector((-0.45 * math.sin(a), 0.45 * math.cos(a), 1)).normalized()
        esquirlas.esquirla(medio - eje * largo * 0.4, medio + eje * largo * 0.6, 0.0052 if k % 3 else 0.0070, GLOW if k % 3 else "Rune", 5, 0.46)
    esquirlas.mover(0, inclina)

    # Las cabezas reducidas, colgadas de los nudillos de los dedos de siempre.
    for n, lado in enumerate((-1, 1)):
        pivote = inclina @ Vector((lado * 0.0800, 0.004, cabeza + 0.0640))
        cuelga = Pieza("Plague", f"Cuelga{n + 1}", tuple(pivote))
        marco = percha("Plague", pivote)
        eslabones = 4 if lado > 0 else 3
        cuelga.cadena([marco @ Vector((0, 0.0060 - 0.0095 * k, 0)) for k in range(eslabones + 1)], 0.0014)
        cae = 0.0095 * eslabones - 0.0060
        cuelga.lathe(marco @ Vector((0, -cae + 0.0010, 0)), marco.to_3x3() @ Vector((0, -1, 0)), [(0, 0.0020), (0.0020, 0.0058), (0.0050, 0.0066)], "Brass", 6)
        cuelga.calavera(marco @ Matrix.Translation((0, -cae - 0.0150, 0)) @ Matrix.Rotation(math.radians(lado * -14), 4, 'Y') @ Matrix(((1, 0, 0, 0), (0, 0, 1, 0), (0, 1, 0, 0), (0, 0, 0, 1))), 0.0150, 0.7, GLOW, GLOW, 1.4, 1)
        for x in (-0.0050, 0.0010, 0.0060):  # La barba, tres cintas.
            cuelga.lamina([(x - 0.0020, 0), (x + 0.0020, 0), (x + 0.0012, -0.0150 - x * 0.6), (x, -0.0190 - x * 0.6), (x - 0.0014, -0.0140 - x * 0.6)], 0.0012, "VioletWrap", marco @ Matrix.Translation((0, -cae - 0.0270, 0.0010)))


# --------------------------------------------------------------------------- guadaña: luna llena

def guadana():
    """
    La luna en un esqueleto: por el lomo de la hoja corre un espinazo con sus costillas agarradas al acero; el filo violeta sobresale
    del de siempre y dibuja la onda que lanza. La luna llena con su cuerno de latón en el arranque de la hoja, otra media luna detrás de la
    cabeza, las fases y una zarza por el mástil, y colgando de él un jirón de mortaja y un creciente.
    """
    raiz = toon.blade_root()
    radio, abre = arsenal.BLADE_RADIUS, arsenal.BLADE_SWEEP
    primero = math.radians(arsenal.BLADE_START)
    centro = raiz + Vector((-radio * math.cos(primero), 0, -radio * math.sin(primero)))

    def hoja(t, hondo, y=0.0):
        a = math.radians(arsenal.BLADE_START + abre * t)
        return centro + Vector(((radio - hondo) * math.cos(a), y, (radio - hondo) * math.sin(a)))

    def filo(material, desde_, hasta, grueso):
        """Banda a lo largo del filo: de «desde_» del ancho de la hoja a «hasta» veces lo que sobresale."""
        bm = bmesh.new()
        filas = []
        tramos = 16
        for i in range(tramos + 1):
            t = 0.045 + 0.945 * i / tramos
            w = toon.blade_width(t)
            gordo = 0.0115 * (1 - 0.75 * t) * 0.62
            sale = 0.0230 * math.sin(math.pi * min(1.0, i / tramos * 0.94 + 0.03)) ** 0.8
            dentro = w * desde_ if desde_ < 1 else w + sale * (desde_ - 1)
            fuera = w + sale * hasta
            medio = max(gordo * (1 - (dentro / w - 0.60) / 0.40), 0.0) + grueso if dentro < w else grueso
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

    # El espinazo, montado sobre el lomo y, de vértebra sí y vértebra no, un par de costillas que abrazan la hoja.
    espinazo = Pieza("Scythe", "Espinazo")
    cuantas, salto = 13, 0.0620
    for k in range(cuantas):
        t = 0.070 + salto * k
        a = math.radians(arsenal.BLADE_START + abre * t)
        fuera, sigue = Vector((math.cos(a), 0, math.sin(a))), Vector((-math.sin(a), 0, math.cos(a)))
        talla = 0.0460 * (1 - 0.60 * k / (cuantas - 1))
        espinazo.vertebra(hoja(t, -talla * 0.36), -sigue, fuera, talla, 0.95 if k % 2 == 0 else 0.45)
        if k < cuantas - 1:
            espinazo.gem(tuple(hoja(t + salto / 2, -talla * 0.34)), (talla * 0.30, talla * 0.40, talla * 0.30), GLOW, (0, -math.degrees(a), 0))
        if k % 2 == 0 and k < cuantas - 1:
            w, gordo = toon.blade_width(t + 0.02), 0.0115 * (1 - 0.75 * t)
            for lado in (-1, 1):
                costilla = [(0.000, -0.06, 1.90), (0.004, 0.12, 2.00), (0.012, 0.30, 1.50), (0.026, 0.46, 1.15), (0.046, 0.58, 0.85)]
                espinazo.sweep([(hoja(t + dt, w * hondo, lado * gordo * sale), talla * r) for (dt, hondo, sale), r in zip(costilla, (0.165, 0.160, 0.140, 0.100, 0.010))], "Bone", 5)

    # La luna llena, por los dos lados, abrazada por un cuerno de latón y rodeada de estrellas.
    luna = Pieza("Scythe", "Luna")
    sitio = hoja(0.085, toon.blade_width(0.085) * 0.46)
    for lado in (-1, 1):
        plano = Matrix(((1, 0, 0, sitio.x), (0, 0, lado, 0), (0, 1, 0, sitio.z), (0, 0, 0, 1)))
        luna.lamina(redonda(0.0430, 14), 0.0175, CORE, plano, 0.0024)
        for x, z, r in ((-0.0130, 0.0140, 0.0108), (0.0160, 0.0044, 0.0078), (-0.0044, -0.0184, 0.0092), (0.0130, -0.0205, 0.0052), (-0.0248, -0.0054, 0.0056)):
            luna.lamina([(x + a, z + b) for a, b in redonda(r, 7, 10)], 0.0182, "VioletWrap", plano)
        # Cuerno: entre un círculo y otro más pequeño corrido hacia un lado.
        fuera = [(0.0590 * math.cos(a), 0.0590 * math.sin(a)) for a in (math.radians(g) for g in range(35, 326, 18))]
        dentro = [(0.0092 + 0.0478 * math.cos(a), 0.0478 * math.sin(a)) for a in (math.radians(g) for g in range(318, 41, -18))]
        luna.lamina(fuera + dentro, 0.0205, "Brass", plano, 0.0020)
        for grados in range(80, 281, 40):  # Remaches de brasa por el lomo del cuerno.
            a = math.radians(grados)
            luna.gem(tuple(plano @ Vector((0.0528 * math.cos(a), 0.0528 * math.sin(a), 0.0205))), (0.0034, 0.0030, 0.0034), GLOW)
        for grados, lejos, talla in ((158, 0.0800, 0.0120), (196, 0.0920, 0.0085), (232, 0.0790, 0.0100)):
            a = math.radians(grados)
            x, z = lejos * math.cos(a), lejos * math.sin(a)
            estrella = [(x + (talla if n % 2 == 0 else talla * 0.26) * math.cos(b), z + (talla if n % 2 == 0 else talla * 0.26) * math.sin(b)) for n, b in enumerate(ronda(8, 90))]
            luna.lamina(estrella, 0.0138, CORE, plano)

    # La otra media luna, detrás de la cabeza: la guadaña se vuelve un hacha de dos filos, con púas de hueso.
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
    contra.box(tuple(corazon + Vector((0.046, 0, -0.002))), (0.066, 0.0230, 0.0300), "Steel", 0.0060)
    for x in (0.030, 0.062):
        contra.box(tuple(corazon + Vector((x, 0, -0.002))), (0.0080, 0.0280, 0.0360), "Brass", 0.0030)
    for grados in (-52, -26, 0, 26, 52):
        a = math.radians(grados)
        eje = Vector((math.cos(a), 0, math.sin(a)))
        for lado in (-1, 1):
            contra.cuerno([(corazon + eje * 0.0640 + Vector((0, lado * 0.0080, 0)), 0.0052), (corazon + eje * 0.0860 + Vector((0, lado * 0.0125, 0)), 0.0046), (corazon + eje * 0.1060 + Vector((0, lado * 0.0070, 0)), 0.0005)])
    # Nimbo de la calavera: un creciente tumbado tras los cuernos.
    for k, a in enumerate(math.radians(g) for g in range(20, 161, 20)):
        fuera = Vector((math.cos(a), 0, math.sin(a)))
        pie = alto + Vector((0.002, 0.004, 0.018))
        contra.pincho(pie + fuera * 0.0580, pie + fuera * (0.1040 if k % 2 else 0.0860), 0.0052, "Brass", 4)
    contra.sweep([(alto + Vector((0.002 + 0.0600 * math.cos(a), 0.004, 0.018 + 0.0600 * math.sin(a))), 0.0040) for a in (math.radians(g) for g in range(0, 181, 18))], "Brass", 5)

    # Las fases: discos en el mástil, del lado que se ve, de la luna nueva a la llena, y la zarza que trepa entre ellas.
    fases = Pieza("Scythe", "Fases")
    mira = Vector((0.57, -0.82, 0))
    for k in range(5):
        z = 0.560 + k * 0.074
        sale = Vector((0, 0, 1))
        plano = Matrix.Translation(toon.shaft(z) + mira * 0.0140) @ Matrix((sale.cross(mira), sale, mira)).transposed().to_4x4()
        r = 0.0148
        fases.marco(redonda(r + 0.0040, 12, 15), 0.0040, 0.0098, "Brass", plano)
        fases.lamina(redonda(r + 0.0005, 12, 15), 0.0070, "Hole", plano)
        for a in ronda(4, 45):
            fases.pincho(plano @ Vector(((r + 0.0020) * math.cos(a), (r + 0.0020) * math.sin(a), 0.0080)), plano @ Vector(((r + 0.0105) * math.cos(a), (r + 0.0105) * math.sin(a), 0.0068)), 0.0030, "Brass", 4)
        if k:
            lleno = k / 4  # Cuánto se ve: el borde de la sombra es media elipse.
            borde = 1 - 2 * lleno
            luz = [(r * 0.92 * math.cos(a), r * 0.92 * math.sin(a)) for a in (math.radians(g) for g in range(-90, 91, 30))]
            sombra = [(r * 0.92 * borde * math.cos(a), r * 0.92 * math.sin(a)) for a in (math.radians(g) for g in range(60, -61, -30))]
            fases.lamina(luz + sombra, 0.0084, GLOW if k < 4 else CORE, plano)
    zarza = []
    for i in range(41):
        z = 0.478 + i * 0.0118
        a = math.radians(-52 + 180 + i * 38)
        zarza.append((toon.shaft(z) + Vector((0.0222 * math.cos(a), 0.0222 * math.sin(a), 0)), 0.0034 + 0.0006 * math.sin(i * 1.7)))
        if i % 3 == 1:
            fuera = Vector((math.cos(a), math.sin(a), 0.25)).normalized()
            fases.pincho(zarza[-1][0], zarza[-1][0] + fuera * 0.0145, 0.0036, GLOW if i % 2 else "Bone", 4)
    fases.sweep([(p, r if 0 < i < len(zarza) - 1 else 0.0004) for i, (p, r) in enumerate(zarza)], DARK, 5)
    # Entre las dos manos, el mástil lleva un trozo de espinazo.
    for k in range(6):
        z = 0.112 + k * 0.0268
        fases.vertebra(toon.shaft(z) + mira * 0.0170, (0, 0, 1), mira, 0.0200, 0.55)
        if k < 5:
            fases.gem(tuple(toon.shaft(z + 0.0134) + mira * 0.0185), (0.0060, 0.0060, 0.0046), GLOW)

    # Lo que cuelga: un creciente de latón con su cristal y un jirón de mortaja.
    pivote = toon.shaft(0.508) + Vector((0.0060, -0.0200, 0))
    colgante = Pieza("Scythe", "Cuelga1", tuple(pivote))
    marco = percha("Scythe", pivote)
    colgante.cadena([marco @ Vector((0, 0.0060 - 0.0125 * k, 0)) for k in range(5)], 0.0019)
    cuerno = marco @ Matrix.Translation((0, -0.0720, 0)) @ Matrix.Rotation(math.radians(90), 4, 'Z')
    fuera = [(0.0290 * math.cos(a), 0.0290 * math.sin(a)) for a in (math.radians(g) for g in range(40, 321, 20))]
    dentro = [(0.0070 + 0.0232 * math.cos(a), 0.0232 * math.sin(a)) for a in (math.radians(g) for g in range(310, 49, -20))]
    colgante.lamina(fuera + dentro, 0.0060, "Brass", cuerno @ Matrix.Translation((0, 0, -0.0030)), 0.0012)
    colgante.esquirla(marco @ Vector((0, -0.0590, 0)), marco @ Vector((0, -0.0980, 0)), 0.0074, GLOW, 5, 0.42)
    colgante.lathe(marco @ Vector((0, -0.0400, 0)), marco.to_3x3() @ Vector((0, -1, 0)), [(0, 0.0030), (0.0030, 0.0056), (0.0070, 0.0040)], "Brass", 6)

    pivote = toon.shaft(0.900) + Vector((0.0040, -0.0210, 0))
    jiron = Pieza("Scythe", "Cuelga2", tuple(pivote))
    marco = percha("Scythe", pivote)
    fases.lathe(toon.shaft(0.888), (0, 0, 1), [(0, 0.0225), (0.0040, 0.0255), (0.0200, 0.0255), (0.0240, 0.0225)], "VioletWrap", 8)  # La vuelta de tela no se balancea.
    for x, largo, ancho, fondo, tela, giro in ((-0.0120, 0.1650, 0.0330, 0.0000, "VioletWrap", 7), (0.0110, 0.2050, 0.0380, -0.0060, "Cloth", -4), (0.0020, 0.1300, 0.0260, 0.0060, "VioletWrap", -10)):
        trapo = [(-ancho * 0.30, 0.0040), (ancho * 0.30, 0.0040), (ancho * 0.46, -largo * 0.30), (ancho * 0.40, -largo * 0.62), (ancho * 0.56, -largo * 0.80), (ancho * 0.24, -largo * 0.74), (ancho * 0.14, -largo), (-ancho * 0.08, -largo * 0.80),
                 (-ancho * 0.30, -largo * 0.92), (-ancho * 0.38, -largo * 0.66), (-ancho * 0.54, -largo * 0.70), (-ancho * 0.44, -largo * 0.32)]
        jiron.lamina(trapo, 0.0022, tela, marco @ Matrix.Translation((x, 0, fondo)) @ Matrix.Rotation(math.radians(giro), 4, 'Z'))


# --------------------------------------------------------------------------- motosierra: sin frenos

def motosierra():
    """
    Un bólido sin frenos: seis escapes que echan fuego violeta, dos bombonas de nitro con su manguera, colmillos a los lados de la
    espada, llamas pintadas y un diente de sombra en cada eslabón. En el salpicadero, el velocímetro con la aguja a tope;
    de mascota, un toro con el aro en la nariz, y colgando del asa, los dados de hueso.
    """
    escapes = Pieza("Chainsaw", "Escapes")
    bocas = []
    for lado in (-1, 1):
        for y, largo in ((0.262, 0.0), (0.292, 0.012), (0.322, 0.024)):
            camino = [((lado * 0.046, y, 0.046), 0.0100), ((lado * 0.074, y + 0.002, 0.058), 0.0100), ((lado * 0.090, y - 0.004, 0.080 + largo * 0.4), 0.0100),
                      ((lado * 0.097, y - 0.018, 0.108 + largo), 0.0100), ((lado * 0.103, y - 0.034, 0.130 + largo), 0.0108)]
            escapes.sweep(camino, "SteelWorn", 7)
            punta, antes = Vector(camino[-1][0]), Vector(camino[-2][0])
            eje = (punta - antes).normalized()
            escapes.lathe(punta - eje * 0.006, eje, [(0, 0.0118), (0.002, 0.0144), (0.013, 0.0144), (0.013, 0.0104), (0.004, 0.0104)], "Brass", 8)
            for a in ronda(4, 45):  # La boca, dentada.
                de_lado = eje.orthogonal().normalized()
                fuera = de_lado * math.cos(a) + eje.cross(de_lado) * math.sin(a)
                escapes.pincho(punta + eje * 0.0050 + fuera * 0.0122, punta + eje * 0.0150 + fuera * 0.0170, 0.0036, "Bone", 4)
            escapes.lathe(punta - eje * 0.001, eje, [(0, 0.0106), (0.001, 0.0106)], "Hole", 8)
            for t, material, r in ((0.30, GLOW, 0.0114), (0.62, "Brass", 0.0126)):
                en_medio = antes.lerp(punta, t)
                escapes.lathe(en_medio - eje * 0.0022, eje, [(0, r * 0.92), (0.0012, r), (0.0034, r), (0.0046, r * 0.92)], material, 7)
            escapes.lathe((lado * 0.050, y, 0.046), (lado, 0, 0.35), [(0, 0.0150), (0.008, 0.0150), (0.010, 0.0120)], "Steel", 6)
            bocas.append((punta + eje * 0.004, eje, lado, largo))
    for i, (boca, eje, lado, largo) in enumerate(bocas):  # Una pieza por llama: cada una crece desde su boca.
        fuego = Pieza("Chainsaw", f"Fuego{i + 1}", tuple(boca))
        tuerce = Vector((0, -0.012, 0.005))
        alto = 0.046 + largo * 0.5
        fuego.sweep([(boca, 0.0074), (boca + eje * alto * 0.18, 0.0102), (boca + eje * alto * 0.50 + tuerce * 0.3, 0.0070), (boca + eje * alto + tuerce, 0.0004)], GLOW, 6)
        fuego.sweep([(boca + eje * alto * 0.10 - Vector((0, 0.0052, 0)), 0.0046), (boca + eje * alto * 0.26 - Vector((0, 0.0066, 0)), 0.0056), (boca + eje * alto * 0.58 + tuerce * 0.3 - Vector((0, 0.0030, 0)), 0.0003)], CORE, 5)

    # Llamas de coche trucado en la espada (dos colores) y en la carcasa, y los colmillos que la flanquean.
    pintura = Pieza("Chainsaw", "Llamas")
    grande = [(0.352, -0.016), (0.440, -0.018), (0.505, -0.011), (0.470, -0.006), (0.560, 0.001), (0.626, 0.010), (0.552, 0.011), (0.500, 0.014), (0.590, 0.024), (0.540, 0.027),
              (0.470, 0.026), (0.500, 0.036), (0.440, 0.037), (0.352, 0.038)]
    chica = [(0.352, -0.008), (0.425, -0.010), (0.452, -0.004), (0.430, 0.000), (0.520, 0.006), (0.460, 0.010), (0.440, 0.015), (0.510, 0.021), (0.440, 0.022), (0.420, 0.029), (0.352, 0.030)]
    for lado in (-1, 1):
        toon.stain(pintura, lado * 0.0056, grande, "VioletWrap")
        toon.stain(pintura, lado * 0.0064, chica, GLOW)
        for y in (0.640, 0.676, 0.708):  # Púas en la punta de la espada.
            pintura.pincho((lado * 0.0044, y, 0.012), (lado * 0.0190, y + 0.006, 0.012), 0.0066, "Brass", 5)
        pintura.lathe((lado * 0.0420, 0.330, -0.004), (lado * 0.30, 1, 0.10), [(0, 0.0150), (0.004, 0.0172), (0.016, 0.0166), (0.020, 0.0136)], "Brass", 8)
        pintura.cuerno([((lado * 0.0440, 0.340, -0.0030), 0.0138), ((lado * 0.0580, 0.392, 0.0040), 0.0126), ((lado * 0.0540, 0.452, 0.0200), 0.0096), ((lado * 0.0360, 0.506, 0.0440), 0.0056), ((lado * 0.0200, 0.536, 0.0700), 0.0005)], "Bone", 6)
        pintura.lathe((lado * 0.0560, 0.400, 0.0056), (lado * -0.04, 1, 0.24), [(0, 0.0132), (0.003, 0.0146), (0.010, 0.0142), (0.013, 0.0124)], GLOW, 7)
    carcasa = [(0.318, 0.014), (0.320, 0.050), (0.292, 0.076), (0.272, 0.090), (0.262, 0.078), (0.232, 0.086), (0.252, 0.066), (0.214, 0.062), (0.262, 0.050), (0.236, 0.036), (0.280, 0.034), (0.272, 0.018)]
    toon.stain(pintura, -0.0568, carcasa, "VioletWrap")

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

    # Nitro: dos bombonas de cristal en el costado derecho, con sus abrazaderas, la llave y la manguera al motor.
    nitro = Pieza("Chainsaw", "Nitro")
    for x, z, corre in ((0.0660, 0.0800, 0.0), (0.0560, 0.1130, 0.0130)):
        atras, eje = Vector((x, 0.0260 + corre, z)), Vector((0, 1, 0))
        nitro.lathe(atras, eje, [(0, 0.0060), (0.0060, 0.0138), (0.0140, 0.0156), (0.0900, 0.0156), (0.0980, 0.0138), (0.1040, 0.0070)], GLOW, 9)
        for y in (0.0010, 0.0920):
            nitro.lathe(atras + eje * y, eje, [(0, 0.0090), (0.0040, 0.0158), (0.0090, 0.0168), (0.0120, 0.0160)], "Brass", 9)
        for y in (0.0330, 0.0640):
            nitro.lathe(atras + eje * y, eje, [(0, 0.0160), (0.0010, 0.0172), (0.0070, 0.0172), (0.0080, 0.0160)], "Steel", 9)
        nitro.lathe(atras - eje * 0.0100, eje, [(0, 0.0044), (0.0020, 0.0060), (0.0100, 0.0060), (0.0120, 0.0044)], "Brass", 6)
        nitro.box(tuple(atras - eje * 0.0060), (0.0240, 0.0040, 0.0060), "Brass", 0.0012, (0, 35, 0))
        for a in ronda(3, 90):  # Una calavera de aviso en pequeño sería un borrón: rombos.
            nitro.gem(tuple(atras + eje * 0.0520 + Vector((0.0156 * math.cos(a), 0, 0.0156 * math.sin(a)))), (0.0030, 0.0080, 0.0030), CORE)
    nitro.sweep(arsenal.curve([((0.0560, 0.1430, 0.1130), 0.0046), ((0.0520, 0.1500, 0.1220), 0.0046), ((0.0380, 0.1440, 0.1330), 0.0046), ((0.0250, 0.1330, 0.1220), 0.0046)], 2), "Rubber", 6)

    # Velocímetro en la tapa del filtro, girado hacia el jugador, con la aguja pasada de vueltas.
    mira = Vector((-0.46, -0.52, 0.72)).normalized()
    centro = Vector((-0.004, 0.126, 0.146))
    arriba = (Vector((0, 0.55, 0.83)) - mira * Vector((0, 0.55, 0.83)).dot(mira)).normalized()
    cara = Matrix.Translation(centro) @ Matrix((arriba.cross(mira), arriba, mira)).transposed().to_4x4()
    reloj = Pieza("Chainsaw", "Reloj")
    desde = len(reloj.meshes)
    reloj.lathe((0, 0, -0.030), (0, 0, 1), [(-0.010, 0.0170), (0.012, 0.0220), (0.020, 0.0345), (0.026, 0.0372), (0.036, 0.0372), (0.039, 0.0340), (0.034, 0.0306), (0.0335, 0.0)], "Brass", 16)
    reloj.lathe((0, 0, 0.0030), (0, 0, 1), [(0, 0.0308), (0.0014, 0.0308)], "Hole", 16)
    for a in ronda(8, 22.5):  # Llamitas alrededor del bisel.
        fuera = Vector((math.cos(a), math.sin(a), 0))
        reloj.pincho(fuera * 0.0352 + Vector((0, 0, 0.0010)), fuera * 0.0465 + Vector((0.0030 * math.sin(a), -0.0030 * math.cos(a), 0.0020)), 0.0050, "Brass", 4)
    for k in range(13):
        a = math.radians(215 - 250 * k / 12)
        gordo = k % 2 == 0
        fila = Matrix.Translation((0, 0, 0.0044)) @ Matrix.Rotation(a - math.pi / 2, 4, 'Z')
        hondo, ancho = (0.0082, 0.0034) if gordo else (0.0050, 0.0020)
        reloj.lamina([(-ancho / 2, 0.0272 - hondo), (ancho / 2, 0.0272 - hondo), (ancho / 2, 0.0272), (-ancho / 2, 0.0272)], 0.0012, GLOW if k >= 7 else "Bone", fila)
    roja = [(0.0296 * math.cos(math.radians(g)), 0.0296 * math.sin(math.radians(g))) for g in range(66, -36, -10)]  # La zona de pasarse.
    reloj.tira(roja, [0.0020] * len(roja), 0.0020, CORE, Matrix.Translation((0, 0, 0.0040)))
    reloj.mover(desde, cara)
    aguja = Pieza("Chainsaw", "Aguja", tuple(cara @ Vector((0, 0, 0.0056))))
    desde = len(aguja.meshes)
    aguja.lamina([(-0.0030, -0.0080), (0.0030, -0.0080), (0.0011, 0.0235), (-0.0011, 0.0235)], 0.0016, CORE, Matrix.Translation((0, 0, 0.0056)) @ Matrix.Rotation(math.radians(-118), 4, 'Z'))
    aguja.lathe((0, 0, 0.0050), (0, 0, 1), [(0, 0.0060), (0.0044, 0.0044)], "Brass", 8)
    aguja.mover(desde, cara)

    # Las luces de revoluciones, en el bisel de la tapa: se encienden una a una según se le pisa.
    bisel = Matrix.Translation((-0.0025, 0.0945, 0.1104)) @ Matrix.Rotation(math.radians(40), 4, 'X')
    desde = len(reloj.meshes)
    reloj.box((0, 0, 0.0008), (0.0600, 0.0118, 0.0032), "Brass", 0.0012)
    reloj.box((0, 0, 0.0016), (0.0560, 0.0084, 0.0024), "Hole", 0.0)
    for x in (-0.0315, 0.0315):
        reloj.lathe((x, 0, 0), (0, 0, 1), [(0, 0.0044), (0.0026, 0.0044), (0.0040, 0.0028)], "Steel", 6)
    reloj.mover(desde, bisel)
    for k in range(6):
        sitio = bisel @ Vector((-0.0230 + 0.0092 * k, 0, 0.0034))
        luz = Pieza("Chainsaw", f"Luz{k + 1}", tuple(sitio))
        desde = len(luz.meshes)
        luz.gem((0, 0, 0), (0.0036, 0.0032, 0.0028), CORE if k > 3 else GLOW)
        luz.mover(desde, Matrix.Translation(sitio) @ bisel.to_3x3().to_4x4())

    # La mascota, con la crin en llamas y el aro en la nariz.
    toro = Pieza("Chainsaw", "Mascota")
    sitio = en((-0.018, 0.2260, 0.1880), ('Z', 164), ('X', 8))
    toro.calavera(sitio, 0.0310, 0.0, GLOW, None, 1.3)
    desde = len(toro.meshes)
    for k, (x, z, alto) in enumerate(((-0.0130, 0.0195, 0.0190), (-0.0045, 0.0245, 0.0270), (0.0045, 0.0245, 0.0280), (0.0130, 0.0195, 0.0200))):
        nace = Vector((x, -0.0040, z))
        toro.sweep([(nace, 0.0046), (nace + Vector((x * 0.10, -0.0030, alto * 0.30)), 0.0062), (nace + Vector((x * 0.32 + 0.0014, -0.0070, alto * 0.66)), 0.0036), (nace + Vector((x * 0.30 - 0.0010, -0.0140, alto)), 0.0003)], GLOW, 5)
    toro.aro((0, 0.0250, -0.0150), (0, 0.40, 1), 0.0088, 0.0024, "Brass", 10, 0.0024)
    toro.gem((0, 0.0225, 0.0120), (0.0036, 0.0030, 0.0056), CORE)
    toro.mover(desde, sitio)
    for lado in (-1, 1):
        c = Vector((-0.018, 0.230, 0.198))
        toro.cuerno([(c + Vector((lado * 0.012, 0, 0.000)), 0.0112), (c + Vector((lado * 0.040, 0.004, 0.003)), 0.0106), (c + Vector((lado * 0.067, 0.002, 0.018)), 0.0082),
                     (c + Vector((lado * 0.079, -0.008, 0.045)), 0.0050), (c + Vector((lado * 0.071, -0.018, 0.070)), 0.0004)], "Bone", 6)
        toro.lathe(c + Vector((lado * 0.022, 0.002, 0.001)), (lado, 0.1, 0.10), [(0, 0.0124), (0.007, 0.0124)], "Brass", 7)
        toro.lathe(c + Vector((lado * 0.054, 0.0036, 0.0095)), (lado, 0, 0.62), [(0, 0.0104), (0.0045, 0.0100)], GLOW, 7)
    toro.lathe((-0.018, 0.2270, 0.1560), (0, 0.05, 1), [(0, 0.0120), (0.003, 0.0155), (0.009, 0.0155), (0.012, 0.0120)], "Brass", 8)
    for k in range(5):  # Púas por lo alto del asa, donde no llega la mano.
        x = -0.0500 + k * 0.0145
        toro.pincho((x, 0.1630, 0.1690), (x, 0.1560, 0.1900), 0.0062, "Bone" if k % 2 else "Brass", 5)

    # Los dados, colgados del cuerno izquierdo.
    for n, (x, baja_, gira) in enumerate(((-0.0730, 0.0360, 24), (-0.0830, 0.0520, -18))):
        pivote = (x, 0.2310, 0.2060)
        dado = Pieza("Chainsaw", f"Cuelga{n + 1}", pivote)
        marco = percha("Chainsaw", pivote)
        dado.sweep([(marco @ Vector((0, 0.004, 0)), 0.0013), (marco @ Vector((0, -baja_ + 0.0100, 0)), 0.0013)], "VioletWrap", 4)
        medio = marco @ Matrix.Translation((0, -baja_ - 0.0020, 0)) @ Matrix.Rotation(math.radians(gira), 4, 'Y') @ Matrix.Rotation(math.radians(20), 4, 'X') @ Matrix.Rotation(math.radians(14 - gira), 4, 'Z')
        desde = len(dado.meshes)
        lado_ = 0.0170
        dado.box((0, 0, 0), (lado_, lado_, lado_), "Bone", 0.0022)
        for eje_, puntos in (((0, 0, 1), ((-1, -1), (1, 1), (0, 0), (-1, 1), (1, -1))), ((1, 0, 0), ((-1, 1), (0, 0), (1, -1))), ((-1, 0, 0), ((-1, -1), (1, 1))), ((0, 1, 0), ((-1, 1), (0, 0), (1, -1))), ((0, -1, 0), ((0, 0),)), ((0, 0, -1), ((-1, 0), (1, 0)))):
            base = Matrix.Translation(Vector(eje_) * lado_ / 2) @ hacia(eje_)
            for a, b in puntos:
                dado.lathe(base @ Vector((a * lado_ * 0.25, b * lado_ * 0.25, -0.0006)), eje_, [(0, 0.0019), (0.0012, 0.0019)], GLOW, 6)
        dado.mover(desde, medio)


# --------------------------------------------------------------------------- cuchillo: siete sombras

def cuchillo():
    """
    Siete hojas: la de siempre y las seis sombras que lanza, abiertas en dos alas a los lados de la guarda. La de siempre se
    raja y deja ver la luz de dentro, con el filo violeta y el lomo de sierra; la guarda son cuernos y una garra que
    sujeta la hoja; y de pomo, una calavera con la cresta en llamas, que es lo que asoma siempre por encima del puño.
    """
    abanico = Pieza("Knife", "Sombras", (0, 0.0080, -0.0625))
    guarda = Pieza("Knife", "Guarda")
    for signo, nace in ((1, Vector((0, 0.0420, -0.0640))), (-1, Vector((0, -0.0250, -0.0610)))):
        for grados, largo, corre in ((17, 0.1500, 0.0), (37, 0.1260, 0.0060), (58, 0.0980, 0.0125)):
            a = math.radians(grados)
            abajo = Vector((0, signo * math.sin(a), -math.cos(a)))
            sube = Vector((0, signo * math.cos(a), math.sin(a)))  # Hacia fuera y hacia el puño: las puntas se abren como las de un ala.
            pie = nace + Vector((0, signo * corre, corre * 0.55))
            plano = Matrix.Translation(pie) @ Matrix((sube, abajo, Vector((1, 0, 0)))).transposed().to_4x4()
            ancho = 0.0128 + 0.0040 * largo / 0.15
            abanico.lamina(hoja_sombra(ancho, largo, 0.20), 0.0030, GLOW, plano @ Matrix.Translation((0, 0, -0.0015)))
            abanico.lamina(hoja_sombra(ancho - 0.0050, largo * 0.88, 0.20, False), 0.0056, DARK, plano @ Matrix.Translation((0, 0.0015, -0.0028)))
            nervio = [(0.20 * largo * t * t, largo * t) for t in (0.10, 0.30, 0.50, 0.68)]
            abanico.tira(nervio, [0.0014, 0.0022, 0.0016, 0.0003], 0.0066, CORE, plano @ Matrix.Translation((0, 0.0015, -0.0033)))
        guarda.box(tuple(nace + Vector((0, signo * 0.006, 0.0035))), (0.0190, 0.0340, 0.0140), "Brass", 0.0040, (signo * 30, 0, 0))
        guarda.box(tuple(nace + Vector((0, signo * 0.0135, 0.0085))), (0.0215, 0.0050, 0.0165), "Brass", 0.0014, (signo * 30, 0, 0))
    # Gavilanes de cuerno, vueltos hacia el puño.
    guarda.cuerno([((0, 0.0500, -0.0590), 0.0064), ((0, 0.0670, -0.0560), 0.0058), ((0, 0.0800, -0.0450), 0.0044), ((0, 0.0850, -0.0280), 0.0024), ((0, 0.0820, -0.0130), 0.0003)])
    guarda.cuerno([((-0.0030, -0.0310, -0.0560), 0.0062), ((-0.0040, -0.0470, -0.0540), 0.0054), ((-0.0050, -0.0590, -0.0440), 0.0040), ((-0.0060, -0.0630, -0.0290), 0.0021), ((-0.0070, -0.0600, -0.0160), 0.0003)])
    # El ojo de la guarda: un sol de latón con su piedra, por las dos caras.
    corazon = Vector((0, 0.0080, -0.0650))
    guarda.lathe(corazon - Vector((0.0105, 0, 0)), (1, 0, 0), [(0, 0.0104), (0.0030, 0.0122), (0.0180, 0.0122), (0.0210, 0.0104)], "Brass", 10)
    for lado in (-1, 1):
        for k, a in enumerate(ronda(8, 22.5)):
            fuera = Vector((0, math.cos(a), math.sin(a)))
            if fuera.z < 0.5:  # Hacia el puño no hay sitio para rayos.
                guarda.pincho(corazon + Vector((lado * 0.0082, 0, 0)) + fuera * 0.0105, corazon + Vector((lado * 0.0086, 0, 0)) + fuera * 0.0200, 0.0028, "Brass", 4)
        guarda.aro(corazon + Vector((lado * 0.0104, 0, 0)), (1, 0, 0), 0.0102, 0.0024, DARK, 10, 0.0022)
        guarda.gem(tuple(corazon + Vector((lado * 0.0100, 0, 0))), (0.0050, 0.0074, 0.0074), CORE)
        # La garra que sujeta la hoja.
        for y, largo, gordo in ((-0.0110, 0.0300, 0.0030), (0.0190, 0.0460, 0.0036), (0.0290, 0.0400, 0.0034), (0.0370, 0.0270, 0.0028)):
            guarda.cuerno([((lado * 0.0070, y * 0.94, -0.0670), gordo), ((lado * 0.0098, y * 0.98, -0.0670 - largo * 0.34), gordo), ((lado * 0.0078, y, -0.0670 - largo * 0.70), gordo * 0.72), ((lado * 0.0040, y, -0.0670 - largo), 0.0003)])
    guarda.box((0, 0.0015, -0.0530), (0.0322, 0.0400, 0.0085), "Brass", 0.0024)

    hoja = Pieza("Knife", "Hoja")
    for lado in (-1, 1):
        cara = costado(lado * 0.0030, 0, 0, lado)
        for k in range(7):
            z = -0.0960 - k * 0.0172
            hoja.gem((lado * 0.0036, -0.0025, z), (0.0020, 0.0044, 0.0070), CORE if k == 3 else GLOW)
        # Grietas: del vaceo hacia el filo, ninguna igual, con sus ramas.
        for y, z, rayos in (
                (0.0030, -0.1020, (((0, 0), (0.0100, -0.0040), (0.0120, -0.0125), (0.0230, -0.0140), (0.0290, -0.0240), (0.0400, -0.0260)), ((0.0230, -0.0140), (0.0260, -0.0070), (0.0340, -0.0040)))),
                (0.0030, -0.1370, (((0, 0), (0.0070, -0.0080), (0.0160, -0.0070), (0.0200, -0.0180), (0.0320, -0.0190), (0.0420, -0.0280)), ((0.0200, -0.0180), (0.0170, -0.0260), (0.0240, -0.0340)))),
                (0.0030, -0.1800, (((0, 0), (0.0120, -0.0020), (0.0150, -0.0110), (0.0270, -0.0100), (0.0430, -0.0200)), ((0.0150, -0.0110), (0.0110, -0.0190), (0.0190, -0.0270), (0.0170, -0.0350)))),
                (0.0010, -0.2160, (((0, 0), (0.0080, -0.0090), (0.0200, -0.0080), (0.0250, -0.0200), (0.0400, -0.0250)), ((0.0080, -0.0090), (0.0050, -0.0190), (0.0120, -0.0290)))),
                (-0.0040, -0.2440, (((0, 0), (0.0100, -0.0060), (0.0140, -0.0170), (0.0260, -0.0190), (0.0340, -0.0300)), ((0.0140, -0.0170), (0.0100, -0.0270), (0.0150, -0.0370))))):
            for n, rayo in enumerate(rayos):
                gordo = 0.0034 if n == 0 else 0.0024
                hoja.tira([(y + a, z + b) for a, b in rayo], [gordo * (1 - 0.92 * i / (len(rayo) - 1)) for i in range(len(rayo))], 0.0015 - 0.0001 * n, GLOW, cara)
    plano = costado(0, 0, 0, 1)
    hoja.canto(toon.KNIFE_EDGE, 0.0034, 0.0088, 0.0050, GLOW, plano)
    hoja.canto(toon.KNIFE_EDGE, -0.0066, 0.0108, 0.0012, CORE, plano)
    # Lomo de sierra: dientes de sombra vueltos hacia el mango.
    for k in range(6):
        z, alto = -0.1000 - k * 0.0235, 0.0165 - k * 0.0014
        diente = [(-0.0110, z), (-0.0150, z + 0.0015), (-0.0140 - alto, z + 0.0110), (-0.0165 - alto * 0.35, z - 0.0100), (-0.0110, z - 0.0190)]
        hoja.lamina(diente, 0.0030, GLOW, plano @ Matrix.Translation((0, 0, -0.0015)))
        hoja.lamina(encoge(diente, 0.0019), 0.0060, DARK, plano @ Matrix.Translation((0, 0, -0.0030)))

    pomo = Pieza("Knife", "Pomo")
    pomo.lathe((0, 0, 0.0660), (0, 0, 1), [(0, 0.0170), (0.002, 0.0205), (0.0055, 0.0205), (0.0070, 0.0180), (0.0085, 0.0195), (0.0125, 0.0195), (0.0150, 0.0140)], "Brass", 10)
    for a in ronda(10, 18):
        fuera = Vector((math.cos(a), math.sin(a), 0))
        pomo.pincho(Vector((0, 0, 0.0698)) + fuera * 0.0185, Vector((0, 0, 0.0735)) + fuera * 0.0290, 0.0030, "Bone", 4)
    pomo.aro((0, 0, 0.0735), (0, 0, 1), 0.0189, 0.0030, GLOW, 10, 0.0022)
    pomo.vertebra((0, 0.0015, 0.0850), (0, 0, 1), (0, 1, 0), 0.0150, 0.6)
    sitio = en((0, -0.0010, 0.1130), ('Z', 145), ('X', -4))
    pomo.calavera(sitio, 0.0262, 0.45, GLOW, GLOW, 1.4)
    desde = len(pomo.meshes)
    for lado in (-1, 1):
        def c(x, y, z):
            return Vector((lado * x, y, z))
        pomo.cuerno([(c(0.0115, -0.0010, 0.0110), 0.0062), (c(0.0245, 0.0020, 0.0170), 0.0055), (c(0.0325, 0.0010, 0.0300), 0.0040), (c(0.0310, -0.0040, 0.0460), 0.0021), (c(0.0240, -0.0090, 0.0580), 0.0003)])
        pomo.lathe(c(0.0195, 0.0005, 0.0145), (lado, 0.2, 0.48), [(0, 0.0072), (0.0045, 0.0070)], "Brass", 7)
        pomo.cuerno([(c(0.0165, -0.0060, -0.0010), 0.0040), (c(0.0250, -0.0090, -0.0030), 0.0032), (c(0.0310, -0.0130, 0.0030), 0.0003)])
    for grados, alto in ((-56, 0.0170), (-29, 0.0235), (0, 0.0310), (29, 0.0235), (56, 0.0170)):  # La cresta en llamas, de cuerno a cuerno.
        a = math.radians(grados)
        nace = Vector((0.0150 * math.sin(a), -0.0040, 0.0040 + 0.0155 * math.cos(a)))
        echa = Vector((math.sin(a) * 0.80, -0.28, math.cos(a))).normalized()
        dobla = Vector((math.sin(a) * 0.0035 + 0.0020, -0.0040, 0))
        pomo.sweep([(nace, 0.0044), (nace + echa * alto * 0.30, 0.0056), (nace + echa * alto * 0.66 + dobla * 0.5, 0.0034), (nace + echa * alto + dobla, 0.0002)], GLOW, 5)
        pomo.sweep([(nace + Vector((0, 0.0032, 0)), 0.0030), (nace + echa * alto * 0.28 + Vector((0, 0.0034, 0)), 0.0034), (nace + echa * alto * 0.62 + dobla * 0.4 + Vector((0, 0.0016, 0)), 0.0003)], "Rune", 4)
    pomo.mover(desde, sitio)

    # La séptima, en pequeño, colgada del pomo.
    pivote = (0.0195, -0.0040, 0.0700)
    cuelga = Pieza("Knife", "Cuelga1", pivote)
    marco = percha("Knife", pivote)
    cuelga.cadena([marco @ Vector((0, -0.0070 * k + 0.0030, 0)) for k in range(4)], 0.0011)
    hojita = marco @ Matrix.Translation((0, -0.0205, 0)) @ Matrix.Rotation(math.pi, 4, 'Z')
    cuelga.lathe(marco @ Vector((0, -0.0170, 0)), marco.to_3x3() @ Vector((0, -1, 0)), [(0, 0.0018), (0.0015, 0.0036), (0.0050, 0.0036), (0.0065, 0.0024)], "Brass", 6)
    cuelga.lamina(hoja_sombra(0.0125, 0.0360, 0.10), 0.0022, GLOW, hojita @ Matrix.Translation((0, 0, -0.0011)))
    cuelga.lamina(hoja_sombra(0.0075, 0.0300, 0.10, False), 0.0040, DARK, hojita @ Matrix.Translation((0, 0.0010, -0.0020)))


# --------------------------------------------------------------------------- pistola: chaparrón

def pistola():
    """
    Una gárgola de las que escupen la lluvia, entera: la calavera muerde el cañón con sus cuatro cuernos echados hacia atrás, el
    espinazo le corre por la corredera hasta el alza, la cola se enrosca por el costado y las alas, con las venas encendidas, dan
    el respingo con cada tiro. Debajo, el tintero; detrás, donde la ve el jugador, una gota que es también un ojo.
    """
    gargola = Pieza("Pistol_Slide", "Gargola")
    tamano, abre = 0.0305, 1.0
    cabeza = Vector((0, 0.1580, 0.0830 + tamano * (0.50 + 0.21 * abre)))
    gargola.calavera(Matrix.Translation(cabeza), tamano, abre, GLOW, None, 1.3)
    for lado in (-1, 1):
        def c(x, y, z):
            return cabeza + Vector((lado * x, y, z))
        gargola.cuerno([(c(0.0115, -0.0010, 0.0155), 0.0072), (c(0.0240, -0.0070, 0.0225), 0.0066), (c(0.0300, -0.0230, 0.0285), 0.0050), (c(0.0275, -0.0420, 0.0380), 0.0029), (c(0.0215, -0.0540, 0.0510), 0.0003)])
        gargola.lathe(c(0.0170, -0.0030, 0.0185), (lado, -0.35, 0.50), [(0, 0.0086), (0.0050, 0.0084)], "Brass", 7)
        gargola.cuerno([(c(0.0180, -0.0080, 0.0030), 0.0050), (c(0.0290, -0.0180, 0.0040), 0.0040), (c(0.0340, -0.0320, 0.0100), 0.0004)])
        for y, z, largo in ((0.1420, 0.0850, 0.0165), (0.1330, 0.0835, 0.0150), (0.1240, 0.0815, 0.0130)):  # Las garras, clavadas en la corredera.
            gargola.cuerno([(Vector((lado * 0.0095, y + 0.0040, z + 0.0090)), 0.0030), (Vector((lado * 0.0148, y + 0.0010, z + 0.0020)), 0.0030), (Vector((lado * 0.0150, y - 0.0030, z + 0.0020 - largo * 0.6)), 0.0020), (Vector((lado * 0.0128, y - 0.0060, z - largo * 0.75)), 0.0003)])
    for k, grados in enumerate((-8, 18, 44, 70, 96)):  # La cresta, de la frente a la nuca, hacia el jugador.
        a = math.radians(grados)
        nace = cabeza + Vector((0, -0.0006 - 0.0230 * math.sin(a), 0.0037 + 0.0180 * math.cos(a)))
        echa = Vector((0, -math.sin(a) - 0.45, math.cos(a) + 0.12)).normalized()
        alto = (0.0125, 0.0170, 0.0180, 0.0150, 0.0110)[k]
        gargola.esquirla(nace, nace + echa * alto, 0.0044, GLOW, 5, 0.42)
        gargola.esquirla(nace, nace + echa * alto * 0.66, 0.0047, CORE if k in (1, 2) else GLOW, 4, 0.40)
    for k, a in enumerate(ronda(9, 0)):  # Gola de púas.
        if math.sin(a) > -0.1:
            fuera = Vector((math.cos(a), -0.75, math.sin(a))).normalized()
            gargola.pincho(Vector((0.0110 * math.cos(a), 0.1330, 0.0900 + 0.0095 * math.sin(a))), Vector((0.0110 * math.cos(a), 0.1330, 0.0900 + 0.0095 * math.sin(a))) + fuera * 0.0135, 0.0028, "Bone", 4)
    gargola.lathe((0, 0.1700, 0.0830), (0, 1, 0), [(0, 0.0095), (0.0160, 0.0095), (0.0165, 0.0124), (0.0215, 0.0124), (0.0220, 0.0078), (0.0190, 0.0070)], "Brass", 8)
    gargola.lathe((0, 0.1890, 0.0830), (0, 1, 0), [(0, 0.0072), (0.0008, 0.0072)], GLOW, 8)

    # El espinazo, por lo alto de la corredera, y entre vértebra y vértebra, la médula encendida.
    lomo = Pieza("Pistol_Slide", "Espinazo")
    for y, talla in ((0.1200, 0.0092), (0.1080, 0.0088), (0.0470, 0.0090), (0.0345, 0.0086), (0.0225, 0.0082), (0.0110, 0.0076)):
        lomo.vertebra((0, y, 0.0975), (0, 1, 0), (0, -0.30, 1), talla, 0.85)
    for y in (0.1140, 0.0408, 0.0285, 0.0168):
        lomo.gem((0, y, 0.0985), (0.0052, 0.0024, 0.0040), CORE)
    # La cola, por el costado que ve el jugador, con su punta de lanza.
    nudos = [((-0.0085, 0.1300, 0.0940), 0.0052), ((-0.0150, 0.1180, 0.0850), 0.0049), ((-0.0165, 0.1040, 0.0775), 0.0046), ((-0.0166, 0.0890, 0.0752), 0.0043), ((-0.0166, 0.0740, 0.0760), 0.0040),
             ((-0.0164, 0.0600, 0.0790), 0.0036), ((-0.0158, 0.0480, 0.0830), 0.0032), ((-0.0152, 0.0380, 0.0850), 0.0028), ((-0.0150, 0.0290, 0.0845), 0.0024)]
    cola = []
    for (a, r), (b, s) in zip(nudos, nudos[1:]):
        cola += [(a, r), (Vector(a).lerp(Vector(b), 0.35), r * 0.62), (Vector(a).lerp(Vector(b), 0.70), s * 0.66)]
    lomo.sweep(cola + [nudos[-1]], "Bone", 5)
    lanza = Matrix.Translation((-0.0138, 0.0300, 0.0838)) @ costado(0, 0, 0, -1) @ Matrix.Rotation(math.radians(176), 4, 'Z')
    lomo.lamina([(0, -0.0020), (0.0030, -0.0085), (0.0215, 0), (0.0030, 0.0085), (0, 0.0020)], 0.0030, "Bone", lanza)
    lomo.lamina([(0.0042, -0.0050), (0.0175, 0), (0.0042, 0.0050)], 0.0040, GLOW, lanza)

    # Las alas: brazo, cuatro dedos con sus nudillos, la piel festoneada entre ellos y las venas encendidas.
    for lado in (-1, 1):
        alas = Pieza("Pistol_Slide", "AlaIzquierda" if lado < 0 else "AlaDerecha", (lado * 0.0110, 0.1330, 0.0930))
        def q(x, y, z):
            return Vector((lado * x, y, z))
        hombro, codo, muneca = q(0.0100, 0.1330, 0.0920), q(0.0250, 0.1300, 0.1010), q(0.0345, 0.1160, 0.1270)
        dedos = [q(0.0720, 0.0930, 0.1360), q(0.0730, 0.0830, 0.1130), q(0.0590, 0.0800, 0.0930), q(0.0390, 0.0830, 0.0810)]
        axila = q(0.0120, 0.1060, 0.0840)
        alas.sweep([(hombro, 0.0050), (hombro.lerp(codo, 0.6), 0.0034), (codo, 0.0046), (codo.lerp(muneca, 0.5), 0.0030), (muneca, 0.0042)], "Bone", 5)
        alas.sweep([(muneca, 0.0038), (muneca + q(-0.0030, 0.0010, 0.0080), 0.0030), (muneca + q(0.0000, 0.0070, 0.0165), 0.0003)], "Bone", 5)
        alas.lathe(hombro.lerp(codo, 0.75), codo - hombro, [(0, 0.0058), (0.0040, 0.0056)], "Brass", 6)
        for punta in dedos:
            nudillo = muneca.lerp(punta, 0.46) + q(0.0026, -0.0010, 0.0034)
            alas.sweep([(muneca, 0.0030), (muneca.lerp(nudillo, 0.6), 0.0020), (nudillo, 0.0028), (nudillo.lerp(punta, 0.5) + q(0.0006, 0, 0.0008), 0.0016), (punta + (punta - nudillo) * 0.10, 0.0002)], "Bone", 4)
        senos = [a.lerp(b, 0.5).lerp(muneca, 0.27) for a, b in zip(dedos, dedos[1:] + [axila])]
        bordes = [muneca, dedos[0]]
        for seno, b in zip(senos, dedos[1:] + [axila]):
            bordes += [seno, b]
        bordes += [hombro, codo]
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
        alas._merge(bm, "VioletWrap")
        for seno in senos:  # Las venas van por las aristas del abanico: ahí la piel es recta.
            alas.sweep([(muneca.lerp(seno, 0.16), 0.0014), (muneca.lerp(seno, 0.55), 0.0012), (muneca.lerp(seno, 0.93), 0.0003)], GLOW, 4)

    tintero = Pieza("Pistol", "Tintero")
    z = 0.0385
    tintero.lathe((0, 0.1120, z), (0, 1, 0), [(0, 0.0082), (0.0480, 0.0082)], GLOW, 8)
    for y in (0.1080, 0.1560):
        tintero.lathe((0, y, z), (0, 1, 0), [(0, 0.0080), (0.0020, 0.0104), (0.0070, 0.0104), (0.0090, 0.0080)], "Brass", 8)
        tintero.box((0, y + 0.0045, z + 0.0100), (0.0120, 0.0070, 0.0110), "Steel", 0.0010)
    tintero.pincho((0, 0.1640, z), (0, 0.1790, z), 0.0062, "Brass", 6)
    for a in ronda(4, 45):
        tintero.box((0.0086 * math.cos(a), 0.1360, z + 0.0086 * math.sin(a)), (0.0026, 0.0480, 0.0026), "Brass", 0.0, (0, -math.degrees(a), 0))
    # Gotas por el canto de la culata, de mayor a menor.
    sube = Vector((0, 0.238, 0.971)).normalized()
    mira = Vector((-0.705, -0.688, 0.169))
    mira = (mira - sube * mira.dot(sube)).normalized()
    for k in range(3):
        z, talla = -0.0135 - k * 0.0125, 0.36 - 0.05 * k
        plano = Matrix.Translation(Vector((-0.0078, -0.0469 + (z + 0.040) * 0.245, z)) - mira * 0.0003) @ Matrix((sube.cross(mira), sube, mira)).transposed().to_4x4()
        tintero.marco([(a * talla * 1.55, b * talla * 1.38) for a, b in GOTA], 0.0009, 0.0016, "Brass", plano)
        tintero.lamina([(a * talla, b * talla) for a, b in GOTA], 0.0013, GLOW, plano)

    # Chaparrón en los costados: trazos largos y cortos, inclinados.
    lluvia = Pieza("Pistol_Slide", "Lluvia")
    trazos = ((-0.0265, 0.0725, 0.0890, 0.0021), (-0.0205, 0.0790, 0.0870, 0.0013), (-0.0165, 0.0712, 0.0775, 0.0013), (-0.0150, 0.0735, 0.0900, 0.0021), (-0.0085, 0.0790, 0.0880, 0.0013),
              (-0.0045, 0.0715, 0.0770, 0.0013), (-0.0030, 0.0740, 0.0895, 0.0021), (0.0055, 0.0718, 0.0800, 0.0016), (0.0140, 0.0716, 0.0770, 0.0013))
    for lado in (-1, 1):
        for y, bajo, alto, medio in trazos:
            def cara(alto_):  # El costado es recto hasta 0,083 y luego se mete hacia arriba.
                return 0.0127 - max(0.0, alto_ - 0.083) * 0.316
            bm = bmesh.new()
            vertices = []
            corre = (alto - bajo) * 0.55
            for yy, zz in ((y - medio, bajo), (y + medio, bajo), (y + medio * 0.7 + corre, alto), (y - medio * 0.7 + corre, alto)):
                for sale in (-0.0004, 0.0011):
                    vertices.append(bm.verts.new((lado * (cara(zz) + sale), yy, zz)))
            for a, b in ((0, 1), (1, 2), (2, 3), (3, 0)):
                bm.faces.new((vertices[a * 2], vertices[b * 2], vertices[b * 2 + 1], vertices[a * 2 + 1]))
            bm.faces.new([vertices[i * 2] for i in range(4)])
            bm.faces.new([vertices[i * 2 + 1] for i in range(4)])
            lluvia._merge(bm, GLOW)

    gota = Pieza("Pistol_Slide", "Gota")
    # La cara de atrás de la corredera se mete hacia delante según sube.
    plano = Matrix.Translation((0, -0.0306, 0.0845)) @ Matrix(((1, 0, 0, 0), (0, 0.236, -0.972, 0), (0, 0.972, 0.236, 0), (0, 0, 0, 1)))
    gota.marco([(a * 1.55, b * 1.38) for a, b in GOTA], 0.0024, 0.0042, "Brass", plano)
    gota.lamina([(a * 1.30, b * 1.22) for a, b in GOTA], 0.0012, "Hole", plano)
    gota.lamina(GOTA, 0.0024, GLOW, plano, 0.0008)
    pupila = Pieza("Pistol_Slide", "Pupila", tuple(plano.translation))  # Aparte: el ojo mira a un lado y a otro.
    pupila.lamina([(0, 0.0072), (0.0016, 0.0010), (0.0012, -0.0044), (0, -0.0066), (-0.0012, -0.0044), (-0.0016, 0.0010)], 0.0032, "Hole", plano)
    pupila.lamina([(0.0022, 0.0004), (0.0034, 0.0018), (0.0030, 0.0040), (0.0020, 0.0026)], 0.0034, CORE, plano)
    for lado in (-1, 1):
        gota.cuerno([(plano @ Vector((lado * 0.0072, 0.0040, 0.0020)), 0.0024), (plano @ Vector((lado * 0.0118, 0.0070, 0.0050)), 0.0021), (plano @ Vector((lado * 0.0132, 0.0125, 0.0060)), 0.0012), (plano @ Vector((lado * 0.0112, 0.0165, 0.0050)), 0.0002)], "Bone", 4)
        gota.gem(tuple(plano @ Vector((lado * 0.0095, -0.0062, 0.0008))), (0.0020, 0.0016, 0.0020), GLOW)
    gota.pincho(plano @ Vector((0, -0.0108, 0.0022)), plano @ Vector((0, -0.0170, 0.0034)), 0.0026, "Brass", 4)

    base = Pieza("Pistol_Mag", "Base")
    base.box((0, -0.0050, -0.0600), (0.0300, 0.0620, 0.0100), "Brass", 0.0030, (-7, 0, 0))
    for lado in (-1, 1):
        base.gem((lado * 0.0150, -0.0050, -0.0600), (0.0030, 0.0070, 0.0040), GLOW, (-7, 0, 0))
        for y in (-0.0300, 0.0200):
            base.pincho((lado * 0.0100, y, -0.0610 - y * 0.12), (lado * 0.0160, y * 1.25, -0.0760 - y * 0.12), 0.0042, "Bone", 5)
        for k in range(3):  # Ventanas de tinta: solo se ven al recargar.
            plano = costado(lado * 0.0111, -0.0140 + k * 0.0042, -0.0320 + k * 0.0170, lado)
            base.marco([(a * 0.95, b * 0.72) for a, b in GOTA], 0.0012, 0.0014, "Brass", plano)
            base.lamina([(a * 0.72, b * 0.56) for a, b in GOTA], 0.0009, GLOW, plano)


# --------------------------------------------------------------------------- metralleta: el coro

def metralleta():
    """
    Un coro en su iglesia: tres monjes que cantan mirando al jugador, de menor a mayor, con la capucha y la voz encendida en la
    garganta; detrás de ellos se abre en abanico un órgano de tubos, y otro corre por los costados del cañón. En el cajón, el
    tríptico de vidrieras y los rosetones; en la culata, el canto escrito; en la boca, una trompeta, y una campanilla que cuelga.
    """
    cielo = 0.1320  # Lo alto del raíl.
    for i, (y, tamano, abre) in enumerate(((0.0260, 0.0172, 0.75), (0.0960, 0.0202, 0.55), (0.1720, 0.0236, 0.95))):
        cantor = Pieza("Smg", f"Cantor{i + 1}", (0, y, cielo + 0.004))
        alto = tamano * (0.80 + 0.42 * abre)
        cantor.lathe((0, y, cielo - 0.003), (0, 0, 1), [(0, tamano * 0.92), (0.0035, tamano * 1.00), (0.0060, tamano * 0.86), (0.0085, tamano * 0.94), (0.0110, tamano * 0.72)], "Brass", 8)
        sitio = en((0, y + 0.004, cielo + 0.0060 + alto), ('Z', 180 - (14, 9, 5)[i]), ('X', 10))
        cantor.calavera(sitio, tamano, abre, GLOW, GLOW, 1.4)
        cantor.capucha(sitio, tamano)
        cantor.gem((0, y - tamano * 0.96, cielo + 0.0040), (0.0030, 0.0022, 0.0034), GLOW)

    organo = Pieza("Smg", "Organo")
    # El órgano grande: siete tubos en abanico, detrás del coro.
    centro = Vector((0, 0.2560, 0.0900))
    for k in range(-3, 4):
        a = math.radians(14.5 * k)
        eje = Vector((math.sin(a), 0, math.cos(a)))
        pie, alto, r = centro + eje * 0.0300, (0.0660, 0.0610, 0.0540, 0.0460)[abs(k)], 0.0060 - 0.0003 * abs(k)
        organo.lathe(pie, eje, [(0, r * 0.45), (0.0170, r), (alto, r), (alto, r * 0.72), (alto - 0.0025, r * 0.72)], "Brass", 8)
        organo.lathe(pie + eje * (alto - 0.0040), eje, [(0, r * 0.74), (0.0012, r * 0.74)], GLOW, 8)
        boca = Matrix.Translation(pie + eje * 0.0240 - Vector((0, r * 0.86, 0))) @ Matrix((Vector((math.cos(a), 0, -math.sin(a))), eje, Vector((0, -1, 0)))).transposed().to_4x4()
        organo.lamina([(-r * 0.70, 0), (r * 0.70, 0), (r * 0.70, 0.0060), (0, 0.0100), (-r * 0.70, 0.0060)], 0.0016, "Hole", boca)
        organo.lamina([(-r * 0.42, 0.0008), (r * 0.42, 0.0008), (r * 0.42, 0.0050), (0, 0.0078), (-r * 0.42, 0.0050)], 0.0026, GLOW, boca)
    for radio, y, material, grueso in ((0.0470, -0.0072, DARK, 0.0036), (0.0600, -0.0064, "Brass", 0.0026)):  # Las cinchas del abanico.
        arco = [centro + Vector((radio * math.sin(math.radians(g)), y, radio * math.cos(math.radians(g)))) for g in range(-52, 53, 13)]
        organo.sweep([(p, grueso * (0.6 if i in (0, len(arco) - 1) else 1.0)) for i, p in enumerate(arco)], material, 4)
    # Los tubos de los costados, en escalera: cada uno empieza por delante del de abajo y acaba en punta por detrás.
    for lado in (-1, 1):
        x = lado * 0.0335
        for k in range(4):
            z, pie, fin, r = 0.0765 + 0.0138 * k, 0.1960 + 0.0190 * k, 0.3080 + 0.0260 * k, 0.0072
            organo.lathe((x, pie, z), (0, 1, 0), [(0, 0.0016), (0.0200, r), (0.0230, r * 1.14), (0.0265, r * 1.14), (0.0275, r), (fin - pie, r), (fin - pie, r * 0.70), (fin - pie - 0.0020, r * 0.70)], "Brass", 8)
            organo.lathe((x, fin - 0.0030, z), (0, 1, 0), [(0, r * 0.73), (0.0010, r * 0.73)], GLOW, 8)
            # La boca del tubo, vuelta hacia arriba: el labio y la voz.
            a = math.radians(35)
            for hondo, y, talla, material in ((r - 0.0014, 0.0385, (0.0036, 0.0150, 0.0080), "Hole"), (r - 0.0006, 0.0375, (0.0036, 0.0100, 0.0050), GLOW)):
                organo.box((x + lado * hondo * math.cos(a), pie + y, z + hondo * math.sin(a)), talla, material, 0.0, (0, -lado * 35, 0))
        for y in (0.2760, 0.3080):  # Las abrazaderas siguen la escalera.
            organo.box((x - lado * 0.0010, y, 0.0970), (0.0176, 0.0070, 0.0820), "Steel", 0.0020, (-math.degrees(math.atan2(0.0190, 0.0138)), 0, 0))
            for z in (0.0830, 0.1110):
                organo.lathe((x + lado * 0.0074, y + (z - 0.0970) * 0.0190 / 0.0138, z), (lado, 0, 0), [(0, 0.0032), (0.0022, 0.0020)], "Brass", 6)

    # La trompeta de la boca.
    organo.lathe((0, 0.3600, 0.1020), (0, 1, 0), [(0, 0.0122), (0.0060, 0.0138), (0.0090, 0.0118), (0.0220, 0.0134), (0.0330, 0.0180), (0.0400, 0.0252), (0.0425, 0.0252), (0.0380, 0.0185), (0.0260, 0.0122)], "Brass", 12)
    organo.aro((0, 0.3860, 0.1020), (0, 1, 0), 0.0150, 0.0030, GLOW, 12, 0.0030)

    # En el cajón, tres vidrieras con sus tubos encendidos y dos rosetones. El cerco sobresale y lo de dentro va hundido: el jugador las ve muy de lado.
    vidrieras = Pieza("Smg", "Vidrieras")
    for lado in (-1, 1):
        def plano(y, z):
            return costado(lado * 0.01545, y, z, lado)
        for y, ancho, alto, tubos in ((0.0190, 0.0230, 0.0255, 2), (0.0500, 0.0300, 0.0315, 3), (0.0810, 0.0230, 0.0255, 2)):
            sitio = plano(y, 0.0850)
            vidrieras.marco(ojiva(ancho, alto), 0.0022, 0.0021, "Brass", sitio)
            vidrieras.lamina(encoge(ojiva(ancho, alto), 0.0010), 0.0005, "Hole", sitio)
            paso = (ancho - 0.0056) / tubos
            for k in range(tubos):
                u = (k - (tubos - 1) / 2) * paso
                sube = alto - 0.0075 - abs(u) * 0.62
                vidrieras.lamina([(u - paso * 0.36, 0.0036), (u + paso * 0.36, 0.0036), (u + paso * 0.36, sube - paso * 0.45), (u, sube), (u - paso * 0.36, sube - paso * 0.45)], 0.0013, GLOW, sitio)
        vidrieras.lamina([(-0.0480, 0), (0.0480, 0), (0.0460, 0.0032), (-0.0460, 0.0032)], 0.0030, "Brass", plano(0.0500, 0.0822))
        for y in (0.0345, 0.0655):  # Pináculos entre ventana y ventana.
            vidrieras.lamina([(-0.0014, 0), (0.0014, 0), (0.0014, 0.0230), (0, 0.0290), (-0.0014, 0.0230)], 0.0027, "Brass", plano(y, 0.0850))
        for y, z, r in ((0.1275, 0.0880, 0.0136), (-0.0190, 0.1000, 0.0112)):
            sitio = plano(y, z)
            vidrieras.marco(redonda(r, 12, 15), 0.0022, 0.0021, "Brass", sitio)
            vidrieras.lamina(redonda(r - 0.0010, 12, 15), 0.0005, "Hole", sitio)
            for a in ronda(6, 90):
                petalo = [(0.34, 0), (0.56, 0.17), (0.78, 0), (0.56, -0.17)]
                vidrieras.lamina([(r * (p * math.cos(a) - q * math.sin(a)), r * (p * math.sin(a) + q * math.cos(a))) for p, q in petalo], 0.0013, GLOW, sitio)
            vidrieras.lamina(redonda(r * 0.24, 6), 0.0019, CORE, sitio)

    # El canto escrito en la culata: el pentagrama sigue la caída del tubo y las notas brillan. Van clavadas: el tubo se mete por arriba.
    def pauta(y, sube=0.0):
        return (y, 0.1042 + (y + 0.110) * 0.150 + sube)
    for lado in (-1, 1):
        cara = costado(lado * 0.0095, 0, 0, lado)
        for k in range(3):
            vidrieras.tira([pauta(y, -0.0004 + 0.0021 * k) for y in (-0.0830, -0.1200, -0.1600, -0.1950)], [0.0007] * 4, 0.0030, "Brass", cara)
        for k, (y, sube) in enumerate(((-0.0900, 0.0000), (-0.1000, 0.0021), (-0.1100, 0.0010), (-0.1230, 0.0030), (-0.1330, 0.0016), (-0.1460, 0.0000), (-0.1560, 0.0021), (-0.1690, 0.0010), (-0.1800, 0.0026))):
            u, v = pauta(y, sube)
            vidrieras.lamina([(u + a * 0.0024 + b * 0.0006, v + b * 0.0016) for a, b in redonda(1.0, 8)], 0.0036, GLOW, cara)
            if lado > 0:  # Por el otro costado asomarían los palos por encima del tubo.
                continue
            vidrieras.tira([(u + 0.0019, v), (u + 0.0019, v + 0.0060)], [0.0008, 0.0008], 0.0035, GLOW, cara)
            if k % 3 == 1:  # Las corcheas van unidas de dos en dos.
                w, h = pauta(y - 0.0100, (0.0010, 0.0016, 0.0010)[k // 3])
                vidrieras.tira([(u + 0.0019, v + 0.0054), (w + 0.0019, h + 0.0054)], [0.0016, 0.0016], 0.0035, GLOW, cara)

    cargador = Pieza("Smg_Mag", "Cargador")
    for lado in (-1, 1):
        for k, z in enumerate((-0.1060, -0.0700, -0.0340)):
            sitio = costado(lado * 0.0143, 0.1570 + (z + 0.034) * -0.085, z, lado)
            cargador.marco(ojiva(0.0220, 0.0300), 0.0020, 0.0014, "Brass", sitio)
            cargador.lamina(encoge(ojiva(0.0220, 0.0300), 0.0034), 0.0009, GLOW, sitio)
    cargador.box((0, 0.1600, -0.1530), (0.0350, 0.0640, 0.0100), "Brass", 0.0030, (-5, 0, 0))
    for lado in (-1, 1):
        for y in (0.1390, 0.1810):
            cargador.pincho((lado * 0.0110, y, -0.1560), (lado * 0.0170, y + (y - 0.16) * 0.25, -0.1730), 0.0050, "Bone", 5)

    # Una campanilla, colgada del tubo de la culata.
    pivote = (-0.0150, -0.0760, 0.1000)
    cuelga = Pieza("Smg", "Cuelga1", pivote)
    cuelga.aro(pivote, (0, 1, 0), 0.0036, 0.0013, "Brass", 8, 0.0014)
    marco = percha("Smg", pivote)
    cuelga.cadena([marco @ Vector((0, -0.0020 - 0.0050 * k, 0)) for k in range(4)], 0.0008)
    abajo = marco.to_3x3() @ Vector((0, -1, 0))
    cuelga.lathe(marco @ Vector((0, -0.0170, 0)), abajo, [(0, 0.0014), (0.0012, 0.0030), (0.0040, 0.0040), (0.0085, 0.0046), (0.0115, 0.0066), (0.0125, 0.0066), (0.0110, 0.0048)], "Brass", 8)
    cuelga.lathe(marco @ Vector((0, -0.0212, 0)), abajo, [(0, 0.0044), (0.0014, 0.0045)], GLOW, 8)
    cuelga.gem(tuple(marco @ Vector((0, -0.0305, 0))), (0.0024, 0.0024, 0.0030), CORE)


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
        for objeto in objetos:
            arm.bake_light([objeto])
        exportar(raiz, arma, objetos)


if __name__ == "__main__":
    main()
