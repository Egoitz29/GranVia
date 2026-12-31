using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Las galas del arma cuya habilidad de prestigio se lleva puesta: encima del modelo de siempre van las piezas de
    /// Resources/Arsenal/&lt;Arma&gt;/&lt;Arma&gt;Prestige.fbx (Tools/Blender/create_arsenal_prestigio.py), su acero se oscurece y lo violeta late.
    /// Cada pieza se llama como la del arma de la que cuelga y, tras dos guiones bajos, su nombre (Launcher_Cylinder__Brasas): así va con
    /// ella en todas las tomas. Aquí se mueven las que tienen vida propia: las alas de la gárgola, los pistones de la trompeta, la aguja de la
    /// motosierra... Las que se llaman «Cuelga...» se balancean solas. Sin habilidad no se carga nada, y al quitársela el arma vuelve a ser la
    /// de siempre.
    /// </summary>
    internal sealed class PrestigeDress
    {
        /// <summary>Lo que separa, en el nombre de un adorno, la pieza de la que cuelga del suyo.</summary>
        internal const string Mark = "__";

        private const string Hanging = "Cuelga"; // Así empiezan los nombres de los colgantes.

        private const float Fade = 4.5f; // Lo deprisa que se apaga un fogonazo.
        private const float NeedleSweep = 243f; // Grados de la aguja, de parada a pasada de vueltas (como viene en el modelo).

        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        // Las armas se pintan después del brillo y sin comprimir: más emisión no da resplandor, solo quema las caras.
        private static readonly Color GlowRest = new Color(0.17f, 0.07f, 0.62f);
        private static readonly Color GlowFull = new Color(0.62f, 0.36f, 1.7f);
        private static readonly Color CoreRest = new Color(0.42f, 0.34f, 0.62f);
        private static readonly Color CoreFull = new Color(1f, 0.9f, 1.4f);

        /// <summary>Ejes en el espacio del arma: el de la esfera del velocímetro y el del báculo, que va inclinado.</summary>
        private static readonly Vector3 DialAxis = new Vector3(-0.46f, 0.72f, -0.52f);

        private static readonly Vector3 StaffAxis = new Vector3(0f, 0.9135f, 0.4067f);

        /// <summary>El del disco del agujero negro del lanzagranadas, que va ladeado, y el arriba del ojo de la pistola.</summary>
        private static readonly Vector3 DiscAxis = new Vector3(0.30f, 1f, -0.16f);

        private static readonly Vector3 EyeUp = new Vector3(0f, 0.972f, 0.236f);

        /// <summary>Qué pistones se hunden con cada granada (un bit cada uno): a la séptima, los tres.</summary>
        private static readonly int[] Fingering = { 1, 2, 4, 3, 6, 5, 7 };

        /// <summary>Las piezas que se mueven solas, en el orden en que las usa el método de su arma.</summary>
        private static readonly Dictionary<string, string[]> Moving = new Dictionary<string, string[]>
        {
            ["Pistol"] = new[] { "AlaDerecha", "AlaIzquierda", "Pupila" },
            ["Smg"] = new[] { "Cantor1", "Cantor2", "Cantor3" },
            ["Knife"] = new[] { "Sombras" },
            ["Chainsaw"] = new[] { "Aguja", "Mascota", "Fuego1", "Fuego2", "Fuego3", "Fuego4", "Fuego5", "Fuego6", "Luz1", "Luz2", "Luz3", "Luz4", "Luz5", "Luz6" },
            ["Launcher"] = new[]
            {
                "Remolino", "Bola", "Disco", "AlaDerecha", "AlaIzquierda", "Piston1", "Piston2", "Piston3",
                "Sello1", "Sello2", "Sello3", "Sello4", "Sello5", "Sello6", "Sello7",
            },
            ["Minigun"] = new[] { "Aureola", "Aureola2", "Llama1", "Llama2", "Llama3", "Llama4", "Llama5" },
            ["Plague"] = new[] { "Animas", "OjoIzquierdo", "OjoDerecho", "Esquirlas", "Alzados" },
        };

        /// <summary>De cada acero oscuro, el de siempre.</summary>
        private static readonly Dictionary<Material, Material> Plains = new Dictionary<Material, Material>();

        /// <summary>Un adorno, con la postura con la que viene en la pieza de la que cuelga.</summary>
        private sealed class Ornament
        {
            private readonly Transform _transform;
            private readonly Matrix4x4 _toHost; // Del espacio del arma (x derecha, y arriba, z delante) al de lo que lo sostiene.
            private readonly Quaternion _frame;
            private readonly Vector3 _position;
            private readonly Quaternion _rotation;
            private readonly Vector3 _scale;

            public Ornament(Transform transform, Matrix4x4 toHost)
            {
                _transform = transform;
                _toHost = toHost;
                _frame = toHost.rotation;
                _position = transform.localPosition;
                _rotation = transform.localRotation;
                _scale = transform.localScale;
            }

            /// <summary>Girado sobre su origen, con el giro dado en los ejes del arma.</summary>
            public void Turn(Quaternion turn) => _transform.localRotation = _frame * turn * Quaternion.Inverse(_frame) * _rotation;

            /// <summary>Corrido de su sitio, en metros y en los ejes del arma.</summary>
            public void Shift(Vector3 offset) => _transform.localPosition = _position + _toHost.MultiplyVector(offset);

            /// <summary>Mayor o menor que en el modelo; a cero, no se pinta.</summary>
            public void Size(float size)
            {
                bool seen = size > 0.02f;
                if (_transform.gameObject.activeSelf != seen)
                {
                    _transform.gameObject.SetActive(seen);
                }

                if (seen)
                {
                    _transform.localScale = _scale * size;
                }
            }
        }

        /// <summary>
        /// Lo que cuelga de una cadena o de un hilo: un péndulo con su freno, que tira hacia abajo y se queda atrás cuando el arma se mueve o
        /// se gira la vista. Se calcula visto desde la cámara: andando no se lo lleva el viento.
        /// </summary>
        private sealed class Pendant
        {
            private const float Weight = 8f;
            private const float Drag = 4.5f;
            private const float Carried = 0.8f; // Lo que la cámara se lleva consigo de su giro; con el giro entero, una vuelta rápida lo pondría boca arriba.
            private const float ScreenDown = 0.65f; // Cuánto de «abajo» es el de la pantalla. El resto es el de la calle: mirando al suelo se va hacia delante.

            private readonly Transform _transform;
            private readonly Quaternion _rest;
            private readonly Vector3 _hang; // De su origen a su centro, en los ejes de lo que lo sostiene.
            private readonly Vector3 _outward; // Hacia dónde queda libre, si cuelga pegado al arma; cero si nada le estorba.
            private readonly float _leash; // Lo más que se aparta de como viene en el modelo, en radianes.
            private Quaternion _sight;
            private Vector3 _tip; // Su centro, visto desde la cámara.
            private Vector3 _speed;
            private bool _loose;

            public Pendant(Transform transform, Vector3 hang, Vector3 outward, float leash)
            {
                _transform = transform;
                _rest = transform.localRotation;
                _hang = hang;
                _outward = outward;
                _leash = leash * Mathf.Deg2Rad;
            }

            /// <summary>Se para: al volver a sacar el arma empieza quieto.</summary>
            public void Still() => _loose = false;

            public void Step(Transform camera, float deltaTime)
            {
                Transform support = _transform.parent;
                Quaternion sight = Quaternion.Inverse(camera.rotation);
                Quaternion held = sight * support.rotation;
                Vector3 pivot = sight * (_transform.position - camera.position);
                Vector3 rest = sight * support.TransformVector(_hang);
                if (!_loose)
                {
                    _loose = true;
                    _sight = sight;
                    _tip = pivot + rest;
                    _speed = Vector3.zero;
                }

                if (deltaTime <= 0f)
                {
                    return;
                }

                float step = Mathf.Min(deltaTime, 1f / 30f);
                _tip = Quaternion.Slerp(Quaternion.identity, sight * Quaternion.Inverse(_sight), 1f - Carried) * _tip;
                Vector3 down = Vector3.Lerp(sight * Vector3.down, Vector3.down, ScreenDown).normalized;
                _speed = (_speed + down * (Weight * step)) * Mathf.Exp(-Drag * step);
                Vector3 reach = (_tip + _speed * step - pivot).normalized * rest.magnitude;
                Vector3 hang = Quaternion.Inverse(held) * Vector3.RotateTowards(rest, reach, _leash, 0f);
                float inside = Vector3.Dot(hang.normalized - _hang.normalized, _outward);
                if (inside < 0f) // Tropieza con el costado del arma.
                {
                    hang = (hang.normalized - _outward * inside).normalized * rest.magnitude;
                }

                Vector3 tip = pivot + held * hang;
                _speed = Vector3.ClampMagnitude((tip - _tip) / step, 2.5f);
                _tip = tip;
                _sight = sight;
                _transform.localRotation = Quaternion.FromToRotation(_hang, hang) * _rest;
            }
        }

        private readonly WeaponView _view;
        private readonly Quaternion _facing; // Del espacio del arma al del FBX, que llega mirando hacia atrás.
        private readonly List<Renderer> _pieces = new List<Renderer>();
        private readonly List<Pendant> _pendants = new List<Pendant>();
        private readonly List<(Renderer Part, Material[] Before)> _darkened = new List<(Renderer, Material[])>();
        private readonly float[] _voices = new float[3];
        private PrestigeSkill _worn;
        private WeaponRig _rig;
        private Ornament[] _moving;
        private Action<float> _animate;
        private Material _glow;
        private Material _core;
        private Material _darkSteel;
        private Material _darkSteelWorn;
        private bool _stowed = true;
        private float _clock;
        private float _energy; // 0 en reposo, 1 en pleno fogonazo.
        private float _angle;
        private float _counter; // Lo que gira al revés que lo demás.
        private float _revs;
        private Vector2 _gaze;
        private float _sinceShot = 100f;
        private int _shots;
        private bool _striking;
        private bool _away; // Las seis dagas del abanico han salido con la puñalada.
        private float _fan = 1f;

        public PrestigeDress(WeaponView view, bool backwards)
        {
            _view = view;
            _facing = backwards ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity;
        }

        /// <summary>El acero de siempre, si este es el oscurecido: las copias de sombra (el coro, las siete dagas) salen de él.</summary>
        public static Material Plain(Material material) => material != null && Plains.TryGetValue(material, out Material plain) ? plain : material;

        /// <summary>Ha disparado el arma que está en la mano.</summary>
        public void Shot(WeaponRig shown)
        {
            if (_rig == null || shown != _rig)
            {
                return;
            }

            _voices[_shots % _voices.Length] = 1f;
            _shots++;
            _sinceShot = 0f;
            _energy = Mathf.Max(_energy, 0.75f);
        }

        /// <summary>Cada fotograma, cuando los rigs ya han colocado sus piezas.</summary>
        public void Step(float deltaTime)
        {
            if (_worn != Prestige.Current)
            {
                _worn = Prestige.Current;
                WeaponRig rig = _view.RigOf(Prestige.WeaponOf(_worn).weapon);
                if (rig != _rig)
                {
                    TakeOff();
                    if (rig != null)
                    {
                        PutOn(rig);
                    }
                }
            }

            if (_rig == null)
            {
                return;
            }

            if (!_rig.Holder.gameObject.activeSelf)
            {
                _stowed = true;
                return;
            }

            if (_stowed) // Se enciende al sacarla.
            {
                _stowed = false;
                _energy = 1f;
                foreach (Pendant pendant in _pendants)
                {
                    pendant.Still();
                }
            }

            _clock += deltaTime;
            _sinceShot += deltaTime;
            _energy *= Mathf.Exp(-Fade * deltaTime);
            _animate?.Invoke(deltaTime);
            foreach (Pendant pendant in _pendants)
            {
                pendant.Step(_rig.Holder.parent, deltaTime);
            }

            float breath = 1f + 0.22f * Mathf.Sin(_clock * 2.6f);
            Shine(_glow, GlowRest * breath, GlowFull);
            Shine(_core, CoreRest * breath, CoreFull);
        }

        private void Shine(Material material, Color rest, Color full)
        {
            if (material != null) // No todas llevan los dos.
            {
                material.SetColor(EmissionColorId, Color.LerpUnclamped(rest, full, _energy));
            }
        }

        public void Dispose()
        {
            Plains.Clear();
            Object.Destroy(_darkSteel);
            Object.Destroy(_darkSteelWorn);
        }

        // ------------------------------------------------------------ Ponérselas y quitárselas

        private void PutOn(WeaponRig rig)
        {
            string path = $"Arsenal/{rig.Name}/{rig.Name}Prestige";
            var prefab = Resources.Load<GameObject>(path);
            GameObject model = _view.ModelOf(rig);
            if (!WeaponSurface.LowPoly || prefab == null || model == null)
            {
                Debug.LogWarning($"{nameof(PrestigeDress)}: falta Resources/{path}.fbx; el arma se queda como siempre.");
                return;
            }

            _rig = rig;
            _stowed = true;
            _shots = 0;
            _sinceShot = 100f;
            GameObject dress = Object.Instantiate(prefab);
            dress.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            _view.SetupMaterials(dress);
            var ornaments = new Dictionary<string, Ornament>();
            while (dress.transform.childCount > 0)
            {
                Hang(dress.transform.GetChild(0), dress.transform, model.transform, ornaments);
            }

            Object.Destroy(dress);
            _glow = _view.SharedMaterial("VioletGlow");
            _core = _view.SharedMaterial("VioletCore");
            Darken();

            _moving = Moving.TryGetValue(rig.Name, out string[] names) ? Array.ConvertAll(names, name => ornaments[name]) : null;
            _animate = rig switch
            {
                KnifeRig knife => deltaTime => Knife(knife, deltaTime),
                ScytheRig _ => _ => Scythe(),
                ChainsawRig saw => deltaTime => Chainsaw(saw, deltaTime),
                LauncherRig _ => Launcher,
                MinigunRig minigun => deltaTime => Minigun(minigun, deltaTime),
                PlagueRig staff => deltaTime => Plague(staff, deltaTime),
                GunRig gun when gun.Name == "Smg" => Smg,
                _ => Pistol,
            };
        }

        /// <summary>
        /// Cuelga un adorno de su pieza, en el mismo sitio que en el modelo. Se mide con los FBX, que están en reposo: la pieza de
        /// verdad puede estar en cualquier momento de una toma.
        /// </summary>
        private void Hang(Transform piece, Transform dress, Transform model, Dictionary<string, Ornament> ornaments)
        {
            string[] name = piece.name.Split(new[] { Mark }, 2, StringSplitOptions.None);
            Transform host = _rig.Piece(name[0]);
            Transform rest = FindBelow(model, name[0]);
            if (name.Length < 2 || host == null || rest == null)
            {
                Debug.LogWarning($"{nameof(PrestigeDress)}: «{piece.name}» no tiene de qué colgar.");
                piece.SetParent(null, false);
                Object.Destroy(piece.gameObject);
                return;
            }

            Matrix4x4 toHost = (model.worldToLocalMatrix * rest.localToWorldMatrix).inverse;
            Matrix4x4 place = toHost * dress.worldToLocalMatrix * piece.localToWorldMatrix;
            int layer = host.gameObject.layer; // La de los brazos. En otra saldría con la calle, y el arma se pinta después: la taparía.
            if (_rig is KnifeRig) // Al lado, no debajo: de esa pieza se hacen las copias de sombra (KnifeRig.CloneGhost).
            {
                Matrix4x4 own = Matrix4x4.TRS(host.localPosition, host.localRotation, host.localScale);
                toHost = own * toHost;
                place = own * place;
                host = host.parent;
            }

            piece.SetParent(host, false);
            piece.SetLocalPositionAndRotation(place.GetPosition(), place.rotation);
            piece.localScale = place.lossyScale;
            piece.gameObject.layer = layer;
            Matrix4x4 axes = toHost * Matrix4x4.Rotate(_facing);
            ornaments[name[1]] = new Ornament(piece, axes);
            if (name[1].StartsWith(Hanging, StringComparison.Ordinal) && piece.TryGetComponent(out MeshFilter shape))
            {
                // A las armas de fuego y a la motosierra les cuelga del costado izquierdo: hacia dentro está la chapa.
                bool beside = !(_rig is KnifeRig || _rig is ScytheRig || _rig is PlagueRig);
                _pendants.Add(new Pendant(piece, place.MultiplyVector(shape.sharedMesh.bounds.center), beside ? axes.MultiplyVector(Vector3.left).normalized : Vector3.zero,
                    _rig is MinigunRig ? 24f : 48f)); // El rosario tiene la aureola al lado.
            }

            if (piece.TryGetComponent(out Renderer renderer))
            {
                _pieces.Add(renderer);
                (_rig as KnifeRig)?.Cover(renderer, true);
            }
        }

        private void TakeOff()
        {
            if (_rig == null)
            {
                return;
            }

            foreach ((Renderer part, Material[] before) in _darkened)
            {
                if (part != null)
                {
                    part.sharedMaterials = before;
                }
            }

            foreach (Renderer piece in _pieces)
            {
                (_rig as KnifeRig)?.Cover(piece, false);
                Object.Destroy(piece.gameObject);
            }

            _darkened.Clear();
            _pieces.Clear();
            _pendants.Clear();
            _moving = null;
            _animate = null;
            _rig = null;
        }

        /// <summary>El acero de toda el arma, más oscuro: que resalten el latón, el hueso y lo violeta.</summary>
        private void Darken()
        {
            Material steel = _view.SharedMaterial("Steel");
            Material worn = _view.SharedMaterial("SteelWorn");
            if (_darkSteel == null)
            {
                _darkSteel = WeaponSurface.Create("DarkSteel");
                _darkSteelWorn = WeaponSurface.Create("DarkSteelWorn");
            }

            Plains[_darkSteel] = steel;
            Plains[_darkSteelWorn] = worn;
            foreach (Renderer part in _rig.Holder.GetComponentsInChildren<Renderer>(true))
            {
                Material[] before = part.sharedMaterials;
                Material[] after = part.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < after.Length; i++)
                {
                    if (after[i] != null && (after[i] == steel || after[i] == worn))
                    {
                        after[i] = after[i] == steel ? _darkSteel : _darkSteelWorn;
                        changed = true;
                    }
                }

                if (changed)
                {
                    part.sharedMaterials = after;
                    _darkened.Add((part, before));
                }
            }
        }

        private static Transform FindBelow(Transform root, string name)
        {
            foreach (Transform child in root)
            {
                Transform found = child.name == name ? child : FindBelow(child, name);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        // ------------------------------------------------------------ Lo que hace cada una

        /// <summary>Un aletazo con cada disparo; quietas, las alas respiran. Las dos seguidas en _moving, primero la derecha.</summary>
        private void Flap(int right, float strength)
        {
            float beat = _sinceShot < 1f ? Mathf.Exp(-6f * _sinceShot) * Mathf.Cos(_sinceShot * 17f) : 0f;
            float open = strength * beat + 3f * Mathf.Sin(_clock * 1.9f);
            _moving[right].Turn(Quaternion.AngleAxis(open, Vector3.forward));
            _moving[right + 1].Turn(Quaternion.AngleAxis(-open, Vector3.forward));
        }

        /// <summary>La gárgola aletea y el ojo de detrás mira a un lado y a otro; con cada disparo se le abre la pupila.</summary>
        private void Pistol(float deltaTime)
        {
            Flap(0, 32f);
            float glance = Mathf.Floor(_clock / 1.7f) * 3.7f;
            var look = new Vector2(Mathf.PerlinNoise(glance, 1.3f) - 0.5f, Mathf.PerlinNoise(glance, 8.9f) - 0.5f);
            _gaze = Vector2.Lerp(_gaze, _sinceShot < 0.6f ? Vector2.zero : Vector2.ClampMagnitude(look * 4f, 1f), 1f - Mathf.Exp(-18f * deltaTime));
            _moving[2].Shift(Vector3.right * (_gaze.x * 0.0015f) + EyeUp * (_gaze.y * 0.0019f));
            _moving[2].Size(1f + 0.45f * _energy);
        }

        /// <summary>El coro: cada bala la canta una calavera, por turnos.</summary>
        private void Smg(float deltaTime)
        {
            for (int i = 0; i < _voices.Length; i++)
            {
                _voices[i] = Mathf.MoveTowards(_voices[i], 0f, deltaTime * 5f);
                float note = Mathf.SmoothStep(0f, 1f, _voices[i]);
                _moving[i].Size(1f + 0.15f * note);
                _moving[i].Turn(Quaternion.Euler(11f * note, 5f * Mathf.Sin(_clock * 1.6f + i * 2.1f), 4f * Mathf.Sin(_clock * 1.3f + i * 1.4f)));
            }
        }

        /// <summary>Las seis dagas de la guarda salen con la puñalada, que son las sombras que lanza, y vuelven a brotar cuando puede darse otra.</summary>
        private void Knife(KnifeRig knife, float deltaTime)
        {
            bool striking = knife.IsStriking;
            if (_striking && !striking && knife.IsStabbing)
            {
                _away = true;
                _fan = 0f;
                _energy = 1f;
            }

            _striking = striking;
            _away &= knife.IsStabbing;
            if (!_away)
            {
                _fan = Mathf.MoveTowards(_fan, 1f, deltaTime / 0.22f);
            }

            _moving[0].Size(_fan < 1f ? WeaponRig.BackOut(_fan, 2.2f) : 1f + 0.025f * Mathf.Sin(_clock * 2.1f));
        }

        /// <summary>El filo violeta se enciende con cada tajo.</summary>
        private void Scythe()
        {
            bool striking = _view.IsSwinging;
            if (striking && !_striking)
            {
                _energy = 1f;
            }

            _striking = striking;
        }

        /// <summary>La aguja sigue al motor, las luces se encienden una a una y los escapes escupen fuego según lo que se le pise; el toro tiembla con él.</summary>
        private void Chainsaw(ChainsawRig saw, float deltaTime)
        {
            float revs = saw.Running ? Mathf.Lerp(0.3f, 1f, Mathf.Max(saw.Throttle, saw.StartRev)) : 0f;
            _revs = Mathf.Lerp(_revs, revs, 1f - Mathf.Exp(-9f * deltaTime));
            _energy = Mathf.Max(_energy, 0.45f * saw.Throttle);
            float shiver = 3f * _revs * Mathf.Sin(_clock * 71f);
            _moving[0].Turn(Quaternion.AngleAxis(shiver - NeedleSweep * (1f - _revs), DialAxis));
            _moving[1].Turn(Quaternion.Euler(1.1f * _revs * Mathf.Sin(_clock * 83f), 0f, 1.4f * _revs * Mathf.Sin(_clock * 67f)));
            for (int i = 0; i < 6; i++)
            {
                _moving[2 + i].Size(_revs * (0.7f + 0.7f * Mathf.PerlinNoise(_clock * 12f, i * 7.3f)));
                // A tope, todas parpadean.
                float lit = Mathf.Clamp01(_revs * 6.6f - i);
                _moving[8 + i].Size(_revs > 0.97f && Mathf.Repeat(_clock * 9f, 1f) < 0.4f ? 0.45f : 0.45f + 0.75f * lit);
            }
        }

        /// <summary>
        /// El agujero negro del cajón da vueltas y su disco, al revés. Con cada granada se hunden los pistones que tocan, la calavera aletea y
        /// se enciende otro de los siete sellos; tras la séptima, vuelta a empezar.
        /// </summary>
        private void Launcher(float deltaTime)
        {
            _angle = Mathf.Repeat(_angle + (42f + 640f * _energy) * deltaTime, 360f);
            _moving[0].Turn(Quaternion.AngleAxis(_angle, Vector3.right));
            _moving[1].Size(1f + 0.05f * Mathf.Sin(_clock * 2.3f) + 0.16f * _energy);
            _counter = Mathf.Repeat(_counter - (64f + 900f * _energy) * deltaTime, 360f);
            _moving[2].Turn(Quaternion.AngleAxis(_counter, DiscAxis));
            Flap(3, 20f);
            float press = 1f - Mathf.SmoothStep(0f, 1f, (_sinceShot - 0.1f) / 0.22f);
            int fingers = _shots > 0 ? Fingering[(_shots - 1) % Fingering.Length] : 0;
            for (int i = 0; i < 3; i++)
            {
                _moving[5 + i].Shift(Vector3.down * (0.0125f * press * ((fingers >> i) & 1)));
            }

            int last = (_shots + 6) % 7; // El de esta granada; antes de la primera no hay ninguno encendido.
            for (int i = 0; i < 7; i++)
            {
                float lit = _shots == 0 || i > last ? 0f : i < last ? 1f : WeaponRig.BackOut(Mathf.Clamp01(_sinceShot / 0.3f), 3f);
                _moving[8 + i].Size(0.5f + 0.75f * lit);
            }
        }

        /// <summary>La aureola gira despacio, y deprisa con los cañones o el láser; la menor, al revés. Los cirios tiemblan y con el láser se les va la llama.</summary>
        private void Minigun(MinigunRig minigun, float deltaTime)
        {
            float power = Mathf.Max(minigun.Spin, minigun.Heat);
            _energy = Mathf.Max(_energy, 0.8f * minigun.Heat);
            _angle = Mathf.Repeat(_angle + (9f + 210f * power) * deltaTime, 360f);
            _moving[0].Turn(Quaternion.AngleAxis(_angle, Vector3.forward));
            _counter = Mathf.Repeat(_counter - (16f + 330f * power) * deltaTime, 360f);
            _moving[1].Turn(Quaternion.AngleAxis(_counter, Vector3.forward));
            for (int i = 0; i < 5; i++)
            {
                float draught = Mathf.PerlinNoise(_clock * (2.2f + 5f * power), i * 3.9f) - 0.5f;
                _moving[2 + i].Turn(Quaternion.Euler(-26f * power + 22f * draught, 0f, 26f * (Mathf.PerlinNoise(i * 6.1f, _clock * 2.7f) - 0.5f)));
                _moving[2 + i].Size(0.82f + 0.45f * Mathf.PerlinNoise(_clock * 6.5f, i * 5.3f) + 0.35f * _energy);
            }
        }

        /// <summary>
        /// Las ánimas dan vueltas al cristal y, por fuera, las esquirlas al revés; los ojos arden y las manos de los que se levantan se
        /// estiran. Todo, más con cada rayo.
        /// </summary>
        private void Plague(PlagueRig staff, float deltaTime)
        {
            _energy = Mathf.Max(_energy, staff.Energy);
            _angle = Mathf.Repeat(_angle + (80f + 520f * _energy) * deltaTime, 360f);
            _moving[0].Turn(Quaternion.AngleAxis(_angle, StaffAxis));
            _moving[0].Shift(StaffAxis * (0.007f * Mathf.Sin(_clock * 2.1f)));
            for (int i = 1; i < 3; i++)
            {
                _moving[i].Size(0.85f + 0.35f * Mathf.PerlinNoise(_clock * 7f, i * 5.1f) + 0.55f * _energy);
            }

            _counter = Mathf.Repeat(_counter - (30f + 260f * _energy) * deltaTime, 360f);
            _moving[3].Turn(Quaternion.AngleAxis(_counter, StaffAxis));
            _moving[3].Shift(StaffAxis * (0.006f * Mathf.Sin(_clock * 1.3f + 1.7f)));
            _moving[4].Shift(StaffAxis * (0.0015f * Mathf.Sin(_clock * 1.1f) + 0.006f * _energy));
        }
    }
}
