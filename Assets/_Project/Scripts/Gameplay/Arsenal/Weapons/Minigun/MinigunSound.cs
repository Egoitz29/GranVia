using System;
using UnityEngine;
using Random = System.Random;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La minigun, hecha por código: el motor eléctrico de los cañones (un zumbido que sube de tono al coger velocidad,
    /// con el traqueteo del mecanismo) y cada disparo, seco y corto para que la ráfaga se oiga como un rugido.
    /// </summary>
    internal sealed class MinigunSound
    {
        private const int Rate = WeaponSounds.Rate;

        private readonly AudioSource _motor;
        private readonly AudioSource _shots;
        private readonly AudioClip _shot;
        private float _volume;

        public MinigunSound(GameObject host)
        {
            _motor = Source(host, MotorClip());
            _shots = Source(host, null);
            _shot = ShotClip();
        }

        public void Shot()
        {
            _shots.pitch = 1f + UnityEngine.Random.Range(-0.05f, 0.05f);
            _shots.PlayOneShot(_shot, 0.32f);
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
            _motor.volume = _volume * Mathf.Lerp(0.05f, 0.26f, Mathf.Sqrt(spin));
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
                float rattle = WeaponSounds.Low(ref a, noise, 1800f) * Mathf.Exp(-Mathf.Repeat(t * 54f, 1f) * 9f) * 1.4f;
                float air = WeaponSounds.Low(ref b, noise, 3000f) * 0.25f;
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
            float body = 0f, room = 0f;
            return WeaponSounds.Make("Minigun: disparo", 0.2f, t =>
            {
                float noise = WeaponSounds.Noise(random);
                float crack = noise * Mathf.Exp(-t * 500f) * 1.2f;
                float blast = WeaponSounds.Low(ref body, noise, 3000f) * Mathf.Exp(-t * 85f) * 2.2f;
                float low = Mathf.Sin(2f * Mathf.PI * (150f * t - 120f * t * t)) * Mathf.Exp(-t * 45f) * 1f;
                float echo = WeaponSounds.Low(ref room, noise, 800f) * 0.5f * Mathf.Exp(-t * 14f) * Mathf.Clamp01(t * 40f);
                return (float)Math.Tanh(1.7f * (crack + blast + low) + echo);
            });
        }
    }
}
