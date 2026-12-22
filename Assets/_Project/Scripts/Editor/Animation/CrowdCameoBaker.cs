using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GranVia.Crowd;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GranVia.EditorTools.Animation
{
    /// <summary>
    /// Prepara la animación de los cameos (<see cref="CrowdCameo"/>). Sus piezas no van en las texturas VAT de la multitud:
    /// solo hay uno de cada y ocuparían más que el resto de la gente junta. En su lugar se guarda, en cada fotograma, la
    /// matriz de cada mezcla de huesos distinta (tres texels), y el shader (_CROWD_BONES) mueve con ella la malla con
    /// huesos del ropero. Los fotogramas y el ajuste son los de <see cref="CrowdVatBaker"/>, así que andan y caen igual.
    /// </summary>
    public static class CrowdCameoBaker
    {
        private const int TexelsPerMatrix = 3;

        public static void Bake(CrowdVatBakeSettings settings, CrowdAnimationProfile profile)
        {
            CrowdWardrobe wardrobe = profile.Wardrobe;
            if (wardrobe == null || wardrobe.SkinnedMesh == null || profile.NearMaterial == null)
            {
                return;
            }

            Mesh mesh = wardrobe.SkinnedMesh;
            BoneWeight[] blends = AssignBlends(mesh);
            string folder = Path.GetDirectoryName(AssetDatabase.GetAssetPath(profile)).Replace('\\', '/');

            // Las acciones de la gente van detrás de los gestos, con unas columnas más para los objetos que llevan.
            CrowdPropBaker props = CrowdPropBaker.Load(Path.GetDirectoryName(AssetDatabase.GetAssetPath(settings.model)).Replace('\\', '/'));
            List<Matrix4x4[]> frames = SampleBlends(settings, profile, wardrobe, mesh.bindposes, blends, props, out int sharedFrames);
            string name = settings.model.name + "_Cameo";
            Texture2D texture = CrowdVatBaker.SaveAsset(CreateTexture(frames, name + "_Bones"), $"{folder}/{name}_Bones.asset");

            // El material de cerca, con la textura de huesos en el sitio de la de posiciones.
            var material = new Material(profile.NearMaterial) { name = name + "_Crowd" };
            material.EnableKeyword("_CROWD_BONES");
            material.SetTexture("_VatPositionTex", texture);
            material.SetTexture("_VatNormalTex", null);
            material.SetFloat("_VatTextureWidth", texture.width);
            material.SetFloat("_VatRowsPerFrame", 1f);
            material = CrowdVatBaker.SaveAsset(material, $"{folder}/{material.name}.mat");

            wardrobe.EditorAssignBoneMaterial(material);
            wardrobe.EditorAssignProps(props?.Save(folder, settings.model.name, material, blends.Length));
            EditorUtility.SetDirty(mesh);
            EditorUtility.SetDirty(wardrobe);
            AssetDatabase.SaveAssets();
            Debug.Log($"Cameos: {blends.Length} mezclas de huesos en {frames.Count} fotogramas ({texture.width}x{texture.height}). " +
                      $"Diferencia máxima con la gente normal: {MaxError(profile, wardrobe, frames, sharedFrames) * 1000f:0.00} mm.");
        }

        /// <summary>Las mezclas de huesos distintas de la malla; deja en su UV2 cuál es la de cada vértice.</summary>
        private static BoneWeight[] AssignBlends(Mesh mesh)
        {
            BoneWeight[] weights = mesh.boneWeights;
            var known = new Dictionary<string, int>();
            var blends = new List<BoneWeight>();
            var indices = new Vector2[weights.Length];
            for (int v = 0; v < weights.Length; v++)
            {
                string key = string.Join(" ", Influences(weights[v])
                    .Select(part => (part.bone, weight: Mathf.RoundToInt(part.weight * 1000f)))
                    .Where(part => part.weight > 0)
                    .OrderBy(part => part.bone)
                    .Select(part => $"{part.bone}:{part.weight}"));
                if (!known.TryGetValue(key, out int blend))
                {
                    blend = blends.Count;
                    known.Add(key, blend);
                    blends.Add(weights[v]);
                }

                indices[v] = new Vector2(blend, 0f);
            }

            if (blends.Count * TexelsPerMatrix > SystemInfo.maxTextureSize)
            {
                throw new InvalidOperationException($"Demasiadas mezclas de huesos distintas para los cameos: {blends.Count}.");
            }

            mesh.SetUVs(2, indices);
            return blends.ToArray();
        }

        private static IEnumerable<(int bone, float weight)> Influences(BoneWeight weight)
        {
            yield return (weight.boneIndex0, weight.weight0);
            yield return (weight.boneIndex1, weight.weight1);
            yield return (weight.boneIndex2, weight.weight2);
            yield return (weight.boneIndex3, weight.weight3);
        }

        /// <summary>La matriz de cada mezcla en cada fotograma, en el mismo orden y con el mismo ajuste que las texturas VAT.</summary>
        private static List<Matrix4x4[]> SampleBlends(CrowdVatBakeSettings settings, CrowdAnimationProfile profile, CrowdWardrobe wardrobe,
            Matrix4x4[] bindposes, BoneWeight[] blends, CrowdPropBaker props, out int sharedFrames)
        {
            float scale = profile.ModelScale;
            Vector3 cycleDrift = profile.ModelDrift * scale;
            Matrix4x4 fit = Matrix4x4.Scale(Vector3.one * scale) * Matrix4x4.Translate(-profile.ModelOrigin);
            int walkFrames = (int)profile.NearMaterial.GetFloat("_VatFrameCount");
            Vector4 deathFrames = profile.NearMaterial.GetVector("_VatDeathFrameCounts");

            var frames = new List<Matrix4x4[]>();
            GameObject instance = Object.Instantiate(settings.model);
            instance.hideFlags = HideFlags.HideAndDontSave;
            instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            AnimationMode.StartAnimationMode();
            try
            {
                Transform[] all = instance.GetComponentsInChildren<Transform>();
                Transform[] bones = wardrobe.EditorBones.Select(name => all.First(bone => bone.name == name)).ToArray();

                void Sample(AnimationClip clip, int count, bool loop, Func<int, Vector3> shift)
                {
                    for (int f = 0; f < count; f++)
                    {
                        AnimationMode.BeginSampling();
                        AnimationMode.SampleAnimationClip(instance, clip, clip.length * f / (loop ? count : Mathf.Max(count - 1, 1)));
                        AnimationMode.EndSampling();
                        Matrix4x4 place = Matrix4x4.Translate(-shift(f)) * fit;
                        Matrix4x4[] skin = bones.Select((bone, b) => place * bone.localToWorldMatrix * bindposes[b]).ToArray();
                        frames.Add(Array.ConvertAll(blends, blend => Mix(skin, blend)));
                    }
                }

                Sample(settings.clip, walkFrames, true, f => cycleDrift * ((float)f / walkFrames));
                List<AnimationClip> deaths = settings.ValidDeathClips;
                for (int d = 0; d < deaths.Count; d++)
                {
                    Sample(deaths[d], (int)deathFrames[d], false, _ => Vector3.zero);
                }

                List<AnimationClip> gestures = settings.gestureClips ?? new List<AnimationClip>();
                for (int g = 0; g < gestures.Count; g++)
                {
                    Sample(gestures[g], CrowdVatBaker.GestureFrames, g != (int)CrowdGesture.SitDown, _ => cycleDrift * AgentAnimationPhase.Stance);
                }

                sharedFrames = frames.Count;
                for (int a = 0; props != null && a < props.Clips.Count; a++)
                {
                    Sample(props.Clips[a], CrowdVatBaker.GestureFrames, true, _ => cycleDrift * AgentAnimationPhase.Stance);
                }

                props?.AppendTo(frames, sharedFrames, Matrix4x4.Translate(-cycleDrift * AgentAnimationPhase.Stance) * fit);
            }
            finally
            {
                AnimationMode.StopAnimationMode();
                Object.DestroyImmediate(instance);
            }

            return frames;
        }

        private static Matrix4x4 Mix(Matrix4x4[] skin, BoneWeight blend)
        {
            var mixed = new Matrix4x4();
            float total = Influences(blend).Sum(part => part.weight);
            foreach ((int bone, float weight) in Influences(blend))
            {
                for (int i = 0; i < 16 && weight > 0f; i++)
                {
                    mixed[i] += skin[bone][i] * (weight / total);
                }
            }

            return mixed;
        }

        /// <summary>Una fila por fotograma y tres texels por mezcla: las tres primeras filas de su matriz.</summary>
        private static Texture2D CreateTexture(List<Matrix4x4[]> frames, string name)
        {
            int width = frames[0].Length * TexelsPerMatrix;
            var pixels = new Vector4[width * frames.Count];
            for (int f = 0; f < frames.Count; f++)
            {
                for (int b = 0; b < frames[f].Length; b++)
                {
                    for (int row = 0; row < TexelsPerMatrix; row++)
                    {
                        pixels[f * width + b * TexelsPerMatrix + row] = frames[f][b].GetRow(row);
                    }
                }
            }

            // Coma flotante entera: con la mitad los cuerpos temblarían medio milímetro.
            var texture = new Texture2D(width, frames.Count, TextureFormat.RGBAFloat, false, true)
            {
                name = name,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            texture.SetPixelData(pixels, 0);
            texture.Apply(false, false);
            return texture;
        }

        /// <summary>Comprobación: las piezas que comparten con la gente deben caer donde las pone la textura VAT de cerca.</summary>
        private static float MaxError(CrowdAnimationProfile profile, CrowdWardrobe wardrobe, List<Matrix4x4[]> frames, int sharedFrames)
        {
            Mesh near = profile.NearMesh;
            Mesh skinned = wardrobe.SkinnedMesh;
            var texture = (Texture2D)profile.NearMaterial.GetTexture("_VatPositionTex");
            int rows = (int)profile.NearMaterial.GetFloat("_VatRowsPerFrame");
            Vector2[] tracks = near.uv;
            Vector2[] blends = skinned.uv3;
            Vector3[] rest = skinned.vertices;
            float error = 0f;
            for (int p = 0; p < near.subMeshCount; p++)
            {
                int[] a = near.GetTriangles(p);
                int[] b = skinned.GetTriangles(p);
                for (int i = 0; i < a.Length && a.Length == b.Length; i += 7)
                {
                    int track = (int)tracks[a[i]].x;
                    for (int f = 0; f < sharedFrames; f += 23)
                    {
                        Color stored = texture.GetPixel(track % texture.width, f * rows + track / texture.width);
                        Vector3 mine = frames[f][(int)blends[b[i]].x].MultiplyPoint3x4(rest[b[i]]);
                        error = Mathf.Max(error, Vector3.Distance(mine, new Vector3(stored.r, stored.g, stored.b)));
                    }
                }
            }

            return error;
        }
    }
}
