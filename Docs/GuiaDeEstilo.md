# Guía de estilo del arte 3D

Manda sobre cualquier decisión de arte. Lo que aquí es una regla, en código está en
`Tools/Blender/estilo.py` (Blender), `Tools/Shaders/City/CityCore.hlsl` + `Prop.body` (shader),
`Assets/_Project/Scripts/Editor/EstiloModelImporter.cs` (importación) y `CityAtmosphere.cs` (luz).
Capturas de antes y después en `Docs/Estilo/`.

## 1. La idea

Una Gran Vía **cálida, limpia y de juguete caro** a la que la Muerte le va echando **tinta**.

De las referencias (Unharvest, A Game About Digging A Hole, Lost Bitcoin, Chop Chop Inc.) nos quedamos con lo
que comparten, no con nada suyo:

- **Formas gruesas y legibles.** Volúmenes simples, algo engordados; la silueta se entiende a 30 m.
- **Biseles marcados** que atrapan la luz: el borde claro es lo que da el acabado «pulido».
- **Color plano** con un **degradado suave** de abajo arriba. Nada de ruido, mugre ni texturas escaneadas.
- **Luz cálida y sombras de color** (lila, azul), nunca grises. Mucho contraste de valor, poco detalle.
- **Pocas cosas brillan**, y cuando lo hacen, con bloom generoso.

Lo nuestro, encima: **hueso, tinta, oro y brasa** del árbol de habilidades y de la tinta que absorbe la mano. La
ciudad empieza viva y soleada; la tinta llega con la Muerte (sombras, viñeta, bordes) y crece al apagarse.

## 2. Paleta

Fuente única: `FILAS` en `estilo.py` (nombre, hex y acabado de cada celda del atlas). Las tablas son un
resumen. **Un color nuevo se añade al final de su fila; nunca se reordena** (movería las celdas de todo).

**La Muerte** (los del árbol de habilidades):

| hueso | hueso cálido | hueso apagado | tinta | tinta parda | oro | oro viejo | brasa | carmesí | pergamino |
|---|---|---|---|---|---|---|---|---|---|
| `#DECFAD` | `#EDD9A8` | `#9E9480` | `#171112` | `#231A17` | `#E6B55C` | `#B88A3E` | `#FF4D1F` | `#DB3324` | `#EDDEBD` |

Tela de la manga `#2A2228` / `#3D3238`. Ramas: sombra `#AD8AFF`, marca `#A3DB75`, aura `#70DBE6`.
La tinta **no es negro puro**: es `#171112`, y así se usa en viñeta, contornos y bordes.

**Ciudad de día** (fachadas, suelo, mobiliario, plantas):

| crema | arena | ocre | terracota | ladrillo | cornisa | granito | pizarra | zinc |
|---|---|---|---|---|---|---|---|---|
| `#EBD9BA` | `#D9B98E` | `#CF9B5C` | `#C9805F` | `#B0614A` | `#F3EAD8` | `#A9A39A` | `#4F5866` | `#6F7C8A` |

| losa | losa oscura | bordillo | asfalto | pintura vial | fundición | verde forja | latón | madera |
|---|---|---|---|---|---|---|---|---|
| `#D2C3A7` | `#B4A386` | `#9C958A` | `#4B4A55` | `#EFE8D8` | `#34322F` | `#3E5248` | `#C9A15A` | `#A8754B` |

Fachadas pintadas (para que las casas vecinas no compartan color): salmón `#DB9A7C` · salvia `#9FB08C` · niebla
`#8AA5B8` · mostaza `#DDAF5A`.

Toldos `#C8453A` `#3F7A5A` `#EFE3C8` · cristal `#8FB8C9` · hoja `#6E9A4B` `#8DB359` `#4E7A3C` · tronco `#6B5041`
· agua `#4FA3B8` · otoño `#C9773E` `#E0A04F`.

**Ciudad apagándose** (la pone `CityAtmosphere` según el % de ciudad apagada):

| | día 0 % | tarde 25 % | ocaso 50 % | hora azul 64 % | noche 82 % | medianoche 100 % |
|---|---|---|---|---|---|---|
| sol / luna | `#FFEDD1` | `#FFCC8F` | `#FF8038` | — | `#8CA6FF` | `#94ADFF` |
| tinte de sombra | `#DBD1F7` | `#E0C7EB` | `#CCA8DB` | `#A89EE6` | `#8C85D1` | `#736BB3` |
| niebla | `#CCDBE8` | `#EDCCA1` | `#D17A54` | `#453F63` | `#212942` | `#171C2B` |

Luces: farola `#FFB86B`, ventana `#FFD08A`, neón `#FF5C8A` / `#5CE1FF`.

**Gente** (el peatón de bombín): traje `#2F4A7D` (luz `#3E5E96`; variantes `#4A4C55`, `#6A4E3B`), camisa
`#F1EBDD`, corbata `#B5302A`, bombín `#1E1B1C`, piel `#E7B999` `#C98E6A` `#8D5A3D`, zapato `#4A2F22`.

Reglas: saturación media-alta en la ciudad viva; nada de blanco ni negro puros (blanco = `#F3EAD8`, negro =
tinta). El oro y la brasa son de la Muerte: en la ciudad, el latón (`#C9A15A`) es el único dorado.

## 3. Formas y proporciones

- **Todo un 20–30 % más grueso que en la realidad**: patas, barandillas, postes, marcos. Nada más fino de
  **4 cm** (se pierde a 10 m y parpadea). Las alturas se respetan (el jugador mide 1,8 m y lo nota).
- **Peatón**: algo chato y **cabezón (6 cabezas de alto)**, hombros anchos, manos y pies un 25 % más grandes,
  bombín un 30 % más grande. Se lee desde arriba por el bombín y los hombros. Sin dedos sueltos en LOD1/2.
- **Mano de la Muerte y armas**: las ve el jugador siempre; huesos gruesos y redondeados, falanges marcadas,
  manga de tela pesada con pliegues grandes (3–4, no 20).
- **Edificios**: como la gente, **pocas piezas, grandes y cada una de su color**. Plantas de 4,5 m y vanos de 4–5 m
  (4 a 6 plantas, no 8 de ventanitas), ventanas de 2,2 m hundidas 28 cm con marco gordo de color, contraventanas o
  toldos, cornisa en escalones que sale 1,25 m, balcones con barrotes de 8 cm. Cada casa es un **esquema de cuatro
  colores** (`Scheme` en `CityBlocks`: muro, bajos, acento y tejado) y dos vecinas nunca repiten.
- **Nada a escuadra perfecta**: los vértices de la ciudad tiemblan un poco según su posición (6 cm en edificios,
  `CityMesh.Wonk`; 1,5–3 cm en mobiliario, `estilo.facetar`), como los de los peatones. Va por posición: las
  piezas siguen encajando y los LOD coinciden.
- **Rascacielos y monumentos**: lo mismo a su escala. Un relieve son tres figuras de 5 m, no veinte de 1 m; una
  celosía, aspas de 3–6 m que se ven desde el otro extremo de la avenida.
- **Árboles**: copa en 3–5 volúmenes redondeados y facetados, no tarjetas de hojas.

## 4. Triángulos y LOD

Topes por LOD (los comprueba `estilo.lods`; pasarse obliga a simplificar):

| tipo | LOD0 | LOD1 | LOD2 | ejemplos |
|---|---|---|---|---|
| pequeño | 500 | 200 | 80 | bolardo, papelera, señal, silla |
| mediano | 1.000 | 400 | 120 | banco, farola, jardinera, mesa, caja de servicios |
| grande | 3.000 | 1.200 | 300 | quiosco, marquesina, boca de metro, carrito |
| hito | 6.000 | 2.000 | 500 | fuente, monumento |
| árbol | 1.500 | 600 | 150 | |
| peatón | 1.800 | 700 | 200 | se repite 20.000 veces |
| mano / arma | 6.000 / 3.000 | — | — | primera persona, sin LOD |

- Cada LOD se **construye** con menos detalle (menos lados, sin chaflanes, piezas pequeñas fuera), no se
  diezma: el diezmado es el último recurso. Ver `Tools/Blender/City/muestra_bolardo.py`.
- Cortes (alto en pantalla): LOD0 > 25 %, LOD1 > 8 %, LOD2 > 1,5 %, debajo nada. Los pone el importador.
- LOD2 conserva la silueta y los colores grandes; los detalles de color pueden quedarse pintados sin geometría.

## 5. Biseles y normales

- **La ciudad va en caras planas** (`calle.terminar` marca la pieza y `estilo.facetar` lo hace al montar el LOD), como
  los peatones: 6–10 lados en lo redondo y cada cara con su tono. LOD2 se suaviza para que no parpadee de lejos.
  Lo que sigue sobre normales ponderadas vale para la mano y las armas.

- **Bisel en todas las aristas vivas** de más de 30°: 6 % del lado menor, **entre 1,5 y 4 cm**, 1 segmento
  (`estilo.biselar` / `caja`). En mano y armas, 2 segmentos. En piezas de torno, el chaflán va en el perfil.
- **Normales**: suavizado con aristas vivas por ángulo (35° en LOD0, 50° en LOD1, 65° en LOD2) y **normales
  ponderadas por área** (`estilo.normales`): caras grandes planas, biseles que recogen la luz. Se exportan y
  Unity las usa tal cual; no se recalculan.
- Nada de caras ocultas ni dobles; se borra lo que no se ve (bajos apoyados en el suelo, interiores).

## 6. Color y material

- **Sí al atlas de paleta**: `Assets/_Project/Art/Estilo/Paleta.png`, 256 × 256, celdas de 16 px (lo escribe
  `estilo.escribir_paleta`). Cada cara lleva la UV al centro de su celda; la **v** dentro de la celda da el
  degradado (arriba el hex, abajo un 20 % más oscuro; `estilo` lo reparte por la altura de la pieza).
- **Un material para la ciudad y otro para las armas**, los dos con el atlas y el shader `GranVia/City/Prop`:
  `Art/Estilo/PaletaCiudad.mat` (luz de los peatones: `_SunSoftness` 3 y `_FaceTone` 1; lo pone `StreetArtPreparer` en
  los prefabs) y `Art/Estilo/Paleta.mat` (sin eso, el que pone el importador). Mil piezas distintas comparten material y se agrupan bien. Sin texturas pintadas, sin mapas de normales, sin mapas de rugosidad.
- **Acabado** en el alfa de la celda: mate (suavidad 0,15, la mayoría), satinado (0,4: hierro pintado, hueso),
  brillo (0,7: luces, zapatos), cristal (0,9), metal (0,55: latón, acero) y metal mate (0,3: zinc). Nada de
  metal fuera de esos colores.
- **Color de vértice**: r = oclusión (contacto con el suelo, `estilo.ocluir_base`), g = luz propia (se
  enciende de noche, `estilo.luz_propia`), b = viento (copas, toldos). Alfa = 1.
- Los shaders procedurales de la calle (fachadas, suelo) usan los mismos colores de la paleta.

## 7. Luz y sombreado

Lo hace `CityShadeStyled` en `CityCore.hlsl`, que usan todos los shaders de la ciudad (fachada, suelo, follaje,
luces, pájaros y `Prop`):

- **Dos tonos con paso suave**: luz y sombra separadas por un paso de ancho `_CityRampSoftness` (0,12 de día,
  0,2 a medianoche), no el degradado de Lambert. Las sombras arrojadas también se escalonan.
- **Sombras teñidas** (`_CityShadowTint`, de lila claro a tinta violeta, tabla del punto 2) y una **franja
  cálida** en el terminador.
- **Brillos recortados** (una mancha limpia) y reflejos del cielo solo en lo pulido (cristal, charcos, metal).
- **Farolas** con charcos de luz de paso suave. Las luces propias suben con `_CityNight`.
- **Tono por cara** (`CityFaceTone`): cada cara, un pelo más clara u oscura según hacia dónde mira, también a la
  sombra. Es lo que hace que un edificio en sombra siga teniendo volumen. En las fachadas, además, `FacetTone`
  parte los paños lisos en triángulos grandes casi del mismo color.
- **Los cristales son planos**: color liso con uno o dos reflejos en diagonal; cortinas y género, manchas grandes.
- En la ciudad el metal cuenta solo un 30 % (`_FaceTone`): el latón entero de metal se veía negro.
- Ambiente aplanado hacia arriba para que las caras de un objeto no se ensucien entre sí. SSAO sí, flojo.

## 8. Contorno y tinta

- **Sin contorno en la ciudad.** Las referencias no lo usan, y con 20.000 peatones duplicaría el coste.
- **Borde de tinta** (`_InkRim` del material, 0,35 por defecto): las siluetas de los objetos sueltos se
  oscurecen hacia la tinta, más cuanto más apagada está la ciudad (`_CityInk`). Suelo y fachadas, 0.
- **Contorno de tinta (casco invertido) solo en lo que es de la Muerte**: mano, manga, armas, y lo que ella
  marca. Está en el mismo shader: `_OutlineWidth` en cm vistos a 10 m, que es un grosor fijo en pantalla
  (1 ≈ 1 px a 1080p; 3–4 para mano y armas; 0 = sin
  contorno) y `_OutlineColor` = tinta. Esas piezas usan una copia de `Paleta.mat` con contorno
  (`Resources/Arsenal/PaletaMuerte.mat`, 3,5).
- El contorno es el pase `SRPDefaultUnlit`, y **URP lo dibuja aunque el grosor sea 0**: con toda la calle en
  `Paleta.mat` costaba unos 7 ms de hilo de render. `ContornoPases` (editor) lo apaga en cada material de
  `GranVia/City/Prop` con `_OutlineWidth` = 0, al importar y desde «Gran Vía › Arte › Ajustar pases de contorno».
  Un material nuevo con contorno solo necesita `_OutlineWidth` > 0.
- La tinta de efectos (`SoulCollectFx`) es la referencia de forma: manchas gruesas, gotas, humo pintado.

## 9. Postproceso y paso del día a la medianoche

En `CityAtmosphere` (volumen propio, prioridad 50) y `Settings/GranViaVolumeProfile.asset`:
tonemapping Neutral, viñeta **color tinta** (no negra), virado de color (sombras hacia `#6B6194`, luces hacia
`#9E8C70`), bloom con umbral 1,05 solo para lo que brilla. Saturación +10 y contraste +20 de día, con la exposición algo
por debajo de cero (−0,12): con más, el suelo de losa sale casi blanco y la calle se lava. La saturación cae de noche.

La oscuridad (0 → 1, lo que lleva segado la Muerte) recorre seis etapas, que se mezclan entre sí:

| oscuridad | etapa | luz | niebla | viñeta | bloom |
|---|---|---|---|---|---|
| 0 | mañana clara | sol alto, blanco cálido, 1,6 | azul muy claro, 140–1500 m | 0,18 | 0,25 |
| 0,25 | tarde dorada | sol más bajo, ámbar, 1,6 | arena, 100–1150 m | 0,22 | 0,45 |
| 0,5 | ocaso | sol rasante, naranja, 1,4 | terracota, 70–900 m | 0,27 | 0,7 |
| 0,64 | hora azul | sin sol; sale la luna; farolas y escaparates encendidos; empiezan los charcos | lila, 50–650 m | 0,30 | 1 |
| 0,82 | noche | luna, unos 0,35; calle mojada | azul noche, 35–480 m | 0,36 | 1 |
| 1 | medianoche | solo la luna, 0,42; saturación −58 | tinta azul, 25–330 m | 0,44 | 0,8 |

- **La luna no ilumina como un sol**: 0,3 y 0,42 (C9 la bajó de 0,35 y 0,5), para que al 90 % fachadas y acera
  sean azul noche y no lila claro. Lo que brilla de noche son las farolas (`CityLights`, `#FFB86B`), los
  escaparates y el agua.
- Sombras: `PC_RPAsset` a 100 m, dos cascadas, suaves. No hacen falta más: lo que queda lejos lo tapa la niebla.
- Los efectos de la calle (agua de las fuentes, vapor de los carritos) son de la familia de tinta de `InkFx`
  (gotas y humo pintado), no partículas blandas: así casan de día y de noche sin retocar el color a mano.

## 10. Exportación

- **Escala 1 = 1 m**, Z arriba y −Y delante en Blender; el FBX sale con Y arriba y −Z delante
  (`estilo.exportar`). En Unity: escala 1, rotación 0, el pivote en la base, centrado en la huella.
- **Nombres**: `Pieza_LOD0`, `Pieza_LOD1`, `Pieza_LOD2` (Unity monta el LODGroup). Sin LOD, solo `Pieza`.
  Nombres de archivo y de objeto en español sin tildes, en CamelCase (`Bolardo.fbx`, `PapeleraAlta`).
- **Carpetas**: scripts en `Tools/Blender/<zona>/` sobre `estilo.py`; FBX en `Assets/_Project/Art/<zona>/Models/`
  (calle: `Art/City/Models`); el muestrario de estilo y las pruebas en `Art/Estilo/`.
- **Importación automática**: `estilo.exportar` marca cada objeto con `granvia_estilo`; con esa marca
  `EstiloModelImporter` pone el material de la paleta, normales del archivo, sin tangentes, sin materiales
  propios y los cortes de LOD. No hay que tocar el importador a mano.
- Colisiones: no van en el FBX; las añade el prefab (primitivas) o `StreetDresser`.
- Cada script deja una vista previa (`estilo.vista_previa`) para revisar sin abrir Unity.

## 11. Comprobar

- **Muestrario de estilo**: menú «Gran Vía › Arte › Colocar muestrario de estilo» (o, sin tocar el editor,
  `menu Gran Vía/Arte/Colocar muestrario de estilo` en `Temp/GranViaEditor/task.txt`, ver `EditorTaskBridge`).
  Pone una fila de piezas delante de donde sale el jugador; añade las tuyas en `StyleShowcaseMenu.Models`.
- **DevCapture** (T6c en `Docs/HojaDeRuta.md`): `muestrario 2.6` encuadra la fila; `oscuridad 0..1` fuerza la
  hora. Revisa siempre de día, al 50 % y al 90 %, de cerca y desde lejos (que el LOD no salte).
- Tras exportar de Blender: `reimport Assets/_Project/...fbx` en `task.txt`, o `refresh`.

## 12. Capturas de referencia (`Docs/Estilo/`)

- `antes_calle*.jpg` / `despues_calle*.jpg`: la calle al empezar, al 50 % y al 90 % con la luz y el shader
  anteriores y con los de esta guía (sombras lila, paso de luz, viñeta de tinta, virado).
- `despues_bolardo_*.jpg`: el muestrario (a la izquierda, el bolardo antiguo; a la derecha, tres del de
  muestra) de día, de lejos (LOD), al 50 % y al 90 %. `bolardo_blender.png`: sus tres LOD en Blender.
  C9 borró el FBX de muestra (`Art/Estilo/Muestra`), que ya nada usaba. `Tools/Blender/City/muestra_bolardo.py`
  se queda como patrón y lo vuelve a exportar si hace falta.
- `ciudad_*_antes_despues.jpg`: los edificios y el mobiliario de los tres mapas antes y después de hacerlos con el
  estilo de los peatones (diciembre de 2026).
- `final/`: la pasada final de C9 (de la mañana a la medianoche, armas, árbol, rincones de la calle) y su
  `RESUMEN.md`, con lo que quedó pendiente.
- `referencia_arbol.jpg`: el árbol de habilidades, la referencia de hueso, tinta, oro y brasa.
- La tinta de `SoulCollectFx` vuela en menos de un segundo y DevCapture no la pilla en vuelo (`segar` espera
  a que caiga el cuerpo); su forma está descrita en el código.

## 13. Interfaz (HUD y textos)

- La referencia es el árbol de habilidades: todo se dibuja en `OnGUI` con el atlas de `TreeAtlasPainter` en un
  solo lote GL. El resto de la interfaz lo hace igual a través de `HudPainter` (Gameplay): paleta de §2 como
  constantes, `Unit` (medidas pensadas para 1080 px de alto), `Begin`/`End` del lote y piezas ya hechas
  (`Medal`, `Tile`, `Bar`, `Ornament`, `Frame`, `InkBacking`, `NineSlice` de pergamino o de pastilla).
- **Low poly, como la calle**: las piezas del atlas son facetadas, no redondas ni con grano. Fichas, rombos y
  medallones son gemas (`TreeAtlasPainter.Gem`: un bisel por lado y una cara en pirámide baja, cada faceta de
  un tono según la luz de arriba a la izquierda); los brillos van en escalones octogonales, el humo es un
  mosaico de triángulos y los anillos son polígonos de 8–16 lados. En los iconos, `G.Circle`, `Ring`,
  `Ellipse`, `Arc` y `Curve` ya salen facetados (6–14 lados, curvas de 7 tramos).
- Formas solo en `EventType.Repaint`; el texto (`HudPainter.Text`) va después del lote y lleva un halo de tinta
  y una sombra, así se lee sobre la calle sin cajas negras. Dos letras en todo el juego, en `Resources/Fonts`
  (OFL): **New Rocker** para números, nombres y títulos (lo que va en negrita) y **Grenze** para el resto
  (`GameFonts.For`). Los títulos van con mayúscula inicial (`GameFonts.Title`), nunca en mayúsculas espaciadas:
  en gótica no se leen.
- Hueso para lo que se lee, oro para lo que importa (almas, arma elegida, cifras del final), brasa para avisos
  (cargador bajo, impacto), tinta parda y roja solo sobre pergamino (la Lista). Nunca negro puro ni blanco puro.
- Los fondos son manchas de tinta suaves (`InkBacking`), no rectángulos. Los iconos son glifos del atlas
  (`UpgradeGlyph`); si falta uno, se añade a `TreeGlyphs` con las mismas formas SDF.
- Marcador (arriba a la izquierda, `GameHud`): almas en oro, «N segados» y el % de ciudad apagada, y debajo la
  **esfera del día**, cuatro tramos (mañana hueso, tarde oro, ocaso brasa, noche lila) que se encienden hasta donde
  ha llegado la Muerte, con un rombo que marca el punto y la luna al final. Así el marcador cuenta lo mismo que la
  luz de la calle. Nada de barras que al empezar no se mueven.
- Lo que vale cero no se enseña.
- La ayuda de controles son **teclas de hueso** achaflanadas (rectángulos, sin piezas del atlas, letra de pluma) con la acción al lado; se ve
  entera al cambiar y a los 7 s se queda tenue.
- Capturas de referencia en `Docs/Estilo/hud/` (portada, marcador con la Lista, armas, mira, sello de
  «cumplido», aviso de la torre, final).
