using GranVia.Gameplay.Upgrades.Tree;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Marcador de la Sombra, abajo a la izquierda (enfrente de las armas): una ficha como las de
    /// <see cref="ArsenalHud"/> con el icono de la mejora que la desbloquea y el botón derecho del ratón como tecla.
    /// Recargando, la ficha está apagada y se llena de tinta violeta de abajo arriba, con los segundos al lado; al
    /// quedar lista da un salto, se enciende en hueso y suelta un anillo de pluma. Sin la Sombra comprada no sale.
    /// </summary>
    internal sealed class ShadowHud : MonoBehaviour
    {
        private const float TileSize = 58f; // Como las fichas de las armas.
        private const float ReadyFlash = 0.55f;

        // Lo que ocupan la ficha y el icono dentro de su celda del atlas (de abajo arriba): entre esos topes sube la tinta.
        private const float TileBottom = 0.09f, TileTop = 0.91f;

        private ShadowPower _power;
        private FirstPersonPlayer _player;

        // Los segundos, rehechos solo al cambiar.
        private int _secondsShown = -1;
        private string _secondsText;

        private void Awake()
        {
            _power = GetComponent<ShadowPower>();
            useGUILayout = false; // Todo va por coordenadas: sin la pasada de Layout.
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || !_power.IsUnlocked || GameInput.MenuOpen || GameInput.Cinematic)
            {
                return;
            }

            if (_player == null)
            {
                _player = FindAnyObjectByType<FirstPersonPlayer>();
            }

            if (_player == null || !_player.IsFirstPerson || !HudPainter.Begin())
            {
                return;
            }

            float u = HudPainter.Unit;
            float remaining = _power.SecondsLeft;
            bool ready = remaining <= 0f;
            float flash = ready ? Mathf.Clamp01(1f - _power.SinceReady / ReadyFlash) : 0f; // 1 al quedar lista, 0 al acabar el gesto.

            // Encima de la ayuda de teclas y debajo de la ficha de la bandada.
            var center = new Vector2(70f * u, Screen.height - 98f * u);
            float size = TileSize * u * (1f + 0.22f * flash * flash);
            HudPainter.InkBacking(center + new Vector2(50f * u, 0f), new Vector2(340f, 170f) * u, 0.95f, new Vector2(0f, Screen.height));
            HudPainter.Glow(center + new Vector2(0f, 5f * u), Vector2.one * size * 1.6f, HudPainter.WithAlpha(HudPainter.Ink, 0.6f));
            if (ready)
            {
                DrawReady(center, size, flash, u);
            }
            else
            {
                DrawRecharge(center, size, _power.Readiness, u);
            }

            DrawKey(center + new Vector2(-0.46f, -0.46f) * size, ready, u);
            HudPainter.End();

            float textX = center.x + 44f * u;
            HudPainter.Text(new Rect(textX, center.y - (ready ? 14f : 32f) * u, 240f * u, 28f * u), Loc.T("Sombra", "Shadow"), 20f, TextAnchor.MiddleLeft,
                HudPainter.WithAlpha(Color.Lerp(HudPainter.Violet, HudPainter.BoneWarm, flash), ready ? 0.95f : 0.85f), FontStyle.Bold);
            if (!ready)
            {
                HudPainter.Text(new Rect(textX, center.y - 8f * u, 240f * u, 40f * u), SecondsText(Mathf.CeilToInt(remaining)), 30f, TextAnchor.MiddleLeft,
                    HudPainter.WithAlpha(HudPainter.Bone, 0.9f), FontStyle.Bold);
            }
        }

        private string SecondsText(int seconds)
        {
            if (_secondsText == null || seconds != _secondsShown)
            {
                _secondsShown = seconds;
                _secondsText = $"{seconds} s";
            }

            return _secondsText;
        }

        /// <summary>Lista: la ficha de hueso con el filo violeta (como el arma elegida) y, recién llena, el anillo que se abre.</summary>
        private static void DrawReady(Vector2 center, float size, float flash, float u)
        {
            HudPainter.Glow(center, Vector2.one * size * (2.1f + 0.8f * flash), HudPainter.WithAlpha(HudPainter.Violet, 0.16f + 0.6f * flash), 1f);
            HudPainter.Tile(center, size, HudPainter.Bone, HudPainter.WithAlpha(HudPainter.Violet, 0.95f));
            HudPainter.Glyph(UpgradeGlyph.Cloud, center, size * 0.6f, Color.Lerp(HudPainter.PenInk, HudPainter.VioletDeep, flash));
            if (flash <= 0f)
            {
                return;
            }

            // El mismo gesto que el anillo de la siega: la «o» de pluma que se abre y se apaga.
            float open = 1f - flash * flash;
            float radius = Mathf.Lerp(34f, 58f, open) * u;
            float thick = Mathf.Lerp(9f, 3f, open) * u, thin = Mathf.Lerp(3.5f, 1.2f, open) * u;
            HudPainter.PenArc(center, radius, thick + 3f * u, thin + 3f * u, 135f, 0f, 0f, 0f, 360f, HudPainter.WithAlpha(HudPainter.Ink, 0.5f * flash));
            HudPainter.PenArc(center, radius, thick, thin, 135f, 0f, 0f, 0f, 360f, HudPainter.WithAlpha(HudPainter.Violet, flash));
        }

        /// <summary>Recargando: la ficha apagada y la tinta que sube por ella; lo que ya está cubierto se enciende.</summary>
        private static void DrawRecharge(Vector2 center, float size, float readiness, float u)
        {
            HudPainter.Tile(center, size, HudPainter.WithAlpha(HudPainter.DarkFace, 0.94f), HudPainter.WithAlpha(HudPainter.Bone, 0.3f));
            HudPainter.Glyph(UpgradeGlyph.Cloud, center, size * 0.6f, HudPainter.WithAlpha(HudPainter.Bone, 0.28f));

            float level = Mathf.Lerp(TileBottom, TileTop, readiness);
            HudPainter.Part(TreeAtlas.Uv(TreeSprite.TileFace), new Rect(0f, 0f, 1f, level), center, Vector2.one * size, HudPainter.WithAlpha(HudPainter.VioletDeep, 0.8f));

            // El icono es más pequeño que la ficha: su corte, a la misma altura de pantalla.
            float glyphLevel = Mathf.Clamp01(0.5f + (level - 0.5f) / 0.6f);
            HudPainter.Part(TreeAtlas.Uv(UpgradeGlyph.Cloud), new Rect(0f, 0f, 1f, glyphLevel), center, Vector2.one * size * 0.6f, HudPainter.Bone);

            // La superficie de la tinta, más estrecha en las esquinas redondeadas.
            float edge = Mathf.Min(level - TileBottom, TileTop - level);
            float half = size * Mathf.Lerp(0.3f, 0.385f, Mathf.Clamp01(edge / 0.1f));
            float y = center.y + (0.5f - level) * size;
            HudPainter.Line(new Vector2(center.x - half, y), new Vector2(center.x + half, y), 3f * u, HudPainter.Violet);
        }

        /// <summary>La tecla: el medallón de las fichas con un ratón dentro y el botón derecho encendido.</summary>
        private static void DrawKey(Vector2 center, bool ready, float u)
        {
            float alpha = ready ? 1f : 0.75f;
            HudPainter.Medal(center, 30f * u, HudPainter.MedalFace, HudPainter.WithAlpha(ready ? HudPainter.Violet : HudPainter.Bone, 0.7f * alpha));

            var mouse = new Vector2(13f, 18f) * u;
            Rect uv = TreeAtlas.Uv(TreeSprite.Badge);
            Color body = HudPainter.WithAlpha(HudPainter.Bone, 0.42f * alpha);
            HudPainter.Part(uv, new Rect(0f, 0f, 1f, 0.5f), center, mouse, body);
            HudPainter.Part(uv, new Rect(0f, 0.57f, 0.45f, 0.43f), center, mouse, body);
            HudPainter.Part(uv, new Rect(0.55f, 0.57f, 0.45f, 0.43f), center, mouse, HudPainter.Violet);
        }
    }
}
