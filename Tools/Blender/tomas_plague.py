"""
Las tomas del báculo de la plaga: sacarlo (PlagueDraw) y disparar (PlagueFire). Las reproduce PlagueRig.

    crear     Monta las tomas con los números de aquí en PlagueTomas.blend (rehacerlas pisa los retoques):
              blender --background --factory-startup --python Tools/Blender/tomas_plague.py -- crear
    exportar  Lleva al juego las del .blend, con lo que se haya retocado:
              blender --background --factory-startup Tools/Blender/PlagueTomas.blend --python Tools/Blender/tomas_plague.py -- exportar

En el .blend se ven como en el juego desde la cámara "Camara" (Numpad 0). Qué es cada cosa y qué se puede tocar: tomas.py.
"""

import math
import os
import sys

from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)
from tomas import Camino, Curva, Golpe, Movimiento, Recorrido, Suave, Toma, main  # noqa: E402

ARMA = "Plague"
REPOSO = ((0.23, -0.25, 0.46), (0, -6, 5))  # restPosition y restRotation de PlagueMotion.
PIEZAS = ()

GARRA = {"Index1": (-6, 0, 12), "Index2": (-46, 0, 0), "Index3": (-34, 0, 0), "Middle1": (-10, 0, 3), "Middle2": (-50, 0, 0), "Middle3": (-36, 0, 0),
         "Ring1": (-14, 0, -6), "Ring2": (-52, 0, 0), "Ring3": (-36, 0, 0), "Pinky1": (-18, 0, -16), "Pinky2": (-50, 0, 0), "Pinky3": (-34, 0, 0),
         "MetaThumb": (4, 0, 16), "Thumb1": (-14, 0, 0), "Thumb2": (-34, 0, 0)}  # Los dedos alrededor del cristal, sin tocarlo.
TENSA = {"Index1": (6, 0, 16), "Index2": (-10, 0, 0), "Index3": (-6, 0, 0), "Middle1": (5, 0, 4), "Middle2": (-12, 0, 0), "Middle3": (-8, 0, 0),
         "Ring1": (2, 0, -8), "Ring2": (-14, 0, 0), "Ring3": (-9, 0, 0), "Pinky1": (-2, 0, -20), "Pinky2": (-16, 0, 0), "Pinky3": (-10, 0, 0),
         "MetaThumb": (14, 0, 24), "Thumb1": (12, 0, 0), "Thumb2": (-2, 0, 0)}  # Abierta del todo.


class Sacar(Toma):
    """
    Sube girando en el aire delante de la palma abierta; la derecha lo caza derecho, le da la vuelta hacia ti y lo planta. La izquierda
    tapa el cristal con los dedos y, al abrirlos, está encendido.
    """

    NOMBRE, JUEGO = "Saque", "Draw"
    COGE, PLANTA, ENCIENDE, FIN = 0.355, 0.515, 0.70, 1.25
    MOMENTOS = {"coge": COGE, "planta": PLANTA, "enciende": ENCIENDE}
    VUELTAS = 1.15

    def preparar(self):
        import create_arsenal_toon as toon
        e, der, izq = self.e, self.e.manos["R"], self.e.manos["L"]
        lleva = e.palma0["R"].inverted() @ e.reposo  # Del hueso de la palma al báculo.

        def con(*como):  # El báculo con la palma ahí: centro, hacia dónde van los dedos, hacia dónde mira.
            return der.en(*como) @ lleva

        c, p, f = self.COGE, self.PLANTA, self.FIN
        self.brazo = Recorrido(e.reposo, e.reposo.translation,
                               (0, con((0.30, -0.62, 0.34), (-0.40, 0.72, 0.56), (-0.55, 0.20, -0.81))),
                               (0.07, con((0.27, -0.37, 0.40), (-0.55, 0.66, 0.50), (-0.45, 0.15, -0.88))),
                               (0.17, con((0.185, -0.150, 0.470), (-0.72, 0.60, 0.35), (-0.40, 0.02, -0.92))),
                               (0.28, con((0.170, -0.120, 0.480), (-0.86, 0.38, 0.34), (-0.36, 0.02, -0.93))),
                               (c, con((0.172, -0.125, 0.475), (-0.90, 0.22, 0.38), (-0.38, 0.0, -0.92))),
                               (0.44, (0.180, -0.115, 0.470), (-8, -20, 6)),
                               (p, (0.180, -0.225, 0.470), (-1, -7, 9)),
                               (0.62, (0.178, -0.218, 0.468), (-3, -8, 10)),
                               (self.ENCIENDE, (0.178, -0.214, 0.468), (-4, -8, 10)),
                               (0.80, (0.184, -0.216, 0.466), (-3, -8, 9)),
                               (1.00, (0.229, -0.2535, 0.460), (1.0, -5.8, 4.6)),
                               (1.12, (0.230, -0.2492, 0.460), (-0.2, -6, 5.1)),
                               (f, *REPOSO),
                               golpes=[Golpe(c, (0.10, -0.12, 0.10), (20, 45, -60), 3.6, 0.40),
                                       Golpe(p, (0.02, -0.34, 0.06), (45, 10, -25), 3.4, 0.36),
                                       Golpe(self.ENCIENDE, (0.10, -0.05, 0.10), (-26, 14, -32), 3.2, 0.36)], sigma=0.015)
        palma = e.palma0["R"]
        largo = (e.reposo.to_3x3() @ Matrix.Rotation(math.radians(-toon.PLAGUE_TILT), 3, 'X') @ Vector((0, 0, 1))).normalized()
        cara = -(palma.to_3x3() @ der.local["Hand"].to_3x3().inverted() @ Vector((0, 0, 1)))  # Hacia dónde mira la palma.
        self.cara = (cara - largo * cara.dot(largo)).normalized()
        self.gira = Suave(Curva((0, -360 * self.VUELTAS), (0.05, -330 * self.VUELTAS), (c, 0), (f, 0)), 0.018)  # Alrededor de lo que mira la palma.
        self.flota = Suave(Curva((0, 0.03), (0.12, 0.034), (0.27, 0.030), (c, 0), (f, 0)), 0.012)  # Lo que lo separa de la palma.

        cristal = Matrix.Rotation(math.radians(-toon.PLAGUE_TILT), 4, 'X') @ Vector((0, 0.004, toon.PLAGUE_CRYSTAL))

        def al_lado(t, dx, dy, dz):
            q = self.mueve(t) @ e.punto(*cristal)
            return q.x + dx, q.z + dy, q.y + dz

        n = self.ENCIENDE
        delante = (0.30, 0.10, 0.95)  # La palma, hacia el cristal: se le ve el dorso.
        self.izquierda = (Camino()
                          .por(0.32, izq.en((-0.24, -0.50, 0.30), (0.40, 0.75, 0.52), (0.55, -0.30, 0.78)))
                          .por(0.47, izq.en(al_lado(0.47, -0.190, -0.190, -0.10), (0.42, 0.84, 0.34), (0.50, -0.05, 0.86)))
                          .por(0.59, izq.en(al_lado(0.59, -0.062, -0.086, -0.078), (0.42, 0.88, 0.22), delante))
                          .por(n, izq.en(al_lado(n, -0.044, -0.076, -0.070), (0.34, 0.92, 0.20), delante))
                          .por(n + 0.09, izq.en(al_lado(n + 0.09, -0.120, -0.092, -0.085), (0.10, 0.97, 0.20), (0.24, 0.0, 0.97)))
                          .por(n + 0.21, izq.en((-0.150, -0.215, 0.40), (0.02, 0.90, 0.42), (0.50, 0.10, 0.86)))
                          .por(n + 0.36, izq.en((-0.26, -0.54, 0.30), (0.20, 0.76, 0.62), (0.70, -0.20, 0.68))))
        self.dedos_l = self.posturas("L", (0.32, "suelta"), (0.42, "suelta"), (0.51, "abierta", -1), (0.585, "abierta", 0), (n - 0.02, GARRA, 1), (n + 0.055, TENSA, 0), (n + 0.12, TENSA, 0),
                                     (n + 0.26, "suelta", 1), (f, "suelta"), turno=0.016)
        self.dedos_r = self.posturas("R", (0, "abierta"), (0.10, "abierta"), (0.20, "plana", 0), (c - 0.065, "plana", 0), (c + 0.012, "", 1), (0.84, ""), (0.93, self.floja("R", 0.30), -1),
                                     (1.05, "", 1), (f + 0.1, ""), turno=0.016)

    def mueve(self, t):
        if t >= self.COGE:
            return self.brazo(t)
        eje = self.e.reposo.translation
        return self.brazo(t) @ Matrix.Translation(eje + self.cara * self.flota(t)) @ Matrix.Rotation(math.radians(self.gira(t)), 4, self.cara) @ Matrix.Translation(-eje)

    def palma(self, lado, t):
        return self.izquierda(t) if lado == "L" else self.brazo(t) @ self.e.palma0["R"]

    def codo(self, lado, t):
        if lado == "R":
            return super().codo(lado, t)
        return self.e.codo(lado, self.palma(lado, t), None, (0.04, -0.15, 0.02), (-0.30, -1, -0.15))  # El hombro, bajo: que no se vea la manga.

    def dedos(self, lado, t):
        return self.dedos_l(t) if lado == "L" else self.dedos_r(t)


class Disparar(Toma):
    """Embiste con el cristal por delante; el rayo lo echa hacia atrás de un tirón y la mano lo recoge y vuelve a cerrar los dedos uno a uno."""

    NOMBRE, JUEGO = "Disparo", "Fire"
    SALE, FIN = 0.05, 0.80
    MOMENTOS = {"sale": SALE}

    def preparar(self):
        e, s = self.e, self.SALE
        lugar = Suave(Curva((0, (0, 0, 0)), (s, (-0.050, 0.034, 0.115)), (0.085, (-0.052, 0.040, 0.105)), (0.20, (0.006, 0.050, -0.050)), (0.30, (0.012, 0.030, -0.045)), (0.46, (-0.004, -0.012, 0.004)),
                            (0.60, (0, 0.003, 0)), (self.FIN, (0, 0, 0))), 0.009)
        giro = Suave(Curva((0, (0, 0, 0)), (s, (27, -6, 4)), (0.085, (25, -7, 5)), (0.20, (-17, 5, -9)), (0.30, (-14, 5, -8)), (0.46, (3.5, -1, 1.5)), (0.60, (-0.8, 0, -0.3)), (self.FIN, (0, 0, 0))), 0.009)
        self.mueve = Movimiento(e.reposo.translation, lugar, giro, [Golpe(0.07, (0.10, 0.20, -0.30), (-70, 20, -45), 5.5, 0.30)])
        self.dedos_r = self.posturas("R", (0, ""), (0.13, ""), (0.22, self.floja("R", 0.42), -1), (0.32, self.floja("R", 0.42), 0), (0.42, "", 1), (self.FIN + 0.1, ""), turno=0.020)
        self.lejos_l = e.palma0["L"]

    def palma(self, lado, t):
        return self.lejos_l if lado == "L" else super().palma(lado, t)

    def dedos(self, lado, t):
        return self.dedos_r(t) if lado == "R" else None


TOMAS = (Sacar, Disparar)

if __name__ == "__main__":
    main(__doc__, os.path.join(HERE, "PlagueTomas.blend"), ARMA, REPOSO, TOMAS, PIEZAS)
