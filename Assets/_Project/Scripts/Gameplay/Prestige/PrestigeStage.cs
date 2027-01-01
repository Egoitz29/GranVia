using System;
using GranVia.Gameplay.Upgrades;
using GranVia.Gameplay.Upgrades.Tree;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Pinta la página del menú de prestigio (Resources/Prestige/PrestigeStage.shader): el arma, en una imagen propia con colores planos como los de la
    /// mano, y debajo el pergamino, con su sombra y con la tinta que la cambia (<see cref="PrestigeEvolution"/>). No usa ninguna cámara: otra cámara de
    /// URP costaría hasta un milisegundo de espera a la multitud por fotograma.
    ///
    /// El arma se mide en unidades: X a la derecha, Y hacia arriba y Z hacia quien mira, con su centro en el origen. Las mallas llegan en el espacio de
    /// Unity, que es el mismo con la X del revés (<see cref="Mirror"/>).
    /// </summary>
    internal sealed partial class PrestigeStage : IDisposable
    {
        /// <summary>Los colores de las armas, por el nombre de su material en Blender: los lisos de <see cref="WeaponSurface"/>, con su brillo.</summary>
        private static readonly (string Name, Color Color, float Gloss)[] Tones =
        {
            ("DarkSteel", new Color(0.18f, 0.175f, 0.24f), 0.30f),
            ("DarkSteelWorn", new Color(0.34f, 0.345f, 0.43f), 0.34f),
            ("Steel", new Color(0.26f, 0.275f, 0.36f), 0.30f),
            ("SteelWorn", new Color(0.47f, 0.51f, 0.61f), 0.34f),
            ("Brass", new Color(0.90f, 0.63f, 0.20f), 0.30f),
            ("Bone", new Color(0.80f, 0.72f, 0.56f), 0.04f),
            ("Hole", new Color(0.07f, 0.06f, 0.09f), 0f),
            ("VioletSteel", new Color(0.20f, 0.16f, 0.30f), 0.32f),
            ("VioletWrap", new Color(0.42f, 0.29f, 0.68f), 0.04f),
            ("Edge", new Color(0.78f, 0.82f, 0.87f), 0.30f),
            ("Wood", new Color(0.50f, 0.29f, 0.17f), 0.05f),
            ("Wrap", new Color(0.62f, 0.165f, 0.19f), 0.05f),
            ("Paint", new Color(0.88f, 0.42f, 0.13f), 0.16f),
            ("Rust", new Color(0.44f, 0.235f, 0.15f), 0f),
            ("Rubber", new Color(0.17f, 0.165f, 0.20f), 0.08f),
            ("Tape", new Color(0.64f, 0.66f, 0.68f), 0.18f),
            ("Cloth", new Color(0.25f, 0.20f, 0.36f), 0.02f),
            ("VioletGlow", new Color(0.61f, 0.40f, 1.00f), -1f), // Con -1, lucen: se ven de su color, sin sombra.
            ("VioletCore", new Color(0.93f, 0.87f, 1.00f), -1f),
            ("Rune", new Color(0.60f, 0.39f, 1.00f), -1f),
            ("Ember", new Color(1.00f, 0.38f, 0.16f), -1f),
        };

        /// <summary>De las mallas de Unity al arma: con la X del revés, vistas de frente.</summary>
        public static readonly Matrix4x4 Mirror = Matrix4x4.Scale(new Vector3(-1f, 1f, 1f));

        /// <summary>Lo que abarca la imagen del arma, en unidades desde su centro.</summary>
        public static readonly Vector2 Half = new Vector2(1.60f, 1.02f);

        public const string ShaderPath = "Prestige/PrestigeStage";

        private const float Distance = 7.72f; // De la cámara, en unidades.
        private const float MaxPixels = 404f; // Por unidad, los de una pantalla de 1440: en 4K se estira un poco.
        private const float GlyphHalf = 0.62f; // Medio icono, en unidades, cuando la página está abierta.
        private const float FloodHalf = 0.84f; // Medio alto de lo que se inunda, en unidades: hasta el texto de debajo.
        private const int Samples = 4;
        private const GraphicsFormat Format = GraphicsFormat.R8G8B8A8_UNorm;

        private enum Pass
        {
            Weapon,
            Page,
            Ink,
            Slash,
        }

        /// <summary>La tinta de la página en un fotograma. Las alturas y las distancias, en unidades desde el centro del arma.</summary>
        internal struct Ink
        {
            public float Stain; // Cuánto empapa el papel de alrededor, de 0 a 1.
            public float Flood; // Cuánto inunda la página, de 0 a 1.
            public float Cleared; // A qué distancia del tajo se ha retirado ya.
            public float Split; // Cuánto se separan las dos mitades.
            public float Climb; // Hasta qué altura cubre el arma.
            public float Colored; // De tinta (0) a sus colores (1), al salir.
            public float Morph; // De icono (0) a arma (1).
            public float Lift; // Lo que se levanta del papel: la separación de su sombra.
            public float Shine; // Cuánto luce lo violeta a través de la tinta.
            public Vector2 CutCenter; // El centro del arco del tajo.
            public float CutRadius;

            /// <summary>Solo el arma, con sus colores.</summary>
            public static Ink Dry => new Ink { Climb = -100f, Colored = 1f, Morph = 1f, Lift = 1f, CutCenter = new Vector2(0f, -50f), CutRadius = 1f };

            /// <summary>Solo el icono.</summary>
            public static Ink Icon => new Ink { Climb = 100f, CutCenter = new Vector2(0f, -50f), CutRadius = 1f };
        }

        /// <summary>Cómo está la página: la misma ficha del dial crece hasta serlo.</summary>
        internal struct Sheet
        {
            public Vector2 Center; // En píxeles de OnGUI.
            public Vector2 Size;
            public float Degrees;
            public Vector2 Spot; // El centro del arma desde el de la página, en píxeles y con la Y hacia abajo.
            public float Pixels; // Por unidad.
            public float Grown; // De ficha (0) a página (1).
            public Color Face;
            public Color Rim;
            public float Corner; // El radio de las esquinas, en puntos de diseño.
            public float Alpha;
        }

        private readonly Material _material;
        private readonly CommandBuffer _commands = new CommandBuffer { name = "Arma de prestigio" };
        private readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();
        private RenderTexture _weapon;
        private RenderTexture _soft; // Su copia a la mitad, con otras cada vez más pequeñas: borrosas, para la sombra y las manchas.

        public PrestigeStage()
        {
            Shader shader = Resources.Load<Shader>(ShaderPath);
            if (shader == null)
            {
                Debug.LogError($"{nameof(PrestigeStage)}: falta Resources/{ShaderPath}.shader.");
                return;
            }

            _material = new Material(shader) { name = "Página de prestigio", hideFlags = HideFlags.DontSave };
            var colors = new Vector4[24];
            var glows = new Vector4[24];
            for (int i = 0; i < Tones.Length; i++)
            {
                Color color = Tones[i].Color;
                colors[i] = new Vector4(color.r, color.g, color.b, Mathf.Max(0f, Tones[i].Gloss));
                glows[i] = new Vector4(color.r, color.g, color.b, Tones[i].Gloss < 0f ? 1f : 0f);
            }

            _material.SetVectorArray(Ids.ToneColor, colors);
            _material.SetVectorArray(Ids.ToneGlow, glows);
            _material.SetTexture(Ids.GlyphTex, TreeAtlas.Texture);
            _material.SetVector(Ids.Area, new Vector4(Half.x, Half.y, 1f, 1f));
        }

        public bool Ready => _material != null;

        public static int ToneOf(string material) => Mathf.Max(0, Array.FindIndex(Tones, tone => tone.Name == material));

        public void Dispose()
        {
            Release();
            EndRehearsals();
            _commands.Release();
            Object.Destroy(_material);
        }

        // ------------------------------------------------------------ El arma

        /// <summary>Empieza la imagen del arma, a esos píxeles de pantalla por unidad.</summary>
        public void Begin(float pixels)
        {
            pixels = Mathf.Min(pixels, MaxPixels);
            int wide = Mathf.Max(16, Mathf.CeilToInt(2f * Half.x * pixels)), tall = Mathf.Max(16, Mathf.CeilToInt(2f * Half.y * pixels));
            if (_weapon == null || _weapon.width != wide || _weapon.height != tall)
            {
                Release();
                _weapon = Create(wide, tall, "Arma de prestigio");
                _soft = CreateSoft(_weapon);
            }

            Aim(_weapon);
        }

        private void Aim(RenderTexture target)
        {
            Matrix4x4 lens = Matrix4x4.Perspective(2f * Mathf.Atan(Half.y / Distance) * Mathf.Rad2Deg, Half.x / Half.y, 2f, 20f);
            _commands.Clear();
            _commands.SetRenderTarget(target);
            _commands.ClearRenderTarget(true, true, Color.clear);
            _commands.SetGlobalMatrix(Ids.StageVP, GL.GetGPUProjectionMatrix(lens, true) * Matrix4x4.Translate(new Vector3(0f, 0f, -Distance)));
            _commands.SetGlobalVector(Ids.StageEye, new Vector4(0f, 0f, Distance, 0f));
        }

        private static RenderTexture Create(int width, int height, string name) =>
            Create(new RenderTextureDescriptor(width, height, Format, GraphicsFormat.D32_SFloat) { msaaSamples = Samples }, name);

        private static RenderTexture CreateSoft(RenderTexture from) =>
            Create(new RenderTextureDescriptor(Mathf.Max(1, from.width / 2), Mathf.Max(1, from.height / 2), Format, 0) { useMipMap = true, autoGenerateMips = false }, from.name + " (borrosa)");

        private static RenderTexture Create(RenderTextureDescriptor shape, string name)
        {
            var texture = new RenderTexture(shape) { name = name, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            texture.Create();
            return texture;
        }

        /// <summary>Suelta la imagen: el menú se ha cerrado.</summary>
        public void Release()
        {
            Drop(ref _weapon);
            Drop(ref _soft);
        }

        private static void Drop(ref RenderTexture texture)
        {
            if (texture != null)
            {
                texture.Release();
                Object.Destroy(texture);
                texture = null;
            }
        }

        /// <summary>
        /// Una pieza, con <paramref name="space"/> del modelo a las unidades. <paramref name="evolved"/>: el acero, ya oscuro;
        /// <paramref name="shine"/>: cuánto luce lo violeta (1, en reposo); <paramref name="flash"/>: lo blanca que sale, de 0 a 1.
        /// </summary>
        public void Draw(PrestigeModel.Piece piece, in Matrix4x4 space, bool evolved, float shine, float flash)
        {
            _block.Clear();
            _block.SetMatrix(Ids.Object, space * piece.Place);
            int parts = piece.Mesh.subMeshCount;
            for (int i = 0; i < parts; i++)
            {
                if (piece.Empty[i])
                {
                    continue;
                }

                int tone = piece.Tones[Mathf.Min(i, piece.Tones.Length - 1)];
                if (evolved && (tone == PlainSteel || tone == PlainSteel + 1))
                {
                    tone -= PlainSteel;
                }

                _block.SetVector(Ids.Look, new Vector4(tone, shine, flash, 0f));
                _commands.DrawMesh(piece.Mesh, Matrix4x4.identity, _material, i, (int)Pass.Weapon, _block);
            }
        }

        private static readonly int PlainSteel = ToneOf("Steel");

        /// <summary>Acaba la imagen y su copia borrosa, y las manda a la gráfica.</summary>
        public void End() => Finish(_weapon, _soft);

        private void Finish(RenderTexture target, RenderTexture soft)
        {
            _commands.Blit(target, soft);
            _commands.GenerateMips(soft);
            RenderTexture before = RenderTexture.active;
            Graphics.ExecuteCommandBuffer(_commands);
            RenderTexture.active = before;
        }

        // ------------------------------------------------------------ La página, en el repintado de OnGUI

        /// <summary>El pergamino, con la sombra del arma y la tinta derramada.</summary>
        public void DrawPage(in Sheet sheet, in Ink ink)
        {
            Set(sheet, ink, UpgradeGlyph.None);
            Quad(Pass.Page, sheet.Center, sheet.Size + Vector2.one * 4f, sheet.Degrees, Vector2.zero);
        }

        /// <summary>El arma con su contorno, o el icono del que sale, encima de la página.</summary>
        public void DrawWeapon(in Sheet sheet, in Ink ink, UpgradeGlyph glyph)
        {
            Set(sheet, ink, glyph);
            Quad(Pass.Ink, sheet.Center, 2f * sheet.Pixels * Half, sheet.Degrees, sheet.Spot);
        }

        /// <summary>El tajo, por encima de todo: un arco que mira hacia <paramref name="degrees"/>. <paramref name="drawn"/>: cuánto lleva dado; <paramref name="gone"/>: cuánto se ha deshecho.</summary>
        public void DrawSlash(in Sheet sheet, in Ink ink, float degrees, float half, float drawn, float gone)
        {
            Set(sheet, ink, UpgradeGlyph.None);
            _material.SetVector(Ids.Swing, new Vector4(degrees * Mathf.Deg2Rad, half * Mathf.Deg2Rad, drawn, gone));
            Quad(Pass.Slash, sheet.Center, new Vector2(4.6f, 3.4f) * sheet.Pixels, sheet.Degrees, sheet.Spot);
        }

        private void Set(in Sheet sheet, in Ink ink, UpgradeGlyph glyph)
        {
            float u = HudPainter.Unit, unit = sheet.Pixels / u; // Puntos por unidad.
            Vector2 half = 0.5f / u * sheet.Size, spot = new Vector2(sheet.Spot.x, -sheet.Spot.y) / u;
            _material.SetTexture(Ids.MainTex, _weapon != null ? _weapon : Texture2D.blackTexture);
            _material.SetTexture(Ids.SoftTex, _soft != null ? _soft : Texture2D.blackTexture);
            _material.SetVector(Ids.Sheet, new Vector4(half.x, half.y, u, sheet.Corner));
            _material.SetVector(Ids.SheetFace, new Vector4(sheet.Face.r, sheet.Face.g, sheet.Face.b, sheet.Alpha));
            _material.SetVector(Ids.SheetRim, sheet.Rim);
            _material.SetVector(Ids.SheetEdge, new Vector4(0f, 0f, 0f, sheet.Grown));
            _material.SetVector(Ids.Spot, new Vector4(spot.x, spot.y, unit, Mathf.Repeat(Time.unscaledTime, 600f)));
            _material.SetVector(Ids.Area, new Vector4(Half.x, Half.y, (half.x - 15f) / unit, FloodHalf));
            _material.SetVector(Ids.Stain, new Vector4(ink.Stain, ink.Flood, ink.Cleared, ink.Split));
            _material.SetVector(Ids.Cut, new Vector4(ink.CutCenter.x, ink.CutCenter.y, ink.CutRadius, 0f));
            _material.SetVector(Ids.Cover, new Vector4(ink.Climb, ink.Colored, ink.Morph, ink.Lift));
            Rect cell = TreeAtlas.Uv(glyph);
            _material.SetVector(Ids.GlyphCell, new Vector4(cell.x, cell.y, cell.width, cell.height));
            _material.SetVector(Ids.GlyphSize, new Vector4(GlyphHalf, 3.2f / unit, ink.Shine, 0f));
        }

        /// <summary>
        /// Un rectángulo de <paramref name="size"/> píxeles que gira con la página alrededor de <paramref name="center"/>, el de ella;
        /// <paramref name="offset"/>, dónde está el suyo. A cada esquina le da su sitio en la página, en puntos y con la Y hacia arriba.
        /// </summary>
        private void Quad(Pass pass, Vector2 center, Vector2 size, float degrees, Vector2 offset)
        {
            float u = HudPainter.Unit, angle = degrees * Mathf.Deg2Rad, cos = Mathf.Cos(angle), sin = Mathf.Sin(angle);
            bool srgb = GL.sRGBWrite;
            GL.PushMatrix();
            GL.LoadPixelMatrix(0f, Screen.width, Screen.height, 0f);
            GL.sRGBWrite = false;
            _material.SetPass((int)pass);
            GL.Begin(GL.QUADS);
            for (int i = 0; i < 4; i++)
            {
                Vector2 corner = offset + 0.5f * new Vector2(i == 1 || i == 2 ? size.x : -size.x, i >= 2 ? size.y : -size.y);
                GL.TexCoord2(corner.x / u, -corner.y / u);
                GL.Vertex3(center.x + corner.x * cos - corner.y * sin, center.y + corner.x * sin + corner.y * cos, 0f);
            }

            GL.End();
            GL.sRGBWrite = srgb;
            GL.PopMatrix();
        }

        private static class Ids
        {
            public static readonly int StageVP = Shader.PropertyToID("_StageVP");
            public static readonly int StageEye = Shader.PropertyToID("_StageEye");
            public static readonly int Object = Shader.PropertyToID("_Object");
            public static readonly int Look = Shader.PropertyToID("_Look");
            public static readonly int ToneColor = Shader.PropertyToID("_ToneColor");
            public static readonly int ToneGlow = Shader.PropertyToID("_ToneGlow");
            public static readonly int MainTex = Shader.PropertyToID("_MainTex");
            public static readonly int SoftTex = Shader.PropertyToID("_SoftTex");
            public static readonly int GlyphTex = Shader.PropertyToID("_GlyphTex");
            public static readonly int GlyphCell = Shader.PropertyToID("_GlyphCell");
            public static readonly int GlyphSize = Shader.PropertyToID("_GlyphSize");
            public static readonly int Sheet = Shader.PropertyToID("_Sheet");
            public static readonly int SheetFace = Shader.PropertyToID("_SheetFace");
            public static readonly int SheetRim = Shader.PropertyToID("_SheetRim");
            public static readonly int SheetEdge = Shader.PropertyToID("_SheetEdge");
            public static readonly int Spot = Shader.PropertyToID("_Spot");
            public static readonly int Area = Shader.PropertyToID("_Area");
            public static readonly int Stain = Shader.PropertyToID("_Stain");
            public static readonly int Cut = Shader.PropertyToID("_Cut");
            public static readonly int Swing = Shader.PropertyToID("_Swing");
            public static readonly int Cover = Shader.PropertyToID("_Cover");
        }
    }
}
