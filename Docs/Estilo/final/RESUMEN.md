# C9 · Luz, postproceso y pasada final: resumen

Rama `arte/integracion`, etiqueta `arte-c9-hecho`. **Sin push.** Unity 6000.5.3f1. Todo lo comprobado aquí se
hizo en el editor a 1600×900 o 1920×1080, con 20.000 peatones.

Para verlo: `git switch arte/integracion` en el checkout principal, o abrir el worktree
`.claude/worktrees/arte-c9-43e272`, que ya está en esa rama. `main` está detrás de esta rama, así que la fusión con
`main` es un avance rápido. Esa fusión y el push quedan para ti.

## 1. Fusión

Rama creada desde `arte-a0-hecho`, con `arte-b1-hecho` … `arte-b8-hecho` fusionadas en orden. Hubo tres
conflictos pequeños, los tres en herramientas de depuración (`DevCapture.cs` dos veces y `EditorTaskBridge.cs`
una). Ninguno tocaba arte. El detalle está en `Docs/Estilo/integracion.md`. Compila sin errores.

## 2. Qué se cambió en C9

**Luz y postproceso**
- La luna ilumina menos: 0,3 en la hora azul y 0,42 a medianoche (antes 0,35 y 0,5). Al 90 %, las fachadas y
  la acera se lavaban de lila claro. Ahora son azul noche, y lo que brilla son las farolas, los escaparates y
  el agua.
- Las farolas usan el color exacto de la guía, `#FFB86B`.
- El resto de la luz de A0 se queda como estaba, porque casa bien en las seis etapas: mañana, tarde dorada,
  ocaso, hora azul, noche y medianoche. La guía (apartado 9) recoge ahora la tabla de las etapas.

**Cohesión**
- Copas de los árboles: el borde de tinta baja de 0,3 a 0,18. A contraluz, por la tarde, se quedaban como
  manchas negras.
- Fuente y carritos: los chorros y el vapor eran las últimas partículas blandas de antes (lo dejó pendiente
  B7). Ahora son de la familia de tinta (`InkFx`): goterones pintados de agua `#9FCFDA` y bocanadas de humo
  con sombra lila y filo de tinta parda. Se quitaron `SoftParticle.mat` y `StreetKit.softParticle`.

**Rendimiento**
- Se encontró que URP dibujaba el pase de contorno (`SRPDefaultUnlit`) de **todo** el mobiliario aunque
  `Paleta.mat` lo tiene a 0. Duplicaba las llamadas: unos 7 ms más de hilo de render. El nuevo `ContornoPases`
  (editor) lo apaga en los materiales sin contorno.
- `AgentAnimationSystem` reescribía en cada frame el clip de los 20.000 peatones. Eso obligaba a Entities
  Graphics a subirlo a la GPU entero. Ahora solo lo escribe cuando cambia.

**Limpieza**
- Borradas las 18 texturas escaneadas de `Art/City/Textures` (49 MB). Ningún material las usaba desde la
  paleta plana. Solo queda `Signs_Color.png`.
- Borrados el `Bolardo.fbx` de muestra de A0 (su script de Blender se queda como patrón) y `SoftParticle.mat`.
- `CREDITOS.md`: todo el arte es propio.
- README: versiones al día y un apartado 5, «Arte», que explica de dónde sale cada cosa, cómo comprobarla y
  cómo no perder rendimiento. La guía se pone al día en los apartados 8, 9 y 12.

**Herramientas** (DevCapture): `contar` (renderers y triángulos por malla), `ocultar TEXTO` (apaga mallas para
medir su coste) y `sitio TEXTO` (encuadra la fuente, el quiosco, el monumento…).

## 3. Rendimiento con 20.000 peatones

La comparación es con el proyecto de antes del arte nuevo (`arte-a0-hecho~1`, en un worktree aparte con su
propio editor), y las dos mediciones usan el mismo guion de DevCapture. Se tomaron 40 s después de entrar en
Play, en tres tandas de 3 s, alternando C9 y la base dos veces.

| | FPS (6 tandas) | media | hilo principal | hilo de render | GPU | triángulos |
|---|---|---|---|---|---|---|
| antes del arte nuevo | 138 · 141 · 142 · 149 · 141 · 135 | **141** | 5,9–6,4 ms | 2,5–2,6 ms | 1,8–1,9 ms | 21,7 M |
| C9 (`arte/integracion`) | 140 · 138 · 138 · 144 · 144 · 140 | **141** | 6,1–6,7 ms | 2,4–2,5 ms | **1,1 ms** | **7,6 M** |

Con todos vivos, va **igual**: la diferencia está dentro del ruido. Gasta menos GPU porque los LOD
construidos del peatón tienen menos triángulos. Durante una matanza de 12.000 (una sola medida) va **mejor**:
89 FPS frente a 66, y después 109 frente a 50.

Antes de los dos arreglos de rendimiento, C9 iba a unos 125 FPS con todos vivos, con 10,5 ms de
`DrawSRPBatcher` frente a 3,6.

## 4. Capturas (`Docs/Estilo/final/`)

Todas están hechas con DevCapture a 1920×1080, con 20.000 peatones y el arte de esta rama.

- **`recorrido_luz.jpg`**: la misma esquina en las seis horas, de la mañana (0 %) a la medianoche (100 %). Es la
  captura que mejor resume C9.
- **`luz_*`**: el recorrido de la partida.
  - `00`, `25`, `50`, `70`, `90` y `100` son el porcentaje de ciudad apagada.
  - `_ojos` es la vista del jugador, `_calle` es a pie de calle y `_aire` es la vista aérea.
- **`muerte_*`**:
  - la mano en reposo;
  - el árbol de habilidades abierto;
  - la guadaña, en reposo, en mitad del tajo y de noche;
  - el disparo de la pistola y el de la metralleta;
  - el sello PERDIDO de un encargo fallido.
- **`calle_*`**: la fuente, el carrito del café, el quiosco, el monumento, la boca del metro y la parada.
  - De día todos.
  - En la hora azul: la fuente, el carrito, el quiosco y el monumento (`_noche`).
  - A medianoche: la fuente (`_medianoche`).

Las capturas de cada tarea B siguen en `Docs/Estilo/` y `Docs/Estilo/hud/`.

## 5. Pendiente

Nada de esto rompe el juego. Son mejoras para otra tarea:

- **Mano y armas (B3)**, retoques de modelo en Blender:
  - Con el toque, la manga se acerca a la cámara y se ve como un bloque oscuro grande.
  - El índice de la pistola va por el lado del armazón, no en el gatillo.
  - Las cuencas de las calaveras salen algo dentadas.
- **Peatón (B2)**: cambiar de andar, sobre todo a la huida, es instantáneo y puede dar un pequeño salto de
  pose. De cerca, las caras son bloques de color. Es el estilo, pero se podría afinar.
- **Calle (B6)**:
  - Las rampas del paso elevado no se han visto de cerca. La multitud las tapa en todas las capturas.
  - Las nubes de día parecen pinceladas largas más que cúmulos.
- **Cielo de noche (B6)**: las nubes de borde limpio, a medianoche, se leen como un disco plano y oscuro sobre
  el horizonte (se ve en `luz_100_calle.jpg`, arriba a la izquierda). Se podría bajar la nubosidad de noche o
  romper la forma.
- **Interfaz (B8)**: sin ver todavía en pantalla:
  - el glifo de la mano;
  - el aviso de Frenesí;
  - la barra de recarga (con `pulsar R` el cargador seguía lleno);
  - el aviso de guardado;
  - el hito de la ciudad;
  - el hover de los botones del final.

  En C9 se vieron el sello PERDIDO (`muerte_encargo_perdido.jpg`) y la ayuda de la cámara libre.
- **Decisiones que conviene confirmar**:
  - Los muertos quedan como siluetas de tinta oscura (`deathTint` 0,56 de `CrowdSimulationConfig`). Se dejó
    así a propósito.
  - Los peatones que acaban de aparecer se ven tramados un momento. Es el fundido de aparición (`_Fade`), no
    un fallo de arte.
- **Restos de la plantilla de URP**: `Assets/Readme.asset` y `Assets/TutorialInfo/`. No son arte del juego y no
  se han tocado. Se pueden borrar cuando se quiera.
- Al abrir el editor, `ProjectSettings/*.asset` y `UniversalRenderPipelineGlobalSettings.asset` salen
  modificados solo por los finales de línea. No van en ningún commit.
