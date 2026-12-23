using GranVia.Gameplay.Upgrades.Tree;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Marcador de las armas, abajo a la derecha sobre una pincelada de tinta: una ficha de hueso por arma
    /// (como las mejoras del árbol) con su tecla, las granadas, la munición en marcas, la mira que se abre al
    /// disparar y la cruz que avisa de un acierto. Solo aparece cuando ya se tiene alguna. Se dibuja con
    /// <see cref="HudPainter"/>.
    /// </summary>
    internal sealed class ArsenalHud : MonoBehaviour
    {
        private const float TileSize = 58f;
        private const float TileGap = 14f;

        private static ScytheAttack _scythe;

        private Arsenal _arsenal;
        private FirstPersonPlayer _player;

        private struct Slot
        {
            public string Key;
            public string Name;
            public UpgradeGlyph Glyph;
            public bool Selected;
            public bool Dim;
            public Vector2 Center;
        }

        // Laboratorio (4), granada, lanzagranadas (8), minigun (7), cuchillo (6), motosierra (5), metralleta (3), pistola (2) y
        // guadaña o mano (1): una por cada Add de BuildSlots.
        private readonly Slot[] _slots = new Slot[9];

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
        private int _slotCount;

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
            BuildSlots(right, bottom - 0.5f * TileSize * u);

            bool gun = _arsenal.UsingGun || _arsenal.UsingMinigun || _arsenal.UsingLauncher; // Minigun y lanzagranadas llevan mira y munición como las armas de fuego.
            bool chainsaw = _arsenal.UsingChainsaw;
            (string gunName, int ammo, int magazine) = gun ? _arsenal.GunInfo : (string.Empty, 0, 0);
            float grenadeRow = bottom - TileSize * u - 26f * u;
            float infoBottom = _arsenal.GrenadeCapacity > 0 ? grenadeRow - 24f * u : bottom - TileSize * u - 16f * u;

            if (!HudPainter.Begin())
            {
                return;
            }

            if (gun)
            {
                DrawCrosshair(new Vector2(0.5f * Screen.width, 0.5f * Screen.height), u);
            }

            HudPainter.InkBacking(new Vector2(Screen.width - 210f * u, Screen.height - 130f * u), new Vector2(620f * u, 400f * u), 0.85f,
                new Vector2(Screen.width, Screen.height));
            for (int i = 0; i < _slotCount; i++)
            {
                DrawSlot(_slots[i], u);
            }

            DrawGrenades(right, grenadeRow, u);
            if (gun)
            {
                DrawMagazine(right, infoBottom - 8f * u, ammo, magazine, u);
            }

            if (chainsaw)
            {
                DrawHeat(right, infoBottom - 10f * u, u);
            }

            HudPainter.End();

            // Texto: teclas, nombre y munición.
            for (int i = 0; i < _slotCount; i++)
            {
                Slot slot = _slots[i];
                Vector2 key = KeyCenter(slot, u);
                HudPainter.Text(new Rect(key.x - 15f * u, key.y - 11f * u, 30f * u, 22f * u), slot.Key, 14f, TextAnchor.MiddleCenter,
                    HudPainter.WithAlpha(HudPainter.Bone, slot.Dim ? 0.45f : 0.95f), FontStyle.Bold, 0f);
            }

            if (gun)
            {
                float numberTop = infoBottom - 32f * u - 60f * u;
                if (_arsenal.InfiniteAmmo)
                {
                    // Sin negrita: New Rocker no tiene el ∞ y Grenze sí.
                    HudPainter.Text(new Rect(right - 300f * u, numberTop, 300f * u, 60f * u), "∞", 52f, TextAnchor.MiddleRight, HudPainter.Bone);
                }
                else
                {
                    bool low = ammo <= magazine / 5;
                    string total = MagazineText(magazine);
                    float totalWidth = HudPainter.Measure(total, 22f).x;
                    HudPainter.Text(new Rect(right - totalWidth, numberTop + 22f * u, totalWidth + 4f * u, 34f * u), total, 22f, TextAnchor.MiddleLeft,
                        HudPainter.WithAlpha(HudPainter.Bone, 0.6f));
                    HudPainter.Text(new Rect(right - totalWidth - 300f * u, numberTop, 300f * u, 60f * u), AmmoText(ammo), 52f, TextAnchor.MiddleRight,
                        low ? HudPainter.Ember : HudPainter.Bone, FontStyle.Bold);
                }

                HudPainter.Text(new Rect(right - 400f * u, numberTop - 22f * u, 400f * u, 26f * u), GameFonts.Title(gunName), 20f,
                    TextAnchor.MiddleRight, HudPainter.WithAlpha(HudPainter.Violet, 0.95f), FontStyle.Bold);
            }
            else
            {
                Slot selected = _slots[_slotCount - 1];
                for (int i = 0; i < _slotCount; i++)
                {
                    if (_slots[i].Selected)
                    {
                        selected = _slots[i]; // La experimental, el cuchillo o la mano.
                        break;
                    }
                }

                string label = !chainsaw ? selected.Name : _arsenal.Chainsaw.Stalled ? "Calada" : "Motosierra";
                HudPainter.Text(new Rect(right - 400f * u, infoBottom - (chainsaw ? 46f : 34f) * u, 400f * u, 28f * u), GameFonts.Title(label), 20f,
                    TextAnchor.MiddleRight, HudPainter.WithAlpha(HudPainter.Violet, 0.9f), FontStyle.Bold);
            }
        }

        /// <summary>Las fichas, de derecha a izquierda: laboratorio, granada, lanzagranadas, minigun, cuchillo, motosierra, metralleta, pistola y la mano (o la guadaña).</summary>
        private void BuildSlots(float right, float y)
        {
            float u = HudPainter.Unit;
            float x = right - 0.5f * TileSize * u;
            _slotCount = 0;
            Lab.LabWeapon lab = Lab.LabArsenal.Available ? Lab.LabArsenal.Instance.Current : null;
            if (lab != null)
            {
                Add("4", lab.Name, lab.Glyph, _arsenal.Current == WeaponId.Lab, false, ref x, y);
            }

            if (_arsenal.GrenadeCapacity > 0)
            {
                Add("G", Loc.T("Granada", "Grenade"), UpgradeGlyph.Grenade, false, _arsenal.Grenades <= 0, ref x, y);
            }

            if (_arsenal.IsUnlocked(WeaponId.Launcher))
            {
                Add("8", Loc.T("Lanzagranadas", "Launcher"), UpgradeGlyph.Launcher, _arsenal.UsingLauncher, false, ref x, y);
            }

            if (_arsenal.IsUnlocked(WeaponId.Minigun))
            {
                Add("7", "Minigun", UpgradeGlyph.Minigun, _arsenal.UsingMinigun, false, ref x, y);
            }

            if (_arsenal.IsUnlocked(WeaponId.Knife))
            {
                Add("6", Loc.T("Cuchillo", "Knife"), UpgradeGlyph.Knife, _arsenal.UsingKnife, false, ref x, y);
            }

            if (_arsenal.IsUnlocked(WeaponId.Chainsaw))
            {
                Add("5", "Motosierra", UpgradeGlyph.Chainsaw, _arsenal.UsingChainsaw, false, ref x, y);
            }

            if (_arsenal.IsUnlocked(WeaponId.Smg))
            {
                Add("3", Loc.T("Metralleta", "Submachine gun"), UpgradeGlyph.Smg, _arsenal.Current == WeaponId.Smg, false, ref x, y);
            }

            if (_arsenal.IsUnlocked(WeaponId.Pistol))
            {
                Add("2", Loc.T("Pistola", "Pistol"), UpgradeGlyph.Pistol, _arsenal.Current == WeaponId.Pistol, false, ref x, y);
            }

            // El 1 es la guadaña o, si se ha sacado la mano (o aún no hay guadaña), la mano.
            bool scythe = (_arsenal.View.ScythePower > 0f || ScytheOwned()) && _arsenal.Current != WeaponId.None;
            bool selected = _arsenal.Current == WeaponId.Scythe || _arsenal.Current == WeaponId.None;
            Add("1", scythe ? Loc.T("Guadaña", "Scythe") : Loc.T("Mano", "Hand"), scythe ? UpgradeGlyph.Scythe : UpgradeGlyph.Hand, selected, false, ref x, y);
        }

        private void Add(string key, string name, UpgradeGlyph glyph, bool selected, bool dim, ref float x, float y)
        {
            _slots[_slotCount++] = new Slot { Key = key, Name = name, Glyph = glyph, Selected = selected, Dim = dim, Center = new Vector2(x, y) };
            x -= (TileSize + TileGap) * HudPainter.Unit;
        }

        private static Vector2 KeyCenter(Slot slot, float u) =>
            slot.Center + new Vector2(-0.42f, -0.42f) * TileSize * u * (slot.Selected ? 1.08f : 1f) + (slot.Selected ? new Vector2(0f, -5f * u) : Vector2.zero);

        private static void DrawSlot(Slot slot, float u)
        {
            float size = TileSize * u * (slot.Selected ? 1.08f : 1f);
            Vector2 center = slot.Center + (slot.Selected ? new Vector2(0f, -5f * u) : Vector2.zero);
            HudPainter.Glow(center + new Vector2(0f, 5f * u), Vector2.one * size * 1.6f, HudPainter.WithAlpha(HudPainter.Ink, 0.6f));
            if (slot.Selected)
            {
                HudPainter.Glow(center, Vector2.one * size * 2.1f, HudPainter.WithAlpha(HudPainter.Violet, 0.16f), 1f);
                HudPainter.Tile(center, size, HudPainter.Bone, HudPainter.WithAlpha(HudPainter.Violet, 0.95f));
                HudPainter.Glyph(slot.Glyph, center, size * 0.58f, HudPainter.PenInk);
            }
            else
            {
                HudPainter.Tile(center, size, HudPainter.WithAlpha(HudPainter.DarkFace, 0.94f), HudPainter.WithAlpha(HudPainter.Bone, slot.Dim ? 0.18f : 0.38f));
                HudPainter.Glyph(slot.Glyph, center, size * 0.58f, HudPainter.WithAlpha(HudPainter.Bone, slot.Dim ? 0.28f : 0.72f));
            }

            Vector2 key = KeyCenter(slot, u);
            HudPainter.Medal(key, 24f * u, HudPainter.MedalFace, HudPainter.WithAlpha(slot.Selected ? HudPainter.Violet : HudPainter.Bone, slot.Dim ? 0.3f : 0.7f));
        }

        /// <summary>Una granada por cada hueco; la que se está recargando lleva debajo su mecha de brasa.</summary>
        private void DrawGrenades(float right, float y, float u)
        {
            float step = 30f * u;
            for (int i = 0; i < _arsenal.GrenadeCapacity; i++)
            {
                var center = new Vector2(right - 13f * u - i * step, y);
                bool ready = i < _arsenal.Grenades;
                HudPainter.Glyph(UpgradeGlyph.Grenade, center, 27f * u, HudPainter.WithAlpha(HudPainter.Bone, ready ? 0.95f : 0.2f));
                if (i == _arsenal.Grenades)
                {
                    var from = new Vector2(center.x - 11f * u, center.y + 17f * u);
                    HudPainter.Line(from, from + new Vector2(22f * u, 0f), 2.4f * u, HudPainter.WithAlpha(HudPainter.Bone, 0.15f));
                    HudPainter.Line(from, from + new Vector2(22f * u * _arsenal.GrenadeProgress, 0f), 2.4f * u, HudPainter.Ember);
                }
            }
        }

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

        /// <summary>Lo caliente que va la motosierra: llena, se cala.</summary>
        private void DrawHeat(float right, float y, float u)
        {
            float heat = _arsenal.Chainsaw.Stalled ? 1f : _arsenal.Chainsaw.Heat;
            float length = 190f * u;
            HudPainter.Bar(new Vector2(right - length, y), length, heat, 5f * u, heat > 0.7f ? HudPainter.Ember : HudPainter.Violet, 1f);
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

        private static bool ScytheOwned()
        {
            _scythe = _scythe != null ? _scythe : FindAnyObjectByType<ScytheAttack>();
            return _scythe != null && _scythe.HasScythe;
        }
    }
}
