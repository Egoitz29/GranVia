using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// El coro (<see cref="PrestigeSkill.Choir"/>): matando con la metralleta van apareciendo otras a los lados, sin nadie que las
    /// empuñe: armas de sombra, medio transparentes y envueltas en humo de tinta. Disparan cuando disparas tú y hacia donde miras, sin buscar
    /// a nadie y con más dispersión que la tuya. Si pasa un rato sin muertos, se apaga una.
    /// </summary>
    internal sealed class ChoirSkill
    {
        private const float Range = 60f;
        private const float Impact = 5f;
        private const float Follow = 12f;
        private const float AimAt = 20f; // Metros: a esa distancia cruzan los cañones lo que se está mirando.
        private const float PuffsPerSecond = 15f;

        /// <summary>Dónde flota cada una, vista desde los ojos: cerca, arriba y a los lados, para no tapar la mira.</summary>
        private static readonly Vector3[] Places =
        {
            new Vector3(0.7f, 0.3f, 1.05f), new Vector3(-0.7f, 0.3f, 1.05f),
            new Vector3(0.98f, 0.08f, 1.2f), new Vector3(-0.98f, 0.08f, 1.2f),
            new Vector3(0.38f, 0.5f, 1.1f), new Vector3(-0.38f, 0.5f, 1.1f),
        };

        private const int GhostQueue = 3010; // Después del humo: si no, las bocanadas taparían el arma.

        private static readonly Dictionary<string, Material> Ghosts = new Dictionary<string, Material>();
        private static Material _ghostDepth;
        private static Material _smokeMaterial;

        private sealed class Voice
        {
            public Transform Body;
            public Transform Muzzle;
            public Vector3 Offset;
            public Vector3 Look; // Desde los ojos: al girar la vista, giran con ella.
            public float Kick;
            public float Born;
            public float Puffs;
        }

        private readonly List<Voice> _voices = new List<Voice>();
        private ParticleSystem _smoke;
        private int _toNext;
        private float _lastKill;
        private int _seenShots;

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
            int shots = held ? arsenal.GunShots - _seenShots : 0; // Las balas que acabas de disparar: el coro dispara las mismas.
            _seenShots = arsenal.GunShots;
            if (shots > 0 && _voices.Count > 0)
            {
                // Un golpe para todas: cada una con su tiro era un amontonamiento de sonidos iguales.
                arsenal.Sounds.ChoirShot(_voices.Count / (float)Places.Length);
            }

            for (int i = 0; i < _voices.Count; i++)
            {
                Voice voice = _voices[i];
                voice.Body.gameObject.SetActive(held);
                for (int shot = 0; shot < shots && Time.time >= voice.Born + 0.35f; shot++)
                {
                    Shoot(arsenal, voice, eye, shot == 0);
                }

                Place(voice, eye, singing);
                if (held)
                {
                    Shroud(voice, eye);
                }
            }
        }

        private void Shoot(Arsenal arsenal, Voice voice, Transform eye, bool withEffects)
        {
            // Como la tuya, la bala sale de los ojos (así no atraviesa una pared pegada) y la trazadora, del cañón.
            Vector2 offset = Random.insideUnitCircle * (arsenal.Spread + Prestige.Values.ChoirSpread);
            Vector3 aim = Quaternion.Euler(offset.y, offset.x, 0f) * Vector3.forward;
            Vector3 end = arsenal.ShootBullet(new Ray(eye.position, eye.rotation * aim), Range, Impact);
            if (!withEffects)
            {
                return;
            }

            voice.Kick = 1f;
            voice.Look = aim * AimAt - voice.Offset;
            Vector3 from = voice.Muzzle.position;
            Vector3 forward = eye.rotation * voice.Look.normalized;
            if (Vector3.Dot(end - from, forward) > 0f) // Con la víctima pegada a la cara, la trazadora iría hacia atrás.
            {
                arsenal.Effects.Tracer(from, end);
            }

            // Sin fogonazo: el arma es medio transparente y se veía atravesado por el modelo.
            Puff(eye, from, 1, 0.04f, forward * 0.5f);
        }

        /// <summary>El humo que la envuelve: sale a lo largo del arma, casi todo por detrás, y se va hacia arriba y hacia fuera.</summary>
        private void Shroud(Voice voice, Transform eye)
        {
            voice.Puffs += PuffsPerSecond * Time.deltaTime;
            int count = Mathf.Min((int)voice.Puffs, 3);
            voice.Puffs -= (int)voice.Puffs;
            for (int i = 0; i < count; i++)
            {
                Vector3 along = Vector3.LerpUnclamped(voice.Body.position, voice.Muzzle.position, Random.Range(-0.45f, 0.8f));
                Vector3 outward = eye.right * (Mathf.Sign(voice.Offset.x) * 0.1f) + eye.up * 0.16f;
                Puff(eye, along + eye.forward * 0.08f, 1, 0.08f, outward);
            }
        }

        /// <summary>Bocanadas de sombra. Van con la cámara: al correr no se quedan atrás ni se cruzan por delante.</summary>
        private void Puff(Transform eye, Vector3 at, int count, float radius, Vector3 drift)
        {
            if (_smoke == null)
            {
                _smoke = InkFx.NewSystem("Sombra del coro", Smoke, 260, 0f);
                InkFx.SetFade(_smoke, 0.35f, 0.15f);
                InkFx.SetSize(_smoke, AnimationCurve.EaseInOut(0f, 0.55f, 1f, 1.25f));
                InkFx.UsePuffSheet(_smoke);
                _smoke.GetComponent<ParticleSystemRenderer>().maxParticleSize = 0.4f;
            }

            ParticleSystem.MainModule main = _smoke.main;
            if (main.customSimulationSpace != eye)
            {
                main.simulationSpace = ParticleSystemSimulationSpace.Custom;
                main.customSimulationSpace = eye;
            }

            var emit = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                emit.position = eye.InverseTransformPoint(at + Random.insideUnitSphere * radius);
                emit.velocity = eye.InverseTransformDirection(drift + Random.insideUnitSphere * 0.06f);
                emit.startSize = Random.Range(0.16f, 0.3f);
                emit.startLifetime = Random.Range(0.55f, 0.95f);
                emit.startColor = InkFx.ShadowViolet;
                emit.rotation = Random.Range(-35f, 35f);
                _smoke.Emit(emit, 1);
            }
        }

        /// <summary>El humo de la Muerte, más oscuro que el de los demás efectos: aquí es sombra.</summary>
        internal static Material Smoke
        {
            get
            {
                if (_smokeMaterial == null)
                {
                    _smokeMaterial = InkFx.PaintedSmoke("Sombra del coro", InkFx.Hex(0x5A4C78), 1f, InkFx.Ink);
                    _smokeMaterial.SetFloat("_Lit", 0.5f);
                    _smokeMaterial.SetFloat("_EdgeFromVertex", 1f);
                    _smokeMaterial.SetColor("_BodyColor", InkFx.Hex(0x1A1426));
                    _smokeMaterial.SetFloat("_EdgeWidth", 0.035f);
                    _smokeMaterial.SetFloat("_Opacity", 0.88f);
                    _smokeMaterial.SetFloat("_Soft", 0.15f);
                }

                return _smokeMaterial;
            }
        }

        /// <summary>El material de sombra de una pieza: más claro cuanto más claro es el suyo, para que se siga leyendo el arma.</summary>
        internal static Material Ghost(Material original)
        {
            string key = original != null ? original.name : string.Empty;
            if (!Ghosts.TryGetValue(key, out Material ghost) || ghost == null)
            {
                float tone = original != null && original.HasProperty("_BaseColor") ? Mathf.Clamp01(original.GetColor("_BaseColor").grayscale * 1.3f) : 0.4f;
                ghost = NewGhost("Sombra de " + key, GhostQueue + 1);
                ghost.SetColor("_BaseColor", Color.Lerp(InkFx.Hex(0x4A3D68), InkFx.Hex(0x9C88C8), tone));
                ghost.SetColor("_DarkColor", Color.Lerp(InkFx.Hex(0x1A1426), InkFx.Hex(0x3A2F54), tone));
                ghost.SetColor("_GlowColor", InkFx.ShadowViolet);
                Ghosts[key] = ghost;
            }

            return ghost;
        }

        /// <summary>Solo el fondo de toda el arma, antes que el color (ver WeaponGhost.shader).</summary>
        internal static Material GhostDepth
        {
            get
            {
                if (_ghostDepth == null)
                {
                    _ghostDepth = NewGhost("Fondo de la sombra", GhostQueue);
                    _ghostDepth.SetFloat("_Mask", 0f);
                    _ghostDepth.SetFloat("_Write", 1f);
                }

                return _ghostDepth;
            }
        }

        private static Material NewGhost(string name, int queue) =>
            new Material(Resources.Load<Shader>("Arsenal/Shaders/WeaponGhost")) { name = name, renderQueue = queue };

        private static void Place(Voice voice, Transform eye, bool singing)
        {
            float blend = 1f - Mathf.Exp(-Follow * Time.deltaTime);
            float bob = Mathf.Sin(Time.time * 2.2f + voice.Born * 5f) * 0.035f;
            voice.Kick = Mathf.MoveTowards(voice.Kick, 0f, Time.deltaTime * 9f);
            if (!singing)
            {
                voice.Look = Vector3.Slerp(voice.Look.normalized, Vector3.forward, blend);
            }

            Quaternion aim = eye.rotation * Quaternion.LookRotation(voice.Look);
            voice.Body.rotation = Quaternion.Slerp(voice.Body.rotation, aim, blend * 1.6f);
            voice.Body.position = eye.TransformPoint(voice.Offset + Vector3.up * bob) - voice.Body.forward * (0.07f * voice.Kick);
            float grown = Mathf.SmoothStep(0f, 1f, (Time.time - voice.Born) / 0.35f);
            voice.Body.localScale = Vector3.one * Mathf.Max(0.01f, grown);
        }

        private void Add(Arsenal arsenal, Transform eye)
        {
            GameObject body = arsenal.View.CloneSmg(Ghost, GhostDepth, out Transform muzzle);
            var voice = new Voice
            {
                Body = body.transform, Muzzle = muzzle, Offset = Places[_voices.Count], Look = Vector3.forward, Born = Time.time,
            };
            voice.Body.rotation = eye.rotation;
            _voices.Add(voice);
            Place(voice, eye, false);
            Puff(eye, eye.TransformPoint(voice.Offset), 12, 0.2f, Vector3.zero); // Sale de una nube de sombra.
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
