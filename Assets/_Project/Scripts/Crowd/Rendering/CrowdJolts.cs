using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>
    /// La onda de las explosiones en los muertos: los de alrededor saltan del sitio al momento, más cuanto más cerca, y vuelven a
    /// caer donde estaban.
    ///
    /// Es solo dibujo. Aquí se apuntan las explosiones que aún tienen a alguien en el aire y se le dicen al shader de la multitud
    /// (ApplyCrowdJolts, en CrowdVatInput.hlsl), que sube cada cuerpo lo que le toca: entero, con lo que lleva puesto. A los cuerpos no
    /// se les despierta la física ni se les cambia nada, así que cuesta lo mismo con uno que con mil. Los que salen en trozos son otra
    /// cosa (ver <see cref="CrowdRagdollSystem.GibBodies"/>).
    /// </summary>
    public sealed class CrowdJolts
    {
        // Los mismos números que en el shader.
        private const int Max = 16;
        private const float HalfGravity = 4.9f;
        private const float Bounce = 0.3f;
        private const float Ripple = 0.2f;
        private const float Delay = 0.1f;

        /// <summary>Hasta dónde llega: en radios de la explosión y, como poco, en metros. En el borde ya no se nota.</summary>
        private const float Reach = 1.4f;
        private const float MinReach = 2.2f;

        // Cuánto levanta a los del centro (m/s) según la fuerza de la explosión. Una bala maldita, 3,2: medio metro. Una granada, 4,4: uno.
        private const float BaseSpeed = 1.4f;
        private const float SpeedPerImpulse = 0.3f;

        private static readonly int AreaId = Shader.PropertyToID("_CrowdJoltArea");
        private static readonly int JoltsId = Shader.PropertyToID("_CrowdJolts");
        private static readonly int TimesId = Shader.PropertyToID("_CrowdJoltTimes");

        private struct Jolt
        {
            public float3 Center;
            public float Reach;

            /// <summary>Con qué velocidad (m/s) levanta a los del centro.</summary>
            public float Speed;
            public float Since;

            /// <summary>Cuándo ha vuelto ya todo al suelo, con el rebote.</summary>
            public readonly float End => Since + Delay + Speed * (1f + Ripple) * (1f + Bounce) / HalfGravity;

            /// <summary>Los que salieron con esa parte de su velocidad siguen en el aire.</summary>
            public readonly bool Lifts(float share, float now) => now - Since < Speed * share / HalfGravity;
        }

        private readonly List<Jolt> _jolts = new List<Jolt>(Max);
        private readonly Vector4[] _places = new Vector4[Max];
        private readonly Vector4[] _times = new Vector4[Max];
        private bool _shown;

        /// <summary>Alguna tiene aún a los muertos en el aire.</summary>
        public bool Active => _shown;

        /// <param name="center">Dónde ha sido, a ras de suelo.</param>
        /// <param name="impulse">La fuerza con la que esa explosión lanza a los que mata (m/s).</param>
        public void Add(float3 center, float radius, float impulse, float now)
        {
            var jolt = new Jolt { Center = center, Reach = math.max(Reach * radius, MinReach), Speed = BaseSpeed + SpeedPerImpulse * impulse, Since = now };
            if (radius <= 0f || Airborne(jolt, now))
            {
                return;
            }

            if (_jolts.Count == Max)
            {
                int oldest = 0;
                for (int i = 1; i < Max; i++)
                {
                    oldest = _jolts[i].End < _jolts[oldest].End ? i : oldest;
                }

                if (_jolts[oldest].Speed >= jolt.Speed && _jolts[oldest].Lifts(1f, now))
                {
                    return; // Sus cuerpos caerían de golpe al suelo.
                }

                _jolts.RemoveAt(oldest);
            }

            _jolts.Add(jolt);
        }

        /// <summary>
        /// Lo de ese sitio aún está en el aire por otra igual de fuerte: hasta que caiga no vuelve a saltar. Con la minigun, a 40
        /// explosiones por segundo, los cuerpos se quedaban flotando.
        /// </summary>
        private bool Airborne(in Jolt next, float now)
        {
            foreach (Jolt jolt in _jolts)
            {
                float near = math.saturate(1f - math.distancesq(next.Center.xz, jolt.Center.xz) / (jolt.Reach * jolt.Reach));
                if (jolt.Speed >= next.Speed && jolt.Lifts(near, now))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Una vez por fotograma. Sin explosiones no hace nada.</summary>
        public void Update(float now)
        {
            for (int i = _jolts.Count - 1; i >= 0; i--)
            {
                if (now >= _jolts[i].End)
                {
                    _jolts.RemoveAt(i);
                }
            }

            if (_jolts.Count == 0)
            {
                Clear();
                return;
            }

            float2 min = float.PositiveInfinity;
            float2 max = float.NegativeInfinity;
            for (int i = 0; i < _jolts.Count; i++)
            {
                Jolt jolt = _jolts[i];
                min = math.min(min, jolt.Center.xz - jolt.Reach);
                max = math.max(max, jolt.Center.xz + jolt.Reach);
                _places[i] = new Vector4(jolt.Center.x, jolt.Center.y, jolt.Center.z, 1f / (jolt.Reach * jolt.Reach));
                _times[i] = new Vector4(now - jolt.Since, jolt.Speed);
            }

            float2 center = 0.5f * (min + max);
            Shader.SetGlobalVector(AreaId, new Vector4(center.x, center.y, 0.25f * math.lengthsq(max - min), _jolts.Count));
            Shader.SetGlobalVectorArray(JoltsId, _places);
            Shader.SetGlobalVectorArray(TimesId, _times);
            _shown = true;
        }

        /// <summary>Todos al suelo.</summary>
        public void Clear()
        {
            _jolts.Clear();
            if (_shown)
            {
                _shown = false;
                Shader.SetGlobalVector(AreaId, Vector4.zero);
            }
        }
    }
}
