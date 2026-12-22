"""Pasa los 100 cameos al juego. Lo llama ../PeatonVario/peaton_vario.py al exportar; no se ejecuta solo.

Los diseños están en cameos.py (los 8 primeros), piezas.py y cien.py. Aquí cada pieza que no está en el ropero sale una
sola vez, como malla «Cameo_Hueco_Pieza», aunque la lleven varios, y la lista de quién lleva qué y sus colores se
escribe en CrowdCameos.cs. Para añadir a otro: una línea más en cien.py y volver a preparar los peatones variados.
"""
import os
import peaton_vario as pv
from peaton_vario import CLAVES, Builder

AQUI = os.path.dirname(os.path.abspath(__file__))
DESTINO = pv.base.PROJECT + 'Assets/_Project/Scripts/Crowd/Rendering/CrowdCameos.cs'
CORTE = "\nrig = base.load('Peaton')"      # De ahí en adelante, los scripts solo hacen imágenes.
# El hueco importa en el juego: el sombrero y las gafas se sueltan al morir y los ojos pasan a ser aspas.
HUECOS = {'sombrero_yakson': 'Sombrero', 'bicornio': 'Sombrero', 'tricornio': 'Sombrero', 'corona': 'Sombrero', 'gorro_pieles': 'Sombrero',
          'gorra_plana': 'Sombrero', 'gorra_ciclista': 'Sombrero', 'gafas_elvus': 'Gafas', 'gafas_grandes': 'Gafas', 'pestanas': 'Ojos'}
CON_CORONILLA = ('Pelo_Corto', 'Pelo_Melena', 'Pelo_Flequillo')


def cargar():
    ns = {'__file__': os.path.join(AQUI, 'cien.py'), '__name__': 'cien'}
    exec(open(ns['__file__'], encoding='utf8').read().split(CORTE)[0], ns)
    return ns, [(n, p, c) for n, p, c in ns['CAMEOS']] + [(n, p, c) for n, p, c, _ in ns['LISTA']]


def huella(b):
    pesos = tuple(tuple(sorted((k, round(v, 3)) for k, v in w.items())) for w in b.weights)
    return tuple(tuple(round(c, 4) for c in v) for v in b.verts), pesos, tuple(map(tuple, b.faces)), tuple(b.colors)


def nombre_pieza(funcion, usados):
    nombre = funcion.__qualname__.split('.')[0]
    raiz = HUECOS.get(nombre, 'Extra') + '_' + ''.join(t.capitalize() for t in nombre.split('_'))
    k = usados[raiz] = usados.get(raiz, 0) + 1
    return raiz if k == 1 else raiz + str(k)


def piezas(rig):
    ns, gente = cargar()
    ropero = {f: n for n, f in ns['P'].items()}
    hechas, nombres, usados, lineas = {}, {}, {}, []
    for nombre, partes, colores in gente:
        lleva = []
        for f in partes:
            if f in ropero:
                lleva.append(ropero[f])
                continue
            b = Builder()
            f(b, 2)
            clave = huella(b)
            if clave not in nombres:
                nombres[clave] = nombre_pieza(f, usados)
                hechas['Cameo_' + nombres[clave]] = b.mesh('Cameo_' + nombres[clave], rig)
            lleva.append(nombres[clave])
        # Al caerse el sombrero no puede quedar un agujero en el pelo.
        if any(p.startswith('Sombrero_') for p in lleva) and any(p in CON_CORONILLA for p in lleva) and 'Coronilla_Pelo' not in lleva:
            lleva.append('Coronilla_Pelo')
        for hueco in ('Sombrero_', 'Gafas_'):       # Al morir solo se suelta uno de cada.
            assert sum(p.startswith(hueco) for p in lleva) < 2, (nombre, lleva)
        paleta = {**ns['BASE'], **colores}
        lineas.append('            new CrowdCameo("%s",\n                "%s",\n                "%s"),' % (
            nombre, ' '.join(lleva), ' '.join(paleta[k] for k in CLAVES)))
    assert len(gente) == len({n for n, *_ in gente}) == 100, len(gente)
    texto = '''namespace GranVia.Crowd
{
    /// <summary>
    /// Los cameos: parodias de famosos, uno solo de cada en toda la ciudad. NO EDITAR A MANO: lo escribe
    /// Tools/Blender/Cameos/para_el_juego.py al exportar los peatones variados.
    /// </summary>
    public sealed class CrowdCameo
    {
        public readonly string Name;

        /// <summary>Sus piezas del ropero, separadas por espacios.</summary>
        public readonly string Pieces;

        /// <summary>Sus colores en hexadecimal, en el orden de <see cref="CrowdLookZone"/>.</summary>
        public readonly string Colors;

        private CrowdCameo(string name, string pieces, string colors)
        {
            Name = name;
            Pieces = pieces;
            Colors = colors;
        }

        public static readonly CrowdCameo[] All =
        {
%s
        };
    }
}
''' % '\n'.join(lineas)
    with open(DESTINO, 'w', encoding='utf8', newline='\n') as f:
        f.write(texto)
    print('CAMEOS', len(gente), 'piezas propias', len(hechas), 'triángulos', sum(len(o.data.polygons) for o in hechas.values()))
    return hechas
