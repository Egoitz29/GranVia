using System.Collections.Generic;
using GranVia.Crowd;
using Unity.Entities;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Siete puñales (<see cref="PrestigeSkill.Daggers"/>): cada puñalada lanza un abanico de siete que atraviesa a la gente y se queda
    /// clavado al final. Al soltar el clic, o tras varias tandas, vuelven todos a la mano y matan también por el camino.
    /// </summary>
    internal sealed class DaggerSkill
    {
        private const float OutSpeed = 38f;
        private const float BackSpeed = 44f;
        private const float HitRadius = 0.6f; // Lo que toca a cada lado, con el cuerpo incluido.
        private const float Impact = 5f;
        private const float HandHeight = 1.3f;
        private const float NailedHeight = 0.14f;
        private const float Size = 2.4f; // Más grandes que el de la mano: lejos no se verían.
        private const int KillsPerFrame = 24;
        private const float SpinSpeed = 1500f; // Grados por segundo, a la vuelta.

        private enum Stage
        {
            Out,
            Nailed,
            Back,
        }

        private sealed class Dagger
        {
            public Transform Body;
            public SmokeTrail Trail;
            public float Spin;
            public float NextWisp;
            public bool OnGround;
            public Stage Stage;
            public Vector3 From;
            public Vector3 To;
            public Vector3 Position;
            public float Gone; // Metros recorridos.
            public float Length;
            public float Wait; // La vuelta no arranca toda a la vez.
            public int Kills;
        }

        private readonly List<Dagger> _daggers = new List<Dagger>();
        private readonly Stack<Dagger> _spare = new Stack<Dagger>();
        private readonly List<CrowdCommands.NearAgent> _near = new List<CrowdCommands.NearAgent>();
        private readonly HashSet<Entity> _hit = new HashSet<Entity>();
        private int _volleys;
        private int _nailedNow;

        public string Status => Returning ? "Vuelven a la mano" : _daggers.Count > 0 ? $"Puñales fuera: {_daggers.Count} · suelta para que vuelvan" : "Listos";

        /// <summary>Volviendo: hasta que llegan no se lanzan más.</summary>
        public bool Returning { get; private set; }

        public bool Full => _volleys >= Mathf.RoundToInt(Prestige.Values.DaggerVolleys);

        public void Drop()
        {
            foreach (Dagger dagger in _daggers)
            {
                if (dagger.Body != null)
                {
                    Object.Destroy(dagger.Body.gameObject);
                }
            }

            foreach (Dagger dagger in _spare)
            {
                if (dagger.Body != null)
                {
                    Object.Destroy(dagger.Body.gameObject);
                }
            }

            _daggers.Clear();
            _spare.Clear();
            _volleys = 0;
            Returning = false;
        }

        public void Throw(Arsenal arsenal)
        {
            Transform eye = arsenal.View.Eye;
            Vector3 feet = arsenal.Player.transform.position;
            Vector3 forward = Vector3.ProjectOnPlane(eye.forward, Vector3.up);
            forward = forward.sqrMagnitude > 1e-4f ? forward.normalized : arsenal.Player.transform.forward;
            Vector3 hand = feet + Vector3.up * HandHeight;
            int count = Mathf.Max(1, Mathf.RoundToInt(Prestige.Values.DaggerCount));
            float range = Prestige.Values.DaggerRange + arsenal.MeleeReach * 2f;
            for (int i = 0; i < count; i++)
            {
                float share = count > 1 ? i / (count - 1f) - 0.5f : 0f;
                Vector3 direction = Quaternion.AngleAxis(share * Prestige.Values.DaggerSpread, Vector3.up) * forward;
                float length = range * Random.Range(0.9f, 1.05f);
                float solid = Prestige.SolidDistance(hand, direction, length, out _);
                bool wall = solid < length;
                Vector3 to = hand + direction * Mathf.Max(0.2f, wall ? solid - 0.08f : length);
                if (!wall)
                {
                    // Sin pared, cae hasta clavarse en el suelo.
                    to.y = Physics.Raycast(to, Vector3.down, out RaycastHit ground, 6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                        ? ground.point.y + NailedHeight
                        : feet.y + NailedHeight;
                }

                Dagger dagger = _spare.Count > 0 ? _spare.Pop() : Build(arsenal);
                dagger.Stage = Stage.Out;
                dagger.From = hand + direction * 0.35f;
                dagger.To = to;
                dagger.Position = dagger.From;
                dagger.Length = Mathf.Max(0.1f, Vector3.Distance(dagger.From, to));
                dagger.Gone = 0f;
                dagger.Kills = 0;
                dagger.OnGround = !wall;
                dagger.Spin = 0f;
                dagger.Body.SetPositionAndRotation(dagger.From, Quaternion.LookRotation(to - dagger.From));
                dagger.Body.gameObject.SetActive(true);
                dagger.Trail.Clear();
                dagger.Trail.Emitting = true;
                _daggers.Add(dagger);
            }

            _volleys++;
            PrestigeFx.Wisps(hand + forward * 1.3f, 5, 0.5f, forward * 2.5f, 0.22f, 0.45f, 0.35f);
            arsenal.Sounds.ScytheThrow();
            CrowdCommands.Scare(feet, 9f);
        }

        /// <summary>Los llama a todos. Los que aún van de ida terminan antes el viaje.</summary>
        public void Recall(Arsenal arsenal)
        {
            if (Returning || _daggers.Count == 0)
            {
                return;
            }

            Returning = true;
            foreach (Dagger dagger in _daggers)
            {
                dagger.Wait = Random.Range(0f, 0.16f);
                dagger.NextWisp = 0f;
            }

            arsenal.Sounds.KnifeToss();
        }

        public void Tick(Arsenal arsenal)
        {
            if (_daggers.Count == 0)
            {
                Returning = false;
                _volleys = 0;
                return;
            }

            if (!Returning && arsenal.Current != WeaponId.Knife)
            {
                Recall(arsenal); // Se guarda el cuchillo: que no se queden por ahí.
            }

            Vector3 feet = arsenal.Player.transform.position;
            Vector3 hand = feet + Vector3.up * HandHeight;
            float farthest = 0f;
            bool moving = false;
            _nailedNow = 0;
            foreach (Dagger dagger in _daggers)
            {
                if (dagger.Stage == Stage.Nailed && Time.time >= dagger.NextWisp)
                {
                    dagger.NextWisp = Time.time + Random.Range(0.16f, 0.32f);
                    PrestigeFx.Wisps(dagger.Position + Vector3.up * 0.2f, 1, 0.05f, Vector3.up * 0.7f, 0.15f, 0.8f, 0.4f);
                }

                if (dagger.Stage != Stage.Nailed || Returning)
                {
                    moving = true;
                    farthest = Mathf.Max(farthest, Vector3.Distance(dagger.Position, feet));
                }
            }

            if (!moving)
            {
                return;
            }

            // Una sola búsqueda por fotograma para todos los puñales.
            CrowdCommands.CollectNearestAgents(feet, farthest + 3f, _near);
            _hit.Clear();
            for (int i = _daggers.Count - 1; i >= 0; i--)
            {
                Dagger dagger = _daggers[i];
                switch (dagger.Stage)
                {
                    case Stage.Out:
                    {
                        dagger.Gone += OutSpeed * Time.deltaTime;
                        float along = Mathf.Clamp01(dagger.Gone / dagger.Length);
                        Vector3 next = Vector3.Lerp(dagger.From, dagger.To, along);
                        next.y = Mathf.Lerp(dagger.From.y, dagger.To.y, along * along * along); // Recto y, al final, cae.
                        Advance(dagger, next);
                        if (along >= 1f)
                        {
                            dagger.Stage = Stage.Nailed;
                            dagger.Trail.Emitting = false;
                            Nail(arsenal, dagger);
                        }

                        break;
                    }

                    case Stage.Nailed when Returning:
                        dagger.Wait -= Time.deltaTime;
                        if (dagger.Wait <= 0f)
                        {
                            dagger.Stage = Stage.Back;
                            dagger.Kills = 0;
                            dagger.Trail.Clear();
                            dagger.Trail.Emitting = true;
                            InkFx.Instance.Splash(dagger.Position, Vector3.up, 4, new Vector2(1.5f, 3.5f), new Vector2(0.03f, 0.07f), InkFx.Ink, 0.6f);
                            PrestigeFx.Wisps(dagger.Position, 3, 0.15f, Vector3.up * 0.8f, 0.2f, 0.6f, 0.4f);
                        }

                        break;

                    case Stage.Back:
                    {
                        dagger.Spin += SpinSpeed * Time.deltaTime; // Arrancado del suelo, vuelve dando vueltas.
                        Advance(dagger, Vector3.MoveTowards(dagger.Position, hand, BackSpeed * Time.deltaTime));
                        if (Vector3.Distance(dagger.Position, hand) < 0.7f)
                        {
                            dagger.Body.gameObject.SetActive(false);
                            _daggers.RemoveAt(i);
                            _spare.Push(dagger);
                            if (_daggers.Count == 0)
                            {
                                arsenal.Sounds.KnifeCatch();
                                Rumble.Pulse(0.3f, 0.5f, 0.1f);
                            }
                        }

                        break;
                    }
                }
            }

            if (_hit.Count > 0)
            {
                arsenal.Sounds.KnifeStab(true);
                arsenal.View.Knife.BloodLevel++;
            }
        }

        /// <summary>Se clava: la tinta salta, se abre una onda en el suelo y queda humeando.</summary>
        private void Nail(Arsenal arsenal, Dagger dagger)
        {
            Vector3 back = -(dagger.To - dagger.From).normalized;
            InkFx.Instance.Splash(dagger.Position, (Vector3.up + back * 0.5f).normalized, 6, new Vector2(1.2f, 3.6f), new Vector2(0.03f, 0.075f), InkFx.Ink, 0.7f);
            PrestigeFx.Wisps(dagger.Position, 3, 0.12f, Vector3.up * 0.5f, 0.2f, 0.7f, 0.4f);
            if (dagger.OnGround)
            {
                InkFx.Instance.Footstep(dagger.Position + Vector3.down * NailedHeight, InkFx.ShadowViolet, 0.7f);
            }

            if (_nailedNow++ == 0)
            {
                arsenal.Sounds.KnifeClink();
            }
        }

        /// <summary>Lo mueve y mata a los que cruza en ese tramo, hasta agotar los que puede atravesar.</summary>
        private void Advance(Dagger dagger, Vector3 next)
        {
            Vector3 from = dagger.Position;
            Vector3 step = next - from;
            dagger.Position = next;
            if (step.sqrMagnitude > 1e-6f)
            {
                dagger.Body.SetPositionAndRotation(next, Quaternion.LookRotation(step) * Quaternion.Euler(dagger.Spin, 0f, 0f));
            }

            int most = Mathf.RoundToInt(Prestige.Values.DaggerPierce);
            var flat = new Vector2(step.x, step.z);
            float lengthSq = Mathf.Max(flat.sqrMagnitude, 1e-6f);
            foreach (CrowdCommands.NearAgent near in _near)
            {
                if (dagger.Kills >= most || _hit.Count >= KillsPerFrame)
                {
                    return;
                }

                var to = new Vector2(near.Position.x - from.x, near.Position.z - from.z);
                float t = Mathf.Clamp01(Vector2.Dot(to, flat) / lengthSq);
                float height = from.y + step.y * t - near.Position.y;
                if ((to - flat * t).sqrMagnitude > HitRadius * HitRadius || height < -0.2f || height > 1.9f || _hit.Contains(near.Agent))
                {
                    continue;
                }

                _hit.Add(near.Agent);
                Vector3 direction = step.normalized;
                Vector3 wound = (Vector3)near.Position + Vector3.up * Mathf.Clamp(height, 0.5f, 1.5f);
                if (CrowdCommands.KillWithImpact(near.Agent, wound, (direction + Vector3.up * 0.15f) * Impact, massive: true))
                {
                    dagger.Kills++;
                    BloodStains.Instance?.Spray(wound, direction, 0.8f);
                }
            }
        }

        private static Dagger Build(Arsenal arsenal)
        {
            GameObject body = arsenal.View.Knife.CloneForThrow(Size);
            return new Dagger { Body = body.transform, Trail = PrestigeFx.AddTrail(body.transform, 0.2f, 0.34f) };
        }
    }
}
