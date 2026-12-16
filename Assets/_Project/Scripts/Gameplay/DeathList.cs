using System;
using System.Collections.Generic;
using System.Globalization;
using GranVia.Crowd;
using GranVia.Environment;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using Random = UnityEngine.Random;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La Lista: los encargos de la Muerte, uno detrás de otro, con su reloj de arena.
    ///  - Nombre: alguien con nombre y apellidos, señalado con un haz de luz, al que hay que llegar a tiempo.
    ///  - Siega: tantos muertos en tantos segundos.
    ///  - Lugar: tantos muertos junto a la fuente, un quiosco, una parada...
    ///  - Cadena: que la marca llegue a tal eslabón (cuando ya hay contagio).
    /// Cumplirlos da almas (según lo que se gana en ese momento) y un sello; cada sello sube para siempre
    /// las almas por muerte. Cada cinco seguidos llega el Frenesí: un rato de almas dobles.
    ///
    /// Además, la torre da una campanada por cada doceavo de ciudad apagado, y cada hora es otro sello.
    /// </summary>
    [DefaultExecutionOrder(75)]
    public sealed class DeathList : MonoBehaviour
    {
        private enum Kind { Name, Reap, Place, Chain }

        private enum State { Idle, Active, Done, Failed }

        /// <summary>Lo que sube cada sello las almas por muerte.</summary>
        private const double SealBonus = 0.02;

        private const int FrenzyEvery = 5;
        private const float FrenzySeconds = 20f;
        private const float PlaceRadius = 15f;

        private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

        private static readonly string[] Women =
        {
            "Remedios", "Encarna", "Maruja", "Pilar", "Consuelo", "Amparo", "Herminia", "Loli", "Dolores", "Fuensanta",
            "Visitación", "Angustias", "Puri", "Milagros", "Rocío", "Casilda", "Socorro", "Nieves", "Virtudes", "Jacinta",
        };

        private static readonly string[] Men =
        {
            "Eustaquio", "Paco", "Anselmo", "Manolo", "Fermín", "Aurelio", "Ramiro", "Julián", "Evaristo", "Nicanor",
            "Severino", "Chema", "Faustino", "Gregorio", "Leandro", "Tomás", "Valentín", "Hilario", "Cosme", "Ventura",
        };

        private static readonly string[] Surnames =
        {
            "Paredes", "Calleja", "Ruiz", "del Pozo", "Sepúlveda", "Camposanto", "Nicho", "Hoyos", "Cordero", "Tejada",
            "Losa", "Buendía", "Salvatierra", "Quintanilla", "Postigo", "Delgado", "Cantalapiedra", "Ceniceros", "Manso", "Tardón",
        };

        private static readonly string[] Errands =
        {
            "iba a por el pan", "cinco minutos tarde, como siempre", "ha dejado el puchero al fuego", "juega a la lotería cada jueves",
            "«mañana empiezo el gimnasio»", "cruza sin mirar", "nunca leyó las condiciones", "debe dos cafés",
            "tiene cita a las cinco", "se ríe de los horóscopos", "silba pasodobles", "no avisó en casa",
            "colecciona sellos", "estrena zapatos", "jura que deja de fumar", "discutía por el aparcamiento",
            "llevaba paraguas, por si acaso", "dice que hoy no es su día",
        };

        private static readonly string[] DoneLines =
        {
            "Puntual.", "Uno menos en la lista.", "Firmado y sellado.", "Ni se ha enterado.", "Como un reloj.",
        };

        private static readonly string[] FailLines =
        {
            "Se te ha escapado. Volverá a la lista.", "Tarde. Hoy ha tenido suerte.", "El reloj ha ganado esta vez.",
        };

        private static readonly string[] Hours =
        {
            "la UNA", "las DOS", "las TRES", "las CUATRO", "las CINCO", "las SEIS", "las SIETE", "las OCHO", "las NUEVE",
            "las DIEZ", "las ONCE", "las DOCE",
        };

        private static readonly Color Ink = new Color(0.16f, 0.11f, 0.08f);
        private static readonly Color RedInk = new Color(0.62f, 0.08f, 0.07f);
        private static readonly Color SoulBlue = new Color(0.62f, 0.85f, 1f);
        private static readonly Color Gold = new Color(1f, 0.78f, 0.36f);

        [Tooltip("Segundos entre un encargo y el siguiente.")]
        [SerializeField, Min(0.5f)] private float pause = 3.5f;

        // Encargo en curso.
        private State _state = State.Idle;
        private Kind _kind;
        private float _stateTime;
        private float _limit;
        private int _goal;
        private int _progress;
        private double _reward;
        private string _title;
        private string _detail;
        private string _order;
        private string _closing;
        private Entity _target;
        private Vector3 _targetPosition;
        private Vector3 _place;
        private Kind _lastKind = Kind.Reap;

        // Progreso.
        private int _streak;
        private float _frenzyUntil = -1f;
        private int _hour = -1;
        private float _quietUntil;
        private bool _started;
        private float _killRate;
        private int _deathsThisFrame;
        private int _longestChainSeen;

        private CrowdBloodEventSystem _events;
        private FirstPersonPlayer _player;
        private StreetDresser _dresser;
        private StreetSounds _sounds;
        private LineRenderer _beam;
        private LineRenderer _ring;
        private Material _lineMaterial;
        private Texture2D _paper;
        private GUIStyle _style;
        private string _banner;
        private string _bannerDetail;
        private float _bannerTime = -100f;

        public static DeathList Instance { get; private set; }

        /// <summary>Sellos conseguidos en la partida.</summary>
        public int Seals { get; private set; }

        /// <summary>Encargos cumplidos en la partida.</summary>
        public int Completed { get; private set; }

        public bool InFrenzy => Time.time < _frenzyUntil;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateInstance()
        {
            if (FindAnyObjectByType<DeathList>() == null)
            {
                new GameObject(nameof(DeathList)).AddComponent<DeathList>();
            }
        }

        private void Awake()
        {
            Instance = this;
            _sounds = new StreetSounds(gameObject);
            StartCoroutine(_sounds.Build());
            _paper = PaintPaper(330, 150);
            _lineMaterial = new Material(Shader.Find("Sprites/Default")) { name = "Haz de la Lista" };
            _beam = Line("Haz", false);
            _ring = Line("Círculo", true);
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }

            Destroy(_paper);
            Destroy(_lineMaterial);
        }

        // ------------------------------------------------------------ Guardar y empezar de cero

        public void LoadState(int seals, int completed)
        {
            Seals = Mathf.Max(0, seals);
            Completed = Mathf.Max(0, completed);
            _started = true;
            _streak = 0;
            _hour = -1;
            _quietUntil = Time.time + 2f; // Los muertos de la partida guardada no son campanadas.
            ApplyBonus();
        }

        public void ResetRun()
        {
            Seals = 0;
            Completed = 0;
            _streak = 0;
            _hour = -1;
            _started = false;
            _frenzyUntil = -1f;
            _longestChainSeen = 0;
            _killRate = 0f;
            SetState(State.Idle);
            ApplyBonus();
        }

        private void ApplyBonus()
        {
            if (SoulBank.Instance != null)
            {
                SoulBank.Instance.Multiplier = (1.0 + SealBonus * Seals) * (InFrenzy ? 2.0 : 1.0);
            }
        }

        // ------------------------------------------------------------ Marcha

        private void LateUpdate()
        {
            if (_player == null)
            {
                _player = FindAnyObjectByType<FirstPersonPlayer>();
            }

            if (_dresser == null)
            {
                _dresser = FindAnyObjectByType<StreetEnvironment>()?.Dresser;
            }

            CountDeaths();
            ApplyBonus();
            bool ending = GameEnding.Instance != null && GameEnding.Instance.IsOver;
            if (!ending)
            {
                StrikeHours();
            }

            if (ending || _player == null || !CrowdCommands.TryGetPopulation(out CrowdPopulation population) || population.Spawned <= 0)
            {
                if (_state != State.Idle)
                {
                    SetState(State.Idle);
                }

                ShowMarkers(false);
                return;
            }

            _stateTime += GameInput.MenuOpen ? 0f : Time.deltaTime; // Con el árbol abierto el reloj de arena se para.
            switch (_state)
            {
                case State.Idle:
                    _started |= population.Dead >= 3; // Primero, que se aprenda a segar.
                    if (_started && _stateTime > pause && population.Alive > 10)
                    {
                        Propose(population);
                    }

                    break;

                case State.Active:
                    Follow();
                    break;

                default:
                    if (_stateTime > 2.6f)
                    {
                        SetState(State.Idle);
                    }

                    break;
            }

            ShowMarkers(_state == State.Active && (_kind == Kind.Name || _kind == Kind.Place));
        }

        private void CountDeaths()
        {
            _deathsThisFrame = 0;
            if (_events == null)
            {
                World world = World.DefaultGameObjectInjectionWorld;
                _events = world != null && world.IsCreated ? world.GetExistingSystemManaged<CrowdBloodEventSystem>() : null;
                if (_events == null)
                {
                    return;
                }
            }

            bool counting = _state == State.Active;
            NativeArray<CrowdBloodEvent> events = _events.GetEvents();
            for (int i = 0; i < events.Length; i++)
            {
                if (events[i].IsStain)
                {
                    continue;
                }

                _deathsThisFrame++;
                int generation = events[i].Generation;
                _longestChainSeen = Mathf.Max(_longestChainSeen, generation);
                if (!counting)
                {
                    continue;
                }

                if (_kind == Kind.Reap)
                {
                    _progress++;
                }
                else if (_kind == Kind.Chain)
                {
                    _progress = Mathf.Max(_progress, generation);
                }
                else if (_kind == Kind.Place)
                {
                    float dx = events[i].Position.x - _place.x;
                    float dz = events[i].Position.z - _place.z;
                    if (dx * dx + dz * dz < PlaceRadius * PlaceRadius)
                    {
                        _progress++;
                    }
                }
            }

            // Muertes por segundo, suavizadas: para pedir y pagar según lo fuerte que se es ahora.
            if (!GameInput.MenuOpen && Time.deltaTime > 0f)
            {
                float blend = 1f - Mathf.Exp(-Time.deltaTime / 12f);
                _killRate = Mathf.Lerp(_killRate, _deathsThisFrame / Time.deltaTime, blend);
            }
        }

        private void StrikeHours()
        {
            float faded = GameHud.CityFadedFraction();
            if (faded < 0f)
            {
                return;
            }

            int hour = Mathf.FloorToInt(faded * 12f + 1e-4f);
            if (_hour < 0 || hour < _hour || Time.time < _quietUntil)
            {
                _hour = hour; // Al empezar o al cargar: sin campanadas.
                return;
            }

            if (hour == _hour)
            {
                return;
            }

            _hour = hour;
            Seals++;
            StartCoroutine(_sounds.Strike(hour));
            Announce($"La torre da {Hours[Mathf.Clamp(hour, 1, 12) - 1]}", $"Un sello más: +{Seals * SealBonus * 100:0} % de almas por muerte");
        }

        private void Announce(string text, string detail)
        {
            _banner = text;
            _bannerDetail = detail;
            _bannerTime = Time.time;
        }

        private void SetState(State state)
        {
            _state = state;
            _stateTime = 0f;
        }

        // ------------------------------------------------------------ Encargos

        /// <summary>Para las capturas: saca ya un encargo de la clase pedida (0 nombre, 1 siega, 2 lugar, 3 cadena).</summary>
        public void DebugPropose(int kind)
        {
            _started = true;
            if (CrowdCommands.TryGetPopulation(out CrowdPopulation population))
            {
                Propose(population, (Kind)Mathf.Clamp(kind, 0, 3));
            }
        }

        /// <summary>Para las capturas: da por cumplido (o fallido) el encargo en curso.</summary>
        public void DebugFinish(bool success)
        {
            if (_state == State.Active)
            {
                Finish(success);
            }
        }

        private void Propose(CrowdPopulation population, Kind? forced = null)
        {
            Kind kind = forced ?? NextKind(population);
            if (kind == Kind.Name && !PickTarget())
            {
                kind = Kind.Reap;
            }

            if (kind == Kind.Place && !PickPlace())
            {
                kind = Kind.Reap;
            }

            _kind = kind;
            _lastKind = kind;
            _progress = 0;
            double perDeath = SoulBank.Instance != null ? SoulBank.Instance.SoulsPerDeath : 1;
            double worth = perDeath * (12 + _killRate * 14) * (1 + 0.1 * Mathf.Min(_streak, 10));
            Vector3 eye = _player.transform.position;
            switch (kind)
            {
                case Kind.Name:
                    bool woman = Random.value < 0.5f;
                    string[] names = woman ? Women : Men;
                    _title = $"{names[Random.Range(0, names.Length)]} {Surnames[Random.Range(0, Surnames.Length)]}";
                    _detail = $"{Random.Range(19, 94)} años · {Errands[Random.Range(0, Errands.Length)]}";
                    _order = woman ? "Llega a ella antes que la arena" : "Llega a él antes que la arena";
                    _goal = 1;
                    _limit = 14f + Vector3.Distance(eye, _targetPosition) / 3f;
                    _reward = worth * 1.5;
                    break;

                case Kind.Reap:
                    _limit = 20f;
                    _goal = Nice(Mathf.Min(Mathf.Max(6f, _killRate * _limit * 1.1f), Mathf.Max(5f, population.Alive / 3f)));
                    _title = "Cosecha";
                    _detail = "pedido urgente de abajo";
                    _order = $"Siega {_goal.ToString("N0", Spanish)} antes de que se vacíe el reloj";
                    _reward = worth;
                    break;

                case Kind.Place:
                    _limit = 22f + Vector3.Distance(eye, _place) / 3.5f;
                    _goal = Nice(Mathf.Min(Mathf.Max(4f, _killRate * 9f), Mathf.Max(4f, population.Alive / 60f))); // Lo que cabe en un sitio.
                    _detail = "hay demasiada gente esperando";
                    _order = $"Siega {_goal.ToString("N0", Spanish)} en ese sitio";
                    _reward = worth * 1.4;
                    break;

                default:
                    _limit = 45f;
                    _goal = Mathf.Clamp(_longestChainSeen, 2, 8);
                    _title = "Que corra la voz";
                    _detail = "unos se lo pegan a otros";
                    _order = $"Una cadena de {_goal} eslabones con la marca";
                    _reward = worth * 1.2;
                    break;
            }

            // Tras una masacre el ritmo se dispara: que un encargo no valga más que media partida.
            double earned = SoulBank.Instance != null ? SoulBank.Instance.TotalEarned : 0;
            _reward = Math.Ceiling(Math.Min(_reward, Math.Max(perDeath * 25, earned * 0.2)));
            SetState(State.Active);
            _sounds.Paper();
        }

        private Kind NextKind(CrowdPopulation population)
        {
            if (Completed == 0 && _streak == 0 && _lastKind == Kind.Reap)
            {
                return Kind.Name; // El primero, siempre alguien con nombre.
            }

            for (int i = 0; i < 8; i++)
            {
                float roll = Random.value;
                Kind kind = roll < 0.42f ? Kind.Name : roll < 0.66f ? Kind.Place : roll < 0.86f ? Kind.Reap : Kind.Chain;
                if (kind != _lastKind && (kind != Kind.Chain || _longestChainSeen > 0))
                {
                    return kind;
                }
            }

            return Kind.Name;
        }

        /// <summary>Redondea a una cifra fácil de leer.</summary>
        private static int Nice(float value)
        {
            float step = value < 20f ? 1f : value < 60f ? 5f : value < 300f ? 10f : value < 1000f ? 50f : 100f;
            return Mathf.Max(1, Mathf.RoundToInt(value / step) * (int)step);
        }

        private bool PickTarget()
        {
            Transform eye = _player.transform;
            for (int i = 0; i < 4; i++)
            {
                // Mejor por delante; si no hay nadie, donde sea.
                float spread = i == 0 ? 50f : 180f;
                Vector3 direction = Quaternion.Euler(0f, Random.Range(-spread, spread), 0f) * eye.forward;
                Vector3 center = eye.position + direction * Random.Range(28f, 60f);
                if (CrowdCommands.TryFindRandomAgentInRadius(center, i < 2 ? 18f : 60f, (uint)Random.Range(1, int.MaxValue), out _target, out float3 position))
                {
                    _targetPosition = position;
                    return true;
                }
            }

            return false;
        }

        private bool PickPlace()
        {
            if (_dresser == null || _dresser.Spots.Count == 0)
            {
                return false;
            }

            // Un sitio que no sea el de al lado ni esté en la otra punta.
            Vector3 eye = _player.transform.position;
            for (int i = 0; i < 12; i++)
            {
                (string name, Vector3 position) spot = _dresser.Spots[Random.Range(0, _dresser.Spots.Count)];
                float distance = Vector3.Distance(eye, spot.position);
                if (i > 8 ? distance < 300f : distance > 18f && distance < 130f)
                {
                    _place = spot.position;
                    _title = spot.name;
                    return true;
                }
            }

            return false;
        }

        private void Follow()
        {
            if (_kind == Kind.Name)
            {
                if (CrowdCommands.TryGetLivingAgentPosition(_target, out float3 position))
                {
                    if (Vector3.Distance(position, _targetPosition) > 10f)
                    {
                        // Ha salido de la calle y vuelve por otro lado: más arena para ir a buscarlo.
                        _limit = Mathf.Max(_limit, _stateTime + 14f + Vector3.Distance(position, _player.transform.position) / 3f);
                    }

                    _targetPosition = position;
                }
                else
                {
                    _progress = 1;
                }
            }

            if (_progress >= _goal)
            {
                Finish(true);
            }
            else if (_stateTime >= _limit)
            {
                Finish(false);
            }
        }

        private void Finish(bool success)
        {
            if (!success)
            {
                _streak = 0;
                _closing = FailLines[Random.Range(0, FailLines.Length)];
                SetState(State.Failed);
                _sounds.Fail();
                return;
            }

            _streak++;
            Completed++;
            Seals++;
            _closing = DoneLines[Random.Range(0, DoneLines.Length)];
            SoulBank.Instance?.Add(_reward);
            SetState(State.Done);
            _sounds.Stamp();
            if (_streak % FrenzyEvery == 0)
            {
                _frenzyUntil = Time.time + FrenzySeconds;
                Announce("FRENESÍ", $"Almas dobles durante {FrenzySeconds:0} segundos");
            }
        }

        // ------------------------------------------------------------ En la calle

        private LineRenderer Line(string name, bool loop)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.sharedMaterial = _lineMaterial;
            line.useWorldSpace = true;
            line.loop = loop;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.enabled = false;
            return line;
        }

        private void ShowMarkers(bool visible)
        {
            _beam.enabled = visible;
            _ring.enabled = visible;
            if (!visible)
            {
                return;
            }

            bool place = _kind == Kind.Place;
            Vector3 foot = place ? _place : _targetPosition;
            float radius = place ? PlaceRadius : 0.75f + 0.08f * Mathf.Sin(Time.time * 5f);
            Color color = place ? Gold : SoulBlue;
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.time * 3f);
            float near = Mathf.Clamp01((Vector3.Distance(_player.transform.position, foot) - 3f) / 8f);

            _beam.positionCount = 3;
            _beam.SetPosition(0, foot + Vector3.up * (place ? 0.2f : 2.2f));
            _beam.SetPosition(1, foot + Vector3.up * 12f);
            _beam.SetPosition(2, foot + Vector3.up * 46f);
            _beam.widthMultiplier = place ? 1.1f : 0.34f;
            _beam.startColor = new Color(color.r, color.g, color.b, 0.65f * pulse * Mathf.Lerp(0.25f, 1f, near));
            _beam.endColor = new Color(color.r, color.g, color.b, 0f);

            const int points = 48;
            _ring.positionCount = points;
            _ring.widthMultiplier = place ? 0.3f : 0.09f;
            for (int i = 0; i < points; i++)
            {
                float angle = i * Mathf.PI * 2f / points;
                _ring.SetPosition(i, foot + new Vector3(Mathf.Cos(angle) * radius, 0.16f, Mathf.Sin(angle) * radius));
            }

            _ring.startColor = _ring.endColor = new Color(color.r, color.g, color.b, 0.8f * pulse);
        }

        // ------------------------------------------------------------ Pantalla

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || _player == null || !_player.IsFirstPerson || GameInput.MenuOpen)
            {
                return;
            }

            _style ??= new GUIStyle(GUI.skin.label) { font = GameFonts.Serif, wordWrap = false, clipping = TextClipping.Overflow, padding = new RectOffset() };

            float scale = Mathf.Max(0.6f, Screen.height / 900f);
            Matrix4x4 previous = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float width = Screen.width / scale;
            float height = Screen.height / scale;

            DrawPointer(width, height, scale);
            DrawCard(width);
            DrawBanner(width, height);
            GUI.matrix = previous;
            GUI.color = Color.white;
        }

        private void DrawCard(float width)
        {
            if (Seals > 0 || _started)
            {
                string seals = Seals == 1 ? "1 sello" : $"{Seals.ToString("N0", Spanish)} sellos";
                string text = InFrenzy
                    ? $"FRENESÍ ×2 · {Mathf.CeilToInt(_frenzyUntil - Time.time)} s"
                    : $"{seals} · +{(Seals * SealBonus * 100).ToString("0", Spanish)} % de almas";
                Shadowed(new Rect(width - 352f, 14f, 330f, 20f), text, 15, TextAnchor.MiddleRight, InFrenzy ? Gold : new Color(1f, 1f, 1f, 0.8f), FontStyle.Bold);
            }

            if (_state == State.Idle)
            {
                return;
            }

            // Entra desde la derecha y se va por donde vino.
            float enter = _state == State.Active ? Mathf.Clamp01(_stateTime / 0.45f) : 1f;
            float leave = _state == State.Active ? 0f : Mathf.Clamp01((_stateTime - 2.0f) / 0.55f);
            float slide = Mathf.Pow(1f - enter, 3f) + leave * leave;
            var card = new Rect(width - 352f + slide * 380f, 42f, 330f, 150f);
            GUI.color = new Color(0f, 0f, 0f, 0.35f);
            GUI.DrawTexture(new Rect(card.x + 5f, card.y + 6f, card.width, card.height), _paper);
            GUI.color = Color.white;
            GUI.DrawTexture(card, _paper);

            float x = card.x + 20f;
            float inner = card.width - 40f;
            string header = _streak > 0 ? $"LA LISTA · {_streak} seguidos" : "LA LISTA";
            Label(new Rect(x, card.y + 12f, inner, 16f), header, 12, TextAnchor.MiddleLeft, new Color(Ink.r, Ink.g, Ink.b, 0.65f), FontStyle.Bold);
            Label(new Rect(x, card.y + 12f, inner, 16f), $"{GameHud.FormatAmount(_reward)} almas", 13, TextAnchor.MiddleRight, RedInk, FontStyle.Bold);
            int titleSize = _title.Length > 22 ? 20 : 25;
            Label(new Rect(x, card.y + 30f, inner, 32f), _title, titleSize, TextAnchor.MiddleLeft, Ink, FontStyle.Bold);
            Label(new Rect(x, card.y + 61f, inner, 18f), _detail, 14, TextAnchor.MiddleLeft, new Color(Ink.r, Ink.g, Ink.b, 0.8f), FontStyle.Italic);
            Label(new Rect(x, card.y + 86f, inner, 18f), _state == State.Active ? _order : _closing, 14, TextAnchor.MiddleLeft, Ink, FontStyle.Normal);

            // Reloj de arena: la tinta se consume.
            float left = Mathf.Clamp01(1f - _stateTime / Mathf.Max(_limit, 0.1f));
            if (_state == State.Active)
            {
                bool hurry = left < 0.25f;
                Color bar = hurry ? Color.Lerp(RedInk, Ink, 0.5f + 0.5f * Mathf.Sin(Time.time * 10f)) : Ink;
                Fill(new Rect(x, card.y + 121f, inner - 64f, 5f), new Color(Ink.r, Ink.g, Ink.b, 0.18f));
                Fill(new Rect(x, card.y + 121f, (inner - 64f) * left, 5f), bar);
                string count = _goal > 1
                    ? $"{Mathf.Min(_progress, _goal).ToString("N0", Spanish)} / {_goal.ToString("N0", Spanish)}"
                    : $"{Mathf.CeilToInt(_limit - _stateTime)} s";
                Label(new Rect(x, card.y + 113f, inner, 20f), count, 15, TextAnchor.MiddleRight, bar, FontStyle.Bold);
                if (_goal > 1)
                {
                    Fill(new Rect(x, card.y + 129f, (inner - 64f) * Mathf.Clamp01((float)_progress / _goal), 3f), RedInk);
                }

                return;
            }

            // El sello cae de golpe.
            float fall = Mathf.Clamp01(_stateTime / 0.16f);
            float size = Mathf.Lerp(2.4f, 1f, fall * fall);
            Matrix4x4 matrix = GUI.matrix;
            var center = new Vector2(card.xMax - 98f, card.y + 108f);
            GUI.matrix = matrix * Matrix4x4.TRS(center, Quaternion.Euler(0f, 0f, -11f), new Vector3(size, size, 1f));
            bool done = _state == State.Done;
            Color stamp = done ? RedInk : new Color(0.3f, 0.3f, 0.34f);
            stamp.a = 0.88f * fall;
            var box = new Rect(-74f, -19f, 148f, 38f);
            Frame(box, 2.5f, stamp);
            Frame(new Rect(box.x + 4f, box.y + 4f, box.width - 8f, box.height - 8f), 1f, stamp);
            Label(box, done ? "CUMPLIDO" : "PERDIDO", 22, TextAnchor.MiddleCenter, stamp, FontStyle.Bold);
            GUI.matrix = matrix;
        }

        /// <summary>Rombo sobre la cabeza de quien toca (o flecha en el borde si no está a la vista), con la distancia.</summary>
        private void DrawPointer(float width, float height, float scale)
        {
            Camera view = Camera.main;
            if (_state != State.Active || view == null || (_kind != Kind.Name && _kind != Kind.Place))
            {
                return;
            }

            Vector3 world = _kind == Kind.Place ? _place + Vector3.up * 4f : _targetPosition + Vector3.up * 2.15f;
            float distance = Vector3.Distance(_player.transform.position, _kind == Kind.Place ? _place : _targetPosition);
            if (_kind == Kind.Place && distance < PlaceRadius)
            {
                return; // Ya está dentro.
            }

            Vector3 screen = view.WorldToScreenPoint(world);
            var point = new Vector2(screen.x / scale, height - screen.y / scale);
            bool visible = screen.z > 0f && point.x > 30f && point.x < width - 30f && point.y > 30f && point.y < height - 30f;
            Color color = _kind == Kind.Place ? Gold : SoulBlue;
            float bob = 3f * Mathf.Sin(Time.time * 4f);
            if (!visible)
            {
                var middle = new Vector2(width * 0.5f, height * 0.5f);
                Vector2 direction = point - middle;
                if (screen.z < 0f)
                {
                    direction = -direction;
                }

                direction = direction.sqrMagnitude < 1f ? Vector2.down : direction.normalized;
                float reach = Mathf.Min((width * 0.5f - 50f) / Mathf.Max(Mathf.Abs(direction.x), 0.001f), (height * 0.5f - 60f) / Mathf.Max(Mathf.Abs(direction.y), 0.001f));
                point = middle + direction * (reach + bob);
                bob = 0f;
            }

            if (point.x > width - 400f && point.y < 250f)
            {
                point.y = 250f; // Que no se monte en la tarjeta.
            }

            if (point.x < 300f && point.y < 165f)
            {
                point.y = 165f; // Ni en el marcador de almas.
            }

            Matrix4x4 matrix = GUI.matrix;
            GUI.matrix = matrix * Matrix4x4.TRS(new Vector3(point.x, point.y - 14f + bob, 0f), Quaternion.Euler(0f, 0f, 45f), Vector3.one);
            Fill(new Rect(-7.5f, -7.5f, 15f, 15f), new Color(0f, 0f, 0f, 0.55f));
            Fill(new Rect(-5.5f, -5.5f, 11f, 11f), color);
            GUI.matrix = matrix;
            Shadowed(new Rect(point.x - 60f, point.y - 46f + bob, 120f, 20f), $"{distance:0} m", 14, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
        }

        private void DrawBanner(float width, float height)
        {
            float age = Time.time - _bannerTime;
            const float duration = 4.2f;
            if (age > duration || _banner == null)
            {
                return;
            }

            float alpha = Mathf.Min(Mathf.Clamp01(age / 0.5f), Mathf.Clamp01((duration - age) / 1f));
            float y = height * 0.17f - 8f * (1f - Mathf.Clamp01(age / 0.5f));
            Shadowed(new Rect(0f, y, width, 44f), _banner, 36, TextAnchor.MiddleCenter, new Color(1f, 0.9f, 0.72f, alpha), FontStyle.Bold);
            Shadowed(new Rect(0f, y + 44f, width, 24f), _bannerDetail, 17, TextAnchor.MiddleCenter, new Color(1f, 1f, 1f, 0.85f * alpha), FontStyle.Italic);
        }

        private void Shadowed(Rect rect, string text, int size, TextAnchor anchor, Color color, FontStyle font)
        {
            Label(new Rect(rect.x + 1.5f, rect.y + 1.5f, rect.width, rect.height), text, size, anchor, new Color(0f, 0f, 0f, 0.65f * color.a), font);
            Label(rect, text, size, anchor, color, font);
        }

        private void Label(Rect rect, string text, int size, TextAnchor anchor, Color color, FontStyle font)
        {
            _style.fontSize = size;
            _style.alignment = anchor;
            _style.fontStyle = font;
            _style.normal.textColor = color;
            GUI.color = Color.white;
            GUI.Label(rect, text, _style);
        }

        private static void Fill(Rect rect, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        private static void Frame(Rect rect, float thickness, Color color)
        {
            Fill(new Rect(rect.x, rect.y, rect.width, thickness), color);
            Fill(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), color);
            Fill(new Rect(rect.x, rect.y, thickness, rect.height), color);
            Fill(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), color);
        }

        /// <summary>Papel viejo: fibras, manchas, bordes tostados y algo mordidos.</summary>
        private static Texture2D PaintPaper(int width, int height)
        {
            width *= 2;
            height *= 2;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { name = "Papel", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float edge = Mathf.Min(Mathf.Min(x, width - 1 - x), Mathf.Min(y, height - 1 - y));
                    float bite = 5f * Mathf.PerlinNoise(x * 0.045f + 3f, y * 0.045f) + 2.5f * Mathf.PerlinNoise(x * 0.21f, y * 0.21f + 9f);
                    float alpha = Mathf.Clamp01((edge - bite) * 0.8f);
                    float burn = Mathf.Clamp01((edge - bite) / 42f);
                    float stain = Mathf.PerlinNoise(x * 0.008f + 20f, y * 0.011f);
                    float fiber = Mathf.PerlinNoise(x * 0.5f, y * 0.06f) * 0.05f + Mathf.PerlinNoise(x * 0.9f, y * 0.9f) * 0.04f;
                    Color paper = Color.Lerp(new Color(0.62f, 0.47f, 0.29f), new Color(0.93f, 0.87f, 0.73f), Mathf.Sqrt(burn));
                    paper *= 0.93f + 0.1f * stain - fiber;
                    paper.a = alpha * 0.97f;
                    pixels[y * width + x] = paper;
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }
    }
}
