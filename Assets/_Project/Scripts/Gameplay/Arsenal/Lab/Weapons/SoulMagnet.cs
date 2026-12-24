using System.Collections;
using GranVia.Gameplay.Upgrades.Tree;
using UnityEngine;

namespace GranVia.Gameplay.Lab
{
    /// <summary>
    /// Imán de almas: una granada de tinta que, al caer, abre un remolino violeta. La gente de alrededor corre hacia él
    /// en espiral y el centro se traga a quien llega. Al final implosiona en una explosión.
    /// </summary>
    public sealed class SoulMagnet : LabWeapon
    {
        private float _duration = 3.5f;
        private float _radius = 18f;
        private float _swallow = 1.5f;
        private float _finalBlast = 6f;

        /// <summary>Dónde está el remolino abierto; null si no hay ninguno (pruebas).</summary>
        public static Vector3? Center { get; private set; }

        public override string Name => "Imán de almas";
        public override string Description => "Clic: lanza el imán. Atrae a la gente en espiral, se traga a los del centro y revienta.";
        public override UpgradeGlyph Glyph => UpgradeGlyph.Aura;
        public override float Interval => 1.2f;
        public override bool Hand => true;
        public override bool Owned => Arsenal != null && Arsenal.SoulMagnetOwned;

        public override void OnPress()
        {
            Throw(15f, 0.9f, center => Run(Vortex(center)));
        }

        private IEnumerator Vortex(Vector3 center)
        {
            Center = center;
            Ring(center, _radius * 0.5f, _duration);
            float start = Time.time;
            float nextSwallow = 0f;
            float nextRing = 0f;
            float angle = 0f;
            while (Time.time - start < _duration)
            {
                float t = (Time.time - start) / _duration;
                Pull(center, _radius);
                angle += Time.deltaTime * Mathf.Lerp(4f, 11f, t);

                // Brazos del remolino: humo violeta girando hacia dentro, cada vez más deprisa.
                if (InkFx.Instance != null)
                {
                    for (int arm = 0; arm < 3; arm++)
                    {
                        float a = angle + arm * 2.094f;
                        float r = Mathf.Lerp(3.5f, 0.6f, Mathf.Repeat(Time.time * 1.7f + arm * 0.33f, 1f));
                        Vector3 point = center + new Vector3(Mathf.Cos(a) * r, 0.3f + r * 0.15f, Mathf.Sin(a) * r);
                        InkFx.Instance.Smoke(point, 1, 0.1f, new Vector2(0.2f, 0.45f), new Vector2(0.35f, 0.6f), Vector3.up * 0.4f,
                            arm == 0 ? InkFx.Hex(0x2A2236) : InkFx.Hex(0x6A5A86));
                    }
                }

                if (Time.time >= nextSwallow)
                {
                    nextSwallow = Time.time + 0.2f;
                    KillAround(center, _swallow);
                }

                if (Time.time >= nextRing)
                {
                    nextRing = Time.time + 0.6f;
                    Ring(center, Mathf.Lerp(4f, 1.5f, t), 0.2f, InkFx.Hex(0x6A5A86));
                }

                yield return null;
            }

            Center = null;
            InkPuff(center + Vector3.up * 0.5f);
            Blast(center, _finalBlast, 14f);
            Shake(0.6f);
        }

        public override void Settings()
        {
            _duration = Slider("Duración (s)", _duration, 1f, 8f);
            _radius = Slider("Radio de atracción (m)", _radius, 4f, 40f);
            _swallow = Slider("Radio que traga (m)", _swallow, 0.5f, 4f);
            _finalBlast = Slider("Explosión final (m)", _finalBlast, 0f, 12f);
        }
    }
}
