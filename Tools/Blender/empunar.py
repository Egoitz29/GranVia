"""
Manos que empuñan de verdad: la palma se apoya, los dedos se cierran hasta tocar y el antebrazo sale hacia el codo.

Lo usa create_arsenal_toon.py (grab) para las armas sin .blend posado a mano (motosierra, cuchillo, minigun, lanzagranadas,
báculo y granada). La referencia son las manos de PistolConManos.blend y SmgConManos.blend: como ellas, la mano lleva un
hueso por metacarpo, así que el pulgar se opone a los demás dedos en vez de quedarse tieso.

Cómo se coloca una mano (empunar), siempre en el espacio del arma (x derecha, y delante, z arriba):
  1. centro, dedos y palma dicen qué se agarra, hacia dónde van los nudillos desde la muñeca y hacia dónde mira la palma.
  2. La palma se acerca hasta apoyarse.
  3. Cada dedo se cierra desde estirado, todas las falanges a la vez; cuando una toca, siguen solo las de más allá.
  4. El pulgar (y el índice, si aprieta un gatillo) busca la postura que toca donde se le dice sin meterse en nada.
  5. La muñeca se dobla para que el antebrazo venga del codo, sin pasar de lo que da una muñeca (MUNECA).
Todo se mide con los vértices de los huesos que se ven, no con esferas: por eso no quedan huecos ni se atraviesa.
"""

import math
import os

import bpy
from mathutils import Euler, Matrix, Vector
from mathutils.bvhtree import BVHTree

import create_arsenal as arsenal
import create_death_arm as arm

FINGERS = ("Index", "Middle", "Ring", "Pinky")
# Lo que se dobla cada falange respecto a la primera al cerrar el puño, y hasta dónde llega (grados hacia la palma).
RITMO = (1.0, 1.15, 0.75)
TOPE = (-92.0, -108.0, -72.0)
# Muñeca: (mínimo, máximo) en grados. Flexión (- hacia la palma, + hacia el dorso) y de lado (hacia el pulgar y el meñique).
MUNECA = ((-38.0, 42.0), (-26.0, 30.0))
HUNDIDO = 0.0006  # Lo que puede hundirse un hueso en lo que toca (m): así no se ve una rendija.
MUNECA_Y = 0.27   # Donde está la muñeca en el brazo.
YEMA = 0.007      # Lo gorda que es una yema: a menos de esto del sitio pedido, ya está encima.


# --------------------------------------------------------------------------- distancias


def dentro(tree, point):
    """Dentro de alguna pieza cerrada del arma: contando entradas y salidas por tres rayos."""
    votes = 0
    for x, y, z in ((0.31, 0.22, 0.93), (-0.71, 0.41, 0.57), (0.2, -0.95, 0.23)):
        way = Vector((x, y, z)).normalized()
        origin, depth = point.copy(), 0
        for _ in range(60):
            hit = tree.ray_cast(origin, way)
            if hit[0] is None:
                break
            depth += 1 if hit[1].dot(way) > 0 else -1
            origin = hit[0] + way * 1e-5
        votes += depth > 0
    return votes >= 2


def distancia(tree, point, far=0.05):
    """Distancia con signo a la superficie: negativa por dentro."""
    near = tree.find_nearest(point, far)
    if near[0] is None:
        return far
    return -near[3] if near[3] < 0.03 and dentro(tree, point) else near[3]


def arbol(objects):
    vertices, polygons = [], []
    for obj in objects:
        base = len(vertices)
        vertices += [obj.matrix_world @ v.co for v in obj.data.vertices]
        polygons += [tuple(base + i for i in p.vertices) for p in obj.data.polygons]
    return BVHTree.FromPolygons(vertices, polygons)


def tubo(points, sides=10):
    """Un asa hecha de tramos ((x, y, z), radio): para que los dedos se cierren sobre ella sin tropezar con lo de alrededor."""
    vertices, polygons = [], []
    for i, (point, radius) in enumerate(points):
        ahead = Vector(points[min(i + 1, len(points) - 1)][0]) - Vector(points[max(i - 1, 0)][0])
        side = ahead.orthogonal() if i == 0 else side - ahead * (side.dot(ahead) / ahead.length_squared)
        side = side.normalized()
        up = ahead.cross(side).normalized()
        vertices += [Vector(point) + (side * math.cos(2 * math.pi * k / sides) + up * math.sin(2 * math.pi * k / sides)) * radius for k in range(sides)]
        if i:
            low, high = (i - 1) * sides, i * sides
            polygons += [(low + k, low + (k + 1) % sides, high + (k + 1) % sides, high + k) for k in range(sides)]
    polygons += [tuple(range(sides - 1, -1, -1)), tuple(range(len(vertices) - sides, len(vertices)))]
    return BVHTree.FromPolygons(vertices, polygons)


# --------------------------------------------------------------------------- la mano


class Mano:
    """El esqueleto de la mano calculado aquí (sin pedírselo a Blender en cada prueba) con sus vértices por hueso."""

    def __init__(self, rig, mesh, frame):
        self.frame = frame  # Del espacio de la mano (muñeca recta) al del arma.
        bones = rig.data.bones
        self.rest = {b.name: b.matrix_local.copy() for b in bones}
        self.parent = {b.name: b.parent.name if b.parent else None for b in bones}
        self.turn = {b.name: [0.0, 0.0, 0.0] for b in bones}
        names = {g.index: g.name for g in mesh.vertex_groups}
        self.verts, self.faces, owner = {}, {}, {}
        for v in mesh.data.vertices:
            bone = names[max(v.groups, key=lambda g: g.weight).group]
            owner[v.index] = (bone, len(self.verts.setdefault(bone, [])))
            self.verts[bone].append(self.rest[bone].inverted() @ v.co)
        for p in mesh.data.polygons:
            bone = owner[p.vertices[0]][0]
            self.faces.setdefault(bone, []).append(tuple(owner[i][1] for i in p.vertices))

    def matrix(self, bone):
        """El hueso en el espacio de la mano; la muñeca y el antebrazo van aparte."""
        if bone in ("Hand", "Arm"):
            return self.rest[bone]
        up = self.parent[bone]
        turn = Euler([math.radians(a) for a in self.turn[bone]], 'XYZ').to_matrix().to_4x4()
        return self.matrix(up) @ self.rest[up].inverted() @ self.rest[bone] @ turn

    def points(self, bone, skip=0.0):
        """Los vértices del hueso en el arma; skip se salta los del principio (el nudillo) a esa fracción del largo."""
        place = self.frame @ self.matrix(bone)
        far = max(v.y for v in self.verts[bone])
        return [place @ v for v in self.verts[bone] if skip <= 0 or v.y >= skip * far]

    def solid(self, bones):
        vertices, polygons = [], []
        for bone in bones:
            base = len(vertices)
            vertices += self.points(bone)
            polygons += [tuple(base + i for i in f) for f in self.faces[bone]]
        return BVHTree.FromPolygons(vertices, polygons)

    def gap(self, tree, bone, skip=0.0):
        return min(distancia(tree, p) for p in self.points(bone, skip))


def marco(center, fingers, palm, left, grip):
    """Del espacio de la mano al del arma: nudillos hacia fingers, palma hacia palm, y grip (en la mano) en center."""
    y = Vector(fingers).normalized()
    z = -(Vector(palm) - y * Vector(palm).dot(y)).normalized()
    x = y.cross(z)
    if left:
        x = -x
    turn = Matrix((x, y, z)).transposed().to_4x4()
    return Matrix.Translation(center) @ turn @ Matrix.Translation(-Vector(grip))


def apoyar(hand, tree, sink=HUNDIDO):
    """Acerca la mano por donde mira la palma hasta que los metacarpos tocan."""
    toward = -(hand.frame.to_3x3() @ Vector((0, 0, 1))).normalized()
    bones = [f"Meta{f}" for f in FINGERS]
    start = hand.frame.copy()

    def touches(advance):
        hand.frame = Matrix.Translation(toward * advance) @ start
        return min(hand.gap(tree, b) for b in bones) < -sink

    low = -0.06
    if touches(low):
        raise RuntimeError("la mano empieza dentro del arma: aleja el centro")
    high = low
    while not touches(high):
        low = high
        high += 0.002
        if high > 0.08:
            raise RuntimeError("la palma no llega a tocar nada")
    for _ in range(8):
        middle = (low + high) / 2
        if touches(middle):
            high = middle
        else:
            low = middle
    touches(low)


def ahuecar(hand, tree, most=14.0, sink=HUNDIDO):
    """Los metacarpos se arquean hasta apoyar en lo que se agarra, como al apretar: sin esto solo toca un nudillo."""
    for finger in FINGERS:
        bone = f"Meta{finger}"
        turn = hand.turn[bone]
        base = turn[0]
        while hand.gap(tree, bone) > -sink and base - turn[0] < most:
            turn[0] -= 1.0
        if hand.gap(tree, bone) < -sink * 2:
            turn[0] += 1.0


def cerrar(hand, tree, finger, spread=0.0, start=0.0, step=1.5, sink=HUNDIDO):
    """Cierra el dedo desde start hasta que toca; el nudillo no cuenta (ya apoya con la palma)."""
    bones = [f"{finger}{i}" for i in (1, 2, 3)]
    for i, bone in enumerate(bones):
        hand.turn[bone] = [start * RITMO[i], 0.0, spread if i == 0 else 0.0]
    skips = (0.35, 0.0, 0.0)

    def touches(first):
        return any(hand.gap(tree, bones[i], skips[i]) < -sink for i in range(first, 3))

    for first in range(3):
        while not touches(first):
            before = [hand.turn[b][0] for b in bones]
            for i in range(first, 3):
                hand.turn[bones[i]][0] = max(before[i] - step * RITMO[i], TOPE[i])
            if touches(first):
                for i in range(first, 3):
                    hand.turn[bones[i]][0] = before[i]
                break
            if all(hand.turn[bones[i]][0] == before[i] for i in range(first, 3)):
                break


def buscar(hand, trees, bones, target, seeds, limits, natural, pad=0.75, weight=1.0, rounds=7):
    """
    La postura de un dedo que pone la yema en target sin meterse en nada: prueba desde cada semilla, giro a giro, con pasos
    cada vez más finos. limits y natural: por hueso y eje (grados); alejarse de natural cuesta un poco.
    """
    axes = [(bone, axis) for bone in bones for axis in range(3) if limits[bone][axis][1] > limits[bone][axis][0]]
    tip = bones[-1]
    tip_far = max(v.y for v in hand.verts[tip])
    target = Vector(target)

    def cost():
        total = 0.0
        place = hand.frame @ hand.matrix(tip)
        pads = [place @ v for v in hand.verts[tip] if v.y >= pad * tip_far]
        center = sum(pads, Vector()) / len(pads)
        total += weight * max(0.0, (center - target).length - YEMA) * 1000
        for bone in bones:
            skip = 0.3 if bone == bones[0] else 0.0
            deepest = min(min(distancia(t, p) for t in trees) for p in hand.points(bone, skip))
            total += max(0.0, -deepest - HUNDIDO) * 1000 * 9
            if bone == tip:
                total += max(0.0, deepest) * 1000 * 1.2  # La yema, tocando.
        for bone, axis in axes:
            low, high = limits[bone][axis]
            total += 5.0 * ((hand.turn[bone][axis] - natural[bone][axis]) / (high - low)) ** 2
        return total

    best = None
    for seed in seeds:
        for bone in bones:
            hand.turn[bone] = list(seed.get(bone, natural[bone]))
        value, step = cost(), 16.0
        for _ in range(rounds):
            moved = True
            while moved:
                moved = False
                for bone, axis in axes:
                    here = hand.turn[bone][axis]
                    low, high = limits[bone][axis]
                    for way in (step, -step):
                        hand.turn[bone][axis] = min(max(here + way, low), high)
                        tried = cost()
                        if tried < value - 1e-3:
                            value, moved = tried, True
                            break
                        hand.turn[bone][axis] = here
            step /= 2
        if best is None or value < best[0]:
            best = (value, {b: list(hand.turn[b]) for b in bones})
    for bone in bones:
        hand.turn[bone] = best[1][bone]
    return best[0]


THUMB = ("MetaThumb", "Thumb1", "Thumb2")
THUMB_LIMITS = {"MetaThumb": ((-62, 25), (-40, 40), (-30, 30)), "Thumb1": ((-55, 25), (0, 0), (-18, 18)), "Thumb2": ((-72, 12), (0, 0), (0, 0))}
THUMB_NATURAL = {"MetaThumb": (-18, 0, 0), "Thumb1": (-12, 0, 0), "Thumb2": (-18, 0, 0)}
THUMB_SEEDS = ({}, {"MetaThumb": (-45, 0, 10), "Thumb1": (-30, 0, 0), "Thumb2": (-40, 0, 0)}, {"MetaThumb": (0, 0, -15), "Thumb1": (0, 0, 0), "Thumb2": (0, 0, 0)},
               {"MetaThumb": (-50, 25, -10), "Thumb1": (-10, 0, 0), "Thumb2": (-20, 0, 0)}, {"MetaThumb": (-50, -25, -10), "Thumb1": (-10, 0, 0), "Thumb2": (-20, 0, 0)})
INDEX = ("Index1", "Index2", "Index3")
INDEX_LIMITS = {"Index1": ((-75, 15), (-8, 8), (-16, 22)), "Index2": ((-100, 0), (0, 0), (0, 0)), "Index3": ((-80, 0), (0, 0), (0, 0))}
INDEX_NATURAL = {"Index1": (-22, 0, 2), "Index2": (-70, 0, 0), "Index3": (-45, 0, 0)}  # Como el del subfusil.
INDEX_SEEDS = ({}, {"Index1": (-5, 0, 10), "Index2": (-50, 0, 0), "Index3": (-30, 0, 0)}, {"Index1": (-45, 0, 0), "Index2": (-40, 0, 0), "Index3": (-30, 0, 0)})


def codo(pose, point):
    """Un punto de la cámara de brazos (Unity: x derecha, y arriba, z delante) en el espacio del arma llevada en pose (posición, giros)."""
    (position, (x, y, z)), swap = pose, Matrix(((1, 0, 0, 0), (0, 0, 1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))
    turn = Matrix.Rotation(math.radians(y), 4, 'Y') @ Matrix.Rotation(math.radians(x), 4, 'X') @ Matrix.Rotation(math.radians(z), 4, 'Z')
    return swap @ (Matrix.Translation(position) @ turn).inverted() @ Vector(point)


def muneca(hand, elbow, limits=MUNECA):
    """
    Los giros de la muñeca (grados: flexión, de lado) para que el antebrazo venga del codo, recortados a lo que da una
    muñeca. El antebrazo, visto desde la mano, va del codo a la muñeca a lo largo de +Y.
    """
    wrist = Vector((0, MUNECA_Y, 0))
    way = (wrist - hand.frame.inverted() @ Vector(elbow)).normalized()
    # way = Rw^-1 · Y con Rw = Rx(flexión) · Rz(lado): se despejan los dos ángulos.
    flex = math.degrees(math.asin(max(-1.0, min(1.0, -way.z))))
    side = math.degrees(math.atan2(way.x, way.y))
    (flex_low, flex_high), (side_low, side_high) = limits
    asked = (flex, side)
    flex, side = min(max(flex, flex_low), flex_high), min(max(side, side_low), side_high)
    if os.environ.get("HAND_DEBUG"):
        print(f"DEBUG muñeca: pedía flexión {asked[0]:.0f}, lado {asked[1]:.0f}; queda {flex:.0f}, {side:.0f}")
    return flex, side


def empunar(name, center, fingers, palm, elbow, gun, held=None, left=False, grip=(0.0, 0.350, -0.030), thumb=None, trigger=None, spreads=None, curl_start=0.0,
            solids=None, meta=None, split=(), wrist_limits=MUNECA, twist=0.0, rest_palm=True, thumb_seeds=THUMB_SEEDS, thumb_natural=THUMB_NATURAL):
    """
    Una mano empuñando (ver la cabecera). gun: árbol del arma entera; held: solo lo que se agarra (un tubo), si lo de alrededor estorba a los dedos; solids: lo mismo por dedo.
    thumb: donde va la yema del pulgar. trigger: donde va la del índice (si aprieta un gatillo). elbow: el codo.
    meta: giros de los metacarpos de los dedos (grados), para ahuecar la palma. twist: giro del antebrazo sobre sí mismo.
    split: dedos que salen aparte (<name>_<Dedo>, girados como su nudillo) para abrirlos o doblarlos en el juego.
    """
    before = arm.METACARPALS
    arm.METACARPALS = True
    rig = arm.build_armature()
    mesh = arm.build_mesh(rig, bpy.data.materials["Bone"], bpy.data.materials["Cloth"])
    arm.METACARPALS = before
    hand = Mano(rig, mesh, marco(center, fingers, palm, left, grip))
    held = held or gun
    for bone, turn in (meta or {}).items():
        hand.turn[bone] = list(turn)
    if rest_palm:
        apoyar(hand, held)
        ahuecar(hand, held)
    for finger in FINGERS:
        if finger == "Index" and trigger is not None:
            continue
        cerrar(hand, (solids or {}).get(finger, held), finger, (spreads or {}).get(finger, 0.0), curl_start)
    if trigger is not None:
        others = hand.solid([f"Middle{i}" for i in (1, 2, 3)])
        value = buscar(hand, (gun, others), INDEX, trigger, INDEX_SEEDS, INDEX_LIMITS, INDEX_NATURAL)
        if os.environ.get("HAND_DEBUG"):
            print(f"DEBUG {name} índice: {value:.1f}", hand.turn["Index1"], hand.turn["Index2"], hand.turn["Index3"])
    if isinstance(thumb, str):  # Encima de una falange, como en un puño cerrado.
        length = max(v.y for v in hand.verts[thumb])
        thumb = hand.frame @ hand.matrix(thumb) @ Vector((0, length * 0.55, YEMA * 2))
    if thumb is not None:
        others = hand.solid([f"{f}{i}" for f in FINGERS for i in (1, 2, 3)] + ["MetaIndex"])
        value = buscar(hand, (gun, others), THUMB, thumb, thumb_seeds, THUMB_LIMITS, thumb_natural)
        if os.environ.get("HAND_DEBUG"):
            print(f"DEBUG {name} pulgar: {value:.1f}", *(hand.turn[b] for b in THUMB))
    if os.environ.get("HAND_DEBUG"):
        for finger in FINGERS:
            print(f"DEBUG {name} {finger}: ", [round(hand.turn[f"{finger}{i}"][0]) for i in (1, 2, 3)], "huecos mm", [round(hand.gap(gun, b) * 1000, 1) for b in (f"Meta{finger}", f"{finger}1", f"{finger}2", f"{finger}3")])

    flex, side = muneca(hand, elbow, wrist_limits)
    hand.turn["Hand"] = [0.0, 0.0, 0.0]
    for bone in rig.pose.bones:
        bone.rotation_mode = 'XYZ'
        bone.rotation_euler = tuple(math.radians(a) for a in hand.turn[bone.name])
    turn = Matrix.Rotation(math.radians(-twist), 4, 'Y') @ Matrix.Rotation(math.radians(flex), 4, 'X') @ Matrix.Rotation(math.radians(side), 4, 'Z')
    rig.pose.bones["Hand"].rotation_euler = turn.to_euler('XYZ')
    bpy.context.view_layer.update()
    delta = rig.pose.bones["Hand"].matrix @ rig.data.bones["Hand"].matrix_local.inverted()
    rig.matrix_world = hand.frame @ delta.inverted()
    return arsenal.bake_rigged(rig, mesh, name, split, align_split=True)
