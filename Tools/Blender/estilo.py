"""Estilo común del arte 3D de «Gran Vía: eres la Muerte». Lo importan todos los scripts de Blender.

Manda Docs/GuiaDeEstilo.md; aquí está lo mismo en código: la paleta (y el atlas que la lleva a Unity), el
material estándar, las primitivas, el biselado, las normales, los LOD, el presupuesto de triángulos y la
exportación FBX.

Uso, desde un script lanzado con  blender -b -P script.py -- <args>:

    import os, sys
    sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..'))  # carpeta Tools/Blender
    import estilo as E

    def bolardo(detalle):                      # detalle 0 = LOD0 (el más fino), 1, 2
        return E.torno('Bolardo', [...], lados=(12, 8, 6)[detalle])

    E.limpiar()
    objs = E.lods('Bolardo', bolardo, 'pequeno')   # Bolardo_LOD0..2, con normales y comprobados
    E.exportar(objs, E.ruta_assets('Art/Estilo/Muestra/Bolardo.fbx'))

Reglas que el código hace cumplir (ver la guía):
- 1 unidad = 1 m, Z arriba en Blender; el FBX sale con Y arriba y -Z delante, escala 1 en Unity.
- Un solo material, «Paleta»: el color sale del atlas (UV a una celda), nunca de texturas pintadas.
- Color de vértice: r = oclusión, g = luz propia, b = viento. a = 1.
- Mallas LOD0/LOD1/LOD2 con el sufijo _LOD<n>: Unity monta el LODGroup solo.
- Cada objeto lleva la propiedad granvia_estilo = 1: el importador de Unity (EstiloModelImporter.cs) le pone
  el material de la paleta y los cortes de LOD de la guía.
"""

import math
import os
import struct
import zlib

import bmesh
import bpy
from mathutils import Matrix, Vector, noise

# --------------------------------------------------------------------------------------------- Paleta
# Nombre -> (hex, acabado). Acabados: mate, satinado, brillo, cristal (no metal) y metal, metal_mate.
# El hex es el color de arriba de la celda; abajo baja un 20 % (el degradado suave de las referencias).
# El orden importa: fija la celda de cada color. Añadir al final de su fila, nunca reordenar.
FILAS = [
    # 0 · La Muerte: los colores del árbol de habilidades y de la tinta.
    [('hueso', '#DECFAD', 'satinado'), ('hueso_calido', '#EDD9A8', 'satinado'), ('hueso_apagado', '#9E9480', 'mate'),
     ('tinta', '#171112', 'satinado'), ('tinta_parda', '#231A17', 'mate'), ('oro', '#E6B55C', 'metal'),
     ('oro_viejo', '#B88A3E', 'metal_mate'), ('brasa', '#FF4D1F', 'brillo'), ('carmesi', '#DB3324', 'satinado'),
     ('pergamino', '#EDDEBD', 'mate'), ('sombra_violeta', '#AD8AFF', 'satinado'), ('marca_verde', '#A3DB75', 'satinado'),
     ('aura_cian', '#70DBE6', 'satinado'), ('tela_muerte', '#2A2228', 'mate'), ('tela_muerte_luz', '#3D3238', 'mate')],
    # 1 · Piedra y fachada.
    [('crema', '#EBD9BA', 'mate'), ('arena', '#D9B98E', 'mate'), ('ocre', '#CF9B5C', 'mate'),
     ('terracota', '#C9805F', 'mate'), ('ladrillo', '#B0614A', 'mate'), ('ladrillo_oscuro', '#87473A', 'mate'),
     ('cornisa', '#F3EAD8', 'mate'), ('granito', '#A9A39A', 'mate'), ('granito_oscuro', '#7D776F', 'mate'),
     ('pizarra', '#4F5866', 'satinado'), ('zinc', '#6F7C8A', 'metal_mate'), ('salmon', '#DB9A7C', 'mate'), ('salvia', '#9FB08C', 'mate'),
     ('niebla', '#8AA5B8', 'mate'), ('mostaza', '#DDAF5A', 'mate')],
    # 2 · Suelo.
    [('losa', '#D2C3A7', 'mate'), ('losa_oscura', '#B4A386', 'mate'), ('bordillo', '#9C958A', 'mate'),
     ('asfalto', '#4B4A55', 'mate'), ('asfalto_claro', '#615F6A', 'mate'), ('pintura_vial', '#EFE8D8', 'mate'),
     ('tapa_registro', '#3E3A38', 'metal_mate'), ('cesped', '#7EA650', 'mate'), ('tierra', '#8A6A4E', 'mate')],
    # 3 · Mobiliario.
    [('fundicion', '#34322F', 'satinado'), ('fundicion_luz', '#4A4743', 'satinado'), ('verde_forja', '#3E5248', 'satinado'),
     ('verde_forja_luz', '#557063', 'satinado'), ('laton', '#C9A15A', 'metal'), ('acero', '#9AA3AB', 'metal'),
     ('madera', '#A8754B', 'mate'), ('madera_oscura', '#7A5236', 'mate'), ('toldo_rojo', '#C8453A', 'mate'),
     ('toldo_verde', '#3F7A5A', 'mate'), ('toldo_crema', '#EFE3C8', 'mate'), ('cristal', '#8FB8C9', 'cristal'),
     ('cartel_azul', '#2F5E9E', 'satinado'), ('cartel_amarillo', '#F0C04A', 'satinado')],
    # 4 · Vegetación y agua.
    [('hoja', '#6E9A4B', 'mate'), ('hoja_luz', '#8DB359', 'mate'), ('hoja_sombra', '#4E7A3C', 'mate'),
     ('hoja_otono', '#C9773E', 'mate'), ('hoja_otono_luz', '#E0A04F', 'mate'), ('tronco', '#6B5041', 'mate'),
     ('tronco_luz', '#8A6A55', 'mate'), ('agua', '#4FA3B8', 'cristal'), ('agua_honda', '#2E6F8A', 'cristal'),
     ('flor_roja', '#D9473C', 'mate'), ('flor_amarilla', '#F2C84B', 'mate')],
    # 5 · Gente.
    [('traje_azul', '#2F4A7D', 'mate'), ('traje_azul_luz', '#3E5E96', 'mate'), ('traje_gris', '#4A4C55', 'mate'),
     ('traje_pardo', '#6A4E3B', 'mate'), ('camisa', '#F1EBDD', 'mate'), ('corbata', '#B5302A', 'satinado'),
     ('bombin', '#1E1B1C', 'satinado'), ('piel_clara', '#E7B999', 'mate'), ('piel_media', '#C98E6A', 'mate'),
     ('piel_oscura', '#8D5A3D', 'mate'), ('zapato', '#4A2F22', 'brillo'), ('pelo_castano', '#4B3326', 'mate'),
     ('pelo_negro', '#221C1A', 'mate'), ('pelo_canoso', '#B9B3AA', 'mate')],
    # 6 · Luz (con color de vértice g = 1 brillan de noche).
    [('farola', '#FFB86B', 'brillo'), ('ventana', '#FFD08A', 'brillo'), ('neon_rosa', '#FF5C8A', 'brillo'),
     ('neon_cian', '#5CE1FF', 'brillo'), ('brasa_viva', '#FF6A2A', 'brillo')],
]

ACABADOS = {  # suavidad, metal
    'mate': (0.15, False), 'satinado': (0.4, False), 'brillo': (0.7, False), 'cristal': (0.9, False),
    'metal': (0.55, True), 'metal_mate': (0.3, True),
}

CELDA = 16          # píxeles por celda
CELDAS = 16         # celdas por lado: atlas de 256 x 256
DEGRADADO = 0.80    # brillo del pie de la celda respecto a la cabeza

PALETA = {}
for _fila, _colores in enumerate(FILAS):
    assert len(_colores) <= CELDAS, f'fila {_fila} de la paleta demasiado larga'
    for _col, (_nombre, _hex, _acabado) in enumerate(_colores):
        assert _nombre not in PALETA, f'color repetido: {_nombre}'
        PALETA[_nombre] = (_col, _fila, _hex, _acabado)


def rgb(nombre):
    """Color de la paleta en 0..1 (sRGB)."""
    h = PALETA[nombre][2].lstrip('#')
    return tuple(int(h[i:i + 2], 16) / 255 for i in (0, 2, 4))


def uv_celda(nombre, t=1.0):
    """UV dentro de la celda del color: t = 0 abajo (más oscuro), 1 arriba (el hex)."""
    col, fila = PALETA[nombre][:2]
    u = (col * CELDA + CELDA / 2) / (CELDA * CELDAS)
    v = (fila * CELDA + 1.5 + max(0.0, min(1.0, t)) * (CELDA - 3)) / (CELDA * CELDAS)
    return u, v


def escribir_paleta(ruta):
    """El atlas de la paleta en PNG (sin Blender ni PIL). Alfa = acabado (ver Prop.shader)."""
    lado = CELDA * CELDAS
    filas = [bytearray(lado * 4) for _ in range(lado)]
    for nombre, (col, fila, _, acabado) in PALETA.items():
        r, g, b = rgb(nombre)
        suavidad, metal = ACABADOS[acabado]
        a = 0.5 + 0.5 * suavidad if metal else 0.5 * suavidad
        for y in range(CELDA):
            f = DEGRADADO + (1 - DEGRADADO) * (y / (CELDA - 1)) ** 0.8
            pix = bytes(round(255 * max(0.0, min(1.0, c))) for c in (r * f, g * f, b * f, a))
            for x in range(CELDA):
                py = lado - 1 - (fila * CELDA + y)  # el PNG va de arriba abajo; la v de Unity, de abajo arriba
                i = (col * CELDA + x) * 4
                filas[py][i:i + 4] = pix
    crudo = b''.join(b'\x00' + bytes(f) for f in filas)

    def trozo(tipo, datos):
        return struct.pack('>I', len(datos)) + tipo + datos + struct.pack('>I', zlib.crc32(tipo + datos) & 0xFFFFFFFF)

    os.makedirs(os.path.dirname(ruta), exist_ok=True)
    with open(ruta, 'wb') as f:
        f.write(b'\x89PNG\r\n\x1a\n' + trozo(b'IHDR', struct.pack('>IIBBBBB', lado, lado, 8, 6, 0, 0, 0))
                + trozo(b'IDAT', zlib.compress(crudo, 9)) + trozo(b'IEND', b''))
    return ruta


# ------------------------------------------------------------------------------------- Presupuestos
# Triángulos por LOD (LOD0, LOD1, LOD2). Pasarse es un error: se simplifica antes de exportar.
PRESUPUESTO = {
    'pequeno': (500, 200, 80),        # bolardo, papelera, señal, silla
    'mediano': (1000, 400, 120),      # banco, farola, jardinera, mesa, caja de servicios
    'grande': (3000, 1200, 300),      # quiosco, marquesina, boca de metro, carrito
    'hito': (6000, 2000, 500),        # fuente, monumento
    'arbol': (1500, 600, 150),
    'peaton': (1800, 700, 200),       # se repite 20.000 veces: manda la silueta
    'mano': (6000,),                  # mano y manga en primera persona (sin LOD)
    'arma': (3000,),
    'pajaro': (60,),
}

# Bisel: 6 % del lado menor de la pieza, entre 1,5 y 4 cm. Lo más fino que se ve a 10 m.
BISEL_MIN, BISEL_MAX, BISEL_PROPORCION = 0.015, 0.04, 0.06
# Ángulo a partir del cual una arista es viva (normales partidas), por LOD: lo bajo se vuelve suave.
ANGULO_VIVO = (35, 50, 65)


# --------------------------------------------------------------------------------------------- Escena
def limpiar():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    material()


def raiz_proyecto():
    """C:/UnityProjects/GranVia (este archivo está en Tools/Blender)."""
    return os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))


def ruta_assets(relativa):
    return os.path.join(raiz_proyecto(), 'Assets', '_Project', relativa)


def ruta_paleta():
    return ruta_assets('Art/Estilo/Paleta.png')


def material():
    """El material estándar: la paleta. En Blender es solo para ver; en Unity lo pone EstiloModelImporter."""
    m = bpy.data.materials.get('Paleta')
    if m:
        return m
    m = bpy.data.materials.new('Paleta')
    ruta = ruta_paleta()
    if not os.path.exists(ruta):
        escribir_paleta(ruta)
    try:
        m.use_nodes = True
        nodos = m.node_tree.nodes
        bsdf = next(n for n in nodos if n.type == 'BSDF_PRINCIPLED')
        tex = nodos.new('ShaderNodeTexImage')
        tex.image = bpy.data.images.load(ruta, check_existing=True)
        tex.interpolation = 'Closest'
        m.node_tree.links.new(tex.outputs['Color'], bsdf.inputs['Base Color'])
        bsdf.inputs['Roughness'].default_value = 0.8
    except Exception as e:  # Sin nodos (versiones raras): no impide exportar.
        print('estilo: material sin nodos:', e)
    return m


def _objeto(nombre, bm):
    me = bpy.data.meshes.new(nombre)
    bm.to_mesh(me)
    bm.free()
    o = bpy.data.objects.new(nombre, me)
    bpy.context.scene.collection.objects.link(o)
    o.data.materials.append(material())
    return o


def _capas(bm):
    uv = bm.loops.layers.uv.get('UVMap') or bm.loops.layers.uv.new('UVMap')
    col = bm.loops.layers.float_color.get('Color') or bm.loops.layers.float_color.new('Color')
    return uv, col


def _pintar_caras(bm, caras, color, zmin, zmax, gradiente=True):
    uv, col = _capas(bm)
    alto = max(zmax - zmin, 1e-4)
    for f in caras:
        for l in f.loops:
            t = (l.vert.co.z - zmin) / alto if gradiente else 1.0
            l[uv].uv = uv_celda(color, t)
            l[col] = (1.0, 0.0, 0.0, 1.0)


# --------------------------------------------------------------------------------------- Primitivas
def torno(nombre, perfil, lados=12, gradiente=True, desfase=0.0):
    """Sólido de revolución alrededor de Z. perfil: [(radio, z, color), ...] de abajo arriba; el color de un
    punto pinta el tramo hasta el siguiente. Radio 0 al final = cierra en punta. La base se tapa sola.
    Los chaflanes se dibujan en el perfil (dos puntos por esquina): ese es el bisel de estas piezas."""
    bm = bmesh.new()
    anillos = []
    for r, z, _ in perfil:
        if r <= 1e-5:
            anillos.append([bm.verts.new((0, 0, z))])
        else:
            anillos.append([bm.verts.new((r * math.cos(desfase + 2 * math.pi * i / lados),
                                          r * math.sin(desfase + 2 * math.pi * i / lados), z)) for i in range(lados)])
    zs = [p[1] for p in perfil]
    zmin, zmax = min(zs), max(zs)
    for k in range(len(anillos) - 1):
        a, b, color = anillos[k], anillos[k + 1], perfil[k][2]
        caras = []
        for i in range(lados):
            j = (i + 1) % lados
            if len(a) == 1:
                caras.append(bm.faces.new((a[0], b[i], b[j])))
            elif len(b) == 1:
                caras.append(bm.faces.new((a[i], a[j], b[0])))
            else:
                caras.append(bm.faces.new((a[i], a[j], b[j], b[i])))
        _pintar_caras(bm, caras, color, zmin, zmax, gradiente)
    if len(anillos[0]) > 1:  # tapa de abajo
        _pintar_caras(bm, [bm.faces.new(list(reversed(anillos[0])))], perfil[0][2], zmin, zmax, gradiente)
    if len(anillos[-1]) > 1:  # tapa de arriba
        _pintar_caras(bm, [bm.faces.new(anillos[-1])], perfil[-2][2], zmin, zmax, gradiente)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    return _objeto(nombre, bm)


def caja(nombre, tam, centro=(0, 0, 0), color='granito', bisel=None, segmentos=1, gradiente=True):
    """Caja con bisel (None = el de la guía según su tamaño; 0 = sin bisel)."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(tam), verts=bm.verts)
    bmesh.ops.translate(bm, vec=Vector(centro), verts=bm.verts)
    zs = [v.co.z for v in bm.verts]
    _pintar_caras(bm, bm.faces[:], color, min(zs), max(zs), gradiente)
    o = _objeto(nombre, bm)
    if bisel is None:
        bisel = bisel_para(tam)
    if bisel > 0:
        biselar(o, bisel, segmentos)
    return o


def pintar(o, color, gradiente=True, zmin=None, zmax=None):
    """Pinta todo el objeto de un color (degradado según la altura del objeto o la que se dé)."""
    bm = bmesh.new()
    bm.from_mesh(o.data)
    zs = [v.co.z for v in bm.verts]
    _pintar_caras(bm, bm.faces[:], color, min(zs) if zmin is None else zmin, max(zs) if zmax is None else zmax, gradiente)
    bm.to_mesh(o.data)
    bm.free()


def luz_propia(o, valor=1.0):
    """Marca el objeto (entero) como luz propia: color de vértice g. Prop.shader lo enciende de noche."""
    _canal(o, 1, valor)


def viento(o, valor=1.0):
    """Cuánto le mueve el viento (color de vértice b), para copas de árbol y toldos."""
    _canal(o, 2, valor)


def _canal(o, canal, valor):
    capa = o.data.color_attributes.get('Color')
    for d in capa.data:
        c = list(d.color)
        c[canal] = valor
        d.color = c


def ocluir_base(o, alto=0.12, minimo=0.7):
    """Oscurece (color de vértice r) lo que toca el suelo: el contacto que da peso a las piezas."""
    capa = o.data.color_attributes.get('Color')
    me = o.data
    for l in me.loops:
        z = me.vertices[l.vertex_index].co.z
        c = list(capa.data[l.index].color)
        c[0] = minimo + (1 - minimo) * max(0.0, min(1.0, z / alto))
        capa.data[l.index].color = c


# ------------------------------------------------------------------------------- Bisel y normales
def bisel_para(tam):
    return max(BISEL_MIN, min(BISEL_MAX, BISEL_PROPORCION * min(tam)))


def _activar(o):
    bpy.ops.object.select_all(action='DESELECT')
    o.select_set(True)
    bpy.context.view_layer.objects.active = o


def _aplicar(o, mod):
    _activar(o)
    bpy.ops.object.modifier_apply(modifier=mod.name)


def biselar(o, ancho, segmentos=1, angulo=30):
    """Chaflán en las aristas de más de `angulo` grados. 1 segmento en la ciudad, 2 en mano y armas."""
    m = o.modifiers.new('Bisel', 'BEVEL')
    m.width = ancho
    m.segments = segmentos
    m.limit_method = 'ANGLE'
    m.angle_limit = math.radians(angulo)
    m.harden_normals = True
    m.miter_outer = 'MITER_ARC'
    _aplicar(o, m)


def normales(o, angulo=ANGULO_VIVO[0]):
    """Sombreado suave con aristas vivas por ángulo y normales ponderadas por área: las caras grandes
    quedan planas y los biseles recogen la luz (el brillo de borde de las referencias)."""
    me = o.data
    me.polygons.foreach_set('use_smooth', [True] * len(me.polygons))
    me.set_sharp_from_angle(angle=math.radians(angulo))
    m = o.modifiers.new('Normales', 'WEIGHTED_NORMAL')
    m.keep_sharp = True
    m.weight = 50
    _aplicar(o, m)


# Temblor de los vértices de las piezas de la ciudad (m) y lado de la retícula del ruido, por tipo de pieza.
TEMBLOR = {'hito': (0.03, 0.8)}
TEMBLOR_NORMAL = (0.014, 0.4)


def facetar(o, tipo, d):
    """Acabado de la ciudad, el mismo de los peatones: nada a escuadra perfecta (cada vértice se mueve un poco, según
    su posición, así que las piezas siguen encajando y los LOD coinciden) y cada cara plana, con su tono. De lejos
    (LOD2) las normales se suavizan para que no parpadee."""
    amplitud, celda = TEMBLOR.get(tipo, TEMBLOR_NORMAL)
    desfase = Vector((17.3, 5.1, 9.7))
    for v in o.data.vertices:
        v.co += noise.noise_vector(v.co / celda + desfase) * amplitud * (0.35 if v.co.z < 0.02 else 1.0)
    if d >= 2:
        normales(o, ANGULO_VIVO[2])
        return
    m = o.modifiers.new('Triangulos', 'TRIANGULATE')
    m.keep_custom_normals = False
    _aplicar(o, m)
    if o.data.has_custom_normals:
        _activar(o)
        bpy.ops.mesh.customdata_custom_splitnormals_clear()
    o.data.polygons.foreach_set('use_smooth', [False] * len(o.data.polygons))
    o.data.update()


def unir(objs, nombre):
    _activar(objs[0])
    for o in objs:
        o.select_set(True)
    bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    o.name = nombre
    o.data.name = nombre
    return o


def triangulos(o):
    return sum(len(p.vertices) - 2 for p in o.data.polygons)


def simplificar(o, objetivo):
    """Último recurso para un LOD: mejor construirlo con menos detalle (ver lods)."""
    if triangulos(o) <= objetivo:
        return o
    m = o.modifiers.new('Simplificar', 'DECIMATE')
    m.ratio = objetivo / triangulos(o)
    m.use_collapse_triangulate = True
    _aplicar(o, m)
    return o


# ---------------------------------------------------------------------------------------------- LOD
def lods(nombre, construir, tipo, niveles=3):
    """Crea nombre_LOD0..2 llamando a construir(detalle) (0 = el más fino). Normales según el LOD, comprueba
    el presupuesto y deja la propiedad que reconoce el importador de Unity."""
    tope = PRESUPUESTO[tipo]
    niveles = min(niveles, len(tope))
    objs = []
    for d in range(niveles):
        o = construir(d)
        o.name = o.data.name = f'{nombre}_LOD{d}' if niveles > 1 else nombre
        if o.get('granvia_facetas'):
            del o['granvia_facetas']
            facetar(o, tipo, d)
        else:
            normales(o, ANGULO_VIVO[min(d, 2)])
        if triangulos(o) > tope[d]:
            print(f'estilo: {o.name} tiene {triangulos(o)} triángulos (tope {tope[d]}): se simplifica')
            simplificar(o, tope[d])
        o['granvia_estilo'] = 1
        o['granvia_tipo'] = tipo
        objs.append(o)
    return objs


# ----------------------------------------------------------------------------------------- Exportar
def exportar(objs, ruta):
    """FBX con los ajustes de la guía: metros, Y arriba, -Z delante, normales propias, color de vértice
    lineal, propiedades (granvia_estilo) y sin animación ni huesos de punta."""
    os.makedirs(os.path.dirname(ruta), exist_ok=True)
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(
        filepath=ruta, use_selection=True, object_types={'MESH', 'ARMATURE', 'EMPTY'},
        axis_forward='-Z', axis_up='Y', apply_scale_options='FBX_SCALE_ALL', bake_space_transform=True,
        mesh_smooth_type='OFF', use_custom_props=True, colors_type='LINEAR', use_tspace=False,
        add_leaf_bones=False, bake_anim=False, use_mesh_modifiers=True)
    print('estilo: exportado', ruta)
    for o in objs:
        d = o.dimensions
        print(f'  {o.name}: {triangulos(o)} triángulos, {d.x:.2f} x {d.y:.2f} x {d.z:.2f} m')
    return ruta


def vista_previa(objs, ruta, tam=640):
    """Render rápido (Workbench, con la paleta) de los LOD en fila, para revisar sin abrir Unity."""
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_WORKBENCH'
    sc.display.shading.light = 'STUDIO'
    sc.display.shading.color_type = 'TEXTURE'
    sc.display.shading.show_cavity = True
    sc.display.shading.show_shadows = True
    sc.render.resolution_x, sc.render.resolution_y = tam * len(objs) // 2 + tam // 2, tam
    sc.render.film_transparent = False
    if sc.world is None:
        sc.world = bpy.data.worlds.new('Fondo')
    sc.world.color = (0.62, 0.58, 0.54)
    ancho = max(o.dimensions.x for o in objs) * 1.6
    for i, o in enumerate(objs):
        o.location.x = (i - (len(objs) - 1) / 2) * ancho
    bpy.context.view_layer.update()
    puntos = [o.matrix_world @ Vector(c) for o in objs for c in o.bound_box]
    centro = sum(puntos, Vector()) / len(puntos)
    radio = max((p - centro).length for p in puntos)
    cam = bpy.data.objects.new('Camara', bpy.data.cameras.new('Camara'))
    sc.collection.objects.link(cam)
    sc.camera = cam
    direccion = Vector((0.35, -1.0, 0.35)).normalized()
    cam.location = centro + direccion * radio * 4.4
    cam.data.lens = 60
    cam.rotation_euler = (-direccion).to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = ruta
    bpy.ops.render.render(write_still=True)
    for o in objs:
        o.location.x = 0
    bpy.data.objects.remove(cam)
    return ruta
