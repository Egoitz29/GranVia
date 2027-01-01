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
    /// Luna llena (<see cref="PrestigeSkill.FullMoon"/>): cada tajo de la guadaña suelta una media luna morada que avanza por la calle,
    /// siempre igual de lejos, y corta a todos los que pilla. La hoja la pinta de derecha a izquierda en su mismo plano y con su misma diagonal; se
    /// despega de ella, coge velocidad y se abre poco a poco. La suelta <see cref="ScytheAttack"/> cuando pasa la hoja; la pinta MoonWave.shader.
    /// </summary>
    internal sealed class MoonWave : MonoBehaviour
    {
        private const int Across = 48;
        private const int Deep = 8;
        private const float Height = 1.3f; // Del suelo a la hoja, en el centro, ya por la calle.
        private const float SettleDistance = 8f; // Metros en los que pasa de la altura del tajo a esa.
        private const float Curve = 0.6f; // Lo que se quedan atrás las puntas, en partes de la media anchura.
        private const float MaxLift = 1.15f; // Lo que sube una punta y baja la otra, como mucho: más ancha, se va tendiendo para no pasar por encima de la gente.
        private const float Backlog = 3f; // Metros por detrás del filo en los que aún corta a los que no cupieron en su fotograma.
        private const int MaxPerFrame = 12;
        private const float BirthHalf = 1.05f; // Media anchura del arco que hace la hoja: así nace.
        private const float BirthAhead = 1.3f; // A esa distancia de los ojos cruza la hoja...
        private const float BirthDrop = 0.33f; // ...y eso por debajo de ellos.
        private const float AlreadyDrawn = 0.45f; // Lo que ya ha barrido la hoja cuando sale.
        private const float EndShare = 0.55f; // Lo que queda de ella al final del recorrido.
        private const float FadeDistance = 11f; // En los últimos metros se deshace.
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
        private Vector3 _forward;
        private Vector3 _right;
        private float _widest; // Media anchura cuando más grande es.
        private float _roll; // La diagonal del tajo (grados).
        private float _birthHeight; // Sobre los pies.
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
            Vector3 blade = eye.position + eye.forward * BirthAhead - eye.up * BirthDrop;
            wave._birthHeight = Mathf.Clamp(blade.y - feet.y, 0.5f, 2.2f);
            wave._range = Mathf.Min(Prestige.Values.MoonRange, DistanceToWall(feet, forward));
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

        /// <summary>La diagonal con esa media anchura: la del tajo, hasta que las puntas subirían o bajarían demasiado.</summary>
        private float RollAt(float half)
        {
            float most = Mathf.Asin(Mathf.Clamp01(MaxLift / half)) * Mathf.Rad2Deg;
            return Mathf.Clamp(_roll, -most, most);
        }

        private float HeightAt(float distance) =>
            Mathf.Lerp(_birthHeight, Height, Mathf.SmoothStep(0f, 1f, (distance - BirthAhead) / SettleDistance));

        // ------------------------------------------------------------ Cortes

        private void Cut(float before)
        {
            // Un solo disco que cubre toda la franja; dentro se mira a quién ha cruzado de verdad el filo.
            float full = HalfAt(_front); // Corta lo que se ve, ni más ni menos.
            float roll = RollAt(full) * Mathf.Deg2Rad;
            float half = full * Mathf.Cos(roll);
            float slope = Mathf.Tan(roll);
            float height = HeightAt(_front);
            float back = before - half * Curve - Backlog;
            float deep = 0.5f * (_front - back);
            Vector3 center = _feet + _forward * (back + deep) + Vector3.up * height;
            CrowdCommands.CollectAgentsInSweep(center, center, Mathf.Sqrt(half * half + deep * deep), 0.9f, _near);

            int cuts = 0;
            foreach ((Entity agent, float3 found, float _) in _near)
            {
                Vector3 point = found;
                Vector3 offset = point - _feet;
                float side = Vector3.Dot(offset, _right);
                float ahead = Vector3.Dot(offset, _forward);
                float edge = _front - Behind(side, half);
                if (Mathf.Abs(side) > half || ahead < 0f || ahead > edge || ahead < edge - (_front - before) - Backlog)
                {
                    continue;
                }

                // Por donde le pasa la hoja, inclinada: a unos la cabeza, a otros por la mitad y a otros las piernas.
                // A quien no llega a esa altura (niños, sentados), por lo más alto que se le ha encontrado.
                float blade = _feet.y + height + slope * side;
                point.y = found.y < _feet.y + height - 0.01f ? Mathf.Min(blade, found.y) : blade;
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

        /// <summary>La lleva a donde va el filo, tendida en el plano del tajo; al final se deshace.</summary>
        private void Place()
        {
            float half = HalfAt(_front);
            float roll = RollAt(half);
            Vector3 center = _feet + _forward * _front + Vector3.up * HeightAt(_front);
            Quaternion facing = Quaternion.LookRotation(_forward) * Quaternion.Euler(0f, 0f, roll);
            transform.SetPositionAndRotation(center, facing);

            // La cola se estira con la carrera: recién salida es un trazo fino; ya lanzada, la tinta se le queda atrás.
            float run = _front - BirthAhead;
            float stretch = Mathf.SmoothStep(0f, 1f, run / 8f);
            float gone = 1f - Mathf.Clamp01((_range - _front) / FadeDistance);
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
                PrestigeFx.Wisps(at, 2, 0.2f, _forward * 3f + Vector3.up * 0.3f, 0.28f, 0.6f, 0.4f);
            }
        }
    }
}
