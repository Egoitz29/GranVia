using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La mano de la Muerte en primera persona (T6b). Modelo, rig y animaciones salen de Blender
    /// (Tools/Blender/create_death_arm.py → Resources/DeathArm/DeathArm.fbx).
    ///
    ///  - Se dibuja con una cámara overlay propia que solo ve la capa <see cref="ArmsLayerName"/>, y la
    ///    principal deja de ver esa capa: así la mano nunca atraviesa paredes ni gente.
    ///  - Tres tomas del FBX mezcladas con un PlayableGraph: reposo (Idle) y andar (Walk, al ritmo de los
    ///    pasos y con más peso cuanto más rápido se va) en bucle, y "tocar" (Touch) encima con
    ///    <see cref="TryStartTouch"/>. <see cref="Contact"/> se lanza cuando el dedo llega
    ///    (<see cref="ContactTime"/>), que es cuando muere el peatón.
    ///  - Un solo material (<see cref="WeaponSurface"/>: paleta con contorno de tinta); el hueso brilla al
    ///    recoger almas (<see cref="Glow"/>).
    ///  - Se orienta a partir de los huesos (antebrazo → mano, índice → pulgar), sin depender de
    ///    los ejes con que se exportó el FBX.
    /// Se crea sola al cargar la escena; solo se ve en primera persona.
    /// </summary>
    [DefaultExecutionOrder(20)]
    public sealed class DeathArmView : MonoBehaviour
    {
        public const string ArmsLayerName = "FirstPersonArms";
        private const string ResourcePath = "DeathArm/DeathArm";

        /// <summary>Segundos desde que empieza "tocar" hasta que el dedo llega (CONTACT_FRAME = 9 a 30 fps en Blender).</summary>
        public const float ContactTime = 9f / 30f;

        /// <summary>Fin de la pausa tras el toque (HOLD_END = 13 en create_death_arm.py): ahí empieza a volver el brazo.</summary>
        private const float HoldEnd = 13f / 30f;

        /// <summary>Lo que sobresale la punta del índice desde el nacimiento de su última falange (m, en Blender).</summary>
        private const float LastPhalanxLength = 0.036f;

        /// <summary>Segundos para entrar en el gesto de tocar y para salir de él.</summary>
        private const float TouchFadeIn = 0.05f;
        private const float TouchFadeOut = 0.12f;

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

        [Header("Balanceo al andar")]
        [SerializeField, Min(0f)] private float bobAmount = 0.012f;
        [Tooltip("Pasos por metro recorrido.")]
        [SerializeField, Min(0f)] private float bobFrequency = 0.9f;

        [Tooltip("Cuánto del balanceo por código conserva la mano suelta (el resto lo pone la toma de andar).")]
        [SerializeField, Range(0f, 1f)] private float bareHandBob = 0.4f;

        [Header("Brillo")]
        [Tooltip("Color (HDR) con el que brilla la mano al recoger un alma.")]
        [SerializeField, ColorUsage(false, true)] private Color soulGlowColor = new Color(2.2f, 0.15f, 0.3f);

        [Tooltip("Lo rápido que se apaga ese brillo (1/s).")]
        [SerializeField, Min(0.1f)] private float glowFade = 4f;

        private FirstPersonPlayer _player;
        private CharacterController _playerBody;
        private Camera _mainCamera;
        private Camera _armsCamera;
        private Transform _pivot;
        private GameObject _model;
        private AnimationClip _idle;
        private AnimationClip _walk;
        private AnimationClip _touch;
        private PlayableGraph _graph;
        private AnimationMixerPlayable _mixer;
        private AnimationClipPlayable _idlePlayable;
        private AnimationClipPlayable _walkPlayable;
        private AnimationClipPlayable _touchPlayable;
        private float _idleTime;
        private float _touchTime = -1f;
        private bool _contactSent;
        private readonly System.Collections.Generic.List<Material> _boneMaterials = new System.Collections.Generic.List<Material>();
        private Transform _hand;
        private float _glow;
        private float _appliedGlow = -1f;
        private float _bobPhase;
        private float _bobWeight;
        private Vector3 _bob;
        private float _lowered; // 0..1: la mano baja mientras está abierto el árbol de mejoras.
        private Vector3 _fingertipAtContact;
        private bool _hasTarget;
        private Vector3 _targetWorld;
        private bool _targetReachable;

        public static DeathArmView Instance { get; private set; }

        /// <summary>
        /// Se lanza cuando el dedo llega en una animación de tocar. El argumento dice si ha llegado
        /// de verdad al objetivo (false si no había objetivo o estaba más lejos de lo que se estira el brazo).
        /// </summary>
        public event Action<bool> Contact;

        /// <summary>Esconde la mano suelta: hay un arma en su lugar (<see cref="WeaponView"/>).</summary>
        public bool HandHidden { get; set; }

        /// <summary>Dónde llegan las almas cuando la mano suelta está escondida.</summary>
        public Transform HandOverride { get; set; }

        /// <summary>Cámara que dibuja brazos y armas por encima de la calle.</summary>
        public Camera ArmsCamera => _armsCamera;

        /// <summary>Balanceo al andar (espacio de la cámara).</summary>
        public Vector3 Bob => _bob;

        /// <summary>0..1: lo bajada que está la mano por tener el árbol de mejoras abierto.</summary>
        public float Lowered => _lowered;

        /// <summary>Un material de hueso más que brilla al recoger almas (las manos que empuñan armas).</summary>
        public void AddGlowMaterial(Material material) => _boneMaterials.Add(material);

        public bool IsReady => _model != null && _touch != null;
        public bool IsTouching => _touchTime >= 0f;

        /// <summary>Si la mano se ve (primera persona, modelo cargado).</summary>
        public bool IsVisible => _model != null && _armsCamera != null && _armsCamera.enabled;

        /// <summary>Dónde está la palma en el mundo (la mano va pegada a la cámara).</summary>
        public Vector3 HandPosition => HandOverride != null ? HandOverride.position : _hand != null ? _hand.position : (_mainCamera != null ? _mainCamera.transform.TransformPoint(wristPosition) : Vector3.zero);

        /// <summary>Hace brillar la mano un momento (se suma si llegan varias almas seguidas).</summary>
        public void Glow(float amount)
        {
            _glow = Mathf.Min(_glow + amount, 3f);
        }

        /// <summary>Cuánto (m) puede estirarse el brazo más allá de su posición de tocar para llegar al objetivo.</summary>
        public float MaxStretch => maxStretch;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateInstance()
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
            if (_graph.IsValid())
            {
                _graph.Destroy();
            }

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
            if (!IsReady || IsTouching || !_pivot.gameObject.activeInHierarchy)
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
            bool visible = _player != null && _player.isActiveAndEnabled && _player.IsFirstPerson && _lowered < 0.999f;
            _armsCamera.enabled = visible;
            _pivot.gameObject.SetActive(visible && !HandHidden);
            if (!visible)
            {
                _touchTime = -1f;
                return;
            }

            if (HandHidden)
            {
                _touchTime = -1f;
            }

            // Sigue a la cámara principal (que el jugador coloca en sus ojos en su LateUpdate), con su
            // mismo campo de visión: así la mano que se estira llega justo a donde se ve al peatón.
            _armsCamera.transform.SetPositionAndRotation(_mainCamera.transform.position, _mainCamera.transform.rotation);
            _armsCamera.fieldOfView = _mainCamera.fieldOfView;

            UpdateBob();
            Animate(Time.deltaTime);
            float lower = _lowered * _lowered * (3f - 2f * _lowered);
            _pivot.localPosition = _bob * (_walk != null ? bareHandBob : 1f) + ReachOffset() + new Vector3(0.05f, -0.45f, -0.05f) * lower;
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
                WeaponSurface.SetGlow(material, emission);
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

            Vector3 needed = _armsCamera.transform.InverseTransformPoint(_targetWorld) - _fingertipAtContact;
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
            if (_idle != null)
            {
                _idleTime = (_idleTime + deltaTime) % Mathf.Max(_idle.length, 0.01f);
            }

            if (IsTouching)
            {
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
                }
            }

            if (!_graph.IsValid())
            {
                // Sin grafo (no debería pasar): la toma que toque, sin mezclas.
                if (IsTouching)
                {
                    _touch.SampleAnimation(_model, _touchTime);
                }
                else if (_idle != null)
                {
                    _idle.SampleAnimation(_model, _idleTime);
                }

                return;
            }

            // Tocar pesa del todo enseguida y suelta al final; el resto se reparte entre reposo y andar.
            float touch = IsTouching
                ? Mathf.Clamp01(_touchTime / TouchFadeIn) * Mathf.Clamp01((_touch.length - _touchTime) / TouchFadeOut)
                : 0f;
            float walk = _walk != null ? Mathf.SmoothStep(0f, 1f, _bobWeight) : 0f;
            if (_idlePlayable.IsValid())
            {
                _idlePlayable.SetTime(_idleTime);
                _mixer.SetInputWeight(0, (1f - touch) * (1f - walk));
            }

            if (_walkPlayable.IsValid())
            {
                // Una toma de andar es una zancada (dos pasos): sigue la fase del balanceo.
                float stride = Mathf.Repeat(_bobPhase / (2f * Mathf.PI), 1f);
                _walkPlayable.SetTime(stride * _walk.length);
                _mixer.SetInputWeight(1, (1f - touch) * walk);
            }

            _touchPlayable.SetTime(Mathf.Clamp(_touchTime, 0f, _touch.length));
            _mixer.SetInputWeight(2, touch);
            _graph.Evaluate(0f);
        }

        /// <summary>Reposo, andar y tocar en un mezclador que se evalúa a mano en cada fotograma.</summary>
        private void BuildGraph()
        {
            Animator animator = _model.GetComponent<Animator>();
            if (animator == null)
            {
                animator = _model.AddComponent<Animator>();
            }

            animator.applyRootMotion = false;
            _graph = PlayableGraph.Create("Mano de la Muerte");
            _graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var output = AnimationPlayableOutput.Create(_graph, "Mano", animator);
            _mixer = AnimationMixerPlayable.Create(_graph, 3);
            output.SetSourcePlayable(_mixer);
            if (_idle != null)
            {
                _idlePlayable = AnimationClipPlayable.Create(_graph, _idle);
                _graph.Connect(_idlePlayable, 0, _mixer, 0);
            }

            if (_walk != null)
            {
                _walkPlayable = AnimationClipPlayable.Create(_graph, _walk);
                _graph.Connect(_walkPlayable, 0, _mixer, 1);
            }

            _touchPlayable = AnimationClipPlayable.Create(_graph, _touch);
            _graph.Connect(_touchPlayable, 0, _mixer, 2);
        }

        private void UpdateBob()
        {
            Vector3 velocity = _playerBody != null ? _playerBody.velocity : Vector3.zero;
            float speed = new Vector2(velocity.x, velocity.z).magnitude;
            _bobPhase += speed * bobFrequency * Time.deltaTime * 2f * Mathf.PI;
            _bobWeight = Mathf.MoveTowards(_bobWeight, Mathf.Clamp01(speed / 2f), Time.deltaTime * 3f);

            // Un ocho suave: baja en cada paso y se mece de lado cada dos.
            _bob = new Vector3(Mathf.Sin(_bobPhase * 0.5f) * 0.6f, -Mathf.Abs(Mathf.Sin(_bobPhase)), 0f) * (bobAmount * _bobWeight);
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
                else if (clip.name.EndsWith("Walk"))
                {
                    _walk = clip;
                }
                else if (clip.name.EndsWith("Touch"))
                {
                    _touch = clip;
                }
            }

            _playerBody = _player.GetComponent<CharacterController>();
            CreateArmsCamera(layer);

            // Pivote (balanceo) → encuadre → modelo.
            _pivot = new GameObject("Brazo").transform;
            _pivot.SetParent(_armsCamera.transform, false);
            var framing = new GameObject("Encuadre").transform;
            framing.SetParent(_pivot, false);

            _model = Instantiate(prefab, framing, false);
            _model.name = "DeathArm";
            SetLayerRecursively(_model.transform, layer);
            SetupRenderers();
            _hand = FindDeep(_model.transform, "Hand");
            AlignToCamera(framing);
            MeasureFingertip();
            BuildGraph();
            return true;
        }

        private void CreateArmsCamera(int layer)
        {
            _mainCamera.cullingMask &= ~(1 << layer);

            var cameraObject = new GameObject("Cámara de brazos");
            cameraObject.transform.SetParent(transform, false);
            _armsCamera = cameraObject.AddComponent<Camera>();
            _armsCamera.cullingMask = 1 << layer;
            _armsCamera.nearClipPlane = 0.01f;
            _armsCamera.farClipPlane = 10f;
            _armsCamera.fieldOfView = _mainCamera.fieldOfView;
            _armsCamera.clearFlags = CameraClearFlags.Depth;

            UniversalAdditionalCameraData armsData = _armsCamera.GetUniversalAdditionalCameraData();
            armsData.renderType = CameraRenderType.Overlay;
            armsData.renderShadows = false;
            _mainCamera.GetUniversalAdditionalCameraData().cameraStack.Add(_armsCamera);
        }

        private void SetupRenderers()
        {
            foreach (Renderer renderer in _model.GetComponentsInChildren<Renderer>())
            {
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                if (renderer is SkinnedMeshRenderer skinned)
                {
                    skinned.updateWhenOffscreen = true; // Los límites del FBX no siguen al brazo estirado.
                }

                // Un solo material: el color sale del atlas y el brillo, del color de vértice g (el hueso).
                var material = WeaponSurface.Create("Mano de la Muerte");
                _boneMaterials.Add(material);
                var materials = new Material[Mathf.Max(1, renderer.sharedMaterials.Length)];
                for (int i = 0; i < materials.Length; i++)
                {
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
            Vector3 direction = (tip.position - before.position).normalized;
            Vector3 fingertip = tip.position + direction * (LastPhalanxLength * scale);
            _fingertipAtContact = _armsCamera.transform.InverseTransformPoint(fingertip);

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
