"""Piezas nuevas para los cameos (encima de las de cameos.py)."""
W2N = {'Spine2': .5, 'Neck': .5}
HIP = {'Hips': 1.0}

SEG = {'0': 'abcdef', '1': 'bc', '2': 'abged', '3': 'abgcd', '4': 'fgbc', '5': 'afgcd', '6': 'afgedc', '8': 'abcdefg', '9': 'abcdfg'}
def digito(b, rows, d, cx, cz, w, h, t, behind):
    if d in '107': return digit(b, rows, d, cx, cz, w, h, t, behind)
    m = -1 if not behind else 1
    a, k = w / 2, h / 2; e = t / 2
    B = {'a': (-a, k - t, a, k), 'b': (a - t, -e, a, k), 'c': (a - t, -k, a, e), 'd': (-a, -k, a, -k + t), 'e': (-a, -k, -a + t, e), 'f': (-a, -e, -a + t, k), 'g': (-a, -e, a, e)}
    for i, s in enumerate(SEG[d]):
        x0, z0, x1, z1 = B[s]
        patch(b, rows, [(cx - m * x, cz + z) for x, z in ((x0, z0), (x1, z0), (x1, z1), (x0, z1))], 'numero', .012 + i * .0004, behind)

def dorsal(b, rows, numero):
    for behind, cz, h, w, t in ((False, 1.25, .15, .062, .019), (True, 1.27, .24, .095, .029)):
        n = len(numero)
        for k, d in enumerate(numero):
            off = (k - (n - 1) / 2) * w * 1.12
            digito(b, rows, d, off if not behind else -off, cz, w if n > 1 else w * 1.35, h, t, behind)

def brazos(b, color='piel', fat=1.0):
    for s, side in BOTH:
        sh, arm, fore = side + 'Shoulder', side + 'Arm', side + 'ForeArm'
        b.tube([((s * x, -.018, z), Y * r * fat, Z * r * fat, w) for x, r, z, w in ((.150, .062, 1.440, {sh: .5, 'Spine2': .5}), (.215, .068, 1.446, mix(sh, arm, .7)), (.330, .058, 1.449, {arm: 1.0}), (.453, .048, 1.449, mix(arm, fore, .5)), (.560, .051, 1.449, {fore: 1.0}), (.715, .040, 1.449, {fore: 1.0}))], color, 7)

def cuello(b): band(b, 2, [(1.525, .084, .080, -.014), (1.562, .078, .076, -.016)], 'torso2', {'Spine2': .6, 'Neck': .4}, True)

def camiseta(numero='', modo=None, mangas='corta'):
    """modo: None, 'v' (rayas verticales), 'm' (dos mitades), 'h' (franja al pecho)."""
    def build(b, q):
        rows = SHIRT_ROWS
        f = {'v': lambda r, i: 'raya' if i % 2 == 0 else 'torso', 'm': lambda r, i: 'raya' if i in (8, 9, 0, 1, 2) else 'torso'}.get(modo, 'torso')
        trunk(b, q, rows, f)
        if modo == 'h':
            band(b, q, [(z, profile(rows, z)[1] + .006, profile(rows, z)[2] + .006, profile(rows, z)[3]) for z in (1.355, 1.42)], 'raya')
        if mangas == 'larga': long_sleeves(b, q, 'torso', 'torso2')
        elif mangas == 'sin':
            brazos(b)
            for s, side in BOTH: b.tube([((s * x, -.018, 1.442), Y * r, Z * r, {side + 'Shoulder': .6, 'Spine2': .4}) for x, r in ((.150, .074), (.186, .076))], 'torso2', 7)
        else:
            short_sleeves(b, q, 'torso')
            for s, side in BOTH: b.tube([((s * x, -.018, 1.449), Y * .073, Z * .073, {side + 'Arm': 1.0}) for x in (.375, .404)], 'torso2', 7)
        cuello(b); dorsal(b, rows, numero)
    return build

def torso_desnudo(b, q):
    rows = [(.93, .180, .150, -.016, HIP), (1.02, .176, .152, -.020, {'Hips': .8, 'Spine': .2})] + SHIRT[2:]
    trunk(b, q, rows, 'piel'); brazos(b, 'piel', 1.18)
    for s in (-1, 1): b.box(chest(rows, q, s * .062, 1.375, -.006), (.112, .030, .090), 'piel', chest_w(1.37), rot(s * .10, 'Y'))
    patch(b, rows, [(-.004, 1.10), (.004, 1.10), (.004, 1.31), (-.004, 1.31)], 'nariz', .006)

def guantes_boxeo(b, q):
    for s, side in BOTH:
        h = {side + 'Hand': 1.0}
        b.ball((s * .815, -.022, 1.445), .098, 'guante', h, 8, 6, (1.2, .95, .9)); b.ball((s * .775, -.105, 1.445), .044, 'guante', h, 6, 4)
        b.tube([((s * x, -.018, 1.447), Y * .062, Z * .062, h) for x in (.665, .735)], 'camisa', 8)

def guantes(b, q):
    for s, side in BOTH:
        h, f = side + 'Hand', side + 'HandMiddle1'
        b.tube([((s * x, -.018, 1.445), Y * w, Z * t, bo) for x, w, t, bo in ((.665, .062, .060, {h: 1.0}), (.770, .068, .048, {h: 1.0}), (.850, .074, .048, mix(h, f, .5)), (.932, .064, .034, {f: 1.0}))], 'guante', 6)
        b.box((s * .795, -.096, 1.440), (.094, .046, .050), 'guante', {h: 1.0}, rot(-.9, 'Z') if s > 0 else rot(math.pi + .9, 'Z'), .7)

def mono(franja='centro', cinturon=False):
    """Mono de una pieza: carreras, kung-fu, chándal, espacio."""
    def build(b, q):
        rows = [(.86, .208, .172, -.014, None)] + grow(JACKET[1:], .002, .002)
        trunk(b, q, rows, 'torso'); long_sleeves(b, q, 'torso', 'torso2'); leg_tubes(b, q, 'torso', TROUSERS)
        if franja == 'centro':
            strip(b, q, rows, lambda z: -.012, lambda z: .012, 'torso2', .010, (1.52, 1.41, 1.26, 1.11, .92))
            for s in (-1, 1): patch(b, rows, [(s * .05, 1.33), (s * .13, 1.33), (s * .13, 1.385), (s * .05, 1.385)], 'raya', .012)
            band(b, q, [(z, profile(rows, z)[1] + .006, profile(rows, z)[2] + .006, profile(rows, z)[3]) for z in (1.17, 1.22)], 'raya')
        for s, side in BOTH if franja in ('lados', 'centro') else ():
            up, low, arm, fore = side + 'UpLeg', side + 'Leg', side + 'Arm', side + 'ForeArm'
            t = [(.90, .080, .004, {up: .6, 'Hips': .4}), (.72, .082, -.016, {up: 1.0}), (.565, .075, -.030, mix(up, low, .25)), (.49, .073, -.030, mix(up, low, .75)), (.28, .076, -.020, {low: 1.0}), (.08, .086, -.014, {low: 1.0})]
            pts, ws = [], []
            for z, r, y, w in t: pts += [(s * (.108 + r + .004), y - .028, z), (s * (.108 + r + .004), y + .028, z)]; ws += [w, w]
            b.plate(pts, [(2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2) for i in range(5)], 'raya', ws, (s, 0, 0))
            b.plate([(s * x, y, z) for x, z in ((.22, 1.527), (.33, 1.517), (.45, 1.510), (.68, 1.517)) for y in (-.044, .008)], [(2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2) for i in range(3)], 'raya', [w for w in (mix(side + 'Shoulder', arm, .7), {arm: 1.0}, mix(arm, fore, .5), {fore: 1.0}) for _ in (0, 1)], (0, 0, 1))
            if franja == 'lados':
                f = [(s * .150, z) for z in (.95, 1.11, 1.26, 1.40)]
                for (x, z), (_, z1) in zip(f, f[1:]): patch(b, rows, [(x - .014, z), (x + .014, z), (x + .014, z1), (x - .014, z1)], 'raya', .012)
        if cinturon: belt(b, q, 1.02, .212, .182, -.020)
        band(b, q, [(1.520, .096, .090, -.018), (1.575, .090, .086, -.022)], 'torso2', W2N, True)
    return build

def espacial(b, q):
    mono(None)(b, q)
    rows = grow(JACKET[1:], .002, .002)
    b.box(chest(rows, q, 0, 1.27, .030), (.170, .070, .120), 'torso2', chest_w(1.27))
    for i, x in enumerate((-.05, 0, .05)): b.box(chest(rows, q, x, 1.29, .072), (.026, .014, .026), ('acento', 'raya', 'oro')[i], chest_w(1.27))
    b.box((0, .195, 1.28), (.300, .150, .420), 'torso2', {'Spine1': .5, 'Spine2': .5})
    for s, side in BOTH:
        b.tube([((s * x, -.018, 1.449), Y * .074, Z * .074, {side + 'Arm': 1.0}) for x in (.33, .37)], 'acento', 7)
        b.tube([((s * .108, -.02, z), X * .090, Y * .096, {side + 'Leg': 1.0}) for z in (.22, .27)], 'acento', 7)
    band(b, q, [(1.545, .175, .170, -.030), (1.590, .180, .175, -.030)], 'torso2', {'Neck': .3, 'Head': .7})
    rows = [(1.585, .205, .205, -.030), (1.70, .232, .228, -.030), (1.86, .232, .228, -.030), (1.98, .195, .195, -.030)]
    shell(b, q, rows, -40, 220, 'torso', 0, .90, 11)
    cap(b, q, [(1.975, .197, .197, -.030), (2.05, .135, .135, -.030), (2.075, .050, .050, -.030)], 'torso', 0)

def falda(largo=.56, ancho=.29, mangas='corta', escote=False, cinto=True):
    if largo < .30: ancho = max(ancho, .31)     # Hasta los pies hace falta vuelo para dar el paso.
    def build(b, q):
        trunk(b, q, BODICE, 'torso'); skirt(b, q, 'torso', largo, ancho, 'torso2')
        if cinto: band(b, q, [(1.035, .184, .162, -.022), (1.085, .182, .160, -.022)], 'acento', {'Hips': .7, 'Spine': .3})
        {'corta': lambda: short_sleeves(b, q, 'torso', .30), 'larga': lambda: long_sleeves(b, q, 'torso', 'torso2'), 'sin': lambda: brazos(b)}[mangas]()
        if escote: patch(b, BODICE, [(-.060, 1.50), (0, 1.43), (.060, 1.50), (.040, 1.535), (-.040, 1.535)], 'piel', .010)
        else: cuello(b)
    build.larga = largo < .40
    return build

def volantes(b, q):
    for z, w in ((.30, .335), (.44, .305), (.58, .275)): band(b, q, [(z - .05, w + .035, w + .015, -.016), (z + .03, w, w * .92, -.016)], 'camisa' if z == .44 else 'acento', skirt_w(.15))
    for s, side in BOTH: b.tube([((s * x, -.018, 1.449), Y * r, Z * r, {side + 'Arm': 1.0}) for x, r in ((.27, .075), (.33, .115))], 'acento', 8)

def lunares(b, q):
    for x, z in ((-.09, 1.40), (.09, 1.40), (0, 1.36), (-.06, 1.27), (.06, 1.27), (0, 1.17)): b.box(chest(BODICE, q, x, z, .006), (.026, .010, .026), 'camisa', chest_w(z), rot(.785, 'Y'))

def tunica(b, q):
    """Toga romana: túnica larga y banda cruzada."""
    rows = [(.22, .285, .285, -.018, skirt_w(.12)), (.60, .250, .250, -.018, skirt_w(.25)), (.90, .212, .180, -.018, skirt_w(.65))] + grow(JACKET[2:], .004, .004)
    trunk(b, q, rows, 'torso'); short_sleeves(b, q, 'torso', .36)
    band(b, q, [(.222, .291, .291, -.018), (.262, .288, .288, -.018)], 'acento', skirt_w(.12))
    for f, m in ((False, 1), (True, 1)): 
        for i in range(5):
            x0, z0 = .125 - i * .052, 1.475 - i * .10
            patch(b, rows, [(x0, z0 - .03), (x0 - .052, z0 - .13), (x0 - .052, z0 - .04), (x0, z0 + .06)], 'acento', .014, f)
tunica.larga = True

def abrigo_largo(b, q):
    """El abrigo del ropero con más vuelo abajo: la pierna no lo atraviesa al dar el paso."""
    first = len(b.verts)
    torso_abrigo(b, q)
    for v in b.verts[first:]:
        if abs(v.x) < .32 and v.z < .98:
            k = min(1, (.98 - v.z) / .40); v.x *= 1 + .10 * k; v.y = -.018 + (v.y + .018) * (1 + .30 * k)

def casaca(charreteras=False, chorrera=True):
    """Casaca de época: abierta sobre el chaleco, con faldones."""
    def build(b, q):
        rows = [(.60, .262, .262, -.024, skirt_w(.12)), (.75, .240, .226, -.022, skirt_w(.25)), (.92, .216, .188, -.018, skirt_w(.6))] + grow(JACKET[2:], .006, .006)
        trunk(b, q, rows, 'torso'); long_sleeves(b, q, 'torso', 'camisa', 1.05)
        zs = (1.50, 1.41, 1.26, 1.11, .93, .78)
        strip(b, q, rows, lambda z: -.052, lambda z: .052, 'raya', .010, zs[:5])
        for s in (-1, 1):
            strip(b, q, rows, lambda z: s * .052, lambda z: s * .074, 'oro', .015, zs)
            for z in (1.38, 1.27, 1.16, 1.05): b.box(chest(rows, q, s * .092, z, .008), (.022, .014, .022), 'oro', chest_w(z))
        for z in (1.33, 1.22, 1.11): b.box(chest(rows, q, 0, z, .014), (.016, .012, .016), 'boton', chest_w(z))
        band(b, q, [(1.515, .098, .092, -.018), (1.575, .092, .088, -.022)], 'torso', W2N, True)
        if chorrera:
            for i, (z, w) in enumerate(((1.505, .090), (1.460, .080), (1.415, .060))): b.box(chest(rows, q, 0, z, .022), (w, .030, .042), 'camisa', {'Spine2': 1.0}, rot((-1) ** i * .12, 'Y'))
        if charreteras:
            for s, side in BOTH: b.tube([((s * .205, -.018, z), X * r, Y * r, {side + 'Shoulder': 1.0}) for z, r in ((1.490, .088), (1.515, .084), (1.530, .060))], 'oro', 8)
    return build

def gorguera(b, q):
    n = 20; pts = []
    for z, r in ((1.525, .085), (1.545, 0), (1.580, 0), (1.590, .080)):
        for i in range(n):
            a = 2 * math.pi * i / n; k = r or (.200 if i % 2 else .168)
            pts.append((math.cos(a) * k, -.030 + math.sin(a) * k, z + (.010 if i % 2 and not r else 0)))
    b.piece(pts, [{'Spine2': .4, 'Neck': .6}] * len(pts), [(r * n + i, r * n + (i + 1) % n, (r + 1) * n + (i + 1) % n, (r + 1) * n + i) for r in range(3) for i in range(n)] + [tuple(range(n)), tuple(range(3 * n, 4 * n))], ['camisa'] * (3 * n + 2))

def pajarita(b, q):
    for s in (1, -1): b.box((s * .036, -.128, 1.508), (.066, .024, .050), 'acento', {'Spine2': 1.0}, rot(0 if s < 0 else math.pi, 'Y'), .5)
    b.box((0, -.132, 1.508), (.022, .028, .024), 'acento', {'Spine2': 1.0})

def traje_pajarita(b, q):
    rows = JACKET; trunk(b, q, rows, 'torso'); suit_front(b, q, rows, False); buttons(b, q, rows, (1.10, .99)); collar(b, q); long_sleeves(b, q, 'torso', 'camisa'); pajarita(b, q)

def medalla(b, q):
    for s in (-1, 1): strip(b, q, SCARF_CHEST, lambda z: s * (.075 * (z - 1.24) / .26) - .009, lambda z: s * (.075 * (z - 1.24) / .26) + .009, 'acento', .020, (1.50, 1.41, 1.25))
    p = chest(SCARF_CHEST, q, 0, 1.215, .030); b.tube([(p, X * .042, Z * .042, chest_w(1.2)), (p + Vector((0, .014, 0)), X * .042, Z * .042, chest_w(1.2))], 'oro', 10)

def collar_oro(b, q): band(b, q, [(1.455, .195, .135, -.012), (1.520, .120, .100, -.014)], 'oro', {'Spine2': 1.0}); band(b, q, [(1.440, .206, .142, -.012), (1.458, .196, .137, -.012)], 'raya', {'Spine2': 1.0})
def perlas(b, q):
    for i in range(9):
        a = math.radians(205 + i * 16.25); b.ball((math.cos(a) * .118, -.016 + math.sin(a) * .120, 1.505 - .012 * math.sin(math.radians(i * 22.5))), .015, 'camisa', {'Spine2': 1.0}, 5, 3)

# ---- Pelo
def rizado(bajo=1.62, bola=.052, arriba=True, paso=.082):
    def build(b, q):
        pelo_corto(b, q); coronilla_pelo(b, q)
        z, k = bajo, 0
        while z < 1.90:
            r = .165 - max(0, z - 1.80) * .25; n = 9
            for i in range(n):
                a = math.radians(-22 + 224 * (i + .5 * (k % 2)) / (n - .5)); b.ball((math.cos(a) * r, -.024 + math.sin(a) * r, z), bola * (1.08 if i % 2 else .94), 'pelo', HEAD_W, 5, 3)
            z += paso; k += 1
        for i in range(9 if arriba else 0): a = math.radians(i * 40); b.ball((math.cos(a) * .105, -.030 + math.sin(a) * .110, 1.955), bola * 1.05, 'pelo', HEAD_W, 5, 3)
        if arriba: b.ball((0, -.03, 2.0), .070, 'pelo', HEAD_W, 6, 4)
    return build

def mechones(n=11, largo=.45, r=.020, cols=('pelo',), a0=-20, a1=200, arriba=True):
    """Rastas o trenzas que cuelgan."""
    def build(b, q):
        pelo_corto(b, q)
        if arriba: coronilla_pelo(b, q)
        for i in range(n):
            a = math.radians(a0 + (a1 - a0) * i / max(1, n - 1)); c, s = math.cos(a), math.sin(a)
            L_ = largo * (1 if i % 2 else .88)
            wire(b, [(c * .125, -.026 + s * .13, 1.90), (c * .176, -.022 + s * .172, 1.80), (c * .190, -.010 + s * .175, 1.80 - L_ * .55), (c * .186, s * .170, 1.80 - L_)], (r, r, r, r * .5), cols[i % len(cols)], HEAD_W, 5)
    return build

def trenzas_dos(b, q):
    pelo_corto(b, q); coronilla_pelo(b, q)
    for s in (1, -1):
        for k in range(6): b.ball((s * (.150 + .008 * k), -.075 - .010 * k, 1.70 - k * .062), .036 - k * .002, 'pelo', HEAD_W, 5, 3)
        b.box((s * .196, -.130, 1.345), (.040, .040, .024), 'acento', HEAD_W)

def colmena(b, q):
    pelo_melena(b, q)
    b.tube([((0, y, z), X * r, Y * r, HEAD_W) for y, z, r in ((-.02, 1.87, .152), (.0, 1.97, .172), (.015, 2.08, .155), (.02, 2.17, .105), (.02, 2.21, .045))], 'pelo', 10)

def peluca(larga=False):
    def build(b, q):
        shell(b, q, [(1.66, .170, .160, -.024), (1.79, .168, .164, -.028), (1.885, .146, .150, -.024)], -12, 192, 'pelo', .02); cap(b, q, [(z + .012, rx + .016, ry + .018, cy) for z, rx, ry, cy in TOP], tilt=.05)
        for s in (1, -1):
            for k, z in enumerate((1.82, 1.745, 1.67) if not larga else (1.86, 1.77, 1.68, 1.59, 1.50, 1.41)):
                x = .172 + (.012 * k if larga else 0)
                b.tube([((s * x, y, z), X * .040, Z * .040, HEAD_W) for y in (-.095, .060)], 'pelo', 7)
        if larga: shell(b, q, [(1.38, .205, .165, .000), (1.60, .195, .170, -.010), (1.76, .172, .166, -.028)], 10, 170, 'pelo', 0, .84, 7)
        else:
            wire(b, [(0, .135, 1.72), (0, .185, 1.62), (0, .180, 1.45)], (.040, .036, .012), 'pelo', HEAD_W); b.box((0, .160, 1.70), (.130, .030, .050), 'pupila', HEAD_W)
    return build

def pelo_puas(n=3, largo=.12, d=.06):
    """Pelo alborotado hacia fuera, más corto que el de Unapiedra."""
    def build(b, q):
        pelo_corto(b, q); coronilla_pelo(b, q); k = 0
        for el, count, a0, a1 in ((-.05, 6, -15, 195), (.45, 7, -25, 205), (.95, 6, -50, 230)):
            for i in range(count):
                a = math.radians(a0 + (a1 - a0) * i / (count - 1)); e = el + (.12 if k % 2 else -.06); k += 1
                v = Vector((math.cos(a) * math.cos(e), math.sin(a) * math.cos(e), math.sin(e)))
                b.box(Vector((0, -.028, 1.86)) + v * .148, (largo + .025 * (k % 3), d + .03, d), 'pelo', HEAD_W, X.rotation_difference(v).to_matrix(), .35)
    return build

def tupe(alto=.10, x=0.0):
    """Tupé o pelo peinado hacia atrás con volumen."""
    def build(b, q):
        pelo_corto(b, q); cap(b, q, [(z + .010, rx + .004, ry + .006, cy + .010) for z, rx, ry, cy in TOP], tilt=.05)
        for i, xx in enumerate((-.085, -.045, 0, .045, .085)):
            v = Vector((.18 * (xx / .085) + x, .25, 1)).normalized(); h = alto * (1.25 - abs(xx) * 4)
            b.box(Vector((xx, -.112, 1.925)) + v * h * .4, (h + .04, .062, .060), 'pelo', HEAD_W, X.rotation_difference(v).to_matrix(), .6)
    return build

def melena_atras(b, q):
    """Media melena peinada hacia atrás."""
    shell(b, q, [(1.50, .160, .140, .010), (1.62, .172, .160, -.010), (1.76, .166, .162, -.026), (1.885, .140, .144, -.022)], -8, 188, 'pelo', .05, .84, 9); cap(b, q, TOP, tilt=.05)
def melena_calva(b, q):
    shell(b, q, [(1.50, .176, .150, .000), (1.62, .184, .166, -.014), (1.78, .172, .164, -.028), (1.90, .134, .140, -.020)], -16, 196, 'pelo', .02, .84, 9)
def melena_ondas(b, q):
    pelo_melena(b, q); coronilla_pelo(b, q)
    for i in range(10):
        a = math.radians(-26 + 232 * i / 9); b.ball((math.cos(a) * .188, -.004 + math.sin(a) * .160, 1.49 - .03 * (i % 2)), .052, 'pelo', HEAD_W, 5, 3)
    for s in (1, -1): b.ball((s * .172, -.05, 1.62), .050, 'pelo', HEAD_W, 5, 3); b.ball((s * .172, -.04, 1.76), .044, 'pelo', HEAD_W, 5, 3)
def flequillo_lado(b, q):
    wire(b, [(.085, -.120, 1.945), (.020, -.172, 1.925), (-.060, -.172, 1.895), (-.125, -.120, 1.850)], (.030, .038, .034, .014), 'pelo', HEAD_W, 6)
def cinta_pelo(b, q): b.tube([((0, -.027, z), X * r, Y * r * 1.03, HEAD_W) for z, r in ((1.862, .158), (1.902, .150))], 'banda', 12, half=False)
def coleta_atras(b, q):
    wire(b, [(0, .110, 1.84), (0, .185, 1.80), (0, .195, 1.66), (0, .180, 1.52)], (.034, .052, .046, .012), 'pelo', HEAD_W)
def tatuaje_rayo(b, q):
    y = face_y(q, 1.80)
    for x, z, h, a, dy in ((.078, 1.895, .085, .55, -.012), (.082, 1.722, .100, .45, -.004), (.055, 1.660, .080, -.35, .004)): b.box((x, y + dy, z), (.040, .030, h), 'acento', HEAD_W, rot(a, 'Y'))
    b.box((.060, y - .068, 1.862), (.036, .014, .050), 'acento', HEAD_W, rot(.5, 'Y'))

# ---- Barbas, cejas y bocas
def barba_larga(fin=1.30):
    def build(b, q):
        barba_poblada(b, q)
        b.tube([((0, y, z), X * rx, Y * ry, HEAD_W) for y, z, rx, ry in ((-.120, 1.600, .120, .078), (-.150, 1.530, .112, .066), (-.180, (1.53 + fin) / 2, .078, .046), (-.182, fin, .016, .014))], 'pelo', 8)
    return build
def patillas(b, q):
    for s in (1, -1): b.box((s * .143, -.080, 1.715), (.026, .070, .150), 'pelo', HEAD_W, rot(-s * .06, 'Y'))
def bigote_fino(b, q):
    for s in (1, -1): b.box((s * .034, face_y(q, 1.685) - .010, 1.678), (.070, .020, .014), 'pelo', HEAD_W, rot(.12 if s > 0 else math.pi - .12, 'Y'), .5)
def uniceja(b, q): b.box((0, face_y(q, 1.87) - .036, 1.866), (.060, .024, .020), 'pelo', HEAD_W)
def morrazos(b, q):
    y = face_y(q, 1.63)
    b.ball((0, y - .010, 1.645), .050, 'boca', HEAD_W, 8, 4, (1.25, .6, .42)); b.ball((0, y - .012, 1.612), .050, 'boca', HEAD_W, 8, 4, (1.1, .65, .48))
def labios(b, q): b.ball((0, face_y(q, 1.632) - .004, 1.632), .036, 'boca', HEAD_W, 7, 4, (1.05, .5, .55))
def sonrisa_grande(b, q):
    y = face_y(q, 1.635) - .012
    b.plate([(-.070, y + .012, 1.660), (.070, y + .012, 1.660), (.044, y, 1.612), (0, y, 1.598), (-.044, y, 1.612)], [(0, 1, 2, 3, 4)], 'boca', [HEAD_W] * 5)
    b.plate([(-.058, y + .004, 1.658), (.058, y + .004, 1.658), (.044, y - .005, 1.628), (-.044, y - .005, 1.628)], [(0, 1, 2, 3)], 'ojo', [HEAD_W] * 4)
def aros(b, q):
    for s in (1, -1): b.tube([(Vector((s * .172, -.030, 1.69)) + Vector((dx, 0, 0)), Y * r, Z * r, HEAD_W) for dx, r in ((0, .024), (0, .036), (.010, .036), (.010, .024))], 'oro', 8, (False, False))

# ---- Sombreros y cosas en la cabeza
def bicornio(b, q):
    b.tube([((x, -.030, 1.905 + h * .8), Y * w, Z * h, HEAD_W) for x, w, h in ((-.300, .020, .022), (-.200, .100, .070), (-.080, .165, .125), (.080, .165, .125), (.200, .100, .070), (.300, .020, .022))], 'sombrero', 8)
    b.box((0, -.205, 1.985), (.060, .020, .070), 'acento', HEAD_W); b.box((0, -.212, 1.985), (.030, .020, .036), 'camisa', HEAD_W)
def tricornio(b, q):
    ring, _ = ring_maker((0, -.028, 1.890))
    c = Vector((0, -.028, 1.890))
    def tri(z, r): return (c + Z * z, Matrix.Rotation(-math.pi / 2, 3, 'Z') @ Vector((r, 0, 0)), Matrix.Rotation(-math.pi / 2, 3, 'Z') @ Vector((0, r, 0)), HEAD_W)
    b.tube([ring(0, .140), ring(.002, .205), ring(.020, .205), ring(.024, .140)], 'sombrero', 12); b.tube([ring(.015, .146), ring(.090, .130), ring(.125, .070)], 'sombrero', 10)
    for k in range(3):
        a = -math.pi / 2 + math.pi / 3 + k * 2 * math.pi / 3
        p = c + Vector((math.cos(a) * .165, math.sin(a) * .172, .055)); m = rot(a - math.pi / 2, 'Z') @ rot(-.25, 'X')
        b.box(p, (.330, .024, .105), 'sombrero', HEAD_W, m); b.box(p + Z * .052, (.300, .030, .016), 'cinta', HEAD_W, m)
def corona(b, q):
    ring, at = ring_maker((0, -.026, 1.893), .05, 0)
    b.tube([ring(0, .148), ring(.055, .152), ring(.055, .138), ring(0, .136)], 'oro', 12)
    for i in range(8):
        a = i * math.pi / 4; b.box(at(math.cos(a) * .146, math.sin(a) * .152, .085), (.075, .040, .020), 'oro', HEAD_W, rot(a + math.pi / 2, 'Z') @ rot(-math.pi / 2, 'Y'), .15); b.ball(at(math.cos(a) * .148, math.sin(a) * .155, .130), .013, 'acento', HEAD_W, 5, 3)
def laurel(b, q):
    for i in range(16):
        a = math.radians(-60 + i * 20); 
        if 235 < (math.degrees(a) % 360) < 305: continue
        b.box((math.cos(a) * .158, -.026 + math.sin(a) * .162, 1.900 + .016 * (i % 2)), (.070, .014, .034), 'banda', HEAD_W, rot(a + math.pi / 2, 'Z') @ rot(-.5, 'Y'), .3)
def diadema(b, q):
    b.tube([((0, -.027, z), X * r, Y * r * 1.04, HEAD_W) for z, r in ((1.895, .162), (1.925, .154))], 'oro', 12, half=False)
    wire(b, [(0, -.196, 1.905), (0, -.215, 1.945), (0, -.200, 1.985), (0, -.225, 2.005)], (.014, .013, .016, .006), 'oro', HEAD_W, 5)
def flores(b, q):
    for x, y, z, r in ((-.105, -.045, 1.985, .052), (-.045, -.065, 2.030, .058), (.030, -.065, 2.030, .056), (.095, -.045, 1.985, .050)):
        b.ball((x, y, z), r, 'flor', HEAD_W, 6, 4); b.ball((x, y - r * .8, z + .008), r * .42, 'oro', HEAD_W, 5, 3)
def flor_lado(b, q): b.ball((.135, -.060, 1.900), .056, 'flor', HEAD_W, 6, 4); b.ball((.150, -.105, 1.905), .022, 'oro', HEAD_W, 5, 3)
def gorro_pieles(b, q):
    ring, at = ring_maker((0, -.026, 1.872)); b.tube([ring(0, .160), ring(.012, .196), ring(.060, .196), ring(.074, .150)], 'bufanda', 10)
    b.tube([ring(.060, .150), ring(.130, .112), ring(.200, .030)], 'sombrero', 10); b.ball(at(0, 0, .215), .024, 'oro', HEAD_W, 5, 3)
def gorra_plana(b, q):
    ring, _ = ring_maker((0, -.024, 1.892), .10, -.03); b.tube([ring(0, .150), ring(.030, .222, .215), ring(.066, .215, .208), ring(.112, .120), ring(.122, .040)], 'sombrero', 12); wire(b, [(.12, .02, 1.98), (.20, .09, 2.03), (.26, .17, 1.98)], (.016, .030, .008), 'camisa', HEAD_W, 5)
def gorra_ciclista(b, q):
    ring, at = ring_maker((0, -.026, 1.880)); b.tube([ring(0, .152), ring(.050, .150), ring(.095, .110), ring(.110, .040)], 'sombrero', 12)
    b.box((0, -.200, 1.895), (.150, .085, .012), 'cinta', HEAD_W, rot(-.35, 'X'))

# ---- Gafas
def gafas_grandes(b, q):
    y = face_y(q, EYE_Z) - .078
    for s in (1, -1):
        c = Vector((s * .072, y, EYE_Z)); b.tube([(c, X * .070, Z * .070, HEAD_W), (c + Y * .014, X * .070, Z * .070, HEAD_W)], 'oro', 10); b.tube([(c - Y * .006, X * .052, Z * .052, HEAD_W), (c + Y * .004, X * .052, Z * .052, HEAD_W)], 'gafa', 10)
        b.box((s * .148, (y - .03) / 2, EYE_Z), (.014, abs(y + .03), .020), 'oro', HEAD_W, rot(-s * .22, 'Z'))

# ---- En la mano o a la espalda
MD = {'RightHand': 1.0}
def raqueta(b, q):
    y, z = -.055, 1.445; wire(b, [(-.74, y, z), (-1.02, y, z)], (.019, .015), 'pupila', MD)
    ov = [(-1.18 + math.cos(a) * .165, y, z + math.sin(a) * .125) for a in [2 * math.pi * i / 14 for i in range(14)]]
    for p, r in zip(ov, ov[1:] + ov[:1]): wire(b, [p, r], (.013, .013), 'acento', MD, 5)
    for k in (-.07, 0, .07): b.box((-1.18, y, z + k), (.29 - abs(k), .004, .005), 'camisa', MD); b.box((-1.18 + k * 1.3, y, z), (.005, .004, .23 - abs(k) * .5), 'camisa', MD)
def palo_golf(b, q): wire(b, [(-.72, -.055, 1.445), (-1.50, -.14, 1.60)], (.014, .010), 'suela', MD, 5); b.box((-1.50, -.19, 1.60), (.035, .110, .055), 'gafa', MD)
def micro(b, q): wire(b, [(-.855, .06, 1.43), (-.855, -.14, 1.43)], (.015, .020), 'pupila', MD, 6); b.ball((-.855, -.170, 1.43), .038, 'gafa', MD, 7, 5)
def pincel(b, q): wire(b, [(-.855, .10, 1.43), (-.855, -.18, 1.43)], (.007, .011), 'baston', MD, 5); wire(b, [(-.855, -.18, 1.43), (-.855, -.245, 1.43)], (.017, .004), 'acento', MD, 5)
def pluma(b, q): wire(b, [(-.855, -.10, 1.43), (-.855, .02, 1.43), (-.855, .16, 1.40)], (.005, .024, .006), 'camisa', MD, 4)
def batuta(b, q): wire(b, [(-.80, -.04, 1.43), (-.88, -.34, 1.40)], (.010, .005), 'camisa', MD, 5)
def guitarra(b, q):
    w = {'Spine1': .5, 'Spine2': .5}; c = Vector((.02, .225, 1.12)); m = rot(.55, 'Y')
    for dz, r in ((-.09, .165), (.10, .125)): p = c + m @ Vector((0, 0, dz)); b.tube([(p - Y * .032, m @ (X * r), m @ (Z * r), w), (p + Y * .032, m @ (X * r), m @ (Z * r), w)], 'bolso', 10)
    b.box(c + m @ Vector((0, 0, .47)), (.046, .034, .56), 'suela', w, m); b.box(c + m @ Vector((0, 0, .79)), (.074, .034, .120), 'bolso2', w, m); p = c + m @ Vector((0, .036, .02)); b.tube([(p, X * .045, Z * .045, w), (p + Y * .004, X * .045, Z * .045, w)], 'pupila', 8)
    for f in (False,): 
        for i in range(5): x0, z0 = -.12 + i * .052, 1.44 - i * .085; patch(b, SCARF_CHEST, [(x0, z0 - .02), (x0 + .052, z0 - .105), (x0 + .052, z0 - .065), (x0, z0 + .02)], 'bolso2', .020)
def matraz(b, q): b.tube([((-.855, y, 1.43), X * r, Z * r, MD) for y, r in ((-.05, .016), (-.12, .016), (-.20, .055), (-.225, .055))], 'raya', 7)
def bombilla(b, q): b.tube([((-.855, y, 1.43), X * .020, Z * .020, MD) for y in (-.05, -.09)], 'gafa', 6); b.ball((-.855, -.145, 1.43), .055, 'hebilla', MD, 7, 5)
def pecas(b, q): 
    for x, z in ((-.095, 1.70), (.095, 1.70)): b.box((x, face_y(q, z) + .012, z), (.030, .010, .018), 'nariz', HEAD_W)

def piernas_bajas(b, q): leg_tubes(b, q, 'media', [(.36, .052, -.022, 'pierna'), (.30, .054, -.018, 'pierna'), (.050, .040, -.012, 'pierna')])
def pestanas(b, q):
    """Párpado recto y una pestaña hacia fuera: sin cara de enfado."""
    eyes(b, q, .050, .050, (.0, -.02), .024)
    for s in (1, -1):
        c = eye_center(q, s)
        b.box(c + Vector((0, -.030, .042)), (.086, .042, .013), 'pupila', HEAD_W, rot(s * .06, 'Y')); b.box(c + Vector((s * .054, -.026, .046)), (.034, .018, .012), 'pupila', HEAD_W, rot(-s * .6, 'Y'))
