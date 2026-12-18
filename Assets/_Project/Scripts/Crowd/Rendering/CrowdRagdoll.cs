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
                if (part is SkinnedMeshRenderer skinned)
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
            ShowStill(false);

            // Las articulaciones guardan sus anclajes y su pose de referencia al activarse el objeto.
            // Por eso se activa ya con la escala definitiva y en pose T: si se escalara después,
            // los anclajes quedarían a la escala anterior y la física estiraría los huesos.
            gameObject.SetActive(false);
            Transform root = transform;
            root.SetPositionAndRotation(feet, rotation);
            root.localScale = Vector3.one * (heightScale * Mathf.Max(agentScale, 0.01f));
            RestoreBindPose();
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

            SetTint(linearTint);
            IsSimulating = true;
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

            if (!_wearsHat)
            {
                return;
            }

            WearHat();
            _hatTime += Time.deltaTime;
            if (head.TransformDirection(_headUp).y < HatFallTilt || _hatTime > HatMaxWearTime)
            {
                DropHat();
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

        /// <summary>Congela el cuerpo donde ha caído: deja de gastar física pero sigue viéndose.</summary>
        public void Freeze()
        {
            SetKinematic(true);
            IsSimulating = false;
            ShowStill(true);
        }

        /// <summary>Vuelve a soltar a la física un cuerpo que estaba quieto (le han dado otro golpe).</summary>
        public void Unfreeze()
        {
            ShowStill(false);
            SetKinematic(false);
            foreach (Rigidbody body in bodies)
            {
                body.WakeUp();
            }

            IsSimulating = true;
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

                if (still)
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
                    _stillRenderers[i].SetPropertyBlock(_properties);
                }

                if (_stillRenderers[i] != null)
                {
                    _stillRenderers[i].enabled = still;
                }

                skinned.enabled = !still;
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
            foreach (Renderer meshRenderer in renderers)
            {
                if (meshRenderer == null)
                {
                    continue;
                }

                meshRenderer.GetPropertyBlock(_properties);
                // SetVector no convierte de gamma a lineal: el valor ya es lineal.
                _properties.SetVector(BaseColorId, new Vector4(linearTint.r, linearTint.g, linearTint.b, linearTint.a));
                _properties.SetVector(GreyId, grey);
                _properties.SetVector(CutId, cut);
                meshRenderer.SetPropertyBlock(_properties);
            }

            if (_still)
            {
                foreach (MeshRenderer copy in _stillRenderers)
                {
                    if (copy != null)
                    {
                        copy.SetPropertyBlock(_properties);
                    }
                }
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
