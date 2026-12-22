using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GranVia.Environment
{
    /// <summary>
    /// Piezas hechas por código con <see cref="CityMesh"/> y el material de fachadas (monumentos, setos, mobiliario de
    /// las otras ciudades): cada una con dos niveles de detalle, como los edificios de <see cref="CityBlocks"/>. Las
    /// que se repiten se construyen una vez como plantilla y se copian (comparten malla).
    /// </summary>
    public sealed class CityPieces
    {
        private readonly Transform _root;
        private readonly Material _material;
        private readonly List<Mesh> _meshes;
        private readonly CityMesh _builder = new CityMesh();
        private readonly Transform _templates;

        public CityPieces(Transform root, Material material, List<Mesh> meshes)
        {
            _root = root;
            _material = material;
            _meshes = meshes;
            _templates = new GameObject("Plantillas").transform;
            _templates.SetParent(root, false);
            _templates.gameObject.SetActive(false);
        }

        public Material Material => _material;

        /// <summary>
        /// Una pieza única en coordenadas de mundo. <paramref name="build"/> recibe la malla y si es la de cerca.
        /// <paramref name="nearCut"/>: alto en pantalla por debajo del cual pasa a la de lejos.
        /// </summary>
        public GameObject Place(string name, Action<CityMesh, bool> build, float nearCut = 0.24f, float farCut = 0.002f, float bevel = 0.1f)
        {
            var piece = new GameObject(name);
            piece.transform.SetParent(_root, false);
            piece.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            AddLevels(piece.transform, build, nearCut, farCut, bevel);
            piece.isStatic = true;
            return piece;
        }

        /// <summary>Plantilla construida alrededor del origen (el pie en (0, 0, 0), el frente hacia +Z).</summary>
        public GameObject Template(string name, Action<CityMesh, bool> build, float nearCut = 0.12f, float farCut = 0.01f, float bevel = 0.04f)
        {
            var piece = new GameObject(name);
            piece.transform.SetParent(_templates, false);
            AddLevels(piece.transform, build, nearCut, farCut, bevel);
            return piece;
        }

        /// <summary>Una copia de la plantilla con el pie en <paramref name="foot"/>, girada <paramref name="yaw"/> grados.</summary>
        public GameObject Spawn(GameObject template, Vector3 foot, float yaw, Transform parent = null)
        {
            GameObject copy = UnityEngine.Object.Instantiate(template, foot, Quaternion.Euler(0f, yaw, 0f), parent != null ? parent : _root);
            copy.name = template.name;
            return copy;
        }

        private void AddLevels(Transform parent, Action<CityMesh, bool> build, float nearCut, float farCut, float bevel)
        {
            MeshRenderer near = AddLevel(parent, "Cerca", build, true, bevel);
            MeshRenderer far = AddLevel(parent, "Lejos", build, false, 0f);
            var group = parent.gameObject.AddComponent<LODGroup>();
            group.SetLODs(new[] { new LOD(nearCut, new Renderer[] { near }), new LOD(farCut, new Renderer[] { far }) });
            group.RecalculateBounds();
        }

        private MeshRenderer AddLevel(Transform parent, string name, Action<CityMesh, bool> build, bool detailed, float bevel)
        {
            _builder.Clear();
            _builder.AutoBevel = bevel;
            build(_builder, detailed);
            Mesh mesh = _builder.ToMesh(parent.name + " " + name);
            _meshes.Add(mesh);
            var level = new GameObject(name);
            level.transform.SetParent(parent, false);
            level.AddComponent<MeshFilter>().sharedMesh = mesh;
            var meshRenderer = level.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = _material;
            meshRenderer.shadowCastingMode = ShadowCastingMode.On;
            return meshRenderer;
        }
    }
}
