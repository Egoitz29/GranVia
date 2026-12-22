"""
Las tomas de la motosierra: sacarla de un tirón de cuerda (ChainsawDraw), volver a arrancarla si se ha calado (ChainsawStart) y los
tres tajos (ChainsawVertical, ChainsawDiagonal, ChainsawHorizontal). Las reproduce ChainsawRig.

    crear     Monta las tomas con los números de aquí en ChainsawTomas.blend (rehacerlas pisa los retoques):
              blender --background --factory-startup --python Tools/Blender/tomas_chainsaw.py -- crear
    exportar  Lleva al juego las del .blend, con lo que se haya retocado:
              blender --background --factory-startup Tools/Blender/ChainsawTomas.blend --python Tools/Blender/tomas_chainsaw.py -- exportar

En el .blend se ven como en el juego desde la cámara "Camara" (Numpad 0). Qué es cada cosa y qué se puede tocar: tomas.py.
"""

import math
import os
import sys

import numpy as np
from mathutils import Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)
from tomas import Camino, Curva, Golpe, Movimiento, Recorrido, Suave, Toma, cam, main, paso, soporte  # noqa: E402

ARMA = "Chainsaw"
REPOSO = ((0.23, -0.30, 0.36), (-15, -24, 8))  # restPosition y restRotation de ChainsawMotion.
PIEZAS = ("Pull",)
TIRADOR = (-0.086, 0.104, 0.044)


def agarres(coger):
    """La izquierda en el tirador de la cuerda: el puño de lado, con la palma hacia la carcasa y los dedos por detrás."""
    import bpy
    import empunar
    cuerda = bpy.data.objects["Chainsaw_Rope"].constraints.new('STRETCH_TO')  # Como en el juego: del casquillo al tirador.
    cuerda.target, cuerda.rest_length, cuerda.volume = bpy.data.objects["Chainsaw_Pull"], 1.0, 'NO_VOLUME'
    tirador = empunar.arbol([bpy.data.objects["Chainsaw_Pull"]])
    coger("tirador", "L", (-0.26, -0.48, 0.02), center=TIRADOR, fingers=(0.45, 0.88, 0.12), palm=(0.89, -0.45, 0), held=tirador, gun=tirador, thumb="Index2")


class Cuerda(Toma):
    """
    La izquierda tira de la cuerda: el tirador va con la mano mientras tira y, al soltarlo, la cuerda lo recoge de golpe. TIRONES: cuándo
    empieza cada uno, cuándo llega al final y hasta dónde (respecto a la sierra, cámara de brazos); el último lo suelta en SUELTA.
    """

    TIRONES, SUELTA, RECOGE = (), 0, 0.10

    def preparar(self):
        claves = [(0, (0, 0, 0))]
        for n, (sale, llega, hasta) in enumerate(self.TIRONES):
            h = np.array(hasta)
            claves += [(sale, (0, 0, 0)), (sale + 0.4 * (llega - sale), tuple(h * 0.34)), (llega, hasta)]
            if n < len(self.TIRONES) - 1:  # Vuelve con la mano.
                claves += [(llega + 0.05, tuple(h * 0.96)), (self.TIRONES[n + 1][0] - 0.08, (0, 0, 0))]
        self.tiron = Suave(Curva(*claves), 0.007)
        self.mango = self.e.punto(*TIRADOR)

    def cuerda(self, t):
        """Lo que está sacado el tirador."""
        if t <= self.SUELTA:
            return self.tiron(t)
        x = (t - self.SUELTA) / self.RECOGE  # Vuelve sola, cada vez más deprisa, y rebota contra el casquillo.
        fuera = self.tiron(self.SUELTA)
        return fuera * (1 - x * x) if x < 1 else fuera * 0.07 * abs(math.sin(math.pi * (x - 1) * 1.6)) * math.exp(-2.2 * (x - 1))

    def tira(self, t):
        saca = self.cuerda(t)
        inclina = soporte((0, 0, 0), (0, 0, -60 * saca[0]))  # Se inclina con la cuerda.
        return self.mueve(t) @ Matrix.Translation(self.mango + cam(*saca)) @ inclina @ Matrix.Translation(-self.mango)

    def palma(self, lado, t):
        return self.izquierda(t) if lado == "L" else super().palma(lado, t)

    def lejos(self, lado, t):
        return None if lado == "L" else 0

    def dedos(self, lado, t):
        return self.dedos_l(t) if lado == "L" else self.dedos_r(t)

    def pieza(self, nombre, t):
        return self.tira(t)


class Sacar(Cuerda):
    """La derecha la sube por el asa de atrás; la izquierda llega al tirador, arranca el motor de un tirón, suelta la cuerda y agarra el asa de delante."""

    NOMBRE, JUEGO = "Saque", "Draw"
    COGE, TIRA, ARRANCA, SUELTA, AGARRA, FIN = 0.33, 0.41, 0.51, 0.53, 0.82, 1.25
    TIRONES = ((TIRA, ARRANCA, (-0.30, 0.015, -0.06)),)
    MOMENTOS = {"tira": TIRA, "arranca": ARRANCA, "agarra": AGARRA}

    def preparar(self):
        super().preparar()
        e, izq = self.e, self.e.manos["L"]
        lugar = Suave(Curva((0, (0.10, -0.42, -0.10)), (0.08, (0.05, -0.20, -0.04)), (0.21, (-0.035, 0.150, 0.03)), (self.COGE, (-0.030, 0.130, 0.03)), (self.TIRA, (-0.045, 0.135, 0.05)),
                            (self.ARRANCA, (0.020, 0.105, 0.06)), (0.64, (-0.010, 0.120, 0.02)), (self.AGARRA, (-0.020, 0.100, 0.01)), (1.02, (0.003, -0.008, 0)), (1.14, (0, 0.001, 0)), (self.FIN, (0, 0, 0))), 0.014)
        giro = Suave(Curva((0, (44, -4, -36)), (0.08, (24, -8, -30)), (0.21, (-9, -19, -12)), (self.COGE, (-5, -17, -14)), (self.TIRA, (-2, -13, -11)),
                           (self.ARRANCA, (5, -22, -21)), (0.64, (-10, -16, -10)), (self.AGARRA, (-7, -11, -6)), (1.02, (1.8, 0.5, 1)), (1.14, (-0.3, 0, 0)), (self.FIN, (0, 0, 0))), 0.014)
        self.mueve = Movimiento(e.punto(0, 0.120, 0.030), lugar, giro, [
            Golpe(self.COGE, (0.08, 0, 0.04), (0, 15, -15), 4.0, 0.45),
            Golpe(self.ARRANCA, (0.10, 0.20, -0.25), (-80, 25, 60), 3.0, 0.32),
            Golpe(self.SUELTA + self.RECOGE, (0.12, 0, 0.05), (0, 18, -30), 4.5, 0.42),
            Golpe(self.AGARRA, (0.14, -0.14, 0.12), (30, 15, -40), 3.6, 0.42)])
        self.izquierda = (Camino()
                          .por(0.04, izq.en((-0.36, -0.44, 0.22), (0.55, 0.60, 0.58), (0.80, -0.35, 0.10)))
                          .por(0.20, izq.en((-0.10, -0.20, 0.38), (0.42, 0.42, 0.80), (0.88, -0.10, -0.35)))
                          .pega(self.COGE, self.SUELTA, self.coge("L", "tirador", self.tira), llega=(0.7, 0.1, 0.35), sale=(-0.5, -0.1, -0.05))
                          .por(0.66, izq.en((-0.115, -0.045, 0.40), (0.10, 0.72, 0.68), (0.95, 0.05, -0.20)))
                          .pega(self.AGARRA, self.FIN, self.coge("L"), llega=(0.9, -0.25, 0.25)))
        self.dedos_l = self.posturas("L", (0.04, "suelta"), (0.13, "suelta"), (0.23, "abierta", -1), (self.COGE - 0.035, "abierta"), (self.COGE + 0.035, "tirador"), (self.SUELTA - 0.03, "tirador"),
                                     (self.SUELTA + 0.045, "abierta", 0), (0.66, "suelta", 0), (self.AGARRA - 0.055, "abierta", 0), (self.AGARRA + 0.030, ""), (self.FIN, ""))
        self.dedos_r = self.posturas("R", (0, ""), (0.88, ""), (0.97, self.floja("R", 0.22), -1), (1.08, "", 1), (self.FIN, ""), turno=0.020)


class Arrancar(Cuerda):
    """Calada: la izquierda suelta el asa, tira de la cuerda (el motor solo tose), vuelve a tirar con más ganas, arranca y vuelve al asa."""

    NOMBRE, JUEGO = "Arranque", "Start"
    DEJA, COGE, TIRA1, TOSE, TIRA2, ARRANCA, SUELTA, AGARRA, LISTA, FIN = 0.07, 0.26, 0.34, 0.43, 0.72, 0.82, 0.84, 1.14, 1.20, 1.56
    TIRONES = ((TIRA1, TOSE, (-0.22, 0.010, -0.05)), (TIRA2, ARRANCA, (-0.32, 0.020, -0.07)))
    MOMENTOS = {"tira": TIRA1, "tira2": TIRA2, "arranca": ARRANCA, "agarra": AGARRA, "lista": LISTA}

    def preparar(self):
        super().preparar()
        e, izq = self.e, self.e.manos["L"]
        lugar = Suave(Curva((0, (0, 0, 0)), (0.07, (0, -0.010, 0)), (self.COGE, (-0.030, 0.125, 0.03)), (self.TIRA1, (-0.042, 0.132, 0.045)), (self.TOSE, (0.012, 0.108, 0.05)),
                            (0.62, (-0.030, 0.130, 0.03)), (self.TIRA2, (-0.055, 0.142, 0.055)), (self.ARRANCA, (0.026, 0.104, 0.065)), (0.96, (-0.010, 0.122, 0.02)), (self.AGARRA, (-0.020, 0.095, 0.01)),
                            (1.34, (0.003, -0.008, 0)), (1.46, (0, 0.001, 0)), (self.FIN, (0, 0, 0))), 0.015)
        giro = Suave(Curva((0, (0, 0, 0)), (0.07, (2, 0, -1)), (self.COGE, (-5, -17, -14)), (self.TIRA1, (-3, -14, -11)), (self.TOSE, (4, -21, -19)),
                           (0.62, (-5, -16, -13)), (self.TIRA2, (0, -11, -9)), (self.ARRANCA, (6, -23, -23)), (0.96, (-10, -16, -10)), (self.AGARRA, (-7, -11, -6)),
                           (1.34, (1.8, 0.5, 1)), (1.46, (-0.3, 0, 0)), (self.FIN, (0, 0, 0))), 0.015)
        self.mueve = Movimiento(e.punto(0, 0.120, 0.030), lugar, giro, [
            Golpe(self.COGE, (0.08, 0, 0.04), (0, 15, -15), 4.0, 0.45),
            Golpe(self.TOSE, (0.06, 0.12, -0.10), (-45, 20, 35), 5.0, 0.30),  # Tose y se queda.
            Golpe(self.ARRANCA, (0.10, 0.22, -0.28), (-90, 25, 65), 3.0, 0.32),
            Golpe(self.SUELTA + self.RECOGE, (0.12, 0, 0.05), (0, 18, -30), 4.5, 0.42),
            Golpe(self.AGARRA, (0.14, -0.14, 0.12), (30, 15, -40), 3.6, 0.42)])
        self.izquierda = (Camino()
                          .pega(0, self.DEJA, self.coge("L"), sale=(-0.45, 0.10, -0.10))
                          .pega(self.COGE, self.SUELTA, self.coge("L", "tirador", self.tira), llega=(0.7, 0.1, 0.35), sale=(-0.5, -0.1, -0.05))
                          .por(0.98, izq.en((-0.115, -0.045, 0.40), (0.10, 0.72, 0.68), (0.95, 0.05, -0.20)))
                          .pega(self.AGARRA, self.FIN, self.coge("L"), llega=(0.9, -0.25, 0.25)))
        self.dedos_l = self.posturas("L", (0, ""), (0.02, ""), (0.12, "abierta", -1), (self.COGE - 0.035, "abierta"), (self.COGE + 0.035, "tirador"), (self.SUELTA - 0.03, "tirador"),
                                     (self.SUELTA + 0.045, "abierta", 0), (0.98, "suelta", 0), (self.AGARRA - 0.055, "abierta", 0), (self.AGARRA + 0.030, ""), (self.FIN, ""))
        self.dedos_r = self.posturas("R", (0, ""), (1.20, ""), (1.29, self.floja("R", 0.22), -1), (1.40, "", 1), (self.FIN, ""), turno=0.020)


class Tajo(Toma):
    """
    Un tajo con las dos manos en sus asas: coge impulso, cae de golpe, la espada pasa mordiendo (GOLPE: ahí corta) y al soltarse da un
    respingo y vuelve. Desde SIGUE se puede encadenar otro; en LISTA ya no manda el tajo.
    """

    ARRIBA, GOLPE, SIGUE, LISTA, FIN = 0, 0, 0, 0, 0
    POSTURAS, SACUDE = (), ()

    def preparar(self):
        e = self.e
        self.mueve = Recorrido(e.reposo, e.punto(0, 0.120, 0.030), *self.POSTURAS, golpes=[Golpe(*g) for g in self.SACUDE])
        vuelve = self.SIGUE + 0.45 * (self.FIN - self.SIGUE)
        claves = ((0, ""), (self.ARRIBA - 0.03, self.floja, 0.20, -1), (self.GOLPE - 0.02, ""), (self.SIGUE, ""), (vuelve, self.floja, 0.28, -1), (vuelve + 0.13, ""), (self.FIN + 0.10, ""))
        self.dedos_de = {lado: self.posturas(lado, *((c[0], c[1](lado, c[2]), c[3]) if callable(c[1]) else c for c in claves), turno=0.012) for lado in "RL"}

    def codo(self, lado, t):
        """Al coger impulso el cuerpo se gira hacia la derecha: el hombro izquierdo baja y se adelanta; el codo izquierdo, hacia fuera."""
        gira = paso(0, self.ARRIBA, t) * (1 - paso(self.ARRIBA, self.SIGUE, t))
        fuera = paso(0, 0.12, t) * (1 - paso(self.SIGUE, self.SIGUE + 0.25, t))
        if lado == "R":
            return self.e.codo(lado, self.palma(lado, t))
        return self.e.codo(lado, self.palma(lado, t), None, (0.10 * gira, -0.10 * gira, 0.08 * gira), (-0.45 - 0.55 * fuera, -1, -0.15))

    def dedos(self, lado, t):
        return self.dedos_de[lado](t)


class Vertical(Tajo):
    """De arriba abajo: la sube por encima del hombro y la deja caer con todo el peso."""

    NOMBRE = JUEGO = "Vertical"
    ARRIBA, GOLPE, SIGUE, LISTA, FIN = 0.225, 0.335, 0.46, 0.62, 0.92
    MOMENTOS = {"golpe": GOLPE, "sigue": SIGUE, "lista": LISTA}
    POSTURAS = ((0, *REPOSO), (0.10, (0.240, -0.255, 0.350), (-36, -21, 6)), (0.19, (0.232, -0.205, 0.342), (-55, -17, 2)), (ARRIBA, (0.230, -0.197, 0.332), (-60, -16, 1)),
                (GOLPE, (0.245, -0.222, 0.440), (-5, -17, 2)), (0.385, (0.238, -0.270, 0.492), (11, -17, 2)), (SIGUE, (0.236, -0.282, 0.490), (15, -17, 3)),
                (0.56, (0.240, -0.262, 0.405), (-13, -21, 5)), (0.72, (0.232, -0.294, 0.356), (-17.5, -25, 9)), (0.84, (0.2295, -0.3010, 0.3605), (-14.7, -23.9, 7.9)), (FIN, *REPOSO))
    SACUDE = ((GOLPE, (0.03, 0.30, -0.35), (-60, 15, 25), 4.2, 0.32), (0.47, (0.05, 0.10, -0.15), (-50, 0, 30), 3.4, 0.40))


class Diagonal(Tajo):
    """De arriba a la derecha abajo a la izquierda."""

    NOMBRE = JUEGO = "Diagonal"
    ARRIBA, GOLPE, SIGUE, LISTA, FIN = 0.175, 0.26, 0.375, 0.52, 0.84
    MOMENTOS = {"golpe": GOLPE, "sigue": SIGUE, "lista": LISTA}
    POSTURAS = ((0, *REPOSO), (0.08, (0.250, -0.262, 0.350), (-32, -14, -6)), (0.145, (0.272, -0.222, 0.350), (-47, 0, -21)), (ARRIBA, (0.276, -0.215, 0.342), (-50, 3, -25)),
                (GOLPE, (0.225, -0.225, 0.445), (-5, -20, -28)), (0.31, (0.150, -0.272, 0.478), (9, -36, -24)), (SIGUE, (0.128, -0.283, 0.468), (12, -42, -20)),
                (0.47, (0.170, -0.265, 0.400), (-10, -36, -3)), (0.63, (0.233, -0.295, 0.356), (-17, -23, 9.5)), (0.75, (0.2295, -0.3010, 0.3605), (-14.7, -24.1, 7.8)), (FIN, *REPOSO))
    SACUDE = ((GOLPE, (0.20, 0.22, -0.30), (-45, 30, 30), 4.2, 0.32), (0.385, (0.10, 0.08, -0.12), (-35, 25, 25), 3.4, 0.40))


class Horizontal(Tajo):
    """De derecha a izquierda, con la espada tumbada."""

    NOMBRE = JUEGO = "Horizontal"
    ARRIBA, GOLPE, SIGUE, LISTA, FIN = 0.165, 0.25, 0.36, 0.50, 0.84
    MOMENTOS = {"golpe": GOLPE, "sigue": SIGUE, "lista": LISTA}
    POSTURAS = ((0, *REPOSO), (0.075, (0.256, -0.290, 0.345), (-26, 2, 18)), (0.135, (0.284, -0.280, 0.336), (-31, 26, 27)), (ARRIBA, (0.290, -0.277, 0.330), (-31, 32, 29)),
                (0.212, (0.270, -0.262, 0.385), (-17, 15, 33)), (GOLPE, (0.224, -0.250, 0.440), (-12, -12, 35)), (0.30, (0.142, -0.250, 0.470), (-9, -43, 35)), (SIGUE, (0.114, -0.254, 0.462), (-8, -53, 32)),
                (0.455, (0.165, -0.268, 0.400), (-14, -39, 20)), (0.62, (0.233, -0.295, 0.356), (-17, -23, 7)), (0.74, (0.2295, -0.3010, 0.3605), (-14.8, -24.1, 8.2)), (FIN, *REPOSO))
    SACUDE = ((GOLPE, (0.35, 0.05, -0.28), (-20, 50, -25), 4.2, 0.32), (0.37, (0.14, 0.05, -0.12), (-20, 30, -20), 3.4, 0.40))


TOMAS = (Sacar, Arrancar, Vertical, Diagonal, Horizontal)

if __name__ == "__main__":
    main(__doc__, os.path.join(HERE, "ChainsawTomas.blend"), ARMA, REPOSO, TOMAS, PIEZAS, agarres)
