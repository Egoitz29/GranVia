"""
Armas de "Flat Guns West" de Pichuliru (Pistol_Compact_West.fbx, SMG_Full_West.fbx) como armas del juego, con las manos empuñándolas.

Uso:
    blender --background --factory-startup --python Tools/Blender/import_flat_guns_west.py -- <raiz_del_proyecto> <Pistol|Smg> <modelo.fbx> [carpeta_renders]

Los dedos se cierran sobre el arma hasta tocarla (create_arsenal.close_on).
Crea Assets/_Project/Resources/Arsenal/<Arma>/<Arma>.fbx y <Arma>Toon.fbx con las piezas que mueve GunRig
(<Arma>, _Slide o _Bolt, _Mag, _Trigger, _HandR, _HandR_Index, _HandL si tiene) y las marcas _Muzzle y _Eject.
Los modelos vienen con un hueso por pieza; cada pieza sale de su grupo de vértices. No tienen martillo.
Ojo: create_arsenal.py y create_arsenal_toon.py sin lista de armas también rehacen encima la pistola y la metralleta viejas.
"""

import json
import os
import sys
from collections import defaultdict

import bmesh
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import create_arsenal as arsenal  # noqa: E402
import create_arsenal_toon as toon  # noqa: E402
import create_death_arm as arm  # noqa: E402
import create_hands_toon as hands  # noqa: E402

# Por arma: del espacio del modelo (Y delante, Z arriba, en metros) al del arma (scale, offset), de forma que el gatillo
# caiga bajo el índice de la mano derecha; hueso del modelo -> pieza (lo que no esté va al cuerpo); orígenes de las
# piezas que se desplazan; dónde está la boca (en el modelo); manos (en el espacio del arma).
WEAPONS = {
    "Pistol": {
        "scale": 1.2, "offset": (0.0, 0.038, 0.053),
        "pieces": {"Slide": "Slide", "Magazine": "Mag", "Trigger": "Trigger"},
        "origins": {"Slide": (0, 0, 0.085), "Mag": (0, -0.026, -0.058)},
        "muzzle": (0, 0.117, 0.0248), "eject": (0.016, 0.040, 0.096),
        "hands": [("HandR", dict(frame=dict(origin=(0.0, -0.010, -0.004), pitch=8), curls="TRIGGER", wrist=(-4, 0, 8), split=("Index",),
                                spreads={"Index": 14}))],
    },
    "Smg": {
        "scale": 1.3, "offset": (0.0, 0.1125, 0.0797),
        "pieces": {"Bolt": "Bolt", "Magazine": "Mag", "Trigger": "Trigger"},
        "origins": {"Bolt": (0.020, 0.045, 0.082), "Mag": (0, 0.150, 0.040)},
        "muzzle": (0, 0.2218, 0.0175), "eject": (0.026, 0.100, 0.100),
        # Antebrazos hacia sus hombros: el derecho atrás, algo abajo y por fuera de la culata; el izquierdo, abajo y a la izquierda.
        "hands": [("HandR", dict(frame=dict(origin=(0.0, -0.024, -0.016), pitch=8, yaw=20), curls="TRIGGER", wrist=(-4, 0, -15), split=("Index",),
                             spreads={"Index": 14}, ignore=("Mag",))),
                  # La izquierda sujeta el cargador: al recargar se va con él.
                  ("HandL", dict(frame=dict(origin=(0.0, 0.172, -0.010), pitch=-5, yaw=-40), curls="FIST", left=True, wrist=(-10, 0, -16)))],
    },
}

# Vistas de más para comprobar cómo agarra cada mano, alrededor de donde agarra: por la derecha, por delante y abajo,
# por la izquierda y desde arriba.
CHECK_VIEWS = [(0.42, 0.02, -0.02), (0.05, 0.40, -0.25), (-0.42, 0.02, -0.02), (0.03, 0.0, 0.42)]


def check_views(config):
    views = []
    for _, options in config["hands"]:
        target = Vector(options["frame"]["origin"])
        views += [(tuple(target + Vector(offset)), tuple(target), 50) for offset in CHECK_VIEWS]
    return views

# Material del modelo (por cómo empieza el nombre) -> material del juego.
MATERIALS = [("M_PCL_Flat_Black", "Steel"), ("M_PCL_Flat_Grey", "SteelWorn"), ("M_PCL_Flat_Brown", "Wood"),
             ("M_PCL_Flat_Yellow", "Brass"), ("M_PCL_Flat_White", "Edge")]


def game_material(material):
    name = material.name if material else ""
    for prefix, ours in MATERIALS:
        if name.startswith(prefix):
            return ours
    return "Steel"


def read_model(path, weapon, config):
    """Las caras del modelo agrupadas por (pieza, material), ya en el espacio del arma; y el eje del gatillo."""
    scale, offset = config["scale"], Vector(config["offset"])
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path)
    imported = [o for o in bpy.data.objects if o not in before]
    mesh = next(o for o in imported if o.type == 'MESH')
    rig = next(o for o in imported if o.type == 'ARMATURE')
    names = {g.index: g.name for g in mesh.vertex_groups}
    points = [offset + scale * (mesh.matrix_world @ v.co) for v in mesh.data.vertices]
    owner = [names[max(v.groups, key=lambda g: g.weight).group] if v.groups else "Body" for v in mesh.data.vertices]
    faces = defaultdict(list)
    for polygon in mesh.data.polygons:
        suffix = config["pieces"].get(owner[polygon.vertices[0]])
        piece = f"{weapon}_{suffix}" if suffix else weapon
        faces[(piece, game_material(mesh.data.materials[polygon.material_index]))].append([points[i] for i in polygon.vertices])
    trigger_pivot = offset + scale * (rig.matrix_world @ rig.data.bones["Trigger"].head_local)
    for obj in imported:  # Se llaman como el arma: fuera antes de exportar.
        bpy.data.objects.remove(obj)
    return faces, trigger_pivot


def gun_tree(objects):
    """El arma entera, para que los dedos se cierren sobre ella."""
    vertices, polygons = [], []
    depsgraph = bpy.context.evaluated_depsgraph_get()
    for obj in objects:
        data = obj.evaluated_get(depsgraph).data  # Una mano con esqueleto, con su postura.
        base = len(vertices)
        vertices += [obj.matrix_world @ v.co for v in data.vertices]
        polygons += [tuple(base + i for i in p.vertices) for p in data.polygons]
    return BVHTree.FromPolygons(vertices, polygons)


def build(path, weapon, part_class, keep_rig=False):
    """keep_rig: las manos se quedan con su esqueleto para posarlas a mano (rig_flat_gun_hands.py)."""
    config = WEAPONS[weapon]
    faces, trigger_pivot = read_model(path, weapon, config)
    origins = {f"{weapon}_{k}": v for k, v in config["origins"].items()}
    origins[weapon] = (0, 0, 0)
    origins[f"{weapon}_Trigger"] = tuple(trigger_pivot)
    parts = {}
    for (piece, material), polygons in sorted(faces.items()):
        bm = bmesh.new()
        for polygon in polygons:
            bm.faces.new([bm.verts.new(p) for p in polygon])
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
        if piece not in parts:
            parts[piece] = part_class(piece, origins[piece])
        parts[piece]._merge(bm, material)
    for part in parts.values():
        part.finish()
    bpy.context.view_layer.update()
    meshes = [o for o in bpy.data.objects if o.type == 'MESH']
    trigger = {"Index": gun_tree([o for o in meshes if o.name == f"{weapon}_Trigger"])}
    for name, options in config["hands"]:
        options = dict(options)
        # La mano de la empuñadura no llega al cargador de delante: con él, el dedo más largo se queda tieso.
        ignore = {f"{weapon}_{part}" for part in options.pop("ignore", ())}
        # Las manos ya puestas cuentan como arma: la de apoyo se cierra sobre los dedos de la otra sin meterse en ellos.
        bpy.context.view_layer.update()
        meshes = [o for o in bpy.data.objects if o.type == 'MESH']
        tree = gun_tree([o for o in meshes if o.name not in ignore])
        frame_options = options.pop("frame")
        if os.environ.get("SPREAD_" + name):
            options["spreads"] = json.loads(os.environ["SPREAD_" + name])
        if os.environ.get("HAND_" + name):  # Para probar posiciones: HAND_HandR='{"origin": [...], "yaw": 10}'.
            frame_options = dict(frame_options, **json.loads(os.environ["HAND_" + name]))
        frame = arsenal.frame(**frame_options)
        curls = getattr(arsenal, options.pop("curls"))
        arsenal.hand(f"{weapon}_{name}", frame, curls, fit=tree, fit_fingers=("Index", "Middle", "Ring", "Pinky"), finger_trees=trigger if name == "HandR" else None,
                     keep_rig=keep_rig, **options)
    arsenal.marker(f"{weapon}_Muzzle", tuple(Vector(config["offset"]) + config["scale"] * Vector(config["muzzle"])))
    arsenal.marker(f"{weapon}_Eject", config["eject"])
    bpy.context.view_layer.update()
    meshes = [o for o in bpy.data.objects if o.type == 'MESH']
    arm.bake_light([o for o in meshes if "_Hand" not in o.name])
    if not keep_rig:  # Con esqueleto la sombra se calcula al exportar, ya con la postura.
        arsenal.bake_hands(meshes)
    for obj in meshes:
        print(f"ARMA {obj.name}: {sum(len(p.vertices) - 2 for p in obj.data.polygons)} triángulos")


def main():
    argv = sys.argv[sys.argv.index("--") + 1:]
    root, weapon, path, renders = argv[0], argv[1], argv[2], argv[3] if len(argv) > 3 else None
    smooth_builder = arm.PartBuilder
    arsenal.MATERIALS["Hole"] = ((0.01, 0.01, 0.015), 0.0, 1.0)  # Lo pide la vista previa low poly.
    arsenal.MATERIAL_NAMES.append("Hole")
    for suffix, part_class, builder in (("", arsenal.Part, smooth_builder), ("Toon", toon.ToonPart, hands.ToonBuilder)):
        arm.PartBuilder = builder
        arm.reset_scene()
        arsenal.build_materials()
        build(path, weapon, part_class)
        if renders and suffix:
            arsenal.VIEWS[weapon] = arsenal.VIEWS[weapon] + check_views(WEAPONS[weapon])
            toon.render_previews(renders, [weapon])
        arsenal.export_weapons(root, [weapon], suffix=suffix, smooth='FACE' if suffix else 'OFF')


if __name__ == "__main__":
    main()
