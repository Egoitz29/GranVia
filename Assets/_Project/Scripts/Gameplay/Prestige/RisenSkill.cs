using System.Collections.Generic;
using GranVia.Crowd;
using GranVia.Gameplay.Lab;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using Random = UnityEngine.Random;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Los que vuelven (<see cref="PrestigeSkill.Risen"/>): de cada muerto por el rayo del báculo se levanta su sombra, corre hacia los
    /// vivos y mata a unos cuantos antes de caer. Los que matan las sombras no se levantan. El cuerpo se queda donde cayó.
    /// </summary>
    internal sealed class RisenSkill
    {
        private const float Wait = 0.7f; // Lo que tarda en levantarse desde que muere.
        private const float RiseTime = 0.7f;
        private const float FallTime = 0.8f;
        private const float MaxLife = 14f;
        private const float SeekRadius = 20f;
        private const float Touch = 0.95f;
        private const float RestAfterKill = 0.22f;
        private const int SeeksPerFrame = 3;

        private static readonly int PhaseId = Shader.PropertyToID("_AnimPhase");
        private static readonly int FadeId = Shader.PropertyToID("_Fade");
        private static readonly int LookId = Shader.PropertyToID("_Look");

        private enum Stage
        {
            Waiting,
            Rising,
            Hunting,
            Falling,
        }

        private sealed class Shade
        {
            public Transform Body;
            public MeshRenderer Renderer;
            public Mesh Mesh;
            public float Look;
            public Vector3 Feet;
            public Vector3 Heading;
            public Entity Prey;
            public Stage Stage;
            public float Clock;
            public float Life;
            public float Walked;
            public float Rest;
            public int Clip;
            public int Kills;
        }

        private readonly List<Shade> _shades = new List<Shade>();
        private readonly HashSet<Entity> _hunted = new HashSet<Entity>();
        private readonly List<CrowdCommands.NearAgent> _near = new List<CrowdCommands.NearAgent>();
        private MaterialPropertyBlock _block; // Unity no deja crearlo antes de Awake.
        private CrowdAnimationProfile _profile;
        private Material _material;
        private CrowdLookBook _looks;
        private readonly Dictionary<int, Mesh> _meshes = new Dictionary<int, Mesh>();
        private int _taken;

        public string Status => $"Levantados: {_shades.Count} · han matado a {_taken}";

        public void Drop()
        {
            foreach (Shade shade in _shades)
            {
                Remove(shade);
            }

            _shades.Clear();
            _hunted.Clear();
            _taken = 0;
        }

        /// <summary>El rayo acaba de matar a este.</summary>
        public void Raise(Entity agent, Vector3 feet)
        {
            if (!Prestige.Has(PrestigeSkill.Risen) || _shades.Count >= Mathf.RoundToInt(Prestige.Values.RisenMax) || !FindModel())
            {
                return;
            }

            Vector3 away = Vector3.ProjectOnPlane(Random.insideUnitSphere, Vector3.up);
            _shades.Add(new Shade { Feet = feet, Heading = away.sqrMagnitude > 1e-4f ? away.normalized : Vector3.forward, Clip = Random.Range(0, Mathf.Max(1, _profile.DeathClipCount)), Mesh = MeshOf(agent, out float look), Look = look });
        }

        /// <summary>La misma persona que ha caído: su silueta y, en <paramref name="look"/>, los colores de su ropa.</summary>
        private Mesh MeshOf(Entity agent, out float look)
        {
            look = 0f;
            Mesh all = _profile.HasNearLevel ? _profile.NearMesh : _profile.Mesh;
            if (_looks == null)
            {
                return all;
            }

            EntityManager entities = World.DefaultGameObjectInjectionWorld.EntityManager;
            int silhouette = 0;
            if (entities.Exists(agent) && entities.HasComponent<AgentSilhouette>(agent) && entities.HasComponent<AgentLook>(agent))
            {
                silhouette = entities.GetComponentData<AgentSilhouette>(agent).Index;
                look = entities.GetComponentData<AgentLook>(agent).Value;
            }

            if (!_meshes.TryGetValue(silhouette, out Mesh mesh))
            {
                mesh = _meshes[silhouette] = _looks.BuildOne(all, silhouette);
            }

            return mesh;
        }

        private bool FindModel()
        {
            if (_profile != null)
            {
                return true;
            }

            var bootstrap = Object.FindAnyObjectByType<CrowdSimulationBootstrap>();
            CrowdRenderConfig config = bootstrap != null ? bootstrap.RenderConfig : null;
            if (config == null || !config.UsesAnimatedModel)
            {
                return false;
            }

            _profile = config.AnimationProfile;
            Material source = _profile.HasNearLevel ? _profile.NearMaterial : _profile.Material;
            _looks = config.UsesWardrobe ? bootstrap.Looks : null;
            _material = new Material(_looks != null ? _looks.Colorize(source) : source) { name = "Sombra levantada" };
            // SetVector: valores tal cual, por encima de 1, para que brillen y se distingan de los vivos y de los cuerpos negros.
            _material.SetVector("_BaseColor", new Vector4(0.6f, 0.25f, 1.7f, 1f));
            _material.SetVector("_EmissionColor", new Vector4(0.16f, 0.03f, 0.6f, 0f));
            return true;
        }

        public void Tick()
        {
            int seeks = 0;
            for (int i = _shades.Count - 1; i >= 0; i--)
            {
                Shade shade = _shades[i];
                shade.Clock += Time.deltaTime;
                shade.Life += Time.deltaTime;
                switch (shade.Stage)
                {
                    case Stage.Waiting when shade.Clock >= Wait:
                        Build(shade);
                        Enter(shade, Stage.Rising);
                        break;

                    case Stage.Rising:
                        // La caída, al revés.
                        Pose(shade, DeathPhase(shade.Clip, 1f - shade.Clock / RiseTime), 1f);
                        if (shade.Clock >= RiseTime)
                        {
                            Enter(shade, Stage.Hunting);
                        }

                        break;

                    case Stage.Hunting:
                        Hunt(shade, ref seeks);
                        break;

                    case Stage.Falling:
                        float down = shade.Clock / FallTime;
                        Pose(shade, DeathPhase(shade.Clip, down), 1f - Mathf.Clamp01((down - 0.6f) / 0.4f));
                        if (down >= 1f)
                        {
                            Remove(shade);
                            _shades.RemoveAt(i);
                        }

                        break;
                }
            }
        }

        private static void Enter(Shade shade, Stage stage)
        {
            shade.Stage = stage;
            shade.Clock = 0f;
        }

        private void Hunt(Shade shade, ref int seeks)
        {
            if (shade.Kills >= Mathf.RoundToInt(Prestige.Values.RisenKills) || shade.Life > MaxLife)
            {
                Release(shade);
                Enter(shade, Stage.Falling);
                return;
            }

            shade.Rest -= Time.deltaTime;
            if (!CrowdCommands.TryGetLivingAgentPosition(shade.Prey, out float3 prey))
            {
                Release(shade);
                if (seeks < SeeksPerFrame)
                {
                    seeks++;
                    if (!Seek(shade))
                    {
                        shade.Life += 0.5f; // No queda nadie a tiro: no se queda dando vueltas hasta el final.
                    }
                }

                Pose(shade, Mathf.Repeat(shade.Walked / _profile.CycleDistance, 1f), 1f);
                return;
            }

            Vector3 to = (Vector3)prey - shade.Feet;
            var flat = new Vector3(to.x, 0f, to.z);
            float distance = flat.magnitude;
            if (distance <= Touch)
            {
                Vector3 push = flat.normalized;
                if (shade.Rest <= 0f && CrowdCommands.KillWithImpact(shade.Prey, (Vector3)prey + Vector3.up * 1.2f, push * 4.5f + Vector3.up, massive: true))
                {
                    LabBolt.Hit((Vector3)prey + Vector3.up * 1.2f, 0.6f);
                    shade.Kills++;
                    shade.Rest = RestAfterKill;
                    _taken++;
                    Release(shade);
                }
            }
            else
            {
                float step = Mathf.Min(distance - Touch * 0.8f, Prestige.Values.RisenSpeed * Time.deltaTime);
                shade.Heading = Vector3.Slerp(shade.Heading, flat / distance, 1f - Mathf.Exp(-12f * Time.deltaTime));
                shade.Feet += flat / distance * step + Vector3.up * (to.y * Mathf.Clamp01(step / distance));
                shade.Walked += step;
            }

            Pose(shade, Mathf.Repeat(shade.Walked / _profile.CycleDistance, 1f), 1f);
        }

        private bool Seek(Shade shade)
        {
            CrowdCommands.CollectNearestAgents(shade.Feet, SeekRadius, _near);
            int looked = 0;
            foreach (CrowdCommands.NearAgent near in _near)
            {
                if (_hunted.Contains(near.Agent))
                {
                    continue;
                }

                if (++looked > 6)
                {
                    break;
                }

                if (PlagueChain.Clear(shade.Feet + Vector3.up, (Vector3)near.Position + Vector3.up))
                {
                    shade.Prey = near.Agent;
                    _hunted.Add(near.Agent);
                    return true;
                }
            }

            return false;
        }

        private void Release(Shade shade)
        {
            if (shade.Prey != Entity.Null)
            {
                _hunted.Remove(shade.Prey);
                shade.Prey = Entity.Null;
            }
        }

        /// <summary>Ver el shader: 0..1 andando; cada caída, 1 + 2 · caída + lo que lleva.</summary>
        private static float DeathPhase(int clip, float progress) => 1f + 2f * clip + Mathf.Clamp(progress, 0f, 0.999f);

        private void Build(Shade shade)
        {
            var body = new GameObject("Levantado");
            body.AddComponent<MeshFilter>().sharedMesh = shade.Mesh;
            shade.Renderer = body.AddComponent<MeshRenderer>();
            shade.Renderer.sharedMaterial = _material;
            shade.Body = body.transform;
            LabBolt.Hit(shade.Feet + Vector3.up * 0.5f, 0.9f);
            InkFx.Instance?.Enso(shade.Feet, 0.2f, 0.9f, 0.22f, InkFx.ShadowViolet, 0.25f, 0.3f, 0.4f);
        }

        private void Pose(Shade shade, float phase, float fade)
        {
            if (shade.Body == null)
            {
                return;
            }

            shade.Body.SetPositionAndRotation(shade.Feet, Quaternion.LookRotation(shade.Heading));
            _block ??= new MaterialPropertyBlock();
            _block.SetFloat(PhaseId, phase);
            _block.SetFloat(FadeId, fade);
            _block.SetFloat(LookId, shade.Look);
            shade.Renderer.SetPropertyBlock(_block);
        }

        private static void Remove(Shade shade)
        {
            if (shade.Body != null)
            {
                Object.Destroy(shade.Body.gameObject);
            }
        }
    }
}
