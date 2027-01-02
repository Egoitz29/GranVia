using System;
using System.Collections.Generic;
using GranVia.Gameplay.Upgrades;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Según se desbloquean habilidades del árbol, las puntas de los dedos de la Muerte se vuelven como los del báculo de prestigio
    /// (Tools/Blender/create_arsenal_prestigio.py, baculo): la brasa violeta en el nudillo, un casquillo de acero con filos de latón y una
    /// uña de acero con su hilo de luz. Una garra por dedo, de la primera habilidad a casi todo el árbol (<see cref="Earned"/>).
    ///
    /// Van encima de la última falange, en la mano suelta (<see cref="DeathArmView"/>) y en las de todas las armas (<see cref="WeaponView"/>):
    /// salen del mismo esqueleto (Tools/Blender/create_death_arm.py), así que vale la misma malla por dedo. Las ganadas en el árbol brotan al
    /// cerrarlo, una detrás de otra; las de una partida cargada ya están puestas.
    /// </summary>
    internal sealed class FingerClaws
    {
        private const int Fingers = 10;
        private const float GrowTime = 0.5f;
        private const float GrowGap = 0.18f; // Entre una y la siguiente.
        private const float Thick = 1.8f; // Lo que engorda los huesos create_hands_toon.py.
        private const float FlashFade = 2.2f;

        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly Color GlowRest = new Color(0.17f, 0.07f, 0.62f); // Como las brasas de PrestigeDress.
        private static readonly Color GlowFull = new Color(0.62f, 0.36f, 1.7f);

        /// <summary>La última falange de un dedo en create_death_arm.py (FINGERS y THUMB), en metros y en los ejes de Blender.</summary>
        private readonly struct Tip
        {
            public readonly string Bone;
            public readonly Vector3 Head; // Donde nace, con la mano abierta.
            public readonly Vector3 Way;
            public readonly float Before; // Lo que mide la falange anterior.
            public readonly float Length;
            public readonly float Base; // Radio en el nudillo.
            public readonly float End; // Radio cerca de la punta.

            public Tip(string bone, Vector3 knuckle, Vector3 way, float reach, float before, float length, float radius, float atBase, float atEnd)
            {
                Bone = bone;
                Way = way.normalized;
                Head = knuckle + Way * reach;
                Before = before;
                Length = length;
                Base = radius * atBase * Thick;
                End = radius * atEnd * Thick;
            }
        }

        private static readonly Tip[] Tips =
        {
            new Tip("Index3", new Vector3(-0.027f, 0.372f, 0.006f), new Vector3(-0.08f, 1f, 0f), 0.084f, 0.034f, 0.028f, 0.0068f, 0.70f, 0.60f),
            new Tip("Middle3", new Vector3(-0.008f, 0.378f, 0.008f), new Vector3(0f, 1f, 0f), 0.092f, 0.037f, 0.029f, 0.0070f, 0.70f, 0.60f),
            new Tip("Ring3", new Vector3(0.011f, 0.372f, 0.006f), new Vector3(0.07f, 1f, -0.02f), 0.084f, 0.034f, 0.027f, 0.0064f, 0.70f, 0.60f),
            new Tip("Pinky3", new Vector3(0.028f, 0.360f, 0f), new Vector3(0.16f, 1f, -0.05f), 0.064f, 0.026f, 0.022f, 0.0056f, 0.70f, 0.60f),
            new Tip("Thumb2", new Vector3(-0.045f, 0.325f, -0.012f), new Vector3(-0.62f, 0.78f, -0.10f), 0.040f, 0.040f, 0.032f, 0.0074f, 0.84f, 0.74f),
        };

        /// <summary>En qué orden salen: dedo de <see cref="Tips"/>, y 5 más si es de la izquierda. Empieza por el que toca.</summary>
        private static readonly int[] Order = { 0, 1, 5, 4, 6, 2, 9, 3, 7, 8 };

        private readonly List<Transform>[] _claws = new List<Transform>[Fingers];
        private readonly Mesh[] _meshes = new Mesh[Tips.Length];
        private readonly float[] _grown = new float[Fingers]; // Por orden de salida: 0 no está, 1 entera.
        private readonly Material _steel = WeaponSurface.Create("DarkSteel");
        private readonly Material _steelWorn = WeaponSurface.Create("DarkSteelWorn");
        private readonly Material _brass = WeaponSurface.Create("Brass");
        private readonly Material _glow = WeaponSurface.Create("VioletGlow");
        private UpgradeSystem _upgrades;
        private int _earned;
        private float _wait;
        private float _flash;

        public FingerClaws()
        {
            for (int i = 0; i < Fingers; i++)
            {
                _claws[i] = new List<Transform>();
            }
        }

        /// <summary>Lo que la uña del índice alarga el dedo que toca, en metros del modelo.</summary>
        public float TouchReach => 0.0105f * Mathf.Clamp01(_grown[0]);

        /// <summary>Cuántas garras tocan con <paramref name="unlocked"/> habilidades de <paramref name="total"/>: una con la primera, las diez cuando falta muy poco.</summary>
        internal static int Earned(int unlocked, int total) =>
            unlocked <= 0 || total <= 0 ? 0 : Mathf.Clamp(Mathf.CeilToInt((float)unlocked * Fingers / total), 1, Fingers);

        /// <summary>Pone las garras (encogidas hasta que se ganen) en todas las manos que cuelguen de <paramref name="root"/>.</summary>
        /// <param name="skinned">La mano suelta, que es una sola malla: cuelgan de los huesos. En las armas, de la pieza de cada falange.</param>
        public void Hang(Transform root, bool skinned)
        {
            if (!WeaponSurface.LowPoly)
            {
                return; // Están medidas para la mano low poly.
            }

            foreach (Transform piece in root.GetComponentsInChildren<Transform>(true))
            {
                int tip = Array.FindIndex(Tips, t => piece.name == t.Bone || piece.name.EndsWith("_" + t.Bone, StringComparison.Ordinal));
                if (tip < 0)
                {
                    continue;
                }

                MeshFilter filter = null;
                if (!skinned && !piece.TryGetComponent(out filter))
                {
                    continue; // El hueso de la pistola animada: la garra va en la falange que cuelga de él.
                }

                int finger = tip + (piece.name.Contains("_HandL") ? Tips.Length : 0);
                _claws[Array.IndexOf(Order, finger)].Add(Make(piece, tip, skinned ? default : filter.sharedMesh.bounds));
            }

            for (int i = 0; i < Fingers; i++)
            {
                Show(i);
            }
        }

        private Transform Make(Transform host, int index, Bounds bounds)
        {
            Tip tip = Tips[index];
            var claw = new GameObject("Garra") { layer = host.gameObject.layer };
            Transform place = claw.transform;
            if (bounds.size == Vector3.zero)
            {
                // La mano suelta: el hueso. Por si no viene en metros, se mide con la falange anterior.
                Transform spot = new GameObject("Uña").transform;
                spot.SetParent(host, false);
                spot.localScale = Vector3.one * (host.localPosition.magnitude / tip.Before);
                place.SetParent(spot, false);
            }
            else if (bounds.min.y > 0.1f)
            {
                // La pistola animada: sus falanges vienen en el espacio de la mano abierta (en Unity, la x de Blender al revés).
                Transform spot = new GameObject("Uña").transform;
                spot.SetParent(host, false);
                spot.SetLocalPositionAndRotation(new Vector3(-tip.Head.x, tip.Head.y, tip.Head.z),
                    Quaternion.FromToRotation(Vector3.up, new Vector3(-tip.Way.x, tip.Way.y, tip.Way.z)));
                place.SetParent(spot, false);
            }
            else
            {
                place.SetParent(host, false); // Las demás: nace en el nudillo y va por su eje y, con el dorso en +z.
            }

            if (_meshes[index] == null)
            {
                _meshes[index] = Build(tip);
            }

            claw.AddComponent<MeshFilter>().sharedMesh = _meshes[index];
            var renderer = claw.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = new[] { _steel, _steelWorn, _brass, _glow };
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            ArmsPass.KeepInSight(renderer);
            return place;
        }

        /// <summary>Cada fotograma que se ven las manos. <paramref name="raised"/>: ya han vuelto a subir tras cerrar el árbol.</summary>
        public void Step(float deltaTime, bool raised)
        {
            if (_upgrades != UpgradeSystem.Instance)
            {
                Forget();
                _upgrades = UpgradeSystem.Instance;
                if (_upgrades != null)
                {
                    _upgrades.Changed += OnChanged;
                    Count();
                    Settle();
                }
            }

            _wait -= deltaTime;
            for (int i = 0; i < _earned && raised; i++)
            {
                if (_grown[i] >= 1f)
                {
                    continue;
                }

                if (_grown[i] <= 0f)
                {
                    if (_wait > 0f)
                    {
                        break;
                    }

                    _wait = GrowGap;
                    _flash = 1f;
                }

                _grown[i] = Mathf.Min(1f, _grown[i] + deltaTime / GrowTime);
                Show(i);
            }

            _flash *= Mathf.Exp(-FlashFade * deltaTime);
            if (_earned > 0)
            {
                float breath = 1f + 0.22f * Mathf.Sin(Time.time * 2.6f);
                _glow.SetColor(EmissionColorId, Color.Lerp(GlowRest * breath, GlowFull, _flash));
            }
        }

        public void Dispose()
        {
            Forget();
            foreach (Mesh mesh in _meshes)
            {
                Object.Destroy(mesh);
            }

            Object.Destroy(_steel);
            Object.Destroy(_steelWorn);
            Object.Destroy(_brass);
            Object.Destroy(_glow);
        }

        private void Forget()
        {
            if (_upgrades is object)
            {
                _upgrades.Changed -= OnChanged;
                _upgrades = null;
            }
        }

        private void OnChanged()
        {
            int before = _earned;
            Count();
            bool bought = UpgradeTreeMenu.Instance != null && UpgradeTreeMenu.Instance.IsOpen;
            if (!bought || _earned < before)
            {
                Settle(); // Partida cargada o empezada de nuevo: sin gesto.
            }
        }

        /// <summary>Cuentan las habilidades del árbol, no sus niveles; las de prestigio van en su pestaña.</summary>
        private void Count()
        {
            int unlocked = 0, total = 0;
            if (_upgrades.Catalog != null)
            {
                foreach (UpgradeDefinition upgrade in _upgrades.Catalog.Upgrades)
                {
                    if (upgrade != null && !Prestige.IsSkill(upgrade))
                    {
                        total++;
                        unlocked += _upgrades.GetLevel(upgrade) > 0 ? 1 : 0;
                    }
                }
            }

            _earned = Earned(unlocked, total);
        }

        private void Settle()
        {
            for (int i = 0; i < Fingers; i++)
            {
                _grown[i] = i < _earned ? 1f : 0f;
                Show(i);
            }
        }

        private void Show(int finger)
        {
            float size = WeaponRig.BackOut(_grown[finger], 2.2f);
            foreach (Transform claw in _claws[finger])
            {
                claw.gameObject.SetActive(_grown[finger] > 0f);
                claw.localScale = Vector3.one * Mathf.Max(size, 0.01f);
            }
        }

        // ------------------------------------------------------------ La malla

        /// <summary>La garra de una falange: nace en el origen, va por +y y tiene el dorso en +z, como el hueso que tapa.</summary>
        private static Mesh Build(Tip tip)
        {
            float l = tip.Length, a = tip.Base, b = tip.End;
            var shape = new Shape();

            // La brasa del nudillo, el casquillo y sus dos filos.
            shape.Tube(3, 8, (0.22f * a, 0f, 0.88f * a), (0.30f * a, 0f, 0.99f * a), (0.62f * a, 0f, 0.92f * a), (0.70f * a, 0f, 0.76f * a));
            shape.Tube(1, 8, (0.37f * l, 0f, 0.80f * b), (0.39f * l, 0f, 0.95f * b), (0.63f * l, 0f, 0.97f * b), (0.65f * l, 0f, 0.80f * b));
            foreach (float at in new[] { 0.37f, 0.58f })
            {
                shape.Tube(2, 8, (at * l, 0f, 0.90f * b), ((at + 0.015f) * l, 0f, 1.06f * b), ((at + 0.065f) * l, 0f, 1.06f * b), ((at + 0.08f) * l, 0f, 0.90f * b));
            }

            // La uña: tapa la punta del hueso, se afila y se curva hacia la palma. Por el lomo, el hilo de luz.
            shape.Tube(0, 6, (0.60f * l, 0f, 0.88f * b), (0.80f * l, 0.03f * b, 0.96f * b), (1.06f * l, 0.05f * b, 0.76f * b), (1.30f * l, -0.06f * b, 0.44f * b), (1.58f * l, -0.50f * b, 0.02f * b));
            shape.Tube(3, 4, (0.74f * l, 0.93f * b, 0.05f * b), (0.86f * l, 0.96f * b, 0.15f * b), (1.06f * l, 0.79f * b, 0.13f * b), (1.34f * l, 0.30f * b, 0.03f * b));
            return shape.ToMesh("Garra " + tip.Bone);
        }

        /// <summary>Tubos de caras planas, cada uno con su material.</summary>
        private sealed class Shape
        {
            private readonly List<Vector3> _vertices = new List<Vector3>();
            private readonly List<Vector3> _normals = new List<Vector3>();
            private readonly List<int>[] _triangles = { new List<int>(), new List<int>(), new List<int>(), new List<int>() };

            /// <param name="rings">De atrás adelante: avance (y), altura del centro (z) y radio.</param>
            public void Tube(int material, int sides, params (float Along, float Up, float Radius)[] rings)
            {
                Vector3 Point(int ring, int side)
                {
                    float angle = 2f * Mathf.PI * (side + 0.5f) / sides;
                    (float along, float up, float radius) = rings[ring];
                    return new Vector3(Mathf.Cos(angle) * radius, along, up + Mathf.Sin(angle) * radius);
                }

                int last = rings.Length - 1;
                var start = new Vector3(0f, rings[0].Along, rings[0].Up);
                var end = new Vector3(0f, rings[last].Along, rings[last].Up);
                for (int s = 0; s < sides; s++)
                {
                    Face(material, start, Point(0, s), Point(0, s + 1));
                    Face(material, end, Point(last, s + 1), Point(last, s));
                    for (int r = 0; r < last; r++)
                    {
                        Vector3 corner = Point(r, s), across = Point(r + 1, s + 1);
                        Face(material, corner, Point(r + 1, s), across);
                        Face(material, corner, across, Point(r, s + 1));
                    }
                }
            }

            private void Face(int material, Vector3 a, Vector3 b, Vector3 c)
            {
                // A escala de milímetros, Vector3.normalized daría cero.
                Vector3 normal = Vector3.Cross((b - a) * 1000f, (c - a) * 1000f).normalized;
                foreach (Vector3 point in new[] { a, b, c })
                {
                    _triangles[material].Add(_vertices.Count);
                    _vertices.Add(point);
                    _normals.Add(normal);
                }
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(_vertices);
                mesh.SetNormals(_normals);
                var tint = new Color[_vertices.Count]; // Lo que lee WeaponSurface.shader: sin desgaste y despejado.
                Array.Fill(tint, new Color(0f, 1f, 0f, 1f));
                mesh.SetColors(tint);
                mesh.subMeshCount = _triangles.Length;
                for (int i = 0; i < _triangles.Length; i++)
                {
                    mesh.SetTriangles(_triangles[i], i);
                }

                mesh.UploadMeshData(true);
                return mesh;
            }
        }
    }
}
