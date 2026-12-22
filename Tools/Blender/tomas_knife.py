"""
Las tomas del cuchillo: sacarlo (KnifeDraw) y las puñaladas (KnifeStab, KnifeCross). Las reproduce KnifeRig.

    crear     Monta las tomas con los números de aquí en KnifeTomas.blend (rehacerlas pisa los retoques):
              blender --background --factory-startup --python Tools/Blender/tomas_knife.py -- crear
    exportar  Lleva al juego las del .blend, con lo que se haya retocado:
              blender --background --factory-startup Tools/Blender/KnifeTomas.blend --python Tools/Blender/tomas_knife.py -- exportar

En el .blend se ven como en el juego desde la cámara "Camara" (Numpad 0). Qué es cada cosa y qué se puede tocar: tomas.py.
"""

import math
import os
import sys

from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)
from tomas import DEDOS, PULGAR, Curva, Golpe, Recorrido, Suave, Toma, cam, main, muelle  # noqa: E402

ARMA = "Knife"
REPOSO = ((0.20, -0.08, 0.46), (-32, -10, -8))  # restPosition y restRotation de KnifeMotion.
PIEZAS = ()
GRAVEDAD = Vector((0, 0, -9.8))
CENTRO = Vector((0, 0.006, -0.066))  # El centro de masas del cuchillo, junto a la guarda: en el aire gira alrededor de él.
BISAGRA = Vector((0, 0, 0.030))  # Donde lo aprietan el índice y el pulgar.


def de_vector(v):
    """El giro que da ese vector (grados)."""
    v = Vector(v)
    return Matrix.Rotation(math.radians(v.length), 3, v.normalized()) if v.length > 1e-6 else Matrix.Identity(3)


def a_vector(m):
    q = m.to_quaternion()
    if q.w < 0:
        q.negate()
    return Vector(q.axis) * math.degrees(q.angle) if q.angle > 1e-6 else Vector()


def postura(lugar, hoja, filo):
    """El cuchillo con el centro del mango en lugar, la punta hacia hoja y el filo hacia filo (cámara de brazos)."""
    z = -cam(*hoja).normalized()
    y = cam(*filo)
    y = (y - z * y.dot(z)).normalized()
    m = Matrix((y.cross(z), y, z)).transposed().to_4x4()
    m.translation = cam(*lugar)
    return m


class Sacar(Toma):
    """
    La mano sube con la hoja hacia arriba, lo carga con la muñeca y lo lanza; el cuchillo da media vuelta en el aire delante de la palma
    abierta, los dedos lo cogen al revés, la mano acusa el golpe y gira a la guardia.
    """

    NOMBRE, JUEGO = "Saque", "Draw"
    LLEGA, CARGA, SUELTA, COGE, FIN = 0.17, 0.255, 0.325, 0.55, 1.10  # La mano llega arriba, carga la muñeca, suelta el cuchillo, lo coge y acaba.
    MOMENTOS = {"suelta": SUELTA, "coge": COGE}

    # Los dedos abiertos (grados de cada falange) y el pulgar a medio camino, rodeando el mango por delante.
    ABIERTA = {"Index1": (4, 0, 7), "Index2": (-8, 0, 0), "Index3": (-6, 0, 0), "Middle1": (3, 0, 1), "Middle2": (-10, 0, 0), "Middle3": (-7, 0, 0),
               "Ring1": (0, 0, -5), "Ring2": (-13, 0, 0), "Ring3": (-8, 0, 0), "Pinky1": (-4, 0, -12), "Pinky2": (-16, 0, 0), "Pinky3": (-9, 0, 0),
               "MetaThumb": (10, 0, 20), "Thumb1": (10, 0, 0), "Thumb2": (-4, 0, 0)}
    LEVANTADO = {"MetaThumb": (-55, -10, 11), "Thumb1": (-16, 0, -4), "Thumb2": (-43, 0, 0)}

    def preparar(self):
        e, m = self.e, self.e.manos["R"]
        self.mano = m
        self.brazo0, self.palma0 = m.mundo("Arm"), m.mundo("Hand")
        self.hacia0 = (self.brazo0.to_3x3() @ Vector((0, 1, 0))).normalized()
        self.codo0 = self.palma0.translation - self.hacia0 * m.antebrazo
        self.union = m.union["Hand"].to_3x3()
        self.muneca0 = a_vector(self.union.inverted() @ self.brazo0.to_3x3().inverted() @ self.palma0.to_3x3())
        # El cuchillo en la mano: al revés, como en la guardia, y con la hoja hacia arriba, como sale.
        self.al_reves = self.palma0.inverted() @ e.reposo
        self.derecho = self.al_reves @ Matrix.Rotation(math.radians(179), 4, 'X')  # Sin llegar a 180: si se corta la toma, se da la vuelta por delante.
        codo, hacia, w = self.codo0, self.hacia0, self.muneca0
        codo, hacia = (codo.x, codo.z, codo.y), (hacia.x, hacia.z, hacia.y)
        a, r, s, c, f = self.LLEGA, self.CARGA, self.SUELTA, self.COGE, self.FIN
        # El codo y hacia dónde va el antebrazo: el codo tira y la mano llega detrás.
        self.donde = Suave(Curva((0, (0.425, -0.52, 0.17)), (0.07, (0.395, -0.425, 0.20)), (a, (0.345, -0.340, 0.225)), (r, (0.340, -0.358, 0.225)), (s, (0.330, -0.320, 0.225)),
                                (0.43, (0.330, -0.306, 0.222)), (c, (0.333, -0.322, 0.225)), (0.68, (0.344, -0.334, 0.232)), (0.86, codo), (f, codo)), 0.012)
        self.hacia = Suave(Curva((0, (0.20, 0.46, 0.86)), (0.07, (-0.12, 0.62, 0.77)), (a, (-0.47, 0.66, 0.58)), (r, (-0.42, 0.63, 0.65)), (s, (-0.49, 0.67, 0.56)),
                                 (0.43, (-0.50, 0.66, 0.56)), (c, (-0.50, 0.62, 0.60)), (0.68, (-0.46, 0.665, 0.59)), (0.86, hacia), (f, hacia)), 0.012)
        # El antebrazo sobre sí mismo: la palma hacia la cámara y, después de cogerlo, a la guardia.
        self.vuelta = Suave(Curva((0, 20), (0.07, 44), (a, 58), (r, 61), (s, 60), (0.43, 58), (c, 58), (0.655, 54), (0.82, -4), (0.94, 1.5), (f, 0)), 0.014)
        # La muñeca: flexión (- hacia la palma) y de lado (+ carga, - lanza).
        self.flexion = Suave(Curva((0, 24), (0.07, 10), (a, -6), (r, -4), (s, -4), (0.43, 4), (c, -4), (0.67, -8), (0.85, w.x + 5), (0.98, w.x - 1), (f, w.x)), 0.012)
        self.lado = Suave(Curva((0, 30), (0.07, 10), (a, -15), (r, 17), (s, -12, -640), (0.385, -30), (0.47, -11), (c, 9), (0.60, 14), (0.68, 10), (0.85, w.z - 6), (0.98, w.z + 1), (f, w.z)), 0.009)
        # Los dedos (0 cerrados, 1 abiertos) y el pulgar, que suelta antes y cierra el último (0,5: levantado del mango).
        self.abre = Curva((0, 0), (s - 0.040, 0), (s + 0.028, 1), (c - 0.080, 1), (c + 0.022, 0), (f, 0))
        self.pulgar = Curva((0, 0), (r, 0), (s - 0.025, 0.5), (s + 0.025, 1), (c - 0.020, 1), (c + 0.040, 0.5), (c + 0.095, 0), (f, 0))
        self.acomoda = Curva((0, 0), (0.80, 0), (0.875, 0.17), (0.97, 0), (f, 0))  # Ya en guardia, una pasada de los dedos por el mango.

    # ---------------------------------------------------------------- la mano

    def palma(self, lado, t):
        hacia, codo = cam(*self.hacia(t)).normalized(), cam(*self.donde(t))
        brazo = self.hacia0.rotation_difference(hacia).to_matrix() @ self.brazo0.to_3x3() @ Matrix.Rotation(math.radians(self.vuelta(t)), 3, 'Y')
        golpe = muelle(t, self.COGE, 0, 1, 3.0, 0.38)  # Al cogerlo, el cuchillo tira de la muñeca y de la mano.
        gira = de_vector((self.flexion(t) - 80 * golpe, self.muneca0.y, self.lado(t) - 400 * golpe))
        palma = (brazo @ self.union @ gira).to_4x4()
        palma.translation = codo + hacia * self.mano.antebrazo + Vector((0, 0, -0.55)) * golpe
        return palma

    def dedos(self, lado, t):
        out = {}
        suelta = t < (self.SUELTA + self.COGE) / 2
        for i, dedo in enumerate(DEDOS):
            # Al soltar abre primero el meñique (el cuchillo gira sobre el índice); al cogerlo, cierra primero el índice.
            turno = 0.009 * (3 - i) if suelta else 0.011 * i
            for j in (1, 2, 3):
                tarde = 0.007 * (j - 1)
                k = min(max(self.abre(t - turno - tarde), 0), 1) + self.acomoda(t - 0.028 * i - tarde)
                cerrado, abierto = self.mano.grados[f"{dedo}{j}"], self.ABIERTA[f"{dedo}{j}"]
                out[f"{dedo}{j}"] = [p + (q - p) * k for p, q in zip(cerrado, abierto)]
        for j, hueso in enumerate(PULGAR):
            k = min(max(self.pulgar(t - 0.005 * j), 0), 1) + 0.4 * self.acomoda(t + 0.02)
            # Una parábola por las tres posturas: cerrado, levantado y abierto.
            out[hueso] = [p * (1 - k) * (1 - 2 * k) + m * 4 * k * (1 - k) + q * k * (2 * k - 1)
                          for p, m, q in zip(self.mano.grados[hueso], self.LEVANTADO[hueso], self.ABIERTA[hueso])]
        return out

    # ---------------------------------------------------------------- el cuchillo

    def hoja(self, t):
        """En la mano hasta soltarlo y desde que lo coge; en medio, vuela: cae como cualquier cosa y gira siempre igual de rápido."""
        s, c = self.SUELTA, self.COGE
        if t <= s:
            return self.palma("R", t) @ self.derecho
        if t >= c:
            return self.palma("R", t) @ self.al_reves
        a, b = self.palma("R", s) @ self.derecho, self.palma("R", c) @ self.al_reves
        dura, x = c - s, (t - s) / (c - s)
        velocidad = (b @ CENTRO - a @ CENTRO - GRAVEDAD * (dura * dura / 2)) / dura
        q = (b.to_3x3() @ a.to_3x3().inverted()).to_quaternion()
        eje, angulo = Vector(q.axis), q.angle
        if eje.y > 0:  # Que gire hacia donde lo lanza la muñeca, al revés que las agujas del reloj visto desde la cámara.
            eje, angulo = -eje, 2 * math.pi - angulo
        giro = Matrix.Rotation(angulo * x, 3, eje) @ a.to_3x3()
        # Se separa un poco de la palma, hacia la cámara: los dedos se cierran por detrás.
        centro = a @ CENTRO + velocidad * (t - s) + GRAVEDAD * ((t - s) ** 2 / 2) + Vector((0, -0.034 * math.sin(math.pi * x), 0))
        return Matrix.Translation(centro - giro @ CENTRO) @ giro.to_4x4()

    def mueve(self, t):
        return self.hoja(t) @ self.e.reposo.inverted()

    def codo(self, lado, t):
        return self.palma(lado, t).translation - cam(*self.hacia(t)).normalized() * self.mano.antebrazo


class Clavar(Toma):
    """
    De arriba abajo: el puño sube a la sien, el mango bascula entre los dedos hasta dejar la punta al frente y todo baja de golpe con el cuerpo
    detrás. En GOLPE la punta toca; se hunde hasta FONDO, la mano la retuerce y la saca. Si no viene otra (SIGUE), sacude la hoja y
    vuelve a la guardia acomodando los dedos.
    """

    NOMBRE, JUEGO = "Clava", "Stab"
    ARRIBA, GOLPE, FONDO, SACA, SIGUE, FIN = 0.105, 11 / 60, 0.215, 0.275, 22 / 60, 54 / 60
    MOMENTOS = {"golpe": GOLPE, "sigue": SIGUE, "guardia": 0.60}  # Antes de volver a la guardia, la siguiente es la que cruza.
    # (segundo, dónde el puño, hacia dónde la punta, hacia dónde el filo); sin nada, en guardia.
    VUELVE = ((0.435, (0.190, -0.040, 0.432), (-0.40, -0.36, 0.84), (-0.20, 0.92, 0.32)),
              (0.505, (0.212, -0.100, 0.448), (-0.20, -0.94, 0.27), (-0.12, 0.30, 0.94)),
              (0.590, (0.199, -0.075, 0.461), (-0.235, -0.81, 0.535), (-0.147, 0.56, 0.81)),
              (0.690,), (FIN,))
    POSTURAS = ((0,),
                (0.050, (0.222, 0.004, 0.418), (-0.20, -0.52, 0.83), (-0.12, 0.84, 0.53)),
                (ARRIBA, (0.214, 0.080, 0.372), (-0.16, -0.10, 0.98), (-0.12, 0.99, 0.08)),
                (0.130, (0.198, 0.078, 0.392), (-0.16, -0.14, 0.98), (-0.16, 0.98, 0.12)),
                (GOLPE, (0.080, -0.048, 0.540), (-0.16, -0.62, 0.77), (-0.42, 0.68, 0.60)),
                (FONDO, (0.044, -0.116, 0.578), (-0.14, -0.80, 0.58), (-0.50, 0.44, 0.74)),
                (SACA, (0.046, -0.122, 0.570), (-0.12, -0.83, 0.54), (0.20, 0.52, 0.83)),
                (SIGUE, (0.110, -0.056, 0.446), (-0.18, -0.72, 0.67), (-0.02, 0.68, 0.73))) + VUELVE
    SACUDE = ((FONDO, (0.12, -0.12, 0.10), (90, 40, 120), 8.0, 0.28),)
    CUERPO = ((0, (0, 0, 0)), (ARRIBA, (0.05, -0.05, -0.05)), (0.130, (0.05, -0.05, -0.04)), (FONDO, (-0.05, -0.05, 0.10)), (SACA, (-0.05, -0.05, 0.10)), (0.50, (0, 0, 0)), (FIN, (0, 0, 0)))  # Lo que se mueve el hombro.
    ABRE = ((0, 0), (ARRIBA, 0.5), (GOLPE, 0.1), (0.5, 0), (FIN, 0))  # Cuánto se abre el codo.
    BASCULA = ((0, 0), (ARRIBA, 17), (0.130, 17), (GOLPE - 0.012, 0), (0.375, 0), (0.435, 15), (0.490, 0), (FIN, 0))  # Lo que se inclina el mango entre los dedos, con el índice y el pulgar de bisagra (grados).
    SUELTOS = {"Index": 0.12, "Middle": 0.26, "Ring": 0.44, "Pinky": 0.60}  # Cuánto se abre entonces cada dedo.

    def preparar(self):
        e = self.e
        claves = [(t, e.reposo if not p else postura(*p)) for t, *p in self.POSTURAS]
        self.mueve = Recorrido(e.reposo, e.reposo.translation, *claves, golpes=[Golpe(*g) for g in self.SACUDE], sigma=0.009)
        self.cuerpo, self.abre, self.bascula = Suave(Curva(*self.CUERPO), 0.015), Suave(Curva(*self.ABRE), 0.015), Suave(Curva(*self.BASCULA), 0.008)
        firme, suelta = self.floja("R", 0), self.floja("R", 1)
        abiertos = {h: q.slerp(suelta[h], self.SUELTOS.get(h[:-1], 0.10)) for h, q in firme.items()}
        self.dedos_r = self.posturas("R", (0, ""), (self.ARRIBA - 0.025, abiertos, -1), (self.GOLPE - 0.045, "", 1), (0.350, ""), (0.415, abiertos, -1), (0.475, "", 1),
                                     (0.570, ""), (0.665, self.floja("R", 0.30), -1), (0.770, "", 1), (self.FIN + 0.1, ""), turno=0.010, falange=0.004)

    def palma(self, lado, t):
        bisagra = Matrix.Translation(BISAGRA) @ Matrix.Rotation(math.radians(-self.bascula(t)), 4, 'X') @ Matrix.Translation(-BISAGRA)
        return self.mueve(t) @ self.e.reposo @ bisagra @ self.e.reposo.inverted() @ self.e.palma0[lado]

    def codo(self, lado, t):
        return self.e.codo(lado, self.palma(lado, t), None, self.cuerpo(t), (0.45 + self.abre(t), -1, -0.15))

    def dedos(self, lado, t):
        return self.dedos_r(t)


class Cruzar(Clavar):
    """La que se encadena: el puño, recién sacado, cruza hacia el hombro izquierdo y vuelve a caer hacia la derecha. Empieza donde la otra dice SIGUE."""

    NOMBRE, JUEGO = "Cruza", "Cross"
    ARRIBA, GOLPE, FONDO, SACA, SIGUE, FIN = Clavar.ARRIBA, Clavar.GOLPE, Clavar.FONDO, Clavar.SACA, Clavar.SIGUE, Clavar.FIN
    POSTURAS = ((0, *Clavar.POSTURAS[7][1:]),
                (0.050, (0.022, -0.014, 0.415), (-0.58, -0.40, 0.71), (-0.30, 0.88, 0.36)),
                (ARRIBA, (-0.070, 0.036, 0.392), (-0.84, -0.06, 0.54), (-0.20, 0.96, -0.10)),
                (0.130, (-0.068, 0.034, 0.408), (-0.80, -0.10, 0.59), (-0.24, 0.96, 0.00)),
                (GOLPE, (0.040, -0.050, 0.540), (-0.24, -0.58, 0.78), (-0.42, 0.72, 0.55)),
                (FONDO, (0.094, -0.114, 0.578), (-0.06, -0.80, 0.59), (-0.50, 0.46, 0.73)),
                (SACA, (0.096, -0.120, 0.570), (-0.12, -0.83, 0.54), (0.10, 0.54, 0.83)),
                (SIGUE, (0.140, -0.054, 0.446), (-0.22, -0.70, 0.68), (-0.10, 0.68, 0.72))) + Clavar.VUELVE
    SACUDE = ((FONDO, (-0.12, -0.12, 0.10), (90, -40, -120), 8.0, 0.28),)
    CUERPO = ((0, (-0.02, -0.03, 0.05)), (ARRIBA, (-0.10, -0.10, 0.05)), (0.130, (-0.10, -0.10, 0.06)), (FONDO, (-0.02, -0.05, 0.10)), (SACA, (-0.02, -0.05, 0.10)), (0.50, (0, 0, 0)), (FIN, (0, 0, 0)))
    ABRE = ((0, 0), (ARRIBA, 0.3), (GOLPE, 0.3), (0.5, 0), (FIN, 0))


TOMAS = (Sacar, Clavar, Cruzar)

if __name__ == "__main__":
    main(__doc__, os.path.join(HERE, "KnifeTomas.blend"), ARMA, REPOSO, TOMAS, en_la_mano=True)
