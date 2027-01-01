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
    /// motosierra... Sin habilidad no se carga nada, y al quitársela el arma vuelve a ser la de siempre.
    /// </summary>
    internal sealed class PrestigeDress
    {
        /// <summary>Lo que separa, en el nombre de un adorno, la pieza de la que cuelga del suyo.</summary>
        internal const string Mark = "__";

        private const float Fade = 4.5f; // Lo deprisa que se apaga un fogonazo.
        internal const float NeedleSweep = 243f; // Grados de la aguja, de parada a pasada de vueltas (como viene en el modelo).
        private const float FoldedWing = -72f; // Grados que bajan las alas de la gárgola para quedarse pegadas a la corredera.
        private const float SunkFrame = 0.0032f; // Lo que se hunde el marco del agujero negro para quedarse a ras.

        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        // Las armas se pintan después del brillo y sin comprimir: más emisión no da resplandor, solo quema las caras.
        private static readonly Color GlowRest = new Color(0.17f, 0.07f, 0.62f);
        private static readonly Color GlowFull = new Color(0.62f, 0.36f, 1.7f);
        private static readonly Color CoreRest = new Color(0.42f, 0.34f, 0.62f);
        private static readonly Color CoreFull = new Color(1f, 0.9f, 1.4f);

        // Las fases de la luna y las venas del mástil de la guadaña: más encendidas que lo demás, que a la luz del día no se notaban.
        private static readonly Color ShaftRest = new Color(0.46f, 0.25f, 1.25f);
        private static readonly Color ShaftFull = new Color(0.85f, 0.55f, 2.1f);
        private static readonly Color ShaftCoreRest = new Color(0.8f, 0.68f, 1.15f);
        private static readonly Color ShaftCoreFull = new Color(1.3f, 1.15f, 1.8f);

        /// <summary>Ejes en el espacio del arma: el de la esfera del velocímetro y el del báculo, que va inclinado.</summary>
        internal static readonly Vector3 DialAxis = new Vector3(-0.46f, 0.72f, -0.52f);

        internal static readonly Vector3 StaffAxis = new Vector3(0f, 0.9135f, 0.4067f);

        /// <summary>Los del agujero negro del lanzagranadas: el del remolino, que gira tragando, y el del anillo, caído hacia fuera y hacia el jugador.</summary>
        internal static readonly Vector3 HoleAxis = Vector3.left;

        internal static readonly Vector3 DiscAxis = new Vector3(-0.06f, 1f, -0.16f);

        /// <summary>El arriba del ojo de la pistola.</summary>
        private static readonly Vector3 EyeUp = new Vector3(0f, 0.972f, 0.236f);

        /// <summary>Qué pistones se hunden con cada granada (un bit cada uno): a la séptima, los tres.</summary>
        private static readonly int[] Fingering = { 1, 2, 4, 3, 6, 5, 7 };

        /// <summary>Las piezas que se mueven solas, en el orden en que las usa el método de su arma.</summary>
        private static readonly Dictionary<string, string[]> Moving = new Dictionary<string, string[]>
        {
            ["Pistol"] = new[] { "AlaDerecha", "AlaIzquierda", "Pupila" },
            ["Smg"] = new[] { "Cantor1", "Cantor2", "Cantor3" },
            ["Knife"] = new[] { "Sombra1", "Sombra2", "Sombra3", "Sombra4", "Sombra5", "Sombra6" },
            ["Chainsaw"] = new[] { "Aguja", "Mascota", "Fuego1", "Fuego2", "Fuego3", "Fuego4", "Fuego5", "Fuego6", "Luz1", "Luz2", "Luz3", "Luz4", "Luz5", "Luz6" },
            ["Launcher"] = new[]
            {
                "Remolino", "Bola", "Disco", "AlaDerecha", "AlaIzquierda", "Piston1", "Piston2", "Piston3",
                "Sello1", "Sello2", "Sello3", "Sello4", "Sello5", "Sello6", "Sello7", "Marco",
            },
            ["Minigun"] = new[] { "Aureola", "Aureola2", "Luz1", "Luz2", "Luz3", "Luz4", "Luz5", "Alma1", "Alma2", "Alma3", "Alma4", "Alma5" },
            ["Plague"] = new[] { "Animas", "OjoIzquierdo", "OjoDerecho" },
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

        private readonly WeaponView _view;
        private readonly Quaternion _facing; // Del espacio del arma al del FBX, que llega mirando hacia atrás.
        private readonly List<Renderer> _pieces = new List<Renderer>();
        private readonly List<(Renderer Part, Material[] Before)> _darkened = new List<(Renderer, Material[])>();
        private readonly float[] _voices = new float[3];
        private PrestigeSkill _worn;
        private WeaponRig _rig;
        private Ornament[] _moving;
        private Action<float> _animate;
        private Material _glow;
        private Material _core;
        private Material _shaftGlow;
        private Material _shaftCore;
        private Material _darkSteel;
        private Material _darkSteelWorn;
        private bool _stowed = true;
        private float _clock;
        private float _energy; // 0 en reposo, 1 en pleno fogonazo.
        private float _angle;
        private float _counter; // Lo que gira al revés que lo demás.
        private float _gauge; // Lo que marcan las luces del alimentador de la minigun.
        private float _revs;
        private Vector2 _gaze;
        private float _sinceShot = 100f;
        private int _shots;
        private bool _striking;
        private bool _away; // Las seis dagas del lomo han salido con la puñalada.
        private float _out = 1f; // Cuánto han brotado las dagas o las ánimas.
        private float _folded; // Cuánto ha plegado las alas la gárgola, o lo cerrado que está el agujero negro.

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
            }

            _clock += deltaTime;
            _sinceShot += deltaTime;
            _energy *= Mathf.Exp(-Fade * deltaTime);
            _animate?.Invoke(deltaTime);
            float breath = 1f + 0.22f * Mathf.Sin(_clock * 2.6f);
            Shine(_glow, GlowRest * breath, GlowFull);
            Shine(_core, CoreRest * breath, CoreFull);
            Shine(_shaftGlow, ShaftRest * breath, ShaftFull);
            Shine(_shaftCore, ShaftCoreRest * breath, ShaftCoreFull);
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
            Object.Destroy(_shaftGlow);
            Object.Destroy(_shaftCore);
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
            LightShaft();

            _moving = Moving.TryGetValue(rig.Name, out string[] names) ? Array.ConvertAll(names, name => ornaments[name]) : null;
            _animate = rig switch
            {
                KnifeRig knife => deltaTime => Knife(knife, deltaTime),
                ScytheRig _ => _ => Scythe(),
                ChainsawRig saw => deltaTime => Chainsaw(saw, deltaTime),
                LauncherRig launcher => deltaTime => Launcher(launcher, deltaTime),
                MinigunRig minigun => deltaTime => Minigun(minigun, deltaTime),
                PlagueRig staff => deltaTime => Plague(staff, deltaTime),
                GunRig gun when gun.Name == "Smg" => Smg,
                GunRig gun => deltaTime => Pistol(gun, deltaTime),
                _ => null,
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
            ornaments[name[1]] = new Ornament(piece, toHost * Matrix4x4.Rotate(_facing));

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

            Object.Destroy(_shaftGlow);
            Object.Destroy(_shaftCore);
            _shaftGlow = _shaftCore = null;
            _darkened.Clear();
            _pieces.Clear();
            _moving = null;
            _animate = null;
            _rig = null;
        }

        /// <summary>Lo violeta del mástil de la guadaña va con su propio brillo. Las vendas de las empuñaduras son de otro material y se quedan igual.</summary>
        private void LightShaft()
        {
            foreach (Renderer piece in _pieces)
            {
                if (!piece.name.EndsWith(Mark + "Fases", StringComparison.Ordinal))
                {
                    continue;
                }

                _shaftGlow = new Material(_glow) { name = "Mástil: brasa" };
                _shaftCore = new Material(_core) { name = "Mástil: luna llena" };
                piece.sharedMaterials = Array.ConvertAll(piece.sharedMaterials, own => own == _glow ? _shaftGlow : own == _core ? _shaftCore : own);
            }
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

        /// <summary>Un aletazo con cada disparo; quietas, las alas respiran; con «folded» a uno, plegadas. Las dos seguidas en _moving, primero la derecha.</summary>
        private void Flap(int right, float strength, float folded = 0f)
        {
            float beat = _sinceShot < 1f ? Mathf.Exp(-6f * _sinceShot) * Mathf.Cos(_sinceShot * 17f) : 0f;
            float open = Mathf.LerpUnclamped(strength * beat + 3f * Mathf.Sin(_clock * 1.9f), FoldedWing, folded);
            for (int i = 0; i < 2; i++)
            {
                _moving[right + i].Turn(Quaternion.AngleAxis(i == 0 ? open : -open, Vector3.forward));
                _moving[right + i].Size(1f - 0.32f * folded);
            }
        }

        /// <summary>
        /// La gárgola aletea y el ojo de detrás mira a un lado y a otro; con cada disparo se le abre la pupila. Al recargar pliega las alas,
        /// que por ahí pasa la mano que tira de la corredera, y al acabar las abre de golpe.
        /// </summary>
        private void Pistol(GunRig gun, float deltaTime)
        {
            _folded = Mathf.MoveTowards(_folded, gun.IsReloading ? 1f : 0f, deltaTime / 0.26f);
            Flap(0, 32f, gun.IsReloading ? Mathf.SmoothStep(0f, 1f, _folded) : 1f - WeaponRig.BackOut(1f - _folded, 2.4f));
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
                _moving[i].Size(1f + 0.06f * note); // Poco: está dentro de su capilla.
                _moving[i].Turn(Quaternion.Euler(8f * note, 5f * Mathf.Sin(_clock * 1.6f + i * 2.1f), 4f * Mathf.Sin(_clock * 1.3f + i * 1.4f)));
            }
        }

        /// <summary>
        /// Las seis dagas del lomo salen a la vez con la puñalada, que son las sombras que lanza, y cuando puede darse otra vuelven a brotar una
        /// tras otra.
        /// </summary>
        private void Knife(KnifeRig knife, float deltaTime)
        {
            bool striking = knife.IsStriking;
            if (_striking && !striking && knife.IsStabbing)
            {
                _away = true;
                _out = 0f;
                _energy = 1f;
            }

            _striking = striking;
            _away &= knife.IsStabbing;
            if (!_away)
            {
                _out = Mathf.MoveTowards(_out, 1f, deltaTime / 0.34f);
            }

            for (int i = 0; i < 6; i++)
            {
                _moving[i].Size(_out < 1f ? WeaponRig.BackOut(Mathf.Clamp01(2f * _out - 0.2f * i), 2.2f) : 1f + 0.025f * Mathf.Sin(_clock * 2.1f - i * 0.7f));
            }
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
        /// El agujero negro del costado traga sin parar. Con cada granada se hunden los pistones que tocan, la calavera aletea y se enciende otro
        /// de los siete sellos; tras la séptima, vuelta a empezar. Al recargar se cierra, que la mano golpea ese costado para encajar el tambor:
        /// la bola y su anillo se meten dentro y el marco queda a ras. Al acabar vuelven a salir.
        /// </summary>
        private void Launcher(LauncherRig launcher, float deltaTime)
        {
            _folded = launcher.IsReloading
                ? Mathf.Max(_folded, Mathf.Clamp01(launcher.ReloadProgress * 5f)) // Cerrado antes de la primera granada, aunque se recargue muy deprisa.
                : Mathf.MoveTowards(_folded, 0f, deltaTime / 0.3f);
            float open = launcher.IsReloading ? 1f - Mathf.SmoothStep(0f, 1f, _folded) : WeaponRig.BackOut(1f - _folded, 1.2f);
            Vector3 sunk = Vector3.right * (SunkFrame * (1f - open));
            _angle = Mathf.Repeat(_angle + (42f + 640f * _energy) * deltaTime, 360f);
            _moving[0].Turn(Quaternion.AngleAxis(_angle, HoleAxis));
            _moving[1].Size(open * (1f + 0.05f * Mathf.Sin(_clock * 2.3f) + 0.16f * _energy));
            _counter = Mathf.Repeat(_counter - (64f + 900f * _energy) * deltaTime, 360f);
            _moving[2].Turn(Quaternion.AngleAxis(_counter, DiscAxis));
            _moving[2].Size(open);
            _moving[15].Shift(sunk);
            Flap(3, 20f);
            float press = 1f - Mathf.SmoothStep(0f, 1f, (_sinceShot - 0.1f) / 0.22f);
            int fingers = _shots > 0 ? Fingering[(_shots - 1) % Fingering.Length] : 0;
            for (int i = 0; i < 3; i++)
            {
                _moving[5 + i].Shift(Vector3.down * (0.0088f * press * ((fingers >> i) & 1)));
            }

            int last = (_shots + 6) % 7; // El de esta granada; antes de la primera no hay ninguno encendido.
            for (int i = 0; i < 7; i++)
            {
                float lit = _shots == 0 || i > last ? 0f : i < last ? 1f : WeaponRig.BackOut(Mathf.Clamp01(_sinceShot / 0.3f), 3f);
                _moving[8 + i].Size(0.5f + 0.75f * lit);
                _moving[8 + i].Shift(sunk);
            }
        }

        /// <summary>
        /// La aureola del tambor gira despacio, y deprisa con los cañones o el láser; la de delante, al revés. Las cinco almas del relicario y las
        /// cinco luces del alimentador se apagan según se gasta la caja; las luces, además, no lucen mientras no hay caja puesta.
        /// </summary>
        private void Minigun(MinigunRig minigun, float deltaTime)
        {
            float power = Mathf.Max(minigun.Spin, minigun.Glow);
            _energy = Mathf.Max(_energy, 0.8f * minigun.Glow);
            _angle = Mathf.Repeat(_angle + (9f + 210f * power) * deltaTime, 360f);
            _moving[0].Turn(Quaternion.AngleAxis(_angle, Vector3.forward));
            _counter = Mathf.Repeat(_counter - (16f + 330f * power) * deltaTime, 360f);
            _moving[1].Turn(Quaternion.AngleAxis(_counter, Vector3.forward));
            _gauge = Mathf.MoveTowards(_gauge, minigun.Fed, deltaTime * 4f);
            for (int i = 0; i < 5; i++)
            {
                float beat = 1f + 0.10f * minigun.Glow * Mathf.Sin(_clock * 31f - i * 1.3f);
                _moving[2 + i].Size(beat * Mathf.Clamp01(5f * _gauge - i));
                _moving[7 + i].Size(beat * Mathf.Clamp01(5f * minigun.Charge - i));
            }
        }

        /// <summary>
        /// Las ánimas dan vueltas al cristal por dentro de la garra y los ojos arden. Todo, más con cada rayo. Al sacarlo no salen hasta que
        /// la mano izquierda, que pasa justo por ahí, abre los dedos y enciende el cristal.
        /// </summary>
        private void Plague(PlagueRig staff, float deltaTime)
        {
            _energy = staff.Awake ? Mathf.Max(_energy, staff.Energy) : 0f;
            _out = staff.Awake ? Mathf.MoveTowards(_out, 1f, deltaTime / 0.4f) : 0f;
            float born = WeaponRig.BackOut(_out, 1.8f);
            _angle = Mathf.Repeat(_angle + (80f + 520f * _energy) * deltaTime, 360f);
            _moving[0].Turn(Quaternion.AngleAxis(_angle, StaffAxis));
            _moving[0].Shift(StaffAxis * (0.007f * Mathf.Sin(_clock * 2.1f)));
            _moving[0].Size(born);
            for (int i = 1; i < 3; i++)
            {
                _moving[i].Size(born * (0.85f + 0.35f * Mathf.PerlinNoise(_clock * 7f, i * 5.1f) + 0.55f * _energy));
            }
        }
    }
}
