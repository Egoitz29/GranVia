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
            settings.framesPerSecond = EditorGUILayout.IntSlider("Fotogramas por segundo", settings.framesPerSecond, 10, 60);
            settings.targetHeight = EditorGUILayout.Slider("Altura (m)", settings.targetHeight, 1.2f, 2.2f);
            settings.targetTriangles = EditorGUILayout.IntSlider(
                new GUIContent("Triángulos máx.", "Con decenas de miles de peatones, 1.500–4.000 es un buen rango."),
                settings.targetTriangles, 300, 20000);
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

        private static void AssignToRenderConfig(CrowdAnimationProfile profile)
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

        private static AnimationClip FindClip(GameObject model)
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
