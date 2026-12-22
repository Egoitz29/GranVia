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
    /// girando en plano como un búmeran, recta hacia donde apuntas; a lo lejos se frena, gira y vuelve a las manos
    /// por otro carril haciendo un bucle, así que barre dos pasillos de gente por lanzamiento. A quien cruza le corta lo
    /// que haya a la altura de la hoja (apuntando al cuello, cabezas; a las rodillas, piernas; al tronco, partido en dos)
    /// y los cuerpos caídos que toca salen despedidos. Si choca con una pared rebota y vuelve buscando las manos.
    /// Clic: tajo y lanzamiento con curva a la izquierda. Clic derecho: con curva a la derecha. Clic con la guadaña
    /// fuera: que vuelva ya.
    /// </summary>
    public sealed class ScytheBoomerang : LabWeapon
    {
        internal static float Speed = 28f;
        internal static int Bounces = 3;
        internal static float Range = 32f;
        internal static float Curve = 0.32f;
        internal static int Pierce = 0; // 0 = sin tope: corta a todos los que toca.
        internal static float FlightScale = 1.6f;
        internal static float SwingTime = 0.3f;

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

        /// <summary>La guadaña en las manos mientras no vuela; volando, las manos vacías.</summary>
        public override WeaponId Shows => _flight == null ? WeaponId.Scythe : WeaponId.None;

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

            _windingUntil = Time.time + SwingTime + 0.1f;
            Arsenal.Sounds.SwingBlade();
            Arsenal.View.Swing(SwingTime, curveSide * 0.5f, () => Release(curveSide));
        }

        /// <summary>A mitad del tajo: la guadaña sale de las manos.</summary>
        private void Release(float curveSide)
        {
            _windingUntil = 0f;
            if (Arsenal == null || !IsHeld())
            {
                return; // Se ha cambiado de arma durante el tajo.
            }

            // Sale de delante de las manos, por donde pasa la hoja en el tajo.
            Vector3 start = Eye.TransformPoint(new Vector3(0.15f, -0.12f, 0.8f));
            if (Physics.Linecast(Eye.position, start, out RaycastHit wall, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                start = wall.point + wall.normal * 0.1f;
            }

            // Hacia el punto de mira: así corta a la altura que se apunta.
            Vector3 target = AimPoint(Range, out RaycastHit hit) ? hit.point : Eye.position + Eye.forward * Range;
            if (PickAgent(Range, out _, out Vector3 chest, 2f))
            {
                // Apuntando a alguien, a la altura exacta del punto de mira sobre él.
                float along = Vector3.Dot(chest - Eye.position, Eye.forward);
                target = Eye.position + Eye.forward * Mathf.Max(along, 1f);
            }

            GameObject model = Arsenal.View.CloneScythe(out Vector3 tip, out Vector3 heel, out Bounds bounds);
            Vector3 direction = (target - start).normalized;
            _flight = ScytheBoomerangFlight.Launch(model, tip, heel, bounds, start, direction * Speed, Eye, Arsenal.Sounds, curveSide, Range, Caught);
            Arsenal.View.ShowNow(WeaponId.None); // Las manos se quedan vacías en el acto.
            Arsenal.Sounds.SwingBlade();
            Recoil(0.35f, 0.6f);
            Shake(0.06f);
        }

        private void Caught()
        {
            _flight = null;
            if (Arsenal == null || Arsenal.Player == null)
            {
                return; // Se está cerrando la escena.
            }

            if (IsHeld())
            {
                Arsenal.View.ShowNow(WeaponId.Scythe); // De vuelta en las manos, sin sacarla otra vez.
            }

            Recoil(0.45f, 0.4f);
            Shake(0.08f);
            Arsenal.Sounds.BoltHome(); // Un clac seco al cogerla.
        }

        /// <summary>La guadaña que se lleva en la mano está volando (las manos se ven vacías).</summary>
        internal static bool InFlight => _instance != null && _instance._flight != null && _instance._fromScythe;

        /// <summary>
        /// La habilidad de la guadaña (comprada en el árbol): con la guadaña en la mano, Q la lanza con curva a la izquierda
        /// y, con ella fuera, Q o clic la hacen volver. Lo llama <see cref="Arsenal"/> cada frame con la guadaña en la mano.
        /// </summary>
        internal static void DriveFromScythe(bool canAct)
        {
            ScytheBoomerang weapon = _instance;
            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (weapon == null || keyboard == null)
            {
                return;
            }

            bool throwKey = keyboard.qKey.wasPressedThisFrame;
            if (weapon._flight != null)
            {
                if (throwKey || (mouse != null && mouse.leftButton.wasPressedThisFrame))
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
            SwingTime = Slider("Duración del tajo (s)", SwingTime, 0.15f, 0.6f);
            Bounces = Mathf.RoundToInt(Slider("Rebotes", Bounces, 0f, 10f));
            Pierce = Mathf.RoundToInt(Slider("Cortes por lanzamiento (0 = sin tope)", Pierce, 0f, 80f));
        }
    }

    /// <summary>
    /// La guadaña en el aire. Mientras no choque sigue un bucle de búmeran fijo (ver <see cref="LoopPoint"/>) que acaba
    /// en las manos aunque el jugador se haya movido; si choca o se la llama, vuela libre buscando las manos.
    /// </summary>
    internal sealed class ScytheBoomerangFlight : MonoBehaviour
    {
        private const float MaxTime = 8f;
        private const float CatchDistance = 0.9f;
        private const float NearScale = 0.7f; // Junto a la cámara: el tamaño con el que se ve en las manos.

        /// <summary>Cortes de todas las guadañas lanzadas desde que empezó la partida (para las capturas de prueba).</summary>
        internal static int TotalCuts;

        private readonly HashSet<CrowdRagdoll> _hitBodies = new HashSet<CrowdRagdoll>();
        private readonly Collider[] _overlap = new Collider[16];
        private readonly List<(Entity agent, float3 point, float along)> _swept = new List<(Entity agent, float3 point, float along)>();

        private Transform _hand;
        private WeaponSounds _sounds;
        private Action _caught;
        private Transform _spinner;
        private float _radius; // Lo que barre la hoja al girar, a tamaño de vuelo.

        // Bucle.
        private Vector3 _origin;
        private Vector3 _forward;
        private Vector3 _side;
        private float _reach;
        private float _width;
        private float _loop; // 0 = en las manos, 0,5 = lo más lejos, 1 = de vuelta.
        private float _curveSide;

        // Vuelo libre (tras chocar o al llamarla).
        private bool _free;
        private Vector3 _velocity;
        private int _bounces;

        private float _age;
        private int _cuts;
        private float _hitStop;
        private float _nextCutSound;
        private float _nextWhoosh;

        /// <param name="model">La copia de la guadaña (ver <see cref="WeaponView.CloneScythe"/>), en espacio del soporte.</param>
        public static ScytheBoomerangFlight Launch(GameObject model, Vector3 tip, Vector3 heel, Bounds bounds,
            Vector3 position, Vector3 velocity, Transform hand, WeaponSounds sounds, float curveSide, float reach, Action caught)
        {
            var root = new GameObject("Guadaña búmeran");
            root.transform.position = position;
            root.transform.localScale = Vector3.one * NearScale;
            var flight = root.AddComponent<ScytheBoomerangFlight>();
            flight._hand = hand;
            flight._sounds = sounds;
            flight._caught = caught;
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
            flight._reach = reach;
            flight._width = Mathf.Min(reach * ScytheBoomerang.Curve, 9f);
            flight.Build(model, tip, heel, bounds);
            return flight;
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

        private void OnDestroy()
        {
            Action caught = _caught;
            _caught = null;
            caught?.Invoke(); // También si se destruye por tiempo: el arma no se queda sin guadaña.
        }

        // ------------------------------------------------------------ Aspecto

        /// <summary>
        /// Raíz (vuelo) → giro (sobre su eje Y) → la guadaña tumbada: el mástil (Y del soporte) pasa a estar en
        /// horizontal y gira alrededor del centro de la pieza, como una hélice.
        /// </summary>
        private void Build(GameObject model, Vector3 tip, Vector3 heel, Bounds bounds)
        {
            _spinner = new GameObject("Giro").transform;
            _spinner.SetParent(transform, false);

            Quaternion lay = Quaternion.Euler(90f, 0f, 0f);
            Vector3 center = new Vector3(bounds.center.x, bounds.center.y, 0f);
            model.transform.SetParent(_spinner, false);
            model.transform.localRotation = lay;
            model.transform.localPosition = -(lay * center);

            Vector3 extents = bounds.extents;
            _radius = Mathf.Sqrt(extents.x * extents.x + extents.y * extents.y) * ScytheBoomerang.FlightScale;

            WeaponEffects effects = Arsenal.Instance != null ? Arsenal.Instance.Effects : null;
            if (effects == null || effects.InkTrailMaterial == null)
            {
                return;
            }

            // La punta y el talón de la hoja dejan estelas violetas que, al girar, dibujan un remolino de filos;
            // el regatón del mástil, una fina de tinta.
            AddTrail(Marker(model.transform, tip), effects.InkTrailMaterial, 0.14f, 0.09f, InkFx.ShadowViolet * 2.2f, InkFx.ShadowViolet, 0.95f);
            AddTrail(Marker(model.transform, heel), effects.InkTrailMaterial, 0.1f, 0.06f, InkFx.ShadowViolet * 1.5f, InkFx.Hex(0x2A2236), 0.8f);
            AddTrail(Marker(model.transform, new Vector3(0f, bounds.min.y, 0f)), effects.InkTrailMaterial, 0.1f, 0.05f, InkFx.Ink, InkFx.Hex(0x2A2236), 0.7f);

            // Y una estela gorda de tinta por donde pasa el centro.
            AddTrail(gameObject, effects.InkTrailMaterial, 0.18f, 0.7f, InkFx.Ink, InkFx.Hex(0x2A2236), 0.6f);
        }

        private static GameObject Marker(Transform parent, Vector3 localPosition)
        {
            var marker = new GameObject("Estela");
            marker.transform.SetParent(parent, false);
            marker.transform.localPosition = localPosition;
            return marker;
        }

        private static void AddTrail(GameObject owner, Material material, float time, float width, Color head, Color tail, float alpha)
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

            if (!_free)
            {
                _loop += LoopRate(_loop) * dt;
                to = LoopPoint(Mathf.Min(_loop, 1f), handPoint);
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
                if (toHand.magnitude < Mathf.Max(CatchDistance, _velocity.magnitude * dt * 1.5f) || _age > MaxTime * 2f)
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

            int solid = Physics.DefaultRaycastLayers & ~(1 << CrowdRagdoll.BodyLayer);
            bool checkWalls = !_free || _bounces <= ScytheBoomerang.Bounces;
            RaycastHit hit = default;
            bool blocked = checkWalls && Physics.SphereCast(from, 0.1f, direction, out hit, length, solid, QueryTriggerInteraction.Ignore);

            // Corta solo hasta donde llega de verdad: si choca, hasta la pared.
            Cut(from, blocked ? from + direction * hit.distance : to, direction, solid);
            CutBodies(from, direction);

            if (blocked)
            {
                Ricochet(hit);
            }
            else
            {
                transform.position = to;
            }

            if (Time.time >= _nextWhoosh)
            {
                _sounds?.SwingBlade(); // El zumbido del giro: más seguido cuanto más rápido va.
                _nextWhoosh = Time.time + Mathf.Lerp(0.5f, 0.22f, Mathf.InverseLerp(10f, 45f, _velocity.magnitude));
            }

            Spin(realDt);
        }

        /// <summary>Choca con algo sólido: chispas, rebote y a buscar las manos.</summary>
        private void Ricochet(RaycastHit hit)
        {
            _bounces++;
            Vector3 reflected = Vector3.Reflect(_velocity, hit.normal);
            if (hit.normal.y > 0.6f)
            {
                reflected.y = Mathf.Min(reflected.y, Mathf.Abs(_velocity.y) * 0.4f); // Del suelo sale rasante, no al cielo.
            }

            GoFree(reflected);
            _velocity = reflected;
            transform.position = hit.point + hit.normal * 0.15f;
            _hitStop = 0.05f;

            if (InkFx.Instance != null)
            {
                // Chispas del filo contra la piedra, y una marca de tinta.
                InkFx.Instance.Splash(hit.point, hit.normal, 16, new Vector2(3f, 7f), new Vector2(0.015f, 0.035f), InkFx.ShadowViolet * 1.8f, 0.9f);
                InkFx.Instance.Splash(hit.point, hit.normal, 6, new Vector2(1f, 2.5f), new Vector2(0.03f, 0.06f), InkFx.Ink, 0.6f);
                InkFx.Instance.Smoke(hit.point, 2, 0.15f, new Vector2(0.2f, 0.35f), new Vector2(0.4f, 0.7f), hit.normal * 0.5f, InkFx.Hex(0x6A5A86));
            }

            _sounds?.Bounce(1f);
            ShakeNear(hit.point, 0.08f);
        }

        private void Catch(Vector3 at)
        {
            InkFx.Instance?.Splash(at, Vector3.up, 6, new Vector2(1f, 2f), new Vector2(0.02f, 0.04f), InkFx.ShadowViolet, 0.9f);
            Destroy(gameObject); // OnDestroy avisa al arma: vuelve a las manos.
        }

        /// <summary>Plana, inclinada hacia dentro de la curva como un búmeran de verdad, y girando como una hélice.</summary>
        private void Spin(float dt)
        {
            Vector3 heading = _velocity.sqrMagnitude > 1e-4f ? _velocity.normalized : _forward;
            Vector3 flat = Vector3.ProjectOnPlane(heading, Vector3.up);
            if (flat.sqrMagnitude > 1e-4f)
            {
                float bank = _free ? 12f : 28f * Mathf.Sin(Mathf.Clamp01(_loop) * Mathf.PI);
                transform.rotation = Quaternion.LookRotation(flat) * Quaternion.Euler(-6f, 0f, bank * _curveSide);
            }

            // Más vueltas cuanto más rápido: a la vuelta, cuando acelera, zumba.
            float spin = Mathf.Lerp(900f, 1700f, Mathf.InverseLerp(10f, 45f, _velocity.magnitude));
            _spinner.localRotation *= Quaternion.Euler(0f, spin * _curveSide * dt, 0f);

            // Cerca de la cámara, del tamaño con el que se ve en las manos; lejos, más grande y amenazante.
            float near = Mathf.InverseLerp(0.6f, 4f, Vector3.Distance(transform.position, _hand.position));
            transform.localScale = Vector3.one * Mathf.Lerp(NearScale, ScytheBoomerang.FlightScale, Mathf.SmoothStep(0f, 1f, near));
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
            float radius = _radius * transform.localScale.x / ScytheBoomerang.FlightScale;
            float bank = _free ? 12f : 28f * Mathf.Sin(Mathf.Clamp01(_loop) * Mathf.PI);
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
                    if (InkFx.Instance != null)
                    {
                        // Chorro hacia donde va la hoja, un abanico a los lados y chispas violetas del filo.
                        InkFx.Instance.Splash(point, direction + Vector3.up * 0.6f, 16, new Vector2(2.5f, 6f), new Vector2(0.03f, 0.08f), InkFx.Ink, 0.7f);
                        InkFx.Instance.Splash(point, across * (UnityEngine.Random.value < 0.5f ? -1f : 1f) + Vector3.up * 0.3f, 8, new Vector2(1.5f, 4f), new Vector2(0.03f, 0.06f), InkFx.InkBrown, 0.9f);
                        InkFx.Instance.Splash(point, -direction, 6, new Vector2(2f, 4f), new Vector2(0.015f, 0.03f), InkFx.ShadowViolet * 1.8f, 0.6f);
                    }

                    if (Time.time >= _nextCutSound)
                    {
                        _sounds?.CutBody();
                        _nextCutSound = Time.time + 0.05f;
                    }

                    ShakeNear(point, 0.05f);
                }
            }
        }

        /// <summary>Los cuerpos ya caídos que roza la hoja dan un respingo y se quedan donde estaban (una vez cada uno por lanzamiento).</summary>
        private void CutBodies(Vector3 center, Vector3 direction)
        {
            int count = Physics.OverlapSphereNonAlloc(center, _radius, _overlap, 1 << CrowdRagdoll.BodyLayer, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                CrowdRagdoll body = _overlap[i].GetComponentInParent<CrowdRagdoll>();
                if (body == null || !_hitBodies.Add(body))
                {
                    continue;
                }

                Vector3 point = _overlap[i].ClosestPoint(center);
                if (CrowdCommands.HitBody(body, point, direction * 1.5f + Vector3.up * 1.2f))
                {
                    InkFx.Instance?.Splash(point, direction + Vector3.up, 8, new Vector2(2f, 4f), new Vector2(0.03f, 0.06f), InkFx.Ink, 0.8f);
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
