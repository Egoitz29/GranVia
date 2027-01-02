using System.Collections.Generic;
using GranVia.Crowd;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Luna llena (<see cref="PrestigeSkill.FullMoon"/>): cada tajo de la guadaña suelta una media luna morada que sale hacia donde se
    /// apunta, también arriba o abajo, siempre igual de lejos si no da antes en el suelo o en la fachada, y corta a todos los que pilla. La hoja la pinta de derecha a izquierda en su mismo plano y con su misma diagonal; se
    /// despega de ella, coge velocidad, se pone horizontal enseguida y se abre poco a poco. La suelta <see cref="ScytheAttack"/> cuando pasa la hoja; la pinta MoonWave.shader.
    /// </summary>
    internal sealed class MoonWave : MonoBehaviour
    {
        private const int Across = 48;
        private const int Deep = 8;
        private const float Slack = 0.6f; // Lo que puede pasar por encima de una cabeza, o por debajo de unos pies, y aún cortar: niños, sentados.
        private const float BodyRadius = 0.3f;
        private const float GroundStep = 0.5f; // Cada cuántos metros se mira si ya ha llegado al suelo.
        private const float Curve = 0.6f; // Lo que se quedan atrás las puntas, en partes de la media anchura.
        private const float MaxLift = 1.15f; // Lo que sube una punta y baja la otra, como mucho: más ancha, se va tendiendo para no pasar por encima de la gente.
        private const float LevelTime = 0.35f; // Lo que tarda en pasar de la diagonal del tajo a la horizontal (s): arranca y acaba suave.
        private const float Backlog = 3f; // Metros por detrás del filo en los que aún corta a los que no cupieron en su fotograma.
        private const int MaxPerFrame = 12;
        private const float BirthHalf = 1.05f; // Media anchura del arco que hace la hoja: así nace.
        private const float BirthAhead = 1.3f; // A esa distancia de los ojos cruza la hoja...
        private const float BirthDrop = 0.33f; // ...y eso por debajo de ellos. Va en paralelo a la mirada: apuntando recto, a la altura del pecho.
        private const float AlreadyDrawn = 0.45f; // Lo que ya ha barrido la hoja cuando sale.
        private const float EndShare = 0.55f; // Lo que queda de ella al final del recorrido.
        private const float FadeDistance = 11f; // En los últimos metros se deshace...
        private const float FadeShare = 0.4f; // ...sin pasar de esa parte del recorrido, si da pronto en el suelo o en una pared.
        private const float SlowStart = 0.25f; // Parte de su velocidad mientras la hoja la pinta...
        private const float SpeedUpTime = 0.14f; // ...y lo que tarda en cogerla entera.
        private const float FleshGap = 0.09f;

        private static readonly int HalfId = Shader.PropertyToID("_Half");
        private static readonly int CurveId = Shader.PropertyToID("_Curve");
        private static readonly int TailId = Shader.PropertyToID("_Tail");
        private static readonly int RiseId = Shader.PropertyToID("_Rise");
        private static readonly int DrawnId = Shader.PropertyToID("_Drawn");
        private static readonly int GoneId = Shader.PropertyToID("_Gone");
        private static readonly int SeedId = Shader.PropertyToID("_Seed");
        private static readonly int RunId = Shader.PropertyToID("_Run");
        private static readonly List<MoonWave> Flying = new List<MoonWave>();

        private static Material _material;
        private static Mesh _mesh;

        private readonly List<(Entity agent, float3 point, float along)> _near = new List<(Entity, float3, float)>();
        private MaterialPropertyBlock _block;
        private MeshRenderer _renderer;
        private Vector3 _feet;
        private Vector3 _origin; // De donde sale la línea que recorre.
        private Vector3 _aim; // Hacia donde apunta la mira.
        private Vector3 _up; // El arriba de la mirada.
        private Vector3 _forward; // Lo mismo, en planta.
        private Vector3 _right;
        private float _widest; // Media anchura cuando más grande es.
        private float _roll; // La diagonal del tajo (grados).
        private float _range;
        private float _front;
        private float _age;
        private float _drawTime;
        private float _seed;
        private float _nextWisp;
        private float _nextFlesh;

        public static string Status => $"Ondas en la calle: {Flying.Count}";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Forget() => Flying.Clear();

        public static void DropAll()
        {
            foreach (MoonWave wave in Flying)
            {
                if (wave != null)
                {
                    Destroy(wave.gameObject);
                }
            }

            Flying.Clear();
        }

        /// <param name="forward">Hacia donde se mira, en planta.</param>
        /// <param name="eye">La cámara: la onda sale hacia donde apunta.</param>
        /// <param name="roll">La diagonal del tajo, vista de frente (grados; positivo: más alto por la derecha).</param>
        /// <param name="drawTime">Lo que le queda a la hoja para acabar de cruzar (s): lo que tarda en acabar de pintarla.</param>
        /// <param name="extraWidth">Metros de más de ancho, por las mejoras del árbol. El recorrido no cambia.</param>
        public static void Launch(Vector3 feet, Vector3 forward, Transform eye, float roll, float drawTime, float extraWidth)
        {
            var wave = new GameObject("Onda de la guadaña").AddComponent<MoonWave>();
            wave._feet = feet;
            wave._forward = forward;
            wave._right = Vector3.Cross(Vector3.up, forward);
            wave._widest = Mathf.Max(BirthHalf, 0.5f * (Prestige.Values.MoonWidth + extraWidth));
            wave._roll = roll;
            wave._aim = eye.forward;
            wave._up = Vector3.Cross(wave._aim, wave._right).normalized; // Sin el ladeo de la cámara.
            wave._origin = eye.position - wave._up * BirthDrop;
            float flat = Mathf.Max(0.05f, Vector3.Dot(wave._aim, forward));
            float range = Mathf.Min(Prestige.Values.MoonRange, DistanceToWall(feet, forward) / flat);
            wave._range = Mathf.Max(0.5f, DistanceToGround(wave._origin, wave._aim, range));
            wave._front = Mathf.Min(BirthAhead, wave._range);
            wave._drawTime = Mathf.Clamp(drawTime, 0.03f, 0.12f);
            wave._seed = Random.value * 20f;
            wave._nextWisp = 3f;
            wave.Build();
            wave.Cut(0f); // Los que hay entre los pies y la hoja.
            wave.Place();
            Flying.Add(wave);
        }

        /// <summary>Lo que hay en línea recta hasta la fachada (m). Los bancos y las farolas no la paran.</summary>
        private static float DistanceToWall(Vector3 from, Vector3 direction)
        {
            if (!CrowdCommands.TryGetWalkableBounds(out Rect street) || !street.Contains(new Vector2(from.x, from.z)))
            {
                return float.MaxValue;
            }

            float x = Mathf.Abs(direction.x) < 1e-4f ? float.MaxValue : ((direction.x > 0f ? street.xMax : street.xMin) - from.x) / direction.x;
            float z = Mathf.Abs(direction.z) < 1e-4f ? float.MaxValue : ((direction.z > 0f ? street.yMax : street.yMin) - from.z) / direction.z;
            return Mathf.Min(x, z);
        }

        /// <summary>Lo que recorre hasta dar en el suelo (m), con el relieve de la calle, o <paramref name="range"/> si no llega.</summary>
        private static float DistanceToGround(Vector3 from, Vector3 direction, float range)
        {
            for (float distance = GroundStep; distance < range; distance += GroundStep)
            {
                Vector3 point = from + direction * distance;
                if (CrowdCommands.TryGetStreetHeight(point, out float street) && point.y <= street)
                {
                    return distance;
                }
            }

            return range;
        }

        private void Update()
        {
            if (Time.deltaTime <= 0f)
            {
                return;
            }

            float before = _front;
            _age += Time.deltaTime;
            float speed = Prestige.Values.MoonSpeed * Mathf.Lerp(SlowStart, 1f, Mathf.SmoothStep(0f, 1f, _age / SpeedUpTime));
            _front = Mathf.Min(_range, _front + speed * Time.deltaTime);
            Cut(before);
            if (_front >= _range)
            {
                Destroy(gameObject);
                return;
            }

            Place();
        }

        private void OnDestroy()
        {
            Flying.Remove(this);
        }

        /// <summary>Cuánto se queda atrás el filo a <paramref name="side"/> metros del centro, con esa media anchura.</summary>
        private static float Behind(float side, float half)
        {
            float share = side / half;
            return half * Curve * share * share;
        }

        /// <summary>
        /// Su media anchura a esos metros. Se abre a ritmo constante, como algo que se aleja de verdad: en la pantalla nunca se la ve
        /// hincharse. Pasado el máximo, mengua despacio.
        /// </summary>
        private float HalfAt(float distance)
        {
            float peak = Mathf.Max(BirthAhead + 0.1f, Prestige.Values.MoonPeak);
            float open = Mathf.InverseLerp(BirthAhead, peak, distance);
            if (open < 1f)
            {
                return Mathf.Lerp(BirthHalf, _widest, open * (1.25f - 0.25f * open)); // Llega al máximo sin frenazo.
            }

            // Sobre el recorrido entero: que una fachada la corte antes no la hace menguar más deprisa.
            float gone = Mathf.InverseLerp(peak, Mathf.Max(peak + 0.1f, Prestige.Values.MoonRange), distance);
            return _widest * Mathf.Lerp(1f, EndShare, gone * gone);
        }

        /// <summary>La diagonal ahora, con esa media anchura: nace con la del tajo y se tiende enseguida hasta quedar horizontal.</summary>
        private float RollAt(float half)
        {
            float most = Mathf.Asin(Mathf.Clamp01(MaxLift / half)) * Mathf.Rad2Deg;
            return Mathf.Clamp(_roll * (1f - Mathf.SmoothStep(0f, 1f, _age / LevelTime)), -most, most);
        }

        // ------------------------------------------------------------ Cortes

        private void Cut(float before)
        {
            // Un disco que recorre toda la franja, subiendo o bajando con ella; dentro se mira a quién ha cruzado de verdad el filo.
            float full = HalfAt(_front); // Corta lo que se ve, ni más ni menos.
            float roll = RollAt(full) * Mathf.Deg2Rad;
            float half = full * Mathf.Cos(roll);
            float slope = Mathf.Tan(roll) * _up.y;
            float flat = Mathf.Max(0.05f, Vector3.Dot(_aim, _forward)); // Metros en planta por cada metro recorrido.
            float back = Mathf.Max(0f, before - half * Curve - Backlog);
            // Muy empinada, baja o sube mucho mientras cruza un cuerpo.
            float slack = Slack + Mathf.Min(1f, BodyRadius * Mathf.Abs(_aim.y) / flat);
            CrowdCommands.CollectAgentsInSweep(_origin + _aim * back, _origin + _aim * _front, half, slack + Mathf.Abs(slope) * half, _near);

            int cuts = 0;
            foreach ((Entity agent, float3 found, float _) in _near)
            {
                Vector3 point = found;
                Vector3 offset = point - _feet;
                float side = Vector3.Dot(offset, _right);
                if (Vector3.Dot(offset, _forward) < 0f)
                {
                    continue;
                }

                float ahead = Mathf.Max(0f, Vector3.Dot(point - _origin, _forward)) / flat; // Metros de recorrido hasta él.
                float edge = _front - Behind(side, half);
                if (Mathf.Abs(side) > half || ahead > edge || ahead < edge - (_front - before) - Backlog)
                {
                    continue;
                }

                // Por donde le pasa la hoja: según se apunte, la cabeza, la mitad o las piernas.
                // Si le pasa rozando por encima (niños, sentados) o por debajo, por lo más cercano de su cuerpo; si no le roza, se libra.
                float line = _origin.y + _aim.y * Mathf.Clamp(ahead, back, _front);
                float blade = line + slope * side;
                point.y = found.y < line - 0.01f ? Mathf.Min(blade, found.y) : found.y > line + 0.01f ? Mathf.Max(blade, found.y) : blade;
                if (Mathf.Abs(blade - point.y) > slack)
                {
                    continue;
                }

                Vector3 fling = _forward * 1.6f + _right * Random.Range(-0.4f, 0.4f) + Vector3.up * 0.6f;
                if (!CrowdCommands.KillWithSever(agent, point, fling))
                {
                    continue;
                }

                if (cuts < 3)
                {
                    InkFx.Instance?.Splash(point, _forward, 4, new Vector2(2f, 5f), new Vector2(0.015f, 0.035f), InkFx.ShadowViolet * 1.8f, 0.6f);
                }

                if (++cuts >= MaxPerFrame)
                {
                    break; // Los demás, en el fotograma siguiente.
                }
            }

            Arsenal arsenal = Arsenal.Instance;
            if (cuts == 0 || arsenal == null)
            {
                return;
            }

            arsenal.View?.Scythe?.Stain(cuts);
            if (Time.time >= _nextFlesh && _front < 25f)
            {
                _nextFlesh = Time.time + FleshGap;
                arsenal.Sounds.ScytheFlesh();
            }
        }

        // ------------------------------------------------------------ Cómo se ve

        private static Material Paint => _material != null
            ? _material
            : _material = new Material(Resources.Load<Shader>("Arsenal/Shaders/MoonWave")) { name = "Onda de la guadaña" };

        /// <summary>Una rejilla de lado a lado (x, -1..1) y del filo a la cola (y, 0..1). La forma se la da el shader, así que vale para todas.</summary>
        private static Mesh Grid
        {
            get
            {
                if (_mesh != null)
                {
                    return _mesh;
                }

                var vertices = new Vector3[(Across + 1) * (Deep + 1)];
                var triangles = new int[Across * Deep * 6];
                int k = 0;
                for (int i = 0; i <= Across; i++)
                {
                    for (int j = 0; j <= Deep; j++)
                    {
                        int v = i * (Deep + 1) + j;
                        vertices[v] = new Vector3(Mathf.Sin((i / (float)Across - 0.5f) * Mathf.PI), j / (float)Deep, 0f); // Más juntos en las puntas, que es donde se afila.
                        if (i < Across && j < Deep)
                        {
                            int next = v + Deep + 1;
                            (triangles[k], triangles[k + 1], triangles[k + 2]) = (v, v + 1, next);
                            (triangles[k + 3], triangles[k + 4], triangles[k + 5]) = (v + 1, next + 1, next);
                            k += 6;
                        }
                    }
                }

                return _mesh = new Mesh { name = "Onda de la guadaña", vertices = vertices, triangles = triangles };
            }
        }

        private void Build()
        {
            _block = new MaterialPropertyBlock();
            gameObject.AddComponent<MeshFilter>().sharedMesh = Grid;
            _renderer = gameObject.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = Paint;
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            float reach = 2f * _widest + 3f;
            _renderer.localBounds = new Bounds(new Vector3(0f, 0f, -0.5f * reach), new Vector3(reach, reach, reach)); // La malla no sabe lo que mide.
            _block.SetFloat(CurveId, Curve);
            _block.SetFloat(SeedId, _seed);
        }

        /// <summary>La lleva a donde va el filo, con la diagonal que le toca; al final se deshace.</summary>
        private void Place()
        {
            float half = HalfAt(_front);
            float roll = RollAt(half);
            Vector3 center = _origin + _aim * _front;
            Quaternion facing = Quaternion.LookRotation(_aim, _up) * Quaternion.Euler(0f, 0f, roll);
            transform.SetPositionAndRotation(center, facing);

            // La cola se estira con la carrera: recién salida es un trazo fino; ya lanzada, la tinta se le queda atrás.
            float run = _front - BirthAhead;
            float stretch = Mathf.SmoothStep(0f, 1f, run / 8f);
            float gone = 1f - Mathf.Clamp01((_range - _front) / Mathf.Min(FadeDistance, _range * FadeShare));
            _block.SetFloat(HalfId, half);
            _block.SetFloat(TailId, Mathf.Lerp(0.6f, 2.6f, stretch) * Mathf.Lerp(1f, 0.7f, gone));
            _block.SetFloat(RiseId, Mathf.Lerp(0.42f, 1.2f, stretch) * Mathf.Lerp(1f, 0.7f, gone));
            _block.SetFloat(DrawnId, Mathf.Lerp(AlreadyDrawn, 1f, _age / _drawTime));
            _block.SetFloat(GoneId, gone * gone);
            _block.SetFloat(RunId, run);
            _renderer.SetPropertyBlock(_block);

            if (_front >= _nextWisp && gone < 0.8f)
            {
                // El humo se le escapa por las puntas, que es por donde se rasga.
                _nextWisp = _front + 1.8f;
                float u = Random.Range(0.45f, 0.95f) * (Random.value < 0.5f ? -1f : 1f);
                Vector3 at = center + facing * new Vector3(u * half, 0f, -Curve * half * u * u - 0.3f);
                PrestigeFx.Wisps(at, 2, 0.2f, _aim * 3f + Vector3.up * 0.3f, 0.28f, 0.6f, 0.4f);
            }
        }
    }
}
