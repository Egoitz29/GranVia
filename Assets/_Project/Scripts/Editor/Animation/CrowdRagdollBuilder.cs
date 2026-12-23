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
    /// Genera el prefab de ragdoll del peatón a partir del FBX de Mixamo (el mismo que se hornea a
    /// VAT). Hace lo mismo que el asistente GameObject > 3D Object > Ragdoll de Unity, pero sin
    /// tener que asignar los huesos a mano: los busca por su nombre de Mixamo (mixamorig:Hips...).
    /// Por cada hueso principal añade un Rigidbody, un collider y una CharacterJoint con límites
    /// de articulación humanos, y asigna el prefab a CrowdRenderConfig.
    /// Menú: Tools > Gran Vía > Crear ragdoll del peatón.
    /// </summary>
    public static class CrowdRagdollBuilder
    {
        /// <summary>Peatón que se está generando: de su nombre salen todas las rutas.</summary>
        private static string _character = CrowdVatAutoBake.Varied;

        private static string ModelPath => $"Assets/_Project/Art/Characters/{_character}/{_character}.fbx";
        private static string VatMaterialPath => $"Assets/_Project/Art/Baked/{_character}/{_character}_Near_Crowd.mat";
        private const string RenderConfigPath = "Assets/_Project/ScriptableObjects/CrowdRenderConfig.asset";
        private const string OutputFolder = "Assets/_Project/Prefabs";
        private static string PrefabPath => $"{OutputFolder}/{_character}_Ragdoll.prefab";
        private static string MaterialPath => $"{OutputFolder}/{_character}_Ragdoll.mat";

        private static string ProfilePath => $"Assets/_Project/Art/Baked/{_character}/{_character}_AnimationProfile.asset";

        private const float TotalMass = 70f;

        // Mallas del modelo para el muerto: el cuerpo con la cabeza descubierta y el sombrero, que se le cae.
        private const string DeadBodyName = "Muerto";
        private const string HatName = "Sombrero";
        private static string HatMeshPath => $"{OutputFolder}/{_character}_Sombrero.asset";
        private static string HatHullPath => $"{OutputFolder}/{_character}_SombreroFisica.asset";
        private const float HatMass = 0.4f;

        // Ejes del personaje en pose T (Mixamo mira a +Z; su izquierda es +X).
        private static readonly Vector3 Right = Vector3.right;
        private static readonly Vector3 Up = Vector3.up;
        private static readonly Vector3 Forward = Vector3.forward;

        [MenuItem("Tools/Gran Vía/Crear ragdoll del peatón")]
        public static void Build()
        {
            Build(CrowdVatAutoBake.Varied);

            // El prefab se genera de cero: sin esto se quedaría sin los gestos.
            AssignGestures(CrowdVatAutoBake.Varied, CrowdVatAutoBake.FolderOf(CrowdVatAutoBake.Varied));
        }

        /// <summary>Asigna a CrowdRenderConfig el ragdoll ya generado de un peatón. Falso si no existe.</summary>
        public static bool AssignExisting(string character)
        {
            _character = character;
            var prefab = AssetDatabase.LoadAssetAtPath<CrowdRagdoll>(PrefabPath);
            if (prefab == null)
            {
                return false;
            }

            AssignToRenderConfig(prefab);
            return true;
        }

        /// <summary>
        /// Los clips de los gestos y, detrás, los de las acciones: el muñeco sale de la pose que tenía. Se puede poner sin
        /// volver a generar el muñeco.
        /// </summary>
        public static void AssignGestures(string character, string folder)
        {
            _character = character;
            var prefab = AssetDatabase.LoadAssetAtPath<CrowdRagdoll>(PrefabPath);
            if (prefab != null)
            {
                prefab.EditorAssignGestures(CrowdVatBakerWindow.FindGestureClipsInFolder(folder).Concat(CrowdPropBaker.FindClips(folder)).ToArray());
                EditorUtility.SetDirty(prefab);
                AssetDatabase.SaveAssets();
            }
        }

        public static void Build(string character)
        {
            _character = character;
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (model == null)
            {
                Debug.LogError($"Ragdoll: no existe {ModelPath}.");
                return;
            }

            try
            {
                CrowdRagdoll prefab = BuildPrefab(model, CrowdVatBakerWindow.FindClip(model));
                AssignToRenderConfig(prefab);
                Selection.activeObject = prefab;
                EditorGUIUtility.PingObject(prefab);
                Debug.Log($"Ragdoll creado: {PrefabPath}. Asignado a CrowdRenderConfig.", prefab);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }

        private static CrowdRagdoll BuildPrefab(GameObject model, AnimationClip walkClip)
        {
            Directory.CreateDirectory(OutputFolder);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
            try
            {
                instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                instance.transform.localScale = Vector3.one;
                instance.name = Path.GetFileNameWithoutExtension(PrefabPath);

                // Por piezas (PeatonVario): el cuerpo es una sola malla con todas y cada muerto usa las suyas.
                var wardrobe = AssetDatabase.LoadAssetAtPath<CrowdAnimationProfile>(ProfilePath)?.Wardrobe;
                if (wardrobe != null)
                {
                    PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                    KeepNearPieces(instance);
                }

                // Si el modelo trae niveles de detalle, al ragdoll solo le hace falta el de cerca.
                foreach (SkinnedMeshRenderer extra in instance.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    bool detached = instance.GetComponentsInChildren<SkinnedMeshRenderer>(true).Any(other => other.name == DeadBodyName);
                    int level = Array.IndexOf(CrowdVatBaker.ReadyLevelNames, extra.name);
                    if (level > 0 || (level == 0 && detached))
                    {
                        extra.gameObject.SetActive(false);
                    }
                }

                Bones bones = Bones.Find(instance.transform);
                SkinnedMeshRenderer[] renderers = instance.GetComponentsInChildren<SkinnedMeshRenderer>();
                if (renderers.Length == 0)
                {
                    throw new InvalidOperationException($"'{model.name}' no tiene ningún SkinnedMeshRenderer.");
                }

                // Altura del personaje en pose de reposo, en metros de mundo.
                SkinnedMeshRenderer[] measured = wardrobe == null
                    ? renderers
                    : renderers.Where(skinned => CrowdVatBaker.ReferencePieces.Contains(CrowdVatBaker.PieceName(skinned.name, 0))).ToArray();
                float height = MeasureHeight(measured);
                SkinnedMeshRenderer hatSource = renderers.FirstOrDefault(skinned =>
                    skinned.name == HatName || (wardrobe != null && CrowdVatBaker.PieceName(skinned.name, 0) == ReferenceHat));
                if (wardrobe != null)
                {
                    Mesh[] looseHats = BuildLooseHats(wardrobe, renderers, hatSource);
                    renderers = new[] { CombinePieces(wardrobe, renderers, hatSource) };
                    wardrobe.EditorAssignBody(renderers[0].sharedMesh, looseHats);
                    EditorUtility.SetDirty(wardrobe);
                }

                renderers = renderers.Where(skinned => skinned != hatSource).ToArray();
                Rigidbody[] bodies = BuildRagdoll(bones, height, out Rigidbody chest);
                ConfigureRenderers(renderers);

                // Sin '??': en el editor GetComponent devuelve un objeto nulo "falso" que '??' no detecta.
                if (!instance.TryGetComponent(out Animator animator))
                {
                    animator = instance.AddComponent<Animator>();
                }

                animator.runtimeAnimatorController = null;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.enabled = false;

                if (!instance.TryGetComponent(out CrowdRagdoll ragdoll))
                {
                    ragdoll = instance.AddComponent<CrowdRagdoll>();
                }

                // El mismo ajuste que el peatón vivo: si no, el cuerpo aparece desplazado de donde murió.
                var profile = AssetDatabase.LoadAssetAtPath<CrowdAnimationProfile>(ProfilePath);
                if (profile == null)
                {
                    throw new InvalidOperationException($"No existe {ProfilePath}: hornea antes el peatón.");
                }

                var allRenderers = new List<Renderer>(renderers);
                Rigidbody hat = null;
                if (hatSource != null)
                {
                    hat = BuildHat(hatSource, instance.transform);
                    allRenderers.Add(hat.GetComponent<Renderer>());
                }

                ragdoll.EditorAssign(animator, walkClip, bones.Hips, chest, profile.ModelScale, bodies,
                    allRenderers.ToArray(), bones.Head, hat, profile.ModelOrigin, profile.ModelDrift);
                ragdoll.EditorAssignGestures(CrowdVatBakerWindow
                    .FindGestureClipsInFolder(Path.GetDirectoryName(AssetDatabase.GetAssetPath(model)).Replace('\\', '/')).ToArray());

                GameObject saved = PrefabUtility.SaveAsPrefabAsset(instance, PrefabPath, out bool success);
                if (!success)
                {
                    throw new InvalidOperationException($"No se pudo guardar {PrefabPath}.");
                }

                return saved.GetComponent<CrowdRagdoll>();
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        // ------------------------------------------------------------ Personaje por piezas

        /// <summary>El sombrero que da la forma física y el punto de apoyo de todos los demás.</summary>
        private const string ReferenceHat = "Sombrero_Bombin";

        private static string BodyMeshPath => $"{OutputFolder}/{_character}_Cuerpo.asset";

        private static void KeepNearPieces(GameObject instance)
        {
            foreach (SkinnedMeshRenderer skinned in instance.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (CrowdVatBaker.WardrobePiece(skinned.name) == null)
                {
                    Object.DestroyImmediate(skinned.gameObject);
                }
            }
        }

        /// <summary>
        /// Une todas las piezas en una malla con huesos, una submalla por pieza en el orden del ropero, y quita las sueltas
        /// (menos <paramref name="keep"/>, que aún hace falta). Cada pieza trae solo los huesos que usa: aquí se juntan.
        /// </summary>
        private static SkinnedMeshRenderer CombinePieces(CrowdWardrobe wardrobe, SkinnedMeshRenderer[] pieces, SkinnedMeshRenderer keep)
        {
            Transform frame = pieces[0].transform;
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var weights = new List<BoneWeight>();
            var bones = new List<Transform>();
            var bindposes = new List<Matrix4x4>();
            var triangles = new int[wardrobe.PieceCount][];
            for (int p = 0; p < triangles.Length; p++)
            {
                SkinnedMeshRenderer piece = pieces.First(skinned => CrowdVatBaker.WardrobePiece(skinned.name) == wardrobe.PieceName(p));
                Mesh mesh = piece.sharedMesh;
                Matrix4x4 toFrame = frame.worldToLocalMatrix * piece.transform.localToWorldMatrix;
                Matrix4x4 fromFrame = toFrame.inverse;
                var boneMap = new int[piece.bones.Length];
                for (int b = 0; b < boneMap.Length; b++)
                {
                    boneMap[b] = bones.IndexOf(piece.bones[b]);
                    if (boneMap[b] < 0)
                    {
                        boneMap[b] = bones.Count;
                        bones.Add(piece.bones[b]);
                        bindposes.Add(mesh.bindposes[b] * fromFrame);
                    }
                }

                int start = vertices.Count;
                vertices.AddRange(mesh.vertices.Select(toFrame.MultiplyPoint3x4));
                normals.AddRange(mesh.normals.Select(normal => toFrame.MultiplyVector(normal).normalized));
                uvs.AddRange(mesh.uv);
                weights.AddRange(mesh.boneWeights.Select(weight =>
                {
                    weight.boneIndex0 = boneMap[weight.boneIndex0];
                    weight.boneIndex1 = boneMap[weight.boneIndex1];
                    weight.boneIndex2 = boneMap[weight.boneIndex2];
                    weight.boneIndex3 = boneMap[weight.boneIndex3];
                    return weight;
                }));
                triangles[p] = mesh.triangles.Select(index => start + index).ToArray();
            }

            Mesh combined = LoadOrCreateMesh(BodyMeshPath);
            combined.name = DeadBodyName;
            combined.indexFormat = vertices.Count > ushort.MaxValue ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            combined.SetVertices(vertices);
            combined.SetNormals(normals);
            combined.SetUVs(0, uvs);
            combined.boneWeights = weights.ToArray();
            combined.bindposes = bindposes.ToArray();
            combined.subMeshCount = triangles.Length;
            for (int p = 0; p < triangles.Length; p++)
            {
                combined.SetTriangles(triangles[p], p, false);
            }

            combined.RecalculateBounds();
            EditorUtility.SetDirty(combined);
            wardrobe.EditorAssignBones(bones.Select(bone => bone.name).ToArray());

            var body = new GameObject(DeadBodyName);
            body.transform.SetParent(frame.parent, false);
            body.transform.localPosition = frame.localPosition;
            body.transform.localRotation = frame.localRotation;
            body.transform.localScale = frame.localScale;
            var renderer = body.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh = combined;
            renderer.bones = bones.ToArray();
            renderer.rootBone = pieces[0].rootBone;
            renderer.sharedMaterials = new Material[1]; // Cada muerto lleva su combinación en una sola submalla.
            foreach (SkinnedMeshRenderer piece in pieces)
            {
                if (piece != keep)
                {
                    Object.DestroyImmediate(piece.gameObject);
                }
            }

            return renderer;
        }

        /// <summary>
        /// Cada sombrero como malla suelta, en el orden del ropero. Todos con el centro del bombín como origen: así
        /// el muñeco cambia de sombrero sin recolocar nada.
        /// </summary>
        private static Mesh[] BuildLooseHats(CrowdWardrobe wardrobe, SkinnedMeshRenderer[] pieces, SkinnedMeshRenderer reference)
        {
            Vector3 center = BoundsOf(RestVertices(reference)).center;
            var hats = new Mesh[wardrobe.PieceCount];
            for (int p = 0; p < hats.Length; p++)
            {
                string pieceName = wardrobe.PieceName(p);
                if (!pieceName.StartsWith(HatName + "_", StringComparison.Ordinal))
                {
                    continue;
                }

                SkinnedMeshRenderer source = pieces.First(skinned => CrowdVatBaker.WardrobePiece(skinned.name) == pieceName);
                hats[p] = LoadOrCreateMesh($"{OutputFolder}/{_character}_{pieceName}.asset");
                FillHat(hats[p], pieceName, source, RestVertices(source), center);
            }

            return hats;
        }

        private static Mesh LoadOrCreateMesh(string path)
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh == null)
            {
                mesh = new Mesh();
                AssetDatabase.CreateAsset(mesh, path);
            }

            mesh.Clear();
            return mesh;
        }

        /// <summary>Vértices en el mundo, en la pose de reposo.</summary>
        private static Vector3[] RestVertices(SkinnedMeshRenderer source)
        {
            var baked = new Mesh();
            source.BakeMesh(baked, true);
            Matrix4x4 toWorld = Matrix4x4.TRS(source.transform.position, source.transform.rotation, Vector3.one);
            Vector3[] vertices = baked.vertices.Select(toWorld.MultiplyPoint3x4).ToArray();
            Object.DestroyImmediate(baked);
            return vertices;
        }

        private static Bounds BoundsOf(Vector3[] vertices)
        {
            var bounds = new Bounds(vertices[0], Vector3.zero);
            foreach (Vector3 vertex in vertices)
            {
                bounds.Encapsulate(vertex);
            }

            return bounds;
        }

        private static void FillHat(Mesh mesh, string name, SkinnedMeshRenderer source, Vector3[] vertices, Vector3 center)
        {
            mesh.Clear();
            mesh.name = name;
            mesh.vertices = vertices.Select(vertex => vertex - center).ToArray();
            mesh.uv = source.sharedMesh.uv;
            mesh.normals = source.sharedMesh.normals.Select(normal => source.transform.TransformDirection(normal)).ToArray();
            mesh.triangles = source.sharedMesh.triangles;
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
        }

        /// <summary>El sombrero como objeto suelto con su física, colocado donde lo lleva la pose de reposo.</summary>
        private static Rigidbody BuildHat(SkinnedMeshRenderer source, Transform root)
        {
            Vector3[] vertices = RestVertices(source);
            Bounds bounds = BoundsOf(vertices);
            Mesh mesh = LoadOrCreateMesh(HatMeshPath);
            FillHat(mesh, HatName, source, vertices, bounds.center);

            var hat = new GameObject("Bombin");
            hat.layer = root.gameObject.layer;
            hat.transform.SetParent(root, false);
            hat.transform.position = bounds.center;
            hat.AddComponent<MeshFilter>().sharedMesh = mesh;
            hat.AddComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            var hatCollider = hat.AddComponent<MeshCollider>();
            hatCollider.convex = true;
            hatCollider.sharedMesh = BuildHatHull(mesh);
            var body = hat.AddComponent<Rigidbody>();
            body.mass = HatMass;
            body.isKinematic = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.linearDamping = 0.15f;
            body.angularDamping = 0.35f;
            Object.DestroyImmediate(source.gameObject);
            return body;
        }

        /// <summary>
        /// Forma sencilla del bombín para las físicas (el ala y la copa, con 12 lados): la malla que se ve tiene
        /// más caras de las que admite una envolvente convexa, y Unity la recalculaba con un aviso en cada muerte.
        /// </summary>
        private static Mesh BuildHatHull(Mesh visible)
        {
            const int sides = 12;
            Bounds bounds = visible.bounds;
            // (fracción del radio del ala, fracción de la altura)
            var rings = new[] { new Vector2(1f, 0.06f), new Vector2(1f, 0.2f), new Vector2(0.64f, 0.72f), new Vector2(0.36f, 1f) };
            var vertices = new List<Vector3>();
            foreach (Vector2 ring in rings)
            {
                for (int i = 0; i < sides; i++)
                {
                    float angle = 2f * Mathf.PI * i / sides;
                    vertices.Add(new Vector3(
                        bounds.center.x + Mathf.Cos(angle) * bounds.extents.x * ring.x,
                        bounds.min.y + bounds.size.y * ring.y,
                        bounds.center.z + Mathf.Sin(angle) * bounds.extents.z * ring.x));
                }
            }

            var triangles = new List<int>();
            for (int r = 0; r < rings.Length - 1; r++)
            {
                for (int i = 0; i < sides; i++)
                {
                    int a = r * sides + i;
                    int b = r * sides + (i + 1) % sides;
                    triangles.AddRange(new[] { a, a + sides, b, b, a + sides, b + sides });
                }
            }

            int top = (rings.Length - 1) * sides;
            for (int i = 1; i < sides - 1; i++)
            {
                triangles.AddRange(new[] { 0, i, i + 1, top, top + i + 1, top + i });
            }

            var hull = AssetDatabase.LoadAssetAtPath<Mesh>(HatHullPath);
            if (hull == null)
            {
                hull = new Mesh();
                AssetDatabase.CreateAsset(hull, HatHullPath);
            }

            hull.Clear();
            hull.name = HatName + "Fisica";
            hull.SetVertices(vertices);
            hull.SetTriangles(triangles, 0);
            hull.RecalculateBounds();
            EditorUtility.SetDirty(hull);
            return hull;
        }

        // ------------------------------------------------------------ Cuerpos y articulaciones

        private static Rigidbody[] BuildRagdoll(Bones b, float height, out Rigidbody chest)
        {
            var bodies = new List<Rigidbody>();

            // Pelvis: caja entre las caderas y el arranque de la columna. Sin articulación (es la raíz).
            float hipWidth = Vector3.Distance(b.LeftUpLeg.position, b.RightUpLeg.position);
            Vector3 pelvisCenter = Vector3.Lerp(b.Hips.position, b.Spine.position, 0.5f);
            Rigidbody pelvis = AddBody(b.Hips, 0.18f, bodies);
            AddBox(b.Hips, pelvisCenter,
                new Vector3(hipWidth * 1.7f, Mathf.Max(Vector3.Distance(b.Hips.position, b.Spine.position) * 2f, height * 0.08f), hipWidth * 1.1f));

            // Pecho: caja desde la columna media hasta el cuello, del ancho de los hombros.
            float shoulderWidth = Vector3.Distance(b.LeftArm.position, b.RightArm.position);
            Vector3 chestBottom = b.Chest.position;
            Vector3 chestTop = b.Neck.position;
            chest = AddBody(b.Chest, 0.27f, bodies);
            AddBox(b.Chest, Vector3.Lerp(chestBottom, chestTop, 0.5f),
                new Vector3(shoulderWidth * 0.8f, Vector3.Distance(chestBottom, chestTop) * 1.1f, shoulderWidth * 0.45f));
            AddJoint(b.Chest, pelvis, Right, Forward, -20f, 40f, 15f, 15f);

            // Cabeza: esfera.
            Rigidbody head = AddBody(b.Head, 0.07f, bodies);
            var headCollider = b.Head.gameObject.AddComponent<SphereCollider>();
            float headRadius = height * 0.062f;
            headCollider.radius = ToLocal(b.Head, headRadius);
            headCollider.center = b.Head.InverseTransformPoint(b.Head.position + Up * headRadius * 0.9f);
            AddJoint(b.Head, chest, Right, Forward, -40f, 40f, 30f, 25f);

            // Piernas: el muslo dobla hacia delante; la rodilla solo hacia atrás.
            foreach ((Transform upLeg, Transform leg, Transform foot) in new[]
                     {
                         (b.LeftUpLeg, b.LeftLeg, b.LeftFoot),
                         (b.RightUpLeg, b.RightLeg, b.RightFoot),
                     })
            {
                Rigidbody thigh = AddBody(upLeg, 0.10f, bodies);
                AddCapsule(upLeg, leg.position, height * 0.045f);
                AddJoint(upLeg, pelvis, -Right, Forward, -20f, 90f, 30f, 20f);

                AddBody(leg, 0.055f, bodies);
                AddCapsule(leg, foot.position, height * 0.032f, includeEnd: true);
                AddJoint(leg, thigh, -Right, Forward, -120f, 0f, 0f, 5f);
            }

            // Brazos: el hombro sube y baja; el codo dobla hacia delante. Lado derecho reflejado.
            foreach ((Transform arm, Transform foreArm, Transform hand, float side) in new[]
                     {
                         (b.LeftArm, b.LeftForeArm, b.LeftHand, 1f),
                         (b.RightArm, b.RightForeArm, b.RightHand, -1f),
                     })
            {
                Rigidbody upperArm = AddBody(arm, 0.035f, bodies);
                AddCapsule(arm, foreArm.position, height * 0.028f);
                AddJoint(arm, chest, Forward * side, Up, -100f, 60f, 60f, 30f);

                AddBody(foreArm, 0.025f, bodies);
                AddCapsule(foreArm, hand.position, height * 0.022f, includeEnd: true);
                AddJoint(foreArm, upperArm, Up * side, Forward, -130f, 0f, 0f, 10f);
            }

            return bodies.ToArray();
        }

        private static Rigidbody AddBody(Transform bone, float massFraction, List<Rigidbody> bodies)
        {
            var body = bone.gameObject.AddComponent<Rigidbody>();
            body.mass = TotalMass * massFraction;
            body.isKinematic = true; // El sistema lo suelta al morir.
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.linearDamping = 0.05f;
            body.angularDamping = 0.5f;
            body.solverIterations = 12;
            body.solverVelocityIterations = 4;
            body.maxDepenetrationVelocity = 3f;
            bodies.Add(body);
            return body;
        }

        /// <summary>
        /// Articulación con el hueso padre. <paramref name="worldTwist"/> es el eje del giro principal
        /// (p. ej. doblar la rodilla), con límites <paramref name="lowTwist"/>..<paramref name="highTwist"/>
        /// grados; <paramref name="worldSwing"/> el del balanceo lateral.
        /// </summary>
        private static void AddJoint(Transform bone, Rigidbody parent, Vector3 worldTwist, Vector3 worldSwing,
            float lowTwist, float highTwist, float swing1, float swing2)
        {
            var joint = bone.gameObject.AddComponent<CharacterJoint>();
            joint.connectedBody = parent;
            joint.anchor = Vector3.zero;
            joint.autoConfigureConnectedAnchor = true;
            joint.axis = bone.InverseTransformDirection(worldTwist).normalized;
            joint.swingAxis = bone.InverseTransformDirection(worldSwing).normalized;
            joint.lowTwistLimit = new SoftJointLimit { limit = lowTwist };
            joint.highTwistLimit = new SoftJointLimit { limit = highTwist };
            joint.swing1Limit = new SoftJointLimit { limit = swing1 };
            joint.swing2Limit = new SoftJointLimit { limit = swing2 };
            joint.enableProjection = true; // Evita que las extremidades se estiren o se separen.
            joint.projectionDistance = 0.05f;
            joint.projectionAngle = 30f;
            joint.enablePreprocessing = false; // Más estable con cadenas de articulaciones.
        }

        /// <summary>Cápsula desde el hueso hasta <paramref name="end"/> (el siguiente hueso), en el eje local más alineado.</summary>
        private static void AddCapsule(Transform bone, Vector3 end, float worldRadius, bool includeEnd = false)
        {
            Vector3 localEnd = bone.InverseTransformPoint(end);
            if (includeEnd)
            {
                localEnd *= 1.15f; // Antebrazo y espinilla cubren también la mano y el tobillo.
            }

            int axis = LargestAxis(localEnd);
            float radius = ToLocal(bone, worldRadius);
            var capsule = bone.gameObject.AddComponent<CapsuleCollider>();
            capsule.direction = axis;
            capsule.radius = radius;
            capsule.height = Mathf.Abs(localEnd[axis]) + radius;
            capsule.center = localEnd * 0.5f;
        }

        /// <summary>Caja centrada en <paramref name="worldCenter"/> con medidas de mundo (ancho X, alto Y, fondo Z del personaje).</summary>
        private static void AddBox(Transform bone, Vector3 worldCenter, Vector3 worldSize)
        {
            var box = bone.gameObject.AddComponent<BoxCollider>();
            box.center = bone.InverseTransformPoint(worldCenter);
            Vector3 x = bone.InverseTransformVector(Right * worldSize.x);
            Vector3 y = bone.InverseTransformVector(Up * worldSize.y);
            Vector3 z = bone.InverseTransformVector(Forward * worldSize.z);
            box.size = Abs(x) + Abs(y) + Abs(z);
        }

        // ------------------------------------------------------------ Render

        private static void ConfigureRenderers(SkinnedMeshRenderer[] renderers)
        {
            Material material = CreateMaterial();
            foreach (SkinnedMeshRenderer skinned in renderers)
            {
                skinned.sharedMaterials = Enumerable.Repeat(material, skinned.sharedMaterials.Length).ToArray();
                skinned.updateWhenOffscreen = true; // Los límites siguen al cuerpo al caer.
                skinned.skinnedMotionVectors = false;
            }
        }

        /// <summary>El mismo material que la multitud de cerca, pero para una malla con huesos.</summary>
        private static Material CreateMaterial()
        {
            var vatMaterial = AssetDatabase.LoadAssetAtPath<Material>(VatMaterialPath);
            if (vatMaterial == null)
            {
                throw new InvalidOperationException($"No existe {VatMaterialPath}: hornea antes el peatón.");
            }

            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material == null)
            {
                material = new Material(vatMaterial.shader);
                AssetDatabase.CreateAsset(material, MaterialPath);
            }

            material.shader = vatMaterial.shader;
            material.SetTexture("_BaseMap", vatMaterial.GetTexture("_BaseMap"));
            material.SetTexture("_DetailMap", vatMaterial.GetTexture("_DetailMap"));
            if (vatMaterial.IsKeywordEnabled("_CROWD_DETAIL"))
            {
                material.EnableKeyword("_CROWD_DETAIL");
            }

            if (vatMaterial.IsKeywordEnabled("_CROWD_STYLED"))
            {
                material.EnableKeyword("_CROWD_STYLED");
            }

            material.SetColor("_BaseColor", Color.white);
            material.EnableKeyword("_SKINNED");
            EditorUtility.SetDirty(material);
            return material;
        }

        private static void AssignToRenderConfig(CrowdRagdoll prefab)
        {
            var renderConfig = AssetDatabase.LoadAssetAtPath<CrowdRenderConfig>(RenderConfigPath);
            if (renderConfig == null)
            {
                Debug.LogWarning($"No existe {RenderConfigPath}; asigna el prefab a mano en tu CrowdRenderConfig.");
                return;
            }

            var serializedConfig = new SerializedObject(renderConfig);
            serializedConfig.FindProperty("ragdollPrefab").objectReferenceValue = prefab;
            serializedConfig.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(renderConfig);
            AssetDatabase.SaveAssets();
        }

        // ------------------------------------------------------------ Utilidades

        private static float MeasureHeight(SkinnedMeshRenderer[] renderers)
        {
            float minY = float.MaxValue;
            float maxY = float.MinValue;
            var baked = new Mesh();
            try
            {
                var vertices = new List<Vector3>();
                foreach (SkinnedMeshRenderer skinned in renderers)
                {
                    skinned.BakeMesh(baked, true);
                    baked.GetVertices(vertices);
                    Matrix4x4 toWorld = Matrix4x4.TRS(skinned.transform.position, skinned.transform.rotation, Vector3.one);
                    foreach (Vector3 vertex in vertices)
                    {
                        float y = toWorld.MultiplyPoint3x4(vertex).y;
                        minY = Mathf.Min(minY, y);
                        maxY = Mathf.Max(maxY, y);
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(baked);
            }

            return Mathf.Max(maxY - minY, 0.01f);
        }

        private static float ToLocal(Transform bone, float worldLength)
        {
            return worldLength / Mathf.Max(bone.lossyScale.x, 1e-6f);
        }

        private static int LargestAxis(Vector3 v)
        {
            Vector3 a = Abs(v);
            return a.x > a.y ? (a.x > a.z ? 0 : 2) : (a.y > a.z ? 1 : 2);
        }

        private static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        /// <summary>Huesos de un esqueleto de Mixamo, buscados por nombre (con o sin prefijo "mixamorig:").</summary>
        private sealed class Bones
        {
            public Transform Hips, Spine, Chest, Neck, Head;
            public Transform LeftUpLeg, LeftLeg, LeftFoot, RightUpLeg, RightLeg, RightFoot;
            public Transform LeftArm, LeftForeArm, LeftHand, RightArm, RightForeArm, RightHand;

            public static Bones Find(Transform root)
            {
                Dictionary<string, Transform> byName = root.GetComponentsInChildren<Transform>(true)
                    .GroupBy(t => ShortName(t.name))
                    .ToDictionary(g => g.Key, g => g.First());

                Transform Get(params string[] names)
                {
                    foreach (string name in names)
                    {
                        if (byName.TryGetValue(name, out Transform bone))
                        {
                            return bone;
                        }
                    }

                    throw new InvalidOperationException(
                        $"No se encuentra el hueso '{names[0]}'. ¿Es un personaje de Mixamo con esqueleto?");
                }

                return new Bones
                {
                    Hips = Get("Hips"),
                    Spine = Get("Spine"),
                    Chest = Get("Spine1", "Spine2"),
                    Neck = Get("Neck"),
                    Head = Get("Head"),
                    LeftUpLeg = Get("LeftUpLeg"),
                    LeftLeg = Get("LeftLeg"),
                    LeftFoot = Get("LeftFoot"),
                    RightUpLeg = Get("RightUpLeg"),
                    RightLeg = Get("RightLeg"),
                    RightFoot = Get("RightFoot"),
                    LeftArm = Get("LeftArm"),
                    LeftForeArm = Get("LeftForeArm"),
                    LeftHand = Get("LeftHand"),
                    RightArm = Get("RightArm"),
                    RightForeArm = Get("RightForeArm"),
                    RightHand = Get("RightHand"),
                };
            }

            private static string ShortName(string name)
            {
                int colon = name.LastIndexOf(':');
                return colon >= 0 ? name.Substring(colon + 1) : name;
            }
        }
    }
}
