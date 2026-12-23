using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GranVia.Crowd;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace GranVia.EditorTools.Animation
{
    /// <summary>
    /// Las acciones de la gente (Tools/Blender/Acciones/para_el_juego.py): sus clips y los objetos que llevan, que vienen en
    /// un texto con las mallas y dónde está cada una en cada fotograma. <see cref="CrowdCameoBaker"/> mete las dos cosas en
    /// la textura de huesos.
    /// </summary>
    public sealed class CrowdPropBaker
    {
        private sealed class Model
        {
            public Vector3[] Vertices;
            public int[] Colors; // Uno por triángulo.
        }

        private sealed class Piece
        {
            public string Name;
            public bool Grounded;
            public readonly List<Model> Models = new List<Model>();
        }

        private sealed class Track
        {
            public int Action;
            public int Slot;
            public Piece Piece;
            public Matrix4x4[] Frames;
        }

        private readonly List<Piece> _pieces = new List<Piece>();
        private readonly List<Track> _tracks = new List<Track>();
        private string[] _colors;

        public List<AnimationClip> Clips { get; private set; }

        /// <summary>Lo que hay en la carpeta del personaje, o null si no trae acciones.</summary>
        public static CrowdPropBaker Load(string folder)
        {
            string text = Directory.GetFiles(folder, "*_Objetos.txt").FirstOrDefault();
            List<AnimationClip> clips = FindClips(folder);
            if (text == null || clips.Count != CrowdActionTable.Count)
            {
                if (text != null || clips.Count > 0)
                {
                    Debug.LogWarning($"{folder}: hay {clips.Count} acciones y hacen falta {CrowdActionTable.Count}. No se prepara ninguna.");
                }

                return null;
            }

            var props = new CrowdPropBaker { Clips = clips };
            props.Read(File.ReadAllLines(text));
            return props;
        }

        /// <summary>Los clips de las acciones («…_Accion01_MovilAnda.fbx»), por su número.</summary>
        public static List<AnimationClip> FindClips(string folder) => AssetDatabase.FindAssets("t:Model", new[] { folder })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(path => Path.GetFileNameWithoutExtension(path).Contains("_Accion"))
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .Select(path => CrowdVatBakerWindow.FindClip(AssetDatabase.LoadAssetAtPath<GameObject>(path)))
            .Where(clip => clip != null)
            .ToList();

        private void Read(string[] lines)
        {
            for (int i = 0; i < lines.Length; i++)
            {
                string[] parts = lines[i].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                switch (parts.Length > 0 ? parts[0] : string.Empty)
                {
                    case "colores":
                        _colors = parts.Skip(1).ToArray();
                        break;
                    case "objeto":
                        _pieces.Add(new Piece { Name = parts[1], Grounded = parts[3] == "1" });
                        break;
                    case "malla":
                    {
                        float[] n = Numbers(parts.Skip(1));
                        _pieces[_pieces.Count - 1].Models.Add(new Model
                        {
                            Vertices = Enumerable.Range(0, n.Length / 3).Select(v => new Vector3(n[3 * v], n[3 * v + 1], n[3 * v + 2])).ToArray(),
                        });
                        break;
                    }

                    case "caras":
                        _pieces[_pieces.Count - 1].Models.Last().Colors = parts.Skip(1).Select(int.Parse).ToArray();
                        break;
                    case "pista":
                    {
                        int action = int.Parse(parts[1]);
                        float[] n = Numbers(lines[++i].Split(' ', StringSplitOptions.RemoveEmptyEntries));
                        _tracks.Add(new Track
                        {
                            Action = action,
                            Slot = _tracks.Count(track => track.Action == action),
                            Piece = _pieces.First(piece => piece.Name == parts[2]),
                            Frames = Enumerable.Range(0, n.Length / 12).Select(f =>
                            {
                                Matrix4x4 m = Matrix4x4.identity;
                                for (int k = 0; k < 12; k++)
                                {
                                    m[k / 4, k % 4] = n[12 * f + k];
                                }

                                return m;
                            }).ToArray(),
                        });
                        break;
                    }
                }
            }
        }

        private static float[] Numbers(IEnumerable<string> parts) =>
            parts.Select(part => float.Parse(part, CultureInfo.InvariantCulture)).ToArray();

        /// <summary>Añade a cada fotograma una matriz por objeto a la vez; donde no hay objeto queda a cero y no se ve.</summary>
        public void AppendTo(List<Matrix4x4[]> frames, int firstActionFrame, Matrix4x4 fit)
        {
            int slots = _tracks.Max(track => track.Slot) + 1;
            for (int f = 0; f < frames.Count; f++)
            {
                frames[f] = frames[f].Concat(Enumerable.Repeat(Matrix4x4.zero, slots)).ToArray();
            }

            foreach (Track track in _tracks)
            {
                for (int f = 0; f < CrowdVatBaker.GestureFrames; f++)
                {
                    track.Frames[f] = fit * track.Frames[f];
                    Matrix4x4[] row = frames[firstActionFrame + track.Action * CrowdVatBaker.GestureFrames + f];
                    row[row.Length - slots + track.Slot] = track.Frames[f];
                }
            }
        }

        /// <summary>Guarda las mallas, los colores y el material de los objetos.</summary>
        /// <param name="firstColumn">La primera columna de los objetos en la textura de huesos.</param>
        public CrowdPropSet Save(string folder, string character, Material bones, int firstColumn)
        {
            string path = $"{folder}/{character}_Objetos.asset";
            var set = AssetDatabase.LoadAssetAtPath<CrowdPropSet>(path);
            if (set == null)
            {
                set = ScriptableObject.CreateInstance<CrowdPropSet>();
                AssetDatabase.CreateAsset(set, path);
            }

            // Las mallas van dentro del asset, y se hacen de nuevo cada vez.
            foreach (UnityEngine.Object old in AssetDatabase.LoadAllAssetsAtPath(path).Where(asset => asset is Mesh))
            {
                UnityEngine.Object.DestroyImmediate(old, true);
            }

            var palette = new Texture2D(_colors.Length, 1, TextureFormat.RGBA32, false, false)
            {
                name = $"{character}_Objetos_Color",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            palette.SetPixels32(_colors.Select(hex => ColorUtility.TryParseHtmlString("#" + hex, out Color color) ? (Color32)color : default).ToArray());
            palette.Apply(false, false);
            palette = CrowdVatBaker.SaveAsset(palette, $"{folder}/{palette.name}.asset");

            var material = new Material(bones) { name = $"{character}_Objetos_Crowd" };
            material.SetTexture("_BaseMap", palette);
            material.SetFloat("_LookRows", 0f);
            material = CrowdVatBaker.SaveAsset(material, $"{folder}/{material.name}.mat");

            var held = new List<Mesh>();
            var known = new Dictionary<string, Vector2Int>();
            var ranges = new Vector2Int[CrowdActionTable.Count];
            for (int a = 0; a < ranges.Length; a++)
            {
                Track[] carried = _tracks.Where(track => track.Action == a).OrderBy(track => track.Slot).ToArray();
                if (carried.Length == 0)
                {
                    continue;
                }

                string key = string.Join(" ", carried.Select(track => track.Piece.Name));
                if (!known.TryGetValue(key, out ranges[a]))
                {
                    ranges[a] = new Vector2Int(held.Count, carried.Max(track => track.Piece.Models.Count));
                    known.Add(key, ranges[a]);
                    for (int v = 0; v < ranges[a].y; v++)
                    {
                        held.Add(Build($"{key} {v}", carried.Select(track => (track.Piece.Models[v % track.Piece.Models.Count], firstColumn + track.Slot)), true));
                    }
                }
            }

            CrowdPropSet.Piece[] pieces = _pieces.Select(piece => new CrowdPropSet.Piece
            {
                name = piece.Name,
                grounded = piece.Grounded,
                models = piece.Models.Select((model, v) => Build($"{piece.Name} suelto {v}", new[] { (model, 0) }, false)).ToArray(),
            }).ToArray();
            CrowdPropSet.Track[] tracks = _tracks.Select(track => new CrowdPropSet.Track
            {
                action = track.Action,
                piece = _pieces.IndexOf(track.Piece),
                frames = track.Frames,
            }).ToArray();
            foreach (Mesh mesh in held.Concat(pieces.SelectMany(piece => piece.models)))
            {
                AssetDatabase.AddObjectToAsset(mesh, set);
            }

            set.EditorAssign(material, palette, held.ToArray(), ranges, pieces, tracks);
            EditorUtility.SetDirty(set);
            Debug.Log($"Acciones: {Clips.Count} clips, {held.Count} mallas de objetos ({held.Sum(mesh => mesh.vertexCount) / 3} triángulos).");
            return set;
        }

        /// <summary>
        /// Caras planas de un color. Animada: UV0, su columna en la textura de huesos, y UV1, el color. Suelta: solo el color, en la UV0.
        /// </summary>
        private Mesh Build(string name, IEnumerable<(Model model, int column)> parts, bool animated)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var columns = new List<Vector2>();
            var colors = new List<Vector2>();
            foreach ((Model model, int column) in parts)
            {
                for (int t = 0; t < model.Colors.Length; t++)
                {
                    Vector3 a = model.Vertices[3 * t];
                    Vector3 b = model.Vertices[3 * t + 1];
                    Vector3 c = model.Vertices[3 * t + 2];
                    // Con las aristas ya normalizadas: el producto de dos aristas de milímetros es tan pequeño que
                    // Vector3.normalized lo da por cero, y una normal nula se ve como una bola de luz (NaN y bloom).
                    Vector3 normal = Vector3.Cross((b - a).normalized, (c - a).normalized).normalized;
                    foreach (Vector3 vertex in new[] { a, b, c })
                    {
                        vertices.Add(vertex);
                        normals.Add(normal);
                        columns.Add(new Vector2(column, 0f));
                        colors.Add(new Vector2((model.Colors[t] + 0.5f) / _colors.Length, 0.5f));
                    }
                }
            }

            var mesh = new Mesh { name = name, indexFormat = vertices.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, animated ? columns : colors);
            if (animated)
            {
                mesh.SetUVs(1, colors);
            }

            mesh.SetTriangles(Enumerable.Range(0, vertices.Count).ToArray(), 0);
            if (animated)
            {
                mesh.bounds = new Bounds(new Vector3(0f, 1.1f, 0.2f), new Vector3(2.6f, 3.4f, 2.6f)); // Se mueve por la textura.
            }

            return mesh;
        }
    }
}
