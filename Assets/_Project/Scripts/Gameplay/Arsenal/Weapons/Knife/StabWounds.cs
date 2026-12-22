using System.Collections.Generic;
using GranVia.Crowd;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Las puñaladas del <see cref="Knife"/> en los cuerpos: una herida (un tajo oscuro con su mancha roja, calcada de la
    /// malla del muñeco con <see cref="SkinDecal"/> para que se pegue a la ropa y se doble con él) que echa sangre a
    /// latidos mientras cae, cada vez más flojo, y luego gotea.
    /// La puñalada que mata sangra más y más rato que las que se ensañan con el cuerpo.
    ///
    /// El muñeco aparece un instante después de la muerte, así que la herida se queda esperando hasta encontrarlo
    /// cerca del punto. Los muñecos vuelven a un pool para otros peatones: la herida se quita cuando el suyo se
    /// apaga, salta de sitio o pasa demasiado tiempo.
    /// </summary>
    internal sealed class StabWounds : MonoBehaviour
    {
        private const float SearchTime = 0.5f;
        private const float SearchRadius = 0.45f;
        private const float KillBleed = 3.4f;
        private const float BodyBleed = 1.3f;
        private const float Heartbeat = 0.42f;
        private const float WoundLife = 60f;
        private const int MaxWounds = 80;

        /// <summary>Si en este rato (s) no ha aparecido el muñeco, la sangre sale del punto del golpe.</summary>
        private const float BleedPatience = 0.1f;

        /// <summary>Desde cuánto antes del punto (m) se busca por dónde entra la hoja, y hasta cuánto después.</summary>
        private const float EntryBack = 0.45f;

        private const float EntryReach = 1f;

        // La herida va en la tinta del muñeco, no en rojo: el gris de los muertos (_CrowdDeathTint, lo pone
        // CrowdRagdollSystem) oscurecido; la rendija casi negra, la mancha un poco más oscura que la ropa.
        private const float SlitShade = 0.06f;
        private const float StainShade = 0.32f;
        private static readonly Color FallbackDeathTint = new Color(0.27f, 0.27f, 0.31f); // Lineal, como en el shader.
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int DeathTintId = Shader.PropertyToID("_CrowdDeathTint");

        private sealed class Pending
        {
            public Vector3 Point;
            public Vector3 Direction;
            public bool Kill;
            public float Since;
            public bool Bled;
            public System.Action<Transform> Found;
        }

        private sealed class Wound
        {
            public Transform Mark;
            public GameObject Decal;
            public Mesh DecalMesh;
            public CrowdRagdoll Body;
            public Vector3 LocalNormal;
            public Vector3 LastPosition;
            public float Born;
            public float Bleed;
            public float NextPulse;
            public float NextDrip;
        }

        private static StabWounds _instance;
        private readonly List<Pending> _pending = new List<Pending>();
        private readonly List<Wound> _wounds = new List<Wound>();
        private readonly Collider[] _found = new Collider[16];
        private Mesh _mesh;
        private Material _material;
        private Material _stainMaterial;

        /// <summary>
        /// Una puñalada en <paramref name="point"/>, entrando hacia <paramref name="direction"/>. La sangre, la mancha y la
        /// tinta salen de donde la hoja toca de verdad el cuerpo; <paramref name="found"/> recibe ese punto, que va con él.
        /// </summary>
        public static void Open(Vector3 point, Vector3 direction, bool kill, System.Action<Transform> found = null)
        {
            if (_instance == null)
            {
                _instance = new GameObject("Puñaladas").AddComponent<StabWounds>();
            }

            _instance._pending.Add(new Pending { Point = point, Direction = direction.normalized, Kill = kill, Found = found });
        }

        private void Awake()
        {
            _mesh = BuildMesh();
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            _material = shader != null ? new Material(shader) : WeaponSurface.Create("Wrap");
            _material.name = "Herida";
            // Sin brillos, como las gotas y los charcos. El color, la tinta del muñeco (MatchBodyInk).
            _material.SetFloat("_Smoothness", 0.1f);
            _material.SetFloat("_SpecularHighlights", 0f);
            _material.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            _stainMaterial = new Material(_material) { name = "Sangre de la herida" };
            MatchBodyInk();
        }

        private void OnDestroy()
        {
            Destroy(_mesh);
            Destroy(_material);
            Destroy(_stainMaterial);
            if (_instance == this)
            {
                _instance = null;
            }
        }

        private void LateUpdate()
        {
            float now = Time.time;
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                Pending pending = _pending[i];
                pending.Since += Time.deltaTime;
                if (TryAttach(pending, now) || pending.Since > SearchTime)
                {
                    _pending.RemoveAt(i);
                }
                else if (pending.Since > BleedPatience)
                {
                    Bleed(pending, pending.Point, -pending.Direction);
                }
            }

            bool blood = BloodStains.Instance == null || BloodStains.Instance.BloodEnabled;
            for (int i = _wounds.Count - 1; i >= 0; i--)
            {
                Wound wound = _wounds[i];
                if (wound.Mark == null || wound.Body == null || !wound.Body.gameObject.activeInHierarchy || now - wound.Born > WoundLife
                    || (wound.Mark.position - wound.LastPosition).sqrMagnitude > 2.25f)
                {
                    Remove(i);
                    continue;
                }

                wound.LastPosition = wound.Mark.position;
                wound.Mark.gameObject.SetActive(blood);
                if (wound.Decal != null)
                {
                    wound.Decal.SetActive(blood);
                }
                if (blood)
                {
                    Spurt(wound, now);
                }
            }
        }

        /// <summary>Los colores de la herida sacados del gris de los muertos, para que vaya con el muñeco desde el primer momento.</summary>
        private void MatchBodyInk()
        {
            Vector4 global = Shader.GetGlobalVector(DeathTintId);
            Color tint = global.w > 0f ? new Color(global.x, global.y, global.z) : FallbackDeathTint; // Lineal.
            _material.SetColor(BaseColorId, (tint * SlitShade).gamma);
            _stainMaterial.SetColor(BaseColorId, (tint * StainShade).gamma);
        }

        /// <summary>El primer golpe de sangre, una sola vez: hacia fuera de la herida.</summary>
        private static void Bleed(Pending pending, Vector3 wound, Vector3 normal)
        {
            BloodStains blood = BloodStains.Instance;
            if (pending.Bled || blood == null)
            {
                return;
            }

            pending.Bled = true;
            float amount = pending.Kill ? 1.6f : 0.8f;
            blood.Spray(wound, (normal + Vector3.up * 0.4f).normalized, amount);
            blood.Spray(wound, (normal + Vector3.down * 0.5f).normalized, amount * 0.7f);
            if (pending.Kill)
            {
                blood.SplashFrom(wound, normal);
            }
        }

        /// <summary>Por dónde entra la hoja en la malla del muñeco; si pasa de largo, se la lleva hacia <paramref name="piece"/>.</summary>
        private static bool TryEnter(CrowdRagdoll ragdoll, Collider piece, Pending pending, out Vector3 point, out Vector3 normal, out Transform bone)
        {
            point = normal = default;
            bone = null;
            Vector3 origin = pending.Point - pending.Direction * EntryBack;
            SkinnedMeshRenderer[] skins = ragdoll.GetComponentsInChildren<SkinnedMeshRenderer>();
            for (int attempt = 0; attempt < 2; attempt++)
            {
                Vector3 direction = attempt == 0 ? pending.Direction : (piece.bounds.center - origin).normalized;
                float distance = EntryReach;
                foreach (SkinnedMeshRenderer skin in skins)
                {
                    if (skin.enabled && skin.sharedMesh != null
                        && SkinDecal.Raycast(skin, origin, direction, ref distance, out Vector3 at, out Vector3 facing, out Transform owner))
                    {
                        point = at;
                        normal = facing;
                        bone = owner;
                    }
                }

                if (bone != null)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Busca el muñeco junto al punto y le pone la herida en la superficie del hueso más cercano.</summary>
        private bool TryAttach(Pending pending, float now)
        {
            int count = Physics.OverlapSphereNonAlloc(pending.Point, SearchRadius, _found, 1 << CrowdRagdoll.BodyLayer, QueryTriggerInteraction.Ignore);
            Collider best = null;
            Vector3 bestPoint = default;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                Collider piece = _found[i];
                var body = piece.attachedRigidbody != null ? piece.GetComponentInParent<CrowdRagdoll>() : null;
                if (body == null || !body.IsSimulating)
                {
                    continue;
                }

                Vector3 point = piece.ClosestPoint(pending.Point);
                float distance = (point - pending.Point).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestPoint = point;
                    best = piece;
                }
            }

            if (best == null)
            {
                return false;
            }

            // La herida mira hacia fuera del hueso, hacia quien apuñala (por donde entró la hoja).
            Vector3 normal = bestPoint - best.bounds.center;
            normal = normal.sqrMagnitude > 1e-6f ? normal.normalized : -pending.Direction;
            if (Vector3.Dot(normal, -pending.Direction) < -0.2f)
            {
                normal = -pending.Direction;
            }

            CrowdRagdoll ragdoll = best.GetComponentInParent<CrowdRagdoll>();
            Transform bone = best.transform;
            if (TryEnter(ragdoll, best, pending, out Vector3 entry, out Vector3 facing, out Transform owner))
            {
                bestPoint = entry;
                normal = facing;
                bone = owner;
            }

            var mark = new GameObject("Puñalada");
            mark.layer = best.gameObject.layer;
            mark.transform.SetParent(bone, false);
            GameObject decal = Decal(ragdoll, bone, bestPoint, normal, pending.Kill ? 0.085f : 0.06f, out Mesh decalMesh, out Vector3 surface);
            if (decal != null)
            {
                // La mancha ya va calcada del cuerpo: aquí solo queda de dónde sale el chorro.
                mark.transform.SetPositionAndRotation(surface, Quaternion.LookRotation(normal));
            }
            else
            {
                // Sin malla que calcar: el tajo suelto de siempre, pegado al hueso.
                mark.AddComponent<MeshFilter>().sharedMesh = _mesh;
                var renderer = mark.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = new[] { _material, _stainMaterial };
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mark.transform.SetPositionAndRotation(bestPoint + normal * 0.016f, Quaternion.LookRotation(normal) * Quaternion.Euler(0f, 0f, Random.Range(-40f, 40f)));
                mark.transform.localScale = new Vector3(1f / bone.lossyScale.x, 1f / bone.lossyScale.y, 1f / bone.lossyScale.z) * (pending.Kill ? 1f : 0.8f);
            }

            if (pending.Kill)
            {
                // La tinta de la Muerte empieza en la herida, no en el punto del golpe (que queda por delante del pecho).
                ragdoll.AnchorInk(bone, decal != null ? surface : bestPoint);
            }

            Bleed(pending, mark.transform.position, normal);
            pending.Found?.Invoke(mark.transform);
            MatchBodyInk();
            if (_wounds.Count >= MaxWounds)
            {
                Remove(0);
            }

            _wounds.Add(new Wound
            {
                Mark = mark.transform,
                Decal = decal,
                DecalMesh = decalMesh,
                Body = ragdoll,
                LocalNormal = Vector3.forward,
                LastPosition = bestPoint,
                Born = now,
                Bleed = pending.Kill ? KillBleed : BodyBleed,
                NextPulse = now,
                NextDrip = now,
            });
            return true;
        }

        /// <summary>El chorro: a latidos, cada vez más flojo; entre latido y latido, y al acabar, gotea.</summary>
        private static void Spurt(Wound wound, float now)
        {
            float age = now - wound.Born;
            Vector3 normal = wound.Mark.TransformDirection(wound.LocalNormal).normalized;
            Vector3 mouth = wound.Mark.position + normal * 0.015f;
            BloodStains blood = BloodStains.Instance;
            if (blood == null)
            {
                return;
            }

            // La misma sangre que el resto de muertes: las gotas rojas de BloodStains, que manchan el suelo al caer.
            if (age < wound.Bleed && now >= wound.NextPulse)
            {
                float strength = 1f - age / wound.Bleed;
                wound.NextPulse = now + Heartbeat * Random.Range(0.85f, 1.15f);
                Vector3 jet = (normal + Vector3.up * 0.35f).normalized;
                int drops = 3 + Mathf.RoundToInt(7f * strength);
                blood.Jet(mouth, jet, drops, new Vector2(1.4f, 3.4f) * (0.45f + 0.55f * strength), 0.16f, new Vector2(0.018f, 0.045f));
            }

            if (age < wound.Bleed + 6f && now >= wound.NextDrip)
            {
                wound.NextDrip = now + (age < wound.Bleed ? 0.09f : 0.4f);
                blood.Jet(mouth, normal, 1, new Vector2(0.1f, 0.5f), 0.5f, new Vector2(0.012f, 0.022f), Random.value < 0.35f);
            }
        }

        /// <summary>La mancha calcada del cuerpo que lleva el hueso <paramref name="bone"/>, con los mismos huesos; null si no se puede.</summary>
        private GameObject Decal(CrowdRagdoll ragdoll, Transform bone, Vector3 point, Vector3 normal, float radius, out Mesh mesh, out Vector3 surface)
        {
            mesh = null;
            surface = point;
            SkinnedMeshRenderer skin = null;
            foreach (SkinnedMeshRenderer candidate in ragdoll.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!candidate.enabled || candidate.sharedMesh == null)
                {
                    continue;
                }

                if (skin == null || System.Array.IndexOf(candidate.bones, bone) >= 0)
                {
                    skin = candidate;
                }
            }

            mesh = skin != null ? SkinDecal.Build(skin, point, normal, radius, out surface) : null;
            if (mesh == null)
            {
                return null;
            }

            var decal = new GameObject("Mancha de la puñalada") { layer = skin.gameObject.layer };
            decal.transform.SetParent(skin.transform.parent, false);
            decal.transform.SetLocalPositionAndRotation(skin.transform.localPosition, skin.transform.localRotation);
            decal.transform.localScale = skin.transform.localScale;
            var renderer = decal.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh = mesh;
            renderer.bones = skin.bones;
            renderer.rootBone = skin.rootBone;
            renderer.localBounds = skin.localBounds;
            renderer.sharedMaterials = new[] { _material, _stainMaterial };
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return decal;
        }

        private void Remove(int index)
        {
            if (_wounds[index].Mark != null)
            {
                Destroy(_wounds[index].Mark.gameObject);
            }

            if (_wounds[index].Decal != null)
            {
                Destroy(_wounds[index].Decal);
            }

            if (_wounds[index].DecalMesh != null)
            {
                Destroy(_wounds[index].DecalMesh);
            }

            _wounds.RemoveAt(index);
        }

        /// <summary>
        /// Un tajo low poly mirando a +z: una rendija oscura alargada con los labios algo levantados (submalla 0) sobre
        /// una mancha irregular de sangre más viva que se escurre hacia un lado (submalla 1).
        /// </summary>
        private static Mesh BuildMesh()
        {
            const int Sides = 8;
            var vertices = new List<Vector3> { new Vector3(0f, 0f, -0.006f) }; // Fondo del corte, hundido.
            for (int i = 0; i < Sides; i++)
            {
                float angle = 2f * Mathf.PI * i / Sides;
                vertices.Add(new Vector3(Mathf.Cos(angle) * 0.045f, Mathf.Sin(angle) * 0.012f, 0.004f)); // Labios.
            }

            for (int i = 0; i < Sides; i++)
            {
                float angle = 2f * Mathf.PI * (i + 0.5f) / Sides;
                vertices.Add(new Vector3(Mathf.Cos(angle) * 0.064f, Mathf.Sin(angle) * 0.028f, -0.004f)); // Borde, metido en el cuerpo.
            }

            var triangles = new List<int>();
            for (int i = 0; i < Sides; i++)
            {
                int lip = 1 + i, next = 1 + (i + 1) % Sides, rim = 1 + Sides + i;
                triangles.AddRange(new[] { 0, next, lip });
                triangles.AddRange(new[] { lip, next, rim });
                triangles.AddRange(new[] { rim, next, 1 + Sides + (i + 1) % Sides });
            }

            // La mancha: un abanico de radios irregulares, más largo hacia -y (por donde se escurre).
            float[] reach = { 0.10f, 0.085f, 0.075f, 0.09f, 0.08f, 0.11f, 0.15f, 0.12f, 0.095f, 0.08f };
            int center = vertices.Count;
            vertices.Add(new Vector3(0f, 0f, -0.005f));
            for (int i = 0; i < reach.Length; i++)
            {
                float angle = 2f * Mathf.PI * i / reach.Length;
                vertices.Add(new Vector3(Mathf.Cos(angle) * reach[i] * 0.8f, Mathf.Sin(angle) * reach[i], -0.006f));
            }

            var stain = new List<int>();
            for (int i = 0; i < reach.Length; i++)
            {
                stain.AddRange(new[] { center, center + 1 + i, center + 1 + (i + 1) % reach.Length });
            }

            // La rendija se ha montado al revés de como la pinta Unity (cara horaria vista desde +z); la mancha ya va bien.
            triangles.Reverse();
            var mesh = new Mesh { name = "Puñalada", subMeshCount = 2 };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.SetTriangles(stain, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
