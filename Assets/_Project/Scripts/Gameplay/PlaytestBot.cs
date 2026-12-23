#if UNITY_EDITOR
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using GranVia.Crowd;
using GranVia.Gameplay.Upgrades;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using Random = UnityEngine.Random;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Un jugador de mentira para medir cuánto dura la partida (solo en el editor). Anda por la calle, busca a quién
    /// matar, apunta con error y con lo que tarda una persona, dispara con las armas de verdad (<see cref="Arsenal"/>),
    /// se despista a ratos y compra en el árbol con las almas que gana. No usa el teclado ni el ratón, así que
    /// funciona con el editor en segundo plano. Lo lanza la orden «bot» de <see cref="DevCapture"/>.
    ///
    /// Adelanta el tiempo todo lo que deja el ordenador sin que cada fotograma pase de <see cref="MaxStep"/> segundos de
    /// juego (con pasos más largos las armas y la multitud dejarían de comportarse como en una partida).
    /// Apunta en un CSV, cada minuto de juego: minuto, muertos, almas ganadas, arma y niveles; y cada compra.
    /// </summary>
    public sealed class PlaytestBot : MonoBehaviour
    {
        /// <summary>Cómo juega: lento (alguien que no juega mucho), medio y rápido (con soltura).</summary>
        public sealed class Profile
        {
            public string Name;

            /// <summary>Parte del tiempo que está matando; el resto mira, pasea o se despista.</summary>
            public float Duty;

            /// <summary>Segundos entre una víctima y buscar la siguiente.</summary>
            public float Reaction;

            /// <summary>Grados por segundo al girar la vista, y grados de error al apuntar.</summary>
            public float Turn;
            public float Error;
            public float ClicksPerSecond;

            /// <summary>Segundos entre visitas al árbol y lo que se queda en él.</summary>
            public float TreeEvery;
            public float TreeTime;

            /// <summary>Lo ordenado que compra: 1 = ahorra para las armas y las almas; 0 = lo primero que ve.</summary>
            public float Planning;

            /// <summary>Lo que corre en vez de andar (0..1).</summary>
            public float Run;
        }

        public static readonly Profile[] Profiles =
        {
            new Profile { Name = "lento", Duty = 0.5f, Reaction = 0.9f, Turn = 120f, Error = 3.5f, ClicksPerSecond = 2.2f, TreeEvery = 130f, TreeTime = 28f, Planning = 0.2f, Run = 0.35f },
            new Profile { Name = "medio", Duty = 0.68f, Reaction = 0.5f, Turn = 200f, Error = 2.2f, ClicksPerSecond = 3.5f, TreeEvery = 80f, TreeTime = 16f, Planning = 0.6f, Run = 0.7f },
            new Profile { Name = "rapido", Duty = 0.85f, Reaction = 0.28f, Turn = 320f, Error = 1.2f, ClicksPerSecond = 5f, TreeEvery = 45f, TreeTime = 9f, Planning = 0.9f, Run = 0.95f },
        };

        private const float MaxStep = 0.034f;
        private const float WalkSpeed = 2.2f;
        private const float RunSpeed = 5.5f;
        private const float ChestHeight = 1.25f;
        private const int MaxCorpses = 300;

        private readonly List<CrowdCommands.NearAgent> _near = new List<CrowdCommands.NearAgent>();
        private readonly StringBuilder _csv = new StringBuilder("tipo;minuto;muertos;ganadas;almas;arma;niveles;desmembrados;MB de gráfica;cuervos;charco;sin nadie a tiro (s);por arma (muertos/segundos)\n");
        private Profile _profile;
        private string _path;
        private float _limitMinutes;
        private float _maxScale;
        private FirstPersonPlayer _player;
        private CharacterController _controller;
        private float _startTime;
        private float _treeSeconds;
        private float _nextMinute;
        private float _nextTree;
        private float _nextClick;
        private float _nextSearch;
        private float _nextWeapon;
        private float _phaseEnd;
        private bool _busy = true;
        private Entity _target;
        private Vector2 _aimError;
        private float _pitch;
        private Vector3 _stuckFrom;
        private float _stuckCheck;
        private float _sidestepUntil;
        private float _side = 1f;
        private WeaponId _weapon = WeaponId.None;
        private float _smoothedDelta = 0.01f;
        private Camera _camera;
        private int _cullingMask;
        private int _vSync;
        private int _frameRate;
        private readonly Queue<CrowdCorpse> _corpses = new Queue<CrowdCorpse>();
        private readonly Dictionary<WeaponId, (float kills, float seconds)> _byWeapon = new Dictionary<WeaponId, (float, float)>();
        private int _lastDead;
        private int _lastAlone;
        private float _walkSeconds;
        private readonly HashSet<CrowdCorpse> _known = new HashSet<CrowdCorpse>();

        public bool Done { get; private set; }

        public string Result { get; private set; } = string.Empty;

        /// <summary>Minutos de juego: lo que ha andado el reloj más lo que se ha quedado mirando el árbol.</summary>
        private float Minutes => (Time.time - _startTime + _treeSeconds) / 60f;

        public static PlaytestBot Launch(string profile, int seed, float limitMinutes, float maxScale, string path)
        {
            var bot = new GameObject(nameof(PlaytestBot)).AddComponent<PlaytestBot>();
            bot._profile = System.Array.Find(Profiles, p => p.Name == profile) ?? Profiles[1];
            bot._path = path;
            bot._limitMinutes = limitMinutes;
            bot._maxScale = maxScale;
            Random.InitState(seed);
            return bot;
        }

        private void Start()
        {
            _player = FindAnyObjectByType<FirstPersonPlayer>();
            _controller = _player.GetComponent<CharacterController>();
            _startTime = Time.time;
            _nextTree = Time.time + _profile.TreeEvery;
            _phaseEnd = Time.time + 12f;
            _stuckFrom = _player.transform.position;
            _camera = Camera.main;
            _cullingMask = _camera.cullingMask;
            _camera.cullingMask = 0; // No hace falta pintar la calle: así la partida va más deprisa.
            _vSync = QualitySettings.vSyncCount;
            _frameRate = Application.targetFrameRate;
            Laboratorio.InfiniteAmmo = false;
            Laboratorio.FreeWeapons = false;
            UpgradeSystem.Instance.LoadProgress(new UpgradeProgress());
            SoulBank.Instance.ResetSouls();
        }

        private void OnDestroy()
        {
            Time.timeScale = 1f;
            QualitySettings.vSyncCount = _vSync;
            Application.targetFrameRate = _frameRate;
            Laboratorio.InfiniteAmmo = true;
            if (_camera != null)
            {
                _camera.cullingMask = _cullingMask;
            }
        }

        private void LateUpdate()
        {
            if (Done || !CrowdCommands.TryGetPopulation(out CrowdPopulation population))
            {
                return;
            }

            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            _smoothedDelta = Mathf.Lerp(_smoothedDelta, Mathf.Clamp(Time.unscaledDeltaTime, 0.002f, 0.2f), 0.1f);
            Time.timeScale = Mathf.Clamp(MaxStep / _smoothedDelta, 0.25f, _maxScale);
            Measure(population.Dead);
            if (Minutes >= _nextMinute)
            {
                _nextMinute += 1f;
                PruneCorpses();
                Write("minuto", population.Dead);
            }

            // Los intocables (el político y el líder) no cuentan: con el 99,8 % muerto se da por acabada.
            if (population.Alive <= population.Spawned * 0.002f || Minutes >= _limitMinutes)
            {
                Write("fin", population.Dead);
                Result = $"{_profile.Name}: {Minutes:0.0} min, {population.Dead}/{population.Spawned} muertos, sin comprar {Missing()} niveles";
                Done = true;
                Time.timeScale = 1f;
                return;
            }

            if (Time.time >= _nextTree)
            {
                Shop(population.Dead);
                _nextTree = Time.time + _profile.TreeEvery * Random.Range(0.7f, 1.3f);
            }

            if (Time.time >= _phaseEnd)
            {
                // Ratos de matar y ratos de no hacer nada, en la proporción de su perfil.
                _busy = !_busy;
                float work = Random.Range(10f, 22f);
                _phaseEnd = Time.time + (_busy ? work : work * (1f - _profile.Duty) / _profile.Duty);
            }

            if (Time.time >= _nextWeapon)
            {
                _weapon = ChooseWeapon();
                _nextWeapon = Time.time + Random.Range(40f, 90f);
            }

            Play();
        }

        /// <summary>
        /// Los cuerpos desmembrados llevan cada uno su malla y se quedan para siempre: con decenas de miles se acaba la
        /// memoria de la gráfica. Al bot no le hacen falta: se quitan los más viejos.
        /// </summary>
        private void PruneCorpses()
        {
            foreach (CrowdCorpse corpse in FindObjectsByType<CrowdCorpse>())
            {
                if (_known.Add(corpse))
                {
                    _corpses.Enqueue(corpse);
                }
            }

            while (_corpses.Count > MaxCorpses)
            {
                CrowdCorpse oldest = _corpses.Dequeue();
                if (oldest != null)
                {
                    Destroy(oldest.gameObject);
                }
            }
        }

        /// <summary>Lo que ha matado cada arma y el tiempo en la mano: lo que cae sin contar cuervos ni charco va a la que lleva puesta.</summary>
        private void Measure(int dead)
        {
            int alone = CityLife.HuntKills + ShadowKills;
            _byWeapon.TryGetValue(_weapon, out (float kills, float seconds) sum);
            _byWeapon[_weapon] = (sum.kills + (dead - _lastDead) - (alone - _lastAlone), sum.seconds + Time.deltaTime);
            _lastDead = dead;
            _lastAlone = alone;
        }

        private static int ShadowKills => ShadowPower.Instance != null ? ShadowPower.Instance.Kills : 0;

        // ------------------------------------------------------------ Matar

        private void Play()
        {
            Arsenal arsenal = Arsenal.Instance;
            if (arsenal.View == null)
            {
                return;
            }

            if (_weapon == WeaponId.Lab)
            {
                Lab.LabArsenal.Instance.Pick<Lab.PlagueChain>();
            }

            if (arsenal.Current != _weapon)
            {
                arsenal.Select(_weapon);
            }

            Vector3 feet = _player.transform.position;
            bool alive = CrowdCommands.TryGetLivingAgentPosition(_target, out float3 found);
            if (!alive && Time.time >= _nextSearch)
            {
                _nextSearch = Time.time + _profile.Reaction * Random.Range(0.6f, 1.4f);
                _target = Search(feet);
                _aimError = Random.insideUnitCircle * _profile.Error;
                alive = CrowdCommands.TryGetLivingAgentPosition(_target, out found);
            }

            if (!alive)
            {
                // Con un arma automática no se suelta el gatillo entre uno y otro.
                if (_busy && Automatic(_weapon) && _near.Count > 0)
                {
                    arsenal.DebugFire(Time.deltaTime * 1.5f);
                }

                return;
            }

            Transform eye = arsenal.View.Eye;
            Vector3 to = (Vector3)found + Vector3.up * ChestHeight - eye.position;
            float distance = new Vector2(to.x, to.z).magnitude;
            float yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg + _aimError.x;
            float pitch = -Mathf.Atan2(to.y, distance) * Mathf.Rad2Deg + _aimError.y * 0.6f;
            float step = _profile.Turn * Time.deltaTime;
            float newYaw = Mathf.MoveTowardsAngle(_player.DebugYaw, yaw, step);
            _pitch = Mathf.MoveTowards(_pitch, pitch, step);
            _player.DebugAim(newYaw, _pitch);

            float range = Range(_weapon);
            Walk(feet, to, distance, range);
            _walkSeconds += distance > range + 1.5f ? Time.deltaTime : 0f;
            if (!_busy)
            {
                return;
            }

            bool aimed = Mathf.Abs(Mathf.DeltaAngle(newYaw, yaw)) < 6f && Mathf.Abs(_pitch - pitch) < 8f;
            if (!aimed || distance > range)
            {
                return;
            }

            ShadowPower shadow = ShadowPower.Instance;
            if (shadow != null && shadow.IsUnlocked && shadow.Readiness >= 1f && distance > 5f && Random.value < Time.deltaTime / _profile.Reaction)
            {
                shadow.DebugLaunch(shadow.Duration);
            }

            Fire(arsenal);
        }

        private void Fire(Arsenal arsenal)
        {
            if (Automatic(_weapon))
            {
                arsenal.DebugFire(Time.deltaTime * 1.5f);
                return;
            }

            if (Time.time < _nextClick)
            {
                return;
            }

            float click = Random.Range(0.75f, 1.35f) / _profile.ClicksPerSecond;
            _nextClick = Time.time + click;
            switch (_weapon)
            {
                case WeaponId.None:
                    ScytheAttack.Instance.DebugTouch();
                    break;
                case WeaponId.Scythe:
                    if (arsenal.HandFree && arsenal.View.CanAct && ScytheAttack.Instance.Readiness >= 1f)
                    {
                        ScytheAttack.Instance.StartSwing(arsenal.View);
                    }

                    break;
                case WeaponId.Lab:
                    if (arsenal.View.CanAct && Lab.LabArsenal.Instance.Current is Lab.PlagueChain staff)
                    {
                        staff.OnPress();
                        _nextClick = Time.time + Mathf.Max(click, staff.Interval);
                    }

                    break;
                default:
                    arsenal.DebugFire(Time.deltaTime * 1.2f); // Un clic: un fotograma.
                    break;
            }
        }

        private static bool Automatic(WeaponId weapon) => weapon == WeaponId.Smg || weapon == WeaponId.Minigun || weapon == WeaponId.Knife || weapon == WeaponId.Chainsaw;

        private static float Range(WeaponId weapon) => weapon switch
        {
            WeaponId.None => 2.1f,
            WeaponId.Knife => 2.6f,
            WeaponId.Chainsaw => 1.8f,
            WeaponId.Scythe => 2.4f,
            WeaponId.Launcher => 24f,
            _ => 28f,
        };

        private static bool Melee(WeaponId weapon) => Range(weapon) < 5f;

        /// <summary>A por quién va: cuerpo a cuerpo, el más cercano (mejor si está delante); a distancia, donde haya gente a la vista.</summary>
        private Entity Search(Vector3 feet)
        {
            bool melee = Melee(_weapon);
            foreach (float radius in melee ? new[] { 7f, 30f, 120f, 1200f } : new[] { 28f, 120f, 1200f })
            {
                if (CrowdCommands.CollectNearestAgents(feet, radius, _near) == 0)
                {
                    continue;
                }

                Vector3 forward = Quaternion.Euler(0f, _player.DebugYaw, 0f) * Vector3.forward;
                Vector3 eye = feet + Vector3.up * 1.6f;
                Entity best = Entity.Null;
                float bestScore = float.MinValue;
                bool wide = _weapon == WeaponId.Launcher || _weapon == WeaponId.Lab;
                int samples = Mathf.Min(_near.Count, melee ? 12 : 10);
                for (int i = 0; i < samples; i++)
                {
                    CrowdCommands.NearAgent one = _near[melee || radius > 28f ? i : Random.Range(0, _near.Count)];
                    Vector3 to = (Vector3)one.Position - feet;
                    float distance = Mathf.Sqrt(one.DistanceSq);
                    float score = -Vector3.Angle(forward, new Vector3(to.x, 0f, to.z)) / 45f - distance / (melee ? 2.5f : 25f);
                    if (wide && distance < 6f)
                    {
                        score -= 3f; // Que no le estalle encima.
                    }

                    if (wide)
                    {
                        int around = 0;
                        for (int j = 0; j < _near.Count; j += 3)
                        {
                            around += math.distancesq(_near[j].Position, one.Position) < 12f ? 1 : 0;
                        }

                        score += around * 0.25f;
                    }

                    if (radius <= 30f && Physics.Linecast(eye, (Vector3)one.Position + Vector3.up * ChestHeight, out RaycastHit wall, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                        && wall.rigidbody == null)
                    {
                        score -= 4f;
                    }

                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = one.Agent;
                    }
                }

                return best;
            }

            return Entity.Null;
        }

        private void Walk(Vector3 feet, Vector3 to, float distance, float range)
        {
            // A distancia no se queda parado: avanza despacio hacia la gente hasta unos metros.
            float stop = Melee(_weapon) ? range * 0.7f : _weapon == WeaponId.Launcher ? 12f : 8f;
            if (distance <= stop)
            {
                _stuckCheck = Time.time + 1.2f;
                _stuckFrom = feet;
                return;
            }

            bool far = distance > range + 1.5f;
            float speed = (far ? Mathf.Lerp(WalkSpeed, RunSpeed, _profile.Run) : WalkSpeed) * _player.SpeedMultiplier * (1f - Mathf.Clamp01(_player.Slowdown));
            if (!_busy)
            {
                speed *= 0.4f;
            }

            Vector3 direction = new Vector3(to.x, 0f, to.z).normalized;
            if (Time.time < _sidestepUntil)
            {
                direction = Quaternion.Euler(0f, 80f * _side, 0f) * direction; // Rodeando lo que le tapa el paso.
            }
            else if (Time.time >= _stuckCheck)
            {
                if ((feet - _stuckFrom).magnitude < 0.25f * speed)
                {
                    _side = Random.value < 0.5f ? -1f : 1f;
                    _sidestepUntil = Time.time + Random.Range(0.8f, 3f);
                    _target = Random.value < 0.3f ? Entity.Null : _target;
                }

                _stuckFrom = feet;
                _stuckCheck = Time.time + 1.2f;
            }

            _controller.Move(direction * (speed * Time.deltaTime));
        }

        // ------------------------------------------------------------ Árbol y armas

        /// <summary>Casi siempre la más potente que tiene; a veces, otra, por variar.</summary>
        private WeaponId ChooseWeapon()
        {
            Arsenal arsenal = Arsenal.Instance;
            var owned = new List<WeaponId> { WeaponId.None };
            foreach (WeaponId weapon in new[] { WeaponId.Knife, WeaponId.Pistol, WeaponId.Chainsaw, WeaponId.Smg })
            {
                if (arsenal.IsUnlocked(weapon))
                {
                    owned.Add(weapon);
                }
            }

            int strong = owned.Count;
            if (ScytheAttack.Instance.HasScythe)
            {
                owned.Add(WeaponId.Scythe);
            }

            if (arsenal.PlagueStaffOwned)
            {
                owned.Add(WeaponId.Lab);
            }

            foreach (WeaponId weapon in new[] { WeaponId.Launcher, WeaponId.Minigun })
            {
                if (arsenal.IsUnlocked(weapon))
                {
                    owned.Add(weapon);
                }
            }

            if (Random.value < 0.2f)
            {
                return owned[Random.Range(0, owned.Count)];
            }

            // Entre las del último rango que tiene (rango 1: mano, cuchillo y pistola; 2: motosierra y metralleta...).
            if (arsenal.IsUnlocked(WeaponId.Minigun) && Random.value < 0.6f)
            {
                return WeaponId.Minigun;
            }

            if (owned.Count > strong)
            {
                return owned[Random.Range(strong, owned.Count)];
            }

            return owned.Count <= 3 ? owned[owned.Count - 1] : owned[Random.Range(owned.Count - 2, owned.Count)];
        }

        private void Shop(int dead)
        {
            UpgradeSystem upgrades = UpgradeSystem.Instance;
            bool any = false;
            for (int guard = 0; guard < 60; guard++)
            {
                UpgradeDefinition pick = PickUpgrade(upgrades);
                if (pick == null || !upgrades.TryBuy(pick))
                {
                    break;
                }

                any = true;
                Write("compra " + pick.Id + " " + upgrades.GetLevel(pick), dead);
                if (IsWeapon(pick))
                {
                    _nextWeapon = 0f; // Lo que acaba de comprar lo prueba ya.
                }
            }

            _treeSeconds += _profile.TreeTime * (any ? Random.Range(0.7f, 1.3f) : 0.3f);
        }

        private static bool IsWeapon(UpgradeDefinition upgrade) => upgrade.MaxLevel == 1 && !upgrade.Keystone;

        private UpgradeDefinition PickUpgrade(UpgradeSystem upgrades)
        {
            double souls = SoulBank.Instance.Souls;
            var open = new List<UpgradeDefinition>();
            double nextWeapon = double.MaxValue;
            foreach (UpgradeDefinition upgrade in upgrades.Catalog.Upgrades)
            {
                UpgradeAvailability state = upgrades.GetAvailability(upgrade);
                if (state == UpgradeAvailability.Available)
                {
                    open.Add(upgrade);
                }
                else if (state == UpgradeAvailability.NotEnoughSouls && IsWeapon(upgrade))
                {
                    nextWeapon = System.Math.Min(nextWeapon, upgrades.GetCost(upgrade));
                }
            }

            if (open.Count == 0)
            {
                return null;
            }

            if (Random.value > _profile.Planning)
            {
                return open[Random.Range(0, open.Count)];
            }

            UpgradeDefinition best = null;
            double bestScore = double.MinValue;
            foreach (UpgradeDefinition upgrade in open)
            {
                double cost = upgrades.GetCost(upgrade);
                bool money = upgrade.Stat == UpgradeStat.SoulsPerDeath;
                if (!money && !IsWeapon(upgrade) && nextWeapon < souls * 2.5 && cost > souls * 0.25)
                {
                    continue; // Ahorra: le falta poco para un arma.
                }

                double score = (IsWeapon(upgrade) ? 3 : money ? 2.5 : 1) - cost / System.Math.Max(souls, 1);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = upgrade;
                }
            }

            return best;
        }

        // ------------------------------------------------------------ Apuntes

        private static int Missing()
        {
            int missing = 0;
            foreach (UpgradeDefinition upgrade in UpgradeSystem.Instance.Catalog.Upgrades)
            {
                missing += Mathf.Max(0, upgrade.MaxLevel - UpgradeSystem.Instance.GetLevel(upgrade));
            }

            return missing;
        }

        private void Write(string kind, int dead)
        {
            var levels = new StringBuilder();
            foreach (UpgradeDefinition upgrade in UpgradeSystem.Instance.Catalog.Upgrades)
            {
                int level = UpgradeSystem.Instance.GetLevel(upgrade);
                if (level > 0)
                {
                    levels.Append(upgrade.Id).Append('=').Append(level).Append(' ');
                }
            }

            var weapons = new StringBuilder();
            foreach (KeyValuePair<WeaponId, (float kills, float seconds)> entry in _byWeapon)
            {
                weapons.Append(string.Format(CultureInfo.InvariantCulture, "{0}={1:0}/{2:0} ", entry.Key, entry.Value.kills, entry.Value.seconds));
            }

            _csv.Append(string.Format(CultureInfo.InvariantCulture, "{0};{1:0.00};{2};{3:0};{4:0};{5};{6};{7};{8};{9};{10};{11:0};{12}\n",
                kind, Minutes, dead, SoulBank.Instance.TotalEarned, SoulBank.Instance.Souls, _weapon, levels, _known.Count,
                UnityEngine.Profiling.Profiler.GetAllocatedMemoryForGraphicsDriver() / 1048576,
                CityLife.HuntKills, ShadowKills, _walkSeconds, weapons));
            File.WriteAllText(_path, _csv.ToString());
        }
    }
}
#endif
