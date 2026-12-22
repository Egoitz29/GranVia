using System.IO;
using System.Linq;
using GranVia.Crowd;
using UnityEditor;
using UnityEngine;

namespace GranVia.EditorTools.Animation
{
    /// <summary>
    /// Prepara el peatón de principio a fin: ajusta la importación de los FBX de Art/Characters/Peaton
    /// (hechos con Tools/Blender/Peaton), hornea la multitud (VAT), genera el ragdoll y asigna todo a
    /// CrowdRenderConfig. Menú: Tools > Gran Vía > Preparar el peatón. También se lanza solo si aparece
    /// el archivo <see cref="RequestPath"/>, para poder pedirlo desde fuera del editor.
    /// </summary>
    public static class CrowdVatAutoBake
    {
        /// <summary>Archivo cuya presencia pide un horneado (relativo a la raíz del proyecto).</summary>
        public const string RequestPath = "Temp/GranViaAutoBake.request";

        private const string DonePath = "Temp/GranViaAutoBake.hecho.txt";

        /// <summary>El peatón de siempre y el low poly (Tools/Blender/PeatonToon): cada uno en su carpeta, con los mismos nombres de archivo.</summary>
        public const string Realistic = "Peaton";
        public const string LowPoly = "PeatonToon";

        /// <summary>El low poly por piezas (Tools/Blender/PeatonVario): cada peatón lleva su cara, su pelo, su sombrero y su ropa.</summary>
        public const string Varied = "PeatonVario";

        private static string FolderOf(string character) => $"Assets/_Project/Art/Characters/{character}";

        private static double _nextPoll;

        [InitializeOnLoadMethod]
        private static void WatchRequests()
        {
            // En update y no en delayCall: este no se llama con el editor en segundo plano.
            EditorApplication.update += Poll;
        }

        private static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _nextPoll)
            {
                return;
            }

            _nextPoll = EditorApplication.timeSinceStartup + 1.0;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling
                || EditorApplication.isUpdating || !File.Exists(RequestPath))
            {
                return;
            }

            // El archivo puede llevar el nombre del peatón; vacío, el de siempre. Con «usar NOMBRE» solo se cambia de uno a otro.
            string request = File.ReadAllText(RequestPath).Trim();
            File.Delete(RequestPath);
            if (request.StartsWith("usar "))
            {
                Use(request.Substring(5).Trim());
                return;
            }

            if (request == "acciones")
            {
                PrepareActions();
                return;
            }

            Prepare(request == LowPoly || request == Varied ? request : Realistic);
        }

        [MenuItem("Tools/Gran Vía/Preparar el peatón")]
        public static void PreparePedestrian() => Prepare(Realistic);

        [MenuItem("Tools/Gran Vía/Preparar el peatón low poly")]
        public static void PrepareLowPoly() => Prepare(LowPoly);

        [MenuItem("Tools/Gran Vía/Preparar los peatones variados")]
        public static void PrepareVaried() => Prepare(Varied);

        /// <summary>
        /// Solo lo que hace la gente (Tools/Blender/Acciones): sus animaciones y los objetos que llevan. No vuelve a hornear
        /// la multitud, que tarda mucho más.
        /// </summary>
        [MenuItem("Tools/Gran Vía/Preparar las acciones de la gente")]
        public static void PrepareActions()
        {
            string folder = FolderOf(Varied);
            string result = "error";
            try
            {
                ImportModels(folder, "*_Accion*.fbx", true);
                var profile = AssetDatabase.LoadAssetAtPath<CrowdAnimationProfile>($"Assets/_Project/Art/Baked/{Varied}/{Varied}_AnimationProfile.asset");
                CrowdCameoBaker.Bake(SettingsFor(Varied), profile);
                CrowdRagdollBuilder.AssignGestures(Varied, folder);
                result = "bien";
            }
            catch (System.Exception exception)
            {
                Debug.LogException(exception);
            }
            finally
            {
                File.WriteAllText(DonePath, result);
            }
        }

        [MenuItem("Tools/Gran Vía/Usar el peatón realista")]
        public static void UseRealistic() => Use(Realistic);

        [MenuItem("Tools/Gran Vía/Usar el peatón low poly")]
        public static void UseLowPoly() => Use(LowPoly);

        [MenuItem("Tools/Gran Vía/Usar los peatones variados")]
        public static void UseVaried() => Use(Varied);

        /// <summary>Pone en la calle un peatón ya preparado, sin volver a hornear.</summary>
        private static void Use(string character)
        {
            var profile = AssetDatabase.LoadAssetAtPath<CrowdAnimationProfile>(
                $"Assets/_Project/Art/Baked/{character}/{character}_AnimationProfile.asset");
            if (profile == null || !CrowdRagdollBuilder.AssignExisting(character))
            {
                Debug.LogError($"El peatón «{character}» no está preparado: usa antes Tools > Gran Vía > Preparar.");
                File.WriteAllText(DonePath, "error");
                return;
            }

            CrowdVatBakerWindow.AssignToRenderConfig(profile);
            Debug.Log($"Peatón en uso: {character}.");
            File.WriteAllText(DonePath, "bien");
        }

        private static void Prepare(string character)
        {
            string folder = FolderOf(character);
            string modelPath = $"{folder}/{character}.fbx";
            string detailPath = $"{folder}/{character}_Detail.png";
            string result = "error";
            try
            {
                ImportModels(folder, "*.fbx", false);
                ImportTexture($"{folder}/{character}_Color.png", true);
                if (File.Exists(detailPath))
                {
                    ImportTexture(detailPath, false);
                }

                var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
                if (model == null)
                {
                    Debug.LogError($"Preparar el peatón: no existe {modelPath}.");
                    return;
                }

                EditorUtility.DisplayProgressBar("Preparar el peatón", "Muestreando andar y muertes…", 0.3f);
                CrowdVatBakeSettings settings = SettingsFor(character);
                CrowdAnimationProfile profile = CrowdVatBaker.Bake(settings);
                CrowdVatBakerWindow.AssignToRenderConfig(profile);
                EditorUtility.DisplayProgressBar("Preparar el peatón", "Ragdoll…", 0.9f);
                CrowdRagdollBuilder.Build(character);
                CrowdCameoBaker.Bake(settings, profile);
                CrowdRagdollBuilder.AssignGestures(character, folder);
                result = "bien";
            }
            catch (System.Exception exception)
            {
                Debug.LogException(exception);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                File.WriteAllText(DonePath, result);
            }
        }

        private static CrowdVatBakeSettings SettingsFor(string character)
        {
            string folder = FolderOf(character);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{folder}/{character}.fbx");
            return new CrowdVatBakeSettings
            {
                model = model,
                clip = CrowdVatBakerWindow.FindClip(model),
                deathClips = CrowdVatBakerWindow.FindDeathClipsInFolder(folder).Take(CrowdVatBaker.MaxDeathClips).ToList(),
                gestureClips = CrowdVatBakerWindow.FindGestureClipsInFolder(folder),
                faceted = character != Realistic,
            };
        }

        /// <param name="onlyNew">Deja como están los que ya se importaron con estos ajustes.</param>
        private static void ImportModels(string folder, string pattern, bool onlyNew)
        {
            foreach (string path in Directory.GetFiles(folder, pattern).Select(file => file.Replace('\\', '/')))
            {
                if (!(AssetImporter.GetAtPath(path) is ModelImporter importer))
                {
                    continue;
                }

                if (onlyNew && importer.preserveHierarchy && importer.animationType == ModelImporterAnimationType.Generic
                    && importer.animationCompression == ModelImporterAnimationCompression.Off)
                {
                    continue;
                }

                // Con la jerarquía entera, los huesos tienen la misma ruta en el modelo y en las muertes.
                importer.preserveHierarchy = true;
                importer.animationType = ModelImporterAnimationType.Generic;
                importer.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
                importer.animationCompression = ModelImporterAnimationCompression.Off;
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                importer.meshCompression = ModelImporterMeshCompression.Off;
                importer.importNormals = ModelImporterNormals.Import;
                importer.importTangents = ModelImporterTangents.None;
                importer.importBlendShapes = false;
                importer.importCameras = false;
                importer.importLights = false;
                importer.SaveAndReimport();
            }
        }

        private static void ImportTexture(string path, bool isColor)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.sRGBTexture = isColor;
            importer.alphaSource = isColor ? TextureImporterAlphaSource.None : TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = false;
            importer.mipmapEnabled = true;
            importer.anisoLevel = 4;
            importer.maxTextureSize = 4096;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }
    }
}
