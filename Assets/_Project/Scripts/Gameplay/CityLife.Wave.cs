using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La ola de sombras que abre camino a la oleada de cuervos (ver CityLife.Charge.cs). Al pulsar X sale de los pies y
    /// corre por el suelo hasta donde van a llegar, con la misma anchura que el frente que mata:
    ///  - una lengua corta de tinta con el filo violeta, con vetas que corren hacia delante;
    ///  - la cresta, un lomo que levanta la lengua al pasar, con humo y gotas;
    ///  - unas sombras de cuervo que vuelan por el suelo con la cresta.
    /// Avanza a latidos: con cada uno pega un empujón, se hincha, le brilla el filo y suelta un aro.
    /// Es una pasada rápida: se seca justo detrás de la cresta y no deja nada en el suelo. No toca a nadie: solo avisa.
    /// Todo es una malla que se recalcula mientras dura, con el shader pintado de <see cref="InkFx"/>.
    /// </summary>
    public sealed partial class CityLife
    {
        /// <summary>Lo deprisa (m/s) que corre la ola y lo menos y lo más que tarda (s): acaba antes de que lleguen los cuervos.</summary>
        private const float WaveSpeed = 28.5f;

        private const float WaveTimeMin = 0.8f;
        private const float WaveTimeMax = 1.73f;

        /// <summary>Avanza a latidos: cada cuántos segundos da uno y cuánto acelera en él (menos de 1: nunca va hacia atrás).</summary>
        private const float WaveBeat = 0.24f;

        private const float WaveSurge = 0.75f;

        /// <summary>Metros de tinta que lleva detrás de la cresta.</summary>
        private const float WaveLength = 9f;

        private const float WaveStep = 0.5f;
        private const int WaveColumns = 15;

        /// <summary>Alto (m) y largo (m) del lomo de la cresta.</summary>
        private const float WaveCrest = 0.5f;

        private const float WaveCrestLength = 1.5f;

        /// <summary>Metros de calle por vuelta de la textura y lo deprisa (m/s) que corren las vetas.</summary>
        private const float WaveTile = 9f;

        private const float WaveFlow = 7f;
        private const int WaveCrows = 11;

        private static readonly int EdgeGlowId = Shader.PropertyToID("_EdgeGlow");
        private static readonly int EdgeWidthId = Shader.PropertyToID("_EdgeWidth");

        private GameObject _wave;
        private Mesh _laneMesh;
        private Mesh _crowMesh;
        private Material _laneMaterial;
        private Material _crowMaterial;
        private Texture2D _laneShape;
        private Texture2D _crowShape;
        private AudioClip _whoosh;
        private AudioSource _waveSource;
        private int _laneRows;
        private Vector3[] _laneFlat = System.Array.Empty<Vector3>(); // La lengua sin lomo.
        private Vector3[] _laneVertices = System.Array.Empty<Vector3>();
        private Color[] _laneColors = System.Array.Empty<Color>();
        private readonly Vector3[] _crowVertices = new Vector3[WaveCrows * 4];
        private readonly Color[] _crowColors = new Color[WaveCrows * 4];
        private readonly Vector3[] _crowSlots = new Vector3[WaveCrows]; // Lado (-1..1), metros por detrás de la cresta y tamaño.
        private float _waveSmoke;
        private AudioClip _beat;
        private int _waveBeats; // Latidos que da en todo el camino.
        private int _waveBeaten; // Los que ya ha dado.

        private void StartWave()
        {
            if (InkFx.Shader == null)
            {
                return;
            }

            if (_wave == null)
            {
                CreateWave();
            }

            BuildLane();
            for (int i = 0; i < WaveCrows; i++)
            {
                _crowSlots[i] = new Vector3(Mathf.Lerp(-0.85f, 0.85f, (i * 0.618034f + 0.3f) % 1f), Random.Range(-3f, 4f), Random.Range(1.3f, 2.1f));
            }

            _waveSmoke = 0f;
            _waveBeats = Mathf.Max(3, Mathf.RoundToInt(WaveTime / WaveBeat));
            _waveBeaten = 0;
            _wave.SetActive(true);
            UpdateWave();
            _waveSource.transform.position = _chargeOrigin;
            _waveSource.Play();

            // Rompe a los pies.
            Vector3 feet = ChargePoint(1.2f, 0f, 0.1f);
            InkFx.Instance.Splash(feet, Vector3.up * 0.7f + _chargeForward, 18, new Vector2(2.5f, 6f), new Vector2(0.06f, 0.14f), InkFx.Ink, 0.7f);
            InkFx.Instance.Enso(ChargePoint(0f, 0f, 0f), 0.4f, 1.6f, 0.2f, InkFx.ShadowViolet, 0.15f, 0.05f, 0.3f);
            if (Arsenal.Instance != null && Arsenal.Instance.Player != null)
            {
                Arsenal.Instance.Player.AddShake(0.12f);
                Rumble.Pulse(0.45f, 0.2f, 0.5f);
            }
        }

        private void CreateWave()
        {
            _wave = new GameObject("Ola de sombras");
            _wave.transform.SetParent(transform, false);
            _laneShape = LaneShape();
            _crowShape = CrowShape();
            _laneMesh = new Mesh { name = "Ola de sombras" };
            _crowMesh = new Mesh { name = "Sombras de cuervo" };
            _laneMesh.MarkDynamic();
            _crowMesh.MarkDynamic();

            // Debajo del charco de la Sombra y de los anillos (2460 y 2470); las sombras de cuervo, encima de la lengua.
            _laneMaterial = InkFx.FloorDecal("Ola de sombras", _laneShape, InkFx.ShadowViolet, 1f, 1.5f, InkFx.Hex(0x241B33));
            _laneMaterial.SetFloat("_EdgeWidth", 0.07f);
            _laneMaterial.SetFloat("_Opacity", 0.95f);
            _laneMaterial.renderQueue = 2455;
            _crowMaterial = InkFx.FloorDecal("Sombras de cuervo", _crowShape, InkFx.ShadowViolet, 1f, 1.8f);
            _crowMaterial.SetFloat("_EdgeWidth", 0.16f);
            _crowMaterial.renderQueue = 2457;
            AddWavePart("Camino", _laneMesh, _laneMaterial);
            AddWavePart("Cuervos", _crowMesh, _crowMaterial);

            var uvs = new Vector2[WaveCrows * 4];
            var triangles = new int[WaveCrows * 6];
            for (int i = 0; i < WaveCrows; i++)
            {
                int v = i * 4, t = i * 6;
                uvs[v] = new Vector2(0f, 0f);
                uvs[v + 1] = new Vector2(1f, 0f);
                uvs[v + 2] = new Vector2(1f, 1f);
                uvs[v + 3] = new Vector2(0f, 1f);
                triangles[t] = v;
                triangles[t + 1] = v + 2;
                triangles[t + 2] = v + 1;
                triangles[t + 3] = v;
                triangles[t + 4] = v + 3;
                triangles[t + 5] = v + 2;
            }

            _crowMesh.vertices = _crowVertices;
            _crowMesh.uv = uvs;
            _crowMesh.triangles = triangles;

            var host = new GameObject("Rugido");
            host.transform.SetParent(transform, false);
            _waveSource = host.AddComponent<AudioSource>();
            _waveSource.playOnAwake = false;
            _waveSource.spatialBlend = 0.7f;
            _waveSource.rolloffMode = AudioRolloffMode.Linear;
            _waveSource.minDistance = 10f;
            _waveSource.maxDistance = 90f;
            _waveSource.clip = _whoosh = WhooshClip();
            _beat = BeatClip();
        }

        private void AddWavePart(string name, Mesh mesh, Material material)
        {
            var part = new GameObject(name);
            part.transform.SetParent(_wave.transform, false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var meshRenderer = part.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = material;
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
        }

        /// <summary>La lengua entera, pegada al suelo y con la anchura del frente. Una vez por oleada: el camino ya no cambia.</summary>
        private void BuildLane()
        {
            _laneRows = Mathf.CeilToInt(_chargeReach / WaveStep) + 1;
            int count = _laneRows * WaveColumns;
            _laneFlat = new Vector3[count];
            _laneVertices = new Vector3[count];
            _laneColors = new Color[count];
            var uvs = new Vector2[count];
            for (int row = 0; row < _laneRows; row++)
            {
                float along = LaneAlong(row);
                float half = ChargeWidth * ChargeSpread(along);
                for (int column = 0; column < WaveColumns; column++)
                {
                    float side = column / (WaveColumns - 1f) * 2f - 1f;
                    int i = row * WaveColumns + column;
                    _laneFlat[i] = ChargePoint(along, side * half, 0f);
                    uvs[i] = new Vector2(along / WaveTile, 0.5f + 0.5f * side);
                }
            }

            // En los bordillos manda lo alto: si no, la malla corta en diagonal por dentro de la acera.
            for (int row = 0; row < _laneRows; row++)
            {
                for (int column = 0; column < WaveColumns; column++)
                {
                    float height = float.MinValue;
                    for (int r = Mathf.Max(0, row - 1); r <= Mathf.Min(_laneRows - 1, row + 1); r++)
                    {
                        for (int c = Mathf.Max(0, column - 1); c <= Mathf.Min(WaveColumns - 1, column + 1); c++)
                        {
                            height = Mathf.Max(height, _laneFlat[r * WaveColumns + c].y);
                        }
                    }

                    int i = row * WaveColumns + column;
                    _laneVertices[i] = new Vector3(_laneFlat[i].x, height + 0.04f, _laneFlat[i].z);
                }
            }

            System.Array.Copy(_laneVertices, _laneFlat, count);
            var triangles = new int[(_laneRows - 1) * (WaveColumns - 1) * 6];
            int t = 0;
            for (int row = 0; row < _laneRows - 1; row++)
            {
                for (int column = 0; column < WaveColumns - 1; column++)
                {
                    int i = row * WaveColumns + column;
                    triangles[t++] = i;
                    triangles[t++] = i + WaveColumns;
                    triangles[t++] = i + 1;
                    triangles[t++] = i + 1;
                    triangles[t++] = i + WaveColumns;
                    triangles[t++] = i + WaveColumns + 1;
                }
            }

            _laneMesh.Clear();
            _laneMesh.vertices = _laneVertices;
            _laneMesh.uv = uvs;
            _laneMesh.triangles = triangles;
        }

        private float LaneAlong(int row) => Mathf.Min(row * WaveStep, _chargeReach);

        /// <summary>Lo que tarda la cresta en llegar al final (s); nunca más que los cuervos en venir.</summary>
        private float WaveTime => Mathf.Min(Mathf.Clamp(_chargeReach / WaveSpeed, WaveTimeMin, WaveTimeMax), _chargeGather);

        /// <summary>Por dónde va la cresta de la ola (m), a empujones con cada latido; al pasarse del final, sigue: así se va apagando.</summary>
        private float WaveHead()
        {
            float t = _chargeTime / WaveTime;
            float turn = 2f * Mathf.PI * _waveBeats;
            t += WaveSurge * Mathf.Sin(turn * t) / turn;
            return _chargeReach * (0.35f * t + 0.65f * t * t); // Arranca y coge carrera.
        }

        /// <summary>0..1: la fuerza del latido ahora mismo (1 cuando más corre).</summary>
        private float WavePulse()
        {
            float wave = 0.5f + 0.5f * Mathf.Cos(2f * Mathf.PI * _waveBeats * _chargeTime / WaveTime);
            return wave * wave;
        }

        /// <summary>En cada latido: un golpe sordo, un aro que se abre bajo la cresta y se borra enseguida, y gotas.</summary>
        private void Beat(float head)
        {
            int beat = Mathf.FloorToInt(_waveBeats * _chargeTime / WaveTime);
            if (beat <= _waveBeaten || beat >= _waveBeats)
            {
                return;
            }

            _waveBeaten = beat;
            float radius = ChargeWidth * ChargeSpread(head);
            InkFx.Instance.Enso(ChargePoint(head - 1f, 0f, 0f), radius * 0.4f, radius * 1.1f, 0.3f, InkFx.ShadowViolet, 0.16f, 0f, 0.2f);
            for (int i = -1; i <= 1; i++)
            {
                InkFx.Instance.Splash(ChargePoint(head, i * 0.6f * radius, 0.3f), Vector3.up * 1.5f + _chargeForward, 4, new Vector2(3f, 6f), new Vector2(0.06f, 0.13f), InkFx.Ink, 0.7f);
            }

            _waveSource.PlayOneShot(_beat, 0.9f);
        }

        private void UpdateWave()
        {
            if (_wave == null || !_wave.activeSelf)
            {
                return;
            }

            float head = WaveHead();
            if (head > _chargeReach + WaveLength)
            {
                HideWave();
                return;
            }

            float time = _chargeTime;
            float pulse = WavePulse();
            int first = _laneRows, last = -1; // Las filas con tinta: solo se dibujan esas.
            for (int row = 0; row < _laneRows; row++)
            {
                float along = LaneAlong(row);
                for (int column = 0; column < WaveColumns; column++)
                {
                    float side = column / (WaveColumns - 1f) * 2f - 1f;

                    // El borde de delante va en arco, como el frente de los cuervos, y a lenguetazos.
                    float local = head - 2.2f * side * side + 0.9f * Mathf.Sin(column * 2.4f + time * 5f) - along;
                    float wet = Mathf.Clamp01(local / 2f) * Mathf.Clamp01((WaveLength - local) / (0.8f * WaveLength)) * Mathf.Clamp01((along - 0.4f) / 1.6f);
                    wet *= Mathf.Clamp01((_chargeReach - along - 0.8f - 0.8f * Mathf.Sin(column * 2.9f)) / 2.5f + side * side * -0.4f + 0.4f); // Acaba en lenguas, no a escuadra.
                    float swell = Bump(local - WaveCrestLength);
                    if (wet > 0f)
                    {
                        first = Mathf.Min(first, row);
                        last = row;
                    }

                    int i = row * WaveColumns + column;
                    Vector3 point = _laneFlat[i];
                    point.y += WaveCrest * (0.5f + 1.1f * pulse) * swell * (1f - side * side) * Mathf.Clamp01(along / 3f);
                    _laneVertices[i] = point;
                    _laneColors[i] = new Color(1f, 1f, 1f, wet);
                }
            }

            _laneMesh.vertices = _laneVertices;
            _laneMesh.colors = _laneColors;
            first = Mathf.Max(0, first - 1);
            last = Mathf.Min(_laneRows - 1, last + 1);
            int perRow = (WaveColumns - 1) * 6;
            _laneMesh.SetSubMesh(0, new SubMeshDescriptor(first * perRow, Mathf.Max(0, last - first) * perRow));
            _laneMesh.RecalculateBounds();
            _laneMaterial.SetFloat(EdgeGlowId, 1.2f + 2.3f * pulse);
            _laneMaterial.SetFloat(EdgeWidthId, 0.05f + 0.13f * pulse);
            _laneMaterial.mainTextureOffset = new Vector2(-(time * WaveFlow / WaveTile) % 1f, 0f);

            MoveShadowCrows(head, 1f + 0.35f * pulse);
            if (head < _chargeReach)
            {
                _waveSource.transform.position = ChargePoint(head, 0f, 0.5f);
                Spray(head);
                Beat(head);
            }
        }

        private static float Bump(float distance)
        {
            float x = distance / WaveCrestLength;
            return Mathf.Exp(-x * x);
        }

        private void MoveShadowCrows(float head, float scale)
        {
            Vector3 right = Vector3.Cross(Vector3.up, _chargeForward);
            for (int i = 0; i < WaveCrows; i++)
            {
                Vector3 slot = _crowSlots[i];
                float along = head - slot.y;
                float strength = Mathf.Clamp01((along - 0.5f) / 2f) * Mathf.Clamp01((_chargeReach - along) / 2.5f);
                float side = slot.x * ChargeWidth * ChargeSpread(along) + 0.3f * Mathf.Sin(_chargeTime * 4f + i * 2.1f);
                Vector3 center = ChargePoint(Mathf.Clamp(along, 0f, _chargeReach), side, 0.09f);

                // Aletea: la sombra se estrecha y se abre.
                Vector3 wing = right * (0.5f * scale * slot.z * (0.78f + 0.22f * Mathf.Sin(_chargeTime * 17f + i * 1.7f)));
                Vector3 length = _chargeForward * (0.5f * scale * slot.z);
                if (strength <= 0f)
                {
                    wing = length = Vector3.zero; // Sin tinta no se dibuja.
                }

                int v = i * 4;
                _crowVertices[v] = center - wing - length;
                _crowVertices[v + 1] = center + wing - length;
                _crowVertices[v + 2] = center + wing + length;
                _crowVertices[v + 3] = center - wing + length;
                var color = new Color(1f, 1f, 1f, strength);
                _crowColors[v] = _crowColors[v + 1] = _crowColors[v + 2] = _crowColors[v + 3] = color;
            }

            _crowMesh.vertices = _crowVertices;
            _crowMesh.colors = _crowColors;
            _crowMesh.RecalculateBounds();
        }

        /// <summary>Humo y gotas en la cresta: según lo que avanza, no según los frames.</summary>
        private void Spray(float head)
        {
            const float every = 0.7f; // Una bocanada cada tantos metros.
            int budget = 6; // Tras un tirón no salen todas de golpe.
            while (_waveSmoke < head && budget-- > 0)
            {
                _waveSmoke = Mathf.Max(_waveSmoke + every, head - 6f * every);
                float side = Random.Range(-0.9f, 0.9f);
                float along = _waveSmoke - 1f - 2.2f * side * side;
                if (along < 2.5f)
                {
                    continue; // Pegado a la cámara taparía la vista.
                }

                Vector3 point = ChargePoint(along, side * ChargeWidth * ChargeSpread(along), 0.45f);
                InkFx.Instance.Smoke(point, 1, 0.2f, new Vector2(0.6f, 1.1f), new Vector2(0.35f, 0.7f), _chargeForward * 4f + Vector3.up * 0.8f, InkFx.Hex(0x9E7DF0));
                InkFx.Instance.Splash(point, Vector3.up + _chargeForward, 2, new Vector2(2f, 4.5f), new Vector2(0.05f, 0.11f), InkFx.Ink, 0.6f);
            }
        }

        private void HideWave()
        {
            if (_wave != null)
            {
                _wave.SetActive(false);
            }
        }

        private void DestroyWave()
        {
            Destroy(_laneMesh);
            Destroy(_crowMesh);
            Destroy(_laneMaterial);
            Destroy(_crowMaterial);
            Destroy(_laneShape);
            Destroy(_crowShape);
            Destroy(_whoosh);
            Destroy(_beat);
        }

        // ------------------------------------------------------------ Formas y sonido

        /// <summary>La lengua: a lo largo (u) se repite; de través, vetas de distinto largo que se rompen al secarse.</summary>
        private static Texture2D LaneShape()
        {
            const int width = 1024;
            const int height = 512;
            const float tau = Mathf.PI * 2f;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, true, true)
            {
                name = "Ola de sombras",
                wrapModeU = TextureWrapMode.Repeat,
                wrapModeV = TextureWrapMode.Clamp,
                anisoLevel = 8, // Se ve casi de canto.
            };
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                float v = (y + 0.5f) / height * 2f - 1f;
                for (int x = 0; x < width; x++)
                {
                    float u = tau * (x + 0.5f) / width;
                    float half = 0.9f + 0.05f * Mathf.Sin(u * 2f + 0.6f) + 0.03f * Mathf.Sin(u * 5f + 2f);
                    float across = Mathf.Clamp01((half - Mathf.Abs(v)) / half * 5f);
                    float bent = v + 0.03f * Mathf.Sin(u + v * 3f);
                    float streaks = 0.5f + 0.27f * Mathf.Sin(bent * 15f + 1.2f * Mathf.Sin(u + bent * 4f)) + 0.23f * Mathf.Sin(bent * 31f + 1.9f * Mathf.Sin(u * 2f + bent * 7f));
                    float broken = 0.5f + 0.5f * Mathf.Sin(u * 2f + bent * 11f + Mathf.Sin(bent * 23f) * 2f);
                    float density = across * Mathf.Clamp01(0.3f + 0.45f * streaks + 0.4f * broken);
                    byte value = (byte)(255f * Mathf.Min(density, 0.9f)); // Sin llegar a 1: con el alfa a 0 no queda nada.
                    pixels[y * width + x] = new Color32(value, value, 255, value);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        /// <summary>Un cuervo visto desde arriba con las alas abiertas, volando hacia +v.</summary>
        private static Texture2D CrowShape()
        {
            const int size = 256;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true, true) { name = "Sombra de cuervo", wrapMode = TextureWrapMode.Clamp, anisoLevel = 4 };
            var pixels = new Color32[size * size];
            for (int py = 0; py < size; py++)
            {
                for (int px = 0; px < size; px++)
                {
                    float x = Mathf.Abs((px + 0.5f) / size * 2f - 1f);
                    float y = (py + 0.5f) / size * 2f - 1f;

                    // Cuerpo y pico, alas echadas atrás con las plumas de la punta sueltas, y cola en abanico.
                    float body = 1f - Mathf.Sqrt(x * x / 0.0225f + (y - 0.08f) * (y - 0.08f) / 0.2f);
                    float beak = y > 0.4f && y < 0.78f ? 1f - x / (0.11f * (0.78f - y) / 0.38f) : 0f;
                    float chord = Mathf.Lerp(0.27f, 0.1f, x) * (x > 0.55f ? 0.8f + 0.35f * Mathf.Sin(x * 48f) : 1f);
                    float middle = 0.2f + 0.16f * Mathf.Sin(x * 3.2f) - 0.5f * x * x;
                    float wing = x < 0.94f ? (1f - Mathf.Abs(y - middle) / chord) * Mathf.Clamp01((0.94f - x) * 8f) : 0f;
                    float tail = y < -0.2f && y > -0.72f ? (1f - x / Mathf.Lerp(0.08f, 0.24f, (-0.2f - y) / 0.52f)) * Mathf.Clamp01((y + 0.72f) * 9f) : 0f;
                    byte value = (byte)(255f * Mathf.Clamp(Mathf.Max(Mathf.Max(body, beak), Mathf.Max(wing, tail)), 0f, 0.9f));
                    pixels[py * size + px] = new Color32(value, value, 255, value);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        /// <summary>El latido: un golpe grave y corto.</summary>
        private static AudioClip BeatClip()
        {
            const int rate = 22050;
            var samples = new float[rate / 4];
            float phase = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                float time = i / (float)rate;
                phase += Mathf.Lerp(120f, 48f, Mathf.Clamp01(time / 0.09f)) / rate;
                samples[i] = 0.8f * Mathf.Sin(2f * Mathf.PI * phase) * Mathf.Clamp01(time / 0.004f) * Mathf.Exp(-time * 16f);
            }

            AudioClip clip = AudioClip.Create("Latido", samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        /// <summary>La ola al romper y alejarse: ruido grave que crece y se apaga, con un golpe hondo al salir.</summary>
        private static AudioClip WhooshClip()
        {
            const int rate = 22050;
            const float seconds = 1.8f;
            var samples = new float[Mathf.CeilToInt(rate * seconds)];
            var random = new System.Random(23);
            float low = 0f, lower = 0f, phase = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                float time = i / (float)rate;
                float k = time / seconds;
                float cut = Mathf.Lerp(0.04f, 0.2f, Mathf.Sin(Mathf.PI * Mathf.Sqrt(k)));
                low += ((float)random.NextDouble() * 2f - 1f - low) * cut;
                lower += (low - lower) * 0.3f;
                phase += Mathf.Lerp(85f, 38f, Mathf.Clamp01(time / 0.4f)) / rate;
                float thump = Mathf.Sin(2f * Mathf.PI * phase) * Mathf.Exp(-time * 6f) * Mathf.Clamp01(time / 0.01f);
                float swell = Mathf.Clamp01(time / 0.25f) * Mathf.Pow(1f - k, 1.4f);
                samples[i] = Mathf.Clamp(lower * swell * 3.2f + thump * 0.6f, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create("Ola de sombras", samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
