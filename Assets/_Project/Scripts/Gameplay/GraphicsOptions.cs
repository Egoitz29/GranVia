using System;
using GranVia.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace GranVia.Gameplay
{
    /// <summary>Lo que se puede tocar en la página de gráficos (<see cref="GraphicsPanel"/>), en el orden en que sale.</summary>
    public enum GraphicsOption
    {
        Scale,
        Shadows,
        Edges,
        CrowdDetail,
        CrowdDistance,
        Clouds,
        Glow,
        Lights,
        FrameRate,
    }

    /// <summary>
    /// Los ajustes gráficos del jugador, para que el juego vaya bien en equipos modestos. Cada uno tiene varios niveles: el 0 es
    /// el juego tal como está pensado y, cuanto más alto, menos trabajo para el PC. Se guardan en PlayerPrefs y se aplican al momento.
    ///
    /// Ninguno cambia cómo se juega: la misma gente, los mismos muertos y la misma física. Solo cambia cómo se dibujan.
    ///
    /// Con todo en su nivel 0 no se toca nada del render. Al salir se deja como estaba: en el editor, si no, se quedarían
    /// cambiados los ajustes del proyecto.
    /// </summary>
    public static class GraphicsOptions
    {
        /// <summary>Un nivel de un ajuste: cómo se llama y lo que se le pone al juego (ver <see cref="Apply"/>).</summary>
        public readonly struct Level
        {
            private readonly string _spanish;
            private readonly string _english;
            public readonly float Value;

            public Level(string spanish, string english, float value)
            {
                _spanish = spanish;
                _english = english;
                Value = value;
            }

            public string Name => Loc.T(_spanish, _english);
        }

        /// <summary>Un ajuste: cómo se llama, qué hace y a qué parte del PC ayuda.</summary>
        public sealed class Entry
        {
            private readonly string _spanish, _english, _spanishInfo, _englishInfo;

            /// <summary>Cuánto ayuda bajarlo, de 0 (nada) a 3 (mucho): a la tarjeta gráfica y al procesador.</summary>
            public readonly int Gpu, Cpu;
            public readonly Level[] Levels;

            /// <summary>Su nivel en cada combinación hecha, en el orden de <see cref="Preset"/>. Negativo: no es de las combinaciones.</summary>
            public readonly int[] Presets;

            public Entry(string spanish, string english, string spanishInfo, string englishInfo, int gpu, int cpu, int[] presets, params Level[] levels)
            {
                _spanish = spanish;
                _english = english;
                _spanishInfo = spanishInfo;
                _englishInfo = englishInfo;
                Gpu = gpu;
                Cpu = cpu;
                Presets = presets;
                Levels = levels;
            }

            public string Name => Loc.T(_spanish, _english);
            public string Info => Loc.T(_spanishInfo, _englishInfo);
        }

        /// <summary>Combinaciones hechas, de la del juego tal como está pensado a la más ligera.</summary>
        public enum Preset
        {
            Full,
            Medium,
            Low,
            Minimum,
            Custom,
        }

        /// <summary>Por <see cref="GraphicsOption"/>.</summary>
        public static readonly Entry[] Entries =
        {
            new Entry("Nitidez", "Sharpness",
                "El juego se dibuja más pequeño y se amplía a tu pantalla. Es lo que más alivia a una tarjeta gráfica modesta; a cambio, la imagen queda algo menos nítida.",
                "The game is drawn smaller and then enlarged to fit your screen. This is what helps a modest graphics card the most; in return the picture is a little less sharp.",
                3, 0, new[] { 0, 1, 2, 4 },
                new Level("100 %", "100%", 1f), new Level("85 %", "85%", 0.85f), new Level("75 %", "75%", 0.75f), new Level("67 %", "67%", 0.67f), new Level("50 %", "50%", 0.5f)),

            new Entry("Sombras", "Shadows",
                "Las sombras del sol y de la luna. Al bajarlas son menos finas y desaparecen antes a lo lejos. Ayuda a la tarjeta gráfica y también al procesador.",
                "Sun and moon shadows. Lower levels make them coarser and they fade out sooner in the distance. Helps the graphics card and the processor too.",
                2, 2, new[] { 0, 1, 2, 3 },
                new Level("Altas", "High", 0f), new Level("Medias", "Medium", 1f), new Level("Bajas", "Low", 2f), new Level("Sin sombras", "Off", 3f)),

            new Entry("Bordes suaves", "Smooth edges",
                "Quita los dientes de sierra del borde de las cosas. «Rápido» es casi gratis, pero deja la imagen un poco más blanda.",
                "Removes the jagged steps along the edges of things. «Fast» is almost free, but it leaves the picture a little softer.",
                2, 0, new[] { 0, 1, 2, 3 },
                new Level("Máximo", "Best", 0f), new Level("Medio", "Medium", 1f), new Level("Rápido", "Fast", 2f), new Level("No", "Off", 3f)),

            new Entry("Detalle de la gente", "Crowd detail",
                "A qué distancia pasa la gente a su versión más sencilla. Los que tienes al lado se ven siempre igual de bien.",
                "How far away people switch to their simpler version. Those next to you always look just as good.",
                2, 0, new[] { 0, 1, 2, 2 },
                new Level("Alto", "High", 1f), new Level("Medio", "Medium", 0.7f), new Level("Bajo", "Low", 0.45f)),

            new Entry("Gente a lo lejos", "Distant crowd",
                "Hasta dónde se dibuja a la gente. Los de más allá siguen ahí, andando y muriéndose, pero no se ven hasta que te acercas.",
                "How far away people are drawn. Those beyond are still there, walking and dying, but you won't see them until you get closer.",
                2, 1, new[] { 0, 0, 1, 2 },
                new Level("260 m", "260 m", 1f), new Level("180 m", "180 m", 180f / 260f), new Level("120 m", "120 m", 120f / 260f)),

            new Entry("Nubes", "Clouds",
                "Lo finas que se calculan las nubes. Se nota sobre todo al mirar al cielo.",
                "How finely the clouds are computed. It matters most when you look at the sky.",
                1, 0, new[] { 0, 1, 2, 2 },
                new Level("Altas", "High", 1f), new Level("Medias", "Medium", 0.6f), new Level("Bajas", "Low", 0.34f)),

            new Entry("Resplandor", "Glow",
                "El halo alrededor de lo que brilla: farolas, escaparates, almas y fogonazos.",
                "The halo around bright things: street lamps, shop windows, souls and muzzle flashes.",
                1, 0, new[] { 0, 0, 0, 1 },
                new Level("Sí", "On", 1f), new Level("No", "Off", 0f)),

            new Entry("Farolas que alumbran", "Street lights",
                "De noche, cuántas farolas iluminan de verdad la calle y a la gente. En las demás solo brilla el cristal.",
                "At night, how many lamps really light the street and the crowd. On the rest only the glass glows.",
                1, 0, new[] { 0, 0, 1, 2 },
                new Level("40", "40", GraphicsLimits.AllStreetLights), new Level("20", "20", 20f), new Level("8", "8", 8f)),

            new Entry("Límite de FPS", "FPS limit",
                "No da más FPS: los mantiene parejos y hace que el PC se caliente, suene y gaste menos. Ponlo algo por debajo de los que sueles tener.",
                "It won't give you more FPS: it keeps them even, and the PC runs cooler, quieter and uses less power. Set it a little below what you usually get.",
                0, 0, new[] { -1, -1, -1, -1 },
                new Level("Sin límite", "None", -1f), new Level("144", "144", 144f), new Level("120", "120", 120f), new Level("60", "60", 60f), new Level("30", "30", 30f)),
        };

        private const string PrefsKey = "GranVia.Ajustes.Graficos.";

        private static int[] _levels;
        private static Project _project;

        private static int[] Levels
        {
            get
            {
                if (_levels == null)
                {
                    _levels = new int[Entries.Length];
                    for (int i = 0; i < _levels.Length; i++)
                    {
                        // En las capturas y las partidas de prueba, siempre el juego tal como está pensado.
                        _levels[i] = DevCapture.Active ? 0 : Mathf.Clamp(PlayerPrefs.GetInt(PrefsKey + (GraphicsOption)i, 0), 0, Entries[i].Levels.Length - 1);
                    }
                }

                return _levels;
            }
        }

        /// <summary>El nivel de un ajuste (0 = como está pensado el juego).</summary>
        public static int LevelOf(GraphicsOption option) => Levels[(int)option];

        /// <summary>El valor del nivel que tiene un ajuste.</summary>
        public static float ValueOf(GraphicsOption option) => Entries[(int)option].Levels[LevelOf(option)].Value;

        /// <summary>Pone un ajuste en un nivel, lo aplica y lo guarda (al disco va con <see cref="GameSettings.Flush"/>).</summary>
        public static void Set(GraphicsOption option, int level)
        {
            level = Mathf.Clamp(level, 0, Entries[(int)option].Levels.Length - 1);
            if (Levels[(int)option] != level)
            {
                Levels[(int)option] = level;
                Save();
            }
        }

        /// <summary>La combinación hecha que hay puesta, o <see cref="Preset.Custom"/> si no es ninguna.</summary>
        public static Preset Current
        {
            get
            {
                for (var preset = Preset.Full; preset < Preset.Custom; preset++)
                {
                    bool same = true;
                    for (int i = 0; i < Entries.Length && same; i++)
                    {
                        int level = Entries[i].Presets[(int)preset];
                        same = level < 0 || level == Levels[i];
                    }

                    if (same)
                    {
                        return preset;
                    }
                }

                return Preset.Custom;
            }
        }

        /// <summary>Pone todos los ajustes como en una combinación hecha.</summary>
        public static void Use(Preset preset)
        {
            if (preset == Preset.Custom)
            {
                return;
            }

            for (int i = 0; i < Entries.Length; i++)
            {
                int level = Entries[i].Presets[(int)preset];
                Levels[i] = level < 0 ? Levels[i] : level;
            }

            Save();
        }

        private static void Save()
        {
            Apply();
            if (DevCapture.Active || Laboratorio.Active)
            {
                return; // Como los demás ajustes (ver GameSettings).
            }

            for (int i = 0; i < Entries.Length; i++)
            {
                PlayerPrefs.SetInt(PrefsKey + (GraphicsOption)i, Levels[i]);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            _levels = null;
            _project = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Start()
        {
            Apply();
            Application.quitting -= Restore;
            Application.quitting += Restore;
        }

        private static void Restore() => _project?.Restore();

        // ------------------------------------------------------------ Aplicarlos

        /// <summary>Pone en el juego los niveles elegidos.</summary>
        private static void Apply()
        {
            GraphicsLimits.CrowdDetail = ValueOf(GraphicsOption.CrowdDetail);
            GraphicsLimits.CrowdDistance = ValueOf(GraphicsOption.CrowdDistance);
            GraphicsLimits.StreetLights = (int)ValueOf(GraphicsOption.Lights);
            GraphicsLimits.Glow = ValueOf(GraphicsOption.Glow) > 0f;
            GraphicsLimits.Clouds = ValueOf(GraphicsOption.Clouds);

            bool touched = _project != null;
            foreach (int level in Levels)
            {
                touched |= level > 0;
            }

            if (touched && GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                _project ??= new Project(urp);
                _project.Apply();
            }
        }

        /// <summary>Cómo está el render en el proyecto: es el nivel 0 de cada ajuste y lo que se deja puesto al salir.</summary>
        private sealed class Project
        {
            private readonly UniversalRenderPipelineAsset _urp;
            private readonly float _scale;
            private readonly UpscalingFilterSelection _filter;
            private readonly int _msaa;
            private readonly float _shadowDistance;
            private readonly int _shadowCascades;
            private readonly int _shadowResolution;
            private readonly int _frameRate;

            public Project(UniversalRenderPipelineAsset urp)
            {
                _urp = urp;
                _scale = urp.renderScale;
                _filter = urp.upscalingFilter;
                _msaa = urp.msaaSampleCount;
                _shadowDistance = urp.shadowDistance;
                _shadowCascades = urp.shadowCascadeCount;
                _shadowResolution = urp.mainLightShadowmapResolution;
                _frameRate = Application.targetFrameRate;
            }

            public void Restore()
            {
                _urp.renderScale = _scale;
                _urp.upscalingFilter = _filter;
                _urp.msaaSampleCount = _msaa;
                _urp.shadowDistance = _shadowDistance;
                _urp.shadowCascadeCount = _shadowCascades;
                _urp.mainLightShadowmapResolution = _shadowResolution;
                Application.targetFrameRate = _frameRate;
                SetFastEdges(false);
            }

            public void Apply()
            {
                Restore();
                if (LevelOf(GraphicsOption.Scale) > 0)
                {
                    _urp.renderScale = _scale * ValueOf(GraphicsOption.Scale);
                    _urp.upscalingFilter = UpscalingFilterSelection.FSR; // Amplía sin emborronar (si la tarjeta no puede, URP usa el normal).
                }

                switch (LevelOf(GraphicsOption.Shadows))
                {
                    case 1:
                        SetShadows(0.65f, 3, 2048);
                        break;
                    case 2:
                        SetShadows(0.35f, 2, 1024);
                        break;
                    case 3:
                        _urp.shadowDistance = 0f;
                        break;
                }

                int edges = LevelOf(GraphicsOption.Edges);
                if (edges > 0)
                {
                    _urp.msaaSampleCount = edges == 1 ? 2 : 1;
                    SetFastEdges(edges == 2);
                }

                if (LevelOf(GraphicsOption.FrameRate) > 0)
                {
                    Application.targetFrameRate = (int)ValueOf(GraphicsOption.FrameRate);
                }
            }

            private void SetShadows(float distance, int cascades, int resolution)
            {
                _urp.shadowDistance = _shadowDistance * distance;
                _urp.shadowCascadeCount = Mathf.Min(_shadowCascades, cascades);
                _urp.mainLightShadowmapResolution = Mathf.Min(_shadowResolution, resolution);
            }

            /// <summary>El suavizado rápido no es del render sino de la cámara.</summary>
            private static void SetFastEdges(bool on)
            {
                Camera camera = Camera.main;
                if (camera != null && camera.TryGetComponent(out UniversalAdditionalCameraData data))
                {
                    data.antialiasing = on ? AntialiasingMode.FastApproximateAntialiasing : AntialiasingMode.None;
                }
            }
        }
    }
}
