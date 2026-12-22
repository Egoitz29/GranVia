"""
Las tomas del lanzagranadas: sacarlo (LauncherDraw) y recargarlo granada a granada (LauncherReload). Las reproduce LauncherRig.

    crear     Monta las tomas con los números de aquí en LauncherTomas.blend (rehacerlas pisa los retoques):
              blender --background --factory-startup --python Tools/Blender/tomas_launcher.py -- crear
    exportar  Lleva al juego las del .blend, con lo que se haya retocado:
              blender --background --factory-startup Tools/Blender/LauncherTomas.blend --python Tools/Blender/tomas_launcher.py -- exportar

En el .blend se ven como en el juego desde la cámara "Camara" (Numpad 0). Qué es cada cosa y qué se puede tocar: tomas.py.
"""

import math
import os
import sys

from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)
from tomas import POSTURAS, Camino, Curva, Golpe, Movimiento, Suave, Toma, main, mezcla  # noqa: E402

ARMA = "Launcher"
REPOSO = ((0.165, -0.228, 0.37), (-2, -3, 2))  # restPosition y restRotation de LauncherMotion.
PIEZAS = ("Cylinder", "Crane", "Shell", "Shell2")


def agarres(coger):
    """La izquierda con la granada que va a meter: la palma por la izquierda y por encima, los dedos rodeándola y el pulgar por debajo."""
    import bpy
    import create_arsenal_toon as toon
    import empunar
    tambor = bpy.data.objects["Launcher_Cylinder"]
    for k in range(6):  # Lo que hay en las recámaras gira con el tambor.
        obj = bpy.data.objects[f"Launcher_Round{k}"]
        obj.parent, obj.matrix_parent_inverse = tambor, tambor.matrix_world.inverted()
    bala, sitio = empunar.arbol([bpy.data.objects["Launcher_Shell"]]), toon.launcher_seat()
    coger("bala", "L", (-0.30, -0.52, 0.10), center=sitio + Vector((0, 0.022, 0)), fingers=(0.35, 0.80, 0.47), palm=(0.80, 0.0, -0.60), held=bala, gun=bala,
          thumb=(sitio.x + 0.012, sitio.y + 0.030, sitio.z - 0.016))


LARGO = 0.086                # Lo que mide una granada.
DELANTE, DETRAS = 0.062, 0.062 - LARGO  # Cuánto se adelanta en la mano cada una de las dos que trae: la primera asoma y la otra va detrás.


class Tambor(Toma):
    """El lanzagranadas con su tambor, que se abre hacia la izquierda sobre la bisagra: abre(t), de 0 cerrado a 1 abierto."""

    def preparar(self):
        import create_arsenal_toon as toon
        reposo = self.e.reposo
        self.eje = (reposo.to_3x3() @ Vector((0, 1, 0))).normalized()  # El del cañón, y el del tambor.
        self.grados, self.bisagra = toon.CYL_OPEN, reposo @ Vector((toon.CYL_HINGE[0], 0, toon.CYL_HINGE[1]))
        self.centro = toon.launcher_open((0, toon.CYL_Y + toon.CYL_LENGTH / 2, toon.CYL_Z))  # El del tambor abierto, en el arma.

    def hoja(self, t):
        """Lo que se mueve lo que gira con el tambor al abrirlo, con el arma en reposo."""
        return Matrix.Translation(self.bisagra) @ Matrix.Rotation(math.radians(-self.grados * self.abre(t)), 4, self.eje) @ Matrix.Translation(-self.bisagra)

    def sitio(self, t, x, y, z):
        """Un punto del arma en ese segundo, en la cámara de brazos (x derecha, y arriba, z delante)."""
        p = self.mueve(t) @ self.e.reposo @ Vector((x, y, z))
        return p.x, p.z, p.y

    def pieza(self, nombre, t):
        return self.mueve(t) @ self.hoja(t) if nombre in ("Cylinder", "Crane") else self.granada(t, 0 if nombre == "Shell" else 1)

    def granada(self, t, cual):
        """Las que trae la izquierda, fuera de la vista (el juego las esconde)."""
        return Matrix.Translation((0, 0, -1))

    def palma(self, lado, t):
        return self.izquierda(t) if lado == "L" else super().palma(lado, t)

    def codo(self, lado, t):
        if lado == "R":
            return self.e.codo(lado, self.palma(lado, t), 0)
        return self.e.codo(lado, self.palma(lado, t), None, (0.05, -0.15, 0.02))  # El hombro, bajo: que no se vea la manga.

    def dedos(self, lado, t):
        return self.dedos_l(t) if lado == "L" else self.dedos_r(t)


class Sacar(Tambor):
    """
    Sube con el tambor abierto; la izquierda le da un manotazo hacia arriba que lo deja girando, lo cierra de un golpe de muñeca y agarra
    el puño de delante.
    """

    NOMBRE, JUEGO = "Saque", "Draw"
    TOCA, GIRA, CIERRA, AGARRA, FIN = 0.295, 0.345, 0.56, 0.79, 1.20
    MOMENTOS = {"gira": GIRA, "cierra": CIERRA, "agarra": AGARRA}

    def preparar(self):
        super().preparar()
        e, izq = self.e, self.e.manos["L"]
        self.abre = Suave(Curva((0, 1), (0.47, 1), (self.CIERRA, 0), (0.60, 0.045), (0.65, 0), (self.FIN, 0)), 0.008)
        lugar = Suave(Curva((0, (0.10, -0.40, -0.10)), (0.08, (0.05, -0.19, -0.05)), (0.20, (-0.030, 0.080, 0.00)), (0.30, (-0.045, 0.090, 0.00)), (0.44, (-0.050, 0.085, 0.00)),
                            (self.CIERRA, (-0.005, 0.080, 0.02)), (0.66, (-0.018, 0.072, 0.02)), (self.AGARRA, (-0.018, 0.055, 0.01)), (0.98, (0.002, -0.007, 0)), (1.10, (0, 0.001, 0)), (self.FIN, (0, 0, 0))), 0.014)
        giro = Suave(Curva((0, (48, -4, -40)), (0.08, (30, 6, -20)), (0.20, (3, 17, 4)), (0.30, (5, 20, 8)), (0.44, (4, 22, 20)),
                           (self.CIERRA, (-4, -4, -17)), (0.66, (-7, -6, -10)), (self.AGARRA, (-5, -5, -4)), (0.98, (1.6, 0.4, 0.8)), (1.10, (-0.3, 0, 0)), (self.FIN, (0, 0, 0))), 0.014)
        self.mueve = Movimiento(e.punto(0, 0.060, 0.060), lugar, giro, [
            Golpe(self.GIRA, (0.05, 0.10, 0), (-12, 10, -30), 4.0, 0.42),
            Golpe(self.CIERRA, (0.22, 0.06, -0.05), (-30, 30, -110), 3.6, 0.36),
            Golpe(self.AGARRA, (0.03, -0.20, 0.08), (45, 0, 25), 3.4, 0.42)])
        x, y, z = self.centro
        toca, sube, sigue = self.sitio(self.TOCA, x - 0.060, y - 0.010, z - 0.034), self.sitio(self.GIRA, x - 0.058, y, z + 0.036), self.sitio(0.41, x - 0.030, y + 0.010, z + 0.115)
        self.izquierda = (Camino()
                          .por(0.06, izq.en((-0.30, -0.48, 0.28), (0.40, 0.70, 0.60), (0.80, -0.30, 0.20)))
                          .por(0.19, izq.en((toca[0] - 0.055, toca[1] - 0.150, toca[2] - 0.05), (0.18, 0.72, 0.66), (0.92, 0.10, -0.36)))
                          .por(self.TOCA, izq.en(toca, (0.12, 0.62, 0.77), (0.92, 0.30, -0.25)))
                          .por(self.GIRA, izq.en(sube, (0.30, 0.66, 0.69), (0.90, -0.38, -0.20)))
                          .por(0.41, izq.en(sigue, (0.45, 0.58, 0.68), (0.74, -0.64, -0.18)))
                          .por(0.56, izq.en(self.sitio(0.56, -0.110, 0.300, 0.085), (0.36, 0.42, 0.83), (0.88, -0.36, -0.28)))
                          .pega(self.AGARRA, self.FIN, self.coge("L"), llega=(0.75, -0.10, 0.10)))
        self.dedos_l = self.posturas("L", (0.06, "suelta"), (0.17, "suelta"), (0.27, "plana", 0), (self.GIRA, "plana"), (0.43, "suelta", -1), (0.60, "abierta", 0), (self.AGARRA - 0.045, "abierta"),
                                     (self.AGARRA + 0.030, ""), (self.FIN, ""))
        self.dedos_r = self.posturas("R", (0, ""), (0.88, ""), (0.97, self.floja("R", 0.22), -1), (1.08, "", 1), (self.FIN, ""), turno=0.020)


class Recargar(Tambor):
    """
    Un golpe de muñeca abre el tambor, la boca arriba y caen los casquillos, mientras la izquierda va a por granadas; las mete de dos en
    dos: la que asoma en la mano y, sin irse, la de detrás. LauncherRig repite el viaje de en medio (de TRAE a ULTIMA) las veces que haga
    falta, y si queda una sola salta de UNA2 a DOS2. Luego lo cierra de una palmada y vuelve al puño.
    """

    NOMBRE, JUEGO = "Recarga", "Reload"
    ABRE, VACIA, TRAE, VIAJE = 0.17, 0.37, 0.60, 0.64
    UNA, DOS = TRAE + 0.18, TRAE + 0.36
    ULTIMA, UNA2, DOS2 = TRAE + VIAJE, UNA + VIAJE, DOS + VIAJE
    CIERRA, AGARRA = DOS2 + 0.23, DOS2 + 0.47
    LISTA, FIN = AGARRA + 0.04, AGARRA + 0.42
    MOMENTOS = {"abre": ABRE, "vacia": VACIA, "trae": TRAE, "una": UNA, "dos": DOS, "ultima": ULTIMA, "una2": UNA2, "dos2": DOS2, "cierra": CIERRA, "agarra": AGARRA, "lista": LISTA}

    def viaje(self, t):
        """El segundo dentro de un viaje (0: abajo, con dos granadas en la mano)."""
        return t - self.TRAE if t < self.ULTIMA else min(t - self.ULTIMA, self.DOS2 - self.ULTIMA)

    def preparar(self):
        super().preparar()
        e, izq = self.e, self.e.manos["L"]
        c, d2 = self.CIERRA, self.DOS2
        self.abre = Suave(Curva((0, 0), (0.115, 0), (0.21, 1.03), (0.245, 0.94), (0.285, 1), (c - 0.085, 1), (c, 0), (c + 0.045, 0.04), (c + 0.09, 0), (self.FIN, 0)), 0.008)
        carga, ladeo = (-0.060, 0.095, 0.000), (15, 20, 10)
        lugar = Suave(Curva((0, (0, 0, 0)), (0.10, (0.004, 0.035, 0.01)), (self.ABRE, (-0.045, 0.060, 0.01)), (0.28, (-0.045, 0.085, -0.01)), (self.VACIA, (-0.045, 0.120, -0.03)), (0.46, (-0.050, 0.100, -0.02)),
                            (self.TRAE, carga), (d2, carga), (d2 + 0.13, (-0.055, 0.092, 0.000)), (c, (0.000, 0.080, 0.02)), (c + 0.10, (-0.015, 0.072, 0.02)), (self.AGARRA, (-0.014, 0.050, 0.01)),
                            (self.AGARRA + 0.18, (0.002, -0.007, 0)), (self.AGARRA + 0.30, (0, 0.001, 0)), (self.FIN, (0, 0, 0))), 0.015)
        giro = Suave(Curva((0, (0, 0, 0)), (0.10, (-3, 2, -14)), (self.ABRE, (-8, 10, 24)), (0.28, (-26, 14, 14)), (self.VACIA, (-42, 14, 10)), (0.46, (-24, 16, 12)),
                           (self.TRAE, ladeo), (d2, ladeo), (d2 + 0.13, (12, 21, 19)), (c, (-3, -4, -15)), (c + 0.10, (-7, -6, -9)), (self.AGARRA, (-5, -5, -4)),
                           (self.AGARRA + 0.18, (1.6, 0.4, 0.8)), (self.AGARRA + 0.30, (-0.3, 0, 0)), (self.FIN, (0, 0, 0))), 0.015)
        self.mueve = Movimiento(e.punto(0, 0.060, 0.060), lugar, giro, [
            Golpe(0.217, (-0.16, -0.03, 0), (0, -25, 90), 3.8, 0.38),
            Golpe(self.VACIA, (0, 0.10, -0.16), (45, 0, -12), 4.2, 0.36),
            *(Golpe(t, (0, -0.03, 0.10), (9, 0, -8), 5.0, 0.42) for t in (self.UNA, self.DOS, self.UNA2, d2)),
            Golpe(c, (0.20, 0.05, -0.05), (-28, 28, -105), 3.6, 0.36),
            Golpe(self.AGARRA, (0.03, -0.20, 0.08), (45, 0, 25), 3.4, 0.42)])

        # A lo largo del eje: cuánto está la mano por detrás de la recámara, y lo que se ha adelantado en ella la granada de detrás.
        self.atras = Suave(Curva((0.06, -0.200), (0.11, -0.150), (0.18, -DELANTE), (0.20, -DELANTE), (0.275, -0.112), (0.36, -DELANTE), (0.38, -DELANTE), (0.46, -0.150)), 0.006)
        self.corre = Suave(Curva((0.18, DETRAS), (0.20, DETRAS), (0.30, DELANTE), (self.VIAJE, DELANTE)), 0.006)
        mete = self.coge("L", "bala", lambda t: self.mueve(t) @ Matrix.Translation(self.eje * self.atras(self.viaje(t))))
        cerrado = Vector((-0.074, 0.160, 0.086))  # Donde da la palma para cerrarlo: en el costado, sin girar con él.
        palma = izq.en(tuple((e.reposo @ cerrado)[i] for i in (0, 2, 1)), (0.10, 0.66, 0.74), (0.96, 0.10, -0.24))
        recorre = e.reposo.to_3x3() @ (self.centro + Vector((-0.070, -0.010, 0)) - cerrado)
        cierra = lambda t: self.mueve(t) @ Matrix.Translation(recorre * self.abre(t)) @ palma
        camino = Camino().pega(0, 0.04, self.coge("L"), sale=(-0.55, -0.10, -0.15)).por(0.20, izq.en((-0.17, -0.25, 0.50), (0.40, 0.60, 0.69), (0.85, -0.25, -0.30)))
        for v in (self.TRAE, self.ULTIMA):
            camino.por(v, izq.en((-0.24, -0.42, 0.34), (0.42, 0.72, 0.55), (0.80, -0.55, 0.10)))
            camino.pega(v + 0.13, v + (0.40 if v == self.TRAE else 0.37), mete, llega=(0.55, 0.75, 0.20), sale=(-0.45, -0.60, -0.45) if v == self.TRAE else (-0.55, -0.15, -0.15))
        self.izquierda = (camino.pega(d2 + 0.135, c + 0.005, cierra, llega=(0.55, 0, 0.1), sale=(0.1, 0, 0.35))
                          .por(c + 0.11, izq.en(self.sitio(c + 0.11, -0.095, 0.300, 0.060), (0.34, 0.40, 0.85), (0.90, -0.28, -0.30)))
                          .pega(self.AGARRA, self.FIN, self.coge("L"), llega=(0.75, -0.10, 0.10)))
        carga = []
        for v in (self.TRAE, self.ULTIMA):  # La de detrás pasa por la mano: se abre, la deja correr y se vuelve a cerrar.
            carga += [(v - 0.03, "bala"), (v + 0.18, "bala"), (v + 0.25, mezcla(self.posturas("L", (0, "bala"))(0), POSTURAS["suelta"], 0.75), -1), (v + 0.34, "bala", 1), (v + 0.37, "bala")]
            if v == self.TRAE:
                carga.append((v + 0.46, "suelta", 0))
        self.dedos_l = self.posturas("L", (0, ""), (0.02, ""), (0.12, "abierta", -1), (0.30, "suelta", 0), *carga, (d2 + 0.09, "abierta", 0), (d2 + 0.14, "plana"), (c, "plana"), (c + 0.11, "abierta", 0),
                                     (self.AGARRA - 0.045, "abierta"), (self.AGARRA + 0.030, ""), (self.FIN, ""))
        self.dedos_r = self.posturas("R", (0, ""), (self.AGARRA + 0.06, ""), (self.AGARRA + 0.15, self.floja("R", 0.22), -1), (self.AGARRA + 0.26, "", 1), (self.FIN, ""), turno=0.020)

    def granada(self, t, cual):
        """En la mano hasta que entra; ahí se queda en su recámara."""
        v = self.viaje(t)
        if v < 0 or t > self.DOS2 + 0.12:
            return super().granada(t, cual)
        if v >= (0.18 if cual == 0 else 0.36) and v < 0.56:
            return self.mueve(t)
        return self.en_la_mano("L", "bala", t) @ Matrix.Translation(self.eje * (DELANTE if cual == 0 else self.corre(v)))


TOMAS = (Sacar, Recargar)

if __name__ == "__main__":
    main(__doc__, os.path.join(HERE, "LauncherTomas.blend"), ARMA, REPOSO, TOMAS, PIEZAS, agarres)
