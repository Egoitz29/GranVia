using System;
using UnityEngine;
using Random = System.Random;

namespace GranVia.Gameplay
{
    /// <summary>Sonidos de las armas, hechos por código (sin archivos).</summary>
    internal sealed class WeaponSounds
    {
        internal const int Rate = 44100;

        /// <summary>Voces solo para impactos y silbidos de la guadaña: como mucho estos suenan a la vez, y su tono no tuerce el de los disparos.</summary>
        private const int HitVoices = 5;

        /// <summary>Segundos entre dos impactos: con la minigun no hace falta oírlos todos.</summary>
        private const float HitGap = 0.05f;

        /// <summary>Lo que tardan los silbidos del tajo en llegar a su cima (s).</summary>
        private const float SlashPeak = 0.12f;

        /// <summary>Volumen de cada bala que cae de una nube de Chaparrón (el disparo de la pistola va a 0,62).</summary>
        private const float RainVolume = 0.16f;

        /// <summary>Segundos entre dos balas de la lluvia, al azar entre estos dos para que no suene a máquina: unas 11 por segundo, haya las nubes que haya.</summary>
        private const float RainGapMin = 0.055f;
        private const float RainGapMax = 0.125f;

        /// <summary>Voces solo para la lluvia: bastan para que ninguna corte a otra (el disparo dura 0,32 s) y no tocan las de los disparos ni los golpes.</summary>
        private const int RainVoices = 6;

        private readonly AudioSource[] _rainVoices = new AudioSource[RainVoices];
        private int _nextRainVoice;
        private float _nextRain;

        /// <summary>El coro entero con cada disparo tuyo. Con la cadencia mejorada no hace falta en todos: se quedaría en un ruido continuo.</summary>
        private const float ChoirVolume = 0.42f;
        private const float ChoirGap = 0.075f;

        private readonly AudioSource _choirSource; // Aparte: su tono no tuerce el de los disparos.
        private readonly AudioClip[] _choirShots;
        private int _lastChoirShot;
        private float _nextChoirShot;

        private readonly AudioSource[] _hitVoices = new AudioSource[HitVoices];
        private readonly AudioClip[] _stoneHits;
        private readonly AudioClip[] _bodyHits;
        private readonly AudioClip _ricochet;
        private int _nextVoice;
        private float _nextHit;

        /// <summary>Los de la partida, para quien sabe dónde pega la bala (<see cref="WeaponEffects.StoneHit"/>).</summary>
        internal static WeaponSounds Current { get; private set; }

        private readonly AudioSource _source;
        private readonly AudioClip _pistol;
        private readonly AudioClip _smg;
        private readonly AudioClip[] _slashes;
        private readonly AudioClip[] _misses;
        private readonly AudioClip[] _spins;
        private readonly AudioClip[] _scytheFlesh;
        private int _lastFlesh;

        /// <summary>Segundos entre dos explosiones de bala: con la minigun, seguidas, serían un ruido continuo.</summary>
        private const float SmallBlastGap = 0.08f;

        private readonly AudioSource _blastSource; // Aparte: su tono no tuerce el de los disparos.
        private readonly AudioClip[] _smallBlasts;
        private int _lastSmallBlast;
        private float _smallBlastTime = -1f;
        private int _lastSlash;
        private int _lastMiss;
        private int _lastSpin;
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
        private readonly AudioClip _knifeShadows;
        private readonly AudioClip _knifeCatch;
        private readonly AudioClip _knifeClink;
        private readonly AudioClip[] _knifeStabs;
        private readonly AudioClip[] _knifeMisses;
        private int _lastStab;
        private int _lastKnifeMiss;
        /// <summary>A partir de estos metros, una explosión grande ya solo llega como un trueno.</summary>
        private const float FarBlast = 32f;

        private readonly AudioSource _launcherSource; // Aparte: su tono no tuerce la cola de otros disparos, ni la de las explosiones.
        private readonly AudioSource _explosionSource;
        private readonly AudioClip[] _launcherShots;
        private readonly AudioClip[] _launcherShells;
        private readonly AudioClip[] _launcherDrum;
        private readonly AudioClip _launcherOpen;
        private readonly AudioClip _launcherClose;
        private readonly AudioClip[] _explosions;
        private readonly AudioClip[] _farExplosions;
        private int _lastLauncherShot;
        private int _lastLauncherShell;
        private int _lastLauncherDrum;
        private int _lastExplosion;
        private int _lastFarExplosion;
        private readonly AudioClip _cylinder;
        private readonly AudioClip[] _plagueShots;
        private readonly AudioClip[] _plagueHops;
        private int _lastPlagueShot;
        private int _lastPlagueHop;
        private readonly AudioClip[] _handTouches;
        private int _lastHandTouch;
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

            for (int i = 0; i < RainVoices; i++)
            {
                _rainVoices[i] = host.AddComponent<AudioSource>();
                _rainVoices[i].playOnAwake = false;
                _rainVoices[i].spatialBlend = 0f;
                _rainVoices[i].priority = 128; // Si faltan voces, caen antes que los disparos y los golpes.
            }

            Current = this;
            _stoneHits = new[] { StoneHitClip(1, 150f, 1900f), StoneHitClip(2, 185f, 2500f), StoneHitClip(3, 125f, 1500f) };
            _bodyHits = new[] { BodyHitClip(1, 96f, 520f), BodyHitClip(2, 118f, 680f), BodyHitClip(3, 82f, 430f) };
            _ricochet = RicochetClip();

            // Grabación retocada (sin el silencio inicial, con más pegada); si faltara, el disparo sintético de antes.
            _pistol = Recorded("Arsenal/Pistol/PistolShot");
            if (_pistol == null)
            {
                _pistol = Shot("Pistola", 0.55f, 46f, 190f, 1f, 1);
            }

            _smg = Recorded("Arsenal/Smg/SmgShot");
            if (_smg == null)
            {
                _smg = Shot("Metralleta", 0.32f, 70f, 230f, 0.7f, 2);
            }

            // El coro de la metralleta lo escribe Tools/Sonido/coro.js: seis armas en un solo golpe, grave y ancho.
            _choirShots = RecordedSet("Arsenal/Smg/ChoirShot", 4, () => Shot("Coro", 0.36f, 30f, 90f, 0.8f, 4));
            _choirSource = host.AddComponent<AudioSource>();
            _choirSource.playOnAwake = false;
            _choirSource.spatialBlend = 0f;
            _choirSource.priority = 32;

            _smallBlasts = RecordedSet("Arsenal/Blast/SmallBlast", 4, Explosion);
            _blastSource = host.AddComponent<AudioSource>();
            _blastSource.playOnAwake = false;
            _blastSource.spatialBlend = 0f;
            _blastSource.priority = 64;
            // Los silbidos de la guadaña los escribe Tools/Sonido/guadana.js.
            _slashes = RecordedSet("Arsenal/Scythe/ScytheSlash", 6, Swing);
            _misses = RecordedSet("Arsenal/Scythe/ScytheMiss", 4, Swing);
            _scytheFlesh = RecordedSet("Arsenal/Scythe/ScytheFlesh", 5, Cut);
            _spins = RecordedSet("Arsenal/Scythe/ScytheSpin", 7, Swing);
            _cut = Cut();
            _empty = Recorded("Arsenal/Reload/Click") ?? Clicks("Vacía", 0.08f, (0f, 2600f, 0.6f));
            _magOut = Recorded("Arsenal/Reload/MagazineOut") ?? Clicks("Cargador fuera", 0.22f, (0f, 1500f, 0.7f), (0.05f, 900f, 0.5f));
            _magIn = Recorded("Arsenal/Reload/MagazineIn") ?? Clicks("Cargador dentro", 0.34f, (0f, 1100f, 0.9f), (0.16f, 2100f, 0.7f), (0.21f, 1600f, 0.8f));
            // Empieza a la vez que el lanzamiento (GrenadeThrow): la anilla sale a 0,2 s y la palanca salta al soltarla.
            _pin = Clicks("Anilla", 0.75f, (0.19f, 4100f, 0.4f), (0.21f, 5300f, 0.5f), (0.435f, 6200f, 0.22f), (0.455f, 3700f, 0.18f));
            _bounce = Clicks("Rebote", 0.16f, (0f, 620f, 0.9f), (0.004f, 1480f, 0.4f));
            _boltBack = Recorded("Arsenal/Reload/BoltBack") ?? Clicks("Palanca atrás", 0.2f, (0f, 1250f, 0.5f), (0.07f, 760f, 0.6f));
            _boltHome = Recorded("Arsenal/Reload/BoltHome") ?? Clicks("Palanca suelta", 0.3f, (0f, 1750f, 1f), (0.006f, 880f, 0.9f), (0.05f, 2300f, 0.35f));
            _slap = Recorded("Arsenal/Reload/Slap") ?? Clicks("Palmada", 0.24f, (0f, 360f, 1f), (0.003f, 980f, 0.55f), (0.011f, 2450f, 0.3f), (0.022f, 1700f, 0.2f));
            _scytheGrab = ScytheGrabClip();
            _knifeDraw = KnifeDrawClip();
            _knifeToss = KnifeTossClip();
            _knifeShadows = KnifeShadowsClip();
            _knifeCatch = KnifeCatchClip();
            _knifeStabs = RecordedSet("Arsenal/Knife/KnifeStab", 4, Cut);
            _knifeMisses = RecordedSet("Arsenal/Knife/KnifeMiss", 4, KnifeTossClip);
            _knifeClink = Clicks("Cuchillo en piedra", 0.3f, (0f, 3900f, 0.8f), (0.004f, 2650f, 0.6f), (0.012f, 5200f, 0.3f));
            _cylinder = Recorded("Arsenal/Reload/Click") ?? Clicks("Tambor", 0.18f, (0f, 1900f, 0.8f), (0.012f, 1150f, 0.6f));

            // Los del lanzagranadas y las explosiones grandes los escribe Tools/Sonido/lanzagranadas.js.
            _launcherShots = RecordedSet("Arsenal/Launcher/LauncherShot", 4, () => Shot("Lanzagranadas", 0.75f, 16f, 70f, 1.3f, 3));
            _launcherShells = RecordedSet("Arsenal/Launcher/LauncherShellIn", 3, () => _cylinder);
            _launcherDrum = RecordedSet("Arsenal/Launcher/LauncherDrum", 3, () => _cylinder);
            _launcherOpen = Recorded("Arsenal/Launcher/LauncherOpen") ?? _magOut;
            _launcherClose = Recorded("Arsenal/Launcher/LauncherClose") ?? _magIn;
            _explosions = RecordedSet("Arsenal/Launcher/LauncherBlast", 4, Explosion);
            _farExplosions = RecordedSet("Arsenal/Launcher/LauncherFar", 3, Explosion);
            _launcherSource = host.AddComponent<AudioSource>();
            _launcherSource.playOnAwake = false;
            _launcherSource.spatialBlend = 0f;
            _launcherSource.priority = 16;
            _explosionSource = host.AddComponent<AudioSource>();
            _explosionSource.playOnAwake = false;
            _explosionSource.spatialBlend = 0f;
            _explosionSource.priority = 16;
            _handTouches = RecordedSet("Arsenal/Touch/HandTouch", 10, Cut); // Tools/Sonido/mano.js.
            // Los de la magia los escribe Tools/Sonido/toque.js.
            _plagueShots = RecordedSet("Arsenal/Plague/PlagueCast", 3, () => PlagueZap("Rayo de la plaga", 0.6f, 7f, 74f, 41));
            _plagueHops = RecordedSet("Arsenal/Plague/PlagueHop", 5, () => PlagueZap("Salto de la plaga", 0.2f, 20f, 165f, 43));
            _plagueDraw = PlagueDrawClip();
        }

        public void Shoot(bool automatic)
        {
            Play(automatic ? _smg : _pistol, (automatic ? 0.36f : 0.62f) * UnityEngine.Random.Range(0.92f, 1.06f), 0.06f);
        }

        /// <summary>Las metralletas del coro, debajo de tu disparo: un solo golpe hondo que crece con las que haya (<paramref name="full"/>, de 0 a 1).</summary>
        public void ChoirShot(float full)
        {
            if (Time.time < _nextChoirShot)
            {
                return;
            }

            _nextChoirShot = Time.time + ChoirGap;
            _choirSource.pitch = 1f + UnityEngine.Random.Range(-0.02f, 0.02f);
            _choirSource.PlayOneShot(Another(_choirShots, ref _lastChoirShot), ChoirVolume * Mathf.Lerp(0.4f, 1f, Mathf.Sqrt(Mathf.Clamp01(full))));
        }

        /// <summary>Las balas que caen de una nube: el disparo de la pistola, bastante más bajo. Se puede llamar en cada fotograma: lleva su propio ritmo.</summary>
        public void RainShot(float distance)
        {
            if (Time.time < _nextRain)
            {
                return;
            }

            _nextRain = Time.time + UnityEngine.Random.Range(RainGapMin, RainGapMax);
            AudioSource voice = _rainVoices[_nextRainVoice];
            if (voice == null)
            {
                return; // La partida se está cerrando.
            }

            _nextRainVoice = (_nextRainVoice + 1) % RainVoices;
            voice.clip = _pistol;
            voice.volume = RainVolume * Mathf.Clamp(1.1f - distance / 50f, 0.35f, 1f) * UnityEngine.Random.Range(0.75f, 1.1f);
            voice.pitch = 1f + UnityEngine.Random.Range(-0.08f, 0.08f);
            voice.Play();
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

        /// <summary>El «tonk» del lanzagranadas; lleva dentro el tambor que encaja al acabar de girar.</summary>
        public void Launch() => PlayLauncher(Another(_launcherShots, ref _lastLauncherShot), 0.85f, 0.03f);

        /// <summary>El tambor del lanzagranadas se abre.</summary>
        public void LauncherOpen() => PlayLauncher(_launcherOpen, 0.35f, 0.03f);

        /// <summary>Una granada entra hasta el fondo de su recámara.</summary>
        public void LauncherShellIn() => PlayLauncher(Another(_launcherShells, ref _lastLauncherShell), 0.4f, 0.04f);

        /// <summary>Una recámara que pasa al girar el tambor de un manotazo.</summary>
        public void LauncherDrum() => PlayLauncher(Another(_launcherDrum, ref _lastLauncherDrum), 0.3f, 0.04f);

        public void LauncherClose() => PlayLauncher(_launcherClose, 0.32f, 0.03f);

        private void PlayLauncher(AudioClip clip, float volume, float pitchJitter)
        {
            _launcherSource.pitch = 1f + UnityEngine.Random.Range(-pitchJitter, pitchJitter);
            _launcherSource.PlayOneShot(clip, volume);
        }

        /// <summary>Un chasquido de mecanismo.</summary>
        public void CylinderClick() => Play(_cylinder, 0.4f, 0.06f);

        /// <summary>Una bala explosiva estalla: un petardazo grave y corto. En ráfaga, más bajo, para que se sigan oyendo los tiros.</summary>
        public void SmallBlast(float distance)
        {
            float since = Time.time - _smallBlastTime;
            if (_smallBlastTime >= 0f && since < SmallBlastGap)
            {
                return;
            }

            float volume = _smallBlastTime < 0f || since > 0.15f ? 0.5f : 0.3f;
            _smallBlastTime = Time.time;
            _blastSource.pitch = 1f + UnityEngine.Random.Range(-0.1f, 0.1f);
            _blastSource.PlayOneShot(Another(_smallBlasts, ref _lastSmallBlast),
                volume * Mathf.Clamp(1.1f - distance / 60f, 0.2f, 1f) * UnityEngine.Random.Range(0.88f, 1.08f));
        }

        /// <summary>Una explosión grande (granada de mano o del lanzagranadas). De cerca, el estallido y los cascotes; de lejos, solo el trueno.</summary>
        public void Explode(float distance, float loudness = 1f)
        {
            bool far = distance > FarBlast;
            AudioClip clip = far ? Another(_farExplosions, ref _lastFarExplosion) : Another(_explosions, ref _lastExplosion);
            _explosionSource.pitch = 1f + UnityEngine.Random.Range(-0.06f, 0.06f);
            _explosionSource.PlayOneShot(clip, Mathf.Clamp(1.15f - distance / 70f, 0.15f, 1f) * loudness * (far ? 1.25f : 1f));
        }

        /// <summary>El tajo de la guadaña: el silbido llega a su cima cuando pasa la hoja, dentro de <paramref name="passesIn"/> segundos.</summary>
        public void ScytheSlash(float passesIn) => PlayHit(Another(_slashes, ref _lastSlash), 0.5f * UnityEngine.Random.Range(0.85f, 1.1f), 0.1f, Mathf.Max(0f, passesIn - SlashPeak));

        /// <summary>El tajo no ha dado a nadie: el aire que arrastra la hoja.</summary>
        public void ScytheMiss() => PlayHit(Another(_misses, ref _lastMiss), 0.24f * UnityEngine.Random.Range(0.8f, 1.15f), 0.12f, 0f);

        /// <summary>Sale volando de las manos: el tajo, más grave.</summary>
        public void ScytheThrow() => PlayHit(Another(_slashes, ref _lastSlash), 0.5f, 0.04f, 0f, 0.86f);

        /// <summary>El silbido de una vuelta de la guadaña en el aire: lo toca ella misma, que es la que se mueve.</summary>
        public AudioClip ScytheSpin() => Another(_spins, ref _lastSpin);

        /// <summary>Uno al azar, pero no el último que sonó.</summary>
        internal static AudioClip Another(AudioClip[] clips, ref int last)
        {
            if (clips.Length > 1)
            {
                last = (last + UnityEngine.Random.Range(1, clips.Length)) % clips.Length;
            }

            return clips[last];
        }

        /// <summary>La guadaña entra barriendo al sacarla: el silbido del tajo, más bajo.</summary>
        public void ScytheDraw() => Play(_slashes[0], 0.2f, 0.05f);

        /// <summary>La mano de hueso agarra el mástil.</summary>
        public void ScytheGrab() => Play(_scytheGrab, 0.34f, 0.05f);

        /// <summary>El tajo da en alguien: la hoja entra en la carne (la grabación de la puñalada, más grave), sobre el silbido del tajo.</summary>
        public void ScytheFlesh() => PlayHit(Another(_scytheFlesh, ref _lastFlesh), 0.85f * UnityEngine.Random.Range(0.9f, 1.08f), 0.07f, 0f);

        /// <summary>Corta a alguien en vuelo: lo toca la propia guadaña.</summary>
        public AudioClip ScytheCut() => Another(_scytheFlesh, ref _lastFlesh);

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

        /// <summary>La hoja entra en carne: más fuerte la que mata que las que se ensañan con el cuerpo.</summary>
        public void KnifeStab(bool kill) => PlayHit(Another(_knifeStabs, ref _lastStab), (kill ? 0.85f : 0.6f) * UnityEngine.Random.Range(0.9f, 1.08f), 0.06f, 0f);

        /// <summary>La puñalada no encuentra nada: solo el aire.</summary>
        public void KnifeMiss() => PlayHit(Another(_knifeMisses, ref _lastKnifeMiss), 0.24f * UnityEngine.Random.Range(0.85f, 1.1f), 0.08f, 0f);

        public void KnifeClink() => Play(_knifeClink, 0.35f, 0.08f);

        /// <summary>Las siete sombras del cuchillo: un solo soplo que va y vuelve, y dura lo que su viaje.</summary>
        public void KnifeShadows(float duration) => PlayHit(_knifeShadows, 0.42f, 0.03f, 0f, Mathf.Clamp(KnifeShadowsTime / duration, 0.7f, 1.8f));

        /// <summary>Cuándo mató la mano por última vez: ese desgarro del alma se calla, ya suena el jadeo (<see cref="SoulCollectFx"/>).</summary>
        internal float HandTouchTime { get; private set; } = -10f;

        /// <summary>El mismo jadeo, para quien muere por la magia: lo toca <see cref="SoulCollectFx"/>, según lo lejos que esté.</summary>
        internal AudioClip HandTouchClip() => Another(_handTouches, ref _lastHandTouch);

        /// <summary>El dedo toca a alguien: un jadeo que se corta y se vacía.</summary>
        public void HandTouch()
        {
            HandTouchTime = Time.time;
            PlayHit(Another(_handTouches, ref _lastHandTouch), 0.42f * UnityEngine.Random.Range(0.88f, 1.08f), 0.05f, 0f);
        }

        /// <summary>El báculo de la plaga suelta el rayo.</summary>
        public void PlagueShot() => Play(Another(_plagueShots, ref _lastPlagueShot), 0.45f, 0.05f);

        /// <summary>El rayo salta de uno a otro: cada salto, un poco más agudo; de lejos, más bajo.</summary>
        public void PlagueHop(int hop, float distance)
        {
            // Con las voces de los impactos: su tono no tuerce la cola del rayo.
            PlayHit(Another(_plagueHops, ref _lastPlagueHop), 0.26f * Mathf.Clamp(1.15f - distance / 45f, 0.25f, 1f), 0.04f, 0f, Mathf.Min(1f + hop * 0.03f, 1.35f));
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

        private void PlayHit(AudioClip clip, float volume, float pitchJitter, float delay, float pitch = 1f)
        {
            AudioSource voice = _hitVoices[_nextVoice];
            if (voice == null)
            {
                return; // La partida se está cerrando.
            }

            _nextVoice = (_nextVoice + 1) % HitVoices;
            voice.clip = clip;
            voice.volume = volume;
            voice.pitch = pitch + UnityEngine.Random.Range(-pitchJitter, pitchJitter);
            voice.PlayDelayed(delay);
        }

        private void Play(AudioClip clip, float volume, float pitchJitter)
        {
            _source.pitch = 1f + UnityEngine.Random.Range(-pitchJitter, pitchJitter);
            _source.PlayOneShot(clip, volume);
        }

        /// <summary>Un sonido grabado, ya en memoria para que el primer tiro no llegue tarde (null si no está).</summary>
        internal static AudioClip Recorded(string path)
        {
            var clip = Resources.Load<AudioClip>(path);
            if (clip != null)
            {
                clip.LoadAudioData();
            }

            return clip;
        }

        /// <summary>Las grabaciones numeradas desde 1 que haya; si no hay ninguna, el sonido sintético.</summary>
        internal static AudioClip[] RecordedSet(string path, int count, Func<AudioClip> synthetic)
        {
            var clips = new System.Collections.Generic.List<AudioClip>();
            for (int i = 1; i <= count; i++)
            {
                AudioClip clip = Recorded(path + i);
                if (clip != null)
                {
                    clips.Add(clip);
                }
            }

            if (clips.Count == 0)
            {
                clips.Add(synthetic());
            }

            return clips.ToArray();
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
            float body = 0f, room = 0f, deep = 0f;
            return Make(name, seconds, t =>
            {
                float noise = Noise(random);
                float crack = noise * Mathf.Exp(-t * 420f) * 1.3f;
                float blast = Low(ref body, noise, 3400f) * Mathf.Exp(-t * decay) * 2.2f;
                float low = Low(ref deep, noise, thump * 1.5f) * Mathf.Exp(-t * decay * 0.6f) * 8f; // Ruido grave, sin tono.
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

        /// <summary>Bala rebotada: el chasquido y un siseo que se va apagando, sin silbido afinado.</summary>
        private static AudioClip RicochetClip()
        {
            var random = new Random(61);
            float a = 0f, b = 0f, c = 0f;
            return Make("Bala rebotada", 0.5f, t =>
            {
                float noise = Noise(random);
                float crack = Low(ref a, noise, 4200f) * Mathf.Exp(-t * 120f) * 1.6f;
                float hiss = Low(ref b, noise, Mathf.Lerp(5200f, 1800f, t / 0.5f));
                hiss -= Low(ref c, hiss, 1200f);
                return crack + hiss * Mathf.Clamp01(t * 60f) * Mathf.Exp(-t * 12f) * 0.5f;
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

        private const float KnifeShadowsTime = 0.36f;

        /// <summary>Humo que sale lanzado, se apaga a lo lejos y vuelve más suave: aire grave, sin filo de metal.</summary>
        private static AudioClip KnifeShadowsClip()
        {
            var random = new Random(47);
            float a = 0f, b = 0f;
            return Make("Sombras del cuchillo", KnifeShadowsTime, t =>
            {
                float p = t / KnifeShadowsTime;
                float shape = Mathf.Exp(-Mathf.Pow((p - 0.16f) / 0.13f, 2f)) + 0.55f * Mathf.Exp(-Mathf.Pow((p - 0.78f) / 0.14f, 2f)) + 0.12f * Mathf.Sin(Mathf.PI * p);
                float air = Low(ref a, Noise(random), 350f + 1500f * shape);
                return (air - Low(ref b, air, 160f)) * shape;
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
