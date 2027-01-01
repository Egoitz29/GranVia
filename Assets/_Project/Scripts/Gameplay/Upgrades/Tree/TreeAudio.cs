using System.Collections;
using UnityEngine;

namespace GranVia.Gameplay.Upgrades.Tree
{
    /// <summary>
    /// Sonidos del árbol de mejoras, generados por código (sin archivos de audio):
    ///  - comprar: una campanada (parciales de campana de iglesia) con un golpe grave debajo; la
    ///    nota sube por la escala pentatónica menor con cada compra seguida,
    ///  - piedra angular: dos campanas graves a la quinta, retumbo y cola larga,
    ///  - no llega: un golpe sordo de dos notas,
    ///  - nodos nuevos: un destello agudo; pasar por encima: un tic; abrir y cerrar: un soplo.
    /// Se generan poco a poco (una pieza por frame) para no dar un tirón al cargar.
    /// </summary>
    internal sealed partial class TreeAudio
    {
        private const int Rate = 44100;

        /// <summary>Semitonos de la pentatónica menor, dos octavas.</summary>
        private static readonly int[] Steps = { 0, 3, 5, 7, 10, 12, 15, 17, 19, 22 };

        private readonly AudioSource _source;
        private readonly AudioClip[] _buy = new AudioClip[Steps.Length];
        private AudioClip _hover;
        private AudioClip _error;
        private AudioClip _reveal;
        private AudioClip _open;
        private AudioClip _close;
        private AudioClip _keystone;

        public TreeAudio(GameObject host)
        {
            _source = host.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            _source.ignoreListenerPause = true;
            _source.priority = 24;
        }

        public int BuySteps => Steps.Length;

        public IEnumerator Build()
        {
            _hover = Make("Árbol: pasar", Tick());
            yield return null;
            _error = Make("Árbol: no llega", Thud());
            yield return null;
            _reveal = Make("Árbol: descubrir", Shimmer());
            yield return null;
            _open = Make("Árbol: abrir", Whoosh(0.42f, 350f, 2600f, 0.9f));
            yield return null;
            _close = Make("Árbol: cerrar", Whoosh(0.3f, 2200f, 300f, 0.6f));
            yield return null;
            for (int i = 0; i < Steps.Length; i++)
            {
                float fundamental = 311.13f * Mathf.Pow(2f, Steps[i] / 12f); // Desde Mi bemol 4.
                _buy[i] = Make($"Árbol: comprar {i}", Purchase(fundamental));
                yield return null;
            }

            _keystone = Make("Árbol: piedra angular", KeystoneSound());
        }

        public void Hover() => Play(_hover, 0.1f);

        public void Buy(int step) => Play(_buy[Mathf.Clamp(step, 0, _buy.Length - 1)], 0.5f);

        public void Keystone() => Play(_keystone, 0.85f);

        public void Error(float volume = 0.45f) => Play(_error, volume);

        public void Reveal(float volume = 0.28f) => Play(_reveal, volume);

        public void Open() => Play(_open, 0.32f);

        public void Close() => Play(_close, 0.22f);

        private void Play(AudioClip clip, float volume)
        {
            if (clip != null)
            {
                _source.PlayOneShot(clip, volume);
            }
        }

        // ------------------------------------------------------------ Síntesis

        private static AudioClip Make(string name, float[] samples)
        {
            Normalize(samples, 0.9f);
            var clip = AudioClip.Create(name, samples.Length, 1, Rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static float[] Purchase(float fundamental)
        {
            float[] samples = new float[(int)(Rate * 1.6f)];
            AddBell(samples, 0, fundamental, 0.9f, 1f, 1f);
            AddBell(samples, 0, fundamental * 2f, 0.25f, 0.5f, 0.6f);
            AddThump(samples, 0, 70f, 42f, 0.28f, 0.7f);
            AddNoise(samples, 0, 0.012f, 0.25f, 7);
            return samples;
        }

        private static float[] KeystoneSound()
        {
            float[] samples = new float[(int)(Rate * 4.2f)];
            AddBell(samples, 0, 103.83f, 2.4f, 1f, 0.8f); // Sol sostenido 2.
            AddBell(samples, (int)(Rate * 0.02f), 155.56f, 1.9f, 0.7f, 0.9f);
            AddBell(samples, (int)(Rate * 0.04f), 622.25f, 0.9f, 0.25f, 1f);
            AddThump(samples, 0, 55f, 30f, 0.9f, 1.1f);
            AddNoise(samples, 0, 0.03f, 0.35f, 11);
            return samples;
        }

        private static float[] Tick()
        {
            float[] samples = new float[(int)(Rate * 0.05f)];
            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / Rate;
                samples[i] = 0.6f * Mathf.Exp(-t * 170f) * Mathf.Sin(2f * Mathf.PI * 2350f * t);
            }

            AddNoise(samples, 0, 0.004f, 0.3f, 3);
            return samples;
        }

        private static float[] Thud()
        {
            float[] samples = new float[(int)(Rate * 0.32f)];
            AddTone(samples, 0, 146.83f, 0.09f, 0.8f);
            AddTone(samples, (int)(Rate * 0.08f), 110f, 0.2f, 0.9f);
            AddThump(samples, 0, 90f, 60f, 0.12f, 0.6f);
            return samples;
        }

        private static float[] Shimmer()
        {
            float[] samples = new float[(int)(Rate * 0.9f)];
            float[] notes = { 1318.5f, 1567.98f, 2093f, 2637f };
            for (int n = 0; n < notes.Length; n++)
            {
                int start = (int)(Rate * 0.055f * n);
                for (int i = start; i < samples.Length; i++)
                {
                    float t = (float)(i - start) / Rate;
                    float envelope = (1f - Mathf.Exp(-t * 300f)) * Mathf.Exp(-t / 0.22f);
                    samples[i] += 0.5f * envelope * (Mathf.Sin(2f * Mathf.PI * notes[n] * t) + 0.25f * Mathf.Sin(4f * Mathf.PI * notes[n] * t));
                }
            }

            return samples;
        }

        /// <summary>Soplo: ruido con un filtro que se abre (o se cierra) y una envolvente en campana.</summary>
        private static float[] Whoosh(float seconds, float fromHz, float toHz, float body)
        {
            float[] samples = new float[(int)(Rate * seconds)];
            uint state = 9781u;
            float low = 0f, low2 = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / samples.Length;
                float cutoff = Mathf.Lerp(fromHz, toHz, t * t * (3f - 2f * t));
                float k = 1f - Mathf.Exp(-2f * Mathf.PI * cutoff / Rate);
                state = state * 1664525u + 1013904223u;
                float noise = ((state >> 9) / 4194304f) - 1f;
                low += (noise - low) * k;
                low2 += (low - low2) * k;
                float envelope = Mathf.Pow(Mathf.Sin(Mathf.PI * t), 1.5f);
                samples[i] = low2 * envelope;
            }

            AddThump(samples, 0, 75f, 50f, 0.25f, 0.5f * body);
            return samples;
        }

        /// <summary>Campana: parciales inarmónicos (hum, prime, tercera menor, quinta, nominal...) con caídas propias.</summary>
        private static void AddBell(float[] samples, int start, float fundamental, float decay, float gain, float brightness)
        {
            float[] ratios = { 0.5f, 1f, 1.19f, 1.5f, 2f, 2.52f, 2.97f, 4.07f, 5.43f };
            float[] amplitudes = { 0.45f, 1f, 0.55f, 0.32f, 0.6f, 0.2f, 0.24f, 0.14f * brightness, 0.08f * brightness };
            float[] decays = { 1.5f, 1f, 0.75f, 0.6f, 0.5f, 0.33f, 0.28f, 0.18f, 0.12f };
            for (int p = 0; p < ratios.Length; p++)
            {
                float frequency = fundamental * ratios[p] * (p == 1 ? 1.002f : 1f);
                if (frequency > 15000f)
                {
                    continue;
                }

                float omega = 2f * Mathf.PI * frequency / Rate;
                float stepCos = Mathf.Cos(omega), stepSin = Mathf.Sin(omega);
                float sin = Mathf.Sin(p * 1.7f), cos = Mathf.Cos(p * 1.7f);
                float envelope = gain * amplitudes[p];
                float fall = Mathf.Exp(-1f / (decay * decays[p] * Rate));
                for (int i = start; i < samples.Length; i++)
                {
                    float t = (float)(i - start) / Rate;
                    samples[i] += envelope * sin * (1f - Mathf.Exp(-t * 900f));
                    float nextSin = sin * stepCos + cos * stepSin;
                    cos = cos * stepCos - sin * stepSin;
                    sin = nextSin;
                    envelope *= fall;
                    if (envelope < 1e-4f)
                    {
                        break;
                    }
                }
            }
        }

        /// <summary>Golpe grave que baja de tono.</summary>
        private static void AddThump(float[] samples, int start, float fromHz, float toHz, float seconds, float gain)
        {
            float phase = 0f;
            int count = Mathf.Min(samples.Length - start, (int)(Rate * seconds));
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / Rate;
                float frequency = toHz + (fromHz - toHz) * Mathf.Exp(-t * 14f);
                phase += 2f * Mathf.PI * frequency / Rate;
                float envelope = (1f - Mathf.Exp(-t * 500f)) * Mathf.Exp(-t * 4f / seconds);
                samples[start + i] += gain * envelope * Mathf.Sin(phase);
            }
        }

        private static void AddTone(float[] samples, int start, float frequency, float seconds, float gain)
        {
            int count = Mathf.Min(samples.Length - start, (int)(Rate * seconds * 1.6f));
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / Rate;
                float envelope = (1f - Mathf.Exp(-t * 400f)) * Mathf.Exp(-t / seconds * 2.5f);
                float wave = Mathf.Sin(2f * Mathf.PI * frequency * t) + 0.35f * Mathf.Sin(4f * Mathf.PI * frequency * t);
                samples[start + i] += gain * envelope * wave;
            }
        }

        private static void AddNoise(float[] samples, int start, float seconds, float gain, uint seed)
        {
            uint state = seed * 747796405u + 2891336453u;
            float low = 0f;
            int count = Mathf.Min(samples.Length - start, (int)(Rate * seconds * 5f));
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / Rate;
                state = state * 1664525u + 1013904223u;
                float noise = ((state >> 9) / 4194304f) - 1f;
                low += (noise - low) * 0.35f;
                samples[start + i] += gain * low * Mathf.Exp(-t / seconds);
            }
        }

        private static void Normalize(float[] samples, float peak)
        {
            float max = 1e-4f;
            foreach (float sample in samples)
            {
                max = Mathf.Max(max, Mathf.Abs(sample));
            }

            float scale = peak / max;
            int fade = Mathf.Min(samples.Length, Rate / 50);
            for (int i = 0; i < samples.Length; i++)
            {
                samples[i] *= scale;
                int fromEnd = samples.Length - 1 - i;
                if (fromEnd < fade)
                {
                    samples[i] *= (float)fromEnd / fade;
                }
            }
        }
    }
}
