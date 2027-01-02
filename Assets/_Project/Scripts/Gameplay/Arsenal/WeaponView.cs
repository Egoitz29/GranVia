using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Las armas en primera persona. Cada una es un FBX propio en Resources/Arsenal/&lt;Arma&gt;/
    /// (&lt;Arma&gt;.fbx de Tools/Blender/create_arsenal.py, o &lt;Arma&gt;Toon.fbx de create_arsenal_toon.py
    /// si está puesto el low poly: mismas piezas y mismos nombres), y se anima por código en su propio rig
    /// (Weapons/&lt;Arma&gt;/), con sus números en &lt;Arma&gt;Motion.asset junto al FBX.
    /// Aquí solo va lo común: cargarlas, sus materiales, sacarlas y guardarlas, el balanceo y el retroceso.
    /// Van en la cámara de brazos de <see cref="DeathArmView"/>; mientras hay una en la mano, el brazo suelto
    /// se esconde. Espacio de cada arma: origen en la empuñadura, z hacia delante, y hacia arriba.
    /// </summary>
    [DefaultExecutionOrder(25)]
    internal sealed class WeaponView : MonoBehaviour
    {
        /// <summary>La pistola va primero: con su boca se sabe si el FBX llega mirando hacia atrás.</summary>
        private static readonly string[] ModelNames = { "Pistol", "Smg", "Scythe", "Grenade", "Chainsaw", "Knife", "Minigun", "Launcher", "Plague" };

        private readonly Dictionary<WeaponId, WeaponRig> _inHand = new Dictionary<WeaponId, WeaponRig>();
        private readonly List<WeaponRig> _rigs = new List<WeaponRig>();
        private readonly Dictionary<string, Material> _madeMaterials = new Dictionary<string, Material>();
        private DeathArmView _arm;
        private Transform _root;
        private bool? _backwards;
        private ScytheRig _scythe;
        private GunRig _pistol;
        private GunRig _smg;
        private GrenadeRig _grenade;
        private ChainsawRig _chainsaw;
        private KnifeRig _knife;
        private MinigunRig _minigun;
        private LauncherRig _launcher;
        private PlagueRig _plague;
        private PrestigeDress _dress;

        private WeaponId _shown = WeaponId.None;
        private WeaponId _wanted = WeaponId.None;
        private float _raise;
        private Spring _kickBack;
        private Spring _kickUp;
        private Spring _kickRoll;
        private Spring _kickYaw;
        private float _kickStiffness = 190f;
        private float _kickDamping = 0.6f;
        private Quaternion _lastCamera = Quaternion.identity;
        private Vector2 _sway;
        private Spring _swayX;
        private Spring _swayY;
        private Vector3 _lastEye;
        private bool _eyeKnown;
        /// <summary>A partir de aquí (m/s, poco más que andando) ir más deprisa ya no inclina más el arma.</summary>
        private const float MaxLagSpeed = 3f;

        private Spring _moveX; // Velocidad del jugador vista desde la cámara (m/s), suavizada.
        private Spring _moveY;
        private Spring _moveZ;

        public event Action MagazineOut;
        public event Action MagazineIn;
        public event Action MagazineSlap;
        public event Action BoltBack;
        public event Action BoltHome;

        public bool Ready => _root != null;

        /// <summary>El arma está en la mano y no se está haciendo otra cosa con ella.</summary>
        public bool CanAct => Ready && _shown == _wanted && _raise > 0.85f && !AnyBusy();

        public bool IsThrowing => _grenade != null && _grenade.IsThrowing;
        public bool IsSwinging => _scythe != null && _scythe.IsSwinging;
        public bool IsReloading => ReloadingGun() != null || (_minigun != null && _minigun.IsReloading) || (_launcher != null && _launcher.IsReloading);

        public float ReloadProgress => ReloadingGun()?.ReloadProgress
                                       ?? (_minigun != null && _minigun.IsReloading ? _minigun.ReloadProgress : _launcher != null && _launcher.IsReloading ? _launcher.ReloadProgress : 1f);

        /// <summary>La corredera se queda atrás con el cargador vacío (si su <see cref="GunMotion"/> lo dice).</summary>
        public bool SlideLocked { get; set; }

        /// <summary>0..1: lo mejorada que está la siega. La hoja crece y sus runas arden más.</summary>
        public float ScythePower
        {
            get => _scythe != null ? _scythe.Power : 0f;
            set
            {
                if (_scythe != null)
                {
                    _scythe.Power = Mathf.Clamp01(value);
                }
            }
        }

        public Vector3 Muzzle => (ShownGun() ?? _pistol).Muzzle;
        public Vector3 Ejector => (ShownGun() ?? _pistol).Ejector;
        public Transform Eye => _arm.ArmsCamera.transform;

        /// <summary>El objeto bajo la cámara de brazos (en su <see cref="DeathArmView.Lens"/>) del que cuelgan todas las armas.</summary>
        internal Transform Root => _root;

        internal ChainsawRig Chainsaw => _chainsaw;

        internal KnifeRig Knife => _knife;

        internal ScytheRig Scythe => _scythe;

        internal MinigunRig Minigun => _minigun;

        internal LauncherRig Launcher => _launcher;

        /// <summary>El báculo de la plaga encadenada (<see cref="Lab.PlagueChain"/>).</summary>
        internal PlagueRig Plague => _plague;

        /// <summary>La cámara que pinta las armas.</summary>
        internal Camera ArmsCamera => _arm.ArmsCamera;

        // ------------------------------------------------------------ Preparación

        /// <summary>La motosierra, el cuchillo, la minigun, el lanzagranadas y el báculo de la plaga solo existen en low poly.</summary>
        private static string ModelPath(string weapon) =>
            $"Arsenal/{weapon}/{weapon}{(WeaponSurface.LowPoly || weapon == "Chainsaw" || weapon == "Knife" || weapon == "Minigun" || weapon == "Launcher" || weapon == "Plague" ? "Toon" : "")}";

        /// <summary>El arma con sus manos animadas (Tools/Blender/exportar_animaciones_pistola.py), si la hay: solo en low poly.</summary>
        private static string AnimatedPath(string weapon) => $"Arsenal/{weapon}/{weapon}ToonAnim";

        public bool Build(DeathArmView arm, Material trailMaterial)
        {
            var prefabs = new Dictionary<string, GameObject>();
            foreach (string weapon in ModelNames)
            {
                var prefab = Resources.Load<GameObject>(ModelPath(weapon));
                if (prefab == null)
                {
                    Debug.LogError($"{nameof(WeaponView)}: falta Resources/{ModelPath(weapon)}.fbx.", this);
                    return false;
                }

                prefabs[weapon] = prefab;
            }

            _arm = arm;
            int layer = LayerMask.NameToLayer(DeathArmView.ArmsLayerName);
            _root = new GameObject("Armas").transform;
            _root.SetParent(arm.Lens, false);

            var unpacked = new Dictionary<string, (Transform Holder, Dictionary<string, WeaponPart> Parts)>();
            foreach (string weapon in ModelNames)
            {
                unpacked[weapon] = Unpack(weapon, prefabs[weapon], layer);
            }

            AddScytheBlood(unpacked["Scythe"], layer);
            _madeMaterials.TryGetValue("BladeEmber", out Material bladeEmber);
            var pistol = UnpackAnimated("Pistol", layer, out AnimationClip pistolClip) ?? unpacked["Pistol"];
            if (pistolClip != null)
            {
                Destroy(unpacked["Pistol"].Holder.gameObject);
            }

            _pistol = new GunRig(this, "Pistol", pistol.Holder, pistol.Parts, pistolClip);
            _smg = new GunRig(this, "Smg", unpacked["Smg"].Holder, unpacked["Smg"].Parts);
            _scythe = new ScytheRig(this, unpacked["Scythe"].Holder, unpacked["Scythe"].Parts, bladeEmber, trailMaterial, layer);
            _grenade = new GrenadeRig(this, unpacked["Grenade"].Holder, unpacked["Grenade"].Parts);
            _chainsaw = new ChainsawRig(this, unpacked["Chainsaw"].Holder, unpacked["Chainsaw"].Parts);
            _knife = new KnifeRig(this, unpacked["Knife"].Holder, unpacked["Knife"].Parts);
            _minigun = new MinigunRig(this, unpacked["Minigun"].Holder, unpacked["Minigun"].Parts);
            _launcher = new LauncherRig(this, unpacked["Launcher"].Holder, unpacked["Launcher"].Parts);
            _plague = new PlagueRig(this, unpacked["Plague"].Holder, unpacked["Plague"].Parts);
            _inHand[WeaponId.Scythe] = _scythe;
            _inHand[WeaponId.Pistol] = _pistol;
            _inHand[WeaponId.Smg] = _smg;
            _inHand[WeaponId.Chainsaw] = _chainsaw;
            _inHand[WeaponId.Knife] = _knife;
            _inHand[WeaponId.Minigun] = _minigun;
            _inHand[WeaponId.Launcher] = _launcher;
            _inHand[WeaponId.Plague] = _plague;
            _rigs.AddRange(new WeaponRig[] { _scythe, _pistol, _smg, _grenade, _chainsaw, _knife, _minigun, _launcher, _plague });
            foreach (WeaponRig rig in _rigs)
            {
                rig.Holder.SetParent(_root, false);
                rig.Holder.gameObject.SetActive(false);
            }

            _dress = new PrestigeDress(this, _backwards == true);
            arm.Claws.Hang(_root, false);
            return true;
        }

        /// <summary>El arma que se lleva en la mano con ese nombre; el báculo es la del laboratorio. Null si no es ninguna.</summary>
        internal WeaponRig RigOf(WeaponId weapon) => _inHand.TryGetValue(weapon == WeaponId.Lab ? WeaponId.Plague : weapon, out WeaponRig rig) ? rig : null;

        /// <summary>El FBX del que ha salido un arma, con todo en reposo.</summary>
        internal GameObject ModelOf(WeaponRig rig) =>
            Resources.Load<GameObject>(rig is GunRig gun && gun.Animated ? AnimatedPath(rig.Name) : ModelPath(rig.Name));

        /// <summary>El material que comparten todas las piezas que lo llevan, por su nombre en Blender; null si aún no lo lleva ninguna.</summary>
        internal Material SharedMaterial(string name) => _madeMaterials.TryGetValue(name, out Material material) ? material : null;

        /// <summary>Saca las piezas del FBX de un arma a un objeto propio, con los materiales del juego.</summary>
        private (Transform, Dictionary<string, WeaponPart>) Unpack(string weapon, GameObject prefab, int layer)
        {
            GameObject model = Instantiate(prefab);
            model.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            if (_backwards == null && model.transform.Find(weapon + "_Muzzle") is Transform muzzle)
            {
                // Blender mira a +Y y Unity a +Z: según la conversión del FBX puede llegar del revés.
                // Todos se exportan igual, así que lo que diga la pistola vale para todas.
                _backwards = muzzle.position.z < 0f;
            }

            if (_backwards == true)
            {
                model.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            }

            SetupMaterials(model);
            var holder = new GameObject(weapon).transform;
            var parts = new Dictionary<string, WeaponPart>();
            var children = new List<Transform>();
            foreach (Transform child in model.transform)
            {
                children.Add(child);
            }

            foreach (Transform child in children)
            {
                child.SetParent(holder, true);
                child.gameObject.layer = layer;
                parts[child.name] = new WeaponPart { Transform = child, Position = child.localPosition, Rotation = child.localRotation };
            }

            Destroy(model);
            return (holder, parts);
        }

        /// <summary>
        /// Las manchas de la guadaña vienen en su propio FBX (el de la guadaña lleva las manos posadas a mano): se
        /// cuelgan con sus piezas. Son de la hoja low poly; sin ellas, la guadaña no se mancha.
        /// </summary>
        private void AddScytheBlood((Transform Holder, Dictionary<string, WeaponPart> Parts) scythe, int layer)
        {
            var prefab = Resources.Load<GameObject>("Arsenal/Scythe/ScytheBlood");
            if (prefab == null || !WeaponSurface.LowPoly)
            {
                return;
            }

            (Transform holder, Dictionary<string, WeaponPart> stains) = Unpack("ScytheBlood", prefab, layer);
            foreach (KeyValuePair<string, WeaponPart> stain in stains)
            {
                stain.Value.Transform.SetParent(scythe.Holder, false);
                scythe.Parts[stain.Key] = stain.Value;
            }

            Destroy(holder.gameObject);
        }

        /// <summary>
        /// El arma animada: el FBX entero bajo un objeto propio (la animación va por la jerarquía de huesos), con
        /// todas sus piezas por nombre, estén donde estén. Null si no hay FBX animado o no trae animación.
        /// </summary>
        private (Transform Holder, Dictionary<string, WeaponPart> Parts)? UnpackAnimated(string weapon, int layer, out AnimationClip clip)
        {
            clip = null;
            if (!WeaponSurface.LowPoly)
            {
                return null;
            }

            var prefab = Resources.Load<GameObject>(AnimatedPath(weapon));
            if (prefab == null)
            {
                return null;
            }

            foreach (AnimationClip candidate in Resources.LoadAll<AnimationClip>(AnimatedPath(weapon)))
            {
                if (!candidate.name.StartsWith("__preview__", StringComparison.Ordinal))
                {
                    clip = candidate;
                    break;
                }
            }

            if (clip == null)
            {
                Debug.LogWarning($"{nameof(WeaponView)}: Resources/{AnimatedPath(weapon)}.fbx no trae animación; se anima por código.", this);
                return null;
            }

            var holder = new GameObject(weapon).transform;
            GameObject model = Instantiate(prefab, holder, false);
            model.name = weapon + "Anim";
            model.transform.localRotation = _backwards == true ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity;
            SetupMaterials(model);
            var parts = new Dictionary<string, WeaponPart>();
            foreach (Transform child in model.GetComponentsInChildren<Transform>(true))
            {
                child.gameObject.layer = layer;
                parts[child.name] = new WeaponPart { Transform = child, Position = child.localPosition, Rotation = child.localRotation };
            }

            return (holder, parts);
        }

        /// <summary>Los materiales se comparten entre todas las armas: uno por nombre de material del FBX.</summary>
        internal void SetupMaterials(GameObject model)
        {
            foreach (Renderer part in model.GetComponentsInChildren<Renderer>())
            {
                part.shadowCastingMode = ShadowCastingMode.Off;
                part.receiveShadows = false;
                ArmsPass.KeepInSight(part);
                Material[] materials = part.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    string name = materials[i] != null ? materials[i].name : "Steel";
                    bool hand = part.name.Contains("_Hand"); // Las cachas y la calavera también son de hueso, pero no de la mano.
                    // La guadaña lleva el morado del juego en las runas y las vendas, no el rojo de las pistolas.
                    bool scythe = part.name == "Scythe";
                    string surface = scythe && name == "Ember" ? "Rune" : scythe && name == "Wrap" ? "VioletWrap" : name;
                    string key = scythe && name == "Ember" ? "BladeEmber" : hand ? "Hand" + name : surface;
                    if (!_madeMaterials.TryGetValue(key, out Material material))
                    {
                        material = hand ? WeaponSurface.CreateHand(name == "Cloth") : WeaponSurface.Create(surface);
                        _madeMaterials[key] = material;
                        if (name == "Bone")
                        {
                            _arm.AddGlowMaterial(material); // También brilla al recoger almas.
                        }
                    }

                    materials[i] = material;
                }

                part.sharedMaterials = materials;
            }
        }

        private void OnDestroy()
        {
            _dress?.Dispose();
            foreach (WeaponRig rig in _rigs)
            {
                rig.Dispose();
            }

            foreach (Material material in _madeMaterials.Values)
            {
                Destroy(material);
            }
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
            foreach (WeaponRig rig in _inHand.Values)
            {
                rig.Cancel();
            }
        }

        public void Kick(float strength)
        {
            GunRig gun = ShownGun();
            GunMotion m = gun != null ? gun.Motion : null;
            float back = m != null ? m.recoilBack : 0.032f;
            float up = m != null ? m.recoilUp : 5.5f;
            float roll = m != null ? m.recoilRoll : 1.5f;
            float yaw = m != null ? m.recoilYaw : 0.8f;
            _kickStiffness = m != null ? m.recoilStiffness : 190f;
            _kickDamping = m != null ? m.recoilDamping : 0.6f;
            if (gun != null && gun.Animated)
            {
                strength *= m.animKick; // El resto del retroceso lo pone la animación del disparo.
            }

            float speed = Mathf.Sqrt(_kickStiffness);
            _kickBack.Hit(back * strength, speed, back * 2.5f);
            _kickUp.Hit(up * strength, speed, up * 2.4f);
            _kickRoll.Hit(UnityEngine.Random.Range(-1f, 1f) * roll * strength, speed, roll * 2f);
            _kickYaw.Hit(UnityEngine.Random.Range(-1f, 1f) * yaw * strength, speed, yaw * 2f);
            gun?.Fired();
            _dress?.Shot(RigOf(_shown));
        }

        public void Reload(float duration) => ShownGun()?.Reload(duration);

        /// <summary>Barrido de derecha a izquierda; <paramref name="hit"/> se llama cuando la hoja cruza por delante.</summary>
        public void Swing(float duration, float tilt, Action hit) => _scythe.Swing(duration, tilt, hit);

        /// <summary>Saca una granada, le quita la anilla y la lanza; <paramref name="release"/> al soltarla.</summary>
        public void Throw(Action release)
        {
            _grenade.Throw(release);
            _pistol.Cancel();
            _smg.Cancel();
            _chainsaw.Cancel();
            _knife.Cancel();
            _minigun.Cancel();
            _launcher.Cancel();
            _plague.Cancel();
        }

        /// <summary>Una copia de la granada (sin mano ni anilla) para lanzarla al mundo.</summary>
        public GameObject CloneGrenade(Vector3 position) => _grenade.Clone(position);

        /// <summary>Una copia de la metralleta para que flote en el mundo («El coro»): sin manos ni brazos y con cada material cambiado por el que dé <paramref name="ghost"/>.</summary>
        /// <param name="depth">Se pinta antes que el color y solo deja el fondo: así, medio transparente, no se le ven las tripas.</param>
        internal GameObject CloneSmg(Func<Material, Material> ghost, Material depth, out Transform muzzle)
        {
            GameObject copy = _smg.CloneAtRest();
            copy.name = "Voz del coro";
            muzzle = copy.transform;
            foreach (Transform piece in copy.GetComponentsInChildren<Transform>(true))
            {
                piece.gameObject.layer = 0;
                if (piece.name.Contains("_Hand"))
                {
                    piece.gameObject.SetActive(false); // Con la mano va el brazo: es la misma malla.
                    continue;
                }

                if (piece.name == "Smg_Muzzle")
                {
                    muzzle = piece;
                }

                if (piece.TryGetComponent(out MeshRenderer part) && piece.TryGetComponent(out MeshFilter filter))
                {
                    MakeGhost(part, filter, ghost, depth);
                }
            }

            copy.SetActive(true);
            return copy;
        }

        /// <summary>Una pieza hecha de sombra: sus materiales cambiados y, debajo, otra vez la malla solo para el fondo (ver WeaponGhost.shader).</summary>
        internal static void MakeGhost(MeshRenderer part, MeshFilter filter, Func<Material, Material> ghost, Material depth)
        {
            Material[] materials = part.sharedMaterials;
            var depths = new Material[materials.Length];
            for (int i = 0; i < materials.Length; i++)
            {
                materials[i] = ghost(PrestigeDress.Plain(materials[i]));
                depths[i] = depth;
            }

            part.sharedMaterials = materials;
            var back = new GameObject("Fondo");
            back.transform.SetParent(part.transform, false);
            back.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
            MeshRenderer backRenderer = back.AddComponent<MeshRenderer>();
            backRenderer.sharedMaterials = depths;
            backRenderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>Una copia de la guadaña (sin manos) para lanzarla al mundo; ver <see cref="ScytheRig.CloneForThrow"/>.</summary>
        public GameObject CloneScythe(out Vector3 tip, out Vector3 heel, out Bounds bounds) => _scythe.CloneForThrow(out tip, out heel, out bounds);

        /// <summary>La punta de la hoja de la guadaña en el mundo.</summary>
        public Vector3 ScytheTip => _scythe.TipPosition;

        /// <summary>
        /// Cambia de arma en el acto, sin guardar ni sacar: para cuando el arma sale volando de las manos o vuelve a
        /// ellas. Hay que pedir lo mismo con <see cref="Show"/> a la vez, o el siguiente frame la vuelve a cambiar.
        /// </summary>
        public void ShowNow(WeaponId weapon)
        {
            foreach (WeaponRig rig in _inHand.Values)
            {
                rig.Cancel();
            }

            SetHolder(_shown, false);
            _shown = _wanted = weapon;
            SetHolder(_shown, true);
            _raise = 1f;
        }

        // ------------------------------------------------------------ Para los rigs

        /// <summary>0 guardada, 1 en la mano.</summary>
        internal float Raise => _raise;

        /// <summary>Se está guardando (para cambiar de arma o para lanzar una granada).</summary>
        internal bool Lowering => _shown != _wanted || IsThrowing;

        /// <summary>Un golpe hacia arriba (grados), como el del retroceso.</summary>
        internal void Nudge(float degrees) => _kickUp.Value += degrees;

        internal void NotifyMagazineOut() => MagazineOut?.Invoke();

        internal void NotifyMagazineIn() => MagazineIn?.Invoke();

        /// <summary>La palmada que lo asienta.</summary>
        internal void NotifyMagazineSlap() => MagazineSlap?.Invoke();

        /// <summary>Se ha tirado del todo de la palanca de carga (al sacar el arma).</summary>
        internal void NotifyBoltBack() => BoltBack?.Invoke();

        /// <summary>Se ha soltado la palanca y ha vuelto de golpe.</summary>
        internal void NotifyBoltHome() => BoltHome?.Invoke();

        /// <summary>Coloca un arma aplicando lo común: paso, guardar, inercia y retroceso.</summary>
        internal void Place(Transform holder, Vector3 position, Quaternion rotation, bool animatedRaise = false)
        {
            // Si el arma se saca y se guarda con su animación, aquí no se esconde: solo baja con el menú.
            float hidden = animatedRaise ? 0f : 1f - Mathf.SmoothStep(0f, 1f, _raise);
            float menu = Mathf.SmoothStep(0f, 1f, _arm.Lowered);
            float swayX = _swayX.Value;
            float swayY = _swayY.Value;

            // Respira: un vaivén lento para que el arma no parezca clavada a la pantalla.
            float time = Time.time;
            float calm = 1f - Mathf.Max(hidden, menu);
            Vector3 breath = new Vector3(Mathf.Sin(time * 0.9f) * 0.003f, Mathf.Sin(time * 1.8f) * 0.0025f, 0f) * calm;
            float breathPitch = Mathf.Sin(time * 1.8f + 0.6f) * 0.7f * calm;
            float breathRoll = Mathf.Sin(time * 0.9f + 1.1f) * 0.8f * calm;

            // Al andar se queda atrás y se inclina hacia donde se va; el paso la balancea.
            float moveX = _moveX.Value;
            float moveY = _moveY.Value;
            float moveZ = _moveZ.Value;
            Vector3 step = _arm.Steps.Position;
            Vector3 stepTurn = _arm.Steps.Angles;
            Vector3 lag = new Vector3(-moveX * 0.006f, -moveY * 0.004f, -moveZ * 0.005f);

            // Al sacarla entra girando desde abajo a la derecha.
            float swing = hidden * hidden;

            // El retroceso empuja hacia atrás y algo hacia abajo (la muñeca hace de bisagra) y levanta la boca.
            float back = _kickBack.Value;
            position += step + breath + lag
                        + new Vector3(-swayX * 0.005f + _kickYaw.Value * 0.0015f, swayY * 0.005f - back * 0.18f + _kickUp.Value * 0.0006f, -back)
                        + new Vector3(0.02f, -0.42f, -0.06f) * Mathf.Max(hidden, menu) + new Vector3(0.08f, 0f, 0f) * swing;
            rotation = Quaternion.Euler(-_kickUp.Value + 38f * hidden + swayY * 1.1f + breathPitch + moveZ * 0.8f + stepTurn.x,
                           -swayX * 1.5f + _kickYaw.Value + stepTurn.y - 18f * swing,
                           swayX * 1f + _kickRoll.Value + breathRoll - moveX * 2.2f + stepTurn.z - 35f * swing) * rotation;
            holder.SetLocalPositionAndRotation(position, rotation);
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

            _kickBack.Step(0f, _kickStiffness, _kickDamping, deltaTime);
            _kickUp.Step(0f, _kickStiffness * 0.8f, _kickDamping, deltaTime); // La boca baja un poco después que el cuerpo.
            _kickRoll.Step(0f, _kickStiffness * 0.7f, _kickDamping, deltaTime);
            _kickYaw.Step(0f, _kickStiffness * 0.7f, _kickDamping, deltaTime);

            _inHand.TryGetValue(_shown, out WeaponRig shown);
            bool handHidden = _shown != WeaponId.None || _wanted != WeaponId.None || IsThrowing;
            _arm.HandHidden = handHidden;
            _arm.WeaponBusy = Lowering || _raise < 1f || IsSwinging || AnyBusy() || Mathf.Abs(_kickUp.Value) > 0.4f;
            _arm.HandOverride = handHidden ? shown?.Hand : null;

            shown?.Animate(deltaTime);
            foreach (WeaponRig rig in _rigs)
            {
                rig.Tick(deltaTime);
            }

            _dress.Step(deltaTime);
        }

        private void UpdateRaise(float deltaTime)
        {
            bool away = Lowering;
            _inHand.TryGetValue(_shown, out WeaponRig rig);
            float time = rig == null ? (away ? 1f / 9f : 1f / 4.6f) : away ? rig.LowerTime : rig.RaiseTime;
            _raise = Mathf.MoveTowards(_raise, away ? 0f : 1f, deltaTime / Mathf.Max(time, 0.01f));
            if (_raise > 0f || _shown == _wanted)
            {
                return;
            }

            SetHolder(_shown, false);
            CleanBlood();
            _shown = _wanted;
            SetHolder(_shown, true);
        }

        /// <summary>
        /// Al cambiar de arma se va la sangre de todas, justo cuando la de antes ya está guardada y la nueva aún no ha salido:
        /// no se ve. La guadaña que se lanza y vuelve a las manos pasa por <see cref="ShowNow"/>, no por aquí, y la conserva.
        /// </summary>
        private void CleanBlood()
        {
            foreach (WeaponRig rig in _rigs)
            {
                rig.CleanBlood();
            }
        }

        private void SetHolder(WeaponId weapon, bool active)
        {
            if (_inHand.TryGetValue(weapon, out WeaponRig rig))
            {
                rig.Holder.gameObject.SetActive(active);
            }
        }

        /// <summary>El arma se queda un poco atrás al girar la vista.</summary>
        private void UpdateSway(float deltaTime)
        {
            Quaternion camera = _arm.ArmsCamera.transform.rotation;
            Vector3 turned = (Quaternion.Inverse(_lastCamera) * camera).eulerAngles;
            _lastCamera = camera;
            var delta = new Vector2(Mathf.DeltaAngle(0f, turned.y), Mathf.DeltaAngle(0f, turned.x));
            _sway = Vector2.ClampMagnitude(_sway + delta * 0.14f, 6f) * Mathf.Exp(-9f * deltaTime);
            // Lo sigue con un muelle blando: se queda atrás, llega y se pasa un poco.
            _swayX.Step(_sway.x, 80f, 0.45f, deltaTime);
            _swayY.Step(_sway.y, 80f, 0.45f, deltaTime);

            // Cuánto y hacia dónde se mueve el jugador, en el espacio de la cámara.
            Transform eye = _arm.ArmsCamera.transform;
            Vector3 local = Vector3.zero;
            if (_eyeKnown && deltaTime > 0.0001f)
            {
                local = Quaternion.Inverse(camera) * ((eye.position - _lastEye) / deltaTime);
                if (local.sqrMagnitude > 400f)
                {
                    local = Vector3.zero; // Un salto de sitio (teletransporte, reaparecer), no un paso.
                }
            }

            _lastEye = eye.position;
            _eyeKnown = true;
            float fall = Mathf.Clamp(local.y, -7f, 7f);
            local.y = 0f;
            local = Vector3.ClampMagnitude(local, MaxLagSpeed);
            local.y = fall;
            _moveX.Step(local.x, 45f, 0.5f, deltaTime);
            _moveY.Step(local.y, 45f, 0.5f, deltaTime);
            _moveZ.Step(local.z, 45f, 0.5f, deltaTime);
        }

        /// <summary>Un muelle con freno: va hacia su objetivo, se pasa un poco y se asienta.</summary>
        private struct Spring
        {
            public float Value;
            public float Speed;

            /// <summary>Un golpe: salta casi todo de una vez y sigue subiendo un poco; nunca pasa de limit.</summary>
            public void Hit(float amount, float frequency, float limit)
            {
                Value += amount * 0.8f;
                Speed += amount * 0.6f * frequency;
                if (Mathf.Abs(Value) > limit)
                {
                    Value = Mathf.Sign(Value) * limit;
                    Speed = 0f;
                }
            }

            public void Step(float target, float stiffness, float damping, float deltaTime)
            {
                float frequency = Mathf.Sqrt(stiffness);
                // Pasos pequeños: con un fotograma largo el muelle no se dispara.
                int steps = Mathf.CeilToInt(deltaTime * frequency / 0.4f);
                float step = deltaTime / Mathf.Max(steps, 1);
                for (int i = 0; i < steps; i++)
                {
                    Speed += (stiffness * (target - Value) - 2f * damping * frequency * Speed) * step;
                    Value += Speed * step;
                }
            }
        }

        private GunRig ShownGun() => _inHand.TryGetValue(_shown, out WeaponRig rig) ? rig as GunRig : null;

        private GunRig ReloadingGun() => _pistol != null && _pistol.IsReloading ? _pistol : _smg != null && _smg.IsReloading ? _smg : null;

        private bool AnyBusy()
        {
            foreach (WeaponRig rig in _rigs)
            {
                if (rig.Busy)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
