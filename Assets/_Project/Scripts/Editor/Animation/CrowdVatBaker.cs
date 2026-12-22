using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GranVia.Crowd;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace GranVia.EditorTools.Animation
{
    /// <summary>Parámetros de un horneado VAT.</summary>
    [Serializable]
    public sealed class CrowdVatBakeSettings
    {
        /// <summary>Altura (m) del peatón de escala 1, con sombrero.</summary>
        public const float DefaultHeight = 1.82f;

        public GameObject model;
        public AnimationClip clip;

        [Tooltip("Opcional: clips de muerte (hasta 4). Cada peatón usa uno al azar: se reproduce una vez y se queda tumbado.")]
        public List<AnimationClip> deathClips = new List<AnimationClip>();

        /// <summary>Clips de muerte válidos, sin huecos ni repetidos, como mucho <see cref="CrowdVatBaker.MaxDeathClips"/>.</summary>
        public List<AnimationClip> ValidDeathClips =>
            (deathClips ?? new List<AnimationClip>()).Where(clip => clip != null).Distinct().Take(CrowdVatBaker.MaxDeathClips).ToList();

        [Tooltip("Opcional: los gestos de quien usa la ciudad, en el orden de CrowdGesture (sentarse, mirar, charlar...).")]
        public List<AnimationClip> gestureClips = new List<AnimationClip>();

        [Min(1)] public int framesPerSecond = 30;
        [Min(0.1f)] public float targetHeight = DefaultHeight;
        [Tooltip("Triángulos de la malla lejana (la mayoría de la multitud).")]
        [Min(50)] public int targetTriangles = 4000;

        [Tooltip("Triángulos de la malla cercana a la cámara. 0 o menos que la lejana = sin nivel cercano.")]
        [Min(0)] public int nearTargetTriangles = 100000;

        [Tooltip("Triángulos de la malla mínima para los peatones muy alejados. 0 o no menos que la lejana = sin nivel mínimo.")]
        [Min(0)] public int lowTargetTriangles = 700;
        [Tooltip("Cada cara con su propia luz (estilo low poly) en lugar de suavizar las aristas. Solo con niveles ya hechos en Blender.")]
        public bool faceted;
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

        /// <summary>Fotogramas de cada gesto. Son movimientos lentos: con estos, interpolados, sobra.</summary>
        internal const int GestureFrames = 32;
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
                out Vector3[][] walkFrames, out int[] triangles, out int[] clusterKeys, out int[] vertexOwners);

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
                SampleAnimation(settings, deathClip, deathFrameCount, false, out Vector3[][] deathFrames, out _, out _, out _);
                deathStartFrames[d] = allFrames.Count;
                deathFrameCounts[d] = deathFrameCount;
                deathDurations[d] = deathClip.length;
                allFrames.AddRange(deathFrames);
            }

            // Y después los gestos, todos con los mismos fotogramas. Solo sentarse no se repite en bucle.
            int gestureStartFrame = allFrames.Count;
            List<AnimationClip> gestureClips = settings.gestureClips ?? new List<AnimationClip>();
            for (int g = 0; g < gestureClips.Count; g++)
            {
                SampleAnimation(settings, gestureClips[g], GestureFrames, g != (int)CrowdGesture.SitDown, out Vector3[][] gestureFrames, out _, out _, out _);
                allFrames.AddRange(gestureFrames);
            }

            Vector3[][] framePositions = allFrames.ToArray();

            ReadyLevel[] ready = FindReadyLevels(settings.model, out string[] pieceNames, out int[] reference);

            // La altura se mide solo con el andar: las muertes pueden levantar los brazos o acabar más abajo.
            NormalizeToFeet(framePositions, walkFrames, reference, settings.targetHeight, out Vector3 modelOrigin, out float modelScale);

            // Solo el andar debe ser en el sitio; la muerte conserva su desplazamiento (cae hacia atrás, de lado...).
            Vector3 cycleDrift = RemoveRootMotion(walkFrames, reference, settings.targetHeight);
            float rootMotionDistance = cycleDrift.magnitude;

            // Los gestos salen del paso en el que se para la gente: se les quita lo que el clip llevaba andado hasta ahí.
            foreach (Vector3[] frame in framePositions.Skip(gestureStartFrame))
            {
                for (int i = 0; i < frame.Length; i++)
                {
                    frame[i] -= cycleDrift * AgentAnimationPhase.Stance;
                }
            }

            if (ready == null)
            {
                triangles = RemoveCoveredTriangles(walkFrames, triangles, vertexOwners, settings.targetHeight);
            }

            string folder = EnsureOutputFolder(settings);
            string baseName = settings.model.name;
            var level = new LevelInput
            {
                Settings = settings,
                FramePositions = framePositions,
                Triangles = triangles,
                ClusterKeys = clusterKeys,
                WalkFrameCount = walkFrameCount,
                DeathClipCount = deathClips.Count,
                DeathStartFrames = deathStartFrames,
                DeathFrameCounts = deathFrameCounts,
                GestureStartFrame = gestureStartFrame,
                GestureFrameCount = gestureClips.Count > 0 ? GestureFrames : 0,
                Folder = folder,
                Atlas = FindAtlas(settings.model),
                Detail = FindDetail(settings.model),
            };

            if (ready != null)
            {
                LevelOutput close = BakeReadyLevel(level, baseName + "_Near", ready[0]);
                LevelOutput middle = BakeReadyLevel(level, baseName, ready[1]);
                LevelOutput distant = BakeReadyLevel(level, baseName + "_Low", ready[2]);
                return SaveProfile(settings, folder, baseName, middle, close, distant, rootMotionDistance, walkFrameCount, deathDurations,
                    modelOrigin, cycleDrift / modelScale, modelScale, pieceNames);
            }

            // Dos niveles de detalle con la misma animación: lejos, malla reducida (decenas de miles en
            // pantalla); cerca de la cámara, casi la malla original.
            LevelOutput far = BakeLevel(level, baseName, settings.targetTriangles);
            // En la malla cercana cada malla (piel, camiseta, pantalón...) se simplifica por separado: con
            // celdas pequeñas, mezclar piel y ropa junto a los bordes abría grietas en mangas y bajos.
            // En la lejana sí se mezclan, porque con celdas grandes separarlas haría que se atravesaran.
            LevelOutput near = default;
            if (settings.nearTargetTriangles > settings.targetTriangles)
            {
                LevelInput nearLevel = level;
                nearLevel.ClusterKeys = new int[clusterKeys.Length];
                for (int v = 0; v < clusterKeys.Length; v++)
                {
                    nearLevel.ClusterKeys[v] = unchecked(clusterKeys[v] * 31 + vertexOwners[v]);
                }

                near = BakeLevel(nearLevel, baseName + "_Near", settings.nearTargetTriangles);
            }

            // Muy lejos, una silueta animada basta: la mayor parte de la multitud se dibuja con esta.
            LevelOutput low = default;
            if (settings.lowTargetTriangles > 0 && settings.lowTargetTriangles < settings.targetTriangles)
            {
                low = BakeLevel(level, baseName + "_Low", settings.lowTargetTriangles);
            }

            return SaveProfile(settings, folder, baseName, far, near, low, rootMotionDistance, walkFrameCount, deathDurations,
                modelOrigin, cycleDrift / modelScale, modelScale, null);
        }

        private static CrowdAnimationProfile SaveProfile(CrowdVatBakeSettings settings, string folder, string baseName,
            in LevelOutput far, in LevelOutput near, in LevelOutput low, float rootMotionDistance, int walkFrameCount, float[] deathDurations,
            Vector3 modelOrigin, Vector3 modelDrift, float modelScale, string[] pieceNames)
        {
            // Si el clip traía desplazamiento, lo que avanzaba en un ciclo es justo la zancada.
            float cycleDistance = rootMotionDistance > 0f
                ? rootMotionDistance
                : EstimateCycleDistance(far.Positions.Take(walkFrameCount).ToArray(), settings.targetHeight, settings.clip.length);

            string profilePath = $"{folder}/{baseName}_AnimationProfile.asset";
            var profile = AssetDatabase.LoadAssetAtPath<CrowdAnimationProfile>(profilePath);
            if (profile == null)
            {
                profile = SaveAsset(ScriptableObject.CreateInstance<CrowdAnimationProfile>(), profilePath);
            }

            profile.EditorAssign(far.Mesh, far.Material, near.Mesh, near.Material, low.Mesh, low.Material,
                cycleDistance, settings.clip.length, walkFrameCount, deathDurations);
            profile.EditorAssignModelFit(modelOrigin, modelDrift, modelScale);
            profile.EditorAssignGestures((settings.gestureClips ?? new List<AnimationClip>()).Select(clip => clip.length).ToArray());
            profile.EditorAssignWardrobe(SaveWardrobe(folder, baseName, pieceNames));
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            Debug.Log($"VAT horneado: lejos {far.TriangleCount} triángulos" +
                      (near.Mesh != null ? $", cerca {near.TriangleCount} triángulos" : "") +
                      (low.Mesh != null ? $", mínimo {low.TriangleCount} triángulos" : "") +
                      $", {walkFrameCount} fotogramas de andar, {deathDurations.Length} muertes, zancada {cycleDistance:0.00} m/ciclo → {profilePath}", profile);
            return profile;
        }

        /// <summary>El ropero del personaje (qué pieza es cada submalla), o null si el modelo no viene por piezas.</summary>
        private static CrowdWardrobe SaveWardrobe(string folder, string baseName, string[] pieceNames)
        {
            if (pieceNames == null)
            {
                return null;
            }

            string path = $"{folder}/{baseName}_Wardrobe.asset";
            var wardrobe = AssetDatabase.LoadAssetAtPath<CrowdWardrobe>(path);
            if (wardrobe == null)
            {
                wardrobe = SaveAsset(ScriptableObject.CreateInstance<CrowdWardrobe>(), path);
            }

            wardrobe.EditorAssignPieces(pieceNames);
            EditorUtility.SetDirty(wardrobe);
            return wardrobe;
        }

        private struct LevelInput
        {
            public CrowdVatBakeSettings Settings;
            public Vector3[][] FramePositions;
            public int[] Triangles;
            public int[] ClusterKeys;
            public int WalkFrameCount;
            public int DeathClipCount;
            public Vector4 DeathStartFrames;
            public Vector4 DeathFrameCounts;
            public int GestureStartFrame;
            public int GestureFrameCount;
            public string Folder;
            public Texture2D Atlas;
            public Texture2D Detail;
        }

        /// <summary>Nivel de detalle hecho en Blender: una parte de los vértices muestreados, con sus UV del atlas.</summary>
        private sealed class ReadyLevel
        {
            /// <summary>Por vértice del nivel, su índice entre todos los muestreados.</summary>
            public int[] Vertices;

            /// <summary>Triángulos de cada submalla: una sola, o una por pieza del ropero (vacía si el nivel no la tiene).</summary>
            public int[][] Submeshes;
            public Vector2[] AtlasUv;

            /// <summary>Por vértice, el primero de su malla que está en el mismo punto: los cortes de UV no deben verse en la luz.</summary>
            public int[] Welded;

            /// <summary>Por piezas: comparte en las texturas VAT los puntos y normales repetidos (ver <see cref="ShareTracks"/>).</summary>
            public bool IsWardrobe;
        }

        /// <summary>Nombres de las mallas de un modelo que ya trae sus niveles de detalle (ver Tools/Blender/Peaton).</summary>
        public static readonly string[] ReadyLevelNames = { "Cerca", "Medio", "Lejos" };

        /// <summary>
        /// Con qué piezas se mide un modelo por piezas: el señor del bombín, igual que el peatón low poly de siempre.
        /// Si se midiera con todas, añadir un sombrero más alto encogería a toda la multitud.
        /// </summary>
        public static readonly string[] ReferencePieces =
            { "Cuerpo_Base", "Sombrero_Bombin", "Torso_Traje", "Piernas_Pantalon", "Zapatos_Zapato" };

        /// <summary>Nombre de la pieza de una malla «Nivel_Hueco_Pieza», o null si no es de ese nivel.</summary>
        public static string PieceName(string meshName, int level)
        {
            string prefix = ReadyLevelNames[level] + "_";
            return meshName.StartsWith(prefix, StringComparison.Ordinal) ? meshName.Substring(prefix.Length) : null;
        }

        /// <summary>Prefijo de las piezas que solo llevan los cameos: no van en las texturas VAT (ver <see cref="CrowdCameoBaker"/>).</summary>
        private const string CameoPrefix = "Cameo_";

        private static string CameoPiece(string meshName) =>
            meshName.StartsWith(CameoPrefix, StringComparison.Ordinal) ? meshName.Substring(CameoPrefix.Length) : null;

        /// <summary>La pieza del ropero de una malla del modelo (la de cerca o la de un cameo), o null si es otro nivel.</summary>
        public static string WardrobePiece(string meshName) => PieceName(meshName, 0) ?? CameoPiece(meshName);

        /// <summary>Las mallas que se guardan vértice a vértice, siempre en el mismo orden.</summary>
        private static SkinnedMeshRenderer[] VatRenderers(GameObject model) =>
            model.GetComponentsInChildren<SkinnedMeshRenderer>().Where(skinned => CameoPiece(skinned.name) == null).ToArray();

        /// <summary>
        /// Los tres niveles del modelo, o null si no los trae y hay que simplificarlo aquí. Si viene por piezas
        /// (Tools/Blender/PeatonVario), cada nivel lleva todas y <paramref name="pieceNames"/> dice cuál es cada submalla.
        /// </summary>
        private static ReadyLevel[] FindReadyLevels(GameObject model, out string[] pieceNames, out int[] reference)
        {
            pieceNames = null;
            reference = null;
            SkinnedMeshRenderer[] renderers = VatRenderers(model); // Mismo orden que en SampleAnimation.
            var offsets = new int[renderers.Length];
            for (int r = 1; r < renderers.Length; r++)
            {
                offsets[r] = offsets[r - 1] + renderers[r - 1].sharedMesh.vertexCount;
            }

            string[] pieces = renderers.Select(skinned => PieceName(skinned.name, 0)).Where(name => name != null).ToArray();
            bool isWardrobe = pieces.Length > 0;
            var levels = new ReadyLevel[ReadyLevelNames.Length];
            for (int l = 0; l < levels.Length; l++)
            {
                // Por cada submalla, el renderer de donde sale (-1 = este nivel no la tiene).
                int[] sources = isWardrobe
                    ? pieces.Select(piece => Array.FindIndex(renderers, skinned => PieceName(skinned.name, l) == piece)).ToArray()
                    : new[] { Array.FindIndex(renderers, skinned => skinned.name == ReadyLevelNames[l]) };
                if (sources.All(source => source < 0))
                {
                    return null;
                }

                var vertices = new List<int>();
                var atlasUv = new List<Vector2>();
                var welded = new List<int>();
                var submeshes = new int[sources.Length][];
                for (int s = 0; s < sources.Length; s++)
                {
                    submeshes[s] = Array.Empty<int>();
                    if (sources[s] < 0)
                    {
                        continue;
                    }

                    Mesh mesh = renderers[sources[s]].sharedMesh;
                    int start = vertices.Count;
                    submeshes[s] = mesh.triangles.Select(index => start + index).ToArray();
                    atlasUv.AddRange(mesh.uv);
                    var first = new Dictionary<Vector3, int>();
                    Vector3[] points = mesh.vertices;
                    for (int v = 0; v < points.Length; v++)
                    {
                        vertices.Add(offsets[sources[s]] + v);
                        if (!first.TryGetValue(points[v], out int same))
                        {
                            same = start + v;
                            first.Add(points[v], same);
                        }

                        welded.Add(same);
                    }
                }

                levels[l] = new ReadyLevel
                {
                    Vertices = vertices.ToArray(),
                    Submeshes = submeshes,
                    AtlasUv = atlasUv.ToArray(),
                    Welded = welded.ToArray(),
                    IsWardrobe = isWardrobe,
                };
            }

            if (isWardrobe)
            {
                // Las de los cameos, detrás y sin triángulos aquí: solo están en la malla con huesos.
                string[] cameoPieces = model.GetComponentsInChildren<SkinnedMeshRenderer>()
                    .Select(skinned => CameoPiece(skinned.name)).Where(name => name != null).ToArray();
                pieceNames = pieces.Concat(cameoPieces).ToArray();
                reference = renderers
                    .SelectMany((skinned, r) => ReferencePieces.Contains(PieceName(skinned.name, 0))
                        ? Enumerable.Range(offsets[r], skinned.sharedMesh.vertexCount)
                        : Enumerable.Empty<int>())
                    .ToArray();
            }

            return levels;
        }

        /// <summary>La textura de color que acompaña al modelo (Modelo_Color.png), si existe.</summary>
        private static Texture2D FindAtlas(GameObject model)
        {
            string path = AssetDatabase.GetAssetPath(model);
            return AssetDatabase.LoadAssetAtPath<Texture2D>($"{Path.GetDirectoryName(path)}/{model.name}_Color.png".Replace('\\', '/'));
        }

        /// <summary>Relieve y brillo del modelo (Modelo_Detail.png), si existe.</summary>
        private static Texture2D FindDetail(GameObject model)
        {
            string path = AssetDatabase.GetAssetPath(model);
            return AssetDatabase.LoadAssetAtPath<Texture2D>($"{Path.GetDirectoryName(path)}/{model.name}_Detail.png".Replace('\\', '/'));
        }

        private static LevelOutput BakeReadyLevel(in LevelInput input, string name, ReadyLevel level)
        {
            int frameCount = input.FramePositions.Length;
            int vertexCount = level.Vertices.Length;
            var positions = new Vector3[frameCount][];
            var normals = new Vector3[frameCount][];
            // Facetado: los vértices ya vienen separados por cara, así que sin soldarlos cada una conserva su normal.
            // La versión más lejana va siempre suave: comparte vértices y es la que dibuja casi toda la multitud.
            int[] welded = input.Settings.faceted && !name.EndsWith("_Low") ? Enumerable.Range(0, vertexCount).ToArray() : level.Welded;
            int[] weldedTriangles = level.Submeshes.SelectMany(triangles => triangles).Select(index => welded[index]).ToArray();
            for (int f = 0; f < frameCount; f++)
            {
                positions[f] = new Vector3[vertexCount];
                for (int v = 0; v < vertexCount; v++)
                {
                    positions[f][v] = input.FramePositions[f][level.Vertices[v]];
                }

                Vector3[] shared = ComputeNormals(positions[f], weldedTriangles);
                normals[f] = new Vector3[vertexCount];
                for (int v = 0; v < vertexCount; v++)
                {
                    normals[f][v] = shared[welded[v]];
                }
            }

            return SaveLevel(input, name, positions, normals, level.Submeshes, level.AtlasUv, level.IsWardrobe);
        }

        private struct LevelOutput
        {
            public Mesh Mesh;
            public Material Material;
            public Vector3[][] Positions;
            public int TriangleCount;
        }

        /// <summary>Simplifica a <paramref name="targetTriangles"/> y guarda malla, texturas VAT y material con ese nombre base.</summary>
        private static LevelOutput BakeLevel(in LevelInput input, string name, int targetTriangles)
        {
            Vector3[][] framePositions = input.FramePositions;
            int frameCount = framePositions.Length;
            VatMeshSimplifier.Result simplified = VatMeshSimplifier.Simplify(
                framePositions[0], input.Triangles, input.ClusterKeys, targetTriangles);

            var positions = new Vector3[frameCount][];
            var normals = new Vector3[frameCount][];
            for (int f = 0; f < frameCount; f++)
            {
                positions[f] = simplified.Gather(framePositions[f]);
                normals[f] = SmoothNormals(
                    simplified.Gather(ComputeNormals(framePositions[f], input.Triangles)),
                    ComputeNormals(positions[f], simplified.Triangles));
            }

            return SaveLevel(input, name, positions, normals, new[] { simplified.Triangles }, null, false);
        }

        private static LevelOutput SaveLevel(in LevelInput input, string name, Vector3[][] positions, Vector3[][] normals,
            int[][] submeshes, Vector2[] atlasUv, bool shareTracks)
        {
            string folder = input.Folder;
            int vertexCount = positions[0].Length;
            var vatIndices = new Vector2[vertexCount];
            Vector3[][] positionTracks = positions;
            Vector3[][] normalTracks = normals;
            if (shareTracks)
            {
                positionTracks = ShareTracks(positions, 1e-5f, out int[] positionTrack);
                normalTracks = ShareTracks(normals, 1f / 256f, out int[] normalTrack);
                for (int v = 0; v < vertexCount; v++)
                {
                    vatIndices[v] = new Vector2(positionTrack[v], normalTrack[v] + 1); // Y = 0: la normal va con la posición.
                }

                Debug.Log($"VAT {name}: {vertexCount} vértices en {positionTracks[0].Length} posiciones y {normalTracks[0].Length} normales.");
            }
            else
            {
                for (int v = 0; v < vertexCount; v++)
                {
                    vatIndices[v] = new Vector2(v, 0f);
                }
            }

            // Las dos texturas con el mismo ancho y las mismas filas por fotograma, que es lo que lee el shader.
            int tracks = Mathf.Max(positionTracks[0].Length, normalTracks[0].Length);
            Texture2D positionTexture = CreateVatTexture(positionTracks, tracks, false, out int textureWidth, out int rowsPerFrame);
            Texture2D normalTexture = CreateVatTexture(normalTracks, tracks, shareTracks, out _, out _);
            positionTexture.name = name + "_VatPositions";
            normalTexture.name = name + "_VatNormals";
            positionTexture = SaveAsset(positionTexture, $"{folder}/{positionTexture.name}.asset");
            normalTexture = SaveAsset(normalTexture, $"{folder}/{normalTexture.name}.asset");

            Mesh mesh = SaveAsset(BuildMesh(name, positions, normals[0], submeshes, vatIndices, atlasUv), $"{folder}/{name}_Crowd.asset");

            var material = new Material(Shader.Find(ShaderName)) { name = name + "_Crowd" };
            // Con atlas el tinte de los vivos es blanco: no apaga nada.
            material.SetColor("_BaseColor", input.Atlas != null ? Color.white : input.Settings.baseColor);
            material.SetTexture("_BaseMap", input.Atlas);
            if (input.Detail != null && name.EndsWith("_Near"))
            {
                // Relieve y brillo, solo en el nivel que se ve de cerca.
                material.SetTexture("_DetailMap", input.Detail);
                material.EnableKeyword("_CROWD_DETAIL");
            }

            if (input.Settings.faceted)
            {
                // El low poly lleva el sombreado de la ciudad (dos tonos, sombras teñidas y borde de tinta).
                material.EnableKeyword("_CROWD_STYLED");
            }

            material.SetTexture("_VatPositionTex", positionTexture);
            material.SetTexture("_VatNormalTex", normalTexture);
            material.SetFloat("_VatFrameCount", input.WalkFrameCount);
            material.SetFloat("_VatDeathClipCount", input.DeathClipCount);
            material.SetVector("_VatDeathStartFrames", input.DeathStartFrames);
            material.SetVector("_VatDeathFrameCounts", input.DeathFrameCounts);
            material.SetFloat("_VatGestureStart", input.GestureStartFrame);
            material.SetFloat("_VatGestureFrames", input.GestureFrameCount);
            material.SetFloat("_VatTextureWidth", textureWidth);
            material.SetFloat("_VatRowsPerFrame", rowsPerFrame);
            material = SaveAsset(material, $"{folder}/{material.name}.mat");

            return new LevelOutput
            {
                Mesh = mesh,
                Material = material,
                Positions = positions,
                TriangleCount = submeshes.Sum(triangles => triangles.Length) / 3,
            };
        }

        /// <summary>
        /// Junta los vértices que hacen lo mismo en todos los fotogramas. Un modelo facetado repite cada punto en varias
        /// caras y cada normal en varios puntos: guardándolos una sola vez caben todas las piezas del ropero en lo que
        /// antes ocupaba un solo peatón.
        /// </summary>
        private static Vector3[][] ShareTracks(Vector3[][] frames, float tolerance, out int[] track)
        {
            int vertexCount = frames[0].Length;
            float inverse = 1f / tolerance;
            track = new int[vertexCount];
            var known = new Dictionary<Hash128, int>();
            var kept = new List<int>();
            for (int v = 0; v < vertexCount; v++)
            {
                var hash = new Hash128();
                foreach (Vector3[] frame in frames)
                {
                    hash.Append(Mathf.RoundToInt(frame[v].x * inverse));
                    hash.Append(Mathf.RoundToInt(frame[v].y * inverse));
                    hash.Append(Mathf.RoundToInt(frame[v].z * inverse));
                }

                if (!known.TryGetValue(hash, out track[v]))
                {
                    track[v] = kept.Count;
                    known.Add(hash, track[v]);
                    kept.Add(v);
                }
            }

            return frames.Select(frame => kept.Select(v => frame[v]).ToArray()).ToArray();
        }

        // ---------------------------------------------------------------- Muestreo

        private static void SampleAnimation(
            CrowdVatBakeSettings settings, AnimationClip clip, int frameCount, bool loop,
            out Vector3[][] framePositions, out int[] triangles, out int[] clusterKeys, out int[] vertexOwners)
        {
            GameObject instance = Object.Instantiate(settings.model);
            instance.hideFlags = HideFlags.HideAndDontSave;
            instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            var bakedMesh = new Mesh();
            AnimationMode.StartAnimationMode();
            try
            {
                SkinnedMeshRenderer[] renderers = VatRenderers(instance);
                if (renderers.Length == 0)
                {
                    throw new InvalidOperationException($"'{settings.model.name}' no tiene ningún SkinnedMeshRenderer.");
                }

                BuildTopology(renderers, out triangles, out clusterKeys, out vertexOwners, out int totalVertices);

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
            SkinnedMeshRenderer[] renderers, out int[] triangles, out int[] clusterKeys, out int[] vertexOwners, out int totalVertices)
        {
            var allTriangles = new List<int>();
            var keys = new List<int>();
            var owners = new List<int>();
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
                    owners.Add(r);
                }

                // Las pestañas son tarjetas finas que al simplificar solo dejan pinchos: sus vértices se
                // conservan (para no descuadrar los índices) pero sin triángulos.
                if (IsSkippedMesh(renderers[r]))
                {
                    offset += source.vertexCount;
                    continue;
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
            vertexOwners = owners.ToArray();
            totalVertices = offset;
        }

        private static bool IsSkippedMesh(SkinnedMeshRenderer skinnedRenderer)
        {
            string name = skinnedRenderer.name.ToLowerInvariant();
            return name.Contains("eyelash") || (skinnedRenderer.sharedMesh != null && skinnedRenderer.sharedMesh.name.ToLowerInvariant().Contains("eyelash"));
        }

        // ---------------------------------------------------------------- Piel tapada por la ropa

        /// <summary>Rayos por triángulo: la normal y cuatro inclinados hacia los lados.</summary>
        private const int CoverRayCount = 5;

        /// <summary>Inclinación de los rayos laterales (tan del ángulo con la normal; 0.6 ≈ 31°).</summary>
        private const float CoverRayTilt = 0.6f;

        private static Vector3 CoverRayOffset(int ray, Vector3 tangent, Vector3 bitangent)
        {
            switch (ray)
            {
                case 1: return tangent;
                case 2: return -tangent;
                case 3: return bitangent;
                default: return -bitangent;
            }
        }

        /// <summary>¿El rayo choca con una superficie de otra malla orientada como <paramref name="normal"/>?</summary>
        private static bool CastAgainstOtherMeshes(
            Vector3 origin, Vector3 direction, float length, Vector3 normal, int owner,
            Vector3[] p, int[] triangles, int[] vertexOwners, Dictionary<Vector3Int, List<int>> grid, float inverseCell,
            HashSet<int> tested)
        {
            Vector3 end = origin + direction * length;
            Vector3Int min = Vector3Int.FloorToInt(Vector3.Min(origin, end) * inverseCell);
            Vector3Int max = Vector3Int.FloorToInt(Vector3.Max(origin, end) * inverseCell);
            tested.Clear();
            for (int x = min.x; x <= max.x; x++)
            for (int y = min.y; y <= max.y; y++)
            for (int z = min.z; z <= max.z; z++)
            {
                if (!grid.TryGetValue(new Vector3Int(x, y, z), out List<int> list))
                {
                    continue;
                }

                foreach (int other in list)
                {
                    if (vertexOwners[triangles[3 * other]] == owner || !tested.Add(other))
                    {
                        continue;
                    }

                    Vector3 oa = p[triangles[3 * other]], ob = p[triangles[3 * other + 1]], oc = p[triangles[3 * other + 2]];
                    Vector3 otherNormal = Vector3.Cross(ob - oa, oc - oa);
                    if (Vector3.Dot(otherNormal, normal) <= 0.3f * otherNormal.magnitude)
                    {
                        continue; // Superficie que no mira hacia el mismo lado: no es ropa encima.
                    }

                    if (RayHitsTriangle(origin, direction, length, oa, ob, oc))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>Distancia máxima, en fracción de la altura, entre la piel y la ropa que la tapa.</summary>
        private const float CoverDistanceFraction = 0.05f;

        /// <summary>
        /// Quita los triángulos tapados por otra malla del personaje (la piel bajo la camiseta, los pies
        /// dentro de los zapatos...). Un triángulo está tapado si, siguiendo su normal, a poca distancia hay
        /// una superficie de otra malla orientada hacia el mismo lado, y eso pasa en todos los fotogramas
        /// de muestra. Sin esto, al simplificar, la piel de debajo se mezcla con la ropa y asoma en manchas.
        /// </summary>
        private static int[] RemoveCoveredTriangles(Vector3[][] frames, int[] triangles, int[] vertexOwners, float height)
        {
            int triangleCount = triangles.Length / 3;
            var covered = new bool[triangleCount];
            for (int t = 0; t < triangleCount; t++)
            {
                covered[t] = true;
            }

            float maxDistance = CoverDistanceFraction * height;
            int[] sampleFrames = { 0, frames.Length / 4, frames.Length / 2, 3 * frames.Length / 4 };
            foreach (int f in sampleFrames.Distinct())
            {
                Vector3[] p = frames[f];
                var grid = new Dictionary<Vector3Int, List<int>>();
                float inverseCell = 1f / maxDistance;
                for (int t = 0; t < triangleCount; t++)
                {
                    Vector3 a = p[triangles[3 * t]], b = p[triangles[3 * t + 1]], c = p[triangles[3 * t + 2]];
                    Vector3Int min = Vector3Int.FloorToInt(Vector3.Min(a, Vector3.Min(b, c)) * inverseCell);
                    Vector3Int max = Vector3Int.FloorToInt(Vector3.Max(a, Vector3.Max(b, c)) * inverseCell);
                    for (int x = min.x; x <= max.x; x++)
                    for (int y = min.y; y <= max.y; y++)
                    for (int z = min.z; z <= max.z; z++)
                    {
                        var cell = new Vector3Int(x, y, z);
                        if (!grid.TryGetValue(cell, out List<int> list))
                        {
                            grid.Add(cell, list = new List<int>());
                        }

                        list.Add(t);
                    }
                }

                var tested = new HashSet<int>();
                for (int t = 0; t < triangleCount; t++)
                {
                    if (!covered[t])
                    {
                        continue;
                    }

                    Vector3 a = p[triangles[3 * t]], b = p[triangles[3 * t + 1]], c = p[triangles[3 * t + 2]];
                    Vector3 normal = Vector3.Cross(b - a, c - a);
                    if (normal.sqrMagnitude < 1e-14f)
                    {
                        continue; // Degenerado: no se decide aquí, lo descartará el simplificador.
                    }

                    normal.Normalize();
                    Vector3 origin = (a + b + c) / 3f + normal * (1e-4f * height);
                    int owner = vertexOwners[triangles[3 * t]];

                    // Tapado solo si la ropa lo cubre en la normal y también en rayos inclinados hacia
                    // los lados: así se conserva la piel junto a los bordes (bajo de la camiseta, mangas),
                    // que se ve de reojo por el hueco; si se quitara, quedaría una raya oscura.
                    Vector3 tangent = Vector3.Cross(normal, Mathf.Abs(normal.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                    Vector3 bitangent = Vector3.Cross(normal, tangent);
                    bool hit = true;
                    for (int r = 0; r < CoverRayCount && hit; r++)
                    {
                        Vector3 direction = r == 0 ? normal : (normal + CoverRayTilt * CoverRayOffset(r, tangent, bitangent)).normalized;
                        float rayLength = maxDistance / Vector3.Dot(direction, normal);
                        hit = CastAgainstOtherMeshes(origin, direction, rayLength, normal, owner, p, triangles, vertexOwners, grid, inverseCell, tested);
                    }

                    covered[t] = hit;
                }
            }

            var kept = new List<int>(triangles.Length);
            for (int t = 0; t < triangleCount; t++)
            {
                if (!covered[t])
                {
                    kept.Add(triangles[3 * t]);
                    kept.Add(triangles[3 * t + 1]);
                    kept.Add(triangles[3 * t + 2]);
                }
            }

            Debug.Log($"VAT: quitados {triangleCount - kept.Count / 3} de {triangleCount} triángulos tapados por la ropa.");
            return kept.ToArray();
        }

        /// <summary>Intersección rayo-triángulo (Möller–Trumbore), por ambas caras, hasta <paramref name="maxDistance"/>.</summary>
        private static bool RayHitsTriangle(Vector3 origin, Vector3 direction, float maxDistance, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 edge1 = b - a;
            Vector3 edge2 = c - a;
            Vector3 pvec = Vector3.Cross(direction, edge2);
            float det = Vector3.Dot(edge1, pvec);
            if (Mathf.Abs(det) < 1e-12f)
            {
                return false;
            }

            float inverseDet = 1f / det;
            Vector3 tvec = origin - a;
            float u = Vector3.Dot(tvec, pvec) * inverseDet;
            if (u < 0f || u > 1f)
            {
                return false;
            }

            Vector3 qvec = Vector3.Cross(tvec, edge1);
            float v = Vector3.Dot(direction, qvec) * inverseDet;
            if (v < 0f || u + v > 1f)
            {
                return false;
            }

            float distance = Vector3.Dot(edge2, qvec) * inverseDet;
            return distance > 0f && distance <= maxDistance;
        }

        /// <summary>Los puntos con los que se mide el modelo (null = todos).</summary>
        private static Vector3[] Pick(Vector3[] frame, int[] reference) =>
            reference == null ? frame : Array.ConvertAll(reference, v => frame[v]);

        /// <summary>Escala a la altura objetivo, apoya los pies en y = 0 y centra en XZ (mismo ajuste en todos los fotogramas).</summary>
        private static void NormalizeToFeet(Vector3[][] framePositions, Vector3[][] referenceFrames, int[] reference, float targetHeight,
            out Vector3 origin, out float scale)
        {
            float minY = float.MaxValue;
            float maxY = float.MinValue;
            foreach (Vector3[] frame in referenceFrames)
            {
                foreach (Vector3 p in Pick(frame, reference))
                {
                    minY = Mathf.Min(minY, p.y);
                    maxY = Mathf.Max(maxY, p.y);
                }
            }

            Bounds restBounds = BoundsOf(Pick(framePositions[0], reference));
            scale = targetHeight / Mathf.Max(maxY - minY, 1e-4f);
            origin = new Vector3(restBounds.center.x, minY, restBounds.center.z);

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
        /// o cero si el clip ya era en el sitio.
        /// </summary>
        private static Vector3 RemoveRootMotion(Vector3[][] framePositions, int[] reference, float targetHeight)
        {
            int frameCount = framePositions.Length;
            var centers = new Vector2[frameCount];
            for (int f = 0; f < frameCount; f++)
            {
                Vector3 sum = Vector3.zero;
                Vector3[] measured = Pick(framePositions[f], reference);
                foreach (Vector3 p in measured)
                {
                    sum += p;
                }

                sum /= Mathf.Max(measured.Length, 1);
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
                return Vector3.zero;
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
            return new Vector3(driftPerFrame.x, 0f, driftPerFrame.y) * frameCount;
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

        private static Texture2D CreateVatTexture(Vector3[][] frames, int capacity, bool compactNormals, out int width, out int rowsPerFrame)
        {
            int vertexCount = frames[0].Length;
            width = Mathf.Min(capacity, MaxTextureWidth);
            rowsPerFrame = Mathf.CeilToInt((float)capacity / width);
            int height = frames.Length * rowsPerFrame;
            if (height > MaxTextureHeight)
            {
                throw new InvalidOperationException(
                    $"La textura VAT necesita {height} filas (máx. {MaxTextureHeight}). Reduce triángulos o fotogramas por segundo.");
            }

            if (compactNormals)
            {
                // A las normales les sobran 8 bits por eje: la mitad de memoria que en coma flotante.
                var bytes = new sbyte[width * height * 4];
                for (int f = 0; f < frames.Length; f++)
                {
                    for (int v = 0; v < vertexCount; v++)
                    {
                        int texel = 4 * ((f * rowsPerFrame + v / width) * width + v % width);
                        bytes[texel] = (sbyte)Mathf.RoundToInt(Mathf.Clamp(frames[f][v].x, -1f, 1f) * 127f);
                        bytes[texel + 1] = (sbyte)Mathf.RoundToInt(Mathf.Clamp(frames[f][v].y, -1f, 1f) * 127f);
                        bytes[texel + 2] = (sbyte)Mathf.RoundToInt(Mathf.Clamp(frames[f][v].z, -1f, 1f) * 127f);
                    }
                }

                var compact = new Texture2D(width, height, GraphicsFormat.R8G8B8A8_SNorm, TextureCreationFlags.None)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                };
                compact.SetPixelData(bytes, 0);
                compact.Apply(false, false);
                return compact;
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

        private static Mesh BuildMesh(string baseName, Vector3[][] positions, Vector3[] restNormals, int[][] submeshes, Vector2[] vatIndices, Vector2[] atlasUv)
        {
            int vertexCount = positions[0].Length;
            var mesh = new Mesh
            {
                name = baseName + "_Crowd",
                indexFormat = vertexCount > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16,
            };
            mesh.SetVertices(positions[0]);
            mesh.SetNormals(restNormals);
            mesh.SetUVs(0, vatIndices);
            if (atlasUv != null)
            {
                mesh.SetUVs(1, atlasUv);
            }

            mesh.subMeshCount = submeshes.Length;
            for (int s = 0; s < submeshes.Length; s++)
            {
                mesh.SetTriangles(submeshes[s], s, false);
            }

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

        /// <summary>
        /// Normales de la malla reducida tomadas de la malla original: cada vértice nuevo usa la media
        /// de las normales originales de los vértices que agrupa. Así la superficie se ve tan suave como
        /// la del modelo completo; con las normales de la malla reducida salía grumosa y con manchas.
        /// Si la media se anula (p. ej. dos caras opuestas de una prenda fina), usa la de la malla reducida.
        /// </summary>
        private static Vector3[] SmoothNormals(Vector3[] averagedOriginal, Vector3[] simplifiedFallback)
        {
            var result = new Vector3[averagedOriginal.Length];
            for (int i = 0; i < result.Length; i++)
            {
                Vector3 n = averagedOriginal[i];
                result[i] = n.sqrMagnitude > 0.04f ? n.normalized : simplifiedFallback[i];
            }

            return result;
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
            source.GetUVs(1, uvs);
            if (uvs.Count > 0)
            {
                target.SetUVs(1, uvs);
            }

            target.subMeshCount = source.subMeshCount;
            for (int s = 0; s < source.subMeshCount; s++)
            {
                target.SetTriangles(source.GetTriangles(s), s, false);
            }

            target.bounds = source.bounds;
        }

        internal static T SaveAsset<T>(T asset, string path) where T : Object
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
