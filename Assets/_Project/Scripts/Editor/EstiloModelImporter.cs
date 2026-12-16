using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace GranVia.EditorTools
{
    /// <summary>
    /// Importa los modelos hechos con Tools/Blender/estilo.py (los que llevan la propiedad granvia_estilo) con
    /// las reglas de Docs/GuiaDeEstilo.md, para que nadie tenga que tocar a mano los ajustes de cada FBX:
    ///  - sin materiales propios: todas las mallas usan el material de la paleta (Art/Estilo/Paleta.mat);
    ///  - normales del archivo (las ponderadas de Blender), sin tangentes (el shader no las usa), escala 1;
    ///  - LODGroup con los cortes de la guía si hay mallas _LOD0, _LOD1, _LOD2.
    /// Además deja el atlas de la paleta sin mipmaps ni compresión, que es lo que lo mantiene limpio.
    /// </summary>
    internal sealed class EstiloModelImporter : AssetPostprocessor
    {
        public const string PalettePath = "Assets/_Project/Art/Estilo/Paleta.png";
        public const string MaterialPath = "Assets/_Project/Art/Estilo/Paleta.mat";
        private const string Marker = "granvia_estilo";

        /// <summary>Alto en pantalla (fracción) por debajo del cual se pasa al siguiente LOD; tras el último, nada.</summary>
        public static readonly float[] LodCuts = { 0.25f, 0.08f, 0.015f };

        private static readonly byte[] MarkerBytes = Encoding.ASCII.GetBytes(Marker);

        public override uint GetVersion() => 2;

        private void OnPreprocessTexture()
        {
            if (assetPath != PalettePath)
            {
                return;
            }

            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Default;
            importer.textureShape = TextureImporterShape.Texture2D;
            importer.sRGBTexture = true;
            importer.mipmapEnabled = false;
            importer.filterMode = FilterMode.Bilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = false;
            importer.maxTextureSize = 256;
        }

        private void OnPreprocessModel()
        {
            if (!IsStyleModel(assetPath))
            {
                return;
            }

            var importer = (ModelImporter)assetImporter;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.None;
            importer.useFileScale = true;
            importer.globalScale = 1f;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importVisibility = false;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.isReadable = false;
            importer.addCollider = false;
        }

        private void OnPostprocessModel(GameObject root)
        {
            if (!IsStyleModel(assetPath))
            {
                return;
            }

            context.DependsOnSourceAsset(MaterialPath);
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material == null)
            {
                Debug.LogWarning($"{assetPath}: falta {MaterialPath}; reimporta el modelo cuando exista.");
            }
            else
            {
                foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    var materials = new Material[Mathf.Max(1, renderer.sharedMaterials.Length)];
                    for (int i = 0; i < materials.Length; i++)
                    {
                        materials[i] = material;
                    }

                    renderer.sharedMaterials = materials;
                }
            }

            SetUpLods(root);
        }

        /// <summary>LODGroup con los cortes de la guía (Unity lo crea solo con los sufijos _LOD; si no, se crea aquí).</summary>
        private static void SetUpLods(GameObject root)
        {
            var levels = new SortedDictionary<int, List<Renderer>>();
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                string name = renderer.gameObject.name;
                int at = name.LastIndexOf("_LOD", System.StringComparison.Ordinal);
                if (at >= 0 && int.TryParse(name.Substring(at + 4), out int level))
                {
                    if (!levels.TryGetValue(level, out List<Renderer> list))
                    {
                        levels[level] = list = new List<Renderer>();
                    }

                    list.Add(renderer);
                }
            }

            if (levels.Count < 2)
            {
                return;
            }

            var group = root.GetComponent<LODGroup>();
            if (group == null)
            {
                group = root.AddComponent<LODGroup>();
            }

            var lods = new LOD[levels.Count];
            int i = 0;
            foreach (List<Renderer> renderers in levels.Values)
            {
                lods[i] = new LOD(LodCuts[Mathf.Min(i, LodCuts.Length - 1)], renderers.ToArray());
                i++;
            }

            // El último corte siempre es el más bajo, aunque haya menos niveles que cortes.
            lods[lods.Length - 1].screenRelativeTransitionHeight = LodCuts[LodCuts.Length - 1];
            group.fadeMode = LODFadeMode.None;
            group.SetLODs(lods);
            group.RecalculateBounds();
        }

        /// <summary>¿Lo exportó estilo.py? Se busca la marca en el archivo: así vale para cualquier carpeta.</summary>
        private static bool IsStyleModel(string path)
        {
            if (!path.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
            {
                return false;
            }

            byte[] bytes = File.ReadAllBytes(path);
            for (int i = 0, n = bytes.Length - MarkerBytes.Length; i <= n; i++)
            {
                int k = 0;
                while (k < MarkerBytes.Length && bytes[i + k] == MarkerBytes[k])
                {
                    k++;
                }

                if (k == MarkerBytes.Length)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
