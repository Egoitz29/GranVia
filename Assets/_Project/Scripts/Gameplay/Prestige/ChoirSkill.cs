using System.Collections.Generic;
using GranVia.Crowd;
using GranVia.Gameplay.Lab;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// El coro (<see cref="PrestigeSkill.Choir"/>): matando con la metralleta van apareciendo otras que flotan arriba, a los lados, y
    /// disparan cuando disparas tú, cada una a su propia víctima. Si pasa un rato sin muertos, se apaga una.
    /// </summary>
    internal sealed class ChoirSkill
    {
        private const float SeekEvery = 0.2f;
        private const float SeekAhead = 14f;
        private const float SeekRadius = 22f;
        private const float Range = 60f;
        private const float Impact = 5f;
        private const float Follow = 12f;

        /// <summary>Dónde flota cada una, vista desde los ojos: arriba y a los lados, para no tapar la mira.</summary>
        private static readonly Vector3[] Places =
        {
            new Vector3(0.95f, 0.42f, 1.6f), new Vector3(-0.95f, 0.42f, 1.6f),
            new Vector3(1.45f, 0.16f, 1.9f), new Vector3(-1.45f, 0.16f, 1.9f),
            new Vector3(0.5f, 0.68f, 1.7f), new Vector3(-0.5f, 0.68f, 1.7f),
        };

        private sealed class Voice
        {
            public Transform Body;
            public Transform Muzzle;
            public Vector3 Offset;
            public Vector3 Look;
            public float NextShot;
            public float Kick;
            public float Born;
        }

        private readonly List<Voice> _voices = new List<Voice>();
        private readonly List<CrowdCommands.NearAgent> _near = new List<CrowdCommands.NearAgent>();
        private int _toNext;
        private float _lastKill;
        private float _nextSeek;

        public string Status => $"Voces: {_voices.Count} de {Prestige.Values.ChoirMax:0}"
                                + (_voices.Count < Mathf.RoundToInt(Prestige.Values.ChoirMax) ? $" · faltan {Mathf.Max(0f, Prestige.Values.ChoirEvery - _toNext):0}" : string.Empty);

        public void Drop()
        {
            while (_voices.Count > 0)
            {
                RemoveLast();
            }

            _toNext = 0;
        }

        public void Killed(int kills)
        {
            if (Prestige.Has(PrestigeSkill.Choir) && Arsenal.Instance != null && Arsenal.Instance.Current == WeaponId.Smg)
            {
                _toNext += kills;
                _lastKill = Time.time;
            }
        }

        public void Tick(Arsenal arsenal)
        {
            if (!Prestige.Has(PrestigeSkill.Choir))
            {
                return;
            }

            Transform eye = arsenal.View.Eye;
            int most = Mathf.Min(Mathf.RoundToInt(Prestige.Values.ChoirMax), Places.Length);
            if (_voices.Count >= most)
            {
                _toNext = 0;
            }
            else if (_toNext >= Prestige.Values.ChoirEvery)
            {
                _toNext -= Mathf.RoundToInt(Prestige.Values.ChoirEvery);
                Add(arsenal, eye);
            }

            if (_voices.Count > 0 && Time.time - _lastKill > Prestige.Values.ChoirPatience)
            {
                _lastKill = Time.time;
                RemoveLast();
            }

            bool held = arsenal.Current == WeaponId.Smg;
            bool singing = held && Time.time - arsenal.LastGunShot < 0.2f;
            if (singing && _voices.Count > 0 && Time.time >= _nextSeek)
            {
                _nextSeek = Time.time + SeekEvery;
                Vector3 feet = arsenal.Player.transform.position;
                CrowdCommands.CollectNearestAgents(feet + Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized * SeekAhead, SeekRadius, _near);
            }

            bool sounded = false;
            for (int i = 0; i < _voices.Count; i++)
            {
                Voice voice = _voices[i];
                voice.Body.gameObject.SetActive(held);
                if (singing && Time.time >= voice.NextShot && TryFindVictim(eye, voice, out Vector3 chest))
                {
                    voice.NextShot = Time.time + Random.Range(0.8f, 1.2f) / Mathf.Max(0.2f, Prestige.Values.ChoirRate);
                    voice.Look = chest - voice.Body.position;
                    voice.Kick = 1f;
                    Vector3 from = voice.Muzzle.position;
                    Vector3 end = arsenal.ShootBullet(new Ray(from, (chest - from).normalized), Range, Impact);
                    arsenal.Effects.Tracer(from, end);
                    arsenal.Effects.Muzzle(from, (chest - from).normalized, 0.22f, eye);
                    if (!sounded)
                    {
                        sounded = true;
                        arsenal.Sounds.Shoot(true);
                    }
                }

                Place(voice, eye, singing);
            }
        }

        /// <summary>Uno al azar de los que hay delante, sin una pared en medio.</summary>
        private bool TryFindVictim(Transform eye, Voice voice, out Vector3 chest)
        {
            for (int tries = 0; tries < 6 && _near.Count > 0; tries++)
            {
                int pick = Random.Range(0, _near.Count);
                CrowdCommands.NearAgent near = _near[pick];
                if (CrowdCommands.TryGetLivingAgentPosition(near.Agent, out Unity.Mathematics.float3 feet))
                {
                    chest = (Vector3)feet + Vector3.up * 1.25f;
                    if (Vector3.Angle(eye.forward, chest - eye.position) < 48f && PlagueChain.Clear(voice.Muzzle.position, chest))
                    {
                        _near.RemoveAt(pick);
                        return true;
                    }

                    continue;
                }

                _near.RemoveAt(pick);
            }

            chest = default;
            return false;
        }

        private static void Place(Voice voice, Transform eye, bool singing)
        {
            float blend = 1f - Mathf.Exp(-Follow * Time.deltaTime);
            float bob = Mathf.Sin(Time.time * 2.2f + voice.Born * 5f) * 0.035f;
            voice.Kick = Mathf.MoveTowards(voice.Kick, 0f, Time.deltaTime * 9f);
            if (!singing)
            {
                voice.Look = Vector3.Slerp(voice.Look, eye.forward, blend);
            }

            Quaternion aim = Quaternion.LookRotation(voice.Look.sqrMagnitude > 1e-4f ? voice.Look : eye.forward, eye.up);
            voice.Body.rotation = Quaternion.Slerp(voice.Body.rotation, aim, blend * 1.6f);
            voice.Body.position = eye.TransformPoint(voice.Offset + Vector3.up * bob) - voice.Body.forward * (0.07f * voice.Kick);
            float grown = Mathf.SmoothStep(0f, 1f, (Time.time - voice.Born) / 0.35f);
            voice.Body.localScale = Vector3.one * Mathf.Max(0.01f, grown);
        }

        private void Add(Arsenal arsenal, Transform eye)
        {
            GameObject body = arsenal.View.CloneSmg(out Transform muzzle);
            var voice = new Voice
            {
                Body = body.transform, Muzzle = muzzle, Offset = Places[_voices.Count], Look = eye.forward, Born = Time.time, NextShot = Time.time + 0.35f,
            };
            voice.Body.rotation = eye.rotation;
            _voices.Add(voice);
            Place(voice, eye, false);
            LabBolt.Hit(eye.TransformPoint(voice.Offset), 0.5f);
            arsenal.Sounds.BoltHome();
        }

        private void RemoveLast()
        {
            Voice voice = _voices[_voices.Count - 1];
            _voices.RemoveAt(_voices.Count - 1);
            if (voice.Body != null)
            {
                Object.Destroy(voice.Body.gameObject);
            }
        }
    }
}
