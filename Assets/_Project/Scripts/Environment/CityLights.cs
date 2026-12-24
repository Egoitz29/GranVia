using System.Collections.Generic;
using GranVia.Core;
using UnityEngine;

namespace GranVia.Environment
{
    /// <summary>
    /// La luz de las farolas. El cristal que brilla lo pinta Glow.shader en todas; aquí se reparten unas
    /// pocas luces de verdad entre las farolas encendidas más cercanas a la cámara. Cada farola se apaga
    /// cuando la ciudad pierde su parte de vecinos, con la misma cuenta que el shader.
    /// </summary>
    public sealed class CityLights : MonoBehaviour
    {
        private const int PoolSize = GraphicsLimits.AllStreetLights;
        private const float LampHeight = 4.75f;
        private const float MaxDistance = 105f;
        private const float RefreshInterval = 0.2f;

        private static readonly Color LampColor = new Color(1f, 0.72f, 0.42f); // Farola #FFB86B (Docs/GuiaDeEstilo.md).

        private readonly List<(float distance, int lamp)> _sorted = new List<(float, int)>();
        private IReadOnlyList<Vector3> _lamps;
        private Light[] _pool;
        private float _nextRefresh;

        public static CityLights Create(IReadOnlyList<Vector3> lamps, Transform parent)
        {
            var holder = new GameObject("Luz de farolas");
            holder.transform.SetParent(parent, false);
            var lights = holder.AddComponent<CityLights>();
            lights._lamps = lamps;
            lights._pool = new Light[PoolSize];
            for (int i = 0; i < PoolSize; i++)
            {
                var light = new GameObject("Farola").AddComponent<Light>();
                light.transform.SetParent(holder.transform, false);
                light.type = LightType.Point;
                light.color = LampColor;
                light.range = 21f;
                light.shadows = LightShadows.None;
                light.enabled = false;
                lights._pool[i] = light;
            }

            return lights;
        }

        /// <summary>Cuándo se funde la pieza que está en (x, z): la misma cuenta que en Glow.shader.</summary>
        public static float SeedAt(float x, float z)
        {
            float value = Mathf.Abs(x * 0.6180f + z * 0.7548f);
            return value - Mathf.Floor(value);
        }

        private void Update()
        {
            if (Time.unscaledTime < _nextRefresh)
            {
                return;
            }

            _nextRefresh = Time.unscaledTime + RefreshInterval;
            Camera view = Camera.main;
            if (view == null || _lamps == null)
            {
                return;
            }

            _sorted.Clear();
            if (CityState.Night > 0.01f)
            {
                Vector3 eye = view.transform.position;
                for (int i = 0; i < _lamps.Count; i++)
                {
                    float distance = Vector3.Distance(eye, _lamps[i]);
                    if (distance < MaxDistance && SeedAt(_lamps[i].x, _lamps[i].z) <= CityState.LampsAlive)
                    {
                        _sorted.Add((distance, i));
                    }
                }

                _sorted.Sort((a, b) => a.distance.CompareTo(b.distance));
            }

            // Si hay más farolas que luces, la última se apaga al acercarse a la primera que se queda fuera: al andar no saltan.
            int limit = Mathf.Min(_pool.Length, GraphicsLimits.StreetLights);
            float reach = _sorted.Count > limit ? _sorted[limit].distance : MaxDistance;
            float fade = Mathf.Clamp(reach * 0.3f, 0.01f, 30f);
            for (int i = 0; i < _pool.Length; i++)
            {
                Light light = _pool[i];
                light.enabled = i < _sorted.Count && i < limit;
                if (!light.enabled)
                {
                    continue;
                }

                Vector3 lamp = _lamps[_sorted[i].lamp];
                light.transform.position = lamp + Vector3.up * LampHeight;
                float on = Mathf.Clamp01((CityState.Night - 0.3f * SeedAt(lamp.x, lamp.z)) * 8f);
                light.intensity = 52f * on * Mathf.Clamp01((reach - _sorted[i].distance) / fade);
            }
        }
    }
}
