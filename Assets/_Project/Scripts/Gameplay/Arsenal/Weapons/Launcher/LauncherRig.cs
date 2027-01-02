using System;
using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// El lanzagranadas en la mano: el tambor (Launcher_Cylinder, sobre su eje) gira un sexto de vuelta tras cada disparo y se abre
    /// hacia la izquierda, como el de un revólver. Al sacarlo viene abierto, la izquierda lo hace girar de un manotazo y se cierra de un
    /// golpe de muñeca; en la recarga se abre, caen los casquillos y la izquierda va metiendo granadas de dos en dos. Son tomas de
    /// Blender (<see cref="WeaponTakes"/>, Tools/Blender/tomas_launcher.py); aquí se pone lo que depende de cuántas faltan: las veces
    /// que se repite el viaje de la mano, lo que gira el tambor y qué recámaras están llenas. Los números están en
    /// <see cref="LauncherMotion"/>; cuándo dispara lo lleva <see cref="GrenadeLauncher"/>.
    /// </summary>
    internal sealed class LauncherRig : WeaponRig
    {
        internal const int Chambers = 6;
        private const float ChamberAngle = 360f / Chambers;
        private const string ReloadTake = "Reload";

        private readonly LauncherMotion _motion;
        private readonly WeaponTakes _takes;
        private readonly GameObject[] _rounds = new GameObject[Chambers]; // El culote de lo que hay en cada recámara: se ve con el tambor abierto.
        private readonly GameObject _shell; // Las dos granadas que trae la izquierda: la que asoma y la de detrás.
        private readonly GameObject _nextShell;
        private readonly float _reloaded; // Cuándo tiene ya la izquierda en el puño: lo que queda de toma es asentarse.

        private int _top; // Cuántas recámaras ha pasado el tambor: la que está frente al cañón es esta (vuelta a vuelta).
        private float _angle;
        private float _fromAngle;
        private float _turnTime = 1f;
        private float _turnDuration = 1f;
        private bool _clicking; // Gira por el manotazo de sacarlo: cada recámara que pasa suena.
        private float _pull;

        private int _left; // Granadas que faltan por meter.
        private float _reloadTime;
        private float _reloadDuration = 1f;
        private Action _onShellIn;

        public LauncherRig(WeaponView view, Transform holder, Dictionary<string, WeaponPart> parts)
            : base(view, "Launcher", holder, parts)
        {
            _motion = LoadMotion<LauncherMotion>(Name);
            Transform cylinder = Part("Cylinder").Transform;
            for (int i = 0; i < Chambers; i++)
            {
                Transform round = Part("Round" + i).Transform;
                round.SetParent(cylinder, true);
                _rounds[i] = round.gameObject;
            }

            _shell = Part("Shell").Transform.gameObject;
            _nextShell = Part("Shell2").Transform.gameObject;
            Carry(0);
            _takes = new WeaponTakes(view, Name, _motion.draw, Part, ReloadTake);
            _takes.Placed("Cylinder", cylinder); // Gira sobre su eje y la toma lo abre.
            _reloaded = _takes.Moment(ReloadTake, "lista");
        }

        public LauncherMotion Motion => _motion;

        /// <summary>Gatillo apretado.</summary>
        public bool Trigger { get; set; }

        /// <summary>Para que suenen: cada recámara que pasa al girar el tambor de un manotazo, y el tambor al abrirse y al cerrarse.</summary>
        public Action DrumClick { get; set; }

        public Action Opened { get; set; }

        public Action Closed { get; set; }

        /// <summary>Cae un casquillo de su recámara (en el mundo).</summary>
        public Action<Vector3> Emptied { get; set; }

        public override bool Busy => IsReloading;

        public override bool AnimatesRaise => true;

        public override float RaiseTime => _motion.draw.time;

        public override float LowerTime => _motion.draw.holsterTime;

        public bool IsReloading => _takes.Is(ReloadTake) && _takes.Time < _reloaded;

        public float ReloadProgress => IsReloading ? Mathf.Clamp01(_reloadTime / _reloadDuration) : 1f;

        public Vector3 Muzzle => MarkerPosition("Muzzle");

        /// <summary>Tras un disparo: el tambor pasa a la recámara siguiente (y si se estaba sacando, se acaba de sacar).</summary>
        public void Fired()
        {
            _takes.Stop();
            Turn(1, _motion.cylinderTurn);
        }

        /// <summary>
        /// Mete <paramref name="shells"/> granadas (<paramref name="shellIn"/> a cada una) y en <paramref name="duration"/> segundos se
        /// puede volver a usar. La toma trae dos viajes de la mano, de dos granadas: el de en medio se repite o se salta.
        /// </summary>
        public void Reload(float duration, int shells, Action shellIn)
        {
            _left = Mathf.Clamp(shells, 1, Chambers);
            _onShellIn = shellIn;
            _reloadTime = 0f;
            _reloadDuration = Mathf.Max(duration, 0.3f);
            float trip = _takes.Moment(ReloadTake, "ultima") - _takes.Moment(ReloadTake, "trae");
            float second = _takes.Moment(ReloadTake, "dos2") - _takes.Moment(ReloadTake, "una2");
            float length = _reloaded + ((_left + 1) / 2 - 2) * trip - _left % 2 * second;
            _takes.Play(ReloadTake, _reloadDuration * _reloaded / length, "lista");
        }

        public override void Cancel()
        {
            _onShellIn = null;
            Carry(0);
            _takes.Stop();
        }

        public override void Animate(float deltaTime)
        {
            LauncherMotion m = _motion;
            _takes.Step(deltaTime);
            _reloadTime += deltaTime;
            Follow();

            Vector3 position = m.restPosition;
            Quaternion rotation = Quaternion.Euler(m.restRotation);
            _takes.Stow(ref position, ref rotation);
            View.Place(Holder, position, rotation, true);
            TurnDrum(deltaTime);
            _pull = Mathf.MoveTowards(_pull, Trigger ? 1f : 0f, deltaTime / 0.05f);
            Part("Trigger")?.Turn(m.triggerAngle * _pull);
            _takes.Squeeze("HandR_Index", m.fingerAngle * _pull);
            _takes.Pose(Holder);
        }

        /// <summary>Lo que suena y lo que pasa en las tomas.</summary>
        private void Follow()
        {
            if (_takes.At("gira"))
            {
                Turn(Chambers, _motion.drumSpin); // Una vuelta entera: se queda la misma frente al cañón.
                _clicking = true;
            }

            if (_takes.At("abre"))
            {
                Opened?.Invoke();
            }

            if (_takes.At("vacia"))
            {
                Empty();
            }

            // Dos viajes en la toma: el de en medio se repite mientras queden más de dos granadas y se salta si no hacen falta los dos.
            if (_takes.At("trae"))
            {
                if (_left <= 2)
                {
                    _takes.Jump("trae", "ultima");
                }

                Carry(_left);
            }
            else if (_takes.At("ultima"))
            {
                if (_left > 2)
                {
                    _takes.Jump("ultima", "trae");
                }

                Carry(_left);
            }

            if (_takes.At("una") || _takes.At("una2"))
            {
                ShellIn();
                _shell.SetActive(false);
                if (_left == 0)
                {
                    _takes.Jump("una2", "dos2"); // Era la última: la mano está igual que después de meter la segunda.
                }
            }

            if (_takes.At("dos") || _takes.At("dos2"))
            {
                ShellIn();
                _nextShell.SetActive(false);
            }

            if (_onShellIn != null && !_takes.Is(ReloadTake))
            {
                while (_left > 0) // Se ha quedado sin toma a medias.
                {
                    ShellIn();
                }
            }

            if (_takes.At("cierra"))
            {
                Closed?.Invoke();
            }

            if (_takes.At("agarra"))
            {
                View.NotifyBoltHome();
            }
        }

        /// <summary>Las granadas que se ven en la mano.</summary>
        private void Carry(int shells)
        {
            _shell.SetActive(shells > 0);
            _nextShell.SetActive(shells > 1);
        }

        /// <summary>Caen los casquillos de las recámaras gastadas: las que ya han pasado por el cañón.</summary>
        private void Empty()
        {
            for (int i = 1; i <= _left; i++)
            {
                GameObject round = _rounds[Chamber(_top - i)];
                if (round.activeSelf)
                {
                    Emptied?.Invoke(round.transform.position);
                    round.SetActive(false);
                }
            }
        }

        /// <summary>Entra una granada en la recámara de recargar, la última que pasó por el cañón, y el tambor retrocede a la de antes.</summary>
        private void ShellIn()
        {
            if (_left <= 0)
            {
                return;
            }

            _left--;
            _rounds[Chamber(_top - 1)].SetActive(true);
            Turn(-1, _motion.loadTurn);
            Action shellIn = _onShellIn;
            if (_left == 0)
            {
                _onShellIn = null;
            }

            shellIn?.Invoke();
        }

        private static int Chamber(int passed) => (passed % Chambers + Chambers) % Chambers;

        /// <summary>El tambor gira unas recámaras (negativo, hacia atrás), desde donde esté, frenándose.</summary>
        private void Turn(int chambers, float duration)
        {
            _fromAngle = _angle;
            _top += chambers;
            _turnTime = 0f;
            _turnDuration = Mathf.Max(duration, 0.02f);
            _clicking = false;
        }

        private void TurnDrum(float deltaTime)
        {
            int passing = Mathf.FloorToInt(_angle / ChamberAngle + 0.5f);
            _turnTime = Mathf.Min(_turnTime + deltaTime, _turnDuration);
            float k = 1f - _turnTime / _turnDuration;
            _angle = Mathf.Lerp(_top * ChamberAngle, _fromAngle, k * k);
            if (_clicking && Mathf.FloorToInt(_angle / ChamberAngle + 0.5f) != passing)
            {
                DrumClick?.Invoke();
            }

            _clicking &= k > 0f;
            WeaponPart cylinder = Part("Cylinder");
            cylinder.Transform.SetLocalPositionAndRotation(cylinder.Position, Quaternion.AngleAxis(-_angle, Vector3.forward) * cylinder.Rotation);
        }
    }
}
