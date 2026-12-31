using System.Collections.Generic;
using GranVia.Crowd;
using UnityEngine;
using UnityEngine.Rendering;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La séptima trompeta (<see cref="PrestigeSkill.Trumpet"/>): el agujero negro que abre una de cada cuatro granadas. Arrastra a la
    /// gente (<see cref="CrowdVortexSystem"/>), se traga a los que llegan al centro (<see cref="CrowdCommands.Swallow"/>) y revienta con los
    /// que quedan. Las granadas que caen cerca también se las traga, y lo agrandan (<see cref="Feed"/>). Lo abre <see cref="GrenadeLauncher"/>.
    /// </summary>
    internal sealed class BlackHole : MonoBehaviour
    {
        private const float Height = 2f;
        private const float BlastRadius = 5.5f;
        private const float MinDistance = 8f;
        private const float BurstStep = 0.05f;

        /// <summary>
        /// Los que se traga por fotograma y desde dónde. Antes morían todos al reventar, unos 175 de golpe y con su muñeco cada uno,
        /// chocando amontonados: el juego se iba a 130-160 ms.
        /// </summary>
        private const int SwallowPerFrame = 6;
        private const float SwallowReach = 1.9f;
        private const float LastSwallowReach = 3f; // Justo antes de reventar.

        private const int MostFed = 5;
        private const float FedBlast = 0.6f; // Metros más de reventón por granada.
        private const float FedTime = 0.2f;
        private const int Motes = 5;
        private const float MoteTime = 0.55f;

        private static Material _voidMaterial;
        private static Material _rimMaterial;
        private static Material _crownMaterial;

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
        private int _fed;
        private float _gulp; // El respingo que da al tragar.
        private readonly Transform[] _rings = new Transform[2];
        private Transform _crown; // El contorno violeta: una bola algo mayor de la que solo se ve el revés.
        private readonly Transform[] _motes = new Transform[Motes];
        private readonly SmokeTrail[] _trails = new SmokeTrail[Motes];
        private readonly float[] _moteAge = new float[Motes];
        private readonly float[] _moteTurn = new float[Motes];
        private readonly List<CrowdCommands.NearAgent> _near = new List<CrowdCommands.NearAgent>();

        /// <summary>El que está abierto, si hay (el último).</summary>
        public static BlackHole Current { get; private set; }

        public int Swallowed { get; private set; }

        private float BlastNow => BlastRadius + FedBlast * _fed;

        private float Life => Mathf.Max(0.3f, Prestige.Values.TrumpetTime) + FedTime * _fed;

        /// <summary>Una granada ha caído ahí: si el agujero la pilla cerca, se la traga y crece.</summary>
        public static bool Feed(Vector3 point)
        {
            BlackHole hole = Current;
            if (hole == null || hole._age >= hole.Life || hole._fed >= MostFed
                || Vector3.ProjectOnPlane(point - hole._ground, Vector3.up).magnitude > Prestige.Values.TrumpetRadius * 0.7f)
            {
                return false;
            }

            hole._fed++;
            hole._gulp = 1f;
            InkRush.Shot(point, hole.transform.position);
            PrestigeFx.Wisps(point, 5, 0.4f, (hole.transform.position - point) * 2f, 0.35f, 0.4f, 0.6f);
            hole._arsenal.Sounds.PlagueShot();
            return true;
        }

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
            Current = hole;
            arsenal.Sounds.Explode(Vector3.Distance(arsenal.View.Eye.position, ground), 0.5f);
        }

        private void Build()
        {
            if (_voidMaterial == null)
            {
                _voidMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "Agujero" };
                _voidMaterial.SetColor("_BaseColor", new Color(0.008f, 0.004f, 0.014f));
                _crownMaterial = new Material(_voidMaterial) { name = "Agujero: contorno" };
                _crownMaterial.SetColor("_BaseColor", InkFx.Hex(0x9A6BFF));
                _crownMaterial.SetFloat("_Cull", (float)CullMode.Front);
                _rimMaterial = InkFx.Additive("Agujero: borde", InkFx.Glow, 2.4f, true);
            }

            _void = Piece("Bola", Resources.GetBuiltinResource<Mesh>("Sphere.fbx"), _voidMaterial);
            _halo = Instantiate(Resources.GetBuiltinResource<Mesh>("Quad.fbx"));
            var violet = new Color[_halo.vertexCount];
            System.Array.Fill(violet, InkFx.ShadowViolet);
            _halo.colors = violet;
            _rim = Piece("Borde", _halo, _rimMaterial);
            _void.localScale = _rim.localScale = Vector3.one * 0.01f;

            // Dos pinceladas de tinta que giran alrededor, cada una inclinada a su manera.
            for (int i = 0; i < _rings.Length; i++)
            {
                _rings[i] = Ring(i);
            }

            _crown = Piece("Contorno", Resources.GetBuiltinResource<Mesh>("Sphere.fbx"), _crownMaterial);
            for (int i = 0; i < Motes; i++)
            {
                _motes[i] = new GameObject("Hilo que cae").transform;
                _motes[i].SetParent(transform, false);
                _trails[i] = PrestigeFx.AddTrail(_motes[i], 0.2f, 0.3f);
                _moteAge[i] = MoteTime * i / Motes;
                _moteTurn[i] = i * 360f * 0.382f;
                PlaceMote(i);
                _trails[i].Clear();
            }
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

        private Transform Ring(int index)
        {
            const int Points = 40;
            var line = new GameObject("Pincelada").AddComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.sharedMaterial = InkFx.Instance.StrokeMaterial;
            line.useWorldSpace = false;
            line.alignment = LineAlignment.TransformZ;
            line.textureMode = LineTextureMode.Stretch;
            line.widthCurve = new AnimationCurve(new Keyframe(0f, 0.1f), new Keyframe(0.35f, 1f), new Keyframe(1f, 0.05f));
            line.widthMultiplier = index == 0 ? 0.34f : 0.22f;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.positionCount = Points;
            for (int i = 0; i < Points; i++)
            {
                float a = i / (Points - 1f) * Mathf.PI * 1.75f; // Abierta, como un ensō.
                line.SetPosition(i, new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * (index == 0 ? 0.85f : 1.15f));
            }

            var block = new MaterialPropertyBlock();
            block.SetColor("_EdgeColor", InkFx.ShadowViolet);
            block.SetColor("_Tint", InkFx.Ink);
            line.SetPropertyBlock(block);
            return line.transform;
        }

        /// <summary>Los hilos de humo que caen en espiral por encima de las cabezas; al llegar, vuelven a empezar fuera.</summary>
        private void PlaceMote(int i)
        {
            float t = Mathf.Clamp01(_moteAge[i] / MoteTime);
            float radius = Mathf.Lerp(Prestige.Values.TrumpetRadius * 0.55f, 0.5f, t * t);
            Vector3 out_ = Quaternion.Euler(0f, _moteTurn[i] + 230f * t * t, 0f) * Vector3.forward;
            _motes[i].position = transform.position + out_ * radius + Vector3.up * Mathf.Lerp(0.9f, 0f, t);
        }

        private void OnDestroy()
        {
            Destroy(_halo);
            if (Current == this)
            {
                Current = null;
            }
        }

        /// <summary>Se traga a los que ya han llegado al centro, unos pocos por fotograma.</summary>
        private void SwallowNear(float reach, int most)
        {
            CrowdCommands.CollectNearestAgents(_ground, reach + 3f, _near);
            int count = 0;
            foreach (CrowdCommands.NearAgent near in _near)
            {
                if (count >= most)
                {
                    break;
                }

                if (Vector3.ProjectOnPlane((Vector3)near.Position - _ground, Vector3.up).sqrMagnitude < reach * reach && CrowdCommands.Swallow(near.Agent))
                {
                    count++;
                }
            }

            if (count > 0)
            {
                Swallowed += count;
                _gulp = Mathf.Min(1f, _gulp + 0.12f * count);
            }
        }

        private void Update()
        {
            if (_arsenal == null || _arsenal.View == null)
            {
                Destroy(gameObject);
                return;
            }

            float life = Life;
            _age += Time.deltaTime;
            float t = _age / life;
            if (t >= 1f)
            {
                // De dentro afuera, en tres golpes: matar a cientos en el mismo fotograma daba un tirón.
                if (_age >= life + _burst * BurstStep)
                {
                    if (++_burst <= 2)
                    {
                        SwallowNear(LastSwallowReach, 40);
                    }
                    else
                    {
                        Burst();
                    }
                }

                return;
            }

            CrowdVortexSystem.Request(_ground, Prestige.Values.TrumpetRadius, Mathf.Lerp(6f, 17f, t), Mathf.Lerp(0.2f, 1.3f, t));

            SwallowNear(SwallowReach, SwallowPerFrame);
            _gulp = Mathf.MoveTowards(_gulp, 0f, Time.deltaTime * 5f);

            // Se abre de golpe, crece con lo que traga, late y al final se encoge antes de reventar.
            float size = (1.5f + 0.5f * Mathf.Clamp01(Swallowed / 150f) + 0.18f * _fed + 0.2f * _gulp) * Mathf.SmoothStep(0f, 1f, t / 0.16f) * (t > 0.86f ? Mathf.Lerp(1f, 0.25f, (t - 0.86f) / 0.14f) : 1f) * (1f + 0.05f * Mathf.Sin(_age * 34f));
            _void.localScale = Vector3.one * Mathf.Max(0.01f, size);
            _rim.localScale = Vector3.one * Mathf.Max(0.01f, size * 2.3f);
            _rim.rotation = _arsenal.View.Eye.rotation;
            _crown.localScale = _void.localScale * (1.06f + 0.05f * _gulp);
            for (int i = 0; i < _rings.Length; i++)
            {
                float side = i == 0 ? 1f : -1f;
                _rings[i].localScale = Vector3.one * Mathf.Max(0.01f, size);
                _rings[i].rotation = Quaternion.Euler(90f + 17f * side, 0f, 0f) * Quaternion.Euler(0f, 13f * side, -_angle * Mathf.Rad2Deg * (i == 0 ? 1f : 0.7f));
            }

            for (int i = 0; i < Motes; i++)
            {
                _moteAge[i] += Time.deltaTime * Mathf.Lerp(1f, 1.6f, t);
                bool again = _moteAge[i] >= MoteTime;
                if (again)
                {
                    _moteAge[i] = 0f;
                    _moteTurn[i] += 137f;
                }

                PlaceMote(i);
                if (again)
                {
                    _trails[i].Clear();
                }
            }


            _angle += Time.deltaTime * Mathf.Lerp(4f, 12f, t);
            if (InkFx.Instance != null)
            {
                // Hilos finos que entran en espiral: con humo grande no se veía el agujero.
                for (int arm = 0; arm < 2 && _age >= _nextWisp; arm++)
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
            foreach (SmokeTrail trail in _trails)
            {
                trail.Release();
            }

            PrestigeFx.InkBurst(_arsenal, _ground + Vector3.up * 0.4f, BlastNow);
            _arsenal.Launcher.Scatter(_ground);
            Lab.LabBolt.Hit(transform.position, 3f + 0.4f * _fed);
            Destroy(gameObject);
        }
    }
}
