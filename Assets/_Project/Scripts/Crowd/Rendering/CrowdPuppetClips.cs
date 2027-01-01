using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>Las animaciones de los levantados, en el orden del archivo (Tools/Blender/Levantados/levantados.py).</summary>
    public enum CrowdPuppetClip
    {
        RunReaching,
        RunSwinging,
        RunLimping,
        Lurk,
        RiseFaceUp,
        RiseFaceDown,
        Swipe,
        Collapse,
    }

    /// <summary>
    /// El esqueleto del peatón (el del muñeco, <see cref="CrowdRagdoll"/>) y las animaciones de Resources/Crowd/Levantados.bytes, ya
    /// pasadas a los giros de cada hueso respecto a su padre. Una para todos; cada <see cref="CrowdPuppet"/> solo guarda su postura.
    /// </summary>
    public sealed class CrowdPuppetClips
    {
        private const string Path = "Crowd/Levantados";

        public sealed class Clip
        {
            /// <summary>Segundos que dura; 0 = va con los metros que se anda (<see cref="StrideLength"/>).</summary>
            public float Duration;

            /// <summary>Cuándo da el golpe (0..1).</summary>
            public float Hit;

            public bool Loops;
            public int Frames;
            public Vector3[] Hips; // Por fotograma, desde los pies y en unidades del modelo.
            public Quaternion[] Turns; // Fotograma a fotograma, un giro por hueso.
        }

        private readonly Clip[] _clips;
        private readonly Clip[] _mirrored;

        /// <summary>Los huesos, cada padre antes que sus hijos. El 0 es la cadera.</summary>
        public string[] Names { get; }
        public int[] Parents { get; } // -1 en la cadera.
        public Vector3[] RestPositions { get; }
        public Vector3[] RestScales { get; }

        /// <summary>De la espalda para arriba: lo que mueve el zarpazo mientras las piernas siguen.</summary>
        public bool[] Upper { get; }

        /// <summary>Lo que hay entre la raíz y la cadera (el objeto del esqueleto): sitio, giro y escala.</summary>
        public Matrix4x4 HipsParent { get; }

        /// <summary>Metros que avanza en un ciclo de carrera, a escala 1.</summary>
        public float StrideLength { get; }

        public Clip this[CrowdPuppetClip clip, bool mirrored] => (mirrored ? _mirrored : _clips)[(int)clip];

        private CrowdPuppetClips(CrowdRagdoll prefab, byte[] data)
        {
            Transform root = prefab.transform;
            var bones = new List<Transform>();
            Collect(prefab.Hips, bones);
            int count = bones.Count;
            Names = new string[count];
            Parents = new int[count];
            RestPositions = new Vector3[count];
            RestScales = new Vector3[count];
            Upper = new bool[count];
            HipsParent = root.worldToLocalMatrix * prefab.Hips.parent.localToWorldMatrix;
            Quaternion toRoot = Quaternion.Inverse(root.rotation);
            // En la pose T, respecto a la raíz. Sale de la malla: el prefab está guardado a medio paso, con los brazos ya caídos.
            var rest = new Quaternion[count];
            SkinnedMeshRenderer body = prefab.BodyRenderer;
            Transform[] skinned = body.bones;
            Matrix4x4[] bindposes = body.sharedMesh.bindposes;
            Quaternion meshToRoot = toRoot * body.transform.rotation;
            for (int i = 0; i < count; i++)
            {
                Names[i] = bones[i].name;
                Parents[i] = i == 0 ? -1 : bones.IndexOf(bones[i].parent);
                RestPositions[i] = bones[i].localPosition;
                RestScales[i] = bones[i].localScale;
                Upper[i] = i > 0 && (Upper[Parents[i]] || Names[i].EndsWith("Spine", StringComparison.Ordinal));
                int skin = Array.IndexOf(skinned, bones[i]);
                rest[i] = skin >= 0 ? meshToRoot * bindposes[skin].inverse.rotation : toRoot * bones[i].rotation;
            }

            Quaternion parentTurn = toRoot * prefab.Hips.parent.rotation;
            using var reader = new BinaryReader(new MemoryStream(data), Encoding.UTF8);
            if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != "LEV1")
            {
                throw new InvalidDataException($"Resources/{Path} no es de levantados.py.");
            }

            StrideLength = reader.ReadSingle();
            var fromFile = new int[reader.ReadByte()];
            for (int i = 0; i < fromFile.Length; i++)
            {
                fromFile[i] = Array.IndexOf(Names, ReadName(reader));
            }

            int[] twins = Array.ConvertAll(Names, name => Array.IndexOf(Names, OtherSide(name)));
            _clips = new Clip[reader.ReadByte()];
            _mirrored = new Clip[_clips.Length];
            var turned = new Quaternion[count]; // Cuánto gira cada hueso desde la pose T, en los ejes del personaje.
            var known = new bool[count];
            var other = new Quaternion[count];
            for (int c = 0; c < _clips.Length; c++)
            {
                ReadName(reader);
                var clip = new Clip { Duration = reader.ReadSingle(), Hit = reader.ReadSingle(), Loops = reader.ReadByte() != 0, Frames = reader.ReadUInt16() };
                clip.Hips = new Vector3[clip.Frames];
                clip.Turns = new Quaternion[clip.Frames * count];
                var mirrored = new Clip { Duration = clip.Duration, Hit = clip.Hit, Loops = clip.Loops, Frames = clip.Frames, Hips = new Vector3[clip.Frames], Turns = new Quaternion[clip.Frames * count] };
                for (int f = 0; f < clip.Frames; f++)
                {
                    var hips = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    clip.Hips[f] = hips;
                    mirrored.Hips[f] = new Vector3(-hips.x, hips.y, hips.z);
                    foreach (int bone in fromFile)
                    {
                        var turn = new Quaternion(reader.ReadInt16(), reader.ReadInt16(), reader.ReadInt16(), reader.ReadInt16());
                        if (bone >= 0)
                        {
                            turned[bone] = Quaternion.Normalize(turn);
                            known[bone] = true;
                        }
                    }

                    for (int i = 0; i < count; i++)
                    {
                        if (!known[i])
                        {
                            turned[i] = i > 0 ? turned[Parents[i]] : Quaternion.identity;
                        }
                    }

                    for (int i = 0; i < count; i++)
                    {
                        Quaternion turn = turned[twins[i] >= 0 ? twins[i] : i];
                        other[i] = new Quaternion(turn.x, -turn.y, -turn.z, turn.w);
                    }

                    ToLocal(turned, rest, parentTurn, clip.Turns, f * count);
                    ToLocal(other, rest, parentTurn, mirrored.Turns, f * count);
                }

                _clips[c] = clip;
                _mirrored[c] = mirrored;
            }
        }

        /// <summary>Null si falta el archivo.</summary>
        public static CrowdPuppetClips Load(CrowdRagdoll prefab)
        {
            var file = Resources.Load<TextAsset>(Path);
            return file != null ? new CrowdPuppetClips(prefab, file.bytes) : null;
        }

        private void ToLocal(Quaternion[] turned, Quaternion[] rest, Quaternion parentTurn, Quaternion[] into, int start)
        {
            for (int i = 0; i < turned.Length; i++)
            {
                int parent = Parents[i];
                Quaternion above = parent < 0 ? parentTurn : turned[parent] * rest[parent];
                into[start + i] = Quaternion.Normalize(Quaternion.Inverse(above) * (turned[i] * rest[i]));
            }
        }

        private static void Collect(Transform bone, List<Transform> into)
        {
            into.Add(bone);
            foreach (Transform child in bone)
            {
                Collect(child, into);
            }
        }

        private static string OtherSide(string name) =>
            name.Contains("Left") ? name.Replace("Left", "Right") : name.Replace("Right", "Left");

        private static string ReadName(BinaryReader reader) => Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadByte()));
    }
}
