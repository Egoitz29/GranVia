using System.Collections;
using System.Collections.Generic;
using GranVia.Crowd;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using Random = UnityEngine.Random;

namespace GranVia.Gameplay
{
    /// <summary>La tecla de una habilidad: pulsada un poco antes de que esté lista, se guarda y sale en cuanto lo esté.</summary>
    internal struct AbilityPress
    {
        /// <summary>Cuánto antes (s) puede pulsarse.</summary>
        public const float Early = 0.2f;

        private bool _held;

        /// <summary>Toca intentar lanzarla ahora. Sin tenerla avisa y devuelve false; en espera devuelve true, y quien llama avisa.</summary>
        public bool Read(AbilityId ability, bool pressed, bool owned, float left)
        {
            if (!owned)
            {
                _held = false;
                if (pressed)
                {
                    AbilityHud.Deny(ability);
                }

                return false;
            }

            if (left > 0f && (_held || (pressed && left <= Early)))
            {
                _held = true;
                return false;
            }

            pressed |= _held;
            _held = false;
            return pressed;
        }
    }

    /// <summary>
    /// Las habilidades de tecla de la Muerte, que se lanzan con cualquier arma en la mano:
    ///  - C, hálito helado (inicio): un soplo hacia delante que se lleva a los más cercanos que pilla;
    ///  - V, danza macabra (media partida): donde se apunta, todos se paran a bailar y con la última campanada caen a la vez;
    ///  - X, oleada negra: la bandada entera barre la calle (ver CityLife.Charge.cs);
    ///  - Z, hora final (final de la partida): una onda sale de los pies y mata a todos los que alcanza.
    /// Las otras se leen en su sitio: el charco (clic derecho, <see cref="ShadowPower"/>), la granada (G, <see cref="Arsenal"/>)
    /// y la guadaña errante (Q, solo con la guadaña en la mano, <see cref="Lab.ScytheBoomerang"/>). Todas salen en
    /// <see cref="AbilityHud"/>. Los niveles los pone <see cref="Upgrades.UpgradeSystem"/>. Se crea sola al cargar la escena.
    /// </summary>
    [DefaultExecutionOrder(-8)]
    public sealed class DeathAbilities : MonoBehaviour
    {
        public const string BreathKey = "C";
        public const string DanceKey = "V";
        public const string WaveKey = "X";
        public const string HourKey = "Z";

        // Hálito helado.
        private const float BreathRecharge = 9f;
        private const float BreathReach = 9f;
        private const float BreathHalfAngle = 34f;
        private const float BreathSpeed = 16f;

        // Danza macabra.
        private const float DanceRecharge = 24f;
        private const float DanceRange = 45f;
        private const float DanceBeat = 0.45f;
        private const int DanceBeats = 7;

        /// <summary>Lo que tarda (s) la caída en llegar del centro al borde: todos en el mismo frame daría un tirón.</summary>
        private const float DanceFall = 0.4f;

        // Hora final.
        private const float HourRecharge = 75f;
        private const float HourWindup = 0.55f;
        private const float HourSpeed = 12f;
        private const float HourRingEvery = 3f;

        /// <summary>Muertes por frame como mucho: los que falten caen en los siguientes, todos como muñecos.</summary>
        private const int HourKillsPerFrame = 16;

        private static readonly Color Haze = InkFx.Hex(0x6A5A86);

        private readonly List<CrowdCommands.NearAgent> _near = new List<CrowdCommands.NearAgent>();
        private readonly List<(Entity agent, float3 point, float along)> _reached = new List<(Entity agent, float3 point, float along)>();
        private int _breathLevel;
        private int _danceLevel;
        private int _hourLevel;
        private float _wait = 1f;
        private int _power;
        private float _breathReady;
        private float _danceReady;
        private float _hourReady;
        private AbilityPress _breathPress;
        private AbilityPress _dancePress;
        private AbilityPress _wavePress;
        private AbilityPress _hourPress;
        private bool _grenadeHeld; // Pulsada justo antes de cargar.
        private int _grenadesBefore; // Las que quedaban en el fotograma anterior.

        public static DeathAbilities Instance { get; private set; }

        /// <summary>A cuántos se lleva el hálito con ese nivel.</summary>
        public static int BreathVictimsAt(int level) => 6 + 3 * (Mathf.Max(1, level) - 1);

        /// <summary>Radio (m) de la danza con ese nivel.</summary>
        public static float DanceRadiusAt(int level) => 5f + (Mathf.Max(1, level) - 1);

        /// <summary>Hasta dónde llega (m) la hora final con ese nivel.</summary>
        public static float HourRadiusAt(int level) => 16f + 4f * (Mathf.Max(1, level) - 1);

        internal int BreathLevel => Level(_breathLevel);
        internal int DanceLevel => Level(_danceLevel);
        internal int HourLevel => Level(_hourLevel);
        internal float BreathWait => BreathRecharge * _wait;
        internal float DanceWait => DanceRecharge * _wait;
        internal float HourWait => HourRecharge * _wait;
        internal float BreathLeft => _breathReady - Time.time;
        internal float DanceLeft => _danceReady - Time.time;
        internal float HourLeft => _hourReady - Time.time;

        /// <summary>En el laboratorio con las armas sin comprar, todas al primer nivel.</summary>
        private static int Level(int bought) => bought > 0 ? bought : Laboratorio.Active && Laboratorio.FreeWeapons ? 1 : 0;

        private static Upgrades.Tree.TreeAudio Bells => Upgrades.UpgradeTreeMenu.Instance != null ? Upgrades.UpgradeTreeMenu.Instance.Audio : null;

        internal static void CreateInstance()
        {
            if (FindAnyObjectByType<DeathAbilities>() == null)
            {
                var host = new GameObject(nameof(DeathAbilities));
                host.AddComponent<DeathAbilities>();
                host.AddComponent<AbilityHud>();
            }
        }

        private void Awake() => Instance = this;

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>Lo que manda el árbol: niveles (0 = sin comprar), factor de espera de la magia y sus niveles de zona.</summary>
        public void Apply(int breath, int dance, int hour, float wait, int power)
        {
            _breathLevel = breath;
            _danceLevel = dance;
            _hourLevel = hour;
            _wait = Mathf.Max(0.05f, wait);
            _power = Mathf.Max(0, power);
        }

        private void Update()
        {
            Arsenal arsenal = Arsenal.Instance;
            int grenadesBefore = _grenadesBefore;
            _grenadesBefore = arsenal != null ? arsenal.Grenades : 0;
            if (arsenal == null || !arsenal.CanCast)
            {
                _breathPress = _dancePress = _wavePress = _hourPress = default;
                _grenadeHeld = false;
                return;
            }

            // El hálito, la danza y la hora final ya no están en el árbol (2026-12-29): sin nivel, sus teclas ni suenan.
            Transform eye = arsenal.View.Eye;
            if (_breathPress.Read(AbilityId.Breath, BreathLevel > 0 && Controls.BreathPressed, BreathLevel > 0, BreathLeft))
            {
                Cast(AbilityId.Breath, BreathLeft <= 0f && TryBreath(eye));
            }

            if (_dancePress.Read(AbilityId.Dance, DanceLevel > 0 && Controls.DancePressed, DanceLevel > 0, DanceLeft))
            {
                Cast(AbilityId.Dance, DanceLeft <= 0f && TryDance(eye));
            }

            if (_wavePress.Read(AbilityId.Wave, Controls.WavePressed, CityLife.ChargeShown, CityLife.ChargeLeft))
            {
                Cast(AbilityId.Wave, CityLife.TryCharge(eye));
            }

            if (_hourPress.Read(AbilityId.Hour, HourLevel > 0 && Controls.HourPressed, HourLevel > 0, HourLeft))
            {
                Cast(AbilityId.Hour, HourLeft <= 0f && TryHour());
            }

            // La granada y la guadaña las lanza Arsenal, que va antes en el fotograma: aquí solo se avisa de lo que él calla.
            if (_grenadeHeld && arsenal.Grenades > 0)
            {
                _grenadeHeld = !arsenal.ThrowGrenade(); // Con la mano aún lanzando la anterior, sale en cuanto acabe.
            }
            else if (Controls.GrenadePressed && arsenal.Grenades > 0 && arsenal.Grenades >= grenadesBefore)
            {
                AbilityHud.Deny(AbilityId.Grenade); // Aún está lanzando la anterior.
            }

            if (Controls.ScythePressed && !(arsenal.WieldsScythe && arsenal.ScytheBoomerangOwned && Lab.ScytheBoomerang.Busy))
            {
                AbilityHud.Deny(AbilityId.Scythe); // Sin ella, con otra cosa en la mano o a mitad de un tajo: no ha salido.
            }
        }

        /// <summary>Granada pulsada sin ninguna: si la siguiente está a punto de cargar, se guarda y sale sola.</summary>
        internal bool HoldGrenade()
        {
            Arsenal arsenal = Arsenal.Instance;
            bool hold = arsenal != null && arsenal.GrenadeCapacity > 0 && arsenal.Grenades <= 0 && arsenal.GrenadeSecondsLeft <= AbilityPress.Early;
            _grenadeHeld |= hold;
            return hold;
        }

        /// <summary>Ha salido: el gesto de lo que se lleve en la mano. No ha salido: la ficha lo dice.</summary>
        private static void Cast(AbilityId ability, bool done)
        {
            if (done)
            {
                Arsenal.Instance.CastGesture();
            }
            else
            {
                AbilityHud.Deny(ability);
            }
        }

        // ------------------------------------------------------------ Hálito helado

        /// <summary>Si delante no hay nadie, no sale ni gasta la recarga.</summary>
        private bool TryBreath(Transform eye)
        {
            Vector3 feet = Arsenal.Instance.Player.transform.position;
            Vector3 forward = Vector3.ProjectOnPlane(eye.forward, Vector3.up);
            forward = forward.sqrMagnitude > 1e-4f ? forward.normalized : Vector3.ProjectOnPlane(eye.up, Vector3.up).normalized;
            CrowdCommands.CollectNearestAgents(feet, BreathReach, _near);
            float minDot = Mathf.Cos(BreathHalfAngle * Mathf.Deg2Rad);
            _near.RemoveAll(agent =>
            {
                Vector3 to = Vector3.ProjectOnPlane((Vector3)agent.Position - feet, Vector3.up);
                return Vector3.Dot(to.normalized, forward) < minDot;
            });
            if (_near.Count == 0)
            {
                return false;
            }

            int victims = Mathf.Min(_near.Count, BreathVictimsAt(BreathLevel) + _power);
            _near.RemoveRange(victims, _near.Count - victims);
            _breathReady = Time.time + BreathWait;
            StartCoroutine(Breath(eye.position - Vector3.up * 0.25f, forward));
            return true;
        }

        private IEnumerator Breath(Vector3 mouth, Vector3 forward)
        {
            Bells?.Open();
            Rumble.Pulse(0.15f, 0.4f, 0.45f);
            InkFx ink = InkFx.Instance;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            float spread = Mathf.Tan(BreathHalfAngle * Mathf.Deg2Rad);
            float front = 0f;
            int next = 0;
            while (front < BreathReach)
            {
                front += BreathSpeed * Time.deltaTime;

                // El frente del soplo: bocanadas que se abren en abanico y bajan hacia el pecho de la gente.
                for (int i = 0; i < 3; i++)
                {
                    float side = Random.Range(-0.8f, 0.8f) * spread * front;
                    Vector3 point = mouth + forward * (0.8f + front) + right * side + Vector3.down * Mathf.Min(0.5f, 0.12f * front);
                    float size = 0.25f + 0.06f * front;
                    ink.Smoke(point, 1, 0.15f, new Vector2(size, size * 1.7f), new Vector2(0.35f, 0.65f), forward * 3f, InkFx.AuraCyan);
                }

                while (next < _near.Count && _near[next].DistanceSq <= front * front)
                {
                    CrowdCommands.NearAgent agent = _near[next++];
                    if (CrowdCommands.TryGetLivingAgentPosition(agent.Agent, out float3 feet)
                        && CrowdCommands.KillWithTouch(agent.Agent, feet + new float3(0f, 1.2f, 0f), infects: true))
                    {
                        ink.Enso(feet, 0.15f, 0.7f, 0.14f, InkFx.AuraCyan, 0.14f, 0.1f, 0.4f);
                    }
                }

                yield return null;
            }
        }

        // ------------------------------------------------------------ Danza macabra

        /// <summary>Si no hay nadie donde se apunta, no sale ni gasta la recarga.</summary>
        private bool TryDance(Transform eye)
        {
            var ray = new Ray(eye.position, eye.forward);
            Vector3 center = CrowdRagdollSystem.RaycastSolid(ray, out RaycastHit hit, DanceRange)
                ? hit.point
                : ray.GetPoint(DanceRange);
            ShadowPower.ProjectToGround(ref center);
            float radius = DanceRadiusAt(DanceLevel) + 0.5f * _power;
            if (!CrowdCommands.AnyAgentInRadius(center, radius))
            {
                return false;
            }

            _danceReady = Time.time + DanceWait;
            StartCoroutine(Dance(center, radius));
            return true;
        }

        private static IEnumerator Dance(Vector3 center, float radius)
        {
            InkFx ink = InkFx.Instance;
            ink.Enso(center, radius * 0.3f, radius, 0.26f, InkFx.ShadowViolet, 0.3f, DanceBeat * DanceBeats - 0.3f, 0.4f);
            for (int beat = 0; beat < DanceBeats; beat++)
            {
                // Cada compás renueva el baile un segundo, y la campana sube de tono: se oye venir el final.
                CrowdCommands.Dance(center, radius, 1f);
                Bells?.Buy(beat);
                Rumble.Pulse(0.25f, 0.1f, 0.12f);
                ink.Enso(center, 0.2f, radius * 0.35f, 0.16f, InkFx.ShadowViolet, 0.2f, 0f, 0.25f);
                for (int i = 0; i < 4; i++)
                {
                    float angle = beat * 0.7f + i * Mathf.PI * 0.5f;
                    Vector3 note = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (radius * 0.75f) + Vector3.up * 2.1f;
                    ink.Smoke(note, 1, 0.1f, new Vector2(0.22f, 0.38f), new Vector2(0.5f, 0.8f), Vector3.up * 0.9f, InkFx.ShadowViolet);
                }

                yield return new WaitForSeconds(DanceBeat);
            }

            // La última campanada: caen todos, del centro hacia fuera.
            Bells?.Keystone();
            ink.Enso(center, 0.3f, radius * 1.05f, 0.4f, InkFx.ShadowViolet, DanceFall, 0.05f, 0.5f);
            ink.Smoke(center + Vector3.up * 0.4f, 6, 0.6f, new Vector2(0.7f, 1.2f), new Vector2(0.6f, 1f), Vector3.up * 0.8f, Haze);
            for (float time = 0f; time < DanceFall;)
            {
                time += Time.deltaTime;
                CrowdCommands.KillInRadius(center, radius * Mathf.Clamp01(time / DanceFall), bloodless: true, infects: true);
                yield return null;
            }
        }

        // ------------------------------------------------------------ Hora final

        private bool TryHour()
        {
            Vector3 center = Arsenal.Instance.Player.transform.position;
            ShadowPower.ProjectToGround(ref center);
            _hourReady = Time.time + HourWait;
            StartCoroutine(Hour(center, HourRadiusAt(HourLevel)));
            return true;
        }

        private IEnumerator Hour(Vector3 center, float radius)
        {
            InkFx ink = InkFx.Instance;
            FirstPersonPlayer player = Arsenal.Instance.Player;
            Bells?.Keystone();
            player.AddShake(0.25f);

            // Aviso: la tinta se recoge a los pies y se ve hasta dónde va a llegar.
            ink.Enso(center, radius * 0.9f, radius, 0.35f, InkFx.ShadowViolet, HourWindup, radius / HourSpeed, 0.6f);
            ink.Smoke(center + Vector3.up * 0.2f, 8, 1.2f, new Vector2(0.5f, 0.9f), new Vector2(0.5f, 0.8f), Vector3.up * 0.4f, Haze);
            yield return new WaitForSeconds(HourWindup);

            player.AddShake(0.7f);
            Rumble.Pulse(0.9f, 0.5f, 1.3f); // Largo, lo que tarda la ola en llegar al borde.
            ink.Splash(center + Vector3.up * 0.2f, Vector3.up, 30, new Vector2(3f, 7f), new Vector2(0.07f, 0.17f), InkFx.Ink, 1.1f);
            float front = 0f;
            float nextRing = 1.5f;
            float late = 0.5f; // Al llegar al borde, lo que se espera a los que quedaron sin sitio en su frame.
            Vector3 middle = center + Vector3.up;
            while (front < radius || late > 0f)
            {
                if (front >= radius)
                {
                    late -= Time.deltaTime;
                }

                front = Mathf.Min(radius, front + HourSpeed * Time.deltaTime);
                if (front >= nextRing)
                {
                    ink.Enso(center, front * 0.85f, front, 0.4f, InkFx.ShadowViolet, 0.14f, 0f, 0.4f);
                    nextRing += HourRingEvery;
                }

                if (front < radius)
                {
                    for (int i = 0; i < 4; i++)
                    {
                        float angle = Random.value * Mathf.PI * 2f;
                        var outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                        ink.Smoke(center + outward * front + Vector3.up * 0.4f, 1, 0.2f, new Vector2(0.5f, 1f), new Vector2(0.4f, 0.7f), outward * 3f + Vector3.up * 0.5f, Haze);
                    }
                }

                // Los de dentro ya han caído: en el disco solo quedan los que acaba de alcanzar el frente.
                int found = CrowdCommands.CollectAgentsInSweep(middle, middle, front, 3f, _reached);
                for (int i = 0; i < found && i < HourKillsPerFrame; i++)
                {
                    (Entity agent, float3 point, float _) = _reached[i];
                    Vector3 away = Vector3.ProjectOnPlane((Vector3)point - center, Vector3.up).normalized;
                    CrowdCommands.KillWithImpact(agent, point, away * Random.Range(3f, 5f) + Vector3.up * Random.Range(0.6f, 1.6f), massive: true, infects: true);
                }

                if (front >= radius && found <= HourKillsPerFrame)
                {
                    break;
                }

                yield return null;
            }
        }
    }
}
