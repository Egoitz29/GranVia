using GranVia.Core;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>
    /// Punto de composición de la escena: conecta la configuración (ScriptableObjects), el
    /// entorno y el mundo ECS. Crea los singletons de la simulación y el prototipo de agente,
    /// y pide el spawn. No contiene lógica de simulación: esa vive en los sistemas ECS.
    ///
    /// En Play Mode aplica en caliente los cambios hechos en los ScriptableObjects.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CrowdSimulationBootstrap : MonoBehaviour
    {
        [SerializeField] private CrowdSimulationConfig simulationConfig;
        [SerializeField] private CrowdFlowConfig flowConfig;
        [SerializeField] private CrowdRenderConfig renderConfig;

        public CrowdRenderConfig RenderConfig => renderConfig;

        [Tooltip("Componente de la escena que implementa IWalkableSurfaceProvider (p. ej. StreetEnvironment).")]
        [SerializeField] private MonoBehaviour walkableSurface;

        private World _world;
        private Entity _stateEntity;
        private Entity _prototype;
        private Entity _spawnRequest;
        private BlobAssetReference<WalkableHeightField> _heightField;
        private BlobAssetReference<CrowdRouteSet> _routes;
        private BlobAssetReference<CrowdPlaceSet> _places;
        private Mesh _generatedMesh;
        private CrowdLookBook _looks;
        private CrowdRenderer _renderer;

        /// <summary>La gente de esta partida, o null si el modelo no va por piezas.</summary>
        public CrowdLookBook Looks => _looks;
        private Rect _walkableBounds;

        private int _appliedSimulationVersion;
        private int _appliedFlowVersion;
        private int _spawnedAgentCount;

        private void Start()
        {
            if (!ValidateReferences(out IWalkableSurfaceProvider surfaceProvider))
            {
                enabled = false;
                return;
            }

            _world = World.DefaultGameObjectInjectionWorld;
            if (_world == null || !_world.IsCreated)
            {
                Debug.LogError("No existe el World de ECS por defecto. ¿Está instalado com.unity.entities?", this);
                enabled = false;
                return;
            }

            EntityManager entityManager = _world.EntityManager;

            _walkableBounds = surfaceProvider.WalkableBounds;
            _heightField = surfaceProvider.BuildHeightField();
            _routes = CrowdRouteUtility.CreateRouteSet(flowConfig.Routes, _walkableBounds);

            _stateEntity = entityManager.CreateEntity();
            entityManager.SetName(_stateEntity, "CrowdSimulationState");
            entityManager.AddComponentData(_stateEntity, simulationConfig.ToSettings());
            entityManager.AddComponentData(_stateEntity, simulationConfig.ToContagionSettings());
            entityManager.AddComponentData(_stateEntity, new CrowdEnvironment
            {
                HeightField = _heightField,
                BoundsMin = new float2(_walkableBounds.xMin, _walkableBounds.yMin),
                BoundsMax = new float2(_walkableBounds.xMax, _walkableBounds.yMax),
            });
            entityManager.AddComponentData(_stateEntity, new CrowdRoutes { Value = _routes });
            AddPlaces(entityManager, surfaceProvider);
            entityManager.AddComponentData(_stateEntity, new CrowdPopulation());
            entityManager.AddBuffer<CrowdKillCommand>(_stateEntity);

            Mesh mesh = ResolveAgentMesh();
            Material material = renderConfig.UsesAnimatedModel ? renderConfig.AnimationProfile.Material : renderConfig.AgentMaterial;
            if (renderConfig.UsesWardrobe)
            {
                // Personaje por piezas: se combina la gente de esta partida.
                _looks = new CrowdLookBook(renderConfig);
                entityManager.AddComponentData(_stateEntity, _looks.ToLookSet());
            }

            _prototype = CrowdAgentPrototypeFactory.Create(entityManager, material, renderConfig);
            _renderer = new CrowdRenderer(
                CrowdDrawCatalog.Create(mesh, material, renderConfig, _looks, out CrowdDrawCatalog catalog),
                mesh.bounds, renderConfig.ShadowCasting, renderConfig.ReceiveShadows);
            _world.GetExistingSystemManaged<CrowdDetailLevelSystem>()?.Configure(_renderer, renderConfig, catalog);

            // Muertes con física cerca de la cámara (si hay prefab de ragdoll).
            _world.GetExistingSystemManaged<CrowdRagdollSystem>()?.Configure(renderConfig, _looks);
            _world.GetExistingSystemManaged<CrowdBloodEventSystem>()?.Configure(renderConfig.UsesAnimatedModel ? renderConfig.AnimationProfile : null);

            _appliedSimulationVersion = simulationConfig.Version;
            _appliedFlowVersion = flowConfig.Version;
            RequestSpawn(simulationConfig.AgentCount);
        }

        /// <summary>Los sitios que usa la gente, si el modelo sabe sentarse.</summary>
        private void AddPlaces(EntityManager entityManager, IWalkableSurfaceProvider surfaceProvider)
        {
            CrowdAnimationProfile profile = renderConfig.UsesAnimatedModel ? renderConfig.AnimationProfile : null;
            if (profile == null || !profile.HasGestures || surfaceProvider.Places.Count == 0)
            {
                return;
            }

            _places = CrowdPlaceSet.Create(
                surfaceProvider.Places,
                new float2(_walkableBounds.xMin, _walkableBounds.yMin),
                new float2(_walkableBounds.xMax, _walkableBounds.yMax));
            var gestures = new CrowdGestures();
            for (int i = 0; i < CrowdGestures.Count; i++)
            {
                gestures.Durations.Add(math.max(profile.GestureDuration((CrowdGesture)i), 0.1f));
            }

            if (renderConfig.UsesWardrobe && profile.Wardrobe.Props != null)
            {
                foreach (float duration in CrowdActionTable.Durations)
                {
                    gestures.Durations.Add(math.max(duration, 0.1f));
                }
            }

            entityManager.AddComponentData(_stateEntity, new CrowdPlaces { Value = _places });
            entityManager.AddComponentData(_stateEntity, gestures);
        }

        private void Update()
        {
            if (!IsWorldAlive())
            {
                return;
            }

            if (simulationConfig.Version != _appliedSimulationVersion)
            {
                _appliedSimulationVersion = simulationConfig.Version;
                _world.EntityManager.SetComponentData(_stateEntity, simulationConfig.ToSettings());
                _world.EntityManager.SetComponentData(_stateEntity, simulationConfig.ToContagionSettings());

                if (simulationConfig.AgentCount != _spawnedAgentCount)
                {
                    RequestSpawn(simulationConfig.AgentCount);
                }
            }

            if (flowConfig.Version != _appliedFlowVersion)
            {
                _appliedFlowVersion = flowConfig.Version;
                ReplaceRoutes();
            }
        }

        private void OnDestroy()
        {
            if (IsWorldAlive())
            {
                _world.GetExistingSystemManaged<CrowdRagdollSystem>()?.Shutdown();
                _world.GetExistingSystemManaged<CrowdDetailLevelSystem>()?.Shutdown();
                EntityManager entityManager = _world.EntityManager;
                entityManager.CompleteAllTrackedJobs();
                DestroyIfExists(entityManager, _stateEntity);
                DestroyIfExists(entityManager, _spawnRequest);
                DestroyIfExists(entityManager, _prototype);
            }

            if (_heightField.IsCreated)
            {
                _heightField.Dispose();
            }

            if (_routes.IsCreated)
            {
                _routes.Dispose();
            }

            if (_places.IsCreated)
            {
                _places.Dispose();
            }

            _renderer?.Dispose();
            _renderer = null;
            _looks?.Dispose();
            _looks = null;
            if (_generatedMesh != null)
            {
                Destroy(_generatedMesh);
            }
        }

        /// <summary>Vuelve a llenar la calle: borra a todos (vivos y muertos) y crea la población de nuevo.</summary>
        public void RespawnPopulation()
        {
            if (IsWorldAlive())
            {
                RequestSpawn(simulationConfig.AgentCount);
            }
        }

        /// <summary>Lo mismo con otra cantidad de gente, sin tocar la configuración (para medir).</summary>
        public void RespawnPopulation(int agentCount)
        {
            if (IsWorldAlive())
            {
                RequestSpawn(agentCount);
            }
        }

        private void RequestSpawn(int agentCount)
        {
            EntityManager entityManager = _world.EntityManager;
            if (!entityManager.Exists(_spawnRequest))
            {
                _spawnRequest = entityManager.CreateEntity(typeof(CrowdSpawnRequest));
                entityManager.SetName(_spawnRequest, "CrowdSpawnRequest");
            }

            entityManager.SetComponentData(_spawnRequest, new CrowdSpawnRequest { Prototype = _prototype, Count = agentCount });
            _spawnedAgentCount = agentCount;
        }

        private void ReplaceRoutes()
        {
            EntityManager entityManager = _world.EntityManager;

            // Los jobs en curso pueden estar leyendo el blob anterior: esperar antes de liberarlo.
            entityManager.CompleteAllTrackedJobs();
            BlobAssetReference<CrowdRouteSet> previous = _routes;
            _routes = CrowdRouteUtility.CreateRouteSet(flowConfig.Routes, _walkableBounds);
            entityManager.SetComponentData(_stateEntity, new CrowdRoutes { Value = _routes });

            if (previous.IsCreated)
            {
                previous.Dispose();
            }
        }

        private Mesh ResolveAgentMesh()
        {
            if (renderConfig.UsesAnimatedModel)
            {
                return renderConfig.AnimationProfile.Mesh;
            }

            if (renderConfig.AgentMeshOverride != null)
            {
                return renderConfig.AgentMeshOverride;
            }

            _generatedMesh = CapsuleMeshFactory.Create(
                renderConfig.CapsuleRadius,
                renderConfig.CapsuleHeight,
                renderConfig.CapsuleSegments,
                renderConfig.CapsuleHemisphereRings);
            return _generatedMesh;
        }

        private bool ValidateReferences(out IWalkableSurfaceProvider surfaceProvider)
        {
            surfaceProvider = walkableSurface as IWalkableSurfaceProvider;
            bool valid = true;

            if (simulationConfig == null || flowConfig == null || renderConfig == null)
            {
                Debug.LogError($"{nameof(CrowdSimulationBootstrap)}: faltan ScriptableObjects de configuración.", this);
                valid = false;
            }
            else if (!renderConfig.UsesAnimatedModel && renderConfig.AgentMaterial == null)
            {
                Debug.LogError($"{nameof(CrowdRenderConfig)}: falta el material del agente.", renderConfig);
                valid = false;
            }

            if (surfaceProvider == null)
            {
                Debug.LogError($"{nameof(CrowdSimulationBootstrap)}: '{nameof(walkableSurface)}' debe implementar {nameof(IWalkableSurfaceProvider)}.", this);
                valid = false;
            }

            return valid;
        }

        private bool IsWorldAlive() => _world != null && _world.IsCreated;

        private static void DestroyIfExists(EntityManager entityManager, Entity entity)
        {
            if (entity != Entity.Null && entityManager.Exists(entity))
            {
                entityManager.DestroyEntity(entity);
            }
        }

        private void OnValidate()
        {
            if (walkableSurface != null && walkableSurface is not IWalkableSurfaceProvider)
            {
                Debug.LogWarning($"{walkableSurface.name} no implementa {nameof(IWalkableSurfaceProvider)}.", this);
                walkableSurface = null;
            }
        }
    }
}
