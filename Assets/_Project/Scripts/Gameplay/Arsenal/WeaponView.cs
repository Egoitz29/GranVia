using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Las armas en primera persona (modelos de Tools/Blender/create_arsenal.py → Resources/Arsenal/Arsenal.fbx,
    /// o create_arsenal_toon.py → ArsenalToon.fbx si está puesto el low poly: mismas piezas y mismos nombres).
    /// Van en la cámara de brazos de <see cref="DeathArmView"/>; mientras hay una en la mano, el brazo suelto
    /// se esconde. Todo el movimiento es por código: sacar y guardar, balanceo, retroceso, corredera,
    /// cambio de cargador, el barrido de la guadaña y el lanzamiento de la granada.
    /// Espacio de cada arma: origen en la empuñadura, z hacia delante, y hacia arriba.
    /// </summary>
    [DefaultExecutionOrder(25)]
    internal sealed class WeaponView : MonoBehaviour
    {
        private static string ResourcePath => WeaponSurface.LowPoly ? "Arsenal/ArsenalToon" : "Arsenal/Arsenal";

        /// <summary>Dónde va la mano izquierda en el mástil de la guadaña (m por encima de la derecha).</summary>
        private const float ScytheLeftGrip = 0.36f;

        /// <summary>Momento del barrido (0..1) en el que la hoja pasa por delante y mata.</summary>
        private const float SwingHit = 0.36f;

        private const float ThrowDuration = 0.78f;
        private const float ThrowRelease = 0.5f;
        private const int TrailSamples = 14;
        private const float TrailTime = 0.13f;

        private sealed class Part
        {
            public Transform Transform;
            public Vector3 Position;
            public Quaternion Rotation;

            public void Move(Vector3 offset) => Transform.SetLocalPositionAndRotation(Position + offset, Rotation);
        }

        private readonly Dictionary<string, Transform> _holders = new Dictionary<string, Transform>();
        private readonly Dictionary<string, Part> _parts = new Dictionary<string, Part>();
        private readonly List<Material> _materials = new List<Material>();
        private readonly Vector3[] _trailBase = new Vector3[TrailSamples];
        private readonly Vector3[] _trailTip = new Vector3[TrailSamples];
        private readonly float[] _trailAge = new float[TrailSamples];
        private DeathArmView _arm;
        private Transform _root;
        private Material _bladeEmber;
        private Transform _handRight;
        private Transform _handLeft;
        private Mesh _trailMesh;
        private Vector3[] _trailVertices;
        private Color[] _trailColors;
        private int _trailCount;

        private WeaponId _shown = WeaponId.None;
        private WeaponId _wanted = WeaponId.None;
        private float _raise;
        private float _kickBack;
        private float _kickUp;
        private float _slide;
        private float _reloadTime = -1f;
        private float _reloadDuration;
        private bool _magazineOutSent;
        private bool _magazineInSent;
        private float _swingTime = -1f;
        private float _swingDuration;
        private float _swingTilt;
        private Action _swingHit;
        private float _throwTime = -1f;
        private Action _throwRelease;
        private Quaternion _lastCamera = Quaternion.identity;
        private Vector2 _sway;
        private float _scythePower;

        public event Action MagazineOut;
        public event Action MagazineIn;

        public bool Ready => _root != null;

        /// <summary>El arma está en la mano y no se está haciendo otra cosa con ella.</summary>
        public bool CanAct => Ready && _shown == _wanted && _raise > 0.85f && _reloadTime < 0f && _throwTime < 0f;

        public bool IsThrowing => _throwTime >= 0f;
        public bool IsSwinging => _swingTime >= 0f && _swingTime < _swingDuration * 0.6f;
        public bool IsReloading => _reloadTime >= 0f;
        public float ReloadProgress => _reloadTime < 0f ? 1f : Mathf.Clamp01(_reloadTime / _reloadDuration);

        /// <summary>La corredera se queda atrás con el cargador vacío.</summary>
        public bool SlideLocked { get; set; }

        /// <summary>0..1: lo mejorada que está la siega. La hoja crece y sus runas arden más.</summary>
        public float ScythePower
        {
            get => _scythePower;
            set => _scythePower = Mathf.Clamp01(value);
        }

        public Vector3 Muzzle => MarkerPosition(_shown == WeaponId.Smg ? "Smg_Muzzle" : "Pistol_Muzzle");
        public Vector3 Ejector => MarkerPosition(_shown == WeaponId.Smg ? "Smg_Eject" : "Pistol_Eject");
        public Transform Eye => _arm.ArmsCamera.transform;

        // ------------------------------------------------------------ Preparación

        public bool Build(DeathArmView arm, Material trailMaterial)
        {
            var prefab = Resources.Load<GameObject>(ResourcePath);
            if (prefab == null)
            {
                Debug.LogError($"{nameof(WeaponView)}: falta Resources/{ResourcePath}.fbx.", this);
                return false;
            }

            _arm = arm;
            int layer = LayerMask.NameToLayer(DeathArmView.ArmsLayerName);
            _root = new GameObject("Armas").transform;
            _root.SetParent(arm.ArmsCamera.transform, false);

            GameObject model = Instantiate(prefab);
            model.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            // Blender mira a +Y y Unity a +Z: según la conversión del FBX puede llegar del revés.
            Transform muzzle = model.transform.Find("Pistol_Muzzle");
            if (muzzle != null && muzzle.position.z < 0f)
            {
                model.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            }

            SetupMaterials(model);
            var children = new List<Transform>();
            foreach (Transform child in model.transform)
            {
                children.Add(child);
            }

            foreach (Transform child in children)
            {
                string group = child.name.Split('_')[0];
                if (!_holders.TryGetValue(group, out Transform holder))
                {
                    holder = new GameObject(group).transform;
                    _holders[group] = holder;
                }

                child.SetParent(holder, true);
                child.gameObject.layer = layer;
                _parts[child.name] = new Part { Transform = child, Position = child.localPosition, Rotation = child.localRotation };
            }

            Destroy(model);
            _handRight = MakeHandPivot("Scythe_HandR", 0f);
            _handLeft = MakeHandPivot("Scythe_HandL", ScytheLeftGrip);
            foreach (Transform holder in _holders.Values)
            {
                holder.SetParent(_root, false);
                holder.gameObject.SetActive(false);
            }

            BuildTrail(trailMaterial, layer);
            return true;
        }

        private Transform MakeHandPivot(string part, float height)
        {
            Transform pivot = new GameObject(part + "_Giro").transform;
            pivot.SetParent(_holders["Scythe"], false);
            _parts[part].Transform.SetParent(pivot, false); // La mano viene con el agarre en su origen.
            pivot.localPosition = new Vector3(0f, height, 0f);
            return pivot;
        }

        private void SetupMaterials(GameObject model)
        {
            var made = new Dictionary<string, Material>();
            foreach (Renderer part in model.GetComponentsInChildren<Renderer>())
            {
                part.shadowCastingMode = ShadowCastingMode.Off;
                part.receiveShadows = false;
                Material[] materials = part.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    string name = materials[i] != null ? materials[i].name : "Steel";
                    bool hand = part.name.Contains("_Hand"); // Las cachas y la calavera también son de hueso, pero no de la mano.
                    string key = name == "Ember" && part.name == "Scythe" ? "BladeEmber" : hand ? "Hand" + name : name;
                    if (!made.TryGetValue(key, out Material material))
                    {
                        material = hand ? WeaponSurface.CreateHand(name == "Cloth") : WeaponSurface.Create(name);
                        made[key] = material;
                        _materials.Add(material);
                        if (name == "Bone")
                        {
                            _arm.AddGlowMaterial(material); // También brilla al recoger almas.
                        }
                    }

                    materials[i] = material;
                }

                part.sharedMaterials = materials;
            }

            made.TryGetValue("BladeEmber", out _bladeEmber);
        }

        private void OnDestroy()
        {
            foreach (Material material in _materials)
            {
                Destroy(material);
            }

            Destroy(_trailMesh);
        }

        // ------------------------------------------------------------ Órdenes

        /// <summary>Guarda lo que haya y saca esta arma (None = la mano desnuda).</summary>
        public void Show(WeaponId weapon)
        {
            if (_wanted == weapon)
            {
                return;
            }

            _wanted = weapon;
            _reloadTime = -1f;
            _swingTime = -1f;
            _swingHit = null;
        }

        public void Kick(float strength)
        {
            _kickBack = Mathf.Min(_kickBack + 0.032f * strength, 0.07f);
            _kickUp = Mathf.Min(_kickUp + 5.5f * strength, 13f);
            _slide = 1f;
        }

        public void Reload(float duration)
        {
            _reloadTime = 0f;
            _reloadDuration = Mathf.Max(duration, 0.2f);
            _magazineOutSent = false;
            _magazineInSent = false;
        }

        /// <summary>Barrido de derecha a izquierda; <paramref name="hit"/> se llama cuando la hoja cruza por delante.</summary>
        public void Swing(float duration, float tilt, Action hit)
        {
            _swingHit?.Invoke(); // Si se encadena otro antes de tiempo, el anterior no se pierde.
            _swingTime = 0f;
            _swingDuration = duration;
            _swingTilt = tilt;
            _swingHit = hit;
            _trailCount = 0;
        }

        /// <summary>Saca una granada, le quita la anilla y la lanza; <paramref name="release"/> al soltarla.</summary>
        public void Throw(Action release)
        {
            _throwTime = 0f;
            _throwRelease = release;
            _reloadTime = -1f;
        }

        /// <summary>Una copia de la granada (sin mano ni anilla) para lanzarla al mundo.</summary>
        public GameObject CloneGrenade(Vector3 position)
        {
            var grenade = new GameObject("Granada");
            grenade.transform.position = position;
            Part body = _parts["Grenade"];
            GameObject copy = Instantiate(body.Transform.gameObject, grenade.transform);
            copy.transform.SetLocalPositionAndRotation(Vector3.zero, body.Rotation);
            copy.layer = 0;
            copy.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.On;
            return grenade;
        }

        // ------------------------------------------------------------ Cada fotograma

        private void LateUpdate()
        {
            if (!Ready)
            {
                return;
            }

            float deltaTime = Time.deltaTime;
            UpdateRaise(deltaTime);
            UpdateSway(deltaTime);

            _kickBack = Mathf.Lerp(_kickBack, 0f, 1f - Mathf.Exp(-14f * deltaTime));
            _kickUp = Mathf.Lerp(_kickUp, 0f, 1f - Mathf.Exp(-11f * deltaTime));
            _slide = Mathf.MoveTowards(_slide, SlideLocked && _shown == WeaponId.Pistol ? 1f : 0f, deltaTime * 15f);

            bool handHidden = _shown != WeaponId.None || _wanted != WeaponId.None || IsThrowing;
            _arm.HandHidden = handHidden;
            _arm.HandOverride = handHidden ? CurrentHand() : null;

            switch (_shown)
            {
                case WeaponId.Scythe:
                    AnimateScythe(deltaTime);
                    break;
                case WeaponId.Pistol:
                case WeaponId.Smg:
                    AnimateGun(deltaTime);
                    break;
            }

            AnimateThrow(deltaTime);
            UpdateTrail(deltaTime);
        }

        private Transform CurrentHand()
        {
            return _shown switch
            {
                WeaponId.Scythe => _handRight,
                WeaponId.Pistol => _holders["Pistol"],
                WeaponId.Smg => _holders["Smg"],
                _ => null,
            };
        }

        private void UpdateRaise(float deltaTime)
        {
            bool away = _shown != _wanted || IsThrowing;
            _raise = Mathf.MoveTowards(_raise, away ? 0f : 1f, deltaTime * (away ? 9f : 4.6f));
            if (_raise > 0f || _shown == _wanted)
            {
                return;
            }

            SetHolder(_shown, false);
            _shown = _wanted;
            SetHolder(_shown, true);
        }

        private void SetHolder(WeaponId weapon, bool active)
        {
            if (weapon != WeaponId.None)
            {
                _holders[weapon.ToString()].gameObject.SetActive(active);
            }
        }

        /// <summary>El arma se queda un poco atrás al girar la vista.</summary>
        private void UpdateSway(float deltaTime)
        {
            Quaternion camera = _arm.ArmsCamera.transform.rotation;
            Vector3 turned = (Quaternion.Inverse(_lastCamera) * camera).eulerAngles;
            _lastCamera = camera;
            var delta = new Vector2(Mathf.DeltaAngle(0f, turned.y), Mathf.DeltaAngle(0f, turned.x));
            _sway = Vector2.ClampMagnitude(_sway + delta * 0.12f, 5f) * Mathf.Exp(-9f * deltaTime);
        }

        /// <summary>Coloca un arma aplicando lo común: paso, guardar, inercia y retroceso.</summary>
        private void Place(Transform holder, Vector3 position, Quaternion rotation)
        {
            float hidden = 1f - Mathf.SmoothStep(0f, 1f, _raise);
            float menu = Mathf.SmoothStep(0f, 1f, _arm.Lowered);
            position += _arm.Bob * 1.3f + new Vector3(-_sway.x * 0.0035f, _sway.y * 0.0035f, -_kickBack)
                        + new Vector3(0.02f, -0.42f, -0.06f) * Mathf.Max(hidden, menu);
            rotation = Quaternion.Euler(-_kickUp + 38f * hidden + _sway.y * 0.8f, -_sway.x * 1.1f, _sway.x * 0.7f) * rotation;
            holder.SetLocalPositionAndRotation(position, rotation);
        }

        // ------------------------------------------------------------ Pistola y metralleta

        private void AnimateGun(float deltaTime)
        {
            bool smg = _shown == WeaponId.Smg;
            Vector3 position = smg ? new Vector3(0.155f, -0.185f, 0.36f) : new Vector3(0.15f, -0.165f, 0.45f);
            Quaternion rotation = smg ? Quaternion.Euler(-1.5f, -3.5f, 0f) : Quaternion.Euler(-1f, -5f, 2f);

            float magazine = 0f; // 0 puesto, 1 fuera.
            float tilt = 0f;
            if (_reloadTime >= 0f)
            {
                _reloadTime += deltaTime;
                float t = _reloadTime / _reloadDuration;
                tilt = Mathf.SmoothStep(0f, 1f, t / 0.16f) * Mathf.SmoothStep(1f, 0f, (t - 0.8f) / 0.2f);
                magazine = t < 0.42f ? Mathf.Clamp01((t - 0.14f) / 0.16f) : 1f - Mathf.Clamp01((t - 0.5f) / 0.16f);
                magazine *= magazine;
                if (!_magazineOutSent && t > 0.14f)
                {
                    _magazineOutSent = true;
                    MagazineOut?.Invoke();
                }

                if (!_magazineInSent && t > 0.62f)
                {
                    _magazineInSent = true;
                    _kickUp += 3f;
                    MagazineIn?.Invoke();
                }

                if (t >= 1f)
                {
                    _reloadTime = -1f;
                }
            }

            position += new Vector3(-0.02f, 0.045f, -0.02f) * tilt;
            rotation = Quaternion.Euler(-16f * tilt, 10f * tilt, (smg ? 24f : 30f) * tilt) * rotation;
            Place(_holders[smg ? "Smg" : "Pistol"], position, rotation);

            Part clip = _parts[smg ? "Smg_Mag" : "Pistol_Mag"];
            clip.Move(new Vector3(0f, -0.3f, smg ? 0f : -0.07f) * magazine);
            clip.Transform.gameObject.SetActive(magazine < 0.98f);
            if (smg)
            {
                _parts["Smg_Bolt"].Move(new Vector3(0f, 0f, -0.04f * _slide));
                // La izquierda deja el puño delantero y acompaña al tambor.
                _parts["Smg_HandL"].Move((new Vector3(0f, -0.06f, -0.07f) + new Vector3(0f, -0.28f, 0f) * magazine) * tilt);
            }
            else
            {
                _parts["Pistol_Slide"].Move(new Vector3(0f, 0f, -0.034f * _slide));
            }
        }

        // ------------------------------------------------------------ Guadaña

        private void AnimateScythe(float deltaTime)
        {
            Transform holder = _holders["Scythe"];
            float breath = Mathf.Sin(Time.time * 1.6f);
            var restPosition = new Vector3(0.25f, -0.25f + 0.004f * breath, 0.52f);
            Quaternion restRotation = Quaternion.Euler(0f, 0f, -3f) * Quaternion.Euler(40f + 0.6f * breath, 0f, 0f) * Quaternion.Euler(0f, 30f, 0f);
            Vector3 position = restPosition;
            Quaternion rotation = restRotation;
            float bothHands = 0f;

            if (_swingTime >= 0f)
            {
                _swingTime += deltaTime;
                float t = _swingTime / _swingDuration;
                if (t >= SwingHit && _swingHit != null)
                {
                    Action hit = _swingHit;
                    _swingHit = null;
                    hit();
                }

                const float WindEnd = 0.2f;
                const float CutEnd = 0.54f;
                float wind = Mathf.SmoothStep(0f, 1f, t / WindEnd);
                float cut = Mathf.SmoothStep(0f, 1f, (t - WindEnd) / (CutEnd - WindEnd));
                float back = Mathf.SmoothStep(0f, 1f, (t - CutEnd) / (1f - CutEnd));
                float yaw = Mathf.Lerp(60f, -70f, cut);
                // Mástil tumbado hacia delante, hoja a la izquierda: barre como segando trigo.
                Quaternion slash = Quaternion.Euler(0f, 0f, _swingTilt) * Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(108f, 0f, 0f);
                Vector3 arc = new Vector3(Mathf.Lerp(0.24f, -0.2f, cut), -0.17f - 0.03f * Mathf.Sin(cut * Mathf.PI), 0.36f + 0.14f * Mathf.Sin(cut * Mathf.PI));
                float blend = wind * (1f - back);
                bothHands = blend;
                position = Vector3.Lerp(restPosition, arc, blend);
                rotation = Quaternion.Slerp(restRotation, slash, blend);
                if (t >= 1f)
                {
                    _swingTime = -1f;
                }
            }

            Place(holder, position, rotation);
            holder.localScale = Vector3.one * Mathf.Lerp(0.92f, 1.12f, _scythePower);
            PoseHand(_handRight, new Vector3(0.24f, -0.62f, 0.02f));
            // En reposo la lleva a una mano; la izquierda sube a agarrarla para dar el tajo.
            _handLeft.localPosition = new Vector3(0f, ScytheLeftGrip, 0f);
            PoseHand(_handLeft, new Vector3(-0.30f, -0.62f, 0.10f));

            _handLeft.position += _root.TransformVector(new Vector3(-0.12f, -0.75f, -0.15f)) * (1f - Mathf.SmoothStep(0f, 1f, bothHands * 1.4f));

            if (_bladeEmber != null)
            {
                float heat = (0.35f + 2.4f * _scythePower) * (1f + 0.18f * Mathf.Sin(Time.time * 2.7f)) + (IsSwinging ? 1.6f : 0f);
                _bladeEmber.SetColor("_EmissionColor", new Color(2.2f, 0.26f, 0.1f) * heat);
            }

            if (_swingTime >= 0f && _swingTime > 0.18f * _swingDuration && _swingTime < 0.6f * _swingDuration)
            {
                // Lomo y punta de la hoja, en el espacio del arma.
                PushTrail(_root.InverseTransformPoint(holder.TransformPoint(new Vector3(-0.25f, 0.92f, 0f))),
                    _root.InverseTransformPoint(holder.TransformPoint(new Vector3(-0.544f, 0.19f, 0f))));
            }
        }

        /// <summary>La mano agarra el mástil y el antebrazo viene siempre del hombro, gire lo que gire el arma.</summary>
        private void PoseHand(Transform pivot, Vector3 shoulder)
        {
            Vector3 grip = _root.InverseTransformPoint(pivot.position);
            Vector3 axis = _root.InverseTransformDirection(pivot.parent.up);
            Vector3 forward = grip - shoulder;
            forward -= axis * Vector3.Dot(forward, axis);
            if (forward.sqrMagnitude > 1e-4f)
            {
                // La muñeca cede un poco hacia el hombro en vez de quedar en ángulo recto con el mástil.
                forward = Vector3.RotateTowards(forward.normalized, (grip - shoulder).normalized, 22f * Mathf.Deg2Rad, 0f);
                axis = Vector3.ProjectOnPlane(axis, forward);
                pivot.rotation = _root.rotation * Quaternion.LookRotation(forward, axis);
            }
        }

        // ------------------------------------------------------------ Granada

        private void AnimateThrow(float deltaTime)
        {
            Transform holder = _holders["Grenade"];
            if (_throwTime < 0f)
            {
                return;
            }

            _throwTime += deltaTime;
            float t = _throwTime / ThrowDuration;
            holder.gameObject.SetActive(t is > 0.1f and < 1f);
            float appear = Mathf.SmoothStep(0f, 1f, (t - 0.1f) / 0.16f);
            float wind = Mathf.SmoothStep(0f, 1f, (t - 0.28f) / 0.14f);
            float fling = Mathf.SmoothStep(0f, 1f, (t - 0.42f) / 0.14f);
            float leave = Mathf.SmoothStep(0f, 1f, (t - 0.62f) / 0.36f);
            Vector3 position = new Vector3(0.14f, -0.13f, 0.42f) + new Vector3(0.06f, -0.40f, -0.05f) * (1f - appear)
                               + new Vector3(0.05f, 0.07f, -0.09f) * (wind * (1f - fling)) + new Vector3(-0.04f, -0.09f, 0.20f) * fling
                               + new Vector3(-0.04f, -0.55f, -0.10f) * leave;
            Quaternion rotation = Quaternion.Euler(-30f * wind + 24f * fling, -6f, 0f);
            holder.SetLocalPositionAndRotation(position, rotation);

            bool released = t >= ThrowRelease;
            _parts["Grenade"].Transform.gameObject.SetActive(!released);
            _parts["Grenade_Lever"].Transform.gameObject.SetActive(!released);
            float pulled = Mathf.Clamp01((t - 0.24f) / 0.08f);
            Part pin = _parts["Grenade_Pin"];
            pin.Transform.gameObject.SetActive(pulled < 1f);
            pin.Move(new Vector3(0.09f, 0.02f, 0f) * pulled);
            if (released && _throwRelease != null)
            {
                Action release = _throwRelease;
                _throwRelease = null;
                release();
            }

            if (t >= 1f)
            {
                _throwTime = -1f;
                holder.gameObject.SetActive(false);
            }
        }

        private Vector3 MarkerPosition(string marker)
        {
            return _parts.TryGetValue(marker, out Part part) ? part.Transform.position : _root.position;
        }

        // ------------------------------------------------------------ Estela de la hoja

        private void BuildTrail(Material material, int layer)
        {
            var trail = new GameObject("Estela de la guadaña") { layer = layer };
            trail.transform.SetParent(_root, false);
            _trailMesh = new Mesh { name = "Estela" };
            _trailMesh.MarkDynamic();
            _trailVertices = new Vector3[TrailSamples * 2];
            _trailColors = new Color[TrailSamples * 2];
            var uvs = new Vector2[TrailSamples * 2];
            var triangles = new int[(TrailSamples - 1) * 6];
            for (int i = 0; i < TrailSamples; i++)
            {
                uvs[2 * i] = new Vector2(0.5f, 0.02f);
                uvs[2 * i + 1] = new Vector2(0.5f, 0.62f);
                if (i < TrailSamples - 1)
                {
                    int v = 2 * i, k = 6 * i;
                    (triangles[k], triangles[k + 1], triangles[k + 2]) = (v, v + 1, v + 2);
                    (triangles[k + 3], triangles[k + 4], triangles[k + 5]) = (v + 1, v + 3, v + 2);
                }
            }

            _trailMesh.vertices = _trailVertices;
            _trailMesh.uv = uvs;
            _trailMesh.triangles = triangles;
            _trailMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 10f);
            trail.AddComponent<MeshFilter>().sharedMesh = _trailMesh;
            var trailRenderer = trail.AddComponent<MeshRenderer>();
            trailRenderer.sharedMaterial = material;
            trailRenderer.shadowCastingMode = ShadowCastingMode.Off;
            trailRenderer.receiveShadows = false;
        }

        private void PushTrail(Vector3 from, Vector3 tip)
        {
            for (int i = Mathf.Min(_trailCount, TrailSamples - 1); i > 0; i--)
            {
                (_trailBase[i], _trailTip[i], _trailAge[i]) = (_trailBase[i - 1], _trailTip[i - 1], _trailAge[i - 1]);
            }

            (_trailBase[0], _trailTip[0], _trailAge[0]) = (from, tip, 0f);
            _trailCount = Mathf.Min(_trailCount + 1, TrailSamples);
        }

        private void UpdateTrail(float deltaTime)
        {
            if (_trailCount == 0)
            {
                return;
            }

            bool any = false;
            for (int i = 0; i < TrailSamples; i++)
            {
                int source = Mathf.Min(i, _trailCount - 1);
                if (i < _trailCount)
                {
                    _trailAge[i] += deltaTime;
                }

                float alpha = i < _trailCount ? Mathf.Clamp01(1f - _trailAge[i] / TrailTime) : 0f;
                any |= alpha > 0f;
                Color color = Color.Lerp(new Color(0.55f, 0.65f, 0.85f), new Color(1f, 0.3f, 0.16f), _scythePower);
                color.a = 0.14f * alpha * alpha;
                _trailVertices[2 * i] = _trailBase[source];
                _trailVertices[2 * i + 1] = _trailTip[source];
                _trailColors[2 * i] = color;
                _trailColors[2 * i + 1] = color;
            }

            _trailMesh.vertices = _trailVertices;
            _trailMesh.colors = _trailColors;
            if (!any)
            {
                _trailCount = 0;
            }
        }
    }
}
