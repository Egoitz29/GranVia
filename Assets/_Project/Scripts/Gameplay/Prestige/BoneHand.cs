using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La mano de hueso de la Muerte, que sale del suelo: antebrazo, palma y cinco dedos que se cierran. La muñeca está en el origen y
    /// la mano va hacia +Z; los dedos se cierran hacia -Y. A escala 1 mide como la de una persona.
    /// </summary>
    internal sealed class BoneHand
    {
        private static Mesh _phalanx;
        private static Mesh _forearm;
        private static Mesh _grip;

        private readonly List<(Transform joint, Quaternion open, float share)> _joints = new List<(Transform, Quaternion, float)>();

        private BoneHand(Transform root) => Root = root;

        public Transform Root { get; }

        /// <summary>De una pieza y ya agarrando: para sacar muchas.</summary>
        public static Mesh Grip
        {
            get
            {
                if (_grip != null)
                {
                    return _grip;
                }

                BoneHand hand = Build();
                hand.Curl(0.55f);
                MeshFilter[] parts = hand.Root.GetComponentsInChildren<MeshFilter>();
                var pieces = new CombineInstance[parts.Length];
                for (int i = 0; i < parts.Length; i++)
                {
                    pieces[i] = new CombineInstance { mesh = parts[i].sharedMesh, transform = parts[i].transform.localToWorldMatrix };
                }

                _grip = new Mesh { name = "Mano que agarra" };
                _grip.CombineMeshes(pieces);
                Object.Destroy(hand.Root.gameObject);
                return _grip;
            }
        }

        public static BoneHand Build()
        {
            if (_phalanx == null)
            {
                _phalanx = PrestigeFx.Spindle("Falange", 6, (0f, 0f), (0.01f, 0.2f), (0.12f, 0.24f), (0.3f, 0.13f), (0.7f, 0.12f), (0.9f, 0.2f), (0.99f, 0.16f), (1f, 0f));
                _forearm = PrestigeFx.Spindle("Antebrazo", 6, (0f, 0f), (0.01f, 0.05f), (0.08f, 0.042f), (0.2f, 0.026f), (0.8f, 0.028f), (0.93f, 0.05f), (0.99f, 0.045f), (1f, 0f));
            }

            var hand = new BoneHand(new GameObject("Mano de hueso").transform);
            for (int i = -1; i <= 1; i += 2)
            {
                Bone(hand.Root, _forearm, new Vector3(0.05f * i, 0f, -1.5f), Quaternion.Euler(0f, -0.9f * i, 0f), new Vector3(1f, 1f, 1.5f));
            }

            Bone(hand.Root, _phalanx, new Vector3(-0.1f, 0f, 0.01f), Quaternion.Euler(0f, 90f, 0f), new Vector3(0.24f, 0.24f, 0.2f)); // El carpo.
            for (int i = 0; i < 4; i++)
            {
                float x = (i - 1.5f) * 0.062f;
                float size = i == 1 || i == 2 ? 1f : i == 0 ? 0.92f : 0.76f;
                var from = new Vector3(x * 0.55f, 0f, 0.02f);
                var knuckle = new Vector3(x, 0.012f, 0.27f);
                Bone(hand.Root, _phalanx, from, Quaternion.LookRotation(knuckle - from), new Vector3(0.12f, 0.12f, Vector3.Distance(from, knuckle)));
                Transform joint = hand.Joint(hand.Root, knuckle, Quaternion.Euler(0f, x * 130f, 0f), 1f);
                foreach (float length in new[] { 0.16f, 0.11f, 0.085f })
                {
                    Bone(joint, _phalanx, Vector3.zero, Quaternion.identity, new Vector3(0.115f * size, 0.115f * size, length * size));
                    joint = length > 0.09f ? hand.Joint(joint, Vector3.forward * (length * size * 0.97f), Quaternion.identity, 1.05f) : joint;
                }
            }

            Transform thumb = hand.Joint(hand.Root, new Vector3(-0.045f, -0.01f, 0.05f), Quaternion.Euler(18f, -52f, 0f), 0.35f);
            foreach (float length in new[] { 0.14f, 0.12f, 0.09f })
            {
                Bone(thumb, _phalanx, Vector3.zero, Quaternion.identity, new Vector3(0.125f, 0.125f, length));
                thumb = length > 0.1f ? hand.Joint(thumb, Vector3.forward * (length * 0.97f), Quaternion.Euler(0f, 14f, 0f), 0.6f) : thumb;
            }

            return hand;
        }

        /// <summary>0, abierta del todo y algo echada hacia atrás; 1, el puño.</summary>
        public void Curl(float closed)
        {
            foreach ((Transform joint, Quaternion open, float share) in _joints)
            {
                joint.localRotation = open * Quaternion.Euler(Mathf.LerpUnclamped(-10f, 78f, closed) * share, 0f, 0f);
            }
        }

        private Transform Joint(Transform parent, Vector3 at, Quaternion open, float share)
        {
            var joint = new GameObject("Nudillo").transform;
            joint.SetParent(parent, false);
            joint.SetLocalPositionAndRotation(at, open);
            _joints.Add((joint, open, share));
            return joint;
        }

        private static void Bone(Transform parent, Mesh mesh, Vector3 at, Quaternion rotation, Vector3 scale)
        {
            var bone = new GameObject("Hueso");
            bone.transform.SetParent(parent, false);
            bone.transform.SetLocalPositionAndRotation(at, rotation);
            bone.transform.localScale = scale;
            bone.AddComponent<MeshFilter>().sharedMesh = mesh;
            bone.AddComponent<MeshRenderer>().sharedMaterial = PrestigeFx.Bone;
        }
    }
}
