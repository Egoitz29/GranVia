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
        private static readonly int SideStreets2Id = Shader.PropertyToID("_SideStreets2");
        private static readonly int StreetAxisId = Shader.PropertyToID("_StreetAxis");
        private static readonly int CrossingsId = Shader.PropertyToID("_Crossings");
        private static readonly int ThemeId = Shader.PropertyToID("_Theme");
        private static readonly int ThemeParamsId = Shader.PropertyToID("_ThemeParams");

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

            if (_localFacade != null)
            {
                Destroy(_localFacade);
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
            Material facade = FacadeFor(config);

            BuildGround(street, dressed);

            if (config.GenerateBuildings)
            {
                var buildingsRoot = new GameObject("Buildings").transform;
                buildingsRoot.SetParent(transform, false);
                if (_kit != null && _kit.facade != null)
                {
                    buildingsRoot.position = Vector3.zero; // Las mallas ya están en coordenadas de mundo.
                    _buildingMeshes = config.Theme == StreetTheme.TimesSquare
                        ? new TimesBlocks(config, Layout, buildingsRoot, facade).Build()
                        : new CityBlocks(config, Layout, buildingsRoot, facade).Build();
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
                CityPieces pieces = null;
                if (_kit.facade != null && config.Theme != StreetTheme.GranVia)
                {
                    _buildingMeshes ??= new List<Mesh>();
                    var piecesRoot = new GameObject("Monumentos").transform;
                    piecesRoot.SetParent(transform, false);
                    piecesRoot.position = Vector3.zero;
                    pieces = new CityPieces(piecesRoot, facade, _buildingMeshes);
                }

                Dresser = new StreetDresser(_kit, Layout, propsRoot, config.BuildingRandomSeed, pieces);
                Dresser.Dress();
                CityLights.Create(Dresser.Lamps, propsRoot);
            }

            _isBuilt = true;
        }

        private Material _localFacade;

        /// <summary>
        /// El material de fachada con los rótulos en el idioma del mapa: una copia del de la Gran Vía con otro atlas
        /// (los mismos dibujos en inglés en Times Square y en francés en los Campos Elíseos).
        /// </summary>
        private Material FacadeFor(StreetEnvironmentConfig config)
        {
            Material shared = _kit != null ? _kit.facade : null;
            if (shared == null || config.Signs == null)
            {
                return shared;
            }

            _localFacade = new Material(shared) { name = shared.name + " (" + config.Signs.name + ")" };
            _localFacade.SetTexture("_Signs", config.Signs);
            return _localFacade;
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
            if (config.Theme == StreetTheme.CamposEliseos)
            {
                // El césped hasta la Torre Eiffel (-X) y la plaza del Arco (+X).
                groundArea.xMin -= ParisPlan.WestGround;
                groundArea.xMax += ParisPlan.EastGround;
            }
            else if (config.Theme == StreetTheme.TimesSquare)
            {
                groundArea.xMin -= TimesPlan.ExtraGround;
                groundArea.xMax += TimesPlan.ExtraGround;
                groundArea.yMin -= TimesPlan.ExtraGround * 0.5f; // Las calles transversales llegan más lejos.
                groundArea.yMax += TimesPlan.ExtraGround * 0.5f;
            }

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
            if (config.Theme != StreetTheme.GranVia)
            {
                // El resto de medidas de esta ciudad (las de la Gran Vía son las del material).
                properties.SetVector(SideStreets2Id, new Vector4(
                    streets.Count > 2 ? streets[2] : nowhere, streets.Count > 3 ? streets[3] : nowhere, 0f, 0f));
                properties.SetVector(StreetAxisId, new Vector4(
                    Layout.AxisZ, 0.5f * Layout.Walkable.height, Layout.Promenade, Layout.Road));
                IReadOnlyList<float> crossings = Layout.StreetCrossings;
                properties.SetVector(CrossingsId, new Vector4(crossings[0], crossings[1], crossings[2], crossings[3]));
                properties.SetFloat(ThemeId, (float)config.Theme);
                Rect street = Layout.Street;
                properties.SetVector(ThemeParamsId, new Vector4(
                    ParisPlan.GardenEnd(street), ParisPlan.EiffelX(street), Layout.Walkable.xMin, Layout.Walkable.xMax));
            }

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
