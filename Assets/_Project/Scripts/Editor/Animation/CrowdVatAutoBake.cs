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
        private const string Folder = "Assets/_Project/Art/Characters/Peaton";
        private const string ModelPath = Folder + "/Peaton.fbx";
        private const string AtlasPath = Folder + "/Peaton_Color.png";
        private const string DetailPath = Folder + "/Peaton_Detail.png";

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

            File.Delete(RequestPath);
            PreparePedestrian();
        }

        [MenuItem("Tools/Gran Vía/Preparar el peatón")]
        public static void PreparePedestrian()
        {
            string result = "error";
            try
            {
                ImportModels();
                // El color sale del atlas de la paleta de estilo (lo importa EstiloModelImporter); los modelos
                // antiguos traían su propio atlas y un mapa de relieve.
                if (File.Exists(AtlasPath))
                {
                    ImportTexture(AtlasPath, true);
                }

                if (File.Exists(DetailPath))
                {
                    ImportTexture(DetailPath, false);
                }

                var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
                if (model == null)
                {
                    Debug.LogError($"Preparar el peatón: no existe {ModelPath}.");
                    return;
                }

                EditorUtility.DisplayProgressBar("Preparar el peatón", "Muestreando andares y muertes…", 0.3f);
                CrowdAnimationProfile profile = CrowdVatBaker.Bake(PedestrianSettings(model));
                CrowdVatBakerWindow.AssignToRenderConfig(profile);
                EditorUtility.DisplayProgressBar("Preparar el peatón", "Ragdoll…", 0.9f);
                CrowdRagdollBuilder.Build();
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

        /// <summary>
        /// Lo que se hornea del peatón: el andar de Peaton.fbx, las variantes de ritmo (<see cref="WalkVariantNames"/>),
        /// la huida (<see cref="FleeName"/>) y las muertes (Peaton_Death*.fbx). El ragdoll usa los mismos andares en el
        /// mismo orden.
        /// </summary>
        internal static CrowdVatBakeSettings PedestrianSettings(GameObject model)
        {
            return new CrowdVatBakeSettings
            {
                model = model,
                clip = CrowdVatBakerWindow.FindClip(model),
                walkVariants = WalkVariantNames.Select(FindClipByName).Where(clip => clip != null).ToList(),
                fleeClip = FindClipByName(FleeName),
                deathClips = CrowdVatBakerWindow.FindDeathClipsInFolder(Folder).Take(CrowdVatBaker.MaxDeathClips).ToList(),
            };
        }

        /// <summary>Variantes de ritmo del andar (Tools/Blender/Peaton/animaciones.py): lento y brioso.</summary>
        private static readonly string[] WalkVariantNames = { "Peaton_Andar_Cansino", "Peaton_Andar_Brioso" };

        /// <summary>Carrera de los asustados, con la mano en el bombín.</summary>
        private const string FleeName = "Peaton_Huir";

        private static AnimationClip FindClipByName(string fileName)
        {
            return CrowdVatBakerWindow.FindClip(AssetDatabase.LoadAssetAtPath<GameObject>($"{Folder}/{fileName}.fbx"));
        }

        private static void ImportModels()
        {
            foreach (string path in Directory.GetFiles(Folder, "*.fbx").Select(file => file.Replace('\\', '/')))
            {
                if (!(AssetImporter.GetAtPath(path) is ModelImporter importer))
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
