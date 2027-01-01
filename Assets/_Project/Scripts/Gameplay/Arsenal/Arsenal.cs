using System.Collections.Generic;
using GranVia.Crowd;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GranVia.Gameplay
{
    /// <summary>Lo que se lleva en la mano. Los nombres coinciden con las carpetas de Resources/Arsenal/ y los prefijos de las piezas de cada FBX.</summary>
    public enum WeaponId
    {
        /// <summary>La mano desnuda.</summary>
        None = 0,
        Scythe = 1,
        Pistol = 2,
        Smg = 3,

        /// <summary>Ranura 4: las armas experimentales en el laboratorio; en la partida, las que se compren en el árbol (el imán de almas) (ver <see cref="Lab.LabArsenal"/>).</summary>
        Lab = 4,

        /// <summary>Tecla 5: se compra en el árbol (en el laboratorio, siempre) (ver <see cref="Arsenal.ChainsawEnabled"/>).</summary>
        Chainsaw = 5,

        /// <summary>Tecla 6: se compra en el árbol (en el laboratorio, siempre) (ver <see cref="Arsenal.KnifeEnabled"/>).</summary>
        Knife = 6,

        /// <summary>Tecla 7: se compra en el árbol (en el laboratorio, siempre) (ver <see cref="Arsenal.MinigunEnabled"/>).</summary>
        Minigun = 7,

        /// <summary>Tecla 8: se compra en el árbol (en el laboratorio, siempre) (ver <see cref="Arsenal.LauncherEnabled"/>).</summary>
        Launcher = 8,

        /// <summary>
        /// Solo el modelo: el báculo que enseña la plaga encadenada (<see cref="Lab.PlagueChain"/>) cuando está en la ranura 4.
        /// No se elige como arma (ver <see cref="Lab.LabWeapon.Shows"/>).
        /// </summary>
        Plague = 9,
    }

    /// <summary>
    /// El arsenal de la Muerte: qué arma se lleva, munición, recarga, disparo y granadas.
    ///
    ///  - 1: la mano; con la siega mejorada, la guadaña (la maneja <see cref="ScytheAttack"/>).
    ///  - 2 pistola, 3 metralleta (o la rueda). R recarga. G lanza una granada con cualquier arma.
    ///  - 5 motosierra (se compra en el árbol, ver <see cref="GranVia.Gameplay.Chainsaw"/>): clic, un tajo; mantenido, corta sin parar.
    ///  - 6 cuchillo de caza (se compra en el árbol, ver <see cref="GranVia.Gameplay.Knife"/>): puñaladas con el clic mantenido.
    ///  - 7 minigun (se compra en el árbol, ver <see cref="GranVia.Gameplay.Minigun"/>): clic mantenido, los cañones giran y dispara.
    ///  - 8 lanzagranadas (se compra en el árbol, ver <see cref="GrenadeLauncher"/>): cada clic, una granada que estalla al chocar.
    ///  - 4 imán de almas (se compra en el árbol; es un arma de <see cref="Lab.LabArsenal"/>).
    ///  - E mantenida (o el botón central del ratón): la rueda de armas (ver <see cref="WeaponWheel"/>).
    ///  - Q con la guadaña en la mano: la lanza como un búmeran, si se ha comprado (ver <see cref="Lab.ScytheBoomerang"/>).
    ///  - Las habilidades que valen con cualquier arma están en <see cref="DeathAbilities"/>.
    ///
    /// Las balas atraviesan a varios si se mejora, empujan el cuerpo por donde entran y también mueven a los
    /// que ya están en el suelo. La explosión lanza los cuerpos hacia fuera. Todo disparo asusta a la calle.
    /// Las armas se consiguen en el árbol (ramas Arsenal, Carnicería y Cosecha); los valores los pone UpgradeSystem.
    /// En el laboratorio las de prueba están todas sin comprarlas.
    /// </summary>
    [DefaultExecutionOrder(-9)]
    public sealed class Arsenal : MonoBehaviour
    {
        private sealed class Gun
        {
            public string Name;
            public int Magazine;
            public int Ammo;
            public float Interval;
            public float ReloadTime;
            public float Range;
            public float SpreadMin;
            public float SpreadMax;
            public float SpreadPerShot;
            public float Impact;
            public float CameraKick;
            public float ModelKick;
            public float ScareRadius;
            public bool Automatic;
            public bool Unlocked;
        }

        /// <summary>Las armas que dan las mejoras (ver <see cref="ApplyUnlocks"/>).</summary>
        public struct Unlocks
        {
            public bool Pistol;
            public bool Smg;
            public int Grenades;
            public bool Knife;
            public bool Chainsaw;
            public bool Minigun;
            public bool Launcher;
            public bool SoulMagnet;
            public int ScytheBoomerang; // Niveles.
            public bool PlagueStaff;
        }

        /// <summary>Las armas de prueba sin comprarlas: en el laboratorio, si se marca en el panel F1; fuera, en las capturas automáticas.</summary>
        internal static bool FreeWeapons => Laboratorio.Active ? Laboratorio.FreeWeapons : DevCapture.Active;

        /// <summary>
        /// La motosierra sin comprarla: en el laboratorio (tecla 5) y en las capturas automáticas (<see cref="DevCapture"/>),
        /// para probarla en la calle. En la partida se compra en el árbol.
        /// </summary>
        internal static bool ChainsawEnabled => FreeWeapons;

        /// <summary>El cuchillo sin comprarlo: en el laboratorio (tecla 6) y en las capturas automáticas. En la partida se compra en el árbol.</summary>
        internal static bool KnifeEnabled => FreeWeapons;

        /// <summary>La minigun sin comprarla: en el laboratorio (tecla 7) y en las capturas automáticas. En la partida se compra en el árbol.</summary>
        internal static bool MinigunEnabled => FreeWeapons;

        /// <summary>El lanzagranadas sin comprarlo: en el laboratorio (tecla 8) y en las capturas automáticas. En la partida se compra en el árbol.</summary>
        internal static bool LauncherEnabled => FreeWeapons;

        internal const float GrenadeRecharge = 7f;
        private const float GrenadeSpeed = 15f;
        private const float GrenadeFuse = 1.7f;
        private const float GrenadeImpulse = 10f;

        /// <summary>Plomo maldito: fuerza de la explosión de cada bala.</summary>
        private const float CursedImpulse = 6f;

        /// <summary>Plomo maldito: radio (m) de la explosión de cada bala con ese nivel: 0,9, 1,3 y 1,7.</summary>
        internal static float CursedRadiusAt(int level) => 0.5f + 0.4f * Mathf.Clamp(level, 1, 3);

        /// <summary>
        /// Tope de la sacudida de cámara de las balas malditas: a 40 por segundo (la minigun) se sumaban más deprisa de
        /// lo que se apagan y la vista temblaba como con una granada continua.
        /// </summary>
        private const float CursedShakeMax = 0.28f;

        /// <summary>Parte del radio de una explosión en la que los cuerpos salen en trozos: la de una granada y la de una bala maldita (solo lo que toca de lleno).</summary>
        private const float GibShare = 0.6f;
        private const float CursedGibShare = 0.35f;

        /// <summary>
        /// Metros desde el centro en los que una bala maldita revienta a un cadáver: se mide a su cadera y tumbado ocupa casi
        /// dos metros, así que basta con apuntarle a la cabeza o a los pies, o con que la bala dé al lado.
        /// </summary>
        private const float CursedBodyReach = 1.5f;

        /// <summary>Lo que se mete entre la gente (m) una granada que acierta de lleno a alguien antes de estallar (ver <see cref="IntoCrowd"/>).</summary>
        private const float CrowdDepth = 1.2f;

        private readonly Gun _pistol = new Gun
        {
            Name = "Pistola", Magazine = 12, Ammo = 12, Interval = 0.17f, ReloadTime = 1.75f, Range = 90f,
            SpreadMin = 0.25f, SpreadMax = 2.2f, SpreadPerShot = 0.7f, Impact = 7.5f, CameraKick = 1.5f, ModelKick = 1f, ScareRadius = 15f,
        };

        private readonly Gun _smg = new Gun
        {
            Name = "Metralleta", Magazine = 50, Ammo = 50, Interval = 0.085f, ReloadTime = 1.9f, Range = 75f,
            SpreadMin = 0.8f, SpreadMax = 3.6f, SpreadPerShot = 0.34f, Impact = 5f, CameraKick = 0.55f, ModelKick = 0.42f, ScareRadius = 20f, Automatic = true,
        };

        private readonly List<CrowdCommands.RayHit> _hits = new List<CrowdCommands.RayHit>();
        private WeaponView _view;
        private WeaponEffects _effects;
        private WeaponSounds _sounds;
        private FirstPersonPlayer _player;
        private ScytheAttack _scythe;
        private Chainsaw _chainsaw;
        private Knife _knife;
        private Minigun _minigun;
        private GrenadeLauncher _launcher;
        private bool _buildFailed;
        private bool _statsApplied;
        private float _nextShot;
        private float _spread;
        private float _hitMarker;
        private float _grenadeTimer;
        private float _debugFireUntil;

        /// <summary>Un clic dado un poco antes de poder usar el arma (acabando de recargarla o de sacarla) vale durante este rato (s).</summary>
        internal const float ClickMemory = 0.25f;

        private float _shotAsked; // Hasta cuándo vale el último clic de la pistola o la metralleta.
        private bool _captureClick; // El clic que capturó el ratón no dispara hasta que se suelta.
        private int _grenadeCapacity;
        private bool _knifeOwned;
        private bool _chainsawOwned;
        private bool _minigunOwned;
        private bool _launcherOwned;

        public static Arsenal Instance { get; private set; }

        /// <summary>Lo elegido con 1, 2 o 3. Con la mano, sale la guadaña si la siega ya tiene radio.</summary>
        public WeaponId Current { get; private set; } = WeaponId.Scythe;

        public bool UsingGun => Current == WeaponId.Pistol || Current == WeaponId.Smg;

        public bool UsingChainsaw => Current == WeaponId.Chainsaw;

        public bool UsingKnife => Current == WeaponId.Knife;

        public bool UsingMinigun => Current == WeaponId.Minigun;

        public bool UsingLauncher => Current == WeaponId.Launcher;

        /// <summary>La guadaña está en la mano (no la mano desnuda, que se saca con 1 aunque ya se tenga la guadaña).</summary>
        public bool WieldsScythe => Current == WeaponId.Scythe && ScytheOwned;

        internal bool ScytheOwned => _scythe != null && _scythe.HasScythe;

        /// <summary>Se pueden lanzar habilidades: en primera persona, con el ratón capturado y sin menús ni la rueda delante. Da igual el arma.</summary>
        internal bool CanCast => _view != null && _player.isActiveAndEnabled && _player.IsFirstPerson && !GameInput.MenuOpen && !GameInput.Cinematic
                                 && !GameInput.WheelOpen && Cursor.lockState == CursorLockMode.Locked;

        /// <summary>El gesto al lanzar una habilidad: el cristal del báculo se enciende o la mano señala (sin tocar a nadie). Con otra arma, nada.</summary>
        internal void CastGesture()
        {
            if (VisibleWeapon() == WeaponId.Plague)
            {
                _view.Plague.Pulse(1f);
            }
            else
            {
                DeathArmView.Instance?.TryStartTouch(null);
            }
        }

        /// <summary>La mano o la guadaña están en uso: manda <see cref="ScytheAttack"/>.</summary>
        public bool HandFree => !GameInput.WheelOpen && !UsingGun && !UsingChainsaw && !UsingKnife && !UsingMinigun && !UsingLauncher && Current != WeaponId.Lab
                                && (_view == null || !_view.IsThrowing) && !(WieldsScythe && Lab.ScytheBoomerang.Busy);

        public bool HasAnyWeapon => _pistol.Unlocked || _smg.Unlocked || _grenadeCapacity > 0 || _knifeOwned || _chainsawOwned || _minigunOwned
                                    || _launcherOwned || SoulMagnetOwned || PlagueStaffOwned;

        /// <summary>Comprado el imán de almas: sale en la ranura 4 (ver <see cref="Lab.SoulMagnet"/>).</summary>
        public bool SoulMagnetOwned { get; private set; }

        /// <summary>Comprado el báculo de plaga: sale en la ranura 4 (ver <see cref="Lab.PlagueChain"/>).</summary>
        public bool PlagueStaffOwned { get; private set; }

        /// <summary>Comprada la guadaña búmeran: con la guadaña en la mano, Q la lanza (ver <see cref="Lab.ScytheBoomerang"/>).</summary>
        public bool ScytheBoomerangOwned => ScytheBoomerangLevel > 0;

        /// <summary>Niveles comprados de la guadaña búmeran: cada uno la hace llegar más lejos y ser más grande.</summary>
        public int ScytheBoomerangLevel { get; private set; }
        public int Grenades { get; private set; }
        public int GrenadeCapacity => _grenadeCapacity;
        public float GrenadeProgress => Grenades >= _grenadeCapacity ? 1f : Mathf.Clamp01(_grenadeTimer / GrenadeRecharge);

        /// <summary>Segundos que faltan para la siguiente granada.</summary>
        internal float GrenadeSecondsLeft => GrenadeRecharge - _grenadeTimer;

        /// <summary>Peatones que atraviesa cada bala además del primero.</summary>
        public int Pierce { get; set; }

        /// <summary>El gatillo está apretado ahora mismo (con el ratón, el mando o una captura).</summary>
        internal bool TriggerHeld { get; private set; }

        public float ReloadScale { get; set; } = 1f;

        /// <summary>Factor sobre el cargador de las armas a distancia (ver <see cref="Scaled"/>).</summary>
        public float MagazineScale { get; set; } = 1f;

        /// <summary>Factor sobre lo que tarda cada golpe del cuchillo y la motosierra (la guadaña lo lleva en su recarga).</summary>
        public float MeleeTime { get; set; } = 1f;

        /// <summary>Metros de más del cuchillo y la motosierra.</summary>
        public float MeleeReach { get; set; }

        /// <summary>Factor sobre la espera del báculo.</summary>
        public float MagicWait { get; set; } = 1f;

        /// <summary>Víctimas de más del báculo.</summary>
        public int MagicPower { get; set; }

        /// <summary>Un cargador de <paramref name="magazine"/> balas con las mejoras.</summary>
        internal int Scaled(int magazine) => Mathf.Max(1, Mathf.RoundToInt(magazine * MagazineScale));

        public float BlastRadius { get; set; } = 4f;

        /// <summary>Cuánto suben los cuerpos en la explosión de la granada (fuerza hacia arriba por cada m/s de empuje).</summary>
        public float BlastLift { get; set; } = 1.4f;

        /// <summary>Metros desde el centro de una explosión en los que los cuerpos salen en trozos, como mucho (0 = ninguno).</summary>
        public float GibRadius { get; set; } = 2.5f;

        /// <summary>Plomo maldito, el pacto a distancia: cada bala que acierta estalla y cada granada suelta otras más pequeñas. 0 = sin él.</summary>
        public int CursedLevel { get; set; }

        /// <summary>«Siega continua»: mantener el clic sigue atacando, con cualquier arma que vaya clic a clic (mano, cuchillo, motosierra, guadaña, pistola y báculo).</summary>
        public bool HoldToAttack => _scythe != null && _scythe.HoldToReap;

        private bool CursedRounds => CursedLevel > 0;

        /// <summary>Balas y granadas sin fin (el laboratorio).</summary>
        public bool InfiniteAmmo { get; set; }

        internal WeaponView View => _view;
        internal FirstPersonPlayer Player => _player;
        internal WeaponEffects Effects => _effects;
        internal WeaponSounds Sounds => _sounds;
        internal float Spread => UsingMinigun && _minigun != null ? _minigun.Spread : _spread;
        internal float HitMarker => _hitMarker;

        /// <summary>Se ha dado a alguien: la mira lo marca.</summary>
        internal void MarkHit() => _hitMarker = 1f;
        internal Chainsaw Chainsaw => _chainsaw;
        internal Knife Knife => _knife;
        internal Minigun Minigun => _minigun;
        internal GrenadeLauncher Launcher => _launcher;

        /// <summary>Cuándo disparó por última vez la pistola o la metralleta.</summary>
        internal float LastGunShot { get; private set; } = -10f;

        /// <summary>Balas que han disparado la pistola y la metralleta (el coro las cuenta para disparar a la vez).</summary>
        internal int GunShots { get; private set; }

        internal bool IsUnlocked(WeaponId weapon) => weapon switch
        {
            WeaponId.Pistol => _pistol.Unlocked,
            WeaponId.Smg => _smg.Unlocked,
            WeaponId.Lab => Lab.LabArsenal.Available,
            WeaponId.Chainsaw => ChainsawEnabled || _chainsawOwned,
            WeaponId.Knife => KnifeEnabled || _knifeOwned,
            WeaponId.Minigun => MinigunEnabled || _minigunOwned,
            WeaponId.Launcher => LauncherEnabled || _launcherOwned,
            WeaponId.Plague => false,
            _ => true,
        };

        internal (string name, int ammo, int magazine) GunInfo => Current == WeaponId.Minigun && _minigun != null
            ? ("Minigun", _minigun.Ammo, _minigun.Magazine)
            : Current == WeaponId.Launcher && _launcher != null
            ? (Loc.T("Lanzagranadas", "Grenade launcher"), _launcher.Ammo, _launcher.Magazine)
            : Current == WeaponId.Smg
                ? (Loc.T(_smg.Name, "Submachine gun"), _smg.Ammo, Scaled(_smg.Magazine))
                : (Loc.T(_pistol.Name, "Pistol"), _pistol.Ammo, Scaled(_pistol.Magazine));

        /// <summary>Balas que le quedan a <paramref name="weapon"/> y las que le caben, esté o no en la mano. false si no lleva balas.</summary>
        internal bool TryGetAmmo(WeaponId weapon, out int ammo, out int magazine)
        {
            (ammo, magazine) = weapon switch
            {
                WeaponId.Pistol => (_pistol.Ammo, Scaled(_pistol.Magazine)),
                WeaponId.Smg => (_smg.Ammo, Scaled(_smg.Magazine)),
                WeaponId.Minigun when _minigun != null => (_minigun.Ammo, _minigun.Magazine),
                WeaponId.Launcher when _launcher != null => (_launcher.Ammo, _launcher.Magazine),
                _ => (0, 0),
            };
            return magazine > 0;
        }

        private Gun CurrentGun => Current == WeaponId.Smg ? _smg : Current == WeaponId.Pistol ? _pistol : null;

        internal static void CreateInstance()
        {
            if (FindAnyObjectByType<Arsenal>() == null)
            {
                var host = new GameObject(nameof(Arsenal));
                host.AddComponent<Arsenal>();
                host.AddComponent<ArsenalHud>();
                host.AddComponent<WeaponWheel>();
            }
        }

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>Lo que dan las mejoras. Al conseguir un arma nueva se saca sola.</summary>
        public void ApplyUnlocks(Unlocks unlocks)
        {
            bool pistol = unlocks.Pistol;
            bool smg = unlocks.Smg;
            int grenades = unlocks.Grenades;
            bool newPistol = pistol && !_pistol.Unlocked;
            bool newSmg = smg && !_smg.Unlocked;

            // La que se acaba de comprar se saca sola (si no estaba ya, gratis, en el laboratorio).
            WeaponId bought = WeaponId.None;
            if (unlocks.Knife && !_knifeOwned && !KnifeEnabled)
            {
                bought = WeaponId.Knife;
            }

            if (unlocks.Chainsaw && !_chainsawOwned && !ChainsawEnabled)
            {
                bought = WeaponId.Chainsaw;
            }

            if (unlocks.Minigun && !_minigunOwned && !MinigunEnabled)
            {
                bought = WeaponId.Minigun;
            }

            if (unlocks.Launcher && !_launcherOwned && !LauncherEnabled)
            {
                bought = WeaponId.Launcher;
            }

            bool newMagnet = unlocks.SoulMagnet && !SoulMagnetOwned && !FreeWeapons;
            bool newStaff = unlocks.PlagueStaff && !PlagueStaffOwned && !FreeWeapons;
            _knifeOwned = unlocks.Knife;
            _chainsawOwned = unlocks.Chainsaw;
            _minigunOwned = unlocks.Minigun;
            _launcherOwned = unlocks.Launcher;
            SoulMagnetOwned = unlocks.SoulMagnet;
            PlagueStaffOwned = unlocks.PlagueStaff;
            ScytheBoomerangLevel = unlocks.ScytheBoomerang;
            _pistol.Unlocked = pistol;
            _smg.Unlocked = smg;
            if (grenades > _grenadeCapacity)
            {
                Grenades += grenades - _grenadeCapacity; // La nueva viene ya cargada.
            }

            _grenadeCapacity = grenades;
            Grenades = Mathf.Min(Grenades, _grenadeCapacity);
            if (!IsUnlocked(Current))
            {
                Current = WeaponId.Scythe; // Partida nueva.
                _effects?.Clear();
            }
            else if (_statsApplied && (newPistol || newSmg))
            {
                Current = newSmg ? WeaponId.Smg : WeaponId.Pistol;
            }
            else if (_statsApplied && bought != WeaponId.None)
            {
                Current = bought;
            }
            else if (_statsApplied && newMagnet && Lab.LabArsenal.Instance != null && Lab.LabArsenal.Instance.Pick<Lab.SoulMagnet>())
            {
                Current = WeaponId.Lab;
            }
            else if (_statsApplied && newStaff && Lab.LabArsenal.Instance != null && Lab.LabArsenal.Instance.Pick<Lab.PlagueChain>())
            {
                Current = WeaponId.Lab;
            }

            if (newPistol)
            {
                _pistol.Ammo = Scaled(_pistol.Magazine);
            }

            if (newSmg)
            {
                _smg.Ammo = Scaled(_smg.Magazine);
            }

            _statsApplied = true;
        }

        // ------------------------------------------------------------ Cada fotograma

        private void Update()
        {
            if (_view == null && !TryBuild())
            {
                return;
            }

            _hitMarker = Mathf.MoveTowards(_hitMarker, 0f, Time.deltaTime * 5f);
            Gun gun = CurrentGun;
            _spread = Mathf.MoveTowards(_spread, gun != null ? gun.SpreadMin : 0f, Time.deltaTime * 5.5f);
            RechargeGrenades();

            bool firstPerson = _player.isActiveAndEnabled && _player.IsFirstPerson;
            _view.Show(VisibleWeapon());
            _view.SlideLocked = _pistol.Ammo == 0;
            _view.ScythePower = _scythe != null ? Mathf.InverseLerp(1f, 6f, _scythe.Radius) : 0f;

            bool debugFire = Time.time < _debugFireUntil;
            bool playing = firstPerson && !GameInput.MenuOpen && !GameInput.Cinematic;
            bool blocked = !playing || GameInput.WheelOpen || (Cursor.lockState != CursorLockMode.Locked && !debugFire);
            if (!blocked)
            {
                HandleSelection();
                _view.Show(VisibleWeapon()); // Ya: si no, la recién elegida actuaba un fotograma con la de antes aún en la mano.
            }

            bool clicking = Controls.AttackHeld;
            _captureClick = clicking && (_captureClick || Cursor.lockState != CursorLockMode.Locked);
            bool trigger = debugFire || (clicking && !_captureClick);
            TriggerHeld = trigger && !blocked;
            bool repeat = HoldToAttack || debugFire; // En las capturas se mantiene apretado sin tener la mejora.
            _chainsaw.Tick(UsingChainsaw && playing, trigger && !blocked, repeat, Time.deltaTime);
            _knife.Tick(UsingKnife && playing, trigger && !blocked, repeat);
            bool reloadKey = !blocked && Controls.ReloadPressed;
            _minigun.Tick(UsingMinigun && playing, trigger && !blocked, reloadKey, Time.deltaTime);
            _launcher.Tick(UsingLauncher && playing, trigger && !blocked, reloadKey);
            if (blocked)
            {
                _shotAsked = 0f;
                return; // Con el ratón suelto, el clic es para capturarlo.
            }

            if (Current == WeaponId.Lab)
            {
                Lab.LabArsenal.Instance?.Drive(_view.CanAct);
                return;
            }

            if (WieldsScythe && ScytheBoomerangOwned)
            {
                Lab.ScytheBoomerang.DriveFromScythe(_view.CanAct);
                return;
            }

            if (SentenceSkill.Frozen || (PrestigeRunner.Instance != null && PrestigeRunner.Instance.Wander.Flying))
            {
                return; // Con la calle congelada solo se marca; con el alma en pena fuera, solo se la guía.
            }

            gun = CurrentGun;
            if (gun == null)
            {
                return;
            }

            if (reloadKey)
            {
                TryReload(gun);
            }

            bool pressed = Controls.AttackPressed || debugFire;
            if (Controls.AttackPressed)
            {
                _shotAsked = Time.time + ClickMemory;
            }

            bool automatic = gun.Automatic || HoldToAttack;
            if (!pressed && !(automatic && trigger) && Time.time >= _shotAsked)
            {
                return;
            }

            if (gun.Ammo <= 0)
            {
                if (pressed && !_view.IsReloading)
                {
                    _sounds.Empty();
                }

                if (_view.CanAct)
                {
                    _shotAsked = 0f; // Ese clic ya ha servido: para recargar.
                }

                TryReload(gun);
                return;
            }

            if (!_view.CanAct)
            {
                return;
            }

            // Con pocos FPS la metralleta no pierde cadencia: puede salir más de una bala por fotograma.
            for (int shots = 0; Time.time >= _nextShot && gun.Ammo > 0 && shots < 3; shots++)
            {
                _nextShot = Mathf.Max(_nextShot, Time.time - Time.deltaTime) + gun.Interval;
                Fire(gun, shots == 0);
                _shotAsked = 0f;
                if (!automatic)
                {
                    break;
                }
            }

            if (gun.Ammo <= 0)
            {
                TryReload(gun);
            }
        }

        private WeaponId VisibleWeapon()
        {
            if (Current == WeaponId.Lab)
            {
                Lab.LabWeapon lab = Lab.LabArsenal.Instance != null ? Lab.LabArsenal.Instance.Current : null;
                return lab == null ? WeaponId.None : lab.Shows;
            }

            return Current == WeaponId.Scythe && (!ScytheOwned || Lab.ScytheBoomerang.InFlight) ? WeaponId.None : Current;
        }

        private bool TryBuild()
        {
            if (_buildFailed || DeathArmView.Instance == null || !DeathArmView.Instance.IsReady)
            {
                return false;
            }

            _player = FindAnyObjectByType<FirstPersonPlayer>();
            _scythe = FindAnyObjectByType<ScytheAttack>();
            if (_player == null)
            {
                return false;
            }

            _effects = new GameObject("Efectos de armas").AddComponent<WeaponEffects>();
            _effects.transform.SetParent(transform, false);
            var view = new GameObject("Armas en la mano").AddComponent<WeaponView>();
            view.transform.SetParent(transform, false);
            if (!_effects.Build(LayerMask.NameToLayer(DeathArmView.ArmsLayerName)) || !view.Build(DeathArmView.Instance, _effects.ScytheTrailMaterial))
            {
                _buildFailed = true;
                return false;
            }

            _sounds = new WeaponSounds(gameObject);

            // La tinta (explosiones, tajos) se prepara ya, con la carga: creada al primer disparo daba un tirón de 200 ms.
            _ = InkFx.Instance;
            _view = view;
            _chainsaw = new Chainsaw(this, _player);
            _knife = new Knife(this, _player);
            _minigun = new Minigun(this, _player);
            _launcher = new GrenadeLauncher(this, _player);
            _view.MagazineOut += _sounds.MagazineOut;
            _view.MagazineIn += OnMagazineIn;
            _view.MagazineSlap += _sounds.Slap;
            _view.BoltBack += _sounds.BoltBack;
            _view.BoltHome += _sounds.BoltHome;
            return true;
        }

        private void HandleSelection()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return;
            }

            if (keyboard.digit1Key.wasPressedThisFrame)
            {
                // Con la guadaña ya en la mano, el 1 la guarda y saca la mano; otra vez, la guadaña.
                Select(WieldsScythe ? WeaponId.None : WeaponId.Scythe);
            }
            else if (keyboard.digit2Key.wasPressedThisFrame)
            {
                Select(WeaponId.Pistol);
            }
            else if (keyboard.digit3Key.wasPressedThisFrame)
            {
                Select(WeaponId.Smg);
            }
            else if (keyboard.digit4Key.wasPressedThisFrame && Lab.LabArsenal.Available)
            {
                // Laboratorio: el 4 saca las armas experimentales y, con una ya en la mano, pasa a la siguiente.
                if (Current == WeaponId.Lab)
                {
                    Lab.LabArsenal.Instance.Next();
                }
                else
                {
                    Select(WeaponId.Lab);
                }
            }
            else if (keyboard.digit5Key.wasPressedThisFrame)
            {
                Select(WeaponId.Chainsaw);
            }
            else if (keyboard.digit6Key.wasPressedThisFrame)
            {
                Select(WeaponId.Knife);
            }
            else if (keyboard.digit7Key.wasPressedThisFrame)
            {
                Select(WeaponId.Minigun);
            }
            else if (keyboard.digit8Key.wasPressedThisFrame)
            {
                Select(WeaponId.Launcher);
            }
            else if (Controls.GrenadePressed || keyboard.digit4Key.wasPressedThisFrame)
            {
                if (!ThrowGrenade() && Grenades <= 0)
                {
                    AbilityHud.Deny(AbilityId.Grenade);
                }
            }

            float scroll = Mouse.current != null ? Mouse.current.scroll.ReadValue().y : 0f;
            if (Mathf.Abs(scroll) > 0.01f)
            {
                // La rueda pasa por la mano (si ya hay guadaña), la guadaña o la mano, la pistola y la metralleta.
                int first = ScytheOwned ? 0 : 1;
                int count = 9 - first; // Hasta el lanzagranadas, pasando por la experimental del laboratorio, la motosierra y el cuchillo (las que no se tengan se saltan).
                int step = scroll > 0f ? -1 : 1;
                int index = Mathf.Max((int)Current, first) - first;
                for (int i = 0; i < count; i++)
                {
                    index = (index + step + count) % count;
                    var weapon = (WeaponId)(index + first);
                    if (IsUnlocked(weapon))
                    {
                        Select(weapon);
                        break;
                    }
                }
            }
        }

        /// <summary>Cambia de arma si se tiene. Devuelve false si no.</summary>
        public bool Select(WeaponId weapon)
        {
            if (!IsUnlocked(weapon))
            {
                return false;
            }

            Current = weapon;
            _shotAsked = 0f; // El clic era para la de antes.
            return true;
        }

        // ------------------------------------------------------------ Armas de fuego

        private void TryReload(Gun gun)
        {
            if (gun.Ammo < Scaled(gun.Magazine) && _view.CanAct)
            {
                _view.Reload(gun.ReloadTime * ReloadScale);
            }
        }

        private void OnMagazineIn()
        {
            Gun gun = CurrentGun;
            if (gun != null)
            {
                gun.Ammo = Scaled(gun.Magazine);
            }

            _sounds.MagazineIn();
        }

        private void Fire(Gun gun, bool withEffects)
        {
            if (!InfiniteAmmo)
            {
                gun.Ammo--;
            }

            LastGunShot = Time.time;
            GunShots++;
            Transform eye = _view.Eye;
            Vector2 offset = Random.insideUnitCircle * _spread;
            Vector3 direction = eye.rotation * Quaternion.Euler(offset.y, offset.x, 0f) * Vector3.forward;
            _spread = Mathf.Min(_spread + gun.SpreadPerShot, gun.SpreadMax);
            Vector3 muzzle = _view.Muzzle;
            if (gun == _pistol && Prestige.Has(PrestigeSkill.Wander))
            {
                PrestigeRunner.Instance.Wander.Launch(this, muzzle, eye.forward);
            }
            else
            {
                Vector3 end = ShootBullet(new Ray(eye.position, direction), gun.Range, gun.Impact);
                _effects.Tracer(muzzle, end);
                if (gun == _pistol && Prestige.Has(PrestigeSkill.Downpour))
                {
                    PrestigeRunner.Instance.Downpour.Open(this, end);
                }
                else if (gun == _smg && Prestige.Has(PrestigeSkill.Rumor) && _hits.Count > 0)
                {
                    PrestigeRunner.Instance.Rumor.Begin(this, _hits[0].Agent, eye.position + direction * _hits[0].Distance, direction);
                }
                else if (gun == _smg && Prestige.Has(PrestigeSkill.Powder))
                {
                    PrestigeRunner.Instance.Powder.Spill(this, end);
                }
            }

            CrowdCommands.Scare(eye.position, gun.ScareRadius);
            _effects.Casing(_view.Ejector, eye.right, eye.up);
            _view.Kick(gun.ModelKick);
            _player.AddRecoil(gun.CameraKick, Random.Range(-0.45f, 0.45f) * gun.CameraKick);
            if (withEffects)
            {
                _effects.Muzzle(muzzle, eye.forward, gun.Automatic ? 0.16f : 0.2f, eye);
                _sounds.Shoot(gun.Automatic);
            }
        }

        /// <summary>
        /// Una bala por el rayo: mata a los que atraviesa (perdiendo fuerza con cada cuerpo), sacude lo sólido donde se
        /// para y, con plomo maldito, estalla. Devuelve donde acaba (para la trazadora). La usan las armas de fuego y la minigun.
        /// <paramref name="extraPierce"/>: cuerpos de más que atraviesa, además de los de <see cref="Pierce"/>. Con <paramref name="curse"/>
        /// a false no estalla aunque se tenga plomo maldito.
        /// </summary>
        internal Vector3 ShootBullet(Ray ray, float range, float impact, int extraPierce = 0, bool curse = true)
        {
            curse &= CursedRounds;
            int pierce = Pierce + extraPierce;
            Vector3 direction = ray.direction;
            bool solid = CrowdRagdollSystem.RaycastSolid(ray, out RaycastHit hit, range);
            float reach = solid ? hit.distance : range;
            CrowdCommands.PickAgentsAlongRay(ray, reach, _hits);

            // La bala va perdiendo fuerza con cada cuerpo que atraviesa.
            int victims = Mathf.Min(_hits.Count, 1 + pierce);
            float strength = impact;
            for (int i = 0; i < victims; i++)
            {
                Vector3 point = ray.GetPoint(_hits[i].Distance + 0.12f);
                bool burst = i == 0 && curse && GibRadius > 0f; // La bala maldita estalla en el primero: lo revienta.
                if (CrowdCommands.KillWithImpact(_hits[i].Agent, point, (direction + Vector3.up * 0.12f) * strength, burst))
                {
                    BloodStains.Instance?.Spray(point, direction, 1f);
                    _hitMarker = 1f;
                    if (i == 0)
                    {
                        _sounds.BodyImpact(_hits[i].Distance); // Uno por bala, aunque atraviese a varios.
                    }
                }

                strength *= 0.82f;
            }

            // Los muertos del suelo no tienen colisionadores y las balas pasan de largo. La maldita estalla en el primero al que da:
            // antes lo hacía en el suelo de detrás y, apuntando a uno de lejos, no le llegaba.
            if (curse && victims == 0 && CrowdRagdollSystem.PickBody(ray, reach, out float body))
            {
                Vector3 point = ray.GetPoint(body);
                BloodStains.Instance?.Spray(point, direction, 0.6f);
                _sounds.BodyImpact(body);
                _hitMarker = Mathf.Max(_hitMarker, 0.4f);
                Blast(point, CursedRadiusAt(CursedLevel), CursedImpulse, shot: true);
                return point;
            }

            bool stopped = victims > pierce; // Se queda en el último cuerpo.
            Vector3 end = stopped ? ray.GetPoint(_hits[victims - 1].Distance) : ray.GetPoint(reach);
            if (!stopped && solid)
            {
                HitSolid(hit, direction, impact);
            }

            if (curse && (victims > 0 || solid))
            {
                // En el suelo, la explosión sale a ras de suelo; en un cuerpo o una pared, el fuego
                // sale donde pega la bala (separado un poco de la pared para que no se meta dentro).
                bool grounded = victims == 0 && hit.normal.y > 0.7f;
                Vector3 center = victims > 0 ? ray.GetPoint(_hits[0].Distance) : grounded ? hit.point : hit.point + hit.normal * 0.25f;
                Blast(center, CursedRadiusAt(CursedLevel), CursedImpulse, grounded, shot: true);
            }

            return end;
        }

        /// <summary>La bala llega a algo sólido: un muerto que aún cae (sangra, pero no se mueve: a los muertos no los empuja nada) o piedra.</summary>
        internal void HitSolid(RaycastHit hit, Vector3 direction, float impact)
        {
            if (hit.rigidbody != null)
            {
                var body = hit.rigidbody.GetComponentInParent<CrowdRagdoll>();
                if (body != null)
                {
                    BloodStains.Instance?.Spray(hit.point, direction, 0.6f);
                    _sounds.BodyImpact(hit.distance);
                    _hitMarker = Mathf.Max(_hitMarker, 0.4f);
                    return;
                }

                hit.rigidbody.AddForceAtPosition(direction * 3f, hit.point, ForceMode.VelocityChange);
            }

            _effects.StoneHit(hit.point, hit.normal);
        }

        // ------------------------------------------------------------ Granadas y explosiones

        private void RechargeGrenades()
        {
            if (InfiniteAmmo)
            {
                Grenades = _grenadeCapacity;
            }

            if (Grenades >= _grenadeCapacity)
            {
                _grenadeTimer = 0f;
                return;
            }

            _grenadeTimer += Time.deltaTime;
            if (_grenadeTimer >= GrenadeRecharge)
            {
                _grenadeTimer = 0f;
                Grenades++;
            }
        }

        public bool ThrowGrenade()
        {
            if (_view == null || Grenades <= 0 || _view.IsThrowing)
            {
                return false;
            }

            Grenades--;
            _sounds.Pin();
            _view.Throw(ReleaseGrenade);
            return true;
        }

        private void ReleaseGrenade()
        {
            Transform eye = _view.Eye;
            Vector3 start = eye.TransformPoint(new Vector3(0.08f, 0.02f, 0.55f));
            if (Physics.Linecast(eye.position, start, out RaycastHit wall, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                start = wall.point + wall.normal * 0.08f; // Pegado a una pared no la atraviesa.
            }

            GameObject grenade = _view.CloneGrenade(start);
            grenade.transform.rotation = eye.rotation;
            Vector3 velocity = eye.forward * GrenadeSpeed + Vector3.up * 3f + _player.GetComponent<CharacterController>().velocity * 0.6f;
            grenade.AddComponent<GrenadeProjectile>().Launch(velocity, GrenadeFuse, _effects, center =>
            {
                Blast(center, BlastRadius, GrenadeImpulse);
                _launcher.Scatter(center);
            }, _sounds.Bounce);
        }

        /// <summary>
        /// Explosión: mata en círculo, lanza los cuerpos y asusta a media calle.
        /// Con <paramref name="grounded"/> a false (una bala en un cuerpo o una pared) el fuego sale en
        /// <paramref name="center"/> y no hay onda de polvo en el suelo. Con <paramref name="shot"/> (la onda de una bala)
        /// los muertos caen siempre como ragdoll, igual que el que recibe el disparo. Los de cerca del centro salen en
        /// trozos (ver <see cref="GibRadius"/>), sea cual sea el arma. De los ya caídos, una granada o una bala maldita revienta a unos
        /// pocos de los más cercanos (ver <see cref="CrowdCommands.GibBodies"/>); los demás, con una granada, saltan en el sitio, sin física
        /// (<see cref="CrowdRagdollSystem.JoltBodies"/>); con una bala no se mueven. Con <paramref name="bloody"/> salpica aunque dentro
        /// no quede nadie vivo (los que llevaba un agujero negro).
        /// </summary>
        public void Blast(Vector3 center, float radius, float impulse, bool grounded = true, bool shot = false, bool gibBodies = true, float loudness = 1f, float? lift = null, bool bloody = false)
        {
            Vector3 ground = center;
            int count = RayAll(center + Vector3.up * 0.3f, Vector3.down, 12f);
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _rayHits[i];
                if (hit.rigidbody == null && (ground == center || hit.point.y > ground.y))
                {
                    ground = hit.point;
                }
            }

            bool big = radius > 2.5f;
            float rise = lift ?? (big ? BlastLift : 0.5f);
            // Se mira antes de matar (las muertes se aplican después, en la simulación): ¿había alguien vivo dentro?
            bool victims = bloody || CrowdCommands.AnyAgentInRadius(ground, radius);

            // La granada lanza los cuerpos por los aires; la onda de una bala maldita, apenas.
            float gibs = Mathf.Min(GibRadius, radius * (big ? GibShare : CursedGibShare));
            CrowdCommands.KillInBlast(ground, radius, impulse, rise, gibs, shot);
            if (gibBodies && gibs > 0f)
            {
                CrowdCommands.GibBodies(ground, shot ? Mathf.Max(gibs, CursedBodyReach) : gibs, impulse, rise, shot);
            }

            if (!shot)
            {
                CrowdRagdollSystem.JoltBodies(ground, radius, impulse);
            }

            if (victims)
            {
                BlastBlood(ground, radius, big);
            }
            CrowdCommands.Scare(ground, big ? radius * 4f + 12f : 14f);
            _effects.Explosion(grounded ? ground : center, radius, grounded);
            float distance = Vector3.Distance(_view.Eye.position, ground);
            if (big)
            {
                _sounds.Explode(distance, loudness);
            }
            else
            {
                _sounds.SmallBlast(distance);
            }

            float near = Mathf.Clamp01(1.2f - distance / 35f);
            if (big)
            {
                _player.AddShake(near);
            }
            else
            {
                _player.AddShake(0.12f * near, CursedShakeMax);
            }
        }

        private static RaycastHit[] _rayHits = new RaycastHit[64];

        /// <summary>
        /// Como <c>Physics.RaycastAll</c>, pero en <see cref="_rayHits"/> y sin crear una lista nueva por explosión (con balas malditas y la
        /// minigun, 40 por segundo). Si un montón de cuerpos la llena, crece: no se pierde ningún choque.
        /// </summary>
        private static int RayAll(Vector3 from, Vector3 direction, float distance)
        {
            int count;
            while ((count = Physics.RaycastNonAlloc(from, direction, _rayHits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) == _rayHits.Length)
            {
                _rayHits = new RaycastHit[_rayHits.Length * 2];
            }

            return count;
        }

        /// <summary>
        /// Dónde estalla una granada que acierta de lleno a alguien: no en el pecho del primero, sino algo más adentro,
        /// entre la gente, como la de mano, que rueda hasta el medio. En el primero, la mitad de la explosión daba a la
        /// calle vacía y despedazaba a la mitad. No atraviesa paredes (los cuerpos caídos no la paran).
        /// </summary>
        internal static Vector3 IntoCrowd(Vector3 point, Vector3 direction)
        {
            Vector3 along = Vector3.ProjectOnPlane(direction.normalized, Vector3.up) * CrowdDepth;
            float depth = along.magnitude;
            if (depth < 0.01f)
            {
                return point;
            }

            along /= depth;
            int count = RayAll(point, along, depth);
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _rayHits[i];
                if (hit.rigidbody == null)
                {
                    depth = Mathf.Min(depth, Mathf.Max(hit.distance - 0.25f, 0f));
                }
            }

            return point + along * depth;
        }

        /// <summary>
        /// La sangre de una explosión con gente: el surtidor de gotas y los charcos (<see cref="BloodStains.Burst"/>) y,
        /// en el aire, una nube de salpicones rojos.
        /// </summary>
        private static void BlastBlood(Vector3 ground, float radius, bool big)
        {
            float amount = big ? 1f : 0.3f;
            if (BloodStains.Instance == null || !BloodStains.Instance.BloodEnabled)
            {
                return;
            }

            BloodStains.Instance.Burst(ground, radius, amount);
            if (InkFx.Instance != null)
            {
                Vector3 chest = ground + Vector3.up * 1.1f;
                int count = Mathf.RoundToInt(40f * amount);
                InkFx.Instance.Splash(chest, Vector3.up, count, new Vector2(3f, 9f), new Vector2(0.04f, 0.11f), InkFx.Blood, 1f);
                InkFx.Instance.Splash(chest, Vector3.up, count / 2, new Vector2(2f, 6f), new Vector2(0.05f, 0.13f), InkFx.BloodDeep, 1f);
            }
        }

        /// <summary>Aprieta el gatillo unos segundos (capturas y pruebas).</summary>
        public void DebugFire(float seconds)
        {
            _debugFireUntil = Time.time + seconds;
        }
    }
}
