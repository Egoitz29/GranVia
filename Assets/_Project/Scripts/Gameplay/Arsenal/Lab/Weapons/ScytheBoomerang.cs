using System;
using System.Collections.Generic;
using GranVia.Crowd;
using GranVia.Gameplay.Upgrades.Tree;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GranVia.Gameplay.Lab
{
    /// <summary>
    /// Guadaña búmeran: la Muerte lleva su guadaña en las manos, da un tajo y la suelta a mitad del golpe. Sale
    /// girando en plano como un búmeran, recta hacia donde apuntas; a lo lejos se frena, gira y vuelve a las manos, que
    /// suben a cogerla, por otro carril haciendo un bucle, así que barre dos pasillos de gente por lanzamiento. A quien cruza le corta lo
    /// que haya a la altura de la hoja (apuntando al cuello, cabezas; a las rodillas, piernas; al tronco, partido en dos)
    /// y los cuerpos caídos que toca salen despedidos. No choca ni rebota con nada: siempre hace su bucle, sin meterse en
    /// los edificios. No se la pierde de vista: el bucle gira con la mirada.
    /// Cada nivel de la mejora la hace llegar más lejos y ser más grande, así que corta un pasillo más ancho.
    /// Clic: tajo y lanzamiento con curva a la izquierda. Clic derecho: con curva a la derecha. Clic con la guadaña
    /// fuera: que vuelva ya.
    /// </summary>
    public sealed class ScytheBoomerang : LabWeapon
    {
        internal static float Speed = 28f;
        internal static float Range = 13f; // Más lejos es un punto entre la gente: no se la ve.
        internal static float Curve = 0.32f;
        internal static int Pierce = 0; // 0 = sin tope: corta a todos los que toca.
        internal static float FlightScale = 1.6f;
        internal static float ReleaseTime = 0.19f;

        /// <summary>Lo que da cada nivel de la mejora después del primero: metros de alcance y parte del tamaño (y del corte).</summary>
        private const float ReachPerLevel = 4f;
        private const float SizePerLevel = 0.15f;

        /// <summary>Hasta dónde llega (m) con <paramref name="level"/> niveles comprados.</summary>
        internal static float ReachAt(int level) => Range + ReachPerLevel * (Mathf.Max(level, 1) - 1);

        /// <summary>Cuánto crece en vuelo, sobre el tamaño del primer nivel.</summary>
        internal static float SizeAt(int level) => 1f + SizePerLevel * (Mathf.Max(level, 1) - 1);

        private static int Level => Gameplay.Arsenal.Instance != null ? Gameplay.Arsenal.Instance.ScytheBoomerangLevel : 1;

        /// <summary>El alcance (m) y el tamaño en vuelo de la que se tiene.</summary>
        internal static float CurrentReach => ReachAt(Level);
        internal static float CurrentScale => FlightScale * SizeAt(Level) * (1f + 2f * MoonBlade.Share);

        private static ScytheBoomerang _instance;

        public ScytheBoomerang() => _instance = this;

        /// <summary>La guadaña está volando o a punto de soltarse: la guadaña no siega mientras tanto.</summary>
        internal static bool Busy => _instance != null && (_instance._flight != null || Time.time < _instance._windingUntil);

        private ScytheBoomerangFlight _flight;
        private float _windingUntil; // Dando el tajo: aún no la ha soltado (por tiempo: si se cancela el tajo, no se queda trabada).

        public override string Name => "Guadaña búmeran";
        public override string Description => "Clic: tajo y la lanza con curva a la izquierda (der.: a la derecha). Corta a su altura a la ida y a la vuelta. Clic con ella fuera: que vuelva.";
        public override UpgradeGlyph Glyph => UpgradeGlyph.Scythe;
        public override float Interval => 0.25f;
        public override bool Hand => true;

        /// <summary>La guadaña en las manos mientras no vuela (o ya están arriba para cogerla); volando, la mano suelta.</summary>
        public override WeaponId Shows => _flight == null || _flight.Arriving ? WeaponId.Scythe : WeaponId.None;

        public override void OnPress() => ThrowFromSlot(1f);

        public override void OnAltPress() => ThrowFromSlot(-1f);

        private void ThrowFromSlot(float curveSide)
        {
            if (_flight == null)
            {
                _fromScythe = false;
            }

            Throw(curveSide);
        }

        private void Throw(float curveSide)
        {
            if (_flight != null)
            {
                _flight.Recall();
                return;
            }

            if (Time.time < _windingUntil || Arsenal.View.IsSwinging)
            {
                return;
            }

            _windingUntil = Time.time + ReleaseTime + 0.1f;
            Arsenal.Sounds.ScytheDraw(); // Coge impulso; el silbido fuerte, al soltarla.
            Arsenal.View.Scythe.Throw(ReleaseTime, () => Release(curveSide));
        }

        /// <summary>A mitad del tajo: la guadaña sale de las manos.</summary>
        private void Release(float curveSide)
        {
            _windingUntil = 0f;
            if (Arsenal == null || !IsHeld())
            {
                return; // Se ha cambiado de arma durante el tajo.
            }

            // Sale de donde se ve en las manos, tal como va en el tajo.
            GameObject model = Arsenal.View.CloneScythe(out Vector3 tip, out Vector3 heel, out Bounds bounds);
            Vector3 start = model.transform.TransformPoint(bounds.center);
            if (Physics.Linecast(Eye.position, start, out RaycastHit wall, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                start = wall.point + wall.normal * 0.1f;
            }

            // Hacia el punto de mira: así corta a la altura que se apunta.
            float reach = CurrentReach;
            Vector3 target = AimPoint(reach, out RaycastHit hit) ? hit.point : Eye.position + Eye.forward * reach;
            if (PickAgent(reach, out _, out Vector3 chest, 2f))
            {
                // Apuntando a alguien, a la altura exacta del punto de mira sobre él.
                float along = Vector3.Dot(chest - Eye.position, Eye.forward);
                target = Eye.position + Eye.forward * Mathf.Max(along, 1f);
            }

            Vector3 direction = (target - start).normalized;
            _flight = ScytheBoomerangFlight.Launch(model, tip, heel, bounds, start, direction * Speed, Eye, Arsenal.Sounds, curveSide, reach, Caught, Arriving);
            Arsenal.View.Scythe.LetGo();
            Arsenal.Sounds.ScytheThrow();
            Recoil(0.35f, 0.6f);
            Shake(0.06f);
        }

        /// <summary>Está a punto de llegar: las manos suben a por ella.</summary>
        private void Arriving()
        {
            if (Arsenal != null && Arsenal.View != null && IsHeld())
            {
                Arsenal.View.ShowNow(WeaponId.Scythe);
                Arsenal.View.Scythe.Reach();
            }
        }

        /// <param name="flown">La guadaña como venía por el aire; null si no ha llegado a las manos.</param>
        private void Caught(Transform flown)
        {
            _flight = null;
            if (Arsenal == null || Arsenal.Player == null)
            {
                return; // Se está cerrando la escena.
            }

            if (IsHeld() && Arsenal.View.Scythe.IsWaiting)
            {
                Arsenal.View.Scythe.Catch(flown, Clack);
            }
            else
            {
                Clack();
            }
        }

        /// <summary>Se cierran los dedos: el golpe en los brazos y un clac seco.</summary>
        private void Clack()
        {
            Recoil(0.45f, 0.4f);
            Shake(0.08f);
            Arsenal.Sounds.BoltHome();
        }

        /// <summary>La guadaña que se lleva en la mano está volando, sin nadie esperándola todavía (se ve la mano suelta).</summary>
        internal static bool InFlight => _instance != null && _instance._flight != null && !_instance._flight.Arriving && _instance._fromScythe;

        /// <summary>
        /// La habilidad de la guadaña (comprada en el árbol): con la guadaña en la mano, Q la lanza con curva a la izquierda
        /// y, con ella fuera, Q o clic la hacen volver. Lo llama <see cref="Arsenal"/> cada frame con la guadaña en la mano.
        /// </summary>
        internal static void DriveFromScythe(bool canAct)
        {
            ScytheBoomerang weapon = _instance;
            if (weapon == null)
            {
                return;
            }

            bool throwKey = Controls.ScythePressed;
            if (weapon._flight != null)
            {
                if (throwKey || Controls.AttackPressed)
                {
                    weapon._flight.Recall();
                }

                return;
            }

            if (throwKey && canAct)
            {
                weapon._fromScythe = true;
                weapon.Throw(1f);
            }
        }

        private bool _fromScythe;

        /// <summary>Esta arma está en la mano: en la ranura 4 del laboratorio o, lanzada con Q, la guadaña.</summary>
        private bool IsHeld() => _fromScythe
            ? Arsenal.WieldsScythe
            : Arsenal.Current == WeaponId.Lab && LabArsenal.Instance != null && LabArsenal.Instance.Current == this;

        public override void Settings()
        {
            Speed = Slider("Velocidad", Speed, 8f, 60f);
            Range = Slider("Alcance (m)", Range, 8f, 80f);
            Curve = Slider("Anchura del bucle", Curve, 0f, 0.8f);
            FlightScale = Slider("Tamaño en vuelo", FlightScale, 0.8f, 3f);
            ReleaseTime = Slider("Lo que tarda en soltarla (s)", ReleaseTime, 0.1f, 0.4f);
            Pierce = Mathf.RoundToInt(Slider("Cortes por lanzamiento (0 = sin tope)", Pierce, 0f, 80f));
        }
    }

    /// <summary>
    /// La guadaña en el aire. Sigue un bucle de búmeran (ver <see cref="LoopPoint"/>) que acaba en las manos aunque el
    /// jugador se haya movido y que gira con su mirada (ver <see cref="KeepInView"/>); si se la llama, vuela libre
    /// buscando las manos. Nada la para: ni rebota ni choca.
    /// </summary>
    internal sealed class ScytheBoomerangFlight : MonoBehaviour
    {
        private const float MaxTime = 8f;
        private const float CatchDistance = 0.9f;
        private const float ReachTime = 0.3f; // Con lo que suben las manos antes de que llegue.
        private const float LayTime = 0.14f; // Lo que tarda en tumbarse al salir de las manos.

        /// <summary>Hasta qué parte de media pantalla (a lo ancho) puede apartarse antes de que el bucle gire con la mirada.</summary>
        private const float ViewShare = 0.6f;

        /// <summary>Lo deprisa que gira el bucle hacia la mirada (1/s) y lo más que corre de lado por eso (m/s).</summary>
        private const float SteerSharpness = 10f;

        private const float SteerSpeed = 60f;

        /// <summary>Si el jugador gira más deprisa de lo que ella puede seguir, el bucle se encoge hasta esto (m) a esta velocidad (m/s): de cerca sí le sigue.</summary>
        private const float TightReach = 6f;

        private const float TightenSpeed = 70f;

        /// <summary>Lo que se separa de las fachadas y del suelo (m), y lo mínimo que se aleja con una pared delante.</summary>
        private const float WallMargin = 1.5f;

        private const float GroundMargin = 0.35f;
        private const float MinReach = 5f;

        /// <summary>De lejos (m, de aquí a aquí) se inclina hacia el jugador, para no verla de canto, y se dibuja mayor (corta lo mismo).</summary>
        private const float FarFrom = 4f;

        private const float FarTo = 13f;
        private const float FarTilt = 10f;

        /// <summary>Lo que se inclina hacia dentro al dar la vuelta (grados). Con más, sumado a lo de lejos, se pone casi vertical.</summary>
        private const float TurnBank = 8f;

        /// <summary>Lo mínimo que ocupa en pantalla (grados de radio) y lo más que se agranda para llegar.</summary>
        private const float MinViewRadius = 9.5f;

        private const float FarScale = 2.2f;

        /// <summary>El arco que deja la hoja al girar: cuánto da de la vuelta (grados), su ancho (parte del radio) y su color.</summary>
        private const float ArcSweep = 300f;

        private const float ArcWidth = 0.26f;
        private static readonly Color ArcColor = new Color(1.3f, 0.7f, 3f, 0.95f);

        /// <summary>Cortes de todas las guadañas lanzadas desde que empezó la partida (para las capturas de prueba).</summary>
        internal static int TotalCuts;

        private readonly List<(Entity agent, float3 point, float along)> _swept = new List<(Entity agent, float3 point, float along)>();

        private readonly List<Material> _ownMaterials = new List<Material>();
        private Mesh _arcMesh;
        private MeshRenderer _arc;
        private MaterialPropertyBlock _arcBlock;
        private Transform _hand;
        private Camera _camera;
        private bool _walled;
        private Rect _street; // Por donde se anda, de fachada a fachada.
        private WeaponSounds _sounds;
        private Action<Transform> _caught;
        private Action _arriving;
        private Transform _model;
        private Transform _spinner;
        private float _angle; // Lo girado sobre su eje.
        private Quaternion _released = Quaternion.identity; // Cómo iba en las manos, respecto a ir tumbada.
        private float _handSize; // Junto a la cámara: el tamaño con el que se ve en las manos.
        private float _scale; // Tamaño en vuelo, con los niveles comprados al lanzarla.
        private float _radius; // Lo que barre la hoja al girar, a tamaño de vuelo.

        // Bucle.
        private Vector3 _origin;
        private Vector3 _forward;
        private Vector3 _side;
        private float _reach;
        private float _width;
        private float _loop; // 0 = en las manos, 0,5 = lo más lejos, 1 = de vuelta.
        private float _curveSide;

        // Vuelo libre (al llamarla).
        private bool _free;
        private Vector3 _velocity;

        private float _age;
        private int _cuts;
        private float _hitStop;
        private float _nextCutSound;
        private static readonly Color BladeEdge = new Color(0.5f, 0.2f, 1f); // El morado del filo de la estela.

        private float _sinceWhoosh; // Grados girados desde el último silbido.
        private AudioSource _voice; // Va pegada a la guadaña: el giro se oye donde está.
        private AudioLowPassFilter _muffle;
        private float _approach; // Lo deprisa que viene hacia ti (m/s, suavizado; negativo si se aleja).

        /// <summary>Ya llega: las manos están subiendo a por ella.</summary>
        internal bool Arriving { get; private set; }

        /// <param name="model">La copia de la guadaña tal como se ve en las manos (ver <see cref="WeaponView.CloneScythe"/>), en espacio del soporte.</param>
        /// <param name="position">De dónde sale su centro.</param>
        /// <param name="caught">Cuando llega a las manos, con la guadaña como venía, o cuando desaparece sin llegar (null).</param>
        /// <param name="arriving">Un poco antes de llegar.</param>
        public static ScytheBoomerangFlight Launch(GameObject model, Vector3 tip, Vector3 heel, Bounds bounds,
            Vector3 position, Vector3 velocity, Transform hand, WeaponSounds sounds, float curveSide, float reach, Action<Transform> caught, Action arriving = null)
        {
            var root = new GameObject("Guadaña búmeran");
            root.transform.position = position;
            var flight = root.AddComponent<ScytheBoomerangFlight>();
            flight._hand = hand;
            flight._camera = hand.GetComponent<Camera>();
            flight._walled = CrowdCommands.TryGetWalkableBounds(out flight._street) && flight._street.Contains(new Vector2(position.x, position.z));
            flight._sounds = sounds;
            flight._caught = caught;
            flight._arriving = arriving;
            flight._curveSide = Mathf.Sign(curveSide == 0f ? 1f : curveSide);
            flight._origin = position;
            flight._velocity = velocity;
            flight._forward = velocity.sqrMagnitude > 1e-6f ? velocity.normalized : hand.forward;
            Vector3 right = Vector3.Cross(Vector3.up, flight._forward);
            if (right.sqrMagnitude < 1e-4f)
            {
                right = hand.right; // Lanzada en vertical: la curva va hacia el lado de la cámara.
            }

            // Lado positivo = curva a la izquierda, como un búmeran lanzado con la derecha.
            flight._side = -right.normalized * flight._curveSide;
            flight._reach = Mathf.Min(reach, Mathf.Max(flight.DistanceToWall(position, flight._forward) - WallMargin, MinReach));
            flight._width = Mathf.Min(flight._reach * ScytheBoomerang.Curve, 9f);
            flight._scale = ScytheBoomerang.CurrentScale;
            flight.Build(model, tip, heel, bounds);
            flight.AddVoice();
            return flight;
        }

        private void AddVoice()
        {
            _voice = gameObject.AddComponent<AudioSource>();
            _voice.playOnAwake = false;
            _voice.spatialBlend = 1f;
            _voice.spread = 50f; // Al pasar junto a la cabeza no salta de un oído a otro.
            _voice.dopplerLevel = 0f; // Lo lleva Hum, sin tirones al cortar.
            _voice.rolloffMode = AudioRolloffMode.Logarithmic;
            _voice.minDistance = 3.5f;
            _voice.maxDistance = 80f;
            _voice.priority = 24;
            _muffle = gameObject.AddComponent<AudioLowPassFilter>();
            Hum(0f);
        }

        /// <summary>El giro acompaña a la guadaña: al alejarse se apaga, se ensordece y baja de tono; al volver, crece, se aclara y sube.</summary>
        private void Hum(float dt)
        {
            if (_voice == null)
            {
                return;
            }

            Vector3 toHand = _hand.position - transform.position;
            float distance = toHand.magnitude;
            float approach = distance > 0.5f ? Vector3.Dot(_velocity, toHand / distance) : 0f;
            _approach = dt > 0f ? Mathf.Lerp(_approach, approach, 1f - Mathf.Exp(-10f * dt)) : approach;
            _voice.pitch = Mathf.Clamp(1f + _approach / 130f, 0.75f, 1.35f);
            _muffle.cutoffFrequency = Mathf.Lerp(16000f, 2200f, Mathf.Sqrt(Mathf.InverseLerp(3f, 30f, distance)));
        }

        public void Recall()
        {
            if (!_free)
            {
                GoFree(_velocity);
            }
        }

        private void GoFree(Vector3 velocity)
        {
            _free = true;
            _velocity = velocity.sqrMagnitude > 1f ? velocity : _forward * ScytheBoomerang.Speed;
        }

        private void OnDestroy() => Finish(null); // Si desaparece de otra forma, el arma no se queda sin guadaña.

        private void Finish(Transform flown)
        {
            foreach (Material material in _ownMaterials)
            {
                Destroy(material);
            }

            if (_arcMesh != null)
            {
                Destroy(_arcMesh);
            }

            Action<Transform> caught = _caught;
            _caught = null;
            caught?.Invoke(flown);
        }

        // ------------------------------------------------------------ Aspecto

        /// <summary>
        /// Raíz (vuelo) → giro (sobre su eje Y) → la guadaña tumbada: el mástil (Y del soporte) pasa a estar en
        /// horizontal y gira alrededor del centro de la pieza, como una hélice. Empieza justo como se ve en las manos.
        /// </summary>
        private void Build(GameObject model, Vector3 tip, Vector3 heel, Bounds bounds)
        {
            _spinner = new GameObject("Giro").transform;
            _spinner.SetParent(transform, false);
            _model = model.transform;
            _handSize = _model.lossyScale.x;

            Quaternion lay = Quaternion.Euler(90f, 0f, 0f);
            Quaternion inHand = _model.rotation * Quaternion.Inverse(lay);
            _model.SetParent(_spinner, false);
            _model.localScale = Vector3.one;
            _model.localRotation = lay;
            _model.localPosition = -(lay * bounds.center);

            Lay();
            Vector3 shaft = Quaternion.Inverse(transform.rotation) * inHand * Vector3.forward;
            _angle = Mathf.Atan2(shaft.x, shaft.z) * Mathf.Rad2Deg;
            _released = inHand * Quaternion.Inverse(transform.rotation * Quaternion.Euler(0f, _angle, 0f));
            Spin(0f);

            Vector3 extents = bounds.extents;
            _radius = Mathf.Sqrt(extents.x * extents.x + extents.y * extents.y) * _scale;

            AddArc(lay * (tip - bounds.center));
            WeaponEffects effects = Arsenal.Instance != null ? Arsenal.Instance.Effects : null;
            if (effects == null || effects.InkTrailMaterial == null)
            {
                return;
            }

            // Al girar dibujan un remolino de filos: la punta de la hoja, tinta negra con el filo morado; el talón, violeta;
            // y el regatón del mástil, una fina de tinta.
            TrailRenderer blade = AddTrail(Marker(model.transform, tip), effects.InkTrailMaterial, 0.14f, 0.13f, InkFx.Ink, InkFx.Ink, 0.95f);
            var edge = new MaterialPropertyBlock();
            edge.SetColor("_EdgeColor", BladeEdge);
            edge.SetFloat("_EdgeGlow", 1.3f); // Con el brillo del material (2,2) el filo se quema a blanco.
            edge.SetFloat("_EdgeWidth", 0.45f);
            blade.SetPropertyBlock(edge);
            AddTrail(Marker(model.transform, heel), effects.InkTrailMaterial, 0.1f, 0.06f, InkFx.ShadowViolet * 1.5f, InkFx.Hex(0x2A2236), 0.8f);
            AddTrail(Marker(model.transform, new Vector3(0f, bounds.min.y, 0f)), effects.InkTrailMaterial, 0.1f, 0.05f, InkFx.Ink, InkFx.Hex(0x2A2236), 0.7f);
        }

        /// <summary>El arco de luz tras la punta de la hoja: la gente que tiene delante lo tapa, como a ella.</summary>
        private void AddArc(Vector3 tip)
        {
            Shader shader = Resources.Load<Shader>("Arsenal/Shaders/WeaponXray");
            if (shader == null)
            {
                return;
            }

            const int Steps = 40;
            float radius = new Vector2(tip.x, tip.z).magnitude;
            float start = Mathf.Atan2(tip.x, tip.z);
            var vertices = new Vector3[(Steps + 1) * 2];
            var colors = new Color[vertices.Length];
            var triangles = new int[Steps * 6];
            for (int i = 0; i <= Steps; i++)
            {
                // Queda por detrás de la punta (gira siempre hacia el mismo lado, ver Spin) y se afila y se apaga hacia la cola.
                float k = (float)i / Steps;
                float angle = start + ArcSweep * Mathf.Deg2Rad * k;
                var around = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                vertices[i * 2] = around * radius;
                vertices[i * 2 + 1] = around * (radius * (1f - ArcWidth * (1f - k)));
                colors[i * 2] = colors[i * 2 + 1] = new Color(1f, 1f, 1f, 1f - k);
                if (i < Steps)
                {
                    int v = i * 2, t = i * 6;
                    triangles[t] = v;
                    triangles[t + 1] = v + 1;
                    triangles[t + 2] = v + 2;
                    triangles[t + 3] = v + 2;
                    triangles[t + 4] = v + 1;
                    triangles[t + 5] = v + 3;
                }
            }

            _arcMesh = new Mesh { name = "Arco de la guadaña", vertices = vertices, colors = colors, triangles = triangles };
            _arcMesh.RecalculateBounds();
            var material = new Material(shader) { name = "Arco de la guadaña", renderQueue = 3100 };
            material.SetFloat("_VertexFade", 1f);
            _ownMaterials.Add(material);
            var arc = new GameObject("Arco");
            arc.transform.SetParent(_spinner, false);
            arc.AddComponent<MeshFilter>().sharedMesh = _arcMesh;
            _arc = arc.AddComponent<MeshRenderer>();
            _arc.sharedMaterial = material;
            _arc.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _arc.receiveShadows = false;
            _arcBlock = new MaterialPropertyBlock();
        }

        private static GameObject Marker(Transform parent, Vector3 localPosition)
        {
            var marker = new GameObject("Estela");
            marker.transform.SetParent(parent, false);
            marker.transform.localPosition = localPosition;
            return marker;
        }

        private static TrailRenderer AddTrail(GameObject owner, Material material, float time, float width, Color head, Color tail, float alpha)
        {
            var trail = owner.AddComponent<TrailRenderer>();
            trail.sharedMaterial = material;
            trail.time = time;
            trail.minVertexDistance = 0.04f;
            trail.widthMultiplier = width;
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.05f));
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(head, 0f), new GradientColorKey(tail, 1f) },
                new[] { new GradientAlphaKey(alpha, 0f), new GradientAlphaKey(0f, 1f) });
            trail.colorGradient = gradient;
            return trail;
        }

        // ------------------------------------------------------------ Vuelo

        private void Update()
        {
            float realDt = Time.deltaTime;
            if (realDt <= 0f)
            {
                return;
            }

            if (_hand == null)
            {
                Destroy(gameObject);
                return;
            }

            _age += realDt;

            // Parón al cortar: la hoja se clava un instante en la carne y sigue. El giro no se para.
            float dt = realDt;
            if (_hitStop > 0f)
            {
                _hitStop -= realDt;
                dt *= 0.15f;
            }

            Vector3 handPoint = HandPoint();
            Vector3 from = transform.position;
            Vector3 to;
            if (!Arriving && ArrivesSoon(handPoint))
            {
                Arriving = true;
                _arriving?.Invoke();
            }

            if (!_free)
            {
                KeepInView(from, realDt);
                _loop += LoopRate(_loop) * dt;
                to = StayInStreet(LoopPoint(Mathf.Min(_loop, 1f), handPoint));
                if (_loop >= 1f || (_loop > 0.6f && (to - handPoint).sqrMagnitude < CatchDistance * CatchDistance))
                {
                    Catch(from);
                    return;
                }

                if (_age > MaxTime)
                {
                    GoFree((to - from) / dt);
                }
            }
            else
            {
                Vector3 toHand = handPoint - from;
                // Con margen de un paso: a toda velocidad podría pasarse de largo y quedarse dando vueltas.
                // Y solo si ya viene: llamada nada más soltarla (Q dos veces seguidas) aún está junto a las manos, pero yéndose.
                bool coming = Arriving || Vector3.Dot(_velocity, toHand) > 0f;
                if ((coming && toHand.magnitude < Mathf.Max(CatchDistance, _velocity.magnitude * dt * 1.5f)) || _age > MaxTime * 2f)
                {
                    Catch(from);
                    return;
                }

                // Gira hacia las manos en vez de dar media vuelta en seco: hace una curva, y acelera al volver.
                float speed = ScytheBoomerang.Speed * 1.25f;
                _velocity = Vector3.RotateTowards(_velocity, toHand.normalized * speed, 8f * dt, speed * dt * 4f);
                to = from + _velocity * dt;
            }

            Vector3 step = to - from;
            float length = step.magnitude;
            if (length < 1e-5f)
            {
                Spin(realDt);
                return;
            }

            Vector3 direction = step / length;
            if (!_free)
            {
                _velocity = step / dt;
            }

            Cut(from, to, direction, Physics.DefaultRaycastLayers & ~(1 << CrowdRagdoll.BodyLayer));
            transform.position = to;

            Spin(realDt);
        }

        /// <summary>
        /// Que no se la pierda de vista: si se sale hacia el borde de la pantalla (el jugador mira a otro lado), el bucle
        /// entero gira alrededor de él hasta volver a meterla.
        /// </summary>
        private void KeepInView(Vector3 at, float dt)
        {
            Vector3 eye = _hand.position;
            Vector3 offset = at - eye;
            offset.y = 0f;
            Vector3 view = _hand.forward;
            view.y = 0f;
            float distance = offset.magnitude;
            if (distance < 1.5f || view.sqrMagnitude < 0.01f)
            {
                return; // Ya en las manos, o mirando justo arriba o abajo: no hay lado hacia el que girar.
            }

            float half = _camera != null
                ? Mathf.Atan(Mathf.Tan(_camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * _camera.aspect) * Mathf.Rad2Deg
                : 40f;
            float limit = half * ViewShare;
            float angle = Vector3.SignedAngle(view, offset, Vector3.up);
            float excess = angle - Mathf.Clamp(angle, -limit, limit);
            float most = SteerSpeed / distance * Mathf.Rad2Deg * dt;
            Quaternion turn = Quaternion.AngleAxis(Mathf.Clamp(-excess * (1f - Mathf.Exp(-SteerSharpness * dt)), -most, most), Vector3.up);
            _forward = turn * _forward;
            _side = turn * _side;
            _origin = eye + turn * (_origin - eye);

            float lost = Mathf.InverseLerp(0f, half - limit, Mathf.Abs(excess));
            if (lost > 0f && _reach > TightReach)
            {
                float before = _reach;
                _reach = Mathf.MoveTowards(_reach, TightReach, TightenSpeed * lost * dt);
                _width *= _reach / before;
            }
        }

        /// <summary>Entre las fachadas y sin clavarse en el suelo: los edificios no chocan, así que se metería dentro y no se vería.</summary>
        private Vector3 StayInStreet(Vector3 point)
        {
            if (_walled)
            {
                point.x = Mathf.Clamp(point.x, _street.xMin + WallMargin, _street.xMax - WallMargin);
                point.z = Mathf.Clamp(point.z, _street.yMin + WallMargin, _street.yMax - WallMargin);
            }

            Arsenal arsenal = Arsenal.Instance;
            if (arsenal != null && arsenal.Player != null)
            {
                point.y = Mathf.Max(point.y, arsenal.Player.transform.position.y + GroundMargin);
            }

            return point;
        }

        /// <summary>Lo que hay en línea recta hasta el borde de la calle (m).</summary>
        private float DistanceToWall(Vector3 from, Vector3 direction)
        {
            if (!_walled)
            {
                return float.MaxValue;
            }

            float x = Mathf.Abs(direction.x) < 1e-4f ? float.MaxValue : ((direction.x > 0f ? _street.xMax : _street.xMin) - from.x) / direction.x;
            float z = Mathf.Abs(direction.z) < 1e-4f ? float.MaxValue : ((direction.z > 0f ? _street.yMax : _street.yMin) - from.z) / direction.z;
            return Mathf.Min(x, z);
        }

        private void Catch(Vector3 at)
        {
            InkFx.Instance?.Splash(at, Vector3.up, 6, new Vector2(1f, 2f), new Vector2(0.02f, 0.04f), InkFx.ShadowViolet, 0.9f);
            Finish(_model); // Vuelve a las manos ya en este fotograma.
            Destroy(gameObject);
        }

        /// <summary>Si nada la para, llega a las manos en menos de <see cref="ReachTime"/>.</summary>
        private bool ArrivesSoon(Vector3 handPoint)
        {
            if (_free)
            {
                Vector3 toHand = handPoint - transform.position;
                return Vector3.Angle(_velocity, toHand) < 40f && toHand.magnitude < CatchDistance + _velocity.magnitude * ReachTime;
            }

            const float step = ReachTime / 10f;
            float loop = _loop;
            for (int i = 0; i < 10; i++)
            {
                loop += LoopRate(loop) * step;
                if (loop >= 1f || (loop > 0.6f && (LoopPoint(loop, handPoint) - handPoint).sqrMagnitude < CatchDistance * CatchDistance))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Tumba el plano del giro: hacia donde vuela, inclinado hacia dentro de la curva como un búmeran de verdad.</summary>
        private void Lay()
        {
            Vector3 heading = _velocity.sqrMagnitude > 1e-4f ? _velocity.normalized : _forward;
            Vector3 flat = Vector3.ProjectOnPlane(heading, Vector3.up);
            if (flat.sqrMagnitude > 1e-4f)
            {
                float bank = _free ? 12f : TurnBank * Mathf.Sin(Mathf.Clamp01(_loop) * Mathf.PI);
                transform.rotation = Quaternion.LookRotation(flat) * Quaternion.Euler(-6f, 0f, bank * _curveSide);
            }
        }

        /// <summary>Gira como una hélice, hacia donde iba el tajo: con la punta de la hoja por delante.</summary>
        private void Spin(float dt)
        {
            Lay();
            // Más vueltas cuanto más rápido: a la vuelta, cuando acelera, zumba.
            Hum(dt);
            float turned = Mathf.Lerp(900f, 1700f, Mathf.InverseLerp(10f, 45f, _velocity.magnitude)) * dt;
            _angle -= turned;
            _sinceWhoosh += turned;
            if (_sinceWhoosh >= 360f)
            {
                // Un silbido por vuelta: va con la hoja, y se acelera con ella.
                _sinceWhoosh %= 360f;
                if (_voice != null && _sounds != null)
                {
                    _voice.PlayOneShot(_sounds.ScytheSpin(), UnityEngine.Random.Range(0.62f, 0.85f));
                }
            }

            Quaternion inHand = Quaternion.Slerp(_released, Quaternion.identity, Mathf.SmoothStep(0f, 1f, _age / LayTime));
            _spinner.rotation = inHand * transform.rotation * Quaternion.Euler(0f, _angle, 0f);

            // Cerca de la cámara, del tamaño con el que se ve en las manos; lejos, más grande y amenazante.
            float distance = Vector3.Distance(transform.position, _hand.position);
            float near = Mathf.InverseLerp(0.7f, 4f, distance);
            transform.localScale = Vector3.one * Mathf.Lerp(_handSize, _scale, Mathf.SmoothStep(0f, 1f, near));

            // De lejos se la vería de canto y pequeña: enseña la cara al jugador y crece. Solo se ve así, corta igual.
            float far = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(FarFrom, FarTo, distance));
            Vector3 toEye = Vector3.ProjectOnPlane(_hand.position - transform.position, Vector3.up);
            if (toEye.sqrMagnitude > 1e-4f)
            {
                transform.rotation = Quaternion.AngleAxis(FarTilt * far, Vector3.Cross(Vector3.up, toEye.normalized)) * transform.rotation;
            }

            float wanted = distance * Mathf.Tan(MinViewRadius * Mathf.Deg2Rad) / Mathf.Max(_radius, 0.01f);
            _spinner.localScale = Vector3.one * Mathf.Lerp(1f, Mathf.Clamp(wanted, 1f, FarScale), far);
            if (_arc != null)
            {
                Color color = ArcColor;
                color.a *= near; // En las manos no hace falta y tapa.
                _arcBlock.SetColor("_BaseColor", color);
                _arc.SetPropertyBlock(_arcBlock);
            }
        }

        private Vector3 HandPoint() => _hand.position + _hand.forward * 0.6f - _hand.up * 0.2f + _hand.right * 0.1f;

        /// <summary>
        /// El bucle del búmeran, de s = 0 (sale) a s = 1 (vuelve). La ida va casi por la línea de mira; a lo lejos
        /// se frena y gira hacia <see cref="_side"/>, y vuelve por un carril desplazado. El final se va moviendo
        /// hacia las manos, estén donde estén.
        /// </summary>
        private Vector3 LoopPoint(float s, Vector3 handPoint)
        {
            float sin = Mathf.Sin(Mathf.PI * s);
            Vector3 point = _origin + _forward * (_reach * sin) + _side * (2f * _width * s * sin);
            float home = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 1f, s));
            return point + (handPoint - _origin) * home;
        }

        /// <summary>ds/dt: rápido al salir, frenado en lo más lejos (donde gira) y más rápido aún al volver.</summary>
        private float LoopRate(float s)
        {
            float c = Mathf.Cos(Mathf.PI * s);
            float df = _reach * Mathf.PI * c;
            float dl = 2f * _width * (Mathf.Sin(Mathf.PI * s) + Mathf.PI * s * c);
            float pathSpeed = Mathf.Max(Mathf.Sqrt(df * df + dl * dl), 0.5f);
            float wanted = ScytheBoomerang.Speed * (s < 0.5f ? Mathf.Lerp(0.5f, 1f, Mathf.Abs(c)) : Mathf.Lerp(0.6f, 1.25f, Mathf.Abs(c)));
            return wanted / pathSpeed;
        }

        // ------------------------------------------------------------ Cortes

        /// <summary>
        /// Corta a todos los vivos que cruza en este paso el disco que barre la hoja al girar, contando lo que sube y
        /// baja su borde al ir inclinada en la curva. Sin tope si <see cref="ScytheBoomerang.Pierce"/> es 0.
        /// </summary>
        private void Cut(Vector3 from, Vector3 to, Vector3 direction, int solid)
        {
            int limit = ScytheBoomerang.Pierce;
            if (limit > 0 && _cuts >= limit)
            {
                return;
            }

            // El radio que se ve ahora: junto a la cámara la guadaña aún va pequeña (ver Spin).
            float radius = _radius * transform.localScale.x / _scale;
            float bank = _free ? 12f : TurnBank * Mathf.Sin(Mathf.Clamp01(_loop) * Mathf.PI);
            float halfHeight = radius * Mathf.Sin(Mathf.Abs(bank) * Mathf.Deg2Rad) + 0.15f;
            CrowdCommands.CollectAgentsInSweep(from, to, radius, halfHeight, _swept);

            Vector3 across = Vector3.Cross(Vector3.up, direction);
            across = across.sqrMagnitude > 1e-4f ? across.normalized : Vector3.right;
            Vector3 flat = new Vector3(direction.x, 0f, direction.z);
            flat = flat.sqrMagnitude > 1e-4f ? flat.normalized : direction;
            for (int i = 0; i < _swept.Count && (limit <= 0 || _cuts < limit); i++)
            {
                (Entity agent, float3 hitPoint, float along) = _swept[i];
                Vector3 point = hitPoint;
                Vector3 blade = Vector3.Lerp(from, to, along);
                if (Physics.Linecast(blade, point, solid, QueryTriggerInteraction.Ignore))
                {
                    continue; // Al otro lado de una pared o una farola: el borde del disco no la atraviesa.
                }

                // Un tajo, no un empujón: cae casi en el sitio, con una pizca hacia donde va la hoja (como la guadaña, ~1,4 m/s).
                Vector3 fling = flat * 1.1f + across * UnityEngine.Random.Range(-0.4f, 0.4f) + Vector3.up * 0.6f;
                if (CrowdCommands.KillWithSever(agent, point, fling))
                {
                    _cuts++;
                    TotalCuts++;
                    Arsenal.Instance?.View?.Scythe?.Stain(); // Se mancha volando, y así vuelve a la mano.
                    _hitStop = Mathf.Max(_hitStop, 0.03f);
                    // Chispas violetas del filo.
                    InkFx.Instance?.Splash(point, -direction, 6, new Vector2(2f, 4f), new Vector2(0.015f, 0.03f), InkFx.ShadowViolet * 1.8f, 0.6f);

                    if (Time.time >= _nextCutSound && _voice != null && _sounds != null)
                    {
                        _voice.PlayOneShot(_sounds.ScytheCut(), UnityEngine.Random.Range(0.8f, 1f));
                        _nextCutSound = Time.time + 0.07f;
                    }

                    ShakeNear(point, 0.05f);
                }
            }
        }

        private static void ShakeNear(Vector3 point, float amount)
        {
            Arsenal arsenal = Arsenal.Instance;
            if (arsenal == null || arsenal.Player == null)
            {
                return;
            }

            float distance = Vector3.Distance(point, arsenal.Player.transform.position);
            arsenal.Player.AddShake(amount * Mathf.Clamp01(1.3f - distance / 25f));
        }
    }
}
