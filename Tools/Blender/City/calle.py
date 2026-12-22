"""Ayudas comunes de las piezas de la calle, sobre estilo.py. Las usan props.py (mobiliario pequeño, tarea B4) y
el script de las piezas grandes y los árboles (landmarks.py, tarea B5), que se escribe igual:

    import os, sys
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    import calle as C
    E = C.E                                    # estilo.py

    def quiosco(detalle):                      # detalle 0 = LOD0 (el más fino), 1, 2
        partes = [C.caja_en(...), C.tubo(...), E.torno(...)]
        return C.terminar(E.unir(partes, 'Quiosco'))

    PIEZAS = {'Quiosco': lambda: E.lods('Quiosco', quiosco, 'grande')}
    C.ejecutar(PIEZAS)

y se lanza con

    blender -b -P Tools/Blender/City/landmarks.py -- [Pieza ...] [--sin-vista]

Cada pieza sale en Assets/_Project/Art/City/Models/<Pieza>.fbx (la importa sola EstiloModelImporter) y deja su
vista previa en Docs/Estilo/Calle/<Pieza>.png. Sin nombres, se hacen todas.

Convenios (los de la guía): metros, Z arriba, el frente de la pieza mira a -Y (en Unity, +Z), el pivote en el
suelo y en el centro de la huella. Una malla que deba brillar con la luz de las farolas (y apagarse con ellas)
va en un objeto aparte cuyo nombre lleva «Luz»: StreetArtPreparer le pone el material de cristal de farola.
"""

import math
import os
import random
import sys
import traceback

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..'))
import estilo as E  # noqa: E402

MODELOS = 'Art/City/Models'
VISTAS = os.path.join(E.raiz_proyecto(), 'Docs', 'Estilo', 'Calle')


# ------------------------------------------------------------------------------------- Transformar
def transformar(o, loc=(0, 0, 0), rot=(0, 0, 0), escala=None):
    """Mueve la malla (no el objeto): primero escala, luego gira (XYZ, radianes) y luego traslada."""
    m = Matrix.Translation(Vector(loc)) @ Euler(rot).to_matrix().to_4x4()
    if escala is not None:
        m = m @ Matrix.Diagonal((*escala, 1.0))
    o.data.transform(m)
    o.data.update()
    return o


def girar_z(o, angulo, loc=(0, 0, 0)):
    return transformar(o, loc, (0, 0, angulo))


# --------------------------------------------------------------------------------------- Primitivas
def caja_en(nombre, tam, centro=(0, 0, 0), color='granito', rot=(0, 0, 0), bisel=None):
    """Caja biselada (como E.caja) girada sobre su centro y llevada a `centro`."""
    o = E.caja(nombre, tam, (0, 0, 0), color, bisel=bisel)
    return transformar(o, centro, rot)


def caja_entre(nombre, p, q, seccion, color, bisel=None, arriba=(0, 0, 1)):
    """Listón de sección (ancho, grueso) que va de p a q (el ancho queda en horizontal si se puede)."""
    p, q = Vector(p), Vector(q)
    d = q - p
    o = E.caja(nombre, (seccion[0], seccion[1], d.length), (0, 0, 0), color, bisel=bisel)
    rot = d.to_track_quat('Z', 'Y' if abs(d.normalized().dot(Vector(arriba))) > 0.9 else 'X')
    o.data.transform(Matrix.Translation((p + q) / 2) @ rot.to_matrix().to_4x4())
    return o


def tubo(nombre, p, q, radio, color, lados=8, radio2=None, desfase=0.0):
    """Cilindro (o tronco de cono) de p a q, con tapas."""
    p, q = Vector(p), Vector(q)
    d = q - p
    r2 = radio if radio2 is None else radio2
    o = E.torno(nombre, [(radio, 0.0, color), (r2, d.length, color)], lados=lados, desfase=desfase)
    o.data.transform(Matrix.Translation(p) @ d.to_track_quat('Z', 'Y').to_matrix().to_4x4())
    return o


def prisma(nombre, puntos, grosor, color, eje='X', bisel=None, centro=0.0):
    """Perfil plano extruido. eje 'X': puntos (y, z), grosor en X. eje 'Y': puntos (x, z), grosor en Y.
    El perfil puede ser cóncavo: las tapas se triangulan bien. Bisel None = el de la guía; 0 = sin bisel."""
    bm = bmesh.new()

    def v(t, u, w):
        return bm.verts.new((t, u, w) if eje == 'X' else (u, t, w))

    a = [v(centro - grosor / 2, u, w) for u, w in puntos]
    b = [v(centro + grosor / 2, u, w) for u, w in puntos]
    bm.faces.new(a)
    bm.faces.new(list(reversed(b)))
    for i in range(len(puntos)):
        j = (i + 1) % len(puntos)
        bm.faces.new((a[i], a[j], b[j], b[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    zs = [w for _, w in puntos]
    E._pintar_caras(bm, bm.faces[:], color, min(zs), max(zs))
    o = E._objeto(nombre, bm)
    if bisel is None:
        us = [u for u, _ in puntos]
        bisel = E.bisel_para((grosor, max(us) - min(us), max(zs) - min(zs)))
    if bisel > 0:
        E.biselar(o, bisel)
    triangular_ngons(o)
    return o


def anillo(nombre, r_ext, r_int, ancho, color, lados=16, bisel=0.0):
    """Aro de sección rectangular alrededor de Z, centrado en el origen (ruedas, collarines, aros)."""
    bm = bmesh.new()
    seccion = [(r_ext, -ancho / 2), (r_ext, ancho / 2), (r_int, ancho / 2), (r_int, -ancho / 2)]
    if bisel > 0:
        c = bisel
        seccion = [(r_ext - c, -ancho / 2), (r_ext, -ancho / 2 + c), (r_ext, ancho / 2 - c), (r_ext - c, ancho / 2),
                   (r_int + c, ancho / 2), (r_int, ancho / 2 - c), (r_int, -ancho / 2 + c), (r_int + c, -ancho / 2)]
    anillos = []
    for i in range(lados):
        t = 2 * math.pi * i / lados
        anillos.append([bm.verts.new((r * math.cos(t), r * math.sin(t), z)) for r, z in seccion])
    n = len(seccion)
    for i in range(lados):
        a, b = anillos[i], anillos[(i + 1) % lados]
        for k in range(n):
            m = (k + 1) % n
            bm.faces.new((a[k], b[k], b[m], a[m]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    E._pintar_caras(bm, bm.faces[:], color, -ancho / 2, ancho / 2, gradiente=False)
    return E._objeto(nombre, bm)


def bola(nombre, centro, radios, color, subdiv=1, semilla=0, rugosidad=0.0):
    """Volumen redondeado (icosfera deformada): matas, copas, pomos. rugosidad = variación del radio."""
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=1.0)
    rnd = random.Random(semilla)
    for v in bm.verts:
        f = 1.0 + rnd.uniform(-rugosidad, rugosidad)
        v.co = Vector((centro[0] + v.co.x * radios[0] * f, centro[1] + v.co.y * radios[1] * f,
                       centro[2] + v.co.z * radios[2] * f))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    zs = [v.co.z for v in bm.verts]
    E._pintar_caras(bm, bm.faces[:], color, min(zs), max(zs))
    return E._objeto(nombre, bm)


# ---------------------------------------------------------------------------------------- Retoques
def triangular_ngons(o):
    """Triangula las caras de más de 4 lados (las tapas cóncavas): Unity no siempre lo hace bien."""
    bm = bmesh.new()
    bm.from_mesh(o.data)
    caras = [f for f in bm.faces if len(f.verts) > 4]
    if caras:
        bmesh.ops.triangulate(bm, faces=caras, quad_method='BEAUTY', ngon_method='EAR_CLIP')
    bm.to_mesh(o.data)
    bm.free()
    return o


def quitar_bajos(o, alto=0.003):
    """Borra las caras que miran abajo apoyadas en el suelo: nunca se ven (guía, punto 5)."""
    bm = bmesh.new()
    bm.from_mesh(o.data)
    bm.normal_update()
    caras = [f for f in bm.faces if f.normal.z < -0.9 and all(v.co.z < alto for v in f.verts)]
    if caras:
        bmesh.ops.delete(bm, geom=caras, context='FACES_ONLY')
    bm.to_mesh(o.data)
    bm.free()
    return o


def degradado_global(o, zmin=0.0, zmax=None):
    """Reparte el degradado de cada celda por la altura de la pieza entera (no de cada parte): el pie de la
    pieza queda un 20 % más oscuro que la cabeza, como pide la guía."""
    me = o.data
    capa = me.uv_layers['UVMap'].data
    zs = [v.co.z for v in me.vertices]
    lo = min(zs) if zmin is None else zmin
    hi = max(zs) if zmax is None else zmax
    alto = max(hi - lo, 1e-4)
    lado = E.CELDA * E.CELDAS
    for l in me.loops:
        u, v = capa[l.index].uv
        col, fila = int(u * lado) // E.CELDA, int(v * lado) // E.CELDA
        t = max(0.0, min(1.0, (me.vertices[l.vertex_index].co.z - lo) / alto))
        capa[l.index].uv = ((col * E.CELDA + E.CELDA / 2) / lado, (fila * E.CELDA + 1.5 + t * (E.CELDA - 3)) / lado)
    return o


def terminar(o, oclusion=0.12, minimo=0.7, zmax=None, facetas=True):
    """Lo último de cada LOD: degradado de la pieza entera, fuera los bajos y oscurecido el contacto. Con facetas, las
    caras quedan planas y algo torcidas, como las de los peatones (estilo.facetar lo hace al montar el LOD)."""
    if facetas:
        o['granvia_facetas'] = 1
    degradado_global(o, 0.0, zmax)
    quitar_bajos(o)
    if oclusion > 0:
        E.ocluir_base(o, alto=oclusion, minimo=minimo)
    return o


def unir(partes, nombre):
    return E.unir([p for p in partes if p is not None], nombre)


# ------------------------------------------------------------------------------- Vista y ejecución
def vista(objs, nombre):
    """Vista previa de los LOD en fila. Las mallas de un mismo LOD (p. ej. la farola y su cristal) se juntan
    en una copia para la foto."""
    niveles = {}
    for o in objs:
        at = o.name.rfind('_LOD')
        niveles.setdefault(int(o.name[at + 4:]) if at >= 0 else 0, []).append(o)
    copias = []
    for nivel in sorted(niveles):
        grupo = []
        for o in niveles[nivel]:
            c = o.copy()
            c.data = o.data.copy()
            bpy.context.scene.collection.objects.link(c)
            grupo.append(c)
        copias.append(E.unir(grupo, f'Vista_LOD{nivel}'))
    for o in objs:
        o.hide_render = True
    for imagen in bpy.data.images:  # El alfa del atlas es el acabado, no transparencia.
        imagen.alpha_mode = 'NONE'
    os.makedirs(VISTAS, exist_ok=True)
    E.vista_previa(copias, os.path.join(VISTAS, f'{nombre}.png'))
    for o in objs:
        o.hide_render = False
    for c in copias:
        bpy.data.objects.remove(c)


def ejecutar(piezas):
    """Hace y exporta las piezas pedidas tras «--» (todas si no se pide ninguna). Cada función de `piezas`
    devuelve la lista de objetos a exportar (los de E.lods)."""
    args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    con_vista = '--sin-vista' not in args
    nombres = [a for a in args if not a.startswith('--')] or list(piezas)
    fallos = []
    for nombre in nombres:
        if nombre not in piezas:
            print(f'calle: no hay ninguna pieza «{nombre}». Hay: {", ".join(piezas)}')
            fallos.append(nombre)
            continue
        try:
            E.limpiar()
            objs = piezas[nombre]()
            E.exportar(objs, E.ruta_assets(f'{MODELOS}/{nombre}.fbx'))
            if con_vista:
                vista(objs, nombre)
        except Exception:
            traceback.print_exc()
            fallos.append(nombre)
    print('calle: hecho' + (f'; fallaron: {", ".join(fallos)}' if fallos else ''))
