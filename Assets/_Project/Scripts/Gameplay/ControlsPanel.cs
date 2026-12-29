using System.Collections.Generic;
using GranVia.Gameplay.Upgrades;
using GranVia.Gameplay.Upgrades.Tree;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La página de controles de la pausa: cada cosa que se puede hacer, con su tecla y su botón del mando (ver
    /// <see cref="Controls"/>). Se lee mejor la columna de lo que se está usando. Las habilidades salen al conseguirlas, que
    /// el árbol no las cuenta antes.
    /// </summary>
    internal sealed class ControlsPanel
    {
        private const float LineStep = 40f;
        private const float LineSize = 24f;
        private const float Width = 1080f;

        /// <summary>Dónde empieza cada columna, medido desde la izquierda de la tabla.</summary>
        private const float KeysX = 460f;
        private const float PadX = 780f;

        /// <summary>De arriba a la primera línea, y de la última al botón de volver.</summary>
        private const float Head = 176f;
        private const float Foot = 30f;
        private const float BackWidth = 420f;
        private const float BackHeight = 52f;

        private readonly struct Line
        {
            public readonly string Action;
            public readonly string Keys;
            public readonly string Pad;

            public Line(string action, string keys, string pad)
            {
                Action = action;
                Keys = keys;
                Pad = pad;
            }
        }

        private readonly List<Line> _lines = new List<Line>();
        private bool _pressed;
        private bool _held;

        public bool IsOpen { get; private set; }

        private static TreeAudio Audio => UpgradeTreeMenu.Instance != null ? UpgradeTreeMenu.Instance.Audio : null;

        public void Open()
        {
            IsOpen = true;
            _pressed = _held = false;
            Fill();
        }

        private void Close()
        {
            IsOpen = false;
            Audio?.Close();
        }

        /// <summary>Al volver, <see cref="IsOpen"/> pasa a false.</summary>
        public void Tick(Mouse mouse)
        {
            if (Controls.BackPressed || Controls.AcceptPressed)
            {
                Close();
                return;
            }

            if (mouse == null)
            {
                return;
            }

            Vector2 raw = mouse.position.ReadValue();
            bool over = BackRect.Contains(new Vector2(raw.x, Screen.height - raw.y));
            if (mouse.leftButton.wasPressedThisFrame)
            {
                _pressed = over;
            }

            _held = _pressed && over && mouse.leftButton.isPressed;
            if (mouse.leftButton.wasReleasedThisFrame)
            {
                bool chosen = _pressed && over;
                _pressed = false;
                if (chosen)
                {
                    Close();
                }
            }
        }

        // ------------------------------------------------------------ Qué se puede hacer

        private void Fill()
        {
            _lines.Clear();
            Add(Loc.T("Andar", "Walk"), "WASD", Loc.T("Palanca izquierda", "Left stick"));
            Add(Loc.T("Correr", "Run"), Loc.T("Mayús", "Shift"), Loc.T("Pulsar la palanca izquierda", "Press the left stick"));
            Add(Loc.T("Mirar", "Look"), Loc.T("Ratón", "Mouse"), Loc.T("Palanca derecha", "Right stick"));
            Add(Loc.T("Atacar", "Attack"), Loc.T("Clic", "Click"), Controls.Attack);
            Add(Loc.T("Recargar", "Reload"), "R", Controls.Center);
            Add(Loc.T("Elegir arma", "Choose a weapon"), Loc.T("Mantener E, o del 1 al 8", "Hold E, or 1 to 8"), Loc.F($"Mantener {Controls.Wheel}", $"Hold {Controls.Wheel}"));
            Add(Loc.T("Otra arma del mismo tipo", "Next weapon of that kind"), Loc.T("E y rueda del ratón", "E and mouse wheel"), Loc.F($"{Controls.Wheel} y cruceta", $"{Controls.Wheel} and D-pad"));
            if (Arsenal.Instance != null && Arsenal.Instance.GrenadeCapacity > 0)
            {
                Add(Loc.T("Granada", "Grenade"), "G", Controls.GrenadeKey);
            }

            if (ShadowPower.Instance != null && ShadowPower.Instance.IsUnlocked)
            {
                Add(Loc.T("Sombra", "Shadow"), Loc.T("Clic derecho", "Right click"), Controls.ShadowKey);
            }

            if (Arsenal.Instance != null && Arsenal.Instance.ScytheBoomerangOwned)
            {
                Add(Loc.T("Guadaña errante", "Wandering Scythe"), "Q", Controls.Return);
            }

            DeathAbilities abilities = DeathAbilities.Instance;
            if (abilities != null && abilities.BreathLevel > 0)
            {
                Add(Loc.T("Hálito helado", "Cold Breath"), DeathAbilities.BreathKey, Loc.T("Cruceta arriba", "D-pad up"));
            }

            if (abilities != null && abilities.DanceLevel > 0)
            {
                Add(Loc.T("Danza macabra", "Danse Macabre"), DeathAbilities.DanceKey, Loc.T("Cruceta derecha", "D-pad right"));
            }

            if (CityLife.ChargeShown)
            {
                Add(Loc.T("Oleada negra", "Black Wave"), DeathAbilities.WaveKey, Loc.T("Cruceta abajo", "D-pad down"));
            }

            if (abilities != null && abilities.HourLevel > 0)
            {
                Add(Loc.T("Hora final", "Final Hour"), DeathAbilities.HourKey, Loc.T("Cruceta izquierda", "D-pad left"));
            }

            Add(Loc.T("Árbol de mejoras", "Upgrade tree"), "Tab", Controls.Tree);
            Add(Loc.T("Pausa", "Pause"), "Esc", Controls.Pause);
        }

        private void Add(string action, string keys, string pad) => _lines.Add(new Line(action, keys, pad));

        // ------------------------------------------------------------ Dibujo

        private float Height => Head + _lines.Count * LineStep + Foot + BackHeight;

        private float Top => 0.5f * (Screen.height - Height * HudPainter.Unit);

        private Rect BackRect
        {
            get
            {
                float u = HudPainter.Unit;
                return new Rect(0.5f * (Screen.width - BackWidth * u), Top + (Height - BackHeight) * u, BackWidth * u, BackHeight * u);
            }
        }

        /// <summary>Lo dibuja encima de lo que haya. En OnGUI, solo en Repaint.</summary>
        public void Draw(float alpha)
        {
            if (alpha <= 0f)
            {
                return;
            }

            float u = HudPainter.Unit;
            float top = Top;
            float left = 0.5f * (Screen.width - Width * u);
            if (HudPainter.Begin())
            {
                HudPainter.Ornament(new Vector2(0.5f * Screen.width, top + (35f + MenuStyle.OrnamentDrop) * u), 190f * u, HudPainter.WithAlpha(HudPainter.Bone, 0.4f * alpha));
                MenuStyle.Plate(BackRect, 1f, _held, 0f, alpha);
                HudPainter.End();
            }

            HudPainter.Text(new Rect(0f, top - 10f * u, Screen.width, 90f * u), Loc.T("Controles", "Controls"), MenuStyle.TitleSize, TextAnchor.MiddleCenter,
                HudPainter.WithAlpha(HudPainter.Bone, alpha), FontStyle.Bold);

            float keys = Controls.PadActive ? 0.5f : 1f, pad = 1.5f - keys;
            float y = top + (Head - LineStep - 6f) * u;
            Cell(left + KeysX * u, y, Loc.T("Teclado y ratón", "Keyboard and mouse"), HudPainter.Violet, keys * alpha, FontStyle.Italic);
            Cell(left + PadX * u, y, Loc.T("Mando", "Controller"), HudPainter.Violet, pad * alpha, FontStyle.Italic);
            for (int i = 0; i < _lines.Count; i++)
            {
                y = top + (Head + i * LineStep) * u;
                Cell(left, y, _lines[i].Action, HudPainter.BoneWarm, alpha, FontStyle.Bold);
                Cell(left + KeysX * u, y, _lines[i].Keys, HudPainter.Bone, keys * alpha);
                Cell(left + PadX * u, y, _lines[i].Pad, HudPainter.Bone, pad * alpha);
            }

            MenuStyle.Text(BackRect, Loc.T("Volver", "Back"), TextAnchor.MiddleCenter, 1f, alpha, FontStyle.Bold);
        }

        private static void Cell(float x, float y, string text, Color color, float alpha, FontStyle style = FontStyle.Normal)
        {
            float u = HudPainter.Unit;
            HudPainter.Text(new Rect(x, y, 440f * u, LineStep * u), text, LineSize, TextAnchor.MiddleLeft, HudPainter.WithAlpha(color, alpha), style);
        }
    }
}
