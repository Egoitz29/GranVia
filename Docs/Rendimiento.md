# Rendimiento en plena matanza: análisis, cambios y siguientes pasos

22 de diciembre de 2026. **Estado: fases 1 y 2 aplicadas en el proyecto, y el juego compilado, medido (apartado 5).** Lo que
vendría después está en el apartado 6.

Prueba: 20 s de minigun con balas malditas andando entre la multitud, con todas las mejoras, 50.000 personas y unos
1.700 muertos por partida. Editor a 1920×1080, Ryzen 9 5900XT y RTX 5080.

## 1. En corto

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
- **Toda la ganancia está en la fase 1, que no cambia nada de lo que se ve.** La fase 2 no suma FPS que se puedan medir. Interesa
  por cómo se ve: los trozos ya no se congelan mientras ruedan.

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

## 5. El juego compilado, medido

La partida del apartado 9 con el mismo código, en el editor y compilada con los dos motores que ofrece Unity: Mono, que es con el que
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

**Fallos que solo salen en el juego compilado**, con los dos motores. Arreglados y probados en una copia; en el proyecto, todavía no.

| Qué pasa | Por qué | Arreglo |
|---|---|---|
| La mano desnuda mata, pero no mueve los dedos. Suelta un aviso en cada fotograma. | `SampleAnimation`, fuera del editor, solo mueve modelos que lleven un `Animator`. | Ponérselo a la mano en `DeathArmView`. |
| Los hilos de las almas no se desvanecen al pasar pegados a la cámara. Apenas se nota. | El shader de sus partículas solo se pide por el nombre, y Unity no lo mete en el juego. | Un material en `Resources` que lo use. |

**Solo se puede jugar en la Gran Vía.** Times Square y Campos Elíseos van dentro del juego compilado, pero nada los abre.
`SampleScene` también va dentro y no se usa.

## 6. Lo siguiente, por orden

La meta que ponía aquí de ejemplo, 60 FPS en la matanza, ya se cumple de media en el juego compilado, en este PC. Lo que queda es para
ganar margen, o para equipos más flojos. Sin prototipo: el ahorro es una estimación hecha en el editor, y compilado puede ser menor.

1. **Arreglar los dos fallos del juego compilado.** Son siete líneas y un material.
2. **Marcador (IMGUI).** Son 1,4–2 ms en **todos** los fotogramas, también en calma. Podría ahorrarse alrededor de 1 ms siempre.
   Casi todo pasa por un solo archivo (`HudPainter`), así que no hay que rehacer los marcadores uno a uno.
3. **Tinte y almas sin coste por fotograma.** Que el shader calcule el color del muerto a partir de la hora en que cayó, y mover las
   almas con Burst. Hasta 1 ms en la matanza, sin que se note.

Lo más caro que queda es el dibujado: 7–8 ms en la matanza, frente a 4,9 en calma. Ahí no he encontrado nada fácil, así que si
tras estos pasos falta para la meta, el siguiente análisis va ahí.

Aparte quedan flecos de 0,1–0,2 ms cada uno: un solo gestor en vez de un `LateUpdate` por muñeco (unos 170 por fotograma), y que
los rayos que buscan suelo para la sangre se salten los cuerpos.

## 7. Probado y descartado

- Gráficos: MSAA, sombras y resolución no cambian los FPS en este PC. En uno con peor gráfica habría que volver a medir.
- Apagar la cámara aparte que pinta los brazos: en el perfil parecía costar 2 ms, pero sin ella la matanza no va más rápida.
- Quitar la pasada de *Layout* del marcador: sin diferencia.
- Sacar de la física los sombreros, las gafas y los huesos de los cuerpos ya quietos: sin diferencia clara.
- Separar los muñecos en jerarquías propias: sin diferencia.
- Pasar a IL2CPP para ganar FPS: da 1 o 2 (apartado 5). Se puede dejar para la versión final, que así carga 3 s antes.
- Soltar la copia que cada malla cortada guarda en la CPU: en el editor no baja la memoria. En una versión compilada, por mirar.
- Menos huesos con física en los cuerpos lejanos: descartado sin probarlo. Daría 1 FPS o menos, porque con la minigun casi todos caen
  a menos de 7 m. Los cuerpos quedarían tiesos, y los cortes por el codo y la rodilla necesitan esos huesos.
- Los cuerpos ya en el suelo cuestan poco: 13,5 ms (74 FPS) con 1.700 muertos, frente a 10,4 en calma.

## 8. Lo que no se toca

- De cerca se muere siempre con ragdoll. Comprobado con las dos fases aplicadas: 0 «horneados de cerca» en una partida de unos 1.500
  muertos, con minigun, guadaña, cuchillo, motosierra y granada. También 0 en Times Square y en Campos Elíseos.
- A los muertos no los empuja nada, salvo lo que ya hacen las granadas y las balas malditas.
- La muerte se ve en el mismo fotograma que el golpe.

## 9. Cómo repetir la medida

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

En el juego compilado `DevCapture` no funciona. Para el apartado 5 se adaptó en una copia del proyecto: allí lee el guion de un
parámetro al arrancar.

Al tocar algo de los muertos hay que comprobar además que `comomueren`, sin `andar`, sigue dando 0 «horneados de cerca».
Andando da entre 8 y 49, antes y ahora: mide desde donde está el jugador al acabar, y para entonces ya ha avanzado 40 m.
