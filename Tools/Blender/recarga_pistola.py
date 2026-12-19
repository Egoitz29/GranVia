"""
Recarga de la pistola para editar a mano en PistolConManos.blend (montado con rig_flat_gun_hands.py).

La mano derecha sube y apunta un poco hacia arriba, da un tirón hacia atrás (ahí la corredera se va atrás), da un golpe
hacia abajo (ahí cae el cargador), la mano izquierda (Recarga_HandL) trae otro cargador y lo mete, la corredera se suelta
y todo vuelve al reposo.

Se ejecuta dentro de Blender con el .blend abierto (Scripting > Run Script, o en la consola de Python):
    exec(open(r"C:/UnityProjects/GranVia/Tools/Blender/recarga_pistola.py", encoding="utf-8").read())
o en segundo plano:
    blender --background PistolConManos.blend --python Tools/Blender/recarga_pistola.py -- guardar
Volver a ejecutarlo rehace la recarga con las tablas de abajo y pisa lo que se haya retocado en Blender.

Lo que queda para editar (pocas claves, Bézier, con marcadores en la línea de tiempo con el nombre de cada fase):
  - Pistol_HandR_Rig, hueso Arm (Pose Mode): mueve mano y arma juntas. Giro en Euler XYZ.
  - Pistol_Slide: posición (la corredera, hacia atrás en -Y).
  - Pistol_Mag: posición y visibilidad. Cae, se oculta, y vuelve a aparecer abajo como el cargador nuevo que trae
    la mano izquierda. La mano izquierda cuelga del cargador: si mueves el cargador, la mano va con él.
  - Recarga_HandL_Rig, hueso Arm: aparta la mano izquierda del cargador cuando ya lo ha metido. Recarga_HandL y su
    esqueleto se ocultan con claves de visibilidad cuando no hacen falta.
La mano izquierda no empieza por "Pistol_": no se exporta al juego. El fotograma 1 sigue siendo el reposo que se exporta.
"""

import math
import os
import sys

import bpy
from mathutils import Matrix, Vector

try:
    HERE = os.path.dirname(os.path.abspath(__file__))
except NameError:  # exec() desde la consola de Blender.
    HERE = r"C:/UnityProjects/GranVia/Tools/Blender"
if HERE not in sys.path:
    sys.path.insert(0, HERE)

WEAPON = "Pistol"
LEFT = "Recarga_HandL"
END = 84  # Último fotograma (a 60 fps: 1,4 s).

# Mano derecha y arma: (fotograma, desplazamiento en metros respecto al reposo [derecha, delante, arriba] vistos desde
# la cámara, giro en grados [cabeceo: + boca arriba, alabeo: + parte de arriba a la derecha, guiñada: + boca a la izquierda]).
# El giro es alrededor del origen del arma (la empuñadura).
GUN = [
    (1, (0.0, 0.0, 0.0), (0, 0, 0)),             # Reposo
    (11, (-0.005, 0.0, 0.04), (24, 4, 4)),         # Sube y apunta arriba
    (15, (-0.005, -0.045, 0.05), (31, 6, 4)),      # Tirón atrás: la corredera se va atrás
    (21, (-0.005, -0.025, 0.045), (27, 6, 4)),     # Aguanta arriba
    (26, (-0.02, -0.005, 0.0), (-6, 14, -4)),      # Golpe abajo: cae el cargador
    (32, (-0.035, 0.0, 0.05), (14, 18, -10)),      # Rebote: queda de lado, a la vista, para meter el cargador
    (47, (-0.04, 0.0, 0.045), (16, 20, -10)),      # Espera el cargador
    (54, (-0.04, 0.0, 0.06), (20, 18, -10)),       # Encaja: el golpe de la mano lo sube
    (58, (-0.038, 0.0, 0.05), (16, 16, -8)),
    (62, (-0.035, -0.008, 0.055), (22, 14, -8)),   # Suelta la corredera: pequeño culatazo
    (70, (-0.012, 0.0, 0.015), (5, 6, -2)),
    (END, (0.0, 0.0, 0.0), (0, 0, 0)),           # Reposo
]

# Corredera: (fotograma, cuánto está atrás, 0..1 de slideTravel).
SLIDE = [(1, 0.0), (13, 0.0), (15, 1.0), (60, 1.0), (62, 0.0)]

# Cargador, en el espacio del arma: (fotograma, cuánto ha salido 0..1 de magazineDrop, desplazamiento extra [x, y, z]).
MAG_OUT = [(1, 0.0, (0, 0, 0)), (25, 0.0, (0, 0, 0)), (35, 1.0, (0.0, -0.03, 0.0))]  # Cae (acelerando).
MAG_HIDDEN = 35  # Fuera de la vista: se oculta un fotograma y vuelve como el cargador nuevo.
MAG_IN = [(36, 0.8, (-0.09, -0.06, 0.0)),  # La mano izquierda lo trae desde abajo a la izquierda.
          (47, 0.16, (-0.006, -0.004, 0.0)),  # Alineado bajo la empuñadura.
          (54, 0.0, (0, 0, 0))]  # Dentro.

# Mano izquierda: dónde agarra el cargador (en su espacio: x lado, y delante, z arriba; origen en su base) y cómo se va.
LEFT_GRIP = dict(origin=(0.0, 0.026, 0.012), pitch=12, yaw=-70, roll=0)
LEFT_WRIST = (0, 0, 0)
LEFT_FOREARM, LEFT_FOREARM_LIMIT = (-0.45, -0.45, -0.77), 50  # Hacia dónde va el antebrazo y cuánto puede doblar la muñeca.
LEFT_AWAY = [(56, (0, 0, 0)), (66, (-0.08, -0.06, -0.22))]  # Tras meterlo, se aparta hacia abajo (espacio del cargador).
LEFT_SHOWN = (35, 66)  # Visible de un fotograma al otro.

MARKERS = {1: "Reposo", 11: "Sube", 15: "Tiron atras (corredera)", 26: "Golpe abajo (cae cargador)",
           36: "Mano izq. trae cargador", 54: "Encaja", 60: "Suelta corredera", END: "Reposo final"}


def swap():
    return Matrix(((1, 0, 0, 0), (0, 0, 1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))


def read_motion():
    sys.path.insert(0, HERE)
    import rig_flat_gun_hands as rig_script
    return rig_script.read_motion(os.path.abspath(os.path.join(HERE, "..", "..")), WEAPON)


def clear(obj):
    if obj.animation_data:
        obj.animation_data_clear()


def set_ease(obj, frame_from, interpolation, easing='AUTO'):
    """Cambia la interpolación de las claves de obj en frame_from (el tramo que empieza ahí)."""
    action = obj.animation_data.action if obj.animation_data else None
    if action is None:
        return
    for fcurve in fcurves(obj):
        for key in fcurve.keyframe_points:
            if abs(key.co.x - frame_from) < 0.5:
                key.interpolation = interpolation
                key.easing = easing


def fcurves(obj):
    action = obj.animation_data.action
    try:
        return list(action.fcurves)
    except AttributeError:  # Blender 5: acciones por capas.
        slot = obj.animation_data.action_slot
        return [fc for layer in action.layers for strip in layer.strips for bag in strip.channelbags
                if bag.slot == slot for fc in bag.fcurves]


def constant_keys(obj, prop):
    for fcurve in fcurves(obj):
        if fcurve.data_path == prop:
            for key in fcurve.keyframe_points:
                key.interpolation = 'CONSTANT'


def key_hidden(obj, frame, hidden):
    obj.hide_viewport = obj.hide_render = hidden
    obj.keyframe_insert("hide_viewport", frame=frame)
    obj.keyframe_insert("hide_render", frame=frame)


def rotation(angles):
    """Giro en el espacio de la cámara (Blender: x derecha, y delante, z arriba) a partir de (cabeceo, alabeo, guiñada)."""
    pitch, roll, yaw = (math.radians(a) for a in angles)
    return Matrix.Rotation(yaw, 4, 'Z') @ Matrix.Rotation(roll, 4, 'Y') @ Matrix.Rotation(pitch, 4, 'X')


def around(point, turn):
    return Matrix.Translation(point) @ turn @ Matrix.Translation(-point)


def redirect_forearm(rig, direction, limit):
    """Gira el antebrazo desde la muñeca hacia direction (en el espacio del esqueleto) sin mover la mano."""
    bpy.context.view_layer.update()
    arm_bone, hand = rig.pose.bones["Arm"], rig.pose.bones["Hand"]
    hand_matrix = hand.matrix.copy()
    wrist = hand.head.copy()
    current = (arm_bone.head - wrist).normalized()
    angle = min(current.angle(direction), math.radians(limit))
    turn = Matrix.Rotation(angle, 4, current.cross(direction).normalized())
    arm_bone.matrix = around(wrist, turn) @ arm_bone.matrix
    bpy.context.view_layer.update()
    hand.matrix = hand_matrix
    bpy.context.view_layer.update()


def build_left_hand(mag):
    """La mano izquierda agarrando el cargador, colgada de él (Recarga_HandL_Rig con su malla Recarga_HandL)."""
    import create_arsenal as arsenal
    import create_death_arm as arm
    import create_hands_toon as hands
    from mathutils.bvhtree import BVHTree
    arm.PartBuilder = hands.ToonBuilder
    arm.METACARPALS = True
    for name in (LEFT, LEFT + "_Rig"):
        if name in bpy.data.objects:
            bpy.data.objects.remove(bpy.data.objects[name])
    if bpy.context.object is not None and bpy.context.object.mode != 'OBJECT':
        bpy.ops.object.mode_set(mode='OBJECT')
    # El cargador en su propio espacio: la mano se monta ahí y luego se cuelga de él.
    tree = BVHTree.FromPolygons([v.co.copy() for v in mag.data.vertices], [tuple(p.vertices) for p in mag.data.polygons])
    mesh = arsenal.hand(LEFT, arsenal.frame(**LEFT_GRIP), arsenal.FIST, left=True, wrist=LEFT_WRIST, fit=tree, keep_rig=True)
    rig = bpy.data.objects[LEFT + "_Rig"]
    place = rig.matrix_world.copy()
    # El antebrazo, desde la muñeca hacia abajo, atrás y a la izquierda (hacia el hombro izquierdo).
    redirect_forearm(rig, (place.to_3x3().inverted() @ Vector(LEFT_FOREARM)).normalized(), LEFT_FOREARM_LIMIT)
    rig.parent = mag
    rig.matrix_parent_inverse = Matrix.Identity(4)
    rig.matrix_basis = place
    rig.show_in_front = False
    return rig, mesh


def main(save=False):
    scene = bpy.context.scene
    m = read_motion()
    gun = bpy.data.objects[WEAPON]
    rig = bpy.data.objects[f"{WEAPON}_HandR_Rig"]
    mag = bpy.data.objects[f"{WEAPON}_Mag"]
    slide = bpy.data.objects[f"{WEAPON}_Slide"]
    if gun.parent != rig:
        raise SystemExit("Monta antes la pistola con rig_flat_gun_hands.py (reload) : el arma tiene que colgar de la mano.")

    # Reposo: lo que hay en el fotograma 1.
    scene.frame_set(1)
    bpy.context.view_layer.update()
    hold = gun.matrix_world.copy()
    rig_world = rig.matrix_world.copy()
    arm_bone = rig.pose.bones["Arm"]
    arm_rest = arm_bone.matrix.copy()
    mag_rest = Vector(mag["reposo"])
    slide_rest = Vector(slide["reposo"])
    for obj in (rig, mag, slide):
        clear(obj)
    mag.location = mag_rest
    slide.location = slide_rest
    mag.hide_viewport = mag.hide_render = False

    bpy.context.preferences.edit.keyframe_new_interpolation_type = 'BEZIER'
    bpy.context.preferences.edit.keyframe_new_handle_type = 'AUTO_CLAMPED'

    # Mano derecha con el arma: el hueso Arm lleva el brazo (desplazamiento y alabeo) y Hand la muñeca (cabeceo y
    # guiñada, el gesto del vídeo). En Euler para que se editen fácil.
    hand_bone = rig.pose.bones["Hand"]
    hand_bone.rotation_mode = 'XYZ'
    hand_rest = hand_bone.rotation_euler.copy()
    wrist_rest = rig_world @ hand_bone.head
    arm_bone.rotation_mode = 'XYZ'
    previous = {}

    def key(bone, frame):
        euler = bone.matrix_basis.to_euler('XYZ', previous[bone.name]) if bone.name in previous else bone.matrix_basis.to_euler('XYZ')
        bone.rotation_euler = previous[bone.name] = euler
        if bone == arm_bone:
            bone.keyframe_insert("location", frame=frame, group=bone.name)
        bone.keyframe_insert("rotation_euler", frame=frame, group=bone.name)

    for frame, offset, (pitch, roll, yaw) in GUN:
        hand_bone.rotation_euler = hand_rest
        move = Matrix.Translation(offset) @ around(wrist_rest, rotation((0, roll, 0)))
        arm_bone.matrix = rig_world.inverted() @ move @ rig_world @ arm_rest
        bpy.context.view_layer.update()
        key(arm_bone, frame)
        wrist = rig_world @ hand_bone.head
        hand_bone.matrix = rig_world.inverted() @ around(wrist, rotation((pitch, 0, yaw))) @ rig_world @ hand_bone.matrix
        bpy.context.view_layer.update()
        key(hand_bone, frame)

    # Corredera.
    back = Vector((0, -m.get("slideTravel", 0.04), 0))
    for frame, travel in SLIDE:
        slide.location = slide_rest + back * travel
        slide.keyframe_insert("location", frame=frame)
    set_ease(slide, SLIDE[1][0], 'LINEAR')
    set_ease(slide, SLIDE[3][0], 'LINEAR')

    # Cargador: cae, se oculta un fotograma y vuelve como el nuevo.
    drop = swap().to_3x3() @ m["magazineDrop"]
    for frame, out, extra in MAG_OUT + MAG_IN:
        mag.location = mag_rest + drop * out + Vector(extra)
        mag.keyframe_insert("location", frame=frame)
    set_ease(mag, MAG_OUT[1][0], 'QUAD', 'EASE_IN')  # Cae acelerando.
    set_ease(mag, MAG_OUT[2][0], 'CONSTANT')  # Salto al cargador nuevo.
    key_hidden(mag, 1, False)
    key_hidden(mag, MAG_HIDDEN, True)
    key_hidden(mag, MAG_HIDDEN + 1, False)
    constant_keys(mag, "hide_viewport")
    constant_keys(mag, "hide_render")

    # Mano izquierda, colgada del cargador.
    left_rig, left_mesh = build_left_hand(mag)
    bpy.context.view_layer.update()
    left_arm = left_rig.pose.bones["Arm"]
    left_arm.rotation_mode = 'XYZ'
    left_rest = left_arm.matrix.copy()
    place = left_rig.matrix_basis.copy()
    for frame, offset in LEFT_AWAY:
        left_arm.matrix = place.inverted() @ Matrix.Translation(offset) @ place @ left_rest
        left_arm.keyframe_insert("location", frame=frame, group="Arm")
        left_arm.keyframe_insert("rotation_euler", frame=frame, group="Arm")
    shown_from, shown_to = LEFT_SHOWN
    for obj in (left_rig, left_mesh):
        key_hidden(obj, 1, True)
        key_hidden(obj, shown_from, False)
        key_hidden(obj, shown_to + 1, True)
        constant_keys(obj, "hide_viewport")
        constant_keys(obj, "hide_render")

    # Marcadores con el nombre de cada fase.
    for marker in list(scene.timeline_markers):
        if marker.name in MARKERS.values():
            scene.timeline_markers.remove(marker)
    for frame, name in MARKERS.items():
        scene.timeline_markers.new(name, frame=frame)

    scene.frame_start, scene.frame_end = 1, END
    scene.render.fps = 60
    scene.frame_set(1)
    print(f"RECARGA lista: {END} fotogramas a 60 fps")
    if save:
        bpy.ops.wm.save_mainfile()
        print(f"RECARGA guardado {bpy.data.filepath}")


argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
main(save="guardar" in argv)
