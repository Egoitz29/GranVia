using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using GranVia.Crowd;
using GranVia.Gameplay.Upgrades;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Capturas automáticas para revisar la interfaz sin jugar a mano (solo en el editor).
    ///
    /// La pide <c>GranVia.EditorTools.DevCaptureBridge</c>: lee un guion de Temp/GranViaCapture/request.txt,
    /// lo deja en SessionState y entra en Play. Aquí se espera a la multitud, se ejecuta el guion
    /// línea a línea (almas, mejoras, abrir el árbol, pasar el ratón, comprar, capturar...) y se sale
    /// de Play. Las capturas quedan en Temp/GranViaCapture.
    ///
    /// Mientras dura, la partida guardada ni se carga ni se escribe (<see cref="Active"/>).
    ///
    /// Órdenes del guion (una por línea; # comenta):
    ///   souls N · levels id=nivel id=nivel… · all N · kill N · open · close · wait S
    ///   hover id|root|none · buy id · point X Y (fracción de pantalla) · view X Y ZOOM · fit · shot nombre
    ///   ojos X Z GIRO CABECEO · cam X Y Z GIRO CABECEO · relativa DX DY DZ GIRO CABECEO (respecto al jugador)
    ///   oscuridad 0..1 (-1 = la real) · fps etiqueta · contar [N] (renderers activos y vistos, por malla) · ocultar TEXTO
    ///   sitio TEXTO [DISTANCIA] [ALTURA] [GIRO] (la cámara libre ante un sitio de la calle: fuente, quiosco, carrito…)
    ///   muestrario [DISTANCIA] (la cámara ante el muestrario de estilo, StyleShowcase)
    ///   pasos [SEGUNDOS] [RADIO] (pies que patinan y saltos del ciclo de andar) · asustar RADIO (huyen los cercanos)
    ///   muestrario DX DY DZ GIRO CABECEO (la cámara a esa distancia del centro del muestrario)
    ///   resolucion ANCHO ALTO (la aplica el puente a la vista Game antes de entrar en Play)
    ///   andar SEGUNDOS (anda hacia delante sin esperar) · tocar (el toque de la mano desnuda)
    /// </summary>
    public sealed class DevCapture : MonoBehaviour
    {
        public const string ScriptKey = "GranVia.Capture.Script";
        public const string Folder = "Temp/GranViaCapture";

        private readonly StringBuilder _log = new StringBuilder();
        private string _progressPath;

        /// <summary>Hay una captura en marcha: no se toca la partida guardada.</summary>
        public static bool Active
        {
            get
            {
#if UNITY_EDITOR
                return !string.IsNullOrEmpty(UnityEditor.SessionState.GetString(ScriptKey, string.Empty));
#else
                return false;
#endif
            }
        }

#if UNITY_EDITOR
        private static int _errorCount;

        /// <summary>Los errores de la consola van a errors.txt (no hay otra forma de verlos desde fuera).</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void CaptureErrors()
        {
            _errorCount = 0;
            Application.logMessageReceived -= OnLog;
            if (Active)
            {
                string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", Folder));
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(folder, "errors.txt"), string.Empty);
                Application.logMessageReceived += OnLog;

                // Con la pantalla bloqueada el editor cuenta como "en segundo plano": sin esto el juego no avanza.
                Application.runInBackground = true;
            }
        }

        private static void OnLog(string message, string stackTrace, LogType type)
        {
            if (type == LogType.Log || type == LogType.Warning || _errorCount >= 40)
            {
                return;
            }

            _errorCount++;
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", Folder));
            File.AppendAllText(Path.Combine(folder, "errors.txt"), $"[{type} frame {Time.frameCount}] {message}\n{stackTrace}\n");
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateInstance()
        {
            if (Active)
            {
                string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", Folder));
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(folder, "playmode.txt"), $"En Play: frame {Time.frameCount}\n");
                new GameObject(nameof(DevCapture)).AddComponent<DevCapture>();
            }
        }

        private IEnumerator Start()
        {
            string script = UnityEditor.SessionState.GetString(ScriptKey, string.Empty);
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", Folder));
            Directory.CreateDirectory(folder);
            _progressPath = Path.Combine(folder, "progress.txt");
            File.WriteAllText(_progressPath, string.Empty);
            Log($"Inicio: frame {Time.frameCount}, foco {Application.isFocused}, segundo plano {Application.runInBackground}");
            float nextReport = Time.realtimeSinceStartup + 5f;

            // Esperar a que exista la multitud y a que todo se haya creado.
            float deadline = Time.realtimeSinceStartup + 60f;
            while (Time.realtimeSinceStartup < deadline
                   && (!CrowdCommands.TryGetPopulation(out CrowdPopulation population) || population.Spawned <= 0
                       || UpgradeSystem.Instance == null || SoulBank.Instance == null || UpgradeTreeMenu.Instance == null))
            {
                if (Time.realtimeSinceStartup > nextReport)
                {
                    nextReport = Time.realtimeSinceStartup + 5f;
                    Log($"Esperando: frame {Time.frameCount}, población {(CrowdCommands.TryGetPopulation(out CrowdPopulation waiting) ? waiting.Spawned : -1)}, "
                        + $"mejoras {UpgradeSystem.Instance != null}, almas {SoulBank.Instance != null}, árbol {UpgradeTreeMenu.Instance != null}");
                }

                yield return null;
            }

            yield return new WaitForSeconds(1.5f);
            Log($"Pantalla {Screen.width}x{Screen.height}");

            foreach (string rawLine in script.Split('\n'))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith("#"))
                {
                    continue;
                }

                string[] parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                IEnumerator step = null;
                try
                {
                    step = Run(parts, folder);
                }
                catch (Exception exception)
                {
                    Log($"ERROR en «{line}»: {exception.Message}");
                }

                while (step != null)
                {
                    bool more;
                    try
                    {
                        more = step.MoveNext();
                    }
                    catch (Exception exception)
                    {
                        Log($"ERROR en «{line}»: {exception.Message}");
                        break;
                    }

                    if (!more)
                    {
                        break;
                    }

                    yield return step.Current;
                }
            }

            Log("Hecho");
            File.WriteAllText(Path.Combine(folder, "done.txt"), _log.ToString());
            yield return null;
            UnityEditor.EditorApplication.isPlaying = false;
        }

        private IEnumerator Run(string[] parts, string folder)
        {
            UpgradeTreeMenu menu = UpgradeTreeMenu.Instance;
            UpgradeSystem upgrades = UpgradeSystem.Instance;
            switch (parts[0].ToLowerInvariant())
            {
                case "souls":
                    double souls = double.Parse(parts[1], CultureInfo.InvariantCulture);
                    SoulBank.Instance.LoadState(souls, Math.Max(souls, SoulBank.Instance.TotalEarned));
                    break;

                case "levels":
                {
                    var progress = new UpgradeProgress();
                    for (int i = 1; i < parts.Length; i++)
                    {
                        string[] pair = parts[i].Split('=');
                        if (upgrades.Catalog.Find(pair[0]) == null)
                        {
                            Log($"No existe la mejora «{pair[0]}»");
                        }

                        progress.SetLevel(pair[0], int.Parse(pair[1], CultureInfo.InvariantCulture));
                    }

                    upgrades.LoadProgress(progress);
                    break;
                }

                case "all":
                {
                    int level = int.Parse(parts[1], CultureInfo.InvariantCulture);
                    var progress = new UpgradeProgress();
                    foreach (UpgradeDefinition upgrade in upgrades.Catalog.Upgrades)
                    {
                        if (upgrade != null)
                        {
                            progress.SetLevel(upgrade.Id, upgrade.HasMaxLevel ? Mathf.Min(level, upgrade.MaxLevel) : level);
                        }
                    }

                    upgrades.LoadProgress(progress);
                    break;
                }

                case "kill":
                    CrowdCommands.KillRandom(int.Parse(parts[1], CultureInfo.InvariantCulture));
                    break;

                case "segar": // Mata al peatón más cercano al centro de la pantalla y mide dónde cae su cuerpo.
                    yield return ReapOne();
                    break;

                case "arma": // arma 1..3
                    Arsenal.Instance.Select((WeaponId)int.Parse(parts[1], CultureInfo.InvariantCulture));
                    yield return new WaitForSeconds(0.8f);
                    break;

                case "disparar": // disparar SEGUNDOS (sin esperar a que acabe)
                    Arsenal.Instance.DebugFire(float.Parse(parts[1], CultureInfo.InvariantCulture));
                    break;

                case "granada":
                    Log($"granada: {Arsenal.Instance.ThrowGrenade()}");
                    break;

                case "explota": // explota METROS_DELANTE
                {
                    Transform eye = Camera.main.transform;
                    Vector3 ahead = Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized;
                    Arsenal.Instance.Blast(eye.position + ahead * float.Parse(parts[1], CultureInfo.InvariantCulture), Arsenal.Instance.BlastRadius, 10f);
                    break;
                }

                case "pulsar": // pulsar Digit2 | pulsar clic | pulsar clic 1.5 : entrada de verdad, como si la pulsara el jugador
                {
                    float hold = parts.Length > 2 ? float.Parse(parts[2], CultureInfo.InvariantCulture) : 0.05f;
                    Cursor.lockState = CursorLockMode.Locked;
                    yield return null;
                    var keyboard = UnityEngine.InputSystem.Keyboard.current;
                    var mouse = UnityEngine.InputSystem.Mouse.current;
                    if (parts[1] == "clic")
                    {
                        UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, new UnityEngine.InputSystem.LowLevel.MouseState().WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left));
                        yield return new WaitForSeconds(hold);
                        UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, new UnityEngine.InputSystem.LowLevel.MouseState());
                    }
                    else
                    {
                        var key = (UnityEngine.InputSystem.Key)System.Enum.Parse(typeof(UnityEngine.InputSystem.Key), parts[1]);
                        UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState(key));
                        yield return new WaitForSeconds(hold);
                        UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState());
                    }

                    yield return new WaitForSeconds(parts.Length > 3 ? float.Parse(parts[3], CultureInfo.InvariantCulture) : 0.6f);
                    Log($"pulsar {parts[1]}: ratón {Cursor.lockState}, arma {Arsenal.Instance.Current}, balas {Arsenal.Instance.GunInfo.ammo}, granadas {Arsenal.Instance.Grenades}");
                    break;
                }

                case "tajo":
                    FindAnyObjectByType<ScytheAttack>().StartSwing(Arsenal.Instance.View);
                    break;

                case "andar": // andar SEGUNDOS : el jugador anda hacia delante sin esperar (sin foco el teclado no llega al juego)
                    StartCoroutine(WalkForward(Number(parts[1])));
                    break;

                case "tocar": // el toque de la mano desnuda, sin objetivo
                    Log($"tocar: {(DeathArmView.Instance != null && DeathArmView.Instance.TryStartTouch(null) ? "sí" : "no")}");
                    break;

                case "efecto": // efecto sombra [SEGUNDOS] | efecto aura RADIO [INTERVALO] | efecto lento ESCALA | efecto pajaro [N] [DIST] (B7)
                    switch (parts[1])
                    {
                        case "sombra":
                            ShadowPower.Instance.DebugLaunch(parts.Length > 2 ? Number(parts[2]) : 6f);
                            break;
                        case "aura":
                            DeathAura.Instance.Radius = Number(parts[2]);
                            DeathAura.Instance.Interval = parts.Length > 3 ? Number(parts[3]) : 0.8f;
                            break;
                        case "lento":
                            Time.timeScale = Number(parts[2]);
                            break;
                        case "pajaro": // efecto pajaro [N] [DISTANCIA]: la cámara libre de lado junto a la paloma N
                            Transform bird = CityLife.DebugBird(parts.Length > 2 ? (int)Number(parts[2]) : 0);
                            if (bird != null)
                            {
                                float distance = parts.Length > 3 ? Number(parts[3]) : 1.2f;
                                Vector3 eye = bird.position + bird.right * distance + Vector3.up * (distance * 0.35f);
                                Vector3 look = (bird.position - eye).normalized;
                                FindAnyObjectByType<FirstPersonPlayer>().DebugCamera(eye, Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg, -Mathf.Asin(look.y) * Mathf.Rad2Deg);
                            }

                            break;
                        case "donde":
                            Transform view = Camera.main.transform;
                            Log($"cámara {view.position.x:0.0} {view.position.y:0.0} {view.position.z:0.0}, giro {view.eulerAngles.y:0} {view.eulerAngles.x:0}");
                            break;
                    }

                    break;

                case "cuerpos": // Velocidad y separación de los muñecos: para ver si algo sale disparado.
                    ReportBodies();
                    break;

                case "medirmuertes": // Cuánto se mueve el cuerpo al pasar de peatón a muñeco, según el paso en el que muere.
                    MeasureDeathJump();
                    break;

                case "pasos": // pasos [SEGUNDOS] [RADIO] : pies que patinan y saltos al repetir el ciclo (malla VAT de los cercanos).
                    yield return MeasureFootSlip(parts.Length > 1 ? Number(parts[1]) : 3f, parts.Length > 2 ? Number(parts[2]) : 30f);
                    break;

                case "asustar": // asustar RADIO : asusta a los que están cerca de la cámara (huyen corriendo).
                {
                    Vector3 eye = Camera.main.transform.position;
                    Log($"asustar: {CrowdCommands.Scare(new Unity.Mathematics.float3(eye.x, eye.y, eye.z), Number(parts[1]))}");
                    break;
                }

                case "matar": // matar DX DZ RADIO : mata a todos en un círculo respecto a los pies del jugador (lejos = muertes VAT).
                {
                    Vector3 center = FindAnyObjectByType<FirstPersonPlayer>().transform.position + new Vector3(Number(parts[1]), 0f, Number(parts[2]));
                    Log($"matar: {CrowdCommands.KillInRadius(new Unity.Mathematics.float3(center.x, center.y, center.z), Number(parts[3]))}");
                    break;
                }

                case "open":
                    menu.SetOpen(true);
                    break;

                case "close":
                    menu.SetOpen(false);
                    break;

                case "wait":
                    yield return new WaitForSeconds(float.Parse(parts[1], CultureInfo.InvariantCulture));
                    break;

                case "hover":
                    if (!menu.DebugHover(parts[1]))
                    {
                        Log($"hover: no se ve «{parts[1]}»");
                    }

                    break;

                case "buy":
                    Log($"buy {parts[1]}: {(menu.DebugBuy(parts[1]) ? "comprada" : "no se pudo")}");
                    break;

                case "point":
                    menu.DebugPointer(new Vector2(
                        float.Parse(parts[1], CultureInfo.InvariantCulture) * Screen.width,
                        float.Parse(parts[2], CultureInfo.InvariantCulture) * Screen.height));
                    break;

                case "view":
                    menu.DebugView(
                        new Vector2(float.Parse(parts[1], CultureInfo.InvariantCulture), float.Parse(parts[2], CultureInfo.InvariantCulture)),
                        float.Parse(parts[3], CultureInfo.InvariantCulture));
                    break;

                case "fit":
                    menu.FitView(true);
                    break;

                case "ojos":
                    if (!FindAnyObjectByType<FirstPersonPlayer>().DebugPlace(Number(parts[1]), Number(parts[2]), Number(parts[3]), Number(parts[4])))
                    {
                        Log("ojos: no hay suelo ahí");
                    }

                    break;

                case "cam":
                    FindAnyObjectByType<FirstPersonPlayer>().DebugCamera(
                        new Vector3(Number(parts[1]), Number(parts[2]), Number(parts[3])), Number(parts[4]), Number(parts[5]));
                    break;

                case "relativa": // relativa DX DY DZ GIRO CABECEO : cámara quieta respecto a los pies del jugador
                {
                    var player = FindAnyObjectByType<FirstPersonPlayer>();
                    player.DebugCamera(player.transform.position + new Vector3(Number(parts[1]), Number(parts[2]), Number(parts[3])),
                        Number(parts[4]), Number(parts[5]));
                    break;
                }

                case "muestrario": // muestrario [DISTANCIA] : la cámara delante del muestrario de estilo (StyleShowcase).
                {
                    float wait = Time.realtimeSinceStartup + 5f;
                    while ((StyleShowcase.Instance == null || !StyleShowcase.Instance.Placed) && Time.realtimeSinceStartup < wait)
                    {
                        yield return null;
                    }

                    if (StyleShowcase.Instance == null || !StyleShowcase.Instance.Placed)
                    {
                        Log("muestrario: no hay muestrario en la escena");
                        break;
                    }

                    Vector3 center = StyleShowcase.Instance.Center;
                    if (parts.Length > 5)
                    {
                        // muestrario DX DY DZ GIRO CABECEO : la cámara a esa distancia del centro del muestrario.
                        FindAnyObjectByType<FirstPersonPlayer>().DebugCamera(
                            center + new Vector3(Number(parts[1]), Number(parts[2]), Number(parts[3])), Number(parts[4]), Number(parts[5]));
                        break;
                    }

                    float distance = parts.Length > 1 ? Number(parts[1]) : 2.6f;
                    FindAnyObjectByType<FirstPersonPlayer>().DebugCamera(
                        center + new Vector3(-distance, 0.55f + 0.12f * distance, 0f), 90f, 12f);
                    break;
                }

                case "oscuridad":
                    CityAtmosphere.Instance.DebugDarkness(Number(parts[1]));
                    break;

                case "perfil":
                    yield return DevProfile.Measure(parts.Length > 1 ? parts[1] : "", Log);
                    break;

                case "interruptor":
                    Log(DevProfile.Toggle(parts[1]));
                    break;

                case "cargada": // Como al cargar una partida con tantos muertos.
                    SoulBank.Instance?.SuspendCounting(1f);
                    CrowdCommands.KillSilently((int)Number(parts[1]), 7u);
                    DeathList.Instance?.LoadState(5, 4);
                    break;

                case "poblacion": // poblacion N : llena la calle con N personas, solo para esta prueba.
                    UnityEngine.Object.FindAnyObjectByType<GranVia.Crowd.CrowdSimulationBootstrap>()?.RespawnPopulation((int)Number(parts[1]));
                    break;

                case "reiniciar":
                    GameEnding.Instance?.SendMessage("Restart");
                    break;

                case "titulo":
                    TitleCard.Instance?.Show();
                    break;

                case "encargo": // encargo 0..3 | encargo ok | encargo mal
                    if (parts[1] == "ok" || parts[1] == "mal")
                    {
                        DeathList.Instance?.DebugFinish(parts[1] == "ok");
                    }
                    else
                    {
                        DeathList.Instance?.DebugPropose((int)Number(parts[1]));
                    }

                    break;

                case "sitio": // sitio TEXTO [DISTANCIA] [ALTURA] [GIRO] : la cámara libre mirando al sitio de la calle cuyo nombre lleva TEXTO
                {
                    var street = FindAnyObjectByType<GranVia.Environment.StreetEnvironment>();
                    bool found = false;
                    foreach ((string name, Vector3 position) in street != null && street.Dresser != null
                                 ? street.Dresser.Spots : new System.Collections.Generic.List<(string, Vector3)>())
                    {
                        if (name.IndexOf(parts[1], StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            continue;
                        }

                        float distance = parts.Length > 2 ? Number(parts[2]) : 9f;
                        float height = parts.Length > 3 ? Number(parts[3]) : 2.2f;
                        float yaw = parts.Length > 4 ? Number(parts[4]) : 60f;
                        Vector3 eye = position - Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * distance + Vector3.up * height;
                        Vector3 look = (position + Vector3.up * 1.6f - eye).normalized;
                        FindAnyObjectByType<FirstPersonPlayer>().DebugCamera(eye, Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg, -Mathf.Asin(look.y) * Mathf.Rad2Deg);
                        Log($"sitio: {name} en {position.x:0.0} {position.z:0.0}");
                        found = true;
                        break;
                    }

                    if (!found)
                    {
                        Log($"sitio: no hay ninguno con «{parts[1]}»");
                    }

                    break;
                }

                case "contar": // contar [N] : renderers activos (y vistos por la cámara) agrupados por malla, los que más pesan primero.
                    Log(CountRenderers(parts.Length > 1 ? (int)Number(parts[1]) : 25));
                    break;

                case "ocultar": // ocultar TEXTO : apaga los renderers cuya malla lleva ese texto en el nombre (para medir lo que cuestan).
                {
                    int hidden = 0;
                    foreach (Renderer renderer in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                    {
                        Mesh mesh = renderer.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
                        if (renderer.enabled && mesh != null && mesh.name.Contains(parts[1]))
                        {
                            renderer.enabled = false;
                            hidden++;
                        }
                    }

                    Log($"ocultar {parts[1]}: {hidden}");
                    break;
                }

                case "fps":
                {
                    int frames = Time.frameCount;
                    float from = Time.realtimeSinceStartup;
                    yield return new WaitForSecondsRealtime(3f);
                    float elapsed = Time.realtimeSinceStartup - from;
                    Log($"FPS {(parts.Length > 1 ? parts[1] : "")}: {(Time.frameCount - frames) / elapsed:0.0}");
                    break;
                }

                case "resolucion":
                    break; // La aplica DevCaptureBridge antes de entrar en Play.

                case "shot":
                {
                    string path = Path.Combine(folder, parts[1] + ".png");
                    ScreenCapture.CaptureScreenshot(path);
                    // Se escribe al final del frame; si el editor no pinta (pantalla bloqueada), no esperar para siempre.
                    float giveUp = Time.realtimeSinceStartup + 6f;
                    while (!File.Exists(path) && Time.realtimeSinceStartup < giveUp)
                    {
                        yield return null;
                    }

                    Log(File.Exists(path) ? $"Captura {parts[1]}" : $"Captura {parts[1]}: NO se escribió (frame {Time.frameCount})");
                    break;
                }

                default:
                    Log($"Orden desconocida «{parts[0]}»");
                    break;
            }
        }

        private static float Number(string text) => float.Parse(text, CultureInfo.InvariantCulture);

        /// <summary>Para buscar qué llena el SRP Batcher: renderers activos por malla, cuántos ve la cámara y cuántos echan sombra.</summary>
        private static string CountRenderers(int top)
        {
            var groups = new System.Collections.Generic.Dictionary<string, (int all, int visible, int shadows, long triangles)>();
            int total = 0, visibleTotal = 0, shadowTotal = 0, lodGroups = 0;
            long visibleTriangles = 0;
            foreach (Renderer renderer in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!renderer.enabled || !renderer.gameObject.activeInHierarchy)
                {
                    continue;
                }

                Mesh mesh = renderer is MeshRenderer && renderer.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh
                    : renderer is SkinnedMeshRenderer skinned ? skinned.sharedMesh : null;
                string key = $"{renderer.GetType().Name}:{(mesh != null ? mesh.name : renderer.name)}";
                long triangles = 0;
                for (int sub = 0; mesh != null && sub < mesh.subMeshCount; sub++)
                {
                    triangles += (long)mesh.GetIndexCount(sub) / 3;
                }

                bool shadows = renderer.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off;
                groups.TryGetValue(key, out var entry);
                entry.all++;
                entry.visible += renderer.isVisible ? 1 : 0;
                entry.shadows += shadows ? 1 : 0;
                entry.triangles = triangles;
                groups[key] = entry;
                total++;
                visibleTotal += renderer.isVisible ? 1 : 0;
                shadowTotal += shadows ? 1 : 0;
                visibleTriangles += renderer.isVisible ? triangles : 0;
            }

            lodGroups = FindObjectsByType<LODGroup>(FindObjectsSortMode.None).Length;
            var sorted = new System.Collections.Generic.List<(string key, (int all, int visible, int shadows, long triangles) entry)>();
            foreach (var pair in groups)
            {
                sorted.Add((pair.Key, pair.Value));
            }

            sorted.Sort((a, b) => b.entry.visible.CompareTo(a.entry.visible));
            var text = new StringBuilder();
            text.AppendLine($"RENDERERS activos {total}, vistos {visibleTotal}, con sombra {shadowTotal}, LODGroups {lodGroups}, triángulos vistos {visibleTriangles:N0}");
            for (int i = 0; i < Mathf.Min(top, sorted.Count); i++)
            {
                var (key, entry) = sorted[i];
                text.AppendLine($"    {entry.visible,6} vistos / {entry.all,6} · sombra {entry.shadows,6} · {entry.triangles,6} tri  {key}");
            }

            return text.ToString();
        }

        /// <summary>Anda hacia delante a paso normal: mueve el CharacterController después del jugador, así su velocidad es la de andar.</summary>
        private static IEnumerator WalkForward(float seconds)
        {
            var controller = FindAnyObjectByType<FirstPersonPlayer>().GetComponent<CharacterController>();
            for (float end = Time.time + seconds; Time.time < end;)
            {
                yield return null;
                Vector3 ahead = Vector3.ProjectOnPlane(Camera.main.transform.forward, Vector3.up).normalized;
                controller.Move((ahead * 2.2f + Vector3.down * 2f) * Time.deltaTime);
            }
        }

        private void Log(string message)
        {
            _log.AppendLine($"[{Time.realtimeSinceStartup:0.0}] {message}");
            if (_progressPath != null)
            {
                File.AppendAllText(_progressPath, $"[{Time.realtimeSinceStartup:0.0}] {message}\n");
            }
        }
#endif

        private void ReportBodies()
        {
            int moving = 0, total = 0;
            float fastest = 0f, stretched = 0f, highest = 0f;
            foreach (CrowdRagdoll body in FindObjectsByType<CrowdRagdoll>(FindObjectsSortMode.None))
            {
                total++;
                moving += body.IsSimulating ? 1 : 0;
                fastest = Mathf.Max(fastest, body.MaxSpeed());
                foreach (Rigidbody part in body.Bodies)
                {
                    stretched = Mathf.Max(stretched, Vector3.Distance(part.position, body.Hips.position));
                }

                highest = Mathf.Max(highest, body.Hips.position.y - Camera.main.transform.position.y);
            }

            Log($"cuerpos: {total} muñecos, {moving} en movimiento, máximo {fastest:0.0} m/s, parte más lejana de su cadera {stretched:0.00} m, el más alto {highest:0.0} m sobre la vista");
        }

        private IEnumerator ReapOne()
        {
            Transform view = Camera.main.transform;
            Unity.Entities.Entity agent = Unity.Entities.Entity.Null;
            for (float offset = 0f; offset < 25f && agent == Unity.Entities.Entity.Null; offset += 1f)
            {
                CrowdCommands.TryPickAgent(new Ray(view.position, Quaternion.AngleAxis(offset, Vector3.up) * view.forward), 12f, out agent, out _);
            }

            if (!CrowdCommands.TryGetLivingAgentPosition(agent, out Unity.Mathematics.float3 before) || !CrowdCommands.Kill(agent))
            {
                Log("segar: nadie a tiro");
                yield break;
            }

            var used = new System.Collections.Generic.HashSet<CrowdRagdoll>(FindObjectsByType<CrowdRagdoll>(FindObjectsSortMode.None));
            CrowdRagdoll body = null;
            for (int frame = 1; frame <= 400; frame++)
            {
                yield return null;
                if (body == null)
                {
                    foreach (CrowdRagdoll candidate in FindObjectsByType<CrowdRagdoll>(FindObjectsSortMode.None))
                    {
                        body = used.Contains(candidate) ? body : candidate;
                    }

                    if (body != null) Log($"segar: muñeco en el fotograma {frame}, cadera a {Flat(body.Hips.position, before):0.00} m de los pies");
                }
                else if (frame == 60 || frame == 400)
                {
                    Log($"segar: fotograma {frame}, cadera a {Flat(body.Hips.position, before):0.00} m");
                }
            }
        }

        private static float Flat(Vector3 a, Unity.Mathematics.float3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        /// <summary>Posiciones VAT de un nivel de detalle, leídas de su textura (como las lee el shader).</summary>
        private sealed class VatPositions
        {
            private readonly Color[] _pixels;
            private readonly int _textureWidth;
            private readonly int _width;
            private readonly int _rows;
            public readonly int VertexCount;
            public readonly int WalkCount;
            public readonly Vector4 WalkStarts;
            public readonly Vector4 WalkFrames;

            public VatPositions(Material material, Mesh mesh)
            {
                var texture = (Texture2D)material.GetTexture("_VatPositionTex");
                _pixels = texture.GetPixels();
                _textureWidth = texture.width;
                _width = (int)material.GetFloat("_VatTextureWidth");
                _rows = (int)material.GetFloat("_VatRowsPerFrame");
                VertexCount = mesh.vertexCount;
                WalkCount = Mathf.Max(1, (int)material.GetFloat("_VatWalkClipCount"));
                WalkStarts = material.GetVector("_VatWalkStartFrames");
                WalkFrames = material.GetVector("_VatWalkFrameCounts");
                if (material.GetFloat("_VatWalkClipCount") < 1f)
                {
                    WalkStarts = Vector4.zero;
                    WalkFrames = new Vector4(material.GetFloat("_VatFrameCount"), 0f, 0f, 0f);
                }
            }

            public Vector3 Get(int frame, int vertex)
            {
                Color c = _pixels[(frame * _rows + vertex / _width) * _textureWidth + vertex % _width];
                return new Vector3(c.r, c.g, c.b);
            }

            /// <summary>Vértice en la fase de andar dada, con el mismo reparto de fotogramas y la misma mezcla que el shader.</summary>
            public Vector3 Walk(int clip, float phase, int vertex)
            {
                clip = Mathf.Clamp(clip, 0, WalkCount - 1);
                int count = Mathf.Max((int)WalkFrames[clip], 1);
                int start = (int)WalkStarts[clip];
                float position = (phase - Mathf.Floor(phase)) * count;
                int frame = (int)position % count;
                return Vector3.Lerp(Get(start + frame, vertex), Get(start + (frame + 1) % count, vertex), position - Mathf.Floor(position));
            }
        }

        /// <summary>
        /// Reconstruye en la CPU la malla de los peatones vivos cercanos a la cámara (su fase y su andar, como el shader)
        /// y mide cuánto se desliza sobre el suelo el pie apoyado frente a lo que avanza el peatón: 0 % = no patina.
        /// Antes, en los tres niveles de detalle, el salto de cada andar al repetir el ciclo frente a su paso normal.
        /// </summary>
        private IEnumerator MeasureFootSlip(float seconds, float radius)
        {
            CrowdRenderConfig config = Resources.FindObjectsOfTypeAll<CrowdRenderConfig>()[0];
            CrowdAnimationProfile profile = config.AnimationProfile;
            var levels = new System.Collections.Generic.List<(string name, VatPositions vat)>();
            if (profile.HasNearLevel) levels.Add(("cerca", new VatPositions(profile.NearMaterial, profile.NearMesh)));
            levels.Add(("medio", new VatPositions(profile.Material, profile.Mesh)));
            if (profile.HasLowLevel) levels.Add(("lejos", new VatPositions(profile.LowMaterial, profile.LowMesh)));

            foreach ((string name, VatPositions vat) in levels)
            {
                var line = new StringBuilder($"pasos: ciclo {name} ({vat.VertexCount} vértices):");
                for (int clip = 0; clip < vat.WalkCount; clip++)
                {
                    int start = (int)vat.WalkStarts[clip];
                    int count = (int)vat.WalkFrames[clip];
                    float maxStep = 0f, wrap = 0f;
                    for (int f = 0; f < count; f++)
                    {
                        float step = 0f;
                        for (int v = 0; v < vat.VertexCount; v++)
                        {
                            step = Mathf.Max(step, Vector3.Distance(vat.Get(start + f, v), vat.Get(start + (f + 1) % count, v)));
                        }

                        if (f == count - 1) wrap = step;
                        else maxStep = Mathf.Max(maxStep, step);
                    }

                    line.Append($" andar {clip}: al repetir {wrap * 100f:0.0} cm, paso máximo {maxStep * 100f:0.0} cm;");
                }

                Log(line.ToString());
            }

            VatPositions near = levels[0].vat;
            Vector3 eye = Camera.main.transform.position;
            var samples = new System.Collections.Generic.List<CrowdCommands.AnimationSample>();
            int[] clipCounts = new int[4];
            CrowdCommands.SampleLivingAnimations(new Unity.Mathematics.float3(eye.x, eye.y, eye.z), radius, 40, samples, clipCounts);
            Log($"pasos: vivos por andar (0 normal, 1 cansino, 2 brioso, 3 huida): {string.Join(" / ", clipCounts)}; midiendo {samples.Count} a menos de {radius:0} m");

            // Por andar: deslizamiento del pie apoyado / avance del peatón, en cada fotograma con apoyo. Cada pie por su
            // lado (x del modelo), y cuenta el que menos se mueve: el otro puede estar despegando la puntera.
            var ratios = new System.Collections.Generic.List<float>[4];
            var speeds = new System.Collections.Generic.List<float>[4];
            for (int i = 0; i < 4; i++)
            {
                ratios[i] = new System.Collections.Generic.List<float>();
                speeds[i] = new System.Collections.Generic.List<float>();
            }

            var previous = new System.Collections.Generic.Dictionary<Unity.Entities.Entity, (CrowdCommands.AnimationSample sample, Vector3[] world, bool[] contact)>();
            var side = new bool[near.VertexCount];
            for (int v = 0; v < near.VertexCount; v++)
            {
                side[v] = near.Get(0, v).x > 0f;
            }

            var slips = new[] { new System.Collections.Generic.List<float>(), new System.Collections.Generic.List<float>() };

            // Referencia: un peatón ideal que va recto a la velocidad natural de cada andar. Lo que mida es del propio
            // pie (que rueda sobre el talón y la bola); lo que la multitud dé de más, de girar y de cambiar de ritmo.
            var ideal = new StringBuilder("pasos: ideal (recto, a su velocidad):");
            for (int clip = 0; clip < near.WalkCount; clip++)
            {
                float cyclesPerMeter = 1f / Mathf.Max(profile.WalkCycleDistance(clip), 0.05f);
                float speed = profile.WalkNaturalSpeed(clip);
                const float Step = 1f / 60f;
                var idealRatios = new System.Collections.Generic.List<float>();
                Vector3[] lastWorld = null;
                bool[] lastContact = null;
                int steps = Mathf.CeilToInt(1f / (speed * cyclesPerMeter * Step));
                for (int k = 0; k <= steps; k++)
                {
                    var world = new Vector3[near.VertexCount];
                    var contact = new bool[near.VertexCount];
                    PoseVertices(near, clip, speed * k * Step * cyclesPerMeter, new Vector3(0f, 0f, speed * k * Step), Quaternion.identity, 1f, world, contact);
                    if (lastWorld != null)
                    {
                        float planted = PlantedSlip(world, contact, lastWorld, lastContact, side, slips);
                        if (planted < float.MaxValue)
                        {
                            idealRatios.Add(planted / (speed * Step));
                        }
                    }

                    lastWorld = world;
                    lastContact = contact;
                }

                ideal.Append($" andar {clip}: {SlipSummary(idealRatios)};");
            }

            Log(ideal.ToString());
            int teleports = 0;
            int switches = 0;
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end)
            {
                yield return null;
                float deltaTime = Mathf.Max(Time.deltaTime, 1e-4f);
                foreach (CrowdCommands.AnimationSample first in samples)
                {
                    if (!CrowdCommands.TryGetAnimationSample(first.Agent, out CrowdCommands.AnimationSample now))
                    {
                        previous.Remove(first.Agent);
                        continue;
                    }

                    var world = new Vector3[near.VertexCount];
                    var contact = new bool[near.VertexCount];
                    PoseVertices(near, now.WalkClip, now.Phase, now.Position, now.Rotation, now.Scale, world, contact);
                    if (previous.TryGetValue(now.Agent, out var before))
                    {
                        if (before.sample.WalkClip != now.WalkClip)
                        {
                            switches++;
                        }
                        else
                        {
                            float advance = new Vector2(now.Position.x - before.sample.Position.x, now.Position.z - before.sample.Position.z).magnitude;
                            float planted = PlantedSlip(world, contact, before.world, before.contact, side, slips);
                            int clip = Mathf.Clamp(now.WalkClip, 0, 3);
                            float speed = advance / deltaTime;
                            if (speed > 6f)
                            {
                                teleports++; // Ha reaparecido en otro sitio.
                            }
                            else if (planted < float.MaxValue && speed > 0.3f)
                            {
                                ratios[clip].Add(planted / advance);
                                speeds[clip].Add(speed);
                            }
                        }
                    }

                    previous[now.Agent] = (now, world, contact);
                }
            }

            for (int clip = 0; clip < 4; clip++)
            {
                if (ratios[clip].Count == 0)
                {
                    continue;
                }

                speeds[clip].Sort();
                Log($"pasos: andar {clip}: {ratios[clip].Count} fotogramas con apoyo, mediana {speeds[clip][speeds[clip].Count / 2]:0.00} m/s; " +
                    $"el pie apoyado se desliza respecto a lo que avanza: {SlipSummary(ratios[clip])}");
            }

            Log($"pasos: {switches} cambios de andar y {teleports} reapariciones durante la medida");
        }

        /// <summary>Malla VAT de un peatón en el mundo y qué vértices tocan el suelo (a menos de 4 mm).</summary>
        private static void PoseVertices(VatPositions vat, int clip, float phase, Vector3 feet, Quaternion rotation, float scale,
            Vector3[] world, bool[] contact)
        {
            for (int v = 0; v < vat.VertexCount; v++)
            {
                Vector3 local = vat.Walk(clip, phase, v);
                contact[v] = local.y < 0.004f;
                world[v] = feet + rotation * (local * scale);
            }
        }

        /// <summary>
        /// Cuánto se ha movido en el suelo el pie apoyado entre dos poses: la mediana de los vértices que tocan el suelo
        /// en las dos, por pie, y el pie que menos (el otro puede estar despegando). float.MaxValue si no apoya ninguno.
        /// </summary>
        private static float PlantedSlip(Vector3[] world, bool[] contact, Vector3[] lastWorld, bool[] lastContact, bool[] side,
            System.Collections.Generic.List<float>[] slips)
        {
            slips[0].Clear();
            slips[1].Clear();
            for (int v = 0; v < world.Length; v++)
            {
                if (contact[v] && lastContact[v])
                {
                    slips[side[v] ? 1 : 0].Add(new Vector2(world[v].x - lastWorld[v].x, world[v].z - lastWorld[v].z).magnitude);
                }
            }

            float planted = float.MaxValue;
            foreach (System.Collections.Generic.List<float> foot in slips)
            {
                if (foot.Count >= 3)
                {
                    foot.Sort();
                    planted = Mathf.Min(planted, foot[foot.Count / 2]);
                }
            }

            return planted;
        }

        private static string SlipSummary(System.Collections.Generic.List<float> ratios)
        {
            if (ratios.Count == 0)
            {
                return "sin apoyos";
            }

            ratios.Sort();
            float mean = 0f;
            foreach (float ratio in ratios) mean += ratio;
            mean /= ratios.Count;
            return $"media {mean * 100f:0.0} %, mediana {ratios[ratios.Count / 2] * 100f:0.0} %, percentil 90 {ratios[(int)(ratios.Count * 0.9f)] * 100f:0.0} %";
        }

        private void MeasureDeathJump()
        {
            var config = Resources.FindObjectsOfTypeAll<CrowdRenderConfig>()[0];
            CrowdAnimationProfile profile = config.AnimationProfile;
            var vat = new VatPositions(profile.NearMaterial, profile.NearMesh);
            var feet = new Vector3(3f, 200f, -7f);
            Quaternion rotation = Quaternion.Euler(0f, 35f, 0f);
            const float Scale = 1.1f;
            // En cada andar (el ragdoll arranca desde el que llevaba el peatón), unos cuantos fotogramas.
            for (int walk = 0; walk < vat.WalkCount; walk++)
            for (int f = 0; f < (int)vat.WalkFrames[walk]; f += 6)
            {
                // Caja del peatón vivo en ese fotograma.
                var living = new Bounds();
                for (int v = 0; v < vat.VertexCount; v++)
                {
                    Vector3 point = feet + rotation * (vat.Get((int)vat.WalkStarts[walk] + f, v) * Scale);
                    if (v == 0) living = new Bounds(point, Vector3.zero);
                    else living.Encapsulate(point);
                }

                CrowdRagdoll ragdoll = Instantiate(config.RagdollPrefab);
                ragdoll.Activate(feet, rotation, Scale, (float)f / vat.WalkFrames[walk], Vector3.zero, Vector3.zero, Color.white, walk);
                var dead = new Bounds();
                bool first = true;
                foreach (SkinnedMeshRenderer skinned in ragdoll.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    var mesh = new Mesh();
                    skinned.BakeMesh(mesh, true);
                    foreach (Vector3 vertex in mesh.vertices)
                    {
                        Vector3 point = skinned.transform.position + skinned.transform.rotation * vertex;
                        if (first) dead = new Bounds(point, Vector3.zero);
                        else dead.Encapsulate(point);
                        first = false;
                    }

                    Destroy(mesh);
                }

                // El centro en planta y los pies (arriba no: el muerto va sin sombrero en esta medida).
                Vector3 jump = dead.center - living.center;
                jump.y = dead.min.y - living.min.y;
                Log($"andar {walk}, fotograma {f}: salto {new Vector2(jump.x, jump.z).magnitude * 100f:0.0} cm en planta, {jump.y * 100f:0.0} cm en altura");
                Destroy(ragdoll.gameObject);
            }
        }
    }
}
