using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace GranVia.Crowd
{
    /// <summary>Una pieza del cuerpo suelta, para que se caiga: su malla, centrada, y dónde va en su hueso.</summary>
    public sealed class CrowdLoosePiece
    {
        public Mesh Mesh;

        /// <summary>Índice del hueso que la lleva y sitio del centro de la malla respecto a él.</summary>
        public int Bone;
        public Vector3 Center;
    }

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

        /// <summary>La silueta del primer personaje especial (los especiales van al final de <see cref="_recipes"/>), o -1.</summary>
        private readonly int _special = -1;

        /// <summary>Cuántos personajes especiales hay (las últimas siluetas y las últimas filas de color).</summary>
        private readonly int _specialCount;

        /// <summary>Bit k: el especial k es intocable (<see cref="AgentUntouchable"/>).</summary>
        private readonly int _untouchableMask;
        private Mesh[] _fallen;
        private Mesh[] _limp;
        private int _limpReady;
        private Mesh[] _cameos;
        private readonly Dictionary<int, CrowdLoosePiece> _loose = new Dictionary<int, CrowdLoosePiece>();
        private Source _skinned;
        private Source _single; // La de BuildOne.

        public int SilhouetteCount => _recipes.Count;

        /// <summary>La primera silueta de los cameos (llegan hasta la última); sin cameos, <see cref="SilhouetteCount"/>.</summary>
        public int FirstCameo { get; }

        /// <summary>Material de los cameos, con huesos en vez de VAT, o null si no hay.</summary>
        public Material CameoMaterial => FirstCameo < _recipes.Count ? _wardrobe.BoneMaterial : null;

        /// <summary>Los objetos de las acciones, o null si la gente no hace ninguna.</summary>
        public CrowdPropSet Props => _wardrobe.Props;

        /// <summary>El material con huesos: el de los cameos y el de quien hace alguna acción cerca de la cámara.</summary>
        public Material BoneMaterial => CameoMaterial != null || Props != null ? _wardrobe.BoneMaterial : null;

        /// <summary>El nombre de una silueta si es un cameo, o null.</summary>
        public string CameoName(int silhouette) => _recipes[silhouette].Cameo;

        public CrowdLookBook(CrowdRenderConfig config)
        {
            _wardrobe = config.AnimationProfile.Wardrobe;
            _seed = config.LookSeed;
            if (config.Variety)
            {
                _recipes = CrowdLookRecipes.Create(_wardrobe, config.Silhouettes, _seed, config.LookOdds);
                _outfits = math.max(config.Outfits, 2);
                _formalOutfits = _outfits / 2;
                List<CrowdLookRecipe> specials = CrowdLookRecipes.CreateSpecials(_wardrobe);
                if (specials.Count > 0)
                {
                    _special = _recipes.Count;
                    _specialCount = specials.Count;
                    for (int k = 0; k < specials.Count; k++)
                    {
                        _untouchableMask |= k < 32 && specials[k].Untouchable ? 1 << k : 0;
                    }

                    _recipes.AddRange(specials);
                }

                _colors = CrowdLookPalette.Create(_outfits, _formalOutfits, _seed, specials.ConvertAll(recipe => recipe.Colors));
            }
            else
            {
                _recipes = new List<CrowdLookRecipe> { CrowdLookRecipes.CreateClassic(_wardrobe) };
                _outfits = _formalOutfits = 1;
                _colors = CrowdLookPalette.CreateClassic();
            }

            _owned.Add(_colors);
            int firstCameo = _recipes.FindIndex(recipe => recipe.Cameo != null);
            FirstCameo = firstCameo >= 0 ? firstCameo : _recipes.Count;
        }

        /// <summary>Cómo repartir siluetas y colores entre los agentes al crearlos.</summary>
        public CrowdLookSet ToLookSet() => new CrowdLookSet
        {
            Silhouettes = _recipes.Count,
            FormalSilhouettes = _recipes.FindAll(recipe => recipe.Formal && recipe.Colors == null).Count,
            Outfits = _outfits,
            FormalOutfits = _formalOutfits,
            Seed = _seed,
            Special = _special,
            SpecialCount = _specialCount,
            SpecialOutfit = _outfits,
            UntouchableSpecials = _untouchableMask,
            FirstCameo = FirstCameo,
            HasActions = Props != null,
            CameoActions = CameoActions(),
        };

        private Unity.Collections.FixedList512Bytes<CrowdAction> CameoActions()
        {
            var actions = new Unity.Collections.FixedList512Bytes<CrowdAction>();
            for (int i = FirstCameo; i < _recipes.Count && actions.Length < actions.Capacity; i++)
            {
                actions.Add(AgentActionSystem.CameoAction(_recipes[i].Cameo));
            }

            return actions;
        }

        /// <summary>
        /// Las siluetas con huesos, para quien hace una acción cerca de la cámara (sus animaciones solo están en la textura
        /// de huesos). Las de los cameos son las de siempre.
        /// </summary>
        public Mesh[] BuildActionLevel(Bounds bounds)
        {
            _skinned ??= new Source(_wardrobe.SkinnedMesh, true);
            var meshes = new Mesh[_recipes.Count];
            for (int i = 0; i < meshes.Length; i++)
            {
                if (i >= FirstCameo)
                {
                    meshes[i] = CameoMesh(i, bounds);
                    continue;
                }

                meshes[i] = _skinned.CombineBoneAnimated(_recipes[i].Living, $"Acciones {i}");
                Bounds grown = bounds;
                grown.Expand(0.8f); // Los brazos en alto y los objetos se salen de lo que ocupa quien anda.
                meshes[i].bounds = grown;
                _owned.Add(meshes[i]);
            }

            return meshes;
        }

        /// <summary>La prenda de arriba de una silueta: «Traje», «Marinera»...</summary>
        public string GarmentOf(int silhouette) => _recipes[silhouette].Garment;

        /// <summary>Una silueta suelta, para dibujarla fuera de la multitud. Quien la pide se la guarda: cada vez monta otra. Los cameos no valen (van con huesos): sale la primera.</summary>
        public Mesh BuildOne(Mesh allPieces, int silhouette)
        {
            _single ??= new Source(allPieces, false);
            Mesh mesh = _single.Combine(_recipes[silhouette < FirstCameo ? silhouette : 0].Living, $"{allPieces.name} suelta {silhouette}");
            _owned.Add(mesh);
            return mesh;
        }

        /// <summary>Las siluetas en un nivel de detalle, a partir de la malla con todas las piezas.</summary>
        public Mesh[] BuildLevel(Mesh allPieces)
        {
            var source = new Source(allPieces, false);
            var meshes = new Mesh[_recipes.Count];
            for (int i = 0; i < meshes.Length; i++)
            {
                if (i >= FirstCameo)
                {
                    meshes[i] = CameoMesh(i, allPieces.bounds);
                    continue;
                }

                meshes[i] = source.Combine(_recipes[i].Living, $"{allPieces.name} {i}");
                _owned.Add(meshes[i]);
            }

            return meshes;
        }

        /// <summary>
        /// La malla de un cameo vivo, la misma en todos los niveles de detalle: solo hay uno de cada, así que no compensa
        /// tener más. Sale de la malla con huesos, en reposo; la UV0 dice qué matriz mueve cada vértice.
        /// </summary>
        private Mesh CameoMesh(int silhouette, Bounds bounds)
        {
            _cameos ??= new Mesh[_recipes.Count];
            if (_cameos[silhouette] == null)
            {
                _skinned ??= new Source(_wardrobe.SkinnedMesh, true);
                Mesh mesh = _skinned.CombineBoneAnimated(_recipes[silhouette].Living, $"Cameo {_recipes[silhouette].Cameo}");
                bounds.Expand(0.8f); // Raquetas, bastones y guitarras se salen de lo que ocupa la gente.
                mesh.bounds = bounds;
                _cameos[silhouette] = mesh;
                _owned.Add(mesh);
            }

            return _cameos[silhouette];
        }

        /// <summary>Copia del material que lee los colores de cada persona en vez del atlas fijo.</summary>
        public Material Colorize(Material material)
        {
            var copy = new Material(material) { name = material.name + " (gente)", hideFlags = HideFlags.DontSave };
            copy.SetTexture(BaseMapId, _colors);
            copy.SetFloat(LookRowsId, _colors.height); // Con la fila del personaje especial, si la hay.
            _owned.Add(copy);
            return copy;
        }

        /// <summary>Pieza que no se parte con el tajo: va entera con la mitad de arriba.</summary>
        private const string WholeUpperPiece = "Extra_Mochila";

        /// <summary>La piel, bajo la ropa: en el corte, lo de dentro de ella es carne y lo de fuera, ropa.</summary>
        private const string SkinPiece = "Cuerpo_Base";

        private static readonly Dictionary<Mesh, RangeInt> WholeUpper = new Dictionary<Mesh, RangeInt>();
        private static readonly Dictionary<Mesh, RangeInt> Skin = new Dictionary<Mesh, RangeInt>();

        /// <summary>
        /// Los vértices de un cuerpo caído que no se parten con el tajo (la mochila): van enteros con la mitad de arriba.
        /// Longitud 0 si no hay.
        /// </summary>
        public static RangeInt WholeUpperVertices(Mesh fallenBody) =>
            fallenBody != null && WholeUpper.TryGetValue(fallenBody, out RangeInt range) ? range : default;

        /// <summary>Los vértices de la piel de un cuerpo caído (lo que va bajo la ropa). Longitud 0 si no se sabe.</summary>
        public static RangeInt SkinVertices(Mesh fallenBody) =>
            fallenBody != null && Skin.TryGetValue(fallenBody, out RangeInt range) ? range : default;

        /// <summary>El cuerpo caído de una silueta, con huesos. Se crea la primera vez que muere alguien así.</summary>
        public Mesh FallenBody(int silhouette)
        {
            _fallen ??= new Mesh[_recipes.Count];
            if (_fallen[silhouette] == null)
            {
                _skinned ??= new Source(_wardrobe.SkinnedMesh, true);
                int[] marked = { _wardrobe.FindPiece(WholeUpperPiece), _wardrobe.FindPiece(SkinPiece) };
                var ranges = new RangeInt[marked.Length];
                _fallen[silhouette] = _skinned.Combine(_recipes[silhouette].Fallen, $"Cuerpo {silhouette}", marked, ranges);
                if (ranges[0].length > 0)
                {
                    WholeUpper[_fallen[silhouette]] = ranges[0];
                }

                if (ranges[1].length > 0)
                {
                    Skin[_fallen[silhouette]] = ranges[1];
                }

                _owned.Add(_fallen[silhouette]);
            }

            return _fallen[silhouette];
        }

        /// <summary>
        /// El cuerpo de quien va como un muñeco pero sigue vivo: el caído, con sus ojos de siempre. Al morir hay que ponerle
        /// <see cref="FallenBody"/>, que es el que se sabe romper.
        /// </summary>
        public Mesh LimpBody(int silhouette)
        {
            _limp ??= new Mesh[_recipes.Count];
            if (_limp[silhouette] == null)
            {
                _skinned ??= new Source(_wardrobe.SkinnedMesh, true);
                _limp[silhouette] = _skinned.Combine(_recipes[silhouette].Limp, $"Cuerpo vivo {silhouette}");
                _owned.Add(_limp[silhouette]);
            }

            return _limp[silhouette];
        }

        /// <summary>Deja hecho el <see cref="LimpBody"/> de una silueta más. Llamado cada fotograma, los hace todos sin que se note.</summary>
        public void PrepareLimpBody()
        {
            if (_limpReady < _recipes.Count)
            {
                LimpBody(_limpReady++);
            }
        }

        /// <summary>El sombrero suelto de una silueta, o null si no lleva.</summary>
        public Mesh LooseHat(int silhouette) => _wardrobe.LooseHat(_recipes[silhouette].Hat);

        /// <summary>Las gafas sueltas de una silueta, o null si no lleva.</summary>
        public CrowdLoosePiece LooseGlasses(int silhouette)
        {
            int piece = _recipes[silhouette].Glasses;
            if (piece < 0)
            {
                return null;
            }

            if (!_loose.TryGetValue(piece, out CrowdLoosePiece loose))
            {
                _skinned ??= new Source(_wardrobe.SkinnedMesh, true);
                loose = _skinned.Detach(piece);
                _loose.Add(piece, loose);
                _owned.Add(loose.Mesh);
            }

            return loose;
        }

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
            private readonly Vector2[] _bones; // UV2: qué matriz de la textura de los cameos mueve cada vértice.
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
                _bones = skinned ? mesh.uv3 : null;
                _weights = skinned ? mesh.boneWeights : null;
                _bindposes = skinned ? mesh.bindposes : null;
                _bounds = mesh.bounds;
                _pieces = new int[mesh.subMeshCount][];
                for (int s = 0; s < _pieces.Length; s++)
                {
                    _pieces[s] = mesh.GetTriangles(s);
                }
            }

            /// <summary>Una combinación sin huesos para el material de los cameos: UV0, su matriz; UV1, el color.</summary>
            public Mesh CombineBoneAnimated(int[] pieces, string name)
            {
                Mesh mesh = Combine(pieces, name, null, null, out List<int> kept);
                mesh.boneWeights = null;
                mesh.bindposes = null;
                mesh.SetUVs(0, Gather(_bones, kept));
                mesh.SetUVs(1, Gather(_uv0, kept));
                return mesh;
            }

            /// <summary>Solo las piezas pedidas y solo sus vértices, en una submalla.</summary>
            public Mesh Combine(int[] pieces, string name) => Combine(pieces, name, null, null);

            /// <summary>
            /// Como el otro, y dice en <paramref name="ranges"/> qué vértices son de cada pieza de <paramref name="marked"/>
            /// (van seguidos; longitud 0 si no está).
            /// </summary>
            public Mesh Combine(int[] pieces, string name, int[] marked, RangeInt[] ranges) => Combine(pieces, name, marked, ranges, out _);

            private Mesh Combine(int[] pieces, string name, int[] marked, RangeInt[] ranges, out List<int> kept)
            {
                var remap = new Dictionary<int, int>();
                kept = new List<int>();
                var triangles = new List<int>();
                foreach (int piece in pieces)
                {
                    int first = kept.Count;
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

                    int at = marked != null ? Array.IndexOf(marked, piece) : -1;
                    if (at >= 0)
                    {
                        ranges[at] = new RangeInt(first, kept.Count - first);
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

            /// <summary>Una pieza sola y sin huesos, en el espacio del hueso que la lleva y con el origen en su centro.</summary>
            public CrowdLoosePiece Detach(int piece)
            {
                Mesh mesh = Combine(new[] { piece }, "Pieza suelta");
                int bone = mesh.boneWeights[0].boneIndex0;
                Matrix4x4 toBone = _bindposes[bone];
                Vector3[] vertices = mesh.vertices;
                Vector3[] normals = mesh.normals;
                var bounds = new Bounds(toBone.MultiplyPoint3x4(vertices[0]), Vector3.zero);
                for (int i = 0; i < vertices.Length; i++)
                {
                    vertices[i] = toBone.MultiplyPoint3x4(vertices[i]);
                    normals[i] = toBone.MultiplyVector(normals[i]).normalized;
                    bounds.Encapsulate(vertices[i]);
                }

                for (int i = 0; i < vertices.Length; i++)
                {
                    vertices[i] -= bounds.center;
                }

                mesh.boneWeights = null;
                mesh.bindposes = null;
                mesh.vertices = vertices;
                mesh.normals = normals;
                mesh.RecalculateBounds();
                return new CrowdLoosePiece { Mesh = mesh, Bone = bone, Center = bounds.center };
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
