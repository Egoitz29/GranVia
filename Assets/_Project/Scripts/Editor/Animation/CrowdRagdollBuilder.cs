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
        private const string ModelPath = "Assets/_Project/Art/Characters/Walking.fbx";
        private const string VatMaterialPath = "Assets/_Project/Art/Baked/Walking/Walking_Crowd.mat";
        private const string RenderConfigPath = "Assets/_Project/ScriptableObjects/CrowdRenderConfig.asset";
        private const string OutputFolder = "Assets/_Project/Prefabs";
        private const string PrefabPath = OutputFolder + "/Walking_Ragdoll.prefab";
        private const string MaterialPath = OutputFolder + "/Walking_Ragdoll.mat";

        /// <summary>Altura de la malla VAT (la de <see cref="CrowdVatBakeSettings.targetHeight"/>).</summary>
        private const float VatHeight = 1.75f;

        private const float TotalMass = 70f;

        // Ejes del personaje en pose T (Mixamo mira a +Z; su izquierda es +X).
        private static readonly Vector3 Right = Vector3.right;
        private static readonly Vector3 Up = Vector3.up;
        private static readonly Vector3 Forward = Vector3.forward;

        [MenuItem("Tools/Gran Vía/Crear ragdoll del peatón")]
        public static void Build()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (model == null)
            {
                EditorUtility.DisplayDialog("Ragdoll", $"No existe {ModelPath}.", "OK");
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
                EditorUtility.DisplayDialog("Ragdoll", exception.Message, "OK");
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

                Bones bones = Bones.Find(instance.transform);
                SkinnedMeshRenderer[] renderers = instance.GetComponentsInChildren<SkinnedMeshRenderer>();
                if (renderers.Length == 0)
                {
                    throw new InvalidOperationException($"'{model.name}' no tiene ningún SkinnedMeshRenderer.");
                }

                // Altura del personaje en pose de reposo, en metros de mundo.
                float height = MeasureHeight(renderers);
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

                ragdoll.EditorAssign(animator, walkClip, bones.Hips, chest, VatHeight / height, bodies,
                    renderers.Cast<Renderer>().ToArray());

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

        /// <summary>Material liso con el mismo color que la multitud VAT (el tinte por peatón se aplica en tiempo real).</summary>
        private static Material CreateMaterial()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
            {
                throw new InvalidOperationException("No se encuentra el shader 'Universal Render Pipeline/Lit'.");
            }

            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, MaterialPath);
            }

            material.shader = shader;
            var vatMaterial = AssetDatabase.LoadAssetAtPath<Material>(VatMaterialPath);
            Color color = vatMaterial != null && vatMaterial.HasColor("_BaseColor")
                ? vatMaterial.GetColor("_BaseColor")
                : new Color(0.93f, 0.93f, 0.94f);
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", 0.2f);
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
