using System.Collections;
using GranVia.Gameplay.Upgrades.Tree;
using Unity.Entities;
using UnityEngine;

namespace GranVia.Gameplay.Lab
{
    /// <summary>
    /// Plaga encadenada: el dedo suelta un rayo de tinta violeta. Al que toca le mata como el toque de la mano, y desde
    /// él la tinta salta a los de alrededor, y de esos a otros, cada vez a menos.
    /// </summary>
    public sealed class PlagueChain : LabWeapon
    {
        private sealed class Count
        {
            public int Kills;
        }

        private float _range = 35f;
        private float _hop = 7f;
        private float _delay = 0.12f;
        private float _branches = 3f;
        private float _depth = 4f;
        private float _maxKills = 40f;

        public override string Name => "Plaga encadenada";
        public override string Description => "Clic: rayo desde el dedo. Mata al tocado y salta a los de alrededor, en cadena.";
        public override UpgradeGlyph Glyph => UpgradeGlyph.Plague;
        public override float Interval => 0.6f;
        public override bool Hand => true;

        public override void OnPress()
        {
            DeathArmView.Instance?.Glow(1f);
            Recoil(0.4f, 0.4f);
            if (!PickAgent(_range, out Entity agent, out Vector3 chest))
            {
                // Al aire: el rayo sale igual y se pierde.
                Vector3 end = AimPoint(_range, out RaycastHit hit) ? hit.point : AimRay.GetPoint(_range * 0.5f);
                Bolt(Muzzle, end, 0.2f, 0.05f);
                return;
            }

            Bolt(Muzzle, chest, 0.4f, 0.08f);
            Strike(agent, chest);
            Run(Spread(chest, 1, new Count { Kills = 1 }));
        }

        private static void Strike(Entity agent, Vector3 chest)
        {
            KillTouch(agent, chest);
            InkBurst(chest, 6);
        }

        private IEnumerator Spread(Vector3 from, int generation, Count count)
        {
            yield return new WaitForSeconds(_delay);
            int branches = Mathf.Max(1, Mathf.RoundToInt(_branches) - (generation - 1) / 2);
            for (int i = 0; i < branches && count.Kills < _maxKills; i++)
            {
                if (!RandomAgentNear(from, _hop, out Entity agent, out Vector3 chest))
                {
                    break;
                }

                Bolt(from, chest, 0.35f, Mathf.Lerp(0.07f, 0.035f, generation / Mathf.Max(1f, _depth)));
                Strike(agent, chest);
                count.Kills++;
                if (generation < Mathf.RoundToInt(_depth))
                {
                    Run(Spread(chest, generation + 1, count));
                }
            }
        }

        public override void Settings()
        {
            _range = Slider("Alcance del dedo (m)", _range, 5f, 80f);
            _hop = Slider("Salto (m)", _hop, 2f, 20f);
            _delay = Slider("Retardo por salto (s)", _delay, 0f, 0.5f);
            _branches = Slider("Ramas", _branches, 1f, 6f);
            _depth = Slider("Saltos seguidos", _depth, 1f, 10f);
            _maxKills = Slider("Máximo de muertos", _maxKills, 5f, 300f);
        }
    }
}
