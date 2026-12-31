using System.Collections.Generic;
using GranVia.Crowd;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Santos de plomo (<see cref="PrestigeSkill.Saints"/>): al que le da la minigun se vuelve estatua de plomo, con su aureola, y se cae de
    /// espaldas. A quien pilla debajo lo vuelve estatua también, y así como un dominó. Al llegar al suelo se rompen.
    /// </summary>
    internal sealed class SaintsSkill
    {
        private const float FallTime = 0.62f;
        private const float TouchAt = 0.62f; // En qué parte de la caída da al de delante.
        private const float Down = 88f; // Grados.
        private const float Rest = 0.16f; // Tumbada antes de romperse.
        private const float Fan = 24f; // Lo que se tuerce la fila en cada paso.
        private const float BlastEvery = 0.14f;
        private const int Most = 90;

        private sealed class Statue
        {
            public CrowdDouble Double;
            public Vector3 Feet;
            public Quaternion Facing;
            public Vector3 Fall;
            public float Scale;
            public float Phase;
            public float Age;
            public int Step;
            public bool Touched;
            public bool Landed;
        }

        private readonly CrowdDouble.Cast _cast = new CrowdDouble.Cast("Santo de plomo", new Vector4(0.3f, 0.315f, 0.4f, 1f), new Vector4(0.03f, 0.025f, 0.06f, 0f), plain: true);
        private readonly List<Statue> _statues = new List<Statue>();
        private readonly List<CrowdCommands.RayHit> _hits = new List<CrowdCommands.RayHit>();
        private readonly List<CrowdCommands.NearAgent> _near = new List<CrowdCommands.NearAgent>();
        private static Material _lead;
        private ParticleSystem _shards;
        private int _bullets;
        private int _made;
        private float _nextThud;
        private float _nextBlast;

        public string Status => $"Estatuas: {_statues.Count} en pie · {_made} hechas";

        public void Drop()
        {
            _statues.ForEach(statue => statue.Double.Remove());
            _statues.Clear();
            (_bullets, _made) = (0, 0);
        }

        /// <summary>Una bala: el primero al que da, estatua. Va antes que la bala de verdad, que sigue hacia los de detrás.</summary>
        public void Shoot(Arsenal arsenal, Ray ray, float range)
        {
            if (++_bullets < Mathf.RoundToInt(Prestige.Values.SaintBullets) || _statues.Count >= Most || !_cast.Ready())
            {
                return;
            }

            float reach = CrowdRagdollSystem.RaycastSolid(ray, out RaycastHit wall, range) ? wall.distance : range;
            CrowdCommands.PickAgentsAlongRay(ray, reach, _hits);
            if (_hits.Count == 0)
            {
                return;
            }

            _bullets = 0;
            Vector3 fall = Vector3.ProjectOnPlane(ray.direction, Vector3.up).normalized;
            if (Turn(_hits[0].Agent, fall, 0))
            {
                Vector3 point = ray.GetPoint(_hits[0].Distance);
                arsenal.Effects.StoneHit(point, -ray.direction);
                Shards(point, -ray.direction * 2f, 3, 0.05f);
            }
        }

        public void Tick(Arsenal arsenal)
        {
            for (int i = _statues.Count - 1; i >= 0; i--)
            {
                Statue statue = _statues[i];
                if (!Drop(arsenal, statue))
                {
                    statue.Double.Remove();
                    _statues.RemoveAt(i);
                }
            }
        }

        private bool Turn(Entity agent, Vector3 fall, int step)
        {
            if (!CrowdCommands.TryGetLivingAgentPosition(agent, out Unity.Mathematics.float3 feet))
            {
                return false;
            }

            Vector3 facing = CrowdCommands.GetAgentForward(agent);
            CrowdDouble.Person person = _cast.Of(agent);
            if (!CrowdCommands.Swallow(agent))
            {
                return false;
            }

            var statue = new Statue
            {
                Double = _cast.Build(person),
                Feet = feet,
                Facing = Quaternion.LookRotation(facing.sqrMagnitude > 0.01f ? facing : -fall),
                Fall = Quaternion.Euler(0f, Random.Range(-Fan, Fan) * Mathf.Min(1, step), 0f) * fall,
                Scale = person.Scale,
                Phase = Random.value,
                Step = step,
            };
            Crown(statue.Double.Body);
            Pose(statue);
            PrestigeFx.Wisps(statue.Feet + Vector3.up * 1.5f, 2, 0.35f, Vector3.up * 0.9f, 0.3f, 0.5f, 0.4f);
            _statues.Add(statue);
            _made++;
            return true;
        }

        private bool Drop(Arsenal arsenal, Statue statue)
        {
            statue.Age += Time.deltaTime;
            float t = statue.Age / FallTime;
            if (!statue.Touched && t >= TouchAt)
            {
                statue.Touched = true;
                Topple(statue);
            }

            if (!statue.Landed && t >= 1f)
            {
                statue.Landed = true;
                Land(arsenal, statue);
            }

            if (statue.Age >= FallTime + Rest)
            {
                Break(statue);
                return false;
            }

            Pose(statue);
            return true;
        }

        /// <summary>Le cae encima al de delante: otra estatua. En el último paso, lo aplasta y ya está.</summary>
        private void Topple(Statue statue)
        {
            int left = Mathf.RoundToInt(Prestige.Values.SaintTopple);
            bool last = statue.Step + 1 >= Mathf.RoundToInt(Prestige.Values.SaintChain) || _statues.Count >= Most;
            CrowdCommands.CollectNearestAgents(statue.Feet + statue.Fall * (1.25f * statue.Scale), 0.95f, _near);
            foreach (CrowdCommands.NearAgent near in _near)
            {
                if (left <= 0)
                {
                    return;
                }

                if (last)
                {
                    Vector3 chest = (Vector3)near.Position + Vector3.up * 1.2f;
                    if (CrowdCommands.KillWithImpact(near.Agent, chest, statue.Fall * 4f + Vector3.down, massive: true))
                    {
                        BloodStains.Instance?.Spray(chest, statue.Fall, 1f);
                        left--;
                    }
                }
                else if (Turn(near.Agent, statue.Fall, statue.Step + 1))
                {
                    left--;
                }
            }
        }

        private void Land(Arsenal arsenal, Statue statue)
        {
            Vector3 head = statue.Feet + statue.Fall * (1.5f * statue.Scale) + Vector3.up * 0.15f;
            InkFx.Instance.Smoke(head, 1, 0.3f, new Vector2(0.45f, 0.8f), new Vector2(0.35f, 0.6f), Vector3.up * 0.6f, InkFx.Hex(0x8C86A0));
            if (Time.time >= _nextThud)
            {
                _nextThud = Time.time + 0.07f;
                float far = Vector3.Distance(arsenal.View.Eye.position, head);
                arsenal.Sounds.SmallBlast(far + 12f);
                arsenal.Player.AddShake(Mathf.Clamp01(0.16f - far * 0.008f));
            }

            if (arsenal.CursedLevel > 0 && Time.time >= _nextBlast)
            {
                _nextBlast = Time.time + BlastEvery;
                arsenal.Blast(head, Arsenal.CursedRadiusAt(arsenal.CursedLevel), 6f, shot: true, loudness: 0.5f);
            }
        }

        private void Break(Statue statue)
        {
            for (int i = 0; i < 4; i++)
            {
                Vector3 at = statue.Feet + statue.Fall * (statue.Scale * (0.3f + 0.45f * i)) + Vector3.up * 0.2f;
                Shards(at, Vector3.up * 2.6f + statue.Fall, 3, i == 0 ? 0.2f : 0.15f);
            }

            PrestigeFx.Wisps(statue.Feet + statue.Fall + Vector3.up * 0.4f, 3, 0.6f, Vector3.up * 1.3f, 0.4f, 0.8f, 0.5f); // El alma, que se le va.
        }

        /// <summary>Gira sobre los pies, cada vez más deprisa, y al dar en el suelo rebota un pelo.</summary>
        private static void Pose(Statue statue)
        {
            float t = Mathf.Clamp01(statue.Age / FallTime);
            float angle = Down * t * t * t;
            if (statue.Landed)
            {
                angle -= 5f * Mathf.Sin(Mathf.Clamp01((statue.Age - FallTime) / Rest) * Mathf.PI);
            }

            Quaternion fall = Quaternion.AngleAxis(angle, Vector3.Cross(Vector3.up, statue.Fall));
            statue.Double.Pose(statue.Feet + Vector3.up * (0.14f * t * t), fall * statue.Facing, statue.Scale, statue.Phase);
        }

        // ------------------------------------------------------------ Cómo se ve

        private void Shards(Vector3 at, Vector3 speed, int count, float size)
        {
            if (_shards == null)
            {
                _lead = new Material(PrestigeFx.Bone) { name = "Plomo" };
                _lead.SetColor("_BaseColor", InkFx.Hex(0x9A9CB0));
                _shards = InkFx.NewSystem("Plomo roto", _lead, 500, 1.5f);
                ParticleSystem.MainModule main = _shards.main;
                main.startSize3D = true;
                main.startRotation3D = true;
                var renderer = _shards.GetComponent<ParticleSystemRenderer>();
                renderer.renderMode = ParticleSystemRenderMode.Mesh;
                renderer.mesh = InkFx.Rock;
                renderer.alignment = ParticleSystemRenderSpace.World;
                InkFx.SetSize(_shards, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.75f, 1f), new Keyframe(1f, 0f)));
                ParticleSystem.RotationOverLifetimeModule turn = _shards.rotationOverLifetime;
                turn.enabled = true;
                turn.separateAxes = true;
            }

            for (int i = 0; i < count; i++)
            {
                var emit = new ParticleSystem.EmitParams
                {
                    position = at + Random.insideUnitSphere * 0.2f,
                    velocity = speed * Random.Range(0.5f, 1.2f) + Random.insideUnitSphere * 1.8f,
                    startSize3D = Vector3.Scale(Vector3.one * (size * Random.Range(0.6f, 1.3f)), new Vector3(1f, Random.Range(0.5f, 1f), Random.Range(0.7f, 1.3f))),
                    startLifetime = Random.Range(0.6f, 1f),
                    startColor = Color.white,
                    rotation3D = Random.insideUnitSphere * 180f,
                    angularVelocity3D = Random.insideUnitSphere * 500f,
                };
                _shards.Emit(emit, 1);
            }
        }

        private static void Crown(Transform body)
        {
            Transform halo = PrestigeFx.NewHalo(body);
            halo.localPosition = new Vector3(0f, 2.02f, -0.06f);
            halo.localRotation = Quaternion.Euler(-14f, 0f, 0f);
            halo.localScale = Vector3.one * 0.23f;
        }
    }
}
