"""Gestos de la gente que usa la ciudad: sentarse en un banco, mirar, charlar, beber, pararse ante un escaparate.

Uso:  blender -b --factory-startup --python gestos.py -- C:/GranVia [CARPETA_DE_IMÁGENES]
Escribe Art/Characters/PeatonVario/PeatonVario_Gesto1_Sentarse.fbx … (solo esqueleto y animación). Después, en
Unity: Tools > Gran Vía > Preparar los peatones variados.

Reglas que usa el juego para pasar de uno a otro sin saltos (no hay mezcla de animaciones en la multitud):
  - Sentarse empieza en la pose del que se para (paso QUIETO del andar) y acaba en la pose de sentado.
  - Los gestos de sentado empiezan y acaban en la pose de sentado; los de pie, en la del que se para.
El orden de los archivos es el de CrowdGesture (CrowdActivityComponents.cs).
"""
import math, os, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'PeatonToon'))
import bpy
import peaton_toon as base
from mathutils import Matrix, Quaternion, Vector

OUT = base.PROJECT + 'Assets/_Project/Art/Characters/PeatonVario/'
QUIETO = 0.07           # Parte del ciclo de andar en la que se queda quien se para (AgentAnimationPhase.Stance).
FPS = 30

# La pose de sentado, en unidades del modelo (el juego lo encoge a 0,858): la cadera queda 0,42 m por detrás del
# punto donde se apoyan los pies y el muslo se apoya a 0,49 m, la altura de los bancos y las sillas.
MUSLO = Vector((0.16, -0.96, -0.22)).normalized()
ESPINILLA = Vector((0.02, 0.06, -1.0)).normalized()


def smooth(t):
    t = min(max(t, 0.0), 1.0)
    return t * t * (3 - 2 * t)


def bump(t, a, b, c, d):
    """0 hasta a, sube hasta b, se mantiene hasta c y vuelve a 0 en d."""
    return smooth((t - a) / (b - a)) * (1 - smooth((t - c) / (d - c)))


class Puppet:
    """El esqueleto, movido en coordenadas del mundo: X = su izquierda, -Y = delante, Z = arriba."""

    def __init__(self):
        self.rig = base.load('Peaton')
        scene = bpy.context.scene
        first, last = scene.frame_start, scene.frame_end
        cycle = last - first
        hips = []
        for f in (first, last):
            scene.frame_set(f)
            hips.append(self.head('Hips'))
        drift = hips[1] - hips[0]
        frame = first + QUIETO * cycle
        scene.frame_set(int(frame), subframe=frame % 1)
        self.standing = {p.name: p.matrix_basis.copy() for p in self.rig.pose.bones}
        self.rig.animation_data.action = None
        self.reset()
        self.center = Vector((0, 0, 0))
        feet = [self.head(side + bone) for side in ('Left', 'Right') for bone in ('Foot', 'ToeBase')]
        self.center = sum(feet, Vector()) / 4
        self.hips = self.head('Hips')
        self.ankle = min(b.head_local.z for b in self.rig.data.bones if b.name.endswith('Foot'))
        self.wrist = {side: self.head(side + 'Hand') for side in ('Left', 'Right')}
        self.legs = {side: (self.direction(side + 'UpLeg'), self.direction(side + 'Leg'), self.direction(side + 'Foot')) for side in ('Left', 'Right')}
        print('avance', drift, 'centro de los pies', self.center)

    def bone(self, name):
        return self.rig.pose.bones['mixamorig:' + name]

    def head(self, name):
        return self.rig.matrix_world @ self.bone(name).head

    def direction(self, name):
        b = self.bone(name)
        return (self.rig.matrix_world.to_3x3() @ (b.tail - b.head)).normalized()

    def update(self):
        bpy.context.view_layer.update()

    def reset(self):
        for p in self.rig.pose.bones:
            p.matrix_basis = self.standing[p.name]
        self.update()

    def turn(self, name, rotation):
        """Gira un hueso alrededor de su base, en ejes del mundo."""
        b = self.bone(name)
        pivot = Matrix.Translation(b.head)
        b.matrix = pivot @ rotation.to_matrix().to_4x4() @ pivot.inverted() @ b.matrix
        self.update()

    def aim(self, name, direction):
        self.turn(name, self.direction(name).rotation_difference(direction))

    def move_hips(self, point):
        b = self.bone('Hips')
        b.matrix = Matrix.Translation(point - b.head) @ b.matrix
        self.update()

    def spread(self, names, pitch=0.0, yaw=0.0, roll=0.0):
        """Reparte un giro entre varios huesos. pitch > 0 = hacia delante; yaw > 0 = hacia su izquierda."""
        k = math.radians(1.0) / len(names)
        for name in names:
            self.turn(name, Quaternion((0, 0, 1), yaw * k) @ Quaternion((1, 0, 0), pitch * k) @ Quaternion((0, 1, 0), roll * k))

    def reach(self, side, target, elbow):
        """Lleva la muñeca a un punto; elbow dice hacia dónde cae el codo."""
        shoulder = self.head(side + 'Arm')
        upper = (self.head(side + 'ForeArm') - shoulder).length
        lower = (self.head(side + 'Hand') - self.head(side + 'ForeArm')).length
        line = target - shoulder
        distance = min(line.length, (upper + lower) * 0.995)
        line.normalize()
        along = (upper * upper - lower * lower + distance * distance) / (2 * distance)
        height = math.sqrt(max(upper * upper - along * along, 0.0))
        pole = (elbow - line * elbow.dot(line)).normalized()
        knee = shoulder + line * along + pole * height
        self.aim(side + 'Arm', (knee - shoulder).normalized())
        self.aim(side + 'ForeArm', (shoulder + line * distance - knee).normalized())

    def legs_at(self, s):
        """s: 0 = de pie (la pose del que se para), 1 = sentado."""
        if s <= 0:
            return
        low = self.hips.copy()
        ankle = Vector((self.hips.x, self.center.y + 0.075, self.ankle))
        thigh, shin = (0.440, 0.458)
        joint = ankle - ESPINILLA * shin - MUSLO * thigh
        low = Vector((self.hips.x, joint.y - 0.014, joint.z + 0.055))
        path = self.hips.lerp(low, s)
        self.move_hips(path)
        for side, x in (('Left', 1), ('Right', -1)):
            start = self.legs[side]
            mirror = lambda v: Vector((v.x * x, v.y, v.z))
            rest = self.rig.data.bones['mixamorig:' + side + 'Foot']
            flat = (rest.tail_local - rest.head_local).normalized()
            for name, a, b in (('UpLeg', start[0], mirror(MUSLO)), ('Leg', start[1], mirror(ESPINILLA)), ('Foot', start[2], flat)):
                self.aim(side + name, a.slerp(b, s))

    def lap(self, side):
        x = 1 if side == 'Left' else -1
        hip = self.head('Hips')
        return Vector((hip.x + x * 0.135, hip.y - 0.27, hip.z + 0.045))

    def elbow(self, side, out=0.45):
        x = 1 if side == 'Left' else -1
        return Vector((x * out, 0.45, -1.0))

    def mouth(self):
        """Dónde poner la muñeca para que la mano llegue a la boca."""
        head = self.head('Head')
        forward = self.bone('Head').matrix.to_3x3() @ self.rig.data.bones['mixamorig:Head'].matrix_local.to_3x3().inverted() @ Vector((0, -1, 0))
        return head + forward * 0.185 + Vector((0, 0, -0.035))


SPINE = ('Spine', 'Spine1', 'Spine2')
NECK = ('Neck', 'Head')


def seated(p, breath=0.0, lean=0.0):
    p.legs_at(1.0)
    p.spread(SPINE, pitch=-3 + lean + 1.3 * breath)


def sit_down(p, t):
    s = smooth(t)
    p.legs_at(s)
    bend = math.sin(math.pi * s)
    p.spread(SPINE, pitch=-3 * s + 30 * bend)
    p.spread(NECK, pitch=-16 * bend)
    for side in ('Left', 'Right'):
        hang = p.head(side + 'Hand')
        p.reach(side, hang.lerp(p.lap(side), smooth(s * 1.15)), p.elbow(side))


def rest_hands(p, sides=('Left', 'Right')):
    for side in sides:
        p.reach(side, p.lap(side), p.elbow(side))


def sit_look(p, t):
    seated(p, math.sin(4 * math.pi * t) * bump(t, 0, 0.1, 0.9, 1))
    left, right, down = bump(t, 0.04, 0.12, 0.30, 0.38), bump(t, 0.46, 0.55, 0.74, 0.84), bump(t, 0.12, 0.2, 0.24, 0.32)
    p.spread(SPINE, yaw=10 * left - 12 * right)
    p.spread(NECK, yaw=38 * left - 46 * right, pitch=12 * down - 6 * right)
    rest_hands(p)


def talk_hand(p, side, amount, t, beats, height):
    """Una mano que sube delante del pecho y marca lo que dice."""
    x = 1 if side == 'Left' else -1
    chest = p.head('Spine2')
    beat = math.sin(beats * 2 * math.pi * t)
    up = Vector((chest.x + x * (0.20 + 0.06 * beat), chest.y - 0.34, chest.z + height + 0.055 * math.sin(beats * 4 * math.pi * t)))
    p.reach(side, p.head(side + 'Hand').lerp(up, amount), p.elbow(side, 0.7))


def sit_talk(p, t):
    seated(p, 0.0, 4 * bump(t, 0.0, 0.15, 0.85, 1.0))
    one, two, laugh = bump(t, 0.03, 0.14, 0.40, 0.50), bump(t, 0.50, 0.60, 0.82, 0.95), bump(t, 0.38, 0.44, 0.50, 0.58)
    p.spread(SPINE, yaw=14 * one - 14 * two, pitch=-7 * laugh)
    p.spread(NECK, yaw=32 * one - 32 * two, pitch=5 * math.sin(10 * math.pi * t) * (one + two) - 9 * laugh)
    rest_hands(p)
    talk_hand(p, 'Right', one, t, 3, 0.00)
    talk_hand(p, 'Left', two, t, 3, 0.02)


def sit_drink(p, t):
    seated(p, 0.4 * math.sin(2 * math.pi * t))
    sip, look = bump(t, 0.08, 0.26, 0.44, 0.62), bump(t, 0.62, 0.72, 0.84, 0.96)
    tilt = bump(t, 0.24, 0.32, 0.38, 0.46)
    p.spread(NECK, pitch=-14 * tilt + 4 * sip, yaw=30 * look)
    rest_hands(p)
    p.reach('Right', p.head('RightHand').lerp(p.mouth(), sip), p.elbow('Right', 0.8))


def stand_talk(p, t):
    one, two, nod = bump(t, 0.02, 0.12, 0.42, 0.52), bump(t, 0.48, 0.58, 0.80, 0.94), bump(t, 0.0, 0.1, 0.9, 1.0)
    p.spread(SPINE, yaw=8 * one - 8 * two, pitch=2 * nod)
    p.spread(NECK, yaw=20 * one - 20 * two, pitch=5 * math.sin(10 * math.pi * t) * nod)
    talk_hand(p, 'Right', one, t, 3, -0.02)
    talk_hand(p, 'Left', max(two, 0.55 * one), t, 3, -0.06)


def stand_look(p, t):
    think, left, right = bump(t, 0.05, 0.18, 0.80, 0.95), bump(t, 0.20, 0.28, 0.42, 0.50), bump(t, 0.52, 0.60, 0.74, 0.82)
    p.spread(SPINE, pitch=-3 * think, yaw=6 * left - 6 * right)
    p.spread(NECK, pitch=-10 * think - 8 * right, yaw=24 * left - 28 * right, roll=6 * left)
    mouth = p.mouth() + Vector((-0.01, -0.02, -0.075))
    waist = p.head('Spine') + Vector((-0.02, -0.25, 0.14))
    p.reach('Right', p.head('RightHand').lerp(mouth, think), Vector((-0.35, -0.1, -1.0)))
    p.reach('Left', p.head('LeftHand').lerp(waist, think), p.elbow('Left', 0.6))


GESTOS = (
    ('Gesto1_Sentarse', sit_down, 1.3), ('Gesto2_SentadoMira', sit_look, 7.0), ('Gesto3_SentadoCharla', sit_talk, 5.5),
    ('Gesto4_SentadoBebe', sit_drink, 5.5), ('Gesto5_PieCharla', stand_talk, 5.0), ('Gesto6_PieMira', stand_look, 7.0),
)


def record(puppet, name, pose, seconds):
    rig, scene = puppet.rig, bpy.context.scene
    rig.animation_data.action = bpy.data.actions.new(name)
    count = round(seconds * FPS)
    for f in range(count + 1):
        puppet.reset()
        pose(puppet, f / count)
        for b in rig.pose.bones:
            b.keyframe_insert('rotation_quaternion', frame=f + 1)
            b.keyframe_insert('location', frame=f + 1)
    scene.frame_start, scene.frame_end = 1, count + 1
    return count + 1


def preview(shots):
    """Cada gesto en varios momentos, con ropa distinta y un banco de referencia."""
    import peaton_vario as vario
    rig = shots[0][0].rig
    made = {}
    for piece, build in vario.PIEZAS.items():
        b = base.Builder()
        build(b, 2)
        if b.faces:
            made[piece] = b.mesh('Cerca_' + piece, rig)
    scene = bpy.context.scene
    paint = bpy.data.materials.new('Paleta')
    paint.use_nodes = True
    nodes, links = paint.node_tree.nodes, paint.node_tree.links
    shader = next(n for n in nodes if n.type == 'BSDF_PRINCIPLED')
    texture = nodes.new('ShaderNodeTexImage')
    texture.image, texture.interpolation = bpy.data.images.load(OUT + 'PeatonVario_Color.png'), 'Closest'
    links.new(texture.outputs['Color'], shader.inputs['Base Color'])
    world = bpy.data.worlds.new('Cielo')
    world.use_nodes = True
    world.node_tree.nodes['Background'].inputs[0].default_value = (0.55, 0.65, 0.8, 1)
    scene.world = world
    sun = bpy.data.objects.new('Sol', bpy.data.lights.new('Sol', 'SUN'))
    sun.data.energy, sun.rotation_euler = 3.0, (0.75, 0.0, -0.65)
    scene.collection.objects.link(sun)
    camera = bpy.data.objects.new('Camara', bpy.data.cameras.new('Camara'))
    scene.collection.objects.link(camera)
    scene.camera = camera
    engines = [e.identifier for e in scene.render.bl_rna.properties['engine'].enum_items]
    scene.render.engine = next((e for e in ('BLENDER_EEVEE', 'BLENDER_EEVEE_NEXT') if e in engines), 'CYCLES')
    scene.view_settings.view_transform = 'Standard'
    scene.render.resolution_x, scene.render.resolution_y = 1800, 700
    for o in made.values():
        o.hide_render = True
    for puppet, name, action, last, sitting in shots:
        copies = []
        rig.animation_data.action = action
        for i in range(8):
            scene.frame_set(1 + round((last - 1) * i / 7))
            graph = bpy.context.evaluated_depsgraph_get()
            for piece in ['Cuerpo_Base'] + vario.MUESTRA[(i + 1) % 8].split():
                if piece not in made:
                    continue
                mesh = bpy.data.meshes.new_from_object(made[piece].evaluated_get(graph))
                mesh.materials.clear()
                mesh.materials.append(paint)
                copy = bpy.data.objects.new('Muestra', mesh)
                copy.matrix_world = Matrix.Translation((i * 1.15, 0, 0)) @ Matrix.Rotation(0.7 if i % 2 else 0.0, 4, 'Z') @ Matrix.Translation((-puppet.center.x, -puppet.center.y, 0)) @ made[piece].matrix_world
                copies.append(copy)
                scene.collection.objects.link(copy)
            if sitting:
                box = bpy.data.meshes.new('Asiento')
                k = 1 / 0.858
                x, y0, y1, z0, z1 = 0.24 * k, 0.20 * k, 0.57 * k, 0.44 * k, 0.49 * k
                v = [(a, b, c) for c in (z0, z1) for a, b in ((-x, y0), (x, y0), (x, y1), (-x, y1))]
                box.from_pydata(v, [], [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
                seat = bpy.data.objects.new('Asiento', box)
                seat.matrix_world = Matrix.Translation((i * 1.15, 0, 0)) @ Matrix.Rotation(0.7 if i % 2 else 0.0, 4, 'Z')
                copies.append(seat)
                scene.collection.objects.link(seat)
        target, position = Vector((4.0, 0, 0.85)), Vector((2.2, -11.5, 2.4))
        camera.data.lens = 46
        camera.location = position
        camera.rotation_euler = (target - position).to_track_quat('-Z', 'Y').to_euler()
        scene.render.filepath = base.PREVIEW + name + '.png'
        bpy.ops.render.render(write_still=True)
        for o in copies:
            bpy.data.objects.remove(o)


def main():
    puppet = Puppet()
    shots = []
    base.OUT = OUT
    for name, pose, seconds in GESTOS:
        last = record(puppet, name, pose, seconds)
        base.export('PeatonVario_' + name, [], puppet.rig)
        shots.append((puppet, name, puppet.rig.animation_data.action, last, 'Senta' in name))
        print(name, last, 'fotogramas')
    if base.PREVIEW:
        os.makedirs(base.PREVIEW, exist_ok=True)
        sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
        preview(shots)


if __name__ == '__main__':
    main()
