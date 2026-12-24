# Gran Vía: simulación de multitudes (Unity DOTS)

Prototipo de una multitud masiva de peatones (de miles a decenas de miles) caminando por una gran avenida con rampas, al estilo de la Gran Vía de Madrid en hora punta. Usa **ECS + Jobs + Burst** para simular y un sistema de dibujado propio por GPU (`CrowdRenderer`, instanciado con BatchRendererGroup). No hay GameObjects por agente.

Sobre esta base va el juego **«Gran Vía: eres la Muerte»**. Su arte es low-poly estilizado y sigue `Docs/GuiaDeEstilo.md`. El apartado 5 explica de dónde sale cada cosa.

- Unity **6000.5.3f1**, URP 17.5 (Forward+), Input System.
- Paquetes DOTS: `com.unity.entities` 6.5.0 y `com.unity.entities.graphics` 6.5.0. El segundo ya no dibuja nada (`CrowdWorldBootstrap` no crea sus sistemas), pero no lo quites: con él, Unity mete en el juego compilado los shaders de la multitud. Burst, Collections y Mathematics llegan como dependencias.

---

## 1. Montaje paso a paso

1. **Paquetes.** Ya están añadidos en `Packages/manifest.json`. Al abrir el proyecto Unity los descarga solo. Si lo montas desde cero: *Window > Package Manager > + > Install package by name* → `com.unity.entities.graphics` (instala también `com.unity.entities`).
2. **Configuración del proyecto** (comprueba que esté así, que es lo habitual en la plantilla URP de Unity 6):
   - *Project Settings > Player > Active Input Handling*: **Input System Package (New)** o *Both*.
   - *Project Settings > Graphics*: el URP Asset activo con **SRP Batcher** activado (viene así por defecto). El renderer `PC_Renderer` usa **Forward+**, y tiene que seguir así: de ahí salen las luces de los brazos y las armas (`ArmsPass`).
   - Recomendado: *Project Settings > Editor > Enter Play Mode Settings* → **Do not reload Domain or Scene**. Con DOTS el Play arranca casi al instante.
3. **Crear la escena:** menú **Tools > Gran Vía > Crear escena de demostración**. Esto genera:
   - `Assets/_Project/Materials`: materiales URP/Lit (agente, suelo, edificios) y un cielo procedural suave.
   - `Assets/_Project/ScriptableObjects`: `CrowdSimulationConfig`, `CrowdFlowConfig`, `CrowdRenderConfig` y `StreetEnvironmentConfig`.
   - `Assets/_Project/Settings/GranViaVolumeProfile.asset`: tonemapping neutro, viñeta suave y bloom leve. El SSAO ya viene en `PC_Renderer`.
   - `Assets/_Project/Scenes/GranViaCrowd.unity`: sol con sombras suaves, luz ambiental, niebla, entorno, multitud y cámara. La escena se añade a *Build Settings*.
   - Además, si la distancia de sombras del URP Asset activo es menor de 220 m, la sube a 220 m para que se vean sombras desde la vista aérea. El proyecto deja `PC_RPAsset` en 100 m con dos cascadas a propósito, por rendimiento. Si regeneras la escena, vuelve a ponerla en 100 m.

   Los assets que ya existen **no se sobrescriben**, así que tus ajustes se conservan al regenerar la escena.
4. **Pulsa Play.**

### Controles de la cámara

| Entrada | Acción |
|---|---|
| Botón derecho + ratón | Mirar |
| W A S D | Moverse |
| Q / E | Bajar / subir |
| Shift / Ctrl | Rápido / lento |
| Rueda | Cambiar la velocidad base |
| 1 … 5 | Vistas: aérea, cenital, a pie de calle, rampa, desde la acera |

La cámara nunca baja de 1,2 m sobre el suelo, así que puedes volar rasando las cabezas.

### Ajustes en caliente

En Play Mode, cualquier cambio en `CrowdSimulationConfig` o `CrowdFlowConfig` se aplica al instante. Cambiar `Agent Count` regenera la población. Los cambios en `StreetEnvironmentConfig` y `CrowdRenderConfig` se aplican al volver a darle a Play.

La avenida no tiene calles laterales: las fachadas van seguidas de punta a punta. Para abrir alguna, añade su posición (0..1 a lo largo de la calle; antes eran 0,3 y 0,7) a `Side Street Positions` en `StreetEnvironmentConfig`. Solo son decorado: la gente no entra en ellas.

La gente llega hasta las casas que cierran la avenida. `Street Length` mide el trazado (monumentos, relieve, quioscos); a cada punta le sigue una plazoleta de 42 m (`StreetLayout.EndLength`) con sus árboles, bancos y terrazas. A qué distancia de la fachada dan la vuelta se ajusta en `TurnaroundDepth` (`AgentNavigationSystem`).

### Rendimiento

Para medir el rendimiento de verdad, desactiva en el editor *Jobs > Burst > Safety Checks* y *Jobs > Leak Detection*, o mide en una build. Para builds: *Project Settings > Graphics > BatchRendererGroup Variants* → **Keep All**, para que no se eliminen las variantes de shader que usa la multitud.

---

## 2. Estructura

```
Assets/_Project/
├── Scripts/
│   ├── Core/            GranVia.Core: contratos y datos compartidos (sin dependencias de juego)
│   │   ├── IWalkableSurfaceProvider.cs   entorno → simulación
│   │   └── WalkableHeightField.cs        rejilla de alturas (BlobAsset, Burst)
│   ├── Environment/     GranVia.Environment: entorno procedural
│   │   ├── Config/StreetEnvironmentConfig.cs
│   │   ├── StreetEnvironment.cs          MonoBehaviour, implementa IWalkableSurfaceProvider
│   │   ├── StreetTerrainProfile.cs       función de relieve (rampas, paso elevado, plaza hundida)
│   │   ├── StreetGeometryBuilder.cs      malla del suelo + edificios
│   │   └── WalkableSurfaceBaker.cs       hornea alturas con RaycastCommand
│   ├── Crowd/           GranVia.Crowd: la multitud (ECS)
│   │   ├── Config/       ScriptableObjects: simulación, flujos, render
│   │   ├── Components/   datos ECS por agente y singletons
│   │   ├── Simulation/   rejilla espacial, modelo de steering, rutas (código puro, Burst)
│   │   ├── Systems/      grupo, spawn, navegación, locomoción
│   │   ├── Rendering/    dibujado de la multitud (CrowdRenderer), muñecos y cadáveres
│   │   └── Authoring/    CrowdSimulationBootstrap (raíz de composición de la escena)
│   ├── CameraControl/   GranVia.CameraControl: FreeFlyCamera
│   └── Editor/          GranVia.Editor: generador de la escena de demostración
├── ScriptableObjects/  Materials/  Scenes/  Settings/  Prefabs/
```

Cada carpeta de `Scripts` es un **Assembly Definition** propio. Así las dependencias son explícitas y en un solo sentido (Core ← Environment, Core ← Crowd; Editor depende de todo), y la compilación es incremental.

---

## 3. Arquitectura

### Flujo de datos

```
StreetEnvironment ──(IWalkableSurfaceProvider)──► CrowdSimulationBootstrap ──► mundo ECS
   genera geometría, hornea alturas                  crea singletons y prototipo
                                                    │
                       ┌────────────────────────────┴──────────────────────────────┐
                       ▼                CrowdSimulationSystemGroup                  │
            CrowdSpawnSystem ─► AgentNavigationSystem ─► CrowdLocomotionSystem ─► CrowdDetailLevelSystem ─► CrowdRenderer
            (puntual)           ¿a dónde voy?             ¿cómo me muevo?     │    ¿qué se ve de mí?          una llamada por malla
                                                                ▲             ▼
                                                                └── CrowdNeighborSystem: ¿quién tengo al lado?
                                                                    (mientras se dibuja, para el frame siguiente)
```

### Decisiones clave

- **ECS puro para los agentes.** Cada peatón es una entidad con componentes pequeños (`AgentVelocity`, `AgentLocomotion`, `AgentNavigation`, `AgentRandom` y el `LocalTransform` estándar). Cada sistema solo toca lo que necesita, y los datos quedan contiguos en memoria.
- **Bootstrap en tiempo de ejecución (sin SubScene/Baker).** Así la escena es trivial de montar y de depurar. Los parámetros llegan al ECS como *singletons* (`CrowdSimulationSettings`, `CrowdEnvironment`, `CrowdRoutes`). Cuando haya contenido estático grande (calles reales), se puede migrar a SubScenes con Bakers sin tocar los sistemas.
- **Rejilla espacial acotada con counting sort** (`CrowdSpatialGrid`). Cada frame los agentes se reordenan por celda en un array contiguo, en O(N), sin hashing ni colisiones. Las consultas de vecinos recorren solo 3×3 celdas, con memoria secuencial. Todos los buffers son persistentes y solo se redimensionan si cambia la población: **cero asignaciones por frame**.
- **Patrón foto → cálculo.** Al acabar cada frame, un job copia el estado de todos los agentes (`AgentSnapshot`), otro construye la rejilla y otro suma lo que a cada uno le hacen sus vecinos, leyendo solo la foto (`CrowdNeighborSystem`). Es lo más caro y va mientras se dibuja: el frame siguiente se lo encuentra hecho. Entonces cada agente decide y escribe solo lo suyo (`CrowdLocomotionSystem`). No hay condiciones de carrera ni locks, y el cálculo es 100 % paralelo.
- **Modelo peatonal** (`CrowdSteering`, funciones puras):
  - fuerza hacia el objetivo con tiempo de relajación (*social force*, Helbing);
  - **evitación anticipativa por tiempo-a-colisión** (ley de potencia universal de Karamouzas et al., 2014): se apartan *antes* de chocar;
  - **sesgo a la derecha** en cruces de frente, que rompe la simetría y hace aparecer carriles de flujo espontáneos;
  - espacio personal elástico, más una **corrección posicional de contactos** (estilo PBD) para que nunca se atraviesen, ni siquiera a densidades extremas;
  - un tope de vecinos por agente (`maxNeighbors`) acota el coste en los atascos.
- **Relieve independiente de la física.** El entorno hornea una vez una rejilla de alturas (`WalkableHeightField`, BlobAsset) con raycasts por lotes. Los agentes la muestrean bilinealmente en Burst para seguir rampas y ajustar la velocidad en las subidas. Sirve para cualquier geometría con colliders, sea procedural o importada.
- **Flujos como datos** (`CrowdFlowConfig`). Rutas origen→destino en coordenadas normalizadas de la calle, con peso y **pulsos** periódicos. Los pulsos crean oleadas tipo semáforo en las calles laterales. Al llegar, el agente reaparece en un origen o recibe un destino nuevo (`RecycleMode`), así que la multitud nunca se vacía.
- **Render desacoplado.** La simulación no sabe qué se dibuja. `CrowdRenderConfig` permite cambiar la cápsula por cualquier malla con el pivote en los pies.

---

## 4. Cómo escalar en los siguientes pasos

| Objetivo | Cómo encaja en la base actual |
|---|---|
| **Más agentes (50k–100k+)** | Ya es lineal. Siguientes palancas: paralelizar el conteo del counting sort por bloques; bajar `maxNeighbors`; LOD de simulación (agentes lejanos a menor frecuencia, con un `SharedComponent` de LOD); más niveles de malla (`CrowdDetailLevelSystem`). |
| **Calles reales** | Implementar otro `IWalkableSurfaceProvider` sobre la geometría importada. El baker de alturas funciona tal cual. Para obstáculos y esquinas: añadir una máscara de transitabilidad a la rejilla y un **flow field** por destino (un job Burst por destino, consultado en `SteerAgentsJob`) en lugar de ir en línea recta al objetivo. |
| **Pasos de cebra y semáforos** | Una entidad `TrafficLight` con estado y una zona. Un `TrafficLightSystem` en `CrowdSimulationSystemGroup`, antes de la locomoción, marca zonas cerradas. Los agentes las tratan como paredes temporales, o se detienen con una fuerza de "espera" antes del bordillo. Los pulsos de las rutas ya son un primer paso. |
| **Tipos de peatón** | Un componente `PedestrianProfile` (turista lento, ejecutivo con prisa, grupos…) que module velocidad, espacio personal y sesgos. Los grupos: un `GroupId` y una fuerza de cohesión en el mismo bucle de vecinos. |
| **Modelos 3D animados** | Cambiar la malla en `CrowdRenderConfig` por un modelo con **Vertex Animation Textures** (animación en GPU, escalable a decenas de miles). La fase y velocidad de la animación se pasan como propiedad por instancia (`[MaterialProperty]`) derivada de `AgentVelocity`. |
| **Coches** | Otro conjunto de componentes y sistemas en su propio grupo. Pueden reutilizar `CrowdSpatialGrid` y `WalkableHeightField`. La interacción peatón–coche entra como una fuerza más en el steering, leyendo una rejilla de vehículos. |
| **Contenido grande / streaming** | Migrar el entorno y los prototipos a **SubScenes con Bakers**, y el bootstrap a un sistema que lea singletons horneados. |
| **Tests** | `CrowdSteering`, `CrowdRouteUtility` y `CrowdSpatialGrid` son código puro: se pueden cubrir con tests EditMode del Test Framework sin abrir escenas. |

---

## 5. Arte

Todo sigue `Docs/GuiaDeEstilo.md`, que manda sobre cualquier decisión de arte: paleta, formas, triángulos y LOD, luz, contorno, postproceso e interfaz. Las capturas de cada tarea están en `Docs/Estilo/`. Las finales, con el resumen de la pasada de cohesión, están en `Docs/Estilo/final/` (`RESUMEN.md`).

### De dónde sale cada cosa

| Qué | Fuente | Cómo se regenera |
|---|---|---|
| Paleta (atlas de color) | `FILAS` en `Tools/Blender/estilo.py` → `Art/Estilo/Paleta.png` (la usa `Paleta.mat`) | Script de Blender. Un color nuevo va al final de su fila; nunca se reordena. |
| Peatón del bombín (piezas base; ya no sale en el juego) | `Tools/Blender/PeatonToon/peaton_toon.py`, con el esqueleto y las animaciones de `Art/Characters/Peaton/*.fbx` | No se ejecuta solo: lo aprovechan los scripts de `Tools/Blender/PeatonVario/`. No borrar. |
| **Gente distinta** (caras, pelo, barbas, sombreros y ropa por piezas) | `Tools/Blender/PeatonVario/peaton_vario.py` → `Art/Characters/PeatonVario/` | Blender, y luego **Tools > Gran Vía > Preparar los peatones variados** (importa, hornea la VAT en `Art/Baked/PeatonVario/` y crea el ragdoll). |
| Calle: mobiliario, árboles, farolas, quioscos, fuentes, monumentos | `Tools/Blender/City/` (`props.py`, `calle.py`, `landmarks.py`) → `Art/City/Models/` | Blender, y luego **Gran Vía > Preparar el arte de la calle** (`StreetArtPreparer`: materiales, prefabs y `StreetKit.asset`). |
| Mano y armas de la Muerte | `Tools/Blender/create_hands_toon.py`, `create_arsenal_toon.py` → `Resources/DeathArm/`, `Resources/Arsenal/` | Blender. Los colores están en `WeaponSurface.cs`. |
| Shaders de la ciudad | `Tools/Shaders/City/` (`CityCore.hlsl` y un `.body` por shader) → `Assets/_Project/Shaders/City/` | `bash Tools/Shaders/mkshaders.sh NOMBRE` (p. ej. `Facade`) tras tocar un `.body` o un `.hlsl`; sin nombre solo compara y no escribe nada. |
| Luz, cielo, niebla y postproceso | `Gameplay/CityAtmosphere.cs` (seis etapas, de la mañana a la medianoche, según la oscuridad 0..1), `Environment/CityLights.cs` (farolas) | En código. El volumen lo crea `CityAtmosphere` en Play (prioridad 50). `GranViaVolumeProfile.asset` es solo la base. |
| Efectos (tinta, humo, agua, vapor) | `Gameplay/InkFx.cs` (materiales pintados por código), `CityLife.cs`, `WeaponEffects.cs`, `SoulCollectFx.cs` | En código. |
| Interfaz | `Gameplay/HudPainter.cs` y el atlas del árbol de habilidades (`Upgrades/Tree/`) | En código (apartado 13 de la guía). |

Al importar, `EstiloModelImporter` pone sola la paleta, las normales del archivo y los cortes de LOD a todo FBX que salga de `estilo.exportar`. No hay que tocar nada a mano. `ContornoPases` deja encendido el pase de contorno (`SRPDefaultUnlit`) solo en los materiales con `_OutlineWidth > 0`. Si no, URP lo dibuja en cada objeto aunque el grosor sea 0. También se aplica a mano: **Gran Vía > Arte > Ajustar pases de contorno**.

Todo el arte es propio, sin texturas escaneadas: ver `Assets/_Project/Art/City/CREDITOS.md`.

### Cómo anda la gente

Con la calle cerrada se camina por **hileras** que serpentean, cada una en un sentido y alternadas (`CrowdLanes`), así que desde cualquier sitio se ve gente ir y venir. Además hay quien cruza en diagonal, da media vuelta o se queda parado un rato (`AgentNavigationSystem`).

- Se ajusta en `CrowdSimulationConfig`: `laneWidth` (8 m; más estrecho mezcla más los sentidos, pero frena) y `standingShare` (5 % de gente parada).
- Las hileras tienen que ser **igual de anchas** de ida que de vuelta, y los atascados tienen que girarse por igual en los dos sentidos. Si no, la gente se acumula y aparece un tapón a los pocos minutos.

La gente también **usa la ciudad** (`AgentActivitySystem`): quien pasa cerca de un sitio libre se lo queda, está un rato y sigue su paseo.

- Sitios: bancos, terrazas, marquesinas, corrillos, escaparates, quioscos, carritos y monumentos. Los apunta `StreetPlaces` al colocar cada pieza, así que una pieza nueva solo tiene que añadir los suyos en `StreetDresser`.
- Quien tiene compañía charla; solo, mira alrededor; en las terrazas, además, se bebe. Quien muere sentado cae desde esa postura y su sitio no se vuelve a ocupar. Con el miedo activado (`fearEnabled`), se levantan y huyen.
- `placeUse` en `CrowdSimulationConfig` es la parte de sitios ocupados (0,75; 0 = nadie los usa). Cuánto se queda cada uno está en `UsePlacesJob.StayFor`.
- Los gestos se hacen con `Tools/Blender/PeatonVario/gestos.py` y se hornean con *Preparar los peatones variados*, en la misma textura que el andar. Para verlos: órdenes `sitios` y `uso TIPO [N]` de `DevCapture`.

- Para medir la marcha, la orden `reparto` de `DevCapture` da velocidad, atascados, parados y mezcla de sentidos. Con 50.000 personas, tras casi ocho minutos: 86 %, 2,5 %, 5 % y 69 %.

### Gente distinta

Cada persona es una **silueta** (qué piezas lleva) y un **conjunto de colores** (piel, pelo, ropa). No hay una entidad por prenda: con 50.000 personas serían cientos de miles.

- **Piezas.** Al darle a Play, `CrowdLookBook` junta las piezas del ropero en `silhouettes` mallas (64). Todas comparten material y texturas de animación, así que se dibujan por lotes como antes.
- **Colores.** `CrowdLookPalette` pinta una textura pequeña con una fila por conjunto (`outfits`, 512). Cada persona solo guarda el número de su fila, que se aplica en el vértice.
- **Muertes.** El cuerpo caído lleva la misma ropa y los mismos colores, y suelta su sombrero.

Se ajusta en `CrowdRenderConfig`, apartado *Gente distinta*: encender o apagar, número de siluetas y de conjuntos, semilla, y proporción de sombreros, barbas, gafas y accesorios. Los cambios se aplican al darle a Play.

| Para añadir… | Dónde |
|---|---|
| Un color de pelo, de piel o de ropa | Su lista en `CrowdLookPalette.cs`. No hay que hornear nada. |
| Una pieza (sombrero, peinado, prenda…) | `PIEZAS` en `peaton_vario.py` y su nombre en `CrowdLookRecipes.cs`. Después, Blender y *Preparar los peatones variados*. |
| Otra forma de combinarlas | `CrowdLookRecipes.cs`. |

Con 50.000 personas en el editor a 1600×900, en la misma sesión, los variados y el peatón del bombín solo quedan a unos pocos FPS (84 frente a 80–87 a pie de calle, 95 frente a 97–100 desde lo alto). Subir `outfits` no cuesta; subir `silhouettes`, memoria y algunas llamadas de dibujo.

### Comprobar sin tocar el editor

- **`EditorTaskBridge`**: escribe en `Temp/GranViaEditor/task.txt` una orden (`refresh`, `reimport RUTA`, `menu RUTA`, `escena RUTA`, `info RUTA`). El resultado aparece en `done.txt`.
- **`DevCapture`**: escribe un guion en `Temp/GranViaCapture/request.txt`. El editor entra en Play, lo ejecuta y deja las PNG en esa carpeta, sin tocar la partida guardada. Las órdenes están en la cabecera de `Gameplay/DevCapture.cs`. Las más útiles para el arte:
  - `oscuridad 0..1`: fuerza la hora.
  - `relativa`: cámara libre.
  - `sitio TEXTO`: encuadra una fuente, un quiosco o un monumento.
  - `muestrario`.
  - `fps` y `perfil`: tiempos.
  - `contar`: renderers y triángulos por malla.
  - `ocultar TEXTO`: apaga mallas para medir su coste.
- La primera captura tras borrar `Library/` sale cian mientras compilan los shaders. Espera unos 40 s antes de la primera.

### Rendimiento del arte

Con 20.000 peatones, el arte final va igual que antes de rehacerlo: unos 135 FPS en el editor a 1600×900, con menos GPU (1,1 ms frente a 1,9 ms). Las medidas están en `Docs/Estilo/final/RESUMEN.md`. Para mantenerlo:

- Nada de contorno en la ciudad.
- LOD construidos con los topes de la guía.
- Los shaders de la ciudad no tienen instanciado DOTS, así que el *GPU Resident Drawer* sigue apagado en `PC_RPAsset`.
- En los sistemas ECS, escribe un componente de material solo cuando cambie, con `ComponentLookup.GetRefRW`. Un `ref` en un `IJobEntity` lo vuelve a subir a la GPU en cada frame.
