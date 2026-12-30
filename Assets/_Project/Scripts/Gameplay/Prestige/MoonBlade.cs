using UnityEngine;
using UnityEngine.Rendering;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Luna llena (<see cref="PrestigeSkill.FullMoon"/>): la hoja de la guadaña crece con cada muerto y, al máximo, el tajo da la vuelta
    /// entera. Aquí va cuánto ha crecido; el tajo lo da <see cref="ScytheAttack"/>.
    /// </summary>
    internal sealed class MoonBlade
    {
        private float _lastKill;

        /// <summary>0 como siempre, 1 luna llena. Sin la habilidad, 0.</summary>
        public static float Share => PrestigeRunner.Instance != null && Prestige.Has(PrestigeSkill.FullMoon) ? PrestigeRunner.Instance.Moon._share : 0f;

        /// <summary>Los que caen como mucho de un tajo.</summary>
        public const int MaxVictims = 120;

        private float _share;

        public float Length { get; set; }

        public string Status => $"Hoja: {Length:0.0} m{(_share >= 1f ? " · luna llena" : string.Empty)}";

        public void Drop() => _share = 0f;

        public void Killed(int kills)
        {
            if (Prestige.Has(PrestigeSkill.FullMoon) && Arsenal.Instance != null && Arsenal.Instance.Current == WeaponId.Scythe)
            {
                _share = Mathf.Clamp01(_share + kills / Mathf.Max(1f, Prestige.Values.MoonKills));
                _lastKill = Time.time;
            }
        }

        public void Tick(Arsenal arsenal)
        {
            if (Time.time - _lastKill > Prestige.Values.MoonWait)
            {
                _share = Mathf.MoveTowards(_share, 0f, Time.deltaTime / Mathf.Max(0.1f, Prestige.Values.MoonShrink));
            }

            if (Prestige.Has(PrestigeSkill.FullMoon) && ScytheAttack.Instance != null)
            {
                Length = ScytheAttack.Instance.SweepLength;
            }
        }
    }

    /// <summary>
    /// El tajo grande, dibujado en la calle: una pincelada de tinta en media luna, con el borde morado, que barre de derecha a izquierda y
    /// se seca desde las cerdas; por el filo, una línea de luz fina, y detrás salta tinta y queda humo.
    /// </summary>
    internal sealed class MoonArc : MonoBehaviour
    {
        private const int Segments = 72;
        private const float SweepTime = 0.13f;
        private const float DryTime = 0.36f;

        private static Material _inkMaterial;

        private Mesh _ink;
        private Mesh _edge;
        private Color[] _inkColors;
        private Color[] _edgeColors;
        private float _age;
        private float _length;
        private float _halfAngle;
        private int _shed; // Hasta dónde ha soltado ya humo y gotas.

        public static void Spawn(Vector3 feet, Vector3 forward, float length, float halfAngle)
        {
            if (_inkMaterial == null)
            {
                _inkMaterial = InkFx.Painted("Luna: tinta", InkFx.Stroke);
                _inkMaterial.SetFloat("_Edge", 1f);
                _inkMaterial.SetColor("_EdgeColor", InkFx.Hex(0x8A55FF));
                _inkMaterial.SetFloat("_EdgeWidth", 0.1f);
                _inkMaterial.SetFloat("_EdgeGlow", 1.1f);
            }

            var arc = new GameObject("Luna llena").AddComponent<MoonArc>();
            arc.transform.SetPositionAndRotation(feet, Quaternion.LookRotation(forward));
            arc._length = length;
            arc._halfAngle = halfAngle;
            arc._ink = arc.Strip("Tinta", _inkMaterial, 0.04f, 0.17f, true, out arc._inkColors);
            arc._edge = arc.Strip("Filo", PrestigeFx.Edge, 0.003f, 0.011f, false, out arc._edgeColors);
            arc.Paint();
        }

        private Vector3 Out(float t)
        {
            float angle = Mathf.Lerp(_halfAngle, -_halfAngle, t) * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
        }

        private Mesh Strip(string label, Material material, float thin, float thick, bool brush, out Color[] colors)
        {
            var vertices = new Vector3[(Segments + 1) * 2];
            var uvs = new Vector2[vertices.Length];
            var triangles = new int[Segments * 6];
            colors = new Color[vertices.Length];
            float repeats = Mathf.Max(1f, 2f * _halfAngle * Mathf.Deg2Rad * _length / 3f);
            for (int i = 0; i <= Segments; i++)
            {
                float t = i / (float)Segments;
                Vector3 out_ = Out(t);
                float wide = _length * Mathf.Lerp(thin, thick, Mathf.Pow(Mathf.Max(0f, Mathf.Sin(t * Mathf.PI)), 0.7f)); // Gruesa en medio y en punta por los lados.
                float wave = 0.05f * Mathf.Sin(t * 11f);
                float outer = _length + (brush ? 0f : wide * 0.3f);
                vertices[2 * i] = out_ * (outer - wide) + Vector3.up * (0.86f + wave);
                vertices[2 * i + 1] = out_ * outer + Vector3.up * (1.0f + wave);
                uvs[2 * i] = brush ? new Vector2(t * repeats, 0.02f) : new Vector2(0.5f, 0f);
                uvs[2 * i + 1] = brush ? new Vector2(t * repeats, 0.98f) : new Vector2(0.5f, 1f);
                if (i < Segments)
                {
                    int v = 2 * i, k = 6 * i;
                    (triangles[k], triangles[k + 1], triangles[k + 2]) = (v, v + 1, v + 2);
                    (triangles[k + 3], triangles[k + 4], triangles[k + 5]) = (v + 1, v + 3, v + 2);
                }
            }

            var mesh = new Mesh { name = label, vertices = vertices, uv = uvs, triangles = triangles };
            mesh.RecalculateBounds();
            var child = new GameObject(label);
            child.transform.SetParent(transform, false);
            child.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = child.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return mesh;
        }

        private void Paint()
        {
            float front = _age / SweepTime;
            for (int i = 0; i <= Segments; i++)
            {
                // Cada trozo se seca a su hora: primero por donde empezó el tajo.
                float t = i / (float)Segments;
                float dry = Mathf.Clamp01((_age - SweepTime * t - 0.07f) / DryTime);
                float ink = t <= front ? 1f - dry : 0f;
                float light = t <= front ? Mathf.Pow(1f - Mathf.Clamp01(dry * 1.8f), 2f) * Mathf.Sin(Mathf.Clamp01(t * 0.96f + 0.02f) * Mathf.PI) : 0f;
                _inkColors[2 * i] = InkFx.WithAlpha(InkFx.Ink, ink * 0.5f); // Por dentro se abren las cerdas.
                _inkColors[2 * i + 1] = InkFx.WithAlpha(InkFx.Ink, ink * 0.85f);
                _edgeColors[2 * i] = _edgeColors[2 * i + 1] = InkFx.WithAlpha(InkFx.ShadowViolet, light * 0.7f);
            }

            _ink.colors = _inkColors;
            _edge.colors = _edgeColors;
            for (int reached = Mathf.Min(Segments, Mathf.FloorToInt(front * Segments)); _shed < reached; _shed += 4)
            {
                Vector3 out_ = transform.rotation * Out(_shed / (float)Segments);
                Vector3 along = Vector3.Cross(out_, Vector3.up);
                Vector3 at = transform.position + out_ * (_length * Random.Range(0.8f, 0.98f)) + Vector3.up * 1.1f;
                InkFx.Instance.Splash(at, along + out_ * 0.4f, 1, new Vector2(3f, 7f), new Vector2(0.03f, 0.08f), InkFx.Ink, 0.4f);
                PrestigeFx.Wisps(at, 1, 0.1f, along * 2f + out_ * 0.5f, 0.26f, 0.7f, 0.4f);
            }
        }

        private void Update()
        {
            _age += Time.deltaTime;
            if (_age >= SweepTime + DryTime + 0.08f)
            {
                Destroy(gameObject);
                return;
            }

            Paint();
        }

        private void OnDestroy()
        {
            Destroy(_ink);
            Destroy(_edge);
        }
    }
}
