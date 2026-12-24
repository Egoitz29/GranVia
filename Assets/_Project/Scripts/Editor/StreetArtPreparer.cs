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
        private const string ParisKitPath = "Assets/_Project/Resources/StreetKitParis.asset";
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
            // Aves y hojas: el color va en los vértices (la malla de la paloma, la partícula de cada hoja).
            kit.bird = LoadOrCreate("Bird", "GranVia/City/Bird");
            kit.bird.SetColor("_BaseColor", Color.white);
            kit.leafParticle = LoadOrCreate("LeafParticle", "GranVia/City/Bird");
            kit.leafParticle.SetColor("_BaseColor", Color.white);
            kit.leafParticle.SetFloat("_InkRim", 0.25f);
            kit.leafParticle.shaderKeywords = new string[0];
            // El agua de la fuente y el vapor de los carritos los pinta CityLife con InkFx (sin material del kit).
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
            PrepareParis();
            File.WriteAllText("Temp/PrepararArte.hecho.txt", System.DateTime.Now.ToString("HH:mm:ss"));
            Debug.Log("Arte de la calle preparado.");
        }

        /// <summary>
        /// Monta solo los muebles de los Campos Elíseos (Tools/Blender/City/paris.py) y su <see cref="StreetKit"/>: una
        /// copia del de la Gran Vía (materiales, árboles, fuente y estatua) con el mobiliario cambiado. No toca los
        /// prefabs de la Gran Vía.
        /// </summary>
        [MenuItem("Gran Vía/Preparar los muebles de París")]
        public static void PrepareParis()
        {
            var common = AssetDatabase.LoadAssetAtPath<StreetKit>(KitPath);
            if (common == null)
            {
                Debug.LogError("Muebles de París: falta el StreetKit de la Gran Vía (Gran Vía > Preparar el arte de la calle).");
                return;
            }

            var kit = AssetDatabase.LoadAssetAtPath<StreetKit>(ParisKitPath);
            if (kit == null)
            {
                kit = ScriptableObject.CreateInstance<StreetKit>();
                AssetDatabase.CreateAsset(kit, ParisKitPath);
            }

            EditorUtility.CopySerialized(common, kit);
            kit.name = Path.GetFileNameWithoutExtension(ParisKitPath);
            // Los materiales ya están hechos: aquí solo se usan, para no tocar los de la Gran Vía.
            Material lampGlass = AssetDatabase.LoadAssetAtPath<Material>($"{Materials}/FarolaLuz.mat") ?? LampGlass();
            _glass = AssetDatabase.LoadAssetAtPath<Material>($"{Materials}/Glass.mat") ?? Glass();
            GameObject Own(string name, GameObject fallback)
            {
                GameObject prefab = StylePrefab(name, lampGlass);
                return prefab != null ? prefab : fallback;
            }

            kit.streetLamp = Own("FarolaParis", common.streetLamp);
            kit.bench = Own("BancoParis", common.bench);
            kit.litterBin = Own("PapeleraParis", common.litterBin);
            kit.planter = Own("JardineraParis", common.planter);
            kit.bollard = Own("BolardoParis", common.bollard);
            kit.busStop = Own("MarquesinaParis", common.busStop);
            kit.kiosk = Own("QuioscoParis", common.kiosk);
            kit.metroEntrance = Own("BocaMetroParis", common.metroEntrance);
            kit.terraceSet = Own("TerrazaParis", common.terraceSet);
            kit.parasol = Own("SombrillaParis", common.parasol);
            kit.coffeeCart = Own("CarritoCrepes", common.coffeeCart);

            EditorUtility.SetDirty(kit);
            AssetDatabase.SaveAssets();
            Debug.Log("Muebles de París preparados.");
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
                    importer.alphaIsTransparency = false;
                    importer.mipMapsPreserveCoverage = false;
                    importer.alphaTestReferenceValue = 0.42f;
                    importer.wrapMode = name.StartsWith("Signs_Color") ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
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
            // Color plano de la paleta, sin texturas (Docs/GuiaDeEstilo.md): el dibujo lo hace el shader.
            return LoadOrCreate("StreetGround", "GranVia/City/Street Ground");
        }

        private static Material FacadeMaterialAsset()
        {
            // Solo los rótulos van en textura; el resto de la fachada es color de la paleta.
            Material material = LoadOrCreate("Facade", "GranVia/City/Facade");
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
            material.SetFloat("_InkRim", 0.18f); // Copas grandes y redondas: con más, a contraluz se quedaban negras (C9).
            return material;
        }

        // ---------------------------------------------------------------- Prefabs

        /// <summary>La paleta con la luz de los peatones (sol más suave y tono por cara). Las armas siguen con Paleta.mat.</summary>
        private const string CityMaterialPath = "Assets/_Project/Art/Estilo/PaletaCiudad.mat";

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

                var city = AssetDatabase.LoadAssetAtPath<Material>(CityMaterialPath);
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
                    else if (city != null)
                    {
                        renderer.sharedMaterial = city;
                    }
                }

                ShotColliders(name, model);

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

        /// <summary>
        /// Lo que para los disparos: la malla de LOD1 de la pieza (la de LOD0 si no hay otra), en la capa
        /// «Impactos», que no choca con nada (StreetDresser) y solo la ven los rayos. Van apagados: StreetDresser los
        /// enciende después de hornear el suelo, o la gente andaría por encima. Bancos, terrazas y marquesinas no
        /// llevan: si no, el asiento de enfrente protegería a quien está sentado. Los cristales tampoco.
        /// </summary>
        private static void ShotColliders(string name, GameObject model)
        {
            if (name.StartsWith("Banco") || name.StartsWith("Terraza") || name.StartsWith("Marquesina"))
            {
                return;
            }

            int layer = LayerMask.NameToLayer("Impactos");
            MeshFilter[] filters = model.GetComponentsInChildren<MeshFilter>();
            string lod = System.Array.Exists(filters, f => f.name.EndsWith("_LOD1")) ? "_LOD1" : "_LOD0";
            foreach (MeshFilter filter in filters)
            {
                if (filter.sharedMesh == null || !filter.name.EndsWith(lod) || filter.name.Contains("Cristal"))
                {
                    continue;
                }

                // Hijo aparte: el que pinta se queda en su capa (cámaras y luces filtran por capa).
                var holder = new GameObject("Impacto");
                holder.transform.SetParent(filter.transform, false);
                if (layer >= 0)
                {
                    holder.layer = layer;
                }

                var shape = holder.AddComponent<MeshCollider>();
                shape.sharedMesh = filter.sharedMesh;
                shape.excludeLayers = ~0;
                shape.enabled = false;
            }
        }
    }
}
