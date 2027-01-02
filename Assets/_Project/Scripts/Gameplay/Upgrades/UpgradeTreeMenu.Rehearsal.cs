using System;
using UnityEngine;

namespace GranVia.Gameplay.Upgrades
{
    /// <summary>
    /// El ensayo del árbol. La primera vez que se abría en cada partida daba un tirón de 50 ms, y al señalar la primera mejora, otro de 90: hay que
    /// trazar las letras, buscar en las fuentes de Windows la flecha de las fichas (la letra del juego no la tiene), traducir el código y encender el
    /// desenfoque de la calle. Por eso al entrar en el mapa se pinta todo una vez, tan transparente que no se ve, con la pantalla de carga delante.
    /// </summary>
    public sealed partial class UpgradeTreeMenu
    {
        private const float Unseen = 0.0001f; // Una opacidad que no llega a cambiar ningún píxel.
        private const float RehearsedBlur = 0.002f; // Lo mínimo con lo que se enciende el desenfoque. Basta un fotograma, el primero.

        private int _firstFrame;
        private bool _rehearsed;

        /// <summary>En el primer repintado del mapa: el árbol, como sale en una partida nueva, y la ficha de cada mejora.</summary>
        private void Rehearse()
        {
            if (_rehearsed || _openedAt >= 0f || !EnsureBuilt())
            {
                return;
            }

            _rehearsed = true;
            float now = Time.unscaledTime;
            UpdateStates(now, null);
            FitView(true);
            UpdateView(0f);
            Animate(now, 0f);
            Paint(Unseen);

            Trace(_tipTitle, upgrade => upgrade.DisplayName);
            Trace(_tipBody, upgrade => upgrade.Description);
            Trace(_tipFlavor, upgrade => upgrade.Flavor);
            _tooltipAmount = 1f;
            foreach (Node node in _nodes)
            {
                node.Vis = Visibility.Revealed;
                _tooltipNode = node;
                DrawTooltip(now, Unseen);
            }

            _tooltipAmount = 0f;
            _builtFor = null; // Este árbol se tira: el de verdad se hace al abrirlo.
        }

        /// <summary>Traza de una vez las letras de un texto de todas las fichas. En las fuentes del chino o el ruso, ir ficha a ficha tarda el triple.</summary>
        private void Trace(GUIStyle style, Func<UpgradeDefinition, string> read)
        {
            _text.Clear();
            foreach (Node node in _nodes)
            {
                _text.Append(node.IsRoot ? null : read(node.Upgrade));
            }

            string letters = _text.ToString();
            Fit(style, letters).CalcHeight(Measured(letters), Screen.width);
        }
    }
}
