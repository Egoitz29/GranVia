using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace GranVia.Crowd
{
    /// <summary>
    /// La gente de esta partida: combina las piezas del <see cref="CrowdWardrobe"/> en unas cuantas siluetas
    /// (<see cref="CrowdLookRecipes"/>) y prepara los conjuntos de colores (<see cref="CrowdLookPalette"/>).
    ///
    /// Por qué así, que es lo barato con 50.000 personas:
    ///  - Cada silueta es una malla normal con solo sus piezas: ni entidades por sombrero ni vértices escondidos.
    ///  - Todas comparten material y texturas de animación: cambiar de silueta no cambia de estado en la GPU.
    ///  - El color va aparte, en un float por persona, así que 64 siluetas × 512 conjuntos dan más de 10.000 personas distintas.
    ///  - Los agentes con la misma silueta nacen seguidos (<see cref="CrowdSpawnSystem"/>), juntos en memoria, y se
    ///    dibujan en pocas llamadas. En la calle salen mezclados: su sitio no depende del orden.
    /// </summary>
    public sealed class CrowdLookBook : IDisposable
    {
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int LookRowsId = Shader.PropertyToID("_LookRows");

        private readonly CrowdWardrobe _wardrobe;
        private readonly List<CrowdLookRecipe> _recipes;
        private readonly List<Object> _owned = new List<Object>();
        private readonly Texture2D _colors;
        private readonly int _outfits;
        private readonly int _formalOutfits;
        private readonly uint _seed;
        private Mesh[] _fallen;
        private Source _skinned;

        public int SilhouetteCount => _recipes.Count;

        public CrowdLookBook(CrowdRenderConfig config)
        {
            _wardrobe = config.AnimationProfile.Wardrobe;
            _seed = config.LookSeed;
            if (config.Variety)
            {
                _recipes = CrowdLookRecipes.Create(_wardrobe, config.Silhouettes, _seed, config.LookOdds);
                _outfits = math.max(config.Outfits, 2);
                _formalOutfits = _outfits / 2;
                _colors = CrowdLookPalette.Create(_outfits, _formalOutfits, _seed);
            }
            else
            {
                _recipes = new List<CrowdLookRecipe> { CrowdLookRecipes.CreateClassic(_wardrobe) };
                _outfits = _formalOutfits = 1;
                _colors = CrowdLookPalette.CreateClassic();
            }

            _owned.Add(_colors);
        }

        /// <summary>Cómo repartir siluetas y colores entre los agentes al crearlos.</summary>
        public CrowdLookSet ToLookSet() => new CrowdLookSet
        {
            Silhouettes = _recipes.Count,
            FormalSilhouettes = _recipes.FindAll(recipe => recipe.Formal).Count,
            Outfits = _outfits,
            FormalOutfits = _formalOutfits,
            Seed = _seed,
        };

        /// <summary>Las siluetas en un nivel de detalle, a partir de la malla con todas las piezas.</summary>
        public Mesh[] BuildLevel(Mesh allPieces)
        {
            var source = new Source(allPieces, false);
            var meshes = new Mesh[_recipes.Count];
            for (int i = 0; i < meshes.Length; i++)
            {
                meshes[i] = source.Combine(_recipes[i].Living, $"{allPieces.name} {i}");
                _owned.Add(meshes[i]);
            }

            return meshes;
        }

        /// <summary>Copia del material que lee los colores de cada persona en vez del atlas fijo.</summary>
        public Material Colorize(Material material)
        {
            var copy = new Material(material) { name = material.name + " (gente)", hideFlags = HideFlags.DontSave };
            copy.SetTexture(BaseMapId, _colors);
            copy.SetFloat(LookRowsId, _outfits);
            _owned.Add(copy);
            return copy;
        }

        /// <summary>El cuerpo caído de una silueta, con huesos. Se crea la primera vez que muere alguien así.</summary>
        public Mesh FallenBody(int silhouette)
        {
            _fallen ??= new Mesh[_recipes.Count];
            if (_fallen[silhouette] == null)
            {
                _skinned ??= new Source(_wardrobe.SkinnedMesh, true);
                _fallen[silhouette] = _skinned.Combine(_recipes[silhouette].Fallen, $"Cuerpo {silhouette}");
                _owned.Add(_fallen[silhouette]);
            }

            return _fallen[silhouette];
        }

        /// <summary>El sombrero suelto de una silueta, o null si no lleva.</summary>
        public Mesh LooseHat(int silhouette) => _wardrobe.LooseHat(_recipes[silhouette].Hat);

        public void Dispose()
        {
            foreach (Object item in _owned)
            {
                if (item != null)
                {
                    Object.Destroy(item);
                }
            }

            _owned.Clear();
        }

        /// <summary>Una malla con todas las piezas, leída una sola vez, de la que se sacan combinaciones.</summary>
        private sealed class Source
        {
            private readonly Vector3[] _vertices;
            private readonly Vector3[] _normals;
            private readonly Vector2[] _uv0;
            private readonly Vector2[] _uv1;
            private readonly BoneWeight[] _weights;
            private readonly Matrix4x4[] _bindposes;
            private readonly Bounds _bounds;
            private readonly int[][] _pieces;

            public Source(Mesh mesh, bool skinned)
            {
                _vertices = mesh.vertices;
                _normals = mesh.normals;
                _uv0 = mesh.uv;
                _uv1 = mesh.uv2;
                _weights = skinned ? mesh.boneWeights : null;
                _bindposes = skinned ? mesh.bindposes : null;
                _bounds = mesh.bounds;
                _pieces = new int[mesh.subMeshCount][];
                for (int s = 0; s < _pieces.Length; s++)
                {
                    _pieces[s] = mesh.GetTriangles(s);
                }
            }

            /// <summary>Solo las piezas pedidas y solo sus vértices, en una submalla.</summary>
            public Mesh Combine(int[] pieces, string name)
            {
                var remap = new Dictionary<int, int>();
                var kept = new List<int>();
                var triangles = new List<int>();
                foreach (int piece in pieces)
                {
                    foreach (int index in _pieces[piece])
                    {
                        if (!remap.TryGetValue(index, out int target))
                        {
                            target = kept.Count;
                            remap.Add(index, target);
                            kept.Add(index);
                        }

                        triangles.Add(target);
                    }
                }

                var mesh = new Mesh
                {
                    name = name,
                    hideFlags = HideFlags.DontSave,
                    indexFormat = kept.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16,
                };
                mesh.SetVertices(Gather(_vertices, kept));
                mesh.SetNormals(Gather(_normals, kept));
                mesh.SetUVs(0, Gather(_uv0, kept));
                if (_uv1.Length > 0)
                {
                    mesh.SetUVs(1, Gather(_uv1, kept));
                }

                if (_weights != null)
                {
                    mesh.boneWeights = Gather(_weights, kept);
                    mesh.bindposes = _bindposes;
                }

                mesh.SetTriangles(triangles, 0, false);
                mesh.bounds = _bounds; // Cubre todos los fotogramas de la animación.
                return mesh;
            }

            private static T[] Gather<T>(T[] values, List<int> kept)
            {
                var result = new T[kept.Count];
                for (int i = 0; i < result.Length; i++)
                {
                    result[i] = values[kept[i]];
                }

                return result;
            }
        }
    }
}
