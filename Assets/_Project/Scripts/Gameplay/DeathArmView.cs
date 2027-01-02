using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La mano de la Muerte en primera persona (T6b). Modelo, rig y animaciones salen de Blender
    /// (Tools/Blender/create_death_arm.py → Resources/DeathArm/DeathArm.fbx).
    ///
    ///  - La principal no pinta la capa <see cref="ArmsLayerName"/>: lo hace <see cref="ArmsPass"/> encima de su imagen, vista
    ///    desde una cámara apagada que solo pone el ojo. Así la mano nunca atraviesa paredes ni gente.
    ///  - Reposo en bucle, balanceo al andar (por código) y "tocar" con <see cref="TryStartTouch"/>.
    ///    <see cref="Contact"/> se lanza cuando el dedo llega (<see cref="ContactTime"/>), que es
    ///    cuando muere el peatón.
    ///  - Se orienta a partir de los huesos (antebrazo → mano, índice → pulgar), sin depender de
    ///    los ejes con que se exportó el FBX.
    /// Se crea sola al cargar la escena; solo se ve en primera persona.
    /// </summary>
    [DefaultExecutionOrder(20)]
    public sealed class DeathArmView : MonoBehaviour
    {
        public const string ArmsLayerName = "FirstPersonArms";
        private static string ResourcePath => WeaponSurface.LowPoly ? "DeathArm/DeathArmToon" : "DeathArm/DeathArm";

        /// <summary>Segundos desde que empieza "tocar" hasta que el dedo llega (fotograma 9 a 30 fps en Blender).</summary>
        public const float ContactTime = 9f / 30f;

        [Header("Encuadre (espacio de la cámara: x derecha, y arriba, z delante)")]
        [Tooltip("Dónde queda la muñeca en reposo.")]
        [SerializeField] private Vector3 wristPosition = new Vector3(0.16f, -0.19f, 0.42f);
        [Tooltip("Hacia dónde apunta el antebrazo.")]
        [SerializeField] private Vector3 armDirection = new Vector3(-0.28f, 0.32f, 1f);
        [SerializeField, Min(0.1f)] private float scale = 1.15f;

        [Header("Tocar")]
        [Tooltip("Metros que puede estirarse el brazo hacia el objetivo, además de su gesto de tocar.")]
        [SerializeField, Min(0f)] private float maxStretch = 2.4f;
        [Tooltip("Margen (m) entre la punta del dedo y el objetivo para contar como tocado.")]
        [SerializeField, Min(0f)] private float touchTolerance = 0.25f;

        [Header("Materiales")]
        [SerializeField] private Color boneColor = new Color(0.86f, 0.83f, 0.75f);
        [SerializeField] private Color clothColor = new Color(0.165f, 0.16f, 0.185f);

        [Tooltip("Color (HDR) con el que brilla la mano al recoger un alma.")]
        [SerializeField, ColorUsage(false, true)] private Color soulGlowColor = new Color(2.2f, 0.15f, 0.3f);

        [Tooltip("Lo rápido que se apaga ese brillo (1/s).")]
        [SerializeField, Min(0.1f)] private float glowFade = 4f;

        private FirstPersonPlayer _player;
        private Camera _mainCamera;
        private Camera _armsCamera;
        private Transform _lens;
        private ArmsPass _armsPass;
        private bool _visible;
        private Transform _pivot;
        private GameObject _model;
        private AnimationClip _idle;
        private AnimationClip _touch;
        private float _idleTime;
        private float _touchTime = -1f;
        private bool _contactSent;
        private readonly System.Collections.Generic.List<Material> _boneMaterials = new System.Collections.Generic.List<Material>();
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private Transform _hand;
        private float _glow;
        private FingerClaws _claws;
        private float _appliedGlow = -1f;
        private readonly StepSway _steps = new StepSway();
        private float _lowered; // 0..1: la mano baja mientras está abierto el árbol de mejoras.
        private float _away = 1f; // 0..1: lo apartada que está por haber un arma en su lugar.
        private Vector3 _fingertipAtContact;
        private Vector3 _fingerAtContact; // Hacia dónde apunta el índice en ese instante.
        private bool _hasTarget;
        private Vector3 _targetWorld;
        private bool _targetReachable;
        private Transform _indexTip;
        private Transform _indexMid;
        /// <summary>Fin de la pausa tras el toque en la animación de Blender (fotograma 13 a 30 fps).</summary>
        private const float HoldEnd = 13f / 30f;

        public static DeathArmView Instance { get; private set; }

        /// <summary>
        /// Se lanza cuando el dedo llega en una animación de tocar. El argumento dice si ha llegado
        /// de verdad al objetivo (false si no había objetivo o estaba más lejos de lo que se estira el brazo).
        /// </summary>
        public event Action<bool> Contact;

        /// <summary>Aparta la mano suelta: hay un arma en su lugar (<see cref="WeaponView"/>).</summary>
        public bool HandHidden { get; set; }

        /// <summary>Dónde llegan las almas cuando la mano suelta está escondida.</summary>
        public Transform HandOverride { get; set; }

        /// <summary>Cámara desde la que se ven los brazos y las armas. Apagada: los dibuja <see cref="ArmsPass"/>.</summary>
        public Camera ArmsCamera => _armsCamera;

        /// <summary>
        /// De aquí cuelgan la mano y las armas, bajo la cámara de brazos. Están hechas para <see cref="DesignFieldOfView"/>: con otro
        /// campo de visión en los ajustes, se estiran o se encogen a lo ancho y a lo alto lo justo para que en pantalla queden
        /// igual que siempre. Así la cámara de brazos sigue viendo como la principal, y la boca de un arma o la punta del dedo
        /// están en el mundo donde se ven.
        /// </summary>
        public Transform Lens => _lens;

        /// <summary>Campo de visión (vertical) con el que se colocaron los brazos y las armas.</summary>
        private const float DesignFieldOfView = 55f;

        /// <summary>El paso al andar y al correr (espacio de la cámara); también lo llevan las armas.</summary>
        internal StepSway Steps => _steps;

        /// <summary>El arma que se lleva está haciendo algo (golpe, recarga, sacarla): sin postura de carrera.</summary>
        internal bool WeaponBusy { get; set; }

        /// <summary>0..1: lo bajada que está la mano por tener el árbol de mejoras abierto.</summary>
        public float Lowered => _lowered;

        /// <summary>Un material de hueso más que brilla al recoger almas (las manos que empuñan armas).</summary>
        public void AddGlowMaterial(Material material) => _boneMaterials.Add(material);

        /// <summary>Las garras que van saliendo en los dedos con las habilidades del árbol; null hasta que está la mano.</summary>
        internal FingerClaws Claws => _claws;

        public bool IsReady => _model != null && _touch != null;
        public bool IsTouching => _touchTime >= 0f;

        /// <summary>Si la mano se ve (primera persona, modelo cargado).</summary>
        public bool IsVisible => _model != null && _visible;

        /// <summary>Dónde está la palma en el mundo (la mano va pegada a la cámara).</summary>
        public Vector3 HandPosition => HandOverride != null ? HandOverride.position : _hand != null ? _hand.position : (_mainCamera != null ? _mainCamera.transform.TransformPoint(wristPosition) : Vector3.zero);

        /// <summary>Hace brillar la mano un momento (se suma si llegan varias almas seguidas).</summary>
        public void Glow(float amount)
        {
            _glow = Mathf.Min(_glow + amount, 3f);
        }

        /// <summary>Segundos desde que empezó a tocar (negativo si no toca). El dedo llega en <see cref="ContactTime"/>.</summary>
        public float TouchTime => _touchTime;

        /// <summary>Dónde está ahora la punta del índice en el mundo (la cámara de brazos va en la misma pose que la principal).</summary>
        public bool TryGetFingertip(out Vector3 fingertip, out Vector3 direction)
        {
            if (_indexTip == null || _indexMid == null || HandHidden || !_pivot.gameObject.activeInHierarchy)
            {
                fingertip = direction = Vector3.zero;
                return false;
            }

            direction = (_indexTip.position - _indexMid.position).normalized;
            fingertip = _indexTip.position + direction * ((0.028f + _claws.TouchReach) * scale);
            return true;
        }

        /// <summary>Cuánto (m) puede estirarse el brazo más allá de su posición de tocar para llegar al objetivo.</summary>
        public float MaxStretch => maxStretch;

        internal static void CreateInstance()
        {
            if (FindAnyObjectByType<DeathArmView>() == null)
            {
                new GameObject(nameof(DeathArmView)).AddComponent<DeathArmView>();
            }
        }

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            _claws?.Dispose();
            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>
        /// Empieza a tocar si no está ya tocando. Con <paramref name="target"/> (punto del mundo, p. ej.
        /// el pecho de un peatón) el brazo se estira hasta él para que el dedo llegue de verdad;
        /// sin él, toca el aire. Devuelve false si no puede.
        /// </summary>
        public bool TryStartTouch(Vector3? target)
        {
            if (!IsReady || IsTouching || HandHidden || !_pivot.gameObject.activeInHierarchy)
            {
                return false;
            }

            _touchTime = 0f;
            _contactSent = false;
            _hasTarget = target.HasValue;
            _targetWorld = target ?? Vector3.zero;
            return true;
        }

        /// <summary>Actualiza el punto al que va el dedo mientras toca (el peatón se sigue moviendo).</summary>
        public void UpdateTouchTarget(Vector3 target)
        {
            _targetWorld = target;
        }

        private void LateUpdate()
        {
            if (_model == null && !TrySetup())
            {
                return;
            }

            // Con el árbol abierto la mano baja y se aparta (no tapa los nodos).
            _lowered = Mathf.MoveTowards(_lowered, GameInput.MenuOpen ? 1f : 0f, Time.unscaledDeltaTime * (GameInput.MenuOpen ? 5f : 3.5f));
            // Al sacar un arma se aparta girando desde el hombro, y al guardarla vuelve a subir: lo que tarda WeaponView en cambiar.
            _away = Mathf.MoveTowards(_away, HandHidden ? 1f : 0f, Time.deltaTime * (HandHidden ? 9f : 4.6f));
            _visible = _player != null && _player.isActiveAndEnabled && _player.IsFirstPerson && _lowered < 0.999f;
            _pivot.gameObject.SetActive(_visible && _away < 1f);
            if (!_visible)
            {
                _touchTime = -1f;
                return;
            }

            if (HandHidden)
            {
                _contactSent = true; // Si estaba tocando, ya no llega: se retira con el gesto a medias.
                _touchTime = _away < 1f ? _touchTime : -1f;
            }

            // Sigue a la cámara principal (que el jugador coloca en sus ojos en su LateUpdate), con su
            // mismo campo de visión: así la mano que se estira llega justo a donde se ve al peatón.
            _armsCamera.transform.SetPositionAndRotation(_mainCamera.transform.position, _mainCamera.transform.rotation);
            _armsCamera.fieldOfView = _mainCamera.fieldOfView;
            float wider = Mathf.Tan(0.5f * _mainCamera.fieldOfView * Mathf.Deg2Rad) / Mathf.Tan(0.5f * DesignFieldOfView * Mathf.Deg2Rad);
            _lens.localScale = new Vector3(wider, wider, 1f);

            _claws.Step(Time.deltaTime, !GameInput.MenuOpen && _lowered < 0.3f);
            _steps.Step(_player, IsTouching || WeaponBusy || Controls.AttackHeld || Controls.AttackPressed, Time.deltaTime);
            Animate(Time.deltaTime);
            float lower = _lowered * _lowered * (3f - 2f * _lowered);
            float away = _away * _away; // Se va acelerando y llega frenando.
            var shoulder = new Vector3(0.22f, -0.25f, 0f);
            Quaternion turn = Quaternion.Euler(44f * away, 6f * away, -14f * away) * Quaternion.Euler(0.6f * _steps.Angles); // Gira desde el hombro: a la muñeca le llega de sobra.
            _pivot.localRotation = turn;
            _pivot.localPosition = _steps.Position + ReachOffset() + new Vector3(0.05f, -0.45f, -0.05f) * lower + shoulder - turn * shoulder + new Vector3(0.02f, -0.10f, -0.04f) * away;
            UpdateGlow();
        }

        private void UpdateGlow()
        {
            _glow = Mathf.MoveTowards(_glow, 0f, glowFade * Mathf.Max(_glow, 0.25f) * Time.deltaTime);
            if (Mathf.Abs(_glow - _appliedGlow) < 0.002f)
            {
                return;
            }

            _appliedGlow = _glow;
            Color emission = soulGlowColor * _glow;
            foreach (Material material in _boneMaterials)
            {
                material.SetColor(EmissionColorId, emission);
            }
        }

        /// <summary>
        /// Desplazamiento del brazo para que, en el instante del toque, la punta del dedo esté en el
        /// objetivo: crece hasta el toque, se mantiene un momento y vuelve con el brazo.
        /// </summary>
        private Vector3 ReachOffset()
        {
            if (!IsTouching || !_hasTarget)
            {
                _targetReachable = false;
                return Vector3.zero;
            }

            Vector3 needed = _lens.InverseTransformPoint(_targetWorld) - _fingertipAtContact - _fingerAtContact * (_claws.TouchReach * scale);
            _targetReachable = needed.magnitude <= maxStretch + touchTolerance;
            Vector3 offset = Vector3.ClampMagnitude(needed, maxStretch);

            float weight = _touchTime <= ContactTime
                ? Mathf.SmoothStep(0f, 1f, _touchTime / ContactTime)
                : _touchTime <= HoldEnd
                    ? 1f
                    : Mathf.SmoothStep(1f, 0f, (_touchTime - HoldEnd) / Mathf.Max(_touch.length - HoldEnd, 0.01f));
            return offset * weight;
        }

        private void Animate(float deltaTime)
        {
            // Escondida (con un arma en las manos) solo corre el tiempo: se pone en su postura en el mismo fotograma en que vuelve.
            bool shown = _away < 1f;
            if (_idle != null)
            {
                _idleTime = (_idleTime + deltaTime) % Mathf.Max(_idle.length, 0.01f);
                if (shown)
                {
                    _idle.SampleAnimation(_model, _idleTime);
                }
            }

            if (!IsTouching)
            {
                return;
            }

            _touchTime += deltaTime;
            if (!_contactSent && _touchTime >= ContactTime)
            {
                // Se comprueba con el desplazamiento de este frame: ¿llega la punta del dedo al objetivo?
                _contactSent = true;
                ReachOffset();
                Contact?.Invoke(_hasTarget && _targetReachable);
            }

            if (_touchTime >= _touch.length)
            {
                _touchTime = -1f;
                return;
            }

            if (shown)
            {
                _touch.SampleAnimation(_model, _touchTime);
            }
        }

        // ------------------------------------------------------------ Preparación

        private bool TrySetup()
        {
            _mainCamera = Camera.main;
            _player = FindAnyObjectByType<FirstPersonPlayer>();
            int layer = LayerMask.NameToLayer(ArmsLayerName);
            if (_mainCamera == null || _player == null)
            {
                return false;
            }

            var prefab = Resources.Load<GameObject>(ResourcePath);
            if (prefab == null || layer < 0)
            {
                Debug.LogError($"{nameof(DeathArmView)}: falta Resources/{ResourcePath}.fbx o la capa '{ArmsLayerName}'.", this);
                enabled = false;
                return false;
            }

            foreach (AnimationClip clip in Resources.LoadAll<AnimationClip>(ResourcePath))
            {
                if (clip.name.EndsWith("Idle"))
                {
                    _idle = clip;
                }
                else if (clip.name.EndsWith("Touch"))
                {
                    _touch = clip;
                }
            }

            CreateArmsCamera(layer);

            // Pivote (balanceo) → encuadre → modelo.
            _pivot = new GameObject("Brazo").transform;
            _pivot.SetParent(_lens, false);
            var framing = new GameObject("Encuadre").transform;
            framing.SetParent(_pivot, false);

            _model = Instantiate(prefab, framing, false);
            _model.name = "DeathArm";

            // Fuera del editor, SampleAnimation solo mueve modelos con Animator: sin él, la mano se queda tiesa.
            if (!_model.TryGetComponent(out Animator animator))
            {
                animator = _model.AddComponent<Animator>();
            }

            animator.runtimeAnimatorController = null;
            animator.applyRootMotion = false;

            SetLayerRecursively(_model.transform, layer);
            SetupRenderers();
            _hand = FindDeep(_model.transform, "Hand");
            _indexTip = FindDeep(_model.transform, "Index3");
            _indexMid = FindDeep(_model.transform, "Index2");
            AlignToCamera(framing);
            MeasureFingertip();
            _claws = new FingerClaws();
            _claws.Hang(_model.transform, true);
            return true;
        }

        private void CreateArmsCamera(int layer)
        {
            _mainCamera.cullingMask |= 1 << layer; // Los busca ella y los pinta ArmsPass.

            var cameraObject = new GameObject("Cámara de brazos");
            cameraObject.transform.SetParent(transform, false);
            _armsCamera = cameraObject.AddComponent<Camera>();
            _armsCamera.enabled = false;
            _armsCamera.cullingMask = 1 << layer;
            _armsCamera.nearClipPlane = 0.01f;
            _armsCamera.farClipPlane = 10f;
            _armsCamera.fieldOfView = _mainCamera.fieldOfView;

            _lens = new GameObject("Lente").transform;
            _lens.SetParent(_armsCamera.transform, false);

            _armsPass = new ArmsPass(_armsCamera, 1 << layer);
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        }

        private void OnBeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (_visible && camera == _mainCamera)
            {
                _armsPass.Enqueue(camera);
            }
        }

        private void SetupRenderers()
        {
            foreach (Renderer renderer in _model.GetComponentsInChildren<Renderer>())
            {
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                ArmsPass.KeepInSight(renderer);

                Material[] materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    bool cloth = materials[i] != null && materials[i].name.Contains("Cloth");
                    Material material = WeaponSurface.CreateHand(cloth);
                    if (!WeaponSurface.LowPoly)
                    {
                        material.SetColor("_BaseColor", cloth ? clothColor : boneColor);
                    }

                    if (!cloth)
                    {
                        // Emisión preparada (en negro) para que brille al recoger almas.
                        material.SetColor("_EmissionColor", Color.black);
                        _boneMaterials.Add(material);
                    }

                    materials[i] = material;
                }

                renderer.sharedMaterials = materials;
            }
        }

        /// <summary>
        /// Coloca el modelo para que el antebrazo apunte a <see cref="armDirection"/>, el pulgar quede
        /// a la izquierda (palma abajo) y la muñeca en <see cref="wristPosition"/>.
        /// </summary>
        private void AlignToCamera(Transform framing)
        {
            Transform arm = FindDeep(_model.transform, "Arm");
            Transform hand = FindDeep(_model.transform, "Hand");
            Transform index = FindDeep(_model.transform, "Index1");
            Transform thumb = FindDeep(_model.transform, "Thumb1");
            if (arm == null || hand == null || index == null || thumb == null)
            {
                Debug.LogWarning($"{nameof(DeathArmView)}: faltan huesos en el modelo; se deja sin orientar.", this);
                return;
            }

            if (_idle != null)
            {
                _idle.SampleAnimation(_model, 0f);
            }

            Transform root = _model.transform;
            Vector3 modelForward = root.InverseTransformPoint(hand.position) - root.InverseTransformPoint(arm.position);
            Vector3 modelLeft = root.InverseTransformPoint(thumb.position) - root.InverseTransformPoint(index.position);
            Quaternion model = Quaternion.LookRotation(modelForward, modelLeft);
            Quaternion target = Quaternion.LookRotation(armDirection.normalized, Vector3.left + Vector3.up * 0.25f);
            root.localRotation = target * Quaternion.Inverse(model);
            root.localScale = Vector3.one * scale;

            Vector3 wristInFraming = framing.InverseTransformPoint(hand.position);
            root.localPosition += wristPosition - wristInFraming;
        }

        /// <summary>
        /// Dónde queda la punta del índice, en el espacio de la cámara, en el instante del toque y sin
        /// estirar el brazo: a partir de ahí se calcula cuánto hay que estirarlo para llegar al objetivo.
        /// </summary>
        private void MeasureFingertip()
        {
            Transform tip = FindDeep(_model.transform, "Index3");
            Transform before = FindDeep(_model.transform, "Index2");
            if (tip == null || before == null)
            {
                _fingertipAtContact = wristPosition + armDirection.normalized * 0.15f;
                return;
            }

            _touch.SampleAnimation(_model, ContactTime);
            // El hueso marca el nacimiento de la última falange; la punta está una falange más allá.
            const float lastPhalanxLength = 0.028f;
            Vector3 direction = (tip.position - before.position).normalized;
            Vector3 fingertip = tip.position + direction * (lastPhalanxLength * scale);
            _fingertipAtContact = _lens.InverseTransformPoint(fingertip);
            _fingerAtContact = _lens.InverseTransformDirection(direction);

            if (_idle != null)
            {
                _idle.SampleAnimation(_model, 0f);
            }
        }

        private static Transform FindDeep(Transform parent, string name)
        {
            if (parent.name == name)
            {
                return parent;
            }

            foreach (Transform child in parent)
            {
                Transform found = FindDeep(child, name);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        private static void SetLayerRecursively(Transform transform, int layer)
        {
            transform.gameObject.layer = layer;
            foreach (Transform child in transform)
            {
                SetLayerRecursively(child, layer);
            }
        }
    }
}
