using System.Collections.Generic;
using System.Text;
using GranVia.Gameplay.Upgrades.Tree;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GranVia.Gameplay.Upgrades
{
    /// <summary>
    /// El Árbol de la Muerte (T6c): el árbol de mejoras. Tab lo abre y lo cierra (Esc y la X también
    /// lo cierran).
    ///
    /// Cada mejora es un nodo colocado en <see cref="UpgradeDefinition.NodePosition"/> alrededor de una
    /// calavera, unido por líneas a las mejoras que requiere. Por qué se ve cada nodo:
    ///  - comprado (nivel 1 o más): ficha de hueso con su nivel en números romanos;
    ///  - descubierto: alguna de sus mejoras previas está comprada (o cuelga de la calavera);
    ///  - intuido («?»): cuelga de uno descubierto;
    ///  - el resto, oculto.
    ///
    /// Al pasar el ratón sale una ficha de pergamino. Un clic compra un nivel; mantener pulsado
    /// compra varios seguidos. Al comprar hay estallido, onda, campanada, y la tinta corre por las
    /// líneas y descubre los nodos nuevos. Si no llega, el nodo tiembla y suena sordo. Se mueve
    /// arrastrando (cualquier botón) y se acerca con la rueda; C centra.
    ///
    /// En la partida, desde el principio, el menú tiene una segunda pestaña, la de prestigio (<see cref="PrestigeMenu"/>),
    /// que se dibuja encima y se maneja sola.
    ///
    /// Todo se dibuja por código: iconos y piezas en un atlas (<see cref="TreeAtlasPainter"/>), en una
    /// tanda de GL desde OnGUI, con la calle desenfocada detrás (<see cref="TreeBackdrop"/>) y sonidos
    /// generados (<see cref="TreeAudio"/>). La partida sigue corriendo con el menú abierto (es un
    /// incremental): solo se suelta el ratón y se dejan de mirar y segar (<see cref="GameInput.MenuOpen"/>).
    /// Se crea solo al cargar la escena.
    /// </summary>
    [DefaultExecutionOrder(10)] // Después de la pausa: el Esc que cierra el árbol no la abre.
    public sealed partial class UpgradeTreeMenu : MonoBehaviour
    {
        // Medidas en píxeles a 1080 de alto y zoom 1 (todo se escala con la altura de la pantalla).
        private const float UnitPixels = 116f;
        private const float TileSize = 60f;
        private const float KeystoneSize = 84f;
        private const float RootSize = 124f;
        private const float HintSize = 34f;
        private const float MinZoom = 0.45f;
        private const float MaxZoom = 1.8f;
        private const float DragThreshold = 6f;
        private const float HoldDelay = 0.4f;
        private const float FlowDuration = 0.42f;
        private const float OpenSeconds = 0.22f;
        private const float CloseSeconds = 0.16f;
        private const int MaxParticles = 600;

        private static readonly Color Bone = new Color(0.87f, 0.81f, 0.68f);
        private static readonly Color BoneDim = new Color(0.62f, 0.58f, 0.5f);
        private static readonly Color BoneWarm = new Color(0.93f, 0.85f, 0.66f);
        private static readonly Color LockedFace = new Color(0.2f, 0.19f, 0.19f);
        private static readonly Color Ink = new Color(0.09f, 0.065f, 0.07f);
        private static readonly Color Violet = new Color(0.68f, 0.54f, 1f); // #AD8AFF, el del contagio.
        private static readonly Color Crimson = new Color(0.86f, 0.2f, 0.14f);
        private static readonly Color Ember = new Color(1f, 0.3f, 0.12f);
        private static readonly Color Backdrop = new Color(0.022f, 0.018f, 0.022f);
        private static readonly Color Parchment = new Color(0.93f, 0.87f, 0.74f);

        private const string TipInk = "#231a17";
        private const string TipRed = "#8a1a10";
        private const string TipViolet = "#4b2f8f";

        private enum Visibility
        {
            Hidden = 0,
            Hinted = 1,
            Revealed = 2,
            Owned = 3,
        }

        private sealed class Node
        {
            public UpgradeDefinition Upgrade; // null = la calavera
            public Vector2 Position;
            public float Size;
            public bool Keystone;
            public Color Accent;
            public int Depth;
            public readonly List<Edge> In = new List<Edge>();
            public readonly List<Edge> Out = new List<Edge>();

            public int Level;
            public UpgradeAvailability Availability;
            public double Cost;
            public Visibility Vis;
            public Visibility Next;
            public Visibility ShownFrom;
            public float RevealAt = -1f;
            public bool RevealFxDone = true;
            public bool Seen;

            public float Hover;
            public float Pop;
            public float PopVelocity;
            public float Flash;
            public float ShakeTime = -10f;
            public float Phase;

            public bool IsRoot => Upgrade == null;

            public Visibility Shown(float now) => now >= RevealAt ? Vis : ShownFrom;

            /// <summary>Acaba de aparecer (de oculto o intuido a descubierto, o de oculto a intuido).</summary>
            public bool IsReveal => (ShownFrom < Visibility.Revealed && Vis >= Visibility.Revealed)
                                    || (ShownFrom == Visibility.Hidden && Vis == Visibility.Hinted);
        }

        private sealed class Edge
        {
            public Node From;
            public Node To;
            public int MinLevel;
            public float FlowStart = -10f;
            public float Phase;
        }

        private struct Particle
        {
            public Vector2 Position;
            public Vector2 Velocity;
            public float Age;
            public float Life;
            public float Size;
            public float Gravity;
            public float Drag;
            public float Spin;
            public float Angle;
            public Color Color;
            public TreeSprite Sprite;
            public float Additive;
            public bool Stretch;
        }

        private struct Wave
        {
            public Vector2 Position;
            public float Born;
            public float Duration;
            public float From;
            public float To;
            public Color Color;
            public float Additive;
            public TreeSprite Sprite;
        }

        /// <summary>Alma que vuela del contador al nodo comprado (lo que se paga, a dónde va).</summary>
        private struct SoulMote
        {
            public Node Target;
            public float Born;
            public float Duration;
            public float Bend;
            public float Size;
        }

        private struct Floater
        {
            public Vector2 Position;
            public string Text;
            public float Born;
            public Color Color;
        }

        private struct Mote
        {
            public Vector2 Position; // fracción de pantalla
            public float Speed;
            public float Size;
            public float Alpha;
            public float Phase;
        }

        private struct Badge
        {
            public Vector2 Center;
            public string Text;
            public Color TextColor;
            public Color Fill;
            public float Alpha;
        }

        private readonly List<Node> _nodes = new List<Node>();
        private readonly List<Edge> _edges = new List<Edge>();
        private readonly Dictionary<string, Node> _byId = new Dictionary<string, Node>();
        private readonly List<Particle> _particles = new List<Particle>();
        private readonly List<Wave> _waves = new List<Wave>();
        private readonly List<Floater> _floaters = new List<Floater>();
        private readonly List<SoulMote> _soulMotes = new List<SoulMote>();
        private readonly List<Badge> _badges = new List<Badge>();
        private readonly List<(Vector2 center, float size, float alpha)> _hints = new List<(Vector2, float, float)>();
        private readonly Queue<(float time, double earned)> _earnings = new Queue<(float, double)>();
        private readonly StringBuilder _text = new StringBuilder();
        private Mote[] _motes;
        private Node _root;
        private UpgradeCatalog _builtFor;

        private bool _open;
        private float _openAmount;
        private float _openedAt = -10f;
        private FirstPersonPlayer _player;
        private UpgradeSystem _upgrades;
        private TreeBatch _batch;
        private TreeAudio _audio;

        /// <summary>Los sonidos del árbol, que también usa la rueda de armas (null hasta que se crean).</summary>
        internal TreeAudio Audio => _audio;
        private TreeBackdrop _backdrop;

        private Vector2 _pan;
        private Vector2? _panTarget;
        private Vector2 _panVelocity;
        private float _zoom = 1f;
        private float _zoomTarget = 1f;
        private Vector2 _zoomPivot;
        private bool _viewInitialized;
        private bool _viewTouched; // El jugador movió la cámara: ya no se encuadra sola (C la devuelve).
        private bool _fitPending; // Ha aparecido algo: encuadrar en cuanto suelte el ratón.
        private float _ui = 1f;

        private Vector2 _pointer;
        private Vector2? _debugPointer;
        private Node _hover;
        private Node _press;
        private bool _pressClose;
        private bool _closeHover;
        private float _closeHoverAmount;
        private bool _pressLanguage;
        private bool _languageHover;
        private bool _pressTab;
        private bool _tabHover;
        private float _tabHoverAmount;
        private float _languageHoverAmount;
        private Vector2 _pressPosition;
        private Node _rightPress;
        private Vector2 _rightPressPosition;
        private Vector2 _lastDrag;
        private bool _dragging;
        private int _repeats;
        private float _nextRepeat;

        private Node _tooltipNode;
        private float _tooltipAmount;
        private float _denyFlash;
        private float _shakeStart = -10f;
        private float _shakeStrength;
        private Vector2 _shakeOffset;
        private float _screenFlash;
        private float _rootFlare;
        private int _purchaseStreak;
        private float _lastPurchase = -10f;
        private float _lastRevealSound = -10f;
        private double _shownSouls;
        private float _spendFlash;
        private float _rate;
        private float _nextRateSample;

        private float _stylesUi = -1f;
        private readonly Dictionary<GUIStyle, FontStyle> _faces = new Dictionary<GUIStyle, FontStyle>();
        private GUIStyle _soulsStyle;
        private GUIStyle _rateStyle;
        private GUIStyle _titleStyle;
        private GUIStyle _footerStyle;
        private GUIStyle _badgeStyle;
        private GUIStyle _hintStyle;
        private GUIStyle _floaterStyle;
        private GUIStyle _tipTitle;
        private GUIStyle _tipLevel;
        private GUIStyle _tipSub;
        private GUIStyle _tipBody;
        private GUIStyle _tipEffect;
        private GUIStyle _tipCost;
        private GUIStyle _tipFlavor;

        public static UpgradeTreeMenu Instance { get; private set; }

        public bool IsOpen => _open;

        internal static void CreateInstance()
        {
            if (FindAnyObjectByType<UpgradeTreeMenu>() != null)
            {
                return;
            }

            new GameObject(nameof(UpgradeTreeMenu)).AddComponent<UpgradeTreeMenu>();
        }

        private void Awake()
        {
            Instance = this;
            _motes = new Mote[70];
            for (int i = 0; i < _motes.Length; i++)
            {
                _motes[i] = new Mote
                {
                    Position = new Vector2(Random.value, Random.value),
                    Speed = Random.Range(0.006f, 0.022f),
                    Size = Random.Range(1.4f, 3.6f),
                    Alpha = Random.Range(0.05f, 0.2f),
                    Phase = Random.value * 10f,
                };
            }
        }

        private void Start()
        {
            _batch = new TreeBatch();
            _backdrop = new TreeBackdrop(gameObject);
            _audio = new TreeAudio(gameObject);
            StartCoroutine(_audio.Build());
            PrestigeBackstage.Begin();
            _firstFrame = Time.frameCount;
        }

        private void OnDisable()
        {
            if (_open)
            {
                SetOpen(false);
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }

            _batch?.Dispose();
            _backdrop?.Dispose();
        }

        // ------------------------------------------------------------ Abrir y cerrar

        public void SetOpen(bool open)
        {
            if (open == _open)
            {
                return;
            }

            _open = open;
            GameInput.MenuOpen = open;
            float now = Time.unscaledTime;

            if (_player == null)
            {
                _player = FindAnyObjectByType<FirstPersonPlayer>();
            }

            if (open)
            {
                _openedAt = now;
                _press = null;
                _dragging = false;
                if (EnsureBuilt())
                {
                    // Lo que cambió con el menú cerrado cuenta como «aún no visto» (se muestra abajo).
                    _open = false;
                    UpdateStates(now, null);
                    _open = true;
                    if (!_viewInitialized || !_viewTouched)
                    {
                        FitView(true);
                        _viewInitialized = true;
                    }

                    // Lo que se descubrió con el menú cerrado aparece ahora, rama a rama. Si es mucho (partida
                    // cargada), sin ondas ni chispas: solo brotan en orden.
                    int pending = 0;
                    foreach (Node node in _nodes)
                    {
                        pending += !node.Seen && node.Vis > Visibility.Hidden && !node.IsRoot ? 1 : 0;
                    }

                    foreach (Node node in _nodes)
                    {
                        if (!node.Seen && node.Vis > Visibility.Hidden)
                        {
                            node.Seen = true;
                            if (node.IsRoot)
                            {
                                node.ShownFrom = Visibility.Owned;
                            }

                            // Si no, sigue como se vio la última vez (un «?» se convierte; lo nuevo brota de la nada).
                            node.RevealAt = node.IsRoot ? -1f : now + 0.28f + node.Depth * 0.07f;
                            node.RevealFxDone = node.IsRoot || pending > 3;
                        }
                    }
                }

                _shownSouls = SoulBank.Instance != null ? SoulBank.Instance.Souls : 0;
                _audio?.Open();
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else
            {
                _press = null;
                _dragging = false;
                _hover = null;
                PrestigeMenu.CloseTab();
                _audio?.Close();
                if (_player != null && _player.IsFirstPerson)
                {
                    // Volver a jugar directamente, sin un clic extra para capturar el ratón.
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
            }
        }

        // ------------------------------------------------------------ Grafo

        private bool EnsureBuilt()
        {
            if (_upgrades == null)
            {
                _upgrades = UpgradeSystem.Instance;
            }

            if (_upgrades == null || _upgrades.Catalog == null)
            {
                return false;
            }

            if (_builtFor != _upgrades.Catalog)
            {
                BuildGraph(_upgrades.Catalog);
            }

            return true;
        }

        private void BuildGraph(UpgradeCatalog catalog)
        {
            _nodes.Clear();
            _edges.Clear();
            _byId.Clear();
            _hover = _press = _rightPress = _tooltipNode = null;
            _root = new Node
            {
                Size = RootSize,
                Accent = Bone,
                Vis = Visibility.Owned,
                ShownFrom = Visibility.Owned,
            };
            _nodes.Add(_root);

            int index = 0;
            foreach (UpgradeDefinition upgrade in catalog.Upgrades)
            {
                if (upgrade == null || Prestige.IsSkill(upgrade))
                {
                    continue;
                }

                Vector2 position = upgrade.NodePosition;
                if (position.sqrMagnitude < 0.01f)
                {
                    // Sin colocar: en un anillo exterior, para que al menos se vea.
                    float angle = index * 2.4f;
                    position = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (5.6f + 0.1f * index);
                }

                var node = new Node
                {
                    Upgrade = upgrade,
                    Position = position,
                    Keystone = upgrade.Keystone,
                    Size = upgrade.Keystone ? KeystoneSize : TileSize,
                    Accent = BranchColor(upgrade.Branch),
                    Phase = Random.value * 6.28f,
                };
                _nodes.Add(node);
                _byId[upgrade.Id] = node;
                index++;
            }

            foreach (Node node in _nodes)
            {
                if (node.IsRoot)
                {
                    continue;
                }

                bool linked = false;
                foreach (UpgradeRequirement requirement in node.Upgrade.Requirements)
                {
                    if (requirement.upgrade != null && _byId.TryGetValue(requirement.upgrade.Id, out Node parent))
                    {
                        AddEdge(parent, node, requirement.minLevel);
                        linked = true;
                    }
                }

                if (!linked)
                {
                    AddEdge(_root, node, 0);
                }
            }

            // Profundidad desde la calavera (para que el árbol aparezca rama a rama).
            var queue = new Queue<Node>();
            foreach (Node node in _nodes)
            {
                node.Depth = -1;
            }

            _root.Depth = 0;
            queue.Enqueue(_root);
            while (queue.Count > 0)
            {
                Node node = queue.Dequeue();
                foreach (Edge edge in node.Out)
                {
                    if (edge.To.Depth < 0)
                    {
                        edge.To.Depth = node.Depth + 1;
                        queue.Enqueue(edge.To);
                    }
                }
            }

            foreach (Node node in _nodes)
            {
                node.Depth = Mathf.Max(node.Depth, 0);
            }

            _builtFor = catalog;
            _viewInitialized = false;
        }

        private void AddEdge(Node from, Node to, int minLevel)
        {
            var edge = new Edge { From = from, To = to, MinLevel = minLevel, Phase = Random.value };
            from.Out.Add(edge);
            to.In.Add(edge);
            _edges.Add(edge);
        }

        internal static Color BranchColor(UpgradeBranch branch)
        {
            return branch switch
            {
                UpgradeBranch.Siega => new Color(0.95f, 0.9f, 0.8f),
                UpgradeBranch.Sombra => new Color(0.68f, 0.54f, 1f),
                UpgradeBranch.Carniceria => new Color(0.9f, 0.27f, 0.36f),
                UpgradeBranch.Cosecha => new Color(1f, 0.76f, 0.36f),
                UpgradeBranch.Aura => new Color(0.44f, 0.86f, 0.9f),
                UpgradeBranch.Arsenal => new Color(1f, 0.46f, 0.34f),
                UpgradeBranch.CuerpoACuerpo => new Color(0.9f, 0.27f, 0.36f),
                UpgradeBranch.Distancia => new Color(1f, 0.62f, 0.3f),
                UpgradeBranch.Magia => new Color(0.68f, 0.54f, 1f),
                UpgradeBranch.Jugador => new Color(0.44f, 0.86f, 0.9f),
                _ => Bone,
            };
        }

        /// <summary>
        /// Niveles, costes y visibilidad de cada nodo. Lo que se descubre por una compra aparece
        /// cuando le llega la tinta (<paramref name="purchased"/>); con el menú cerrado, al abrirlo.
        /// </summary>
        private void UpdateStates(float now, Node purchased)
        {
            foreach (Node node in _nodes)
            {
                if (node.IsRoot)
                {
                    continue;
                }

                node.Level = _upgrades.GetLevel(node.Upgrade);
                node.Availability = _upgrades.GetAvailability(node.Upgrade);
                node.Cost = node.Availability == UpgradeAvailability.Maxed ? 0 : _upgrades.GetCost(node.Upgrade);
            }

            foreach (Node node in _nodes)
            {
                if (node.IsRoot)
                {
                    node.Next = Visibility.Owned;
                    continue;
                }

                bool revealed = node.Level > 0;
                foreach (Edge edge in node.In)
                {
                    revealed |= edge.From.IsRoot || edge.From.Level > 0;
                }

                node.Next = node.Level > 0 ? Visibility.Owned : revealed ? Visibility.Revealed : Visibility.Hidden;
            }

            // En la demo, detrás de lo que lleva candado no hay nada que descubrir comprando: se ve la rama entera.
            for (bool changed = Demo.Active; changed;)
            {
                changed = false;
                foreach (Edge edge in _edges)
                {
                    if (edge.To.Next == Visibility.Hidden && !edge.From.IsRoot && edge.From.Level == 0
                        && edge.From.Availability == UpgradeAvailability.FullGame && edge.From.Next == Visibility.Revealed)
                    {
                        edge.To.Next = Visibility.Revealed;
                        changed = true;
                    }
                }
            }

            foreach (Node node in _nodes)
            {
                if (node.Next != Visibility.Hidden)
                {
                    continue;
                }

                foreach (Edge edge in node.In)
                {
                    if (edge.From.Next >= Visibility.Revealed)
                    {
                        node.Next = Visibility.Hinted;
                        break;
                    }
                }
            }

            foreach (Node node in _nodes)
            {
                if (node.Next == node.Vis)
                {
                    continue;
                }

                if (node.Next < node.Vis)
                {
                    // Partida nueva o cargada: se vuelve a ocultar sin más.
                    node.Vis = node.ShownFrom = node.Next;
                    node.RevealAt = -1f;
                    node.RevealFxDone = true;
                    node.Seen = node.Vis == Visibility.Hidden || node.Seen;
                    continue;
                }

                node.ShownFrom = node.Shown(now);
                node.Vis = node.Next;
                if (_open)
                {
                    bool byInk = false;
                    if (purchased != null)
                    {
                        foreach (Edge edge in node.In)
                        {
                            byInk |= edge.From == purchased;
                        }
                    }

                    node.RevealAt = now + (byInk ? FlowDuration : 0.02f);
                    _fitPending = true;
                    node.RevealFxDone = !node.IsReveal;
                    node.Seen = true;
                }
                else
                {
                    node.Seen = false;
                }
            }
        }

        // ------------------------------------------------------------ Bucle

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (!GameInput.Paused && !GameInput.AtMenu && !GameFlow.Busy)
            {
                if (Controls.TreePressed && !GameInput.Cinematic)
                {
                    SetOpen(!_open);
                }
                else if (_open && (Controls.BackPressed || Controls.PausePressed))
                {
                    SetOpen(false);
                }
                else if (_open && PrestigeMenu.TabUnlocked && Controls.TabPressed)
                {
                    ToggleTab();
                }
                else if (_open && keyboard != null && keyboard.lKey.wasPressedThisFrame)
                {
                    ToggleLanguage();
                }
                else if (_open && ((keyboard != null && keyboard.cKey.wasPressedThisFrame) || Controls.PadCenter))
                {
                    FitView(false);
                }
            }

            if (_open && GameInput.Cinematic)
            {
                SetOpen(false); // Empieza el final: el árbol se aparta.
            }

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            float now = Time.unscaledTime;
            _openAmount = Mathf.MoveTowards(_openAmount, _open ? 1f : 0f, dt / (_open ? OpenSeconds : CloseSeconds));
            _backdrop?.SetAmount(Time.frameCount == _firstFrame ? RehearsedBlur : Smooth(_openAmount));
            SampleRate(now);

            if (_openAmount <= 0f || !EnsureBuilt())
            {
                return;
            }

            _ui = UiScale;
            UpdateStates(now, null);
            if (_open && PrestigeMenu.TabOpen)
            {
                _hover = _press = _rightPress = null; // Está delante la otra pestaña.
                _dragging = _closeHover = _languageHover = _tabHover = false;
                _pressClose = _pressLanguage = _pressTab = false;
            }
            else if (_open)
            {
                HandlePointer(now, dt);
                if (_fitPending && !_viewTouched && _press == null && !_dragging && now - _lastPurchase > 0.3f)
                {
                    _fitPending = false;
                    FitView(false, true);
                }
            }

            UpdateView(dt);
            Animate(now, dt);
        }

        private void HandlePointer(float now, float dt)
        {
            Mouse mouse = Mouse.current;
            if (Controls.PadActive && !_debugPointer.HasValue)
            {
                HandlePad(now, dt);
                return;
            }

            if (_debugPointer.HasValue)
            {
                _pointer = _debugPointer.Value;
            }
            else if (mouse != null)
            {
                Vector2 raw = mouse.position.ReadValue();
                _pointer = new Vector2(raw.x, Screen.height - raw.y);
            }

            _closeHover = CloseButtonCenter().x > 0f && (_pointer - CloseButtonCenter()).magnitude < 22f * _ui;
            _languageHover = !_closeHover && (_pointer - LanguageButtonCenter()).magnitude < 22f * _ui;
            _tabHover = PrestigeMenu.TabUnlocked && PrestigeMenu.TabRect(1).Contains(_pointer);
            Node hover = _closeHover || _languageHover || _tabHover || _dragging ? null : PickNode(_pointer, now);
            if (hover != _hover)
            {
                _hover = hover;
                if (hover != null)
                {
                    _audio?.Hover();
                    _tooltipNode = hover;
                }
            }

            if (mouse == null || _debugPointer.HasValue)
            {
                return;
            }

            if (mouse.leftButton.wasPressedThisFrame)
            {
                _pressPosition = _pointer;
                _lastDrag = _pointer;
                _press = hover;
                _pressTab = _tabHover;
                _pressClose = _closeHover;
                _pressLanguage = _languageHover;
                _dragging = false;
                _repeats = 0;
                _nextRepeat = now + HoldDelay;
                _panTarget = null;
            }

            if (mouse.rightButton.wasPressedThisFrame && Laboratorio.Active)
            {
                // Laboratorio: clic derecho sobre un nodo (sin arrastrar) le baja un nivel. Al soltar se vuelve a mirar qué nodo hay
                // debajo: mientras se arrastra, hover es null.
                _rightPress = hover;
                _rightPressPosition = _pointer;
            }

            if (mouse.rightButton.wasPressedThisFrame || mouse.middleButton.wasPressedThisFrame)
            {
                _dragging = true;
                _press = null;
                _lastDrag = _pointer;
                _panTarget = null;
            }

            bool held = mouse.leftButton.isPressed || mouse.rightButton.isPressed || mouse.middleButton.isPressed;
            if (held)
            {
                if (!_dragging && mouse.leftButton.isPressed && _repeats == 0 && !_pressClose && !_pressLanguage && !_pressTab
                    && (_pointer - _pressPosition).magnitude > DragThreshold * _ui)
                {
                    _dragging = true;
                    _press = null;
                }

                if (_dragging)
                {
                    Vector2 delta = _pointer - _lastDrag;
                    _viewTouched |= delta.sqrMagnitude > 0f;
                    Vector2 move = new Vector2(-delta.x, delta.y) / Scale;
                    _pan += move;
                    _panVelocity = Vector2.Lerp(_panVelocity, move / Mathf.Max(dt, 1e-3f), 0.5f);
                    _lastDrag = _pointer;
                }
                else if (_press != null && mouse.leftButton.isPressed && hover == _press && now >= _nextRepeat)
                {
                    // Mantener pulsado: compra una y otra vez, cada vez más deprisa (la primera, con todo el
                    // efecto; si no llega, se nota).
                    if (TryPurchase(_press, _repeats > 0))
                    {
                        _repeats++;
                        _nextRepeat = now + Mathf.Max(0.05f, 0.17f - 0.012f * _repeats);
                    }
                    else
                    {
                        _press = null;
                    }
                }
            }
            else
            {
                if (mouse.leftButton.wasReleasedThisFrame && !_dragging)
                {
                    if (_pressClose && _closeHover)
                    {
                        SetOpen(false);
                    }
                    else if (_pressLanguage && _languageHover)
                    {
                        ToggleLanguage();
                    }
                    else if (_pressTab && _tabHover)
                    {
                        ToggleTab();
                    }
                    else if (_press != null && hover == _press && _repeats == 0)
                    {
                        Click(_press);
                    }
                }

                if (mouse.rightButton.wasReleasedThisFrame && _rightPress != null && PickNode(_pointer, now) == _rightPress
                    && (_pointer - _rightPressPosition).magnitude <= DragThreshold * _ui)
                {
                    Keyboard keyboard = Keyboard.current;
                    Downgrade(_rightPress, keyboard != null && keyboard.shiftKey.isPressed);
                }

                _rightPress = null;
                _press = null;
                _pressClose = false;
                _pressLanguage = false;
                _pressTab = false;
                _dragging = false;
            }

            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f)
            {
                float notches = Mathf.Abs(scroll) >= 10f ? scroll / 120f : scroll;
                _zoomTarget = Mathf.Clamp(_zoomTarget * Mathf.Pow(1.2f, notches), MinZoom, MaxZoom);
                _viewTouched = true;
                _zoomPivot = _pointer;
                _panTarget = null;
            }
        }

        /// <summary>
        /// El árbol con el mando: la palanca izquierda o la cruceta saltan al nodo más cercano hacia ese lado y la vista lo sigue;
        /// la derecha mueve la vista y los gatillos la acercan.
        /// </summary>
        private void HandlePad(float now, float dt)
        {
            _closeHover = _languageHover = _tabHover = _dragging = false;
            _pressClose = _pressLanguage = _pressTab = false;
            if (_hover == null || _hover.Shown(now) == Visibility.Hidden)
            {
                PointAt(NearestNode(_pan, Vector2.zero, now), false);
            }

            Vector2Int step = Controls.PadStep;
            if (step != Vector2Int.zero && _hover != null)
            {
                Node next = NearestNode(_hover.Position, step, now);
                if (next != null)
                {
                    PointAt(next, true);
                }
            }

            if (Controls.PadAccept)
            {
                _press = _hover;
                _repeats = 0;
                _nextRepeat = now + HoldDelay;
            }
            else if (_press != null && _press != _hover)
            {
                _press = null;
            }
            else if (_press != null && Controls.PadAcceptHeld)
            {
                // Mantener pulsado compra una y otra vez, como con el ratón.
                if (now >= _nextRepeat)
                {
                    if (TryPurchase(_press, _repeats > 0))
                    {
                        _repeats++;
                        _nextRepeat = now + Mathf.Max(0.05f, 0.17f - 0.012f * _repeats);
                    }
                    else
                    {
                        _press = null;
                    }
                }
            }
            else if (_press != null)
            {
                if (_repeats == 0)
                {
                    Click(_press);
                }

                _press = null;
            }

            Vector2 move = Controls.PadPan;
            if (move != Vector2.zero)
            {
                _pan += move * (900f * _ui * dt / Scale);
                _panVelocity = Vector2.zero;
                _panTarget = null;
                _viewTouched = true;
            }

            float zoom = Controls.PadZoom;
            if (Mathf.Abs(zoom) > 0.05f)
            {
                _zoomTarget = Mathf.Clamp(_zoomTarget * Mathf.Exp(1.4f * zoom * dt), MinZoom, MaxZoom);
                _zoomPivot = _hover != null ? ToScreen(_hover.Position) : ScreenCenter;
                _panTarget = null;
                _viewTouched = true;
            }

            if (_hover != null)
            {
                _pointer = ToScreen(_hover.Position);
            }
        }

        private void PointAt(Node node, bool heard)
        {
            if (node == null || node == _hover)
            {
                return;
            }

            _hover = node;
            _tooltipNode = node;
            if (heard)
            {
                _audio?.Hover();
            }

            // Si queda cerca del borde, la vista va hacia él: que quepa también su ficha.
            Vector2 away = ToScreen(node.Position) - ScreenCenter;
            if (Mathf.Abs(away.x) > 0.27f * Screen.width || Mathf.Abs(away.y) > 0.27f * Screen.height)
            {
                _panTarget = node.Position;
                _panVelocity = Vector2.zero;
            }
        }

        /// <summary>El nodo a la vista más cercano a un punto; con <paramref name="side"/>, solo los que quedan hacia ese lado.</summary>
        private Node NearestNode(Vector2 from, Vector2 side, float now)
        {
            Node best = null;
            float bestScore = float.MaxValue;
            foreach (Node node in _nodes)
            {
                if (node.Shown(now) == Visibility.Hidden)
                {
                    continue;
                }

                Vector2 to = node.Position - from;
                float distance = to.magnitude;
                float score = distance;
                if (side != Vector2.zero)
                {
                    float along = Vector2.Dot(to, side);
                    if (along < 0.35f * distance || distance < 1e-3f)
                    {
                        continue; // Se aparta demasiado (o es él mismo).
                    }

                    score = distance * (3f - 2f * along / distance); // Mejor de frente que algo más cerca y torcido.
                }

                if (score < bestScore)
                {
                    bestScore = score;
                    best = node;
                }
            }

            return best;
        }

        private void UpdateView(float dt)
        {
            if (Mathf.Abs(_zoom - _zoomTarget) > 1e-4f)
            {
                Vector2 before = ToTree(_zoomPivot);
                _zoom = Mathf.Lerp(_zoom, _zoomTarget, 1f - Mathf.Exp(-dt * 14f));
                _pan += before - ToTree(_zoomPivot);
            }

            if (_panTarget.HasValue)
            {
                _pan = Vector2.Lerp(_pan, _panTarget.Value, 1f - Mathf.Exp(-dt * 8f));
                if ((_pan - _panTarget.Value).sqrMagnitude < 1e-5f)
                {
                    _panTarget = null;
                }
            }
            else if (!_dragging)
            {
                _pan += _panVelocity * dt;
                _panVelocity *= Mathf.Exp(-dt * 7f);
            }

            // Que no se pierda el árbol de vista.
            Vector2 min = new Vector2(-1f, -1f), max = new Vector2(1f, 1f);
            foreach (Node node in _nodes)
            {
                if (node.Vis > Visibility.Hidden)
                {
                    min = Vector2.Min(min, node.Position);
                    max = Vector2.Max(max, node.Position);
                }
            }

            _pan = new Vector2(Mathf.Clamp(_pan.x, min.x - 1f, max.x + 1f), Mathf.Clamp(_pan.y, min.y - 1f, max.y + 1f));
        }

        private void Animate(float now, float dt)
        {
            int found = 0, hinted = 0;
            foreach (Node node in _nodes)
            {
                node.Hover = Mathf.MoveTowards(node.Hover, node == _hover ? 1f : 0f, dt * 9f);
                // Muelle del salto al comprar.
                node.PopVelocity += (-170f * node.Pop - 13f * node.PopVelocity) * dt;
                node.Pop += node.PopVelocity * dt;
                node.Flash = Mathf.Max(0f, node.Flash - dt * 3.2f);

                if (!node.RevealFxDone && now >= node.RevealAt)
                {
                    node.RevealFxDone = true;
                    Revealed(node, now);
                    if (node.Vis == Visibility.Hinted)
                    {
                        hinted++;
                    }
                    else
                    {
                        found++;
                    }
                }
            }

            // Un solo sonido para todo lo que aparece a la vez.
            if (found + hinted > 0 && now - _lastRevealSound > 0.12f)
            {
                _lastRevealSound = now;
                _audio?.Discover(found);
            }

            bool showTooltip = _hover != null && !_dragging;
            _tooltipAmount = Mathf.MoveTowards(_tooltipAmount, showTooltip ? 1f : 0f, dt * (showTooltip ? 9f : 7f));
            _closeHoverAmount = Mathf.MoveTowards(_closeHoverAmount, _closeHover ? 1f : 0f, dt * 8f);
            _tabHoverAmount = Mathf.MoveTowards(_tabHoverAmount, _tabHover ? 1f : 0f, dt * 8f);
            _languageHoverAmount = Mathf.MoveTowards(_languageHoverAmount, _languageHover ? 1f : 0f, dt * 8f);
            _denyFlash = Mathf.Max(0f, _denyFlash - dt * 2.5f);
            _screenFlash = Mathf.Max(0f, _screenFlash - dt * 2.4f);
            _rootFlare = Mathf.Max(0f, _rootFlare - dt * 1.5f);
            _spendFlash = Mathf.Max(0f, _spendFlash - dt * 2f);

            float shake = Mathf.Clamp01((now - _shakeStart) / 0.5f);
            _shakeOffset = shake < 1f ? Random.insideUnitCircle * _shakeStrength * _ui * (1f - shake) * (1f - shake) : Vector2.zero;

            double souls = SoulBank.Instance != null ? SoulBank.Instance.Souls : 0;
            _shownSouls = System.Math.Abs(souls - _shownSouls) < 0.5 ? souls : _shownSouls + (souls - _shownSouls) * (1f - Mathf.Exp(-dt * 12f));

            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                Particle particle = _particles[i];
                particle.Age += dt;
                if (particle.Age >= particle.Life)
                {
                    _particles.RemoveAt(i);
                    continue;
                }

                particle.Velocity.y -= particle.Gravity * dt;
                particle.Velocity *= Mathf.Exp(-particle.Drag * dt);
                particle.Position += particle.Velocity * dt;
                particle.Angle += particle.Spin * dt;
                _particles[i] = particle;
            }

            _waves.RemoveAll(wave => now - wave.Born > wave.Duration);
            _floaters.RemoveAll(floater => now - floater.Born > 1.3f);
            for (int i = _soulMotes.Count - 1; i >= 0; i--)
            {
                SoulMote mote = _soulMotes[i];
                if (now - mote.Born >= mote.Duration)
                {
                    // Llega: el nodo se ilumina un poco y suelta un par de chispas.
                    _soulMotes.RemoveAt(i);
                    mote.Target.Flash = Mathf.Max(mote.Target.Flash, 0.45f);
                    Burst(mote.Target.Position, mote.Target.Size / UnitPixels, 0, 2, mote.Target.Accent);
                }
            }

            for (int i = 0; i < _motes.Length; i++)
            {
                Mote mote = _motes[i];
                mote.Position.y -= mote.Speed * dt;
                mote.Position.x += Mathf.Sin(now * 0.4f + mote.Phase) * 0.004f * dt;
                if (mote.Position.y < -0.02f)
                {
                    mote.Position = new Vector2(Random.value, 1.02f);
                }

                _motes[i] = mote;
            }
        }

        private void SampleRate(float now)
        {
            if (now < _nextRateSample || SoulBank.Instance == null)
            {
                return;
            }

            _nextRateSample = now + 0.5f;
            _earnings.Enqueue((now, SoulBank.Instance.TotalEarned));
            while (_earnings.Count > 21)
            {
                _earnings.Dequeue();
            }

            (float firstTime, double firstEarned) = _earnings.Peek();
            _rate = now - firstTime > 0.9f ? (float)((SoulBank.Instance.TotalEarned - firstEarned) / (now - firstTime)) : 0f;
        }

        // ------------------------------------------------------------ Comprar

        private void Click(Node node)
        {
            float now = Time.unscaledTime;
            if (node.IsRoot)
            {
                node.PopVelocity += 5f;
                _rootFlare = 1f;
                return;
            }

            if (node.Shown(now) == Visibility.Hinted)
            {
                Deny(node);
                return;
            }

            TryPurchase(node, false);
        }

        private bool TryPurchase(Node node, bool repeat)
        {
            float now = Time.unscaledTime;
            if (node.IsRoot || node.Shown(now) < Visibility.Revealed || node.Availability != UpgradeAvailability.Available)
            {
                if (!repeat)
                {
                    Deny(node);
                }

                return false;
            }

            double cost = node.Cost;
            if (!_upgrades.TryBuy(node.Upgrade))
            {
                if (!repeat)
                {
                    Deny(node);
                }

                return false;
            }

            UpdateStates(now, node);
            Celebrate(node, cost, repeat, now);
            return true;
        }

        /// <summary>Laboratorio: baja un nivel (o lo quita entero) sin devolver almas, para probar sin esa mejora.</summary>
        private void Downgrade(Node node, bool toZero)
        {
            if (node.IsRoot || node.Level <= 0)
            {
                Deny(node);
                return;
            }

            float now = Time.unscaledTime;
            _upgrades.SetLevel(node.Upgrade, toZero ? 0 : node.Level - 1);
            UpdateStates(now, null);
            node.ShakeTime = now;
            _audio?.Hover();
            float radius = node.Size / UnitPixels;
            AddWave(node.Position, 2.2f * radius, 0.6f * radius, 0.35f, new Color(0.68f, 0.54f, 1f, 0.6f), 1f, TreeSprite.Ring);
            _floaters.Add(new Floater
            {
                Position = node.Position + new Vector2(0f, 0.9f * radius),
                Text = toZero ? Loc.T("Quitada", "Removed") : Loc.T("−1 nivel", "−1 level"),
                Born = now,
                Color = new Color(0.68f, 0.54f, 1f),
            });
        }

        private void Deny(Node node)
        {
            node.ShakeTime = Time.unscaledTime;
            _denyFlash = 1f;
            _audio?.Error();
        }

        private void Celebrate(Node node, double cost, bool repeat, float now)
        {
            bool keystone = node.Keystone;
            node.PopVelocity += repeat ? 5f : keystone ? 16f : 11f;
            node.Flash = 1f;
            _spendFlash = 1f;
            _rootFlare = Mathf.Max(_rootFlare, keystone ? 1f : 0.45f);

            float radius = node.Size / UnitPixels;
            Color ring = Color.Lerp(node.Accent, Color.white, 0.3f);
            AddWave(node.Position, 0.5f * radius, (keystone ? 3.2f : 2f) * radius, keystone ? 0.75f : 0.5f, new Color(ring.r, ring.g, ring.b, 0.8f), 1f, TreeSprite.Ring);
            AddWave(node.Position, 0.55f * radius, (keystone ? 5f : 3f) * radius, keystone ? 1.1f : 0.7f, new Color(node.Accent.r, node.Accent.g, node.Accent.b, 0.45f), 1f, TreeSprite.Ring);
            AddWave(node.Position, 1f * radius, (keystone ? 3.6f : 2.2f) * radius, 0.4f, new Color(node.Accent.r, node.Accent.g, node.Accent.b, 0.4f), 1f, TreeSprite.Glow);
            Burst(node.Position, radius, repeat ? 5 : keystone ? 40 : 16, repeat ? 3 : keystone ? 30 : 12, node.Accent);

            _floaters.Add(new Floater
            {
                Position = node.Position + new Vector2(0f, 0.9f * radius),
                Text = "−" + GameHud.FormatAmount(cost),
                Born = now,
                Color = new Color(1f, 0.42f, 0.34f),
            });

            if (node.Availability == UpgradeAvailability.Maxed && !keystone)
            {
                _floaters.Add(new Floater { Position = node.Position - new Vector2(0f, 0.6f * radius), Text = Loc.T("Máximo", "Max"), Born = now + 0.15f, Color = Violet });
                AddWave(node.Position, 0.5f * radius, 3.6f * radius, 0.9f, Violet, 1f, TreeSprite.Ring);
            }

            bool uncovers = false;
            foreach (Edge edge in node.Out)
            {
                edge.FlowStart = now;
                uncovers |= !edge.To.RevealFxDone && edge.To.RevealAt > now;
            }

            if (uncovers)
            {
                _audio?.Flow();
            }

            if (keystone)
            {
                _audio?.Keystone();
                _shakeStart = now;
                _shakeStrength = 11f;
                _screenFlash = 1f;
            }
            else
            {
                _purchaseStreak = now - _lastPurchase < 1.4f ? _purchaseStreak + 1 : 0;
                if (node.Level <= 1)
                {
                    _audio?.BuyNew(_purchaseStreak);
                }
                else if (node.Availability == UpgradeAvailability.Maxed)
                {
                    _audio?.Complete();
                }
                else if (repeat)
                {
                    _audio?.Raise(_purchaseStreak);
                }
                else
                {
                    _audio?.Buy(_purchaseStreak);
                }
            }

            // Las almas pagadas vuelan del contador al nodo.
            int motes = repeat ? 2 : keystone ? 16 : 7;
            for (int i = 0; i < motes; i++)
            {
                _soulMotes.Add(new SoulMote
                {
                    Target = node,
                    Born = now + i * (keystone ? 0.03f : 0.04f),
                    Duration = Random.Range(0.36f, 0.56f),
                    Bend = Random.Range(-170f, 170f),
                    Size = Random.Range(20f, 30f),
                });
            }

            _lastPurchase = now;
        }

        /// <summary>Un nodo nuevo acaba de aparecer: onda y chispas.</summary>
        private void Revealed(Node node, float now)
        {
            float radius = (node.Vis == Visibility.Hinted ? HintSize : node.Size) / UnitPixels;
            AddWave(node.Position, 0.4f * radius, 2.6f * radius, 0.55f, node.Vis == Visibility.Hinted ? BoneDim : node.Accent, 1f, TreeSprite.Ring);
            if (node.Vis >= Visibility.Revealed)
            {
                Burst(node.Position, radius, 0, 8, node.Accent);
            }
        }

        private void AddWave(Vector2 position, float from, float to, float duration, Color color, float additive, TreeSprite sprite)
        {
            _waves.Add(new Wave
            {
                Position = position,
                Born = Time.unscaledTime,
                Duration = duration,
                From = from,
                To = to,
                Color = color,
                Additive = additive,
                Sprite = sprite,
            });
        }

        /// <summary>Esquirlas de hueso que saltan y caen, y chispas del color de la rama.</summary>
        private void Burst(Vector2 center, float radius, int shards, int sparks, Color accent)
        {
            for (int i = 0; i < shards && _particles.Count < MaxParticles; i++)
            {
                Vector2 direction = Random.insideUnitCircle.normalized;
                _particles.Add(new Particle
                {
                    Position = center + direction * radius * 0.35f,
                    Velocity = direction * Random.Range(1.6f, 4.2f) + Vector2.up * 1.2f,
                    Life = Random.Range(0.45f, 0.85f),
                    Size = Random.Range(6f, 12f),
                    Gravity = 7f,
                    Drag = 2.2f,
                    Color = Color.Lerp(Bone, Color.white, Random.value * 0.3f),
                    Sprite = TreeSprite.Droplet,
                    Stretch = true,
                });
            }

            for (int i = 0; i < sparks && _particles.Count < MaxParticles; i++)
            {
                Vector2 direction = Random.insideUnitCircle.normalized;
                _particles.Add(new Particle
                {
                    Position = center + direction * radius * 0.3f,
                    Velocity = direction * Random.Range(0.8f, 3.4f),
                    Life = Random.Range(0.35f, 0.8f),
                    Size = Random.Range(9f, 20f),
                    Gravity = -0.6f,
                    Drag = 3f,
                    Spin = Random.Range(-260f, 260f),
                    Angle = Random.value * 90f,
                    Color = Color.Lerp(accent, Color.white, 0.35f),
                    Sprite = TreeSprite.Spark,
                    Additive = 1f,
                });
            }
        }

        // ------------------------------------------------------------ Vista

        /// <summary>Escala de la interfaz: 1 a 1080 de alto; en ventanas pequeñas no baja tanto, para que se lea.</summary>
        private static float UiScale => Mathf.Clamp(Screen.height / 1080f, 0.66f, 2.5f);

        private float Scale => UnitPixels * _ui * _zoom * OpenZoom;

        private float OpenZoom => Mathf.Lerp(0.92f, 1f, Smooth(Mathf.Clamp01((Time.unscaledTime - _openedAt) / 0.35f)));

        private Vector2 ScreenCenter => new Vector2(0.5f * Screen.width, 0.5f * Screen.height + 18f * _ui);

        private Vector2 ToScreen(Vector2 tree) =>
            ScreenCenter + new Vector2((tree.x - _pan.x) * Scale, -(tree.y - _pan.y) * Scale) + _shakeOffset;

        private Vector2 ToTree(Vector2 screen) =>
            _pan + new Vector2((screen.x - ScreenCenter.x) / Scale, -(screen.y - ScreenCenter.y) / Scale);

        private float NodePixels(Node node, Visibility shown) =>
            (shown == Visibility.Hinted ? HintSize : node.Size) * _ui * _zoom * OpenZoom;

        /// <summary>Dónde está la calavera y lo que mide, en píxeles: de ella sale la del menú de prestigio.</summary>
        internal Vector2 SkullCenter => ToScreen(Vector2.zero);

        internal float SkullSize => RootSize * _ui * _zoom * OpenZoom;

        private Vector2 CloseButtonCenter() => new Vector2(Screen.width - 44f * _ui, 44f * _ui);

        /// <summary>Botón de idioma, a la izquierda del de cerrar.</summary>
        private Vector2 LanguageButtonCenter() => new Vector2(Screen.width - 100f * _ui, 44f * _ui);

        private void ToggleLanguage()
        {
            Loc.Toggle();
            _audio?.Hover();
        }

        /// <summary>Del árbol al prestigio y al revés.</summary>
        internal void ToggleTab()
        {
            if (PrestigeMenu.TabOpen)
            {
                PrestigeMenu.CloseTab();
                _audio?.Hover();
            }
            else
            {
                PrestigeMenu.OpenTab(_audio);
            }
        }

        private Node PickNode(Vector2 pointer, float now)
        {
            Node best = null;
            float bestDistance = float.MaxValue;
            foreach (Node node in _nodes)
            {
                Visibility shown = node.Shown(now);
                if (shown == Visibility.Hidden)
                {
                    continue;
                }

                float radius = NodePixels(node, shown) * (node.IsRoot ? 0.5f : node.Keystone ? 0.62f : 0.6f);
                float distance = (ToScreen(node.Position) - pointer).magnitude;
                if (distance < radius && distance < bestDistance)
                {
                    best = node;
                    bestDistance = distance;
                }
            }

            return best;
        }

        /// <summary>
        /// Encuadra todo lo que se ve, al instante o con un deslizamiento suave. En vertical se centra en el
        /// árbol; en horizontal, a medio camino entre el árbol y la calavera (que no se vaya a un lado).
        /// Con <paramref name="onlyIfNeeded"/> la cámara no se mueve si ya cabe todo.
        /// </summary>
        public void FitView(bool instant, bool onlyIfNeeded = false)
        {
            if (!EnsureBuilt())
            {
                return;
            }

            _ui = UiScale;
            Vector2 min = new Vector2(-0.7f, -0.7f), max = new Vector2(0.7f, 0.7f);
            foreach (Node node in _nodes)
            {
                if (node.Vis > Visibility.Hidden)
                {
                    min = Vector2.Min(min, node.Position);
                    max = Vector2.Max(max, node.Position);
                }
            }

            min -= new Vector2(0.55f, 0.5f);
            max += new Vector2(0.55f, 0.5f);
            Vector2 room = new Vector2(Screen.width - 80f * _ui, Screen.height - 165f * _ui);
            if (onlyIfNeeded)
            {
                Vector2 pan = _panTarget ?? _pan;
                float scale = UnitPixels * _ui * _zoomTarget;
                if (Mathf.Max(max.x - pan.x, pan.x - min.x) * scale <= 0.5f * room.x + 2f
                    && Mathf.Max(max.y - pan.y, pan.y - min.y) * scale <= 0.5f * room.y + 2f)
                {
                    return;
                }
            }

            Vector2 center = new Vector2(0.25f * (min.x + max.x), 0.5f * (min.y + max.y));
            float halfWidth = Mathf.Max(center.x - min.x, max.x - center.x);
            float halfHeight = 0.5f * (max.y - min.y);
            float zoom = Mathf.Clamp(Mathf.Min(room.x / (2f * halfWidth * UnitPixels * _ui),
                room.y / (2f * halfHeight * UnitPixels * _ui)), 0.5f, 1.45f);
            _viewTouched = false;
            if (instant)
            {
                _zoom = _zoomTarget = zoom;
                _pan = center;
                _panTarget = null;
                _panVelocity = Vector2.zero;
            }
            else
            {
                _zoomTarget = zoom;
                _zoomPivot = ScreenCenter;
                _panTarget = center;
                _panVelocity = Vector2.zero;
            }
        }

        // ------------------------------------------------------------ Depuración (capturas)

        public bool DebugHover(string id)
        {
            float now = Time.unscaledTime;
            if (id == "none")
            {
                _debugPointer = new Vector2(-9999f, -9999f);
                return true;
            }

            Node node = id == "root" ? _root : _byId.TryGetValue(id, out Node found) ? found : null;
            if (node == null || node.Shown(now) == Visibility.Hidden)
            {
                return false;
            }

            _debugPointer = ToScreen(node.Position);
            return true;
        }

        public bool DebugBuy(string id)
        {
            return EnsureBuilt() && _byId.TryGetValue(id, out Node node) && TryPurchase(node, false);
        }

        public void DebugPointer(Vector2 guiPosition)
        {
            _debugPointer = guiPosition;
        }

        public void DebugView(Vector2 pan, float zoom)
        {
            _pan = pan;
            _zoom = _zoomTarget = Mathf.Clamp(zoom, MinZoom, MaxZoom);
            _panTarget = null;
            _panVelocity = Vector2.zero;
            _viewInitialized = true;
            _viewTouched = true;
        }

        // ------------------------------------------------------------ Dibujo

        private static readonly GUIContent MeasuredContent = new GUIContent();

        /// <summary>Un GUIContent reutilizado para medir texto (CalcSize/CalcHeight lo leen en el acto): sin basura por frame.</summary>
        private static GUIContent Measured(string text)
        {
            MeasuredContent.text = text;
            return MeasuredContent;
        }

        private void OnGUI()
        {
            GUI.depth = -10; // Por encima del HUD y del punto de mira.
            if (Event.current.type != EventType.Repaint || _batch == null || !_batch.Ready)
            {
                return;
            }

            if (_openAmount <= 0f)
            {
                Rehearse();
            }
            else if (EnsureBuilt())
            {
                Paint(Smooth(_openAmount));
            }
        }

        /// <summary>El menú entero, con esa opacidad.</summary>
        private void Paint(float shown)
        {
            EnsureStyles();
            float now = Time.unscaledTime;
            float alpha = shown * (1f - PrestigeMenu.TabAmount); // En la pestaña de prestigio solo queda el fondo: el dial sale de esta misma calavera.
            _badges.Clear();
            _hints.Clear();

            _batch.Begin();
            DrawBackground(now, shown, alpha);
            if (alpha <= 0f)
            {
                _batch.End();
                return;
            }

            DrawEdges(now, alpha);
            bool away = PrestigeMenu.TabAmount > 0f; // La calavera la lleva él.
            foreach (Node node in _nodes)
            {
                if (!away || !node.IsRoot)
                {
                    DrawNode(node, now, alpha);
                }
            }

            DrawEffects(now, alpha);
            DrawHeaderShapes(now, alpha);
            DrawBadgeShapes();
            _batch.End();

            DrawLabels(now, alpha);
            DrawTooltip(now, alpha);

            if (_screenFlash > 0f)
            {
                _batch.Begin();
                _batch.Fill(new Rect(0f, 0f, Screen.width, Screen.height), new Color(1f, 0.92f, 0.8f, 0.22f * _screenFlash), 1f);
                _batch.End();
            }
        }

        private void DrawBackground(float now, float alpha, float rings)
        {
            var screen = new Rect(0f, 0f, Screen.width, Screen.height);
            _batch.Fill(screen, new Color(Backdrop.r, Backdrop.g, Backdrop.b, 0.72f * alpha));

            // Humo oscuro que se mueve muy despacio.
            float height = Screen.height;
            for (int i = 0; i < 7; i++)
            {
                float t = now * (0.012f + 0.004f * i) + i * 1.7f;
                var center = new Vector2(
                    Screen.width * (0.5f + 0.55f * Mathf.Sin(t + i)),
                    height * (0.5f + 0.45f * Mathf.Cos(t * 0.8f + i * 2.1f)));
                _batch.Sprite(i % 2 == 0 ? TreeSprite.Smoke : TreeSprite.Smoke2, center, height * (0.7f + 0.12f * i),
                    new Color(0f, 0f, 0f, 0.42f * alpha), 0f, now * (i % 2 == 0 ? 2f : -1.5f) + i * 40f);
            }

            _batch.Sprite(TreeAtlas.Uv(TreeSprite.Vignette), screen.center, screen.size * 1.05f, 0f, new Color(0f, 0f, 0f, 0.85f * alpha));

            // Anillos de un círculo ritual alrededor de la calavera.
            Vector2 root = ToScreen(Vector2.zero);
            float[] radii = { 1.55f, 2.6f, 3.65f, 4.7f };
            for (int i = 0; i < radii.Length; i++)
            {
                float radius = radii[i] * Scale;
                _batch.Circle(root, radius, 1.2f * _ui, new Color(Bone.r, Bone.g, Bone.b, (i == 3 ? 0.075f : 0.05f) * rings),
                    i == 3 ? 180 : 140, i % 2 == 0 ? 0.55f : 1f, now * (i % 2 == 0 ? 1.5f : -1f));
            }

            float outer = 4.7f * Scale;
            for (int i = 0; i < 72; i++)
            {
                float angle = (i * 5f + now * 1.5f) * Mathf.Deg2Rad;
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                float length = (i % 6 == 0 ? 16f : 7f) * _ui;
                _batch.Line(root + direction * (outer + 3f * _ui), root + direction * (outer + 3f * _ui + length), 1.3f * _ui,
                    new Color(Bone.r, Bone.g, Bone.b, (i % 6 == 0 ? 0.11f : 0.06f) * rings));
            }

            // Ceniza que flota.
            foreach (Mote mote in _motes)
            {
                var position = new Vector2(mote.Position.x * Screen.width, mote.Position.y * Screen.height);
                _batch.Sprite(TreeSprite.Dot, position, mote.Size * _ui * 2.4f, new Color(Bone.r, Bone.g, Bone.b, mote.Alpha * alpha));
            }
        }

        private void DrawEdges(float now, float alpha)
        {
            float width = Mathf.Max(0.75f, _zoom) * _ui;
            foreach (Edge edge in _edges)
            {
                Visibility from = edge.From.Shown(now);
                Visibility to = edge.To.Shown(now);
                if (from == Visibility.Hidden || to == Visibility.Hidden)
                {
                    continue;
                }

                float appear = Mathf.Min(Appear(edge.From, now), Appear(edge.To, now));
                if (appear <= 0f)
                {
                    continue;
                }

                Vector2 a = ToScreen(edge.From.Position);
                Vector2 b = ToScreen(edge.To.Position);
                Vector2 direction = b - a;
                float length = direction.magnitude;
                float trimA = NodePixels(edge.From, from) * 0.45f;
                float trimB = NodePixels(edge.To, to) * 0.45f;
                if (length <= trimA + trimB + 2f)
                {
                    continue;
                }

                direction /= length;
                a += direction * trimA;
                b -= direction * trimB;
                float edgeAlpha = alpha * appear;
                Color accent = edge.To.Accent;

                if (to == Visibility.Hinted)
                {
                    float spacing = 11f * width;
                    int count = Mathf.Max(1, Mathf.FloorToInt((b - a).magnitude / spacing));
                    for (int i = 0; i < count; i++)
                    {
                        Vector2 point = Vector2.Lerp(a, b, (i + 0.5f) / count);
                        _batch.Sprite(TreeSprite.Dot, point, 5.2f * width, new Color(Bone.r, Bone.g, Bone.b, 0.42f * edgeAlpha));
                    }
                }
                else if (from == Visibility.Owned && to == Visibility.Owned)
                {
                    _batch.Line(a, b, 14f * width, new Color(accent.r, accent.g, accent.b, 0.1f * edgeAlpha), 1f);
                    _batch.Line(a, b, 3.6f * width, new Color(Bone.r, Bone.g, Bone.b, 0.88f * edgeAlpha));
                    // Un pulso lento recorre las venas compradas.
                    float t = Mathf.Repeat(now * 0.32f + edge.Phase, 1f);
                    _batch.Sprite(TreeSprite.Glow, Vector2.Lerp(a, b, t), 22f * width,
                        new Color(accent.r, accent.g, accent.b, 0.5f * Mathf.Sin(t * Mathf.PI) * edgeAlpha), 1f);
                }
                else if (from == Visibility.Owned)
                {
                    _batch.Line(a, b, 2.6f * width, new Color(Bone.r, Bone.g, Bone.b, 0.42f * edgeAlpha));
                }
                else
                {
                    _batch.Line(a, b, 2f * width, new Color(Bone.r, Bone.g, Bone.b, 0.17f * edgeAlpha));
                }

                // Las uniones de la mejora bajo el ratón se iluminan: se ve de dónde viene y qué abre.
                float hoverLink = Mathf.Max(edge.From.Hover, edge.To.Hover);
                if (hoverLink > 0.01f)
                {
                    _batch.Line(a, b, 8f * width, new Color(accent.r, accent.g, accent.b, 0.3f * hoverLink * edgeAlpha), 1f);
                    _batch.Line(a, b, 2.2f * width, new Color(1f, 1f, 1f, 0.35f * hoverLink * edgeAlpha), 1f);
                }

                // La tinta de una compra corre hacia los hijos.
                float flow = (now - edge.FlowStart) / FlowDuration;
                if (flow >= 0f && flow < 1.5f)
                {
                    float head = EaseOut(Mathf.Clamp01(flow));
                    Vector2 point = Vector2.Lerp(a, b, head);
                    float fade = flow < 1f ? 1f : 1f - (flow - 1f) / 0.5f;
                    _batch.Line(a, point, 6f * width, new Color(accent.r, accent.g, accent.b, 0.55f * fade * alpha), 1f);
                    if (flow < 1f)
                    {
                        _batch.Sprite(TreeSprite.Glow, point, 34f * width, new Color(accent.r, accent.g, accent.b, 0.9f * alpha), 1f);
                        _batch.Sprite(TreeSprite.Dot, point, 12f * width, new Color(1f, 1f, 1f, alpha), 1f);
                    }
                }

                // Nivel que hace falta de la anterior para comprar esta.
                if (to >= Visibility.Revealed && !edge.From.IsRoot && edge.MinLevel > 1 && edge.From.Level < edge.MinLevel)
                {
                    _badges.Add(new Badge
                    {
                        Center = Vector2.Lerp(a, b, 0.5f),
                        Text = UpgradeText.Roman(edge.MinLevel),
                        TextColor = new Color(Bone.r, Bone.g, Bone.b, 0.75f),
                        Fill = new Color(0.07f, 0.06f, 0.06f, 0.92f),
                        Alpha = edgeAlpha,
                    });
                }
            }
        }

        /// <summary>0..1: entrada escalonada al abrir y estallido al descubrirse.</summary>
        private float Appear(Node node, float now)
        {
            float open = Mathf.Clamp01((now - _openedAt - node.Depth * 0.035f) / 0.3f);
            float reveal = node.IsReveal && node.RevealAt > 0f ? Mathf.Clamp01((now - node.RevealAt) / 0.45f) : 1f;
            return Mathf.Min(open, reveal);
        }

        private void DrawNode(Node node, float now, float alpha)
        {
            Visibility shown = node.Shown(now);
            if (shown == Visibility.Hidden)
            {
                return;
            }

            float appear = Appear(node, now);
            if (appear <= 0f)
            {
                return;
            }

            float a = alpha * Mathf.Clamp01(appear * 1.6f);
            float shake = now - node.ShakeTime;
            Vector2 center = ToScreen(node.Position);
            if (shake < 0.4f)
            {
                center.x += Mathf.Sin(shake * 58f) * 7f * _ui * (1f - shake / 0.4f);
            }

            bool pressed = node == _press && !_dragging;
            float scale = Mathf.LerpUnclamped(0.35f, 1f, EaseOutBack(appear)) * (1f + 0.09f * node.Hover + node.Pop) * (pressed ? 0.93f : 1f);
            float size = NodePixels(node, shown) * scale;

            if (shown == Visibility.Hinted)
            {
                _batch.Sprite(TreeSprite.Glow, center, size * 2.2f, new Color(0f, 0f, 0f, 0.55f * a));
                _batch.Sprite(TreeSprite.Medallion, center, size, new Color(0.12f, 0.11f, 0.11f, a));
                _batch.Sprite(TreeSprite.MedallionBorder, center, size, new Color(Bone.r, Bone.g, Bone.b, (0.34f + 0.3f * node.Hover) * a));
                _hints.Add((center, size, a));
                DrawHoverRing(node, center, size * 1.7f, a, now);
                return;
            }

            if (node.IsRoot)
            {
                DrawRoot(center, size, a, now);
                DrawHoverRing(node, center, size * 1.22f, a, now);
                return;
            }

            bool owned = node.Level > 0;
            bool maxed = node.Availability == UpgradeAvailability.Maxed;
            bool fullGame = node.Availability == UpgradeAvailability.FullGame;
            bool locked = node.Availability == UpgradeAvailability.Locked || (fullGame && !owned);
            bool affordable = node.Availability == UpgradeAvailability.Available;
            TreeSprite face = node.Keystone ? TreeSprite.DiamondFace : TreeSprite.TileFace;
            TreeSprite border = node.Keystone ? TreeSprite.DiamondBorder : TreeSprite.TileBorder;

            _batch.Sprite(TreeSprite.Glow, center + new Vector2(0f, 0.08f * size), size * 1.65f, new Color(0f, 0f, 0f, 0.62f * a));
            if (node.Flash > 0f)
            {
                // Al comprar, la ficha estalla en luz del color de su rama por detrás.
                Color burst = Color.Lerp(node.Accent, Color.white, 0.25f);
                _batch.Sprite(TreeSprite.Glow, center, size * (2.2f + 1.4f * (1f - node.Flash)),
                    new Color(burst.r, burst.g, burst.b, 0.65f * node.Flash * a), 1f);
            }

            if (affordable)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(now * 3.1f + node.Phase);
                _batch.Sprite(TreeSprite.Glow, center, size * (2.3f + 0.2f * pulse),
                    new Color(node.Accent.r, node.Accent.g, node.Accent.b, (0.16f + 0.14f * pulse) * a), 1f);
            }
            else if (maxed)
            {
                _batch.Sprite(TreeSprite.Glow, center, size * 2.1f, new Color(Violet.r, Violet.g, Violet.b, 0.15f * a), 1f);
            }

            if (node.Keystone)
            {
                Color frame = owned ? Violet : Bone;
                _batch.Sprite(TreeSprite.DiamondBorder, center, size * 1.24f, new Color(frame.r, frame.g, frame.b, (owned ? 0.85f : 0.32f) * a));
            }

            Color faceColor = locked ? LockedFace : affordable ? Bone : maxed ? BoneWarm : owned ? Color.Lerp(BoneDim, Bone, 0.6f) : BoneDim;
            faceColor = Color.Lerp(faceColor, Color.white, 0.08f * node.Hover);
            faceColor.a = a;
            _batch.Sprite(face, center, size, faceColor);
            if (node.Flash > 0f)
            {
                // Al comprar, un brillo apenas sobre el hueso (encima ya es claro: sumar luz lo quema a blanco).
                _batch.Sprite(face, center, size, new Color(node.Accent.r, node.Accent.g, node.Accent.b, 0.22f * node.Flash * a), 1f);
            }

            Color borderColor = maxed ? Violet : locked ? new Color(0.46f, 0.42f, 0.37f, 0.7f) : new Color(0.13f, 0.1f, 0.09f);
            borderColor.a *= a;
            _batch.Sprite(border, center, size, borderColor);

            Color glyphColor = locked ? new Color(Bone.r, Bone.g, Bone.b, 0.32f * a) : new Color(Ink.r, Ink.g, Ink.b, 0.93f * a);
            _batch.Glyph(node.Upgrade.Glyph, center, size * (node.Keystone ? 0.5f : 0.6f), glyphColor);

            if (locked || fullGame)
            {
                Vector2 corner = center + new Vector2(0.36f, -0.36f) * size;
                _batch.Sprite(TreeSprite.Medallion, corner, size * 0.36f, new Color(0.1f, 0.09f, 0.09f, a));
                _batch.Glyph(UpgradeGlyph.Lock, corner, size * 0.24f, new Color(Bone.r, Bone.g, Bone.b, 0.8f * a));
            }

            if (owned && node.Upgrade.MaxLevel != 1)
            {
                _badges.Add(new Badge
                {
                    Center = center + new Vector2(0f, size * (node.Keystone ? 0.62f : 0.52f)),
                    Text = UpgradeText.Roman(node.Level),
                    TextColor = maxed ? Violet : Bone,
                    Fill = new Color(0.08f, 0.065f, 0.065f, 0.95f),
                    Alpha = a,
                });
            }

            DrawHoverRing(node, center, size * (node.Keystone ? 1.5f : 1.42f), a, now);
        }

        private void DrawHoverRing(Node node, Vector2 center, float size, float alpha, float now)
        {
            if (node.Hover <= 0.01f)
            {
                return;
            }

            float grow = Mathf.Lerp(1.25f, 1f, EaseOut(node.Hover));
            _batch.Sprite(TreeAtlas.Uv(TreeSprite.SelectRing), center, Vector2.one * size * grow, now * 22f,
                new Color(1f, 1f, 1f, 0.9f * node.Hover * alpha));
        }

        private void DrawRoot(Vector2 center, float size, float alpha, float now)
        {
            float breathe = 0.5f + 0.5f * Mathf.Sin(now * 1.3f);
            _batch.Sprite(TreeSprite.Glow, center, size * (2.6f + 0.2f * breathe + 0.6f * _rootFlare),
                new Color(Crimson.r, Crimson.g, Crimson.b, (0.09f + 0.05f * breathe + 0.25f * _rootFlare) * alpha), 1f);
            _batch.Sprite(TreeSprite.Glow, center + new Vector2(0f, 0.06f * size), size * 1.7f, new Color(0f, 0f, 0f, 0.75f * alpha));
            _batch.Sprite(TreeAtlas.Uv(TreeSprite.RuneRing), center, Vector2.one * size * 1.62f, now * 4f, new Color(Bone.r, Bone.g, Bone.b, 0.34f * alpha));
            _batch.Sprite(TreeAtlas.Uv(TreeSprite.RuneRing), center, Vector2.one * size * 1.34f, -now * 6.5f, new Color(Bone.r, Bone.g, Bone.b, 0.16f * alpha));
            _batch.Sprite(TreeSprite.Medallion, center, size, new Color(0.14f, 0.13f, 0.13f, alpha));
            _batch.Sprite(TreeSprite.MedallionBorder, center, size, new Color(Bone.r, Bone.g, Bone.b, 0.92f * alpha));

            float glyph = size * 0.64f;
            Vector2 skull = center + new Vector2(0f, -0.015f * size);
            _batch.Glyph(UpgradeGlyph.Skull, skull, glyph, new Color(Bone.r, Bone.g, Bone.b, 0.97f * alpha));

            // Los ojos arden.
            float eyes = Mathf.Clamp01(0.42f + 0.22f * Mathf.Sin(now * 1.7f) + 0.6f * _rootFlare);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 eye = skull + new Vector2(side * 0.25f, -0.02f) * (0.5f * glyph);
                _batch.Sprite(TreeSprite.Glow, eye, glyph * (0.34f + 0.2f * _rootFlare), new Color(Ember.r, Ember.g, Ember.b, eyes * alpha), 1f);
                _batch.Sprite(TreeSprite.Dot, eye, glyph * 0.11f, new Color(1f, 0.75f, 0.45f, eyes * alpha), 1f);
            }
        }

        /// <summary>Almas en vuelo: curva del contador al nodo, acelerando, con una estela corta.</summary>
        private void DrawSoulMotes(float now, float alpha)
        {
            Vector2 from = SoulCounterCenter;
            foreach (SoulMote mote in _soulMotes)
            {
                float t = (now - mote.Born) / mote.Duration;
                if (t <= 0f)
                {
                    continue;
                }

                Vector2 to = ToScreen(mote.Target.Position);
                Vector2 across = to - from;
                Vector2 side = new Vector2(-across.y, across.x).normalized;
                Vector2 control = 0.5f * (from + to) + side * (mote.Bend * _ui);
                float size = mote.Size * _ui;
                for (int trail = 3; trail >= 0; trail--)
                {
                    float e = Mathf.Clamp01(t - 0.05f * trail);
                    e = e * e * (3f - 2f * e);
                    float u = 1f - e;
                    Vector2 position = u * u * from + 2f * u * e * control + e * e * to;
                    float fade = (1f - 0.24f * trail) * alpha * Mathf.Clamp01(t * 6f);
                    if (trail == 0)
                    {
                        _batch.Sprite(TreeSprite.Glow, position, size * 2.6f, new Color(0f, 0f, 0f, 0.55f * fade));
                        _batch.Sprite(TreeSprite.Glow, position, size * 2.2f,
                            new Color(mote.Target.Accent.r, mote.Target.Accent.g, mote.Target.Accent.b, 0.6f * fade), 1f);
                        _batch.Glyph(UpgradeGlyph.Soul, position, size, new Color(Bone.r, Bone.g, Bone.b, fade));
                    }
                    else
                    {
                        _batch.Sprite(TreeSprite.Dot, position, size * (0.55f - 0.1f * trail),
                            new Color(Bone.r, Bone.g, Bone.b, 0.5f * fade), 0.5f);
                    }
                }
            }
        }

        private Vector2 SoulCounterCenter => new Vector2(42f, 50f) * _ui;

        private void DrawEffects(float now, float alpha)
        {
            float pixels = Scale;
            foreach (Wave wave in _waves)
            {
                float t = Mathf.Clamp01((now - wave.Born) / wave.Duration);
                if (t <= 0f)
                {
                    continue;
                }

                float size = 2f * Mathf.Lerp(wave.From, wave.To, EaseOut(t)) * pixels;
                Color color = wave.Color;
                color.a *= (1f - t) * (1f - t) * alpha;
                _batch.Sprite(wave.Sprite, ToScreen(wave.Position), size, color, wave.Additive);
            }

            DrawSoulMotes(now, alpha);

            float particleScale = _ui * Mathf.Max(0.6f, _zoom);
            foreach (Particle particle in _particles)
            {
                float life = particle.Age / particle.Life;
                Color color = particle.Color;
                color.a *= (1f - life * life) * alpha;
                Vector2 position = ToScreen(particle.Position);
                float size = particle.Size * particleScale * (particle.Stretch ? 1f : 1f - 0.4f * life);
                if (particle.Stretch)
                {
                    Vector2 velocity = new Vector2(particle.Velocity.x, -particle.Velocity.y);
                    float speed = velocity.magnitude;
                    _batch.Stretched(particle.Sprite, position, velocity, size * (1f + 0.08f * speed), size * 0.55f, color, particle.Additive);
                }
                else
                {
                    _batch.Sprite(particle.Sprite, position, size, color, particle.Additive, particle.Angle);
                }
            }
        }

        private void DrawHeaderShapes(float now, float alpha)
        {
            // Icono de alma junto al contador.
            Color soul = Color.Lerp(Bone, Crimson, _spendFlash);
            _batch.Sprite(TreeSprite.Glow, new Vector2(42f, 50f) * _ui, 70f * _ui, new Color(soul.r, soul.g, soul.b, 0.12f * alpha), 1f);
            _batch.Glyph(UpgradeGlyph.Soul, new Vector2(42f, 50f) * _ui, 40f * _ui, new Color(soul.r, soul.g, soul.b, alpha));

            // Con pestañas, el título del árbol es la primera.
            if (PrestigeMenu.TabUnlocked)
            {
                DrawCornerButtons(alpha);
                return;
            }

            // Adorno bajo el título.
            float middle = 0.5f * Screen.width;
            float y = 56f * _ui;
            Color line = new Color(Bone.r, Bone.g, Bone.b, 0.4f * alpha);
            _batch.Line(new Vector2(middle - 150f * _ui, y), new Vector2(middle - 12f * _ui, y), 1.4f * _ui, line);
            _batch.Line(new Vector2(middle + 12f * _ui, y), new Vector2(middle + 150f * _ui, y), 1.4f * _ui, line);
            _batch.Sprite(TreeSprite.DiamondFace, new Vector2(middle, y), 13f * _ui, new Color(Bone.r, Bone.g, Bone.b, 0.75f * alpha));

            DrawCornerButtons(alpha);
        }

        private void DrawCornerButtons(float alpha)
        {
            // Botón de cerrar.
            Vector2 close = CloseButtonCenter();
            float hover = _closeHoverAmount;
            _batch.Sprite(TreeSprite.Medallion, close, 40f * _ui, new Color(0.11f, 0.1f, 0.1f, 0.95f * alpha));
            _batch.Sprite(TreeSprite.MedallionBorder, close, 40f * _ui, new Color(Bone.r, Bone.g, Bone.b, (0.45f + 0.5f * hover) * alpha));
            _batch.Glyph(UpgradeGlyph.Close, close, 18f * _ui, new Color(Bone.r, Bone.g, Bone.b, (0.75f + 0.25f * hover) * alpha), 0f, 90f * EaseOut(hover));

            // Botón de idioma: el texto (ES / EN) se pone en DrawHeader.
            Vector2 language = LanguageButtonCenter();
            float languageHover = _languageHoverAmount;
            _batch.Sprite(TreeSprite.Medallion, language, 40f * _ui, new Color(0.11f, 0.1f, 0.1f, 0.95f * alpha));
            _batch.Sprite(TreeSprite.MedallionBorder, language, 40f * _ui, new Color(Bone.r, Bone.g, Bone.b, (0.45f + 0.5f * languageHover) * alpha));
        }

        private void DrawBadgeShapes()
        {
            for (int i = 0; i < _badges.Count; i++)
            {
                Badge badge = _badges[i];
                float width = Fit(_badgeStyle, badge.Text).CalcSize(Measured(badge.Text)).x + 12f * _ui;
                float height = 17f * _ui;
                var rect = new Rect(badge.Center.x - 0.5f * width, badge.Center.y - 0.5f * height, width, height);
                Color fill = badge.Fill;
                fill.a *= badge.Alpha;
                _batch.NineSlice(TreeSprite.Badge, rect, 40f, 0.5f * height, fill);
                Color edge = badge.TextColor;
                edge.a *= 0.35f * badge.Alpha;
                _batch.Line(new Vector2(rect.xMin + 0.5f * height, rect.yMax), new Vector2(rect.xMax - 0.5f * height, rect.yMax), 1f * _ui, edge);
            }
        }

        private void DrawLabels(float now, float alpha)
        {
            foreach (Badge badge in _badges)
            {
                Color color = badge.TextColor;
                color.a *= badge.Alpha;
                var rect = new Rect(badge.Center.x - 40f * _ui, badge.Center.y - 10f * _ui, 80f * _ui, 20f * _ui);
                Label(rect, badge.Text, _badgeStyle, color, 0f);
            }

            foreach ((Vector2 center, float size, float hintAlpha) in _hints)
            {
                var rect = new Rect(center.x - size, center.y - size, 2f * size, 2f * size);
                Label(rect, "?", _hintStyle, new Color(Bone.r, Bone.g, Bone.b, 0.6f * hintAlpha), 0f);
            }

            foreach (Floater floater in _floaters)
            {
                float t = Mathf.Clamp01((now - floater.Born) / 1.3f);
                if (now < floater.Born)
                {
                    continue;
                }

                Vector2 position = ToScreen(floater.Position) - new Vector2(0f, 46f * _ui * EaseOut(t));
                position.y = Mathf.Max(position.y, 96f * _ui); // Que no se meta en la cabecera.
                Color color = floater.Color;
                color.a = (1f - t * t) * alpha;
                float grow = 1f + 0.25f * (1f - EaseOut(Mathf.Clamp01(t * 4f)));
                Matrix4x4 previous = GUI.matrix;
                GUIUtility.ScaleAroundPivot(new Vector2(grow, grow), position);
                Label(new Rect(position.x - 120f * _ui, position.y - 16f * _ui, 240f * _ui, 32f * _ui), floater.Text, _floaterStyle, color, 1f);
                GUI.matrix = previous;
            }

            // Cabecera.
            double souls = _shownSouls;
            Color soulsColor = Color.Lerp(Bone, Crimson, _spendFlash);
            soulsColor.a = alpha;
            Label(new Rect(70f * _ui, 22f * _ui, 500f * _ui, 44f * _ui), GameHud.FormatAmount(souls), _soulsStyle, soulsColor, 1f);
            string rate = _rate > 0.05f ? Loc.F($"almas  ·  +{UpgradeText.Number(_rate)} por segundo", $"souls  ·  +{UpgradeText.Number(_rate)} per second") : Loc.T("almas", "souls");
            Label(new Rect(72f * _ui, 62f * _ui, 500f * _ui, 22f * _ui), rate, _rateStyle, new Color(Bone.r, Bone.g, Bone.b, 0.6f * alpha), 1f);

            if (PrestigeMenu.TabUnlocked)
            {
                PrestigeMenu.DrawTabs(0, _tabHoverAmount, alpha);
            }
            else
            {
                Label(new Rect(0f, 20f * _ui, Screen.width, 30f * _ui), GameFonts.Title(Loc.T("EL ÁRBOL DE LA MUERTE", "THE TREE OF DEATH")), _titleStyle,
                    new Color(Bone.r, Bone.g, Bone.b, 0.85f * alpha), 1f);
            }

            int owned = 0, total = 0, keystones = 0, keystonesOwned = 0;
            foreach (Node node in _nodes)
            {
                if (node.IsRoot)
                {
                    continue;
                }

                total++;
                owned += node.Level > 0 ? 1 : 0;
                if (node.Keystone)
                {
                    keystones++;
                    keystonesOwned += node.Level > 0 ? 1 : 0;
                }
            }

            Color dim = new Color(Bone.r, Bone.g, Bone.b, 0.5f * alpha);
            _footerStyle.alignment = TextAnchor.LowerLeft;
            Label(new Rect(24f * _ui, Screen.height - 40f * _ui, 600f * _ui, 24f * _ui),
                Loc.F($"Mejoras {owned} / {total}    ·    Piedras angulares {keystonesOwned} / {keystones}", $"Upgrades {owned} / {total}    ·    Keystones {keystonesOwned} / {keystones}"), _footerStyle, dim, 1f);
            _footerStyle.alignment = TextAnchor.LowerRight;
            if (Laboratorio.Active)
            {
                Label(new Rect(Screen.width - 1024f * _ui, Screen.height - 62f * _ui, 1000f * _ui, 24f * _ui),
                    Loc.T("Laboratorio   ·   Clic derecho: bajar un nivel   ·   Mayús + clic derecho: quitarla",
                          "Lab   ·   Right click: one level down   ·   Shift + right click: remove"),
                    _footerStyle, new Color(0.68f, 0.54f, 1f, 0.8f * alpha), 1f);
            }

            Label(new Rect(Screen.width - 1024f * _ui, Screen.height - 40f * _ui, 1000f * _ui, 24f * _ui),
                Controls.PadActive
                    ? Loc.F($"{Controls.Accept}: mejorar   ·   Mantén pulsado: varias   ·   Palanca der.: moverte   ·   {Controls.Zoom}: acercar   ·   {Controls.Center}: centrar   ·   {Controls.Return}: cerrar",
                            $"{Controls.Accept}: upgrade   ·   Hold: several   ·   Right stick: move   ·   {Controls.Zoom}: zoom   ·   {Controls.Center}: centre   ·   {Controls.Return}: close")
                    : Loc.F($"Clic: mejorar   ·   Mantén pulsado: varias   ·   Arrastra: moverte   ·   Rueda: acercar   ·   C: centrar   ·   L: {Loc.NextLanguageName}   ·   Tab: cerrar",
                            $"Click: upgrade   ·   Hold: several   ·   Drag: move   ·   Wheel: zoom   ·   C: centre   ·   L: {Loc.NextLanguageName}   ·   Tab: close"),
                _footerStyle, dim, 1f);

            // Botón de idioma: muestra el idioma actual; al pulsarlo se pasa al siguiente.
            Vector2 language = LanguageButtonCenter();
            _footerStyle.alignment = TextAnchor.MiddleCenter;
            Label(new Rect(language.x - 20f * _ui, language.y - 12f * _ui, 40f * _ui, 24f * _ui), Loc.LanguageCode, _footerStyle,
                new Color(Bone.r, Bone.g, Bone.b, (0.75f + 0.25f * _languageHoverAmount) * alpha), 1f);
            Label(new Rect(language.x - 60f * _ui, language.y + 22f * _ui, 120f * _ui, 20f * _ui), Loc.T("Idioma", "Language"), _footerStyle,
                new Color(Bone.r, Bone.g, Bone.b, 0.5f * _languageHoverAmount * alpha), 1f);
        }

        private void DrawTooltip(float now, float alpha)
        {
            Node node = _tooltipNode;
            if (node == null || _tooltipAmount <= 0.01f)
            {
                return;
            }

            Visibility shown = node.Shown(now);
            if (shown == Visibility.Hidden)
            {
                return;
            }

            float a = Smooth(_tooltipAmount) * alpha;
            float width = 360f * _ui;
            float pad = 24f * _ui;
            float inner = width - 2f * pad;

            string title, level = null, subtitle, body, effect = null, cost = null, flavor = null;
            bool soulIcon = false;
            if (node.IsRoot)
            {
                title = Loc.T("La Muerte", "Death");
                subtitle = Loc.T("Lo que eres ahora", "What you are now");
                body = UpgradeText.PowersSummary(_upgrades);
                flavor = Loc.T("Nadie se libra. Solo es cuestión de tiempo.", "No one escapes. It's only a matter of time.");
            }
            else if (shown == Visibility.Hinted)
            {
                title = Loc.T("¿?", "?");
                subtitle = Loc.T("Mejora oculta · ", "Hidden upgrade · ") + UpgradeText.BranchName(node.Upgrade.Branch);
                _text.Clear();
                foreach (Edge edge in node.In)
                {
                    if (!edge.From.IsRoot)
                    {
                        _text.Append(_text.Length > 0 ? Loc.T(" o ", " or ") : string.Empty).Append(Loc.T("«", "“")).Append(edge.From.Upgrade.DisplayName).Append(Loc.T("»", "”"));
                    }
                }

                body = Loc.F($"Compra {_text} para descubrir qué hay aquí.", $"Buy {_text} to discover what lies here.");
            }
            else
            {
                UpgradeDefinition upgrade = node.Upgrade;
                title = upgrade.DisplayName;
                bool single = upgrade.MaxLevel == 1;
                level = node.Level > 0 && !single ? UpgradeText.Roman(node.Level) : null;
                string branch = UpgradeText.BranchName(upgrade.Branch);
                subtitle = node.Keystone ? Loc.F($"Piedra angular · {branch}", $"Keystone · {branch}")
                    : single ? Loc.F($"{branch} · mejora única", $"{branch} · one-off upgrade")
                    : node.Level == 0 ? Loc.F($"{branch} · sin comprar", $"{branch} · not bought")
                    : upgrade.HasMaxLevel ? Loc.F($"{branch} · nivel {node.Level} de {upgrade.MaxLevel}", $"{branch} · level {node.Level} of {upgrade.MaxLevel}")
                    : Loc.F($"{branch} · nivel {node.Level}", $"{branch} · level {node.Level}");
                body = upgrade.Description;
                string current = Controls.Hint(UpgradeText.FormatStat(upgrade.Stat, _upgrades.GetStat(upgrade.Stat)));
                if (node.Availability == UpgradeAvailability.Maxed)
                {
                    effect = $"<b>{current}</b>";
                    cost = $"<color={TipViolet}><b>{(single ? Loc.T("Ya es tuya", "Already yours") : Loc.T("Nivel máximo", "Max level"))}</b></color>";
                }
                else
                {
                    string next = Controls.Hint(UpgradeText.FormatStat(upgrade.Stat, _upgrades.PreviewNextLevel(upgrade)));
                    effect = $"{current}   →   <b><color={TipRed}>{next}</color></b>";
                    double souls = SoulBank.Instance != null ? SoulBank.Instance.Souls : 0;
                    if (node.Availability == UpgradeAvailability.FullGame)
                    {
                        cost = $"<color={TipViolet}><b>{(node.Level > 0 ? Loc.T("Más niveles en el juego completo", "More levels in the full game") : Demo.OnlyInFullGame)}</b></color>";
                    }
                    else if (node.Availability == UpgradeAvailability.Locked)
                    {
                        cost = $"<color={TipRed}><b>{Loc.T("Requiere", "Requires")} {MissingRequirements(node)}</b></color>";
                    }
                    else
                    {
                        soulIcon = true;
                        string amount = $"<b>{GameHud.FormatAmount(node.Cost)}</b> {Loc.T("almas", "souls")}";
                        cost = node.Availability == UpgradeAvailability.NotEnoughSouls
                            ? $"<color={TipRed}>{amount}  ·  {Loc.T("te faltan", "short by")} {GameHud.FormatAmount(node.Cost - souls)}</color>"
                            : $"<color={TipInk}>{amount}</color>   <color=#6b5848>· {(Controls.PadActive ? Loc.F($"{Controls.Accept} para comprar", $"{Controls.Accept} to buy") : Loc.T("clic para comprar", "click to buy"))}</color>";
                    }
                }

                flavor = string.IsNullOrEmpty(upgrade.Flavor) ? null : upgrade.Flavor;
            }

            float titleHeight = Fit(_tipTitle, title).CalcHeight(Measured(title), inner - 60f * _ui);
            float subtitleHeight = Fit(_tipSub, subtitle).CalcHeight(Measured(subtitle), inner);
            float bodyHeight = string.IsNullOrEmpty(body) ? 0f : Fit(_tipBody, body).CalcHeight(Measured(body), inner);
            float effectHeight = effect == null ? 0f : Fit(_tipEffect, effect).CalcHeight(Measured(effect), inner);
            float costHeight = cost == null ? 0f : Fit(_tipCost, cost).CalcHeight(Measured(cost), inner - (soulIcon ? 26f * _ui : 0f));
            float flavorHeight = flavor == null ? 0f : Fit(_tipFlavor, flavor).CalcHeight(Measured(flavor), inner);
            float gap = 10f * _ui;
            float height = pad + titleHeight + subtitleHeight + 2f * gap + bodyHeight
                           + (effect != null ? gap + effectHeight : 0f)
                           + (cost != null ? gap + costHeight : 0f)
                           + (flavor != null ? 2f * gap + flavorHeight : 0f) + pad;

            Vector2 anchor = ToScreen(node.Position);
            float half = 0.6f * NodePixels(node, shown);
            bool right = anchor.x + half + 26f * _ui + width < Screen.width - 12f * _ui;
            float x = right ? anchor.x + half + 26f * _ui : anchor.x - half - 26f * _ui - width;
            x += (right ? 1f : -1f) * (1f - _tooltipAmount) * 12f * _ui;
            float y = Mathf.Clamp(anchor.y - 0.38f * height, 96f * _ui, Screen.height - height - 52f * _ui);
            var rect = new Rect(x, y, width, height);

            float denyShake = _denyFlash > 0f ? Mathf.Sin(now * 60f) * 4f * _ui * _denyFlash : 0f;

            _batch.Begin();
            _batch.Sprite(TreeAtlas.Uv(TreeSprite.Glow), rect.center + new Vector2(0f, 10f * _ui), new Vector2(width * 1.25f, height * 1.35f), 0f,
                new Color(0f, 0f, 0f, 0.6f * a));
            _batch.NineSlice(TreeSprite.Parchment, rect, 26f, 20f * _ui, new Color(Parchment.r, Parchment.g, Parchment.b, a));
            float separator = rect.y + pad + titleHeight + subtitleHeight + gap;
            Color rule = new Color(0.25f, 0.18f, 0.14f, 0.45f * a);
            _batch.Line(new Vector2(rect.x + pad, separator), new Vector2(rect.center.x - 9f * _ui, separator), 1.2f * _ui, rule);
            _batch.Line(new Vector2(rect.center.x + 9f * _ui, separator), new Vector2(rect.xMax - pad, separator), 1.2f * _ui, rule);
            _batch.Sprite(TreeSprite.DiamondFace, new Vector2(rect.center.x, separator), 10f * _ui, new Color(0.35f, 0.25f, 0.2f, 0.8f * a));
            float costTop = separator + gap + bodyHeight + (effect != null ? gap + effectHeight : 0f) + gap;
            if (soulIcon)
            {
                _batch.Glyph(UpgradeGlyph.Soul, new Vector2(rect.x + pad + 9f * _ui + denyShake, costTop + 0.5f * costHeight), 20f * _ui,
                    new Color(0.14f, 0.1f, 0.09f, a));
            }

            if (flavor != null)
            {
                float flavorRule = costTop + costHeight + gap;
                _batch.Line(new Vector2(rect.center.x - 40f * _ui, flavorRule), new Vector2(rect.center.x + 40f * _ui, flavorRule), 1f * _ui,
                    new Color(0.25f, 0.18f, 0.14f, 0.3f * a));
            }

            _batch.End();

            float cursor = rect.y + pad;
            Label(new Rect(rect.x + pad, cursor, inner, titleHeight), title, _tipTitle, new Color(0.13f, 0.1f, 0.09f, a), 0f);
            if (level != null)
            {
                Label(new Rect(rect.x + pad, cursor, inner, titleHeight), level, _tipLevel, new Color(0.48f, 0.34f, 0.08f, a), 0f);
            }

            cursor += titleHeight;
            Label(new Rect(rect.x + pad, cursor, inner, subtitleHeight), subtitle, _tipSub, new Color(0.42f, 0.34f, 0.28f, a), 0f);
            cursor += subtitleHeight + 2f * gap;
            if (!string.IsNullOrEmpty(body))
            {
                Label(new Rect(rect.x + pad, cursor, inner, bodyHeight), body, _tipBody, new Color(0.15f, 0.11f, 0.1f, a), 0f);
                cursor += bodyHeight;
            }

            if (effect != null)
            {
                cursor += gap;
                Label(new Rect(rect.x + pad, cursor, inner, effectHeight), effect, _tipEffect, new Color(0.15f, 0.11f, 0.1f, a), 0f);
                cursor += effectHeight;
            }

            if (cost != null)
            {
                cursor += gap;
                float indent = soulIcon ? 26f * _ui : 0f;
                Label(new Rect(rect.x + pad + indent + denyShake, cursor, inner - indent, costHeight), cost, _tipCost, new Color(0.15f, 0.11f, 0.1f, a), 0f);
                cursor += costHeight;
            }

            if (flavor != null)
            {
                cursor += 2f * gap;
                Label(new Rect(rect.x + pad, cursor, inner, flavorHeight), flavor, _tipFlavor, new Color(0.36f, 0.28f, 0.23f, a), 0f);
            }
        }

        private string MissingRequirements(Node node)
        {
            _text.Clear();
            foreach (UpgradeRequirement requirement in node.Upgrade.Requirements)
            {
                if (requirement.upgrade == null || _upgrades.GetLevel(requirement.upgrade) >= requirement.minLevel)
                {
                    continue;
                }

                _text.Append(_text.Length > 0 ? Loc.T(" y ", " and ") : string.Empty)
                    .Append(requirement.upgrade.DisplayName).Append(' ').Append(UpgradeText.Roman(requirement.minLevel));
            }

            return _text.ToString();
        }

        // ------------------------------------------------------------ Texto

        private void EnsureStyles()
        {
            if (Mathf.Abs(_stylesUi - _ui) < 0.01f && _soulsStyle != null)
            {
                return;
            }

            _stylesUi = _ui;
            _faces.Clear();
            _soulsStyle = MakeStyle(36, FontStyle.Bold, TextAnchor.UpperLeft);
            _rateStyle = MakeStyle(15, FontStyle.Italic, TextAnchor.UpperLeft);
            _titleStyle = MakeStyle(26, FontStyle.Bold, TextAnchor.UpperCenter);
            _footerStyle = MakeStyle(14, FontStyle.Normal, TextAnchor.LowerRight);
            _badgeStyle = MakeStyle(12, FontStyle.Bold, TextAnchor.MiddleCenter);
            _hintStyle = MakeStyle(18, FontStyle.Bold, TextAnchor.MiddleCenter);
            _floaterStyle = MakeStyle(21, FontStyle.Bold, TextAnchor.MiddleCenter);
            _tipTitle = MakeStyle(23, FontStyle.Bold, TextAnchor.UpperLeft, true);
            _tipLevel = MakeStyle(21, FontStyle.Bold, TextAnchor.UpperRight);
            _tipSub = MakeStyle(14, FontStyle.Italic, TextAnchor.UpperLeft, true);
            _tipBody = MakeStyle(16, FontStyle.Normal, TextAnchor.UpperLeft, true, true);
            _tipEffect = MakeStyle(17, FontStyle.Normal, TextAnchor.UpperLeft, true, true);
            _tipCost = MakeStyle(16, FontStyle.Normal, TextAnchor.MiddleLeft, true, true);
            _tipFlavor = MakeStyle(15, FontStyle.Italic, TextAnchor.UpperCenter, true);
        }

        private GUIStyle MakeStyle(int size, FontStyle fontStyle, TextAnchor alignment, bool wrap = false, bool rich = false)
        {
            var style = new GUIStyle(GUI.skin.label)
            {
                // La misma letra en toda la interfaz; cada estilo es su propia letra (GameFonts.For).
                font = GameFonts.For(fontStyle),
                fontSize = Mathf.Max(8, Mathf.RoundToInt(size * _ui)),
                fontStyle = FontStyle.Normal,
                alignment = alignment,
                wordWrap = wrap,
                richText = rich,
                clipping = TextClipping.Overflow,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
            };
            _faces[style] = fontStyle;
            return style;
        }

        /// <summary>El estilo con la letra que necesita ese texto (<see cref="GameFonts.For(FontStyle, string)"/>).</summary>
        private GUIStyle Fit(GUIStyle style, string text)
        {
            Font font = GameFonts.For(_faces[style], text);
            if (style.font != font)
            {
                style.font = font;
            }

            return style;
        }

        /// <summary>Texto con sombra suave (para leerse sobre el fondo oscuro).</summary>
        private void Label(Rect rect, string text, GUIStyle style, Color color, float shadow)
        {
            Fit(style, text);
            if (shadow > 0f)
            {
                SetTextColor(style, new Color(0f, 0f, 0f, 0.8f * color.a * shadow));
                GUI.Label(new Rect(rect.x + 1.5f * _ui, rect.y + 1.5f * _ui, rect.width, rect.height), text, style);
            }

            SetTextColor(style, color);
            GUI.Label(rect, text, style);
        }

        /// <summary>El mismo color en todos los estados: si el ratón pasa por encima, IMGUI usaría el de "hover".</summary>
        private static void SetTextColor(GUIStyle style, Color color)
        {
            style.normal.textColor = color;
            style.hover.textColor = color;
            style.active.textColor = color;
            style.focused.textColor = color;
        }

        // ------------------------------------------------------------ Curvas

        private static float Smooth(float t) => t * t * (3f - 2f * t);

        private static float EaseOut(float t) => 1f - (1f - t) * (1f - t) * (1f - t);

        private static float EaseOutBack(float t)
        {
            const float overshoot = 1.9f;
            float u = t - 1f;
            return 1f + (overshoot + 1f) * u * u * u + overshoot * u * u;
        }
    }
}
