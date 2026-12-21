using System.Collections.Generic;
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

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int LookId = Shader.PropertyToID("_Look");
        private static readonly int GreyId = Shader.PropertyToID("_Grey");
        private static readonly int CutId = Shader.PropertyToID("_Cut");
        private static readonly int SectionId = Shader.PropertyToID("_Section");
        private static readonly int SectionRightId = Shader.PropertyToID("_SectionRight");
        private static readonly int SectionFrontId = Shader.PropertyToID("_SectionFront");
        private static readonly int[] SectionRimIds =
        {
            Shader.PropertyToID("_SectionRim0"), Shader.PropertyToID("_SectionRim1"),
            Shader.PropertyToID("_SectionRim2"), Shader.PropertyToID("_SectionRim3"),
        };
        private static readonly int[] SectionSkinIds =
        {
            Shader.PropertyToID("_SectionSkin0"), Shader.PropertyToID("_SectionSkin1"),
            Shader.PropertyToID("_SectionSkin2"), Shader.PropertyToID("_SectionSkin3"),
        };
        private static readonly int[] SectionClothIds =
        {
            Shader.PropertyToID("_SectionCloth0"), Shader.PropertyToID("_SectionCloth1"),
            Shader.PropertyToID("_SectionCloth2"), Shader.PropertyToID("_SectionCloth3"),
        };
        private const string SectionKeyword = "_CROWD_SECTION";
        private const string CapsKeyword = "_CROWD_CAPS";
        private static readonly int CullId = Shader.PropertyToID("_Cull");
        private static readonly int DeathTintId = Shader.PropertyToID("_CrowdDeathTint");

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
        private bool _wearsHat;
        private bool _hasHat = true;
        private float _hatTime;

        /// <summary>Segundos que tarda una pieza suelta (sombrero, gafas) en pasar de su color al gris de los muertos.</summary>
        private const float LooseGreyTime = 0.9f;

        // Lo último que pidió SetTint para el cuerpo: las piezas sueltas salen volando con eso.
        private Color _lastTint;
        private Vector4 _lastGrey;
        private Vector4 _lastCut;

        private readonly LooseGrey _hatGrey = new LooseGrey();
        private readonly LooseGrey _glassesGrey = new LooseGrey();

        /// <summary>
        /// Pieza tocada por la Muerte que sale volando: si no, se quedaría fuera de la mancha con su color hasta que el
        /// cuerpo acabase y luego cambiaría de golpe. Se lleva la mancha pegada y pasa ella sola al gris poco a poco.
        /// </summary>
        private sealed class LooseGrey
        {
            public Renderer Renderer;
            public bool Active;
            private Transform _piece;
            private float _start;
            private Color _startTint;
            private Vector3 _inkLocal;
            private Vector3 _cutLocal;
            private float _radius;

            public void Begin(Transform piece, Color tint, Vector4 grey, Vector4 cut)
            {
                Active = grey.w > 0f; // Sin toque el cuerpo ya pasa al gris poco a poco: nada que hacer.
                if (!Active)
                {
                    return;
                }

                _piece = piece;
                _start = Time.time;
                _startTint = tint;
                _inkLocal = piece.InverseTransformPoint(grey);
                _radius = grey.w;
                _touched = cut.w > AgentCut.TouchMode - 0.5f;
                _cutLocal = cut.w > 0f && !_touched ? piece.InverseTransformDirection(cut) : Vector3.zero;
            }

            /// <summary>Lo tocó el dedo: la pieza también pasa entera al gris, sin mancha (ver <see cref="AgentCut.TouchMode"/>).</summary>
            private bool _touched;

            public void Tint(Color bodyTint, Vector4 bodyGrey, out Color tint, out Vector4 grey, out Vector4 cut)
            {
                float t = Mathf.Clamp01((Time.time - _start) / LooseGreyTime);
                Color deathTint = Shader.GetGlobalVector(DeathTintId);
                tint = Color.LerpUnclamped(_startTint, deathTint, t * t * (3f - 2f * t));
                if (bodyGrey.w > 0f)
                {
                    _radius = bodyGrey.w; // Sigue abriéndose al ritmo del cuerpo.
                }

                Vector3 point = _piece.TransformPoint(_inkLocal);
                grey = new Vector4(point.x, point.y, point.z, _radius);
                Vector3 normal = _piece.TransformDirection(_cutLocal);
                cut = _touched ? new Vector4(0f, 0f, 0f, AgentCut.TouchMode)
                    : _cutLocal != Vector3.zero ? new Vector4(normal.x, normal.y, normal.z, 1f) : Vector4.zero;
                if (t >= 1f && bodyGrey.w <= 0f)
                {
                    // Ya gris entero y el cuerpo también: vuelve a lo normal.
                    Active = false;
                    tint = bodyTint;
                    grey = Vector4.zero;
                    cut = Vector4.zero;
                }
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

        // Copia fija del cuerpo ya parado: se dibuja sin calcular huesos.
        private MeshRenderer[] _stillRenderers;
        private Mesh[] _stillMeshes;
        private bool _still;

        private MaterialPropertyBlock _properties;
        private Transform[] _bones;
        private Vector3[] _bindPositions;
        private Quaternion[] _bindRotations;
        private bool _initialized;

        public Rigidbody[] Bodies => bodies;
        public Transform Hips => hips;
        public Rigidbody Chest => chest;
        public bool IsSimulating { get; private set; }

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
            _properties = new MaterialPropertyBlock();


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

            // Sin recalcular la malla fuera de cámara: sus límites son una caja fija alrededor de la cadera (ver Activate).
            PrepareSplit(); // Antes de lo de abajo: la mitad de arriba es un renderer más.
            _shadowModes = new UnityEngine.Rendering.ShadowCastingMode[renderers.Length];
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] == null)
                {
                    continue;
                }

                _shadowModes[i] = renderers[i].shadowCastingMode;
                if (renderers[i] is SkinnedMeshRenderer skinned && hips != null)
                {
                    skinned.updateWhenOffscreen = false;
                    skinned.rootBone = hips;
                }
            }

            if (hat != null && head != null)
            {
                _hatOffset = head.InverseTransformPoint(hat.transform.position);
                _hatTurn = Quaternion.Inverse(head.rotation) * hat.transform.rotation;
                _headUp = head.InverseTransformDirection(transform.up);
            }

            if (hat != null)
            {
                _hatGrey.Renderer = hat.GetComponent<Renderer>();
            }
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
            _properties ??= new MaterialPropertyBlock();
            PrepareGlasses(glasses); // Antes de los colores: también son suyos.
            foreach (Renderer part in renderers)
            {
                if (part is SkinnedMeshRenderer skinned && skinned != _upper)
                {
                    skinned.sharedMesh = body;
                }

                part.GetPropertyBlock(_properties);
                _properties.SetFloat(LookId, look);
                part.SetPropertyBlock(_properties);
            }

            if (hat != null)
            {
                _hasHat = hatMesh != null;
                hat.gameObject.SetActive(_hasHat);
                if (_hasHat)
                {
                    hat.GetComponent<MeshFilter>().sharedMesh = hatMesh;
                }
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
                holder.AddComponent<MeshFilter>();
                var meshRenderer = holder.AddComponent<MeshRenderer>();
                meshRenderer.sharedMaterial = BaseMaterial;
                holder.AddComponent<BoxCollider>();
                _glasses = holder.AddComponent<Rigidbody>();
                _glasses.isKinematic = true;
                _glasses.mass = 0.1f;
                _glasses.angularDamping = 0.6f;
                _glasses.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                System.Array.Resize(ref renderers, renderers.Length + 1);
                renderers[renderers.Length - 1] = meshRenderer;
                _glassesGrey.Renderer = meshRenderer;
            }

            _glassesBone = System.Array.Find(renderers, part => part is SkinnedMeshRenderer) is SkinnedMeshRenderer skinned
                ? skinned.bones[piece.Bone] : head;
            _glasses.GetComponent<MeshFilter>().sharedMesh = piece.Mesh;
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
            SetDormant(false);
            HideShadowsFar(false);
            ShowStill(false);
            enabled = true;
            SetFarPhysics(false); // Freeze le quita la interpolación; el sistema se la vuelve a quitar si cae lejos.

            // Las articulaciones guardan sus anclajes y su pose de referencia al activarse el objeto.
            // Por eso se activa ya con la escala definitiva y en pose T: si se escalara después,
            // los anclajes quedarían a la escala anterior y la física estiraría los huesos.
            gameObject.SetActive(false);
            Transform root = transform;
            root.SetPositionAndRotation(feet, rotation);
            root.localScale = Vector3.one * (heightScale * Mathf.Max(agentScale, 0.01f));
            RestoreBindPose();
            Unsplit(); // En pose T y desactivado: la cintura vuelve a unirse con sus anclajes de siempre.
            Unshatter(); // Igual con las demás articulaciones, si salió en trozos.
            SetKinematic(true);
            gameObject.SetActive(true);
            FitBounds();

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
                SamplePose(clip, progress * clip.length);
                if (hips != null)
                {
                    // La malla de la multitud anda en el sitio y con el pivote entre los pies: se quita lo mismo aquí,
                    // en el espacio de la raíz (los huesos del modelo tienen sus propios ejes).
                    Vector3 local = root.InverseTransformPoint(hips.position);
                    hips.position = root.TransformPoint(local - modelOrigin - modelDrift * drifted);
                }
            }

            if (animator != null)
            {
                animator.enabled = false; // A partir de aquí manda la física.
            }

            Physics.SyncTransforms();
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
            SetTint(linearTint);
            IsSimulating = true;
            _driftSampled = false;
            _wearsHat = hat != null && _hasHat && head != null;
            _hatTime = 0f;
            if (_wearsHat)
            {
                hat.isKinematic = true;
                hat.interpolation = RigidbodyInterpolation.None;
                WearHat();
            }

            _wearsGlasses = _glassesPiece != null;
            _glassesTime = 0f;
            if (_wearsGlasses)
            {
                _glasses.isKinematic = true;
                _glasses.interpolation = RigidbodyInterpolation.None;
                _glasses.GetComponent<Collider>().enabled = false; // Dentro de la cabeza la empujarían.
                WearGlasses();
            }
        }

        /// <summary>Metros de la caja de cada malla alrededor de la cadera: cabe el cuerpo estirado en cualquier postura.</summary>
        private const float BoundsSize = 2.6f;

        private UnityEngine.Rendering.ShadowCastingMode[] _shadowModes;

        /// <summary>La caja de dibujo sigue a la cadera: así no hace falta deformar la malla cuando no se ve.</summary>
        private void FitBounds()
        {
            if (hips == null)
            {
                return;
            }

            Vector3 scale = hips.lossyScale;
            float size = BoundsSize / Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z), 1e-4f);
            foreach (Renderer part in renderers)
            {
                if (part is SkinnedMeshRenderer skinned)
                {
                    skinned.localBounds = new Bounds(Vector3.zero, Vector3.one * size);
                }
            }
        }

        /// <summary>
        /// Sombra del cuerpo mientras cae (cuesta mucho con huesos: la deja solo a los más cercanos
        /// <see cref="CrowdRagdollSystem"/>). Quieto en el suelo siempre la tiene.
        /// </summary>
        private bool _farShadowless;
        private readonly List<Renderer> _shadowless = new List<Renderer>();
        private readonly List<UnityEngine.Rendering.ShadowCastingMode> _shadowlessModes = new List<UnityEngine.Rendering.ShadowCastingMode>();

        /// <summary>
        /// Cuerpo quieto y lejos: sin sombra. Tumbado, su sombra queda casi debajo de él y de lejos no se distingue, pero
        /// cada uno contaba en el dibujado de las sombras. Solo se llama con el cuerpo congelado (ver <see cref="Freeze"/>);
        /// al soltarlo o reutilizarlo vuelve a tener la suya.
        /// </summary>
        public void HideShadowsFar(bool hide)
        {
            if (hide == _farShadowless)
            {
                return;
            }

            _farShadowless = hide;
            if (hide)
            {
                foreach (Renderer piece in GetComponentsInChildren<Renderer>())
                {
                    if (piece.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off)
                    {
                        _shadowless.Add(piece);
                        _shadowlessModes.Add(piece.shadowCastingMode);
                        piece.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    }
                }

                return;
            }

            for (int i = 0; i < _shadowless.Count; i++)
            {
                if (_shadowless[i] != null)
                {
                    _shadowless[i].shadowCastingMode = _shadowlessModes[i];
                }
            }

            _shadowless.Clear();
            _shadowlessModes.Clear();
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
        /// cuerpos cayendo a la vez, al disparar balas malditas, es lo que más pesa.
        /// </summary>
        public void SetFarPhysics(bool far)
        {
            // Freeze quita la interpolación por su cuenta: se mira el hueso, no lo último que se pidió aquí.
            RigidbodyInterpolation mode = far ? RigidbodyInterpolation.None : RigidbodyInterpolation.Interpolate;
            int iterations = far ? FarSolverIterations : NearSolverIterations;
            if (bodies.Length == 0 || (bodies[0].interpolation == mode && bodies[0].solverIterations == iterations))
            {
                return;
            }

            foreach (Rigidbody body in bodies)
            {
                body.interpolation = mode;
                body.solverIterations = far ? FarSolverIterations : NearSolverIterations;
                body.solverVelocityIterations = far ? FarSolverVelocityIterations : NearSolverVelocityIterations;
            }
        }

        private bool _dormant;
        private readonly List<Collider> _dormantColliders = new List<Collider>();

        /// <summary>
        /// Cuerpo quieto y muy lejos: sin colliders, así PhysX no lo tiene en cuenta. Solo se apagan los de piezas
        /// cinemáticas (los huesos congelados, lo que lleva puesto): un sombrero caído sigue siendo físico y, sin collider,
        /// atravesaría el suelo. Las explosiones lo encuentran por su posición y lo despiertan (<see cref="Unfreeze"/>).
        /// </summary>
        public void SetDormant(bool dormant)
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
                    if (piece.enabled && (piece.attachedRigidbody == null || piece.attachedRigidbody.isKinematic))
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

        public void CastShadows(bool cast)
        {
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] is SkinnedMeshRenderer skinned && _shadowModes != null)
                {
                    skinned.shadowCastingMode = cast ? _shadowModes[i] : UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }
        }

        private void LateUpdate()
        {
            if (_wearsGlasses)
            {
                WearGlasses();
                _glassesTime += Time.deltaTime;
                if (head.TransformDirection(_headUp).y < GlassesFallTilt || _glassesTime > GlassesMaxWearTime)
                {
                    DropGlasses();
                }
            }

            if (_wearsHat)
            {
                WearHat();
                _hatTime += Time.deltaTime;
                if (head.TransformDirection(_headUp).y < HatFallTilt || _hatTime > HatMaxWearTime)
                {
                    DropHat();
                }
            }

            if (_still && !_wearsHat && !_wearsGlasses)
            {
                enabled = false; // Congelado y sin nada puesto: hasta que lo despierten (Unfreeze) o se reutilice (Activate).
            }
        }

        private void WearHat()
        {
            hat.transform.SetPositionAndRotation(head.TransformPoint(_hatOffset), head.rotation * _hatTurn);
        }

        private void WearGlasses()
        {
            Transform loose = _glasses.transform;
            loose.SetPositionAndRotation(_glassesBone.TransformPoint(_glassesPiece.Center), _glassesBone.rotation);
            loose.localScale = Vector3.one * (_glassesBone.lossyScale.y / Mathf.Max(transform.lossyScale.y, 1e-5f));
        }

        /// <summary>Las gafas se escurren hacia delante de la cara y caen dando vueltas.</summary>
        private void DropGlasses()
        {
            _wearsGlasses = false;
            _glasses.position = _glasses.transform.position;
            _glasses.rotation = _glasses.transform.rotation;
            _glasses.interpolation = RigidbodyInterpolation.Interpolate;
            _glasses.isKinematic = false;
            var box = _glasses.GetComponent<Collider>();
            box.enabled = true;
            foreach (Collider skull in _glassesBone.GetComponentsInChildren<Collider>())
            {
                Physics.IgnoreCollision(box, skull); // Las patillas la rodean: si chocaran, saldrían disparadas.
            }

            Vector3 up = head.TransformDirection(_headUp);
            Vector3 ahead = Vector3.ProjectOnPlane(_glasses.worldCenterOfMass - head.position, up).normalized;
            Vector3 carried = chest != null ? chest.linearVelocity : Vector3.zero;
            _glasses.linearVelocity = carried * 1.15f + ahead * Random.Range(0.9f, 1.6f) + Vector3.up * Random.Range(0.6f, 1.4f)
                + Random.insideUnitSphere * 0.4f;
            _glasses.angularVelocity = Random.insideUnitSphere * 8f;
            _glassesGrey.Begin(_glasses.transform, _lastTint, _lastGrey, _lastCut);
        }

        /// <summary>El sombrero salta de la cabeza con lo que llevaba el cuerpo y un poco de giro.</summary>
        private void DropHat()
        {
            _wearsHat = false;
            hat.position = hat.transform.position;
            hat.rotation = hat.transform.rotation;
            hat.interpolation = RigidbodyInterpolation.Interpolate;
            hat.isKinematic = false;
            Vector3 carried = chest != null ? chest.linearVelocity : Vector3.zero;
            hat.linearVelocity = carried * 1.3f + Vector3.up * Random.Range(1.2f, 2.4f) + Random.insideUnitSphere * 0.6f;
            hat.angularVelocity = Random.insideUnitSphere * 7f;
            _hatGrey.Begin(hat.transform, _lastTint, _lastGrey, _lastCut);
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

        private static readonly RaycastHit[] AirHits = new RaycastHit[8];

        /// <summary>
        /// ¿Alguna pieza está en el aire (nada suyo no, otra cosa: suelo, mueble, otro cuerpo) a menos de
        /// <paramref name="clearance"/> m por debajo? Lanzado hacia arriba por una granada, en lo más alto del vuelo el
        /// cuerpo apenas se desplaza entre dos muestras de <see cref="DriftSinceSample"/> y se daba por quieto: se
        /// congelaba flotando en el cielo.
        /// </summary>
        public bool IsAirborne(float clearance)
        {
            foreach (Rigidbody piece in bodies)
            {
                if (piece == null)
                {
                    continue;
                }

                Vector3 from = piece.worldCenterOfMass;
                int count = Physics.RaycastNonAlloc(from, Vector3.down, AirHits, clearance, Physics.AllLayers, QueryTriggerInteraction.Ignore);
                bool supported = false;
                for (int i = 0; i < count && !supported; i++)
                {
                    Rigidbody owner = AirHits[i].rigidbody;
                    supported = owner == null || System.Array.IndexOf(bodies, owner) < 0;
                }

                if (!supported)
                {
                    return true;
                }
            }

            return false;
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

        /// <summary>Centro del cuerpo (media de las piezas) y velocidad (m/s) a la que se mueve.</summary>
        public Vector3 Center(out float speed)
        {
            Vector3 position = Vector3.zero;
            Vector3 velocity = Vector3.zero;
            foreach (Rigidbody body in bodies)
            {
                position += body.worldCenterOfMass;
                velocity += body.linearVelocity;
            }

            float share = 1f / Mathf.Max(bodies.Length, 1);
            speed = velocity.magnitude * share;
            return position * share;
        }

        /// <summary>
        /// Partido por la guadaña: dónde está cada mitad (media de sus piezas, corrida hacia el corte, que es por donde
        /// sangra) y la velocidad (m/s) de la que más se mueve. False si está entero.
        /// </summary>
        public bool HalfCenters(out Vector3 lower, out Vector3 upper, out float speed)
        {
            lower = upper = Vector3.zero;
            speed = 0f;
            if (!_split || _shape == null || chest == null)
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

            SectionFrame(false, out Vector3 lowerCut, out _, out _, out _);
            SectionFrame(true, out Vector3 upperCut, out _, out _, out _);
            lower = Vector3.Lerp(lower, lowerCut, CutPoolBias);
            upper = Vector3.Lerp(upper, upperCut, CutPoolBias);
            return true;
        }

        /// <summary>Cuánto se corre el charco de cada mitad desde su centro hacia el corte (0 = centro, 1 = el corte).</summary>
        private const float CutPoolBias = 0.35f;

        /// <summary>Congela el cuerpo donde ha caído: deja de gastar física pero sigue viéndose.</summary>
        public void Freeze()
        {
            SetKinematic(true);

            // Quieto no hace falta interpolar: si no, Unity guarda e interpola la pose de cada hueso en cada frame, y con
            // cientos de cuerpos en el suelo eso se llevaba varios ms del hilo principal.
            foreach (Rigidbody body in bodies)
            {
                body.interpolation = RigidbodyInterpolation.None;
            }

            IsSimulating = false;
            ShowStill(true);
            enabled = _wearsHat || _wearsGlasses; // Sin nada que llevar puesto, LateUpdate no tiene nada que hacer.
        }

        /// <summary>Vuelve a soltar a la física un cuerpo que estaba quieto (le han dado otro golpe).</summary>
        public void Unfreeze()
        {
            SetDormant(false);
            HideShadowsFar(false);
            enabled = true;
            ShowStill(false);
            SetFarPhysics(false); // Freeze le quitó la interpolación; si está lejos, el sistema se la vuelve a quitar.
            SetKinematic(false);
            foreach (Rigidbody body in bodies)
            {
                body.WakeUp();
            }

            IsSimulating = true;
            _driftSampled = false;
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

        /// <summary>Lo devuelve al pool.</summary>
        public void Deactivate()
        {
            SetKinematic(true);
            IsSimulating = false;
            ShowStill(false);
            _wearsHat = false;
            _hatGrey.Active = false;
            _glassesGrey.Active = false;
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

        private void OnDestroy()
        {
            if (_stillMeshes == null)
            {
                return;
            }

            foreach (Mesh mesh in _stillMeshes)
            {
                Destroy(mesh);
            }
        }

        /// <summary>Cambia la malla con huesos por una copia fija de su pose actual, o al revés.</summary>
        /// <summary>
        /// Materiales propios de la copia quieta de la malla <paramref name="index"/>: copias de los del cuerpo, que se rehacen
        /// solo si estos cambian (al partirse lleva el de la tinta por dentro). Quieto, el color y el corte de cada cuerpo van en
        /// su material y no en un MaterialPropertyBlock: así entran en el SRP Batcher. Con cientos de cuerpos partidos en el
        /// suelo, dibujados uno a uno por la vía lenta (y otra vez en cada cascada de sombra), mirarlos hundía los fotogramas.
        /// </summary>
        private Material[] StillMaterials(int index, Material[] source)
        {
            _stillMaterials ??= new Material[renderers.Length][];
            _stillSources ??= new Material[renderers.Length][];
            Material[] own = _stillMaterials[index];
            Material[] from = _stillSources[index];
            if (own == null || own.Length != source.Length)
            {
                if (own != null)
                {
                    foreach (Material material in own)
                    {
                        Destroy(material);
                    }
                }

                own = _stillMaterials[index] = new Material[source.Length];
                from = _stillSources[index] = new Material[source.Length];
            }

            for (int k = 0; k < source.Length; k++)
            {
                if (own[k] == null || from[k] != source[k])
                {
                    if (own[k] != null)
                    {
                        Destroy(own[k]);
                    }

                    own[k] = source[k] != null ? new Material(source[k]) { name = source[k].name + " (quieto)" } : null;
                    from[k] = source[k];
                }
            }

            return own;
        }

        /// <summary>Pasa a los materiales de la copia quieta lo que el cuerpo lleva en su MaterialPropertyBlock.</summary>
        private void CopyToStill(int index, MaterialPropertyBlock block)
        {
            Material[] own = _stillMaterials?[index];
            if (own == null)
            {
                return;
            }

            foreach (Material material in own)
            {
                if (material == null)
                {
                    continue;
                }

                if (block.HasFloat(LookId))
                {
                    material.SetFloat(LookId, block.GetFloat(LookId));
                }

                CopyVector(block, material, BaseColorId);
                CopyVector(block, material, GreyId);
                CopyVector(block, material, CutId);
                CopyVector(block, material, SectionId);
                CopyVector(block, material, SectionRightId);
                CopyVector(block, material, SectionFrontId);
                for (int r = 0; r < SectionRimIds.Length; r++)
                {
                    CopyVector(block, material, SectionRimIds[r]);
                    CopyVector(block, material, SectionSkinIds[r]);
                    CopyVector(block, material, SectionClothIds[r]);
                }
            }
        }

        private static void CopyVector(MaterialPropertyBlock block, Material material, int id)
        {
            if (block.HasVector(id))
            {
                material.SetVector(id, block.GetVector(id));
            }
        }

        private Material[][] _stillMaterials;
        private Material[][] _stillSources;

        private void ShowStill(bool still)
        {
            if (_still == still)
            {
                return;
            }

            _still = still;
            if (_stillMeshes == null)
            {
                _stillMeshes = new Mesh[renderers.Length];
                _stillRenderers = new MeshRenderer[renderers.Length];
            }

            for (int i = 0; i < renderers.Length; i++)
            {
                if (!(renderers[i] is SkinnedMeshRenderer skinned))
                {
                    continue;
                }

                bool shown = skinned != _upper || _split; // La mitad de arriba solo existe si está partido.
                if (still && shown)
                {
                    if (_stillRenderers[i] == null)
                    {
                        var copy = new GameObject("Cuerpo quieto");
                        copy.layer = skinned.gameObject.layer;
                        copy.transform.SetParent(skinned.transform, false);
                        _stillMeshes[i] = new Mesh { name = "Cuerpo quieto" };
                        copy.AddComponent<MeshFilter>().sharedMesh = _stillMeshes[i];
                        _stillRenderers[i] = copy.AddComponent<MeshRenderer>();
                        _stillRenderers[i].sharedMaterials = skinned.sharedMaterials;
                        _stillRenderers[i].shadowCastingMode = _shadowModes != null ? _shadowModes[i] : skinned.shadowCastingMode;
                        _stillRenderers[i].receiveShadows = skinned.receiveShadows;
                        _stillRenderers[i].renderingLayerMask = skinned.renderingLayerMask;
                    }

                    skinned.BakeMesh(_stillMeshes[i], true);
                    _stillMeshes[i].RecalculateBounds();
                    skinned.GetPropertyBlock(_properties);
                    _stillRenderers[i].sharedMaterials = StillMaterials(i, skinned.sharedMaterials); // Partido, lleva el material de tinta por dentro.
                    CopyToStill(i, _properties);
                }

                if (_stillRenderers[i] != null)
                {
                    _stillRenderers[i].enabled = still && shown;
                }

                skinned.enabled = !still && shown;
            }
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
            _properties ??= new MaterialPropertyBlock();
            Color bodyTint = linearTint;
            Vector4 bodyGrey = grey;
            Vector4 bodyCut = cut;
            _lastTint = linearTint;
            _lastGrey = grey;
            _lastCut = cut;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer meshRenderer = renderers[i];
                if (meshRenderer == null)
                {
                    continue;
                }

                linearTint = bodyTint;
                grey = bodyGrey;
                cut = bodyCut;
                LooseGrey loose = meshRenderer == _hatGrey.Renderer ? _hatGrey
                    : meshRenderer == _glassesGrey.Renderer ? _glassesGrey : null;
                if (loose != null && loose.Active)
                {
                    loose.Tint(bodyTint, bodyGrey, out linearTint, out grey, out cut);
                }

                // Partido en dos: cada mitad lleva su sección del corte (que va con sus huesos) y abre su tinta desde ahí.
                Vector4 partGrey = grey;
                Vector4 partCut = cut;
                Vector4 section = Vector4.zero;
                Vector4 sectionRight = Vector4.zero;
                Vector4 sectionFront = Vector4.zero;
                if (_split && (meshRenderer == _body || meshRenderer == _upper))
                {
                    bool lower = meshRenderer == _body;
                    SectionFrame(!lower, out Vector3 center, out Vector3 right, out Vector3 front, out _);
                    section = new Vector4(center.x, center.y, center.z, lower ? 1f : -1f);
                    sectionRight = right;
                    sectionFront = front;
                    if (grey.w > 0f)
                    {
                        Vector3 normal = Vector3.Cross(front, right).normalized;
                        partGrey = new Vector4(center.x, center.y, center.z, grey.w);
                        partCut = new Vector4(normal.x, normal.y, normal.z, 1f);
                    }
                }

                meshRenderer.GetPropertyBlock(_properties);
                // SetVector no convierte de gamma a lineal: el valor ya es lineal.
                _properties.SetVector(BaseColorId, new Vector4(linearTint.r, linearTint.g, linearTint.b, linearTint.a));
                _properties.SetVector(GreyId, partGrey);
                _properties.SetVector(CutId, partCut);
                _properties.SetVector(SectionId, section);
                _properties.SetVector(SectionRightId, sectionRight);
                _properties.SetVector(SectionFrontId, sectionFront);
                bool hasSection = section.w != 0f && _shape != null;
                for (int r = 0; r < SectionRimIds.Length; r++)
                {
                    _properties.SetVector(SectionRimIds[r], hasSection ? _shape.Rim[r] : Vector4.zero);
                    _properties.SetVector(SectionSkinIds[r], hasSection ? _shape.Skin[r] : Vector4.zero);
                    _properties.SetVector(SectionClothIds[r], hasSection ? _shape.Cloth[r] : Vector4.zero);
                }
                meshRenderer.SetPropertyBlock(_properties);
                if (_still && _stillRenderers != null && i < _stillRenderers.Length && _stillRenderers[i] != null)
                {
                    CopyToStill(i, _properties);
                }
            }
        }

        // ------------------------------------------------------------ Granada: en trozos

        /// <summary>Cada malla de cuerpo repartida en trozos rígidos (uno por hueso con física). Se hace la primera vez.</summary>
        private static readonly Dictionary<Mesh, Mesh> ShardMeshes = new Dictionary<Mesh, Mesh>();

        /// <summary>Copia de cada material sin descartar las caras de atrás: por las juntas abiertas se ve el interior.</summary>
        private static readonly Dictionary<Material, Material> ShardMaterials = new Dictionary<Material, Material>();

        /// <summary>Lo que dispersa los trozos (m/s) además del golpe, y cuánto giran (rad/s).</summary>
        private const float ShatterScatter = 3.5f;
        private const float ShatterSpin = 14f;

        private readonly List<(GameObject Bone, WaistJoint Copy)> _brokenJoints = new List<(GameObject, WaistJoint)>();
        private Mesh _shardSource;
        private Material _shardWholeMaterial;
        private bool _shattered;

        /// <summary>Partido por la guadaña o reventado en trozos: no puede volver a ser un peatón entero.</summary>
        public bool IsBroken => _split || _shattered || _severedMask != 0;

        /// <summary>
        /// Granada de cerca: se sueltan todas las articulaciones y cada hueso con física (cabeza, torso, brazos, antebrazos,
        /// muslos, piernas…) sale por su lado. La malla pasa a una copia en la que cada triángulo va entero con un solo hueso,
        /// así que al separarse los trozos no se estira nada (se abren las juntas). Llamar justo después de
        /// <see cref="Activate"/> y <see cref="ApplyImpact"/>.
        /// </summary>
        /// <summary>Un cuerpo acaba de reventar en trozos (<see cref="Shatter"/>): para la sangre del juego.</summary>
        public static event System.Action<CrowdRagdoll> Shattered;

        public bool Shatter(Vector3 velocity)
        {
            if (_split || _shattered || _severedMask != 0 || _body == null || _body.sharedMesh == null)
            {
                return false;
            }

            Mesh shards = Shards(_body.sharedMesh, _body.bones, bodies);
            if (shards == null)
            {
                return false;
            }

            _shattered = true;
            _shardSource = _body.sharedMesh;
            _shardWholeMaterial = _body.sharedMaterial;
            _body.sharedMesh = shards;
            _body.sharedMaterial = ShardMaterial(_shardWholeMaterial);
            Transform[] shardBones = _body.bones;
            // Un hueso por junta, en el trozo de fuera (el que se suelta de su padre): con los dos serían demasiados.
            ShowCutStumps(shards, _shardWholeMaterial, shardBones, cap => cap.Neighbor >= 0 && cap.Neighbor < shardBones.Length
                && shardBones[cap.Owner] != null && shardBones[cap.Neighbor] != null && shardBones[cap.Owner].IsChildOf(shardBones[cap.Neighbor]));
            // Los trozos se alejan mucho de la cadera: caja de dibujo grande para que no desaparezcan según se mire.
            Vector3 scale = hips.lossyScale;
            float size = 60f / Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z), 1e-4f);
            _body.localBounds = new Bounds(Vector3.zero, Vector3.one * size);

            foreach (Rigidbody body in bodies)
            {
                if (body == null || !body.TryGetComponent(out CharacterJoint joint))
                {
                    continue;
                }

                if (joint == _waist)
                {
                    _waist = null; // Unsplit la vuelve a poner con su copia.
                }
                else
                {
                    _brokenJoints.Add((body.gameObject, new WaistJoint(joint)));
                }

                Destroy(joint);
            }

            float speed = velocity.magnitude;
            foreach (Rigidbody body in bodies)
            {
                if (body == null || body.isKinematic)
                {
                    continue;
                }

                Vector3 scatter = Random.insideUnitSphere * (ShatterScatter + 0.2f * speed) + Vector3.up * Random.Range(1f, 4f);
                body.AddForce(scatter, ForceMode.VelocityChange);
                body.AddTorque(Random.insideUnitSphere * ShatterSpin, ForceMode.VelocityChange);
            }

            Shattered?.Invoke(this);
            return true;
        }

        /// <summary>Vuelve a estar entero (al reutilizar el muñeco). Con el objeto desactivado y en pose T.</summary>
        private void Unshatter()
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
            if (_severedMask != 0)
            {
                _severedMask = 0;
                _body.sharedMaterial = _severWholeMaterial;
                if (_severSource != null && _body.sharedMesh != null && _body.sharedMesh.name.EndsWith(SeveredSuffix))
                {
                    _body.sharedMesh = _severSource; // Si nadie la ha vestido con otra (Dress), la de siempre.
                }

                _severSource = null;
            }

            if (!_shattered)
            {
                return;
            }

            _shattered = false;
            _body.sharedMaterial = _shardWholeMaterial;
            if (_shardSource != null && ShardMeshes.TryGetValue(_shardSource, out Mesh shards) && _body.sharedMesh == shards)
            {
                _body.sharedMesh = _shardSource; // Si nadie la ha vestido con otra (Dress), la de siempre.
            }
        }

        private static Material ShardMaterial(Material whole)
        {
            if (!ShardMaterials.TryGetValue(whole, out Material open) || open == null)
            {
                open = new Material(whole) { name = whole.name + " (en trozos)" };
                open.SetFloat(CullId, 0f);
                open.EnableKeyword(CapsKeyword); // Las tapas de los cortes, pintadas como una sección.
                ShardMaterials[whole] = open;
            }

            return open;
        }

        /// <summary>
        /// La malla en trozos: cada triángulo, entero con el hueso con física que más lo mueve (cada hueso cuenta como el
        /// antepasado más cercano que tiene Rigidbody), con sus vértices copiados y pegados solo a ese hueso. Null si la
        /// malla no se puede leer.
        /// </summary>
        private static Mesh Shards(Mesh source, Transform[] bones, Rigidbody[] bodies)
        {
            if (ShardMeshes.TryGetValue(source, out Mesh cached) && cached != null)
            {
                return cached;
            }

            BoneWeight[] weights = source.isReadable ? source.boneWeights : null;
            if (weights == null || weights.Length != source.vertexCount || source.bindposes.Length != bones.Length)
            {
                return null;
            }

            var piece = new int[bones.Length];
            for (int b = 0; b < bones.Length; b++)
            {
                piece[b] = b;
                for (Transform t = bones[b]; t != null; t = t.parent)
                {
                    int index = t.TryGetComponent(out Rigidbody rigid) && System.Array.IndexOf(bodies, rigid) >= 0 ? System.Array.IndexOf(bones, t) : -1;
                    if (index >= 0)
                    {
                        piece[b] = index;
                        break;
                    }
                }
            }

            Vector3[] vertices = source.vertices;
            Vector3[] normals = source.normals;
            Vector4[] tangents = source.tangents;
            Color32[] colors = source.colors32;
            var uvs = new List<Vector4>[8];
            for (int c = 0; c < uvs.Length; c++)
            {
                if (source.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0 + c))
                {
                    uvs[c] = new List<Vector4>();
                    source.GetUVs(c, uvs[c]);
                }
            }

            var outVertices = new List<Vector3>();
            var outNormals = new List<Vector3>();
            var outTangents = new List<Vector4>();
            var outColors = new List<Color32>();
            var outUvs = new List<Vector4>[8];
            for (int c = 0; c < uvs.Length; c++)
            {
                outUvs[c] = uvs[c] != null ? new List<Vector4>() : null;
            }

            var outWeights = new List<BoneWeight>();
            var remap = new Dictionary<long, int>();
            var score = new float[bones.Length];
            var kept = new List<KeptTriangle>();
            var caps = new List<CapInfo>();
            var subMeshes = new List<int>[source.subMeshCount];
            for (int s = 0; s < source.subMeshCount; s++)
            {
                int[] triangles = source.GetTriangles(s);
                var outTriangles = new List<int>(triangles.Length);
                for (int t = 0; t + 2 < triangles.Length; t += 3)
                {
                    System.Array.Clear(score, 0, score.Length);
                    for (int k = 0; k < 3; k++)
                    {
                        BoneWeight w = weights[triangles[t + k]];
                        score[piece[w.boneIndex0]] += w.weight0;
                        score[piece[w.boneIndex1]] += w.weight1;
                        score[piece[w.boneIndex2]] += w.weight2;
                        score[piece[w.boneIndex3]] += w.weight3;
                    }

                    int owner = 0;
                    for (int b = 1; b < score.Length; b++)
                    {
                        if (score[b] > score[owner])
                        {
                            owner = b;
                        }
                    }

                    for (int k = 0; k < 3; k++)
                    {
                        int v = triangles[t + k];
                        long key = ((long)v << 16) | (uint)owner;
                        if (!remap.TryGetValue(key, out int copy))
                        {
                            copy = outVertices.Count;
                            remap[key] = copy;
                            outVertices.Add(vertices[v]);
                            if (normals.Length == vertices.Length) outNormals.Add(normals[v]);
                            if (tangents.Length == vertices.Length) outTangents.Add(tangents[v]);
                            if (colors.Length == vertices.Length) outColors.Add(colors[v]);
                            for (int c = 0; c < uvs.Length; c++)
                            {
                                if (uvs[c] != null)
                                {
                                    outUvs[c].Add(uvs[c][v]);
                                }
                            }

                            outWeights.Add(new BoneWeight { boneIndex0 = owner, weight0 = 1f });
                        }

                        outTriangles.Add(copy);
                    }

                    kept.Add(new KeptTriangle(triangles[t], triangles[t + 1], triangles[t + 2], owner, s));
                }

                subMeshes[s] = outTriangles;
            }

            // Cada trozo, cerrado por donde se separa de los demás (si no, se ve hueco por dentro).
            AddCaps(vertices, normals, tangents, colors, uvs, outVertices, outNormals, outTangents, outColors, outUvs,
                outWeights, subMeshes, kept, (v, owner) => new BoneWeight { boneIndex0 = owner, weight0 = 1f }, caps);

            var mesh = new Mesh { name = source.name + " (en trozos)" };
            if (outVertices.Count > 65000)
            {
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            }

            mesh.SetVertices(outVertices);
            if (outNormals.Count == outVertices.Count) mesh.SetNormals(outNormals);
            if (outTangents.Count == outVertices.Count) mesh.SetTangents(outTangents);
            if (outColors.Count == outVertices.Count) mesh.SetColors(outColors);
            for (int c = 0; c < outUvs.Length; c++)
            {
                if (outUvs[c] != null)
                {
                    mesh.SetUVs(c, outUvs[c]);
                }
            }

            mesh.bindposes = source.bindposes;
            mesh.boneWeights = outWeights.ToArray();
            mesh.subMeshCount = subMeshes.Length;
            for (int s = 0; s < subMeshes.Length; s++)
            {
                mesh.SetTriangles(subMeshes[s], s, false);
            }

            mesh.bounds = source.bounds;
            ShardMeshes[source] = mesh;
            MeshCaps[mesh] = caps;
            return mesh;
        }

        // ------------------------------------------------------------ Tapas de los cortes

        /// <summary>Un triángulo de la malla de origen y el trozo (grupo) al que ha ido.</summary>
        private readonly struct KeptTriangle
        {
            public readonly int A, B, C, Owner, SubMesh;

            public KeptTriangle(int a, int b, int c, int owner, int subMesh)
            {
                A = a;
                B = b;
                C = c;
                Owner = owner;
                SubMesh = subMesh;
            }
        }

        /// <summary>Una tapa, en el espacio de la malla: de qué trozo es, con cuál lindaba y dónde sacar su hueso.</summary>
        private struct CapInfo
        {
            public int Owner;
            public int Neighbor;
            public int Bone;        // Índice en los huesos de la malla: el que la mueve.
            public Vector3 Center;
            public Vector3 Right;   // Semiejes de la tapa, con su largo.
            public Vector3 Front;
            public Vector3 Outward; // Sale del trozo.
        }

        /// <summary>Las tapas de cada malla de miembros sueltos o en trozos (para sacar sus huesos).</summary>
        private static readonly Dictionary<Mesh, List<CapInfo>> MeshCaps = new Dictionary<Mesh, List<CapInfo>>();

        /// <summary>Cuánto más grande que el corte se pasa a <see cref="CrowdStump"/>: en un brazo, el hueso de la sección
        /// del shader mide 0,3 del radio y el de la caña 0,19 del tamaño que se le da.</summary>
        private const float LimbBoneScale = 1.6f;

        private readonly List<CrowdStump> _cutStumps = new List<CrowdStump>();
        private int _cutStumpsShown;

        /// <summary>Saca un hueso por cada tapa de <paramref name="mesh"/> que pase <paramref name="wanted"/>.</summary>
        private void ShowCutStumps(Mesh mesh, Material bodyMaterial, Transform[] bones, System.Func<CapInfo, bool> wanted)
        {
            HideCutStumps();
            if (mesh == null || !MeshCaps.TryGetValue(mesh, out List<CapInfo> caps))
            {
                return;
            }

            Matrix4x4[] bindposes = mesh.bindposes;
            var placed = new List<(int Bone, Vector3 Center, float Size)>();
            foreach (CapInfo cap in caps)
            {
                if (cap.Bone < 0 || cap.Bone >= bones.Length || bones[cap.Bone] == null || !wanted(cap))
                {
                    continue;
                }

                // La ropa y la piel de debajo dan dos tapas casi en el mismo sitio: un solo hueso.
                float size = Mathf.Min(cap.Right.magnitude, cap.Front.magnitude);
                bool repeated = false;
                foreach ((int otherBone, Vector3 otherCenter, float otherSize) in placed)
                {
                    repeated |= otherBone == cap.Bone && (otherCenter - cap.Center).magnitude < Mathf.Max(size, otherSize) * 0.8f;
                }

                if (repeated)
                {
                    continue;
                }

                placed.Add((cap.Bone, cap.Center, size));
                Transform bone = bones[cap.Bone];
                Matrix4x4 toWorld = bone.localToWorldMatrix * bindposes[cap.Bone];
                if (_cutStumpsShown == _cutStumps.Count)
                {
                    _cutStumps.Add(new CrowdStump(transform, bodyMaterial, BodyLayer));
                }

                _cutStumps[_cutStumpsShown++].Show(bone, toWorld.MultiplyPoint3x4(cap.Center),
                    toWorld.MultiplyVector(cap.Right) * LimbBoneScale, toWorld.MultiplyVector(cap.Front) * LimbBoneScale,
                    toWorld.MultiplyVector(cap.Outward).normalized);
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

        /// <summary>
        /// Cierra cada trozo por donde se ha separado de los demás. Al repartir los triángulos entre trozos, las aristas que
        /// en la malla entera unían dos trozos quedan abiertas: el miembro y el muñón eran una funda hueca (por el agujero
        /// se veía la cara de dentro, como una corona dentada). Esas aristas se encadenan en lazos y cada lazo se tapa con
        /// un abanico desde su centro, con la normal hacia fuera (el giro de los triángulos sale del de la malla) y pegado a
        /// los huesos del borde (<paramref name="weightOf"/>: el peso del vértice de origen en ese trozo), así que la tapa
        /// va con el trozo y no se estira. Los bordes que ya estaban abiertos en la malla (bajos de la ropa) no se tocan.
        /// </summary>
        private static void AddCaps(Vector3[] vertices, Vector3[] normals, Vector4[] tangents, Color32[] colors,
            List<Vector4>[] uvs, List<Vector3> outVertices, List<Vector3> outNormals, List<Vector4> outTangents,
            List<Color32> outColors, List<Vector4>[] outUvs, List<BoneWeight> outWeights, List<int>[] subMeshes,
            List<KeptTriangle> kept, System.Func<int, int, BoneWeight> weightOf, List<CapInfo> capsOut)
        {
            // Los vértices repetidos por las costuras de UV o de normales cuentan como uno (misma posición).
            var welded = new int[vertices.Length];
            var byPosition = new Dictionary<Vector3, int>(vertices.Length);
            for (int v = 0; v < vertices.Length; v++)
            {
                if (!byPosition.TryGetValue(vertices[v], out int first))
                {
                    first = v;
                    byPosition[vertices[v]] = v;
                }

                welded[v] = first;
            }

            long Edge(int from, int to) => ((long)welded[from] << 32) | (uint)welded[to];

            // Cada arista con su sentido y los trozos que la usan así.
            var owners = new Dictionary<long, List<int>>();
            void Use(int from, int to, int owner)
            {
                if (welded[from] == welded[to])
                {
                    return;
                }

                long key = Edge(from, to);
                if (!owners.TryGetValue(key, out List<int> list))
                {
                    list = new List<int>(1);
                    owners[key] = list;
                }

                if (!list.Contains(owner))
                {
                    list.Add(owner);
                }
            }

            foreach (KeptTriangle t in kept)
            {
                Use(t.A, t.B, t.Owner);
                Use(t.B, t.C, t.Owner);
                Use(t.C, t.A, t.Owner);
            }

            // Arista del corte: la de al lado (la misma al revés) existe, pero es de otro trozo.
            var cuts = new Dictionary<int, List<(int From, int To, int SubMesh, int Other)>>();
            void Check(int from, int to, int owner, int subMesh)
            {
                if (welded[from] == welded[to] || !owners.TryGetValue(Edge(to, from), out List<int> other)
                    || other.Contains(owner))
                {
                    return;
                }

                if (!cuts.TryGetValue(owner, out List<(int, int, int, int)> list))
                {
                    list = new List<(int, int, int, int)>();
                    cuts[owner] = list;
                }

                list.Add((from, to, subMesh, other[0]));
            }

            foreach (KeptTriangle t in kept)
            {
                Check(t.A, t.B, t.Owner, t.SubMesh);
                Check(t.B, t.C, t.Owner, t.SubMesh);
                Check(t.C, t.A, t.Owner, t.SubMesh);
            }

            var loop = new List<int>();
            foreach (KeyValuePair<int, List<(int From, int To, int SubMesh, int Other)>> pair in cuts)
            {
                int owner = pair.Key;
                List<(int From, int To, int SubMesh, int Other)> edges = pair.Value;
                var startingAt = new Dictionary<int, List<int>>();
                for (int e = 0; e < edges.Count; e++)
                {
                    int key = welded[edges[e].From];
                    if (!startingAt.TryGetValue(key, out List<int> list))
                    {
                        list = new List<int>(1);
                        startingAt[key] = list;
                    }

                    list.Add(e);
                }

                var used = new bool[edges.Count];
                for (int first = 0; first < edges.Count; first++)
                {
                    if (used[first])
                    {
                        continue;
                    }

                    // Se sigue el borde arista a arista hasta volver al principio.
                    loop.Clear();
                    int current = first;
                    bool closed = false;
                    while (true)
                    {
                        used[current] = true;
                        loop.Add(edges[current].From);
                        int end = welded[edges[current].To];
                        if (end == welded[edges[first].From])
                        {
                            closed = true;
                            break;
                        }

                        int next = -1;
                        if (startingAt.TryGetValue(end, out List<int> candidates))
                        {
                            foreach (int candidate in candidates)
                            {
                                if (!used[candidate])
                                {
                                    next = candidate;
                                    break;
                                }
                            }
                        }

                        if (next < 0)
                        {
                            break;
                        }

                        current = next;
                    }

                    if (!closed || loop.Count < 3)
                    {
                        continue; // Un borde que no se cierra no se tapa: un abanico así haría caras raras.
                    }

                    // El centro del lazo y su normal (la suma de las del abanico; el abanico va al revés que el borde).
                    Vector3 center = Vector3.zero;
                    foreach (int v in loop)
                    {
                        center += vertices[v];
                    }

                    center /= loop.Count;
                    Vector3 normal = Vector3.zero;
                    for (int i = 0; i < loop.Count; i++)
                    {
                        Vector3 a = vertices[loop[i]];
                        Vector3 b = vertices[loop[(i + 1) % loop.Count]];
                        normal += Vector3.Cross(b - center, a - center);
                    }

                    if (normal.sqrMagnitude < 1e-16f)
                    {
                        continue;
                    }

                    normal.Normalize();

                    // Ejes de la tapa en su plano (para pintar la sección y sacar el hueso) y lo que mide en cada uno.
                    Vector3 axisU = Vector3.ProjectOnPlane(vertices[loop[0]] - center, normal);
                    axisU = axisU.sqrMagnitude > 1e-12f ? axisU.normalized : Vector3.Cross(normal, Vector3.up).normalized;
                    Vector3 axisV = Vector3.Cross(normal, axisU);
                    float radiusU = 0f, radiusV = 0f;
                    foreach (int v in loop)
                    {
                        Vector3 offset = vertices[v] - center;
                        radiusU = Mathf.Max(radiusU, Mathf.Abs(Vector3.Dot(offset, axisU)));
                        radiusV = Mathf.Max(radiusV, Mathf.Abs(Vector3.Dot(offset, axisV)));
                    }

                    int start = outVertices.Count;
                    for (int i = 0; i <= loop.Count; i++)
                    {
                        // El último es el centro: lleva los datos (color, pesos) del primer vértice del borde.
                        bool rim = i < loop.Count;
                        int v = loop[rim ? i : 0];
                        outVertices.Add(rim ? vertices[v] : center);
                        if (normals.Length == vertices.Length) outNormals.Add(normal);
                        if (tangents.Length == vertices.Length) outTangents.Add(tangents[v]);
                        if (colors.Length == vertices.Length) outColors.Add(colors[v]);

                        // UV0: su sitio en la sección (borde a 1 del centro), corrido 4 en x para que el shader sepa que es
                        // una tapa (CrowdLimbSectionAlbedo, palabra clave _CROWD_CAPS).
                        Vector2 section = Vector2.zero;
                        if (rim)
                        {
                            Vector3 offset = vertices[v] - center;
                            section = new Vector2(Vector3.Dot(offset, axisU), Vector3.Dot(offset, axisV));
                            section = section.sqrMagnitude > 1e-12f ? section.normalized : Vector2.zero;
                        }

                        for (int c = 0; c < uvs.Length; c++)
                        {
                            if (uvs[c] != null)
                            {
                                outUvs[c].Add(c == 0 ? new Vector4(4f + section.x, section.y, 0f, 0f) : uvs[c][v]);
                            }
                        }

                        outWeights.Add(weightOf(v, owner));
                    }

                    // El hueso que sale del corte va con el hueso que más mueve su borde.
                    BoneWeight anchor = weightOf(loop[0], owner);
                    int anchorBone = anchor.boneIndex0;
                    float anchorWeight = anchor.weight0;
                    if (anchor.weight1 > anchorWeight) { anchorBone = anchor.boneIndex1; anchorWeight = anchor.weight1; }
                    if (anchor.weight2 > anchorWeight) { anchorBone = anchor.boneIndex2; anchorWeight = anchor.weight2; }
                    if (anchor.weight3 > anchorWeight) { anchorBone = anchor.boneIndex3; }
                    capsOut?.Add(new CapInfo
                    {
                        Owner = owner,
                        Neighbor = edges[first].Other,
                        Bone = anchorBone,
                        Center = center,
                        Right = axisU * radiusU,
                        Front = axisV * radiusV,
                        Outward = normal,
                    });

                    List<int> triangles = subMeshes[edges[first].SubMesh];
                    int middle = start + loop.Count;
                    for (int i = 0; i < loop.Count; i++)
                    {
                        triangles.Add(middle);
                        triangles.Add(start + (i + 1) % loop.Count);
                        triangles.Add(start + i);
                    }
                }
            }
        }

        // ------------------------------------------------------------ Disco: miembros sueltos

        /// <summary>Mallas con unos miembros sueltos (bit i = bodies[i] y lo que cuelga de él), por malla de cuerpo.</summary>
        private static readonly Dictionary<(Mesh, int), Mesh> SeveredMeshes = new Dictionary<(Mesh, int), Mesh>();

        private const string SeveredSuffix = " (miembros sueltos)";

        private int _severedMask;

        /// <summary>Miembros que le ha quitado el disco (para pruebas).</summary>
        public int SeveredLimbs => Unity.Mathematics.math.countbits(_severedMask);
        private Mesh _severSource;
        private Material _severWholeMaterial;

        /// <summary>
        /// Un golpe que corta en <paramref name="point"/> (el disco de tinta): suelta el miembro más cercano a ese punto
        /// (cabeza, brazo, antebrazo, muslo, pierna) con lo que cuelga de él; si lo más cercano es el tronco, lo parte en
        /// dos como la guadaña. Llamar justo después de <see cref="Activate"/>, o con el muñeco ya cayendo.
        /// </summary>
        public bool SeverAt(Vector3 point, Vector3 velocity)
        {
            if (_split || _shattered || _body == null)
            {
                return false;
            }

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

            if (nearest == null)
            {
                return false;
            }

            bool torso = nearest == chest || nearest.transform == hips || !nearest.TryGetComponent(out CharacterJoint _);
            if (torso)
            {
                return _severedMask == 0 && Split(velocity);
            }

            return Sever(nearest, velocity);
        }

        /// <summary>Suelta <paramref name="limb"/> (y lo que cuelga de él) del resto del cuerpo y lo lanza a <paramref name="velocity"/>.</summary>
        public bool Sever(Rigidbody limb, Vector3 velocity)
        {
            int index = System.Array.IndexOf(bodies, limb);
            if (_split || _shattered || _body == null || index < 0 || index > 30 || (_severedMask & (1 << index)) != 0
                || !limb.TryGetComponent(out CharacterJoint joint))
            {
                return false;
            }

            Mesh source = _severedMask != 0 && _severSource != null ? _severSource : _body.sharedMesh;
            if (source == null)
            {
                return false;
            }

            int mask = _severedMask | (1 << index);
            Mesh severed = Severed(source, _body.bones, bodies, mask);
            if (severed == null)
            {
                return false;
            }

            if (_severedMask == 0)
            {
                _severSource = source;
                _severWholeMaterial = _body.sharedMaterial;
            }

            _severedMask = mask;
            _body.sharedMesh = severed;
            _body.sharedMaterial = ShardMaterial(_severWholeMaterial);
            ShowCutStumps(severed, _severWholeMaterial, _body.bones, cap => true); // Hueso en el miembro y en el muñón.
            Vector3 scale = hips.lossyScale;
            float size = 60f / Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z), 1e-4f);
            _body.localBounds = new Bounds(Vector3.zero, Vector3.one * size);

            if (joint == _waist)
            {
                _waist = null;
            }
            else
            {
                _brokenJoints.Add((limb.gameObject, new WaistJoint(joint)));
            }

            Destroy(joint);
            if (!limb.isKinematic)
            {
                limb.AddForce(velocity * 0.6f + Vector3.up * 2f + Random.insideUnitSphere * 1.5f, ForceMode.VelocityChange);
                limb.AddTorque(Random.insideUnitSphere * 10f, ForceMode.VelocityChange);
            }

            return true;
        }

        /// <summary>
        /// La malla con los miembros de <paramref name="mask"/> sueltos: cada triángulo va con su grupo (el cuerpo o un
        /// miembro suelto) y sus vértices solo con huesos de ese grupo (los de fuera pasan al hueso del corte), así que al
        /// separarse no se estira nada. El resto del cuerpo sigue deformándose como siempre.
        /// </summary>
        private static Mesh Severed(Mesh source, Transform[] bones, Rigidbody[] bodies, int mask)
        {
            if (SeveredMeshes.TryGetValue((source, mask), out Mesh cached) && cached != null)
            {
                return cached;
            }

            BoneWeight[] weights = source.isReadable ? source.boneWeights : null;
            if (weights == null || weights.Length != source.vertexCount || source.bindposes.Length != bones.Length)
            {
                return null;
            }

            int main = bodies.Length; // El grupo del cuerpo.
            var group = new int[bones.Length];
            for (int b = 0; b < bones.Length; b++)
            {
                group[b] = main;
                for (Transform t = bones[b]; t != null; t = t.parent)
                {
                    int index = t.TryGetComponent(out Rigidbody rigid) ? System.Array.IndexOf(bodies, rigid) : -1;
                    if (index >= 0 && index < 31 && (mask & (1 << index)) != 0)
                    {
                        group[b] = index;
                        break;
                    }
                }
            }

            // Hueso de cada miembro suelto y el del muñón que deja (su padre, dentro de la malla).
            var root = new int[bodies.Length];
            var stump = new int[bodies.Length];
            for (int g = 0; g < bodies.Length; g++)
            {
                root[g] = stump[g] = -1;
                if (bodies[g] == null || g >= 31 || (mask & (1 << g)) == 0)
                {
                    continue;
                }

                root[g] = System.Array.IndexOf(bones, bodies[g].transform);
                // El muñón tiene que quedarse en el cuerpo: si el padre es de otro miembro suelto, se sigue subiendo.
                for (Transform t = bodies[g].transform.parent; t != null && stump[g] < 0; t = t.parent)
                {
                    int bone = System.Array.IndexOf(bones, t);
                    stump[g] = bone >= 0 && group[bone] == main ? bone : -1;
                }

                if (root[g] < 0 || stump[g] < 0)
                {
                    return null;
                }
            }

            int Remap(int bone, int owner)
            {
                int from = group[bone];
                if (from == owner)
                {
                    return bone;
                }

                return owner == main ? stump[from] : root[owner];
            }

            Vector3[] vertices = source.vertices;
            Vector3[] normals = source.normals;
            Vector4[] tangents = source.tangents;
            Color32[] colors = source.colors32;
            var uvs = new List<Vector4>[8];
            var outUvs = new List<Vector4>[8];
            for (int c = 0; c < uvs.Length; c++)
            {
                if (source.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0 + c))
                {
                    uvs[c] = new List<Vector4>();
                    source.GetUVs(c, uvs[c]);
                    outUvs[c] = new List<Vector4>();
                }
            }

            var outVertices = new List<Vector3>();
            var outNormals = new List<Vector3>();
            var outTangents = new List<Vector4>();
            var outColors = new List<Color32>();
            var outWeights = new List<BoneWeight>();
            var remap = new Dictionary<long, int>();
            var score = new float[bodies.Length + 1];
            var kept = new List<KeptTriangle>();
            var caps = new List<CapInfo>();
            var subMeshes = new List<int>[source.subMeshCount];
            for (int s = 0; s < source.subMeshCount; s++)
            {
                int[] triangles = source.GetTriangles(s);
                var outTriangles = new List<int>(triangles.Length);
                for (int t = 0; t + 2 < triangles.Length; t += 3)
                {
                    System.Array.Clear(score, 0, score.Length);
                    for (int k = 0; k < 3; k++)
                    {
                        BoneWeight w = weights[triangles[t + k]];
                        score[group[w.boneIndex0]] += w.weight0;
                        score[group[w.boneIndex1]] += w.weight1;
                        score[group[w.boneIndex2]] += w.weight2;
                        score[group[w.boneIndex3]] += w.weight3;
                    }

                    int owner = main;
                    for (int g = 0; g < score.Length; g++)
                    {
                        if (score[g] > score[owner])
                        {
                            owner = g;
                        }
                    }

                    for (int k = 0; k < 3; k++)
                    {
                        int v = triangles[t + k];
                        long key = ((long)v << 8) | (uint)owner;
                        if (!remap.TryGetValue(key, out int copy))
                        {
                            copy = outVertices.Count;
                            remap[key] = copy;
                            outVertices.Add(vertices[v]);
                            if (normals.Length == vertices.Length) outNormals.Add(normals[v]);
                            if (tangents.Length == vertices.Length) outTangents.Add(tangents[v]);
                            if (colors.Length == vertices.Length) outColors.Add(colors[v]);
                            for (int c = 0; c < uvs.Length; c++)
                            {
                                if (uvs[c] != null)
                                {
                                    outUvs[c].Add(uvs[c][v]);
                                }
                            }

                            BoneWeight w = weights[v];
                            w.boneIndex0 = Remap(w.boneIndex0, owner);
                            w.boneIndex1 = Remap(w.boneIndex1, owner);
                            w.boneIndex2 = Remap(w.boneIndex2, owner);
                            w.boneIndex3 = Remap(w.boneIndex3, owner);
                            outWeights.Add(w);
                        }

                        outTriangles.Add(copy);
                    }

                    kept.Add(new KeptTriangle(triangles[t], triangles[t + 1], triangles[t + 2], owner, s));
                }

                subMeshes[s] = outTriangles;
            }

            // El miembro suelto y el muñón que deja, cerrados por el corte (si no, se ven huecos por dentro).
            AddCaps(vertices, normals, tangents, colors, uvs, outVertices, outNormals, outTangents, outColors, outUvs,
                outWeights, subMeshes, kept, (v, owner) =>
                {
                    BoneWeight w = weights[v];
                    w.boneIndex0 = Remap(w.boneIndex0, owner);
                    w.boneIndex1 = Remap(w.boneIndex1, owner);
                    w.boneIndex2 = Remap(w.boneIndex2, owner);
                    w.boneIndex3 = Remap(w.boneIndex3, owner);
                    return w;
                }, caps);

            var mesh = new Mesh { name = source.name + SeveredSuffix };
            if (outVertices.Count > 65000)
            {
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            }

            mesh.SetVertices(outVertices);
            if (outNormals.Count == outVertices.Count) mesh.SetNormals(outNormals);
            if (outTangents.Count == outVertices.Count) mesh.SetTangents(outTangents);
            if (outColors.Count == outVertices.Count) mesh.SetColors(outColors);
            for (int c = 0; c < outUvs.Length; c++)
            {
                if (outUvs[c] != null)
                {
                    mesh.SetUVs(c, outUvs[c]);
                }
            }

            mesh.bindposes = source.bindposes;
            mesh.boneWeights = outWeights.ToArray();
            mesh.subMeshCount = subMeshes.Length;
            for (int s = 0; s < subMeshes.Length; s++)
            {
                mesh.SetTriangles(subMeshes[s], s, false);
            }

            mesh.bounds = source.bounds;
            SeveredMeshes[(source, mask)] = mesh;
            MeshCaps[mesh] = caps;
            return mesh;
        }

        // ------------------------------------------------------------ Tajo: partido en dos

        /// <summary>Las dos mitades de cada malla de cuerpo y su sección. Se hacen la primera vez que se parte uno así.</summary>
        private static readonly Dictionary<Mesh, SplitShape> SplitMeshes = new Dictionary<Mesh, SplitShape>();

        /// <summary>Copia de cada material con las caras de dentro a la vista y la sección del tajo (<c>_CROWD_SECTION</c>).</summary>
        private static readonly Dictionary<Material, Material> SplitMaterials = new Dictionary<Material, Material>();

        /// <summary>Velocidad (m/s) hacia arriba con la que salta la mitad de arriba, y vueltas que da (rad/s).</summary>
        private const float SplitLift = 1.4f;
        private const float SplitSpin = 5f;

        private SkinnedMeshRenderer _body;  // El cuerpo entero; partido, la mitad de abajo.
        private SkinnedMeshRenderer _upper; // La mitad de arriba (pecho, brazos y cabeza): apagada si no está partido.
        private Material _wholeMaterial;
        private CharacterJoint _waist;      // La articulación entre el pecho y la cadera: el tajo la suelta.
        private WaistJoint _waistCopy;
        private Transform _waistBone;       // El padre del pecho: lleva el borde del corte de la mitad de abajo.
        private Vector3 _forwardInMesh;     // Hacia dónde mira el cuerpo, en el espacio de la malla.
        private SplitShape _shape;
        private CrowdStump _lowerStump;     // Lo que tapa el corte en cada mitad: carne y hueso (se crean al primer tajo).
        private CrowdStump _upperStump;
        private bool _split;

        /// <summary>Lo ha partido la guadaña: dos mitades sueltas.</summary>
        public bool IsSplit => _split;

        /// <summary>Centro de la sección de una mitad, sus semiejes (derecha y delante del cuerpo) y hacia dónde sale.</summary>
        private void SectionFrame(bool upperHalf, out Vector3 center, out Vector3 right, out Vector3 front, out Vector3 outward)
        {
            Transform frame = upperHalf ? chest.transform : _waistBone;
            center = frame.TransformPoint(upperHalf ? _shape.UpperCenter : _shape.LowerCenter);
            right = frame.TransformVector(upperHalf ? _shape.UpperRight : _shape.LowerRight);
            front = frame.TransformVector(upperHalf ? _shape.UpperFront : _shape.LowerFront);
            outward = Vector3.Cross(front, right).normalized * (upperHalf ? -1f : 1f);
        }

        /// <summary>Tapa el corte de cada mitad con su muñón (<see cref="CrowdStump"/>), pegado al hueso que la mueve.</summary>
        private void ShowStumps()
        {
            Material body = _wholeMaterial != null ? _wholeMaterial : _body.sharedMaterial;
            _lowerStump ??= new CrowdStump(transform, body, BodyLayer);
            _upperStump ??= new CrowdStump(transform, body, BodyLayer);

            SectionFrame(false, out Vector3 center, out Vector3 right, out Vector3 front, out Vector3 outward);
            _lowerStump.Show(_waistBone, center, right, front, outward);
            SectionFrame(true, out center, out right, out front, out outward);
            _upperStump.Show(chest.transform, center, right, front, outward);
        }

        private void HideStumps()
        {
            _lowerStump?.Hide();
            _upperStump?.Hide();
        }

        /// <summary>Medidas del corte y escalas de sus huesos, para pruebas.</summary>
        public string DebugSection()
        {
            if (!_split || _shape == null)
            {
                return "entero";
            }

            SectionFrame(false, out _, out Vector3 lowRight, out Vector3 lowFront, out _);
            SectionFrame(true, out _, out Vector3 upRight, out Vector3 upFront, out _);
            return $"abajo {lowRight.magnitude:0.000}x{lowFront.magnitude:0.000} m (escala {_waistBone.lossyScale}), "
                + $"arriba {upRight.magnitude:0.000}x{upFront.magnitude:0.000} m (escala {chest.transform.lossyScale}), raíz {transform.lossyScale}. "
                + $"Borde {string.Join(" ", _shape.Rim)}; piel {string.Join(" ", _shape.Skin)}; ropa {string.Join(" ", _shape.Cloth)}";
        }

        /// <summary>Centro de la sección de una mitad y hacia dónde mira (sale del cuerpo por el corte). Para pruebas.</summary>
        public bool TryGetSection(bool upperHalf, out Vector3 center, out Vector3 outward)
        {
            center = outward = Vector3.zero;
            if (!_split || _shape == null)
            {
                return false;
            }

            SectionFrame(upperHalf, out center, out _, out _, out outward);
            return true;
        }

        /// <summary>La mitad de arriba es un segundo SkinnedMeshRenderer con los mismos huesos, apagado hasta que hace falta.</summary>
        private void PrepareSplit()
        {
            _body = System.Array.Find(renderers, part => part is SkinnedMeshRenderer) as SkinnedMeshRenderer;
            _waist = chest != null ? chest.GetComponent<CharacterJoint>() : null;
            if (_body == null || _waist == null || hips == null)
            {
                return;
            }

            _waistBone = chest.transform.parent;
            _forwardInMesh = _body.transform.InverseTransformDirection(transform.forward);
            _waistCopy = new WaistJoint(_waist);
            var holder = new GameObject("Mitad de arriba") { layer = BodyLayer };
            holder.transform.SetParent(_body.transform.parent, false);
            holder.transform.SetLocalPositionAndRotation(_body.transform.localPosition, _body.transform.localRotation);
            holder.transform.localScale = _body.transform.localScale;
            _upper = holder.AddComponent<SkinnedMeshRenderer>();
            _upper.bones = _body.bones;
            _upper.rootBone = hips;
            _upper.updateWhenOffscreen = false;
            _upper.shadowCastingMode = _body.shadowCastingMode;
            _upper.receiveShadows = _body.receiveShadows;
            _upper.renderingLayerMask = _body.renderingLayerMask;
            _upper.sharedMaterial = _body.sharedMaterial;
            _upper.enabled = false;
            System.Array.Resize(ref renderers, renderers.Length + 1);
            renderers[renderers.Length - 1] = _upper;
        }

        /// <summary>
        /// El tajo de la guadaña lo parte por la mitad, a la altura del pecho: el pecho (con brazos y cabeza) se suelta de
        /// la cadera y sale volando hacia <paramref name="sweep"/>. Cada mitad acaba recta en el corte y la tapa un muñón
        /// (<see cref="CrowdStump"/>: carne y hueso); la tinta de la Muerte se abre desde ahí en cada mitad.
        /// Llamar justo después de <see cref="Activate"/>.
        /// </summary>
        public bool Split(Vector3 sweep)
        {
            if (_split || _upper == null || _waist == null || _waistBone == null || _body.sharedMesh == null)
            {
                return false;
            }

            SplitShape shape = Halves(_body.sharedMesh, _body.bones, chest.transform, _forwardInMesh);
            if (shape == null)
            {
                return false;
            }

            _split = true;
            _shape = shape;
            _wholeMaterial = _body.sharedMaterial;
            Material inside = InsideMaterial(_wholeMaterial);
            _body.sharedMesh = shape.Lower;
            _body.sharedMaterial = inside;
            _upper.sharedMesh = shape.Upper;
            _upper.sharedMaterial = inside;
            // Su caja de dibujo va con el pecho: sale volando lejos de la cadera y, si no, desaparecería según desde dónde se mire.
            _upper.rootBone = chest.transform;
            _upper.localBounds = _body.localBounds;
            _body.GetPropertyBlock(_properties);
            _upper.SetPropertyBlock(_properties); // Sus colores (_Look).
            _upper.enabled = _body.enabled;

            Destroy(_waist);
            _waist = null;

            // La mitad de arriba salta y gira hacia el lado del tajo; la de abajo se queda casi en el sitio.
            Vector3 along = Vector3.ProjectOnPlane(sweep, Vector3.up);
            chest.AddForce(along * 0.35f + Vector3.up * SplitLift, ForceMode.VelocityChange);
            chest.AddTorque(Vector3.Cross(Vector3.up, along.normalized) * SplitSpin + Random.insideUnitSphere * 2f, ForceMode.VelocityChange);
            ShowStumps();
            return true;
        }

        /// <summary>Vuelve a estar entero (al reutilizar el muñeco). Con el objeto desactivado y en pose T.</summary>
        private void Unsplit()
        {
            if (_waist == null && _waistCopy != null && chest != null)
            {
                _waist = _waistCopy.AddTo(chest.gameObject);
            }

            if (!_split)
            {
                return;
            }

            _split = false;
            HideStumps();
            _shape = null;
            _upper.enabled = false;
            _upper.sharedMesh = null;
            _body.sharedMaterial = _wholeMaterial;
        }

        private static Material InsideMaterial(Material whole)
        {
            if (!SplitMaterials.TryGetValue(whole, out Material inside) || inside == null)
            {
                inside = new Material(whole) { name = whole.name + " (partido)" };
                inside.SetFloat(CullId, 0f); // Sin descartar las caras de atrás: por el corte se ve el interior.
                inside.EnableKeyword(SectionKeyword);
                SplitMaterials[whole] = inside;
            }

            return inside;
        }

        /// <summary>Las dos mitades de una malla de cuerpo y la sección del corte, en el espacio de cada hueso.</summary>
        private sealed class SplitShape
        {
            public Mesh Lower;
            public Mesh Upper;

            // La sección: centro y semiejes hacia la derecha y hacia delante del cuerpo (lo que mide de ancho y de fondo).
            // La de abajo va con el padre del pecho; la de arriba, con el pecho.
            public Vector3 LowerCenter;
            public Vector3 LowerRight;
            public Vector3 LowerFront;
            public Vector3 UpperCenter;
            public Vector3 UpperRight;
            public Vector3 UpperFront;

            // El contorno del corte: su radio en cada una de las direcciones (de 4 en 4), igual en las dos mitades.
            public readonly Vector4[] Rim = new Vector4[SectionRimSectors / 4];

            // Hasta dónde llega la piel en cada dirección y, por fuera de ella, la columna del atlas de la ropa (-1: no hay).
            public readonly Vector4[] Skin = new Vector4[SectionRimSectors / 4];
            public readonly Vector4[] Cloth = new Vector4[SectionRimSectors / 4];
        }

        /// <summary>Grosor de la franja de tela del borde del corte, en parte del radio, cuando no hay piel debajo.</summary>
        private const float ClothBand = 0.12f;

        private static bool IsIn(RangeInt range, int index) => index >= range.start && index < range.end;

        /// <summary>Direcciones en las que se mide el contorno del corte (múltiplo de 4; ver _SectionRim en el shader).</summary>
        private const int SectionRimSectors = 16;

        /// <summary>
        /// Parte la malla en dos. El tronco (lo que mueven sobre todo el pecho o su padre) se parte por un plano a la altura
        /// del pecho, perpendicular a la columna; lo demás va por pesos: arriba brazos, cuello y cabeza; abajo, cadera y
        /// piernas (la mochila, entera arriba). Los triángulos del tronco que cruzan el plano se recortan justo en él, así que
        /// el corte queda recto, del grosor del cuerpo, y la sección encaja. Cada mitad se pega solo a sus huesos (los del otro lado pasan al hueso del
        /// corte), así que al separarse no se estira nada. Null si la malla no se puede leer.
        /// </summary>
        private static SplitShape Halves(Mesh source, Transform[] bones, Transform chestBone, Vector3 forwardInMesh)
        {
            if (SplitMeshes.TryGetValue(source, out SplitShape cached) && cached != null && cached.Lower != null)
            {
                return cached;
            }

            int chestIndex = System.Array.IndexOf(bones, chestBone);
            int waistIndex = System.Array.IndexOf(bones, chestBone.parent);
            BoneWeight[] weights = source.isReadable ? source.boneWeights : null;
            Matrix4x4[] bindposes = source.bindposes;
            if (chestIndex < 0 || waistIndex < 0 || weights == null || weights.Length != source.vertexCount
                || bindposes.Length != bones.Length)
            {
                return null;
            }

            // El plano del corte, en el espacio de la malla: por el pecho y perpendicular a la columna.
            Vector3 cutPoint = bindposes[chestIndex].inverse.MultiplyPoint3x4(Vector3.zero);
            Vector3 waistPoint = bindposes[waistIndex].inverse.MultiplyPoint3x4(Vector3.zero);
            Vector3 up = cutPoint - waistPoint;
            float spineLength = up.magnitude;
            up = spineLength > 1e-5f ? up / spineLength : Vector3.up;
            Vector3 front = Vector3.ProjectOnPlane(forwardInMesh, up);
            front = front.sqrMagnitude > 1e-6f ? front.normalized : Vector3.ProjectOnPlane(Vector3.forward, up).normalized;
            Vector3 right = Vector3.Cross(up, front);

            var above = new bool[bones.Length];
            for (int b = 0; b < bones.Length; b++)
            {
                above[b] = bones[b] != null && (bones[b] == chestBone || bones[b].IsChildOf(chestBone));
            }

            RangeInt whole = CrowdLookBook.WholeUpperVertices(source);
            Vector3[] vertices = source.vertices;
            var upperVertex = new bool[weights.Length];
            var torsoVertex = new bool[weights.Length];
            var height = new float[weights.Length];
            var lowerWeights = new BoneWeight[weights.Length];
            var upperWeights = new BoneWeight[weights.Length];
            for (int v = 0; v < weights.Length; v++)
            {
                BoneWeight w = weights[v];
                height[v] = Vector3.Dot(vertices[v] - cutPoint, up);
                int strongest = w.boneIndex0;
                float strongestWeight = w.weight0;
                if (w.weight1 > strongestWeight) { strongest = w.boneIndex1; strongestWeight = w.weight1; }
                if (w.weight2 > strongestWeight) { strongest = w.boneIndex2; strongestWeight = w.weight2; }
                if (w.weight3 > strongestWeight) { strongest = w.boneIndex3; }

                torsoVertex[v] = strongest == chestIndex || strongest == waistIndex;
                if (v >= whole.start && v < whole.end)
                {
                    torsoVertex[v] = false; // La mochila no se parte: va entera arriba.
                    upperVertex[v] = true;
                }
                else if (torsoVertex[v])
                {
                    upperVertex[v] = height[v] > 0f;
                }
                else
                {
                    float share = (above[w.boneIndex0] ? w.weight0 : 0f) + (above[w.boneIndex1] ? w.weight1 : 0f)
                        + (above[w.boneIndex2] ? w.weight2 : 0f) + (above[w.boneIndex3] ? w.weight3 : 0f);
                    upperVertex[v] = share >= 0.5f;
                }

                BoneWeight low = w;
                BoneWeight high = w;
                low.boneIndex0 = above[w.boneIndex0] ? waistIndex : w.boneIndex0;
                low.boneIndex1 = above[w.boneIndex1] ? waistIndex : w.boneIndex1;
                low.boneIndex2 = above[w.boneIndex2] ? waistIndex : w.boneIndex2;
                low.boneIndex3 = above[w.boneIndex3] ? waistIndex : w.boneIndex3;
                high.boneIndex0 = above[w.boneIndex0] ? w.boneIndex0 : chestIndex;
                high.boneIndex1 = above[w.boneIndex1] ? w.boneIndex1 : chestIndex;
                high.boneIndex2 = above[w.boneIndex2] ? w.boneIndex2 : chestIndex;
                high.boneIndex3 = above[w.boneIndex3] ? w.boneIndex3 : chestIndex;
                lowerWeights[v] = low;
                upperWeights[v] = high;
            }

            // Cada mitad lleva sus triángulos. Los del tronco que cruzan el plano se recortan justo en él (con vértices
            // nuevos en las aristas), así que el corte queda recto y del grosor del cuerpo, sin pestañas. Los pocos
            // triángulos que mezclan tronco con brazos van enteros y su tronco del otro lado se aplasta contra el plano.
            var lower = new HalfBuilder(source, vertices, lowerWeights);
            var upper = new HalfBuilder(source, vertices, upperWeights);
            for (int v = 0; v < vertices.Length; v++)
            {
                if (torsoVertex[v] && height[v] > 0f)
                {
                    lower.Positions[v] = vertices[v] - up * height[v];
                }
                else if (torsoVertex[v])
                {
                    upper.Positions[v] = vertices[v] - up * height[v];
                }
            }

            // Lo que mide la sección: hasta dónde llega el tronco donde lo cruza el plano (derecha y delante).
            float minRight = float.MaxValue, maxRight = float.MinValue, minFront = float.MaxValue, maxFront = float.MinValue;
            var contour = new List<Vector2>(); // Tramos (de dos en dos puntos) donde el tronco cruza el plano.
            var contourColumn = new List<float>(); // Columna del atlas de colores en cada punto (la zona de ropa).
            var contourSkin = new List<bool>(); // Si cada tramo es de la piel (lo de debajo de la ropa).
            RangeInt skin = CrowdLookBook.SkinVertices(source);
            Vector2[] uvs = source.uv;
            for (int s = 0; s < source.subMeshCount; s++)
            {
                int[] triangles = source.GetTriangles(s);
                lower.Triangles.Clear();
                upper.Triangles.Clear();
                for (int t = 0; t + 2 < triangles.Length; t += 3)
                {
                    int a = triangles[t], b = triangles[t + 1], c = triangles[t + 2];
                    bool allTorso = torsoVertex[a] && torsoVertex[b] && torsoVertex[c];
                    if (allTorso)
                    {
                        lower.Clip(a, b, c, height, -1f);
                        upper.Clip(a, b, c, height, 1f);
                    }
                    else
                    {
                        int up3 = (upperVertex[a] ? 1 : 0) + (upperVertex[b] ? 1 : 0) + (upperVertex[c] ? 1 : 0);
                        if (up3 < 3)
                        {
                            lower.Add(a, b, c);
                        }

                        if (up3 > 0)
                        {
                            upper.Add(a, b, c);
                        }
                    }

                    int crossings = 0;
                    for (int e = 0; e < 3; e++)
                    {
                        int from = triangles[t + e];
                        int to = triangles[t + (e + 1) % 3];
                        if ((height[from] > 0f) == (height[to] > 0f) || !(torsoVertex[from] || torsoVertex[to]))
                        {
                            continue;
                        }

                        Vector3 crossing = Vector3.Lerp(vertices[from], vertices[to], height[from] / (height[from] - height[to])) - cutPoint;
                        float x = Vector3.Dot(crossing, right);
                        float y = Vector3.Dot(crossing, front);
                        minRight = Mathf.Min(minRight, x);
                        maxRight = Mathf.Max(maxRight, x);
                        minFront = Mathf.Min(minFront, y);
                        maxFront = Mathf.Max(maxFront, y);
                        contour.Add(new Vector2(x, y));
                        contourColumn.Add(uvs.Length > 0 ? Mathf.Lerp(uvs[from].x, uvs[to].x, height[from] / (height[from] - height[to])) : -1f);
                        crossings++;
                    }

                    if (crossings % 2 == 1)
                    {
                        contour.RemoveAt(contour.Count - 1); // Un tramo del contorno son dos puntos.
                        contourColumn.RemoveAt(contourColumn.Count - 1);
                    }
                    else if (crossings > 0)
                    {
                        bool skinTriangle = IsIn(skin, triangles[t]) && IsIn(skin, triangles[t + 1]) && IsIn(skin, triangles[t + 2]);
                        contourSkin.Add(skinTriangle);
                    }
                }

                lower.EndSubMesh();
                upper.EndSubMesh();
            }

            Mesh lowerMesh = lower.ToMesh(source, source.name + " (abajo)");
            Mesh upperMesh = upper.ToMesh(source, source.name + " (arriba)");

            Vector3 center = cutPoint;
            Vector3 halfRight = right * spineLength;
            Vector3 halfFront = front * spineLength * 0.7f;
            if (maxRight > minRight && maxFront > minFront)
            {
                center += right * (0.5f * (minRight + maxRight)) + front * (0.5f * (minFront + maxFront));
                halfRight = right * (0.5f * (maxRight - minRight));
                halfFront = front * (0.5f * (maxFront - minFront));
            }

            // El contorno real del corte: hasta dónde llega el tronco en cada dirección (en semiejes de la sección). El
            // shader solo pinta la sección dentro, así que los costados del cuerpo junto al corte no se pintan como corte.
            // Y por dentro, hasta dónde llega la piel: entre ella y el contorno está la ropa cortada, que se pinta del color
            // de su prenda (la columna del atlas de su tramo más de fuera) y no de carne.
            var rim = new float[SectionRimSectors];
            var skinRim = new float[SectionRimSectors];
            var clothRim = new float[SectionRimSectors];
            var clothColumn = new float[SectionRimSectors];
            for (int i = 0; i < SectionRimSectors; i++)
            {
                clothColumn[i] = -1f;
            }

            if (maxRight > minRight && maxFront > minFront)
            {
                var middle = new Vector2(0.5f * (minRight + maxRight), 0.5f * (minFront + maxFront));
                var half = new Vector2(0.5f * (maxRight - minRight), 0.5f * (maxFront - minFront));
                for (int i = 0; i + 1 < contour.Count; i += 2)
                {
                    bool skinSegment = contourSkin[i / 2];
                    for (int step = 0; step <= 8; step++)
                    {
                        Vector2 point = Vector2.Lerp(contour[i], contour[i + 1], step / 8f) - middle;
                        point = new Vector2(point.x / half.x, point.y / half.y);
                        float angle = Mathf.Atan2(point.y, point.x);
                        int sector = Mathf.FloorToInt((angle + Mathf.PI) / (2f * Mathf.PI) * SectionRimSectors) % SectionRimSectors;
                        float radius = point.magnitude;
                        rim[sector] = Mathf.Max(rim[sector], radius);
                        if (skinSegment)
                        {
                            skinRim[sector] = Mathf.Max(skinRim[sector], radius);
                        }
                        else if (radius > clothRim[sector])
                        {
                            clothRim[sector] = radius;
                            clothColumn[sector] = Mathf.Lerp(contourColumn[i], contourColumn[i + 1], step / 8f);
                        }
                    }
                }
            }

            for (int i = 0; i < rim.Length; i++)
            {
                if (rim[i] <= 0f)
                {
                    rim[i] = 1f; // Sin datos: el óvalo de la sección.
                }

                // Bajo la ropa del tronco no hay piel (el ropero la quita): la tela es una franja fina por el borde.
                if (skinRim[i] <= 0f)
                {
                    skinRim[i] = rim[i] * (1f - ClothBand);
                }

                // Sin ropa por fuera de la piel (piel al aire): todo carne.
                if (clothRim[i] <= skinRim[i] || clothColumn[i] < 0f)
                {
                    skinRim[i] = rim[i] * 2f;
                    clothColumn[i] = -1f;
                }
            }

            Matrix4x4 lowerBind = bindposes[waistIndex];
            Matrix4x4 upperBind = bindposes[chestIndex];
            var shape = new SplitShape
            {
                Lower = lowerMesh,
                Upper = upperMesh,
                LowerCenter = lowerBind.MultiplyPoint3x4(center),
                LowerRight = lowerBind.MultiplyVector(halfRight),
                LowerFront = lowerBind.MultiplyVector(halfFront),
                UpperCenter = upperBind.MultiplyPoint3x4(center),
                UpperRight = upperBind.MultiplyVector(halfRight),
                UpperFront = upperBind.MultiplyVector(halfFront),
            };
            for (int i = 0; i < SectionRimSectors; i++)
            {
                shape.Rim[i / 4][i % 4] = rim[i];
                shape.Skin[i / 4][i % 4] = skinRim[i];
                shape.Cloth[i / 4][i % 4] = clothColumn[i];
            }

            SplitMeshes[source] = shape;
            return shape;
        }

        /// <summary>
        /// Una mitad de la malla partida: los vértices de la original (que se pueden mover) más los nuevos que salen al
        /// recortar triángulos por el plano del corte, y sus triángulos por submalla.
        /// </summary>
        private sealed class HalfBuilder
        {
            public readonly Vector3[] Positions;
            public readonly List<int> Triangles = new List<int>();

            private readonly List<Vector3> _newPositions = new List<Vector3>();
            private readonly List<Vector3> _newNormals = new List<Vector3>();
            private readonly List<Vector2> _newUv0 = new List<Vector2>();
            private readonly List<Vector2> _newUv1 = new List<Vector2>();
            private readonly List<BoneWeight> _newWeights = new List<BoneWeight>();
            private readonly Dictionary<long, int> _edgeVertices = new Dictionary<long, int>();
            private readonly List<int[]> _subMeshes = new List<int[]>();
            private readonly Vector3[] _source;
            private readonly Vector3[] _normals;
            private readonly Vector2[] _uv0;
            private readonly Vector2[] _uv1;
            private readonly BoneWeight[] _weights;

            public HalfBuilder(Mesh mesh, Vector3[] vertices, BoneWeight[] weights)
            {
                _source = vertices;
                Positions = (Vector3[])vertices.Clone();
                _normals = mesh.normals;
                _uv0 = mesh.uv;
                _uv1 = mesh.uv2;
                _weights = weights;
            }

            public void Add(int a, int b, int c)
            {
                Triangles.Add(a);
                Triangles.Add(b);
                Triangles.Add(c);
            }

            /// <summary>
            /// El trozo del triángulo que queda en esta mitad: donde <paramref name="side"/> × altura ≤ 0 (abajo, -1) o
            /// ≥ 0 (arriba, 1). Lo que cruza el plano acaba justo en él.
            /// </summary>
            public void Clip(int a, int b, int c, float[] height, float side)
            {
                int[] corners = { a, b, c };
                System.Span<int> polygon = stackalloc int[4];
                int count = 0;
                for (int i = 0; i < 3; i++)
                {
                    int from = corners[i];
                    int to = corners[(i + 1) % 3];
                    float fromDistance = height[from] * side;
                    float toDistance = height[to] * side;
                    if (fromDistance >= 0f)
                    {
                        polygon[count++] = from;
                    }

                    if ((fromDistance > 0f && toDistance < 0f) || (fromDistance < 0f && toDistance > 0f))
                    {
                        polygon[count++] = EdgeVertex(from, to, height);
                    }
                }

                for (int i = 1; i + 1 < count; i++)
                {
                    Add(polygon[0], polygon[i], polygon[i + 1]);
                }
            }

            /// <summary>El vértice nuevo donde la arista corta el plano (uno por arista, compartido por sus triángulos).</summary>
            private int EdgeVertex(int from, int to, float[] height)
            {
                long key = from < to ? ((long)from << 32) | (uint)to : ((long)to << 32) | (uint)from;
                if (_edgeVertices.TryGetValue(key, out int index))
                {
                    return index;
                }

                float t = height[from] / (height[from] - height[to]);
                _newPositions.Add(Vector3.Lerp(_source[from], _source[to], t));
                _newNormals.Add(Vector3.Lerp(_normals[from], _normals[to], t).normalized);
                _newUv0.Add(_uv0.Length > 0 ? Vector2.Lerp(_uv0[from], _uv0[to], t) : Vector2.zero);
                _newUv1.Add(_uv1.Length > 0 ? Vector2.Lerp(_uv1[from], _uv1[to], t) : Vector2.zero);
                _newWeights.Add(_weights[t < 0.5f ? from : to]);
                index = _source.Length + _newPositions.Count - 1;
                _edgeVertices.Add(key, index);
                return index;
            }

            public void EndSubMesh()
            {
                _subMeshes.Add(Triangles.ToArray());
            }

            public Mesh ToMesh(Mesh source, string name)
            {
                int count = _source.Length + _newPositions.Count;
                var positions = new List<Vector3>(Positions);
                positions.AddRange(_newPositions);
                var normals = new List<Vector3>(_normals);
                normals.AddRange(_newNormals);
                var weights = new List<BoneWeight>(_weights);
                weights.AddRange(_newWeights);

                var mesh = new Mesh
                {
                    name = name,
                    hideFlags = HideFlags.DontSave,
                    indexFormat = count > ushort.MaxValue ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16,
                };
                mesh.SetVertices(positions);
                mesh.SetNormals(normals);
                if (_uv0.Length > 0)
                {
                    var uv0 = new List<Vector2>(_uv0);
                    uv0.AddRange(_newUv0);
                    mesh.SetUVs(0, uv0);
                }

                if (_uv1.Length > 0)
                {
                    var uv1 = new List<Vector2>(_uv1);
                    uv1.AddRange(_newUv1);
                    mesh.SetUVs(1, uv1);
                }

                mesh.boneWeights = weights.ToArray();
                mesh.bindposes = source.bindposes;
                mesh.subMeshCount = _subMeshes.Count;
                for (int s = 0; s < _subMeshes.Count; s++)
                {
                    mesh.SetTriangles(_subMeshes[s], s, false);
                }

                mesh.bounds = source.bounds;
                return mesh;
            }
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
