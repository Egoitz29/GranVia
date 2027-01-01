using System.Collections.Generic;
using GranVia.Core;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;
using Unity.Transforms;
using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>
    /// Muertes con física: los peatones que mueren cerca de la cámara caen como ragdoll. La multitud se dibuja
    /// con VAT (sin huesos, para que quepan decenas de miles); al morir, se oculta su malla VAT y en
    /// su lugar cae un ragdoll (<see cref="CrowdRagdoll"/>) con la misma pose de andar, la misma
    /// velocidad y un empujón hacia donde cae. No se usa la animación de muerte VAT
    /// (ver <see cref="CrowdRagdollMode"/>).
    ///
    /// Ciclo de un ragdoll:
    ///  1. Cae con física hasta que se para (o pasa <see cref="CrowdRenderConfig.RagdollMaxSimulationTime"/>).
    ///  2. Se congela en el suelo para siempre: sin colliders ni física, pero sigue viéndose. Nada vuelve a moverlo: ni
    ///     balas ni explosiones (antes cada explosión despertaba decenas de cuerpos y hundía los fotogramas). Excepción:
    ///     una granada o una bala maldita revienta en trozos a unos pocos de los más cercanos, una sola vez cada uno (<see cref="GibBodies"/>).
    ///     Con una granada, los demás saltan en el sitio, pero solo en el dibujo (<see cref="CrowdJolts"/>).
    ///  3. Si los cuerpos se conservan, se queda ahí. Cuando se llega a
    ///     <see cref="CrowdRenderConfig.MaxRagdolls"/>, el cuerpo en el suelo más lejano a la cámara
    ///     cede su ragdoll a la muerte nueva y pasa a ser una malla VAT tumbada en el mismo sitio.
    ///     Si no se conservan, se hunde en el suelo y se destruye el peatón.
    /// Los que mueren lejos, o cuando no queda ninguno libre, caen rígidos (<see cref="AgentDeath.Rigid"/>):
    /// en una matanza de miles no se quedan de pie haciendo cola ni se pasa minutos simulando física.
    /// Excepción: los cortados por la guadaña (<see cref="AgentDeath.IsCut"/>) siempre caen como ragdoll partido, a
    /// cualquier distancia y sin tope por frame; si no queda ninguno libre, el pool crece. Ya quietos y grises, los
    /// desmembrados se cambian por un cadáver fijo sin física (<see cref="CrowdCorpses"/>) y devuelven su ragdoll al pool.
    ///
    /// Es un sistema gestionado (GameObjects). Se activa cuando <see cref="CrowdSimulationBootstrap"/>
    /// llama a <see cref="Configure"/>.
    ///
    /// Va al principio del grupo, antes de que se programen los jobs de la multitud, y trabaja con lo que
    /// <see cref="AgentDeathSystem"/> dejó preparado en el frame anterior (un frame más tarde no se nota; la
    /// paciencia de <see cref="AdvanceDyingAgentsJob"/> cuenta igual). Si fuera detrás, como antes, cada vez que mira
    /// a los muertos o toca un peatón el hilo principal tendría que esperar a que acabaran todos los jobs de la
    /// multitud de este frame: unos 3 ms parado en cada frame.
    /// </summary>
    [UpdateInGroup(typeof(CrowdSimulationSystemGroup), OrderFirst = true)]
    [UpdateAfter(typeof(CrowdSpawnSystem))]
    [UpdateAfter(typeof(CrowdViewpointSystem))]
    public partial class CrowdRagdollSystem : SystemBase
    {
        /// <summary>
        /// Ragdolls que se activan como mucho por frame, para no dar tirones con muertes masivas (los cortados y los de
        /// bala no cuentan). Con 24, una granada del lanzagranadas activaba 24 de golpe (~16 ms en el editor) y se notaba
        /// un parón; los que no caben caen uno o dos frames después.
        /// </summary>
        private const int MaxActivationsPerFrame = 12;

        /// <summary>
        /// Cuerpos cayendo con física a partir de los cuales los muertos por la onda de una bala maldita ya no se llevan
        /// ragdoll si están lejos, a más de <see cref="RagdollDistance"/> (ver <see cref="AgentDeath.Blasted"/>); de cerca siempre
        /// lo tienen. A ráfagas contra la gente había más de 80 a la vez y la física y
        /// su dibujo hundían los fotogramas. El de la bala, los cortados y los demás muertos no cuentan.
        /// </summary>
        private const int MaxFallingForBlasted = 48;

        /// <summary>
        /// Tope de cuerpos con física cayendo a la vez para las muertes en masa (granadas, siegas): pasado este número, los
        /// demás caen ya con la animación horneada aunque estén cerca. Como los candidatos van del más cercano al más lejano,
        /// la física la tienen los que más se ven. Los cortados y los de bala no cuentan: esos siempre son muñecos. Con una
        /// granada al máximo (unos 150 muertos a la vez) el frame se iba a 40 ms durante segundos.
        /// </summary>
        private const int MaxFallingForMassDeaths = 50;

        /// <summary>
        /// Ley del juego: a menos de esto (m) de la cámara se muere siempre con ragdoll; la animación horneada es solo para
        /// los de más lejos, donde no se nota la diferencia (ver también AgentDeathSystem).
        /// </summary>
        public const float RagdollDistance = 45f;

        /// <summary>
        /// Hasta cuántas veces <see cref="CrowdRenderConfig.MaxRagdolls"/> crece el pool para los muertos de bala antes
        /// de quitarle el suyo a un cuerpo en el suelo más cercano que ellos (que pasaría a la malla VAT tumbada). Se crean
        /// todos al cargar (ver <see cref="Prepare"/>): una matanza los pide todos, y crear uno en ese momento cuesta 1 ms.
        /// </summary>
        private const int ShotPoolGrowth = 4;

        /// <summary>Segundos seguidos por debajo de la velocidad de reposo para dar el cuerpo por parado.</summary>
        private const float RestConfirmTime = 0.5f;

        /// <summary>
        /// Lo que puede desplazarse (m) una pieza en <see cref="RestConfirmTime"/> y que el cuerpo cuente como parado
        /// aunque tiemble: una cabeza vibrando contra el tope del cuello no bajaba nunca de la velocidad de reposo y se
        /// quedaba moviéndose hasta <see cref="CrowdRenderConfig.RagdollMaxSimulationTime"/>.
        /// </summary>
        private const float RestDrift = 0.06f;

        /// <summary>Metros bajo cada pieza en los que tiene que haber algo para que el cuerpo cuente como apoyado (ver <see cref="CrowdRagdoll.IsAirborne"/>).</summary>
        private const float AirClearance = 0.6f;

        /// <summary>
        /// Muñecos cayendo que proyectan sombra: los más cercanos a la cámara. Con huesos, cada sombra es cara
        /// y con decenas cayendo a la vez se hundían los fotogramas; quietos en el suelo, todos la tienen.
        /// </summary>
        private const int MaxShadowedFalling = 12;

        /// <summary>
        /// Segundos entre dos miradas a si un cuerpo que ya parece quieto está apoyado: son varios rayos por cuerpo, y en un
        /// montón, a ráfagas, hay decenas a la vez.
        /// </summary>
        private const float HoldCheckInterval = 0.2f;

        /// <summary>Metros desde la cámara a partir de los que un cuerpo quieto deja de proyectar sombra (con margen para no parpadear).</summary>
        private const float ShadowlessDistance = 30f;

        /// <summary>Metros desde la cámara a partir de los que un cuerpo que cae pasa a la física barata (ver <see cref="CrowdRagdoll.SetFarPhysics"/>).</summary>
        private const float InterpolatedDistance = 20f;

        /// <summary>
        /// Con más de estos cuerpos cayendo a la vez (una granada mata a más de cien), la física buena se reserva a los que
        /// caen a menos de <see cref="CrowdedInterpolatedDistance"/>: con todos a 12 iteraciones el frame se iba a 30-50 ms.
        /// </summary>
        private const int CrowdedFalling = 24;

        private const float CrowdedInterpolatedDistance = 7f;

        /// <summary>
        /// Hay más de <see cref="CrowdedFalling"/> cuerpos cayendo: los de cerca siguen interpolados, pero todos van con la
        /// física barata. Con la minigun a quemarropa hay más de cien cayendo a menos de 7 m, y la buena para todos hundía el
        /// frame; al ir lento hacían falta más pasos de física por frame, y se hundía más.
        /// </summary>
        private static bool Crowded(int falling) => falling > CrowdedFalling;

        /// <summary>
        /// Paso de la física (s) mientras hay demasiados cayendo; el normal es de 0,02. Con cien cuerpos cada paso cuesta varios
        /// ms, y a menos FPS hacen falta más pasos por frame: así se corta la espiral. Los de cerca van interpolados. Nada
        /// más en el juego depende del paso, solo lo que cae.
        /// </summary>
        private const float CrowdedStep = 1f / 30f;

        /// <summary>Como <see cref="RestConfirmTime"/>, con demasiados cayendo: cada cuerpo suelta antes la física.</summary>
        private const float CrowdedRestConfirmTime = 0.3f;

        /// <summary>
        /// Con más de estos cayendo a la vez (la oleada de cuervos, una granada al máximo), los que ya van por el suelo se frenan
        /// y se dan por quietos antes.
        /// </summary>
        private const int SwarmedFalling = 80;

        private const float SwarmedRestConfirmTime = 0.2f;
        private const float SwarmedRestSpeed = 2f; // Veces la velocidad de reposo de siempre.

        /// <summary>Con demasiados cayendo, cada cuerpo mira si ya está en el suelo o quieto en uno de cada tantos frames.</summary>
        private const int CrowdedCheckFrames = 3;

        private float _normalStep;

        private static float NearPhysicsDistance(int falling) => Crowded(falling) ? CrowdedInterpolatedDistance : InterpolatedDistance;

        /// <summary>Margen (m) entre apagar y volver a encender, para que un cuerpo en el límite no cambie cada pasada.</summary>
        private const float DistanceHysteresis = 3f;

        /// <summary>Segundos entre repasos de distancia de los cuerpos quietos: andando no se nota el retraso.</summary>
        private const float SweepInterval = 0.4f;

        private float _nextSweep;

        /// <summary>
        /// Con demasiados cayendo, los que están a más de esto (m) de la cámara cambian de color en uno de cada tres frames: teñirlos
        /// a todos se llevaba 1,5 ms por frame.
        /// </summary>
        private const float SmoothTintDistance = 10f;

        /// <summary>Cuerpos a los que aún les cambiaba el color en el fotograma anterior, cayendo o ya en el suelo.</summary>
        private int _tinting;

        /// <summary>Si en el último repaso había demasiados cayendo (ver <see cref="Crowded"/>).</summary>
        private bool _crowded;

        /// <summary>Cuerpos desmembrados que pasan como mucho a cadáver fijo por frame (ver <see cref="Petrify"/>).</summary>
        private const int MaxPetrifiedPerFrame = 16;

        /// <summary>Profundidad (m) a la que se hunde un cuerpo que no se conserva antes de desaparecer.</summary>
        private const float SinkDepth = 0.6f;

        /// <summary>Por debajo de esta altura (m, a escala 1) y velocidad (m/s) del centro, el cuerpo ya está en el suelo.</summary>
        private const float LandedHeight = 0.4f;
        private const float LandedSpeed = 0.5f;

        private enum SlotState : byte
        {
            Free,
            Falling,
            Resting,
        }

        private sealed class Slot
        {
            /// <summary>Su número en el pool.</summary>
            public int Index;
            public CrowdRagdoll Ragdoll;

            /// <summary>Se cambia con <see cref="SetState"/>.</summary>
            public SlotState State;

            /// <summary>Se cambia con <see cref="SetAgent"/>.</summary>
            public Entity Agent;
            public float Age;

            /// <summary>Segundos de física desde que cayó.</summary>
            public float SimulationTime;
            public float RestTime;

            /// <summary>Segundos desde la última muestra de desplazamiento, y si en ella ninguna pieza se había movido del sitio.</summary>
            public float DriftTime;
            public bool Settled;

            /// <summary>Cuándo se vuelve a mirar si está apoyado (ver <see cref="HoldCheckInterval"/>).</summary>
            public float NextHoldCheck;

            /// <summary>Segundos desde la última mirada (ver <see cref="CrowdedCheckFrames"/>).</summary>
            public float Unchecked;

            public float4 StartTint;

            /// <summary>A menos de <see cref="SmoothTintDistance"/> de la cámara en el último repaso (recién caído, siempre).</summary>
            public bool NearCamera;

            /// <summary>Ya se ha apuntado dónde cayó (ver <see cref="AgentDeath.HasLanded"/>).</summary>
            public bool Landed;

            /// <summary>Radio (m) del gris del toque de la Muerte; 0 = sin toque (ver <see cref="AgentGrey"/>).</summary>
            public float GreyRadius;

            /// <summary>Hueso tocado y el punto del toque en su espacio: el gris sale de ahí aunque el cuerpo caiga.</summary>
            public Transform GreyBone;
            public Vector3 GreyLocal;

            /// <summary>Normal del tajo en el espacio de <see cref="GreyBone"/>; cero = no es un corte (ver <see cref="AgentCut"/>).</summary>
            public Vector3 CutLocal;

            /// <summary>
            /// Ya quieto, los dos de arriba en el mundo: no se mueve más, así que se calculan una vez. Solo valen
            /// si <see cref="InkKnown"/>.
            /// </summary>
            public Vector3 InkPoint;
            public Vector3 InkNormal;
            public bool InkKnown;

            /// <summary>Lo tocó el dedo: sin mancha, todo el cuerpo pasa a la vez al gris (ver <see cref="AgentCut.TouchMode"/>).</summary>
            public bool Touched;

            /// <summary>Quieto y con su color definitivo (gris entero): <see cref="UpdateSlots"/> se lo salta.</summary>
            public bool TintFinal;

            /// <summary>
            /// Partido de arriba abajo (la motosierra, ver <see cref="AgentDeath.Halved"/>): el muñeco de la otra mitad, del
            /// mismo peatón. El de la mitad izquierda es el principal (el que apunta dónde cae el cuerpo); el de la derecha
            /// es el gemelo (<see cref="IsTwin"/>), que solo cae, se tiñe y se queda como cadáver.
            /// </summary>
            public Slot Twin;

            /// <summary>Escena de física en la que está su muñeco (ver <see cref="CrowdPhysicsTurns"/>).</summary>
            public int Turn;
            public bool IsTwin;

            /// <summary>El agujero negro que lo lleva, o null, y desde hace cuántos segundos (ver <see cref="Carry"/>).</summary>
            public CrowdHole Hole;
            public float HoleTime;

            /// <summary>Lo lleva un agujero y sigue vivo (ver <see cref="AgentLimp"/>): conserva su color hasta que muere (<see cref="Die"/>).</summary>
            public bool Limp;

            /// <summary>El agujero que lo llevaba ya lo ha soltado: le toca morir.</summary>
            public bool Freed;
        }

        private struct Candidate
        {
            public Entity Agent;
            public float DistanceSq;

            /// <summary>Le ha dado el tajo de la guadaña: tiene que caer partido, así que siempre se lleva ragdoll.</summary>
            public bool Cut;

            /// <summary>Lo mató una bala: va antes que los demás y le quita el ragdoll a un cuerpo en el suelo aunque esté más cerca.</summary>
            public bool Shot;

            /// <summary>Lo mató la onda de una bala maldita (ver <see cref="AgentDeath.Blasted"/>): va detrás de los de bala.</summary>
            public bool Blasted;

            /// <summary>Se lo lleva un agujero negro (ver <see cref="AgentDeath.Swallowed"/>).</summary>
            public bool Swallowed;

            public readonly int Priority => Cut ? 0 : Shot && !Blasted ? 1 : Shot ? 2 : 3;
        }

        private static readonly int DeathTintId = Shader.PropertyToID("_CrowdDeathTint");
        private static readonly int DeadTintId = Shader.PropertyToID("_CrowdDeadTint");
        private readonly List<Slot> _slots = new List<Slot>();

        // El pool según lo que le pasa a cada ragdoll (ver SetState y CrowdSlotSet).
        private readonly CrowdSlotSet _used = new CrowdSlotSet();
        private readonly CrowdSlotSet _fallingSlots = new CrowdSlotSet();

        /// <summary>Quietos en el suelo y enteros: los que pueden ceder su ragdoll o reventar con una granada.</summary>
        private readonly CrowdSlotSet _wholeResting = new CrowdSlotSet();

        /// <summary>Los que <see cref="UpdateSlots"/> tiene que mirar: caen o cambian de color.</summary>
        private readonly CrowdSlotSet _awake = new CrowdSlotSet();

        /// <summary>El peatón de cada ragdoll y dónde quedó su cadera al pararse, por su número: juntos en la memoria.</summary>
        private NativeList<Entity> _agents;
        private readonly List<Vector3> _restPlaces = new List<Vector3>();
        private NativeList<int> _gone;

        /// <summary>El ragdoll de cada peatón que tiene uno (de un partido de arriba abajo, el principal): las almas lo preguntan sin parar.</summary>
        private readonly Dictionary<Entity, Slot> _slotOf = new Dictionary<Entity, Slot>();

        private readonly List<Candidate> _candidates = new List<Candidate>();

        /// <summary>Los que caen más cerca de la cámara, del más cercano al más lejano (ver <see cref="ShadeNearestFalling"/>).</summary>
        private readonly List<(float distanceSq, Slot slot)> _shaded = new List<(float, Slot)>();

        /// <summary>Cuántos caían en el fotograma anterior.</summary>
        private int _fallingBefore;
        private CrowdRenderConfig _config;
        private CrowdLookBook _looks;
        private Material _lookMaterial;
        private CrowdDroppedProps _dropped;
        private Transform _poolRoot;
        private CrowdPhysicsTurns _turns;
        private CrowdLoosePieces _loosePieces;
        private CrowdDolls _dolls;

        /// <summary>Los desmembrados que ya se han quedado en el suelo (ver <see cref="Petrify"/>), o null sin ragdolls.</summary>
        public CrowdCorpses Corpses { get; private set; }

        /// <summary>Las posturas de los que ceden su ragdoll (ver <see cref="LeaveBody"/>).</summary>
        private CrowdLyingPoses _lying;
        private Entity _modeEntity;
        private EntityQuery _waitingQuery;
        private EntityQuery _settingsQuery;

        /// <summary>Ragdolls en uso (cayendo o en el suelo).</summary>
        public int ActiveCount => _used.Count;

        /// <summary>Activa las muertes con ragdoll. Sin llamar a esto el sistema no hace nada.</summary>
        /// <param name="looks">La gente de la partida, o null si todos son iguales.</param>
        public void Configure(CrowdRenderConfig config, CrowdLookBook looks = null)
        {
            // Solo chocan los vivos: los muertos caen al suelo, pero se atraviesan entre ellos.
            Physics.IgnoreLayerCollision(CrowdRagdoll.BodyLayer, CrowdRagdoll.BodyLayer, true);

            Shutdown();
            if (config == null || !config.UsesRagdolls)
            {
                return;
            }

            _normalStep = UnityEngine.Time.fixedDeltaTime;
            _config = config;
            _lying = CrowdLyingPoses.Read(config.AnimationProfile);
            _looks = looks;
            _lookMaterial = looks?.Colorize(config.RagdollPrefab.BaseMaterial);
            _poolRoot = new GameObject("CrowdRagdollPool").transform;
            _turns = new CrowdPhysicsTurns(_poolRoot.gameObject);
            _dolls = new CrowdDolls(config.RagdollPrefab, config.MaxRagdolls * ShotPoolGrowth);
            _loosePieces = _poolRoot.gameObject.AddComponent<CrowdLoosePieces>();
            _loosePieces.Dolls = _dolls;
            Corpses = new CrowdCorpses(config.RagdollPrefab.GetComponentInChildren<SkinnedMeshRenderer>(true));
            _dropped = looks?.Props != null ? new CrowdDroppedProps(looks.Props, config.RagdollPrefab.BaseMaterial, _poolRoot) : null;
            Prepare();
            ShareJoltPivots();

            _modeEntity = EntityManager.CreateEntity(typeof(CrowdRagdollMode));
            EntityManager.SetName(_modeEntity, "CrowdRagdollMode");
        }

        /// <summary>
        /// Deja hecho en la carga (uno o dos segundos) lo que piden las muertes: todos los ragdolls, el cuerpo caído de cada
        /// silueta, sus dos mitades, las formas de los sombreros y las mallas de todas las maneras de reventar. Hacerlo durante la partida costaba 7-20 ms cada vez, en
        /// mitad de la matanza, y esperar a un rato tranquilo no servía: con el aura siempre hay alguien cayendo.
        /// </summary>
        private void Prepare()
        {
            for (int i = _slots.Count; i < _config.MaxRagdolls * ShotPoolGrowth; i++)
            {
                CreateSlot();
            }

            if (_looks == null)
            {
                return;
            }

            var bodies = new List<Mesh>(_looks.SilhouetteCount);
            var hats = new List<Mesh>();
            for (int i = 0; i < _looks.SilhouetteCount; i++)
            {
                bodies.Add(_looks.FallenBody(i));
                _looks.LooseGlasses(i); // Las separa de la cara la primera vez que se piden.
                Mesh hat = _looks.LooseHat(i);
                if (hat != null && !hats.Contains(hat))
                {
                    hats.Add(hat);
                }
            }

            _slots[0].Ragdoll.PrebuildBlasts(bodies);
            using (MarkerFirstUses.Auto()) _slots[0].Ragdoll.PrebuildFirstUses(bodies, hats);
            System.GC.Collect(); // Lo que ha sobrado de hacerlas, ahora y no a media partida.
        }

        /// <summary>Destruye el pool y vuelve a las muertes sin ragdoll.</summary>
        public void Shutdown()
        {
            if (_poolRoot != null)
            {
                _loosePieces.Dolls = null; // Unity no lo destruye hasta el final del fotograma.
                Object.Destroy(_poolRoot.gameObject);
            }

            foreach (Slot slot in _slots)
            {
                if (slot.Ragdoll != null)
                {
                    Object.Destroy(slot.Ragdoll.gameObject);
                }
            }

            _turns?.Dispose();
            _turns = null;

            _dolls?.Dispose(); // Los dos, antes que las mallas cortadas, que son las que dibujan.
            _dolls = null;
            Corpses?.Dispose();
            Corpses = null;
            _dropped?.Dispose();
            _dropped = null;
            _bodyBlasts.Clear();
            _jolts.Clear();
            _holes.Clear();
            _thrown.Clear();

            if (_modeEntity != Entity.Null && EntityManager.Exists(_modeEntity))
            {
                EntityManager.DestroyEntity(_modeEntity);
            }

            SetCrowded(false);
            _modeEntity = Entity.Null;
            _poolRoot = null;
            _slots.Clear();
            _slotOf.Clear();
            _used.Clear();
            _fallingSlots.Clear();
            _wholeResting.Clear();
            _awake.Clear();
            _agents.Clear();
            _restPlaces.Clear();
            _shaded.Clear();
            _fallingBefore = 0;
            _config = null;
            _looks = null;
            _lookMaterial = null;
            CrowdCutMesh.Clear();
            CrowdHalfMesh.Clear();
            CrowdRagdoll.ClearHatHulls();
        }

        protected override void OnCreate()
        {
            _agents = new NativeList<Entity>(512, Allocator.Persistent);
            _gone = new NativeList<int>(16, Allocator.Persistent);

            // AgentDeath en WithAll: solo los muertos (componente activado).
            _waitingQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent, AgentDeath, LocalTransform, AgentVelocity>()
                .WithNone<AgentRagdolled>()
                .Build(this);

            _settingsQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdSimulationSettings>()
                .Build(this);

            _lyingQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<CrowdAgent, AgentDeath, AgentSettled, LocalTransform, AgentVelocity>()
                .WithNone<AgentRagdolled>()
                .Build(this);

            RequireForUpdate(_settingsQuery);
        }

        protected override void OnDestroy()
        {
            Shutdown();
            _agents.Dispose();
            _gone.Dispose();
        }

        protected override void OnUpdate()
        {
            if (_config == null)
            {
                return;
            }

            CrowdSimulationSettings settings = _settingsQuery.GetSingleton<CrowdSimulationSettings>();
            Shader.SetGlobalVector(DeathTintId, (Vector4)settings.DeathTint);
            Shader.SetGlobalVector(DeadTintId, (Vector4)settings.DeadTint);
            _jolts.Update(UnityEngine.Time.time);
            using (MarkerTurns.Auto()) _turns.Step();
            float deltaTime = SystemAPI.Time.DeltaTime;
            Camera camera = Camera.main;
            Vector3 cameraPosition = camera != null ? camera.transform.position : Vector3.zero;

            using (MarkerUpdateSlots.Auto()) UpdateSlots(settings, deltaTime);
            _dropped?.Update(EntityManager, (Vector4)settings.DeadTint, math.max(settings.DeathFadeDuration, 0.01f), deltaTime);
            ShadeNearestFalling(cameraPosition);
            SweepRestingByDistance(cameraPosition);
            using (MarkerNewDeaths.Auto())
            {
                _activations = 0;
                RagdollNewDeaths(settings, cameraPosition);
                GibFallenBodies(settings, cameraPosition); // Después de los recién muertos, que van antes.
                GibThrown();
                BreakPending();
            }
        }

        // ------------------------------------------------------------ Ragdolls en uso

        /// <summary>Lo apunta en los grupos que le tocan. Con el muñeco ya como va a estar (si se ha roto, roto).</summary>
        private void SetState(Slot slot, SlotState state)
        {
            if ((slot.State == SlotState.Falling) != (state == SlotState.Falling))
            {
                _turns.CountFalling(slot.Turn, state == SlotState.Falling ? 1 : -1);
            }

            slot.State = state;
            _used.Set(slot.Index, state != SlotState.Free);
            _fallingSlots.Set(slot.Index, state == SlotState.Falling);
            _awake.Set(slot.Index, state != SlotState.Free);
            _wholeResting.Set(slot.Index, state == SlotState.Resting && !slot.Ragdoll.IsBroken);
            if (state == SlotState.Resting && slot.Ragdoll.Hips != null)
            {
                _restPlaces[slot.Index] = slot.Ragdoll.Hips.position;
            }
        }

        private void SetAgent(Slot slot, Entity agent)
        {
            slot.Agent = agent;
            _agents[slot.Index] = agent;
        }

        /// <summary>Suelta los ragdolls cuyo peatón se destruyó por otro motivo (p. ej. al regenerar la población).</summary>
        private void ReleaseGone()
        {
            if (_used.Count == 0)
            {
                return;
            }

            _gone.Clear();
            new FindGoneJob { Entities = GetEntityStorageInfoLookup(), Agents = _agents.AsArray(), Gone = _gone }.Run();
            foreach (int index in _gone)
            {
                Release(_slots[index]);
            }
        }

        [BurstCompile]
        private struct FindGoneJob : IJob
        {
            [ReadOnly] public EntityStorageInfoLookup Entities;
            [ReadOnly] public NativeArray<Entity> Agents;
            public NativeList<int> Gone;

            public void Execute()
            {
                for (int i = 0; i < Agents.Length; i++)
                {
                    if (Agents[i] != Entity.Null && !Entities.Exists(Agents[i]))
                    {
                        Gone.Add(i);
                    }
                }
            }
        }

        private void UpdateSlots(in CrowdSimulationSettings settings, float deltaTime)
        {
            ReleaseGone();
            float fadeDuration = math.max(settings.DeathFadeDuration, 0.01f);
            float now = UnityEngine.Time.time;
            bool swarmed = _crowded && _fallingBefore > SwarmedFalling;
            int petrified = 0;
            float restConfirm = swarmed ? SwarmedRestConfirmTime : _crowded ? CrowdedRestConfirmTime : RestConfirmTime;
            float restSpeed = _config.RagdollRestSpeed * (swarmed ? SwarmedRestSpeed : 1f);
            int frame = UnityEngine.Time.frameCount;
            bool manyTinting = _crowded || _tinting > CrowdedFalling;
            _tinting = 0;
            ref WalkableHeightField street = ref SystemAPI.GetSingleton<CrowdEnvironment>().HeightField.Value;
            for (int index = _awake.Next(-1); index >= 0; index = _awake.Next(index))
            {
                Slot slot = _slots[index];
                int turn = frame + index + 1; // Los repartos en varios fotogramas, cada uno en el suyo.
                if (_jolts.Active && slot.Ragdoll.IsBroken)
                {
                    slot.Ragdoll.FollowCutStumps();
                }

                // Un cuerpo quieto con su color definitivo ya no necesita nada cada frame: con cientos en el suelo,
                // volver a teñirlos costaba más de 2 ms del hilo principal. Si está desmembrado (no puede pasar a la malla
                // VAT entera), además se cambia por un cadáver fijo y su ragdoll vuelve al pool.
                if (slot.State == SlotState.Resting && slot.TintFinal && settings.KeepBodies)
                {
                    if (slot.Ragdoll.IsBroken)
                    {
                        petrified += petrified < MaxPetrifiedPerFrame && Petrify(slot) ? 1 : 0;
                    }
                    else
                    {
                        _awake.Set(index, false); // Hasta que ceda su ragdoll o reviente.
                    }

                    continue;
                }

                if (slot.Limp && slot.Freed)
                {
                    Die(slot);
                }

                slot.Age = slot.Limp ? 0f : slot.Age + deltaTime;
                bool touched = slot.GreyRadius > 0f;
                bool inking = false; // Con la tinta aún abriéndose.
                if (touched)
                {
                    // Tocado por la Muerte: conserva su color salvo donde ya ha llegado la tinta.
                    if (slot.Ragdoll.TakeInkAnchor(out Transform inkBone, out Vector3 inkLocal))
                    {
                        // La puñalada ya ha calcado su herida: la tinta sale justo de ella.
                        if (slot.GreyBone != null && slot.CutLocal != Vector3.zero)
                        {
                            slot.CutLocal = inkBone.InverseTransformDirection(slot.GreyBone.TransformDirection(slot.CutLocal));
                        }

                        slot.GreyBone = inkBone;
                        slot.GreyLocal = inkLocal;
                        slot.InkKnown = false;
                    }

                    slot.GreyRadius = AgentGrey.Grow(slot.GreyRadius, deltaTime);
                    inking = slot.GreyRadius < AgentGrey.SettleRadius && slot.GreyBone != null;
                    slot.GreyRadius = inking ? slot.GreyRadius : 0f;
                    slot.Age = inking ? 0f : fadeDuration; // Si no, ya está gris entero.
                }

                // Gris del todo: su color ya no cambia. Se le pone una vez y no se le vuelve a poner cada frame (con decenas
                // cayendo a la vez, al disparar, se notaba); quieto, además, se salta entero (ver arriba).
                bool tintFinal = slot.GreyRadius <= 0f && slot.Age >= fadeDuration;
                _tinting += tintFinal ? 0 : 1;
                bool skipTint = manyTinting && !tintFinal && !slot.NearCamera && turn % 3 != 0;
                if ((!tintFinal || !slot.TintFinal) && !skipTint)
                {
                    // Mientras la tinta se abre conserva su color; ya cubierto entero lleva el gris del todo y el shader funde la tinta
                    // hacia él (ver AgentGrey.SettleDuration).
                    float4 tint = !touched ? math.lerp(slot.StartTint, settings.DeadTint, math.saturate(slot.Age / fadeDuration))
                        : inking && slot.GreyRadius < AgentGrey.MaxRadius ? slot.StartTint : settings.DeadTint;
                    using (MarkerTint.Auto()) Paint(slot, tint, inking);
                }

                slot.TintFinal = tintFinal;

                if (slot.State == SlotState.Falling)
                {
                    if ((_holes.Count > 0 || slot.Hole != null) && Carry(slot, deltaTime))
                    {
                        continue; // Ni se frena ni se da por quieto hasta que el agujero lo suelte.
                    }

                    if (slot.Limp)
                    {
                        Die(slot); // El agujero se cerró antes de que tuviera ragdoll, o no le alcanza.
                    }

                    slot.SimulationTime += deltaTime;
                    slot.Unchecked += deltaTime;
                    if (_crowded && turn % CrowdedCheckFrames != 0)
                    {
                        continue;
                    }

                    float elapsed = slot.Unchecked;
                    slot.Unchecked = 0f;
                    slot.Ragdoll.ReadVelocities();
                    if (!slot.Landed)
                    {
                        using (MarkerLanding.Auto()) StoreLanding(slot, false);
                    }

                    float speed;
                    using (MarkerBrake.Auto()) speed = slot.Ragdoll.BrakeOnGround(ref street, _crowded, swarmed);
                    slot.RestTime = speed < restSpeed ? slot.RestTime + elapsed : 0f;
                    slot.DriftTime += elapsed;
                    if (slot.DriftTime >= restConfirm)
                    {
                        slot.DriftTime = 0f;
                        slot.Settled = slot.Ragdoll.DriftSinceSample() < RestDrift;
                    }

                    // En lo alto del vuelo (una granada) el cuerpo parece quieto: si tiene una pieza en el aire no se
                    // congela, salvo que lleve el doble del tiempo máximo (que nada se quede simulando para siempre).
                    bool still = slot.RestTime >= restConfirm || slot.Settled
                                 || slot.SimulationTime >= _config.RagdollMaxSimulationTime;
                    if (still && now >= slot.NextHoldCheck)
                    {
                        slot.NextHoldCheck = now + HoldCheckInterval;
                        if (slot.SimulationTime < _config.RagdollMaxSimulationTime * 2f && slot.Ragdoll.IsAirborne(AirClearance))
                        {
                            continue;
                        }

                        if (!slot.Landed)
                        {
                            StoreLanding(slot, true); // Se paró en alto (un banco, encima de otros) o no llegó a parar.
                        }

                        if (MeasureFloating)
                        {
                            MeasureHold(slot, slot.RestTime >= restConfirm);
                        }

                        slot.Ragdoll.Hold();
                        SetState(slot, SlotState.Resting);
                        slot.RestTime = 0f;
                        slot.Settled = false;
                        StoreBodyPlacement(slot);
                    }

                    continue;
                }

                if (!settings.KeepBodies)
                {
                    // Se hunde en el suelo y desaparece con su peatón.
                    slot.RestTime += deltaTime;
                    slot.Ragdoll.Sink(SinkDepth * deltaTime / fadeDuration);
                    if (slot.RestTime >= fadeDuration)
                    {
                        RemoveBody(slot);
                    }
                }
            }
        }

        /// <summary>Le pone su color y, si la tinta se está abriendo, de dónde sale y hasta dónde llega.</summary>
        private static void Paint(Slot slot, float4 tint, bool inking)
        {
            Vector4 grey = Vector4.zero;
            Vector4 cut = Vector4.zero;
            if (inking)
            {
                // La raya del tajo gira con el hueso: sigue en su sitio aunque el cuerpo dé vueltas.
                bool still = slot.State == SlotState.Resting;
                if (!still || !slot.InkKnown)
                {
                    slot.InkPoint = slot.GreyBone.TransformPoint(slot.GreyLocal);
                    slot.InkNormal = slot.CutLocal != Vector3.zero ? slot.GreyBone.TransformDirection(slot.CutLocal) : Vector3.zero;
                    slot.InkKnown = still;
                }

                grey = new Vector4(slot.InkPoint.x, slot.InkPoint.y, slot.InkPoint.z, slot.GreyRadius);
                cut = slot.Touched ? new Vector4(0f, 0f, 0f, AgentCut.TouchMode)
                    : slot.CutLocal != Vector3.zero ? new Vector4(slot.InkNormal.x, slot.InkNormal.y, slot.InkNormal.z, 1f) : Vector4.zero;
            }

            slot.Ragdoll.SetTint(new Color(tint.x, tint.y, tint.z, tint.w), grey, cut);
        }

        /// <summary>
        /// Los cuerpos quietos lejos de la cámara dejan de proyectar sombra; al acercarse la recuperan. Con cientos de cuerpos partidos en el suelo (no tienen tope) es lo que más pesaba.
        /// </summary>
        private void SweepRestingByDistance(Vector3 cameraPosition)
        {
            if (UnityEngine.Time.time < _nextSweep)
            {
                return;
            }

            _nextSweep = UnityEngine.Time.time + SweepInterval;
            Corpses.Sweep(GetEntityStorageInfoLookup(), cameraPosition, ShadowlessDistance, DistanceHysteresis);
            int falling = _fallingSlots.Count;
            SetCrowded(Crowded(_crowded ? falling * 2 : falling)); // Para volver a lo normal tienen que quedar la mitad.
            _turns.SetCrowded(_crowded);
            float fallingNear = NearPhysicsDistance(falling);
            for (int index = _used.Next(-1); index >= 0; index = _used.Next(index))
            {
                Slot slot = _slots[index];
                if (slot.Ragdoll.Hips == null)
                {
                    continue;
                }

                float distance = Vector3.Distance(slot.State == SlotState.Resting ? _restPlaces[index] : slot.Ragdoll.Hips.position, cameraPosition);
                slot.NearCamera = distance < SmoothTintDistance;
                float nearPhysics = slot.Hole != null ? HoleInterpolatedDistance : fallingNear;
                if (slot.State == SlotState.Falling && distance < nearPhysics - DistanceHysteresis)
                {
                    _turns.KeepInStep(slot.Turn); // El jugador se ha acercado antes de que se pare.
                }

                slot.Ragdoll.CanInterpolate = _turns.InStep(slot.Turn);
                if (slot.State == SlotState.Falling)
                {
                    if (distance > nearPhysics + DistanceHysteresis)
                    {
                        slot.Ragdoll.SetFarPhysics(true);
                    }
                    else if (distance < nearPhysics - DistanceHysteresis)
                    {
                        slot.Ragdoll.SetFarPhysics(false, _crowded);
                    }
                    else if (_crowded)
                    {
                        slot.Ragdoll.SetFarPhysics(slot.Ragdoll.HasFarPhysics, true); // Entre medias: interpolado o no, como estuviera, pero barato.
                    }

                    if (!slot.Ragdoll.HasFarPhysics)
                    {
                        _turns.KeepInStep(slot.Turn);
                    }

                    continue;
                }

                if (distance > ShadowlessDistance + DistanceHysteresis)
                {
                    slot.Ragdoll.HideShadowsFar(true);
                }
                else if (distance < ShadowlessDistance - DistanceHysteresis)
                {
                    slot.Ragdoll.HideShadowsFar(false);
                }
            }
        }

        private void SetCrowded(bool crowded)
        {
            if (crowded != _crowded)
            {
                _crowded = crowded;
                UnityEngine.Time.fixedDeltaTime = crowded ? Mathf.Max(CrowdedStep, _normalStep) : _normalStep;
            }
        }

        /// <summary>Solo los <see cref="MaxShadowedFalling"/> muñecos cayendo más cercanos a la cámara proyectan sombra.</summary>
        private void ShadeNearestFalling(Vector3 cameraPosition)
        {
            _shaded.Clear();
            _fallingBefore = _fallingSlots.Count;
            for (int index = _fallingSlots.Next(-1); index >= 0; index = _fallingSlots.Next(index))
            {
                Slot slot = _slots[index];
                float distanceSq = (slot.Ragdoll.Hips.position - cameraPosition).sqrMagnitude;
                int place = _shaded.Count;
                while (place > 0 && _shaded[place - 1].distanceSq > distanceSq)
                {
                    place--;
                }

                if (place >= MaxShadowedFalling)
                {
                    slot.Ragdoll.CastShadows(false);
                    continue;
                }

                _shaded.Insert(place, (distanceSq, slot));
                if (_shaded.Count > MaxShadowedFalling)
                {
                    _shaded[MaxShadowedFalling].slot.Ragdoll.CastShadows(false);
                    _shaded.RemoveAt(MaxShadowedFalling);
                }
            }

            foreach ((float _, Slot slot) in _shaded)
            {
                slot.Ragdoll.CastShadows(true);
            }
        }

        /// <summary>
        /// Apunta en el peatón dónde ha caído su cuerpo, en cuanto está en el suelo y casi quieto. Después de
        /// <see cref="CrowdRagdoll.ReadVelocities"/>.
        /// </summary>
        private void StoreLanding(Slot slot, bool force)
        {
            if (slot.IsTwin || !EntityManager.HasComponent<AgentDeath>(slot.Agent))
            {
                return; // La mitad gemela de un partido de arriba abajo: lo apunta la principal, con las dos.
            }

            // Partido: cada mitad cae por su lado y las dos tienen que estar ya en el suelo.
            bool split = slot.Ragdoll.HalfCenters(out Vector3 center, out Vector3 upper, out float speed);
            bool halved = !split && slot.Twin != null && slot.Twin.State != SlotState.Free; // De arriba abajo: cada mitad es un muñeco.
            if (!split)
            {
                speed = slot.Ragdoll.ReadMeanSpeed;
                speed = halved ? Mathf.Max(speed, slot.Twin.Ragdoll.MeanSpeed()) : speed;
            }

            if (!force && speed > LandedSpeed)
            {
                return;
            }

            if (!split)
            {
                center = slot.Ragdoll.Center();
                upper = halved ? slot.Twin.Ragdoll.Center() : center;
                split = halved;
            }

            AgentDeath death = EntityManager.GetComponentData<AgentDeath>(slot.Agent);
            float scale = EntityManager.GetComponentData<LocalTransform>(slot.Agent).Scale;
            float landedTop = death.StartHeight + LandedHeight * scale;
            if (!force && (center.y > landedTop || upper.y > landedTop))
            {
                return;
            }

            slot.Landed = true;
            death.HasLanded = true;
            death.LandedCenter = center;
            death.LandedSplit = split;
            death.LandedUpperCenter = upper;
            EntityManager.SetComponentData(slot.Agent, death);
        }

        /// <summary>
        /// Guarda en el peatón dónde ha quedado su cuerpo: el segmento entre las dos piezas del ragdoll
        /// más alejadas entre sí (cabeza y pie, normalmente), alargado un poco porque las piezas están
        /// en el centro de cada hueso. Los vivos usan ese segmento para pasar por encima.
        /// </summary>
        private void StoreBodyPlacement(Slot slot)
        {
            Rigidbody[] bodies = slot.Ragdoll.Bodies;
            if (slot.IsTwin || bodies == null || bodies.Length < 2 || !EntityManager.HasComponent<AgentDeath>(slot.Agent))
            {
                return;
            }

            float2 a = float2.zero;
            float2 b = float2.zero;
            float bestSq = -1f;
            for (int i = 0; i < bodies.Length; i++)
            {
                for (int j = i + 1; j < bodies.Length; j++)
                {
                    Vector3 pi = bodies[i].position;
                    Vector3 pj = bodies[j].position;
                    float2 xi = new float2(pi.x, pi.z);
                    float2 xj = new float2(pj.x, pj.z);
                    float sq = math.distancesq(xi, xj);
                    if (sq > bestSq)
                    {
                        bestSq = sq;
                        a = xi;
                        b = xj;
                    }
                }
            }

            const float EndExtension = 1.15f;
            AgentDeath death = EntityManager.GetComponentData<AgentDeath>(slot.Agent);
            death.HasBodyPlacement = true;
            death.BodyCenter = 0.5f * (a + b);
            death.BodyHalfAxis = 0.5f * EndExtension * (b - a);
            EntityManager.SetComponentData(slot.Agent, death);
        }

        /// <summary>
        /// Un cuerpo desmembrado ya quieto y gris del todo se cambia por un cadáver fijo (<see cref="CrowdCorpses"/>) y su
        /// ragdoll vuelve al pool. No puede pasar a la malla VAT tumbada como los enteros (<see cref="LeaveBody"/>), y antes
        /// se quedaba su ragdoll para siempre: tras un rato con la guadaña había cientos y el pool crecía sin límite. El
        /// cadáver, como todo cuerpo quieto, no reacciona a balas ni explosiones. El peatón sigue con <see cref="AgentRagdolled"/> y sin dibujarse:
        /// para los demás sistemas sigue siendo un muerto con ragdoll ya en el suelo. False si aún no se puede (lo que
        /// llevaba puesto sigue rodando).
        /// </summary>
        private bool Petrify(Slot slot)
        {
            if (!slot.Ragdoll.Petrify(slot.Agent, Corpses))
            {
                return false;
            }

            Release(slot);
            return true;
        }

        private void Release(Slot slot)
        {
            if (slot.Twin != null && slot.Twin.Twin == slot)
            {
                slot.Twin.Twin = null;
            }

            slot.Twin = null;
            slot.IsTwin = false;
            LetGo(slot);
            slot.Ragdoll.Deactivate();
            SetState(slot, SlotState.Free);
            if (FindSlot(slot.Agent) == slot)
            {
                _slotOf.Remove(slot.Agent);
            }

            SetAgent(slot, Entity.Null);
        }

        private Slot FindSlot(Entity agent) => _slotOf.TryGetValue(agent, out Slot slot) ? slot : null;

        /// <summary>Quita el cuerpo del todo: destruye el peatón y libera su ragdoll.</summary>
        private void RemoveBody(Slot slot)
        {
            if (EntityManager.Exists(slot.Agent))
            {
                EntityManager.DestroyEntity(slot.Agent);
            }

            Release(slot);
        }

        private Slot CreateSlot()
        {
            CrowdRagdoll ragdoll = Object.Instantiate(_config.RagdollPrefab); // Sin padre: así puede cambiar de escena (ver Place).
            ragdoll.name = $"Ragdoll {_slots.Count:000}";
            ragdoll.gameObject.SetActive(false);
            if (_lookMaterial != null)
            {
                ragdoll.SetMaterial(_lookMaterial);
            }

            ragdoll.DrawWith(_dolls);
            _loosePieces.Add(ragdoll);

            var slot = new Slot { Index = _slots.Count, Ragdoll = ragdoll, State = SlotState.Free, Agent = Entity.Null };
            _slots.Add(slot);
            _agents.Add(Entity.Null);
            _restPlaces.Add(Vector3.zero);
            return slot;
        }

        /// <summary>Lo lleva a esa escena de física. Antes de activarlo: con la física en marcha habría que rehacerle las articulaciones.</summary>
        private void Place(Slot slot, int turn)
        {
            if (slot.Turn != turn)
            {
                slot.Ragdoll.gameObject.SetActive(false);
                _turns.Move(slot.Ragdoll.gameObject, turn);
                slot.Turn = turn;
            }

            slot.Ragdoll.CanInterpolate = _turns.InStep(turn);
        }

        /// <summary>
        /// Como <c>Physics.Raycast</c> contra todo lo sólido, contando también a los que caen en las otras escenas de física
        /// (ver <see cref="CrowdPhysicsTurns"/>), que paran una bala igual que los demás.
        /// </summary>
        public static bool RaycastSolid(Ray ray, out RaycastHit hit, float range)
        {
            bool solid = Physics.Raycast(ray, out hit, range, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            return RaycastApart(ray, ref hit, solid ? hit.distance : range) || solid;
        }

        /// <summary>Solo los de las otras escenas, si dan antes de esos metros.</summary>
        public static bool RaycastApart(Ray ray, ref RaycastHit hit, float range) => Current?._turns != null && Current._turns.Raycast(ray, range, ref hit);

        /// <summary>Dónde está ahora la cadera del ragdoll de ese peatón, si cae como ragdoll.</summary>
        public bool TryGetBodyPosition(Entity agent, out Vector3 hips)
        {
            Slot slot = FindSlot(agent);
            hips = slot != null ? slot.Ragdoll.Hips.position : default;
            return slot != null;
        }

        /// <summary>
        /// Como <see cref="TryGetBodyPosition"/>, y además a qué velocidad (m/s) se mueve el cuerpo entero
        /// (0 si ya está congelado en el suelo).
        /// </summary>
        public bool TryGetBodyMotion(Entity agent, out Vector3 hips, out float speed)
        {
            speed = 0f;
            if (!TryGetBodyPosition(agent, out hips))
            {
                return false;
            }

            Slot slot = FindSlot(agent);
            if (slot.State == SlotState.Falling)
            {
                speed = slot.Ragdoll.MeanSpeed();
            }

            return true;
        }

        // ------------------------------------------------------------ Muertes nuevas

        private void RagdollNewDeaths(in CrowdSimulationSettings settings, Vector3 cameraPosition)
        {
            if (_waitingQuery.IsEmpty)
            {
                return;
            }

            _candidates.Clear();
            using (var found = new NativeList<Candidate>(64, Allocator.TempJob))
            {
                new FindCandidatesJob { Camera = cameraPosition, Found = found }.Run(_waitingQuery);
                for (int i = 0; i < found.Length; i++)
                {
                    _candidates.Add(found[i]);
                }
            }

            // Los cortados primero (un partido por la mitad no puede caer entero con la animación horneada), luego los
            // de bala (se mata a uno apuntándole: se nota si no cae como muñeco) y, después, los más cercanos a la
            // cámara: son los que más se notan.
            _candidates.Sort((a, b) => a.Priority != b.Priority ? a.Priority.CompareTo(b.Priority) : a.DistanceSq.CompareTo(b.DistanceSq));
            int activations = 0;
            int falling = _fallingSlots.Count;
            for (int i = 0; i < _candidates.Count; i++)
            {
                Candidate candidate = _candidates[i];
                bool near = candidate.DistanceSq < RagdollDistance * RagdollDistance;
                if (candidate.Blasted && !candidate.Cut && !near && falling >= MaxFallingForBlasted)
                {
                    // Lejos y con demasiados cuerpos con física: el de la onda cae ya con la animación horneada (sin esperar a
                    // un ragdoll de pie). De cerca, nunca: ahí se muere siempre con ragdoll (ver RagdollDistance).
                    FallWithAnimation(candidate.Agent);
                    continue;
                }

                bool priority = candidate.Cut || candidate.Shot;
                if (!priority && !near && falling >= (candidate.Swallowed ? MaxFallingForSwallowed : MaxFallingForMassDeaths))
                {
                    FallWithAnimation(candidate.Agent);
                    continue;
                }

                if (!priority && activations >= MaxActivationsPerFrame)
                {
                    break; // Cortados y disparados no cuentan en el tope: son pocos por frame y tienen que ser muñecos.
                }

                // De cerca, como los de bala: si hace falta crece el pool o le quita el suyo a un cuerpo en el suelo más lejano.
                Slot slot;
                using (MarkerAcquire.Auto()) slot = AcquireSlot(cameraPosition, candidate.DistanceSq, candidate.Cut, candidate.Shot || candidate.Swallowed || near, near);
                if (slot == null)
                {
                    if (priority)
                    {
                        continue; // Pool al máximo y todos cayendo: lo reintenta el frame siguiente.
                    }

                    break; // Todos cayendo, o con cuerpos más cercanos: los demás caerán rígidos.
                }

                // Con muchísimos cayendo, los de lejos se reparten: la física de cada grupo va en un fotograma distinto.
                bool apart = !candidate.Swallowed && candidate.DistanceSq > CrowdedInterpolatedDistance * CrowdedInterpolatedDistance;
                Place(slot, apart ? _turns.Choose(slot.Turn, falling) : 0);
                StartRagdoll(slot, candidate.Agent, cameraPosition);
                activations++;
                _activations++;
                falling++;

                // Desde el primer paso: si caen muchos a la vez, solo los más cercanos con la física buena.
                float nearPhysics = candidate.Swallowed ? HoleInterpolatedDistance : NearPhysicsDistance(falling);
                slot.Ragdoll.SetFarPhysics(candidate.DistanceSq > nearPhysics * nearPhysics, Crowded(falling));
            }

            if (!_crowded && Crowded(falling))
            {
                _nextSweep = 0f; // Que el paso largo y el reparto empiecen ya, y no a mitad de la matanza.
            }
        }

        /// <summary>Renuncia al ragdoll: el muerto cae ya con su animación de muerte horneada (como en AgentDeathSystem).</summary>
        private void FallWithAnimation(Entity agent)
        {
            AgentDeath death = EntityManager.GetComponentData<AgentDeath>(agent);
            death.Rigid = true;
            death.Elapsed = 1e-4f;
            EntityManager.SetComponentData(agent, death);
        }

        /// <summary>Muertos recientes, ya preparados y a tiro de la cámara.</summary>
        [BurstCompile]
        private partial struct FindCandidatesJob : IJobEntity
        {
            public float3 Camera;
            public NativeList<Candidate> Found;

            private void Execute(Entity entity, in AgentDeath death, in LocalTransform transform)
            {
                float distanceSq = math.distancesq(transform.Position, Camera);
                // Elapsed > 0: AgentDeathSystem ya lo ha preparado (pose y dirección de caída).
                // Los cortados, a cualquier distancia: lejos se nota igual que caen enteros.
                // Los de bala también, a cualquier distancia: esperan su ragdoll (hasta medio segundo, ver AgentDeathSystem).
                bool cut = death.IsBroken;
                if (!death.Rigid && death.Elapsed > 0f && (cut || death.Shot || death.Swallowed || distanceSq < RagdollDistance * RagdollDistance))
                {
                    Found.Add(new Candidate { Agent = entity, DistanceSq = distanceSq, Cut = cut, Shot = death.Shot, Blasted = death.Blasted, Swallowed = death.Swallowed });
                }
            }
        }

        /// <summary>
        /// Un ragdoll libre, uno nuevo si aún cabe, o el del cuerpo en el suelo más lejano (si está más lejos que el nuevo).
        /// Los cuerpos partidos no ceden nunca el suyo (sin muñeco volverían a estar enteros). Para un cortado
        /// (<paramref name="cut"/>) siempre hay ragdoll: si no queda ninguno, el pool crece por encima de
        /// <see cref="CrowdRenderConfig.MaxRagdolls"/>. Para un muerto de bala (<paramref name="shot"/>), si no hay cuerpo
        /// en el suelo más lejano que él, el pool crece (hasta <see cref="ShotPoolGrowth"/> veces el máximo; pasado eso
        /// le quita el suyo al más lejano aunque esté más cerca, o espera al frame siguiente si todos están cayendo).
        /// Uno cercano a la cámara (<paramref name="near"/>) también lo tiene siempre, como un cortado: con el pool lleno
        /// de cuerpos partidos (que no ceden el suyo, y la guadaña deja cientos) se quedaba congelado esperando y acababa
        /// cayendo con la animación horneada.
        /// </summary>
        private Slot AcquireSlot(Vector3 cameraPosition, float newDistanceSq, bool cut, bool shot, bool near)
        {
            int free = _used.FirstMissing();
            if (free < _slots.Count)
            {
                return _slots[free];
            }

            int farthestIndex = -1;
            int keepableIndex = -1;
            bool keepableFinal = false;
            float farthestDistanceSq = -1f;
            float keepableDistanceSq = -1f;
            for (int index = _wholeResting.Next(-1); index >= 0; index = _wholeResting.Next(index))
            {
                float distanceSq = (_restPlaces[index] - cameraPosition).sqrMagnitude;
                if (distanceSq > farthestDistanceSq)
                {
                    farthestIndex = index;
                    farthestDistanceSq = distanceSq;
                }

                // De los que ya se pueden quedar tal y como cayeron (KeepWhole), antes los que están grises del todo.
                if ((distanceSq > keepableDistanceSq || !keepableFinal) && _slots[index].Ragdoll.CanPetrify
                    && (_slots[index].TintFinal == keepableFinal ? distanceSq > keepableDistanceSq : _slots[index].TintFinal))
                {
                    keepableIndex = index;
                    keepableFinal = _slots[index].TintFinal;
                    keepableDistanceSq = distanceSq;
                }
            }

            Slot farthest = farthestIndex >= 0 ? _slots[farthestIndex] : null;

            if (_slots.Count < _config.MaxRagdolls)
            {
                return CreateSlot();
            }

            if ((cut || near) && farthest == null)
            {
                // Un cortado no puede caer entero, y de cerca se muere siempre con ragdoll: mejor uno de más.
                return CreateSlot();
            }

            if (shot && (farthest == null || farthestDistanceSq < newDistanceSq)
                && _slots.Count < _config.MaxRagdolls * ShotPoolGrowth)
            {
                // Uno de bala no cae con la animación: mejor un ragdoll de más que quitárselo a un cuerpo más cercano.
                return CreateSlot();
            }

            if (farthest == null || (!cut && !shot && farthestDistanceSq < newDistanceSq))
            {
                return null;
            }

            // Mejor uno que se quede como cayó, aunque esté más cerca: no cambia nada a la vista.
            Slot giver = keepableIndex >= 0 ? _slots[keepableIndex] : farthest;
            LeaveBody(giver, cameraPosition);
            return giver;
        }

        /// <summary>
        /// Cuerpos enteros que se quedan tal y como cayeron después de ceder su ragdoll, además de los que aún lo tienen: los más
        /// cercanos a la cámara. Los demás se ven de lejos y pasan a la malla VAT tumbada, que ahí se dibuja con muchos menos
        /// triángulos.
        /// </summary>
        private const int MaxKeptWhole = 1024;

        /// <summary>
        /// El cuerpo cede su ragdoll y se queda en el mismo sitio y en la misma postura (<see cref="KeepWhole"/>) o, si está más
        /// lejos que los que se guardan así, como malla VAT tumbada (el final de una animación de muerte).
        /// </summary>
        private void LeaveBody(Slot slot, Vector3 cameraPosition)
        {
            Entity agent = slot.Agent;
            if (EntityManager.Exists(agent))
            {
                AgentDeath death = EntityManager.GetComponentData<AgentDeath>(agent);
                LocalTransform transform = EntityManager.GetComponentData<LocalTransform>(agent);
                Vector3 hips = slot.Ragdoll.Hips.position;
                var random = new Unity.Mathematics.Random(math.hash(new int2(agent.Index, agent.Version)) | 1u);
                slot.Ragdoll.LyingPose(out Vector3 toHeadFlat, out bool faceUp);
                float3 along = math.normalizesafe(new float3(toHeadFlat.x, 0f, toHeadFlat.z));
                if (math.lengthsq(along) < 0.5f)
                {
                    along = math.cross(death.FallAxis, new float3(0f, 1f, 0f));
                }

                // A la altura del suelo de donde ha quedado, no de donde murió, y siguiendo la cuesta: lanzado por un golpe unos
                // metros más abajo, se quedaba flotando (y más arriba, hundido).
                const float HalfBody = 0.9f;
                float half = HalfBody * transform.Scale;
                var middle = new float2(hips.x, hips.z);
                ref WalkableHeightField street = ref SystemAPI.GetSingleton<CrowdEnvironment>().HeightField.Value;
                float feetGround = street.SampleHeight(middle - along.xz * half);
                float headGround = street.SampleHeight(middle + along.xz * half);
                float ground = math.max(street.SampleHeight(middle), 0.5f * (feetGround + headGround));
                float slope = math.atan2(headGround - feetGround, 2f * half);

                death.FallAxis = math.cross(new float3(0f, 1f, 0f), along);
                quaternion tilt = quaternion.AxisAngle(death.FallAxis, -slope);
                if (_lying.Count > 0 && EntityManager.HasComponent<AgentAnimationPhase>(agent))
                {
                    // El final de una animación de muerte: tumbado de verdad. Con la postura de andar girada (lo que se hacía
                    // antes) quedaba tieso, con una pierna y los brazos en el aire.
                    int clip = _lying.Pick(faceUp, random.NextUInt());
                    float3 head = _lying.Head(clip);
                    float turn = math.atan2(along.x, along.z) - math.atan2(head.x, head.z);
                    transform.Rotation = math.mul(tilt, quaternion.RotateY(turn));
                    transform.Position = new float3(hips.x, ground, hips.z) - math.rotate(transform.Rotation, _lying.Center(clip) * transform.Scale);
                    death.DeathClip = clip;
                    EntityManager.SetComponentData(agent, new AgentAnimationPhase { Value = 2f + 2f * clip });
                }
                else
                {
                    transform.Rotation = math.mul(tilt, math.mul(quaternion.AxisAngle(death.FallAxis, 0.5f * math.PI), death.StartRotation));
                    transform.Position = new float3(hips.x, ground + AdvanceDyingAgentsJob.LyingLift * transform.Scale, hips.z)
                        - math.rotate(tilt, along) * half;
                }

                death.Rigid = true;
                death.Elapsed = 1000f; // Ya en el suelo y apagado.
                EntityManager.SetComponentData(agent, death);
                EntityManager.SetComponentData(agent, transform);
                if (EntityManager.HasComponent<AgentTint>(agent))
                {
                    EntityManager.SetComponentData(agent, new AgentTint { Value = _settingsQuery.GetSingleton<CrowdSimulationSettings>().DeadTint });
                }

                if (EntityManager.HasComponent<AgentGrey>(agent))
                {
                    EntityManager.SetComponentData(agent, new AgentGrey());
                }

                if (EntityManager.HasComponent<AgentCut>(agent))
                {
                    EntityManager.SetComponentData(agent, new AgentCut());
                }

                if (!KeepWhole(slot, cameraPosition))
                {
                    EntityManager.RemoveComponent<AgentRagdolled>(agent); // Desde ahora lo dibuja la multitud.
                }
            }

            Release(slot);
        }

        /// <summary>
        /// El cuerpo que cede su ragdoll deja en el sitio un cadáver fijo con su postura exacta (<see cref="CrowdCorpses"/>).
        /// Si ya hay demasiados, el más lejano a la cámara pasa a la malla tumbada, que tiene preparada desde que cedió el suyo.
        /// False si el más lejano es este o si lo que llevaba puesto aún rueda.
        /// </summary>
        private bool KeepWhole(Slot slot, Vector3 cameraPosition)
        {
            if (slot.IsTwin || slot.Twin != null || !slot.Ragdoll.CanPetrify)
            {
                return false;
            }

            if (Corpses.WholeCount >= MaxKeptWhole)
            {
                int farthest = Corpses.FarthestWhole(cameraPosition, (slot.Ragdoll.Hips.position - cameraPosition).sqrMagnitude);
                if (farthest < 0)
                {
                    return false;
                }

                Entity gone = Corpses.TakeWhole(farthest);
                if (EntityManager.Exists(gone))
                {
                    EntityManager.RemoveComponent<AgentRagdolled>(gone);
                }
            }

            float4 dead = _settingsQuery.GetSingleton<CrowdSimulationSettings>().DeadTint;
            slot.Ragdoll.SetTint(new Color(dead.x, dead.y, dead.z, dead.w)); // Todos los cadáveres llevan el mismo gris.
            return slot.Ragdoll.Petrify(slot.Agent, Corpses, whole: true);
        }

        private static readonly ProfilerMarker MarkerTurns = new ProfilerMarker("Ragdoll.PhysicsTurns");
        private static readonly ProfilerMarker MarkerUpdateSlots = new ProfilerMarker("Ragdoll.UpdateSlots");
        private static readonly ProfilerMarker MarkerFirstUses = new ProfilerMarker("Ragdoll.FirstUses");
        private static readonly ProfilerMarker MarkerTint = new ProfilerMarker("Ragdoll.Tint");
        private static readonly ProfilerMarker MarkerLanding = new ProfilerMarker("Ragdoll.Landing");
        private static readonly ProfilerMarker MarkerBrake = new ProfilerMarker("Ragdoll.Brake");
        private static readonly ProfilerMarker MarkerNewDeaths = new ProfilerMarker("Ragdoll.NewDeaths");
        private static readonly ProfilerMarker MarkerAcquire = new ProfilerMarker("Ragdoll.AcquireSlot");
        private static readonly ProfilerMarker MarkerDress = new ProfilerMarker("Ragdoll.Dress");
        private static readonly ProfilerMarker MarkerActivate = new ProfilerMarker("Ragdoll.Activate");
        private static readonly ProfilerMarker MarkerBreak = new ProfilerMarker("Ragdoll.Break");
        private static readonly ProfilerMarker MarkerApply = new ProfilerMarker("Ragdoll.ApplyBreak");
        private static readonly ProfilerMarker MarkerPlan = new ProfilerMarker("Ragdoll.PlanBreak");
        private static readonly ProfilerMarker MarkerGrey = new ProfilerMarker("Ragdoll.StartGrey");

        private readonly List<(CrowdRagdoll Ragdoll, DismemberPlan Plan, DismemberCause Cause, Vector3 Velocity, uint Seed)> _pendingBreaks =
            new List<(CrowdRagdoll, DismemberPlan, DismemberCause, Vector3, uint)>();

        /// <summary>
        /// Decide cómo se rompe el muñeco recién soltado, pero lo rompe después (<see cref="BreakPending"/>), con los demás
        /// de este frame: así las mallas cortadas que falten se hacen todas a la vez en varios hilos, en vez de una tras
        /// otra en el principal (un tajo que partía a cinco paraba el juego 30-60 ms).
        /// </summary>
        private void PlanBreak(Slot slot, DismemberCause cause, Vector3 point, Vector3 normal, Vector3 velocity, uint seed)
        {
            DismemberPlan plan = slot.Ragdoll.PlanDismember(cause, point, normal, seed);
            if (!plan.IsEmpty)
            {
                _pendingBreaks.Add((slot.Ragdoll, plan, cause, velocity, seed));
            }
        }

        /// <summary>Rompe los muñecos de <see cref="PlanBreak"/>, en el mismo frame en que caen (antes de la física).</summary>
        private void BreakPending()
        {
            if (_pendingBreaks.Count == 0)
            {
                return;
            }

            using (MarkerBreak.Auto())
            {
                CrowdCutMesh.BuildRequested();
                foreach ((CrowdRagdoll ragdoll, DismemberPlan plan, DismemberCause cause, Vector3 velocity, uint seed) in _pendingBreaks)
                {
                    if (ragdoll != null)
                    {
                        using (MarkerApply.Auto()) ragdoll.Dismember(plan, cause, velocity, seed);
                    }
                }
            }

            _pendingBreaks.Clear();
        }

        private void StartRagdoll(Slot slot, Entity agent, Vector3 cameraPosition)
        {
            AgentDeath death = EntityManager.GetComponentData<AgentDeath>(agent);
            ActivateBody(slot, agent, death, death.Halved ? -1 : 0);
            using (MarkerGrey.Auto()) StartGrey(slot, agent);

            // Partido de arriba abajo: la mitad derecha es otro muñeco, en la misma pose y con la misma tinta.
            if (death.Halved && slot.Ragdoll.HalfSide != 0)
            {
                LocalTransform transform = EntityManager.GetComponentData<LocalTransform>(agent);
                float distanceSq = ((Vector3)transform.Position - cameraPosition).sqrMagnitude;
                Slot twin = AcquireSlot(cameraPosition, distanceSq, true, true, true);
                if (twin != null && twin != slot)
                {
                    Place(twin, slot.Turn);
                    ActivateBody(twin, agent, death, 1);
                    twin.IsTwin = true;
                    twin.Twin = slot;
                    slot.Twin = twin;
                    twin.GreyRadius = slot.GreyRadius;
                    twin.Touched = slot.Touched;
                    twin.GreyBone = null;
                    if (slot.GreyBone != null)
                    {
                        // El mismo hueso en el otro muñeco (los dos son el mismo prefab: mismo orden de piezas).
                        int index = System.Array.IndexOf(slot.Ragdoll.Bodies, slot.GreyBone.GetComponent<Rigidbody>());
                        twin.GreyBone = index >= 0 ? twin.Ragdoll.Bodies[index].transform : null;
                        twin.GreyLocal = slot.GreyLocal;
                        twin.CutLocal = slot.CutLocal;
                    }

                    if (twin.GreyBone == null)
                    {
                        twin.GreyRadius = 0f;
                    }
                }
            }

            // La malla VAT deja de dibujarse; el peatón sigue existiendo (recuento, obstáculo, órdenes).
            EntityManager.AddComponentData(agent, new AgentRagdolled { Slot = slot.Index });
        }

        /// <summary>
        /// Pone el muñeco del slot en el sitio y la pose del muerto, lo suelta a la física y lo rompe según lo que le mató.
        /// <paramref name="half"/>: 0 entero (o roto como diga su muerte); -1 / 1, la mitad izquierda / derecha de un
        /// partido de arriba abajo.
        /// </summary>
        private void ActivateBody(Slot slot, Entity agent, AgentDeath death, int half)
        {
            LocalTransform transform = EntityManager.GetComponentData<LocalTransform>(agent);
            float2 walkVelocity = EntityManager.GetComponentData<AgentVelocity>(agent).Value;
            float4 tint = EntityManager.HasComponent<AgentTint>(agent)
                ? EntityManager.GetComponentData<AgentTint>(agent).Value
                : new float4(1f);

            // Hacia donde cae: el eje de caída es arriba × dirección, así que dirección = eje × arriba.
            float3 fallDirection = math.normalizesafe(math.cross(death.FallAxis, new float3(0f, 1f, 0f)));
            float3 push = death.HasImpact ? float3.zero : fallDirection * _config.RagdollPush;

            var feet = new Vector3(transform.Position.x, death.StartHeight, transform.Position.z);
            DressBody(slot, agent, half <= 0);

            using (MarkerActivate.Auto())
            {
                slot.Ragdoll.Activate(
                    feet,
                    death.StartRotation,
                    transform.Scale,
                    death.WalkPhase,
                    new Vector3(walkVelocity.x, 0f, walkVelocity.y),
                    push,
                    new Color(tint.x, tint.y, tint.z, tint.w));
                _loosePieces.Follow(slot.Index);
            }

            if (_dropped != null && half <= 0 && EntityManager.HasComponent<AgentAction>(agent))
            {
                // La tinta aún está en el peatón: StartGrey se la pasa al muñeco después.
                float4 grey = EntityManager.HasComponent<AgentGrey>(agent) ? EntityManager.GetComponentData<AgentGrey>(agent).Value : float4.zero;
                float4 cut = EntityManager.HasComponent<AgentCut>(agent) ? EntityManager.GetComponentData<AgentCut>(agent).Value : float4.zero;
                _dropped.Drop(agent, EntityManager.GetComponentData<AgentAction>(agent).Variant, death.WalkPhase,
                    Matrix4x4.TRS(feet, math.normalizesafe(death.StartRotation), Vector3.one * transform.Scale),
                    (Vector3)(push + (death.HasImpact ? death.ImpactVelocity * 0.4f : float3.zero)),
                    (Vector4)tint, grey, cut);
            }

            if (death.HasImpact)
            {
                slot.Ragdoll.ApplyImpact(death.ImpactPoint, death.ImpactVelocity);
                // Roto según lo que lo mató (ver DismemberPlanner): el tajo corta todo lo que cruza el plano de la hoja por
                // donde le dio, en limpio; el búmeran, la parte por la que pasó; la granada de cerca lo revienta en trozos
                // desgarrados. Con la semilla del peatón: la misma muerte acaba siempre igual.
                uint seed = math.hash(new int2(agent.Index, agent.Version));
                using var planMarker = MarkerPlan.Auto();
                if (half != 0)
                {
                    slot.Ragdoll.Halve(half, seed + (half > 0 ? 1u : 0u));
                }
                else if (death.IsCut)
                {
                    PlanBreak(slot, DismemberCause.Slash, death.ImpactPoint, death.CutNormal, death.ImpactVelocity, seed);
                }
                else if (death.Gibbed)
                {
                    PlanBreak(slot, DismemberCause.Blast, death.ImpactPoint, Vector3.zero, death.ImpactVelocity, seed);
                }
                else if (death.Severed)
                {
                    PlanBreak(slot, DismemberCause.Sever, death.ImpactPoint, Vector3.zero, death.ImpactVelocity, seed);
                }
            }

            slot.SimulationTime = 0f;
            slot.Limp = EntityManager.HasComponent<AgentLimp>(agent) && EntityManager.IsComponentEnabled<AgentLimp>(agent);
            slot.Freed = false;
            SetState(slot, SlotState.Falling);
            SetAgent(slot, agent);
            slot.NearCamera = true;
            if (half <= 0)
            {
                _slotOf[agent] = slot;
            }

            slot.Age = 0f;
            slot.TintFinal = false;
            slot.RestTime = 0f;
            slot.DriftTime = 0f;
            slot.Unchecked = 0f;
            slot.Settled = false;
            slot.StartTint = tint;
            slot.Landed = false;
            slot.Twin = null;
            slot.IsTwin = false;
        }

        /// <summary>
        /// El cuerpo, el sombrero, las gafas y los colores de ese peatón. Sin <paramref name="loose"/>, ni sombrero ni gafas: de
        /// los dos muñecos de un partido por la mitad solo los lleva uno, que si no salían dos sombreros.
        /// </summary>
        private void DressBody(Slot slot, Entity agent, bool loose)
        {
            if (_looks != null && EntityManager.HasComponent<AgentLook>(agent))
            {
                int silhouette = EntityManager.GetComponentData<AgentSilhouette>(agent).Index;
                using var dress = MarkerDress.Auto();
                bool limp = EntityManager.HasComponent<AgentLimp>(agent) && EntityManager.IsComponentEnabled<AgentLimp>(agent);
                slot.Ragdoll.Dress(limp ? _looks.LimpBody(silhouette) : _looks.FallenBody(silhouette), loose ? _looks.LooseHat(silhouette) : null, loose ? _looks.LooseGlasses(silhouette) : null, EntityManager.GetComponentData<AgentLook>(agent).Value);
            }
        }

        // ------------------------------------------------------------ Granadas sobre los ya caídos

        /// <summary>Cadáveres que revienta como mucho una granada: los más cercanos al centro.</summary>
        private const int MaxBodiesPerBlast = 12;

        /// <summary>
        /// Lo mismo para cada bala maldita. Son más de diez por segundo: pocos por bala y, con tantos cuerpos cayendo ya
        /// (<see cref="MaxFallingForShotBodies"/>), ninguno: se quedan quietos. Así disparar a un
        /// montón de muertos no hunde los fotogramas. Eran 2 y 16: se subieron para que revienten más a menudo.
        /// </summary>
        private const int MaxBodiesPerShot = 3;
        private const int MaxFallingForShotBodies = 24;

        /// <summary>Muertos sin ragdoll (malla VAT tumbada) a los que se les pone uno como mucho por frame para reventarlos.</summary>
        private const int MaxLyingPerFrame = 6;

        /// <summary>Frames que dura el reparto de una granada; el primero espera a sus víctimas, que caen en el siguiente.</summary>
        private const int BodyBlastFrames = 5;

        /// <summary>Metros por encima o por debajo de la explosión en los que un cadáver ya no cuenta (otro nivel).</summary>
        private const float BodyBlastHeight = 2f;

        /// <summary>Lo que puede moverse (m) un cuerpo mientras se queda quieto: su sitio se apunta justo al pararlo.</summary>
        private const float RestPlaceSlack = 0.25f;

        /// <summary>
        /// Radio (m) de la tinta desde el que un cuerpo ya puede reventar: a segundo y medio de morir, más o menos cuando se queda
        /// quieto. Antes había que esperar a que estuviera gris del todo, unos cinco segundos, y mientras no le pasaba nada.
        /// </summary>
        private const float InkCoversPieces = 0.9f;

        private sealed class BodyBlast
        {
            public float3 Center;
            public float Radius;
            public float Speed;
            public float Lift;
            public int Left;
            public int MaxFalling;
            public int Frame;
        }

        private struct FallenBody
        {
            public float DistanceSq;
            public Entity Agent;
            public float3 Center;

            /// <summary>Su ragdoll, si aún lo tiene; -1 = malla VAT tumbada o cadáver fijo.</summary>
            public int Slot;

            /// <summary>Su sitio en <see cref="Corpses"/>, si se quedó entero al ceder su ragdoll; -1 = no está ahí.</summary>
            public int Corpse;
        }

        private readonly List<BodyBlast> _bodyBlasts = new List<BodyBlast>();
        private readonly List<FallenBody> _fallen = new List<FallenBody>();
        private EntityQuery _lyingQuery;
        private int _activations;
        private static readonly ProfilerMarker MarkerGibFallen = new ProfilerMarker("Ragdoll.GibFallen");

        /// <summary>
        /// Una granada o, con <paramref name="shot"/>, una bala maldita: los cadáveres enteros a menos de
        /// <paramref name="radius"/> del centro salen en trozos, con un tope por explosión (<see cref="MaxBodiesPerBlast"/>,
        /// <see cref="MaxBodiesPerShot"/>). Es lo único que mueve a un muerto, y una sola vez: los ya rotos
        /// no se tocan y los que quedan fuera del tope siguen quietos.
        /// </summary>
        public void GibBodies(float3 center, float radius, float speed, float lift, bool shot = false)
        {
            if (_config != null && radius > 0f)
            {
                _bodyBlasts.Add(new BodyBlast
                {
                    Center = center,
                    Radius = radius,
                    Speed = speed,
                    Lift = lift,
                    Left = shot ? MaxBodiesPerShot : MaxBodiesPerBlast,
                    MaxFalling = shot ? MaxFallingForShotBodies : MaxFallingForMassDeaths,
                });
            }
        }

        private void GibFallenBodies(in CrowdSimulationSettings settings, Vector3 cameraPosition)
        {
            if (_bodyBlasts.Count == 0)
            {
                return;
            }

            using var marker = MarkerGibFallen.Auto();
            int falling = _fallingSlots.Count;
            int lyingLeft = math.min(MaxLyingPerFrame, MaxActivationsPerFrame - _activations);
            for (int i = _bodyBlasts.Count - 1; i >= 0; i--)
            {
                BodyBlast blast = _bodyBlasts[i];
                if (blast.Frame++ > 0)
                {
                    GibFallenBodies(blast, settings, cameraPosition, ref falling, ref lyingLeft);
                }

                if (blast.Left <= 0 || blast.Frame >= BodyBlastFrames)
                {
                    _bodyBlasts.RemoveAt(i);
                }
            }
        }

        private void GibFallenBodies(BodyBlast blast, in CrowdSimulationSettings settings, Vector3 cameraPosition, ref int falling, ref int lyingLeft)
        {
            if (falling >= blast.MaxFalling)
            {
                return; // No cabe ninguno: ni se buscan. Con balas malditas hay varias explosiones a la vez en cada frame.
            }

            _fallen.Clear();
            float radiusSq = blast.Radius * blast.Radius;
            float reach = blast.Radius + RestPlaceSlack;
            for (int i = _wholeResting.Next(-1); i >= 0; i = _wholeResting.Next(i))
            {
                if (math.distancesq(((float3)_restPlaces[i]).xz, blast.Center.xz) > reach * reach)
                {
                    continue;
                }

                Slot slot = _slots[i];
                // Con la tinta recién abierta no. Al romperse deja de medirse desde la herida y se mide desde los cortes: hasta que cubre
                // trozos enteros se vería encoger.
                bool inked = slot.TintFinal || slot.Touched || slot.GreyRadius <= 0f || slot.GreyRadius >= InkCoversPieces;
                if (!inked || slot.Ragdoll.Hips == null)
                {
                    continue;
                }

                float3 hips = slot.Ragdoll.Hips.position;
                float distanceSq = math.distancesq(hips.xz, blast.Center.xz);
                if (distanceSq < radiusSq && math.abs(hips.y - blast.Center.y) < BodyBlastHeight)
                {
                    _fallen.Add(new FallenBody { DistanceSq = distanceSq, Agent = slot.Agent, Center = hips, Slot = i, Corpse = -1 });
                }
            }

            for (int i = lyingLeft > 0 ? Corpses.WholeCount - 1 : -1; i >= 0; i--)
            {
                CrowdCorpse corpse = Corpses.Whole(i, out int site);
                float distanceSq = math.distancesq(corpse.Hips.xz, blast.Center.xz);
                if (distanceSq < radiusSq && math.abs(corpse.Hips.y - blast.Center.y) < BodyBlastHeight && EntityManager.Exists(corpse.Agent))
                {
                    _fallen.Add(new FallenBody { DistanceSq = distanceSq, Agent = corpse.Agent, Center = corpse.Hips, Slot = -1, Corpse = site });
                }
            }

            if (lyingLeft > 0 && !_lyingQuery.IsEmpty)
            {
                using var found = new NativeList<FallenBody>(32, Allocator.TempJob);
                new FindLyingJob { Lying = _lying, Center = blast.Center, Radius = blast.Radius, Found = found }.Run(_lyingQuery);
                for (int i = 0; i < found.Length; i++)
                {
                    _fallen.Add(found[i]);
                }
            }

            _fallen.Sort((a, b) => a.DistanceSq.CompareTo(b.DistanceSq));
            foreach (FallenBody body in _fallen)
            {
                if (blast.Left <= 0 || falling >= blast.MaxFalling)
                {
                    return; // Con muchos cayendo ya, los recién muertos van antes.
                }

                Slot slot;
                if (body.Slot >= 0)
                {
                    slot = _slots[body.Slot];
                    if (slot.State != SlotState.Resting || slot.Agent != body.Agent)
                    {
                        continue; // Acaba de ceder su ragdoll a otro.
                    }

                    if (math.distancesq(body.Center, (float3)cameraPosition) < InterpolatedDistance * InterpolatedDistance)
                    {
                        _turns.KeepInStep(slot.Turn); // Sus trozos se ven de cerca: van interpolados.
                    }

                    slot.Ragdoll.CanInterpolate = _turns.InStep(slot.Turn);
                    slot.Ragdoll.Loosen();
                }
                else
                {
                    if (lyingLeft <= 0)
                    {
                        continue;
                    }

                    // Solo un ragdoll libre o el de un cuerpo más lejano: por un cadáver no crece el pool más allá del máximo.
                    slot = AcquireSlot(cameraPosition, math.distancesq(body.Center, (float3)cameraPosition), false, false, false);
                    if (slot == null)
                    {
                        continue;
                    }

                    if (body.Corpse >= 0)
                    {
                        Corpses.TakeWhole(body.Corpse); // Si acaba de pasar a la malla tumbada, ya no está.
                    }

                    Place(slot, 0);
                    LayRagdoll(slot, body.Agent);
                    lyingLeft--;
                }

                GibBody(slot, body, blast, settings);
                blast.Left--;
                falling++;
                float nearPhysics = NearPhysicsDistance(falling);
                float cameraDistanceSq = math.distancesq(body.Center, (float3)cameraPosition);
                slot.Ragdoll.SetFarPhysics(cameraDistanceSq > nearPhysics * nearPhysics, Crowded(falling));
            }
        }

        /// <summary>
        /// Pone un ragdoll donde está la malla VAT tumbada de ese muerto. Se tumba sobre
        /// el sitio y hacia donde apunta la cabeza en su animación de muerte (ver <see cref="CrowdLyingPoses"/>), que no es su postura exacta: el fuego y la sangre de la granada tapan el cambio.
        /// </summary>
        private void LayRagdoll(Slot slot, Entity agent)
        {
            AgentDeath death = EntityManager.GetComponentData<AgentDeath>(agent);
            LocalTransform transform = EntityManager.GetComponentData<LocalTransform>(agent);
            float4 tint = _settingsQuery.GetSingleton<CrowdSimulationSettings>().DeadTint;
            Vector3 position = transform.Position;
            Quaternion rotation = transform.Rotation;
            if (math.mul(transform.Rotation, new float3(0f, 1f, 0f)).y > 0.5f)
            {
                float3 along = math.cross(death.FallAxis, new float3(0f, 1f, 0f));
                float3 center = transform.Position;
                if (_lying.Count > 0)
                {
                    int clip = math.clamp(death.DeathClip, 0, _lying.Count - 1);
                    along = math.rotate(transform.Rotation, _lying.Head(clip));
                    along = math.normalizesafe(new float3(along.x, 0f, along.z), new float3(0f, 0f, 1f));
                    center += math.rotate(transform.Rotation, _lying.Center(clip) * transform.Scale);
                }

                rotation = math.mul(quaternion.AxisAngle(math.cross(new float3(0f, 1f, 0f), along), 0.5f * math.PI), death.StartRotation);
                position = center + new float3(0f, AdvanceDyingAgentsJob.LyingLift * transform.Scale, 0f) - along * (0.9f * transform.Scale);
            }

            DressBody(slot, agent, true);
            using (MarkerActivate.Auto())
            {
                slot.Ragdoll.Activate(position, rotation, transform.Scale, death.WalkPhase, Vector3.zero, Vector3.zero,
                    new Color(tint.x, tint.y, tint.z, tint.w));
                _loosePieces.Follow(slot.Index);
            }

            SetAgent(slot, agent);
            slot.Limp = false;
            slot.NearCamera = true;
            _slotOf[agent] = slot;
            slot.GreyRadius = 0f;
            slot.GreyBone = null;
            slot.CutLocal = Vector3.zero;
            slot.InkKnown = false;
            slot.Touched = false;
            slot.Twin = null;
            slot.IsTwin = false;
            EntityManager.AddComponentData(agent, new AgentRagdolled { Slot = slot.Index });
        }

        /// <summary>Revienta un cadáver que ya tiene su ragdoll suelto: el empujón desde el centro y los trozos.</summary>
        private void GibBody(Slot slot, in FallenBody body, BodyBlast blast, in CrowdSimulationSettings settings)
        {
            uint seed = math.hash(new int2(body.Agent.Index, body.Agent.Version));
            var random = new Unity.Mathematics.Random(seed | 1u);
            float2 away = math.normalizesafe(body.Center.xz - blast.Center.xz, random.NextFloat2Direction());
            float strength = blast.Speed * random.NextFloat(0.85f, 1.15f) * (1f - 0.55f * math.saturate(math.sqrt(body.DistanceSq) / blast.Radius));
            Vector3 velocity = new float3(away.x, blast.Lift * random.NextFloat(0.8f, 1.3f), away.y) * strength;
            slot.Ragdoll.ApplyImpact(body.Center, velocity);
            PlanBreak(slot, DismemberCause.Blast, body.Center, Vector3.zero, velocity, seed);

            SetState(slot, SlotState.Falling);
            if (slot.TintFinal || body.Slot < 0) // Si no, la tinta sigue por donde iba.
            {
                slot.StartTint = settings.DeadTint;
                slot.Age = math.max(settings.DeathFadeDuration, 0.01f); // Ya estaba gris del todo.
            }

            slot.TintFinal = false; // Que se tiña una vez más: el corte le cambia el material.
            slot.SimulationTime = 0f;
            slot.RestTime = 0f;
            slot.DriftTime = 0f;
            slot.Unchecked = 0f;
            slot.NextHoldCheck = 0f;
            slot.Settled = false;
            slot.Landed = true; // Su charco ya está donde cayó al morir.
        }

        /// <summary>Muertos sin ragdoll, ya asentados en el suelo, dentro de la explosión.</summary>
        [BurstCompile]
        private partial struct FindLyingJob : IJobEntity
        {
            public float3 Center;
            public float Radius;
            public CrowdLyingPoses Lying;
            public NativeList<FallenBody> Found;

            private void Execute(Entity entity, in AgentDeath death, in LocalTransform transform)
            {
                // De pie en los datos: tumbado por su animación de muerte. Girado: la posición son los pies, y el centro está a 0,9 m hacia la cabeza.
                float3 up = math.mul(transform.Rotation, new float3(0f, 1f, 0f));
                float3 center = up.y <= 0.5f ? transform.Position + up * (0.9f * transform.Scale)
                    : Lying.Count > 0 ? transform.TransformPoint(Lying.Center(math.clamp(death.DeathClip, 0, Lying.Count - 1)))
                    : transform.Position;
                float distanceSq = math.distancesq(center.xz, Center.xz);
                if (distanceSq < Radius * Radius && math.abs(center.y - Center.y) < BodyBlastHeight)
                {
                    Found.Add(new FallenBody { DistanceSq = distanceSq, Agent = entity, Center = center, Slot = -1, Corpse = -1 });
                }
            }
        }

        /// <summary>Si le tocó la Muerte, el gris sigue creciendo en el muñeco desde el hueso más cercano al dedo.</summary>
        private void StartGrey(Slot slot, Entity agent)
        {
            slot.GreyRadius = 0f;
            slot.GreyBone = null;
            slot.CutLocal = Vector3.zero;
            slot.Touched = false;
            float4 cut = float4.zero;
            if (EntityManager.HasComponent<AgentCut>(agent))
            {
                cut = EntityManager.GetComponentData<AgentCut>(agent).Value;
                EntityManager.SetComponentData(agent, new AgentCut());
            }

            if (!EntityManager.HasComponent<AgentGrey>(agent))
            {
                return;
            }

            float4 grey = EntityManager.GetComponentData<AgentGrey>(agent).Value;
            if (grey.w <= 0f)
            {
                return;
            }

            var point = new Vector3(grey.x, grey.y, grey.z);
            float best = float.MaxValue;
            foreach (Rigidbody body in slot.Ragdoll.Bodies)
            {
                float distance = body != null ? (body.position - point).sqrMagnitude : float.MaxValue;
                if (distance < best)
                {
                    best = distance;
                    slot.GreyBone = body.transform;
                }
            }

            if (slot.GreyBone != null)
            {
                slot.GreyLocal = slot.GreyBone.InverseTransformPoint(point);
                slot.GreyRadius = grey.w;
                slot.Touched = cut.w > AgentCut.TouchMode - 0.5f;
                if (cut.w > 0f && !slot.Touched)
                {
                    slot.CutLocal = slot.GreyBone.InverseTransformDirection(new Vector3(cut.x, cut.y, cut.z));
                }
            }

            EntityManager.SetComponentData(agent, new AgentGrey());
        }
    }
}
