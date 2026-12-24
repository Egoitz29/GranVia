using UnityEngine;
using UnityEngine.Rendering;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Lo que se ve al usar las armas: fogonazo, estela de la bala, casquillos, polvo y chispas donde pega,
    /// y la explosión (destello, bola de fuego, humo, onda de polvo, cascotes y quemadura en el suelo).
    /// Todo sale de un puñado de sistemas de partículas compartidos: disparar no crea objetos.
    ///
    /// Estilo (B7, familia de <see cref="InkFx"/>): pocas partículas, grandes y bien animadas, con las formas
    /// pintadas del shader <c>Arsenal/WeaponFx</c>: el fuego es una rampa limpia (brasa, oro y hueso) que se encoge
    /// desde el borde, el humo es de dibujo y de la tinta violácea de la Muerte (como las almas; sombra en media luna violeta y filo de tinta), el fogonazo es una estrella
    /// de puntas desiguales y la quemadura es una mancha de tinta cuyo filo de brasa se enfría. Colores de la
    /// paleta de la guía (los de las partículas van en sRGB).
    /// </summary>
    internal sealed class WeaponEffects : MonoBehaviour
    {
        private const int TracerCount = 16;
        private const int ScorchCount = 24;
        private const float TracerTime = 0.07f;
        private const float ScorchCoolTime = 5f;

        /// <summary>
        /// Impactos en piedra con todo (chispas largas, destello, cascotes): cuántos por segundo y cuántos de golpe. Los que
        /// pasan de ahí (minigun, balas que atraviesan) salen con cuatro partículas: se ven y no gastan.
        /// </summary>
        private const float FullHitsPerSecond = 12f;
        private const float FullHitsAtOnce = 4f;

        /// <summary>
        /// Segundos sin disparar (o sin que estalle una bala maldita) para que la luz salga entera. Antes de eso sale en
        /// proporción al tiempo que ha pasado: la minigun, a 40 por segundo, no la deja encendida todo el rato quemando la acera.
        /// Pistola y metralleta van más despacio que el primero: su fogonazo no cambia.
        /// </summary>
        private const float MuzzleLightRest = 0.08f;
        private const float SmallBlastLightRest = 0.15f;

        private static readonly int EdgeColorId = Shader.PropertyToID("_EdgeColor");

        // El humo de las armas es de la Muerte: tinta violácea (la del humo de InkFx y las almas), no gris de ciudad.
        private static readonly Color SmokeInk = InkFx.Hex(0x2A2236);
        private static readonly Color SmokeViolet = InkFx.Hex(0x6A5A86);
        private static readonly Color SmokeLight = InkFx.Hex(0xA898C8);

        /// <summary>Las chispas de la granada en el aire, al latir al final de la mecha: lila casi blanco.</summary>
        private static readonly Color SparkLilac = InkFx.Hex(0xE6DAFF);

        private readonly LineRenderer[] _tracers = new LineRenderer[TracerCount];
        private readonly float[] _tracerAge = new float[TracerCount];
        private readonly MeshRenderer[] _scorches = new MeshRenderer[ScorchCount];
        private readonly float[] _scorchAge = new float[ScorchCount];
        private MaterialPropertyBlock _scorchBlock;
        private Material _glowMaterial;
        private Material _tracerMaterial;
        private Material _flashMaterial;
        private Material _fireMaterial;
        private Material _sparkMaterial;
        private Material _smokeMaterial;
        private Material _dustRingMaterial;
        private Material _debrisMaterial;
        private Material _brassMaterial;
        private Material _scorchMaterial;
        private Material _inkTrailMaterial;
        private ParticleSystem _flash;
        private ParticleSystem _fire;
        private ParticleSystem _sparks;
        private ParticleSystem _smoke;
        private ParticleSystem _dustRing;
        private ParticleSystem _debris;
        private ParticleSystem _casings;
        private int _nextTracer;
        private int _nextScorch;
        private int _emberCount;
        private float _fullHits = FullHitsAtOnce;
        private float _fullHitsTime;
        private Light _muzzleLight;
        private Light _blastLight;
        private float _muzzleGlow;
        private float _muzzleShare = 1f;
        private float _lastMuzzle = -10f;
        private float _lastSmallBlast = -10f;
        private Transform _muzzleLightEye;
        private Vector3 _muzzleLightLocal;
        private float _blastGlow;

        /// <summary>Estela de la guadaña: mancha suave de tinta negra, como las almas (tapa, no suma luz).</summary>
        public Material ScytheTrailMaterial => _glowMaterial;

        /// <summary>Pincelada de tinta para la estela de la granada (TrailRenderer).</summary>
        public Material InkTrailMaterial => _inkTrailMaterial;

        public bool Build(int armsLayer)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (InkFx.Shader == null || lit == null)
            {
                Debug.LogError("WeaponEffects: falta Resources/Arsenal/WeaponFx o URP/Lit.", this);
                return false;
            }

            // La estela de la guadaña: tinta negra como las almas (mancha suave con mezcla alfa, no aditiva).
            _glowMaterial = InkFx.Additive("Estela de la guadaña", InkFx.Glow, 1f, false);
            _glowMaterial.SetFloat("_Additive", 0f);
            _tracerMaterial = InkFx.Additive("Estela de bala", InkFx.Glow, 3.2f, true);
            _sparkMaterial = InkFx.Additive("Chispas", InkFx.Drop, 4f, true);

            // Fogonazo: estrella pintada que suma luz, con el corazón de hueso y las puntas de brasa.
            _flashMaterial = InkFx.Painted("Fogonazo", InkFx.Star, 3.4f);
            _flashMaterial.SetFloat("_Additive", 1f);
            _flashMaterial.SetFloat("_Fire", 1f);
            SetFireRamp(_flashMaterial);

            // Fuego: bocanadas pintadas con la rampa; medio aditivo (tapa un poco y brilla).
            _fireMaterial = InkFx.Painted("Fuego", InkFx.Puffs, 2.4f);
            _fireMaterial.SetFloat("_Additive", 0.45f);
            _fireMaterial.SetFloat("_Fire", 1f);
            _fireMaterial.SetFloat("_Soft", 0.5f);
            SetFireRamp(_fireMaterial);

            // Humo y polvo de dibujo: sombra violeta (la del humo de la Muerte) y filo de tinta.
            _smokeMaterial = InkFx.PaintedSmoke("Humo", SmokeViolet, 0.65f, InkFx.Ink);
            _dustRingMaterial = InkFx.Painted("Onda de polvo", InkFx.Ring, 1f, 1f);
            _dustRingMaterial.SetFloat("_Edge", 0.5f);
            _dustRingMaterial.SetColor("_EdgeColor", InkFx.InkBrown);
            _dustRingMaterial.SetFloat("_EdgeWidth", 0.06f);

            _scorchMaterial = InkFx.FloorDecal("Quemadura", InkFx.Splat, InkFx.InkBrown, 1f, 1f);
            _scorchBlock = new MaterialPropertyBlock();

            _inkTrailMaterial = InkFx.Painted("Estela de tinta", InkFx.Stroke);
            _inkTrailMaterial.SetFloat("_Edge", 1f);
            _inkTrailMaterial.SetColor("_EdgeColor", InkFx.ShadowViolet); // Filo violeta, como la tinta de la Muerte.
            _inkTrailMaterial.SetFloat("_EdgeWidth", 0.05f);
            _inkTrailMaterial.SetFloat("_EdgeGlow", 2.2f);

            _debrisMaterial = Solid(lit, InkFx.SlabDark, 0f, 0.15f);
            _brassMaterial = Solid(lit, InkFx.Brass, 1f, 0.55f);

            _flash = InkFx.NewSystem("Fogonazo", _flashMaterial, 24, 0f, transform);
            _flash.gameObject.layer = armsLayer;
            InkFx.SetFade(_flash, 0.4f);
            InkFx.SetSize(_flash, AnimationCurve.EaseInOut(0f, 0.75f, 1f, 1.15f));

            _fire = InkFx.NewSystem("Fuego", _fireMaterial, 300, -0.2f, transform);
            InkFx.UsePuffSheet(_fire);
            FireOverLifetime(_fire);
            InkFx.SetSize(_fire, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 1.3f));
            Drag(_fire, 0.16f);
            Spin(_fire, 0.6f);

            _sparks = InkFx.NewSystem("Chispas", _sparkMaterial, 600, 1.1f, transform);
            Stretch(_sparks, 0.05f);
            InkFx.SetFade(_sparks, 0.6f);
            ParticleSystem.ColorOverLifetimeModule sparkColor = _sparks.colorOverLifetime;
            sparkColor.color = Gradient2(Color.white, new Color(1f, 0.55f, 0.4f), 0.6f);
            InkFx.SetSize(_sparks, AnimationCurve.Linear(0f, 1f, 1f, 0.4f));

            _smoke = InkFx.NewSystem("Humo", _smokeMaterial, 400, -0.04f, transform);
            InkFx.UsePuffSheet(_smoke);
            InkFx.SetFade(_smoke, 0.35f, 0.2f); // brota cuando el fuego ya se encoge
            InkFx.SetSize(_smoke, AnimationCurve.EaseInOut(0f, 0.5f, 1f, 1.45f));
            Drag(_smoke, 0.1f);
            Spin(_smoke, 0.3f);

            _dustRing = InkFx.NewSystem("Onda de polvo", _dustRingMaterial, 16, 0f, transform);
            _dustRing.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            InkFx.SetFade(_dustRing, 0.2f);
            InkFx.SetSize(_dustRing, new AnimationCurve(new Keyframe(0f, 0.25f, 4f, 4f), new Keyframe(1f, 1f, 0f, 0f)));

            _debris = InkFx.NewSystem("Cascotes", _debrisMaterial, 200, 1.4f, transform);
            UseMesh(_debris, InkFx.Rock, true);
            _casings = InkFx.NewSystem("Casquillos", _brassMaterial, 200, 1.5f, transform);
            UseMesh(_casings, InkFx.Casing, false);

            for (int i = 0; i < TracerCount; i++)
            {
                var line = new GameObject("Estela").AddComponent<LineRenderer>();
                line.transform.SetParent(transform, false);
                line.sharedMaterial = _tracerMaterial;
                line.positionCount = 2;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.enabled = false;
                _tracers[i] = line;
            }

            _muzzleLight = PointLight("Luz del disparo", 9f, InkFx.Hex(0xFFB86B));
            _blastLight = PointLight("Luz de la explosión", 26f, InkFx.Hex(0xFF9A4A));
            return true;
        }

        private void Update()
        {
            if (_blastLight == null)
            {
                return;
            }

            for (int i = 0; i < TracerCount; i++)
            {
                if (!_tracers[i].enabled)
                {
                    continue;
                }

                _tracerAge[i] += Time.deltaTime;
                float left = 1f - _tracerAge[i] / TracerTime;
                _tracers[i].enabled = left > 0f;
                _tracers[i].endColor = WithAlpha(InkFx.Gold, 0.6f * Mathf.Clamp01(left));
            }

            CoolScorches();

            _muzzleGlow = Mathf.MoveTowards(_muzzleGlow, 0f, Time.deltaTime * 16f);
            _muzzleLight.enabled = _muzzleGlow > 0f;
            _muzzleLight.intensity = 15f * _muzzleGlow * _muzzleShare;
            if (_muzzleLight.enabled && _muzzleLightEye != null)
            {
                _muzzleLight.transform.position = _muzzleLightEye.TransformPoint(_muzzleLightLocal);
            }

            _blastGlow = Mathf.MoveTowards(_blastGlow, 0f, Time.deltaTime * 2.6f);
            _blastLight.enabled = _blastGlow > 0f;
            _blastLight.intensity = 420f * _blastGlow * _blastGlow;
        }

        // ------------------------------------------------------------ Disparos

        /// <summary>
        /// Fogonazo en la boca del arma. La estrella vive en el espacio de <paramref name="eye"/> (la cámara de los
        /// brazos): si fuese en el mundo, al moverse de lado se quedaría atrás, fuera del cañón.
        /// </summary>
        public void Muzzle(Vector3 position, Vector3 forward, float size, Transform eye)
        {
            // Estrella grande girada al azar y un corazón pequeño encima.
            ParticleSystem.MainModule flashMain = _flash.main;
            flashMain.simulationSpace = ParticleSystemSimulationSpace.Custom;
            flashMain.customSimulationSpace = eye;
            Vector3 local = eye.InverseTransformPoint(position);
            Vector3 localForward = eye.InverseTransformDirection(forward);
            float kick = Random.value < 0.25f ? 1.25f : 1f; // Uno de cada cuatro, más grande: ningún disparo es igual que el anterior.
            Emit(_flash, local, Vector3.zero, size * kick * Random.Range(0.9f, 1.3f), 0.05f, Color.white);
            Emit(_flash, local + localForward * 0.03f, Vector3.zero, size * 0.45f, 0.06f, InkFx.BoneWarm);
            for (int i = 0; i < 2; i++)
            {
                // Chispas de pólvora: cortas y hacia delante, para que no crucen la vista.
                Emit(_sparks, position + forward * 0.12f, (forward + Random.insideUnitSphere * 0.3f) * Random.Range(4f, 8f), Random.Range(0.006f, 0.012f),
                    Random.Range(0.05f, 0.11f), i == 0 ? InkFx.Gold : InkFx.Ember);
                Emit(_smoke, position + forward * 0.1f, forward * Random.Range(0.6f, 1.5f) + Random.insideUnitSphere * 0.2f + Vector3.up * 0.15f,
                    Random.Range(0.1f, 0.17f), Random.Range(0.45f, 0.75f), Color.Lerp(SmokeViolet, SmokeLight, Random.value), true);
            }

            // Adelantada: de cerca quemaba la mano. Sigue al ojo mientras brilla.
            _muzzleLightEye = eye;
            _muzzleLightLocal = eye.InverseTransformPoint(position + forward * 1.1f);
            _muzzleLight.transform.position = position + forward * 1.1f;
            _muzzleGlow = Random.Range(0.85f, 1f) * kick;
            _muzzleShare = LightShare(ref _lastMuzzle, MuzzleLightRest);
        }

        /// <summary>Cuánta luz (0-1) le toca a este disparo según lo que ha descansado desde el anterior.</summary>
        private static float LightShare(ref float last, float rest)
        {
            float share = Mathf.Clamp01((Time.time - last) / rest);
            last = Time.time;
            return share;
        }

        public void Tracer(Vector3 from, Vector3 to)
        {
            LineRenderer line = _tracers[_nextTracer];
            _tracerAge[_nextTracer] = 0f;
            _nextTracer = (_nextTracer + 1) % TracerCount;
            line.SetPosition(0, from);
            line.SetPosition(1, to);
            line.startWidth = 0.008f;
            line.endWidth = Mathf.Clamp(Vector3.Distance(from, to) * 0.0022f, 0.015f, 0.07f);
            line.startColor = WithAlpha(InkFx.BoneWarm, 0f);
            line.endColor = WithAlpha(InkFx.Gold, 0.6f);
            line.enabled = true;
        }

        public void Casing(Vector3 position, Vector3 right, Vector3 up)
        {
            Vector3 velocity = right * Random.Range(1.2f, 2.4f) + up * Random.Range(1.2f, 2.3f) + Random.insideUnitSphere * 0.35f;
            EmitMesh(_casings, position, velocity, new Vector3(0.009f, 0.009f, 0.022f), 0.75f, Random.Range(900f, 1900f));
        }

        /// <summary>El casquillo gordo de una granada del lanzagranadas.</summary>
        public void HeavyCasing(Vector3 position, Vector3 velocity) =>
            EmitMesh(_casings, position, velocity, new Vector3(0.033f, 0.033f, 0.046f), 1.2f, 500f);

        /// <summary>
        /// Bala en piedra o asfalto: destello, chispas (unas pocas, largas), una bocanada de polvo, algún cascote y su chasquido.
        /// Con muchas a la vez, la versión corta (ver <see cref="FullHitsPerSecond"/>).
        /// </summary>
        public void StoneHit(Vector3 point, Vector3 normal)
        {
            WeaponSounds.Current?.StoneImpact(_muzzleLightEye != null ? Vector3.Distance(_muzzleLightEye.position, point) : 10f);

            _fullHits = Mathf.Min(FullHitsAtOnce, _fullHits + (Time.time - _fullHitsTime) * FullHitsPerSecond);
            _fullHitsTime = Time.time;
            if (_fullHits < 1f)
            {
                for (int i = 0; i < 3; i++)
                {
                    Emit(_sparks, point, (normal * 1.2f + Random.insideUnitSphere) * Random.Range(2f, 5f), Random.Range(0.018f, 0.032f),
                        Random.Range(0.12f, 0.24f), i == 0 ? InkFx.Ember : InkFx.Gold);
                }

                Emit(_smoke, point + normal * 0.06f, normal * Random.Range(0.4f, 1f), Random.Range(0.16f, 0.26f), Random.Range(0.35f, 0.55f), InkFx.Slab, true);
                return;
            }

            _fullHits -= 1f;

            // El destello del golpe: un punto claro que dura un par de fotogramas.
            Emit(_sparks, point + normal * 0.03f, normal * 0.1f, Random.Range(0.1f, 0.16f), 0.05f, InkFx.BoneWarm);
            for (int i = 0; i < 3; i++)
            {
                Emit(_sparks, point, (normal + Random.insideUnitSphere * 0.8f).normalized * Random.Range(6f, 10f), Random.Range(0.014f, 0.022f),
                    Random.Range(0.18f, 0.34f), InkFx.Gold);
            }

            for (int i = 0; i < 5; i++)
            {
                Emit(_sparks, point, (normal * 1.2f + Random.insideUnitSphere) * Random.Range(1.8f, 4.5f), Random.Range(0.016f, 0.03f),
                    Random.Range(0.12f, 0.28f), i % 2 == 0 ? InkFx.Gold : InkFx.Ember);
            }

            for (int i = 0; i < 2; i++)
            {
                Emit(_smoke, point + normal * 0.06f, normal * Random.Range(0.4f, 1f) + Random.insideUnitSphere * 0.25f, Random.Range(0.16f, 0.3f),
                    Random.Range(0.5f, 0.9f), InkFx.Slab, true);
            }

            for (int i = 0; i < 3; i++)
            {
                EmitDebris(point, (normal + Random.insideUnitSphere * 0.7f) * Random.Range(1.5f, 3.5f), Random.Range(0.012f, 0.026f), 0.8f);
            }
        }

        /// <summary>Bocanada del escape de la motosierra: más oscura y grande cuanto más caliente (0..1).</summary>
        public void Exhaust(Vector3 position, Vector3 forward, float heat)
        {
            Vector3 velocity = Vector3.up * Random.Range(0.25f, 0.5f) + forward * Random.Range(0.2f, 0.6f) + Random.insideUnitSphere * 0.15f;
            Emit(_smoke, position, velocity, Mathf.Lerp(0.04f, 0.1f, heat) * Random.Range(0.8f, 1.2f), Random.Range(0.35f, 0.6f),
                Color.Lerp(InkFx.Slab, InkFx.Asphalt, heat), true);
        }

        // ------------------------------------------------------------ Explosión

        /// <summary>
        /// Explosión en <paramref name="point"/>. Si <paramref name="grounded"/>, el punto es el suelo y sale la onda
        /// de polvo; si no (una bala en un cuerpo o una pared), el fuego nace en el mismo punto, sin polvo a ras de suelo.
        /// Las pequeñas (balas malditas, también las de la minigun) nunca levantan esa onda, ni siquiera en el suelo.
        /// </summary>
        public void Explosion(Vector3 point, float radius, bool grounded = true)
        {
            Vector3 ground = point;
            Vector3 center = grounded ? point + Vector3.up * 0.35f : point;
            float share = Mathf.Clamp01(radius / 6f);

            // Las explosiones pequeñas (balas malditas) se disipan mucho antes: si no, a ráfagas la calle se llena de humo.
            bool big = radius > 2.5f;
            float smokeLife = big ? 1f : 0.12f;

            // Destello: una bocanada enorme de puro corazón que dura un suspiro.
            Emit(_fire, center + Vector3.up * (0.3f * radius), Vector3.zero, radius * 2.1f, 0.12f, Color.white, true);

            // Bola de fuego: pocas bocanadas grandes que salen en cúpula y se encogen desde el borde.
            int flames = Mathf.RoundToInt(Mathf.Lerp(5f, 12f, share));
            for (int i = 0; i < flames; i++)
            {
                Vector3 direction = Dome();
                Emit(_fire, center + direction * (0.2f * radius), direction * (Random.Range(0.7f, 1.6f) * radius), radius * Random.Range(0.45f, 0.75f),
                    Random.Range(0.32f, 0.6f), Color.white, true);
            }

            // Humo de dibujo: tinta y violetas, con el filo de tinta; sube y se abre despacio.
            int puffs = Mathf.RoundToInt(Mathf.Lerp(4f, 10f, share));
            for (int i = 0; i < puffs; i++)
            {
                Vector3 direction = Dome();
                Color grey = i % 3 == 0 ? SmokeInk : Color.Lerp(SmokeViolet, SmokeLight, Random.value);
                Emit(_smoke, center + direction * (0.35f * radius), direction * (Random.Range(0.25f, 0.6f) * radius) + Vector3.up * Random.Range(0.9f, 1.6f),
                    radius * Random.Range(0.55f, 0.95f), Random.Range(1.6f, 2.8f) * smokeLife, grey, true);
            }

            // Polvo a ras de suelo: una onda que se abre y unas bocanadas que salen hacia fuera. Solo las granadas, y en el suelo.
            bool dust = grounded && big;
            if (dust)
            {
                Emit(_dustRing, ground + Vector3.up * 0.08f, Vector3.zero, radius * 3f, 0.42f, Color.Lerp(InkFx.Sand, InkFx.Cornice, 0.4f), false);
            }

            int skirt = dust ? Mathf.RoundToInt(Mathf.Lerp(4f, 8f, share)) : 0;
            for (int i = 0; i < skirt; i++)
            {
                float angle = (i + Random.value * 0.5f) / skirt * Mathf.PI * 2f;
                var outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Emit(_smoke, ground + outward * (0.4f * radius) + Vector3.up * 0.25f, outward * (Random.Range(1.4f, 2.2f) * radius) + Vector3.up * 0.3f,
                    radius * Random.Range(0.3f, 0.45f), Random.Range(0.8f, 1.3f) * smokeLife, Color.Lerp(InkFx.Slab, SmokeLight, 0.6f), true);
            }

            int chunks = Mathf.RoundToInt(Mathf.Lerp(6f, 16f, share));
            for (int i = 0; i < chunks; i++)
            {
                EmitDebris(center, Dome() * (Random.Range(0.8f, 2f) * radius), Random.Range(0.02f, 0.06f), Random.Range(0.9f, 1.5f));
            }

            int sparks = Mathf.RoundToInt(Mathf.Lerp(10f, 26f, share));
            for (int i = 0; i < sparks; i++)
            {
                Emit(_sparks, center, Dome() * (Random.Range(1.4f, 4.2f) * radius), Random.Range(0.025f, 0.06f), Random.Range(0.3f, 0.9f),
                    Random.value < 0.5f ? InkFx.Gold : InkFx.Ember);
            }

            float glow = Mathf.Clamp01(radius / 4.5f);
            if (!big)
            {
                glow *= Mathf.Sqrt(LightShare(ref _lastSmallBlast, SmallBlastLightRest)); // La luz va con el cuadrado del brillo.
            }

            // Una bala no se lleva a su sitio la luz, más fuerte, de una granada que aún brilla.
            if (big || glow >= _blastGlow)
            {
                _blastLight.transform.position = center + Vector3.up * 0.8f;
                _blastLight.range = radius * 5f;
                _blastGlow = Mathf.Max(_blastGlow, glow);
            }

            if (grounded && big)
            {
                Scorch(ground, radius * 1.25f);
            }
        }

        private void Scorch(Vector3 ground, float size)
        {
            Vector3 normal = Vector3.up;
            if (Physics.Raycast(ground + Vector3.up, Vector3.down, out RaycastHit hit, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && hit.rigidbody == null)
            {
                ground = hit.point;
                normal = hit.normal;
            }

            MeshRenderer mark = _scorches[_nextScorch];
            if (mark == null)
            {
                var markObject = new GameObject("Quemadura");
                markObject.transform.SetParent(transform, false);
                markObject.AddComponent<MeshFilter>().sharedMesh = InkFx.FloorQuad;
                mark = markObject.AddComponent<MeshRenderer>();
                mark.sharedMaterial = _scorchMaterial;
                mark.shadowCastingMode = ShadowCastingMode.Off;
                mark.receiveShadows = false;
                _scorches[_nextScorch] = mark;
            }

            _scorchAge[_nextScorch] = 0f;
            _nextScorch = (_nextScorch + 1) % ScorchCount;
            Transform markTransform = mark.transform;
            markTransform.SetPositionAndRotation(ground + normal * 0.03f,
                Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            markTransform.localScale = new Vector3(size, 1f, size);
            mark.enabled = true;
        }

        /// <summary>El filo de la quemadura sale al rojo y se enfría hasta quedarse en tinta parda.</summary>
        private void CoolScorches()
        {
            for (int i = 0; i < ScorchCount; i++)
            {
                MeshRenderer mark = _scorches[i];
                if (mark == null || !mark.enabled || _scorchAge[i] > ScorchCoolTime)
                {
                    continue;
                }

                _scorchAge[i] += Time.deltaTime;
                float heat = 1f - Mathf.Clamp01(_scorchAge[i] / ScorchCoolTime);
                heat *= heat;
                Color edge = Color.Lerp(InkFx.InkBrown, InkFx.Ember * 2.6f, heat);
                _scorchBlock.SetColor(EdgeColorId, edge);
                mark.SetPropertyBlock(_scorchBlock);
            }
        }

        /// <summary>Quita las quemaduras (al empezar otra partida).</summary>
        public void Clear()
        {
            foreach (MeshRenderer mark in _scorches)
            {
                if (mark != null)
                {
                    mark.enabled = false;
                }
            }
        }

        /// <summary>Estela de la granada en el aire (por compatibilidad: sin prisa).</summary>
        public void Ember(Vector3 position)
        {
            Ember(position, 0f);
        }

        /// <summary>
        /// La granada en el aire: chispas violetas que chisporrotean y una bocanada de humo de tinta violácea de vez en cuando.
        /// <paramref name="urgency"/> (0..1) es cuánto se ha consumido la mecha: al final las chispas laten más fuerte y más claras.
        /// </summary>
        public void Ember(Vector3 position, float urgency)
        {
            _emberCount++;
            float beat = urgency > 0.6f ? 0.5f + 0.5f * Mathf.Sin(Time.time * Mathf.Lerp(10f, 28f, urgency)) : 0f;
            Emit(_sparks, position, Random.insideUnitSphere * 0.4f, Random.Range(0.03f, 0.05f) * (1f + beat * 1.5f), 0.2f, Color.Lerp(InkFx.ShadowViolet, SparkLilac, beat));
            if (_emberCount % 2 == 0)
            {
                Emit(_smoke, position, Random.insideUnitSphere * 0.15f + Vector3.up * 0.2f, Random.Range(0.1f, 0.15f), Random.Range(0.45f, 0.65f), Color.Lerp(SmokeInk, SmokeViolet, Random.value * 0.6f), true);
            }
        }

        // ------------------------------------------------------------ Emisión

        private static Vector3 Dome()
        {
            Vector3 direction = Random.insideUnitSphere;
            direction.y = Mathf.Abs(direction.y) * 0.9f + 0.1f;
            return direction;
        }

        private static void Emit(ParticleSystem system, Vector3 position, Vector3 velocity, float size, float life, Color color, bool upright = false)
        {
            var emit = new ParticleSystem.EmitParams
            {
                position = position,
                velocity = velocity,
                startSize = size,
                startLifetime = life,
                startColor = color,
                // El humo pintado lleva la sombra abajo: casi derecho; el resto, girado al azar.
                rotation = upright ? Random.Range(-25f, 25f) : Random.Range(0f, 360f),
            };
            system.Emit(emit, 1);
        }

        private void EmitDebris(Vector3 position, Vector3 velocity, float size, float life)
        {
            EmitMesh(_debris, position, velocity, new Vector3(size, size * Random.Range(0.55f, 1f), size * Random.Range(0.7f, 1.3f)), life, 900f);
        }

        private static void EmitMesh(ParticleSystem system, Vector3 position, Vector3 velocity, Vector3 size, float life, float spin)
        {
            var emit = new ParticleSystem.EmitParams
            {
                position = position,
                velocity = velocity,
                startSize3D = size,
                startLifetime = life,
                startColor = Color.white,
                rotation3D = Random.insideUnitSphere * 180f,
                angularVelocity3D = Random.insideUnitSphere * spin,
            };
            system.Emit(emit, 1);
        }

        // ------------------------------------------------------------ Preparación

        private static void SetFireRamp(Material material)
        {
            material.SetColor("_FireEdge", InkFx.Ember);
            material.SetColor("_FireMid", InkFx.Gold);
            material.SetColor("_FireCore", InkFx.BoneWarm);
        }

        /// <summary>El fuego se encoge desde el borde y se enfría hacia el carmesí.</summary>
        private static void FireOverLifetime(ParticleSystem system)
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.8f, 0.7f), 0.45f), new GradientColorKey(new Color(0.8f, 0.36f, 0.3f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.95f, 0.3f), new GradientAlphaKey(0f, 1f) });
            ParticleSystem.ColorOverLifetimeModule color = system.colorOverLifetime;
            color.enabled = true;
            color.color = gradient;
        }

        private static Gradient Gradient2(Color from, Color to, float hold)
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(from, 0f), new GradientColorKey(to, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, hold), new GradientAlphaKey(0f, 1f) });
            return gradient;
        }

        private static void Drag(ParticleSystem system, float dampen)
        {
            ParticleSystem.LimitVelocityOverLifetimeModule drag = system.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.dampen = dampen;
            drag.limit = 0.4f;
        }

        private static void Spin(ParticleSystem system, float speed)
        {
            ParticleSystem.RotationOverLifetimeModule rotation = system.rotationOverLifetime;
            rotation.enabled = true;
            rotation.z = new ParticleSystem.MinMaxCurve(-speed, speed);
        }

        private static void Stretch(ParticleSystem system, float velocityScale)
        {
            var particles = system.GetComponent<ParticleSystemRenderer>();
            particles.renderMode = ParticleSystemRenderMode.Stretch;
            particles.velocityScale = velocityScale;
            particles.lengthScale = 1f;
        }

        private static void UseMesh(ParticleSystem system, Mesh mesh, bool shadows)
        {
            ParticleSystem.MainModule main = system.main;
            main.startSize3D = true;
            main.startRotation3D = true;
            var particles = system.GetComponent<ParticleSystemRenderer>();
            particles.renderMode = ParticleSystemRenderMode.Mesh;
            particles.alignment = ParticleSystemRenderSpace.World;
            particles.mesh = mesh;
            particles.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        }

        private Light PointLight(string label, float range, Color color)
        {
            var source = new GameObject(label).AddComponent<Light>();
            source.transform.SetParent(transform, false);
            source.type = LightType.Point;
            source.range = range;
            source.color = color;
            source.shadows = LightShadows.None;
            source.enabled = false;
            return source;
        }

        private static Material Solid(Shader lit, Color color, float metallic, float smoothness)
        {
            var material = new Material(lit);
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", smoothness);
            return material;
        }

        private static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }

        private void OnDestroy()
        {
            foreach (Object item in new Object[]
                     {
                         _glowMaterial, _tracerMaterial, _flashMaterial, _fireMaterial, _sparkMaterial, _smokeMaterial, _dustRingMaterial,
                         _debrisMaterial, _brassMaterial, _scorchMaterial, _inkTrailMaterial,
                     })
            {
                Destroy(item);
            }
        }
    }
}
