using System.Collections;
using GranVia.Gameplay.Upgrades.Tree;
using UnityEngine;

namespace GranVia.Gameplay.Lab
{
    /// <summary>
    /// Campana de la danza: la danza macabra. Se lanza y, donde cae, todos los que la oyen se paran a bailar (brincan y
    /// giran) sin miedo a nada mientras suena. Ese rato son tuyos. Clic derecho: baile al instante donde se mira.
    /// </summary>
    public sealed class DanceBell : LabWeapon
    {
        private float _duration = 7f;
        private float _radius = 10f;

        public override string Name => "Campana de la danza";
        public override string Description => "Clic: lanza la campana; los de alrededor bailan. Clic derecho: baile donde miras.";
        public override UpgradeGlyph Glyph => UpgradeGlyph.Bell;
        public override float Interval => 1f;
        public override bool Hand => true;

        public override void OnPress()
        {
            Throw(13f, 0.8f, center => Run(Dancefloor(center, _radius, _duration)));
        }

        public override void OnAltPress()
        {
            if (AimPoint(60f, out RaycastHit hit))
            {
                Run(Dancefloor(hit.point, _radius * 0.6f, _duration * 0.6f));
            }
        }

        private static IEnumerator Dancefloor(Vector3 center, float radius, float duration)
        {
            Ring(center, radius, duration);
            float start = Time.time;
            float nextBeat = 0f;
            int beat = 0;
            while (Time.time - start < duration)
            {
                if (Time.time >= nextBeat)
                {
                    // Cada compás renueva el baile (1 s más) a quien esté dentro: si se acaba la campana, paran enseguida.
                    nextBeat = Time.time + 0.45f;
                    Dance(center, radius, 1f);
                    if (InkFx.Instance != null)
                    {
                        // Notas de humo que saltan alrededor, al ritmo.
                        float a = beat * 2.4f;
                        Vector3 note = center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius * Random.Range(0.3f, 0.9f) + Vector3.up * 2.2f;
                        InkFx.Instance.Smoke(note, 2, 0.15f, new Vector2(0.18f, 0.32f), new Vector2(0.5f, 0.8f), Vector3.up * 0.9f, InkFx.ShadowViolet);
                    }

                    if (beat++ % 2 == 0)
                    {
                        Ring(center, radius * 0.3f, 0.05f);
                    }
                }

                yield return null;
            }
        }

        public override void Settings()
        {
            _duration = Slider("Duración (s)", _duration, 2f, 20f);
            _radius = Slider("Radio (m)", _radius, 3f, 30f);
        }
    }
}
