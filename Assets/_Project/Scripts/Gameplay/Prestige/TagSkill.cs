using System.Collections.Generic;
using GranVia.Crowd;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Tú la llevas (<see cref="PrestigeSkill.Tag"/>): la granada no explota, se queda sobre la cabeza de uno. Mientras arde la mecha se
    /// la va pegando a los de alrededor, cada vez más lejos, y al acabarse revientan todos, uno detrás de otro. La suelta
    /// <see cref="GrenadeLauncher"/>.
    /// </summary>
    internal sealed class TagSkill
    {
        private const float JumpTime = 0.2f;
        private const float BurstStep = 0.06f; // Entre una y la siguiente.
        private const float FirstReach = 3f; // A quién se le pega la granada, desde donde cae.
        private const float Size = 0.27f;
        private const int MostBombs = 60;
        private const int BlastsPerFrame = 2;

        private sealed class Bomb
        {
            public Entity Carrier;
            public Vector3 Feet;
            public Vector3 From; // De dónde salta.
            public Vector3 At;
            public float Age;
            public bool Landed;
            public Transform Body;
            public SmokeTrail Trail;
        }

        /// <summary>Una granada y todos a los que se la ha pegado.</summary>
        private sealed class Round
        {
            public readonly List<Bomb> Bombs = new List<Bomb>();
            public float Fuse;
            public float NextPass;
            public bool Stuck; // Ya no hay a quién pasarla.
        }

        private static Mesh _mesh;
        private static Material _iron;

        private readonly List<Round> _rounds = new List<Round>();
        private readonly HashSet<Entity> _carriers = new HashSet<Entity>();
        private readonly List<CrowdCommands.NearAgent> _near = new List<CrowdCommands.NearAgent>();
        private int _bombs;
        private float _nextTick;

        public string Status => _bombs > 0 ? $"La llevan: {_bombs}" : "Dispara a uno que esté entre la gente";

        public void Drop()
        {
            foreach (Round round in _rounds)
            {
                round.Bombs.ForEach(End);
            }

            _rounds.Clear();
            _carriers.Clear();
            _bombs = 0;
        }

        /// <summary>La granada ha caído ahí. Devuelve false si no hay nadie a quien pegársela.</summary>
        public bool Begin(Arsenal arsenal, Vector3 point)
        {
            if (_bombs >= MostBombs)
            {
                return false;
            }

            CrowdCommands.CollectNearestAgents(point, FirstReach, _near);
            foreach (CrowdCommands.NearAgent near in _near)
            {
                if (!_carriers.Contains(near.Agent))
                {
                    var round = new Round { Fuse = Prestige.Values.TagFuse, NextPass = Prestige.Values.TagEvery };
                    _rounds.Add(round);
                    Give(round, near.Agent, near.Position, point);
                    arsenal.Sounds.Pin();
                    return true;
                }
            }

            return false;
        }

        private void Give(Round round, Entity agent, Vector3 feet, Vector3 from)
        {
            var body = new GameObject("Tú la llevas");
            body.AddComponent<MeshFilter>().sharedMesh = _mesh != null ? _mesh : _mesh = BuildBomb();
            var renderer = body.AddComponent<MeshRenderer>();
            if (_iron == null)
            {
                _iron = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Bomba de tinta" };
                _iron.SetColor("_BaseColor", InkFx.Hex(0x2B2233));
                _iron.SetFloat("_Smoothness", 0.45f);
            }

            renderer.sharedMaterials = new[] { _iron, PrestigeFx.Bone };
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            body.transform.position = from;
            body.transform.localScale = Vector3.one * Size;
            var bomb = new Bomb { Carrier = agent, Feet = feet, From = from, At = from, Body = body.transform, Trail = PrestigeFx.AddTrail(body.transform, 0.17f, 0.4f) };
            bomb.Trail.Clear();
            round.Bombs.Add(bomb);
            _carriers.Add(agent);
            _bombs++;
        }

        public void Tick(Arsenal arsenal)
        {
            int blasts = 0;
            for (int i = _rounds.Count - 1; i >= 0; i--)
            {
                Round round = _rounds[i];
                round.Fuse -= Time.deltaTime;
                float urgency = 1f - Mathf.Clamp01(round.Fuse / Mathf.Max(0.1f, Prestige.Values.TagFuse));
                foreach (Bomb bomb in round.Bombs)
                {
                    Follow(arsenal, bomb, urgency);
                }

                if (round.Fuse > 0f)
                {
                    Pass(arsenal, round);
                    continue;
                }

                // Revientan en el orden en que se la han ido pasando.
                while (round.Bombs.Count > 0 && blasts < BlastsPerFrame && round.Fuse <= 0f)
                {
                    Bomb bomb = round.Bombs[0];
                    round.Bombs.RemoveAt(0);
                    round.Fuse += BurstStep;
                    blasts++;
                    Explode(arsenal, bomb, round.Bombs.Count == 0);
                    _carriers.Remove(bomb.Carrier);
                    _bombs--;
                    End(bomb);
                }

                round.Fuse = Mathf.Min(round.Fuse, round.Bombs.Count > 0 ? BurstStep : 0f);
                if (round.Fuse > 0f)
                {
                    round.Stuck = true; // Ya está reventando: no se pasa a nadie más.
                }

                if (round.Bombs.Count == 0)
                {
                    _rounds.RemoveAt(i);
                }
            }
        }

        /// <summary>Se la pega a otro de cerca de alguno que ya la lleve: al que más lejos quede de los demás, para que se extienda.</summary>
        private void Pass(Arsenal arsenal, Round round)
        {
            round.NextPass -= Time.deltaTime;
            if (round.Stuck || round.NextPass > 0f || round.Bombs.Count >= Mathf.RoundToInt(Prestige.Values.TagMax) || _bombs >= MostBombs || round.Fuse < JumpTime)
            {
                return;
            }

            round.NextPass = Prestige.Values.TagEvery;
            Entity best = Entity.Null;
            Vector3 bestFeet = default;
            Bomb giver = null;
            float bestGap = 1.2f;
            int first = Mathf.Max(0, round.Bombs.Count - 3); // Desde los últimos: así avanza y se busca poco.
            for (int g = first; g < round.Bombs.Count; g++)
            {
                CrowdCommands.CollectNearestAgents(round.Bombs[g].Feet, Prestige.Values.TagReach, _near);
                foreach (CrowdCommands.NearAgent near in _near)
                {
                    if (_carriers.Contains(near.Agent))
                    {
                        continue;
                    }

                    float gap = float.MaxValue;
                    foreach (Bomb other in round.Bombs)
                    {
                        gap = Mathf.Min(gap, Vector3.Distance(other.Feet, near.Position));
                    }

                    if (gap > bestGap)
                    {
                        (best, bestFeet, bestGap, giver) = (near.Agent, near.Position, gap, round.Bombs[g]);
                    }
                }
            }

            if (giver == null)
            {
                return;
            }

            Give(round, best, bestFeet, giver.At);
            if (Time.time >= _nextTick)
            {
                _nextTick = Time.time + 0.05f;
                arsenal.Sounds.PlagueHop(round.Bombs.Count, Vector3.Distance(arsenal.View.Eye.position, bestFeet));
            }
        }

        private static void Follow(Arsenal arsenal, Bomb bomb, float urgency)
        {
            float tall = 1f;
            if (CrowdCommands.TryGetLivingAgentPosition(bomb.Carrier, out float3 feet))
            {
                bomb.Feet = feet;
                tall = CrowdCommands.GetAgentScale(bomb.Carrier);
            }

            bomb.Age += Time.deltaTime;
            float along = Mathf.Clamp01(bomb.Age / JumpTime);
            Vector3 home = bomb.Feet + Vector3.up * (2.35f * tall);
            bomb.At = Vector3.Lerp(bomb.From, home, along) + Vector3.up * (Mathf.Sin(along * Mathf.PI) * 0.9f);
            if (along >= 1f && !bomb.Landed)
            {
                bomb.Landed = true;
                bomb.Trail.Emitting = false;
                InkFx.Instance.Splash(home, Vector3.up, 5, new Vector2(1.5f, 3.5f), new Vector2(0.03f, 0.07f), InkFx.Ink, 0.9f);
                PrestigeFx.Wisps(home, 2, 0.15f, Vector3.up * 0.8f, 0.24f, 0.6f, 0.5f);
            }

            // Late, cada vez más deprisa y más grande.
            float beat = Mathf.Abs(Mathf.Sin(bomb.Age * Mathf.Lerp(5f, 17f, urgency)));
            bomb.Body.position = bomb.At;
            bomb.Body.localScale = Vector3.one * (Size * (1f + 0.3f * urgency + 0.16f * beat));
            bomb.Body.rotation = Quaternion.Euler(Mathf.Sin(bomb.Age * 6f) * 9f, bomb.Age * 150f, 0f);
            Vector3 fuse = bomb.Body.TransformPoint(new Vector3(0.34f, 1.75f, 0f));
            if (Random.value < Time.deltaTime * 28f)
            {
                InkFx.Instance.Splash(fuse, Vector3.up, 1, new Vector2(1f, 3f), new Vector2(0.02f, 0.05f), Random.value < 0.5f ? InkFx.Ember : InkFx.Gold, 0.9f);
                arsenal.Effects.Ember(fuse, urgency);
            }
        }

        private static void Explode(Arsenal arsenal, Bomb bomb, bool last)
        {
            LauncherMotion m = arsenal.View.Launcher.Motion;
            float radius = arsenal.BlastRadius * m.blastScale * Prestige.Values.TagBlast;
            arsenal.Blast(bomb.Feet + Vector3.up * 0.2f, radius, m.blastImpulse * 0.75f, loudness: m.blastLoudness * 0.55f);
            InkFx.Instance.Smoke(bomb.At, 2, 0.4f, new Vector2(0.6f, 1.1f), new Vector2(0.4f, 0.7f), Vector3.up * 1.5f, InkFx.Hex(0x6A54B0));
            InkFx.Instance.Splash(bomb.At, Vector3.up, 8, new Vector2(3f, 8f), new Vector2(0.03f, 0.09f), InkFx.Ink, 0.9f);
            Rumble.Pulse(0.3f, 0.4f, 0.1f);
            if (last)
            {
                arsenal.Launcher.Scatter(bomb.Feet);
            }
        }

        private static void End(Bomb bomb)
        {
            bomb.Trail?.Release();
            if (bomb.Body != null)
            {
                Object.Destroy(bomb.Body.gameObject);
            }
        }

        /// <summary>Bomba redonda de tebeo, facetada y de radio 1: la bola de tinta y, de hueso, el cuello y la mecha torcida.</summary>
        private static Mesh BuildBomb()
        {
            const int Sides = 9, Rings = 6;
            var vertices = new List<Vector3>();
            var ink = new List<int>();
            var bone = new List<int>();

            void Quad(List<int> into, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward)
            {
                bool flip = Vector3.Dot(Vector3.Cross(b - a, c - a) + Vector3.Cross(c - a, d - a), outward) < 0f;
                int v = vertices.Count;
                vertices.AddRange(flip ? new[] { a, d, c, b } : new[] { a, b, c, d });
                into.AddRange(new[] { v, v + 1, v + 2, v, v + 2, v + 3 });
            }

            void Tube(List<int> into, Vector3 low, Vector3 high, float r0, float r1, int sides)
            {
                for (int i = 0; i < sides; i++)
                {
                    float a = i * Mathf.PI * 2f / sides, b = (i + 1) * Mathf.PI * 2f / sides;
                    Vector3 u = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), w = new Vector3(Mathf.Cos(b), 0f, Mathf.Sin(b));
                    Quad(into, low + u * r0, low + w * r0, high + w * r1, high + u * r1, u + w);
                }
            }

            for (int k = 0; k < Rings; k++)
            {
                float p0 = k * Mathf.PI / Rings, p1 = (k + 1) * Mathf.PI / Rings;
                for (int i = 0; i < Sides; i++)
                {
                    Vector3 At(float p, int side)
                    {
                        float a = side * Mathf.PI * 2f / Sides;
                        return new Vector3(Mathf.Sin(p) * Mathf.Cos(a), Mathf.Cos(p), Mathf.Sin(p) * Mathf.Sin(a));
                    }

                    Vector3 a0 = At(p0, i), b0 = At(p0, i + 1), a1 = At(p1, i), b1 = At(p1, i + 1);
                    Quad(ink, a0, b0, b1, a1, a0 + b0 + a1 + b1);
                }
            }

            Tube(bone, new Vector3(0f, 0.86f, 0f), new Vector3(0f, 1.2f, 0f), 0.42f, 0.38f, 7);
            Tube(bone, new Vector3(0f, 1.2f, 0f), new Vector3(0f, 1.2f, 0f), 0.38f, 0f, 7);
            Tube(bone, new Vector3(0f, 1.18f, 0f), new Vector3(0.08f, 1.5f, 0f), 0.1f, 0.09f, 5);
            Tube(bone, new Vector3(0.08f, 1.5f, 0f), new Vector3(0.34f, 1.72f, 0f), 0.09f, 0.05f, 5);
            var mesh = new Mesh { name = "Bomba", subMeshCount = 2 };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(ink, 0);
            mesh.SetTriangles(bone, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
