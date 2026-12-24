using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace GranVia.Crowd
{
    /// <summary>Un cuerpo que ya se ha quedado en el suelo sin su muñeco, para las cámaras (ver <see cref="CrowdCorpses"/>).</summary>
    public struct CrowdCorpse
    {
        /// <summary>La caja en la que cabe, con todo lo que ha soltado.</summary>
        public float3 Center;
        public float3 Extents;

        /// <summary>Dónde quedó la cadera: para medir la distancia a la cámara.</summary>
        public float3 Hips;

        public Entity Agent;

        /// <summary>Sus piezas, seguidas, entre las de su página. Ninguna: ya no está.</summary>
        public int FirstPiece;
        public int PieceCount;

        /// <summary>Lejos de la cámara, no da sombra.</summary>
        public bool Shadowless;

        /// <summary>No está roto: aún puede reventarlo una granada.</summary>
        public bool Whole;
    }

    /// <summary>
    /// Los cuerpos desmembrados que ya se han quedado quietos, y los enteros que han cedido su muñeco a otro. Siguen en el
    /// suelo toda la partida, y en una larga son más de diez mil: lo que guarde cada uno, sea lo que sea, se multiplica por eso.
    ///
    /// Antes cada uno era un objeto de la escena con una copia entera de su malla (0,4 MB de la gráfica y 0,9 MB del PC), y
    /// una partida larga llenaba la gráfica. Ahora todos los que se han roto igual dibujan la misma malla, la que ya hizo
    /// <see cref="CrowdCutMesh"/> o <see cref="CrowdHalfMesh"/>, y cada uno guarda solo en qué postura quedó: una matriz por
    /// hueso, unos 3 KB. El shader (_CROWD_POSE) lleva cada vértice a su sitio con ellas, que es lo mismo que hace la gráfica
    /// con el muñeco mientras cae, así que se ven igual.
    ///
    /// Van por páginas: cada una es un trozo de la memoria de la gráfica que se va llenando, y lo escrito ya no se toca, salvo
    /// en las de los enteros: el que se quita (<see cref="TakeWhole"/>) deja su sitio al siguiente. Se dibujan como la multitud
    /// (ver <see cref="CrowdRenderer"/>). Nunca un GameObject, una malla o un material por cuerpo.
    /// </summary>
    public sealed unsafe class CrowdCorpses : IDisposable
    {
        /// <summary>Los cuerpos y las piezas que caben en una página (3,3 MB). Un cuerpo suele llevar siete u ocho piezas.</summary>
        internal const int PageCorpses = 1024;
        internal const int PagePieces = 8192;

        /// <summary>Lo más que lleva uno: el cuerpo, el sombrero, las gafas y un hueso por cada lado de cada corte.</summary>
        private const int MaxPieces = 3 + 2 * DismemberPlan.JointCount;

        /// <summary>Y lo más que lleva un entero: siempre se le guarda el hueco para todo, y así vale para otro.</summary>
        private const int WholePieces = 3;

        private const int MatrixFloats = 12; // Sus cuatro columnas, sin la última fila (siempre 0, 0, 0, 1).
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int GreyId = Shader.PropertyToID("_Grey");
        private static readonly int CutId = Shader.PropertyToID("_Cut");
        private const string SkinnedKeyword = "_SKINNED";
        private const string PoseKeyword = "_CROWD_POSE";

        private sealed class Page
        {
            public int Index;
            public GraphicsBuffer Memory;
            public BatchID Batch;
            public int Corpses;
            public int Pieces;

            /// <summary>Lo que se dibuja en ella: cada malla con su material, y su sitio en <see cref="_pairs"/>.</summary>
            public readonly Dictionary<(Mesh, Material), int> Pairs = new Dictionary<(Mesh, Material), int>();
        }

        private readonly BatchRendererGroup _group;
        private readonly BatchFilterSettings _filter;
        private readonly Dictionary<(Material, bool), Material> _materials = new Dictionary<(Material, bool), Material>();
        private readonly List<Page> _pages = new List<Page>(); // null: página libre.
        private readonly Stack<int> _freePairs = new Stack<int>();
        private readonly List<CrowdView> _views = new List<CrowdView>();
        private Page _brokenPage; // La que se está llenando de desmembrados y la de los enteros.
        private Page _wholePage;
        private int _openPages;
        private readonly List<int> _whole = new List<int>(); // Los enteros: su sitio en _corpses.
        private readonly List<int> _freeWhole = new List<int>(); // Los sitios que han dejado otros enteros.

        // De todas las páginas, una detrás de otra.
        private NativeList<CrowdCorpse> _corpses = new NativeList<CrowdCorpse>(Allocator.Persistent);
        private NativeList<int> _filled = new NativeList<int>(Allocator.Persistent); // Cuántos cuerpos se han puesto en cada una.
        private NativeList<int> _pieces = new NativeList<int>(Allocator.Persistent); // La pareja de cada pieza; ~pareja si no da sombra.
        private NativeList<CrowdDrawPair> _pairs = new NativeList<CrowdDrawPair>(Allocator.Persistent);

        // Dónde empieza cada dato en una página, en palabras de 4 bytes.
        private readonly int _boneCount;
        private readonly int _posesAt;
        private readonly int _placesAt;
        private readonly int _inversesAt;
        private readonly int _phasesAt;
        private readonly int _looksAt;
        private readonly int _pageSize;

        // El cadáver que se está poniendo, su página y su número en ella.
        private CrowdCorpse _new;
        private Page _page;
        private int _at;
        private CrowdBounds _newBounds;
        private NativeArray<float> _pose;
        private NativeArray<float> _places;
        private NativeArray<float> _inverses;
        private NativeArray<float> _phases;
        private NativeArray<float> _looks;

        private CrowdBounds _bounds = CrowdBounds.Empty;
        private JobHandle _culling;
        private int _usedViews;

        public int Count { get; private set; }

        /// <param name="body">El cuerpo del prefab del muñeco: cuántos huesos tiene y cómo se dibuja.</param>
        public CrowdCorpses(SkinnedMeshRenderer body)
        {
            // Al principio, una matriz de ceros: lo que lee el shader de una propiedad que no está. Las medidas son múltiplos de 16 bytes.
            _boneCount = body.bones.Length;
            _posesAt = 16;
            _placesAt = _posesAt + PageCorpses * _boneCount * MatrixFloats;
            _inversesAt = _placesAt + PagePieces * MatrixFloats;
            _phasesAt = _inversesAt + PagePieces * MatrixFloats;
            _looksAt = _phasesAt + PagePieces;
            _pageSize = _looksAt + PagePieces;

            _pose = new NativeArray<float>(_boneCount * MatrixFloats, Allocator.Persistent);
            _places = new NativeArray<float>(MaxPieces * MatrixFloats, Allocator.Persistent);
            _inverses = new NativeArray<float>(MaxPieces * MatrixFloats, Allocator.Persistent);
            _phases = new NativeArray<float>(MaxPieces, Allocator.Persistent);
            _looks = new NativeArray<float>(MaxPieces, Allocator.Persistent);

            _filter = new BatchFilterSettings
            {
                layer = CrowdRagdoll.BodyLayer,
                renderingLayerMask = body.renderingLayerMask,
                motionMode = MotionVectorGenerationMode.Camera,
                shadowCastingMode = body.shadowCastingMode,
                receiveShadows = body.receiveShadows,
            };
            _group = new BatchRendererGroup(OnPerformCulling, IntPtr.Zero);
            _group.SetEnabledViewTypes(CrowdView.SeenBy);
            RenderPipelineManager.beginContextRendering += OnBeginRendering;
        }

        public void Dispose()
        {
            RenderPipelineManager.beginContextRendering -= OnBeginRendering;
            _culling.Complete();
            foreach (Page page in _pages)
            {
                page?.Memory.Dispose();
            }

            _group.Dispose();
            foreach (Material material in _materials.Values)
            {
                Object.Destroy(material);
            }

            DisposeViews();
            _corpses.Dispose();
            _filled.Dispose();
            _pieces.Dispose();
            _pairs.Dispose();
            _pose.Dispose();
            _places.Dispose();
            _inverses.Dispose();
            _phases.Dispose();
            _looks.Dispose();
        }

        // ------------------------------------------------------------ Poner uno

        /// <summary>
        /// Empieza el cadáver de <paramref name="agent"/>. Después van sus piezas (<see cref="AddBody"/> y
        /// <see cref="AddPiece"/>) y, al final, <see cref="End"/>.
        /// </summary>
        public void Begin(Entity agent, Vector3 hips, bool shadowless, bool whole = false)
        {
            int free = _freeWhole.Count - 1;
            if (whole && free >= 0)
            {
                _page = _pages[_freeWhole[free] / PageCorpses];
                _at = _freeWhole[free] % PageCorpses;
                _freeWhole.RemoveAt(free);
            }
            else
            {
                ref Page page = ref whole ? ref _wholePage : ref _brokenPage;
                if (page == null || page.Corpses == PageCorpses || page.Pieces + MaxPieces > PagePieces)
                {
                    page = OpenPage();
                }

                _page = page;
                _at = page.Corpses;
            }

            int firstPiece = whole ? _at * WholePieces : _page.Pieces;
            _new = new CrowdCorpse { Agent = agent, Hips = hips, FirstPiece = firstPiece, Shadowless = shadowless, Whole = whole };
            _newBounds = CrowdBounds.Empty;
        }

        /// <summary>El cuerpo, en la postura que tienen ahora sus huesos.</summary>
        /// <param name="material">De <see cref="Share"/>.</param>
        /// <param name="bounds">La caja en la que cabe, en el mundo.</param>
        public void AddBody(Mesh mesh, Material material, Transform[] bones, float look, Bounds bounds)
        {
            // Respecto a la cadera y no al origen del mundo: a cientos de metros de él, a los decimales les faltaría precisión.
            Vector3 origin = _new.Hips;
            NativeArray<Matrix4x4> bindposes = mesh.GetBindposes();
            for (int i = 0; i < _boneCount; i++)
            {
                Matrix4x4 bone = bones[i].localToWorldMatrix;
                bone.m03 -= origin.x;
                bone.m13 -= origin.y;
                bone.m23 -= origin.z;
                Matrix4x4 pose = bone * bindposes[i];
                for (int k = 0; k < MatrixFloats; k++)
                {
                    _pose[i * MatrixFloats + k] = pose[k / 4, k % 4]; // Por filas: cada una, una carga en el shader.
                }
            }

            int start = _posesAt + _at * _pose.Length;
            _page.Memory.SetData(_pose, 0, start, _pose.Length);
            Add(mesh, material, Matrix4x4.Translate(origin), look, bounds, true, start / 4);
        }

        /// <summary>Algo suelto que no se dobla: el sombrero, las gafas o un hueso que asoma. Siempre después del cuerpo.</summary>
        /// <param name="piece">Con qué trozo del cuerpo va (ver <see cref="CrowdCutMesh.PieceOf"/>), o <see cref="CrowdDolls.Fallen"/>.</param>
        public void AddPiece(Mesh mesh, Material material, Matrix4x4 place, float look, Bounds bounds, bool castsShadow, int piece) =>
            Add(mesh, material, place, look, bounds, castsShadow, CrowdDolls.Link(_new.PieceCount, piece));

        /// <param name="phase">En el shader, _AnimPhase: en un cadáver, la fila en la que empieza su postura; en lo suelto, <see cref="CrowdDolls.Link"/>.</param>
        private void Add(Mesh mesh, Material material, Matrix4x4 place, float look, Bounds bounds, bool castsShadow, float phase)
        {
            int piece = _new.PieceCount++;
            Matrix4x4 inverse = place.inverse;
            for (int k = 0; k < MatrixFloats; k++)
            {
                _places[piece * MatrixFloats + k] = place[k % 3, k / 3];
                _inverses[piece * MatrixFloats + k] = inverse[k % 3, k / 3];
            }

            _phases[piece] = phase;
            _looks[piece] = look;
            int pair = Pair(mesh, material);
            _culling.Complete();
            _pieces[_page.Index * PagePieces + _new.FirstPiece + piece] = castsShadow ? pair : ~pair;
            _newBounds.Include(bounds.center, bounds.extents);
        }

        public void End()
        {
            int first = _new.FirstPiece, count = _new.PieceCount;
            _page.Memory.SetData(_places, 0, _placesAt + first * MatrixFloats, count * MatrixFloats);
            _page.Memory.SetData(_inverses, 0, _inversesAt + first * MatrixFloats, count * MatrixFloats);
            _page.Memory.SetData(_phases, 0, _phasesAt + first, count);
            _page.Memory.SetData(_looks, 0, _looksAt + first, count);

            _new.Center = 0.5f * (_newBounds.Min + _newBounds.Max);
            _new.Extents = 0.5f * (_newBounds.Max - _newBounds.Min);
            _culling.Complete();
            int site = _page.Index * PageCorpses + _at;
            _corpses[site] = _new;
            if (_new.Whole)
            {
                _whole.Add(site);
            }

            if (_at == _page.Corpses)
            {
                _page.Pieces = first + (_new.Whole ? WholePieces : count);
                _filled[_page.Index] = ++_page.Corpses;
            }

            Count++;

            _bounds.Include(_new.Center, _new.Extents);
            _group.SetGlobalBounds(new Bounds(0.5f * (_bounds.Min + _bounds.Max), _bounds.Max - _bounds.Min));
        }

        /// <summary>
        /// El material con el que los cadáveres hacen las veces de <paramref name="source"/>, uno para todos. En un muerto ya gris
        /// del todo, de uno a otro solo cambia la ropa, y esa la dice cada pieza.
        /// </summary>
        /// <param name="linear">Ese gris, en espacio lineal.</param>
        /// <param name="posed">Es el del cuerpo: el shader lo pone en su postura.</param>
        public Material Share(Material source, Color linear, bool posed)
        {
            if (!_materials.TryGetValue((source, posed), out Material shared)) // En un entero, las gafas llevan el del cuerpo.
            {
                shared = new Material(source) { name = source.name + " (cadáver)", hideFlags = HideFlags.DontSave };
                shared.SetColor(BaseColorId, linear.gamma); // Los materiales pasan sus colores de gamma a lineal al dibujar.
                shared.SetVector(GreyId, Vector4.zero);
                shared.SetVector(CutId, Vector4.zero);
                if (posed)
                {
                    shared.DisableKeyword(SkinnedKeyword);
                    shared.EnableKeyword(PoseKeyword);
                }

                _materials.Add((source, posed), shared);
            }

            return shared;
        }

        /// <summary>El sitio en <see cref="_pairs"/> de una malla con su material, en la página de ahora.</summary>
        private int Pair(Mesh mesh, Material material)
        {
            if (_page.Pairs.TryGetValue((mesh, material), out int index))
            {
                return index;
            }

            _culling.Complete();
            var pair = new CrowdDrawPair { Mesh = _group.RegisterMesh(mesh), Material = _group.RegisterMaterial(material), Batch = _page.Batch };
            if (_freePairs.Count > 0)
            {
                index = _freePairs.Pop();
                _pairs[index] = pair;
            }
            else
            {
                index = _pairs.Length;
                _pairs.Add(pair);
            }

            _page.Pairs.Add((mesh, material), index);
            return index;
        }

        // ------------------------------------------------------------ Los enteros

        public int WholeCount => _whole.Count;

        /// <summary>El número <paramref name="index"/> (de <see cref="WholeCount"/>) y su sitio, para <see cref="TakeWhole"/>.</summary>
        public CrowdCorpse Whole(int index, out int site)
        {
            site = _whole[index];
            return _corpses[site];
        }

        /// <summary>El sitio del más lejano a <paramref name="from"/>; -1 si no hay ninguno a más de esa distancia (al cuadrado).</summary>
        public int FarthestWhole(float3 from, float beyondSq)
        {
            int farthest = -1;
            var corpses = (CrowdCorpse*)_corpses.GetUnsafeReadOnlyPtr();
            foreach (int site in _whole)
            {
                float distanceSq = math.distancesq(corpses[site].Hips, from);
                if (distanceSq > beyondSq)
                {
                    farthest = site;
                    beyondSq = distanceSq;
                }
            }

            return farthest;
        }

        /// <summary>Lo quita: lo revienta una granada o pasa a la malla tumbada. Dice de quién era (ninguno si ya no estaba).</summary>
        public Entity TakeWhole(int site)
        {
            int index = _whole.IndexOf(site);
            if (index < 0)
            {
                return Entity.Null;
            }

            _whole.RemoveAtSwapBack(index);
            _freeWhole.Add(site);
            _culling.Complete();
            CrowdCorpse corpse = _corpses[site];
            corpse.PieceCount = 0;
            _corpses[site] = corpse;
            Count--;
            return corpse.Agent;
        }

        // ------------------------------------------------------------ Páginas

        private Page OpenPage()
        {
            _culling.Complete();
            int index = _pages.IndexOf(null);
            if (index < 0)
            {
                index = _pages.Count;
                _pages.Add(null);
                _corpses.Resize(_pages.Count * PageCorpses, NativeArrayOptions.ClearMemory);
                _pieces.Resize(_pages.Count * PagePieces, NativeArrayOptions.ClearMemory);
                _filled.Resize(_pages.Count, NativeArrayOptions.ClearMemory);
                DisposeViews(); // Se quedan cortas.
            }

            var page = new Page { Index = index, Memory = new GraphicsBuffer(GraphicsBuffer.Target.Raw, _pageSize, sizeof(float)) };
            page.Memory.SetData(new float[_posesAt], 0, 0, _posesAt);
            var metadata = new NativeArray<MetadataValue>(4, Allocator.Temp)
            {
                [0] = CrowdRenderer.PerInstance("unity_ObjectToWorld", _placesAt * sizeof(float)),
                [1] = CrowdRenderer.PerInstance("unity_WorldToObject", _inversesAt * sizeof(float)),
                [2] = CrowdRenderer.PerInstance("_AnimPhase", _phasesAt * sizeof(float)),
                [3] = CrowdRenderer.PerInstance("_Look", _looksAt * sizeof(float)),
            };
            page.Batch = _group.AddBatch(metadata, page.Memory.bufferHandle);
            metadata.Dispose();
            _pages[index] = page;
            _openPages++;
            return page;
        }

        private void ClosePage(Page page)
        {
            foreach (int index in page.Pairs.Values)
            {
                _group.UnregisterMesh(_pairs[index].Mesh);
                _group.UnregisterMaterial(_pairs[index].Material);
                _freePairs.Push(index);
            }

            _group.RemoveBatch(page.Batch);
            page.Memory.Dispose();
            _filled[page.Index] = 0;
            _pages[page.Index] = null;
            _brokenPage = _brokenPage == page ? null : _brokenPage;
            _wholePage = _wholePage == page ? null : _wholePage;
            _freeWhole.RemoveAll(site => site / PageCorpses == page.Index);
            _openPages--;
        }

        /// <summary>
        /// Quita los que ya no tienen peatón (al volver a llenar la calle) y deja sin sombra los que están lejos de la cámara.
        /// Cada página se suelta cuando no le queda ninguno. No hace falta en cada frame.
        /// </summary>
        /// <param name="shadowDistance">Metros a partir de los que no dan sombra.</param>
        /// <param name="margin">Metros de margen al pasar de una cosa a la otra, para no parpadear.</param>
        public void Sweep(EntityStorageInfoLookup agents, Vector3 camera, float shadowDistance, float margin)
        {
            if (_openPages == 0)
            {
                return;
            }

            _culling.Complete();
            using var left = new NativeArray<int>(_pages.Count, Allocator.TempJob);
            new SweepCorpsesJob
            {
                Agents = agents,
                Camera = camera,
                ShadowFrom = shadowDistance - margin,
                ShadowTo = shadowDistance + margin,
                Corpses = _corpses.AsArray(),
                Filled = _filled.AsArray(),
                Left = left,
            }.Run();

            for (int i = _whole.Count - 1; i >= 0; i--)
            {
                if (_corpses[_whole[i]].PieceCount == 0)
                {
                    _freeWhole.Add(_whole[i]);
                    _whole.RemoveAtSwapBack(i);
                }
            }

            Count = 0;
            for (int i = 0; i < left.Length; i++)
            {
                Count += left[i];
                if (left[i] == 0 && _pages[i] != null)
                {
                    ClosePage(_pages[i]);
                }
            }

            _bounds = Count > 0 ? _bounds : CrowdBounds.Empty;
        }

        // ------------------------------------------------------------ Dibujar

        private void OnBeginRendering(ScriptableRenderContext context, List<Camera> cameras)
        {
            _culling.Complete();
            _culling = default;
            _usedViews = 0;
        }

        private void DisposeViews()
        {
            foreach (CrowdView view in _views)
            {
                view.Dispose();
            }

            _views.Clear();
            _usedViews = 0;
        }

        private JobHandle OnPerformCulling(BatchRendererGroup group, BatchCullingContext context, BatchCullingOutput output, IntPtr userContext)
        {
            if (Count == 0 || !CrowdView.Sees(context, _filter.layer))
            {
                return default;
            }

            if (_usedViews == _views.Count)
            {
                _views.Add(new CrowdView(_pages.Count, PagePieces));
            }

            CrowdView view = _views[_usedViews++];
            bool shadow = context.viewType == BatchCullingViewType.Light;
            int splitBits = shadow ? context.cullingSplits.Length : 0;
            var frustum = new NativeReference<CrowdFrustum>(Allocator.TempJob, NativeArrayOptions.UninitializedMemory)
            {
                Value = new CrowdFrustum(context, QualitySettings.shadowProjection),
            };
            JobHandle culled = new CullCorpsesJob
            {
                Frustum = frustum,
                Corpses = _corpses.AsArray(),
                Filled = _filled.AsArray(),
                Pieces = _pieces.AsArray(),
                Shadow = shadow,
                SplitBits = splitBits,
                Visible = view.Visible,
                Counts = view.Counts,
            }.ScheduleParallel(_pages.Count, 1, default);
            JobHandle emitted = new EmitCrowdJob
            {
                Pairs = _pairs.AsArray(),
                Visible = view.Visible,
                Counts = view.Counts,
                Blocks = _pages.Count,
                BlockSize = PagePieces,
                SplitBits = splitBits,
                Filter = _filter,
                Output = (BatchCullingOutputDrawCommands*)output.drawCommands.GetUnsafePtr(),
            }.Schedule(culled);
            frustum.Dispose(culled);
            _culling = JobHandle.CombineDependencies(_culling, emitted);
            return emitted;
        }
    }

    /// <summary>Aparta las piezas de los cadáveres que se ven desde una cámara o en una sombra. Cada página escribe en su trozo.</summary>
    [BurstCompile]
    public unsafe struct CullCorpsesJob : IJobFor
    {
        [ReadOnly] public NativeReference<CrowdFrustum> Frustum;
        [ReadOnly] public NativeArray<CrowdCorpse> Corpses;
        [ReadOnly] public NativeArray<int> Filled;
        [ReadOnly] public NativeArray<int> Pieces;

        /// <summary>Es una sombra: no cuenta lo que no la da.</summary>
        public bool Shadow;

        /// <summary>Bits de la clave para las cascadas de sombra (0 en las cámaras).</summary>
        public int SplitBits;
        [WriteOnly, NativeDisableParallelForRestriction] public NativeArray<CrowdVisible> Visible;
        [WriteOnly] public NativeArray<int> Counts;

        public void Execute(int page)
        {
            ref readonly CrowdFrustum frustum = ref *(CrowdFrustum*)Frustum.GetUnsafeReadOnlyPtr();
            var corpse = (CrowdCorpse*)Corpses.GetUnsafeReadOnlyPtr() + page * CrowdCorpses.PageCorpses;
            var pieces = (int*)Pieces.GetUnsafeReadOnlyPtr() + page * CrowdCorpses.PagePieces;
            var visible = (CrowdVisible*)Visible.GetUnsafePtr() + page * CrowdCorpses.PagePieces;
            int found = 0;
            for (int left = Filled[page]; left > 0; left--, corpse++)
            {
                if (corpse->PieceCount == 0 || (Shadow && corpse->Shadowless))
                {
                    continue;
                }

                int splits = frustum.Test(corpse->Center, corpse->Extents);
                if (splits == 0)
                {
                    continue;
                }

                splits &= (1 << SplitBits) - 1;
                int end = corpse->FirstPiece + corpse->PieceCount;
                for (int i = corpse->FirstPiece; i < end; i++)
                {
                    int pair = pieces[i];
                    if (pair < 0)
                    {
                        if (Shadow)
                        {
                            continue;
                        }

                        pair = ~pair;
                    }

                    visible[found++] = new CrowdVisible { Key = pair << SplitBits | splits, Slot = i };
                }
            }

            Counts[page] = found;
        }
    }

    /// <summary>Repasa los cadáveres: quién sigue teniendo peatón y quién está lejos (ver <see cref="CrowdCorpses.Sweep"/>).</summary>
    [BurstCompile]
    public struct SweepCorpsesJob : IJob
    {
        [ReadOnly] public EntityStorageInfoLookup Agents;
        public float3 Camera;

        /// <summary>Más cerca dan sombra; más lejos, no; entre medias, como estuvieran.</summary>
        public float ShadowFrom;
        public float ShadowTo;
        public NativeArray<CrowdCorpse> Corpses;
        [ReadOnly] public NativeArray<int> Filled;

        /// <summary>Cuántos quedan en cada página.</summary>
        public NativeArray<int> Left;

        public void Execute()
        {
            for (int page = 0; page < Filled.Length; page++)
            {
                int first = page * CrowdCorpses.PageCorpses;
                for (int i = first; i < first + Filled[page]; i++)
                {
                    CrowdCorpse corpse = Corpses[i];
                    if (corpse.PieceCount == 0)
                    {
                        continue;
                    }

                    if (Agents.Exists(corpse.Agent))
                    {
                        float distance = math.distance(corpse.Hips, Camera);
                        corpse.Shadowless = distance > ShadowTo || (corpse.Shadowless && distance >= ShadowFrom);
                        Left[page]++;
                    }
                    else
                    {
                        corpse.PieceCount = 0;
                    }

                    Corpses[i] = corpse;
                }
            }
        }
    }
}
