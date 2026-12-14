using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>Creación y consulta de rutas de flujo.</summary>
    public static class CrowdRouteUtility
    {
        /// <summary>Convierte las rutas normalizadas del ScriptableObject a un BlobAsset en coordenadas de mundo.</summary>
        public static BlobAssetReference<CrowdRouteSet> CreateRouteSet(IReadOnlyList<CrowdRouteDefinition> definitions, Rect walkableBounds)
        {
            var builder = new BlobBuilder(Allocator.Temp);
            try
            {
                ref CrowdRouteSet root = ref builder.ConstructRoot<CrowdRouteSet>();
                BlobBuilderArray<CrowdRoute> routes = builder.Allocate(ref root.Routes, definitions.Count);

                for (int i = 0; i < definitions.Count; i++)
                {
                    CrowdRouteDefinition definition = definitions[i];
                    ToWorld(definition.normalizedOrigin, walkableBounds, out float2 originMin, out float2 originMax);
                    ToWorld(definition.normalizedDestination, walkableBounds, out float2 destinationMin, out float2 destinationMax);

                    routes[i] = new CrowdRoute
                    {
                        OriginMin = originMin,
                        OriginMax = originMax,
                        DestinationMin = destinationMin,
                        DestinationMax = destinationMax,
                        Weight = math.max(0f, definition.weight),
                        PulsePeriod = definition.pulsed ? math.max(0.1f, definition.pulsePeriod) : 0f,
                        PulseDuty = definition.pulseDuty,
                        PulsePhase = definition.pulsePhase,
                        PulseOffWeightFactor = definition.pulseOffWeightFactor,
                    };
                }

                return builder.CreateBlobAssetReference<CrowdRouteSet>(Allocator.Persistent);
            }
            finally
            {
                builder.Dispose();
            }
        }

        /// <summary>Peso efectivo de la ruta en un instante, teniendo en cuenta su pulso.</summary>
        public static float EvaluateWeight(in CrowdRoute route, float time)
        {
            if (route.PulsePeriod <= 0f)
            {
                return route.Weight;
            }

            float cyclePosition = math.frac(time / route.PulsePeriod + route.PulsePhase);
            bool isActive = cyclePosition < route.PulseDuty;
            return isActive ? route.Weight : route.Weight * route.PulseOffWeightFactor;
        }

        /// <summary>Elige una ruta al azar, ponderada por su peso efectivo. O(rutas), sin memoria auxiliar.</summary>
        public static int PickRoute(ref BlobArray<CrowdRoute> routes, float time, ref Unity.Mathematics.Random random)
        {
            float totalWeight = 0f;
            for (int i = 0; i < routes.Length; i++)
            {
                totalWeight += EvaluateWeight(routes[i], time);
            }

            if (totalWeight <= 0f)
            {
                return random.NextInt(routes.Length); // Todas cerradas: reparto uniforme.
            }

            float threshold = random.NextFloat(totalWeight);
            for (int i = 0; i < routes.Length; i++)
            {
                threshold -= EvaluateWeight(routes[i], time);
                if (threshold < 0f)
                {
                    return i;
                }
            }

            return routes.Length - 1;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public static bool Contains(float2 min, float2 max, float2 point)
        {
            return math.all(point >= min) && math.all(point <= max);
        }

        private static void ToWorld(Rect normalized, Rect bounds, out float2 min, out float2 max)
        {
            Vector2 a = bounds.min + Vector2.Scale(normalized.min, bounds.size);
            Vector2 b = bounds.min + Vector2.Scale(normalized.max, bounds.size);
            min = new float2(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y));
            max = new float2(Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }
    }
}
