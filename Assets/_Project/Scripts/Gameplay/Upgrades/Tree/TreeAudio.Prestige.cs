using System;
using System.Threading.Tasks;
using UnityEngine;
using Random = System.Random;

namespace GranVia.Gameplay.Upgrades.Tree
{
    /// <summary>
    /// Los sonidos del menú de prestigio (<see cref="PrestigeMenu"/>), también por código: el dial al girar, un trinquete; y los de la página: el papel
    /// al caer y la tinta que se funde, un reptar cuando trepa por el arma, un crujido de hueso con su campanita por cada pieza que brota (la nota
    /// sube), la aspiración de justo antes y el tajo. Se calculan en otro hilo antes de abrir el menú (<see cref="PrestigeBackstage"/>).
    /// </summary>
    internal sealed partial class TreeAudio
    {
        private const int Sprouts = 8;
        private const int Ratchet = 0, Rise = 1, Climb = 2, Hold = 3, Burst = 4, Sprout = 5; // Desde Sprout, los ocho crujidos.

        private static Task<float[][]> _inkTask;

        private readonly AudioClip[] _ink = new AudioClip[Sprout + Sprouts];
        private int _inkMade;
        private float _lastTurn;
        private float _lastSprout;

        /// <summary>Empieza a calcularlos, en otro hilo.</summary>
        public static void ComputeInk() => _inkTask ??= Task.Run(InkSamples);

        /// <summary>En cada fotograma: hace uno más. Los trece a la vez eran un tirón al pasar por la primera ficha.</summary>
        public void PrepareInk()
        {
            ComputeInk();
            if (_inkMade < _ink.Length && _inkTask.IsCompletedSuccessfully)
            {
                Ink(_inkMade++);
            }
        }

        /// <summary>La manecilla pasa a otra arma.</summary>
        public void DialTurn()
        {
            if (Time.unscaledTime - _lastTurn > 0.06f)
            {
                _lastTurn = Time.unscaledTime;
                Play(Ink(Ratchet), 0.20f);
            }
        }

        public void InkRise() => Play(Ink(Rise), 0.42f);

        public void InkClimb() => Play(Ink(Climb), 0.40f);

        /// <summary>Brota una pieza; <paramref name="progress"/>, cuántas van, de 0 a 1.</summary>
        public void InkSprout(float progress)
        {
            if (Time.unscaledTime - _lastSprout > 0.085f) // En las armas con muchas piezas, no suenan todas.
            {
                _lastSprout = Time.unscaledTime;
                Play(Ink(Sprout + Mathf.Clamp(Mathf.FloorToInt(progress * (Sprouts - 0.01f)), 0, Sprouts - 1)), 0.36f);
            }
        }

        /// <summary>Lo que dura el de antes del tajo, en segundos: se corta justo con él.</summary>
        public const float HoldSeconds = 0.26f;

        public void InkHold() => Play(Ink(Hold), 0.45f);

        public void InkBurst() => Play(Ink(Burst), 0.80f);

        private AudioClip Ink(int sound)
        {
            if (_ink[sound] == null && _inkTask != null && _inkTask.IsCompletedSuccessfully)
            {
                float[] samples = _inkTask.Result[sound];
                _ink[sound] = AudioClip.Create("Prestigio", samples.Length, 1, Rate, false);
                _ink[sound].SetData(samples, 0);
            }

            return _ink[sound];
        }

        // ------------------------------------------------------------ Síntesis

        private static float[][] InkSamples()
        {
            var sounds = new float[Sprout + Sprouts][];
            sounds[Ratchet] = RatchetSound();
            sounds[Rise] = RiseSound();
            sounds[Climb] = ClimbSound();
            sounds[Hold] = HoldSound();
            sounds[Burst] = BurstSound();
            for (int i = 0; i < Sprouts; i++)
            {
                sounds[Sprout + i] = SproutSound(i);
            }

            foreach (float[] samples in sounds)
            {
                Normalize(samples, 0.9f);
            }

            return sounds;
        }

        private static int At(float seconds) => (int)(Rate * seconds);

        /// <summary>Cinco dientes cada vez más seguidos y el golpe de encajar.</summary>
        private static float[] RatchetSound()
        {
            float[] samples = new float[At(0.34f)];
            float[] teeth = { 0f, 0.046f, 0.084f, 0.114f, 0.138f };
            for (int i = 0; i < teeth.Length; i++)
            {
                AddClick(samples, At(teeth[i]), 1f + 0.05f * i, 0.45f + 0.08f * i, 0.011f);
            }

            AddClick(samples, At(0.165f), 0.62f, 1f, 0.026f);
            AddThump(samples, At(0.165f), 150f, 78f, 0.11f, 0.9f);
            AddBell(samples, At(0.165f), 415.3f, 0.10f, 0.16f, 0.5f);
            return samples;
        }

        /// <summary>Cae la página y el icono se funde: un golpe seco de papel, su roce y unos borbotones.</summary>
        private static float[] RiseSound()
        {
            float[] samples = new float[At(0.80f)];
            AddNoise(samples, 0, 0.012f, 1.1f, 57);
            AddThump(samples, 0, 132f, 58f, 0.16f, 1f);
            AddWind(samples, At(0.01f), 0.30f, 2600f, 500f, 0.9f, 0f);
            var random = new Random(5);
            for (int i = 0; i < 10; i++)
            {
                float k = i / 9f;
                AddBubble(samples, At(0.07f + 0.40f * k + 0.03f * (float)random.NextDouble()), 150f + 240f * (float)random.NextDouble() + 140f * k, 0.04f + 0.04f * (float)random.NextDouble(), 0.34f - 0.16f * k);
            }

            return samples;
        }

        /// <summary>Trepa: algo mojado que repta, cada vez más deprisa, sobre un zumbido que sube.</summary>
        private static float[] ClimbSound()
        {
            float[] samples = new float[At(1.15f)];
            AddWind(samples, 0, 1.15f, 260f, 2100f, 1.25f, 19f);
            float phase = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / samples.Length;
                phase += 2f * Mathf.PI * Mathf.Lerp(51.9f, 77.8f, t * t) / Rate;
                float envelope = 0.34f * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Min(1f, 0.9f * t + 0.05f)), 1.2f);
                samples[i] += envelope * (Mathf.Sin(phase) + 0.5f * Mathf.Sin(2f * phase + 0.6f) + 0.28f * Mathf.Sin(3.01f * phase));
            }

            var random = new Random(23);
            for (int i = 0; i < 18; i++)
            {
                float k = Mathf.Sqrt(i / 17f);
                AddBubble(samples, At(0.06f + 0.95f * k), 260f + 420f * (float)random.NextDouble(), 0.024f + 0.03f * (float)random.NextDouble(), 0.20f);
            }

            return samples;
        }

        /// <summary>Brota una pieza: cruje el hueso, da un golpe y suena su nota.</summary>
        private static float[] SproutSound(int step)
        {
            float[] samples = new float[At(0.85f)];
            uint seed = (uint)(31 + 7 * step);
            AddNoise(samples, 0, 0.0035f, 1.5f, seed);
            AddNoise(samples, At(0.010f + 0.001f * (step % 3)), 0.003f, 1.1f, seed + 1);
            AddNoise(samples, At(0.024f), 0.0045f, 1.3f, seed + 2);
            AddClick(samples, 0, 0.36f, 0.55f, 0.016f);
            AddClick(samples, At(0.024f), 0.45f, 0.45f, 0.013f);
            AddThump(samples, 0, 118f, 58f, 0.15f, 0.8f);
            AddBell(samples, At(0.012f), 155.56f * Mathf.Pow(2f, Steps[step] / 12f), 0.30f, 0.50f, 0.5f); // Desde Mi bemol 3.
            return samples;
        }

        /// <summary>La página se inunda: una campana y un soplo del revés, que se cortan de golpe.</summary>
        private static float[] HoldSound()
        {
            float[] samples = new float[At(HoldSeconds)];
            AddBell(samples, 0, 155.56f, 0.10f, 0.6f, 1f);
            AddBell(samples, 0, 466.16f, 0.07f, 0.4f, 1f);
            AddNoise(samples, 0, 0.055f, 1.1f, 91);
            Array.Reverse(samples);
            AddThump(samples, 0, 46f, 62f, 0.26f, 0.35f);
            return samples;
        }

        /// <summary>El tajo: el silbido de la hoja y su filo, un golpe muy grave, el chapoteo, un acorde de campanas y una lluvia de gotas y destellos.</summary>
        private static float[] BurstSound()
        {
            float[] samples = new float[At(4.2f)];
            AddWind(samples, 0, 0.24f, 1400f, 9000f, 1.9f, 0f);
            AddBell(samples, At(0.004f), 2489.0f, 0.45f, 0.13f, 1f);
            AddBell(samples, At(0.004f), 3322.4f, 0.30f, 0.08f, 1f);
            AddThump(samples, 0, 105f, 27f, 1.3f, 1.3f);
            AddThump(samples, 0, 210f, 60f, 0.12f, 0.8f);
            AddNoise(samples, 0, 0.06f, 1.2f, 13);
            AddWind(samples, 0, 1.1f, 3800f, 180f, 1.3f, 0f);
            AddBell(samples, At(0.006f), 77.78f, 2.4f, 0.80f, 0.8f); // Mi bemol menor.
            AddBell(samples, At(0.012f), 116.54f, 2.0f, 0.45f, 0.9f);
            AddBell(samples, At(0.018f), 155.56f, 1.7f, 0.50f, 0.9f);
            AddBell(samples, At(0.024f), 185.00f, 1.5f, 0.30f, 0.9f);
            AddBell(samples, At(0.030f), 622.25f, 0.9f, 0.16f, 1f);
            var random = new Random(41);
            for (int i = 0; i < 20; i++)
            {
                float k = i / 19f;
                AddBubble(samples, At(0.16f + 1.15f * k * k + 0.05f * (float)random.NextDouble()), 420f + 1100f * (float)random.NextDouble(), 0.016f + 0.03f * (float)random.NextDouble(), 0.24f * (1f - 0.8f * k));
            }

            for (int i = 0; i < 9; i++)
            {
                AddBell(samples, At(0.10f + 0.085f * i), 622.25f * Mathf.Pow(2f, Steps[(i * 3 + 2) % Steps.Length] / 12f), 0.22f, 0.085f, 0.7f);
            }

            return samples;
        }

        /// <summary>Un golpecito de metal: cuatro parciales que se apagan enseguida.</summary>
        private static void AddClick(float[] samples, int start, float pitch, float gain, float decay)
        {
            float[] ratios = { 1650f, 2483f, 3917f, 5571f }, amplitudes = { 1f, 0.7f, 0.5f, 0.3f };
            int count = Mathf.Min(samples.Length - start, At(decay * 7f));
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / Rate, sum = 0f;
                for (int p = 0; p < ratios.Length; p++)
                {
                    sum += amplitudes[p] * Mathf.Sin(2f * Mathf.PI * ratios[p] * pitch * t + p) * Mathf.Exp(-t * (1f + 0.5f * p) / decay);
                }

                samples[start + i] += 0.5f * gain * sum * (1f - Mathf.Exp(-t * 6000f));
            }
        }

        /// <summary>Una burbuja: un tono corto que sube.</summary>
        private static void AddBubble(float[] samples, int start, float frequency, float seconds, float gain)
        {
            int count = Mathf.Min(samples.Length - start, At(seconds));
            float phase = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / At(seconds);
                phase += 2f * Mathf.PI * frequency * (1f + 1.3f * t * t) / Rate;
                samples[start + i] += gain * Mathf.Sin(phase) * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Sqrt(t)), 1.5f);
            }
        }

        /// <summary>Ruido por un filtro que va de un tono a otro; con <paramref name="flutter"/>, a golpes de tantos por segundo, cada vez más seguidos.</summary>
        private static void AddWind(float[] samples, int start, float seconds, float fromHz, float toHz, float gain, float flutter)
        {
            int count = Mathf.Min(samples.Length - start, At(seconds));
            uint state = 77431u;
            float low = 0f, lower = 0f, beat = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / count;
                float k = 1f - Mathf.Exp(-2f * Mathf.PI * Mathf.Lerp(fromHz, toHz, t) / Rate);
                state = state * 1664525u + 1013904223u;
                low += (((state >> 9) / 4194304f) - 1f - low) * k;
                lower += (low - lower) * k;
                beat += 2f * Mathf.PI * flutter * (1f + 0.7f * t) / Rate;
                float pulse = flutter > 0f ? 0.35f + 0.65f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin(beat), 2f) : 1f;
                float envelope = fromHz < toHz ? Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Pow(t, 0.8f)), 1.3f) : Mathf.Pow(1f - t, 2f) * (1f - Mathf.Exp(-t * 400f));
                samples[start + i] += gain * lower * envelope * pulse;
            }
        }
    }
}
