using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Saca la calle que rodea a la cámara para montarla en Blender (Tools/Blender/Capsula): la geometría de los
    /// edificios, el suelo y el mobiliario tal como la ha construido el juego, más la luz, el cielo y la cámara.
    /// Solo para el editor, desde DevCapture («exportar RADIO»).
    ///
    /// escena.bin (little endian): "GVSC", versión, número de objetos y, por objeto: nombre, nombre de la malla, ruta
    /// del recurso (si viene de un FBX), shader, matriz local→mundo (16 floats, por columnas) y, si se puede leer la
    /// malla, vértices (posición, normal, color RGBA, uv0, uv1 de 4) y los triángulos de cada submalla con su shader.
    /// Unity: Y arriba, mano izquierda; el script de Blender lo pasa a Z arriba.
    /// escena.json: la cámara, el sol, el ambiente, la niebla y las propiedades del cielo.
    /// </summary>
    public static class DevSceneExport
    {
        public static string Export(Vector3 center, float radius, string folder)
        {
            var renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            var chosen = new List<(MeshRenderer renderer, Mesh mesh)>();
            foreach (MeshRenderer renderer in renderers)
            {
                if (!renderer.enabled || renderer.gameObject.layer == LayerMask.NameToLayer("UI"))
                {
                    continue;
                }

                var filter = renderer.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null)
                {
                    continue;
                }

                // Lo que se ve desde aquí: lo que toca la esfera, más los edificios grandes del fondo.
                Bounds bounds = renderer.bounds;
                float distance = Mathf.Sqrt(bounds.SqrDistance(center));
                if (distance > radius)
                {
                    continue;
                }

                // Las armas y los brazos de la cámara no son la calle.
                if (renderer.gameObject.layer == LayerMask.NameToLayer("Arms") || renderer.GetComponentInParent<Camera>() != null)
                {
                    continue;
                }

                chosen.Add((renderer, filter.sharedMesh));
            }

            int readable = 0;
            string binPath = Path.Combine(folder, "escena.bin");
            using (var writer = new BinaryWriter(File.Create(binPath)))
            {
                writer.Write(Encoding.ASCII.GetBytes("GVSC"));
                writer.Write(1);
                writer.Write(chosen.Count);
                foreach ((MeshRenderer renderer, Mesh mesh) in chosen)
                {
                    WriteString(writer, HierarchyPath(renderer.transform));
                    WriteString(writer, mesh.name);
                    string asset = string.Empty;
#if UNITY_EDITOR
                    asset = UnityEditor.AssetDatabase.GetAssetPath(mesh) ?? string.Empty;
#endif
                    WriteString(writer, asset);
                    Material[] materials = renderer.sharedMaterials;
                    WriteString(writer, materials.Length > 0 && materials[0] != null ? materials[0].shader.name : string.Empty);
                    Matrix4x4 matrix = renderer.localToWorldMatrix;
                    for (int i = 0; i < 16; i++)
                    {
                        writer.Write(matrix[i]);
                    }

                    Bounds local = mesh.bounds; // Para casar los ejes del FBX en Blender.
                    writer.Write(local.min.x); writer.Write(local.min.y); writer.Write(local.min.z);
                    writer.Write(local.max.x); writer.Write(local.max.y); writer.Write(local.max.z);
                    bool canRead = mesh.isReadable && string.IsNullOrEmpty(asset);
                    writer.Write(canRead ? 1 : 0);
                    if (!canRead)
                    {
                        continue;
                    }

                    readable++;
                    WriteMesh(writer, mesh, materials);
                }
            }

            File.WriteAllText(Path.Combine(folder, "escena.json"), Describe(center, radius));
            return $"exportar: {chosen.Count} objetos ({readable} con su malla, el resto de un FBX) en {binPath}";
        }

        private static void WriteMesh(BinaryWriter writer, Mesh mesh, Material[] materials)
        {
            Vector3[] positions = mesh.vertices;
            Vector3[] normals = mesh.normals;
            Color[] colors = mesh.colors;
            var uv0 = new List<Vector2>();
            var uv1 = new List<Vector4>();
            mesh.GetUVs(0, uv0);
            mesh.GetUVs(1, uv1);
            int count = positions.Length;
            writer.Write(count);
            for (int i = 0; i < count; i++)
            {
                Vector3 p = positions[i];
                Vector3 n = normals.Length == count ? normals[i] : Vector3.up;
                Color c = colors.Length == count ? colors[i] : Color.white;
                Vector2 a = uv0.Count == count ? uv0[i] : Vector2.zero;
                Vector4 b = uv1.Count == count ? uv1[i] : Vector4.zero;
                writer.Write(p.x); writer.Write(p.y); writer.Write(p.z);
                writer.Write(n.x); writer.Write(n.y); writer.Write(n.z);
                writer.Write(c.r); writer.Write(c.g); writer.Write(c.b); writer.Write(c.a);
                writer.Write(a.x); writer.Write(a.y);
                writer.Write(b.x); writer.Write(b.y); writer.Write(b.z); writer.Write(b.w);
            }

            writer.Write(mesh.subMeshCount);
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                Material material = s < materials.Length ? materials[s] : null;
                WriteString(writer, material != null ? material.shader.name : string.Empty);
                WriteString(writer, material != null ? material.name : string.Empty);
                int[] triangles = mesh.GetTriangles(s);
                writer.Write(triangles.Length);
                foreach (int index in triangles)
                {
                    writer.Write(index);
                }
            }
        }

        private static string Describe(Vector3 center, float radius)
        {
            var json = new StringBuilder("{\n");
            Camera camera = Camera.main;
            if (camera != null)
            {
                Transform t = camera.transform;
                json.Append($"  \"camara\": {{\"posicion\": {V(t.position)}, \"delante\": {V(t.forward)}, \"arriba\": {V(t.up)}, \"fov\": {F(camera.fieldOfView)}}},\n");
            }

            Light sun = RenderSettings.sun;
            if (sun == null)
            {
                foreach (Light light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                {
                    if (light.type == LightType.Directional && light.enabled && (sun == null || light.intensity > sun.intensity))
                    {
                        sun = light;
                    }
                }
            }

            if (sun != null)
            {
                Color c = sun.color;
                json.Append($"  \"sol\": {{\"hacia\": {V(-sun.transform.forward)}, \"color\": [{F(c.r)}, {F(c.g)}, {F(c.b)}], \"intensidad\": {F(sun.intensity)}, \"sombra\": {F(sun.shadowStrength)}}},\n");
            }

            json.Append($"  \"ambiente\": {{\"cielo\": {C(RenderSettings.ambientSkyColor)}, \"horizonte\": {C(RenderSettings.ambientEquatorColor)}, \"suelo\": {C(RenderSettings.ambientGroundColor)}, \"intensidad\": {F(RenderSettings.ambientIntensity)}}},\n");
            json.Append($"  \"niebla\": {{\"activa\": {(RenderSettings.fog ? "true" : "false")}, \"color\": {C(RenderSettings.fogColor)}, \"densidad\": {F(RenderSettings.fogDensity)}, \"inicio\": {F(RenderSettings.fogStartDistance)}, \"fin\": {F(RenderSettings.fogEndDistance)}}},\n");
            json.Append($"  \"tinte_sombra\": {V4(Shader.GetGlobalVector("_CityShadowTint"))},\n");
            json.Append($"  \"centro\": {V(center)}, \"radio\": {F(radius)},\n");

            json.Append("  \"cielo\": {");
            Material sky = RenderSettings.skybox;
            if (sky != null)
            {
                json.Append($"\"shader\": \"{sky.shader.name}\"");
                Shader shader = sky.shader;
                for (int i = 0; i < shader.GetPropertyCount(); i++)
                {
                    string name = shader.GetPropertyName(i);
                    switch (shader.GetPropertyType(i))
                    {
                        case UnityEngine.Rendering.ShaderPropertyType.Color:
                            json.Append($", \"{name}\": {C(sky.GetColor(name))}");
                            break;
                        case UnityEngine.Rendering.ShaderPropertyType.Vector:
                            json.Append($", \"{name}\": {V4(sky.GetVector(name))}");
                            break;
                        case UnityEngine.Rendering.ShaderPropertyType.Float:
                        case UnityEngine.Rendering.ShaderPropertyType.Range:
                            json.Append($", \"{name}\": {F(sky.GetFloat(name))}");
                            break;
                    }
                }
            }

            json.Append("}\n}\n");
            return json.ToString();
        }

        private static string HierarchyPath(Transform t)
        {
            string path = t.name;
            for (Transform parent = t.parent; parent != null; parent = parent.parent)
            {
                path = parent.name + "/" + path;
            }

            return path;
        }

        private static void WriteString(BinaryWriter writer, string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value ?? string.Empty);
            writer.Write(bytes.Length);
            writer.Write(bytes);
        }

        private static string F(float value) => value.ToString("0.#####", CultureInfo.InvariantCulture);
        private static string V(Vector3 v) => $"[{F(v.x)}, {F(v.y)}, {F(v.z)}]";
        private static string V4(Vector4 v) => $"[{F(v.x)}, {F(v.y)}, {F(v.z)}, {F(v.w)}]";
        private static string C(Color c) => $"[{F(c.r)}, {F(c.g)}, {F(c.b)}, {F(c.a)}]";
    }
}
