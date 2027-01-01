using GranVia.Crowd;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La séptima trompeta (<see cref="PrestigeSkill.Trumpet"/>): el agujero negro pequeño que abre cada granada. Va atrapando a la
    /// gente de alrededor, de dentro afuera: se quedan sin fuerzas, flotan y le dan vueltas cada vez más cerca (<see cref="CrowdHole"/>).
    /// Al reventar los lanza por los aires, en trozos. Lo abre <see cref="GrenadeLauncher"/>.
    /// Se abre como un desgarrón (primero se hunde la calle, luego sale la bola y después se le despliega el disco), da un tirón con cada
    /// uno que se traga y al final se lo sorbe todo antes de reventar. Lo pinta BlackHole.shader.
    /// </summary>
    internal sealed class BlackHole : MonoBehaviour
    {
        /// <summary>A qué altura (m) se abre y hasta dónde sube, para que quepan los cuerpos girando.</summary>
        private const float StartHeight = 1.1f;
        private const float Height = 2.6f;
        /// <summary>Lo que mide (m) la bola negra de ancho recién abierta y con el buche lleno.</summary>
        private const float SmallSize = 0.5f;
        private const float FullSize = 1.5f;

        /// <summary>Con cuántos dentro está lleno.</summary>
        private const float FullMeal = 22f;

        /// <summary>De lo que crece, la parte que no depende de a cuántos pille.</summary>
        private const float GrowAlone = 0.45f;

        /// <summary>Cuántas veces su horizonte se ve la bola: la luz que pasa cerca también cae.</summary>
        private const float ShadowScale = 2.6f;

        /// <summary>Hasta dónde llega el disco (en horizontes) y dónde empieza.</summary>
        private const float DiskOuter = 7.5f;
        private const float DiskInner = 2.3f;

        /// <summary>El disco sale de cara a quien dispara, con esta inclinación (grados), y enseguida se tumba: cuándo empieza y lo que tarda (s).</summary>
        private const float OpenTilt = 60f;
        private const float LevelFrom = 0.38f;
        private const float LevelTime = 0.34f;

        /// <summary>Lo que dura (s) el sorbo de antes de reventar.</summary>
        private const float CollapseTime = 0.32f;


        /// <summary>Parte de su vida que tarda en alcanzar a los del borde.</summary>
        private const float ReachShare = 0.35f;

        /// <summary>A cuánto (m/s) tira de los que aún no ha atrapado: solo los frena, que andando y arrastrados a la vez quedaba falso.</summary>
        private const float Tug = 0.5f;

        /// <summary>Lo que suben los cuerpos respecto a lo que se apartan: salen sobre todo hacia arriba.</summary>
        internal const float Lift = 1.5f;

        private static readonly int RadiusId = Shader.PropertyToID("_Radius");
        private static readonly int LensId = Shader.PropertyToID("_Lens");
        private static readonly int DiskOuterId = Shader.PropertyToID("_DiskOuter");
        private static readonly int DiskNormalId = Shader.PropertyToID("_DiskNormal");
        private static readonly int SpinId = Shader.PropertyToID("_Spin");
        private static readonly int FlowId = Shader.PropertyToID("_Flow");
        private static readonly int FlashId = Shader.PropertyToID("_Flash");

        private static Mesh _quad;
        private static int _open;
        private static UniversalAdditionalCameraData _bentCamera;

        private Arsenal _arsenal;
        private Vector3 _ground;
        private float _blastRadius;
        private float _pullRadius;
        private Material _holeMaterial;
        private float _age;
        private float _size;
        private float _sizeSpeed;
        private float _spin;
        private float _flow;
        private float _flash;
        private Vector3 _tiltAxis;
        private int _eaten;
        private CrowdHole _hole;

        /// <summary>Se cambia de habilidad: el que hubiera abierto se cierra sin reventar.</summary>
        public static void CloseAll()
        {
            foreach (BlackHole hole in FindObjectsByType<BlackHole>())
            {
                Destroy(hole.gameObject);
            }
        }

        /// <param name="blastRadius">El de la granada, con sus mejoras.</param>
        public static void Open(Arsenal arsenal, Vector3 point, float blastRadius)
        {
            Vector3 ground = point;
            float drop = Prestige.SolidDistance(point + Vector3.up * 0.4f, Vector3.down, 12f, out RaycastHit hit);
            if (drop < 12f)
            {
                ground = hit.point;
            }

            var hole = new GameObject("La séptima trompeta").AddComponent<BlackHole>();
            hole._arsenal = arsenal;
            hole._ground = ground;
            hole._blastRadius = blastRadius;

            // Los muertos van con la superficie: para juntar a los de dos granadas, el radio crece en raíz de dos.
            hole._pullRadius = blastRadius * Mathf.Sqrt(Mathf.Max(1f, Prestige.Values.TrumpetWorth));
            hole.transform.position = ground + Vector3.up * StartHeight;
            hole._hole = CrowdRagdollSystem.OpenHole(hole.transform.position, ground.y, hole._pullRadius);
            hole.Build();
            arsenal.Sounds.SmallBlast(Vector3.Distance(arsenal.View.Eye.position, ground));
            if (InkFx.Instance != null)
            {
                InkFx.Instance.Enso(ground, hole._pullRadius * 0.8f, 1.2f, 0.5f, InkFx.ShadowViolet, 0.3f, 0.02f, 0.15f);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Forget()
        {
            _open = 0;
            _bentCamera = null;
        }

        private void Build()
        {
            if (_quad == null)
            {
                _quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            }

            // Cada uno con los suyos: puede haber varios abiertos, cada cual por donde va.
            _holeMaterial = new Material(Resources.Load<Shader>("Arsenal/Shaders/BlackHole")) { name = "Agujero" };
            Vector3 toEye = Vector3.ProjectOnPlane(_arsenal.View.Eye.position - transform.position, Vector3.up);
            _tiltAxis = Vector3.Cross(Vector3.up, toEye.sqrMagnitude > 0.01f ? toEye.normalized : Vector3.forward);
            Piece("Agujero", _quad, _holeMaterial, 12f);
            Show(0f, 0f, 0f);
            _open++;
            BendStreet();
        }

        /// <summary>Para torcer la calle hace falta una copia de la imagen. Cuesta algo, así que solo se pide con un agujero abierto.</summary>
        private static void BendStreet()
        {
            Camera camera = _bentCamera == null ? Camera.main : null;
            if (camera != null && camera.TryGetComponent(out UniversalAdditionalCameraData data))
            {
                _bentCamera = data;
                _bentCamera.requiresColorOption = CameraOverrideOption.On;
            }
        }

        /// <summary>Sin CreatePrimitive: su colisionador, aunque se borre al momento, llega a la física con el jugador encima.</summary>
        private void Piece(string label, Mesh mesh, Material material, float reach)
        {
            var piece = new GameObject(label);
            piece.transform.SetParent(transform, false);
            piece.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = piece.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.localBounds = new Bounds(Vector3.zero, Vector3.one * reach); // La malla no dice lo que ocupa de verdad.
        }

        private void OnDestroy()
        {
            _hole?.Close(); // Si ya ha reventado, no hace nada.
            if (_holeMaterial == null)
            {
                return; // No llegó a abrirse.
            }

            Destroy(_holeMaterial);
            if (--_open <= 0)
            {
                _open = 0;
                if (_bentCamera != null)
                {
                    _bentCamera.requiresColorOption = CameraOverrideOption.UsePipelineSettings;
                    _bentCamera = null;
                }
            }
        }

        private void Update()
        {
            if (_arsenal == null || _arsenal.View == null)
            {
                Destroy(gameObject);
                return;
            }

            BendStreet();

            float life = Mathf.Max(0.3f, Prestige.Values.TrumpetTime);
            _age += Time.deltaTime;
            float t = _age / life;
            if (t >= 1f)
            {
                Burst();
                return;
            }

            transform.position = _ground + Vector3.up * Mathf.Lerp(StartHeight, Height, Mathf.SmoothStep(0f, 1f, t / ReachShare));
            CrowdVortexSystem.Request(_ground, _pullRadius, Tug);
            CrowdCommands.Swallow(_ground, _pullRadius * Mathf.Clamp01(t / ReachShare));
            if (_hole != null)
            {
                _hole.Center = transform.position;
                _hole.Progress = t;
            }

            Grow(life, t);
        }

        /// <summary>Lo que se ve de él a estas alturas de su vida.</summary>
        private void Grow(float life, float t)
        {
            // Con cada uno que se traga, un tirón y un destello. De muchos a la vez, uno solo más fuerte.
            int caught = _hole?.Caught ?? 0;
            if (caught > _eaten)
            {
                float gulp = Mathf.Min(1f, 0.35f + 0.12f * (caught - _eaten));
                _eaten = caught;
                _flash = Mathf.Max(_flash, gulp);
                _sizeSpeed += gulp * 1.6f;
            }

            _flash *= Mathf.Exp(-Time.deltaTime * 5f);

            float fed = GrowAlone * Mathf.SmoothStep(0f, 1f, t) + (1f - GrowAlone) * Mathf.Sqrt(Mathf.Clamp01(_eaten / FullMeal));
            float target = _age < 0.1f ? 0f : Mathf.Lerp(SmallSize, FullSize, fed);

            // Un muelle: se pasa un poco y vuelve. En pasos cortos, que con un tirón del juego se dispararía.
            for (float left = Mathf.Min(Time.deltaTime, 0.1f); left > 0f; left -= 0.01f)
            {
                float step = Mathf.Min(left, 0.01f);
                _sizeSpeed += ((target - _size) * 110f - _sizeSpeed * 11f) * step;
                _size = Mathf.Max(0f, _size + _sizeSpeed * step);
            }

            // Primero se hunde la calle, luego el disco se desenrolla hacia fuera.
            float lens = Mathf.SmoothStep(0f, 1f, _age / 0.22f);
            float disk = 1f - Mathf.Pow(1f - Mathf.Clamp01((_age - 0.18f) / 0.9f), 3f);

            // Al final se lo sorbe todo: el disco entra, la bola se hincha un instante y se cierra con un destello.
            float closing = Mathf.Clamp01((_age - (life - CollapseTime)) / CollapseTime);
            disk *= 1f - Mathf.SmoothStep(0f, 1f, closing / 0.7f);
            float squeeze = (1f + 0.25f * Mathf.Sin(Mathf.Clamp01(closing / 0.5f) * Mathf.PI)) * (1f - Mathf.Pow(Mathf.Clamp01((closing - 0.45f) / 0.55f), 2f) * 0.9f);
            _flash = Mathf.Max(_flash, closing * 1.6f);

            float speed = Mathf.Lerp(2.2f, 5.5f, t) + closing * 14f;
            _spin += Time.deltaTime * speed;
            _flow += Time.deltaTime * (speed * 0.45f + _flash);
            Show(_size * squeeze, lens, disk);
        }

        /// <param name="size">Lo que mide la bola negra de ancho (m).</param>
        private void Show(float size, float lens, float disk)
        {
            float radius = Mathf.Max(0.012f, 0.5f * size / ShadowScale);
            float outer = Mathf.Lerp(DiskInner, DiskOuter, disk);
            _holeMaterial.SetFloat(RadiusId, radius);
            _holeMaterial.SetFloat(LensId, lens);
            _holeMaterial.SetFloat(DiskOuterId, outer);
            float tilt = OpenTilt * (1f - Mathf.SmoothStep(0f, 1f, (_age - LevelFrom) / LevelTime)); // Acaba horizontal del todo.
            _holeMaterial.SetVector(DiskNormalId, Quaternion.AngleAxis(tilt, _tiltAxis) * Vector3.up);
            _holeMaterial.SetFloat(SpinId, _spin);
            _holeMaterial.SetFloat(FlowId, _flow);
            _holeMaterial.SetFloat(FlashId, _flash);
        }

        private void Burst()
        {
            float force = Prestige.Values.TrumpetForce;
            bool fed = _hole != null && _hole.Burst(force, force * Lift, _arsenal.GibRadius > 0f) > 0;
            _arsenal.Blast(_ground, _blastRadius, force, loudness: _arsenal.View.Launcher.Motion.blastLoudness, lift: Lift, bloody: fed);
            _arsenal.Launcher.Scatter(_ground);
            Lab.LabBolt.Hit(transform.position, 1.2f);
            Destroy(gameObject);
        }
    }
}
