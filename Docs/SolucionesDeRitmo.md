# Soluciones para hablar con Mikel

23 de diciembre de 2026. Varias salidas para cada problema de [PruebasDeRitmo.md](PruebasDeRitmo.md). Lo que ya se ha
decidido lo pone en su apartado; lo demás, ni está hecho ni decidido.

**Cómo leerlo.** En cada problema hay varias opciones y una marcada con ⭐, que es la que yo elegiría. Trabajo:
**pequeño** (cambiar números o una regla), **medio** (lógica nueva en algo que ya existe), **grande** (algo nuevo entero).
Donde pone *medido*, sale de las partidas del bot. Donde pone *cuenta*, es un cálculo mío y hay que probarlo.

## La propuesta en corto

| Problema | Lo que haría | Trabajo |
|---|---|---|
| 1. El final eterno | Los cuervos cazan por toda la calle y, al 99 %, la ciudad cae sola | Medio |
| 2. La guadaña floja | **Hecho:** sin tope de muertos por tajo (opción B). Falta el eco | Pequeño |
| 3. Mucho rato sin arma nueva | Meter la guadaña búmeran en medio | Pequeño |
| 4. El principio del lento | Primeras armas más baratas y que el árbol recomiende la siguiente | Pequeño o medio |
| 5. Armas a la vez | Que la segunda y la tercera de cada rango cuesten más | Pequeño o medio |
| 6. Armas que se quedan viejas | Que cada arma nueva mejore las anteriores de su rama | Medio |
| 7. Memoria de la gráfica | Medirlo primero; si hace falta, que los cuerpos viejos se deshagan en tinta | Medio |

Si solo hubiera un día, haría la 2, la 3, la parte barata de la 4 y acabar al 99 %: casi todo son números y reglas cortas.

## Piezas ya hechas que no se están usando

Al mirar el juego han salido cosas ya programadas que sirven para varios de estos problemas:

| Pieza | Qué hace | Cómo está |
|---|---|---|
| **Marca de la muerte** | Cada muerto puede contagiar a los de al lado, y estos a otros | Está en el árbol viejo; fuera del nuevo |
| **Aura** | La gente cae sola al pasar cerca de ti | Está en el árbol viejo; fuera del nuevo |
| **Guadaña búmeran** | Q la lanza y corta a todos los que cruza, a la ida y a la vuelta | Está en el árbol viejo; fuera del nuevo |
| **La Lista** | Encargos: «mata a esta persona», «tantos junto a la fuente», con un haz de luz que señala el sitio | Apagada |
| **Campana de la danza** | Los que la oyen se paran a bailar | Aparcada |
| **Imán de almas** | Arrastra a la gente hacia un punto | Está en el árbol viejo. **Creo que no arrastra**: ver abajo |

**Para revisar, el imán.** El arrastre va dentro del sistema del miedo, y el miedo está apagado. Leyendo el código, ahora mismo
el remolino sale y explota, pero la gente no corre hacia él. No lo he probado jugando. Importa porque llamar a la gente a un
sitio (problema 1, opción C) usa lo mismo.

**Una pregunta de fondo.** La hoja de ruta llama a la Marca «el corazón del juego»: que al final la muerte se propague sola. En
el árbol nuevo no está. Merece la pena preguntarse si es a propósito.

---

## 1. El final se hace eterno

**El dato.** Lo que tarda cada uno desde que quedan pocos hasta el final (*medido*):

| Quedan vivos | Lento | Medio | Rápido |
|---|---|---|---|
| 2.500 (95 % muertos) | 40 min | 36 min | 16 min |
| 1.000 (98 %) | 26 min | 21 min | 6 min |
| 500 (99 %) | 17 min | 15 min | 4 min |

El bot para cuando quedan 100, así que hasta matar al último de verdad hay que sumar unos minutos más.

### ⭐ A. Los cuervos limpian la calle

> **Decidido y hecho (23 de diciembre): sí, y siempre**, no solo con menos del 10 % vivo. Desde que se compran cazan por toda la
> calle, primero a los que están más solos. Una de cada tres cazas es delante del jugador, si hay alguien, para que se las vea.
> *Medido* con 2.500 vivos y al ritmo máximo: 132 cazas por minuto (antes, unas 18).
>
> **Partida entera del medio (*medido*):** del 95 % al final tarda **6 minutos**; antes, 36. Desde el 98 % son 2 (antes 21) y
> desde el 99 %, 1 (antes 15). Acaba en el **minuto 135**; antes, en el 156. Con esto, la opción B ya casi no ahorraría tiempo
> al medio. El rápido pasa de 16 minutos a 7 en ese tramo, y el lento de 40 a 12. Detalle en [PruebasDeRitmo.md](PruebasDeRitmo.md#con-los-cuervos-por-toda-la-calle).
>
> Lo de abajo es la propuesta original.

Con menos del 10 % vivo, los cuervos dejan de mirar solo delante de ti y cazan por toda la calle, empezando por los que están
más solos.

- **A favor:** los cuervos ya se pensaron para esto. Se ve en el cielo y da la sensación de que la ciudad ya es tuya.
- **En contra:** hay que haberlos comprado. En las tres partidas los tenían antes del 95 %, pero una persona puede no tenerlos.
- **Efecto (*cuenta*):** del 95 al 99 % el medio pasaría de 21 minutos a unos 9.
- **Trabajo:** medio.

### ⭐ B. Al 99 %, la ciudad cae sola

Cuando quedan 500, suenan las campanas y los últimos se desploman a la vez por toda la calle. Entonces empieza el final que ya
existe.

- **A favor:** es lo más barato y funciona siempre, con cuervos o sin ellos. Nadie se queda buscando al último.
- **En contra:** no matas tú al último. Hay que presentarlo como un premio, no como un corte.
- **Efecto (*medido*):** quita al menos 15 minutos al medio, 17 al lento y 4 al rápido. Al 98 % serían 21, 26 y 6.
- **Trabajo:** pequeño la regla, medio dejarlo bonito.

### C. La última hora

Al 90 % suenan las campanas y los que quedan corren a juntarse en la fuente. Última matanza grande y fin.

- **A favor:** es la más espectacular. El juego acaba en su mejor momento y no en el peor.
- **En contra:** la calle mide 800 metros: hay que hacer que 5.000 personas lleguen sin atascarse. Usa el arrastre del imán, que
  hay que arreglar antes.
- **Trabajo:** grande.

### D. La Muerte pesa más cuando queda poca gente

Con la ciudad vacía aparece el aura alrededor de ti y va creciendo: basta con acercarse. El rayo del báculo también salta más
lejos.

- **A favor:** sigues matando tú, no los cuervos. El aura ya está hecha.
- **En contra:** hay que ir andando hasta cada uno, y andar es justo lo que aburre.
- **Trabajo:** pequeño.

### E. Señalar a los últimos

Un haz de luz sobre el grupo más cercano, como el de La Lista.

- **A favor:** es barato. Una persona no sabe dónde quedan, así que lo va a notar más de lo que dice el bot.
- **En contra:** no acorta nada por sí solo. El bot no puede medirlo, porque ya sabe dónde están.
- **Trabajo:** pequeño.

**Mi elección: A + B.** Los cuervos hacen que la bajada se vea bien y el 99 % evita la búsqueda del último. El medio acabaría
hacia el **minuto 130** (*cuenta*). La C me parece la mejor a la larga; la dejaría para cuando el resto esté fino.

---

## 2. La guadaña se queda corta

**El dato (*medido*).** Mata 3,5 por segundo. El báculo, por el mismo precio, 17,6.

**De dónde viene**, mirando cómo está hecha:

- Cada tajo mata como mucho a **5**, aunque tengas a 15 delante.
- «Brazo largo» llega más lejos, pero el tope sigue siendo 5.
- «Eco de la guadaña» cuesta 80.000 y solo repite el golpe en un círculo de **1,5 metros**, más pequeño que el propio tajo.

### ⭐ A. Subir el tope y arreglar el eco

Tope de 8, y 2 más por cada nivel de «Brazo largo» (16 al máximo). El eco repite el tajo entero, no un circulito.

- **A favor:** son números. «Brazo largo» y el eco pasan a valer lo que cuestan.
- **En contra:** más cuerpos cortados a la vez. Conviene mirar los FPS.
- **Efecto (*cuenta*):** entre 5 y 8 por segundo, más el eco. Por delante no caben siempre 16 personas.
- **Trabajo:** pequeño.

### B. Sin tope

El tajo se lleva a todos los que alcanza.

- **A favor:** se entiende solo. Es lo que uno espera de la guadaña de la Muerte.
- **En contra:** al principio, con la calle llena, puede ser demasiado. Más difícil de equilibrar.
- **Trabajo:** pequeño.

### C. El búmeran viene con la guadaña

Al comprarla ya puedes lanzarla con Q.

- **A favor:** estrenar la guadaña pasa a ser un momentazo. Ya está hecho.
- **En contra:** gasta aquí la mejor carta para el problema 3.
- **Trabajo:** pequeño.

### D. Que dé más almas en vez de matar más

Cada muerto con la guadaña vale el doble.

- **A favor:** no compite con el báculo, tiene su propio papel: con uno limpias y con la otra te haces rico.
- **En contra:** sigue sintiéndose floja en la mano, que es lo que decepciona. Acelera toda la economía.
- **Trabajo:** pequeño.

**Mi elección: A.** Si al jugarla todavía sabe a poco, B.

**Decidido y hecho (23 de diciembre): la B, sin tope.** *Medido* en 15 tajos donde más gente hay, sin «Brazo largo»: unos
**20 muertos por tajo**, y antes 5. Queda pendiente:

- **El eco ya no hace nada.** Mataba a 5 más por tajo y ahora a 0: golpea donde el tajo ya se los ha llevado a todos. Cuesta
  80.000, así que hay que darle otra cosa.
- **Los tirones.** Con tajos sin tope cada 0,4 segundos (más seguidos que los de verdad), en el editor se pasa de 25 a 55 ms por
  fotograma, con picos de 212. Falta medirlo al ritmo real y compararlo con el tope de 5.
- **Los precios.** Hay que repetir las partidas del bot: la guadaña llega mucho más fuerte por las mismas 6.500 almas.

---

## 3. Mucho rato sin arma nueva

**El dato (*medido*).** Del báculo a la siguiente arma pasan 51 minutos en el medio, 42 en el rápido y 86 en el lento.

### ⭐ A. La guadaña búmeran en medio

Detrás de la guadaña, por unas 45.000 almas.

- **A favor:** está hecha y le da un final a la rama de cuerpo a cuerpo, que hoy se acaba en el rango 3.
- **En contra:** rompe la regla de «mismo rango, mismo precio».
- **Efecto (*cuenta*):** al medio le caería hacia el minuto 65.
- **Trabajo:** pequeño.

### B. Bajar los cuervos

De 160.000 a unas 60.000.

- **A favor:** un solo número. Además, más gente tendría cuervos para el final.
- **En contra:** la minigun se queda sola al fondo, y el árbol se completa antes: habría que subir otra cosa.
- **Trabajo:** pequeño.

### C. La Marca de la muerte como mejora grande

**Hecho el 24 de diciembre, de otra forma:** es uno de los [tres pactos](HojaDeRuta.md), con tres niveles, y los infectados no infectan.

Una compra única de unas 45.000, en magia: tus muertos contagian a los de al lado.

- **A favor:** cambia de verdad cómo se juega la mitad de la partida, y recupera la idea original del juego.
- **En contra:** mata mucho y sola. Puede adelantar toda la partida, así que hay que volver a medir los precios.
- **Trabajo:** pequeño ponerla, medio equilibrarla.

### D. Que los últimos niveles se vean

El último nivel de cada mejora cambia algo a la vista: la metralleta con dos tambores, el charco con manos que salen del suelo.

- **A favor:** llena el hueco sin tocar la economía.
- **En contra:** es trabajo de arte para cada arma.
- **Trabajo:** grande.

**Mi elección: A**, y probar la **C** después. Son las dos que cambian cómo se juega.

---

## 4. El principio del lento

**El dato (*medido*).** Hasta el minuto 9 solo tiene la mano. En 40 minutos mata a 1.300. Pero en el minuto 22 ya había ganado
almas para las tres armas de rango 2, y la segunda no la compra hasta el 36: **las gasta en otras cosas**. O sea, bajar precios
ayuda, pero la otra mitad del problema es que no sabe qué comprar.

### ⭐ A. Primeras armas más baratas

Rango 1 de 90 a 50 almas, y rango 2 de 800 a 500.

- **A favor:** unos pocos números, y casi no cambia el total del árbol.
- **En contra:** al rápido le caen todavía más juntas.
- **Trabajo:** pequeño.

### ⭐ B. Que el árbol recomiende

La siguiente arma que te conviene late o lleva una marca, y dice cuánto falta para tenerla.

- **A favor:** ataca la causa. Sirve para toda la partida.
- **En contra:** si se nota mucho, parece que el juego juega por ti. Con un brillo suave basta.
- **Trabajo:** medio.

### C. Empezar con un arma

Eliges una de las tres de rango 1 gratis.

- **A favor:** en el minuto 0 ya estás matando con algo tuyo.
- **En contra:** se pierde la ilusión de la primera compra.
- **Trabajo:** medio, por la elección.

### D. Las primeras muertes valen doble

Los 1.000 primeros muertos dan el doble de almas.

- **A favor:** ayuda sobre todo a quien mata poco: el rápido pasa de 1.000 en 11 minutos y el lento, en 31.
- **En contra:** al acabarse, se nota un bajón si no se explica.
- **Trabajo:** pequeño.

**Mi elección: A + B.** En la hoja de ruta ya hay una tarea para esto, la T18, «Primeros minutos guiados».

---

## 5. Las armas caen a la vez

**El dato (*medido*).** El medio compra metralleta y charco con un minuto de diferencia, y lanzagranadas y báculo con dos.

- ⭐ **A. La segunda cuesta 1,5 veces y la tercera 2.** Sigues eligiendo por cuál empezar. Hay que explicarlo en el árbol para
  que no parezca un error. *Trabajo: pequeño la regla, medio explicarla.*
- **B. Un precio fijo distinto para cada una**, por ejemplo 5.000, 6.500 y 8.000. Más claro, pero todo el mundo hará el mismo
  camino. *Trabajo: pequeño.*
- **C. Pedir una mejora antes de la siguiente arma.** Para el báculo, dos niveles de «Mancha que crece». Obliga a disfrutar un
  arma antes de la otra, pero puede sentirse como un peaje. *Trabajo: pequeño.*
- **D. Dejarlo.** Es el problema más leve de todos, y tener dos juguetes nuevos a la vez también gusta.

**Mi elección: A, pero la última de la lista.** Si se abaratan las primeras armas (problema 4), esto gana importancia.

---

## 6. Las armas del principio se quedan viejas

**El dato (*medido*).** Desde el minuto 50 el cuchillo, la motosierra y la pistola matan entre 5 y 10 veces menos que el báculo.

- ⭐ **A. Cada arma nueva mejora las anteriores de su rama.** Con la guadaña, la motosierra corta a dos por clic; con el
  lanzagranadas, la pistola atraviesa a uno más. Es lo que ya hace «Plomo maldito», que subió la metralleta del rápido de unos 6
  a 14 por segundo. *Trabajo: medio.*
- **B. Que den más almas.** Matar de cerca es más lento, pero vale más. Le da sentido al riesgo; hay que vigilar que no sea
  obligatorio. *Trabajo: medio.*
- **C. Volver a encender La Lista** con encargos de arma: «20 con la motosierra en un minuto», y un buen premio. Da variedad a
  toda la partida, no solo a esto. Pero la quitasteis por algo, y habría que hablarlo. *Trabajo: medio.*
- **D. Dejarlo.** Son del principio y ya está. Muchos juegos lo hacen así.

**Mi elección: A**, y hablar la **C**, porque también animaría la parte larga del medio.

---

## 7. La memoria de la gráfica

**El dato.** Se cerró una vez, con 38.000 muertos. No se sabe si fue la fuga que Mikel ya arregló o los cuerpos cortados, que se
quedan para siempre (10.500 en una partida del medio, 15.300 en una del rápido).

**Lo primero es medirlo:** una partida entera del rápido, con el código de ahora, dibujando la calle y sin quitar cuerpos. Si la
memoria aguanta, no hay que hacer nada. Si no:

- ⭐ **A. Los viejos se deshacen en tinta.** Pasados 1.000, los más antiguos y lejanos se hunden en un charco negro. Pega con el
  juego, porque la sangre ya acaba volviéndose tinta, y si te pilla mirando queda bien. *Trabajo: medio.*
- **B. Cambiarlos por cuerpos enteros tumbados.** No se pierde ningún muerto, pero si estás delante se ve que un partido vuelve a
  estar entero. *Trabajo: medio.*
- **C. Quitarlos cuando no miras.** Lo más sencillo. Al volver, faltan. *Trabajo: pequeño.*
- **D. Una opción en los ajustes:** 500, 1.000 o todos los cuerpos. Sirve para ordenadores flojos y se suma a cualquiera de las
  otras. *Trabajo: pequeño.*

**Mi elección: A + D**, solo si al medirlo hace falta. Esta es la que mejor puede llevar Mikel. Cambia lo que puse en el informe,
donde prefería la B.

---

## Cómo se pisan unas con otras

- **2 y 3:** el búmeran solo se puede gastar una vez. O viene con la guadaña o llena el hueco.
- **4 y 5:** abaratar el principio junta más las armas. Si se hace la 4, la 5 importa más.
- **3C y los precios:** la Marca mata sola. Si entra, hay que volver a ajustar todo el árbol.
- **1C y el imán:** las dos necesitan que la gente vuelva a obedecer al arrastre.
- **Todo:** con cada cambio el bot repite partida. Los precios de ahora valen para el árbol de ahora.

## Orden que propongo

1. **Medir la memoria** (7). Decide si hay que correr o no.
2. **Guadaña, búmeran y primeras armas** (2A, 3A, 4A). Y el bot otra vez con los tres jugadores.
3. **El final** (1A y 1B). Otra vuelta del bot y ajuste de precios.
4. **El árbol que recomienda y los precios que suben** (4B, 5A).
5. **Lo demás**, cuando lo hayáis jugado vosotros: 6A, la Marca y La última hora.

## Lo que hay que preguntarle a Mikel

1. ¿Te gusta que la ciudad caiga sola al 99 %, o quieres que el jugador mate al último?
2. ~~¿Guadaña con tope de 16, o sin tope?~~ Sin tope. ¿Y qué hace ahora el eco?
3. ¿El búmeran llena el hueco o viene con la guadaña?
4. ¿La Marca de la muerte se quedó fuera del árbol nuevo a propósito?
5. ¿Volvemos a encender La Lista, o se queda fuera?
6. ¿Puedes mirar tú la memoria y el arrastre del imán?
