using System.IO;
using System.Linq;
using GranVia.Crowd;
using UnityEditor;
using UnityEngine;

namespace GranVia.EditorTools.Animation
{
    /// <summary>
    /// Horneado VAT desatendido, de un solo uso: si existe el archivo de petición
    /// <see cref="RequestPath"/>, al terminar de compilar hornea el personaje Walking con todas
    /// las muertes de su carpeta, lo asigna a CrowdRenderConfig y borra la petición.
    /// Sirve para lanzar el horneado sin abrir la ventana (p. ej. desde fuera del editor).
    /// También está en el menú: Tools > Gran Vía > Hornear Walking con todas las muertes.
    /// </summary>
    [InitializeOnLoad]
    public static class CrowdVatAutoBake
    {
        /// <summary>Archivo cuya presencia pide un horneado (relativo a la raíz del proyecto).</summary>
        public const string RequestPath = "Temp/GranViaAutoBake.request";

        private const string ModelPath = "Assets/_Project/Art/Characters/Walking.fbx";
        private const string ExistingMaterialPath = "Assets/_Project/Art/Baked/Walking/Walking_Crowd.mat";

        static CrowdVatAutoBake()
        {
            if (File.Exists(RequestPath))
            {
                EditorApplication.delayCall += RunPendingRequest;
            }
        }

        private static void RunPendingRequest()
        {
            if (!File.Exists(RequestPath) || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
            {
                return;
            }

            File.Delete(RequestPath);
            BakeWalkingWithAllDeaths();
        }

        [MenuItem("Tools/Gran Vía/Hornear Walking con todas las muertes")]
        public static void BakeWalkingWithAllDeaths()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (model == null)
            {
                Debug.LogError($"Horneado automático: no existe {ModelPath}.");
                return;
            }

            string folder = Path.GetDirectoryName(ModelPath)?.Replace('\\', '/');
            var settings = new CrowdVatBakeSettings
            {
                model = model,
                clip = CrowdVatBakerWindow.FindClip(model),
                deathClips = CrowdVatBakerWindow.FindDeathClipsInFolder(folder).Take(CrowdVatBaker.MaxDeathClips).ToList(),
            };

            // Conserva el color del horneado anterior.
            var previousMaterial = AssetDatabase.LoadAssetAtPath<Material>(ExistingMaterialPath);
            if (previousMaterial != null && previousMaterial.HasColor("_BaseColor"))
            {
                settings.baseColor = previousMaterial.GetColor("_BaseColor");
            }

            try
            {
                EditorUtility.DisplayProgressBar("Hornear VAT", "Muestreando andar y muertes…", 0.3f);
                CrowdAnimationProfile profile = CrowdVatBaker.Bake(settings);
                CrowdVatBakerWindow.AssignToRenderConfig(profile);
                Debug.Log("Horneado automático terminado. Muertes: " +
                          string.Join(", ", settings.deathClips.Select(AssetDatabase.GetAssetPath)), profile);
            }
            catch (System.Exception exception)
            {
                Debug.LogException(exception);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }
    }
}
