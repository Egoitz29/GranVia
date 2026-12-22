using System;
using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Environment
{
    /// <summary>
    /// Relieve local (rampa, paso elevado, plaza hundida...) definido sobre el área transitable.
    /// Las posiciones y tamaños son normalizados (0..1) respecto a la calle, de modo que el
    /// relieve se adapta automáticamente si cambian sus dimensiones.
    /// </summary>
    [Serializable]
    public struct ElevationFeature
    {
        [Tooltip("Nombre descriptivo (solo informativo).")]
        public string name;

        [Tooltip("Centro normalizado: x = a lo largo de la calle, y = a lo ancho.")]
        public Vector2 normalizedCenter;

        [Tooltip("Tamaño normalizado de la meseta plana superior. Valores > 1 cubren todo el ancho.")]
        public Vector2 normalizedPlateauSize;

        [Tooltip("Desnivel en metros. Positivo = elevación, negativo = hundimiento.")]
        public float height;

        [Tooltip("Longitud en metros de las rampas: x = a lo largo, y = a lo ancho (0 = borde vertical).")]
        public Vector2 rampLength;
    }

    /// <summary>Qué ciudad es: decide el trazado, los edificios, el suelo y el mobiliario.</summary>
    public enum StreetTheme
    {
        /// <summary>La Gran Vía de Madrid, la del juego.</summary>
        GranVia = 0,

        /// <summary>Los Campos Elíseos: el Arco del Triunfo al fondo (+X) y jardines hacia la Torre Eiffel (-X).</summary>
        CamposEliseos = 1,

        /// <summary>Times Square: rascacielos, pantallas y la torre de la bola al fondo (+X).</summary>
        TimesSquare = 2,
    }

    /// <summary>
    /// Parámetros del entorno procedural: una avenida larga y ancha, con relieve, fachadas
    /// a ambos lados y, si se quiere, huecos para calles laterales.
    /// </summary>
    [CreateAssetMenu(fileName = "StreetEnvironmentConfig", menuName = "Gran Vía/Street Environment Config")]
    public sealed class StreetEnvironmentConfig : ScriptableObject
    {
        [Header("Ciudad")]
        [Tooltip("Qué mapa es. Gran Vía es el de siempre; los otros cambian trazado, edificios, suelo y mobiliario.")]
        [SerializeField] private StreetTheme theme = StreetTheme.GranVia;

        [Tooltip("Atlas de rótulos y pantallas en el idioma del mapa. Vacío: el de la Gran Vía, en español.")]
        [SerializeField] private Texture2D signs;

        [Header("Área transitable")]
        [Tooltip("Longitud de la calle (eje X) en metros.")]
        [SerializeField, Min(10f)] private float streetLength = 800f;

        [Tooltip("Anchura transitable de la calle (eje Z) en metros.")]
        [SerializeField, Min(5f)] private float streetWidth = 100f;

        [Tooltip("Margen de suelo visible alrededor del área transitable.")]
        [SerializeField, Min(0f)] private float surroundingMargin = 60f;

        [Header("Relieve")]
        [Tooltip("Desnivel total de extremo a extremo de la calle (pendiente suave general).")]
        [SerializeField] private float longitudinalRise = 3f;

        [SerializeField] private List<ElevationFeature> elevationFeatures = CreateDefaultFeatures();

        [Header("Malla del suelo")]
        [Tooltip("Separación en metros entre vértices de la malla del suelo.")]
        [SerializeField, Range(0.25f, 4f)] private float groundMeshResolution = 1f;

        [Header("Edificios")]
        [SerializeField] private bool generateBuildings = true;
        [SerializeField] private Vector2 buildingHeightRange = new Vector2(18f, 34f);
        [SerializeField] private Vector2 buildingBlockLengthRange = new Vector2(14f, 32f);
        [SerializeField, Min(1f)] private float buildingDepth = 20f;
        [Tooltip("Separación entre el borde transitable y la fachada.")]
        [SerializeField, Min(0f)] private float buildingSetback = 1f;
        [Tooltip("Posiciones normalizadas (0..1) a lo largo de la calle donde se abren calles laterales. Vacía: fachadas seguidas, sin calles laterales. El suelo solo dibuja las dos primeras.")]
        [SerializeField] private List<float> sideStreetPositions = new List<float>();
        [SerializeField, Min(1f)] private float sideStreetWidth = 16f;
        [SerializeField] private int buildingRandomSeed = 7;

        [Header("Horneado de la rejilla de alturas")]
        [Tooltip("Resolución de la rejilla de alturas que consultan los agentes.")]
        [SerializeField, Range(0.1f, 4f)] private float heightFieldCellSize = 0.5f;
        [Tooltip("Capas de física consideradas suelo transitable.")]
        [SerializeField] private LayerMask walkableLayers = ~0;
        [Tooltip("Altura desde la que se lanzan los rayos de horneado.")]
        [SerializeField, Min(1f)] private float bakeRayHeight = 200f;

        [Header("Materiales")]
        [SerializeField] private Material groundMaterial;
        [SerializeField] private Material buildingMaterial;

        public StreetTheme Theme => theme;
        public Texture2D Signs => signs;
        public float StreetLength => streetLength;
        public float StreetWidth => streetWidth;
        public float SurroundingMargin => surroundingMargin;
        public float LongitudinalRise => longitudinalRise;
        public IReadOnlyList<ElevationFeature> ElevationFeatures => elevationFeatures;
        public float GroundMeshResolution => groundMeshResolution;
        public bool GenerateBuildings => generateBuildings;
        public Vector2 BuildingHeightRange => buildingHeightRange;
        public Vector2 BuildingBlockLengthRange => buildingBlockLengthRange;
        public float BuildingDepth => buildingDepth;
        public float BuildingSetback => buildingSetback;
        public IReadOnlyList<float> SideStreetPositions => sideStreetPositions;
        public float SideStreetWidth => sideStreetWidth;
        public int BuildingRandomSeed => buildingRandomSeed;
        public float HeightFieldCellSize => heightFieldCellSize;
        public LayerMask WalkableLayers => walkableLayers;
        public float BakeRayHeight => bakeRayHeight;
        public Material GroundMaterial => groundMaterial;
        public Material BuildingMaterial => buildingMaterial;

        private void OnValidate()
        {
            buildingHeightRange.y = Mathf.Max(buildingHeightRange.x, buildingHeightRange.y);
            buildingBlockLengthRange.x = Mathf.Max(1f, buildingBlockLengthRange.x);
            buildingBlockLengthRange.y = Mathf.Max(buildingBlockLengthRange.x, buildingBlockLengthRange.y);
        }

        private static List<ElevationFeature> CreateDefaultFeatures()
        {
            return new List<ElevationFeature>
            {
                new ElevationFeature
                {
                    name = "Paso elevado (rampa de subida y bajada a todo el ancho)",
                    normalizedCenter = new Vector2(0.45f, 0.5f),
                    normalizedPlateauSize = new Vector2(0.08f, 2f),
                    height = 2.5f,
                    rampLength = new Vector2(18f, 0f),
                },
                new ElevationFeature
                {
                    name = "Plaza hundida",
                    normalizedCenter = new Vector2(0.84f, 0.5f),
                    normalizedPlateauSize = new Vector2(0.06f, 0.4f),
                    height = -1.6f,
                    rampLength = new Vector2(10f, 8f),
                },
                new ElevationFeature
                {
                    name = "Montículo lateral",
                    normalizedCenter = new Vector2(0.15f, 0.25f),
                    normalizedPlateauSize = new Vector2(0.05f, 0.2f),
                    height = 1.2f,
                    rampLength = new Vector2(8f, 6f),
                },
            };
        }
    }
}
