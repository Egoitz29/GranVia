using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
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
    ///   grabar NOMBRE [FPS] [hud] · parar · mover X Y Z GIRO CABECEO SEGUNDOS [fijo] · mirar GRADOS SEGUNDOS · anochecer DE A SEGUNDOS (planos para vídeo, DevFilm)
    ///   muestrario [DISTANCIA] (la cámara ante el muestrario de estilo, StyleShowcase)
    ///   asustar RADIO (huyen los cercanos) · reparto (vivos por tramo de calle, para ver si se forman tapones)
    ///   muestrario DX DY DZ GIRO CABECEO (la cámara a esa distancia del centro del muestrario)
    ///   resolucion ANCHO ALTO (la aplica el puente a la vista Game antes de entrar en Play)
    ///   andar SEGUNDOS (anda hacia delante sin esperar) · tocar (el toque de la mano desnuda)
    ///   toque (el toque del dedo, con su mancha de tinta, al peatón más cercano al centro de la pantalla)
    ///   partir [DISTANCIA] [GRADOS] (la cámara de lado ante el peatón más cercano y un tajo que lo parte en dos)
    ///   rafaga NOMBRE [N] (N fotogramas seguidos: para ver parpadeos)
    ///   retrato [DISTANCIA] [GIRO] [CABECEO] [SALTAR] [ALTURA] (ante un peatón que viene de frente, la mano le toca el pecho)
    ///   plaga [mucha|poca|paredes] [DISTANCIA] [ALTURA] (solo en el laboratorio: el báculo en la mano; ante mucha o poca gente, y dispara)
    ///   foto NOMBRE [ANCHO] [ALTO] (la cámara con los brazos, sin HUD, a ese tamaño)
    ///   despiece [ETIQUETA] [ALTURA] (muertos y reventados en trozos desde la última vez; con ALTURA, la cámara los mira desde arriba) · iman (lanza el imán de almas)
    ///   cascadas N [DISTANCIA] (sombras del sol) · camara NOMBRE on|off · seguridad [debugger on|off] [fugas on|off] (para medir A/B)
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
                DontDestroyOnLoad(new GameObject(nameof(DevCapture)).AddComponent<DevCapture>().gameObject); // Sigue al pasar del menú a un mapa.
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
            while (Time.realtimeSinceStartup < deadline && MainMenu.Instance == null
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
                case "menu": // menu partida N MUERTOS [TOTAL] (de mentira; -1 = sin partida) | menu entrar N [ya] | menu volver [ya] (con «ya», sin esperar) | menu fondo N [MUERTOS] (la calle de verdad detrás) | menu portada|mapas|borrar|ajustes [N] : el menú de inicio (abrir antes su escena)
                    if (parts[1] == "aceptar") // La opción que está elegida.
                    {
                        MainMenu.Instance.DebugAccept();
                        yield return null;
                        while (GameFlow.Busy)
                        {
                            yield return null;
                        }
                    }
                    else if (parts[1] == "partida")
                    {
                        MainMenu.Instance.DebugGame((int)Number(parts[2]), (int)Number(parts[3]), parts.Length > 4 ? (int)Number(parts[4]) : 50000);
                    }
                    else if (parts[1] == "fondo")
                    {
                        MainMenu.Instance.DebugBackdrop((int)Number(parts[2]));
                        while (!MainMenu.Instance.BackdropShown)
                        {
                            yield return null;
                        }

                        if (parts.Length > 3)
                        {
                            CrowdCommands.KillSilently((int)Number(parts[3]), 1u);
                            yield return new WaitForSecondsRealtime(1f);
                            CityAtmosphere.Instance?.SnapToCurrent();
                        }
                    }
                    else if (parts[1] == "prestigio") // menu prestigio ARMA : en el menú de prestigio ya abierto, el arma ARMA (0..7)
                    {
                        PrestigeMenu.DebugCard((int)Number(parts[2]));
                        if (parts.Length > 3) // menu prestigio ARMA comprar : la compra y entra en el mapa, también con el editor sin foco
                        {
                            PrestigeMenu.DebugBuyAndGo();
                        }
                    }
                    else if (parts[1] == "dial") // menu dial ARMA : en el de prestigio, señala esa ficha, como al pasar el ratón (-1, ninguna)
                    {
                        PrestigeMenu.DebugPoint((int)Number(parts[2]));
                    }
                    else if (parts[1] == "comprar") // menu comprar : en el de prestigio, compra la del arma elegida, sin salir
                    {
                        PrestigeMenu.DebugBuy();
                    }
                    else if (parts[1] == "pestaña") // menu pestaña : con el árbol abierto, del árbol al prestigio y al revés
                    {
                        menu.ToggleTab();
                    }
                    else if (parts[1] == "siguiente") // menu siguiente : en el resumen final, el botón del siguiente mapa
                    {
                        GameEnding.Instance.DebugNext();
                    }
                    else if (parts[1] == "entrar" || parts[1] == "volver")
                    {
                        if (parts[1] == "entrar")
                        {
                            GameFlow.EnterMap(GameMap.All[(int)Number(parts[2])], 0f, false);
                        }
                        else
                        {
                            GameFlow.ReturnToMenu();
                        }

                        while (GameFlow.Busy && parts[parts.Length - 1] != "ya")
                        {
                            yield return null;
                        }
                    }
                    else
                    {
                        MainMenu.Instance.DebugShow(parts[1], parts.Length > 2 ? (int)Number(parts[2]) : 0);
                    }

                    yield return new WaitForSecondsRealtime(1f);
                    break;

                case "escribir": // escribir TEXTO : como si se tecleara
                    foreach (char letter in parts[1])
                    {
                        UnityEngine.InputSystem.InputSystem.QueueTextEvent(UnityEngine.InputSystem.Keyboard.current, letter);
                        yield return null;
                    }

                    yield return new WaitForSecondsRealtime(0.6f);
                    break;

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

                case "gratis": // gratis on|off : en el laboratorio, las armas de prueba sin comprarlas (en las capturas, encendido)
                    Laboratorio.FreeWeapons = parts[1] == "on";
                    break;

                case "prestigio": // prestigio 0..8 | paris | arbol cero|lleno | panel on/off | atacar SEGUNDOS [GIRO] (usa el arma que se lleve, girando a GIRO grados/s) | informe [ETIQUETA] : (laboratorio) la habilidad de prestigio y su arma; o cuántos ha matado
                    if (parts[1] == "paris")
                    {
                        Laboratorio.Instance.StartLikeParis();
                    }
                    else if (parts[1] == "trompeta") // trompeta N: cada granada junta a la gente de N
                    {
                        Prestige.Values.TrumpetWorth = Number(parts[2]);
                    }
                    else if (parts[1] == "arbol")
                    {
                        Laboratorio.Instance.SetTree(parts[2] == "lleno");
                    }
                    else if (parts[1] == "panel")
                    {
                        Laboratorio.Instance.SetPanel(parts[2] == "on");
                    }
                    else if (parts[1] == "atacar")
                    {
                        StartCoroutine(PrestigeAttack(Number(parts[2]), parts.Length > 3 ? Number(parts[3]) : 30f));
                    }
                    else if (parts[1] == "informe")
                    {
                        PrestigeRunner runner = PrestigeRunner.Instance;
                        Log($"prestigio {Prestige.Name(Prestige.Current)} {(parts.Length > 2 ? parts[2] : string.Empty)}: {runner.Kills} muertos, {runner.PerMinute:0}/min, {runner.MostAtOnce} en un fotograma como mucho. Arma: {Arsenal.Instance.Current}. {runner.Status()}");
                    }
                    else
                    {
                        Laboratorio.Instance.ChoosePrestige((PrestigeSkill)int.Parse(parts[1], CultureInfo.InvariantCulture));
                    }

                    break;

                case "demo": // demo on|off : las reglas de la demo (en las capturas, apagadas)
                    Demo.Force(parts[1] == "on");
                    UpgradeSystem.Instance?.LoadProgress(UpgradeSystem.Instance.Progress); // Para que el árbol se entere.
                    break;

                case "mejoras": // mejoras : los niveles que hay puestos ahora
                    Log($"mejoras: {UpgradeSystem.Instance.Progress.ToJson()}");
                    break;

                case "kill":
                    CrowdCommands.KillRandom(int.Parse(parts[1], CultureInfo.InvariantCulture));
                    break;

                case "toque": // toque [DISTANCIA]: el toque del dedo (mancha de tinta) al peatón más cercano al centro de la pantalla; con distancia, la cámara se le acerca antes
                    TouchOne(parts.Length > 1 ? Number(parts[1]) : 0f);
                    break;

                case "segar": // Mata al peatón más cercano al centro de la pantalla y mide dónde cae su cuerpo.
                    yield return ReapOne();
                    break;

                case "arma": // arma 1..3 [ESPERA] (por defecto 0,8 s; 0 para capturar mientras la saca)
                    Arsenal.Instance.Select((WeaponId)int.Parse(parts[1], CultureInfo.InvariantCulture));
                    yield return new WaitForSeconds(parts.Length > 2 ? float.Parse(parts[2], CultureInfo.InvariantCulture) : 0.8f);
                    break;

                case "manchadas": // manchadas : la sangre que lleva cada arma (para ponerla, «manchar»)
                {
                    WeaponView view = Arsenal.Instance.View;
                    Log($"manchadas: guadaña {view.Scythe.BloodLevel}, motosierra {view.Chainsaw.BloodLevel}, cuchillo {view.Knife.BloodLevel}");
                    break;
                }

                case "disparar": // disparar SEGUNDOS (sin esperar a que acabe)
                    Arsenal.Instance.DebugFire(float.Parse(parts[1], CultureInfo.InvariantCulture));
                    break;

                case "granada":
                    Log($"granada: {Arsenal.Instance.ThrowGrenade()}");
                    break;

                case "bandada": // bandada [INTERVALO] : enciende la bandada de la Muerte (0 la apaga; sin número, como esté) y dice cuántos ha cazado
                    if (parts.Length > 1)
                    {
                        CityLife.HuntEnabled = Number(parts[1]) > 0f;
                        CityLife.HuntInterval = Mathf.Max(0.2f, Number(parts[1]));
                    }

                    Log($"bandada: {(CityLife.HuntEnabled ? $"cada {CityLife.HuntInterval:0.0} s" : "apagada")}, cazados {CityLife.HuntKills}");
                    break;

                case "oleada": // oleada [NIVEL] : (con NIVEL, como si estuviera comprada a ese nivel) lanza la bandada entera hacia delante, como con su tecla (antes: bandada N y esperar 3 s); dice si ha salido y los muertos de la anterior
                    if (parts.Length > 1)
                    {
                        CityLife.ApplyCharge((int)Number(parts[1]), 1f, 0);
                    }

                    Log($"oleada: la anterior {CityLife.LastChargeKills} muertos, sale {CityLife.TryCharge(Arsenal.Instance.View.Eye)}");
                    break;

                case "recargar": // recargar : las mejoras compradas van al texto de la partida guardada y vuelven, como al guardar y cargar
                {
                    string saved = upgrades.Progress.ToJson();
                    upgrades.LoadProgress(new UpgradeProgress());
                    Log($"recargar: en blanco, bandada {(CityLife.HuntEnabled ? "encendida" : "apagada")}");
                    upgrades.LoadProgress(UpgradeProgress.FromJson(saved));
                    Log($"recargar: {saved}, bandada {(CityLife.HuntEnabled ? "encendida" : "apagada")}");
                    break;
                }

                case "volver": // volver X Z : guarda dónde está el jugador, lo lleva a X Z y lo devuelve, como al salir y volver a entrar
                {
                    var player = FindAnyObjectByType<FirstPersonPlayer>();
                    string saved = JsonUtility.ToJson(player.CurrentPlace);
                    player.DebugPlace(Number(parts[1]), Number(parts[2]), 0f, 0f);
                    yield return new WaitForSeconds(0.5f);
                    string away = JsonUtility.ToJson(player.CurrentPlace);
                    player.ReturnTo(JsonUtility.FromJson<PlayerPlace>(saved));
                    yield return new WaitForSeconds(0.5f);
                    Log($"volver: guardado {saved}, fuera {away}, de vuelta {JsonUtility.ToJson(player.CurrentPlace)}, altura {player.transform.position.y:0.00}");
                    break;
                }

                case "idioma": // idioma : cambia entre español e inglés (se queda guardado: llamarla otra vez al acabar)
                    Loc.Toggle();
                    Log($"idioma: {Loc.LanguageName}");
                    break;

                case "bumeran": // bumeran [CABECEO] : lanza la guadaña búmeran hacia delante (cabeceo en grados, + hacia abajo) y dice cuántos lleva cortados
                {
                    Transform eye = Arsenal.Instance.View.Eye;
                    float pitch = parts.Length > 1 ? Number(parts[1]) : 0f;
                    Vector3 direction = Quaternion.AngleAxis(pitch, eye.right) * Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized;
                    GameObject model = Arsenal.Instance.View.CloneScythe(out Vector3 tip, out Vector3 heel, out Bounds bounds);
                    Lab.ScytheBoomerangFlight.Launch(model, tip, heel, bounds, eye.position + direction * 0.8f - Vector3.up * 0.15f,
                        direction * Lab.ScytheBoomerang.Speed, eye, Arsenal.Instance.Sounds, 1f, Lab.ScytheBoomerang.CurrentReach, null);
                    int broken = 0, split = 0, limbs = 0;
                    foreach (CrowdRagdoll body in FindObjectsByType<CrowdRagdoll>(FindObjectsSortMode.None))
                    {
                        broken += body.isActiveAndEnabled && body.IsBroken ? 1 : 0;
                        split += body.isActiveAndEnabled && body.IsSplit ? 1 : 0;
                        limbs += body.isActiveAndEnabled ? body.SeveredLimbs : 0;
                    }

                    Log($"bumeran: cortes {Lab.ScytheBoomerangFlight.TotalCuts}, muñecos rotos {broken} (partidos {split}, miembros sueltos {limbs})");
                    break;
                }

                case "bumeranvista": // bumeranvista [GIRO] [FOTOS] [ETIQUETA] [SEGUNDOS] : la lanza mientras el jugador gira a GIRO grados/s (con SEGUNDOS, solo ese rato, a los 0,3 s de lanzarla); dice cuánto rato se la ve en pantalla y hace FOTOS repartidas (ETIQUETA_N)
                    yield return BoomerangView(parts.Length > 1 ? Number(parts[1]) : 0f, parts.Length > 2 ? (int)Number(parts[2]) : 0, parts.Length > 3 ? parts[3] : "bumeran", parts.Length > 4 ? Number(parts[4]) : 0f, folder);
                    break;

                case "brillos": // brillos N [RADIO] [guadana] : el corte del búmeran (o el de la guadaña) a N peatones cercanos, a alturas repartidas; dice qué cuerpos se encienden enteros con el destello del corte y pone la cámara ante el peor (o ante uno sin tapa)
                    yield return CheckCutGlow((int)Number(parts[1]), parts.Length > 2 ? Number(parts[2]) : 14f, parts.Length > 3 && parts[3] == "guadana");
                    break;

                case "trozos": // trozos METROS : radio de la granada en el que los cuerpos salen en trozos (Arsenal.GibRadius)
                    Arsenal.Instance.GibRadius = Number(parts[1]);
                    break;

                case "elevar": // elevar FUERZA : cuánto suben los cuerpos en la explosión de la granada (Arsenal.BlastLift)
                    Arsenal.Instance.BlastLift = Number(parts[1]);
                    break;
                case "explota": // explota METROS_DELANTE
                {
                    Transform eye = Camera.main.transform;
                    Vector3 ahead = Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized;
                    Arsenal.Instance.Blast(eye.position + ahead * float.Parse(parts[1], CultureInfo.InvariantCulture), Arsenal.Instance.BlastRadius, 10f);
                    break;
                }

                case "explotaen": // explotaen DX DZ [RADIO] [FUERZA] : la explosión de la granada a esos metros de los pies del jugador, para verla con la cámara libre
                {
                    Vector3 feet = FindAnyObjectByType<FirstPersonPlayer>().transform.position;
                    Arsenal.Instance.Blast(feet + new Vector3(Number(parts[1]), 0.6f, Number(parts[2])),
                        parts.Length > 3 ? Number(parts[3]) : Arsenal.Instance.BlastRadius, parts.Length > 4 ? Number(parts[4]) : 10f);
                    break;
                }

                case "pulsar": // pulsar Digit2 | pulsar clic | pulsar clicdcho | pulsar clic 1.5 : entrada de verdad, como si la pulsara el jugador
                {
                    float hold = parts.Length > 2 ? float.Parse(parts[2], CultureInfo.InvariantCulture) : 0.05f;
                    Cursor.lockState = CursorLockMode.Locked;
                    yield return null;
                    var keyboard = UnityEngine.InputSystem.Keyboard.current;
                    var mouse = UnityEngine.InputSystem.Mouse.current;
                    if (parts[1] == "clic" || parts[1] == "clicdcho")
                    {
                        UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, new UnityEngine.InputSystem.LowLevel.MouseState().WithButton(parts[1] == "clic" ? UnityEngine.InputSystem.LowLevel.MouseButton.Left : UnityEngine.InputSystem.LowLevel.MouseButton.Right));
                        yield return new WaitForSecondsRealtime(hold);
                        UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, new UnityEngine.InputSystem.LowLevel.MouseState());
                    }
                    else
                    {
                        var key = (UnityEngine.InputSystem.Key)System.Enum.Parse(typeof(UnityEngine.InputSystem.Key), parts[1]);
                        UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState(key));
                        yield return new WaitForSecondsRealtime(hold);
                        UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState());
                    }

                    yield return new WaitForSecondsRealtime(parts.Length > 3 ? float.Parse(parts[3], CultureInfo.InvariantCulture) : 0.6f);
                    Log($"pulsar {parts[1]}: ratón {Cursor.lockState}, arma {Arsenal.Instance.Current}, balas {Arsenal.Instance.GunInfo.ammo}, granadas {Arsenal.Instance.Grenades}");
                    break;
                }

                case "rueda": // rueda abrir | mover X Y (píxeles, Y hacia arriba) | rodar N | soltar : la rueda de armas con entrada de verdad (E mantenida, ratón y rueda)
                {
                    var keyboard = UnityEngine.InputSystem.Keyboard.current;
                    var mouse = UnityEngine.InputSystem.Mouse.current;
                    switch (parts[1])
                    {
                        case "abrir":
                            Cursor.lockState = CursorLockMode.Locked;
                            yield return null;
                            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.E));
                            break;
                        case "mover":
                            UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, new UnityEngine.InputSystem.LowLevel.MouseState { delta = new Vector2(Number(parts[2]), Number(parts[3])) });
                            break;
                        case "rodar":
                            UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, new UnityEngine.InputSystem.LowLevel.MouseState { scroll = new Vector2(0f, Number(parts[2])) });
                            break;
                        case "soltar":
                            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState());
                            break;
                    }

                    yield return new WaitForSecondsRealtime(0.5f);
                    Log($"rueda {string.Join(" ", parts.Skip(1))}: abierta {GameInput.WheelOpen}, arma {Arsenal.Instance.Current}, tiempo x{Time.timeScale:0.00}, giro {FindAnyObjectByType<FirstPersonPlayer>().DebugYaw:0.0}");
                    break;
                }

                case "manchar": // manchar N : la guadaña, el cuchillo y la motosierra con N niveles de sangre (0 = limpios)
                    Log($"manchar: la motosierra estaba en {Arsenal.Instance.View.Chainsaw.BloodLevel}");
                    Arsenal.Instance.View.Chainsaw.BloodLevel = (int)Number(parts[1]);
                    Arsenal.Instance.View.Knife.BloodLevel = (int)Number(parts[1]);
                    Arsenal.Instance.View.Scythe.BloodLevel = (int)Number(parts[1]);
                    break;

                case "sangrehoja": // sangrehoja [on|off] : quita o pone la sangre del juego y dice cuánta lleva la hoja de la guadaña
                    if (parts.Length > 1)
                    {
                        GameSettings.Blood = parts[1] == "on";
                    }

                    Log($"sangrehoja: nivel {Arsenal.Instance.View.Scythe.BloodLevel}, sangre {BloodStains.Instance.BloodEnabled}");
                    break;

                case "vervuelo": // vervuelo [DISTANCIA] : la cámara libre mira desde arriba la guadaña que está volando (con «efecto lento 0», quieta)
                {
                    var flight = FindAnyObjectByType<Lab.ScytheBoomerangFlight>();
                    if (flight == null)
                    {
                        Log("vervuelo: no hay ninguna guadaña en el aire");
                        break;
                    }

                    Vector3 eye = flight.transform.position + new Vector3(-0.64f, 0.77f, 0f) * (parts.Length > 1 ? Number(parts[1]) : 2f);
                    FindAnyObjectByType<FirstPersonPlayer>().DebugCamera(eye, 90f, 50f);
                    break;
                }

                case "plaga": // plaga [mucha|poca|paredes] [DISTANCIA] [ALTURA] : (laboratorio) saca el báculo de la plaga encadenada; con mucha o poca, se pone ante alguien con mucha o poca gente al lado y dispara (sin esperar); con ALTURA, la cámara sube a mirarlo desde ahí. Con paredes, cuenta las parejas de vecinos a las que un obstáculo no deja encadenar. Dice cómo fue la cadena anterior.
                    yield return PlagueShot(parts.Length > 1 ? parts[1] : string.Empty, parts.Length > 2 ? Number(parts[2]) : 7f, parts.Length > 3 ? Number(parts[3]) : 0f);
                    break;

                case "tajo":
                    FindAnyObjectByType<ScytheAttack>().StartSwing(Arsenal.Instance.View);
                    break;

                case "partir": // partir [DISTANCIA] [GRADOS] : la cámara de lado ante el peatón más cercano y un tajo de guadaña que lo parte en dos
                    SplitOne(parts.Length > 1 ? Number(parts[1]) : 2.6f, parts.Length > 2 ? Number(parts[2]) : 28f);
                    break;

                case "cortar": // cortar ALTURA [DISTANCIA] [GRADOS] : como partir, pero la hoja pasa a ALTURA m sobre sus pies (cabeza, tronco, piernas...)
                    SplitOne(parts.Length > 2 ? Number(parts[2]) : 2.6f, parts.Length > 3 ? Number(parts[3]) : 0f, Number(parts[1]));
                    break;

                case "vertrozo": // vertrozo JUNTA suelto|munon [DISTANCIA] [ALTURA] [GIRO] : la cámara mira el corte de esa articulación (Neck, Waist, LeftElbow...) del último desmembrado
                    LookAtCut(parts[1], parts.Length > 2 && parts[2] == "suelto", parts.Length > 3 ? Number(parts[3]) : 0.7f,
                        parts.Length > 4 ? Number(parts[4]) : 0.3f, parts.Length > 5 ? Number(parts[5]) : 0f);
                    break;

                case "verherida": // verherida [DISTANCIA] : la cámara libre mira de frente la última puñalada (la herida y de dónde sale la tinta)
                {
                    GameObject mark = GameObject.Find("Puñalada");
                    if (mark == null)
                    {
                        Log("verherida: no hay ninguna puñalada");
                        break;
                    }

                    Vector3 target = mark.transform.position;
                    Vector3 eye = target + mark.transform.forward * (parts.Length > 1 ? Number(parts[1]) : 0.6f) + Vector3.up * 0.15f;
                    Vector3 look = (target - eye).normalized;
                    FindAnyObjectByType<FirstPersonPlayer>().DebugCamera(eye, Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg, -Mathf.Asin(look.y) * Mathf.Rad2Deg);
                    break;
                }

                case "vercorte": // vercorte arriba|abajo [DISTANCIA] [ALTURA] [GIRO] : la cámara mira una mitad del último partido por la guadaña
                    LookAtSplit(parts.Length > 1 && parts[1] == "arriba", parts.Length > 2 ? Number(parts[2]) : 0.9f,
                        parts.Length > 3 ? Number(parts[3]) : 0.6f, parts.Length > 4 ? Number(parts[4]) : 0f);
                    break;

                case "motosierra": // motosierra [DISTANCIA] [SALTAR] : con la motosierra en la mano, el jugador se planta ante un peatón que viene de frente y da el tajo vertical (sin esperar)
                    yield return ChainsawChop(parts.Length > 1 ? Number(parts[1]) : 1.7f, parts.Length > 2 ? (int)Number(parts[2]) : 0);
                    break;

                case "cuchillo": // cuchillo [DISTANCIA] [SALTAR] [FOTOS] [CLIC] : con el cuchillo, el jugador se planta ante un peatón que viene de frente y le da una puñalada; FOTOS (cuchillo_DISTANCIA_aN) a lo largo de ella y de la caída, a cámara lenta; con CLIC, los segundos que se mantiene (puñaladas encadenadas)
                    yield return KnifeStab(parts.Length > 1 ? Number(parts[1]) : 2f, parts.Length > 2 ? (int)Number(parts[2]) : 0,
                        parts.Length > 3 ? (int)Number(parts[3]) : 8, parts.Length > 4 ? Number(parts[4]) : 0.06f, folder);
                    break;

                case "cuchillazos": // cuchillazos SEGUNDOS [FOTOS] : andando y girando entre la gente con el clic del cuchillo apretado; dice en qué parte de la pantalla cae cada puñalada que acierta (y guarda las FOTOS primeras, cuchillazo_N)
                    yield return KnifeSpree(Number(parts[1]), parts.Length > 2 ? (int)Number(parts[2]) : 0, folder);
                    break;

                case "sierra": // sierra vertical|lado|diagonal|cintura|cabeza|piernas|combo [DISTANCIA] [SALTAR] [FOTOS] : la motosierra ante un peatón que viene de frente, apuntando y con el tajo de ese corte (combo: tres clics seguidos); con FOTOS, tantas fotos (TIPO_aN) a lo largo del tajo
                    yield return ChainsawCut(parts.Length > 1 ? parts[1] : "vertical", parts.Length > 2 ? Number(parts[2]) : 1.8f, parts.Length > 3 ? (int)Number(parts[3]) : 0,
                        parts.Length > 4 ? (int)Number(parts[4]) : 0, folder);
                    break;

                case "serrar": // serrar SEGUNDOS [FOTOS] [CABECEO] : andando y girando entre la gente con el clic de la motosierra apretado; dice a cuántos corta por segundo y cuántas veces se cala (FOTOS serrar_N a partir de los primeros cortes)
                    yield return SawSpree(Number(parts[1]), parts.Length > 2 ? (int)Number(parts[2]) : 0, parts.Length > 3 ? Number(parts[3]) : 14f, folder);
                    break;

                case "sobrecalentar": // sobrecalentar : con la motosierra casi al tope y el clic apretado, dice cuándo se sobrecalienta, cuánto tarda en volver y si corta entre medias (foto sobrecalentada)
                    yield return OverheatSaw(folder);
                    break;

                case "versierra": // versierra [DISTANCIA] [ALTURA] [GIRO] : la cámara libre mira dónde cortó la motosierra la última vez (GIRO 0: desde donde estaba el jugador; 90: desde su derecha)
                {
                    float distance = parts.Length > 1 ? Number(parts[1]) : 2.4f;
                    float lift = parts.Length > 2 ? Number(parts[2]) : 1.4f;
                    Vector3 target = Chainsaw.LastCutFeet + Vector3.up * 0.35f;
                    Vector3 back = Quaternion.AngleAxis(parts.Length > 3 ? Number(parts[3]) : 0f, Vector3.up) * -Chainsaw.LastCutForward;
                    Vector3 eye = target + back * distance + Vector3.up * lift;
                    Vector3 look = (target - eye).normalized;
                    FindAnyObjectByType<FirstPersonPlayer>().DebugCamera(eye, Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg, -Mathf.Asin(look.y) * Mathf.Rad2Deg);
                    break;
                }

                case "vermitades": // vermitades [DISTANCIA] [ALTURA] [GIRO] : la cámara libre mira las dos mitades del último partido de arriba abajo
                    LookAtHalves(parts.Length > 1 ? Number(parts[1]) : 2.2f, parts.Length > 2 ? Number(parts[2]) : 1.2f,
                        parts.Length > 3 ? Number(parts[3]) : 0f);
                    break;

                case "vercara": // vercara izquierda|derecha [DISTANCIA] [ALTURA] : la cámara libre mira de frente el corte de una mitad del último partido de arriba abajo
                    LookAtHalfSection(parts.Length > 1 && parts[1] == "derecha" ? 1 : -1, parts.Length > 2 ? Number(parts[2]) : 0.8f,
                        parts.Length > 3 ? Number(parts[3]) : 0.25f);
                    break;

                case "topetajo": // topetajo VICTIMAS [POR_METRO] : cambia el tope de muertos por tajo de la guadaña (0 = sin tope)
                    ScytheAttack.Instance.SetVictimCap((int)Number(parts[1]), parts.Length > 2 ? Number(parts[2]) : 0f);
                    break;

                case "contartajos": // contartajos ETIQUETA N [RADIO] : N tajos de verdad, cada uno donde hay más gente: a cuántos alcanza, cuántos mata y si huyen los demás
                    yield return CountSwings(parts[1], (int)Number(parts[2]), parts.Length > 3 ? Number(parts[3]) : -1f);
                    break;

                case "tajos": // tajos SEGUNDOS [ALCANCE] : un tajo de guadaña cada 0,4 s delante del jugador (sin esperar), para medir partidas largas
                    StartCoroutine(Reap(Number(parts[1]), parts.Length > 2 ? Number(parts[2]) : 4f));
                    break;

                case "girar": // girar GRADOS [CABECEO] : el jugador se gira sin moverse (p. ej. 180 para mirar lo que ha dejado atrás)
                {
                    var player = FindAnyObjectByType<FirstPersonPlayer>();
                    player.DebugAim(player.DebugYaw + Number(parts[1]), parts.Length > 2 ? Number(parts[2]) : 0f);
                    break;
                }

                case "barrer": // barrer SEGUNDOS [GRADOS] [CABECEO] : dispara y barre la mirada de lado a lado, algo hacia abajo, contra la gente (sin esperar)
                    StartCoroutine(Sweep(Number(parts[1]), parts.Length > 2 ? Number(parts[2]) : 35f, parts.Length > 3 ? Number(parts[3]) : 7f));
                    break;

                case "andar": // andar SEGUNDOS [M/S] : el jugador anda hacia delante sin esperar (sin foco el teclado no llega al juego)
                    StartCoroutine(WalkForward(Number(parts[1]), parts.Length > 2 ? Number(parts[2]) : 2.2f));
                    break;

                case "picos": // picos ETIQUETA SEGUNDOS : tirones (media, el 5 % peor, el peor y los de más de 33 ms)
                {
                    var times = new List<float>();
                    for (float end = Time.realtimeSinceStartup + Number(parts[2]); Time.realtimeSinceStartup < end;)
                    {
                        yield return null;
                        times.Add(Time.unscaledDeltaTime * 1000f);
                    }

                    float average = 0f;
                    int slow = 0;
                    foreach (float ms in times)
                    {
                        average += ms / times.Count;
                        slow += ms > 33.3f ? 1 : 0;
                    }

                    times.Sort();
                    Log($"Picos {parts[1]}: {times.Count} fotogramas, media {average:0.0} ms, 5 % peor {times[(int)(times.Count * 0.95f)]:0.0} ms, peor {times[times.Count - 1]:0.0} ms, más de 33 ms {slow}");
                    break;
                }

                case "tocar": // el toque de la mano desnuda, sin objetivo
                    Log($"tocar: {(DeathArmView.Instance != null && DeathArmView.Instance.TryStartTouch(null) ? "sí" : "no")}");
                    break;

                case "bot": // bot lento|medio|rapido [SEMILLA] [MINUTOS] [ACELERAR] : un jugador de mentira juega una partida entera (PlaytestBot); con «limite SEGUNDOS» en el guion para que dé tiempo
                {
                    PlaytestBot bot = PlaytestBot.Launch(parts[1], parts.Length > 2 ? (int)Number(parts[2]) : 1, parts.Length > 3 ? Number(parts[3]) : 300f,
                        parts.Length > 4 ? Number(parts[4]) : 12f, Path.Combine(folder, $"bot_{parts[1]}_{(parts.Length > 2 ? parts[2] : "1")}.csv"));
                    while (!bot.Done)
                    {
                        yield return null;
                    }

                    Log($"bot {bot.Result}");
                    break;
                }

                case "limite": // Lo lee el puente (DevCaptureBridge).
                    break;

                case "clicmano": // clicmano SEGUNDOS : toca con la mano una y otra vez, como con clics de verdad
                {
                    Arsenal.Instance.Select(WeaponId.None);
                    int touches = 0;
                    for (float end = Time.time + Number(parts[1]); Time.time < end;)
                    {
                        touches += ScytheAttack.Instance.DebugTouch() ? 1 : 0;
                        yield return null;
                    }

                    Log($"clicmano: {touches} intentos");
                    break;
                }

                case "tocarmano": // tocarmano [DISTANCIA]: la mano se estira al peatón de delante (a partir de esa distancia) y le mata al llegar el dedo
                    HandTouchOne(parts.Length > 1 ? Number(parts[1]) : 0f);
                    break;

                case "retrato": // retrato [DISTANCIA] [GIRO] [CABECEO] [SALTAR] [ALTURA] [ADELANTO] (la tinta se abre ADELANTO s antes de llegar el dedo) : el jugador se planta delante de un peatón que viene de frente y la mano le toca el pecho
                    yield return PortraitTouch(parts.Length > 1 ? Number(parts[1]) : 1.9f, parts.Length > 2 ? Number(parts[2]) : 0f,
                        parts.Length > 3 ? Number(parts[3]) : 8f, parts.Length > 4 ? (int)Number(parts[4]) : 0,
                        parts.Length > 5 ? Number(parts[5]) : 1.25f, parts.Length > 6 ? Number(parts[6]) : 0f);
                    break;

                case "ultimo": // ultimo [mujer] : elige a uno que ande cerca del jugador y mata a todos los demás (hay que «ponerse» después)
                    yield return LeaveOnlyOne(parts.Length > 1 && parts[1] == "mujer");
                    break;

                case "ponerse": // ponerse DISTANCIA [GIRO] [CABECEO] : el jugador se planta delante del «ultimo», mirándole
                    FaceTheLastOne(Number(parts[1]), parts.Length > 2 ? Number(parts[2]) : 0f, parts.Length > 3 ? Number(parts[3]) : 5f);
                    break;

                case "foto": // foto NOMBRE [ANCHO] [ALTO] : la cámara principal (con los brazos) a ese tamaño, sin HUD
                {
                    int width = parts.Length > 2 ? (int)Number(parts[2]) : 3840;
                    int height = parts.Length > 3 ? (int)Number(parts[3]) : 2160;
                    yield return new WaitForEndOfFrame();
                    string path = Path.Combine(folder, parts[1] + ".png");
                    RenderCamera(Camera.main, width, height, path);
                    Log($"Foto {parts[1]} ({width}x{height})");
                    break;
                }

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
                            if (CityLife.TryGetBird(parts.Length > 2 ? (int)Number(parts[2]) : 0, out Vector3 bird, out Quaternion heading))
                            {
                                float distance = parts.Length > 3 ? Number(parts[3]) : 1.2f;
                                Vector3 eye = bird + heading * Vector3.right * distance + Vector3.up * (distance * 0.35f);
                                Vector3 look = (bird - eye).normalized;
                                FindAnyObjectByType<FirstPersonPlayer>().DebugCamera(eye, Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg, -Mathf.Asin(look.y) * Mathf.Rad2Deg);
                            }

                            break;
                        case "donde":
                            Transform view = Camera.main.transform;
                            Log($"cámara {view.position.x:0.0} {view.position.y:0.0} {view.position.z:0.0}, giro {view.eulerAngles.y:0} {view.eulerAngles.x:0}");
                            break;
                    }

                    break;

                case "munecos": // munecos sombra|ocultos|fuera|cuenta : experimentos con los muñecos activos para ver qué cuesta dibujarlos
                {
                    int count = 0, skinnedCount = 0, vertices = 0;
                    foreach (CrowdRagdoll body in FindObjectsByType<CrowdRagdoll>(FindObjectsSortMode.None))
                    {
                        foreach (Renderer part in body.GetComponentsInChildren<Renderer>())
                        {
                            count++;
                            if (part is SkinnedMeshRenderer skin && skin.enabled)
                            {
                                skinnedCount++;
                                vertices += skin.sharedMesh != null ? skin.sharedMesh.vertexCount : 0;
                                if (parts[1] == "fuera")
                                {
                                    skin.updateWhenOffscreen = false;
                                }
                            }

                            if (parts[1] == "sombra")
                            {
                                part.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                            }
                            else if (parts[1] == "ocultos")
                            {
                                part.enabled = false;
                            }
                        }
                    }

                    Log($"munecos {parts[1]}: {count} renderers, {skinnedCount} con huesos, {vertices:N0} vértices con huesos");
                    break;
                }

                case "cuerpos": // Velocidad y separación de los muñecos: para ver si algo sale disparado.
                    ReportBodies();
                    break;

                case "balas": // balas ATRAVESAR MALDITAS(0..3) : las mejoras de bala sin pasar por el árbol
                    Arsenal.Instance.Pierce = int.Parse(parts[1], CultureInfo.InvariantCulture);
                    Arsenal.Instance.CursedLevel = parts.Length > 2 ? int.Parse(parts[2], CultureInfo.InvariantCulture) : 0;
                    break;

                case "flotan": // flotan ETIQUETA : cuerpos que se han quedado en el aire desde la última vez (la primera solo empieza a medir)
                {
                    var ragdolls = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<CrowdRagdollSystem>();
                    CrowdRagdollSystem.MeasureFloating = true;
                    Log($"flotan {(parts.Length > 1 ? parts[1] : string.Empty)}: {ragdolls.ReportFloating()}");
                    break;
                }

                case "comomueren": // comomueren ETIQUETA : muertos con ragdoll, con la animación horneada o esperando (los de bala aparte)
                    ReportDeathKinds(parts.Length > 1 ? parts[1] : string.Empty);
                    break;

                case "medirmuertes": // Cuánto se mueve el cuerpo al pasar de peatón a muñeco, según el paso en el que muere.
                    MeasureDeathJump();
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

                case "pausa": // pausa Escape | DownArrow | Enter... | raton X Y (0..1, desde arriba) | clic [X Y] : el menú de pausa con entrada de verdad, y cómo queda todo
                {
                    var keyboard = UnityEngine.InputSystem.Keyboard.current;
                    var mouse = UnityEngine.InputSystem.Mouse.current;
                    var pointer = new UnityEngine.InputSystem.LowLevel.MouseState { position = mouse.position.ReadValue() };
                    if (parts.Length > 3)
                    {
                        pointer.position = new Vector2(Number(parts[2]) * Screen.width, (1f - Number(parts[3])) * Screen.height);
                    }

                    if (parts[1] == "raton")
                    {
                        UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, pointer);
                    }
                    else if (parts[1] == "clic")
                    {
                        UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, pointer.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left));
                        yield return new WaitForSecondsRealtime(0.1f);
                        pointer.buttons = 0; // WithButton lo deja pulsado también en el original.
                        UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, pointer);
                    }
                    else
                    {
                        var key = (UnityEngine.InputSystem.Key)System.Enum.Parse(typeof(UnityEngine.InputSystem.Key), parts[1]);
                        UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState(key));
                        yield return new WaitForSecondsRealtime(0.1f);
                        UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState());
                    }

                    float before = Time.time;
                    yield return new WaitForSecondsRealtime(0.5f);
                    Log($"pausa {string.Join(" ", parts.Skip(1))}: en pausa {GameInput.Paused}, menú {GameInput.MenuOpen}, tiempo x{Time.timeScale:0.00} (+{Time.time - before:0.00} s), sonido parado {AudioListener.pause}, ratón {Cursor.lockState} en {mouse.position.ReadValue()}");
                    break;
                }

                case "campo": // campo 70..110 : el campo de visión de los ajustes (en las capturas no se guarda)
                    GameSettings.FieldOfView = (int)Number(parts[1]);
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

                case "cameos": // cameos : cuántos hay vivos de cada famoso (CrowdCameo): tiene que salir uno de cada
                    CountCameos();
                    break;

                case "vercameo": // vercameo N [DISTANCIA] [ALTURA] [GIRO] : la cámara libre delante del cameo N (desde 0)
                    ViewCameo((int)Number(parts[1]), parts.Length > 2 ? Number(parts[2]) : 2.6f, parts.Length > 3 ? Number(parts[3]) : 1.3f,
                        parts.Length > 4 ? Number(parts[4]) : 20f);
                    break;

                case "seguircameo": // seguircameo N SEGUNDOS [DISTANCIA] [ALTURA] [MIRA] : espera a verlo sin nadie delante y la cámara va de frente a él mientras anda (sin esperar al final)
                    yield return FollowCameo((int)Number(parts[1]), Number(parts[2]), parts.Length > 3 ? Number(parts[3]) : 1.9f,
                        parts.Length > 4 ? Number(parts[4]) : 1.45f, parts.Length > 5 ? Number(parts[5]) : 1.25f);
                    break;

                case "fotocameos": // fotocameos PRIMERO CUANTOS [DISTANCIA] : una foto de cada uno (cameo_N), mejor con «efecto lento 0»
                    for (int i = 0; i < (int)Number(parts[2]); i++)
                    {
                        int cameo = (int)Number(parts[1]) + i;
                        if (!ViewCameo(cameo, parts.Length > 3 ? Number(parts[3]) : 2.6f, 1.3f, 20f))
                        {
                            continue;
                        }

                        for (int wait = 0; wait < 3; wait++)
                        {
                            yield return null;
                        }

                        yield return new WaitForEndOfFrame();
                        RenderCamera(Camera.main, 300, 480, Path.Combine(folder, $"cameo_{cameo:000}.png"));
                    }

                    break;

                case "acciones": // acciones : cuánta gente hace cada cosa ahora mismo (AgentAction)
                    CountActions();
                    break;

                case "caidos": // caidos : cuántos objetos hay en el suelo (CrowdDroppedProps) y cuántos siguen con física o con collider
                {
                    Rigidbody[] dropped = FindObjectsByType<Rigidbody>().Where(body => body.name == "ObjetoCaido").ToArray();
                    Log($"caidos: {dropped.Length}, con física {dropped.Count(body => !body.isKinematic)}, "
                        + $"con collider {dropped.Count(body => body.GetComponent<Collider>().enabled)}, "
                        + $"grises del todo {dropped.Count(body => !body.GetComponent<Renderer>().HasPropertyBlock())}");
                    Rigidbody[] worn = FindObjectsByType<Rigidbody>().Where(body => body.name == "Gafas" || body.name.Contains("Sombrero")).ToArray();
                    Log($"caidos: sombreros y gafas {worn.Length}, con física {worn.Count(body => !body.isKinematic)}, "
                        + $"con collider {worn.Count(body => body.GetComponent<Collider>().enabled)}");
                    break;
                }

                case "veraccion": // veraccion NOMBRE [N] [DISTANCIA] [ALTURA] [GIRO] : la cámara ante la persona N que ya la esté haciendo por su cuenta
                    ViewAction(parts);
                    break;

                case "fotoacciones": // fotoacciones PRIMERA CUANTAS [DISTANCIA] [GIRO] [PROGRESO] : pone a alguien a hacer cada acción y le hace una foto (accion_NN)
                    for (int i = 0; i < (int)Number(parts[2]); i++)
                    {
                        int act = (int)Number(parts[1]) + i;
                        float at = parts.Length > 5 ? Number(parts[5]) : 0.45f;
                        if (!StageAction(act, at, parts.Length > 3 ? Number(parts[3]) : 2.4f, parts.Length > 4 ? Number(parts[4]) : 25f))
                        {
                            continue;
                        }

                        for (int wait = 0; wait < 4; wait++)
                        {
                            yield return null;
                        }

                        yield return new WaitForEndOfFrame();
                        RenderCamera(Camera.main, 400, 560, Path.Combine(folder, $"accion_{act:00}.png"));
                    }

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

                case "detalle": // detalle METROS : la gente usa el modelo bueno (y se ve lo que hace) hasta esa distancia, para que al grabar no se note el cambio
                    SetCrowdDetail(Number(parts[1]));
                    break;

                case "grabar": // grabar NOMBRE [FPS] [hud] : empieza a guardar cada fotograma en NOMBRE/00000.jpg a ritmo fijo, sin el HUD o con él (DevFilm)
                    Film.Begin(Path.Combine(folder, parts[1]), parts.Length > 2 ? (int)Number(parts[2]) : 60, parts.Length > 3 && parts[3] == "hud");
                    break;

                case "parar": // parar : acaba de grabar
                    Film.End();
                    Log($"grabados {Film.Frames} fotogramas");
                    break;

                case "mover": // mover X Y Z GIRO CABECEO SEGUNDOS [fijo] : la cámara libre va hasta ahí (sin esperar); con «fijo», sin arrancar ni frenar
                    Film.Move(new Vector3(Number(parts[1]), Number(parts[2]), Number(parts[3])), Number(parts[4]), Number(parts[5]), Number(parts[6]), parts.Length > 7);
                    break;

                case "mirar": // mirar GRADOS SEGUNDOS : el jugador gira poco a poco (sin esperar)
                    Film.Turn(Number(parts[1]), Number(parts[2]));
                    break;

                case "cabeza": // cabeza [DISTANCIA] [RECORRIDO] [SEGUNDOS] [GIRO] [ESPERA] : una cabeza cortada (antes, «cortar 1.45») entra rodando, se frena ante la cámara y le cae el sombrero
                    Log($"cabeza: {Film.RollHead(parts.Length > 1 ? Number(parts[1]) : 1.6f, parts.Length > 2 ? Number(parts[2]) : 5f, parts.Length > 3 ? Number(parts[3]) : 2.6f, parts.Length > 4 ? Number(parts[4]) : 0f, parts.Length > 5 ? Number(parts[5]) : 0.4f)}");
                    break;

                case "anochecer": // anochecer DE A SEGUNDOS : la oscuridad pasa de una a otra (sin esperar)
                    Film.Darken(Number(parts[1]), Number(parts[2]), Number(parts[3]));
                    break;

                case "oscuridad":
                    CityAtmosphere.Instance.DebugDarkness(Number(parts[1]));
                    break;

                case "perfil":
                    yield return DevProfile.Measure(parts.Length > 1 ? parts[1] : "", Log);
                    break;

                case "interruptor":
                    Log(DevProfile.Toggle(parts[1]));
                    break;

                case "urp": // urp CLAVE VALOR: cambia un ajuste del render en vivo para medir su coste (msaa N | hdr on|off |
                            // escala F | sombrasres N | sombrasaditivas on|off | rasgo NOMBRE on|off). Hay que dejarlo como estaba al final.
                {
                    var urp = (UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
                    bool on = parts.Length > 2 && parts[2] == "on";
                    switch (parts[1])
                    {
                        case "msaa":
                            urp.msaaSampleCount = int.Parse(parts[2], CultureInfo.InvariantCulture);
                            break;
                        case "hdr":
                            urp.supportsHDR = on;
                            break;
                        case "escala":
                            urp.renderScale = Number(parts[2]);
                            break;
                        case "sombrasres":
                            urp.mainLightShadowmapResolution = int.Parse(parts[2], CultureInfo.InvariantCulture);
                            break;
                        case "sombrasaditivas":
                            urp.additionalLightsShadowmapResolution = on ? 2048 : 256;
                            break;
                        case "rasgo":
                            on = parts.Length > 3 && parts[3] == "on";
                            foreach (var feature in Resources.FindObjectsOfTypeAll<UnityEngine.Rendering.Universal.ScriptableRendererFeature>())
                            {
                                if (feature.name == parts[2])
                                {
                                    feature.SetActive(on);
                                }
                            }

                            break;
                    }

                    Log($"urp {string.Join(" ", parts, 1, parts.Length - 1)} · msaa {urp.msaaSampleCount} · hdr {urp.supportsHDR} · escala {urp.renderScale} · sombras {urp.mainLightShadowmapResolution}");
                    break;
                }

                case "cascadas": // cascadas N [DISTANCIA]: sombras del sol en N cascadas (1..4), para medir su coste
                {
                    var urp = (UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
                    urp.shadowCascadeCount = int.Parse(parts[1], CultureInfo.InvariantCulture);
                    if (parts.Length > 2)
                    {
                        urp.shadowDistance = Number(parts[2]);
                    }

                    Log($"Cascadas {urp.shadowCascadeCount} · distancia {urp.shadowDistance}");
                    break;
                }

                case "seguridad": // seguridad [debugger on|off] [fugas on|off]: comprobaciones de jobs del editor
                {
                    for (int i = 1; i + 1 < parts.Length; i += 2)
                    {
                        bool on = parts[i + 1] == "on";
                        switch (parts[i])
                        {
                            case "debugger":
                                Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobDebuggerEnabled = on;
                                break;
                            case "fugas":
                                Unity.Collections.LowLevel.Unsafe.UnsafeUtility.SetLeakDetectionMode(on
                                    ? Unity.Collections.NativeLeakDetectionMode.Enabled
                                    : Unity.Collections.NativeLeakDetectionMode.Disabled);
                                break;
                        }
                    }

                    Log($"Seguridad: debugger {Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobDebuggerEnabled} · " +
                        $"fugas {Unity.Collections.LowLevel.Unsafe.UnsafeUtility.GetLeakDetectionMode()}");
                    break;
                }

                case "camara": // camara NOMBRE on|off: enciende o apaga una cámara por su nombre (p. ej. «Cámara de brazos»)
                {
                    string cameraName = string.Join(" ", parts, 1, parts.Length - 2);
                    bool on = parts[parts.Length - 1] == "on";
                    int changed = 0;
                    foreach (Camera camera in FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    {
                        if (camera.name == cameraName)
                        {
                            camera.enabled = on;
                            changed++;
                        }
                    }

                    Log($"Cámara {cameraName}: {changed} {(on ? "encendida" : "apagada")}");
                    break;
                }

                case "cargada": // Como al cargar una partida con tantos muertos.
                    SoulBank.Instance?.SuspendCounting(1f);
                    CrowdCommands.KillSilently((int)Number(parts[1]), 7u);
                    DeathList.Instance?.LoadState(4);
                    break;

                case "poblacion": // poblacion N : llena la calle con N personas, solo para esta prueba.
                    UnityEngine.Object.FindAnyObjectByType<GranVia.Crowd.CrowdSimulationBootstrap>()?.RespawnPopulation((int)Number(parts[1]));
                    break;

                case "reiniciar":
                    GameEnding.Instance?.SendMessage("Restart");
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

                case "pisan": // pisan [MARGEN] [camara] : gente a menos de MARGEN metros de jardineras, bancos... y qué hace; con camara, la cámara libre mira al que más se mete en una jardinera
                {
                    Log("pisan: " + CrowdCommands.DescribeInsideObstacles(parts.Length > 1 ? Number(parts[1]) : 0f, out Vector3 intruder));
                    if (parts.Length > 2 && intruder != default)
                    {
                        FindAnyObjectByType<FirstPersonPlayer>().DebugCamera(intruder + new Vector3(0f, 2.6f, -2.6f), 0f, 38f);
                    }

                    break;
                }

                case "reparto": // reparto [ETIQUETA] : vivos en cada décimo de la calle a lo largo y a lo ancho.
                {
                    var along = new int[10];
                    var across = new int[10];
                    Log(CrowdCommands.TryCountLivingByZone(along, across, out int fading, out float densest)
                        ? $"Reparto {(parts.Length > 1 ? parts[1] : "")}: a lo largo {string.Join(" ", along)} | a lo ancho {string.Join(" ", across)} | desvaneciéndose {fading} | máximo {densest:0.0} por m²"
                        : "Reparto: no hay multitud");
                    if (CrowdCommands.TryGetWalkableBounds(out Rect street))
                    {
                        // Las dos puntas en tramos de unos 10 m, desde la fachada: si la gente no llega a ellas, se ve aquí.
                        var fine = new int[Mathf.RoundToInt(street.width / 10f)];
                        CrowdCommands.TryCountLivingByZone(fine, new int[1], out _, out _);
                        string west = string.Empty, east = string.Empty;
                        for (int i = 0; i < 8; i++)
                        {
                            west += " " + fine[i];
                            east += " " + fine[fine.Length - 1 - i];
                        }

                        Log($"Puntas: oeste{west} | este{east}");
                    }

                    if (CrowdCommands.TryMeasureFlow(out float speed, out float stuck, out float standing, out float mixing, out string jams))
                    {
                        Log($"Marcha {(parts.Length > 1 ? parts[1] : "")}: velocidad {speed:P0}, atascados {stuck:P1}, parados {standing:P1}, mezcla de sentidos {mixing:P0} | peores:{jams}");
                    }

                    break;
                }

                case "sitios": // sitios [ETIQUETA] : cuánta gente usa los bancos, las terrazas, los corrillos y los miradores.
                {
                    int kinds = Enum.GetValues(typeof(GranVia.Core.StreetPlaceKind)).Length;
                    int[] places = new int[kinds], used = new int[kinds], going = new int[kinds];
                    string text = "no hay";
                    if (CrowdCommands.TryCountPlaces(places, used, going))
                    {
                        text = string.Empty;
                        for (int i = 0; i < kinds; i++)
                        {
                            text += $" {(GranVia.Core.StreetPlaceKind)i}: {used[i]} en uso, {going[i]} llegando o saliendo, de {places[i]} |";
                        }
                    }

                    Log($"Sitios {(parts.Length > 1 ? parts[1] : "")}:{text}");
                    break;
                }

                case "uso": // uso TIPO [N] [DISTANCIA] [ALTURA] [GIRO] : la cámara delante del sitio N de ese tipo (Bench, Terrace, Chat, Look).
                {
                    var street = FindAnyObjectByType<GranVia.Environment.StreetEnvironment>();
                    var kind = (GranVia.Core.StreetPlaceKind)Enum.Parse(typeof(GranVia.Core.StreetPlaceKind), parts[1], true);
                    int skip = parts.Length > 2 ? (int)Number(parts[2]) : 0;
                    foreach (GranVia.Core.StreetPlace place in street.Places)
                    {
                        if (place.Kind != kind || skip-- > 0)
                        {
                            continue;
                        }

                        float distance = parts.Length > 3 ? Number(parts[3]) : 3.5f;
                        float height = parts.Length > 4 ? Number(parts[4]) : 1.9f;
                        float yaw = parts.Length > 5 ? Number(parts[5]) : 25f;
                        Vector3 target = new Vector3(place.Stand.x, place.Position.y - (place.IsSeat ? 0.49f : 0f), place.Stand.y);
                        Vector3 eye = target + Quaternion.Euler(0f, yaw, 0f) * new Vector3(place.Facing.x, 0f, place.Facing.y) * distance + Vector3.up * height;
                        Vector3 look = (target + Vector3.up * 0.8f - eye).normalized;
                        FindAnyObjectByType<FirstPersonPlayer>().DebugCamera(eye, Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg, -Mathf.Asin(look.y) * Mathf.Rad2Deg);
                        Log($"uso: {kind} en {place.Stand.x:0.0} {place.Stand.y:0.0}");
                        break;
                    }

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

                case "quietos": // quietos ETIQUETA SEGUNDOS [DX DZ RADIO] : quién se queda quieto y cuánto; aparte, la zona a DX DZ del jugador.
                {
                    Vector3 feet = FindAnyObjectByType<FirstPersonPlayer>().transform.position;
                    var zone = new Unity.Mathematics.float2(feet.x, feet.z);
                    if (parts.Length > 4)
                    {
                        zone += new Unity.Mathematics.float2(Number(parts[3]), Number(parts[4]));
                    }

                    var stillness = new CrowdStillness(zone, parts.Length > 5 ? Number(parts[5]) : 6f);
                    float end = Time.time + Number(parts[2]);
                    while (Time.time < end)
                    {
                        float before = Time.time;
                        yield return new WaitForSeconds(0.2f);
                        stillness.Sample(Time.time - before);
                    }

                    Log($"Quietos {parts[1]}: {stillness.Summary()}");
                    break;
                }

                case "sentados": // Dispara de mentira a cada persona sentada, de frente, de lado y por detrás: a cuántas se les puede dar.
                {
                    var hits = new System.Collections.Generic.List<CrowdCommands.RayHit>();
                    bool Reaches(Vector3 from, Vector3 to, int mask)
                    {
                        var shot = new Ray(from, (to - from).normalized);
                        float reach = Physics.Raycast(shot, out RaycastHit wall, 60f, mask, QueryTriggerInteraction.Ignore) ? wall.distance : 60f;
                        CrowdCommands.PickAgentsAlongRay(shot, reach, hits);
                        return hits.Exists(hit => CrowdCommands.TryGetLivingAgentPosition(hit.Agent, out Unity.Mathematics.float3 feet)
                            && Vector2.Distance(new Vector2(feet.x, feet.z), new Vector2(to.x, to.z)) < 0.6f);
                    }

                    var blockers = new System.Collections.Generic.Dictionary<string, int>();
                    int seated = 0;
                    var reached = new int[4];
                    foreach (GranVia.Core.StreetPlace place in FindAnyObjectByType<GranVia.Environment.StreetEnvironment>().Places)
                    {
                        Vector3 chest = (Vector3)place.Position + Vector3.up * 0.45f;
                        if (!place.IsSeat || seated >= 300 || !Reaches(chest + Vector3.up * 0.8f, chest, 0))
                        {
                            continue;
                        }

                        seated++;
                        for (int side = 0; side < 4; side++)
                        {
                            Vector3 away = Quaternion.Euler(0f, 90f * side, 0f) * new Vector3(place.Facing.x, 0f, place.Facing.y);
                            Vector3 gun = chest + away * 4f + Vector3.up * 0.8f;
                            if (Reaches(gun, chest, Physics.DefaultRaycastLayers))
                            {
                                reached[side]++;
                            }
                            else
                            {
                                string blocker = Physics.Raycast(gun, (chest - gun).normalized, out RaycastHit wall, 60f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                                    ? $"{place.Kind} {wall.collider.name} {wall.collider.bounds.size:0.0}" : $"{place.Kind} nada";
                                blockers[blocker] = blockers.TryGetValue(blocker, out int times) ? times + 1 : 1;
                            }
                        }
                    }

                    Log($"sentados: {seated}; se les da de frente {reached[0]}, de lado {reached[1]} y {reached[3]}, por detrás {reached[2]}; tapan: " + string.Join(" · ", blockers));
                    break;
                }

                case "tirosentados": // tirosentados N [METROS] : se pone ante N personas sentadas, apunta y dispara una vez el arma que lleve; cuántas mueren.
                {
                    var player = FindAnyObjectByType<FirstPersonPlayer>();
                    var hits = new System.Collections.Generic.List<CrowdCommands.RayHit>();
                    float away = parts.Length > 2 ? Number(parts[2]) : 3.5f;
                    int tried = 0, killed = 0, other = 0, missed = 0, next = 0;
                    GranVia.Core.StreetPlace[] places = System.Linq.Enumerable.ToArray(FindAnyObjectByType<GranVia.Environment.StreetEnvironment>().Places);
                    for (; next < places.Length && tried < (int)Number(parts[1]); next += 7)
                    {
                        GranVia.Core.StreetPlace place = places[next];
                        Vector3 chest = (Vector3)place.Position + Vector3.up * 0.45f;
                        Vector3 stand = chest + new Vector3(place.Facing.x, 0f, place.Facing.y) * away;
                        if (!place.IsSeat || !player.DebugPlace(stand.x, stand.z, 0f, 0f))
                        {
                            continue;
                        }

                        yield return new WaitForSeconds(1.2f); // Que acabe el disparo anterior y, si toca, la recarga.
                        CrowdCommands.PickAgentsAlongRay(new Ray(chest + Vector3.up * 2f, Vector3.down), 3f, hits);
                        if (hits.Count == 0)
                        {
                            continue;
                        }

                        Unity.Entities.Entity target = hits[0].Agent;
                        Vector3 look = Quaternion.LookRotation(chest - Camera.main.transform.position).eulerAngles;
                        player.DebugPlace(stand.x, stand.z, look.y, Mathf.DeltaAngle(0f, look.x));
                        yield return null;
                        yield return null;
                        Transform eye = Camera.main.transform;
                        CrowdCommands.PickAgentsAlongRay(new Ray(eye.position, eye.forward), 60f, hits);
                        bool blocked = hits.Count > 0 && hits[0].Agent != target;
                        Arsenal.Instance.DebugFire(0.05f);
                        yield return new WaitForSeconds(0.3f);
                        tried++;
                        if (tried <= 12)
                        {
                            bool wall = Physics.Raycast(eye.position, eye.forward, out RaycastHit solid, 60f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                            Log($"  {place.Kind} arma {Arsenal.Instance.Current} {Arsenal.Instance.GunInfo.ammo}; ojo {eye.position} pecho {chest} desvío {Vector3.Angle(eye.forward, chest - eye.position):0.0}; en la línea {hits.Count}, objetivo {hits.FindIndex(hit => hit.Agent == target)}, sólido {(wall ? solid.collider.name + $" {solid.distance:0.0}" : "nada")}");
                        }

                        if (!CrowdCommands.TryGetLivingAgentPosition(target, out _))
                        {
                            killed++;
                        }
                        else if (blocked)
                        {
                            other++;
                        }
                        else
                        {
                            missed++;
                        }
                    }

                    Log($"tirosentados: {tried} disparos a {away} m; muertos {killed}, con otra persona delante {other}, fallados {missed}");
                    break;
                }

                case "muertos": // muertos [ETIQUETA] : cuántos han caído y las almas que hay.
                    CrowdCommands.TryGetPopulation(out CrowdPopulation fallen);
                    Log($"muertos {(parts.Length > 1 ? parts[1] : string.Empty)}: {fallen.Dead}, almas {SoulBank.Instance.Souls:0}");
                    break;

                case "despiece": // despiece [ETIQUETA] [ALTURA] : muertos y reventados en trozos (explosiones) desde el último «despiece», para comparar armas explosivas; con ALTURA, la cámara libre mira desde ahí arriba donde han reventado
                {
                    CrowdRagdoll.Shattered -= CountShattered;
                    CrowdRagdoll.Shattered += CountShattered;
                    CrowdCommands.TryGetPopulation(out CrowdPopulation now);
                    Log($"despiece {(parts.Length > 1 ? parts[1] : string.Empty)}: muertos {now.Dead - _deadBefore}, en trozos {_shattered}, cortes {_shatteredJoints}");
                    if (parts.Length > 2 && _shattered > 0)
                    {
                        float above = Number(parts[2]);
                        FindAnyObjectByType<FirstPersonPlayer>().DebugCamera(_shatteredAt / _shattered + new Vector3(-0.5f * above, above, 0f), 90f, 63f);
                    }

                    _deadBefore = now.Dead;
                    _shatteredAt = Vector3.zero;
                    _shattered = _shatteredJoints = 0;
                    break;
                }

                case "iman": // iman [medir] : lanza el imán de almas hacia delante, sin comprarlo
                    Lab.LabArsenal.Instance.Find<Lab.SoulMagnet>().OnPress();
                    if (parts.Length > 1 && parts[1] == "medir")
                    {
                        yield return MeasureMagnet();
                    }

                    break;

                case "suelto": // suelto NOMBRE [N] [DISTANCIA] : la cámara ante el objeto activo N con ese nombre (Gafas, Bombin), p. ej. lo que se le cae a un muerto.
                {
                    var loose = Array.FindAll(FindObjectsByType<Rigidbody>(FindObjectsSortMode.None), body => body.name == parts[1]);
                    int which = parts.Length > 2 ? (int)Number(parts[2]) : 0;
                    Log($"suelto: {loose.Length} {parts[1]}");
                    if (which < loose.Length)
                    {
                        float far = parts.Length > 3 ? Number(parts[3]) : 1.6f;
                        FindAnyObjectByType<FirstPersonPlayer>().DebugCamera(loose[which].position + new Vector3(-0.64f, 0.77f, 0f) * far, 90f, 50f);
                        Log($"suelto: a {loose[which].position}, cinemático {loose[which].isKinematic}");
                    }

                    break;
                }

                case "rafaga": // rafaga NOMBRE [N] : N fotogramas seguidos, para ver si algo parpadea (con «efecto lento 0», todo quieto).
                {
                    var burst = new Texture2D[parts.Length > 2 ? (int)Number(parts[2]) : 6];
                    for (int i = 0; i < burst.Length; i++)
                    {
                        yield return new WaitForEndOfFrame();
                        burst[i] = ScreenCapture.CaptureScreenshotAsTexture();
                    }

                    // Se escriben al final: guardar entre medias cambiaría el ritmo de los fotogramas.
                    for (int i = 0; i < burst.Length; i++)
                    {
                        File.WriteAllBytes(Path.Combine(folder, $"{parts[1]}_{i}.png"), burst[i].EncodeToPNG());
                        Destroy(burst[i]);
                    }

                    Log($"Ráfaga {parts[1]}: {burst.Length} fotogramas");
                    break;
                }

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

        private DevFilm _film;

        private DevFilm Film => _film != null ? _film : _film = gameObject.AddComponent<DevFilm>();

        private int _deadBefore;
        private int _shattered;
        private int _shatteredJoints;
        private Vector3 _shatteredAt;

        private void CountShattered(CrowdRagdoll body)
        {
            _shattered++;
            _shatteredJoints += body.SeveredLimbs;
            _shatteredAt += body.transform.position;
        }

        private void OnDestroy() => CrowdRagdoll.Shattered -= CountShattered;

        private IEnumerator PlagueShot(string crowd, float distance, float height)
        {
            Log($"plaga, la anterior: {Lab.PlagueChain.LastReport}");
            Lab.LabArsenal lab = Lab.LabArsenal.Instance;
            if (lab == null || !lab.Pick<Lab.PlagueChain>())
            {
                Log("plaga: solo en el laboratorio");
                yield break;
            }

            Arsenal.Instance.Select(WeaponId.Lab);
            if (crowd.Length == 0)
            {
                yield break;
            }

            var player = FindAnyObjectByType<FirstPersonPlayer>();
            var weapon = lab.Find<Lab.PlagueChain>();
            var people = new List<CrowdCommands.NearAgent>();
            CrowdCommands.CollectNearestAgents(Camera.main.transform.position, 60f, people);
            var ranked = new List<(int count, Vector3 feet)>();
            foreach (CrowdCommands.NearAgent one in people)
            {
                int count = 0;
                foreach (CrowdCommands.NearAgent other in people)
                {
                    count += Unity.Mathematics.math.distancesq(one.Position, other.Position) < weapon.Hop * weapon.Hop ? 1 : 0;
                }

                ranked.Add((count - 1, one.Position));
            }

            if (crowd == "paredes")
            {
                int pairs = 0, blocked = 0;
                string example = string.Empty;
                for (int i = 0; i < people.Count; i++)
                {
                    for (int j = i + 1; j < people.Count && pairs < 40000; j++)
                    {
                        Vector3 a = (Vector3)people[i].Position + Vector3.up * 1.25f;
                        Vector3 b = (Vector3)people[j].Position + Vector3.up * 1.25f;
                        if ((a - b).sqrMagnitude > weapon.Hop * weapon.Hop)
                        {
                            continue;
                        }

                        pairs++;
                        if (!Lab.PlagueChain.Clear(a, b))
                        {
                            blocked++;
                            if (blocked <= 40 && Physics.Linecast(a, b, out RaycastHit wall, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !example.Contains(wall.collider.name))
                            {
                                example += " " + wall.collider.name;
                            }
                        }
                    }
                }

                Log($"plaga paredes: {blocked} de {pairs} parejas tapadas;{example}");
                yield break;
            }

            // Con poca gente, entre 1 y 3 al lado: con ninguno no habría cadena que ver.
            ranked.RemoveAll(one => crowd == "poca" && (one.count < 1 || one.count > 3));
            ranked.Sort((a, b) => b.count.CompareTo(a.count));
            foreach ((int count, Vector3 feet) in ranked)
            {
                for (int side = 0; side < 8; side++)
                {
                    Vector3 toward = Quaternion.AngleAxis(side * 45f, Vector3.up) * Vector3.forward;
                    Vector3 spot = feet - toward * distance;
                    if (!Lab.PlagueChain.Clear(spot + Vector3.up * 1.7f, feet + Vector3.up * 1.3f) || !player.DebugPlace(spot.x, spot.z, side * 45f, 3f))
                    {
                        continue;
                    }

                    yield return null;
                    yield return null;
                    Log($"plaga {crowd}: {count} a menos de {weapon.Hop:0.0} m");
                    weapon.OnPress();
                    if (height > 0f)
                    {
                        Vector3 eye = spot + Vector3.up * height;
                        player.DebugCamera(eye, side * 45f, Mathf.Atan2(height - 1f, distance) * Mathf.Rad2Deg);
                    }

                    yield break;
                }
            }

            Log($"plaga {crowd}: nadie que sirva entre {people.Count}");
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

        /// <summary>Tajos como los de la guadaña (cuerpos partidos, con ragdoll) delante del jugador, uno cada 0,4 s.</summary>
        private static IEnumerator Sweep(float seconds, float degrees, float pitch)
        {
            var player = FindAnyObjectByType<FirstPersonPlayer>();
            float yaw = player.DebugYaw;
            Arsenal.Instance.DebugFire(seconds);
            for (float start = Time.time; Time.time < start + seconds;)
            {
                player.DebugAim(yaw + degrees * Mathf.Sin((Time.time - start) * 1.3f), pitch);
                yield return null;
            }
        }

        private static IEnumerator Reap(float seconds, float reach)
        {
            var player = FindAnyObjectByType<FirstPersonPlayer>();
            for (float end = Time.time + seconds; Time.time < end;)
            {
                Transform eye = Camera.main.transform;
                Vector3 feet = player.transform.position;
                Vector3 forward = Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized;
                Vector3 cutNormal = Quaternion.AngleAxis(20f, forward) * Vector3.up;
                CrowdCommands.KillInArc(feet, forward, reach, 70f, -eye.right, 6.5f, feet.y + 1.1f, cutNormal);
                yield return new WaitForSeconds(0.4f);
            }
        }

        /// <summary>
        /// Tajos de verdad (<see cref="ScytheAttack.StartSwing"/>) donde más gente hay. En cada uno apunta a los que estaban a
        /// su alcance justo antes, cuántos han muerto y si eran los más a mano, y qué hacen los demás un segundo después.
        /// </summary>
        private IEnumerator CountSwings(string label, int swings, float radius)
        {
            var player = FindAnyObjectByType<FirstPersonPlayer>();
            ScytheAttack scythe = ScytheAttack.Instance;
            if (radius >= 0f)
            {
                scythe.Radius = radius;
            }

            Unity.Entities.EntityManager entities = Unity.Entities.World.DefaultGameObjectInjectionWorld.EntityManager;
            using Unity.Entities.EntityQuery alive = entities.CreateEntityQuery(new Unity.Entities.EntityQueryBuilder(Unity.Collections.Allocator.Temp)
                .WithAll<CrowdAgent, AgentFear>().WithDisabled<AgentDeath>().WithNone<AgentUntouchable>());
            float reach = 1.9f + scythe.Radius; // Como sweepReach y sweepHalfAngle.
            int cap = scythe.MaxVictims(scythe.Radius);
            var inside = new List<(Unity.Entities.Entity agent, float score, float distance)>();
            int totalInside = 0, totalKilled = 0, mostKilled = 0, best = 0, spared = 0, scared = 0;
            float farther = 0f;
            var living = new List<(Unity.Entities.Entity agent, Vector3 feet)>();
            var detail = new StringBuilder();
            for (int n = 0; n < swings; n++)
            {
                // El sitio con más gente: el peatón con más vecinos, de una muestra.
                Vector3 spot = Vector3.zero;
                ReadLiving(alive, living);
                int most = -1;
                for (int i = n; i < living.Count; i += Mathf.Max(1, living.Count / 150))
                {
                    int neighbours = 0;
                    for (int j = 0; j < living.Count; j++)
                    {
                        neighbours += (living[i].feet - living[j].feet).sqrMagnitude < 6.25f ? 1 : 0;
                    }

                    if (neighbours > most)
                    {
                        most = neighbours;
                        spot = living[i].feet;
                    }
                }

                player.DebugPlace(spot.x, spot.z - 1.7f, 0f, 0f);
                yield return new WaitForSeconds(0.15f);
                scythe.StartSwing(Arsenal.Instance.View);

                // Hasta que cae alguien, se apunta en cada frame quién está a su alcance.
                int killed = 0;
                Vector3 feet = player.transform.position;
                for (float end = Time.time + 1f; Time.time < end && killed == 0;)
                {
                    inside.Clear();
                    feet = player.transform.position;
                    Vector3 ahead = Vector3.ProjectOnPlane(Camera.main.transform.forward, Vector3.up).normalized;
                    var arc = new CrowdKillCommand
                    {
                        Mode = CrowdKillMode.Arc,
                        Center = new Unity.Mathematics.float2(feet.x, feet.z),
                        Direction = new Unity.Mathematics.float2(ahead.x, ahead.z),
                        Radius = reach,
                        MinCos = Mathf.Cos(72f * Mathf.Deg2Rad),
                    };
                    ReadLiving(alive, living);
                    foreach ((Unity.Entities.Entity agent, Vector3 at) in living)
                    {
                        if (arc.Reaches(new Unity.Mathematics.float2(at.x, at.z), out float score))
                        {
                            inside.Add((agent, score, new Vector2(at.x - feet.x, at.z - feet.z).magnitude));
                        }
                    }

                    yield return null;
                    foreach (var one in inside)
                    {
                        killed += IsDead(entities, one.agent) ? 1 : 0;
                    }
                }

                inside.Sort((a, b) => a.score.CompareTo(b.score));
                for (int i = 0; i < inside.Count && i < killed; i++)
                {
                    best += IsDead(entities, inside[i].agent) ? 1 : 0;
                }

                yield return new WaitForSeconds(0.9f);
                foreach (var one in inside)
                {
                    if (!CrowdCommands.TryGetLivingAgentPosition(one.agent, out Unity.Mathematics.float3 now))
                    {
                        continue;
                    }

                    spared++;
                    scared += entities.GetComponentData<AgentFear>(one.agent).Value > 0.2f ? 1 : 0;
                    farther += new Vector2(now.x - feet.x, now.z - feet.z).magnitude - one.distance;
                }

                totalInside += inside.Count;
                totalKilled += killed;
                mostKilled = Mathf.Max(mostKilled, killed);
                detail.Append($" {inside.Count}>{killed}");
            }

            float count = Mathf.Max(1, swings);
            Log($"contartajos {label}: radio {scythe.Radius:0.0} m, tope {cap}, {swings} tajos · al alcance {totalInside / count:0.0}"
                + $" · muertos por tajo {totalKilled / count:0.0} (máximo {mostKilled})"
                + $" · eran los más a mano {best}/{totalKilled} · se libran {spared}: asustados {scared}, se alejan {farther / Mathf.Max(1, spared):0.0} m en 1 s ·{detail}");
        }

        private static void ReadLiving(Unity.Entities.EntityQuery alive, List<(Unity.Entities.Entity agent, Vector3 feet)> living)
        {
            living.Clear();
            using var agents = alive.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (Unity.Entities.Entity agent in agents)
            {
                if (CrowdCommands.TryGetLivingAgentPosition(agent, out Unity.Mathematics.float3 feet))
                {
                    living.Add((agent, feet));
                }
            }
        }

        private static bool IsDead(Unity.Entities.EntityManager entities, Unity.Entities.Entity agent)
            => entities.Exists(agent) && entities.IsComponentEnabled<AgentDeath>(agent);

        /// <summary>Anda hacia delante a paso normal: mueve el CharacterController después del jugador, así su velocidad es la de andar.</summary>
        private static IEnumerator WalkForward(float seconds, float speed)
        {
            var controller = FindAnyObjectByType<FirstPersonPlayer>().GetComponent<CharacterController>();
            for (float end = Time.time + seconds; Time.time < end;)
            {
                yield return null;
                Vector3 ahead = Vector3.ProjectOnPlane(Camera.main.transform.forward, Vector3.up).normalized;
                controller.Move((ahead * speed + Vector3.down * 2f) * Time.deltaTime);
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

        private void ReportDeathKinds(string label)
        {
            Unity.Entities.World world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            Unity.Entities.EntityManager entityManager = world.EntityManager;
            using Unity.Entities.EntityQuery query = entityManager.CreateEntityQuery(typeof(CrowdAgent), typeof(AgentDeath));
            using Unity.Collections.NativeArray<Unity.Entities.Entity> dead = query.ToEntityArray(Unity.Collections.Allocator.Temp);
            var counts = new int[2, 4]; // [bala?, ragdoll | horneada | cedido | esperando]
            foreach (Unity.Entities.Entity agent in dead)
            {
                AgentDeath death = entityManager.GetComponentData<AgentDeath>(agent);
                int kind = entityManager.HasComponent<AgentRagdolled>(agent) ? 0
                    : death.Rigid ? (death.Elapsed >= 999f ? 2 : 1)
                    : 3;
                counts[death.Shot ? 1 : 0, kind]++;
            }

            Log($"comomueren {label}: bala ragdoll={counts[1, 0]} horneada={counts[1, 1]} cedido={counts[1, 2]} esperando={counts[1, 3]}"
                + $" | otros ragdoll={counts[0, 0]} horneada={counts[0, 1]} cedido={counts[0, 2]} esperando={counts[0, 3]}"
                + $" | horneados de cerca={CrowdCommands.CountNearBakedDeaths(Camera.main.transform.position)}");
        }

        private void ReportBodies()
        {
            int moving = 0, total = 0, slow = 0, crawling = 0;
            float fastest = 0f, stretched = 0f, highest = 0f;
            var sunken = new StringBuilder(); // Trozos que han atravesado el suelo.
            int sunkenCount = 0;
            foreach (CrowdRagdoll body in FindObjectsByType<CrowdRagdoll>(FindObjectsSortMode.None))
            {
                total++;
                moving += body.IsSimulating ? 1 : 0;
                float speed = body.MaxSpeed();
                slow += body.IsSimulating && speed < 0.15f ? 1 : 0;
                crawling += body.IsSimulating && speed >= 0.15f && speed < 1f ? 1 : 0;
                fastest = Mathf.Max(fastest, body.MaxSpeed());
                foreach (Rigidbody part in body.Bodies)
                {
                    stretched = Mathf.Max(stretched, Vector3.Distance(part.position, body.Hips.position));
                    if (part.position.y < body.transform.position.y - 1f)
                    {
                        sunkenCount++;
                        if (sunkenCount <= 12)
                        {
                            sunken.Append($" {body.name}/{part.name} {part.position.y - body.transform.position.y:0.0}");
                        }
                    }
                }

                highest = Mathf.Max(highest, body.Hips.position.y - Camera.main.transform.position.y);
            }

            int pool = FindObjectsByType<CrowdRagdoll>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            int corpses = Unity.Entities.World.DefaultGameObjectInjectionWorld?.GetExistingSystemManaged<CrowdRagdollSystem>()?.Corpses?.Count ?? 0;
            Log($"cuerpos: {total} muñecos en uso de {pool} en el pool, {corpses} cadáveres fijos, {moving} en movimiento ({slow} ya parados sin congelar, {crawling} temblando a menos de 1 m/s), máximo {fastest:0.0} m/s, parte más lejana de su cadera {stretched:0.00} m, el más alto {highest:0.0} m sobre la vista, bajo el suelo {sunkenCount}:{sunken}");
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

        private void HandTouchOne(float minDistance)
        {
            DeathArmView arm = DeathArmView.Instance;
            Transform view = Camera.main.transform;
            Unity.Entities.Entity agent = Unity.Entities.Entity.Null;
            for (float offset = 0f; offset < 40f && agent == Unity.Entities.Entity.Null; offset += 2f)
            {
                foreach (float sign in new[] { 1f, -1f })
                {
                    if (agent == Unity.Entities.Entity.Null)
                    {
                        Vector3 direction = Quaternion.AngleAxis(offset * sign, Vector3.up) * Vector3.ProjectOnPlane(view.forward, Vector3.up).normalized;
                        CrowdCommands.TryPickAgent(new Ray(view.position + Vector3.down * 0.5f + direction * minDistance, direction), 3.2f - minDistance * 0.6f, out agent, out _);
                    }
                }
            }

            if (arm == null || !CrowdCommands.TryGetLivingAgentPosition(agent, out Unity.Mathematics.float3 feet))
            {
                Log("tocarmano: nadie a tiro");
                return;
            }

            Vector3 chest = (Vector3)feet + Vector3.up * 1.25f;
            Unity.Entities.Entity target = agent;
            void OnContact(bool reached)
            {
                arm.Contact -= OnContact;
                Vector3 touch = chest + Vector3.ProjectOnPlane(view.position - chest, Vector3.up).normalized * 0.14f;
                bool touched = reached && CrowdCommands.KillWithTouch(target, touch);

                Log($"tocarmano: {(reached ? "llega" : "no llega")}, {(touched ? "muere" : "no muere")}");
            }

            arm.Contact += OnContact;
            if (!arm.TryStartTouch(chest))
            {
                arm.Contact -= OnContact;
                Log("tocarmano: la mano no puede");
            }
        }

        /// <summary>
        /// Para la cápsula de Steam: el jugador, en primera persona, a <paramref name="distance"/> m delante de un peatón
        /// que viene hacia él (girado <paramref name="yawOffset"/> grados para que no quede centrado) y la mano le toca
        /// el pecho a <paramref name="height"/> m; al llegar el dedo, muere con su mancha de tinta.
        /// </summary>
        /// <summary>Los peatones con cada silueta de cameo.</summary>
        private static List<(int cameo, Unity.Entities.Entity agent)> Cameos(out CrowdLookBook looks)
        {
            var found = new List<(int, Unity.Entities.Entity)>();
            looks = FindAnyObjectByType<CrowdSimulationBootstrap>()?.Looks;
            Unity.Entities.EntityManager entities = Unity.Entities.World.DefaultGameObjectInjectionWorld.EntityManager;
            using Unity.Entities.EntityQuery query = entities.CreateEntityQuery(typeof(CrowdAgent), typeof(AgentSilhouette));
            using Unity.Collections.NativeArray<Unity.Entities.Entity> agents = query.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (Unity.Entities.Entity agent in agents)
            {
                int silhouette = entities.GetComponentData<AgentSilhouette>(agent).Index;
                if (looks != null && silhouette >= looks.FirstCameo)
                {
                    found.Add((silhouette - looks.FirstCameo, agent));
                }
            }

            return found;
        }

        private void CountCameos()
        {
            var count = new Dictionary<int, int>();
            List<(int cameo, Unity.Entities.Entity agent)> found = Cameos(out CrowdLookBook looks);
            foreach ((int cameo, _) in found)
            {
                count.TryGetValue(cameo, out int before);
                count[cameo] = before + 1;
            }

            var wrong = new List<string>();
            int total = looks == null ? 0 : looks.SilhouetteCount - looks.FirstCameo;
            for (int i = 0; i < total; i++)
            {
                count.TryGetValue(i, out int times);
                if (times != 1)
                {
                    wrong.Add($"{looks.CameoName(looks.FirstCameo + i)} x{times}");
                }
            }

            CrowdCommands.TryGetPopulation(out CrowdPopulation population);
            Log($"cameos: {total} distintos entre {population.Spawned} personas; los que no salen justo una vez: {(wrong.Count == 0 ? "ninguno" : string.Join(", ", wrong))}");
        }

        private void ViewAction(string[] parts)
        {
            var wanted = (CrowdAction)Enum.Parse(typeof(CrowdAction), parts[1], true);
            int skip = parts.Length > 2 ? (int)Number(parts[2]) : 0;
            Unity.Entities.EntityManager entities = Unity.Entities.World.DefaultGameObjectInjectionWorld.EntityManager;
            using Unity.Entities.EntityQuery query = entities.CreateEntityQuery(typeof(CrowdAgent), typeof(AgentAction));
            using Unity.Collections.NativeArray<Unity.Entities.Entity> agents = query.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (Unity.Entities.Entity agent in agents)
            {
                if (entities.GetComponentData<AgentAction>(agent).Current != wanted
                    || !CrowdCommands.TryGetLivingAgentPosition(agent, out Unity.Mathematics.float3 feet) || skip-- > 0)
                {
                    continue;
                }

                Vector3 eye = (Vector3)feet + Vector3.up * (parts.Length > 4 ? Number(parts[4]) : 2.4f)
                    + Quaternion.Euler(0f, parts.Length > 5 ? Number(parts[5]) : 25f, 0f) * CrowdCommands.GetAgentForward(agent) * (parts.Length > 3 ? Number(parts[3]) : 3f);
                Vector3 look = ((Vector3)feet + Vector3.up - eye).normalized;
                FindAnyObjectByType<FirstPersonPlayer>().DebugCamera(eye, Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg, -Mathf.Asin(look.y) * Mathf.Rad2Deg);
                Log($"veraccion: {wanted} en {feet}");
                return;
            }

            Log($"veraccion: nadie hace {wanted}");
        }

        private void CountActions()
        {
            Unity.Entities.EntityManager entities = Unity.Entities.World.DefaultGameObjectInjectionWorld.EntityManager;
            using Unity.Entities.EntityQuery query = entities.CreateEntityQuery(typeof(CrowdAgent), typeof(AgentAction));
            using Unity.Collections.NativeArray<AgentAction> actions = query.ToComponentDataArray<AgentAction>(Unity.Collections.Allocator.Temp);
            var count = new SortedDictionary<CrowdAction, int>();
            foreach (AgentAction action in actions)
            {
                count.TryGetValue(action.Current, out int before);
                count[action.Current] = before + 1;
            }

            Log("acciones: " + string.Join(", ", count.Select(pair => $"{pair.Key} {pair.Value}")));
        }

        /// <summary>Alguien de la calle se pone a hacer una acción, por donde va <paramref name="at"/> (0..1), y la cámara le mira.</summary>
        private bool StageAction(int number, float at, float distance, float yawOffset)
        {
            Unity.Entities.EntityManager entities = Unity.Entities.World.DefaultGameObjectInjectionWorld.EntityManager;
            using Unity.Entities.EntityQuery query = entities.CreateEntityQuery(typeof(CrowdAgent), typeof(AgentAction));
            using Unity.Collections.NativeArray<Unity.Entities.Entity> agents = query.ToEntityArray(Unity.Collections.Allocator.Temp);
            var positions = new Vector3[agents.Length];
            for (int i = 0; i < agents.Length; i++)
            {
                positions[i] = CrowdCommands.TryGetLivingAgentPosition(agents[i], out Unity.Mathematics.float3 spot) ? spot : Vector3.one * 1e6f;
            }

            for (int i = 0; i < 400; i++)
            {
                int index = (number * 1009 + 13 + i * 37) % agents.Length;
                Unity.Entities.Entity agent = agents[index];
                AgentAction action = entities.GetComponentData<AgentAction>(agent);
                if (action.Habit != CrowdAction.None || action.Current != CrowdAction.None || action.IsStopping
                    || entities.GetComponentData<AgentActivity>(agent).Stage != ActivityStage.None
                    || !CrowdCommands.TryGetLivingAgentPosition(agent, out Unity.Mathematics.float3 feet))
                {
                    continue;
                }

                // Que no haya nadie entre la cámara y él, ni la cámara dentro de otro.
                Vector3 view = Quaternion.Euler(0f, yawOffset, 0f) * CrowdCommands.GetAgentForward(agent) * distance;
                bool blocked = false;
                for (int j = 0; j < positions.Length && !blocked; j++)
                {
                    Vector3 offset = positions[j] - positions[index];
                    float along = Mathf.Clamp01(Vector3.Dot(offset, view) / view.sqrMagnitude);
                    blocked = j != index && (offset - view * along).sqrMagnitude < 0.55f;
                }

                if (blocked)
                {
                    continue;
                }

                var act = (CrowdAction)(CrowdActionTable.First + number);
                action.Current = act;
                action.Habit = action.IsStanding ? CrowdAction.None : act;
                action.Time = at;
                action.Variant = (byte)(number * 7);
                action.Repeats = 9;
                entities.SetComponentData(agent, action);
                entities.SetComponentData(agent, new AgentAnimationPhase { Value = AgentAnimationPhase.Action(act, at) });
                Vector3 forward = CrowdCommands.GetAgentForward(agent);
                Vector3 target = (Vector3)feet + Vector3.up * 0.95f;
                Vector3 eye = (Vector3)feet + Quaternion.Euler(0f, yawOffset, 0f) * forward * distance + Vector3.up * 1.35f;
                Vector3 look = (target - eye).normalized;
                FindAnyObjectByType<FirstPersonPlayer>().DebugCamera(eye, Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg, -Mathf.Asin(look.y) * Mathf.Rad2Deg);
                Log($"accion {number}: {act}");
                return true;
            }

            Log($"accion {number}: nadie libre");
            return false;
        }

        /// <summary>Usa sin parar el arma de la mano (con Sentencia, su Q), girando poco a poco. No espera a acabar.</summary>
        private static IEnumerator PrestigeAttack(float seconds, float turn)
        {
            PrestigeRunner.Instance.ResetCount(); // Se mide desde el primer ataque: si no, la espera de antes baja los «por minuto».
            var attacker = FindAnyObjectByType<FirstPersonPlayer>();
            float end = Time.unscaledTime + seconds;
            float next = 0f;
            Arsenal arsenal = Arsenal.Instance;
            if (Prestige.Has(PrestigeSkill.Sentence))
            {
                PrestigeRunner.Instance.Sentence.DebugHold(seconds);
            }
            else if (!arsenal.WieldsScythe && arsenal.Current != WeaponId.Lab)
            {
                arsenal.DebugFire(seconds);
            }

            while (Time.unscaledTime < end)
            {
                attacker.Turn(turn * Time.unscaledDeltaTime);
                ScytheAttack scythe = ScytheAttack.Instance;
                if (arsenal.WieldsScythe && scythe.Readiness >= 1f && arsenal.View.CanAct)
                {
                    scythe.StartSwing(arsenal.View);
                }
                else if (arsenal.Current == WeaponId.Launcher && Time.time >= next)
                {
                    next = Time.time + 0.4f; // Un clic por granada.
                    arsenal.DebugFire(0.1f);
                }
                else if (arsenal.Current == WeaponId.Lab && Time.time >= next && arsenal.View.CanAct)
                {
                    Lab.LabWeapon staff = Lab.LabArsenal.Instance.Current;
                    next = Time.time + staff.Interval;
                    staff.OnPress();
                }

                yield return null;
            }
        }

        /// <summary>Solo para esta sesión de captura: no toca el <see cref="CrowdRenderConfig"/>.</summary>
        private void SetCrowdDetail(float meters)
        {
            var system = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<CrowdDetailLevelSystem>();
            const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            System.Reflection.FieldInfo boundaries = typeof(CrowdDetailLevelSystem).GetField("_boundaries", Hidden);
            var before = (Unity.Mathematics.float3)boundaries.GetValue(system);
            boundaries.SetValue(system, new Unity.Mathematics.float3(meters, Mathf.Max(meters * 2f, before.y), before.z));
            typeof(CrowdDetailLevelSystem).GetField("_actionDistance", Hidden).SetValue(system, meters);
            Log($"detalle: modelo bueno hasta {meters:0} m (antes {before.x:0})");
        }

        /// <summary>Busca el ángulo desde el que nadie tapa al cameo y, cuando lo hay, deja la cámara siguiéndolo de frente.</summary>
        private IEnumerator FollowCameo(int cameo, float seconds, float distance, float height, float aim)
        {
            Unity.Entities.Entity agent = Cameos(out CrowdLookBook looks).FirstOrDefault(found => found.cameo == cameo).agent;
            var near = new List<Vector4>();
            float yaw = 0f;
            float best = -1f;
            for (float waited = 0f; waited < 12f && best < 0.75f; waited += Time.deltaTime)
            {
                if (!CrowdCommands.TryGetLivingAgentPosition(agent, out Unity.Mathematics.float3 feet))
                {
                    Log($"seguircameo {cameo}: no está vivo");
                    yield break;
                }

                near.Clear();
                CrowdCommands.CollectLivingInRadius(feet, distance + 1f, near);
                best = -1f;
                for (float angle = -50f; angle <= 50f; angle += 5f)
                {
                    float clear = ClearView(feet, Quaternion.Euler(0f, angle, 0f) * (Vector3)CrowdCommands.GetAgentForward(agent), distance, near);
                    if (clear > best)
                    {
                        (best, yaw) = (clear, angle);
                    }
                }

                yield return null;
            }

            Log($"seguircameo {cameo}: {looks.CameoName(looks.FirstCameo + cameo)}, hueco {best:0.00} m, giro {yaw:0}");
            StartCoroutine(KeepFollowing(agent, seconds, distance, height, aim, yaw));
        }

        /// <summary>Metros libres entre la línea de la cámara al cameo y el peatón que más se le arrima.</summary>
        private static float ClearView(Vector3 feet, Vector3 direction, float distance, List<Vector4> near)
        {
            float clear = 2f;
            foreach (Vector4 other in near)
            {
                Vector3 offset = new Vector3(other.x - feet.x, 0f, other.z - feet.z);
                if (offset.sqrMagnitude < 0.01f)
                {
                    continue; // Él mismo.
                }

                float along = Vector3.Dot(offset, direction);
                if (along > 0.1f && along < distance + 0.5f)
                {
                    clear = Mathf.Min(clear, (offset - direction * along).magnitude);
                }
            }

            return clear;
        }

        private IEnumerator KeepFollowing(Unity.Entities.Entity agent, float seconds, float distance, float height, float aim, float yaw)
        {
            var player = FindAnyObjectByType<FirstPersonPlayer>();
            Vector3 heading = Vector3.zero;
            for (float time = 0f; time < seconds && CrowdCommands.TryGetLivingAgentPosition(agent, out Unity.Mathematics.float3 feet); time += Time.deltaTime)
            {
                Vector3 forward = CrowdCommands.GetAgentForward(agent);
                heading = heading == Vector3.zero ? forward : Vector3.Slerp(heading, forward, 1f - Mathf.Exp(-2f * Time.deltaTime));
                Vector3 eye = (Vector3)feet + Quaternion.Euler(0f, yaw, 0f) * heading * distance + Vector3.up * height;
                Vector3 look = ((Vector3)feet + Vector3.up * aim - eye).normalized;
                player.DebugCamera(eye, Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg, -Mathf.Asin(look.y) * Mathf.Rad2Deg);
                yield return null;
            }
        }

        private bool ViewCameo(int cameo, float distance, float height, float yawOffset)
        {
            List<(int cameo, Unity.Entities.Entity agent)> found = Cameos(out CrowdLookBook looks);
            foreach ((int index, Unity.Entities.Entity agent) in found)
            {
                if (index != cameo || !CrowdCommands.TryGetLivingAgentPosition(agent, out Unity.Mathematics.float3 feet))
                {
                    continue;
                }

                Vector3 forward = CrowdCommands.GetAgentForward(agent);
                Vector3 target = (Vector3)feet + Vector3.up * 0.95f;
                Vector3 eye = (Vector3)feet + Quaternion.Euler(0f, yawOffset, 0f) * forward * distance + Vector3.up * height;
                Vector3 look = (target - eye).normalized;
                FindAnyObjectByType<FirstPersonPlayer>().DebugCamera(eye, Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg, -Mathf.Asin(look.y) * Mathf.Rad2Deg);
                Log($"vercameo {cameo}: {looks.CameoName(looks.FirstCameo + cameo)} en {feet.x:0.0} {feet.z:0.0}");
                return true;
            }

            Log($"vercameo {cameo}: no está vivo");
            return false;
        }

        private Unity.Entities.Entity _lastOne;

        private IEnumerator LeaveOnlyOne(bool woman)
        {
            // Con hueco delante si se puede; si no, cada vez con menos: al morir los demás se queda libre.
            Vector3 center = FindAnyObjectByType<FirstPersonPlayer>().transform.position;
            Unity.Mathematics.float3 feet = default;
            bool found = false;
            for (float clearance = 5f; clearance >= 0f && !found; clearance -= 1f)
            {
                found = woman ? TryFindWoman(center, out _lastOne, out feet)
                    : CrowdCommands.TryFindOncomingAgent(center, 60f, clearance, 0, out _lastOne, out feet, out _);
            }

            if (!found)
            {
                Log($"ultimo: nadie que ande cerca de {center}");
                yield break;
            }

            var others = new List<CrowdCommands.NearAgent>();
            for (int pass = 0; pass < 5; pass++)
            {
                others.Clear();
                CrowdCommands.CollectNearestAgents(feet, 2000f, others);
                int killed = others.Count(other => other.Agent != _lastOne && CrowdCommands.Kill(other.Agent));
                Log($"ultimo: {killed} muertos de {others.Count}");
                yield return new WaitForSeconds(0.5f);
            }
        }

        /// <summary>Copia que se puede leer de una textura que solo está en la gráfica.</summary>
        private static Texture2D Readable(Texture2D source)
        {
            RenderTexture target = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(source, target);
            RenderTexture before = RenderTexture.active;
            RenderTexture.active = target;
            var copy = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0f, 0f, source.width, source.height), 0, 0);
            copy.Apply();
            RenderTexture.active = before;
            RenderTexture.ReleaseTemporary(target);
            return copy;
        }

        /// <summary>La que ande más cerca con vestido, melena, sin sombrero y con la boca abierta (la que se anima luego en el montaje).</summary>
        private static bool TryFindWoman(Vector3 center, out Unity.Entities.Entity agent, out Unity.Mathematics.float3 feet)
        {
            const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            CrowdLookBook looks = FindAnyObjectByType<CrowdSimulationBootstrap>().Looks;
            var recipes = (List<CrowdLookRecipe>)typeof(CrowdLookBook).GetField("_recipes", Hidden).GetValue(looks);
            var wardrobe = (CrowdWardrobe)typeof(CrowdLookBook).GetField("_wardrobe", Hidden).GetValue(looks);
            int[] dresses = { wardrobe.FindPiece("Torso_Vestido"), wardrobe.FindPiece("Torso_VestidoRayas") };
            int[] hairs = { wardrobe.FindPiece("Pelo_Melena"), wardrobe.FindPiece("Pelo_Coleta"), wardrobe.FindPiece("Pelo_MelenaCorta") };
            int mouth = wardrobe.FindPiece("Boca_Susto");
            Texture2D colors = Readable((Texture2D)typeof(CrowdLookBook).GetField("_colors", Hidden).GetValue(looks));
            Unity.Entities.EntityManager entities = Unity.Entities.World.DefaultGameObjectInjectionWorld.EntityManager;
            var near = new List<CrowdCommands.NearAgent>();
            CrowdCommands.CollectNearestAgents(center, 80f, near);
            foreach (CrowdCommands.NearAgent other in near)
            {
                CrowdLookRecipe look = recipes[entities.GetComponentData<AgentSilhouette>(other.Agent).Index];
                if (look.Cameo == null && look.Hat < 0 && look.Living.Contains(mouth) && look.Living.Any(dresses.Contains) && look.Living.Any(hairs.Contains)
                    && colors.GetPixel((int)CrowdLookZone.Skin, (int)entities.GetComponentData<AgentLook>(other.Agent).Value).grayscale > 0.68f // Piel clara: de noche se le ve la boca.
                    && Unity.Mathematics.math.length(entities.GetComponentData<AgentVelocity>(other.Agent).Value) > 0.6f)
                {
                    (agent, feet) = (other.Agent, other.Position);
                    return true;
                }
            }

            (agent, feet) = (Unity.Entities.Entity.Null, default);
            return false;
        }

        private void FaceTheLastOne(float distance, float yawOffset, float pitch)
        {
            if (!CrowdCommands.TryGetLivingAgentPosition(_lastOne, out Unity.Mathematics.float3 feet))
            {
                Log("ponerse: el último ya no está");
                return;
            }

            Vector3 heading = CrowdCommands.GetAgentForward(_lastOne);
            Vector3 spot = (Vector3)feet + heading * distance;
            bool placed = FindAnyObjectByType<FirstPersonPlayer>().DebugPlace(spot.x, spot.z, Mathf.Atan2(-heading.x, -heading.z) * Mathf.Rad2Deg + yawOffset, pitch);
            Log($"ponerse: {(placed ? "delante" : "no hay suelo")}");
        }

        private IEnumerator PortraitTouch(float distance, float yawOffset, float pitch, int skip, float height, float lead)
        {
            var player = FindAnyObjectByType<FirstPersonPlayer>();
            DeathArmView arm = DeathArmView.Instance;
            if (player == null || arm == null
                || !CrowdCommands.TryFindOncomingAgent(Camera.main.transform.position, 25f, distance + 1.2f, skip,
                    out Unity.Entities.Entity agent, out Unity.Mathematics.float3 feet, out Unity.Mathematics.float3 heading))
            {
                Log("retrato: nadie que venga de frente");
                yield break;
            }

            Vector3 spot = (Vector3)feet + (Vector3)heading * distance;
            float yaw = Mathf.Atan2(-heading.x, -heading.z) * Mathf.Rad2Deg + yawOffset;
            if (!player.DebugPlace(spot.x, spot.z, yaw, pitch))
            {
                Log("retrato: no hay suelo delante del peatón");
                yield break;
            }

            yield return null;
            yield return null;
            if (!CrowdCommands.TryGetLivingAgentPosition(agent, out feet))
            {
                Log("retrato: el peatón ya no está");
                yield break;
            }

            Transform view = Camera.main.transform;
            Vector3 chest = (Vector3)feet + Vector3.up * height;
            Vector3 touch = chest + Vector3.ProjectOnPlane(view.position - chest, Vector3.up).normalized * 0.14f;
            void OnContact(bool reached)
            {
                arm.Contact -= OnContact;
                bool touched = reached && lead <= 0f && CrowdCommands.KillWithTouch(agent, touch);
                Log($"retrato: {(reached ? "llega" : "no llega")}, {(touched ? "muere" : "no muere")}");
            }

            arm.Contact += OnContact;
            if (!arm.TryStartTouch(touch))
            {
                arm.Contact -= OnContact;
                Log("retrato: la mano no puede");
                yield break;
            }

            Log($"retrato: peatón a {Vector3.Distance(view.position, chest):0.00} m");
            if (lead > 0f)
            {
                StartCoroutine(KillAfter(agent, touch, Mathf.Max(0f, DeathArmView.ContactTime - lead)));
            }
        }

        /// <summary>
        /// El jugador, con la motosierra, a <paramref name="distance"/> m delante de un peatón que viene de frente y mirándole;
        /// aprieta el gatillo un momento: la motosierra arranca a todo gas y da el tajo vertical (lo acaba sola).
        /// </summary>
        private IEnumerator ChainsawChop(float distance, int skip)
        {
            var player = FindAnyObjectByType<FirstPersonPlayer>();
            if (player == null
                || !CrowdCommands.TryFindOncomingAgent(Camera.main.transform.position, 25f, distance + 1.2f, skip,
                    out Unity.Entities.Entity agent, out Unity.Mathematics.float3 feet, out Unity.Mathematics.float3 heading))
            {
                Log("motosierra: nadie que venga de frente");
                yield break;
            }

            if (Arsenal.Instance.Current != WeaponId.Chainsaw)
            {
                Arsenal.Instance.Select(WeaponId.Chainsaw);
                yield return new WaitForSeconds(0.9f);
            }

            Vector3 spot = (Vector3)feet + (Vector3)heading * distance;
            float yaw = Mathf.Atan2(-heading.x, -heading.z) * Mathf.Rad2Deg;
            if (!player.DebugPlace(spot.x, spot.z, yaw, 6f))
            {
                Log("motosierra: no hay suelo delante del peatón");
                yield break;
            }

            yield return null;
            Arsenal.Instance.DebugFire(0.45f);
            bool alive = CrowdCommands.TryGetLivingAgentPosition(agent, out feet);
            Log($"motosierra: arma {Arsenal.Instance.Current}, peatón a {Vector3.Distance(player.transform.position, (Vector3)feet):0.00} m ({(alive ? "vivo" : "ya no")})");
        }

        /// <summary>
        /// El jugador, con el cuchillo, a <paramref name="distance"/> m delante de un peatón que viene de frente; una sola
        /// puñalada (o las que quepan en <paramref name="hold"/> segundos de clic), con fotos repartidas en 0,9 s o en lo que dure, y a qué distancia de la víctima ha quedado.
        /// </summary>
        private IEnumerator KnifeStab(float distance, int skip, int frames, float hold, string folder)
        {
            var player = FindAnyObjectByType<FirstPersonPlayer>();
            if (Arsenal.Instance.Current != WeaponId.Knife)
            {
                Arsenal.Instance.Select(WeaponId.Knife);
                yield return new WaitForSeconds(0.9f);
            }

            if (player == null
                || !CrowdCommands.TryFindOncomingAgent(Camera.main.transform.position, 25f, distance + 1.2f, skip,
                    out Unity.Entities.Entity agent, out Unity.Mathematics.float3 feet, out Unity.Mathematics.float3 heading))
            {
                Log("cuchillo: nadie que venga de frente");
                yield break;
            }

            Vector3 spot = (Vector3)feet + (Vector3)heading * distance;
            if (!player.DebugPlace(spot.x, spot.z, Mathf.Atan2(-heading.x, -heading.z) * Mathf.Rad2Deg, 12f))
            {
                Log("cuchillo: no hay suelo delante del peatón");
                yield break;
            }

            yield return null;
            float scale = Time.timeScale;
            Time.timeScale = 0.2f; // Las fotos tardan: a cámara lenta caen donde toca.
            Arsenal.Instance.DebugFire(hold);
            float span = Mathf.Max(0.9f, hold + 0.2f);
            float last = -1f;
            for (int n = 1; n <= frames; n++)
            {
                for (float until = Time.time + span / frames; Time.time < until;)
                {
                    yield return null;
                    if (CrowdCommands.TryGetLivingAgentPosition(agent, out feet))
                    {
                        Vector3 offset = (Vector3)feet - player.transform.position;
                        last = new Vector2(offset.x, offset.z).magnitude;
                    }
                }

                yield return new WaitForEndOfFrame();
                RenderCamera(Camera.main, 960, 540, Path.Combine(folder, $"cuchillo_{distance:0.0}_a{n}.png"));
            }

            Time.timeScale = scale;
            bool alive = CrowdCommands.TryGetLivingAgentPosition(agent, out feet);
            Log($"cuchillo: empieza a {distance:0.00} m, la hoja entra a {last:0.00} m ({(alive ? "sigue vivo" : "muerto")})");
        }

        /// <summary>Un lanzamiento de la guadaña búmeran mirando a otro lado: comprueba que no se la pierde de vista.</summary>
        private IEnumerator BoomerangView(float turn, int photos, string label, float turnTime, string folder)
        {
            var player = FindAnyObjectByType<FirstPersonPlayer>();
            Transform eye = Arsenal.Instance.View.Eye;
            Vector3 direction = Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized;
            GameObject model = Arsenal.Instance.View.CloneScythe(out Vector3 tip, out Vector3 heel, out Bounds bounds);
            int before = Lab.ScytheBoomerangFlight.TotalCuts;
            var flight = Lab.ScytheBoomerangFlight.Launch(model, tip, heel, bounds, eye.position + direction * 0.8f - Vector3.up * 0.15f,
                direction * Lab.ScytheBoomerang.Speed, eye, Arsenal.Instance.Sounds, 1f, Lab.ScytheBoomerang.CurrentReach, null);
            float start = Time.time, seen = 0f, total = 0f, hidden = 0f, longest = 0f, farthest = 0f, step = 0f;
            int taken = 0;
            while (flight != null && Time.time - start < 12f)
            {
                Cursor.lockState = CursorLockMode.None; // Con el ratón suelto no se mira: que nadie mueva la cámara a mitad de la prueba.
                yield return new WaitForEndOfFrame();
                if (flight == null)
                {
                    break;
                }

                Vector3 at = flight.transform.position;
                Vector3 screen = Camera.main.WorldToViewportPoint(at);
                bool visible = screen.z > 0f && screen.x > 0f && screen.x < 1f && screen.y > 0f && screen.y < 1f;
                total += Time.deltaTime;
                seen += visible ? Time.deltaTime : 0f;
                hidden = visible ? 0f : hidden + Time.deltaTime;
                longest = Mathf.Max(longest, hidden);
                farthest = Mathf.Max(farthest, Vector3.Distance(at, eye.position));
                if (taken < photos && Time.time - start >= step)
                {
                    step += 2.2f / photos;
                    RenderCamera(Camera.main, 960, 540, Path.Combine(folder, $"{label}_{++taken}.png"));
                }

                float age = Time.time - start;
                player.Turn(turnTime <= 0f || (age > 0.3f && age < 0.3f + turnTime) ? turn * Time.deltaTime : 0f);
            }

            Log($"bumeranvista {label}: giro {turn:0} grados/s, vuelo {total:0.0} s, a la vista {100f * seen / Mathf.Max(total, 0.01f):0} %, lo más que se pierde {longest:0.00} s, "
                + $"llega a {farthest:0.0} m, cortes {Lab.ScytheBoomerangFlight.TotalCuts - before}");
        }

        /// <summary>Lleva la motosierra al tope con el clic apretado y mide lo que tarda en poder cortar otra vez.</summary>
        private IEnumerator OverheatSaw(string folder)
        {
            Chainsaw saw = Arsenal.Instance.Chainsaw;
            saw.DebugHeat(0.999f);
            Arsenal.Instance.DebugFire(12f);
            float limit = Time.time + 3f;
            while (!saw.Stalled && Time.time < limit)
            {
                saw.DebugHeat(0.999f);
                yield return null;
            }

            float start = Time.time, cold = -1f;
            int cuts = Chainsaw.TotalCuts;
            bool shot = false;
            while (saw.Stalled && Time.time - start < 9f)
            {
                if (cold < 0f && saw.Heat <= 0f)
                {
                    cold = Time.time - start;
                }

                if (!shot && Time.time - start > 1.2f)
                {
                    shot = true;
                    yield return new WaitForEndOfFrame();
                    Texture2D screen = ScreenCapture.CaptureScreenshotAsTexture();
                    File.WriteAllBytes(Path.Combine(folder, "sobrecalentada.png"), screen.EncodeToPNG());
                    Destroy(screen);
                }

                yield return null;
            }

            int during = Chainsaw.TotalCuts - cuts;
            float back = Time.time - start;
            yield return new WaitForSeconds(3f);
            Log($"sobrecalentar: barra vacía a los {cold:0.0} s, arranca a los {back:0.0} s, cortes entre medias {during}, en los 3 s siguientes {Chainsaw.TotalCuts - cuts - during}, calada {saw.Stalled}");
        }

        /// <summary>La motosierra con el clic mantenido, andando entre la gente.</summary>
        private IEnumerator SawSpree(float seconds, int photos, float pitch, string folder)
        {
            if (Arsenal.Instance.Current != WeaponId.Chainsaw)
            {
                Arsenal.Instance.Select(WeaponId.Chainsaw);
                yield return new WaitForSeconds(1.4f);
            }

            var player = FindAnyObjectByType<FirstPersonPlayer>();
            player.DebugAim(player.DebugYaw, pitch);
            int first = Chainsaw.TotalCuts, stalls = Chainsaw.TotalStalls, seen = first, taken = 0;
            float hottest = 0f;
            Arsenal.Instance.DebugFire(seconds);
            StartCoroutine(WalkForward(seconds, 1.5f));
            for (float end = Time.time + seconds; Time.time < end;)
            {
                player.Turn(Mathf.Sin(Time.time * 1.3f) * 70f * Time.deltaTime);
                yield return new WaitForEndOfFrame();
                hottest = Mathf.Max(hottest, Arsenal.Instance.Chainsaw.Heat);
                if (Chainsaw.TotalCuts == seen)
                {
                    continue;
                }

                seen = Chainsaw.TotalCuts;
                if (taken < photos)
                {
                    yield return new WaitForSeconds(0.08f); // Que haya aparecido el muñeco.
                    yield return new WaitForEndOfFrame();
                    RenderCamera(Camera.main, 960, 540, Path.Combine(folder, $"serrar_{++taken}.png"));
                }
            }

            int cuts = Chainsaw.TotalCuts - first;
            Log($"serrar: {cuts} en {seconds:0.0} s ({cuts / seconds:0.00}/s), calada {Chainsaw.TotalStalls - stalls} veces, calor máximo {hottest:0.00}; último {Chainsaw.LastCut}");
        }

        /// <summary>Puñaladas seguidas entre la gente: comprueba que a todo el que muere se le ve.</summary>
        private IEnumerator KnifeSpree(float seconds, int photos, string folder)
        {
            if (Arsenal.Instance.Current != WeaponId.Knife)
            {
                Arsenal.Instance.Select(WeaponId.Knife);
                yield return new WaitForSeconds(0.9f);
            }

            var player = FindAnyObjectByType<FirstPersonPlayer>();
            KnifeRig rig = Arsenal.Instance.View.Knife;
            int seen = rig.FleshHits, hits = 0, outside = 0;
            float left = 1f, right = 0f;
            var places = new StringBuilder();
            Arsenal.Instance.DebugFire(seconds);
            StartCoroutine(WalkForward(seconds, 1.5f));
            for (float end = Time.time + seconds; Time.time < end;)
            {
                player.Turn(Mathf.Sin(Time.time * 1.3f) * 70f * Time.deltaTime);
                yield return new WaitForEndOfFrame();
                if (rig.FleshHits == seen)
                {
                    continue;
                }

                seen = rig.FleshHits;
                hits++;
                Vector3 screen = Camera.main.WorldToViewportPoint(rig.LastFlesh);
                left = Mathf.Min(left, screen.x);
                right = Mathf.Max(right, screen.x);
                outside += screen.z <= 0f || screen.x < 0.05f || screen.x > 0.95f || screen.y < 0.03f || screen.y > 0.97f ? 1 : 0;
                Vector3 gap = rig.LastFlesh - player.transform.position;
                places.Append($" {hits}:({screen.x:0.00} {screen.y:0.00}, a {new Vector2(gap.x, gap.z).magnitude:0.00} m y {gap.y:0.00} de alto)");
                if (hits <= photos)
                {
                    yield return new WaitForSeconds(0.1f); // Que haya aparecido el muñeco y se abra la tinta.
                    yield return new WaitForEndOfFrame();
                    RenderCamera(Camera.main, 960, 540, Path.Combine(folder, $"cuchillazo_{hits}.png"));
                }
            }

            Log($"cuchillazos: {hits} aciertos, de {left:0.00} a {right:0.00} del ancho de la pantalla, {outside} fuera de la vista;{places}");
        }

        /// <summary>
        /// Como <see cref="ChainsawChop"/>, pero apuntando a donde da cada corte y con el tajo que toca: vertical (lo parte
        /// en dos), lado (vertical junto a su hombro izquierdo: también), diagonal, cintura, cabeza y piernas (el
        /// horizontal a esa altura). Combo: tres clics seguidos apuntando al pecho, el tajo que salga.
        /// </summary>
        private IEnumerator ChainsawCut(string kind, float distance, int skip, int frames, string folder)
        {
            var player = FindAnyObjectByType<FirstPersonPlayer>();
            if (player == null
                || !CrowdCommands.TryFindOncomingAgent(Camera.main.transform.position, 25f, distance + 1.2f, skip,
                    out Unity.Entities.Entity agent, out Unity.Mathematics.float3 feet, out Unity.Mathematics.float3 heading))
            {
                Log("sierra: nadie que venga de frente");
                yield break;
            }

            if (Arsenal.Instance.Current != WeaponId.Chainsaw)
            {
                Arsenal.Instance.Select(WeaponId.Chainsaw);
                yield return new WaitForSeconds(0.9f);
            }

            CrowdCommands.TryGetLivingAgentPosition(agent, out feet); // Ha seguido andando mientras salía la sierra.

            Vector3 spot = (Vector3)feet + (Vector3)heading * distance;
            float yaw = Mathf.Atan2(-heading.x, -heading.z) * Mathf.Rad2Deg;
            if (!player.DebugPlace(spot.x, spot.z, yaw, 6f))
            {
                Log("sierra: no hay suelo delante del peatón");
                yield break;
            }

            yield return null;
            (float height, float side, ChainsawSwingKind? swing) = kind switch
            {
                "lado" => (1.15f, 0.2f, ChainsawSwingKind.Vertical),
                "diagonal" => (1.2f, 0f, ChainsawSwingKind.Diagonal),
                "cintura" => (1.12f, 0f, ChainsawSwingKind.Horizontal),
                "cabeza" => (1.6f, 0f, ChainsawSwingKind.Horizontal),
                "piernas" => (0.45f, 0f, ChainsawSwingKind.Horizontal),
                "combo" => (1.15f, 0f, (ChainsawSwingKind?)null),
                _ => (1.15f, 0f, ChainsawSwingKind.Vertical),
            };

            // Viene andando: cuando baje la espada estará algo más cerca. Se apunta a donde estará.
            // Los ojos: los del jugador (la cámara puede estar aún donde la dejó la foto anterior).
            CrowdCommands.TryGetLivingAgentPosition(agent, out feet);
            Vector3 eye = player.transform.position + Vector3.up * 1.7f;
            Vector3 toward = (Vector3)feet + (Vector3)heading * 0.45f - eye; // Donde estará al bajar la espada.
            float ahead = Mathf.Max(0.6f, new Vector2(toward.x, toward.z).magnitude);
            yaw = Mathf.Atan2(toward.x, toward.z) * Mathf.Rad2Deg;
            float pitch = Mathf.Atan2(eye.y - (feet.y + height), ahead) * Mathf.Rad2Deg;
            player.DebugAim(yaw + Mathf.Atan2(side, ahead) * Mathf.Rad2Deg, pitch);
            yield return null;

            int clicks = kind == "combo" ? 3 : 1;
            for (int i = 0; i < clicks; i++)
            {
                Chainsaw.DebugNextSwing = swing;
                Arsenal.Instance.DebugFire(0.06f);
                if (frames > 0 && i == 0)
                {
                    // Fotos a lo largo del tajo (el de más duración son 0,62 s).
                    for (int n = 1; n <= frames; n++)
                    {
                        yield return new WaitForSeconds(0.66f / frames);
                        yield return new WaitForEndOfFrame();
                        RenderCamera(Camera.main, 960, 540, Path.Combine(folder, $"{kind}_a{n}.png"));
                    }

                    continue;
                }

                yield return new WaitForSeconds(0.3f);
            }

            yield return new WaitForSeconds(frames > 0 ? 0.1f : 0.45f);
            // Qué le ha quedado al muñeco más cercano al corte: partido (mitad) o qué articulaciones se cortaron.
            string result = "sin muñeco";
            float best = 2.5f;
            foreach (CrowdRagdoll ragdoll in FindObjectsByType<CrowdRagdoll>(FindObjectsSortMode.None))
            {
                Rigidbody body = ragdoll.isActiveAndEnabled ? ragdoll.GetComponentInChildren<Rigidbody>() : null;
                float near = body != null ? Vector3.Distance(body.position, Chainsaw.LastCutFeet) : float.MaxValue;
                if (near < best)
                {
                    best = near;
                    result = ragdoll.HalfSide != 0 ? $"mitad {(ragdoll.HalfSide < 0 ? "izquierda" : "derecha")}" : ragdoll.Plan.ToString();
                }
            }

            Log($"sierra {kind}: {Chainsaw.LastCut} -> {result}");
        }

        /// <summary>La cámara libre, de frente al corte de una mitad (<paramref name="side"/> -1 izquierda, 1 derecha) y un poco por encima.</summary>
        private void LookAtHalfSection(int side, float distance, float height)
        {
            foreach (CrowdRagdoll ragdoll in FindObjectsByType<CrowdRagdoll>(FindObjectsSortMode.None))
            {
                if (!ragdoll.isActiveAndEnabled || ragdoll.HalfSide != side || !ragdoll.TryGetHalfSection(out Vector3 target, out Vector3 outward))
                {
                    continue;
                }

                Vector3 eye = target + outward * distance + Vector3.up * height;
                if (eye.y < target.y + 0.1f)
                {
                    eye.y = target.y + 0.1f;
                }

                Vector3 look = (target - eye).normalized;
                FindAnyObjectByType<FirstPersonPlayer>().DebugCamera(eye, Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg, -Mathf.Asin(look.y) * Mathf.Rad2Deg);
                Log($"vercara: {(side > 0 ? "derecha" : "izquierda")} en {target}, sale hacia {outward}");
                return;
            }

            Log("vercara: no hay esa mitad");
        }

        private (Vector3 a, Vector3 b) _lastHalves;
        private bool _hasHalves;

        /// <summary>La cámara libre mira las dos mitades del último partido de arriba abajo, desde su lado y algo por encima.</summary>
        private void LookAtHalves(float distance, float height, float turn)
        {
            CrowdRagdoll left = null;
            CrowdRagdoll right = null;
            foreach (CrowdRagdoll ragdoll in FindObjectsByType<CrowdRagdoll>(FindObjectsSortMode.None))
            {
                if (!ragdoll.isActiveAndEnabled || ragdoll.HalfSide == 0)
                {
                    continue;
                }

                if (ragdoll.HalfSide < 0)
                {
                    left = ragdoll;
                }
                else
                {
                    right = ragdoll;
                }
            }

            Vector3 a;
            Vector3 b;
            float speedA = 0f;
            float speedB = 0f;
            if (left == null && right == null)
            {
                if (!_hasHalves)
                {
                    Log("vermitades: nadie partido de arriba abajo");
                    return;
                }

                // Ya son cadáveres fijos (sin muñeco): donde se vieron por última vez.
                a = _lastHalves.a;
                b = _lastHalves.b;
            }
            else
            {
                a = (left != null ? left : right).Center(out speedA);
                b = (right != null ? right : left).Center(out speedB);
                _lastHalves = (a, b);
                _hasHalves = true;
            }
            Vector3 target = 0.5f * (a + b);
            Vector3 across = Vector3.ProjectOnPlane(b - a, Vector3.up);
            Vector3 side = across.sqrMagnitude > 1e-4f ? Vector3.Cross(Vector3.up, across.normalized) : Vector3.forward;
            Vector3 back = Quaternion.AngleAxis(turn, Vector3.up) * side;
            Vector3 eye = target + back * distance + Vector3.up * height;
            Vector3 look = (target - eye).normalized;
            FindAnyObjectByType<FirstPersonPlayer>().DebugCamera(eye, Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg, -Mathf.Asin(look.y) * Mathf.Rad2Deg);
            Log($"vermitades: izquierda {(left != null ? left.name : "-")} en {a}, derecha {(right != null ? right.name : "-")} en {b}, " +
                $"separadas {Vector3.Distance(a, b):0.00} m, velocidades {speedA:0.00}/{speedB:0.00} m/s");
        }

        private IEnumerator KillAfter(Unity.Entities.Entity agent, Vector3 touch, float delay)
        {
            yield return new WaitForSeconds(delay);
            Log($"retrato: la tinta se abre ({(CrowdCommands.KillWithTouch(agent, touch) ? "muere" : "no muere")})");
        }

        /// <summary>La cámara (con su pila: los brazos) a una textura, con el posprocesado y sin el HUD de OnGUI.</summary>
        private static void RenderCamera(Camera camera, int width, int height, string path)
        {
            Texture2D pixels = RenderToTexture(camera, width, height);
            File.WriteAllBytes(path, pixels.EncodeToPNG());
            Destroy(pixels);
        }

        internal static Texture2D RenderToTexture(Camera camera, int width, int height)
        {
            var descriptor = new RenderTextureDescriptor(width, height, RenderTextureFormat.ARGB32, 24) { sRGB = true, msaaSamples = 1 };
            RenderTexture target = RenderTexture.GetTemporary(descriptor);
            try
            {
                var request = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = target };
                if (UnityEngine.Rendering.RenderPipeline.SupportsRenderRequest(camera, request))
                {
                    UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(camera, request);
                }
                else
                {
                    RenderTexture previous = camera.targetTexture;
                    camera.targetTexture = target;
                    camera.Render();
                    camera.targetTexture = previous;
                }

                RenderTexture active = RenderTexture.active;
                RenderTexture.active = target;
                var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                pixels.Apply();
                RenderTexture.active = active;
                return pixels;
            }
            finally
            {
                RenderTexture.ReleaseTemporary(target);
            }
        }

        /// <summary>Cuánta gente viva hay a 3, 6 y 18 m del imán mientras tira (y cuántos se ha tragado).</summary>
        private IEnumerator MeasureMagnet()
        {
            for (float limit = Time.time + 6f; Lab.SoulMagnet.Center == null && Time.time < limit;)
            {
                yield return null;
            }

            var found = new List<Vector4>();
            CrowdCommands.TryGetPopulation(out CrowdPopulation before);
            float start = Time.time;
            while (Lab.SoulMagnet.Center is Vector3 center)
            {
                int Near(float radius)
                {
                    found.Clear();
                    return CrowdCommands.CollectLivingInRadius(center, radius, found);
                }

                CrowdCommands.TryGetPopulation(out CrowdPopulation now);
                Log($"iman {Time.time - start:0.0} s: a 3 m {Near(3f)}, a 6 m {Near(6f)}, a 18 m {Near(18f)}, muertos {now.Dead - before.Dead}");
                yield return new WaitForSeconds(0.5f);
            }

            yield return new WaitForSeconds(0.5f);
            CrowdCommands.TryGetPopulation(out CrowdPopulation after);
            Log($"iman, tras reventar: muertos {after.Dead - before.Dead}");
        }

        private void TouchOne(float closeUp)
        {
            Transform view = Camera.main.transform;
            Unity.Entities.Entity agent = Unity.Entities.Entity.Null;
            for (float offset = 0f; offset < 25f && agent == Unity.Entities.Entity.Null; offset += 1f)
            {
                CrowdCommands.TryPickAgent(new Ray(view.position, Quaternion.AngleAxis(offset, Vector3.up) * view.forward), 12f, out agent, out _);
            }

            if (!CrowdCommands.TryGetLivingAgentPosition(agent, out Unity.Mathematics.float3 feet))
            {
                Log("toque: nadie a tiro");
                return;
            }

            // Como ScytheAttack: el pecho, por el lado que mira a la cámara, sobre la ropa.
            Vector3 chest = (Vector3)feet + Vector3.up * 1.25f;
            if (closeUp > 0f)
            {
                Vector3 back = Vector3.ProjectOnPlane(view.position - chest, Vector3.up).normalized;
                Vector3 eye = chest + back * closeUp + Vector3.up * 0.35f;
                Vector3 look = ((Vector3)feet + Vector3.up * 0.9f - eye).normalized;
                FindAnyObjectByType<FirstPersonPlayer>().DebugCamera(eye, Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg, -Mathf.Asin(look.y) * Mathf.Rad2Deg);
            }

            Vector3 touch = chest + Vector3.ProjectOnPlane(view.position - chest, Vector3.up).normalized * 0.14f;
            bool touched = CrowdCommands.KillWithTouch(agent, touch);

            Log($"toque: {(touched ? "sí" : "no")}");
        }

        /// <summary>
        /// Como el tajo de <see cref="ScytheAttack"/>, pero visto de lado: la cámara a <paramref name="distance"/> m del
        /// peatón más cercano y la hoja barriendo de izquierda a derecha en pantalla, inclinada <paramref name="tilt"/> grados.
        /// </summary>
        private void SplitOne(float distance, float tilt, float bladeHeight = -1f)
        {
            Transform view = Camera.main.transform;
            Unity.Entities.Entity agent = Unity.Entities.Entity.Null;
            List<(int cameo, Unity.Entities.Entity agent)> famous = Cameos(out _); // A los famosos no se les parte en las pruebas.
            for (float offset = 0f; offset < 60f && agent == Unity.Entities.Entity.Null; offset += 1f)
            {
                CrowdCommands.TryPickAgent(new Ray(view.position, Quaternion.AngleAxis(offset, Vector3.up) * view.forward), 12f, out agent, out _);
                if (famous.Exists(one => one.agent == agent))
                {
                    agent = Unity.Entities.Entity.Null;
                }
            }

            if (agent == Unity.Entities.Entity.Null)
            {
                CrowdCommands.TryFindAgentInCone(view.position, view.forward, 60f, 180f, out agent, out _); // Con poca gente: el más cercano.
                if (famous.Exists(one => one.agent == agent))
                {
                    Log("partir: el más cercano es un famoso, no se parte");
                    return;
                }

            }

            if (!CrowdCommands.TryGetLivingAgentPosition(agent, out Unity.Mathematics.float3 feet))
            {
                Log("partir: nadie a tiro");
                return;
            }

            Vector3 body = (Vector3)feet + Vector3.up * 1f;
            Vector3 back = Vector3.ProjectOnPlane(view.position - body, Vector3.up).normalized;
            Vector3 eye = body + back * distance + Vector3.up * 0.3f;
            Vector3 look = (body - eye).normalized;
            FindAnyObjectByType<FirstPersonPlayer>().DebugCamera(eye, Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg, -Mathf.Asin(look.y) * Mathf.Rad2Deg);

            // La Muerte, a un lado del peatón; la hoja barre hacia la derecha de la cámara.
            Vector3 sweep = Vector3.Cross(Vector3.up, -back).normalized;
            Vector3 forward = sweep; // Mira hacia el peatón desde su izquierda (en pantalla).
            Vector3 origin = (Vector3)feet - forward * 1f;
            Vector3 cutNormal = Quaternion.AngleAxis(tilt, -back) * Vector3.up;
            if (bladeHeight >= 0f)
            {
                // La hoja pasa a esa altura sobre sus pies, inclinada como la raya.
                Vector3 bladePoint = (Vector3)feet + Vector3.up * bladeHeight;
                CrowdCommands.KillInArc(origin, forward, 1.6f, 25f, sweep, 1.4f, feet.y + 1.1f, cutNormal, bladePoint, cutNormal);
                Log($"cortar: hoja a {bladeHeight:0.00} m de sus pies, raya a {tilt:0}°");
                return;
            }

            CrowdCommands.KillInArc(origin, forward, 1.6f, 25f, sweep, 1.4f, feet.y + 1.1f, cutNormal);
            Log($"partir: tajo a {distance:0.0} m, raya a {tilt:0}°");
        }

        /// <summary>
        /// La cámara mira la mitad de arriba (pecho) o la de abajo (cadera) de un muñeco partido, desde
        /// <paramref name="distance"/> m, <paramref name="height"/> m por encima y girada <paramref name="turn"/> grados.
        /// </summary>
        private void LookAtSplit(bool upper, float distance, float height, float turn)
        {
            foreach (CrowdRagdoll ragdoll in FindObjectsByType<CrowdRagdoll>(FindObjectsSortMode.None))
            {
                if (!ragdoll.isActiveAndEnabled || !ragdoll.IsSplit)
                {
                    continue;
                }

                if (!ragdoll.TryGetSection(upper, out Vector3 target, out Vector3 outward))
                {
                    continue;
                }

                // Delante del corte, un poco por encima y girada alrededor de él.
                Vector3 back = Quaternion.AngleAxis(turn, Vector3.up) * outward;
                Vector3 eye = target + back * distance + Vector3.up * height;
                if (eye.y < target.y + 0.15f)
                {
                    eye.y = target.y + 0.15f;
                }

                Vector3 look = (target - eye).normalized;
                FindAnyObjectByType<FirstPersonPlayer>().DebugCamera(eye, Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg, -Mathf.Asin(look.y) * Mathf.Rad2Deg);
                Log($"vercorte: {(upper ? "arriba" : "abajo")} en {target}, sale hacia {outward}, cadera {ragdoll.Hips.position}, pecho {ragdoll.Chest.position}, ojo {eye}. {ragdoll.DebugSection()}");
                return;
            }

            Log("vercorte: nadie partido");
        }

        /// <summary>
        /// Corta a <paramref name="count"/> peatones y mide, en la malla cortada de cada uno, cuánta superficie está a
        /// distancia cero del corte (UV3.x, ver CrowdCutMesh.AddInkDistances): esa parte brilla entera al morir.
        /// </summary>
        private IEnumerator CheckCutGlow(int count, float radius, bool scythe)
        {
            var player = FindAnyObjectByType<FirstPersonPlayer>();
            Unity.Mathematics.float3 center = player.transform.position;
            int killed = 0;
            for (int i = 0; i < count; i++)
            {
                if (!CrowdCommands.TryFindRandomAgentInRadius(center, radius, (uint)(i + 1), out Unity.Entities.Entity agent, out Unity.Mathematics.float3 feet))
                {
                    break;
                }

                float height = Mathf.Lerp(0.25f, 1.65f, (i * 0.618f) % 1f);
                Vector3 side = Quaternion.AngleAxis(i * 137.5f, Vector3.up) * Vector3.forward;
                Vector3 point = (Vector3)feet + Vector3.up * height + side * 0.25f;
                Vector3 fling = -side * 1.1f + Vector3.up * 0.6f;
                killed += (scythe ? CrowdCommands.KillWithSlash(agent, point, fling, Vector3.up) : CrowdCommands.KillWithSever(agent, point, fling)) ? 1 : 0;
            }

            yield return null;
            yield return null;
            int broken = 0, glowing = 0, uncapped = 0;
            float worst = 0f;
            CrowdRagdoll worstBody = null;
            foreach (CrowdRagdoll body in FindObjectsByType<CrowdRagdoll>(FindObjectsSortMode.None))
            {
                var skinned = body.isActiveAndEnabled && body.IsBroken ? body.GetComponentInChildren<SkinnedMeshRenderer>() : null;
                if (skinned == null)
                {
                    continue;
                }

                broken++;
                float share = GlowShare(skinned.sharedMesh, out bool capped);
                uncapped += capped ? 0 : 1;
                if (share < 0.02f)
                {
                    worstBody = capped || worst > 0f ? worstBody : body; // Sin encendidos, la cámara va a uno sin tapa.
                    continue;
                }

                glowing++;
                Log($"brillos: {skinned.sharedMesh.name} [{body.Plan}] se enciende el {share * 100f:0} %");
                if (share > worst)
                {
                    worst = share;
                    worstBody = body;
                }
            }

            Log($"brillos: {(scythe ? "guadaña" : "búmeran")}, muertos {killed}, rotos {broken}, sin tapa {uncapped}, encendidos {glowing}");
            if (worstBody != null)
            {
                Vector3 target = worstBody.Hips.position;
                Vector3 back = Vector3.ProjectOnPlane(player.transform.position - target, Vector3.up).normalized;
                Vector3 eye = target + back * 2.6f + Vector3.up * 0.5f;
                Vector3 look = (target - eye).normalized;
                player.DebugCamera(eye, Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg, -Mathf.Asin(look.y) * Mathf.Rad2Deg);
            }
        }

        /// <summary>Parte de la superficie (0..1), sin las tapas, que la malla da por pegada al corte.</summary>
        private static float GlowShare(Mesh mesh, out bool capped)
        {
            capped = false;
            var uv = new List<Vector4>();
            var ink = new List<Vector4>();
            mesh.GetUVs(0, uv);
            mesh.GetUVs(3, ink);
            Vector3[] vertices = mesh.vertices;
            int[] triangles = mesh.triangles;
            float near = mesh.bounds.size.magnitude * 1e-4f;
            float total = 0f, lit = 0f;
            for (int t = 0; t + 2 < triangles.Length; t += 3)
            {
                int a = triangles[t], b = triangles[t + 1], c = triangles[t + 2];
                if (uv[a].x > 2.5f)
                {
                    capped = true;
                    continue; // Una tapa: el shader la pinta aparte.
                }

                float area = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]).magnitude;
                total += area;
                lit += ink.Count == 0 || (ink[a].x < near && ink[b].x < near && ink[c].x < near) ? area : 0f;
            }

            return total > 0f ? lit / total : 0f;
        }

        /// <summary>La cámara mira un corte del muñeco desmembrado más reciente: el lado suelto o el muñón.</summary>
        private void LookAtCut(string jointName, bool loose, float distance, float height, float turn)
        {
            if (!System.Enum.TryParse(jointName, true, out CutJoint joint))
            {
                Log($"vertrozo: no conozco la articulación {jointName}");
                return;
            }

            foreach (CrowdRagdoll ragdoll in FindObjectsByType<CrowdRagdoll>(FindObjectsSortMode.None))
            {
                if (!ragdoll.isActiveAndEnabled || !ragdoll.TryGetCut(joint, loose, out Vector3 target, out Vector3 outward))
                {
                    continue;
                }

                Vector3 back = Quaternion.AngleAxis(turn, Vector3.up) * outward;
                Vector3 eye = target + back * distance + Vector3.up * height;
                Vector3 look = (target - eye).normalized;
                FindAnyObjectByType<FirstPersonPlayer>().DebugCamera(eye, Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg, -Mathf.Asin(look.y) * Mathf.Rad2Deg);
                Log($"vertrozo: {joint} {(loose ? "suelto" : "muñón")} en {target}, sale hacia {outward}. {ragdoll.DebugSection()}");
                return;
            }

            Log($"vertrozo: nadie con {joint} cortado");
        }

        private static float Flat(Vector3 a, Unity.Mathematics.float3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        private void MeasureDeathJump()
        {
            var config = Resources.FindObjectsOfTypeAll<CrowdRenderConfig>()[0];
            CrowdAnimationProfile profile = config.AnimationProfile;
            var texture = (Texture2D)profile.NearMaterial.GetTexture("_VatPositionTex");
            int frames = (int)profile.NearMaterial.GetFloat("_VatFrameCount");
            int width = (int)profile.NearMaterial.GetFloat("_VatTextureWidth");
            int rows = (int)profile.NearMaterial.GetFloat("_VatRowsPerFrame");
            int[] triangles = profile.NearMesh.triangles;
            Vector2[] vatIndices = profile.NearMesh.uv;
            var feet = new Vector3(3f, 200f, -7f);
            Quaternion rotation = Quaternion.Euler(0f, 35f, 0f);
            const float Scale = 1.1f;
            for (int f = 0; f < frames; f += 5)
            {
                // Caja del peatón vivo en ese fotograma.
                var living = new Bounds();
                for (int t = 0; t < triangles.Length; t++)
                {
                    int v = (int)vatIndices[triangles[t]].x;
                    Color c = texture.GetPixel(v % width, f * rows + v / width);
                    Vector3 point = feet + rotation * (new Vector3(c.r, c.g, c.b) * Scale);
                    if (t == 0) living = new Bounds(point, Vector3.zero);
                    else living.Encapsulate(point);
                }

                CrowdRagdoll ragdoll = Instantiate(config.RagdollPrefab);
                ragdoll.Activate(feet, rotation, Scale, (float)f / frames, Vector3.zero, Vector3.zero, Color.white);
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
                Log($"fotograma {f}: salto {new Vector2(jump.x, jump.z).magnitude * 100f:0.0} cm en planta, {jump.y * 100f:0.0} cm en altura");
                Destroy(ragdoll.gameObject);
            }
        }
#endif
    }
}
