using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Marcador de las armas, abajo a la derecha (arma, balas, granadas y teclas), la mira que se abre al
    /// disparar y la cruz que avisa de un acierto. Solo aparece cuando ya se tiene alguna.
    /// </summary>
    internal sealed class ArsenalHud : MonoBehaviour
    {
        private static readonly Color Bone = new Color(0.93f, 0.9f, 0.82f);
        private static readonly Color Dim = new Color(1f, 1f, 1f, 0.62f);
        private static readonly Color Ember = new Color(1f, 0.42f, 0.28f);

        private Arsenal _arsenal;
        private FirstPersonPlayer _player;
        private GUIStyle _name;
        private GUIStyle _ammo;
        private GUIStyle _small;

        private void Awake()
        {
            _arsenal = GetComponent<Arsenal>();
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || GameInput.MenuOpen || GameInput.Cinematic || _arsenal.View == null || !_arsenal.HasAnyWeapon)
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

            EnsureStyles();
            Matrix4x4 previous = GUI.matrix;
            float scale = Mathf.Max(1f, Screen.height / 900f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float width = Screen.width / scale;
            float height = Screen.height / scale;
            if (_arsenal.UsingGun)
            {
                DrawCrosshair(width * 0.5f, height * 0.5f, height);
            }

            DrawPanel(width - 24f, height - 22f);
            GUI.matrix = previous;
        }

        private void DrawCrosshair(float x, float y, float height)
        {
            // La mira se abre justo lo que se puede desviar la bala.
            float fov = Camera.main != null ? Camera.main.fieldOfView : 60f;
            float gap = 5f + height * 0.5f * Mathf.Tan(_arsenal.Spread * Mathf.Deg2Rad) / Mathf.Tan(0.5f * fov * Mathf.Deg2Rad);
            var line = new Color(1f, 1f, 1f, 0.8f);
            Box(x - gap - 8f, y - 1f, 8f, 2f, line);
            Box(x + gap, y - 1f, 8f, 2f, line);
            Box(x - 1f, y - gap - 8f, 2f, 8f, line);
            Box(x - 1f, y + gap, 2f, 8f, line);

            float hit = _arsenal.HitMarker;
            if (hit <= 0f)
            {
                return;
            }

            Matrix4x4 straight = GUI.matrix;
            GUI.matrix = straight * Matrix4x4.TRS(new Vector3(x, y, 0f), Quaternion.Euler(0f, 0f, 45f), Vector3.one);
            Color color = Ember;
            color.a = hit;
            float far = 9f + 5f * hit;
            Box(far, -1f, 8f, 2f, color);
            Box(-far - 8f, -1f, 8f, 2f, color);
            Box(-1f, far, 2f, 8f, color);
            Box(-1f, -far - 8f, 2f, 8f, color);
            GUI.matrix = straight;
        }

        private void DrawPanel(float right, float bottom)
        {
            GUI.color = new Color(1f, 1f, 1f, 0.6f);
            GUI.DrawTexture(new Rect(right + 24f - 520f, bottom + 22f - 190f, 520f, 190f), Backing());
            GUI.color = Color.white;

            // Teclas: lo que se tiene, con lo elegido encendido.
            float x = right;
            float y = bottom - 20f;
            if (_arsenal.GrenadeCapacity > 0)
            {
                x = Slot(x, y, "G", "Granada", false);
            }

            if (_arsenal.IsUnlocked(WeaponId.Smg))
            {
                x = Slot(x, y, "3", "Metralleta", _arsenal.Current == WeaponId.Smg);
            }

            if (_arsenal.IsUnlocked(WeaponId.Pistol))
            {
                x = Slot(x, y, "2", "Pistola", _arsenal.Current == WeaponId.Pistol);
            }

            Slot(x, y, "1", _arsenal.View.ScythePower > 0f || ScytheOwned() ? "Guadaña" : "Mano", _arsenal.Current == WeaponId.Scythe);
            y -= 12f;

            // Granadas: una calaverita por cada una; la que se está recargando se va llenando.
            for (int i = 0; i < _arsenal.GrenadeCapacity; i++)
            {
                float left = right - 14f - i * 20f;
                bool ready = i < _arsenal.Grenades;
                DrawSkull(left, y - 16f, ready ? Bone : new Color(1f, 1f, 1f, 0.2f));
                if (i == _arsenal.Grenades)
                {
                    Box(left, y + 1f, 14f * _arsenal.GrenadeProgress, 2f, Ember);
                }
            }

            if (!_arsenal.UsingGun)
            {
                return;
            }

            (string gun, int ammo, int magazine) = _arsenal.GunInfo;
            float top = _arsenal.GrenadeCapacity > 0 ? y - 74f : y - 52f;
            Text(new Rect(right - 300f, top - 14f, 300f, 22f), gun, _name, Bone);
            string total = $" / {magazine}";
            float totalWidth = _small.CalcSize(new GUIContent(total)).x;
            Text(new Rect(right - totalWidth, top + 20f, totalWidth + 4f, 24f), total, _small, Dim);
            Text(new Rect(right - 300f, top + 2f, 300f - totalWidth, 48f), ammo.ToString(), _ammo, ammo <= magazine / 5 ? Ember : Bone);
            if (_arsenal.View.IsReloading)
            {
                Box(right - 110f, top + 49f, 110f, 2f, new Color(1f, 1f, 1f, 0.2f));
                Box(right - 110f, top + 49f, 110f * _arsenal.View.ReloadProgress, 2f, Bone);
            }
        }

        private static Texture2D _backing;

        /// <summary>Sombra suave en la esquina, para leerse sobre la acera clara.</summary>
        private static Texture2D Backing()
        {
            if (_backing != null)
            {
                return _backing;
            }

            const int Size = 64;
            _backing = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float dx = 1f - x / (Size - 1f);
                    float dy = y / (Size - 1f);
                    float falloff = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    _backing.SetPixel(x, y, new Color(0.03f, 0.04f, 0.07f, falloff * falloff * (3f - 2f * falloff)));
                }
            }

            _backing.Apply(false, true);
            return _backing;
        }

        private static ScytheAttack _scythe;

        private static bool ScytheOwned()
        {
            _scythe = _scythe != null ? _scythe : FindAnyObjectByType<ScytheAttack>();
            return _scythe != null && _scythe.HasScythe;
        }

        private float Slot(float right, float y, string key, string label, bool selected)
        {
            string text = $"[{key}] {label}";
            float width = _small.CalcSize(new GUIContent(text)).x;
            Text(new Rect(right - width, y, width + 4f, 22f), text, _small, selected ? Bone : Dim);
            if (selected)
            {
                Box(right - width, y + 21f, width, 1.5f, Ember);
            }

            return right - width - 16f;
        }

        private static void DrawSkull(float x, float y, Color color)
        {
            Box(x + 2f, y, 10f, 2f, color);
            Box(x, y + 2f, 14f, 3f, color);
            Box(x, y + 5f, 2f, 4f, color);
            Box(x + 6f, y + 5f, 2f, 4f, color);
            Box(x + 12f, y + 5f, 2f, 4f, color);
            Box(x + 1f, y + 9f, 12f, 2f, color);
            Box(x + 3f, y + 11f, 2f, 3f, color);
            Box(x + 6f, y + 11f, 2f, 3f, color);
            Box(x + 9f, y + 11f, 2f, 3f, color);
        }

        private static void Box(float x, float y, float width, float height, Color color)
        {
            Color previous = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.35f * color.a);
            GUI.DrawTexture(new Rect(x + 1f, y + 1f, width, height), Texture2D.whiteTexture);
            GUI.color = color;
            GUI.DrawTexture(new Rect(x, y, width, height), Texture2D.whiteTexture);
            GUI.color = previous;
        }

        private static void Text(Rect rect, string text, GUIStyle style, Color color)
        {
            style.normal.textColor = new Color(0.02f, 0.03f, 0.06f, 0.75f * color.a);
            GUI.Label(new Rect(rect.x + 1.5f, rect.y + 1.5f, rect.width, rect.height), text, style);
            style.normal.textColor = color;
            GUI.Label(rect, text, style);
        }

        private void EnsureStyles()
        {
            if (_name != null)
            {
                return;
            }

            _name = new GUIStyle(GUI.skin.label) { font = GameFonts.Serif, fontSize = 16, alignment = TextAnchor.UpperRight };
            _ammo = new GUIStyle(GUI.skin.label) { font = GameFonts.Serif, fontSize = 36, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperRight };
            _small = new GUIStyle(GUI.skin.label) { font = GameFonts.Serif, fontSize = 15, wordWrap = false };
        }
    }
}
