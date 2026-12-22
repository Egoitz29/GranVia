"""
Sacar el subfusil tirando de la palanca de carga (como la UMP del CS), como fotogramas clave en SmgConManos.blend,
y de ahí al juego.

    crear     Monta la toma en el .blend a partir de los números de SmgMotion (la misma animación que hace GunRig
              por código) y la guarda. Volver a ejecutarlo la rehace y pisa los retoques.
    exportar  Lleva la toma del .blend (con lo que se haya retocado) a SmgMotion.asset: GunRig la reproduce tal cual.

Desde la consola de Python de Blender, con SmgConManos.blend abierto (crear no guarda: guarda tú):
    MODO = "crear"   # o "exportar"
    exec(open(r"C:/UnityProjects/GranVia/Tools/Blender/saque_subfusil.py", encoding="utf-8").read())
O en segundo plano (crear guarda el .blend):
    blender --background Tools/Blender/SmgConManos.blend --python Tools/Blender/saque_subfusil.py -- crear
    blender --background Tools/Blender/SmgConManos.blend --python Tools/Blender/saque_subfusil.py -- exportar

Cómo está montado:
  - El vacío "Saque_Subfusil" lleva el arma entera: todas las piezas Smg... le siguen con una restricción Child Of.
    En el fotograma 1 está en el origen (el arma en reposo, como la exporta rig_flat_gun_hands.py).
  - La palanca (Smg_Bolt) y la mano izquierda (Smg_HandL_Rig) tienen sus propias claves, en el espacio del arma.
    Al juego va el objeto entero de cada una (sitio y giro), no la postura de los dedos.
  - La cámara "Camara" está donde la del juego respecto al arma en reposo (holdPosition, holdRotation): Numpad 0.
  - Marcadores: "Saque" (empieza, el arma aún fuera de la vista), "Saque lista" (llega a la mano: ya se puede disparar
    y eso corta el resto), "Saque agarra", "Saque tirada" (suena la palanca atrás), "Saque golpe" (vuelve de golpe:
    suena y la vista da un respingo) y "Saque fin". Se pueden mover; exportar lee dónde están.
  - El respingo de la vista al soltar la palanca (chargeKick) lo pone el juego, no va en la toma.
"""

import math
import os
import re
import sys

import bpy
from mathutils import Matrix, Vector

try:
    HERE = os.path.dirname(os.path.abspath(__file__))
except NameError:  # exec() desde la consola de Blender.
    HERE = r"C:/UnityProjects/GranVia/Tools/Blender"

PROJECT = os.path.abspath(os.path.join(HERE, "..", ".."))
WEAPON = "Smg"
MOTION = os.environ.get("SAQUE_ASSET") or os.path.join(PROJECT, "Assets", "_Project", "Resources", "Arsenal", WEAPON, f"{WEAPON}Motion.asset")
FPS = 60
START = 11  # Del 1 al 10, en reposo.
DRIVER = "Saque_Subfusil"
BOLT = f"{WEAPON}_Bolt"
HAND = f"{WEAPON}_HandL_Rig"
MARKERS = ("Saque", "Saque lista", "Saque agarra", "Saque tirada", "Saque golpe", "Saque fin")

# Unity (x, y, z) <-> Blender (x, z, y).
SWAP = Matrix(((1, 0, 0, 0), (0, 0, 1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))

# Los valores por defecto de GunMotion.cs (lo que no está escrito en el asset).
DEFAULTS = {
    "holdPosition": Vector((0.15, -0.165, 0.45)), "holdRotation": Vector((-1, -5, 2)),
    "joltStiffness": 230.0, "joltDamping": 0.42,
    "drawFromPosition": Vector((0.08, -0.3, -0.1)), "drawFromRotation": Vector((55, -12, -45)),
    "chargePosition": Vector((-0.04, 0.03, 0)), "chargeRotation": Vector((-6, -22, 16)),
    "chargeHandGrab": Vector((-0.075, 0.13, 0)), "chargeHandDip": 0.03, "chargeHandLead": 0.45,
    "chargeTravel": 0.055, "chargePullPosition": Vector((0, 0, -0.012)), "chargePullRotation": Vector((-2, -3, 5)),
    "chargeSnapTime": 0.045,
    "chargeJoltPosition": Vector((0, 0.18, 0.22)), "chargeJoltRotation": Vector((-60, 30, -80)),
}

# Los tiempos con los que se crea la toma (segundos). Exportar escribe en SmgMotion los de la toma (codeDrawTime,
# chargeTimes, chargeEnd), así que crear no los lee de ahí: se cambian aquí o moviendo los marcadores en Blender.
TIMING = {"codeDrawTime": 0.3, "chargeTimes": (0.1, 0.36, 0.5, 0.58), "chargeEnd": 0.98}


# --------------------------------------------------------------------------- SmgMotion.asset


def read_motion():
    values = dict(DEFAULTS)
    with open(MOTION, encoding="utf-8") as file:
        for line in file:
            match = re.match(r"  (\w+): (.+?)\s*$", line)
            if not match:
                continue
            key, text = match.groups()
            numbers = dict(re.findall(r"([xyzw]): (-?[\d.eE+-]+)", text))
            if text.startswith("{") and set(numbers) == {"x", "y", "z", "w"}:
                values[key] = tuple(float(numbers[c]) for c in "xyzw")
            elif text.startswith("{") and len(numbers) == 3:
                values[key] = Vector(tuple(float(numbers[c]) for c in "xyz"))
            else:
                try:
                    values[key] = float(text)
                except ValueError:
                    values[key] = text
    values.update(TIMING)
    return values


def write_motion(scalars, arrays):
    """Cambia o añade "  clave: valor" y "  clave:" seguido de sus "  - {...}" (las listas)."""
    with open(MOTION, encoding="utf-8", newline="") as file:
        text = file.read()
    nl = "\r\n" if "\r\n" in text else "\n"
    lines = text.split(nl)
    while lines and lines[-1] == "":
        lines.pop()
    keys = set(scalars) | set(arrays)
    kept = []
    skipping = False
    for line in lines:
        match = re.match(r"  (\w+):", line)
        if match:
            skipping = match.group(1) in keys
        elif not line.startswith("  - "):
            skipping = False
        if not skipping:
            kept.append(line)
    for key, value in scalars.items():
        kept.append(f"  {key}: {value}")
    for key, items in arrays.items():
        if items:
            kept.append(f"  {key}:")
            kept += [f"  - {item}" for item in items]
        else:
            kept.append(f"  {key}: []")
    with open(MOTION, "w", encoding="utf-8", newline="") as file:
        file.write(nl.join(kept) + nl)


def number(value):
    text = f"{value:.6g}" if abs(value) >= 1e-6 else "0"
    return "0" if text in ("-0", "0") else text


def vec3(v):
    return "{x: %s, y: %s, z: %s}" % tuple(number(c) for c in v)


def quat(q):
    return "{x: %s, y: %s, z: %s, w: %s}" % (number(q.x), number(q.y), number(q.z), number(q.w))


# --------------------------------------------------------------------------- la animación de GunRig, en Python


def smooth(t):
    """Mathf.SmoothStep(0, 1, t)."""
    t = min(max(t, 0.0), 1.0)
    return t * t * (3.0 - 2.0 * t)


def back_out(x):
    x = min(max(x, 0.0), 1.0) - 1.0
    return 1.0 + x * x * (2.4 * x + 1.4)


def unity_euler(degrees):
    """Quaternion.Euler de Unity (z, luego x, luego y) como matriz 4x4 en el espacio de Unity."""
    x, y, z = (math.radians(v) for v in degrees)
    return (Matrix.Rotation(y, 4, 'Y') @ Matrix.Rotation(x, 4, 'X') @ Matrix.Rotation(z, 4, 'Z'))


class Jolt:
    """El muelle de GunRig.Jolt."""

    def __init__(self):
        self.value = Vector()
        self.speed = Vector()

    def step(self, stiffness, damping, dt):
        frequency = math.sqrt(max(stiffness, 0.01))
        steps = max(int(math.ceil(dt * frequency / 0.4)), 1)
        h = dt / steps
        for _ in range(steps):
            self.speed += (-stiffness * self.value - 2.0 * damping * frequency * self.speed) * h
            self.value += self.speed * h


def code_draw(m):
    """
    GunRig.AnimateDraw sin cortes, fotograma a fotograma a FPS. Por fotograma, en el espacio del arma en reposo
    (Unity): el arma (matriz), la palanca (desplazamiento) y la mano de apoyo (desplazamiento).
    """
    dt = 1.0 / FPS
    draw_time = m["codeDrawTime"]
    reach_start, grab_at, pulled_at, let_go = m["chargeTimes"]
    end = m["chargeEnd"]
    snap = m["chargeSnapTime"]
    lead = min(max(m["chargeHandLead"], 0.0), 0.9)
    grab = m["chargeHandGrab"]
    hold = Matrix.Translation(m["holdPosition"]) @ unity_euler(m["holdRotation"])
    rest = hold.inverted()
    position_jolt, rotation_jolt = Jolt(), Jolt()
    grabbed = released = False
    frames = []
    count = int(math.ceil((end + 0.25) / dt)) + 1  # Un poco más: que se asiente el muelle.
    for i in range(count):
        clock = i * dt
        raise_ = min(clock / draw_time, 1.0)
        pose = 1.0 - smooth((clock - let_go - 0.05) / max(end - let_go - 0.05, 0.01))
        if clock < let_go:
            bolt = smooth((clock - grab_at) / max(pulled_at - grab_at, 0.01))
            reach = smooth((clock - reach_start) / max(grab_at - reach_start, 0.01))
            pulled = bolt
            pull = bolt
        else:
            s = min(max((clock - let_go) / snap, 0.0), 1.0)
            bolt = 1.0 - s * s
            reach = 1.0 - smooth((clock - let_go - 0.06) / max(end - let_go - 0.1, 0.01))
            pulled = 1.0
            pull = 1.0 - smooth((clock - let_go) / 0.12)
        side = smooth(reach / (1.0 - lead))
        up = smooth((reach - lead) / (1.0 - lead))
        dip = math.sin(math.pi * min(reach / 0.6, 1.0)) * m["chargeHandDip"]
        hand = Vector((grab.x * side, grab.y * up - dip, grab.z * up - m["chargeTravel"] * pulled * up))
        charge_at = m["chargePosition"] * pose + m["chargePullPosition"] * pull
        charge_turn = m["chargeRotation"] * pose + m["chargePullRotation"] * pull
        k = back_out(raise_)
        offset = m["drawFromPosition"].lerp(charge_at, k)
        euler = m["drawFromRotation"].lerp(charge_turn, k)
        if not grabbed and clock >= grab_at:
            grabbed = True
            rotation_jolt.speed += Vector((18, 0, -20))
        if not released and clock >= let_go + snap:
            released = True
            position_jolt.speed += m["chargeJoltPosition"]
            rotation_jolt.speed += m["chargeJoltRotation"]
        position_jolt.step(m["joltStiffness"], m["joltDamping"], dt)
        rotation_jolt.step(m["joltStiffness"] * 0.85, m["joltDamping"], dt)
        offset = offset + position_jolt.value
        euler = euler + rotation_jolt.value
        holder = Matrix.Translation(m["holdPosition"] + offset) @ unity_euler(euler) @ unity_euler(m["holdRotation"])
        frames.append((rest @ holder, Vector((0, 0, -m["chargeTravel"] * bolt)), hand))
    times = {"Saque": 0.0, "Saque lista": draw_time, "Saque agarra": grab_at, "Saque tirada": pulled_at,
             "Saque golpe": let_go + snap, "Saque fin": (count - 1) * dt}
    return frames, times, hold


# --------------------------------------------------------------------------- crear


def camera(scene, hold):
    """La cámara de brazos del juego (55° de campo vertical), donde queda respecto al arma en reposo."""
    obj = bpy.data.objects.get("Camara")
    if obj is None:
        data = bpy.data.cameras.new("Camara")
        obj = bpy.data.objects.new("Camara", data)
        scene.collection.objects.link(obj)
    obj.data.sensor_fit = 'VERTICAL'
    obj.data.angle_y = math.radians(55)
    obj.data.clip_start = 0.01
    eye = Matrix.Rotation(math.radians(90), 4, 'X')  # Mirando a +Y (el +Z de Unity).
    obj.matrix_world = (SWAP @ hold @ SWAP).inverted() @ eye
    scene.camera = obj
    scene.render.resolution_x, scene.render.resolution_y = 1920, 1080


def key_object(obj, frame):
    obj.keyframe_insert("location", frame=frame)
    path = {"QUATERNION": "rotation_quaternion", "AXIS_ANGLE": "rotation_axis_angle"}.get(obj.rotation_mode, "rotation_euler")
    obj.keyframe_insert(path, frame=frame)


def clear_draw(scene):
    """Quita la toma anterior (si la hay) y deja cada cosa en su sitio de reposo."""
    scene.frame_set(1)
    driver = bpy.data.objects.get(DRIVER)
    for obj in bpy.data.objects:
        for constraint in list(obj.constraints):
            if constraint.type == 'CHILD_OF' and constraint.target is driver and driver is not None:
                obj.constraints.remove(constraint)
        if "reposo_saque" in obj:
            obj.animation_data_clear()
            obj.matrix_basis = Matrix(obj["reposo_saque"])
            del obj["reposo_saque"]
    if driver is not None:
        bpy.data.objects.remove(driver)
    for marker in list(scene.timeline_markers):
        if marker.name in MARKERS:
            scene.timeline_markers.remove(marker)


def create():
    scene = bpy.context.scene
    if bpy.context.view_layer.objects.active and bpy.context.view_layer.objects.active.mode != 'OBJECT':
        bpy.ops.object.mode_set(mode='OBJECT')
    clear_draw(scene)
    m = read_motion()
    frames, times, hold = code_draw(m)

    driver = bpy.data.objects.new(DRIVER, None)
    driver.empty_display_type = 'ARROWS'
    driver.empty_display_size = 0.08
    driver.rotation_mode = 'QUATERNION'
    scene.collection.objects.link(driver)
    driver["reposo_saque"] = [list(row) for row in Matrix.Identity(4)]
    for obj in bpy.data.objects:
        if obj.parent is None and obj.name.split("_")[0] == WEAPON:
            constraint = obj.constraints.new('CHILD_OF')
            constraint.name = "Saque"
            constraint.target = driver
            constraint.inverse_matrix = Matrix.Identity(4)  # El vacío en el origen: cada pieza conserva su sitio.

    bolt = bpy.data.objects[BOLT]
    hand = bpy.data.objects[HAND]
    rest = {}
    for obj in (bolt, hand):
        obj["reposo_saque"] = [list(row) for row in obj.matrix_basis]
        rest[obj.name] = obj.location.copy()

    def put(frame, gun, bolt_offset, hand_offset):
        driver.matrix_basis = SWAP @ gun @ SWAP
        bolt.location = rest[bolt.name] + (SWAP.to_3x3() @ bolt_offset)
        hand.location = rest[hand.name] + (SWAP.to_3x3() @ hand_offset)
        for obj in (driver, bolt, hand):
            key_object(obj, frame)

    still = (Matrix.Identity(4), Vector(), Vector())
    put(1, *still)
    previous = None
    for index, (gun, bolt_offset, hand_offset) in enumerate(frames):
        driver.matrix_basis = SWAP @ gun @ SWAP
        q = driver.rotation_quaternion.copy()
        if previous is not None and q.dot(previous) < 0:
            q.negate()
        previous = q
        put(START + index, gun, bolt_offset, hand_offset)
        driver.rotation_quaternion = q
        driver.keyframe_insert("rotation_quaternion", frame=START + index)
    for obj in (driver, bolt, hand):
        for fcurve in obj.animation_data.action.fcurves if hasattr(obj.animation_data.action, "fcurves") else all_fcurves(obj):
            for key in fcurve.keyframe_points:
                key.interpolation = 'CONSTANT' if key.co.x < START else 'LINEAR'

    for name, seconds in times.items():
        scene.timeline_markers.new(name, frame=START + round(seconds * FPS))
    scene.render.fps = FPS
    scene.frame_start = 1
    scene.frame_end = START + len(frames) - 1
    camera(scene, hold)
    scene.frame_set(1)  # En reposo: así se exporta SmgToon.fbx sin pose.
    print(f"SAQUE creado: {len(frames)} fotogramas a {FPS} fps desde el {START} (" +
          ", ".join(f"{name} {START + round(s * FPS)}" for name, s in times.items()) + ")")


def all_fcurves(obj):
    """Las curvas de la acción del objeto (Blender 4.4+: capas, tiras y canales)."""
    action = obj.animation_data.action
    for layer in action.layers:
        for strip in layer.strips:
            for bag in strip.channelbags:
                yield from bag.fcurves


# --------------------------------------------------------------------------- exportar


def export():
    scene = bpy.context.scene
    markers = {m.name: m.frame for m in scene.timeline_markers if m.name in MARKERS}
    missing = [name for name in MARKERS if name not in markers]
    if missing or DRIVER not in bpy.data.objects:
        raise SystemExit(f"Falta montar la toma (saque_subfusil.py crear): {', '.join(missing) or DRIVER}.")
    fps = scene.render.fps / scene.render.fps_base
    gun, bolt, hand = (bpy.data.objects[n] for n in (WEAPON, BOLT, f"{WEAPON}_HandL"))

    def world():
        bpy.context.view_layer.update()
        return gun.matrix_world.copy(), bolt.matrix_world.copy(), hand.matrix_world.copy()

    scene.frame_set(1)
    gun_rest, bolt_rest, hand_rest = world()
    unity = lambda matrix: SWAP @ matrix @ SWAP
    data = {k: [] for k in ("drawGunPosition", "drawGunRotation", "drawBoltPosition", "drawHandPosition", "drawHandRotation")}
    previous = {}

    def add(prefix, matrix, with_rotation=True):
        location, rotation, _ = unity(matrix).decompose()
        if prefix in previous and rotation.dot(previous[prefix]) < 0:
            rotation.negate()
        previous[prefix] = rotation
        data[prefix + "Position"].append(vec3(location))
        if with_rotation:
            data[prefix + "Rotation"].append(quat(rotation))

    for frame in range(markers["Saque"], markers["Saque fin"] + 1):
        scene.frame_set(frame)
        g, b, h = world()
        delta = g @ gun_rest.inverted()  # El arma entera, desde su reposo.
        inside = delta.inverted()
        add("drawGun", delta)
        add("drawBolt", inside @ b @ bolt_rest.inverted(), with_rotation=False)
        add("drawHand", inside @ h @ hand_rest.inverted())
    scene.frame_set(1)

    m = read_motion()
    at = lambda name: (markers[name] - markers["Saque"]) / fps
    snap = m["chargeSnapTime"]
    scalars = {
        "drawSampleRate": number(fps),
        "codeDrawTime": number(max(at("Saque lista"), 0.05)),
        "chargeTimes": "{x: 0, y: %s, z: %s, w: %s}" % (number(at("Saque agarra")), number(at("Saque tirada")),
                                                        number(max(at("Saque golpe") - snap, 0.0))),
        "chargeEnd": number(at("Saque fin")),
    }
    write_motion(scalars, data)
    print(f"SAQUE exportado a {MOTION}: {len(data['drawGunPosition'])} fotogramas a {fps:g} fps; " +
          ", ".join(f"{k} {v}" for k, v in scalars.items()))


argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
mode = argv[0] if argv else globals().get("MODO", "")
if mode == "crear":
    create()
    if bpy.app.background:
        bpy.ops.wm.save_mainfile()
        print(f"SAQUE guardado {bpy.data.filepath}")
elif mode == "exportar":
    export()
else:
    raise SystemExit('Di qué hacer: MODO = "crear" o "exportar" (o -- crear / -- exportar en segundo plano).')
