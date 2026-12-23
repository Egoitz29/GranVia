using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>
    /// Cómo queda tumbado el cuerpo al final de cada animación de muerte horneada: dónde, hacia dónde apunta la cabeza y si
    /// mira al cielo. Con eso, un muerto que cede su ragdoll se queda en una de esas posturas, apoyado en el suelo y orientado
    /// como estaba. Se lee de la textura una vez, al cargar.
    /// </summary>
    public struct CrowdLyingPoses
    {
        public int Count;

        /// <summary>Centro del cuerpo respecto al pivote, a escala 1.</summary>
        public float4 X;
        public float4 Z;

        /// <summary>Dirección (XZ) de los pies a la cabeza.</summary>
        public float4 HeadX;
        public float4 HeadZ;

        /// <summary>Altura de lo más bajo del cuerpo: lo que hay que bajarlo para que toque el suelo.</summary>
        public float4 Bottom;

        public bool4 FaceUp;

        public readonly float3 Center(int clip) => new float3(X[clip], 0f, Z[clip]);
        public readonly float3 Head(int clip) => new float3(HeadX[clip], 0f, HeadZ[clip]);

        /// <summary>Una postura boca arriba o boca abajo, como estaba; si hay varias, según <paramref name="seed"/>.</summary>
        public readonly int Pick(bool faceUp, uint seed)
        {
            int matching = 0;
            for (int i = 0; i < Count; i++)
            {
                matching += FaceUp[i] == faceUp ? 1 : 0;
            }

            if (matching == 0)
            {
                return (int)(seed % (uint)Count);
            }

            int turn = (int)(seed % (uint)matching);
            for (int i = 0; i < Count; i++)
            {
                if (FaceUp[i] == faceUp && turn-- == 0)
                {
                    return i;
                }
            }

            return 0;
        }

        /// <summary>Las del perfil, o ninguna (<see cref="Count"/> = 0) si no tiene animaciones de muerte legibles.</summary>
        public static CrowdLyingPoses Read(CrowdAnimationProfile profile)
        {
            var poses = new CrowdLyingPoses();
            Material material = profile == null ? null : profile.HasLowLevel ? profile.LowMaterial : profile.Material;
            var texture = material != null ? material.GetTexture("_VatPositionTex") as Texture2D : null;
            if (texture == null || !texture.isReadable)
            {
                return poses;
            }

            var sites = new HashSet<int>(); // Los vértices repetidos comparten sitio en la textura (UV0.x, ver CrowdVatBaker).
            foreach (Vector2 vertex in (profile.HasLowLevel ? profile.LowMesh : profile.Mesh).uv)
            {
                sites.Add((int)vertex.x);
            }

            int frameSize = (int)material.GetFloat("_VatRowsPerFrame") * texture.width;
            Vector4 starts = material.GetVector("_VatDeathStartFrames");
            Vector4 counts = material.GetVector("_VatDeathFrameCounts");
            NativeArray<half4> texels = texture.GetPixelData<half4>(0);
            poses.Count = math.min(profile.DeathClipCount, 4);
            for (int clip = 0; clip < poses.Count; clip++)
            {
                int first = (int)starts[clip] * frameSize;
                int last = first + (math.max((int)counts[clip], 1) - 1) * frameSize;
                float bottom = float.MaxValue, top = float.MinValue, lowest = float.MaxValue;
                float middleZ = 0f;
                foreach (int site in sites)
                {
                    float3 standing = ((float4)texels[first + site]).xyz;
                    bottom = math.min(bottom, standing.y);
                    top = math.max(top, standing.y);
                    middleZ += standing.z / sites.Count;
                    lowest = math.min(lowest, ((float4)texels[last + site]).y);
                }

                // De pie (primer fotograma) se sabe qué es cabeza, qué son pies y qué es pecho o espalda.
                float3 head = float3.zero, feet = float3.zero;
                float front = 0f, back = 0f;
                int heads = 0, feets = 0, fronts = 0, backs = 0;
                foreach (int site in sites)
                {
                    float3 standing = ((float4)texels[first + site]).xyz;
                    float3 lying = ((float4)texels[last + site]).xyz;
                    float height = math.unlerp(bottom, top, standing.y);
                    if (height > 0.8f)
                    {
                        head += lying;
                        heads++;
                    }
                    else if (height < 0.12f)
                    {
                        feet += lying;
                        feets++;
                    }
                    else if (height > 0.5f && height < 0.75f)
                    {
                        bool ahead = standing.z > middleZ;
                        front += ahead ? lying.y : 0f;
                        back += ahead ? 0f : lying.y;
                        fronts += ahead ? 1 : 0;
                        backs += ahead ? 0 : 1;
                    }
                }

                head /= math.max(heads, 1);
                feet /= math.max(feets, 1);
                float3 middle = 0.5f * (head + feet);
                float2 along = math.normalizesafe((head - feet).xz, new float2(0f, 1f));
                poses.X[clip] = middle.x;
                poses.Z[clip] = middle.z;
                poses.HeadX[clip] = along.x;
                poses.HeadZ[clip] = along.y;
                poses.Bottom[clip] = lowest;
                poses.FaceUp[clip] = front / math.max(fronts, 1) > back / math.max(backs, 1);
            }

            return poses;
        }
    }
}
