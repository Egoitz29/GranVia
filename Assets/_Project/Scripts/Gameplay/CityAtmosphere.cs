using GranVia.Core;
using GranVia.Environment;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Del día a la tiniebla (T11). Según el % de ciudad apagada, la calle pasa de una mañana clara a la
    /// tarde dorada, el ocaso (el sol se pone al fondo de la avenida, junto a la torre del reloj), la hora
    /// azul con las farolas y las ventanas encendidas, y la noche de luna en la que se va apagando todo.
    /// Mueve el sol, el cielo, la luz ambiental, la niebla y el post-procesado, y cuenta a los shaders de
    /// la calle (<see cref="CityState"/>) cuánto ha anochecido y cuánta gente queda. Al cruzar el 25, 50,
    /// 75 y 100 % aparece un rótulo para que se note el paso.
    ///
    /// Todo se hace en tiempo de ejecución: al salir de Play la escena y los assets quedan como estaban.
    /// </summary>
    public sealed class CityAtmosphere : MonoBehaviour
    {
        /// <summary>Cómo es la calle en un punto de la curva (0 = día, 1 = noche cerrada).</summary>
        private sealed class Look
        {
            public float At;
            public Color SkyTop, SkyMiddle, SkyHorizon;
            public Color CloudLit, CloudShade;
            public float CloudCover;
            public Color SunGlow;
            public float Stars;
            public Color AmbientSky, AmbientEquator, AmbientGround;
            public Color Fog;
            public float FogStart, FogEnd;
            public float Lights; // Farolas, escaparates y ventanas encendidos.
            public float Wet;
            public float Saturation, Contrast, Exposure;
            public Color Filter;
            public float Vignette;
            public float Bloom;
        }

        /// <summary>Dónde está la luz principal (sol y, de noche, luna) en un punto de la curva.</summary>
        private struct LightKey
        {
            public float At;
            public float Pitch;
            public float Yaw;
            public Color Color;
            public float Intensity;
        }

        private static Color C(float r, float g, float b) => new Color(r, g, b);

        private static readonly Look[] Stages =
        {
            new Look // Mañana clara de Madrid.
            {
                At = 0f,
                SkyTop = C(0.24f, 0.47f, 0.76f), SkyMiddle = C(0.45f, 0.68f, 0.89f), SkyHorizon = C(0.78f, 0.87f, 0.94f),
                CloudLit = C(0.96f, 0.98f, 1f), CloudShade = C(0.56f, 0.70f, 0.86f), CloudCover = 0.44f,
                SunGlow = C(1f, 0.90f, 0.70f), Stars = 0f,
                AmbientSky = C(0.64f, 0.72f, 0.84f), AmbientEquator = C(0.62f, 0.61f, 0.60f), AmbientGround = C(0.47f, 0.42f, 0.37f),
                Fog = C(0.80f, 0.86f, 0.91f), FogStart = 140f, FogEnd = 1500f, Lights = 0f, Wet = 0f,
                Saturation = 12f, Contrast = 18f, Exposure = -0.4f, Filter = C(1f, 0.97f, 0.93f), Vignette = 0.18f, Bloom = 0.25f,
            },
            new Look // Tarde dorada.
            {
                At = 0.25f,
                SkyTop = C(0.22f, 0.40f, 0.68f), SkyMiddle = C(0.52f, 0.64f, 0.82f), SkyHorizon = C(0.98f, 0.84f, 0.66f),
                CloudLit = C(1f, 0.92f, 0.80f), CloudShade = C(0.62f, 0.62f, 0.74f), CloudCover = 0.5f,
                SunGlow = C(1f, 0.74f, 0.40f), Stars = 0f,
                AmbientSky = C(0.60f, 0.62f, 0.72f), AmbientEquator = C(0.62f, 0.54f, 0.48f), AmbientGround = C(0.46f, 0.37f, 0.30f),
                Fog = C(0.93f, 0.80f, 0.63f), FogStart = 100f, FogEnd = 1150f, Lights = 0f, Wet = 0f,
                Saturation = 12f, Contrast = 18f, Exposure = -0.25f, Filter = C(1f, 0.95f, 0.87f), Vignette = 0.22f, Bloom = 0.45f,
            },
            new Look // Ocaso.
            {
                At = 0.5f,
                SkyTop = C(0.18f, 0.20f, 0.42f), SkyMiddle = C(0.62f, 0.40f, 0.50f), SkyHorizon = C(1f, 0.56f, 0.26f),
                CloudLit = C(1f, 0.60f, 0.36f), CloudShade = C(0.42f, 0.32f, 0.46f), CloudCover = 0.54f,
                SunGlow = C(1f, 0.48f, 0.16f), Stars = 0.05f,
                AmbientSky = C(0.46f, 0.40f, 0.56f), AmbientEquator = C(0.52f, 0.37f, 0.36f), AmbientGround = C(0.32f, 0.23f, 0.22f),
                Fog = C(0.82f, 0.48f, 0.33f), FogStart = 70f, FogEnd = 900f, Lights = 0.35f, Wet = 0f,
                Saturation = 8f, Contrast = 16f, Exposure = 0.05f, Filter = C(1f, 0.93f, 0.88f), Vignette = 0.27f, Bloom = 0.7f,
            },
            new Look // Hora azul: se encienden las luces.
            {
                At = 0.64f,
                SkyTop = C(0.07f, 0.10f, 0.27f), SkyMiddle = C(0.20f, 0.24f, 0.46f), SkyHorizon = C(0.52f, 0.36f, 0.44f),
                CloudLit = C(0.42f, 0.36f, 0.52f), CloudShade = C(0.16f, 0.17f, 0.32f), CloudCover = 0.50f,
                SunGlow = C(0.7f, 0.3f, 0.3f), Stars = 0.4f,
                AmbientSky = C(0.34f, 0.38f, 0.58f), AmbientEquator = C(0.33f, 0.32f, 0.44f), AmbientGround = C(0.22f, 0.19f, 0.24f),
                Fog = C(0.27f, 0.25f, 0.39f), FogStart = 50f, FogEnd = 650f, Lights = 1f, Wet = 0.35f,
                Saturation = 2f, Contrast = 14f, Exposure = 0.1f, Filter = C(0.96f, 0.96f, 1f), Vignette = 0.30f, Bloom = 1f,
            },
            new Look // Noche: la ciudad se queda sin luces.
            {
                At = 0.82f,
                SkyTop = C(0.03f, 0.05f, 0.14f), SkyMiddle = C(0.07f, 0.11f, 0.24f), SkyHorizon = C(0.17f, 0.21f, 0.34f),
                CloudLit = C(0.26f, 0.30f, 0.44f), CloudShade = C(0.06f, 0.08f, 0.17f), CloudCover = 0.45f,
                SunGlow = C(0.3f, 0.3f, 0.4f), Stars = 1f,
                AmbientSky = C(0.26f, 0.31f, 0.48f), AmbientEquator = C(0.23f, 0.25f, 0.36f), AmbientGround = C(0.14f, 0.14f, 0.19f),
                Fog = C(0.13f, 0.16f, 0.26f), FogStart = 35f, FogEnd = 480f, Lights = 1f, Wet = 0.75f,
                Saturation = -22f, Contrast = 14f, Exposure = 0.05f, Filter = C(0.90f, 0.94f, 1f), Vignette = 0.36f, Bloom = 1f,
            },
            new Look // Medianoche: solo queda la luna.
            {
                At = 1f,
                SkyTop = C(0.02f, 0.03f, 0.09f), SkyMiddle = C(0.05f, 0.07f, 0.15f), SkyHorizon = C(0.12f, 0.15f, 0.24f),
                CloudLit = C(0.20f, 0.23f, 0.33f), CloudShade = C(0.03f, 0.04f, 0.09f), CloudCover = 0.40f,
                SunGlow = C(0.3f, 0.3f, 0.4f), Stars = 1f,
                AmbientSky = C(0.23f, 0.27f, 0.40f), AmbientEquator = C(0.18f, 0.21f, 0.30f), AmbientGround = C(0.11f, 0.11f, 0.15f),
                Fog = C(0.09f, 0.11f, 0.17f), FogStart = 25f, FogEnd = 330f, Lights = 1f, Wet = 1f,
                Saturation = -58f, Contrast = 16f, Exposure = 0f, Filter = C(0.84f, 0.90f, 1f), Vignette = 0.44f, Bloom = 0.8f,
            },
        };

        /// <summary>Oscuridad a la que la luz principal deja de ser el sol y pasa a ser la luna.</summary>
        private const float MoonRise = 0.5801f;

        // El jugador empieza mirando hacia la torre (+X): el sol baja hasta ponerse a su lado. Con la luz a
        // cero salta y sale como luna por la izquierda (el salto no se ve porque en ese instante no alumbra).
        private static readonly LightKey[] LightKeys =
        {
            new LightKey { At = 0f, Pitch = 47f, Yaw = 322f, Color = C(1f, 0.93f, 0.82f), Intensity = 1.6f },
            new LightKey { At = 0.25f, Pitch = 27f, Yaw = 303f, Color = C(1f, 0.80f, 0.56f), Intensity = 1.6f },
            new LightKey { At = 0.5f, Pitch = 6.5f, Yaw = 279f, Color = C(1f, 0.50f, 0.22f), Intensity = 1.4f },
            new LightKey { At = 0.58f, Pitch = 0.5f, Yaw = 276f, Color = C(0.9f, 0.35f, 0.2f), Intensity = 0f },
            new LightKey { At = MoonRise, Pitch = 16f, Yaw = 246f, Color = C(0.55f, 0.65f, 1f), Intensity = 0f },
            new LightKey { At = 0.68f, Pitch = 21f, Yaw = 246f, Color = C(0.55f, 0.65f, 1f), Intensity = 0.3f },
            new LightKey { At = 0.82f, Pitch = 25.5f, Yaw = 242.5f, Color = C(0.55f, 0.65f, 1f), Intensity = 0.35f },
            new LightKey { At = 1f, Pitch = 31f, Yaw = 238f, Color = C(0.58f, 0.68f, 1f), Intensity = 0.42f },
        };

        // Estilo de la luz (Docs/GuiaDeEstilo.md, «Luz»): el tinte de la parte en sombra va de un lila claro de
        // día a la tinta violeta de medianoche, y el paso de luz a sombra se ablanda al caer la noche.
        private static readonly (float at, Color shadowTint, float softness)[] StyleKeys =
        {
            (0f, C(0.86f, 0.82f, 0.97f), 0.12f),
            (0.25f, C(0.88f, 0.78f, 0.92f), 0.12f),
            (0.5f, C(0.80f, 0.66f, 0.86f), 0.14f),
            (0.64f, C(0.66f, 0.62f, 0.90f), 0.16f),
            (0.82f, C(0.55f, 0.52f, 0.82f), 0.18f),
            (1f, C(0.45f, 0.42f, 0.70f), 0.2f),
        };

        [Tooltip("Lo rápido que la calle alcanza la oscuridad que le toca (1/s). Más bajo = transición más lenta y visible.")]
        [SerializeField, Min(0.05f)] private float followRate = 0.8f;

        [Tooltip("Para probar en el Inspector: fuerza la oscuridad (0..1). -1 = la de la partida.")]
        [SerializeField, Range(-1f, 1f)] private float previewDarkness = -1f;

        private Light _sun;
        private Material _sky;
        private Material _originalSky;
        private VolumeProfile _profile;
        private ColorAdjustments _colorAdjustments;
        private Vignette _vignette;
        private Bloom _bloom;
        private float _clouds = 1f;
        private float _cloudSteps;
        private float _darkness = -1f;
        private float _applied = -1f;

        /// <summary>Lo que espera la campana desde que se entra en una fase: si al cargar una partida la luz salta, no llega a sonar.</summary>
        private const float BellDelay = 0.8f;

        private StreetSounds _tower;
        private Coroutine _strike;
        private int _bellStage = -1; // Última fase que ya ha dado la hora (-1 = aún no se sabe).
        private int _nextBell = -1;
        private float _bellTime;

        /// <summary>Oscuridad actual (0 = día, 1 = noche cerrada).</summary>
        public float Darkness => Mathf.Max(_darkness, 0f);

        public static CityAtmosphere Instance { get; private set; }

        /// <summary>Fuerza la oscuridad (0..1) para las capturas; -1 = la de la partida.</summary>
        public void DebugDarkness(float value)
        {
            previewDarkness = value;
            SnapToCurrent();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateInstance()
        {
            if (FindAnyObjectByType<CityAtmosphere>() == null)
            {
                new GameObject(nameof(CityAtmosphere)).AddComponent<CityAtmosphere>();
            }
        }

        private void Awake()
        {
            Instance = this;
        }

        private void Start()
        {
            _sun = RenderSettings.sun;
            if (_sun == null)
            {
                foreach (Light candidate in FindObjectsByType<Light>(FindObjectsSortMode.None))
                {
                    if (candidate.type == LightType.Directional)
                    {
                        _sun = candidate;
                        break;
                    }
                }
            }

            // Copia del cielo para no modificar el material del proyecto.
            _originalSky = RenderSettings.skybox;
            var kit = Resources.Load<StreetKit>(StreetKit.ResourcePath);
            if (kit != null && kit.sky != null)
            {
                _sky = new Material(kit.sky);
                RenderSettings.skybox = _sky;
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            CreateVolume();
            _tower = new StreetSounds(gameObject);
            StartCoroutine(_tower.BuildBell());
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }

            if (_originalSky != null)
            {
                RenderSettings.skybox = _originalSky;
            }

            Destroy(_sky);
            Destroy(_profile);
        }

        /// <summary>Volumen propio, por encima del de la escena, solo con lo que cambia con la oscuridad.</summary>
        private void CreateVolume()
        {
            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _profile.name = "Tiniebla";
            _colorAdjustments = _profile.Add<ColorAdjustments>();
            _colorAdjustments.saturation.overrideState = true;
            _colorAdjustments.contrast.overrideState = true;
            _colorAdjustments.postExposure.overrideState = true;
            _colorAdjustments.colorFilter.overrideState = true;
            _vignette = _profile.Add<Vignette>();
            _vignette.intensity.overrideState = true;
            _vignette.color.Override(new Color(0.09f, 0.065f, 0.07f)); // Tinta (#171112), no negro.
            _vignette.smoothness.Override(0.35f);
            _bloom = _profile.Add<Bloom>();
            _bloom.intensity.overrideState = true;
            _bloom.threshold.Override(1.05f);
            _bloom.scatter.Override(0.68f);
            _profile.Add<Tonemapping>().mode.Override(TonemappingMode.Neutral);

            // Virado: sombras hacia la tinta violeta, luces hacia el oro cálido (guía, «Postproceso»).
            var toning = _profile.Add<SplitToning>();
            toning.shadows.Override(new Color(0.42f, 0.38f, 0.58f));
            toning.highlights.Override(new Color(0.62f, 0.55f, 0.44f));
            toning.balance.Override(-15f);

            var volume = gameObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 50f;
            volume.sharedProfile = _profile;
        }

        /// <summary>Lo que el jugador haya recortado en los gráficos: el resplandor y lo finas que son las nubes.</summary>
        private void FollowSettings()
        {
            _bloom.active = GraphicsLimits.Glow;
            if (_sky != null && GraphicsLimits.Clouds != _clouds)
            {
                _clouds = GraphicsLimits.Clouds;
                _cloudSteps = _cloudSteps > 0f ? _cloudSteps : _sky.GetFloat("_CloudSteps");
                _sky.SetFloat("_CloudSteps", Mathf.Round(_cloudSteps * _clouds));
            }
        }

        private void Update()
        {
            if (_profile == null)
            {
                return;
            }

            FollowSettings();

            float target = previewDarkness >= 0f ? previewDarkness : Mathf.Max(GameHud.CityFadedFraction(), 0f);
            _darkness = _darkness < 0f
                ? target // Primer frame: sin transición desde el día.
                : Mathf.MoveTowards(_darkness, target, Mathf.Max(Mathf.Abs(target - _darkness) * followRate, 0.01f) * Time.deltaTime);

            FollowBell();
            if (Mathf.Abs(_darkness - _applied) < 0.0002f)
            {
                return;
            }

            _applied = _darkness;
            CityState.SetPeople(1f - _darkness);
            Apply(_darkness);
        }

        /// <summary>La campana de la torre al entrar en cada fase: una más cada vez y, a medianoche, doce.</summary>
        private void FollowBell()
        {
            int stage = 0;
            while (stage + 1 < Stages.Length && _darkness >= Stages[stage + 1].At - 0.004f)
            {
                stage++;
            }

            // Al empezar, al cargar o en las capturas se da por dada; y si amanece (otra partida), vuelve a empezar.
            bool dawn = _bellStage > 0 && _darkness < Stages[_bellStage].At - 0.1f;
            if (_bellStage < 0 || dawn || previewDarkness >= 0f)
            {
                _bellStage = stage;
                _nextBell = -1;
                if (_strike != null)
                {
                    StopCoroutine(_strike);
                    _strike = null;
                }

                return;
            }

            if (stage > _bellStage)
            {
                // Si en la espera se pasan dos fases de golpe, solo suena la última.
                _bellStage = stage;
                _nextBell = stage;
                _bellTime = Time.time + BellDelay;
            }

            if (_nextBell < 0 || Time.time < _bellTime)
            {
                return;
            }

            int hour = _nextBell == Stages.Length - 1 ? 12 : _nextBell;
            _nextBell = -1;
            if (DevCapture.Active)
            {
                return;
            }

            if (_strike != null)
            {
                StopCoroutine(_strike);
            }

            _strike = StartCoroutine(_tower.Strike(hour));
        }

        /// <summary>
        /// Al cargar una partida: la calle pasa de golpe a la oscuridad que le toca, sin transición.
        /// </summary>
        public void SnapToCurrent()
        {
            _darkness = -1f;
            _bellStage = -1;
        }

        private void Apply(float darkness)
        {
            int i = 1;
            while (i < Stages.Length - 1 && darkness > Stages[i].At)
            {
                i++;
            }

            Look a = Stages[i - 1];
            Look b = Stages[i];
            float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a.At, b.At, darkness));
            Color Mix(Color x, Color y) => Color.Lerp(x, y, k);
            float Blend(float x, float y) => Mathf.Lerp(x, y, k);

            RenderSettings.ambientSkyColor = Mix(a.AmbientSky, b.AmbientSky);
            RenderSettings.ambientEquatorColor = Mix(a.AmbientEquator, b.AmbientEquator);
            RenderSettings.ambientGroundColor = Mix(a.AmbientGround, b.AmbientGround);
            Color fog = Mix(a.Fog, b.Fog);
            RenderSettings.fogColor = fog;
            RenderSettings.fogStartDistance = Blend(a.FogStart, b.FogStart);
            RenderSettings.fogEndDistance = Blend(a.FogEnd, b.FogEnd);

            Color top = Mix(a.SkyTop, b.SkyTop);
            Color horizon = Mix(a.SkyHorizon, b.SkyHorizon);

            // El reflejo por defecto es el del cielo de día: baja con la luz.
            RenderSettings.reflectionIntensity = Mathf.Clamp(horizon.linear.grayscale * 1.2f, 0.03f, 1f);
            CityState.SetLight(Blend(a.Lights, b.Lights), Blend(a.Wet, b.Wet), top, horizon);
            ApplyStyle(darkness);

            if (_sky != null)
            {
                _sky.SetColor("_SkyTop", top);
                _sky.SetColor("_SkyMiddle", Mix(a.SkyMiddle, b.SkyMiddle));
                _sky.SetColor("_SkyHorizon", horizon);
                _sky.SetColor("_CloudLit", Mix(a.CloudLit, b.CloudLit));
                _sky.SetColor("_CloudShade", Mix(a.CloudShade, b.CloudShade));
                _sky.SetFloat("_CloudCover", Blend(a.CloudCover, b.CloudCover));
                _sky.SetColor("_SunGlow", Mix(a.SunGlow, b.SunGlow));
                _sky.SetFloat("_Stars", Blend(a.Stars, b.Stars));
                _sky.SetColor("_GroundColor", fog); // Bajo el horizonte, la niebla.
            }

            _colorAdjustments.saturation.value = Blend(a.Saturation, b.Saturation);
            _colorAdjustments.contrast.value = Blend(a.Contrast, b.Contrast);
            _colorAdjustments.postExposure.value = Blend(a.Exposure, b.Exposure);
            _colorAdjustments.colorFilter.value = Mix(a.Filter, b.Filter);
            _vignette.intensity.value = Blend(a.Vignette, b.Vignette);
            _bloom.intensity.value = Blend(a.Bloom, b.Bloom);

            LightKey key = SampleLight(darkness);
            if (_sun != null)
            {
                _sun.transform.rotation = Quaternion.Euler(key.Pitch, key.Yaw, 0f);
                _sun.color = key.Color;
                _sun.intensity = key.Intensity;
            }

            if (_sky != null)
            {
                // La luna asoma un instante antes de su salto de luz: el cielo borra el sol con el primer 4 % de luna, y así no se
                // ve el disco del sol donde sale ella. Por eso su sitio sale siempre de sus claves, no de las del sol.
                _sky.SetFloat("_Moon", Mathf.InverseLerp(MoonRise - 0.0036f, 0.66f, darkness));
                LightKey moon = SampleLight(Mathf.Max(darkness, MoonRise + 0.0001f));
                _sky.SetVector("_MoonDirection", -(Quaternion.Euler(moon.Pitch, moon.Yaw, 0f) * Vector3.forward));
            }
        }

        private static void ApplyStyle(float darkness)
        {
            int i = 1;
            while (i < StyleKeys.Length - 1 && darkness > StyleKeys[i].at)
            {
                i++;
            }

            var a = StyleKeys[i - 1];
            var b = StyleKeys[i];
            float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a.at, b.at, darkness));
            CityState.SetStyle(Color.Lerp(a.shadowTint, b.shadowTint, k), Mathf.Lerp(a.softness, b.softness, k), darkness);
        }

        private static LightKey SampleLight(float t)
        {
            int i = 1;
            while (i < LightKeys.Length - 1 && t > LightKeys[i].At)
            {
                i++;
            }

            LightKey a = LightKeys[i - 1];
            LightKey b = LightKeys[i];
            float k = Mathf.InverseLerp(a.At, b.At, t);
            return new LightKey
            {
                At = t,
                Pitch = Mathf.Lerp(a.Pitch, b.Pitch, k),
                Yaw = Mathf.Lerp(a.Yaw, b.Yaw, k),
                Color = Color.Lerp(a.Color, b.Color, k),
                Intensity = Mathf.Lerp(a.Intensity, b.Intensity, k),
            };
        }
    }
}
