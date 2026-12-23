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
    /// muertes por tu mano y por la marca, cadena más larga, mayor masacre en un segundo, racha de
    /// almas, mejoras y cuándo cayó cada cuarto de la ciudad. Desde ahí se puede volver a empezar
    /// (la calle se llena otra vez y amanece) o seguir paseando por la calle vacía.
    /// </summary>
    [DefaultExecutionOrder(70)]
    public sealed class GameEnding : MonoBehaviour
    {
        private enum Phase { Playing, Waiting, Sequence, Summary, Wandering, Restarting }

        private static CultureInfo Culture => Loc.Culture;
        private static readonly float[] Quarters = { 0.25f, 0.5f, 0.75f, 1f };

        [Tooltip("Segundos tras la última muerte antes de empezar la secuencia (para ver caer al último y el rótulo de la noche).")]
        [SerializeField, Min(0f)] private float delayAfterLastDeath = 4f;

        [SerializeField, Min(0.1f)] private float fadeToBlackTime = 3.5f;

        // Datos de la partida.
        private float _runStart;
        private int _byYou;
        private int _byMark;
        private int _longestChain;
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
        private string[] _summaryLines;

        public static GameEnding Instance { get; private set; }

        public bool IsOver => _phase != Phase.Playing;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateInstance()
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
            public int longestChain;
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
                longestChain = _longestChain,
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
            _longestChain = stats.longestChain;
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
            _longestChain = 0;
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
                    _longestChain = Mathf.Max(_longestChain, generation);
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
                    if (!Laboratorio.Active && CrowdCommands.TryGetPopulation(out CrowdPopulation population) && population.Spawned > 0 && population.Alive == 0)
                    {
                        SetPhase(Phase.Waiting);
                    }

                    break;

                case Phase.Waiting:
                    // Que caiga el último, lleguen sus almas y se vea el rótulo de la noche.
                    bool soulsLanded = SoulCollectFx.Instance == null || SoulCollectFx.Instance.Pending <= 0;
                    if ((Time.time - _lastDeathTime >= delayAfterLastDeath && soulsLanded) || _phaseTime > delayAfterLastDeath + 6f)
                    {
                        BuildSummary();
                        GameInput.Cinematic = true;
                        GameInput.MenuOpen = true;
                        Cursor.lockState = CursorLockMode.None;
                        Cursor.visible = true;
                        SetPhase(Phase.Sequence);
                    }

                    break;

                case Phase.Sequence:
                    _black = Mathf.Clamp01(_phaseTime / fadeToBlackTime);
                    if (_phaseTime > fadeToBlackTime + 4.5f)
                    {
                        SetPhase(Phase.Summary);
                    }

                    break;

                case Phase.Summary:
                    _black = Mathf.Lerp(1f, 0.74f, Mathf.Clamp01(_phaseTime / 4f)); // Detrás asoma la calle vacía.
                    break;

                case Phase.Wandering:
                    _black = Mathf.Clamp01(1f - _phaseTime / 2f);
                    UnityEngine.InputSystem.Keyboard keyboard = UnityEngine.InputSystem.Keyboard.current;
                    if (keyboard != null && keyboard.enterKey.wasPressedThisFrame)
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

        private void Restart()
        {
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
            float total = Time.time - _runStart;
            int upgradeLevels = 0;
            UpgradeSystem upgrades = UpgradeSystem.Instance;
            if (upgrades != null && upgrades.Catalog != null)
            {
                foreach (UpgradeDefinition upgrade in upgrades.Catalog.Upgrades)
                {
                    upgradeLevels += upgrade != null ? upgrades.GetLevel(upgrade) : 0;
                }
            }

            CrowdCommands.TryGetPopulation(out CrowdPopulation population);
            double souls = SoulBank.Instance != null ? SoulBank.Instance.TotalEarned : 0;
            int streak = SoulCollectFx.Instance != null ? SoulCollectFx.Instance.MaxStreak : 0;

            var lines = new List<string>
            {
                $"{Loc.T("Tiempo", "Time")}|{FormatTime(total)}",
                $"{Loc.T("Almas recogidas", "Souls collected")}|{GameHud.FormatAmount(souls)}",
                $"{Loc.T("Muertos", "Dead")}|{population.Spawned.ToString("N0", Culture)}",
                $"{Loc.T("Por tu mano", "By your hand")}|{_byYou.ToString("N0", Culture)}",
                $"{Loc.T("Por la marca", "By the mark")}|{_byMark.ToString("N0", Culture)}",
                $"{Loc.T("Cadena más larga", "Longest chain")}|{(_longestChain > 0 ? _longestChain + (_longestChain == 1 ? Loc.T(" eslabón", " link") : Loc.T(" eslabones", " links")) : "—")}",
                $"{Loc.T("Mayor masacre", "Biggest massacre")}|{_bestSecond.ToString("N0", Culture)} {Loc.T("en un segundo", "in one second")}",
                $"{Loc.T("Racha de almas", "Soul streak")}|{streak.ToString("N0", Culture)} {Loc.T("seguidas", "in a row")}",
                $"{Loc.T("Niveles de mejora", "Upgrade levels")}|{upgradeLevels.ToString("N0", Culture)}",
            };

            string[] quarterNames = Loc.English
                ? new[] { "A quarter of the city", "Half the city", "Three quarters", "The whole city" }
                : new[] { "Un cuarto de la ciudad", "Media ciudad", "Tres cuartos", "Toda la ciudad" };
            for (int i = 0; i < Quarters.Length; i++)
            {
                if (_quarterTimes[i] >= 0f)
                {
                    lines.Add($"{quarterNames[i]}|{FormatTime(_quarterTimes[i])}");
                }
            }

            _summaryLines = lines.ToArray();
        }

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
            if (_phase == Phase.Wandering && repaint && !FirstPersonPlayer.FreeCameraActive)
            {
                HudPainter.Text(new Rect(0f, Screen.height - 76f * u, Screen.width, 26f * u), Loc.T("[Intro] volver a empezar", "[Enter] start again"), 17f, TextAnchor.MiddleCenter,
                    HudPainter.WithAlpha(HudPainter.Bone, 0.6f), FontStyle.Italic);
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
                    HudPainter.Ornament(new Vector2(0.5f * Screen.width, y + 46f * u), 220f * u, HudPainter.WithAlpha(HudPainter.Violet, 0.5f * first));
                }

                HudPainter.End();
            }

            if (_phase == Phase.Sequence)
            {
                float start = fadeToBlackTime * 0.7f;
                float y = Screen.height * 0.4f;
                HudPainter.Text(new Rect(0f, y - 30f * u, Screen.width, 60f * u), Loc.T("La Gran Vía duerme.", "The Gran Vía sleeps."), 54f, TextAnchor.MiddleCenter,
                    HudPainter.WithAlpha(HudPainter.BoneWarm, Fade(_phaseTime - start, 1.2f)), FontStyle.Bold, 0f);
                CrowdCommands.TryGetPopulation(out CrowdPopulation population);
                HudPainter.Text(new Rect(0f, y + 64f * u, Screen.width, 34f * u), Loc.T($"{population.Spawned.ToString("N0", Culture)} almas. Ni una sola queda en pie.", $"{population.Spawned.ToString("N0", Culture)} souls. Not a single one left standing."),
                    25f, TextAnchor.MiddleCenter, HudPainter.WithAlpha(HudPainter.Bone, 0.8f * Fade(_phaseTime - start - 2f, 1.2f)), FontStyle.Italic, 0f);
            }
        }

        /// <summary>El resumen: humo de tinta como el del árbol, la lista de datos y dos botones (pergamino y tinta).</summary>
        private void DrawSummary(float alpha, bool repaint)
        {
            float u = HudPainter.Unit;
            float middle = 0.5f * Screen.width;
            float titleY = Mathf.Max(48f * u, Screen.height * 0.1f);
            float rowsTop = titleY + 104f * u;
            float rowStep = 34f * u;
            float buttonsTop = rowsTop + _summaryLines.Length * rowStep + 30f * u;
            var restart = new Rect(middle - 290f * u, buttonsTop, 270f * u, 54f * u);
            var wander = new Rect(middle + 20f * u, buttonsTop, 270f * u, 54f * u);
            bool active = alpha > 0.6f;
            Vector2 mouse = Event.current.mousePosition;
            float restartHover = active && restart.Contains(mouse) ? 1f : 0f;
            float wanderHover = active && wander.Contains(mouse) ? 1f : 0f;

            if (repaint)
            {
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
                    var skull = new Vector2(middle, titleY - 6f * u);
                    HudPainter.Sprite(TreeSprite.RuneRing, skull + new Vector2(0f, 30f * u), 300f * u, HudPainter.WithAlpha(HudPainter.Bone, 0.06f * alpha), now * 3f);
                    HudPainter.Ornament(new Vector2(middle, titleY + 66f * u), 260f * u, HudPainter.WithAlpha(HudPainter.Violet, 0.5f * alpha));
                    for (int i = 0; i < _summaryLines.Length; i++)
                    {
                        HudPainter.Sprite(TreeSprite.DiamondFace, new Vector2(middle, rowsTop + (i + 0.5f) * rowStep), 7f * u, HudPainter.WithAlpha(HudPainter.Bone, 0.35f * alpha));
                    }

                    // Volver a empezar: pergamino, como la ficha del árbol.
                    Rect lifted = new Rect(restart.x, restart.y - 2f * u * restartHover, restart.width, restart.height);
                    HudPainter.Glow(lifted.center + new Vector2(0f, 8f * u), new Vector2(lifted.width * 1.4f, lifted.height * 2f), HudPainter.WithAlpha(Color.black, 0.5f * alpha));
                    if (restartHover > 0f)
                    {
                        HudPainter.Glow(lifted.center, new Vector2(lifted.width * 1.6f, lifted.height * 2.6f), HudPainter.WithAlpha(HudPainter.Violet, 0.22f * alpha), 1f);
                    }

                    HudPainter.NineSlice(TreeSprite.Parchment, lifted, 26f, 18f * u, HudPainter.WithAlpha(Color.Lerp(HudPainter.Parchment, Color.white, 0.25f * restartHover), alpha));

                    // Seguir paseando: tinta con filo de hueso.
                    Rect liftedWander = new Rect(wander.x, wander.y - 2f * u * wanderHover, wander.width, wander.height);
                    HudPainter.Glow(liftedWander.center + new Vector2(0f, 8f * u), new Vector2(liftedWander.width * 1.4f, liftedWander.height * 2f), HudPainter.WithAlpha(Color.black, 0.5f * alpha));
                    HudPainter.NineSlice(TreeSprite.Badge, liftedWander, 40f, 0.5f * liftedWander.height, HudPainter.WithAlpha(HudPainter.MedalFace, 0.95f * alpha));
                    float inset = 0.5f * liftedWander.height;
                    HudPainter.Line(new Vector2(liftedWander.xMin + inset, liftedWander.yMax - 1f * u), new Vector2(liftedWander.xMax - inset, liftedWander.yMax - 1f * u), 1.4f * u,
                        HudPainter.WithAlpha(HudPainter.Bone, (0.4f + 0.4f * wanderHover) * alpha));
                    HudPainter.Line(new Vector2(liftedWander.xMin + inset, liftedWander.yMin + 1f * u), new Vector2(liftedWander.xMax - inset, liftedWander.yMin + 1f * u), 1f * u,
                        HudPainter.WithAlpha(HudPainter.Bone, (0.2f + 0.3f * wanderHover) * alpha));
                    HudPainter.End();
                }

                HudPainter.Text(new Rect(0f, titleY, Screen.width, 60f * u), Loc.T("La Gran Vía duerme", "The Gran Vía sleeps"), 54f, TextAnchor.MiddleCenter,
                    HudPainter.WithAlpha(HudPainter.BoneWarm, alpha), FontStyle.Bold, 0f);
                float columnWidth = 380f * u;
                for (int i = 0; i < _summaryLines.Length; i++)
                {
                    string line = _summaryLines[i];
                    int split = line.IndexOf('|');
                    float y = rowsTop + i * rowStep;
                    HudPainter.Text(new Rect(middle - 22f * u - columnWidth, y, columnWidth, rowStep), line.Substring(0, split), 21f, TextAnchor.MiddleRight,
                        HudPainter.WithAlpha(HudPainter.Bone, 0.62f * alpha), FontStyle.Italic, 0f);
                    HudPainter.Text(new Rect(middle + 22f * u, y, columnWidth + 80f * u, rowStep), line.Substring(split + 1), 22f, TextAnchor.MiddleLeft,
                        HudPainter.WithAlpha(HudPainter.Violet, alpha), FontStyle.Bold, 0f);
                }

                HudPainter.Text(new Rect(restart.x, restart.y - 2f * u * restartHover, restart.width, restart.height), Loc.T("Volver a empezar", "Start again"), 21f, TextAnchor.MiddleCenter,
                    HudPainter.WithAlpha(HudPainter.PenInk, alpha), FontStyle.Bold, 0f);
                HudPainter.Text(new Rect(wander.x, wander.y - 2f * u * wanderHover, wander.width, wander.height), Loc.T("Seguir paseando", "Keep wandering"), 21f, TextAnchor.MiddleCenter,
                    HudPainter.WithAlpha(Color.Lerp(HudPainter.Bone, HudPainter.BoneWarm, wanderHover), alpha), FontStyle.Bold, 0f);
                HudPainter.Text(new Rect(0f, buttonsTop + 72f * u, Screen.width, 24f * u), Loc.T("Si sigues paseando, la calle se queda vacía y a oscuras. [Intro] para volver a empezar.", "If you keep wandering, the street stays empty and dark. [Enter] to start again."),
                    16f, TextAnchor.MiddleCenter, HudPainter.WithAlpha(HudPainter.Bone, 0.5f * alpha), FontStyle.Italic, 0f);
            }

            // Los botones de verdad son invisibles: el dibujo va arriba.
            GUI.enabled = active;
            if (GUI.Button(restart, GUIContent.none, GUIStyle.none))
            {
                Restart();
            }

            if (GUI.Button(wander, GUIContent.none, GUIStyle.none))
            {
                KeepWandering();
            }

            GUI.enabled = true;
        }

        private static float Fade(float time, float duration) => Mathf.Clamp01(time / duration);
    }
}
