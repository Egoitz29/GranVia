using System.Collections.Generic;
using GranVia.Core;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Las aves de <see cref="CityLife"/>: bandadas que dan vueltas entre los tejados. Son solo números, sin un objeto por ave:
    /// se calculan con Burst y se dibujan en dos veces, palomas y cuervos (Bird.shader lee de cada una su aleteo). A los cuervos que están
    /// cazando (CityLife.Hunt.cs) o en una oleada (CityLife.Charge.cs) les mandan su sitio esas dos partes.
    /// </summary>
    public sealed partial class CityLife
    {
        private const int BirdCount = Flocks * BirdsPerFlock;

        private static readonly int WingsId = Shader.PropertyToID("_Wings");

        /// <summary>Lo que no cambia de cada ave.</summary>
        private struct Bird
        {
            public float3 Offset;
            public float Seed;
            public float Size; // Unas más grandes que otras.
            public float Pace; // Lo deprisa que aletea: las pequeñas, más.
        }

        private struct Flock
        {
            public Vector3 Center;
            public float Radius;
            public float Height;
            public float Speed;
            public float Phase;
            public float Fright;
            public float Lift; // Lo que suben por el susto (0..1): sin saltos.
            public Vector3 Home; // El centro del corro ahora mismo, ya a su altura.
            public float Crow; // 0..1: lo cuervos que son.
            public float Rise; // Lo que vuela más alto que las demás cuando caza (m).
            public float Shown; // 0..1: las que da el árbol no se ven hasta comprarlas.
        }

        private NativeArray<Bird> _birds;
        private NativeArray<Flock> _flocks;

        /// <summary>Dónde va este fotograma cada ave; NaN en el aleteo = el suyo, a rachas y planeando entre medias.</summary>
        private NativeArray<float3> _birdNext;

        private NativeArray<float> _birdFlap;
        private NativeArray<float3> _birdPosition;
        private NativeArray<quaternion> _birdTurn;
        private NativeArray<float3> _birdVelocity;

        /// <summary>De cada una, lo que va cambiando poco a poco: por dónde va su aleteo, la fuerza, lo recogidas que lleva las alas y lo tumbada que va.</summary>
        private NativeArray<float4> _birdStroke;

        /// <summary>Lo que se dibuja: primero el sitio para las palomas y después, desde <see cref="BirdCount"/>, el de los cuervos.</summary>
        private NativeArray<Matrix4x4> _birdMatrix;

        private NativeArray<Vector4> _birdWings;
        private NativeReference<Bounds> _birdBounds;
        private NativeReference<int2> _birdsShown; // Palomas y cuervos.
        private readonly Vector4[] _wingsShown = new Vector4[BirdCount];
        private RenderParams _birdLook;
        private MaterialPropertyBlock _pigeonWings;
        private MaterialPropertyBlock _crowWings;

        /// <summary>Para las capturas de prueba (DevCapture): dónde está la paloma número index y hacia dónde mira.</summary>
        internal static bool TryGetBird(int index, out Vector3 position, out Quaternion rotation)
        {
            CityLife life = FindAnyObjectByType<CityLife>();
            bool ready = life != null && life._ready;
            index = Mathf.Clamp(index, 0, BirdCount - 1);
            position = ready ? life._birdPosition[index] : default;
            rotation = ready ? life._birdTurn[index] : Quaternion.identity;
            return ready;
        }

        private void CreateBirds(Material material)
        {
            _birdMesh = BirdMesh();
            _crowModel = CrowMesh.Create();
            _pigeonWings = new MaterialPropertyBlock();
            _crowWings = new MaterialPropertyBlock();
            _birds = new NativeArray<Bird>(BirdCount, Allocator.Persistent);
            _flocks = new NativeArray<Flock>(Flocks, Allocator.Persistent);
            _birdNext = new NativeArray<float3>(BirdCount, Allocator.Persistent);
            _birdFlap = new NativeArray<float>(BirdCount, Allocator.Persistent);
            _birdPosition = new NativeArray<float3>(BirdCount, Allocator.Persistent);
            _birdTurn = new NativeArray<quaternion>(BirdCount, Allocator.Persistent);
            _birdVelocity = new NativeArray<float3>(BirdCount, Allocator.Persistent);
            _birdStroke = new NativeArray<float4>(BirdCount, Allocator.Persistent);
            _birdMatrix = new NativeArray<Matrix4x4>(2 * BirdCount, Allocator.Persistent);
            _birdWings = new NativeArray<Vector4>(2 * BirdCount, Allocator.Persistent);
            _birdBounds = new NativeReference<Bounds>(Allocator.Persistent);
            _birdsShown = new NativeReference<int2>(Allocator.Persistent);
            _birdLook = new RenderParams(material)
            {
                shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off,
                receiveShadows = true,
            };

            Rect walkable = _street.WalkableBounds;
            var random = new System.Random(91);
            float Range(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
            const int always = Flocks - ExtraFlocks;
            for (int n = 0; n < Flocks; n++)
            {
                // Primero las de siempre, con los mismos números al azar que antes de haber más: las tres cazadoras y las de palomas,
                // que van al final. Las que da el árbol, en medio: así los cuervos van seguidos.
                int f = n < HuntFlocks ? n : n < always ? n + ExtraFlocks : n - always + HuntFlocks;
                float along = n < always ? (n + 0.5f) / always : (n - always + 0.5f) / ExtraFlocks;
                _flocks[f] = new Flock
                {
                    Center = new Vector3(Mathf.Lerp(walkable.xMin + 50f, walkable.xMax - 50f, along), 0f, walkable.center.y + Range(-14f, 14f)),
                    Radius = Range(20f, 33f),
                    Height = Range(17f, 34f),
                    Speed = Range(8f, 11f) * (random.Next(2) == 0 ? 1f : -1f),
                    Phase = Range(0f, 6f),
                    Rise = n < always ? 0f : 2f * ((n - always) % 4 + 1),
                    Shown = n < always ? 1f : 0f,
                };
                for (int i = 0; i < BirdsPerFlock; i++)
                {
                    int index = f * BirdsPerFlock + i;
                    var bird = new Bird
                    {
                        Offset = new float3(Range(-5f, 5f), Range(-2f, 2f), Range(-4f, 4f)),
                        Seed = Range(0f, 10f),
                    };

                    // De su semilla y no de otro número al azar: los corros siguen siendo los mismos de siempre.
                    float size = Mathf.Repeat(bird.Seed * 7.31f, 1f);
                    bird.Size = Mathf.Lerp(0.86f, 1.16f, size);
                    bird.Pace = Mathf.Lerp(1.15f, 0.85f, size) * Mathf.Lerp(0.93f, 1.07f, Mathf.Repeat(bird.Seed * 3.77f, 1f));
                    _birds[index] = bird;
                    _birdStroke[index] = new float4(bird.Seed * 6f, 1f, 0f, 0f);
                    _birdTurn[index] = quaternion.identity;
                }
            }
        }

        private void DestroyBirds()
        {
            Destroy(_birdMesh);
            Destroy(_crowModel);
            if (!_birds.IsCreated)
            {
                return;
            }

            _birds.Dispose();
            _flocks.Dispose();
            _birdNext.Dispose();
            _birdFlap.Dispose();
            _birdPosition.Dispose();
            _birdTurn.Dispose();
            _birdVelocity.Dispose();
            _birdStroke.Dispose();
            _birdMatrix.Dispose();
            _birdWings.Dispose();
            _birdBounds.Dispose();
            _birdsShown.Dispose();
        }

        private void MoveBirds(Vector3 eye)
        {
            // Una matanza las espanta.
            int dead = 0;
            if (Crowd.CrowdCommands.TryGetPopulation(out Crowd.CrowdPopulation population))
            {
                dead = population.Dead;
            }

            bool slaughter = dead - _lastDead >= 4 && dead - _lastDead < 4000;
            _lastDead = dead;

            float gone = 1f - CityState.Alive;
            float dark = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.6f, gone));
            for (int f = 0; f < Flocks; f++)
            {
                Flock flock = _flocks[f];

                // Con la ciudad medio muerta (o con la bandada de la Muerte cazando), los cuervos hacen corro sobre la Muerte.
                flock.Crow = f < CrowFlocks ? Mathf.Max(dark, HuntBlend) : dark;
                Vector3 home = Vector3.Lerp(flock.Center, new Vector3(eye.x, 0f, eye.z), f < CrowFlocks ? flock.Crow : 0f);
                float height = Mathf.Lerp(flock.Height, HuntHeight + flock.Rise, f < CrowFlocks ? HuntBlend : 0f);
                bool shown = f < HuntFlocks || f >= CrowFlocks || (HuntEnabled && (f - HuntFlocks) * BirdsPerFlock < _extraCrows);
                flock.Shown = Mathf.MoveTowards(flock.Shown, shown ? 1f : 0f, Time.deltaTime / 2f);
                if (slaughter && Vector2.Distance(new Vector2(home.x, home.z), new Vector2(eye.x, eye.z)) < 70f)
                {
                    flock.Fright = 1f;
                }

                flock.Fright = Mathf.MoveTowards(flock.Fright, 0f, Time.deltaTime / 6f);
                flock.Lift = Mathf.Lerp(flock.Lift, flock.Fright, 1f - Mathf.Exp(-1.2f * Time.deltaTime));
                flock.Phase += Time.deltaTime * flock.Speed * (1f + 1.1f * flock.Lift) / flock.Radius;
                flock.Home = new Vector3(home.x, _street.Layout.GroundHeight(home.x, home.z) + height, home.z);
                _flocks[f] = flock;
            }

            new OrbitJob { Time = Time.time, Birds = _birds, Flocks = _flocks, Position = _birdNext, Flap = _birdFlap }.Run();
            for (int i = 0; i < _hunters.Length; i++)
            {
                if (!_charging && _hunters[i].State == HuntState.Flock)
                {
                    continue;
                }

                Vector3 position = HuntPosition(i, _birdNext[i], out float flap);
                _birdNext[i] = ChargePosition(i, position, ref flap);
                _birdFlap[i] = flap;
            }

            new FlyJob
            {
                Time = Time.time,
                DeltaTime = Time.deltaTime,
                Birds = _birds,
                Flocks = _flocks,
                Next = _birdNext,
                Flap = _birdFlap,
                Position = _birdPosition,
                Turn = _birdTurn,
                Velocity = _birdVelocity,
                Stroke = _birdStroke,
                Matrix = _birdMatrix,
                Wings = _birdWings,
                Bounds = _birdBounds,
                Shown = _birdsShown,
            }.Run();

            _birdLook.worldBounds = _birdBounds.Value;
            DrawBirds(_birdMesh, _pigeonWings, 0, _birdsShown.Value.x);
            DrawBirds(_crowModel, _crowWings, BirdCount, _birdsShown.Value.y);
        }

        private void DrawBirds(Mesh mesh, MaterialPropertyBlock wings, int first, int count)
        {
            if (count == 0)
            {
                return;
            }

            NativeArray<Vector4>.Copy(_birdWings, first, _wingsShown, 0, count);
            wings.SetVectorArray(WingsId, _wingsShown);
            _birdLook.matProps = wings;
            Graphics.RenderMeshInstanced(_birdLook, mesh, 0, _birdMatrix.GetSubArray(first, BirdCount), count);
        }

        /// <summary>El sitio del ave en el corro de su bandada dentro de <paramref name="ahead"/> segundos (si el corro no se mueve).</summary>
        private Vector3 OrbitPoint(int index, float ahead) => OrbitPoint(_flocks[index / BirdsPerFlock], _birds[index], index, Time.time, ahead);

        private static float3 OrbitPoint(in Flock flock, in Bird bird, int index, float now, float ahead)
        {
            float time = now + ahead;
            float phase = flock.Phase + ahead * flock.Speed * (1f + 1.1f * flock.Lift) / flock.Radius;
            float angle = phase + index % BirdsPerFlock * 0.055f + 0.1f * math.sin(time * 0.5f + bird.Seed);
            float radius = flock.Radius * (1f + 0.2f * math.sin(angle * 2f + flock.Center.x));
            float3 position = (float3)flock.Home + new float3(math.cos(angle) * radius * 1.35f, 0f, math.sin(angle) * radius * 0.85f) + bird.Offset;
            position.y += 2.5f * math.sin(angle * 1.3f + flock.Center.x) + 9f * flock.Lift + 0.4f * math.sin(time * 2f + bird.Seed * 3f);
            return position;
        }

        /// <summary>El sitio de cada una en su corro.</summary>
        [BurstCompile]
        private struct OrbitJob : IJob
        {
            public float Time;
            [ReadOnly] public NativeArray<Bird> Birds;
            [ReadOnly] public NativeArray<Flock> Flocks;
            [WriteOnly] public NativeArray<float3> Position;
            [WriteOnly] public NativeArray<float> Flap;

            public void Execute()
            {
                for (int i = 0; i < Position.Length; i++)
                {
                    Position[i] = OrbitPoint(Flocks[i / BirdsPerFlock], Birds[i], i, Time, 0f);
                    Flap[i] = float.NaN;
                }
            }
        }

        /// <summary>
        /// Las lleva a su sitio, las gira hacia donde van y mueve las alas. Cada una a su ritmo: aletea más al subir y al arrancar,
        /// planea al bajar, recoge las alas en los picados y se tumba en las curvas.
        /// </summary>
        [BurstCompile]
        private struct FlyJob : IJob
        {
            /// <summary>Lo que se tumba en las curvas y hasta dónde (tangente del ángulo: 1,5 son unos 56°).</summary>
            private const float BankGain = 7f;
            private const float MaxBank = 1.5f;

            /// <summary>Velocidad de caída (m/s) con la que empieza a recoger las alas y con la que las lleva recogidas del todo.</summary>
            private const float TuckStart = 5f;
            private const float TuckEnd = 14f;

            public float Time;
            public float DeltaTime;
            [ReadOnly] public NativeArray<Bird> Birds;
            [ReadOnly] public NativeArray<Flock> Flocks;
            [ReadOnly] public NativeArray<float3> Next;
            [ReadOnly] public NativeArray<float> Flap;
            public NativeArray<float3> Position;
            public NativeArray<quaternion> Turn;
            public NativeArray<float3> Velocity;
            public NativeArray<float4> Stroke;
            [WriteOnly] public NativeArray<Matrix4x4> Matrix; // Solo las que se ven, seguidas: palomas y, desde BirdCount, cuervos.
            [WriteOnly] public NativeArray<Vector4> Wings;
            public NativeReference<Bounds> Bounds;
            public NativeReference<int2> Shown;

            public void Execute()
            {
                float follow = 1f - math.exp(-12f * DeltaTime);
                float turn = math.saturate(8f * DeltaTime);
                float ease = 1f - math.exp(-5f * DeltaTime);
                float3 low = float.MaxValue, high = float.MinValue;
                int2 shown = new int2(0, BirdCount);
                for (int i = 0; i < Next.Length; i++)
                {
                    Flock flock = Flocks[i / BirdsPerFlock];
                    if (flock.Shown <= 0f)
                    {
                        Position[i] = Next[i];
                        continue;
                    }

                    Bird bird = Birds[i];
                    float seed = bird.Seed;
                    float4 stroke = Stroke[i];
                    float3 position = Next[i];
                    float3 step = position - Position[i];
                    Position[i] = position;
                    float moved = math.lengthsq(step);
                    if (moved > 1e-6f && moved < 25f)
                    {
                        Velocity[i] = math.lerp(Velocity[i], step / math.max(DeltaTime, 1e-4f), follow);

                        // En las curvas se tumba hacia dentro, más cuanto más cerradas.
                        float3 heading = math.normalize(step);
                        float3 lean = heading - math.mul(Turn[i], math.forward());
                        lean.y = 0f;
                        float bank = math.length(lean) * BankGain;
                        lean *= BankGain * math.min(1f, MaxBank / math.max(bank, 1e-4f));

                        // Cayendo casi a plomo no hay curva que valga ni un «arriba» claro: sigue como iba, sin girar sobre sí misma.
                        float level = math.smoothstep(0.1f, 0.6f, math.lengthsq(heading.xz));
                        float3 up = math.lerp(math.mul(Turn[i], math.up()), math.up() + lean, level);
                        Turn[i] = math.slerp(Turn[i], quaternion.LookRotationSafe(heading, up), turn);
                        stroke.w = math.lerp(stroke.w, level * math.min(bank, MaxBank) / MaxBank, ease);
                    }

                    // Aletea a rachas y planea entre medias: las rachas no se repiten igual, subiendo aletea y bajando o en una curva
                    // cerrada planea. En un picado recoge las alas.
                    float climb = Velocity[i].y;
                    float rhythm = math.sin(Time * 0.6f + seed * 2f) + 0.6f * math.sin(Time * 1.07f * bird.Pace + seed * 5f);
                    float glide = math.saturate(0.5f + 1.4f * rhythm + 0.35f * math.clamp(climb, -5f, 5f) - 0.8f * stroke.w + flock.Fright);
                    stroke.y = math.lerp(stroke.y, glide, ease);
                    glide = stroke.y;
                    stroke.z = math.lerp(stroke.z, math.saturate((-climb - TuckStart) / (TuckEnd - TuckStart)), ease);
                    // La punta va detrás del hombro (el ala se dobla); planeando, las alas algo levantadas en uve.
                    // Por dónde va el aleteo se va sumando: cambiar de ritmo no da saltos.
                    stroke.x = math.fmod(stroke.x + DeltaTime * math.lerp(17f, 11f, flock.Crow) * bird.Pace * math.lerp(0.75f, 1.15f, glide), 2f * math.PI);
                    float beat = stroke.x;
                    Stroke[i] = stroke;
                    float strength = math.lerp(0.12f, 1f, glide);
                    float dihedral = (1f - glide) * 0.12f;
                    float wing = math.isnan(Flap[i]) ? math.sin(beat) * strength + dihedral : Flap[i];
                    float tip = math.isnan(Flap[i]) ? math.sin(beat - 0.9f) * strength * 1.15f + dihedral : Flap[i] * 1.15f;

                    // La paloma se va entintando y, ya negra, a medio camino cambia al modelo del cuervo, que trae sus propios colores.
                    bool crow = flock.Crow >= 0.5f;
                    int slot = crow ? shown.y++ : shown.x++;
                    Wings[slot] = new Vector4(wing, tip, crow ? 0f : 2f * flock.Crow, stroke.z);
                    Matrix[slot] = float4x4.TRS(position, Turn[i], math.lerp(1f, 1.7f, flock.Crow) * bird.Size * flock.Shown);
                    low = math.min(low, position);
                    high = math.max(high, position);
                }

                Shown.Value = shown - new int2(0, BirdCount);
                Bounds.Value = new Bounds(0.5f * (low + high), high - low + 2.4f); // Lo que miden con las alas abiertas.
            }
        }

        /// <summary>
        /// Una paloma de pocos triángulos con las caras planas y el color en los vértices (sRGB, de la paleta):
        /// cabeza con pico, cuello con un brillo turquesa, cuerpo en dos tramos, cola en abanico con la punta
        /// oscura y alas de dos piezas (cobertoras claras con la barra oscura, primarias oscuras). uv.x: cuánto
        /// sube al aletear; uv.y: 1 en la punta del ala, que va con retraso.
        /// </summary>
        private static Mesh BirdMesh()
        {
            Color head = Color.Lerp(InkFx.Asphalt, InkFx.Granite, 0.35f);
            Color neck = Color.Lerp(InkFx.Asphalt, InkFx.AuraCyan, 0.2f);
            Color back = Color.Lerp(InkFx.Granite, InkFx.Asphalt, 0.3f);
            Color belly = Color.Lerp(InkFx.Granite, InkFx.Cornice, 0.25f);
            Color beak = Color.Lerp(InkFx.InkBrown, InkFx.Granite, 0.25f);
            Color covert = Color.Lerp(InkFx.Granite, InkFx.Cornice, 0.3f);
            Color bar = Color.Lerp(InkFx.Asphalt, InkFx.Ink, 0.25f);
            Color primary = Color.Lerp(InkFx.Asphalt, InkFx.Granite, 0.2f);

            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var colors = new List<Color>();
            var uv = new List<Vector2>();

            // Caras del cuerpo: normal hacia fuera del eje del ave, para que el sombreado escalone el volumen.
            void Face(Vector3 a, Vector3 b, Vector3 c, Color color)
            {
                Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
                Vector3 centroid = (a + b + c) / 3f;
                if (Vector3.Dot(normal, centroid - new Vector3(0f, 0.025f, centroid.z)) < 0f)
                {
                    normal = -normal;
                }

                foreach (Vector3 p in new[] { a, b, c })
                {
                    vertices.Add(p);
                    normals.Add(normal);
                    colors.Add(color);
                    uv.Add(Vector2.zero);
                }
            }

            // Piezas planas (alas y cola): normal hacia arriba; las alas, con su peso de aleteo.
            void Flat(Vector3 a, Vector3 b, Vector3 c, Color color, bool wing)
            {
                foreach (Vector3 p in new[] { a, b, c })
                {
                    vertices.Add(p);
                    normals.Add(Vector3.up);
                    colors.Add(color);
                    float reach = Mathf.Abs(p.x) - 0.035f;
                    uv.Add(wing && reach > 0f ? new Vector2(reach, Mathf.Clamp01((Mathf.Abs(p.x) - 0.2f) / 0.24f)) : Vector2.zero);
                }
            }

            void Ring(Vector3[] front, Vector3[] rear, Color top, Color bottom)
            {
                for (int k = 0; k < 4; k++)
                {
                    int n = (k + 1) % 4;
                    Color color = k == 1 || k == 2 ? bottom : top; // las dos caras de abajo son la tripa
                    Face(front[k], front[n], rear[n], color);
                    Face(front[k], rear[n], rear[k], color);
                }
            }

            // Secciones del cuerpo (arriba, derecha, abajo, izquierda), de delante atrás.
            Vector3[] skull = { new(0f, 0.07f, 0.14f), new(0.032f, 0.04f, 0.14f), new(0f, 0.012f, 0.14f), new(-0.032f, 0.04f, 0.14f) };
            Vector3[] chest = { new(0f, 0.075f, 0.07f), new(0.058f, 0.02f, 0.07f), new(0f, -0.045f, 0.07f), new(-0.058f, 0.02f, 0.07f) };
            Vector3[] hips = { new(0f, 0.06f, -0.06f), new(0.05f, 0.012f, -0.06f), new(0f, -0.04f, -0.06f), new(-0.05f, 0.012f, -0.06f) };
            var nose = new Vector3(0f, 0.042f, 0.195f);
            var rump = new Vector3(0f, 0.025f, -0.15f);

            for (int k = 0; k < 4; k++)
            {
                Face(skull[k], skull[(k + 1) % 4], nose, head);
                Face(hips[k], hips[(k + 1) % 4], rump, k == 1 || k == 2 ? belly : back);
            }

            Ring(skull, chest, neck, neck);
            Ring(chest, hips, back, belly);

            // Pico: una pirámide fina.
            var tip = new Vector3(0f, 0.034f, 0.245f);
            Vector3[] beakBase = { new(0.009f, 0.046f, 0.188f), new(0f, 0.028f, 0.188f), new(-0.009f, 0.046f, 0.188f) };
            for (int k = 0; k < 3; k++)
            {
                Face(beakBase[k], beakBase[(k + 1) % 3], tip, beak);
            }

            // Cola en abanico, con la punta oscura.
            Vector3 tailL = new(-0.028f, 0.03f, -0.12f), tailR = new(0.028f, 0.03f, -0.12f);
            Vector3 midL = new(-0.058f, 0.024f, -0.23f), midR = new(0.058f, 0.024f, -0.23f);
            Vector3 endL = new(-0.075f, 0.02f, -0.29f), endR = new(0.075f, 0.02f, -0.29f);
            Flat(tailL, tailR, midR, back, false);
            Flat(tailL, midR, midL, back, false);
            Flat(midL, midR, endR, bar, false);
            Flat(midL, endR, endL, bar, false);

            // Alas: espejo de la derecha.
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 W(float x, float y, float z) => new(x * s, y, z);
                Vector3 rootFront = W(0.035f, 0.045f, 0.075f), rootBack = W(0.035f, 0.045f, -0.06f);
                Vector3 elbowFront = W(0.2f, 0.05f, 0.07f), elbowBack = W(0.2f, 0.05f, -0.085f);
                Vector3 rootBar = Vector3.Lerp(rootFront, rootBack, 0.62f), elbowBar = Vector3.Lerp(elbowFront, elbowBack, 0.62f);
                Vector3 lead = W(0.33f, 0.05f, 0.04f), wingTip = W(0.44f, 0.045f, -0.07f), trail = W(0.3f, 0.05f, -0.105f);

                Flat(rootFront, elbowFront, elbowBar, covert, true);
                Flat(rootFront, elbowBar, rootBar, covert, true);
                Flat(rootBar, elbowBar, elbowBack, bar, true);
                Flat(rootBar, elbowBack, rootBack, bar, true);
                Flat(elbowFront, lead, elbowBack, primary, true);
                Flat(lead, wingTip, trail, primary, true);
                Flat(lead, trail, elbowBack, primary, true);
            }

            var triangles = new int[vertices.Count];
            for (int i = 0; i < triangles.Length; i++)
            {
                triangles[i] = i;
            }

            var mesh = new Mesh { name = "Paloma" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uv);
            mesh.triangles = triangles;
            // El aleteo sube las alas fuera de la malla quieta.
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1.2f);
            return mesh;
        }
    }
}
