using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using GranVia.Gameplay.Upgrades.Tree;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Entre bastidores del menú de prestigio (<see cref="PrestigeMenu"/>), para que al abrirlo no haya tirón. Al entrar en el mapa, con la pantalla de
    /// carga delante, ensaya lo que se pinta en la pantalla; mientras se mira el árbol o el resumen final, trae del disco las armas y las prepara en la
    /// tarjeta gráfica, un poco en cada fotograma. Lo que trae se queda aquí hasta salir del mapa.
    /// </summary>
    [AddComponentMenu("")]
    internal sealed class PrestigeBackstage : MonoBehaviour
    {
        private const float SettleSeconds = 0.5f; // Dice que ya lo ha traducido todo, pero la gráfica aún sigue un rato.
        private const int RestFrames = 3; // Entre un ensayo y otro.
        private const int Chunk = 2; // Las letras, de dos en dos.
        private const double ChunkSeconds = 0.0008; // Y todos los trozos que quepan en este rato de cada fotograma.

        private static PrestigeBackstage _instance;

        private PrestigeStage _stage;
        private PrestigeEvolution _evolution;
        private bool _translating;
        private float _translated = -1f; // Cuándo acabó de traducir.
        private int _rehearsed;
        private int _rest;
        private int _showing; // Las pasadas a la pantalla ya ensayadas...
        private bool _shown; // ...y si ya son todas.
        private List<(string Text, FontStyle Font)> _texts;
        private int _text, _letter; // Por dónde va trazando letras.
        private bool _done;
        private bool _open;
        private int _asked;

        /// <summary>
        /// Al entrar en el mapa: lo que se pinta en la pantalla. Es lo único que la gráfica no sabe traducir en otros hilos, y la primera vez en cada
        /// ordenador son tres parones de hasta 50 ms.
        /// </summary>
        public static void Begin()
        {
            Find();
            _instance._stage.Rehearse(() => { }); // Copiar y difuminar la imagen del arma.
            _instance.enabled = true;
        }

        /// <summary>Se llama en cada fotograma en el que se podría abrir el menú, y va adelantando trabajo. Si se deja de llamar, se para.</summary>
        public static void Prepare()
        {
            Find();
            _instance._asked = Time.frameCount;
            _instance.enabled = !_instance._done;
        }

        /// <summary>Se abre el menú: con lo que ya hubiera preparado, y el resto de golpe. La evolución es nueva cada vez.</summary>
        public static void Open(out PrestigeStage stage, out PrestigeEvolution evolution)
        {
            Find();
            stage = _instance._stage;
            evolution = _instance._evolution ?? new PrestigeEvolution(stage);
            _instance._evolution = null;
            _instance._open = true;
        }

        /// <summary>El menú se ha cerrado.</summary>
        public static void Close()
        {
            if (_instance != null)
            {
                _instance._stage.Release();
                _instance._open = false;
                _instance._done = false; // La evolución se ha ido con él.
            }
        }

        private static void Find()
        {
            if (_instance == null)
            {
                _instance = new GameObject(nameof(PrestigeBackstage)).AddComponent<PrestigeBackstage>();
                _instance.useGUILayout = false;
                _instance._stage = new PrestigeStage();
            }
        }

        private void OnDestroy() => _stage?.Dispose();

        private void LateUpdate()
        {
            bool wanted = !_open && Time.frameCount - _asked <= 1;
            _done = wanted && Step();
            enabled = !_shown || (wanted && !_done); // Parado, hasta que lo vuelvan a pedir.
        }

        /// <summary>Una cosa más, la que toque. Cierto cuando no queda ninguna.</summary>
        private bool Step()
        {
            if (!_stage.Ready)
            {
                return true;
            }

            TreeAudio.ComputeInk();
            _evolution ??= new PrestigeEvolution(_stage);
            if (!_evolution.Prepare())
            {
                return false;
            }

            if (!_translating)
            {
                _translating = true;
                _stage.Translate(_evolution.Meshes());
                return false;
            }

            return Settled() && Rehearse();
        }

        /// <summary>La gráfica ya ha traducido todo y ha descansado.</summary>
        private bool Settled()
        {
            if (_translated < 0f && _stage.Translated)
            {
                _translated = Time.unscaledTime;
            }

            return _translated >= 0f && Time.unscaledTime - _translated > SettleSeconds;
        }

        /// <summary>Las armas, una cada pocos fotogramas. Una sola vez en cada mapa.</summary>
        private bool Rehearse()
        {
            if (_rehearsed >= PrestigeDialView.Arms)
            {
                return _texts != null && _text >= _texts.Count;
            }

            if (_rest-- <= 0)
            {
                _rest = RestFrames;
                _stage.Rehearse(() => _evolution.DrawPieces(_rehearsed));
                _rehearsed++;
            }

            return false;
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            if (_shown)
            {
                Write();
            }
            else
            {
                if (_showing == 0 && PrestigeMenu.TabUnlocked)
                {
                    WriteAll();
                }

                _shown = !_stage.Ready || _stage.RehearseShow(_showing++);
            }
        }

        /// <summary>
        /// Con la pestaña ya abierta, todas las letras en la carga, las de cada fuente juntas: a las del ruso, el chino, el japonés y el coreano, añadirles
        /// una cuesta casi lo mismo que añadirles cien.
        /// </summary>
        private static void WriteAll()
        {
            var letters = new Dictionary<Font, StringBuilder>();
            foreach ((string text, FontStyle style) in PrestigeMenu.Texts())
            {
                Font font = GameFonts.For(style, text);
                if (!letters.TryGetValue(font, out StringBuilder all))
                {
                    letters.Add(font, all = new StringBuilder());
                }

                all.Append(text);
            }

            foreach (KeyValuePair<Font, StringBuilder> one in letters)
            {
                HudText.Measure(one.Value.ToString(), 10, one.Key, out _); // El tamaño da igual: se trazan una vez para todos.
            }
        }

        /// <summary>Traza unas pocas letras de lo que escribe el menú: la primera vez que sale una letra, o dos seguidas, hay que dibujarla y medirlas.</summary>
        private void Write()
        {
            _texts ??= PrestigeMenu.Texts();
            long until = Stopwatch.GetTimestamp() + (long)(ChunkSeconds * Stopwatch.Frequency);
            while (_text < _texts.Count && Stopwatch.GetTimestamp() < until)
            {
                (string text, FontStyle font) = _texts[_text];
                string piece = text.Substring(_letter, Mathf.Min(Chunk + 1, text.Length - _letter)); // Con la primera del siguiente: también cuenta la pareja.
                HudText.Measure(piece, 10, GameFonts.For(font, text), out _); // El tamaño da igual: se trazan una vez para todos.
                _letter += Chunk;
                if (_letter >= text.Length)
                {
                    _text++;
                    _letter = 0;
                }
            }
        }
    }
}
