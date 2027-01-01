using System.Collections.Generic;
using GranVia.Crowd;
using Unity.Entities;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// El doble de un peatón: la misma silueta y la misma ropa en un objeto suelto, para poder moverlo a mano cuando él ya ha muerto. Lo
    /// usan las habilidades del báculo. Cada una tiene su <see cref="Cast"/>, con su color.
    /// </summary>
    internal sealed class CrowdDouble
    {
        private static readonly int PhaseId = Shader.PropertyToID("_AnimPhase");
        private static readonly int FadeId = Shader.PropertyToID("_Fade");
        private static readonly int LookId = Shader.PropertyToID("_Look");

        private static MaterialPropertyBlock _block; // Unity no deja crearlo antes de Awake.

        private readonly MeshRenderer _renderer;
        private readonly float _look;

        private CrowdDouble(Transform body, MeshRenderer renderer, float look)
        {
            (Body, _renderer, _look) = (body, renderer, look);
        }

        public Transform Body { get; }

        public void Pose(Vector3 feet, Quaternion rotation, float scale, float phase, float fade = 1f)
        {
            Body.SetPositionAndRotation(feet, rotation);
            Body.localScale = Vector3.one * scale;
            _block ??= new MaterialPropertyBlock();
            _block.SetFloat(PhaseId, phase);
            _block.SetFloat(FadeId, fade);
            _block.SetFloat(LookId, _look);
            _renderer.SetPropertyBlock(_block);
        }

        public void Remove()
        {
            if (Body != null)
            {
                Object.Destroy(Body.gameObject);
            }
        }

        /// <summary>Quién es, apuntado antes de que su cuerpo cambie.</summary>
        internal readonly struct Person
        {
            public readonly Mesh Mesh;
            public readonly float Look;
            public readonly float Scale;

            public Person(Mesh mesh, float look, float scale) => (Mesh, Look, Scale) = (mesh, look, scale);
        }

        /// <summary>De dónde salen los dobles: el modelo de la gente, teñido.</summary>
        internal sealed class Cast
        {
            private readonly string _name;
            private readonly Vector4 _color;
            private readonly Vector4 _glow;
            private readonly bool _plain;
            private readonly Dictionary<int, Mesh> _meshes = new Dictionary<int, Mesh>();
            private CrowdAnimationProfile _profile;
            private Material _material;
            private CrowdLookBook _looks;

            /// <param name="color">Por lo que se multiplica su ropa: por encima de 1, brilla.</param>
            /// <param name="plain">Sin los colores de su ropa: todo él de ese color, como una estatua.</param>
            public Cast(string name, Vector4 color, Vector4 glow, bool plain = false)
            {
                (_name, _color, _glow, _plain) = (name, color, glow, plain);
            }

            public int Falls => Mathf.Max(1, _profile.DeathClipCount);

            /// <summary>La pose de andar tras tantos metros.</summary>
            public float WalkPhase(float walked) => Mathf.Repeat(walked / _profile.CycleDistance, 1f);

            /// <summary>Ver el shader: 0..1 andando; cada caída, 1 + 2 · caída + lo que lleva.</summary>
            public static float FallPhase(int clip, float progress) => 1f + 2f * clip + Mathf.Clamp(progress, 0f, 0.999f);

            public bool Ready()
            {
                if (_profile != null && _material != null)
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
                _material = new Material(_looks != null ? _looks.Colorize(source) : source) { name = _name };
                if (_plain)
                {
                    _material.SetTexture("_BaseMap", Texture2D.whiteTexture);
                }

                _material.SetVector("_BaseColor", _color); // SetVector: valores tal cual, también por encima de 1.
                _material.SetVector("_EmissionColor", _glow);
                return true;
            }

            public Person Of(Entity agent)
            {
                Mesh all = _profile.HasNearLevel ? _profile.NearMesh : _profile.Mesh;
                float scale = Mathf.Max(0.3f, CrowdCommands.GetAgentScale(agent));
                if (_looks == null)
                {
                    return new Person(all, 0f, scale);
                }

                EntityManager entities = World.DefaultGameObjectInjectionWorld.EntityManager;
                int silhouette = 0;
                float look = 0f;
                if (entities.Exists(agent) && entities.HasComponent<AgentSilhouette>(agent) && entities.HasComponent<AgentLook>(agent))
                {
                    silhouette = entities.GetComponentData<AgentSilhouette>(agent).Index;
                    look = entities.GetComponentData<AgentLook>(agent).Value;
                }

                if (!_meshes.TryGetValue(silhouette, out Mesh mesh))
                {
                    mesh = _meshes[silhouette] = _looks.BuildOne(all, silhouette);
                }

                return new Person(mesh, look, scale);
            }

            public CrowdDouble Build(in Person person)
            {
                var body = new GameObject(_name);
                body.AddComponent<MeshFilter>().sharedMesh = person.Mesh;
                var renderer = body.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = _material;
                return new CrowdDouble(body.transform, renderer, person.Look);
            }
        }
    }
}
