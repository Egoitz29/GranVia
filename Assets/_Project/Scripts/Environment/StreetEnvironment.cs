using System.Collections.Generic;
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
        private static readonly int SideStreetsId = Shader.PropertyToID("_SideStreets");

        [SerializeField] private StreetEnvironmentConfig config;

        private StreetTerrainProfile _profile;
        private Mesh _groundMesh;
        private StreetKit _kit;
        private List<Mesh> _buildingMeshes;
        private bool _isBuilt;

        /// <summary>Árboles, farolas y demás mobiliario; null sin arte preparado.</summary>
        public StreetDresser Dresser { get; private set; }

        /// <summary>Trazado de la avenida (disponible tras <see cref="EnsureBuilt"/>).</summary>
        public StreetLayout Layout { get; private set; }

        /// <summary>Materiales y mobiliario; null si aún no se ha preparado el arte.</summary>
        public StreetKit Kit => _kit;

        public StreetEnvironmentConfig Config => config;

        public IReadOnlyList<StreetPlace> Places
        {
            get
            {
                EnsureBuilt();
                return Dresser != null ? Dresser.Places.All : System.Array.Empty<StreetPlace>();
            }
        }

        /// <summary>El trazado de la avenida, sin las plazoletas de las puntas (ver <see cref="StreetLayout.Street"/>).</summary>
        public Rect StreetBounds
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

        public Rect WalkableBounds
        {
            get
            {
                Rect street = StreetBounds;
                if (config == null)
                {
                    return street;
                }

                // Hasta las casas que cierran la avenida, dejando la misma separación que con las de los lados.
                float end = StreetLayout.EndLength - config.BuildingSetback;
                return new Rect(street.xMin - end, street.yMin, street.width + 2f * end, street.height);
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

            if (_buildingMeshes != null)
            {
                foreach (Mesh mesh in _buildingMeshes)
                {
                    Destroy(mesh);
                }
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

            Rect street = StreetBounds;
            _profile = new StreetTerrainProfile(config, street, transform.position.y);

            Layout = new StreetLayout(config, _profile, street, WalkableBounds);
            _kit = Resources.Load<StreetKit>(StreetKit.ResourcePath);
            bool dressed = _kit != null && _kit.ground != null;

            BuildGround(street, dressed);

            if (config.GenerateBuildings)
            {
                var buildingsRoot = new GameObject("Buildings").transform;
                buildingsRoot.SetParent(transform, false);
                if (_kit != null && _kit.facade != null)
                {
                    buildingsRoot.position = Vector3.zero; // Las mallas ya están en coordenadas de mundo.
                    _buildingMeshes = new CityBlocks(config, Layout, buildingsRoot, _kit.facade).Build();
                }
                else
                {
                    StreetGeometryBuilder.BuildBuildings(buildingsRoot, config, _profile, street);
                }
            }

            if (dressed)
            {
                var propsRoot = new GameObject("Mobiliario").transform;
                propsRoot.SetParent(transform, false);
                propsRoot.position = Vector3.zero;
                Dresser = new StreetDresser(_kit, Layout, propsRoot, config.BuildingRandomSeed);
                Dresser.Dress();
                CityLights.Create(Dresser.Lamps, propsRoot);
            }

            _isBuilt = true;
        }

        public BlobAssetReference<WalkableHeightField> BuildHeightField()
        {
            EnsureBuilt();
            float rayStart = transform.position.y + config.BakeRayHeight;
            BlobAssetReference<WalkableHeightField> field = WalkableSurfaceBaker.Bake(
                WalkableBounds, config.HeightFieldCellSize, config.WalkableLayers, rayStart, transform.position.y,
                Dresser?.Obstacles);

            // Los colliders del mobiliario, después de hornear: si no, la gente andaría por encima.
            Dresser?.EnableColliders();
            return field;
        }

        private void BuildGround(Rect street, bool dressed)
        {
            // Nunca menos que las plazoletas: si no, la gente andaría sobre el vacío.
            float margin = Mathf.Max(config.SurroundingMargin, StreetLayout.EndLength + 1f);
            var groundArea = new Rect(
                street.xMin - margin, street.yMin - margin,
                street.width + 2f * margin, street.height + 2f * margin);

            _groundMesh = dressed
                ? StreetGeometryBuilder.BuildStreetMesh(_profile, Layout, groundArea, config.GroundMeshResolution)
                : StreetGeometryBuilder.BuildGroundMesh(_profile, groundArea, config.GroundMeshResolution);

            var ground = new GameObject("Ground");
            ground.transform.SetParent(transform, false);
            ground.transform.position = Vector3.zero; // La malla ya está en coordenadas de mundo.
            ground.isStatic = true;
            ground.AddComponent<MeshFilter>().sharedMesh = _groundMesh;
            var meshRenderer = ground.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = dressed ? _kit.ground : config.GroundMaterial;
            if (dressed)
            {
                DrawSideStreets(meshRenderer);
            }

            ground.AddComponent<MeshCollider>().sharedMesh = _groundMesh;
        }

        /// <summary>El dibujo del suelo abre la acera solo donde el trazado tiene calles laterales.</summary>
        private void DrawSideStreets(Renderer ground)
        {
            const float nowhere = 1e5f;
            IReadOnlyList<float> streets = Layout.SideStreets;
            var properties = new MaterialPropertyBlock();
            properties.SetVector(SideStreetsId, new Vector4(
                streets.Count > 0 ? streets[0] : nowhere, streets.Count > 1 ? streets[1] : nowhere, Layout.SideHalfWidth, 0f));
            ground.SetPropertyBlock(properties);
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
