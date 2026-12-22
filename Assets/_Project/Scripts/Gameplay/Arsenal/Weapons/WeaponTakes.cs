using System;
using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>Lo que decide el juego de un arma que se saca con una toma de Blender (<see cref="WeaponTakes"/>); el gesto está en la toma.</summary>
    [Serializable]
    public sealed class TakeMotion
    {
        [Tooltip("Lo que tarda en estar en la mano desde que empieza a salir (segundos): desde ahí ya se puede usar, y usarla corta el resto de la toma.")]
        [Min(0.05f)] public float time = 0.3f;

        [Tooltip("Lo que tarda en guardarla.")]
        [Min(0.05f)] public float holsterTime = 0.16f;

        [Tooltip("A dónde se va al guardarla, fuera de la pantalla: metros y grados sumados a la postura en la mano (cámara de brazos: x derecha, y arriba, z delante).")]
        public Vector3 awayPosition = new Vector3(0.08f, -0.3f, -0.1f);

        public Vector3 awayRotation = new Vector3(55f, -12f, -45f);
    }

    /// <summary>
    /// Las tomas de Blender de un arma (<see cref="WeaponTake"/>, Resources/Arsenal/&lt;Arma&gt;/&lt;Arma&gt;&lt;Toma&gt;.asset): sacarla, recargarla,
    /// atacar... Mueven el arma, las palmas, cada hueso de los dedos y las piezas sueltas, fotograma a fotograma, sobre la postura en
    /// la mano, que es a la que vuelven. Va una cada vez: al empezar otra (<see cref="Play"/>) o al cortarla (<see cref="Stop"/>), lo que
    /// hubiera se funde con lo que viene desde donde esté.
    ///
    /// La de sacarla (<see cref="Draw"/>) empieza sola cuando el arma sale. Guardarla no lleva toma: se aparta hacia
    /// <see cref="TakeMotion.awayPosition"/>. Si aparece ya en la mano (<see cref="WeaponView.ShowNow"/>) no hay gesto.
    /// </summary>
    internal sealed class WeaponTakes
    {
        /// <summary>El nombre de la toma de sacar el arma.</summary>
        public const string Draw = "Draw";

        private const float CutTime = 0.12f;

        /// <summary>Por debajo de esto no se ve: si se vuelve a sacar a medio guardar, sube sin gesto (y sin salto).</summary>
        private const float HiddenRaise = 0.05f;

        private sealed class Clip
        {
            public string Name;
            public WeaponTake Take;
            public int Last;
            public float Length;
            public WeaponTake.Track[] Tracks; // Una por pieza, en el orden de _pieces; null si esa no se mueve.
        }

        private sealed class Piece
        {
            public string Name;
            public Transform Transform;
            public bool Placed; // Se coloca cada fotograma (el soporte): se mueve desde donde esté, no desde su reposo.
            public bool Loose = true; // Se desplaza; si no, solo gira en su articulación.
            public Vector3 Position; // En reposo, en el espacio del arma.
            public Quaternion Rotation;
            public Matrix4x4 ToParent = Matrix4x4.identity; // De ese espacio al de la pieza de la que cuelga.
            public Quaternion TurnToParent = Quaternion.identity;
            public Vector3 Move, FromMove; // Lo que se ve ahora y desde dónde se funde.
            public Quaternion Turn = Quaternion.identity, FromTurn = Quaternion.identity;
            public float Bend; // Grados que se dobla de más (ver Squeeze).
        }

        private readonly WeaponView _view;
        private readonly TakeMotion _motion;
        private readonly List<Piece> _pieces = new List<Piece>();
        private readonly List<Clip> _clips = new List<Clip>();
        private readonly Clip _draw;

        private Clip _clip;
        private float _time;
        private float _before;
        private float _speed;
        private string _wait; // El instante del que no pasa hasta que se le diga (ver WaitAt).
        private float _blend = 1f; // 0 como estaba al empezar a fundir, 1 lo que toca.
        private float _blendTime;
        private bool _posed;

        private bool _hidden = true; // En el fotograma anterior no se veía.
        private bool _drawing; // Desde que empieza a salir hasta que se guarda.
        private float _since; // Segundos en la mano.
        private int _frame;
        private float _raise;
        private float _away = 1f; // 0 en la mano, 1 guardada.

        /// <param name="motion">Cómo se saca y se guarda; null si no lleva toma de sacarla.</param>
        /// <param name="part">La pieza del arma con ese nombre (sin el del arma delante), o null si este modelo no la tiene.</param>
        /// <param name="takes">Las tomas que tiene, además de la de sacarla.</param>
        public WeaponTakes(WeaponView view, string weapon, TakeMotion motion, Func<string, WeaponPart> part, params string[] takes)
        {
            _view = view;
            _motion = motion;
            if (motion != null)
            {
                _draw = Load(weapon, Draw);
            }

            foreach (string take in takes)
            {
                Load(weapon, take);
            }

            var byName = new Dictionary<string, Piece>();
            foreach (Clip clip in _clips)
            {
                foreach (WeaponTake.Track track in clip.Take.tracks)
                {
                    if (!byName.TryGetValue(track.part, out Piece piece))
                    {
                        piece = Hang(track, part);
                        byName[track.part] = piece;
                        if (piece != null)
                        {
                            _pieces.Add(piece);
                        }
                    }

                    if (piece != null && track.moves.Length > 0)
                    {
                        piece.Loose = true;
                    }
                }
            }

            foreach (Clip clip in _clips)
            {
                clip.Tracks = new WeaponTake.Track[_pieces.Count];
                foreach (WeaponTake.Track track in clip.Take.tracks)
                {
                    int index = byName[track.part] != null ? _pieces.IndexOf(byName[track.part]) : -1;
                    if (index >= 0)
                    {
                        clip.Tracks[index] = track;
                    }
                }
            }
        }

        /// <summary>Esa arma tiene esa toma.</summary>
        public static bool Exists(string weapon, string take) => Resources.Load<WeaponTake>(Path(weapon, take)) != null;

        private static string Path(string weapon, string take) => $"Arsenal/{weapon}/{weapon}{take}";

        private Clip Load(string weapon, string name)
        {
            var take = Resources.Load<WeaponTake>(Path(weapon, name));
            if (take == null)
            {
                Debug.LogWarning($"{nameof(WeaponTakes)}: falta Resources/{Path(weapon, name)}.asset; {weapon} se queda sin esa animación.");
                take = ScriptableObject.CreateInstance<WeaponTake>();
            }

            var clip = new Clip { Name = name, Take = take };
            foreach (WeaponTake.Track track in take.tracks)
            {
                clip.Last = Mathf.Max(clip.Last, track.turns.Length - 1);
            }

            clip.Length = clip.Last / take.sampleRate;
            _clips.Add(clip);
            return clip;
        }

        /// <summary>La pieza de una pista, colgada de la que la lleva. Null si este modelo no la tiene (los que no son low poly traen las manos de una pieza).</summary>
        private static Piece Hang(WeaponTake.Track track, Func<string, WeaponPart> part)
        {
            if (track.part == "Holder")
            {
                return new Piece { Name = track.part, Placed = true };
            }

            WeaponPart own = part(track.part);
            WeaponPart parent = string.IsNullOrEmpty(track.parent) ? null : part(track.parent);
            if (own == null || (parent == null && !string.IsNullOrEmpty(track.parent)))
            {
                return null;
            }

            var piece = new Piece { Name = track.part, Transform = own.Transform, Position = own.Position, Rotation = own.Rotation };
            if (parent != null)
            {
                piece.Loose = false;
                piece.ToParent = Matrix4x4.TRS(parent.Position, parent.Rotation, parent.Transform.lossyScale).inverse;
                piece.TurnToParent = Quaternion.Inverse(parent.Rotation);
                piece.Transform.SetParent(parent.Transform, true);
                Put(piece, piece.Position, Quaternion.identity);
            }

            return piece;
        }

        /// <summary>Esta pieza la coloca el arma cada fotograma antes de <see cref="Pose"/>: la toma la mueve desde ahí.</summary>
        public void Placed(string part, Transform transform)
        {
            foreach (Piece piece in _pieces)
            {
                if (piece.Name == part)
                {
                    piece.Transform = transform;
                    piece.Placed = true;
                }
            }
        }

        /// <summary>Lo que dura esa toma (segundos, tal como se hizo).</summary>
        public float Length(string take) => Find(take)?.Length ?? 0f;

        /// <summary>Cuándo pasa eso en esa toma (segundos, tal como se hizo); nunca, si no lo tiene.</summary>
        public float Moment(string take, string moment)
        {
            Clip clip = Find(take);
            return clip != null ? Moment(clip, moment) : float.PositiveInfinity;
        }

        private static float Moment(Clip clip, string name)
        {
            foreach (WeaponTake.Moment moment in clip.Take.moments)
            {
                if (moment.name == name)
                {
                    return moment.time;
                }
            }

            return float.PositiveInfinity;
        }

        private Clip Find(string take)
        {
            foreach (Clip clip in _clips)
            {
                if (clip.Name == take)
                {
                    return clip;
                }
            }

            return null;
        }

        /// <summary>Está puesta esa toma.</summary>
        public bool Is(string take) => _clip != null && _clip.Name == take;

        /// <summary>Por dónde va la toma puesta (segundos, tal como se hizo).</summary>
        public float Time => _clip != null ? Mathf.Max(_time, 0f) : 0f;

        /// <summary>0..1 de la toma puesta; 1 sin ninguna.</summary>
        public float Progress => _clip != null && _clip.Length > 0f ? Mathf.Clamp01(_time / _clip.Length) : 1f;

        /// <summary>Guardada del todo: no se ve.</summary>
        public bool Hidden => _hidden;

        /// <summary>
        /// Pone una toma desde el principio. <paramref name="duration"/>: lo que tiene que tardar en llegar a <paramref name="until"/>
        /// (sin él, al final); 0, lo que tarde.
        /// </summary>
        public void Play(string take, float duration = 0f, string until = null, float blend = CutTime)
        {
            Begin(Find(take), blend);
            float length = _clip == null ? 0f : until != null ? Mathf.Min(Moment(_clip, until), _clip.Length) : _clip.Length;
            _speed = duration > 0f && length > 0f ? length / duration : 1f;
            _frame = UnityEngine.Time.frameCount;
        }

        /// <summary>Corta la toma: se vuelve a la postura en la mano.</summary>
        public void Stop(float blend = CutTime)
        {
            if (_clip != null)
            {
                Begin(null, blend);
            }
        }

        private void Begin(Clip clip, float blend)
        {
            foreach (Piece piece in _pieces)
            {
                piece.FromMove = piece.Move;
                piece.FromTurn = piece.Turn;
            }

            _blend = blend > 0f ? 0f : 1f;
            _blendTime = blend;
            _clip = clip;
            _time = _before = -1f;
            _wait = null;
        }

        /// <summary>Salta a otro punto de la toma (para repetir un trozo: tiene que estar igual al principio que al final).</summary>
        public void Jump(string from, string to)
        {
            if (_clip != null)
            {
                float start = Moment(_clip, to);
                _time = start + Mathf.Max(_time - Moment(_clip, from), 0f);
                _before = start;
            }
        }

        /// <summary>Sigue desde ese instante de la toma puesta, sin haber pasado por lo de antes.</summary>
        public void SkipTo(string moment)
        {
            if (_clip != null)
            {
                _time = _before = Mathf.Min(Moment(_clip, moment), _clip.Length);
            }
        }

        /// <summary>La toma puesta se queda quieta en ese instante, si llega, hasta que se le diga que siga (null).</summary>
        public void WaitAt(string moment) => _wait = moment;

        /// <summary>Justo este fotograma pasa eso en la toma puesta.</summary>
        public bool At(string moment)
        {
            if (_clip == null)
            {
                return false;
            }

            float time = Moment(_clip, moment);
            return _before < time && _time >= time;
        }

        /// <summary>Cada fotograma, antes de preguntar nada.</summary>
        public void Step(float deltaTime)
        {
            if (_clip != null && _time >= _clip.Length)
            {
                _clip = null; // Ha acabado, ya en la postura en la mano.
            }

            float raise = _view.Raise;
            if (_draw != null)
            {
                StepRaise(raise, deltaTime);
            }

            _frame = UnityEngine.Time.frameCount;
            if (_clip != null)
            {
                _before = _time;
                _time = _clip == _draw ? raise * _motion.time + _since : Mathf.Max(_time, 0f) + deltaTime * _speed;
                if (_wait != null)
                {
                    _time = Mathf.Min(_time, Moment(_clip, _wait));
                }
            }

            _blend = _blendTime > 0f ? Mathf.MoveTowards(_blend, 1f, deltaTime / _blendTime) : 1f;
        }

        /// <summary>Sacarla y guardarla.</summary>
        private void StepRaise(float raise, float deltaTime)
        {
            if (UnityEngine.Time.frameCount > _frame + 1 && raise > HiddenRaise)
            {
                _drawing = false; // Acaba de aparecer en la mano: no sigue con lo que estuviera haciendo al desaparecer.
                Begin(null, 0f);
            }

            bool lowering = _view.Lowering;
            if (lowering)
            {
                _drawing = false;
                if (_clip == _draw)
                {
                    Stop();
                }
            }
            else if (!_drawing && raise < 1f && (_hidden || raise <= HiddenRaise))
            {
                _drawing = true;
                Begin(_draw, 0f);
            }

            if (_drawing && _draw.Last > 0)
            {
                _away = 0f; // La trae la toma.
            }
            else if (lowering)
            {
                _away = 1f - (1f - _away) * Mathf.Clamp01(raise / Mathf.Max(_raise, 1e-4f)); // Desde donde esté hasta fuera del todo.
            }
            else
            {
                _away *= Mathf.Clamp01((1f - raise) / Mathf.Max(1f - _raise, 1e-4f)); // Se vuelve a sacar a medio guardar.
            }

            _hidden = raise <= HiddenRaise;
            _raise = raise;
            _since = raise < 1f ? 0f : _since + deltaTime;
        }

        /// <summary>Le suma a la postura en la mano lo que lleve de guardada.</summary>
        public void Stow(ref Vector3 position, ref Quaternion rotation)
        {
            float k = Mathf.SmoothStep(0f, 1f, _away);
            position += _motion.awayPosition * k;
            rotation = Quaternion.Euler(_motion.awayRotation * k) * rotation;
        }

        /// <summary>
        /// Cierra un dedo (<c>HandR_Index</c>) un poco más de como lo lleve la toma, o la mano: el índice en el gatillo. Los grados, los de
        /// la falange de en medio; las otras dos se doblan la mitad. Con una falange (<c>HandR_Index1</c>), solo esa, y las que cuelgan de ella.
        /// </summary>
        public void Squeeze(string finger, float degrees)
        {
            foreach (Piece piece in _pieces)
            {
                if (piece.Name.Length <= finger.Length + 1 && piece.Name.StartsWith(finger, StringComparison.Ordinal))
                {
                    float bend = piece.Name.Length == finger.Length || piece.Name[finger.Length] == '2' ? degrees : degrees * 0.5f;
                    _posed |= bend != piece.Bend;
                    piece.Bend = bend;
                }
            }
        }

        /// <summary>
        /// Cada pieza como en la toma, ya con el soporte (<paramref name="holder"/>) colocado; sin toma, como en la mano. False si no ha
        /// tocado nada: ya estaban así.
        /// </summary>
        public bool Pose(Transform holder)
        {
            bool playing = _clip != null || _blend < 1f;
            if (!playing && !_posed)
            {
                return false;
            }

            _posed = playing;
            float at = _clip != null ? Mathf.Clamp(_time, 0f, _clip.Length) * _clip.Take.sampleRate : 0f;
            float k = Mathf.SmoothStep(0f, 1f, _blend);
            for (int i = 0; i < _pieces.Count; i++)
            {
                Piece piece = _pieces[i];
                Transform transform = piece.Name == "Holder" ? holder : piece.Transform;
                Vector3 rest = piece.Placed ? transform.localPosition : piece.Position;
                Sample(_clip?.Tracks[i], at, out Vector3 move, out Quaternion turn);
                Vector3 position = piece.Loose ? turn * rest + move : rest; // Los huesos giran sin salirse de su sitio.
                if (_blend < 1f)
                {
                    position = Vector3.Lerp(piece.Loose ? piece.FromTurn * rest + piece.FromMove : rest, position, k);
                    turn = Quaternion.Slerp(piece.FromTurn, turn, k);
                }

                piece.Turn = turn;
                piece.Move = position - turn * rest;
                if (piece.Placed)
                {
                    transform.SetLocalPositionAndRotation(position, turn * transform.localRotation);
                }
                else
                {
                    Put(piece, position, turn);
                }
            }

            return true;
        }

        private static void Put(Piece piece, Vector3 position, Quaternion turn) =>
            piece.Transform.SetLocalPositionAndRotation(piece.ToParent.MultiplyPoint3x4(position),
                piece.TurnToParent * turn * piece.Rotation * Quaternion.AngleAxis(piece.Bend, Vector3.right));

        private static void Sample(WeaponTake.Track track, float at, out Vector3 move, out Quaternion turn)
        {
            int frame = (int)at;
            float between = at - frame;
            move = track == null || track.moves.Length == 0 ? Vector3.zero
                : Vector3.Lerp(track.moves[Mathf.Min(frame, track.moves.Length - 1)], track.moves[Mathf.Min(frame + 1, track.moves.Length - 1)], between);
            turn = track == null || track.turns.Length == 0 ? Quaternion.identity
                : Quaternion.Slerp(track.turns[Mathf.Min(frame, track.turns.Length - 1)], track.turns[Mathf.Min(frame + 1, track.turns.Length - 1)], between);
        }

        /// <summary>Lo que se mueve esa pieza en ese instante de esa toma (tal como se hizo) desde donde va sin ella.</summary>
        public Matrix4x4 Displacement(string take, string part, float time)
        {
            Clip clip = Find(take);
            int index = _pieces.FindIndex(piece => piece.Name == part);
            Sample(clip != null && index >= 0 ? clip.Tracks[index] : null, clip != null ? Mathf.Clamp(time, 0f, clip.Length) * clip.Take.sampleRate : 0f, out Vector3 move, out Quaternion turn);
            return Matrix4x4.TRS(move, turn, Vector3.one);
        }
    }
}
