using System;
using UnityEngine;
using Random = System.Random;

namespace GranVia.Gameplay
{
    /// <summary>Sonidos de las armas, hechos por código (sin archivos).</summary>
    internal sealed class WeaponSounds
    {
        internal const int Rate = 44100;

        /// <summary>Voces solo para impactos y casquillos: como mucho estos suenan a la vez, y su tono no tuerce el de los disparos.</summary>
        private const int HitVoices = 5;

        /// <summary>Segundos entre dos impactos (o dos casquillos): con la minigun no hace falta oírlos todos.</summary>
        private const float HitGap = 0.05f;
        private const float CasingGap = 0.11f;

        private readonly AudioSource[] _hitVoices = new AudioSource[HitVoices];
        private readonly AudioClip[] _stoneHits;
        private readonly AudioClip[] _bodyHits;
        private readonly AudioClip _ricochet;
        private readonly AudioClip _casingDrop;
        private int _nextVoice;
        private float _nextHit;
        private float _nextCasing;

        /// <summary>Los de la partida, para quien sabe dónde pega la bala (<see cref="WeaponEffects.StoneHit"/>).</summary>
        internal static WeaponSounds Current { get; private set; }

        private readonly AudioSource _source;
        private readonly AudioClip _pistol;
        private readonly AudioClip _smg;
        private readonly AudioClip _explosion;
        private readonly AudioClip _swing;
        private readonly AudioClip _cut;
        private readonly AudioClip _empty;
        private readonly AudioClip _magOut;
        private readonly AudioClip _magIn;
        private readonly AudioClip _pin;
        private readonly AudioClip _bounce;
        private readonly AudioClip _boltBack;
        private readonly AudioClip _boltHome;
        private readonly AudioClip _slap;
        private readonly AudioClip _scytheGrab;
        private readonly AudioClip _knifeDraw;
        private readonly AudioClip _knifeToss;
        private readonly AudioClip _knifeCatch;
        private readonly AudioClip _knifeSwish;
        private readonly AudioClip _knifeStab;
        private readonly AudioClip _knifeClink;
        private readonly AudioClip _launcher;
        private readonly AudioClip _cylinder;
        private readonly AudioClip _plagueShot;
        private readonly AudioClip _plagueHop;
        private readonly AudioClip _plagueDraw;

        public WeaponSounds(GameObject host)
        {
            _source = host.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            _source.priority = 16;
            for (int i = 0; i < HitVoices; i++)
            {
                _hitVoices[i] = host.AddComponent<AudioSource>();
                _hitVoices[i].playOnAwake = false;
                _hitVoices[i].spatialBlend = 0f;
                _hitVoices[i].priority = 96; // Si faltan voces, caen antes que los disparos.
            }

            Current = this;
            _stoneHits = new[] { StoneHitClip(1, 150f, 1900f), StoneHitClip(2, 185f, 2500f), StoneHitClip(3, 125f, 1500f) };
            _bodyHits = new[] { BodyHitClip(1, 96f, 520f), BodyHitClip(2, 118f, 680f), BodyHitClip(3, 82f, 430f) };
            _ricochet = RicochetClip();
            _casingDrop = Clicks("Casquillo en el suelo", 0.4f, (0f, 5200f, 0.6f), (0.075f, 5900f, 0.35f), (0.125f, 5500f, 0.2f));

            _pistol = Shot("Pistola", 0.55f, 46f, 190f, 1f, 1);
            _smg = Shot("Metralleta", 0.32f, 70f, 230f, 0.7f, 2);
            _explosion = Explosion();
            _swing = Swing();
            _cut = Cut();
            _empty = Clicks("Vacía", 0.08f, (0f, 2600f, 0.6f));
            _magOut = Clicks("Cargador fuera", 0.22f, (0f, 1500f, 0.7f), (0.05f, 900f, 0.5f));
            _magIn = Clicks("Cargador dentro", 0.34f, (0f, 1100f, 0.9f), (0.16f, 2100f, 0.7f), (0.21f, 1600f, 0.8f));
            // Empieza a la vez que el lanzamiento (GrenadeThrow): la anilla sale a 0,2 s y la palanca salta al soltarla.
            _pin = Clicks("Anilla", 0.75f, (0.19f, 4100f, 0.4f), (0.21f, 5300f, 0.5f), (0.435f, 6200f, 0.22f), (0.455f, 3700f, 0.18f));
            _bounce = Clicks("Rebote", 0.16f, (0f, 620f, 0.9f), (0.004f, 1480f, 0.4f));
            _boltBack = Clicks("Palanca atrás", 0.2f, (0f, 1250f, 0.5f), (0.07f, 760f, 0.6f));
            _boltHome = Clicks("Palanca suelta", 0.3f, (0f, 1750f, 1f), (0.006f, 880f, 0.9f), (0.05f, 2300f, 0.35f));
            _slap = Clicks("Palmada", 0.24f, (0f, 360f, 1f), (0.003f, 980f, 0.55f), (0.011f, 2450f, 0.3f), (0.022f, 1700f, 0.2f));
            _scytheGrab = ScytheGrabClip();
            _knifeDraw = KnifeDrawClip();
            _knifeToss = KnifeTossClip();
            _knifeCatch = KnifeCatchClip();
            _knifeSwish = KnifeSwishClip();
            _knifeStab = KnifeStabClip();
            _knifeClink = Clicks("Cuchillo en piedra", 0.3f, (0f, 3900f, 0.8f), (0.004f, 2650f, 0.6f), (0.012f, 5200f, 0.3f));
            _launcher = Shot("Lanzagranadas", 0.75f, 16f, 70f, 1.3f, 3); // Un golpe grave y hueco, más que un estampido.
            _cylinder = Clicks("Tambor", 0.18f, (0f, 1900f, 0.8f), (0.012f, 1150f, 0.6f));
            _plagueShot = PlagueZap("Rayo de la plaga", 0.6f, 7f, 74f, 41);
            _plagueHop = PlagueZap("Salto de la plaga", 0.2f, 20f, 165f, 43);
            _plagueDraw = PlagueDrawClip();
        }

        public void Shoot(bool automatic)
        {
            Play(automatic ? _smg : _pistol, (automatic ? 0.34f : 0.5f) * UnityEngine.Random.Range(0.92f, 1.06f), 0.06f);
            if (Time.time >= _nextCasing)
            {
                _nextCasing = Time.time + CasingGap;
                PlayHit(_casingDrop, UnityEngine.Random.Range(0.05f, 0.09f), 0.12f, UnityEngine.Random.Range(0.42f, 0.55f)); // Lo que tarda en caer.
            }
        }

        /// <summary>Una bala en piedra o asfalto: un chasquido seco, distinto cada vez; de vez en cuando rebota y silba.</summary>
        public void StoneImpact(float distance)
        {
            if (Time.time < _nextHit)
            {
                return;
            }

            _nextHit = Time.time + HitGap;
            float near = Mathf.Clamp(1.1f - distance / 45f, 0.12f, 1f);
            bool whine = UnityEngine.Random.value < 0.1f;
            AudioClip clip = whine ? _ricochet : _stoneHits[UnityEngine.Random.Range(0, _stoneHits.Length)];
            PlayHit(clip, (whine ? 0.16f : 0.26f) * near * UnityEngine.Random.Range(0.8f, 1.1f), 0.14f, distance / 340f); // El sonido tarda en llegar.
        }

        public void Launch() => Play(_launcher, 0.62f, 0.05f);

        /// <summary>El tambor del lanzagranadas encaja en una recámara (al recargar).</summary>
        public void CylinderClick() => Play(_cylinder, 0.4f, 0.06f);

        public void Explode(float distance) => Play(_explosion, Mathf.Clamp(1.15f - distance / 70f, 0.15f, 1f), 0.08f);

        public void SwingBlade() => Play(_swing, 0.4f, 0.1f);

        /// <summary>La guadaña entra barriendo al sacarla: el silbido del tajo, más bajo.</summary>
        public void ScytheDraw() => Play(_swing, 0.2f, 0.05f);

        /// <summary>La mano de hueso agarra el mástil.</summary>
        public void ScytheGrab() => Play(_scytheGrab, 0.34f, 0.05f);

        public void CutBody() => Play(_cut, 0.35f, 0.12f);

        public void Empty() => Play(_empty, 0.3f, 0.02f);

        public void MagazineOut() => Play(_magOut, 0.35f, 0.04f);

        public void MagazineIn() => Play(_magIn, 0.4f, 0.04f);

        public void BoltBack() => Play(_boltBack, 0.35f, 0.04f);

        public void BoltHome() => Play(_boltHome, 0.45f, 0.04f);

        /// <summary>La mano de hueso le da una palmada al acero.</summary>
        public void Slap() => Play(_slap, 0.42f, 0.07f);

        public void Pin() => Play(_pin, 0.25f, 0.03f);

        public void Bounce(float strength) => Play(_bounce, 0.35f * Mathf.Clamp01(strength), 0.15f);

        /// <summary>El cuchillo sale de la funda: un roce metálico corto.</summary>
        public void KnifeDraw() => Play(_knifeDraw, 0.26f, 0.05f);

        /// <summary>Lanzado, da media vuelta en el aire.</summary>
        public void KnifeToss() => Play(_knifeToss, 0.16f, 0.06f);

        /// <summary>Los dedos lo cogen al vuelo: el mango en la palma y la hoja que tintinea.</summary>
        public void KnifeCatch() => Play(_knifeCatch, 0.38f, 0.05f);

        public void KnifeSwish() => Play(_knifeSwish, 0.32f, 0.12f);

        /// <summary>La hoja entra en carne: más fuerte la que mata que las que se ensañan con el cuerpo.</summary>
        public void KnifeFlesh(bool kill) => Play(_knifeStab, kill ? 0.55f : 0.38f, 0.14f);

        public void KnifeClink() => Play(_knifeClink, 0.35f, 0.08f);

        /// <summary>El báculo de la plaga suelta el rayo.</summary>
        public void PlagueShot() => Play(_plagueShot, 0.5f, 0.05f);

        /// <summary>El rayo salta de uno a otro: cada salto, un poco más agudo; de lejos, más bajo.</summary>
        public void PlagueHop(int hop, float distance)
        {
            _source.pitch = Mathf.Min(1f + hop * 0.055f, 1.9f) + UnityEngine.Random.Range(-0.03f, 0.03f);
            _source.PlayOneShot(_plagueHop, 0.34f * Mathf.Clamp(1.15f - distance / 45f, 0.25f, 1f));
        }

        /// <summary>El cristal del báculo se despierta al sacarlo.</summary>
        public void PlagueDraw() => Play(_plagueDraw, 0.26f, 0.03f);

        /// <summary>Una bala en un cuerpo: un golpe sordo y corto. Comparte tope y voces con la piedra.</summary>
        public void BodyImpact(float distance)
        {
            if (Time.time < _nextHit)
            {
                return;
            }

            _nextHit = Time.time + HitGap;
            float near = Mathf.Clamp(1.1f - distance / 50f, 0.15f, 1f);
            PlayHit(_bodyHits[UnityEngine.Random.Range(0, _bodyHits.Length)], 0.34f * near * UnityEngine.Random.Range(0.85f, 1.1f), 0.1f, distance / 340f);
        }

        private void PlayHit(AudioClip clip, float volume, float pitchJitter, float delay)
        {
            AudioSource voice = _hitVoices[_nextVoice];
            if (voice == null)
            {
                return; // La partida se está cerrando.
            }

            _nextVoice = (_nextVoice + 1) % HitVoices;
            voice.clip = clip;
            voice.volume = volume;
            voice.pitch = 1f + UnityEngine.Random.Range(-pitchJitter, pitchJitter);
            voice.PlayDelayed(delay);
        }

        private void Play(AudioClip clip, float volume, float pitchJitter)
        {
            _source.pitch = 1f + UnityEngine.Random.Range(-pitchJitter, pitchJitter);
            _source.PlayOneShot(clip, volume);
        }

        internal static AudioClip Make(string name, float seconds, Func<float, float> sample)
        {
            var samples = new float[(int)(Rate * seconds)];
            float peak = 1e-4f;
            for (int i = 0; i < samples.Length; i++)
            {
                samples[i] = sample((float)i / Rate);
                peak = Mathf.Max(peak, Mathf.Abs(samples[i]));
            }

            for (int i = 0; i < samples.Length; i++)
            {
                samples[i] *= 0.92f / peak * Mathf.Clamp01((samples.Length - i) / 900f);
            }

            AudioClip clip = AudioClip.Create(name, samples.Length, 1, Rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        /// <summary>Filtro paso bajo de un polo.</summary>
        internal static float Low(ref float state, float input, float hz)
        {
            state += (1f - Mathf.Exp(-2f * Mathf.PI * hz / Rate)) * (input - state);
            return state;
        }

        internal static float Noise(Random random) => (float)(random.NextDouble() * 2 - 1);

        /// <summary>Detonación: chasquido, golpe grave y la calle devolviendo el eco.</summary>
        private static AudioClip Shot(string name, float seconds, float decay, float thump, float tail, int seed)
        {
            var random = new Random(seed);
            float body = 0f, room = 0f;
            return Make(name, seconds, t =>
            {
                float noise = Noise(random);
                float crack = noise * Mathf.Exp(-t * 420f) * 1.3f;
                float blast = Low(ref body, noise, 3400f) * Mathf.Exp(-t * decay) * 2.2f;
                float low = Mathf.Sin(2f * Mathf.PI * (thump * t - thump * 0.9f * t * t)) * Mathf.Exp(-t * decay * 0.6f) * 0.9f;
                float echo = Low(ref room, noise, 900f) * tail
                             * (Mathf.Exp(-t * 9f) * Mathf.Clamp01(t * 40f) + 0.5f * Mathf.Exp(-Mathf.Abs(t - 0.13f) * 30f));
                return (float)Math.Tanh(1.6f * (crack + blast + low) + echo * 1.4f);
            });
        }

        /// <summary>Bala en piedra: chasquido, golpe corto y unas arenillas que caen.</summary>
        private static AudioClip StoneHitClip(int seed, float thump, float hz)
        {
            var random = new Random(50 + seed);
            float a = 0f, b = 0f;
            return Make($"Bala en piedra {seed}", 0.24f, t =>
            {
                float noise = Noise(random);
                float crack = Low(ref a, noise, hz * 2.4f) * Mathf.Exp(-t * 130f) * 2.4f;
                float body = Mathf.Sin(2f * Mathf.PI * thump * t) * Mathf.Exp(-t * 55f) * 0.9f;
                float grit = (noise - Low(ref b, noise, hz)) * Mathf.Exp(-t * 24f) * (0.15f + 0.15f * Mathf.Sin(2f * Mathf.PI * (31f + 6f * seed) * t));
                return (float)Math.Tanh(crack + body + grit);
            });
        }

        /// <summary>Bala en un cuerpo: golpe grave que cae de tono, con la tela y la carne apagadas; sin chasquido, para no confundirlo con la piedra.</summary>
        private static AudioClip BodyHitClip(int seed, float thump, float hz)
        {
            var random = new Random(70 + seed);
            float a = 0f, b = 0f;
            return Make($"Bala en un cuerpo {seed}", 0.18f, t =>
            {
                float noise = Noise(random);
                float thud = Mathf.Sin(2f * Mathf.PI * (thump * t - thump * 1.4f * t * t)) * Mathf.Exp(-t * 32f) * 1.1f;
                float slap = Low(ref a, noise, hz) * Mathf.Exp(-t * 48f) * 3.2f;
                float cloth = Low(ref b, noise, hz * 3.5f) * Mathf.Exp(-t * 150f) * 0.7f;
                return (float)Math.Tanh(thud + slap + cloth);
            });
        }

        /// <summary>Bala rebotada: el chasquido y un silbido que baja de tono.</summary>
        private static AudioClip RicochetClip()
        {
            var random = new Random(61);
            float a = 0f;
            return Make("Bala rebotada", 0.5f, t =>
            {
                float crack = Low(ref a, Noise(random), 4200f) * Mathf.Exp(-t * 120f) * 1.6f;
                float whine = Mathf.Sin(2f * Mathf.PI * (2700f * t - 1500f * t * t)) * Mathf.Clamp01(t * 60f) * Mathf.Exp(-t * 8f) * 0.4f;
                return crack + whine;
            });
        }

        private static AudioClip Explosion()
        {
            var random = new Random(5);
            float a = 0f, b = 0f, c = 0f;
            return Make("Explosión", 2.6f, t =>
            {
                float noise = Noise(random);
                float crack = noise * Mathf.Exp(-t * 60f);
                float body = Low(ref a, noise, Mathf.Lerp(2200f, 240f, Mathf.Clamp01(t * 2.2f))) * Mathf.Exp(-t * 4.2f) * 5f;
                float rumble = Low(ref b, Low(ref c, noise, 170f), 170f) * Mathf.Exp(-t * 1.7f) * 22f;
                float sub = Mathf.Sin(2f * Mathf.PI * (62f * t - 11f * t * t)) * Mathf.Exp(-t * 3.6f) * 1.5f;
                return (float)Math.Tanh(crack + body + rumble + sub);
            });
        }

        private static AudioClip Swing()
        {
            var random = new Random(9);
            float a = 0f, b = 0f;
            return Make("Guadaña", 0.42f, t =>
            {
                float p = t / 0.42f;
                float shape = Mathf.Pow(Mathf.Max(Mathf.Sin(Mathf.PI * Mathf.Pow(p, 0.75f)), 0f), 2.2f);
                float high = Low(ref a, Noise(random), 700f + 2600f * shape);
                float ring = Mathf.Sin(2f * Mathf.PI * 2350f * t) * 0.05f * Mathf.Exp(-Mathf.Abs(p - 0.5f) * 8f);
                return (high - Low(ref b, high, 420f)) * shape + ring;
            });
        }

        private static AudioClip Cut()
        {
            var random = new Random(13);
            float a = 0f, b = 0f;
            return Make("Corte", 0.26f, t =>
            {
                float noise = Noise(random);
                float slice = (noise - Low(ref a, noise, 2600f)) * Mathf.Exp(-t * 34f) * 0.5f;
                float thud = Low(ref b, noise, 420f) * Mathf.Exp(-t * 22f) * 3f + Mathf.Sin(2f * Mathf.PI * 92f * t) * Mathf.Exp(-t * 20f);
                return slice + thud;
            });
        }

        /// <summary>Cuatro dedos de hueso que caen uno detrás de otro en la madera, y el golpe sordo del mástil.</summary>
        private static AudioClip ScytheGrabClip()
        {
            var random = new Random(37);
            float a = 0f, b = 0f;
            return Make("Mano en el mástil", 0.3f, t =>
            {
                float sum = 0f;
                for (int finger = 0; finger < 4; finger++)
                {
                    float local = t - finger * 0.011f;
                    if (local >= 0f)
                    {
                        float hz = 1180f - 130f * finger; // Hueso contra madera: seco y sin brillo.
                        sum += (Mathf.Sin(2f * Mathf.PI * hz * local) + 0.5f * Mathf.Sin(2f * Mathf.PI * hz * 2.37f * local)) * Mathf.Exp(-local * 120f) * 0.4f;
                    }
                }

                float noise = Noise(random);
                float slap = (Low(ref a, noise, 2200f) - Low(ref b, noise, 500f)) * Mathf.Exp(-t * 60f) * 1.2f;
                float wood = (Mathf.Sin(2f * Mathf.PI * 168f * t) + 0.6f * Mathf.Sin(2f * Mathf.PI * 391f * t)) * Mathf.Exp(-t * 26f);
                return (float)Math.Tanh(sum + slap + wood);
            });
        }

        /// <summary>Cuchillo fuera de la funda: un roce corto que sube de tono.</summary>
        private static AudioClip KnifeDrawClip()
        {
            var random = new Random(21);
            float a = 0f, b = 0f;
            return Make("Cuchillo fuera", 0.24f, t =>
            {
                float p = Mathf.Clamp01(t / 0.2f);
                float noise = Noise(random);
                float scrape = (Low(ref a, noise, 2500f + 5000f * p) - Low(ref b, noise, 1400f + 1500f * p)) * Mathf.Pow(Mathf.Max(Mathf.Sin(Mathf.PI * Mathf.Pow(p, 1.3f)), 0f), 1.5f);
                return scrape + Mathf.Sin(2f * Mathf.PI * 3720f * t) * 0.04f * Mathf.Sin(Mathf.PI * p);
            });
        }

        /// <summary>Media vuelta en el aire: un soplo cuando la hoja va y otro, más corto, cuando vuelve.</summary>
        private static AudioClip KnifeTossClip()
        {
            var random = new Random(39);
            float a = 0f, b = 0f;
            return Make("Cuchillo por el aire", 0.24f, t =>
            {
                float shape = Mathf.Exp(-Mathf.Pow((t - 0.05f) / 0.035f, 2f)) + 0.6f * Mathf.Exp(-Mathf.Pow((t - 0.165f) / 0.03f, 2f));
                float high = Low(ref a, Noise(random), 1200f + 2600f * shape);
                return (high - Low(ref b, high, 700f)) * shape;
            });
        }

        /// <summary>El mango cae en la palma (golpe sordo, los dedos encima) y la hoja se queda sonando un poco.</summary>
        private static AudioClip KnifeCatchClip()
        {
            var random = new Random(41);
            float a = 0f, b = 0f;
            return Make("Cuchillo cogido", 0.34f, t =>
            {
                float noise = Noise(random);
                float slap = (Low(ref a, noise, 1900f) - Low(ref b, noise, 260f)) * (Mathf.Exp(-t * 75f) + 0.45f * Mathf.Exp(-Mathf.Abs(t - 0.028f) * 160f)) * 1.8f;
                float thud = Mathf.Sin(2f * Mathf.PI * 205f * t) * Mathf.Exp(-t * 38f) * 0.8f;
                float ring = (Mathf.Sin(2f * Mathf.PI * 3720f * t) + 0.6f * Mathf.Sin(2f * Mathf.PI * 5480f * t)) * Mathf.Exp(-t * 17f) * 0.16f;
                return (float)Math.Tanh(slap + thud + ring);
            });
        }

        /// <summary>Corta el aire de arriba abajo: corto y más agudo que la guadaña.</summary>
        private static AudioClip KnifeSwishClip()
        {
            var random = new Random(23);
            float a = 0f, b = 0f;
            return Make("Cuchillo al aire", 0.22f, t =>
            {
                float p = t / 0.22f;
                float shape = Mathf.Pow(Mathf.Max(Mathf.Sin(Mathf.PI * Mathf.Pow(p, 1.6f)), 0f), 2f);
                float high = Low(ref a, Noise(random), 1400f + 4200f * shape);
                return (high - Low(ref b, high, 900f)) * shape;
            });
        }

        /// <summary>La hoja entra en carne: golpe sordo y húmedo, con un chasquido al principio.</summary>
        private static AudioClip KnifeStabClip()
        {
            var random = new Random(29);
            float a = 0f, b = 0f, c = 0f;
            return Make("Puñalada", 0.32f, t =>
            {
                float noise = Noise(random);
                float tick = (noise - Low(ref a, noise, 3000f)) * Mathf.Exp(-t * 90f) * 0.6f;
                float thud = Low(ref b, noise, 300f) * Mathf.Exp(-t * 20f) * 4f + Mathf.Sin(2f * Mathf.PI * (110f * t - 60f * t * t)) * Mathf.Exp(-t * 16f) * 0.9f;
                float wet = Low(ref c, noise, 1200f) * Mathf.Exp(-Mathf.Abs(t - 0.06f) * 30f) * (0.6f + 0.4f * Mathf.Sin(2f * Mathf.PI * 38f * t)) * 1.6f;
                return (float)Math.Tanh(tick + thud + wet);
            });
        }

        /// <summary>Descarga: chasquidos sueltos cada vez más espaciados sobre un zumbido grave y áspero que decae.</summary>
        private static AudioClip PlagueZap(string name, float seconds, float decay, float hum, int seed)
        {
            var random = new Random(seed);
            float a = 0f, b = 0f, spark = 0f;
            return Make(name, seconds, t =>
            {
                float noise = Noise(random);
                if (random.NextDouble() < 0.011 * Mathf.Exp(-t * decay * 0.5f))
                {
                    spark = 1f;
                }

                spark *= 0.988f;
                float crackle = (noise - Low(ref a, noise, 1500f)) * spark * 1.3f;
                float buzz = Mathf.Sin(2f * Mathf.PI * hum * t);
                buzz = Mathf.Sign(buzz) * Mathf.Pow(Mathf.Abs(buzz), 0.4f) * (0.6f + 0.4f * Mathf.Sin(2f * Mathf.PI * hum * 2.98f * t));
                float snap = noise * Mathf.Exp(-t * 160f) * 1.4f;
                return (float)Math.Tanh(snap + (crackle + Low(ref b, buzz, 2100f) * 0.6f) * Mathf.Exp(-t * decay));
            });
        }

        /// <summary>El cristal se enciende: un zumbido que sube y un tintineo de vidrio.</summary>
        private static AudioClip PlagueDrawClip()
        {
            return Make("Báculo fuera", 0.8f, t =>
            {
                float swell = Mathf.Clamp01(t / 0.25f) * Mathf.Exp(-Mathf.Max(t - 0.25f, 0f) * 7f);
                float hum = Mathf.Sin(2f * Mathf.PI * (90f * t + 110f * t * t)) * swell;
                float local = Mathf.Max(t - 0.2f, 0f);
                float glass = t < 0.2f ? 0f : Mathf.Exp(-local * 9f) * (Mathf.Sin(2f * Mathf.PI * 1870f * local) + 0.6f * Mathf.Sin(2f * Mathf.PI * 2790f * local)) * 0.28f;
                return hum * 0.7f + glass;
            });
        }

        /// <summary>Golpecitos metálicos: (instante, tono, fuerza).</summary>
        private static AudioClip Clicks(string name, float seconds, params (float time, float hz, float gain)[] hits)
        {
            var random = new Random(name.Length);
            return Make(name, seconds, t =>
            {
                float sum = 0f;
                foreach ((float time, float hz, float gain) in hits)
                {
                    float local = t - time;
                    if (local < 0f)
                    {
                        continue;
                    }

                    float decay = Mathf.Exp(-local * (hz > 3500f ? 12f : 70f));
                    sum += gain * decay * (Mathf.Sin(2f * Mathf.PI * hz * local) + 0.5f * Mathf.Sin(2f * Mathf.PI * hz * 1.51f * local))
                           + gain * Mathf.Exp(-local * 400f) * Noise(random);
                }

                return sum;
            });
        }
    }
}
