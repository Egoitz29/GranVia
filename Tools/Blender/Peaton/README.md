# El peatón

Un único señor de traje azul, corbata roja, bigote y bombín, repetido 20.000 veces: **todos son iguales**, solo
cambia la estatura. Está modelado entero por script sobre `Tools/Blender/estilo.py`, con la paleta y las reglas de
`Docs/GuiaDeEstilo.md` (sin MakeHuman, sin Mixamo, sin texturas pintadas).

```
"C:/Program Files/Blender Foundation/Blender 5.0/blender.exe" -b -P Tools/Blender/Peaton/peaton.py
```

Escribe en `Assets/_Project/Art/Characters/Peaton/`:

| archivo | contenido |
|---|---|
| `Peaton.fbx` | esqueleto `Armature` y cinco mallas atadas: `Cerca`, `Medio`, `Lejos` (los vivos), `Muerto` (sin bombín, con la coronilla) y `Sombrero` (el bombín suelto); con el andar |
| `Peaton_Death1..3.fbx` | solo el esqueleto, con una muerte cada uno |

y las vistas previas `Docs/Estilo/peaton_blender.png` (reposo: tres LOD y el muerto), `peaton_pose.png` (andando)
y `peaton_arriba.png` (desde arriba, andando y las tres muertes). Las capturas en Play con DevCapture
(`peaton_unity_cerca.jpg`, `_aire`, `_noche` y `_muerto`) están en la misma carpeta.

Después, en Unity: **Tools > Gran Vía > Preparar el peatón** (importa, hornea la multitud y crea el ragdoll).

## Modelo

- Proporciones de la guía: 6 cabezas, chato, hombros anchos, manos y pies un 25 % más grandes, bombín un 30 %
  más grande. 1,82 m hasta lo alto del bombín. Mira a −Y en Blender (+Z en Unity).
- Piezas cerradas hechas con «lofts» (tubos, tornos y cajas achaflanadas): el chaflán va en las secciones. Cada
  cara lleva la UV a su celda de la paleta (`traje_azul`, `camisa`, `corbata`, `piel_clara`, `pelo_castano`,
  `bombin`, `tinta` en la cinta y los ojos, `zapato`, `fundicion` en los botones) y el degradado de la celda se
  reparte por la altura del personaje: los pies, algo más oscuros; los hombros y el bombín, más claros.
- LOD construidos, no diezmados (topes de la guía: 1.800 / 700 / 200):
  - `Cerca` (~1.700): tubos de 8–10 lados, solapas, botones, nariz, bigote, orejas, ojos, pulgar.
  - `Medio` (~690): tubos de 6–8 lados; sin solapas, botones, orejas ni ojos; pechera y corbata simples.
  - `Lejos` (~200): tubos de 4–6 lados, sin manos (el final del brazo va en color piel) ni cara; camisa y corbata
    son dos triángulos pintados. Manda la silueta: bombín, hombros y zapatos.
- Normales: suavizadas con aristas vivas a partir de 50° / 65° / 70° (más que en la calle, para que un tubo de
  8 lados se vea de tela y no facetado) y ponderadas por área. El horneado VAT las conserva (las toma de la malla
  deformada, no las recalcula).
- Los vivos no tienen coronilla (la tapa el bombín); el muerto sí, con pelo.

## Esqueleto

Propio, 22 huesos, con los nombres de siempre (los de Mixamo, sin prefijo), que buscan `CrowdRagdollBuilder` y
las rutas de las animaciones:

```
Hips ─ Spine ─ Spine1 ─ Spine2 ─┬─ Neck ─ Head
  │                             ├─ LeftShoulder ─ LeftArm ─ LeftForeArm ─ LeftHand
  │                             └─ RightShoulder ─ (igual)
  ├─ LeftUpLeg ─ LeftLeg ─ LeftFoot ─ LeftToeBase
  └─ RightUpLeg ─ (igual)
```

- Reposo en **A** (brazos 55° por debajo de la horizontal) y rodilla apenas adelantada (ayuda al IK).
- **Ejes**: el Z local de todos los huesos mira hacia delante (−Y), salvo pies y dedos, que lo tienen hacia arriba.
  Así, **girar en X positivo lleva el hueso hacia delante** en piernas, brazos, columna y cabeza, igual en los dos
  lados; en los pies, sube la puntera. En Z, los brazos se abren o se cierran: `LeftArm` Z −32° y
  `RightArm` Z +32° los dejan caídos junto al cuerpo (el signo cambia de lado).
- `Hips` es la raíz: su posición local es (x, arriba, delante) en metros (`clave(..., raiz=)` lo traduce).
- Pesos: piezas rígidas por hueso, con mezcla en codos, rodillas, cintura, columna y cuello.

## Animaciones (provisionales; las buenas son de B2)

- **Andar** (`Peaton`, 27 fotogramas a 30 fps = 0,9 s, ciclo exacto, en el sitio): pies por IK (el apoyado se
  desliza hacia atrás a ritmo de marcha, que es lo que mide `CrowdVatBaker` para la zancada), cadera que sube,
  baja y gira, brazos contrarios, horneado a claves.
- **Muertes** (`Peaton_Death1..3`): encogerse y caer de boca, desplomarse hacia atrás, de rodillas y de lado.
  Claves a mano sobre los brazos caídos del andar; acaban tumbados y conservan el desplazamiento.

Para hacer otras desde un script de Blender:

```python
import peaton as P                       # con Tools/Blender/Peaton en sys.path
rig, mallas = P.construir()              # escena limpia, esqueleto y mallas atadas
a = P.accion(rig, 'Peaton')
P.clave(rig, 0, {'LeftUpLeg': (20, 0, 0), **P.BRAZOS_CAIDOS}, raiz=(0, 0, -0.02))
...
P.exportar_modelo(rig, mallas, a, ultimo_fotograma)            # Peaton.fbx (el andar va con el modelo)
P.exportar_clip(rig, muerte, ultimo_fotograma, 'Peaton_Death1')
```

El FBX sale con los ajustes de siempre del peatón (sin `bake_space_transform`, que rompe la animación con huesos)
y sin la marca `granvia_estilo`: lo importa `CrowdVatAutoBake`, no `EstiloModelImporter`.
