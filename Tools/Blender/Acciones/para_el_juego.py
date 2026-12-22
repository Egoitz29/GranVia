"""Las 28 acciones de la gente, animadas, y los objetos que llevan en la mano. El diseño (poses quietas) está en acciones.py.

Uso:  blender -b --factory-startup --python para_el_juego.py -- C:/GranVia [CARPETA_DE_IMÁGENES]
Escribe:
  - Art/Characters/PeatonVario/PeatonVario_AccionNN_Nombre.fbx: 32 fotogramas cada una, solo esqueleto.
  - Art/Characters/PeatonVario/PeatonVario_Objetos.txt: mallas de los objetos y dónde van en cada fotograma.
  - Scripts/Crowd/Components/CrowdActionTable.cs y Shaders/CrowdActions.hlsl: la lista, para el juego.
Después, en Unity: Tools > Gran Vía > Preparar las acciones de la gente.

Las de andar duran un paso completo y van con las piernas del andar; las que tienen varias partes (café, helado) se
encadenan. Las de pie empiezan y acaban en la pose del que se para, y las de sentado, en la de sentado (ver gestos.py).
"""
import math, os, sys
AQUI = os.path.dirname(os.path.abspath(__file__))
sys.dont_write_bytecode = True
sys.path[:0] = [AQUI, os.path.join(AQUI, '..', 'PeatonVario')]
import bpy
from mathutils import Matrix, Vector as V
import gestos as G
from gestos import SPINE, NECK, bump, smooth
import objetos as O
from objetos import Tr, Ro

base = G.base
FRAMES = 32
TAU = 2 * math.pi
p = G.Puppet()
rig, scene = p.rig, bpy.context.scene

# ---------------------------------------------------------------- el andar, en el sitio
walk = bpy.data.actions[0]
rig.animation_data.action = walk
if hasattr(rig.animation_data, 'action_slot'):
    rig.animation_data.action_slot = walk.slots[0]
f0, f1 = scene.frame_start, scene.frame_end
PASOS = []
for i in range(FRAMES + 1):
    f = f0 + (f1 - f0) * i / FRAMES
    scene.frame_set(int(f), subframe=f % 1)
    PASOS.append(({b.name: b.matrix_basis.copy() for b in rig.pose.bones}, p.head('Hips')))
rig.animation_data.action = None
AVANCE = PASOS[-1][1] - PASOS[0][1]


def anda(t):
    pose, cadera = PASOS[round(t * FRAMES)]
    for b in rig.pose.bones:
        b.matrix_basis = pose[b.name]
    p.update()
    p.move_hips(cadera - AVANCE * (t - G.QUIETO))


# ---------------------------------------------------------------- ayudas
X = lambda s: 1 if s == 'Left' else -1
S = lambda t, n=1, f=0.0: math.sin(TAU * (n * t + f))


def at(name, x=0, y=0, z=0): return p.head(name) + V((x, y, z))
def cara(x=0, y=-.2, z=.08): return p.head('Head') + V((x, y, z))
def pecho(x=0, y=-.32, z=0): return p.head('Spine2') + V((x, y, z))
def palma(s): return p.head(s + 'Hand') + p.direction(s + 'Hand') * .085


def apunta(name, d, k=1.0):
    p.aim(name, p.direction(name).slerp(V(d).normalized(), min(max(k, 0), 1)))


def dedos_rectos(s, k=1.0):
    d = p.direction(s + 'Hand')
    for b in [b.name.split(':')[1] for b in rig.pose.bones if s + 'Hand' in b.name and b.name[-1].isdigit() and 'Thumb' not in b.name]:
        apunta(b, d, k)


def mano(s, meta, codo=(.5, .3, -1), k=1.0, dedos=None, recta=False):
    """Lleva la mano a un punto; k = cuánto (0 = donde estaba)."""
    if k <= 0:
        return
    p.reach(s, p.head(s + 'Hand').lerp(V(meta), k), V((X(s) * codo[0], codo[1], codo[2])))
    if dedos:
        apunta(s + 'Hand', dedos, k)
    if recta:
        dedos_rectos(s, k)


def pierna(s, tobillo, rodilla=(.1, -1, .1), pie=None, k=1.0):
    if k <= 0:
        return
    h = p.head(s + 'UpLeg')
    a, b = (p.head(s + 'Leg') - h).length, (p.head(s + 'Foot') - p.head(s + 'Leg')).length
    l = p.head(s + 'Foot').lerp(V(tobillo), k) - h
    d = min(l.length, (a + b) * .998); l.normalize()
    al = (a * a - b * b + d * d) / (2 * d); alto = math.sqrt(max(a * a - al * al, 0))
    q = V((X(s) * rodilla[0], rodilla[1], rodilla[2])); q = (q - l * q.dot(l)).normalized()
    j = h + l * al + q * alto
    p.aim(s + 'UpLeg', (j - h).normalized()); p.aim(s + 'Leg', (h + l * d - j).normalized())
    r = rig.data.bones['mixamorig:' + s + 'Foot']
    apunta(s + 'Foot', pie or (r.tail_local - r.head_local), k)


def planta(k=1.0):
    """Los pies, donde están los del que se para, aunque se mueva la cadera."""
    for s in ('Left', 'Right'):
        pierna(s, PIES[s], pie=PUNTAS[s])


p.reset()
PIES = {s: p.head(s + 'Foot') for s in ('Left', 'Right')}
PUNTAS = {s: p.direction(s + 'Foot') for s in ('Left', 'Right')}


def cadera(x=0, y=0, z=0): p.move_hips(p.head('Hips') + V((x, y, z)))


def marco(o, z, y=(0, -1, 0)):
    z = V(z).normalized(); y = V(y); y = y - z * y.dot(z)
    y = y.normalized() if y.length > 1e-3 else z.orthogonal().normalized()
    return Matrix.Translation(o) @ Matrix((y.cross(z), y, z)).transposed().to_4x4()


def ejes(o, x, y):
    x = V(x).normalized(); y = V(y); y = (y - x * y.dot(x)).normalized()
    return Matrix.Translation(o) @ Matrix((x, y, x.cross(y))).transposed().to_4x4()


PUESTOS = []      # (objeto, matriz, tamaño) de este fotograma.


def pon(objeto, m, visto=1.0): PUESTOS.append((objeto, m @ Matrix.Scale(max(visto, .001), 4)))


def sale(t, a, b, r=.05):
    """El objeto sale al empezar y se guarda al acabar: crece y encoge en un momento."""
    return smooth((t - a) / r) * (1 - smooth((t - b) / r))


# ---------------------------------------------------------------- andando
def a_movil(t):
    anda(t); p.spread(NECK, pitch=30)
    mano('Right', pecho(-.05, -.30, .02 + .006 * S(t, 2)), (.5, .1, -1), dedos=(.25, -.5, .8))
    pon('movil', marco(palma('Right') + V((.02, 0, .05)), (0, -.62, .78), (0, -.78, -.62)))


def a_llama(t):
    anda(t); p.spread(NECK, roll=-7, yaw=5 * S(t)); h = cara(-.17, -.05, .03)
    mano('Right', h + V((-.03, -.03, -.09)), (1, -.35, -.8), dedos=(.2, .15, 1))
    pon('movil', marco(h + V((-.015, -.02, .03)), (0, .18, 1), (-1, 0, 0)))
    mano('Left', pecho(.28 + .05 * S(t), -.28, -.04 + .05 * S(t, 2)), dedos=(.5, -.6, .5))


def bebida(objeto, sube, lame):
    """Con el vaso o el helado en la mano: lo lleva, lo sube, toma y lo baja. Cuatro pasos seguidos."""
    def parte(alza):
        def pose(t):
            k = alza(t); anda(t); p.spread(NECK, pitch=(8 if lame else -9) * k)
            abajo, boca = pecho(-.18, -.28, -.10), cara(-.05, -.26, -.225) if lame else cara(-.05, -.235, -.075)
            r = .018 * S(t, 2) * k if lame else 0
            mano('Right', abajo.lerp(boca, k) + V((0, r, r)), (.5 + .4 * k, .3 - .2 * k, -1), dedos=V((.3, -1, .1)).lerp(V((.25, -.35, 1)) if lame else V((.55, -.45, .45)), k))
            c = palma('Right') + V((.03, -.03, 0)).lerp(V((.03, -.03, .03)), k)
            pon(objeto, Matrix.Translation(c) @ Ro((-6 if lame else 34) * k, 'X'))
        return pose
    return parte(sube)


cafe = [bebida('cafe', f, False) for f in (lambda t: 0, smooth, lambda t: 1, lambda t: 1 - smooth(t))]
helado = [bebida('helado', f, True) for f in (lambda t: 0, smooth, lambda t: 1, lambda t: 1 - smooth(t))]


def a_compras(t):
    anda(t)
    for i, s in enumerate(('Left', 'Right')):
        vaiven = S(t, 1, .25 if s == 'Left' else .75)
        mano(s, at(s + 'Arm', X(s) * .15, -.03 + .07 * vaiven, -.50), (.8, .4, -.4), dedos=(0, 0, -1))
        pon('bolsa' if i == 0 else 'compra', Matrix.Translation(palma(s)) @ Ro(-9 * vaiven, 'X') @ Ro(68 * X(s), 'Z'))


APOYO, DELANTE, DETRAS = .36, -.36, .42      # La zancada al correr: parte del ciclo con el pie en el suelo y su recorrido.


def a_corre(t):
    p.move_hips(p.hips + V((0, 0, -.05 + .035 * math.cos(2 * TAU * (t - APOYO / 2 - .25)))))
    p.spread(SPINE, pitch=13, yaw=9 * math.cos(TAU * (t - .02))); p.spread(NECK, pitch=-9, yaw=-7 * math.cos(TAU * (t - .02)))
    h = p.head('Hips')
    for s, fase in (('Left', 0.0), ('Right', .5)):
        q = (t + fase) % 1
        if q < APOYO:
            k = q / APOYO; y, z, pie = DELANTE + (DETRAS - DELANTE) * k, .10 * max(0, k - .7) / .3, V((0, -1, -.35 - .9 * max(0, k - .6)))
        else:
            k = (q - APOYO) / (1 - APOYO); y = DETRAS + .16 * math.sin(math.pi * min(k * 1.6, 1)) + (DELANTE - DETRAS) * smooth(k)
            z = .10 * (1 - k) ** 2 + .44 * math.sin(math.pi * min(k * 1.12, 1)) ** 1.2 * (1 - .45 * k); pie = V((0, -.35 - .65 * k, -1 + .75 * k))
        pierna(s, V((h.x + X(s) * .09, h.y + y, p.ankle + z)), (.05, -1, .15), pie)
        b = math.cos(TAU * (t + fase - .02))      # El brazo, al revés que su pierna.
        mano(s, at(s + 'Arm', X(s) * (.02 - .07 * max(b, 0)), .02 + .30 * b - .12, -.26 + .13 * max(-b, 0) - .10 * max(b, 0)), (.45, 1, -.15), dedos=(-X(s) * .25, -1, .45 - .5 * b))


# ---------------------------------------------------------------- de pie
def a_selfie(t):
    k = bump(t, .02, .16, .84, .98); g = S(t, 2) * bump(t, .2, .3, .7, .8)
    p.spread(SPINE, roll=5 * k, pitch=-4 * k); p.spread(NECK, yaw=-14 * k + 6 * g, pitch=-8 * k, roll=(8 + 5 * g) * k)
    mano('Right', at('RightArm', -.20, -.50, .27 + .02 * g), (1, .2, -1), k, (-.1, -.3, 1))
    pon('movil', marco(palma('Right') + V((0, 0, .08)), (0, .1, 1), (-.35, -1, .15)), sale(t, .05, .90))
    j = bump(t, .22, .34, .72, .86); mano('Left', cara(.27, -.16, -.02), (1, .2, -1), j, (.1, -.1, 1))


def a_foto(t):
    k = bump(t, .02, .18, .82, .98); g = bump(t, .3, .42, .62, .74)
    p.spread(SPINE, yaw=9 * g * k, pitch=-3 * k); p.spread(NECK, pitch=-3 * k); c = cara(0, -.30, .05)
    for s in ('Left', 'Right'):
        mano(s, c + V((X(s) * .13, .04, -.09)), (1, -.1, -.8), k, (-X(s) * .35, -.2, 1))
    m = (palma('Left') + palma('Right')) / 2
    pon('camara', Matrix.Translation(m.lerp(c + V((0, -.01, 0)), k)), sale(t, .06, .88))


def a_saluda(t):
    k = bump(t, .02, .16, .80, .98); g = S(t, 4) * k
    p.spread(SPINE, roll=-4 * k); p.spread(NECK, yaw=-10 * k)
    mano('Right', at('RightArm', -.24 - .07 * g, -.10, .42), (1, .1, -.6), k, (-.35 * (1 + 1.6 * g), 0, 1), True)


def a_senala(t):
    k = bump(t, .02, .18, .78, .97); g = S(t, 3) * bump(t, .2, .3, .7, .8)
    p.spread(SPINE, yaw=14 * k); p.spread(NECK, yaw=26 * k, pitch=-6 * k)
    mano('Left', at('LeftArm', .36 + .03 * g, -.36 - .03 * g, .20), (.3, .2, -1), k, (.7, -.7, .35), True)
    mano('Right', at('Hips', -.24, -.02, .12), (1, .6, .1), k, (.7, -.4, -.5))


def a_cruzado(t):
    k = bump(t, .02, .12, .88, .98); a, b = bump(t, .2, .28, .42, .5), bump(t, .52, .6, .74, .82)
    p.spread(SPINE, pitch=-4 * k); p.spread(NECK, yaw=(-26 * a + 24 * b) * k, pitch=4 * k, roll=4 * a)
    mano('Left', pecho(-.10, -.23, -.09), (1, .1, -.7), k, (-1, .55, .1), True)
    mano('Right', pecho(.10, -.29, -.05), (1, .1, -.7), k, (1, .55, .15), True)


def a_hora(t):
    k = bump(t, .03, .22, .74, .97); p.spread(NECK, pitch=24 * k + 5 * S(t, 3) * k, yaw=12 * k)
    mano('Left', pecho(.02, -.36, .02), (1, .1, -.5), k, (-1, -.1, 0)); w, d = p.head('LeftHand'), p.direction('LeftHand')
    z = V((0, -.75, .75)) if k > .5 else V((.6, -.6, .5)); pon('reloj', ejes(w + d * .012, d, z.cross(d)) @ Matrix.Scale(1.45, 4), sale(t, .06, .88))
    mano('Right', at('Hips', -.24, -.02, .12), (1, .6, .1), k, (.7, -.4, -.5))


def a_cordones(t):
    k = bump(t, .02, .20, .82, .98); y, x = p.center.y, p.hips.x; p.move_hips(p.hips.lerp(V((x, y + .12, .50)), k))
    pierna('Left', V((x + .12, y - .18, p.ankle)).lerp(PIES['Left'], 1 - k), (.1, -1, .4), None if k > .5 else PUNTAS['Left'])
    pierna('Right', V((x - .12, y + .42, p.ankle + .06)).lerp(PIES['Right'], 1 - k), (.1, -1, -.6 * k + .1 * (1 - k)), V((0, -.45, -1)) if k > .5 else PUNTAS['Right'])
    p.spread(SPINE, pitch=42 * k); p.spread(NECK, pitch=6 * k); g = S(t, 5) * bump(t, .22, .3, .74, .82)
    for s in ('Left', 'Right'):
        mano(s, V((x + .12 + X(s) * (.06 + .05 * g), y - .26, .20 + .03 * g)), (.9, -.1, .3), k, (-X(s) * .2, -.3, -1))


def a_mapa(t):
    k = bump(t, .02, .14, .86, .98); a, b = bump(t, .24, .32, .44, .52), bump(t, .54, .62, .74, .82)
    p.spread(NECK, pitch=20 * k - 16 * (a + b), yaw=30 * a - 28 * b); c = pecho(0, -.40, .03)
    for s in ('Left', 'Right'):
        mano(s, c + V((X(s) * .30, .05, -.05)), k=k, dedos=(0, -.6, .7))
    v = sale(t, .08, .86, .07); m = marco(c + V((0, -.05, .05)), (0, -.38, 1), (0, 1, .38)); pon('mapa', m @ Matrix.Diagonal((max(v, .02), 1, 1, 1)), min(1, v * 3))


def a_estira(t):
    k = bump(t, .03, .30, .66, .97); g = S(t, 2) * k
    p.spread(SPINE, pitch=-12 * k, roll=5 * g); p.spread(NECK, pitch=-16 * k)
    for s in ('Left', 'Right'):
        mano(s, at(s + 'Arm', X(s) * .22, .02, .46), (1, .1, .2), k, (X(s) * .15, .1, 1), True)


def a_aplaude(t):
    k = bump(t, .01, .10, .90, .99); g = (.5 + .5 * math.cos(TAU * 8 * t)); p.spread(NECK, pitch=-6 * k, roll=3 * S(t, 2) * k)
    for s in ('Left', 'Right'):
        mano(s, pecho(X(s) * (.045 + .13 * g), -.36, -.02), (1, .1, -.7), k, (-X(s) * .12, -.45, 1), True)


# ---------------------------------------------------------------- espectáculo: no paran, empiezan y acaban igual
def a_baila(t):
    k = bump(t, .01, .08, .92, .99); g = S(t, 2); d = S(t, 4)
    cadera(.09 * g * k, 0, (-.07 - .03 * abs(d)) * k); planta()
    p.spread(SPINE, roll=-11 * g * k, yaw=12 * g * k); p.spread(NECK, roll=9 * g * k, pitch=5 * d * k)
    for s in ('Left', 'Right'):
        u = .5 + .5 * g * X(s)
        mano(s, at(s + 'Arm', X(s) * (.34 - .06 * u), -.20, -.18 + .58 * u), (1, .1, -.3), k, (X(s) * .4, -.4, -.3 + 1.3 * u))


def a_guitarra(t):
    cadera(.02 * S(t, 1), 0, -.015 - .012 * S(t, 4)); planta(); p.spread(SPINE, roll=-3 * S(t, 1)); p.spread(NECK, pitch=12 + 6 * S(t, 4), yaw=14 * S(t, 1))
    c = at('Spine', -.06, -.27, .03); d = V((.80, -.12, .36)).normalized(); pon('guitarra', ejes(c + V((0, -.03, 0)), d, (0, 1, -.05)))
    q = .43 - .07 * (.5 + .5 * S(t, 1, .1)); mano('Left', c + d * q + V((.02, -.03, -.11)), (.8, .1, -1), 1, (-.1, -.75, .9))
    mano('Right', c - d * .02 + V((-.12, -.16, .06 + .045 * S(t, 8))), (1, .2, 0), 1, (1, -.02, -.45 + .3 * S(t, 8)))
    pon('funda', Tr(p.hips.x + .10, p.center.y - .66, 0) @ Ro(-10, 'Z') @ Matrix.Scale(.86, 4))


def a_malabares(t):
    """Cascada de cinco: cada pelota pasa de una mano a otra, y las manos van a buscarlas."""
    p.spread(NECK, pitch=-18); hombros = {s: pecho(X(s) * .28, -.34, .0) for s in ('Left', 'Right')}
    def mano_en(s, q):      # q: vueltas de esa mano.
        a = TAU * q; return hombros[s] + V((-X(s) * .055 * math.cos(a), 0, -.045 * math.sin(a)))
    ciclo = 1.0; n = 5; vuelo = .72
    vueltas = 2.0; pos = {}
    for s, f in (('Left', 0.0), ('Right', .5)):
        q = t * n * vueltas / 2 * 1.0 + f; pos[s] = mano_en(s, q)
        mano(s, pos[s] - V((0, -.085, .05)), (.5, .3, -1), 1, (0, -1, .35))
    for i in range(n):
        u = (t * vueltas + i / n * 2) % 2.0; de, a = ('Left', 'Right') if u < 1 else ('Right', 'Left'); u %= 1.0
        A, B = hombros[de] + V((-X(de) * .05, 0, 0)), hombros[a] + V((X(a) * .05, 0, 0))
        if u < vuelo:
            v = u / vuelo; q = A.lerp(B, v) + V((0, -.02, 4 * .78 * v * (1 - v) + .07))
        else:
            v = (u - vuelo) / (1 - vuelo); q = B.lerp(hombros[a] + V((-X(a) * .05, 0, 0)), v) + V((0, -.02, .07 - .05 * math.sin(math.pi * v)))
        pon('pelota%d' % i, Matrix.Translation(q) @ Ro(360 * t, 'X') @ Ro(40 * i, 'Z'))


def a_estatua(t):
    """Subida a su peana; solo respira y, de vez en cuando, mueve los ojos... digo, la cabeza."""
    ALTO = .20; cadera(0, 0, ALTO)
    c = V((p.center.x, p.center.y, 0)); pon('peana', Matrix.Translation(c) @ Matrix.Diagonal((1, 1, .89, 1))); pon('gorra', Matrix.Translation(c + V((.42, -.46, 0))))
    g = bump(t, .55, .60, .80, .85); p.spread(NECK, yaw=20 - 34 * g, pitch=-10 + 8 * g)
    mano('Right', at('RightArm', -.24, -.14, .40), (1, 0, -.2), 1, (0, -.2, 1)); pon('antorcha', Matrix.Translation(palma('Right') + V((0, 0, .04))))
    mano('Left', pecho(.16, -.26, -.12), k=1, dedos=(-.5, -.3, .8)); pon('tablilla', marco(pecho(.10, -.31, -.02), (.15, 0, 1), (0, 1, 0)))


def a_predica(t):
    g, d = S(t, 3), S(t, 1); cadera(.02 * d, 0, -.01); planta(); p.spread(SPINE, yaw=10 * d, pitch=2 + 3 * g); p.spread(NECK, yaw=8 * d, pitch=-6)
    mano('Right', at('RightArm', -.26, -.24 - .05 * g, .38 + .09 * g), (1, .1, -.5), 1, (-.2, -.3 - .3 * g, 1))
    giro = Ro(18 * d, 'Z'); f = lambda x, y, z: p.head('Head') + giro @ V((x, y, z))
    mano('Left', f(.045, -.27, -.13), (1, -.1, -.6), 1, (-.4, -.25, 1)); pon('megafono', Matrix.Translation(f(0, -.21, .05)) @ giro @ Ro(4, 'X'))


# ---------------------------------------------------------------- al ver a la Muerte: se quedan en el sitio
def a_cabeza(t):
    k = bump(t, .01, .09, .84, .98); g = S(t, 5) * k; p.spread(SPINE, pitch=-6 * k); p.spread(NECK, yaw=10 * S(t, 3) * k)
    for s in ('Left', 'Right'):
        mano(s, cara(X(s) * .20, .02 + .01 * g, .13), (1, -.35, -.3), k, (-X(s) * .75, .1, .6))


def a_graba(t):
    k = bump(t, .02, .13, .87, .98); p.spread(SPINE, pitch=-5 * k, yaw=6 * S(t) * k); c = cara(0, -.40, .01 * S(t, 3))
    for s in ('Left', 'Right'):
        mano(s, c + V((X(s) * .20, .06, -.06)), (1, -.1, -.8), k, (-X(s) * .45, -.3, .8))
    m = (palma('Left') + palma('Right')) / 2; pon('movil', marco(m.lerp(c + V((0, -.03, .05)), k), (1, 0, 0), (0, -1, 0)) @ Matrix.Scale(1.15, 4), sale(t, .06, .88))


def a_suplica(t):
    k = bump(t, .02, .14, .84, .98); y, x = p.center.y, p.hips.x; g = S(t, 5) * k
    p.move_hips(p.hips.lerp(V((x, y + .10, .55)), k))
    for s in ('Left', 'Right'):
        pierna(s, V((x + X(s) * .11, y + .50, .10)).lerp(PIES[s], 1 - k), (.1, -1, -.9 * k + .1 * (1 - k)), V((0, .3, -1)) if k > .6 else PUNTAS[s])
    p.spread(SPINE, pitch=(6 + 5 * g) * k); p.spread(NECK, pitch=-14 * k)
    for s in ('Left', 'Right'):
        mano(s, pecho(X(s) * .055, -.34, .10 + .045 * g), (1, .2, -.8), k, (-X(s) * .08, -.3, 1), True)


def a_senalate(t):
    k = bump(t, .01, .10, .84, .98); g = S(t, 6) * k; cadera(0, .05 * k, -.03 * k); planta()
    p.spread(SPINE, pitch=-10 * k, yaw=8 * k); p.spread(NECK, pitch=4 * k)
    mano('Right', at('RightArm', .04, -.52, .04 + .03 * g), (.6, .1, -1), k, (.05, -1, .05 + .15 * g), True)
    mano('Left', cara(.07, -.21, -.09), (1, -.1, -.8), k, (-.8, -.1, .5))


def a_ovillo(t):
    k = bump(t, .01, .12, .84, .98); y, x = p.center.y, p.hips.x; g = S(t, 11) * k * .008
    p.move_hips(p.hips.lerp(V((x + g, y + .22, .52)), k))
    for s in ('Left', 'Right'):
        pierna(s, V((x + X(s) * .13, y, p.ankle)).lerp(PIES[s], 1 - k), (.35 * k + .1 * (1 - k), -1, .3 * k + .1 * (1 - k)), None if k > .5 else PUNTAS[s])
    p.spread(SPINE, pitch=34 * k); p.spread(NECK, pitch=16 * k)
    for s in ('Left', 'Right'):
        mano(s, cara(X(s) * .10, -.10 + g, .20), (1, -.6, -.4), k, (-X(s) * .7, .5, .4))


# ---------------------------------------------------------------- sentado
def a_periodico(t):
    k = bump(t, .02, .13, .87, .98); G.seated(p, S(t, 2) * k); G.rest_hands(p); g = bump(t, .44, .50, .54, .60); mira = bump(t, .68, .73, .79, .84)
    p.spread(NECK, pitch=16 * k - 14 * mira, yaw=6 * S(t, 2) * k + 30 * mira); c = pecho(0, -.38, -.05)
    for s in ('Left', 'Right'):
        mano(s, c + V((X(s) * (.27 - (.10 * g if s == 'Right' else 0)), .04 - .05 * g, -.02)), k=k, dedos=(-X(s) * .1, -.5, .8))
    v = sale(t, .07, .87, .06); pon('periodico', marco(c + V((0, -.09, .08)), (0, -.30, 1), (0, 1, .3)) @ Matrix.Diagonal((max(v, .02) * (1 - .25 * g), 1, 1, 1)), min(1, v * 3))


def a_duerme(t):
    k = bump(t, .04, .30, .90, .97); r = S(t, 3); G.seated(p, 0, -10 * k); G.rest_hands(p); p.spread(SPINE, pitch=2.5 * r * k)
    p.spread(NECK, pitch=(34 + 4 * r) * k, roll=22 * k)
    mano('Left', at('Spine', .09, -.22, .02), (1, .1, -.6), k, (-1, .05, -.1), True); mano('Right', at('Spine', -.06, -.26, .05), (1, .1, -.6), k, (1, .1, -.1), True)


ANDANDO, DE_PIE, SENTADO = range(3)
PASO = 1.0      # Las de andar no tienen duración: van con el paso.
ACCIONES = [
    ('PhoneWalk', 'MovilAnda', a_movil, PASO, ANDANDO), ('CallWalk', 'LlamaAnda', a_llama, PASO, ANDANDO),
    ('CoffeeHold', 'CafeLleva', cafe[0], PASO, ANDANDO), ('CoffeeRaise', 'CafeSube', cafe[1], PASO, ANDANDO), ('CoffeeSip', 'CafeBebe', cafe[2], PASO, ANDANDO), ('CoffeeLower', 'CafeBaja', cafe[3], PASO, ANDANDO),
    ('IceCreamHold', 'HeladoLleva', helado[0], PASO, ANDANDO), ('IceCreamRaise', 'HeladoSube', helado[1], PASO, ANDANDO), ('IceCreamLick', 'HeladoCome', helado[2], PASO, ANDANDO), ('IceCreamLower', 'HeladoBaja', helado[3], PASO, ANDANDO),
    ('Shopping', 'Compras', a_compras, PASO, ANDANDO), ('Jog', 'Corre', a_corre, PASO, ANDANDO),
    ('Selfie', 'Selfie', a_selfie, 5.0, DE_PIE), ('Photo', 'Foto', a_foto, 5.0, DE_PIE), ('Wave', 'Saluda', a_saluda, 3.2, DE_PIE), ('Point', 'Senala', a_senala, 4.0, DE_PIE),
    ('CrossArms', 'Cruzado', a_cruzado, 8.0, DE_PIE), ('CheckWatch', 'Hora', a_hora, 3.6, DE_PIE), ('TieLaces', 'Cordones', a_cordones, 5.0, DE_PIE), ('Map', 'Mapa', a_mapa, 8.0, DE_PIE), ('Stretch', 'Estira', a_estira, 4.0, DE_PIE), ('Clap', 'Aplaude', a_aplaude, 2.8, DE_PIE),
    ('Dance', 'Baila', a_baila, 3.6, DE_PIE), ('Guitar', 'Guitarra', a_guitarra, 3.2, DE_PIE), ('Juggle', 'Malabares', a_malabares, 2.4, DE_PIE), ('Statue', 'Estatua', a_estatua, 9.0, DE_PIE), ('Preach', 'Predica', a_predica, 4.0, DE_PIE),
    ('HandsOnHead', 'Cabeza', a_cabeza, 4.0, DE_PIE), ('Film', 'Graba', a_graba, 6.0, DE_PIE), ('Beg', 'Suplica', a_suplica, 5.0, DE_PIE), ('PointAtDeath', 'Senalate', a_senalate, 4.0, DE_PIE), ('CurlUp', 'Ovillo', a_ovillo, 5.0, DE_PIE),
    ('Newspaper', 'Periodico', a_periodico, 9.0, SENTADO), ('Doze', 'Duerme', a_duerme, 10.0, SENTADO),
]
PRIMERO = 6      # Van detrás de los gestos de gestos.py (CrowdGestures.Count).
OBJETOS = {      # Las versiones de cada uno; True = está en el suelo y no se cae.
    'movil': ([O.movil(v) for v in range(8)], False), 'cafe': ([O.cafe(v) for v in range(4)], False), 'helado': ([O.helado(v) for v in range(4)], False),
    'bolsa': ([O.bolsa(v) for v in (0, 1, 2, 4, 5)], False), 'compra': ([O.bolsa(3), O.bolsa(1), O.bolsa(4)], False), 'camara': ([O.camara(0), O.camara(1), O.camara(2), O.polaroid(0), O.polaroid(1), O.polaroid(2)], False),
    'reloj': ([O.reloj(v) for v in range(3)], False), 'mapa': ([O.mapa(v) for v in range(3)], False), 'periodico': ([O.periodico(v) for v in range(3)], False),
    'guitarra': ([O.guitarra(v, False) for v in range(3)], False), 'funda': ([O.funda()], True), 'peana': ([O.peana()], True), 'gorra': ([O.gorra_monedas()], True), 'antorcha': ([O.antorcha()], False), 'tablilla': ([O.tablilla()], False),
    'megafono': ([O.megafono(v) for v in range(3)], False), **{'pelota%d' % i: ([O.pelota(v)], False) for i, v in enumerate((0, 3, 5, 1, 4))},
}

# Del espacio de Blender al de Unity (el mismo cambio que hace el FBX): mira a +Z y su izquierda es -X.
C = Matrix(((-1, 0, 0, 0), (0, 0, 1, 0), (0, -1, 0, 0), (0, 0, 0, 1)))
CI = C.inverted()


def graba(nombre, pose):
    rig.animation_data.action = bpy.data.actions.new(nombre)
    puestos = []
    for f in range(FRAMES + 1):
        p.reset(); PUESTOS.clear(); pose(f / FRAMES)
        puestos.append(list(PUESTOS))
        for b in rig.pose.bones:
            b.keyframe_insert('rotation_quaternion', frame=f + 1); b.keyframe_insert('location', frame=f + 1)
    scene.frame_start, scene.frame_end = 1, FRAMES + 1
    return puestos


def escribe(pistas):
    hexs = sorted({c for ms, _ in OBJETOS.values() for m in ms for c in m.c}); lin = ['colores ' + ' '.join(hexs)]
    for n, (ms, suelo) in OBJETOS.items():
        lin.append(f'objeto {n} {len(ms)} {int(suelo)}')
        for m in ms:
            vs, cs = [], []
            for q, c in zip(m.f, m.c):
                co = [C @ m.v[i] for i in q]
                bm_t = [(0, i, i + 1) for i in range(1, len(q) - 1)]
                if len(q) > 4:      # Siluetas cóncavas: hay que triangularlas bien.
                    from mathutils.geometry import tessellate_polygon
                    bm_t = tessellate_polygon([[m.v[i] for i in q]])
                    normal = sum(((m.v[q[i]]).cross(m.v[q[(i + 1) % len(q)]]) for i in range(len(q))), V())
                    a = [m.v[q[i]] for i in bm_t[0]]
                    if (a[1] - a[0]).cross(a[2] - a[0]).dot(normal) < 0: bm_t = [t[::-1] for t in bm_t]
                for t in bm_t:
                    vs += [co[t[0]], co[t[2]], co[t[1]]]; cs.append(hexs.index(c))      # Al cambiar de mano, las caras se dan la vuelta.
            lin.append('malla ' + ' '.join('%.4f' % k for v in vs for k in v)); lin.append('caras ' + ' '.join(map(str, cs)))
    for i, puestos in enumerate(pistas):
        for j, (n, _) in enumerate(puestos[0]):
            lin.append(f'pista {i} {n}'); lin.append(' '.join('%.5f' % k for f in range(FRAMES) for fila in (C @ puestos[f][j][1] @ CI)[:3] for k in fila))
    open(G.OUT + 'PeatonVario_Objetos.txt', 'w', newline='\n').write('\n'.join(lin) + '\n')


def tabla():
    esc = lambda ruta, t: open(base.PROJECT + 'Assets/_Project/' + ruta, 'w', encoding='utf8', newline='\n').write(t)
    pie = PRIMERO + next(i for i, a in enumerate(ACCIONES) if a[4] == DE_PIE); sen = PRIMERO + next(i for i, a in enumerate(ACCIONES) if a[4] == SENTADO)
    esc('Shaders/CrowdActions.hlsl', f'''// NO EDITAR A MANO: lo escribe Tools/Blender/Acciones/para_el_juego.py.
// De lejos (sin _CROWD_BONES) no hay animación propia de las acciones: se ve andar, mirar o estar sentado.
#define CROWD_FIRST_ACTION {PRIMERO}.0
#define CROWD_FIRST_STANDING_ACTION {pie}.0
#define CROWD_FIRST_SEATED_ACTION {sen}.0
#define CROWD_ENDS_ELSEWHERE(g) ({' || '.join('g == %d.0' % (PRIMERO + i) for i, a in enumerate(ACCIONES) if a[0].endswith(('Raise', 'Lower')))})
''')
    zancada = (DETRAS - DELANTE) / APOYO * .858
    esc('Scripts/Crowd/Components/CrowdActionTable.cs', '''namespace GranVia.Crowd
{
    /// <summary>
    /// Las acciones de la gente, en el orden de sus animaciones. NO EDITAR A MANO: lo escribe
    /// Tools/Blender/Acciones/para_el_juego.py. Su número sigue al de los gestos (<see cref="CrowdGesture"/>).
    /// </summary>
    public enum CrowdAction : byte
    {
        None = 0,
%s
    }

    public static class CrowdActionTable
    {
        public const int First = %d;
        public const int Count = %d;

        /// <summary>Las primeras son andando; desde aquí, de pie.</summary>
        public const int FirstStanding = %d;

        /// <summary>Y desde aquí, sentado.</summary>
        public const int FirstSeated = %d;

        /// <summary>Metros por zancada al correr, a escala 1.</summary>
        public const float JogCycleDistance = %.3ff;

        /// <summary>Segundos que dura cada una (las de andar van con el paso).</summary>
        public static readonly float[] Durations =
        {
            %s
        };
    }
}
''' % ('\n'.join('        %s = %d,' % (a[0], PRIMERO + i) for i, a in enumerate(ACCIONES)), PRIMERO, len(ACCIONES), pie, sen, zancada, ', '.join('%.1ff' % a[3] for a in ACCIONES)))


# ---------------------------------------------------------------- imágenes de comprobación
def imagenes(cuales):
    import peaton_vario as vario
    ropa = vario.MUESTRA; hechas = {}
    for n, f in vario.PIEZAS.items():
        b = base.Builder(); f(b, 2)
        if b.faces: hechas[n] = b.mesh('Cerca_' + n, rig); hechas[n].hide_render = True
    def material(img=None, h=None):
        m = bpy.data.materials.new('m'); m.use_nodes = True; s = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED'); s.inputs['Roughness'].default_value = .9
        if img: x = m.node_tree.nodes.new('ShaderNodeTexImage'); x.image, x.interpolation = img, 'Closest'; m.node_tree.links.new(x.outputs['Color'], s.inputs['Base Color'])
        else: s.inputs['Base Color'].default_value = [(int(h[i:i + 2], 16) / 255) ** 2.2 for i in (0, 2, 4)] + [1]
        return m
    pinta = material(bpy.data.images.load(G.OUT + 'PeatonVario_Color.png')); cols = {}
    def malla(m, T):
        me = bpy.data.meshes.new('o'); me.from_pydata(m.v, [], m.f); ks = sorted(set(m.c)); [me.materials.append(cols.setdefault(h, None) or cols.__setitem__(h, material(h=h)) or cols[h]) for h in ks]
        for q, c in zip(me.polygons, m.c): q.material_index = ks.index(c)
        o = bpy.data.objects.new('o', me); o.matrix_world = T; scene.collection.objects.link(o)
    w = bpy.data.worlds.new('W'); w.use_nodes = True; w.node_tree.nodes['Background'].inputs[0].default_value = (.62, .72, .86, 1); scene.world = w
    sol = bpy.data.objects.new('S', bpy.data.lights.new('S', 'SUN')); sol.data.energy = 3; sol.rotation_euler = (.75, 0, -.45); scene.collection.objects.link(sol)
    rig.animation_data.action = None
    for fila, i in enumerate(cuales):
        for col in range(8):
            p.reset(); PUESTOS.clear(); ACCIONES[i][2](round((col + .0) / 8 * FRAMES) / FRAMES); p.update(); dg = bpy.context.evaluated_depsgraph_get()
            T = Tr(col * 1.25, 0, -fila * 2.25) @ Ro(-28, 'Z') @ Tr(-p.center.x, -p.center.y, 0)
            for n in ['Cuerpo_Base'] + ropa[(i * 3 + 1) % len(ropa)].split():
                if n in hechas:
                    me = bpy.data.meshes.new_from_object(hechas[n].evaluated_get(dg)); me.materials.clear(); me.materials.append(pinta); o = bpy.data.objects.new('c', me); o.matrix_world = T @ hechas[n].matrix_world; scene.collection.objects.link(o)
            for n, m in PUESTOS: malla(OBJETOS[n][0][i % len(OBJETOS[n][0])], T @ m)
            suelo = O.Malla(); suelo.caja((0, 0, -.02), (1.2, .9, .04), 'D9C9A8', bisel=0); malla(suelo, Tr(col * 1.25, 0, -fila * 2.25))
    cam = bpy.data.objects.new('C', bpy.data.cameras.new('C')); scene.collection.objects.link(cam); scene.camera = cam; n = len(cuales); cam.data.type = 'ORTHO'; cam.data.ortho_scale = max(10.2, n * 2.25)
    mid = V((4.4, 0, 1.0 - (n - 1) * 1.125)); cam.location = mid + V((0, -20, 3)); cam.rotation_euler = (mid - cam.location).to_track_quat('-Z', 'Y').to_euler()
    ids = [e.identifier for e in scene.render.bl_rna.properties['engine'].enum_items]; scene.render.engine = next(e for e in ('BLENDER_EEVEE', 'BLENDER_EEVEE_NEXT') if e in ids); scene.view_settings.view_transform = 'Standard'
    scene.render.resolution_x, scene.render.resolution_y = 1700, round(1700 * n * 2.25 / 10.2); scene.render.filepath = base.PREVIEW + '/acciones_%02d.png' % cuales[0]; bpy.ops.render.render(write_still=True)


if __name__ == '__main__':
    if base.PREVIEW:
        a, b = map(int, os.environ.get('CUALES', '0 34').split()); imagenes(range(a, min(b, len(ACCIONES))))
    else:
        base.OUT = G.OUT; pistas = []
        for i, (_, nombre, pose, _, _) in enumerate(ACCIONES):
            pistas.append(graba(nombre, pose)); base.export('PeatonVario_Accion%02d_%s' % (i + 1, nombre), [], rig)
        escribe(pistas); tabla(); print('LISTO', len(ACCIONES))
