using System.Collections.Generic;
using GranVia.Crowd;
using GranVia.Gameplay.Lab;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Rendering;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Siete sombras (<see cref="PrestigeSkill.Daggers"/>): de cada puñalada salen siete cuchillos de sombra, de dentro del que se lleva
    /// en la mano, que se abren en flor (a los lados, por arriba y por abajo), matan a la ida y a la vuelta y se le vuelven a meter dentro. Son siempre las mismas: el viaje entero dura lo que el cuchillo en poder dar otra puñalada, así que cuando
    /// sale la siguiente ya están todas en la mano.
    /// </summary>
    internal sealed class DaggerSkill
    {
        private const float HitRadius = 0.6f; // Lo que toca a cada lado, con el cuerpo incluido.
        private const float Impact = 5f;
        private const float HandHeight = 1.3f;
        private const float Lift = 0.75f; // Lo que suben o bajan (m): las que van por alto vuelven por bajo, y al revés.
        private const float Petal = 137.5f; // Grados entre una y otra: con el ángulo de las flores nunca quedan en fila.
        private const float TrailFrom = 1.3f; // La estela empieza a esta distancia (m) del cuchillo: pegada a la cámara taparía la pantalla.
        private const float FarScale = 3.2f; // De lejos, un cuchillo de su tamaño no se vería.
        private const float Bow = 0.05f; // Lo que se abre la ida de la vuelta, por metro: dibuja un lazo y no la misma raya dos veces.
        private const int Steps = 26; // Tramos del viaje entero: con menos, la vuelta saldría en pico.

        private static readonly Dictionary<Material, Material> Ghosts = new Dictionary<Material, Material>();

        private sealed class Shadow
        {
            public Transform Body;
            public ShadowBeam Beam;
            public Vector3 Direction;
            public Vector3 Side;
            public float Lift;
            public Vector3 Outward; // Hacia fuera de la flor: se lanzan de punta, pero algo abiertos, para que se les vea la hoja.
            public float Length;
            public Vector3 Position;
            public int Kills; // En esta mitad del viaje.
        }

        private readonly List<Shadow> _shadows = new List<Shadow>();
        private readonly List<CrowdCommands.NearAgent> _near = new List<CrowdCommands.NearAgent>();
        private readonly HashSet<Entity> _hit = new HashSet<Entity>();
        private readonly KnifeAura _aura = new KnifeAura();
        private Vector3 _from; // El cuchillo al lanzarlas; vuelven a donde esté al llegar.
        private float _duration;
        private float _gone = 1f; // Del viaje: 0 al salir, 0,5 en lo más lejos, 1 de vuelta.
        private float _range;

        public string Status => Flying ? "Sombras fuera" : "Listas";

        private bool Flying => _gone < 1f;

        /// <summary>La misma sombra que las metralletas del coro, pero más espesa y más morada: son pequeños, van deprisa y se ven entre el gentío.</summary>
        private static Material Ghost(Material original)
        {
            Material choir = ChoirSkill.Ghost(original);
            if (!Ghosts.TryGetValue(choir, out Material ghost) || ghost == null)
            {
                ghost = new Material(choir) { name = choir.name + " (cuchillo)" };
                ghost.SetColor("_BaseColor", Color.Lerp(choir.GetColor("_BaseColor"), InkFx.Hex(0x8A55FF), 0.55f));
                ghost.SetColor("_DarkColor", Color.Lerp(choir.GetColor("_DarkColor"), InkFx.Hex(0x3A1F78), 0.6f));
                ghost.SetFloat("_Thin", 0.52f);
                ghost.SetFloat("_Thick", 0.86f);
                ghost.SetFloat("_Glow", 1.5f);
                Ghosts[choir] = ghost;
            }

            return ghost;
        }

        public void Drop()
        {
            foreach (Shadow shadow in _shadows)
            {
                if (shadow.Body != null)
                {
                    shadow.Beam.Destroy();
                    Object.Destroy(shadow.Body.gameObject);
                }
            }

            _shadows.Clear();
            _aura.Drop();
            _gone = 1f;
        }

        /// <param name="duration">Lo que tardan en ir y volver: lo mismo que el cuchillo en poder dar otra puñalada.</param>
        public void Throw(Arsenal arsenal, float duration)
        {
            if (Flying)
            {
                Travel(arsenal, 1f); // Por si el último fotograma se quedó corto: acaban el viaje antes de volver a salir.
            }

            Vector3 feet = arsenal.Player.transform.position;
            Vector3 forward = Vector3.ProjectOnPlane(arsenal.View.Eye.forward, Vector3.up);
            forward = forward.sqrMagnitude > 1e-4f ? forward.normalized : arsenal.Player.transform.forward;
            Vector3 body = feet + Vector3.up * HandHeight;
            KnifeRig knife = arsenal.View.Knife;
            _from = knife.BladeCenter;
            _duration = Mathf.Max(0.05f, duration);
            _gone = 0f;
            _range = Prestige.Values.DaggerRange + arsenal.MeleeReach * 2f;
            int count = Mathf.Max(1, Mathf.RoundToInt(Prestige.Values.DaggerCount));
            while (_shadows.Count < count)
            {
                Transform blade = knife.CloneGhost(Ghost, ChoirSkill.GhostDepth).transform;
                _shadows.Add(new Shadow { Body = blade, Beam = new ShadowBeam() });
            }

            while (_shadows.Count > count)
            {
                _shadows[_shadows.Count - 1].Beam.Destroy();
                Object.Destroy(_shadows[_shadows.Count - 1].Body.gameObject);
                _shadows.RemoveAt(_shadows.Count - 1);
            }

            for (int i = 0; i < count; i++)
            {
                Shadow shadow = _shadows[i];
                float share = count > 1 ? i / (count - 1f) - 0.5f : 0f;
                shadow.Direction = Quaternion.AngleAxis(share * Prestige.Values.DaggerSpread, Vector3.up) * forward;
                shadow.Side = Vector3.Cross(Vector3.up, shadow.Direction) * (share < 0f ? -1f : 1f); // Los lazos se abren hacia fuera.
                float petal = Mathf.Cos(i * Petal * Mathf.Deg2Rad);
                shadow.Lift = Lift * Mathf.Sign(petal) * Mathf.Lerp(0.45f, 1f, Mathf.Abs(petal));
                shadow.Outward = (Vector3.Cross(Vector3.up, forward) * (share * 2.4f) + Vector3.up * (shadow.Lift / Lift)).normalized;
                float length = _range * Random.Range(0.92f, 1.04f);
                float solid = Prestige.SolidDistance(body, shadow.Direction, length, out _);
                shadow.Length = solid < length ? Mathf.Max(0.3f, solid - 0.15f) : length;
                shadow.Position = body; // Desde el cuerpo: también cae el que esté pegado.
                shadow.Kills = 0;
                shadow.Beam.Emitting = false; // Se enciende al alejarse del cuchillo (ver Travel).
                shadow.Body.gameObject.SetActive(true);
                shadow.Body.SetPositionAndRotation(_from, knife.BladeRotation);
                shadow.Body.localScale = Vector3.one;
                shadow.Beam.Clear(); // El ancho es de la estela entera: la del viaje anterior, pegada a la cámara, engordaría con esta.
            }

            _aura.Flare(arsenal, knife);
            arsenal.Sounds.KnifeShadows(_duration); // El único sonido de las siete, ida y vuelta.
            CrowdCommands.Scare(feet, 9f);
        }

        public void Tick(Arsenal arsenal)
        {
            if (Flying && Time.deltaTime > 0f)
            {
                Travel(arsenal, Mathf.Min(1f, _gone + Time.deltaTime / _duration));
            }

            if (Prestige.Has(PrestigeSkill.Daggers) && arsenal.View.Knife != null)
            {
                _aura.Tick(arsenal, arsenal.View.Knife);
            }
            else
            {
                _aura.Hide();
            }
        }

        /// <summary>Las lleva hasta ese punto del viaje, a tramos cortos, y mata a los que cruzan.</summary>
        private void Travel(Arsenal arsenal, float until)
        {
            Vector3 feet = arsenal.Player.transform.position;
            KnifeRig knife = arsenal.View.Knife;
            Vector3 hand = knife.BladeCenter;
            float level = feet.y + HandHeight; // En vuelo, a la altura del pecho; solo salen y entran por el cuchillo.
            // Una sola búsqueda por fotograma para las siete.
            CrowdCommands.CollectNearestAgents(feet, _range + 3f, _near);
            _hit.Clear();
            int steps = Mathf.Max(1, Mathf.CeilToInt((until - _gone) * Steps));
            float start = _gone;
            for (int step = 1; step <= steps; step++)
            {
                float before = _gone;
                _gone = Mathf.Lerp(start, until, step / (float)steps);
                bool turned = before < 0.5f && _gone >= 0.5f;
                float out_ = OutAt(_gone);
                float loop = Mathf.Sin(_gone * Mathf.PI * 2f);
                Vector3 origin = Vector3.Lerp(_from, hand, _gone);
                origin.y = Mathf.Lerp(origin.y, level, Mathf.Clamp01(out_ * 4f));
                foreach (Shadow shadow in _shadows)
                {
                    if (turned)
                    {
                        shadow.Kills = 0;
                    }

                    Vector3 next = origin + shadow.Direction * (shadow.Length * out_) + shadow.Side * (shadow.Length * loop * Bow)
                                   + Vector3.up * (shadow.Lift * loop);
                    Cut(shadow, next);
                    shadow.Position = next;

                    float distance = shadow.Length * out_;
                    bool trailing = distance >= Mathf.Min(TrailFrom, shadow.Length * 0.9f);
                    if (trailing)
                    {
                        shadow.Beam.Place(next, shadow.Side, distance);
                        shadow.Beam.Emitting = true;
                        shadow.Beam.Through();
                    }
                    else
                    {
                        shadow.Beam.Emitting = false; // Corta la estela: del viaje anterior no sale una raya hasta el siguiente.
                    }
                }
            }

            foreach (Shadow shadow in _shadows)
            {
                Pose(shadow, arsenal.View.Eye.position, knife.BladeRotation);
            }

            if (_gone >= 1f)
            {
                foreach (Shadow shadow in _shadows)
                {
                    shadow.Beam.Emitting = false; // Lo que queda del haz se apaga solo.
                    shadow.Body.gameObject.SetActive(false); // Ya está dentro del cuchillo.
                }

                _aura.Flare(arsenal, knife);
            }

            if (_hit.Count > 0)
            {
                arsenal.View.Knife.BloodLevel++;
            }
        }

        /// <summary>Lo lejos que van, de 0 a 1: salen del cuchillo cogiendo carrera (si no, en el primer fotograma ya estarían a dos metros) y se frenan al dar la vuelta.</summary>
        private static float OutAt(float gone) => Mathf.Pow(Mathf.Max(0f, Mathf.Sin(gone * Mathf.PI)), 1.5f);

        /// <summary>
        /// Coloca el cuchillo: de punta hacia donde va y algo abierto hacia fuera, con la cara de la hoja hacia los ojos (de canto o por
        /// detrás no se vería). A lo lejos da la vuelta por fuera. Al salir y al entrar va girado como el de la mano, y de su tamaño.
        /// </summary>
        private void Pose(Shadow shadow, Vector3 eye, Quaternion held)
        {
            Vector3 toward = (shadow.Direction * Mathf.Cos(_gone * Mathf.PI) + shadow.Outward * 0.8f).normalized;
            Vector3 view = shadow.Position - eye;
            Vector3 broad = Vector3.Cross(toward, view);
            Quaternion flying = Quaternion.LookRotation(toward, broad.sqrMagnitude > 1e-5f ? broad : Vector3.up);
            float free = Mathf.SmoothStep(0f, 1f, Mathf.Min(_gone, 1f - _gone) / 0.12f);
            shadow.Body.SetPositionAndRotation(shadow.Position, Quaternion.Slerp(held, flying, free));
            shadow.Body.localScale = Vector3.one * Mathf.Lerp(1f, FarScale, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.7f, 7f, view.magnitude)));
        }

        /// <summary>Mata a los que cruza en ese tramo, hasta agotar los que puede atravesar.</summary>
        private void Cut(Shadow shadow, Vector3 next)
        {
            Vector3 from = shadow.Position;
            Vector3 step = next - from;
            int most = Mathf.RoundToInt(Prestige.Values.DaggerPierce);
            var flat = new Vector2(step.x, step.z);
            float lengthSq = Mathf.Max(flat.sqrMagnitude, 1e-6f);
            foreach (CrowdCommands.NearAgent near in _near)
            {
                if (shadow.Kills >= most)
                {
                    return;
                }

                var to = new Vector2(near.Position.x - from.x, near.Position.z - from.z);
                float t = Mathf.Clamp01(Vector2.Dot(to, flat) / lengthSq);
                float height = from.y + step.y * t - near.Position.y;
                if ((to - flat * t).sqrMagnitude > HitRadius * HitRadius || height < -0.2f || height > 2.15f || _hit.Contains(near.Agent))
                {
                    continue;
                }

                _hit.Add(near.Agent);
                Vector3 direction = step.normalized;
                Vector3 wound = (Vector3)near.Position + Vector3.up * Mathf.Clamp(height, 0.5f, 1.5f);
                if (CrowdCommands.KillWithImpact(near.Agent, wound, (direction + Vector3.up * 0.15f) * Impact, massive: true))
                {
                    shadow.Kills++;
                    BloodStains.Instance?.Spray(wound, direction, 0.8f);
                }
            }
        }
    }

    /// <summary>
    /// La estela de un cuchillo de sombra, con el aspecto de la guadaña lanzada (<see cref="ScytheBoomerangFlight"/>): una banda de su misma luz morada
    /// que se afila y se apaga hacia la cola y, por el borde de fuera, una pincelada de tinta con el filo violeta.
    /// </summary>
    internal sealed class ShadowBeam
    {
        /// <summary>Lo que tarda (s) en apagarse por donde ha pasado.</summary>
        public const float Life = 0.17f;

        private const float LightWidth = 0.17f; // Fina: lo que se tiene que ver es el cuchillo.
        private const float InkWidth = 0.08f;
        private const float NearShare = 0.2f; // Junto a la mano, más fino: si no, los siete juntos taparían la pantalla.
        private const float FullAt = 5f; // A esta distancia (m) ya va entero.

        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        private static Material _lightMaterial;

        private readonly Transform _body;
        private readonly TrailRenderer _light;
        private readonly TrailRenderer _ink;
        private readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();

        public ShadowBeam()
        {
            _body = new GameObject("Estela del cuchillo").transform; // Aparte: el cuchillo cambia de tamaño y se apaga antes que ella.
            _light = Line("Luz", LightMaterial, Life);
            _light.colorGradient = Fade(Color.white, 1f);

            Material stroke = Arsenal.Instance != null && Arsenal.Instance.Effects != null ? Arsenal.Instance.Effects.InkTrailMaterial : null;
            _ink = Line("Tinta", stroke != null ? stroke : InkFx.Instance.StrokeMaterial, Life * 0.85f);
            _ink.colorGradient = Fade(InkFx.Ink, 0.95f);
            _ink.sortingOrder = 1; // Encima de la luz.
            var edge = new MaterialPropertyBlock();
            edge.SetColor("_EdgeColor", ScytheBoomerangFlight.BladeEdge);
            edge.SetFloat("_EdgeGlow", 1.3f);
            edge.SetFloat("_EdgeWidth", 0.45f);
            _ink.SetPropertyBlock(edge);
        }

        private static Material LightMaterial
        {
            get
            {
                if (_lightMaterial == null)
                {
                    _lightMaterial = new Material(Resources.Load<Shader>("Arsenal/Shaders/WeaponXray")) { name = "Haz del cuchillo", renderQueue = 3100 };
                    _lightMaterial.SetFloat("_VertexFade", 1f);
                    _lightMaterial.SetFloat("_StencilComp", (float)CompareFunction.Always);
                }

                return _lightMaterial;
            }
        }

        public bool Emitting
        {
            set => _light.emitting = _ink.emitting = value;
        }

        /// <param name="side">Hacia dónde queda el borde de fuera, el de la tinta.</param>
        /// <param name="distance">Lo lejos que va de la mano.</param>
        public void Place(Vector3 point, Vector3 side, float distance)
        {
            float full = Mathf.SmoothStep(0f, 1f, distance / FullAt);
            float share = Mathf.Lerp(NearShare, 1f, full);
            _body.position = point;
            _ink.transform.position = point + side * (LightWidth * 0.4f * share);
            _light.widthMultiplier = LightWidth * share;
            _ink.widthMultiplier = InkWidth * share;
            Color color = ScytheBoomerangFlight.ArcColor;
            color.a *= Mathf.Lerp(0.5f, 1f, full);
            _block.SetColor(BaseColor, color);
            _light.SetPropertyBlock(_block);
        }

        /// <summary>Un punto de paso donde está, para que en un fotograma largo no corte la curva.</summary>
        public void Through()
        {
            _light.AddPosition(_light.transform.position);
            _ink.AddPosition(_ink.transform.position);
        }

        public void Destroy()
        {
            if (_body != null)
            {
                Object.Destroy(_body.gameObject);
            }
        }

        public void Clear()
        {
            _light.Clear();
            _ink.Clear();
        }

        private TrailRenderer Line(string name, Material material, float time)
        {
            var trail = new GameObject(name).AddComponent<TrailRenderer>();
            trail.transform.SetParent(_body, false);
            trail.sharedMaterial = material;
            trail.time = time;
            trail.minVertexDistance = 0.12f;
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.08f, 1f), new Keyframe(1f, 0.05f)); // En punta por delante, como una hoja.
            trail.numCornerVertices = 2;
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.receiveShadows = false;
            return trail;
        }

        private static Gradient Fade(Color color, float alpha)
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(color, 0f), new GradientColorKey(color, 1f) },
                new[] { new GradientAlphaKey(alpha, 0f), new GradientAlphaKey(0f, 1f) });
            return gradient;
        }
    }
}
