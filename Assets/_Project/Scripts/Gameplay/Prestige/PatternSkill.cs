using System.Collections.Generic;
using GranVia.Crowd;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Cortados por el mismo patrón (<see cref="PrestigeSkill.Pattern"/>): con el cuchillo, quien muere se lleva a los de alrededor que
    /// visten la misma prenda: tres agujas de hueso salen de él y los van cosiendo. Antes de apuñalar, una puntada marca
    /// a los que caerían: lo que se decide es a quién.
    /// </summary>
    internal sealed class PatternSkill
    {
        private const float LookEvery = 0.2f;
        private const int Needles = 3;
        private const float FirstRadius = 9f;

        private readonly List<CrowdCommands.NearAgent> _near = new List<CrowdCommands.NearAgent>();
        private readonly List<Entity> _marked = new List<Entity>(); // El primero, el que se apuñalaría.
        private readonly InkMarks _marks = new InkMarks();
        private CrowdLookBook _looks;
        private float _nextLook;
        private string _garment = string.Empty;

        public string Status => _marked.Count == 0 ? "Acércate a alguien" : $"{_garment}: caerían {_marked.Count}";

        public void Drop()
        {
            _marked.Clear();
            _marks.Drop();
        }

        public void Tick(Arsenal arsenal)
        {
            if (!Prestige.Has(PrestigeSkill.Pattern) || arsenal.Current != WeaponId.Knife)
            {
                _marked.Clear();
                _marks.Show(_marked, true);
                _marks.Tick();
                return;
            }

            _marks.Tick();
            if (Time.time < _nextLook)
            {
                return;
            }

            _nextLook = Time.time + LookEvery;
            _marked.Clear();
            if (arsenal.Knife.TryFindVictim(out Entity victim, out float3 position)) // Solo a quien la hoja alcanza: lo marcado es lo que cae.
            {
                _marked.Add(victim);
                Collect(victim, position, _marked);
            }

            _marks.Show(_marked, true);
        }

        /// <summary>Acaba de caer este: sus parecidos, detrás.</summary>
        public void Cut(Entity victim, Vector3 feet)
        {
            var same = new List<Entity>();
            Collect(victim, feet, same);
            Vector3 chest = feet + Vector3.up * 1.3f;
            PrestigeFx.Wisps(chest, 6, 0.25f, Vector3.up * 0.6f, 0.28f, 0.7f, 0.45f);
            for (int i = 0; i < Needles; i++)
            {
                List<Entity> route = Route(same, feet, i);
                if (route.Count > 0)
                {
                    PatternNeedle.Sew(chest, route, i * 0.05f);
                }
            }

            _nextLook = 0f;
        }

        /// <summary>Lo que cose cada aguja: los de su lado, yendo siempre al más cercano al anterior.</summary>
        private static List<Entity> Route(List<Entity> victims, Vector3 center, int needle)
        {
            var left = new List<(Entity agent, Vector3 at)>();
            foreach (Entity agent in victims)
            {
                if (CrowdCommands.TryGetLivingAgentPosition(agent, out float3 feet))
                {
                    float angle = Mathf.Repeat(Mathf.Atan2(feet.x - center.x, feet.z - center.z) / (2f * Mathf.PI), 1f);
                    if ((int)(angle * Needles) % Needles == needle)
                    {
                        left.Add((agent, feet));
                    }
                }
            }

            var route = new List<Entity>();
            Vector3 last = center;
            while (left.Count > 0)
            {
                int best = 0;
                for (int i = 1; i < left.Count; i++)
                {
                    if ((left[i].at - last).sqrMagnitude < (left[best].at - last).sqrMagnitude)
                    {
                        best = i;
                    }
                }

                last = left[best].at;
                route.Add(left[best].agent);
                left.RemoveAt(best);
            }

            return route;
        }

        /// <summary>Los más cercanos a él con su misma prenda, sin contarlo.</summary>
        private void Collect(Entity victim, Vector3 feet, List<Entity> found)
        {
            if (_looks == null)
            {
                _looks = Object.FindAnyObjectByType<CrowdSimulationBootstrap>()?.Looks;
                if (_looks == null)
                {
                    return;
                }
            }

            EntityManager entities = World.DefaultGameObjectInjectionWorld.EntityManager;
            if (!entities.Exists(victim) || !entities.HasComponent<AgentSilhouette>(victim))
            {
                return;
            }

            string garment = _looks.GarmentOf(entities.GetComponentData<AgentSilhouette>(victim).Index);
            _garment = garment == "VestidoRayas" ? "Vestido de rayas" : garment;
            if (garment.Length == 0)
            {
                return;
            }

            int already = found.Count;
            int most = already + Mathf.RoundToInt(Prestige.Values.PatternMax);

            // Primero cerca y, si no salen bastantes, más lejos: en lo más lleno hay miles a 25 m y ordenarlos a todos da un tirón.
            float widest = Prestige.Values.PatternRadius;
            for (float radius = Mathf.Min(FirstRadius, widest); ; radius = Mathf.Min(radius * 1.6f, widest))
            {
                found.RemoveRange(already, found.Count - already);
                Pick(entities, victim, garment, feet, radius, most, found);
                if (found.Count >= most || radius >= widest)
                {
                    return;
                }
            }
        }

        private void Pick(EntityManager entities, Entity victim, string garment, Vector3 feet, float radius, int most, List<Entity> found)
        {
            CrowdCommands.CollectNearestAgents(feet, radius, _near);
            foreach (CrowdCommands.NearAgent near in _near)
            {
                if (found.Count >= most)
                {
                    break;
                }

                if (near.Agent != victim && _looks.GarmentOf(entities.GetComponentData<AgentSilhouette>(near.Agent).Index) == garment)
                {
                    found.Add(near.Agent);
                }
            }
        }

        /// <summary>Le cose y cae: la misma puñalada, de arriba abajo, sin nadie que la dé.</summary>
        internal static bool Fall(Entity agent, Vector3 feet, Vector3 along)
        {
            Vector3 wound = feet + Vector3.up * 1.3f;
            Vector3 away = Vector3.ProjectOnPlane(along, Vector3.up).normalized;
            if (!CrowdCommands.KillWithImpact(agent, wound, (away * 0.9f + Vector3.down * 0.5f) * 3.4f, massive: true))
            {
                return false;
            }

            BloodStains.Instance?.Spray(wound, away, 0.9f);
            InkFx.Instance.Splash(wound, away + Vector3.up * 0.5f, 5, new Vector2(1.8f, 4.5f), new Vector2(0.03f, 0.07f), InkFx.Ink, 0.7f);
            PrestigeFx.Wisps(wound, 3, 0.18f, away * 1.2f, 0.22f, 0.6f, 0.4f);
            WeaponSounds.Current?.KnifeStab(false);
            return true;
        }
    }

    /// <summary>Una aguja de hueso que va cosiendo a la gente, uno detrás de otro; el hilo de humo queda uniendo los cuerpos y se deshace.</summary>
    internal sealed class PatternNeedle : MonoBehaviour
    {
        private const float Speed = 30f;
        private const float ThreadTime = 1.1f;
        private const float Chest = 1.3f;

        private static readonly Stack<PatternNeedle> Spare = new Stack<PatternNeedle>();

        private readonly Queue<Entity> _victims = new Queue<Entity>();
        private SmokeTrail _thread;
        private GameObject _body;
        private Vector3 _from;
        private Vector3 _to; // El pecho del siguiente, que anda.
        private float _hop; // 0..1 del salto.
        private float _hopTime;
        private float _bend;
        private float _wait;
        private float _done = -1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Forget() => Spare.Clear();

        public static void Sew(Vector3 from, List<Entity> victims, float wait)
        {
            PatternNeedle needle = null;
            while (Spare.Count > 0 && needle == null)
            {
                needle = Spare.Pop();
            }

            if (needle == null)
            {
                needle = new GameObject("Aguja").AddComponent<PatternNeedle>();
                needle._body = new GameObject("Hueso");
                needle._body.transform.SetParent(needle.transform, false);
                needle._body.AddComponent<MeshFilter>().sharedMesh = PrestigeFx.Needle;
                needle._body.AddComponent<MeshRenderer>().sharedMaterial = PrestigeFx.Bone;
                needle._thread = PrestigeFx.AddTrail(needle.transform, 0.12f, ThreadTime);
            }

            needle._victims.Clear();
            foreach (Entity victim in victims)
            {
                needle._victims.Enqueue(victim);
            }

            needle.transform.position = needle._from = from;
            needle.gameObject.SetActive(true);
            needle._body.SetActive(true);
            needle._thread.Clear();
            needle._thread.Emitting = true;
            needle._wait = wait;
            needle._done = -1f;
            needle.Next();
        }

        private void Next()
        {
            _hop = 0f;
            while (_victims.Count > 0)
            {
                if (CrowdCommands.TryGetLivingAgentPosition(_victims.Peek(), out float3 feet))
                {
                    _to = (Vector3)feet + Vector3.up * Chest;
                    _hopTime = Mathf.Max(0.05f, Vector3.Distance(_from, _to) / Speed);
                    _bend = UnityEngine.Random.Range(-0.5f, 0.5f);
                    return;
                }

                _victims.Dequeue();
            }

            _done = 0f;
            _body.SetActive(false);
            _thread.Emitting = false;
            PrestigeFx.Wisps(transform.position, 5, 0.15f, Vector3.up, 0.24f, 0.7f, 0.45f);
        }

        private void Update()
        {
            if (_done >= 0f)
            {
                _done += Time.deltaTime;
                if (_done > ThreadTime)
                {
                    gameObject.SetActive(false);
                    Spare.Push(this);
                }

                return;
            }

            if (_wait > 0f)
            {
                _wait -= Time.deltaTime;
                return;
            }

            if (CrowdCommands.TryGetLivingAgentPosition(_victims.Peek(), out float3 feet))
            {
                _to = (Vector3)feet + Vector3.up * Chest;
            }

            _hop = Mathf.Min(1f, _hop + Time.deltaTime / _hopTime);
            Vector3 span = _to - _from;
            Vector3 side = Vector3.Cross(Vector3.up, span).normalized;

            // Sale por encima de las cabezas y cae a clavarse: como una puntada.
            float arch = 0.55f + span.magnitude * 0.13f;
            Vector3 at = _from + span * _hop + (Vector3.up * arch + side * (_bend * arch)) * Mathf.Sin(_hop * Mathf.PI);
            Vector3 step = at - transform.position;
            transform.SetPositionAndRotation(at, step.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(step) : transform.rotation);
            if (_hop < 1f)
            {
                return;
            }

            Entity victim = _victims.Dequeue();
            if (CrowdCommands.TryGetLivingAgentPosition(victim, out feet))
            {
                PatternSkill.Fall(victim, feet, span);
            }

            _from = _to;
            Next();
        }
    }
}
