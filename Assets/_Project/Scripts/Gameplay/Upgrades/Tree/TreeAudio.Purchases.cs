using System;
using System.Threading.Tasks;
using UnityEngine;

namespace GranVia.Gameplay.Upgrades.Tree
{
    /// <summary>
    /// Los sonidos de comprar y desbloquear en el árbol. Son una familia: las mismas piezas (un golpe de hueso, una campana suave y un soplo de tinta),
    /// en la misma sala y siempre en la pentatónica de Mi bemol menor, como los del menú de prestigio; así, suene lo que suene encima de lo anterior,
    /// no desafina. Cuanto más importa lo que pasa, más grave y más largo:
    ///  - subir un nivel: hueso y campana, una nota más arriba con cada compra seguida; manteniendo pulsado, lo mismo en corto,
    ///  - conseguir una mejora nueva: además, debajo, una campana grave y la tinta que traga,
    ///  - llenarla: un cierre de dos golpes y el acorde que termina la escala,
    ///  - piedra angular: campanas de iglesia, retumbo y destellos que suben,
    ///  - lo que se descubre: la tinta que corre por la línea y, al llegar, una nota por mejora; un «?» es solo una gota oscura,
    ///  - no llega: el mismo hueso, sordo y hacia abajo.
    /// Se calculan en otro hilo, una vez para todas las escenas.
    /// </summary>
    internal sealed partial class TreeAudio
    {
        private const int Scale = 10;
        private const int HoverClip = 0, ErrorClip = 1, FlowClip = 2, HintClip = 3, NewClip = 4, FullClip = 5, KeystoneClip = 6, FoundClip = 7;
        private const int MostFound = 3; // Con más de tres a la vez, suena como con tres.
        private const int BuyClip = FoundClip + MostFound, RaiseClip = BuyClip + Scale, FamilyCount = RaiseClip + Scale;

        private const float FlatE4 = 311.13f;

        private static Task<float[][]> _familyTask;

        /// <summary>Empieza a calcularlos, en otro hilo.</summary>
        private static Task<float[][]> ComputeFamily() => _familyTask ??= Task.Run(FamilySamples);

        // ------------------------------------------------------------ Síntesis

        private static float[][] FamilySamples()
        {
            var sounds = new float[FamilyCount][];
            sounds[HoverClip] = Room(TickSound(), 0f);
            sounds[ErrorClip] = Room(ErrorSound(), 0.12f);
            sounds[FlowClip] = Room(FlowSound(), 0.10f);
            sounds[HintClip] = Room(HintSound(), 0.30f);
            sounds[NewClip] = Room(NewSound(), 0.22f);
            sounds[FullClip] = Room(FullSound(), 0.28f);
            sounds[KeystoneClip] = Room(KeystoneSound(), 0.26f);
            for (int i = 0; i < MostFound; i++)
            {
                sounds[FoundClip + i] = Room(FoundSound(i + 1), 0.34f);
            }

            for (int i = 0; i < Scale; i++)
            {
                float note = FlatE4 * Mathf.Pow(2f, Steps[i] / 12f);
                sounds[BuyClip + i] = Room(BuySound(note), 0.22f);
                sounds[RaiseClip + i] = Room(RaiseSound(note), 0.10f);
            }

            for (int i = 0; i < FamilyCount; i++)
            {
                if (i != FlowClip) // La tinta se corta de golpe, a propósito: ahí suena lo que se descubre.
                {
                    FadeOut(sounds[i]);
                }

                Normalize(sounds[i], 0.9f);
            }

            return sounds;
        }

        private static float[] BuySound(float note)
        {
            float[] samples = new float[At(1.7f)];
            AddBone(samples, 0, 1f, 0.55f);
            AddThump(samples, 0, 135f, 77.78f, 0.17f, 0.55f);
            AddWind(samples, At(0.008f), 0.20f, 2600f, 600f, 0.45f, 0f);
            AddChime(samples, At(0.004f), note, 0.50f, 0.8f, 1f);
            return samples;
        }

        /// <summary>Manteniendo pulsado llegan hasta veinte por segundo: sin golpe grave ni cola, para que no se amontonen.</summary>
        private static float[] RaiseSound(float note)
        {
            float[] samples = new float[At(0.45f)];
            AddBone(samples, 0, 1.12f, 0.50f);
            AddChime(samples, At(0.003f), note, 0.11f, 0.8f, 0.7f);
            return samples;
        }

        /// <summary>Lo que se añade por debajo de la compra cuando la mejora es nueva.</summary>
        private static float[] NewSound()
        {
            float[] samples = new float[At(2.2f)];
            AddThump(samples, 0, 120f, 38.89f, 0.45f, 0.9f);
            AddChime(samples, At(0.010f), 0.5f * FlatE4, 0.75f, 0.70f, 0.8f);
            AddChime(samples, At(0.030f), 233.08f, 0.60f, 0.35f, 0.8f); // Si bemol.
            for (int i = 0; i < 5; i++)
            {
                AddBubble(samples, At(0.05f + 0.055f * i), 190f + 55f * i, 0.075f - 0.008f * i, 0.26f - 0.03f * i);
            }

            return samples;
        }

        private static float[] FullSound()
        {
            float[] samples = new float[At(2.8f)];
            AddBone(samples, 0, 0.90f, 0.55f);
            AddBone(samples, At(0.070f), 0.72f, 0.80f);
            AddThump(samples, At(0.070f), 130f, 58.27f, 0.30f, 0.8f);
            AddWind(samples, At(0.070f), 0.30f, 2600f, 500f, 0.5f, 0f);
            int[] chord = { 0, 7, 12, 15, 19 };
            for (int i = 0; i < chord.Length; i++)
            {
                AddChime(samples, At(0.074f + 0.042f * i), FlatE4 * Mathf.Pow(2f, chord[i] / 12f), 0.80f, 0.62f - 0.08f * i, 1f);
            }

            return samples;
        }

        private static float[] KeystoneSound()
        {
            float[] samples = new float[At(4.8f)];
            AddBone(samples, 0, 0.62f, 0.9f);
            AddNoise(samples, 0, 0.03f, 0.45f, 11);
            AddThump(samples, 0, 100f, 38.89f, 1.0f, 1.2f);
            AddWind(samples, 0, 0.9f, 3200f, 200f, 0.9f, 0f);
            AddBell(samples, At(0.004f), 77.78f, 2.5f, 0.75f, 0.8f); // Mi bemol 2, su quinta y su octava.
            AddBell(samples, At(0.012f), 116.54f, 2.1f, 0.40f, 0.9f);
            AddBell(samples, At(0.020f), 155.56f, 1.8f, 0.50f, 0.9f);
            int[] climb = { 3, 7, 12, 15, 19, 24 };
            for (int i = 0; i < climb.Length; i++)
            {
                AddChime(samples, At(0.16f + 0.075f * i), FlatE4 * Mathf.Pow(2f, climb[i] / 12f), 0.70f, 0.26f - 0.025f * i, 1f);
            }

            return samples;
        }

        private static float[] FoundSound(int nodes)
        {
            float[] samples = new float[At(1.5f)];
            int[] notes = { 7, 12, 15, 19 }; // Si bemol, Mi bemol, Sol bemol y Si bemol.
            for (int i = 0; i <= nodes; i++)
            {
                AddChime(samples, At(0.065f * i), 2f * FlatE4 * Mathf.Pow(2f, notes[i] / 12f), 0.42f, 0.5f - 0.06f * i, 0.6f);
            }

            AddWind(samples, 0, 0.25f, 5200f, 1500f, 0.35f, 0f);
            return samples;
        }

        private static float[] HintSound()
        {
            float[] samples = new float[At(0.9f)];
            AddBubble(samples, 0, 205f, 0.085f, 0.7f);
            AddChime(samples, At(0.050f), 233.08f, 0.22f, 0.45f, 0.3f);
            return samples;
        }

        /// <summary>La tinta corre por la línea: crece y se corta justo cuando se descubre el nodo, <see cref="UpgradeTreeMenu"/>.FlowDuration después.</summary>
        private static float[] FlowSound()
        {
            float[] samples = new float[At(0.42f)];
            AddWind(samples, 0, 0.42f, 2600f, 260f, 1.2f, 0f);
            Array.Reverse(samples);
            for (int i = 0; i < 7; i++)
            {
                AddBubble(samples, At(0.02f + 0.052f * i), 230f + 48f * i, 0.05f, 0.05f + 0.014f * i);
            }

            return samples;
        }

        private static float[] ErrorSound()
        {
            float[] samples = new float[At(0.50f)];
            AddBone(samples, 0, 0.62f, 0.55f);
            AddChime(samples, 0, 185.00f, 0.075f, 0.6f, 0.2f); // De Sol bemol a Mi bemol.
            AddThump(samples, 0, 120f, 77.78f, 0.10f, 0.5f);
            AddBone(samples, At(0.095f), 0.50f, 0.65f);
            AddChime(samples, At(0.095f), 155.56f, 0.10f, 0.7f, 0.2f);
            AddThump(samples, At(0.095f), 105f, 58.27f, 0.16f, 0.8f);
            return samples;
        }

        private static float[] TickSound()
        {
            float[] samples = new float[At(0.07f)];
            AddBone(samples, 0, 1.9f, 0.5f);
            AddChime(samples, 0, 1864.66f, 0.016f, 0.5f, 0f);
            return samples;
        }

        /// <summary>Golpe de hueso: el clic de metal del dial, mucho más grave y apagado.</summary>
        private static void AddBone(float[] samples, int start, float pitch, float gain) => AddClick(samples, start, 0.40f * pitch, gain, 0.012f);

        /// <summary>Campana suave. Solo armónicos afinados: con la tercera menor de una campana de iglesia, media escala se salía del tono.</summary>
        private static void AddChime(float[] samples, int start, float note, float decay, float gain, float brightness)
        {
            float[] ratios = { 0.5f, 0.9988f, 1.0012f, 2.002f, 3.006f, 4.02f, 6.05f };
            float[] amplitudes = { 0.22f, 0.5f, 0.5f, 0.34f, 0.15f * brightness, 0.11f * brightness, 0.05f * brightness };
            float[] decays = { 1.1f, 1f, 1f, 0.55f, 0.34f, 0.20f, 0.09f };
            decay *= Mathf.Pow(FlatE4 / note, 0.35f); // Las agudas se apagan antes.
            for (int p = 0; p < ratios.Length; p++)
            {
                float omega = 2f * Mathf.PI * note * ratios[p] / Rate, life = decay * decays[p];
                int count = Mathf.Min(samples.Length - start, At(life * 8f));
                float stepCos = Mathf.Cos(omega), stepSin = Mathf.Sin(omega), sin = 0f, cos = gain * amplitudes[p];
                float fall = Mathf.Exp(-1f / (life * Rate)), attack = Mathf.Exp(-900f / Rate), missing = 1f;
                for (int i = 0; i < count; i++)
                {
                    samples[start + i] += sin * (1f - missing);
                    missing = missing > 1e-6f ? missing * attack : 0f;
                    float next = (sin * stepCos + cos * stepSin) * fall;
                    cos = (cos * stepCos - sin * stepSin) * fall;
                    sin = next;
                }
            }
        }

        /// <summary>Apaga poco a poco el último 40 %, para que la cola no se corte.</summary>
        private static void FadeOut(float[] stereo)
        {
            int frames = stereo.Length / 2, from = (int)(0.6f * frames);
            for (int i = from; i < frames; i++)
            {
                float left = 1f - (float)(i - from) / (frames - from), gain = left * left * (3f - 2f * left);
                stereo[2 * i] *= gain;
                stereo[2 * i + 1] *= gain;
            }
        }

        /// <summary>Lo pasa a estéreo con la cola de una cripta pequeña: cuatro ecos que se mezclan entre sí y pierden los agudos.</summary>
        private static float[] Room(float[] dry, float wet)
        {
            var lines = new[] { new float[1187], new float[1511], new float[1867], new float[2243] };
            var low = new float[4];
            float damping = 1f - Mathf.Exp(-2f * Mathf.PI * 3200f / Rate);
            float[] stereo = new float[2 * dry.Length];
            for (int i = 0; i < dry.Length; i++)
            {
                float sum = 0f;
                for (int k = 0; k < 4; k++)
                {
                    low[k] += damping * (lines[k][i % lines[k].Length] - low[k]);
                    sum += 0.5f * low[k];
                }

                for (int k = 0; k < 4; k++)
                {
                    lines[k][i % lines[k].Length] = dry[i] + 0.78f * (low[k] - sum);
                }

                stereo[2 * i] = dry[i] + wet * (low[0] - low[1] + low[2] - low[3]);
                stereo[2 * i + 1] = dry[i] + wet * (low[0] + low[1] - low[2] - low[3]);
            }

            return stereo;
        }
    }
}
