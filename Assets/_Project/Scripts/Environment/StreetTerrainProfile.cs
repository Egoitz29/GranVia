using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Environment
{
    /// <summary>
    /// Función de altura analítica del entorno procedural (pendiente general + relieves).
    /// Solo se usa para GENERAR la geometría; los agentes nunca la consultan: siguen la
    /// rejilla horneada desde los colliders, que funcionará igual con calles reales.
    /// </summary>
    public sealed class StreetTerrainProfile
    {
        private readonly struct WorldFeature
        {
            public readonly Vector2 Center;
            public readonly Vector2 HalfPlateau;
            public readonly Vector2 RampLength;
            public readonly float Height;

            public WorldFeature(Vector2 center, Vector2 halfPlateau, Vector2 rampLength, float height)
            {
                Center = center;
                HalfPlateau = halfPlateau;
                RampLength = rampLength;
                Height = height;
            }
        }

        private readonly Rect _bounds;
        private readonly float _baseHeight;
        private readonly float _longitudinalRise;
        private readonly WorldFeature[] _features;

        public StreetTerrainProfile(StreetEnvironmentConfig config, Rect walkableBounds, float baseHeight)
        {
            _bounds = walkableBounds;
            _baseHeight = baseHeight;
            _longitudinalRise = config.LongitudinalRise;

            IReadOnlyList<ElevationFeature> source = config.ElevationFeatures;
            _features = new WorldFeature[source.Count];
            for (int i = 0; i < source.Count; i++)
            {
                ElevationFeature feature = source[i];
                Vector2 center = _bounds.min + Vector2.Scale(feature.normalizedCenter, _bounds.size);
                Vector2 halfPlateau = 0.5f * Vector2.Scale(feature.normalizedPlateauSize, _bounds.size);
                _features[i] = new WorldFeature(center, halfPlateau, feature.rampLength, feature.height);
            }
        }

        /// <summary>Altura del terreno en la posición de mundo (x, z).</summary>
        public float SampleHeight(float x, float z)
        {
            float alongStreet = Mathf.Clamp01((x - _bounds.xMin) / _bounds.width);
            float height = _baseHeight + _longitudinalRise * alongStreet;

            for (int i = 0; i < _features.Length; i++)
            {
                WorldFeature feature = _features[i];
                float weightX = RampWeight(Mathf.Abs(x - feature.Center.x) - feature.HalfPlateau.x, feature.RampLength.x);
                float weightZ = RampWeight(Mathf.Abs(z - feature.Center.y) - feature.HalfPlateau.y, feature.RampLength.y);
                height += feature.Height * weightX * weightZ;
            }

            return height;
        }

        /// <summary>1 dentro de la meseta, 0 fuera, y transición lineal (rampa) en medio.</summary>
        private static float RampWeight(float distanceOutsidePlateau, float rampLength)
        {
            if (distanceOutsidePlateau <= 0f)
            {
                return 1f;
            }

            return rampLength > 0f ? Mathf.Clamp01(1f - distanceOutsidePlateau / rampLength) : 0f;
        }
    }
}
