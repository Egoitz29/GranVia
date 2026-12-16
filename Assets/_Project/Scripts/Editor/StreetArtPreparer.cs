using System.Collections.Generic;
using System.IO;
using GranVia.Environment;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace GranVia.EditorTools
{
    /// <summary>
    /// Prepara el arte de la calle a partir de los modelos y texturas de Art/City: ajusta la importación,
    /// crea los materiales, monta los prefabs con sus niveles de detalle y rellena el
    /// <see cref="StreetKit"/> que carga el juego. Se puede repetir las veces que haga falta: conserva los
    /// identificadores de los assets. También se lanza solo si aparece Temp/PrepararArte.txt.
    /// </summary>
    public static class StreetArtPreparer
    {
        private const string Root = "Assets/_Project/Art/City";
        private const string Textures = Root + "/Textures";
        private const string Models = Root + "/Models";
        private const string Materials = Root + "/Materials";
        private const string Prefabs = Root + "/Prefabs";
        private const string KitPath = "Assets/_Project/Resources/StreetKit.asset";
        private const string RequestFile = "Temp/PrepararArte.txt";

        private static double _nextPoll;

        [InitializeOnLoadMethod]
        private static void WatchRequests()
        {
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
                || EditorApplication.isUpdating || !File.Exists(RequestFile))
            {
                return;
            }

            File.Delete(RequestFile);
            Prepare();
        }

        [MenuItem("Gran Vía/Preparar el arte de la calle")]
        public static void Prepare()
        {
            Directory.CreateDirectory(Materials);
            Directory.CreateDirectory(Prefabs);
            AssetDatabase.Refresh();
            ImportTextures();

            var kit = AssetDatabase.LoadAssetAtPath<StreetKit>(KitPath);
            if (kit == null)
            {
                kit = ScriptableObject.CreateInstance<StreetKit>();
                AssetDatabase.CreateAsset(kit, KitPath);
            }

            kit.ground = GroundMaterial();
            kit.facade = FacadeMaterialAsset();
            kit.sky = LoadOrCreate("Sky", "GranVia/City/Sky");
            kit.bird = LoadOrCreate("Bird", "GranVia/City/Bird");
            kit.leafParticle = Plain("LeafParticle", Color.white, 0f, 0.15f);
            kit.leafParticle.shader = Shader.Find("Universal Render Pipeline/Particles/Simple Lit");
            kit.leafParticle.SetFloat("_Cull", (float)CullMode.Off);
            kit.leafParticle.SetColor("_SpecColor", Color.black); // Sin brillos blancos junto a las farolas.
            kit.leafParticle.SetFloat("_SpecularHighlights", 0f);
            kit.leafParticle.DisableKeyword("_SPECGLOSSMAP");
            kit.leafParticle.DisableKeyword("_SPECULAR_COLOR");
            kit.softParticle = SoftParticle();
            // Todo el mobiliario sale de estilo.py, con el material de la paleta: el pequeño, de
            // Tools/Blender/City/props.py (B4); las piezas grandes y los árboles, de landmarks.py (B5).
            Material lampGlass = LampGlass();
            _glass = Glass();
            _foliage = Foliage();
            kit.trees = new[] { StylePrefab("ArbolA", lampGlass), StylePrefab("ArbolB", lampGlass), StylePrefab("ArbolC", lampGlass) };
            kit.kiosk = StylePrefab("Quiosco", lampGlass);
            kit.busStop = StylePrefab("Marquesina", lampGlass);
            kit.metroEntrance = StylePrefab("BocaMetro", lampGlass);
            kit.fountain = StylePrefab("Fuente", lampGlass);
            kit.horseMonument = StylePrefab("Monumento", lampGlass);
            kit.planter = StylePrefab("Jardinera", lampGlass);
            kit.streetLamp = StylePrefab("Farola", lampGlass);
            kit.bench = StylePrefab("Banco", lampGlass);
            kit.bollard = StylePrefab("Bolardo", lampGlass);
            kit.litterBin = StylePrefab("Papelera", lampGlass);
            kit.utilityBox = StylePrefab("CajaServicios", lampGlass);
            kit.coffeeCart = StylePrefab("CarritoCafe", lampGlass);
            kit.terraceSet = StylePrefab("Terraza", lampGlass);
            kit.parasol = StylePrefab("Sombrilla", lampGlass);

            EditorUtility.SetDirty(kit);
            AssetDatabase.SaveAssets();
            File.WriteAllText("Temp/PrepararArte.hecho.txt", System.DateTime.Now.ToString("HH:mm:ss"));
            Debug.Log("Arte de la calle preparado.");
        }

        // ---------------------------------------------------------------- Texturas

        private static void ImportTextures()
        {
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (string file in Directory.GetFiles(Textures))
                {
                    if (file.EndsWith(".meta"))
                    {
                        continue;
                    }

                    string path = file.Replace('\\', '/');
                    if (!(AssetImporter.GetAtPath(path) is TextureImporter importer))
                    {
                        continue;
                    }

                    string name = Path.GetFileNameWithoutExtension(path);
                    bool normal = name.EndsWith("_Normal");
                    bool mask = name.EndsWith("_Mask");
                    bool leaves = name == "Leaves_Color";
                    TextureImporterType type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                    if (importer.textureType == type && importer.sRGBTexture == !(normal || mask) && importer.anisoLevel == 8)
                    {
                        continue; // Ya estaba ajustada.
                    }

                    importer.textureType = type;
                    importer.sRGBTexture = !(normal || mask);
                    importer.mipmapEnabled = true;
                    importer.anisoLevel = 8;
                    importer.maxTextureSize = 2048;
                    importer.textureCompression = TextureImporterCompression.CompressedHQ;
                    importer.alphaIsTransparency = leaves;
                    importer.mipMapsPreserveCoverage = leaves;
                    importer.alphaTestReferenceValue = 0.42f;
                    importer.wrapMode = leaves || name == "Signs_Color" ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                    importer.SaveAndReimport();
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
        }

        private static Texture2D Tex(string name)
        {
            foreach (string extension in new[] { ".jpg", ".png" })
            {
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Textures}/{name}{extension}");
                if (texture != null)
                {
                    return texture;
                }
            }

            Debug.LogWarning($"Arte de la calle: falta la textura {name}.");
            return null;
        }

        // ---------------------------------------------------------------- Materiales

        private static Material LoadOrCreate(string name, string shaderName)
        {
            Shader shader = Shader.Find(shaderName);
            if (shader == null)
            {
                Debug.LogError($"Arte de la calle: no existe el shader {shaderName}.");
                shader = Shader.Find("Universal Render Pipeline/Lit");
            }

            string path = $"{Materials}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }

            material.shader = shader;
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material GroundMaterial()
        {
            Material material = LoadOrCreate("StreetGround", "GranVia/City/Street Ground");
            Set(material, "_Sidewalk", "concrete_pavement");
            Set(material, "_Promenade", "rectangular_paving");
            Set(material, "_Asphalt", "clean_asphalt");
            return material;

            void Set(Material target, string prefix, string texture)
            {
                target.SetTexture(prefix + "Color", Tex(texture + "_Color"));
                target.SetTexture(prefix + "Normal", Tex(texture + "_Normal"));
                target.SetTexture(prefix + "Mask", Tex(texture + "_Mask"));
            }
        }

        private static Material FacadeMaterialAsset()
        {
            Material material = LoadOrCreate("Facade", "GranVia/City/Facade");
            material.SetTexture("_WallColor", Tex("plastered_wall_04_Color"));
            material.SetTexture("_WallNormal", Tex("plastered_wall_04_Normal"));
            material.SetTexture("_StoneColor", Tex("granite_tile_Color"));
            material.SetTexture("_StoneNormal", Tex("granite_tile_Normal"));
            material.SetTexture("_RoofColor", Tex("grey_roof_tiles_02_Color"));
            material.SetTexture("_RoofNormal", Tex("grey_roof_tiles_02_Normal"));
            material.SetTexture("_Signs", Tex("Signs_Color"));
            return material;
        }

        private static Material Plain(string name, Color color, float metallic, float smoothness)
        {
            Material material = LoadOrCreate(name, "Universal Render Pipeline/Lit");
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", smoothness);
            return material;
        }

        private static Material Glass()
        {
            Material material = Plain("Glass", new Color(0.75f, 0.85f, 0.9f, 0.22f), 0f, 0.95f);
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetShaderPassEnabled("ShadowCaster", false);
            material.SetShaderPassEnabled("DepthOnly", false);
            material.renderQueue = (int)RenderQueue.Transparent;
            return material;
        }

        private static Material SoftParticle()
        {
            Material material = LoadOrCreate("SoftParticle", "Universal Render Pipeline/Particles/Unlit");
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
            return material;
        }

        /// <summary>
        /// El cristal de las farolas hechas con estilo.py: toma el color de la paleta y se enciende de noche y se
        /// funde con la ciudad como las luces de CityLights (shader Glow).
        /// </summary>
        private static Material LampGlass()
        {
            Material material = LoadOrCreate("FarolaLuz", "GranVia/City/Glow");
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(EstiloModelImporter.PalettePath));
            material.SetTextureScale("_BaseMap", Vector2.one);
            material.SetTextureOffset("_BaseMap", Vector2.zero);
            material.SetColor("_BaseColor", Color.white);
            material.SetColor("_GlowColor", new Color(1f, 0.72f, 0.42f));
            material.SetFloat("_DayGlow", 0.04f);
            material.SetFloat("_NightGlow", 6f);
            return material;
        }

        /// <summary>
        /// Las copas de los árboles de landmarks.py: color de la paleta, viento, y se secan y caen con la ciudad.
        /// </summary>
        private static Material Foliage()
        {
            Material material = LoadOrCreate("Copa", "GranVia/City/Foliage");
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(EstiloModelImporter.PalettePath));
            material.SetColor("_Tint", new Color(0.92f, 0.94f, 0.9f)); // El verde de la paleta, algo menos chillón al sol.
            material.SetFloat("_Wind", 0.3f);
            material.SetFloat("_Shed", 0.85f);
            return material;
        }

        // ---------------------------------------------------------------- Prefabs

        private static Material _glass;
        private static Material _foliage;

        /// <summary>
        /// Prefab de una pieza hecha con estilo.py (Tools/Blender/City/props.py y landmarks.py). El importador
        /// (EstiloModelImporter) ya le ha puesto el material de la paleta y el LODGroup con los cortes de la guía:
        /// aquí el LODGroup pasa a la raíz del prefab y algunas mallas cambian de material según su nombre:
        /// «…Luz…», el cristal de farola (se enciende de noche); «…Cristal…», cristal transparente; «…Copa…», el
        /// follaje de los árboles.
        /// </summary>
        private static GameObject StylePrefab(string name, Material lampGlass)
        {
            string modelPath = $"{Models}/{name}.fbx";
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (asset == null)
            {
                Debug.LogWarning($"Arte de la calle: falta el modelo {name} (Tools/Blender/City/props.py).");
                return null;
            }

            var root = new GameObject(name);
            try
            {
                var model = (GameObject)Object.Instantiate(asset, root.transform, false);
                model.name = "Model";
                LODGroup imported = model.GetComponent<LODGroup>();
                LOD[] lods = imported != null ? imported.GetLODs() : null;
                if (imported != null)
                {
                    Object.DestroyImmediate(imported);
                }

                foreach (MeshRenderer renderer in model.GetComponentsInChildren<MeshRenderer>())
                {
                    renderer.lightProbeUsage = LightProbeUsage.Off;
                    if (renderer.name.Contains("Luz"))
                    {
                        renderer.sharedMaterial = lampGlass;
                        renderer.shadowCastingMode = ShadowCastingMode.Off;
                    }
                    else if (renderer.name.Contains("Cristal") && _glass != null)
                    {
                        renderer.sharedMaterial = _glass;
                        renderer.shadowCastingMode = ShadowCastingMode.Off;
                    }
                    else if (renderer.name.Contains("Copa") && _foliage != null)
                    {
                        renderer.sharedMaterial = _foliage;
                    }
                }

                if (lods != null && lods.Length > 0)
                {
                    var group = root.AddComponent<LODGroup>();
                    group.fadeMode = LODFadeMode.None;
                    group.SetLODs(lods);
                    group.RecalculateBounds();
                }

                return PrefabUtility.SaveAsPrefabAsset(root, $"{Prefabs}/{name}.prefab");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}
