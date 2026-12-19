"""
Que el cargador entre y salga recto por la empuñadura en la recarga de PistolConManos.blend.

Las animaciones de VHS (animaciones_vhs.py) mueven el cargador por el eje de su pistola, que no es el de la nuestra: al
meterlo llega torcido y de lado y atraviesa la empuñadura unos fotogramas. Esto corrige las claves que haya (también
las retocadas a mano): mientras el cargador está dentro de la empuñadura o cerca, solo se mueve a lo largo de su eje, y
la mano izquierda, si lo lleva, se corre lo mismo para no soltarlo. Lejos de la pistola se queda como estaba.
Deja la marca «cargador_guiado» en Pistol_Mag para no guiarlo dos veces: si retocas el cargador y quieres volver a
guiarlo, borra esa propiedad (Propiedades del objeto > Custom Properties) y ejecútalo otra vez.

Dentro de Blender (consola de Python):
    exec(open(r"C:/UnityProjects/GranVia/Tools/Blender/encajar_cargador.py", encoding="utf-8").read())
Lo llama también animaciones_vhs.py al acabar.
"""

import bpy
from mathutils import Vector

WEAPON = "Pistol"
LEFT_RIG = "Recarga_HandL_Rig"
CLIP = "VHS Reload"
FREE = 0.1  # Metros fuera de la empuñadura (más allá del largo del cargador) en los que deja de guiarlo.
HOLD_NEAR, HOLD_FAR = 0.07, 0.14  # Nudillos de la izquierda a esta distancia del cargador: lo lleva (del todo / nada).
STILL = 0.0002  # Correcciones menores (metros) no se tocan.
MARK = "cargador_guiado"


def smooth(edge0, edge1, x):
    t = min(1.0, max(0.0, (x - edge0) / (edge1 - edge0)))
    return t * t * (3 - 2 * t)


def magazine_axis(mag):
    """Hacia dónde sale el cargador (en el espacio de su padre) y su largo, por su malla: de arriba abajo."""
    vertices = [v.co for v in mag.data.vertices]
    low = min(v.z for v in vertices)
    high = max(v.z for v in vertices)
    cut = (high - low) * 0.2
    bottom = [v for v in vertices if v.z < low + cut]
    top = [v for v in vertices if v.z > high - cut]
    out = (sum(bottom, Vector()) / len(bottom) - sum(top, Vector()) / len(top)).normalized()
    out = (mag.matrix_basis.to_3x3() @ out).normalized()
    return out, (high - low) * mag.scale.z


def guide(offset, out, length):
    """El desplazamiento del cargador desde su sitio, llevado a su eje mientras está dentro o cerca."""
    along = max(0.0, offset.dot(out))
    side = offset - out * offset.dot(out)
    free = smooth(length, length + FREE, along)
    return out * along + side * free if free < 1.0 else offset


def clip_range(scene):
    markers = sorted(scene.timeline_markers, key=lambda m: m.frame)
    for i, marker in enumerate(markers):
        if marker.name == CLIP:
            end = markers[i + 1].frame - 1 if i + 1 < len(markers) else scene.frame_end
            return marker.frame, end
    raise SystemExit(f"No está el marcador «{CLIP}»: ejecuta antes animaciones_vhs.py.")


def key_frames(obj, path, frames, values, group=None):
    for frame in frames:
        target, prop = path.rsplit(".", 1) if "." in path else ("", path)
        owner = obj.path_resolve(target) if target else obj
        setattr(owner, prop, values[frame])
        if group:
            obj.keyframe_insert(path, frame=frame, group=group)
        else:
            obj.keyframe_insert(path, frame=frame)
    action = obj.animation_data.action
    for layer in action.layers:
        for strip in layer.strips:
            for bag in strip.channelbags:
                if bag.slot != obj.animation_data.action_slot:
                    continue
                for fcurve in bag.fcurves:
                    if fcurve.data_path != path:
                        continue
                    for key in fcurve.keyframe_points:
                        if round(key.co.x) in frames:
                            key.interpolation = 'BEZIER'
                            key.handle_left_type = key.handle_right_type = 'AUTO_CLAMPED'
                    fcurve.update()


def run():
    scene = bpy.context.scene
    keep = scene.frame_current
    mag = bpy.data.objects[f"{WEAPON}_Mag"]
    if mag.get(MARK):
        print("CARGADOR ya estaba guiado (borra la propiedad cargador_guiado de Pistol_Mag para repetirlo)")
        return
    left = bpy.data.objects.get(LEFT_RIG)
    rest = Vector(mag["reposo"])
    out, length = magazine_axis(mag)
    first, last = clip_range(scene)

    mag_values, arm_values, changed = {}, {}, set()
    arm = left.pose.bones["Arm"] if left else None
    for frame in range(first, last + 1):
        scene.frame_set(frame)
        offset = mag.location - rest
        fixed = guide(offset, out, length)
        delta = fixed - offset
        mag_values[frame] = rest + fixed
        if arm is not None:
            arm_values[frame] = arm.location.copy()
        if delta.length < STILL or mag.hide_viewport:
            continue
        changed.add(frame)
        if arm is None:
            continue
        # La mano izquierda se corre lo mismo si tiene el cargador en la mano.
        world = mag.parent.matrix_world.to_3x3() @ mag.matrix_parent_inverse.to_3x3() @ delta
        center = mag.matrix_world @ (sum((Vector(c) for c in mag.bound_box), Vector()) / 8)
        knuckle = left.matrix_world @ left.pose.bones["Middle1"].head
        holds = 1.0 - smooth(HOLD_NEAR, HOLD_FAR, (knuckle - center).length)
        if holds > 0.0:
            in_rig = left.matrix_world.to_3x3().inverted() @ (world * holds)
            arm_values[frame] = arm.location + arm.bone.matrix_local.to_3x3().inverted() @ in_rig

    if not changed:
        print("CARGADOR ya entra recto: nada que cambiar")
        scene.frame_set(keep)
        return
    # Claves en todos los fotogramas del tramo corregido y en el de antes y el de después (para que lo demás no se mueva).
    frames = [f for f in range(min(changed) - 1, max(changed) + 2) if f in mag_values]
    key_frames(mag, "location", frames, mag_values)
    if arm is not None:
        key_frames(left, 'pose.bones["Arm"].location', frames, arm_values, group="Arm")
    mag[MARK] = 1
    scene.frame_set(keep)
    print(f"CARGADOR guiado por la empuñadura en {len(changed)} fotogramas ({min(changed)}-{max(changed)})")


if __name__ != "encajar_cargador":  # Al importarlo (animaciones_vhs.py) no se ejecuta solo.
    run()
