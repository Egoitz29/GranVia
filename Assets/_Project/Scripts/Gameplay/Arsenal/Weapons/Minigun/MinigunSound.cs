using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La minigun, hecha por código: el motor eléctrico de los cañones (un zumbido que sube de tono al coger velocidad,
    /// con el traqueteo del mecanismo) y, encima, cada disparo (grabado), seco y corto para que la ráfaga se oiga como un rugido.
    /// </summary>
    internal sealed class MinigunSound
    {
        private const int Rate = WeaponSounds.Rate;

        private const int ShotVariants = 6;

        /// <summary>Algo más agudos que la grabación: más secos y crudos, a juego con la pistola y el subfusil.</summary>
        private const float ShotPitch = 1.14f;

        private readonly AudioSource _motor;
        private readonly AudioSource _shots;
        private readonly AudioClip[] _shotClips;
        private int _lastShot = -1;
        private float _volume;

        public MinigunSound(GameObject host)
        {
            _motor = Source(host, MotorClip());
            _shots = Source(host, null);

            // Tiros distintos sacados de una misma ráfaga grabada; si faltaran, el sintético de antes.
            var clips = new List<AudioClip>();
            for (int i = 1; i <= ShotVariants; i++)
            {
                AudioClip clip = WeaponSounds.Recorded($"Arsenal/Minigun/MinigunShot{i}");
                if (clip != null)
                {
                    clips.Add(clip);
                }
            }

            if (clips.Count == 0)
            {
                clips.Add(ShotClip());
            }

            _shotClips = clips.ToArray();
        }

        /// <summary>Un tiro, por encima del motor. Nunca el mismo dos veces seguidas: a esta cadencia, repetido, sonaría a nota.</summary>
        public void Shot()
        {
            int pick = UnityEngine.Random.Range(0, _shotClips.Length);
            if (pick == _lastShot)
            {
                pick = (pick + 1) % _shotClips.Length;
            }

            _lastShot = pick;
            _shots.pitch = ShotPitch + UnityEngine.Random.Range(-0.05f, 0.05f);
            _shots.PlayOneShot(_shotClips[pick], 0.28f * UnityEngine.Random.Range(0.88f, 1.06f));
        }

        /// <param name="inHand">En la mano.</param>
        /// <param name="spin">0 parados, 1 a toda velocidad.</param>
        /// <param name="firing">0..1: disparando.</param>
        public void Tick(bool inHand, float spin, float firing, float deltaTime)
        {
            _volume = Mathf.MoveTowards(_volume, inHand && spin > 0.01f ? 1f : 0f, deltaTime * 8f);
            bool on = _volume > 0f;
            if (on && !_motor.isPlaying)
            {
                _motor.Play();
            }
            else if (!on && _motor.isPlaying)
            {
                _motor.Stop();
            }

            if (!on)
            {
                return;
            }

            _motor.pitch = Mathf.Lerp(0.35f, 1.25f, spin) * (1f - 0.06f * firing);
            _motor.volume = _volume * Mathf.Lerp(0.04f, 0.18f, Mathf.Sqrt(spin)) * (1f - 0.45f * firing); // Disparando se aparta: mandan los tiros.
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

        /// <summary>Un segundo sin costura: el zumbido del motor, sus armónicos y el traqueteo de los seis cañones.</summary>
        private static AudioClip MotorClip()
        {
            const int fade = Rate / 20;
            var random = new Random(31);
            float a = 0f, b = 0f;
            var raw = new float[Rate + fade];
            for (int i = 0; i < raw.Length; i++)
            {
                float t = (float)i / Rate;
                float hum = Mathf.Sin(2f * Mathf.PI * 220f * t) * 0.5f + Mathf.Sin(2f * Mathf.PI * 440f * t) * 0.25f + Mathf.Sin(2f * Mathf.PI * 1320f * t) * 0.08f;
                float noise = WeaponSounds.Noise(random);
                float rattle = WeaponSounds.Low(ref a, noise, 1500f) * Mathf.Exp(-Mathf.Repeat(t * 54f, 1f) * 12f) * 1.2f;
                float air = WeaponSounds.Low(ref b, noise, 1600f) * 0.07f; // Apenas un soplo: más fuerte sonaba a aspiradora.
                raw[i] = (float)Math.Tanh(1.4f * (hum + rattle + air));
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

            AudioClip clip = AudioClip.Create("Minigun: motor", Rate, 1, Rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        /// <summary>Un disparo corto: chasquido, golpe grave y poca cola (se pisan unos a otros).</summary>
        private static AudioClip ShotClip()
        {
            var random = new Random(32);
            float body = 0f, room = 0f, deep = 0f;
            return WeaponSounds.Make("Minigun: disparo", 0.2f, t =>
            {
                float noise = WeaponSounds.Noise(random);
                float crack = noise * Mathf.Exp(-t * 500f) * 1.2f;
                float blast = WeaponSounds.Low(ref body, noise, 3000f) * Mathf.Exp(-t * 85f) * 2.2f;
                float low = WeaponSounds.Low(ref deep, noise, 220f) * Mathf.Exp(-t * 45f) * 8f; // Ruido grave, sin tono: en ráfaga sonaría a nota.
                float echo = WeaponSounds.Low(ref room, noise, 800f) * 0.5f * Mathf.Exp(-t * 14f) * Mathf.Clamp01(t * 40f);
                return (float)Math.Tanh(1.7f * (crack + blast + low) + echo);
            });
        }
    }
}
