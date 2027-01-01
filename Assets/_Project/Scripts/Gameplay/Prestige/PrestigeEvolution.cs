using System;
using System.Collections.Generic;
using GranVia.Gameplay.Upgrades;
using GranVia.Gameplay.Upgrades.Tree;
using UnityEngine;
using Random = System.Random;

namespace GranVia.Gameplay
{
    /// <summary>
    /// El arma elegida en el menú de prestigio, en su página. La ficha del dial vuela y crece hasta ser un pergamino, la tinta del icono se vuelve el arma
    /// de siempre, y otra vez tinta: le trepa, las piezas de prestigio le brotan por debajo, se inunda la página y un tajo de guadaña la limpia y deja el
    /// arma ya cambiada, con el acero oscuro, el hueso y las luces violetas. Después se queda con sus piezas vivas, y se puede girar. Son los modelos del
    /// juego: Arsenal/&lt;Arma&gt;/&lt;Arma&gt;Toon y Arsenal/&lt;Arma&gt;/&lt;Arma&gt;Prestige. Lo pinta <see cref="PrestigeStage"/>.
    /// </summary>
    internal sealed class PrestigeEvolution
    {
        // Los momentos, en segundos desde que la página está en su sitio.
        private const float Formed = 0.32f; // El icono ya es el arma, en tinta.
        private const float Colored = 0.62f; // Ya tiene sus colores.
        private const float Climb = 1.15f; // La tinta empieza a trepar.
        private const float Sprout = 1.66f; // Tapada: brota la primera pieza.
        private const float Sprouted = 2.44f; // Ha brotado la última, y la página se inunda.
        private const float Cut = 2.80f; // El tajo.
        private const float Calm = 3.90f; // Se queda quieta: ya ha acabado.

        private const float FlySeconds = 0.38f; // Lo que tarda la ficha en llegar y ser página.
        private const float RewindSeconds = 0.22f; // Para verlo otra vez, la tinta la tapa de golpe.
        private const float AgainPace = 1.35f; // Lo rápido que va si ya se ha visto.
        private const float ClearSeconds = 0.55f; // Lo que tarda el tajo en limpiar la página.
        private const float SlashSeconds = 0.42f;
        private const float WeaponWidth = 2.45f;
        private const float WeaponHeight = 1.30f;
        private const float IconShare = 0.6f; // Lo que ocupa el icono en su ficha, como en el árbol.
        private const float IconWidth = 1.24f; // Y en la página, en unidades.

        // El tajo: un arco ancho que cruza la página de arriba a la derecha a abajo a la izquierda.
        private const float CutDegrees = -24f; // Hacia dónde mira su lomo, desde arriba y en el sentido del reloj.
        private const float CutRadius = 2.9f;
        private const float CutHalf = 32f; // Medio arco, en grados.
        private static readonly Vector2 CutWay = new Vector2(Mathf.Sin(CutDegrees * Mathf.Deg2Rad), Mathf.Cos(CutDegrees * Mathf.Deg2Rad));

        private const int MaxDrops = 90;

        private static readonly Color TileRim = new Color(0.13f, 0.10f, 0.09f);
        private static readonly Color PageRim = new Color(0.20f, 0.15f, 0.13f);

        /// <summary>El violeta de la tinta sobre el pergamino, el de la ficha del árbol.</summary>
        public static readonly Color VioletInk = new Color(0.294f, 0.184f, 0.561f);

        /// <summary>
        /// Cómo se enseña cada arma: girada sobre su vertical, inclinada hacia quien mira y ladeada en la página. Recién salida de su icono está de perfil,
        /// plana y mirando hacia donde mira él.
        /// </summary>
        private sealed class Stance
        {
            public readonly string Name;
            public readonly float Zoom;
            public readonly Quaternion Pose, Flat;
            public readonly Vector2 Shift; // En unidades: a algunas, lo que ocupan no les da su centro.

            public Stance(string name, float yaw, float pitch, float roll, float zoom, float flatYaw, float flatRoll, Vector2 shift = default)
            {
                Name = name;
                Shift = shift;
                Zoom = zoom;
                Pose = Turned(yaw, pitch, roll);
                Flat = Turned(flatYaw, 0f, flatRoll);
            }

            private static Quaternion Turned(float yaw, float pitch, float roll) =>
                Quaternion.AngleAxis(roll, Vector3.forward) * Quaternion.AngleAxis(pitch, Vector3.right) * Quaternion.AngleAxis(yaw, Vector3.up);
        }

        /// <summary>En el orden del dial.</summary>
        private static readonly Stance[] Stances =
        {
            new Stance("Knife", 72f, 14f, -62f, 1f, 90f, 45f),
            new Stance("Pistol", 64f, 16f, 0f, 1f, 90f, 0f),
            new Stance("Smg", 66f, 16f, 4f, 0.93f, 90f, 0f),
            new Stance("Chainsaw", 66f, 18f, 4f, 1f, 90f, 0f),
            new Stance("Scythe", 22f, 8f, 58f, 1.30f, 180f, 39f, new Vector2(-0.10f, -0.13f)),
            new Stance("Launcher", 64f, 18f, 4f, 1f, 90f, 0f),
            new Stance("Plague", 30f, 10f, 56f, 1.38f, 0f, 56f),
            new Stance("Minigun", 64f, 18f, 4f, 1f, 90f, 0f),
        };

        /// <summary>Un arma, con sus dos modelos.</summary>
        private sealed class Actor
        {
            public int Arm;
            public PrestigeModel Plain, Gala;
            public Matrix4x4 Rest; // Del modelo a la página: centrada en el origen, en su postura y a su tamaño.
            public Quaternion Flat; // Lo que hay que girarla para verla como en su icono.
            public Vector3 Half; // Medio tamaño ya en su postura.
            public float[] Sprouts; // Cuándo brota cada pieza de prestigio.
            public string[] Names; // Cómo se llama cada una, sin la parte del arma en la que va: dice cómo se mueve.
        }

        /// <summary>Una gota de tinta en vuelo, en unidades desde el centro del arma.</summary>
        private struct Drop
        {
            public Vector2 Spot, Speed;
            public float Radius, Age, Life;
        }

        private readonly PrestigeStage _stage;
        private readonly Actor[] _actors = new Actor[PrestigeDialView.Arms];
        private readonly Random _random = new Random(7);
        private readonly List<Drop> _drops = new List<Drop>(MaxDrops);
        private readonly bool[] _seen = new bool[PrestigeDialView.Arms];
        private ResourceRequest _plainRequest, _galaRequest;
        private int _prepared;
        private Actor _actor; // La de la página.
        private Actor _next; // La de la ficha que viene volando.
        private float _fly;
        private Vector2 _from; // De dónde sale la ficha, en píxeles...
        private float _fromSize; // ...lo que mide...
        private Color _fromFace; // ...y de qué color es.
        private float _rewind;
        private float _time; // Lo que lleva la evolución.
        private float _pace = 1f;
        private bool _evolves;
        private bool _standing; // Se repite: ya está en su postura, sin salir del icono.
        private float _clock;
        private float _pageSeconds;
        private float _swell, _swellSpeed; // El empujón de cada pieza que brota.
        private Vector3 _knock, _knockSpeed;
        private Vector2 _jolt, _joltSpeed; // El de la página entera, en puntos.
        private float _denied;
        private float _energy; // Como en PrestigeDress: 0 en reposo, 1 en pleno fogonazo.
        private float _angle, _counter;
        private float _flourish = 10f; // Lo que hace que se compró.
        private Vector2 _turn, _turnSpeed; // Lo que la ha girado quien mira.
        private float _untouched = 10f;
        private Rect _page;
        private Vector2 _hero;
        private float _pixels = 300f;

        /// <summary>Los sonidos del menú que lo abre.</summary>
        public TreeAudio Audio;

        /// <summary>El arma que ya se ha comprado: su página lleva el sello.</summary>
        public int Sealed = -1;

        private float _sealed = 10f; // Hace cuánto que se estampó.

        public PrestigeEvolution(PrestigeStage stage) => _stage = stage;

        /// <summary>El arma de la página, o -1 si aún no hay página.</summary>
        public int Arm => _actor != null ? _actor.Arm : -1;

        /// <summary>Hace cuánto que esa página está en su sitio, en segundos.</summary>
        public float PageSeconds => _pageSeconds;

        /// <summary>Sigue evolucionando: el clic la acaba de golpe.</summary>
        public bool Busy => _next != null || _rewind > 0f || (_evolves && _time < Calm - 0.45f);

        /// <summary>Cuánto lleva cambiada el arma: 0 antes del tajo, 1 cuando ya es la de prestigio.</summary>
        public float Changed => _actor == null ? 0f : _evolves ? Mathf.Clamp01((_time - Cut) / 0.45f) : 1f;

        /// <summary>A dónde mira la calavera mientras pasa.</summary>
        public Vector2 Hero => _next != null ? CardCenter() : _hero;

        /// <summary>Dónde va el sello, en píxeles: a la derecha del título.</summary>
        public Vector2 SealCenter => new Vector2(_page.xMax - 104f * HudPainter.Unit, _page.y + 556f * HudPainter.Unit);

        /// <summary>Dónde va la página, el centro del arma y lo que mide una unidad, en píxeles.</summary>
        public void Place(Rect page, Vector2 weapon, float pixels)
        {
            _page = page;
            _hero = weapon;
            _pixels = pixels;
        }

        /// <summary>Lo que mide una unidad para que el arma quepa en ese ancho, sin pasar de <paramref name="most"/>.</summary>
        public static float Fitting(float width, float most) => Mathf.Min(most, width / WeaponWidth);

        // ------------------------------------------------------------ Elegir

        /// <summary>En cada fotograma: va trayendo las armas del disco en segundo plano, para que al elegir una no haya tirón. Cierto cuando ya están todas.</summary>
        public bool Prepare()
        {
            if (_prepared >= PrestigeDialView.Arms)
            {
                return true;
            }

            _plainRequest ??= Resources.LoadAsync<GameObject>(PlainPath(Stances[_prepared].Name));
            _galaRequest ??= Resources.LoadAsync<GameObject>(GalaPath(Stances[_prepared].Name));
            if (_plainRequest.isDone && _galaRequest.isDone)
            {
                Find(_prepared++);
                _plainRequest = _galaRequest = null;
            }

            return false;
        }

        /// <summary>Las piezas de esa arma, sin más, para <see cref="PrestigeStage.Rehearse(Action)"/>.</summary>
        public void DrawPieces(int arm)
        {
            foreach (PrestigeModel.Piece piece in Find(arm).Plain.Pieces)
            {
                _stage.Draw(piece, Matrix4x4.identity, false, 1f, 0f);
            }

            foreach (PrestigeModel.Piece piece in Find(arm).Gala.Pieces)
            {
                _stage.Draw(piece, Matrix4x4.identity, false, 1f, 0f);
            }
        }

        /// <summary>Todas las mallas.</summary>
        public IEnumerable<Mesh> Meshes()
        {
            for (int i = 0; i < PrestigeDialView.Arms; i++)
            {
                foreach (PrestigeModel.Piece piece in Find(i).Plain.Pieces)
                {
                    yield return piece.Mesh;
                }

                foreach (PrestigeModel.Piece piece in Find(i).Gala.Pieces)
                {
                    yield return piece.Mesh;
                }
            }
        }

        private static string PlainPath(string name) => $"Arsenal/{name}/{name}{(name == "Pistol" ? "ToonAnim" : "Toon")}";

        private static string GalaPath(string name) => $"Arsenal/{name}/{name}Prestige";

        /// <summary>Su ficha sale volando de <paramref name="from"/>, del tamaño <paramref name="size"/> y ese color, hacia la página, y allí evoluciona.</summary>
        public void Show(int arm, Vector2 from, float size, Color face)
        {
            _next = Find(arm);
            _fly = 0f;
            _from = from;
            _fromSize = size;
            _fromFace = face;
            _rewind = 0f;
        }

        /// <summary>Su página, ya abierta y con el arma evolucionada.</summary>
        public void Settle(int arm)
        {
            _next = Find(arm);
            Enter(false);
            _pageSeconds = 10f;
        }

        /// <summary>Otra vez, con la misma arma.</summary>
        public void Again()
        {
            if (_actor != null && !Busy)
            {
                _rewind = RewindSeconds;
                _evolves = true;
                _time = Calm;
                _turnSpeed = Vector2.zero;
                _untouched = 10f;
                Audio?.InkClimb();
            }
        }

        /// <summary>Directa al tajo.</summary>
        public void Skip()
        {
            if (_next != null)
            {
                Enter(true);
            }

            if (_rewind > 0f || (_evolves && _time < Cut - 0.05f))
            {
                _rewind = 0f;
                _time = Cut - 0.05f;
            }
        }

        /// <summary>No se puede: la página dice que no con la cabeza.</summary>
        public void Deny() => _denied = 1f;

        /// <summary>Le cae el sello de haberla comprado.</summary>
        public void Stamp(int arm)
        {
            Sealed = arm;
            _sealed = 0f;
            _flourish = 0f;
            _energy = 1f;
            _joltSpeed += new Vector2(-60f, 260f);
            _knockSpeed += new Vector3(150f, 60f, -110f);
        }

        /// <summary>Quien mira la gira, en píxeles de arrastre.</summary>
        public void Spin(Vector2 pixels)
        {
            _turnSpeed = Vector2.zero;
            _turn += new Vector2(pixels.x, pixels.y) * (0.36f / HudPainter.Unit);
            _turn.y = Mathf.Clamp(_turn.y, -55f, 55f);
            _untouched = 0f;
        }

        private Actor Find(int arm)
        {
            if (_actors[arm] != null)
            {
                return _actors[arm];
            }

            Stance stance = Stances[arm];
            string name = stance.Name;
            int Tone(string material) => PrestigeStage.ToneOf(name != "Scythe" ? material : material == "Ember" ? "Rune" : material == "Wrap" ? "VioletWrap" : material);
            bool Keep(string piece) => !piece.Contains("_Hand") && !piece.Contains("Blood") && !piece.Contains("_Shell") && !piece.Contains("_Rope");
            var actor = new Actor
            {
                Arm = arm,
                Plain = PrestigeModel.Load(PlainPath(name), Keep, Tone),
                Gala = PrestigeModel.Load(GalaPath(name), null, Tone),
                Flat = stance.Flat * Quaternion.Inverse(stance.Pose),
            };
            actor.Names = Array.ConvertAll(actor.Gala.Pieces, piece => piece.Name.Substring(piece.Name.IndexOf(PrestigeDress.Mark, StringComparison.Ordinal) + PrestigeDress.Mark.Length));
            Fit(actor, stance);
            Order(actor);
            return _actors[arm] = actor;
        }

        /// <summary>En su postura, centrada y del tamaño que cabe, con las piezas de prestigio puestas: así no salta al evolucionar.</summary>
        private static void Fit(Actor actor, Stance stance)
        {
            Matrix4x4 pose = Matrix4x4.Rotate(stance.Pose) * PrestigeStage.Mirror;
            Vector3 low = Vector3.one * 1e6f, high = -low;
            foreach (PrestigeModel model in new[] { actor.Plain, actor.Gala })
            {
                foreach (PrestigeModel.Piece piece in model.Pieces)
                {
                    Bounds box = piece.Mesh.bounds;
                    Matrix4x4 place = pose * piece.Place;
                    for (int i = 0; i < 8; i++)
                    {
                        var corner = new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f);
                        Vector3 spot = place.MultiplyPoint3x4(box.center + Vector3.Scale(box.extents, corner));
                        low = Vector3.Min(low, spot);
                        high = Vector3.Max(high, spot);
                    }
                }
            }

            Vector3 size = high - low;
            float scale = Mathf.Min(WeaponWidth / Mathf.Max(0.01f, size.x), WeaponHeight / Mathf.Max(0.01f, size.y)) * stance.Zoom;
            actor.Rest = Matrix4x4.Translate(stance.Shift) * Matrix4x4.Scale(Vector3.one * scale) * Matrix4x4.Translate(-0.5f * (low + high)) * pose;
            actor.Half = 0.5f * scale * size;
        }

        /// <summary>Brotan de un lado a otro del arma, las últimas más seguidas.</summary>
        private static void Order(Actor actor)
        {
            PrestigeModel.Piece[] pieces = actor.Gala.Pieces;
            int count = pieces.Length;
            var order = new int[count];
            var across = new float[count];
            for (int i = 0; i < count; i++)
            {
                order[i] = i;
                across[i] = -actor.Rest.MultiplyPoint3x4(pieces[i].Center).x + 0.35f * Mathf.Sin(i * 12.9f);
            }

            Array.Sort(across, order);
            actor.Sprouts = new float[count];
            for (int i = 0; i < count; i++)
            {
                float k = count > 1 ? (float)i / (count - 1) : 0f;
                actor.Sprouts[order[i]] = Mathf.Lerp(Sprout, Sprouted, 1f - Mathf.Pow(1f - k, 1.35f));
            }
        }

        /// <summary>La ficha ya es la página.</summary>
        private void Enter(bool evolves)
        {
            _actor = _next;
            _next = null;
            _evolves = evolves;
            _standing = !evolves;
            _pageSeconds = 0f;
            _drops.Clear();
            _turn = _turnSpeed = Vector2.zero;
            _swell = _swellSpeed = 0f;
            _energy = 0f;
            _flourish = 10f;
            _sealed = 10f;
            _denied = 0f;
            Start(0f);
            if (evolves)
            {
                _joltSpeed = new Vector2(0f, 120f);
                Audio?.InkRise();
            }
        }

        private void Start(float time)
        {
            _time = time;
            _pace = _seen[_actor.Arm] ? AgainPace : 1f;
            _seen[_actor.Arm] |= _evolves;
        }

        // ------------------------------------------------------------ El tiempo

        public void Step(float deltaTime)
        {
            _clock += deltaTime;
            _pageSeconds += deltaTime;
            _flourish += deltaTime;
            _sealed += deltaTime;
            if (_next != null)
            {
                _fly += deltaTime / FlySeconds;
                if (_fly >= 1f)
                {
                    Enter(true);
                }
            }
            else if (_rewind > 0f)
            {
                _rewind -= deltaTime;
                if (_rewind <= 0f) // Tapada del todo: es la de siempre otra vez.
                {
                    _standing = true;
                    Start(Formed);
                    _swellSpeed += 2.2f;
                }
            }
            else
            {
                float before = _time;
                _time += deltaTime * (_evolves ? _pace : 1f);
                if (_actor != null && _evolves)
                {
                    StepEvolution(before);
                }
            }

            _energy *= Mathf.Exp(-1.5f * deltaTime);
            _denied = Mathf.MoveTowards(_denied, 0f, deltaTime * MenuStyle.DeniedRate);
            PrestigeDialView.Spring(ref _swell, ref _swellSpeed, 0f, 26f, 0.36f, deltaTime);
            PrestigeDialView.Spring(ref _jolt.x, ref _joltSpeed.x, 0f, 34f, 0.42f, deltaTime);
            PrestigeDialView.Spring(ref _jolt.y, ref _joltSpeed.y, 0f, 34f, 0.42f, deltaTime);
            PrestigeDialView.Spring(ref _knock.x, ref _knockSpeed.x, 0f, 21f, 0.30f, deltaTime);
            PrestigeDialView.Spring(ref _knock.y, ref _knockSpeed.y, 0f, 23f, 0.30f, deltaTime);
            PrestigeDialView.Spring(ref _knock.z, ref _knockSpeed.z, 0f, 19f, 0.30f, deltaTime);
            _untouched += deltaTime;
            if (_untouched > 1.6f) // Vuelve sola a su sitio, por el camino corto.
            {
                _turn.x = Mathf.DeltaAngle(0f, _turn.x);
                PrestigeDialView.Spring(ref _turn.x, ref _turnSpeed.x, 0f, 2.6f, 0.9f, deltaTime);
                PrestigeDialView.Spring(ref _turn.y, ref _turnSpeed.y, 0f, 2.6f, 0.9f, deltaTime);
            }

            StepDrops(deltaTime);
            _angle = Mathf.Repeat(_angle + (40f + 620f * _energy) * deltaTime, 360f);
            _counter = Mathf.Repeat(_counter - (58f + 800f * _energy) * deltaTime, 360f);
        }

        private bool Passed(float before, float moment) => before < moment && _time >= moment;

        private void StepEvolution(float before)
        {
            if (Passed(before, Climb - 0.05f))
            {
                Audio?.InkClimb();
            }

            float[] sprouts = _actor.Sprouts;
            int now = 0;
            float last = -1f;
            for (int i = 0; i < sprouts.Length; i++)
            {
                if (_time < sprouts[i])
                {
                    continue;
                }

                now++;
                if (before >= sprouts[i])
                {
                    continue;
                }

                Vector2 spot = _actor.Rest.MultiplyPoint3x4(_actor.Gala.Pieces[i].Center);
                if (sprouts[i] - last > 0.03f) // Las que salen juntas dan un solo golpe.
                {
                    last = sprouts[i];
                    _swellSpeed += 1.25f;
                    _knockSpeed += new Vector3(Roll(-60f, 60f), Roll(-80f, 80f), -spot.x * 110f);
                    Audio?.InkSprout((float)now / sprouts.Length);
                }

                Spray(spot, sprouts.Length > 12 ? 2 : 4);
            }

            if (Passed(before, Cut - TreeAudio.HoldSeconds * _pace))
            {
                Audio?.InkHold();
            }

            if (Passed(before, Cut))
            {
                Slash();
            }
        }

        /// <summary>El tajo: la tinta sale despedida a los dos lados.</summary>
        private void Slash()
        {
            _energy = 1f;
            _swell = -0.05f;
            _swellSpeed = 5.2f;
            _knockSpeed = new Vector3(0f, 0f, 140f);
            _joltSpeed += new Vector2(-190f, 110f);
            _drops.Clear();
            for (int i = 0; i < 30; i++)
            {
                float angle = (CutDegrees + Roll(-0.72f, 0.72f) * CutHalf) * Mathf.Deg2Rad;
                var way = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
                float side = i % 2 == 0 ? 1f : -1f, near = Roll(0f, 0.25f);
                Add(new Drop
                {
                    Spot = CutRadius * (way - CutWay) + side * near * way,
                    Speed = side * Roll(0.9f, 4.6f) * way + new Vector2(Roll(-1.4f, 0.5f), Roll(0.2f, 1.6f)),
                    Radius = Roll(0.008f, 0.026f) * (i % 9 == 0 ? 1.8f : 1f),
                    Life = Roll(0.18f, 0.45f),
                });
            }

            Audio?.InkBurst();
        }

        /// <summary>Lo que salpica una pieza al brotar.</summary>
        private void Spray(Vector2 from, int count)
        {
            Vector2 way = from.sqrMagnitude > 1e-4f ? from.normalized : Vector2.up;
            for (int i = 0; i < count; i++)
            {
                float angle = Roll(0f, 6.2832f);
                Add(new Drop
                {
                    Spot = from + 0.12f * way,
                    Speed = (way + 0.8f * new Vector2(Mathf.Cos(angle), Mathf.Sin(angle))) * Roll(0.7f, 1.9f) + 0.5f * Vector2.up,
                    Radius = Roll(0.007f, 0.018f),
                    Life = Roll(0.25f, 0.5f),
                });
            }
        }

        private void Add(in Drop drop)
        {
            if (_drops.Count < MaxDrops)
            {
                _drops.Add(drop);
            }
        }

        private void StepDrops(float deltaTime)
        {
            for (int i = _drops.Count - 1; i >= 0; i--)
            {
                Drop drop = _drops[i];
                drop.Age += deltaTime;
                drop.Speed.y -= 4.6f * deltaTime;
                drop.Speed *= Mathf.Exp(-0.9f * deltaTime);
                drop.Spot += drop.Speed * deltaTime;
                _drops[i] = drop;
                if (drop.Age >= drop.Life)
                {
                    _drops.RemoveAt(i);
                }
            }
        }

        private float Roll(float from, float to) => from + (to - from) * (float)_random.NextDouble();

        // ------------------------------------------------------------ El arma, en su imagen

        /// <summary>El arma de la página en este fotograma. En LateUpdate, con todo ya en su sitio.</summary>
        public void Draw()
        {
            if (_actor == null)
            {
                return;
            }

            bool rewinding = _rewind > 0f;
            float since = _evolves ? _time - Cut : 10f;
            bool spent = _evolves && !rewinding && since < 0f;
            float covering = spent ? Mathf.InverseLerp(Climb, Sprout, _time) : 0f, squeeze = spent ? Mathf.Clamp01((_time - Sprouted) / (Cut - Sprouted)) : 0f;
            float risen = !_standing ? WeaponRig.BackOut(Mathf.Clamp01((_time - Formed - 0.04f) / (Colored + 0.16f - Formed)), 1.3f) : 1f; // De perfil a su postura: el dibujo cobra cuerpo.
            float fear = 0.006f * covering + 0.010f * squeeze; // Tiembla cada vez más.
            float whirl = (since >= 0f && !rewinding ? 1f - Mathf.Pow(1f - Mathf.Clamp01(since / 1.05f), 3.2f) : 0f) * 360f + (1f - Mathf.Pow(1f - Mathf.Clamp01(_flourish / 1.1f), 3f)) * 360f;
            float calm = Mathf.Clamp01((_evolves ? _time - Colored : _time + 1f) / 0.8f) * (1f - covering * (spent ? 0.7f : 0f));
            Quaternion turned = Quaternion.Euler(
                _knock.x + _turn.y + calm * 2.5f * Mathf.Sin(0.83f * _clock),
                _knock.y + _turn.x + whirl + calm * 8f * Mathf.Sin(0.61f * _clock),
                _knock.z + calm * 1.2f * Mathf.Sin(0.97f * _clock)) * Quaternion.SlerpUnclamped(_actor.Flat, Quaternion.identity, risen);
            var spot = new Vector3(Mathf.Sin(_clock * 91f) * fear, Mathf.Sin(_clock * 77f + 1f) * fear + 0.014f * calm * Mathf.Sin(1.27f * _clock), 0f);
            float size = (1f + _swell) * (1f - 0.07f * squeeze * squeeze);
            Matrix4x4 space = Matrix4x4.TRS(spot, turned, Vector3.one * size) * _actor.Rest;
            bool evolved = !_evolves || rewinding || _time >= Sprout; // El acero se oscurece tapado por la tinta.
            float shine = 1f + 0.12f * Mathf.Sin(2.6f * _clock) + 1.6f * _energy;

            _stage.Begin(_pixels);
            foreach (PrestigeModel.Piece piece in _actor.Plain.Pieces)
            {
                _stage.Draw(piece, space, evolved, shine, 0f);
            }

            PrestigeModel.Piece[] gala = _actor.Gala.Pieces;
            for (int i = 0; i < gala.Length && evolved; i++)
            {
                float age = spent ? _time - _actor.Sprouts[i] : 10f;
                float sprouted = WeaponRig.BackOut(Mathf.Clamp01(age / 0.26f), 2.6f);
                if (sprouted > 0.01f)
                {
                    Matrix4x4 sprouting = sprouted == 1f ? Matrix4x4.identity : About(gala[i].Center, Matrix4x4.Scale(Vector3.one * sprouted));
                    _stage.Draw(gala[i], space * sprouting * Move(gala[i], _actor.Names[i]), true, shine, Mathf.Exp(-9f * age));
                }
            }

            _stage.End();
        }

        /// <summary>Dónde está la tinta ahora.</summary>
        private PrestigeStage.Ink Now()
        {
            PrestigeStage.Ink ink = PrestigeStage.Ink.Dry;
            if (_actor == null || !_evolves)
            {
                return ink;
            }

            float top = _actor.Half.y + 0.30f;
            if (_rewind > 0f)
            {
                ink.Climb = Mathf.Lerp(-top, top, 1f - _rewind / RewindSeconds);
                return ink;
            }

            ink.Morph = Mathf.SmoothStep(0f, 1f, _time / Formed);
            ink.Colored = Mathf.Clamp01((_time - Formed + 0.06f) / (Colored - Formed));
            ink.Lift = WeaponRig.BackOut(Mathf.Clamp01((_time - Colored + 0.16f) / 0.34f), 1.8f);
            float since = _time - Cut;
            if (_time < Climb - 0.20f || since > ClearSeconds)
            {
                return ink;
            }

            float covering = Mathf.InverseLerp(Climb, Sprout, _time), flood = Mathf.InverseLerp(Sprouted - 0.12f, Cut - 0.05f, _time);
            ink.Climb = covering > 0f ? Mathf.Lerp(-top, top, Mathf.SmoothStep(0f, 1f, covering)) : -100f;
            ink.Stain = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Climb - 0.10f, Sprouted, _time));
            ink.Flood = flood * flood;
            ink.Lift *= 1f - covering;
            ink.Shine = Mathf.InverseLerp(Sprout, Sprouted, _time);
            if (since >= 0f)
            {
                ink.CutCenter = -CutRadius * CutWay;
                ink.CutRadius = CutRadius;
                ink.Cleared = 0.03f + 2.9f * (1f - Mathf.Pow(1f - since / ClearSeconds, 2.2f));
                ink.Split = 0.050f * Mathf.Exp(-24f * since);
                ink.Lift = 1f;
            }

            return ink;
        }

        // ------------------------------------------------------------ La página, en OnGUI

        /// <summary>La página, el arma y su sello.</summary>
        public void PaintPage(float alpha)
        {
            if (_actor == null || alpha <= 0f)
            {
                return;
            }

            PrestigeStage.Sheet sheet = Page(alpha);
            PrestigeStage.Ink ink = Now();
            Shade(sheet, alpha);
            _stage.DrawPage(sheet, ink);
            _stage.DrawWeapon(sheet, ink, PrestigeDialView.Glyphs[_actor.Arm]);
            if (_actor.Arm == Sealed && HudPainter.Begin())
            {
                DrawSeal(alpha);
                HudPainter.End();
            }
        }

        private Vector2 Jolt => (_jolt + new Vector2(9f * _denied * Mathf.Sin(_clock * 55f), 0f)) * HudPainter.Unit;

        private PrestigeStage.Sheet Page(float alpha) => new PrestigeStage.Sheet
        {
            Center = _page.center + Jolt,
            Size = _page.size,
            Spot = _hero - _page.center,
            Pixels = _pixels,
            Grown = 1f,
            Face = HudPainter.Parchment,
            Rim = Color.Lerp(HudPainter.WithAlpha(PageRim, 0.9f), HudPainter.Violet, Changed),
            Corner = 13f,
            Alpha = alpha,
        };

        /// <summary>Su sombra en lo oscuro, como la de la ficha del árbol.</summary>
        private static void Shade(in PrestigeStage.Sheet sheet, float alpha)
        {
            if (HudPainter.Begin())
            {
                HudPainter.Glow(sheet.Center + new Vector2(0f, 12f * HudPainter.Unit), new Vector2(1.32f * sheet.Size.x, 1.36f * sheet.Size.y), new Color(0f, 0f, 0f, 0.6f * alpha));
                HudPainter.End();
            }
        }

        /// <summary>El sello de comprada, en tinta violeta: cae grande y se queda.</summary>
        private void DrawSeal(float alpha)
        {
            float u = HudPainter.Unit, fallen = Mathf.Clamp01(_sealed / 0.11f);
            float size = 112f * u * Mathf.Lerp(1.9f, 1f, fallen * fallen);
            Vector2 center = SealCenter + Jolt;
            Color ink = HudPainter.WithAlpha(VioletInk, Mathf.Lerp(0.2f, 0.82f, fallen) * alpha);
            HudPainter.Sprite(TreeSprite.MedallionBorder, center, 1.19f * size, ink);
            HudPainter.Sprite(TreeSprite.Ring, center, 0.98f * size, HudPainter.WithAlpha(ink, 0.35f * ink.a));
            HudPainter.Glyph(UpgradeGlyph.Skull, center, 0.62f * size, ink, -13f);
        }

        /// <summary>Por encima de la página: las gotas y el tajo.</summary>
        public void PaintOver(float alpha)
        {
            if (_drops.Count > 0 && HudPainter.Begin())
            {
                foreach (Drop drop in _drops)
                {
                    var way = new Vector2(drop.Speed.x, -drop.Speed.y);
                    float speed = way.magnitude, size = 2f * drop.Radius * _pixels * Mathf.Min(1f, 4f * (1f - drop.Age / drop.Life) + 0.35f);
                    var shape = new Vector2(size * (1.5f + 0.5f * speed), 2.1f * size);
                    HudPainter.Sprite(TreeSprite.Droplet, _hero + new Vector2(drop.Spot.x, -drop.Spot.y) * _pixels, shape, HudPainter.WithAlpha(HudPainter.Ink, alpha), Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg + 180f);
                }

                HudPainter.End();
            }

            float since = _evolves && _actor != null && _rewind <= 0f ? _time - Cut : -1f;
            if (since >= 0f && since < SlashSeconds)
            {
                float gone = Mathf.Clamp01((since - 0.10f) / (SlashSeconds - 0.10f));
                _stage.DrawSlash(Page(alpha), Now(), CutDegrees, CutHalf, Mathf.Clamp01(since / 0.10f), gone * gone);
            }
        }

        private Vector2 CardCenter()
        {
            float t = 1f - Mathf.Pow(1f - Mathf.Clamp01(_fly), 2.4f);
            return Vector2.Lerp(_from, _page.center, t) - new Vector2(0f, 46f * HudPainter.Unit * Mathf.Sin(Mathf.PI * t));
        }

        /// <summary>La ficha elegida, de camino a ser la página.</summary>
        public void PaintCard(float alpha)
        {
            if (_next == null || alpha <= 0f)
            {
                return;
            }

            float t = Mathf.Clamp01(_fly), grown = t * t * (3f - 2f * t);
            var sheet = new PrestigeStage.Sheet
            {
                Center = CardCenter(),
                Size = Vector2.Lerp(Vector2.one * (0.82f * _fromSize), _page.size, grown), // La ficha no llena su celda del atlas.
                Degrees = -7f * Mathf.Sin(Mathf.PI * Mathf.Sqrt(t)),
                Spot = Vector2.Lerp(Vector2.zero, _hero - _page.center, grown),
                Pixels = Mathf.Lerp(IconShare * _fromSize / IconWidth, _pixels, grown),
                Grown = grown,
                Face = Color.Lerp(_fromFace, HudPainter.Parchment, 2.2f * t),
                Rim = Color.Lerp(TileRim, HudPainter.WithAlpha(PageRim, 0.9f), grown),
                Corner = 13f,
                Alpha = alpha,
            };
            Shade(sheet, alpha);
            _stage.DrawPage(sheet, PrestigeStage.Ink.Icon);
            _stage.DrawWeapon(sheet, PrestigeStage.Ink.Icon, PrestigeDialView.Glyphs[_next.Arm]);
        }

        // ------------------------------------------------------------ Las piezas vivas

        private static Matrix4x4 About(Vector3 pivot, in Matrix4x4 move) => Matrix4x4.Translate(pivot) * move * Matrix4x4.Translate(-pivot);

        /// <summary>Un giro dado en los ejes del arma (los de <see cref="PrestigeDress"/>: x derecha, y arriba, z delante), en los del FBX, que llega mirando hacia atrás.</summary>
        private static Matrix4x4 Turned(PrestigeModel.Piece piece, float degrees, Vector3 axis) =>
            About(piece.Pivot, Matrix4x4.Rotate(Quaternion.AngleAxis(degrees, new Vector3(-axis.x, axis.y, -axis.z))));

        private static Matrix4x4 Sized(PrestigeModel.Piece piece, float size) => About(piece.Pivot, Matrix4x4.Scale(Vector3.one * Mathf.Max(0.001f, size)));

        /// <summary>Lo que hace por su cuenta cada adorno, como en la mano (<see cref="PrestigeDress"/>).</summary>
        private Matrix4x4 Move(PrestigeModel.Piece piece, string name)
        {
            int digit = name[name.Length - 1] - '0';
            switch (name)
            {
                case "AlaDerecha":
                case "AlaIzquierda":
                    float flap = 5f * Mathf.Sin(1.9f * _clock) + 26f * _energy * Mathf.Cos(15f * _clock);
                    return Turned(piece, name == "AlaDerecha" ? flap : -flap, Vector3.forward);

                case "Pupila":
                    return Sized(piece, 1f + 0.45f * _energy);

                case "Cantor1":
                case "Cantor2":
                case "Cantor3":
                    float note = _energy * Mathf.Max(0f, Mathf.Sin(9f * _clock - 2.1f * digit));
                    return Turned(piece, 5f * Mathf.Sin(_clock * 1.6f + digit * 2.1f) + 12f * note, Vector3.up);

                case "Sombra1":
                case "Sombra2":
                case "Sombra3":
                case "Sombra4":
                case "Sombra5":
                case "Sombra6":
                    return Sized(piece, 1f + 0.04f * Mathf.Sin(_clock * 2.1f - digit * 0.7f) + 0.10f * _energy * Mathf.Sin(14f * _clock - digit));

                case "Aguja":
                    return Turned(piece, -PrestigeDress.NeedleSweep * (1f - Mathf.Clamp01(0.22f + 0.8f * _energy + 0.03f * Mathf.Sin(31f * _clock))), PrestigeDress.DialAxis);

                case "Fuego1":
                case "Fuego2":
                case "Fuego3":
                case "Fuego4":
                case "Fuego5":
                case "Fuego6":
                    return Sized(piece, (0.55f + 0.55f * _energy) * (0.7f + 0.7f * Mathf.PerlinNoise(_clock * 12f, digit * 7.3f)));

                case "Remolino":
                    return Turned(piece, _angle, PrestigeDress.HoleAxis);

                case "Disco":
                    return Turned(piece, _counter, PrestigeDress.DiscAxis);

                case "Bola":
                    return Sized(piece, 1f + 0.05f * Mathf.Sin(2.3f * _clock) + 0.16f * _energy);

                case "Aureola":
                    return Turned(piece, 0.6f * _angle, Vector3.forward);

                case "Aureola2":
                    return Turned(piece, 0.8f * _counter, Vector3.forward);

                case "Animas":
                    return Turned(piece, _angle, PrestigeDress.StaffAxis);

                default:
                    return Matrix4x4.identity;
            }
        }
    }
}
