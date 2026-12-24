using System.Collections.Generic;
using GranVia.Gameplay.Upgrades;
using GranVia.Gameplay.Upgrades.Tree;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La rueda de armas: con E mantenida (o el botón central del ratón) se abre en el centro y el tiempo va más despacio.
    /// Tiene tres zonas, las tres ramas del árbol con armas y en su mismo sitio: cuerpo a cuerpo, a distancia y magia. El
    /// ratón señala la zona y su rueda pasa página: en cada una se ve un arma, de las que se tienen, y, al soltar, se saca la elegida. Cada zona
    /// recuerda su última arma. Se sigue andando, pero ni se mira ni se dispara (<see cref="GameInput.WheelOpen"/>).
    ///
    /// Se dibuja con las piezas del árbol de mejoras (<see cref="HudPainter"/>, <see cref="TreeBackdrop"/>) y suena igual.
    /// </summary>
    [DefaultExecutionOrder(-10)] // Antes que Arsenal: el arma elegida al soltar ya vale en ese fotograma.
    internal sealed class WeaponWheel : MonoBehaviour
    {
        private const float SlowTime = 0.3f;
        private const float OpenSeconds = 0.12f;
        private const float CloseSeconds = 0.09f;

        // Medidas a 1080 de alto.
        private const float InnerRadius = 206f;
        private const float OuterRadius = 344f;
        private const float IconRadius = 275f;
        private const float SectorGap = 10f;

        /// <summary>Al pasar de página: lo que tarda y los grados que recorre cada arma por el aro.</summary>
        private const float PageSeconds = 0.2f;
        private const float PageDegrees = 34f;

        /// <summary>Píxeles de ratón: hasta dónde se aleja el puntero del centro y desde dónde cuenta para elegir.</summary>
        private const float PointerReach = 90f;
        private const float PointerDeadZone = 28f;

        /// <summary>Las zonas, donde están sus ramas en el árbol: grados de su centro, desde arriba y en el sentido de las agujas del reloj.</summary>
        private static readonly (UpgradeBranch Branch, float Degrees)[] Zones =
        {
            (UpgradeBranch.Distancia, 60f), (UpgradeBranch.Magia, 180f), (UpgradeBranch.CuerpoACuerpo, 300f),
        };

        private const float Step = 360f / 3f;

        private struct Choice
        {
            public WeaponId Weapon;
            public int Lab; // Índice en LabArsenal.Weapons (solo con WeaponId.Lab).
            public string Name;
            public UpgradeGlyph Glyph;
            public float Turn; // Grados que se gira el icono.
            public bool Owned;
        }

        private sealed class Sector
        {
            public readonly List<Choice> Choices = new List<Choice>();
            public int Index;
            public bool Owned; // Se tiene alguna.
            public float Highlight;

            // La página que se va: qué arma, hacia qué lado (1, a la siguiente) y cuánto queda (1 a 0).
            public int Leaving;
            public int Turning;
            public float Page;

            // Los textos se rehacen solo al cambiar los números.
            public int Ammo = int.MinValue, Magazine;
            public string AmmoText;

            public Choice Current => Choices[Mathf.Clamp(Index, 0, Choices.Count - 1)];
        }

        private readonly Sector[] _sectors = new Sector[Zones.Length];
        private Arsenal _arsenal;
        private TreeBackdrop _backdrop;
        private bool _open;
        private float _amount;
        private int _hover;
        private int _equipped;
        private Vector2 _pointer;
        private bool _slowing;
        private float _baseTime = 1f;
        private float _appliedTime = 1f;

        private static TreeAudio Audio => UpgradeTreeMenu.Instance != null ? UpgradeTreeMenu.Instance.Audio : null;

        private void Awake()
        {
            _arsenal = GetComponent<Arsenal>();
            _backdrop = new TreeBackdrop(gameObject);
            for (int i = 0; i < _sectors.Length; i++)
            {
                _sectors[i] = new Sector();
            }
        }

        private void OnDestroy() => _backdrop?.Dispose();

        private void OnDisable()
        {
            _open = false;
            _amount = 0f;
            _backdrop?.SetAmount(0f);
            GameInput.WheelOpen = false;
            UpdateTime();
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            bool pressed = (keyboard != null && keyboard.eKey.wasPressedThisFrame) || (mouse != null && mouse.middleButton.wasPressedThisFrame);
            bool held = (keyboard != null && keyboard.eKey.isPressed) || (mouse != null && mouse.middleButton.isPressed);
            bool allowed = CanOpen();
            if (!_open && pressed && allowed)
            {
                Open();
            }
            else if (_open && !allowed)
            {
                Close(false); // Se ha abierto el árbol, soltado el ratón, pasado a la cámara libre...
            }
            else if (_open && !held)
            {
                Close(true);
            }

            if (_open && mouse != null)
            {
                Point(mouse);
            }

            float dt = Time.unscaledDeltaTime;
            _amount = Mathf.MoveTowards(_amount, _open ? 1f : 0f, dt / (_open ? OpenSeconds : CloseSeconds));
            _backdrop.SetAmount(_amount);
            for (int i = 0; i < _sectors.Length; i++)
            {
                _sectors[i].Highlight = Mathf.MoveTowards(_sectors[i].Highlight, i == _hover ? 1f : 0f, dt * 12f);
                _sectors[i].Page = Mathf.MoveTowards(_sectors[i].Page, 0f, dt / PageSeconds);
            }

            UpdateTime();
        }

        private bool CanOpen()
        {
            return _arsenal.View != null && _arsenal.Player != null && _arsenal.Player.isActiveAndEnabled && _arsenal.Player.IsFirstPerson
                   && !GameInput.MenuOpen && !GameInput.Cinematic && Cursor.lockState == CursorLockMode.Locked
                   && (_arsenal.HasAnyWeapon || _arsenal.ScytheOwned || Arsenal.FreeWeapons);
        }

        // ------------------------------------------------------------ Abrir, elegir y cerrar

        private void Open()
        {
            _open = true;
            GameInput.WheelOpen = true;
            _pointer = Vector2.zero;
            _equipped = -1;
            for (int i = 0; i < _sectors.Length; i++)
            {
                Fill(i);
                _sectors[i].Highlight = 0f;
                _sectors[i].Page = 0f;
            }

            _equipped = Mathf.Max(0, _equipped);
            _hover = _equipped;
            _sectors[_hover].Highlight = 1f;
            Audio?.Open();
        }

        private void Close(bool choose)
        {
            _open = false;
            GameInput.WheelOpen = false;
            if (!choose)
            {
                return;
            }

            Sector sector = _sectors[_hover];
            if (!sector.Owned)
            {
                Audio?.Error();
                return;
            }

            Choice choice = sector.Current;
            Lab.LabArsenal lab = Lab.LabArsenal.Instance;
            if (choice.Weapon == WeaponId.Lab && lab != null && lab.Index != choice.Lab)
            {
                lab.Select(choice.Lab);
            }

            if (choice.Weapon != _arsenal.Current)
            {
                _arsenal.Select(choice.Weapon);
            }

            Audio?.Close();
        }

        private void Point(Mouse mouse)
        {
            Vector2 delta = mouse.delta.ReadValue();
            _pointer = Vector2.ClampMagnitude(_pointer + new Vector2(delta.x, -delta.y), PointerReach); // En pantalla, la Y va hacia abajo.
            if (_pointer.magnitude > PointerDeadZone)
            {
                float angle = Mathf.Atan2(_pointer.x, -_pointer.y) * Mathf.Rad2Deg;
                int hover = Mathf.FloorToInt(Mathf.Repeat(angle, 360f) / Step) % Zones.Length;
                if (hover != _hover)
                {
                    _hover = hover;
                    Audio?.Hover();
                }
            }

            float scroll = mouse.scroll.ReadValue().y;
            Sector sector = _sectors[_hover];
            if (Mathf.Abs(scroll) > 0.01f && sector.Owned)
            {
                // A la siguiente que se tenga.
                int step = scroll > 0f ? -1 : 1, count = sector.Choices.Count, index = sector.Index;
                do
                {
                    index = (index + step + count) % count;
                }
                while (!sector.Choices[index].Owned);

                if (index != sector.Index)
                {
                    sector.Leaving = sector.Index;
                    sector.Turning = step;
                    sector.Page = 1f;
                    sector.Index = index;
                    Audio?.Hover();
                }
            }
        }

        /// <summary>Las armas de una zona y cuál está puesta: la que se lleva o, si no, la última que se eligió en ella.</summary>
        private void Fill(int zone)
        {
            Sector sector = _sectors[zone];
            bool had = sector.Choices.Count > 0;
            Choice last = had ? sector.Current : default;
            sector.Choices.Clear();
            sector.Owned = false;
            bool scythe = _arsenal.ScytheOwned;
            switch (Zones[zone].Branch)
            {
                case UpgradeBranch.CuerpoACuerpo:
                    // Sin guadaña comprada, WeaponId.Scythe es la mano (ver Arsenal.Current): va en la magia.
                    Add(WeaponId.Scythe, Loc.T("Guadaña", "Scythe"), UpgradeGlyph.Scythe, scythe);
                    AddWeapon(WeaponId.Knife, Loc.T("Cuchillo", "Knife"), UpgradeGlyph.Knife);
                    AddWeapon(WeaponId.Chainsaw, Loc.T("Motosierra", "Chainsaw"), UpgradeGlyph.Chainsaw);
                    AddLab(true);
                    break;
                case UpgradeBranch.Distancia:
                    AddWeapon(WeaponId.Pistol, Loc.T("Pistola", "Pistol"), UpgradeGlyph.Pistol);
                    AddWeapon(WeaponId.Smg, Loc.T("Metralleta", "Submachine gun"), UpgradeGlyph.Smg);
                    AddWeapon(WeaponId.Minigun, "Minigun", UpgradeGlyph.Minigun);
                    AddWeapon(WeaponId.Launcher, Loc.T("Lanzagranadas", "Grenade launcher"), UpgradeGlyph.Launcher);
                    break;
                case UpgradeBranch.Magia:
                    Add(scythe ? WeaponId.None : WeaponId.Scythe, Loc.T("Mano", "Hand"), UpgradeGlyph.Hand, true);
                    AddLab(false);
                    break;
            }

            sector.Index = -1;
            for (int i = 0; i < sector.Choices.Count; i++)
            {
                Choice choice = sector.Choices[i];
                sector.Owned |= choice.Owned;
                if (IsCurrent(choice))
                {
                    sector.Index = i;
                    _equipped = zone;
                }
                else if (choice.Owned && (sector.Index < 0 || !IsCurrent(sector.Choices[sector.Index])) && (sector.Index < 0 || (had && choice.Glyph == last.Glyph && choice.Lab == last.Lab)))
                {
                    sector.Index = i;
                }
            }

            sector.Index = Mathf.Max(0, sector.Index);

            void AddWeapon(WeaponId id, string name, UpgradeGlyph glyph) => Add(id, name, glyph, _arsenal.IsUnlocked(id));

            // Las del laboratorio: la guadaña que vuelve es de cuerpo a cuerpo; las demás, magia. Las que se compran, también sin comprar.
            void AddLab(bool melee)
            {
                Lab.LabArsenal lab = Lab.LabArsenal.Instance;
                for (int i = 0; lab != null && i < lab.Weapons.Count; i++)
                {
                    Lab.LabWeapon weapon = lab.Weapons[i];
                    bool usable = Lab.LabArsenal.Usable(weapon);
                    if (weapon is Lab.ScytheBoomerang == melee && (usable || weapon is Lab.SoulMagnet || weapon is Lab.PlagueChain))
                    {
                        Add(WeaponId.Lab, LabName(weapon), weapon.Glyph, usable, i, melee ? -70f : 0f);
                    }
                }
            }

            void Add(WeaponId id, string name, UpgradeGlyph glyph, bool owned, int labIndex = -1, float turn = 0f) =>
                sector.Choices.Add(new Choice { Weapon = id, Lab = labIndex, Name = name, Glyph = glyph, Owned = owned, Turn = turn });
        }

        private bool IsCurrent(Choice choice)
        {
            WeaponId current = _arsenal.Current == WeaponId.None && !_arsenal.ScytheOwned ? WeaponId.Scythe : _arsenal.Current;
            return choice.Owned && choice.Weapon == current
                   && (current != WeaponId.Lab || (Lab.LabArsenal.Instance != null && Lab.LabArsenal.Instance.Index == choice.Lab));
        }

        internal static string LabName(Lab.LabWeapon weapon) => weapon switch
        {
            Lab.SoulMagnet => Loc.T("Imán de almas", "Soul magnet"),
            Lab.PlagueChain => Loc.T("Báculo de plaga", "Plague staff"),
            Lab.ScytheBoomerang => Loc.T("Guadaña errante", "Wandering scythe"),
            Lab.DanceBell => Loc.T("Campana de la danza", "Dance bell"),
            _ => weapon.Name,
        };

        // ------------------------------------------------------------ Tiempo

        /// <summary>
        /// Frena el tiempo con la rueda abierta sobre el que hubiera (el laboratorio tiene su cámara lenta) y al cerrar lo
        /// deja como estaba. Si otro lo cambia mientras tanto, manda el otro.
        /// </summary>
        private void UpdateTime()
        {
            if (GameInput.Paused)
            {
                return; // El menú de pausa lo tiene a cero y al cerrarse lo deja como estaba.
            }

            if (!_slowing && _amount <= 0f)
            {
                return;
            }

            if (!_slowing || !Mathf.Approximately(Time.timeScale, _appliedTime))
            {
                _baseTime = Time.timeScale;
            }

            _slowing = _amount > 0f;
            _appliedTime = _slowing ? _baseTime * Mathf.Lerp(1f, SlowTime, _amount) : _baseTime;
            Time.timeScale = _appliedTime;
        }

        // ------------------------------------------------------------ Dibujo

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || _amount <= 0f || GameInput.MenuOpen || GameInput.Cinematic || FirstPersonPlayer.FreeCameraActive)
            {
                return;
            }

            float alpha = _amount * _amount * (3f - 2f * _amount);
            float scale = HudPainter.Unit * Mathf.Lerp(0.86f, 1f, WeaponRig.BackOut(_amount, 1.1f));
            var center = new Vector2(0.5f * Screen.width, 0.5f * Screen.height);
            if (!HudPainter.Begin())
            {
                return;
            }

            // La calle, apagada y desenfocada como detrás del árbol.
            HudPainter.Fill(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0.022f, 0.018f, 0.022f, 0.5f * alpha));
            for (int i = 0; i < _sectors.Length; i++)
            {
                DrawZone(i, center, scale, alpha);
            }

            HudPainter.Ornament(center + new Vector2(0f, 26f * scale), 92f * scale, HudPainter.WithAlpha(Accent(_hover), 0.8f * alpha));
            DrawPages(center + new Vector2(0f, 60f * scale), scale, alpha);
            HudPainter.End();

            for (int i = 0; i < _sectors.Length; i++)
            {
                DrawAmmo(i, center, scale, alpha);
            }

            DrawCenterText(center, scale, alpha);
        }

        private static Color Accent(int zone) => UpgradeTreeMenu.BranchColor(Zones[zone].Branch);

        private void DrawZone(int zone, Vector2 center, float scale, float alpha)
        {
            Sector sector = _sectors[zone];
            Color accent = Accent(zone);
            float light = sector.Highlight, middle = Zones[zone].Degrees;
            float inner = InnerRadius * scale, outer = OuterRadius * scale, gap = SectorGap * scale;
            HudPainter.Sector(center, inner, outer, middle, Step, gap, HudPainter.WithAlpha(HudPainter.MedalFace, 0.74f * alpha));
            HudPainter.SectorBorder(center, inner, outer, middle, Step, gap, 2f * scale, HudPainter.WithAlpha(HudPainter.Bone, 0.3f * (1f - light) * alpha));
            if (light > 0f)
            {
                // La señalada, entera de hueso con el filo del color de su rama.
                Color face = sector.Owned ? HudPainter.BoneWarm : HudPainter.DarkFace;
                HudPainter.SectorBorder(center, inner, outer, middle, Step, gap, 22f * scale, HudPainter.WithAlpha(accent, 0.3f * light * alpha), 1f);
                HudPainter.Sector(center, inner, outer, middle, Step, gap, HudPainter.WithAlpha(face, light * alpha));
                HudPainter.SectorBorder(center, inner, outer, middle, Step, gap, 5f * scale, HudPainter.WithAlpha(accent, light * alpha));
            }

            // Un arma por zona; al pasar de página, una se va por el aro y entra la otra.
            float page = sector.Page * sector.Page * (3f - 2f * sector.Page);
            DrawIcon(sector.Current, page * sector.Turning * PageDegrees, 1f - page);
            if (page > 0f)
            {
                DrawIcon(sector.Choices[sector.Leaving], (page - 1f) * sector.Turning * PageDegrees, page);
            }

            if (zone == _equipped)
            {
                // Un rombo en el borde: de aquí es la que se lleva.
                Vector2 mark = center + Direction(middle) * (outer + 16f * scale); // Por fuera: no pisa el arma.
                HudPainter.Sprite(TreeSprite.DiamondFace, mark, 34f * scale, HudPainter.WithAlpha(HudPainter.Ink, alpha));
                HudPainter.Sprite(TreeSprite.DiamondFace, mark, 23f * scale, HudPainter.WithAlpha(accent, alpha));
            }

            void DrawIcon(Choice choice, float offset, float visible)
            {
                Vector2 at = center + Direction(middle + Side(zone) * offset) * (IconRadius * scale) - new Vector2(0f, HasAmmo(choice) ? 12f * scale : 0f);
                float size = Mathf.Lerp(92f, 108f, light) * scale;
                Color color = choice.Owned ? Color.Lerp(HudPainter.Bone, HudPainter.Ink, light) : HudPainter.WithAlpha(HudPainter.Bone, 0.28f);
                HudPainter.Glyph(choice.Glyph, at, size, HudPainter.WithAlpha(color, color.a * visible * alpha), choice.Turn);
                if (!choice.Owned)
                {
                    HudPainter.Glyph(UpgradeGlyph.Lock, at + new Vector2(30f, 28f) * scale, 34f * scale, HudPainter.WithAlpha(HudPainter.Bone, 0.85f * visible * alpha));
                }
            }
        }

        /// <summary>En el centro, un rombo por arma que se tiene de la zona, el lleno la que se ve, y una flecha a cada lado.</summary>
        private void DrawPages(Vector2 at, float scale, float alpha)
        {
            Sector sector = _sectors[_hover];
            int owned = 0, chosen = 0;
            for (int i = 0; i < sector.Choices.Count; i++)
            {
                chosen = i == sector.Index ? owned : chosen;
                owned += sector.Choices[i].Owned ? 1 : 0;
            }

            if (owned < 2)
            {
                return;
            }

            const float step = 24f;
            for (int i = 0; i < owned; i++)
            {
                bool current = i == chosen;
                HudPainter.Sprite(TreeSprite.DiamondFace, at + new Vector2((i - 0.5f * (owned - 1)) * step * scale, 0f), (current ? 21f : 13f) * scale,
                    current ? HudPainter.WithAlpha(Accent(_hover), alpha) : HudPainter.WithAlpha(HudPainter.Bone, 0.45f * alpha));
            }

            for (int way = -1; way <= 1; way += 2)
            {
                // Un golpecito al pasar hacia ese lado.
                float push = sector.Turning == way ? 7f * sector.Page : 0f;
                Vector2 tip = at + new Vector2(way * (0.5f * owned * step + 22f + push) * scale, 0f);
                for (int end = -1; end <= 1; end += 2)
                {
                    HudPainter.Line(tip, tip + new Vector2(-way * 7f, end * 9f) * scale, 4f * scale, HudPainter.WithAlpha(HudPainter.Bone, 0.8f * alpha));
                }
            }
        }

        /// <summary>Hacia dónde queda «la siguiente»: a la derecha en pantalla; abajo eso va al revés que las agujas del reloj.</summary>
        private static float Side(int zone) => Zones[zone].Branch == UpgradeBranch.Magia ? -1f : 1f;

        /// <summary>Las balas, bajo el arma.</summary>
        private void DrawAmmo(int zone, Vector2 center, float scale, float alpha)
        {
            Sector sector = _sectors[zone];
            if (!HasAmmo(sector.Current))
            {
                return;
            }

            bool low = AmmoOf(sector, out string text);
            float light = sector.Highlight;
            Vector2 at = center + Direction(Zones[zone].Degrees) * (IconRadius * scale) + new Vector2(0f, 42f * scale);
            Color color = low ? Color.Lerp(HudPainter.Ember, HudPainter.RedInk, light) : Color.Lerp(HudPainter.Bone, HudPainter.PenInk, light);
            HudPainter.Text(new Rect(at.x - 80f * scale, at.y - 15f * scale, 160f * scale, 30f * scale), text, 22f, TextAnchor.MiddleCenter,
                HudPainter.WithAlpha(color, (1f - sector.Page) * alpha), FontStyle.BoldAndItalic, light > 0.5f ? 0f : 1f);
        }

        private bool HasAmmo(Choice choice) => choice.Owned && _arsenal.TryGetAmmo(choice.Weapon, out _, out _);

        /// <summary>El texto de la munición, rehecho solo al cambiar. Devuelve si queda poca.</summary>
        private bool AmmoOf(Sector sector, out string text)
        {
            _arsenal.TryGetAmmo(sector.Current.Weapon, out int ammo, out int magazine);
            if (sector.AmmoText == null || sector.Ammo != ammo || sector.Magazine != magazine)
            {
                sector.Ammo = ammo;
                sector.Magazine = magazine;
                sector.AmmoText = $"{ammo} / {magazine}";
            }

            text = sector.AmmoText;
            return ammo <= magazine / 5;
        }

        /// <summary>En el centro: la rama y el arma.</summary>
        private void DrawCenterText(Vector2 center, float scale, float alpha)
        {
            Sector sector = _sectors[_hover];
            string name = GameFonts.Title(sector.Owned ? sector.Current.Name : Loc.T("Sin armas", "No weapons"));

            // Los nombres largos («Campana de la danza») encogen hasta caber en el hueco.
            const float room = 340f;
            float width = HudPainter.Measure(name, 44f, FontStyle.Bold).x / HudPainter.Unit;
            Line(UpgradeText.BranchName(Zones[_hover].Branch), -54f, 22f, Accent(_hover), FontStyle.Italic);
            Line(name, -14f, width > room ? 44f * room / width : 44f, sector.Owned ? HudPainter.BoneWarm : HudPainter.BoneDim, FontStyle.Bold);
            if (!sector.Owned)
            {
                Line(Loc.T("Se consiguen en el árbol", "Unlocked in the tree"), 58f, 20f, HudPainter.BoneDim, FontStyle.Italic);
            }

            void Line(string text, float y, float size, Color color, FontStyle font) =>
                HudPainter.Text(new Rect(center.x - 200f * scale, center.y + (y - 30f) * scale, 400f * scale, 60f * scale), text, size, TextAnchor.MiddleCenter,
                    HudPainter.WithAlpha(color, alpha), font);
        }

        /// <summary>Grados desde arriba, en el sentido de las agujas del reloj.</summary>
        private static Vector2 Direction(float degrees) => new Vector2(Mathf.Sin(degrees * Mathf.Deg2Rad), -Mathf.Cos(degrees * Mathf.Deg2Rad));
    }
}
