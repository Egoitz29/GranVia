using System;
using System.Collections.Generic;
using GranVia.Gameplay.Upgrades.Tree;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Menú de inicio (escena <c>Menu</c>): la portada, con la calle de la última partida detrás (<see cref="MenuBackdrop"/>;
    /// mientras se carga, una foto), y la elección de mapa, con una ficha por ciudad que se apaga según los muertos que lleva. Con el ratón, o con las flechas (o WASD) e Intro; Esc
    /// vuelve. Los ajustes son los de la pausa (<see cref="SettingsPanel"/>).
    /// Entrar en un mapa y volver aquí es cosa de <see cref="GameFlow"/>.
    /// Escribiendo LABORATORIO, en mayúsculas, aparece la entrada al <see cref="Laboratorio"/>, y ya se queda. Lleva a las mismas fichas, sin partidas, para elegir el mapa.
    /// </summary>
    public sealed class MainMenu : MonoBehaviour
    {
        private const float FadeSeconds = 0.22f;
        private const float Left = 150f;
        private const float RowStep = 66f;
        private const float RowSize = 40f;
        private const float RowsTop = 590f;
        private const float CardWidth = 480f;
        private const float CardHeight = 660f;
        private const float CardGap = 42f;
        private const float CardTop = 230f;
        private const float ActionStep = 50f;
        private const float ActionSize = 32f;
        private static readonly Color Night = new Color(0.022f, 0.018f, 0.022f); // El fondo del árbol.

        private enum Screens
        {
            Cover,
            Maps,
            Credits,
        }

        private enum Row
        {
            Continue,
            Play,
            Settings,
            Credits,
            PlaytestData, // Solo en la versión para probadores.
            Laboratory, // Solo tras escribir su nombre.
            Quit,
        }

        private enum Action
        {
            Start,
            Continue,
            Restart,
            ConfirmRestart,
            CancelRestart,
        }

        /// <summary>Un mapa: su escena, sus fotos y la partida que tiene.</summary>
        private sealed class City
        {
            public GameMap Map;
            public Vector2 Focus; // Lo que se ve de la foto en la ficha.
            public MenuPhotos Photos;
            public bool HasGame;
            public int Dead;
            public int Total;
            public DateTime SavedAt;
            public float Lit; // 1 = elegida.

            public string Name => Map.Name;

            public float Darkness => HasGame && Total > 0 ? Mathf.Clamp01((float)Dead / Total) : 0f;

            public bool Finished => HasGame && Total > 0 && Dead >= Total;
        }

        private readonly City[] _cities =
        {
            new City { Map = GameMap.All[0], Focus = new Vector2(0.5f, 0.5f) },
            new City { Map = GameMap.All[1], Focus = new Vector2(0.5f, 0.5f) },
            new City { Map = GameMap.All[2], Focus = new Vector2(0.24f, 0.5f) },
        };

        private readonly List<Row> _rows = new List<Row>();
        private readonly List<Action> _actions = new List<Action>();
        private readonly float[] _rowLit = new float[7]; // Una por Row.
        private readonly float[] _actionLit = new float[4];
        private readonly SettingsPanel _settings = new SettingsPanel();
        private readonly PlaytestConsent _consent = new PlaytestConsent();
        private bool _consentLast; // Cuál de los dos se ha abierto: al cerrarlo aún se está apagando.
        private TreeAudio _audio;
        private Screens _screen;
        private float _appear;
        private float _mapsAmount;
        private float _creditsAmount;
        private float _settingsAmount;
        private int _row;
        private int _city;
        private int _action;
        private bool _confirming;
        private bool _lab; // Las fichas son para entrar en el laboratorio: ni enseñan ni tocan las partidas.
        private int _pressed = -1;
        private Vector2 _lastPointer;
        private MenuBackdrop _backdrop;
        private float _live; // 0 = la foto, 1 = la calle de verdad.
        private float _gone; // 1 = el menú se ha ido para entrar en la partida.
        private bool _leaving;
        private bool _overGame; // Abierto sobre la partida: aparece encima de ella, no desde el negro.

        internal MenuBackdrop Backdrop => _backdrop;

        /// <summary>Ya no queda foto tapando la calle.</summary>
        internal bool BackdropShown => _live >= 1f;

        public static MainMenu Instance { get; private set; }

        internal TreeAudio Audio => _audio;

        private void Awake()
        {
            Instance = this;
            _backdrop = gameObject.AddComponent<MenuBackdrop>();
            _audio = new TreeAudio(gameObject);
            StartCoroutine(_audio.Build());
            foreach (City city in _cities)
            {
                city.Photos = new MenuPhotos(city.Map.Scene);
            }

            Refresh();
        }

        private void Start()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (PlaytestLog.MustAsk)
            {
                _consent.Open(_audio);
                _settingsAmount = 1f; // Es lo primero que se ve, sin pasar por el menú.
            }
        }

        // ------------------------------------------------------------ El laboratorio, escondido

        private const string LabWord = "LABORATORIO";
        private const string LabKey = "GranVia.Laboratorio";

        private static bool _labFound; // En esta sesión: las capturas no lo guardan.
        private Keyboard _keyboard;
        private int _typed; // Letras seguidas que van bien.

        /// <summary>La demo no lleva su escena.</summary>
        private static bool LabOpen => (_labFound || (!DevCapture.Active && PlayerPrefs.GetInt(LabKey, 0) == 1)) && Application.CanStreamedLevelBeLoaded(Laboratorio.SceneName);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _labFound = false;

        private void OnEnable()
        {
            _keyboard = Keyboard.current;
            if (_keyboard != null)
            {
                _keyboard.onTextInput += OnText;
            }
        }

        private void OnDisable()
        {
            if (_keyboard != null)
            {
                _keyboard.onTextInput -= OnText;
            }
        }

        private void OnText(char letter)
        {
            _typed = letter == LabWord[_typed] ? _typed + 1 : letter == LabWord[0] ? 1 : 0;
            if (_typed < LabWord.Length)
            {
                return;
            }

            _typed = 0;
            if (GameFlow.Busy || _settings.IsOpen || _consent.IsOpen || !Application.CanStreamedLevelBeLoaded(Laboratorio.SceneName))
            {
                return;
            }

            _labFound = true;
            if (!DevCapture.Active)
            {
                PlayerPrefs.SetInt(LabKey, 1);
                PlayerPrefs.Save();
            }

            _confirming = false;
            _screen = Screens.Cover;
            _city = Home;
            FillRows();
            FillActions();
            _row = _rows.IndexOf(Row.Laboratory);
            _audio.Buy(0);
        }

        private void OnDestroy()
        {
            foreach (City city in _cities)
            {
                city.Photos?.Dispose();
            }

            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>Lee qué partidas hay. En las capturas no: se ponen de mentira (<see cref="DebugGame"/>).</summary>
        private void Refresh()
        {
            foreach (City city in _cities)
            {
                if (!DevCapture.Active && SaveGame.TryGetSummary(city.Map.Scene, out SaveGame.Summary summary))
                {
                    city.HasGame = true;
                    city.Dead = summary.Dead;
                    city.Total = Demo.Goal(summary.Total);
                    city.SavedAt = summary.SavedAt;
                }
            }

            _city = Home;
            FillRows();
            FillActions();
        }

        /// <summary>La ciudad de fondo en la portada: la que ya está puesta o, si no, la última en la que se jugó, acabada o no.</summary>
        private int Home
        {
            get
            {
                int home = -1;
                for (int i = 0; i < _cities.Length; i++)
                {
                    if (_backdrop.Map != null
                            ? _cities[i].Map == _backdrop.Map
                            : _cities[i].HasGame && (home < 0 || _cities[i].SavedAt > _cities[home].SavedAt))
                    {
                        home = i;
                    }
                }

                return Mathf.Max(0, home);
            }
        }

        // ------------------------------------------------------------ La calle de detrás

        /// <summary>Pone detrás la calle de una ciudad. El menú pasa a vivir fuera de las escenas.</summary>
        private void LoadBackdrop(int city)
        {
            DontDestroyOnLoad(gameObject);
            _backdrop.Load(_cities[city].Map);
        }

        /// <summary>Se abre sobre la partida que se está jugando, sin salir de su mapa.</summary>
        internal void TakeOver(GameMap map)
        {
            DontDestroyOnLoad(gameObject);
            _overGame = true;
            _live = 1f;
            _backdrop.TakeOver(map);
            _city = Home;
            FillActions();
        }

        /// <summary>Se aparta para entrar en la partida que se ve detrás. Lo retira <see cref="GameFlow"/>.</summary>
        internal void Leave() => _leaving = true;

        /// <summary>El mapa de la última partida que queda por acabar, o -1.</summary>
        private int LastPlayed
        {
            get
            {
                int last = -1;
                for (int i = 0; i < _cities.Length; i++)
                {
                    if (_cities[i].HasGame && !_cities[i].Finished && (last < 0 || _cities[i].SavedAt > _cities[last].SavedAt))
                    {
                        last = i;
                    }
                }

                return last;
            }
        }

        private void FillRows()
        {
            _rows.Clear();
            if (LastPlayed >= 0)
            {
                _rows.Add(Row.Continue);
            }

            _rows.Add(Row.Play);
            _rows.Add(Row.Settings);
            _rows.Add(Row.Credits);
            if (PlaytestLog.Active)
            {
                _rows.Add(Row.PlaytestData);
            }

            if (LabOpen)
            {
                _rows.Add(Row.Laboratory);
            }

            _rows.Add(Row.Quit);
            _row = 0;
        }

        private void FillActions()
        {
            _actions.Clear();
            City city = _cities[_city];
            if (_lab)
            {
                _actions.Add(Action.Start);
            }
            else if (Demo.Blocks(city.Map))
            {
                // Con candado: no se puede entrar.
            }
            else if (_confirming)
            {
                _actions.Add(Action.CancelRestart); // Primero la que no borra nada.
                _actions.Add(Action.ConfirmRestart);
            }
            else if (!city.HasGame)
            {
                _actions.Add(Action.Start);
            }
            else
            {
                if (!city.Finished)
                {
                    _actions.Add(Action.Continue);
                }

                _actions.Add(Action.Restart);
            }

            _action = 0;
        }

        // ------------------------------------------------------------ Elegir

        private void Choose(Row row)
        {
            switch (row)
            {
                case Row.Continue:
                    Play(LastPlayed, false);
                    break;

                case Row.Play:
                case Row.Laboratory:
                    _screen = Screens.Maps;
                    _lab = row == Row.Laboratory;
                    _confirming = false;
                    FillActions();
                    _audio.Open();
                    break;

                case Row.Settings:
                    _settings.Open();
                    _audio.Hover();
                    break;

                case Row.Credits:
                    _screen = Screens.Credits;
                    _audio.Open();
                    break;

                case Row.PlaytestData:
                    if (PlaytestLog.Allowed)
                    {
                        PlaytestLog.OpenFolder();
                        _audio.Hover();
                    }
                    else
                    {
                        _consent.Open(_audio); // Dijo que no: por si cambia de idea.
                        _audio.Open();
                    }

                    break;

                case Row.Quit:
#if UNITY_EDITOR
                    UnityEditor.EditorApplication.isPlaying = false;
#else
                    Application.Quit();
#endif
                    break;
            }
        }

        private void Choose(Action action)
        {
            switch (action)
            {
                case Action.Start when _lab:
                    _audio.Buy(0);
                    GameFlow.EnterMap(GameMap.Laboratory[_city], 0f, false);
                    break;

                case Action.Start:
                case Action.Continue:
                    Play(_city, false);
                    break;

                case Action.Restart:
                case Action.CancelRestart:
                    _confirming = action == Action.Restart;
                    FillActions();
                    _audio.Hover();
                    break;

                case Action.ConfirmRestart:
                    Play(_city, true);
                    break;
            }
        }

        private void Play(int city, bool fromScratch)
        {
            City to = _cities[city];
            _audio.Buy(0);
            GameFlow.EnterMap(to.Map, to.Darkness, fromScratch);
        }

        private void Back()
        {
            if (_confirming)
            {
                _confirming = false;
                FillActions();
                _audio.Hover();
                return;
            }

            if (_screen != Screens.Cover)
            {
                _screen = Screens.Cover;
                _city = Home;
                _audio.Close();
            }
        }

        private void SelectCity(int city)
        {
            if (city != _city)
            {
                _city = city;
                _confirming = false;
                FillActions();
                _audio.Hover();
            }
        }

        // ------------------------------------------------------------ Ratón y teclado

        private void Update()
        {
            Mouse mouse = Mouse.current;
            if (GameFlow.Busy)
            {
                _pressed = -1; // Entrando en un mapa: ya no se elige nada.
            }
            else if (_consent.IsOpen)
            {
                _consent.Tick(mouse);
                _consentLast = true;
                _lastPointer = Pointer(mouse);
                _pressed = -1;
            }
            else if (_settings.IsOpen)
            {
                _settings.Tick(mouse);
                _consentLast = false;
                _lastPointer = Pointer(mouse);
                _pressed = -1;
            }
            else
            {
                TickKeyboard();
                TickMouse(mouse);
            }

            // Con el menú ya a la vista: cargar la calle lo deja parado un momento.
            if (_appear >= 1f && _backdrop.Map == null && !GameFlow.Busy && !DevCapture.Active)
            {
                LoadBackdrop(Home);
            }

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            _live = Mathf.MoveTowards(_live, _backdrop.Ready ? 1f : 0f, dt / 0.8f);
            _gone = Mathf.MoveTowards(_gone, _leaving ? 1f : 0f, dt / 0.6f);
            _appear = Mathf.MoveTowards(_appear, 1f, dt / 0.9f);
            _mapsAmount = Mathf.MoveTowards(_mapsAmount, _screen == Screens.Maps ? 1f : 0f, dt / FadeSeconds);
            _creditsAmount = Mathf.MoveTowards(_creditsAmount, _screen == Screens.Credits ? 1f : 0f, dt / FadeSeconds);
            _settingsAmount = Mathf.MoveTowards(_settingsAmount, _settings.IsOpen || _consent.IsOpen ? 1f : 0f, dt / FadeSeconds);
            for (int i = 0; i < _rowLit.Length; i++)
            {
                _rowLit[i] = Mathf.MoveTowards(_rowLit[i], i == _row ? 1f : 0f, dt * 10f);
            }

            for (int i = 0; i < _actionLit.Length; i++)
            {
                _actionLit[i] = Mathf.MoveTowards(_actionLit[i], i == _action ? 1f : 0f, dt * 10f);
            }

            for (int i = 0; i < _cities.Length; i++)
            {
                _cities[i].Lit = Mathf.MoveTowards(_cities[i].Lit, i == _city ? 1f : 0f, dt * 6f);
            }
        }

        private void TickKeyboard()
        {
            if (Controls.BackPressed)
            {
                Back();
                return;
            }

            bool enter = Controls.AcceptPressed;
            int down = Controls.StepDown;
            int right = Controls.StepRight;
            if (_screen == Screens.Cover)
            {
                if (enter)
                {
                    Choose(_rows[_row]);
                }
                else if (down != 0)
                {
                    Pick(ref _row, (_row + down + _rows.Count) % _rows.Count);
                }
            }
            else if (_screen == Screens.Credits)
            {
                if (enter)
                {
                    Back();
                }
            }
            else if (enter)
            {
                if (_actions.Count > 0)
                {
                    Choose(_actions[_action]);
                }
                else
                {
                    _audio.Error();
                }
            }
            else if (right != 0)
            {
                SelectCity((_city + right + _cities.Length) % _cities.Length);
            }
            else if (down != 0 && _actions.Count > 0)
            {
                Pick(ref _action, (_action + down + _actions.Count) % _actions.Count);
            }
        }

        private void Pick(ref int selected, int value)
        {
            if (selected != value)
            {
                selected = value;
                _audio.Hover();
            }
        }

        // Lo que hay bajo el ratón en los mapas: 0..2 las fichas, 10.. las opciones de la elegida, 100 volver.
        private const int ActionTarget = 10;
        private const int BackTarget = 100;

        private void TickMouse(Mouse mouse)
        {
            if (mouse == null)
            {
                return;
            }

            Vector2 pointer = Pointer(mouse);
            if (_appear < 0.5f)
            {
                _lastPointer = pointer; // Al llegar, el ratón quieto donde se quedó no elige nada (podría caer en «Salir»).
            }

            int hover = _screen == Screens.Cover ? RowAt(pointer) : TargetAt(pointer);

            // Un ratón quieto no le quita la selección al teclado.
            if (hover >= 0 && (pointer - _lastPointer).sqrMagnitude > 1f)
            {
                if (_screen == Screens.Cover)
                {
                    Pick(ref _row, hover);
                }
                else if (hover < ActionTarget && !_confirming)
                {
                    SelectCity(hover);
                }
                else if (hover >= ActionTarget && hover < BackTarget)
                {
                    Pick(ref _action, hover - ActionTarget);
                }
            }

            _lastPointer = pointer;
            if (mouse.leftButton.wasPressedThisFrame)
            {
                _pressed = hover;
            }

            if (mouse.leftButton.wasReleasedThisFrame)
            {
                bool chosen = hover >= 0 && hover == _pressed;
                _pressed = -1;
                if (!chosen)
                {
                    return;
                }

                if (_screen == Screens.Cover)
                {
                    Choose(_rows[hover]);
                }
                else if (hover == BackTarget)
                {
                    _confirming = false;
                    Back();
                }
                else if (hover >= ActionTarget)
                {
                    Choose(_actions[hover - ActionTarget]);
                }
                else
                {
                    SelectCity(hover);
                }
            }
        }

        private int RowAt(Vector2 pointer)
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                if (RowRect(i).Contains(pointer))
                {
                    return i;
                }
            }

            return -1;
        }

        private int TargetAt(Vector2 pointer)
        {
            if (BackRect.Contains(pointer))
            {
                return BackTarget;
            }

            if (_screen == Screens.Credits)
            {
                return -1;
            }

            for (int i = 0; i < _actions.Count; i++)
            {
                if (ActionRect(i).Contains(pointer))
                {
                    return ActionTarget + i;
                }
            }

            for (int i = 0; i < _cities.Length; i++)
            {
                if (CardRect(i).Contains(pointer))
                {
                    return i;
                }
            }

            return -1;
        }

        private static Vector2 Pointer(Mouse mouse)
        {
            Vector2 raw = mouse != null ? mouse.position.ReadValue() : Vector2.zero;
            return new Vector2(raw.x, Screen.height - raw.y);
        }

        // ------------------------------------------------------------ Medidas

        // La altura manda; en pantallas más estrechas que 16:9 se encoge para que quepan las tres fichas.
        private static float U => Mathf.Min(HudPainter.Unit, Screen.width / 1700f);

        private static float Middle => 0.5f * Screen.height;

        private static float Y(float design) => Middle + (design - 540f) * U;

        private static Rect RowRect(int row) => new Rect((Left - 40f) * U, Y(RowsTop + row * RowStep), 520f * U, 60f * U);

        private static Rect CardRect(int card)
        {
            float width = 3f * CardWidth + 2f * CardGap;
            return new Rect(0.5f * Screen.width + (card * (CardWidth + CardGap) - 0.5f * width) * U, Y(CardTop), CardWidth * U, CardHeight * U);
        }

        private Rect ActionRect(int action)
        {
            Rect card = CardRect(_city);
            float bottom = card.yMax - 26f * U;
            return new Rect(card.x, bottom - (_actions.Count - action) * ActionStep * U, card.width, ActionStep * U);
        }

        private static Rect BackRect => new Rect(0.5f * Screen.width - 120f * U, Y(CardTop + CardHeight + 46f), 240f * U, 52f * U);

        // ------------------------------------------------------------ Dibujo

        private void OnGUI()
        {
            GUI.depth = -20;
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            float appear = Mathf.SmoothStep(0f, 1f, _appear);
            float settings = Mathf.SmoothStep(0f, 1f, _settingsAmount);
            float maps = Mathf.SmoothStep(0f, 1f, _mapsAmount);
            float credits = Mathf.SmoothStep(0f, 1f, _creditsAmount);
            float stay = Mathf.SmoothStep(0f, 1f, 1f - _gone);
            DrawBackground(Mathf.Max(maps, credits), settings, _overGame ? appear * stay : stay);

            float menu = appear * stay * Mathf.SmoothStep(0f, 1f, 1f - 2f * _settingsAmount);
            DrawCover(menu * Mathf.SmoothStep(0f, 1f, 1f - 2f * Mathf.Max(_mapsAmount, _creditsAmount)));
            DrawCredits(menu * Mathf.SmoothStep(0f, 1f, 2f * _creditsAmount - 1f));
            DrawMaps(menu * Mathf.SmoothStep(0f, 1f, 2f * _mapsAmount - 1f));
            float page = appear * Mathf.SmoothStep(0f, 1f, 2f * _settingsAmount - 1f);
            if (_consentLast)
            {
                _consent.Draw(page);
            }
            else
            {
                _settings.Draw(page);
            }

            if (appear < 1f && !_overGame)
            {
                Shade(new Rect(0f, 0f, Screen.width, Screen.height), 1f - appear);
            }
        }

        private static void Shade(Rect rect, float alpha)
        {
            Color color = HudPainter.WithAlpha(Night, alpha);
            MenuPhotos.Gradient(rect, color, color, false);
        }

        /// <summary>
        /// La ciudad elegida llenando la pantalla. La de fondo es la calle de verdad en cuanto está lista; hasta entonces, y
        /// en las demás, su foto, acercándose y alejándose muy despacio.
        /// </summary>
        /// <param name="shown">Lo que está puesto el menú: al entrar en la partida, sus sombras se van con él.</param>
        private void DrawBackground(float maps, float settings, float shown)
        {
            var screen = new Rect(0f, 0f, Screen.width, Screen.height);
            float time = Time.unscaledTime;
            float zoom = 1.07f + 0.03f * Mathf.Sin(time * 0.09f);
            var focus = new Vector2(0.5f + 0.015f * Mathf.Sin(time * 0.06f), 0.5f);
            for (int i = 0; i < _cities.Length; i++)
            {
                City city = _cities[i];
                float alpha = _live <= 0f ? (i == _city ? 1f : city.Lit)
                    : city.Map == _backdrop.Map ? (1f - _live) * city.Lit
                    : city.Lit * shown;
                if (alpha > 0f)
                {
                    city.Photos.Draw(screen, city.Darkness, focus, zoom, 1f, alpha);
                }
            }

            Shade(screen, 0.82f * shown * Mathf.Max(maps, settings));
            float side = 0.94f * shown * (1f - Mathf.Max(maps, settings));
            float flat = 0.2f * Screen.width; // Oscuro del todo bajo el menú y luego se abre a la ciudad.
            MenuPhotos.Gradient(new Rect(0f, 0f, flat, Screen.height), HudPainter.WithAlpha(Night, side), HudPainter.WithAlpha(Night, 0.86f * side), false);
            MenuPhotos.Gradient(new Rect(flat, 0f, 0.4f * Screen.width, Screen.height), HudPainter.WithAlpha(Night, 0.86f * side), HudPainter.WithAlpha(Night, 0f), false);
            MenuPhotos.Gradient(new Rect(0f, 0.72f * Screen.height, Screen.width, 0.28f * Screen.height), HudPainter.WithAlpha(Night, 0f), HudPainter.WithAlpha(Night, 0.6f * shown), true);
        }

        private void DrawCover(float alpha)
        {
            if (alpha <= 0f)
            {
                return;
            }

            float u = U;
            float scale = u / HudPainter.Unit;
            DrawLogo(alpha, u, scale);
            if (_backdrop.Loading)
            {
                HudPainter.Text(new Rect(Screen.width - 640f * u, Screen.height - 84f * u, 600f * u, 44f * u), Loc.T("Llenando la calle…", "Filling the street…"), 24f * scale,
                    TextAnchor.MiddleRight, HudPainter.WithAlpha(HudPainter.Bone, 0.7f * alpha), FontStyle.Italic);
            }

            int last = LastPlayed;
            for (int i = 0; i < _rows.Count; i++)
            {
                Rect row = RowRect(i);
                float lit = _rowLit[i];
                float x = Left * u + 14f * lit * u;
                if (HudPainter.Begin())
                {
                    HudPainter.Sprite(TreeSprite.DiamondFace, new Vector2(x - 28f * u, row.center.y), 14f * u, HudPainter.WithAlpha(HudPainter.Violet, 0.95f * lit * alpha));
                    HudPainter.End();
                }

                string label = Label(_rows[i]);
                HudPainter.Text(new Rect(x, row.y, row.width, row.height), label, RowSize * scale, TextAnchor.MiddleLeft,
                    HudPainter.WithAlpha(Color.Lerp(HudPainter.Bone, HudPainter.BoneWarm, lit), Mathf.Lerp(0.78f, 1f, lit) * alpha));
                if (_rows[i] == Row.Continue)
                {
                    City city = _cities[last];
                    float after = x + HudPainter.Measure(label, RowSize * scale).x + 24f * u;
                    HudPainter.Text(new Rect(after, row.y + 4f * u, row.width, row.height), $"{city.Name} · {Deaths(city.Dead)}", 25f * scale, TextAnchor.MiddleLeft,
                        HudPainter.WithAlpha(HudPainter.Violet, 0.95f * alpha), FontStyle.Italic);
                }
            }
        }

        /// <summary>El logo de la tienda: «Gazillion» en hueso y «Souls» en violeta, estampado con el sello de la calavera.</summary>
        private static void DrawLogo(float alpha, float u, float scale)
        {
            HudPainter.Text(new Rect(Left * u, Y(180f), 800f * u, 150f * u), "Gazillion", 138f * scale, TextAnchor.MiddleLeft,
                HudPainter.WithAlpha(HudPainter.BoneWarm, alpha), FontStyle.Bold);

            MenuPhotos.Stamp(new Vector2((Left + 235f) * u, Y(418f)), 626f * u, alpha); // Con el margen del brillo: el recuadro mide unos 480.
        }

        private void DrawCredits(float alpha)
        {
            if (alpha <= 0f)
            {
                return;
            }

            float u = U;
            float scale = u / HudPainter.Unit;
            void Line(float y, string text, float size, Color color, FontStyle style = FontStyle.Normal) =>
                HudPainter.Text(new Rect(0f, Y(y) - 50f * u, Screen.width, 100f * u), text, size * scale, TextAnchor.MiddleCenter, HudPainter.WithAlpha(color, color.a * alpha), style);

            Color dim = HudPainter.WithAlpha(HudPainter.Bone, 0.7f);
            Line(135f, Loc.T("Créditos", "Credits"), 64f, HudPainter.Bone, FontStyle.Bold);
            if (HudPainter.Begin())
            {
                HudPainter.Ornament(new Vector2(0.5f * Screen.width, Y(197f)), 190f * u, HudPainter.WithAlpha(HudPainter.Violet, 0.6f * alpha));
                HudPainter.End();
            }

            Line(290f, Loc.T("Un juego de", "A game by"), 26f, dim, FontStyle.Italic);
            Line(352f, Loc.T("Egoitz y Mikel", "Egoitz and Mikel"), 58f, HudPainter.BoneWarm, FontStyle.Bold);
            Line(462f, Loc.T("Letras", "Typefaces"), 26f, dim, FontStyle.Italic);
            Line(508f, Loc.T("New Rocker, de Pablo Impallari, Brenda Gallo y Rodrigo Fuenzalida", "New Rocker, by Pablo Impallari, Brenda Gallo and Rodrigo Fuenzalida"), 28f, HudPainter.Bone);
            Line(548f, Loc.T("Grenze, de The Grenze Project Authors (Omnibus-Type)", "Grenze, by The Grenze Project Authors (Omnibus-Type)"), 28f, HudPainter.Bone);
            Line(588f, Loc.T("Noto Sans, de The Noto Project Authors y Adobe", "Noto Sans, by The Noto Project Authors and Adobe"), 28f, HudPainter.Bone);
            Line(628f, Loc.T("Todas, con licencia SIL Open Font License 1.1", "All under the SIL Open Font License 1.1"), 22f, dim);
            Line(696f, Loc.T("Hecho con Unity", "Made with Unity"), 28f, HudPainter.Bone);
            Line(766f, Loc.T("Si alguien de la calle te suena, es una parodia. Nadie de verdad ha posado para esto.", "If someone on the street looks familiar, it's a parody. Nobody real posed for this."), 24f, dim);
            Line(830f, Loc.T("Y gracias a los 150.000 que pasaban por allí.", "And thanks to the 150,000 who were just passing by."), 28f, HudPainter.Violet, FontStyle.Italic);
            HudPainter.Text(BackRect, Loc.T("Volver", "Back"), 30f * scale, TextAnchor.MiddleCenter, HudPainter.WithAlpha(HudPainter.Bone, alpha));
        }

        private void DrawMaps(float alpha)
        {
            if (alpha <= 0f)
            {
                return;
            }

            float u = U;
            float scale = u / HudPainter.Unit;
            HudPainter.Text(new Rect(0f, Y(90f), Screen.width, 90f * u), _lab ? LabName : Loc.T("Elige ciudad", "Choose a city"), 64f * scale, TextAnchor.MiddleCenter,
                HudPainter.WithAlpha(HudPainter.Bone, alpha), FontStyle.Bold);
            for (int i = 0; i < _cities.Length; i++)
            {
                DrawCard(i, alpha, u, scale);
            }

            HudPainter.Text(BackRect, Loc.T("Volver", "Back"), 30f * scale, TextAnchor.MiddleCenter,
                HudPainter.WithAlpha(HudPainter.Bone, (BackRect.Contains(_lastPointer) ? 1f : 0.65f) * alpha));
        }

        private void DrawCard(int index, float alpha, float u, float scale)
        {
            City city = _cities[index];
            float darkness = _lab ? 0f : city.Darkness;
            Rect card = CardRect(index);
            float lit = Mathf.SmoothStep(0f, 1f, city.Lit);
            bool chosen = index == _city;
            city.Photos.Draw(card, darkness, city.Focus, 1f + 0.05f * lit, Mathf.Lerp(0.5f, 1f, lit), alpha);

            // Sombra abajo, para el texto; más alta en la elegida, que lleva las opciones.
            float shade = Mathf.Lerp(300f, 430f, lit) * u;
            MenuPhotos.Gradient(new Rect(card.x, card.yMax - shade, card.width, 0.55f * shade), HudPainter.WithAlpha(Night, 0f), HudPainter.WithAlpha(Night, 0.88f * alpha), true);
            MenuPhotos.Gradient(new Rect(card.x, card.yMax - 0.45f * shade, card.width, 0.45f * shade), HudPainter.WithAlpha(Night, 0.88f * alpha), HudPainter.WithAlpha(Night, 0.96f * alpha), true);

            // El texto sube para dejar sitio a las opciones.
            float lift = lit * (_actions.Count * ActionStep + 24f) * u;
            float bottom = card.yMax - 36f * u - (chosen ? lift : 0f);
            float inset = 34f * u;
            if (HudPainter.Begin())
            {
                HudPainter.Frame(card.center, 0.5f * card.size, 0f, Mathf.Lerp(1.4f, 3f, lit) * u,
                    HudPainter.WithAlpha(Color.Lerp(HudPainter.BoneDim, HudPainter.Violet, lit), Mathf.Lerp(0.45f, 1f, lit) * alpha));
                if (!_lab)
                {
                    HudPainter.Bar(new Vector2(card.x + inset, bottom - 4f * u), card.width - 2f * inset, darkness, 3.2f * u,
                        Color.Lerp(HudPainter.VioletDeep, HudPainter.Violet, lit), alpha);
                }

                if (!_lab && Demo.Blocks(city.Map))
                {
                    HudPainter.Glyph(UpgradeGlyph.Lock, new Vector2(card.xMax - inset - 14f * u, bottom - 36f * u), 34f * u, HudPainter.WithAlpha(HudPainter.Bone, 0.85f * alpha));
                }

                if (chosen)
                {
                    for (int i = 0; i < _actions.Count; i++)
                    {
                        Rect row = ActionRect(i);
                        float half = 0.5f * HudPainter.Measure(Label(_actions[i]), ActionSize * scale).x + (20f + 6f * _actionLit[i]) * u;
                        Color mark = HudPainter.WithAlpha(HudPainter.Violet, 0.95f * _actionLit[i] * lit * alpha);
                        HudPainter.Sprite(TreeSprite.DiamondFace, new Vector2(row.center.x - half, row.center.y), 12f * u, mark);
                        HudPainter.Sprite(TreeSprite.DiamondFace, new Vector2(row.center.x + half, row.center.y), 12f * u, mark);
                    }
                }

                HudPainter.End();
            }

            float bright = Mathf.Lerp(0.75f, 1f, lit) * alpha;
            var state = new Rect(card.x + inset, bottom - (_lab ? 0f : 54f) * u, card.width - 2f * inset, 36f * u);
            float nameSize = 50f * scale;
            nameSize *= Mathf.Min(1f, state.width / HudPainter.Measure(city.Name, nameSize, FontStyle.Bold).x); // Hay idiomas en los que no cabe.
            HudPainter.Text(new Rect(state.x, state.y - 64f * u, state.width, 64f * u), city.Name, nameSize, TextAnchor.MiddleLeft,
                HudPainter.WithAlpha(HudPainter.BoneWarm, bright), FontStyle.Bold);
            if (!_lab)
            {
                HudPainter.Text(state, chosen && _confirming ? Loc.F($"Se borrarán {Deaths(city.Dead)}", $"{Deaths(city.Dead)} will be erased") : State(city), 26f * scale,
                    TextAnchor.MiddleLeft, HudPainter.WithAlpha(chosen && _confirming ? HudPainter.Ember : HudPainter.Bone, bright));
            }

            if (!_lab && city.HasGame && !city.Finished && !(chosen && _confirming))
            {
                HudPainter.Text(state, Percent(darkness), 26f * scale, TextAnchor.MiddleRight, HudPainter.WithAlpha(HudPainter.Violet, bright), FontStyle.Bold);
            }

            if (!chosen)
            {
                return;
            }

            for (int i = 0; i < _actions.Count; i++)
            {
                HudPainter.Text(ActionRect(i), Label(_actions[i]), ActionSize * scale, TextAnchor.MiddleCenter,
                    HudPainter.WithAlpha(Color.Lerp(HudPainter.Bone, HudPainter.BoneWarm, _actionLit[i]), Mathf.Lerp(0.75f, 1f, _actionLit[i]) * lit * alpha));
            }
        }

        // ------------------------------------------------------------ Textos

        private static string Deaths(int dead) => dead == 1 ? Loc.T("1 muerto", "1 dead") : Loc.F($"{dead.ToString("N0", Loc.Culture)} muertos", $"{dead.ToString("N0", Loc.Culture)} dead");

        /// <summary>Hacia abajo: el 100 % es solo cuando no queda nadie.</summary>
        private static string Percent(float darkness) =>
            darkness < 0.01f ? Loc.T("<1 %", "<1%") : Loc.F($"{Mathf.FloorToInt(100f * darkness)} %", $"{Mathf.FloorToInt(100f * darkness)}%");

        private static string State(City city)
        {
            if (Demo.Blocks(city.Map))
            {
                return Demo.OnlyInFullGame;
            }

            if (!city.HasGame)
            {
                return Loc.T("Todos vivos", "Everyone alive");
            }

            return !city.Finished ? Deaths(city.Dead) : Demo.Active ? Loc.T("Medianoche", "Midnight") : Loc.T("No queda nadie", "Nobody left");
        }

        private static string LabName => Loc.T("Laboratorio", "Laboratory");

        private static string Label(Row row) => row switch
        {
            Row.Continue => Loc.T("Continuar", "Continue"),
            Row.Play => Loc.T("Jugar", "Play"),
            Row.Settings => Loc.T("Ajustes", "Settings"),
            Row.Credits => Loc.T("Créditos", "Credits"),
            Row.Laboratory => LabName,
            Row.PlaytestData => Loc.T("Mis datos de prueba", "My playtest data"),
            _ => Loc.T("Salir", "Quit"),
        };

        private static string Label(Action action) => action switch
        {
            Action.Start => Loc.T("Empezar", "Start"),
            Action.Continue => Loc.T("Continuar", "Continue"),
            Action.Restart => Loc.T("Empezar de cero", "Start over"),
            Action.ConfirmRestart => Loc.T("Borrar y empezar", "Erase and start"),
            _ => Loc.T("Dejarlo como está", "Keep it"),
        };

        // ------------------------------------------------------------ Capturas

        /// <summary>Una partida de mentira en un mapa (0..2), para las capturas. Con <paramref name="dead"/> &lt; 0, ninguna.</summary>
        internal void DebugGame(int city, int dead, int total)
        {
            _cities[city].HasGame = dead >= 0;
            _cities[city].Dead = Mathf.Max(0, dead);
            _cities[city].Total = total;
            _cities[city].SavedAt = DateTime.Now;
            _city = Home;
            FillRows();
            FillActions();
        }

        internal void DebugAccept() => Choose(_rows[_row]);

        /// <summary>Pone detrás la calle de un mapa (0..2), que en las capturas no se carga sola.</summary>
        internal void DebugBackdrop(int city)
        {
            LoadBackdrop(city);
            _city = city;
        }

        /// <summary>«portada», «mapas N» (con la ficha N elegida), «borrar N» (con el aviso) «ajustes» o «permiso» (el aviso de los probadores), para las capturas.</summary>
        internal void DebugShow(string screen, int city)
        {
            _screen = screen == "mapas" || screen == "borrar" ? Screens.Maps : Screens.Cover;
            _city = _screen == Screens.Maps ? city : Home;
            _confirming = screen == "borrar";
            _lab = false;
            FillActions();
            if (screen == "permiso")
            {
                _consent.Open(_audio);
            }

            if (screen == "ajustes")
            {
                _settings.Open();
            }
        }
    }
}
