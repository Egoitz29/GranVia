# Rendimiento en plena matanza: análisis, cambios y siguientes pasos

22 y 23 de diciembre de 2026. **Estado: fases 1, 2 y 3 aplicadas en el proyecto.** La 3, la del 23, es la que más da: cambia cómo está
montado el fotograma, no lo que se ve (apartado 5). Lo que vendría después está en el apartado 7.

Prueba: 20 s de minigun con balas malditas andando entre la multitud, con todas las mejoras, 50.000 personas y unos
1.700 muertos por partida. Editor a 1920×1080, Ryzen 9 5900XT y RTX 5080.

## 1. En corto

**La fase 4**, del 24 de diciembre y encima de la 3: en el juego compilado, de 179 a 205 FPS en calma y de 106 a 119 en la matanza, con
otra partida de prueba. Después, con los muñecos dibujados aparte, de 121 a 134 en la matanza. Está al final del apartado 5.

**La fase 3**, con la misma partida y alternando la versión de antes y la de ahora:

| | Antes | Ahora |
|---|---|---|
| Juego compilado, en calma | 8,0 ms (**125 FPS**) | 5,9 ms (**169 FPS**) |
| Juego compilado, matanza | 12,6 ms (**79 FPS**) | 8,9 ms (**112 FPS**) |
| Juego compilado, el 5 % de fotogramas peores de la matanza | 17,2 ms (58 FPS) | 12,6 ms (79 FPS) |
| Juego compilado, los 11 s de la Oleada negra | 10,0 ms (**100 FPS**) | 6,8 ms (**146 FPS**) |
| Editor, en calma | 13,0 ms (**77 FPS**) | 9,7 ms (**103 FPS**) |
| Editor, matanza | 19,4 ms (**51 FPS**) | 14,8 ms (**67 FPS**) |
| Editor, el 5 % de fotogramas peores de la matanza | 25,5 ms (39 FPS) | 20,5 ms (49 FPS) |

- Medido el 23 de diciembre en la escena `Laboratorio`, con el PC tranquilo y alternando las dos versiones: tres partidas compiladas y
  tres en el editor con cada una, y dos de la Oleada negra. Las compiladas son a 1280×1024, porque el monitor estaba apagado; limita
  la CPU, así que la resolución no cambia el resultado.
- En los otros mapas, en el editor, una partida corta con cada versión: Times Square pasa de 95 a 130 FPS en calma y de 55 a 75 en la
  matanza; Campos Elíseos, de 90 a 130 y de 52 a 76; `GranViaCrowd`, de 89 a 128 y de 52 a 72.
- **Se ve igual, comprobado píxel a píxel.** Con el tiempo parado y la misma gente en los mismos sitios, doce vistas de la calle, 30
  cameos y 30 acciones salen iguales con las dos versiones: de 1,3 millones de píxeles cambian entre 0 y 6, y en un solo tono de 255.
  Los brazos y las armas, también con el fondo desenfocado del árbol, son idénticos.
- Los muertos caen igual: con 586 muñecos en una matanza, la física recibe los huesos en el mismo sitio y con el mismo giro. Lo que cambia
  de una partida a otra es lo que ya iba al azar, como las gotas de sangre.
- De cerca se sigue muriendo siempre con muñeco: 0 muertes horneadas a menos de 45 m, mirado en cada fotograma.

**Las fases 1 y 2**, medidas el 22 en el editor. Aquel día el PC estaba más ocupado, así que no se comparan con la tabla de arriba:

| | Antes | Ahora |
|---|---|---|
| Media en la matanza | 34,8 ms (**29 FPS**) | 25,0 ms (**40 FPS**) |
| El 5 % de fotogramas peores | 54,1 ms (18 FPS) | 34,2 ms (29 FPS) |
| Fotogramas por debajo de 30 FPS | 43 % | 7 % |
| Guadaña búmeran en vuelo | 27,5 ms (**36 FPS**) | 16,2 ms (**62 FPS**) |
| En calma | 12,7 ms (79 FPS) | 11,8 ms (85 FPS) |

- Los números salen de alternar partidas con el código de antes y con el de ahora, en el mismo rato. Con el PC más libre los dos
  bajan unos 4 ms; la ganancia es la misma. En calma no hay diferencia que se pueda medir.
- Medido en la calle de la Gran Vía. En los otros mapas, una partida más corta de cada, sin andar y con el código de ahora: Times
  Square, 23,8 ms (42 FPS), y Campos Elíseos, 22,0 ms (45 FPS). Allí no hay medida de antes.
- **Limitaba la CPU, y dentro de ella el hilo principal.** En plena matanza la gráfica acababa en 2–7 ms y el hilo principal en
  32–56. En este PC, bajar sombras, antialiasing o resolución no da ni un FPS.
- El tirón no venía de una sola cosa: eran cinco o seis gastos que solo aparecen al matar en masa.
- **De esas dos, toda la ganancia está en la fase 1, que no cambia nada de lo que se ve.** La fase 2 no suma FPS que se puedan medir.
  Interesa por cómo se ve: los trozos ya no se congelan mientras ruedan.

## 2. Dónde se iba el tiempo

Milisegundos por fotograma del hilo principal. Con el Profiler puesto todo sale más lento que en la tabla de arriba, así que sirve
para comparar columnas entre sí. Las dos de matanza se grabaron seguidas; la de calma es de antes de los cambios.

| | En calma | Matanza, antes | Matanza, ahora |
|---|---|---|---|
| **Todo el hilo principal** | 12,1 | **39,4** | **24,6** |
| Muertos: cortar, activar y teñir muñecos | 1,0 | 8,6 | 4,0 |
| Física de los cuerpos | 0,1 | 8,1 | 3,8 |
| Render | 4,9 | 8,1 | 7,6 |
| Balas (`Arsenal.Update`) | 0,0 | 4,7 | 0,7 |
| Almas (`SoulCollectFx`) | 0,0 | 1,2 | 0,5 |
| Sangre (`BloodStains`) | 0,0 | 0,6 | 0,4 |
| Basura de memoria por fotograma | 173 KB | 774 KB | 75 KB |

Lo que queda está muy repartido. Lo más caro propio de la matanza son los choques entre cuerpos, 2,2 ms.

## 3. Fase 1, aplicada: no se nota nada

Mismo juego, misma imagen; solo cambia cómo se calcula. El ahorro de cada cambio se midió por separado con los prototipos.

| Cambio | Qué pasaba | Qué se hace ahora | Ahorro |
|---|---|---|---|
| **Búsquedas por bala** (`CrowdCommands`) | Cada bala maldita copiaba a las 50.000 personas solo para saber si había alguien dentro de la explosión. La minigun dispara 40 por segundo. | Se buscan con Burst entre todos los núcleos, sin copiar a nadie. También a quién atraviesa la bala. | 3,6 ms |
| **Cortes hechos al cargar** (`CrowdCutMesh`) | Unas 210 mallas de cuerpos cortados se calculaban en mitad de los disparos. | Las 871 posibles se hacen al cargar la partida (1,2 s). | 2,3 ms y muchos picos |
| **Buscar choques de otra forma** (`DynamicsManager`) | *Sweep and Prune* va en un solo hilo y el principal lo espera. | *Automatic Box Pruning* (un ajuste de `Physics`). | 0,8 ms |
| **Almas** (`SoulCollectFx`) | Cada alma buscaba su cuerpo entre 512 huecos en cada fotograma. | Un diccionario, y se mira cada tres fotogramas mientras espera oculta. | 0,6 ms |
| **Muñecos hechos al cargar** (`CrowdRagdollSystem`) | La reserva se llenaba hasta 224 y el resto se creaba en plena matanza. | Los 512 de siempre se crean al cargar (0,3 s). | 0,3–0,9 ms y picos |
| **Tinte** (`CrowdRagdoll`) | Se volvía a pedir y escribir el color de cada pieza en cada fotograma. | Se guarda lo ya pedido; a más de 10 m, un fotograma sí y otro no cuando caen muchos. | 0,5 ms |
| **Falsos «en el aire»** (`CrowdRagdoll`) | 12–18 cuerpos ya quietos seguían 12 s en la física: el rayo que busca el suelo salía de debajo de él. | El rayo sale de medio metro más arriba. | menos cuerpos activos |

La misma copia de 50.000 personas la hacían la guadaña búmeran **en cada fotograma de vuelo** y la guadaña, el cuchillo y la
motosierra en cada golpe. Ahora todas miran solo a los que tienen cerca. Con 2.000 preguntas al azar en plena partida, las búsquedas
de antes y las de ahora dieron siempre la misma respuesta:

| Una búsqueda | Antes | Ahora |
|---|---|---|
| A quién atraviesa una bala | 0,42 ms | 0,11 ms |
| Quién hay en la explosión, o uno al azar cerca | 2,3 ms | 0,13 ms |
| A quién alcanza un golpe | 2,7 ms | 0,35 ms |
| A quién corta el búmeran en un fotograma | 8,1 ms | 0,2 ms |

Lo que cuesta:

- **Carga: unos 2 s más** al empezar la partida (en el editor, de 6,4 a 8,6 s hasta el primer fotograma). Los cortes son 1,2 s, los
  muñecos 0,3 y recoger la basura que dejan, 0,4. Probé a prepararlo poco a poco en otro hilo mientras se juega, pero en una
  partida recoger esa basura paró el juego 0,2 s. Eso sí se nota.
- **Memoria: unos 420 MB** de mallas cortadas al empezar, y hasta unos 670 cuando ya se han visto todas. Antes iban 173 MB tras 20 s de
  minigun y crecían hacia ese mismo tope. Si es demasiado, se pueden hacer solo las más probables.
- **Manchas pequeñas.** Los trozos sueltan gotas por fotograma, no por segundo: con más FPS se borraban antes. Ahora se guardan
  16.384 en vez de 8.192, así que duran más que antes.

**Una fuga de memoria que ya existía, arreglada.** Las mallas cortadas no se borraban al parar Play: el editor se quedaba con las de
cada partida hasta cerrarlo. Tras muchas pruebas seguidas llegó a tener 23.000 (14 GB). Ahora se borran al acabar la partida.

## 4. Fase 2, aplicada: se nota un poco, y no da FPS

**Los trozos ya no ruedan calle abajo.** Una cabeza suelta es una bola, y un muslo o un brazo, un rodillo. En la cuesta de la
Gran Vía no se paraban: rodaban los 6 s de tope y se quedaban clavados de golpe. Ahora la pieza que ya va por el suelo se frena
(`CrowdRagdoll.BrakeOnGround`); lo que vuela o sigue de pie cae como siempre. Los cuerpos enteros casi quietos también se frenan,
pero solo cuando caen muchos a la vez.

| | Antes | Ahora |
|---|---|---|
| Trozos que se quedaban clavados a los 6 s: guadaña y motosierra | 72 de 82 y 80 de 92 | 0 de 88 |
| Lo mismo, reventados por balas malditas | 65 de 117 | 0 de 185 |
| Velocidad al pararse, cabezas y brazos sueltos | 2 m/s | 0 |
| Trozo que más lejos llega (de media), reventados | 12 m | 8 m |
| Tiempo en caer al suelo | 0,5 s | igual |

### La oleada de cuervos (23 de diciembre)

La Oleada negra al nivel 5 mata a unas 520 personas en 2 s. Dos partidas con cada versión, alternadas, en el editor:

| | Antes | Ahora |
|---|---|---|
| Los 11 s desde que se pulsa Q, de media | 23,0 ms (43 FPS) | 19,9 ms (50 FPS) |
| El 5 % de fotogramas peores | 43 ms (23 FPS) | 33 ms (30 FPS) |
| Fotogramas de más de 33 ms | 77 | 26 |
| Después, con los cuerpos en el suelo | 22,2 ms (45 FPS) | 18,0 ms (56 FPS) |

- Sus víctimas contaban como muertas de bala: muñeco a cualquier distancia. Ahora cuentan como las de una explosión
  (`KillWithImpact(massive: true)`): a más de 45 m, con muchos cayendo, usan la animación. De cerca, siempre muñeco.
- Con más de 80 cayendo, los que ya van por el suelo sueltan antes la física.
- Los colores de cada muñeco y la copia de la malla de los quietos también cambiaron aquí, pero desde el 24 de diciembre los muñecos se
  dibujan de otra manera (final del apartado 5).

## 5. Fase 3, aplicada el 23 de diciembre: cómo está montado

Los fallos eran de estructura: trabajo hecho en el sitio o en el orden equivocado. Nada de esto cambia cómo se juega ni
cómo se ve, salvo un arreglo: en el juego compilado, la mano desnuda ya mueve los dedos (apartado 6).

| Qué pasaba | Qué se hace ahora | Archivos |
|---|---|---|
| **El hilo principal esperaba a que 50.000 personas miraran a sus vecinas.** Es lo más caro de la multitud y se calculaba al empezar el fotograma, justo antes de necesitarlo. | Se calcula al acabar el fotograma anterior, mientras se dibuja. Depende solo de dónde está cada uno, que es lo mismo en los dos momentos. | `CrowdNeighborSystem` (nuevo), `CrowdLocomotionSystem` |
| **Se miraba a las 50.000 personas de una en una, por cada cámara y cada sombra.** *Entities Graphics* junta a la gente por su ropa y no por su sitio, así que ningún grupo queda fuera de la vista, y lo hacía en unas 14 etapas encadenadas. | La multitud se dibuja con un sistema propio, hecho para ella: una pasada prepara a todos y otra elige los que ve cada cámara. | `CrowdRenderer`, `CrowdFrustum`, `CrowdDrawCatalog` (nuevos), `CrowdDetailLevelSystem` |
| **Los brazos eran una segunda cámara.** Para saber qué ve otra cámara, Unity espera a que nadie esté dibujando a la multitud. | Se dibujan dentro de la cámara principal, en un paso más, y lo que ven se mira antes de empezar. | `ArmsPass` (nuevo), `DeathArmView` |
| **Una dependencia escondida:** quien contaba los vivos obligaba a esperar a que toda la multitud acabara de andar. | Consulta aparte para la población. | `AgentActionSystem` |
| **Los sistemas de *Entities Graphics* seguían trabajando sin nada que dibujar.** | No se crean. El paquete sigue instalado: con él, Unity mete en el juego compilado los shaders que hacen falta. | `CrowdWorldBootstrap` (nuevo) |
| **Por cada muerto se repasaba la física de toda la escena.** | Se le pasan solo los huesos de ese cuerpo. | `CrowdRagdoll` |
| Un `LateUpdate` por muñeco, unos 170 por fotograma. | Uno para todos. | `CrowdLoosePieces` (nuevo) |
| Cada explosión de bala maldita buscaba cuerpos aunque ya no cupiera ninguno, y las gotas de sangre probaban contra los muertos. | Ni se buscan. | `CrowdRagdollSystem`, `BloodStains` |

### Los cuerpos desmembrados ya no llenan la gráfica (23 de diciembre)

A Egoitz se le quedó la gráfica sin memoria con 38.000 muertos. Había dos causas. Una eran las mallas que el editor no borraba al parar
Play, arregladas en la fase 1 (apartado 3). La otra eran los cuerpos desmembrados: se quedan en el suelo toda la partida, y cada uno
guardaba una copia entera de su malla.

Ahora los que se han roto igual comparten la malla, y cada uno guarda solo en qué postura quedó: una matriz por hueso, unos 3 KB. Los
dibuja `CrowdCorpses` (nuevo), igual que `CrowdRenderer` dibuja la multitud, y el shader pone cada vértice en su sitio (`_CROWD_POSE`).

La misma partida automática de nueve minutos con el juego compilado, una vez con cada versión (unos 28.000 muertos y 5.400 desmembrados):

| | Antes | Ahora |
|---|---|---|
| Lo que sube la gráfica por cada desmembrado | 0,39 MB | 0,09 MB |
| Lo que sube la memoria del PC por cada desmembrado | 0,88 MB | 0,22 MB |
| Gráfica que ocupa el juego al acabar | 3,9 GB | 2,5 GB |
| Memoria del PC que reserva el juego al acabar | 9,3 GB | 5,9 GB |
| Mirando a una calle con 5.820 desmembrados, alternando las dos maneras | 12,4 ms (**80 FPS**) | 9,8 ms (**102 FPS**) |

- **Se ven igual.** Se guardaron 11.645 cadáveres de las dos maneras: el vértice que más se mueve queda a 0,06 mm de donde estaba, y no
  cambia ninguna pieza, material ni sombra. En las fotos cambian menos píxeles que al mover los cuerpos 0,03 mm.
- **Lo que sigue creciendo, más despacio:** cada combinación de cortes nueva que hace la guadaña es una malla más, que no se borra hasta
  acabar la partida (`CrowdCutMesh`). La mayor parte de los 0,09 MB de la tabla es eso; un cadáver solo ocupa 3 KB.
- **No guardar nunca una malla, un material o un objeto por cadáver.** En una partida larga hay más de diez mil.

### Fase 4: el trabajo repetido (24 de diciembre)

Se ve y se juega igual. Con el juego compilado, en este PC y con la partida exacta (`-fijo`): de 5,6 a 4,9 ms en calma (179 → 205 FPS) y de 9,4 a 8,4 en la matanza
(106 → 119). Lo de ahora es la media de seis partidas; lo de antes, una sola, jugada horas antes. Se midió sin el menú ni el marcador nuevos.

| Qué pasaba | Qué se hace ahora | Archivos |
|---|---|---|
| **A cada peatón se le recorría cinco veces por fotograma**, una por cada cosa que hace al andar. Las cuentas son cortas: casi todo el tiempo se iba en traer otra vez sus datos al núcleo de turno. | Una sola pasada, con los mismos pasos en el mismo orden. Los 50.000 peatones acaban idénticos, bit a bit, también tras una matanza. En calma ahorra entre 0,3 y 0,6 ms; en la matanza no se nota. | `WalkCrowdJob` (nuevo), que lanza `CrowdLocomotionSystem`; los sistemas de cada cosa solo preparan su paso |
| **Con 31 hilos la multitud va más lenta que con 15**: los datos van y vienen entre los dos grupos de núcleos, y al hilo principal le quitan sitio. | 15 hilos como mucho. En procesadores de 8 núcleos o menos no cambia nada. | `CrowdWorkers` (nuevo) |
| Para dibujar los brazos se preguntaba otra vez qué se ve. | Se aprovecha lo que ya ha mirado la cámara principal. Los brazos van en su capa, que el render normal se salta (`PC_Renderer`). | `ArmsPass`, `DeathArmView`, `WeaponView` |
| Cada fotograma se miraban los 512 muñecos, y se les volvía a mandar el color aunque no cambiara. | Solo se atiende a los que tienen algo que hacer. | `CrowdSlotSet` (nuevo), `CrowdRagdollSystem`, `CrowdRagdoll` |
| Las aves y las almas se movían una a una en el hilo principal. | Con Burst, todas de una vez. | `CityLife.Birds` (nuevo), `SoulCollectFx` |
| Cada gota de sangre buscaba el suelo con su propio rayo. | Los rayos van juntos y repartidos entre los núcleos. | `BloodStains` |
| Cada bala creaba sus consultas de la multitud, y la mano escondida se seguía animando. | Se guardan; y si no se ve, no se anima. | `CrowdCommands`, `DeathArmView` |

Por partes, en la matanza: todo menos la pasada única y el tope de hilos, de 9,4 a 8,8 ms; el tope de 15 hilos, otros 0,4 a 0,8. Imitando
un procesador flojo (4 núcleos y 8 hilos, con esta misma gráfica) van unos 147 FPS en calma y 102 en la matanza, con la pasada única o sin
ella.

### Los muñecos, con el dibujado propio (24 de diciembre)

Cada muñeco era un objeto de Unity con su malla animada, su sombrero y sus gafas. Al pararse se copiaba su malla, y para eso había que
esperar a la gráfica. Ahora los dibuja `CrowdDolls` (nuevo), como `CrowdRenderer` a la multitud: en cada fotograma se mandan juntas las
matrices de los huesos de los que se mueven, y los que ya están quietos no se vuelven a mandar.

| Juego compilado, `-fijo`, dos partidas de cada uno, alternadas | Antes | Ahora |
|---|---|---|
| Matanza | 8,2 ms (**121 FPS**) | 7,5 ms (**134 FPS**) |
| Calma | 4,7 ms | Igual: 4,4 en una y 5,3 en la otra, con el PC más ocupado |

- El `SkinnedMeshRenderer` del prefab sigue ahí, apagado: de él salen la malla, los huesos y el material, y con él se busca dónde entra
  el cuchillo.
- Un muñeco quieto se dibuja desde un sitio fijo de la memoria de la gráfica. Se copia ahí un paso de física después de pararse, cuando
  sus huesos ya no van interpolados.

### Los cuerpos que se quedaban flotando (24 de diciembre)

Con más de 512 muertos en el suelo, cada muerte nueva le quita el muñeco al quieto más lejano, y ese pasaba a la postura final de una de
las tres animaciones de muerte. Desde el 23 de diciembre esa postura se apoyaba en su punto más bajo, que es la cabeza: el tronco y las
piernas se quedaban entre 14 y 20 cm en el aire. Matando a muchos a la vez se veían decenas.

- **El que cede su muñeco se queda tal y como cayó**, en `CrowdCorpses`, igual que los desmembrados. Se guardan así 1.024
  (`MaxKeptWhole`), los más cercanos a la cámara, además de los 512 que aún tienen muñeco. Ocupan 3,3 MB en total.
- Pasado ese tope, el más lejano sí usa la postura de la animación, apoyada en el suelo de la propia animación.
- Cede antes uno que ya esté quieto y gris del todo, aunque no sea el más lejano: así no cambia nada a la vista.
- Una granada revienta también a los guardados.

### Los cadáveres reaccionan antes a las explosiones (24 de diciembre)

Había que dispararles un buen rato con balas malditas. Un cadáver no podía reventar hasta estar gris del todo, a los cinco segundos de
morir. Y las balas lo atravesaban, porque en el suelo no tiene colisionador: estallaban en el suelo de detrás, a veces ya sin alcance.

- **Cada explosión hace saltar en el sitio a todos los muertos de alrededor**, en el mismo fotograma. Es solo dibujo: `CrowdJolts` le
  dice al shader de la multitud dónde y cuándo ha sido, y él sube los vértices. A nadie se le despierta la física.
- **La bala maldita estalla en el cadáver al que da** (`CrowdRagdollSystem.PickBody`), y puede reventar desde segundo y medio después de
  morir.
- Los topes: dos por bala y doce por granada, como antes. Con las balas, ninguno si ya hay 16 cayendo; eran 24, y ahora se llega antes.

Diez balas a los cuerpos que hay a 12 m, a los tres segundos de morir: antes no reventaba ninguno; ahora, el primero con la primera bala.

No cuesta fotogramas. Juego compilado, alternando lo de antes y lo de ahora en la misma partida: en la matanza del apartado 10, con unos 90
cuerpos cayendo a la vez, de 6,92 a 6,80 ms y, en otra partida, de 6,63 a 6,52. Disparando a un montón de muertos, donde ahora revienta casi el
doble, de 5,19 a 5,11. El margen de error es de ±0,1 ms. Se midió con el tope de las balas en 24, que da más trabajo que 16.

### Los gráficos se pueden elegir (24 de diciembre)

Para equipos modestos: Esc → Ajustes → Gráficos. Una calidad de un toque (Completa, Media, Baja y Mínima) y nueve ajustes sueltos, cada
uno con lo que hace y a qué parte del PC alivia. «Completa» no toca nada del render.

- `GraphicsOptions` tiene la lista, los niveles, las combinaciones y cómo se aplican. Añadir un ajuste es añadir una entrada.
- `GraphicsLimits` es lo que recorta en la multitud, las farolas y el cielo: cada sistema lo lee cuando le toca.
- `GraphicsPanel` es la página. Se abre desde `SettingsPanel`.
- Ninguno cambia cómo se juega: la misma gente, los mismos muertos y la misma física.
- **Falta medirlos en un equipo flojo.** Los niveles y lo que dice que ayuda cada uno son estimados.

### La física de los muertos, repartida en cuatro fotogramas (24 de diciembre)

Con mil muertes casi a la vez, Unity calculaba la caída de todos en el mismo fotograma: unos 20 de los 25-31 ms de cada fotograma lento.
Ahora, con 150 o más cayendo, los que mueren a más de 7 m caen en la menos llena de cuatro escenas de física (la del juego y tres aparte,
con una copia de los choques de la ciudad), y cada una da su paso en un fotograma distinto (`CrowdPhysicsTurns`). Son los mismos pasos.
Con menos de 150 caen todos en la del juego, como antes.

- A velocidad real, con 1.120 muertes: de 33 a 19 fotogramas de más de 25 ms por matanza. El peor queda casi igual, 36 y 34,5 ms.
- **Un arma nueva busca cuerpos con `CrowdRagdollSystem.RaycastSolid`**, no con `Physics.Raycast`, que solo ve la escena del juego. Si no,
  en una matanza grande sus balas atraviesan a los que caen lejos.
- La ciudad se copia al empezar: un choque que deba sujetar a los muertos tiene que estar encendido antes de
  `CrowdRagdollSystem.Configure`.
- Si el jugador se acerca a uno que aún cae, su escena va un segundo a la vez que Unity para poder interpolarlo. Esos pasos se dan en
  `FixedUpdate`, porque `PhysicsScene.InterpolateBodies` cuenta desde la hora a la que se llamó a `Simulate`.
- Para medirlo, la hora se toma al final del fotograma. De `Update` a `Update` se mezclan los pasos de dos fotogramas.

## 6. El juego compilado, medido

Medido el 22 de diciembre, antes de la fase 3. Lo de ahora está en el apartado 1.

La partida del apartado 10 con el mismo código, en el editor y compilada con los dos motores que ofrece Unity: Mono, que es con el que
sale hoy, e IL2CPP, que traduce el C# a C++ antes de compilar.

| | Editor | Mono (el de hoy) | IL2CPP |
|---|---|---|---|
| Media en la matanza | 21,2 ms (**47 FPS**) | 14,6 ms (**69 FPS**) | 14,2 ms (**70 FPS**) |
| El 5 % de fotogramas peores | 28,1 ms (36 FPS) | 19,9 ms (50 FPS) | 19,3 ms (52 FPS) |
| Fotogramas por debajo de 30 FPS | 1 % | 0,1 % | 0 % |
| En calma | 10,9 ms (92 FPS) | 7,8 ms (129 FPS) | 7,7 ms (131 FPS) |
| Desde que se abre hasta que se ve la calle | | 10 s | 7 s |
| Memoria | | 1,8 GB | 1,7 GB |
| Tamaño para repartir | | 276 MB | 300 MB |
| Volver a compilar tras un cambio pequeño | | 76 s | 106 s |

- **El salto es compilar, no IL2CPP.** Entre los dos motores hay 1 o 2 FPS. Es señal de que casi todo el fotograma se va en código que
  ya era nativo: el motor de Unity, la física y Burst.
- Las tres columnas están medidas con el PC igual de libre: 4 partidas en el editor, 10 con Mono y 11 con IL2CPP, contando solo los
  tramos en que los demás programas apenas usaban el procesador. Por eso el editor sale aquí mejor que en el apartado 1. Cada núcleo que
  ocupan otros programas cuesta casi 1 ms por fotograma.
- Sigue limitando el hilo principal: unos 15 ms, frente a 2,6 de la gráfica.
- Times Square y Campos Elíseos, con IL2CPP y el PC ocupado: 65 y 67 FPS, una partida corta de cada.
- Revisado en la versión con IL2CPP: armas, árbol de mejoras, cortes, sangre, explosiones, y cargar y guardar la partida. Sale igual
  que en el editor, salvo lo de abajo.
- Todo es con la ciudad anterior a la que entró el 22 de diciembre por la tarde.

**Fallos que solo salen en el juego compilado**, con los dos motores. El primero está arreglado desde la fase 3; el segundo, solo en una copia.

| Qué pasa | Por qué | Arreglo |
|---|---|---|
| La mano desnuda mata, pero no mueve los dedos. Suelta un aviso en cada fotograma. | `SampleAnimation`, fuera del editor, solo mueve modelos que lleven un `Animator`. | Hecho: `DeathArmView` se lo pone a la mano. |
| Los hilos de las almas no se desvanecen al pasar pegados a la cámara. Apenas se nota. | El shader de sus partículas solo se pide por el nombre, y Unity no lo mete en el juego. | Un material en `Resources` que lo use. |

**Solo se puede jugar en la Gran Vía.** Times Square y Campos Elíseos van dentro del juego compilado, pero nada los abre.

## 7. Lo siguiente, por orden

La meta que ponía aquí de ejemplo, 60 FPS en la matanza, se cumple con holgura en el juego compilado, en este PC. Lo que queda es para
ganar margen, o para equipos más flojos.

1. **El fallo que queda del juego compilado**, el de los hilos de las almas (apartado 6). Es un material, pero cambia lo que se ve.

No queda un gasto grande. En la matanza, con el perfilador puesto y antes de dibujar aparte los muñecos, el hilo principal se repartía
entre dibujar (3,7 ms), los muñecos (1,8), la física (1,5) y los scripts (2).

### El marcador se guarda ya compuesto (24 de diciembre)

Casi todo lo que costaba la interfaz eran los textos: Unity compone cada uno cada vez que se pinta, y con la sombra y el halo son cinco
veces por fotograma. Ahora cada texto es una malla con sus cinco capas (`HudText`, nuevo) que solo se rehace cuando cambia. Las barras, los
marcos y la mira también se guardan (`TreeBatch` con `keep`): el cargador de la minigun son 300 rayas y a cada disparo cambia una.

Milisegundos por fotograma de todos los `OnGUI` en el hilo principal. Juego compilado a 1920×1080, en el PC de los otros apartados y en
`GranViaCrowd`, cambiando de una manera a otra cada 15 fotogramas dentro de la misma partida:

| | IMGUI | Textos en una textura | Ahora |
|---|---|---|---|
| En calma | 0,49 | 0,20 | 0,16 |
| Matanza con la minigun | 0,90 | 0,59 | 0,29 |

- La columna del medio es `HudTextCache`, la primera versión, del 23 de diciembre: guardaba el dibujo de los textos, pero no las formas.
- **Los FPS apenas lo notan**: el fotograma de la matanza dura unos 9,5 ms y entre dos partidas iguales hay más diferencia que lo que se
  ahorra.
- **Se ve igual en el juego compilado.** Con el tiempo parado, 15 momentos de la partida y la rueda de armas: 3 o 4 tonos de 255 como
  mucho, menos que entre dos fotos de la misma versión. El menú de pausa y los ajustes no se han comparado.
- **En el editor** Unity coloca las letras con otro generador, que redondea: el borde cambia un poco, sobre todo en los textos largos.
  Mirado en una página de prueba, no en una partida.
- Las letras son del mismo color en el editor y en el juego compilado.
- `HudText` no hace caso de `GUI.color` ni de los recortes de `GUI.BeginGroup`: hoy no los usa nadie que pinte con `HudPainter`. Si a un texto
  le falta alguna letra o lleva saltos de línea, lo pinta IMGUI como antes.
- Siguen con GL las formas del árbol de mejoras, y en IMGUI el panel del laboratorio.

### Abrir el árbol por primera vez (1 de enero de 2027)

La primera vez que se abría el árbol en cada partida el juego se paraba un momento, y otra vez al señalar la primera mejora. Ahora el árbol y
las fichas de todas las mejoras se pintan una vez al entrar en el mapa, con la pantalla de carga o la foto del menú delante y tan
transparentes que no se ven (`UpgradeTreeMenu.Rehearsal.cs`). Ese árbol se tira: el que se abre luego es otro, con su animación de siempre.

El fotograma que se atascaba y lo que tarda la carga, en el juego compilado a 1920×1080 y en Campos Elíseos:

| | Antes | Ahora |
|---|---|---|
| Abrir el árbol | 46-75 ms | 9-13 ms |
| Señalar la primera mejora | 71-126 ms | 9 ms |
| Las dos cosas en chino | 87 y 132 ms | 9 y menos de 7 ms |
| Las dos cosas en ruso | 178 y 31 ms | 10 y 7 ms |
| Entrar en el mapa, en español | 5,2 s | 5,5 s |
| Entrar en el mapa, en chino | 5,5 s | 6,1 s |

- El tiempo se iba en trazar cada letra la primera vez que sale, en traducir el código que aún no se había usado y en encender el desenfoque
  de la calle.
- **La flecha «→» de las fichas cuesta ella sola 45-60 ms.** Las letras del juego no la tienen y hay que buscarla entre las fuentes de Windows.
- A las fuentes del ruso, el chino, el japonés y el coreano hay que pedirles todas las letras de una vez (`Trace`, y `WriteAll` en
  `PrestigeBackstage`): añadirles una cuesta casi lo mismo que añadirles cien. En chino, ir ficha a ficha eran 1,1 s; así, 0,35.
- Las fichas del ensayo son las de verdad: al añadir una mejora o cambiar un texto no hay que tocar nada.
- No cubre cambiar de idioma con el mapa ya puesto: las letras nuevas se trazan al abrir el árbol, como antes.

## 8. Probado y descartado

- Echar a andar a la multitud al principio del fotograma, dejar que se acumulen 1 o 3 fotogramas en cola, o quitar los objetos del trazado
  de rayos: sin ganancia, y con 1 en cola va mucho peor.
- Juntar en una sola pasada el miedo y el recuento de vecinos (24 de diciembre): no compensa. Con el miedo apagado del todo, que ahorra más que
  juntarlos, se ganan 0,07 ms por fotograma en calma (de 261 a 266 FPS) y en la matanza nada que se pueda medir. Los dos se calculan mientras
  se dibuja y el hilo principal ya no los espera.
- Gráficos: MSAA, sombras y resolución no cambian los FPS en este PC. En uno con peor gráfica habría que volver a medir.
- Apagar la cámara aparte que pintaba los brazos: con el dibujado de antes, la matanza no iba más rápida sin ella. Con el de la fase 3
  sí, y por eso ya no existe (apartado 5).
- Rehacer en cada fotograma una sola malla con las formas del marcador, y los textos con un estilo común: ni 0,1 ms. Lo que sirve es
  guardarlos y rehacer solo lo que cambia (apartado 7).
- Quitar la pasada de *Layout* del marcador: sin diferencia.
- Sacar de la física los sombreros, las gafas y los huesos de los cuerpos ya quietos: sin diferencia clara.
- Separar los muñecos en jerarquías propias: sin diferencia.
- Pasar a IL2CPP para ganar FPS: da 1 o 2 (apartado 6). Se puede dejar para la versión final, que así carga 3 s antes.
- Soltar la copia que cada malla cortada guarda en la CPU: en el editor no baja la memoria. En una versión compilada, por mirar.
- Menos huesos con física en los cuerpos lejanos: descartado sin probarlo. Daría 1 FPS o menos, porque con la minigun casi todos caen
  a menos de 7 m. Los cuerpos quedarían tiesos, y los cortes por el codo y la rodilla necesitan esos huesos.
- Quitar cuerpos del suelo para ganar FPS: 13,5 ms (74 FPS) con 1.700 muertos, frente a 10,4 en calma, medido antes de que los
  desmembrados compartieran malla. Ahora cuestan menos (apartado 5).

## 9. Lo que no se toca

- De cerca se muere siempre con ragdoll. Comprobado con las dos fases aplicadas: 0 «horneados de cerca» en una partida de unos 1.500
  muertos, con minigun, guadaña, cuchillo, motosierra y granada. También 0 en Times Square y en Campos Elíseos.
- A los muertos no los empuja nada, salvo lo que ya hacen las granadas y las balas malditas. El salto con el que responden a una
  explosión es solo dibujo.
- La muerte se ve en el mismo fotograma que el golpe.

## 10. Cómo repetir la medida

La matanza es la media de tres partidas con cada versión, alternadas: entre dos iguales hay hasta 5 ms de diferencia, así que con una
sola no basta. El búmeran son tres vuelos de cada versión.

Guion para `DevCapture` (`Temp/GranViaCapture/request.txt`):

```
resolucion 1920 1080
all 5
wait 9
picos calma 2
arma 7 1
andar 21 2
barrer 21 40 4
wait 1
picos matanza 20
cuerpos
comomueren fin
```

En el juego compilado `DevCapture` no funciona. Para los apartados 5 y 6 se adaptó en una copia del proyecto: allí lee el guion de un
parámetro al arrancar.

Para comparar dos versiones peatón a peatón, las dos tienen que tener los mismos sistemas de ECS: cada sistema es una entidad, así que uno
nuevo corre el número de todos los peatones, y de ese número sale dónde nace cada uno.

Al tocar algo de los muertos hay que comprobar además que `comomueren`, sin `andar`, sigue dando 0 «horneados de cerca».
Andando da entre 8 y 49, antes y ahora: mide desde donde está el jugador al acabar, y para entonces ya ha avanzado 40 m.
