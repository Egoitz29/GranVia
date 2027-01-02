# Armas de prestigio: una habilidad rota para el arma que elijas

30 de diciembre de 2026. **Las ocho habilidades ya se pueden probar en el Laboratorio.** **En la partida hay una por arma**,
las ocho elegidas: se compra una en el menú de prestigio al pasarse un mapa. Sustituyen a las tres habilidades de
[HabilidadesDePrestigio.md](HabilidadesDePrestigio.md), que quedan descartadas.

## Cómo probarlas

1. Abre la escena `Assets/_Project/Scenes/Laboratorio.unity` y dale a Play.
2. **F2** pasa a la siguiente habilidad y te pone su arma en la mano. **F3** cambia entre las de la misma arma.
3. **F1** abre el panel. Arriba están las ocho, los números de cada una para cambiarlos en marcha y el árbol a cero o lleno.
   «Empezar como en París» lo deja como sería de verdad: árbol a cero, sin almas y con las balas justas.
4. Arriba a la derecha salen los muertos, los muertos por minuto y cómo va la habilidad.

| Arma | Cómo se usa |
|---|---|
| Cuchillo (La visita) | Clic mantenido |
| Cuchillo (Siete sombras) | Cada puñalada las lanza; vuelven solas |
| Cuchillo (El mismo patrón) | Clic: elegir bien a quién se apuñala |
| Pistola | Mantener Q (B en el mando), pasar la mira por la gente y soltar |
| Metralleta | Disparar: otra metralleta cada 25 muertos, hasta seis |
| Motosierra (Sin frenos) | Clic mantenido y girar con la mirada; soltar lanzado para derrapar |
| Motosierra (Abrir en canal) | Mantener el clic y soltar |
| Motosierra (De tal palo) | Cortar a alguien que tenga gente detrás |
| Guadaña | Clic: cada tajo lanza una onda |
| Lanzagranadas (La séptima trompeta) | Disparar: cada granada es un pequeño agujero negro |
| Lanzagranadas (Traca) | Disparar a lo largo de la calle |
| Lanzagranadas (Tú la llevas) | Darle a alguien que esté entre la gente |
| Báculo (Los que vuelven) | Lanzar el rayo: se levantan en violeta |
| Báculo (Tierra, trágame) | Apuntar a un grupo y clic |
| Báculo (Mover los hilos) | Mantener el clic sobre un grupo, mover la mirada y soltar |
| Minigun (Amén) | Clic mantenido: láser desde el primer momento |
| Minigun (El rosario) | Mantener el clic y soltar |
| Minigun (Santos de plomo) | Disparar a un grupo |

Muertos por minuto que dio una prueba automática corta, de 10 a 45 segundos, con el arma recién comprada y sin más mejoras.
Orientan, no son el equilibrio final:

| Arma | Sin habilidad | Con habilidad |
|---|---|---|
| Cuchillo | 72 | 491 |
| Pistola | 105 | 30 muertos por Sentencia |
| Metralleta | 196 | 497 |
| Motosierra | 162 | 2.127 |
| Guadaña (antes de la onda; sin volver a medir) | 334 | 1.550 |
| Lanzagranadas | 1.455 | 1.965 |
| Báculo | 558 | 1.787 |
| Minigun | 930 | 3.722 (láser, 31 dic, 10 segundos barriendo; con el rayo de antes, 1.478) |

Con el árbol lleno, la metralleta llegó a 5.549 y la guadaña a 2.643: habrá que bajarlas.

El código está en `Assets/_Project/Scripts/Gameplay/Prestige/`.

## Varias por arma, para elegir

Vamos arma por arma: se mejora la que había y se inventa otra distinta, solo en el Laboratorio. Luego se elige con cuál quedarse.

| Arma | Primera | Segunda | Tercera | Estado |
|---|---|---|---|---|
| Cuchillo | La visita: saltas de uno a otro | **Siete sombras**: abanico que va y vuelve | El mismo patrón: caen los que visten igual | Elegida: Siete sombras |
| Pistola | Sentencia: paras, marcas y una bala los recorre | Alma en pena: una bala que llevas con la mirada y estalla | Chaparrón: donde disparas, llueve plomo | Para probar |
| Metralleta | El coro: otras metralletas disparan contigo | De boca en boca: cada bala salta de uno a otro | Reguero de pólvora: barres, sueltas y explota | Para probar |
| Motosierra | Sin frenos: la sierra tira de ti | Abrir en canal: una sierra enorme parte la calle | **De tal palo**: los cortados sueltan astillas que matan | Elegida: De tal palo |
| Lanzagranadas | La séptima trompeta: un agujero negro se traga a la gente | Traca: la granada va a botes y explota en cada uno | Tú la llevas: se pasan una bomba y explotan todos | Para probar |
| Báculo | Los que vuelven: los muertos se levantan y matan por ti | Tierra, trágame: un pozo con manos se lleva a la gente | Mover los hilos: cuelgas a un grupo y lo usas de maza | Para probar |
| Minigun | **Amén**: un láser recto que atraviesa a todos | El rosario: los casquillos giran a tu alrededor y salen a por la gente | Santos de plomo: estatuas que caen como un dominó | Elegida: Amén |
| Guadaña | **Luna llena**: cada tajo lanza una onda | | | Elegida: Luna llena |

Prueba automática de 12 segundos, muertos por minuto (cambia bastante de una pasada a otra):

| Cuchillo | Recién comprado | Árbol lleno |
|---|---|---|
| La visita | 1.416 | 2.888 |
| Siete puñales (antes de ser sombras; sin volver a medir) | 1.348 | 2.484 |
| El mismo patrón | 827 | 1.982 |

**La visita, lo que cambia:** un puñal de tinta marca a quién irás, cada diez visitas das un tajo en redondo, la cadena aguanta 1,2 segundos sin
nadie cerca y, ya lanzado, vas casi sin parones.

**Siete sombras** (antes Siete puñales): de cada puñalada salen siete cuchillos de sombra, de dentro del que llevas en la mano, medio transparentes y
morados como las metralletas del coro (`WeaponGhost.shader`). Se abren en flor, no en fila: a los lados, por arriba y por abajo; los que van por alto
vuelven por bajo. Llegan a 14 m y se vuelven a meter dentro del cuchillo. Cada uno mata a dos a la ida y a dos a la vuelta. Son siempre los mismos
siete: el viaje dura lo que el cuchillo en poder dar otra puñalada (0,36 s sin mejoras), así que no se acumulan. Filo rápido los acelera y Brazo largo
los lleva más lejos. Suena un solo soplo por lanzamiento. El de la mano lleva un aura de humo de tinta y chispazos de estática (`KnifeAura.cs`), que se aviva
al salir y al entrar.

**El mismo patrón** («cortados por el mismo patrón»): al apuñalar a uno caen hasta 20 de alrededor (25 m) con la misma prenda, cosidos por
tres agujas de hueso con hilo de humo. Un puñal marca al que se apuñalaría y las puntadas violetas, a los que caerían con él. Hay 14 prendas.

### Pistola

| Pistola, prueba automática | Recién comprado | Árbol lleno |
|---|---|---|
| Alma en pena (12 segundos, por minuto) | 819 | 1.802 |
| Chaparrón (12 segundos, por minuto) | 840 | 3.226 |
| Sentencia (los que caen con una sola, con las 30 marcas) | 64 | Sin medir desde el último cambio |

**Sentencia:** solo se marca a quien se ve, así que hay que barrer con la mira. La calle pierde color, cada marcado lleva un aro de tinta y un hilo
los une. Al soltar sale **una sola bala**, hacia el último marcado (el que tienes delante), y recorre el hilo hasta el primero. Antes salía un disparo
de la pistola para cada uno, también para los que habían quedado detrás, y quedaba raro. Con las 30 marcas, al final explota (4,5 m). Los que caen con
ella no la recargan.

**Alma en pena:** el clic dispara una sola bala que, sin soltar, va de uno a otro por donde miras. Dura 3 segundos y los muertos ya no la alargan:
alrededor de la mira hay una cuenta atrás, naranja en el último segundo. Al soltar o al acabarse sube por encima de la gente, se hincha y explota
(4,5 m). Con Bala perdida mata más deprisa.

**Chaparrón:** donde pega la bala se abre una nube de tinta que llueve plomo 3 segundos (3,2 m de radio, unos 9 muertos por segundo). Otro tiro debajo
la renueva y la agranda, y puede haber 3 a la vez. Con Bala perdida mata más deprisa y con Plomo maldito algunas gotas estallan. Con el árbol lleno
es, con diferencia, la que más mata de la pistola: si se elige, habrá que ajustarla.

### Metralleta

En esta tabla y las siguientes, las filas de El coro, La séptima trompeta, Los que vuelven y Amén se midieron con otra versión de esas
habilidades, que no es la del juego: hay que repetirlas.

| Metralleta, prueba automática (muertos por minuto) | Recién comprado | Árbol lleno |
|---|---|---|
| Sin habilidad | 338 | 2.955 |
| El coro (30 segundos, contando lo que tarda en juntarse) | 1.091 | 5.198 |
| De boca en boca (12 segundos) | 1.019 | 4.368 |
| Reguero de pólvora (12 segundos) | 800 | 3.469 |

**De boca en boca:** la bala que da a uno salta al de al lado, hasta a 5 m. Empieza con un salto por bala y gana otro por cada segundo de ráfaga, hasta
4; al soltar o recargar vuelve a uno. Bala perdida suma saltos y, con Plomo maldito, el último estalla.

**Reguero de pólvora:** cada 5 balas dejan una carga en el suelo, unidas por una raya. Al soltar, al acabar el cargador o al llegar a 10 cargas prende
por la punta más cercana y explota una detrás de otra (2,8 m cada una). Con el árbol lleno es la que menos añade: si se elige, habrá que subirla.

### Motosierra

| Motosierra, prueba automática de 12 segundos (muertos por minuto) | Recién comprado | Árbol lleno |
|---|---|---|
| Sin habilidad | 203 | 1.518 |
| Sin frenos (cambia mucho según con qué se choque) | 1.143 | 3.026 - 4.524 |
| Abrir en canal | 972 | 2.934 |
| De tal palo (dos pasadas) | 1.026 - 1.331 | 1.956 - 2.217 |

**Sin frenos, lo que cambia:** al ir lanzado se abre el plano y pasan ráfagas de humo rozando. Al soltar el clic a buena velocidad, o al darse contra
una pared, derrapas: un tajo en redondo de hasta 5 m.

**Abrir en canal:** el clic mantenido carga durante un segundo y una raya en el suelo dice por dónde irá. Al soltar, o sola al llegar al tope, sale del
suelo una sierra de dos discos que corre 26 m en línea recta y parte por la mitad a todos los de una franja de 2,4 m. Un clic corto da una grieta
corta. Las paredes la paran. Mientras parta a alguien, la motosierra no se calienta. Brazo largo la alarga y la ensancha.

**De tal palo** («de tal palo, tal astilla»): a cada cortado le saltan 5 astillas de hueso hacia delante (9 m). Cada una mata a uno, y a ese le saltan
otras 3, hasta tres pasos. Puede haber 70 en el aire. Conviene cortar por el borde de un grupo, con la gente detrás.

### Lanzagranadas

| Lanzagranadas, prueba automática de 12 segundos, dos pasadas (muertos por minuto) | Recién comprado | Árbol lleno |
|---|---|---|
| Sin habilidad | 1.410 - 1.448 | 3.524 - 3.755 |
| La séptima trompeta | 2.835 - 2.970 | 4.392 - 4.631 |
| Traca | 3.872 - 3.893 | 6.105 - 6.373 |
| Tú la llevas | 2.804 - 3.206 | 4.466 - 5.345 |

**Traca:** la granada bota seis veces calle adelante (5,5 m por bote), por encima de las cabezas, y explota en cada uno. El último es el doble de
gordo. En las paredes rebota.

**Tú la llevas:** al que le das se le pone una bomba encima y la va pasando al de al lado, hasta ocho. A los 2,2 segundos explotan uno tras otro. Con
el árbol lleno es la que más pesa: en una de las dos pasadas se quedó en unos 32 fotogramas por segundo durante seis segundos.

**Ojo con las tablas de arriba:** el reloj de la prueba empezaba al elegir la habilidad y no al atacar, unos 2,5 segundos antes. En la del
lanzagranadas, las tres habilidades matan en realidad cerca de un 20 % más de lo que pone, y «Sin habilidad» está bien. En las de las otras armas
puede pasar lo mismo. Está arreglado desde el báculo; las anteriores no se han repetido.

### Báculo

| Báculo, prueba automática de 12 segundos, dos pasadas (muertos por minuto) | Recién comprado | Árbol lleno |
|---|---|---|
| Sin habilidad | 669 - 670 | 4.529 - 4.789 |
| Los que vuelven | 1.862 - 1.873 | 5.371 - 5.627 |
| Tierra, trágame | 2.295 - 2.430 | 4.937 - 5.119 |
| Mover los hilos | 1.475 - 1.494 | 4.314 - 4.598 |

Con el árbol lleno las tres se notan poco en muertos, porque el báculo solo ya mata muchísimo. Mover los hilos se queda igual o algo por debajo.

**Tierra, trágame:** donde apuntas se abre un pozo de tinta de 4,2 m durante 2,4 segundos. Atrae a los de alrededor, y salen manos de hueso que los
agarran por la cabeza y se los llevan. Al cerrarse sale una mano enorme y se lleva hasta 25 más. No deja cuerpos. Hay dos pozos a la vez, y nunca se
abre a menos de 7 m de ti. Con Magia ampliada son más pozos, más grandes, y se llevan a más. Es la que menos pesa de las tres.

**Mover los hilos:** el clic cuelga a 7 de hilos de tinta. Mientras lo mantienes (3,5 segundos como mucho) dan vueltas donde miras y matan a los que
tocan; al soltar salen lanzados y revientan. Con Magia ampliada cuelgan más y sueltan el rayo encadenado desde donde están. La prueba automática no
mueve la mirada como una persona, así que a mano debería matar más.

### Minigun

| Minigun, prueba automática de 20 segundos, dos pasadas (muertos por minuto) | Recién comprada | Árbol lleno |
|---|---|---|
| Sin habilidad | 1.114 - 1.169 | 4.003 - 4.016 |
| Amén | 1.480 - 1.659 | 2.931 - 2.976 |
| El rosario | 1.723 - 1.750 | 4.481 - 4.672 |
| Santos de plomo | 1.746 - 1.808 | 4.526 - 4.610 |

**El rosario:** cada 3 balas, un casquillo se queda girando a tu alrededor, hasta 50, y golpea a quien se arrima. Al soltar salen todos y cada uno
mata a dos; uno de cada diez es gordo y mata a cuatro.

**Santos de plomo:** cada 3 balas, el que la recibe se vuelve estatua, con su aureola, y se cae hacia atrás. Tira a otros dos, que también se vuelven
estatuas, hasta tres pasos. En el suelo se rompen.

## Cómo se ven: el modelo con prestigio

Con la habilidad puesta, su arma se transforma: el acero se oscurece y de él salen hueso, latón y luces moradas. Al quitarla, vuelve a ser la normal.

Las reglas de estos adornos, desde el 1 de enero de 2027:

- Una figura principal por arma, hundida en su acero o sostenida por él.
- Nada cuelga. El latón solo remata los bordes.
- Lo demás va a ras, encajado en la chapa con un borde oscuro.
- Un marco va recto y centrado en su chapa, sin pisar tornillos ni filetes.
- Lo que sobresale queda fuera del paso de las manos. Al sacar y al recargar, como mucho un roce de un instante.

| Arma | Lo que lleva | Lo que se mueve |
|---|---|---|
| Cuchillo | Guarda de acero con un ojo y dos garras, seis dagas de sombra en el lomo, filo y grietas morados, y una calavera con cuernos y cresta encajada en el pomo | Las dagas salen con la puñalada y vuelven a brotar una tras otra |
| Pistola | Una gárgola que muerde el cañón y se funde con la corredera, con alas de bisagra y una cola que corre medio hundida por el costado y acaba en punta de flecha; la recámara encendida, las estrías como lluvia y un ojo en la tapa de atrás | Aletea con cada disparo, pliega las alas al recargar y el ojo mira a los lados |
| Metralleta | Tres capillas de acero en el raíl, con una calavera que canta en cada una; una galería de ventanas en el cajón, tubos de órgano junto al cañón y un pentagrama en la culata | Canta una con cada bala, por turnos |
| Motosierra | Una calavera de toro en el marco del parabrisas, seis escapes con fuego, velocímetro, dos bombonas, llamas pintadas, colmillos y dientes de sombra en la cadena | La aguja, las luces y las llamas siguen al motor. El toro tiembla |
| Guadaña | Filo morado, vértebras y costillas sobre un surco encendido, la luna embutida en la hoja, otra hoja por detrás y las fases de la luna en un raíl del mango | El filo se enciende con el tajo |
| Lanzagranadas | Una calavera con capucha de acero y alas de chapa; su aliento corre por un surco hasta tres pistones y una campana. En el costado, un ojo de buey con un agujero negro: la bola y su anillo salen hacia fuera. Un portal detrás | Se hunden los pistones, aletea la calavera y se enciende un sello por granada, hasta siete. El agujero negro gira y se cierra al recargar |
| Báculo | Corona de acero clavada en la calavera, ojos en llamas, garra de cuatro dedos que sale de casquillos de acero, cuello anillado y cinco ánimas | Las ánimas dan vueltas al cristal, más deprisa con el rayo. Al sacarlo nacen cuando la mano lo enciende |
| Minigun | Tambor de acero con ventanas encendidas, un costillar que abraza los cañones, dos aureolas en sus surcos, vidrieras a ras, un cristal sujeto por tres garras y, en la caja, una ojiva de luz que sostienen cuatro dedos de hueso | Las aureolas giran con los cañones, una al revés que la otra. Las cinco luces del alimentador y las cinco de la caja se apagan según se gasta |

Las piezas las hace `Tools/Blender/create_arsenal_prestigio.py` (`<Arma>Prestige.fbx`) y las cuelga y mueve `PrestigeDress.cs`. Los modelos básicos no se tocan.

## El menú: el dial

Desde el 1 de enero de 2027. La calavera en el centro y las ocho armas alrededor, con las mismas piezas, estados y colores que el árbol de mejoras: no
lleva nada que no esté ya en el juego. Hubo una versión en 3D con engranajes y vidrieras, y se quitó por recargada.

- **Abrirlo** desde el árbol: es la misma calavera, que se queda mientras las mejoras se van y salen las armas.
- **Señalar** un arma: una manecilla de hueso gira hasta ella, la calavera la mira y debajo sale su nombre y el de su habilidad.
- **Elegirla**: su ficha vuela y crece hasta ser una página de pergamino. El icono se funde en el arma de siempre, la tinta le trepa, le brotan debajo
  las piezas de prestigio, se inunda la página y un tajo de guadaña la limpia: el arma ya está cambiada. Son los modelos del juego y la pincelada de la
  onda de la guadaña. Dura cuatro segundos, y tres si ya se ha visto. Un clic en el arma la acaba de golpe o la repite; arrastrando se gira.
- **Comprarla**: la ficha vuela de la esquina a la página y se queda estampada como un sello.
- Las que aún no se pueden comprar llevan candado, pero también se las puede ver evolucionar.
- Con teclado: flechas, Intro y Esc. Con mando: palanca izquierda o cruceta, A y B; la palanca derecha gira el arma.

Cómo está hecho, todo en `Scripts/Gameplay/Prestige/`:

| Archivo | Qué hace |
|---|---|
| `PrestigeMenu.cs` | Las reglas, los textos y la entrada |
| `PrestigeDialView.cs` | El dial, con `HudPainter` |
| `PrestigeEvolution.cs` | La página, la evolución del arma y sus tiempos |
| `PrestigeStage.cs` y `Resources/Prestige/PrestigeStage.shader` | Pintan el arma, el pergamino, la tinta y el tajo, sin ninguna cámara |
| `PrestigeModel.cs` | Saca las piezas de un FBX |
| `PrestigeBackstage.cs` y `PrestigeStage.Rehearsal.cs` | Lo preparan para que al abrirlo no haya tirón: un poco al cargar el mapa y el resto mientras se mira el árbol o el resumen final |
| `Upgrades/Tree/TreeAudio.Prestige.cs` | Los sonidos |

- Si cambia mucho la forma de un arma o su icono, hay que retocar `Stances`, en `PrestigeEvolution.cs`: su postura y la de su icono.
- En las capturas: `menu dial ARMA` señala, `menu prestigio ARMA` elige y `menu comprar` compra.

## Cómo está en la partida

- Ya se pueden comprar: Siete sombras (cuchillo), Chaparrón (pistola), El coro (metralleta), De tal palo (motosierra), Luna llena (guadaña), La séptima trompeta (lanzagranadas), Los que vuelven (báculo) y Amén (minigun). Ya no queda ninguna «Por llegar».
- Las habilidades no salen en el árbol. Se compran en el menú de prestigio (`PrestigeMenu.cs`), que es la segunda pestaña del menú del árbol (P o clic; con mando, LB o RB).
- Al pasarse un mapa, «Siguiente mapa» lo abre solo. Pasarse un mapa da una ficha, que se gasta ahí en una habilidad para el siguiente, o se sigue sin comprar.
- La pestaña está desde el principio de la partida (en la demo y el laboratorio, no). Sin haberse pasado el mapa anterior ni el actual se puede mirar todo, pero hay 0 fichas y no se compra. Quien no compró al final puede hacerlo en el mapa nuevo.
- Una por mapa y solo para ese mapa. Cada habilidad cuesta una ficha, no almas (el precio de su mejora en el catálogo no se usa). Se notan en cuanto se tiene el arma.
- La ficha no se guarda aparte: está mientras no se haya comprado la habilidad de ese mapa, así que no se acumulan.
- Se guarda con la partida: la de cada mapa en la suya, y la comprada al final, en la del mapa acabado, de donde la toma el siguiente. Si se vuelve
  a empezar un mapa, se conserva la que se trajo del anterior y se pierde la comprada en él.
- Para abrir otra arma (y quitarle el candado en el dial): añadirla a `Prestige.Offered`, darle su valor en `Prestige.StatOf` y `Prestige.OfStat`, y poner su ficha (nombre, texto y precio)
  en `UpgradeCatalog`.
- Lo de abajo es la propuesta original; donde diga otra cosa, manda esto.

## Cómo funciona

1. Acabas Gran Vía. Salen las estadísticas y el botón de avanzar al siguiente mapa.
2. Al avanzar salen las ocho armas del árbol. Cada una enseña su habilidad rota, con una explicación corta.
3. Eliges **una**. El árbol empieza a cero, y esa habilidad aparece en él detrás de su arma.
4. Compras el arma como siempre. Después puedes comprar la habilidad, que también cuesta almas y tiene un solo nivel.

Las otras siete armas siguen igual que en Gran Vía.

## Las ocho habilidades

Los números son para empezar a probar.

| Arma | Habilidad | Qué hace |
|---|---|---|
| Cuchillo | **La visita** | Cada puñalada te lleva de golpe hasta la siguiente persona |
| Pistola | **Sentencia** | Paras el tiempo, marcas a 30 con la mirada y caen todos a la vez |
| Metralleta | **El coro** | Otras metralletas flotan a tu alrededor y disparan contigo |
| Motosierra | **Sin frenos** | La sierra tira de ti como una moto y corta todo lo que pillas |
| Guadaña | **Luna llena** | Cada tajo lanza una onda morada que recorre la calle y corta a quien pilla |
| Lanzagranadas | **La séptima trompeta** | Cada granada junta a la gente en un pequeño agujero negro y revienta |
| Báculo | **Los que vuelven** | Los que matas se levantan y matan por ti |
| Minigun | **Amén** | En vez de balas, un láser que cruza la calle entera justo por donde apuntas y corta a la gente por donde le da |

### Cuchillo: La visita
> «Llama a una puerta. Y a la siguiente. Y a la siguiente.»

- **Qué hace.** Con el clic pulsado, cada puñalada te lleva a la persona más cercana a donde miras, hasta 12 m. Cortas también a los que cruzas. Cada salto seguido es más rápido: de 4 a 10 por segundo.
- **Cómo se juega.** Con la mirada eliges por dónde va la cadena. Si no queda nadie cerca, se corta y vuelve a empezar despacio.
- **Con el árbol.** Brazo largo alarga el salto y Filo rápido lo acelera.
- **Riesgo.** Puede marear. La cámara no giraría sola: solo se desliza. Ojo: Mikel quitó hace poco que el cuchillo se lanzara hacia la víctima, así que hay que hablarlo con él.

### Pistola: Sentencia
> «Los nombres ya estaban escritos.»

- **Qué hace.** Mantienes Q y la calle se congela 4 segundos. A quien pasas la mira por encima le sale una marca, hasta 30. Sueltas y caen todos en un segundo, un disparo detrás de otro.
- **Cómo se juega.** Buscas el sitio desde donde ves a más gente. Se recarga matando a 15 con la pistola.
- **Con el árbol.** Con Bala perdida cada disparo se lleva a los de detrás, y con Plomo maldito cada uno explota.
- **Riesgo.** Treinta explosiones en un segundo. Hay que repartirlas entre fotogramas.

### Metralleta: El coro
> «Empieza una voz. Luego cantan todas.»

- **Qué hace.** Cada 25 muertos aparece otra metralleta flotando a tu alrededor, hasta 6. No las empuña nadie: son armas de sombra, medio transparentes y envueltas en humo de tinta. Disparan cuando tú disparas, a tu misma cadencia, y hacia donde miras: no apuntan solas y se abren más que la tuya.
- **Cómo se juega.** Quieres mantener el coro entero: si pasas 10 segundos sin matar, se apaga una.
- **Con el árbol.** Todas aprovechan Bala perdida y Plomo maldito.
- **Sonido.** Las del coro no suenan cada una por su lado: con cada disparo tuyo suena debajo un solo golpe, grave y ancho, más fuerte cuantas más haya (`Tools/Sonido/coro.js`).
- **Riesgo.** Siete armas disparando a la vez, en rendimiento. Las que flotan irían detrás y arriba, para no tapar.

### Motosierra: Sin frenos
> Descartada el 1 de enero de 2027: la de la partida es De tal palo. Esta sigue solo en el laboratorio.

> «El enterrador llega tarde. Hoy no.»

- **Qué hace.** Mantienes el clic y la sierra tira de ti al triple de velocidad, cortando a todo el que tienes delante. Cada muerto la acelera un poco más. Mientras mate, no se calienta.
- **Cómo se juega.** Como una moto: giras con la mirada, buscas filas de gente y evitas las paredes, que te frenan en seco.
- **Con el árbol.** Brazo largo ensancha el corte y Zancada sube la velocidad.
- **Riesgo.** Engancharse con bancos y farolas. Tendría que resbalar por ellos y no pararse.

### Guadaña: Luna llena
- **Qué hace.** Cada tajo normal suelta una media luna morada hacia donde apunta la mira, también arriba o abajo. Recorre 45 m y corta a todos los que pilla, por la altura a la que les pasa; si va por encima de sus cabezas, se libran. La pinta la hoja al pasar, en su mismo plano y con su misma diagonal (sale de `ScytheMotion`: si cambia el tajo, cambia la onda). Se despega despacio, coge velocidad y se abre poco a poco: de 2 m a 7 m de ancho a los 24 m. Desde ahí mengua y se deshace. Nace con la diagonal del tajo y se pone horizontal en 0,35 s, sin brusquedad (`LevelTime`). La paran la fachada y el suelo, y ahí se deshace (`MoonWave.cs` y `MoonWave.shader`). La hoja ya no crece.
- **Cómo se juega.** Miras a lo largo de la calle, donde haya más gente en fila, y siegas.
- **Con el árbol.** El radio de la guadaña y Brazo largo la ensanchan, y con menos recarga salen más seguidas. La Guadaña errante (Q) no lanza onda.
- **Riesgo.** Mata muchísimo y deja muchos cuerpos: corta a 12 por fotograma como mucho cada onda. Falta medirla.

### Lanzagranadas: La séptima trompeta
> «Las otras seis eran para avisar.»

- **Qué hace.** Cada granada abre un pequeño agujero negro que sube a 2,6 m y dura 3,6 segundos. En el primer tercio va atrapando, de dentro afuera, a la gente que alcanzarían dos granadas (5,7 m sin mejoras): se quedan como ragdoll sin peso, aún vivos (con sus ojos de siempre, no en cruz), y le dan vueltas ondulando, cada vez más cerca (`CrowdRagdollSystem.Holes.cs`). Al reventar mueren (ahí cuentan y sueltan el alma) y salen despedidos, sobre todo hacia arriba, y descuartizados, como los que una granada normal pilla de cerca. El agujero deforma la calle, lleva un disco de tinta y crece con cada uno que atrapa (`BlackHole.shader`).
- **Cómo se juega.** Apuntas al centro del grupo: cada granada rinde como dos.
- **Con el árbol.** Réquiem agranda también lo que arrastra, y con Plomo maldito el reventón suelta granadas.
- **Riesgo.** Cada granada deja el doble de cuerpos con física, y ahora durante más de tres segundos: es lo que hay que vigilar en rendimiento, sobre todo con varios agujeros a la vez.

### Báculo: Los que vuelven
> «Morir era solo la primera parte.»

- **Qué hace.** Quien muere por el rayo se levanta, corre hacia los vivos y mata a tres antes de caer. Los que matan ellos no se levantan. Hasta 40 a la vez.
- **Cómo se juega.** Lanzas el rayo donde quieres que empiece y te vas a otro lado mientras trabajan.
- **Con el árbol.** Mancha que crece da más saltos, y por tanto más levantados.
- **Riesgo.** El báculo ya es el arma que más mata. Es la que más fácil se pasa de fuerte.

### Minigun: Amén
> «Así termina la letanía.»

- **Qué hace.** No hay balas: mientras aprietas sale un láser recto, sin dispersión ni temblor de cámara, que va al centro de la mira y atraviesa a todos hasta la primera pared. Corta a cada uno por donde le da: barriendo, de lado a lado siguiendo el barrido; quieto y a un costado, solo ese brazo o esa pierna. A más de 45 m corta a 15 por segundo como mucho y los demás caen enteros. Mide 60 cm de ancho y mata a 75 por segundo como mucho, los más cercanos primero.
- **Cómo se ve.** Como el rayo del báculo: tinta por fuera, violeta y el corazón casi blanco, con dos hebras enroscadas. Los cañones se encienden en violeta. Suena un acorde grave sostenido.
- **Cómo se juega.** Barres la avenida como con una manguera. La caja dura unos 10 segundos y luego se cambia.
- **Con el árbol.** Cargador hondo alarga el láser antes de recargar, y Plomo maldito deja un reguero de explosiones.
- **Riesgo.** Vaciar la calle demasiado deprisa. A cambio, un rayo debería costarle menos a la gráfica que cientos de balas (sin medir).

## El problema: la minigun llega muy tarde

Cuándo se compra cada arma hoy. Es la mediana de cinco partidas del bot por jugador (`arreglos_PERFIL_N.csv`):

| Arma | Precio | Rápido | Medio | Lento | Muertos (medio) |
|---|---|---|---|---|---|
| Cuchillo | 50 | min 2 | min 3 | min 7 | 91 |
| Pistola | 50 | min 3 | min 4 | min 5 | 119 |
| Motosierra | 500 | min 6 | min 10 | min 25 | 561 |
| Metralleta | 500 | min 8 | min 12 | min 23 | 744 |
| Guadaña | 6.500 | min 18 | min 30 | min 64 | 4.225 |
| Lanzagranadas | 6.500 | min 21 | min 31 | min 61 | 4.707 |
| Báculo | 6.500 | min 22 | min 33 | min 61 | 6.731 |
| Minigun | 60.000 | min 31 | min 47 | min 106 | 17.685 |

Quien elija la minigun jugaría casi 50 minutos exactamente igual que en Gran Vía, y el lento más de hora y media. Es justo lo que el
prestigio quiere evitar.

**Lo que haría: el arma elegida cuesta la cuarta parte.** La sigues comprando en el árbol, pero llega antes.

| Arma elegida | Arma: hoy → elegida | Habilidad rota |
|---|---|---|
| Cuchillo, pistola | 50 → 50 | 600 |
| Motosierra, metralleta | 500 → 125 | 2.500 |
| Guadaña, lanzagranadas, báculo | 6.500 → 1.600 | 8.000 |
| Minigun | 60.000 → 15.000 | 30.000 |

Por las almas que lleva ganadas el jugador medio en cada momento, la habilidad caería más o menos en el minuto 10 con el cuchillo, el 15 con
la motosierra, el 22 con la guadaña y el 36 con la minigun. **Es una estimación**: hay que pasarla por el bot.

Las que llegan pronto tienen otro problema: el cuchillo mata unas diez veces menos que el báculo. Su habilidad tiene que aguantar hasta el
final, y por eso todas crecen con las mejoras del árbol.

## Para que ninguna sea la buena

- Con el árbol lleno, todas deberían matar **parecido**: unos 1.000-1.500 por minuto. El báculo hace hoy unos 930 en el jugador medio.
- Lo que cambia es la forma de jugar: saltar, apuntar, conducir, crecer, colocar o barrer.
- Todas necesitan un tope de muertos por fotograma.

## La pantalla de elección

Ocho cartas son muchas para leerlas de golpe. Se verían las ocho armas en fila y, al pasar por una, su habilidad con un vídeo corto,
una frase y cuándo llega («pronto», «a mitad», «tarde»).

## Trabajo y orden

| Habilidad | Trabajo | Qué se aprovecha |
|---|---|---|
| Luna llena | Pequeño | El tajo y su alcance |
| Amén | Pequeño | La búsqueda de gente en línea recta |
| Sin frenos | Medio | El corte de la sierra; falta moverte |
| El coro | Medio | Las copias de armas hechas para «Cuatro brazos» |
| La visita | Medio | La puñalada; falta el salto |
| Sentencia | Medio | La cámara lenta; faltan las marcas |
| La séptima trompeta | Grande | Los cuerpos lanzados del «Efecto dominó»; falta arrastrar a los vivos |
| Los que vuelven | Grande | Casi nada: hay que hacer a los levantados |

Empezaría por **Luna llena, Amén y Sin frenos** en el Laboratorio: son tres formas de jugar muy distintas y dicen pronto si la idea funciona.

## Para decidir

1. ¿El arma elegida sale más barata, o cuesta lo mismo y se avisa de que llega tarde?
2. ¿La mano entra como novena arma? Empiezas con ella y no la he contado.
3. ¿En Times Square se elige una segunda arma y se conserva la primera?

## Las garras de la mano (árbol de mejoras)

Según se desbloquean habilidades del árbol, las puntas de los dedos de la Muerte se vuelven como los del báculo de prestigio: brasa violeta en
el nudillo, casquillo de acero con filos de latón y uña de acero. Lo lleva `FingerClaws.cs`, que hace la malla por código.

- **Cuándo.** Diez garras, una por dedo. La primera sale con la primera habilidad y la décima con 24 de las 26 (`FingerClaws.Earned`). Cuentan las
  habilidades, no sus niveles, y las de prestigio no cuentan.
- **En qué orden.** Índice y corazón derechos, índice izquierdo, pulgar derecho, corazón izquierdo, anular derecho, pulgar izquierdo, meñique
  derecho, anular y meñique izquierdos (`FingerClaws.Order`).
- **Cómo.** Las ganadas brotan al cerrar el árbol, una detrás de otra. En una partida cargada ya están puestas.
- **Dónde.** En la mano suelta y en las manos de todas las armas. La uña alarga el índice 1 cm, y el toque ya lo tiene en cuenta.
