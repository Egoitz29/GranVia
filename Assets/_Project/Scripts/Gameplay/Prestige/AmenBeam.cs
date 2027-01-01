using System.Collections.Generic;
using GranVia.Crowd;
using GranVia.Gameplay.Lab;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Amén (<see cref="PrestigeSkill.Amen"/>): el láser de la minigun. Recto, sin dispersión y clavado en el centro de la mira; atraviesa a
    /// todos hasta la primera pared y los corta por donde les da (<see cref="Cut"/>). Con plomo maldito deja un reguero de explosiones. Está pintado como el rayo del báculo
    /// (<see cref="LabBolt"/>): tinta por fuera, violeta y el corazón casi blanco, con dos hebras que se le enroscan. Lo enciende y lo apaga
    /// <see cref="Minigun"/>; mata y se dibuja en LateUpdate, con la cámara y el arma ya en su sitio: si no, al girar iría un fotograma por detrás.
    /// </summary>
    [DefaultExecutionOrder(30)] // Después de WeaponView.
    internal sealed class AmenBeam : MonoBehaviour
    {
        private const float Range = 220f;
        private const float Tick = 0.025f; // Las mismas veces por segundo que balas dispara la minigun.
        private const float KillsPerSecond = 75f;
        private const float KillsAtOnce = 10f;
        private const float BlastEvery = 0.12f;
        private const float SparkEvery = 0.06f;
        private const float Impulse = 8f;
        private const float AlwaysCut = 45f; // Hasta aquí corta a todos: los mismos metros a los que se muere siempre con ragdoll.
        private const float FarCutsPerSecond = 15f; // Más lejos, solo a estos: cada cortado lleva su física.
        private const float SweepSpeed = 0.8f; // m/s: más despacio, el rayo está quieto sobre el cuerpo y solo se lleva lo que toca.
        private const float GrazeShare = 0.13f; // De la altura del cuerpo: más al lado del eje, le ha dado en un brazo o en una sola pierna.
        private const float CutSoundEvery = 0.09f;
        private const float DrawnShare = 0.3f; // Se dibuja más fino de lo que mata: a todo su ancho taparía a quien se apunta.
        private const float NearWidth = 0.55f; // En la boca del arma; de lejos engorda un poco, para que no se pierda.
        private const float FullWidthAt = 25f;
        private const float StrandLength = 36f;
        private const float StrandTurn = 3.2f; // Metros por vuelta.
        private const int StrandPoints = 72;

        private static readonly Color Dark = InkFx.Hex(0x3A1F78);
        private static readonly Color Core = InkFx.Hex(0xEFE6FF);

        private readonly List<CrowdCommands.RayHit> _hits = new List<CrowdCommands.RayHit>();
        private readonly LineRenderer[] _strands = new LineRenderer[2];
        private readonly Vector3[] _points = new Vector3[StrandPoints];
        private Arsenal _arsenal;
        private Material _inkMaterial;
        private LineRenderer _ink;
        private LineRenderer _body;
        private LineRenderer _core;
        private float _nextTick;
        private float _nextBlast;
        private float _nextSpark;
        private float _nextCutSound;
        private float _budget;
        private float _farCuts;
        private Vector3 _lastOrigin;
        private Vector3 _lastAlong;
        private Vector3 _originSpeed; // Cómo se mueve el rayo: de dónde sale (m/s) y hacia dónde va (por metro de largo).
        private Vector3 _alongSpeed;
        private float _strength;

        public static AmenBeam Create(Arsenal arsenal)
        {
            var beam = new GameObject("Amén").AddComponent<AmenBeam>();
            beam.transform.SetParent(arsenal.transform, false);
            beam._arsenal = arsenal;
            return beam;
        }

        public bool Lit { get; private set; }

        /// <summary>Metros de la vista a donde da el rayo.</summary>
        public float Reach { get; private set; } = Range;

        public void Set(bool lit)
        {
            if (lit && !Lit)
            {
                _arsenal.Sounds.PlagueShot();
                _budget = KillsAtOnce;
                _farCuts = 1f;
                _nextTick = 0f;
            }

            Lit = lit;
        }

        private void LateUpdate()
        {
            if (!Lit && _strength <= 0f)
            {
                return;
            }

            _strength = Mathf.MoveTowards(_strength, Lit ? 1f : 0f, Time.deltaTime * (Lit ? 14f : 8f));
            Transform eye = _arsenal.View.Eye;
            var ray = new Ray(eye.position, eye.forward);
            float reach = Reach = Prestige.SolidDistance(ray.origin, ray.direction, Range, out RaycastHit wall);
            Follow(ray);
            if (Lit)
            {
                _budget = Mathf.Min(_budget + KillsPerSecond * Time.deltaTime, KillsAtOnce);
                _farCuts = Mathf.Min(_farCuts + FarCutsPerSecond * Time.deltaTime, 3f);
                if (Time.time >= _nextTick)
                {
                    _nextTick = Time.time + Tick;
                    Burn(ray, reach);
                }

                if (reach < Range && Time.time >= _nextSpark)
                {
                    _nextSpark = Time.time + SparkEvery;
                    LabBolt.Hit(wall.point + wall.normal * 0.06f, Mathf.Clamp(reach * 0.05f, 0.45f, 1.3f));
                    PrestigeFx.Wisps(wall.point + wall.normal * 0.15f, 1, 0.1f, wall.normal * 0.9f + Vector3.up * 0.7f, 0.4f);
                }
            }

            Draw(_arsenal.View.Minigun.Muzzle, ray.GetPoint(reach));
        }

        /// <summary>Hacia dónde se está moviendo el rayo: por ahí corta.</summary>
        private void Follow(Ray ray)
        {
            if (_strength <= 0.1f || Time.deltaTime <= 0f) // Recién encendido: aún no viene de ningún sitio.
            {
                _originSpeed = _alongSpeed = Vector3.zero;
            }
            else
            {
                float k = 1f - Mathf.Exp(-30f * Time.deltaTime);
                _originSpeed = Vector3.Lerp(_originSpeed, (ray.origin - _lastOrigin) / Time.deltaTime, k);
                _alongSpeed = Vector3.Lerp(_alongSpeed, (ray.direction - _lastAlong) / Time.deltaTime, k);
            }

            _lastOrigin = ray.origin;
            _lastAlong = ray.direction;
        }

        /// <summary>
        /// Corta a uno por donde le da el rayo: la cabeza, el tronco, las piernas. Si el rayo va barriendo, el corte sigue su inclinación y se
        /// lleva todo lo que cruza a esa altura; si está quieto y le da a un lado, solo ese brazo o esa pierna. Lejos, cuando ya ha cortado a
        /// muchos, caen enteros.
        /// </summary>
        private bool Cut(Ray ray, CrowdCommands.RayHit hit, out Vector3 point)
        {
            // Dónde pasa el rayo junto al eje del cuerpo; muy en picado (a los pies de uno), poco después de entrar.
            Vector3 along = ray.direction;
            Vector3 feet = hit.Feet;
            var flat = new Vector3(along.x, 0f, along.z);
            Vector3 toBody = feet - ray.origin;
            float middle = flat.sqrMagnitude > 1e-4f ? Vector3.Dot(toBody, flat) / flat.sqrMagnitude : hit.Distance;
            Vector3 inside = ray.GetPoint(Mathf.Clamp(middle, hit.Distance, hit.Distance + 0.6f));
            float height = Mathf.Clamp(inside.y - feet.y, 0.12f * hit.Height, 0.93f * hit.Height);
            Vector3 right = Vector3.Cross(Vector3.up, flat).normalized;
            float aside = Vector3.Dot(inside - feet, right);
            point = feet + Vector3.up * height;

            if (hit.Distance > AlwaysCut && _farCuts < 1f)
            {
                return CrowdCommands.KillWithImpact(hit.Agent, point, along * Impulse + Vector3.up * 1.5f, massive: true);
            }

            Vector3 sweep = _originSpeed + _alongSpeed * hit.Distance;
            sweep -= along * Vector3.Dot(sweep, along);
            bool sweeping = sweep.sqrMagnitude > SweepSpeed * SweepSpeed;

            // Un corte, no un empujón: cae casi en el sitio, y lo de arriba resbala hacia donde va el rayo.
            Vector3 push = flat.normalized * 1.5f + Vector3.ClampMagnitude(new Vector3(sweep.x, 0f, sweep.z), 1.6f) + Vector3.up * 0.6f;
            bool killed;
            if (!sweeping && Mathf.Abs(aside) > GrazeShare * hit.Height)
            {
                point += right * (Mathf.Sign(aside) * GrazeShare * hit.Height);
                killed = CrowdCommands.KillWithSever(hit.Agent, point, push);
            }
            else
            {
                Vector3 normal = Vector3.Cross(along, sweeping ? sweep : right).normalized;
                normal = normal.y < 0f ? -normal : normal;
                normal.y = Mathf.Max(normal.y, 0.75f); // Tumbado: un corte casi vertical no cruza ninguna articulación.
                killed = CrowdCommands.KillWithSlash(hit.Agent, point, push, normal.normalized);
            }

            if (killed && hit.Distance > AlwaysCut)
            {
                _farCuts -= 1f;
            }

            return killed;
        }

        /// <summary>Caen los que toca, del más cercano al más lejano; los que no quepan en este golpe, en los siguientes.</summary>
        private void Burn(Ray ray, float reach)
        {
            float half = 0.5f * Prestige.Values.AmenWidth;
            CrowdCommands.PickAgentsAlongRay(ray, reach, _hits, width: half);
            int burnt = 0;
            float nearest = 0f;
            Vector3 blast = default;
            foreach (CrowdCommands.RayHit hit in _hits)
            {
                if (_budget < 1f)
                {
                    break;
                }

                if (!Cut(ray, hit, out Vector3 point))
                {
                    continue;
                }

                _budget -= 1f;
                if (burnt == 0)
                {
                    nearest = hit.Distance;
                }

                if (Random.Range(0, burnt + 1) == 0)
                {
                    blast = point;
                }

                if (burnt < 3)
                {
                    BloodStains.Instance?.Spray(point, ray.direction, 1f);
                    if (hit.Distance > 1.5f)
                    {
                        LabBolt.Hit(point, Mathf.Clamp(hit.Distance * 0.07f, 0.15f, 0.7f)); // De cerca, pequeño: taparía la vista.
                    }
                }

                burnt++;
            }

            if (burnt == 0)
            {
                return;
            }

            _arsenal.MarkHit();
            _arsenal.Sounds.BodyImpact(nearest);
            if (nearest < 25f && Time.time >= _nextCutSound)
            {
                _nextCutSound = Time.time + CutSoundEvery;
                _arsenal.Sounds.CutBody();
            }

            if (_arsenal.CursedLevel > 0 && Time.time >= _nextBlast)
            {
                _nextBlast = Time.time + BlastEvery;
                _arsenal.Blast(blast, Arsenal.CursedRadiusAt(_arsenal.CursedLevel), 6f, shot: true);
            }
        }

        // ------------------------------------------------------------ Cómo se ve

        private void Draw(Vector3 from, Vector3 to)
        {
            if (_body == null)
            {
                Build();
            }

            bool visible = _strength > 0.01f;
            _ink.enabled = _body.enabled = _core.enabled = _strands[0].enabled = _strands[1].enabled = visible;
            if (!visible)
            {
                return;
            }

            // Se apaga adelgazando, no transparentándose, como los demás rayos. Late un poco, pero no se mueve de su línea.
            float length = Mathf.Max(0.5f, Vector3.Distance(from, to));
            float width = Prestige.Values.AmenWidth * DrawnShare * _strength * (1f + 0.05f * Mathf.Sin(Time.time * 47f));
            float open = Mathf.Clamp(FullWidthAt / length, 0.02f, 0.98f);
            float full = Mathf.Lerp(NearWidth, 1f, length / FullWidthAt);
            var curve = new AnimationCurve(new Keyframe(0f, NearWidth, 0f, (full - NearWidth) / open), new Keyframe(open, full, (full - NearWidth) / open, 0f), new Keyframe(1f, full));
            Straight(_ink, from, to, open, width * 1.9f, curve);
            Straight(_body, from, to, open, width, curve);
            Straight(_core, from, to, open, width * 0.42f, curve);
            _inkMaterial.mainTextureOffset = new Vector2(-Mathf.Repeat(Time.time * 5f, 1f), 0f); // La tinta corre hacia delante.

            float strand = Mathf.Min(length, StrandLength);
            Vector3 along = (to - from) / length;
            Quaternion facing = Quaternion.LookRotation(along);
            for (int k = 0; k < _strands.Length; k++)
            {
                for (int i = 0; i < StrandPoints; i++)
                {
                    float distance = strand * i / (StrandPoints - 1f);
                    float angle = (distance / StrandTurn - Time.time * 2.6f + k * 0.5f) * Mathf.PI * 2f;
                    float radius = width * 0.95f * Mathf.Clamp01(0.3f + distance / 6f) * Mathf.Clamp01((strand - distance) / (0.6f * strand)); // Se cierran hacia la punta: enredadas en la mira, la tapaban.
                    _points[i] = from + along * distance + facing * new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * radius;
                }

                _strands[k].positionCount = StrandPoints;
                _strands[k].SetPositions(_points);
                _strands[k].widthMultiplier = width * 0.2f;
            }
        }

        private static void Straight(LineRenderer line, Vector3 from, Vector3 to, float open, float width, AnimationCurve curve)
        {
            line.widthCurve = curve;
            line.widthMultiplier = width;
            line.positionCount = 3;
            line.SetPosition(0, from);
            line.SetPosition(1, Vector3.Lerp(from, to, open));
            line.SetPosition(2, to);
        }

        private void Build()
        {
            _inkMaterial = InkFx.Painted("Amén: tinta", InkFx.Stroke);
            _inkMaterial.renderQueue = 3000;
            Material violet = Solid("Amén: violeta", 1.5f, 3001);
            _ink = Line("Tinta", _inkMaterial, Dark);
            _ink.textureMode = LineTextureMode.Tile;
            _ink.textureScale = new Vector2(0.25f, 1f);
            _body = Line("Violeta", violet, InkFx.ShadowViolet);
            _core = Line("Corazón", Solid("Amén: corazón", 2.4f, 3002), Core);
            for (int k = 0; k < _strands.Length; k++)
            {
                _strands[k] = Line("Hebra", violet, InkFx.ShadowViolet);
                _strands[k].widthCurve = new AnimationCurve(new Keyframe(0f, 0.4f), new Keyframe(0.25f, 1f), new Keyframe(0.7f, 1f), new Keyframe(1f, 0f));
            }
        }

        private static Material Solid(string name, float intensity, int queue)
        {
            Material material = InkFx.Additive(name, Texture2D.whiteTexture, intensity, true);
            material.SetFloat("_Additive", 0f);
            material.renderQueue = queue;
            return material;
        }

        private LineRenderer Line(string name, Material material, Color color)
        {
            var child = new GameObject(name);
            child.transform.SetParent(transform, false);
            var line = child.AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.textureMode = LineTextureMode.Stretch;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.startColor = line.endColor = color;
            return line;
        }
    }
}
