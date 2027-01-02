using System.Collections;
using UnityEngine;

namespace GranVia.Gameplay.Upgrades.Tree
{
    /// <summary>
    /// Sonidos del árbol de mejoras, generados por código (sin archivos de audio). Los de comprar y desbloquear, en TreeAudio.Purchases.cs; los del
    /// menú de prestigio, en TreeAudio.Prestige.cs. Aquí, cómo suenan, el soplo de abrir y cerrar y las piezas comunes.
    /// Los clips se crean poco a poco (uno por frame) para no dar un tirón al cargar.
    /// </summary>
    internal sealed partial class TreeAudio
    {
        private const int Rate = 44100;

        /// <summary>Semitonos de la pentatónica menor, dos octavas.</summary>
        private static readonly int[] Steps = { 0, 3, 5, 7, 10, 12, 15, 17, 19, 22 };

        private readonly AudioSource _source;
        private readonly AudioClip[] _family = new AudioClip[FamilyCount];
        private AudioClip _open;
        private AudioClip _close;
        private float _lastRaise;

        public TreeAudio(GameObject host)
        {
            _source = host.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            _source.ignoreListenerPause = true;
            _source.priority = 24;
        }

        public IEnumerator Build()
        {
            var family = ComputeFamily();
            _open = Make("Árbol: abrir", Whoosh(0.42f, 350f, 2600f, 0.9f));
            yield return null;
            _close = Make("Árbol: cerrar", Whoosh(0.3f, 2200f, 300f, 0.6f));
            while (!family.IsCompleted)
            {
                yield return null;
            }

            for (int i = 0; i < FamilyCount; i++)
            {
                float[] samples = family.Result[i];
                _family[i] = AudioClip.Create($"Árbol {i}", samples.Length / 2, 2, Rate, false);
                _family[i].SetData(samples, 0);
                yield return null;
            }
        }

        public void Hover() => Play(_family[HoverClip], 0.1f);

        /// <summary>Una compra; <paramref name="step"/>, cuántas van seguidas: cada una, una nota más arriba.</summary>
        public void Buy(int step) => Play(_family[BuyClip + Note(step)], 0.5f);

        /// <summary>Una mejora que no se tenía: la compra, con más peso.</summary>
        public void BuyNew(int step)
        {
            Buy(step);
            Play(_family[NewClip], 0.42f);
        }

        /// <summary>Otro nivel más, manteniendo pulsado. Si van muy seguidos no suenan todos.</summary>
        public void Raise(int step)
        {
            if (Time.unscaledTime - _lastRaise > 0.065f)
            {
                _lastRaise = Time.unscaledTime;
                Play(_family[RaiseClip + Note(step)], 0.36f);
            }
        }

        /// <summary>El último nivel de una mejora.</summary>
        public void Complete() => Play(_family[FullClip], 0.6f);

        public void Keystone() => Play(_family[KeystoneClip], 0.85f);

        public void Error(float volume = 0.45f) => Play(_family[ErrorClip], volume);

        public void Reveal(float volume = 0.28f) => Play(_family[FoundClip], volume);

        /// <summary>La tinta sale hacia lo que se va a descubrir.</summary>
        public void Flow() => Play(_family[FlowClip], 0.16f);

        /// <summary>Aparecen a la vez tantas mejoras, o solo algún «?».</summary>
        public void Discover(int nodes)
        {
            if (nodes > 0)
            {
                Play(_family[FoundClip + Mathf.Min(nodes, MostFound) - 1], 0.30f);
            }
            else
            {
                Play(_family[HintClip], 0.22f);
            }
        }

        /// <summary>La nota de la escala; al llegar arriba se queda dando vueltas a las tres últimas.</summary>
        private static int Note(int step) => step < Scale ? Mathf.Max(0, step) : Scale - 3 + (step - Scale) % 3;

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
