using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Reguero de pólvora (<see cref="PrestigeSkill.Powder"/>): las balas de la metralleta van dejando pólvora donde pegan. Al soltar el
    /// gatillo, o al acabarse el cargador, prende por una punta y el reguero va explotando hasta la otra.
    /// </summary>
    internal sealed class PowderSkill
    {
        private const float MaxDistance = 28f; // Más lejos no se vería.
        private const float MinGap = 1.4f; // Dos cargas pegadas serían una sola.
        private const float SlowestFuse = 16f; // m/s
        private const float LongestBurn = 1.4f; // Lo que tarda, como mucho, el reguero entero.
        private const float Impulse = 8f;

        private sealed class Trail
        {
            public readonly List<Vector3> Points = new List<Vector3>();
            public LineRenderer Line;
            public bool Lit;
            public Vector3 Spark;
            public float Speed;
            public float NextWisp;
        }

        private readonly List<Trail> _burning = new List<Trail>();
        private Trail _open;
        private int _bullets;

        public string Status => _open == null ? "Dispara barriendo la calle y suelta" : $"Cargas: {_open.Points.Count} de {Most} · suelta y prende";

        private static int Most => Mathf.Max(2, Mathf.RoundToInt(Prestige.Values.PowderMax));

        public void Drop()
        {
            if (_open != null)
            {
                _burning.Add(_open);
            }

            _open = null;
            _bullets = 0;
            _burning.ForEach(End);
            _burning.Clear();
        }

        /// <summary>Una bala ha pegado ahí.</summary>
        public void Spill(Arsenal arsenal, Vector3 hit)
        {
            if (++_bullets < Mathf.RoundToInt(Prestige.Values.PowderBullets) && _open != null)
            {
                return;
            }

            Vector3 feet = arsenal.Player.transform.position;
            Vector3 flat = Vector3.ProjectOnPlane(hit - feet, Vector3.up);
            Vector3 at = feet + Vector3.ClampMagnitude(flat, MaxDistance);
            if (Prestige.SolidDistance(new Vector3(at.x, feet.y + 2f, at.z), Vector3.down, 8f, out RaycastHit floor) < 8f)
            {
                at = floor.point;
            }
            else
            {
                at.y = feet.y;
            }

            if (_open == null)
            {
                _open = new Trail { Line = NewLine() };
            }

            List<Vector3> points = _open.Points;
            if (points.Count > 0 && Vector3.Distance(points[points.Count - 1], at) < MinGap)
            {
                return; // La siguiente bala lo intenta otra vez.
            }

            _bullets = 0;
            points.Add(at);
            InkFx.Instance.Footstep(at, InkFx.Ember, 1.1f);
            InkFx.Instance.Splash(at + Vector3.up * 0.1f, Vector3.up, 5, new Vector2(2f, 4.5f), new Vector2(0.03f, 0.08f), InkFx.Ink, 0.6f);
            Draw(_open, at);
            if (points.Count >= Most)
            {
                Light(arsenal);
            }
        }

        public void Tick(Arsenal arsenal)
        {
            if (_open != null)
            {
                Smoulder(_open);
                if (!arsenal.TriggerHeld || arsenal.Current != WeaponId.Smg || Time.time - arsenal.LastGunShot > 0.3f)
                {
                    Light(arsenal);
                }
            }

            for (int i = _burning.Count - 1; i >= 0; i--)
            {
                if (!Burn(arsenal, _burning[i]))
                {
                    End(_burning[i]);
                    _burning.RemoveAt(i);
                }
            }
        }

        /// <summary>Prende por la punta más cercana al jugador: el fuego se aleja de él.</summary>
        private void Light(Arsenal arsenal)
        {
            Trail trail = _open;
            _open = null;
            _bullets = 0;
            List<Vector3> points = trail.Points;
            if (points.Count == 0)
            {
                End(trail);
                return;
            }

            Vector3 feet = arsenal.Player.transform.position;
            if ((points[0] - feet).sqrMagnitude > (points[points.Count - 1] - feet).sqrMagnitude)
            {
                points.Reverse();
            }

            float length = 0f;
            for (int i = 1; i < points.Count; i++)
            {
                length += Vector3.Distance(points[i - 1], points[i]);
            }

            trail.Lit = true;
            trail.Spark = points[0];
            trail.Speed = Mathf.Max(SlowestFuse, length / LongestBurn);
            _burning.Add(trail);
            arsenal.Sounds.Pin();
        }

        /// <summary>La chispa corre por el reguero y cada carga estalla al llegar; una por fotograma como mucho.</summary>
        private static bool Burn(Arsenal arsenal, Trail trail)
        {
            float left = trail.Speed * Time.deltaTime;
            List<Vector3> points = trail.Points;
            while (points.Count > 0)
            {
                Vector3 to = points[0] - trail.Spark;
                float distance = to.magnitude;
                if (distance > left)
                {
                    trail.Spark += to * (left / distance);
                    break;
                }

                left -= distance;
                trail.Spark = points[0];
                points.RemoveAt(0);
                Explode(arsenal, trail.Spark);
                break;
            }

            if (points.Count == 0)
            {
                return false;
            }

            // Chispas por encima de las cabezas: por el suelo no se vería correr.
            InkFx.Instance.Splash(trail.Spark + Vector3.up * 0.2f, Vector3.up, 3, new Vector2(5f, 9f), new Vector2(0.03f, 0.08f), Random.value < 0.5f ? InkFx.Ember : InkFx.Gold, 0.35f);
            PrestigeFx.Wisps(trail.Spark + Vector3.up * 1.4f, 1, 0.2f, Vector3.up * 2f, 0.35f, 0.5f, 0.5f);
            Draw(trail, trail.Spark);
            Smoulder(trail);
            return true;
        }

        private static void Explode(Arsenal arsenal, Vector3 at)
        {
            float radius = Prestige.Values.PowderBlast + 0.15f * arsenal.CursedLevel;
            arsenal.Blast(at + Vector3.up * 0.2f, radius, Impulse, loudness: 0.6f);
            Vector3 high = at + Vector3.up * 2f;
            InkFx.Instance.Smoke(high, 2, radius * 0.3f, new Vector2(0.7f, 1.2f), new Vector2(0.4f, 0.7f), Vector3.up * 1.8f, InkFx.Hex(0x6A54B0));
            InkFx.Instance.Splash(at + Vector3.up * 0.4f, Vector3.up, 8, new Vector2(4f, 9f), new Vector2(0.05f, 0.12f), InkFx.Ink, 0.7f);
            Rumble.Pulse(0.35f, 0.4f, 0.12f);
        }

        /// <summary>De cada carga sube un hilo de humo: se ve por dónde va el reguero aunque la gente lo pise.</summary>
        private static void Smoulder(Trail trail)
        {
            if (Time.time < trail.NextWisp)
            {
                return;
            }

            trail.NextWisp = Time.time + 0.12f;
            foreach (Vector3 point in trail.Points)
            {
                PrestigeFx.Wisps(point + Vector3.up * Random.Range(0.4f, 1.9f), 1, 0.08f, Vector3.up * 1.5f, 0.24f, 0.7f, 0.45f);
            }
        }

        /// <summary>La raya del suelo, de la punta que se da hasta el final.</summary>
        private static void Draw(Trail trail, Vector3 tip)
        {
            LineRenderer line = trail.Line;
            int extra = trail.Lit ? 1 : 0;
            line.positionCount = trail.Points.Count + extra;
            if (extra > 0)
            {
                line.SetPosition(0, tip + Vector3.up * 0.05f);
            }

            float length = 0f;
            for (int i = 0; i < trail.Points.Count; i++)
            {
                line.SetPosition(i + extra, trail.Points[i] + Vector3.up * 0.05f);
                length += i > 0 ? Vector3.Distance(trail.Points[i - 1], trail.Points[i]) : 0f;
            }

            line.textureScale = new Vector2(Mathf.Max(1f, length / 2.5f), 1f);
        }

        private static void End(Trail trail)
        {
            if (trail.Line != null)
            {
                Object.Destroy(trail.Line.gameObject);
            }
        }

        private static LineRenderer NewLine()
        {
            var line = new GameObject("Reguero de pólvora").AddComponent<LineRenderer>();
            line.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward); // Tumbada en el suelo.
            line.sharedMaterial = InkFx.Instance.StrokeMaterial;
            line.alignment = LineAlignment.TransformZ;
            line.textureMode = LineTextureMode.Stretch;
            line.numCornerVertices = 3;
            line.widthMultiplier = 0.42f;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.positionCount = 0;
            var block = new MaterialPropertyBlock();
            block.SetColor("_EdgeColor", InkFx.Ember);
            block.SetColor("_Tint", InkFx.Ink);
            line.SetPropertyBlock(block);
            return line;
        }
    }
}
