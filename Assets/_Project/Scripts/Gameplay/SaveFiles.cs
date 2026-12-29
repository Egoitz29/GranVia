using System;
using System.IO;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Los archivos de las partidas: uno por mapa, <c>partida_NombreDeLaEscena.json</c>, en la carpeta de datos del
    /// juego. El nombre de la escena no se traduce, así que sirve de identificador (si se renombra una escena, hay que
    /// renombrar también su partida).
    ///
    /// Antes había una sola partida para todos los mapas, <c>partida.json</c>, que no decía de cuál era: pasa a ser la de
    /// la Gran Vía, el mapa original, y el archivo antiguo se conserva como <c>partida_antigua.json</c>.
    ///
    /// Junto a la partida de cada mapa está la anterior, <c>partida_NombreDeLaEscena.json.bak</c>: se carga si la buena falta
    /// o no se puede leer. Una que no se puede leer no se borra: se aparta como <c>….json.rota_FECHA</c>.
    /// </summary>
    public static class SaveFiles
    {
        /// <summary>Escena de la Gran Vía, el mapa original.</summary>
        public const string OriginalMap = "GranViaCrowd";

        private const string OldName = "partida.json";
        private const string BackupName = "partida_antigua";
        private const string DemoTakenName = "partida_demo.traida";

        public static string Folder => Application.persistentDataPath;

        /// <summary>La partida única de antes, si aún no se ha convertido.</summary>
        public static string OldPath => Path.Combine(Folder, OldName);

        /// <summary>Archivo de la partida de un mapa, por el nombre de su escena. La demo lleva la suya aparte.</summary>
        public static string PathFor(string map) => Demo.Active ? DemoPathFor(map) : Path.Combine(Folder, $"partida_{map}.json");

        /// <summary>La partida de la demo: la misma carpeta, porque el juego se llama igual.</summary>
        public static string DemoPathFor(string map) => Path.Combine(Folder, $"partida_demo_{map}.json");

        /// <summary>
        /// La partida de la demo ya se trajo al juego completo, o el jugador ha borrado la suya para empezar de cero: no se trae
        /// otra vez. Es un archivo vacío junto a las partidas.
        /// </summary>
        public static bool DemoTaken => File.Exists(Path.Combine(Folder, DemoTakenName));

        public static void MarkDemoTaken() => File.WriteAllText(Path.Combine(Folder, DemoTakenName), string.Empty);

        /// <summary>La copia de una partida: cómo estaba antes del último guardado.</summary>
        public static string BackupFor(string path) => path + ".bak";

        private static string TemporaryFor(string path) => path + ".tmp";

        /// <summary>Si hay partida: la buena o, si falta, su copia.</summary>
        public static bool Exists(string path) => File.Exists(path) || File.Exists(BackupFor(path));

        /// <summary>
        /// Escribe la partida; la que había pasa a ser la copia. Se escribe aparte y se cambia de una vez: se corte donde se
        /// corte, queda una entera, la buena o la copia. Si falla, lanza la excepción.
        /// </summary>
        public static void Write(string path, string text)
        {
            string temporary = TemporaryFor(path);
            File.WriteAllText(temporary, text);
            if (File.Exists(path))
            {
                File.Replace(temporary, path, BackupFor(path), true);
            }
            else
            {
                File.Move(temporary, path);
            }
        }

        /// <summary>
        /// La partida o, si falta o no se puede leer, su copia. <paramref name="parse"/> recibe la ruta y devuelve null si ese
        /// archivo no vale. En <paramref name="source"/>, de qué archivo ha salido (null si de ninguno). No cambia nada en el disco.
        /// </summary>
        public static T Read<T>(string path, Func<string, T> parse, out string source) where T : class
        {
            foreach (string candidate in new[] { path, BackupFor(path) })
            {
                T data = File.Exists(candidate) ? parse(candidate) : null;
                if (data != null)
                {
                    source = candidate;
                    return data;
                }
            }

            source = null;
            return null;
        }

        /// <summary>
        /// Después de un <see cref="Read{T}"/> que no salió del archivo bueno: lo aparta, si está, y pone la copia en su sitio si
        /// fue la que valió. Sin esto, el siguiente guardado cambiaría la copia sana por la partida rota.
        /// </summary>
        public static void Repair(string path, string source)
        {
            if (source == path)
            {
                return;
            }

            try
            {
                if (File.Exists(path))
                {
                    string broken = $"{path}.rota_{DateTime.Now:yyyyMMdd_HHmmss_fff}";
                    File.Move(path, broken);
                    Debug.LogWarning($"SaveGame: la partida que no se puede leer se ha apartado en {broken}.");
                }

                if (source != null)
                {
                    string temporary = TemporaryFor(path);
                    File.Copy(source, temporary, true);
                    File.Move(temporary, path);
                    Debug.LogWarning($"SaveGame: partida recuperada de la copia {source}.");
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"SaveGame: no se pudo arreglar {path}: {exception.Message}");
            }
        }

        /// <summary>Borra la partida y su copia. La copia primero: si se corta en medio, no vuelve una más vieja.</summary>
        public static void Delete(string path)
        {
            if (!Demo.Active && path == PathFor(OriginalMap) && Exists(DemoPathFor(OriginalMap)))
            {
                MarkDemoTaken();
            }

            File.Delete(TemporaryFor(path)); // Si no están, File.Delete no hace nada.
            File.Delete(BackupFor(path));
            File.Delete(path);
        }

        /// <summary>
        /// Convierte la partida única de antes en la de la Gran Vía. No hace nada si ya está convertida. Si la Gran Vía ya
        /// tiene partida propia no se pisa: el archivo antiguo solo se aparta.
        /// </summary>
        public static void ConvertOldSave()
        {
            if (DevCapture.Active || Laboratorio.Active || Demo.Active || !File.Exists(OldPath))
            {
                return;
            }

            try
            {
                string target = PathFor(OriginalMap);
                if (!Exists(target))
                {
                    // Primero la copia entera y luego apartar el original: si se corta a medias, no se pierde nada.
                    string temporary = target + ".tmp";
                    File.Copy(OldPath, temporary, true);
                    File.Move(temporary, target);
                }

                // Se aparta: si siguiera ahí, al borrar la partida de la Gran Vía volvería a aparecer.
                string backup = Path.Combine(Folder, BackupName + ".json");
                if (File.Exists(backup))
                {
                    backup = Path.Combine(Folder, $"{BackupName}_{DateTime.Now:yyyyMMdd_HHmmss_fff}.json");
                }

                File.Move(OldPath, backup);
                Debug.Log($"SaveGame: la partida única de antes es ahora la de la Gran Vía ({target}). Copia del archivo antiguo: {backup}.");
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"SaveGame: no se pudo convertir la partida antigua {OldPath}: {exception.Message}");
            }
        }
    }
}
