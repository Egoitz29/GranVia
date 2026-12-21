"""
Las animaciones de la pistola de VHS (Arms Pistol.fbx y Pistol.fbx de C:/UnityProjects/VHS/Assets/Weapons/Pistol)
pasadas a nuestras manos y nuestra pistola en PistolConManos.blend.

Se ejecuta dentro de Blender con el .blend abierto (consola de Python):
    exec(open(r"C:/UnityProjects/GranVia/Tools/Blender/animaciones_vhs.py", encoding="utf-8").read())
o en segundo plano:
    blender --background PistolConManos.blend --python Tools/Blender/animaciones_vhs.py -- guardar

Primero lee los FBX de VHS en otro Blender en segundo plano (no se importa nada en la escena) y guarda lo que hace
falta en vhs_pistol.json; después monta todas las animaciones una detrás de otra en la línea de tiempo, a 60 fps,
con un marcador al principio de cada una (VHS Idle, VHS Draw, VHS Aim...). El fotograma 1 es Idle: el reposo que se
exporta, igual que antes.

Cómo se adapta a nuestro modelo:
  - El arma sigue el movimiento del arma de VHS respecto a su cámara, pero partiendo de nuestro reposo
    (holdPosition): solo se copia cuánto se mueve y gira.
  - La mano derecha no suelta nunca nuestra empuñadura: va con el arma, con nuestros dedos ajustados al arma, y de
    VHS solo copia cuánto se doblan (el índice al disparar) y hacia dónde va el antebrazo (la muñeca).
  - La mano izquierda (Recarga_HandL: no se exporta) se coloca donde VHS la pone respecto al arma, escalada a nuestra
    pistola, con la flexión de sus dedos.
  - Corredera, cargador y gatillo copian el recorrido de los de VHS, escalado a nuestra pistola.
Las claves se reducen a las que hacen falta (Bézier) para poder retocarlas: hueso Arm y Hand y dedos de cada mano,
Pistol_Slide, Pistol_Mag y Pistol_Trigger. Volver a ejecutarlo rehace todo y pisa lo retocado.
"""

import json
import math
import os
import subprocess
import sys

import bpy
from mathutils import Euler, Matrix, Quaternion, Vector

try:
    HERE = os.path.dirname(os.path.abspath(__file__))
except NameError:  # exec() desde la consola de Blender.
    HERE = r"C:/UnityProjects/GranVia/Tools/Blender"
if HERE not in sys.path:
    sys.path.insert(0, HERE)

VHS = r"C:/UnityProjects/VHS/Assets/Weapons/Pistol"
SAMPLES = os.path.join(HERE, "vhs_pistol.json")
WEAPON = "Pistol"
LEFT = "Recarga_HandL"

# (clip de Unity, acción de los brazos, acción de la pistola), en el orden en que van en la línea de tiempo.
CLIPS = [("Idle", "Arms Pistol Idle", "Pistol Arms Idle"),
         ("Draw", "Arms Pistol Equip", "Pistol Arms Equip"),
         ("Aim", "Arms Pistol Aim", "Pistol Arms Aim"),
         ("Attack", "Arms Pistol Attack", "Pistol Arms Attack"),
         ("AimAttack", "Arms Pistol AimAttack", "Pistol Arms AimAttack"),
         ("Reload", "Arms Pistol Reload", "Pistol Arms Reload"),
         ("Holster", "Arms Pistol Hide", "Pistol Arms Hide")]
IDLE_LENGTH = 10  # Idle es una sola postura: la dejamos 10 fotogramas.
GAP = 20  # Fotogramas entre una animación y la siguiente.
STEP = 2  # VHS va a 30 fps y nosotros a 60.

# De la pistola de VHS (espacio de su hueso Root: y delante, z arriba) a la nuestra (espacio del arma): nuestra es
# SCALE veces más grande y su origen está OFFSET más allá (se igualan lo alto y lo largo de las dos).
SCALE = 1.1
OFFSET = Vector((0.0, -0.008, 0.041))

# Dedos: hueso nuestro <- hueso de VHS (sin .R / .L). La flexión es el ángulo con el hueso anterior.
FINGERS = {"Index1": "f_index.01", "Index2": "f_index.02", "Index3": "f_index.03",
           "Middle1": "f_middle.01", "Middle2": "f_middle.02", "Middle3": "f_middle.03",
           "Ring1": "f_ring.01", "Ring2": "f_ring.02", "Ring3": "f_ring.03",
           "Pinky1": "f_pinky.01", "Pinky2": "f_pinky.02", "Pinky3": "f_pinky.03",
           "Thumb1": "thumb.02", "Thumb2": "thumb.03"}

# Reducción de claves: error admitido al quitar una (radianes; los metros cuentan /LOCATION_UNIT).
TOLERANCE = 0.012

# El antebrazo derecho: 0 copia cómo dobla VHS la muñeca respecto al arma; 1, cómo se mueve el antebrazo visto desde
# la cámara (el codo no se dispara hacia arriba cuando el arma gira de lado).
FOREARM_FROM_CAMERA = 1.0
FOREARM_BLEND_ANGLE = 25  # Grados de giro a partir de los que el antebrazo va del todo donde lo pone VHS.
LOCATION_UNIT = 0.15


# --------------------------------------------------------------------------- muestreo de VHS (Blender en segundo plano)


def matrix_list(m):
    return [list(row) for row in m]


def sample_vhs(out):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    for name in ("Arms Pistol.fbx", "Pistol.fbx"):
        bpy.ops.import_scene.fbx(filepath=os.path.join(VHS, name))
    arms, pistol = bpy.data.objects["Arms"], bpy.data.objects["Pistol"]
    scene = bpy.context.scene

    def use(obj, action_name):
        action = next(a for a in bpy.data.actions if a.name.endswith("|" + action_name))
        obj.animation_data_create()
        obj.animation_data.action = action
        obj.animation_data.action_slot = action.slots[0]
        return action

    def bend(pose, name):
        bone = pose[name]
        return (bone.parent.tail - bone.parent.head).angle(bone.tail - bone.head)

    rest = {}
    for side in "RL":
        for ours, theirs in FINGERS.items():
            bone = arms.data.bones[f"{theirs}.{side}"]
            rest[f"{side}{ours}"] = bone.parent.vector.angle(bone.vector)

    data = {"fps": scene.render.fps, "rest_bends": rest, "clips": {}}
    for clip, arms_action, pistol_action in CLIPS:
        start, end = (int(v) for v in use(arms, arms_action).frame_range)
        use(pistol, pistol_action)
        frames = []
        for frame in range(start, end + 1):
            scene.frame_set(frame)
            world = lambda obj, bone: obj.matrix_world @ obj.pose.bones[bone].matrix
            head = lambda bone: list(arms.matrix_world @ arms.pose.bones[bone].head)
            sample = {"camera": head("camera"),
                      "root": matrix_list(world(pistol, "Root")),
                      "magazine": matrix_list(world(pistol, "Magazine")),
                      "slide": matrix_list(world(pistol, "Slide")),
                      "trigger": matrix_list(world(pistol, "Trigger")),
                      "magazine_scale": pistol.pose.bones["Magazine"].scale[0]}
            for side in "RL":
                sample[f"wrist{side}"] = head(f"hand.{side}")
                sample[f"elbow{side}"] = head(f"forearm.{side}")
                sample[f"knuckleIndex{side}"] = head(f"f_index.01.{side}")
                sample[f"knuckleMiddle{side}"] = head(f"f_middle.01.{side}")
                sample[f"knucklePinky{side}"] = head(f"f_pinky.01.{side}")
                sample[f"bends{side}"] = {ours: bend(arms.pose.bones, f"{theirs}.{side}") for ours, theirs in FINGERS.items()}
            frames.append(sample)
        data["clips"][clip] = frames
    with open(out, "w", encoding="utf-8") as file:
        json.dump(data, file)
    print(f"VHS muestras en {out}")


def load_samples():
    if not os.path.exists(SAMPLES):
        script = os.path.join(HERE, "animaciones_vhs.py")
        subprocess.run([bpy.app.binary_path, "--background", "--factory-startup", "--python", script, "--", "muestrear"], check=True)
    with open(SAMPLES, encoding="utf-8") as file:
        return json.load(file)


# --------------------------------------------------------------------------- utilidades


def frame_of(a, l):
    """Base ortonormal (x = a, z = a × l) a partir de la dirección de la mano y de su lado."""
    x = a.normalized()
    z = a.cross(l).normalized()
    return Matrix((x, z.cross(x), z)).transposed()


def rigid(m):
    """La matriz sin escala."""
    location, rotation, _ = m.decompose()
    return Matrix.Translation(location) @ rotation.to_matrix().to_4x4()


def around(point, turn):
    return Matrix.Translation(point) @ turn @ Matrix.Translation(-point)


def fcurves(obj):
    action = obj.animation_data.action
    slot = obj.animation_data.action_slot
    return [fc for layer in action.layers for strip in layer.strips for bag in strip.channelbags
            if bag.slot == slot for fc in bag.fcurves]


def reduce(frames, values):
    """Las claves que hacen falta (Douglas-Peucker): ningún valor se aparta más de TOLERANCE de la recta entre claves."""
    keep = {0, len(frames) - 1}
    stack = [(0, len(frames) - 1)]
    while stack:
        a, b = stack.pop()
        worst, where = 0.0, None
        for i in range(a + 1, b):
            t = (frames[i] - frames[a]) / (frames[b] - frames[a])
            error = max(abs(values[i][c] - (values[a][c] * (1 - t) + values[b][c] * t)) for c in range(len(values[i])))
            if error > worst:
                worst, where = error, i
        if where is not None and worst > TOLERANCE:
            keep.add(where)
            stack += [(a, where), (where, b)]
    return sorted(keep)


class Track:
    """Las posturas de un objeto fotograma a fotograma; al final se guardan solo las claves que hacen falta."""

    def __init__(self, obj):
        self.obj = obj
        self.poses = []  # Por fotograma: (fotograma, {ruta: valores}).

    def add(self, frame, channels):
        self.poses.append((frame, channels))

    def write(self, segments):
        obj = self.obj
        for start, end in segments:  # Cada animación por su cuenta: la última clave aguanta hasta la siguiente.
            chunk = [p for p in self.poses if start <= p[0] <= end]
            frames = [p[0] for p in chunk]
            values = []
            for _, channels in chunk:
                row = []
                for path, v in channels.items():
                    unit = LOCATION_UNIT if path.endswith("location") else 1.0
                    row += [x / unit for x in v]
                values.append(row)
            for i in reduce(frames, values):
                frame, channels = chunk[i]
                for path, v in channels.items():
                    target, prop = path.rsplit(".", 1) if "." in path else ("", path)
                    owner = obj.path_resolve(target) if target else obj
                    setattr(owner, prop, v if len(v) > 1 else v[0])
                    group = target.split('"')[1] if '"' in target else None
                    if group:
                        obj.keyframe_insert(path, frame=frame, group=group)
                    else:
                        obj.keyframe_insert(path, frame=frame)
        for fcurve in fcurves(obj):
            for key in fcurve.keyframe_points:
                key.interpolation = 'BEZIER'
                key.handle_left_type = key.handle_right_type = 'AUTO_CLAMPED'
                if any(abs(key.co.x - end) < 0.5 for _, end in segments) or fcurve.data_path.startswith("hide"):
                    key.interpolation = 'CONSTANT'
            fcurve.update()


# --------------------------------------------------------------------------- nuestra escena


def build_left_hand():
    import create_arsenal as arsenal
    import create_death_arm as arm
    import create_hands_toon as hands
    arm.PartBuilder = hands.ToonBuilder
    arm.METACARPALS = True
    for name in (LEFT, LEFT + "_Rig"):
        if name in bpy.data.objects:
            bpy.data.objects.remove(bpy.data.objects[name])
    if bpy.context.object is not None and bpy.context.object.mode != 'OBJECT':
        bpy.ops.object.mode_set(mode='OBJECT')
    mesh = arsenal.hand(LEFT, Matrix.Identity(4), {}, left=True, keep_rig=True)
    rig = bpy.data.objects[LEFT + "_Rig"]
    rig.parent = None
    rig.matrix_world = Matrix.Diagonal((-1, 1, 1, 1))  # La izquierda es la derecha en espejo; se mueve con sus huesos.
    rig.show_in_front = False
    for bone in rig.pose.bones:
        bone.rotation_mode = 'XYZ'
        bone.rotation_euler = (0, 0, 0)
    return rig, mesh


def hand_frame_local(rig):
    """Dirección de la mano (muñeca -> nudillo del medio) y su lado (meñique -> índice), en el espacio del hueso Hand."""
    bones = rig.data.bones
    inverse = bones["Hand"].matrix_local.inverted().to_3x3()
    a = inverse @ (bones["Middle1"].head_local - bones["Hand"].head_local)
    l = inverse @ (bones["Index1"].head_local - bones["Pinky1"].head_local)
    return frame_of(a, l)


def pose_arm(rig, wrist, hand_rotation, forearm, rest):
    """
    Coloca Arm y Hand (en el espacio del esqueleto): la muñeca en wrist, la mano con hand_rotation y el antebrazo hacia
    forearm (de la muñeca al codo). rest: (Arm, Hand) en reposo, para que el antebrazo no se retuerza de más.
    """
    arm_bone, hand = rig.pose.bones["Arm"], rig.pose.bones["Hand"]
    arm_rest, hand_rest = rest
    # El antebrazo va con la mano (como en reposo) y luego se dobla en la muñeca hacia donde toca.
    follow = hand_rotation @ hand_rest.to_3x3().inverted() @ arm_rest.to_3x3()
    along = follow @ Vector((0, 1, 0))
    turn = along.rotation_difference(-forearm.normalized()).to_matrix()
    rotation = turn @ follow
    length = (arm_rest.translation - hand_rest.translation).length
    head = wrist - (rotation @ Vector((0, 1, 0))) * length
    arm_bone.matrix = Matrix.Translation(head) @ rotation.to_4x4()
    bpy.context.view_layer.update()
    hand.matrix = Matrix.Translation(wrist) @ hand_rotation.to_4x4()
    bpy.context.view_layer.update()


def euler_of(bone, previous):
    euler = bone.matrix_basis.to_euler('XYZ', previous.get(bone.name)) if bone.name in previous else bone.matrix_basis.to_euler('XYZ')
    previous[bone.name] = euler
    return list(euler)


def main(save=False):
    data = load_samples()
    scene = bpy.context.scene
    gun = bpy.data.objects[WEAPON]
    rig = bpy.data.objects[f"{WEAPON}_HandR_Rig"]
    mag = bpy.data.objects[f"{WEAPON}_Mag"]
    slide = bpy.data.objects[f"{WEAPON}_Slide"]
    trigger = bpy.data.objects[f"{WEAPON}_Trigger"]
    if gun.parent != rig:
        raise SystemExit("Monta antes la pistola con rig_flat_gun_hands.py (reload): el arma tiene que colgar de la mano.")

    # Nuestro reposo: lo que hay en el fotograma 1.
    scene.frame_set(1)
    bpy.context.view_layer.update()
    hold = gun.matrix_world.copy()
    rig_world = rig.matrix_world.copy()
    for bone in rig.pose.bones:
        bone.rotation_mode = 'XYZ' if bone.name in FINGERS or bone.name in ("Arm", "Hand") else bone.rotation_mode
    rest_r = (rig.pose.bones["Arm"].matrix.copy(), rig.pose.bones["Hand"].matrix.copy())
    hand_world_rest = rig_world @ rest_r[1]
    forearm_rest = (rig_world @ rest_r[0].translation) - (rig_world @ rest_r[1].translation)  # Muñeca -> codo.
    fingers_rest = {name: rig.pose.bones[name].rotation_euler.copy() for name in FINGERS}
    mag_rest, slide_rest = Vector(mag["reposo"]), Vector(slide["reposo"])
    if "reposo" not in trigger:
        trigger["reposo"] = list(trigger.rotation_euler)
    trigger_rest = Matrix.Translation(trigger.location) @ trigger.matrix_basis.to_3x3().to_4x4()
    trigger_rest_euler = Euler(trigger["reposo"])
    trigger.rotation_euler = trigger_rest_euler
    for obj in (rig, mag, slide, trigger):
        obj.animation_data_clear()
    if "cargador_guiado" in mag:
        del mag["cargador_guiado"]  # Se vuelve a guiar al acabar (encajar_cargador.py).
    if "cargador_soltado" in mag:
        del mag["cargador_soltado"]  # Se vuelve a soltar al acabar (soltar_cargador.py).
    mag.location, slide.location = mag_rest, slide_rest
    mag.hide_viewport = mag.hide_render = False

    left_rig, left_mesh = build_left_hand()
    bpy.context.view_layer.update()
    left_world = left_rig.matrix_world.copy()
    rest_l = (left_rig.pose.bones["Arm"].matrix.copy(), left_rig.pose.bones["Hand"].matrix.copy())
    left_local = hand_frame_local(left_rig)
    bones = left_rig.data.bones
    left_knuckle = bones["Hand"].matrix_local.inverted().to_3x3() @ (bones["Middle1"].head_local - bones["Hand"].head_local)

    # De la escena de VHS a nuestra cámara: su cámara mira a -Y; la nuestra está en el origen mirando a +Y.
    flip = Matrix.Rotation(math.pi, 4, 'Z')
    idle = data["clips"]["Idle"][0]
    to_camera = lambda s: flip @ Matrix.Translation(-Vector(s["camera"]))
    root0 = rigid(to_camera(idle) @ Matrix(idle["root"]))
    root0_rotation = root0.to_3x3()

    def forearm_in_gun(s, side):
        root = Matrix(s["root"]).to_3x3().normalized()
        return root.inverted() @ (Vector(s[f"elbow{side}"]) - Vector(s[f"wrist{side}"]))

    forearm0 = forearm_in_gun(idle, "R")
    forearm_world0 = to_camera(idle).to_3x3() @ (Vector(idle["elbowR"]) - Vector(idle["wristR"]))
    bends0 = idle["bendsR"]
    rest_bends = data["rest_bends"]

    tracks = {obj.name: Track(obj) for obj in (rig, left_rig, mag, slide, trigger)}
    previous_r, previous_l = {}, {}
    segments, markers = [], []
    start = 1
    for clip, _, _ in CLIPS:
        samples = data["clips"][clip]
        if clip == "Idle":
            samples = [samples[0]] * (IDLE_LENGTH // STEP + 1)
        markers.append((start, f"VHS {clip}"))
        for index, s in enumerate(samples):
            frame = start + index * STEP
            camera = to_camera(s)
            root_full = Matrix(s["root"])
            root = rigid(camera @ root_full)
            # El arma: lo que se mueve y gira la de VHS, desde nuestro reposo.
            turn = (root.to_3x3() @ root0_rotation.inverted()).to_4x4()
            target = Matrix.Translation(root.translation - root0.translation) @ around(hold.translation, turn) @ hold
            gun_rotation = target.to_3x3().normalized()

            def point(p):  # Un punto de VHS (mundo) en nuestra escena, respecto al arma.
                local = root_full.inverted() @ Vector(p)
                return target @ (local * SCALE + OFFSET)

            def direction(d):
                return gun_rotation @ (root_full.to_3x3().normalized().inverted() @ Vector(d))

            # Mano derecha: agarra nuestra empuñadura; la muñeca se dobla como la de VHS respecto al arma.
            hand_world = target @ hold.inverted() @ hand_world_rest
            bend = forearm0.rotation_difference(forearm_in_gun(s, "R"))
            in_gun = gun_rotation @ (bend.to_matrix() @ (hold.to_3x3().normalized().inverted() @ forearm_rest))
            # Mezcla: el antebrazo de VHS respecto al arma (muñeca) o respecto a la cámara (hombro quieto).
            seen = forearm_world0.rotation_difference(camera.to_3x3() @ (Vector(s["elbowR"]) - Vector(s["wristR"])))
            follow = forearm_rest.rotation_difference(in_gun).slerp(seen, FOREARM_FROM_CAMERA)
            forearm = follow @ forearm_rest
            # Cuanto más se aparta VHS del reposo, más se lleva el antebrazo a donde lo pone VHS visto desde la cámara.
            seen_now = camera.to_3x3() @ (Vector(s["elbowR"]) - Vector(s["wristR"]))
            weight = min(1.0, seen.angle / math.radians(FOREARM_BLEND_ANGLE))
            forearm = forearm.rotation_difference(seen_now).slerp(Quaternion(), 1.0 - weight) @ forearm
            local_hand = rig_world.inverted() @ hand_world
            pose_arm(rig, local_hand.translation, local_hand.to_3x3().normalized(), rig_world.to_3x3().inverted() @ forearm, rest_r)
            channels = {'pose.bones["Arm"].location': list(rig.pose.bones["Arm"].location),
                        'pose.bones["Arm"].rotation_euler': euler_of(rig.pose.bones["Arm"], previous_r),
                        'pose.bones["Hand"].rotation_euler': euler_of(rig.pose.bones["Hand"], previous_r)}
            for name in FINGERS:
                curl = s["bendsR"][name] - bends0[name]
                euler = fingers_rest[name].copy()
                euler.x -= curl
                channels[f'pose.bones["{name}"].rotation_euler'] = list(euler)
            tracks[rig.name].add(frame, channels)

            # Mano izquierda: donde la pone VHS respecto al arma.
            knuckle = left_world.inverted() @ point(s["knuckleMiddleL"])  # Se coloca por los nudillos: ahí toca.
            a = direction(Vector(s["knuckleMiddleL"]) - Vector(s["wristL"]))
            l = direction(Vector(s["knuckleIndexL"]) - Vector(s["knucklePinkyL"]))
            inverse = left_world.to_3x3().inverted()
            hand_rotation = frame_of(inverse @ a, inverse @ l) @ left_local.inverted()
            forearm_l = inverse @ direction(Vector(s["elbowL"]) - Vector(s["wristL"]))
            pose_arm(left_rig, knuckle - hand_rotation @ left_knuckle, hand_rotation, forearm_l, rest_l)
            channels = {'pose.bones["Arm"].location': list(left_rig.pose.bones["Arm"].location),
                        'pose.bones["Arm"].rotation_euler': euler_of(left_rig.pose.bones["Arm"], previous_l),
                        'pose.bones["Hand"].rotation_euler': euler_of(left_rig.pose.bones["Hand"], previous_l)}
            for name in FINGERS:
                channels[f'pose.bones["{name}"].rotation_euler'] = [-(s["bendsL"][name] - rest_bends["L" + name]), 0.0, 0.0]
            tracks[left_rig.name].add(frame, channels)

            # Piezas: el recorrido de las de VHS respecto a su arma, escalado.
            def offset(key):
                now = (root_full.inverted() @ Matrix(s[key])).translation
                was = (Matrix(idle["root"]).inverted() @ Matrix(idle[key])).translation
                return (now - was) * SCALE

            tracks[mag.name].add(frame, {"location": list(mag_rest + offset("magazine")),
                                         "hide_viewport": [s["magazine_scale"] < 0.5], "hide_render": [s["magazine_scale"] < 0.5]})
            tracks[slide.name].add(frame, {"location": list(slide_rest + offset("slide"))})
            now = (root_full.inverted() @ Matrix(s["trigger"])).to_quaternion()
            was = (Matrix(idle["root"]).inverted() @ Matrix(idle["trigger"])).to_quaternion()
            delta = now @ was.inverted()  # Giro del gatillo en el espacio del arma.
            angle = delta.angle if delta.axis.x >= 0 else -delta.angle
            if angle > math.pi:
                angle -= 2 * math.pi
            pulled = Matrix.Rotation(angle, 4, 'X') @ trigger_rest.to_3x3().to_4x4()
            tracks[trigger.name].add(frame, {"rotation_euler": list(pulled.to_euler('XYZ', trigger_rest_euler))})
        end = start + (len(samples) - 1) * STEP
        segments.append((start, end))
        start = end + GAP

    for track in tracks.values():
        track.write(segments)

    for marker in list(scene.timeline_markers):
        scene.timeline_markers.remove(marker)
    for frame, name in markers:
        scene.timeline_markers.new(name, frame=frame)
    scene.frame_start, scene.frame_end = 1, segments[-1][1]
    scene.render.fps = 60
    import encajar_cargador  # El cargador recto por nuestra empuñadura (el eje de VHS es otro).
    encajar_cargador.run()
    import soltar_cargador  # El cargador viejo cae hasta salir de la pantalla.
    soltar_cargador.run()
    scene.frame_set(1)
    print("VHS animaciones: " + ", ".join(f"{name} {a}-{b}" for (a, b), (_, name) in zip(segments, markers)))
    if save:
        bpy.ops.wm.save_mainfile()
        print(f"VHS guardado {bpy.data.filepath}")


argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
if "muestrear" in argv:
    sample_vhs(SAMPLES)
else:
    main(save="guardar" in argv)
