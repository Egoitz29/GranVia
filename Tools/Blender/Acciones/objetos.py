"""Perros y objetos de las acciones de la gente (borrador). Estética de Docs/GuiaDeEstilo.md: formas gordas, biseles,
caras planas y colores de la paleta. Unidades del modelo (el juego lo encoge a 0,858). Delante = -Y, arriba = Z.
Cada función devuelve una Malla con el agarre en el origen; v es la versión (cada persona lleva una distinta)."""
import bpy, bmesh, math, random
from mathutils import Matrix, Vector as V

HUESO, TINTA, BLANCO, LATON = 'DECFAD', '171112', 'F3EAD8', 'C9A15A'
VIVOS = ['C8453A', '3F7A5A', '3E5E96', 'E0A04F', '7A4E9A', '4FA3B8', 'E07A8A', '4F5866']


def tono(h, k):
    """k > 0 aclara hacia hueso, k < 0 oscurece hacia tinta."""
    a, d = [int(h[i:i + 2], 16) for i in (0, 2, 4)], (243, 234, 216) if k > 0 else (23, 17, 18)
    return ''.join('%02X' % round(x + (y - x) * abs(k)) for x, y in zip(a, d))


class Malla:
    def __init__(self): self.v, self.f, self.c = [], [], []

    def add(self, v, f, c, T=None):
        n = len(self.v); self.v += [(T @ V(p)) if T else V(p) for p in v]
        for i, q in enumerate(f): self.f.append([n + k for k in q]); self.c.append(c if isinstance(c, str) else c[i])
        return self

    def bm(self, b, c, T=None):
        b.verts.index_update(); self.add([x.co.copy() for x in b.verts], [[x.index for x in q.verts] for q in b.faces], c, T); b.free()

    def caja(self, o, s, c, T=None, bisel=.18, giro=None, arriba=1.0):
        """Caja con bisel; arriba < 1 la estrecha por arriba."""
        b = bmesh.new(); bmesh.ops.create_cube(b, size=1)
        for x in b.verts: k = arriba if x.co.z > 0 else 1; x.co = V((x.co.x * s[0] * k, x.co.y * s[1] * k, x.co.z * s[2]))
        if bisel: bmesh.ops.bevel(b, geom=b.edges[:], offset=min(s) * bisel, segments=1, affect='EDGES')
        M = Matrix.Translation(o) @ (giro or Matrix()); self.bm(b, c, T @ M if T else M)

    def anillos(self, R, c, T=None, tapas=True):
        """Une anillos de puntos con el mismo número de lados. c: color o lista por tramo o función(centro, normal)."""
        n = len(R[0]); v = [p for r in R for p in r]; f, col = [], []
        for k in range(len(R) - 1):
            for i in range(n):
                q = (k * n + i, k * n + (i + 1) % n, (k + 1) * n + (i + 1) % n, (k + 1) * n + i); f.append(q); col.append(k)
        if tapas: f += [tuple(range(n))[::-1], tuple(range((len(R) - 1) * n, len(R) * n))]; col += [0, len(R) - 2]
        if callable(c):
            w = [V(p) for p in v]; mid = [sum((V(p) for p in r), V()) / n for r in R]; cc = []
            for q, k in zip(f, col):
                m = sum((w[i] for i in q), V()) / len(q); d = (w[q[1]] - w[q[0]]).cross(w[q[-1]] - w[q[0]]); eje = (mid[k] + mid[min(k + 1, len(mid) - 1)]) / 2
                d = d.normalized() if d.length else V((0, 0, 1)); cc.append(c(m, d if d.dot(m - eje) >= 0 else -d))
        else: cc = c if isinstance(c, str) else [c[k] for k in col]
        self.add(v, f, cc, T)

    def torno(self, perfil, c, T=None, n=9, tapas=True):
        self.anillos([[(r * math.cos(6.28319 * (i + .5) / n), r * math.sin(6.28319 * (i + .5) / n), z) for i in range(n)] for r, z in perfil], c, T, tapas)

    def tubo(self, P, R, c, T=None, n=6):
        P = [V(p) for p in P]; R = R if isinstance(R, (list, tuple)) else [R] * len(P); an = []; x = None
        for i, p in enumerate(P):
            d = (P[min(i + 1, len(P) - 1)] - P[max(i - 1, 0)]).normalized(); x = (x - d * x.dot(d)) if x else d.orthogonal(); x.normalize(); y = d.cross(x)
            r = R[i]; a, b = r if isinstance(r, tuple) else (r, r); an.append([p + x * a * math.cos(6.28319 * k / n) + y * b * math.sin(6.28319 * k / n) for k in range(n)])
        self.anillos(an, c, T)

    def bola(self, o, r, c, T=None, s=(1, 1, 1), sub=2, ruido=0, sem=1):
        b = bmesh.new(); bmesh.ops.create_icosphere(b, subdivisions=sub, radius=1); g = random.Random(sem)
        for x in b.verts: k = r * (1 + ruido * (g.random() - .5)); x.co = V((x.co.x * s[0] * k, x.co.y * s[1] * k, x.co.z * s[2] * k))
        if callable(c): c = [c(q.calc_center_median() + V(o), q.normal.copy()) for q in b.faces]
        self.bm(b, c, (T or Matrix()) @ Matrix.Translation(o))

    def placa(self, P, g, c, T=None, canto=None):
        """Silueta plana (x, z) con grosor g, mirando a -Y."""
        n = len(P); v = [(x, -g / 2, z) for x, z in P] + [(x, g / 2, z) for x, z in P]
        self.add(v, [tuple(range(n)), tuple(range(n, 2 * n))[::-1]] + [((i + 1) % n, i, n + i, n + (i + 1) % n) for i in range(n)], [c, c] + [canto or c] * n, T)

    def texto(self, t, alto, c, T=None, y=-.004):
        cu = bpy.data.curves.new('t', 'FONT'); cu.body, cu.size, cu.align_x, cu.resolution_u = t, alto, 'CENTER', 1; cu.offset = alto * .012
        o = bpy.data.objects.new('t', cu); bpy.context.scene.collection.objects.link(o); m = o.to_mesh()
        self.add([(x.co.x, y, x.co.y) for x in m.vertices], [tuple(q.vertices) for q in m.polygons], c, T); o.to_mesh_clear(); bpy.data.objects.remove(o)

    def une(self, o, T): self.add(o.v, o.f, list(o.c), T); return self
    def tris(self): return sum(len(q) - 2 for q in self.f)


def rect(w, h, r=0, x=0, z=0):
    if not r: return [(x - w / 2, z - h / 2), (x + w / 2, z - h / 2), (x + w / 2, z + h / 2), (x - w / 2, z + h / 2)]
    a, b = w / 2, h / 2
    return [(x + p, z + q) for p, q in ((-a + r, -b), (a - r, -b), (a, -b + r), (a, b - r), (a - r, b), (-a + r, b), (-a, b - r), (-a, -b + r))]


def Tr(x=0, y=0, z=0): return Matrix.Translation((x, y, z))
def Ro(g, e): return Matrix.Rotation(math.radians(g), 4, e)


# ------------------------------------------------------------------------------------------------ perros
# alto: hombro; largo: pecho-cadera; pecho y cintura: radios; cuello; craneo: radio; morro: (largo, ancho, alto); pata: radio
RAZAS = {
    'Salchicha': dict(alto=.30, largo=.66, pecho=.105, cintura=.088, cuello=.13, craneo=.098, morro=(.17, .042, .040), pata=.034, oreja='caida', cola='sable', pelo='8A4A2A', bajo='C98A4E', manto=None),
    'Labrador': dict(alto=.60, largo=.60, pecho=.145, cintura=.115, cuello=.19, craneo=.122, morro=(.14, .062, .055), pata=.044, oreja='caida', cola='sable', pelo='E0B878', bajo='F0D9AE', manto=None),
    'Caniche': dict(alto=.54, largo=.42, pecho=.105, cintura=.078, cuello=.20, craneo=.095, morro=(.15, .036, .036), pata=.029, oreja='pompon', cola='pompon', pelo='F3EAD8', bajo='F3EAD8', manto=None, rizos=True),
    'Bulldog francés': dict(alto=.36, largo=.36, pecho=.145, cintura=.108, cuello=.10, craneo=.135, morro=(.045, .085, .062), pata=.044, oreja='murcielago', cola='corta', pelo='4F4A52', bajo='F3EAD8', manto=None),
    'Pastor alemán': dict(alto=.64, largo=.62, pecho=.140, cintura=.105, cuello=.20, craneo=.115, morro=(.17, .050, .048), pata=.042, oreja='punta', cola='peluda', pelo='C08A4C', bajo='D9B07A', manto='2E2624', mascara='2E2624'),
    'Dálmata': dict(alto=.60, largo=.56, pecho=.130, cintura=.092, cuello=.21, craneo=.108, morro=(.15, .052, .048), pata=.037, oreja='caida', cola='sable', pelo='F3EAD8', bajo='F3EAD8', manto=None, manchas='2A2224'),
    'Chihuahua': dict(alto=.25, largo=.26, pecho=.072, cintura=.056, cuello=.09, craneo=.096, morro=(.060, .034, .030), pata=.020, oreja='grande', cola='rosca', pelo='D9A468', bajo='F3E3C4', manto=None),
    'Husky': dict(alto=.58, largo=.56, pecho=.150, cintura=.120, cuello=.17, craneo=.122, morro=(.13, .052, .048), pata=.044, oreja='punta', cola='enroscada', pelo='5F6B7A', bajo='F3EAD8', manto='4A5462', mascara='F3EAD8', ojos='4FA3B8'),
    'Corgi': dict(alto=.32, largo=.52, pecho=.125, cintura=.108, cuello=.12, craneo=.112, morro=(.11, .045, .040), pata=.036, oreja='punta', cola='corta', pelo='D98A44', bajo='F3EAD8', manto=None, calcetin='F3EAD8'),
    'Carlino': dict(alto=.33, largo=.38, pecho=.130, cintura=.112, cuello=.09, craneo=.125, morro=(.035, .070, .052), pata=.036, oreja='pequena', cola='rosca', pelo='E0BC8A', bajo='EDD3A6', manto=None, mascara='2E2624'),
}


def perro(raza, collar='C8453A', paso=0.0):
    q = dict(RAZAS[raza]); m = Malla(); azar = random.Random(len(raza) * 7)
    H, L, rp, rc = q['alto'], q['largo'], q['pecho'], q['cintura']; pelo, bajo, manto = q['pelo'], q['bajo'], q['manto']
    N = 10; zp = H - rp * .55; zc = H - rc * .85

    def capa(p, n):
        if n.z < -.45 or (p.y < -L * .42 and n.z < .25 and abs(n.x) < .75): return bajo
        if manto and n.z > -.05 and p.y > -L * .42: return manto
        return pelo
    ani = []
    for t, r, z, e in ((-.56, .30, .02, 1), (-.52, .72, .01, 1), (-.40, 1, 0, 1.12), (-.18, 1.0, 0, 1.12), (.06, .96, .1, 1.05), (.26, 1.0, .1, 1.0), (.42, 1.02, .05, 1.0), (.52, .74, .04, 1), (.565, .32, .05, 1)):
        k = min(max((t + .3) / .5, 0), 1); R = (rp + (rc - rp) * k) * r; c = zp + (zc - zp) * k + z * rp
        ani.append([(R * math.sin(6.28319 * (i + .5) / N), t * L, c - R * e * math.cos(6.28319 * (i + .5) / N)) for i in range(N)])
    m.anillos(ani, capa)
    # Cuello y cabeza
    r = q['craneo']; base = V((0, -L * .42, zp + rp * .35)); cab = base + V((0, -q['cuello'] * .62, q['cuello'] + r * .35))
    m.tubo([base + V((0, .05, -.03)), base.lerp(cab, .5), cab + V((0, .02, -.02))], [rp * .80, r * .80, r * .74], capa if not manto else (lambda p, n: manto if n.y > .3 else bajo if n.y < -.5 else pelo), n=8)
    masc = q.get('mascara'); oscura = masc and masc != 'F3EAD8'
    chato = q['morro'][0] < .06
    def cara(p, n):
        if masc and not oscura and (p.z < cab.z - r * .05 or (p.y < cab.y - r * .55 and abs(p.x) > r * .22)): return masc
        if raza == 'Corgi' and (abs(p.x) < r * .22 and n.y < .2 or p.z < cab.z - r * .5): return bajo
        if raza == 'Chihuahua' and p.z < cab.z - r * .35: return bajo
        return pelo
    m.bola(cab, r, cara, s=(1.0, .98, .94), sub=2)
    lm, am, hm = q['morro']; o = cab + V((0, -r * .62, -r * .30)); cm = masc if masc else bajo
    P = lambda y, a, h, dz=0: [(a * math.sin(6.28319 * (i + .5) / 8), o.y + y, o.z + dz - h * math.cos(6.28319 * (i + .5) / 8)) for i in range(8)]
    fin = -r * .38 - lm
    m.anillos([P(.02, am * 1.35, hm * 1.30), P(fin * .55, am * 1.12, hm * 1.08, -.004), P(fin * .94, am, hm * .95, -.008), P(fin, am * .62, hm * .6, -.004)], cm)
    m.caja((0, o.y + fin * .62, o.z - hm * .98), (am * 1.45, -fin * .62, hm * .45), tono(cm, -.12), bisel=.25)      # Mandíbula
    m.caja((0, o.y + fin - .004, o.z + hm * .50), (am * .95, .034, hm * .62), TINTA, bisel=.3)      # Trufa
    if raza in ('Labrador', 'Husky', 'Bulldog francés', 'Corgi', 'Carlino'):      # Con la lengua fuera.
        w = am * .62; m.caja((0, o.y + fin * .96 - .006, o.z - hm * 1.35), (w, .016, hm * 1.3), 'E07A8A', bisel=.3, giro=Ro(-14, 'X')); m.caja((0, o.y + fin * .96 - .016, o.z - hm * 1.3), (w * .14, .008, hm * .9), 'C8606F', bisel=0, giro=Ro(-14, 'X'))
    for s in (-1, 1):      # Ojos saltones, como los de la gente.
        e = r * (.36 if raza in ('Chihuahua', 'Carlino', 'Bulldog francés') else .29); c = cab + V((s * r * .44, -r * .80, r * .20))
        m.bola(c, e, 'FCFAF2', s=(1, .8, 1.05), sub=2); d = V((s * .10, -1, .05)).normalized()
        if q.get('ojos'): m.bola(c + d * e * .52, e * .60, q['ojos'], s=(1, .6, 1), sub=1)
        m.bola(c + d * e * (.68 if q.get('ojos') else .60), e * (.36 if q.get('ojos') else .50), TINTA, s=(1, .6, 1), sub=1)
        m.caja(c + V((0, -.004, e * .92)), (e * 1.7, e * 1.1, e * .42), tono(manto or pelo, -.25) if raza != 'Caniche' else 'E3D6BC', bisel=.3, giro=Ro(s * (14 if chato else 9), 'Y'))
        # Orejas
        t = q['oreja']; b = cab + V((s * r * .62, r * .10, r * .60)); co = manto or ('6A3A24' if raza == 'Salchicha' else q.get('manchas') or tono(pelo, -.22)); dentro = 'E8A79A'
        if t in ('punta', 'murcielago', 'grande', 'pequena'):
            a, h, g = {'punta': (.42, .95, .16), 'murcielago': (.42, .85, .16), 'grande': (.62, 1.35, .14), 'pequena': (.34, .30, .2)}[t]; T = Matrix.Translation(b) @ Ro(s * (34 if t == 'grande' else 14), 'Y') @ Ro(-6, 'X'); co = masc if t == 'pequena' else (manto or pelo)
            if t in ('punta', 'pequena'): F = [(-a, -.12), (a, -.12), (a * .72, h * .45), (0, h), (-a * .72, h * .45)]
            else: F = [(-a * .8, -.12), (a * .8, -.12), (a, h * .45), (a * .55, h * .9), (0, h), (-a * .55, h * .9), (-a, h * .45)]
            m.placa([(x * r, z * r) for x, z in F], g * r * 1.6, co, T); m.placa([(x * r * .58, (z * .66 + .10) * r) for x, z in F], .012, dentro if t != 'pequena' else co, T @ Tr(0, -g * r * .8 - .003))
        elif t == 'caida':
            T = Matrix.Translation(cab + V((s * r * .86, r * .05, r * .42))) @ Ro(s * -14, 'Y') @ Ro(90 * s, 'Z') @ Ro(6, 'X')
            m.placa([(x * r, z * r) for x, z in ((-.34, .12), (.34, .12), (.52, -.55), (.36, -1.12), (0, -1.28), (-.36, -1.12), (-.46, -.55))], r * .20, co if not manto else manto, T, canto=tono(co, -.15))
        else:
            for k, w in ((.05, .42), (-.45, .50)): m.bola(cab + V((s * r * 1.08, r * .1, r * k)), r * w, tono(pelo, -.05), sub=2, ruido=.22, sem=3 + s)
    # Patas: las de delante rectas, las de atrás con muslo y corvejón. En diagonal, como al andar.
    pr = q['pata']; cal = q.get('calcetin'); pie = cal or (bajo if raza in ('Husky', 'Bulldog francés', 'Pastor alemán') else pelo)
    for s in (-1, 1):
        for tras in (0, 1):
            d = math.sin(paso * 6.28319 + (math.pi if (s > 0) != bool(tras) else 0)) * min(H * .24, .12); x = s * ((rc if tras else rp) * .62); y0 = L * .40 if tras else -L * .34; z0 = (zc if tras else zp) - .02; suelo = pr * .9; alza = max(d, 0) * .0
            c1 = manto if (manto and tras and raza != 'Husky') else pelo
            if tras: P4 = [V((x * .55, y0 + .01, z0 + rc * .25)), V((x * .95, y0, z0 - rc * .35)), V((x * 1.05, y0 - .03 + d * .3, z0 * .62)), V((x, y0 + H * .10 + d * .8, z0 * .30)), V((x, y0 + H * .05 + d, suelo))]; R4 = [(rc * .30, rc * .30), (rc * .66, rc * .52), (pr * 1.65, pr * 1.45), pr * .92, pr]
            else: P4 = [V((x * .55, y0, z0 + rp * .15)), V((x * .98, y0, z0 - rp * .45)), V((x, y0 + d * .35, z0 * .58)), V((x, y0 + d * .7, z0 * .30)), V((x, y0 + d, suelo))]; R4 = [(rp * .28, rp * .28), (rp * .50, rp * .42), pr * 1.25, pr, pr]
            m.tubo(P4, R4, [c1, c1, pelo, pie], n=7); f = P4[-1]
            m.caja((f.x, f.y - pr * .55, pr * .62), (pr * 2.5, pr * 3.3, pr * 1.24), pie, bisel=.3)
            for k in (-1, 0, 1) if H > .3 else (): m.caja((f.x + k * pr * .78, f.y - pr * 2.05, pr * .46), (pr * .62, pr * .7, pr * .85), tono(pie, -.12), bisel=.25)
            if q.get('rizos'): m.bola((f.x, f.y, pr * 3.4), pr * 2.6, 'EDE2CC', s=(1, 1, .9), sub=2, ruido=.2, sem=s + tras)
    # Cola
    c = V((0, L * .53, zc + rc * .45)); t = q['cola']; cl = manto or pelo
    if t == 'sable': m.tubo([c, c + V((0, .10, .05)), c + V((.01, .20, .15)), c + V((.02, .25, .28))], [pr * .95, pr * .80, pr * .6, pr * .25], [cl, cl, bajo if raza == 'Labrador' else cl], n=6)
    elif t == 'peluda': m.tubo([c, c + V((0, .10, -.05)), c + V((0, .18, -.16)), c + V((0, .28, -.22)), c + V((0, .36, -.20))], [pr, pr * 1.7, pr * 1.9, pr * 1.3, pr * .3], [cl, cl, pelo, cl], n=7)
    elif t == 'corta': m.bola(c + V((0, .02, .02)), pr * 1.35, cl, s=(1, 1.1, 1), sub=1)
    elif t in ('rosca', 'enroscada'):
        g = pr * (2.0 if t == 'rosca' else 2.3); w = pr * (.8 if t == 'rosca' else 1.5)
        A = (0, .8, 1.7, 2.6, 3.5, 4.4, 5.2) if t == 'rosca' else (0, .8, 1.6, 2.4, 3.2, 3.9); m.tubo([c + V((.012 * k, g * math.sin(a) * (1 - k * .06), g * (1 - math.cos(a)))) for k, a in enumerate(A)], [w * f for f in (.9, 1.05, 1.1, 1.05, .9, .6, .3)[-len(A):]] if t == 'rosca' else [w * .9, w * 1.1, w * 1.2, w * 1.1, w * .8, w * .3], [cl, cl, cl, bajo, bajo, bajo][:len(A) - 1], n=7)
    else: m.tubo([c, c + V((0, .05, .10)), c + V((0, .07, .17))], pr * .7, pelo, n=6); m.bola(c + V((0, .08, .23)), pr * 2.5, 'EDE2CC', sub=2, ruido=.2, sem=9)
    if q.get('rizos'):
        for o2, r2, s2 in ((V((0, -L * .34, zp + .01)), rp * 1.38, (1, .95, 1)), (cab + V((0, .02, r * .85)), r * .95, (1.05, 1, .85)), (V((0, L * .36, zc + .03)), rc * 1.05, (1, .8, .9))): m.bola(o2, r2, 'EDE2CC', s=s2, sub=2, ruido=.16, sem=5)
    if q.get('manchas'):
        from mathutils.bvhtree import BVHTree
        piel = BVHTree.FromPolygons(m.v, m.f)
        for i in range(8):      # Repartidas en damero y pegadas a la piel: cada punta se proyecta sobre el cuerpo.
            for k in range(5):
                y = (-.34 + i * .115 + azar.uniform(-.025, .025)) * L; a = -1.75 + (k + (i % 2) * .5) * .78 + azar.uniform(-.12, .12); w = azar.uniform(.017, .032); eje = V((0, y, (zp + zc) / 2)); n = V((math.sin(a), 0, math.cos(a))); u = V((0, 1, 0)); t = n.cross(u); P = []
                for q2 in range(7):
                    g = q2 * 1.0472 + i; d = V() if q2 == 6 else (u * math.cos(g) + t * math.sin(g)) * w * azar.uniform(.8, 1.2); h = piel.ray_cast(eje + d + n * .6, -n)
                    if h[0] is None: break
                    P.append(h[0] + n * .007)
                if len(P) == 7: m.add(P, [(6, e2, (e2 + 1) % 6) for e2 in range(6)], q['manchas'])
        m.bola(cab + V((r * .55, -r * .35, r * .52)), r * .38, q['manchas'], sub=1)
    # Collar con chapa, y el sitio de la correa.
    a = base.lerp(cab, .46); d = (cab - base).normalized(); T = Matrix.Translation(a) @ d.to_track_quat('Z', 'Y').to_matrix().to_4x4(); w = r * .90
    m.torno([(w * .9, -.022), (w * 1.05, -.014), (w * 1.05, .014), (w * .9, .022)], collar, T, n=8, tapas=False); ch = a + V((0, -w * 1.0 - .012, -.045)); m.placa([(.026 * math.cos(j * 1.0472), .026 * math.sin(j * 1.0472)) for j in range(6)], .014, LATON, Matrix.Translation(ch))
    if raza == 'Chihuahua':      # Con jersey a rayas.
        for k in range(4): t = -.30 + k * .13; m.torno([(rp * 1.13, 0), (rp * 1.13, L * .13)], collar if k % 2 else BLANCO, Matrix.Translation((0, t * L, zp + .003)) @ Ro(-90, 'X'), n=10, tapas=False)
    m.correa = a + V((0, w * .85, .03)); m.alto = cab.z + r; return m


# ------------------------------------------------------------------------------------------------ objetos
def movil(v=0):
    m = Malla(); c = VIVOS[v % 8]; w, h = .100, .200
    m.placa(rect(w, h, .016), .024, c, Tr(0, .004), canto=tono(c, -.25)); m.placa(rect(w * .90, h * .93, .012), .006, TINTA, Tr(0, -.010))
    if v % 3 == 0:      # Un chat.
        m.placa(rect(w * .80, h * .84), .004, 'DCE9E4', Tr(0, -.014)); m.placa(rect(w * .80, .022), .004, '3F7A5A', Tr(0, -.0155, h * .37))
        for i, (x, z, a, k) in enumerate(((-.012, .042, .050, BLANCO), (.012, .016, .052, 'A3DB75'), (-.016, -.010, .042, BLANCO), (.008, -.036, .060, 'A3DB75'), (-.010, -.062, .054, BLANCO))): m.placa(rect(a, .017, .004, x, z), .004, k, Tr(0, -.0165))
    elif v % 3 == 1:      # Una foto con corazón.
        m.placa(rect(w * .80, h * .84), .004, BLANCO, Tr(0, -.014)); m.placa(rect(w * .80, .088, 0, 0, .012), .004, '8FB8C9', Tr(0, -.0155)); m.placa([(-.040, -.032), (.040, -.032), (.040, -.012), (.016, .012), (-.004, -.008), (-.020, .004), (-.040, -.014)], .004, '6E9A4B', Tr(0, -.0165)); m.placa([(0, -.018), (.018, .002), (.012, .012), (0, .006), (-.012, .012), (-.018, .002)], .004, 'DB3324', Tr(-.022, -.0165, -.056)); m.placa(rect(.036, .010, .003, .016, -.056), .004, HUESO, Tr(0, -.0165))
    else:      # Los iconos.
        m.placa(rect(w * .80, h * .84), .004, '3E5E96', Tr(0, -.014))
        for i in range(12): m.placa(rect(.019, .019, .004, -.026 + (i % 3) * .026, .058 - (i // 3) * .032), .004, (VIVOS + ['F3EAD8', 'A3DB75'])[(i * 3 + v) % 10], Tr(0, -.0165))
    m.placa(rect(.046, .046, .010, .020, .066), .010, tono(c, -.30), Tr(0, .020))
    for x, z in ((.010, .076), (.030, .076), (.020, .056)): m.torno([(.010, 0), (.008, .006)], TINTA, Tr(x, .024, z) @ Ro(-90, 'X'), n=7)
    m.torno([(.016, 0), (.018, .008), (.014, .014)], BLANCO, Tr(0, .016, -.030) @ Ro(-90, 'X'), n=8); m.caja((w / 2 + .003, .004, .03), (.008, .012, .034), tono(c, -.4), bisel=.2); return m


def cafe(v=0):
    m = Malla(); c = ['C8453A', '3F7A5A', '3E5E96', 'A8754B'][v % 4]; f = lambda z: .044 + (z + .10) * .085
    m.torno([(f(-.10) - .004, -.104), (f(-.10), -.098), (f(-.05), -.05), (f(.03), .03), (f(.09), .09)], [BLANCO, BLANCO, BLANCO, BLANCO], n=12)
    m.torno([(f(-.055) + .002, -.055), (f(-.05) + .006, -.050), (f(.03) + .006, .030), (f(.035) + .002, .035)], [tono(c, -.2), c, tono(c, .25)], n=12, tapas=False)
    m.torno([(f(.09) + .008, .086), (f(.09) + .010, .098), (f(.09) + .002, .104), (f(.09) - .004, .122), (f(.09) - .012, .126)], '4A3428', n=12); m.caja((0, -.036, .128), (.022, .010, .006), TINTA, bisel=0)
    T = Tr(0, -f(-.01) - .004, -.012)      # Una calavera de logo: es el café de la Muerte.
    m.placa([(-.018, .000), (-.011, -.006), (-.011, -.017), (.011, -.017), (.011, -.006), (.018, .000), (.018, .013), (.010, .022), (-.010, .022), (-.018, .013)], .008, BLANCO, T)
    for s in (-1, 1): m.placa(rect(.009, .010, .002, s * .008, .004), .004, TINTA, T @ Tr(0, -.005))
    if v % 4 == 3: m.tubo([(.016, 0, .10), (.016, 0, .19), (.036, -.01, .225)], .007, ['C8453A', BLANCO], n=6)
    return m


def bolsa(v=0):
    """Cuelga del origen (la mano)."""
    m = Malla(); c, d = [('C8453A', BLANCO), ('E0A04F', '3E5E96'), ('4FA3B8', BLANCO), ('C9A77A', '6B5041'), ('7A4E9A', 'EDD9A8'), (BLANCO, TINTA)][v % 6]; w, g, h = .29, .13, .32; z0 = -.14 - h
    A = lambda k, z, p=0: [(-w / 2 * k, -g / 2, z), (w / 2 * k, -g / 2, z), (w / 2 * k - p, 0, z), (w / 2 * k, g / 2, z), (-w / 2 * k, g / 2, z), (-w / 2 * k + p, 0, z)]
    m.anillos([A(.94, z0), A(.97, z0 + .02), A(1, z0 + h * .5, .018), A(1.02, z0 + h - .035, .030), A(1.02, z0 + h, .032)], [tono(c, -.25), c, c, tono(c, .18 if c != BLANCO else -.1)])
    for y in (-1, 1): m.tubo([(-.07, y * g * .5, z0 + h - .02), (-.062, y * g * .42, z0 + h + .05), (-.03, y * .02, -.012), (.03, y * .02, -.012), (.062, y * g * .42, z0 + h + .05), (.07, y * g * .5, z0 + h - .02)], .0085, d if d != BLANCO else HUESO, n=5)
    F = Tr(0, -g / 2 - .006, z0 + h * .46)
    if v % 6 == 3:      # La compra: barra de pan, puerro y manzana.
        T = Tr(-.06, 0, z0 + h - .06) @ Ro(-14, 'Y'); m.tubo([T @ V((0, 0, 0)), T @ V((0, 0, .06)), T @ V((0, 0, .20)), T @ V((0, 0, .25))], [.034, .042, .038, .018], 'CF9B5C', n=7)
        for k in range(3): m.caja((0, -.036, .06 + k * .055), (.050, .014, .016), 'EDD9A8', T, giro=Ro(28, 'Y'))
        T = Tr(.055, .015, z0 + h - .05) @ Ro(12, 'Y'); m.tubo([T @ V((0, 0, 0)), T @ V((0, 0, .10))], .022, 'EFE8D8', n=6)
        for k in (-1, 0, 1): m.placa([(-.014, 0), (.014, 0), (.022, .09), (0, .15)], .010, ['6E9A4B', '8DB359', '4E7A3C'][k], T @ Tr(k * .012, 0, .09) @ Ro(k * 22, 'Y'))
        m.bola((.0, -.03, z0 + h + .02), .038, 'C8453A', sub=1); m.placa([(.055 * math.cos(j * .785), .055 * math.sin(j * .785)) for j in range(8)], .006, '6E9A4B', F); m.placa([(-.02, -.03), (.02, -.01), (.026, .03), (-.012, .012)], .006, BLANCO, F @ Tr(0, -.005))
    else:
        for k in range(5): m.placa([(-.045, 0), (.045, 0), (.030, .055), (-.01, .075 + .01 * (k % 2))], .02, tono(d if d not in (BLANCO, TINTA) else 'E07A8A', .55), Tr(-.09 + k * .045, (-1) ** k * .02, z0 + h - .02) @ Ro((k - 2) * 11, 'Y'))
        k = v % 6
        if k == 0: m.texto('MODA', .078, d, F @ Tr(0, 0, -.02)); m.placa(rect(.19, .010, 0, 0, -.045), .005, d, F)
        elif k == 1: m.placa([((.066 if j % 2 == 0 else .028) * math.sin(j * .6283), (.066 if j % 2 == 0 else .028) * math.cos(j * .6283)) for j in range(10)], .008, d, F)
        elif k == 2: m.placa([(-.06, -.018), (.06, -.018), (.06, -.002), (.012, .026), (.012, .044), (-.012, .044), (-.012, .026), (-.06, -.002)], .008, d, F); m.placa([(-.034, -.009), (.034, -.009), (0, .012)], .010, c, F)
        elif k == 4: m.placa([(0, -.055), (.056, .008), (.04, .045), (0, .025), (-.04, .045), (-.056, .008)], .008, d, F)
        else: [m.placa(rect(.022, h * .66, 0, x), .005, 'C8453A', F) for x in (-.09, -.03, .03, .09)]
    return m


def camara(v=0):
    """El ocular mira a +Y."""
    m = Malla(); c = ['34322F', '6B5041', '3E5248'][v % 3]
    m.caja((0, 0, 0), (.225, .080, .120), c, bisel=.16); m.caja((0, 0, .052), (.228, .084, .034), '9FA6AE', bisel=.2); m.caja((0, -.002, .084), (.076, .070, .050), '9FA6AE', bisel=.25, arriba=.75); m.caja((-.088, -.012, -.004), (.050, .095, .108), tono(c, -.3), bisel=.25)
    m.torno([(.056, 0), (.056, .030), (.049, .034), (.049, .064), (.057, .068), (.057, .092), (.044, .092), (.036, .076)], ['4F5866', '9FA6AE', c, LATON, '4F5866', TINTA, TINTA], Tr(.022, -.038, -.006) @ Ro(90, 'X'), n=12); m.torno([(.036, 0), (.026, .012), (.008, .016)], ['4FA3B8', '8FB8C9'], Tr(.022, -.108, -.006) @ Ro(90, 'X'), n=10); m.placa([(-.014, .004), (-.004, .014), (.002, .010), (-.010, -.002)], .004, BLANCO, Tr(.016, -.127, .004))
    m.placa(rect(.036, .022, .005), .008, 'EDD9A8', Tr(0, -.038, .086)); m.torno([(.015, 0), (.015, .014), (.010, .018)], 'C8453A', Tr(-.088, 0, .068), n=8); m.torno([(.020, 0), (.020, .016)], '4F5866', Tr(.080, 0, .068), n=9); m.caja((0, .042, .082), (.044, .018, .030), TINTA, bisel=.25)
    m.tubo([(-.114, 0, .045), (-.135, .03, -.06), (-.10, .07, -.16), (0, .08, -.20), (.10, .07, -.16), (.135, .03, -.06), (.114, 0, .045)], .009, 'C8453A' if v % 2 == 0 else 'A8754B', n=5)
    return m


def polaroid(v=0):
    m = Malla(); c = [BLANCO, '4FA3B8', 'E07A8A'][v % 3]
    m.caja((0, 0, 0), (.20, .10, .13), c, bisel=.14); m.caja((0, .01, .085), (.19, .075, .055), tono(c, -.12), bisel=.2, arriba=.86)
    for k, h in enumerate(('C8453A', 'E0A04F', '6E9A4B', '4FA3B8')): m.caja((.045 + k * .013, -.0505, 0), (.013, .004, .122), h, bisel=0)
    m.torno([(.044, 0), (.044, .018), (.030, .026), (.024, .018)], [TINTA, '4F5866', TINTA], Tr(-.02, -.05, .004) @ Ro(90, 'X'), n=11); m.torno([(.024, 0), (.010, .008)], '8FB8C9', Tr(-.02, -.068, .004) @ Ro(90, 'X'), n=9); m.placa(rect(.052, .026, .005), .008, 'EDD9A8', Tr(-.045, -.028, .090)); m.placa(rect(.024, .022, .004), .008, TINTA, Tr(.045, -.028, .090)); m.torno([(.012, 0), (.010, .010)], 'C8453A', Tr(-.078, -.05, .034) @ Ro(90, 'X'), n=8)
    m.placa(rect(.112, .10), .006, BLANCO, Tr(0, -.035, -.105) @ Ro(-10, 'X')); m.placa(rect(.09, .062, 0, 0, .004), .006, '8FB8C9', Tr(0, -.039, -.105) @ Ro(-10, 'X')); return m


def reloj(v=0):
    """Rodea la muñeca (eje X); la esfera mira a +Z."""
    m = Malla(); c, k = [('6B4A30', LATON), (TINTA, '9FA6AE'), ('C8453A', BLANCO)][v % 3]
    m.torno([(.043, -.020), (.048, -.015), (.048, .015), (.043, .020)], c, Ro(90, 'Y'), n=10, tapas=False); m.torno([(.032, .040), (.038, .044), (.038, .058), (.030, .064)], k, n=10); m.torno([(.029, .064), (.028, .066)], BLANCO, n=10)
    m.caja((0, .008, .068), (.005, .018, .003), TINTA, bisel=0); m.caja((.007, 0, .068), (.014, .005, .003), 'C8453A', bisel=0); m.caja((.041, 0, .051), (.010, .012, .012), k, bisel=.25)
    for i in range(4): m.caja((.023 * math.cos(i * 1.5708), .023 * math.sin(i * 1.5708), .067), (.005, .005, .002), '4F5866', bisel=0)
    return m


def guitarra(v=0, correa=True):
    """Tumbada: el mástil hacia +X, la tapa a -Y; origen en la boca."""
    m = Malla(); c = ['CF9B5C', 'B0614A', '3E5E96'][v % 3]; b = tono(c, -.45); C = []
    med = [(-.265, .0), (-.262, .075), (-.235, .135), (-.180, .168), (-.115, .160), (-.060, .122), (-.010, .108), (.045, .122), (.095, .132), (.140, .112), (.168, .066), (.176, .025)]
    P = [(x, z) for x, z in med] + [(x, -z) for x, z in med[::-1] if z]; P = P[::-1]
    m.placa(P, .085, b, Tr(0, .004)); m.placa([(x * .955 - .002, z * .93) for x, z in P], .012, c, Tr(0, -.042), canto=BLANCO)
    ci = lambda r, n=12: [(r * math.cos(6.28319 * j / n), r * math.sin(6.28319 * j / n)) for j in range(n)]
    m.placa(ci(.054), .006, BLANCO, Tr(.03, -.048)); m.placa(ci(.045), .006, TINTA, Tr(.03, -.051)); m.placa([(-.05, -.03), (.02, -.062), (.03, -.10), (-.04, -.115), (-.075, -.07)], .005, tono(c, -.6), Tr(0, -.049))
    m.caja((-.135, -.054, 0), (.034, .018, .130), '4A2F22', bisel=.2); m.caja((.345, -.040, 0), (.40, .036, .056), '6B4A30', bisel=.2); m.caja((.325, -.060, 0), (.44, .012, .052), '2E2220', bisel=0)
    for i in range(8): m.caja((.16 + i * .046, -.067, 0), (.006, .005, .052), '9FA6AE', bisel=0)
    for i in (1, 3, 5): m.placa(ci(.007, 6), .003, BLANCO, Tr(.183 + i * .046, -.068))
    m.placa([(.54, -.032), (.60, -.048), (.70, -.042), (.715, 0), (.70, .042), (.60, .048), (.54, .032)], .030, '4A2F22', Tr(0, -.034))
    for i in range(3):
        for s in (-1, 1): m.tubo([(.605 + i * .036, -.036, s * .040), (.605 + i * .036, -.036, s * .062)], .006, '9FA6AE', n=5); m.caja((.605 + i * .036, -.036, s * .068), (.018, .012, .016), BLANCO, bisel=.25)
    for i in range(4): z = -.018 + i * .012; m.caja((.205, -.070, z), (.69, .003, .0028), 'EDD9A8', bisel=0)
    if correa: m.tubo([(-.265, .0, 0), (-.30, .08, .12), (-.10, .20, .34), (.12, .16, .26), (.16, .07, .09)], .014, 'C8453A', n=5)
    return m


def pelota(v=0):
    m = Malla(); a = VIVOS[v % 8]; m.bola((0, 0, 0), .066, lambda p, n: (BLANCO if int((math.atan2(p.y, p.x) + 3.1416) / 1.0472) % 2 else a) if abs(n.z) < .86 else LATON, sub=2); return m


def maza(v=0):
    m = Malla(); c = VIVOS[v % 8]
    m.torno([(.012, -.20), (.022, -.19), (.022, -.17), (.013, -.16), (.016, -.05), (.036, .04), (.050, .10), (.046, .16), (.024, .20), (.010, .205)], [TINTA, TINTA, TINTA, BLANCO, BLANCO, c, LATON, c, c], n=9); return m


def antorcha(v=0):
    m = Malla(); m.torno([(.020, -.16), (.026, -.15), (.030, .03), (.058, .07), (.064, .10), (.050, .10)], ['8C9298', 'A9AFB5', 'A9AFB5', 'C3C8CC', '8C9298'], n=9)
    for k, (h, r, z) in enumerate((('CF9B3C', .056, .16), ('E6B55C', .040, .19), ('EDD9A8', .024, .19))):
        m.torno([(r * .6, .09), (r, z - .02), (r * .7, z + .05), (r * .2, z + .10 - k * .02)], h, Tr(0, -.012 * k) , n=7)
    return m


def tablilla(v=0):
    m = Malla(); m.caja((0, 0, 0), (.21, .050, .30), 'B4B9BE', bisel=.2); m.placa(rect(.17, .26, .01), .01, 'C9CDD1', Tr(0, -.026))
    for i, w in enumerate((.10, .13, .13, .09)): m.caja((0, -.033, .08 - i * .05), (w, .006, .014), '7C8288', bisel=0)
    return m


def peana(v=0):
    m = Malla(); m.torno([(.36, -.0), (.36, .05), (.33, .07), (.33, .16), (.35, .18), (.35, .21), (.33, .225)], ['8C9298', 'A9AFB5', '9BA1A7', 'A9AFB5', 'C3C8CC', 'C3C8CC'], n=10); return m


def gorra_monedas(v=0):
    m = Malla(); m.torno([(.05, 0), (.13, .02), (.15, .08), (.135, .08), (.10, .035)], ['2E2220', '4A3428', '6B4A30', '2E2220'], n=10); m.torno([(.15, .066), (.21, .075), (.21, .085), (.15, .085)], '4A3428', n=10, tapas=False)
    g = random.Random(3)
    for i in range(9): a, r = g.random() * 6.28, g.random() * .075; m.torno([(.020, 0), (.020, .010)], [LATON, 'EDD9A8', '9FA6AE'][i % 3], Tr(r * math.cos(a), r * math.sin(a), .045 + i * .003) @ Ro(g.uniform(-25, 25), 'X'), n=7)
    m.placa(rect(.09, .045), .004, '8DB359', Tr(.03, -.02, .085) @ Ro(68, 'X')); return m


def megafono(v=0):
    """La boquilla en el origen; la bocina hacia -Y."""
    m = Malla(); c = ['C8453A', '3E5E96', 'E0A04F'][v % 3]; T = Ro(90, 'X')
    m.torno([(.030, 0), (.036, .012), (.030, .030), (.044, .05), (.048, .12), (.058, .14), (.095, .27), (.128, .335), (.142, .345), (.142, .368), (.126, .368), (.080, .27), (.036, .20)], [TINTA, TINTA, '4F5866', BLANCO, BLANCO, c, BLANCO, c, c, tono(c, .2), tono(c, -.35), tono(c, -.55)], T, n=14)
    m.torno([(.030, .20), (.036, .235), (.018, .262)], '4F5866', T, n=9); m.caja((0, -.105, -.098), (.040, .052, .125), TINTA, bisel=.25, giro=Ro(-10, 'X')); m.caja((0, -.140, -.072), (.022, .018, .040), 'C8453A' if v % 3 else 'E0A04F', bisel=.25)
    m.caja((.0, -.09, .052), (.05, .07, .02), '4F5866', bisel=.25); m.torno([(.010, 0), (.010, .012)], 'A3DB75', Tr(0, -.105, .060), n=6); m.tubo([(0, -.03, -.045), (0, .02, -.12), (0, -.02, -.20), (0, -.10, -.17)], .009, tono(c, -.3), n=5); return m


def helado(v=0):
    """El cucurucho, agarrado por el origen."""
    m = Malla(); n = 10; k = v % 4
    if k == 3:      # Polo
        m.caja((0, 0, -.03), (.022, .012, .12), 'D9B98E', bisel=.25); P = [(-.046, .03), (.046, .03), (.046, .15), (.034, .185), (.014, .20), (-.014, .20), (-.034, .185), (-.046, .15)]; m.placa(P, .040, 'E07A8A', canto='C8606F'); m.placa([(x * .98, max(z, .115)) for x, z in P[1:]], .046, '6B3F2A', canto='54301F')
        for s in (-1, 1): m.caja((s * .018, -.023, .065), (.012, .008, .06), 'F0A9B4', bisel=0)
        return m
    R = lambda z: .010 + (z + .10) * .30; zs = [-.10, -.06, -.02, .02, .055]
    an = [[(R(z) * math.cos(6.28319 * (i + (j % 2) * .5) / n), R(z) * math.sin(6.28319 * (i + (j % 2) * .5) / n), z) for i in range(n)] for j, z in enumerate(zs)]
    f, c = [], []
    for j in range(4):
        for i in range(n):
            a, b, d, e = j * n + i, j * n + (i + 1) % n, (j + 1) * n + i, (j + 1) * n + (i + 1) % n
            if j % 2: f += [(a, b, d + 0), (b, e, d)]
            else: f += [(a, b, d), (b, e, d)]
            c += ['D9B07A', 'B9824A']
    m.add([p for r in an for p in r], f, c); m.torno([(R(.05) + .004, .046), (R(.05) + .009, .052), (R(.05) + .009, .066), (R(.05), .070)], 'CF9B5C', n=n)
    a, b = [('E07A8A', 'F3EAD8'), ('6B3F2A', 'EDD9A8'), ('A8D8B0', 'E07A8A')][k]
    m.torno([(.058, .058), (.066, .068), (.060, .078)], a, n=9); m.bola((0, 0, .098), .058, a, sub=2, ruido=.08); m.torno([(.044, .138), (.054, .148), (.046, .156)], b, n=9); m.bola((.004, 0, .172), .046, b, sub=2, ruido=.08)
    for s, l in ((-.028, .034), (.018, .046), (.040, .026)): m.caja((s, -.050 + abs(s) * .5, .066 - l * .3), (.015, .012, l), a, bisel=.35)
    m.tubo([(-.022, .012, .18), (-.046, .02, .275)], .011, 'CF9B5C', n=6); m.bola((.010, -.004, .226), .017, 'DB3324', sub=1); g = random.Random(v)
    for i in range(12): d = V((g.uniform(-1, 1), g.uniform(-1, .3), g.uniform(-.1, 1))).normalized(); m.caja(V((.004, 0, .172)) + d * .046, (.006, .006, .017), VIVOS[i % 6], bisel=0, giro=Ro(g.uniform(0, 180), 'Y'))
    return m


def mapa(v=0):
    """Abierto entre las dos manos; se lee por +Y y por -Y se ve la portada."""
    m = Malla(); W, H = .155, .40; g = random.Random(v + 4); fondo, agua, verde, calle = [('EFE3C8', '8FB8C9', '9DBF78', BLANCO), ('E8D9B8', '4FA3B8', '8DB359', 'E0A04F'), ('DCE6DC', '6FB0C4', '6E9A4B', BLANCO)][v % 3]; X0 = -1.5 * W
    def T(i, cara): return Tr(X0 + i * W, 0, 0) @ Ro((-1) ** i * 15, 'Z') @ Tr(0, cara * .006)
    for i in range(4):
        c = tono(fondo, -.06 if i % 2 else .10); m.placa(rect(W * 1.03, H), .008, c, T(i, 0), canto=BLANCO)
        # Por detrás: portada, foto y texto.
        t = T(i, -1)
        if i == 1: m.placa(rect(W * .92, H * .94), .004, 'C8453A', t); m.texto('GRAN', .046, BLANCO, t @ Tr(0, -.003, .125)); m.texto('VÍA', .056, 'EDD9A8', t @ Tr(0, -.003, .070)); [m.placa(rect(.022, a, 0, x, -.115 + a / 2), .004, h, t @ Tr(0, -.004)) for x, a, h in ((-.045, .10, 'EFE3C8'), (-.020, .15, 'EBD9BA'), (.006, .08, 'D9B98E'), (.032, .12, 'F3EAD8'))]; m.placa(rect(W * .92, .02, 0, 0, -.125), .004, '3F7A5A', t @ Tr(0, -.004))
        elif i == 2: m.placa(rect(W * .84, .12, 0, 0, .11), .004, '8FB8C9', t); m.placa([(-.06, .05), (.06, .05), (.06, .085), (.02, .12), (-.015, .085), (-.04, .10), (-.06, .08)], .004, '6E9A4B', t @ Tr(0, -.003)); [m.placa(rect(W * (.80 if k % 3 else .55), .010, 0, 0, .015 - k * .030), .003, '9E9480', t) for k in range(7)]
        else: [m.placa(rect(W * .38, .060, 0, (-1) ** k * W * .22, .14 - (k // 2) * .082), .004, (VIVOS)[(k + i) % 6], t) for k in range(8)]
        # Por delante: manzanas, calles, parque y río.
        t = T(i, 1) @ Ro(180, 'Z')
        for k in range(5):
            for s in (-1, 1): m.placa(rect(W * .36, .055, .006, s * W * .23, .155 - k * .078), .003, [tono(fondo, -.22), verde if (i + k) % 4 == 1 else tono(fondo, -.16)][(k + i) % 2], t)
        m.placa([(-W * .5, -.11 + i * .02), (W * .5, -.13 + i * .02), (W * .5, -.085 + i * .02), (-W * .5, -.065 + i * .02)], .004, agua, t @ Tr(0, -.002)); m.placa(rect(W, .018, 0, 0, .03), .004, calle, t @ Tr(0, -.003))
        for k in range(3): m.placa(rect(.020, .009, 0, -.045 + k * .045, .035 + .03 * (i % 2)), .004, 'DB3324', t @ Tr(0, -.004))
    t = T(2, 1) @ Ro(180, 'Z') @ Tr(.0, -.006, .10); m.placa([(0, -.04), (.026, .004), (.020, .026), (0, .034), (-.020, .026), (-.026, .004)], .010, 'DB3324', t); m.placa(rect(.018, .018, .005, 0, .008), .006, BLANCO, t @ Tr(0, -.006)); return m


def periodico(v=0):
    """Abierto; la portada mira a -Y. Las hojas se abren en V."""
    m = Malla(); W, H = .30, .43; papel = 'EDE4CF'; tit = [('LA PARCA', 'NADIE', 'ESTÁ A SALVO'), ('EL OCASO', '¡OTRO', 'MARTES!'), ('LA PARCA', 'GRATIS', 'TU FUNERAL')][v % 3]
    for s in (-1, 1):
        for k in range(3): m.placa(rect(W, H - k * .012, 0, s * W / 2), .006, tono(papel, -.05 * k), Tr(0, k * .008) @ Ro(s * (16 + k * 4), 'Z'), canto='D2C3A7')
        t = Tr(0, -.003) @ Ro(s * 16, 'Z') @ Tr(s * W / 2, -.003)
        if s > 0:      # Portada
            m.texto(tit[0], .056, TINTA, t @ Tr(0, 0, .148)); m.placa(rect(W * .88, .007, 0, 0, .134), .003, 'C8453A', t); m.texto(tit[1], .043, TINTA, t @ Tr(0, 0, .090)); m.texto(tit[2], .034, TINTA, t @ Tr(0, 0, .055))
            m.placa(rect(W * .50, .135, 0, -W * .19, -.040), .004, '8FB8C9' if v % 2 else 'E0A04F', t); c = t @ Tr(-W * .19, -.003, -.045)      # Foto: la Muerte con su guadaña.
            m.placa([(-.040, -.062), (.040, -.062), (.028, .010), (.014, .042), (-.014, .042), (-.028, .010)], .004, '2A2228', c); m.placa(rect(.022, .024, .005, 0, .020), .004, HUESO, c @ Tr(0, -.003)); [m.placa(rect(.006, .006, 0, x, .022), .003, TINTA, c @ Tr(0, -.006)) for x in (-.005, .005)]; m.placa(rect(.006, .11, 0, .046, -.006), .004, '6B4A30', c); m.placa([(.048, .046), (.010, .060), (-.022, .046), (.012, .050), (.048, .036)], .004, '9FA6AE', c @ Tr(0, -.002))
            [m.placa(rect(W * .32, .008, 0, W * .27, .020 - k * .021), .003, '8A8378', t) for k in range(6)]; [m.placa(rect(W * (.88 if k < 3 else .5), .008, 0, 0 if k < 3 else -W * .19, -.128 - k * .020), .003, '8A8378', t) for k in range(4)]
        else:      # Contraportada: esquela, anuncio y el tiempo.
            m.placa(rect(W * .84, .10, 0, 0, .135), .004, '3E5E96', t); m.texto('CAFÉ', .066, BLANCO, t @ Tr(-.03, -.003, .114)); m.torno([(.020, -.02), (.026, .02)], BLANCO, t @ Tr(.085, -.004, .135) @ Matrix.Diagonal((1, .15, 1, 1)), n=8)
            for c in range(3): [m.placa(rect(W * .25, .008, 0, (c - 1) * W * .30, .058 - k * .020), .003, '8A8378', t) for k in range(7 if c != 1 else 3)]
            m.placa(rect(W * .27, .085, 0, 0, -.040), .003, TINTA, t); m.placa(rect(W * .24, .076, 0, 0, -.040), .003, papel, t @ Tr(0, -.002)); m.placa(rect(.010, .050, 0, 0, -.038), .003, TINTA, t @ Tr(0, -.004)); m.placa(rect(.030, .010, 0, 0, -.026), .003, TINTA, t @ Tr(0, -.004))
            for k, h in enumerate(('E0A04F', '8FB8C9', '4F5866')): m.placa(rect(W * .26, .062, 0, (k - 1) * W * .30, -.150), .003, tono(h, .3), t); m.bola((0, 0, 0), .018, h, t @ Tr((k - 1) * W * .30, -.003, -.148) @ Matrix.Diagonal((1, .2, 1, 1)), sub=1)
        t = Tr(0, .024) @ Ro(s * 24, 'Z') @ Tr(s * W / 2, .005) @ Ro(180, 'Z')      # Por dentro, lo que lee.
        m.placa(rect(W * .80, .030, 0, 0, .165), .003, TINTA, t); m.placa(rect(W * .38, .10, 0, W * .21, .075), .003, ['6E9A4B', 'C9805F'][s > 0], t)
        for c in (-1, 1): [m.placa(rect(W * .38, .009, 0, c * W * .21, (.115 if c < 0 else -.005) - k * .022), .003, '8A8378', t) for k in range(13 if c < 0 else 8)]
    return m


def banco(v=0):
    """El de la calle: lamas de madera y patas de fundición. Origen en el suelo, bajo el asiento; se mira a -Y."""
    m = Malla(); k = 1 / .858; w = .74; mad = 'A8754B'; h = '34322F'
    for i in range(4): m.caja((0, -.155 + i * .118, .462 * k), (w, .104, .048), tono(mad, .10 if i % 2 else -.04), bisel=.25)
    for i in range(3): m.caja((0, .285 + i * .022, (.60 + i * .115) * k), (w, .046, .110), tono(mad, -.04 if i % 2 else .10), bisel=.25, giro=Ro(-10, 'X'))
    for s in (-1, 1):
        x = s * w * .40; m.caja((x, .02, .425 * k), (.060, .50, .050), h, bisel=.25); m.tubo([(x, -.17, .42 * k), (x, -.15, .22 * k), (x, -.20, .02)], [.034, .028, .036], h, n=6); m.tubo([(x, .20, .42 * k), (x, .20, .20 * k), (x, .27, .02)], [.034, .028, .036], h, n=6); m.tubo([(x, .24, .42 * k), (x, .285, .62 * k), (x, .345, .90 * k)], [.032, .028, .026], h, n=6)
        for y in (-.20, .27): m.caja((x, y, .018), (.095, .105, .036), h, bisel=.25)
        m.tubo([(x, -.20, .46 * k), (x, -.21, .64 * k), (x, -.05, .68 * k), (x, .26, .67 * k)], [.024, .024, .030, .024], h, n=6)
        for z in (.60, .83): m.torno([(.012, 0), (.010, .010)], LATON, Tr(x, .255 + (z - .6) * .2, z * k) @ Ro(80, 'X'), n=6)
    return m


def funda(v=0):
    """La funda de la guitarra, abierta en el suelo con monedas."""
    m = Malla(); P = [(-.30, 0), (-.28, .11), (-.20, .18), (-.10, .17), (0, .12), (.09, .14), (.17, .11), (.21, .05), (.52, .06), (.60, .07), (.62, 0)]; P = (P + [(x, -z) for x, z in P[::-1] if z])[::-1]
    for k, c, z, T in ((1.06, '2E2624', .04, Tr(0, 0, .04) @ Ro(-90, 'X')), (.97, 'B0403A', .02, Tr(0, 0, .078) @ Ro(-90, 'X'))): m.placa([(x * k, y * k) for x, y in P], .08 if k > 1 else .006, c, T, canto=LATON if k > 1 and 0 else None)
    T = Tr(0, .20, .08) @ Ro(-14, 'X') @ Tr(0, 0, .19); m.placa([(x * 1.06, z * 1.06) for x, z in P], .05, '2E2624', T); m.placa([(x * .97, z * .97) for x, z in P], .006, 'B0403A', T @ Tr(0, -.028)); g = random.Random(2)
    for i in range(12): m.torno([(.024, 0), (.024, .010)], [LATON, 'EDD9A8', '9FA6AE'][i % 3], Tr(g.uniform(-.2, .12), g.uniform(-.10, .10), .082) @ Ro(g.uniform(-15, 15), 'X'), n=7)
    m.caja((-.05, .03, .088), (.11, .055, .006), '8DB359', bisel=0, giro=Ro(25, 'Z')); m.caja((.05, -.06, .088), (.11, .055, .006), 'E0A04F', bisel=0, giro=Ro(-32, 'Z')); return m
