using System;
using UnityEngine;
using Random = System.Random;

namespace GranVia.Gameplay
{
    /// <summary>
    /// El motor de la motosierra, hecho por código: dos bucles (las explosiones del motor y el silbido de la cadena)
    /// que suben de tono al acelerar, y los tirones de la cuerda.
    /// </summary>
    internal sealed class ChainsawSound
    {
        private const int Rate = WeaponSounds.Rate;

        private static readonly float[] StallBeats = { 0f, 0.06f, 0.14f, 0.25f, 0.41f, 0.64f };

        private readonly AudioSource _engine;
        private readonly AudioSource _chain;
        private readonly AudioSource _shots;
        private readonly AudioClip _pull;
        private readonly AudioClip _stall;
        private float _volume;

        public ChainsawSound(GameObject host)
        {
            _engine = Source(host, EngineClip());
            _chain = Source(host, ChainClip());
            _shots = Source(host, null);
            _pull = PullClip();
            _stall = StallClip();
        }

        public void Pull(bool catches)
        {
            _shots.pitch = catches ? 1.1f : 0.95f;
            _shots.PlayOneShot(_pull, 0.45f);
        }

        public void Stall()
        {
            _shots.pitch = 1f;
            _shots.PlayOneShot(_stall, 0.5f);
        }

        /// <param name="running">En la mano y en marcha.</param>
        /// <param name="throttle">0 ralentí, 1 a todo gas.</param>
        /// <param name="bite">0..1: mordiendo carne, el motor se ahoga.</param>
        /// <param name="heat">0..1: a punto de calarse empieza a fallar.</param>
        public void Tick(bool running, float throttle, float bite, float heat, float deltaTime)
        {
            _volume = Mathf.MoveTowards(_volume, running ? 1f : 0f, deltaTime * 6f);
            Switch(_engine, _volume > 0f);
            Switch(_chain, _volume > 0f);
            if (_volume <= 0f)
            {
                return;
            }

            float time = Time.unscaledTime;
            float wobble = (Mathf.PerlinNoise(time * 5f, 0.5f) - 0.5f) * Mathf.Lerp(0.22f, 0.07f, throttle);
            float choke = Mathf.InverseLerp(0.75f, 1f, heat) * throttle * (Mathf.PerlinNoise(time * 14f, 3.1f) > 0.55f ? 0.3f : 0f);
            _engine.pitch = Mathf.Lerp(0.8f, 2.9f, throttle) * (1f - 0.22f * bite - choke) + wobble;
            _engine.volume = _volume * Mathf.Lerp(0.16f, 0.34f, throttle);
            _chain.pitch = Mathf.Lerp(0.5f, 1.25f, throttle) * (1f - 0.18f * bite);
            _chain.volume = _volume * throttle * throttle * Mathf.Lerp(0.12f, 0.2f, bite);
        }

        private static void Switch(AudioSource source, bool on)
        {
            if (on && !source.isPlaying)
            {
                source.Play();
            }
            else if (!on && source.isPlaying)
            {
                source.Stop();
            }
        }

        private static AudioSource Source(GameObject host, AudioClip loop)
        {
            var source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.priority = 16;
            source.clip = loop;
            source.loop = loop != null;
            return source;
        }

        /// <summary>Un bucle de un segundo sin costura: lo que sobra al final se funde con el principio.</summary>
        private static AudioClip Loop(string name, Func<float, float> sample)
        {
            const int fade = Rate / 20;
            var raw = new float[Rate + fade];
            for (int i = 0; i < raw.Length; i++)
            {
                raw[i] = sample((float)i / Rate);
            }

            var samples = new float[Rate];
            float peak = 1e-4f;
            for (int i = 0; i < Rate; i++)
            {
                float mix = Mathf.Clamp01((float)i / fade);
                samples[i] = raw[i] * mix + (i < fade ? raw[Rate + i] * (1f - mix) : 0f);
                peak = Mathf.Max(peak, Mathf.Abs(samples[i]));
            }

            for (int i = 0; i < Rate; i++)
            {
                samples[i] *= 0.9f / peak;
            }

            AudioClip clip = AudioClip.Create(name, Rate, 1, Rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        /// <summary>Dos tiempos: 36 explosiones por segundo, cada una algo distinta, con el escape retumbando.</summary>
        private static AudioClip EngineClip()
        {
            const int beats = 36;
            var random = new Random(21);
            var force = new float[beats];
            for (int i = 0; i < beats; i++)
            {
                force[i] = 0.75f + 0.25f * (float)random.NextDouble();
            }

            float a = 0f, b = 0f;
            return Loop("Motosierra: motor", t =>
            {
                float beat = t * beats;
                float p = Mathf.Repeat(beat, 1f) / beats;
                float noise = WeaponSounds.Noise(random);
                float pop = force[(int)beat % beats] * (Mathf.Sin(2f * Mathf.PI * 150f * p) * Mathf.Exp(-p * 95f)
                                                        + 0.55f * Mathf.Sin(2f * Mathf.PI * 410f * p) * Mathf.Exp(-p * 150f));
                float crackle = WeaponSounds.Low(ref a, noise, 2600f) * Mathf.Exp(-p * 130f) * 0.8f;
                float rattle = WeaponSounds.Low(ref b, noise, 700f) * 0.25f;
                return (float)Math.Tanh(1.8f * (pop + crackle + rattle));
            });
        }

        /// <summary>La cadena: un silbido áspero con los dientes marcando.</summary>
        private static AudioClip ChainClip()
        {
            var random = new Random(22);
            float a = 0f, b = 0f;
            return Loop("Motosierra: cadena", t =>
            {
                float band = WeaponSounds.Low(ref a, WeaponSounds.Noise(random), 4200f);
                band -= WeaponSounds.Low(ref b, band, 1300f);
                float teeth = 0.6f + 0.4f * Mathf.Sin(2f * Mathf.PI * 92f * t);
                float whine = 0.16f * Mathf.Sin(2f * Mathf.PI * 1180f * t) + 0.1f * Mathf.Sin(2f * Mathf.PI * 1770f * t);
                return (band * 1.6f + whine) * teeth;
            });
        }

        /// <summary>El trinquete y el motor intentando girar.</summary>
        private static AudioClip PullClip()
        {
            var random = new Random(23);
            float a = 0f;
            return WeaponSounds.Make("Motosierra: cuerda", 0.42f, t =>
            {
                float shape = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.4f));
                float ratchet = Mathf.Exp(-Mathf.Repeat(t * 46f, 1f) * 7f);
                float zip = WeaponSounds.Low(ref a, WeaponSounds.Noise(random), 1200f + 2200f * shape);
                float chug = Mathf.Sin(2f * Mathf.PI * 78f * t) * Mathf.Exp(-Mathf.Repeat(t * 15f, 1f) * 4f);
                return shape * (zip * (0.4f + ratchet) + 0.6f * chug);
            });
        }

        /// <summary>Se cala: unas toses cada vez más separadas.</summary>
        private static AudioClip StallClip()
        {
            var random = new Random(24);
            float a = 0f;
            return WeaponSounds.Make("Motosierra: se cala", 0.9f, t =>
            {
                float sum = WeaponSounds.Low(ref a, WeaponSounds.Noise(random), 900f) * Mathf.Exp(-t * 5f) * 0.5f;
                foreach (float at in StallBeats)
                {
                    float p = t - at;
                    if (p >= 0f)
                    {
                        sum += Mathf.Sin(2f * Mathf.PI * (120f - 60f * at) * p) * Mathf.Exp(-p * 34f) * (1f - at);
                    }
                }

                return sum;
            });
        }
    }
}
