using System.Collections.Generic;
using GranVia.Crowd;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Abrir en canal (<see cref="PrestigeSkill.Canal"/>): con el clic apretado la motosierra coge fuerza; al soltarlo, o al llegar al
    /// tope, sale del suelo una sierra enorme que corre en línea recta abriendo la calle y parte en dos a todos los que pilla.
    /// Cuándo se carga y se suelta lo lleva <see cref="Chainsaw"/>.
    /// </summary>
    internal sealed class CanalSkill
    {
        private const float Speed = 30f; // m/s
        private const float RiseTime = 0.14f;
        private const float SinkTime = 0.28f;
        private const float StayTime = 0.7f; // Lo que sigue abierta la grieta.
        private const float CloseTime = 0.7f;
        private const float PointGap = 0.7f;
        private const float Behind = 3f; // Los que no caben en un fotograma caen en el siguiente, hasta aquí atrás.
        private const int KillsPerFrame = 8;
        private const float Impulse = 2.6f;
        private const float CrackWidth = 1.1f;
        private const float FullRadius = 2f;

        private sealed class Rift
        {
            public Vector3 From;
            public Vector3 Forward;
            public Vector3 Ground; // El suelo por donde va ahora.
            public float Gone;
            public float Length;
            public float Radius;
            public float Half; // Medio ancho de lo que corta.
            public float Age;
            public float Ended; // Segundos desde que se paró; negativo, sigue corriendo.
            public float NextPuff;
            public float Spin;
            public Transform Mount;
            public Transform[] Wheels; // Dos, abiertas en uve: una sola, vista desde atrás, sería una raya.
            public SmokeTrail Trail;
            public LineRenderer Crack;
            public readonly List<Vector3> Points = new List<Vector3>();
        }

        private static Mesh _wheelMesh;
        private static Material _steel;

        private readonly List<Rift> _rifts = new List<Rift>();
        private readonly List<CrowdCommands.NearAgent> _near = new List<CrowdCommands.NearAgent>();
        private LineRenderer _guide;
        private float _nextGuideWisp;
        private int _last; // Los que ha partido la última.

        /// <summary>0..1: lo que lleva cargado.</summary>
        public float Charge { get; set; }

        public string Status => Charge > 0f ? $"Fuerza: {Charge * 100f:0} %" : _last > 0 ? $"Partidos de una vez: {_last}" : "Mantén el clic y suelta";

        public void Drop()
        {
            Charge = 0f;
            _last = 0;
            _rifts.ForEach(End);
            _rifts.Clear();
            if (_guide != null)
            {
                Object.Destroy(_guide.gameObject);
                _guide = null;
            }
        }

        private static float LengthOf(Arsenal arsenal, float charge) =>
            Mathf.Lerp(Prestige.Values.CanalLength * 0.3f, Prestige.Values.CanalLength, charge) + 4f * arsenal.MeleeReach * charge;

        /// <summary>El tajo ha dado en el suelo: sale la sierra.</summary>
        public void Launch(Arsenal arsenal, float charge)
        {
            Vector3 feet = arsenal.Player.transform.position;
            Vector3 forward = Flat(arsenal);
            float length = LengthOf(arsenal, charge);
            length = Mathf.Max(2f, Prestige.SolidDistance(feet + Vector3.up * 1.2f, forward, length, out _) - 0.4f);
            float radius = Mathf.Lerp(1.1f, FullRadius, charge);
            var rift = new Rift
            {
                From = feet + forward * 0.9f,
                Forward = forward,
                Length = length - 0.9f,
                Radius = radius,
                Half = Prestige.Values.CanalWidth * 0.5f * Mathf.Lerp(0.7f, 1f, charge) + 0.15f * arsenal.MeleeReach,
                Ended = -1f,
                Mount = new GameObject("Sierra que abre la calle").transform,
                Crack = NewLine("Grieta", CrackWidth * (radius / FullRadius), InkFx.ShadowViolet),
            };
            rift.Wheels = new[] { NewWheel(rift.Mount, radius, -1f), NewWheel(rift.Mount, radius, 1f) };
            rift.Ground = Floor(rift.From, feet.y);
            rift.Trail = PrestigeFx.AddTrail(rift.Mount, 0.5f, 0.55f);
            Place(rift);
            rift.Trail.Clear();
            AddPoint(rift);
            _rifts.Add(rift);
            _last = 0;

            InkFx ink = InkFx.Instance;
            // Por delante de donde sale: pegado a los ojos taparía la calle.
            Vector3 mouth = rift.Ground + forward * 1.8f;
            ink.Splash(mouth + Vector3.up * 0.2f, Vector3.up + forward * 0.9f, 14, new Vector2(4f, 9f), new Vector2(0.03f, 0.09f), InkFx.Ink, 0.7f);
            ink.Smoke(mouth + Vector3.up * 0.2f, 3, 0.4f, new Vector2(0.35f, 0.7f), new Vector2(0.3f, 0.5f), forward * 3f + Vector3.up * 0.8f, InkFx.Hex(0x6A54B0));
            arsenal.Sounds.ScytheThrow();
            arsenal.Sounds.SmallBlast(4f);
            arsenal.Player.AddShake(0.3f + 0.4f * charge);
            Rumble.Pulse(0.4f + 0.4f * charge, 0.5f, 0.25f);
            CrowdCommands.Scare(feet, 14f);
        }

        public void Tick(Arsenal arsenal)
        {
            Guide(arsenal);
            for (int i = _rifts.Count - 1; i >= 0; i--)
            {
                if (!Run(arsenal, _rifts[i]))
                {
                    End(_rifts[i]);
                    _rifts.RemoveAt(i);
                }
            }
        }

        private bool Run(Arsenal arsenal, Rift rift)
        {
            rift.Age += Time.deltaTime;
            rift.Spin += 900f * Time.deltaTime;
            if (rift.Ended < 0f)
            {
                rift.Gone = Mathf.Min(rift.Length, rift.Gone + Speed * Time.deltaTime);
                rift.Ground = Floor(rift.From + rift.Forward * rift.Gone, rift.Ground.y);
                if (rift.Gone >= rift.Length || Vector3.Distance(rift.Points[rift.Points.Count - 1], rift.Ground) >= PointGap)
                {
                    AddPoint(rift);
                }

                Cut(arsenal, rift);
                Spit(rift);
                if (rift.Gone >= rift.Length)
                {
                    rift.Ended = 0f;
                    rift.Trail.Emitting = false;
                    InkFx.Instance.Splash(rift.Ground + Vector3.up * 0.2f, Vector3.up, 14, new Vector2(3f, 8f), new Vector2(0.05f, 0.13f), InkFx.Ink, 0.9f);
                    PrestigeFx.Wisps(rift.Ground + Vector3.up * rift.Radius, 8, rift.Radius * 0.6f, Vector3.up * 1.2f, 0.45f, 0.8f, 0.5f);
                }
            }
            else
            {
                rift.Ended += Time.deltaTime;
                if (rift.Ended < 0.12f)
                {
                    Cut(arsenal, rift); // Los últimos que quedaban por caer.
                }
            }

            Place(rift);
            float closing = Mathf.Clamp01((rift.Ended - StayTime) / CloseTime);
            rift.Crack.widthMultiplier = CrackWidth * (rift.Radius / FullRadius) * (1f - closing);
            return rift.Ended < StayTime + CloseTime;
        }

        /// <summary>Medio hundida en la calle: brota al salir y se hunde al acabar.</summary>
        private static void Place(Rift rift)
        {
            float up = Mathf.SmoothStep(0f, 1f, rift.Age / RiseTime);
            float down = rift.Ended >= 0f ? Mathf.Clamp01(rift.Ended / SinkTime) : 0f;
            float height = Mathf.Lerp(-1.1f, 0.42f, up) - 1.55f * down * down;
            Transform mount = rift.Mount;
            float sway = Mathf.Sin(rift.Age * 23f) * 3.5f;
            mount.SetPositionAndRotation(rift.Ground + Vector3.up * (height * rift.Radius), Quaternion.LookRotation(rift.Forward) * Quaternion.Euler(0f, 0f, sway));
            foreach (Transform wheel in rift.Wheels)
            {
                wheel.localRotation = Quaternion.Euler(rift.Spin, 0f, 0f);
            }

            mount.gameObject.SetActive(down < 1f);
        }

        private void Cut(Arsenal arsenal, Rift rift)
        {
            Vector3 front = rift.From + rift.Forward * rift.Gone;
            front.y = rift.Ground.y;
            Vector3 side = Vector3.Cross(Vector3.up, rift.Forward);
            float reach = Behind * 0.5f + rift.Radius;
            CrowdCommands.CollectNearestAgents(front - rift.Forward * (Behind * 0.5f), reach + rift.Half, _near);
            int cut = 0;
            foreach (CrowdCommands.NearAgent near in _near)
            {
                Vector3 to = (Vector3)near.Position - front;
                float along = Vector3.Dot(to, rift.Forward), across = Vector3.Dot(to, side);
                if (along > rift.Radius * 0.6f || along < -Mathf.Min(Behind, rift.Gone + 0.5f) || Mathf.Abs(across) > rift.Half)
                {
                    continue;
                }

                Vector3 point = (Vector3)near.Position + Vector3.up;
                if (CrowdCommands.KillWithHalve(near.Agent, point, (rift.Forward * 0.5f + Vector3.up * 0.7f + side * (Mathf.Sign(across) * 0.4f)) * Impulse, side))
                {
                    _last++;
                    BloodStains.Instance?.Spray(point, Vector3.up + side * Mathf.Sign(across), 1.8f);
                }

                if (++cut >= KillsPerFrame)
                {
                    break;
                }
            }

            if (cut > 0)
            {
                arsenal.Chainsaw.CutSound();
                arsenal.Chainsaw.Fed();
            }
        }

        /// <summary>Lo que escupe al correr: tinta hacia atrás y a los lados, y humo por encima de las cabezas.</summary>
        private static void Spit(Rift rift)
        {
            InkFx ink = InkFx.Instance;
            Vector3 side = Vector3.Cross(Vector3.up, rift.Forward) * (Random.value < 0.5f ? 1f : -1f);
            ink.Splash(rift.Ground + Vector3.up * 0.15f, (Vector3.up * 1.2f - rift.Forward * 0.5f + side * 0.6f).normalized, 3, new Vector2(5f, 10f), new Vector2(0.03f, 0.1f), InkFx.Ink, 0.45f);
            if (rift.Gone >= rift.NextPuff && rift.Gone > 2.5f)
            {
                rift.NextPuff = rift.Gone + 1.3f;
                Vector3 back = rift.Ground - rift.Forward * (rift.Radius * 0.7f);
                ink.Smoke(back + Vector3.up * 0.7f, 1, 0.25f, new Vector2(0.6f, 1.1f), new Vector2(0.45f, 0.8f), Vector3.up * 1.3f, InkFx.Hex(0x6A54B0));
                PrestigeFx.Wisps(back + Vector3.up * 1.5f, 2, 0.35f, Vector3.up * 1.1f - rift.Forward, 0.4f, 0.8f, 0.5f);
            }
        }

        // ------------------------------------------------------------ Mientras carga

        /// <summary>Una raya fina en el suelo dice por dónde se abrirá y hasta dónde llega ya.</summary>
        private void Guide(Arsenal arsenal)
        {
            if (Charge <= 0.02f)
            {
                if (_guide != null)
                {
                    _guide.enabled = false;
                }

                return;
            }

            if (_guide == null)
            {
                _guide = NewLine("Por dónde se abre", 0.2f, InkFx.ShadowViolet);
                _guide.positionCount = 14;
            }

            Vector3 feet = arsenal.Player.transform.position;
            Vector3 forward = Flat(arsenal);
            float length = LengthOf(arsenal, Charge);
            length = Mathf.Max(1.5f, Prestige.SolidDistance(feet + Vector3.up * 1.2f, forward, length, out _) - 0.4f);
            _guide.enabled = true;
            _guide.widthMultiplier = Mathf.Lerp(0.12f, 0.34f, Charge);
            _guide.textureScale = new Vector2(Mathf.Max(1f, length / 2.5f), 1f);
            float y = feet.y;
            for (int i = 0; i < _guide.positionCount; i++)
            {
                Vector3 at = Floor(feet + forward * Mathf.Lerp(1.3f, length, i / (_guide.positionCount - 1f)), y);
                y = at.y;
                _guide.SetPosition(i, at + Vector3.up * 0.05f);
            }

            if (Time.time >= _nextGuideWisp)
            {
                _nextGuideWisp = Time.time + 0.03f;
                // Por encima de las cabezas: entre la gente la raya no se ve.
                Vector3 at = feet + forward * Random.Range(2.5f, Mathf.Max(3f, length));
                PrestigeFx.Wisps(at + Vector3.up * Random.Range(1.7f, 2.1f), 1, 0.08f, Vector3.up * (0.8f + 1.4f * Charge), 0.34f, 0.7f, 0.6f);
            }
        }

        // ------------------------------------------------------------ Piezas

        private static Vector3 Flat(Arsenal arsenal)
        {
            Vector3 forward = Vector3.ProjectOnPlane(arsenal.View.Eye.forward, Vector3.up);
            return forward.sqrMagnitude > 1e-4f ? forward.normalized : arsenal.Player.transform.forward;
        }

        private static Vector3 Floor(Vector3 at, float y)
        {
            var above = new Vector3(at.x, y + 0.9f, at.z); // Bajo: por encima de bancos y jardineras no se sube.
            return Prestige.SolidDistance(above, Vector3.down, 6f, out RaycastHit floor) < 6f ? floor.point : new Vector3(at.x, y, at.z);
        }

        private static void AddPoint(Rift rift)
        {
            Vector3 side = Vector3.Cross(Vector3.up, rift.Forward);
            float jag = (rift.Points.Count % 2 == 0 ? 1f : -1f) * Random.Range(0.03f, 0.17f); // Se abre a dentelladas.
            rift.Points.Add(rift.Ground + side * jag);
            LineRenderer crack = rift.Crack;
            crack.positionCount = rift.Points.Count;
            crack.SetPosition(rift.Points.Count - 1, rift.Points[rift.Points.Count - 1] + Vector3.up * 0.05f);
            crack.textureScale = new Vector2(Mathf.Max(1f, rift.Gone / 3f), 1f);
        }

        private static void End(Rift rift)
        {
            rift.Trail?.Release();
            if (rift.Mount != null)
            {
                Object.Destroy(rift.Mount.gameObject);
            }

            if (rift.Crack != null)
            {
                Object.Destroy(rift.Crack.gameObject);
            }
        }

        private static LineRenderer NewLine(string name, float width, Color edge)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward); // Tumbada en el suelo.
            line.sharedMaterial = InkFx.Instance.StrokeMaterial;
            line.alignment = LineAlignment.TransformZ;
            line.textureMode = LineTextureMode.Stretch;
            line.numCornerVertices = 2;
            line.widthCurve = new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(0.12f, 1f), new Keyframe(0.85f, 0.9f), new Keyframe(1f, 0.15f));
            line.widthMultiplier = width;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.positionCount = 0;
            var block = new MaterialPropertyBlock();
            block.SetColor("_EdgeColor", edge);
            block.SetColor("_Tint", InkFx.Ink);
            line.SetPropertyBlock(block);
            return line;
        }

        private static Transform NewWheel(Transform mount, float radius, float side)
        {
            if (_steel == null)
            {
                _steel = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Sierra de tinta" };
                _steel.SetColor("_BaseColor", InkFx.Hex(0x2B2233));
                _steel.SetFloat("_Smoothness", 0.35f);
            }

            var axle = new GameObject("Eje").transform;
            axle.SetParent(mount, false);
            axle.localPosition = new Vector3(side * radius * 0.3f, 0f, 0f);
            axle.localRotation = Quaternion.Euler(0f, side * -30f, side * -24f); // Juntas por delante y por abajo, como la reja de un arado.
            var wheel = new GameObject("Disco").transform;
            wheel.SetParent(axle, false);
            wheel.localScale = Vector3.one * radius;
            wheel.gameObject.AddComponent<MeshFilter>().sharedMesh = _wheelMesh != null ? _wheelMesh : _wheelMesh = BuildWheel();
            var renderer = wheel.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = new[] { _steel, PrestigeFx.Bone };
            return wheel;
        }

        /// <summary>Disco facetado de radio 1 que gira sobre X: el cuerpo de tinta, y de hueso los dientes, el cubo y cinco ranuras.</summary>
        private static Mesh BuildWheel()
        {
            const int Teeth = 16;
            var vertices = new List<Vector3>();
            var ink = new List<int>();
            var bone = new List<int>();

            Vector3 At(float angle, float r, float x) => new Vector3(x, Mathf.Cos(angle) * r, Mathf.Sin(angle) * r);

            void Face(List<int> into, Vector3 a, Vector3 b, Vector3 c, Vector3 outward)
            {
                int v = vertices.Count;
                bool flip = Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0f;
                vertices.AddRange(flip ? new[] { a, c, b } : new[] { a, b, c });
                into.AddRange(new[] { v, v + 1, v + 2 });
            }

            void Quad(List<int> into, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward)
            {
                Face(into, a, b, c, outward);
                Face(into, a, c, d, outward);
            }

            float step = Mathf.PI * 2f / Teeth;
            for (int i = 0; i < Teeth; i++)
            {
                float a = i * step, b = a + step;
                foreach (float x in new[] { 1f, -1f })
                {
                    Vector3 out_ = Vector3.right * x;
                    Quad(ink, At(a, 0.24f, 0.075f * x), At(b, 0.24f, 0.075f * x), At(b, 0.82f, 0.045f * x), At(a, 0.82f, 0.045f * x), out_);
                    Face(bone, At(a, 0.24f, 0.09f * x), At(b, 0.24f, 0.09f * x), new Vector3(0.13f * x, 0f, 0f), out_); // El cubo.
                    // El diente, inclinado hacia donde corre.
                    Face(bone, At(a, 0.8f, 0.05f * x), At(a + step * 0.86f, 0.8f, 0.05f * x), At(a + step * 1.05f, 1.04f, 0f), out_);
                }

                Vector3 rim = At(a + step * 0.5f, 1f, 0f);
                Quad(ink, At(a, 0.82f, 0.045f), At(b, 0.82f, 0.045f), At(b, 0.82f, -0.045f), At(a, 0.82f, -0.045f), rim);
            }

            for (int i = 0; i < 5; i++)
            {
                float a = i * Mathf.PI * 2f / 5f;
                foreach (float x in new[] { 1f, -1f })
                {
                    Quad(bone, At(a, 0.36f, 0.082f * x), At(a + 0.09f, 0.37f, 0.082f * x), At(a + 0.3f, 0.7f, 0.062f * x), At(a + 0.24f, 0.7f, 0.062f * x), Vector3.right * x);
                }
            }

            var mesh = new Mesh { name = "Sierra que abre la calle", subMeshCount = 2 };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(ink, 0);
            mesh.SetTriangles(bone, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
