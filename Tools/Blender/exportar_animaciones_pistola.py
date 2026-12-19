"""
Lleva las animaciones de PistolConManos.blend (las de VHS de animaciones_vhs.py, con lo que se haya retocado) al juego:
Assets/_Project/Resources/Arsenal/Pistol/PistolToonAnim.fbx, que GunRig reproduce si existe.

Se ejecuta dentro de Blender con el .blend abierto (consola de Python):
    exec(open(r"C:/UnityProjects/GranVia/Tools/Blender/exportar_animaciones_pistola.py", encoding="utf-8").read())
Guarda una copia de la escena tal como está (sin tocar el .blend ni guardarlo) y la exporta desde otro Blender en
segundo plano. También se puede lanzar sobre un .blend guardado:
    blender --background PistolConManos.blend --python Tools/Blender/exportar_animaciones_pistola.py -- exportar

En la copia:
  - Quita las animaciones que el juego no usa (CLIPS_FUERA: apuntar) y junta las demás.
  - Cada mano se parte en una pieza por hueso (las manos son de huesos sueltos: cada vértice va con uno solo), así
    en Unity no hace falta malla con piel: cada pieza va colgada de su hueso.
  - Todo queda en el espacio del arma en reposo (el arma en el origen en el fotograma 1), como PistolToon.fbx: el
    juego lo coloca con holdPosition y holdRotation y le suma el balanceo y el retroceso.
  - Escribe en PistolMotion los fotogramas de cada animación (anim...Frames); lo que dura cada una en el juego
    (drawTime, holsterTime, attackTime...) se ajusta en PistolMotion, no aquí.
"""

import os
import subprocess
import sys

import bpy
import bmesh
from mathutils import Matrix

try:
    HERE = os.path.dirname(os.path.abspath(__file__))
except NameError:  # exec() desde la consola de Blender.
    HERE = r"C:/UnityProjects/GranVia/Tools/Blender"
if HERE not in sys.path:
    sys.path.insert(0, HERE)

PROJECT = os.path.abspath(os.path.join(HERE, "..", ".."))
WEAPON = "Pistol"
RIGS = (f"{WEAPON}_HandR_Rig", "Recarga_HandL_Rig")
OUT = os.environ.get("PISTOLA_FBX") or os.path.join(PROJECT, "Assets", "_Project", "Resources", "Arsenal", WEAPON, f"{WEAPON}ToonAnim.fbx")
DRY = bool(os.environ.get("PISTOLA_FBX"))  # Prueba: no toca PistolMotion.
CLIPS_FUERA = ("VHS Aim", "VHS AimAttack")

# Dentro de cada animación de VHS (en fotogramas de VHS, a 30 fps; aquí van al doble): qué parte usa el juego.
# Draw: hasta que llega a la mano (desde ahí ya se puede disparar); lo de después, revisar la corredera, va aparte. Holster: sin la espera del principio.
# Attack: el pico del retroceso. Reload: cuándo sale y cuándo encaja el cargador.
DRAW_LAST = 31
HOLSTER_FIRST = 6
ATTACK_PEAK = 16
RELOAD_MAGAZINE_OUT = 12
RELOAD_MAGAZINE_IN = 26


def all_fcurves():
    for action in bpy.data.actions:
        for layer in action.layers:
            for strip in layer.strips:
                for bag in strip.channelbags:
                    yield from bag.fcurves


def segments(scene):
    """Cada marcador "VHS ..." con el último fotograma con claves antes del siguiente."""
    markers = sorted((m for m in scene.timeline_markers if m.name.startswith("VHS ")), key=lambda m: m.frame)
    keys = sorted({round(k.co.x) for fc in all_fcurves() for k in fc.keyframe_points})
    result = {}
    for i, marker in enumerate(markers):
        limit = markers[i + 1].frame if i + 1 < len(markers) else scene.frame_end + 1
        inside = [k for k in keys if marker.frame <= k < limit]
        result[marker.name] = (marker.frame, inside[-1] if inside else marker.frame)
    return result


def remove_clips(scene):
    """Quita las animaciones de CLIPS_FUERA y corre las de después para que no queden huecos."""
    for name in CLIPS_FUERA:
        found = segments(scene).get(name)
        if not found:
            continue
        start = found[0]
        others = sorted(m.frame for m in scene.timeline_markers if m.frame > start)
        end = others[0] if others else scene.frame_end + 1
        length = end - start
        for fcurve in all_fcurves():
            for key in reversed(list(fcurve.keyframe_points)):
                if start <= key.co.x < end:
                    fcurve.keyframe_points.remove(key)
            for key in fcurve.keyframe_points:
                if key.co.x >= end:
                    key.co.x -= length
                    key.handle_left.x -= length
                    key.handle_right.x -= length
            fcurve.update()
        scene.timeline_markers.remove(next(m for m in scene.timeline_markers if m.name == name))
        for marker in scene.timeline_markers:
            if marker.frame >= end:
                marker.frame -= length
        scene.frame_end -= length
        print(f"PISTOLA sin {name} ({length} fotogramas)")


def split_hand(rig):
    """La malla de la mano, en una pieza por hueso colgada de él (cada vértice va con un solo hueso)."""
    import create_death_arm as arm
    mesh = next(o for o in rig.children if o.type == 'MESH' and any(m.type == 'ARMATURE' for m in o.modifiers))
    arm.bake_light([mesh])  # Sombra de rincón con la mano abierta: en el juego se mueve.
    base = mesh.name
    groups = {g.index: g.name for g in mesh.vertex_groups}
    owner = {v.index: groups[max(v.groups, key=lambda g: g.weight).group] for v in mesh.data.vertices if v.groups}
    rig.data.pose_position = 'REST'
    bpy.context.view_layer.update()
    world = mesh.matrix_world.copy()
    for bone in rig.data.bones:
        bm = bmesh.new()
        bm.from_mesh(mesh.data)
        bm.verts.ensure_lookup_table()
        doomed = [f for f in bm.faces if owner.get(f.verts[0].index) != bone.name]
        bmesh.ops.delete(bm, geom=doomed, context='FACES')
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
        if not bm.faces:
            bm.free()
            continue
        data = bpy.data.meshes.new(f"{base}_{bone.name}")
        for material in mesh.data.materials:  # Hueso y tela: el juego los reconoce por el nombre.
            data.materials.append(material)
        bm.to_mesh(data)
        bm.free()
        piece = bpy.data.objects.new(f"{base}_{bone.name}", data)
        mesh.users_collection[0].objects.link(piece)
        piece.parent = rig
        piece.parent_type = 'BONE'
        piece.parent_bone = bone.name
        bpy.context.view_layer.update()
        piece.matrix_world = world
    bpy.data.objects.remove(mesh)
    rig.data.pose_position = 'POSE'
    bpy.context.view_layer.update()


def descendants(obj):
    for child in obj.children:
        yield child
        yield from descendants(child)


def export():
    import rig_flat_gun_hands as rigs
    scene = bpy.context.scene
    if bpy.context.view_layer.objects.active and bpy.context.view_layer.objects.active.mode != 'OBJECT':
        bpy.ops.object.mode_set(mode='OBJECT')
    remove_clips(scene)
    scene.frame_set(1)
    bpy.context.view_layer.update()
    hold = bpy.data.objects[WEAPON].matrix_world.copy()
    for name in RIGS:
        split_hand(bpy.data.objects[name])
    scene.frame_set(1)
    for name in RIGS:  # Al espacio del arma en reposo.
        rig = bpy.data.objects[name]
        rig.matrix_world = hold.inverted() @ rig.matrix_world
    bpy.context.view_layer.update()

    bpy.ops.object.select_all(action='DESELECT')
    chosen = []
    for name in RIGS:
        rig = bpy.data.objects[name]
        chosen += [rig] + list(descendants(rig))
    for obj in chosen:
        obj.hide_viewport = obj.hide_render = False
        obj.hide_set(False)
        obj.select_set(True)
    bpy.ops.export_scene.fbx(
        filepath=OUT, use_selection=True, object_types={'ARMATURE', 'EMPTY', 'MESH'},
        apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y', use_mesh_modifiers=True,
        mesh_smooth_type='FACE', colors_type='LINEAR', add_leaf_bones=False, armature_nodetype='NULL',
        bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False, bake_anim_use_all_actions=False,
        bake_anim_force_startend_keying=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.0)
    print(f"PISTOLA exportado {OUT}")

    # Dónde está cada animación en la toma del FBX (fotogramas a 60 fps, el 1 es el tiempo 0).
    found = segments(scene)
    draw = found["VHS Draw"]
    attack = found["VHS Attack"]
    reload = found["VHS Reload"]
    holster = found["VHS Holster"]
    vhs = lambda start, frame: start + (frame - 1) * 2
    pair = lambda a, b: "{x: %g, y: %g}" % (a, b)
    reload_length = reload[1] - reload[0]
    write = (lambda root, weapon, changes: print("PISTOLA (prueba)", changes)) if DRY else rigs.write_motion
    write(PROJECT, WEAPON, {
        "animFps": (f"{scene.render.fps:g}", "supportHandFollow"),
        "animIdleFrame": ("1", "animFps"),
        "animDrawFrames": (pair(draw[0], vhs(draw[0], DRAW_LAST)), "animIdleFrame"),
        "animDrawSettleEnd": (f"{draw[1]:g}", "animDrawFrames"),
        "animHolsterFrames": (pair(vhs(holster[0], HOLSTER_FIRST), holster[1]), "animDrawFrames"),
        "animAttackFrames": ("{x: %g, y: %g, z: %g}" % (attack[0], vhs(attack[0], ATTACK_PEAK), attack[1]), "animHolsterFrames"),
        "animReloadFrames": (pair(reload[0], reload[1]), "animAttackFrames"),
        "animMagazineOutAt": (f"{(vhs(reload[0], RELOAD_MAGAZINE_OUT) - reload[0]) / reload_length:.3f}", "animReloadFrames"),
        "animMagazineInAt": (f"{(vhs(reload[0], RELOAD_MAGAZINE_IN) - reload[0]) / reload_length:.3f}", "animMagazineOutAt"),
    })
    print("PISTOLA PistolMotion: " + ", ".join(f"{k} {v}" for k, v in found.items()))


def from_open_blend():
    copy = os.path.join(bpy.app.tempdir or os.environ.get("TEMP", HERE), "PistolConManos_exportar.blend")
    bpy.ops.wm.save_as_mainfile(filepath=copy, copy=True)
    script = os.path.join(HERE, "exportar_animaciones_pistola.py")
    result = subprocess.run([bpy.app.binary_path, "--background", copy, "--python", script, "--", "exportar"],
                            capture_output=True, text=True, encoding="utf-8", errors="replace")
    for line in result.stdout.splitlines():
        if line.startswith(("PISTOLA", "Traceback", "Error")) or "Error" in line:
            print(line)
    if result.returncode != 0:
        print(result.stderr[-2000:])
        raise RuntimeError("La exportación ha fallado (mira arriba).")
    os.remove(copy)


argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
if "exportar" in argv:
    export()
else:
    from_open_blend()
