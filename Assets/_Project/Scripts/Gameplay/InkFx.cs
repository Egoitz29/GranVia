using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La familia de efectos de la Muerte (B7): tinta, humo pintado y pinceladas, en la línea de la tinta que
    /// sale de los muertos (<see cref="SoulCollectFx"/>). Aquí está lo común:
    ///  - la paleta de los efectos (la de <c>Docs/GuiaDeEstilo.md</c>),
    ///  - las formas, dibujadas por código: bocanadas, salpicadura, gota, pincelada, anillo y estrella; guardan una
    ///    densidad que el shader <c>Arsenal/WeaponFx</c> corta con un borde limpio (ver su cabecera),
    ///  - materiales, mallas pequeñas (cascote, casquillo, losa en el suelo),
    ///  - unos pocos sistemas de partículas compartidos (gotas de tinta y bocanadas) para la Sombra, el aura y la
    ///    sangre: lanzar un efecto no crea objetos,
    ///  - <see cref="Enso"/>: el anillo de pincel con que la Sombra y el aura marcan el suelo.
    /// </summary>
    [DefaultExecutionOrder(40)]
    public sealed class InkFx : MonoBehaviour
    {
        // ------------------------------------------------------------ Paleta (sRGB, como en la guía)

        public static readonly Color Ink = Hex(0x171112);
        public static readonly Color InkBrown = Hex(0x231A17);
        public static readonly Color Bone = Hex(0xDECFAD);
        public static readonly Color BoneWarm = Hex(0xEDD9A8);
        public static readonly Color BoneDim = Hex(0x9E9480);
        public static readonly Color Gold = Hex(0xE6B55C);
        public static readonly Color GoldOld = Hex(0xB88A3E);
        public static readonly Color Ember = Hex(0xFF4D1F);
        public static readonly Color Crimson = Hex(0xDB3324);
        public static readonly Color Parchment = Hex(0xEDDEBD);
        public static readonly Color ShadowViolet = Hex(0xAD8AFF);
        public static readonly Color AuraCyan = Hex(0x70DBE6);
        public static readonly Color Cornice = Hex(0xF3EAD8);
        public static readonly Color Granite = Hex(0xA9A39A);
        public static readonly Color Slab = Hex(0xD2C3A7);
        public static readonly Color SlabDark = Hex(0xB4A386);
        public static readonly Color Sand = Hex(0xD9B98E);
        public static readonly Color Brass = Hex(0xC9A15A);
        public static readonly Color Asphalt = Hex(0x4B4A55);

        /// <summary>Sangre: carmesí hundido hacia la tinta (la guía no tiene rojo de ciudad; es de la Muerte).</summary>
        public static readonly Color Blood = Hex(0x7A1C1A);
        public static readonly Color BloodDeep = Hex(0x4E1215);

        // El cuerpo del humo y su media luna, y cuánto brilla el filo de color: iguales en todos los efectos de la casa.
        private static readonly Color SmokeBody = Hex(0x2A2236);
        private static readonly Color SmokeShade = Hex(0x6A5A86);
        private const float EdgeGlow = 1.4f;

        public static Color Hex(int rgb, float alpha = 1f)
        {
            return new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, alpha);
        }

        public static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }

        // ------------------------------------------------------------ Formas (compartidas, se crean al pedirlas)

        private static Texture2D _puffs;
        private static Texture2D _splat;
        private static Texture2D _poolShape;
        private static Texture2D _drop;
        private static Texture2D _stroke;
        private static Texture2D _ring;
        private static Texture2D _star;
        private static Texture2D _glow;
        private static Texture2D _stitch;
        private static Texture2D _verdict;
        private static Texture2D _dagger;
        private static Mesh _rock;
        private static Mesh _casing;
        private static Mesh _floorQuad;
        private static Shader _shader;

        /// <summary>El shader de la familia (Resources/Arsenal/WeaponFx).</summary>
        public static Shader Shader => _shader != null ? _shader : _shader = Resources.Load<Shader>("Arsenal/Shaders/WeaponFx");

        /// <summary>Cuatro bocanadas de humo en 2 × 2 (para la animación de hoja de texturas con fotograma al azar).</summary>
        public static Texture2D Puffs => _puffs != null ? _puffs : _puffs = PaintPuffs(256);

        /// <summary>Mancha de tinta con gotas y puntas alrededor (suelo: quemadura, charco de la Sombra).</summary>
        public static Texture2D Splat => _splat != null ? _splat : _splat = Paint("Salpicadura", 256, 256, SplatDensity, null);

        /// <summary>
        /// Charco lleno (la Sombra): casi todo el cuadrado es tinta, con el borde ondulado y puntas cortas. Su borde
        /// nunca baja de <see cref="PoolInnerEdge"/> (en unidades de medio lado), para que tape el ensō por dentro.
        /// </summary>
        public static Texture2D PoolShape => _poolShape != null ? _poolShape : _poolShape = Paint("Charco lleno", 256, 256, PoolDensity, null);

        /// <summary>Lo más adentro que llega el borde de <see cref="PoolShape"/> (fracción del medio lado).</summary>
        public const float PoolInnerEdge = 0.7f;

        /// <summary>Gota redonda, algo irregular (estirada con la velocidad es un goterón).</summary>
        public static Texture2D Drop => _drop != null ? _drop : _drop = Paint("Gota", 64, 64, DropDensity, null);

        /// <summary>Pincelada que se repite a lo largo de u, con cerdas que se rompen al apagarse.</summary>
        public static Texture2D Stroke => _stroke != null ? _stroke : _stroke = PaintStroke(256, 64);

        /// <summary>Aro irregular (onda de una explosión en el suelo).</summary>
        public static Texture2D Ring => _ring != null ? _ring : _ring = Paint("Aro", 256, 256, RingDensity, null);

        /// <summary>Estallido de puntas desiguales (fogonazo).</summary>
        public static Texture2D Star => _star != null ? _star : _star = Paint("Estallido", 128, 128, StarDensity, null);

        /// <summary>Puntada en cruz: dos pinceladas cortas.</summary>
        public static Texture2D Stitch => _stitch != null ? _stitch : _stitch = Paint("Puntada", 128, 128, StitchDensity, null);

        /// <summary>Puñal que apunta hacia abajo.</summary>
        public static Texture2D Dagger => _dagger != null ? _dagger : _dagger = Paint("Puñal", 128, 128, DaggerDensity, null);

        /// <summary>Aro de sentenciado: una vuelta de pincel sin cerrar y un punto en medio.</summary>
        public static Texture2D Verdict => _verdict != null ? _verdict : _verdict = Paint("Sentencia", 128, 128, VerdictDensity, null);

        /// <summary>Mancha suave, para brillos y estelas (forma difuminada).</summary>
        public static Texture2D Glow => _glow != null ? _glow : _glow = Paint("Brillo", 64, 64, null,
            (x, y) => Mathf.Pow(Mathf.Clamp01(1f - Mathf.Sqrt(x * x + y * y)), 1.8f));

        /// <summary>Cascote facetado de unos 1 × 1 × 1 (escalar con el tamaño 3D de la partícula).</summary>
        public static Mesh Rock => _rock != null ? _rock : _rock = BuildRock();

        /// <summary>Casquillo: prisma de seis caras, 1 de largo en z.</summary>
        public static Mesh Casing => _casing != null ? _casing : _casing = BuildCasing();

        /// <summary>Cuadrado de 1 × 1 tumbado en el suelo (normal hacia arriba), con color de vértice blanco.</summary>
        public static Mesh FloorQuad => _floorQuad != null ? _floorQuad : _floorQuad = BuildFloorQuad();

        // ------------------------------------------------------------ Materiales

        /// <summary>Material pintado: densidad cortada con borde limpio; el color de vértice va en sRGB (paleta).</summary>
        public static Material Painted(string name, Texture2D shape, float intensity = 1f, float lit = 0f)
        {
            var material = new Material(Shader) { name = name, mainTexture = shape };
            material.SetFloat("_Paint", 1f);
            material.SetFloat("_Additive", 0f);
            material.SetFloat("_SrgbVertex", 1f);
            material.SetFloat("_Intensity", intensity);
            material.SetFloat("_Lit", lit);
            return material;
        }

        /// <summary>Humo pintado con sombra en media luna, que toma la luz de la escena.</summary>
        public static Material PaintedSmoke(string name, Color shade, float edge, Color edgeColor)
        {
            Material material = Painted(name, Puffs, 1f, 1f);
            material.SetFloat("_Shade", 1f);
            material.SetColor("_ShadeColor", shade);
            material.SetFloat("_Edge", edge);
            material.SetColor("_EdgeColor", edgeColor);
            material.SetFloat("_EdgeWidth", 0.05f);
            material.SetFloat("_Soft", 0.4f);
            return material;
        }

        /// <summary>Brillo aditivo (forma difuminada): estelas, chispas.</summary>
        public static Material Additive(string name, Texture2D shape, float intensity, bool srgbVertex)
        {
            var material = new Material(Shader) { name = name, mainTexture = shape };
            material.SetFloat("_Additive", 1f);
            material.SetFloat("_Intensity", intensity);
            material.SetFloat("_SrgbVertex", srgbVertex ? 1f : 0f);
            return material;
        }

        /// <summary>
        /// Mancha en el suelo (para un <see cref="FloorQuad"/>): debajo de todo lo transparente y sobre el suelo. El
        /// cuerpo es de tinta (o <paramref name="body"/>); el alfa de <c>_Tint</c> la come desde el borde.
        /// </summary>
        public static Material FloorDecal(string name, Texture2D shape, Color edgeColor, float edge, float edgeGlow, Color? body = null)
        {
            Material material = Painted(name, shape, 1f, 0f);
            material.SetColor("_Tint", body ?? Ink);
            material.SetFloat("_Edge", edge);
            material.SetColor("_EdgeColor", edgeColor);
            material.SetFloat("_EdgeWidth", 0.06f);
            material.SetFloat("_EdgeGlow", edgeGlow);
            material.renderQueue = 2460;
            return material;
        }

        // ------------------------------------------------------------ Sistemas compartidos

        private const int DropCapacity = 1200;
        private const int PuffCapacity = 600;

        /// <summary>
        /// Con el sistema más lleno que esto, cada efecto suelta menos partículas (hasta <see cref="CrowdedShare"/>). Sin ello, al
        /// llegar al tope los golpes nuevos no se veían hasta que se apagaban los viejos.
        /// </summary>
        private const float CrowdedFrom = 0.6f;
        private const float CrowdedShare = 0.35f;

        /// <summary>Desde aquí (m) una gota no llega a un píxel: no se lanza.</summary>
        private const float DropSight = 100f;

        private static InkFx _instance;
        private int _countedFrame = -1;
        private int _dropsAlive;
        private int _puffsAlive;
        private Vector3 _eye;
        private bool _hasEye;
        private ParticleSystem _drops;
        private ParticleSystem _puffSystem;
        private Material _dropMaterial;
        private Material _puffMaterial;
        private Material _strokeMaterial;
        private Material _poolMaterial;
        private Material _stepMaterial;
        private ParticleSystem _steps;

        /// <summary>El de la escena (se crea al pedirlo).</summary>
        public static InkFx Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindAnyObjectByType<InkFx>();
                    if (_instance == null)
                    {
                        _instance = new GameObject(nameof(InkFx)).AddComponent<InkFx>();
                    }
                }

                return _instance;
            }
        }

        /// <summary>Material de pincelada (anillos): el borde se colorea con el tinte de cada anillo.</summary>
        public Material StrokeMaterial => _strokeMaterial;

        /// <summary>Material del charco de tinta (Sombra) para un <see cref="FloorQuad"/> con <c>_Tint</c>.</summary>
        public Material PoolMaterial => _poolMaterial;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            if (Shader == null)
            {
                Debug.LogError("InkFx: falta Resources/Arsenal/WeaponFx.", this);
                enabled = false;
                return;
            }

            _dropMaterial = Painted("Gotas de tinta", Drop);
            _dropMaterial.SetFloat("_Lit", 0.35f);
            // Humo de la Muerte: cuerpo de tinta violácea y un filo fino del color de cada bocanada (violeta en la
            // Sombra, cian en el aura) que no se apaga de noche. La media luna de abajo, más oscura.
            _puffMaterial = PaintedSmoke("Humo de tinta", SmokeShade, 1f, Ink);
            _puffMaterial.SetFloat("_Lit", 0.5f);
            _puffMaterial.SetFloat("_EdgeFromVertex", 1f);
            _puffMaterial.SetColor("_BodyColor", SmokeBody);
            _puffMaterial.SetFloat("_EdgeWidth", 0.045f);
            _puffMaterial.SetFloat("_EdgeGlow", EdgeGlow);
            _strokeMaterial = Painted("Pincelada", Stroke);
            _strokeMaterial.SetFloat("_Edge", 1f);
            _strokeMaterial.SetFloat("_EdgeWidth", 0.07f);
            _strokeMaterial.SetFloat("_EdgeGlow", EdgeGlow);
            _strokeMaterial.mainTextureScale = new Vector2(1f, 1f);
            _strokeMaterial.renderQueue = 2470;
            _poolMaterial = FloorDecal("Charco de tinta", PoolShape, ShadowViolet, 1f, EdgeGlow);
            _poolMaterial.SetFloat("_EdgeWidth", 0.022f); // La rampa de PoolShape es suave: filo fino.

            // Pisadas en el charco: una onda tumbada (aro de tinta con filo del color de cada una) y unas gotas.
            _stepMaterial = Painted("Pisada de tinta", Ring);
            _stepMaterial.SetFloat("_Edge", 1f);
            _stepMaterial.SetFloat("_EdgeFromVertex", 1f);
            _stepMaterial.SetColor("_BodyColor", Ink);
            _stepMaterial.SetFloat("_EdgeWidth", 0.12f);
            _stepMaterial.SetFloat("_EdgeGlow", EdgeGlow);
            _stepMaterial.renderQueue = 2465; // Encima del charco (2460), debajo de las pinceladas.
            _steps = NewSystem("Pisadas de tinta", _stepMaterial, 800, 0f);
            ParticleSystemRenderer stepRenderer = _steps.GetComponent<ParticleSystemRenderer>();
            stepRenderer.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            SetFade(_steps, 0.35f, 0.12f); // Como el humo: brota, aguanta y se come desde el borde.
            SetSize(_steps, new AnimationCurve(new Keyframe(0f, 0.3f, 3f, 3f), new Keyframe(1f, 1f, 0f, 0f)));

            _drops = NewSystem("Gotas de tinta", _dropMaterial, DropCapacity, 1.15f);
            ParticleSystemRenderer dropRenderer = _drops.GetComponent<ParticleSystemRenderer>();
            dropRenderer.renderMode = ParticleSystemRenderMode.Stretch;
            dropRenderer.velocityScale = 0.03f;
            dropRenderer.lengthScale = 1.1f;
            dropRenderer.maxParticleSize = 0.06f; // pegadas a la cámara no tapan la pantalla
            SetFade(_drops, 0.65f);
            SetSize(_drops, AnimationCurve.Linear(0f, 1f, 1f, 0.55f));

            _puffSystem = NewSystem("Humo de tinta", _puffMaterial, PuffCapacity, -0.05f);
            SetFade(_puffSystem, 0.35f, 0.12f);
            SetSize(_puffSystem, AnimationCurve.EaseInOut(0f, 0.55f, 1f, 1.25f));
            UsePuffSheet(_puffSystem);
            ParticleSystem.LimitVelocityOverLifetimeModule drag = _puffSystem.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.dampen = 0.08f;
            drag.limit = 0.3f;
            ParticleSystem.RotationOverLifetimeModule spin = _puffSystem.rotationOverLifetime;
            spin.enabled = true;
            spin.z = new ParticleSystem.MinMaxCurve(-0.35f, 0.35f);
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
            }

            Destroy(_dropMaterial);
            Destroy(_puffMaterial);
            Destroy(_strokeMaterial);
            Destroy(_poolMaterial);
            Destroy(_stepMaterial);
        }

        /// <summary>
        /// Pisada en un charco de tinta: una onda que se abre en el suelo con el filo <paramref name="glow"/> (sRGB) y
        /// un par de gotas que saltan. Barata: solo partículas de sistemas compartidos.
        /// </summary>
        public void Footstep(Vector3 feet, Color glow, float size = 0.55f)
        {
            if (_steps == null)
            {
                return;
            }

            var emit = new ParticleSystem.EmitParams
            {
                position = feet + Vector3.up * 0.06f,
                velocity = Vector3.zero,
                startSize = size * UnityEngine.Random.Range(0.8f, 1.2f),
                startLifetime = UnityEngine.Random.Range(0.45f, 0.65f),
                startColor = glow,
                rotation = UnityEngine.Random.Range(0f, 360f),
            };
            _steps.Emit(emit, 1);
            Splash(feet + Vector3.up * 0.08f, Vector3.up, UnityEngine.Random.Range(1, 4), new Vector2(0.8f, 1.8f), new Vector2(0.03f, 0.06f), Ink, 0.7f);
        }

        /// <summary>Cuántas partículas hay vivas y dónde está la cámara, una vez por fotograma.</summary>
        private void CountAlive()
        {
            if (_countedFrame == Time.frameCount)
            {
                return;
            }

            _countedFrame = Time.frameCount;
            _dropsAlive = _drops.particleCount;
            _puffsAlive = _puffSystem.particleCount;
            Camera view = Camera.main;
            _hasEye = view != null;
            _eye = _hasEye ? view.transform.position : Vector3.zero;
        }

        /// <summary>Cuántas de las <paramref name="wanted"/> se lanzan según lo lleno que esté el sistema. Una o dos, siempre que quepan.</summary>
        private static int Allowed(int wanted, ref int alive, int capacity)
        {
            float crowd = Mathf.InverseLerp(CrowdedFrom, 1f, alive / (float)capacity);
            int count = wanted <= 2 ? wanted : Mathf.Max(2, Mathf.RoundToInt(wanted * Mathf.Lerp(1f, CrowdedShare, crowd)));
            count = Mathf.Clamp(count, 0, Mathf.Max(0, capacity - alive));
            alive += count;
            return count;
        }

        /// <summary>Gotas que saltan (de tinta, de sangre...) y caen. color en sRGB.</summary>
        public void Splash(Vector3 position, Vector3 up, int count, Vector2 speed, Vector2 size, Color color, float spread = 0.8f)
        {
            if (_drops == null)
            {
                return;
            }

            CountAlive();
            if (_hasEye && (position - _eye).sqrMagnitude > DropSight * DropSight)
            {
                return;
            }

            count = Allowed(count, ref _dropsAlive, DropCapacity);
            var emit = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                Vector3 direction = (up + UnityEngine.Random.insideUnitSphere * spread).normalized;
                emit.position = position + direction * 0.05f;
                emit.velocity = direction * UnityEngine.Random.Range(speed.x, speed.y);
                emit.startSize = UnityEngine.Random.Range(size.x, size.y);
                emit.startLifetime = UnityEngine.Random.Range(0.45f, 0.85f);
                emit.startColor = Color.Lerp(color, Ink, UnityEngine.Random.value * 0.25f); // Unas más hundidas en tinta que otras.
                emit.rotation = UnityEngine.Random.Range(0f, 360f);
                _drops.Emit(emit, 1);
            }
        }

        /// <summary>Bocanadas de humo de tinta. color (sRGB) es el del filo que brilla; el cuerpo es tinta.</summary>
        public void Smoke(Vector3 position, int count, float radius, Vector2 size, Vector2 life, Vector3 drift, Color color)
        {
            if (_puffSystem == null)
            {
                return;
            }

            CountAlive();
            count = Allowed(count, ref _puffsAlive, PuffCapacity);
            var emit = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                Vector3 offset = UnityEngine.Random.insideUnitSphere * radius;
                emit.position = position + offset;
                emit.velocity = drift + offset * 0.6f + UnityEngine.Random.insideUnitSphere * 0.2f;
                emit.startSize = UnityEngine.Random.Range(size.x, size.y);
                emit.startLifetime = UnityEngine.Random.Range(life.x, life.y);
                emit.startColor = color;
                emit.rotation = UnityEngine.Random.Range(-25f, 25f);
                _puffSystem.Emit(emit, 1);
            }
        }

        /// <summary>
        /// Anillo de pincel (ensō) en el suelo: se traza en <paramref name="drawTime"/>, se abre hasta el radio y se
        /// apaga comiéndose desde las cerdas. El borde de la pincelada lleva <paramref name="glow"/> (sRGB).
        /// </summary>
        public InkRing Enso(Vector3 center, float startRadius, float radius, float width, Color glow, float drawTime, float holdTime, float fadeTime)
        {
            var ringObject = new GameObject("Pincelada");
            ringObject.transform.position = center;
            var line = ringObject.AddComponent<LineRenderer>();
            line.sharedMaterial = _strokeMaterial;
            line.useWorldSpace = true;
            line.loop = false;
            line.textureMode = LineTextureMode.Stretch;
            line.alignment = LineAlignment.TransformZ;
            ringObject.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward); // De cara arriba.
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.numCapVertices = 0;
            line.numCornerVertices = 0;
            var ring = ringObject.AddComponent<InkRing>();
            ring.Begin(line, center, startRadius, radius, width, glow, drawTime, holdTime, fadeTime);
            return ring;
        }

        // ------------------------------------------------------------ Preparación de sistemas

        /// <summary>Sistema de partículas sin emisión propia (se emite a mano), en espacio de mundo.</summary>
        public static ParticleSystem NewSystem(string name, Material material, int capacity, float gravity, Transform parent = null)
        {
            var holder = new GameObject(name);
            holder.transform.SetParent(parent != null ? parent : Instance.transform, false);
            var system = holder.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = system.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = capacity;
            main.gravityModifier = gravity;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = false;
            var particleRenderer = system.GetComponent<ParticleSystemRenderer>();
            particleRenderer.sharedMaterial = material;
            particleRenderer.shadowCastingMode = ShadowCastingMode.Off;
            particleRenderer.receiveShadows = false;
            particleRenderer.maxParticleSize = 4f;
            system.Play();
            return system;
        }

        /// <summary>
        /// Apagado a lo largo de la vida. Con el material pintado el alfa no transparenta: se come la forma desde el
        /// borde. <paramref name="hold"/> = fracción de la vida a forma completa; <paramref name="rise"/> = cuánto
        /// tarda en salir (0 = de golpe).
        /// </summary>
        public static void SetFade(ParticleSystem system, float hold, float rise = 0f)
        {
            var gradient = new Gradient();
            var alphas = rise > 0f
                ? new[] { new GradientAlphaKey(0.25f, 0f), new GradientAlphaKey(1f, rise), new GradientAlphaKey(1f, Mathf.Max(hold, rise + 0.01f)), new GradientAlphaKey(0f, 1f) }
                : new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, hold), new GradientAlphaKey(0f, 1f) };
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, alphas);
            ParticleSystem.ColorOverLifetimeModule color = system.colorOverLifetime;
            color.enabled = true;
            color.color = gradient;
        }

        public static void SetSize(ParticleSystem system, AnimationCurve curve)
        {
            ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, curve);
        }

        /// <summary>Cada bocanada coge al azar una de las cuatro formas de <see cref="Puffs"/>, y la mitad salen en espejo: ocho dibujos.</summary>
        public static void UsePuffSheet(ParticleSystem system)
        {
            ParticleSystem.TextureSheetAnimationModule sheet = system.textureSheetAnimation;
            sheet.enabled = true;
            sheet.numTilesX = 2;
            sheet.numTilesY = 2;
            sheet.animation = ParticleSystemAnimationType.WholeSheet;
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
            sheet.startFrame = new ParticleSystem.MinMaxCurve(0f, 3.999f);
            sheet.cycleCount = 1;
            system.GetComponent<ParticleSystemRenderer>().flip = new Vector3(0.5f, 0f, 0f);
        }

        // ------------------------------------------------------------ Dibujo de formas

        /// <summary>
        /// Textura con la densidad en r (y en g, desplazada, si se da <paramref name="shade"/> o la misma si no) y una
        /// mancha suave en el alfa. x e y van de -1 a 1 (y hacia arriba).
        /// </summary>
        private static Texture2D Paint(string name, int width, int height, Func<float, float, float> density, Func<float, float, float> soft)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, true, true) { name = name, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[width * height];
            Rows(height, y =>
            {
                for (int x = 0; x < width; x++)
                {
                    float u = (x + 0.5f) / width * 2f - 1f;
                    float v = (y + 0.5f) / height * 2f - 1f;
                    float d = density != null ? Mathf.Clamp01(density(u, v)) : 1f;
                    float a = soft != null ? Mathf.Clamp01(soft(u, v)) : Mathf.SmoothStep(0f, 1f, d * 3f);
                    pixels[y * width + x] = new Color32((byte)(255f * d), (byte)(255f * d), 255, (byte)(255f * a));
                }
            });

            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        /// <summary>Las filas de un dibujo, repartidas entre los núcleos: cada píxel sale solo de su sitio.</summary>
        private static void Rows(int count, Action<int> row) => System.Threading.Tasks.Parallel.For(0, count, row);

        private static Texture2D PaintPuffs(int size)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true, true) { name = "Bocanadas", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            int half = size / 2;
            for (int tile = 0; tile < 4; tile++)
            {
                int ox = (tile % 2) * half;
                int oy = (tile / 2) * half;
                int variant = tile;
                Rows(half, y =>
                {
                    for (int x = 0; x < half; x++)
                    {
                        float u = (x + 0.5f) / half * 2f - 1f;
                        float v = (y + 0.5f) / half * 2f - 1f;
                        float d = PuffDensity(u, v, variant);
                        // La sombra: lo que, mirado un poco abajo a la derecha (lejos de la luz), ya se sale.
                        float s = PuffDensity(u + 0.1f, v - 0.22f, variant);
                        pixels[(oy + y) * size + ox + x] = new Color32((byte)(255f * d), (byte)(255f * Mathf.Min(s, d)), 255,
                            (byte)(255f * Mathf.SmoothStep(0f, 1f, d * 3f)));
                    }
                });
            }

            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        /// <summary>Un cúmulo: un bulto grande y tres pequeños, con el borde algo ondulado. 1 en el centro.</summary>
        private static float PuffDensity(float x, float y, int variant)
        {
            float seed = variant * 1.73f + 0.4f;
            float d = Lobe(x, y, 0f, -0.12f, 0.58f);
            for (int i = 0; i < 3; i++)
            {
                float angle = seed * 2.1f + i * 2.25f + Mathf.Sin(seed * 5f + i) * 0.4f;
                float reach = 0.34f + 0.08f * Mathf.Sin(seed * 3f + i * 1.7f);
                float radius = 0.3f + 0.08f * Mathf.Cos(seed * 4.3f + i * 2.9f);
                d = SmoothMax(d, Lobe(x, y, Mathf.Cos(angle) * reach, 0.08f + Mathf.Sin(angle) * reach * 0.75f, radius), 0.12f);
            }

            float noise = Mathf.PerlinNoise(x * 2.6f + variant * 9.1f + 3f, y * 2.6f + variant * 4.7f + 7f) - 0.5f;
            d += noise * 0.22f;
            float border = Mathf.Clamp01((0.97f - Mathf.Max(Mathf.Abs(x), Mathf.Abs(y))) * 8f);
            return Mathf.Clamp01(d * 1.15f) * border;
        }

        private static float SplatDensity(float x, float y)
        {
            float r = Mathf.Sqrt(x * x + y * y);
            float a = Mathf.Atan2(y, x);
            float edge = 0.5f + 0.06f * Mathf.Sin(a * 3f + 0.5f) + 0.04f * Mathf.Sin(a * 7f + 1.9f) + 0.025f * Mathf.Sin(a * 13f + 0.3f);
            // Puntas: chorros cortos que salen del charco.
            for (int i = 0; i < 9; i++)
            {
                float spike = Hash(i * 3.7f) * Mathf.PI * 2f;
                float delta = Mathf.DeltaAngle(a * Mathf.Rad2Deg, spike * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                edge += (0.12f + 0.16f * Hash(i * 5.3f)) * Mathf.Exp(-delta * delta * 260f);
            }

            float d = (edge - r) / edge * 1.6f + 0.1f;
            for (int i = 0; i < 14; i++)
            {
                float angle = Hash(i * 7.1f + 1f) * Mathf.PI * 2f;
                float distance = 0.66f + 0.26f * Hash(i * 2.3f + 4f);
                float radius = 0.018f + 0.05f * Hash(i * 9.7f + 2f) * (1.1f - distance);
                d = Mathf.Max(d, Lobe(x, y, Mathf.Cos(angle) * distance, Mathf.Sin(angle) * distance, radius) * 0.9f);
            }

            d += (Mathf.PerlinNoise(x * 3.1f + 5f, y * 3.1f + 1f) - 0.5f) * 0.12f;
            return d * Mathf.Clamp01((0.98f - r) * 10f);
        }

        private static float PoolDensity(float x, float y)
        {
            float r = Mathf.Sqrt(x * x + y * y);
            float a = Mathf.Atan2(y, x);
            // Borde ondulado entre ~0.72 y ~0.88: nunca entra más allá de PoolInnerEdge.
            float edge = 0.8f + 0.04f * Mathf.Sin(a * 3f + 0.5f) + 0.025f * Mathf.Sin(a * 7f + 1.9f) + 0.015f * Mathf.Sin(a * 13f + 0.3f);
            for (int i = 0; i < 11; i++)
            {
                float spike = Hash(i * 3.7f + 0.6f) * Mathf.PI * 2f;
                float delta = Mathf.DeltaAngle(a * Mathf.Rad2Deg, spike * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                edge += (0.04f + 0.07f * Hash(i * 5.3f + 0.2f)) * Mathf.Exp(-delta * delta * 300f);
            }

            // Rampa hasta el centro: con el alfa a 1 corta justo en el borde y, al secarse, se come hacia dentro.
            float d = (edge - r) / edge * 1.05f + 0.08f;
            for (int i = 0; i < 10; i++)
            {
                float angle = Hash(i * 7.1f + 3f) * Mathf.PI * 2f;
                float distance = 0.9f + 0.05f * Hash(i * 2.3f + 6f);
                float radius = 0.015f + 0.025f * Hash(i * 9.7f + 5f);
                d = Mathf.Max(d, Lobe(x, y, Mathf.Cos(angle) * distance, Mathf.Sin(angle) * distance, radius) * 0.9f);
            }

            d += (Mathf.PerlinNoise(x * 3.1f + 5f, y * 3.1f + 1f) - 0.5f) * 0.03f;
            return d * Mathf.Clamp01((0.99f - r) * 12f);
        }

        private static float DropDensity(float x, float y)
        {
            float r = Mathf.Sqrt(x * x + y * y);
            float a = Mathf.Atan2(y, x);
            float edge = 0.86f + 0.06f * Mathf.Sin(a * 3f + 1.1f);
            return Mathf.Clamp01((edge - r) / edge * 1.3f);
        }

        private static float RingDensity(float x, float y)
        {
            float r = Mathf.Sqrt(x * x + y * y);
            float a = Mathf.Atan2(y, x);
            float center = 0.72f + 0.04f * Mathf.Sin(a * 5f + 0.7f) + 0.02f * Mathf.Sin(a * 11f);
            float halfWidth = 0.17f + 0.06f * Mathf.Sin(a * 3f + 2f) + 0.03f * Mathf.Sin(a * 9f + 1f);
            return Mathf.Clamp01((halfWidth - Mathf.Abs(r - center)) / halfWidth * 1.2f);
        }

        private static float StitchDensity(float x, float y) =>
            Mathf.Max(BrushMark(x, y, -0.68f, 0.66f, 0.66f, -0.7f, 0.4f), BrushMark(x, y, 0.62f, 0.72f, -0.7f, -0.6f, 2.3f));

        /// <summary>Una pincelada recta: entra gorda, se afina y tiembla un poco.</summary>
        private static float BrushMark(float x, float y, float ax, float ay, float bx, float by, float seed)
        {
            float dx = bx - ax, dy = by - ay;
            float t = Mathf.Clamp01(((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy));
            float px = x - ax - dx * t, py = y - ay - dy * t;
            float width = Mathf.Lerp(0.26f, 0.13f, t) * (1f + 0.14f * Mathf.Sin(t * 9f + seed) + 0.08f * Mathf.Sin(t * 21f + seed * 3f));
            return Mathf.Clamp01((width - Mathf.Sqrt(px * px + py * py)) / width * 1.3f);
        }

        private static float VerdictDensity(float x, float y)
        {
            float radius = Mathf.Sqrt(x * x + y * y);
            float turn = Mathf.Repeat(Mathf.Atan2(x, y) / (2f * Mathf.PI) + 0.93f, 1f); // Empieza arriba, gorda, y se va afinando.
            float width = Mathf.Lerp(0.23f, 0.07f, turn) * Mathf.Clamp01((0.94f - turn) * 14f) * Mathf.Clamp01(turn * 30f) * (1f + 0.1f * Mathf.Sin(turn * 31f));
            float ring = width - Mathf.Abs(radius - 0.68f - 0.03f * Mathf.Sin(turn * 9f));
            return Mathf.Clamp01(Mathf.Max(ring, 0.17f - radius) * 8f);
        }

        private static float DaggerDensity(float x, float y)
        {
            float side = Mathf.Abs(x);
            float blade = Mathf.Min(0.19f * Mathf.Clamp01((y + 0.95f) / 0.42f) - side, 0.24f - y); // Hoja, en punta por abajo.
            float guard = Mathf.Min(0.42f - 0.2f * Mathf.Abs(y - 0.26f) - side, 0.085f - Mathf.Abs(y - 0.26f - 0.18f * side * side));
            float grip = Mathf.Min(0.09f - side, 0.27f - Mathf.Abs(y - 0.5f));
            float pommel = 0.14f - Mathf.Sqrt(x * x + (y - 0.8f) * (y - 0.8f));
            return Mathf.Clamp01(Mathf.Max(Mathf.Max(blade, guard), Mathf.Max(grip, pommel)) * 7f);
        }

        private static float StarDensity(float x, float y)
        {
            float r = Mathf.Sqrt(x * x + y * y);
            float a = Mathf.Atan2(y, x);
            float edge = 0.26f;
            for (int i = 0; i < 7; i++)
            {
                float spike = (i + 0.3f * Hash(i * 4.1f)) / 7f * Mathf.PI * 2f;
                float delta = Mathf.DeltaAngle(a * Mathf.Rad2Deg, spike * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                edge += (0.35f + 0.38f * Hash(i * 6.7f + 3f)) * Mathf.Exp(-delta * delta * 30f);
            }

            return Mathf.Clamp01((edge - r) / edge * 1.4f);
        }

        /// <summary>La pincelada: a lo largo de u se repite sin costura; de través, cerdas que se rompen antes.</summary>
        private static Texture2D PaintStroke(int width, int height)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, true, true)
            {
                name = "Pincelada",
                wrapModeU = TextureWrapMode.Repeat,
                wrapModeV = TextureWrapMode.Clamp,
            };
            var pixels = new Color32[width * height];
            const float Tau = Mathf.PI * 2f;
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float u = (x + 0.5f) / width;
                    float v = (y + 0.5f) / height * 2f - 1f;
                    float halfWidth = 0.78f + 0.1f * Mathf.Sin(Tau * (u * 2f) + 0.4f) + 0.06f * Mathf.Sin(Tau * (u * 5f) + 2.1f);
                    float center = 0.06f * Mathf.Sin(Tau * (u * 3f) + 1.3f);
                    float across = Mathf.Clamp01((halfWidth - Mathf.Abs(v - center)) / halfWidth);
                    float bristles = 0.5f + 0.5f * Mathf.Sin(v * 23f + 1.7f * Mathf.Sin(Tau * u * 2f)) * Mathf.Sin(v * 9f + 0.5f);
                    float d = across * 1.25f * (0.72f + 0.28f * bristles) + 0.06f * Mathf.Sin(Tau * (u * 7f) + v * 4f);
                    d = Mathf.Clamp01(d);
                    pixels[y * width + x] = new Color32((byte)(255f * d), (byte)(255f * d), 255, (byte)(255f * Mathf.SmoothStep(0f, 1f, d * 3f)));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        private static float Lobe(float x, float y, float cx, float cy, float radius)
        {
            float dx = x - cx;
            float dy = y - cy;
            return Mathf.Clamp01((radius - Mathf.Sqrt(dx * dx + dy * dy)) / radius);
        }

        private static float SmoothMax(float a, float b, float k)
        {
            float h = Mathf.Clamp01(0.5f + 0.5f * (a - b) / k);
            return Mathf.Lerp(b, a, h) + k * h * (1f - h);
        }

        private static float Hash(float n)
        {
            float s = Mathf.Sin(n * 12.9898f + 78.233f) * 43758.5453f;
            return s - Mathf.Floor(s);
        }

        // ------------------------------------------------------------ Mallas

        private static Mesh BuildRock()
        {
            // Octaedro aplastado y desigual, con caras planas (vértices sin compartir).
            var corners = new[]
            {
                new Vector3(0.5f, 0.04f, 0.06f), new Vector3(-0.46f, -0.02f, 0.1f), new Vector3(0.05f, 0.42f, -0.04f),
                new Vector3(-0.06f, -0.38f, 0.02f), new Vector3(0.08f, 0.02f, 0.5f), new Vector3(-0.04f, 0.06f, -0.48f),
            };
            int[] faces = { 0, 2, 4, 2, 1, 4, 1, 3, 4, 3, 0, 4, 2, 0, 5, 1, 2, 5, 3, 1, 5, 0, 3, 5 };
            var vertices = new Vector3[faces.Length];
            var triangles = new int[faces.Length];
            for (int i = 0; i < faces.Length; i++)
            {
                vertices[i] = corners[faces[i]];
                triangles[i] = i;
            }

            var mesh = new Mesh { name = "Cascote", vertices = vertices, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildCasing()
        {
            const int sides = 6;
            var vertices = new System.Collections.Generic.List<Vector3>();
            var triangles = new System.Collections.Generic.List<int>();
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides;
                float a1 = (i + 1) * Mathf.PI * 2f / sides;
                var p0 = new Vector3(Mathf.Cos(a0) * 0.5f, Mathf.Sin(a0) * 0.5f, 0f);
                var p1 = new Vector3(Mathf.Cos(a1) * 0.5f, Mathf.Sin(a1) * 0.5f, 0f);
                int b = vertices.Count;
                vertices.Add(p0 + Vector3.back * 0.5f);
                vertices.Add(p1 + Vector3.back * 0.5f);
                vertices.Add(p1 + Vector3.forward * 0.5f);
                vertices.Add(p0 + Vector3.forward * 0.5f);
                triangles.AddRange(new[] { b, b + 2, b + 1, b, b + 3, b + 2 });
                // Tapas.
                int c = vertices.Count;
                vertices.Add(Vector3.back * 0.5f);
                vertices.Add(p0 + Vector3.back * 0.5f);
                vertices.Add(p1 + Vector3.back * 0.5f);
                triangles.AddRange(new[] { c, c + 1, c + 2 });
                c = vertices.Count;
                vertices.Add(Vector3.forward * 0.5f);
                vertices.Add(p1 + Vector3.forward * 0.5f);
                vertices.Add(p0 + Vector3.forward * 0.5f);
                triangles.AddRange(new[] { c, c + 1, c + 2 });
            }

            var mesh = new Mesh { name = "Casquillo" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildFloorQuad()
        {
            var mesh = new Mesh { name = "Mancha en el suelo" };
            mesh.vertices = new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(-0.5f, 0f, 0.5f) };
            mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    /// <summary>
    /// Ensō: anillo de pincel en el suelo que se traza de una pasada (con la punta más fina al empezar y al acabar),
    /// se abre hasta el radio, aguanta y se apaga comiéndose desde las cerdas. Sigue el relieve.
    /// </summary>
    public sealed class InkRing : MonoBehaviour
    {
        private const int Segments = 72;
        private const float Sweep = 352f; // No cierra del todo: se ve la pincelada.

        private LineRenderer _line;
        private Vector3 _center;
        private float _startRadius;
        private float _radius;
        private float _width;
        private float _drawTime;
        private float _holdTime;
        private float _fadeTime;
        private float _age;
        private float _startAngle;
        private float _wobbleSeed;
        private float[] _ground;
        private MaterialPropertyBlock _block;
        private Color _glow;
        private bool _released;
        private Vector3[] _directions;
        private float _paintedStrength = -1f;

        // Compartidos por todos los anillos: se rellenan y se entregan en el momento (el LineRenderer se queda con una copia).
        private static readonly Vector3[] Points = new Vector3[Segments + 1];
        private static Gradient _gradient;
        private static AnimationCurve _brush;

        private static readonly int EdgeColorId = Shader.PropertyToID("_EdgeColor");
        private static readonly int TintId = Shader.PropertyToID("_Tint");
        private static readonly GradientColorKey[] ColorKeys = { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) };
        private static readonly GradientAlphaKey[] AlphaKeys = new GradientAlphaKey[4]; // Se rellena justo antes de cada SetKeys (hilo principal).

        /// <summary>0..1: cuánto queda de anillo (lo baja <see cref="Release"/> o el tiempo).</summary>
        public float Strength { get; private set; } = 1f;

        public void Begin(LineRenderer line, Vector3 center, float startRadius, float radius, float width, Color glow, float drawTime, float holdTime, float fadeTime)
        {
            _line = line;
            _center = center;
            _startRadius = Mathf.Max(0.05f, startRadius);
            _radius = radius;
            _width = width;
            _glow = glow;
            _drawTime = Mathf.Max(0.01f, drawTime);
            _holdTime = holdTime;
            _fadeTime = Mathf.Max(0.01f, fadeTime);
            _startAngle = UnityEngine.Random.Range(0f, 360f);
            _wobbleSeed = UnityEngine.Random.Range(0f, 100f);
            _line.positionCount = Segments + 1;
            _brush ??= new AnimationCurve(
                new Keyframe(0f, 0.25f), new Keyframe(0.08f, 1f), new Keyframe(0.7f, 0.95f), new Keyframe(0.93f, 0.7f), new Keyframe(1f, 0.1f));
            _line.widthCurve = _brush;
            _line.widthMultiplier = width;

            // Los colores no cambian en toda la vida del anillo.
            _block = new MaterialPropertyBlock();
            _block.SetColor(EdgeColorId, _glow);
            _block.SetColor(TintId, InkFx.Ink);
            _line.SetPropertyBlock(_block);

            // Altura del suelo bajo el borde, una vez.
            _ground = new float[Segments + 1];
            _directions = new Vector3[Segments + 1];
            for (int i = 0; i <= Segments; i++)
            {
                _directions[i] = Direction(i);
                Vector3 edge = center + _directions[i] * radius;
                _ground[i] = Physics.Raycast(edge + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 10f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    && hit.rigidbody == null
                    ? hit.point.y - center.y
                    : 0f;
            }

            Apply();
        }

        /// <summary>Que se apague ya (para el que se creó con <c>float.PositiveInfinity</c> de espera).</summary>
        public void Release()
        {
            if (_released || this == null)
            {
                return;
            }

            _released = true;
            _holdTime = Mathf.Min(_holdTime, Mathf.Max(0f, _age - _drawTime));
        }

        private Vector3 Direction(int i)
        {
            float angle = (_startAngle + Sweep * i / Segments) * Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
        }

        private void Update()
        {
            _age += Time.deltaTime;
            if (_age >= _drawTime + _holdTime + _fadeTime)
            {
                Destroy(gameObject);
                return;
            }

            Apply();
        }

        private void Apply()
        {
            float draw = Mathf.Clamp01(_age / _drawTime);
            float eased = 1f - (1f - draw) * (1f - draw) * (1f - draw);
            float radius = Mathf.Lerp(_startRadius, _radius, eased);
            float fade = float.IsInfinity(_holdTime) ? 0f : Mathf.Clamp01((_age - _drawTime - _holdTime) / _fadeTime);
            Strength = 1f - fade;

            // Se traza de una pasada: los puntos aún no pintados se quedan en la punta del pincel.
            int drawn = Mathf.Max(2, Mathf.CeilToInt(Segments * Mathf.Clamp01(draw * 1.15f)));
            float time = Time.time;
            for (int i = 0; i <= Segments; i++)
            {
                int k = Mathf.Min(i, drawn);
                float wobble = 1f + 0.035f * Mathf.Sin(k * 0.45f + _wobbleSeed) + 0.02f * Mathf.Sin(k * 1.3f + _wobbleSeed * 2f + time * 1.5f);
                float lift = _ground[k] * (radius / Mathf.Max(_radius, 0.01f)) + 0.05f;
                Points[i] = _center + _directions[k] * (radius * wobble) + Vector3.up * lift;
            }

            _line.SetPositions(Points); // De una vez: antes eran 73 llamadas a SetPosition por anillo y frame.

            // El alfa se come la pincelada: las cerdas del final se secan antes que las del principio.
            // El degradado y sus claves se reutilizan (colorGradient copia los valores): antes eran tres objetos nuevos por frame.
            // Mientras aguanta, no cambia: no se vuelve a poner.
            float strength = 1f - fade;
            if (strength != _paintedStrength)
            {
                _paintedStrength = strength;
                _gradient ??= new Gradient();
                AlphaKeys[0] = new GradientAlphaKey(0.8f * strength, 0f);
                AlphaKeys[1] = new GradientAlphaKey(strength, 0.15f);
                AlphaKeys[2] = new GradientAlphaKey(0.9f * strength, 0.75f);
                AlphaKeys[3] = new GradientAlphaKey(0.45f * strength, 1f);
                _gradient.SetKeys(ColorKeys, AlphaKeys);
                _line.colorGradient = _gradient;
            }

            _line.textureScale = new Vector2(Mathf.Max(1f, 2f * Mathf.PI * radius / (_width * 5f)), 1f);
        }
    }
}
