# Gran Vía: simulación de multitudes (Unity DOTS)

Prototipo de una multitud masiva de peatones (de miles a decenas de miles) caminando por una gran avenida con rampas, al estilo de la Gran Vía de Madrid en hora punta. Usa **ECS + Jobs + Burst** para simular y **Entities Graphics** para dibujar por GPU (instanciado con BatchRendererGroup). No hay GameObjects por agente.

- Unity **6000.3.7f1**, URP 17.3 (Forward+), Input System.
- Paquetes DOTS: `com.unity.entities` 1.4.2 y `com.unity.entities.graphics` 1.4.15. Burst, Collections y Mathematics llegan como dependencias.

---

## 1. Montaje paso a paso

1. **Paquetes.** Ya están añadidos en `Packages/manifest.json`. Al abrir el proyecto Unity los descarga solo. Si lo montas desde cero: *Window > Package Manager > + > Install package by name* → `com.unity.entities.graphics` (instala también `com.unity.entities`).
2. **Configuración del proyecto** (comprueba que esté así, que es lo habitual en la plantilla URP de Unity 6):
   - *Project Settings > Player > Active Input Handling*: **Input System Package (New)** o *Both*.
   - *Project Settings > Graphics*: el URP Asset activo con **SRP Batcher** activado (viene así por defecto). El renderer `PC_Renderer` usa **Forward+**, el recomendado para Entities Graphics.
   - Recomendado: *Project Settings > Editor > Enter Play Mode Settings* → **Do not reload Domain or Scene**. Con DOTS el Play arranca casi al instante.
3. **Crear la escena:** menú **Tools > Gran Vía > Crear escena de demostración**. Esto genera:
   - `Assets/_Project/Materials`: materiales URP/Lit (agente, suelo, edificios) y un cielo procedural suave.
   - `Assets/_Project/ScriptableObjects`: `CrowdSimulationConfig`, `CrowdFlowConfig`, `CrowdRenderConfig` y `StreetEnvironmentConfig`.
   - `Assets/_Project/Settings/GranViaVolumeProfile.asset`: tonemapping neutro, viñeta suave y bloom leve. El SSAO ya viene en `PC_Renderer`.
   - `Assets/_Project/Scenes/GranViaCrowd.unity`: sol con sombras suaves, luz ambiental, niebla, entorno, multitud y cámara. La escena se añade a *Build Settings*.
   - Además sube la distancia de sombras del URP Asset activo a 220 m, para que se vean sombras desde la vista aérea.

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
| 1 … 5 | Vistas: aérea, cenital, a pie de calle, rampa, cruce lateral |

La cámara nunca baja de 1,2 m sobre el suelo, así que puedes volar rasando las cabezas.

### Ajustes en caliente

En Play Mode, cualquier cambio en `CrowdSimulationConfig` o `CrowdFlowConfig` se aplica al instante. Cambiar `Agent Count` regenera la población. Los cambios en `StreetEnvironmentConfig` y `CrowdRenderConfig` se aplican al volver a darle a Play.

### Rendimiento

Para medir el rendimiento de verdad, desactiva en el editor *Jobs > Burst > Safety Checks* y *Jobs > Leak Detection*, o mide en una build. Para builds: *Project Settings > Graphics > BatchRendererGroup Variants* → **Keep All**, para que no se eliminen las variantes de shader que usa Entities Graphics.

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
│   │   ├── Rendering/    cápsula procedural + prototipo de Entities Graphics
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
            CrowdSpawnSystem ─► AgentNavigationSystem ─► CrowdLocomotionSystem ─► TransformSystemGroup ─► Entities Graphics
            (puntual)           ¿a dónde voy?             ¿cómo me muevo?
```

### Decisiones clave

- **ECS puro para los agentes.** Cada peatón es una entidad con componentes pequeños (`AgentVelocity`, `AgentLocomotion`, `AgentNavigation`, `AgentRandom` y el `LocalTransform` estándar). Cada sistema solo toca lo que necesita, y los datos quedan contiguos en memoria.
- **Bootstrap en tiempo de ejecución (sin SubScene/Baker).** Así la escena es trivial de montar y de depurar. Los parámetros llegan al ECS como *singletons* (`CrowdSimulationSettings`, `CrowdEnvironment`, `CrowdRoutes`). Cuando haya contenido estático grande (calles reales), se puede migrar a SubScenes con Bakers sin tocar los sistemas.
- **Rejilla espacial acotada con counting sort** (`CrowdSpatialGrid`). Cada frame los agentes se reordenan por celda en un array contiguo, en O(N), sin hashing ni colisiones. Las consultas de vecinos recorren solo 3×3 celdas, con memoria secuencial. Todos los buffers son persistentes y solo se redimensionan si cambia la población: **cero asignaciones por frame**.
- **Patrón foto → cálculo.** Un job copia el estado de todos los agentes (`AgentSnapshot`), otro construye la rejilla y el último calcula cada agente leyendo solo la foto y escribiendo solo a sí mismo. No hay condiciones de carrera ni locks, y el cálculo es 100 % paralelo.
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
| **Más agentes (50k–100k+)** | Ya es lineal. Siguientes palancas: paralelizar el conteo del counting sort por bloques; bajar `maxNeighbors`; LOD de simulación (agentes lejanos a menor frecuencia, con un `SharedComponent` de LOD); LOD de malla vía `MaterialMeshInfo` con varias mallas. |
| **Calles reales** | Implementar otro `IWalkableSurfaceProvider` sobre la geometría importada. El baker de alturas funciona tal cual. Para obstáculos y esquinas: añadir una máscara de transitabilidad a la rejilla y un **flow field** por destino (un job Burst por destino, consultado en `SteerAgentsJob`) en lugar de ir en línea recta al objetivo. |
| **Pasos de cebra y semáforos** | Una entidad `TrafficLight` con estado y una zona. Un `TrafficLightSystem` en `CrowdSimulationSystemGroup`, antes de la locomoción, marca zonas cerradas. Los agentes las tratan como paredes temporales, o se detienen con una fuerza de "espera" antes del bordillo. Los pulsos de las rutas ya son un primer paso. |
| **Tipos de peatón** | Un componente `PedestrianProfile` (turista lento, ejecutivo con prisa, grupos…) que module velocidad, espacio personal y sesgos. Los grupos: un `GroupId` y una fuerza de cohesión en el mismo bucle de vecinos. |
| **Modelos 3D animados** | Cambiar la malla en `CrowdRenderConfig` por un modelo con **Vertex Animation Textures** (animación en GPU, escalable a decenas de miles). La fase y velocidad de la animación se pasan como propiedad por instancia (`[MaterialProperty]`) derivada de `AgentVelocity`. |
| **Coches** | Otro conjunto de componentes y sistemas en su propio grupo. Pueden reutilizar `CrowdSpatialGrid` y `WalkableHeightField`. La interacción peatón–coche entra como una fuerza más en el steering, leyendo una rejilla de vehículos. |
| **Contenido grande / streaming** | Migrar el entorno y los prototipos a **SubScenes con Bakers**, y el bootstrap a un sistema que lea singletons horneados. |
| **Tests** | `CrowdSteering`, `CrowdRouteUtility` y `CrowdSpatialGrid` son código puro: se pueden cubrir con tests EditMode del Test Framework sin abrir escenas. |
