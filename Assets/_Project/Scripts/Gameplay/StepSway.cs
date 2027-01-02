using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Cómo llevan los brazos el paso al andar y al correr (la mano suelta y las armas): un vaivén redondo, al compás de
    /// los pasos de la cámara (<see cref="FirstPersonPlayer.StepPhase"/>), y una postura de carrera, algo más baja y
    /// recogida. Ni lo ancho ni lo rápido dependen de los metros por segundo: con «Zancada» se corre más, pero el arma
    /// se mueve igual. Al atacar o recargar la postura se deshace enseguida y el vaivén casi se para.
    /// </summary>
    internal sealed class StepSway
    {
        // Metros y grados a cada lado del reposo, en el espacio de la cámara. Lateral, una vez cada dos pasos; vertical, en cada uno.
        private static readonly Vector3 WalkMove = new Vector3(0.006f, 0.0035f, 0.002f);
        private static readonly Vector3 RunMove = new Vector3(0.013f, 0.005f, 0.005f);
        private static readonly Vector3 WalkTurn = new Vector3(0.25f, 0.5f, 0.6f);
        private static readonly Vector3 RunTurn = new Vector3(0.5f, 1.3f, 1.6f);

        /// <summary>La postura de carrera: baja un poco, se recoge hacia el cuerpo y se ladea hacia dentro.</summary>
        private static readonly Vector3 RunPosePosition = new Vector3(-0.012f, -0.022f, -0.015f);
        private static readonly Vector3 RunPoseAngles = new Vector3(5f, -4f, 3.5f);

        /// <summary>Lo que queda del vaivén mientras las manos hacen otra cosa.</summary>
        private const float BusySway = 0.35f;
        private const float BusyHold = 0.45f; // Segundos tras el último golpe o disparo antes de volver a la postura.
        private const float BusyTime = 0.05f;
        private const float FreeTime = 0.2f;

        private float _busyLeft;
        private float _free = 1f; // 1: las manos solo llevan el arma; 0: están usándola.
        private float _freeSpeed;

        public Vector3 Position { get; private set; }

        /// <summary>Cabeceo (positivo, hacia abajo), giro y ladeo, en grados.</summary>
        public Vector3 Angles { get; private set; }

        public void Step(FirstPersonPlayer player, bool busy, float deltaTime)
        {
            if (deltaTime <= 0f)
            {
                return;
            }

            _busyLeft = busy ? BusyHold : Mathf.Max(0f, _busyLeft - deltaTime);
            bool held = _busyLeft > 0f;
            _free = Mathf.SmoothDamp(_free, held ? 0f : 1f, ref _freeSpeed, held ? BusyTime : FreeTime, Mathf.Infinity, deltaTime);

            float run = player.RunWeight;
            float sway = player.StepWeight * Mathf.Lerp(BusySway, 1f, _free);
            float step = player.StepPhase;
            float stride = 0.5f * step;

            // Cada eje llega un poco después que el anterior: el peso del arma tira de la muñeca.
            Vector3 move = Vector3.Lerp(WalkMove, RunMove, run) * sway;
            Vector3 turn = Vector3.Lerp(WalkTurn, RunTurn, run) * sway;
            float pose = Mathf.SmoothStep(0f, 1f, run) * _free;
            Position = new Vector3(Mathf.Sin(stride - 0.3f) * move.x, Mathf.Cos(step - 0.7f) * move.y, Mathf.Sin(step - 0.7f) * move.z)
                       + RunPosePosition * pose;
            Angles = new Vector3(-Mathf.Cos(step - 1.3f) * turn.x, Mathf.Sin(stride - 0.6f) * turn.y, -Mathf.Sin(stride - 0.9f) * turn.z)
                     + RunPoseAngles * pose;
        }
    }
}
