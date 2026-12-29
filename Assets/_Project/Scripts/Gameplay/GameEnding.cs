using System.Collections.Generic;
using System.Globalization;
using GranVia.Crowd;
using GranVia.Gameplay.Upgrades;
using GranVia.Gameplay.Upgrades.Tree;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Final (T14). Cuenta los datos de la partida y, cuando no queda nadie vivo (y han llegado las
    /// últimas almas), funde a negro, escribe unas líneas y enseña el resumen: tiempo, almas,
    /// muertes por tu mano y por la marca, mayor masacre en un segundo, racha de
    /// almas, mejoras y cuándo cayó cada cuarto de la ciudad. Desde ahí se puede volver a empezar
    /// (la calle se llena otra vez y amanece), seguir paseando por la calle vacía o pasar al siguiente mapa (<see cref="GameFlow"/>).
    /// En la demo (<see cref="Demo"/>) acaba antes: a medianoche, tras un rato con todo el árbol, y sin poder seguir.
    /// </summary>
    [DefaultExecutionOrder(70)]
    public sealed class GameEnding : MonoBehaviour
    {
        private enum Phase { Playing, Midnight, Waiting, Sequence, Summary, Wandering, Restarting }

        private static CultureInfo Culture => Loc.Culture;
        private static readonly float[] Quarters = { 0.25f, 0.5f, 0.75f, 1f };

        [Tooltip("Segundos tras la última muerte antes de empezar la secuencia (para ver caer al último y el rótulo de la noche).")]
        [SerializeField, Min(0f)] private float delayAfterLastDeath = 4f;

        [SerializeField, Min(0.1f)] private float fadeToBlackTime = 3.5f;

        // Datos de la partida.
        private float _runStart;
        private int _byYou;
        private int _byMark;
        private int _bestSecond;
        private readonly Queue<(float time, int count)> _recent = new Queue<(float, int)>();
        private int _recentSum;
        private readonly float[] _quarterTimes = new float[4];

        // Secuencia.
        private Phase _phase = Phase.Playing;
        private float _phaseTime;
        private float _lastDeathTime;
        private float _black;
        private CrowdBloodEventSystem _events;
        private (string Label, string Value)[] _summary;

        // El resumen: las cifras entran una a una, cada una con su campanada, y luego los botones.
        private const float FirstRowAt = 0.8f;
        private const float RowEvery = 0.45f;
        private const float RowFade = 0.25f;
        private const float ButtonsGuard = 0.35f; // Lo que tardan en valer los botones: que no los pulse el clic que salta las cifras.
        private float _rowsTime;
        private int _rowsIn;
        private float[] _rowAlpha;
        private float _buttonsTime; // Segundos desde que han entrado todas.
        private readonly float[] _buttonLit = new float[4];
        private int _buttonHover = -1;
        private int _padButton; // El elegido con el mando, con los números de SummaryButton.

        // El mapa que viene después; null en el último.
        private GameMap _nextMap;
        private bool _nextStarted; // Ya hay una partida empezada en él.
        private float _nextDarkness;

        private UpgradeProgress _own; // Las mejoras del jugador mientras dura la medianoche de la demo, que las presta todas.

        public static GameEnding Instance { get; private set; }

        public bool IsOver => _phase != Phase.Playing;

        /// <summary>Segundos que quedan de la medianoche de la demo, o -1 si no es el momento.</summary>
        public float MidnightLeft => _phase == Phase.Midnight ? Mathf.Max(0f, Demo.MidnightSeconds - _phaseTime) : -1f;

        /// <summary>Hay botón ancho encima de los demás: el siguiente mapa o, en la demo, la lista de deseados.</summary>
        private bool HasWide => _nextMap != null || Demo.ShowsWishlist;

        /// <summary>Para las capturas: deja la medianoche a falta de esos segundos.</summary>
        internal void DebugMidnight(float left) => _phaseTime = Demo.MidnightSeconds - left;

        internal static void CreateInstance()
        {
            if (FindAnyObjectByType<GameEnding>() == null)
            {
                new GameObject(nameof(GameEnding)).AddComponent<GameEnding>();
            }
        }

        private void Awake()
        {
            Instance = this;
            ResetStats();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }

            GameInput.Cinematic = false;
        }

        /// <summary>Datos de la partida para guardarlos.</summary>
        [System.Serializable]
        public sealed class RunStats
        {
            public float runSeconds;
            public int byYou;
            public int byMark;
            public int bestSecond;
            public float[] quarterTimes = new float[4];
        }

        public RunStats CaptureStats()
        {
            return new RunStats
            {
                runSeconds = Time.time - _runStart,
                byYou = _byYou,
                byMark = _byMark,
                bestSecond = _bestSecond,
                quarterTimes = (float[])_quarterTimes.Clone(),
            };
        }

        public void RestoreStats(RunStats stats)
        {
            if (stats == null)
            {
                return;
            }

            _runStart = Time.time - stats.runSeconds;
            _byYou = stats.byYou;
            _byMark = stats.byMark;
            _bestSecond = stats.bestSecond;
            for (int i = 0; i < _quarterTimes.Length; i++)
            {
                _quarterTimes[i] = stats.quarterTimes != null && i < stats.quarterTimes.Length ? stats.quarterTimes[i] : -1f;
            }
        }

        private void ResetStats()
        {
            _runStart = Time.time;
            _byYou = 0;
            _byMark = 0;
            _bestSecond = 0;
            _recent.Clear();
            _recentSum = 0;
            for (int i = 0; i < _quarterTimes.Length; i++)
            {
                _quarterTimes[i] = -1f;
            }
        }

        // ------------------------------------------------------------ Datos

        private void LateUpdate()
        {
            CountDeaths();
            if (GameInput.AtMenu)
            {
                _runStart += Time.deltaTime; // El rato en el menú de inicio no es de la partida, y el final espera a que se entre.
                return;
            }

            TrackQuarters();
            UpdatePhase();
        }

        private void CountDeaths()
        {
            if (_events == null)
            {
                World world = World.DefaultGameObjectInjectionWorld;
                _events = world != null && world.IsCreated ? world.GetExistingSystemManaged<CrowdBloodEventSystem>() : null;
                if (_events == null)
                {
                    return;
                }
            }

            NativeArray<CrowdBloodEvent> events = _events.GetEvents();
            int deaths = 0;
            for (int i = 0; i < events.Length; i++)
            {
                if (events[i].IsStain)
                {
                    continue;
                }

                deaths++;
                int generation = events[i].Generation;
                if (generation == 0)
                {
                    _byYou++;
                }
                else
                {
                    _byMark++;
                }
            }

            // Mayor masacre: muertes en la ventana del último segundo.
            float now = Time.time;
            if (deaths > 0)
            {
                _recent.Enqueue((now, deaths));
                _recentSum += deaths;
                _lastDeathTime = now;
            }

            while (_recent.Count > 0 && now - _recent.Peek().time > 1f)
            {
                _recentSum -= _recent.Dequeue().count;
            }

            _bestSecond = Mathf.Max(_bestSecond, _recentSum);
        }

        private void TrackQuarters()
        {
            float faded = GameHud.CityFadedFraction();
            for (int i = 0; i < Quarters.Length; i++)
            {
                if (_quarterTimes[i] < 0f && faded >= Quarters[i] - 1e-5f)
                {
                    _quarterTimes[i] = Time.time - _runStart;
                }
            }
        }

        // ------------------------------------------------------------ Secuencia

        private void UpdatePhase()
        {
            if (GameInput.Paused)
            {
                return; // En pausa ni empieza el final ni cuenta el Intro.
            }

            _phaseTime += Time.deltaTime;
            switch (_phase)
            {
                case Phase.Playing:
                    if (!Laboratorio.Active && CrowdCommands.TryGetPopulation(out CrowdPopulation population) && population.Spawned > 0
                        && population.Dead >= Demo.Goal(population.Spawned))
                    {
                        if (Demo.Active)
                        {
                            StartMidnight();
                        }
                        else
                        {
                            SetPhase(Phase.Waiting);
                        }
                    }

                    break;

                case Phase.Midnight:
                    if (GameInput.MenuOpen)
                    {
                        _phaseTime -= Time.deltaTime; // Mirando el árbol no corre.
                    }
                    else if (MidnightLeft <= 0f || (CrowdCommands.TryGetPopulation(out CrowdPopulation left) && left.Spawned > 0 && left.Alive == 0))
                    {
                        StartSequence();
                    }

                    break;

                case Phase.Waiting:
                    // Que caiga el último, lleguen sus almas y se vea el rótulo de la noche.
                    bool soulsLanded = SoulCollectFx.Instance == null || SoulCollectFx.Instance.Pending <= 0;
                    if ((Time.time - _lastDeathTime >= delayAfterLastDeath && soulsLanded) || _phaseTime > delayAfterLastDeath + 6f)
                    {
                        StartSequence();
                    }

                    break;

                case Phase.Sequence:
                    _black = Mathf.Clamp01(_phaseTime / fadeToBlackTime);
                    if (_phaseTime > fadeToBlackTime + 4.5f || (_phaseTime > fadeToBlackTime + 0.5f && SkipPressed()))
                    {
                        ReturnTree();
                        SetPhase(Phase.Summary);
                    }

                    break;

                case Phase.Summary:
                    _black = Mathf.Lerp(1f, 0.74f, Mathf.Clamp01(_phaseTime / 4f)); // Detrás asoma la calle vacía.
                    UpdateSummary(Time.deltaTime);
                    break;

                case Phase.Wandering:
                    _black = Mathf.Clamp01(1f - _phaseTime / 2f);
                    if (Controls.RestartPressed && !GameInput.MenuOpen && !GameInput.WheelOpen)
                    {
                        Restart();
                    }

                    break;

                case Phase.Restarting:
                    // Negro un instante mientras se llena la calle; luego amanece.
                    _black = _phaseTime < 0.8f ? 1f : Mathf.Clamp01(1f - (_phaseTime - 0.8f) / 2.5f);
                    if (_phaseTime > 3.3f)
                    {
                        SetPhase(Phase.Playing);
                    }

                    break;

            }
        }

        private void StartSequence()
        {
            BuildSummary();
            UpgradeTreeMenu.Instance?.SetOpen(false); // Antes de soltar el ratón: al cerrarse, el árbol lo captura.
            GameInput.Cinematic = true;
            GameInput.MenuOpen = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            SetPhase(Phase.Sequence);
        }

        /// <summary>La medianoche de la demo: se guarda la partida y se presta el árbol entero, con la minigun ya en la mano.</summary>
        private void StartMidnight()
        {
            SaveGame.Instance?.Hold(); // Antes de prestarlo: cada cambio del árbol guarda.
            UpgradeSystem upgrades = UpgradeSystem.Instance;
            if (upgrades != null && upgrades.Catalog != null)
            {
                _own = upgrades.Progress;
                upgrades.LoadProgress(Demo.WholeTree(upgrades.Catalog));
                Arsenal.Instance?.Select(WeaponId.Minigun);
                Arsenal.Instance?.Minigun?.Refill(); // La caja acaba de crecer con el árbol.
            }

            Audio?.Keystone();
            SetPhase(Phase.Midnight);
        }

        /// <summary>Ya en negro, el árbol vuelve a ser el del jugador.</summary>
        private void ReturnTree()
        {
            if (_own != null)
            {
                UpgradeSystem.Instance?.LoadProgress(_own);
                _own = null;
            }
        }

        private static TreeAudio Audio => UpgradeTreeMenu.Instance != null ? UpgradeTreeMenu.Instance.Audio : null;

        /// <summary>Clic, espacio, Intro o Esc: lo que quede por contar sale de golpe.</summary>
        private static bool SkipPressed()
        {
            UnityEngine.InputSystem.Keyboard keyboard = UnityEngine.InputSystem.Keyboard.current;
            UnityEngine.InputSystem.Mouse mouse = UnityEngine.InputSystem.Mouse.current;
            return Controls.PadAccept || Controls.PadBack || (mouse != null && mouse.leftButton.wasPressedThisFrame)
                   || (keyboard != null && (keyboard.spaceKey.wasPressedThisFrame || keyboard.enterKey.wasPressedThisFrame || keyboard.escapeKey.wasPressedThisFrame));
        }

        private void UpdateSummary(float deltaTime)
        {
            if (_rowsIn < _summary.Length)
            {
                _rowsTime += deltaTime;
                if (_phaseTime > 0.2f && SkipPressed())
                {
                    _rowsIn = _summary.Length;
                    Audio?.Reveal();
                }
                else if (_rowsTime >= FirstRowAt + _rowsIn * RowEvery)
                {
                    Audio?.Buy(_rowsIn); // La escala de comprar en el árbol: cada cifra, una nota más arriba.
                    _rowsIn++;
                }
            }
            else
            {
                bool before = _buttonsTime < ButtonsGuard;
                _buttonsTime += deltaTime;
                if (before && _buttonsTime >= ButtonsGuard)
                {
                    Audio?.Open();
                    _padButton = HasWide ? 2 : 3; // Nunca de entrada «Volver a empezar», que borra la partida.
                }
                else if (!before && Controls.PadActive && !GameFlow.Busy)
                {
                    TickPad();
                }
            }

            for (int i = 0; i < _rowsIn; i++)
            {
                _rowAlpha[i] = Mathf.MoveTowards(_rowAlpha[i], 1f, deltaTime / RowFade);
            }

            for (int i = 0; i < _buttonLit.Length; i++)
            {
                _buttonLit[i] = Mathf.MoveTowards(_buttonLit[i], i == _buttonHover ? 1f : 0f, deltaTime * MenuStyle.HoverRate);
            }
        }

        /// <summary>Los botones con el mando: los de abajo en fila (en la demo, sin el de seguir) y, encima, el ancho.</summary>
        private void TickPad()
        {
            int button = _padButton;
            int down = Controls.StepDown, right = Controls.StepRight;
            if (button == 2)
            {
                button = down > 0 ? (Demo.Active ? 3 : 1) : button;
            }
            else if (down < 0 && HasWide)
            {
                button = 2;
            }
            else if (right != 0 && Demo.Active)
            {
                button = right > 0 ? 3 : 0;
            }
            else if (right != 0)
            {
                int column = Mathf.Clamp((button == 3 ? 2 : button) + right, 0, 2);
                button = column == 2 ? 3 : column;
            }

            if (button != _padButton)
            {
                _padButton = button;
                Audio?.Hover();
            }

            if (Controls.PadAccept)
            {
                Press(_padButton);
            }
        }

        private void Press(int button)
        {
            switch (button)
            {
                case 0:
                    Restart();
                    break;

                case 1:
                    KeepWandering();
                    break;

                case 2:
                    PressWide();
                    break;

                default:
                    GameFlow.ReturnToMenu();
                    break;
            }
        }

        private void SetPhase(Phase phase)
        {
            _phase = phase;
            _phaseTime = 0f;
        }

        private void KeepWandering()
        {
            GameInput.Cinematic = false;
            GameInput.MenuOpen = false;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            SetPhase(Phase.Wandering);
        }

        private void PressWide()
        {
            if (_nextMap != null)
            {
                GameFlow.EnterMap(_nextMap, _nextDarkness, false);
            }
            else
            {
                Demo.OpenWishlist();
            }
        }

        private void Restart()
        {
            _own = null;
            FindAnyObjectByType<CrowdSimulationBootstrap>()?.RespawnPopulation();
            SoulBank.Instance?.ResetSouls();
            UpgradeSystem.Instance?.LoadProgress(new UpgradeProgress());
            BloodStains.Instance?.Clear();
            SoulCollectFx.Instance?.ResetFx();
            DeathList.Instance?.ResetRun();
            CityLife.RestoreHuntKills(0);
            SaveGame.Instance?.DeleteSave(); // Partida nueva: la vieja ya no vale.
            ResetStats();

            GameInput.Cinematic = false;
            GameInput.MenuOpen = false;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            SetPhase(Phase.Restarting);
        }

        private void BuildSummary()
        {
            float total = _quarterTimes[3] >= 0f ? _quarterTimes[3] : Time.time - _runStart; // Hasta el último: lo que se pasee después no cuenta.
            int upgradeLevels = 0;
            UpgradeSystem upgrades = UpgradeSystem.Instance;
            if (upgrades != null && upgrades.Catalog != null)
            {
                foreach (UpgradeDefinition upgrade in upgrades.Catalog.Upgrades)
                {
                    upgradeLevels += upgrade != null ? (_own ?? upgrades.Progress).GetLevel(upgrade.Id) : 0;
                }
            }

            CrowdCommands.TryGetPopulation(out CrowdPopulation population);
            double souls = SoulBank.Instance != null ? SoulBank.Instance.TotalEarned : 0;
            int streak = SoulCollectFx.Instance != null ? SoulCollectFx.Instance.MaxStreak : 0;

            var lines = new List<(string, string)>
            {
                (Loc.T("Tiempo", "Time"), FormatTime(total)),
                (Loc.T("Almas recogidas", "Souls collected"), GameHud.FormatAmount(souls)),
                (Loc.T("Muertos", "Dead"), population.Dead.ToString("N0", Culture)),
                (Loc.T("Por tu mano", "By your hand"), _byYou.ToString("N0", Culture)),
                (Loc.T("Por la marca", "By the mark"), _byMark.ToString("N0", Culture)),
                (Loc.T("Mayor masacre", "Biggest massacre"), $"{_bestSecond.ToString("N0", Culture)} {Loc.T("en un segundo", "in one second")}"),
                (Loc.T("Racha de almas", "Soul streak"), $"{streak.ToString("N0", Culture)} {(streak == 1 ? Loc.T("seguida", "in a row") : Loc.T("seguidas", "in a row"))}"),
                (Loc.T("Niveles de mejora", "Upgrade levels"), upgradeLevels.ToString("N0", Culture)),
            };

            string[] quarterNames = Loc.English
                ? new[] { "A quarter of the city", "Half the city", "Three quarters", "The whole city" }
                : new[] { "Un cuarto de la ciudad", "Media ciudad", "Tres cuartos", "Toda la ciudad" };
            for (int i = 0; i < Quarters.Length; i++)
            {
                if (_quarterTimes[i] >= 0f && !Demo.Active) // En la demo son cuartos de su meta, no de la ciudad.
                {
                    lines.Add((quarterNames[i], FormatTime(_quarterTimes[i])));
                }
            }

            _summary = lines.ToArray();
            _rowAlpha = new float[_summary.Length];
            _rowsTime = 0f;
            _rowsIn = 0;
            _buttonsTime = 0f;
            _buttonHover = -1;
            System.Array.Clear(_buttonLit, 0, _buttonLit.Length);
            _nextMap = GameMap.Current.Next;
            _nextStarted = false;
            _nextDarkness = 0f;
            if (_nextMap != null && SaveGame.TryGetSummary(_nextMap.Scene, out SaveGame.Summary there) && there.Dead > 0)
            {
                _nextStarted = true;
                _nextDarkness = there.Total > 0 ? (float)there.Dead / there.Total : 0f;
            }
        }

        private static string Title => Demo.Active ? Loc.T("Medianoche", "Midnight") : GameMap.Current.EndTitle;

        private static string Epitaph(int spawned) => Demo.Active
            ? Loc.T("La noche no ha hecho más que empezar.", "The night has only just begun.")
            : Loc.T($"{spawned.ToString("N0", Culture)} almas. Ni una sola queda en pie.", $"{spawned.ToString("N0", Culture)} souls. Not a single one left standing.");

        private static string FormatTime(float seconds)
        {
            int total = Mathf.Max(0, Mathf.FloorToInt(seconds));
            int hours = total / 3600;
            int minutes = total / 60 % 60;
            int secs = total % 60;
            return hours > 0 ? $"{hours} h {minutes:00} min" : $"{minutes} min {secs:00} s";
        }

        // ------------------------------------------------------------ Pantalla

        private void OnGUI()
        {
            // Todo en píxeles de pantalla, medido para 1080 de alto (HudPainter.Unit).
            bool repaint = Event.current.type == EventType.Repaint;
            float u = HudPainter.Unit;
            if (_phase == Phase.Wandering && repaint && !GameInput.MenuOpen && !FirstPersonPlayer.FreeCameraActive)
            {
                HudPainter.Text(new Rect(0f, Screen.height - 76f * u, Screen.width, 26f * u), Controls.Hint(Loc.T("[Intro] volver a empezar de cero", "[Enter] start again from scratch")), 17f, TextAnchor.MiddleCenter,
                    HudPainter.WithAlpha(HudPainter.Bone, 0.6f), FontStyle.Italic);
            }

            if (_phase == Phase.Midnight && repaint && !GameInput.MenuOpen && !FirstPersonPlayer.FreeCameraActive)
            {
                DrawMidnight();
            }

            if (_black <= 0f && _phase != Phase.Sequence && _phase != Phase.Summary)
            {
                return;
            }

            GUI.depth = -100;
            if (_phase == Phase.Summary)
            {
                DrawSummary(Fade(_phaseTime, 1f), repaint);
                return;
            }

            if (!repaint)
            {
                return;
            }

            if (HudPainter.Begin())
            {
                HudPainter.Fill(new Rect(0f, 0f, Screen.width, Screen.height), HudPainter.WithAlpha(HudPainter.Ink, _black));
                if (_phase == Phase.Sequence)
                {
                    float start = fadeToBlackTime * 0.7f;
                    float first = Fade(_phaseTime - start, 1.2f);
                    float y = Screen.height * 0.4f;
                    var skull = new Vector2(0.5f * Screen.width, y - 70f * u);
                    HudPainter.Glow(skull, Vector2.one * 150f * u, HudPainter.WithAlpha(HudPainter.Ember, 0.12f * first), 1f);
                    HudPainter.Glyph(UpgradeGlyph.Skull, skull, 74f * u, HudPainter.WithAlpha(HudPainter.Bone, 0.9f * first));
                    HudPainter.Ornament(new Vector2(0.5f * Screen.width, y + MenuStyle.OrnamentDrop * u), 220f * u, HudPainter.WithAlpha(HudPainter.Violet, 0.5f * first));
                }

                HudPainter.End();
            }

            if (_phase == Phase.Sequence)
            {
                float start = fadeToBlackTime * 0.7f;
                float y = Screen.height * 0.4f;
                HudPainter.Text(new Rect(0f, y - 30f * u, Screen.width, 60f * u), Title + ".", MenuStyle.TitleSize, TextAnchor.MiddleCenter,
                    HudPainter.WithAlpha(HudPainter.BoneWarm, Fade(_phaseTime - start, 1.2f)), FontStyle.Bold, 0f);
                CrowdCommands.TryGetPopulation(out CrowdPopulation population);
                HudPainter.Text(new Rect(0f, y + 82f * u, Screen.width, 34f * u), Epitaph(population.Spawned),
                    25f, TextAnchor.MiddleCenter, HudPainter.WithAlpha(HudPainter.Bone, 0.8f * Fade(_phaseTime - start - 2f, 1.2f)), FontStyle.Italic, 0f);
            }
        }

        /// <summary>El rótulo con el que empieza la medianoche: se va solo y no tapa el punto de mira.</summary>
        private void DrawMidnight()
        {
            float alpha = Fade(_phaseTime - 0.4f, 0.8f) * (1f - Fade(_phaseTime - 6f, 1.2f));
            if (alpha <= 0f)
            {
                return;
            }

            float u = HudPainter.Unit;
            float y = Screen.height * 0.2f;
            float middle = 0.5f * Screen.width;
            if (HudPainter.Begin())
            {
                HudPainter.Glow(new Vector2(middle, y + 30f * u), new Vector2(1000f, 330f) * u, HudPainter.WithAlpha(HudPainter.Ink, 0.7f * alpha));
                HudPainter.Ornament(new Vector2(middle, y + MenuStyle.OrnamentDrop * u), 220f * u, HudPainter.WithAlpha(HudPainter.Violet, 0.5f * alpha));
                HudPainter.End();
            }

            HudPainter.Text(new Rect(0f, y - 50f * u, Screen.width, 100f * u), Title, MenuStyle.TitleSize, TextAnchor.MiddleCenter,
                HudPainter.WithAlpha(HudPainter.BoneWarm, alpha), FontStyle.Bold);
            HudPainter.Text(new Rect(0f, y + 82f * u, Screen.width, 34f * u), Loc.T("Hasta que acabe, todo el árbol es tuyo.", "Until it ends, the whole tree is yours."),
                25f, TextAnchor.MiddleCenter, HudPainter.WithAlpha(HudPainter.Bone, 0.9f * alpha), FontStyle.Italic);
        }

        // Las medidas del resumen (para 1080 de alto).
        private const float SummaryRowStep = 40f;
        private const float SummaryRowHeight = 36f;
        private const float SummaryWidth = 700f;
        private const float ButtonsWidth = 860f;
        private const float SummaryTextSize = 22f;
        private const float ButtonHeight = 56f;
        private const float ButtonGap = 12f;

        private static float SummaryTitleY => Mathf.Max(70f * HudPainter.Unit, Screen.height * 0.11f);

        private static Rect SummaryRow(int row)
        {
            float u = HudPainter.Unit;
            float width = Mathf.Min(SummaryWidth * u, Screen.width - 80f * u);
            return new Rect(0.5f * (Screen.width - width), SummaryTitleY + (98f + row * SummaryRowStep) * u, width, SummaryRowHeight * u);
        }

        /// <summary>0, volver a empezar; 1, seguir paseando (en la demo no está); 2, el siguiente mapa o la lista de deseados, encima de los demás y de lado a lado; 3, volver al menú.</summary>
        private Rect SummaryButton(int button)
        {
            float u = HudPainter.Unit;
            Rect rows = SummaryRow(_summary.Length);
            float top = rows.y + 18f * u;
            float all = Mathf.Min(ButtonsWidth * u, Screen.width - 80f * u);
            float left = 0.5f * (Screen.width - all);
            if (button == 2)
            {
                return new Rect(left, top, all, ButtonHeight * u);
            }

            int columns = Demo.Active ? 2 : 3;
            float width = (all - (columns - 1) * ButtonGap * u) / columns;
            int column = button == 3 ? columns - 1 : button;
            float below = HasWide ? (ButtonHeight + ButtonGap) * u : 0f;
            return new Rect(left + column * (width + ButtonGap * u), top + below, width, ButtonHeight * u);
        }

        /// <summary>El resumen: humo de tinta como el del árbol, una ficha por cifra y los botones, con el estilo de los menús (<see cref="MenuStyle"/>).</summary>
        private void DrawSummary(float alpha, bool repaint)
        {
            float u = HudPainter.Unit;
            float middle = 0.5f * Screen.width;
            float titleY = SummaryTitleY;
            Rect restart = SummaryButton(0);
            Rect wander = Demo.Active ? default : SummaryButton(1);
            Rect next = HasWide ? SummaryButton(2) : default;
            Rect menu = SummaryButton(3);
            bool active = _buttonsTime >= ButtonsGuard && !GameFlow.Busy;
            if (repaint)
            {
                Vector2 mouse = Event.current.mousePosition;
                int hover = !active ? -1 : Controls.PadActive ? _padButton : restart.Contains(mouse) ? 0 : wander.Contains(mouse) ? 1 : next.Contains(mouse) ? 2 : menu.Contains(mouse) ? 3 : -1;
                if (hover >= 0 && hover != _buttonHover && !Controls.PadActive)
                {
                    Audio?.Hover();
                }

                _buttonHover = hover;
                float buttons = Mathf.SmoothStep(0f, 1f, _buttonsTime / ButtonsGuard) * alpha;
                if (HudPainter.Begin())
                {
                    var screen = new Rect(0f, 0f, Screen.width, Screen.height);
                    HudPainter.Fill(screen, HudPainter.WithAlpha(HudPainter.Ink, _black));
                    float now = Time.unscaledTime;
                    for (int i = 0; i < 6; i++)
                    {
                        float t = now * (0.012f + 0.004f * i) + i * 1.7f;
                        var center = new Vector2(Screen.width * (0.5f + 0.55f * Mathf.Sin(t + i)), Screen.height * (0.5f + 0.45f * Mathf.Cos(t * 0.8f + i * 2.1f)));
                        HudPainter.Sprite(i % 2 == 0 ? TreeSprite.Smoke : TreeSprite.Smoke2, center, Screen.height * (0.7f + 0.12f * i),
                            HudPainter.WithAlpha(HudPainter.Ink, 0.4f * alpha), now * (i % 2 == 0 ? 2f : -1.5f) + i * 40f);
                    }

                    HudPainter.Sprite(TreeSprite.Vignette, screen.center, screen.size * 1.05f, HudPainter.WithAlpha(HudPainter.Ink, 0.8f * alpha));
                    HudPainter.Sprite(TreeSprite.RuneRing, new Vector2(middle, titleY), 300f * u, HudPainter.WithAlpha(HudPainter.Bone, 0.06f * alpha), now * 3f);
                    HudPainter.Ornament(new Vector2(middle, titleY + MenuStyle.OrnamentDrop * u), 260f * u, HudPainter.WithAlpha(HudPainter.Violet, 0.5f * alpha));
                    for (int i = 0; i < _rowsIn; i++)
                    {
                        MenuStyle.Plate(EnteringRow(i), 0f, false, 0f, _rowAlpha[i] * alpha);
                    }

                    if (buttons > 0f)
                    {
                        bool held = UnityEngine.InputSystem.Mouse.current != null && UnityEngine.InputSystem.Mouse.current.leftButton.isPressed;
                        MenuStyle.Plate(restart, _buttonLit[0], held && hover == 0, 0f, buttons);
                        if (!Demo.Active)
                        {
                            MenuStyle.Plate(wander, _buttonLit[1], held && hover == 1, 0f, buttons);
                        }

                        MenuStyle.Plate(menu, _buttonLit[3], held && hover == 3, 0f, buttons);
                        if (HasWide)
                        {
                            MenuStyle.Plate(next, _buttonLit[2], held && hover == 2, 0f, buttons);
                        }
                    }

                    HudPainter.End();
                }

                HudPainter.Text(new Rect(0f, titleY - 50f * u, Screen.width, 100f * u), Title, MenuStyle.TitleSize, TextAnchor.MiddleCenter,
                    HudPainter.WithAlpha(HudPainter.Bone, alpha), FontStyle.Bold);
                for (int i = 0; i < _rowsIn; i++)
                {
                    Rect inside = MenuStyle.Inside(EnteringRow(i));
                    HudPainter.Text(inside, _summary[i].Label, SummaryTextSize, TextAnchor.MiddleLeft, HudPainter.WithAlpha(HudPainter.Bone, 0.9f * _rowAlpha[i] * alpha), FontStyle.Bold);
                    HudPainter.Text(inside, _summary[i].Value, SummaryTextSize, TextAnchor.MiddleRight, HudPainter.WithAlpha(HudPainter.Violet, _rowAlpha[i] * alpha), FontStyle.Bold);
                }

                MenuStyle.Text(restart, Loc.T("Volver a empezar", "Start again"), TextAnchor.MiddleCenter, _buttonLit[0], buttons, FontStyle.Bold);
                if (!Demo.Active)
                {
                    MenuStyle.Text(wander, Loc.T("Seguir paseando", "Keep wandering"), TextAnchor.MiddleCenter, _buttonLit[1], buttons, FontStyle.Bold);
                }
                else if (HasWide)
                {
                    MenuStyle.Text(next, Loc.T("Añadir a la lista de deseados", "Add to your wishlist"), TextAnchor.MiddleCenter, _buttonLit[2], buttons, FontStyle.Bold);
                }

                MenuStyle.Text(menu, Loc.T("Volver al menú", "Main menu"), TextAnchor.MiddleCenter, _buttonLit[3], buttons, FontStyle.Bold);
                HudPainter.Text(new Rect(0f, restart.yMax + 20f * u, Screen.width, 28f * u), Controls.Hint(Demo.Active
                        ? Loc.T("Aquí acaba la demo. Si vuelves a empezar, es de cero, sin almas ni mejoras.", "This is where the demo ends. Starting again is from scratch, with no souls or upgrades.")
                        : Loc.T("Se empieza de cero, sin almas ni mejoras. Si sigues paseando, la calle se queda vacía y a oscuras, y [Intro] vuelve a empezar.", "You start from scratch, with no souls or upgrades. If you keep wandering, the street stays empty and dark, and [Enter] starts again.")),
                    19f, TextAnchor.MiddleCenter, HudPainter.WithAlpha(HudPainter.BoneDim, 0.8f * buttons), FontStyle.Italic);
                if (_nextMap != null)
                {
                    MenuStyle.Text(next, $"{Loc.T("Siguiente mapa", "Next map")}: {_nextMap.Name}", TextAnchor.MiddleCenter, _buttonLit[2], buttons, FontStyle.Bold);
                    string there = _nextStarted
                        ? Loc.T("En el siguiente mapa sigues donde lo dejaste. Esta ciudad se queda guardada como está.", "On the next map you pick up where you left off. This city stays saved as it is.")
                        : Loc.T("El siguiente mapa también se empieza de cero. Esta ciudad se queda guardada como está.", "The next map also starts from scratch. This city stays saved as it is.");
                    HudPainter.Text(new Rect(0f, restart.yMax + 48f * u, Screen.width, 28f * u), there, 19f, TextAnchor.MiddleCenter, HudPainter.WithAlpha(HudPainter.BoneDim, 0.8f * buttons), FontStyle.Italic);
                }
            }

            // Los botones de verdad son invisibles: el dibujo va arriba.
            GUI.enabled = active;
            if (GUI.Button(restart, GUIContent.none, GUIStyle.none))
            {
                Restart();
            }

            if (!Demo.Active && GUI.Button(wander, GUIContent.none, GUIStyle.none))
            {
                KeepWandering();
            }

            if (HasWide && GUI.Button(next, GUIContent.none, GUIStyle.none))
            {
                PressWide();
            }

            if (GUI.Button(menu, GUIContent.none, GUIStyle.none))
            {
                GameFlow.ReturnToMenu();
            }

            GUI.enabled = true;
        }

        /// <summary>La fila mientras entra: llega desde la izquierda, como las fichas de las habilidades.</summary>
        private Rect EnteringRow(int row)
        {
            Rect rect = SummaryRow(row);
            float away = 1f - _rowAlpha[row];
            rect.x -= 26f * away * away * HudPainter.Unit;
            return rect;
        }

        private static float Fade(float time, float duration) => Mathf.Clamp01(time / duration);
    }
}
