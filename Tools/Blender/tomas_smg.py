"""
La toma de recargar el subfusil (SmgReload). La reproduce GunRig; sacarlo va aparte (saque_subfusil.py).

    crear     Monta la toma con los números de aquí sobre las manos de SmgConManos.blend, que no se toca, y la guarda en
              SmgTomas.blend (rehacerla pisa los retoques):
              blender --background --factory-startup --python Tools/Blender/tomas_smg.py -- crear
    exportar  Lleva al juego la del .blend, con lo que se haya retocado:
              blender --background --factory-startup Tools/Blender/SmgTomas.blend --python Tools/Blender/tomas_smg.py -- exportar

En el .blend se ve como en el juego desde la cámara "Camara" (Numpad 0). Qué es cada cosa y qué se puede tocar: tomas.py. Si se cambian
las manos en SmgConManos.blend (o holdPosition y holdRotation en SmgMotion), hay que volver a crear y exportar.
"""

import math
import os
import sys

import bpy
from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)
from tomas import POSTURAS, Camino, Curva, Golpe, Movimiento, Suave, Toma, cam, main, mezcla, paso, soporte  # noqa: E402

ARMA = "Smg"
REPOSO = ((0.155, -0.185, 0.36), (-1.5, -3.5, 0))  # holdPosition y holdRotation de SmgMotion.
PIEZAS = ("Mag", "Bolt")
MANOS = os.path.join(HERE, "SmgConManos.blend")


def montar():
    """El arma y las manos de SmgConManos.blend en reposo (su fotograma 1), sin la toma de sacarlo y delante de la cámara como en el juego."""
    import rig_flat_gun_hands as rigs

    bpy.ops.wm.open_mainfile(filepath=MANOS)
    scene = bpy.context.scene
    scene.frame_set(1)
    bpy.context.view_layer.update()
    lugar = soporte(*REPOSO)
    suyos = [obj for obj in bpy.data.objects if obj.name.split("_")[0] == ARMA and not (obj.parent and obj.parent.type == 'ARMATURE')]
    aqui = {obj: obj.matrix_world.copy() for obj in suyos}
    for obj in suyos:
        obj.animation_data_clear()
        obj.constraints.clear()
        obj.parent = None
    for obj in [obj for obj in bpy.data.objects if obj.name.split("_")[0] != ARMA]:  # La cámara y el vacío que la llevaba.
        bpy.data.objects.remove(obj)
    for obj in suyos:
        obj.matrix_world = lugar @ aqui[obj]
    bpy.context.view_layer.update()
    cuerpo = bpy.data.objects[ARMA]
    sueltas = [cuerpo] + [bpy.data.objects[f"{ARMA}_{nombre}"] for nombre in PIEZAS]
    for obj in suyos:
        if obj not in sueltas and obj.type != 'ARMATURE':  # Lo demás va con el arma.
            obj.parent = cuerpo
            obj.matrix_parent_inverse = cuerpo.matrix_world.inverted()
    scene.timeline_markers.clear()
    rigs.camera(scene)
    bpy.context.view_layer.update()


EJE = Vector((0, 0.0975, -1))    # Por donde sale el cargador del pozo (en el arma).
BASE = Vector((0, 0.1615, -0.156))  # El culo del cargador puesto.
POZO = 0.105                     # Lo que tiene que correr el cargador para salir del pozo.
ASOMA = 0.022                    # Lo que le falta por entrar cuando la mano lo suelta: lo mete la palmada.


class Recargar(Toma):
    """
    Ladea el subfusil para enseñar el pozo; la izquierda arranca el cargador vacío y lo tira de un revés, baja a por el nuevo, lo encaja
    casi del todo, lo asienta de una palmada desde abajo y lo vuelve a empuñar dedo a dedo. Mientras, el índice de la derecha espera
    estirado, fuera del gatillo. Al juego le importan "saca" y "mete" (suenan; con el segundo ya hay balas), "palmada" (0,2 s después: el
    chasquido del segundo cae justo ahí) y "lista" (desde ahí se puede disparar).
    """

    NOMBRE, JUEGO = "Recarga", "Reload"
    SACA, TIRA, COGE, METE, PALMADA, AGARRA, LISTA, FIN = (f / 60 for f in (15, 26, 45, 70, 82, 101, 114, 136))
    MOMENTOS = {"saca": SACA, "tira": TIRA, "mete": METE, "palmada": PALMADA, "agarra": AGARRA, "lista": LISTA}

    def preparar(self):
        e, izq = self.e, self.e.manos["L"]
        saca, mete, da, agarra = self.SACA, self.METE, self.PALMADA, self.AGARRA
        self.eje = (e.reposo.to_3x3() @ EJE).normalized()
        lugar = Suave(Curva((0, (0, 0, 0)), (0.06, (0.004, -0.008, 0)), (0.19, (-0.048, 0.080, -0.015)), (saca, (-0.046, 0.070, -0.012)), (0.40, (-0.046, 0.082, -0.020)),
                            (0.66, (-0.066, 0.100, -0.036)), (0.86, (-0.060, 0.096, -0.030)), (mete - 0.03, (-0.048, 0.080, -0.015)), (1.28, (-0.046, 0.092, -0.016)), (da, (-0.044, 0.080, -0.014)),
                            (1.49, (-0.040, 0.087, -0.012)), (agarra, (-0.014, 0.034, -0.002)), (1.855, (0.002, -0.009, 0)), (2.01, (0, 0.0015, 0)), (self.FIN, (0, 0, 0))), 0.014)
        giro = Suave(Curva((0, (0, 0, 0)), (0.06, (2.5, -1, 4)), (0.19, (-17, 13, -28)), (saca, (-12, 12, -24)), (0.40, (-14, 13, -27)),
                           (0.66, (-23, 20, -40)), (0.86, (-21, 18, -36)), (mete - 0.03, (-15, 13, -27)), (1.28, (-17, 13, -30)), (da, (-14, 13, -27)),
                           (1.49, (-18, 11, -24)), (agarra, (-7, 3, -7)), (1.855, (2.2, -0.5, 2.2)), (2.01, (-0.4, 0, -0.3)), (self.FIN, (0, 0, 0))), 0.014)
        self.mueve = Movimiento(e.punto(0, 0.030, 0.020), lugar, giro, [
            Golpe(saca + 0.06, (0.05, 0.28, 0.03), (-60, 25, 80), 3.6, 0.40),
            Golpe(mete + 0.05, (0, 0.14, -0.03), (-28, -5, -30), 4.2, 0.42),
            Golpe(da, (-0.03, 0.56, -0.10), (-130, -25, -150), 3.6, 0.36),
            Golpe(agarra, (0.05, 0.02, 0.01), (10, 12, 22), 3.8, 0.42)])

        sale = Curva((saca - 0.012, 0, 0), (saca + 0.085, POZO, 2.2), sigue=True)
        entra = Curva((0, 0.135), (mete - 0.075, 0.135), (mete, 0.098, -0.7), (mete + 0.075, ASOMA), (da - 0.004, ASOMA, 0), (da + 0.021, 0, 0))
        tuerce = Curva((0, 1), (mete - 0.09, 1), (mete - 0.012, 0), (self.FIN, 0))
        arriba = e.punto(0, 0.138, 0.093)
        self.sacado = lambda t: self.mueve(t) @ Matrix.Translation(self.eje * sale(t))
        self.puesto = lambda t: (self.mueve(t) @ Matrix.Translation(self.eje * entra(t)) @ Matrix.Translation(arriba)
                                 @ soporte((0, 0, 0), (9 * tuerce(t), 5 * tuerce(t), -11 * tuerce(t))) @ Matrix.Translation(-arriba))

        base = e.reposo @ BASE
        plana = izq.en((base.x - 0.004, base.z + 0.014, base.y - 0.012), (0.42, 0.06, 0.90), (0.06, 0.99, 0.10))
        golpea = lambda t: self.mueve(t) @ Matrix.Translation(self.eje * entra(t)) @ plana
        lejos = lambda t, dx, dy, dz, dedos, palma: izq.en(self.sitio(t, dx, dy, dz), dedos, palma)
        self.izquierda = (Camino()
                          .pega(0, saca + 0.085, self.coge("L", "", self.sacado))
                          .por(self.TIRA, izq.en((-0.075, -0.175, 0.500), (-0.50, 0.24, 0.83), (0.82, -0.28, 0.50)))
                          .por(0.52, izq.en((-0.225, -0.190, 0.445), (-0.72, 0.20, 0.66), (0.66, -0.20, 0.72)))
                          .por(0.63, izq.en((-0.270, -0.430, 0.330), (0.05, 0.10, 0.99), (0.95, -0.20, 0.10)))
                          .por(self.COGE, izq.en((-0.180, -0.470, 0.330), (0.20, 0.42, 0.88), (0.94, -0.30, -0.10)))
                          .por(0.92, izq.en((-0.045, -0.262, 0.445), (0.26, 0.44, 0.86), (0.90, -0.42, -0.05)))
                          .pega(mete - 0.045, mete + 0.080, self.coge("L", "", self.puesto), llega=(0.15, 0.30, 0.0), sale=(-0.35, -0.35, -0.05))
                          .por(da - 0.060, lejos(da - 0.060, -0.030, 0.150, -0.245, (0.42, 0.10, 0.90), (0.30, 0.95, 0.10)))
                          .pega(da, da + 0.022, golpea, llega=(0.10, 1.25, -0.10), sale=(-0.22, -0.40, 0))
                          .por(da + 0.125, lejos(da + 0.125, -0.052, 0.140, -0.135, (0.28, 0.44, 0.85), (0.93, 0.12, -0.34)))
                          .pega(agarra, self.FIN, self.coge("L"), llega=(0.65, -0.05, 0.05)))
        suelta, abierta, lisa = (izq.sin_torcer(POSTURAS[como]) for como in ("suelta", "abierta", "plana"))
        entre, floja = mezcla(suelta, abierta, 0.45), mezcla(self.posturas("L", (0, ""))(0), suelta, 0.35)
        self.dedos_l = self.posturas("L", (0, ""), (0.075, floja, -1), (0.17, "", 1), (self.TIRA - 0.045, ""), (self.TIRA + 0.030, abierta, 0), (0.58, suelta, 0),
                                     (0.65, suelta), (self.COGE - 0.02, ""), (mete + 0.035, ""), (da - 0.070, lisa, 0), (da + 0.015, lisa), (da + 0.100, entre, 0), (agarra - 0.060, entre),
                                     (agarra + 0.030, ""), (self.FIN, ""))
        fuera = {"Index1": (-8, 0, 3), "Index2": (-22, 0, 0), "Index3": (-14, 0, 0)}
        self.dedos_r = self.posturas("R", (0, ""), (0.02, ""), (0.13, fuera), (agarra + 0.02, fuera), (agarra + 0.15, ""), (self.FIN, ""))
        self.baja = lambda t: paso(0.10, 0.35, t) * (1 - paso(da + 0.05, agarra + 0.10, t))
        self.vuelo = None

    def sitio(self, t, x, y, z):
        """Un punto del arma en ese segundo, en la cámara de brazos (x derecha, y arriba, z delante)."""
        p = self.mueve(t) @ self.e.punto(x, y, z)
        return p.x, p.z, p.y

    def en_mano(self, t):
        """El cargador en la izquierda, cogido como en reposo."""
        return self.izquierda(t) @ self.e.palma0["L"].inverted()

    def volando(self, t):
        """El vacío, por el aire: con lo que le da la mano al soltarlo, dando vueltas."""
        if self.vuelo is None:
            antes, aqui, centro = self.en_mano(self.TIRA - 0.004), self.en_mano(self.TIRA), self.e.punto(0, 0.150, -0.030)
            self.vuelo = aqui, aqui @ centro, (aqui @ centro - antes @ centro) / 0.004
        aqui, donde, v = self.vuelo
        s = t - self.TIRA
        va = v * s + (cam(-3.0, 0.50, 0.95) - v) * (s - 0.05 * (1 - math.exp(-s / 0.05))) + cam(0, -4.9, 0) * s * s
        return Matrix.Translation(donde + va) @ Matrix.Rotation(math.radians(820 * (s - 0.04 * (1 - math.exp(-s / 0.04)))), 4, cam(0.15, 0.50, -0.85).normalized()) @ Matrix.Translation(-donde) @ aqui

    def pieza(self, nombre, t):
        if nombre != "Mag":
            return self.mueve(t)
        if t <= self.SACA + 0.085:
            return self.sacado(t)
        if self.TIRA < t < self.COGE:
            return self.volando(t)
        return self.en_mano(t) if t < self.METE - 0.045 else self.puesto(t)

    def palma(self, lado, t):
        return self.izquierda(t) if lado == "L" else super().palma(lado, t)

    def codo(self, lado, t):
        if lado == "R":
            return self.e.codo(lado, self.palma(lado, t), 0)
        k = self.baja(t)  # El hombro, bajo mientras anda suelta: que no se vea la manga.
        return self.e.codo(lado, self.palma(lado, t), None, (0.04 * k, -0.14 * k, 0.02 * k))

    def dedos(self, lado, t):
        return self.dedos_l(t) if lado == "L" else self.dedos_r(t)


TOMAS = (Recargar,)

if __name__ == "__main__":
    main(__doc__, os.path.join(HERE, "SmgTomas.blend"), ARMA, REPOSO, TOMAS, PIEZAS, de=montar)
