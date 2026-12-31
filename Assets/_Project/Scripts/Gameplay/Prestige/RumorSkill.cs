using System.Collections.Generic;
using GranVia.Crowd;
using GranVia.Gameplay.Lab;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using Random = UnityEngine.Random;

namespace GranVia.Gameplay
{
    /// <summary>
    /// De boca en boca (<see cref="PrestigeSkill.Rumor"/>): la bala de la metralleta que mata a uno salta al de al lado, y de él a otro.
    /// Cuanto más dura la ráfaga, más saltos da cada bala; al soltar o recargar se empieza de cero.
    /// </summary>
    internal sealed class RumorSkill
    {
        private const float HopTime = 0.07f;
        private const float Impact = 5f;
        private const float Head = 1.45f;
        private const float RememberFor = 0.6f; // Las muertes se aplican después: que otra bala no elija al mismo.
        private const int MostAlive = 40;

        private sealed class Whisper
        {
            public Vector3 At;
            public Vector3 Heading;
            public int Hop;
            public int Left;
            public Vector3 From; // El salto que está dando: de aquí a At.
            public float T = 1f; // 0..1 del salto.
            public Entity Target;
            public Thread Thread;
        }

        /// <summary>El hilo que deja la bala por encima de las cabezas. Se reutilizan.</summary>
        private sealed class Thread
        {
            public Transform Body;
            public SmokeTrail Trail;
            public float FreeAt;
        }

        private const float ThreadTime = 0.5f;

        private readonly Queue<Thread> _resting = new Queue<Thread>();

        private readonly List<Whisper> _whispers = new List<Whisper>();
        private readonly List<CrowdCommands.NearAgent> _near = new List<CrowdCommands.NearAgent>();
        private readonly Dictionary<Entity, float> _told = new Dictionary<Entity, float>();
        private readonly List<Entity> _old = new List<Entity>();
        private float _burstFrom = -1f;
        private float _nextClean;
        private int _soundFrame;

        public string Status => $"Saltos por bala: {Hops} de {Prestige.Values.RumorMax:0}";

        private int Hops => _burstFrom < 0f
            ? 1
            : Mathf.Clamp(1 + Mathf.FloorToInt((Time.time - _burstFrom) / Mathf.Max(0.05f, Prestige.Values.RumorGrow)), 1, Mathf.Max(1, Mathf.RoundToInt(Prestige.Values.RumorMax)));

        public void Drop()
        {
            _whispers.ForEach(whisper => Rest(whisper.Thread));
            _whispers.Clear();
            _told.Clear();
            _burstFrom = -1f;
        }

        /// <summary>Una bala acaba de dar a este.</summary>
        public void Begin(Arsenal arsenal, Entity victim, Vector3 at, Vector3 direction)
        {
            if (_burstFrom < 0f)
            {
                _burstFrom = Time.time;
            }

            _told[victim] = Time.time;
            if (_whispers.Count < MostAlive)
            {
                _whispers.Add(new Whisper { At = at, From = at, Heading = direction, Left = Hops + arsenal.Pierce, Thread = Take(at) });
            }
        }

        public void Tick(Arsenal arsenal)
        {
            if (!Prestige.Has(PrestigeSkill.Rumor))
            {
                return;
            }

            if (_burstFrom >= 0f && (arsenal.Current != WeaponId.Smg || Time.time - arsenal.LastGunShot > 0.3f))
            {
                _burstFrom = -1f;
            }

            if (Time.time >= _nextClean)
            {
                _nextClean = Time.time + 0.5f;
                _old.Clear();
                foreach (KeyValuePair<Entity, float> told in _told)
                {
                    if (Time.time - told.Value > RememberFor)
                    {
                        _old.Add(told.Key);
                    }
                }

                _old.ForEach(agent => _told.Remove(agent));
            }

            bool blasted = false;
            for (int i = _whispers.Count - 1; i >= 0; i--)
            {
                Whisper whisper = _whispers[i];
                if (Advance(arsenal, whisper))
                {
                    continue;
                }

                if (!Hop(arsenal, whisper))
                {
                    // Con plomo maldito, la última palabra estalla; una por fotograma como mucho.
                    if (!blasted && whisper.Hop > 0 && arsenal.CursedLevel > 0)
                    {
                        blasted = true;
                        arsenal.Blast(whisper.At, Arsenal.CursedRadiusAt(arsenal.CursedLevel), 6f, false, shot: true);
                    }

                    Rest(whisper.Thread);
                    _whispers.RemoveAt(i);
                }
            }
        }

        /// <summary>Sigue el salto que lleva, en arco; al llegar, mata. Dice si aún va por el aire.</summary>
        private bool Advance(Arsenal arsenal, Whisper whisper)
        {
            if (whisper.T >= 1f)
            {
                return false;
            }

            float before = whisper.T;
            whisper.T = Mathf.Min(1f, whisper.T + Time.deltaTime / HopTime);
            Vector3 span = whisper.At - whisper.From;
            float arch = 0.45f + 0.13f * span.magnitude;
            for (int k = 1; k <= 4; k++)
            {
                float t = Mathf.Lerp(before, whisper.T, k / 4f);
                Vector3 at = whisper.From + span * t + Vector3.up * (arch * Mathf.Sin(t * Mathf.PI));
                if (k < 4)
                {
                    whisper.Thread.Trail.Through(at);
                }
                else
                {
                    whisper.Thread.Body.position = at;
                }
            }

            if (whisper.T < 1f)
            {
                return true;
            }

            Kill(arsenal, whisper);
            return false;
        }

        private void Kill(Arsenal arsenal, Whisper whisper)
        {
            Vector3 head = whisper.At;
            if (CrowdCommands.KillWithImpact(whisper.Target, head, (whisper.Heading + Vector3.up * 0.15f) * Impact, massive: true))
            {
                BloodStains.Instance?.Spray(head, whisper.Heading, 0.7f);
                InkFx.Instance.Splash(head, whisper.Heading + Vector3.up * 0.5f, 2, new Vector2(1.5f, 4f), new Vector2(0.03f, 0.06f), InkFx.Ink, 0.6f);
                PrestigeFx.Wisps(head + Vector3.up * 0.35f, 2, 0.12f, Vector3.up * 0.9f, 0.24f, 0.6f, 0.5f);
            }

            if (_soundFrame != Time.frameCount)
            {
                _soundFrame = Time.frameCount;
                arsenal.Sounds.PlagueHop(whisper.Hop, Vector3.Distance(arsenal.View.Eye.position, head));
            }
        }

        private Thread Take(Vector3 at)
        {
            Thread thread = _resting.Count > 0 && Time.time >= _resting.Peek().FreeAt ? _resting.Dequeue() : null;
            if (thread == null || thread.Body == null)
            {
                thread = new Thread { Body = new GameObject("De boca en boca").transform };
                thread.Body.position = at;
                thread.Trail = PrestigeFx.AddTrail(thread.Body, 0.2f, ThreadTime, 1.3f);
            }

            thread.Body.position = at;
            thread.Trail.Clear();
            thread.Trail.Emitting = true;
            return thread;
        }

        private void Rest(Thread thread)
        {
            thread.Trail.Emitting = false;
            thread.FreeAt = Time.time + ThreadTime;
            _resting.Enqueue(thread);
        }

        /// <summary>Al más cercano de los que quedan hacia donde iba. Dice si sigue.</summary>
        private bool Hop(Arsenal arsenal, Whisper whisper)
        {
            if (whisper.Left <= 0)
            {
                return false;
            }

            CrowdCommands.CollectNearestAgents(whisper.At + Vector3.down * Head, Prestige.Values.RumorReach, _near);
            float best = float.MaxValue;
            Entity chosen = Entity.Null;
            Vector3 head = default;
            Vector3 heading = Vector3.ProjectOnPlane(whisper.Heading, Vector3.up).normalized;
            foreach (CrowdCommands.NearAgent near in _near)
            {
                if (_told.ContainsKey(near.Agent))
                {
                    continue;
                }

                Vector3 to = Vector3.ProjectOnPlane((Vector3)near.Position - whisper.At, Vector3.up);
                float score = to.magnitude * (1.5f - 0.5f * Vector3.Dot(to.normalized, heading)); // De frente mejor que de vuelta.
                if (score < best && PlagueChain.Clear(whisper.At, (Vector3)near.Position + Vector3.up * Head))
                {
                    best = score;
                    chosen = near.Agent;
                    head = (Vector3)near.Position + Vector3.up * Head;
                }
            }

            if (chosen == Entity.Null)
            {
                return false;
            }

            _told[chosen] = Time.time;
            Vector3 direction = (head - whisper.At).normalized;
            whisper.Hop++;
            whisper.Left--;
            whisper.Target = chosen;
            whisper.From = whisper.At;
            whisper.T = 0f;
            whisper.At = head;
            whisper.Heading = direction;
            return true;
        }
    }
}
