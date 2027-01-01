using System.Collections.Generic;
using GranVia.Crowd;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace GranVia.Gameplay
{
    /// <summary>
    /// El rosario (<see cref="PrestigeSkill.Rosary"/>): los casquillos de la minigun no caen, giran alrededor del jugador como las cuentas de
    /// un rosario y golpean a quien se arrima. Al soltar el clic, o al vaciarse la caja, salen una detrás de otra y cada una va de víctima
    /// en víctima.
    /// </summary>
    internal sealed class RosarySkill
    {
        private const float Radius = 1.75f;
        private const int CordPoints = 48;
        private const float Turn = 190f; // Grados por segundo.
        private const float LowRing = -0.56f; // Metros respecto a los ojos.
        private const float HighRing = 0.66f;
        private const float LaunchGap = 0.022f;
        private const float Speed = 32f;
        private const float Steer = 13f;
        private const float Touch = 0.75f;
        private const float MaxFlight = 2.6f;
        private const float SeekEvery = 0.25f;
        private const float SeekAhead = 15f;
        private const float SeekRadius = 20f;
        private const float GuardEvery = 0.16f;
        private const float GuardReach = 2.3f;
        private const float BlastEvery = 0.14f;
        private const int KillsPerFrame = 12;
        private const int Tens = 10; // Una de cada diez, la gorda: los padrenuestros.

        private sealed class Bead
        {
            public Transform Body;
            public SmokeTrail Trail;
            public bool Flying;
            public bool Big;
            public float Born;
            public float Wait;
            public float Flight;
            public int Left;
            public Entity Target;
            public Vector3 Position;
            public Vector3 Velocity;
        }

        private readonly List<Bead> _ring = new List<Bead>();
        private readonly List<Bead> _flying = new List<Bead>();
        private readonly Stack<Bead> _spare = new Stack<Bead>();
        private readonly List<CrowdCommands.NearAgent> _near = new List<CrowdCommands.NearAgent>();
        private readonly List<CrowdCommands.NearAgent> _close = new List<CrowdCommands.NearAgent>();
        private readonly HashSet<Entity> _taken = new HashSet<Entity>();
        private readonly LineRenderer[] _cords = new LineRenderer[2];
        private static Material _brass;
        private float _bullets;
        private float _angle;
        private float _idle;
        private float _nextSeek;
        private float _nextGuard;
        private float _nextBlast;
        private int _kills;
        private int _best;

        public string Status => _flying.Count > 0
            ? $"Cuentas sueltas: {_flying.Count} · muertos {_kills}"
            : _ring.Count > 0 ? $"Cuentas: {_ring.Count} de {Prestige.Values.RosaryMax:0} · suelta el clic" : $"Mantén el clic · récord: {_best}";

        public void Drop()
        {
            foreach (List<Bead> beads in new[] { _ring, _flying })
            {
                foreach (Bead bead in beads)
                {
                    Discard(bead);
                }

                beads.Clear();
            }

            while (_spare.Count > 0)
            {
                Discard(_spare.Pop());
            }

            HideCords();
            _taken.Clear();
            (_bullets, _kills, _best) = (0f, 0, 0);
        }

        /// <summary>Una bala disparada: cada pocas, otra cuenta.</summary>
        public void Feed(Vector3 from)
        {
            int most = Mathf.RoundToInt(Prestige.Values.RosaryMax);
            if (_ring.Count >= most || ++_bullets < Prestige.Values.RosaryBullets)
            {
                return;
            }

            _bullets = 0f;
            Bead bead = _spare.Count > 0 ? _spare.Pop() : Build();
            bead.Big = _ring.Count % Tens == Tens - 1;
            bead.Body.GetComponent<MeshRenderer>().sharedMaterial = bead.Big ? PrestigeFx.Bone : Brass;
            bead.Flying = false;
            bead.Born = Time.time;
            bead.Position = from;
            bead.Body.position = from;
            bead.Trail.Emitting = false;
            bead.Trail.Clear();
            bead.Body.gameObject.SetActive(true);
            _ring.Add(bead);
            if (_ring.Count == most)
            {
                // Completo: se nota, para que se sepa que ya no crece.
                Arsenal arsenal = Arsenal.Instance;
                InkFx.Instance.Enso(arsenal.Player.transform.position, 0.5f, 2.4f, 0.24f, InkFx.Gold, 0.2f, 0.15f, 0.35f);
                arsenal.Sounds.KnifeCatch();
                Rumble.Pulse(0.3f, 0.5f, 0.12f);
            }
        }

        /// <summary>Con la cámara ya en su sitio: giran con ella.</summary>
        public void Tick(Arsenal arsenal)
        {
            if (_ring.Count > 0)
            {
                bool firing = arsenal.UsingMinigun && arsenal.Minigun != null && arsenal.Minigun.Shooting;
                _idle = firing ? 0f : _idle + Time.deltaTime;
                if (_idle > 0.1f)
                {
                    Release(arsenal);
                }
                else
                {
                    Orbit(arsenal);
                }
            }

            if (_flying.Count > 0)
            {
                Fly(arsenal);
            }
        }

        private void Orbit(Arsenal arsenal)
        {
            Vector3 center = arsenal.View.Eye.position;
            float full = _ring.Count / Mathf.Max(1f, Prestige.Values.RosaryMax);
            _angle = Mathf.Repeat(_angle + Turn * (0.7f + 0.8f * full) * Time.deltaTime, 360f);
            float blend = 1f - Mathf.Exp(-16f * Time.deltaTime);
            for (int i = 0; i < _ring.Count; i++)
            {
                // Una vuelta por debajo de la mira y otra por encima de la cabeza, inclinadas al revés: delante no tapan a nadie.
                bool low = i % 2 == 0;
                float around = (low ? _angle : -_angle) + i * 360f / _ring.Count;
                Vector3 place = center + Around(around, low);
                Vector3 out_ = Vector3.ProjectOnPlane(place - center, Vector3.up).normalized;
                Bead bead = _ring[i];
                float settled = Mathf.Clamp01((Time.time - bead.Born) / 0.4f);
                bead.Position = settled >= 1f ? place : Vector3.Lerp(bead.Position, place, Mathf.Max(blend, settled * settled));
                Vector3 along = Vector3.Cross(Vector3.up, out_) * (low ? 1f : -1f);
                bead.Body.SetPositionAndRotation(bead.Position, Quaternion.LookRotation(along) * Quaternion.Euler(0f, 0f, Time.time * 400f + i * 40f));
                bead.Body.localScale = Vector3.one * ((bead.Big ? 0.75f : 0.52f) * Mathf.Lerp(0.3f, 1f, settled));
            }

            Cord(center, true, full);
            Cord(center, false, full);
            if (_ring.Count >= 6 && Time.time >= _nextGuard)
            {
                _nextGuard = Time.time + GuardEvery;
                Guard(arsenal);
            }
        }

        /// <summary>El cordón que ensarta las cuentas: se ve el rosario entero aunque aún tenga pocas.</summary>
        private void Cord(Vector3 center, bool low, float full)
        {
            ref LineRenderer line = ref _cords[low ? 0 : 1];
            if (line == null)
            {
                line = new GameObject("Cordón del rosario").AddComponent<LineRenderer>();
                line.sharedMaterial = InkFx.Instance.StrokeMaterial;
                line.loop = true;
                line.positionCount = CordPoints;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                var block = new MaterialPropertyBlock();
                block.SetColor("_EdgeColor", InkFx.ShadowViolet);
                block.SetColor("_Tint", InkFx.Hex(0x6B3FE0));
                line.SetPropertyBlock(block);
            }

            line.enabled = true;
            line.widthMultiplier = 0.014f + 0.022f * full;
            for (int i = 0; i < CordPoints; i++)
            {
                line.SetPosition(i, center + Around(i * 360f / CordPoints, low) + Vector3.up * (0.012f * Mathf.Sin(Time.time * 17f + i * 1.7f)));
            }
        }

        private void HideCords()
        {
            foreach (LineRenderer line in _cords)
            {
                if (line != null)
                {
                    line.enabled = false;
                }
            }
        }

        private static Vector3 Around(float degrees, bool low) =>
            Quaternion.Euler(low ? 5f : -7f, 0f, low ? 4f : -5f) * (Quaternion.Euler(0f, degrees, 0f) * Vector3.forward) * (low ? Radius : Radius * 1.15f)
            + Vector3.up * (low ? LowRing : HighRing);

        /// <summary>El que se arrima se lleva un golpe de cuenta.</summary>
        private void Guard(Arsenal arsenal)
        {
            Vector3 feet = arsenal.Player.transform.position;
            CrowdCommands.CollectNearestAgents(feet, GuardReach, _close);
            foreach (CrowdCommands.NearAgent near in _close)
            {
                Vector3 chest = (Vector3)near.Position + Vector3.up * 1.3f;
                Vector3 away = Vector3.ProjectOnPlane(chest - feet, Vector3.up).normalized;
                if (CrowdCommands.KillWithImpact(near.Agent, chest, away * 7f + Vector3.up * 2f, massive: true))
                {
                    BloodStains.Instance?.Spray(chest, away, 0.8f);
                    InkFx.Instance.Splash(chest, away, 4, new Vector2(2f, 5f), new Vector2(0.03f, 0.07f), InkFx.Ink, 0.7f);
                    arsenal.Sounds.BodyImpact(2f);
                    return;
                }
            }
        }

        private void Release(Arsenal arsenal)
        {
            Vector3 look = arsenal.View.Eye.forward;
            Vector3 center = arsenal.View.Eye.position;
            _kills = 0;
            _nextSeek = 0f;
            // Primero las que ya están delante.
            _ring.Sort((a, b) => Vector3.Dot(b.Position - center, look).CompareTo(Vector3.Dot(a.Position - center, look)));
            for (int i = 0; i < _ring.Count; i++)
            {
                Bead bead = _ring[i];
                bead.Wait = i * LaunchGap;
                bead.Flight = 0f;
                bead.Left = Mathf.Max(1, Mathf.RoundToInt(Prestige.Values.RosaryKills)) + (bead.Big ? 2 : 0);
                bead.Target = Entity.Null;
                _flying.Add(bead);
            }

            bool many = _ring.Count >= 12;
            _ring.Clear();
            HideCords();
            _idle = 0f;
            arsenal.Sounds.ScytheThrow();
            if (many)
            {
                Vector3 feet = arsenal.Player.transform.position;
                InkFx.Instance.Enso(feet, 0.8f, 4.2f, 0.3f, InkFx.ShadowViolet, 0.16f, 0.08f, 0.35f);
                PrestigeFx.Wisps(center + look * 1.8f, 8, 0.8f, look * 4f, 0.26f, 0.5f, 0.4f);
                arsenal.Player.AddShake(0.3f, 0.35f);
                Rumble.Pulse(0.6f, 0.6f, 0.2f);
            }
        }

        private void Fly(Arsenal arsenal)
        {
            float time = Mathf.Min(Time.deltaTime, 1f / 30f);
            Transform eye = arsenal.View.Eye;
            if (Time.time >= _nextSeek)
            {
                _nextSeek = Time.time + SeekEvery;
                Vector3 ahead = Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized;
                CrowdCommands.CollectNearestAgents(arsenal.Player.transform.position + ahead * SeekAhead, SeekRadius, _near);
                _taken.Clear();
                foreach (Bead bead in _flying)
                {
                    _taken.Add(bead.Target);
                }
            }

            int kills = 0;
            for (int i = _flying.Count - 1; i >= 0; i--)
            {
                Bead bead = _flying[i];
                if (bead.Wait > 0f)
                {
                    bead.Wait -= time;
                    if (bead.Wait > 0f)
                    {
                        continue;
                    }

                    bead.Flying = true;
                    bead.Velocity = (bead.Position - eye.position).normalized * 9f + eye.forward * 16f + Vector3.up * Random.Range(1f, 5f);
                    bead.Body.localScale = Vector3.one * (bead.Big ? 1.25f : 0.85f); // De lejos, si no, no se verían.
                    bead.Trail.Clear();
                    bead.Trail.Emitting = true;
                    if (i % 4 == 0)
                    {
                        arsenal.Sounds.KnifeToss();
                    }
                }

                if (!Advance(arsenal, bead, time, ref kills))
                {
                    InkFx.Instance.Splash(bead.Position, Vector3.up, 4, new Vector2(1.5f, 4f), new Vector2(0.03f, 0.07f), InkFx.Ink, 0.8f);
                    bead.Trail.Emitting = false;
                    bead.Body.localScale = Vector3.zero;
                    _flying.RemoveAt(i);
                    Retire(bead);
                }
            }
        }

        private bool Advance(Arsenal arsenal, Bead bead, float time, ref int kills)
        {
            bead.Flight += time;
            if (bead.Flight > MaxFlight)
            {
                return false;
            }

            Vector3 goal = bead.Position + bead.Velocity;
            if (CrowdCommands.TryGetLivingAgentPosition(bead.Target, out float3 feet))
            {
                goal = (Vector3)feet + Vector3.up * 1.25f;
            }
            else if (!Aim(bead, out goal))
            {
                if (_near.Count == 0)
                {
                    return false;
                }

                goal = bead.Position + bead.Velocity;
            }

            // Cuanto más rato lleva, más cerrado gira: si no, daría vueltas a uno sin tocarlo.
            float steer = (Steer + 14f * bead.Flight) * time;
            bead.Velocity = Vector3.Lerp(bead.Velocity, (goal - bead.Position).normalized * Speed, Mathf.Clamp01(steer));
            Vector3 step = bead.Velocity * time;
            Vector3 before = bead.Position;
            bead.Position += step;
            bead.Body.SetPositionAndRotation(bead.Position, Quaternion.LookRotation(bead.Velocity) * Quaternion.Euler(0f, 0f, bead.Flight * 1400f));
            float share = Mathf.Clamp01(Vector3.Dot(goal - before, step) / Mathf.Max(1e-5f, step.sqrMagnitude));
            if (bead.Target == Entity.Null || kills >= KillsPerFrame || Vector3.Distance(before + step * share, goal) > Touch)
            {
                return true;
            }

            kills++;
            Vector3 push = bead.Velocity.normalized;
            if (CrowdCommands.KillWithImpact(bead.Target, goal, push * 8f + Vector3.up * 2f, massive: true))
            {
                _best = Mathf.Max(_best, ++_kills);
                BloodStains.Instance?.Spray(goal, push, 1f);
                InkFx.Instance.Splash(goal, push, 3, new Vector2(2f, 6f), new Vector2(0.03f, 0.08f), InkFx.Ink, 0.7f);
                arsenal.Sounds.BodyImpact(Vector3.Distance(arsenal.View.Eye.position, goal));
                if (arsenal.CursedLevel > 0 && Time.time >= _nextBlast)
                {
                    _nextBlast = Time.time + BlastEvery;
                    arsenal.Blast(goal, Arsenal.CursedRadiusAt(arsenal.CursedLevel), 6f, shot: true, loudness: 0.5f);
                }
            }

            _taken.Remove(bead.Target);
            bead.Target = Entity.Null;
            return --bead.Left > 0;
        }

        /// <summary>El que menos le hace girar de los que no van a por él otras.</summary>
        private bool Aim(Bead bead, out Vector3 goal)
        {
            goal = default;
            bead.Target = Entity.Null;
            Vector3 heading = bead.Velocity.normalized;
            for (int tries = 0; tries < 4; tries++)
            {
                int best = -1;
                float least = float.MaxValue;
                for (int i = 0; i < _near.Count; i++)
                {
                    Vector3 to = (Vector3)_near[i].Position + Vector3.up * 1.25f - bead.Position;
                    float far = to.magnitude;
                    float cost = far * (1.6f - Vector3.Dot(to, heading) / Mathf.Max(0.1f, far));
                    if (far > 1f && cost < least && !_taken.Contains(_near[i].Agent))
                    {
                        (best, least) = (i, cost);
                    }
                }

                if (best < 0)
                {
                    return false;
                }

                Entity agent = _near[best].Agent;
                _near.RemoveAt(best);
                if (CrowdCommands.TryGetLivingAgentPosition(agent, out float3 feet))
                {
                    _taken.Add(agent);
                    bead.Target = agent;
                    goal = (Vector3)feet + Vector3.up * 1.25f;
                    return true;
                }
            }

            return false;
        }

        private void Retire(Bead bead) => _spare.Push(bead); // El hilo de humo se deshace solo, sin moverla.

        private static void Discard(Bead bead)
        {
            if (bead.Body != null)
            {
                Object.Destroy(bead.Body.gameObject);
            }
        }

        private static Material Brass
        {
            get
            {
                if (_brass == null)
                {
                    _brass = new Material(PrestigeFx.Bone) { name = "Cuenta de latón" };
                    _brass.SetColor("_BaseColor", InkFx.Gold);
                    _brass.SetFloat("_Smoothness", 0.6f);
                    _brass.EnableKeyword("_EMISSION");
                    _brass.SetColor("_EmissionColor", InkFx.Gold * 0.25f);
                }

                return _brass;
            }
        }

        private static Bead Build()
        {
            var body = new GameObject("Cuenta");
            body.AddComponent<MeshFilter>().sharedMesh = PrestigeFx.Bullet;
            var renderer = body.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return new Bead { Body = body.transform, Trail = PrestigeFx.AddTrail(body.transform, 0.15f, 0.28f, 0.9f) };
        }
    }
}
