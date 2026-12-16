# El peatón

Un único señor de traje azul, corbata roja, bigote y bombín, repetido 20.000 veces: **todos son iguales**, solo
cambia la estatura. Está modelado entero por script sobre `Tools/Blender/estilo.py`, con la paleta y las reglas de
`Docs/GuiaDeEstilo.md` (sin MakeHuman, sin Mixamo, sin texturas pintadas).

```
"C:/Program Files/Blender Foundation/Blender 5.0/blender.exe" -b -P Tools/Blender/Peaton/animaciones.py
```

(`peaton.py` hace lo mismo: construye el modelo y llama a `animaciones.py`). Con la variable de entorno
`GRANVIA_SIN_EXPORTAR=1` solo calcula, comprueba y pinta las vistas previas, sin tocar los FBX.

Escribe en `Assets/_Project/Art/Characters/Peaton/`:

| archivo | contenido |
|---|---|
| `Peaton.fbx` | esqueleto `Armature` y cinco mallas atadas: `Cerca`, `Medio`, `Lejos` (los vivos), `Muerto` (sin bombín, con la coronilla) y `Sombrero` (el bombín suelto); con el andar normal |
| `Peaton_Andar_Cansino.fbx`, `Peaton_Andar_Brioso.fbx` | solo el esqueleto, con otro ritmo de andar |
| `Peaton_Huir.fbx` | solo el esqueleto, con la carrera de huida |
| `Peaton_Death1..3.fbx` | solo el esqueleto, con una muerte cada uno |

y las vistas previas de `Docs/Estilo/`: `peaton_blender.png` (reposo: tres LOD y el muerto), `peaton_pose.png`
(el andar normal de perfil, seis fases), `peaton_andares.png` (los cuatro andares de perfil), `peaton_arriba.png`
(desde arriba, andando y las tres muertes), `peaton_muerte1..3.png` (cada muerte paso a paso) y
`peaton_muertes_final.png` (cómo quedan). Las capturas en Play con DevCapture están en la misma carpeta.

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
- Todos tienen coronilla, también los vivos: en las muertes de la multitud el bombín sale volando y la cabeza
  queda al aire. En `Cerca` es la del muerto (con su remate); en `Medio` y `Lejos`, una tapa más sencilla.
  Triángulos: 1.744 / 694 / 200.

## Esqueleto

Propio, 23 huesos, con los nombres de siempre (los de Mixamo, sin prefijo), que buscan `CrowdRagdollBuilder` y
las rutas de las animaciones, más `Hat` para el bombín:

```
Hips ─ Spine ─ Spine1 ─ Spine2 ─┬─ Neck ─ Head ─ Hat
  │                             ├─ LeftShoulder ─ LeftArm ─ LeftForeArm ─ LeftHand
  │                             └─ RightShoulder ─ (igual)
  ├─ LeftUpLeg ─ LeftLeg ─ LeftFoot ─ LeftToeBase
  └─ RightUpLeg ─ (igual)
```

- `Hat` sale de la cabeza en la base del bombín, y el bombín pesa todo en él. Andando va pegado a la cabeza; en
  las muertes se suelta y vuela. El ragdoll no lo usa: tiene su bombín suelto con física (la malla `Sombrero`).

- Reposo en **A** (brazos 55° por debajo de la horizontal) y rodilla apenas adelantada (ayuda al IK).
- **Ejes**: el Z local de todos los huesos mira hacia delante (−Y), salvo pies y dedos, que lo tienen hacia arriba.
  Así, **girar en X positivo lleva el hueso hacia delante** en piernas, brazos, columna y cabeza, igual en los dos
  lados; en los pies, sube la puntera. En Z, los brazos se abren o se cierran: `LeftArm` Z −32° y
  `RightArm` Z +32° los dejan caídos junto al cuerpo (el signo cambia de lado).
- `Hips` es la raíz: su posición local es (x, arriba, delante) en metros (`clave(..., raiz=)` lo traduce).
- Pesos: piezas rígidas por hueso, con mezcla en codos, rodillas, cintura, columna y cuello.

## Animaciones (`animaciones.py`)

Todas por script, sin Mixamo y sin restricciones de Blender: la pose se calcula en Python (FK con las matrices de
reposo de los huesos e IK analítica de dos huesos para piernas y para el brazo que sujeta el bombín) y se clava
cada fotograma. Se comprueban con la malla deformada (piel lineal con numpy, como el modificador Armature): pies
que se hunden o flotan, zancada medida igual que en Unity, ciclo que cierra y cuerpo tumbado apoyado en el suelo.
El informe sale por la consola de Blender (`animaciones: …`).

**Andares**, a 30 fps, en el sitio y en ciclo exacto. El pie apoyado se desliza hacia atrás a la velocidad de
diseño y rueda sobre el talón y luego sobre la bola del pie, siempre pegado al suelo; el del aire despega sin
rozar. La cadera baja lo justo para que la pierna llegue (sin rodillas que saltan). **Todos empiezan (fase 0)
con el talón izquierdo tocando el suelo**: un peatón puede cambiar de andar sin cambiar de pie.

| clip | fotogramas | velocidad | carácter |
|---|---|---|---|
| `Peaton` (normal) | 24 (0,80 s) | 1,30 m/s, zancada 1,04 m | balanceo de cadera, brazos contrarios, el bombín acompaña el bote de la cabeza |
| `Peaton_Andar_Cansino` | 28 (0,93 s) | 1,02 m/s, zancada 0,95 m | cargado de hombros, cabeza baja, pasos cortos y arrastrados |
| `Peaton_Andar_Brioso` | 22 (0,73 s) | 1,58 m/s, zancada 1,16 m | pecho fuera, brazos que bombean, rebote |
| `Peaton_Huir` | 18 (0,60 s) | 2,6 m/s, zancada 1,56 m | carrera inclinada con fase de vuelo, la mano derecha sujeta el bombín |

En Unity cada peatón usa el andar cuya velocidad se parece más a su velocidad de crucero, y el de huida cuando
está muy asustado (`AgentAnimationSystem`). La fase avanza por los metros recorridos de verdad, así que los pies
no patinan aunque vaya más rápido o más lento que el diseño.

**Muertes**, por claves con curvas de caída (aceleran como con gravedad, rebotan un poco y se quedan quietas);
acaban tumbados y conservan el desplazamiento. El bombín (hueso `Hat`) sale despedido, vuela con gravedad, cae al
suelo lejos del cuerpo y se balancea hasta pararse.

| clip | duración | qué hace |
|---|---|---|
| `Peaton_Death1` | 1,30 s | se lleva las manos al pecho, se le doblan las rodillas y se desploma de boca, con la cara de lado |
| `Peaton_Death2` | 1,10 s | sacudida, brazos arriba y cae hacia atrás tieso como una tabla; el bombín acaba boca abajo |
| `Peaton_Death3` | 1,53 s | se agarra el pecho, cae de rodillas (rebote), se tambalea y se derrumba de lado hecho un ovillo |

No hay reposo ni respingo: la VAT no mezcla clips, así que pasar de andar a quieto sería un salto. El respingo de
quien ve morir a alguien es la huida.

Para hacer otras desde un script de Blender, con las piezas de `animaciones.py` (`Esqueleto`, `Pose`,
`pierna_ik`, `brazo`, `clavar`…) y las de `peaton.py`:

```python
import peaton as P                       # con Tools/Blender/Peaton en sys.path
rig, mallas = P.construir()              # escena limpia, esqueleto y mallas atadas
a = P.accion(rig, 'Peaton')
P.clave(rig, 0, {'LeftUpLeg': (20, 0, 0)}, raiz=(0, 0, -0.02))
...
P.exportar_modelo(rig, mallas, a, ultimo_fotograma)            # Peaton.fbx (el andar va con el modelo)
P.exportar_clip(rig, muerte, ultimo_fotograma, 'Peaton_Death1')
```

Un clip nuevo de andar se hornea si se añade su nombre en `CrowdVatAutoBake` (`WalkVariantNames`, como mucho dos
variantes más la huida: el shader guarda cuatro andares).

El FBX sale con los ajustes de siempre del peatón (sin `bake_space_transform`, que rompe la animación con huesos)
y sin la marca `granvia_estilo`: lo importa `CrowdVatAutoBake`, no `EstiloModelImporter`.

### Comprobado en Unity

Horneado con *Tools > Gran Vía > Preparar el peatón* (la VAT lleva los cuatro andares seguidos y luego las tres
muertes; el perfil guarda la zancada de cada uno, medida en la VAT) y probado en Play con `DevCapture`, que tiene
órdenes para esto:

- `pasos [SEGUNDOS] [RADIO]`: para cada LOD, el salto al cerrar el ciclo frente al mayor paso entre fotogramas;
  luego sigue a 40 peatones y mide cuánto se desliza el pie apoyado respecto a lo que avanzan, por andar, y lo
  mismo para un peatón ideal que va recto a su velocidad.
- `asustar RADIO` asusta a la multitud alrededor de la cámara (para ver la huida); `matar DX DZ RADIO` mata en un
  corro delante del jugador.
- `medirmuertes`: el ragdoll arranca en la pose de la VAT, en cada andar.

Resultados (diciembre de 2026):

- Ciclo: al cerrarse salta menos que un paso normal entre fotogramas en los tres LOD (normal 4,7 cm frente a 12,2;
  cansino 3,6/10,7; brioso 6,0/16,8; huida 8,1/22,1).
- Pies: el peatón ideal no patina (0,1 %). En la multitud el pie apoyado se desliza una mediana del 1–5 % de lo que
  avanza; el percentil 90 llega al 14–25 %, cuando el peatón gira o esquiva, porque la malla gira con él.
- Ragdoll: arranca a menos de 3 cm de la pose del andar que llevaba. Las muertes de la VAT se quedan en el suelo:
  como mucho se despegan 3 cm en un rebote.
- Mallas: enteras en los tres LOD, de cerca, a media distancia y desde arriba.

![Andares](../../../Docs/Estilo/peaton_b2_andares.jpg)
![Huida](../../../Docs/Estilo/peaton_b2_huida.jpg)
![Muriendo](../../../Docs/Estilo/peaton_b2_muriendo.jpg)
![Muertos](../../../Docs/Estilo/peaton_b2_muertos.jpg)
