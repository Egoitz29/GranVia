"""Animaciones del peatón (tarea B2), hechas por script y sin Mixamo, sobre el esqueleto de peaton.py.

    "C:/Program Files/Blender Foundation/Blender 5.0/blender.exe" -b -P Tools/Blender/Peaton/animaciones.py

(o peaton.py, que hace lo mismo). Escribe en Assets/_Project/Art/Characters/Peaton/:

  Peaton.fbx                 el modelo (ver peaton.py) con el andar normal
  Peaton_Andar_Cansino.fbx   andar lento y cargado de hombros
  Peaton_Andar_Brioso.fbx    andar rápido, pecho fuera y brazos que bombean
  Peaton_Huir.fbx            carrera de huida (el que ha visto morir a alguien), sujetándose el bombín
  Peaton_Death1..3.fbx       encogerse y caer de boca, desplomarse hacia atrás, de rodillas y de lado

y las vistas previas Docs/Estilo/peaton_*.png. Después, en Unity: Tools > Gran Vía > Preparar el peatón.

Cómo está hecho
---------------
- La pose se calcula en Python, sin restricciones de Blender: FK con las matrices de reposo de los huesos e IK
  analítica de dos huesos para piernas (y el brazo que sujeta el bombín). Se clava cada fotograma.
- Andares en el sitio y en ciclo exacto (la fase 0 y la 1 son la misma pose). El pie apoyado se desliza hacia
  atrás a la velocidad de marcha `v` y rueda primero sobre el talón y luego sobre la bola del pie, siempre
  pegado al suelo: es lo que mide CrowdVatBaker para la zancada (no patina). La cadera baja lo justo para que
  la pierna llegue (sin rodillas que saltan). La fase 0 de todos es el talón izquierdo tocando el suelo, así un
  peatón puede pasar de un andar a otro (o a huir) sin cambiar de pie.
- Muertes por claves con curvas de caída (aceleran como con gravedad, rebotan un poco y se quedan quietas). El
  bombín (hueso Hat) sale despedido, vuela con gravedad y se queda en el suelo balanceándose hasta parar.
- Se comprueba con la malla deformada (piel lineal con numpy, igual que el modificador Armature): pies que se
  hunden o flotan, zancada medida como en Unity y cuerpo tumbado apoyado en el suelo.
"""

import math
import os
import sys

import bpy
import numpy as np
from mathutils import Euler, Matrix, Quaternion, Vector

AQUI = os.path.dirname(os.path.abspath(__file__))
if AQUI not in sys.path:
    sys.path.insert(0, AQUI)
import peaton as P  # noqa: E402

FPS = P.FPS
X, Y, Z = Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1))
G = 9.81
LADOS = (('Left', 1), ('Right', -1))

# Geometría del pie en reposo (Blender: delante = -y). Pivotes del rodar: talón y bola, apoyados en el suelo.
TOBILLO_Z = 0.105
# Pivotes del rodar: el canto del talón (en el suelo) y la articulación de los dedos (la puntera queda quieta y
# plana mientras sube el talón). Puntos bajos del zapato para la holgura (y, z respecto al suelo en reposo).
TALON_Y, BOLA_Y, BOLA_Z = 0.072, -0.13, 0.035
SUELA = [(0.075, 0.01), (0.04, 0.0), (-0.10, 0.0), (-0.18, 0.0), (-0.235, 0.004), (-0.24, 0.02)]


# ================================================================================================ Esqueleto
def _rad(g):
    return tuple(math.radians(a) for a in g)


def eul(x=0.0, y=0.0, z=0.0):
    """Giro local en grados (orden XYZ de Blender) como cuaternión."""
    return Euler(_rad((x, y, z)), 'XYZ').to_quaternion()


def rot(eje, grados):
    return Matrix.Rotation(math.radians(grados), 3, eje)


class Esqueleto:
    """Datos de reposo del rig para hacer FK/IK en Python."""

    def __init__(self, rig):
        huesos = rig.data.bones
        self.padre = {b.name: (b.parent.name if b.parent else None) for b in huesos}
        self.reposo = {b.name: b.matrix_local.copy() for b in huesos}
        self.rel = {n: (self.reposo[p].inverted() @ self.reposo[n]) if p else self.reposo[n].copy()
                    for n, p in self.padre.items()}
        self.largo = {b.name: b.length for b in huesos}
        orden, hechos = [], set()
        while len(orden) < len(self.padre):
            for n, p in self.padre.items():
                if n not in hechos and (p is None or p in hechos):
                    orden.append(n)
                    hechos.add(n)
        self.orden = orden


class Pose:
    """Rotaciones locales (cuaterniones) y posiciones locales de cada hueso, con FK en espacio del rig."""

    def __init__(self, e):
        self.e = e
        self.q = {n: Quaternion() for n in e.orden}
        self.loc = {n: Vector() for n in e.orden}

    def copia(self):
        p = Pose(self.e)
        p.q = {n: q.copy() for n, q in self.q.items()}
        p.loc = {n: v.copy() for n, v in self.loc.items()}
        return p

    def base(self, n):
        padre = self.e.padre[n]
        return (self.m(padre) @ self.e.rel[n]) if padre else self.e.rel[n]

    def m(self, n):
        return self.base(n) @ Matrix.Translation(self.loc[n]) @ self.q[n].to_matrix().to_4x4()

    def cabeza(self, n):
        return self.m(n).translation

    def punto(self, n, p):
        """Un punto dado en coordenadas de reposo del rig, llevado con el hueso n."""
        return self.m(n) @ (self.e.reposo[n].inverted() @ Vector(p))

    def orientar(self, n, r3):
        """Pone la rotación del hueso n en espacio del rig (3x3), sin moverlo."""
        b = self.base(n).to_3x3()
        self.q[n] = (b.inverted() @ r3).to_quaternion()
        return self.q[n]

    def colocar(self, n, m4):
        """Pone el hueso n en una matriz del rig (posición y giro)."""
        b = self.base(n).inverted() @ m4
        self.q[n] = b.to_quaternion()
        self.loc[n] = b.to_translation()

    def raiz(self, d):
        """Desplaza la cadera d (x, y, z) en metros del rig."""
        self.loc['Hips'] = self.e.reposo['Hips'].to_3x3().inverted() @ Vector(d)


def _columnas(x, y, z):
    return Matrix((x, y, z)).transposed()


def _orto(v, eje, repuesto):
    w = v - eje * v.dot(eje)
    if w.length < 1e-6:
        w = repuesto - eje * repuesto.dot(eje)
    return w.normalized()


def cadena(p, b1, b2, y1, y2, zref):
    """Dos huesos con bisagra (muslo-pierna, brazo-antebrazo): y1, y2 direcciones de cada hueso; zref, hacia dónde
    se dobla la articulación (rodilla hacia delante; en el brazo, hacia donde va el antebrazo)."""
    z1 = _orto(zref, y1, -Y)
    x = y1.cross(z1).normalized()
    p.orientar(b1, _columnas(x, y1, z1))
    z2 = x.cross(y2).normalized()
    y2 = z2.cross(x).normalized()
    p.orientar(b2, _columnas(x, y2, z2))


def _ik2(h, a, l1, l2, doblez, alcance=0.999):
    """Codo o rodilla de una cadena de dos huesos de h a a, doblada hacia doblez. Devuelve (rodilla, punto final,
    error en metros si no llega)."""
    d = a - h
    dist = d.length
    maximo = (l1 + l2) * alcance
    error = max(0.0, dist - maximo)
    dist = min(max(dist, abs(l1 - l2) + 1e-4), maximo)
    u = d.normalized()
    w = _orto(doblez, u, -Y)
    c = max(-1.0, min(1.0, (l1 * l1 + dist * dist - l2 * l2) / (2 * l1 * dist)))
    s = math.sqrt(1 - c * c)
    k = h + (u * c + w * s) * l1
    fin = k + (h + u * dist - k).normalized() * l2
    return k, fin, error


def pierna_ik(p, L, tobillo, cabeceo, dedos, rodilla=None):
    """Pierna por IK: tobillo en el rig, cabeceo del pie en grados (+ = puntera arriba), dedos (+ = arriba)."""
    e = p.e
    h = p.cabeza(L + 'UpLeg')
    doblez = rodilla if rodilla is not None else p.m('Hips').to_3x3() @ Z
    k, fin, error = _ik2(h, Vector(tobillo), e.largo[L + 'UpLeg'], e.largo[L + 'Leg'], doblez)
    cadena(p, L + 'UpLeg', L + 'Leg', (k - h).normalized(), (fin - k).normalized(), doblez)
    p.orientar(L + 'Foot', rot('X', -cabeceo) @ e.reposo[L + 'Foot'].to_3x3())
    p.q[L + 'ToeBase'] = eul(dedos)
    return error


def ejes_pecho(p):
    m = p.m('Spine2').to_3x3()
    return m @ X, m @ Y, m @ Z   # izquierda, arriba, delante


def brazo(p, L, lado, adelante, abierto, codo, mano=(0, 0, 0), adentro=0.25):
    """Brazo apuntado respecto al pecho: abierto (grados desde la vertical hacia fuera), adelante (grados hacia
    delante), codo (doblez), mano (giro local de la muñeca)."""
    izq, arriba, delante = ejes_pecho(p)
    fuera = izq * lado
    ab, ad, co = math.radians(abierto), math.radians(adelante), math.radians(codo)
    d = (-arriba * math.cos(ab) + fuera * math.sin(ab))
    d = (d * math.cos(ad) + delante * math.sin(ad)).normalized()
    doblez = _orto(delante - fuera * adentro, d, arriba)
    f = (d * math.cos(co) + doblez * math.sin(co)).normalized()
    cadena(p, L + 'Arm', L + 'ForeArm', d, f, doblez)
    p.q[L + 'Hand'] = eul(*mano)


def brazo_ik(p, L, lado, muneca, codo_hacia, dedos_hacia):
    """Brazo por IK hasta la muñeca, con el codo hacia codo_hacia y la mano apuntando a dedos_hacia (palma abajo)."""
    e = p.e
    s = p.cabeza(L + 'Arm')
    k, fin, error = _ik2(s, Vector(muneca), e.largo[L + 'Arm'], e.largo[L + 'ForeArm'], codo_hacia, alcance=0.995)
    y1, y2 = (k - s).normalized(), (fin - k).normalized()
    cadena(p, L + 'Arm', L + 'ForeArm', y1, y2, _orto(y2, y1, -Vector(codo_hacia)))
    yh = Vector(dedos_hacia).normalized()
    palma = -Z if lado > 0 else Z          # la palma es +X en la mano izquierda y -X en la derecha
    xh = _orto(palma, yh, X)
    p.orientar(L + 'Hand', _columnas(xh, yh, xh.cross(yh)))
    return error


def cabeza_estable(p, cabeceo, sigue=0.2, ladeo=0.0, giro=0.0):
    """Cabeza con cabeceo en el mundo (+ = hacia abajo); sigue una fracción del giro del pecho; reparte con el
    cuello."""
    e = p.e
    delante = p.m('Spine2').to_3x3() @ Z
    giro_pecho = math.degrees(math.atan2(delante.x, -delante.y))
    r = rot('Z', giro_pecho * sigue + giro) @ rot('Y', -ladeo) @ rot('X', cabeceo) @ e.reposo['Head'].to_3x3()
    p.q['Neck'] = Quaternion()
    total = p.orientar('Head', r)
    p.q['Neck'] = Quaternion().slerp(total, 0.45)
    p.orientar('Head', r)


# ================================================================================================ Piel
class Piel:
    """La malla deformada por la pose, como el modificador Armature (mezcla lineal de matrices)."""

    def __init__(self, obj, e):
        me = obj.data
        self.huesos = [g.name for g in obj.vertex_groups]
        self.co = np.array([tuple(v.co) + (1.0,) for v in me.vertices])
        w = np.zeros((len(me.vertices), len(self.huesos)))
        for v in me.vertices:
            for g in v.groups:
                w[v.index, g.group] = g.weight
        self.w = w / np.maximum(w.sum(1, keepdims=True), 1e-9)
        self.inv = [np.array(e.reposo[n].inverted()) for n in self.huesos]

    def mascara(self, *huesos):
        cols = [self.huesos.index(h) for h in huesos if h in self.huesos]
        return self.w[:, cols].sum(1) > 0.5

    def deformar(self, p):
        s = np.stack([np.array(p.m(n)) @ inv for n, inv in zip(self.huesos, self.inv)])
        return np.einsum('vb,bvi->vi', self.w, np.einsum('bij,vj->bvi', s, self.co))[:, :3]


# ================================================================================================ Curvas
def suave(u):
    u = min(1.0, max(0.0, u))
    return u * u * (3 - 2 * u)


def hermite(a, b, ma, mb, u):
    u2, u3 = u * u, u * u * u
    return a * (2 * u3 - 3 * u2 + 1) + ma * (u3 - 2 * u2 + u) + b * (-2 * u3 + 3 * u2) + mb * (u3 - u2)


def joroba(u, a, b):
    """Joroba 0..1..0 con derivada nula en los extremos; el pico está en a / (a + b)."""
    if u <= 0 or u >= 1:
        return 0.0
    pico = a / (a + b)
    return (u ** a * (1 - u) ** b) / (pico ** a * (1 - pico) ** b)


def ciclo(fase, desfase=0.0, veces=1):
    return math.cos(2 * math.pi * veces * (fase - desfase))


# ================================================================================================ Andares
# v: velocidad natural (m/s) que hace que el pie apoyado no patine; n: fotogramas del ciclo (30 fps);
# apoyo: fracción del ciclo con cada pie en el suelo (< 0,5 = carrera, con vuelo).
NORMAL = dict(
    nombre='Peaton', v=1.30, n=24, apoyo=0.60, centro=0.0, talon=14, punta=30, t1=0.16, t2=0.52, alzada=0.055,
    pico=(2, 3), patada=0.0, ancho=1.0,
    cad_z=-0.012, bote=0.016, vaiven=0.020, guinada=6, alabeo=3.5, inclina=3, cad_bote=1.0,
    columna=(1.5, 1, 0.5), contragiro=8, flexion=1.5, cabeceo=1, cabeceo_bote=2.5, sigue=0.2,
    hombros=(2, 1.5), brazo=(4, 20, 12, 16, 16), mano=(8, 0, 0),
    sombrero=(2.0, 1.5),
)
CANSINO = dict(NORMAL, nombre='Peaton_Andar_Cansino', v=1.02, n=28, apoyo=0.63, talon=8, punta=22, t1=0.2, t2=0.56,
               alzada=0.04, cad_z=-0.03, bote=0.010, vaiven=0.032, guinada=5, alabeo=4.5, inclina=5,
               columna=(4, 5, 4), contragiro=5, flexion=1.0, cabeceo=10, cabeceo_bote=2.0, sigue=0.35,
               hombros=(7, -2), brazo=(2, 11, 9, 14, 6), mano=(4, 0, 0), sombrero=(1.2, 2.0))
BRIOSO = dict(NORMAL, nombre='Peaton_Andar_Brioso', v=1.58, n=22, apoyo=0.58, talon=18, punta=34, t1=0.15, t2=0.5,
              alzada=0.07, cad_z=-0.016, bote=0.022, vaiven=0.014, guinada=7, alabeo=3, inclina=2,
              columna=(0, -2, -3), contragiro=11, flexion=2, cabeceo=-4, cabeceo_bote=2.0, sigue=0.15,
              hombros=(3, 2.5), brazo=(8, 30, 15, 28, 34), mano=(10, 0, 0), sombrero=(2.8, 1.5))
HUIR = dict(NORMAL, nombre='Peaton_Huir', v=2.6, n=18, apoyo=0.36, centro=-0.03, talon=4, punta=40, t1=0.18,
            t2=0.35, alzada=0.16, pico=(2, 4), patada=0.14, ancho=0.75,
            cad_z=-0.07, bote=0.028, vaiven=0.012, guinada=9, alabeo=4, inclina=14, cad_bote=-1.0,
            columna=(4, 3, 2), contragiro=14, flexion=3, cabeceo=12, cabeceo_bote=3, sigue=0.1,
            hombros=(4, 3), brazo=(10, 48, 28, 70, 25), mano=(15, 0, 0), sombrero=(0, 0), huir=True)
ANDARES = [NORMAL, CANSINO, BRIOSO, HUIR]


def _apoyo_pie(prm, tau):
    """Pie en el suelo, tau 0..1 del apoyo: (desplazamiento del pie plano en y, cabeceo)."""
    carrera = prm['v'] * prm['n'] / FPS * prm['apoyo']
    dy = prm['centro'] + carrera * (tau - 0.5)
    if tau < prm['t1']:
        cab = prm['talon'] * (1 - suave(tau / prm['t1']))
    elif tau < prm['t2']:
        cab = 0.0
    else:
        u = (tau - prm['t2']) / (1 - prm['t2'])
        cab = -prm['punta'] * u * u
    return dy, cab


def _tobillo(x, dy, cab):
    """Tobillo con el pie rodando sobre el talón (cab > 0) o la bola (cab < 0), pivote fijo en el suelo."""
    piv_y, piv_z = (TALON_Y, 0.0) if cab >= 0 else (BOLA_Y, BOLA_Z)
    pivote = Vector((x, piv_y + dy, piv_z))
    return pivote + rot('X', -cab) @ Vector((0, -piv_y, TOBILLO_Z - piv_z))


def _suela_min(a, cab):
    """Altura del punto más bajo del zapato (sin contar los dedos, que se doblan) con el tobillo en a."""
    r = rot('X', -cab)
    return min(a.z + (r @ Vector((0, y, z - TOBILLO_Z))).z for y, z in SUELA[:4])


def pie(prm, s, lado):
    """Estado de un pie en su fase s (0 = toca el talón): (tobillo, cabeceo, dedos, en_suelo)."""
    d = prm['apoyo']
    x = P.CADERA_X * lado * prm['ancho']
    if s < d:
        dy, cab = _apoyo_pie(prm, s / d)
        return _tobillo(x, dy, cab), cab, max(0.0, -cab), True
    sig = (s - d) / (1 - d)
    k = (1 - d) / d                 # derivadas por unidad de apoyo -> por unidad de vuelo
    eps = 1e-4
    a0, a1 = _tobillo(x, *_apoyo_pie(prm, 1)), _tobillo(x, *_apoyo_pie(prm, 0))
    m0 = (a0 - _tobillo(x, *_apoyo_pie(prm, 1 - eps))) / eps * k
    m1 = (_tobillo(x, *_apoyo_pie(prm, eps)) - a1) / eps * k
    a = hermite(a0, a1, m0, m1, sig)
    a += Z * (prm['alzada'] * joroba(sig, *prm['pico'])) + Y * (prm['patada'] * joroba(sig, 2, 5))
    dc0 = -prm['punta'] * 2 / (1 - prm['t2']) * k * 0.5
    cab = hermite(-prm['punta'], prm['talon'], dc0, 0.0, sig)
    dedos = prm['punta'] * (1 - suave(sig / 0.45))
    # Holgura: la suela (y la puntera, con los dedos doblados) nunca roza el suelo en el aire.
    holgura = 0.018 * math.sin(math.pi * sig)
    r = rot('X', -cab)
    punta = a.z + (r @ Vector((0, BOLA_Y, BOLA_Z - TOBILLO_Z))).z + (rot('X', -cab - dedos) @ Vector((0, -0.105, -BOLA_Z))).z
    falta = holgura - min(_suela_min(a, cab), punta)
    if falta > 0:
        a += Z * falta
    return a, cab, dedos, False


def pose_andar(e, prm, fase, baja=0.0):
    """Pose del andar en la fase 0..1 (0 = talón izquierdo al suelo). Devuelve (pose, cuánto más debe bajar la
    cadera para que las dos piernas lleguen, error de IK)."""
    p = Pose(e)
    d = prm['apoyo']
    medio = d / 2                      # mitad del apoyo izquierdo
    bote = ciclo(fase, medio, 2) * prm['cad_bote']
    p.raiz((prm['vaiven'] * ciclo(fase, medio + 0.04), 0.0, prm['cad_z'] + prm['bote'] * bote - baja))
    giro_cad = -prm['guinada'] * ciclo(fase)
    alabeo = prm['alabeo'] * ciclo(fase, medio)
    p.q['Hips'] = eul(prm['inclina'] + 1.0 * bote, giro_cad, alabeo)

    # Piernas.
    necesita, error = 0.0, 0.0
    alcance = 0.99 * (e.largo['LeftUpLeg'] + e.largo['LeftLeg'])
    for L, lado in LADOS:
        s = (fase + (0.0 if lado > 0 else 0.5)) % 1.0
        a, cab, dedos, _ = pie(prm, s, lado)
        h = p.cabeza(L + 'UpLeg')
        horiz = math.hypot(a.x - h.x, a.y - h.y)
        vert = math.sqrt(max(alcance * alcance - horiz * horiz, 0.0))
        necesita = max(necesita, (h.z - a.z) - vert)
        error = max(error, pierna_ik(p, L, a, cab, dedos))

    # Tronco: contragiro del pecho, compensa el alabeo de la cadera y se flexiona un poco con cada pisada.
    contra = (prm['contragiro'] + prm['guinada']) / 3 * ciclo(fase, 0.03)
    flex = prm['flexion'] * ciclo(fase, 0.06, 2)
    for hueso, lean in zip(('Spine', 'Spine1', 'Spine2'), prm['columna']):
        p.q[hueso] = eul(lean + flex / 3, contra, -alabeo * 0.8 / 3)
    cabeza_estable(p, prm['cabeceo'] + prm['cabeceo_bote'] * ciclo(fase, 0.12, 2), prm['sigue'])

    # Brazos: van con la pierna contraria, con un poco de retraso; más recorrido hacia delante que hacia atrás.
    sesgo, vaiv, abierto, codo, codo_extra = prm['brazo']
    for L, lado in LADOS:
        sw = ciclo(fase, (0.5 if lado > 0 else 0.0) + 0.04)
        if prm.get('huir') and lado < 0:
            continue
        ad = sesgo + vaiv * sw * (1.0 if sw > 0 else 0.75)
        p.q[L + 'Shoulder'] = eul(prm['hombros'][0] + 2.5 * sw, 0, lado * (prm['hombros'][1] * (0.5 + 0.5 * ciclo(fase, 0.1, 2))))
        brazo(p, L, lado, ad, abierto + 3 * abs(sw), codo + codo_extra * max(0.0, sw), prm['mano'])
    if prm.get('huir'):
        # La mano derecha sujeta el bombín: palma sobre la copa, dedos hacia dentro.
        p.q['Hat'] = eul(-4, 0, -3)
        p.q['RightShoulder'] = eul(6, 0, -14)
        hat = p.m('Hat')
        palma = hat @ Vector((-0.025, 0.225, 0.0))
        dedos = (hat.to_3x3() @ Vector((1.0, -0.35, -0.15))).normalized()
        muneca = palma - dedos * 0.066
        error = max(error, brazo_ik(p, 'Right', -1, muneca, (p.m('Spine2').to_3x3() @ Vector((-1, 0.2, 0.5))), dedos))
    else:
        cab_s, ala_s = prm['sombrero']
        p.q['Hat'] = eul(cab_s * ciclo(fase, 0.2, 2), 0, ala_s * ciclo(fase, medio + 0.15))
    return p, max(0.0, necesita), error


def _suavizar_ciclo(vals, radio=3):
    """Suavizado periódico que nunca baja de los valores de entrada (para bajar la cadera sin escalones)."""
    n = len(vals)
    pesos = [math.exp(-0.5 * (k / (radio * 0.6)) ** 2) for k in range(-radio, radio + 1)]
    picos = [max(vals[(i + k) % n] for k in range(-1, 2)) for i in range(n)]
    out = [sum(w * picos[(i + k) % n] for w, k in zip(pesos, range(-radio, radio + 1))) / sum(pesos) for i in range(n)]
    return [max(a, b) for a, b in zip(out, vals)]


def andar(e, prm):
    """Las poses de un ciclo de andar (n fotogramas + el n, igual al 0)."""
    n = prm['n']
    baja = [0.0] * n
    for _ in range(6):
        extra = [pose_andar(e, prm, f / n, baja[f])[1] for f in range(n)]
        if max(extra) < 1e-4:
            break
        baja = _suavizar_ciclo([b + x for b, x in zip(baja, extra)])
    poses, errores = [], []
    for f in range(n + 1):
        p, _, err = pose_andar(e, prm, (f % n) / n, baja[f % n])
        poses.append(p)
        errores.append(err)
    print(f"animaciones: {prm['nombre']}: {n} fotogramas, {prm['v']:.2f} m/s, cadera baja {min(baja) * 100:.1f}–"
          f"{max(baja) * 100:.1f} cm, IK sin llegar {max(errores) * 1000:.1f} mm")
    return poses


# ================================================================================================ Muertes
def _pose_clave(e, c, previa=None):
    """Pose completa de una clave de muerte. c: dict con
       cad (dx, dy, dz), rot (euler de la cadera), col [3 euler] o euler, cuello / cabeza (euler; o cabeza_mundo:
       (cabeceo, ladeo, giro)), hombros {L: euler}, brazos {L: (adelante, abierto, codo, mano)}, piernas
       {L: ('ik', tobillo, cabeceo, dedos) o ('fk', muslo, pierna, pie, dedos)}, pivote (punto de giro del cuerpo)."""
    p = Pose(e)
    p.q['Hips'] = eul(*c.get('rot', (0, 0, 0)))
    desp = Vector(c.get('cad', (0, 0, 0)))
    if 'pivote' in c:
        desp += _por_pivote(e, p.q['Hips'], Vector(c['pivote']))
    p.raiz(desp)
    col = c.get('col', (0, 0, 0))
    col = col if isinstance(col[0], (tuple, list)) else [col] * 3
    for hueso, g in zip(('Spine', 'Spine1', 'Spine2'), col):
        p.q[hueso] = eul(*g)
    if 'cabeza_mundo' in c:
        cab, lad, gir = c['cabeza_mundo']
        cabeza_estable(p, cab, 0.0, lad, gir)
    else:
        p.q['Neck'] = eul(*c.get('cuello', (0, 0, 0)))
        p.q['Head'] = eul(*c.get('cabeza', (0, 0, 0)))
    for L, lado in LADOS:
        p.q[L + 'Shoulder'] = eul(*c.get('hombros', {}).get(L, (0, 0, 0)))
        ad, ab, co, *mano = c.get('brazos', {}).get(L, (0, 12, 12))
        brazo(p, L, lado, ad, ab, co, tuple(mano[0]) if mano else (0, 0, 0))
        pierna = c.get('piernas', {}).get(L, ('fk', (0, 0, 0), (0, 0, 0), (0, 0, 0), (0, 0, 0)))
        if pierna[0] == 'ik':
            pierna_ik(p, L, pierna[1], pierna[2], pierna[3])
        else:
            for hueso, g in zip(('UpLeg', 'Leg', 'Foot', 'ToeBase'), pierna[1:]):
                p.q[L + hueso] = eul(*g)
    return p


def _por_pivote(e, q_cadera, pivote):
    """Desplazamiento de la cadera para que el cuerpo gire alrededor de pivote (y no de la cadera)."""
    rr = e.reposo['Hips'].to_3x3()
    rw = rr @ q_cadera.to_matrix() @ rr.inverted()
    h0 = e.reposo['Hips'].translation
    return (pivote + rw @ (h0 - pivote)) - h0


EASE = {
    'suave': suave,
    'caer': lambda u: u ** 2.2,                         # acelera como con gravedad y llega con velocidad
    'frenar': lambda u: 1 - (1 - u) ** 2,
    'lineal': lambda u: u,
}


def muerte(e, claves, piel):
    """Poses de una muerte por claves [(segundos, curva hasta esta clave, dict)], con el cuerpo apoyado en el suelo
    al final (sin hundirse nunca). Devuelve (poses, último fotograma)."""
    poses_clave = [_pose_clave(e, c) for _, _, c in claves]
    fin = round(claves[-1][0] * FPS)
    poses = []
    for f in range(fin + 1):
        t = f / FPS
        k = 0
        while k < len(claves) - 2 and t > claves[k + 1][0]:
            k += 1
        (t0, _, c0), (t1, curva, c1) = claves[k], claves[k + 1]
        u = EASE[curva](min(1.0, max(0.0, (t - t0) / max(t1 - t0, 1e-6))))
        pa, pb = poses_clave[k], poses_clave[k + 1]
        p = Pose(e)
        for n in e.orden:
            p.q[n] = pa.q[n].slerp(pb.q[n], u)
            p.loc[n] = pa.loc[n].lerp(pb.loc[n], u)
        if 'pivote' in c0 and c0.get('pivote') == c1.get('pivote'):
            desp = Vector(c0.get('cad', (0, 0, 0))).lerp(Vector(c1.get('cad', (0, 0, 0))), u)
            p.raiz(desp + _por_pivote(e, p.q['Hips'], Vector(c0['pivote'])))
        for L, _ in LADOS:
            g0, g1 = c0.get('piernas', {}).get(L), c1.get('piernas', {}).get(L)
            if g0 and g1 and g0[0] == 'ik' and g1[0] == 'ik':
                pierna_ik(p, L, Vector(g0[1]).lerp(Vector(g1[1]), u), g0[2] + (g1[2] - g0[2]) * u,
                          g0[3] + (g1[3] - g0[3]) * u)
        poses.append(p)
    _apoyar(poses, piel, claves)
    return poses, fin


def _apoyar(poses, piel, claves):
    """Nada se hunde en el suelo; desde la clave marcada 'tumbado', el cuerpo descansa en él (z mínima = 0)."""
    cuerpo = ~piel.mascara('Hat')
    t_tumbado = next((t for t, _, c in claves if c.get('tumbado')), None)
    sube = []
    for f, p in enumerate(poses):
        zmin = float(piel.deformar(p)[cuerpo][:, 2].min())
        apoyado = t_tumbado is not None and f / FPS >= t_tumbado - 1e-6
        sube.append(-zmin if (zmin < 0 or apoyado) else 0.0)
    # Suaviza la corrección (sin bajar de lo necesario para no hundirse).
    lisa = list(sube)
    for f in range(1, len(sube) - 1):
        lisa[f] = max(sube[f], 0.25 * sube[f - 1] + 0.5 * sube[f] + 0.25 * sube[f + 1]) if sube[f] >= 0 else sube[f]
    for p, dz in zip(poses, lisa):
        h = p.e.reposo['Hips'].to_3x3() @ p.loc['Hips']
        p.raiz(h + Vector((0, 0, dz)))


class VueloSombrero:
    """El bombín sale despedido en t (s) con velocidad v (m/s, mundo) y giro, cae, se queda en el suelo
    balanceándose (de pie o boca abajo) y para."""

    def __init__(self, e, piel, t, v, vueltas=1, boca_abajo=False, eje_balanceo=X, amplitud=22, inclinado=0.0):
        self.e, self.t, self.v = e, t, Vector(v)
        self.vueltas, self.amplitud, self.eje = vueltas, amplitud, Vector(eje_balanceo)
        hat = piel.mascara('Hat')
        inv = np.array(e.reposo['Hat'].inverted())
        co = piel.co[hat] @ inv.T
        self.puntos = [Vector(c[:3]) for c in co]   # en ejes del hueso Hat
        r = e.reposo['Hat'].to_3x3()
        if boca_abajo:
            r = rot('X', 180) @ r
        self.reposo = rot('Z', inclinado) @ r

    def _contacto(self, r):
        return -min((r @ p).z for p in self.puntos)

    def resolver(self, poses):
        """Sustituye la pose del bombín en las poses desde el despegue."""
        f0 = round(self.t * FPS)
        if f0 >= len(poses):
            return
        m0 = poses[f0].m('Hat')
        p0, r0 = m0.translation.copy(), m0.to_3x3()
        r_toca = rot('X' if self.eje.x else 'Y', self.amplitud) @ self.reposo
        zc = self._contacto(r_toca)
        a, b, c = -G / 2, self.v.z, p0.z - zc
        t_vuelo = (-b - math.sqrt(b * b - 4 * a * c)) / (2 * a)
        q0, q1 = r0.to_quaternion(), r_toca.to_quaternion()
        if q0.dot(q1) < 0:
            q1.negate()
        fin = len(poses) - 1
        for f in range(f0, len(poses)):
            tau = (f - f0) / FPS
            if tau <= t_vuelo:
                u = tau / t_vuelo
                r = rot('Z', 360 * self.vueltas * (1 - u)) @ q0.slerp(q1, u).to_matrix()
                pos = p0 + self.v * tau + Vector((0, 0, -G / 2 * tau * tau))
                pos.z = max(pos.z, self._contacto(r))
            else:
                s = tau - t_vuelo
                quedan = (fin - f) / FPS
                amp = self.amplitud * math.exp(-s / 0.32) * math.cos(2 * math.pi * 2.4 * s) * suave(quedan / 0.3)
                r = rot('X' if self.eje.x else 'Y', amp) @ self.reposo
                horiz = Vector((self.v.x, self.v.y, 0)) * 0.09 * (1 - math.exp(-s / 0.09))
                suelo = p0 + self.v * t_vuelo
                pos = Vector((suelo.x, suelo.y, 0)) + horiz
                pos.z = self._contacto(r)
            m = Matrix.Translation(pos) @ r.to_4x4()
            poses[f].colocar('Hat', m)


def _de_pie(**extra):
    base = dict(piernas={L: ('ik', (P.CADERA_X * lado, 0, TOBILLO_Z), 0, 0) for L, lado in LADOS},
                brazos={'Left': (2, 12, 14), 'Right': (2, 12, 14)})
    base.update(extra)
    return base


def muertes(e, piel):
    """Tres muertes cortas y legibles desde arriba. Todas acaban quietas en el suelo; el bombín, aparte."""
    xl, xr = P.CADERA_X, -P.CADERA_X
    pin = lambda dy=0.0, dz=0.0, cab=0.0, dedos=0.0: {  # noqa: E731  pies clavados
        'Left': ('ik', (xl, dy, TOBILLO_Z + dz), cab, dedos), 'Right': ('ik', (xr, dy, TOBILLO_Z + dz), cab, dedos)}

    # 1 · Encogerse y caer de boca: se lleva las manos al pecho, se le doblan las rodillas, cae de rodillas y se
    #     desploma hacia delante con la cara de lado.
    d1 = [
        (0.0, 'suave', _de_pie()),
        (0.14, 'frenar', _de_pie(cad=(0, 0.02, 0.0), rot=(-4, 0, 0), col=(8, 0, 0), cabeza=(-14, 0, 0),
                                 hombros={'Left': (8, 0, 10), 'Right': (8, 0, -10)},
                                 brazos={'Left': (48, 2, 118, (20, 0, 0)), 'Right': (42, 4, 124, (20, 0, 0))})),
        (0.42, 'caer', dict(cad=(0, -0.06, -0.22), rot=(12, 0, 0), col=(14, 0, 0), cabeza=(14, 0, 0),
                            hombros={'Left': (10, 0, 6), 'Right': (10, 0, -6)},
                            brazos={'Left': (46, 4, 112, (20, 0, 0)), 'Right': (40, 6, 118, (20, 0, 0))},
                            piernas=pin(0.0, 0.0, 0, 0))),
        (0.62, 'caer', dict(cad=(0, -0.27, -0.42), rot=(14, 0, 0), col=(16, 0, 0), cabeza=(18, 0, 0),
                            brazos={'Left': (36, 8, 100, (20, 0, 0)), 'Right': (30, 10, 104, (20, 0, 0))},
                            piernas=pin(0.06, -0.02, -62, 60))),
        (0.70, 'frenar', dict(cad=(0, -0.28, -0.40), rot=(18, 0, 0), col=(18, 0, 0), cabeza=(20, 0, 0),
                              brazos={'Left': (34, 10, 96, (20, 0, 0)), 'Right': (28, 12, 100, (20, 0, 0))},
                              piernas=pin(0.06, -0.02, -62, 60))),
        (1.02, 'caer', dict(cad=(0, -0.55, -0.71), rot=(86, 0, 0), col=(4, 0, 0), cabeza=(-6, 62, 0),
                            brazos={'Left': (8, 26, 40), 'Right': (14, 18, 70, (0, 0, 20))},
                            piernas={'Left': ('fk', (-6, 0, 0), (-38, 0, 0), (-30, 0, 0), (20, 0, 0)),
                                     'Right': ('fk', (-2, 0, 4), (-52, 0, 0), (-30, 0, 0), (20, 0, 0))},
                            tumbado=True)),
        (1.12, 'frenar', dict(cad=(0, -0.56, -0.69), rot=(84, 0, 0), col=(6, 0, 0), cabeza=(-6, 64, 0),
                              brazos={'Left': (10, 28, 36), 'Right': (16, 20, 64, (0, 0, 20))},
                              piernas={'Left': ('fk', (-8, 0, 0), (-30, 0, 0), (-20, 0, 0), (10, 0, 0)),
                                       'Right': ('fk', (-4, 0, 4), (-44, 0, 0), (-20, 0, 0), (10, 0, 0))})),
        (1.30, 'suave', dict(cad=(0, -0.56, -0.71), rot=(87, 0, 0), col=(4, 0, 0), cabeza=(-6, 64, 0),
                             brazos={'Left': (8, 26, 38), 'Right': (14, 18, 68, (0, 0, 20))},
                             piernas={'Left': ('fk', (-6, 0, 0), (-28, 0, 0), (-25, 0, 0), (12, 0, 0)),
                                      'Right': ('fk', (-2, 0, 4), (-42, 0, 0), (-25, 0, 0), (12, 0, 0))})),
    ]

    # 2 · Desplomarse hacia atrás: sacudida, brazos arriba y cae tieso como una tabla, girando sobre los talones.
    piv = (0.0, TALON_Y, 0.0)
    rigido = lambda grados, **extra: dict(dict(rot=(grados, 0, 0), pivote=piv, col=(-3, 0, 0), cabeza=(-6, 0, 0),  # noqa: E731
                                               brazos={'Left': (58, 58, 18), 'Right': (64, 52, 22)},
                                               hombros={'Left': (0, 0, 12), 'Right': (0, 0, -12)}), **extra)
    d2 = [
        (0.0, 'suave', _de_pie()),
        (0.12, 'frenar', _de_pie(cad=(0, 0.03, 0.01), rot=(-6, 0, 0), col=(-6, 0, 0), cabeza=(-22, 0, 0),
                                 hombros={'Left': (0, 0, 14), 'Right': (0, 0, -14)},
                                 brazos={'Left': (70, 62, 24, (-20, 0, 0)), 'Right': (76, 56, 30, (-20, 0, 0))})),
        (0.26, 'suave', rigido(-4, cabeza=(-14, 0, 0), brazos={'Left': (62, 60, 20), 'Right': (68, 54, 24)})),
        (0.78, 'caer', rigido(-90, tumbado=True, cabeza=(-4, 0, 0),
                              brazos={'Left': (52, 72, 26), 'Right': (58, 68, 30)})),
        (0.88, 'frenar', rigido(-86, cad=(0, 0, 0.02), cabeza=(10, 8, 0),
                                brazos={'Left': (20, 78, 20), 'Right': (24, 74, 26)},
                                piernas={'Left': ('fk', (6, 0, 0), (-8, 0, 0), (14, 0, 0), (0, 0, 0)),
                                         'Right': ('fk', (2, 0, -4), (0, 0, 0), (10, 0, 0), (0, 0, 0))})),
        (1.10, 'suave', rigido(-90, cabeza=(4, 22, 0), col=(-2, 0, 0),
                               brazos={'Left': (8, 84, 16), 'Right': (12, 80, 22, (0, 0, -15))},
                               piernas={'Left': ('fk', (22, 0, -6), (-34, 0, 0), (18, 0, 0), (0, 0, 0)),
                                        'Right': ('fk', (2, 0, -6), (-2, 0, 0), (12, 0, 0), (0, 0, 0))})),
    ]

    # 3 · De rodillas: se agarra el pecho, cae de rodillas (rebote), se tambalea y se derrumba de lado (a su
    #     izquierda) hecho un ovillo.
    rod = pin(0.07, -0.03, -64, 62)
    d3 = [
        (0.0, 'suave', _de_pie()),
        (0.16, 'frenar', _de_pie(cad=(0, 0.01, -0.03), rot=(4, 0, 0), col=(10, 0, -2), cabeza=(12, 0, 0),
                                 brazos={'Left': (50, 0, 120, (25, 0, 0)), 'Right': (24, 16, 40, (10, 0, 0))})),
        (0.46, 'caer', dict(cad=(0, -0.24, -0.44), rot=(2, 0, 0), col=(6, 0, 0), cabeza=(16, 0, 0),
                            brazos={'Left': (50, 2, 118, (25, 0, 0)), 'Right': (16, 20, 30)}, piernas=rod)),
        (0.54, 'frenar', dict(cad=(0, -0.24, -0.41), rot=(6, 0, 0), col=(10, 0, 0), cabeza=(24, 0, 0),
                              brazos={'Left': (48, 4, 114, (25, 0, 0)), 'Right': (14, 22, 26)}, piernas=rod)),
        (0.86, 'suave', dict(cad=(0, -0.22, -0.43), rot=(0, 0, -6), col=((4, 0, -4), (4, 0, -6), (4, 6, -6)),
                             cabeza=(20, 0, -18),
                             brazos={'Left': (44, 6, 108, (25, 0, 0)), 'Right': (10, 26, 22)}, piernas=rod)),
        (1.22, 'caer', dict(cad=(0.30, -0.28, -0.68), rot=(28, 6, -84), col=((14, 0, 6), (14, 0, 6), (10, 0, 4)),
                            cabeza=(10, 0, 24), brazos={'Left': (56, 20, 100), 'Right': (34, 18, 60)},
                            piernas={'Left': ('fk', (78, 0, 0), (-118, 0, 0), (-20, 0, 0), (0, 0, 0)),
                                     'Right': ('fk', (66, 0, 6), (-104, 0, 0), (-20, 0, 0), (0, 0, 0))},
                            tumbado=True)),
        (1.32, 'frenar', dict(cad=(0.31, -0.28, -0.66), rot=(30, 6, -82), col=((14, 0, 6), (14, 0, 6), (10, 0, 4)),
                              cabeza=(12, 0, 22), brazos={'Left': (60, 22, 96), 'Right': (40, 20, 56)},
                              piernas={'Left': ('fk', (80, 0, 0), (-116, 0, 0), (-20, 0, 0), (0, 0, 0)),
                                       'Right': ('fk', (68, 0, 6), (-100, 0, 0), (-20, 0, 0), (0, 0, 0))})),
        (1.55, 'suave', dict(cad=(0.31, -0.28, -0.68), rot=(28, 6, -84), col=((14, 0, 6), (14, 0, 6), (10, 0, 4)),
                             cabeza=(10, 0, 26), brazos={'Left': (58, 20, 100), 'Right': (36, 18, 60)},
                             piernas={'Left': ('fk', (78, 0, 0), (-118, 0, 0), (-20, 0, 0), (0, 0, 0)),
                                      'Right': ('fk', (66, 0, 6), (-104, 0, 0), (-20, 0, 0), (0, 0, 0))})),
    ]

    salida = []
    for nombre, claves, vuelo in (
            ('Peaton_Death1', d1, dict(t=0.16, v=(0.75, 0.55, 2.4), vueltas=1, eje_balanceo=Y, inclinado=20)),
            ('Peaton_Death2', d2, dict(t=0.14, v=(-0.2, -1.05, 1.9), vueltas=1, boca_abajo=True, amplitud=16)),
            ('Peaton_Death3', d3, dict(t=0.47, v=(-0.45, -0.85, 1.1), vueltas=0, eje_balanceo=X, inclinado=-35))):
        poses, fin = muerte(e, claves, piel)
        VueloSombrero(e, piel, **vuelo).resolver(poses)
        salida.append((nombre, poses))
    return salida


# ================================================================================================ Comprobar
def comprobar_andar(prm, poses, piel):
    """Pies: lo más hundido, lo más alto del pie apoyado y holgura del pie en el aire; zancada medida como en
    CrowdVatBaker (mediana del desplazamiento de los vértices pegados al suelo)."""
    n = prm['n']
    pies = {L: piel.mascara(L + 'Foot', L + 'ToeBase') for L, _ in LADOS}
    hundido, flota, holgura = 0.0, 0.0, 9.0
    umbrales = (0.005,)          # el mismo umbral de contacto que CrowdVatBaker
    desp = {u: [] for u in umbrales}
    frames = [piel.deformar(p) for p in poses[:n]]
    for f in range(n):
        v = frames[f]
        for L, lado in LADOS:
            s = (f / n + (0.0 if lado > 0 else 0.5)) % 1.0
            zmin = float(v[pies[L]][:, 2].min())
            hundido = min(hundido, zmin)
            if s < prm['apoyo']:
                flota = max(flota, zmin)
            elif 0.15 < (s - prm['apoyo']) / (1 - prm['apoyo']) < 0.85:
                holgura = min(holgura, zmin)
        sig = frames[(f + 1) % n]
        for umbral in umbrales:
            bajos = (v[:, 2] < umbral) & (sig[:, 2] < umbral)
            if bajos.sum() >= 3:
                desp[umbral].append(float(np.median(sig[bajos, 1] - v[bajos, 1])))
    teorica = prm['v'] * n / FPS
    medidas = ', '.join(f"{abs(sum(d)) * n / max(len(d), 1):.3f} m con {u * 100:.1f} cm ({len(d)}/{n})" for u, d in desp.items())
    print(f"animaciones: {prm['nombre']}: pie hundido {hundido * 1000:.1f} mm, pie apoyado flota {flota * 1000:.1f} mm, "
          f"holgura en el aire {holgura * 100:.1f} cm; zancada de diseño {teorica:.3f} m, medida como CrowdVatBaker: {medidas}")
    salto = float(np.abs(piel.deformar(poses[0]) - piel.deformar(poses[n])).max())
    assert salto < 1e-4, f"{prm['nombre']}: el ciclo no cierra ({salto} m)"


def comprobar_muerte(nombre, poses, piel):
    cuerpo = ~piel.mascara('Hat')
    hat = piel.mascara('Hat')
    v = piel.deformar(poses[-1])
    zs = [(float(piel.deformar(p)[cuerpo][:, 2].min()), float(piel.deformar(p)[hat][:, 2].min())) for p in poses]
    peor = min(range(len(zs)), key=lambda f: min(zs[f]))
    print(f"animaciones: {nombre}: {len(poses) - 1} fotogramas ({(len(poses) - 1) / FPS:.2f} s), lo más hundido "
          f"{min(zs[peor]) * 1000:.1f} mm (fotograma {peor}, {'cuerpo' if zs[peor][0] < zs[peor][1] else 'bombín'}), al final cuerpo z {v[cuerpo][:, 2].min() * 1000:.1f}..{v[cuerpo][:, 2].max():.2f} m, "
          f"bombín z {v[hat][:, 2].min() * 1000:.1f} mm en ({v[hat][:, 0].mean():.2f}, {v[hat][:, 1].mean():.2f})")


# ================================================================================================ Clavar
def clavar(rig, e, nombre, poses):
    """Una acción con una clave por fotograma y hueso (cuaterniones continuos)."""
    a = bpy.data.actions.new(nombre)
    rig.animation_data_create()
    rig.animation_data.action = a
    previo = {}
    for pb in rig.pose.bones:
        pb.rotation_mode = 'QUATERNION'
    for f, p in enumerate(poses):
        for pb in rig.pose.bones:
            q = p.q[pb.name].copy()
            if pb.name in previo and previo[pb.name].dot(q) < 0:
                q.negate()
            previo[pb.name] = q
            pb.rotation_quaternion = q
            pb.location = p.loc[pb.name]
            pb.keyframe_insert('rotation_quaternion', frame=f)
            pb.keyframe_insert('location', frame=f)
    return a, len(poses) - 1


# ================================================================================================ Vistas previas
def vistas_previas(rig, mallas, andares, muertes_):
    sc = bpy.context.scene

    def copias(nombres, accion, f, sufijo, perfil=False):
        rig.animation_data.action = accion
        sc.frame_set(f)
        grupo = [P._copia(o, o.name + sufijo) for o in mallas if o.name in nombres]
        for o in grupo:
            if perfil:  # de lado, mirando a +x, para verlo de perfil desde -y
                o.rotation_euler.z = math.radians(90)
        return grupo

    def foto(grupos, archivo, direccion, **kw):
        P.foto(grupos, os.path.join(P.DOCS, archivo), direccion, **kw)
        for g in grupos:
            for o in g:
                bpy.data.objects.remove(o)

    (a, n) = andares[0]
    foto([copias({'Cerca'}, a, round(k * n / 6), f'_a{k}', True) for k in range(6)], 'peaton_pose.png', (0, -1.0, 0.1),
         separacion=0.95)
    foto([copias({'Cerca'}, ac, round(k * nn / 4), f'_v{j}{k}', True) for j, (ac, nn) in enumerate(andares) for k in (0, 1)],
         'peaton_andares.png', (0, -1.0, 0.12), separacion=0.95)
    for k, (ac, fin) in enumerate(muertes_, 1):
        tiempos = [0, 0.12, 0.3, 0.5, 0.7, 1.0]
        foto([copias({'Cerca'}, ac, round(t * fin), f'_m{j}') for j, t in enumerate(tiempos)],
             f'peaton_muerte{k}.png', (0.1, -1.0, 0.9), separacion=1.6)
    arriba = [copias({n_}, andares[0][0], k * 5, f'_t{k}') for k, n_ in enumerate(P.NIVELES)]
    arriba += [copias({'Cerca'}, ac, fin, f'_u{k}') for k, (ac, fin) in enumerate(muertes_)]
    foto(arriba, 'peaton_arriba.png', (0.0, -0.45, 1.0), separacion=1.6)
    foto([copias({'Cerca'}, ac, fin, f'_f{k}', True) for k, (ac, fin) in enumerate(muertes_)], 'peaton_muertes_final.png',
         (0.0, -1.0, 0.3), separacion=3.0)


# ================================================================================================ Principal
def main():
    rig, mallas = P.construir()
    e = Esqueleto(rig)
    piel = Piel(next(o for o in mallas if o.name == 'Cerca'), e)
    P.vista_reposo(rig, mallas)

    andares = []
    for prm in ANDARES:
        poses = andar(e, prm)
        comprobar_andar(prm, poses, piel)
        andares.append((prm['nombre'], clavar(rig, e, prm['nombre'], poses)))
    muertes_ = []
    for nombre, poses in muertes(e, piel):
        comprobar_muerte(nombre, poses, piel)
        muertes_.append((nombre, clavar(rig, e, nombre, poses)))

    vistas_previas(rig, mallas, [x for _, x in andares], [x for _, x in muertes_])
    if os.environ.get('GRANVIA_SIN_EXPORTAR'):  # para probar poses sin tocar los FBX
        return

    (a, n) = andares[0][1]
    P.exportar_modelo(rig, mallas, a, n)
    for nombre, (a, n) in andares[1:] + muertes_:
        P.exportar_clip(rig, a, n, nombre)


if __name__ == '__main__':
    main()
