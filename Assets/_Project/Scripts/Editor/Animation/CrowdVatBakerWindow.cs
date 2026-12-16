using System;
using System.Linq;
using GranVia.Crowd;
using UnityEditor;
using UnityEngine;

namespace GranVia.EditorTools.Animation
{
    /// <summary>
    /// Ventana para hornear un personaje animado (p. ej. un FBX de Mixamo) a VAT y asignarlo
    /// a la configuración de render de la multitud. Menú: Tools > Gran Vía > Hornear animación VAT.
    /// </summary>
    public sealed class CrowdVatBakerWindow : EditorWindow
    {
        private const string RenderConfigPath = "Assets/_Project/ScriptableObjects/CrowdRenderConfig.asset";
        private const string PreviewClipPrefix = "__preview__";

        [SerializeField] private CrowdVatBakeSettings settings = new CrowdVatBakeSettings();
        [SerializeField] private bool assignToRenderConfig = true;

        [MenuItem("Tools/Gran Vía/Hornear animación VAT")]
        public static void Open()
        {
            var window = GetWindow<CrowdVatBakerWindow>("Hornear VAT");
            window.minSize = new Vector2(380f, 260f);
            window.TryUseSelection();
        }

        private void OnGUI()
        {
            EditorGUILayout.HelpBox(
                "Arrastra el FBX del personaje (con skin) y su clip de andar en el sitio (In Place). " +
                "Se generan malla reducida, texturas VAT, material y perfil de animación.",
                MessageType.Info);

            EditorGUI.BeginChangeCheck();
            settings.model = (GameObject)EditorGUILayout.ObjectField("Modelo", settings.model, typeof(GameObject), false);
            if (EditorGUI.EndChangeCheck())
            {
                settings.clip = FindClip(settings.model) ?? settings.clip;
            }

            settings.clip = (AnimationClip)EditorGUILayout.ObjectField("Clip de andar", settings.clip, typeof(AnimationClip), false);
            DrawWalkVariants();
            DrawDeathClips();
            settings.framesPerSecond = EditorGUILayout.IntSlider("Fotogramas por segundo", settings.framesPerSecond, 10, 60);
            settings.targetHeight = EditorGUILayout.Slider("Altura (m)", settings.targetHeight, 1.2f, 2.2f);
            settings.targetTriangles = EditorGUILayout.IntSlider(
                new GUIContent("Triángulos media distancia", "Malla de los peatones a media distancia. 3.000–6.000 es un buen rango."),
                settings.targetTriangles, 300, 20000);
            settings.lowTargetTriangles = EditorGUILayout.IntSlider(
                new GUIContent("Triángulos muy lejos", "Malla mínima para los peatones alejados (la mayoría de la multitud). 0 = sin nivel mínimo."),
                settings.lowTargetTriangles, 0, 3000);
            settings.nearTargetTriangles = EditorGUILayout.IntSlider(
                new GUIContent("Triángulos cerca", "Malla de los peatones cercanos a la cámara. 0 = sin nivel cercano."),
                settings.nearTargetTriangles, 0, 100000);
            settings.baseColor = EditorGUILayout.ColorField("Color", settings.baseColor);
            settings.outputFolder = EditorGUILayout.TextField("Carpeta de salida", settings.outputFolder);
            assignToRenderConfig = EditorGUILayout.Toggle("Asignar a CrowdRenderConfig", assignToRenderConfig);

            EditorGUILayout.Space();
            using (new EditorGUI.DisabledScope(settings.model == null || settings.clip == null))
            {
                if (GUILayout.Button("Hornear", GUILayout.Height(32f)))
                {
                    BakeAndAssign();
                }
            }
        }

        private void DrawWalkVariants()
        {
            const int maxVariants = CrowdVatBaker.MaxWalkClips - 2; // El principal y la huida.
            EditorGUILayout.Space();
            EditorGUILayout.LabelField(
                new GUIContent("Otros andares (opcional)",
                    "Ritmos distintos (cada peatón usa el que mejor encaja con su velocidad) y la carrera de los asustados. " +
                    "Cíclicos, del mismo esqueleto y empezando con el mismo pie que el principal."),
                EditorStyles.boldLabel);

            settings.walkVariants ??= new System.Collections.Generic.List<AnimationClip>();
            while (settings.walkVariants.Count < maxVariants)
            {
                settings.walkVariants.Add(null);
            }

            for (int i = 0; i < maxVariants; i++)
            {
                settings.walkVariants[i] = (AnimationClip)EditorGUILayout.ObjectField(
                    $"Ritmo {i + 1}", settings.walkVariants[i], typeof(AnimationClip), false);
            }

            settings.fleeClip = (AnimationClip)EditorGUILayout.ObjectField("Huida", settings.fleeClip, typeof(AnimationClip), false);
        }

        private void DrawDeathClips()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField(
                new GUIContent($"Clips de muerte (hasta {CrowdVatBaker.MaxDeathClips})",
                    "Cada peatón usa uno al azar al morir. Deben ser del mismo esqueleto (mismo personaje de Mixamo)."),
                EditorStyles.boldLabel);

            settings.deathClips ??= new System.Collections.Generic.List<AnimationClip>();
            while (settings.deathClips.Count < CrowdVatBaker.MaxDeathClips)
            {
                settings.deathClips.Add(null);
            }

            for (int i = 0; i < CrowdVatBaker.MaxDeathClips; i++)
            {
                settings.deathClips[i] = (AnimationClip)EditorGUILayout.ObjectField(
                    $"Muerte {i + 1}", settings.deathClips[i], typeof(AnimationClip), false);
            }

            using (new EditorGUI.DisabledScope(settings.model == null))
            {
                if (GUILayout.Button(new GUIContent("Buscar muertes en la carpeta del modelo",
                        "Rellena los huecos con los clips de los FBX de esa carpeta cuyo nombre contenga 'death', 'dying' o 'muerte'.")))
                {
                    FillDeathClipsFromModelFolder();
                }
            }
        }

        private void FillDeathClipsFromModelFolder()
        {
            string folder = System.IO.Path.GetDirectoryName(AssetDatabase.GetAssetPath(settings.model))?.Replace('\\', '/');
            if (string.IsNullOrEmpty(folder))
            {
                return;
            }

            AnimationClip[] found = FindDeathClipsInFolder(folder);

            var clips = settings.deathClips.Where(clip => clip != null).ToList();
            clips.AddRange(found.Where(clip => !clips.Contains(clip)));
            settings.deathClips = clips.Take(CrowdVatBaker.MaxDeathClips).ToList();
            Debug.Log($"Clips de muerte: {string.Join(", ", settings.deathClips.Select(c => AssetDatabase.GetAssetPath(c)))}");
        }

        /// <summary>Clips de los FBX de la carpeta cuyo nombre contiene "death", "dying", "muerte" o "die", por orden alfabético.</summary>
        internal static AnimationClip[] FindDeathClipsInFolder(string folder)
        {
            string[] keywords = { "death", "dying", "muerte", "die" };
            return AssetDatabase.FindAssets("t:Model", new[] { folder })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => keywords.Any(k => System.IO.Path.GetFileNameWithoutExtension(path).ToLowerInvariant().Contains(k)))
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .Select(path => FindClip(AssetDatabase.LoadAssetAtPath<GameObject>(path)))
                .Where(clip => clip != null)
                .ToArray();
        }

        private void BakeAndAssign()
        {
            try
            {
                EditorUtility.DisplayProgressBar("Hornear VAT", "Muestreando la animación…", 0.3f);
                CrowdAnimationProfile profile = CrowdVatBaker.Bake(settings);

                if (assignToRenderConfig)
                {
                    AssignToRenderConfig(profile);
                }

                EditorGUIUtility.PingObject(profile);
                Selection.activeObject = profile;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("Hornear VAT", exception.Message, "OK");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        internal static void AssignToRenderConfig(CrowdAnimationProfile profile)
        {
            var renderConfig = AssetDatabase.LoadAssetAtPath<CrowdRenderConfig>(RenderConfigPath);
            if (renderConfig == null)
            {
                Debug.LogWarning($"No existe {RenderConfigPath}; asigna el perfil a mano en tu CrowdRenderConfig.");
                return;
            }

            var serializedConfig = new SerializedObject(renderConfig);
            serializedConfig.FindProperty("animationProfile").objectReferenceValue = profile;
            serializedConfig.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(renderConfig);
            AssetDatabase.SaveAssets();
        }

        private void TryUseSelection()
        {
            if (Selection.activeObject is GameObject selected && PrefabUtility.IsPartOfModelPrefab(selected))
            {
                settings.model = selected;
                settings.clip = FindClip(selected);
            }
        }

        internal static AnimationClip FindClip(GameObject model)
        {
            if (model == null)
            {
                return null;
            }

            string path = AssetDatabase.GetAssetPath(model);
            return AssetDatabase.LoadAllAssetsAtPath(path)
                .OfType<AnimationClip>()
                .FirstOrDefault(clip => !clip.name.StartsWith(PreviewClipPrefix, StringComparison.Ordinal));
        }
    }
}
