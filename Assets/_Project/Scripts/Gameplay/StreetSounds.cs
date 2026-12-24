using System.Collections;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Sonidos de la calle hechos por código (sin archivos): la campana de la torre, el papel de la Lista,
    /// el sello de un encargo cumplido y el golpe sordo de uno perdido.
    /// </summary>
    internal sealed class StreetSounds
    {
        private const int Rate = 44100;

        private readonly AudioSource _source;
        private AudioClip _bell;
        private AudioClip _paper;
        private AudioClip _stamp;
        private AudioClip _fail;

        public StreetSounds(GameObject host)
        {
            _source = host.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            _source.priority = 32;
        }

        public IEnumerator Build()
        {
            yield return null;
            _paper = Make("Papel", Noise(0.34f, 5200f, 1900f, 0.5f));
            yield return null;
            _stamp = Make("Sello", StampSound());
            yield return null;
            _fail = Make("Perdido", FailSound());
        }

        /// <summary>Prepara la campana, un parcial por fotograma para no dar un tirón. Aparte de <see cref="Build"/>: solo la usa la torre.</summary>
        public IEnumerator BuildBell()
        {
            var samples = new float[(int)(Rate * 4.5f)];
            for (int partial = 0; partial < BellRatios.Length; partial++)
            {
                AddBellPartial(samples, partial);
                yield return null;
            }

            AddClapper(samples);
            _bell = Make("Campana", samples);
        }

        public void Paper() => Play(_paper, 0.22f);

        public void Stamp() => Play(_stamp, 0.6f);

        public void Fail() => Play(_fail, 0.4f);

        /// <summary>Tantas campanadas como horas (como mucho cuatro, salvo a medianoche).</summary>
        public IEnumerator Strike(int hour)
        {
            int count = hour >= 12 ? 12 : Mathf.Min(hour, 4);
            for (int i = 0; i < count; i++)
            {
                Play(_bell, 0.5f, 0f);
                yield return new WaitForSeconds(1.15f);
            }
        }

        /// <param name="vary">Cuánto cambian el tono y el volumen de una vez a otra (0 = nada).</param>
        private void Play(AudioClip clip, float volume, float vary = 0.05f)
        {
            if (clip != null)
            {
                _source.pitch = 1f + Random.Range(-vary, vary);
                _source.PlayOneShot(clip, volume * (1f - Random.Range(0f, 2f * vary)));
            }
        }

        private static AudioClip Make(string name, float[] samples)
        {
            float peak = 0.0001f;
            foreach (float sample in samples)
            {
                peak = Mathf.Max(peak, Mathf.Abs(sample));
            }

            for (int i = 0; i < samples.Length; i++)
            {
                // Sin chasquido al final.
                float fade = Mathf.Clamp01((samples.Length - i) / 800f);
                samples[i] *= 0.9f / peak * fade;
            }

            AudioClip clip = AudioClip.Create(name, samples.Length, 1, Rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        // Campana grande: parciales de bronce (zumbido, prima, tercera menor, quinta, nominal) que se apagan a su ritmo.
        private static readonly float[] BellRatios = { 0.5f, 1f, 1.183f, 1.506f, 2f, 2.514f, 3.011f, 4.166f, 5.43f };
        private static readonly float[] BellGains = { 0.75f, 0.6f, 0.55f, 0.3f, 0.6f, 0.22f, 0.18f, 0.12f, 0.07f };
        private static readonly float[] BellDecays = { 0.5f, 0.8f, 0.95f, 1.4f, 1.5f, 2.4f, 3.2f, 4.6f, 7f };

        private static void AddBellPartial(float[] samples, int p)
        {
            // Dos modos casi iguales: el batido de las campanas de verdad.
            const float fundamental = 174f;
            float w0 = 2f * Mathf.PI * fundamental * BellRatios[p] / Rate;
            float w1 = w0 * 1.0021f;
            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / Rate;
                samples[i] += BellGains[p] * Mathf.Exp(-BellDecays[p] * t) * (0.6f * Mathf.Sin(w0 * i) + 0.4f * Mathf.Sin(w1 * i));
            }
        }

        /// <summary>El golpe del badajo.</summary>
        private static void AddClapper(float[] samples)
        {
            var random = new System.Random(3);
            for (int i = 0; i < 2200; i++)
            {
                samples[i] += (float)(random.NextDouble() * 2 - 1) * 0.5f * Mathf.Exp(-i / 380f);
            }
        }

        private static float[] StampSound()
        {
            float[] samples = Noise(0.3f, 900f, 200f, 0.6f);
            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / Rate;
                samples[i] = samples[i] * Mathf.Exp(-t * 30f) * 1.5f + Mathf.Sin(2f * Mathf.PI * (95f * t - 60f * t * t)) * Mathf.Exp(-t * 16f);
            }

            return samples;
        }

        private static float[] FailSound()
        {
            var samples = new float[(int)(Rate * 0.7f)];
            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / Rate;
                float second = t > 0.2f ? Mathf.Sin(2f * Mathf.PI * 116.5f * (t - 0.2f)) * Mathf.Exp(-(t - 0.2f) * 8f) : 0f;
                samples[i] = Mathf.Sin(2f * Mathf.PI * 138.6f * t) * Mathf.Exp(-t * 11f) + second;
            }

            return samples;
        }

        /// <summary>Soplo de ruido filtrado cuya frecuencia de corte va de una a otra.</summary>
        private static float[] Noise(float seconds, float fromHz, float toHz, float attack)
        {
            var samples = new float[(int)(Rate * seconds)];
            var random = new System.Random(11);
            float low = 0f;
            float lower = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / samples.Length;
                float cutoff = Mathf.Lerp(fromHz, toHz, t);
                float k = 1f - Mathf.Exp(-2f * Mathf.PI * cutoff / Rate);
                low += k * ((float)(random.NextDouble() * 2 - 1) - low);
                lower += 0.15f * k * (low - lower);
                float crackle = 0.6f + 0.4f * Mathf.PerlinNoise(i * 0.004f, 0.5f);
                samples[i] = (low - lower) * Mathf.Sin(Mathf.PI * Mathf.Pow(t, attack)) * crackle;
            }

            return samples;
        }
    }
}
