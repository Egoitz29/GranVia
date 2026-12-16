using System.Collections;
using GranVia.Core;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// El sonido de fondo de la calle, hecho por código: un murmullo de mucha gente hablando a la vez que
    /// se va callando con cada muerte, y un viento que ocupa su sitio. Con la calle vacía solo queda el viento.
    /// </summary>
    public sealed class CityAmbience : MonoBehaviour
    {
        private const int Rate = 22050;
        private const int Voices = 36;
        private const float MurmurSeconds = 11f;
        private const float WindSeconds = 17f;

        [SerializeField, Range(0f, 1f)] private float murmurVolume = 0.22f;
        [SerializeField, Range(0f, 1f)] private float windVolume = 0.2f;

        private AudioSource _murmur;
        private AudioSource _wind;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateInstance()
        {
            if (FindAnyObjectByType<CityAmbience>() == null)
            {
                new GameObject(nameof(CityAmbience)).AddComponent<CityAmbience>();
            }
        }

        private IEnumerator Start()
        {
            var murmur = new float[(int)(Rate * MurmurSeconds)];
            for (int voice = 0; voice < Voices; voice++)
            {
                AddVoice(murmur, voice);
                yield return null; // Una voz por frame: sin tirón al empezar.
            }

            _murmur = Loop("Murmullo", murmur);
            yield return null;
            _wind = Loop("Viento", Wind());
        }

        private void Update()
        {
            float quiet = GameInput.MenuOpen ? 0.35f : 1f;
            float step = Time.unscaledDeltaTime * 0.25f;
            if (_murmur != null)
            {
                float target = murmurVolume * Mathf.Pow(CityState.Alive, 0.7f) * quiet;
                _murmur.volume = Mathf.MoveTowards(_murmur.volume, target, step);
                _murmur.pitch = Mathf.Lerp(0.86f, 1f, CityState.Alive); // Cada vez más apagado.
            }

            if (_wind != null)
            {
                _wind.volume = Mathf.MoveTowards(_wind.volume, windVolume * Mathf.Lerp(0.15f, 1f, 1f - CityState.Alive) * quiet, step);
            }
        }

        private AudioSource Loop(string name, float[] samples)
        {
            float peak = 0.0001f;
            foreach (float sample in samples)
            {
                peak = Mathf.Max(peak, Mathf.Abs(sample));
            }

            for (int i = 0; i < samples.Length; i++)
            {
                samples[i] *= 0.9f / peak;
            }

            AudioClip clip = AudioClip.Create(name, samples.Length, 1, Rate, false);
            clip.SetData(samples, 0);
            var source = gameObject.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = true;
            source.volume = 0f;
            source.spatialBlend = 0f;
            source.priority = 200;
            source.Play();
            return source;
        }

        /// <summary>
        /// Alguien hablando sin que se entienda: una voz (diente de sierra) por dos resonancias de vocal que
        /// cambian con cada sílaba, y silencios entre frases. Se escribe en círculo para que el bucle no se note.
        /// </summary>
        private static void AddVoice(float[] output, int voice)
        {
            var random = new System.Random(100 + voice);
            float Range(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
            float basePitch = voice % 2 == 0 ? Range(95f, 140f) : Range(170f, 235f);
            float loudness = Range(0.25f, 1f);
            int position = random.Next(output.Length);
            int end = position + output.Length - Rate / 2;
            float phase = 0f;
            while (position < end)
            {
                int syllables = random.Next(3, 11);
                for (int s = 0; s < syllables && position < end; s++)
                {
                    int length = (int)(Rate * Range(0.11f, 0.24f));
                    float pitch = basePitch * Range(0.88f, 1.16f) * Mathf.Lerp(1.06f, 0.92f, (float)s / syllables);
                    var first = new Resonance(Range(300f, 750f), 90f);
                    var second = new Resonance(Range(900f, 2100f), 140f);
                    for (int i = 0; i < length; i++)
                    {
                        phase += pitch / Rate;
                        phase -= Mathf.Floor(phase);
                        float source = 1f - 2f * phase + 0.15f * ((float)random.NextDouble() - 0.5f);
                        float envelope = Mathf.Sin(Mathf.PI * i / length);
                        float value = first.Next(source) + 0.4f * second.Next(source);
                        output[(position + i) % output.Length] += value * envelope * loudness;
                    }

                    position += (int)(length * 0.95f);
                }

                position += (int)(Rate * Range(0.25f, 1.3f));
            }
        }

        private static float[] Wind()
        {
            int length = (int)(Rate * WindSeconds);
            int overlap = Rate * 2;
            var raw = new float[length + overlap];
            var random = new System.Random(5);
            var low = new Resonance(240f, 170f);
            var whistle = new Resonance(520f, 60f);
            for (int i = 0; i < raw.Length; i++)
            {
                float t = (float)i / Rate;
                float gust = 0.35f + 0.65f * Mathf.PerlinNoise(t * 0.45f, 3.7f);
                if (i % 64 == 0)
                {
                    whistle.Tune(420f + 260f * Mathf.PerlinNoise(t * 0.35f, 9.1f), 50f);
                }

                float noise = (float)random.NextDouble() * 2f - 1f;
                raw[i] = gust * (low.Next(noise) + 0.35f * gust * whistle.Next(noise));
            }

            // El final se funde con el principio.
            var samples = new float[length];
            for (int i = 0; i < length; i++)
            {
                float blend = Mathf.Clamp01((float)i / overlap);
                samples[i] = i < overlap
                    ? raw[i] * Mathf.Sqrt(blend) + raw[length + i] * Mathf.Sqrt(1f - blend)
                    : raw[i];
            }

            return samples;
        }

        /// <summary>Filtro resonante de dos polos.</summary>
        private struct Resonance
        {
            private float _a, _b, _gain, _y1, _y2;

            public Resonance(float frequency, float width) : this()
            {
                Tune(frequency, width);
            }

            public void Tune(float frequency, float width)
            {
                float r = Mathf.Exp(-Mathf.PI * width / Rate);
                _a = 2f * r * Mathf.Cos(2f * Mathf.PI * frequency / Rate);
                _b = -r * r;
                _gain = 1f - r;
            }

            public float Next(float input)
            {
                float y = _gain * input + _a * _y1 + _b * _y2;
                _y2 = _y1;
                _y1 = y;
                return y;
            }
        }
    }
}
