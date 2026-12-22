using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>
    /// El hueso que asoma por un corte: un hueso de dibujo animado (caña de seis caras con dos bolas en la punta), low poly
    /// y algo cómico, que sale del centro del corte. Lo demás del corte lo pinta el shader (la sección, CrowdSectionAlbedo).
    /// Vale para cualquier corte: se le da el centro, sus semiejes (lo que mide de ancho y de fondo) y hacia dónde sale, y
    /// se pega al hueso del esqueleto que mueve ese lado. Hoy lo usa el tajo de la guadaña (<see cref="CrowdRagdoll"/>, por
    /// la cintura); mañana, cualquier miembro que se corte.
    ///
    /// Es el punto de impacto: sale ya del gris de los muertos, claro como el hueso de la sección seca.
    /// </summary>
    public sealed class CrowdStump
    {
        /// <summary>Claridad del hueso sobre el gris de los muertos (como el hueso de la sección seca del shader).</summary>
        private const float BoneValue = 1.85f;

        /// <summary>Hasta dónde sale la caña, en semiejes del corte (el menor de los dos).</summary>
        private const float BoneOut = 0.9f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int LookRowsId = Shader.PropertyToID("_LookRows");
        private static readonly int CullId = Shader.PropertyToID("_Cull");
        private static readonly int DeathTintId = Shader.PropertyToID("_CrowdDeathTint");

        private static Mesh _boneMesh;
        private static readonly Dictionary<Material, Material> Materials = new Dictionary<Material, Material>();

        private readonly Transform _bone;

        /// <summary>Crea el hueso (apagado) como hijo de <paramref name="owner"/>.</summary>
        public CrowdStump(Transform owner, Material bodyMaterial, int layer)
        {
            _boneMesh ??= BuildBone();
            Vector4 deathTint = Shader.GetGlobalVector(DeathTintId);
            if (deathTint.w <= 0f)
            {
                deathTint = new Vector4(0.27f, 0.27f, 0.31f, 1f);
            }

            var piece = new GameObject("Hueso") { layer = layer };
            piece.SetActive(false);
            piece.transform.SetParent(owner, false);
            piece.AddComponent<MeshFilter>().sharedMesh = _boneMesh;
            var meshRenderer = piece.AddComponent<MeshRenderer>();
            // El color va en el material (igual en todos los huesos), no en un MaterialPropertyBlock: así entran en el SRP
            // Batcher. Con cientos de partidos en el suelo, uno a uno por la vía lenta hundían los fotogramas al mirarlos.
            // Sin sombra: es pequeño y casi siempre queda dentro de la del cuerpo.
            Vector4 tint = deathTint * BoneValue;
            meshRenderer.sharedMaterial = BoneMaterial(bodyMaterial, new Vector4(tint.x, tint.y, tint.z, 1f));
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _bone = piece.transform;
        }

        /// <summary>
        /// Saca el hueso por un corte. <paramref name="center"/> es el centro del corte, <paramref name="right"/> y
        /// <paramref name="front"/> sus semiejes (en el mundo, con su largo) y <paramref name="outward"/> hacia dónde sale
        /// del cuerpo. Se pega a <paramref name="bone"/>, que es el que mueve ese lado.
        /// </summary>
        public void Show(Transform bone, Vector3 center, Vector3 right, Vector3 front, Vector3 outward)
        {
            float depth = front.magnitude;
            float size = Mathf.Min(right.magnitude, depth);
            _bone.SetParent(bone, false);
            _bone.SetPositionAndRotation(center, Quaternion.LookRotation(outward, front / Mathf.Max(depth, 1e-6f)));
            _bone.localScale = Vector3.one * (size / Mathf.Max(Mathf.Abs(bone.lossyScale.x), 1e-5f));
            _bone.gameObject.SetActive(true);
        }

        public void Hide()
        {
            _bone.gameObject.SetActive(false);
        }

        /// <summary>
        /// Deja una copia fija del hueso, tal como está ahora, colgando de <paramref name="parent"/> (que no está
        /// escalado): para el cadáver (<see cref="CrowdCorpse"/>). Malla y material son compartidos, no suyos.
        /// </summary>
        public void CopyTo(CrowdCorpse parent)
        {
            if (!_bone.gameObject.activeInHierarchy)
            {
                return;
            }

            var copy = new GameObject("Hueso") { layer = _bone.gameObject.layer };
            copy.transform.SetParent(parent.transform, false);
            copy.transform.SetPositionAndRotation(_bone.position, _bone.rotation);
            copy.transform.localScale = _bone.lossyScale;
            copy.AddComponent<MeshFilter>().sharedMesh = _boneMesh;
            var meshRenderer = copy.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = _bone.GetComponent<MeshRenderer>().sharedMaterial;
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            parent.AddRenderer(meshRenderer);
        }

        /// <summary>El material del cuerpo, pero de un color liso (el del tinte) en vez del atlas de la ropa.</summary>
        private static Material BoneMaterial(Material body, Vector4 tint)
        {
            if (!Materials.TryGetValue(body, out Material material) || material == null)
            {
                material = new Material(body) { name = body.name + " (hueso)" };
                material.SetVector(BaseColorId, tint);
                material.SetTexture(BaseMapId, Texture2D.whiteTexture);
                material.SetFloat(LookRowsId, 0f);
                material.SetFloat(CullId, 2f);
                material.DisableKeyword("_CROWD_DETAIL");
                material.DisableKeyword("_CROWD_SECTION");
                material.DisableKeyword("_CROWD_CAPS");
                Materials[body] = material;
            }

            return material;
        }

        // ------------------------------------------------------------ Malla

        /// <summary>Caña de seis caras desde dentro del cuerpo y, en la punta, dos bolas. Caras planas, a lo largo de +Z.</summary>
        private static Mesh BuildBone()
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var triangles = new List<int>();

            void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                Vector3 normal = Vector3.Cross(b - a, c - a);
                if (normal.sqrMagnitude < 1e-12f)
                {
                    normal = Vector3.Cross(c - a, d - a);
                }

                if (normal.sqrMagnitude < 1e-12f)
                {
                    return;
                }

                normal.Normalize();
                int start = vertices.Count;
                foreach (Vector3 corner in new[] { a, b, c, d })
                {
                    vertices.Add(corner);
                    normals.Add(normal);
                }

                triangles.Add(start);
                triangles.Add(start + 1);
                triangles.Add(start + 2);
                triangles.Add(start);
                triangles.Add(start + 2);
                triangles.Add(start + 3);
            }

            // Pieza de torno: anillos de seis lados a esas alturas y con esos radios, cerrada por las dos puntas.
            void Lathe(float turn, Vector3 offset, float[] heights, float[] radii)
            {
                const int sides = 6;

                Vector3 Ring(int ring, int side)
                {
                    float angle = turn + side * Mathf.PI * 2f / sides;
                    return offset + new Vector3(Mathf.Cos(angle) * radii[ring], Mathf.Sin(angle) * radii[ring], heights[ring]);
                }

                for (int ring = 0; ring + 1 < heights.Length; ring++)
                {
                    for (int side = 0; side < sides; side++)
                    {
                        int next = (side + 1) % sides;
                        Face(Ring(ring, side), Ring(ring, next), Ring(ring + 1, next), Ring(ring + 1, side));
                    }
                }

                int last = heights.Length - 1;
                for (int side = 1; side + 1 < sides; side++)
                {
                    Face(Ring(0, 0), Ring(0, side + 1), Ring(0, side), Ring(0, side));
                    Face(Ring(last, 0), Ring(last, side), Ring(last, side + 1), Ring(last, side + 1));
                }
            }

            Lathe(0f, Vector3.zero, new[] { -0.3f, BoneOut }, new[] { 0.19f, 0.17f });
            float[] ballHeights = { -0.22f, -0.12f, 0.12f, 0.22f };
            float[] ballRadii = { 0.04f, 0.22f, 0.22f, 0.04f };
            Lathe(0.52f, new Vector3(0.17f, 0f, BoneOut + 0.08f), ballHeights, ballRadii);
            Lathe(0.52f, new Vector3(-0.17f, 0f, BoneOut + 0.08f), ballHeights, ballRadii);

            var mesh = new Mesh { name = "Hueso" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.SetUVs(0, new Vector2[vertices.Count]);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
