using System.Collections.Generic;
using Unity.Entities;
using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>
    /// Lo que se le cae a la gente al morir: el móvil, el café, la guitarra... Salen de donde los llevaban, con física, y se
    /// quedan en el suelo. Como el sombrero y las gafas, se llevan pegada la tinta de la Muerte y pasan al gris de los
    /// muertos. En cuanto se paran sueltan la física. Hay un tope: al pasarlo se reutiliza uno que no se esté viendo.
    /// </summary>
    public sealed class CrowdDroppedProps
    {
        private const int Max = 48;

        /// <summary>Lo más fina (m) que puede ser la caja de un objeto: un mapa o un móvil se colarían por el suelo.</summary>
        private const float MinThickness = 0.045f;

        /// <summary>Segundos como mucho con física: aunque siga rodando, se queda fijo donde esté.</summary>
        private const float SettleTime = 6f;

        /// <summary>Desde estos segundos, lo que siga rodando se va frenando: llega casi parado a <see cref="SettleTime"/>.</summary>
        private const float BrakeTime = 2.5f;
        private const float Damping = 0.6f;

        /// <summary>Lo que bota cada uno: le toca uno de estos al azar.</summary>
        private static readonly float[] Bounces = { 0.12f, 0.28f, 0.42f };

        /// <summary>Lo rápido (m/s) que se posa del todo al pararse, y que se hunde cuando retiran a su dueño.</summary>
        private const float LowerSpeed = 0.15f;
        private const float SinkSpeed = 0.35f;

        /// <summary>Más despacio que esto (m/s y rad/s) durante <see cref="RestTime"/> segundos seguidos, está parado.</summary>
        private const float RestSpeed = 0.12f;
        private const float RestSpin = 0.6f;
        private const float RestTime = 0.3f;

        /// <summary>
        /// Lo más lejos (m) del objeto que puede quedar el punto de la mancha: el filo se apaga al acercarse a
        /// <see cref="AgentGrey.MaxRadius"/> y, más allá, se volvería gris sin que se viera pasar.
        /// </summary>
        public const float MaxInkDistance = 1.1f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int GreyId = Shader.PropertyToID("_Grey");
        private static readonly int CutId = Shader.PropertyToID("_Cut");

        /// <summary>Caída (m) a partir de la que se da por perdido.</summary>
        private const float MaxFall = 4f;

        private sealed class Item
        {
            public GameObject Holder;
            public MeshFilter Filter;
            public BoxCollider Box;
            public Rigidbody Body;
            public MeshRenderer Renderer;
            public Entity Owner;
            public float Released;
            public float Height;
            public float Rest;

            /// <summary>Lo que le falta (m) por bajar, ya sin física, para tocar el suelo (ver <see cref="Gap"/>).</summary>
            public float Lower;

            /// <summary>Su dueño ya no está: se hunde lo que mide y desaparece.</summary>
            public bool Leaving;

            /// <summary>Aún no es gris del todo: hay que teñirlo cada fotograma.</summary>
            public bool Greying;
            public Color StartTint;

            /// <summary>Radio (m) de la mancha (ver <see cref="AgentGrey"/>); 0 = sin tinta, solo se apaga.</summary>
            public float InkRadius;

            // El punto de la mancha y la normal del tajo, en el espacio del objeto: van pegados a él.
            public Vector3 InkLocal;
            public Vector3 CutLocal;
            public float CutMode;
        }

        private readonly CrowdPropSet _props;
        private readonly Transform _root;
        private readonly Material _material;

        /// <summary>El de los que ya son grises del todo: compartido y sin propiedades sueltas, se dibujan juntos.</summary>
        private readonly Material _deadMaterial;
        private readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();
        private readonly List<Item> _items = new List<Item>();
        private readonly PhysicsMaterial[] _bounces = new PhysicsMaterial[Bounces.Length];

        /// <param name="style">El material de los muñecos: mismo acabado, sin animación horneada.</param>
        public CrowdDroppedProps(CrowdPropSet props, Material style, Transform root)
        {
            _props = props;
            _root = root;
            _material = new Material(style) { name = "Objetos caídos", hideFlags = HideFlags.DontSave };
            _material.SetTexture("_BaseMap", props.Colors);
            _deadMaterial = new Material(_material) { name = "Objetos caídos (gris)", hideFlags = HideFlags.DontSave };
            for (int i = 0; i < Bounces.Length; i++)
            {
                _bounces[i] = new PhysicsMaterial("Objeto caído")
                {
                    bounciness = Bounces[i], bounceCombine = PhysicsMaterialCombine.Maximum, hideFlags = HideFlags.DontSave,
                };
            }
        }

        /// <param name="phase">Fase de animación con la que ha muerto (ver <see cref="AgentAnimationPhase"/>).</param>
        /// <param name="tint">El color (lineal) del dueño al morir; <paramref name="grey"/> y <paramref name="cut"/>, su tinta (ver
        /// <see cref="AgentGrey"/> y <see cref="AgentCut"/>).</param>
        public void Drop(Entity owner, int variant, float phase, Matrix4x4 place, Vector3 velocity, Color tint, Vector4 grey, Vector4 cut)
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
                Item item = Release(owner, piece.models[variant % piece.models.Length], pose, scale, piece.grounded, velocity);
                BeginGrey(item, tint, grey, cut);
            }
        }

        private Item Release(Entity owner, Mesh mesh, Matrix4x4 pose, Vector3 scale, bool grounded, Vector3 velocity)
        {
            Item item = Take();
            item.Owner = owner;
            item.Released = Time.time;
            item.Height = pose.m13;
            item.Rest = 0f;
            item.Lower = 0f;
            item.Leaving = false;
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
            item.Body.detectCollisions = !grounded;
            item.Body.isKinematic = grounded;
            item.Body.interpolation = grounded ? RigidbodyInterpolation.None : RigidbodyInterpolation.Interpolate;
            item.Holder.SetActive(true);
            if (!grounded)
            {
                item.Box.sharedMaterial = _bounces[Random.Range(0, _bounces.Length)];
                item.Body.linearDamping = 0f;
                item.Body.angularDamping = Damping;
                item.Body.linearVelocity = velocity * 0.6f + Random.insideUnitSphere * 0.7f + Vector3.up * Random.Range(0.3f, 1.1f);
                item.Body.angularVelocity = Random.onUnitSphere * Random.Range(2f, 6.5f); // Siempre algo de giro.
            }

            return item;
        }

        /// <summary>Se lleva pegada la mancha que tenía su dueño al morir.</summary>
        private void BeginGrey(Item item, Color tint, Vector4 grey, Vector4 cut)
        {
            Transform piece = item.Holder.transform;
            item.Greying = true;
            item.StartTint = tint;
            item.InkRadius = grey.w;
            Vector3 center = piece.TransformPoint(item.Filter.sharedMesh.bounds.center);
            item.InkLocal = piece.InverseTransformPoint(center + Vector3.ClampMagnitude((Vector3)grey - center, MaxInkDistance));
            item.CutMode = cut.w;
            item.CutLocal = piece.InverseTransformDirection(cut);
            item.Renderer.sharedMaterial = _material;
            Paint(item, tint);
        }

        private void Paint(Item item, Color tint)
        {
            Vector4 grey = Vector4.zero;
            Vector4 cut = Vector4.zero;
            if (item.InkRadius > 0f)
            {
                Transform piece = item.Holder.transform;
                grey = piece.TransformPoint(item.InkLocal);
                grey.w = item.InkRadius;
                if (item.CutMode > 0f)
                {
                    cut = piece.TransformDirection(item.CutLocal);
                    cut.w = item.CutMode;
                }
            }

            // SetVector no convierte de gamma a lineal: el valor ya es lineal.
            _block.SetVector(BaseColorId, tint);
            _block.SetVector(GreyId, grey);
            _block.SetVector(CutId, cut);
            item.Renderer.SetPropertyBlock(_block);
        }

        /// <summary>
        /// Un paso hacia el gris, como el cuerpo: con tinta conserva su color y solo es gris por donde ya ha pasado el filo
        /// violeta (lo pinta el shader); cubierto entero, lleva el gris del todo y el shader funde la tinta hacia él. Sin
        /// tinta, se apaga poco a poco.
        /// </summary>
        private void Grey(Item item, Color deadTint, float fadeDuration, float deltaTime)
        {
            if (item.InkRadius > 0f)
            {
                item.InkRadius = AgentGrey.Grow(item.InkRadius, deltaTime);
                if (item.InkRadius < AgentGrey.SettleRadius)
                {
                    Paint(item, item.InkRadius < AgentGrey.MaxRadius ? item.StartTint : deadTint);
                    return;
                }
            }
            else
            {
                float t = (Time.time - item.Released) / fadeDuration;
                if (t < 1f)
                {
                    Paint(item, Color.LerpUnclamped(item.StartTint, deadTint, t));
                    return;
                }
            }

            item.Greying = false;
            _deadMaterial.SetColor(BaseColorId, deadTint.gamma); // El material sí convierte de gamma a lineal.
            item.Renderer.SetPropertyBlock(null);
            item.Renderer.sharedMaterial = _deadMaterial;
        }

        /// <summary>Fuera de la física, donde esté: ni se mueve ni choca nada con él.</summary>
        private static void Settle(Item item)
        {
            item.Lower = Gap(item);
            item.Body.interpolation = RigidbodyInterpolation.None;
            item.Body.isKinematic = true;
            item.Body.detectCollisions = false;
            item.Box.enabled = false;
        }

        /// <summary>
        /// Lo que queda en el aire (m): la caja de los más finos es más gorda que ellos (<see cref="MinThickness"/>) y es ella
        /// la que se apoya. Cuenta solo lo que la caja sobresale hacia abajo, según cómo haya caído.
        /// </summary>
        private static float Gap(Item item)
        {
            Transform piece = item.Holder.transform;
            Vector3 extra = Vector3.Scale(item.Box.size - item.Filter.sharedMesh.bounds.size, piece.localScale) * 0.5f;
            return Mathf.Abs(piece.right.y) * extra.x + Mathf.Abs(piece.up.y) * extra.y + Mathf.Abs(piece.forward.y) * extra.z;
        }

        private static void MoveDown(Item item, float distance) => item.Holder.transform.position += Vector3.down * distance;

        /// <summary>Se hunde como los cuerpos y se apaga cuando ya no asoma, o enseguida si nadie lo mira.</summary>
        private static void Leave(Item item, float deltaTime)
        {
            if (!item.Leaving)
            {
                Settle(item);
                item.Leaving = true;
                item.Lower += item.Renderer.bounds.size.y + 0.02f;
            }

            float step = SinkSpeed * deltaTime;
            item.Lower -= step;
            MoveDown(item, step);
            if (item.Lower <= 0f || !item.Renderer.isVisible)
            {
                item.Holder.SetActive(false);
            }
        }

        private static void Brake(Item item)
        {
            float late = Time.time - item.Released - BrakeTime;
            if (late > 0f)
            {
                item.Body.linearDamping = late;
                item.Body.angularDamping = Damping + late * 2f;
            }
        }

        private static bool IsStill(Item item, float deltaTime)
        {
            bool slow = item.Body.linearVelocity.sqrMagnitude < RestSpeed * RestSpeed
                        && item.Body.angularVelocity.sqrMagnitude < RestSpin * RestSpin;
            item.Rest = slow ? item.Rest + deltaTime : 0f;
            return item.Rest >= RestTime || item.Body.IsSleeping();
        }

        private Item Take()
        {
            if (_items.Count >= Max)
            {
                return Reusable();
            }

            var holder = new GameObject("ObjetoCaido") { layer = CrowdRagdoll.BodyLayer };
            holder.transform.SetParent(_root, false);
            var item = new Item { Holder = holder, Filter = holder.AddComponent<MeshFilter>(), Box = holder.AddComponent<BoxCollider>() };
            item.Renderer = holder.AddComponent<MeshRenderer>();
            item.Body = holder.AddComponent<Rigidbody>();
            item.Body.mass = 0.4f;
            item.Body.maxDepenetrationVelocity = 2f; // Si nace pegado a una pared, que no salga disparado.
            item.Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic; // El suelo es una malla sin grosor.
            _items.Add(item);
            return item;
        }

        /// <summary>
        /// Al llegar al tope, el que menos se note: uno ya apagado; si no, el más antiguo de los que no se ven; y si se ven
        /// todos, el más lejano.
        /// </summary>
        private Item Reusable()
        {
            Camera camera = Camera.main;
            Vector3 eye = camera != null ? camera.transform.position : Vector3.zero;
            Item hidden = null;
            Item farthest = null;
            float farthestDistance = -1f;
            foreach (Item item in _items)
            {
                if (!item.Holder.activeSelf)
                {
                    return item;
                }

                // Los de este mismo fotograma aún no han pasado por la cámara: no cuentan como escondidos.
                if (!item.Renderer.isVisible && item.Released < Time.time && (hidden == null || item.Released < hidden.Released))
                {
                    hidden = item;
                }

                float distance = (item.Holder.transform.position - eye).sqrMagnitude;
                if (distance > farthestDistance)
                {
                    farthestDistance = distance;
                    farthest = item;
                }
            }

            return hidden ?? farthest;
        }

        /// <summary>En cada fotograma: se vuelven grises, se quedan fijos al pararse y se van con su dueño, para que al vaciarse la calle no quede nada.</summary>
        /// <param name="deadTint">El gris (lineal) de los muertos.</param>
        /// <param name="fadeDuration">Segundos que tarda un cuerpo sin tinta en apagarse.</param>
        public void Update(EntityManager entities, Color deadTint, float fadeDuration, float deltaTime)
        {
            foreach (Item item in _items)
            {
                if (!item.Holder.activeSelf)
                {
                    continue;
                }

                if (item.Holder.transform.position.y < item.Height - MaxFall)
                {
                    item.Holder.SetActive(false);
                    continue;
                }

                if (item.Leaving || !entities.Exists(item.Owner))
                {
                    Leave(item, deltaTime);
                    continue;
                }

                if (!item.Body.isKinematic)
                {
                    if (IsStill(item, deltaTime) || Time.time - item.Released > SettleTime)
                    {
                        Settle(item);
                    }
                    else
                    {
                        Brake(item);
                    }
                }
                else if (item.Lower > 0f)
                {
                    float step = Mathf.Min(item.Lower, LowerSpeed * deltaTime);
                    item.Lower -= step;
                    MoveDown(item, step);
                }

                if (item.Greying)
                {
                    Grey(item, deadTint, fadeDuration, deltaTime);
                }
            }
        }

        public void Dispose()
        {
            Object.Destroy(_material);
            Object.Destroy(_deadMaterial);
            foreach (PhysicsMaterial bounce in _bounces)
            {
                Object.Destroy(bounce);
            }
        }
    }
}
