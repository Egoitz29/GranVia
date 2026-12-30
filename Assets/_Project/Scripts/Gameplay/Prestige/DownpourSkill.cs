using System.Collections.Generic;
using GranVia.Crowd;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using Random = UnityEngine.Random;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Chaparrón (<see cref="PrestigeSkill.Downpour"/>): donde pega la bala de la pistola se abre un nubarrón de tinta que llueve plomo unos
    /// segundos. Disparar otra vez debajo lo renueva y lo agranda; hay un tope de nubes a la vez.
    /// </summary>
    internal sealed class DownpourSkill
    {
        private const float Height = 4.3f;
        private const float Nearest = 7f; // Encima del jugador no: solo se vería tinta.
        private const float FallSpeed = 26f;
        private const float DropsPerSecond = 150f;
        private const float PuffsPerSecond = 24f;
        private const float GrowPerShot = 0.35f;
        private const float MaxGrow = 1.8f;
        private const float RainDelay = 0.3f; // Primero se junta la nube.

        private sealed class Cloud
        {
            public Vector3 Ground;
            public float Top;
            public float Radius;
            public float Until;
            public float RainFrom;
            public float Kills; // Los que le toca matar ya.
            public float Drops;
            public float Puffs;
            public int Shots;
        }

        private readonly List<Cloud> _clouds = new List<Cloud>();
        private ParticleSystem _puffs;
        private ParticleSystem _rain;
        private float _nextThud;

        public string Status => _clouds.Count == 0 ? "Dispara: donde pega, llueve" : $"Nubes: {_clouds.Count} de {Prestige.Values.RainClouds:0}";

        public void Drop()
        {
            _clouds.Clear();
            if (_puffs != null)
            {
                _puffs.Clear();
                _rain.Clear();
            }
        }

        /// <summary>La bala ha pegado ahí.</summary>
        public void Open(Arsenal arsenal, Vector3 hit)
        {
            Vector3 feet = arsenal.Player.transform.position;
            Vector3 look = Vector3.ProjectOnPlane(arsenal.View.Eye.forward, Vector3.up).normalized;
            Vector3 flat = Vector3.ProjectOnPlane(hit - feet, Vector3.up);
            float far = Mathf.Clamp(flat.magnitude, Nearest, 40f);
            far = Mathf.Min(far, Mathf.Max(1.5f, Prestige.SolidDistance(feet + Vector3.up * 1.5f, look, far + 0.5f, out _) - 0.5f));
            Vector3 at = feet + look * far;
            Vector3 ground = Prestige.SolidDistance(at + Vector3.up * 2f, Vector3.down, 8f, out RaycastHit floor) < 8f ? floor.point : new Vector3(at.x, feet.y, at.z);

            float life = Prestige.Values.RainTime;
            Cloud cloud = _clouds.Find(other => Vector3.ProjectOnPlane(other.Ground - ground, Vector3.up).magnitude < other.Radius);
            if (cloud == null)
            {
                if (_clouds.Count >= Mathf.Max(1, Mathf.RoundToInt(Prestige.Values.RainClouds)))
                {
                    _clouds.RemoveAt(0); // La más vieja se deshace.
                }

                cloud = new Cloud { Ground = ground, Top = ground.y + Height, RainFrom = Time.time + RainDelay };
                _clouds.Add(cloud);
                arsenal.Sounds.ScytheThrow();
            }

            cloud.Shots++;
            cloud.Until = Time.time + life;
            cloud.Radius = Prestige.Values.RainRadius * Mathf.Min(MaxGrow, 1f + GrowPerShot * (cloud.Shots - 1));
            cloud.Puffs += 9f;

            // El borde de lo que moja, pintado en el suelo mientras dure.
            if (cloud.Shots == 1 || cloud.Shots <= 1 + Mathf.CeilToInt((MaxGrow - 1f) / GrowPerShot))
            {
                InkFx.Instance.Enso(cloud.Ground, cloud.Radius * 0.3f, cloud.Radius, 0.2f, InkFx.ShadowViolet, 0.25f, Mathf.Max(0.1f, life - 0.7f), 0.45f);
            }
        }

        public void Tick(Arsenal arsenal)
        {
            if (_clouds.Count == 0)
            {
                return;
            }

            if (_puffs == null)
            {
                Build();
            }

            float rate = Prestige.Values.RainRate * (1f + 0.25f * arsenal.Pierce);
            bool blasted = false;
            for (int i = _clouds.Count - 1; i >= 0; i--)
            {
                Cloud cloud = _clouds[i];
                if (Time.time >= cloud.Until)
                {
                    _clouds.RemoveAt(i);
                    continue;
                }

                float area = cloud.Radius / Mathf.Max(0.5f, Prestige.Values.RainRadius);
                Gather(cloud, area);
                if (Time.time < cloud.RainFrom)
                {
                    continue;
                }

                Pour(cloud, area);
                cloud.Kills = Mathf.Min(cloud.Kills + rate * area * Time.deltaTime, 3f);
                while (cloud.Kills >= 1f)
                {
                    cloud.Kills -= 1f;
                    if (!CrowdCommands.TryFindRandomAgentInRadius(cloud.Ground, cloud.Radius, (uint)Random.Range(1, int.MaxValue), out Entity agent, out float3 feet))
                    {
                        break;
                    }

                    Hit(arsenal, cloud, agent, feet, ref blasted);
                }
            }
        }

        private void Hit(Arsenal arsenal, Cloud cloud, Entity agent, Vector3 feet, ref bool blasted)
        {
            Vector3 head = feet + Vector3.up * 1.6f;
            Vector3 aside = Vector3.ProjectOnPlane(Random.insideUnitSphere, Vector3.up) * 0.5f;
            if (!CrowdCommands.KillWithImpact(agent, head, (Vector3.down + aside) * 4.5f, massive: true))
            {
                return;
            }

            Emit(new Vector3(feet.x, cloud.Top, feet.z), 0.07f, (cloud.Top - feet.y) / FallSpeed);
            BloodStains.Instance?.Spray(head, (Vector3.down + aside).normalized, 0.8f);
            InkFx.Instance.Footstep(feet, InkFx.ShadowViolet, 0.75f);
            PrestigeFx.Wisps(head, 2, 0.15f, Vector3.up * 0.7f, 0.2f, 0.5f, 0.4f);
            if (Time.time >= _nextThud)
            {
                _nextThud = Time.time + 0.06f;
                arsenal.Sounds.BodyImpact(Vector3.Distance(arsenal.View.Eye.position, head));
            }

            // Con plomo maldito, una de cada pocas gotas estalla; como mucho una por fotograma.
            if (!blasted && arsenal.CursedLevel > 0 && Random.value < 0.2f)
            {
                blasted = true;
                arsenal.Blast(feet + Vector3.up * 0.3f, Arsenal.CursedRadiusAt(arsenal.CursedLevel), 6f, true, shot: true);
            }
        }

        /// <summary>La nube: bocanadas de tinta aplastadas que se van relevando.</summary>
        private void Gather(Cloud cloud, float area)
        {
            float ending = Mathf.Clamp01((cloud.Until - Time.time) / 0.7f);
            cloud.Puffs += PuffsPerSecond * area * Time.deltaTime * (ending < 1f ? 0f : 1f);
            for (; cloud.Puffs >= 1f; cloud.Puffs -= 1f)
            {
                Vector2 at = Random.insideUnitCircle * (cloud.Radius * 0.85f);
                float middle = 1f - at.magnitude / cloud.Radius;
                _puffs.Emit(new ParticleSystem.EmitParams
                {
                    position = new Vector3(cloud.Ground.x + at.x, cloud.Top + Random.Range(-0.15f, 0.5f) * (0.5f + middle), cloud.Ground.z + at.y),
                    velocity = new Vector3(-at.y, 0f, at.x) * 0.25f, // Gira despacio sobre sí misma.
                    startSize = Mathf.Lerp(1.5f, 3f, middle) * Random.Range(0.85f, 1.15f),
                    startLifetime = Random.Range(1.1f, 1.7f),
                    startColor = Color.Lerp(InkFx.Hex(0x65529A), InkFx.Hex(0xA08CD6), Random.value),
                    rotation = Random.Range(-25f, 25f),
                }, 1);
            }
        }

        private void Pour(Cloud cloud, float area)
        {
            cloud.Drops += DropsPerSecond * area * Time.deltaTime;
            for (; cloud.Drops >= 1f; cloud.Drops -= 1f)
            {
                Vector2 at = Random.insideUnitCircle * cloud.Radius;
                Emit(new Vector3(cloud.Ground.x + at.x, cloud.Top, cloud.Ground.z + at.y), Random.Range(0.035f, 0.06f), Height / FallSpeed);
                if (Random.value < 0.12f)
                {
                    InkFx.Instance.Splash(new Vector3(cloud.Ground.x + at.x, cloud.Ground.y + 0.05f, cloud.Ground.z + at.y), Vector3.up, 2,
                        new Vector2(1f, 2.4f), new Vector2(0.02f, 0.05f), InkFx.Ink, 0.7f);
                }
            }
        }

        private void Emit(Vector3 from, float size, float life)
        {
            // Las que caerían pegadas a la cara no: una sola taparía media pantalla.
            Camera camera = Camera.main;
            if (camera != null && Vector3.ProjectOnPlane(from - camera.transform.position, Vector3.up).magnitude < 2.5f)
            {
                return;
            }

            _rain.Emit(new ParticleSystem.EmitParams
            {
                position = from,
                velocity = Vector3.down * FallSpeed,
                startSize = size,
                startLifetime = life,
                startColor = InkFx.ShadowViolet,
            }, 1);
        }

        private void Build()
        {
            _puffs = InkFx.NewSystem("Nubarrones", InkFx.PaintedSmoke("Nubarrón", InkFx.Hex(0x2C2347), 0.8f, InkFx.Ink), 260, 0f);
            InkFx.UsePuffSheet(_puffs);
            InkFx.SetFade(_puffs, 0.8f, 0.2f);
            InkFx.SetSize(_puffs, new AnimationCurve(new Keyframe(0f, 0.55f), new Keyframe(0.3f, 1f), new Keyframe(1f, 1.1f)));

            Material lead = InkFx.Painted("Lluvia de plomo", InkFx.Drop);
            lead.SetFloat("_Edge", 1f);
            lead.SetFloat("_EdgeFromVertex", 1f);
            lead.SetColor("_BodyColor", InkFx.Ink);
            lead.SetFloat("_EdgeWidth", 0.2f);
            lead.SetFloat("_EdgeGlow", 1.7f);
            _rain = InkFx.NewSystem("Lluvia de plomo", lead, 300, 0f);
            var streaks = _rain.GetComponent<ParticleSystemRenderer>();
            streaks.renderMode = ParticleSystemRenderMode.Stretch;
            streaks.lengthScale = 1f;
            streaks.velocityScale = 0.03f;
        }
    }
}
