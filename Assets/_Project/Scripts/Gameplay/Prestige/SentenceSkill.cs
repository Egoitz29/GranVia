using System.Collections.Generic;
using GranVia.Crowd;
using GranVia.Gameplay.Lab;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Sentencia (<see cref="PrestigeSkill.Sentence"/>): con la pistola, mantener Q congela la calle. A quien se le pasa la mira por
    /// encima le sale un aro de tinta, cosido al anterior por un hilo; al soltar sale una sola bala que recorre el hilo entero. Con todas
    /// las marcas puestas, al final revienta. Se recarga matando con la pistola.
    /// </summary>
    internal sealed class SentenceSkill
    {
        /// <summary>No llega a cero: hay cuentas de la multitud que dividen por el tiempo del fotograma.</summary>
        private const float FrozenTime = 0.01f;

        private const float SeeRadius = 70f;
        private const float SwipeStep = 1.2f; // Grados: con un giro rápido no se salta a nadie.
        private const int MaxSwipeSteps = 10;
        private const float Slack = 0.7f; // Grados de más a cada lado.
        private const float RunTime = 1.3f; // Lo que tarda, más o menos, en recorrer el hilo entero.
        private const int KillsPerFrame = 4;
        private const float Impact = 7.5f;
        private const float LastBreath = 0.28f; // El silencio antes de la última, si revienta.
        private const int Bends = 8; // Puntos del hilo entre uno y otro.
        private const float ThreadGrow = 0.12f;

        private struct Mark
        {
            public Entity Agent;
            public Vector3 Chest;
            public float Born; // En tiempo real.
        }

        private readonly List<CrowdCommands.NearAgent> _seen = new List<CrowdCommands.NearAgent>();
        private readonly HashSet<Entity> _marked = new HashSet<Entity>();
        private readonly List<Mark> _marks = new List<Mark>();
        private int _next; // El siguiente en caer.
        private Transform _bullet;
        private SmokeTrail _trail;
        private Vector3 _from;
        private float _hop; // 0..1 del salto.
        private float _speed;
        private float _breath;
        private float _charge = 1f; // 0..1.
        private float _until; // En tiempo real.
        private float _normalTime = 1f;
        private float _debugUntil;
        private Vector3 _lastLook;
        private float _countFrom; // Los que caen por la propia sentencia no la recargan.
        private bool _full; // Se pusieron todas las marcas.
        private float _chill; // 0..1: cuánto se nota la calle congelada.
        private Volume _volume;
        private VolumeProfile _profile;
        private readonly InkMarks _rings = new InkMarks();
        private readonly List<Entity> _waiting = new List<Entity>();
        private LineRenderer _thread;
        private LineRenderer _threadEdge;
        private Vector3[] _threadPoints = new Vector3[0];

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
            _countFrom = 0f;
            _full = false;
            EndBullet();
            _rings.Drop();
            Paint();
            _chill = 0f;
            Chill();
        }

        public void Killed(int kills)
        {
            if (Prestige.Has(PrestigeSkill.Sentence) && !Marking && !Executing && Time.time > _countFrom && Arsenal.Instance.Current == WeaponId.Pistol)
            {
                _charge = Mathf.Min(1f, _charge + kills / Mathf.Max(1f, Prestige.Values.SentenceKills));
            }
        }

        public void Tick(Arsenal arsenal)
        {
            Act(arsenal);
            Paint();
            Chill();
        }

        private void Act(Arsenal arsenal)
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
                    ShowRings();
                    return;
                }

                Swipe(arsenal.View.Eye);
                if (Time.unscaledTime >= _until || !(Controls.ScytheHeld || debug))
                {
                    Thaw();
                    _charge = _marks.Count > 0 ? 0f : 1f; // Sin marcar a nadie no se gasta.
                    _full = _marks.Count >= Mathf.RoundToInt(Prestige.Values.SentenceMarks);
                    if (_marks.Count > 0)
                    {
                        Launch(arsenal);
                    }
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
                Vector3 offset = (Vector3)near.Position - eye;
                float distance = Mathf.Max(0.5f, new Vector2(offset.x, offset.z).magnitude);
                float aside = Mathf.Abs(Mathf.DeltaAngle(yaw, Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg));
                if (aside > Mathf.Atan2(0.32f, distance) * Mathf.Rad2Deg + Slack
                    || pitch < Mathf.Atan2(offset.y, distance) * Mathf.Rad2Deg - Slack
                    || pitch > Mathf.Atan2(offset.y + 1.8f, distance) * Mathf.Rad2Deg + Slack)
                {
                    continue;
                }

                // Solo a quien se ve: el ya marcado tapa a los de detrás, y para llegar a ellos hay que mover la mira.
                Vector3 chest = (Vector3)near.Position + Vector3.up * 1.25f;
                if (_marked.Contains(near.Agent) || !PlagueChain.Clear(eye, chest))
                {
                    return;
                }

                _marked.Add(near.Agent);
                _marks.Add(new Mark { Agent = near.Agent, Chest = chest, Born = Time.unscaledTime });
                ShowRings();
                WeaponSounds.Current?.CylinderClick();
                return;
            }
        }

        /// <summary>
        /// Un solo disparo, hacia el último marcado: es a quien se está mirando. De ahí la bala desanda el hilo hasta el primero, así que
        /// a los que quedaron detrás les llega por el hilo y no de la pistola.
        /// </summary>
        private void Launch(Arsenal arsenal)
        {
            _marks.Reverse();
            Vector3 muzzle = arsenal.View.Muzzle;
            float length = Vector3.Distance(muzzle, _marks[0].Chest);
            for (int i = 1; i < _marks.Count; i++)
            {
                length += Vector3.Distance(_marks[i - 1].Chest, _marks[i].Chest);
            }

            _speed = Mathf.Max(30f, length / RunTime);
            _from = muzzle + arsenal.View.Eye.forward * 0.5f;
            _hop = 0f;
            _breath = _full ? LastBreath : 0f;
            EndBullet();
            _bullet = new GameObject("Bala de sentencia").transform;
            _bullet.position = _from;
            _bullet.gameObject.AddComponent<MeshFilter>().sharedMesh = PrestigeFx.Bullet;
            _bullet.gameObject.AddComponent<MeshRenderer>().sharedMaterial = PrestigeFx.Bone;
            _trail = PrestigeFx.AddTrail(_bullet, 0.2f, 0.8f, 1.2f);
            Transform eye = arsenal.View.Eye;
            arsenal.Effects.Muzzle(muzzle, eye.forward, 0.24f, eye);
            arsenal.Sounds.Shoot(false);
            arsenal.View.Kick(1f);
            arsenal.Player.AddShake(0.12f, 0.3f);
            ShowRings();
        }

        private void EndBullet()
        {
            if (_bullet != null)
            {
                _trail.Emitting = false;
                _trail.Release();
                Object.Destroy(_bullet.gameObject);
            }

            _bullet = null;
        }

        private void Execute(Arsenal arsenal)
        {
            float time = Time.deltaTime;
            int fallen = _next;
            bool blasted = false;
            for (int kills = 0; kills < KillsPerFrame && !blasted && time > 0f && _next < _marks.Count; kills++)
            {
                bool last = _next == _marks.Count - 1;
                if (last && _breath > 0f && _marks.Count > 1)
                {
                    // El silencio antes de la última: la bala se queda en el aire y se hincha.
                    _breath -= time;
                    _bullet.localScale = Vector3.one * Mathf.Lerp(2.6f, 1f, Mathf.Clamp01(_breath / LastBreath));
                    _bullet.Rotate(0f, 0f, 1400f * time, Space.Self);
                    break;
                }

                // Empieza despacio y acaba lanzada.
                Vector3 span = _marks[_next].Chest - _from;
                float hopTime = Mathf.Max(0.012f, span.magnitude / (_speed * Mathf.Lerp(0.65f, 1.6f, _next / (float)_marks.Count)));
                float before = _hop;
                _hop = Mathf.Min(1f, _hop + time / hopTime);
                time -= (_hop - before) * hopTime;
                float arch = _next == 0 ? 0f : 0.6f + span.magnitude * 0.05f; // De uno a otro, por encima de las cabezas.
                Vector3 at = _from;
                for (int k = 1; k <= 3; k++)
                {
                    float t = Mathf.Lerp(before, _hop, k / 3f);
                    Vector3 next = _from + span * t + Vector3.up * (arch * Mathf.Sin(t * Mathf.PI));
                    if (k < 3)
                    {
                        _trail.Through(next);
                    }

                    at = next;
                }

                Vector3 step = at - _bullet.position;
                _bullet.SetPositionAndRotation(at, step.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(step) : _bullet.rotation);
                if (_hop < 1f)
                {
                    break;
                }

                blasted = Hit(arsenal, _marks[_next], span.normalized, last && _full);
                _from = _marks[_next].Chest;
                _hop = 0f;
                _next++;
            }

            if (_next >= _marks.Count)
            {
                _marks.Clear();
                _marked.Clear();
                _next = 0;
                _full = false;
                _countFrom = Time.time + 1.5f;
                EndBullet();
            }

            if (_next != fallen)
            {
                ShowRings();
            }
        }

        /// <summary>La bala llega a uno. Con las mejoras, atraviesa a los de detrás y estalla. Dice si ha estallado.</summary>
        private static bool Hit(Arsenal arsenal, Mark mark, Vector3 direction, bool burst)
        {
            bool cursed = arsenal.CursedLevel > 0;
            if (CrowdCommands.TryGetLivingAgentPosition(mark.Agent, out float3 _))
            {
                Vector3 chest = mark.Chest;
                CrowdCommands.KillWithImpact(mark.Agent, chest, (direction + Vector3.up * 0.12f) * Impact, cursed && arsenal.GibRadius > 0f);
                BloodStains.Instance?.Spray(chest, direction, 1f);
                PrestigeFx.Wisps(chest, 3, 0.18f, direction * 1.8f, 0.26f, 0.7f, 0.45f);
                arsenal.Sounds.BodyImpact(Vector3.Distance(arsenal.View.Eye.position, chest));
                if (arsenal.Pierce > 0)
                {
                    Vector3 flat = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
                    arsenal.ShootBullet(new Ray(chest + flat * 0.6f, flat), 40f, Impact * 0.8f, -1); // Los que atraviesa además de él.
                }

                if (cursed && !burst)
                {
                    arsenal.Blast(chest, Arsenal.CursedRadiusAt(arsenal.CursedLevel), 6f, false, shot: true);
                }
            }

            if (burst)
            {
                PrestigeFx.InkBurst(arsenal, mark.Chest, Prestige.Values.SentenceBurst); // Aunque a este se lo llevara otro.
            }

            return cursed || burst;
        }

        // ------------------------------------------------------------ Marcas

        private void ShowRings()
        {
            _waiting.Clear();
            for (int i = _next; i < _marks.Count; i++)
            {
                _waiting.Add(_marks[i].Agent);
            }

            _rings.Show(_waiting, InkMarks.Shape.Verdict, InkMarks.Shape.Verdict);
        }

        /// <summary>Los aros y el hilo que los une en el orden en que caerán; se va gastando con los disparos.</summary>
        private void Paint()
        {
            _rings.Tick();
            int links = _marks.Count - _next - 1;
            if (_thread != null && _threadEdge != null)
            {
                _thread.enabled = _threadEdge.enabled = links > 0;
            }

            if (links <= 0)
            {
                return;
            }

            if (_thread == null)
            {
                _thread = Thread("Hilo de sentencia", SoulCollectFx.Instance != null ? SoulCollectFx.Instance.ThreadMaterial : InkFx.Instance.StrokeMaterial, 0.13f,
                    Color.Lerp(InkFx.Ink, InkFx.ShadowViolet, 0.3f), 0.95f);
                _thread.textureMode = LineTextureMode.Tile;
                _thread.textureScale = new Vector2(0.45f, 1f);
                _threadEdge = Thread("Filo", PrestigeFx.Edge, 0.04f, InkFx.ShadowViolet, 0.6f);
            }

            for (int i = _next; i < _marks.Count; i++)
            {
                if (!Marking && CrowdCommands.TryGetLivingAgentPosition(_marks[i].Agent, out float3 feet))
                {
                    Mark mark = _marks[i];
                    mark.Chest = (Vector3)feet + Vector3.up * 1.25f;
                    _marks[i] = mark;
                }
            }

            // De aro a aro, por encima de las cabezas: entre la gente no se vería.
            int count = links * Bends + 1;
            if (_threadPoints.Length < count)
            {
                _threadPoints = new Vector3[Mathf.Max(count, 256)];
            }

            _threadPoints[0] = _rings.PlaceOf(_marks[_next].Agent, _marks[_next].Chest + Vector3.up);
            for (int link = 0; link < links; link++)
            {
                Mark to = _marks[_next + link + 1];
                Vector3 from = _rings.PlaceOf(_marks[_next + link].Agent, _marks[_next + link].Chest + Vector3.up);
                Vector3 end = _rings.PlaceOf(to.Agent, to.Chest + Vector3.up);
                float grown = Mathf.Clamp01((Time.unscaledTime - to.Born) / ThreadGrow);
                float sag = Mathf.Min(0.35f, Vector3.Distance(from, end) * 0.06f);
                for (int k = 1; k <= Bends; k++)
                {
                    float t = k / (float)Bends * grown;
                    float sway = 0.04f * Mathf.Sin(Time.unscaledTime * 2.6f + (link * Bends + k) * 0.9f);
                    _threadPoints[link * Bends + k] = Vector3.Lerp(from, end, t) + Vector3.up * ((sway - sag) * Mathf.Sin(t * Mathf.PI));
                }
            }

            foreach (LineRenderer line in new[] { _thread, _threadEdge })
            {
                line.positionCount = count;
                line.SetPositions(_threadPoints);
            }
        }

        private static LineRenderer Thread(string name, Material material, float width, Color color, float alpha)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.widthMultiplier = width;
            line.startColor = line.endColor = InkFx.WithAlpha(color, alpha);
            line.numCornerVertices = 2;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        /// <summary>Mientras está parada, la calle pierde el color y se cierra por los bordes.</summary>
        private void Chill()
        {
            _chill = Mathf.MoveTowards(_chill, Marking ? 1f : 0f, Time.unscaledDeltaTime * (Marking ? 7f : 4f));
            if (_volume == null)
            {
                if (_chill <= 0f)
                {
                    return;
                }

                _profile = ScriptableObject.CreateInstance<VolumeProfile>();
                _profile.name = "Calle congelada";
                ColorAdjustments color = _profile.Add<ColorAdjustments>();
                color.saturation.Override(-42f);
                color.colorFilter.Override(new Color(0.86f, 0.82f, 1f));
                color.postExposure.Override(0.15f);
                Vignette vignette = _profile.Add<Vignette>();
                vignette.intensity.Override(0.38f);
                vignette.color.Override(InkFx.Ink);
                _volume = new GameObject("Calle congelada").AddComponent<Volume>();
                _volume.isGlobal = true;
                _volume.priority = 60f;
                _volume.sharedProfile = _profile;
            }

            _volume.weight = Mathf.SmoothStep(0f, 1f, _chill);
            _volume.enabled = _chill > 0f;
        }

        /// <summary>Se acaba la partida: lo suyo de la escena, fuera.</summary>
        public void Dispose()
        {
            Thaw();
            EndBullet();
            if (_volume != null)
            {
                Object.Destroy(_volume.gameObject);
                Object.Destroy(_profile);
            }

            foreach (LineRenderer line in new[] { _thread, _threadEdge })
            {
                if (line != null)
                {
                    Object.Destroy(line.gameObject);
                }
            }
        }

        public void Draw()
        {
            float u = HudPainter.Unit;
            if (Marking)
            {
                var center = new Vector2(0.5f * Screen.width, 0.5f * Screen.height);
                float left = Mathf.Clamp01((_until - Time.unscaledTime) / Mathf.Max(0.1f, Prestige.Values.SentenceTime));
                HudPainter.Arc(center, 30f * u, 3f * u, -90f, 360f * left, HudPainter.WithAlpha(HudPainter.Violet, 0.9f));
            }
        }

        /// <summary>Aparte: un texto en medio de la tanda de dibujos le cambia la textura.</summary>
        public void DrawCount()
        {
            if (Marking)
            {
                float u = HudPainter.Unit;
                var center = new Vector2(0.5f * Screen.width, 0.5f * Screen.height);
                HudPainter.Text(new Rect(center.x - 100f * u, center.y + 44f * u, 200f * u, 44f * u), $"{_marks.Count}", 34f, TextAnchor.MiddleCenter,
                    _marks.Count >= Mathf.RoundToInt(Prestige.Values.SentenceMarks) ? HudPainter.Violet : HudPainter.Bone);
            }
        }
    }
}
