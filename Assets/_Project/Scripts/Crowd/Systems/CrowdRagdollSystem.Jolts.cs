using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>
    /// Las explosiones y los cadáveres que no revientan: la onda de las granadas, que los hace saltar en el sitio, y a cuál le da una bala. Nada de
    /// esto les despierta la física. Los que salen en trozos, en <see cref="GibBodies"/>.
    /// </summary>
    public sealed partial class CrowdRagdollSystem
    {
        private readonly CrowdJolts _jolts = new CrowdJolts();

        /// <summary>
        /// La onda de una granada (las balas no la levantan) de <paramref name="radius"/> metros: los muertos de alrededor saltan del sitio al momento y vuelven a
        /// caer en él. Es solo dibujo (ver <see cref="CrowdJolts"/>), así que no tiene tope.
        /// </summary>
        /// <param name="impulse">La fuerza con la que lanza a los que mata (m/s).</param>
        public static void JoltBodies(float3 center, float radius, float impulse)
        {
            CrowdRagdollSystem ragdolls = Current;
            if (ragdolls?._config != null)
            {
                ragdolls._jolts.Add(center, radius, impulse, UnityEngine.Time.time);
            }
        }

        /// <summary>
        /// Le dice al shader dónde se mide lo que salta cada cuerpo (CrowdJoltPivot): el centro de los que caen con la animación y la
        /// articulación de cada trozo. Una vez, al preparar los muñecos.
        /// </summary>
        private void ShareJoltPivots()
        {
            Shader.SetGlobalVector("_CrowdLyingX", _lying.X);
            Shader.SetGlobalVector("_CrowdLyingZ", _lying.Z);
            if (_slots.Count > 0)
            {
                _slots[0].Ragdoll.SharePieces(_looks?.FallenBody(0));
            }
        }

        private static CrowdRagdollSystem Current
        {
            get
            {
                World world = World.DefaultGameObjectInjectionWorld;
                return world != null && world.IsCreated ? world.GetExistingSystemManaged<CrowdRagdollSystem>() : null;
            }
        }

        /// <summary>Lo que le sobra por cada lado (m) a la caja de un cuerpo: la holgura con la que se dibuja, menos lo que abulta.</summary>
        private const float BoxSlack = 0.55f;

        /// <summary>
        /// El primer cuerpo entero del suelo al que da un rayo que baja, y en qué punto de él (m desde su origen): lo más cerca de la
        /// cadera que pasa. No tienen colisionadores, así que se mira la caja de cada uno. Los que ya son malla tumbada no cuentan:
        /// son los más lejanos y son miles.
        /// </summary>
        public static bool PickBody(Ray ray, float maxDistance, out float distance)
        {
            distance = maxDistance;
            CrowdRagdollSystem ragdolls = Current;
            return ragdolls?._config != null && ray.direction.y < 0f && ragdolls.PickBody(ray, ref distance);
        }

        private bool PickBody(Ray ray, ref float distance)
        {
            float maxDistance = distance;
            Vector3 direction = ray.direction;
            float length = Mathf.Max(new Vector2(direction.x, direction.z).magnitude, 0.001f);
            var line = new BodyLine
            {
                Origin = ray.origin,
                X = direction.x / length,
                Z = direction.z / length,
                Slope = direction.y / length,
            };
            float first = maxDistance;
            for (int i = _wholeResting.Next(-1); i >= 0; i = _wholeResting.Next(i))
            {
                Vector3 hips = _restPlaces[i];
                if (line.PassesBy(hips))
                {
                    Bounds box = _slots[i].Ragdoll.Box;
                    HitBox(ray.origin, direction, maxDistance, box.center, box.extents, hips, ref first, ref distance);
                }
            }

            for (int i = Corpses.WholeCount - 1; i >= 0; i--)
            {
                CrowdCorpse corpse = Corpses.Whole(i, out _);
                if (line.PassesBy(corpse.Hips))
                {
                    HitBox(ray.origin, direction, maxDistance, corpse.Center, corpse.Extents, corpse.Hips, ref first, ref distance);
                }
            }

            return first < maxDistance;
        }

        /// <summary>El rayo visto desde arriba. Con esto se descarta a casi todos sin mirar su caja: puede ser más de mil por bala.</summary>
        private struct BodyLine
        {
            /// <summary>Lo más que sale un cuerpo tumbado de su cadera (m).</summary>
            private const float HalfBody = 1.2f;

            public Vector3 Origin;
            public float X;
            public float Z;
            public float Slope;

            public readonly bool PassesBy(Vector3 hips)
            {
                float x = hips.x - Origin.x;
                float z = hips.z - Origin.z;
                float aside = x * Z - z * X;
                if (aside > HalfBody || aside < -HalfBody)
                {
                    return false;
                }

                float above = Origin.y + (x * X + z * Z) * Slope - hips.y; // A qué altura le pasa.
                float slack = 0.5f - HalfBody * Slope;
                return above < slack && above > -slack;
            }
        }

        private static void HitBox(float3 origin, float3 direction, float maxDistance, float3 center, float3 extents, float3 hips,
            ref float first, ref float distance)
        {
            float3 half = math.max(extents - BoxSlack, 0.1f);
            float3 a = (center - origin - half) / direction;
            float3 b = (center - origin + half) / direction;
            float enter = math.max(math.cmax(math.min(a, b)), 0f);
            float leave = math.min(math.cmin(math.max(a, b)), maxDistance);
            if (enter < leave && enter < first)
            {
                first = enter;
                distance = math.clamp(math.dot(hips - origin, direction), enter, leave);
            }
        }
    }
}
