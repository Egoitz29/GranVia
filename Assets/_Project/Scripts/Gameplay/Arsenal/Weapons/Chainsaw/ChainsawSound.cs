using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Lo que suena la motosierra. El motor son tres bucles (ralentí, medio gas y a fondo) que se funden según las vueltas, para
    /// que ninguno tenga que estirarse mucho de tono; encima, la cadena y el mordisco. Los tirones de la cuerda, la calada y los
    /// cortes suenan sueltos. Los sonidos los escribe Tools/Sonido/motosierra.js.
    /// </summary>
    internal sealed class ChainsawSound
    {
        private const string Folder = "Arsenal/Chainsaw/Chainsaw";

        /// <summary>Explosiones por segundo con las que está hecho cada bucle (HZ en motosierra.js).</summary>
        private const float IdleHz = 42f;
        private const float MidHz = 80f;
        private const float FullHz = 142f;

        /// <summary>Explosiones por segundo del motor al ralentí y a todo gas.</summary>
        private const float LowestHz = 41f;
        private const float HighestHz = 150f;

        private const float IdleVolume = 0.45f;
        private const float FullVolume = 0.62f;
        private const float ChainVolume = 0.36f;
        private const float BiteVolume = 0.3f;
        private const float CutVolume = 0.38f;

        /// <summary>Segundos entre dos cortes: con «Sin frenos» caen muchos seguidos y no hace falta oírlos todos.</summary>
        private const float CutGap = 0.07f;

        private readonly AudioSource _idle;
        private readonly AudioSource _mid;
        private readonly AudioSource _full;
        private readonly AudioSource _chain;
        private readonly AudioSource _biting;
        private readonly AudioSource _shots;
        private readonly AudioSource _cutSource; // Aparte: su tono no tuerce el de los tirones.
        private readonly AudioClip[] _pulls;
        private readonly AudioClip[] _cuts;
        private readonly AudioClip _stall;
        private float _volume;
        private float _load;
        private float _cutTime = -1f;
        private int _lastPull;
        private int _lastCut;

        public ChainsawSound(GameObject host)
        {
            _idle = Source(host, "Idle");
            _mid = Source(host, "Mid");
            _full = Source(host, "Full");
            _chain = Source(host, "Chain");
            _biting = Source(host, "Bite");
            _shots = Source(host, null);
            _cutSource = Source(host, null);
            _pulls = new[] { WeaponSounds.Recorded(Folder + "Pull1"), WeaponSounds.Recorded(Folder + "Pull2") };
            _cuts = new AudioClip[4];
            for (int i = 0; i < _cuts.Length; i++)
            {
                _cuts[i] = WeaponSounds.Recorded(Folder + "Cut" + (i + 1));
            }

            _stall = WeaponSounds.Recorded(Folder + "Stall");
        }

        public void Pull(bool catches)
        {
            _shots.pitch = catches ? 1.06f : 0.95f;
            _shots.PlayOneShot(WeaponSounds.Another(_pulls, ref _lastPull), 0.36f);
        }

        public void Stall()
        {
            _shots.pitch = 1f;
            _shots.PlayOneShot(_stall, 0.75f);
        }

        /// <summary>La cadena entra en alguien: desgarro, hueso y salpicadura. Muy seguidos, más bajos.</summary>
        public void Cut()
        {
            float since = Time.time - _cutTime;
            if (_cutTime >= 0f && since < CutGap)
            {
                return;
            }

            float volume = _cutTime < 0f || since > 0.2f ? CutVolume : CutVolume * 0.65f;
            _cutTime = Time.time;
            _cutSource.pitch = Random.Range(0.93f, 1.07f);
            _cutSource.PlayOneShot(WeaponSounds.Another(_cuts, ref _lastCut), volume * Random.Range(0.88f, 1.08f));
        }

        /// <param name="running">En la mano y en marcha.</param>
        /// <param name="throttle">0 ralentí, 1 a todo gas.</param>
        /// <param name="bite">0..1: mordiendo carne, el motor se ahoga.</param>
        /// <param name="heat">0..1: a punto de calarse empieza a fallar.</param>
        public void Tick(bool running, float throttle, float bite, float heat, float deltaTime)
        {
            _volume = Mathf.MoveTowards(_volume, running ? 1f : 0f, deltaTime * 6f);
            _load = Mathf.MoveTowards(_load, bite, deltaTime * 25f); // Un motor no cambia de vueltas de golpe.
            bool on = _volume > 0f;
            Switch(_idle, on);
            Switch(_mid, on);
            Switch(_full, on);
            Switch(_chain, on);
            Switch(_biting, on);
            if (!on)
            {
                return;
            }

            float time = Time.unscaledTime;
            float wobble = (Mathf.PerlinNoise(time * 5f, 0.5f) - 0.5f) * Mathf.Lerp(0.16f, 0.05f, throttle);
            float choke = Mathf.InverseLerp(0.75f, 1f, heat) * throttle * (Mathf.PerlinNoise(time * 14f, 3.1f) > 0.55f ? 0.3f : 0f);
            float hz = Mathf.Lerp(LowestHz, HighestHz, Mathf.Pow(throttle, 0.85f)) * (1f - 0.24f * _load - choke) * (1f + wobble);

            // Los tres giran siempre a las mismas vueltas; solo cambia cuánto se oye cada uno.
            float toMid = Mathf.Clamp01(Mathf.Log(hz / IdleHz) / Mathf.Log(MidHz / IdleHz)) * Mathf.PI * 0.5f;
            float toFull = Mathf.Clamp01(Mathf.Log(hz / MidHz) / Mathf.Log(FullHz / MidHz)) * Mathf.PI * 0.5f;
            float engine = _volume * Mathf.Lerp(IdleVolume, FullVolume, throttle);
            Set(_idle, hz / IdleHz, engine * Mathf.Cos(toMid));
            Set(_mid, hz / MidHz, engine * 0.82f * Mathf.Sin(toMid) * Mathf.Cos(toFull)); // Igualados: cuanto más gas, más apretado está el bucle.
            Set(_full, hz / FullHz, engine * 0.55f * Mathf.Sin(toFull));
            Set(_chain, Mathf.Lerp(0.45f, 1.1f, throttle) * (1f - 0.2f * _load), _volume * throttle * throttle * ChainVolume);
            Set(_biting, Mathf.Lerp(0.8f, 1.1f, throttle), _volume * _load * BiteVolume);
        }

        private static void Set(AudioSource source, float pitch, float volume)
        {
            source.pitch = pitch;
            source.volume = volume;
        }

        private static void Switch(AudioSource source, bool on)
        {
            if (on && !source.isPlaying && source.clip != null)
            {
                source.Play();
            }
            else if (!on && source.isPlaying)
            {
                source.Stop();
            }
        }

        private static AudioSource Source(GameObject host, string loop)
        {
            var source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.priority = 16;
            source.clip = loop != null ? WeaponSounds.Recorded(Folder + loop) : null;
            source.loop = loop != null;
            return source;
        }
    }
}
