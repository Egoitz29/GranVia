"""
Que el cargador viejo caiga de verdad en la recarga de PistolConManos.blend, hasta salir de la pantalla.

En la recarga de VHS (animaciones_vhs.py) el cargador baja unos 26 cm, se para justo en el borde de abajo de la pantalla
y desde ahí vuelve a subir como el cargador nuevo: parece que lo saca y lo vuelve a meter. Esto, desde que el cargador
sale de la empuñadura, lo deja seguir cayendo a lo largo de su eje (con la velocidad que llevaba y acelerando) hasta el
fotograma del cambio; el cargador nuevo sigue apareciendo en la mano izquierda como estaba.
Deja la marca «cargador_soltado» en Pistol_Mag para no hacerlo dos veces: si retocas el cargador y quieres repetirlo,
borra esa propiedad (Propiedades del objeto > Custom Properties) y ejecútalo otra vez.

Dentro de Blender (consola de Python):
    exec(open(r"C:/UnityProjects/GranVia/Tools/Blender/soltar_cargador.py", encoding="utf-8").read())
o en segundo plano:
    blender --background PistolConManos.blend --python Tools/Blender/soltar_cargador.py -- guardar
Lo llama también animaciones_vhs.py al acabar (después de encajar_cargador.py).
"""

import os
import sys

import bpy
from mathutils import Vector

try:
    HERE = os.path.dirname(os.path.abspath(__file__))
except NameError:  # exec() desde la consola de Blender.
    HERE = r"C:/UnityProjects/GranVia/Tools/Blender"
if HERE not in sys.path:
    sys.path.insert(0, HERE)

import encajar_cargador as encajar  # noqa: E402  (mismo cargador, mismo eje y mismas claves)

WEAPON = "Pistol"
FALL = 0.005  # Aceleración de la caída, en metros por fotograma² (a 60 fps; la gravedad real sería 0,0027).
STILL = 0.0002  # Por debajo de esto (metros) el cargador no se ha movido.
MARK = "cargador_soltado"


def run():
    scene = bpy.context.scene
    keep = scene.frame_current
    mag = bpy.data.objects[f"{WEAPON}_Mag"]
    if mag.get(MARK):
        print("CARGADOR ya se soltaba (borra la propiedad cargador_soltado de Pistol_Mag para repetirlo)")
        return
    rest = Vector(mag["reposo"])
    out, length = encajar.magazine_axis(mag)
    first, last = encajar.clip_range(scene)

    offsets = {}
    for frame in range(first, last + 1):
        scene.frame_set(frame)
        offsets[frame] = mag.location - rest
    along = {f: o.dot(out) for f, o in offsets.items()}

    # La caída del viejo: desde que empieza a salir mientras no vuelva a subir (ahí ya es el nuevo, en la mano).
    start = next((f for f in range(first, last + 1) if along[f] > STILL), None)
    if start is None:
        print("CARGADOR no sale en la recarga: nada que cambiar")
        scene.frame_set(keep)
        return
    end = start
    while end + 1 <= last and along[end + 1] >= along[end] - STILL:
        end += 1
    # Desde que deja la empuñadura cae libre: sigue con la velocidad que llevaba y acelera.
    free = next((f for f in range(start, end + 1) if along[f] >= length), None)
    if free is None or free >= end:
        print("CARGADOR no llega a salir de la empuñadura: nada que cambiar")
        scene.frame_set(keep)
        return
    speed = along[free] - along[free - 1]

    values, frames = {}, []
    for frame in range(free - 1, end + 2):
        if frame > last:
            break
        offset = offsets[frame]
        if free <= frame <= end:
            n = frame - free
            target = along[free] + speed * n + 0.5 * FALL * n * n
            offset = offset + out * max(0.0, target - along[frame])
        values[frame] = rest + offset
        frames.append(frame)
    encajar.key_frames(mag, "location", frames, values)
    mag[MARK] = 1
    scene.frame_set(keep)
    print(f"CARGADOR soltado: cae libre {free}-{end}, de {along[end]:.2f} m a {(values[end] - rest).dot(out):.2f} m")


argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
if __name__ != "soltar_cargador":  # Al importarlo (animaciones_vhs.py) no se ejecuta solo.
    run()
    if "guardar" in argv:
        bpy.ops.wm.save_mainfile()
        print(f"CARGADOR guardado {bpy.data.filepath}")
