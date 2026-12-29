using System;
using GranVia.Gameplay.Upgrades.Tree;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>Las habilidades que tienen ficha en <see cref="AbilityHud"/>, de abajo arriba.</summary>
    internal enum AbilityId
    {
        Shadow,
        Grenade,
        Breath,
        Dance,
        Wave,
        Hour,

        /// <summary>La última (arriba del todo): solo sale con la guadaña en la mano y así las demás no se mueven.</summary>
        Scythe,
    }

    /// <summary>
    /// Las habilidades especiales, en columna abajo a la izquierda (enfrente de las armas) y todas con la misma ficha: el
    /// icono de la mejora que la desbloquea, su nombre y, en la esquina, el control con el que se lanza. Recargando, la
    /// ficha está apagada y se llena de tinta violeta de abajo arriba, con los segundos al lado; al quedar lista da un
    /// salto, se enciende en hueso y suelta un anillo de pluma. Si se pulsa sin estar lista, tiembla en rojo. Solo salen
    /// las que se tienen y, de ellas, las que valen con lo que se lleva en la mano.
    /// </summary>
    internal sealed class AbilityHud : MonoBehaviour
    {
        private const float TileSize = 58f; // Como las fichas de las armas.
        private const float RowHeight = 74f;
        private const float ReadyFlash = 0.55f;
        private const float AppearTime = 0.18f;

        // Más bajos que en el árbol: suenan en plena matanza y muchas veces.
        private const float DenyVolume = 0.3f;
        private const float ReadyVolume = 0.16f;

        // Lo que ocupan la ficha y el icono dentro de su celda del atlas (de abajo arriba): entre esos topes sube la tinta.
        private const float TileBottom = 0.09f, TileTop = 0.91f;

        private sealed class Card
        {
            public string Spanish;
            public string English;
            public string Key; // null = el botón derecho del ratón.
            public AbilityId Id;

            public string PadKey => Id switch
            {
                AbilityId.Shadow => Controls.ShadowKey,
                AbilityId.Grenade => Controls.GrenadeKey,
                AbilityId.Scythe => Controls.ScytheKey,
                _ => null, // Una flecha de la cruceta.
            };

            public UpgradeGlyph Glyph;
            public Func<bool> Shown;
            public Func<float> Left; // Segundos que faltan (0 o menos: lista).
            public Func<float> Wait; // Lo que dura la recarga entera.
            public Func<string> Detail; // Segunda línea en vez de los segundos (null = los segundos, o nada si está lista).
            public Func<float> Next; // 0..1: lo que lleva cargado el siguiente uso, si se guardan varios.

            public bool Visible;
            public bool Bought; // Comprada con el árbol abierto: se estrena al cerrarlo.
            public float Alpha;
            public float Slot = -1f; // En qué fila va (con decimales mientras se mueve).
            public bool Ready = true;
            public float Flash;
            public float Denied;
            public int Seconds = -1; // El texto se rehace solo al cambiar.
            public string SecondsText;
            public string Line;
            public Vector2 Center;
        }

        private static AbilityHud _instance;

        private Card[] _cards;
        private FirstPersonPlayer _player;
        private int _grenadesShown = -1;
        private int _capacityShown = -1;
        private string _grenadesText;

        private void Awake()
        {
            _instance = this;
            useGUILayout = false; // Todo va por coordenadas: sin la pasada de Layout.
            _cards = new[] // En el orden de AbilityId.
            {
                new Card
                {
                    Spanish = "Sombra", English = "Shadow", Glyph = UpgradeGlyph.Cloud,
                    Shown = () => ShadowPower.Instance != null && ShadowPower.Instance.IsUnlocked,
                    Left = () => ShadowPower.Instance.SecondsLeft, Wait = () => ShadowPower.Instance.Cooldown,
                },
                new Card
                {
                    Spanish = "Granada", English = "Grenade", Key = "G", Glyph = UpgradeGlyph.Grenade,
                    Shown = () => Arsenal.Instance != null && Arsenal.Instance.GrenadeCapacity > 0,
                    Left = () => Arsenal.Instance.Grenades > 0 ? 0f : Arsenal.Instance.GrenadeSecondsLeft, Wait = () => Arsenal.GrenadeRecharge,
                    Detail = GrenadesText, Next = () => Arsenal.Instance.GrenadeProgress,
                },
                new Card
                {
                    Spanish = "Hálito helado", English = "Cold Breath", Key = DeathAbilities.BreathKey, Glyph = UpgradeGlyph.Frost,
                    Shown = () => DeathAbilities.Instance != null && DeathAbilities.Instance.BreathLevel > 0,
                    Left = () => DeathAbilities.Instance.BreathLeft, Wait = () => DeathAbilities.Instance.BreathWait,
                },
                new Card
                {
                    Spanish = "Danza macabra", English = "Danse Macabre", Key = DeathAbilities.DanceKey, Glyph = UpgradeGlyph.Bell,
                    Shown = () => DeathAbilities.Instance != null && DeathAbilities.Instance.DanceLevel > 0,
                    Left = () => DeathAbilities.Instance.DanceLeft, Wait = () => DeathAbilities.Instance.DanceWait,
                },
                new Card
                {
                    Spanish = "Oleada negra", English = "Black Wave", Key = DeathAbilities.WaveKey, Glyph = UpgradeGlyph.CrowWave,
                    Shown = () => CityLife.ChargeShown,
                    Left = () => CityLife.ChargeLeft, Wait = () => CityLife.ChargeCooldown,
                },
                new Card
                {
                    Spanish = "Hora final", English = "Final Hour", Key = DeathAbilities.HourKey, Glyph = UpgradeGlyph.Doom,
                    Shown = () => DeathAbilities.Instance != null && DeathAbilities.Instance.HourLevel > 0,
                    Left = () => DeathAbilities.Instance.HourLeft, Wait = () => DeathAbilities.Instance.HourWait,
                },
                new Card
                {
                    // Sin recarga: apagada mientras vuela, y entonces la misma tecla la hace volver.
                    Spanish = "Guadaña errante", English = "Wandering Scythe", Key = "Q", Glyph = UpgradeGlyph.Echo,
                    Shown = () => Arsenal.Instance != null && Arsenal.Instance.WieldsScythe && Arsenal.Instance.ScytheBoomerangOwned,
                    Left = () => Lab.ScytheBoomerang.Busy ? 1f : 0f, Wait = () => 1f,
                    Detail = () => Lab.ScytheBoomerang.Busy ? Loc.T("Que vuelva", "Call it back") : null,
                },
            };
            for (int i = 0; i < _cards.Length; i++)
            {
                _cards[i].Id = (AbilityId)i;
            }
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
            }
        }

        private static TreeAudio Audio => Upgrades.UpgradeTreeMenu.Instance != null ? Upgrades.UpgradeTreeMenu.Instance.Audio : null;

        /// <summary>
        /// Se ha pulsado sin poder lanzarla: su ficha tiembla en rojo y suena el golpe sordo de «no llega». Si no se
        /// tiene, no hay ficha que mover y solo suena.
        /// </summary>
        internal static void Deny(AbilityId ability)
        {
            if (ability == AbilityId.Grenade && DeathAbilities.Instance != null && DeathAbilities.Instance.HoldGrenade())
            {
                return; // Pulsada un pelo antes de tiempo: sale en cuanto cargue.
            }

            Audio?.Error(DenyVolume);
            if (_instance != null)
            {
                _instance._cards[(int)ability].Denied = 1f;
            }
        }

        private string GrenadesText()
        {
            Arsenal arsenal = Arsenal.Instance;
            if (arsenal.Grenades <= 0)
            {
                return null; // Los segundos que faltan.
            }

            if (_grenadesText == null || arsenal.Grenades != _grenadesShown || arsenal.GrenadeCapacity != _capacityShown)
            {
                _grenadesShown = arsenal.Grenades;
                _capacityShown = arsenal.GrenadeCapacity;
                _grenadesText = $"{_grenadesShown} / {_capacityShown}";
            }

            return _grenadesText;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            int row = 0;
            bool chime = false;
            foreach (Card card in _cards)
            {
                bool shown = card.Shown();
                card.Bought |= shown && !card.Visible && GameInput.MenuOpen;
                card.Visible = shown;
                if (card.Bought && !GameInput.MenuOpen)
                {
                    // Su salida se perdía detrás del árbol: entra ahora, con el mismo salto que al quedar lista.
                    card.Bought = false;
                    card.Alpha = 0f;
                    card.Flash = 1f;
                    chime |= shown;
                }

                card.Alpha = Mathf.MoveTowards(card.Alpha, card.Visible ? 1f : 0f, dt / AppearTime);
                card.Flash = Mathf.MoveTowards(card.Flash, 0f, dt / ReadyFlash);
                card.Denied = Mathf.MoveTowards(card.Denied, 0f, dt * 3f);
                if (!card.Visible)
                {
                    card.Ready = true; // Al volver a salir ya lista, sin destello.
                    continue;
                }

                card.Slot = card.Alpha <= 0f || card.Slot < 0f ? row : Mathf.MoveTowards(card.Slot, row, dt * 8f);
                row++;
                bool ready = card.Left() <= 0f;
                if (ready && !card.Ready)
                {
                    card.Flash = 1f;
                    chime |= card != _cards[(int)AbilityId.Scythe]; // La guadaña ya suena al cogerla.
                }

                card.Ready = ready;
            }

            if (chime && !GameInput.MenuOpen && !GameInput.Cinematic)
            {
                Audio?.Reveal(ReadyVolume); // Uno solo aunque vuelvan varias a la vez.
            }
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || GameInput.MenuOpen || GameInput.Cinematic)
            {
                return;
            }

            if (_player == null)
            {
                _player = FindAnyObjectByType<FirstPersonPlayer>();
            }

            float top = -1f;
            foreach (Card card in _cards)
            {
                top = card.Alpha > 0f ? Mathf.Max(top, card.Slot) : top;
            }

            if (top < 0f || _player == null || !_player.IsFirstPerson || !HudPainter.Begin())
            {
                return;
            }

            float u = HudPainter.Unit;
            float bottom = Screen.height - 98f * u; // Encima de la ayuda de teclas.
            HudPainter.InkBacking(new Vector2(120f * u, bottom - 0.5f * top * RowHeight * u), new Vector2(340f, 170f + top * RowHeight * 1.25f) * u, 0.95f,
                new Vector2(0f, Screen.height));
            foreach (Card card in _cards)
            {
                if (card.Alpha > 0f)
                {
                    float shake = 4f * card.Denied * Mathf.Sin(Time.time * 55f);
                    card.Center = new Vector2((70f - 26f * (1f - card.Alpha) + shake) * u, bottom - card.Slot * RowHeight * u);
                    DrawCard(card, u);
                }
            }

            HudPainter.End();
            foreach (Card card in _cards)
            {
                if (card.Alpha > 0f)
                {
                    DrawTexts(card, u);
                }
            }
        }

        private static void DrawCard(Card card, float u)
        {
            float flash = card.Flash;
            float size = TileSize * u * (1f + 0.22f * flash * flash);
            // La sombra de la ficha se alarga por debajo del nombre, sin salirse de la pincelada de la columna.
            HudPainter.Glow(card.Center + new Vector2(76f, 2f) * u, new Vector2(340f, 124f) * u, HudPainter.WithAlpha(HudPainter.Ink, 0.62f * card.Alpha));
            card.Line = card.Detail?.Invoke();
            if (card.Ready)
            {
                DrawReady(card, size, u);
            }
            else
            {
                float left = card.Visible ? card.Left() : 0f;
                float readiness = Mathf.Clamp01(1f - left / Mathf.Max(0.01f, card.Wait()));
                card.Line ??= Seconds(card, Mathf.CeilToInt(left));
                DrawRecharge(card, size, readiness, u);
            }

            DrawKey(card, KeyCenter(card, u), u);
        }

        private static string Seconds(Card card, int seconds)
        {
            if (card.SecondsText == null || seconds != card.Seconds)
            {
                card.Seconds = seconds;
                card.SecondsText = Loc.F($"{seconds} s", $"{seconds} s");
            }

            return card.SecondsText;
        }

        private static Vector2 KeyCenter(Card card, float u) => card.Center + new Vector2(-0.46f, -0.46f) * TileSize * u;

        private static void DrawTexts(Card card, float u)
        {
            Vector2 center = card.Center;
            float x = center.x + 44f * u;
            bool two = card.Line != null;
            HudPainter.Text(new Rect(x, center.y - (two ? 30f : 14f) * u, 240f * u, 28f * u), Loc.T(card.Spanish, card.English), 20f, TextAnchor.MiddleLeft,
                HudPainter.WithAlpha(Color.Lerp(GameHud.TextViolet, HudPainter.BoneWarm, card.Flash), (card.Ready ? 1f : 0.88f) * card.Alpha), FontStyle.Bold, GameHud.TextShadow);
            if (two)
            {
                HudPainter.Text(new Rect(x, center.y - 5f * u, 240f * u, 34f * u), card.Line, 24f, TextAnchor.MiddleLeft,
                    HudPainter.WithAlpha(HudPainter.Bone, card.Alpha), FontStyle.Bold, GameHud.TextShadow);
            }

            string shown = Controls.PadActive ? card.PadKey : card.Key;
            if (shown != null)
            {
                Vector2 key = KeyCenter(card, u);
                HudPainter.Text(new Rect(key.x - 15f * u, key.y - 13f * u, 30f * u, 26f * u), shown, shown.Length > 1 ? 14f : 17f, TextAnchor.MiddleCenter,
                    HudPainter.WithAlpha(HudPainter.Bone, (card.Ready ? 1f : 0.6f) * card.Alpha), FontStyle.Bold, 0f);
            }
        }

        /// <summary>El filo de la ficha y de la tecla, que se vuelve rojo si se ha pulsado sin poder.</summary>
        private static Color Edge(Card card, Color color, float alpha) =>
            HudPainter.WithAlpha(Color.Lerp(color, HudPainter.Crimson, card.Denied), Mathf.Lerp(alpha, 1f, card.Denied) * card.Alpha);

        /// <summary>Lista: la ficha de hueso con el filo violeta (como el arma elegida) y, recién llena, el anillo que se abre.</summary>
        private static void DrawReady(Card card, float size, float u)
        {
            Vector2 center = card.Center;
            float flash = card.Flash, alpha = card.Alpha;
            HudPainter.Glow(center, Vector2.one * size * (2.1f + 0.8f * flash), HudPainter.WithAlpha(HudPainter.Violet, (0.16f + 0.6f * flash) * alpha), 1f);
            HudPainter.Tile(center, size, HudPainter.WithAlpha(HudPainter.Bone, alpha), Edge(card, HudPainter.Violet, 0.95f));
            HudPainter.Glyph(card.Glyph, center, size * 0.6f, HudPainter.WithAlpha(Color.Lerp(HudPainter.PenInk, HudPainter.VioletDeep, flash), alpha));

            // Con varios usos guardados, lo que lleva el siguiente.
            float next = card.Next != null && card.Visible ? card.Next() : 1f;
            if (next < 1f)
            {
                HudPainter.Bar(center + new Vector2(-24f, 34f) * u, 48f * u, next, 3f * u, HudPainter.Violet, alpha);
            }

            if (flash <= 0f)
            {
                return;
            }

            // El mismo gesto que el anillo de la siega: la «o» de pluma que se abre y se apaga.
            float open = 1f - flash * flash;
            float radius = Mathf.Lerp(34f, 58f, open) * u;
            float thick = Mathf.Lerp(9f, 3f, open) * u, thin = Mathf.Lerp(3.5f, 1.2f, open) * u;
            HudPainter.PenArc(center, radius, thick + 3f * u, thin + 3f * u, 135f, 0f, 0f, 0f, 360f, HudPainter.WithAlpha(HudPainter.Ink, 0.5f * flash * alpha));
            HudPainter.PenArc(center, radius, thick, thin, 135f, 0f, 0f, 0f, 360f, HudPainter.WithAlpha(HudPainter.Violet, flash * alpha));
        }

        /// <summary>Recargando: la ficha apagada y la tinta que sube por ella; lo que ya está cubierto se enciende.</summary>
        private static void DrawRecharge(Card card, float size, float readiness, float u)
        {
            Vector2 center = card.Center;
            float alpha = card.Alpha;
            HudPainter.Tile(center, size, HudPainter.WithAlpha(HudPainter.DarkFace, 0.94f * alpha), Edge(card, HudPainter.Bone, 0.3f));
            HudPainter.Glyph(card.Glyph, center, size * 0.6f, HudPainter.WithAlpha(HudPainter.Bone, 0.28f * alpha));
            if (readiness <= 0f)
            {
                return;
            }

            float level = Mathf.Lerp(TileBottom, TileTop, readiness);
            HudPainter.Part(TreeAtlas.Uv(TreeSprite.TileFace), new Rect(0f, 0f, 1f, level), center, Vector2.one * size, HudPainter.WithAlpha(HudPainter.VioletDeep, 0.8f * alpha));

            // El icono es más pequeño que la ficha: su corte, a la misma altura de pantalla.
            float glyphLevel = Mathf.Clamp01(0.5f + (level - 0.5f) / 0.6f);
            HudPainter.Part(TreeAtlas.Uv(card.Glyph), new Rect(0f, 0f, 1f, glyphLevel), center, Vector2.one * size * 0.6f, HudPainter.WithAlpha(HudPainter.Bone, alpha));

            // La superficie de la tinta, más estrecha en las esquinas redondeadas.
            float edge = Mathf.Min(level - TileBottom, TileTop - level);
            float half = size * Mathf.Lerp(0.3f, 0.385f, Mathf.Clamp01(edge / 0.1f));
            float y = center.y + (0.5f - level) * size;
            HudPainter.Line(new Vector2(center.x - half, y), new Vector2(center.x + half, y), 3f * u, HudPainter.WithAlpha(HudPainter.Violet, alpha));
        }

        /// <summary>El lado de la cruceta que lanza cada habilidad (ver <see cref="Controls"/>).</summary>
        private static void DrawPadArrow(AbilityId ability, Vector2 center, float u, Color color)
        {
            Vector2 way = ability switch
            {
                AbilityId.Breath => new Vector2(0f, -1f), // En pantalla, la Y va hacia abajo.
                AbilityId.Dance => new Vector2(1f, 0f),
                AbilityId.Wave => new Vector2(0f, 1f),
                _ => new Vector2(-1f, 0f),
            };
            var side = new Vector2(-way.y, way.x);
            Vector2 tip = center + way * 7f * u;
            HudPainter.Line(center - way * 7f * u, tip, 2.6f * u, color);
            HudPainter.Line(tip - (way + side) * 5f * u, tip, 2.6f * u, color);
            HudPainter.Line(tip - (way - side) * 5f * u, tip, 2.6f * u, color);
        }

        /// <summary>El control: el medallón de las fichas, con un ratón de botón derecho encendido o sitio para la letra.</summary>
        private static void DrawKey(Card card, Vector2 center, float u)
        {
            float alpha = (card.Ready ? 1f : 0.75f) * card.Alpha;
            HudPainter.Medal(center, 30f * u, HudPainter.WithAlpha(HudPainter.MedalFace, card.Alpha), Edge(card, card.Ready ? HudPainter.Violet : HudPainter.Bone, 0.7f));
            if (Controls.PadActive)
            {
                if (card.PadKey == null)
                {
                    DrawPadArrow(card.Id, center, u, HudPainter.WithAlpha(HudPainter.Bone, alpha));
                }

                return;
            }

            if (card.Key != null)
            {
                return;
            }

            var mouse = new Vector2(13f, 18f) * u;
            Rect uv = TreeAtlas.Uv(TreeSprite.Badge);
            Color body = HudPainter.WithAlpha(HudPainter.Bone, 0.42f * alpha);
            HudPainter.Part(uv, new Rect(0f, 0f, 1f, 0.5f), center, mouse, body);
            HudPainter.Part(uv, new Rect(0f, 0.57f, 0.45f, 0.43f), center, mouse, body);
            HudPainter.Part(uv, new Rect(0.55f, 0.57f, 0.45f, 0.43f), center, mouse, HudPainter.WithAlpha(HudPainter.Violet, alpha));
        }
    }
}
