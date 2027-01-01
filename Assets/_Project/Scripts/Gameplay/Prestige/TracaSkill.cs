using System.Collections.Generic;
using GranVia.Crowd;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Traca (<see cref="PrestigeSkill.Traca"/>): la granada del lanzagranadas no se queda donde cae. Va a botes calle adelante, por
    /// encima de las cabezas, y explota en cada uno; el último es el terremoto. En las paredes rebota. La suelta <see cref="GrenadeLauncher"/>.
    /// </summary>
    internal sealed class TracaSkill
    {
        private const float HopTime = 0.46f;
        private const float HopHeight = 2.7f;
        private const float Gravity = 8f * HopHeight / (HopTime * HopTime);
        private const int MostAtOnce = 10;
        private const int BlastsPerFrame = 2;

        private sealed class Cracker
        {
            public Transform Body;
            public SmokeTrail Trail;
            public Vector3 Position;
            public Vector3 Forward;
            public float Rise; // Velocidad hacia arriba.
            public float FloorY;
            public int Hops; // Los que lleva.
            public float Spin;
        }

        private readonly List<Cracker> _flying = new List<Cracker>();

        public string Status => _flying.Count > 0 ? $"Tracas en marcha: {_flying.Count}" : "Dispara a lo largo de la calle";

        private static int Hops => Mathf.Max(1, Mathf.RoundToInt(Prestige.Values.TracaHops));

        public void Drop()
        {
            _flying.ForEach(End);
            _flying.Clear();
        }

        /// <summary>La granada ha tocado algo: primer petardazo, y echa a botar hacia donde iba.</summary>
        public void Begin(Arsenal arsenal, Vector3 point, Vector3 direction)
        {
            direction = Vector3.ProjectOnPlane(direction, Vector3.up);
            var cracker = new Cracker
            {
                Position = point,
                Forward = direction.sqrMagnitude > 1e-4f ? direction.normalized : arsenal.Player.transform.forward,
            };
            if (_flying.Count >= MostAtOnce)
            {
                Finale(arsenal, cracker); // Demasiadas a la vez: esta acaba aquí.
                return;
            }

            var body = new GameObject("Traca");
            body.AddComponent<MeshFilter>().sharedMesh = PrestigeFx.Bullet;
            var renderer = body.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = PrestigeFx.Bone;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            body.transform.position = point;
            body.transform.localScale = Vector3.one * 2.6f;
            cracker.Body = body.transform;
            cracker.Trail = PrestigeFx.AddTrail(body.transform, 0.13f, 0.6f, 1.3f);
            _flying.Add(cracker);
            Land(arsenal, cracker);
        }

        public void Tick(Arsenal arsenal)
        {
            int blasts = 0;
            for (int i = _flying.Count - 1; i >= 0; i--)
            {
                Cracker cracker = _flying[i];
                if (blasts >= BlastsPerFrame && cracker.Rise < 0f)
                {
                    continue; // Espera un fotograma en el aire: así no estallan muchas a la vez.
                }

                if (!Fly(cracker))
                {
                    continue;
                }

                blasts++;
                if (cracker.Hops >= Hops)
                {
                    Finale(arsenal, cracker);
                    End(cracker);
                    _flying.RemoveAt(i);
                }
                else
                {
                    Land(arsenal, cracker);
                }
            }
        }

        /// <summary>Un paso por el aire. Devuelve si ha caído al suelo.</summary>
        private static bool Fly(Cracker cracker)
        {
            float time = Mathf.Min(Time.deltaTime, 0.05f);
            float speed = Prestige.Values.TracaHop / HopTime;
            Vector3 from = cracker.Position;
            float step = speed * time;
            // A la altura de las cabezas: las jardineras, los bancos y las papeleras los salta.
            var chest = new Vector3(from.x, Mathf.Max(from.y, cracker.FloorY + 1.6f), from.z);
            Prestige.SolidDistance(chest, cracker.Forward, step + 0.4f, out RaycastHit wall);
            if (wall.collider != null)
            {
                Vector3 bounced = Vector3.ProjectOnPlane(Vector3.Reflect(cracker.Forward, wall.normal), Vector3.up);
                cracker.Forward = bounced.sqrMagnitude > 0.01f ? bounced.normalized : -cracker.Forward;
                InkFx.Instance.Splash(wall.point, wall.normal, 6, new Vector2(2f, 5f), new Vector2(0.03f, 0.07f), InkFx.Gold, 0.8f);
            }
            else
            {
                cracker.Position += cracker.Forward * step;
            }

            cracker.Rise -= Gravity * time;
            float fall = cracker.Rise * time;
            bool landed = false;
            if (fall < 0f)
            {
                // Desde algo más arriba, para no colarse por el suelo; si no hay, cae a la altura del último bote.
                Prestige.SolidDistance(cracker.Position + Vector3.up * 0.3f, Vector3.down, 0.3f - fall, out RaycastHit floor);
                if (floor.collider != null) // Y no comparar distancias: por redondeo, a veces salía suelo donde no había.
                {
                    cracker.Position = floor.point;
                    landed = true;
                }
                else if (cracker.Position.y + fall < cracker.FloorY - 3f)
                {
                    landed = true;
                }
            }

            if (!landed)
            {
                cracker.Position += Vector3.up * fall;
            }

            cracker.Spin += 1300f * time;
            cracker.Body.SetPositionAndRotation(cracker.Position + Vector3.up * 0.1f, Quaternion.LookRotation(cracker.Forward) * Quaternion.Euler(cracker.Spin, 0f, 0f));
            if (!landed)
            {
                InkFx.Instance.Splash(cracker.Position, (Vector3.up * 0.6f - cracker.Forward).normalized, 2, new Vector2(2f, 5f), new Vector2(0.02f, 0.06f), Random.value < 0.5f ? InkFx.Ember : InkFx.Gold, 0.5f);
            }

            return landed;
        }

        private static void Land(Arsenal arsenal, Cracker cracker)
        {
            LauncherMotion m = arsenal.View.Launcher.Motion;
            float radius = arsenal.BlastRadius * m.blastScale * Prestige.Values.TracaBlast;
            arsenal.Blast(cracker.Position + Vector3.up * 0.2f, radius, m.blastImpulse * 0.7f, loudness: m.blastLoudness * 0.55f);
            InkFx ink = InkFx.Instance;
            ink.Splash(cracker.Position + Vector3.up * 1.4f, Vector3.up, 10, new Vector2(3f, 8f), new Vector2(0.03f, 0.08f), InkFx.Gold, 0.9f);
            ink.Smoke(cracker.Position + Vector3.up * 2f, 2, 0.5f, new Vector2(0.6f, 1.1f), new Vector2(0.4f, 0.7f), Vector3.up * 1.5f, InkFx.Hex(0x6A54B0));
            Rumble.Pulse(0.3f, 0.4f, 0.1f);
            cracker.Hops++;
            cracker.FloorY = cracker.Position.y;
            cracker.Position += Vector3.up * 0.15f;
            cracker.Rise = Gravity * HopTime * 0.5f;
        }

        /// <summary>El terremoto: el último, el doble de gordo.</summary>
        private static void Finale(Arsenal arsenal, Cracker cracker)
        {
            float radius = arsenal.BlastRadius * arsenal.View.Launcher.Motion.blastScale * Prestige.Values.TracaFinale;
            PrestigeFx.InkBurst(arsenal, cracker.Position + Vector3.up * 0.4f, radius);
            InkFx.Instance.Splash(cracker.Position + Vector3.up * 2f, Vector3.up, 26, new Vector2(4f, 11f), new Vector2(0.04f, 0.1f), InkFx.Gold, 0.9f);
            arsenal.Launcher.Scatter(cracker.Position);
        }

        private static void End(Cracker cracker)
        {
            cracker.Trail?.Release();
            if (cracker.Body != null)
            {
                Object.Destroy(cracker.Body.gameObject);
            }
        }
    }
}
