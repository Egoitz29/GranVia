using GranVia.Core;
using Unity.Entities;
using UnityEngine;

namespace GranVia.Environment
{
    /// <summary>
    /// Entorno procedural tipo "Gran Vía": genera suelo con relieve y edificios al arrancar
    /// y ofrece la superficie transitable a la simulación mediante <see cref="IWalkableSurfaceProvider"/>.
    /// El área transitable se centra en la posición de este objeto y se alinea con los ejes X/Z del mundo.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StreetEnvironment : MonoBehaviour, IWalkableSurfaceProvider
    {
        [SerializeField] private StreetEnvironmentConfig config;

        private StreetTerrainProfile _profile;
        private Mesh _groundMesh;
        private bool _isBuilt;

        public StreetEnvironmentConfig Config => config;

        public Rect WalkableBounds
        {
            get
            {
                if (config == null)
                {
                    return new Rect(transform.position.x, transform.position.z, 0f, 0f);
                }

                var size = new Vector2(config.StreetLength, config.StreetWidth);
                var center = new Vector2(transform.position.x, transform.position.z);
                return new Rect(center - 0.5f * size, size);
            }
        }

        private void Awake()
        {
            EnsureBuilt();
        }

        private void OnDestroy()
        {
            if (_groundMesh != null)
            {
                Destroy(_groundMesh);
            }
        }

        /// <summary>Genera la geometría si aún no existe. Idempotente.</summary>
        public void EnsureBuilt()
        {
            if (_isBuilt)
            {
                return;
            }

            if (config == null)
            {
                Debug.LogError($"{nameof(StreetEnvironment)}: falta asignar {nameof(StreetEnvironmentConfig)}.", this);
                return;
            }

            Rect walkable = WalkableBounds;
            _profile = new StreetTerrainProfile(config, walkable, transform.position.y);

            BuildGround(walkable);

            if (config.GenerateBuildings)
            {
                var buildingsRoot = new GameObject("Buildings").transform;
                buildingsRoot.SetParent(transform, false);
                StreetGeometryBuilder.BuildBuildings(buildingsRoot, config, _profile, walkable);
            }

            _isBuilt = true;
        }

        public BlobAssetReference<WalkableHeightField> BuildHeightField()
        {
            EnsureBuilt();
            float rayStart = transform.position.y + config.BakeRayHeight;
            return WalkableSurfaceBaker.Bake(
                WalkableBounds, config.HeightFieldCellSize, config.WalkableLayers, rayStart, transform.position.y);
        }

        private void BuildGround(Rect walkable)
        {
            float margin = config.SurroundingMargin;
            var groundArea = new Rect(
                walkable.xMin - margin, walkable.yMin - margin,
                walkable.width + 2f * margin, walkable.height + 2f * margin);

            _groundMesh = StreetGeometryBuilder.BuildGroundMesh(_profile, groundArea, config.GroundMeshResolution);

            var ground = new GameObject("Ground");
            ground.transform.SetParent(transform, false);
            ground.transform.position = Vector3.zero; // La malla ya está en coordenadas de mundo.
            ground.isStatic = true;
            ground.AddComponent<MeshFilter>().sharedMesh = _groundMesh;
            var meshRenderer = ground.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = config.GroundMaterial;
            ground.AddComponent<MeshCollider>().sharedMesh = _groundMesh;
        }

        private void OnDrawGizmos()
        {
            if (config == null)
            {
                return;
            }

            Rect bounds = WalkableBounds;
            Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.8f);
            var center = new Vector3(bounds.center.x, transform.position.y, bounds.center.y);
            Gizmos.DrawWireCube(center, new Vector3(bounds.width, 0.1f, bounds.height));
        }
    }
}
