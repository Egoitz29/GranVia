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
    /// </summary>
    public static class SaveFiles
    {
        /// <summary>Escena de la Gran Vía, el mapa original.</summary>
        public const string OriginalMap = "GranViaCrowd";

        private const string OldName = "partida.json";
        private const string BackupName = "partida_antigua";

        public static string Folder => Application.persistentDataPath;

        /// <summary>La partida única de antes, si aún no se ha convertido.</summary>
        public static string OldPath => Path.Combine(Folder, OldName);

        /// <summary>Archivo de la partida de un mapa, por el nombre de su escena.</summary>
        public static string PathFor(string map) => Path.Combine(Folder, $"partida_{map}.json");

        /// <summary>
        /// Convierte la partida única de antes en la de la Gran Vía. No hace nada si ya está convertida. Si la Gran Vía ya
        /// tiene partida propia no se pisa: el archivo antiguo solo se aparta.
        /// </summary>
        public static void ConvertOldSave()
        {
            if (DevCapture.Active || Laboratorio.Active || !File.Exists(OldPath))
            {
                return;
            }

            try
            {
                string target = PathFor(OriginalMap);
                if (!File.Exists(target))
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
