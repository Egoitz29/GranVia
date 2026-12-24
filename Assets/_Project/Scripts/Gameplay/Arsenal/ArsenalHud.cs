using GranVia.Gameplay.Upgrades.Tree;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Marcador de las armas, abajo a la derecha sobre una pincelada de tinta: el nombre de la que se lleva, la
    /// munición en marcas, la mira que se abre al disparar y la cruz que avisa de un acierto. Solo
    /// aparece cuando ya se tiene alguna; se eligen en la rueda (<see cref="WeaponWheel"/>). Las granadas van con las habilidades (<see cref="AbilityHud"/>). Se dibuja con
    /// <see cref="HudPainter"/>.
    /// </summary>
    internal sealed class ArsenalHud : MonoBehaviour
    {
        private Arsenal _arsenal;
        private FirstPersonPlayer _player;

        // Los números de la munición, rehechos solo al cambiar (antes, dos textos nuevos por frame con un arma de fuego).
        private int _ammoShown = int.MinValue;
        private string _ammoText;
        private int _magazineShown = int.MinValue;
        private string _magazineText;

        private string AmmoText(int ammo)
        {
            if (_ammoText == null || ammo != _ammoShown)
            {
                _ammoShown = ammo;
                _ammoText = ammo.ToString();
            }

            return _ammoText;
        }

        private string MagazineText(int magazine)
        {
            if (_magazineText == null || magazine != _magazineShown)
            {
                _magazineShown = magazine;
                _magazineText = $" / {magazine}";
            }

            return _magazineText;
        }

        private void Awake()
        {
            _arsenal = GetComponent<Arsenal>();
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || GameInput.MenuOpen || GameInput.Cinematic || _arsenal.View == null || (!_arsenal.HasAnyWeapon && !Arsenal.ChainsawEnabled && !Arsenal.KnifeEnabled && !Arsenal.MinigunEnabled && !Arsenal.LauncherEnabled))
            {
                return;
            }

            if (_player == null)
            {
                _player = FindAnyObjectByType<FirstPersonPlayer>();
            }

            if (_player == null || !_player.IsFirstPerson)
            {
                return;
            }

            float u = HudPainter.Unit;
            float right = Screen.width - 34f * u;
            float bottom = Screen.height - 34f * u;
            bool gun = _arsenal.UsingGun || _arsenal.UsingMinigun || _arsenal.UsingLauncher; // Minigun y lanzagranadas llevan mira y munición como las armas de fuego.
            bool chainsaw = _arsenal.UsingChainsaw;
            (string gunName, int ammo, int magazine) = gun ? _arsenal.GunInfo : (string.Empty, 0, 0);

            if (!HudPainter.Begin())
            {
                return;
            }

            if (gun && !GameInput.WheelOpen)
            {
                DrawCrosshair(new Vector2(0.5f * Screen.width, 0.5f * Screen.height), u);
            }

            HudPainter.InkBacking(new Vector2(Screen.width - 105f * u, Screen.height - 105f * u), new Vector2(400f * u, 310f * u), 1f,
                new Vector2(Screen.width, Screen.height));
            if (gun)
            {
                DrawMagazine(right, bottom - 8f * u, ammo, magazine, u);
            }

            if (chainsaw)
            {
                DrawHeat(right, bottom - 10f * u, u);
            }

            HudPainter.End();

            // Texto: nombre y munición.
            if (gun)
            {
                float numberTop = bottom - 32f * u - 60f * u;
                if (_arsenal.InfiniteAmmo)
                {
                    // Sin negrita: New Rocker no tiene el ∞ y Grenze sí.
                    HudPainter.Text(new Rect(right - 300f * u, numberTop, 300f * u, 60f * u), "∞", 52f, TextAnchor.MiddleRight, HudPainter.Bone, FontStyle.Normal, GameHud.TextShadow);
                }
                else
                {
                    bool low = ammo <= magazine / 5;
                    string total = MagazineText(magazine);
                    float totalWidth = HudPainter.Measure(total, 22f).x;
                    HudPainter.Text(new Rect(right - totalWidth, numberTop + 22f * u, totalWidth + 4f * u, 34f * u), total, 22f, TextAnchor.MiddleLeft,
                        HudPainter.WithAlpha(HudPainter.Bone, 0.85f), FontStyle.Normal, GameHud.TextShadow);
                    HudPainter.Text(new Rect(right - totalWidth - 300f * u, numberTop, 300f * u, 60f * u), AmmoText(ammo), 52f, TextAnchor.MiddleRight,
                        low ? HudPainter.Ember : HudPainter.Bone, FontStyle.Bold, GameHud.TextShadow);
                }

                HudPainter.Text(new Rect(right - 400f * u, numberTop - 22f * u, 400f * u, 26f * u), GameFonts.Title(gunName), 20f,
                    TextAnchor.MiddleRight, GameHud.TextViolet, FontStyle.Bold, GameHud.TextShadow);
            }
            else
            {
                string label = chainsaw && _arsenal.Chainsaw.Stalled ? Loc.T("Sobrecalentada", "Overheated") : CurrentName();
                HudPainter.Text(new Rect(right - 400f * u, bottom - (chainsaw ? 46f : 34f) * u, 400f * u, 28f * u), GameFonts.Title(label), 20f,
                    TextAnchor.MiddleRight, GameHud.TextViolet, FontStyle.Bold, GameHud.TextShadow);
            }
        }

        /// <summary>El nombre de lo que se lleva en la mano, si no es un arma de fuego.</summary>
        private string CurrentName() => _arsenal.Current switch
        {
            WeaponId.Chainsaw => Loc.T("Motosierra", "Chainsaw"),
            WeaponId.Knife => Loc.T("Cuchillo", "Knife"),
            WeaponId.Lab when Lab.LabArsenal.Available => WeaponWheel.LabName(Lab.LabArsenal.Instance.Current),
            _ => _arsenal.WieldsScythe ? Loc.T("Guadaña", "Scythe") : Loc.T("Mano", "Hand"),
        };

        /// <summary>El cargador en marcas (las que quedan, a la derecha), con la recarga encima.</summary>
        private void DrawMagazine(float right, float y, int ammo, int magazine, float u)
        {
            if (magazine <= 0)
            {
                return;
            }

            float step = Mathf.Min(7f * u, 250f * u / magazine);
            float width = Mathf.Max(1.6f * u, 0.5f * step);
            bool low = ammo <= magazine / 5;
            for (int i = 0; i < magazine; i++)
            {
                float x = right - (magazine - i - 0.5f) * step;
                bool full = i >= magazine - ammo;
                Color color = full ? (low ? HudPainter.Ember : HudPainter.Bone) : HudPainter.WithAlpha(HudPainter.Bone, 0.16f);
                HudPainter.Line(new Vector2(x, y - 6f * u), new Vector2(x, y + 6f * u), width, color);
            }

            if (_arsenal.View.IsReloading)
            {
                float length = magazine * step;
                HudPainter.Bar(new Vector2(right - length, y + 15f * u), length, _arsenal.View.ReloadProgress, 2.6f * u, HudPainter.Violet, 1f);
            }
        }

        /// <summary>Lo caliente que va la motosierra: llena, se sobrecalienta y hay que esperar a que baje del todo.</summary>
        private void DrawHeat(float right, float y, float u)
        {
            float heat = _arsenal.Chainsaw.Heat;
            float length = 190f * u;
            HudPainter.Bar(new Vector2(right - length, y), length, heat, 5f * u, _arsenal.Chainsaw.Stalled || heat > 0.7f ? HudPainter.Ember : HudPainter.Violet, 1f);
        }

        private void DrawCrosshair(Vector2 center, float u)
        {
            // La mira se abre justo lo que se puede desviar la bala.
            float fov = Camera.main != null ? Camera.main.fieldOfView : 60f;
            float gap = 6f * u + Screen.height * 0.5f * Mathf.Tan(_arsenal.Spread * Mathf.Deg2Rad) / Mathf.Tan(0.5f * fov * Mathf.Deg2Rad);
            float length = 11f * u;
            for (int i = 0; i < 4; i++)
            {
                Vector2 direction = i == 0 ? Vector2.right : i == 1 ? Vector2.left : i == 2 ? Vector2.up : Vector2.down;
                Vector2 a = center + direction * gap, b = center + direction * (gap + length);
                HudPainter.Line(a, b, 8.6f * u, HudPainter.WithAlpha(HudPainter.Ink, 0.65f));
                HudPainter.Line(a, b, 3.6f * u, HudPainter.Bone);
            }

            float hit = _arsenal.HitMarker;
            if (hit <= 0f)
            {
                return;
            }

            float far = 10f * u + 6f * u * hit;
            HudPainter.Sprite(TreeSprite.Spark, center, 30f * u * hit, HudPainter.WithAlpha(HudPainter.Ember, 0.55f * hit), 45f, 1f);
            for (int i = 0; i < 4; i++)
            {
                float angle = (45f + 90f * i) * Mathf.Deg2Rad;
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                Vector2 a = center + direction * far, b = center + direction * (far + 9f * u);
                // Finas junto a la mira y gruesas por fuera.
                HudPainter.Taper(a, b, 4.2f * u, 8.2f * u, HudPainter.WithAlpha(HudPainter.Ink, 0.5f * hit));
                HudPainter.Taper(a, b, 1.9f * u, 5f * u, HudPainter.WithAlpha(HudPainter.Ember, hit));
            }
        }
    }
}
