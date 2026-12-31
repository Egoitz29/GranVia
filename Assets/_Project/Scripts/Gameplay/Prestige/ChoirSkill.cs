using System.Collections.Generic;
using GranVia.Crowd;
using GranVia.Gameplay.Lab;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// El coro (<see cref="PrestigeSkill.Choir"/>): matando con la metralleta van apareciendo otras que flotan arriba, a los lados, y
    /// disparan cuando disparas tú, por turnos, cada una a su propia víctima. Si pasa un rato sin muertos, se apaga una. Con el coro
    /// completo, seguir matando desata el Aleluya: giran alrededor del jugador disparando hacia fuera.
    /// </summary>
    internal sealed class ChoirSkill
    {
        private const float SeekEvery = 0.2f;
        private const float SeekAhead = 14f;
        private const float SeekRadius = 22f;
        private const float Range = 60f;
        private const float Impact = 5f;
        private const float Follow = 12f;
        private const float RingRadius = 1.75f;
        private const float RingHeight = 0.5f;
        private const float RingTurn = 260f; // Grados por segundo.
        private const float GloryRate = 2.6f; // Cuánto más deprisa disparan en el Aleluya.
        private const float BlastEvery = 0.14f; // Con plomo maldito no estallan todas: serían sesenta explosiones por segundo.
        private const float GloryBlend = 0.35f;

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
            public float NextWisp;
            public SmokeTrail Trail;
        }

        private readonly List<Voice> _voices = new List<Voice>();
        private readonly List<CrowdCommands.NearAgent> _near = new List<CrowdCommands.NearAgent>();
        private int _toNext;
        private float _lastKill;
        private float _nextSeek;
        private float _nextBlast;
        private int _toGlory;
        private float _gloryFrom;
        private float _gloryUntil;
        private float _ring; // 0, cada una en su sitio; 1, en el corro.
        private float _angle;

        private bool Glory => Time.time < _gloryUntil;

        public string Status => Glory
            ? "¡Aleluya!"
            : $"Voces: {_voices.Count} de {Prestige.Values.ChoirMax:0}"
              + (_voices.Count < Mathf.RoundToInt(Prestige.Values.ChoirMax)
                  ? $" · faltan {Mathf.Max(0f, Prestige.Values.ChoirEvery - _toNext):0}"
                  : $" · Aleluya en {Mathf.Max(0f, Prestige.Values.ChoirGlory - _toGlory):0}");

        public void Drop()
        {
            while (_voices.Count > 0)
            {
                RemoveLast(false);
            }

            _toNext = 0;
            _toGlory = 0;
            _gloryUntil = 0f;
            _ring = 0f;
        }

        public void Killed(int kills)
        {
            if (Prestige.Has(PrestigeSkill.Choir) && Arsenal.Instance != null && Arsenal.Instance.Current == WeaponId.Smg)
            {
                _toNext += kills;
                _toGlory = !Glory && _voices.Count > 0 && _voices.Count >= Mathf.RoundToInt(Prestige.Values.ChoirMax) ? _toGlory + kills : 0;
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
                RemoveLast(true);
            }

            bool held = arsenal.Current == WeaponId.Smg;
            if (held && !Glory && _toGlory >= Prestige.Values.ChoirGlory)
            {
                BeginGlory(arsenal);
            }

            bool glory = held && Glory;
            if (!glory && _voices.Count > 0 && _voices[0].Trail != null)
            {
                EndGlory();
            }

            _ring = Mathf.MoveTowards(_ring, glory ? 1f : 0f, Time.deltaTime / GloryBlend);
            _angle += RingTurn * Time.deltaTime;
            bool singing = glory || (held && Time.time - arsenal.LastGunShot < 0.2f);
            if (singing && _voices.Count > 0 && Time.time >= _nextSeek)
            {
                _nextSeek = Time.time + SeekEvery;
                Vector3 feet = arsenal.Player.transform.position;
                CrowdCommands.CollectNearestAgents(glory ? feet : feet + Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized * SeekAhead, SeekRadius, _near);
            }

            bool sounded = false;
            for (int i = 0; i < _voices.Count; i++)
            {
                Voice voice = _voices[i];
                voice.Body.gameObject.SetActive(held);
                Vector3 outward = Outward(i);
                float beat = 1f / (Mathf.Max(0.2f, Prestige.Values.ChoirRate) * (glory ? GloryRate : 1f));
                if (singing && Time.time >= voice.NextShot && TryFindVictim(eye.position, glory ? outward : eye.forward, voice, out Vector3 chest))
                {
                    // En canon: cada una entra en su parte del compás, y juntas suenan seguidas.
                    float turn = beat * i / _voices.Count;
                    voice.NextShot = (Mathf.Floor((Time.time - turn) / beat + 0.35f) + 1f) * beat + turn;
                    voice.Look = chest - voice.Body.position;
                    voice.Kick = 1f;
                    Vector3 from = voice.Muzzle.position;
                    bool blast = Time.time >= _nextBlast;
                    if (blast)
                    {
                        _nextBlast = Time.time + BlastEvery;
                    }

                    Vector3 end = arsenal.ShootBullet(new Ray(from, (chest - from).normalized), Range, Impact, glory ? -arsenal.Pierce : 0, blast);
                    arsenal.Effects.Tracer(from, end);
                    arsenal.Effects.Muzzle(from, (chest - from).normalized, 0.22f, eye);
                    PrestigeFx.Wisps(from, 1, 0.05f, (chest - from).normalized * 2.5f, 0.16f, 0.4f, 0.4f);
                    if (!sounded)
                    {
                        sounded = true;
                        arsenal.Sounds.Shoot(true);
                    }
                }

                Place(voice, eye, singing, outward, _ring);
            }
        }

        /// <summary>Uno al azar de los que hay delante, sin una pared en medio.</summary>
        private bool TryFindVictim(Vector3 eye, Vector3 facing, Voice voice, out Vector3 chest)
        {
            for (int tries = 0; tries < 6 && _near.Count > 0; tries++)
            {
                int pick = Random.Range(0, _near.Count);
                CrowdCommands.NearAgent near = _near[pick];
                if (CrowdCommands.TryGetLivingAgentPosition(near.Agent, out Unity.Mathematics.float3 feet))
                {
                    chest = (Vector3)feet + Vector3.up * 1.25f;
                    if (Vector3.Angle(facing, chest - eye) < 48f && PlagueChain.Clear(voice.Muzzle.position, chest))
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

        private Vector3 Outward(int i) => Quaternion.Euler(0f, _angle + 360f * i / Mathf.Max(1, _voices.Count), 0f) * Vector3.forward;

        private void BeginGlory(Arsenal arsenal)
        {
            _toGlory = 0;
            _gloryFrom = Time.time;
            _gloryUntil = _gloryFrom + Prestige.Values.ChoirGloryTime;
            _nextSeek = 0f;
            _angle = arsenal.View.Eye.eulerAngles.y;
            foreach (Voice voice in _voices)
            {
                voice.Trail = PrestigeFx.AddTrail(voice.Body, 0.16f, 0.42f, 0.8f);
            }

            Vector3 feet = arsenal.Player.transform.position;
            InkFx.Instance.Enso(feet, 0.6f, 3.4f, 0.32f, InkFx.ShadowViolet, 0.25f, Mathf.Max(0.1f, Prestige.Values.ChoirGloryTime - 0.5f), 0.5f);
            InkFx.Instance.Splash(feet + Vector3.up * 0.2f, Vector3.up, 20, new Vector2(3f, 7f), new Vector2(0.04f, 0.1f), InkFx.Ink, 1f);
            arsenal.Sounds.ScytheThrow();
            arsenal.Player.AddShake(0.2f, 0.4f);
            Rumble.Pulse(0.5f, 0.5f, 0.3f);
        }

        private void EndGlory()
        {
            _gloryUntil = 0f;
            foreach (Voice voice in _voices)
            {
                ReleaseTrail(voice);
            }
        }

        private static void ReleaseTrail(Voice voice)
        {
            if (voice.Trail != null)
            {
                voice.Trail.Emitting = false;
                voice.Trail.Release();
                voice.Trail = null;
            }
        }

        private static void Place(Voice voice, Transform eye, bool singing, Vector3 outward, float ring)
        {
            float blend = 1f - Mathf.Exp(-Follow * Time.deltaTime);
            float bob = Mathf.Sin(Time.time * 2.2f + voice.Born * 5f) * 0.035f;
            voice.Kick = Mathf.MoveTowards(voice.Kick, 0f, Time.deltaTime * 9f);
            if (!singing)
            {
                voice.Look = Vector3.Slerp(voice.Look, eye.forward, blend);
            }

            Quaternion aim = ring > 0.5f
                ? Quaternion.LookRotation(outward)
                : Quaternion.LookRotation(voice.Look.sqrMagnitude > 1e-4f ? voice.Look : eye.forward, eye.up);
            voice.Body.rotation = Quaternion.Slerp(voice.Body.rotation, aim, ring > 0.5f ? 1f : blend * 1.6f);
            Vector3 place = eye.TransformPoint(voice.Offset + Vector3.up * bob);
            Vector3 corro = eye.position + outward * RingRadius + Vector3.up * (RingHeight + bob);
            voice.Body.position = Vector3.Lerp(place, corro, Mathf.SmoothStep(0f, 1f, ring)) - voice.Body.forward * (0.07f * voice.Kick);
            if (ring <= 0f && Time.time >= voice.NextWisp)
            {
                // Se sostienen en el aire por un hilo de humo.
                voice.NextWisp = Time.time + Random.Range(0.1f, 0.18f);
                PrestigeFx.Wisps(voice.Body.position - voice.Body.up * 0.1f, 1, 0.05f, Vector3.down * 0.45f, 0.13f, 0.55f, 0.4f);
            }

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
            Place(voice, eye, false, eye.forward, 0f);
            Puff(voice.Body.position);
            arsenal.Sounds.BoltHome();
        }

        /// <summary>Sale de la tinta, o vuelve a ella.</summary>
        private static void Puff(Vector3 at)
        {
            InkFx.Instance.Smoke(at, 3, 0.12f, new Vector2(0.22f, 0.42f), new Vector2(0.3f, 0.5f), Vector3.up * 0.5f, InkFx.Hex(0x6A54B0));
            InkFx.Instance.Splash(at, Vector3.up, 8, new Vector2(1f, 3f), new Vector2(0.02f, 0.05f), InkFx.Ink, 1f);
            PrestigeFx.Wisps(at, 6, 0.2f, Vector3.up * 0.6f, 0.22f, 0.6f, 0.5f);
        }

        private void RemoveLast(bool shown)
        {
            Voice voice = _voices[_voices.Count - 1];
            _voices.RemoveAt(_voices.Count - 1);
            if (voice.Body != null)
            {
                if (shown)
                {
                    Puff(voice.Body.position);
                }

                ReleaseTrail(voice);
                Object.Destroy(voice.Body.gameObject);
            }
        }
    }
}
