using System.Collections.Generic;
using GranVia.Crowd;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace GranVia.Gameplay
{
    /// <summary>
    /// De tal palo, tal astilla (<see cref="PrestigeSkill.Splinter"/>): a quien corta la motosierra le saltan astillas de hueso hacia
    /// delante. Cada una mata al primero que toca, y a ese también le saltan, hasta donde llega la cadena.
    /// </summary>
    internal sealed class SplinterSkill
    {
        private const float Speed = 24f; // m/s
        private const float HitRadius = 0.55f; // Lo que toca a cada lado, con el cuerpo incluido.
        private const float FirstSpread = 38f; // Grados a cada lado.
        private const float ChildSpread = 55f;
        private const float Impact = 4.5f;
        private const float Size = 2.3f;
        private const int MaxFlying = 70;
        private const int KillsPerFrame = 10;

        private sealed class Splinter
        {
            public Transform Body;
            public SmokeTrail Trail;
            public Vector3 Position;
            public Vector3 Direction;
            public float Left; // Metros que le quedan.
            public float Spin;
            public int Generation;
            public Entity From; // De quién sale: a ese ya no lo mata.
            public bool Wall;
            public float Fading; // Parada: lo que tarda en deshacerse la estela.
        }

        private readonly List<Splinter> _flying = new List<Splinter>();
        private readonly List<Splinter> _fading = new List<Splinter>();
        private readonly Stack<Splinter> _spare = new Stack<Splinter>();
        private readonly List<CrowdCommands.NearAgent> _near = new List<CrowdCommands.NearAgent>();
        private readonly HashSet<Entity> _hit = new HashSet<Entity>();
        private float _nextSound;
        private int _chain; // Los que han caído por astillas sin que se quede el aire vacío.
        private int _best;

        public string Status => _flying.Count > 0 ? $"Astillas: {_flying.Count} · cadena de {_chain}" : _best > 0 ? $"La cadena más larga: {_best}" : "Corta a alguien con gente detrás";

        private static int Generations => Mathf.Max(1, Mathf.RoundToInt(Prestige.Values.SplinterChain));

        public void Drop()
        {
            foreach (List<Splinter> list in new[] { _flying, _fading })
            {
                list.ForEach(Destroy);
                list.Clear();
            }

            while (_spare.Count > 0)
            {
                Destroy(_spare.Pop());
            }

            _chain = _best = 0;
        }

        private static void Destroy(Splinter splinter)
        {
            if (splinter.Body != null)
            {
                Object.Destroy(splinter.Body.gameObject);
            }
        }

        /// <summary>La sierra acaba de cortar a este.</summary>
        public void Cut(Arsenal arsenal, Entity victim, Vector3 feet, Vector3 forward)
        {
            if (_flying.Count == 0)
            {
                _chain = 0;
            }

            Burst(arsenal, victim, feet + Vector3.up * 1.2f, forward, 1);
        }

        private void Burst(Arsenal arsenal, Entity victim, Vector3 at, Vector3 forward, int generation)
        {
            bool first = generation == 1;
            int count = Mathf.RoundToInt(first ? Prestige.Values.SplinterCount : Prestige.Values.SplinterChildren);
            float spread = first ? FirstSpread : ChildSpread;
            float range = Prestige.Values.SplinterRange + arsenal.MeleeReach * 1.5f;
            for (int i = 0; i < count && _flying.Count < MaxFlying; i++)
            {
                float share = count > 1 ? i / (count - 1f) * 2f - 1f : 0f;
                Vector3 direction = Quaternion.AngleAxis(share * spread + Random.Range(-9f, 9f), Vector3.up) * forward;
                float length = range * Random.Range(0.85f, 1.1f);
                float solid = Prestige.SolidDistance(at, direction, length, out _);
                Splinter splinter = _spare.Count > 0 ? _spare.Pop() : Build();
                splinter.Position = at;
                splinter.Direction = direction;
                splinter.Left = Mathf.Min(length, solid);
                splinter.Wall = solid < length;
                splinter.Generation = generation;
                splinter.From = victim;
                splinter.Spin = Random.Range(0f, 360f);
                splinter.Body.SetPositionAndRotation(at, Quaternion.LookRotation(direction));
                splinter.Body.localScale = Vector3.one * (Size * (first ? 1f : 0.8f) * Random.Range(0.8f, 1.2f));
                splinter.Body.gameObject.SetActive(true);
                splinter.Body.GetComponent<MeshRenderer>().enabled = true;
                splinter.Trail.Clear();
                splinter.Trail.Emitting = true;
                _flying.Add(splinter);
            }

            // El reventón: un estallido de tinta y de esquirlas de hueso por encima de los hombros.
            InkFx ink = InkFx.Instance;
            ink.Splash(at, (Vector3.up + forward).normalized, first ? 8 : 5, new Vector2(3f, 7f), new Vector2(0.03f, 0.08f), InkFx.Ink, 0.8f);
            ink.Splash(at + Vector3.up * 0.3f, (Vector3.up * 1.4f + forward).normalized, 4, new Vector2(3f, 6f), new Vector2(0.02f, 0.05f), InkFx.Cornice, 0.7f);
            PrestigeFx.Wisps(at + Vector3.up * 0.5f, first ? 4 : 2, 0.25f, Vector3.up + forward, 0.36f, 0.6f, 0.5f);
        }

        public void Tick(Arsenal arsenal)
        {
            for (int i = _fading.Count - 1; i >= 0; i--)
            {
                Splinter gone = _fading[i];
                gone.Fading -= Time.deltaTime;
                if (gone.Fading <= 0f)
                {
                    gone.Body.gameObject.SetActive(false);
                    _fading.RemoveAt(i);
                    _spare.Push(gone);
                }
            }

            if (_flying.Count == 0)
            {
                return;
            }

            // Una sola búsqueda por fotograma para todas.
            Vector3 feet = arsenal.Player.transform.position;
            float farthest = 0f;
            foreach (Splinter splinter in _flying)
            {
                farthest = Mathf.Max(farthest, Vector3.Distance(splinter.Position, feet));
            }

            CrowdCommands.CollectNearestAgents(feet, farthest + 2.5f, _near);
            _hit.Clear();
            for (int i = _flying.Count - 1; i >= 0; i--)
            {
                Splinter splinter = _flying[i];
                float step = Mathf.Min(splinter.Left, Speed * Time.deltaTime);
                Vector3 from = splinter.Position;
                splinter.Position += splinter.Direction * step;
                splinter.Left -= step;
                splinter.Spin += 1100f * Time.deltaTime;
                splinter.Body.SetPositionAndRotation(splinter.Position, Quaternion.LookRotation(splinter.Direction) * Quaternion.Euler(0f, 0f, splinter.Spin));
                bool struck = _hit.Count < KillsPerFrame && Strike(arsenal, splinter, from, step);
                if (struck || splinter.Left <= 0f)
                {
                    if (!struck)
                    {
                        InkFx.Instance.Splash(splinter.Position, splinter.Wall ? -splinter.Direction : Vector3.up, 2, new Vector2(1f, 3f), new Vector2(0.02f, 0.05f), InkFx.Cornice, 0.8f);
                    }

                    splinter.Trail.Emitting = false;
                    splinter.Body.GetComponent<MeshRenderer>().enabled = false;
                    splinter.Fading = splinter.Trail.Time;
                    _flying.Remove(splinter);
                    _fading.Add(splinter);
                }
            }

            if (_hit.Count > 0 && Time.time >= _nextSound)
            {
                _nextSound = Time.time + 0.07f;
                arsenal.Sounds.KnifeStab(true);
            }
        }

        private bool Strike(Arsenal arsenal, Splinter splinter, Vector3 from, float step)
        {
            foreach (CrowdCommands.NearAgent near in _near)
            {
                if (near.Agent == splinter.From || _hit.Contains(near.Agent))
                {
                    continue;
                }

                Vector3 to = Vector3.ProjectOnPlane((Vector3)near.Position - from, Vector3.up);
                float along = Mathf.Clamp(Vector3.Dot(to, splinter.Direction), 0f, step);
                float height = from.y - near.Position.y;
                if ((to - splinter.Direction * along).sqrMagnitude > HitRadius * HitRadius || height < 0f || height > 2f)
                {
                    continue;
                }

                Vector3 wound = (Vector3)near.Position + Vector3.up * Mathf.Clamp(height, 0.9f, 1.4f);
                _hit.Add(near.Agent);
                if (!CrowdCommands.KillWithImpact(near.Agent, wound, (splinter.Direction + Vector3.up * 0.2f) * Impact, massive: true))
                {
                    continue;
                }

                BloodStains.Instance?.Spray(wound, splinter.Direction, 0.9f);
                _chain++;
                _best = Mathf.Max(_best, _chain);
                if (splinter.Generation < Generations)
                {
                    Burst(arsenal, near.Agent, wound, splinter.Direction, splinter.Generation + 1);
                }

                return true;
            }

            return false;
        }

        private static Splinter Build()
        {
            var body = new GameObject("Astilla de hueso");
            body.AddComponent<MeshFilter>().sharedMesh = PrestigeFx.Needle;
            var renderer = body.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = PrestigeFx.Bone;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return new Splinter { Body = body.transform, Trail = PrestigeFx.AddTrail(body.transform, 0.14f, 0.28f, 0.8f) };
        }
    }
}
