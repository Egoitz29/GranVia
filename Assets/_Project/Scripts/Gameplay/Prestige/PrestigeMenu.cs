using System;
using System.Collections.Generic;
using System.Text;
using GranVia.Gameplay.Upgrades;
using GranVia.Gameplay.Upgrades.Tree;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

namespace GranVia.Gameplay
{
    /// <summary>
    /// El menú de prestigio, donde se compran las habilidades de las armas. Pasarse un mapa da una ficha, y cada habilidad cuesta una. Es un dial con
    /// las piezas del árbol: la calavera en el centro y las ocho armas alrededor (<see cref="PrestigeDialView"/>). Al elegir una, el dial se aparta y su
    /// ficha crece hasta ser una página en la que el arma evoluciona (<see cref="PrestigeEvolution"/>), con lo que hace su habilidad debajo. Las que aún
    /// no se pueden comprar (<see cref="Prestige.Offered"/>) llevan candado, como «Por llegar», pero también se las puede ver evolucionar.
    ///
    /// Sale en dos sitios: solo, al pasarse un mapa y seguir al siguiente (<see cref="GameEnding"/>), y como segunda pestaña del menú del
    /// árbol (<see cref="UpgradeTreeMenu"/>), que es quien la abre y la cierra. Con el mapa ya acabado se compra para el siguiente; si no,
    /// para el que se está jugando. Con ratón, teclado (flechas, Intro y Esc) o mando.
    /// </summary>
    public sealed class PrestigeMenu : MonoBehaviour
    {
        // Medidas para 1080 de alto.
        private const float DialDrop = 18f; // Como la calavera del árbol, algo por debajo del centro.
        private const float PageWidth = 860f;
        private const float PageTop = 106f;
        private const float PageBottom = 902f;
        private const float PageGap = 58f; // Entre el dial y la página.
        private const float PagePadding = 54f;
        private const float HeroDrop = 256f; // Del borde de arriba de la página al centro del arma, y a cada texto.
        private const float ArtDrop = 500f;
        private const float WeaponDrop = 524f;
        private const float SkillDrop = 565f;
        private const float RuleDrop = 604f;
        private const float DetailDrop = 622f;
        private const float DetailRoom = 148f;
        private const float TextSize = 25f;
        private const int MaxLines = 3;
        private const float NameDrop = 418f; // Del centro del dial al nombre de la señalada.
        private const float BuyTop = 926f;
        private const float ButtonWidth = 440f;
        private const float PairedWidth = 400f; // Al acabar un mapa, «Comprar» e «Ir a» van uno al lado del otro.
        private const float ButtonHeight = 54f;
        private const float ButtonGap = 16f;
        private const float Margin = 40f;
        private const float NoteTop = 1050f;

        private const float TabWidth = 330f;
        private const float TabHeight = 42f;
        private const float TabTop = 40f; // Por debajo del contador de FPS.
        private const float TabGap = 10f;

        private const float AsideSeconds = 0.55f;
        private const float TokenSeconds = 0.5f; // Lo que tarda la ficha en volar hasta el arma.
        private const float AcceptGuard = 0.35f; // Intro dos veces seguidas no compra sin querer.
        private const float DragThreshold = 5f;

        /// <summary>Se entra ya en el mapa: lo que tarda en irse, para que la pantalla de carga lo tape antes.</summary>
        private const float LingerSeconds = 0.4f;

        // Lo que hay bajo el ratón: 0..7 las armas y luego lo demás.
        private const int BackTarget = 100;
        private const int BuyTarget = 101;
        private const int GoTarget = 102;
        private const int TreeTabTarget = 103;
        private const int CloseTarget = 104;
        private const int HeroTarget = 105; // El arma de la página: se gira arrastrándola, y con un clic acaba de evolucionar o lo repite.

        /// <summary>En el orden del dial, desde arriba y en el sentido del reloj.</summary>
        private static readonly WeaponId[] Cards =
        {
            WeaponId.Knife, WeaponId.Pistol, WeaponId.Smg, WeaponId.Chainsaw, WeaponId.Scythe, WeaponId.Launcher, WeaponId.Lab, WeaponId.Minigun,
        };

        /// <summary>El violeta de los nombres de las habilidades en letra pequeña, más claro para que se lea.</summary>
        private static readonly Color SkillInk = Color.Lerp(HudPainter.Violet, HudPainter.BoneWarm, 0.38f);

        /// <summary>La tinta aguada de la ficha del árbol, para lo que va en cursiva.</summary>
        private static readonly Color FaintInk = new Color(0.39f, 0.31f, 0.26f);

        private static PrestigeMenu _instance;

        private readonly UpgradeDefinition[] _upgrades = new UpgradeDefinition[Cards.Length]; // null: aún no se puede elegir.
        private readonly PrestigeSkill[] _skills = new PrestigeSkill[Cards.Length];
        private readonly float[] _named = new float[Cards.Length]; // Lo que se ve el nombre de cada una.
        private readonly List<string> _lines = new List<string>();
        private readonly List<(string Text, float Wide)> _words = new List<(string, float)>(); // Las del texto de debajo del arma, y lo que miden a TextSize.
        private float _space;
        private string _wrapped;
        private float _wrappedWidth;
        private float _textSize;
        private PrestigeStage _stage;
        private PrestigeDialView _dial;
        private PrestigeEvolution _evolution;
        private GameMap _map;
        private bool _kept;
        private bool _tab; // Es la pestaña del árbol: sin «Volver» ni «Ir a».
        private bool _forNext; // Se compra para el mapa siguiente.
        private bool _earned; // Hay un mapa pasado que da la ficha: el anterior, o este si ya está acabado.
        private bool _onGo; // Con teclado o mando: se está en «Ir a», no en el dial.
        private PrestigeSkill _owned; // La que ya se tiene para ese mapa.
        private TreeAudio _audio;
        private Action _enter;
        private float _shown;
        private float _denied;
        private float _backLit;
        private float _buyLit;
        private float _goLit;
        private float _treeLit;
        private float _closeLit;
        private float _leaveAt = -1f;
        private int _card = -1; // La elegida, o -1.
        private int _focus = -1; // Con teclado o mando: la ficha en la que se está.
        private float _cardTime; // Lo que hace que se eligió.
        private float _aside; // 0: el dial en el centro; 1: a un lado, con el arma al otro.
        private float _token = -1f; // La ficha volando, de 0 a 1.
        private int _bought; // La comprada.
        private Vector2 _center; // Del dial, en píxeles.
        private float _scale; // Píxeles por punto del dial: el de la interfaz, salvo en pantallas poco anchas.
        private Rect _page;
        private Vector2 _pointer;
        private float _dragged;
        private int _hover = -1;
        private int _pressed = -1;

        /// <summary>Está en pantalla, también mientras se apaga: lo de debajo no hace caso.</summary>
        public static bool IsOpen => _instance != null;

        /// <summary>Está delante del árbol, como su segunda pestaña.</summary>
        internal static bool TabOpen => _instance != null && _instance._tab && !_instance.Leaving;

        /// <summary>Cuánto ha sustituido ya a lo que hay en el árbol, de 0 a 1. Si se cierra el menú entero, lo del árbol ya no vuelve a salir.</summary>
        internal static float TabAmount => _instance == null || !_instance._tab ? 0f : UpgradeTreeMenu.Instance.IsOpen ? Mathf.SmoothStep(0f, 1f, _instance._shown) : 1f;

        /// <summary>El menú del árbol tiene esta pestaña: en la partida, desde el principio. Sin un mapa pasado se puede mirar todo, pero no hay ficha.</summary>
        internal static bool TabUnlocked => !Demo.Active && !Laboratorio.Active;

        private static bool CurrentFinished => GameEnding.Instance != null && GameEnding.Instance.Finished;

        /// <summary>La que ya se tiene para el mapa siguiente. Puede leer su partida del disco: no llamarlo en cada fotograma.</summary>
        internal static PrestigeSkill OwnedOn(GameMap next)
        {
            if (Prestige.ForNext != PrestigeSkill.None || DevCapture.Active)
            {
                return Prestige.ForNext; // En las capturas no se miran las partidas de verdad.
            }

            return SaveGame.TryGetSummary(next.Scene, out SaveGame.Summary there) ? there.Skill : PrestigeSkill.None;
        }

        /// <summary>Al acabar un mapa: se compra para <paramref name="next"/> y <paramref name="enter"/> entra en él. <paramref name="kept"/>: ya está empezado.</summary>
        internal static void OpenAtEnding(GameMap next, bool kept, TreeAudio audio, Action enter)
        {
            if (!IsOpen)
            {
                Create().Fill(next, true, false, kept, audio, enter);
            }
        }

        internal static void OpenTab(TreeAudio audio)
        {
            if (_instance != null)
            {
                Destroy(_instance.gameObject); // Aún se estaba apagando.
            }

            GameMap map = GameMap.Current;
            bool forNext = CurrentFinished && map.Next != null;
            Create().Fill(forNext ? map.Next : map, forNext, true, false, audio, null);
        }

        internal static void CloseTab()
        {
            if (TabOpen)
            {
                _instance._leaveAt = Time.unscaledTime;
            }
        }

        private static PrestigeMenu Create() => _instance = new GameObject(nameof(PrestigeMenu)).AddComponent<PrestigeMenu>();

        private void Fill(GameMap map, bool forNext, bool tab, bool kept, TreeAudio audio, Action enter)
        {
            _map = map;
            _forNext = forNext;
            _earned = forNext || Prestige.Unlocked || CurrentFinished;
            _tab = tab;
            _kept = kept;
            _audio = audio;
            _enter = enter;
            _owned = forNext ? OwnedOn(map) : Prestige.Chosen;
            PrestigeBackstage.Open(out _stage, out _evolution);
            _dial = new PrestigeDialView();
            if (tab && UpgradeTreeMenu.Instance != null)
            {
                _dial.ComeFrom(UpgradeTreeMenu.Instance.SkullCenter, UpgradeTreeMenu.Instance.SkullSize); // Es la misma calavera.
            }

            _evolution.Audio = audio;
            var catalog = Resources.Load<UpgradeCatalog>(UpgradeCatalog.ResourcePath);
            foreach (PrestigeSkill skill in Prestige.Offered)
            {
                int card = Array.IndexOf(Cards, Prestige.WeaponOf(skill).weapon);
                foreach (UpgradeDefinition upgrade in catalog.Upgrades)
                {
                    if (upgrade != null && upgrade.Stat == Prestige.StatOf(skill))
                    {
                        _skills[card] = skill;
                        _upgrades[card] = upgrade;
                        _dial.Offered[card] = true;
                        _focus = _focus < 0 && Controls.PadActive ? card : _focus; // Con mando se empieza ya en una.
                    }
                }
            }

            Arrange();
            int owned = _owned != PrestigeSkill.None ? Array.IndexOf(_skills, _owned) : -1;
            if (owned >= 0) // Ya hay una: se abre con ella delante, evolucionada.
            {
                _card = owned;
                _focus = -1;
                _aside = 1f;
                _dial.Owned = _evolution.Sealed = owned;
                _dial.Settle(owned);
                _evolution.Settle(owned);
                Arrange();
            }

            _audio?.Open();
        }

        private void OnDestroy()
        {
            if (_instance == this) // Si no, ya hay otro abierto con la misma imagen.
            {
                _instance = null;
                PrestigeBackstage.Close();
            }
        }

        // ------------------------------------------------------------ Fotograma a fotograma

        private bool Leaving => _leaveAt >= 0f;

        private void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            Arrange();
            if (!Leaving)
            {
                TickKeys(dt);
                TickMouse();
            }

            bool gone = Leaving && Time.unscaledTime >= _leaveAt;
            _shown = Mathf.MoveTowards(_shown, gone ? 0f : 1f, dt / MenuStyle.FadeSeconds(!gone));
            _denied = Mathf.MoveTowards(_denied, 0f, dt * MenuStyle.DeniedRate);
            _aside = Mathf.MoveTowards(_aside, _card >= 0 ? 1f : 0f, dt / AsideSeconds);
            _cardTime += dt;
            StepToken(dt);
            int pointed = Pointed;
            for (int i = 0; i < _named.Length; i++)
            {
                _named[i] = Mathf.MoveTowards(_named[i], i == pointed ? 1f : 0f, dt * (i == pointed ? 4.5f : 8f));
            }

            Light(ref _backLit, _hover == BackTarget, dt);
            Light(ref _buyLit, CanBuy && (_hover == BuyTarget || (Controls.PadActive && !_onGo && pointed == _card)), dt);
            Light(ref _goLit, _hover == GoTarget || _onGo, dt);
            Light(ref _treeLit, _hover == TreeTabTarget, dt);
            Light(ref _closeLit, _hover == CloseTarget, dt);
            StepStage(pointed, dt);
            if (gone && _shown <= 0f)
            {
                Destroy(gameObject);
            }
        }

        private static void Light(ref float lit, bool on, float dt) => lit = Mathf.MoveTowards(lit, on ? 1f : 0f, dt * MenuStyle.HoverRate);

        /// <summary>Dónde va cada cosa en esta pantalla: el dial y la página, uno al lado del otro y centrados.</summary>
        private void Arrange()
        {
            float u = HudPainter.Unit, wide = Screen.width, top = 0.5f * Screen.height - 540f * u, aside = Mathf.SmoothStep(0f, 1f, _aside);
            float reach = (PrestigeDialView.Radius + 0.5f * PrestigeDialView.TileSize) * u, gap = PageGap * u, room = wide - 2f * Margin * u - gap;
            float page = Mathf.Clamp(room - 2f * reach, 560f * u, PageWidth * u);
            float shrink = Mathf.Clamp(0.5f * (room - page) / reach, 0.4f, 1f);
            float left = 0.5f * (wide - 2f * reach * shrink - gap - page);
            _scale = u * Mathf.Lerp(1f, shrink, aside);
            _center = new Vector2(Mathf.Lerp(0.5f * wide, left + reach * shrink, aside), 0.5f * Screen.height + DialDrop * u);
            _page = new Rect(left + 2f * reach * shrink + gap, top + PageTop * u, page, (PageBottom - PageTop) * u);
            _dial.Place(_center, _scale);
            _evolution.Place(_page, new Vector2(_page.center.x, _page.y + HeroDrop * u), PrestigeEvolution.Fitting(page - 2f * PagePadding * u, 300f * u));
        }

        private void StepStage(int pointed, float dt)
        {
            _dial.Pointed = pointed;
            if (_dial.Turned)
            {
                _audio?.DialTurn();
            }

            // La calavera mira el arma mientras cambia; si no, al ratón o a la ficha en la que se está.
            _dial.Watched = _evolution.Busy ? _evolution.Hero : Controls.PadActive || _focus >= 0 ? pointed >= 0 ? _dial.TileAt(pointed) : _center : _pointer;
            _dial.Step(dt, Leaving ? _shown : 1f);
            _audio?.PrepareInk();
            _evolution.Prepare();
            _evolution.Step(dt);
        }

        /// <summary>La imagen del arma se pinta aquí, con todo ya en su sitio, y OnGUI la enseña.</summary>
        private void LateUpdate()
        {
            if (_shown > 0f && _stage.Ready)
            {
                _evolution.Draw();
            }
        }

        // ------------------------------------------------------------ Elegir y comprar

        /// <summary>A quién apunta la manecilla: la ficha bajo el ratón, aquella en la que se está con las teclas o, si no, la elegida.</summary>
        private int Pointed => _hover >= 0 && _hover < Cards.Length ? _hover : _focus >= 0 ? _focus : _card;

        private bool Open => _card >= 0 && _upgrades[_card] != null;

        /// <summary>
        /// La ficha de haberse pasado el mapa anterior al que se compra: está hasta que se gasta. No hace falta guardarla: se
        /// guardan que ese mapa está pasado (<see cref="Prestige.Unlocked"/>) y la habilidad comprada.
        /// </summary>
        private int Tokens => _earned && _owned == PrestigeSkill.None ? 1 : 0;

        private bool CanBuy => Open && Tokens > 0;

        private void TickKeys(float dt)
        {
            var way = new Vector2(Controls.StepRight, -Controls.StepDown);
            if (!_tab && Controls.BackPressed) // La pestaña la cierra el árbol.
            {
                Back();
            }
            else if (Controls.AcceptPressed)
            {
                Accept();
            }
            else if (way != Vector2.zero)
            {
                Step(way);
            }
            else if (Controls.PadActive)
            {
                Vector2 stick = Controls.PadPan;
                if (_card >= 0)
                {
                    if (stick.sqrMagnitude > 0.04f) // La palanca derecha gira el arma...
                    {
                        _evolution.Spin(new Vector2(stick.x, -stick.y) * (560f * HudPainter.Unit * dt));
                    }
                }
                else if (stick.sqrMagnitude > 0.36f) // ...o, sin ninguna elegida, señala en el dial como en la rueda de armas.
                {
                    Focus(PrestigeDialView.Toward(stick));
                }
            }
        }

        /// <summary>Con las flechas se va de una ficha a la de al lado; «Ir a» queda abajo y a la derecha de todos.</summary>
        private void Step(Vector2 way)
        {
            if (_onGo)
            {
                if (way.y > 0f || way.x < 0f)
                {
                    _onGo = false;
                    _audio?.Hover();
                }

                return;
            }

            int next = _dial.Beside(Pointed, way);
            if (next >= 0)
            {
                Focus(next);
            }
            else if (!_tab && (way.y < 0f || way.x > 0f))
            {
                _onGo = true;
                _audio?.Hover();
            }
        }

        private void Focus(int card)
        {
            _onGo = false;
            _hover = _hover < Cards.Length ? -1 : _hover;
            _focus = card;
        }

        /// <summary>Intro o A: elige la ficha en la que se está; sobre la ya elegida, acaba su evolución y luego la compra.</summary>
        private void Accept()
        {
            if (_onGo)
            {
                Go();
            }
            else if (Pointed >= 0 && Pointed != _card)
            {
                Pick(Pointed);
            }
            else if (_card >= 0 && _cardTime > AcceptGuard)
            {
                if (_evolution.Busy)
                {
                    _evolution.Skip();
                }
                else
                {
                    Buy();
                }
            }
        }

        private void TickMouse()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null || Controls.PadActive || Leaving)
            {
                _hover = _pressed = -1;
                return;
            }

            Vector2 position = mouse.position.ReadValue();
            var pointer = new Vector2(position.x, Screen.height - position.y);
            Vector2 moved = pointer - _pointer;
            _pointer = pointer;
            int hover = TargetAt(pointer);
            if (moved.sqrMagnitude > 0.25f && _focus >= 0)
            {
                _focus = -1; // Se vuelve al ratón.
            }

            if (hover != _hover && (_focus < 0 || hover >= Cards.Length))
            {
                _hover = hover;
                if (hover >= Cards.Length && hover != HeroTarget)
                {
                    _audio?.Hover(); // Sobre las fichas suena el propio dial.
                }
            }

            if (mouse.leftButton.wasPressedThisFrame)
            {
                _pressed = hover;
                _dragged = 0f;
                _onGo = false;
            }
            else if (_pressed == HeroTarget && mouse.leftButton.isPressed)
            {
                _dragged += moved.magnitude;
                if (_dragged > DragThreshold * HudPainter.Unit)
                {
                    _evolution.Spin(moved);
                }
            }

            if (!mouse.leftButton.wasReleasedThisFrame)
            {
                return;
            }

            bool chosen = hover >= 0 && hover == _pressed;
            _pressed = -1;
            if (chosen)
            {
                Click(hover);
            }
        }

        private void Click(int target)
        {
            switch (target)
            {
                case BackTarget:
                    Back();
                    break;

                case BuyTarget:
                    Buy();
                    break;

                case GoTarget:
                    Go();
                    break;

                case TreeTabTarget:
                    UpgradeTreeMenu.Instance?.ToggleTab();
                    break;

                case CloseTarget:
                    UpgradeTreeMenu.Instance?.SetOpen(false);
                    break;

                case HeroTarget:
                    if (_dragged > DragThreshold * HudPainter.Unit)
                    {
                        break; // La estaba girando.
                    }

                    if (_evolution.Busy)
                    {
                        _evolution.Skip();
                    }
                    else
                    {
                        _evolution.Again();
                    }

                    break;

                default:
                    Pick(target);
                    break;
            }
        }

        /// <summary>Se elige esa y evoluciona. Si ya lo estaba, otra vez.</summary>
        private void Pick(int card)
        {
            _denied = 0f;
            if (_card == card)
            {
                _evolution.Again();
                return;
            }

            _card = card;
            _cardTime = 0f;
            _dial.Choose(card);
            _evolution.Show(card, _dial.TileAt(card), _dial.TilePixels, _dial.Face(card));
        }

        private void Back()
        {
            _audio?.Close();
            _leaveAt = Time.unscaledTime;
        }

        private void Buy()
        {
            if (!CanBuy)
            {
                _denied = 1f;
                if (_card >= 0)
                {
                    _dial.Deny(_card);
                    _evolution.Deny();
                }

                _audio?.Error();
                return;
            }

            _bought = _card;
            _owned = _skills[_card];
            Prestige.Buy(_owned, _forNext);
            SaveGame.Instance?.Save(false); // Al momento: la partida del mapa siguiente la busca en esta.
            _evolution.Skip();
            _token = 0f;
            _audio?.Buy(4);
            _onGo = !_tab;
        }

        /// <summary>La ficha vuela de la esquina a la página, y al llegar es su sello.</summary>
        private void StepToken(float dt)
        {
            if (_token < 0f)
            {
                return;
            }

            _token += dt / TokenSeconds;
            if (_token >= 1f)
            {
                _token = -1f;
                _dial.Buy(_bought);
                _evolution.Stamp(_bought);
                _audio?.Keystone();
            }
        }

        private void Go()
        {
            _audio?.Buy(0);
            _leaveAt = Time.unscaledTime + LingerSeconds;
            _enter();
        }

        // ------------------------------------------------------------ Medidas

        private Rect ButtonRect(int target)
        {
            float u = HudPainter.Unit, gap = 0.5f * ButtonGap * u, middle = _page.center.x;
            float width = _tab ? Mathf.Min(ButtonWidth * u, _page.width) : Mathf.Min(PairedWidth * u, 0.5f * _page.width - gap);
            float left = target switch
            {
                BackTarget => Margin * u,
                BuyTarget => _tab ? middle - 0.5f * width : middle - gap - width,
                _ => middle + gap,
            };
            return new Rect(left, _page.y + (BuyTop - PageTop) * u, target == BackTarget ? 200f * u : width, ButtonHeight * u);
        }

        /// <summary>Las pestañas del menú del árbol, arriba en el centro: 0, el árbol; 1, el prestigio.</summary>
        internal static Rect TabRect(int tab)
        {
            float u = HudPainter.Unit;
            float left = 0.5f * (Screen.width - (2f * TabWidth + TabGap) * u);
            return new Rect(left + tab * (TabWidth + TabGap) * u, TabTop * u, TabWidth * u, TabHeight * u);
        }

        private static Vector2 CloseCenter => new Vector2(Screen.width - 44f * HudPainter.Unit, 44f * HudPainter.Unit);

        private static Vector2 TokenCenter => new Vector2(46f, 50f) * HudPainter.Unit;

        private int TargetAt(Vector2 pointer)
        {
            float u = HudPainter.Unit;
            if (_tab && TabRect(0).Contains(pointer))
            {
                return TreeTabTarget;
            }

            if (_tab && (pointer - CloseCenter).magnitude < 22f * u)
            {
                return CloseTarget;
            }

            if (!_tab && ButtonRect(BackTarget).Contains(pointer))
            {
                return BackTarget;
            }

            if (!_tab && ButtonRect(GoTarget).Contains(pointer))
            {
                return GoTarget;
            }

            if (_card >= 0 && ButtonRect(BuyTarget).Contains(pointer))
            {
                return BuyTarget;
            }

            int card = _dial.ArmAt(pointer);
            return card >= 0 ? card : _card >= 0 && _page.Contains(pointer) && pointer.y < _page.y + ArtDrop * u ? HeroTarget : -1;
        }

        // ------------------------------------------------------------ Textos

        private static string WeaponName(WeaponId weapon) => weapon switch
        {
            WeaponId.Knife => Loc.T("Cuchillo", "Knife"),
            WeaponId.Pistol => Loc.T("Pistola", "Pistol"),
            WeaponId.Smg => Loc.T("Metralleta", "Submachine gun"),
            WeaponId.Chainsaw => Loc.T("Motosierra", "Chainsaw"),
            WeaponId.Scythe => Loc.T("Guadaña", "Scythe"),
            WeaponId.Launcher => Loc.T("Lanzagranadas", "Grenade launcher"),
            WeaponId.Lab => Loc.T("Báculo", "Staff"),
            _ => Loc.T("Minigun", "Minigun"),
        };

        private string SkillName(int card) => _upgrades[card] != null ? _upgrades[card].DisplayName : SoonText;

        private static string SoonText => Loc.T("Por llegar", "Coming soon");

        private static string SharpeningText => Loc.T("La habilidad de esta arma todavía se está afilando.", "This weapon's skill is still being sharpened.");

        private static string TitleText => Loc.T("Prestigio", "Prestige");

        private static string PromptText => Loc.T("Elige el arma que quieres prestigiar", "Choose the weapon to prestige");

        private static string BackText => Loc.T("Volver", "Back");

        private static string MapText(GameMap map) => Loc.F($"Una habilidad para {map.Name}", $"One skill for {map.Name}");

        private static string GoText(GameMap map) => Loc.F($"Ir a {map.Name}", $"Go to {map.Name}");

        private static string TokensText(int tokens) => tokens == 1 ? Loc.T("1 ficha", "1 token") : Loc.T("0 fichas", "0 tokens");

        /// <summary>Lo que pone el botón de comprar: 0, se puede; 1, aún no se vende; 2, ya se tiene; 3, ya se tiene otra; 4, no hay ficha.</summary>
        private static string BuyText(int state) => state switch
        {
            0 => Loc.T("Comprar: 1 ficha", "Buy: 1 token"),
            1 => Loc.T("Aún no se puede comprar", "Can't be bought yet"),
            2 => Loc.T("Ya es tuya", "Already yours"),
            3 => Loc.T("Solo una por mapa", "Only one per map"),
            _ => Loc.T("Te falta una ficha", "You need a token"),
        };

        private static string EarnText => Loc.T("Pásate este mapa para ganar una ficha: con ella se compra una habilidad.", "Clear this map to earn a token: it buys one skill.");

        private static string NoteText(bool tab, bool forNext, bool kept) => tab
            ? forNext ? Loc.T("Esta calle ya está vacía: lo que compres es para el siguiente mapa.", "This street is empty now: what you buy is for the next map.")
                : Loc.T("Solo vale en este mapa y empieza a notarse en cuanto tengas el arma.", "It only counts on this map and kicks in as soon as you have the weapon.")
            : kept ? Loc.T("En ese mapa conservas las almas y las mejoras que ya tenías.", "On that map you keep the souls and upgrades you already had.")
                : Loc.T("Pasarte este mapa te ha dado una ficha. También puedes gastarla allí, en la pestaña Prestigio del árbol.", "Clearing this map earned you a token. You can also spend it there, in the tree's Prestige tab.");

        /// <summary>
        /// Todo lo que puede escribir, para que <see cref="PrestigeBackstage"/> tenga sus letras trazadas antes de abrirlo. Las nuevas de cada texto eran
        /// tirones de hasta veinte milisegundos.
        /// </summary>
        internal static List<(string Text, FontStyle Font)> Texts()
        {
            var texts = new List<(string, FontStyle)>();
            void Add(FontStyle font, params string[] lines) => texts.AddRange(Array.ConvertAll(lines, line => (line, font)));
            GameMap map = GameMap.Current;
            Add(FontStyle.Bold, TitleText, PromptText, BackText, TokensText(0), TokensText(1), BuyText(0), BuyText(1), BuyText(2), BuyText(3), BuyText(4));
            Add(FontStyle.Italic, MapText(map), SoonText, EarnText, NoteText(true, false, false), NoteText(true, true, false), NoteText(false, false, false), NoteText(false, false, true));
            Add(FontStyle.Normal, SharpeningText);
            if (map.Next != null)
            {
                Add(FontStyle.Bold, GoText(map.Next));
                Add(FontStyle.Italic, MapText(map.Next));
            }

            foreach (WeaponId weapon in Cards)
            {
                Add(FontStyle.Bold, WeaponName(weapon));
                Add(FontStyle.Italic, WeaponName(weapon));
            }

            var catalog = Resources.Load<UpgradeCatalog>(UpgradeCatalog.ResourcePath);
            foreach (PrestigeSkill skill in Prestige.Offered)
            {
                foreach (UpgradeDefinition upgrade in catalog.Upgrades)
                {
                    if (upgrade != null && upgrade.Stat == Prestige.StatOf(skill))
                    {
                        Add(FontStyle.Bold, upgrade.DisplayName);
                        Add(FontStyle.Italic, upgrade.DisplayName, upgrade.Flavor);
                        Add(FontStyle.Normal, upgrade.Description);
                    }
                }
            }

            return texts;
        }

        /// <summary>
        /// Parte el texto en renglones que quepan en ese ancho, con la letra algo más pequeña si saldrían más de <see cref="MaxLines"/>, y luego los
        /// iguala: los estrecha mientras no salga uno más, para que no quede una palabra sola al final.
        /// </summary>
        private void Wrap(string text, float width)
        {
            if (_wrapped == text && Mathf.Approximately(_wrappedWidth, width))
            {
                return;
            }

            _wrapped = text;
            _wrappedWidth = width;
            Cut(text);
            int lines;
            for (_textSize = TextSize; (lines = Split(width)) > MaxLines && _textSize > 17f; _textSize -= 2f)
            {
            }

            float fits = width, step = 0.04f * width;
            while (lines > 1 && fits > 0.5f * width && Split(fits - step) <= lines)
            {
                fits -= step;
            }

            _lines.Clear();
            Split(fits, _lines);
        }

        /// <summary>
        /// Lo corta en palabras o, sin espacios (chino, japonés), en letras, y mide cada una. Una sola vez: medir renglones enteros con cada tamaño y cada
        /// ancho eran doce milisegundos al elegir un arma.
        /// </summary>
        private void Cut(string text)
        {
            bool letters = Loc.Language == GameLanguage.SimplifiedChinese || Loc.Language == GameLanguage.Japanese;
            string[] words = letters ? Array.ConvertAll(text.ToCharArray(), letter => letter.ToString()) : text.Split(' ');
            _space = letters ? 0f : HudPainter.Measure(" ", TextSize).x;
            _words.Clear();
            foreach (string word in words)
            {
                _words.Add((word, HudPainter.Measure(word, TextSize).x));
            }
        }

        /// <summary>Cuántos renglones salen en ese ancho. Con <paramref name="into"/>, además, los escribe ahí.</summary>
        private int Split(float width, List<string> into = null)
        {
            float scale = (float)HudPainter.FontSize(_textSize) / HudPainter.FontSize(TextSize), line = 0f;
            int lines = 1, first = 0;
            for (int i = 0; i < _words.Count; i++)
            {
                (string word, float wide) = _words[i];
                bool closing = word.Length > 0 && "。，、！？）」".IndexOf(word[0]) >= 0; // Nunca al principio de un renglón.
                if (i > first && !closing && line + wide * scale > width)
                {
                    into?.Add(Join(first, i));
                    lines++;
                    first = i;
                    line = 0f;
                }

                line += (wide + _space) * scale;
            }

            into?.Add(Join(first, _words.Count));
            return lines;
        }

        private string Join(int from, int to)
        {
            var line = new StringBuilder();
            for (int i = from; i < to; i++)
            {
                line.Append(i > from && _space > 0f ? " " : string.Empty).Append(_words[i].Text);
            }

            return line.ToString();
        }

        /// <summary>El tamaño al que un renglón cabe en ese ancho.</summary>
        private static float FitSize(string text, float size, float width, FontStyle font)
        {
            float needed = HudPainter.Measure(text, size, font).x;
            return needed > width ? size * width / needed : size;
        }

        /// <summary>Un renglón centrado en <paramref name="center"/> (en píxeles) que se encoge si no cabe en <paramref name="width"/>. Sobre el pergamino, sin sombra.</summary>
        private static void Line(Vector2 center, float width, string text, float size, Color color, FontStyle font = FontStyle.Normal, float shadow = 1f)
        {
            float tall = 2f * size * HudPainter.Unit;
            HudPainter.Text(new Rect(center.x - 0.5f * width, center.y - 0.5f * tall, width, tall), text, FitSize(text, size, width, font), TextAnchor.MiddleCenter, color, font, shadow);
        }

        // ------------------------------------------------------------ Dibujo

        private void OnGUI()
        {
            GUI.depth = _tab ? -20 : -200; // Encima del árbol o del resumen final; debajo de la pantalla de carga.
            if (Event.current.type != EventType.Repaint || _shown <= 0f)
            {
                return;
            }

            float alpha = Mathf.SmoothStep(0f, 1f, _shown);
            if (HudPainter.Begin())
            {
                if (!_tab)
                {
                    DrawBackdrop(alpha); // En el árbol, el suyo.
                }

                _dial.Draw(alpha, _tab && UpgradeTreeMenu.Instance.IsOpen ? 1f : alpha); // En el árbol, la calavera es la misma.
                HudPainter.End();
            }

            _evolution.PaintPage(alpha);
            DrawDetail(alpha);
            float chosen = _card >= 0 ? Mathf.SmoothStep(0f, 1f, 1.5f * _aside - 0.5f) * alpha : 0f;
            if (HudPainter.Begin())
            {
                DrawShapes(alpha, chosen);
                HudPainter.End();
            }

            DrawTexts(alpha, chosen);
            _evolution.PaintOver(alpha);
            _evolution.PaintCard(alpha);
            if (_token >= 0f && HudPainter.Begin())
            {
                DrawFlyingToken(alpha);
                HudPainter.End();
            }

            if (_tab)
            {
                DrawTabs(1, _treeLit, alpha);
            }
        }

        /// <summary>Lo oscuro de detrás, como en el árbol: humo de tinta que se mueve muy despacio.</summary>
        private static void DrawBackdrop(float alpha)
        {
            float now = Time.unscaledTime, tall = Screen.height;
            var screen = new Rect(0f, 0f, Screen.width, tall);
            HudPainter.Fill(screen, HudPainter.WithAlpha(HudPainter.Ink, alpha));
            for (int i = 0; i < 7; i++)
            {
                float t = now * (0.012f + 0.004f * i) + 1.7f * i;
                var center = new Vector2(Screen.width * (0.5f + 0.55f * Mathf.Sin(t + i)), tall * (0.5f + 0.45f * Mathf.Cos(0.8f * t + 2.1f * i)));
                HudPainter.Sprite(i % 2 == 0 ? TreeSprite.Smoke : TreeSprite.Smoke2, center, tall * (0.7f + 0.12f * i), new Color(0f, 0f, 0f, 0.42f * alpha), now * (i % 2 == 0 ? 2f : -1.5f) + 40f * i);
            }

            HudPainter.Sprite(TreeSprite.Vignette, screen.center, screen.size * 1.05f, new Color(0f, 0f, 0f, 0.85f * alpha));
        }

        /// <summary>Las dos pestañas, con la de delante encendida. <paramref name="otherLit"/>: lo encendida que está la otra bajo el ratón.</summary>
        internal static void DrawTabs(int front, float otherLit, float alpha)
        {
            if (front == 0 && alpha >= 1f)
            {
                PrestigeBackstage.Prepare(); // Con la pestaña a la vista: así al pulsarla no hay tirón.
            }

            float u = HudPainter.Unit;
            if (HudPainter.Begin())
            {
                for (int i = 0; i < 2; i++)
                {
                    MenuStyle.Plate(TabRect(i), i == front ? 1f : 0.35f * otherLit, false, 0f, alpha);
                }

                HudPainter.End();
            }

            for (int i = 0; i < 2; i++)
            {
                Rect rect = TabRect(i);
                float lit = i == front ? 1f : 0f;
                string name = i == 0 ? GameFonts.Title(Loc.T("EL ÁRBOL DE LA MUERTE", "THE TREE OF DEATH")) : TitleText;
                name += i == front ? string.Empty : Controls.PadActive ? $"  [{Controls.Wheel}]" : "  [P]";
                HudPainter.Text(rect, name, FitSize(name, 25f, rect.width - 28f * u, FontStyle.Bold), TextAnchor.MiddleCenter,
                    HudPainter.WithAlpha(MenuStyle.Mark(lit), alpha), FontStyle.Bold, 1f - lit);
            }
        }

        private void DrawShapes(float alpha, float chosen)
        {
            float u = HudPainter.Unit;
            bool held = Mouse.current != null && Mouse.current.leftButton.isPressed;
            if (chosen > 0.01f)
            {
                MenuStyle.Plate(ButtonRect(BuyTarget), _buyLit, held && CanBuy && _pressed == BuyTarget, _denied, (CanBuy ? 1f : 0.55f) * chosen);
            }

            if (_tab)
            {
                HudPainter.Medal(CloseCenter, 40f * u, HudPainter.WithAlpha(HudPainter.MedalFace, alpha), HudPainter.WithAlpha(HudPainter.Bone, (0.45f + 0.5f * _closeLit) * alpha));
                HudPainter.Glyph(UpgradeGlyph.Close, CloseCenter, 18f * u, HudPainter.WithAlpha(HudPainter.Bone, (0.75f + 0.25f * _closeLit) * alpha), 90f * _closeLit);
            }
            else
            {
                MenuStyle.Plate(ButtonRect(BackTarget), _backLit, held && _pressed == BackTarget, 0f, alpha);
                MenuStyle.Plate(ButtonRect(GoTarget), _goLit, held && _pressed == GoTarget, 0f, alpha);
            }

            DrawToken(TokenCenter, 52f * u, Tokens > 0 ? 1f : 0.4f, alpha);
        }

        private static void DrawToken(Vector2 center, float size, float strength, float alpha)
        {
            HudPainter.Medal(center, size, HudPainter.WithAlpha(HudPainter.MedalFace, alpha), HudPainter.WithAlpha(HudPainter.Violet, 0.95f * strength * alpha));
            HudPainter.Glyph(UpgradeGlyph.Skull, center, 0.54f * size, HudPainter.WithAlpha(HudPainter.Bone, strength * alpha));
        }

        /// <summary>La ficha, de camino a la página: en arco y dejando una estela, como las almas que se gastan en el árbol.</summary>
        private void DrawFlyingToken(float alpha)
        {
            float u = HudPainter.Unit;
            Vector2 from = TokenCenter, to = _evolution.SealCenter;
            var over = new Vector2(0.45f * from.x + 0.55f * to.x, Mathf.Min(from.y, to.y) - 30f * u);
            Vector2 At(float t) => Vector2.Lerp(Vector2.Lerp(from, over, t), Vector2.Lerp(over, to, t), t);
            float now = _token * _token * (3f - 2f * _token);
            for (int i = 4; i > 0; i--)
            {
                HudPainter.Sprite(TreeSprite.Dot, At(Mathf.Max(0f, now - 0.045f * i)), (34f - 6f * i) * u, HudPainter.WithAlpha(HudPainter.Bone, (0.55f - 0.11f * i) * alpha));
            }

            HudPainter.Glow(At(now), Vector2.one * (150f * u), new Color(0f, 0f, 0f, 0.5f * alpha));
            DrawToken(At(now), Mathf.Lerp(52f, 112f, now) * u, 1f, alpha);
        }

        // ------------------------------------------------------------ Los textos

        private void DrawTexts(float alpha, float chosen)
        {
            float u = HudPainter.Unit;
            if (!_tab)
            {
                Line(new Vector2(_center.x, _page.y - 32f * u), 2f * PrestigeDialView.Radius * _scale, TitleText, MenuStyle.TitleSize, HudPainter.WithAlpha(HudPainter.BoneWarm, alpha), FontStyle.Bold);
            }

            HudPainter.Text(new Rect(84f * u, 22f * u, 500f * u, 44f * u), TokensText(Tokens), 32f, TextAnchor.MiddleLeft, HudPainter.WithAlpha(HudPainter.Bone, alpha), FontStyle.Bold);
            if (_earned)
            {
                HudPainter.Text(new Rect(85f * u, 62f * u, 500f * u, 26f * u), MapText(_map), 19f, TextAnchor.MiddleLeft, HudPainter.WithAlpha(HudPainter.Bone, 0.62f * alpha), FontStyle.Italic);
            }

            WriteName(alpha);
            if (chosen > 0.01f)
            {
                int state = !Open ? 1 : _owned == _skills[_card] ? 2 : _owned != PrestigeSkill.None ? 3 : Tokens > 0 ? 0 : 4;
                DrawButton(ButtonRect(BuyTarget), BuyText(state), _buyLit, (CanBuy ? 1f : 0.7f) * chosen);
            }

            if (!_tab)
            {
                DrawButton(ButtonRect(BackTarget), BackText, _backLit, alpha);
                DrawButton(ButtonRect(GoTarget), GoText(_map), _goLit, alpha);
            }

            Line(new Vector2(0.5f * Screen.width, _page.y + (NoteTop - PageTop) * u), Screen.width - 2f * Margin * u, _earned ? NoteText(_tab, _forNext, _kept) : EarnText, 19f, HudPainter.WithAlpha(HudPainter.BoneDim, 0.8f * alpha), FontStyle.Italic);
        }

        /// <summary>Debajo del dial, siempre en el mismo sitio, el arma señalada y su habilidad. Sin ninguna, lo que hay que hacer.</summary>
        private void WriteName(float alpha)
        {
            float u = HudPainter.Unit, prompt = Mathf.Clamp01(1f - 2f * _aside);
            var at = new Vector2(_center.x, _center.y + NameDrop * _scale);
            float width = Mathf.Min(1.7f * PrestigeDialView.Radius * _scale, Screen.width - 2f * Margin * u);
            for (int i = 0; i < Cards.Length; i++)
            {
                float seen = i == _evolution.Arm || i == _card ? 0f : Mathf.Clamp01(2f * _named[i] - 1f) * alpha; // El de la página ya se lee en ella.
                prompt = Mathf.Min(prompt, 1f - Mathf.Clamp01(2f * _named[i]));
                if (seen > 0.01f)
                {
                    bool offered = _upgrades[i] != null;
                    Line(at, width, WeaponName(Cards[i]), 36f, HudPainter.WithAlpha(offered ? HudPainter.BoneWarm : HudPainter.Bone, seen), FontStyle.Bold);
                    Line(at + new Vector2(0f, 35f * u), width, SkillName(i), 23f, HudPainter.WithAlpha(offered ? SkillInk : HudPainter.BoneDim, seen), FontStyle.Italic);
                }
            }

            Line(at + new Vector2(0f, 14f * u), Screen.width - 2f * Margin * u, PromptText, 28f, HudPainter.WithAlpha(HudPainter.Bone, 0.9f * prompt * alpha), FontStyle.Bold);
        }

        private static void DrawButton(Rect rect, string text, float lit, float alpha) =>
            HudPainter.Text(rect, text, FitSize(text, MenuStyle.RowSize, rect.width - 2f * MenuStyle.Padding * HudPainter.Unit, FontStyle.Bold), TextAnchor.MiddleCenter,
                HudPainter.WithAlpha(MenuStyle.Mark(lit), alpha), FontStyle.Bold, lit < 0.5f ? 1f : 0f);

        /// <summary>Lo escrito en la página, con las tintas de la ficha del árbol: el arma, cómo se llama su habilidad y lo que hace.</summary>
        private void DrawDetail(float alpha)
        {
            int card = _evolution.Arm;
            alpha *= Mathf.Clamp01((_evolution.PageSeconds - 0.04f) / 0.30f);
            if (card < 0 || alpha <= 0.01f)
            {
                return;
            }

            float u = HudPainter.Unit, middle = _page.center.x, top = _page.y, width = _page.width - 2f * PagePadding * u;
            UpgradeDefinition upgrade = _upgrades[card];
            string weapon = WeaponName(Cards[card]);
            if (HudPainter.Begin())
            {
                float half = Mathf.Min(0.5f * width, 250f * u);
                var rule = new Vector2(middle, top + RuleDrop * u);
                HudPainter.Line(rule - new Vector2(half, 0f), rule - new Vector2(12f * u, 0f), 1.3f * u, HudPainter.WithAlpha(FaintInk, 0.5f * alpha));
                HudPainter.Line(rule + new Vector2(12f * u, 0f), rule + new Vector2(half, 0f), 1.3f * u, HudPainter.WithAlpha(FaintInk, 0.5f * alpha));
                HudPainter.Sprite(TreeSprite.DiamondFace, rule, 14f * u, HudPainter.WithAlpha(FaintInk, 0.85f * alpha));
                HudPainter.End();
            }

            Color name = upgrade != null ? Color.Lerp(HudPainter.PenInk, PrestigeEvolution.VioletInk, _evolution.Changed) : HudPainter.PenInk;
            Line(new Vector2(middle, top + WeaponDrop * u), width, upgrade != null ? weapon : SkillName(card), 23f, HudPainter.WithAlpha(FaintInk, alpha), FontStyle.Italic, 0f);
            Line(new Vector2(middle, top + SkillDrop * u), width, upgrade != null ? upgrade.DisplayName : weapon, 45f, HudPainter.WithAlpha(name, alpha), FontStyle.Bold, 0f);
            Wrap(upgrade != null ? upgrade.Description : SharpeningText, width);
            float step = 1.30f * _textSize * u, y = top + DetailDrop * u + 0.5f * (DetailRoom * u - step * _lines.Count - (upgrade != null ? 36f * u : 0f)) + 0.5f * step;
            foreach (string line in _lines)
            {
                Line(new Vector2(middle, y), width * 1.1f, line, _textSize, HudPainter.WithAlpha(HudPainter.PenInk, alpha), FontStyle.Normal, 0f);
                y += step;
            }

            if (upgrade != null)
            {
                Line(new Vector2(middle, y + 9f * u), width, upgrade.Flavor, 21f, HudPainter.WithAlpha(FaintInk, alpha), FontStyle.Italic, 0f);
            }
        }

        // ------------------------------------------------------------ Para las capturas

        /// <summary>Compra la del arma elegida y entra en el mapa.</summary>
        internal static void DebugBuyAndGo()
        {
            _instance.Buy();
            _instance.Go();
        }

        /// <summary>Elige el arma (0..7), como con un clic.</summary>
        internal static void DebugCard(int card) => _instance.Pick(Mathf.Clamp(card, 0, Cards.Length - 1));

        /// <summary>Señala una ficha (0..7), como al pasar el ratón; con -1, ninguna.</summary>
        internal static void DebugPoint(int card) => _instance._focus = Mathf.Clamp(card, -1, Cards.Length - 1);

        /// <summary>Compra la del arma elegida, sin salir.</summary>
        internal static void DebugBuy() => _instance.Buy();
    }
}
