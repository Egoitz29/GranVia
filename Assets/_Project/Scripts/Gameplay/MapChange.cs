using System;
using System.Reflection;
using GranVia.Core;
using GranVia.Crowd;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace GranVia.Gameplay
{
    /// <summary>
    /// El paso de un mapa al siguiente, desde el resumen final (<see cref="GameEnding"/>). Cada mapa tiene su partida
    /// (<see cref="SaveFiles"/>): la del que se deja queda guardada, y en el otro se sigue la suya o se empieza de cero.
    ///
    /// Casi todo el juego (jugador, armas, marcador, almas…) se crea solo con <see cref="RuntimeInitializeOnLoadMethodAttribute"/>,
    /// que Unity llama una vez, al arrancar, y no en cada escena: al llegar al mapa nuevo se vuelve a llamar aquí a todos.
    /// </summary>
    public static class MapChange
    {
        /// <summary>Los mapas en el orden en que se juegan, por el nombre de su escena.</summary>
        private static readonly string[] Order = { SaveFiles.OriginalMap, "CamposEliseos", "TimesSquare" };

        private static string _target;

        /// <summary>Se está entrando en un mapa desde otro (solo mientras se crean sus sistemas).</summary>
        internal static bool Arriving { get; private set; }

        /// <summary>El mapa que va después de <paramref name="map"/>, o null si es el último o no está en el juego.</summary>
        public static string Next(string map)
        {
            int index = Array.IndexOf(Order, map);
            string next = index >= 0 && index + 1 < Order.Length ? Order[index + 1] : null;
            return next != null && Application.CanStreamedLevelBeLoaded(next) ? next : null;
        }

        /// <summary>El nombre de un mapa para enseñarlo.</summary>
        public static string NameOf(string map) => map switch
        {
            "CamposEliseos" => Loc.T("Campos Elíseos", "Champs-Élysées"),
            "TimesSquare" => "Times Square",
            _ => "Gran Vía",
        };

        /// <summary>Guarda este mapa y carga el otro. La pantalla se queda parada unos segundos con lo último que se haya dibujado.</summary>
        public static void Go(string map)
        {
            SaveGame.Instance?.Save(false);

            // La gente se desmonta antes de pedir la carga: al hacerlo cierra las escenas de física de los muertos, y eso tiene que
            // ir por delante. Sus peatones los borra el mapa nuevo al llenar su calle, igual que al volver a empezar.
            var crowd = Object.FindAnyObjectByType<CrowdSimulationBootstrap>();
            if (crowd != null)
            {
                Object.DestroyImmediate(crowd.gameObject);
            }

            _target = map;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.LoadScene(map);
        }

        /// <summary>Con la ciudad nueva ya puesta y antes del primer Start, el mismo momento en que Unity los llama al arrancar.</summary>
        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != _target)
            {
                return;
            }

            SceneManager.sceneLoaded -= OnSceneLoaded;
            _target = null;
            GameInput.MenuOpen = false;
            GameInput.WheelOpen = false;
            GameInput.Cinematic = false;
            CityState.SetPeople(1f); // La otra ciudad acabó vacía: que esta no empiece en silencio.

            Arriving = true;
            foreach (Type type in typeof(MapChange).Assembly.GetTypes())
            {
                foreach (MethodInfo method in type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    var attribute = method.GetCustomAttribute<RuntimeInitializeOnLoadMethodAttribute>(false);
                    if (attribute == null || attribute.loadType != RuntimeInitializeLoadType.AfterSceneLoad)
                    {
                        continue;
                    }

                    try
                    {
                        method.Invoke(null, null);
                    }
                    catch (TargetInvocationException exception)
                    {
                        Debug.LogException(exception.InnerException); // Que uno falle no deja sin crear a los demás.
                    }
                }
            }

            Arriving = false;
        }
    }
}
