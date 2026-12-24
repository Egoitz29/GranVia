using System.Collections;
using GranVia.Core;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// El sonido de fondo de la calle, hecho por código al empezar (después solo se mueven volúmenes y tonos):
    ///  - un murmullo de mucha gente hablando a la vez que se va callando con cada muerte y al caer la noche;
    ///  - un viento que ocupa su sitio y que, con la calle ya vacía, también amaina;
    ///  - al final, un zumbido grave que casi no se oye y, muy de vez en cuando, un lamento lejano.
    /// Todo deriva despacio en tono y volumen para que no se reconozcan los bucles.
    /// </summary>
    public sealed class CityAmbience : MonoBehaviour
    {
        private const int Rate = 22050;
        private const int LowRate = 11025; // De sobra para el zumbido, que es todo graves.
        private const int Voices = 36;
        private const float MurmurSeconds = 11f;
        private const float WindSeconds = 17f;
        private const int HumSeconds = 20;
        private const float MoanSeconds = 6f;

        /// <summary>Muestras de viento por fotograma mientras se prepara.</summary>
        private const int WindChunk = 48000;

        [SerializeField, Range(0f, 1f)] private float murmurVolume = 0.22f;
        [SerializeField, Range(0f, 1f)] private float windVolume = 0.2f;
        [SerializeField, Range(0f, 1f)] private float humVolume = 0.13f;
        [SerializeField, Range(0f, 1f)] private float moanVolume = 0.09f;

        [Tooltip("Segundos entre lamentos con la calle vacía (mínimo y máximo).")]
        [SerializeField] private Vector2 moanInterval = new Vector2(16f, 38f);

        // El mismo murmullo dos veces, cada uno por un sitio del bucle y a su paso: juntos no se repiten nunca igual.
        private AudioSource _murmur;
        private AudioSource _murmurFar;
        private AudioSource _wind;
        private AudioSource _hum;
        private AudioSource _moan;
        private float _alive = -1f;
        private float _nextMoan;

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
            _nextMoan = Random.Range(moanInterval.x, moanInterval.y) * 0.5f;

            var murmur = new float[(int)(Rate * MurmurSeconds)];
            for (int voice = 0; voice < Voices; voice++)
            {
                AddVoice(murmur, voice);
                yield return null; // Una voz por frame: sin tirón al empezar.
            }

            AudioClip talk = Clip("Murmullo", murmur, Rate);
            _murmur = Source(talk, 0f);
            _murmurFar = Source(talk, 0.43f);
            yield return null;

            var wind = new float[(int)(Rate * WindSeconds)];
            yield return Wind(wind);
            _wind = Source(Clip("Viento", wind, Rate), 0f);
            yield return null;

            var hum = new float[LowRate * HumSeconds];
            for (int partial = 0; partial < HumPartials.Length; partial++)
            {
                AddHum(hum, partial);
                yield return null;
            }

            _hum = Source(Clip("Zumbido", hum, LowRate), 0f);
            yield return null;
            _moan = Source(Clip("Lamento", Moan(), Rate), 0f, false);
        }

        private void Update()
        {
            // Al cargar una partida la gente cambia de golpe: el sonido llega en un par de segundos.
            float deltaTime = Time.unscaledDeltaTime;
            _alive = _alive < 0f ? CityState.Alive : Mathf.Lerp(_alive, CityState.Alive, 1f - Mathf.Exp(-1.2f * deltaTime));

            float quiet = GameInput.MenuOpen ? 0.35f : 1f;
            float step = deltaTime * 0.25f;
            float time = Time.unscaledTime;
            if (_murmurFar != null)
            {
                // Los últimos vecinos ya no hacen corrillo: el murmullo se acaba un poco antes que ellos.
                float crowd = Mathf.Pow(_alive, 0.7f) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.01f, 0.15f, _alive));
                float talk = murmurVolume * crowd * Mathf.Lerp(1f, 0.75f, CityState.Night) * quiet;
                float balance = Drift(time, 0.07f, 1.3f);
                float pitch = Mathf.Lerp(0.86f, 1f, _alive); // Cada vez más apagado.
                Follow(_murmur, talk * (0.74f + 0.2f * balance), pitch * (1f + 0.015f * Drift(time, 0.05f, 4.1f)), step);
                Follow(_murmurFar, talk * (0.74f - 0.2f * balance), pitch * (0.965f + 0.015f * Drift(time, 0.06f, 7.7f)), step);
            }

            float empty = 1f - _alive;
            if (_wind != null)
            {
                // Sube mientras la calle se vacía y amaina al final: lo que inquieta es el hueco.
                float wind = Mathf.Lerp(0.15f, 1f, empty) * Mathf.Lerp(1f, 0.5f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.85f, 1f, empty)));
                Follow(_wind, windVolume * wind * (1f + 0.2f * Drift(time, 0.09f, 11.9f)) * quiet, 0.97f + 0.07f * Drift(time, 0.04f, 15.2f), step);
            }

            float void01 = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.7f, 1f, empty));
            if (_hum != null)
            {
                Follow(_hum, humVolume * void01 * (1f + 0.25f * Drift(time, 0.06f, 21.4f)) * quiet, 1f + 0.03f * Drift(time, 0.03f, 25.8f), step);
            }

            if (_moan != null && void01 > 0.1f && !GameInput.MenuOpen && !GameInput.Cinematic)
            {
                _nextMoan -= Time.deltaTime;
                if (_nextMoan <= 0f && !_moan.isPlaying)
                {
                    _nextMoan = Random.Range(moanInterval.x, moanInterval.y) * Mathf.Lerp(1.8f, 1f, void01);
                    _moan.pitch = Random.Range(0.72f, 1.04f);
                    _moan.panStereo = Random.Range(-0.7f, 0.7f);
                    _moan.volume = moanVolume * void01 * Random.Range(0.55f, 1f);
                    _moan.Play();
                }
            }
        }

        private static void Follow(AudioSource source, float volume, float pitch, float step)
        {
            source.volume = Mathf.MoveTowards(source.volume, volume, step);
            source.pitch = pitch;
        }

        /// <summary>Un vaivén lento y sin compás, de -1 a 1.</summary>
        private static float Drift(float time, float speed, float seed) => Mathf.Clamp(2f * Mathf.PerlinNoise(time * speed, seed) - 1f, -1f, 1f);

        private static AudioClip Clip(string name, float[] samples, int rate)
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

            AudioClip clip = AudioClip.Create(name, samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        /// <param name="start">Por qué parte del bucle empieza (0..1).</param>
        private AudioSource Source(AudioClip clip, float start, bool loop = true)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.clip = clip;
            source.loop = loop;
            source.volume = 0f;
            source.spatialBlend = 0f;
            source.priority = 200;
            if (loop)
            {
                source.timeSamples = (int)(clip.samples * start);
                source.Play();
            }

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

        /// <summary>Ráfagas de viento, repartidas en varios fotogramas; el final se funde con el principio.</summary>
        private static IEnumerator Wind(float[] samples)
        {
            int length = samples.Length;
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
                if (i % WindChunk == WindChunk - 1)
                {
                    yield return null;
                }
            }

            for (int i = 0; i < length; i++)
            {
                float blend = Mathf.Clamp01((float)i / overlap);
                samples[i] = i < overlap
                    ? raw[i] * Mathf.Sqrt(blend) + raw[length + i] * Mathf.Sqrt(1f - blend)
                    : raw[i];
            }
        }

        /// <summary>
        /// Notas del zumbido: Hz, fuerza y vueltas de su vaivén por bucle. Parejas casi iguales, que laten entre sí, y un
        /// semitono encima que no llega a resolver. Todas caben justas en <see cref="HumSeconds"/>: el bucle no tiene costura.
        /// </summary>
        private static readonly (float Hz, float Gain, int Swells)[] HumPartials =
        {
            (55f, 1f, 1), (55.35f, 0.8f, 2), (110f, 0.5f, 3), (110.55f, 0.45f, 2), (116.5f, 0.22f, 5), (164.8f, 0.14f, 3), (233.1f, 0.07f, 7),
        };

        private static void AddHum(float[] output, int partial)
        {
            (float hz, float gain, int swells) = HumPartials[partial];
            float turn = 2f * Mathf.PI / output.Length;
            int cycles = Mathf.RoundToInt(hz * HumSeconds);
            for (int i = 0; i < output.Length; i++)
            {
                // La vuelta se cuenta con enteros: con números tan grandes, el seno perdería precisión.
                float phase = turn * ((long)cycles * i % output.Length);
                output[i] += gain * (0.65f + 0.35f * Mathf.Sin(turn * swells * i + partial)) * Mathf.Sin(phase);
            }
        }

        /// <summary>Un lamento a lo lejos: una nota con aire que cae despacio, con el eco de una calle vacía.</summary>
        private static float[] Moan()
        {
            const float call = 2.6f;
            var samples = new float[(int)(Rate * MoanSeconds)];
            var random = new System.Random(29);
            var breath = new Resonance(420f, 120f);
            float phase = 0f;
            int length = (int)(Rate * call);
            for (int i = 0; i < length; i++)
            {
                float t = (float)i / Rate;
                float k = t / call;
                float pitch = Mathf.Lerp(330f, 247f, k * k) * (1f + 0.008f * Mathf.Sin(2f * Mathf.PI * 4.3f * t));
                phase += pitch / Rate;
                phase -= Mathf.Floor(phase);
                float tone = Mathf.Sin(2f * Mathf.PI * phase) + 0.18f * Mathf.Sin(4f * Mathf.PI * phase);
                float air = breath.Next((float)random.NextDouble() * 2f - 1f);
                float envelope = Mathf.Sin(Mathf.PI * Mathf.Sqrt(k));
                samples[i] = envelope * envelope * (0.5f * tone + 1.6f * air);
            }

            // El eco: cada rebote, más flojo y más sordo.
            int delay = (int)(Rate * 0.41f);
            float dull = 0f;
            for (int i = delay; i < samples.Length; i++)
            {
                dull += 0.16f * (samples[i - delay] - dull);
                samples[i] += 0.55f * dull;
            }

            int fade = Rate / 2; // Se apaga del todo al acabar.
            for (int i = 0; i < fade; i++)
            {
                samples[samples.Length - 1 - i] *= (float)i / fade;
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
