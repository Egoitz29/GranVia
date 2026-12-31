using System.Collections;
using System.Collections.Generic;
using System.Text;
using GranVia.Crowd;
using GranVia.Gameplay.Upgrades.Tree;
using Unity.Entities;
using UnityEngine;

namespace GranVia.Gameplay.Lab
{
    /// <summary>
    /// Plaga encadenada: el báculo suelta un rayo de tinta violeta. Al que toca le mata como el toque de la mano, y de él
    /// salta al más cercano que tenga a tiro, y de ese al siguiente, uno detrás de otro. La cadena se corta si no queda
    /// nadie a la distancia de salto (sin paredes de por medio) o al llegar al máximo de muertos.
    /// </summary>
    public sealed class PlagueChain : LabWeapon
    {
        /// <summary>Un eslabón: el cuello del muerto, que baja con él cuando se desploma.</summary>
        private sealed class Link
        {
            public Vector3 Chest;
            public float Time;

            public Vector3 Position => Chest + Vector3.up * 0.1f + Vector3.down * (0.9f * Mathf.SmoothStep(0f, 1f, (UnityEngine.Time.time - Time - 0.25f) / 0.6f));
        }

        private const float BoltWidth = 0.075f;

        private static readonly RaycastHit[] Walls = new RaycastHit[24];

        private readonly List<CrowdCommands.NearAgent> _near = new List<CrowdCommands.NearAgent>();
        private float _range = 35f;
        private float _hop = 6.5f;
        private float _maxKills = 9f;
        private float _delay = 0.1f;
        private float _hold = 0.3f;
        private float _nextSpark;
        private int _blocked; // Más cercanos que tapaba una pared en la cadena de ahora (para el informe).

        public override string Name => "Plaga encadenada";
        public override string Description => "Clic: rayo del báculo. Mata al tocado y salta al más cercano, uno detrás de otro, hasta el máximo.";
        public override UpgradeGlyph Glyph => UpgradeGlyph.Plague;
        public override float Interval => 0.8f * (Arsenal != null ? Arsenal.MagicWait : 1f);
        public override bool Owned => Arsenal != null && Arsenal.PlagueStaffOwned;
        public override WeaponId Shows => WeaponId.Plague;

        /// <summary>Para las capturas (<see cref="DevCapture"/>): cómo fue la última cadena, salto a salto.</summary>
        internal static string LastReport { get; private set; } = string.Empty;

        /// <summary>Muertos por el rayo que aún no han soltado el alma: suenan a báculo y no a la mano (ver <see cref="KilledByStaff"/>).</summary>
        private static readonly HashSet<Entity> Zapped = new HashSet<Entity>();

        private static float _lastZap = -10f;

        /// <summary>Si a este lo ha matado el rayo, o se lo acaba de contagiar uno de los suyos. Se pregunta una vez por muerto.</summary>
        internal static bool KilledByStaff(Entity agent, bool contagion)
        {
            return Zapped.Remove(agent) || (contagion && Mathf.Abs(Time.time - _lastZap) < 0.15f);
        }

        private static bool Zap(Entity agent, Vector3 chest)
        {
            if (!KillTouch(agent, chest))
            {
                return false;
            }

            PrestigeRunner.Instance?.Risen.Raise(agent, chest - Vector3.up * ChestHeight);

            if (Zapped.Count > 256)
            {
                Zapped.Clear(); // Restos de otra partida.
            }

            Zapped.Add(agent);
            _lastZap = Time.time;
            return true;
        }

        /// <summary>Hay una cadena saltando.</summary>
        internal static bool Running { get; private set; }

        internal float Hop => _hop;

        protected override Vector3 Muzzle => Arsenal.View.Plague.Muzzle;

        public override void Tick()
        {
            PlagueRig staff = Arsenal.View.Plague;
            staff.Caught ??= Arsenal.Sounds.Slap;
            staff.Lit ??= Arsenal.Sounds.PlagueDraw;
            Spark();
        }

        /// <summary>Mover los hilos, con «Magia ampliada»: las marionetas sueltan la cadena desde donde cuelgan, al ritmo del báculo.</summary>
        private void Spark()
        {
            PrestigeRunner prestige = PrestigeRunner.Instance;
            if (prestige == null || !prestige.Strings.Holding || Arsenal.MagicPower <= 0)
            {
                _nextSpark = Time.time + Interval;
                return;
            }

            if (Time.time < _nextSpark)
            {
                return;
            }

            _nextSpark = Time.time + Interval;
            System.Func<Vector3> head = prestige.Strings.NextHead();
            if (TryNext(head(), out Vector3 chest))
            {
                var first = new Link { Chest = chest, Time = Time.time };
                LabBolt.Spawn(head, () => first.Position, InkFx.ShadowViolet, 0.4f, BoltWidth);
                LabBolt.Hit(chest);
                Run(Chain(first));
            }
        }

        public override void OnPress()
        {
            PlagueRig staff = Arsenal.View.Plague;
            PrestigeRunner prestige = PrestigeRunner.Instance;
            if (prestige != null && Prestige.Has(PrestigeSkill.Strings) && !prestige.Strings.Grab(Arsenal, Ground()))
            {
                return; // Ya los tiene colgados, o aquí no hay a quién.
            }

            staff.Fire();
            Recoil(staff.Motion.modelKick, staff.Motion.cameraKick);
            Arsenal.Sounds.PlagueShot();
            if (prestige != null && Prestige.Has(PrestigeSkill.Strings))
            {
                return;
            }

            if (prestige != null && Prestige.Has(PrestigeSkill.Abyss))
            {
                Vector3 ground = Ground();
                LabBolt.Spawn(() => Muzzle, () => ground, InkFx.ShadowViolet, 0.3f, BoltWidth, true);
                LabBolt.Hit(ground, 0.9f);
                prestige.Abyss.Open(Arsenal, ground);
                return;
            }

            if (!PickAgent(_range, out Entity agent, out Vector3 chest) || !Clear(Eye.position, chest) || !Zap(agent, chest))
            {
                // Al aire: el rayo sale igual y muere donde pega.
                bool solid = AimPoint(_range, out RaycastHit hit);
                Vector3 end = solid ? hit.point : AimRay.GetPoint(_range * 0.5f);
                LabBolt.Spawn(() => Muzzle, () => end, InkFx.ShadowViolet, 0.22f, BoltWidth * 0.7f, true);
                if (solid)
                {
                    LabBolt.Hit(end, 0.5f);
                }

                prestige?.Risen.Order(end);
                LastReport = "al aire";
                return;
            }

            var first = new Link { Chest = chest, Time = Time.time };
            LabBolt.Spawn(() => Muzzle, () => first.Position, InkFx.ShadowViolet, 0.4f, BoltWidth, true);
            LabBolt.Hit(chest);
            prestige?.Risen.Order(chest);
            Run(Chain(first));
        }

        public override void OnRelease() => PrestigeRunner.Instance?.Strings.Release(Arsenal);

        /// <summary>Donde se apunta, a ras de suelo: los pies de alguien o lo primero sólido.</summary>
        private Vector3 Ground()
        {
            if (PickAgent(_range, out _, out Vector3 chest))
            {
                return chest - Vector3.up * ChestHeight;
            }

            return AimPoint(_range, out RaycastHit hit) ? hit.point : AimRay.GetPoint(_range * 0.5f);
        }

        public override void OnHold()
        {
            if (Arsenal.HoldToAttack)
            {
                OnPress();
            }
        }

        /// <summary>De uno a otro: siempre al vivo más cercano al último. Los eslabones se ven a la vez y se apagan juntos.</summary>
        private IEnumerator Chain(Link last)
        {
            Running = true;
            var bolts = new List<LabBolt>();
            var report = new StringBuilder("1");
            int kills = 1;
            _blocked = 0;
            int most = Mathf.RoundToInt(_maxKills) + 2 * Arsenal.MagicPower;
            while (kills < most)
            {
                yield return new WaitForSeconds(_delay);
                if (!TryNext(last.Chest, out Vector3 chest))
                {
                    break;
                }

                Link from = last;
                var to = new Link { Chest = chest, Time = Time.time };
                kills++;
                report.Append($" →{Vector3.Distance(from.Chest, chest):0.0}m→ {kills}");
                bolts.Add(LabBolt.Spawn(() => from.Position, () => to.Position, InkFx.ShadowViolet, float.PositiveInfinity, BoltWidth));
                LabBolt.Hit(chest);
                Arsenal.View.Plague.Pulse(0.45f);
                Arsenal.Sounds.PlagueHop(kills - 1, Vector3.Distance(Eye.position, chest));
                last = to;
            }

            report.Append(kills >= most ? " (máximo)" : " (nadie más a tiro)").Append($", {_blocked} tapados");
            LastReport = report.ToString();
            Running = false;
            yield return new WaitForSeconds(_hold);
            foreach (LabBolt bolt in bolts)
            {
                bolt.Release(0.22f);
            }
        }

        /// <summary>Mata al vivo más cercano a <paramref name="from"/> que esté a la distancia de salto y sin paredes en medio.</summary>
        private bool TryNext(Vector3 from, out Vector3 chest)
        {
            CrowdCommands.CollectNearestAgents(from - Vector3.up * ChestHeight, _hop, _near);
            foreach (CrowdCommands.NearAgent near in _near)
            {
                chest = (Vector3)near.Position + Vector3.up * ChestHeight;
                if (!Clear(from, chest))
                {
                    _blocked++;
                }
                else if (Zap(near.Agent, chest))
                {
                    return true;
                }
            }

            chest = default;
            return false;
        }

        /// <summary>Nada sólido entre los dos puntos. Los cuerpos caídos y el jugador no cuentan.</summary>
        internal static bool Clear(Vector3 from, Vector3 to)
        {
            Vector3 along = to - from;
            float length = along.magnitude;
            if (length < 0.01f)
            {
                return true;
            }

            int count = Physics.RaycastNonAlloc(from, along / length, Walls, length, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (Walls[i].rigidbody == null && !(Walls[i].collider is CharacterController))
                {
                    return false;
                }
            }

            return true;
        }

        public override void Settings()
        {
            _range = Slider("Alcance del báculo (m)", _range, 5f, 80f);
            _hop = Slider("Salto (m)", _hop, 1f, 20f);
            _maxKills = Mathf.Round(Slider("Máximo de muertos", _maxKills, 1f, 40f));
            _delay = Slider("Retardo por salto (s)", _delay, 0f, 0.5f);
            _hold = Slider("Cadena encendida al acabar (s)", _hold, 0f, 2f);
        }
    }
}
