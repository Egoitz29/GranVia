using System.Collections.Generic;
using Unity.Entities;
using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>
    /// Lo que se le cae a la gente al morir: el móvil, el café, la guitarra... Salen de donde los llevaban, con física, y se
    /// quedan en el suelo. Hay un tope: al pasarlo se reutiliza el más antiguo.
    /// </summary>
    public sealed class CrowdDroppedProps
    {
        private const int Max = 48;

        /// <summary>Lo más fina (m) que puede ser la caja de un objeto: un mapa o un móvil se colarían por el suelo.</summary>
        private const float MinThickness = 0.045f;

        /// <summary>Segundos hasta quedarse fijo donde esté: ya no gasta física.</summary>
        private const float SettleTime = 6f;

        /// <summary>Caída (m) a partir de la que se da por perdido.</summary>
        private const float MaxFall = 4f;

        private sealed class Item
        {
            public GameObject Holder;
            public MeshFilter Filter;
            public BoxCollider Box;
            public Rigidbody Body;
            public Entity Owner;
            public float Released;
            public float Height;
        }

        private readonly CrowdPropSet _props;
        private readonly Transform _root;
        private readonly Material _material;
        private readonly List<Item> _items = new List<Item>();
        private int _next;

        /// <param name="style">El material de los muñecos: mismo acabado, sin animación horneada.</param>
        public CrowdDroppedProps(CrowdPropSet props, Material style, Transform root)
        {
            _props = props;
            _root = root;
            _material = new Material(style) { name = "Objetos caídos", hideFlags = HideFlags.DontSave };
            _material.SetTexture("_BaseMap", props.Colors);
        }

        /// <param name="phase">Fase de animación con la que ha muerto (ver <see cref="AgentAnimationPhase"/>).</param>
        public void Drop(Entity owner, int variant, float phase, Matrix4x4 place, Vector3 velocity)
        {
            if (!AgentAnimationPhase.IsGesture(phase))
            {
                return;
            }

            float gesture = -phase - 2f;
            int action = Mathf.FloorToInt(gesture) - CrowdActionTable.First;
            foreach (CrowdPropSet.Track track in _props.Tracks)
            {
                if (track.action != action)
                {
                    continue;
                }

                int frame = Mathf.Clamp((int)(Mathf.Repeat(gesture, 1f) * track.frames.Length), 0, track.frames.Length - 1);
                Matrix4x4 pose = place * track.frames[frame];
                Vector3 scale = pose.lossyScale;
                if (Mathf.Max(scale.x, scale.y, scale.z) < 0.2f)
                {
                    continue; // Aún no lo ha sacado.
                }

                CrowdPropSet.Piece piece = _props.Pieces[track.piece];
                Release(owner, piece.models[variant % piece.models.Length], pose, scale, piece.grounded, velocity);
            }
        }

        private void Release(Entity owner, Mesh mesh, Matrix4x4 pose, Vector3 scale, bool grounded, Vector3 velocity)
        {
            Item item = Take();
            item.Owner = owner;
            item.Released = Time.time;
            item.Height = pose.m13;
            item.Holder.SetActive(false);
            item.Filter.sharedMesh = mesh;
            item.Holder.transform.SetPositionAndRotation(pose.GetColumn(3), pose.rotation);
            item.Holder.transform.localScale = scale;
            item.Box.center = mesh.bounds.center;
            Vector3 size = mesh.bounds.size;
            for (int i = 0; i < 3; i++)
            {
                size[i] = Mathf.Max(size[i], MinThickness / Mathf.Max(scale[i], 0.01f));
            }

            item.Box.size = size;
            item.Box.enabled = !grounded;
            item.Body.isKinematic = grounded;
            item.Holder.SetActive(true);
            if (!grounded)
            {
                item.Body.linearVelocity = velocity * 0.6f + Random.insideUnitSphere * 0.7f + Vector3.up * 0.6f;
                item.Body.angularVelocity = Random.insideUnitSphere * 6f;
            }
        }

        private Item Take()
        {
            if (_items.Count >= Max)
            {
                _next = (_next + 1) % Max;
                return _items[_next];
            }

            var holder = new GameObject("ObjetoCaido") { layer = CrowdRagdoll.BodyLayer };
            holder.transform.SetParent(_root, false);
            var item = new Item { Holder = holder, Filter = holder.AddComponent<MeshFilter>(), Box = holder.AddComponent<BoxCollider>() };
            holder.AddComponent<MeshRenderer>().sharedMaterial = _material;
            item.Body = holder.AddComponent<Rigidbody>();
            item.Body.mass = 0.4f;
            item.Body.angularDamping = 0.6f;
            item.Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic; // El suelo es una malla sin grosor.
            _items.Add(item);
            return item;
        }

        /// <summary>En cada fotograma: se quedan fijos al rato y se van con su dueño, para que al vaciarse la calle no quede nada.</summary>
        public void Update(EntityManager entities)
        {
            foreach (Item item in _items)
            {
                if (!item.Holder.activeSelf)
                {
                    continue;
                }

                if (!entities.Exists(item.Owner) || item.Holder.transform.position.y < item.Height - MaxFall)
                {
                    item.Holder.SetActive(false);
                }
                else if (!item.Body.isKinematic && Time.time - item.Released > SettleTime)
                {
                    item.Body.isKinematic = true;
                }
            }
        }

        public void Dispose() => Object.Destroy(_material);
    }
}
