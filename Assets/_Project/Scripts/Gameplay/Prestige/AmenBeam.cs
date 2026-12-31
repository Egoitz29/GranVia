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
    /// Amén (<see cref="PrestigeSkill.Amen"/>): el rayo de la minigun con los cañones al rojo. Atraviesa a todos los que pilla hasta la
    /// primera pared, y cuanto más dura, más ancho. Al apagarse explota todo por donde pasó, de cerca a lejos. Con plomo maldito deja además
    /// un reguero de explosiones. Lo maneja <see cref="Minigun"/>.
    /// </summary>
    internal sealed class AmenBeam
    {
        private const float Range = 220f;
        private const float Tick = 0.08f;
        private const float BlastEvery = 0.07f;
        private const int MaxPerTick = 14;
        private const float Impulse = 8f;

        private readonly Arsenal _arsenal;
        private readonly List<(Entity agent, float3 point, float along)> _inside = new List<(Entity, float3, float)>();
        private float _nextTick;
        private float _nextBlast;
        private float _strength;

        private const float EndFrom = 6f;
        private const float EndStep = 4f;
        private const float EndGap = 0.045f;
        private const float EndReach = 46f;
        private const float EndAfter = 0.8f; // Un chispazo de rayo no lleva final.
        private float _litFor;
        private float _nextMuzzle;
        private Vector3 _from;
        private Vector3 _to;
        private Vector3 _endFrom;
        private Vector3 _endStep;
        private int _endLeft;
        private float _nextEnd;

        private float Width => Mathf.Lerp(Prestige.Values.AmenWidth, Mathf.Max(Prestige.Values.AmenWidth, Prestige.Values.AmenMax), _litFor / Mathf.Max(0.1f, Prestige.Values.AmenGrow));

        public AmenBeam(Arsenal arsenal) => _arsenal = arsenal;

        public bool Lit { get; private set; }

        public void Fire(Transform eye, Vector3 muzzle)
        {
            if (!Lit)
            {
                Lit = true;
                _arsenal.Sounds.Explode(12f, 0.7f);
                _arsenal.Player.AddShake(0.5f);
                Rumble.Pulse(0.7f, 0.6f, 0.3f);
                _litFor = 0f;
                InkFx.Instance.Enso(_arsenal.Player.transform.position, 0.6f, 3.6f, 0.3f, InkFx.ShadowViolet, 0.16f, 0.1f, 0.35f);
                PrestigeFx.Wisps(muzzle + eye.forward * 1.2f, 10, 0.5f, eye.forward * 5f, 0.3f, 0.5f, 0.5f);
            }

            _litFor += Time.deltaTime;

            Vector3 direction = eye.forward;
            float reach = Prestige.SolidDistance(eye.position, direction, Range, out RaycastHit wall);
            Vector3 end = eye.position + direction * reach;
            if (Time.time >= _nextTick)
            {
                _nextTick = Time.time + Tick;
                Burn(eye.position, end, direction);
                if (reach < Range)
                {
                    _arsenal.Effects.StoneHit(wall.point, wall.normal);
                    InkFx.Instance.Splash(wall.point, wall.normal, 5, new Vector2(3f, 8f), new Vector2(0.04f, 0.12f), InkFx.Ink, 0.8f);
                    InkFx.Instance.Smoke(wall.point + wall.normal * 0.4f, 1, 0.3f, new Vector2(0.6f, 1.2f), new Vector2(0.4f, 0.7f), wall.normal + Vector3.up, InkFx.Hex(0x6A54B0));
                }
            }

            if (Time.time >= _nextMuzzle)
            {
                _nextMuzzle = Time.time + 0.05f;
                PrestigeFx.Wisps(muzzle + direction * Random.Range(1f, 6f), 1, 0.25f, direction * 6f, 0.22f, 0.35f, 0.5f);
            }

            (_from, _to) = (eye.position, end);
            _strength = Mathf.MoveTowards(_strength, 1f, Time.deltaTime * 9f);
            Draw(muzzle, end);
        }

        /// <summary>Fotograma sin rayo: se apaga.</summary>
        public void Rest()
        {
            if (Lit)
            {
                Lit = false;
                BeginEnd();
            }

            TickEnd();
            if (_strength <= 0f)
            {
                return;
            }

            _strength = Mathf.MoveTowards(_strength, 0f, Time.deltaTime * 7f);
            Widths();
        }

        /// <summary>Lo que dura el rayo deja la calle cargada: al soltar, revienta por donde pasó.</summary>
        private void BeginEnd()
        {
            Vector3 flat = Vector3.ProjectOnPlane(_to - _from, Vector3.up);
            float far = Mathf.Min(EndReach, flat.magnitude);
            if (_litFor < EndAfter || Prestige.Values.AmenEnd < 0.1f || far < EndFrom)
            {
                return;
            }

            _endStep = flat.normalized * EndStep;
            _endFrom = _arsenal.Player.transform.position + flat.normalized * EndFrom + Vector3.up * 0.3f;
            _endLeft = Mathf.FloorToInt((far - EndFrom) / EndStep) + 1;
            _nextEnd = Time.time + 0.12f; // Un silencio, y revienta.
        }

        private void TickEnd()
        {
            if (_endLeft <= 0 || Time.time < _nextEnd || !Prestige.Has(PrestigeSkill.Amen))
            {
                return;
            }

            _nextEnd = Time.time + EndGap;
            _endLeft--;
            float radius = Prestige.Values.AmenEnd;
            _arsenal.Blast(_endFrom, radius, 9f, loudness: 0.45f);
            Vector3 high = _endFrom + Vector3.up * 1.9f; // Por encima de las cabezas: a ras de suelo la gente lo taparía.
            InkFx.Instance.Splash(high, Vector3.up, 9, new Vector2(3f, 8f), new Vector2(0.05f, 0.13f), InkFx.Ink, 0.7f);
            InkFx.Instance.Smoke(high, 2, 0.6f, new Vector2(0.8f, 1.4f), new Vector2(0.4f, 0.75f), Vector3.up * 2f, InkFx.Hex(0x6A54B0));
            PrestigeFx.Wisps(high, 5, 0.7f, Vector3.up * 2.4f, 0.5f, 0.9f, 0.55f);
            _arsenal.Player.AddShake(0.12f);
            _endFrom += _endStep;
        }

        private void Burn(Vector3 from, Vector3 to, Vector3 direction)
        {
            float half = 0.5f * Width + 0.18f * _arsenal.Pierce; // Atravesar más, en un rayo, es ser más ancho.
            CrowdCommands.CollectAgentsInSweep(from, to, half, half, _inside);
            int burnt = 0;
            Vector3 blast = default;
            Vector3 farthest = default;
            foreach ((Entity agent, float3 point, float _) in _inside)
            {
                if (!CrowdCommands.KillWithImpact(agent, point, direction * Impulse + Vector3.up * 1.5f, massive: true))
                {
                    continue;
                }

                farthest = point; // Van del más cercano al más lejano.
                if (Random.Range(0, burnt + 1) == 0)
                {
                    blast = point;
                }

                if (burnt < 4)
                {
                    BloodStains.Instance?.Spray(point, direction, 1f);
                    PrestigeFx.Wisps(point, 1, 0.2f, direction * 2f + Vector3.up * 1.4f, 0.36f, 0.6f, 0.5f);
                    if (burnt == 0)
                    {
                        Lab.LabBolt.Hit(point, 0.7f);
                    }
                }

                if (++burnt >= MaxPerTick)
                {
                    break;
                }
            }

            if (burnt > 0)
            {
                _arsenal.Sounds.BodyImpact(8f);
                if (_arsenal.CursedLevel > 0 && Time.time >= _nextBlast)
                {
                    _nextBlast = Time.time + BlastEvery;
                    _arsenal.Blast(blast, Arsenal.CursedRadiusAt(_arsenal.CursedLevel), 6f, shot: true);
                    if (Vector3.Distance(blast, farthest) > 3f)
                    {
                        _arsenal.Blast(farthest, Arsenal.CursedRadiusAt(_arsenal.CursedLevel), 6f, shot: true, loudness: 0.5f);
                    }
                }
            }
        }

        // ------------------------------------------------------------ Cómo se ve

        // Con volumen de verdad: desde la mira se ve casi de punta, y una cinta plana ahí se rompe.
        private const int Sides = 7;
        private const float RibbonStep = 0.3f;
        private const float RibbonReach = 30f;
        private const float Pitch = 3.4f; // Metros que avanza una vuelta de las cintas.
        private const int Halos = 8;
        private const float HaloGap = 4.2f;
        private const float HaloSpeed = 34f;

        private static readonly float[] Rings = { 0f, 0.5f, 1.2f, 2.5f, 4.5f, 7f, 10f, 14f, 19f, 26f, 40f, 90f, 230f };

        /// <summary>Una pieza que se rehace cada fotograma: son pocos cientos de vértices.</summary>
        private sealed class Piece
        {
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<Color> Colors = new List<Color>();
            private readonly List<int> _triangles = new List<int>();
            private readonly Mesh _mesh = new Mesh();
            private int _lastCount;

            public Piece(Transform root, string name, Material material)
            {
                _mesh.name = name;
                _mesh.MarkDynamic();
                var child = new GameObject(name);
                child.transform.SetParent(root, false);
                child.AddComponent<MeshFilter>().sharedMesh = _mesh;
                Renderer = child.AddComponent<MeshRenderer>();
                Renderer.sharedMaterial = material;
                Renderer.shadowCastingMode = ShadowCastingMode.Off;
                Renderer.receiveShadows = false;
            }

            public MeshRenderer Renderer { get; }

            public void Begin()
            {
                Vertices.Clear();
                Colors.Clear();
            }

            /// <summary>Lo añadido son anillos de <paramref name="sides"/> vértices, uno detrás de otro.</summary>
            public void End(int sides)
            {
                if (Vertices.Count != _lastCount)
                {
                    _lastCount = Vertices.Count;
                    _triangles.Clear();
                    for (int at = 0; at + sides < Vertices.Count; at += sides)
                    {
                        for (int k = 0; k < sides; k++)
                        {
                            int next = (k + 1) % sides;
                            _triangles.Add(at + k);
                            _triangles.Add(at + sides + k);
                            _triangles.Add(at + next);
                            _triangles.Add(at + next);
                            _triangles.Add(at + sides + k);
                            _triangles.Add(at + sides + next);
                        }
                    }

                    _mesh.Clear();
                }

                _mesh.SetVertices(Vertices);
                _mesh.SetColors(Colors);
                _mesh.SetTriangles(_triangles, 0);
                _mesh.RecalculateBounds();
            }
        }

        private Transform _root;
        private Piece _shell;
        private Piece _heart;
        private Piece _inkRibbon;
        private Piece _goldRibbon;
        private readonly Transform[] _halos = new Transform[Halos];
        private float _length;

        private void Draw(Vector3 from, Vector3 to)
        {
            if (_root == null)
            {
                Build();
            }

            _length = Mathf.Max(1f, Vector3.Distance(from, to));
            _root.SetPositionAndRotation(from, Quaternion.LookRotation(to - from));
            Widths();
        }

        private void Widths()
        {
            bool shown = _strength > 0.01f;
            _root.gameObject.SetActive(shown);
            if (!shown)
            {
                return;
            }

            // Lo que se ve es más fino que lo que mata: a todo su ancho taparía a quien se apunta.
            float thick = (0.1f + 0.075f * Width) * _strength;
            Column(_shell, thick * 1.75f, -260f, InkFx.WithAlpha(InkFx.Hex(0x7A4DFF), 0.42f), InkFx.WithAlpha(InkFx.ShadowViolet, 0.36f));
            Column(_heart, thick * 0.9f, 420f, InkFx.Hex(0xFFF6E0), InkFx.Hex(0xE6D8FF));
            float ribbon = 0.022f + 0.016f * Width;
            Ribbon(_inkRibbon, thick * 2.5f, ribbon * 1.25f, 0f, InkFx.Ink, InkFx.Hex(0x3A1F78));
            Ribbon(_goldRibbon, thick * 2.5f, ribbon, Mathf.PI, InkFx.BoneWarm, InkFx.Gold);

            // Las aureolas, ensartadas y lanzadas calle abajo.
            float run = Mathf.Repeat(Time.time * HaloSpeed, HaloGap);
            for (int i = 0; i < Halos; i++)
            {
                float far = 1.6f + i * HaloGap + run;
                float share = far / (1.6f + Halos * HaloGap);
                bool inside = far < _length;
                _halos[i].gameObject.SetActive(inside);
                float size = thick * Mathf.Lerp(3.6f, 7.5f, share) * Mathf.Clamp01((1f - share) * 6f) * Mathf.Clamp01(far / 4f);
                _halos[i].localPosition = Vector3.forward * far;
                _halos[i].localRotation = Quaternion.Euler(90f, 0f, 0f) * Quaternion.Euler(0f, Time.time * 200f + i * 50f, 0f);
                _halos[i].localScale = Vector3.one * Mathf.Max(0.01f, size);
            }
        }

        /// <summary>La columna: facetada, girando, con hinchazones que corren hacia delante.</summary>
        private void Column(Piece piece, float radius, float spin, Color near, Color distant)
        {
            piece.Begin();
            float turn = Time.time * spin * Mathf.Deg2Rad;
            foreach (float ring in Rings)
            {
                float far = Mathf.Min(ring, _length);
                float swell = 1f + 0.16f * Mathf.Sin(far * 1.5f - Time.time * 38f) + 0.07f * Mathf.Sin(far * 3.7f - Time.time * 61f);
                float wide = radius * swell * Mathf.Lerp(0.3f, 1f, Mathf.SmoothStep(0f, 1f, far / 4.5f));
                Color color = Color.Lerp(near, distant, far / 14f);
                for (int k = 0; k < Sides; k++)
                {
                    float angle = turn + k * Mathf.PI * 2f / Sides + far * 0.12f;
                    piece.Vertices.Add(new Vector3(Mathf.Cos(angle) * wide, Mathf.Sin(angle) * wide, far));
                    piece.Colors.Add(color);
                }
            }

            piece.End(Sides);
        }

        /// <summary>Una cinta enroscada en la columna, que avanza como un tornillo.</summary>
        private void Ribbon(Piece piece, float radius, float half, float offset, Color near, Color distant)
        {
            piece.Begin();
            int steps = Mathf.CeilToInt(RibbonReach / RibbonStep);
            for (int i = 0; i <= steps; i++)
            {
                float far = Mathf.Min(0.4f + i * RibbonStep, _length);
                float share = i / (float)steps;
                float angle = offset + far * Mathf.PI * 2f / Pitch - Time.time * 19f;
                float open = radius * Mathf.Lerp(0.35f, 1f, Mathf.SmoothStep(0f, 1f, far / 5f)) * Mathf.Lerp(1f, 0.5f, share * share);
                var out_ = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                float thin = half * Mathf.Clamp01(far / 4f) * Mathf.Clamp01((1f - share) * 3f);
                Color color = Color.Lerp(near, distant, share);
                // Aplastada contra la columna: una cinta, no un cable.
                piece.Vertices.Add(out_ * (open + thin * 0.35f) + Vector3.forward * far);
                piece.Vertices.Add(out_ * open + Vector3.forward * (far + thin * 2.4f));
                piece.Vertices.Add(out_ * (open - thin * 0.35f) + Vector3.forward * far);
                piece.Vertices.Add(out_ * open + Vector3.forward * (far - thin * 2.4f));
                for (int k = 0; k < 4; k++)
                {
                    piece.Colors.Add(color);
                }
            }

            piece.End(4);
        }

        private void Build()
        {
            _root = new GameObject("Amén").transform;
            _root.SetParent(_arsenal.transform, false);
            _heart = new Piece(_root, "Amén: corazón", Solid("Amén: corazón", 2.3f, 3001));
            _shell = new Piece(_root, "Amén: columna", Solid("Amén: columna", 1.5f, 3000));
            _inkRibbon = new Piece(_root, "Amén: cinta de tinta", Solid("Amén: cinta de tinta", 1f, 3002));
            _goldRibbon = new Piece(_root, "Amén: cinta de oro", Solid("Amén: cinta de oro", 1.25f, 3003));
            for (int i = 0; i < Halos; i++)
            {
                _halos[i] = PrestigeFx.NewHalo(_root, thin: true);
            }
        }

        private static Material Solid(string name, float intensity, int queue)
        {
            Material material = InkFx.Additive(name, Texture2D.whiteTexture, intensity, true);
            material.SetFloat("_Additive", 0f);
            material.renderQueue = queue;
            return material;
        }
    }
}
