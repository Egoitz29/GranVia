"""
La mano de la Muerte en low poly.

Uso:
    blender --background --factory-startup --python Tools/Blender/create_hands_toon.py -- <raiz_del_proyecto> [carpeta_renders]

Reutiliza el esqueleto y las animaciones de create_death_arm.py; aquí solo cambia la forma: huesos gruesos de pocas
caras y una manga de picos con ribete. Crea Assets/_Project/Resources/DeathArm/DeathArmToon.fbx (con Idle y Touch).
Las manos que empuñan las armas salen de create_arsenal_toon.py, que usa el mismo ToonBuilder.
"""

import math
import os
import sys

import bmesh
import bpy
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import create_death_arm as arm  # noqa: E402


class ToonBuilder(arm.PartBuilder):
    """Las mismas piezas que la mano detallada, con pocas caras y sin suavizar."""

    sleeve_reach = 0.0  # Metros que la manga se adelanta hacia la muñeca (en las armas taparía la mira).

    def _flat(self, verts, bone, material_index):
        self._finish(verts, bone, material_index, {v: Vector() for v in verts})

    def long_bone(self, start, end, radius_start, radius_end, bone, material_index, segments=12, tip=False):
        """Hueso de dibujo animado: cabeza gorda, caña recta y dos bultos en la otra punta (o punta de dedo)."""
        start, end = Vector(start), Vector(end)
        axis = (end - start).normalized()
        length = (end - start).length
        side = Vector((1, 0, 0))
        side = (side - axis * side.dot(axis)).normalized()
        up = side.cross(axis)
        thick = 1.95 if bone == "Arm" else 1.80  # Huesos gordos: la mano tiene que pesar al lado de la manga.
        a, b = radius_start * thick, radius_end * thick
        rings = [(-0.75 * a, 0.55 * a, 0.0), (0.0, a, 0.0), (1.15 * a, 0.66 * a, 0.0)]      # (avance, radio, bultos)
        if tip:
            rings += [(length - 0.7 * b, 0.82 * b, 0.0), (length + 0.75 * b, 0.34 * b, 0.0)]    # Acaba casi en punta, como una garra.
        else:
            rings += [(length - 1.25 * b, 0.64 * b, 0.0), (length - 0.1 * b, b, 1.0), (length + 0.65 * b, 0.62 * b, 1.0)]
        count = 8 if bone == "Arm" else 6
        rows = []
        for along, radius, lobes in rings:
            row = []
            for s in range(count):
                angle = 2 * math.pi * (s + 0.5) / count
                x, z = math.cos(angle), math.sin(angle)
                r = radius * (1 + lobes * (0.14 * abs(x) - 0.12 * (1 - abs(x))))
                row.append(start + axis * along + side * (r * x) + up * (r * z))
            rows.append(row)
        made = self._rings(rows)
        self._flat([v for row in made for v in row], bone, material_index)

    def pebble(self, center, scale, bone, material_index, seed):
        result = bmesh.ops.create_icosphere(self.bm, subdivisions=1, radius=1.0)
        for vertex in result["verts"]:
            p = vertex.co * (1 + 0.08 * math.sin(3.1 * vertex.co.x + seed) * math.cos(2.7 * vertex.co.y - seed))
            vertex.co = Vector(center) + Vector((p.x * scale[0], p.y * scale[1], p.z * scale[2])) * 1.70
        self._flat(result["verts"], bone, material_index)

    def sleeve(self, bone, material_index):
        """Manga que se ciñe hacia la muñeca y se abre un poco en el bajo, con picos desiguales y un ribete de color."""
        profile = [(-2.4, 0.066), (-0.70, 0.060), (-0.34, 0.055), (-0.12, 0.049), (0.030, 0.044), (0.066, 0.047), (0.093, 0.052), (0.104, 0.055)]
        sides = 12
        outer, inner = [], []
        for ring, (y, radius) in enumerate(profile):
            row, lining = [], []
            near = max(0.0, min(1.0, (y + 0.4) / 0.5))  # 0 lejos de la muñeca, 1 en la boca de la manga.
            y += self.sleeve_reach if ring else 0
            hem_ring = ring >= len(profile) - 2  # Las dos últimas vueltas hacen los picos juntas: entre ellas va el ribete.
            turn = 0 if hem_ring else 0.5 * (ring % 2)
            for s in range(sides):
                angle = 2 * math.pi * (s + turn) / sides
                sin, cos = math.sin(angle), math.cos(angle)
                r = radius * (1 + (0.06 * math.sin(3 * angle + 2.0 * ring) if ring > 0 and not hem_ring else 0))
                # La tela cuelga: por abajo sobra manga y por arriba se pega al hueso.
                hang = 1 + 0.22 * near * max(0.0, -sin) - 0.08 * near * max(0.0, sin)
                # Picos desiguales, más largos por abajo, donde pesa la tela.
                spike = (0.010 + 0.012 * max(0.0, -sin) + 0.004 * math.sin(5 * angle + 1.3)) if hem_ring else 0
                y_ring = y + (spike if s % 2 else -0.6 * spike) - 0.010 * near * max(0.0, -sin)
                row.append(Vector((r * 1.04 * cos, y_ring, r * 0.94 * sin * hang - 0.008 - 0.006 * near)))
                lining.append(Vector((row[-1].x * 0.92, y_ring - (0.002 if ring == len(profile) - 1 else 0), (row[-1].z + 0.008) * 0.92 - 0.008)))
            outer.append(row)
            inner.append(lining)
        made = self._rings(outer + inner[::-1], close=False)
        self._flat([v for row in made for v in row], bone, material_index)
        # Ribete: la última vuelta de la manga, por fuera y por el canto.
        hem = {v for row in made[len(profile) - 2:len(profile) + 1] for v in row}
        for face in {f for v in hem for f in v.link_faces}:
            if all(v in hem for v in face.verts):
                for loop in face.loops:
                    loop[self.tint] = (1, 1, 0, 1)

    def to_object(self, name, materials, armature):
        for face in self.bm.faces:
            face.smooth = False
        bmesh.ops.triangulate(self.bm, faces=self.bm.faces)
        return super().to_object(name, materials, armature)


def main():
    argv = sys.argv[sys.argv.index("--") + 1:]
    arm.PartBuilder = ToonBuilder

    arm.reset_scene()
    bone = arm.make_material("DeathBone", arm.BONE_COLOR, 0.8)
    cloth = arm.make_material("DeathCloth", (0.12, 0.08, 0.2, 1), 0.95)
    rig = arm.build_armature()
    ToonBuilder.sleeve_reach = 0.085  # Así asoma en pantalla.
    mesh = arm.build_mesh(rig, bone, cloth)
    arm.bake_light([mesh])
    print(f"MANOS DeathArmToon: {len(mesh.data.polygons)} triángulos")
    idle, touch = arm.build_idle(rig), arm.build_touch(rig)
    if len(argv) > 1:
        os.makedirs(argv[1], exist_ok=True)
        for view in arm.PREVIEW_VIEWS:
            rig.animation_data.action = idle
            arm.render_preview(os.path.join(argv[1], f"mano_{view}_reposo.png"), rig, 0, view)
            rig.animation_data.action = touch
            arm.render_preview(os.path.join(argv[1], f"mano_{view}_toca.png"), rig, arm.CONTACT_FRAME, view)
    arm.export(argv[0], rig, mesh, [idle, touch], "DeathArmToon")


if __name__ == "__main__":
    main()
