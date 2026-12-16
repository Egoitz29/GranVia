using System;
using System.Collections.Generic;
using System.Globalization;
using GranVia.Crowd;
using GranVia.Environment;
using GranVia.Gameplay.Upgrades.Tree;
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
        private string _banner;
        private string _bannerDetail;
        private UpgradeGlyph _bannerGlyph;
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
            Announce($"La torre da {Hours[Mathf.Clamp(hour, 1, 12) - 1]}", $"Un sello más: +{Seals * SealBonus * 100:0} % de almas por muerte", UpgradeGlyph.Bell);
        }

        private void Announce(string text, string detail, UpgradeGlyph glyph)
        {
            _banner = text;
            _bannerDetail = detail;
            _bannerGlyph = glyph;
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
                Announce("FRENESÍ", $"Almas dobles durante {FrenzySeconds:0} segundos", UpgradeGlyph.Soul);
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

            // Todo en píxeles de pantalla, medido para 1080 de alto (HudPainter.Unit).
            DrawPointer();
            DrawSeals();
            DrawCard();
            DrawBanner();
        }

        private float CardWidth => 400f * HudPainter.Unit;

        /// <summary>Arriba a la derecha: un sello de lacre con los sellos ganados (o el Frenesí, en oro).</summary>
        private void DrawSeals()
        {
            if (Seals <= 0 && !_started)
            {
                return;
            }

            float u = HudPainter.Unit;
            string seals = Seals == 1 ? "1 sello" : $"{Seals.ToString("N0", Spanish)} sellos";
            bool frenzy = InFrenzy;
            string text = frenzy
                ? $"FRENESÍ ×2 · {Mathf.CeilToInt(_frenzyUntil - Time.time)} s"
                : $"{seals} · +{(Seals * SealBonus * 100).ToString("0", Spanish)} % de almas";
            var wax = new Vector2(Screen.width - 26f * u - 17f * u, 30f * u);
            float textWidth = HudPainter.Measure(text, 17f, FontStyle.Bold).x;
            if (HudPainter.Begin())
            {
                HudPainter.Glow(new Vector2(wax.x - 0.5f * textWidth, wax.y), new Vector2(textWidth * 1.7f + 120f * u, 90f * u), HudPainter.WithAlpha(HudPainter.Ink, 0.5f));
                if (frenzy)
                {
                    float pulse = 0.75f + 0.25f * Mathf.Sin(Time.time * 6f);
                    HudPainter.Glow(wax, Vector2.one * 90f * u, HudPainter.WithAlpha(HudPainter.Gold, 0.45f * pulse), 1f);
                }

                HudPainter.Glow(wax + new Vector2(0f, 3f * u), Vector2.one * 58f * u, HudPainter.WithAlpha(HudPainter.Ink, 0.6f));
                HudPainter.Medal(wax, 34f * u, frenzy ? HudPainter.OldGold : HudPainter.Crimson * 0.72f + new Color(0f, 0f, 0f, 0.28f), HudPainter.WithAlpha(HudPainter.Gold, 0.85f));
                HudPainter.Glyph(UpgradeGlyph.Skull, wax, 18f * u, HudPainter.WithAlpha(HudPainter.Bone, 0.9f));
                HudPainter.End();
            }

            HudPainter.Text(new Rect(wax.x - 26f * u - 600f * u, wax.y - 12f * u, 600f * u, 24f * u), text, 17f, TextAnchor.MiddleRight,
                frenzy ? HudPainter.Gold : HudPainter.WithAlpha(HudPainter.Bone, 0.9f), FontStyle.Bold);
        }

        /// <summary>La ficha del encargo: pergamino como la del árbol, reloj de arena de tinta y el sello al acabar.</summary>
        private void DrawCard()
        {
            if (_state == State.Idle)
            {
                return;
            }

            float u = HudPainter.Unit;
            float width = CardWidth;
            float height = 188f * u;

            // Entra desde la derecha y se va por donde vino.
            float enter = _state == State.Active ? Mathf.Clamp01(_stateTime / 0.45f) : 1f;
            float leave = _state == State.Active ? 0f : Mathf.Clamp01((_stateTime - 2.0f) / 0.55f);
            float slide = Mathf.Pow(1f - enter, 3f) + leave * leave;
            var card = new Rect(Screen.width - 26f * u - width + slide * (width + 50f * u), 56f * u, width, height);
            float x = card.x + 26f * u;
            float inner = card.width - 52f * u;
            float barY = card.y + 152f * u;
            float left = Mathf.Clamp01(1f - _stateTime / Mathf.Max(_limit, 0.1f));
            bool hurry = left < 0.25f;
            Color bar = hurry ? Color.Lerp(HudPainter.RedInk, HudPainter.PenInk, 0.5f + 0.5f * Mathf.Sin(Time.time * 10f)) : HudPainter.PenInk;
            string reward = $"{GameHud.FormatAmount(_reward)} almas";
            float rewardWidth = HudPainter.Measure(reward, 15f, FontStyle.Bold).x;
            bool done = _state == State.Done;
            float fall = Mathf.Clamp01(_stateTime / 0.16f);
            float stampScale = Mathf.Lerp(2.4f, 1f, fall * fall);
            var stampCenter = new Vector2(card.xMax - 118f * u, card.y + 136f * u);
            Color stamp = done ? HudPainter.RedInk : new Color(0.3f, 0.29f, 0.32f);
            stamp.a = 0.9f * fall;

            if (HudPainter.Begin())
            {
                HudPainter.Glow(card.center + new Vector2(0f, 12f * u), new Vector2(card.width * 1.3f, card.height * 1.5f), HudPainter.WithAlpha(HudPainter.Ink, 0.62f));
                HudPainter.NineSlice(TreeSprite.Parchment, card, 26f, 22f * u, HudPainter.Parchment);
                HudPainter.Glyph(UpgradeGlyph.Soul, new Vector2(card.xMax - 26f * u - rewardWidth - 12f * u, card.y + 26f * u), 18f * u, HudPainter.RedInk);
                Color rule = HudPainter.WithAlpha(HudPainter.PenInk, 0.32f);
                float ruleY = card.y + 46f * u;
                HudPainter.Line(new Vector2(x, ruleY), new Vector2(card.center.x - 9f * u, ruleY), 1.2f * u, rule);
                HudPainter.Line(new Vector2(card.center.x + 9f * u, ruleY), new Vector2(x + inner, ruleY), 1.2f * u, rule);
                HudPainter.Sprite(TreeSprite.DiamondFace, new Vector2(card.center.x, ruleY), 10f * u, new Color(0.35f, 0.25f, 0.2f, 0.8f));

                if (_state == State.Active)
                {
                    // Reloj de arena: la tinta se consume.
                    HudPainter.Glyph(UpgradeGlyph.Hourglass, new Vector2(x + 10f * u, barY), 24f * u, bar);
                    float barX = x + 30f * u;
                    float barLength = inner - 30f * u - 84f * u;
                    HudPainter.Line(new Vector2(barX, barY), new Vector2(barX + barLength, barY), 6f * u, HudPainter.WithAlpha(HudPainter.PenInk, 0.16f));
                    if (left > 0f)
                    {
                        HudPainter.Line(new Vector2(barX, barY), new Vector2(barX + barLength * left, barY), 6f * u, bar);
                    }

                    if (_goal > 1 && _progress > 0)
                    {
                        float done01 = Mathf.Clamp01((float)_progress / _goal);
                        HudPainter.Line(new Vector2(barX, barY + 9f * u), new Vector2(barX + barLength * done01, barY + 9f * u), 3f * u, HudPainter.RedInk);
                    }
                }
                else
                {
                    // El sello cae de golpe y la tinta se corre un poco.
                    HudPainter.Sprite(TreeSprite.InkBlot, stampCenter, 150f * u * stampScale, HudPainter.WithAlpha(stamp, 0.1f * fall), 20f);
                    var half = new Vector2(90f, 24f) * u * stampScale;
                    HudPainter.Frame(stampCenter, half, -11f, 3f * u * stampScale, stamp);
                    HudPainter.Frame(stampCenter, half - new Vector2(6f, 6f) * u * stampScale, -11f, 1.2f * u * stampScale, stamp);
                }

                HudPainter.End();
            }

            string header = _streak > 0 ? $"{GameFonts.Spaced("LA LISTA")}   ·   {_streak} seguidos" : GameFonts.Spaced("LA LISTA");
            HudPainter.Text(new Rect(x, card.y + 16f * u, inner, 20f * u), header, 13f, TextAnchor.MiddleLeft, HudPainter.WithAlpha(HudPainter.PenInk, 0.65f), FontStyle.Bold, 0f);
            HudPainter.Text(new Rect(x, card.y + 16f * u, inner, 20f * u), reward, 15f, TextAnchor.MiddleRight, HudPainter.RedInk, FontStyle.Bold, 0f);
            float titleSize = _title.Length > 22 ? 24f : 30f;
            HudPainter.Text(new Rect(x, card.y + 52f * u, inner, 38f * u), _title, titleSize, TextAnchor.MiddleLeft, HudPainter.PenInk, FontStyle.Bold, 0f);
            HudPainter.Text(new Rect(x, card.y + 90f * u, inner, 22f * u), _detail, 17f, TextAnchor.MiddleLeft, HudPainter.WithAlpha(HudPainter.PenInk, 0.8f), FontStyle.Italic, 0f);
            HudPainter.Text(new Rect(x, card.y + 114f * u, inner, 22f * u), _state == State.Active ? _order : _closing, 17f, TextAnchor.MiddleLeft,
                HudPainter.PenInk, FontStyle.Normal, 0f);

            if (_state == State.Active)
            {
                string count = _goal > 1
                    ? $"{Mathf.Min(_progress, _goal).ToString("N0", Spanish)} / {_goal.ToString("N0", Spanish)}"
                    : $"{Mathf.CeilToInt(_limit - _stateTime)} s";
                HudPainter.Text(new Rect(x, barY - 12f * u, inner, 24f * u), count, 18f, TextAnchor.MiddleRight, bar, FontStyle.Bold, 0f);
                return;
            }

            Matrix4x4 matrix = GUI.matrix;
            GUI.matrix = matrix * Matrix4x4.TRS(stampCenter, Quaternion.Euler(0f, 0f, -11f), new Vector3(stampScale, stampScale, 1f));
            HudPainter.Text(new Rect(-90f * u, -24f * u, 180f * u, 48f * u), GameFonts.Spaced(done ? "CUMPLIDO" : "PERDIDO"), 22f, TextAnchor.MiddleCenter, stamp, FontStyle.Bold, 0f);
            GUI.matrix = matrix;
        }

        /// <summary>Rombo sobre la cabeza de quien toca (o en el borde si no está a la vista), con la distancia.</summary>
        private void DrawPointer()
        {
            Camera view = Camera.main;
            if (_state != State.Active || view == null || (_kind != Kind.Name && _kind != Kind.Place))
            {
                return;
            }

            float u = HudPainter.Unit;
            float width = Screen.width;
            float height = Screen.height;
            Vector3 world = _kind == Kind.Place ? _place + Vector3.up * 4f : _targetPosition + Vector3.up * 2.15f;
            float distance = Vector3.Distance(_player.transform.position, _kind == Kind.Place ? _place : _targetPosition);
            if (_kind == Kind.Place && distance < PlaceRadius)
            {
                return; // Ya está dentro.
            }

            Vector3 screen = view.WorldToScreenPoint(world);
            var point = new Vector2(screen.x, height - screen.y);
            float margin = 36f * u;
            bool visible = screen.z > 0f && point.x > margin && point.x < width - margin && point.y > margin && point.y < height - margin;
            Color color = _kind == Kind.Place ? Gold : SoulBlue;
            float bob = 3.5f * u * Mathf.Sin(Time.time * 4f);
            if (!visible)
            {
                var middle = new Vector2(width * 0.5f, height * 0.5f);
                Vector2 direction = point - middle;
                if (screen.z < 0f)
                {
                    direction = -direction;
                }

                direction = direction.sqrMagnitude < 1f ? Vector2.down : direction.normalized;
                float reach = Mathf.Min((width * 0.5f - 60f * u) / Mathf.Max(Mathf.Abs(direction.x), 0.001f), (height * 0.5f - 72f * u) / Mathf.Max(Mathf.Abs(direction.y), 0.001f));
                point = middle + direction * (reach + bob);
                bob = 0f;
            }

            if (point.x > width - CardWidth - 80f * u && point.y < 300f * u)
            {
                point.y = 300f * u; // Que no se monte en la tarjeta.
            }

            if (point.x < 600f * u && point.y < 270f * u)
            {
                point.y = 270f * u; // Ni en el marcador de almas.
            }

            var diamond = new Vector2(point.x, point.y - 16f * u + bob);
            if (HudPainter.Begin())
            {
                float pulse = 0.8f + 0.2f * Mathf.Sin(Time.time * 3f);
                HudPainter.Glow(diamond, Vector2.one * 52f * u, HudPainter.WithAlpha(color, 0.35f * pulse), 1f);
                HudPainter.Glow(diamond + new Vector2(0f, 3f * u), Vector2.one * 40f * u, HudPainter.WithAlpha(HudPainter.Ink, 0.55f));
                HudPainter.Sprite(TreeSprite.DiamondFace, diamond, 26f * u, color);
                HudPainter.Sprite(TreeSprite.DiamondBorder, diamond, 26f * u, HudPainter.WithAlpha(HudPainter.Ink, 0.85f));
                HudPainter.End();
            }

            HudPainter.Text(new Rect(point.x - 70f * u, diamond.y - 40f * u, 140f * u, 24f * u), $"{distance:0} m", 17f, TextAnchor.MiddleCenter, HudPainter.Bone, FontStyle.Bold);
        }

        /// <summary>Rótulo grande (la campanada de la torre, el Frenesí): icono, letra de hueso y filete.</summary>
        private void DrawBanner()
        {
            float age = Time.time - _bannerTime;
            const float duration = 4.2f;
            if (age > duration || _banner == null)
            {
                return;
            }

            float u = HudPainter.Unit;
            float alpha = Mathf.Min(Mathf.Clamp01(age / 0.5f), Mathf.Clamp01((duration - age) / 1f));
            float y = Screen.height * 0.17f - 10f * u * (1f - Mathf.Clamp01(age / 0.5f));
            float middle = 0.5f * Screen.width;
            float titleWidth = HudPainter.Measure(_banner, 44f, FontStyle.Bold).x;
            if (HudPainter.Begin())
            {
                HudPainter.Glow(new Vector2(middle, y + 34f * u), new Vector2(titleWidth * 1.6f + 400f * u, 280f * u), HudPainter.WithAlpha(HudPainter.Ink, 0.55f * alpha));
                if (_bannerGlyph != UpgradeGlyph.None)
                {
                    var icon = new Vector2(middle, y - 34f * u);
                    float ring = 1f + 0.4f * (1f - Mathf.Clamp01(age / 0.8f));
                    HudPainter.Glow(icon, Vector2.one * 90f * u * ring, HudPainter.WithAlpha(HudPainter.Gold, 0.3f * alpha), 1f);
                    HudPainter.Glyph(_bannerGlyph, icon, 40f * u, HudPainter.WithAlpha(HudPainter.BoneWarm, alpha));
                }

                HudPainter.Ornament(new Vector2(middle, y + 52f * u), Mathf.Max(160f * u, 0.5f * titleWidth), HudPainter.WithAlpha(HudPainter.Bone, 0.45f * alpha));
                HudPainter.End();
            }

            HudPainter.Text(new Rect(0f, y - 4f * u, Screen.width, 52f * u), _banner, 44f, TextAnchor.MiddleCenter, HudPainter.WithAlpha(HudPainter.BoneWarm, alpha), FontStyle.Bold);
            HudPainter.Text(new Rect(0f, y + 62f * u, Screen.width, 26f * u), _bannerDetail, 20f, TextAnchor.MiddleCenter, HudPainter.WithAlpha(HudPainter.Bone, 0.9f * alpha), FontStyle.Italic);
        }
    }
}
