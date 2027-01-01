using System.Collections.Generic;
using GranVia.Core;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace GranVia.Crowd
{
    /// <summary>
    /// Raíz del prefab de ragdoll de un peatón: el mismo personaje que la malla VAT, pero con su
    /// esqueleto, un Rigidbody, un collider y una articulación por hueso principal.
    /// Lo genera Tools > Gran Vía > Crear ragdoll del peatón, y lo gestiona <see cref="CrowdRagdollSystem"/>:
    /// cuando muere un peatón cerca de la cámara, se coloca en su sitio con su misma pose de andar
    /// y a partir de ahí lo mueve la física.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CrowdRagdoll : MonoBehaviour
    {
        /// <summary>Capa «Muertos» (TagManager): el jugador no choca con ella, así que pasa a través de los cuerpos.</summary>
        public const int BodyLayer = 9;

        private const string CapsKeyword = "_CROWD_CAPS";
        private static readonly int CullId = Shader.PropertyToID("_Cull");
        private static readonly int DeadTintId = Shader.PropertyToID("_CrowdDeadTint");

        [Tooltip("Animator del personaje. Solo se usa para poner la pose inicial; después lo mueve la física.")]
        [SerializeField] private Animator animator;

        [Tooltip("Clip de andar con el que se horneó la VAT: el ragdoll arranca desde la misma pose.")]
        [SerializeField] private AnimationClip walkClip;

        [Tooltip("Gestos horneados (sentarse, charlar...): quien muere sentado cae desde esa postura.")]
        [SerializeField] private AnimationClip[] gestureClips = new AnimationClip[0];

        [Tooltip("Hueso de la cadera (raíz del esqueleto).")]
        [SerializeField] private Transform hips;

        [Tooltip("Cuerpo del pecho: recibe el empujón al morir.")]
        [SerializeField] private Rigidbody chest;

        [Tooltip("Escala que iguala la altura del modelo con la de la malla VAT (altura VAT / altura del modelo).")]
        [SerializeField, Min(0.0001f)] private float heightScale = 1f;

        [Tooltip("Pivote de la malla VAT y avance del clip por ciclo, en unidades del modelo: el muñeco aparece justo donde estaba el peatón.")]
        [SerializeField] private Vector3 modelOrigin;
        [SerializeField] private Vector3 modelDrift;

        [SerializeField] private Rigidbody[] bodies = new Rigidbody[0];
        [SerializeField] private Renderer[] renderers = new Renderer[0];

        [Tooltip("Cabeza, para llevar el sombrero puesto hasta que se cae.")]
        [SerializeField] private Transform head;

        [Tooltip("Sombrero suelto (opcional): sale volando al desplomarse el cuerpo.")]
        [SerializeField] private Rigidbody hat;

        /// <summary>Coseno de la inclinación de la cabeza a la que se cae el sombrero, y tiempo máximo que aguanta (s).</summary>
        private const float HatFallTilt = 0.82f;
        private const float HatMaxWearTime = 0.7f;

        // Dónde va el sombrero respecto a la cabeza, en la pose de reposo.
        private Vector3 _hatOffset;
        private Quaternion _hatTurn;
        private Vector3 _headUp;
        private Vector3 _hipsFront;
        private bool _wearsHat;
        private bool _hasHat = true;
        private float _hatTime;

        // Lo último que pidió SetTint para el cuerpo: las piezas sueltas salen volando con eso.
        private Vector4 _lastTint;
        private Vector4 _lastGrey;
        private Vector4 _lastCut;

        private readonly LooseGrey _hatGrey = new LooseGrey();
        private readonly LooseGrey _glassesGrey = new LooseGrey();
        private readonly LooseMotion _hatMotion = new LooseMotion();
        private readonly LooseMotion _glassesMotion = new LooseMotion();

        /// <summary>
        /// La física de una pieza que ha salido volando: en cuanto se para (o a los <see cref="MaxTime"/> s, aunque siga
        /// rodando) se queda fija donde esté, sin collider. Como los objetos de la mano (<see cref="CrowdDroppedProps"/>).
        /// </summary>
        private sealed class LooseMotion
        {
            private const float MaxTime = 6f;
            private const float RestTime = 0.3f;
            private const float RestSpeed = 0.12f;
            private const float RestSpin = 0.6f;


            /// <summary>Desde estos segundos, lo que siga rodando se va frenando: llega casi parado a <see cref="MaxTime"/>.</summary>
            private const float BrakeTime = 2.5f;

            /// <summary>Lo que bota cada vez: le toca uno de estos al azar.</summary>
            private static readonly float[] Bounces = { 0.05f, 0.18f, 0.32f };
            private static readonly PhysicsMaterial[] BounceMaterials = new PhysicsMaterial[Bounces.Length];

            private Rigidbody _piece;
            private float _elapsed;
            private float _rest;

            /// <summary>Lo que se frena de siempre. Negativo: aún no se ha mirado.</summary>
            private float _linearDamping = -1f;
            private float _angularDamping;

            /// <summary>Sigue con física.</summary>
            public bool Moving { get; private set; }

            public void Begin(Rigidbody piece)
            {
                _piece = piece;
                _elapsed = 0f;
                _rest = 0f;
                Moving = true;
                if (_linearDamping < 0f)
                {
                    _linearDamping = piece.linearDamping;
                    _angularDamping = piece.angularDamping;
                }

                piece.linearDamping = _linearDamping;
                piece.angularDamping = _angularDamping;
                if (piece.TryGetComponent(out Collider shape))
                {
                    shape.sharedMaterial = Bounce(Random.Range(0, Bounces.Length));
                }
            }

            private static PhysicsMaterial Bounce(int index)
            {
                if (BounceMaterials[index] == null)
                {
                    BounceMaterials[index] = new PhysicsMaterial("Sombrero caído")
                    {
                        bounciness = Bounces[index], bounceCombine = PhysicsMaterialCombine.Maximum, hideFlags = HideFlags.DontSave,
                    };
                }

                return BounceMaterials[index];
            }

            public void Cancel() => Moving = false;

            public void Step(float deltaTime)
            {
                if (!Moving)
                {
                    return;
                }

                _elapsed += deltaTime;
                bool slow = _piece.linearVelocity.sqrMagnitude < RestSpeed * RestSpeed
                            && _piece.angularVelocity.sqrMagnitude < RestSpin * RestSpin;
                _rest = slow ? _rest + deltaTime : 0f;
                if (_rest < RestTime && _elapsed < MaxTime && !_piece.IsSleeping())
                {
                    float late = _elapsed - BrakeTime;
                    if (late > 0f)
                    {
                        _piece.linearDamping = _linearDamping + late;
                        _piece.angularDamping = _angularDamping + late * 2f;
                    }

                    return;
                }

                Moving = false;
                _piece.interpolation = RigidbodyInterpolation.None;
                _piece.isKinematic = true;
                SetCollisions(_piece, false);
            }

            public static void SetCollisions(Rigidbody piece, bool on)
            {
                piece.detectCollisions = on;
                if (piece.TryGetComponent(out Collider shape))
                {
                    shape.enabled = on;
                }
            }
        }

        /// <summary>
        /// Pieza tocada por la Muerte que sale volando: si no, se quedaría fuera de la mancha con su color hasta que el
        /// cuerpo acabase y luego cambiaría de golpe. Se lleva la mancha pegada, que se abre a la vez que la del cuerpo:
        /// conserva su color y solo es gris por donde ya ha pasado el filo violeta.
        /// </summary>
        private sealed class LooseGrey
        {
            public bool Active;
            private Transform _piece;
            private Vector3 _inkLocal;
            private Vector3 _cutLocal;

            public void Begin(Transform piece, Mesh mesh, Vector4 grey, Vector4 cut)
            {
                Active = grey.w > 0f; // Sin toque el cuerpo ya pasa al gris poco a poco: nada que hacer.
                if (!Active)
                {
                    return;
                }

                _piece = piece;
                Vector3 center = piece.TransformPoint(mesh.bounds.center);
                _inkLocal = piece.InverseTransformPoint(
                    center + Vector3.ClampMagnitude((Vector3)grey - center, CrowdDroppedProps.MaxInkDistance));
                _touched = cut.w > AgentCut.TouchMode - 0.5f;
                _cutLocal = cut.w > 0f && !_touched ? piece.InverseTransformDirection(cut) : Vector3.zero;
            }

            /// <summary>Lo tocó el dedo: la pieza también pasa entera al gris, sin mancha (ver <see cref="AgentCut.TouchMode"/>).</summary>
            private bool _touched;

            /// <summary>La mancha de la pieza (el color es el del cuerpo). Cuando la del cuerpo acaba, vuelve a lo normal.</summary>
            public void Ink(Vector4 bodyGrey, out Vector4 grey, out Vector4 cut)
            {
                if (bodyGrey.w <= 0f)
                {
                    Active = false;
                    grey = Vector4.zero;
                    cut = Vector4.zero;
                    return;
                }

                Vector3 point = _piece.TransformPoint(_inkLocal);
                grey = new Vector4(point.x, point.y, point.z, bodyGrey.w); // Al ritmo del cuerpo.
                Vector3 normal = _piece.TransformDirection(_cutLocal);
                cut = _touched ? new Vector4(0f, 0f, 0f, AgentCut.TouchMode)
                    : _cutLocal != Vector3.zero ? new Vector4(normal.x, normal.y, normal.z, 1f) : Vector4.zero;
            }
        }

        // Las gafas: como el sombrero, pero se crean la primera vez que hacen falta.
        private const float GlassesFallTilt = 0.72f;
        private const float GlassesMaxWearTime = 0.5f;
        private CrowdLoosePiece _glassesPiece; // null = no llevaba.
        private Rigidbody _glasses;
        private Transform _glassesBone;
        private bool _wearsGlasses;
        private float _glassesTime;

        // Quien lo dibuja y su número allí (ver DrawWith). null: un muñeco suelto, en las pruebas.
        private CrowdDolls _dolls;
        private int _doll;

        /// <summary>De quién es la ropa que lleva (ver <see cref="CrowdLookBook"/>).</summary>
        private float _look;
        private MeshFilter _hatFilter;
        private MeshCollider _hatShape;
        private MeshRenderer _hatRenderer;

        private Transform[] _bones;
        private Vector3[] _bindPositions;
        private Quaternion[] _bindRotations;
        private bool _initialized;

        public Rigidbody[] Bodies => bodies;
        public Transform Hips => hips;
        public Rigidbody Chest => chest;
        public Transform Head => head;

        /// <summary>Hacia dónde mira ahora su vientre: hacia arriba, está boca arriba.</summary>
        public Vector3 Front => hips.TransformDirection(_hipsFront);


        /// <summary>El sombrero del prefab, para saber dónde va en la cabeza (ver <see cref="CrowdPuppet"/>). Null si no tiene.</summary>
        internal Transform HatTransform => hat != null ? hat.transform : null;
        internal float HeightScale => heightScale;
        internal SkinnedMeshRenderer BodyRenderer => System.Array.Find(renderers, part => part is SkinnedMeshRenderer) as SkinnedMeshRenderer;
        public bool IsSimulating { get; private set; }

        private Transform _inkBone;
        private Vector3 _inkLocal;

        /// <summary>
        /// La tinta de la Muerte sale de aquí (un punto en el mundo, pegado a <paramref name="bone"/>): la puñalada lo pone
        /// donde ha calcado la herida, para que la mancha empiece justo en ella y no en el punto del golpe, que queda
        /// por delante del pecho. <see cref="CrowdRagdollSystem"/> lo recoge con <see cref="TakeInkAnchor"/>.
        /// </summary>
        public void AnchorInk(Transform bone, Vector3 point)
        {
            _inkBone = bone;
            _inkLocal = bone != null ? bone.InverseTransformPoint(point) : Vector3.zero;
        }

        /// <summary>El origen de la tinta que ha dejado <see cref="AnchorInk"/>, una sola vez.</summary>
        public bool TakeInkAnchor(out Transform bone, out Vector3 local)
        {
            bone = _inkBone;
            local = _inkLocal;
            _inkBone = null;
            return bone != null;
        }

#if UNITY_EDITOR
        public void EditorAssignGestures(AnimationClip[] clips) => gestureClips = clips;

        /// <summary>Usado por el generador del editor.</summary>
        public void EditorAssign(Animator characterAnimator, AnimationClip clip, Transform hipsBone, Rigidbody chestBody,
            float scale, Rigidbody[] allBodies, Renderer[] allRenderers, Transform headBone, Rigidbody looseHat,
            Vector3 pivot, Vector3 driftPerCycle)
        {
            animator = characterAnimator;
            walkClip = clip;
            hips = hipsBone;
            chest = chestBody;
            heightScale = scale;
            bodies = allBodies;
            renderers = allRenderers;
            head = headBone;
            hat = looseHat;
            modelOrigin = pivot;
            modelDrift = driftPerCycle;
        }
#endif

        private void Initialize()
        {
            if (_initialized)
            {
                return;
            }

            _initialized = true;
            _brakes = new Brake[bodies.Length];
            if (bodies.Length > 0)
            {
                _freeLinear = bodies[0].linearDamping;
                _freeAngular = bodies[0].angularDamping;
            }

            // Pose de reposo (pose T del prefab) de todos los huesos, para restaurarla antes de cada uso.
            // Sin la raíz: su posición es la del peatón, no forma parte de la pose.
            Transform[] parts = GetComponentsInChildren<Transform>(true);
            foreach (Transform part in parts)
            {
                part.gameObject.layer = BodyLayer;
            }

            _bones = System.Array.FindAll(parts, bone => bone != transform);
            _bindPositions = new Vector3[_bones.Length];
            _bindRotations = new Quaternion[_bones.Length];
            for (int i = 0; i < _bones.Length; i++)
            {
                _bindPositions[i] = _bones[i].localPosition;
                _bindRotations[i] = _bones[i].localRotation;
            }

            PrepareCuts();
            if (hips != null)
            {
                _hipsFront = hips.InverseTransformDirection(transform.forward);
            }

            if (hat != null && head != null)
            {
                _hatOffset = head.InverseTransformPoint(hat.transform.position);
                _hatTurn = Quaternion.Inverse(head.rotation) * hat.transform.rotation;
                _headUp = head.InverseTransformDirection(transform.up);
            }

            if (hat != null)
            {
                hat.TryGetComponent(out _hatFilter);
                hat.TryGetComponent(out _hatRenderer);
                hat.TryGetComponent(out _hatShape);
                hat.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative; // El suelo es una malla sin grosor.
                hat.maxDepenetrationVelocity = 2f; // Si se suelta pegado a una pared, que no salga disparado.
            }
        }

        /// <summary>
        /// Desde ahora lo dibuja <paramref name="dolls"/>. Sus Renderer se quedan apagados: solo dicen qué malla y qué material
        /// lleva. Una vez, al crearlo.
        /// </summary>
        public void DrawWith(CrowdDolls dolls)
        {
            Initialize();
            foreach (Renderer part in renderers)
            {
                part.enabled = false;
            }

            _dolls = dolls;
            _doll = dolls.Add(bodies, hat != null ? hat.transform : null);
        }

        /// <summary>Material que lee los colores de cada persona (ver <see cref="CrowdLookBook.Colorize"/>).</summary>
        public void SetMaterial(Material material)
        {
            foreach (Renderer part in renderers)
            {
                part.sharedMaterial = material;
            }
        }

        /// <summary>Material con el que se generó el muñeco.</summary>
        public Material BaseMaterial => renderers[0].sharedMaterial;

        /// <summary>
        /// Le pone el cuerpo, el sombrero y las gafas (null = no llevaba) y los colores de quien acaba de morir. Antes de
        /// <see cref="Activate"/>. Todas las combinaciones usan los mismos huesos, así que basta con cambiar la malla.
        /// </summary>
        public void Dress(Mesh body, Mesh hatMesh, CrowdLoosePiece glasses, float look)
        {
            Initialize();
            PrepareGlasses(glasses);
            _look = look;
            if (_body != null)
            {
                _body.sharedMesh = body;
            }

            if (hat != null)
            {
                _hasHat = hatMesh != null;
                hat.gameObject.SetActive(_hasHat);
                if (_hasHat)
                {
                    _hatFilter.sharedMesh = hatMesh;
                    Mesh hull = HatHull(hatMesh);
                    if (_hatShape != null && hull != null && _hatShape.sharedMesh != hull)
                    {
                        _hatShape.sharedMesh = hull;
                    }
                }
            }
        }

        /// <summary>Le cambia solo el cuerpo, ya en marcha: el de quien flotaba vivo por el de muerto. Entero, no roto.</summary>
        public void ChangeBody(Mesh body)
        {
            if (_body == null || IsBroken)
            {
                return;
            }

            _body.sharedMesh = body;
            ShowBody();
        }

        /// <summary>La forma con la que choca cada sombrero: con la del bombín para todos, la chistera y la pamela se hundían en el suelo.</summary>
        private static readonly Dictionary<Mesh, Mesh> HatHulls = new Dictionary<Mesh, Mesh>();

        /// <summary>Destruye esas formas al acabar la partida (ver <see cref="CrowdCutMesh.Clear"/>): si no, en el editor se quedaban en memoria.</summary>
        public static void ClearHatHulls()
        {
            foreach (Mesh hull in HatHulls.Values)
            {
                if (hull != null)
                {
                    DestroyImmediate(hull);
                }
            }

            HatHulls.Clear();
        }

        /// <summary>Puntos de esa forma como mucho: con 128 salen 252 caras, y Unity no admite más de 255.</summary>
        private const int HatHullPoints = 128;

        /// <summary>Una pieza suelta más pequeña que esto, en partes del largo del sombrero, es un remate.</summary>
        private const float HatTipSize = 0.11f;

        /// <summary>
        /// Los vértices del sombrero sin su remate (el rabito de la boina, el botón de la gorra): boca arriba se apoyaba en él y
        /// parecía flotar. Si tiene varios (las bolas de la corona), se quedan: se apoya en todos a la vez.
        /// </summary>
        private static Vector3[] WithoutTip(Mesh hatMesh)
        {
            Vector3[] vertices = hatMesh.vertices;
            var parent = new int[vertices.Length];
            var byPosition = new Dictionary<Vector3, int>(vertices.Length);
            for (int v = 0; v < vertices.Length; v++)
            {
                if (!byPosition.TryGetValue(vertices[v], out parent[v]))
                {
                    byPosition[vertices[v]] = parent[v] = v;
                }
            }

            int Piece(int v)
            {
                while (parent[v] != v)
                {
                    v = parent[v];
                }

                return v;
            }

            int[] triangles = hatMesh.triangles;
            for (int t = 0; t + 2 < triangles.Length; t += 3)
            {
                parent[Piece(triangles[t + 1])] = Piece(triangles[t]);
                parent[Piece(triangles[t + 2])] = Piece(triangles[t]);
            }

            var boxes = new Dictionary<int, Bounds>();
            for (int v = 0; v < vertices.Length; v++)
            {
                int piece = Piece(v);
                Bounds box = boxes.TryGetValue(piece, out Bounds known) ? known : new Bounds(vertices[v], Vector3.zero);
                box.Encapsulate(vertices[v]);
                boxes[piece] = box;
            }

            Vector3 whole = hatMesh.bounds.size;
            float small = Mathf.Max(whole.x, whole.y, whole.z) * HatTipSize;
            int tip = -1;
            foreach (KeyValuePair<int, Bounds> box in boxes)
            {
                if (Mathf.Max(box.Value.size.x, box.Value.size.y, box.Value.size.z) < small)
                {
                    if (tip >= 0)
                    {
                        return vertices;
                    }

                    tip = box.Key;
                }
            }

            if (tip < 0)
            {
                return vertices;
            }

            var kept = new List<Vector3>(vertices.Length);
            for (int v = 0; v < vertices.Length; v++)
            {
                if (Piece(v) != tip)
                {
                    kept.Add(vertices[v]);
                }
            }

            return kept.ToArray();
        }

        /// <summary>
        /// Los puntos que más sobresalen del sombrero en cada dirección, repartidas por igual. Se calcula una vez por modelo.
        /// Null si la malla no se puede leer: se queda con la que tenía.
        /// </summary>
        private static Mesh HatHull(Mesh hatMesh)
        {
            if (HatHulls.TryGetValue(hatMesh, out Mesh hull) && hull != null)
            {
                return hull;
            }

            if (!hatMesh.isReadable)
            {
                return null;
            }

            Vector3[] vertices = WithoutTip(hatMesh);
            var points = new List<Vector3>(HatHullPoints);
            for (int i = 0; i < HatHullPoints; i++)
            {
                float y = 1f - (i + 0.5f) * 2f / HatHullPoints;
                float around = i * 2.3999632f; // El ángulo áureo: direcciones repartidas por toda la esfera.
                float flat = Mathf.Sqrt(1f - y * y);
                var direction = new Vector3(Mathf.Cos(around) * flat, y, Mathf.Sin(around) * flat);
                int best = 0;
                float farthest = float.MinValue;
                for (int v = 0; v < vertices.Length; v++)
                {
                    float distance = Vector3.Dot(vertices[v], direction);
                    if (distance > farthest)
                    {
                        farthest = distance;
                        best = v;
                    }
                }

                if (!points.Contains(vertices[best]))
                {
                    points.Add(vertices[best]);
                }
            }

            if (points.Count < 4)
            {
                return null;
            }

            // La envolvente sale de los puntos; los triángulos solo hacen falta para que la malla sea válida.
            var triangles = new int[(points.Count - 2) * 3];
            for (int i = 0; i + 2 < points.Count; i++)
            {
                triangles[i * 3] = i;
                triangles[i * 3 + 1] = i + 1;
                triangles[i * 3 + 2] = i + 2;
            }

            hull = new Mesh { name = hatMesh.name + " (física)", hideFlags = HideFlags.DontSave };
            hull.SetVertices(points);
            hull.SetTriangles(triangles, 0);
            HatHulls[hatMesh] = hull;
            return hull;
        }

        /// <summary>Le dice a quien lo dibuja todo lo que lleva, y que se mueve.</summary>
        private void Show()
        {
            if (_dolls == null)
            {
                return;
            }

            _dolls.SetLook(_doll, _look);
            _dolls.Wear(_doll, CrowdDolls.Part.Hat, _hasHat && hat != null ? _hatFilter.sharedMesh : null, _hatRenderer != null ? _hatRenderer.sharedMaterial : null);
            _dolls.Wear(_doll, CrowdDolls.Part.Glasses, _glassesPiece?.Mesh, _body != null ? _body.sharedMaterial : null);
            ShowBody();
            ShowShadows();
            _dolls.Move(_doll);
        }

        private void ShowBody()
        {
            if (_dolls != null && _body != null)
            {
                _dolls.Wear(_doll, CrowdDolls.Part.Body, _body.sharedMesh, _body.sharedMaterial);
                _dolls.Follow(_doll, HasLoosePieces ? CrowdCutMesh.HeadPiece(_plan) : CrowdDolls.Fallen);
            }
        }

        private void PrepareGlasses(CrowdLoosePiece piece)
        {
            _glassesPiece = piece;
            if (_glasses != null)
            {
                _glasses.gameObject.SetActive(piece != null);
            }

            if (piece == null)
            {
                return;
            }

            if (_glasses == null)
            {
                var holder = new GameObject("Gafas") { layer = BodyLayer };
                holder.transform.SetParent(transform, false);
                holder.AddComponent<BoxCollider>();
                _glasses = holder.AddComponent<Rigidbody>();
                _glasses.isKinematic = true;
                _glasses.mass = 0.1f;
                _glasses.angularDamping = 0.6f;
                _glasses.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                _dolls?.SetGlasses(_doll, holder.transform);
            }

            _glassesBone = _meshBones.Length > 0 ? _meshBones[piece.Bone] : head;
            var box = _glasses.GetComponent<BoxCollider>();
            box.center = piece.Mesh.bounds.center;
            box.size = piece.Mesh.bounds.size;
        }

        private void RestoreBindPose()
        {
            for (int i = 0; i < _bones.Length; i++)
            {
                _bones[i].localPosition = _bindPositions[i];
                _bones[i].localRotation = _bindRotations[i];
            }
        }

        /// <summary>
        /// Coloca el ragdoll en los pies del peatón con su pose y lo suelta a la física. <paramref name="walkPhase"/>
        /// es su fase de animación: del andar (0..1) o de un gesto (ver <see cref="AgentAnimationPhase"/>).
        /// <paramref name="velocity"/> es la velocidad que llevaba andando; <paramref name="push"/>
        /// un empujón extra (m/s) en el pecho hacia donde cae.
        /// </summary>
        public void Activate(Vector3 feet, Quaternion rotation, float agentScale, float walkPhase,
            Vector3 velocity, Vector3 push, Color linearTint)
        {
            Initialize();
            _inkBone = null; // Lo de una puñalada anterior no vale para este muerto.
            ReleaseBrakes();
            SetDormant(false);
            HideShadowsFar(false);
            enabled = true;
            SetFarPhysics(false); // Hold le quita la interpolación; el sistema se la vuelve a quitar si cae lejos.

            // Las articulaciones guardan sus anclajes y su pose de referencia al activarse el objeto.
            // Por eso se activa ya con la escala definitiva y en pose T: si se escalara después,
            // los anclajes quedarían a la escala anterior y la física estiraría los huesos.
            gameObject.SetActive(false);
            Transform root = transform;
            root.SetPositionAndRotation(feet, rotation);
            root.localScale = Vector3.one * (heightScale * Mathf.Max(agentScale, 0.01f));
            RestoreBindPose();
            RestoreCuts(); // En pose T y desactivado: las articulaciones cortadas vuelven con sus anclajes de siempre.
            SetKinematic(true);
            gameObject.SetActive(true);

            AnimationClip clip = walkClip;
            float progress = walkPhase;
            float drifted = walkPhase;
            if (AgentAnimationPhase.IsGesture(walkPhase))
            {
                float gesture = -walkPhase - 2f;
                int index = Mathf.FloorToInt(gesture);
                bool known = index < gestureClips.Length && gestureClips[index] != null;
                clip = known ? gestureClips[index] : walkClip;
                progress = known ? gesture - index : AgentAnimationPhase.Stance;
                drifted = AgentAnimationPhase.Stance; // Los gestos salen de ese paso del andar.
            }

            if (clip != null)
            {
                ApplyPose(clip, progress);
                if (hips != null)
                {
                    // La malla de la multitud anda en el sitio y con el pivote entre los pies: se quita lo mismo aquí,
                    // en el espacio de la raíz (los huesos del modelo tienen sus propios ejes).
                    Vector3 local = root.InverseTransformPoint(hips.position);
                    hips.position = root.TransformPoint(local - modelOrigin - modelDrift * drifted);
                }
            }
            else
            {
                _dolls?.Fit(_doll, null, 0, _meshBones, bodies);
            }

            if (animator != null)
            {
                animator.enabled = false; // A partir de aquí manda la física.
            }

            // La pose se ha puesto a mano y hay que pasársela a la física. Hueso a hueso: Physics.SyncTransforms repasa todo lo
            // que se mueve en la escena, y aquí se llamaba una vez por muerto.
            foreach (Rigidbody body in bodies)
            {
                PlaceInPhysics(body);
            }

            SetKinematic(false);
            foreach (Rigidbody body in bodies)
            {
                body.linearVelocity = velocity;
                body.angularVelocity = Vector3.zero;
                body.WakeUp();
            }

            if (chest != null)
            {
                chest.AddForce(push, ForceMode.VelocityChange);
            }

            _hatGrey.Active = false;
            _glassesGrey.Active = false;
            _hatMotion.Cancel();
            _glassesMotion.Cancel();
            SetTint(linearTint);
            IsSimulating = true;
            _driftSampled = false;
            _wearsHat = hat != null && _hasHat && head != null;
            _hatTime = 0f;
            if (_wearsHat)
            {
                hat.isKinematic = true;
                hat.interpolation = RigidbodyInterpolation.None;
                LooseMotion.SetCollisions(hat, true); // La vez anterior los soltó al pararse.
                WearHat();
            }

            _wearsGlasses = _glassesPiece != null;
            _glassesTime = 0f;
            if (_wearsGlasses)
            {
                _glasses.isKinematic = true;
                _glasses.interpolation = RigidbodyInterpolation.None;
                LooseMotion.SetCollisions(_glasses, false); // Dentro de la cabeza la empujarían.
                WearGlasses();
                FitGlasses();
            }

            Show();
        }

        private static void PlaceInPhysics(Rigidbody body)
        {
            body.transform.GetPositionAndRotation(out Vector3 position, out Quaternion rotation);
            body.position = position;
            body.rotation = rotation;
        }

        private bool _castsShadows = true;
        private bool _farShadowless;

        /// <summary>
        /// Sombra del cuerpo mientras cae: la deja solo a los más cercanos <see cref="CrowdRagdollSystem"/>. Quieto en el suelo
        /// siempre la tiene, si no está lejos (<see cref="HideShadowsFar"/>).
        /// </summary>
        public void CastShadows(bool cast)
        {
            if (cast != _castsShadows)
            {
                _castsShadows = cast;
                ShowShadows();
            }
        }

        /// <summary>
        /// Cuerpo quieto y lejos: sin sombra. Tumbado, su sombra queda casi debajo de él y de lejos no se distingue, pero
        /// cada uno contaba en el dibujado de las sombras. Al reutilizarlo vuelve a tener la suya.
        /// </summary>
        public void HideShadowsFar(bool hide)
        {
            if (hide != _farShadowless)
            {
                _farShadowless = hide;
                ShowShadows();
            }
        }

        private void ShowShadows()
        {
            if (_dolls == null)
            {
                return;
            }

            _dolls.CastShadows(_doll, CrowdDolls.Part.Body, !_farShadowless && (_castsShadows || !IsSimulating));
            _dolls.CastShadows(_doll, CrowdDolls.Part.Hat, !_farShadowless);
            _dolls.CastShadows(_doll, CrowdDolls.Part.Glasses, !_farShadowless);
        }

        private bool _canInterpolate = true;

        /// <summary>
        /// Falso mientras su física da los pasos en un momento distinto que Unity (ver <see cref="CrowdPhysicsTurns"/>): interpolado se vería
        /// ir hacia atrás.
        /// </summary>
        public bool CanInterpolate
        {
            get => _canInterpolate;
            set
            {
                if (value == _canInterpolate)
                {
                    return;
                }

                _canInterpolate = value;
                if (value)
                {
                    return; // Ya le pondrá SetFarPhysics la que le toque.
                }

                foreach (Rigidbody body in bodies)
                {
                    body.interpolation = RigidbodyInterpolation.None;
                }

                if (hat != null)
                {
                    hat.interpolation = RigidbodyInterpolation.None;
                }

                if (_glasses != null)
                {
                    _glasses.interpolation = RigidbodyInterpolation.None;
                }
            }
        }

        /// <summary>Iteraciones del solver de cada hueso cerca de la cámara (las del prefab, ver CrowdRagdollBuilder) y lejos.</summary>
        private const int NearSolverIterations = 12;
        private const int NearSolverVelocityIterations = 4;
        private const int FarSolverIterations = 6;
        private const int FarSolverVelocityIterations = 2;

        /// <summary>
        /// Física más barata mientras cae lejos de la cámara: sin interpolación (el salto entre pasos de física no se ve a
        /// esa distancia, y Unity guarda e interpola la pose de cada hueso en cada frame) y con la mitad de iteraciones del
        /// solver (las articulaciones ceden un poco más con los golpes fuertes, pero de lejos no se distingue). Con decenas de
        /// cuerpos cayendo a la vez, al disparar balas malditas, es lo que más pesa. Con <paramref name="crowded"/> (muchos
        /// cayendo a la vez, ver <see cref="CrowdRagdollSystem"/>) los de cerca siguen interpolados, para que no vayan a
        /// tirones, pero con las iteraciones de lejos: entre tantos no se distingue.
        /// </summary>
        public void SetFarPhysics(bool far, bool crowded = false)
        {
            // Hold quita la interpolación por su cuenta: se mira el hueso, no lo último que se pidió aquí.
            RigidbodyInterpolation mode = far || !_canInterpolate ? RigidbodyInterpolation.None : RigidbodyInterpolation.Interpolate;
            bool cheap = far || crowded;
            int iterations = cheap ? FarSolverIterations : NearSolverIterations;
            if (bodies.Length == 0 || (bodies[0].interpolation == mode && bodies[0].solverIterations == iterations))
            {
                return;
            }

            foreach (Rigidbody body in bodies)
            {
                body.interpolation = mode;
                body.solverIterations = iterations;
                body.solverVelocityIterations = cheap ? FarSolverVelocityIterations : NearSolverVelocityIterations;
            }
        }

        /// <summary>Va sin interpolar (cae lejos, ver <see cref="SetFarPhysics"/>).</summary>
        public bool HasFarPhysics => bodies.Length > 0 && bodies[0].interpolation == RigidbodyInterpolation.None;

        private bool _dormant;
        private readonly List<Collider> _dormantColliders = new List<Collider>();

        /// <summary>
        /// Cuerpo quieto: sin colliders, así PhysX no lo tiene en cuenta y nada lo toca. Solo se apagan los de los huesos:
        /// el sombrero y las gafas pueden caerse después (ver <see cref="StepLoosePieces"/>) y, sin collider, atravesarían el suelo.
        /// </summary>
        private void SetDormant(bool dormant)
        {
            if (dormant == _dormant)
            {
                return;
            }

            _dormant = dormant;
            if (dormant)
            {
                foreach (Collider piece in GetComponentsInChildren<Collider>())
                {
                    Rigidbody owner = piece.attachedRigidbody;
                    bool loose = owner != null && (owner == hat || owner == _glasses);
                    if (piece.enabled && !loose)
                    {
                        _dormantColliders.Add(piece);
                        piece.enabled = false;
                    }
                }

                return;
            }

            foreach (Collider piece in _dormantColliders)
            {
                if (piece != null)
                {
                    piece.enabled = true;
                }
            }

            _dormantColliders.Clear();
        }

        /// <summary>
        /// Lleva el sombrero y las gafas con la cabeza y los suelta cuando toca. Lo llama <see cref="CrowdLoosePieces"/> en su
        /// LateUpdate, uno para todos: con uno por muñeco, Unity llamaba en cada frame a más de cien y casi ninguno tenía nada que hacer.
        /// False si ya no le queda nada puesto ni rodando: hasta que se reutilice, no hay que volver a llamarlo.
        /// </summary>
        public bool StepLoosePieces(float deltaTime)
        {
            if (!HasLoosePieces)
            {
                return false;
            }

            if (_wearsGlasses)
            {
                WearGlasses();
                _glassesTime += deltaTime;
                if (head.TransformDirection(_headUp).y < GlassesFallTilt || _glassesTime > GlassesMaxWearTime)
                {
                    DropGlasses();
                }
            }

            if (_wearsHat)
            {
                WearHat();
                _hatTime += deltaTime;
                if (head.TransformDirection(_headUp).y < HatFallTilt || _hatTime > HatMaxWearTime)
                {
                    DropHat();
                }
            }

            _hatMotion.Step(deltaTime);
            _glassesMotion.Step(deltaTime);
            if (HasLoosePieces)
            {
                return true;
            }

            _dolls?.Follow(_doll, CrowdDolls.Fallen); // Aquí y no al soltarse: en mitad del salto de la explosión que los mata, daban un tirón.
            Finish();
            return false;
        }

        /// <summary>El sombrero o las gafas siguen puestos o por el aire: <see cref="StepLoosePieces"/> aún tiene que ocuparse.</summary>
        private bool HasLoosePieces => _wearsHat || _wearsGlasses || _hatMotion.Moving || _glassesMotion.Moving;

        private void WearHat()
        {
            hat.transform.SetPositionAndRotation(head.TransformPoint(_hatOffset), head.rotation * _hatTurn);
        }

        private void WearGlasses()
        {
            _glasses.transform.SetPositionAndRotation(_glassesBone.TransformPoint(_glassesPiece.Center), _glassesBone.rotation);
        }

        /// <summary>A la talla de la cabeza, al ponérselas: cayendo ya no cambia.</summary>
        private void FitGlasses()
        {
            _glasses.transform.localScale = Vector3.one * (_glassesBone.lossyScale.y / Mathf.Max(transform.lossyScale.y, 1e-5f));
        }

        /// <summary>Las gafas se escurren hacia delante de la cara y caen dando vueltas.</summary>
        private void DropGlasses()
        {
            _wearsGlasses = false;
            _glasses.position = _glasses.transform.position;
            _glasses.rotation = _glasses.transform.rotation;
            _glasses.interpolation = _canInterpolate ? RigidbodyInterpolation.Interpolate : RigidbodyInterpolation.None;
            _glasses.isKinematic = false;
            LooseMotion.SetCollisions(_glasses, true);
            var box = _glasses.GetComponent<Collider>();
            foreach (Collider skull in _glassesBone.GetComponentsInChildren<Collider>())
            {
                Physics.IgnoreCollision(box, skull); // Las patillas la rodean: si chocaran, saldrían disparadas.
            }

            Vector3 up = head.TransformDirection(_headUp);
            Vector3 ahead = Vector3.ProjectOnPlane(_glasses.worldCenterOfMass - head.position, up).normalized;
            Vector3 carried = chest != null ? chest.linearVelocity : Vector3.zero;
            _glasses.linearVelocity = carried * 1.15f + ahead * Random.Range(0.9f, 1.6f) + Vector3.up * Random.Range(0.6f, 1.4f)
                + Random.insideUnitSphere * 0.4f;
            _glasses.angularVelocity = Random.onUnitSphere * Random.Range(3f, 7f); // Siempre algo de giro.
            _glassesGrey.Begin(_glasses.transform, _glassesPiece.Mesh, _lastGrey, _lastCut);
            _glassesMotion.Begin(_glasses);
        }

        /// <summary>El sombrero salta de la cabeza con lo que llevaba el cuerpo y un poco de giro.</summary>
        private void DropHat()
        {
            _wearsHat = false;
            hat.position = hat.transform.position;
            hat.rotation = hat.transform.rotation;
            hat.interpolation = _canInterpolate ? RigidbodyInterpolation.Interpolate : RigidbodyInterpolation.None;
            hat.isKinematic = false;
            Vector3 carried = chest != null ? chest.linearVelocity : Vector3.zero;
            hat.linearVelocity = carried * 1.3f + Vector3.up * Random.Range(1.2f, 2.4f) + Random.insideUnitSphere * 0.6f;
            hat.angularVelocity = Random.onUnitSphere * Random.Range(2f, 6.5f);
            _hatGrey.Begin(hat.transform, _hatFilter.sharedMesh, _lastGrey, _lastCut);
            _hatMotion.Begin(hat);
        }

        /// <summary>Velocidad lineal máxima (m/s) entre todos los huesos: indica si sigue moviéndose.</summary>
        public float MaxSpeed()
        {
            float maxSqr = 0f;
            foreach (Rigidbody body in bodies)
            {
                maxSqr = Mathf.Max(maxSqr, body.linearVelocity.sqrMagnitude);
            }

            return Mathf.Sqrt(maxSqr);
        }

        /// <summary>
        /// Metros por encima de cada pieza desde los que se busca lo que tiene debajo: apoyada, su centro puede quedar un poco
        /// por debajo del suelo, y un rayo que sale de ahí no lo encuentra. Contaba como en el aire y el cuerpo, ya quieto,
        /// seguía 12 s en la física.
        /// </summary>
        private const float AirLift = 0.5f;

        /// <summary>Una pieza que baja más deprisa que esto (m/s) y tiene el suelo a más de <see cref="FallingClearance"/> m aún está cayendo.</summary>
        private const float FallingSpeed = 0.5f;
        private const float FallingClearance = 0.2f;

        private static int _supportMask;

        /// <summary>
        /// Capas que de verdad sujetan a un muerto: las que chocan con él. Ni el jugador ni las formas que solo paran disparos
        /// (copas, toldos): el rayo daba en ellas y el cuerpo se congelaba encima, en el aire.
        /// </summary>
        private static int SupportMask
        {
            get
            {
                if (_supportMask == 0)
                {
                    for (int layer = 0; layer < 32; layer++)
                    {
                        _supportMask |= Physics.GetIgnoreLayerCollision(BodyLayer, layer) ? 0 : 1 << layer;
                    }
                }

                return _supportMask;
            }
        }

        /// <summary>Al empezar una partida: las capas que chocan se vuelven a mirar con el primer cuerpo que se pare.</summary>
        public static void ForgetSupports() => _supportMask = 0;

        /// <summary>
        /// ¿Alguna pieza está en el aire: sin suelo ni mueble a menos de <paramref name="clearance"/> m por debajo, o cerca de él pero
        /// aún cayendo (los demás muertos no cuentan, que entre ellos se atraviesan)? Lanzado hacia arriba por una granada, en lo
        /// más alto del vuelo el cuerpo apenas se desplaza entre dos muestras de <see cref="DriftSinceSample"/> y se daba por
        /// quieto: se congelaba flotando en el cielo o, si volaba bajo, a un palmo del suelo.
        /// </summary>
        public bool IsAirborne(float clearance)
        {
            int mask = SupportMask;
            foreach (Rigidbody piece in bodies)
            {
                if (piece == null)
                {
                    continue;
                }

                if (!Physics.Raycast(piece.worldCenterOfMass + Vector3.up * AirLift, Vector3.down, out RaycastHit hit, clearance + AirLift,
                        mask, QueryTriggerInteraction.Ignore)
                    || (hit.distance - AirLift > FallingClearance && piece.linearVelocity.y < -FallingSpeed))
                {
                    return true;
                }
            }

            return false;
        }

        // ------------------------------------------------------------ Freno en el suelo

        /// <summary>Cuánto se frena una pieza (ver <see cref="BrakeOnGround"/>).</summary>
        private enum Brake : byte
        {
            /// <summary>Lo del prefab: vuela, cae o sigue de pie.</summary>
            None,

            /// <summary>De un cuerpo entero, ya en el suelo y casi quieta, con muchos cayendo a la vez.</summary>
            Settling,

            /// <summary>De un cuerpo roto, rodando.</summary>
            Rolling,

            /// <summary>De un cuerpo roto, rodando ya despacio.</summary>
            Stopping,
        }

        /// <summary>Por debajo de esta altura (m) sobre la calle y sin apenas subir ni bajar (m/s), la pieza va por el suelo.</summary>
        private const float GroundedHeight = 0.35f;
        private const float GroundedFallSpeed = 0.6f;

        /// <summary>Velocidad (m/s) por debajo de la que se frena del todo una pieza de un cuerpo entero y una que rueda.</summary>
        private const float SettlingSpeed = 1f;
        private const float SwarmedSettlingSpeed = 1.8f;
        private const float StoppingSpeed = 0.6f;

        private Brake[] _brakes;
        private float _freeLinear;
        private float _freeAngular;

        /// <summary>
        /// Frena las piezas que ya van por el suelo y devuelve la velocidad (m/s) de la más rápida. Una cabeza suelta es una bola, y un
        /// muslo o un brazo, un rodillo: en la cuesta de la Gran Vía no se paraban nunca, y al acabarse su tiempo se quedaban clavados
        /// de golpe, aún rodando. Con <paramref name="crowded"/> (muchos cayendo a la vez) también se frenan los cuerpos enteros
        /// casi quietos, para que suelten antes la física; con <paramref name="swarmed"/> (una oleada entera), un poco antes. Lo que vuela o sigue de pie (unas piernas sin tronco) cae como siempre.
        /// Con las velocidades de la última <see cref="ReadVelocities"/>.
        /// </summary>
        /// <param name="street">Altura de la calle.</param>
        public float BrakeOnGround(ref WalkableHeightField street, bool crowded, bool swarmed = false)
        {
            float fastest = 0f;
            bool broken = IsBroken;
            for (int i = 0; i < bodies.Length; i++)
            {
                Vector3 velocity = _velocities[i];
                float speed = velocity.magnitude;
                fastest = Mathf.Max(fastest, speed);

                Brake brake = broken ? (speed < StoppingSpeed ? Brake.Stopping : Brake.Rolling)
                    : crowded && speed < (swarmed ? SwarmedSettlingSpeed : SettlingSpeed) ? Brake.Settling : Brake.None;
                SetBrake(i, brake != Brake.None && Mathf.Abs(velocity.y) < GroundedFallSpeed && IsOnStreet(bodies[i].position, ref street)
                    ? brake : Brake.None);
            }

            return fastest;
        }

        private static bool IsOnStreet(Vector3 position, ref WalkableHeightField street) =>
            position.y - street.SampleHeight(new Unity.Mathematics.float2(position.x, position.z)) < GroundedHeight;

        private void SetBrake(int index, Brake brake)
        {
            if (_brakes[index] == brake)
            {
                return;
            }

            _brakes[index] = brake;
            (bodies[index].linearDamping, bodies[index].angularDamping) = brake switch
            {
                Brake.Settling => (3f, 6f),
                Brake.Rolling => (0.8f, 5f),
                Brake.Stopping => (3f, 15f),
                _ => (_freeLinear, _freeAngular),
            };
        }

        private void ReleaseBrakes()
        {
            for (int i = 0; i < _brakes.Length; i++)
            {
                SetBrake(i, Brake.None);
            }
        }

        // Dónde estaba cada pieza en la última muestra de DriftSinceSample.
        private Vector3[] _driftSample;
        private bool _driftSampled;

        /// <summary>
        /// Distancia (m) máxima que ha recorrido una pieza desde la muestra anterior, y toma una nueva. Una pieza que
        /// tiembla (la cabeza contra el tope del cuello) tiene velocidad pero no se mueve del sitio: esto sí la da por quieta.
        /// Infinito en la primera muestra tras soltarse.
        /// </summary>
        public float DriftSinceSample()
        {
            if (_driftSample == null || _driftSample.Length != bodies.Length)
            {
                _driftSample = new Vector3[bodies.Length];
                _driftSampled = false;
            }

            float maxSqr = 0f;
            for (int i = 0; i < bodies.Length; i++)
            {
                Vector3 position = bodies[i].position;
                maxSqr = Mathf.Max(maxSqr, (position - _driftSample[i]).sqrMagnitude);
                _driftSample[i] = position;
            }

            bool first = !_driftSampled;
            _driftSampled = true;
            return first ? float.PositiveInfinity : Mathf.Sqrt(maxSqr);
        }

        /// <summary>Centro del cuerpo (media de las piezas).</summary>
        public Vector3 Center()
        {
            Vector3 position = Vector3.zero;
            foreach (Rigidbody body in bodies)
            {
                position += body.worldCenterOfMass;
            }

            return position * (1f / Mathf.Max(bodies.Length, 1));
        }

        /// <summary>Lo mismo, y a qué velocidad (m/s) se mueve (ver <see cref="MeanSpeed"/>).</summary>
        public Vector3 Center(out float speed)
        {
            speed = MeanSpeed();
            return Center();
        }

        /// <summary>Velocidad (m/s) a la que se mueve el cuerpo entero.</summary>
        public float MeanSpeed()
        {
            ReadVelocities();
            return ReadMeanSpeed;
        }

        private Vector3[] _velocities = System.Array.Empty<Vector3>();

        /// <summary>Como <see cref="MeanSpeed"/>, en la última <see cref="ReadVelocities"/>.</summary>
        public float ReadMeanSpeed { get; private set; }

        /// <summary>Mira a qué velocidad va cada pieza: preguntárselo a la física es lo que cuesta, así que una vez vale para todos.</summary>
        public void ReadVelocities()
        {
            if (_velocities.Length != bodies.Length)
            {
                _velocities = new Vector3[bodies.Length];
            }

            Vector3 sum = Vector3.zero;
            for (int i = 0; i < bodies.Length; i++)
            {
                Vector3 velocity = bodies[i].linearVelocity;
                _velocities[i] = velocity;
                sum += velocity;
            }

            ReadMeanSpeed = sum.magnitude * (1f / Mathf.Max(bodies.Length, 1));
        }

        /// <summary>Tumbado: hacia dónde apunta la cabeza desde la cadera y si mira al cielo.</summary>
        public void LyingPose(out Vector3 toHead, out bool faceUp)
        {
            toHead = head != null && hips != null ? head.position - hips.position : Vector3.zero;
            faceUp = hips != null && hips.TransformDirection(_hipsFront).y > 0f;
        }

        /// <summary>
        /// Para el cuerpo donde ha caído, hasta que se reutilice: sin física ni colliders.
        /// </summary>
        public void Hold()
        {
            SetKinematic(true);
            SetDormant(true);

            // Quieto no hace falta interpolar: si no, Unity guarda e interpola la pose de cada hueso en cada frame, y con
            // cientos de cuerpos en el suelo eso se llevaba varios ms del hilo principal.
            foreach (Rigidbody body in bodies)
            {
                body.interpolation = RigidbodyInterpolation.None;
            }

            IsSimulating = false;
            ShowShadows(); // Quieto, la suya no depende de cuántos caigan.
            Finish();
        }

        /// <summary>Quieto y sin nada puesto ni rodando ya no va a cambiar: dibujarlo deja de costar (ver <see cref="CrowdDolls.Settle"/>).</summary>
        private void Finish()
        {
            if (IsSimulating || HasLoosePieces)
            {
                return;
            }

            enabled = false; // Hasta que se reutilice (Activate).
            _dolls?.Settle(_doll);
        }

        /// <summary>Hunde en el suelo un cuerpo ya parado (los que no se conservan).</summary>
        public void Sink(float depth)
        {
            transform.position += Vector3.down * depth;
            _dolls?.Move(_doll);
        }

        /// <summary>
        /// Devuelve a la física un cuerpo ya parado (<see cref="Hold"/>), en la postura en la que quedó. Solo para reventarlo justo después con <see cref="Dismember(DismemberPlan, DismemberCause, Vector3, uint)"/>:
        /// a un muerto no lo mueve nada más, y roto ya no se puede volver a romper, así que pasa una vez por cuerpo.
        /// </summary>
        public void Loosen()
        {
            ReleaseBrakes();
            HideShadowsFar(false);
            SetDormant(false);
            enabled = true;
            SetFarPhysics(false); // Hold le quitó la interpolación; el sistema se la vuelve a quitar si está lejos.
            SetKinematic(false);
            foreach (Rigidbody body in bodies)
            {
                body.WakeUp();
            }

            IsSimulating = true;
            _driftSampled = false;
            ShowShadows();
            _dolls?.Move(_doll);
        }

        /// <summary>Alcance (m) del golpe alrededor del punto: más lejos, el cuerpo solo se deja arrastrar.</summary>
        private const float ImpactReach = 0.38f;

        /// <summary>Parte de la velocidad que recibe el resto del cuerpo.</summary>
        private const float ImpactBodyShare = 0.4f;

        /// <summary>
        /// Un golpe: las partes cercanas a <paramref name="point"/> reciben <paramref name="velocity"/> (m/s) y las
        /// demás una fracción, así que el cuerpo se dobla y gira alrededor de donde le dan.
        /// </summary>
        public void ApplyImpact(Vector3 point, Vector3 velocity)
        {
            float scale = Mathf.Max(transform.lossyScale.y / Mathf.Max(heightScale, 1e-4f), 0.1f);
            float nearest = float.MaxValue;
            foreach (Rigidbody body in bodies)
            {
                nearest = Mathf.Min(nearest, Vector3.Distance(body.worldCenterOfMass, point));
            }

            foreach (Rigidbody body in bodies)
            {
                float distance = (Vector3.Distance(body.worldCenterOfMass, point) - nearest) / (ImpactReach * scale);
                float share = Mathf.Lerp(ImpactBodyShare, 1f, Mathf.Exp(-distance * distance));
                body.AddForce(velocity * share, ForceMode.VelocityChange);
            }
        }

        /// <summary>Sin peso flota: lo lleva un agujero negro (ver <see cref="CrowdHole"/>).</summary>
        public void SetWeightless(bool weightless)
        {
            ReleaseBrakes();
            foreach (Rigidbody body in bodies)
            {
                body.useGravity = !weightless;
            }
        }

        /// <summary>Lo devuelve al pool.</summary>
        public void Deactivate()
        {
            SetKinematic(true);
            IsSimulating = false;
            _dolls?.Hide(_doll);
            _wearsHat = false;
            _hatGrey.Active = false;
            _glassesGrey.Active = false;
            _hatMotion.Cancel();
            _glassesMotion.Cancel();
            if (hat != null && !hat.isKinematic)
            {
                hat.linearVelocity = Vector3.zero;
                hat.angularVelocity = Vector3.zero;
                hat.isKinematic = true;
            }

            _wearsGlasses = false;
            if (_glasses != null && !_glasses.isKinematic)
            {
                _glasses.linearVelocity = Vector3.zero;
                _glasses.angularVelocity = Vector3.zero;
                _glasses.isKinematic = true;
            }

            gameObject.SetActive(false);
        }

        /// <summary>
        /// Quieto del todo y sin nada en el aire (el sombrero o las gafas aún pueden ir rodando): se puede cambiar por un
        /// cadáver fijo (<see cref="Petrify"/>).
        /// </summary>
        public bool CanPetrify => !IsSimulating && !HasLoosePieces && _dolls != null && _dolls.IsStill(_doll);

        /// <summary>La caja en la que cabe lo que se dibuja de él, con holgura (ver <see cref="CrowdDolls.BoundsOf"/>).</summary>
        public Bounds Box => _dolls != null ? _dolls.BoundsOf(_doll) : new Bounds(hips.position, Vector3.one);

        /// <summary>
        /// Deja en el sitio su cadáver (<see cref="CrowdCorpses"/>) con el aspecto que tiene ahora, ya gris del todo: el cuerpo
        /// en la postura en la que quedó, los huesos que asoman por los cortes, el sombrero y las gafas. Después el muñeco ya
        /// puede volver al pool (<see cref="Deactivate"/>). False si aún no se puede (<see cref="CanPetrify"/>).
        /// </summary>
        /// <param name="whole">Está entero (ver <see cref="CrowdCorpse.Whole"/>).</param>
        public bool Petrify(Unity.Entities.Entity agent, CrowdCorpses corpses, bool whole = false)
        {
            if (!CanPetrify)
            {
                return false;
            }

            corpses.Begin(agent, hips.position, _farShadowless, whole);
            corpses.AddBody(_body.sharedMesh, corpses.Share(_body.sharedMaterial, _lastTint, posed: true), _meshBones, _look, _dolls.BoundsOf(_doll));
            if (hat != null && _hasHat)
            {
                AddLoose(hat.transform, _hatFilter.sharedMesh, _hatRenderer.sharedMaterial, corpses);
            }

            if (_glassesPiece != null)
            {
                AddLoose(_glasses.transform, _glassesPiece.Mesh, whole ? _body.sharedMaterial : _cutWholeMaterial, corpses);
            }

            for (int i = 0; i < _cutStumpsShown; i++)
            {
                _cutStumps[i].AddTo(corpses);
            }

            corpses.End();
            return true;
        }

        /// <summary>El sombrero o las gafas, donde hayan caído.</summary>
        private void AddLoose(Transform piece, Mesh mesh, Material material, CrowdCorpses corpses)
        {
            Matrix4x4 place = piece.localToWorldMatrix;
            Bounds local = mesh.bounds;
            Vector3 x = place.MultiplyVector(Vector3.right * local.extents.x);
            Vector3 y = place.MultiplyVector(Vector3.up * local.extents.y);
            Vector3 z = place.MultiplyVector(Vector3.forward * local.extents.z);
            var extents = new Vector3(Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x), Mathf.Abs(x.y) + Mathf.Abs(y.y) + Mathf.Abs(z.y),
                Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z));
            corpses.AddPiece(mesh, corpses.Share(material, _lastTint, posed: false), place, _look,
                new Bounds(place.MultiplyPoint3x4(local.center), 2f * extents), castsShadow: true, CrowdDolls.Fallen);
        }

        /// <summary>Color base en espacio lineal (igual que <see cref="AgentTint"/> en la malla VAT).</summary>
        public void SetTint(Color linearTint)
        {
            SetTint(linearTint, Vector4.zero, Vector4.zero);
        }

        /// <summary>
        /// Color base y, a la vez, el gris del toque de la Muerte (<see cref="AgentGrey"/>: punto en el
        /// mundo y radio; cero = sin toque) y, si lo cortó la guadaña, el plano del tajo (<see cref="AgentCut"/>).
        /// </summary>
        public void SetTint(Color linearTint, Vector4 grey, Vector4 cut)
        {
            _lastTint = new Vector4(linearTint.r, linearTint.g, linearTint.b, linearTint.a);
            _lastGrey = grey;
            _lastCut = cut;
            if (_dolls == null)
            {
                return;
            }

            _dolls.Tint(_doll, CrowdDolls.Part.Body, _lastTint, grey, cut);
            if (hat != null && _hasHat)
            {
                TintLoose(CrowdDolls.Part.Hat, _hatGrey);
            }

            if (_glassesPiece != null)
            {
                TintLoose(CrowdDolls.Part.Glasses, _glassesGrey);
            }
        }

        private void TintLoose(CrowdDolls.Part part, LooseGrey loose)
        {
            Vector4 grey = _lastGrey;
            Vector4 cut = _lastCut;
            if (loose.Active)
            {
                loose.Ink(_lastGrey, out grey, out cut);
            }

            _dolls.Tint(_doll, part, _lastTint, grey, cut);
        }

        // ------------------------------------------------------------ Desmembrado (ver CrowdDismember)

        /// <summary>Copia de cada material sin descartar las caras de atrás y con las tapas pintadas como una sección.</summary>
        private static readonly Dictionary<Material, Material> CutMaterials = new Dictionary<Material, Material>();

        /// <summary>Lo que dispersa los trozos de una explosión (m/s) además del golpe, y cuánto giran (rad/s).</summary>
        private const float ShatterScatter = 3.5f;
        private const float ShatterSpin = 14f;

        /// <summary>Velocidad (m/s) hacia arriba con la que salta la mitad de arriba en un tajo, y vueltas que da (rad/s).</summary>
        private const float SplitLift = 0.5f;
        private const float SplitSpin = 2f;

        /// <summary>
        /// Cuánto más grande que su corte se pasa a <see cref="CrowdStump"/> el hueso de un miembro: en un brazo, el hueso
        /// de la tapa mide 0,3 del radio y el de la caña 0,19 del tamaño que se le da. El del torso va a su tamaño, como el
        /// del tajo de siempre (el de un miembro escalado así quedaba demasiado gordo en el tronco).
        /// </summary>
        private const float LimbBoneScale = 1.6f;

        /// <summary>
        /// Lo más que se le da al hueso de una pierna, en partes del largo de su tramo (el muslo o la espinilla): lo que le
        /// sale a un muslo sin nada encima. Con abrigo largo o falda, el borde del corte es el de la prenda (las dos
        /// piernas juntas), y a su medida el hueso salía el doble o el triple de gordo.
        /// </summary>
        private const float LegBoneMax = 0.31f;

        /// <summary>Cuánto se corre el charco de cada mitad desde su centro hacia el corte (0 = centro, 1 = el corte).</summary>
        private const float CutPoolBias = 0.35f;

        private SkinnedMeshRenderer _body;
        private Transform[] _meshBones = System.Array.Empty<Transform>(); // Los de la malla, en su orden.
        private CrowdSkeleton _skeleton;
        private Vector3 _forwardInMesh; // Hacia dónde mira el cuerpo, en el espacio de la malla.
        private readonly List<(GameObject Bone, WaistJoint Copy)> _brokenJoints = new List<(GameObject, WaistJoint)>();
        private readonly List<CrowdStump> _cutStumps = new List<CrowdStump>();
        private readonly List<int> _stumpCaps = new List<int>(); // La tapa de cada hueso que asoma.
        private int _cutStumpsShown;
        private CutMesh _cut;
        private DismemberPlan _plan;
        private Mesh _cutSource;
        private Material _cutWholeMaterial;

        /// <summary>Un cuerpo acaba de reventar en trozos (explosión): para la sangre del juego.</summary>
        public static event System.Action<CrowdRagdoll> Shattered;

        /// <summary>Desmembrado (o partido de arriba abajo): no puede volver a ser un peatón entero.</summary>
        public bool IsBroken => !_plan.IsEmpty || _half != 0;

        /// <summary>Partido de arriba abajo (la motosierra): 1 si este muñeco es la mitad derecha, -1 la izquierda, 0 entero.</summary>
        public int HalfSide => _half;

        /// <summary>Partido por la cintura (el tajo de la guadaña a la altura del tronco).</summary>
        public bool IsSplit => _plan.Has(CutJoint.Waist);

        /// <summary>Articulaciones cortadas (para pruebas).</summary>
        public int SeveredLimbs => Unity.Mathematics.math.countbits(_plan.Joints);

        /// <summary>Cómo se ha desmembrado (para pruebas).</summary>
        public DismemberPlan Plan => _plan;

        /// <summary>Busca la malla y los huesos de los cortes. Una vez, al preparar el muñeco.</summary>
        private void PrepareCuts()
        {
            _body = System.Array.Find(renderers, part => part is SkinnedMeshRenderer) as SkinnedMeshRenderer;
            if (_body == null || hips == null)
            {
                return;
            }

            _meshBones = _body.bones;
            _forwardInMesh = _body.transform.InverseTransformDirection(transform.forward);
            _skeleton = new CrowdSkeleton(transform, chest, hips);
        }

        /// <summary>
        /// Lo rompe según lo que le ha matado (ver <see cref="DismemberPlanner"/>): un tajo corta todo lo que cruza el plano
        /// del filo (<paramref name="point"/>, <paramref name="normal"/>), un corte la parte más cercana a
        /// <paramref name="point"/> y una explosión lo reventa entero. <paramref name="seed"/> fija el reparto de los trozos:
        /// la misma muerte acaba igual. Llamar justo después de <see cref="Activate"/> y <see cref="ApplyImpact"/>.
        /// </summary>
        public bool Dismember(DismemberCause cause, Vector3 point, Vector3 normal, Vector3 velocity, uint seed)
        {
            if (!_plan.IsEmpty || _body == null || _body.sharedMesh == null || _skeleton == null)
            {
                return false;
            }

            DismemberPlan plan = DismemberPlanner.Plan(_skeleton, cause, point, normal, cause == DismemberCause.Sever ? NearestBody(point) : null, seed);
            return Dismember(plan, cause, velocity, seed);
        }

        /// <summary>
        /// Como <see cref="Dismember(DismemberCause, Vector3, Vector3, Vector3, uint)"/>, pero solo decide el plan y apunta
        /// su malla cortada (<see cref="CrowdCutMesh.Request"/>) sin romperlo: se rompe luego con
        /// <see cref="Dismember(DismemberPlan, DismemberCause, Vector3, uint)"/>, tras <see cref="CrowdCutMesh.BuildRequested"/>.
        /// Vacío si no se puede romper.
        /// </summary>
        public DismemberPlan PlanDismember(DismemberCause cause, Vector3 point, Vector3 normal, uint seed)
        {
            if (!_plan.IsEmpty || _body == null || _body.sharedMesh == null || _skeleton == null)
            {
                return default;
            }

            DismemberPlan plan = DismemberPlanner.Plan(_skeleton, cause, point, normal, cause == DismemberCause.Sever ? NearestBody(point) : null, seed);
            if (!plan.IsEmpty)
            {
                CrowdCutMesh.Request(_body.sharedMesh, _meshBones, _skeleton, plan, _forwardInMesh);
            }

            return plan;
        }

        /// <summary>
        /// Deja hechas las mallas de todas las maneras de reventar de esos cuerpos (ver <see cref="CrowdCutMesh.PrebuildBlasts"/>).
        /// Los huesos son los mismos en todos los muñecos: basta con pedírselo a uno.
        /// </summary>
        public void PrebuildBlasts(List<Mesh> fallenBodies)
        {
            Initialize();
            if (_body != null && _skeleton != null)
            {
                CrowdCutMesh.PrebuildBlasts(fallenBodies, _meshBones, _skeleton, _forwardInMesh);
            }
        }

        /// <summary>
        /// Deja hecho lo demás que se calculaba la primera vez que pasaba: las dos mitades de cada cuerpo (la motosierra), la
        /// forma con la que choca cada sombrero, ya preparada para la física, y el material de los cortes.
        /// </summary>
        public void PrebuildFirstUses(List<Mesh> fallenBodies, List<Mesh> hats)
        {
            Initialize();
            if (_body != null && _skeleton != null)
            {
                CrowdHalfMesh.Prebuild(fallenBodies, _meshBones, _skeleton, _forwardInMesh);
                CutMaterial(_body.sharedMaterial);
            }

            foreach (Mesh hatMesh in hats)
            {
                Mesh hull = _hatShape != null ? HatHull(hatMesh) : null;
                if (hull != null)
                {
                    Physics.BakeMesh(hull.GetEntityId(), true, _hatShape.cookingOptions);
                }
            }
        }

        /// <summary>Le da al shader los trozos en los que se puede romper (ver <see cref="CrowdCutMesh.SharePieces"/>). Basta con pedírselo a uno.</summary>
        /// <param name="body">Cualquiera de los cuerpos que se le ponen, o null si solo hay uno.</param>
        public void SharePieces(Mesh body)
        {
            Initialize();
            if (_body != null && _skeleton != null)
            {
                CrowdCutMesh.SharePieces(body != null ? body : _body.sharedMesh, _meshBones, _skeleton);
            }
        }

        /// <summary>Lo rompe con un plan ya decidido.</summary>
        public bool Dismember(DismemberPlan plan, DismemberCause cause, Vector3 velocity, uint seed)
        {
            if (!_plan.IsEmpty || plan.IsEmpty || _body == null || _body.sharedMesh == null || _skeleton == null)
            {
                return false;
            }

            CutMesh cut = CrowdCutMesh.Get(_body.sharedMesh, _meshBones, _skeleton, plan, _forwardInMesh);
            if (cut == null)
            {
                return false;
            }

            _plan = plan;
            _cut = cut;
            _cutSource = _body.sharedMesh;
            _cutWholeMaterial = _body.sharedMaterial;
            _body.sharedMesh = cut.Mesh;
            _body.sharedMaterial = CutMaterial(_cutWholeMaterial);
            ShowBody();

            for (int j = 0; j < DismemberPlan.JointCount; j++)
            {
                Rigidbody limb = _skeleton.Body[j];
                if (plan.Has((CutJoint)j) && limb != null && limb.TryGetComponent(out CharacterJoint joint))
                {
                    _brokenJoints.Add((limb.gameObject, new WaistJoint(joint)));
                    Destroy(joint);
                }
            }

            Push(plan, cause, velocity, seed);
            ShowCutStumps();
            if (plan.Style == CutStyle.Torn)
            {
                Shattered?.Invoke(this);
            }

            return true;
        }

        /// <summary>Lo que sale volando y cómo. Con su semilla: el mismo golpe lo reparte siempre igual.</summary>
        private void Push(DismemberPlan plan, DismemberCause cause, Vector3 velocity, uint seed)
        {
            var random = new Unity.Mathematics.Random(seed | 1u);
            Vector3 Sphere() => (Vector3)random.NextFloat3Direction() * random.NextFloat();

            if (cause == DismemberCause.Blast)
            {
                float speed = velocity.magnitude;
                foreach (Rigidbody body in bodies)
                {
                    if (body == null || body.isKinematic)
                    {
                        continue;
                    }

                    Vector3 scatter = Sphere() * (ShatterScatter + 0.2f * speed) + Vector3.up * random.NextFloat(1f, 4f);
                    body.AddForce(scatter, ForceMode.VelocityChange);
                    body.AddTorque(Sphere() * ShatterSpin, ForceMode.VelocityChange);
                }

                return;
            }

            for (int j = 0; j < DismemberPlan.JointCount; j++)
            {
                Rigidbody limb = _skeleton.Body[j];
                if (!plan.Has((CutJoint)j) || limb == null || limb.isKinematic)
                {
                    continue;
                }

                switch ((CutJoint)j)
                {
                    case CutJoint.Waist:
                    {
                        // La mitad de arriba se desliza un poco hacia el lado del tajo y se vence; la de abajo se queda en el
                        // sitio. Poco: el corte la suelta, no la lanza.
                        Vector3 along = Vector3.ProjectOnPlane(velocity, Vector3.up);
                        limb.AddForce(along * 0.25f + Vector3.up * SplitLift, ForceMode.VelocityChange);
                        limb.AddTorque(Vector3.Cross(Vector3.up, along.normalized) * SplitSpin + Sphere() * 1f, ForceMode.VelocityChange);
                        break;
                    }
                    case CutJoint.Neck:
                        // La cabeza salta un poco y rueda.
                        limb.AddForce(velocity * 0.15f + Vector3.up * 1.1f + Sphere() * 0.4f, ForceMode.VelocityChange);
                        limb.AddTorque(Sphere() * 6f, ForceMode.VelocityChange);
                        break;
                    default:
                        // El miembro se suelta y cae cerca, con algo de giro.
                        limb.AddForce(velocity * 0.4f + Vector3.up * 0.8f + Sphere() * 0.7f, ForceMode.VelocityChange);
                        limb.AddTorque(Sphere() * 7f, ForceMode.VelocityChange);
                        break;
                }
            }
        }

        /// <summary>Velocidad (m/s) con la que cada mitad se aparta de la otra al partirse de arriba abajo.</summary>
        private const float HalfPart = 0.35f;

        /// <summary>Giro (rad/s) con el que cada mitad se vence hacia fuera, sobre los pies.</summary>
        private const float HalfTopple = 1.3f;

        private int _half;
        private Mesh _halfMesh;
        private readonly List<Collider> _halfHidden = new List<Collider>();

        /// <summary>
        /// La cabeza de media persona, a su tamaño. La bola de siempre no llega a la coronilla, y tumbado de lado, sin el otro
        /// hombro, la cabeza cuelga y se hundía en el suelo. Se crea con la primera mitad y se apaga al volver a estar entero.
        /// </summary>
        private CapsuleCollider _halfHead;

        /// <summary>
        /// Lo deja en media persona: la mitad derecha (<paramref name="side"/> 1) o la izquierda (-1), cortada por el plano
        /// que pasa por la columna (ver <see cref="CrowdHalfMesh"/>). La otra mitad es otro muñeco igual, en la misma pose,
        /// con la mitad contraria. El brazo y la pierna del otro lado se quedan sin collider (no se ven: no pueden apoyar
        /// el cuerpo) y la mitad se vence hacia su lado y se aparta. Llamar justo después de <see cref="Activate"/> y
        /// <see cref="ApplyImpact"/>.
        /// </summary>
        public bool Halve(int side, uint seed)
        {
            if (side == 0 || IsBroken || _body == null || _body.sharedMesh == null || _skeleton == null)
            {
                return false;
            }

            Mesh half = CrowdHalfMesh.Get(_body.sharedMesh, _meshBones, _skeleton, _forwardInMesh, side);
            if (half == null)
            {
                return false;
            }

            _half = side > 0 ? 1 : -1;
            _halfMesh = half;
            _cutSource = _body.sharedMesh;
            _cutWholeMaterial = _body.sharedMaterial;
            _body.sharedMesh = half;
            _body.sharedMaterial = CutMaterial(_cutWholeMaterial);
            ShowBody();

            // Los miembros de la mitad que no está: sin collider.
            int hidden = _half > 0
                ? DismemberPlan.Bit(CutJoint.LeftShoulder) | DismemberPlan.Bit(CutJoint.LeftElbow) | DismemberPlan.Bit(CutJoint.LeftHip) | DismemberPlan.Bit(CutJoint.LeftKnee)
                : DismemberPlan.Bit(CutJoint.RightShoulder) | DismemberPlan.Bit(CutJoint.RightElbow) | DismemberPlan.Bit(CutJoint.RightHip) | DismemberPlan.Bit(CutJoint.RightKnee);
            foreach (Collider piece in GetComponentsInChildren<Collider>())
            {
                int joint = piece.attachedRigidbody != null ? _skeleton.JointOf(piece.attachedRigidbody) : -1;
                if (piece.enabled && joint >= 0 && (hidden & (1 << joint)) != 0)
                {
                    piece.enabled = false;
                    _halfHidden.Add(piece);
                }
            }

            if (head != null && CrowdHalfMesh.TryGetHead(half, out Vector3 headCenter, out float headRadius, out float headHeight))
            {
                if (_halfHead == null)
                {
                    _halfHead = head.gameObject.AddComponent<CapsuleCollider>();
                    _halfHead.direction = 1;
                }

                _halfHead.center = headCenter;
                _halfHead.radius = headRadius;
                _halfHead.height = headHeight;
                _halfHead.enabled = true;
            }

            // Se vence hacia fuera girando sobre los pies (cada pieza con la velocidad de ese giro) y se aparta un poco.
            var random = new Unity.Mathematics.Random(seed | 1u);
            Vector3 outward = transform.right * _half;
            Vector3 pivot = transform.position;
            Vector3 spin = Vector3.Cross(Vector3.up, outward) * (HalfTopple * random.NextFloat(0.85f, 1.2f))
                           + transform.forward * (random.NextFloat(-0.4f, 0.4f) * _half);
            Vector3 part = outward * (HalfPart * random.NextFloat(0.8f, 1.2f)) + Vector3.up * 0.4f;
            foreach (Rigidbody body in bodies)
            {
                if (body == null || body.isKinematic || body == hat)
                {
                    continue;
                }

                body.AddForce(part + Vector3.Cross(spin, body.worldCenterOfMass - pivot), ForceMode.VelocityChange);
            }

            return true;
        }

        /// <summary>
        /// Partido de arriba abajo: el centro de la sección a la altura del pecho y hacia dónde mira (sale del cuerpo por
        /// el corte), en el mundo. False si no es media persona. Para pruebas.
        /// </summary>
        public bool TryGetHalfSection(out Vector3 center, out Vector3 outward)
        {
            center = outward = Vector3.zero;
            if (_half == 0 || _body == null || !CrowdHalfMesh.TryGetSection(_halfMesh, out Vector3 point, out Vector3 normal, out int bone)
                || bone < 0 || bone >= _meshBones.Length || _meshBones[bone] == null)
            {
                return false;
            }

            Matrix4x4 toWorld = _meshBones[bone].localToWorldMatrix * _halfMesh.bindposes[bone];
            center = toWorld.MultiplyPoint3x4(point);
            outward = toWorld.MultiplyVector(normal).normalized;
            return true;
        }

        /// <summary>El cuerpo con física más cercano a un punto (para el corte del búmeran).</summary>
        private Rigidbody NearestBody(Vector3 point)
        {
            Rigidbody nearest = null;
            float best = float.MaxValue;
            foreach (Rigidbody body in bodies)
            {
                if (body == null || body == hat || !body.TryGetComponent(out Collider shape) || !shape.enabled)
                {
                    continue;
                }

                float distance = (shape.ClosestPoint(point) - point).sqrMagnitude;
                if (distance < best)
                {
                    best = distance;
                    nearest = body;
                }
            }

            return nearest;
        }

        /// <summary>Vuelve a estar entero (al reutilizar el muñeco). Con el objeto desactivado y en pose T.</summary>
        private void RestoreCuts()
        {
            HideCutStumps();
            foreach ((GameObject bone, WaistJoint copy) in _brokenJoints)
            {
                if (bone != null && !bone.TryGetComponent(out CharacterJoint _))
                {
                    copy.AddTo(bone);
                }
            }

            _brokenJoints.Clear();
            foreach (Collider piece in _halfHidden)
            {
                if (piece != null)
                {
                    piece.enabled = true;
                }
            }

            _halfHidden.Clear();
            if (_halfHead != null)
            {
                _halfHead.enabled = false;
            }

            if (_half != 0)
            {
                _half = 0;
                _body.sharedMaterial = _cutWholeMaterial;
                if (_cutSource != null && _body.sharedMesh == _halfMesh)
                {
                    _body.sharedMesh = _cutSource; // Si nadie la ha vestido con otra (Dress), la de siempre.
                }

                _halfMesh = null;
                _cutSource = null;
                return;
            }

            if (_plan.IsEmpty)
            {
                return;
            }

            _plan = default;
            _body.sharedMaterial = _cutWholeMaterial;
            if (_cutSource != null && _cut != null && _body.sharedMesh == _cut.Mesh)
            {
                _body.sharedMesh = _cutSource; // Si nadie la ha vestido con otra (Dress), la de siempre.
            }

            _cut = null;
            _cutSource = null;
        }

        private static Material CutMaterial(Material whole)
        {
            if (!CutMaterials.TryGetValue(whole, out Material open) || open == null)
            {
                open = new Material(whole) { name = whole.name + " (cortado)" };
                open.SetFloat(CullId, 0f); // Por las aberturas de la ropa se ve la cara de dentro.
                open.EnableKeyword(CapsKeyword); // Las tapas de los cortes, pintadas como una sección.
                CutMaterials[whole] = open;
            }

            return open;
        }

        /// <summary>
        /// Un hueso por cada lado de cada corte: en el trozo que se suelta y en el muñón (la cabeza y el cuello del tronco,
        /// el brazo y el hombro...). El del torso, a la medida de su sección; el de un miembro, algo más grande que su corte.
        /// </summary>
        private void ShowCutStumps()
        {
            HideCutStumps();
            if (_cut == null)
            {
                return;
            }

            Transform[] bones = _meshBones;
            for (int i = 0; i < _cut.Caps.Count; i++)
            {
                CutCap cap = _cut.Caps[i];
                if (!cap.Primary || cap.Bone < 0 || cap.Bone >= bones.Length || bones[cap.Bone] == null)
                {
                    continue;
                }

                CapToWorld(cap, out Vector3 center, out Vector3 right, out Vector3 front, out Vector3 outward);
                float scale = cap.Joint == (int)CutJoint.Waist ? 1f : LimbBoneScale;
                if (cap.Joint >= (int)CutJoint.LeftHip && _skeleton.Child[cap.Joint] != null && _skeleton.Tip[cap.Joint] != null)
                {
                    float longest = Vector3.Distance(_skeleton.Child[cap.Joint].position, _skeleton.Tip[cap.Joint].position) * LegBoneMax;
                    float size = Mathf.Min(right.magnitude, front.magnitude) * scale;
                    scale *= Mathf.Min(1f, longest / Mathf.Max(size, 1e-5f));
                }

                if (_cutStumpsShown == _cutStumps.Count)
                {
                    _cutStumps.Add(new CrowdStump(transform, _cutWholeMaterial, BodyLayer));
                    _stumpCaps.Add(-1);
                }

                _stumpCaps[_cutStumpsShown] = i;
                Transform joint = cap.Number > 0 ? _skeleton.Child[cap.Number - 1] : hips;
                _cutStumps[_cutStumpsShown++].Show(bones[cap.Bone], center, right * scale, front * scale, outward, cap.Number, joint, _look);
            }
        }

        /// <summary>
        /// Los huesos que asoman saltan con su trozo aunque se esté doblando (ver <see cref="CrowdStump.Follow"/>). Solo hace falta mientras
        /// haya una explosión levantando a los muertos.
        /// </summary>
        public void FollowCutStumps()
        {
            for (int i = 0; i < _cutStumpsShown; i++)
            {
                _cutStumps[i].Follow();
            }
        }

        private void HideCutStumps()
        {
            for (int i = 0; i < _cutStumpsShown; i++)
            {
                _cutStumps[i].Hide();
            }

            _cutStumpsShown = 0;
        }

        /// <summary>Una tapa en el mundo, con su hueso en la postura de ahora.</summary>
        private void CapToWorld(CutCap cap, out Vector3 center, out Vector3 right, out Vector3 front, out Vector3 outward)
        {
            Matrix4x4 toWorld = _meshBones[cap.Bone].localToWorldMatrix * _cut.Mesh.bindposes[cap.Bone];
            center = toWorld.MultiplyPoint3x4(cap.Center);
            right = toWorld.MultiplyVector(cap.Right);
            front = toWorld.MultiplyVector(cap.Front);
            outward = toWorld.MultiplyVector(cap.Outward).normalized;
        }

        /// <summary>
        /// El centro de un corte en el mundo y hacia dónde sale: del trozo que se suelta (<paramref name="childSide"/>) o
        /// del muñón. False si esa articulación no está cortada. Para pruebas.
        /// </summary>
        public bool TryGetCut(CutJoint joint, bool childSide, out Vector3 center, out Vector3 outward) =>
            TryGetCap(joint, childSide, out center, out outward);

        /// <summary>La tapa principal de un lado de un corte, en el mundo. False si ese corte no está.</summary>
        private bool TryGetCap(CutJoint joint, bool childSide, out Vector3 center, out Vector3 outward)
        {
            center = outward = Vector3.zero;
            if (_cut == null || !_plan.Has(joint))
            {
                return false;
            }

            foreach (CutCap cap in _cut.Caps)
            {
                if (cap.Primary && cap.Joint == (int)joint && cap.ChildSide == childSide)
                {
                    CapToWorld(cap, out center, out _, out _, out outward);
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Partido por la cintura: dónde está cada mitad (media de sus piezas, corrida hacia el corte, que es por donde
        /// sangra) y la velocidad (m/s) de la que más se mueve. False si no está partido así.
        /// </summary>
        public bool HalfCenters(out Vector3 lower, out Vector3 upper, out float speed)
        {
            lower = upper = Vector3.zero;
            speed = 0f;
            if (!IsSplit || chest == null)
            {
                return false;
            }

            Vector3 lowerVelocity = Vector3.zero;
            Vector3 upperVelocity = Vector3.zero;
            int lowerCount = 0;
            int upperCount = 0;
            Transform top = chest.transform;
            foreach (Rigidbody body in bodies)
            {
                if (body.transform.IsChildOf(top))
                {
                    upper += body.worldCenterOfMass;
                    upperVelocity += body.linearVelocity;
                    upperCount++;
                }
                else
                {
                    lower += body.worldCenterOfMass;
                    lowerVelocity += body.linearVelocity;
                    lowerCount++;
                }
            }

            if (lowerCount == 0 || upperCount == 0)
            {
                return false;
            }

            lower /= lowerCount;
            upper /= upperCount;
            speed = Mathf.Max(lowerVelocity.magnitude / lowerCount, upperVelocity.magnitude / upperCount);
            if (TryGetCap(CutJoint.Waist, false, out Vector3 lowerCut, out _))
            {
                lower = Vector3.Lerp(lower, lowerCut, CutPoolBias);
            }

            if (TryGetCap(CutJoint.Waist, true, out Vector3 upperCut, out _))
            {
                upper = Vector3.Lerp(upper, upperCut, CutPoolBias);
            }

            return true;
        }

        /// <summary>Centro del corte de la cintura en una mitad y hacia dónde mira (sale del cuerpo por el corte). Para pruebas.</summary>
        public bool TryGetSection(bool upperHalf, out Vector3 center, out Vector3 outward)
        {
            return TryGetCap(CutJoint.Waist, upperHalf, out center, out outward);
        }

        /// <summary>Qué se ha cortado y cuántas tapas y huesos tiene, para pruebas.</summary>
        public string DebugSection()
        {
            if (_plan.IsEmpty || _cut == null)
            {
                return "entero";
            }

            int primary = 0;
            foreach (CutCap cap in _cut.Caps)
            {
                primary += cap.Primary ? 1 : 0;
            }

            return $"{_plan}; {_cut.Caps.Count} tapas, {_cutStumpsShown} huesos ({primary} principales); malla {_cut.Mesh.name}, {_cut.Mesh.vertexCount} vértices";
        }


        /// <summary>Lo que hace falta para volver a poner la articulación de la cintura tal como la dejó el editor.</summary>
        private sealed class WaistJoint
        {
            private readonly Rigidbody _connectedBody;
            private readonly Vector3 _anchor;
            private readonly Vector3 _axis;
            private readonly Vector3 _swingAxis;
            private readonly bool _autoConnectedAnchor;
            private readonly Vector3 _connectedAnchor;
            private readonly SoftJointLimit _lowTwist;
            private readonly SoftJointLimit _highTwist;
            private readonly SoftJointLimit _swing1;
            private readonly SoftJointLimit _swing2;
            private readonly SoftJointLimitSpring _twistSpring;
            private readonly SoftJointLimitSpring _swingSpring;
            private readonly bool _projection;
            private readonly float _projectionDistance;
            private readonly float _projectionAngle;
            private readonly bool _collision;
            private readonly bool _preprocessing;
            private readonly float _massScale;
            private readonly float _connectedMassScale;

            public WaistJoint(CharacterJoint joint)
            {
                _connectedBody = joint.connectedBody;
                _anchor = joint.anchor;
                _axis = joint.axis;
                _swingAxis = joint.swingAxis;
                _autoConnectedAnchor = joint.autoConfigureConnectedAnchor;
                _connectedAnchor = joint.connectedAnchor;
                _lowTwist = joint.lowTwistLimit;
                _highTwist = joint.highTwistLimit;
                _swing1 = joint.swing1Limit;
                _swing2 = joint.swing2Limit;
                _twistSpring = joint.twistLimitSpring;
                _swingSpring = joint.swingLimitSpring;
                _projection = joint.enableProjection;
                _projectionDistance = joint.projectionDistance;
                _projectionAngle = joint.projectionAngle;
                _collision = joint.enableCollision;
                _preprocessing = joint.enablePreprocessing;
                _massScale = joint.massScale;
                _connectedMassScale = joint.connectedMassScale;
            }

            public CharacterJoint AddTo(GameObject bone)
            {
                var joint = bone.AddComponent<CharacterJoint>();
                joint.autoConfigureConnectedAnchor = _autoConnectedAnchor;
                joint.anchor = _anchor;
                joint.axis = _axis;
                joint.swingAxis = _swingAxis;
                joint.connectedBody = _connectedBody;
                if (!_autoConnectedAnchor)
                {
                    joint.connectedAnchor = _connectedAnchor;
                }

                joint.lowTwistLimit = _lowTwist;
                joint.highTwistLimit = _highTwist;
                joint.swing1Limit = _swing1;
                joint.swing2Limit = _swing2;
                joint.twistLimitSpring = _twistSpring;
                joint.swingLimitSpring = _swingSpring;
                joint.enableProjection = _projection;
                joint.projectionDistance = _projectionDistance;
                joint.projectionAngle = _projectionAngle;
                joint.enableCollision = _collision;
                joint.enablePreprocessing = _preprocessing;
                joint.massScale = _massScale;
                joint.connectedMassScale = _connectedMassScale;
                return joint;
            }
        }

        private void SetKinematic(bool kinematic)
        {
            foreach (Rigidbody body in bodies)
            {
                if (!kinematic)
                {
                    body.isKinematic = false;
                    continue;
                }

                if (!body.isKinematic)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }

                body.isKinematic = true;
            }
        }

        /// <summary>Muestras de cada clip que se guardan (más una, el final): de sobra para un cuerpo que se desploma.</summary>
        private const int PoseSamples = 64;

        /// <summary>
        /// Poses ya muestreadas, por clip, muestra y número de huesos (todos los muñecos salen del mismo prefab). Muestrear
        /// con el Animator creaba un PlayableGraph por muerto: con una granada que tumba a veinte, se notaba el parón.
        /// </summary>
        private static readonly Dictionary<(AnimationClip, int, int), (Vector3[] Positions, Quaternion[] Rotations)> Poses =
            new Dictionary<(AnimationClip, int, int), (Vector3[], Quaternion[])>();

        /// <summary>
        /// Pone los huesos (que ya están en pose T) en la pose del clip en <paramref name="progress"/> (0..1), con la
        /// muestra guardada más cercana. La primera vez la muestrea con <see cref="SamplePose"/> y la guarda.
        /// </summary>
        private void ApplyPose(AnimationClip clip, float progress)
        {
            int sample = Mathf.Clamp(Mathf.RoundToInt(progress * PoseSamples), 0, PoseSamples);
            var key = (clip, sample, _bones.Length);
            if (Poses.TryGetValue(key, out (Vector3[] Positions, Quaternion[] Rotations) pose))
            {
                for (int i = 0; i < _bones.Length; i++)
                {
                    _bones[i].SetLocalPositionAndRotation(pose.Positions[i], pose.Rotations[i]);
                }

                _dolls?.Fit(_doll, clip, sample, _meshBones, bodies);
                return;
            }

            SamplePose(clip, sample / (float)PoseSamples * clip.length);
            pose = (new Vector3[_bones.Length], new Quaternion[_bones.Length]);
            for (int i = 0; i < _bones.Length; i++)
            {
                _bones[i].GetLocalPositionAndRotation(out pose.Positions[i], out pose.Rotations[i]);
            }

            Poses[key] = pose;
            _dolls?.Fit(_doll, clip, sample, _meshBones, bodies);
        }

        /// <summary>Pone los huesos en la pose del clip en el instante dado (sin controlador de animación).</summary>
        private void SamplePose(AnimationClip clip, float time)
        {
            if (animator == null || clip == null)
            {
                return;
            }

            // El clip de Mixamo trae curvas en el objeto raíz: al evaluarlo lo devuelve al origen del
            // mundo. Se guarda la colocación de la raíz y se restaura después.
            Transform root = transform;
            Vector3 rootPosition = root.localPosition;
            Quaternion rootRotation = root.localRotation;
            Vector3 rootScale = root.localScale;

            animator.enabled = true;
            PlayableGraph graph = PlayableGraph.Create("CrowdRagdollPose");
            try
            {
                graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                var output = AnimationPlayableOutput.Create(graph, "Pose", animator);
                var clipPlayable = AnimationClipPlayable.Create(graph, clip);
                clipPlayable.SetApplyFootIK(false);
                clipPlayable.SetTime(time);
                output.SetSourcePlayable(clipPlayable);
                graph.Evaluate(0f);
            }
            finally
            {
                graph.Destroy();
                root.localPosition = rootPosition;
                root.localRotation = rootRotation;
                root.localScale = rootScale;
            }
        }
    }
}
