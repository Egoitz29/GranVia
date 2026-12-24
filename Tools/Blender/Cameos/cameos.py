"""Borrador de los cameos: piezas low poly del juego + piezas nuevas. No exporta nada al proyecto, solo renders."""
import sys, math
sys.dont_write_bytecode = True
sys.path.insert(0, 'C:/GranVia/Tools/Blender/PeatonVario')
import bpy
from mathutils import Matrix, Vector
import peaton_vario as pv
from peaton_vario import *
_args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
OUTDIR = (_args[1].rstrip('/') + '/') if len(_args) > 1 else ''
Q = 2

def wire(b, path, radii, color, w, sides=6):
    pts = [Vector(p) for p in path]; rings = []
    for i, p in enumerate(pts):
        d = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        u = d.cross(Vector((0, 1, 0)))
        u = u.normalized() if u.length > .05 else Vector((1, 0, 0))
        v = d.cross(u).normalized()
        rings.append((p, u * radii[i], v * radii[i], w))
    b.tube(rings, color, sides)

def patch(b, rows, corners, color, gap=.010, behind=False):
    f = back if behind else chest
    b.plate([f(rows, Q, x, z, gap) for x, z in corners], [tuple(range(len(corners)))], color, [chest_w(z) for _, z in corners], (0, 1, 0) if behind else (0, -1, 0))

def digit(b, rows, d, cx, cz, w, h, t, behind):
    m = -1 if not behind else 1      # De frente, la izquierda de quien mira es -X; por detrás, +X.
    def quad(*c): patch(b, rows, [(cx - m * x, cz + z) for x, z in c], 'numero', .012, behind)
    a, k = w / 2, h / 2
    def bar(x0, z0, x1, z1): quad((x0, z0), (x1, z0), (x1, z1), (x0, z1))
    if d == '1':
        bar(-t / 2, -k, t / 2, k); quad((-t / 2, k), (-t / 2, k - t * 1.1), (-t * 1.4, k - t * 1.7), (-t * 1.4, k - t * .8))
    if d == '0':
        bar(-a, -k, -a + t, k); bar(a - t, -k, a, k); bar(-a + t, k - t, a - t, k); bar(-a + t, -k, a - t, -k + t)
    if d == '7':
        bar(-a, k - t, a, k); quad((a - t * 1.1, k - t), (a, k - t), (-a * .1 + t * .5, -k), (-a * .1 - t * .6, -k))

SHIRT_ROWS = [(0.90, 0.222, 0.196, -0.014, {'Hips': 0.7, 'LeftUpLeg': 0.15, 'RightUpLeg': 0.15}), (1.02, 0.204, 0.176, -0.018, {'Hips': 0.8, 'Spine': 0.2})] + SHIRT[2:]
def futbol(numero, rayas):
    def build(b, q):
        rows = SHIRT_ROWS
        trunk(b, q, rows, (lambda r, i: 'raya' if i % 2 == 0 else 'torso') if rayas else 'torso')
        short_sleeves(b, q, 'raya' if rayas else 'torso')
        for s, side in BOTH:
            b.tube([((s * x, -.018, 1.449), Y * .073, Z * .073, {side + 'Arm': 1.0}) for x in (.375, .404)], 'torso2', 7)
        band(b, q, [(1.525, .084, .080, -.014), (1.562, .078, .076, -.016)], 'torso2', {'Spine2': .6, 'Neck': .4}, True)
        for behind, cz, h, w, t in ((False, 1.25, .15, .062, .019), (True, 1.27, .24, .095, .029)):
            n = len(numero)
            for k, d in enumerate(numero):
                off = (k - (n - 1) / 2) * (w * 1.02)
                digit(b, rows, d, off if not behind else -off, cz, w if n > 1 else w * 1.35, h, t, behind)
    return build

def piernas_futbol(b, q):
    piernas_corto(b, q)
    leg_tubes(b, q, 'media', [(.440, .062, -.026, 'pierna'), (.28, .064, -.020, 'pierna'), (.055, .052, -.012, 'pierna')])
    leg_tubes(b, q, 'torso2', [(.448, .066, -.026, 'pierna'), (.405, .067, -.025, 'pierna')])

def barba_corta(b, q):
    rows = [(1.535, .070, .080, -.046), (1.575, .118, .118, -.044), (1.625, .148, .144, -.043), (1.690, .163, .153, -.042)]
    shell(b, q, rows[:3], 176, 364, 'pelo', 0, .84, 9)
    for a, c in ((172, 226), (314, 368)): shell(b, q, rows[2:], a, c, 'pelo', 0, .88, 3)
    for s in (1, -1): b.box((s * .034, face_y(q, 1.685) - .010, 1.678), (.074, .022, .022), 'pelo', HEAD_W, rot(.25 if s > 0 else math.pi - .25, 'Y'), .6)

def pelo_unapiedra(b, q):
    pelo_corto(b, q); coronilla_pelo(b, q)
    k = 0
    for el, count, a0, a1, r in ((-.10, 7, -20, 200, .20), (.35, 8, -30, 210, .21), (.80, 7, -60, 240, .19), (1.30, 4, 0, 270, .15)):
        for i in range(count):
            a = math.radians(a0 + (a1 - a0) * i / (count - 1)); e = el + (.14 if k % 2 else -.08); k += 1
            d = Vector((math.cos(a) * math.cos(e), math.sin(a) * math.cos(e), math.sin(e)))
            m = X.rotation_difference(d).to_matrix()
            b.box(Vector((0, -.028, 1.86)) + d * (r * .82), (.17 + .03 * (k % 3), .085, .075), 'pelo', HEAD_W, m, .25)

def pelo_cristino(b, q):
    shell(b, q, [(1.745, .154, .150, -.034), (1.885, .136, .140, -.024)], -18, 198, 'pelo', .03)
    cap(b, q, [(1.880, .136, .138, -.022), (1.950, .112, .118, -.016), (1.995, .060, .066, -.010)], tilt=.03)
    for x, h, lean in ((-.084, .105, -.30), (-.050, .130, -.16), (-.014, .150, -.04), (.024, .150, .06), (.060, .130, .20), (.092, .100, .36)):
        d = Vector((lean, -.42, 1)).normalized()
        b.box(Vector((x, -.108, 1.905)) + d * h * .42, (h, .060, .050), 'pelo', HEAD_W, X.rotation_difference(d).to_matrix(), .35)

def bigote_dale(b, q):
    y = face_y(q, 1.69) - .020
    for s in (1, -1):
        wire(b, [(s * .004, y, 1.684), (s * .050, y - .004, 1.672), (s * .098, y + .004, 1.688), (s * .128, y + .010, 1.745), (s * .124, y + .004, 1.835)], (.014, .014, .011, .008, .003), 'pelo', HEAD_W, 6)

def pelo_dale(b, q):
    shell(b, q, [(1.62, .164, .152, -.026), (1.76, .163, .158, -.030), (1.885, .140, .144, -.024)], -14, 194, 'pelo', .06)
    cap(b, q, TOP, tilt=.05)

def bigotito(b, q): b.box((0, face_y(q, 1.688) - .012, 1.680), (.046, .026, .036), 'pelo', HEAD_W)

def rizos(b, q):
    for s in (1, -1):
        for y, z, r in ((-.075, 1.84, .040), (-.02, 1.80, .046), (.04, 1.79, .050), (.085, 1.81, .050)):
            b.ball((s * (.140 - max(0, y) * .5), y, z), r, 'pelo', HEAD_W, 6, 4)
    for x in (-.06, .0, .06): b.ball((x, .125, 1.80), .050, 'pelo', HEAD_W, 6, 4)

def baston(b, q):
    w = {'RightHand': 1.0}; y, z = -.055, 1.445
    wire(b, [(-.70, y - .085, z), (-.665, y - .075, z), (-.645, y - .042, z), (-.665, y - .008, z), (-.70, y, z), (-.90, y - .03, z + .05), (-1.20, y - .09, z + .16), (-1.53, y - .16, z + .28)], (.017,) * 5 + (.016, .015, .012), 'baston', w, 6)

def americana(b, q):
    """Chaqueta abierta con la camisa blanca por dentro."""
    rows = JACKET
    trunk(b, q, rows, 'torso')
    zs = (1.535, 1.50, 1.41, 1.26, 1.11, .985)
    half = lambda z: .024 + .040 * min(1, max(0, (1.535 - z) / .15))
    strip(b, q, rows, lambda z: -half(z), half, 'camisa', .010, zs)
    for s in (-1, 1): strip(b, q, rows, lambda z: s * half(z), lambda z: s * (half(z) + .022 + .020 * max(0, (z - 1.15) / .38)), 'torso2', .015, zs)
    patch(b, rows, [(-.064, .985), (.064, .985), (.0, .93)], 'camisa', .010)
    collar(b, q); long_sleeves(b, q, 'torso', 'camisa')

def piernas_tobillo(b, q):
    leg_tubes(b, q, 'piernas', [(.93, .080, .006, 'cadera'), (.72, .076, -.014, 'muslo'), (.565, .066, -.028, 'rodilla1'), (.49, .064, -.028, 'rodilla2'), (.215, .060, -.016, 'pierna')])
    leg_tubes(b, q, 'media', [(.235, .048, -.014, 'pierna'), (.050, .046, -.012, 'pierna')])

def guante(b, q):
    h, f = 'RightHand', 'RightHandMiddle1'
    b.tube([((-x, -.018, 1.445), Y * w, Z * t, bo) for x, w, t, bo in ((.672, .060, .058, {h: 1.0}), (.705, .058, .056, {h: 1.0}), (.770, .067, .047, {h: 1.0}), (.850, .074, .047, mix(h, f, .5)), (.932, .064, .033, {f: 1.0}))], 'guante', 6)
    b.box((-.795, -.096, 1.440), (.094, .046, .050), 'guante', {h: 1.0}, rot(math.pi + .9, 'Z'), .7)

def sombrero_yakson(b, q):
    ring, _ = ring_maker((0, -.030, 1.888), .10, .06)
    b.tube([ring(0, .130), ring(-.004, .222, .238), ring(.014, .230, .246), ring(.018, .130)], 'sombrero', 12)
    b.tube([ring(.010, .147), ring(.060, .143)], 'cinta', 12)
    b.tube([ring(.058, .137), ring(.130, .126), ring(.168, .104, .118), ring(.146, .050, .070)], 'sombrero', 12)

def pelo_yakson(b, q):
    shell(b, q, [(1.50, .168, .140, .004), (1.62, .178, .162, -.014), (1.76, .168, .162, -.030), (1.885, .140, .144, -.024)], -18, 198, 'pelo', .04, .84, 9)
    y = face_y(q, 1.86)
    wire(b, [(.020, y - .020, 1.905), (.034, y - .046, 1.870), (.030, y - .066, 1.830), (.014, y - .074, 1.800)], (.014, .013, .010, .004), 'pelo', HEAD_W, 5)

def pelo_elvus(b, q):
    pelo_corto(b, q); coronilla_pelo(b, q)
    cap(b, q, [(z + .020, rx + .010, ry + .012, cy + .010) for z, rx, ry, cy in TOP], tilt=0)
    roll = (((.128, -.050, 1.905), .040, .034), ((.098, -.120, 1.965), .070, .060), ((.030, -.158, 2.005), .088, .078), ((-.050, -.156, 2.000), .084, .074), ((-.108, -.110, 1.955), .062, .054), ((-.130, -.045, 1.900), .034, .030))
    b.tube([(c, Y * ry, Z * rz, HEAD_W) for c, ry, rz in roll], 'pelo', 8)
    wire(b, [(.020, -.210, 1.975), (.034, -.226, 1.925), (.016, -.222, 1.880), (-.004, -.214, 1.892)], (.020, .017, .012, .005), 'pelo', HEAD_W, 5)
    for s in (1, -1): b.box((s * .143, -.082, 1.725), (.024, .062, .150), 'pelo', HEAD_W, rot(-s * .06, 'Y'))

def gafas_elvus(b, q):
    y = face_y(q, EYE_Z) - .078
    for s in (1, -1):
        b.box((s * .064, y, EYE_Z), (.122, .016, .092), 'oro', HEAD_W); b.box((s * .064, y - .006, EYE_Z), (.100, .016, .070), 'gafa', HEAD_W)
        b.box((s * .142, (y - .03) / 2, EYE_Z + .004), (.016, abs(y + .03), .026), 'oro', HEAD_W, rot(-s * .22, 'Z'))
    b.box((0, y, EYE_Z + .014), (.030, .014, .016), 'oro', HEAD_W)

def traje_elvus(b, q):
    rows = grow(JACKET[1:], .002, .002); rows[0] = (.90,) + rows[0][1:]
    trunk(b, q, rows, 'torso')
    zs = (1.535, 1.50, 1.41, 1.30, 1.20); half = lambda z: .003 + .062 * (z - 1.20) / .335
    strip(b, q, rows, lambda z: -half(z), half, 'piel', .010, zs)
    for s in (-1, 1):
        strip(b, q, rows, lambda z: s * half(z), lambda z: s * (half(z) + .020), 'oro', .014, zs)
        b.box((s * .098, -.030, 1.580), (.022, .150, .125), 'torso', {'Spine2': .6, 'Neck': .4}, rot(s * .38, 'Y'), .9)
        for i, z in enumerate((1.40, 1.32, 1.24, 1.16)): b.box(chest(rows, q, s * .112, z, .006), (.024, .014, .024), ('acento', 'raya')[i % 2], chest_w(z), rot(.785, 'Y'))
    long_sleeves(b, q, 'torso', 'oro', 1.12)
    w = {'Hips': .8, 'Spine': .2}
    band(b, q, [(.985, .210, .180, -.018), (1.065, .208, .182, -.022)], 'oro', w)
    f = -.02 - .181 * math.cos(math.pi / 10)
    b.box((0, f - .006, 1.025), (.110, .020, .100), 'hebilla', w); b.box((0, f - .018, 1.025), (.044, .014, .044), 'acento', w, rot(.785, 'Y'))

def piernas_campana(b, q):
    leg_tubes(b, q, 'piernas', TROUSERS[:4] + [(.28, .086, -.020, 'pierna'), (.050, .122, -.020, 'pierna')])
    for s, side in BOTH: b.box((s * .212, -.02, .16), (.012, .050, .14), 'oro', {side + 'Leg': 1.0}, rot(-s * .15, 'Y'))

def chaqueta_fredi(b, q):
    rows = grow(JACKET[1:], .006, .006); rows[0] = (.93,) + rows[0][1:]
    trunk(b, q, rows, 'torso')
    zs = (1.535, 1.50, 1.41, 1.26, 1.11, .95)
    strip(b, q, rows, lambda z: -.040, lambda z: .040, 'camisa', .010, zs)
    for s in (-1, 1): strip(b, q, rows, lambda z: s * .040, lambda z: s * .056, 'torso2', .015, zs)
    for z in (1.40, 1.30, 1.20, 1.10):
        for s in (-1, 1):
            patch(b, rows, [(s * .058, z - .012), (s * .118, z - .012), (s * .118, z + .012), (s * .058, z + .012)], 'torso2', .017)
            b.box(chest(rows, q, s * .062, z, .018), (.020, .014, .034), 'hebilla', chest_w(z))
    band(b, q, [(1.520, .098, .092, -.018), (1.585, .094, .090, -.022)], 'torso', {'Spine2': .5, 'Neck': .5}, True)
    band(b, q, [(.925, .212, .178, -.018), (.975, .210, .178, -.018)], 'torso2', {'Hips': 1.0})
    long_sleeves(b, q, 'torso', 'torso2', 1.08)

def piernas_fredi(b, q):
    piernas_pantalon(b, q)
    for s, side in BOTH:
        up, low = side + 'UpLeg', side + 'Leg'
        t = [(.90, .080, .004, {up: .6, 'Hips': .4}), (.72, .082, -.016, {up: 1.0}), (.565, .075, -.030, mix(up, low, .25)), (.49, .073, -.030, mix(up, low, .75)), (.28, .076, -.020, {low: 1.0}), (.08, .086, -.014, {low: 1.0})]
        pts, ws = [], []
        for z, r, y, w in t: pts += [(s * (.108 + r + .004), y - .018, z), (s * (.108 + r + .004), y + .018, z)]; ws += [w, w]
        b.plate(pts, [(2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2) for i in range(5)], 'acento', ws, (s, 0, 0))

def bigotazo(b, q):
    y = face_y(q, 1.69) - .018
    for s in (1, -1): b.box((s * .042, y, 1.684), (.092, .036, .046), 'pelo', HEAD_W, rot(.22 if s > 0 else math.pi - .22, 'Y'), .7)

BASE = dict(piel='EEBF98', nariz='DC9478', pelo='4A2F22', ojo='FCFAF2', pupila='1A161A', boca='70222A', sombrero='1F1D22', cinta='F6F3EC', torso='F6F3EC', torso2='1F2840', camisa='F6F3EC', acento='C8453A', piernas='26262C', media='F6F3EC', zapato='1E1B1E', suela='36261E', boton='151B2C', gafa='6E4A1E', bolso='96603A', bufanda='C9805F', bolso2='5E3A26', hebilla='E8CE94', raya='74B3DC', numero='1F2840', diente='FCFAF2', oro='D9A63E', guante='FCFAF2', baston='8A5A34')
P = pv.PIEZAS
def L(*names): return [cuerpo] + [P[n] if isinstance(n, str) else n for n in names]
CAMEOS = [
 ('Loe Misse', L('Ojos_Tranquilos', 'Cejas_Rectas', 'Nariz_Larga', 'Boca_Seria', barba_corta, 'Pelo_Corto', 'Coronilla_Pelo', futbol('10', True), piernas_futbol, 'Zapatos_Deportiva'), dict(pelo='6B3F27', zapato='E0A04F')),
 ('Cristino Rolando', L('Ojos_Tranquilos', 'Cejas_Enfadadas', 'Nariz_Chata', 'Boca_Sonrisa', pelo_cristino, futbol('7', False), piernas_futbol, 'Zapatos_Deportiva'), dict(piel='D69E70', nariz='C27A5C', pelo='241C1C', torso='C22F32', torso2='3F7A5A', piernas='3F7A5A', media='C22F32', numero='F6E3A0', zapato='8DB359')),
 ('Alberto Unapiedra', L('Ojos_Susto', 'Cejas_Pobladas', 'Nariz_Patata', 'Barba_Bigote', pelo_unapiedra, 'Torso_Jersey', 'Piernas_Pantalon', 'Zapatos_Zapato'), dict(piel='F0C4A2', nariz='E39A84', pelo='E4E0D6', torso='7A5A44', torso2='5E4434', acento='B4A386', piernas='5A5A62', zapato='4A2F22')),
 ('Salvador Dalé', L('Ojos_Susto', 'Cejas_Enfadadas', 'Nariz_Larga', 'Boca_Seria', bigote_dale, pelo_dale, 'Torso_Traje', 'Piernas_Pantalon', 'Zapatos_Zapato'), dict(piel='E7B999', nariz='D08A70', pelo='1C191B', torso='5A3A68', torso2='7A578A', acento='E0A04F', piernas='3A2A44')),
 ('Charlo Chaplón', L('Ojos_Susto', 'Cejas_Preocupadas', 'Nariz_Patata', 'Boca_Seria', bigotito, rizos, 'Pelo_Corto', 'Sombrero_Bombin', 'Torso_Traje', 'Piernas_Pantalon', 'Zapatos_Zapato', baston), dict(piel='F3D3B8', nariz='E0A68C', pelo='1C191B', sombrero='2A262C', cinta='5A5A62', torso='2F2E34', torso2='4A4A52', acento='6F6F76', piernas='807E84')),
 ('Maikel Yakson', L('Ojos_Tranquilos', 'Cejas_Rectas', 'Nariz_Chata', 'Boca_Seria', pelo_yakson, sombrero_yakson, americana, piernas_tobillo, guante, 'Zapatos_Zapato'), dict(piel='E3BD9D', nariz='D09A80', pelo='1C191B', torso='24222A', torso2='3A3842', piernas='24222A', zapato='121013', suela='121013')),
 ('Elvus Presli', L('Ojos_Tranquilos', 'Cejas_Rectas', 'Nariz_Chata', 'Boca_Morro', pelo_elvus, gafas_elvus, traje_elvus, piernas_campana, 'Zapatos_Zapato'), dict(piel='E7B08A', nariz='D08468', pelo='1E1A1D', torso='F4EFE2', piernas='F4EFE2', zapato='FCFAF2', raya='3E63A0', hebilla='F0CF7A')),
 ('Fredi Mercuriano', L('Ojos_Susto', 'Cejas_Rectas', 'Nariz_Larga', 'Boca_Sonrisa', bigotazo, 'Pelo_Corto', 'Coronilla_Pelo', chaqueta_fredi, piernas_fredi, 'Zapatos_Deportiva'), dict(piel='DBA67C', nariz='C58062', pelo='1A1719', torso='ECC32F', torso2='B8860F', piernas='F6F3EC', zapato='FCFAF2')),
]

rig = base.load('Peaton')
scene = bpy.context.scene
GAP = 1.05
for i, (name, parts, colors) in enumerate(CAMEOS):
    pal = {**BASE, **colors}
    img = bpy.data.images.new(name, COLUMNAS, 1)
    px = []
    for k in range(COLUMNAS):
        h = pal[CLAVES[k]] if k < len(CLAVES) else 'FF00FF'
        px += [int(h[j:j + 2], 16) / 255 for j in (0, 2, 4)] + [1.0]
    img.pixels = px; img.pack()
    mat = bpy.data.materials.new(name); mat.use_nodes = True
    N, K = mat.node_tree.nodes, mat.node_tree.links
    sh = next(n for n in N if n.type == 'BSDF_PRINCIPLED'); sh.inputs['Roughness'].default_value = .9
    tx = N.new('ShaderNodeTexImage'); tx.image, tx.interpolation = img, 'Closest'
    K.new(tx.outputs['Color'], sh.inputs['Base Color'])
    b = Builder()
    for p in parts: p(b, Q)
    o = b.mesh(name, rig)
    scene.frame_set(1 + (i * 7) % 30)
    g = bpy.context.evaluated_depsgraph_get()
    hips = rig.matrix_world @ rig.pose.bones['mixamorig:Hips'].head
    m = bpy.data.meshes.new_from_object(o.evaluated_get(g)); m.materials.clear(); m.materials.append(mat)
    c = bpy.data.objects.new('M' + str(i), m)
    c.matrix_world = Matrix.Translation(((i % 4) * GAP - hips.x, -hips.y + (i // 4) * 100, 0)) @ o.matrix_world
    scene.collection.objects.link(c); o.hide_render = True
    print('TRI', name, len(m.polygons))

world = bpy.data.worlds.new('W'); world.use_nodes = True
world.node_tree.nodes['Background'].inputs[0].default_value = (.42, .60, .85, 1); world.node_tree.nodes['Background'].inputs[1].default_value = .8
scene.world = world
sun = bpy.data.objects.new('Sol', bpy.data.lights.new('Sol', 'SUN')); sun.data.energy, sun.data.color, sun.rotation_euler = 3.0, (1, .93, .80), (.75, 0, -.45)
scene.collection.objects.link(sun)
bpy.ops.mesh.primitive_plane_add(size=600, location=(0, 0, -.01))
gm = bpy.data.materials.new('Suelo'); gm.use_nodes = True
next(n for n in gm.node_tree.nodes if n.type == 'BSDF_PRINCIPLED').inputs['Base Color'].default_value = (.42, .38, .32, 1)
bpy.context.object.data.materials.append(gm)
cam = bpy.data.objects.new('Cam', bpy.data.cameras.new('Cam')); scene.collection.objects.link(cam); scene.camera = cam
E = [e.identifier for e in scene.render.bl_rna.properties['engine'].enum_items]
scene.render.engine = next((e for e in ('BLENDER_EEVEE', 'BLENDER_EEVEE_NEXT') if e in E), 'CYCLES')
scene.view_settings.view_transform = 'Standard'
def shot(name, target, pos, lens, w=1600, h=900):
    scene.render.resolution_x, scene.render.resolution_y = w, h
    cam.data.lens = lens; cam.location = pos
    cam.rotation_euler = (Vector(target) - Vector(pos)).to_track_quat('-Z', 'Y').to_euler()
    scene.render.filepath = OUTDIR + name + '.png'; bpy.ops.render.render(write_still=True)
mid = 1.5 * GAP
for r in (0, 1):
    y = r * 100
    for k in range(8): bpy.data.objects['M%d' % k].hide_render = k // 4 != r
    shot(f'cuerpo_{r + 1}', (mid, y, 1.02), (mid + .3, y - 7.4, 1.65), 56)
    shot(f'cara_{r + 1}', (mid, y, 1.72), (mid + .2, y - 6.5, 1.85), 58, 1600, 560)
for k in range(8): bpy.data.objects['M%d' % k].hide_render = k > 1
shot('espalda', (.5 * GAP, 0, 1.05), (.5 * GAP - .3, 5.5, 1.7), 60, 1000, 900)
