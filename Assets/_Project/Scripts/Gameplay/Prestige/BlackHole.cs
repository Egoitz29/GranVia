using GranVia.Crowd;
using UnityEngine;
using UnityEngine.Rendering;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La séptima trompeta (<see cref="PrestigeSkill.Trumpet"/>): el agujero negro que abre una de cada cuatro granadas. Arrastra a la
    /// gente (<see cref="CrowdVortexSystem"/>), la aprieta en una bola y revienta. Lo abre <see cref="GrenadeLauncher"/>.
    /// </summary>
    internal sealed class BlackHole : MonoBehaviour
    {
        private const float Height = 1.5f;
        private const float BlastRadius = 5.5f;
        private const float Impulse = 13f;
        private const float MinDistance = 8f;
        private const float BurstStep = 0.05f;

        private static Material _voidMaterial;
        private static Material _rimMaterial;

        private Arsenal _arsenal;
        private Vector3 _ground;
        private Transform _void;
        private Transform _rim;
        private Mesh _halo;
        private float _age;
        private float _angle;
        private float _nextRing;
        private float _nextWisp;
        private int _burst;

        /// <summary>Se cambia de habilidad: el que hubiera abierto se cierra sin reventar.</summary>
        public static void CloseAll()
        {
            foreach (BlackHole hole in FindObjectsByType<BlackHole>())
            {
                Destroy(hole.gameObject);
            }
        }

        public static void Open(Arsenal arsenal, Vector3 point)
        {
            // Pegado a la cara no se vería nada: si la granada da en alguien de al lado, se abre más allá.
            Vector3 eye = arsenal.View.Eye.position;
            Vector3 away = Vector3.ProjectOnPlane(point - eye, Vector3.up);
            if (away.magnitude < MinDistance)
            {
                Vector3 direction = away.sqrMagnitude > 0.04f ? away.normalized : Vector3.ProjectOnPlane(arsenal.View.Eye.forward, Vector3.up).normalized;
                float free = Prestige.SolidDistance(eye, direction, MinDistance + 0.8f, out _) - 0.8f;
                if (free > away.magnitude)
                {
                    point = eye + direction * Mathf.Min(free, MinDistance);
                }
            }

            Vector3 ground = point;
            float drop = Prestige.SolidDistance(point + Vector3.up * 0.4f, Vector3.down, 12f, out RaycastHit hit);
            if (drop < 12f)
            {
                ground = hit.point;
            }

            var hole = new GameObject("La séptima trompeta").AddComponent<BlackHole>();
            hole._arsenal = arsenal;
            hole._ground = ground;
            hole.transform.position = ground + Vector3.up * Height;
            hole.Build();
            arsenal.Sounds.Explode(Vector3.Distance(arsenal.View.Eye.position, ground), 0.5f);
        }

        private void Build()
        {
            if (_voidMaterial == null)
            {
                _voidMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "Agujero" };
                _voidMaterial.SetColor("_BaseColor", new Color(0.008f, 0.004f, 0.014f));
                _rimMaterial = InkFx.Additive("Agujero: borde", InkFx.Glow, 2.4f, true);
            }

            _void = Piece("Bola", Resources.GetBuiltinResource<Mesh>("Sphere.fbx"), _voidMaterial);
            _halo = Instantiate(Resources.GetBuiltinResource<Mesh>("Quad.fbx"));
            var violet = new Color[_halo.vertexCount];
            System.Array.Fill(violet, InkFx.ShadowViolet);
            _halo.colors = violet;
            _rim = Piece("Borde", _halo, _rimMaterial);
            _void.localScale = _rim.localScale = Vector3.one * 0.01f;
        }

        /// <summary>Sin CreatePrimitive: su colisionador, aunque se borre al momento, llega a la física con el jugador encima.</summary>
        private Transform Piece(string label, Mesh mesh, Material material)
        {
            var piece = new GameObject(label);
            piece.transform.SetParent(transform, false);
            piece.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = piece.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return piece.transform;
        }

        private void OnDestroy() => Destroy(_halo);

        private void Update()
        {
            if (_arsenal == null || _arsenal.View == null)
            {
                Destroy(gameObject);
                return;
            }

            float life = Mathf.Max(0.3f, Prestige.Values.TrumpetTime);
            _age += Time.deltaTime;
            float t = _age / life;
            if (t >= 1f)
            {
                // De dentro afuera, en tres golpes: matar a cientos en el mismo fotograma daba un tirón.
                if (_age >= life + _burst * BurstStep)
                {
                    if (++_burst <= 2)
                    {
                        CrowdCommands.KillInBlast(_ground, BlastRadius * 0.22f * _burst, Impulse, Impulse * 0.5f);
                    }
                    else
                    {
                        Burst();
                    }
                }

                return;
            }

            CrowdVortexSystem.Request(_ground, Prestige.Values.TrumpetRadius, Mathf.Lerp(6f, 17f, t), Mathf.Lerp(0.2f, 1.3f, t));

            // Se abre de golpe, late y al final se encoge antes de reventar.
            float size = 2f * Mathf.SmoothStep(0f, 1f, t / 0.16f) * (t > 0.86f ? Mathf.Lerp(1f, 0.25f, (t - 0.86f) / 0.14f) : 1f) * (1f + 0.05f * Mathf.Sin(_age * 34f));
            _void.localScale = Vector3.one * Mathf.Max(0.01f, size);
            _rim.localScale = Vector3.one * Mathf.Max(0.01f, size * 2.3f);
            _rim.rotation = _arsenal.View.Eye.rotation;

            _angle += Time.deltaTime * Mathf.Lerp(4f, 12f, t);
            if (InkFx.Instance != null)
            {
                // Hilos finos que entran en espiral: con humo grande no se veía el agujero.
                for (int arm = 0; arm < 3 && _age >= _nextWisp; arm++)
                {
                    float a = _angle + arm * 2.094f;
                    float r = Mathf.Lerp(Prestige.Values.TrumpetRadius * 0.6f, 1.2f, Mathf.Repeat(_age * 1.9f + arm * 0.33f, 1f));
                    var out_ = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    InkFx.Instance.Smoke(_ground + out_ * r + Vector3.up * 0.5f, 1, 0.25f, new Vector2(0.12f, 0.3f), new Vector2(0.25f, 0.4f),
                        -out_ * 5f, arm == 0 ? InkFx.Hex(0x2A2236) : InkFx.Hex(0x6A5A86));
                }

                _nextWisp = _age >= _nextWisp ? _age + 0.025f : _nextWisp;
                if (_age >= _nextRing)
                {
                    _nextRing = _age + 0.45f;
                    InkFx.Instance.Enso(_ground, Prestige.Values.TrumpetRadius * 0.8f, 2f, 0.5f, InkFx.ShadowViolet, 0.4f, 0.02f, 0.15f);
                }
            }

            _arsenal.Player.HoldShake(0.15f * t);
        }

        private void Burst()
        {
            _arsenal.Blast(_ground, BlastRadius, Impulse);
            _arsenal.Launcher.Scatter(_ground);
            Lab.LabBolt.Hit(transform.position, 3f);
            Destroy(gameObject);
        }
    }
}
