"""
La toma de lanzar la granada (GrenadeThrow): la izquierda le arranca la anilla y la derecha la lanza. La reproduce GrenadeRig.

    crear     Monta la toma con los números de aquí en GrenadeTomas.blend (rehacerla pisa los retoques):
              blender --background --factory-startup --python Tools/Blender/tomas_grenade.py -- crear
    exportar  Lleva al juego la del .blend, con lo que se haya retocado:
              blender --background --factory-startup Tools/Blender/GrenadeTomas.blend --python Tools/Blender/tomas_grenade.py -- exportar

En el .blend se ve como en el juego desde la cámara "Camara" (Numpad 0). Qué es cada cosa y qué se puede tocar: tomas.py.
"""

import math
import os
import sys

from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)
from tomas import Camino, Golpe, Pose, Recorrido, Toma, cam, main, muelle, paso  # noqa: E402

ARMA = "Grenade"
REPOSO = ((0.14, -0.13, 0.42), (0, -6, 0))  # restPosition y restRotation de GrenadeMotion.
PIEZAS = ("Pin", "Lever")

GANCHO = {"Index1": (-34, 0, 4), "Index2": (-88, 0, 0), "Index3": (-30, 0, 0), "Middle1": (-64, 0, 0), "Middle2": (-92, 0, 0), "Middle3": (-52, 0, 0),
          "Ring1": (-72, 0, 0), "Ring2": (-94, 0, 0), "Ring3": (-54, 0, 0), "Pinky1": (-76, 0, 0), "Pinky2": (-92, 0, 0), "Pinky3": (-54, 0, 0),
          "MetaThumb": (-22, 0, 2), "Thumb1": (-26, 0, 0), "Thumb2": (-38, 0, 0)}  # El índice, metido por la anilla; los demás, recogidos.


class Lanzar(Toma):
    """Suben las dos a la vez con el índice izquierdo ya en la anilla: tirón, impulso por encima del hombro y afuera. La palanca salta al soltarla."""

    NOMBRE, JUEGO = "Lanzamiento", "Throw"
    TIRA, ANILLA, ATRAS, SUELTA, FUERA, FIN = 0.165, 0.205, 0.325, 0.430, 0.57, 0.66
    MOMENTOS = {"anilla": ANILLA, "suelta": SUELTA, "fuera": FUERA}

    def preparar(self):
        import create_arsenal_toon as toon
        e, izq = self.e, self.e.manos["L"]
        centro = e.reposo.translation
        self.brazo = Recorrido(e.reposo, centro,
                               (0, (0.150, -0.52, 0.32), (34, 6, -18)),
                               (0.06, (0.120, -0.34, 0.37), (16, 6, -8)),
                               (0.13, (0.085, -0.115, 0.410), (-6, 10, 10)),
                               (self.TIRA, (0.080, -0.100, 0.415), (-9, 13, 14)),
                               (self.ANILLA + 0.015, (0.118, -0.095, 0.400), (-13, -2, -16)),
                               (self.ATRAS, (0.215, -0.005, 0.285), (-56, -6, -18)),
                               (0.375, (0.175, 0.035, 0.410), (-36, -7, -10)),
                               (self.SUELTA, (0.078, 0.022, 0.580), (4, -6, 2)),
                               (0.475, (0.032, -0.050, 0.590), (24, -9, 9)),
                               (0.56, (-0.012, -0.210, 0.530), (34, -12, 16)),
                               (self.FIN, (0.000, -0.420, 0.420), (38, -10, 12)),
                               golpes=[Golpe(self.ANILLA, (0.25, 0.06, -0.05), (-30, -60, -110), 4.5, 0.45)], sigma=0.013)
        suelta = self.SUELTA
        self.sale = self.brazo(suelta)  # Desde ahí, por el aire.
        self.vuela = lambda x: Matrix.Translation(cam(-0.2 * x, 1.5 * x - 4.9 * x * x, 9.0 * x)) @ self.sale @ Matrix.Translation(centro) @ Matrix.Rotation(-9.0 * x, 4, 'X') @ Matrix.Translation(-centro)

        # La anilla: la falange de en medio del índice la atraviesa; la mano, con la palma hacia ti y el pulgar arriba.
        anilla = e.punto(*toon.PIN_RING)
        mano = izq.en((0, 0, 0), (0.93, 0.10, 0.36), (0.30, -0.05, -0.95))
        pose = Pose(izq, mano, mano.translation - cam(0.2, 0, 0), GANCHO)
        dedo = (pose.mundo["Index2"].translation + pose.mundo["Index3"].translation) / 2
        self.enganche = Matrix.Translation(anilla - dedo) @ mano
        eje = e.reposo.to_3x3() @ Vector((0, 1, 0))  # El de la anilla: por donde la atraviesa el dedo.
        va = (pose.mundo["Index3"].translation - pose.mundo["Index2"].translation).normalized()
        self.cruza = math.degrees(math.acos(abs(va.dot(eje))))
        self.anilla, self.eje = anilla, va
        t = self.TIRA
        engancha = lambda s: self.brazo(s) @ self.enganche
        self.izquierda = (Camino()
                          .pega(0, t + 0.012, engancha, sale=(-0.9, -0.1, 0))
                          .por(self.ANILLA + 0.030, izq.en((-0.115, -0.085, 0.395), (0.86, 0.34, 0.38), (0.42, -0.20, -0.88)))
                          .por(self.ATRAS, izq.en((-0.170, -0.105, 0.470), (0.66, 0.62, 0.42), (0.70, -0.45, -0.55)))
                          .por(suelta, izq.en((-0.205, -0.235, 0.430), (0.50, 0.72, 0.48), (0.80, -0.45, -0.40)))
                          .por(self.FIN, izq.en((-0.28, -0.66, 0.28), (0.45, 0.72, 0.53), (0.80, -0.40, -0.30))))
        medio = dict(GANCHO, **{h: v for h, v in {"Middle1": (-40, 0, 0), "Middle2": (-62, 0, 0), "Middle3": (-34, 0, 0), "Ring1": (-46, 0, -2), "Ring2": (-60, 0, 0), "Ring3": (-34, 0, 0),
                                                  "Pinky1": (-44, 0, -7), "Pinky2": (-54, 0, 0), "Pinky3": (-32, 0, 0), "MetaThumb": (0, 0, 12), "Thumb1": (-6, 0, 0), "Thumb2": (-18, 0, 0)}.items()})
        self.dedos_l = self.posturas("L", (0, GANCHO), (self.ANILLA + 0.02, GANCHO), (self.ATRAS, medio, -1), (0.46, medio, 0), (self.FIN, medio), turno=0.012)
        self.dedos_r = self.posturas("R", (0, ""), (suelta - 0.045, ""), (suelta + 0.020, "abierta", -1), (suelta + 0.075, "abierta", 0), (suelta + 0.20, "suelta", 1), (self.FIN + 0.1, "suelta"),
                                     turno=0.007, falange=0.004)

    def mueve(self, t):
        return self.brazo(t) if t <= self.SUELTA else self.vuela(t - self.SUELTA)

    def palma(self, lado, t):
        return self.izquierda(t) if lado == "L" else self.brazo(t) @ self.e.palma0["R"]

    def codo(self, lado, t):
        if lado == "R":
            atras = paso(self.ANILLA, self.ATRAS, t) * (1 - paso(self.ATRAS, self.SUELTA, t))  # Al coger impulso, el codo sale hacia fuera.
            lanza = paso(self.ATRAS, self.SUELTA, t)  # Y al lanzarla el hombro va detrás.
            return self.e.codo(lado, self.palma(lado, t), None, (0.02 * atras - 0.06 * lanza, -0.10 * lanza, 0.05 * lanza), (0.45 + 0.6 * atras, -1, -0.15))
        return self.e.codo(lado, self.palma(lado, t), None, (0.02, -0.12, 0.02))

    def dedos(self, lado, t):
        return self.dedos_l(t) if lado == "L" else self.dedos_r(t)

    def pieza(self, nombre, t):
        if nombre == "Pin":
            if t <= self.TIRA + 0.012:
                return self.brazo(t)
            baila = muelle(t, self.TIRA + 0.012, 0, math.radians(1500), 5.0, 0.16)  # Colgando del dedo.
            return self.izquierda(t) @ self.enganche.inverted() @ Matrix.Translation(self.anilla) @ Matrix.Rotation(baila, 4, self.eje) @ Matrix.Translation(-self.anilla)
        if t <= self.SUELTA:
            return self.brazo(t)
        x = t - self.SUELTA  # La palanca salta hacia arriba y hacia la derecha, dando vueltas.
        lugar = self.sale @ self.e.mundo0[self.e.piezas["Lever"]].translation
        return Matrix.Translation(lugar + cam(1.1 * x, 2.6 * x - 4.9 * x * x, 0.9 * x)) @ Matrix.Rotation(-26 * x, 4, Vector((0.9, 0.2, 0.35)).normalized()) @ Matrix.Translation(-lugar) @ self.sale


TOMAS = (Lanzar,)

if __name__ == "__main__":
    main(__doc__, os.path.join(HERE, "GrenadeTomas.blend"), ARMA, REPOSO, TOMAS, PIEZAS, en_la_mano=True)
