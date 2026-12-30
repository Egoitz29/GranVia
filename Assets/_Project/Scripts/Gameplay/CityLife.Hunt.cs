using System.Collections.Generic;
using GranVia.Crowd;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using Random = UnityEngine.Random;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La bandada de la Muerte (la mejora «Bandada de la Muerte» del árbol; en el <see cref="Laboratorio"/>, también con su
    /// casilla): las tres primeras bandadas se vuelven
    /// cuervos de tinta que hacen corro sobre el jugador y van cazando solos, de uno en uno, por toda la calle. Cada nivel de la mejora
    /// trae más bandadas, y con cada cuervo de más se caza más a menudo (ver <see cref="HuntPace"/>). La presa es la que más puntúa:
    /// quien está más solo y, entre los igual de solos, quien está más cerca del jugador (ver <see cref="PreyScoring"/>, con los pesos).
    /// Para que se entienda qué pasa:
    ///  1. aviso: el cuervo se para en el aire, callado y sin marca en el suelo;
    ///  2. picado: el cuervo baja en curva con las alas recogidas;
    ///  3. caza: la presa sale despedida con una salpicadura de tinta y el cuervo vuelve al corro.
    /// </summary>
    public sealed partial class CityLife
    {
        /// <summary>Bandadas que se vuelven cuervos cazadores (las mismas que siguen a la Muerte con la ciudad medio muerta).</summary>
        private const int HuntFlocks = 3;

        /// <summary>Las que puede llegar a añadir el árbol, y todas las de cuervos juntas (van seguidas, las primeras).</summary>
        private const int ExtraFlocks = 10;

        private const int CrowFlocks = HuntFlocks + ExtraFlocks;

        /// <summary>Los cuervos que trae la bandada con el primer nivel.</summary>
        public const int BaseCrows = HuntFlocks * BirdsPerFlock;

        /// <summary>Segundos entre cazas con el primer nivel de la mejora.</summary>
        public const float UpgradeInterval = 0.6f;

        private const float MarkDuration = 0.5f;
        private const float ReturnDuration = 1.7f;
        private const float HuntHeight = 13f;

        /// <summary>Hasta dónde (m) de la presa caen los de más.</summary>
        private const float ExtraPreyRadius = 2.5f;

        /// <summary>Menos de esto (s) entre dos búsquedas de presa no pasa: con muchas cazas, varias salen de la misma lista.</summary>
        private const float SearchEvery = 0.25f;

        /// <summary>Lo que se adelanta (s) la búsqueda a la caza, para no tener que esperarla.</summary>
        private const float SearchLead = 0.1f;

        /// <summary>Una lista más vieja que esto (s) ya no vale: la gente se ha movido.</summary>
        private const float SearchFresh = 0.6f;

        /// <summary>Cazas que pueden salir en un mismo frame y tiempo (s) que se puede recuperar tras un tirón.</summary>
        private const int MaxHuntsPerFrame = 4;

        private const float HuntCatchUp = 0.1f;

        /// <summary>A partir de estos metros es una caza lejana: vuela por alto y más deprisa, y sin humo, que no se vería.</summary>
        private const float FarHunt = 60f;
        private const float FarSpeed = 70f;
        private const float FarMaxDuration = 6f;
        private const float FarRise = 14f;

        private static readonly List<Vector4> _nearPrey = new List<Vector4>();

        /// <summary>Encendida: en la partida, si se ha comprado la mejora; en el laboratorio, también desde el panel F1.</summary>
        public static bool HuntEnabled;

        /// <summary>Segundos entre cazas con los cuervos de serie; con más, menos (ver <see cref="HuntPace"/>).</summary>
        public static float HuntInterval = 1.2f;

        /// <summary>Cómo se elige a la presa.</summary>
        public static PreyScoring HuntScoring = PreyScoring.Default;

        public static float HuntDiveSpeed = 25f;

        /// <summary>Segundos entre cazas que da la mejora del árbol (0 = sin comprar).</summary>
        private static float _upgradeInterval;

        /// <summary>Gente de más que cae junto a cada presa (la mejora de zona de la magia).</summary>
        private static int _extraPrey;

        /// <summary>Cuervos que añade el árbol a los <see cref="BaseCrows"/> de serie.</summary>
        private static int _extraCrows;

        /// <summary>Los cuervos que cazan ahora.</summary>
        private static int Crows => BaseCrows + _extraCrows;

        /// <summary>Cuánto más a menudo se caza con <paramref name="crows"/> cuervos que con los de serie: cada uno mantiene su ritmo.</summary>
        public static float HuntPace(int crows) => crows / (float)BaseCrows;

        /// <summary>Peatones cazados por la bandada (para medir el ritmo; se guarda con la partida y no sale en pantalla).</summary>
        public static int HuntKills { get; private set; }

        private enum HuntState
        {
            Flock,
            Mark,
            Dive,
            Return,
        }

        private struct Hunter
        {
            public HuntState State;
            public float Time;
            public float Duration;
            public Vector3 From;
            public Vector3 Point;
            public Entity Prey;
        }

        private readonly Hunter[] _hunters = new Hunter[CrowFlocks * BirdsPerFlock];
        private float _huntBlend;
        private readonly List<Entity> _hunted = new List<Entity>();
        private CrowdPreyFinder _preyFinder;
        private int _nextPrey; // Por dónde va la lista de presas.
        private float _searchedAt = float.NegativeInfinity; // Cuándo se pidió la última búsqueda.
        private float _foundAt = float.NegativeInfinity; // De cuándo es la lista que hay.
        private float _nextHunt;

        /// <summary>0..1: cuánto se han vuelto cuervos cazadores (sube y baja en dos segundos al encender o apagar).</summary>
        private float HuntBlend => _huntBlend;

        /// <summary>
        /// Lo que manda el árbol de mejoras: <paramref name="crows"/> cuervos (0 = sin bandada), la espera de la magia
        /// (<paramref name="wait"/>) y la gente de más que cae con cada presa. Se llama con cada compra: en el laboratorio solo cuenta si ha cambiado, para no pisar la casilla ni los ajustes del panel.
        /// </summary>
        public static void ApplyUpgrade(int crows, float wait, int extraPrey)
        {
            float interval = crows > 0 ? UpgradeInterval * wait : 0f;
            _extraCrows = Mathf.Clamp(crows - BaseCrows, 0, ExtraFlocks * BirdsPerFlock);
            _extraPrey = extraPrey;
            if (Laboratorio.Active && Mathf.Approximately(interval, _upgradeInterval))
            {
                return;
            }

            _upgradeInterval = interval;
            HuntEnabled = interval > 0f;
            if (HuntEnabled)
            {
                HuntInterval = interval;
            }
        }

        /// <summary>Al cargar una partida: los que ya había cazado la bandada.</summary>
        public static void RestoreHuntKills(int kills) => HuntKills = Mathf.Max(0, kills);

        private void UpdateHuntBlend()
        {
            _huntBlend = Mathf.MoveTowards(_huntBlend, HuntEnabled ? 1f : 0f, Time.deltaTime / 2f);
        }

        private void CreateHunters()
        {
            HuntKills = 0;
            _preyFinder = new CrowdPreyFinder();
            for (int i = 0; i < _hunters.Length; i++)
            {
                _hunters[i] = new Hunter { State = HuntState.Flock };
            }
        }

        private void DestroyHunters()
        {
            _preyFinder?.Dispose();
            _preyFinder = null;
        }

        /// <summary>Pide presas con algo de adelanto y, cuando toca, manda a cazar. Con más cuervos toca más a menudo.</summary>
        private void StartHunts(Transform eye)
        {
            if (_preyFinder.Collect())
            {
                _nextPrey = 0;
                _foundAt = _searchedAt;
            }

            if (_charging || _huntBlend < 0.95f || Time.timeScale <= 0f)
            {
                return;
            }

            // Como el aura: con el árbol abierto o en una escena del final no caza (el panel del laboratorio sí deja, para probar).
            if (GameInput.Cinematic || (GameInput.MenuOpen && !Laboratorio.Active))
            {
                return;
            }

            if (!_preyFinder.Busy && Time.time >= _nextHunt - SearchLead && Time.time - _searchedAt >= SearchEvery)
            {
                ListHunted();
                if (_preyFinder.Request(eye.position, _hunted, HuntScoring))
                {
                    _searchedAt = Time.time;
                }
            }

            for (int i = 0; i < MaxHuntsPerFrame && Time.time >= _nextHunt; i++)
            {
                if (!StartHunt(eye))
                {
                    return; // Sin presa o sin cuervo libre: en cuanto haya.
                }

                float wait = HuntInterval / HuntPace(Crows) * Random.Range(0.75f, 1.25f);
                _nextHunt = Mathf.Max(_nextHunt, Time.time - HuntCatchUp) + wait;
            }
        }

        /// <summary>Manda al cuervo libre más cercano a por la presa que más puntúa.</summary>
        private bool StartHunt(Transform eye)
        {
            if (!NextPrey(eye, out Entity prey, out float3 feet))
            {
                return false;
            }

            int best = -1;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < Crows; i++)
            {
                if (_hunters[i].State != HuntState.Flock)
                {
                    continue;
                }

                float distance = math.distancesq(_birdPosition[i], feet);
                if (distance < bestDistance)
                {
                    best = i;
                    bestDistance = distance;
                }
            }

            if (best < 0)
            {
                return false;
            }

            _nextPrey++;
            Hunter hunter = _hunters[best];
            hunter.State = HuntState.Mark;
            hunter.Time = 0f;
            hunter.Duration = MarkDuration;
            hunter.Prey = prey;
            hunter.Point = (Vector3)feet + Vector3.up * 1.1f;
            hunter.From = _birdPosition[best];
            _hunters[best] = hunter;
            return true;
        }

        /// <summary>Los que ya tienen un cuervo yendo a por ellos.</summary>
        private void ListHunted()
        {
            _hunted.Clear();
            foreach (Hunter hunter in _hunters)
            {
                if (hunter.State == HuntState.Mark || hunter.State == HuntState.Dive)
                {
                    _hunted.Add(hunter.Prey);
                }
            }
        }

        /// <summary>
        /// La primera de la lista que sigue valiendo: viva, sin marcar, sin otro cuervo detrás y sin haberse pegado al jugador
        /// desde que se buscó. Se queda apuntada en <see cref="_nextPrey"/> hasta que alguien va a por ella.
        /// </summary>
        private bool NextPrey(Transform eye, out Entity prey, out float3 feet)
        {
            prey = Entity.Null;
            feet = default;
            if (Time.time - _foundAt > SearchFresh || _nextPrey >= _preyFinder.Found.Count)
            {
                return false;
            }

            ListHunted();
            for (; _nextPrey < _preyFinder.Found.Count; _nextPrey++)
            {
                prey = _preyFinder.Found[_nextPrey].Agent;
                if (!_hunted.Contains(prey) && CrowdCommands.IsUnmarked(prey) && CrowdCommands.TryGetLivingAgentPosition(prey, out feet)
                    && math.distance(feet.xz, ((float3)eye.position).xz) >= HuntScoring.PlayerGap)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Lo que tarda un vuelo de <paramref name="distance"/> metros: los lejanos van más deprisa y con un tope.</summary>
        private static float FlightDuration(float distance) => distance < FarHunt
            ? Mathf.Clamp(distance / HuntDiveSpeed, 0.45f, FarHunt / HuntDiveSpeed)
            : Mathf.Min(FarHunt / HuntDiveSpeed + (distance - FarHunt) / FarSpeed, FarMaxDuration);

        /// <summary>0..1: lo lejana que es una caza; sube el vuelo para pasar por encima de la calle.</summary>
        private static float Farness(Vector3 from, Vector3 to) => Mathf.InverseLerp(FarHunt * 0.5f, FarHunt * 2f, Vector3.Distance(from, to));

        /// <summary>
        /// Dónde va el cuervo <paramref name="index"/> si está cazando (si no, devuelve <paramref name="flockPosition"/>).
        /// <paramref name="flap"/>: aleteo forzado (NaN = el de la bandada).
        /// </summary>
        private Vector3 HuntPosition(int index, Vector3 flockPosition, out float flap)
        {
            flap = float.NaN;
            if (index >= _hunters.Length)
            {
                return flockPosition;
            }

            Hunter hunter = _hunters[index];
            if (hunter.State == HuntState.Flock)
            {
                return flockPosition;
            }

            hunter.Time += Time.deltaTime;
            Vector3 position = flockPosition;
            switch (hunter.State)
            {
                case HuntState.Mark:
                {
                    // Se para en el aire, aleteando rápido, y sube un poco: el aviso.
                    float t = Mathf.Clamp01(hunter.Time / hunter.Duration);
                    position = Vector3.Lerp(hunter.From, hunter.From + Vector3.up * 1.5f, Mathf.SmoothStep(0f, 1f, t));
                    flap = Mathf.Sin(Time.time * 34f + index) * 1f;
                    if (t >= 1f)
                    {
                        hunter.State = HuntState.Dive;
                        hunter.Time = 0f;
                        hunter.From = position;
                        hunter.Duration = FlightDuration(Vector3.Distance(position, hunter.Point));
                    }

                    break;
                }

                case HuntState.Dive:
                {
                    if (CrowdCommands.TryGetLivingAgentPosition(hunter.Prey, out float3 feet))
                    {
                        hunter.Point = (Vector3)feet + Vector3.up * 1.1f; // La sigue si corre.
                    }

                    float t = Mathf.Clamp01(hunter.Time / hunter.Duration);
                    float eased = t * t * (1.6f - 0.6f * t); // Acelera al bajar.
                    // Curva: primero avanza alto y luego cae encima, como un ave de presa.
                    // De lejos, va casi todo el camino por alto y solo cae al final.
                    float far = Farness(hunter.From, hunter.Point);
                    Vector3 control = Vector3.Lerp(hunter.From, new Vector3(hunter.Point.x, hunter.From.y, hunter.Point.z), Mathf.Lerp(0.55f, 0.8f, far))
                        + Vector3.up * (FarRise * far);
                    position = Bezier(hunter.From, control, hunter.Point, eased);
                    flap = far > 0f && t < 0.7f ? Mathf.Sin(Time.time * 22f + index) * 0.9f : 0.45f; // Al caer, alas recogidas en uve.
                    if (t >= 1f)
                    {
                        Strike(hunter, position);
                        hunter.State = HuntState.Return;
                        hunter.Time = 0f;
                        hunter.Duration = Mathf.Max(ReturnDuration, FlightDuration(Vector3.Distance(position, flockPosition)));
                        hunter.From = position;
                    }

                    break;
                }

                case HuntState.Return:
                {
                    float t = Mathf.Clamp01(hunter.Time / hunter.Duration);
                    Vector3 rise = hunter.From + Vector3.up * 3f + (hunter.From - hunter.Point).normalized * 2f;
                    float far = Farness(hunter.From, flockPosition);
                    rise = Vector3.Lerp(rise, Vector3.Lerp(hunter.From, flockPosition, 0.3f) + Vector3.up * (HuntHeight + FarRise), far);
                    position = Bezier(hunter.From, rise, flockPosition, Mathf.SmoothStep(0f, 1f, t));
                    flap = Mathf.Sin(Time.time * 22f + index) * 0.9f;
                    if (t >= 1f)
                    {
                        hunter.State = HuntState.Flock;
                    }

                    break;
                }
            }

            _hunters[index] = hunter;
            return position;
        }

        /// <summary>Hasta dónde (m) de la presa y cuánto después (s) una muerte por magia es de esa caza: los de más y sus contagiados.</summary>
        private const float QuietRadius = 6f;

        private const float QuietTime = 0.15f;

        /// <summary>Las últimas cazas: dónde (xyz) y cuándo (w).</summary>
        private static readonly Vector4[] _quietHunts = new Vector4[8];

        private static int _nextQuiet;

        /// <summary>Si quien acaba de morir ahí por la magia es de un cuervo que caza por su cuenta: esas muertes no suenan (las de la oleada sí).</summary>
        internal static bool QuietDeath(Vector3 position)
        {
            foreach (Vector4 hunt in _quietHunts)
            {
                float since = Time.time - hunt.w;
                float x = position.x - hunt.x, z = position.z - hunt.z;
                if (hunt.w > 0f && since >= 0f && since < QuietTime && x * x + z * z < QuietRadius * QuietRadius)
                {
                    return true;
                }
            }

            return false;
        }

        private void Strike(Hunter hunter, Vector3 point)
        {
            Vector3 dive = hunter.Point - hunter.From;
            Vector3 push = Vector3.ProjectOnPlane(dive, Vector3.up).normalized * 6f + Vector3.up * 2.5f;
            if (!CrowdCommands.TryGetLivingAgentPosition(hunter.Prey, out _) || !CrowdCommands.KillWithImpact(hunter.Prey, point, push, infects: true))
            {
                return; // Ya estaba muerta: el cuervo pasa de largo.
            }

            _quietHunts[_nextQuiet] = new Vector4(point.x, point.y, point.z, Time.time);
            _nextQuiet = (_nextQuiet + 1) % _quietHunts.Length;
            HuntKills++;
            if (_extraPrey > 0)
            {
                HuntKills += Mathf.Min(_extraPrey, CrowdCommands.CollectLivingInRadius(point, ExtraPreyRadius, _nearPrey));
                CrowdCommands.KillInRadius(point, ExtraPreyRadius, bloodless: true, maxVictims: _extraPrey, infects: true);
            }

            Camera view = Camera.main;
            if (view != null && Vector3.Distance(point, view.transform.position) > FarHunt)
            {
                return;
            }

            InkFx.Instance?.Smoke(point, 3, 0.25f, new Vector2(0.25f, 0.5f), new Vector2(0.5f, 0.9f), Vector3.up * 0.6f, InkFx.Hex(0x6A5A86));
        }

        private static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, float t)
        {
            float u = 1f - t;
            return u * u * a + 2f * u * t * b + t * t * c;
        }
    }
}
