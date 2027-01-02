"""
Las tomas de la minigun: sacarla (MinigunDraw) y cambiarle la caja (MinigunReload). Las reproduce MinigunRig.

    crear     Monta las tomas con los números de aquí en MinigunTomas.blend (rehacerlas pisa los retoques):
              blender --background --factory-startup --python Tools/Blender/tomas_minigun.py -- crear
    exportar  Lleva al juego las del .blend, con lo que se haya retocado:
              blender --background --factory-startup Tools/Blender/MinigunTomas.blend --python Tools/Blender/tomas_minigun.py -- exportar

En el .blend se ven como en el juego desde la cámara "Camara" (Numpad 0). Qué es cada cosa y qué se puede tocar: tomas.py.
"""

import math
import os
import sys

from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)
from tomas import cam, paso, Camino, Curva, Golpe, Movimiento, Suave, Toma, main  # noqa: E402

ARMA = "Minigun"
REPOSO = ((0.24, -0.40, 0.48), (-3, -14, 6))  # restPosition y restRotation de MinigunMotion.
PIEZAS = ("Mag", "Latch")


GOZNE = (0.1175, 0.1600, 0.0820)  # El de la palanca del alimentador (create_arsenal_toon.LATCH).
BARRA = (0.1560, 0.0390, 0.0820)  # El medio de su tirador (create_arsenal_toon.LATCH_BAR).
ABIERTA = 64  # Grados que se levanta.


def agarres(coger):
    """Las tres cosas que toca la derecha: el tirador de la palanca, el asa de la caja (el puño cerrado en la barra) y la palmada que la cierra."""
    import empunar
    import create_arsenal_toon as toon
    x, y = toon.MAG_GRIP
    barra = empunar.tubo([((x, y, -0.062), 0.0084), ((x, y, 0.022), 0.0084)])
    coger("asa", "R", (0.46, -0.50, 0.05), center=(x + 0.004, y - 0.002, -0.018), fingers=(0.35, 0.93, 0.10), palm=(-0.93, 0.35, 0), held=barra, thumb="Index2")
    bx, by, bz = BARRA
    tirador = empunar.tubo([((bx - 0.045, by, bz), 0.0082), ((bx + 0.045, by, bz), 0.0082)])
    coger("palanca", "R", (0.46, -0.50, 0.05), center=(bx + 0.006, by - 0.002, bz + 0.004), fingers=(0.05, 0.90, 0.43), palm=(0, 0.43, -0.90), held=tirador, thumb="Index2")
    coger("palmada", "R", (0.46, -0.50, 0.05), center=(bx + 0.006, by - 0.004, bz + 0.012), fingers=(-0.10, 0.93, 0.35), palm=(0, 0.35, -0.93), held=tirador)


class Propio:
    """Lo que se mueve una pieza del arma en los ejes del arma (x derecha, y delante, z arriba), girando alrededor de un punto suyo."""

    def __init__(self, escena, centro, lugar, giro):
        self.reposo, self.centro, self.lugar, self.giro = escena.reposo, Vector(centro), lugar, giro

    def __call__(self, t):
        x, y, z = (math.radians(float(a)) for a in self.giro(t))
        gira = Matrix.Rotation(z, 4, 'Z') @ Matrix.Rotation(y, 4, 'Y') @ Matrix.Rotation(x, 4, 'X')
        return self.reposo @ Matrix.Translation(self.centro + Vector([float(a) for a in self.lugar(t)])) @ gira @ Matrix.Translation(-self.centro) @ self.reposo.inverted()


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
    La izquierda ladea el arma y enseña el costado. La derecha suelta el asa, levanta la palanca del alimentador, coge la caja por la suya, la
    despega de un tirón hacia abajo y la tira. Trae la nueva, tantea la boca, la sube por la corredera hasta el fondo y baja la palanca de un
    manotazo, que es lo que la deja sujeta.
    """

    NOMBRE, JUEGO = "Recarga", "Reload"
    SUELTA, TIRADOR, ABRE, COGE, FUERA, TIRA, TRAE, TOCA, DENTRO, BAJA, PALMADA, ASA, LISTA, FIN = 0.09, 0.33, 0.52, 0.73, 0.81, 0.98, 1.20, 1.52, 1.74, 1.98, 2.09, 2.50, 2.58, 2.90
    MOMENTOS = {"palanca": ABRE, "fuera": FUERA, "tira": TIRA, "toca": TOCA, "dentro": DENTRO, "palmada": PALMADA, "asa": ASA, "lista": LISTA}

    def preparar(self):
        e, der = self.e, self.e.manos["R"]
        # Ladeada y con el morro hacia la derecha: así se ve el costado de la caja.
        lugar = Suave(Curva((0, (0, 0, 0)), (0.08, (0.004, -0.014, 0)), (0.33, (-0.175, 0.150, 0.03)), (0.50, (-0.200, 0.180, 0.04)), (0.76, (-0.195, 0.172, 0.04)), (0.97, (-0.210, 0.195, 0.04)), (1.24, (-0.200, 0.170, 0.04)),
                            (1.48, (-0.200, 0.178, 0.04)), (1.72, (-0.205, 0.160, 0.04)), (1.96, (-0.210, 0.185, 0.04)), (2.22, (-0.155, 0.135, 0.02)), (2.50, (-0.022, 0.028, 0)), (2.67, (0.001, -0.006, 0)), (self.FIN, (0, 0, 0))), 0.018)
        giro = Suave(Curva((0, (0, 0, 0)), (0.08, (2.5, -2, -4)), (0.33, (-7, 40, 26)), (0.50, (-10, 51, 33)), (0.76, (-9, 49, 31)), (0.97, (-13, 54, 37)), (1.24, (-8, 48, 30)), (1.48, (-10, 51, 33)),
                           (1.72, (-6, 48, 29)), (1.96, (-10, 50, 33)), (2.22, (-6, 29, 23)), (2.50, (-2, 4, 4)), (2.67, (0.8, -1, -1.2)), (self.FIN, (0, 0, 0))), 0.018)
        self.mueve = Movimiento(e.punto(0, 0.150, 0.100), lugar, giro, [
            Golpe(self.TIRADOR, (-0.06, 0, 0), (0, -10, 16), 4.2, 0.42),
            Golpe(self.ABRE, (0.02, -0.04, 0.16), (40, 6, -12), 4.0, 0.40),
            Golpe(self.COGE, (-0.07, 0, 0), (0, -12, 18), 4.2, 0.42),
            Golpe(self.FUERA, (-0.20, 0.30, 0), (-45, -25, 60), 3.0, 0.38),
            Golpe(self.TOCA, (-0.03, 0.12, 0), (-24, 0, -18), 4.2, 0.45),
            Golpe(self.DENTRO, (-0.12, 0.56, 0.05), (-95, 15, -60), 3.4, 0.36),
            Golpe(self.PALMADA, (-0.06, 0.02, -0.32), (-70, -14, 34), 4.2, 0.42),
            Golpe(self.ASA, (0, -0.16, 0), (20, 0, -34), 4.0, 0.45)])
        aqui, fuera, tira, trae, toca, dentro = self.mueve, self.FUERA, self.TIRA, self.TRAE, self.TOCA, self.DENTRO

        # La palanca: cede de golpe, rebota un poco contra su tope y la cierra la palmada.
        angulo = Curva((self.TIRADOR, 0), (self.TIRADOR + 0.06, 6), (self.ABRE, ABIERTA), (self.ABRE + 0.07, ABIERTA - 8), (self.ABRE + 0.14, ABIERTA - 5), (self.BAJA, ABIERTA - 5), (self.PALMADA, 0))
        self.palanca = Propio(e, GOZNE, lambda t: (0, 0, 0), lambda t: (-angulo(t), 0, 0))

        # La mano va con el tirador, que es redondo: gira en el puño, y la muñeca solo acompaña un poco.
        brazo = Vector(BARRA) - Vector(GOZNE)
        def sube(t):
            return Matrix.Rotation(math.radians(-float(angulo(t))), 3, 'X') @ brazo - brazo
        tirador = Propio(e, BARRA, sube, lambda t: (-0.30 * float(angulo(t)), 0, 0))
        con_palanca = lambda t: aqui(t) @ tirador(t)

        # La caja, en los ejes del arma: se resiste, baja recta hasta librar el cuello y entonces se aparta; al soltarla sigue con lo que llevaba.
        centro = (0.084, 0.120, -0.020)
        vieja = Propio(e, centro, Curva((self.COGE, (0, 0, 0)), (fuera - 0.02, (0, 0, -0.002)), (fuera + 0.045, (0.002, -0.004, -0.030)), (tira, (0.110, -0.070, -0.190), (1.1, -0.7, -2.0)), sigue=True),
                       Curva((fuera, (0, 0, 0)), (fuera + 0.045, (0, 0, 0)), (tira, (-16, -14, -20), (-120, -150, -90)), sigue=True))
        # La nueva sube desde abajo a la derecha, queda un poco torcida al tocar la boca, se endereza y entra recta.
        nueva = Propio(e, centro, Curva((trae, (0.150, -0.160, -0.420)), (trae + 0.22, (0.048, -0.040, -0.125)), (toca, (0.003, -0.002, -0.021), (-0.05, 0, 0.12)), (toca + 0.09, (0, 0, -0.019)), (dentro - 0.055, (0, 0, -0.017)), (dentro, (0, 0, 0), (0, 0, 0.5))),
                       Curva((trae, (-34, -20, -26)), (trae + 0.22, (-13, -12, -12)), (toca, (5, 3, -3)), (toca + 0.09, (0, 0, 0)), (dentro, (0, 0, 0))))
        self.vieja = lambda t: aqui(t) @ vieja(t) if t < tira else aqui(tira) @ vieja(t)
        self.nueva = lambda t: aqui(t) @ nueva(t)

        self.derecha = (Camino()
                        .pega(0, self.SUELTA, self.coge("R"), sale=(0.25, 0.30, -0.15))
                        .por(0.235, self.antes(0.235, "palanca", aqui, (0.040, -0.045, 0.060)))
                        .por(0.290, self.antes(0.290, "palanca", aqui, (0.012, -0.014, 0.026)))
                        .pega(self.TIRADOR, self.ABRE, self.coge("R", "palanca", con_palanca), sale=(0.25, 0.25, -0.35))
                        .por(self.COGE - 0.075, self.antes(self.COGE - 0.070, "asa", self.vieja, (0.050, -0.045, 0)))
                        .pega(self.COGE, tira, self.coge("R", "asa", self.vieja), llega=(-0.7, -0.1, 0.4), sale=(-0.2, 0.9, 0.1))
                        .por(1.09, der.en((0.36, -0.52, 0.30), (-0.25, 0.20, 0.95), (-0.80, 0.30, 0.10)))
                        .pega(trae, dentro + 0.030, self.coge("R", "asa", self.nueva), sale=(0.9, 0.2, -0.7))
                        .por(dentro + 0.090, self.antes(dentro + 0.090, "asa", self.nueva, (0.060, -0.030, 0.060)))
                        .por(self.BAJA - 0.070, self.antes(self.BAJA - 0.070, "palmada", con_palanca, (0.010, 0.030, 0.060)))
                        .pega(self.BAJA, self.PALMADA + 0.030, self.coge("R", "palmada", con_palanca), sale=(0.3, 0.7, -0.2))
                        .pega(self.ASA, self.FIN, self.coge("R"), llega=(0.10, -0.9, 0.10)))
        self.dedos_r = self.posturas("R", (0, ""), (0.045, ""), (0.14, "abierta", -1), (0.205, "abierta"), (0.285, "abierta"), (self.TIRADOR + 0.025, "palanca", 1), (self.ABRE, "palanca"), (self.ABRE + 0.060, "abierta", 0),
                                     (self.COGE - 0.060, "abierta", 1), (self.COGE - 0.005, "asa", 1), (tira - 0.040, "asa"), (tira + 0.02, "abierta", -1), (1.10, "suelta"), (1.19, "asa"),
                                     (dentro + 0.02, "asa"), (dentro + 0.13, "palmada", 0), (self.PALMADA + 0.03, "palmada", 0), (self.PALMADA + 0.17, "abierta", 0), (self.ASA - 0.055, "abierta"), (self.ASA + 0.030, "", 1), (self.FIN, ""))

    def codo(self, lado, t):
        """Con la palanca, el antebrazo cae hacia abajo: de donde le sale al brazo, la manga cruzaba por delante y lo tapaba todo."""
        codo = super().codo(lado, t)
        baja = paso(0.20, 0.34, t) * (1 - paso(0.56, 0.68, t)) + paso(1.76, 1.90, t) * (1 - paso(2.12, 2.36, t))
        if lado != "R" or baja <= 0:
            return codo
        palma = self.palma(lado, t)
        cae = palma.translation + cam(0.34, -0.88, -0.30).normalized() * self.e.manos[lado].antebrazo
        return self.e.con_muneca(lado, palma, codo.lerp(cae, baja))

    def antes(self, t, agarre, lleva, aparta):
        """La mano ya en la postura de ese agarre, pero aparte (en los ejes del arma): los dedos rodean la barra, no la atraviesan."""
        return lleva(t) @ self.e.reposo @ Matrix.Translation(aparta) @ self.e.agarres[agarre].palma

    def palma(self, lado, t):
        return self.derecha(t) if lado == "R" else super().palma(lado, t)

    def dedos(self, lado, t):
        return self.dedos_r(t) if lado == "R" else None

    def pieza(self, nombre, t):
        if nombre == "Latch":
            return self.mueve(t) @ self.palanca(t)
        if t < self.COGE or t >= self.DENTRO:
            return self.mueve(t)
        return self.vieja(t) if t < self.TRAE - 0.05 else self.nueva(max(t, self.TRAE))


TOMAS = (Sacar, Recargar)

if __name__ == "__main__":
    main(__doc__, os.path.join(HERE, "MinigunTomas.blend"), ARMA, REPOSO, TOMAS, PIEZAS, agarres)
