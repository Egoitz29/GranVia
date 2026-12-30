# Gran Vía: eres la Muerte — hoja de ruta

Juego incremental en primera persona: eres la Muerte y recorres una Gran Vía llena de gente.
Cada persona que siegas te da **almas**; con ellas mejoras tus poderes hasta que la muerte
se propaga sola por la multitud. Cuanto más avanzas, más se apaga la ciudad: menos luz,
menos ruido, menos gente. El juego termina cuando no queda nadie.

Tono: estilizado. La gente cae, se apaga y se desvanece. Se empieza de día y la ciudad se va
volviendo tenebrosa con cada muerte. La sangre está en prueba (T12): se decide si se queda
tras verla en el juego.

Cada tarea es pequeña y se puede probar en Play antes de pasar a la siguiente.

---

## Fase 0 — Base jugable

- [x] **T1. Vivos y muertos en la simulación.** Componente de estado por peatón. Un muerto se
  detiene, cae o se apaga, se desvanece y desaparece; ya no reaparece en otra ruta. Contador
  de vivos / total. *Prueba:* una tecla de depuración mata a 100 al azar y el contador baja.
- [x] **T2. Jugador en primera persona.** Caminar por la calle siguiendo el relieve (WASD + ratón),
  con la cámara libre actual disponible como modo de depuración.
- [x] **T3. Segar.** Clic izquierdo sobre un peatón: muere solo él. Recarga entre golpes y un
  efecto visual sencillo. La siega en radio ya está programada (`ScytheAttack.Radius` > 0) y
  llega como mejora en T6. *Prueba:* cae el peatón al que apuntas; fallar no gasta la recarga.

## Fase 1 — Bucle incremental

- [x] **T4. Almas y HUD.** Cada muerte da almas. Interfaz con almas, vivos y % de ciudad apagada.
- [x] **T5. Datos de mejoras.** ScriptableObject con cada mejora: coste, crecimiento del coste,
  efecto por nivel y requisitos. Estado de progreso separado de los datos.
- [x] **T6. Árbol de mejoras (Tab).** Primeras mejoras: radio de siega (de un solo
  peatón a matar en área; la primera compra da unos 1,5 m y sube por niveles), recarga, almas por muerte,
  golpe crítico (doble de radio, 2 m como mínimo), mantener pulsado para segar.
- [x] **T6b. La mano de la Muerte.** Brazo en primera persona hecho en Blender (mano huesuda y
  manga oscura, rig de brazo y dedos) con animaciones de reposo, andar y "tocar con el dedo",
  generado por script (Tools/Blender/create_death_arm.py), exportado en FBX y animado en Unity. Matar pasa a ser tocar de verdad: hay que
  acercarse (~2,5 m) y el peatón muere cuando el dedo llega (evento en la animación), no al
  hacer clic. Las mejoras de radio matan alrededor del que tocas. Se dibuja aparte de la escena
  (capa propia) para que no atraviese paredes ni gente. *Prueba:* al hacer clic cerca de alguien
  la mano se estira, le toca y cae.
- [x] **T6c. Árbol de la Muerte (árbol de habilidades 2.0).** Árbol de mejoras rehecho para que
  impresione, con Unharvest como referencia de ritmo y claridad (sin copiar su arte ni sus nombres).
  - **Aspecto:** al pulsar Tab la calle se desenfoca y oscurece y la mano de la Muerte baja hasta salir
    de la vista. Lo hace `TreeBackdrop`, un volumen URP propio con desenfoque gaussiano y menos exposición
    y saturación, con prioridad 80, por encima de `CityAtmosphere`, que es 50.
  - **El árbol:**
    - Un «rosetón» de cinco ramas alrededor de una calavera con ojos de brasa.
    - Nodos pequeños de hueso con iconos de tinta dibujados por código, sin assets (guadaña, fantasma,
      fauces, tajo, campana…). Las piedras angulares son rombos más grandes con marco dorado.
    - Líneas como venas de tinta: las compradas brillan y por ellas corre un pulso lento. Al pasar el
      ratón por un nodo se iluminan sus conexiones.
    - El nivel va en números romanos bajo cada nodo (no en las mejoras de un solo nivel).
    - Al fondo, anillos ocultistas tenues y ceniza flotando.
  - **Niebla:** se ve lo comprado y lo que cuelga de ello; un paso más allá, un «?»; el resto, oculto.
  - **Ficha al pasar el ratón:** un pergamino con:
    - el nombre, el nivel en números romanos y la rama (o «mejora única»);
    - la descripción y el valor actual → el siguiente;
    - el coste con el icono de alma, en rojo y con «te faltan N» si no llega;
    - los requisitos que faltan y una frase de ambiente; al acabar, «Ya es tuya» o «Nivel máximo».

    Sobre la calavera: un resumen de todos tus poderes.
  - **Comprar:** con un clic; si mantienes pulsado, compras varias seguidas, cada vez más deprisa.
    - El nodo salta, con un brillo de su color, ondas, salpicadura de tinta y un «−coste» que sube.
    - Las almas pagadas vuelan del contador al nodo y, al llegar, lo encienden.
    - Suena una campanada que sube de tono con el nivel. En las piedras angulares es más grave, la
      pantalla destella y el árbol se sacude.
    - La tinta corre por las líneas y descubre los nodos nuevos con un pequeño estallido.
    - Si no llega, el nodo tiembla y suena sordo (también al mantener pulsado).
  - **Abrir:** la calavera aparece primero y lo demás brota rama a rama. Lo que se descubrió con el
    menú cerrado se revela al abrir; si es mucho (una partida cargada), sin ondas ni sonido.
  - **Cámara:** arrastrar para moverse, rueda para zoom hacia el cursor, C para centrar y botón X para
    cerrar. Mientras no la muevas, se encuadra sola: al abrir y cuando el árbol crece fuera de la
    pantalla (al soltar el ratón, para no quitarte el nodo de debajo).
  - **El árbol de ahora (28 de diciembre de 2026):** el de cuatro ramas que se probó en el Laboratorio: cuerpo a cuerpo, a distancia, magia
    y jugador. 30 mejoras, 6 de ellas piedras angulares. Sus datos están en `ScriptableObjects/UpgradesLab` y la lista de la partida, en
    `Resources/UpgradeCatalog`. El Laboratorio tiene su propia lista (`UpgradeCatalogLab`) con las mismas mejoras: cambiar un precio
    cambia los dos; para probar una mejora nueva, se añade solo a la del Laboratorio.
    - Ya no se compran: granadas de mano, imán de almas, aura, Diezmo y las mejoras sueltas de la sombra. Su código
      y sus datos (`ScriptableObjects/Upgrades`) siguen en el proyecto.
    - **Siega continua** (250 almas, encima de la calavera, sin requisitos): mantener el clic ataca sin parar con la mano, el cuchillo, la motosierra,
      la guadaña, la pistola y el báculo. Sin ella, un ataque por clic. La motosierra da los mismos tajos manteniendo que clicando y se
      calienta siempre al mismo paso (10 s seguidos hasta sobrecalentarse), mate o no.
    - Las partidas del árbol de antes recuperan todas las almas ganadas y empiezan el árbol a cero (`SaveGame`, campo `tree`).
  - **Ramas y posiciones del árbol de antes** (unidades del árbol: calavera en 0,0; la y sube; * = mejora nueva;
    ★ = piedra angular):
    - **Siega** (arriba):
      - Guadaña ancha (−0,55, 1,23)
      - Filo rápido (0,55, 1,23)
      - Golpe certero (−0,94, 2,08)
      - Siega continua (0,94, 2,08)
      - Tajo devastador* (−0,6, 2,93)
      - ★Guadaña errante* (0,5, 3,27)
    - **Sombra** (arriba a la izquierda; nace de Golpe certero):
      - Sombra errante (−2,15, 2,13)
      - Sombra voraz (−3,25, 1,74)
      - Sombra presta (−2,8, 2,89)
      - Sombra hambrienta* (−4,35, 2,08)
      - ★Noche cerrada* (−3,96, 3,06)
    - **Marca** (derecha):
      - Marca de la muerte (1,54, 0,38)
      - Aliento helado (2,59, 0,89)
      - Mal fulminante (2,59, −0,13)
      - Plaga (3,63, 0,38): pide Aliento helado II y Mal fulminante II.
      - ★Peste negra* (4,79, 0,38)
    - **Cosecha** (abajo):
      - Cosecha (0, −1,28)
      - Avaricia* (1,05, −2)
      - ★Diezmo* (1,93, −2,72)
    - **Aura** (abajo a la izquierda; nace de Cosecha):
      - Aura sombría (−1,1, −1,74)
      - Paso de la Muerte (−2,26, −1,49)
      - Zancada* (−1,49, −2,59)
      - Aura voraz* (−3,25, −2)
      - ★Silencio sepulcral* (−2,7, −2,89)
  - **Efectos de las mejoras nuevas:**
    - Tajo devastador: el radio de los críticos pasa de ×2 a ×5.
    - ★Guadaña errante: con la guadaña en la mano, Q la lanza como un búmeran; corta a la ida y a la vuelta. Tres niveles: cada uno, 4 m más de alcance y un 15 % más grande.
    - ★Oleada negra (pide la Bandada de la Muerte; 20.000 almas el primer nivel): con cualquier
      arma, X lanza la bandada entera hacia donde miras y mata a quien cruza. Tres niveles: de 25 m × 6 m de
      ancho a 45 m × 10 m. Los cuervos tardan 1,5–2,7 s en llegar desde el corro. Recarga: 12 s.
      «Mancha que crece» la ensancha y «Sin aliento» acorta la recarga. Es la evolución del Charco de sombra: al
      comprarla, el clic derecho deja de lanzarlo. Script: `CityLife.Charge.cs`; en las capturas, `oleada`.
    - **Bandada de la Muerte**: pide el Charco de sombra y no lo quita. Seis niveles: el primero (60.000 almas) la desbloquea con 45 cuervos y cada
      uno de los otros cinco (15.000 almas, ×1,5 por nivel) trae 30 más, hasta 195. El
      ritmo de caza sube igual, hasta ×4,3. Los cuervos van a por la presa que más puntúa: 6 × soledad + 1 × cercanía al jugador. Los pesos
      están en `PreyScoring` (`CrowdPreyFinder.cs`) y se pueden mover en el panel del laboratorio.
    - **Conjuros** (fuera del árbol desde el 29 de diciembre; a quien los tenía se le devuelven sus almas): con cualquier arma, cada uno con su tecla. Script: `Abilities/DeathAbilities.cs`.
      «Sin aliento» les acorta la recarga y «Mancha que crece» amplía los dos primeros.
      - Hálito helado (inicio), C: un soplo de 9 m hacia delante que se lleva a 6 personas, +3 por nivel. Cinco niveles. Recarga: 9 s.
      - Danza macabra (media partida), V: quienes estén donde apuntas (5 m, +1 por nivel) bailan 3 s y caen con la última campanada. Cuatro niveles. Recarga: 24 s.
      - ★Hora final (final de la partida), Z: una onda sale de tus pies y mata a todos los que alcanza (16 m, +4 por nivel). Tres niveles. Recarga: 75 s.
    - **Teclas de las habilidades:** clic derecho, sombra; G, granada; C, hálito; V, danza; X, oleada; Z, hora final; Q, guadaña errante
      (la única que pide arma: su ficha solo sale con la guadaña en la mano). Todas en la columna de abajo a la izquierda (`Abilities/AbilityHud.cs`).
    - Sombra hambrienta: la sombra siega un 15 % más rápido por nivel.
    - ★Noche cerrada: la sombra dura el doble.
    - ★Peste negra: la marca llega ×1,5 más lejos.
    - Avaricia: ×1,25 almas por nivel.
    - ★Diezmo: ×2 almas.
    - Zancada: +8 % de velocidad al andar por nivel.
    - Aura voraz: +1 víctima por pulso.
    - ★Silencio sepulcral: el aura tiene ×1,6 de radio.

    Las piedras angulares tienen un solo nivel y son caras (2.000–5.000 almas). Stats nuevos, al
    final de `UpgradeStat`: CritPower, ShadowKillInterval, AuraVictims y MoveSpeed. La
    mano no da para más alcance (`DeathArmView.maxStretch` = 2,4 m), así que no hay mejora de alcance.
  - **Datos:** `UpgradeDefinition` gana una posición libre (Vector2), la rama, la marca de piedra
    angular, un icono (enum de glifos) y la frase de ambiente. Los id no cambian, así que las
    partidas guardadas siguen valiendo.
  - **Técnica:**
    - OnGUI dibuja con GL en un solo lote (`TreeBatch`). Usa un atlas de 1024² generado por código
      (`TreeAtlasPainter`, `TreeGlyphs`) y alfa premultiplicado para mezclar brillos aditivos y normales
      (shader `GranVia/UI/TreeQuad`).
    - Los textos usan una fuente serif del sistema (Palatino o Georgia).
    - Los sonidos se generan por código (`TreeAudio`).
    - El panel de depuración de mejoras se oculta mientras el árbol está abierto.
  - **Capturas automáticas** (para revisar la interfaz sin jugar a mano):
    - Se escribe un guion en `Temp/GranViaCapture/request.txt`. `DevCaptureBridge` (editor) entra en
      Play y `DevCapture` lo ejecuta y deja las PNG en esa carpeta, sin tocar la partida guardada.
    - Órdenes: `souls N`, `levels id=nivel…`, `all N`, `kill N`, `open`, `close`, `wait S`,
      `hover id|root|none`, `buy id`, `point X Y`, `view X Y ZOOM`, `fit`, `shot nombre` y
      `resolucion ANCHO ALTO`. La vista Game vuelve a su tamaño al acabar.
    - Funciona con el editor en segundo plano. Los errores de la partida quedan en `errors.txt`.

- [x] **T6d. La Lista (bucle de objetivos).** Siempre hay algo concreto que hacer, además de segar.
  - Un encargo detrás de otro, en una tarjeta de pergamino arriba a la derecha con su reloj de arena:
    - **Nombre:** alguien con nombre y apellidos, señalado con un haz de luz, al que llegar a tiempo;
    - **Siega:** tantos en 20 s, según las muertes por segundo que se llevan;
    - **Lugar:** tantos junto a la fuente, un quiosco, la boca del metro, una parada…;
    - **Contagio:** que caigan tantos infectados por la marca (solo si se está infectando a gente).
  - **Premio:** almas en proporción a lo que se gana en ese momento, más por cada encargo seguido. Fallar
    solo corta la racha.
  - Con el árbol abierto, el reloj de arena se para. Los encargos cumplidos se guardan con la partida.
  - Scripts: `DeathList.cs` y `StreetSounds.cs` (campana, papel y sello por código).
    El multiplicador es `SoulBank.Multiplier`. Las cantidades están sin afinar con partidas reales (T17).

## Fase 2 — La muerte se propaga (el corazón del juego)

- [x] **Los pactos.** Una mejora que refuerza a la vez todas las armas de su rama (la de cuerpo a cuerpo ya no tiene). Tres niveles cada una;
  basta con tener la segunda arma de la rama.
  - **Filo espectral** (cuerpo a cuerpo): quitado el 28 de diciembre. A cambio, cada tajo de la motosierra corta de serie a todos
    los que haya delante a su alcance (2,8 m, 40° a cada lado), sin tope.
  - **Plomo maldito** (a distancia): cada bala estalla a 0,9, 1,3 o 1,7 m, y cada granada suelta 1, 2 o 3 más pequeñas, que ya
    no sueltan otras. En las capturas, `balas ATRAVESAR NIVEL`.
  - **Marca de la muerte** (magia): quien muere por la magia infecta a cada vecino a menos de 2 m con un 12, 21 o 30 %.
    **Un infectado no infecta a nadie**: no hay cadenas.
- [x] **T7. Marca de la muerte (contagio).** Quien muere por la magia puede marcar a los que tiene cerca
  (se compara cada vivo con los muertos nuevos del frame, que son pocos). Los marcados caen en ese mismo instante, sin
  contagiar a nadie más. Si `contagionDelay` no es 0 (`CrowdSimulationConfig`), antes andan grises ese tiempo.
- [x] **T8. Mejoras del contagio.** Probabilidad, radio y tiempo hasta caer. Las cadenas se han quitado, y la rama
  antigua (Aliento helado, Mal fulminante, Plaga) no está en ningún árbol: solo queda la Marca, como pacto.
- [ ] **T8b. Mirar la demo de Unharvest (referencia).** Cuando esté instalada, abrirla y fijarse
  en el árbol de mejoras, el HUD, los menús y el ritmo de los primeros minutos. Apuntar aquí lo
  que nos sirva (y lo que no) antes de seguir con T9–T10 y con el balance de T17. Solo como
  referencia de diseño: nada de copiar su arte, nombres ni contenido.
- [x] **T9. Aura al caminar.** La gente muere sola a tu paso (mejorable en radio y ritmo).
  Mejoras «Aura sombría» y «Paso de la Muerte», bajo «Cosecha». Script: `DeathAura.cs`.
- [x] **T10. Poder lanzable.** Algo que envías a otra zona y siega por su cuenta durante unos
  segundos. Hecho como una sombra (clic derecho): nube oscura que siega dentro de su anillo.
  Mejoras «Sombra errante» (desbloquea y alarga), «Sombra voraz» (radio) y «Sombra presta»
  (recarga). Script: `ShadowPower.cs`. Se puede cambiar el aspecto (cuervos, campanadas…) más adelante.

## Fase 3 — La ciudad se apaga

- [x] **T11. Del día a la tiniebla.** La partida empieza a pleno día y, cuantas más muertes,
  más tenebrosa y oscura se vuelve la calle, hasta la noche total cuando no queda nadie. Una
  curva (por % de ciudad apagada, ya calculado en el HUD) mueve el sol hacia el ocaso y luego lo
  apaga, oscurece el cielo y la luz ambiental, sube una niebla fría, quita saturación y tiñe la
  imagen (post-procesado), y baja el sonido de la calle. Con hitos marcados (p. ej. 25 %, 50 %,
  75 %) para que se note el paso y no sea un cambio imperceptible.
  *Prueba:* con la tecla K de depuración se ve pasar del día a la noche en pocos minutos.
  Hecho en `CityAtmosphere.cs` (sin sonido todavía: no hay audio hasta la T16). En el Inspector,
  `previewDarkness` fuerza un punto de la curva para ajustarla.
- [x] **T12. Sangre (en prueba).** Cada muerte deja una mancha de sangre en el suelo donde cae
  el cuerpo (y una salpicadura breve al segar). Con miles de muertos: manchas dibujadas por GPU en
  bloque (instanciadas, no un objeto por mancha), con un máximo y las más viejas desapareciendo,
  para no tocar los FPS. Interruptor para activarla o quitarla y decidir tras probarla si encaja
  con el tono. *Prueba:* tras una siega en área queda el suelo manchado y los FPS no bajan.
  Hecho: `CrowdBloodEventSystem` (Burst) avisa de cada muerte y `BloodStains` dibuja hasta 20.000
  manchas en una llamada (shader procedural `Resources/Blood/BloodStain.shader`) y salpica cerca de
  la cámara. Se quita y se pone en los ajustes (tecla B en las versiones de prueba).
  Rehecha en low poly: rojo vivo y plano, gotas facetadas (`BloodDrop.shader`) que dejan su manchita donde caen y
  charcos de picos rectos que se juntan; aguantan rojos casi dos minutos y luego se vuelven tinta. Falta decidir si
  se queda, darle una forma a cada arma y manchar a la gente, la guadaña y la mano.
- [x] **T13. Reacción de la gente (opcional).** Pánico o huida cerca de la Muerte o de los caídos.
  Quien ve caer a alguien a menos de 6 m huye corriendo; cerca de la Muerte (3 m) solo se apartan
  un poco, para que se pueda seguir tocando. `AgentFearSystem.cs`; se ajusta o se apaga en
  `CrowdSimulationConfig` (apartado «Miedo»). Desactivado: la gente ya no huye (`fearEnabled`).
- [x] **T13b. Recoger el alma (que sea un «wow»).** Que cada alma se sienta como una recompensa
  muy satisfactoria. Al morir alguien, su alma sale del cuerpo como una luz brillante que flota un
  instante y vuela en curva hacia la mano de la Muerte (o hacia el contador del HUD). Al llegar:
  - un destello en la mano y el número de almas da un pequeño salto;
  - un sonido cristalino que sube de tono si recoges varias seguidas (racha);
  - un leve pulso en la pantalla.

  Con muchas a la vez (siegas en área, contagio) se juntan en un chorro de luces, sin perder FPS:
  partículas en bloque y un máximo por frame, y las lejanas van directas al contador. Muy pulido:
  curvas suaves, estelas y brillo (bloom). *Prueba:* matar a uno y a cien y que las dos cosas den
  gusto.
  Hecho en `SoulCollectFx.cs`: luz con estela que sube en espiral y vuela a la palma, mano que
  brilla, chispas, nota cristalina pentatónica que sube con la racha, pulso en los bordes y salto
  del contador. Hasta 150 almas volando; el resto (y las de más de 60 m) se suman directamente.
  Ahora es tinta negra y entra por la cadera, por debajo de la vista: en la mano pasaba por delante de la cara.
  Sale un hilo fino que sube en arco hacia un lado, se dobla y cae por la esquina de abajo; el centro de la
  pantalla queda libre y los bordes ya no se oscurecen.
- [x] **T14d. El arsenal.** Guadaña, pistola, metralleta y granadas en primera persona.
  - Modelos propios por código: `Tools/Blender/create_arsenal.py` → `Resources/Arsenal/Arsenal.fbx`.
    Regenerar: `blender --background --factory-startup --python Tools/Blender/create_arsenal.py -- C:/GranVia`.
  - Segunda vuelta de detalle: huesos con cóndilos y carpo, manga con pliegues y jirones, calavera esculpida por
    distancia (`skull_distance`), grabados, tornillos, runas, cadena y vértebras en la guadaña.
  - `WeaponSurface.shader` pinta acero, latón, madera, hueso, tela y cuero sin texturas. Lee de cada vértice la veta
    en metros (UV0 y UV1), el canto que se gasta (color R) y la luz del rincón (color G, `bake_light`).
    Los colores y el desgaste de cada material están en `WeaponSurface.cs`.
  - Con los modelos nuevos a 1920×1080 en el editor: 121 FPS con la mano, 108 con la metralleta, 98 disparando.
  - Teclas: 1 mano o guadaña, 2 pistola, 3 metralleta (o la rueda), R recargar, G granada.
  - La guadaña sustituye a la mano con la primera mejora de radio; hoja y runas crecen con ella.
  - Los impactos se aplican al muñeco: la bala empuja la parte donde entra, el tajo arrastra hacia un lado y la
    explosión lanza hacia fuera. También mueven a los que ya estaban en el suelo (`CrowdCommands.KillWithImpact`,
    `KillInArc`, `KillInBlast`, `HitBody`, `BlastBodies`). Los disparos asustan a la gente (`Scare`).
  - El tajo de la guadaña parte a los muñecos por la mitad (`CrowdRagdoll.Split`): la malla se divide por los pesos en
    cadera y pecho, se suelta la articulación de la cintura y la mitad de arriba sale volando. Por dentro se ve tinta
    (`_InkInside`) y la tinta con filo violeta se abre desde el corte (`AgentCut`). Quien cae sin muñeco (lejos, o sin
    muñecos libres) no se parte. Al ceder muñecos se ceden antes los enteros. Prueba: orden `partir` de `DevCapture`.
  - Límite conocido: los muertos que no son muñeco (lejos, o por encima de 128 a la vez) no reciben empujes.
  - Rama Arsenal del árbol: 7 mejoras, la última es la piedra angular Plomo maldito (cada bala estalla).
  - Medido a 1600×900 en el editor: 116 FPS quieto, 102 con la metralleta, 98 con Plomo maldito, 86 con tres
    explosiones seguidas.
  - Pruebas: órdenes `arma`, `disparar`, `granada`, `explota`, `tajo`, `cuerpos` y `pulsar` de `DevCapture`.

- [x] **T14. Final.** Al no quedar nadie: secuencia final y resumen de la partida.
  `GameEnding.cs`: funde a negro, dos líneas y un resumen (tiempo, almas, por tu mano / por la
  marca, cadena más larga, mayor masacre en un segundo, racha de almas, mejoras y cuándo cayó
  cada cuarto). «Volver a empezar» llena la calle otra vez y amanece, sin recargar la escena;
  «Seguir paseando» deja la calle vacía y a oscuras (Intro para empezar otra).

- [x] **T14c. El peatón definitivo.** Un señor de traje azul, corbata roja y bombín, repetido 20.000 veces.
  - **Regla:** todos son iguales (mismo modelo, misma ropa); solo cambia la estatura. La opción de ropa al azar se ha eliminado.
  - **Modelo:** hecho con los guiones de `Tools/Blender/Peaton` (ver su README y los créditos CC0). Tres niveles de
    detalle (15.000, 3.600 y 490 triángulos) con una sola textura. Retirado: su menú de Unity ya no existe.
  - **Muertes:** el ragdoll usa el mismo material; el bombín sale volando y rueda suelto (`CrowdRagdoll.DropHat`).
    Los muertos pierden el color, pero se les sigue viendo la ropa.
  - **Imagen:** MSAA 4x (antes no había suavizado), hojas y barandillas con cobertura por alfa, charcos de sangre con
    sombra y reflejo, contraluz de luna en los vivos por la noche y marcador con fondo suave.
  - Medido en el editor a 1600×900: 120 FPS con todos vivos, unos 76 durante una matanza de 12.000 y 90 después.
- [ ] **T14e. Estilo low poly (en prueba).** El mismo señor del bombín, facetado y con colores planos: cabeza de patata, ojos
  saltones, bigote y manoplas; al morir, ojos en aspa. Referencia de estilo: How to Fish (diseño propio).
  - El realista y este se quitaron del juego y del editor en diciembre de 2026: la calle usa los variados (`PeatonVario`).
  - Modelo: `Tools/Blender/PeatonToon/peaton_toon.py` (usa el esqueleto y las animaciones del realista); lo aprovecha `PeatonVario`.
  - Mismos FPS que el realista en el editor a 1600×900 (unos 110 con todos vivos, unos 80 en una matanza).
  - **La mano** también: huesos gruesos de pocas caras y manga morada con ribete, en la suelta y en las que empuñan las armas.
    Modelo: `Tools/Blender/create_hands_toon.py` (mismo esqueleto, animaciones y agarres).
  - **Las armas** también: guadaña, pistola, metralleta y granada, con las mismas piezas y nombres. Modelo: `Tools/Blender/create_arsenal_toon.py`.
    Para volver a manos y armas detalladas: `WeaponSurface.LowPoly = false`.
  - **Los árboles y las jardineras** también: copas de bolas facetadas que se secan y caen de una en una según muere la ciudad (`FoliageToon.shader`).
    Modelo: `Tools/Blender/City/trees_toon.py`; después, «Gran Vía/Preparar los árboles low poly». Para volver a los detallados: desmarcar `lowPolyTrees` en `Resources/StreetKit`.
    FPS a 1600×900 en el editor, con todos vivos: 126-150 (los detallados, 145-154).
  - **El suelo y los edificios** también: baldosas grandes de color liso, pintura gruesa y charcos de bordes rectos; fachadas de colores vivos con
    menos ventanas y más grandes, marcos gordos, cristales con brillo de dibujo, ladrillos sueltos y cúpulas facetadas.
    Shaders: `Tools/Shaders/City/StreetGroundToon.body` y `FacadeToon.body` (ejecutar `mkshaders.sh`). Los colores del suelo y los tejados están en los
    materiales `StreetGroundToon` y `FacadeToon`; los de las paredes, en `CityBlocks.LowPolyWalls`.
    Para cambiar de estilo: «Gran Vía/Cambiar suelo y fachadas (low poly o realista)» (o `lowPolyStreet` en `Resources/StreetKit`).
    FPS a 1600×900 en el editor, con todos vivos: 131 de día y 116-131 de noche.
  - **El mobiliario y los monumentos** también: farolas, bancos, bolardos, papeleras, armarios eléctricos, quioscos, marquesinas, bocas de
    metro, carritos de café, terrazas, la fuente (con peces y un ángel que levanta un reloj de arena) y el jinete (con bombín y bastón).
    Modelo: `Tools/Blender/City/props_toon.py`; después, «Gran Vía/Preparar el mobiliario low poly». El color va en los vértices (`PropToon.shader`).
    Para cambiar de estilo: «Gran Vía/Cambiar mobiliario (low poly o realista)» (o `lowPolyProps` en `Resources/StreetKit`).
    152 FPS en el paseo a 1600×900 en el editor, de día y con todos vivos. Los demás sitios y la noche, sin medir enchufado (con batería
    la gráfica limita a 30); el tiempo de gráfica sale igual que con el realista.
  - **El cielo** también: nubes de bolas facetadas, sol y luna de pocos lados y estrellas en rombo, con los mismos colores según la hora.
    Shader: `Tools/Shaders/City/CitySkyToon.shader` (se copia a Assets con `mkshaders.sh`); material `SkyToon`.
    Para cambiar de estilo: «Gran Vía/Cambiar cielo (low poly o realista)» (o `lowPolySky` en `Resources/StreetKit`).
    De noche y mirando arriba, la gráfica tarda lo mismo que con el realista (medido con batería: los FPS, con el portátil enchufado, sin medir).
- [ ] **T14f. Unificación con el rediseño de Mikel (prueba en `feature/crowd-simulation`, sin merge).** Se han copiado sus archivos, de `arte/rediseno-estilo` (a9df2fe):
  - De Mikel: ciudad, cielo, luz y entorno; el HUD y el árbol; los efectos de disparo y de los poderes (tinta, humo, manchas).
  - De Egoitz: el peatón low poly y sus animaciones, la mano y las armas, la IA de la gente y las reglas de la partida.
  - El peatón low poly usa el mismo sombreado que la ciudad (`_CROWD_STYLED` en `CrowdVertexAnimation.shader`).
  - Su peatón, su mano, sus armas y sus andares (varios ritmos y huida) no se han traído.
  - La ciudad low poly de T14e se ha quitado: está en el historial y en la rama local `respaldo/antes-de-unificar`. Sus menús ya no existen.
  - Capturas: `Docs/Capturas/unificacion_dia.png` y `unificacion_ocaso.png`.
- [x] **T14b. La Gran Vía de verdad (arte de la calle).** Edificios, mobiliario, cielo y vida.
  - **Edificios:** `CityBlocks` y `BuildingGenerator` levantan por código las dos aceras (fachadas,
    balcones, cornisas, tiendas con toldo y rótulos inventados, mansardas, cúpulas), las calles laterales
    y la torre del reloj del fondo, con dos niveles de detalle.
  - **Calle:** calzada, bordillo, aceras, pasos de cebra y charcos en el shader `StreetGround`.
    `StreetDresser` coloca árboles, farolas, bancos, terrazas, quioscos, paradas, bocas de metro, la fuente
    y el monumento. La gente los esquiva (`WalkableObstacle`: cada pieza alargada, un rectángulo con su forma; nada de hacerla con
    varios círculos, que la gente se queda dentro).
  - **Luz:** `CityAtmosphere` pasa por seis momentos: día, tarde dorada, ocaso junto a la torre, hora azul,
    noche y medianoche. Las ventanas y farolas se van apagando con la gente (`CityState`, `CityLights`);
    un tercio de las farolas aguanta hasta el final.
  - **Vida** (`CityLife`): palomas que se vuelven cuervos y siguen a la Muerte, hojas que caen, chorros de
    la fuente y vapor del café.
  - **Muertes masivas:** los muertos a más de 45 m, o cuando no quedan ragdolls, caen rígidos en vez de
    esperar de pie; los cuerpos quietos se dibujan como malla fija.
  - **Para cambiarlo:** los modelos salen de `Tools/Blender/City`, los shaders de `Tools/Shaders` (editar los
    `.body` y ejecutar `mkshaders.sh`) y el menú «Gran Vía/Preparar el arte de la calle» rehace materiales,
    prefabs y `Resources/StreetKit`. Los assets descargados son CC0: ver `Art/City/CREDITOS.md`.
  - Capturas: órdenes nuevas `ojos`, `cam`, `oscuridad`, `encargo`, `titulo`, `cargada`, `reiniciar`,
    `fps`, `perfil` e `interruptor` (ver `DevCapture.cs`).

## Fase 4 — Pulido

- [x] **T15.** Guardar y cargar la partida. `SaveGame.cs`: JSON en la carpeta de datos del juego
  (almas, mejoras, muertos, dónde estaba el jugador y hacia dónde miraba, datos del resumen, sangre sí/no). Autoguardado cada 30 s, al comprar y
  al salir; F5 guarda, Shift+F9 borra. Al cargar, los muertos se restauran en silencio (repartidos
  al azar: no se guardan sus posiciones) y la luz salta a su hora. Cada mapa tiene su partida
  (`partida_<escena>.json`, ver `SaveFiles.cs`); la única de antes pasa a ser la de la Gran Vía.
- [x] **T15b.** Menú de inicio (`Menu.unity`, la primera escena del juego). `MainMenu.cs`: portada con la última ciudad
  jugada y elección de mapa (los tres abiertos), con seguir, empezar de cero y ajustes. `GameFlow.cs`: pantalla de carga,
  «Volver al menú» (en la pausa y en el final; guarda antes) y creación de lo de cada mapa. Lo que se crea solo al entrar
  en un mapa va en la lista de `GameFlow.CreateMapObjects`, no en un `RuntimeInitializeOnLoadMethod`, que solo salta al
  arrancar. Al salir de un mapa se tira el mundo de Entities y se hace otro. Con créditos; los logros, fuera por ahora.
  Detrás de la portada está la calle de verdad (`MenuBackdrop.cs`): el mapa de la última partida, como se dejó; la foto solo
  se ve mientras carga. Al entrar, la cámara vuela hasta el jugador, y «Volver al menú» en la pausa hace el camino contrario sin
  salir del mapa. Mientras, `GameInput.AtMenu` para al jugador, el reloj y el final, y no se guarda hasta haber entrado.
- [x] **T15c.** Mando en todo el juego. `Controls.cs` reparte los botones (el reparto está en su cabecera) y es donde se
  pregunta por lo que pide el jugador, sea con teclado, ratón o mando: nada de leer `Keyboard.current` por ahí suelto. Manda
  lo último que se ha tocado, y con el mando los letreros se escriben igual (`[E] armas`) pero pasan por `Controls.Hint`.
  `AimAssist.cs` frena la mira sobre quien va suelto y `Rumble.cs` vibra con lo que ya mueve la vista (`AddRecoil`,
  `AddShake`): un arma nueva vibra sin hacer nada. `ControlsPanel.cs` es la lista de teclas y botones de la pausa: lo que se
  pueda pulsar nuevo, también ahí.
- [ ] **T16.** Audio: ciudad viva, campanadas, silencio final. Hay una primera versión generada por código
  (`StreetSounds`; el murmullo, el viento, el zumbido y los lamentos de fondo se quitaron el 2026-12-28); falta oírla jugando y ajustar volúmenes.
- [ ] **T17.** Balance de la economía (curvas de coste y ritmo de la partida).
- [ ] **T18.** Primeros minutos guiados (que el comienzo no sea lento).
- [ ] **T19.** Narrativa ambiental propia: objetos y notas repartidos por la calle.
