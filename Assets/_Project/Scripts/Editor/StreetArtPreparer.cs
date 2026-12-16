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
    /// identificadores de los assets. También se lanza solo si aparece Temp/PrepararArte.txt (con el texto
    /// "low poly" dentro, solo los árboles low poly; con "calle low poly", solo el suelo y las fachadas;
    /// con "mobiliario low poly", solo el mobiliario; con "cielo low poly", solo el cielo).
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

        /// <summary>Altura en pantalla a partir de la que se pasa al nivel siguiente, por modelo.</summary>
        private static readonly Dictionary<string, float[]> LodHeights = new Dictionary<string, float[]>
        {
            { "TreeA", new[] { 0.35f, 0.12f, 0.012f } },
            { "TreeB", new[] { 0.35f, 0.12f, 0.012f } },
            { "TreeC", new[] { 0.35f, 0.12f, 0.012f } },
            { "TreeToonA", new[] { 0.35f, 0.12f, 0.012f } },
            { "TreeToonB", new[] { 0.35f, 0.12f, 0.012f } },
            { "TreeToonC", new[] { 0.35f, 0.12f, 0.012f } },
            { "StreetLamp", new[] { 0.3f, 0.1f, 0.008f } },
            { "StreetLampToon", new[] { 0.2f, 0.008f } },
        };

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

            string request = File.ReadAllText(RequestFile).Trim();
            File.Delete(RequestFile);
            if (request == "low poly")
            {
                PrepareLowPolyTrees();
            }
            else if (request == "calle low poly")
            {
                PrepareLowPolyStreet();
            }
            else if (request == "mobiliario low poly")
            {
                PrepareLowPolyProps();
            }
            else if (request == "cielo low poly")
            {
                PrepareLowPolySky();
            }
            else
            {
                Prepare();
            }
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
            Dictionary<string, Material> slots = PropMaterials();

            kit.trees = new[] { Prefab("TreeA", slots), Prefab("TreeB", slots), Prefab("TreeC", slots) };
            kit.planter = Prefab("Planter", slots);
            kit.streetLamp = Prefab("StreetLamp", slots);
            kit.bench = Prefab("Bench", slots);
            kit.bollard = Prefab("Bollard", slots);
            kit.litterBin = Prefab("LitterBin", slots);
            kit.utilityBox = Prefab("UtilityBox", slots);
            kit.kiosk = Prefab("Kiosk", slots);
            kit.busStop = Prefab("BusStop", slots);
            kit.metroEntrance = Prefab("MetroEntrance", slots);
            kit.coffeeCart = Prefab("CoffeeCart", slots);
            kit.terraceSet = Prefab("TerraceSet", slots);
            kit.parasol = Prefab("Parasol", slots);
            kit.fountain = Prefab("Fountain", slots);
            kit.horseMonument = Prefab("HorseMonument", slots);

            FillLowPolyTrees(kit);
            FillLowPolyStreet(kit);
            FillLowPolyProps(kit, slots);
            kit.skyToon = LoadOrCreate("SkyToon", "GranVia/City/Sky Toon");

            EditorUtility.SetDirty(kit);
            AssetDatabase.SaveAssets();
            File.WriteAllText("Temp/PrepararArte.hecho.txt", System.DateTime.Now.ToString("HH:mm:ss"));
            Debug.Log("Arte de la calle preparado.");
        }

        /// <summary>Solo los árboles y jardineras de Tools/Blender/City/trees_toon.py, sin tocar lo demás.</summary>
        [MenuItem("Gran Vía/Preparar los árboles low poly")]
        public static void PrepareLowPolyTrees()
        {
            AssetDatabase.Refresh();
            var kit = AssetDatabase.LoadAssetAtPath<StreetKit>(KitPath);
            if (kit == null)
            {
                Debug.LogError("Arte de la calle: falta el StreetKit; usa antes \"Preparar el arte de la calle\".");
                return;
            }

            FillLowPolyTrees(kit);
            EditorUtility.SetDirty(kit);
            AssetDatabase.SaveAssets();
            File.WriteAllText("Temp/PrepararArte.hecho.txt", System.DateTime.Now.ToString("HH:mm:ss"));
            Debug.Log("Árboles low poly preparados.");
        }

        /// <summary>Solo los materiales low poly del suelo y las fachadas, sin tocar lo demás.</summary>
        [MenuItem("Gran Vía/Preparar el suelo y las fachadas low poly")]
        public static void PrepareLowPolyStreet()
        {
            AssetDatabase.Refresh();
            var kit = AssetDatabase.LoadAssetAtPath<StreetKit>(KitPath);
            if (kit == null)
            {
                Debug.LogError("Arte de la calle: falta el StreetKit; usa antes \"Preparar el arte de la calle\".");
                return;
            }

            FillLowPolyStreet(kit);
            EditorUtility.SetDirty(kit);
            AssetDatabase.SaveAssets();
            File.WriteAllText("Temp/PrepararArte.hecho.txt", System.DateTime.Now.ToString("HH:mm:ss"));
            Debug.Log("Suelo y fachadas low poly preparados.");
        }

        /// <summary>Cambia el suelo y los edificios entre low poly y detallados (se ve al volver a darle a Play).</summary>
        [MenuItem("Gran Vía/Cambiar suelo y fachadas (low poly o realista)")]
        public static void ToggleLowPolyStreet()
        {
            var kit = AssetDatabase.LoadAssetAtPath<StreetKit>(KitPath);
            if (kit == null)
            {
                return;
            }

            kit.lowPolyStreet = !kit.lowPolyStreet;
            EditorUtility.SetDirty(kit);
            AssetDatabase.SaveAssets();
            Debug.Log(kit.lowPolyStreet ? "Suelo y fachadas: low poly." : "Suelo y fachadas: realistas.");
        }

        /// <summary>Solo el mobiliario de Tools/Blender/City/props_toon.py, sin tocar lo demás.</summary>
        [MenuItem("Gran Vía/Preparar el mobiliario low poly")]
        public static void PrepareLowPolyProps()
        {
            AssetDatabase.Refresh();
            var kit = AssetDatabase.LoadAssetAtPath<StreetKit>(KitPath);
            if (kit == null)
            {
                Debug.LogError("Arte de la calle: falta el StreetKit; usa antes \"Preparar el arte de la calle\".");
                return;
            }

            // Los cristales con luz y los carteles son los de siempre.
            var slots = new Dictionary<string, Material>();
            foreach (string name in new[] { "LampGlow", "PosterA", "PosterB", "PosterGlow", "Glass", "Metal" })
            {
                slots[name] = AssetDatabase.LoadAssetAtPath<Material>($"{Materials}/{name}.mat");
            }

            FillLowPolyProps(kit, slots);
            EditorUtility.SetDirty(kit);
            AssetDatabase.SaveAssets();
            File.WriteAllText("Temp/PrepararArte.hecho.txt", System.DateTime.Now.ToString("HH:mm:ss"));
            Debug.Log("Mobiliario low poly preparado.");
        }

        /// <summary>Cambia el mobiliario y los monumentos entre low poly y detallados (se ve al volver a darle a Play).</summary>
        [MenuItem("Gran Vía/Cambiar mobiliario (low poly o realista)")]
        public static void ToggleLowPolyProps()
        {
            var kit = AssetDatabase.LoadAssetAtPath<StreetKit>(KitPath);
            if (kit == null)
            {
                return;
            }

            kit.lowPolyProps = !kit.lowPolyProps;
            EditorUtility.SetDirty(kit);
            AssetDatabase.SaveAssets();
            Debug.Log(kit.lowPolyProps ? "Mobiliario: low poly." : "Mobiliario: realista.");
        }

        /// <summary>Solo el material del cielo low poly, sin tocar lo demás.</summary>
        [MenuItem("Gran Vía/Preparar el cielo low poly")]
        public static void PrepareLowPolySky()
        {
            AssetDatabase.Refresh();
            var kit = AssetDatabase.LoadAssetAtPath<StreetKit>(KitPath);
            if (kit == null)
            {
                Debug.LogError("Arte de la calle: falta el StreetKit; usa antes \"Preparar el arte de la calle\".");
                return;
            }

            kit.skyToon = LoadOrCreate("SkyToon", "GranVia/City/Sky Toon");
            EditorUtility.SetDirty(kit);
            AssetDatabase.SaveAssets();
            File.WriteAllText("Temp/PrepararArte.hecho.txt", System.DateTime.Now.ToString("HH:mm:ss"));
            Debug.Log("Cielo low poly preparado.");
        }

        /// <summary>Cambia el cielo entre low poly y detallado (se ve al volver a darle a Play).</summary>
        [MenuItem("Gran Vía/Cambiar cielo (low poly o realista)")]
        public static void ToggleLowPolySky()
        {
            var kit = AssetDatabase.LoadAssetAtPath<StreetKit>(KitPath);
            if (kit == null)
            {
                return;
            }

            kit.lowPolySky = !kit.lowPolySky;
            EditorUtility.SetDirty(kit);
            AssetDatabase.SaveAssets();
            Debug.Log(kit.lowPolySky ? "Cielo: low poly." : "Cielo: realista.");
        }

        private static void FillLowPolyProps(StreetKit kit, Dictionary<string, Material> slots)
        {
            slots["PropToon"] = LoadOrCreate("PropToon", "GranVia/City/Prop Toon");
            var props = new List<GameObject>();
            foreach (GameObject detailed in new[]
                     {
                         kit.streetLamp, kit.bench, kit.bollard, kit.litterBin, kit.utilityBox, kit.kiosk, kit.busStop,
                         kit.metroEntrance, kit.coffeeCart, kit.terraceSet, kit.parasol, kit.fountain, kit.horseMonument,
                     })
            {
                GameObject toon = detailed != null ? Prefab(detailed.name + "Toon", slots) : null;
                if (toon != null)
                {
                    props.Add(toon);
                }
            }

            kit.propsToon = props.ToArray();
        }

        /// <summary>Los colores salen de los valores por defecto de los shaders; se pueden retocar en los materiales.</summary>
        private static void FillLowPolyStreet(StreetKit kit)
        {
            kit.groundToon = LoadOrCreate("StreetGroundToon", "GranVia/City/Street Ground Toon");
            kit.facadeToon = LoadOrCreate("FacadeToon", "GranVia/City/Facade Toon");
            kit.facadeToon.SetTexture("_Signs", Tex("Signs_Color"));
        }

        private static void FillLowPolyTrees(StreetKit kit)
        {
            var slots = new Dictionary<string, Material>
            {
                ["LeavesToon"] = ToonLeaves("LeavesToon", 0.3f, 0.95f, new Color(0.19f, 0.37f, 0.18f), new Color(0.43f, 0.59f, 0.27f)),
                ["HedgeToon"] = ToonLeaves("HedgeToon", 0.05f, 0f, new Color(0.15f, 0.35f, 0.16f), new Color(0.36f, 0.6f, 0.24f)),
                ["BarkToon"] = Plain("BarkToon", new Color(0.42f, 0.28f, 0.2f), 0f, 0.05f),
                ["PlanterWood"] = Plain("PlanterWood", new Color(0.6f, 0.36f, 0.2f), 0f, 0.05f),
                ["Metal"] = AssetDatabase.LoadAssetAtPath<Material>($"{Materials}/Metal.mat"), // Solo por si falta alguno.
            };
            kit.treesToon = new[] { Prefab("TreeToonA", slots), Prefab("TreeToonB", slots), Prefab("TreeToonC", slots) };
            kit.planterToon = Prefab("PlanterToon", slots);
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

        private static Dictionary<string, Material> PropMaterials()
        {
            var slots = new Dictionary<string, Material>();
            foreach (string scan in new[]
                     {
                         "gothic_statue", "horse_statue_01", "outdoor_table_chair_set_01_chair", "outdoor_table_chair_set_01_table",
                         "planter_box_01", "street_lamp_01", "utility_box_02", "modular_street_seating_armrests",
                         "modular_street_seating_supports", "modular_street_seating_timber", "CoffeeCart_01_cart", "CoffeeCart_01_props",
                     })
            {
                slots[scan] = Scan(scan, scan, Vector2.one, Color.white);
            }

            // Piezas propias: la uv va en metros.
            slots["Stone"] = Scan("Stone", "marble_01", Vector2.one * 0.5f, new Color(0.86f, 0.82f, 0.75f));
            slots["Bark"] = Scan("Bark", "jacaranda_tree_trunk", new Vector2(1f, 1f), new Color(0.85f, 0.8f, 0.75f));
            slots["Wood"] = Scan("Wood", "modular_street_seating_timber", Vector2.one, Color.white);
            slots["Brass"] = Plain("Brass", new Color(0.72f, 0.52f, 0.22f), 0.8f, 0.6f);
            slots["Iron"] = Plain("Iron", new Color(0.12f, 0.13f, 0.14f), 0.4f, 0.45f);
            slots["IronGreen"] = Plain("IronGreen", new Color(0.07f, 0.2f, 0.15f), 0.25f, 0.5f);
            slots["Metal"] = Plain("Metal", new Color(0.55f, 0.56f, 0.58f), 0.7f, 0.55f);
            slots["MetroRed"] = Plain("MetroRed", new Color(0.72f, 0.07f, 0.09f), 0f, 0.6f);
            slots["Void"] = Plain("Void", new Color(0.01f, 0.01f, 0.012f), 0f, 0.1f);
            slots["Paper"] = Plain("Paper", new Color(0.85f, 0.82f, 0.74f), 0f, 0.2f);
            slots["Canvas"] = Plain("Canvas", new Color(0.82f, 0.22f, 0.14f), 0f, 0.1f);
            slots["Water"] = Plain("Water", new Color(0.06f, 0.2f, 0.24f), 0f, 0.95f);
            slots["CoffeeCart_01_mugs"] = Plain("Mugs", new Color(0.9f, 0.88f, 0.84f), 0f, 0.7f);
            slots["Glass"] = Glass();
            slots["Leaves"] = Leaves("Leaves", 0.3f, 0.85f, new Color(0.95f, 1f, 0.85f));
            slots["Hedge"] = Leaves("Hedge", 0.08f, 0f, new Color(0.75f, 0.9f, 0.7f));
            slots["LampGlow"] = Glow("LampGlow", null, new Vector4(1f, 1f, 0f, 0f), 0.05f, 7f);

            // Carteles: fila de ocho en el atlas de rótulos (de 1024 a 1536 px desde arriba).
            slots["PosterA"] = Glow("PosterA", "Signs_Color", Poster(0), 0f, 0.6f);
            slots["PosterB"] = Glow("PosterB", "Signs_Color", Poster(3), 0f, 0.6f);
            slots["PosterGlow"] = Glow("PosterGlow", "Signs_Color", Poster(2), 0.06f, 1.5f);
            return slots;
        }

        private static Vector4 Poster(int index)
        {
            return new Vector4(0.125f, 0.25f, index * 0.125f, 0.25f);
        }

        private static Material Scan(string name, string texture, Vector2 tiling, Color tint)
        {
            Material material = LoadOrCreate(name, "Universal Render Pipeline/Lit");
            material.SetTexture("_BaseMap", Tex(texture + "_Color"));
            material.SetColor("_BaseColor", tint);
            material.SetTextureScale("_BaseMap", tiling);
            Texture2D normal = Tex(texture + "_Normal");
            Texture2D mask = Tex(texture + "_Mask");
            material.SetTexture("_BumpMap", normal);
            material.SetTexture("_MetallicGlossMap", mask);
            material.SetTexture("_OcclusionMap", mask);
            material.SetFloat("_Smoothness", 1f);
            CoreUtils.SetKeyword(material, "_NORMALMAP", normal != null);
            CoreUtils.SetKeyword(material, "_METALLICSPECGLOSSMAP", mask != null);
            CoreUtils.SetKeyword(material, "_OCCLUSIONMAP", mask != null);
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

        private static Material Leaves(string name, float wind, float shed, Color tint)
        {
            Material material = LoadOrCreate(name, "GranVia/City/Foliage");
            material.SetTexture("_BaseMap", Tex("Leaves_Color"));
            material.SetColor("_Tint", tint);
            material.SetFloat("_Wind", wind);
            material.SetFloat("_Shed", shed);
            return material;
        }

        private static Material ToonLeaves(string name, float wind, float shed, Color low, Color top)
        {
            Material material = LoadOrCreate(name, "GranVia/City/Foliage Toon");
            material.SetColor("_Color", low);
            material.SetColor("_TopColor", top);
            material.SetFloat("_Wind", wind);
            material.SetFloat("_Shed", shed);
            return material;
        }

        private static Material Glow(string name, string texture, Vector4 tiling, float day, float night)
        {
            Material material = LoadOrCreate(name, "GranVia/City/Glow");
            material.SetTexture("_BaseMap", texture != null ? Tex(texture) : null);
            material.SetTextureScale("_BaseMap", new Vector2(tiling.x, tiling.y));
            material.SetTextureOffset("_BaseMap", new Vector2(tiling.z, tiling.w));
            material.SetColor("_GlowColor", texture != null ? Color.white : new Color(1f, 0.7f, 0.36f));
            material.SetFloat("_DayGlow", day);
            material.SetFloat("_NightGlow", night);
            return material;
        }

        // ---------------------------------------------------------------- Prefabs

        private static GameObject Prefab(string name, Dictionary<string, Material> slots)
        {
            string modelPath = $"{Models}/{name}.fbx";
            if (!(AssetImporter.GetAtPath(modelPath) is ModelImporter importer))
            {
                Debug.LogWarning($"Arte de la calle: falta el modelo {name}.");
                return null;
            }

            if (importer.importAnimation || importer.importNormals != ModelImporterNormals.Import || importer.isReadable)
            {
                importer.importAnimation = false;
                importer.animationType = ModelImporterAnimationType.None;
                importer.importCameras = false;
                importer.importLights = false;
                importer.importNormals = ModelImporterNormals.Import;
                importer.importTangents = ModelImporterTangents.CalculateMikk;
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                importer.isReadable = false;
                importer.SaveAndReimport();
            }

            var root = new GameObject(name);
            try
            {
                var model = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(modelPath), root.transform, false);
                model.name = "Model";
                foreach (LODGroup imported in model.GetComponentsInChildren<LODGroup>())
                {
                    Object.DestroyImmediate(imported);
                }

                var levels = new SortedDictionary<int, List<Renderer>>();
                foreach (MeshRenderer renderer in model.GetComponentsInChildren<MeshRenderer>())
                {
                    Material[] materials = renderer.sharedMaterials;
                    for (int i = 0; i < materials.Length; i++)
                    {
                        string slot = materials[i] != null ? materials[i].name.Split('.')[0].Replace(" (Instance)", "") : "";
                        if (slot == "Leaves" && name == "Planter")
                        {
                            slot = "Hedge";
                        }

                        if (slots.TryGetValue(slot, out Material mapped))
                        {
                            materials[i] = mapped;
                        }
                        else
                        {
                            Debug.LogWarning($"Arte de la calle: {name} usa un material desconocido, \"{slot}\".");
                            materials[i] = slots["Metal"];
                        }
                    }

                    renderer.sharedMaterials = materials;
                    renderer.lightProbeUsage = LightProbeUsage.Off;
                    int mark = renderer.name.LastIndexOf("_LOD", System.StringComparison.Ordinal);
                    int level = mark >= 0 && int.TryParse(renderer.name.Substring(mark + 4, 1), out int parsed) ? parsed : 0;
                    if (!levels.TryGetValue(level, out List<Renderer> list))
                    {
                        levels[level] = list = new List<Renderer>();
                    }

                    list.Add(renderer);
                }

                if (!LodHeights.TryGetValue(name, out float[] heights))
                {
                    heights = new[] { 0.25f, 0.08f, 0.015f };
                }

                var lods = new List<LOD>();
                int index = 0;
                foreach (List<Renderer> renderers in levels.Values)
                {
                    bool last = index == levels.Count - 1;
                    lods.Add(new LOD(last ? heights[heights.Length - 1] : heights[Mathf.Min(index, heights.Length - 2)], renderers.ToArray()));
                    index++;
                }

                var group = root.AddComponent<LODGroup>();
                group.SetLODs(lods.ToArray());
                group.RecalculateBounds();
                return PrefabUtility.SaveAsPrefabAsset(root, $"{Prefabs}/{name}.prefab");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}
