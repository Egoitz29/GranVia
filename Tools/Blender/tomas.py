"""
Lo común a las animaciones de las armas hechas con números (sacarlas, recargarlas, atacar): los tomas_<arma>.py.

Una toma dice, para cada instante, dónde está el arma, las piezas que se le sueltan y cada hueso de las manos: curvas para lo que
lleva el brazo (Curva, Suave), caminos para la mano que suelta una cosa y coge otra (Camino), posturas de los dedos una detrás de
otra (Dedos) y muelles para lo que pasa al dar o agarrar algo de golpe (Golpe, muelle). De ahí:
  - clavar() la deja como fotogramas clave en el .blend, donde se puede ver y retocar; un .blend puede llevar varias, seguidas;
  - exportar() lleva al juego lo que haya en el .blend, retoques incluidos: un fotograma detrás de otro, en
    Assets/_Project/Resources/Arsenal/<Arma>/<Arma><Toma>.asset (WeaponTake.cs), que reproduce WeaponTakes.cs.

El reposo es el arma en la mano, tal como la deja el FBX del juego: todo se guarda respecto a él. Una toma acaba en reposo.

Los números van como en Unity, en la cámara de brazos (x derecha, y arriba, z delante); cam() los pasa a Blender (x derecha,
y delante, z arriba), con la cámara en el origen mirando a +Y. Tiempos en segundos. Los puntos del arma, en su espacio en Blender
(create_arsenal_toon.py).
"""

import json
import math
import os
import re
import sys

import bpy
import numpy as np
from mathutils import Euler, Matrix, Quaternion, Vector

PROJECT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
FPS = 60
INICIO = 1  # Fotograma en el que empieza la primera toma; en el anterior, el reposo.
REPOSO = "Reposo"
SWAP = Matrix(((1, 0, 0, 0), (0, 0, 1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))  # Unity (x, y, z) <-> Blender (x, z, y).
DEDOS = ("Index", "Middle", "Ring", "Pinky")
PULGAR = ("MetaThumb", "Thumb1", "Thumb2")
HUECO = Vector((0, 0.350, -0.030))  # El centro de lo que se empuña, en el espacio del brazo (palma hacia -Z).


def cam(x, y, z):
    """Un punto o una dirección de la cámara de brazos, en Blender."""
    return Vector((x, z, y))


def soporte(posicion, giro):
    """La pose de un arma en el juego (posición y ángulos de Unity), como matriz de Blender."""
    x, y, z = (math.radians(v) for v in giro)
    turn = Matrix.Rotation(y, 4, 'Y') @ Matrix.Rotation(x, 4, 'X') @ Matrix.Rotation(z, 4, 'Z')
    return SWAP @ (Matrix.Translation(posicion) @ turn) @ SWAP


# --------------------------------------------------------------------------- curvas


class Curva:
    """
    Pasa por (segundo, valor[, pendiente]) con velocidad continua y sin pasarse de las claves: en los picos y las mesetas,
    velocidad cero. El valor puede ser un número o una tupla. sigue: después de la última clave continúa a su velocidad.
    """

    def __init__(self, *claves, sigue=False):
        self.sigue = sigue
        self.t = [k[0] for k in claves]
        self.v = [np.atleast_1d(np.array(k[1], float)) for k in claves]
        self.numero = np.ndim(claves[0][1]) == 0
        self.m = []
        for i, k in enumerate(claves):
            if len(k) > 2:
                self.m.append(np.atleast_1d(np.array(k[2], float)) * np.ones_like(self.v[i]))
            elif i in (0, len(claves) - 1):
                self.m.append(np.zeros_like(self.v[i]))
            else:
                a, b = self.t[i] - self.t[i - 1], self.t[i + 1] - self.t[i]
                da, db = (self.v[i] - self.v[i - 1]) / a, (self.v[i + 1] - self.v[i]) / b
                w1, w2 = 2 * b + a, b + 2 * a
                with np.errstate(divide="ignore", invalid="ignore"):
                    m = (w1 + w2) / (w1 / da + w2 / db)
                self.m.append(np.where(da * db > 0, m, 0.0))

    def valor(self, t):
        if t <= self.t[0]:
            return self.v[0]
        if t >= self.t[-1]:
            return self.v[-1] + (self.m[-1] * (t - self.t[-1]) if self.sigue else 0.0)
        i = max(j for j in range(len(self.t)) if self.t[j] <= t)
        h = self.t[i + 1] - self.t[i]
        s = (t - self.t[i]) / h
        return ((2 * s ** 3 - 3 * s ** 2 + 1) * self.v[i] + (s ** 3 - 2 * s ** 2 + s) * h * self.m[i]
                + (-2 * s ** 3 + 3 * s ** 2) * self.v[i + 1] + (s ** 3 - s ** 2) * h * self.m[i + 1])

    def __call__(self, t):
        v = self.valor(t)
        return float(v[0]) if self.numero else v


class Suave:
    """La misma curva por un filtro gaussiano de sigma segundos: quita los tirones entre claves sin cambiar los tiempos."""

    def __init__(self, curva, sigma, desde=-0.2, hasta=None, por_segundo=480):
        hasta = curva.t[-1] + 8 * sigma + 0.1 if hasta is None else hasta
        self.desde, self.por_segundo, self.numero = desde, por_segundo, curva.numero
        valores = np.array([np.atleast_1d(curva(t)) for t in np.arange(desde, hasta, 1 / por_segundo)])
        medio = int(4 * sigma * por_segundo) + 1
        k = np.exp(-0.5 * (np.arange(-medio, medio + 1) / por_segundo / sigma) ** 2)
        k /= k.sum()
        con_bordes = np.vstack([np.repeat(valores[:1], medio, 0), valores, np.repeat(valores[-1:], medio, 0)])
        self.valores = np.stack([np.convolve(con_bordes[:, c], k, "valid") for c in range(valores.shape[1])], 1)

    def __call__(self, t):
        x = min(max((t - self.desde) * self.por_segundo, 0), len(self.valores) - 1.001)
        i = int(x)
        v = self.valores[i] + (self.valores[i + 1] - self.valores[i]) * (x - i)
        return float(v[0]) if self.numero else v


def paso(a, b, t):
    """0 → 1, suave, entre a y b."""
    x = min(max((t - a) / (b - a), 0.0), 1.0)
    return x * x * (3 - 2 * x)


def muelle(t, desde, x0, v0, hz=2.6, freno=0.5):
    """Lo que le queda por asentarse a algo que en desde estaba a x0 de su sitio y venía a v0 por segundo."""
    if t < desde:
        return 0.0
    w = 2 * math.pi * hz
    wd = w * math.sqrt(1 - freno ** 2)
    x = t - desde
    return math.exp(-freno * w * x) * (x0 * math.cos(wd * x) + (v0 + freno * w * x0) / wd * math.sin(wd * x))


class Golpe:
    """Algo que recibe un golpe en ese segundo: sale a esa velocidad (lugar en m/s, giro en grados/s) y se asienta como un muelle."""

    def __init__(self, segundo, lugar=(0, 0, 0), giro=(0, 0, 0), hz=3.0, freno=0.4):
        self.segundo, self.lugar, self.giro, self.hz, self.freno = segundo, np.array(lugar, float), np.array(giro, float), hz, freno

    def __call__(self, t):
        k = muelle(t, self.segundo, 0, 1, self.hz, self.freno)
        return self.lugar * k, self.giro * k


class Trazo:
    """Pasa por esos valores en esos segundos con velocidad y aceleración continuas. En los extremos, la velocidad que se diga (None: la que le salga)."""

    def __init__(self, segundos, valores, sale=None, llega=None):
        self.t, self.v = np.array(segundos, float), np.array(valores, float)
        n, h = len(self.t), np.diff(self.t)
        d = np.diff(self.v, axis=0) / h[:, None]
        a, b = np.zeros((n, n)), np.zeros_like(self.v)
        a[0, 0], b[0] = (1, sale) if sale is not None else (2, 3 * d[0])
        a[-1, -1], b[-1] = (1, llega) if llega is not None else (2, 3 * d[-1])
        if sale is None:
            a[0, 1] = 1
        if llega is None:
            a[-1, -2] = 1
        for i in range(1, n - 1):
            a[i, i - 1], a[i, i], a[i, i + 1] = h[i], 2 * (h[i - 1] + h[i]), h[i - 1]
            b[i] = 3 * (h[i] * d[i - 1] + h[i - 1] * d[i])
        self.m = np.linalg.solve(a, b)

    def __call__(self, t):
        t = min(max(t, self.t[0]), self.t[-1])
        i = min(int(np.searchsorted(self.t, t, "right")) - 1, len(self.t) - 2)
        h = self.t[i + 1] - self.t[i]
        s = (t - self.t[i]) / h
        return ((2 * s ** 3 - 3 * s ** 2 + 1) * self.v[i] + (s ** 3 - 2 * s ** 2 + s) * h * self.m[i]
                + (-2 * s ** 3 + 3 * s ** 2) * self.v[i + 1] + (s ** 3 - s ** 2) * h * self.m[i + 1])


class Camino:
    """
    Por dónde va una palma, o lo que lleve: agarrada a algo que se mueve (pega) y volando de una cosa a otra por los sitios que se digan
    (por). Suelta y coge a la velocidad de lo que toca más la que se le dé (sale, llega: m/s), así que ni patina ni da tirones.
    """

    def __init__(self):
        self.pasos = []  # (desde, hasta, matriz en cada segundo, con qué velocidad llega, con cuál sale)
        self.vuelos = None

    def pega(self, desde, hasta, donde, llega=(0, 0, 0), sale=(0, 0, 0)):
        self.pasos.append((desde, hasta, donde, np.array(cam(*llega)), np.array(cam(*sale))))
        return self

    def por(self, segundo, matriz):
        self.pasos.append((segundo, segundo, matriz, None, None))
        return self

    def volar(self):
        """Los vuelos entre lo que se agarra."""
        self.vuelos = []
        un_poco = 1e-3
        fijos = [i for i, p in enumerate(self.pasos) if p[3] is not None]
        cortes = sorted({0, len(self.pasos) - 1, *fijos})
        for a, b in zip(cortes, cortes[1:]):
            tramo = self.pasos[a:b + 1]
            segundos, lugares, giros = [], [], []
            for i, (desde, hasta, donde, _, _) in enumerate(tramo):
                t = hasta if i == 0 else desde
                m = donde(t) if callable(donde) else donde
                q = m.to_quaternion()
                if giros and q.dot(giros[-1]) < 0:
                    q.negate()
                segundos.append(t)
                lugares.append(m.translation)
                giros.append(q)

            def lleva(paso, t, dt, q0):  # La velocidad de lo que se agarra.
                m0, m1 = paso(t), paso(t + dt)
                q1 = m1.to_quaternion()
                q0 = m0.to_quaternion() if q0 is None else q0
                if q1.dot(q0) < 0:
                    q1.negate()
                return np.array((m1.translation - m0.translation) / dt), (np.array(q1) - np.array(q0)) / dt

            v0, w0, v1, w1 = None, None, None, None
            if tramo[0][3] is not None:
                v0, w0 = lleva(tramo[0][2], segundos[0], -un_poco, giros[0])
                v0 = v0 + tramo[0][4]
            if tramo[-1][3] is not None:
                v1, w1 = lleva(tramo[-1][2], segundos[-1], un_poco, giros[-1])
                v1 = v1 + tramo[-1][3]
            self.vuelos.append((segundos[0], segundos[-1], Trazo(segundos, lugares, v0, v1), Trazo(segundos, [tuple(q) for q in giros], w0, w1)))

    def __call__(self, t):
        if self.vuelos is None:
            self.volar()
        for i, (desde, hasta, donde, llega, _) in enumerate(self.pasos):  # Lo primero y lo último, agarrado desde siempre y para siempre.
            if llega is not None and (desde <= t or i == 0) and (t <= hasta or i == len(self.pasos) - 1):
                return donde(t)
        for desde, hasta, lugar, giro in self.vuelos:
            if t <= hasta or (desde, hasta) == self.vuelos[-1][:2]:
                m = Quaternion(giro(t)).normalized().to_matrix().to_4x4()
                m.translation = Vector(lugar(t))
                return m
        raise ValueError(f"el camino no llega a {t}")


# --------------------------------------------------------------------------- la mano


class Mano:
    """
    El esqueleto de una mano (create_death_arm.build_armature) con la postura con la que viene, que es la que empuña.
    La izquierda es la derecha en espejo: aquí todos sus huesos van como giros propios, igual que en la derecha.
    """

    def __init__(self, rig):
        self.rig = rig
        self.izquierda = rig.matrix_world.determinant() < 0
        self.espejo_x = Matrix.Diagonal((-1, 1, 1, 1)) if self.izquierda else Matrix.Identity(4)
        self.escala = abs(rig.matrix_world.determinant()) ** (1 / 3)
        self.huesos = [b.name for b in rig.data.bones]
        self.padre = {b.name: b.parent.name if b.parent else None for b in rig.data.bones}
        self.local = {b.name: self.espejo(b.matrix_local) for b in rig.data.bones}
        self.postura = {b.name: b.matrix_basis.copy() for b in rig.pose.bones}
        self.union = {b: self.local[self.padre[b]].inverted() @ self.local[b] if self.padre[b] else self.local[b] for b in self.huesos}
        self.grados = {b: [math.degrees(a) for a in m.to_euler('XYZ')] for b, m in self.postura.items()}
        self.antebrazo = self.union["Hand"].translation.length * self.escala

    def espejo(self, m):
        return self.espejo_x @ m @ self.espejo_x

    def en(self, centro, dedos, palma):
        """La palma (el hueso Hand) con el hueco de la mano en centro, los nudillos hacia dedos y mirando hacia palma (cámara de brazos)."""
        y = cam(*dedos).normalized()
        z = -cam(*palma)
        z = (z - y * z.dot(y)).normalized()
        giro = Matrix((y.cross(z), y, z)).transposed()
        m = (giro @ self.local["Hand"].to_3x3()).to_4x4()
        m.translation = cam(*centro) - giro @ (HUECO - self.local["Hand"].translation) * self.escala
        return m

    def sin_torcer(self, postura):
        """
        Esa postura con el pulgar apuntando igual pero sin girar sobre sí mismo desde como empuña: hay agarres que lo llevan muy torcido, y
        al soltarlos daría media vuelta.
        """
        y, suyo, nuevo, out = Vector((0, 1, 0)), Matrix.Identity(3), Matrix.Identity(3), dict(postura)
        for hueso in PULGAR:
            union = self.union[hueso].to_3x3()
            suyo = suyo @ union @ self.espejo(giro_de(postura[hueso]).to_matrix().to_4x4()).to_3x3()
            sitio = nuevo @ union
            empunando = sitio @ self.espejo(self.postura[hueso].to_quaternion().to_matrix().to_4x4()).to_3x3()
            nuevo = (empunando @ y).rotation_difference(suyo @ y).to_matrix() @ empunando
            out[hueso] = self.espejo((sitio.inverted() @ nuevo).to_4x4()).to_quaternion()
        return out

    def mundo(self, hueso):
        """El hueso tal como está ahora en la escena, sin la escala."""
        m = self.rig.matrix_world @ self.rig.pose.bones[hueso].matrix @ self.espejo_x
        out = m.to_3x3().normalized().to_4x4()
        out.translation = m.translation
        return out


class Pose:
    """
    Cómo está una mano en un instante. palma: el hueso Hand en el mundo; codo: el punto del que viene el antebrazo (la muñeca
    se dobla lo que haga falta: flexion y lado, en grados); dedos: {hueso: grados (x, y, z) o giro}, los demás, empuñando.
    """

    def __init__(self, mano, palma, codo, dedos=None):
        self.mano = m = mano
        recto = palma.to_3x3() @ m.union["Hand"].to_3x3().inverted()  # El antebrazo si la muñeca no se doblara.
        hacia = (palma.translation - Vector(codo)).normalized()
        eje = (recto @ Vector((0, 1, 0))).normalized()
        brazo = (eje.rotation_difference(hacia).to_matrix() @ recto).to_4x4()
        brazo.translation = palma.translation - hacia * m.antebrazo
        visto = recto.inverted() @ hacia
        self.flexion = math.degrees(math.asin(max(-1.0, min(1.0, -visto.z))))
        self.lado = math.degrees(math.atan2(visto.x, visto.y))
        self.mundo = {"Arm": brazo, "Hand": palma.copy()}
        for hueso in m.huesos:
            if hueso in self.mundo:
                continue
            giro = m.postura[hueso].to_3x3().to_4x4()
            if dedos and hueso in dedos:
                d = dedos[hueso]
                giro = (d if isinstance(d, Quaternion) else Euler([math.radians(a) for a in d], 'XYZ')).to_matrix().to_4x4()
            union = Matrix.Translation(m.union[hueso].translation * m.escala) @ m.union[hueso].to_3x3().to_4x4()
            self.mundo[hueso] = self.mundo[m.padre[hueso]] @ union @ m.espejo(giro)

    def poner(self):
        """La pone en el esqueleto de la escena: el brazo entero con el objeto y los demás huesos, girados."""
        m, rig = self.mano, self.mano.rig
        rig.matrix_world = self.mundo["Arm"] @ Matrix.Scale(m.escala, 4) @ m.local["Arm"].inverted() @ m.espejo_x
        for hueso in m.huesos:
            if hueso == "Arm":
                rig.pose.bones[hueso].matrix_basis = Matrix.Identity(4)
                continue
            aqui = self.mundo[m.padre[hueso]].to_3x3().inverted() @ self.mundo[hueso].to_3x3()
            rig.pose.bones[hueso].matrix_basis = m.espejo((m.union[hueso].to_3x3().inverted() @ aqui).to_4x4())


# --------------------------------------------------------------------------- los dedos

# Posturas de la mano (grados de cada hueso: x flexión, - hacia la palma; y torsión; z de lado). Lo que no se diga, empuñando.
POSTURAS = {
    "suelta": {"Index1": (-24, 0, 4), "Index2": (-38, 0, 0), "Index3": (-22, 0, 0), "Middle1": (-31, 0, 0), "Middle2": (-44, 0, 0), "Middle3": (-26, 0, 0),
               "Ring1": (-37, 0, -3), "Ring2": (-48, 0, 0), "Ring3": (-28, 0, 0), "Pinky1": (-41, 0, -7), "Pinky2": (-48, 0, 0), "Pinky3": (-28, 0, 0),
               "MetaThumb": (-6, 0, 8), "Thumb1": (-8, 0, 0), "Thumb2": (-20, 0, 0)},
    "abierta": {"Index1": (-2, 0, 9), "Index2": (-14, 0, 0), "Index3": (-9, 0, 0), "Middle1": (-5, 0, 2), "Middle2": (-17, 0, 0), "Middle3": (-11, 0, 0),
                "Ring1": (-9, 0, -5), "Ring2": (-21, 0, 0), "Ring3": (-13, 0, 0), "Pinky1": (-14, 0, -13), "Pinky2": (-24, 0, 0), "Pinky3": (-14, 0, 0),
                "MetaThumb": (10, 0, 18), "Thumb1": (8, 0, 0), "Thumb2": (-6, 0, 0)},
    "plana": {"Index1": (2, 0, 1), "Index2": (-7, 0, 0), "Index3": (-4, 0, 0), "Middle1": (1, 0, 0), "Middle2": (-8, 0, 0), "Middle3": (-5, 0, 0),
              "Ring1": (0, 0, -1), "Ring2": (-9, 0, 0), "Ring3": (-5, 0, 0), "Pinky1": (-2, 0, -4), "Pinky2": (-11, 0, 0), "Pinky3": (-6, 0, 0),
              "MetaThumb": (2, 0, 10), "Thumb1": (2, 0, 0), "Thumb2": (-8, 0, 0)},
    "puño": {"Index1": (-68, 0, 0), "Index2": (-92, 0, 0), "Index3": (-55, 0, 0), "Middle1": (-72, 0, 0), "Middle2": (-94, 0, 0), "Middle3": (-56, 0, 0),
             "Ring1": (-75, 0, 0), "Ring2": (-94, 0, 0), "Ring3": (-56, 0, 0), "Pinky1": (-78, 0, 0), "Pinky2": (-92, 0, 0), "Pinky3": (-56, 0, 0),
             "MetaThumb": (-40, 0, -6), "Thumb1": (-30, 0, 0), "Thumb2": (-42, 0, 0)},
}


def giro_de(v):
    """Un giro dado en grados (x, y, z) o ya como Quaternion."""
    return v.copy() if isinstance(v, Quaternion) else Euler([math.radians(a) for a in v], 'XYZ').to_quaternion()


def mezcla(a, b, k):
    """Una postura entre a y b (diccionarios completos)."""
    return {hueso: giro_de(a[hueso]).slerp(giro_de(b[hueso]), k) for hueso in a}


class Dedos:
    """
    Los dedos de una mano, de postura en postura: (segundo, postura[, orden]). La postura es un nombre de POSTURAS, el de un agarre de
    la escena, "" (empuñando) o un diccionario. Cada falange va algo después que la anterior y cada dedo, que el de al lado: orden 1,
    primero el índice (al coger); -1, primero el meñique (al soltar); 0, todos a la vez.
    """

    def __init__(self, mano, *claves, agarres=None, turno=0.011, falange=0.007):
        self.empunando = {h: mano.postura[h].to_quaternion() for h in mano.huesos if h not in ("Arm", "Hand") and h[4:] not in DEDOS}
        self.curvas = {}

        def de(postura, hueso):
            if isinstance(postura, str):
                postura = {} if not postura else agarres[postura].dedos if agarres and postura in agarres else POSTURAS[postura]
            return giro_de(postura[hueso]) if hueso in postura else self.empunando[hueso]

        for hueso, base in self.empunando.items():
            if hueso in PULGAR:
                dedo, tarde = None, 0.5 * falange * PULGAR.index(hueso)
            else:
                dedo, tarde = DEDOS.index(hueso[:-1]), falange * (int(hueso[-1]) - 1)
            puntos = []
            for t, postura, *orden in claves:
                orden = orden[0] if orden else 1
                espera = 0 if orden == 0 else (dedo if orden > 0 else 3 - dedo) if dedo is not None else (3.0 if orden > 0 else 0.5)
                q = base.inverted() @ de(postura, hueso)
                if q.w < 0:
                    q.negate()
                puntos.append((t + turno * espera + tarde, tuple(Vector(q.axis) * q.angle if q.angle > 1e-6 else Vector())))
            for a, b in zip(puntos, puntos[1:]):
                if b[0] - a[0] < 0.01:
                    raise ValueError(f"las posturas de {hueso} van demasiado seguidas: {a[0]:.3f} y {b[0]:.3f} s")
            self.curvas[hueso] = Curva(*puntos) if len(puntos) > 1 else (lambda t, v=np.array(puntos[0][1]): v)

    def __call__(self, t):
        out = {}
        for hueso, curva in self.curvas.items():
            v = Vector(curva(t))
            out[hueso] = self.empunando[hueso] @ (Quaternion(v, v.length) if v.length > 1e-6 else Quaternion())
        return out


# --------------------------------------------------------------------------- el arma y sus tomas

HOMBROS = {"R": (0.20, -0.21, -0.08), "L": (-0.20, -0.21, -0.08)}  # En la cámara de brazos.
BRAZO = 0.30
MUNECA = {"flexion": (-46, -62, 46, 62), "lado": (-20, -32, 24, 36)}  # Hasta dónde se dobla sin más y hasta dónde como mucho (grados).


def tope(grados, cual):
    """Los grados de la muñeca sin pasarse de lo que da."""
    menos, minimo, mas, maximo = MUNECA[cual]
    if menos <= grados <= mas:
        return grados
    desde, hasta = (menos, minimo) if grados < menos else (mas, maximo)
    return desde + (hasta - desde) * math.tanh((grados - desde) / (hasta - desde))


class Agarre:
    """Una forma de coger algo: la palma, en el espacio del arma en reposo, y los giros de los dedos."""

    def __init__(self, palma, dedos):
        self.palma, self.dedos = palma, dedos


class Escena:
    """
    El arma delante de la cámara con sus manos (esqueletos) y las piezas que se le sueltan, tal como están en reposo.
    reposo: posición y giro del arma en la mano (<Arma>Motion), o el nombre del objeto que hace de soporte.
    """

    def __init__(self, arma, reposo, piezas=()):
        scene = bpy.context.scene
        for marca in scene.timeline_markers:
            if marca.name == REPOSO:
                scene.frame_set(marca.frame)
        bpy.context.view_layer.update()
        self.arma, self.reposo = arma, bpy.data.objects[reposo].matrix_world.copy() if isinstance(reposo, str) else soporte(*reposo)
        self.cuerpo = bpy.data.objects[arma]
        self.manos = {lado: Mano(bpy.data.objects[f"{arma}_Hand{lado}_Rig"]) for lado in "RL" if f"{arma}_Hand{lado}_Rig" in bpy.data.objects}
        self.piezas = {nombre: bpy.data.objects[f"{arma}_{nombre}"] for nombre in piezas}
        self.mundo0 = {obj: obj.matrix_world.copy() for obj in [self.cuerpo, *self.piezas.values()]}
        self.palma0 = {lado: mano.mundo("Hand") for lado, mano in self.manos.items()}
        self.codo0 = {lado: mano.mundo("Arm").translation - self.codo_natural(lado, self.palma0[lado].translation) for lado, mano in self.manos.items()}
        guardados = json.loads(scene.get("agarres", "{}"))
        self.agarres = {nombre: Agarre(Matrix(a["palma"]), {h: Quaternion(q) for h, q in a["dedos"].items()}) for nombre, a in guardados.items()}

    def codo_natural(self, lado, muneca, hombro=(0, 0, 0), cae=None):
        """El codo de un brazo que sale del hombro (hombro: lo que lo adelanta o lo baja el cuerpo) y cae hacia abajo y hacia fuera (o hacia cae)."""
        hombro, largo = cam(*HOMBROS[lado]) + cam(*hombro), self.manos[lado].antebrazo
        va = muneca - hombro
        d = va.length
        va.normalize()
        if d >= (BRAZO + largo) * 0.995:
            return muneca - va * largo
        a = (BRAZO ** 2 - largo ** 2 + d * d) / (2 * d)
        cae = cam(*(cae or (0.45 if lado == "R" else -0.45, -1, -0.15)))
        cae = (cae - va * cae.dot(va)).normalized()
        return hombro + va * a + cae * math.sqrt(max(BRAZO ** 2 - a * a, 0))

    def codo(self, lado, palma, lejos=None, hombro=(0, 0, 0), cae=None):
        """El codo para esa palma: cerca de su sitio, el del arma en reposo; lejos (0..1), el que le sale al brazo."""
        muneca = palma.translation
        if lejos is None:
            lejos = paso(0.05, 0.28, (muneca - self.palma0[lado].translation).length)
        return self.con_muneca(lado, palma, self.codo_natural(lado, muneca, hombro, cae) + self.codo0[lado] * (1 - lejos))

    def con_muneca(self, lado, palma, codo):
        """Ese codo; si la muñeca se pasa de lo que da, sube o se abre lo que haga falta."""
        pose = Pose(self.manos[lado], palma, codo)
        flexion, de_lado = tope(pose.flexion, "flexion"), tope(pose.lado, "lado")
        if (flexion, de_lado) == (pose.flexion, pose.lado):
            return codo
        f, l = math.radians(flexion), math.radians(de_lado)
        recto = palma.to_3x3() @ self.manos[lado].union["Hand"].to_3x3().inverted()
        return palma.translation - recto @ Vector((math.sin(l) * math.cos(f), math.cos(l) * math.cos(f), -math.sin(f))) * self.manos[lado].antebrazo

    def punto(self, x, y, z):
        """Un punto del arma en reposo, en el mundo."""
        return self.reposo @ Vector((x, y, z))


class Toma:
    """
    Una toma: qué hay en cada segundo. Las de cada arma dicen cuánto dura (FIN), sus instantes (MOMENTOS), cómo se mueve el arma
    (mueve) y, si no van pegadas a ella, las manos (palma, codo, dedos) y las piezas (pieza).
    """

    NOMBRE = "Saque"  # El de sus marcadores en el .blend.
    JUEGO = "Draw"    # El del archivo: <Arma><JUEGO>.asset.
    FIN = 1.0
    MOMENTOS = {}

    def __init__(self, escena):
        self.e = escena
        self.preparar()

    def preparar(self):
        """Las curvas y los caminos."""

    def mueve(self, t):
        """Lo que se ha movido el arma desde su reposo, en el mundo."""
        return Matrix.Identity(4)

    def palma(self, lado, t):
        return self.mueve(t) @ self.e.palma0[lado]

    def lejos(self, lado, t):
        """Cuánto sale el antebrazo de donde le pide el cuerpo (1) y no de donde en reposo (0). None: según se aleja la mano de su sitio."""
        return None

    def codo(self, lado, t):
        return self.e.codo(lado, self.palma(lado, t), self.lejos(lado, t))

    def dedos(self, lado, t):
        return None

    def pieza(self, nombre, t):
        """Lo que se ha movido esa pieza desde su reposo, en el mundo."""
        return self.mueve(t)

    def coge(self, lado, agarre="", lleva=None):
        """La palma agarrada (como en reposo, o con ese otro agarre) a algo que se mueve como lleva (el arma, si no se dice)."""
        lleva, palma = lleva or self.mueve, self.e.reposo @ self.e.agarres[agarre].palma if agarre else self.e.palma0[lado]
        return lambda t: lleva(t) @ palma

    def posturas(self, lado, *claves, **como):
        """Los Dedos de esa mano, con los agarres de la escena."""
        return Dedos(self.e.manos[lado], *claves, agarres=self.e.agarres, **como)

    def floja(self, lado, cuanto=0.3):
        """El agarre aflojado un poco hacia la mano suelta, para volver a cerrarlo."""
        return mezcla(self.posturas(lado, (0, ""))(0), POSTURAS["suelta"], cuanto)

    def en_la_mano(self, lado, agarre, t):
        """Lo que se ha movido desde su reposo algo que va en esa mano con ese agarre."""
        return self.palma(lado, t) @ (self.e.reposo @ self.e.agarres[agarre].palma).inverted()

    def poner(self, t):
        e = self.e
        e.cuerpo.matrix_world = self.mueve(t) @ e.mundo0[e.cuerpo]
        for nombre, obj in e.piezas.items():
            obj.matrix_world = self.pieza(nombre, t) @ e.mundo0[obj]
        self.poses = {}
        for lado, mano in e.manos.items():
            self.poses[lado] = Pose(mano, self.palma(lado, t), self.codo(lado, t), self.dedos(lado, t))
            self.poses[lado].poner()


class Movimiento:
    """
    Lo que se mueve un arma desde su reposo: se desplaza lugar(t) (metros) y gira giro(t) (grados de Unity: x baja el morro, y lo lleva a
    la derecha, z la ladea hacia la izquierda) alrededor de centro (un punto suyo, en el mundo en reposo), más los golpes que reciba.
    """

    def __init__(self, centro, lugar, giro, golpes=()):
        self.centro, self.lugar, self.giro, self.golpes = centro, lugar, giro, golpes

    def __call__(self, t):
        lugar, giro = np.array(self.lugar(t), float), np.array(self.giro(t), float)
        for golpe in self.golpes:
            a, b = golpe(t)
            lugar, giro = lugar + a, giro + b
        return Matrix.Translation(self.centro + cam(*lugar)) @ soporte((0, 0, 0), giro) @ Matrix.Translation(-self.centro)


class Recorrido:
    """
    Lo mismo, pasando por posturas del arma en la mano: (segundo, posición, giro), como las de los <Arma>Motion del juego, o (segundo,
    matriz). Los golpes la giran alrededor de centro (un punto suyo, en el mundo en reposo).
    """

    def __init__(self, reposo, centro, *claves, golpes=(), sigma=0.012):
        self.vuelta, self.centro, self.golpes, filas, antes = reposo.inverted(), centro, golpes, [], None
        for segundo, *postura in claves:
            lugar, q, _ = (postura[0] if len(postura) == 1 else soporte(*postura)).decompose()
            if antes is not None and q.dot(antes) < 0:
                q.negate()
            antes = q
            filas.append((segundo, (*lugar, *q)))
        self.curva = Suave(Curva(*filas), sigma)

    def __call__(self, t):
        v = self.curva(t)
        m = Quaternion(v[3:]).normalized().to_matrix().to_4x4()
        m.translation = Vector(v[:3])
        m = m @ self.vuelta
        lugar, giro = np.zeros(3), np.zeros(3)
        for golpe in self.golpes:
            a, b = golpe(t)
            lugar, giro = lugar + a, giro + b
        centro = m @ self.centro
        return Matrix.Translation(centro + cam(*lugar)) @ soporte((0, 0, 0), giro) @ Matrix.Translation(-centro) @ m


def montar(arma, reposo, piezas=(), agarres=None):
    """
    El arma de create_arsenal_toon.py con las manos sin fijar (con su esqueleto), delante de la cámara como en el juego. piezas: las que
    se le sueltan en alguna toma (las demás van con ella). agarres: función que recibe coger(nombre, lado, codo, **empunar) y hace
    los otros agarres de sus manos (el cargador, la anilla...), con el arma todavía en su espacio.
    """
    import create_arsenal as arsenal
    import create_arsenal_toon as toon
    import create_death_arm as arm
    import create_hands_toon as hands
    import empunar
    import rig_flat_gun_hands as rigs

    arm.PartBuilder = hands.ToonBuilder
    arm.reset_scene()
    for name in ("Hole", "Paint", "Rust", "Rubber", "Tape", "Blood", "VioletWrap", "Rune"):  # Los de la low poly.
        arsenal.MATERIALS.setdefault(name, (toon.COLORS[name], 0.0, 1.0))
        if name not in arsenal.MATERIAL_NAMES:
            arsenal.MATERIAL_NAMES.append(name)
    arsenal.build_materials()
    fijar = arsenal.bake_rigged

    def sin_fijar(rig, mesh, name, *_, **__):
        rig.name, mesh.name = f"{name}_Rig", name
        return rig

    guardados = {}

    def coger(nombre, lado, codo, **como):
        """codo: de dónde viene el antebrazo, en la cámara de brazos."""
        antes = set(bpy.data.objects)
        como.setdefault("gun", empunar.arbol([o for o in bpy.data.objects if o.type == 'MESH' and o.name.split("_")[0] == arma
                                              and not any(word in o.name for word in toon.LIBRES)]))
        rig = empunar.empunar(f"{arma}_Agarre", elbow=empunar.codo(toon.EN_MANO[arma], codo), left=lado == "L", **como)
        bpy.context.view_layer.update()
        mano = Mano(rig)
        guardados[nombre] = {"palma": [list(fila) for fila in mano.mundo("Hand")],
                             "dedos": {h: list(m.to_quaternion()) for h, m in mano.postura.items() if h not in ("Arm", "Hand")}}
        for obj in set(bpy.data.objects) - antes:
            bpy.data.objects.remove(obj)

    arsenal.bake_rigged = sin_fijar
    try:
        getattr(toon, f"build_{arma.lower()}")()
        bpy.context.view_layer.update()
        if agarres:
            agarres(coger)
    finally:
        arsenal.bake_rigged = fijar
    for name, color in toon.COLORS.items():
        if name in bpy.data.materials:
            bpy.data.materials[name].diffuse_color = (*color, 1)
    bpy.context.view_layer.update()
    cuerpo = bpy.data.objects[arma]
    sueltas = [cuerpo] + [bpy.data.objects[f"{arma}_{nombre}"] for nombre in piezas]
    manos = [obj for obj in bpy.data.objects if obj.type == 'ARMATURE']
    for obj in bpy.data.objects:  # Lo demás va con el arma.
        if obj.parent is None and obj not in sueltas and obj not in manos:
            obj.parent = cuerpo
            obj.matrix_parent_inverse = cuerpo.matrix_world.inverted()
    lugar = soporte(*reposo)
    for obj in sueltas + manos:
        obj.matrix_world = lugar @ obj.matrix_world
    bpy.context.scene["agarres"] = json.dumps(guardados)
    rigs.camera(bpy.context.scene)
    bpy.context.view_layer.update()


# --------------------------------------------------------------------------- al .blend


def curvas_de(obj):
    """Las curvas de la acción del objeto (Blender 4.4+: capas, tiras y canales)."""
    for layer in obj.animation_data.action.layers:
        for strip in layer.strips:
            for bag in strip.channelbags:
                yield from bag.fcurves


def clavar(escena, tomas):
    """
    Deja las tomas en la escena, una detrás de otra, con claves en cada fotograma. En el 0, el arma en reposo (marcador "Reposo"); cada
    una, entre los marcadores "<Toma>" y "<Toma> fin", con sus instantes "<Toma> <instante>", que se pueden mover.
    """
    scene = bpy.context.scene
    scene.render.fps, scene.render.fps_base = FPS, 1
    rigs = [m.rig for m in escena.manos.values()]
    sueltos = [escena.cuerpo, *escena.piezas.values()]
    giran = [(obj, obj) for obj in sueltos + rigs] + [(rig, bone) for rig in rigs for bone in rig.pose.bones if bone.name != "Arm"]
    for _, que in giran:
        que.rotation_mode = 'QUATERNION'
    antes = {}

    def clava(frame):
        for obj, que in giran:
            q = que.rotation_quaternion.copy()
            if que in antes and q.dot(antes[que]) < 0:  # El mismo giro con el signo de antes: la curva no da saltos.
                q.negate()
                que.rotation_quaternion = q
            antes[que] = q
            que.keyframe_insert("rotation_quaternion", frame=frame)
            if que is obj:
                obj.keyframe_insert("location", frame=frame)

    scene.timeline_markers.clear()
    scene.timeline_markers.new(REPOSO, frame=INICIO - 1)
    Toma(escena).poner(0)
    clava(INICIO - 1)
    frame = INICIO
    for toma in tomas:
        ultimo = round(toma.FIN * FPS)
        for i in range(ultimo + 1):
            toma.poner(i / FPS)
            clava(frame + i)
        for nombre, segundo in {"": 0.0, **toma.MOMENTOS, "fin": toma.FIN}.items():
            scene.timeline_markers.new(f"{toma.NOMBRE} {nombre}".strip(), frame=frame + round(segundo * FPS))
        print(f"TOMA {toma.NOMBRE}: fotogramas {frame} a {frame + ultimo}")
        frame += ultimo + 10
    for obj in sueltos + rigs:
        for curva in curvas_de(obj):
            for key in curva.keyframe_points:
                key.interpolation = 'LINEAR'
    scene.frame_start, scene.frame_end = INICIO, frame - 10
    scene.frame_set(INICIO - 1)


def guardar(blend):
    bpy.context.preferences.filepaths.save_version = 0  # Sin copia .blend1.
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(os.environ["TOMAS_FUERA"], os.path.basename(blend)) if "TOMAS_FUERA" in os.environ else blend)


# --------------------------------------------------------------------------- al juego


def numero(v):
    texto = f"{v:.5f}".rstrip("0").rstrip(".")
    return "0" if texto == "-0" else texto


def exportar(escena, toma, giros=None, en_la_mano=False, root=PROJECT):
    """
    Escribe <Arma><toma.JUEGO>.asset con lo que hay en la escena entre los marcadores de esa toma (una clase Toma).
    giros: {"R": objeto, ...}: del que cuelga cada mano en el juego, en reposo (sin él, del soporte del arma).
    en_la_mano: el soporte se queda en reposo y el arma va en la mano derecha o por el aire (el cuchillo al sacarlo); si no, el
    soporte va con el arma.
    """
    scene, reposo = bpy.context.scene, escena.reposo
    nombre = toma.NOMBRE
    todas = {m.name: m.frame for m in scene.timeline_markers}
    if nombre not in todas or f"{nombre} fin" not in todas or REPOSO not in todas:
        raise SystemExit(f"TOMA {nombre}: falta en este .blend (-- crear).")
    marcas = {n[len(nombre):].strip(): f for n, f in todas.items() if n.split(" ")[0] == nombre}
    fps = scene.render.fps / scene.render.fps_base

    def suelto(obj):
        m = obj.matrix_world.to_3x3().normalized().to_4x4()
        m.translation = obj.matrix_world.translation
        return m

    def mirar(frame):
        scene.frame_set(frame)
        bpy.context.view_layer.update()
        return (suelto(escena.cuerpo), {n: suelto(obj) for n, obj in escena.piezas.items()},
                {lado: {h: mano.mundo(h) for h in mano.huesos} for lado, mano in escena.manos.items()})

    a0, p0, m0 = mirar(todas[REPOSO])
    pistas = {}  # (pieza, de cuál cuelga) -> [(giro, desplazamiento)...], en Unity.

    def apunta(pieza, padre, d):
        lugar, giro, _ = (SWAP @ d @ SWAP).decompose()
        fila = pistas.setdefault((pieza, padre), [])
        if fila and giro.dot(fila[-1][0]) < 0:
            giro.negate()
        fila.append((giro, lugar))

    for frame in range(marcas[""], marcas["fin"] + 1):
        a, p, m = mirar(frame)
        mueve = a @ a0.inverted()  # Lo que se ha movido el arma desde su reposo, en la cámara.
        aqui = reposo if en_la_mano else mueve @ reposo
        if en_la_mano:
            w, w0 = m["R"]["Hand"], m0["R"]["Hand"]
            apunta("Body", "HandR", reposo.inverted() @ w0 @ w.inverted() @ mueve @ reposo)
        else:
            apunta("Holder", "", mueve)
        for pieza in p:
            apunta(pieza, "", aqui.inverted() @ p[pieza] @ p0[pieza].inverted() @ reposo)
        for lado, mano in escena.manos.items():
            w, w0 = m[lado], m0[lado]
            palma = f"Hand{lado}"
            apunta(palma, "", aqui.inverted() @ w["Hand"] @ w0["Hand"].inverted() @ reposo)
            espacio = bpy.data.objects[giros[lado]].matrix_world.copy() if giros else reposo
            for hueso in mano.huesos:
                if hueso == "Hand":
                    continue
                padre = "Hand" if hueso == "Arm" or mano.padre[hueso] in [f"Meta{d}" for d in DEDOS] else mano.padre[hueso]
                # Lo que ha girado respecto a su hueso anterior, con este en su reposo: gira en su articulación.
                gira = espacio.inverted() @ w0[padre] @ w[padre].inverted() @ w[hueso] @ w0[hueso].inverted() @ espacio
                if hueso in [f"Meta{d}" for d in DEDOS]:
                    if gira.to_quaternion().angle > 0.002:
                        raise SystemExit(f"TOMA {nombre} fotograma {frame}: {hueso} se mueve; los metacarpos van fijos en la palma.")
                    continue
                quieto = espacio.inverted() @ (w0["Hand"] if hueso == "Arm" else w0[hueso]).translation
                if (gira @ quieto - quieto).length > 0.0005:
                    raise SystemExit(f"TOMA {nombre} fotograma {frame}: {hueso} se separa de su articulación.")
                apunta(f"{palma}_{hueso}", palma if padre == "Hand" else f"{palma}_{padre}", gira)
    scene.frame_set(todas[REPOSO])

    carpeta = os.path.join(root, "Assets", "_Project")
    with open(os.path.join(carpeta, "Scripts", "Gameplay", "Arsenal", "Weapons", "WeaponTake.cs.meta"), encoding="utf-8") as file:
        guid = re.search(r"guid: (\w+)", file.read()).group(1)
    archivo = f"{escena.arma}{toma.JUEGO}"
    lineas = ["%YAML 1.1", "%TAG !u! tag:unity3d.com,2011:", "--- !u!114 &11400000", "MonoBehaviour:", "  m_ObjectHideFlags: 0",
              "  m_CorrespondingSourceObject: {fileID: 0}", "  m_PrefabInstance: {fileID: 0}", "  m_PrefabAsset: {fileID: 0}",
              "  m_GameObject: {fileID: 0}", "  m_Enabled: 1", "  m_EditorHideFlags: 0", f"  m_Script: {{fileID: 11500000, guid: {guid}, type: 3}}",
              f"  m_Name: {archivo}", "  m_EditorClassIdentifier: GranVia.Gameplay::GranVia.Gameplay.WeaponTake", f"  sampleRate: {numero(fps)}", "  moments:"]
    instantes = [(n, (f - marcas[""]) / fps) for n, f in sorted(marcas.items(), key=lambda m: m[1]) if n]
    for n, segundo in instantes:
        lineas += [f"  - name: {n}", f"    time: {numero(segundo)}"]
    lineas.append("  tracks:")

    def lista(cual, valores):
        return [f"    {cual}:"] + [f"    - {v}" for v in valores] if valores else [f"    {cual}: []"]

    for (pieza, padre), filas in pistas.items():
        suelta = not padre or pieza == "Body"
        gira = max(min(q.angle, 2 * math.pi - q.angle) for q, _ in filas) > 0.001
        va = suelta and max(lugar.length for _, lugar in filas) > 1e-4
        if not padre and not gira and not va:
            continue  # Suelta y sin moverse. Las que cuelgan de otra van siempre: el juego las cuelga al leerlas.
        lineas += [f"  - part: {pieza}", f"    parent: {padre}".rstrip()]
        lineas += lista("turns", [f"{{x: {numero(q.x)}, y: {numero(q.y)}, z: {numero(q.z)}, w: {numero(q.w)}}}" for q, _ in filas] if gira or suelta else [])
        lineas += lista("moves", [f"{{x: {numero(lugar.x)}, y: {numero(lugar.y)}, z: {numero(lugar.z)}}}" for _, lugar in filas] if suelta else [])
    destino = os.path.join(os.environ.get("TOMAS_FUERA") or os.path.join(carpeta, "Resources", "Arsenal", escena.arma), f"{archivo}.asset")
    with open(destino, "w", encoding="utf-8", newline="\n") as file:
        file.write("\n".join(lineas) + "\n")
    print(f"TOMA exportada {destino}: {marcas['fin'] - marcas[''] + 1} fotogramas a {fps:g} fps, {len(pistas)} piezas; "
          + ", ".join(f"{n} {segundo:.3f} s" for n, segundo in instantes))


def desde(blend, arma):
    """El arma y sus manos, ya puestas delante de la cámara en ese .blend, que no se toca."""
    bpy.ops.wm.open_mainfile(filepath=blend)
    for obj in [bpy.data.objects[arma]] + [obj for obj in bpy.data.objects if obj.type == 'ARMATURE']:  # Sueltos: las tomas los colocan en el mundo.
        aqui = obj.matrix_world.copy()
        obj.parent = None
        obj.matrix_world = aqui
    bpy.context.view_layer.update()


def main(doc, blend, arma, reposo, tomas, piezas=(), agarres=None, de=None, **como):
    """
    Lo que hacen los tomas_<arma>.py: "-- crear" monta las tomas en su .blend y "-- exportar" las lleva al juego (con él abierto).
    de: el .blend con el arma y sus manos, si están puestas a mano, o la función que las pone delante de la cámara; si no, las de
    create_arsenal_toon.py.
    """
    modo = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if modo == ["crear"]:
        if callable(de):
            de()
        elif de:
            desde(de, arma)
        else:
            montar(arma, reposo, piezas, agarres)
        escena = Escena(arma, reposo, piezas)
        clavar(escena, [toma(escena) for toma in tomas])
        guardar(blend)
    elif modo == ["exportar"]:
        escena = Escena(arma, reposo, piezas)
        for toma in tomas:
            exportar(escena, toma, **como)
    else:
        raise SystemExit(doc)
