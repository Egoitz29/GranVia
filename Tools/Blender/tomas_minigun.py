"""
Las tomas de la minigun: sacarla (MinigunDraw) y cambiarle la caja (MinigunReload). Las reproduce MinigunRig.

    crear     Monta las tomas con los números de aquí en MinigunTomas.blend (rehacerlas pisa los retoques):
              blender --background --factory-startup --python Tools/Blender/tomas_minigun.py -- crear
    exportar  Lleva al juego las del .blend, con lo que se haya retocado:
              blender --background --factory-startup Tools/Blender/MinigunTomas.blend --python Tools/Blender/tomas_minigun.py -- exportar

En el .blend se ven como en el juego desde la cámara "Camara" (Numpad 0). Qué es cada cosa y qué se puede tocar: tomas.py.
"""

import os
import sys

from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)
from tomas import Camino, Curva, Golpe, Movimiento, Suave, Toma, main  # noqa: E402

ARMA = "Minigun"
REPOSO = ((0.24, -0.40, 0.48), (-3, -14, 6))  # restPosition y restRotation de MinigunMotion.
PIEZAS = ("Mag",)


def agarres(coger):
    """La derecha coge la caja de munición por fuera: la palma en el costado, los dedos doblando la esquina de delante y el pulgar en la tapa."""
    import bpy
    import empunar
    caja = empunar.arbol([bpy.data.objects["Minigun_Mag"]])
    coger("caja", "R", (0.46, -0.50, 0.05), center=(0.150, 0.140, -0.034), fingers=(-0.10, 0.96, -0.24), palm=(-0.99, -0.10, 0.02), held=caja,
          thumb=(0.108, 0.088, 0.045))
    coger("palmada", "R", (0.46, -0.50, 0.05), center=(0.150, 0.112, -0.020), fingers=(-0.02, 0.90, 0.42), palm=(-1, 0, 0), held=caja)


class Sacar(Toma):
    """La derecha la sube a pulso por el asa; la izquierda llega abierta, agarra el puño de delante y entre las dos la asientan."""

    NOMBRE, JUEGO = "Saque", "Draw"
    COGE, FIN = 0.46, 1.10
    MOMENTOS = {"coge": COGE}

    def preparar(self):
        e, c, f = self.e, self.COGE, self.FIN
        lugar = Suave(Curva((0, (0.10, -0.36, -0.10)), (0.08, (0.05, -0.17, -0.05)), (0.20, (-0.090, 0.150, 0.010)), (0.31, (-0.140, 0.185, 0.010)), (c, (-0.135, 0.160, 0.010)),
                            (0.60, (-0.060, 0.120, 0.010)), (0.83, (0.003, -0.012, 0)), (0.98, (0, 0.002, 0)), (f, (0, 0, 0))), 0.014)
        giro = Suave(Curva((0, (42, -12, -34)), (0.08, (22, -6, -37)), (0.20, (-9, 6, -44)), (0.31, (-13, 7, -46)), (c, (-9, 6, -43)),
                           (0.60, (-6, 4, -27)), (0.83, (1.6, 0, 2.2)), (0.98, (-0.4, 0, -0.4)), (f, (0, 0, 0))), 0.014)
        self.mueve = Movimiento(e.punto(0, 0.112, 0.120), lugar, giro, [Golpe(c, (0.05, -0.36, 0.10), (75, -20, 90), 3.2, 0.40), Golpe(0.80, (0, -0.10, 0), (-24, 0, 0), 3.4, 0.45)])
        izq = e.manos["L"]
        self.izquierda = (Camino()
                          .por(0.10, izq.en((-0.34, -0.42, 0.24), (0.45, 0.65, 0.60), (0.75, -0.30, 0.10)))
                          .por(0.30, izq.en((-0.17, -0.20, 0.42), (0.42, 0.45, 0.78), (0.85, -0.25, -0.20)))
                          .pega(c, f, self.coge("L"), llega=(0.9, 0.35, 0.8)))
        self.dedos_l = self.posturas("L", (0.10, "suelta"), (0.24, "suelta"), (0.35, "abierta", -1), (c - 0.045, "abierta"), (c + 0.030, ""), (f, ""))
        self.dedos_r = self.posturas("R", (0, ""), (0.50, ""), (0.60, self.floja("R"), -1), (0.72, "", 1), (f, ""), turno=0.022)

    def palma(self, lado, t):
        return self.izquierda(t) if lado == "L" else super().palma(lado, t)

    def lejos(self, lado, t):
        return None if lado == "L" else 0

    def dedos(self, lado, t):
        return self.dedos_l(t) if lado == "L" else self.dedos_r(t)


class Recargar(Toma):
    """
    La izquierda aguanta el arma ladeada; la derecha suelta el asa, arranca la caja vacía de un tirón y la tira, trae la nueva de
    abajo, la encaja de un golpe, le da una palmada y vuelve al asa.
    """

    NOMBRE, JUEGO = "Recarga", "Reload"
    SUELTA, COGE, FUERA, TIRA, TRAE, TOCA, DENTRO, PALMADA, ASA, LISTA, FIN = 0.10, 0.33, 0.42, 0.62, 0.95, 1.44, 1.77, 2.02, 2.50, 2.58, 2.88
    MOMENTOS = {"fuera": FUERA, "toca": TOCA, "dentro": DENTRO, "palmada": PALMADA, "asa": ASA, "lista": LISTA}

    def preparar(self):
        e, der = self.e, self.e.manos["R"]
        lugar = Suave(Curva((0, (0, 0, 0)), (0.09, (0.004, -0.014, 0)), (0.36, (-0.130, 0.140, -0.02)), (0.52, (-0.155, 0.172, -0.02)), (0.85, (-0.135, 0.145, -0.02)), (1.22, (-0.130, 0.160, -0.02)),
                            (1.67, (-0.140, 0.135, -0.02)), (1.90, (-0.145, 0.160, -0.02)), (2.18, (-0.110, 0.125, -0.015)), (2.52, (-0.022, 0.030, 0)), (2.68, (0.001, -0.006, 0)), (self.FIN, (0, 0, 0))), 0.018)
        giro = Suave(Curva((0, (0, 0, 0)), (0.09, (2.5, 0, -4)), (0.36, (-8, 13, 38)), (0.52, (-13, 15, 47)), (0.85, (-7, 12, 39)), (1.22, (-10, 15, 45)),
                           (1.67, (-5, 12, 38)), (1.90, (-9, 14, 43)), (2.18, (-6, 10, 31)), (2.52, (-2, 2, 4)), (2.68, (0.8, 0, -1.2)), (self.FIN, (0, 0, 0))), 0.018)
        self.mueve = Movimiento(e.punto(0, 0.150, 0.100), lugar, giro, [
            Golpe(self.COGE, (-0.10, 0, 0), (0, -20, 30), 4.0, 0.40),
            Golpe(self.FUERA, (-0.16, 0.24, 0), (-40, -25, 60), 3.0, 0.38),
            Golpe(self.TOCA, (-0.03, 0.10, 0), (-20, 0, -18), 4.2, 0.45),
            Golpe(self.DENTRO, (-0.10, 0.52, 0.05), (-95, 15, -70), 3.4, 0.36),
            Golpe(self.PALMADA, (-0.26, 0.05, 0), (10, -45, 55), 4.2, 0.42),
            Golpe(self.ASA, (0, -0.16, 0), (20, 0, -34), 4.0, 0.45)])
        caja = e.punto(0.086, 0.120, -0.024)

        # La caja en la mano: sale hacia fuera y abajo, se suelta con impulso y cae; la nueva sube desde abajo, tantea y encaja.
        aqui, fuera, tira, trae, toca, dentro = self.mueve, self.FUERA, self.TIRA, self.TRAE, self.TOCA, self.DENTRO
        vieja = Movimiento(caja, Curva((fuera, (0, 0, 0)), (fuera + 0.09, (0.070, -0.045, -0.02)), (tira, (0.175, -0.300, -0.10), (0.6, -2.4, -0.5)), sigue=True),
                           Curva((fuera, (0, 0, 0)), (fuera + 0.09, (6, 10, -10)), (tira, (22, 28, -40), (140, 60, -260)), sigue=True))
        nueva = Movimiento(caja, Suave(Curva((trae, (-0.050, -0.500, -0.17)), (trae + 0.25, (0.050, -0.165, -0.035)), (toca, (0.010, -0.047, 0.004)), (dentro - 0.12, (0.016, -0.080, 0.002)), (dentro, (0, 0, 0), (0, 1.6, 0))), 0.008),
                           Suave(Curva((trae, (34, 20, -10)), (trae + 0.25, (16, 9, -16)), (toca, (-5, 2, 3)), (dentro - 0.12, (5, 1, -3)), (dentro, (0, 0, 0))), 0.008))
        self.vieja = lambda t: aqui(max(t, fuera)) @ vieja(t) if t < tira else aqui(tira) @ vieja(t)
        self.nueva = lambda t: aqui(t) @ nueva(t)

        self.derecha = (Camino()
                        .pega(0, self.SUELTA, self.coge("R"), sale=(0.25, 0.35, -0.10))
                        .pega(self.COGE, tira, self.coge("R", "caja", self.vieja), llega=(-0.8, -0.5, 0.2), sale=(-0.2, 0.9, 0.2))
                        .por(0.77, der.en((0.34, -0.50, 0.32), (-0.25, 0.20, 0.95), (-0.80, 0.30, 0.10)))
                        .pega(trae, dentro + 0.040, self.coge("R", "caja", self.nueva), sale=(0.9, -0.15, -0.2))
                        .por(dentro + 0.120, self.fuera(dentro + 0.120, 0.075))
                        .pega(self.PALMADA, self.PALMADA + 0.02, self.coge("R", "palmada"), llega=(-1.3, 0, 0.1), sale=(0.7, 0.5, -0.2))
                        .pega(self.ASA, self.FIN, self.coge("R"), llega=(0.10, -0.9, 0.10)))
        self.dedos_r = self.posturas("R", (0, ""), (0.05, ""), (0.16, "abierta", -1), (0.27, "abierta"), (0.375, "caja", 1), (tira - 0.05, "caja"), (tira + 0.05, "abierta", -1), (0.77, "suelta"), (0.90, "caja"),
                                     (dentro + 0.01, "caja"), (dentro + 0.12, "plana", 0), (self.PALMADA + 0.03, "plana", 0), (self.PALMADA + 0.17, "abierta", 0), (self.ASA - 0.055, "abierta"), (self.ASA + 0.030, "", 1), (self.FIN, ""))

    def fuera(self, t, separa):
        """La mano apartada de la caja, para darle la palmada."""
        return self.mueve(t) @ Matrix.Translation(self.e.reposo.to_3x3() @ Vector((separa, 0, 0))) @ self.e.reposo @ self.e.agarres["palmada"].palma

    def palma(self, lado, t):
        return self.derecha(t) if lado == "R" else super().palma(lado, t)

    def dedos(self, lado, t):
        return self.dedos_r(t) if lado == "R" else None

    def pieza(self, nombre, t):
        if t < self.FUERA or t >= self.DENTRO:
            return self.mueve(t)
        return self.vieja(t) if t < self.TRAE - 0.05 else self.nueva(max(t, self.TRAE))


TOMAS = (Sacar, Recargar)

if __name__ == "__main__":
    main(__doc__, os.path.join(HERE, "MinigunTomas.blend"), ARMA, REPOSO, TOMAS, PIEZAS, agarres)
