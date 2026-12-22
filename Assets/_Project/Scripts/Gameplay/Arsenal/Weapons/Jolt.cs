using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>Un muelle con freno que vuelve a cero: un golpe le da velocidad, se pasa un poco y se asienta.</summary>
    internal struct Jolt
    {
        public Vector3 Value;
        public Vector3 Speed;

        public void Hit(Vector3 speed) => Speed += speed;

        public void Step(float stiffness, float damping, float deltaTime)
        {
            float frequency = Mathf.Sqrt(Mathf.Max(stiffness, 0.01f));
            int steps = Mathf.CeilToInt(deltaTime * frequency / 0.4f);
            float step = deltaTime / Mathf.Max(steps, 1);
            for (int i = 0; i < steps; i++)
            {
                Speed += (-stiffness * Value - 2f * damping * frequency * Speed) * step;
                Value += Speed * step;
            }
        }
    }
}
