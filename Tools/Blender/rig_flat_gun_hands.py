"""
Las manos de un arma (Flat Guns West o la guadaña) con su esqueleto, para cambiar su postura a mano en Blender, y vuelta al FBX del juego.

Uso:
    1. Crear el .blend (versión low poly, la que usa el juego):
       blender --background --factory-startup --python Tools/Blender/rig_flat_gun_hands.py -- blend <Pistol|Smg> <modelo.fbx> <salida.blend>
       blender --background --factory-startup --python Tools/Blender/rig_flat_gun_hands.py -- blend Scythe <salida.blend>
    2. Abrirlo en Blender y posar cada mano: el objeto <Arma>_<Mano>_Rig mueve la mano entera con el antebrazo y la manga;
       en Pose Mode, el hueso Hand dobla la muñeca, los Meta<Dedo> mueven cada hueso de la palma
       y los de los dedos (Index1..3, Thumb1..2...) los cierran.
       No cambies los nombres ni muevas las piezas del arma: el juego las busca por su nombre y las mueve desde su origen.
    3. Exportarlo al juego (sobrescribe Assets/_Project/Resources/Arsenal/<Arma>/<Arma>Toon.fbx):
       blender --background --factory-startup <salida.blend> --python Tools/Blender/rig_flat_gun_hands.py -- export <raiz_del_proyecto> <Pistol|Smg|Scythe>

Al exportar, cada mano queda fija con su postura, el índice de la derecha sale como pieza aparte para apretar el gatillo
(girado como su nudillo: en el juego se dobla hacia la palma) y se calcula la sombra de rincón de las manos, como hace
import_flat_guns_west.py. En las pistolas también se ajusta <Arma>Motion: fingerBends y el fingerAngle con el que el dedo
acompaña al gatillo cuando este gira triggerAngle. Ojo: volver a ejecutar import_flat_guns_west.py para esa arma vuelve a
poner las manos de su configuración y pisa lo exportado desde aquí.

La guadaña sale como se ve en el juego en reposo, delante de la cámara "Camara" (Numpad 0): colocada con restPosition y
restShaft/restBlade de ScytheMotion y cada mano girada hacia su hombro como hace ScytheRig.PoseHand. La izquierda queda
donde la deja el juego en reposo: apartada leftHandRest del mástil, por debajo de la cámara. Las piezas de la guadaña cuelgan de
Pose_Scythe (no lo muevas) y cada esqueleto de Giro_Scythe_<Mano>. Las manos se pueden llevar a otro sitio del mástil: al
exportar, ScytheMotion recibe dónde agarra cada una (rightGrip, leftGrip; leftHandRest a 0, así la izquierda no se aparta
en reposo) y cada mano se guarda respecto al giro que le dará ScytheRig ahí. El juego reproduce lo que veas aquí en reposo;
en el tajo las manos siguen agarradas a esas alturas y girando hacia los hombros.
Ojo: volver a crear el .blend de la guadaña pone las manos con los dedos de create_arsenal_toon.py, a las alturas de ScytheMotion.
"""

import math
import os
import re
import sys

import bpy
from mathutils import Matrix, Quaternion, Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import create_arsenal as arsenal  # noqa: E402
import create_arsenal_toon as toon  # noqa: E402
import create_death_arm as arm  # noqa: E402
import create_hands_toon as hands  # noqa: E402
import import_flat_guns_west as flat  # noqa: E402

PROJECT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))

# Del espacio de Unity al de Blender y al revés (x, y, z) <-> (x, z, y): Blender mira a +Y con +Z arriba; Unity, a +Z con +Y arriba.
SWAP = Matrix(((1, 0, 0, 0), (0, 0, 1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))


def to_blender(matrix):
    return SWAP @ matrix @ SWAP


# --------------------------------------------------------------------------- <Arma>Motion.asset


def motion_path(root, weapon):
    return os.path.join(root, "Assets", "_Project", "Resources", "Arsenal", weapon, f"{weapon}Motion.asset")


def read_motion(root, weapon):
    """Los números del ScriptableObject (texto YAML de Unity): floats y vectores {x, y, z}."""
    values = {}
    with open(motion_path(root, weapon), encoding="utf-8") as file:
        for line in file:
            match = re.match(r"  (\w+): (.+)$", line.rstrip("\n"))
            if not match:
                continue
            key, text = match.groups()
            vector = re.findall(r"[xyz]: (-?[\d.eE+-]+)", text)
            if text.startswith("{") and len(vector) == 3:
                values[key] = Vector(tuple(float(v) for v in vector))
            else:
                try:
                    values[key] = float(text)
                except ValueError:
                    pass
    return values


def write_motion(root, weapon, changes):
    """Cambia (o añade tras la anterior) cada línea "  clave: valor" del asset."""
    path = motion_path(root, weapon)
    with open(path, encoding="utf-8", newline="") as file:
        text = file.read()
    newline = "\r\n" if "\r\n" in text else "\n"
    for key, (value, after) in changes.items():
        line = f"  {key}: {value}"
        if re.search(rf"^  {key}: .*$", text, flags=re.M):
            text = re.sub(rf"^  {key}: [^\r\n]*", line, text, flags=re.M)
        else:
            text = re.sub(rf"(^  {after}: [^\r\n]*)", lambda m: m.group(1) + newline + line, text, count=1, flags=re.M)
    with open(path, "w", encoding="utf-8", newline="") as file:
        file.write(text)


# --------------------------------------------------------------------------- guadaña


def look_rotation(forward, up):
    """Quaternion.LookRotation de Unity, como matriz: z = forward, y = up (corregido), x = up × forward."""
    z = forward.normalized()
    x = up.cross(z).normalized()
    y = z.cross(x)
    return Matrix((x, y, z)).transposed()


def rotate_towards(current, target, max_radians):
    """Vector3.RotateTowards con vectores unitarios."""
    angle = current.angle(target)
    if angle <= max_radians or angle < 1e-6:
        return target.copy()
    return Quaternion(current.cross(target).normalized(), max_radians) @ current


def scythe_rest(root, overrides=None):
    """La guadaña en reposo en el juego, en el espacio de la cámara de Unity: (arma, {mano: giro de la mano})."""
    m = dict(read_motion(root, "Scythe"), **(overrides or {}))
    # ScytheMotion.Pose(restShaft, restBlade, 0): el mástil (+y del arma) hacia restShaft y la hoja (-x) hacia restBlade.
    shaft = m["restShaft"].normalized()
    blade = m["restBlade"] - shaft * m["restBlade"].dot(shaft)
    blade.normalize()
    rotation = look_rotation((-blade).cross(shaft), shaft)
    scale = m["scaleMin"]  # Siega sin mejorar (Power = 0).
    holder = Matrix.Translation(m["restPosition"]) @ rotation.to_4x4() @ Matrix.Scale(scale, 4)
    pivots = {}
    # ScytheRig.PoseHand: la mano agarra el mástil y el antebrazo viene del hombro; la muñeca cede wristGive hacia él.
    for name, height, shoulder in (("HandR", m.get("rightGrip", 0.0), m["rightShoulder"]), ("HandL", m["leftGrip"], m["leftShoulder"])):
        grip = m["restPosition"] + rotation @ Vector((0, scale * height, 0))
        axis = rotation @ Vector((0, 1, 0))
        forward = grip - shoulder
        forward -= axis * forward.dot(axis)
        forward = rotate_towards(forward.normalized(), (grip - shoulder).normalized(), math.radians(m["wristGive"]))
        axis -= forward * axis.dot(forward)
        # En reposo la izquierda no agarra: se aparta leftHandRest (en el espacio de la cámara) sin cambiar su giro.
        place = grip + (m["leftHandRest"] if name == "HandL" else Vector())
        pivots[name] = Matrix.Translation(place) @ look_rotation(forward, axis).to_4x4() @ Matrix.Scale(scale, 4)
    return holder, pivots


def empty(name, matrix, size=0.05, kind='PLAIN_AXES'):
    obj = bpy.data.objects.new(name, None)
    obj.empty_display_type = kind
    obj.empty_display_size = size
    obj.matrix_world = matrix
    bpy.context.collection.objects.link(obj)
    return obj


def hang(obj, parent):
    """Cuelga obj de parent sin compensar: lo que tenía como posición pasa a ser relativo a parent."""
    obj.parent = parent
    obj.matrix_parent_inverse = Matrix.Identity(4)


def build_scythe():
    """La guadaña low poly de create_arsenal_toon.py, con las manos sin fijar, colocada como en el juego en reposo."""
    original = arsenal.hand
    arsenal.hand = lambda *a, **k: original(*a, **dict(k, keep_rig=True))
    try:
        toon.build_scythe()
    finally:
        arsenal.hand = original
    bpy.context.view_layer.update()
    arm.bake_light([o for o in bpy.data.objects if o.type == 'MESH' and "_Hand" not in o.name])

    holder, pivots = scythe_rest(PROJECT)
    pose = empty("Pose_Scythe", to_blender(holder), 0.1, 'ARROWS')
    for obj in list(bpy.data.objects):
        if obj.parent is None and obj.type in {'MESH', 'EMPTY'} and obj.name.startswith("Scythe"):
            hang(obj, pose)
    for name, pivot in pivots.items():
        rig = bpy.data.objects[f"Scythe_{name}_Rig"]
        hang(rig, empty(f"Giro_Scythe_{name}", to_blender(pivot)))

    # La cámara de brazos del juego: en el origen, mirando a +Y (el +Z de Unity), 55° de campo vertical.
    data = bpy.data.cameras.new("Camara")
    data.sensor_fit = 'VERTICAL'
    data.angle_y = math.radians(55)
    data.clip_start = 0.01
    camera = bpy.data.objects.new("Camara", data)
    camera.rotation_euler = (math.radians(90), 0, 0)
    bpy.context.collection.objects.link(camera)
    scene = bpy.context.scene
    scene.camera = camera
    scene.render.resolution_x, scene.render.resolution_y = 1920, 1080


def repose_scythe(root, overrides):
    """
    Cambia la postura de reposo del .blend abierto a la de ScytheMotion con overrides (restPosition, restShaft...),
    sin tocar la postura de las manos: cada una sigue igual respecto al giro que le da el juego, que se recalcula.
    """
    bpy.context.view_layer.update()
    _, before = scythe_rest(root)
    holder, after = scythe_rest(root, overrides)
    bpy.data.objects["Pose_Scythe"].matrix_world = to_blender(holder)
    for name in before:
        rig = bpy.data.objects[f"Scythe_{name}_Rig"]
        local = to_blender(before[name]).inverted() @ rig.matrix_world
        pivot = bpy.data.objects[f"Giro_Scythe_{name}"]
        pivot.matrix_world = to_blender(after[name])
        rig.matrix_parent_inverse = Matrix.Identity(4)
        rig.matrix_basis = local
    bpy.context.view_layer.update()


def grip_point(rig):
    """El centro de lo que empuña la mano, con su postura (hueso Arm movido incluido), en el mundo."""
    hand = rig.pose.bones["Hand"].matrix @ rig.data.bones["Hand"].matrix_local.inverted()
    return rig.matrix_world @ hand @ arsenal.GRIP_CENTER


def adapt_scythe(root):
    """
    Lleva a ScytheMotion dónde agarra cada mano en el .blend (rightGrip, leftGrip: su altura sobre el mástil; en reposo
    la izquierda ya no se aparta) y devuelve los giros de las manos que calculará el juego con eso, en Unity.
    """
    bpy.context.view_layer.update()
    holder, _ = scythe_rest(root)
    m = read_motion(root, "Scythe")
    axis = holder.to_3x3().normalized() @ Vector((0, 1, 0))
    grips = {}
    for name in ("HandR", "HandL"):
        point = SWAP @ grip_point(bpy.data.objects[f"Scythe_{name}_Rig"])
        grips[name] = (point - m["restPosition"]).dot(axis) / m["scaleMin"]
    write_motion(root, "Scythe", {"rightGrip": (f"{grips['HandR']:.3f}", "shaftEndMargin"), "leftGrip": (f"{grips['HandL']:.3f}", "rightGrip"),
                                  "leftHandRest": ("{x: 0, y: 0, z: 0}", "leftShoulder")})
    print(f"MANOS ScytheMotion: rightGrip {grips['HandR']:.3f}, leftGrip {grips['HandL']:.3f}, leftHandRest 0")
    return scythe_rest(root)[1]


def unpose_scythe(pivots):
    """Deshace build_scythe: piezas en el espacio del arma y cada mano en el del giro que le dará ScytheRig (pivots, en Unity)."""
    bpy.context.view_layer.update()
    helpers = [o for o in bpy.data.objects if o.name == "Pose_Scythe" or o.name.startswith("Giro_Scythe_")]
    rigs = {f"Scythe_{name}_Rig": to_blender(pivot) for name, pivot in pivots.items()}
    for helper in helpers:
        for child in list(helper.children):
            frame = rigs.get(child.name, helper.matrix_world)
            local = frame.inverted() @ child.matrix_world
            child.parent = None
            child.matrix_world = local
    for obj in helpers + [o for o in bpy.data.objects if o.type == 'CAMERA']:
        bpy.data.objects.remove(obj)
    bpy.context.view_layer.update()


# --------------------------------------------------------------------------- dedo del gatillo


def world_points(obj):
    return [obj.matrix_world @ v.co for v in obj.data.vertices]


def finger_follow(weapon, trigger_angle):
    """
    Cuánto se dobla el índice (grados, hacia la palma, en el eje x de su nudillo) para seguir al gatillo cuando este
    gira trigger_angle: el dedo se cierra hasta quedar tan cerca del gatillo apretado como estaba del suelto.
    Turn y Bend de Unity con +θ en x son -θ en el eje x de Blender. Devuelve (ángulo, hueco inicial en mm).
    """
    trigger = bpy.data.objects[f"{weapon}_Trigger"]
    finger = bpy.data.objects[f"{weapon}_HandR_Index"]
    pivot = trigger.matrix_world.translation
    turn = Matrix.Translation(pivot) @ Matrix.Rotation(math.radians(-trigger_angle), 4, trigger.matrix_world.to_3x3() @ Vector((1, 0, 0))) @ Matrix.Translation(-pivot)
    polygons = [tuple(p.vertices) for p in trigger.data.polygons]
    pulled = BVHTree.FromPolygons([turn @ p for p in world_points(trigger)], polygons)
    rest = BVHTree.FromPolygons(world_points(trigger), polygons)
    points = world_points(finger)

    def gap(tree, verts):
        return min(tree.find_nearest(p)[3] for p in verts)

    start = gap(rest, points)
    knuckle = finger.matrix_world.translation
    axis = finger.matrix_world.to_3x3().normalized() @ Vector((1, 0, 0))
    angle = 0.0
    while angle < 60.0:
        bend = Matrix.Translation(knuckle) @ Matrix.Rotation(math.radians(-angle), 4, axis) @ Matrix.Translation(-knuckle)
        if gap(pulled, [bend @ p for p in points]) <= start + 1e-5:
            break
        angle += 0.25
    return angle, start * 1000


# --------------------------------------------------------------------------- crear y exportar


def make_blend(weapon, path, out):
    arsenal.MATERIALS["Hole"] = ((0.01, 0.01, 0.015), 0.0, 1.0)
    arsenal.MATERIAL_NAMES.append("Hole")
    arm.PartBuilder = hands.ToonBuilder
    arm.METACARPALS = True
    arm.reset_scene()
    arsenal.build_materials()
    if weapon == "Scythe":
        build_scythe()
    else:
        flat.build(path, weapon, toon.ToonPart, keep_rig=True)
    for name, color in toon.COLORS.items():  # Colores planos para el visor.
        material = bpy.data.materials.get(name)
        if material:
            material.diffuse_color = (*color, 1)
    if weapon == "Scythe":
        for screen in bpy.data.screens:  # Que se abra mirando por la cámara, si hay una vista 3D.
            for area in screen.areas:
                if area.type == 'VIEW_3D':
                    area.spaces.active.region_3d.view_perspective = 'CAMERA'
    bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(out))
    print(f"MANOS guardado {out}")


def export(root, weapon):
    if weapon == "Scythe":
        unpose_scythe(adapt_scythe(root))
    rigs = [o for o in bpy.data.objects if o.type == 'ARMATURE' and o.name.startswith(weapon + "_") and o.name.endswith("_Rig")]
    if not rigs:
        raise SystemExit(f"No hay manos con esqueleto de {weapon} en este .blend ({weapon}_<Mano>_Rig).")
    for rig in rigs:
        name = rig.name[:-len("_Rig")]
        mesh = next(o for o in rig.children if o.type == 'MESH')
        split = tuple(f for f in rig.get("split", "").split(",") if f)
        arsenal.bake_rigged(rig, mesh, name, split, align_split=True)
        print(f"MANOS fija {name}" + (f" ({', '.join(split)} aparte)" if split else ""))
    bpy.context.view_layer.update()
    arsenal.bake_hands([o for o in bpy.data.objects if o.type == 'MESH'])
    if f"{weapon}_HandR_Index" in bpy.data.objects and f"{weapon}_Trigger" in bpy.data.objects and os.path.exists(motion_path(root, weapon)):
        trigger_angle = read_motion(root, weapon).get("triggerAngle", 22.0)
        angle, start = finger_follow(weapon, trigger_angle)
        write_motion(root, weapon, {"fingerAngle": (f"{angle:g}", "triggerAngle"), "fingerBends": ("1", "fingerAngle")})
        print(f"MANOS {weapon}Motion: fingerAngle {angle:g} con triggerAngle {trigger_angle:g} (el dedo estaba a {start:.1f} mm del gatillo)")
    arsenal.export_weapons(root, [weapon], suffix="Toon", smooth='FACE')


def main():
    argv = sys.argv[sys.argv.index("--") + 1:]
    if argv and argv[0] == "blend" and len(argv) == 4:
        make_blend(argv[1], argv[2], argv[3])
    elif argv and argv[0] == "blend" and len(argv) == 3 and argv[1] == "Scythe":
        make_blend("Scythe", None, argv[2])
    elif argv and argv[0] == "export" and len(argv) == 3:
        export(argv[1], argv[2])
    else:
        raise SystemExit(__doc__)


if __name__ == "__main__":
    main()
