using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GranVia.Crowd;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace GranVia.EditorTools.Animation
{
    /// <summary>Parámetros de un horneado VAT.</summary>
    [Serializable]
    public sealed class CrowdVatBakeSettings
    {
        public GameObject model;
        public AnimationClip clip;

        [Tooltip("Opcional: clips de muerte (hasta 4). Cada peatón usa uno al azar: se reproduce una vez y se queda tumbado.")]
        public List<AnimationClip> deathClips = new List<AnimationClip>();

        /// <summary>Clips de muerte válidos, sin huecos ni repetidos, como mucho <see cref="CrowdVatBaker.MaxDeathClips"/>.</summary>
        public List<AnimationClip> ValidDeathClips =>
            (deathClips ?? new List<AnimationClip>()).Where(clip => clip != null).Distinct().Take(CrowdVatBaker.MaxDeathClips).ToList();

        [Min(1)] public int framesPerSecond = 30;
        [Min(0.1f)] public float targetHeight = 1.75f;
        [Min(50)] public int targetTriangles = 2500;
        public Color baseColor = new Color(0.93f, 0.93f, 0.94f);
        public string outputFolder = "Assets/_Project/Art/Baked";
    }

    /// <summary>
    /// Convierte un personaje con SkinnedMeshRenderer y un clip de animación en cíclico en:
    ///  - una malla estática reducida (pose de reposo, índice de vértice en la UV0, pivote en los pies),
    ///  - dos texturas VAT (posiciones y normales por vértice y fotograma),
    ///  - un material con el shader "GranVia/Crowd Vertex Animation",
    ///  - un <see cref="CrowdAnimationProfile"/> que lo agrupa todo, con la distancia de zancada medida.
    /// </summary>
    public static class CrowdVatBaker
    {
        private const string ShaderName = "GranVia/Crowd Vertex Animation";

        /// <summary>Máximo de animaciones de muerte por modelo (el shader las guarda en un float4).</summary>
        public const int MaxDeathClips = 4;
        private const int MaxTextureWidth = 2048;
        private const int MaxTextureHeight = 16384;
        private const int BoneKeyStride = 100000;

        /// <summary>Por debajo de esta fracción de la altura se considera que un vértice está apoyado en el suelo.</summary>
        private const float FootContactHeightFraction = 0.04f;
        private const int MinFootSamplesPerFrame = 3;
        private const float FallbackWalkSpeed = 1.3f;

        /// <summary>Avance por ciclo, en fracción de la altura, a partir del cual se considera que el clip trae root motion.</summary>
        private const float RootMotionThresholdFraction = 0.1f;

        public static CrowdAnimationProfile Bake(CrowdVatBakeSettings settings)
        {
            Validate(settings);

            int walkFrameCount = Mathf.Max(2, Mathf.RoundToInt(settings.clip.length * settings.framesPerSecond));
            SampleAnimation(settings, settings.clip, walkFrameCount, true,
                out Vector3[][] walkFrames, out int[] triangles, out int[] clusterKeys);

            // Los clips de muerte van uno tras otro a continuación del de andar, en la misma textura.
            List<AnimationClip> deathClips = settings.ValidDeathClips;
            var deathStartFrames = new Vector4();
            var deathFrameCounts = new Vector4();
            var deathDurations = new float[deathClips.Count];
            var allFrames = new List<Vector3[]>(walkFrames);
            for (int d = 0; d < deathClips.Count; d++)
            {
                AnimationClip deathClip = deathClips[d];
                int deathFrameCount = Mathf.Max(2, Mathf.RoundToInt(deathClip.length * settings.framesPerSecond));
                SampleAnimation(settings, deathClip, deathFrameCount, false, out Vector3[][] deathFrames, out _, out _);
                deathStartFrames[d] = allFrames.Count;
                deathFrameCounts[d] = deathFrameCount;
                deathDurations[d] = deathClip.length;
                allFrames.AddRange(deathFrames);
            }

            Vector3[][] framePositions = allFrames.ToArray();

            int frameCount = framePositions.Length;
            // La altura se mide solo con el andar: las muertes pueden levantar los brazos o acabar más abajo.
            NormalizeToFeet(framePositions, walkFrames, settings.targetHeight);

            // Solo el andar debe ser en el sitio; la muerte conserva su desplazamiento (cae hacia atrás, de lado...).
            float rootMotionDistance = RemoveRootMotion(walkFrames, settings.targetHeight);

            VatMeshSimplifier.Result simplified = VatMeshSimplifier.Simplify(
                framePositions[0], triangles, clusterKeys, settings.targetTriangles);

            int vertexCount = simplified.VertexCount;
            var positions = new Vector3[frameCount][];
            var normals = new Vector3[frameCount][];
            for (int f = 0; f < frameCount; f++)
            {
                positions[f] = simplified.Gather(framePositions[f]);
                normals[f] = ComputeNormals(positions[f], simplified.Triangles);
            }

            // Si el clip traía desplazamiento, lo que avanzaba en un ciclo es justo la zancada.
            float cycleDistance = rootMotionDistance > 0f
                ? rootMotionDistance
                : EstimateCycleDistance(positions.Take(walkFrameCount).ToArray(), settings.targetHeight, settings.clip.length);

            string folder = EnsureOutputFolder(settings);
            string baseName = settings.model.name;

            Texture2D positionTexture = CreateVatTexture(positions, out int textureWidth, out int rowsPerFrame);
            Texture2D normalTexture = CreateVatTexture(normals, out _, out _);
            positionTexture.name = baseName + "_VatPositions";
            normalTexture.name = baseName + "_VatNormals";
            positionTexture = SaveAsset(positionTexture, $"{folder}/{positionTexture.name}.asset");
            normalTexture = SaveAsset(normalTexture, $"{folder}/{normalTexture.name}.asset");

            Mesh mesh = SaveAsset(BuildMesh(baseName, positions, normals[0], simplified.Triangles), $"{folder}/{baseName}_Crowd.asset");

            var material = new Material(Shader.Find(ShaderName)) { name = baseName + "_Crowd" };
            material.SetColor("_BaseColor", settings.baseColor);
            material.SetTexture("_VatPositionTex", positionTexture);
            material.SetTexture("_VatNormalTex", normalTexture);
            material.SetFloat("_VatFrameCount", walkFrameCount);
            material.SetFloat("_VatDeathClipCount", deathClips.Count);
            material.SetVector("_VatDeathStartFrames", deathStartFrames);
            material.SetVector("_VatDeathFrameCounts", deathFrameCounts);
            material.SetFloat("_VatTextureWidth", textureWidth);
            material.SetFloat("_VatRowsPerFrame", rowsPerFrame);
            material = SaveAsset(material, $"{folder}/{material.name}.mat");

            string profilePath = $"{folder}/{baseName}_AnimationProfile.asset";
            var profile = AssetDatabase.LoadAssetAtPath<CrowdAnimationProfile>(profilePath);
            if (profile == null)
            {
                profile = SaveAsset(ScriptableObject.CreateInstance<CrowdAnimationProfile>(), profilePath);
            }

            profile.EditorAssign(mesh, material, cycleDistance, settings.clip.length, walkFrameCount, deathDurations);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            Debug.Log($"VAT horneado: {vertexCount} vértices, {simplified.TriangleCount} triángulos, " +
                      $"{walkFrameCount} fotogramas de andar, {deathClips.Count} muertes ({frameCount - walkFrameCount} fotogramas), zancada {cycleDistance:0.00} m/ciclo → {profilePath}", profile);
            return profile;
        }

        // ---------------------------------------------------------------- Muestreo

        private static void SampleAnimation(
            CrowdVatBakeSettings settings, AnimationClip clip, int frameCount, bool loop,
            out Vector3[][] framePositions, out int[] triangles, out int[] clusterKeys)
        {
            GameObject instance = Object.Instantiate(settings.model);
            instance.hideFlags = HideFlags.HideAndDontSave;
            instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            var bakedMesh = new Mesh();
            AnimationMode.StartAnimationMode();
            try
            {
                SkinnedMeshRenderer[] renderers = instance.GetComponentsInChildren<SkinnedMeshRenderer>();
                if (renderers.Length == 0)
                {
                    throw new InvalidOperationException($"'{settings.model.name}' no tiene ningún SkinnedMeshRenderer.");
                }

                BuildTopology(renderers, out triangles, out clusterKeys, out int totalVertices);

                framePositions = new Vector3[frameCount][];
                var vertexBuffer = new List<Vector3>();
                for (int f = 0; f < frameCount; f++)
                {
                    // En bucle el último fotograma no se repite (vuelve al primero); sin bucle se incluye el final.
                    float time = loop
                        ? clip.length * f / frameCount
                        : clip.length * f / Mathf.Max(frameCount - 1, 1);
                    AnimationMode.BeginSampling();
                    AnimationMode.SampleAnimationClip(instance, clip, time);
                    AnimationMode.EndSampling();

                    var positions = new Vector3[totalVertices];
                    int offset = 0;
                    foreach (SkinnedMeshRenderer skinnedRenderer in renderers)
                    {
                        skinnedRenderer.BakeMesh(bakedMesh, true);
                        bakedMesh.GetVertices(vertexBuffer);
                        Matrix4x4 toWorld = Matrix4x4.TRS(
                            skinnedRenderer.transform.position, skinnedRenderer.transform.rotation, Vector3.one);
                        for (int v = 0; v < vertexBuffer.Count; v++)
                        {
                            positions[offset + v] = toWorld.MultiplyPoint3x4(vertexBuffer[v]);
                        }

                        offset += vertexBuffer.Count;
                    }

                    framePositions[f] = positions;
                }
            }
            finally
            {
                AnimationMode.StopAnimationMode();
                Object.DestroyImmediate(bakedMesh);
                Object.DestroyImmediate(instance);
            }
        }

        /// <summary>
        /// Une los triángulos de todas las mallas y calcula la clave de agrupamiento: el hueso dominante
        /// por su nombre, común a todas las mallas (cuerpo, ropa, pelo...). Así la ropa y el cuerpo de
        /// debajo se simplifican juntos y no se atraviesan.
        /// </summary>
        private static void BuildTopology(
            SkinnedMeshRenderer[] renderers, out int[] triangles, out int[] clusterKeys, out int totalVertices)
        {
            var allTriangles = new List<int>();
            var keys = new List<int>();
            int offset = 0;

            for (int r = 0; r < renderers.Length; r++)
            {
                Mesh source = renderers[r].sharedMesh;
                Transform[] bones = renderers[r].bones;
                BoneWeight[] weights = source.boneWeights;
                for (int v = 0; v < source.vertexCount; v++)
                {
                    int dominantBone = weights.Length == source.vertexCount ? weights[v].boneIndex0 : -1;
                    Transform bone = dominantBone >= 0 && dominantBone < bones.Length ? bones[dominantBone] : null;
                    keys.Add(bone != null ? StableHash(bone.name) : r * BoneKeyStride + dominantBone);
                }

                for (int s = 0; s < source.subMeshCount; s++)
                {
                    foreach (int index in source.GetTriangles(s))
                    {
                        allTriangles.Add(offset + index);
                    }
                }

                offset += source.vertexCount;
            }

            triangles = allTriangles.ToArray();
            clusterKeys = keys.ToArray();
            totalVertices = offset;
        }

        /// <summary>Escala a la altura objetivo, apoya los pies en y = 0 y centra en XZ (mismo ajuste en todos los fotogramas).</summary>
        private static void NormalizeToFeet(Vector3[][] framePositions, Vector3[][] referenceFrames, float targetHeight)
        {
            float minY = float.MaxValue;
            float maxY = float.MinValue;
            foreach (Vector3[] frame in referenceFrames)
            {
                foreach (Vector3 p in frame)
                {
                    minY = Mathf.Min(minY, p.y);
                    maxY = Mathf.Max(maxY, p.y);
                }
            }

            Bounds restBounds = BoundsOf(framePositions[0]);
            float scale = targetHeight / Mathf.Max(maxY - minY, 1e-4f);
            var origin = new Vector3(restBounds.center.x, minY, restBounds.center.z);

            foreach (Vector3[] frame in framePositions)
            {
                for (int i = 0; i < frame.Length; i++)
                {
                    frame[i] = (frame[i] - origin) * scale;
                }
            }
        }

        /// <summary>
        /// Quita el avance horizontal de los clips con desplazamiento (root motion, p. ej. un "Walking"
        /// de Mixamo sin "In Place"). Si no, el cuerpo avanza durante el ciclo y vuelve de golpe al
        /// origen al repetirse: los peatones irían a saltos. Ajusta una recta al centro de cada
        /// fotograma y la resta, así se conserva el balanceo natural. Devuelve el avance por ciclo,
        /// o 0 si el clip ya era en el sitio.
        /// </summary>
        private static float RemoveRootMotion(Vector3[][] framePositions, float targetHeight)
        {
            int frameCount = framePositions.Length;
            var centers = new Vector2[frameCount];
            for (int f = 0; f < frameCount; f++)
            {
                Vector3 sum = Vector3.zero;
                foreach (Vector3 p in framePositions[f])
                {
                    sum += p;
                }

                sum /= Mathf.Max(framePositions[f].Length, 1);
                centers[f] = new Vector2(sum.x, sum.z);
            }

            // Pendiente por mínimos cuadrados del centro frente al número de fotograma.
            float meanFrame = (frameCount - 1) * 0.5f;
            Vector2 meanCenter = Vector2.zero;
            foreach (Vector2 c in centers)
            {
                meanCenter += c;
            }

            meanCenter /= frameCount;
            Vector2 covariance = Vector2.zero;
            float variance = 0f;
            for (int f = 0; f < frameCount; f++)
            {
                float d = f - meanFrame;
                covariance += d * (centers[f] - meanCenter);
                variance += d * d;
            }

            Vector2 driftPerFrame = covariance / Mathf.Max(variance, 1e-6f);
            float cycleDrift = driftPerFrame.magnitude * frameCount;
            if (cycleDrift < targetHeight * RootMotionThresholdFraction)
            {
                return 0f;
            }

            for (int f = 0; f < frameCount; f++)
            {
                var shift = new Vector3(driftPerFrame.x * f, 0f, driftPerFrame.y * f);
                Vector3[] frame = framePositions[f];
                for (int i = 0; i < frame.Length; i++)
                {
                    frame[i] -= shift;
                }
            }

            Debug.Log($"El clip tenía desplazamiento ({cycleDrift:0.00} m/ciclo): eliminado para que la animación sea en el sitio.");
            return cycleDrift;
        }

        /// <summary>
        /// Mide cuánto "avanzaría" el personaje en un ciclo: en una animación en el sitio, el pie
        /// apoyado se desliza hacia atrás a la velocidad de la marcha. Así los pasos encajan con la
        /// velocidad simulada y no patinan.
        /// </summary>
        private static float EstimateCycleDistance(Vector3[][] positions, float height, float clipLength)
        {
            float contactHeight = height * FootContactHeightFraction;
            int frameCount = positions.Length;
            float total = 0f;
            int framesWithContact = 0;
            var displacements = new List<float>();

            for (int f = 0; f < frameCount; f++)
            {
                Vector3[] current = positions[f];
                Vector3[] next = positions[(f + 1) % frameCount];
                displacements.Clear();
                for (int v = 0; v < current.Length; v++)
                {
                    if (current[v].y < contactHeight && next[v].y < contactHeight)
                    {
                        displacements.Add(next[v].z - current[v].z);
                    }
                }

                if (displacements.Count >= MinFootSamplesPerFrame)
                {
                    displacements.Sort();
                    total += Mathf.Abs(displacements[displacements.Count / 2]);
                    framesWithContact++;
                }
            }

            float fallback = FallbackWalkSpeed * clipLength;
            if (framesWithContact < frameCount / 2)
            {
                Debug.LogWarning($"No se pudo medir la zancada; se usa {fallback:0.00} m/ciclo. Ajústala en el perfil si los pies patinan.");
                return fallback;
            }

            // Escala los fotogramas medidos al ciclo completo.
            return total * frameCount / framesWithContact;
        }

        // ---------------------------------------------------------------- Salida

        private static Texture2D CreateVatTexture(Vector3[][] frames, out int width, out int rowsPerFrame)
        {
            int vertexCount = frames[0].Length;
            width = Mathf.Min(vertexCount, MaxTextureWidth);
            rowsPerFrame = Mathf.CeilToInt((float)vertexCount / width);
            int height = frames.Length * rowsPerFrame;
            if (height > MaxTextureHeight)
            {
                throw new InvalidOperationException(
                    $"La textura VAT necesita {height} filas (máx. {MaxTextureHeight}). Reduce triángulos o fotogramas por segundo.");
            }

            var pixels = new Color[width * height];
            for (int f = 0; f < frames.Length; f++)
            {
                for (int v = 0; v < vertexCount; v++)
                {
                    Vector3 value = frames[f][v];
                    int x = v % width;
                    int y = f * rowsPerFrame + v / width;
                    pixels[y * width + x] = new Color(value.x, value.y, value.z, 1f);
                }
            }

            var texture = new Texture2D(width, height, TextureFormat.RGBAHalf, false, true)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            texture.SetPixels(pixels);
            texture.Apply(false, false);
            return texture;
        }

        private static Mesh BuildMesh(string baseName, Vector3[][] positions, Vector3[] restNormals, int[] triangles)
        {
            int vertexCount = positions[0].Length;
            var vertexIndices = new Vector2[vertexCount];
            for (int i = 0; i < vertexCount; i++)
            {
                vertexIndices[i] = new Vector2(i, 0f);
            }

            var mesh = new Mesh
            {
                name = baseName + "_Crowd",
                indexFormat = vertexCount > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16,
            };
            mesh.SetVertices(positions[0]);
            mesh.SetNormals(restNormals);
            mesh.SetUVs(0, vertexIndices);
            mesh.SetTriangles(triangles, 0, false);

            // Los límites deben cubrir todos los fotogramas o el culling recortaría brazos y piernas.
            Bounds bounds = BoundsOf(positions[0]);
            foreach (Vector3[] frame in positions)
            {
                bounds.Encapsulate(BoundsOf(frame));
            }

            bounds.Expand(0.05f);
            mesh.bounds = bounds;
            return mesh;
        }

        private static Vector3[] ComputeNormals(Vector3[] positions, int[] triangles)
        {
            var mesh = new Mesh { indexFormat = positions.Length > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            try
            {
                mesh.SetVertices(positions);
                mesh.SetTriangles(triangles, 0, false);
                mesh.RecalculateNormals();
                Vector3[] normals = mesh.normals;

                // Vértices que solo pertenecen a triángulos degenerados quedan con normal nula:
                // se sustituye por la dirección horizontal desde el eje del cuerpo.
                for (int i = 0; i < normals.Length; i++)
                {
                    if (normals[i].sqrMagnitude < 1e-8f || float.IsNaN(normals[i].x))
                    {
                        var outward = new Vector3(positions[i].x, 0f, positions[i].z);
                        normals[i] = outward.sqrMagnitude > 1e-8f ? outward.normalized : Vector3.up;
                    }
                }

                return normals;
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        /// <summary>Hash de texto estable entre sesiones (string.GetHashCode no lo es).</summary>
        private static int StableHash(string text)
        {
            unchecked
            {
                int hash = (int)2166136261;
                foreach (char c in text)
                {
                    hash = (hash ^ c) * 16777619;
                }

                return hash;
            }
        }

        private static Bounds BoundsOf(Vector3[] points)
        {
            var bounds = new Bounds(points[0], Vector3.zero);
            foreach (Vector3 p in points)
            {
                bounds.Encapsulate(p);
            }

            return bounds;
        }

        /// <summary>Crea o reemplaza el asset en la ruta y devuelve la instancia persistida.</summary>
        private static void CopyMesh(Mesh source, Mesh target)
        {
            var uvs = new List<Vector2>();
            source.GetUVs(0, uvs);
            target.Clear();
            target.name = source.name;
            target.indexFormat = source.indexFormat;
            target.SetVertices(source.vertices);
            target.SetNormals(source.normals);
            target.SetUVs(0, uvs);
            target.SetTriangles(source.triangles, 0, false);
            target.bounds = source.bounds;
        }

        private static T SaveAsset<T>(T asset, string path) where T : Object
        {
            T existing = AssetDatabase.LoadAssetAtPath<T>(path);
            // Malla y texturas se actualizan con su propia API: CopySerialized cambia el asset pero no lo
            // que ya está cargado en la GPU, y el shader leería la malla nueva con la animación vieja
            // (o al revés): peatones rotos, con pinchos, hasta reiniciar Unity.
            if (existing is Mesh targetMesh && asset is Mesh sourceMesh)
            {
                CopyMesh(sourceMesh, targetMesh);
                Object.DestroyImmediate(asset);
                EditorUtility.SetDirty(existing);
                return existing;
            }

            if (existing is Texture2D targetTexture && asset is Texture2D sourceTexture)
            {
                targetTexture.Reinitialize(sourceTexture.width, sourceTexture.height, sourceTexture.format, false);
                targetTexture.SetPixelData(sourceTexture.GetRawTextureData<byte>(), 0);
                targetTexture.filterMode = sourceTexture.filterMode;
                targetTexture.wrapMode = sourceTexture.wrapMode;
                targetTexture.Apply(false, false);
                Object.DestroyImmediate(asset);
                EditorUtility.SetDirty(existing);
                return existing;
            }

            if (existing != null && !(existing is ScriptableObject))
            {
                EditorUtility.CopySerialized(asset, existing);
                Object.DestroyImmediate(asset);
                EditorUtility.SetDirty(existing);
                return existing;
            }

            AssetDatabase.CreateAsset(asset, path);
            return AssetDatabase.LoadAssetAtPath<T>(path);
        }

        private static string EnsureOutputFolder(CrowdVatBakeSettings settings)
        {
            string folder = $"{settings.outputFolder.TrimEnd('/')}/{settings.model.name}";
            Directory.CreateDirectory(folder);
            AssetDatabase.Refresh();
            return folder;
        }

        private static void Validate(CrowdVatBakeSettings settings)
        {
            if (settings.model == null)
            {
                throw new ArgumentException("Falta el modelo.");
            }

            if (settings.clip == null)
            {
                throw new ArgumentException("Falta el clip de animación.");
            }

            if (Shader.Find(ShaderName) == null)
            {
                throw new InvalidOperationException($"No se encuentra el shader '{ShaderName}'.");
            }
        }
    }
}
