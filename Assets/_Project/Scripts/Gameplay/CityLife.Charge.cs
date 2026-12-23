using System.Collections.Generic;
using GranVia.Crowd;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using Random = UnityEngine.Random;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La oleada de cuervos (la mejora «Oleada negra» de la rama de magia): con la mano o el báculo en la mano, Q lanza la
    /// bandada entera hacia donde se mira. El sitio y la dirección son los del momento de pulsarla: después da igual hacia
    /// dónde se mire o se ande.
    ///  1. llamada: una ola de sombras sale de los pies y marca de una pasada rápida por dónde van a ir (CityLife.Wave.cs);
    ///     mientras, graznan y, uno tras otro, dejan el corro y vienen volando en curva por detrás del jugador;
    ///  2. pasada: le pasan por encima, bajan a la altura de la gente y barren la calle; quien cruza el frente muere;
    ///  3. vuelta: cada uno remonta al llegar al final y vuelve planeando al corro.
    /// Cada nivel llega más lejos y es más ancho (ver <see cref="ChargeRangeAt"/> y <see cref="ChargeWidthAt"/>).
    /// Mientras dura no cazan por su cuenta (ver CityLife.Hunt.cs). La mejora de zona de la magia ensancha el frente y la de
    /// espera acorta la recarga.
    /// </summary>
    public sealed partial class CityLife
    {
        private const float ChargeRecharge = 12f;

        /// <summary>Lo que llega (m) el primer nivel y lo que gana con cada uno más.</summary>
        private const float ChargeRange = 25f;

        private const float ChargeRangePerLevel = 10f;

        /// <summary>Velocidad (m/s) al pasar sobre el jugador, la que alcanzan después y lo que tardan (s) en cogerla.</summary>
        private const float ChargeSpeedStart = 16f;

        private const float ChargeSpeed = 23f;
        private const float ChargeSpeedUp = 1.2f;

        /// <summary>Lo que tardan en llegar (s): lo que necesite el que más lejos anda, volando a este ritmo (m/s).</summary>
        private const float ChargeGatherMin = 1.5f;

        private const float ChargeGatherMax = 2.7f;
        private const float ChargeGatherSpeed = 20f;

        /// <summary>La vuelta al corro: a qué ritmo (m/s) y lo menos y lo más que dura (s).</summary>
        private const float ChargeReturnSpeed = 18f;

        private const float ChargeReturnMin = 2f;
        private const float ChargeReturnMax = 6.5f;

        /// <summary>Media anchura (m) del frente en el primer nivel, lo que gana con cada uno más y con cada nivel de zona de la magia.</summary>
        private const float ChargeHalfWidth = 3f;

        private const float ChargeHalfWidthPerLevel = 1f;
        private const float ChargeWidthPerLevel = 0.6f;

        /// <summary>Desde cuánto (m) por detrás del jugador salen, y desde cuánto por delante matan.</summary>
        private const float ChargeBehind = 4f;

        private const float ChargeKillFrom = 1f;

        /// <summary>Lo que se alarga la bandada detrás del frente (m).</summary>
        private const float ChargeTail = 9f;

        private const float ChargeWallMargin = 1f;
        private const float ChargeMinReach = 6f;

        /// <summary>Hasta qué altura (m) sobre el suelo alcanza el frente.</summary>
        private const float ChargeKillHeight = 2.4f;

        private struct ChargeBird
        {
            public Vector3 From;
            public Vector3 Velocity; // Con la que sale de From.
            public bool Left; // Ya ha dejado el corro.
            public float LeftAt;
            public float Hurry; // Unos se entretienen un poco más que otros.
            public float ReturnDuration;
            public float Side; // -1..1: su sitio a lo ancho.
            public float Tail; // Lo que va por detrás del frente (m).
            public float Height;
            public float ReturnTime; // Menos de 0: aún no ha remontado.
        }

        private static CityLife _instance;
        private static int _chargeLevel;
        private static float _chargeWait = 1f;
        private static int _chargePower;

        private readonly ChargeBird[] _chargeBirds = new ChargeBird[HuntFlocks * BirdsPerFlock];
        private readonly List<(Entity agent, float3 point, float along)> _chargeSwept = new List<(Entity agent, float3 point, float along)>();
        private readonly Vector3[] _birdVelocity = new Vector3[Flocks * BirdsPerFlock];
        private bool _charging;
        private float _chargeGather;
        private bool _chargeWings; // Ya suenan las alas.
        private bool _chargeLoose; // Ya han salido.
        private float _chargeTime;
        private float _chargeFront; // Metros del frente por delante del jugador.
        private float _chargeReach;
        private float _chargeReady;
        private float _nextChargeSmoke;
        private float _nextChargeCaw;
        private Transform _chargeEye;
        private Vector3 _chargeOrigin;
        private Vector3 _chargeForward = Vector3.forward;
        private bool _chargeWalled;
        private float _chargePulse; // 1..0: destello de la tecla en la ficha.
        private float _chargeDenied; // 1..0: se ha pulsado sin estar lista.
        private float _chargeTally; // Lo que queda (s) a la vista de los muertos de esta oleada.
        private bool _chargeWasReady = true;
        private Rect _chargeStreet;
        private AudioSource _wingSource;
        private AudioClip _wings;

        /// <summary>Muertos de la última oleada (para las capturas de prueba).</summary>
        internal static int LastChargeKills { get; private set; }

        /// <summary>Se puede usar: comprada o, en el laboratorio con las armas sin comprar, siempre que la bandada esté encendida.</summary>
        private static bool ChargeUnlocked => ChargeLevel > 0;

        private static int ChargeLevel => _chargeLevel > 0 ? _chargeLevel : Laboratorio.Active && Laboratorio.FreeWeapons ? 1 : 0;

        /// <summary>Metros que recorre la oleada con ese nivel.</summary>
        public static float ChargeRangeAt(int level) => ChargeRange + ChargeRangePerLevel * (Mathf.Max(1, level) - 1);

        /// <summary>Lo ancha (m) que es con ese nivel, sin la mejora de zona de la magia.</summary>
        public static float ChargeWidthAt(int level) => 2f * (ChargeHalfWidth + ChargeHalfWidthPerLevel * (Mathf.Max(1, level) - 1));

        private static float ChargeCooldown => ChargeRecharge * _chargeWait;

        private static float ChargeWidth => 0.5f * ChargeWidthAt(ChargeLevel) + ChargeWidthPerLevel * _chargePower;

        /// <summary>Lo que manda el árbol: su nivel (0 = sin comprar), el factor de espera de la magia y sus niveles de zona.</summary>
        public static void ApplyCharge(int level, float wait, int power)
        {
            _chargeLevel = level;
            _chargeWait = Mathf.Max(0.05f, wait);
            _chargePower = Mathf.Max(0, power);
        }

        /// <summary>Lanza la bandada hacia donde mira <paramref name="eye"/>. Devuelve false si no se puede (sin comprar, recargando...).</summary>
        public static bool TryCharge(Transform eye)
        {
            CityLife life = _instance;
            if (life == null || !life._ready || eye == null || !ChargeUnlocked || !HuntEnabled || life._huntBlend < 0.95f || Time.timeScale <= 0f)
            {
                return false;
            }

            if ((life._charging && !life.ChargePassed) || Time.time < life._chargeReady)
            {
                life._chargeDenied = 1f; // La ficha dice que no: se está recargando.
                return false;
            }

            life.StartCharge(eye);
            return true;
        }

        /// <summary>El frente ya ha llegado al final y han remontado todos: solo queda la vuelta.</summary>
        private bool ChargePassed
        {
            get
            {
                foreach (ChargeBird bird in _chargeBirds)
                {
                    if (bird.ReturnTime < 0f)
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        private void StartCharge(Transform eye)
        {
            bool wasReturning = _charging;
            _charging = true;
            _chargeWings = false;
            _chargeLoose = false;
            _chargeTime = 0f;
            _chargeFront = -ChargeBehind;
            _chargeReady = Time.time + ChargeCooldown;
            _chargeEye = eye;
            _nextChargeSmoke = 0f;
            _nextChargeCaw = 0f;
            LastChargeKills = 0;
            _chargePulse = 1f;
            AimCharge();

            for (int i = 0; i < _chargeBirds.Length; i++)
            {
                // El que estaba cazando o volviendo no tiene sitio en el corro que seguir: viene ya.
                bool busy = _hunters[i].State != HuntState.Flock || (wasReturning && _chargeBirds[i].ReturnTime < _chargeBirds[i].ReturnDuration);
                _hunters[i].State = HuntState.Flock;
                float back = Random.value;
                _chargeBirds[i] = new ChargeBird
                {
                    From = _birds[i].Body.position,
                    Velocity = _birdVelocity[i],
                    Left = busy,
                    Hurry = Random.Range(1f, 1.2f),
                    // Repartidos a lo ancho, para que el frente no tenga calvas.
                    Side = Mathf.Lerp(-0.95f, 0.95f, (i * 0.618034f) % 1f),
                    Tail = ChargeTail * back * back, // Más juntos cuanto más cerca del frente.
                    Height = Random.Range(0.7f, 2.3f),
                    ReturnTime = -1f,
                };
            }

            float longest = 0f;
            for (int i = 0; i < _chargeBirds.Length; i++)
            {
                longest = Mathf.Max(longest, _chargeBirds[i].Hurry * GlideTime(_birds[i].Body.position, _birdVelocity[i],
                    ChargeSlot(i, out _), _chargeForward * ChargeSpeedStart, ChargeGatherSpeed));
            }

            _chargeGather = Mathf.Clamp(longest, ChargeGatherMin, ChargeGatherMax);
            if (_wingSource == null)
            {
                var host = new GameObject("Aleteo");
                host.transform.SetParent(transform, false);
                _wingSource = host.AddComponent<AudioSource>();
                _wingSource.playOnAwake = false;
                _wingSource.spatialBlend = 0.8f;
                _wingSource.rolloffMode = AudioRolloffMode.Linear;
                _wingSource.minDistance = 8f;
                _wingSource.maxDistance = 80f;
                _wings = WingsClip();
                _wingSource.clip = _wings;
            }

            StartWave();
        }

        /// <summary>Hacia donde se mira, en llano; mirando justo arriba o abajo, la dirección de antes.</summary>
        private Vector3 LookDirection(Transform eye)
        {
            Vector3 forward = Vector3.ProjectOnPlane(eye.forward, Vector3.up);
            return forward.sqrMagnitude > 1e-4f ? forward.normalized : _chargeForward;
        }

        /// <summary>Fija la pasada: hacia donde se mira ahora, desde los pies del jugador y hasta la fachada. Una sola vez, al lanzarla.</summary>
        private void AimCharge()
        {
            _chargeForward = LookDirection(_chargeEye);
            _chargeOrigin = _chargeEye.position;
            _chargeWalled = CrowdCommands.TryGetWalkableBounds(out _chargeStreet)
                            && _chargeStreet.Contains(new Vector2(_chargeOrigin.x, _chargeOrigin.z));
            float range = ChargeRangeAt(ChargeLevel);
            _chargeReach = range;
            if (_chargeWalled)
            {
                float x = Mathf.Abs(_chargeForward.x) < 1e-4f ? float.MaxValue
                    : ((_chargeForward.x > 0f ? _chargeStreet.xMax : _chargeStreet.xMin) - _chargeOrigin.x) / _chargeForward.x;
                float z = Mathf.Abs(_chargeForward.z) < 1e-4f ? float.MaxValue
                    : ((_chargeForward.z > 0f ? _chargeStreet.yMax : _chargeStreet.yMin) - _chargeOrigin.z) / _chargeForward.z;
                _chargeReach = Mathf.Clamp(Mathf.Min(x, z), ChargeMinReach, range);
            }
        }

        /// <summary>Avanza el frente y mata a quien cruza. Va antes de mover las aves.</summary>
        private void UpdateCharge()
        {
            UpdateChargeHud();
            if (!_charging || Time.deltaTime <= 0f)
            {
                return;
            }

            _chargeTime += Time.deltaTime;
            UpdateWave();
            if (_chargeTime >= _nextChargeCaw && _chargeTime < _chargeGather + 0.6f)
            {
                _nextChargeCaw = _chargeTime + Random.Range(0.2f, 0.45f);
                Caw(_birds[Random.Range(0, _chargeBirds.Length)].Body.position);
            }

            if (!_chargeWings && _chargeTime >= _chargeGather - 1.1f)
            {
                _chargeWings = true; // Se las oye llegar por la espalda.
                _wingSource.transform.position = ChargePoint(-6f, 0f, 4f);
                _wingSource.Play();
            }

            float before = _chargeFront;
            if (!_chargeLoose)
            {
                if (_chargeTime < _chargeGather)
                {
                    return;
                }

                _chargeLoose = true;
                if (Arsenal.Instance != null && Arsenal.Instance.Player != null)
                {
                    Arsenal.Instance.Player.AddShake(0.2f); // Le pasan por encima.
                }
            }

            float speed = Mathf.Lerp(ChargeSpeedStart, ChargeSpeed, (_chargeTime - _chargeGather) / ChargeSpeedUp);
            _chargeFront += speed * Mathf.Min(Time.deltaTime, _chargeTime - _chargeGather);
            if (before < _chargeReach)
            {
                float front = Mathf.Min(_chargeFront, _chargeReach);
                _wingSource.transform.position = ChargePoint(front, 0f, 1.5f);
                Reap(before, front);
                TrailSmoke(front);
            }

            foreach (ChargeBird bird in _chargeBirds)
            {
                if (bird.ReturnTime < 0f || bird.ReturnTime < bird.ReturnDuration)
                {
                    return;
                }
            }

            _charging = false;
            HideWave();
        }

        /// <summary>
        /// Mata a los que toca el frente al ir de <paramref name="before"/> a <paramref name="front"/>. El frente es el arco
        /// de un disco (las aves de los lados van algo más atrás, ver <see cref="ChargePosition"/>).
        /// </summary>
        private void Reap(float before, float front)
        {
            float radius = ChargeWidth * ChargeSpread(front);
            Vector3 from = ChargePoint(before - radius, 0f, 0.5f * ChargeKillHeight);
            Vector3 to = ChargePoint(front - radius, 0f, 0.5f * ChargeKillHeight);
            CrowdCommands.CollectAgentsInSweep(from, to, radius, 0.5f * ChargeKillHeight, _chargeSwept);

            int puffs = 0;
            Vector3 right = Vector3.Cross(Vector3.up, _chargeForward);
            foreach ((Entity agent, float3 hit, float _) in _chargeSwept)
            {
                Vector3 point = hit;
                if (Vector3.Dot(point - _chargeOrigin, _chargeForward) < ChargeKillFrom)
                {
                    continue; // Detrás del jugador o a su lado: por ahí pasan por encima.
                }

                // Los tumba, no los lanza: volando y rodando, cientos de cuerpos tardaban mucho más en soltar la física.
                Vector3 push = _chargeForward * Random.Range(3f, 5f) + right * Random.Range(-1f, 1f) + Vector3.up * Random.Range(0.4f, 1.2f);
                if (!CrowdCommands.KillWithImpact(agent, point, push, massive: true))
                {
                    continue;
                }

                HuntKills++;
                LastChargeKills++;
                _chargeTally = 3f;
                _killPulse = 1f;
                if (puffs++ < 3)
                {
                    InkFx.Instance?.Smoke(point, 2, 0.25f, new Vector2(0.25f, 0.5f), new Vector2(0.4f, 0.8f), _chargeForward * 1.5f + Vector3.up * 0.5f, InkFx.Hex(0x6A5A86));
                }
            }
        }

        /// <summary>El rastro de tinta que deja la pasada.</summary>
        private void TrailSmoke(float front)
        {
            if (front < 3f || _chargeTime < _nextChargeSmoke)
            {
                return;
            }

            _nextChargeSmoke = _chargeTime + 0.05f;
            float side = Random.Range(-0.85f, 0.85f) * ChargeWidth * ChargeSpread(front);
            InkFx.Instance?.Smoke(ChargePoint(front - Random.Range(1f, 4f), side, Random.Range(0.6f, 2f)), 1, 0.3f,
                new Vector2(0.4f, 0.8f), new Vector2(0.5f, 0.9f), _chargeForward * 3f, InkFx.Hex(0x6A5A86));
        }

        /// <summary>
        /// Dónde va el cuervo <paramref name="index"/> durante la oleada (si no la hay, o aún no ha dejado el corro o la caza,
        /// devuelve <paramref name="flockPosition"/>). El aleteo es el suyo de siempre, a rachas y planeando entre medias.
        /// </summary>
        private Vector3 ChargePosition(int index, Vector3 flockPosition, ref float flap)
        {
            if (!_charging || index >= _chargeBirds.Length)
            {
                return flockPosition;
            }

            ref ChargeBird bird = ref _chargeBirds[index];
            float dt = Time.deltaTime;
            if (bird.ReturnTime >= 0f)
            {
                bird.ReturnTime += dt;
                if (bird.ReturnTime >= bird.ReturnDuration)
                {
                    return flockPosition;
                }

                // Vuela hacia donde estará su sitio cuando llegue, no detrás de él.
                Vector3 home = OrbitPoint(index, bird.ReturnDuration - bird.ReturnTime, out Vector3 homeVelocity);
                return Glide(bird.From, bird.Velocity, home, homeVelocity, bird.ReturnDuration, bird.ReturnTime / bird.ReturnDuration);
            }

            Vector3 position = ChargeSlot(index, out float along);
            if (!bird.Left)
            {
                // Sigue en el corro hasta que le toca salir para llegar a la vez que los demás: primero los que están lejos.
                float needed = bird.Hurry * GlideTime(flockPosition, _birdVelocity[index], position, _chargeForward * ChargeSpeedStart, ChargeGatherSpeed);
                if (!_chargeLoose && _chargeGather - _chargeTime > Mathf.Max(needed, ChargeGatherMin * 0.5f))
                {
                    return flockPosition;
                }

                bird.Left = true;
                bird.From = _birds[index].Body.position;
                bird.Velocity = _birdVelocity[index];
                bird.LeftAt = _chargeTime - dt;
            }

            flap = float.NaN;
            if (!_chargeLoose)
            {
                // Llega a su sitio ya lanzado hacia delante, a la velocidad de la pasada: sin parones ni acelerones.
                float duration = Mathf.Max(0.1f, _chargeGather - bird.LeftAt);
                Vector3 coming = Glide(bird.From, bird.Velocity, position, _chargeForward * ChargeSpeedStart, duration, Mathf.Clamp01((_chargeTime - bird.LeftAt) / duration));
                coming.y = Mathf.Max(coming.y, _street.Layout.GroundHeight(coming.x, coming.z) + 2.6f);
                return coming;
            }

            if (along >= _chargeReach)
            {
                bird.ReturnTime = 0f;
                bird.From = position;
                bird.Velocity = _birdVelocity[index];
                bird.ReturnDuration = ChargeReturnMin;
                for (int pass = 0; pass < 4; pass++)
                {
                    Vector3 home = OrbitPoint(index, bird.ReturnDuration, out Vector3 homeVelocity);
                    float time = GlideTime(position, bird.Velocity, home, homeVelocity, ChargeReturnSpeed);
                    bird.ReturnDuration = Mathf.Clamp(0.5f * (bird.ReturnDuration + time), ChargeReturnMin, ChargeReturnMax);
                }
            }

            return position;
        }

        /// <summary>Su sitio en el corro dentro de <paramref name="ahead"/> segundos y la velocidad que llevará.</summary>
        private Vector3 OrbitPoint(int index, float ahead, out Vector3 velocity)
        {
            const float step = 0.1f;
            Vector3 point = OrbitPoint(index, ahead);
            velocity = (OrbitPoint(index, ahead + step) - point) / step;
            return point;
        }

        /// <summary>El sitio del cuervo en la pasada ahora mismo; <paramref name="along"/>, lo que va por delante del jugador (m).</summary>
        private Vector3 ChargeSlot(int index, out float along)
        {
            ChargeBird bird = _chargeBirds[index];
            float seed = _birds[index].Seed;
            float radius = ChargeWidth;
            along = _chargeFront - bird.Tail - radius * (1f - Mathf.Sqrt(1f - bird.Side * bird.Side));
            float side = bird.Side * radius * ChargeSpread(along) + 0.35f * Mathf.Sin(Time.time * 2.6f + seed * 3f);

            // Sobre el jugador van altos, para no pasarle por la cara; luego bajan a la altura de la gente.
            float low = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-2f, 11f, along));
            float height = Mathf.Lerp(3.4f + 0.6f * bird.Height, bird.Height, low) + 0.25f * Mathf.Sin(Time.time * 3.4f + seed * 5f);
            Vector3 point = ChargePoint(along, side, height);

            // El jugador puede haberse metido en el camino: también ahí le pasan por encima.
            if (_chargeEye != null)
            {
                Vector3 eye = _chargeEye.position;
                float near = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.5f, 6f, Vector2.Distance(new Vector2(eye.x, eye.z), new Vector2(point.x, point.z))));
                point.y = Mathf.Lerp(point.y, Mathf.Max(point.y, eye.y + 1.4f + 0.4f * bird.Height), near);
            }

            return point;
        }

        /// <summary>Segundos que pide ese vuelo en curva (ver <see cref="Glide"/>) para ir a <paramref name="speed"/> m/s de media.</summary>
        private static float GlideTime(Vector3 from, Vector3 fromVelocity, Vector3 to, Vector3 toVelocity, float speed)
        {
            const int steps = 10;
            float time = Vector3.Distance(from, to) / speed;
            for (int pass = 0; pass < 3; pass++)
            {
                // Cuanto más dura, más larga es la curva: en tres pasadas ya casi no cambia.
                float length = 0f;
                Vector3 last = from;
                for (int i = 1; i <= steps; i++)
                {
                    Vector3 point = Glide(from, fromVelocity, to, toVelocity, time, i / (float)steps);
                    length += Vector3.Distance(last, point);
                    last = point;
                }

                time = length / speed;
            }

            return time;
        }

        /// <summary>
        /// Vuelo en curva de <paramref name="from"/> a <paramref name="to"/> en <paramref name="duration"/> segundos, saliendo y
        /// llegando a esas velocidades (curva de Hermite; <paramref name="t"/>, de 0 a 1).
        /// </summary>
        private static Vector3 Glide(Vector3 from, Vector3 fromVelocity, Vector3 to, Vector3 toVelocity, float duration, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return (2f * t3 - 3f * t2 + 1f) * from + (t3 - 2f * t2 + t) * duration * fromVelocity
                   + (3f * t2 - 2f * t3) * to + (t3 - t2) * duration * toVelocity;
        }

        /// <summary>Salen apretados y se abren hasta el ancho entero en los primeros metros.</summary>
        private static float ChargeSpread(float along) => Mathf.Lerp(0.6f, 1f, Mathf.InverseLerp(0f, 10f, along));

        /// <summary>Un punto de la pasada: metros hacia delante, hacia la derecha y sobre el suelo, sin meterse en las fachadas.</summary>
        private Vector3 ChargePoint(float along, float side, float height)
        {
            Vector3 point = _chargeOrigin + _chargeForward * along + Vector3.Cross(Vector3.up, _chargeForward) * side;
            if (_chargeWalled)
            {
                point.x = Mathf.Clamp(point.x, _chargeStreet.xMin + ChargeWallMargin, _chargeStreet.xMax - ChargeWallMargin);
                point.z = Mathf.Clamp(point.z, _chargeStreet.yMin + ChargeWallMargin, _chargeStreet.yMax - ChargeWallMargin);
            }

            point.y = _street.Layout.GroundHeight(point.x, point.z) + height;
            return point;
        }

        /// <summary>Muchas alas a la vez, hechas por código: ruido sordo troceado por varios aleteos que no van a la par.</summary>
        private static AudioClip WingsClip()
        {
            const int rate = 22050;
            const float seconds = 5f;
            var samples = new float[Mathf.CeilToInt(rate * seconds)];
            var random = new System.Random(11);
            float smooth = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                float time = i / (float)rate;
                smooth += ((float)random.NextDouble() * 2f - 1f - smooth) * 0.16f;
                float beat = 0f;
                for (int wing = 0; wing < 4; wing++)
                {
                    beat += Mathf.Pow(0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * (8.3f + 1.7f * wing) * time + wing * 1.9f), 3f);
                }

                float envelope = Mathf.Clamp01(time / 1.2f) * Mathf.Clamp01((seconds - time) / 2.5f);
                samples[i] = Mathf.Clamp(smooth * (0.35f + 0.8f * beat) * envelope * 1.3f, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create("Aleteo", samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        /// <summary>En la ficha de la bandada: la tecla Q y, debajo, lo que falta para poder lanzarla.</summary>
        private void DrawCharge(Vector2 center, float alpha, float u)
        {
            float readiness = Mathf.Clamp01(1f - (_chargeReady - Time.time) / ChargeCooldown);
            bool usable = readiness >= 1f && Arsenal.Instance != null && Arsenal.Instance.HoldsMagic;
            Vector2 key = ChargeKey(center, u);
            if (_chargePulse > 0f)
            {
                // Al lanzarla y al volver a estar lista: un destello en la tecla.
                HudPainter.Glow(key, Vector2.one * (70f + 60f * (1f - _chargePulse)) * u, HudPainter.WithAlpha(HudPainter.Violet, _chargePulse * alpha), 1f);
            }

            Color border = HudPainter.WithAlpha(usable ? HudPainter.Violet : HudPainter.Bone, (usable ? 0.8f : 0.3f) * alpha);
            HudPainter.Medal(key, 24f * (1f + 0.35f * _chargePulse) * u, HudPainter.MedalFace,
                Color.Lerp(border, HudPainter.WithAlpha(HudPainter.Crimson, alpha), _chargeDenied));
            if (readiness < 1f)
            {
                HudPainter.Bar(center + new Vector2(-26f, 37f) * u, 52f * u, readiness, 3f * u, Color.Lerp(HudPainter.Violet, HudPainter.Crimson, _chargeDenied), alpha);
            }
        }

        private void DrawChargeText(Vector2 center, float alpha, float u)
        {
            bool usable = Time.time >= _chargeReady && Arsenal.Instance != null && Arsenal.Instance.HoldsMagic;
            Vector2 key = ChargeKey(center, u);
            HudPainter.Text(new Rect(key.x - 15f * u, key.y - 11f * u, 30f * u, 22f * u), "Q", 14f, TextAnchor.MiddleCenter,
                HudPainter.WithAlpha(HudPainter.Bone, (usable ? 0.95f : 0.45f) * alpha), FontStyle.Bold, 0f);

            // Los que se lleva esta oleada, al lado del total.
            if (_chargeTally > 0f && LastChargeKills > 0)
            {
                HudPainter.Text(new Rect(center.x + 40f * u + HudPainter.Measure(HuntKills.ToString(), 32f, FontStyle.Bold).x + 14f * u, center.y - 8f * u, 160f * u, 40f * u),
                    $"+{LastChargeKills}", 24f, TextAnchor.MiddleLeft, HudPainter.WithAlpha(HudPainter.Violet, Mathf.Clamp01(_chargeTally) * alpha), FontStyle.Bold);
            }
        }

        /// <summary>Apaga poco a poco los avisos de la ficha y avisa cuando la oleada vuelve a estar lista.</summary>
        private void UpdateChargeHud()
        {
            float dt = Time.deltaTime;
            _chargePulse = Mathf.MoveTowards(_chargePulse, 0f, dt * 1.8f);
            _chargeDenied = Mathf.MoveTowards(_chargeDenied, 0f, dt * 3f);
            _chargeTally = Mathf.MoveTowards(_chargeTally, 0f, dt);
            bool ready = Time.time >= _chargeReady;
            if (ready && !_chargeWasReady && ChargeUnlocked)
            {
                _chargePulse = 1f;
            }

            _chargeWasReady = ready;
        }

        /// <summary>La tecla, en la esquina de la ficha; si aún no se puede, tiembla.</summary>
        private Vector2 ChargeKey(Vector2 center, float u) =>
            center + new Vector2(-0.46f, -0.46f) * 58f * u + new Vector2(4f * _chargeDenied * Mathf.Sin(Time.time * 55f) * u, 0f);
    }
}
