"""Los levantados del báculo (RisenSkill): correr, acechar, levantarse, dar el zarpazo y caer.

Uso:  blender -b --factory-startup --python levantados.py -- C:/GranVia [CARPETA_DE_IMÁGENES]
Sin carpeta escribe Resources/Crowd/Levantados.bytes, que lee CrowdPuppetClips.cs. Con carpeta, solo hojas de imágenes
(CUALES="CorreA Zarpazo": solo esas).

Cada animación es una lista de posturas clave (dónde van la cadera, las manos y los pies, y cuánto se dobla la espalda) y
entre ellas se pasa con una curva suave. Van en el sitio: quien los mueve por la calle es el juego. No hay mezclas aquí:
el juego pasa de una a otra partiendo siempre de la postura que se ve.

Se guarda cuánto gira cada hueso desde la pose T en los ejes del personaje, ya en los de Unity: así no depende de los ejes
propios de cada hueso, que el FBX cambia.
"""
import math, os, struct, sys
AQUI = os.path.dirname(os.path.abspath(__file__))
sys.dont_write_bytecode = True
sys.path[:0] = [os.path.join(AQUI, '..', 'Acciones'), os.path.join(AQUI, '..', 'PeatonVario')]
import bpy
from mathutils import Matrix, Quaternion, Vector as V
import para_el_juego as J
from gestos import SPINE, NECK

p, rig, base = J.p, J.rig, J.base
TAU = 2 * math.pi
LADOS = ('Left', 'Right')
X = {'Left': 1, 'Right': -1}
ESCALA = .8583522                               # CrowdAnimationProfile.modelScale: de aquí al juego.
ORIGEN = V((.013124466, -.03887853, -.08159363))  # modelOrigin, en los ejes de Blender: los pies del peatón. Su z es el suelo.
C = Matrix(((-1, 0, 0), (0, 0, 1), (0, -1, 0)))
CI = C.inverted()
HUESOS = [b.name for b in rig.data.bones]
REST = {b.name: (rig.matrix_world.to_3x3().normalized() @ b.matrix_local.to_3x3()).normalized() for b in rig.data.bones}
PIE = {s: (rig.data.bones['mixamorig:' + s + 'Foot'].tail_local - rig.data.bones['mixamorig:' + s + 'Foot'].head_local).normalized() for s in LADOS}
PUNTA = {s: (rig.data.bones['mixamorig:' + s + 'ToeBase'].tail_local - rig.data.bones['mixamorig:' + s + 'ToeBase'].head_local).normalized() for s in LADOS}
TOBILLO = .0754                                  # Altura del tobillo con la suela plana en el suelo (medida en la malla).
DE_PIE = p.hips.z                               # La cadera del que está parado.


# ---------------------------------------------------------------- curvas
def curva(claves, t, ciclo=False):
    """claves: [(t, valor o tupla)]. Hermite con pendientes sin pasarse (monótona), que en un ciclo casa el final con el principio."""
    claves = [(k, v if isinstance(v, (tuple, list, V)) else (v,)) for k, v in claves]
    n = len(claves)
    if ciclo:
        t %= 1
        claves = [(k - 1, v) for k, v in claves] + claves + [(k + 1, v) for k, v in claves]
    if t <= claves[0][0]: return tuple(claves[0][1])
    if t >= claves[-1][0]: return tuple(claves[-1][1])
    i = next(i for i in range(len(claves) - 1) if claves[i][0] <= t < claves[i + 1][0])

    def pendiente(j, c):
        if j <= 0 or j >= len(claves) - 1: return 0.0
        (a, x), (b, y), (d, z) = claves[j - 1], claves[j], claves[j + 1]
        m, q = (y[c] - x[c]) / (b - a), (z[c] - y[c]) / (d - b)
        return 0.0 if m * q <= 0 else 2 * m * q / (m + q)
    (a, x), (b, y) = claves[i], claves[i + 1]
    h = b - a; u = (t - a) / h
    return tuple((2 * u ** 3 - 3 * u * u + 1) * x[c] + (u ** 3 - 2 * u * u + u) * h * pendiente(i, c)
                 + (3 * u * u - 2 * u ** 3) * y[c] + (u ** 3 - u * u) * h * pendiente(i + 1, c) for c in range(len(x)))


def S(t, n=1, f=0.0): return math.sin(TAU * (n * t + f))


# ---------------------------------------------------------------- la postura
def giro(pitch=0, yaw=0, roll=0):
    """pitch > 0, hacia delante; yaw > 0, hacia su izquierda; roll > 0, se inclina a su derecha... como Puppet.spread."""
    r = math.radians
    return Quaternion((0, 0, 1), r(yaw)) @ Quaternion((1, 0, 0), r(pitch)) @ Quaternion((0, 1, 0), r(roll))


def delta(nombre):
    """Cuánto ha girado un hueso desde la pose T, en los ejes del mundo."""
    return (rig.matrix_world.to_3x3().normalized() @ p.bone(nombre).matrix.to_3x3()).normalized() @ REST['mixamorig:' + nombre].inverted()


def garra(s, cierre, abre=10):
    """Dedos en garra: cierre 0 = rectos, 1 = puño."""
    d = delta(s + 'Hand')
    largo, palma = d @ V((X[s], 0, 0)), d @ V((0, 0, -1))
    eje = largo.cross(palma)
    for dedo, sitio in (('Index', 1), ('Middle', .3), ('Ring', -.4), ('Pinky', -1.1)):
        for i, k in ((1, .45), (2, 1.0), (3, .8)):
            n = f'{s}Hand{dedo}{i}'
            if 'mixamorig:' + n in rig.pose.bones:
                recto = p.direction(s + 'Hand') if i == 1 else p.direction(f'{s}Hand{dedo}{i - 1}')
                p.aim(n, recto)
                if i == 1:
                    p.turn(n, Quaternion(palma, -X[s] * math.radians(abre * sitio)))
                p.turn(n, Quaternion(eje, math.radians(78 * cierre * k)))


def puntera(suela):
    """Con el talón arriba los dedos siguen planos; con el empeine en el suelo, estirados."""
    if suela <= 0: return suela
    return max(min(suela - 35, 60), 0) if suela < 90 else 55 + (suela - 90) * 1.7


def posa(cad, tronco=(0, 0, 0), pelvis=(0, 0, 0), cuello=(0, 0, 0), manos=None, codos=None, dedos=None, cierre=(.45, .45),
         pies=None, rodillas=None, suelas=(0, 0), hombros=(0, 0)):
    """Todo en metros del modelo. cad: la cadera (x, delante, alto) desde los pies. manos y pies, igual; delante es positivo.
    suelas: grados que levanta el talón (+) o la punta (-)."""
    mundo = lambda q: V((ORIGEN.x + q[0], ORIGEN.y - q[1], ORIGEN.z + q[2]))
    p.reset()
    p.move_hips(mundo(cad))
    p.turn('Hips', giro(*pelvis))
    p.spread(SPINE, *tronco)
    p.spread(NECK, *cuello)
    for i, s in enumerate(LADOS):
        if hombros[i]:
            p.turn(s + 'Shoulder', Quaternion((0, 1, 0), -X[s] * math.radians(hombros[i])))
        if manos:
            c = codos[i] if codos else (X[s] * .5, -.4, -1)
            p.reach(s, mundo(manos[i]), V((c[0], -c[1], c[2])))
        if dedos:
            d = dedos[i]; p.aim(s + 'Hand', V((d[0], -d[1], d[2])).normalized())
        garra(s, cierre[i])
        if pies:
            r = rodillas[i] if rodillas else (X[s] * .12, 1, .1)
            q = Quaternion((1, 0, 0), math.radians(suelas[i]))
            J.pierna(s, mundo(pies[i]), (X[s] * r[0], -r[1], r[2]), q @ PIE[s])
            # Con el talón arriba, los dedos del pie siguen planos.
            p.aim(s + 'ToeBase', Quaternion((1, 0, 0), math.radians(puntera(suelas[i]))) @ PUNTA[s])


# ---------------------------------------------------------------- correr
APOYO, DELANTE, DETRAS = .24, .40, -.60          # Parte del ciclo con el pie en el suelo, y de dónde a dónde va.
ZANCADA = (DELANTE - DETRAS) / APOYO * ESCALA    # Metros por ciclo: el pie apoyado va justo a la velocidad del suelo.


def pie_corre(q, talon=.46, abre=1.0):
    """(delante, alto del tobillo, grados del talón) a lo largo del ciclo. 0 = pisa."""
    q %= 1
    T = TOBILLO
    if q < APOYO:
        k = q / APOYO
        y = DELANTE + (DETRAS - DELANTE) * k
        suela = curva([(0, 6), (.25, 0), (.5, 8), (1, 58)], k)[0]
        return y, T + math.sin(math.radians(max(suela, 0))) * .145, suela
    k = (q - APOYO) / (1 - APOYO)
    v = (DETRAS - DELANTE) / APOYO * (1 - APOYO)      # La velocidad del apoyo: sale y llega con ella.
    y = curva([(0, DETRAS), (.10, DETRAS + v * .045), (.30, -.42), (.55, .10), (.80, .50 * abre), (.93, .47), (1, DELANTE)], k)[0]
    z = T + curva([(0, .123), (.18, .33), (.36, talon), (.58, .36), (.80, .17), (1, .015)], k)[0]
    return y, z, curva([(0, 58), (.2, 88), (.42, 80), (.7, 12), (.9, -8), (1, 6)], k)[0]


def corre(t, inclina, brazos, cojera=0.0, cabeza=(0, 0, 0), cruza=.075):
    bote = .038 * math.cos(2 * TAU * (t - APOYO / 2 - .25))
    bajo = cojera * .035 * math.cos(TAU * (t - APOYO / 2))          # Se hunde más sobre la izquierda.
    vira = math.cos(TAU * (t - .02))                                # +1 al pisar con la izquierda.
    balanceo = math.cos(TAU * (t - APOYO / 2))
    pies, suelas = [], []
    for s, f in (('Left', 0.0), ('Right', .5)):
        y, z, suela = pie_corre(t + f, .46 if s == 'Left' or not cojera else .46 - .14 * cojera)
        pies.append((X[s] * cruza, y, z)); suelas.append(suela)
    cad = (.022 * balanceo, .02, DE_PIE - ORIGEN.z - .115 + bote - bajo)
    return dict(cad=cad, pelvis=(12, -9 * vira, 4 * balanceo), pies=pies, suelas=suelas, rodillas=[(.10, 1, .15)] * 2,
                tronco=(inclina + 3 * math.cos(2 * TAU * (t - .1)), 17 * vira, -6 * balanceo - 5 * cojera),
                cuello=(-inclina * .78 + cabeza[0] - 4 * math.cos(2 * TAU * (t - .18)), -8 * vira + cabeza[1], 3 * balanceo + cabeza[2]), **brazos(t, cad))


def alcanza(t, cad):
    """Las dos manos por delante, arañando el aire por turnos."""
    m, c, d, k = [], [], [], []
    for s, f in (('Left', .5), ('Right', 0.0)):
        a = S(t, 1, f + .20); b = S(t, 1, f + .05)
        m.append((X[s] * (.20 - .04 * a), .72 + .13 * a, 1.20 + .11 * b))
        c.append((X[s] * .9, -.1, -.75)); d.append((-X[s] * .12, 1, .30 - .75 * a)); k.append(.40 + .20 * a)
    return dict(manos=m, codos=c, dedos=d, cierre=k, hombros=(9, 9))


def braceo(t, cad):
    """Los brazos sueltos, a zarpazos: cada uno, al revés que su pierna y con la mano que llega tarde."""
    m, c, d, k = [], [], [], []
    for s, f in (('Left', .5), ('Right', 0.0)):
        a = math.cos(TAU * (t + f - .04)); b = math.cos(TAU * (t + f - .14))
        m.append((X[s] * (.27 - .10 * max(a, 0) + .06 * max(-a, 0)), .28 + .38 * a, .96 + .20 * max(a, 0) + .10 * max(-a, 0)))
        c.append((X[s] * .75, -1, -.35)); d.append((-X[s] * .25, .75 + .45 * b, -.15 + .75 * b)); k.append(.50 - .15 * b)
    return dict(manos=m, codos=c, dedos=d, cierre=k, hombros=(5, 5))


def tullido(t, cad):
    """Una mano por delante y el otro brazo muerto, que se queda atrás y se sacude."""
    a, b = S(t, 1, .20), S(t, 1, .05)
    r = S(t, 1, .62); r2 = S(t, 2, .30)
    return dict(manos=[(.21 - .03 * a, .72 + .10 * a, 1.27 + .08 * b), (-.33 - .04 * r, -.16 + .13 * r, .80 + .04 * r2)],
                codos=[(.9, -.1, -.75), (-.6, -1, .1)], dedos=[(-.1, 1, .25 - .6 * a), (-.10, -.25 + .35 * r2, -1)],
                cierre=(.36 + .18 * a, .30), hombros=(11, -4))


def corre_a(t): return corre(t, 33, alcanza)
def corre_b(t): return corre(t, 43, braceo, cabeza=(-2, 0, 0), cruza=.06)
def corre_c(t): return corre(t, 30, tullido, cojera=1.0, cabeza=(0, -5, 9))


# ---------------------------------------------------------------- acechar: encogido, respirando y buscando
AGACHE = DE_PIE - ORIGEN.z - .19
MANOS_ACECHO = ((.28, .44, .84), (-.25, .36, .74))
PIES_ACECHO = ((.15, .17, TOBILLO), (-.15, -.17, TOBILLO + .035))


def acecho(t):
    r, b = S(t, 2), S(t, 1)
    mira = curva([(0, 0), (.14, 24), (.34, 26), (.48, -20), (.72, -26), (.88, -4)], t, True)[0]
    tic = curva([(0, 0), (.40, 0), (.44, 9), (.49, -2), (.55, 0), (.80, 0), (.83, -7), (.88, 0)], t, True)[0]
    m = MANOS_ACECHO
    return dict(cad=(.014 * b, 0, AGACHE + .010 * r), pelvis=(10, 4, 2 * b), tronco=(38 + 3 * r, .22 * mira, 2 * b), cuello=(-31 - 2 * r, .78 * mira, 8 + tic),
                manos=[(m[0][0], m[0][1] + .015 * r, m[0][2] + .018 * r), (m[1][0], m[1][1] - .012 * b, m[1][2] + .018 * r + .004 * tic)],
                codos=[(.9, -.6, -.5), (-.9, -.6, -.5)], dedos=[(-.2, 1, -.35 + .1 * r), (.15, 1, -.7)], cierre=(.45 + .06 * r, .52 - .08 * b),
                pies=PIES_ACECHO, suelas=(0, 14), rodillas=[(.35, 1, .1), (.35, 1, .1)], hombros=(8, 8))


# ---------------------------------------------------------------- por claves
CAMPOS = ('cad', 'pelvis', 'tronco', 'cuello', 'manos', 'codos', 'dedos', 'cierre', 'pies', 'suelas', 'rodillas', 'hombros')


def por_claves(claves):
    """claves: [(t, postura)]; lo que falte en una se hereda de la anterior."""
    lleno, antes = [], {}
    for t, q in claves:
        antes = {**antes, **q}; lleno.append((t, antes))

    def pose(t):
        r = {}
        for c in CAMPOS:
            v = lleno[0][1][c]
            if isinstance(v[0], (tuple, list)):
                r[c] = [curva([(k, q[c][i]) for k, q in lleno], t) for i in range(len(v))]
            else:
                r[c] = curva([(k, q[c]) for k, q in lleno], t)
        return r
    return pose


FIN = acecho(0)
T = TOBILLO

# Boca arriba: la magia tira de él por el pecho. Se arquea, sube colgando de los hombros, y cae sobre los pies ya encogido.
arriba = por_claves([
    (0, dict(cad=(0, -.45, .185), pelvis=(-88, 0, 0), tronco=(0, 0, 0), cuello=(4, 0, 10), manos=[(.52, -.62, .10), (-.55, -.75, .10)], codos=[(1, -.5, .2), (-1, -.5, .2)],
             dedos=[(1, .5, -.1), (-1, .3, -.1)], cierre=(.35, .35), pies=[(.16, .42, .10), (-.17, .40, .10)], suelas=(-62, -62), rodillas=[(.5, .2, 1), (.5, .2, 1)], hombros=(0, 0))),
    (.16, dict(cad=(0, -.44, .29), pelvis=(-80, 0, 0), tronco=(-22, 0, 0), cuello=(-14, 0, 4), manos=[(.50, -.70, .10), (-.52, -.78, .10)], pies=[(.17, .30, .10), (-.17, .24, .10)], suelas=(-30, -20))),
    (.36, dict(cad=(0, -.36, .45), pelvis=(-56, 0, 3), tronco=(-26, 5, 0), cuello=(-32, 0, 8), manos=[(.44, -.78, .30), (-.46, -.80, .24)], codos=[(1, -.8, -.2), (-1, -.8, -.2)],
               dedos=[(.4, -.6, -1), (-.4, -.6, -1)], pies=[(.16, .10, T), (-.17, .02, T)], suelas=(0, 12), rodillas=[(.35, 1, .5), (.35, 1, .5)], hombros=(6, 6))),
    (.58, dict(cad=(0, -.12, .74), pelvis=(-16, 0, 2), tronco=(-10, 8, 0), cuello=(-24, 0, 12), manos=[(.40, -.32, .72), (-.42, -.38, .68)], dedos=[(.1, -.35, -1), (-.1, -.35, -1)],
               pies=[(.155, .16, T), (-.16, -.10, T + .02)], suelas=(0, 16), rodillas=[(.35, 1, .1), (.35, 1, .1)])),
    (.78, dict(cad=(0, .02, AGACHE - .075), pelvis=(16, 4, 0), tronco=(42, -4, 0), cuello=(-4, 0, 14), manos=[(.32, .30, .66), (-.30, .22, .60)], codos=[(.9, -.6, -.5), (-.9, -.6, -.5)],
               dedos=[(0, .4, -1), (0, .4, -1)], pies=[PIES_ACECHO[0], PIES_ACECHO[1]], suelas=(0, 14), cierre=(.25, .25), hombros=(4, 4))),
    (1, FIN)])

# Boca abajo: planta las manos, sube la cadera con la cabeza colgando y se desdobla de golpe.
abajo = por_claves([
    (0, dict(cad=(0, -.30, .20), pelvis=(88, 0, 0), tronco=(-3, 0, 0), cuello=(-6, 24, 0), manos=[(.44, .52, .09), (-.42, .66, .09)], codos=[(1, -.4, .4), (-1, -.4, .4)],
             dedos=[(-.1, 1, -.05), (.1, 1, -.05)], cierre=(.3, .3), pies=[(.14, -1.17, .095), (-.16, -1.15, .095)], suelas=(142, 142), rodillas=[(1, 0, .25), (1, 0, .25)], hombros=(0, 0))),
    (.20, dict(cad=(0, -.33, .27), pelvis=(80, 0, 3), tronco=(-14, 0, 0), cuello=(16, 8, 0), manos=[(.33, .24, .09), (-.33, .28, .09)], codos=[(1, -.8, 1), (-1, -.8, 1)], cierre=(.12, .12), pies=[(.15, -1.13, .10), (-.17, -1.05, .10)], hombros=(10, 10))),
    (.42, dict(cad=(0, -.38, .52), pelvis=(82, 0, -4), tronco=(16, 0, 0), cuello=(30, 0, -6), manos=[(.31, .22, .09), (-.31, .26, .09)], codos=[(1, -.5, .5), (-1, -.5, .5)], pies=[(.15, -.52, .19), (-.16, -.78, .19)], suelas=(76, 84), rodillas=[(.45, 1, -.2), (.45, 1, -.4)])),
    (.62, dict(cad=(0, -.19, .75), pelvis=(56, 0, -3), tronco=(40, 0, 0), cuello=(30, 0, -8), manos=[(.27, .22, .22), (-.28, .26, .17)], codos=[(1, -.6, 0), (-1, -.6, 0)], dedos=[(0, .3, -1), (0, .3, -1)], cierre=(.3, .3),
               pies=[(.15, .08, T), (-.155, -.24, T + .05)], suelas=(0, 24), rodillas=[(.35, 1, .1), (.35, 1, .1)])),
    (.86, dict(cad=(0, -.03, AGACHE + .02), pelvis=(16, 4, 0), tronco=(26, 6, 0), cuello=(-26, 0, 12), manos=[(.34, .22, .72), (-.33, .16, .66)], codos=[(.9, -.6, -.5), (-.9, -.6, -.5)], dedos=[(0, .5, -1), (0, .5, -1)],
               pies=[PIES_ACECHO[0], PIES_ACECHO[1]], suelas=(0, 14), hombros=(8, 8))),
    (1, FIN)])

# El zarpazo, con la derecha: arma atrás, cruza y arrastra. En el juego solo cuenta de la espalda para arriba: las piernas siguen corriendo.
CORRIENDO = dict(cad=(0, .02, DE_PIE - ORIGEN.z - .115), pelvis=(12, 0, 0), pies=[(.08, .22, T), (-.08, -.26, T + .05)], suelas=(0, 30), rodillas=[(.1, 1, .15)] * 2)
_a = alcanza(.05, None)
zarpazo = por_claves([
    (0, dict(CORRIENDO, tronco=(24, 0, 0), cuello=(-19, 0, 0), manos=_a['manos'], codos=_a['codos'], dedos=_a['dedos'], cierre=tuple(_a['cierre']), hombros=(9, 9))),
    (.22, dict(tronco=(8, -36, -7), cuello=(-10, 26, 4), manos=[(.24, .60, 1.26), (-.46, -.22, 1.70)], codos=[(.9, -.1, -.75), (-1, -.5, .1)], dedos=[(-.1, 1, .2), (-.35, -.35, 1)], cierre=(.45, .25), hombros=(4, 24))),
    (.38, dict(tronco=(30, 12, 2), cuello=(-22, -4, 0), manos=[(.33, .26, 1.10), (-.02, .74, 1.36)], codos=[(.9, -.7, -.5), (-1, -.1, .15)], dedos=[(.1, 1, .1), (.55, 1, -.25)], cierre=(.4, .55), hombros=(6, 14))),
    (.54, dict(tronco=(38, 36, 6), cuello=(-28, -24, -2), manos=[(.38, -.06, 1.02), (.40, .42, .92)], codos=[(.7, -1, -.4), (-.6, .4, -.5)], dedos=[(.1, .6, -.6), (.9, .25, -.65)], cierre=(.4, .7), hombros=(4, 4))),
    (.72, dict(tronco=(34, 24, 3), cuello=(-26, -16, 0), manos=[(.34, .14, 1.06), (.16, .50, .95)], codos=[(.9, -.6, -.5), (-.9, 0, -.7)], dedos=[(0, 1, -.1), (.4, .9, -.4)])),
    (1, dict(tronco=(24, 0, 0), cuello=(-19, 0, 0), manos=_a['manos'], codos=_a['codos'], dedos=_a['dedos'], cierre=tuple(_a['cierre']), hombros=(9, 9)))])

# Se acaba: la magia lo suelta en plena carrera. Le fallan las piernas, cae de rodillas y el cuerpo sigue hasta dar de bruces.
cae = por_claves([
    (0, dict(CORRIENDO, tronco=(24, 0, 0), cuello=(-19, 0, 0), manos=[(.24, .60, 1.24), (-.24, .56, 1.18)], codos=_a['codos'], dedos=[(-.1, 1, 0), (.1, 1, 0)], cierre=(.4, .4), hombros=(9, 9))),
    (.13, dict(cad=(0, .06, .70), pelvis=(4, 5, 3), tronco=(-10, 8, 4), cuello=(-34, 0, 10), manos=[(.42, .22, 1.16), (-.44, .10, 1.10)], codos=[(1, -.8, -.4), (-1, -.8, -.4)], dedos=[(.3, .4, -.7), (-.3, .2, -.9)], cierre=(.15, .15),
               pies=[(.10, -.04, T + .05), (-.11, -.36, T + .13)], suelas=(38, 66), rodillas=[(.25, 1, -.1), (.25, 1, -.1)], hombros=(2, 2))),
    (.27, dict(cad=(0, .10, .49), pelvis=(20, 8, 4), tronco=(16, 10, 6), cuello=(6, 6, 14), manos=[(.38, .12, .62), (-.42, .02, .56)], codos=[(.8, -1, -.2), (-.8, -1, -.2)], dedos=[(.1, .1, -1), (-.1, 0, -1)],
               pies=[(.13, -.34, .13), (-.14, -.42, .12)], suelas=(104, 118), rodillas=[(.25, 1, -.6), (.25, 1, -.6)], hombros=(-6, -6))),
    (.42, dict(cad=(.01, .20, .39), pelvis=(46, 10, 4), tronco=(16, 8, 4), cuello=(22, 10, 8), manos=[(.44, .52, .26), (-.46, .34, .24)], dedos=[(.3, .8, -.6), (-.4, .6, -.6)], pies=[(.13, -.46, .095), (-.15, -.50, .095)], suelas=(142, 144), rodillas=[(.25, .7, -1), (.25, .7, -1)])),
    (.57, dict(cad=(.02, .28, .215), pelvis=(85, 9, 2), tronco=(3, 5, 0), cuello=(-4, 30, 0), manos=[(.50, .86, .10), (-.52, .52, .10)], codos=[(1, -.4, .4), (-1, -.4, .4)], dedos=[(.2, 1, -.05), (-.5, 1, -.05)], pies=[(.15, -.58, .095), (-.18, -.56, .095)], suelas=(142, 144), rodillas=[(1, 0, .2), (1, 0, .2)], hombros=(0, 0))),
    (.68, dict(cad=(.02, .29, .235), tronco=(-3, 5, 0), cuello=(4, 32, 0))),
    (.84, dict(cad=(.02, .29, .20), pelvis=(88, 9, 0), tronco=(0, 5, 0), cuello=(-2, 36, 0), pies=[(.15, -.595, .095), (-.18, -.575, .095)])), (1, {})])

# nombre, función, fotogramas, segundos (0 = va con los metros que anda), en bucle, instante del golpe
CLIPS = [
    ('CorreA', corre_a, 28, 0, True, 0), ('CorreB', corre_b, 28, 0, True, 0), ('CorreC', corre_c, 28, 0, True, 0),
    ('Acecho', acecho, 48, 2.6, True, 0),
    ('Arriba', arriba, 36, 1.15, False, 0), ('Abajo', abajo, 40, 1.30, False, 0),
    ('Zarpazo', zarpazo, 26, .56, False, .40),
    ('Cae', cae, 32, 1.05, False, 0),
]


# ---------------------------------------------------------------- escribir
def lee():
    """La cadera desde los pies y el giro de cada hueso, en los ejes de Unity."""
    h = C @ (p.head('Hips') - ORIGEN)
    M = rig.matrix_world.to_3x3().normalized()
    return h, [(C @ ((M @ rig.pose.bones[n].matrix.to_3x3()).normalized() @ REST[n].inverted()) @ CI).to_quaternion() for n in HUESOS]


def escribe():
    texto = lambda s: struct.pack('<B', len(s.encode())) + s.encode()
    out = bytearray(b'LEV1' + struct.pack('<f', ZANCADA) + struct.pack('<B', len(HUESOS)))
    for n in HUESOS:
        out += texto(n)
    out += struct.pack('<B', len(CLIPS))
    for nombre, f, n, dura, bucle, golpe in CLIPS:
        out += texto(nombre) + struct.pack('<ffBH', dura, golpe, bucle, n)
        for i in range(n):
            posa(**f(i / n if bucle else i / (n - 1)))
            h, giros = lee()
            out += struct.pack('<3f', *h)
            for q in giros:
                out += struct.pack('<4h', *(round(max(-1, min(1, k)) * 32767) for k in (q.x, q.y, q.z, q.w)))
        print('hecha', nombre, n)
    ruta = base.PROJECT + 'Assets/_Project/Resources/Crowd/Levantados.bytes'
    open(ruta, 'wb').write(out)
    print('LISTO', ruta, len(out), 'zancada', ZANCADA)


# ---------------------------------------------------------------- imágenes
def hoja(clip, columnas=10):
    import peaton_vario as vario
    nombre, f, n, _, bucle, _ = clip
    global MALLAS
    if 'MALLAS' not in globals():
        MALLAS = {}
        img = bpy.data.images.load(J.G.OUT + 'PeatonVario_Color.png')
        m = bpy.data.materials.new('pinta'); m.use_nodes = True
        s = next(q for q in m.node_tree.nodes if q.type == 'BSDF_PRINCIPLED'); s.inputs['Roughness'].default_value = .9
        x = m.node_tree.nodes.new('ShaderNodeTexImage'); x.image, x.interpolation = img, 'Closest'
        m.node_tree.links.new(x.outputs['Color'], s.inputs['Base Color'])
        for pieza in ['Cuerpo_Base'] + vario.MUESTRA[2].split():
            b = base.Builder(); vario.PIEZAS[pieza](b, 2)
            if b.faces:
                MALLAS[pieza] = b.mesh('Cerca_' + pieza, rig); MALLAS[pieza].data.materials.clear(); MALLAS[pieza].data.materials.append(m); MALLAS[pieza].hide_render = True
        sc = J.scene
        w = bpy.data.worlds.new('W'); w.use_nodes = True; w.node_tree.nodes['Background'].inputs[0].default_value = (.62, .72, .86, 1); sc.world = w
        sol = bpy.data.objects.new('S', bpy.data.lights.new('S', 'SUN')); sol.data.energy = 3; sol.rotation_euler = (.75, 0, -.45); sc.collection.objects.link(sol)
    rig.animation_data.action = None
    sc, puestos, bajos = J.scene, [], []
    for fila, vista in enumerate((90, 35)):        # De lado (corre hacia la derecha) y de tres cuartos.
        for col in range(columnas):
            t = col / columnas if bucle else col / (columnas - 1)
            posa(**f(t)); p.update(); dg = bpy.context.evaluated_depsgraph_get()
            T_ = Matrix.Translation((col * 1.55, 0, -fila * 2.3)) @ Matrix.Rotation(math.radians(vista), 4, 'Z') @ Matrix.Translation(-ORIGEN)
            bajo = 9
            for pieza, o in MALLAS.items():
                me = bpy.data.meshes.new_from_object(o.evaluated_get(dg)); q = bpy.data.objects.new('c', me); q.matrix_world = T_ @ o.matrix_world; sc.collection.objects.link(q); puestos.append(q)
                if 'Mochila' not in pieza: bajo = min(bajo, min((o.matrix_world @ v.co).z for v in me.vertices) - ORIGEN.z)
            if fila == 0: bajos.append(round(bajo * 100, 1))
            me = bpy.data.meshes.new('s'); me.from_pydata([(-.75, -.75, 0), (.75, -.75, 0), (.75, .75, 0), (-.75, .75, 0)], [], [(0, 1, 2, 3)]); q = bpy.data.objects.new('s', me); q.matrix_world = Matrix.Translation((col * 1.55, 0, -fila * 2.3)); sc.collection.objects.link(q); puestos.append(q)
    print('SUELO cm', nombre, bajos)
    if 'C' not in bpy.data.objects:
        cam = bpy.data.objects.new('C', bpy.data.cameras.new('C')); sc.collection.objects.link(cam); sc.camera = cam; cam.data.type = 'ORTHO'
    cam = bpy.data.objects['C']; cam.data.ortho_scale = columnas * 1.55 + .2
    mid = V(((columnas - 1) * .775, 0, -.25)); cam.location = mid + V((0, -20, 2.2)); cam.rotation_euler = (mid - cam.location).to_track_quat('-Z', 'Y').to_euler()
    ids = [e.identifier for e in sc.render.bl_rna.properties['engine'].enum_items]; sc.render.engine = next(e for e in ('BLENDER_EEVEE', 'BLENDER_EEVEE_NEXT') if e in ids); sc.view_settings.view_transform = 'Standard'
    sc.render.resolution_x, sc.render.resolution_y = 1900, round(1900 * 4.7 / (columnas * 1.55 + .2)); sc.render.filepath = base.PREVIEW + '/lev_' + nombre + '.png'; bpy.ops.render.render(write_still=True)
    for q in puestos:
        me = q.data; bpy.data.objects.remove(q); bpy.data.meshes.remove(me)


if __name__ == '__main__':
    print('de pie', DE_PIE, 'tobillo', TOBILLO, 'zancada', ZANCADA, 'quieto', p.ankle)
    if base.PREVIEW:
        cuales = os.environ.get('CUALES', '').split()
        for clip in CLIPS:
            if not cuales or clip[0] in cuales:
                hoja(clip)
    else:
        escribe()
