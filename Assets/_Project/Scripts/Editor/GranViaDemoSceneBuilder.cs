using System.Linq;
using GranVia.CameraControl;
using GranVia.Crowd;
using GranVia.Environment;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace GranVia.EditorTools
{
    /// <summary>
    /// Crea con un clic todo lo necesario para la demo: materiales, ScriptableObjects de
    /// configuración, perfil de post-proceso y la escena lista para darle a Play.
    /// Los assets que ya existen NO se sobrescriben, así se conservan los ajustes del usuario.
    /// </summary>
    public static class GranViaDemoSceneBuilder
    {
        private const string MenuPath = "Tools/Gran Vía/Crear escena de demostración";

        private const string RootFolder = "Assets/_Project";
        private const string MaterialsFolder = RootFolder + "/Materials";
        private const string ConfigFolder = RootFolder + "/ScriptableObjects";
        private const string SettingsFolder = RootFolder + "/Settings";
        private const string ScenesFolder = RootFolder + "/Scenes";
        private const string ScenePath = ScenesFolder + "/GranViaCrowd.unity";

        private const string LitShaderName = "Universal Render Pipeline/Lit";
        private const string SkyboxShaderName = "Skybox/Procedural";

        // Paleta minimalista: agentes casi blancos, suelo gris azulado, fachadas gris claro.
        private static readonly Color AgentColor = new Color(0.93f, 0.93f, 0.94f);
        private static readonly Color GroundColor = new Color(0.50f, 0.55f, 0.62f);
        private static readonly Color BuildingColor = new Color(0.80f, 0.81f, 0.83f);
        private static readonly Color SunColor = new Color(1f, 0.97f, 0.92f);
        private static readonly Color SkyTint = new Color(0.62f, 0.68f, 0.78f);
        private static readonly Color HorizonGroundColor = new Color(0.55f, 0.58f, 0.62f);
        private static readonly Color AmbientSky = new Color(0.70f, 0.75f, 0.83f);
        private static readonly Color AmbientEquator = new Color(0.62f, 0.65f, 0.70f);
        private static readonly Color AmbientGround = new Color(0.40f, 0.42f, 0.45f);
        private static readonly Color FogColor = new Color(0.78f, 0.82f, 0.87f);

        private const float SunIntensity = 1.6f;
        private const float SunShadowStrength = 0.75f;
        private static readonly Vector3 SunEulerAngles = new Vector3(48f, -35f, 0f);
        private const float FogStartDistance = 150f;
        private const float FogEndDistance = 900f;
        private const float RecommendedShadowDistance = 220f;
        private const float CameraFieldOfView = 55f;
        private const float CameraFarClip = 2000f;
        private const float StreetEyeHeight = 1.7f;

        [MenuItem(MenuPath)]
        public static void CreateDemoScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null &&
                !EditorUtility.DisplayDialog("Gran Vía", $"La escena {ScenePath} ya existe. ¿Regenerarla?", "Regenerar", "Cancelar"))
            {
                return;
            }

            EnsureFolder(MaterialsFolder);
            EnsureFolder(ConfigFolder);
            EnsureFolder(SettingsFolder);
            EnsureFolder(ScenesFolder);

            // La escena se crea ANTES de cargar los assets: NewScene (modo Single) descarga los
            // assets no referenciados y dejaría inválidas las instancias cargadas previamente.
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            Material agentMaterial = LoadOrCreateLitMaterial("CrowdAgent", AgentColor, 0.25f);
            Material groundMaterial = LoadOrCreateLitMaterial("Ground", GroundColor, 0.1f);
            Material buildingMaterial = LoadOrCreateLitMaterial("Building", BuildingColor, 0.05f);
            Material skyboxMaterial = LoadOrCreateSkybox();

            var environmentConfig = LoadOrCreateAsset<StreetEnvironmentConfig>("StreetEnvironmentConfig");
            AssignIfEmpty(environmentConfig, "groundMaterial", groundMaterial);
            AssignIfEmpty(environmentConfig, "buildingMaterial", buildingMaterial);

            var simulationConfig = LoadOrCreateAsset<CrowdSimulationConfig>("CrowdSimulationConfig");
            var flowConfig = LoadOrCreateAsset<CrowdFlowConfig>("CrowdFlowConfig");
            var renderConfig = LoadOrCreateAsset<CrowdRenderConfig>("CrowdRenderConfig");
            AssignIfEmpty(renderConfig, "agentMaterial", agentMaterial);

            VolumeProfile volumeProfile = LoadOrCreateVolumeProfile();

            ConfigureRenderSettings(skyboxMaterial);
            CreateSun();
            CreateGlobalVolume(volumeProfile);
            StreetEnvironment environment = CreateEnvironment(environmentConfig);
            CreateCrowd(simulationConfig, flowConfig, renderConfig, environment);
            CreateCamera(environmentConfig);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuildSettings(ScenePath);
            ConfigureRenderPipelineShadows();
            AssetDatabase.SaveAssets();

            Debug.Log($"Escena de demostración creada en {ScenePath}. Pulsa Play para ver la multitud.");
        }

        // ------------------------------------------------------------------ Escena

        private static void ConfigureRenderSettings(Material skyboxMaterial)
        {
            RenderSettings.skybox = skyboxMaterial;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = AmbientSky;
            RenderSettings.ambientEquatorColor = AmbientEquator;
            RenderSettings.ambientGroundColor = AmbientGround;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = FogColor;
            RenderSettings.fogStartDistance = FogStartDistance;
            RenderSettings.fogEndDistance = FogEndDistance;
        }

        private static void CreateSun()
        {
            var sunObject = new GameObject("Sun");
            sunObject.transform.rotation = Quaternion.Euler(SunEulerAngles);
            var sun = sunObject.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = SunColor;
            sun.intensity = SunIntensity;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = SunShadowStrength;
            RenderSettings.sun = sun;
        }

        private static void CreateGlobalVolume(VolumeProfile profile)
        {
            var volumeObject = new GameObject("Global Volume");
            var volume = volumeObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;
        }

        private static StreetEnvironment CreateEnvironment(StreetEnvironmentConfig config)
        {
            var environmentObject = new GameObject("Environment");
            var environment = environmentObject.AddComponent<StreetEnvironment>();
            SetReference(environment, "config", config);
            return environment;
        }

        private static void CreateCrowd(
            CrowdSimulationConfig simulationConfig, CrowdFlowConfig flowConfig, CrowdRenderConfig renderConfig,
            StreetEnvironment environment)
        {
            var crowdObject = new GameObject("Crowd");
            var bootstrap = crowdObject.AddComponent<CrowdSimulationBootstrap>();
            SetReference(bootstrap, "simulationConfig", simulationConfig);
            SetReference(bootstrap, "flowConfig", flowConfig);
            SetReference(bootstrap, "renderConfig", renderConfig);
            SetReference(bootstrap, "walkableSurface", environment);
        }

        private static void CreateCamera(StreetEnvironmentConfig environmentConfig)
        {
            float length = environmentConfig.StreetLength;
            float width = environmentConfig.StreetWidth;

            var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
            var camera = cameraObject.AddComponent<Camera>();
            camera.fieldOfView = CameraFieldOfView;
            camera.farClipPlane = CameraFarClip;
            cameraObject.AddComponent<AudioListener>();
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;

            var viewpointsRoot = new GameObject("Camera Viewpoints").transform;
            Transform[] viewpoints =
            {
                CreateViewpoint(viewpointsRoot, "1 - Vista aérea oblicua",
                    new Vector3(-0.55f * length, 0.3f * length, -0.9f * width), Vector3.zero),
                CreateViewpoint(viewpointsRoot, "2 - Vista cenital",
                    new Vector3(0f, 0.6f * length, -0.25f * width), Vector3.zero),
                CreateViewpoint(viewpointsRoot, "3 - A pie de calle",
                    new Vector3(-0.3f * length, StreetEyeHeight, -0.1f * width), new Vector3(0.1f * length, StreetEyeHeight, -0.05f * width)),
                CreateViewpoint(viewpointsRoot, "4 - Rampa del paso elevado",
                    new Vector3(-0.2f * length, 6f, 0.3f * width), new Vector3(-0.05f * length, 1f, 0f)),
                CreateViewpoint(viewpointsRoot, "5 - Cruce de calle lateral",
                    new Vector3(-0.2f * length, 14f, 0.55f * width), new Vector3(-0.2f * length, 0f, 0f)),
            };

            cameraObject.transform.SetPositionAndRotation(viewpoints[0].position, viewpoints[0].rotation);

            var freeFly = cameraObject.AddComponent<FreeFlyCamera>();
            var serializedCamera = new SerializedObject(freeFly);
            SerializedProperty viewpointsProperty = serializedCamera.FindProperty("viewpoints");
            viewpointsProperty.arraySize = viewpoints.Length;
            for (int i = 0; i < viewpoints.Length; i++)
            {
                viewpointsProperty.GetArrayElementAtIndex(i).objectReferenceValue = viewpoints[i];
            }

            serializedCamera.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Transform CreateViewpoint(Transform parent, string name, Vector3 position, Vector3 lookAt)
        {
            var viewpoint = new GameObject(name).transform;
            viewpoint.SetParent(parent, false);
            viewpoint.SetPositionAndRotation(position, Quaternion.LookRotation(lookAt - position, Vector3.up));
            return viewpoint;
        }

        // ------------------------------------------------------------------ Assets

        private static Material LoadOrCreateLitMaterial(string name, Color baseColor, float smoothness)
        {
            string path = $"{MaterialsFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null)
            {
                return material;
            }

            Shader shader = Shader.Find(LitShaderName);
            if (shader == null)
            {
                throw new System.InvalidOperationException($"No se encuentra el shader '{LitShaderName}'. ¿Está activo URP?");
            }

            material = new Material(shader) { name = name };
            material.SetColor("_BaseColor", baseColor);
            material.SetFloat("_Smoothness", smoothness);
            return PersistAndReload(material, path);
        }

        private static Material LoadOrCreateSkybox()
        {
            string path = $"{MaterialsFolder}/SoftSky.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null)
            {
                return material;
            }

            material = new Material(Shader.Find(SkyboxShaderName)) { name = "SoftSky" };
            material.SetFloat("_SunSize", 0.03f);
            material.SetFloat("_AtmosphereThickness", 0.7f);
            material.SetColor("_SkyTint", SkyTint);
            material.SetColor("_GroundColor", HorizonGroundColor);
            material.SetFloat("_Exposure", 1.15f);
            return PersistAndReload(material, path);
        }

        private static VolumeProfile LoadOrCreateVolumeProfile()
        {
            string path = $"{SettingsFolder}/GranViaVolumeProfile.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile != null)
            {
                return profile;
            }

            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);

            var tonemapping = AddVolumeComponent<Tonemapping>(profile);
            tonemapping.mode.Override(TonemappingMode.Neutral);

            var colorAdjustments = AddVolumeComponent<ColorAdjustments>(profile);
            colorAdjustments.contrast.Override(8f);
            colorAdjustments.saturation.Override(-10f);

            var bloom = AddVolumeComponent<Bloom>(profile);
            bloom.intensity.Override(0.15f);
            bloom.threshold.Override(1.1f);

            var vignette = AddVolumeComponent<Vignette>(profile);
            vignette.intensity.Override(0.18f);

            EditorUtility.SetDirty(profile);
            return profile;
        }

        private static T AddVolumeComponent<T>(VolumeProfile profile) where T : VolumeComponent
        {
            var component = profile.Add<T>();
            component.name = typeof(T).Name;
            AssetDatabase.AddObjectToAsset(component, profile);
            return component;
        }

        private static T LoadOrCreateAsset<T>(string name) where T : ScriptableObject
        {
            string path = $"{ConfigFolder}/{name}.asset";
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null)
            {
                return asset;
            }

            asset = ScriptableObject.CreateInstance<T>();
            return PersistAndReload(asset, path);
        }

        /// <summary>
        /// Guarda un asset nuevo y devuelve la instancia que gestiona el AssetDatabase, para que las
        /// referencias que se asignen después en la escena apunten al asset persistido.
        /// </summary>
        private static T PersistAndReload<T>(T asset, string path) where T : Object
        {
            AssetDatabase.CreateAsset(asset, path);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return AssetDatabase.LoadAssetAtPath<T>(path);
        }

        // ------------------------------------------------------------------ Proyecto

        private static void ConfigureRenderPipelineShadows()
        {
            // La distancia de sombras por defecto (50 m) se queda corta para ver la multitud desde lejos.
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset pipeline &&
                pipeline.shadowDistance < RecommendedShadowDistance)
            {
                pipeline.shadowDistance = RecommendedShadowDistance;
                EditorUtility.SetDirty(pipeline);
            }
        }

        private static void AddSceneToBuildSettings(string scenePath)
        {
            if (EditorBuildSettings.scenes.Any(scene => scene.path == scenePath))
            {
                return;
            }

            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(scenePath, true) }
                .Concat(EditorBuildSettings.scenes)
                .ToArray();
        }

        // ------------------------------------------------------------------ Utilidades

        private static void SetReference(Object target, string propertyName, Object value)
        {
            var serializedObject = new SerializedObject(target);
            serializedObject.FindProperty(propertyName).objectReferenceValue = value;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void AssignIfEmpty(Object target, string propertyName, Object value)
        {
            var serializedObject = new SerializedObject(target);
            SerializedProperty property = serializedObject.FindProperty(propertyName);
            if (property.objectReferenceValue == null)
            {
                property.objectReferenceValue = value;
                serializedObject.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(target);
            }
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
            {
                return;
            }

            string parent = System.IO.Path.GetDirectoryName(path)?.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}
