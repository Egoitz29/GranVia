"""Relieve del peatón. Lo ejecuta 2_textura.py a mitad de camino: usa sus variables (man, bake, color, SIZE, rig...).

Calcula una altura en metros para cada punto del atlas (pliegues de la tela, trama, costuras, poros, pespuntes) y saca:
- Peaton_Detail.png: RG = normal tangente, B = brillo, A = fuerza del reflejo.
- cavity: cuánto oscurece el color cada pliegue, para que se lean también en los niveles lejanos.
"""
import struct, zlib


def write_png(path, a):
    """PNG RGBA de 8 bits sin pasar por Blender, que premultiplica por el alfa."""
    data = (np.clip(a[::-1], 0, 1) * 255 + 0.5).astype(np.uint8)
    raw = np.concatenate([np.zeros((data.shape[0], 1), np.uint8), data.reshape(data.shape[0], -1)], 1).tobytes()
    chunk = lambda kind, body: struct.pack('>I', len(body)) + kind + body + struct.pack('>I', zlib.crc32(kind + body))
    with open(path, 'wb') as f:
        f.write(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', data.shape[1], data.shape[0], 8, 6, 0, 0, 0))
                + chunk(b'IDAT', zlib.compress(raw, 6)) + chunk(b'IEND', b''))


# ------------------------------------------------ Posición y pieza de cada texel
LOW, SPAN = np.array([-1.1, -1.1, -0.1], np.float32), 2.2
vertex_co = np.array([v.co[:] for v in man.data.vertices], np.float32)
attribute = man.data.attributes.new('posicion', 'FLOAT_VECTOR', 'POINT')
attribute.data.foreach_set('vector', ((vertex_co - LOW) / SPAN).ravel())
saved = [m for m in man.data.materials]


def attribute_bake(name, divide=None):
    m = bpy.data.materials.new('atributo ' + name)
    m.use_nodes = True
    t = m.node_tree
    t.nodes.clear()
    o, e, a = t.nodes.new('ShaderNodeOutputMaterial'), t.nodes.new('ShaderNodeEmission'), t.nodes.new('ShaderNodeAttribute')
    a.attribute_name = name
    if divide:
        d = t.nodes.new('ShaderNodeMath')
        d.operation = 'DIVIDE'
        d.inputs[1].default_value = divide
        t.links.new(a.outputs['Fac'], d.inputs[0])
        t.links.new(d.outputs[0], e.inputs[0])
    else:
        t.links.new(a.outputs['Vector'], e.inputs[0])
    t.links.new(e.outputs[0], o.inputs[0])
    target = t.nodes.new('ShaderNodeTexImage')
    img = bpy.data.images.new('b ' + name, SIZE, SIZE, alpha=True, float_buffer=True)
    img.colorspace_settings.name = 'Non-Color'
    target.image = img
    t.nodes.active = target
    for i in range(len(man.data.materials)):
        man.data.materials[i] = m
    scene.cycles.samples = 1
    bpy.ops.object.bake(type='EMIT', margin=0, use_clear=True)
    for i, old in enumerate(saved):
        man.data.materials[i] = old
    return pixels(img)


baked = attribute_bake('posicion')
P = baked[..., :3] * SPAN + LOW
known = baked[..., 3] > 0.5
kind = np.rint(attribute_bake('pieza', 10.0)[..., 0] * 10).astype(int)
kind[~known] = -1
skin_t, suit_t, shoe_t, eye_t, hat_t = (kind == i for i in range(5))


# ------------------------------------------------ Ruido
def hash3(i, j, k):
    h = (i.astype(np.uint32) * np.uint32(374761393)) ^ (j.astype(np.uint32) * np.uint32(668265263)) ^ (k.astype(np.uint32) * np.uint32(2147483647))
    h = (h ^ (h >> np.uint32(13))) * np.uint32(1274126177)
    return ((h ^ (h >> np.uint32(16))) & np.uint32(0xffff)).astype(np.float32) / 65535 * 2 - 1


def noise3(x, y, z):
    xi, yi, zi = (np.floor(v).astype(np.int64) for v in (x, y, z))
    fx, fy, fz = (v - np.floor(v) for v in (x, y, z))
    sx, sy, sz = (f * f * f * (f * (f * 6 - 15) + 10) for f in (fx, fy, fz))
    total = 0
    for a in (0, 1):
        for b in (0, 1):
            for c in (0, 1):
                w = (sx if a else 1 - sx) * (sy if b else 1 - sy) * (sz if c else 1 - sz)
                total = total + w * hash3(xi + a, yi + b, zi + c)
    return total.astype(np.float32)


def folds(x, y, z):
    """Cresta redonda y valle estrecho, como la tela doblada."""
    n = noise3(x, y, z) + 0.45 * noise3(x * 2.1 + 9, y * 2.1, z * 2.1)
    return 1 - np.clip(np.abs(n) * 1.35, 0, 1) ** 1.35


def bell(d, s):
    return np.exp(-(d / s) ** 2)


joint = {b.name.split(':')[-1]: np.array(b.head_local[:]) for b in rig.data.bones}
height = np.zeros((SIZE, SIZE), np.float32)

# ------------------------------------------------ Traje
blue = suit_t & (color[..., 2] > color[..., 0] * 1.12)
red_t = suit_t & (color[..., 0] > color[..., 1] * 2.0) & ~blue
x, y, z = P[blue].T
ax, side = np.abs(x), np.sign(x)
shoulder, elbow, hand = joint['LeftArm'], joint['LeftForeArm'], joint['LeftHand']
hip, knee, foot = joint['LeftUpLeg'], joint['LeftLeg'], joint['LeftFoot']
warp = 0.35 * noise3(x * 9, y * 9, z * 9)
sleeve = smooth(shoulder[0] + 0.01, shoulder[0] + 0.07, ax) * (z > hip[2] + 0.2)
leg = (1 - smooth(hip[2] - 0.10, hip[2] - 0.02, z)) * (ax < 0.35)
body_t = (1 - sleeve) * (1 - leg)
h = np.zeros(len(x), np.float32)
# Mangas: anillos torcidos, sobre todo en la cara de dentro del codo, y la tela que se amontona en el puño.
inner = 0.45 + 0.55 * smooth(0.03, -0.04, y - elbow[1])
twist = (z - elbow[2]) * 2.2 + (y - elbow[1]) * 3.0
ring = folds(ax * 30 + twist * 4 + warp * 2 + side * 7, y * 7, z * 7)
h += sleeve * ring * (0.0046 * bell(ax - elbow[0], 0.075) * inner + 0.0022 * bell(ax - hand[0] + 0.03, 0.05) + 0.0011)
h += sleeve * 0.0030 * bell(ax - shoulder[0] - 0.07, 0.06) * folds(ax * 18 + z * 14, y * 9, z * 5 + side * 3)
# Perneras: detrás de la rodilla, el quiebro sobre el zapato y la raya planchada.
ring = folds(x * 7 + side * 5, y * 7, z * 27 + x * side * 12 + y * 9 + warp * 2)
back = 0.5 + 0.5 * smooth(-0.02, 0.05, y - knee[1])
h += leg * ring * (0.0044 * bell(z - knee[2], 0.085) * back + 0.0055 * bell(z - foot[2] - 0.015, 0.055) + 0.0010)
h += leg * 0.0040 * bell(z - hip[2] + 0.14, 0.07) * folds(ax * 16 + z * 24, y * 8, side * 4)
centre = knee[0] + (foot[0] - knee[0]) * np.clip((knee[2] - z) / (knee[2] - foot[2]), 0, 1) + (hip[0] - knee[0]) * np.clip((z - knee[2]) / (hip[2] - knee[2]), 0, 1)
h += leg * 0.0024 * np.exp(-np.abs(ax - centre) / 0.006) * (1 - 0.7 * bell(z - knee[2], 0.05))
# Chaqueta: tirones que salen del botón, arrugas de la axila y de la cintura.
button = np.array([0.0, hip[2] + 0.17])
dx, dz = x - button[0], z - button[1]
radius, angle = np.hypot(dx, dz) + 1e-4, np.arctan2(dz, dx)
front = smooth(0.0, -0.06, y - joint['Spine1'][1])
pull = np.abs(np.cos(angle - 0.35 * np.sign(dx) * np.sin(angle))) ** 1.5      # Hacia los lados, no en estrella.
h += body_t * front * 0.0030 * folds(angle * 2.1 + 11, radius * 9 + warp * 2, np.zeros_like(x)) * bell(radius - 0.085, 0.06) * pull
h += body_t * 0.0042 * folds((ax * 0.8 + z) * 21, y * 8, side * 6) * bell(np.hypot(ax - shoulder[0], z - shoulder[2] + 0.09), 0.085)
h += body_t * (1 - front) * 0.0030 * folds(x * 5, y * 4 + 3, z * 22 + ax * 14) * bell(z - button[1] - 0.02, 0.07)
h += body_t * 0.0011 * folds(x * 9 + 4, y * 9, z * 5)
height[blue] = h
broad = height.copy()
# Sarga: rayitas en diagonal de 1,3 mm, en el plano del atlas.
iy, ix = np.mgrid[0:SIZE, 0:SIZE]
height += np.where(blue, 0.00006 * np.sin((ix + iy) * 2 * math.pi / 3.2), 0)
height += np.where(red_t, 0.00025 * np.sin((ix - iy) * 2 * math.pi / 7.0), 0)

# ------------------------------------------------ Lo demás: relieve sacado del propio color
def blur(a, radius, mask):
    def box(v):
        for axis in (0, 1):
            c = np.cumsum(np.concatenate([np.zeros_like(np.take(v, [0], axis)), v], axis), axis, dtype=np.float64)
            n = v.shape[axis]
            hi, lo = np.minimum(np.arange(n) + radius + 1, n), np.maximum(np.arange(n) - radius, 0)
            v = ((np.take(c, hi, axis) - np.take(c, lo, axis)) / (2 * radius + 1)).astype(np.float32)
        return v
    top, bottom = a * mask, mask.astype(np.float32)
    for _ in range(2):
        top, bottom = box(top), box(bottom)
    return top / np.maximum(bottom, 1e-4)


tone = lum(color)
detail = tone - blur(tone, 14, known)
hair_t = skin_t & (blur(tone, 4, known) < 0.36) & (P[..., 2] > joint['Head'][2])
height += np.where(skin_t & ~hair_t, 0.0030 * np.clip(detail, -0.12, 0.12), 0)
height += np.where(hair_t, 0.0060 * np.clip(detail, -0.15, 0.15), 0)
height += np.where(shoe_t, 0.0045 * np.clip(detail, -0.15, 0.15), 0)
fine = blur(rng.standard_normal((SIZE, SIZE)).astype(np.float32), 1, known)
height += np.where(skin_t & ~hair_t, 0.00010 * fine, 0) + np.where(hat_t, 0.00012 * fine, 0)

# Costuras: el borde de cada patrón de tela es una costura de verdad.
edge = np.full((SIZE, SIZE), 99, np.int16)
inside = suit_t.copy()
for step in range(9):
    smaller = inside & np.roll(inside, 1, 0) & np.roll(inside, -1, 0) & np.roll(inside, 1, 1) & np.roll(inside, -1, 1)
    edge[inside & ~smaller] = step
    inside = smaller
seam = np.where(suit_t, np.clip(1 - edge / 6.0, 0, 1), 0).astype(np.float32)
height -= 0.0010 * seam * seam

# ------------------------------------------------ Normal: derivada de la altura, en metros de verdad
def slope(axis):
    a, b = np.roll(height, -1, axis), np.roll(height, 1, axis)
    length = np.linalg.norm(np.roll(P, -1, axis) - np.roll(P, 1, axis), axis=-1)
    ok = known & np.roll(known, -1, axis) & np.roll(known, 1, axis) & (length > 1e-5) & (length < 0.006) & \
        (np.roll(kind, -1, axis) == np.roll(kind, 1, axis))
    return np.where(ok, (a - b) / np.maximum(length, 1e-5), 0)


nx, ny = np.clip(-slope(1), -1.4, 1.4), np.clip(-slope(0), -1.4, 1.4)
norm = np.sqrt(nx * nx + ny * ny + 1)
nx, ny = nx / norm, ny / norm

# Hueco: lo que queda por debajo de la media de alrededor se oscurece, y la cresta se aclara un pelo.
relative = broad - blur(broad, 22, suit_t)
cavity = np.where(blue, np.clip(1 + relative * 120, 0.70, 1.05), 1) * (1 - 0.30 * seam)

# ------------------------------------------------ Brillo y fuerza del reflejo de cada material
gloss = np.full((SIZE, SIZE), 0.25, np.float32)
power = np.full((SIZE, SIZE), 0.12, np.float32)
lips = skin_t & (color[..., 0] - color[..., 1] > 0.27) & (P[..., 1] < joint['Head'][1])
ribbon_t = hat_t & (color[..., :3].max(-1) < 0.11)
button_t = suit_t & ~blue & ~red_t & (tone < 0.35)
for mask, g, s in ((blue, 0.22, 0.10), (red_t, 0.50, 0.30), (skin_t, 0.40, 0.20), (hair_t, 0.45, 0.22), (lips, 0.58, 0.34), (button_t, 0.65, 0.5),
                   (shoe_t, 0.66, 0.62), (eye_t, 0.95, 1.0), (hat_t, 0.30, 0.16), (ribbon_t, 0.50, 0.34)):
    gloss[mask], power[mask] = g, s
power *= np.clip(crease[..., 0], 0.2, 1)
packed = np.stack([nx * 0.5 + 0.5, ny * 0.5 + 0.5, gloss, power], -1).astype(np.float32)


def dilate(a, mask, steps):
    """Extiende cada isla unos texeles para que los mipmaps no mezclen el fondo."""
    a, mask = a.copy(), mask.copy()
    for _ in range(steps):
        for shift, axis in ((1, 0), (-1, 0), (1, 1), (-1, 1)):
            near = np.roll(mask, shift, axis) & ~mask
            a[near] = np.roll(a, shift, axis)[near]
            mask |= near
    return a


packed[~known] = (0.5, 0.5, 0.25, 0.12)
write_png(W + 'Peaton_Detail.png', dilate(packed, known, 10))
cavity = dilate(cavity.astype(np.float32), known, 10)
man.data.attributes.remove(man.data.attributes['posicion'])
print('relieve: altura', round(float(height[blue].min()) * 1000, 2), 'a', round(float(height[blue].max()) * 1000, 2), 'mm; tela',
      int(blue.sum()), 'corbata', int(red_t.sum()), 'pelo', int(hair_t.sum()), 'labios', int(lips.sum()), 'botones', int(button_t.sum()), 'cinta', int(ribbon_t.sum()))
