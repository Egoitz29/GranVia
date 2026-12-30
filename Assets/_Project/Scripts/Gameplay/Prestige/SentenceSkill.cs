using System.Collections.Generic;
using GranVia.Crowd;
using GranVia.Gameplay.Lab;
using GranVia.Gameplay.Upgrades.Tree;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Sentencia (<see cref="PrestigeSkill.Sentence"/>): con la pistola, mantener Q congela la calle. A quien se le pasa la mira por
    /// encima le sale una marca y, al soltar, caen todos en un segundo, un disparo detrás de otro. Se recarga matando con la pistola.
    /// </summary>
    internal sealed class SentenceSkill
    {
        /// <summary>No llega a cero: hay cuentas de la multitud que dividen por el tiempo del fotograma.</summary>
        private const float FrozenTime = 0.01f;

        private const float SeeRadius = 70f;
        private const float SwipeStep = 1.2f; // Grados: con un giro rápido no se salta a nadie.
        private const int MaxSwipeSteps = 10;
        private const float Slack = 0.7f; // Grados de más a cada lado.
        private const float ExecuteTime = 1f;
        private const float Impact = 7.5f;

        private struct Mark
        {
            public Entity Agent;
            public Vector3 Chest;
        }

        private readonly List<CrowdCommands.NearAgent> _seen = new List<CrowdCommands.NearAgent>();
        private readonly HashSet<Entity> _marked = new HashSet<Entity>();
        private readonly List<Mark> _marks = new List<Mark>();
        private int _next; // El siguiente en caer.
        private float _nextShot;
        private float _charge = 1f; // 0..1.
        private float _until; // En tiempo real.
        private float _normalTime = 1f;
        private float _debugUntil;
        private Vector3 _lastLook;

        /// <summary>La calle está congelada y se está marcando gente.</summary>
        public bool Marking { get; private set; }

        /// <summary>Con la calle congelada, el jugador se mueve en tiempo real.</summary>
        public static bool Frozen => PrestigeRunner.Instance != null && PrestigeRunner.Instance.Sentence.Marking;

        private bool Executing => !Marking && _next < _marks.Count;

        public string Status => Marking ? $"Marcados: {_marks.Count} de {Prestige.Values.SentenceMarks:0}"
            : Executing ? "Cayendo..."
            : _charge >= 1f ? "Lista: mantén Q"
            : $"Se recarga: {_charge * Prestige.Values.SentenceKills:0} de {Prestige.Values.SentenceKills:0}";

        /// <summary>Pruebas: como mantener Q ese rato.</summary>
        public void DebugHold(float seconds) => _debugUntil = Time.unscaledTime + seconds;

        public void Drop()
        {
            Thaw();
            _marks.Clear();
            _marked.Clear();
            _next = 0;
            _charge = 1f;
        }

        public void Killed(int kills)
        {
            if (Prestige.Has(PrestigeSkill.Sentence) && !Marking && !Executing && Arsenal.Instance.Current == WeaponId.Pistol)
            {
                _charge = Mathf.Min(1f, _charge + kills / Mathf.Max(1f, Prestige.Values.SentenceKills));
            }
        }

        public void Tick(Arsenal arsenal)
        {
            if (!Marking && Mathf.Approximately(Time.timeScale, FrozenTime))
            {
                Time.timeScale = _normalTime; // Se cortó con la pausa puesta: al quitarla devuelve el tiempo congelado.
            }

            bool debug = Time.unscaledTime < _debugUntil;
            bool can = Prestige.Has(PrestigeSkill.Sentence) && arsenal.Current == WeaponId.Pistol && (arsenal.CanCast || (debug && !GameInput.MenuOpen));
            if (Marking)
            {
                if (!can)
                {
                    Thaw();
                    _marks.Clear();
                    _next = 0;
                    return;
                }

                Swipe(arsenal.View.Eye);
                if (Time.unscaledTime >= _until || !(Controls.ScytheHeld || debug))
                {
                    Thaw();
                    _charge = _marks.Count > 0 ? 0f : 1f; // Sin marcar a nadie no se gasta.
                    _nextShot = Time.time + 0.12f;
                }

                return;
            }

            if (Executing)
            {
                Execute(arsenal);
            }
            else if (can && _charge >= 1f && (Controls.ScythePressed || debug))
            {
                Freeze(arsenal);
            }
        }

        private void Freeze(Arsenal arsenal)
        {
            Marking = true;
            _marks.Clear();
            _marked.Clear();
            _next = 0;
            _until = Time.unscaledTime + Prestige.Values.SentenceTime;
            _normalTime = Time.timeScale;
            Time.timeScale = FrozenTime;
            _lastLook = arsenal.View.Eye.forward;
            CrowdCommands.CollectNearestAgents(arsenal.Player.transform.position, SeeRadius, _seen); // Quietos: basta con mirarlos una vez.
            arsenal.Sounds.BoltBack();
        }

        private void Thaw()
        {
            if (Marking)
            {
                Marking = false;
                _debugUntil = 0f;
                if (Mathf.Approximately(Time.timeScale, FrozenTime))
                {
                    Time.timeScale = _normalTime;
                }
            }
        }

        /// <summary>Marca a los que ha cruzado la mira desde el fotograma anterior, como mucho uno por cada trozo del giro.</summary>
        private void Swipe(Transform eye)
        {
            Vector3 look = eye.forward;
            int steps = Mathf.Clamp(Mathf.CeilToInt(Vector3.Angle(_lastLook, look) / SwipeStep), 1, MaxSwipeSteps);
            int most = Mathf.RoundToInt(Prestige.Values.SentenceMarks);
            for (int s = 1; s <= steps && _marks.Count < most; s++)
            {
                TryMark(eye.position, Vector3.Slerp(_lastLook, look, s / (float)steps));
            }

            _lastLook = look;
        }

        private void TryMark(Vector3 eye, Vector3 look)
        {
            float yaw = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg;
            float pitch = Mathf.Asin(Mathf.Clamp(look.y, -1f, 1f)) * Mathf.Rad2Deg;
            foreach (CrowdCommands.NearAgent near in _seen) // Del más cercano al más lejano.
            {
                if (_marked.Contains(near.Agent))
                {
                    continue;
                }

                Vector3 offset = (Vector3)near.Position - eye;
                float distance = Mathf.Max(0.5f, new Vector2(offset.x, offset.z).magnitude);
                float aside = Mathf.Abs(Mathf.DeltaAngle(yaw, Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg));
                if (aside > Mathf.Atan2(0.32f, distance) * Mathf.Rad2Deg + Slack
                    || pitch < Mathf.Atan2(offset.y, distance) * Mathf.Rad2Deg - Slack
                    || pitch > Mathf.Atan2(offset.y + 1.8f, distance) * Mathf.Rad2Deg + Slack)
                {
                    continue;
                }

                Vector3 chest = (Vector3)near.Position + Vector3.up * 1.25f;
                if (!PlagueChain.Clear(eye, chest))
                {
                    continue;
                }

                _marked.Add(near.Agent);
                _marks.Add(new Mark { Agent = near.Agent, Chest = chest });
                WeaponSounds.Current?.CylinderClick();
                return;
            }
        }

        private void Execute(Arsenal arsenal)
        {
            float interval = Mathf.Min(0.09f, ExecuteTime / _marks.Count);
            bool blasted = false;
            for (int shots = 0; shots < 3 && _next < _marks.Count && Time.time >= _nextShot && !blasted; shots++)
            {
                _nextShot = Mathf.Max(_nextShot, Time.time - Time.deltaTime) + interval;
                blasted = Shoot(arsenal, _marks[_next++], shots == 0);
            }

            if (_next >= _marks.Count)
            {
                _marks.Clear();
                _marked.Clear();
                _next = 0;
            }
        }

        /// <summary>Un disparo que no falla. Con las mejoras de bala, atraviesa a los de detrás y estalla. Dice si ha estallado.</summary>
        private static bool Shoot(Arsenal arsenal, Mark mark, bool withEffects)
        {
            if (!CrowdCommands.TryGetLivingAgentPosition(mark.Agent, out float3 feet))
            {
                return false;
            }

            Transform eye = arsenal.View.Eye;
            Vector3 chest = (Vector3)feet + Vector3.up * 1.3f;
            Vector3 direction = (chest - eye.position).normalized;
            bool cursed = arsenal.CursedLevel > 0;
            CrowdCommands.KillWithImpact(mark.Agent, chest, (direction + Vector3.up * 0.12f) * Impact, cursed && arsenal.GibRadius > 0f);
            BloodStains.Instance?.Spray(chest, direction, 1f);
            if (arsenal.Pierce > 0)
            {
                arsenal.ShootBullet(new Ray(chest + direction * 0.6f, direction), 40f, Impact * 0.8f, -1); // Los que atraviesa además de él.
            }

            if (cursed)
            {
                arsenal.Blast(chest, Arsenal.CursedRadiusAt(arsenal.CursedLevel), 6f, false, shot: true);
            }

            Vector3 muzzle = arsenal.View.Muzzle;
            arsenal.Effects.Tracer(muzzle, chest);
            if (withEffects)
            {
                arsenal.Effects.Muzzle(muzzle, direction, 0.2f, eye);
                arsenal.Sounds.Shoot(false);
                arsenal.View.Kick(0.5f);
                arsenal.Player.AddShake(0.05f, 0.2f);
            }

            return cursed;
        }

        // ------------------------------------------------------------ Marcas

        public void Draw()
        {
            Camera camera = Camera.main;
            if (camera == null || (!Marking && !Executing))
            {
                return;
            }

            float u = HudPainter.Unit;
            for (int i = _next; i < _marks.Count; i++)
            {
                Vector3 chest = _marks[i].Chest;
                if (!Marking && CrowdCommands.TryGetLivingAgentPosition(_marks[i].Agent, out float3 feet))
                {
                    chest = (Vector3)feet + Vector3.up * 1.25f;
                }

                Vector3 screen = camera.WorldToScreenPoint(chest + Vector3.up * 0.95f);
                if (screen.z > 0f)
                {
                    var at = new Vector2(screen.x, Screen.height - screen.y);
                    float size = Mathf.Clamp(420f / screen.z, 34f, 70f) * u;
                    HudPainter.Sprite(TreeSprite.Medallion, at, size * 1.35f, HudPainter.WithAlpha(HudPainter.Ink, 0.8f));
                    HudPainter.Glyph(UpgradeGlyph.Skull, at, size, HudPainter.Violet);
                }
            }

            if (Marking)
            {
                var center = new Vector2(0.5f * Screen.width, 0.5f * Screen.height);
                float left = Mathf.Clamp01((_until - Time.unscaledTime) / Mathf.Max(0.1f, Prestige.Values.SentenceTime));
                HudPainter.Arc(center, 34f * u, 5f * u, -90f, 360f * left, HudPainter.WithAlpha(HudPainter.Violet, 0.9f));
            }
        }

        /// <summary>Aparte: un texto en medio de la tanda de dibujos le cambia la textura.</summary>
        public void DrawCount()
        {
            if (Marking)
            {
                float u = HudPainter.Unit;
                var center = new Vector2(0.5f * Screen.width, 0.5f * Screen.height);
                HudPainter.Text(new Rect(center.x - 100f * u, center.y + 44f * u, 200f * u, 44f * u), $"{_marks.Count}", 34f, TextAnchor.MiddleCenter, HudPainter.Bone);
            }
        }
    }
}
