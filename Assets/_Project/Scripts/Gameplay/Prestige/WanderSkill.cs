using System.Collections.Generic;
using GranVia.Crowd;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using Random = UnityEngine.Random;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Alma en pena (<see cref="PrestigeSkill.Wander"/>): la pistola dispara una sola bala que no se para. Con el clic apretado va de uno a otro
    /// por donde se mira, atravesándolos, mientras le dura la mecha; al soltar, o al acabarse, sube, se hincha y estalla.
    /// </summary>
    internal sealed class WanderSkill
    {
        private const float Chest = 1.35f;
        private const float Hop = 1.2f; // Lo que sube entre uno y otro: por encima de las cabezas se la ve.
        private const float Close = 6f; // Más lejos solo va si no queda nadie antes.
        private const float TurnRate = 1000f; // Grados por segundo: curvas cerradas de uno a otro.
        private const float HitRadius = 0.25f;
        private const float HitHeight = 0.5f;
        private const float Impact = 5.5f;
        private const float SwellTime = 0.45f;
        private const float MaxStep = 1.2f; // Metros por paso: en las curvas y contra las paredes.
        private const float Nearest = 2.5f; // Más cerca del jugador no busca: taparía la vista.
        private const float SmellRadius = 7f;

        private readonly List<(Entity agent, float3 point, float along)> _touched = new List<(Entity, float3, float)>();
        private readonly List<CrowdCommands.NearAgent> _near = new List<CrowdCommands.NearAgent>();
        private Transform _body;
        private SmokeTrail _trail;
        private Vector3 _position;
        private Vector3 _heading;
        private float _life; // La mecha: lo que le queda.
        private float _swell; // Lo que le queda hinchándose, ya para estallar.
        private Vector3 _swellFrom;
        private float _nextTick;
        private float _budget; // Muertos que puede hacer ya: que no siegue la calle entera de golpe.
        private float _spin;
        private int _kills;

        /// <summary>Hay una bala fuera: hasta que se apague no se dispara otra.</summary>
        public bool Flying { get; private set; }

        public string Status => Flying ? $"Lleva {_kills} · estalla en {Mathf.Max(0f, _life):0.0} s o al soltar" : "Dispara y no sueltes";

        private static float FullLife => Mathf.Max(0.3f, Prestige.Values.WanderLife);

        public void Drop()
        {
            Flying = false;
            if (_body != null)
            {
                Object.Destroy(_body.gameObject);
            }

            _body = null;
        }

        public void Launch(Arsenal arsenal, Vector3 muzzle, Vector3 direction)
        {
            if (_body == null)
            {
                Build();
            }

            Flying = true;
            _kills = 0;
            _budget = 1f;
            _life = FullLife;
            _swell = 0f;
            _nextTick = 0f;
            _position = muzzle + direction * 0.4f;
            _heading = direction;
            _body.SetPositionAndRotation(_position, Quaternion.LookRotation(direction));
            _body.gameObject.SetActive(true);
            _trail.Clear();
            _trail.Emitting = true;
            PrestigeFx.Wisps(muzzle + direction * 0.9f, 3, 0.12f, direction * 3f, 0.16f, 0.4f, 0.35f);
        }

        public void Tick(Arsenal arsenal)
        {
            if (!Flying)
            {
                return;
            }

            float rate = Prestige.Values.WanderRate * (1f + 0.25f * arsenal.Pierce); // Con Bala perdida, más por el camino.
            _budget = Mathf.Min(_budget + rate * Time.deltaTime, 3f);
            _life -= Time.deltaTime;
            if (_swell <= 0f && (_life <= 0f || !arsenal.TriggerHeld || arsenal.Current != WeaponId.Pistol))
            {
                _swell = SwellTime;
                _swellFrom = _position;
                arsenal.Sounds.BoltBack();
            }

            if (_swell > 0f)
            {
                Swell(arsenal);
                return;
            }

            // En el último segundo avisa: late y suena cada vez más seguido.
            if (_life < 1f && Time.time >= _nextTick)
            {
                _nextTick = Time.time + Mathf.Lerp(0.07f, 0.24f, _life);
                arsenal.Sounds.CylinderClick();
            }

            Vector3 target = Target(arsenal);
            float left = Prestige.Values.WanderSpeed * Time.deltaTime;
            while (left > 0.001f)
            {
                float step = Mathf.Min(left, MaxStep);
                left -= step;
                Fly(arsenal, target, step);
            }

            _spin += 900f * Time.deltaTime;
            float throb = _life < 1f ? 0.35f * Mathf.Abs(Mathf.Sin(_life * _life * 22f)) + 0.4f * (1f - _life) : 0f;
            _body.SetPositionAndRotation(_position, Quaternion.LookRotation(_heading) * Quaternion.Euler(0f, 0f, _spin));
            _body.localScale = Vector3.one * (1f + throb);
        }

        /// <summary>Antes de estallar sube por encima de la gente y se hincha, chupando humo: se ve dónde va a ser.</summary>
        private void Swell(Arsenal arsenal)
        {
            _swell -= Time.deltaTime;
            float t = 1f - Mathf.Clamp01(_swell / SwellTime);
            float floor = arsenal.Player.transform.position.y;
            _position = Vector3.Lerp(_swellFrom, new Vector3(_swellFrom.x, Mathf.Max(_swellFrom.y, floor + 2.9f), _swellFrom.z), Mathf.SmoothStep(0f, 1f, t * 1.4f));
            _spin += Mathf.Lerp(900f, 2600f, t) * Time.deltaTime;
            _body.SetPositionAndRotation(_position, Quaternion.Euler(-90f, 0f, 0f) * Quaternion.Euler(0f, 0f, _spin));
            _body.localScale = Vector3.one * Mathf.Lerp(1.2f, 4f, t * t);
            Vector3 around = Random.onUnitSphere * 1.3f;
            PrestigeFx.Wisps(_position + around, 1, 0.1f, -around * 3f, 0.3f, 0.35f, 0.55f);
            if (_swell <= 0f)
            {
                Burst(arsenal);
            }
        }

        /// <summary>La mecha, alrededor de la mira.</summary>
        public void Draw()
        {
            if (Flying)
            {
                float u = HudPainter.Unit;
                float left = Mathf.Clamp01(_life / FullLife);
                var center = new Vector2(0.5f * Screen.width, 0.5f * Screen.height);
                HudPainter.Arc(center, 38f * u, 9f * u, 0f, 360f, HudPainter.WithAlpha(HudPainter.Ink, 0.7f));
                HudPainter.Arc(center, 38f * u, 5f * u, 0f, 360f * left,
                    HudPainter.WithAlpha(_life < 1f ? HudPainter.Ember : HudPainter.Violet, 1f));
            }
        }

        public void DrawCount()
        {
            if (Flying && _swell <= 0f)
            {
                float u = HudPainter.Unit;
                HudPainter.Text(new Rect(0.5f * Screen.width - 100f * u, 0.5f * Screen.height + 48f * u, 200f * u, 56f * u), $"{Mathf.CeilToInt(_life)}", 46f,
                    TextAnchor.MiddleCenter, _life < 1f ? HudPainter.Ember : HudPainter.Bone);
            }
        }

        /// <summary>
        /// Va a por el siguiente que tiene cerca, y los que están en la línea de la mirada le tiran más: se la lleva por donde se mira.
        /// Sin nadie a mano, sigue esa línea.
        /// </summary>
        private Vector3 Target(Arsenal arsenal)
        {
            Vector3 feet = arsenal.Player.transform.position;
            Vector3 look = Vector3.ProjectOnPlane(arsenal.View.Eye.forward, Vector3.up).normalized;
            float range = Mathf.Max(Nearest, Prestige.Values.WanderRange);
            CrowdCommands.CollectNearestAgents(_position + Vector3.down * Chest, SmellRadius, _near);
            float best = float.MaxValue;
            Vector3 found = default;
            foreach (CrowdCommands.NearAgent near in _near)
            {
                Vector3 to = (Vector3)near.Position - feet;
                to.y = 0f;
                float ahead = Vector3.Dot(to, look);
                if (ahead < Nearest || ahead > range)
                {
                    continue;
                }

                Vector3 way = (Vector3)near.Position + Vector3.up * Chest - _position;
                float distance = way.magnitude;
                float aside = Mathf.Max(0f, (to - look * ahead).magnitude - 1.5f);
                float score = distance + aside * 2.5f + Mathf.Max(0f, ahead - Close) * 0.9f + (1f - Vector3.Dot(way / Mathf.Max(0.01f, distance), _heading)) * 1.6f;
                if (score < best)
                {
                    best = score;
                    way.y = 0f;
                    found = (Vector3)near.Position + Vector3.up * (Chest + Mathf.Clamp((way.magnitude - 0.9f) * 0.8f, 0f, Hop)); // Sube y le cae encima.
                }
            }

            if (best < float.MaxValue)
            {
                return found;
            }

            float gone = Mathf.Clamp(Vector3.Dot(_position - feet, look) + 6f, Nearest, range);
            return feet + look * gone + Vector3.up * (Chest + Hop * 0.7f);
        }

        private void Fly(Arsenal arsenal, Vector3 target, float step)
        {
            Vector3 wanted = target - _position;
            if (wanted.sqrMagnitude > 0.04f)
            {
                float turn = TurnRate * Mathf.Deg2Rad * step / Mathf.Max(1f, Prestige.Values.WanderSpeed);
                _heading = Vector3.RotateTowards(_heading, wanted.normalized, turn, 0f).normalized;
            }

            float solid = Prestige.SolidDistance(_position, _heading, step + 0.15f, out RaycastHit wall);
            if (wall.collider != null)
            {
                arsenal.Effects.StoneHit(wall.point, wall.normal);
                InkFx.Instance.Splash(wall.point, wall.normal, 3, new Vector2(1.5f, 3.5f), new Vector2(0.03f, 0.06f), InkFx.Ink, 0.7f);
                _heading = Vector3.Reflect(_heading, wall.normal).normalized;
                step = Mathf.Max(0f, solid - 0.15f);
                _position += wall.normal * 0.05f;
            }

            Vector3 from = _position;
            _position += _heading * step;
            if (_budget < 1f || CrowdCommands.CollectAgentsInSweep(from, _position, HitRadius, HitHeight, _touched) == 0)
            {
                return;
            }

            foreach ((Entity agent, float3 point, float _) in _touched)
            {
                if (_budget < 1f)
                {
                    break;
                }

                var wound = new Vector3(point.x, _position.y, point.z);
                if (!CrowdCommands.KillWithImpact(agent, wound, (_heading + Vector3.up * 0.15f) * Impact, massive: true))
                {
                    continue;
                }

                _budget -= 1f;
                _kills++;
                BloodStains.Instance?.Spray(wound, _heading, 0.8f);
                InkFx.Instance.Splash(wound, _heading + Vector3.up * 0.4f, 3, new Vector2(2f, 5f), new Vector2(0.03f, 0.07f), InkFx.Ink, 0.6f);
                PrestigeFx.Wisps(wound, 2, 0.15f, _heading * 2f, 0.22f, 0.6f, 0.4f);
                arsenal.Sounds.BodyImpact(Vector3.Distance(arsenal.View.Eye.position, wound));
            }
        }

        private void Burst(Arsenal arsenal)
        {
            Flying = false;
            _trail.Emitting = false;
            _trail.Release();
            _trail = null;
            Object.Destroy(_body.gameObject);
            _body = null;
            PrestigeFx.InkBurst(arsenal, _position, Prestige.Values.WanderBurst);
        }

        private void Build()
        {
            _body = new GameObject("Alma en pena").transform;
            var shell = new GameObject("Bala");
            shell.transform.SetParent(_body, false);
            shell.AddComponent<MeshFilter>().sharedMesh = PrestigeFx.Bullet;
            shell.AddComponent<MeshRenderer>().sharedMaterial = PrestigeFx.Bone;
            _trail = PrestigeFx.AddTrail(_body, 0.2f, 0.95f, 1.2f);
        }
    }
}
