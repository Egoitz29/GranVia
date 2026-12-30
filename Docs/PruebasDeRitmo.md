# Pruebas de ritmo: qué falla en la partida y cómo arreglarlo

23 de diciembre de 2026. Árbol de habilidades nuevo, en el Laboratorio. **Desde el 28 de diciembre es también el de la partida normal.**

> **24 de diciembre: el árbol del Laboratorio ha cambiado y estas medidas ya no valen para él.** Hay tres pactos (36.780 almas cada uno)
> y tres conjuros, y han bajado las mejoras que no se podían pagar: Guadaña errante y Oleada negra, 95.000 cada una; Minigun
> y Bandada, 60.000. El árbol entero cuesta 1.039.798 almas, y la ciudad da como mucho 1.368.576. Hay que repetir
> las partidas del bot antes de retocar más precios.

## En un minuto

Un jugador automático (el «bot») ha jugado partidas enteras con el árbol nuevo, haciendo de jugador lento, medio y rápido.

| Jugador | Árbol completo | 95 % de la ciudad muerta | Final |
|---|---|---|---|
| Rápido | min 85 (83 % muertos) | min 100 | **min 116** |
| Medio | min 108 (85 % muertos) | min 120 | **min 156** |
| Lento | min 179 (90 % muertos) | min 190 | **min 230** |

**Lo que ya está hecho:** los precios. Antes el árbol se completaba con el 60 % de la ciudad muerta y sobraba más de
un tercio de la partida sin nada que comprar. Ahora el medio lo completa con el 85 %.

**Lo que no se arregla con precios:** el jugador medio llega al 95 % en 2 horas justas, pero acabar le cuesta 36 minutos
más, buscando a gente suelta. Si se abaratara todo para terminar en 2 horas, el árbol volvería a llenarse a media ciudad.

**Los cinco problemas gordos:**

1. El final se hace eterno: los últimos 2.500 peatones están desperdigados. **Arreglado:** los cuervos cazan por toda la calle y
   los tres jugadores acaban en 12 minutos o menos ([medidas](#con-los-cuervos-por-toda-la-calle)).
2. Entre las armas de rango 3 y las de rango 4, el medio pasa 51 minutos sin estrenar arma. El lento, 86.
3. La guadaña, el arma de la Muerte, mata unas cinco veces menos que el báculo, que cuesta lo mismo.
4. Al jugador lento el principio se le hace muy largo: en 40 minutos solo mata a 1.300 de 50.000.
5. El juego puede quedarse sin memoria de la gráfica en una partida larga. Pasó una vez, y quizá ya esté arreglado.

Hay varias soluciones para cada problema, comparadas, en [SolucionesDeRitmo.md](SolucionesDeRitmo.md).

**Lo que tenéis que decidir** está al final, en [siete preguntas](#para-decidir-entre-los-dos) con mi propuesta en cada una.

---

## Cómo se han hecho las pruebas

**Qué es el bot.** Un jugador de mentira que anda por la calle, busca gente, apunta con fallos, dispara con las armas de
verdad y compra en el árbol con las almas que gana. Empieza de cero: sin almas, sin armas y con munición limitada. En la
calle hay 50.000 personas.

| | Lento | Medio | Rápido |
|---|---|---|---|
| Tiempo que pasa matando (el resto pasea o mira) | 50 % | 68 % | 85 % |
| Lo que tarda en buscar a otro | 0,9 s | 0,5 s | 0,3 s |
| Puntería | falla bastante | normal | buena |
| Clics por segundo | 2,2 | 3,5 | 5 |
| Abre el árbol cada | 130 s | 80 s | 45 s |
| Cómo compra | casi al azar | a medias | ahorra para lo mejor |

**Los minutos son de juego:** lo que tardaría una persona en esa partida, contando el rato mirando el árbol.

**Qué mide bien:** cuánto se tarda, cuándo se compra cada cosa, cuánto mata cada arma y cuándo decae el ritmo.

**Qué no mide:**

- Si es divertido, si se entiende o si una escena impresiona. Eso solo lo dice una persona.
- Las armas con los gestos nuevos. Las partidas se jugaron **antes** de juntar los cambios de Mikel del 23 de diciembre
  (gestos nuevos en casi todas las armas y más rendimiento). Los tiempos pueden moverse algo: hay que repetir una partida.
- El tiempo exacto. Hay una partida por jugador y precio, y otra igual puede salir algunos minutos distinta.
- Lo que cuesta encontrar a los últimos. El bot siempre sabe dónde está el más cercano; una persona, no. **El final real
  será probablemente más largo que el medido.**

El bot da la partida por acabada cuando quedan 100 vivos (el 99,8 % muerto). Hasta matar al último de verdad hay que sumar
unos minutos más.

---

## El árbol que se ha probado

Cuatro ramas. Cada arma pide la anterior de su rama, y las del mismo rango cuestan igual.

### Las armas

| Rango | Precio | Cuerpo a cuerpo | A distancia | Magia |
|---|---|---|---|---|
| 1 | 90 | **Extremaunción**: cuchillo, puñaladas sin parar | **Hierro frío**: pistola | **Mano negra**: tocas a uno y caen también los dos más cercanos |
| 2 | 800 | **Sierra del enterrador**: motosierra, parte en dos | **Rosario de plomo**: metralleta | **Charco de sombra**: clic derecho, mata solo a quien lo pisa |
| 3 | 6.500 | **La guadaña**: cada tajo se lleva a varios | **Trompeta del Juicio**: lanzagranadas | **Báculo de plaga**: un rayo que salta de uno a otro, hasta nueve |
| 4 | 160.000 | *(vacío)* | **Letanía**: minigun | **Bandada de la Muerte**: cuervos que cazan solos |

### Las mejoras

| Mejora | Rama | Qué hace por nivel | Niveles | Primer nivel | Último nivel |
|---|---|---|---|---|---|
| Filo rápido | Cuerpo a cuerpo | Golpea un 8 % más deprisa | 5 | 150 | 20.045 |
| Brazo largo | Cuerpo a cuerpo | Llega 0,25 m más lejos | 4 | 800 | 37.325 |
| Eco de la guadaña | Cuerpo a cuerpo | El tajo se repite solo en el mismo sitio | 1 | 80.000 | – |
| Manos sin carne | A distancia | Recarga un 12 % más rápido | 5 | 150 | 20.045 |
| Cargador hondo | A distancia | Un 25 % más de munición en el arma | 4 | 800 | 37.325 |
| Bala perdida | A distancia | La bala atraviesa a uno más | 3 | 3.000 | 30.720 |
| Plomo maldito | A distancia | Las balas estallan al acertar | 1 | 80.000 | – |
| Sin aliento | Magia | La magia espera un 8 % menos | 5 | 150 | 20.045 |
| Mancha que crece | Magia | Mano y cuervos matan a uno más, el charco crece 1 m, el báculo salta a dos más | 4 | 800 | 37.325 |
| Cosecha | Jugador | Un alma más por muerte | 10 | 30 | 23.828 |
| Avaricia | Jugador | Un 20 % más de almas | 5 | 600 | 31.886 |
| Zancada | Jugador | Se mueve un 6 % más rápido | 8 | 60 | 48.191 |

El árbol entero cuesta unas **959.000 almas**.

---

## Los resultados

### Todas las partidas, con los precios que se fueron probando

Los precios son los de un arma de rango 1 / 2 / 3 / 4.

| Jugador | Precios | Árbol completo | 95 % muertos | Final |
|---|---|---|---|---|
| Medio | 90 / 1.000 / 10.000 / 90.000 | min 62 | – | se cortó en el 74 (falló la gráfica) |
| Medio | 90 / 1.500 / 20.000 / 150.000 | min 105 | min 129 | min 162 |
| Medio | 90 / 1.200 / 12.000 / 120.000 | min 94 (60 % muertos) | min 121 | min 148 |
| Rápido | 90 / 1.200 / 12.000 / 120.000 | min 52 (60 % muertos) | min 73 | min 89 |
| **Medio** | **90 / 800 / 6.500 / 160.000** | **min 108 (85 % muertos)** | **min 120** | **min 156** |
| **Rápido** | **90 / 800 / 6.500 / 160.000** | **min 85 (83 % muertos)** | **min 100** | **min 116** |
| **Lento** | **90 / 800 / 6.500 / 160.000** | **min 179 (90 % muertos)** | **min 190** | **min 230** |

En las tres partidas completas del medio, los últimos 2.500 costaron entre 27 y 36 minutos, con cualquier precio.

### Cómo vive la partida el jugador medio (precios definitivos)

| Minutos | Muertos por minuto | Qué está viviendo |
|---|---|---|
| 0-10 | 42 | Va con la mano, el cuchillo y la pistola. De uno en uno |
| 10-20 | 69 | Estrena motosierra (min 15) y metralleta (min 20) |
| 20-30 | 181 | Metralleta y charco de sombra. Primer salto que se nota |
| 30-40 | 145 | Estrena la guadaña (min 34) y **no se nota**: tira mucho de ella y de la motosierra, y mata menos que antes |
| 40-50 | 416 | Lanzagranadas (min 46) y báculo (min 48). El gran salto |
| 50-60 | 443 | Caen calles enteras |
| 60-70 | 619 | Sube mejoras |
| 70-80 | 686 | Casi todo comprado menos lo caro. Empieza a ahorrar |
| 80-90 | 472 | Plomo maldito (min 86) y eco de la guadaña (min 88) |
| 90-100 | 549 | Cuervos (min 99) |
| 100-110 | 725 | Minigun (min 108). Árbol completo y ritmo máximo |
| 110-120 | 404 | La calle se vacía. 95 % muertos |
| 120-130 | 123 | Anda buscando gente |
| 130-140 | 76 | Más andar que matar |
| 140-150 | 32 | Uno cada dos segundos |
| 150-156 | 16 | Uno cada cuatro segundos, con todo el poder del juego en la mano |

### Con los cuervos por toda la calle

Partida nueva del medio, 23 de diciembre por la tarde, con los mismos precios y los cuervos cazando siempre por toda la calle.
Las tablas de arriba son de antes de este cambio.

| | Antes | Ahora |
|---|---|---|
| Cuervos comprados | min 99 | min 117 |
| Árbol completo | min 108 (85 % muertos) | min 117 (84 % muertos) |
| 95 % muertos | min 120 | min 129 |
| Final | min 156 | **min 135** |
| Del 95 % al final | 36 min | **6 min** |
| Del 98 % al final | 21 min | 2 min |
| Del 99 % al final | 15 min | 1 min |
| Rato sin nadie a tiro, del 95 % al final | 15 min | menos de 2 min |

- **No gana solo.** Desde que los compra, los cuervos matan a 3.300 de los 7.900 que caen (el 42 %). El resto es casi todo suyo.
- **Los cuervos solos ya bastarían para el objetivo** de 15 minutos: en ese tramo mataron a unos 170 por minuto (antes, 18).
- **El jugador también mata más al final**, y eso no se sabe si es solo por los cuervos. Entre una partida y otra se juntaron
  los cambios de armas y de ciudad de Mikel, y esta se jugó en una versión compilada, no en el editor.
- **Llegar al 95 % costó 9 minutos más.** Los cuervos no pueden ser la causa, porque aún no los tenía durante casi todo ese
  tiempo. Compró en otro orden y usó menos el báculo; con una sola partida no se puede decir más.
- Es sin la guadaña sin tope, que se hizo a la vez en otra tarea.

El rápido, en las mismas condiciones:

| | Antes | Ahora |
|---|---|---|
| Cuervos comprados | min 82 | min 66 |
| Árbol completo | min 85 (83 % muertos) | min 70 (83 % muertos) |
| 95 % muertos | min 100 | min 81 |
| Final | min 116 | **min 88** |
| Del 95 % al final | 16 min | **7 min** |
| Del 98 % al final | 6 min | 3 min |
| Del 99 % al final | 4 min | 1 min |

- De los 28 minutos que gana, unos 9 son del tramo final. Otros 16 ya los llevaba ganados al comprar los cuervos, así que no son
  por ellos: compró en otro orden y además cuentan los cambios de armas y de ciudad.
- Desde que los compra, los cuervos matan al 34 % de los que caen.

El lento:

| | Antes | Ahora |
|---|---|---|
| Cuervos comprados | min 161 | min 154 |
| Árbol completo | min 179 (90 % muertos) | min 177 (89 % muertos) |
| 95 % muertos | min 190 | min 187 |
| Final | min 230 | **min 199** |
| Del 95 % al final | 40 min | **12 min** |
| Del 98 % al final | 26 min | 5 min |
| Del 99 % al final | 17 min | 2 min |

- Aquí la partida va casi igual que la de antes hasta el 95 %, así que es la comparación más limpia: lo que gana está en el final.
- **Por decidir:** desde que los compra, los cuervos matan al 60 % de los que caen, y en el tramo final a unos 7 de cada 10. Al
  medio le hacen el 42 % y al rápido el 34 %. A quien juega flojo le terminan la ciudad casi ellos solos.
- El principio sigue igual de lento: en 40 minutos mata a unos 1.600.

Los tres cumplen el objetivo de bajar de 15 minutos.

### Cuánto mata cada arma

Muertos por segundo con el arma en la mano, en la parte central de la partida (entre 10.000 y 25.000 muertos), que es
cuando sobra gente y se pueden comparar bien:

| Arma | Rango | Lento | Medio | Rápido |
|---|---|---|---|---|
| Cuchillo | 1 | 0,6 | 1,9 | – |
| Motosierra | 2 | – | – | 1,8 |
| Pistola | 1 | – | 3,4 | – |
| **Guadaña** | 3 | **2,1** | **3,5** | **4,4** |
| Lanzagranadas | 3 | 7,5 | 13,2 | 13,3 |
| Báculo | 3 | 11,8 | 17,6 | 21,6 |

(–: el bot no la sacó en ese tramo.)

El báculo es el arma que más mata de toda la partida: 19.300 de los 50.000 del jugador medio, 15.400
del rápido y 18.100 del lento. El charco se lleva otros 6.000, 4.700 y 6.200, y los cuervos 2.600, 1.800 y 4.900.

La minigun se compra tarde, con menos gente en la calle. El rápido, que la tuvo antes, llegó a 24,5 por segundo.

### El jugador lento

| Minutos | Muertos por minuto | Qué está viviendo |
|---|---|---|
| 0-10 | 18 | Solo la mano. La primera arma, la pistola, llega en el minuto 9 |
| 10-40 | 39 | De uno en uno. Motosierra en el 27 y metralleta en el 36 |
| 40-70 | 136 | Charco (min 39) y guadaña (min 54) |
| 70-120 | 404 | Lanzagranadas (min 68) y báculo (min 74): el gran salto |
| 120-160 | 329 | Solo compra el eco (min 127) y Plomo maldito (min 139) |
| 160-180 | 326 | Cuervos (min 160) y minigun (min 178). Árbol completo |
| 180-190 | 216 | La calle se vacía. 95 % muertos |
| 190-230 | 58 | 40 minutos buscando a los últimos |

Sus cuervos sí lucen: en sus primeros diez minutos matan a 1.760, más de la mitad de todo lo que cae. A quien juega más
flojo le ayudan mucho más que a los otros dos.

---

## La demo: tres partidas hasta los 5.000 muertos (29 de diciembre)

Con el árbol de ahora, las reglas de `Demo.cs` y los precios de siempre. Una partida por perfil (semilla 1), en la copia
compilada. El bot juega hasta la meta.

| | Rápido | Medio | Lento |
|---|---|---|---|
| Duración | 27 min | 35 min | 65 min |
| 1.000 muertos | min 11 | min 17 | min 30 |
| Motosierra | min 9 | min 13 | min 33 |
| Metralleta | min 10 | min 16 | min 44 |
| Sombra | min 11 | min 18 | min 39 |
| Guadaña | min 22 | min 26 | no llega |
| Almas ganadas | 50.476 | 48.157 | 36.040 |
| Niveles de la demo sin comprar | 2 | 3 | 8 |

- La meta de 5.000 encaja con el rápido y el medio: casi acaban el árbol de la demo justo a medianoche.
- El lento tarda la mitad de la partida en los primeros 1.000 muertos (es la tarea 5) y se queda sin la guadaña.
- Los datos están en `C:\GranVia-bot\demo_PERFIL_1.csv`.

### Con las primeras armas más baratas (el mismo día)

Rango 1 de 90 a **50** almas y rango 2 de 800 a **500**, en la demo y en el juego completo (comparten fichas). Misma semilla.

| Antes → ahora | Rápido | Medio | Lento |
|---|---|---|---|
| Duración | 27 → 24 min | 35 → 33 min | 65 → 55 min |
| 1.000 muertos | 11 → 9 | 17 → 14 | 30 → 27 |
| Motosierra | 9 → 6 | 13 → 9 | 33 → 19 |
| Metralleta | 10 → 8 | 16 → 11 | 44 → 27 |
| Guadaña | 22 → 19 | 26 → 31 | no llega → no llega |
| Niveles de la demo sin comprar | 2 → 0 | 3 → 3 | 8 → 4 |

- Al lento le quita diez minutos y le da las armas de rango 2 entre 10 y 17 minutos antes.
- El lento sigue sin guadaña, pero en su última visita al árbol le llegaba y compró otras cosas (compra casi al azar).
- El medio la compra cinco minutos más tarde y solo la usa los dos últimos. Con una partida por perfil no se sabe si es por
  los precios o por azar.
- Datos: `C:\GranVia-bot\demo_precios_PERFIL_1.csv`.

---

## Partidas completas y demo con los cambios del 29 de diciembre

Con lo que subió Mikel el 29 (sin conjuros, la bandada sustituye al charco y el cuchillo no se lanza hacia la víctima). Una partida por perfil.

> **Cuidado: una partida por jugador no basta.** Tres partidas del rápido con la misma semilla y las mismas reglas llevaban 17.159, 13.056 y
> 10.900 muertos en el minuto 30, antes de que el bot nuevo usara nada que no usara el anterior. La semilla no hace que la partida se repita. Las diferencias de
> estas tablas son orientativas hasta tener varias partidas de cada una.

| Partida completa | Rápido | Medio | Lento |
|---|---|---|---|
| Final el 23 de diciembre (con los cuervos por toda la calle) | 87,7 min | 135,0 min | 198,8 min |
| Final ahora | 64,8 min | 87,9 min | 174,1 min |
| Árbol completo | min 43,5 | min 62,4 | min 144,4 |
| Muertos al completarlo | 75 % | 76 % | 79 % |
| Almas que sobran | 347.421 | 372.007 | 295.924 |

| Demo (5.000 muertos) | Rápido | Medio | Lento |
|---|---|---|---|
| Con los precios bajados, antes de los cambios de Mikel | 24,1 min | 32,9 min | 55,4 min |
| Ahora | 24,1 min | 31,0 min | 67,9 min |

Muertos por minuto con cada arma en la mano (partida completa):

| | Rápido | Medio | Lento |
|---|---|---|---|
| Mano | 141 | 32 | 50 |
| Cuchillo | 72 | 90 | 37 |
| Guadaña | 300 | 183 | 201 |
| Lanzagranadas | 721 | 602 | 614 |
| Báculo | 1.520 | 1.155 | 800 |
| Minigun | 1.109 | 750 | 386 |

- El árbol se llena con un 21-25 % de la gente viva y los tres acaban la partida sin nada que comprar.
- La guadaña mata entre 4 y 6 veces menos que el báculo, que cuesta lo mismo. Pasa en los tres jugadores.
- **La Oleada negra para la caza de los cuervos** mientras dura (`CityLife.Hunt.cs`, `_charging`) y mata a pocos: 249 en 31 lanzamientos en una
  prueba y 45 en 10 en otra. Puede ser peor que no lanzarla.
- En estas seis partidas el bot no lanzaba ni la Oleada negra ni la Guadaña errante. El de la copia (`C:\GranVia-bot`) ya sabe.
- Datos: `completo_PERFIL_1.csv`, `demo_mikel_PERFIL_1.csv` y `prueba_habilidades_*.csv`, en `C:\GranVia-bot`.

### Quince partidas con la Oleada y la guadaña arregladas (madrugada del 30 de diciembre)

Cinco partidas completas por jugador, en la copia `C:\GranVia-bot`; el arreglo de la Oleada solo está ahí. El bot ya usa la Oleada negra y la
Guadaña errante. Cambios probados: cada cuervo vuelve a cazar en cuanto regresa de la Oleada, la Oleada barre 10 m en el primer nivel (antes 6) y la
guadaña llega 1,2 m más lejos (`sweepReach` de 1,9 a 3,1). Esto último ya está también en el proyecto. El bot también ataca con ella desde 1,2 m más lejos.

| Mediana de cinco (de menor a mayor) | Rápido | Medio | Lento |
|---|---|---|---|
| Final | 73,0 min (67,9-78,5) | 94,5 min (86,7-97,0) | 147,6 min (142,9-158,3) |
| Árbol completo | min 50,0 (47,2-57,4) | min 70,8 (58,8-71,5) | min 121,6 (112,2-137,8) |
| Muertos al completarlo | 75 % | 76 % | 84 % |
| Minutos sin nada que comprar | 21 | 26 | 26 |
| Almas que sobran | 344.957 | 342.875 | 222.542 |
| Guadaña, muertos por minuto (antes, una partida) | 389 (300) | 307 (183) | 194 (201) |
| Báculo, muertos por minuto (antes, una partida) | 1.213 (1.520) | 933 (1.155) | 712 (800) |
| Cuervos con Oleada, muertos por minuto (antes sin usarla, una partida) | 178 (221) | 197 (212) | 214 (200) |

- El árbol se acaba pronto en las 15 partidas: confirmado.
- La guadaña llega a un tercio del báculo en el rápido y el medio. En el lento no mejora.
- La Oleada mata unos 15-33 por lanzamiento, pero al rápido le sigue restando: en sus cinco partidas los cuervos matan menos que sin usarla.
- «Antes» es una sola partida por jugador. No hay partidas del bot nuevo sin los arreglos, así que el efecto en la duración total no se puede separar.
- Datos: `arreglos_PERFIL_N.csv`; se lanzan con `noche.ps1`.

### Plomo maldito, casi lo último (30 de diciembre)

De 2.000 / 7.400 / 27.380 a **70.000 / 77.000 / 84.700** almas (`Lab_CursedRounds.asset`), en el proyecto y en la copia. Una partida del medio, con la
Oleada y la guadaña arregladas de la copia: final en el min 102,6 (86,7-97,0 en las cinco anteriores), árbol completo en el min 86,1 con un 91 % de
muertos y 121.832 almas sobrantes. Los niveles 2 y 3 son las dos últimas compras (min 81 y 86), pero el 1 cae en el min 57, con un 45 %, antes que
los cuervos. Datos: `plomo_medio_1.csv`.

Después se le puso un **requisito**: la minigun y «Bala perdida» en el nivel 3. En otra partida del medio, sus tres niveles son ya las tres últimas
compras: min 73, 78 y 84, con un 79, 85 y 92 % de muertos. Final en el min 97,5 y 128.656 almas sobrantes. En la demo ya no se compra: sale con
candado. Datos: `requisito_medio_1.csv`.

---

## Lo que funciona y no tocaría

- **El salto al rango 3 a distancia y en magia.** Con el lanzagranadas y el báculo se pasa de 145 a 416 muertos por minuto.
  Es el mejor momento de la partida.
- **Plomo maldito.** Con él, al rápido la metralleta le pasó de unos 6 a 14 muertos por segundo: un arma de rango 2 vuelve
  a servir al final. Es un buen modelo para otras mejoras.
- **El charco de sombra.** Se usa con cualquier arma y nunca deja de aportar.
- **Los primeros minutos.** Hay una compra cada dos minutos, más o menos.

---

## Tareas, de más a menos importante

Trabajo: **pequeño** (cambiar números), **medio** (lógica nueva en algo que ya existe), **grande** (una cosa nueva entera).
Los efectos que doy como estimación son cálculos míos; hay que comprobarlos con el bot.

### Tarea 1. Que el final no sea buscar gente

**Problema.** Minuto 140 del jugador medio: tiene la minigun, el báculo al máximo y los cuervos. Quedan unas 500
personas en toda la calle. Con todo ese poder mata a uno cada dos segundos, y cada vez menos. Son 36 minutos, casi la
cuarta parte de la partida, y el 42 % de ese tiempo lo pasa solo caminando. Al rápido le cuesta 16 minutos y al lento, 40.

**Por qué pasa.** Los cuervos se pensaron en parte para esto, pero solo cazan a gente que el jugador tenga delante, hasta
unos 26 metros. Si ahí no hay nadie, esperan. En ese último tramo cazaron unos 18 por minuto.

**Solución que haría.** Cuando quede menos del 10 % de la ciudad:

- Los cuervos cazan en **toda la calle**, empezando por los que están más lejos y más solos.
- Sin límite de distancia, a su ritmo máximo son unas 150 cazas por minuto. Los últimos 2.500 costarían unos 10-15
  minutos en vez de 36, y el medio acabaría hacia el **minuto 130-135** (estimación).
- Un aro violeta en el cielo sobre la zona donde cazan, para que se vea que trabajan y hacia dónde ir.

**Alternativa.** «La última hora»: al 90 % suenan las campanas y los supervivientes se juntan en una plaza. Da un final de
verdad, con una última matanza grande. Es más vistoso y no depende de haber comprado los cuervos, pero hay que hacer que la
gente vaya hasta allí y diseñar la escena.

**Qué cambia para el jugador.** Pasa de rastrear la calle a ver cómo sus cuervos la limpian mientras él remata.

**Riesgo.** Que gane sin hacer nada. Por eso solo se activa al final. Quien no tenga los cuervos seguiría igual: para él,
marcar en pantalla dónde están los últimos.

**Trabajo.** Cuervos, medio. La última hora, grande.

**Cómo comprobarlo.** El bot medio tiene que pasar del 95 % al final en menos de 15 minutos.

### Tarea 2. Que la gráfica no se quede sin memoria

**Problema.** En la primera partida, en el minuto 74 y con 38.000 muertos, la gráfica se quedó sin memoria y el juego se
cerró. A un jugador le pasaría en su mejor momento.

**Por qué pasa.** Hay dos sospechosos, y está **sin confirmar** cuál es:

- **Los cuerpos cortados.** Cada uno guarda su propia forma para siempre. Una partida del medio deja unos 10.500 y una del
  rápido, 15.300. En las pruebas siguientes el bot retiraba los más viejos y la memoria no se movió de 1,4 GB. Pero en esas
  tampoco se dibujaba la calle, así que no demuestra que fuera eso.
- **La fuga que Mikel ya ha arreglado** (apartado 3 de [Rendimiento.md](Rendimiento.md)): el editor se quedaba con los
  cuerpos cortados de cada prueba anterior. Cuando se cerró, el juego todavía no llevaba ese arreglo. Si fue solo esto, a un
  jugador no le pasaría.

**Solución que haría.** Primero, una partida entera con el código de ahora, dibujando la calle y sin retirar cuerpos. Si la
memoria aguanta, tarea cerrada. Si sube sin parar, un tope de **1.000 cuerpos cortados** a la vez. Al pasarlo, el más
viejo que esté lejos y fuera de la vista se cambia por **un cuerpo entero tumbado**, de los que ya se dibujan casi gratis.
La calle sigue llena de muertos.

**Alternativa.** Quitarlos sin poner nada. Más sencillo, pero se notan huecos al volver a una zona.

**Qué cambia para el jugador.** No debería notarlo. Si vuelve a una calle de hace media hora, verá cuerpos enteros donde
había trozos.

**Riesgo.** Que se vea el cambio. Os enseñaría capturas antes de darlo por bueno.

**Trabajo.** Medio.

**Cómo comprobarlo.** Una partida rápida entera dibujando la calle, con la memoria estable y sin cierres.

### Tarea 3. Que la guadaña sea la guadaña

**Problema.** Minuto 34 del jugador medio: ha ahorrado para La guadaña, el arma de la Muerte. La estrena y mata a
**3,8 por segundo; con la metralleta, que ya tenía y costó ocho veces menos, mataba a 5**. Doce minutos después compra el
lanzagranadas por el mismo precio que la guadaña y mata a 17,9.

**Por qué pasa.** He mirado cómo está hecha: cada tajo mata **como mucho a 5 personas**, haya las que haya delante. Y «Brazo
largo» alarga el tajo, pero no sube ese tope: entre la gente, sus 51.000 almas casi no se notan. El báculo, con sus mejoras,
llega a 17 por rayo.

**Solución que haría.**

- El tope del tajo pasa de 5 a **8**.
- Cada nivel de «Brazo largo» suma **2 más**: con los cuatro, **16 por tajo**, casi como el báculo.
- El eco repite el tajo entero. Ahora cuesta 80.000 y solo golpea en un círculo de 1,5 metros.

Con eso, la guadaña debería quedar en unos 5-8 por segundo, más el eco (estimación). Menos que el báculo y el lanzagranadas en
cantidad, pero al lado de la gente y con los cortes, que es su gracia.

**Alternativa.** Dejarla floja y bajarla a rango 2, cambiándola por la motosierra. No me gusta: es el arma de la Muerte.

**Qué cambia para el jugador.** Un tajo entre la multitud abre un hueco de verdad.

**Riesgo.** Más cuerpos cortados por minuto. Conviene hacer antes la tarea 2.

**Trabajo.** Pequeño.

**Cómo comprobarlo.** El bot debe matar con ella al menos un tercio que con el báculo en el mismo tramo, el doble que ahora.

### Tarea 4. Llenar los 51 minutos sin arma nueva

**Problema.** El jugador medio compra el báculo en el minuto 48. La siguiente arma, los cuervos, llega en el **99**. Al
rápido le pasa igual, del 34 al 76, y al lento peor: del **74 al 160**. En medio sube números que ya tenía. Y desde el minuto 78 solo le quedan cuatro compras,
de 80.000 y 160.000 almas, con esperas de unos 10 minutos.

**Solución que haría.** Meter la **guadaña búmeran** (con la guadaña en la mano, Q la lanza y corta a la ida y a la vuelta)
en cuerpo a cuerpo, detrás de la guadaña, por unas **45.000 almas**. Ya está hecha en el árbol viejo. Al medio le caería
hacia el minuto 65-70, justo en mitad del hueco (estimación), y completa la rama que hoy no tiene nada en el rango 4.

**Alternativa.** Ponerla en el rango 4 a 160.000, igual que la minigun y los cuervos. Respeta la regla de «mismo rango,
mismo precio», pero no llena el hueco. Si queréis mantener la regla, otra opción es bajar los cuervos a unas 60.000.

**Qué cambia para el jugador.** Siempre tiene un arma a la vista a menos de media hora.

**Riesgo.** El árbol cuesta un poco más y se completa algo más tarde. Se compensa bajando el eco.

**Trabajo.** Pequeño.

**Cómo comprobarlo.** Que el bot medio no pase más de 30 minutos sin arma nueva.

### Tarea 5. Que el principio no se le haga eterno al lento

**Problema.** Minuto 35 del jugador lento: ha matado a unas 1.200 personas de 50.000 y sigue de una en una, con la pistola y
la motosierra. No sabe que lo bueno llega en el minuto 68. Es muy probable que alguien así cierre el juego antes. El medio
llega a ese momento en el 46 y el rápido en el 32.

**Por qué pasa.** Mata poco, así que gana poco, así que tarda en comprar lo que le haría matar más. Además compra casi al
azar: hasta el minuto 9 no tiene ningún arma.

**Solución que haría.** Abaratar solo el arranque, que casi no pesa en el total: armas de rango 1 de 90 a **50** almas y de
rango 2 de 800 a **500**. Y que el árbol **señale el arma recomendada** cuando se pueda comprar.

**Alternativa.** Regalar una de las tres armas de rango 1 al empezar, a elegir. Es un buen primer momento, pero le quita
gracia a la primera compra.

**Qué cambia para el jugador.** El lento tendría arma hacia el minuto 5 y la metralleta o el charco unos diez minutos antes
(estimación). A los otros dos les adelanta un par de minutos.

**Riesgo.** Que las tres primeras armas caigan casi a la vez. Se compensa con la tarea 6.

**Trabajo.** Pequeño los precios, medio la recomendación.

**Cómo comprobarlo.** Que el bot lento tenga su primera arma antes del minuto 6 y el lanzagranadas antes del 55.

### Tarea 6. Que las armas no caigan de dos en dos

**Problema.** Las del mismo rango cuestan igual, así que se compran casi juntas. El medio coge metralleta y charco en los
minutos 20 y 21, y lanzagranadas y báculo en el 46 y el 48. Al rápido le caen motosierra, metralleta y charco entre el 9 y
el 11. No da tiempo a disfrutar una antes de tener la siguiente.

**Solución que haría.** Que al comprar un arma de un rango, las otras dos de ese rango suban: la segunda cuesta **1,5 veces**
y la tercera **2 veces**. En el rango 3: 5.000, 7.500 y 10.000. El jugador sigue eligiendo por cuál empieza.

**Alternativa.** Precios distintos y fijos para cada arma. Más sencillo, pero empuja a todos por el mismo camino.

**Qué cambia para el jugador.** Elegir la primera pesa más, y estrena las armas más repartidas.

**Riesgo.** Que un precio que sube parezca un error. El árbol tiene que decir por qué.

**Trabajo.** Medio, por explicarlo bien en el árbol.

**Cómo comprobarlo.** Que haya al menos 5 minutos entre dos armas a partir del rango 2.

### Tarea 7. Que las armas viejas no se queden muertas

**Problema.** Desde el minuto 50 no hay motivo para sacar el cuchillo, la motosierra o la mano: matan entre cinco y diez
veces menos que el báculo. Son armas con mucho trabajo encima que se ven media hora.

**Solución que haría.** Copiar lo que ya funciona con Plomo maldito: que cada arma nueva mejore un poco las anteriores de su
rama. Por ejemplo, al comprar la guadaña, la motosierra corta a **dos** personas por clic y el cuchillo mata un **25 %** más
deprisa.

**Alternativa.** Dejarlas como están y asumir que son del principio.

**Riesgo.** Pocos: aunque mejoren, seguirán por debajo de las nuevas.

**Trabajo.** Medio.

**Cómo comprobarlo.** Con el bot se ve cuánto matan. Si apetece sacarlas, solo lo dice una persona.

### Tarea 8. Una build de prueba que apunte la partida

**Para qué.** El bot mide el ritmo, no la diversión. Con diez partidas de gente de verdad sabríamos dónde se aburre y dónde
lo deja.

**Cómo sería.** El juego guarda un archivo en el ordenador de quien juega: muertos por minuto, compras, arma en uso, muertes
por arma, ratos sin matar, pausas y cuándo lo deja. Sin datos personales y **sin enviar nada por internet**. Se avisa al
empezar. Un botón abre la carpeta para que os mande el archivo. Al final, tres preguntas: dónde te aburriste, qué arma te
gustó más y qué no entendiste.

**Qué hace falta antes.** La tarea 2, para que no se le cierre, y llevar el árbol nuevo a la partida normal.

**Trabajo.** Medio.

---

## Quién hace qué

| Tarea | Trabajo | ¿Hay que decidir algo? |
|---|---|---|
| 1. El final | Medio o grande | Sí: preguntas 1 y 2 |
| 2. Memoria de la gráfica | Medio | Confirmar la causa lo puedo hacer ya. El cambio visual lo veis antes: pregunta 3 |
| 3. Guadaña | Pequeño | Sí, vuestro visto bueno: pregunta 4 |
| 4. Hueco sin armas | Pequeño | Sí: pregunta 5 |
| 5. Principio del lento | Pequeño | Sí: pregunta 6 |
| 6. Armas a tandas | Medio | Sí: pregunta 7 |
| 7. Armas viejas | Medio | Puede esperar |
| 8. Build de prueba | Medio | Después de la 2 |

**El orden que seguiría:** confirmar la 2 → 3, 4 y 5 juntas, que son pequeñas y se notan mucho → 1 → repetir las tres
partidas y ajustar precios → 6 → 8. Los precios de ahora son buenos para el árbol de ahora: con cada cambio hay que volver a medir.

## Para decidir entre los dos

1. **¿Los cuervos limpian el final por toda la calle?** — **Decidido (23 de diciembre): sí, siempre.** Hecho y medido
   con el medio: del 95 % al final pasa de 36 minutos a 6; con el rápido, de 16 a 7, y con el
   lento, de 40 a 12.
   Sí, solo con menos del 10 % vivo / sí, siempre / no. *Yo: sí, solo al final.*
2. **¿Queréis además «La última hora»?**
   Sí / más adelante / no. *Yo: más adelante. Primero los cuervos, y ver si basta.*
3. **¿Qué hacemos con los cuerpos cortados viejos?**
   Cambiarlos por cuerpos enteros / quitarlos. *Yo: cambiarlos, si en las capturas queda bien.*
4. **¿Subimos la guadaña de 5 a 16 personas por tajo, con «Brazo largo»?**
   Sí / algo menos / dejarla. *Yo: sí.*
5. **¿Dónde va la guadaña búmeran?**
   Entre los rangos 3 y 4 por unas 45.000 / en el rango 4 por 160.000 / fuera. *Yo: en medio, para llenar el hueco.*
6. **¿Abaratamos las primeras armas para que el principio sea más corto?**
   Sí, bajando precios / regalando una al empezar / no. *Yo: bajando precios.*
7. **¿Encarecemos la segunda y la tercera arma de cada rango?**
   Sí / no. *Yo: sí, pero después de lo demás.*

## Antes de hablarlo, jugad una partida cada uno

En el Laboratorio, abrid el panel con F1, quitad las marcas de «Armas sin comprar» y «Munición infinita», y pulsad «Almas a 0».
Apuntad tres cosas: en qué minuto os aburrís, qué arma sacáis por gusto y si la guadaña os decepciona. Si coincide con lo del
bot, es un problema seguro. Si no, manda lo que notéis vosotros.
