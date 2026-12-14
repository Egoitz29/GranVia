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
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [Tooltip("Animator del personaje. Solo se usa para poner la pose inicial; después lo mueve la física.")]
        [SerializeField] private Animator animator;

        [Tooltip("Clip de andar con el que se horneó la VAT: el ragdoll arranca desde la misma pose.")]
        [SerializeField] private AnimationClip walkClip;

        [Tooltip("Hueso de la cadera (raíz del esqueleto).")]
        [SerializeField] private Transform hips;

        [Tooltip("Cuerpo del pecho: recibe el empujón al morir.")]
        [SerializeField] private Rigidbody chest;

        [Tooltip("Escala que iguala la altura del modelo con la de la malla VAT (altura VAT / altura del modelo).")]
        [SerializeField, Min(0.0001f)] private float heightScale = 1f;

        [SerializeField] private Rigidbody[] bodies = new Rigidbody[0];
        [SerializeField] private Renderer[] renderers = new Renderer[0];

        private MaterialPropertyBlock _properties;
        private Transform[] _bones;
        private Vector3[] _bindPositions;
        private Quaternion[] _bindRotations;
        private Vector3 _hipsRestLocal;
        private bool _hasHipsRest;
        private bool _initialized;

        public Rigidbody[] Bodies => bodies;
        public Transform Hips => hips;
        public bool IsSimulating { get; private set; }

#if UNITY_EDITOR
        /// <summary>Usado por el generador del editor.</summary>
        public void EditorAssign(Animator characterAnimator, AnimationClip clip, Transform hipsBone, Rigidbody chestBody,
            float scale, Rigidbody[] allBodies, Renderer[] allRenderers)
        {
            animator = characterAnimator;
            walkClip = clip;
            hips = hipsBone;
            chest = chestBody;
            heightScale = scale;
            bodies = allBodies;
            renderers = allRenderers;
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
            _bones = System.Array.FindAll(GetComponentsInChildren<Transform>(true), bone => bone != transform);
            _bindPositions = new Vector3[_bones.Length];
            _bindRotations = new Quaternion[_bones.Length];
            for (int i = 0; i < _bones.Length; i++)
            {
                _bindPositions[i] = _bones[i].localPosition;
                _bindRotations[i] = _bones[i].localRotation;
            }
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
        /// Coloca el ragdoll en los pies del peatón con su pose de andar y lo suelta a la física.
        /// <paramref name="velocity"/> es la velocidad que llevaba andando; <paramref name="push"/>
        /// un empujón extra (m/s) en el pecho hacia donde cae.
        /// </summary>
        public void Activate(Vector3 feet, Quaternion rotation, float agentScale, float walkPhase,
            Vector3 velocity, Vector3 push, Color linearTint)
        {
            Initialize();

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

            if (walkClip != null)
            {
                if (!_hasHipsRest && hips != null)
                {
                    // Cadera al inicio del ciclo: la malla VAT anda en el sitio, así que el avance del clip se descarta.
                    SamplePose(0f);
                    _hipsRestLocal = hips.localPosition;
                    _hasHipsRest = true;
                }

                SamplePose(walkPhase * walkClip.length);
                if (hips != null)
                {
                    Vector3 local = hips.localPosition;
                    hips.localPosition = new Vector3(_hipsRestLocal.x, local.y, _hipsRestLocal.z);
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

        /// <summary>Congela el cuerpo donde ha caído: deja de gastar física pero sigue viéndose.</summary>
        public void Freeze()
        {
            SetKinematic(true);
            IsSimulating = false;
        }

        /// <summary>Lo devuelve al pool.</summary>
        public void Deactivate()
        {
            Freeze();
            gameObject.SetActive(false);
        }

        /// <summary>Color base en espacio lineal (igual que <see cref="AgentTint"/> en la malla VAT).</summary>
        public void SetTint(Color linearTint)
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
                meshRenderer.SetPropertyBlock(_properties);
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

        /// <summary>Pone los huesos en la pose del clip de andar en el instante dado (sin controlador de animación).</summary>
        private void SamplePose(float time)
        {
            if (animator == null || walkClip == null)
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
                var clipPlayable = AnimationClipPlayable.Create(graph, walkClip);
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
