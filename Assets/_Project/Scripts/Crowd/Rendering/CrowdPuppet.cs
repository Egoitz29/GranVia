using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>
    /// Un peatón con su esqueleto y sin física, movido por <see cref="CrowdPuppetClips"/>: los levantados del báculo. Al pasar de una
    /// animación a otra parte siempre de la postura que se ve (<see cref="Blend"/>), y al levantarse, de la del muñeco caído
    /// (<see cref="TakePose"/>): nunca hay un salto. Se reutiliza.
    /// </summary>
    public sealed class CrowdPuppet
    {
        private readonly CrowdPuppetClips _clips;
        private readonly float _heightScale;
        private readonly GameObject _object;
        private readonly Transform _root;
        private readonly Transform[] _bones;
        private readonly Dictionary<string, int> _boneOf = new Dictionary<string, int>();
        private readonly SkinnedMeshRenderer _body;
        private readonly Transform _head;
        private readonly MeshFilter _hat;
        private readonly MeshRenderer _hatRenderer;
        private readonly MeshFilter _glasses;
        private readonly MeshRenderer _glassesRenderer;
        private readonly Matrix4x4 _toHipsParent;

        // La postura que se ve, y la que se veía al cambiar de animación.
        private readonly Quaternion[] _shown;
        private readonly Quaternion[] _from;
        private readonly Quaternion[] _next;
        private readonly Quaternion[] _aim; // Hacia dónde iba cada hueso en el fotograma anterior del cambio.
        private Vector3 _shownHips;
        private Vector3 _fromHips;
        private float _fade; // Segundos que dura el cambio y los que lleva.
        private float _faded;

        public CrowdPuppet(CrowdRagdoll prefab, CrowdPuppetClips clips, Material material)
        {
            _clips = clips;
            _heightScale = prefab.HeightScale;
            _object = new GameObject("Levantado");
            _root = _object.transform;
            _toHipsParent = clips.HipsParent.inverse;

            var armature = new GameObject("Esqueleto").transform;
            armature.SetParent(_root, false);
            armature.SetLocalPositionAndRotation(clips.HipsParent.GetPosition(), clips.HipsParent.rotation);
            armature.localScale = clips.HipsParent.lossyScale;

            int count = clips.Names.Length;
            _bones = new Transform[count];
            for (int i = 0; i < count; i++)
            {
                Transform bone = new GameObject(clips.Names[i]).transform;
                bone.SetParent(i == 0 ? armature : _bones[clips.Parents[i]], false);
                bone.localPosition = clips.RestPositions[i];
                bone.localScale = clips.RestScales[i];
                _bones[i] = bone;
                _boneOf[clips.Names[i]] = i;
            }

            _shown = new Quaternion[count];
            _from = new Quaternion[count];
            _next = new Quaternion[count];
            _aim = new Quaternion[count];

            SkinnedMeshRenderer source = prefab.BodyRenderer;
            var body = new GameObject("Cuerpo");
            body.transform.SetParent(_root, false);
            _body = body.AddComponent<SkinnedMeshRenderer>();
            _body.bones = System.Array.ConvertAll(source.bones, bone => _bones[_boneOf[bone.name]]);
            _body.rootBone = _root;
            _body.localBounds = new Bounds(new Vector3(0f, 0.9f, 0f), new Vector3(3.4f, 3f, 3.4f));
            _body.updateWhenOffscreen = false;
            Copy(source, _body, material);

            _head = _bones[_boneOf[prefab.Head.name]];
            Transform hat = prefab.HatTransform;
            if (hat != null)
            {
                _hat = Piece("Sombrero", _head, prefab.Head.InverseTransformPoint(hat.position), Quaternion.Inverse(prefab.Head.rotation) * hat.rotation, material, source, out _hatRenderer);
                _hat.transform.localScale = Divide(hat.lossyScale, prefab.Head.lossyScale);
            }

            _glasses = Piece("Gafas", _head, Vector3.zero, Quaternion.identity, material, source, out _glassesRenderer);
        }


        private static Vector3 Divide(Vector3 a, Vector3 b) => new Vector3(a.x / b.x, a.y / b.y, a.z / b.z);

        private static MeshFilter Piece(string name, Transform bone, Vector3 place, Quaternion turn, Material material, Renderer source, out MeshRenderer renderer)
        {
            var piece = new GameObject(name);
            piece.transform.SetParent(bone, false);
            piece.transform.SetLocalPositionAndRotation(place, turn);
            var filter = piece.AddComponent<MeshFilter>();
            renderer = piece.AddComponent<MeshRenderer>();
            Copy(source, renderer, material);
            return filter;
        }

        private static void Copy(Renderer source, Renderer to, Material material)
        {
            to.sharedMaterial = material;
            to.shadowCastingMode = source.shadowCastingMode;
            to.receiveShadows = source.receiveShadows;
            to.renderingLayerMask = source.renderingLayerMask;
            to.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
            to.lightProbeUsage = source.lightProbeUsage;
            to.reflectionProbeUsage = source.reflectionProbeUsage;
        }

        /// <summary>Lo que lleva puesto (null = no lleva).</summary>
        public void Dress(Mesh body, Mesh hat, CrowdLoosePiece glasses, float agentScale)
        {
            _root.localScale = Vector3.one * (_heightScale * Mathf.Max(agentScale, 0.01f));
            _body.sharedMesh = body;
            if (_hat != null)
            {
                _hat.sharedMesh = hat;
                _hatRenderer.enabled = hat != null;
            }

            _glassesRenderer.enabled = glasses != null;
            if (glasses != null)
            {
                _glasses.sharedMesh = glasses.Mesh;
                _glasses.transform.SetParent(_body.bones[glasses.Bone], false);
                _glasses.transform.localPosition = glasses.Center;
            }
        }

        public void Show(bool on) => _object.SetActive(on);

        public void Destroy()
        {
            if (_object != null)
            {
                Object.Destroy(_object);
            }
        }

        public void Tint(MaterialPropertyBlock block)
        {
            _body.SetPropertyBlock(block);
            _glassesRenderer.SetPropertyBlock(block);
            if (_hatRenderer != null)
            {
                _hatRenderer.SetPropertyBlock(block);
            }
        }

        public void Place(Vector3 feet, Quaternion rotation) => _root.SetPositionAndRotation(feet, rotation);

        /// <summary>
        /// Se pone como está el muñeco caído. Antes hay que ponerlo en su sitio (<see cref="Place"/>): la cadera queda donde la tiene él.
        /// </summary>
        public void TakePose(CrowdRagdoll fallen)
        {
            Take(fallen.Hips);
            _shownHips = _root.InverseTransformPoint(fallen.Hips.position);
            // La cadera cuelga de la raíz, que aquí mira a otro lado.
            _shown[0] = Quaternion.Inverse(_bones[0].parent.rotation) * fallen.Hips.rotation;
        }

        private void Take(Transform bone)
        {
            if (_boneOf.TryGetValue(bone.name, out int index))
            {
                _shown[index] = bone.localRotation;
                foreach (Transform child in bone)
                {
                    Take(child);
                }
            }
        }

        /// <summary>Se pone sin más en ese momento de una animación.</summary>
        public void Snap(CrowdPuppetClip clip, bool mirrored, float progress)
        {
            _fade = 0f;
            Sample(_clips[clip, mirrored], progress, _shown, out _shownHips);
            Apply(); // Ya: recién sacado aún no cuenta como visto, y se vería un instante con los brazos en cruz.
        }

        /// <summary>Lo que se pida en <see cref="Pose"/> desde ahora entra poco a poco, durante estos segundos, desde lo que se ve.</summary>
        public void Blend(float seconds)
        {
            System.Array.Copy(_shown, _from, _shown.Length);
            System.Array.Copy(_shown, _aim, _shown.Length);
            _fromHips = _shownHips;
            _fade = seconds;
            _faded = 0f;
        }

        /// <summary>
        /// (Se llama en todos los fotogramas, se vea o no: saltárselo fuera de cámara enseñaba una postura vieja al volver a entrar.)
        /// La postura de este fotograma: <paramref name="clip"/> en <paramref name="progress"/> (0..1), mezclada con
        /// <paramref name="other"/> según <paramref name="mix"/>, y encima, de la espalda para arriba, <paramref name="over"/>.
        /// </summary>
        public void Pose(float deltaTime, bool mirrored, CrowdPuppetClip clip, float progress, CrowdPuppetClip other = default, float otherProgress = 0f,
            float mix = 0f, CrowdPuppetClip over = default, bool overMirrored = false, float overProgress = 0f, float overWeight = 0f)
        {
            _faded += deltaTime;
            Vector3 hips;
            if (mix >= 1f)
            {
                Sample(_clips[other, mirrored], otherProgress, _next, out hips);
            }
            else
            {
                Sample(_clips[clip, mirrored], progress, _next, out hips);
                if (mix > 0f)
                {
                    Mix(_clips[other, mirrored], otherProgress, mix, false, ref hips);
                }
            }

            if (overWeight > 0f)
            {
                Mix(_clips[over, overMirrored], overProgress, overWeight, true, ref hips);
            }

            float t = _fade > 0f ? Mathf.Clamp01(_faded / _fade) : 1f;
            if (t < 1f)
            {
                t = t * t * (3f - 2f * t);
                hips = Vector3.Lerp(_fromHips, hips, t);
                for (int i = 0; i < _next.Length; i++)
                {
                    _aim[i] = SameSide(_next[i], _aim[i]);
                    _next[i] = Turn(_from[i], _aim[i], t);
                }
            }
            else
            {
                _fade = 0f;
            }

            _shownHips = hips;
            System.Array.Copy(_next, _shown, _next.Length);
            Apply();
        }

        private static Quaternion SameSide(Quaternion turn, Quaternion than) =>
            Quaternion.Dot(turn, than) < 0f ? new Quaternion(-turn.x, -turn.y, -turn.z, -turn.w) : turn;

        /// <summary>
        /// Como Slerp, pero sin buscar el camino corto en cada fotograma: con media vuelta de diferencia (una pierna del caído) el corto
        /// cambia de lado a medio camino, y la pierna daría un latigazo.
        /// </summary>
        private static Quaternion Turn(Quaternion from, Quaternion to, float t)
        {
            float cos = Mathf.Clamp(Quaternion.Dot(from, to), -1f, 1f);
            float angle = Mathf.Acos(cos);
            float sin = Mathf.Sin(angle);
            float a = 1f - t, b = t;
            if (sin > 1e-3f)
            {
                a = Mathf.Sin(a * angle) / sin;
                b = Mathf.Sin(b * angle) / sin;
            }

            return Quaternion.Normalize(new Quaternion(from.x * a + to.x * b, from.y * a + to.y * b, from.z * a + to.z * b, from.w * a + to.w * b));
        }

        private void Apply()
        {
            _bones[0].SetLocalPositionAndRotation(_toHipsParent.MultiplyPoint3x4(_shownHips), _shown[0]);
            for (int i = 1; i < _bones.Length; i++)
            {
                _bones[i].localRotation = _shown[i];
            }
        }

        /// <summary>Dónde queda la cadera al empezar una animación, desde los pies y en metros.</summary>
        public Vector3 HipsAtStart(CrowdPuppetClip clip, bool mirrored) => _clips[clip, mirrored].Hips[0] * _root.localScale.y;

        private static void Frames(CrowdPuppetClips.Clip clip, float progress, out int first, out int second, out float blend)
        {
            float at = clip.Loops ? Mathf.Repeat(progress, 1f) * clip.Frames : Mathf.Clamp01(progress) * (clip.Frames - 1);
            first = Mathf.Min((int)at, clip.Frames - 1);
            second = clip.Loops ? (first + 1) % clip.Frames : Mathf.Min(first + 1, clip.Frames - 1);
            blend = at - first;
        }

        private static void Sample(CrowdPuppetClips.Clip clip, float progress, Quaternion[] into, out Vector3 hips)
        {
            Frames(clip, progress, out int first, out int second, out float blend);
            hips = Vector3.Lerp(clip.Hips[first], clip.Hips[second], blend);
            int count = into.Length;
            for (int i = 0; i < count; i++)
            {
                into[i] = Quaternion.Lerp(clip.Turns[first * count + i], clip.Turns[second * count + i], blend);
            }
        }

        private void Mix(CrowdPuppetClips.Clip clip, float progress, float weight, bool upperOnly, ref Vector3 hips)
        {
            Frames(clip, progress, out int first, out int second, out float blend);
            if (!upperOnly)
            {
                hips = Vector3.Lerp(hips, Vector3.Lerp(clip.Hips[first], clip.Hips[second], blend), weight);
            }

            int count = _next.Length;
            for (int i = 0; i < count; i++)
            {
                if (!upperOnly || _clips.Upper[i])
                {
                    _next[i] = Quaternion.Slerp(_next[i], Quaternion.Lerp(clip.Turns[first * count + i], clip.Turns[second * count + i], blend), weight);
                }
            }
        }
    }
}
