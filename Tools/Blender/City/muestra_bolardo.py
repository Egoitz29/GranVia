"""Bolardo de muestra (tarea A0): la prueba de que estilo.py, el importador y el shader encajan.

    blender -b -P Tools/Blender/City/muestra_bolardo.py

Escribe Assets/_Project/Art/Estilo/Paleta.png, Assets/_Project/Art/Estilo/Muestra/Bolardo.fbx y una vista
previa en Docs/Estilo/bolardo_blender.png. El bolardo de la calle lo rehace B4 en props.py; este se queda como
ejemplo de cómo se escribe una pieza: cada LOD se construye con menos detalle, no se diezma.
"""

import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..'))
import estilo as E  # noqa: E402

F, L = 'fundicion', 'laton'


def bolardo(detalle):
    """Bolardo de fundición madrileño, engordado: plinto ancho, fuste que se estrecha, anillo de latón y
    cabeza en cúpula con botón. Detalle 0, 1, 2 = LOD0, LOD1, LOD2."""
    if detalle == 2:  # 6 lados, sin chaflanes ni botón: el anillo queda pintado.
        perfil = [(0.17, 0.0, F), (0.17, 0.06, F), (0.12, 0.15, F), (0.106, 0.69, L), (0.106, 0.76, F),
                  (0.06, 0.92, F), (0.0, 0.95, F)]
        return E.torno('Bolardo', perfil, lados=6)

    c = 0.012 if detalle == 0 else 0.0  # chaflán del perfil (el bisel de esta pieza)
    perfil = [(0.17, 0.0, F)]
    perfil += [(0.17, 0.06 - c, F), (0.17 - c, 0.06, F)] if c else [(0.17, 0.06, F)]
    perfil += [(0.128, 0.09, F), (0.12, 0.15, F),       # faldón
               (0.104, 0.68, F)]                        # fuste
    if c:
        perfil += [(0.104 + c, 0.68 + c, L), (0.124, 0.70, L), (0.124, 0.75, L), (0.104 + c, 0.77 - c, F)]
    else:
        perfil += [(0.124, 0.69, L), (0.124, 0.76, F)]
    perfil += [(0.096, 0.79, F), (0.114, 0.81, F)]       # cuello y cabeza
    cupula = [(0.11, 0.845), (0.092, 0.885), (0.06, 0.915), (0.03, 0.93)]
    perfil += [(r, z, F) for r, z in (cupula if detalle == 0 else cupula[1::2])]
    if detalle == 0:
        perfil[-1] = (0.03, 0.93, L)
        perfil += [(0.034, 0.95, L), (0.0, 0.965, L)]   # botón
    else:
        perfil += [(0.0, 0.955, F)]
    o = E.torno('Bolardo', perfil, lados=(12, 8)[detalle])
    E.ocluir_base(o, alto=0.1, minimo=0.65)
    return o


def main():
    E.escribir_paleta(E.ruta_paleta())
    E.limpiar()
    objs = E.lods('Bolardo', bolardo, 'pequeno')
    E.exportar(objs, E.ruta_assets('Art/Estilo/Muestra/Bolardo.fbx'))
    E.vista_previa(objs, os.path.join(E.raiz_proyecto(), 'Docs', 'Estilo', 'bolardo_blender.png'))


main()
