using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Jobs;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace GranVia.Crowd
{
    /// <summary>
    /// Dibuja los muñecos de los muertos (<see cref="CrowdRagdoll"/>), los que caen y los que ya están quietos, con su
    /// sombrero y sus gafas.
    ///
    /// Antes cada uno se dibujaba con los componentes de Unity: una malla con huesos y tres materiales suyos y, ya quieto, una
    /// copia entera de la malla en la gráfica, que había que esperar. Ahora todos comparten mallas y materiales, y de cada uno
    /// solo hay su postura (una matriz por hueso), su sitio y sus colores. Los huesos se leen y se calculan en los demás
    /// núcleos, y a la gráfica va todo junto. El shader (_CROWD_POSE) lleva cada vértice a su sitio, igual que en los
    /// cadáveres desmembrados (<see cref="CrowdCorpses"/>).
    ///
    /// Un muñeco se mueve (<see cref="Move"/>) hasta que se le dice que ya no (<see cref="Settle"/>): entonces su última
    /// postura se queda en la gráfica y no vuelve a costar nada.
    /// </summary>
    public sealed unsafe class CrowdDolls : IDisposable
    {
        /// <summary>Lo que se dibuja de cada muñeco.</summary>
        public enum Part
        {
            Body,
            Hat,
            Glasses,
        }

        internal const int Parts = 3;
        internal const int MatrixFloats = 12; // Una postura, por filas; un sitio, por columnas. Lo que falta siempre es 0, 0, 0, 1.
        private const int ZeroFloats = 16;
        private const int Nothing = -1;
        private const string SkinnedKeyword = "_SKINNED";
        private const string PoseKeyword = "_CROWD_POSE";

        private readonly BatchRendererGroup _group;
        private readonly BatchFilterSettings _filter;
        private readonly Dictionary<(Material, bool), Material> _materials = new Dictionary<(Material, bool), Material>();
        private readonly Dictionary<(Mesh, Material), int> _pairOf = new Dictionary<(Mesh, Material), int>();
        private readonly Dictionary<Mesh, int> _restOf = new Dictionary<Mesh, int>();
        private readonly Dictionary<(AnimationClip, int), int> _fitOf = new Dictionary<(AnimationClip, int), int>();
        private readonly List<CrowdView> _views = new List<CrowdView>();

        private readonly int _boneCount;
        private readonly int _bodyCount;

        /// <summary>Lo que se lee de cada muñeco: sus huesos con física y, detrás, el sombrero y las gafas.</summary>
        private readonly int _stride;
        private readonly int _hips;

        private int _capacity;
        private int _count;
        private GraphicsBuffer _memory;
        private BatchID _batch;
        private TransformAccessArray _transforms;

        // Dónde empieza cada dato, en palabras de 4 bytes. Primero las posturas: las de los que se mueven, seguidas y en el orden
        // de este fotograma, y detrás el sitio fijo de cada uno, para cuando se para. Luego, lo de cada pieza: lo que cambia al
        // moverse y lo que cambia al teñirse.
        private int _posesAt;
        private int _movesAt;
        private int _paintsAt;
        private int _inversesAt;
        private int _phasesAt;
        private int _greysAt;
        private int _cutsAt;
        private int _looksAt;

        private NativeList<CrowdDrawPair> _pairs = new NativeList<CrowdDrawPair>(Allocator.Persistent);
        private NativeList<float4x4> _rests = new NativeList<float4x4>(Allocator.Persistent); // La pose de reposo de cada malla.
        private NativeList<float4x4> _fits = new NativeList<float4x4>(Allocator.Persistent); // Ver Fit.
        private NativeArray<int> _owners; // De cada hueso de la malla, el que tiene física y lo lleva.

        // Por muñeco.
        private NativeArray<int> _worn; // La pareja de cada cosa que lleva, o Nothing.
        private NativeArray<bool> _shadowless; // De cada cosa que lleva: no da sombra.
        private NativeArray<int> _restAt;
        private NativeArray<int> _fitAt;
        private NativeArray<float4x4> _world;
        private NativeArray<int> _order; // Su sitio entre los que se mueven, o Nothing.
        private NativeArray<CrowdBounds> _boxes;

        private NativeList<int> _moving = new NativeList<int>(Allocator.Persistent);
        private readonly List<(int Doll, float Since)> _settling = new List<(int, float)>();
        private readonly List<int> _settled = new List<int>();
        private NativeArray<float> _poses; // Las de los que se mueven.
        private NativeArray<float> _moves; // Copia de lo que hay en la gráfica desde _movesAt y desde _paintsAt.
        private NativeArray<float> _paints;
        private NativeReference<CrowdBounds> _whole = new NativeReference<CrowdBounds>(Allocator.Persistent);

        private JobHandle _written;
        private JobHandle _culling;
        private float _physicsTime;
        private bool _open;
        private bool _moved;
        private bool _painted;
        private int _usedViews;

        /// <param name="prefab">El muñeco del que salen todos: sus huesos y cómo se dibuja.</param>
        /// <param name="capacity">Cuántos va a haber. Si luego hacen falta más, crece.</param>
        public CrowdDolls(CrowdRagdoll prefab, int capacity)
        {
            var body = prefab.GetComponentInChildren<SkinnedMeshRenderer>(true);
            Transform[] bones = body.bones;
            Rigidbody[] bodies = prefab.Bodies;
            _boneCount = bones.Length;
            _bodyCount = bodies.Length;
            _stride = _bodyCount + Parts - 1;
            _hips = math.max(0, Array.FindIndex(bodies, piece => piece.transform == prefab.Hips));
            _owners = new NativeArray<int>(_boneCount, Allocator.Persistent);
            for (int i = 0; i < _boneCount; i++)
            {
                int owner = Nothing;
                for (Transform bone = bones[i]; bone != null && owner == Nothing; bone = bone.parent)
                {
                    owner = Array.FindIndex(bodies, piece => piece.transform == bone);
                }

                _owners[i] = owner == Nothing ? _hips : owner;
            }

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
            Reserve(math.max(capacity, 16));
            RenderPipelineManager.beginContextRendering += OnBeginRendering;
        }

        public void Dispose()
        {
            RenderPipelineManager.beginContextRendering -= OnBeginRendering;
            Wait();
            _memory.Dispose();
            _group.Dispose();
            foreach (Material material in _materials.Values)
            {
                Object.Destroy(material);
            }

            DisposeViews();
            _transforms.Dispose();
            _owners.Dispose();
            _pairs.Dispose();
            _rests.Dispose();
            _fits.Dispose();
            _moving.Dispose();
            _whole.Dispose();
            _worn.Dispose();
            _shadowless.Dispose();
            _restAt.Dispose();
            _fitAt.Dispose();
            _world.Dispose();
            _order.Dispose();
            _boxes.Dispose();
            _poses.Dispose();
            _moves.Dispose();
            _paints.Dispose();
        }

        /// <summary>
        /// Antes de tocar nada: que hayan acabado los trabajos que lo escriben y los que lo leen, y que lo escrito se mande con el
        /// orden de entonces.
        /// </summary>
        private void Wait()
        {
            _culling.Complete();
            SendPoses();
        }

        // ------------------------------------------------------------ El pool

        /// <summary>Un muñeco más. Dice su número.</summary>
        /// <param name="bodies">Sus huesos con física, en el orden del prefab.</param>
        public int Add(Rigidbody[] bodies, Transform hat)
        {
            Wait();
            if (_count == _capacity)
            {
                Reserve(_capacity * 2);
            }

            foreach (Rigidbody body in bodies)
            {
                _transforms.Add(body.transform);
            }

            _transforms.Add(hat != null ? hat : bodies[_hips].transform);
            _transforms.Add(bodies[_hips].transform); // Las gafas aún no existen (ver SetGlasses).
            return _count++;
        }

        /// <summary>Las gafas de un muñeco, que se crean la primera vez que las lleva.</summary>
        public void SetGlasses(int doll, Transform glasses)
        {
            Wait();
            _transforms[doll * _stride + _bodyCount + 1] = glasses;
        }

        private void Reserve(int capacity)
        {
            Upload();
            int before = _capacity;
            int pieces = capacity * Parts;
            _capacity = capacity;
            Grow(ref _worn, before * Parts, pieces, Nothing);
            Grow(ref _shadowless, before * Parts, pieces, false);
            Grow(ref _restAt, before, capacity, 0);
            Grow(ref _fitAt, before, capacity, 0);
            Grow(ref _world, before * _stride, capacity * _stride, float4x4.identity);
            Grow(ref _order, before, capacity, Nothing);
            Grow(ref _boxes, before, capacity, CrowdBounds.Empty);

            // Lo de cada pieza va por clases (todos los sitios, todos los colores...): al crecer, cada clase cambia de sitio.
            NativeArray<float> moves = _moves, paints = _paints;
            int movesFrom = 0, paintsFrom = 0;
            _moves = new NativeArray<float>(pieces * (2 * MatrixFloats + 1) + 3 & ~3, Allocator.Persistent);
            _paints = new NativeArray<float>(pieces * (3 * 4 + 1) + 3 & ~3, Allocator.Persistent);
            int Place(NativeArray<float> old, ref int from, NativeArray<float> data, int at, int floats)
            {
                if (before > 0)
                {
                    NativeArray<float>.Copy(old, from, data, at, before * Parts * floats);
                    from += before * Parts * floats;
                }

                return at + pieces * floats;
            }

            _inversesAt = Place(moves, ref movesFrom, _moves, 0, MatrixFloats);
            _phasesAt = Place(moves, ref movesFrom, _moves, _inversesAt, MatrixFloats);
            Place(moves, ref movesFrom, _moves, _phasesAt, 1);
            _greysAt = Place(paints, ref paintsFrom, _paints, 0, 4);
            _cutsAt = Place(paints, ref paintsFrom, _paints, _greysAt, 4);
            _looksAt = Place(paints, ref paintsFrom, _paints, _cutsAt, 4);
            Place(paints, ref paintsFrom, _paints, _looksAt, 1);

            if (before > 0)
            {
                moves.Dispose();
                paints.Dispose();
                _poses.Dispose();
                _group.RemoveBatch(_batch);
                _memory.Dispose();
            }
            else
            {
                _transforms = new TransformAccessArray(capacity * _stride);
            }

            _poses = new NativeArray<float>(capacity * _boneCount * MatrixFloats, Allocator.Persistent);
            _posesAt = ZeroFloats;
            _movesAt = _posesAt + 2 * _poses.Length;
            _paintsAt = _movesAt + _moves.Length;
            _memory = new GraphicsBuffer(GraphicsBuffer.Target.Raw, _paintsAt + _paints.Length, sizeof(float));
            _memory.SetData(new float[ZeroFloats], 0, 0, ZeroFloats); // Una matriz de ceros: lo que lee el shader de una propiedad que no está.
            var metadata = new NativeArray<MetadataValue>(7, Allocator.Temp)
            {
                [0] = CrowdRenderer.PerInstance("unity_ObjectToWorld", _movesAt * sizeof(float)),
                [1] = CrowdRenderer.PerInstance("unity_WorldToObject", (_movesAt + _inversesAt) * sizeof(float)),
                [2] = CrowdRenderer.PerInstance("_AnimPhase", (_movesAt + _phasesAt) * sizeof(float)),
                [3] = CrowdRenderer.PerInstance("_BaseColor", _paintsAt * sizeof(float)),
                [4] = CrowdRenderer.PerInstance("_Grey", (_paintsAt + _greysAt) * sizeof(float)),
                [5] = CrowdRenderer.PerInstance("_Cut", (_paintsAt + _cutsAt) * sizeof(float)),
                [6] = CrowdRenderer.PerInstance("_Look", (_paintsAt + _looksAt) * sizeof(float)),
            };
            _batch = _group.AddBatch(metadata, _memory.bufferHandle);
            metadata.Dispose();
            for (int i = 0; i < _pairs.Length; i++)
            {
                CrowdDrawPair pair = _pairs[i];
                pair.Batch = _batch;
                _pairs[i] = pair;
            }

            // La postura de los quietos estaba en la memoria de antes: se vuelve a sacar de sus huesos, que siguen ahí.
            for (int doll = 0; doll < _count; doll++)
            {
                if (_worn[doll * Parts] != Nothing && _order[doll] == Nothing)
                {
                    Move(doll);
                    Settle(doll);
                }
            }

            DisposeViews(); // Se quedan cortas.
            _moved = _painted = true;
        }

        private static void Grow<T>(ref NativeArray<T> data, int before, int after, T fill) where T : unmanaged
        {
            var grown = new NativeArray<T>(after, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            for (int i = before; i < after; i++)
            {
                grown[i] = fill;
            }

            if (before > 0)
            {
                NativeArray<T>.Copy(data, grown, before);
                data.Dispose();
            }

            data = grown;
        }

        // ------------------------------------------------------------ Un muñeco

        /// <summary>Le pone algo, o se lo quita (null). La malla y el material son los de todos: aquí no se copia nada por muñeco.</summary>
        public void Wear(int doll, Part part, Mesh mesh, Material material)
        {
            Wait();
            bool body = part == Part.Body;
            _worn[doll * Parts + (int)part] = mesh != null && material != null ? Pair(mesh, material, body) : Nothing;
            if (body && mesh != null)
            {
                _restAt[doll] = Rest(mesh);
            }
        }

        /// <summary>En <see cref="Link"/>, en vez de un trozo del cuerpo: se le ha caído, y salta según dónde está y no con él.</summary>
        internal const int Fallen = -1;

        /// <summary>
        /// Lo que lleva encima un cuerpo, en el shader (CrowdJoltPivot): cuántos sitios detrás de él se dibuja y con qué trozo suyo va
        /// (ver <see cref="CrowdCutMesh.PieceOf"/>). Con una explosión salta lo mismo que él. Va en _AnimPhase, que en algo rígido no se usa.
        /// </summary>
        internal static float Link(int behind, int piece) => piece == Fallen ? 0f : behind + 32 * piece;

        /// <summary>El sombrero y las gafas van con ese trozo del cuerpo, o ya por su cuenta (<see cref="Fallen"/>).</summary>
        public void Follow(int doll, int piece)
        {
            Wait();
            for (int part = 1; part < Parts; part++)
            {
                _moves[_phasesAt + doll * Parts + part] = Link(part, piece);
            }

            _moved = true;
        }

        /// <summary>De quién es la ropa que lleva (ver <see cref="CrowdLookBook"/>).</summary>
        public void SetLook(int doll, float look)
        {
            Wait();
            for (int i = 0; i < Parts; i++)
            {
                _paints[_looksAt + doll * Parts + i] = look;
            }

            _painted = true;
        }

        /// <summary>El color (lineal), la tinta y la raya del tajo de algo que lleva (ver <see cref="CrowdRagdoll.SetTint(Color, Vector4, Vector4)"/>).</summary>
        public void Tint(int doll, Part part, Vector4 linear, Vector4 grey, Vector4 cut)
        {
            Wait();
            int at = (doll * Parts + (int)part) * 4;
            var paints = (float*)_paints.GetUnsafePtr();
            *(Vector4*)(paints + at) = linear;
            *(Vector4*)(paints + _greysAt + at) = grey;
            *(Vector4*)(paints + _cutsAt + at) = cut;
            _painted = true;
        }

        public void CastShadows(int doll, Part part, bool cast)
        {
            int piece = doll * Parts + (int)part;
            if (_shadowless[piece] == cast)
            {
                _culling.Complete();
                _shadowless[piece] = !cast;
            }
        }

        /// <summary>
        /// Le acaban de poner una postura del clip: cómo va en ella cada hueso de la malla respecto al que tiene física y lo lleva
        /// (los dedos con la mano, por ejemplo). Mientras cae eso ya no cambia, y en la misma postura es igual en todos: se
        /// calcula una vez.
        /// </summary>
        public void Fit(int doll, AnimationClip clip, int sample, Transform[] bones, Rigidbody[] bodies)
        {
            Wait();
            if (!_fitOf.TryGetValue((clip, sample), out int start))
            {
                start = _fits.Length;
                for (int i = 0; i < _boneCount; i++)
                {
                    Transform owner = bodies[_owners[i]].transform;
                    Matrix4x4 fit = Matrix4x4.identity;
                    Transform bone = bones[i];
                    for (; bone != null && bone != owner; bone = bone.parent)
                    {
                        fit = Matrix4x4.TRS(bone.localPosition, bone.localRotation, bone.localScale) * fit;
                    }

                    _fits.Add(bone == owner ? fit : owner.worldToLocalMatrix * bones[i].localToWorldMatrix);
                }

                _fitOf.Add((clip, sample), start);
            }

            _fitAt[doll] = start;
        }

        /// <summary>Empieza a moverse: hasta <see cref="Settle"/>, su postura se saca de sus huesos en cada fotograma.</summary>
        public void Move(int doll)
        {
            Wait();
            _settling.RemoveAll(item => item.Doll == doll);
            if (_order[doll] == Nothing)
            {
                _order[doll] = _moving.Length;
                _moving.Add(doll);
            }
        }

        /// <summary>
        /// Ya no se mueve: se queda en la postura que tenga tras el próximo paso de la física, que es cuando sus huesos dejan de
        /// ir interpolados.
        /// </summary>
        public void Settle(int doll)
        {
            if (_order[doll] != Nothing && !_settling.Exists(item => item.Doll == doll))
            {
                _settling.Add((doll, Time.fixedTime));
            }
        }

        /// <summary>Quieto del todo: su postura ya no va a cambiar.</summary>
        public bool IsStill(int doll) => _order[doll] == Nothing;

        /// <summary>Vuelve al pool: no se dibuja.</summary>
        public void Hide(int doll)
        {
            Wait();
            for (int i = 0; i < Parts; i++)
            {
                _worn[doll * Parts + i] = Nothing;
            }

            _boxes[doll] = CrowdBounds.Empty;
            _settling.RemoveAll(item => item.Doll == doll);
            Stop(doll);
        }

        private void Stop(int doll)
        {
            int at = _order[doll];
            if (at != Nothing)
            {
                int last = _moving[_moving.Length - 1];
                _moving[at] = last;
                _order[last] = at;
                _order[doll] = Nothing;
                _moving.Length--;
            }
        }

        /// <summary>La caja en la que cabe, con lo que lleva.</summary>
        public Bounds BoundsOf(int doll)
        {
            _written.Complete();
            CrowdBounds box = _boxes[doll];
            return new Bounds(0.5f * (box.Min + box.Max), box.Max - box.Min);
        }

        /// <summary>El sitio en <see cref="_pairs"/> de una malla con su material.</summary>
        private int Pair(Mesh mesh, Material material, bool posed)
        {
            if (_pairOf.TryGetValue((mesh, material), out int index))
            {
                return index;
            }

            if (!_materials.TryGetValue((material, posed), out Material shared))
            {
                shared = new Material(material) { name = material.name + " (muñecos)", hideFlags = HideFlags.DontSave };
                if (posed)
                {
                    shared.DisableKeyword(SkinnedKeyword);
                    shared.EnableKeyword(PoseKeyword);
                }

                _materials.Add((material, posed), shared);
            }

            index = _pairs.Length;
            _pairs.Add(new CrowdDrawPair { Mesh = _group.RegisterMesh(mesh), Material = _group.RegisterMaterial(shared), Batch = _batch });
            _pairOf.Add((mesh, material), index);
            return index;
        }

        private int Rest(Mesh mesh)
        {
            if (!_restOf.TryGetValue(mesh, out int start))
            {
                start = _rests.Length;
                foreach (Matrix4x4 bone in mesh.GetBindposes())
                {
                    _rests.Add(bone);
                }

                _restOf.Add(mesh, start);
            }

            return start;
        }

        // ------------------------------------------------------------ Cada fotograma

        /// <summary>
        /// Con todos ya en su sitio (al final de LateUpdate): se leen los huesos de los que se mueven y se calculan sus posturas, en
        /// los demás núcleos. Se les espera justo antes de dibujar.
        /// </summary>
        public void Step()
        {
            Upload(); // Si no se ha dibujado desde la última vez, lo de entonces sigue pendiente.
            if (_moving.Length == 0)
            {
                return;
            }

            _culling.Complete();
            _physicsTime = Time.fixedTime;
            JobHandle read = new ReadDollsJob { Order = _order, Stride = _stride, World = _world }.ScheduleReadOnly(_transforms, 128);
            _written = new PoseDollsJob
            {
                Moving = _moving.AsArray(),
                World = _world,
                Fits = _fits.AsArray(),
                FitAt = _fitAt,
                Rests = _rests.AsArray(),
                RestAt = _restAt,
                Owners = _owners,
                Worn = _worn,
                BoneCount = _boneCount,
                BodyCount = _bodyCount,
                Stride = _stride,
                Hips = _hips,
                PosesAt = _posesAt,
                InversesAt = _inversesAt,
                PhasesAt = _phasesAt,
                Poses = _poses,
                Moves = _moves,
                Boxes = _boxes,
            }.Schedule(_moving.Length, 4, read);
            _open = true;
            JobHandle.ScheduleBatchedJobs();
        }

        private void OnBeginRendering(ScriptableRenderContext context, List<Camera> cameras)
        {
            // Con el editor en pausa se vuelve a dibujar el mismo fotograma una y otra vez, sin pasar por Step.
            _culling.Complete();
            _culling = default;
            _usedViews = 0;
            Upload();
        }

        /// <summary>Manda a la gráfica las posturas de los que se mueven, si no se han mandado ya.</summary>
        private void SendPoses()
        {
            _written.Complete();
            if (_open)
            {
                _open = false;
                _moved = true;
                int pose = _boneCount * MatrixFloats;
                _memory.SetData(_poses, 0, _posesAt, _moving.Length * pose);
                for (int i = _settling.Count - 1; i >= 0; i--)
                {
                    (int doll, float since) = _settling[i];
                    if (_physicsTime <= since)
                    {
                        continue;
                    }

                    // La suya se queda en su sitio fijo, y desde ahora se lee de ahí.
                    int still = _posesAt + (_capacity + doll) * pose;
                    _memory.SetData(_poses, _order[doll] * pose, still, pose);
                    _moves[_phasesAt + doll * Parts] = still / 4;
                    _settling.RemoveAt(i);
                    _settled.Add(doll);
                }

                foreach (int doll in _settled)
                {
                    Stop(doll); // Con todas ya copiadas: al salir uno, otro ocupa su sitio.
                }

                _settled.Clear();
            }
        }

        /// <summary>Manda a la gráfica todo lo que ha cambiado.</summary>
        private void Upload()
        {
            SendPoses();
            if (_moved)
            {
                _moved = false;
                _memory.SetData(_moves, 0, _movesAt, _moves.Length);
                new JoinBoundsJob { Parts = _boxes, Whole = _whole }.Run();
                CrowdBounds whole = _whole.Value;
                if (whole.Max.x >= whole.Min.x)
                {
                    _group.SetGlobalBounds(new Bounds(0.5f * (whole.Min + whole.Max), whole.Max - whole.Min));
                }
            }

            if (_painted)
            {
                _painted = false;
                _memory.SetData(_paints, 0, _paintsAt, _paints.Length);
            }
        }

        // ------------------------------------------------------------ Dibujar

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
            if (_count == 0 || !CrowdView.Sees(context, _filter.layer))
            {
                return default;
            }

            if (_usedViews == _views.Count)
            {
                _views.Add(new CrowdView(1, _capacity * Parts));
            }

            CrowdView view = _views[_usedViews++];
            bool shadow = context.viewType == BatchCullingViewType.Light;
            int splitBits = shadow ? context.cullingSplits.Length : 0;
            var frustum = new NativeReference<CrowdFrustum>(Allocator.TempJob, NativeArrayOptions.UninitializedMemory)
            {
                Value = new CrowdFrustum(context, QualitySettings.shadowProjection),
            };
            JobHandle culled = new CullDollsJob
            {
                Frustum = frustum,
                Boxes = _boxes,
                Worn = _worn,
                Shadowless = _shadowless,
                Count = _count,
                Shadow = shadow,
                SplitBits = splitBits,
                Visible = view.Visible,
                Counts = view.Counts,
            }.Schedule(_written);
            JobHandle emitted = new EmitCrowdJob
            {
                Pairs = _pairs.AsArray(),
                Visible = view.Visible,
                Counts = view.Counts,
                Blocks = 1,
                BlockSize = _capacity * Parts,
                SplitBits = splitBits,
                Filter = _filter,
                Output = (BatchCullingOutputDrawCommands*)output.drawCommands.GetUnsafePtr(),
            }.Schedule(culled);
            frustum.Dispose(culled);
            _culling = JobHandle.CombineDependencies(_culling, emitted);
            return emitted;
        }
    }

    /// <summary>Lee dónde están los huesos con física, el sombrero y las gafas de los muñecos que se mueven.</summary>
    [BurstCompile]
    public struct ReadDollsJob : IJobParallelForTransform
    {
        [ReadOnly] public NativeArray<int> Order;
        public int Stride;
        [WriteOnly] public NativeArray<float4x4> World;

        public void Execute(int index, TransformAccess transform)
        {
            if (Order[index / Stride] >= 0)
            {
                World[index] = transform.localToWorldMatrix;
            }
        }
    }

    /// <summary>La postura, el sitio y la caja de los muñecos que se mueven (ver <see cref="CrowdDolls"/>).</summary>
    [BurstCompile]
    public unsafe struct PoseDollsJob : IJobParallelFor
    {
        /// <summary>Lo que puede alejarse (m) la malla de los huesos con física (una mano, de su codo) y del centro del sombrero.</summary>
        private const float BodyReach = 0.7f;
        private const float LooseReach = 0.35f;

        [ReadOnly] public NativeArray<int> Moving;
        [ReadOnly] public NativeArray<float4x4> World;
        [ReadOnly] public NativeArray<float4x4> Fits;
        [ReadOnly] public NativeArray<int> FitAt;
        [ReadOnly] public NativeArray<float4x4> Rests;
        [ReadOnly] public NativeArray<int> RestAt;
        [ReadOnly] public NativeArray<int> Owners;
        [ReadOnly] public NativeArray<int> Worn;
        public int BoneCount;
        public int BodyCount;
        public int Stride;
        public int Hips;
        public int PosesAt;
        public int InversesAt;
        public int PhasesAt;
        [WriteOnly, NativeDisableParallelForRestriction] public NativeArray<float> Poses;
        [WriteOnly, NativeDisableParallelForRestriction] public NativeArray<float> Moves;
        [WriteOnly, NativeDisableParallelForRestriction] public NativeArray<CrowdBounds> Boxes;

        public void Execute(int index)
        {
            int doll = Moving[index];
            var world = (float4x4*)World.GetUnsafeReadOnlyPtr() + doll * Stride;
            var fits = (float4x4*)Fits.GetUnsafeReadOnlyPtr() + FitAt[doll];
            var rests = (float4x4*)Rests.GetUnsafeReadOnlyPtr() + RestAt[doll];

            // Respecto a la cadera y no al origen del mundo: a cientos de metros de él, a los decimales les faltaría precisión.
            float4 origin = new float4(world[Hips].c3.xyz, 0f);
            var pose = (float4*)Poses.GetUnsafePtr() + index * BoneCount * 3;
            for (int i = 0; i < BoneCount; i++)
            {
                float4x4 owner = world[Owners[i]];
                owner.c3 -= origin;
                float4x4 rows = math.transpose(math.mul(math.mul(owner, fits[i]), rests[i]));
                *pose++ = rows.c0;
                *pose++ = rows.c1;
                *pose++ = rows.c2;
            }

            CrowdBounds box = CrowdBounds.Empty;
            for (int i = 0; i < BodyCount; i++)
            {
                box.Include(world[i].c3.xyz, BodyReach);
            }

            int piece = doll * CrowdDolls.Parts;
            Place(piece, float4x4.Translate(origin.xyz), float4x4.Translate(-origin.xyz));
            for (int part = 1; part < CrowdDolls.Parts; part++)
            {
                if (Worn[piece + part] >= 0)
                {
                    float4x4 place = world[BodyCount + part - 1];
                    Place(piece + part, place, math.inverse(place));
                    box.Include(place.c3.xyz, LooseReach);
                }
            }

            Moves[PhasesAt + piece] = (PosesAt + index * BoneCount * CrowdDolls.MatrixFloats) / 4; // La fila en la que empieza su postura.
            Boxes[doll] = box;
        }

        private void Place(int piece, float4x4 place, float4x4 inverse)
        {
            var to = (float*)Moves.GetUnsafePtr() + piece * CrowdDolls.MatrixFloats;
            for (int i = 0; i < 4; i++)
            {
                *((float3*)to + i) = place[i].xyz;
                *((float3*)(to + InversesAt) + i) = inverse[i].xyz;
            }
        }
    }

    /// <summary>Aparta lo que se ve de los muñecos desde una cámara o en una sombra.</summary>
    [BurstCompile]
    public unsafe struct CullDollsJob : IJob
    {
        [ReadOnly] public NativeReference<CrowdFrustum> Frustum;
        [ReadOnly] public NativeArray<CrowdBounds> Boxes;
        [ReadOnly] public NativeArray<int> Worn;
        [ReadOnly] public NativeArray<bool> Shadowless;
        public int Count;

        /// <summary>Es una sombra: no cuenta lo que no la da.</summary>
        public bool Shadow;

        /// <summary>Bits de la clave para las cascadas de sombra (0 en las cámaras).</summary>
        public int SplitBits;
        [WriteOnly] public NativeArray<CrowdVisible> Visible;
        [WriteOnly] public NativeArray<int> Counts;

        public void Execute()
        {
            ref readonly CrowdFrustum frustum = ref *(CrowdFrustum*)Frustum.GetUnsafeReadOnlyPtr();
            int found = 0;
            for (int doll = 0; doll < Count; doll++)
            {
                int first = doll * CrowdDolls.Parts;
                if (Worn[first] < 0)
                {
                    continue;
                }

                CrowdBounds box = Boxes[doll];
                int splits = frustum.Test(0.5f * (box.Min + box.Max), 0.5f * (box.Max - box.Min));
                if (splits == 0)
                {
                    continue;
                }

                splits &= (1 << SplitBits) - 1;
                for (int piece = first; piece < first + CrowdDolls.Parts; piece++)
                {
                    if (Worn[piece] >= 0 && !(Shadow && Shadowless[piece]))
                    {
                        Visible[found++] = new CrowdVisible { Key = Worn[piece] << SplitBits | splits, Slot = piece };
                    }
                }
            }

            Counts[0] = found;
        }
    }
}
