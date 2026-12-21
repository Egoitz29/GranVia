using UnityEngine;

namespace GranVia.Gameplay.Lab
{
    /// <summary>Rayo quebrado de tinta luminosa entre dos puntos, que tiembla y se apaga (ver <see cref="LabWeapon"/>).</summary>
    public sealed class LabBolt : MonoBehaviour
    {
        private const int Points = 9;

        private static Material _material;

        private LineRenderer _line;
        private Vector3 _from;
        private Vector3 _to;
        private Color _color;
        private float _life;
        private float _age;
        private float _width;
        private float _nextJitter;

        public static void Spawn(Vector3 from, Vector3 to, Color color, float life, float width)
        {
            if (_material == null)
            {
                _material = InkFx.Additive("Rayo del laboratorio", InkFx.Glow, 2.2f, true);
            }

            var bolt = new GameObject("Rayo").AddComponent<LabBolt>();
            bolt._from = from;
            bolt._to = to;
            bolt._color = color;
            bolt._life = Mathf.Max(0.05f, life);
            bolt._width = width;
            bolt._line = bolt.gameObject.AddComponent<LineRenderer>();
            bolt._line.sharedMaterial = _material;
            bolt._line.positionCount = Points;
            bolt._line.textureMode = LineTextureMode.Stretch;
            bolt._line.numCapVertices = 2;
            bolt._line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            bolt._line.receiveShadows = false;
            bolt.Jitter();
        }

        private void Jitter()
        {
            Vector3 along = _to - _from;
            float length = along.magnitude;
            Vector3 side = Vector3.Cross(along, Vector3.up).normalized;
            Vector3 up = Vector3.Cross(side, along).normalized;
            for (int i = 0; i < Points; i++)
            {
                float t = i / (Points - 1f);
                float wobble = (i == 0 || i == Points - 1) ? 0f : Mathf.Min(0.35f, length * 0.06f);
                _line.SetPosition(i, _from + along * t + side * Random.Range(-wobble, wobble) + up * Random.Range(-wobble, wobble));
            }

            _nextJitter = _age + 0.04f;
        }

        private void Update()
        {
            _age += Time.deltaTime;
            if (_age >= _life)
            {
                Destroy(gameObject);
                return;
            }

            if (_age >= _nextJitter)
            {
                Jitter();
            }

            float fade = 1f - _age / _life;
            Color color = _color;
            color.a = fade;
            _line.startColor = color;
            _line.endColor = color;
            _line.widthMultiplier = _width * (0.6f + 0.4f * fade);
        }
    }
}
