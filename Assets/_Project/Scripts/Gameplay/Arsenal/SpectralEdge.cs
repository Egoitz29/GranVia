using System.Collections;
using System.Collections.Generic;
using GranVia.Crowd;
using GranVia.Gameplay.Lab;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Rendering;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Filo espectral, el pacto de cuerpo a cuerpo: el golpe sigue más allá de la hoja. El cuchillo y la motosierra se
    /// llevan también a los que hay detrás de la víctima (<see cref="Through"/>); el tajo de la guadaña suelta una media
    /// luna violeta que avanza unos metros segando un pasillo (<see cref="Wave"/>). Todo tiene tope de muertos.
    /// Sale de <see cref="Upgrades.UpgradeSystem"/> por <see cref="Arsenal.SpectralEdge"/>.
    /// </summary>
    internal static class SpectralEdge
    {
        /// <summary>Hasta dónde (m) busca detrás de la víctima y lo que se puede apartar de la línea del golpe.</summary>
        private const float ThroughDepth = 4f;
        private const float ThroughHalfWidth = 0.9f;

        private const float WaveSpeed = 20f;
        private const float WaveHalfWidth = 1.7f;

        /// <summary>Muertos, como mucho, por cada metro que avanza la media luna: 24 en total al nivel máximo.</summary>
        private const int WaveVictimsPerMeter = 4;

        private const int CrescentPoints = 13;

        private static readonly List<CrowdCommands.NearAgent> Near = new List<CrowdCommands.NearAgent>();
        private static readonly RaycastHit[] Walls = new RaycastHit[24];
        private static readonly Vector3[] Points = new Vector3[CrescentPoints];
        private static Material _glow;
        private static Material _ink;

        /// <summary>Muertos de más por golpe del cuchillo y la motosierra.</summary>
        public static int VictimsAt(int level) => level <= 0 ? 0 : 1 << (Mathf.Min(level, 3) - 1);

        /// <summary>Metros que avanza la media luna de la guadaña.</summary>
        public static float MetersAt(int level) => 2f * Mathf.Clamp(level, 0, 3);

        /// <summary>
        /// El golpe atraviesa a la víctima (con los pies en <paramref name="feet"/>) y sigue por
        /// <paramref name="direction"/>: mata a los más cercanos que haya detrás. Devuelve cuántos.
        /// </summary>
        public static int Through(Arsenal arsenal, Entity victim, Vector3 feet, Vector3 direction, float height, float impulse, Vector3 cutNormal = default)
        {
            int most = VictimsAt(arsenal.SpectralEdge);
            direction = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
            if (most <= 0 || direction == Vector3.zero)
            {
                return 0;
            }

            Vector3 from = feet + Vector3.up * height;
            float depth = Open(from, direction, ThroughDepth);
            CrowdCommands.CollectNearestAgents(feet, ThroughDepth, Near);
            Vector3 last = from;
            int kills = 0;
            foreach (CrowdCommands.NearAgent near in Near)
            {
                Vector3 to = (Vector3)near.Position - feet;
                float along = Vector3.Dot(to, direction);
                float aside = Vector3.ProjectOnPlane(to - direction * along, Vector3.up).magnitude;
                if (near.Agent == victim || along < 0.1f || along > depth || aside > ThroughHalfWidth)
                {
                    continue;
                }

                Vector3 point = (Vector3)near.Position + Vector3.up * height;
                Vector3 push = direction * impulse;
                bool killed = cutNormal.sqrMagnitude > 0.5f
                    ? CrowdCommands.KillWithSlash(near.Agent, point, push, cutNormal)
                    : CrowdCommands.KillWithImpact(near.Agent, point, push);
                if (!killed)
                {
                    continue;
                }

                last = point;
                LabBolt.Hit(point, 0.5f);
                if (++kills >= most)
                {
                    break;
                }
            }

            if (kills > 0)
            {
                LabBolt.Spawn(from, last, InkFx.ShadowViolet, 0.22f, 0.05f);
            }

            return kills;
        }

        /// <summary>
        /// La media luna de la guadaña: sale donde acaba el tajo (a <paramref name="start"/> metros de los pies) y avanza
        /// segando un pasillo hasta el final o hasta la primera pared.
        /// </summary>
        public static void Wave(Arsenal arsenal, Vector3 feet, Vector3 forward, float start, Vector3 sweep, float impulse, Vector3 cutNormal, Vector3 bladePoint, Vector3 bladeNormal)
        {
            float meters = MetersAt(arsenal.SpectralEdge);
            if (meters <= 0f)
            {
                return;
            }

            float end = Open(feet + Vector3.up * 1.1f, forward, start + meters);
            if (end > start)
            {
                arsenal.StartCoroutine(Advance(feet, forward, start, end, sweep, impulse, cutNormal, bladePoint, bladeNormal));
            }
        }

        private static IEnumerator Advance(Vector3 feet, Vector3 forward, float start, float end, Vector3 sweep, float impulse, Vector3 cutNormal, Vector3 bladePoint, Vector3 bladeNormal)
        {
            GameObject crescent = MakeCrescent(out LineRenderer ink, out LineRenderer glow);
            Vector3 up = cutNormal.sqrMagnitude > 0.5f ? cutNormal.normalized : Vector3.up;
            Vector3 right = Vector3.Cross(up, forward).normalized;
            float front = start;
            float reaped = start;
            while (front < end)
            {
                front = Mathf.Min(end, front + WaveSpeed * Time.deltaTime);

                // Se siega metro a metro, no en cada fotograma: así el tope no depende de los FPS.
                while (reaped < end && front >= Mathf.Min(end, reaped + 1f))
                {
                    reaped = Mathf.Min(end, reaped + 1f);

                    // Un sector cada vez más estrecho: a esa distancia mide siempre lo mismo de ancho.
                    float halfAngle = Mathf.Atan2(WaveHalfWidth, reaped) * Mathf.Rad2Deg;
                    CrowdCommands.KillInArc(feet, forward, reaped, halfAngle, sweep, impulse, feet.y + 1.1f, cutNormal, bladePoint, bladeNormal,
                        maxVictims: WaveVictimsPerMeter);
                }

                float left = 1f - 0.6f * Mathf.InverseLerp(start, end, front);
                Vector3 center = feet + Vector3.up * 1.1f + forward * front;
                for (int i = 0; i < CrescentPoints; i++)
                {
                    float t = 2f * i / (CrescentPoints - 1f) - 1f;
                    Points[i] = center + right * (WaveHalfWidth * t) - forward * (0.9f * t * t);
                }

                ink.widthMultiplier = 0.2f * left;
                glow.widthMultiplier = 0.1f * left;
                ink.SetPositions(Points);
                glow.SetPositions(Points);
                yield return null;
            }

            Object.Destroy(crescent);
        }

        /// <summary>Metros libres hacia delante hasta la primera pared. Los cuerpos y el jugador no cuentan.</summary>
        private static float Open(Vector3 from, Vector3 direction, float distance)
        {
            int count = Physics.RaycastNonAlloc(from, direction, Walls, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (Walls[i].rigidbody == null && Walls[i].collider is not CharacterController)
                {
                    distance = Mathf.Min(distance, Walls[i].distance);
                }
            }

            return distance;
        }

        private static GameObject MakeCrescent(out LineRenderer ink, out LineRenderer glow)
        {
            if (_ink == null)
            {
                _ink = InkFx.Painted("Filo espectral: tinta", InkFx.Stroke);
                _glow = InkFx.Additive("Filo espectral: brillo", Texture2D.whiteTexture, 1.8f, true);
                _glow.renderQueue = 3001;
            }

            var crescent = new GameObject("Filo espectral");
            ink = Line(crescent, "Tinta", _ink, InkFx.Hex(0x3A1F78));
            glow = Line(crescent, "Brillo", _glow, InkFx.ShadowViolet);
            return crescent;
        }

        private static LineRenderer Line(GameObject parent, string name, Material material, Color color)
        {
            var child = new GameObject(name);
            child.transform.SetParent(parent.transform, false);
            var line = child.AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.positionCount = CrescentPoints;
            line.widthCurve = new AnimationCurve(new Keyframe(0f, 0.05f), new Keyframe(0.5f, 1f), new Keyframe(1f, 0.05f)); // Afilada en las puntas.
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.startColor = line.endColor = color;
            return line;
        }
    }
}
