using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>
    /// En qué orden van las mallas que <see cref="CrowdRenderer"/> puede dibujar, cada una con su material: los cuerpos, con
    /// todas las siluetas de un nivel de detalle seguidas, y, para quien hace una acción cerca de la cámara, su cuerpo con
    /// huesos (uno por silueta) y los objetos que puede llevar.
    /// </summary>
    public struct CrowdDrawCatalog
    {
        private int3 _levels; // La primera malla de cada nivel: cerca, media distancia y lejos.
        private int _actingBodies;
        private int _props;
        private FixedList512Bytes<int2> _held; // Por acción, su primera malla de objetos y cuántas tiene.

        /// <summary>¿Se ve lo que hace la gente?</summary>
        public readonly bool HasActions => _held.Length > 0;

        /// <summary>Un cuerpo en un nivel de detalle: <see cref="AgentDetail.Near"/>, <see cref="AgentDetail.Mid"/> o <see cref="AgentDetail.Low"/>.</summary>
        public readonly ushort Body(int level, int silhouette) => (ushort)(_levels[level] + silhouette);

        /// <summary>El cuerpo de quien hace una acción a la vista: sus animaciones solo están en la textura de huesos.</summary>
        public readonly ushort ActingBody(int silhouette) => (ushort)(_actingBodies + silhouette);

        /// <summary>Lo que lleva en esa acción, o <see cref="CrowdDrawable.Nothing"/>.</summary>
        public readonly ushort Prop(in AgentAction action)
        {
            int2 range = _held[(int)action.Current - CrowdActionTable.First];
            return range.y > 0 ? (ushort)(_props + range.x + action.Variant % range.y) : CrowdDrawable.Nothing;
        }

        /// <param name="mesh">La malla de media distancia (<paramref name="material"/>, su material). Las de cerca y lejos salen del perfil, si las tiene.</param>
        public static List<(Mesh Mesh, Material Material)> Create(
            Mesh mesh, Material material, CrowdRenderConfig config, CrowdLookBook looks, out CrowdDrawCatalog catalog)
        {
            var draws = new List<(Mesh, Material)>();
            Material bones = looks?.BoneMaterial != null ? looks.Colorize(looks.BoneMaterial) : null;

            int AddLevel(Mesh levelMesh, Material levelMaterial)
            {
                int first = draws.Count;
                if (looks == null)
                {
                    draws.Add((levelMesh, levelMaterial));
                    return first;
                }

                Material colored = looks.Colorize(levelMaterial);
                Mesh[] bodies = looks.BuildLevel(levelMesh);
                for (int i = 0; i < bodies.Length; i++)
                {
                    draws.Add((bodies[i], i < looks.FirstCameo ? colored : bones)); // Un cameo es igual en todos los niveles.
                }

                return first;
            }

            CrowdAnimationProfile profile = config.AnimationProfile;
            int mid = AddLevel(mesh, material);
            catalog = new CrowdDrawCatalog
            {
                _levels = new int3(
                    config.UsesNearDetail ? AddLevel(profile.NearMesh, profile.NearMaterial) : mid,
                    mid,
                    config.UsesLowDetail ? AddLevel(profile.LowMesh, profile.LowMaterial) : mid),
            };

            CrowdPropSet props = looks?.Props;
            if (props != null)
            {
                catalog._actingBodies = draws.Count;
                foreach (Mesh body in looks.BuildActionLevel(mesh.bounds))
                {
                    draws.Add((body, bones));
                }

                catalog._props = draws.Count;
                foreach (Mesh held in props.Held)
                {
                    draws.Add((held, props.Material));
                }

                for (int i = 0; i < CrowdActionTable.Count; i++)
                {
                    catalog._held.Add(new int2(props.Range(i).x, props.Range(i).y));
                }
            }

            return draws;
        }
    }
}
