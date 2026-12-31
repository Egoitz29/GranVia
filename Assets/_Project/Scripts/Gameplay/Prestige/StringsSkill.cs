using System.Collections.Generic;
using GranVia.Crowd;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Mover los hilos (<see cref="PrestigeSkill.Strings"/>): el báculo engancha a varios con hilos de tinta y los levanta. Mientras se
    /// mantiene el clic dan vueltas donde se mira, como una maza, y matan a los que tocan. Al soltar, o al acabarse el tiempo, salen
    /// lanzados y revientan donde caen. Lo mueve <see cref="Lab.PlagueChain"/>.
    /// </summary>
    internal sealed class StringsSkill
    {
        private const float GrabReach = 6f;
        private const float Nearest = 5.5f;
        private const float Farthest = 12f;
        private const float Stiffness = 95f;
        private const float Damping = 11f;
        private const float MaxSpeed = 32f;
        private const float Touch = 1.4f;
        private const float ThrowSpeed = 21f;
        private const float Gravity = 13f;
        private const float MaxFlight = 1.4f;
        private const int KillsPerFrame = 6;
        private const int ThreadPoints = 14;

        private sealed class Puppet
        {
            public CrowdDouble Double;
            public LineRenderer Thread;
            public SmokeTrail Trail;
            public Vector3 Feet;
            public Vector3 Speed;
            public float Scale;
            public float Facing;
            public float Seed;
            public float Wait; // Lo que le falta para salir lanzado.
            public float Flight = -1f; // Desde cuándo vuela; -1, aún colgado.
        }

        private readonly CrowdDouble.Cast _cast = new CrowdDouble.Cast("Marioneta", new Vector4(0.85f, 0.7f, 1.35f, 1f), new Vector4(0.06f, 0.02f, 0.2f, 0f));
        private readonly List<Puppet> _held = new List<Puppet>();
        private readonly List<Puppet> _thrown = new List<Puppet>();
        private readonly List<CrowdCommands.NearAgent> _near = new List<CrowdCommands.NearAgent>();
        private float _until;
        private float _ready;
        private float _far;
        private float _turn;
        private float _nextThud;
        private int _hits; // De esta tanda.
        private int _best;
        private int _spark;

        public string Status => _held.Count > 0 ? $"Marionetas: {_held.Count} · {Mathf.Max(0f, _until - Time.time):0.0} s · golpeados {_hits}" : $"Mantén el clic sobre un grupo · récord: {_best}";

        public bool Holding => _held.Count > 0;

        /// <summary>De una marioneta a otra, por turnos: de dónde sale el siguiente rayo. Nulo si no hay ninguna colgada.</summary>
        public System.Func<Vector3> NextHead()
        {
            if (!Holding)
            {
                return null;
            }

            Transform body = _held[_spark++ % _held.Count].Double.Body;
            Vector3 last = body.position;
            return () => body != null ? last = body.TransformPoint(Vector3.up * 1.4f) : last; // Puede reventar con el rayo aún encendido.
        }

        public void Drop()
        {
            _held.ForEach(End);
            _held.Clear();
            _thrown.ForEach(End);
            _thrown.Clear();
            (_ready, _hits, _best) = (0f, 0, 0);
        }

        /// <summary>Engancha a los que haya donde se apunta. Falso si no hay nadie o aún no toca.</summary>
        public bool Grab(Arsenal arsenal, Vector3 at)
        {
            if (Holding || Time.time < _ready || !_cast.Ready())
            {
                return false;
            }

            int most = Mathf.RoundToInt(Prestige.Values.StringsMax) + arsenal.MagicPower;
            CrowdCommands.CollectNearestAgents(at, GrabReach, _near);
            foreach (CrowdCommands.NearAgent near in _near)
            {
                if (_held.Count >= most)
                {
                    break;
                }

                CrowdDouble.Person person = _cast.Of(near.Agent);
                Vector3 facing = CrowdCommands.GetAgentForward(near.Agent);
                if (!CrowdCommands.Swallow(near.Agent))
                {
                    continue;
                }

                var puppet = new Puppet
                {
                    Double = _cast.Build(person),
                    Thread = NewThread(),
                    Feet = near.Position,
                    Speed = Vector3.up * 6f,
                    Scale = person.Scale,
                    Facing = Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg,
                    Seed = Random.value,
                };
                puppet.Double.Body.position = puppet.Feet;
                puppet.Trail = PrestigeFx.AddTrail(puppet.Double.Body, 0.2f, 0.3f, 0.8f);
                Lab.LabBolt.Hit(puppet.Feet + Vector3.up * 1.7f, 0.6f);
                _held.Add(puppet);
            }

            if (_held.Count == 0)
            {
                return false;
            }

            _hits = 0;
            _until = Time.time + Prestige.Values.StringsTime;
            _far = Mathf.Clamp(Vector3.ProjectOnPlane(at - arsenal.Player.transform.position, Vector3.up).magnitude, Nearest, Farthest);
            InkFx.Instance.Enso(at, 0.6f, 3f, 0.3f, InkFx.ShadowViolet, 0.2f, 0.1f, 0.35f);
            CrowdCommands.Scare(at, 10f);
            return true;
        }

        /// <summary>Se suelta el clic: salen lanzados hacia donde se mira, uno detrás de otro.</summary>
        public void Release(Arsenal arsenal)
        {
            if (!Holding)
            {
                return;
            }

            _best = Mathf.Max(_best, _hits);
            _ready = Time.time + 0.7f * arsenal.MagicWait;
            Vector3 look = arsenal.View.Eye.forward;
            look = new Vector3(look.x, Mathf.Clamp(look.y, -0.15f, 0.5f), look.z).normalized;
            for (int i = 0; i < _held.Count; i++)
            {
                Puppet puppet = _held[i];
                Vector3 aside = Vector3.Cross(Vector3.up, look) * (((i + 0.5f) / _held.Count - 0.5f) * 11f);
                puppet.Speed = look * (ThrowSpeed * Random.Range(0.8f, 1.15f)) + aside + Vector3.up * Random.Range(3f, 5.5f);
                puppet.Wait = i * 0.045f;
                Object.Destroy(puppet.Thread.gameObject); // Se cortan los hilos.
                puppet.Thread = null;
                PrestigeFx.Wisps(puppet.Feet + Vector3.up * 2f, 2, 0.2f, Vector3.up, 0.35f, 0.6f, 0.5f);
                _thrown.Add(puppet);
            }

            _held.Clear();
            arsenal.Sounds.ScytheThrow();
            arsenal.Player.AddShake(0.25f);
            Rumble.Pulse(0.5f, 0.4f, 0.15f);
        }

        public void Tick(Arsenal arsenal)
        {
            int kills = 0;
            if (Holding)
            {
                if (Time.time >= _until || arsenal.Current != WeaponId.Lab)
                {
                    Release(arsenal);
                }
                else
                {
                    Swing(arsenal, ref kills);
                }
            }

            bool burst = false;
            for (int i = _thrown.Count - 1; i >= 0; i--)
            {
                if (!Fly(arsenal, _thrown[i], ref kills, ref burst))
                {
                    End(_thrown[i]);
                    _thrown.RemoveAt(i);
                }
            }
        }

        private void Swing(Arsenal arsenal, ref int kills)
        {
            float time = Mathf.Min(Time.deltaTime, 1f / 30f);
            Transform eye = arsenal.View.Eye;
            Vector3 feet = arsenal.Player.transform.position;
            Vector3 look = Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized;
            float far = Mathf.Min(_far, Mathf.Max(3f, Prestige.SolidDistance(feet + Vector3.up * 1.8f, look, _far + 1.5f, out _) - 1.5f));
            Vector3 center = feet + look * far + Vector3.up * (0.95f + Mathf.Clamp(eye.forward.y * far * 0.6f, 0f, 3f));
            _turn += Prestige.Values.StringsSpin * time;
            arsenal.View.Plague.Pulse(0.55f);
            float reach = Prestige.Values.StringsRadius;
            for (int i = 0; i < _held.Count; i++)
            {
                Puppet puppet = _held[i];
                // Dos corros, uno dentro del otro.
                float radius = reach * (_held.Count > 3 && i % 3 == 0 ? 0.45f : 1f);
                Vector3 slot = center + Quaternion.Euler(0f, _turn + i * 360f / _held.Count, 0f) * Vector3.forward * radius + Vector3.up * (0.25f * Mathf.Sin(Time.time * 5f + puppet.Seed * 6f));
                puppet.Speed += ((slot - puppet.Feet) * Stiffness - puppet.Speed * Damping) * time;
                puppet.Speed = Vector3.ClampMagnitude(puppet.Speed, MaxSpeed);
                puppet.Feet += puppet.Speed * time;
                puppet.Feet.y = Mathf.Max(puppet.Feet.y, feet.y + 0.05f);
                Pose(puppet);
                Draw(arsenal, puppet);
                Hit(arsenal, puppet, ref kills);
            }
        }

        private bool Fly(Arsenal arsenal, Puppet puppet, ref int kills, ref bool burst)
        {
            float time = Mathf.Min(Time.deltaTime, 1f / 30f);
            puppet.Wait -= time;
            if (puppet.Wait > 0f)
            {
                return true;
            }

            puppet.Flight = Mathf.Max(0f, puppet.Flight) + time;
            puppet.Speed += Vector3.down * (Gravity * time);
            Vector3 step = puppet.Speed * time;
            Prestige.SolidDistance(puppet.Feet + Vector3.up * 0.8f, step.normalized, step.magnitude + 0.5f, out RaycastHit wall);
            bool landed = wall.collider != null;
            if (!landed && puppet.Speed.y < 0f)
            {
                Prestige.SolidDistance(puppet.Feet + Vector3.up * 0.8f, Vector3.down, 0.85f - step.y, out RaycastHit floor);
                landed = floor.collider != null;
            }

            if (landed || puppet.Flight > MaxFlight)
            {
                if (burst)
                {
                    return true; // Uno por fotograma.
                }

                burst = true;
                float radius = Prestige.Values.StringsBlast + 0.25f * arsenal.MagicPower;
                Vector3 at = puppet.Feet + Vector3.up * 0.4f;
                arsenal.Blast(at, radius, 9f, loudness: 0.35f);
                InkFx.Instance.Splash(at + Vector3.up, Vector3.up, 12, new Vector2(3f, 8f), new Vector2(0.05f, 0.13f), InkFx.Ink, 0.9f);
                InkFx.Instance.Smoke(at + Vector3.up * 1.6f, 2, 0.5f, new Vector2(0.6f, 1.1f), new Vector2(0.4f, 0.7f), Vector3.up * 1.4f, InkFx.Hex(0x6A54B0));
                PrestigeFx.Wisps(at + Vector3.up * 1.6f, 5, 0.6f, Vector3.up * 1.2f, 0.45f, 0.8f, 0.5f);
                return false;
            }

            puppet.Feet += step;
            Pose(puppet);
            Hit(arsenal, puppet, ref kills);
            return true;
        }

        /// <summary>Se lleva por delante a los que toca.</summary>
        private void Hit(Arsenal arsenal, Puppet puppet, ref int kills)
        {
            if (kills >= KillsPerFrame || puppet.Speed.sqrMagnitude < 16f)
            {
                return;
            }

            CrowdCommands.CollectNearestAgents(puppet.Feet + Vector3.down * Mathf.Min(1f, Mathf.Max(0f, puppet.Feet.y - arsenal.Player.transform.position.y)), Touch, _near);
            foreach (CrowdCommands.NearAgent near in _near)
            {
                Vector3 chest = (Vector3)near.Position + Vector3.up * 1.2f;
                Vector3 push = Vector3.ClampMagnitude(puppet.Speed, 14f) * 0.55f + Vector3.up * 2.5f;
                if (!CrowdCommands.KillWithImpact(near.Agent, chest, push, massive: true, infects: true))
                {
                    continue;
                }

                _hits++;
                BloodStains.Instance?.Spray(chest, push.normalized, 0.9f);
                InkFx.Instance.Splash(chest, push.normalized, 3, new Vector2(2f, 6f), new Vector2(0.04f, 0.09f), InkFx.Ink, 0.8f);
                if (Time.time >= _nextThud)
                {
                    _nextThud = Time.time + 0.05f;
                    arsenal.Sounds.BodyImpact(Vector3.Distance(arsenal.View.Eye.position, chest));
                    Rumble.Pulse(0.25f, 0.3f, 0.06f);
                }

                if (++kills >= KillsPerFrame)
                {
                    return;
                }
            }
        }

        /// <summary>Cuelga de la coronilla: las piernas se quedan atrás y patalean.</summary>
        private static void Pose(Puppet puppet)
        {
            puppet.Facing += 150f * Time.deltaTime * (puppet.Seed - 0.5f);
            Vector3 up = (Vector3.up * 11f + Vector3.ProjectOnPlane(puppet.Speed, Vector3.up) * 0.75f).normalized;
            Quaternion rotation = Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(0f, puppet.Facing, 0f);
            if (puppet.Flight > 0f)
            {
                rotation = Quaternion.AngleAxis(puppet.Flight * 620f, Vector3.Cross(Vector3.up, puppet.Speed).normalized) * rotation; // Da volteretas.
            }

            puppet.Double.Pose(puppet.Feet, rotation, puppet.Scale, Mathf.Repeat(Time.time * 2.6f + puppet.Seed, 1f));
        }

        /// <summary>El hilo: del cristal, por encima de las cabezas, a la coronilla.</summary>
        private static void Draw(Arsenal arsenal, Puppet puppet)
        {
            Vector3 from = arsenal.View.Plague.Muzzle;
            Vector3 to = puppet.Double.Body.TransformPoint(Vector3.up * 1.72f);
            float arch = 0.5f + 0.09f * Vector3.Distance(from, to);
            for (int i = 0; i < ThreadPoints; i++)
            {
                float t = i / (ThreadPoints - 1f);
                float shake = 0.05f * Mathf.Sin(Time.time * 26f + t * 14f + puppet.Seed * 9f) * Mathf.Sin(t * Mathf.PI);
                puppet.Thread.SetPosition(i, Vector3.Lerp(from, to, t) + Vector3.up * (arch * Mathf.Sin(t * Mathf.PI * 0.94f) + shake));
            }
        }

        private static LineRenderer NewThread()
        {
            var line = new GameObject("Hilo de marioneta").AddComponent<LineRenderer>();
            line.sharedMaterial = InkFx.Instance.StrokeMaterial;
            line.positionCount = ThreadPoints;
            line.widthCurve = new AnimationCurve(new Keyframe(0f, 0.12f), new Keyframe(0.35f, 0.7f), new Keyframe(1f, 1f)); // Fino en la mano: de cerca taparía.
            line.widthMultiplier = 0.06f;
            line.numCornerVertices = 1;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            var block = new MaterialPropertyBlock();
            block.SetColor("_EdgeColor", InkFx.ShadowViolet);
            block.SetColor("_Tint", InkFx.Hex(0x6B3FE0));
            line.SetPropertyBlock(block);
            return line;
        }

        private static void End(Puppet puppet)
        {
            puppet.Trail?.Release();
            if (puppet.Thread != null)
            {
                Object.Destroy(puppet.Thread.gameObject);
            }

            puppet.Double.Remove();
        }
    }
}
