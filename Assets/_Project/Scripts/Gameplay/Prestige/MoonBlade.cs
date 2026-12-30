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

    /// <summary>El tajo grande, dibujado en la calle: una media luna que barre de derecha a izquierda y se apaga.</summary>
    internal sealed class MoonArc : MonoBehaviour
    {
        private const int Segments = 64;
        private const float SweepTime = 0.13f;
        private const float FadeTime = 0.28f;

        private static Material _inkMaterial;
        private static Material _glowMaterial;

        private Mesh _mesh;
        private Color[] _colors;
        private float _age;

        public static void Spawn(Vector3 feet, Vector3 forward, float length, float halfAngle)
        {
            if (_glowMaterial == null)
            {
                _inkMaterial = InkFx.Painted("Luna: tinta", InkFx.Stroke);
                _glowMaterial = InkFx.Additive("Luna: filo", InkFx.Glow, 1.6f, true);
            }

            var arc = new GameObject("Luna llena").AddComponent<MoonArc>();
            arc.transform.SetPositionAndRotation(feet, Quaternion.LookRotation(forward));
            arc.Build(length, halfAngle);
        }

        private void Build(float length, float halfAngle)
        {
            var vertices = new Vector3[(Segments + 1) * 2];
            var uvs = new Vector2[vertices.Length];
            var triangles = new int[Segments * 6];
            _colors = new Color[vertices.Length];
            for (int i = 0; i <= Segments; i++)
            {
                float t = i / (float)Segments;
                float angle = Mathf.Lerp(halfAngle, -halfAngle, t) * Mathf.Deg2Rad;
                var out_ = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                float belly = Mathf.Sin(t * Mathf.PI); // Una luna: gruesa en medio y en punta por los lados.
                float thick = length * Mathf.Lerp(0.06f, 0.3f, belly);
                vertices[2 * i] = out_ * (length - thick) + Vector3.up * 0.95f;
                vertices[2 * i + 1] = out_ * length + Vector3.up * 1.35f;
                uvs[2 * i] = new Vector2(t * 2f, 0.02f);
                uvs[2 * i + 1] = new Vector2(t * 2f, 0.98f);
                if (i < Segments)
                {
                    int v = 2 * i, k = 6 * i;
                    (triangles[k], triangles[k + 1], triangles[k + 2]) = (v, v + 1, v + 2);
                    (triangles[k + 3], triangles[k + 4], triangles[k + 5]) = (v + 1, v + 3, v + 2);
                }
            }

            _mesh = new Mesh { name = "Luna", vertices = vertices, uv = uvs, triangles = triangles };
            _mesh.RecalculateBounds();
            Paint();
            Layer("Tinta", _inkMaterial);
            Layer("Filo", _glowMaterial);
        }

        private void Layer(string label, Material material)
        {
            var child = new GameObject(label);
            child.transform.SetParent(transform, false);
            child.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var renderer = child.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private void Paint()
        {
            float front = _age / SweepTime;
            float fade = Mathf.Clamp01(1f - (_age - SweepTime) / FadeTime);
            for (int i = 0; i <= Segments; i++)
            {
                float t = i / (float)Segments;
                float alpha = t <= front ? fade * Mathf.Lerp(0.35f, 1f, Mathf.Clamp01(1f - (front - t))) : 0f;
                Color color = InkFx.WithAlpha(InkFx.ShadowViolet, alpha);
                _colors[2 * i] = InkFx.WithAlpha(color, alpha * 0.4f);
                _colors[2 * i + 1] = color;
            }

            _mesh.colors = _colors;
        }

        private void Update()
        {
            _age += Time.deltaTime;
            if (_age >= SweepTime + FadeTime)
            {
                Destroy(gameObject);
                return;
            }

            Paint();
        }

        private void OnDestroy() => Destroy(_mesh);
    }
}
