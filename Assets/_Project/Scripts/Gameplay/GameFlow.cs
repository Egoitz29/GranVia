using System;
using System.Collections;
using GranVia.Core;
using GranVia.Crowd;
using GranVia.Gameplay.Lab;
using GranVia.Gameplay.Upgrades;
using Unity.Entities;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GranVia.Gameplay
{
    /// <summary>
    /// El paso del menú de inicio a los mapas y al revés: la pantalla de carga, y crear y retirar lo de cada partida.
    ///
    /// El marcador, las armas, el jugador y demás no están en las escenas: los crea <see cref="CreateMapObjects"/> al entrar
    /// en un mapa (también al dar a Play en él desde el editor) y se van con su escena. Al salir se tira además el mundo de la
    /// multitud entero y se hace otro, para que nada de un mapa llegue al siguiente.
    /// </summary>
    public sealed class GameFlow : MonoBehaviour
    {
        public const string MenuScene = "Menu";

        private const float FadeSeconds = 0.35f;
        private const float RevealSeconds = 0.9f;

        /// <summary>Lo mínimo que se ve la pantalla de carga, para que dé tiempo a leerla.</summary>
        private const float MinimumSeconds = 2f;

        /// <summary>Si algo falla y la partida no llega a estar lista, no quedarse aquí para siempre.</summary>
        private const float GiveUpSeconds = 60f;

        private static readonly Color Night = new Color(0.022f, 0.018f, 0.022f); // El fondo del árbol.
        private static readonly (string Spanish, string English)[] Phrases =
        {
            ("Hoy hay mucha gente. De momento.", "Quite a crowd today. For now."),
            ("Nadie te espera. Nunca.", "No one is expecting you. They never are."),
            ("Todos tenían planes para mañana.", "They all had plans for tomorrow."),
            ("Sin prisa. No van a ninguna parte.", "No rush. They aren't going anywhere."),
            ("Es solo trabajo. Mucho trabajo.", "It's only work. A lot of work."),
            ("Uno detrás de otro, y se acaba.", "One after another, until it's done."),
        };

        private static GameFlow _instance;

        private GameMap _map; // null: se va al menú.
        private MenuPhotos _photos;
        private float _darkness;
        private string _phrase;
        private float _cover;

        /// <summary>Se está cambiando de escena: los menús no hacen caso.</summary>
        public static bool Busy { get; private set; }

        // ------------------------------------------------------------ Crear lo de cada mapa

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Busy = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Begin()
        {
            CreateMapObjects(SceneManager.GetActiveScene());
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single)
            {
                return;
            }

            if (scene.name == MenuScene)
            {
                CleanUpAfterMap();
            }

            else
            {
                GameInput.MenuOpen = Busy; // Que nadie ande ni dispare detrás de la pantalla de carga.
            }

            CreateMapObjects(scene);
        }

        /// <summary>Cada uno se crea solo si no está ya. En el menú no hace falta ninguno.</summary>
        private static void CreateMapObjects(Scene scene)
        {
            if (scene.name == MenuScene)
            {
                return;
            }

            FirstPersonPlayer.CreateInstance();
            SoulBank.CreateInstance();
            UpgradeSystem.CreateInstance();
            UpgradeTreeMenu.CreateInstance();
            SaveGame.CreateInstance();
            CityAtmosphere.CreateInstance();
            CityAmbience.CreateInstance();
            CityLife.CreateInstance();
            BloodStains.CreateInstance();
            SoulCollectFx.CreateInstance();
            DeathArmView.CreateInstance();
            ScytheAttack.CreateInstance();
            DeathAura.CreateInstance();
            ShadowPower.CreateInstance();
            Arsenal.CreateInstance();
            LabArsenal.CreateInstance();
            DeathAbilities.CreateInstance();
            DeathList.CreateInstance();
            GameHud.CreateInstance();
            GameEnding.CreateInstance();
            PauseMenu.CreateInstance();
            Laboratorio.CreateInstance();
        }

        /// <summary>La escena del mapa ya se ha ido. Deja todo como recién arrancado para el siguiente.</summary>
        private static void CleanUpAfterMap()
        {
            GameInput.SetPaused(false);
            GameInput.MenuOpen = false;
            GameInput.WheelOpen = false;
            GameInput.Cinematic = false;
            Time.timeScale = 1f;
            AudioListener.pause = false;
            CityLife.RestoreHuntKills(0);
            CityState.Reset();

            // La gente sigue en el mundo de Entities aunque su escena ya no esté.
            World world = World.DefaultGameObjectInjectionWorld;
            if (world != null && world.IsCreated)
            {
                ScriptBehaviourUpdateOrder.RemoveWorldFromCurrentPlayerLoop(world);
                world.Dispose();
            }

            DefaultWorldInitialization.Initialize("Default World");
        }

        // ------------------------------------------------------------ Cambiar de escena

        /// <summary>
        /// Entra en un mapa: sigue su partida o, con <paramref name="fromScratch"/>, la borra y empieza otra. Desde otro mapa
        /// (el siguiente, en el resumen final) guarda antes el que se deja.
        /// </summary>
        public static void EnterMap(GameMap map, float darkness, bool fromScratch)
        {
            if (Busy)
            {
                return;
            }

            SaveGame.Instance?.Save(false);
            GameFlow flow = Prepare();
            flow._map = map;
            flow._darkness = fromScratch ? 0f : darkness;
            flow._photos = new MenuPhotos(map.Scene);
            (string spanish, string english) = Phrases[UnityEngine.Random.Range(0, Phrases.Length)];
            flow._phrase = Loc.T(spanish, english);
            flow.StartCoroutine(flow.Enter(fromScratch));
        }

        /// <summary>Guarda la partida y vuelve al menú de inicio.</summary>
        public static void ReturnToMenu()
        {
            if (Busy)
            {
                return;
            }

            SaveGame.Instance?.Save(false);
            GameFlow flow = Prepare();
            flow._map = null;
            flow.StartCoroutine(flow.Return());
        }

        private static GameFlow Prepare()
        {
            Busy = true;
            if (_instance != null)
            {
                _instance.StopAllCoroutines(); // Aún se estaba abriendo el mapa al pedir otra cosa.
                _instance.ReleasePhotos();
            }
            else
            {
                _instance = new GameObject(nameof(GameFlow)).AddComponent<GameFlow>();
                DontDestroyOnLoad(_instance.gameObject);
            }

            return _instance;
        }

        private IEnumerator Enter(bool fromScratch)
        {
            yield return Fade(1f, FadeSeconds);
            float start = Time.realtimeSinceStartup;
            Cursor.visible = false;
            if (fromScratch)
            {
                SaveGame.Delete(_map.Scene);
            }

            if (SceneManager.GetActiveScene().name != MenuScene)
            {
                yield return LeaveMap(); // Siempre por el menú, tapado: allí se deja todo limpio.
            }

            yield return SceneManager.LoadSceneAsync(_map.Scene);
            while (Time.realtimeSinceStartup - start < GiveUpSeconds
                   && (SaveGame.Instance == null || !SaveGame.Instance.Loaded || Time.realtimeSinceStartup - start < MinimumSeconds))
            {
                yield return null;
            }

            // Un momento más: los primeros fotogramas con toda la gente van a tirones.
            yield return new WaitForSecondsRealtime(0.4f);
            if (!GameInput.Cinematic) // En un mapa ya terminado puede haber empezado el final, que lleva su propio ratón.
            {
                GameInput.MenuOpen = false;
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }

            Busy = false;
            yield return Fade(0f, RevealSeconds);
            ReleasePhotos();
        }

        private IEnumerator Return()
        {
            yield return Fade(1f, FadeSeconds);
            yield return LeaveMap();
            Busy = false;
            _cover = 0f; // El menú aparece él solo desde el negro.
        }

        private static IEnumerator LeaveMap()
        {
            // La gente se desmonta antes de pedir la carga: cierra las escenas de física de los muertos, y eso va por delante.
            var crowd = FindAnyObjectByType<CrowdSimulationBootstrap>();
            if (crowd != null)
            {
                DestroyImmediate(crowd.gameObject);
            }

            yield return SceneManager.LoadSceneAsync(MenuScene);
        }

        private IEnumerator Fade(float target, float seconds)
        {
            while (!Mathf.Approximately(_cover, target))
            {
                yield return null;
                _cover = Mathf.MoveTowards(_cover, target, Mathf.Min(Time.unscaledDeltaTime, 0.05f) / seconds);
            }
        }

        private void ReleasePhotos()
        {
            _photos?.Dispose();
            _photos = null;
        }

        private void OnDestroy()
        {
            ReleasePhotos();
            if (_instance == this)
            {
                _instance = null;
                Busy = false;
            }
        }

        // ------------------------------------------------------------ Dibujo

        private void OnGUI()
        {
            GUI.depth = -1000; // Por encima de todo, también del final.
            if (_cover <= 0f || Event.current.type != EventType.Repaint)
            {
                return;
            }

            float alpha = Mathf.SmoothStep(0f, 1f, _cover);
            var screen = new Rect(0f, 0f, Screen.width, Screen.height);
            Color night = HudPainter.WithAlpha(Night, alpha);
            MenuPhotos.Gradient(screen, night, night, false);
            if (_map == null || _photos == null)
            {
                return;
            }

            float u = HudPainter.Unit;
            _photos.Draw(screen, _darkness, new Vector2(0.5f, 0.5f), 1.05f, 0.62f, alpha);
            MenuPhotos.Gradient(new Rect(0f, 0.45f * Screen.height, Screen.width, 0.55f * Screen.height), HudPainter.WithAlpha(Night, 0f), HudPainter.WithAlpha(Night, 0.95f * alpha), true);
            float y = Screen.height - 250f * u;
            HudPainter.Text(new Rect(0f, y, Screen.width, 90f * u), _map.Name, 76f, TextAnchor.MiddleCenter, HudPainter.WithAlpha(HudPainter.BoneWarm, alpha), FontStyle.Bold);
            if (HudPainter.Begin())
            {
                HudPainter.Ornament(new Vector2(0.5f * Screen.width, y + 112f * u), 190f * u, HudPainter.WithAlpha(HudPainter.Violet, 0.6f * alpha));
                HudPainter.End();
            }

            HudPainter.Text(new Rect(0f, y + 130f * u, Screen.width, 44f * u), _phrase, 28f, TextAnchor.MiddleCenter, HudPainter.WithAlpha(HudPainter.Bone, 0.85f * alpha), FontStyle.Italic);
        }
    }

    /// <summary>Una ciudad del juego.</summary>
    public sealed class GameMap
    {
        public static readonly GameMap[] All =
        {
            new GameMap(SaveFiles.OriginalMap, "Gran Vía", "Gran Vía", "La Gran Vía duerme", "The Gran Vía sleeps"),
            new GameMap("CamposEliseos", "Campos Elíseos", "Champs-Élysées", "Los Campos Elíseos duermen", "The Champs-Élysées sleep"),
            new GameMap("TimesSquare", "Times Square", "Times Square", "Times Square duerme", "Times Square sleeps"),
        };

        private readonly string _spanish;
        private readonly string _english;
        private readonly string _endSpanish;
        private readonly string _endEnglish;

        private GameMap(string scene, string spanish, string english, string endSpanish, string endEnglish)
        {
            Scene = scene;
            _spanish = spanish;
            _english = english;
            _endSpanish = endSpanish;
            _endEnglish = endEnglish;
        }

        /// <summary>Nombre de su escena, que es también el de su partida (<see cref="SaveFiles"/>).</summary>
        public string Scene { get; }

        public string Name => Loc.T(_spanish, _english);

        /// <summary>Lo que se lee cuando ya no queda nadie.</summary>
        public string EndTitle => Loc.T(_endSpanish, _endEnglish);

        /// <summary>El que va después en el orden en que se juegan, o null si es el último o no está en el juego.</summary>
        public GameMap Next
        {
            get
            {
                int next = Array.IndexOf(All, this) + 1;
                return next < All.Length && Application.CanStreamedLevelBeLoaded(All[next].Scene) ? All[next] : null;
            }
        }

        /// <summary>El mapa en el que se está; en el laboratorio, la Gran Vía.</summary>
        public static GameMap Current
        {
            get
            {
                string scene = SceneManager.GetActiveScene().name;
                return Array.Find(All, map => map.Scene == scene) ?? All[0];
            }
        }
    }
}
