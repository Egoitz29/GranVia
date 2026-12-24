#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using GranVia.Crowd;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Solo en el editor. Graba planos para vídeos desde un guion de <see cref="DevCapture"/>: guarda cada fotograma en
    /// Temp/GranViaCapture/NOMBRE/00000.jpg a ritmo fijo (Time.captureFramerate: fluido aunque el editor vaya lento) y mueve la cámara
    /// libre, la mirada del jugador y la hora del día poco a poco. No hace falta ffmpeg; el montaje se hace aparte.
    /// </summary>
    [AddComponentMenu("")]
    public sealed class DevFilm : MonoBehaviour
    {
        private string _folder;
        private bool _hud;
        private Coroutine _recording;
        private Coroutine _move;

        public int Frames { get; private set; }

        /// <summary>Lo que dura un fotograma del vídeo: con el juego a cámara lenta, la cámara y la luz siguen a su ritmo.</summary>
        private static float StepTime => Time.captureFramerate > 0 ? Time.captureDeltaTime : Time.deltaTime;

        public void Begin(string folder, int fps, bool hud)
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }

            Directory.CreateDirectory(folder);
            _folder = folder;
            _hud = hud;
            Frames = 0;
            Time.captureFramerate = fps;
            _recording = StartCoroutine(Record());
        }

        public void End()
        {
            if (_recording != null)
            {
                StopCoroutine(_recording);
                _recording = null;
            }

            Time.captureFramerate = 0;
        }

        private void OnDestroy() => End();

        private IEnumerator Record()
        {
            var endOfFrame = new WaitForEndOfFrame();
            while (true)
            {
                yield return endOfFrame;
                Texture2D frame = _hud
                    ? ScreenCapture.CaptureScreenshotAsTexture()
                    : DevCapture.RenderToTexture(Camera.main, Screen.width, Screen.height);
                File.WriteAllBytes(Path.Combine(_folder, $"{Frames:00000}.jpg"), frame.EncodeToJPG(94));
                Destroy(frame);
                Frames++;
            }
        }

        /// <summary>La cámara libre va de donde está a esa pose, arrancando y frenando suave (o a velocidad constante).</summary>
        public void Move(Vector3 position, float yaw, float pitch, float seconds, bool constant)
        {
            if (_move != null)
            {
                StopCoroutine(_move);
            }

            _move = StartCoroutine(MoveTo(position, Quaternion.Euler(pitch, yaw, 0f), seconds, constant));
        }

        private static IEnumerator MoveTo(Vector3 position, Quaternion rotation, float seconds, bool constant)
        {
            var player = FindAnyObjectByType<FirstPersonPlayer>();
            Transform view = Camera.main.transform;
            Vector3 from = view.position;
            Quaternion start = view.rotation;
            for (float t = 0f; t < 1f;)
            {
                yield return null;
                t = Mathf.Min(1f, t + StepTime / seconds);
                float s = constant ? t : Mathf.SmoothStep(0f, 1f, t);
                Vector3 euler = Quaternion.Slerp(start, rotation, s).eulerAngles;
                player.DebugCamera(Vector3.Lerp(from, position, s), euler.y, euler.x);
            }
        }

        /// <summary>El jugador gira la mirada esos grados en ese tiempo.</summary>
        public void Turn(float degrees, float seconds) => StartCoroutine(TurnBy(degrees, seconds));

        private static IEnumerator TurnBy(float degrees, float seconds)
        {
            var player = FindAnyObjectByType<FirstPersonPlayer>();
            float done = 0f;
            for (float t = 0f; t < 1f;)
            {
                yield return null;
                t = Mathf.Min(1f, t + StepTime / seconds);
                float next = degrees * Mathf.SmoothStep(0f, 1f, t);
                player.Turn(next - done);
                done = next;
            }
        }

        /// <summary>La hora de la calle pasa de una a otra (0 = día, 1 = noche cerrada).</summary>
        public void Darken(float from, float to, float seconds) => StartCoroutine(DarkenTo(from, to, seconds));

        private static IEnumerator DarkenTo(float from, float to, float seconds)
        {
            for (float t = 0f; t < 1f;)
            {
                CityAtmosphere.Instance.DebugDarkness(Mathf.Lerp(from, to, t));
                yield return null;
                t = Mathf.Min(1f, t + StepTime / seconds);
            }

            CityAtmosphere.Instance.DebugDarkness(to);
        }

        /// <summary>
        /// La cabeza cortada de un muerto (antes, «cortar» por el cuello) entra rodando por un lado, se frena derecha ante la cámara,
        /// a <paramref name="distance"/> m, y le cae el sombrero encima. Es una copia movida a mano, no la física del juego.
        /// </summary>
        public string RollHead(float distance, float travel, float seconds, float faceTurn, float drop)
        {
            foreach (CrowdRagdoll body in FindObjectsByType<CrowdRagdoll>(FindObjectsSortMode.None))
            {
                var skin = body.GetComponentInChildren<SkinnedMeshRenderer>();
                if (!body.isActiveAndEnabled || !body.Plan.Has(CutJoint.Neck) || skin == null)
                {
                    continue;
                }

                Transform bone = System.Array.Find(skin.bones, b => b != null && b.name.ToLowerInvariant().EndsWith("head"));
                if (bone == null)
                {
                    return "sin hueso de cabeza: " + string.Join(" ", System.Array.ConvertAll(skin.bones, b => b != null ? b.name : "-"));
                }

                // Los vértices en la pose de reposo: la cabeza sale derecha y mirando al frente del modelo.
                Mesh mesh = Instantiate(skin.sharedMesh);
                BoneWeight[] weights = mesh.boneWeights;
                Vector3[] vertices = mesh.vertices;
                bool IsHead(int vertex)
                {
                    Transform main = skin.bones[weights[vertex].boneIndex0];
                    return main != null && main.IsChildOf(bone);
                }

                var bounds = new Bounds();
                bool any = false;
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    int[] all = mesh.GetTriangles(sub);
                    var kept = new List<int>();
                    for (int i = 0; i < all.Length; i += 3)
                    {
                        if (IsHead(all[i]) && IsHead(all[i + 1]) && IsHead(all[i + 2]))
                        {
                            for (int k = 0; k < 3; k++)
                            {
                                kept.Add(all[i + k]);
                                if (!any)
                                {
                                    bounds = new Bounds(vertices[all[i + k]], Vector3.zero);
                                    any = true;
                                }

                                bounds.Encapsulate(vertices[all[i + k]]);
                            }
                        }
                    }

                    mesh.SetTriangles(kept, sub);
                }

                if (!any)
                {
                    return "ningún triángulo de cabeza";
                }

                float scale = skin.transform.lossyScale.y;
                Vector3 up = skin.transform.InverseTransformDirection(body.transform.up);
                Vector3 front = skin.transform.InverseTransformDirection(body.transform.forward);
                for (int i = 0; i < vertices.Length; i++)
                {
                    vertices[i] = Quaternion.Inverse(Quaternion.LookRotation(front, up)) * (vertices[i] - bounds.center) * scale;
                }

                mesh.vertices = vertices;
                mesh.boneWeights = null;
                mesh.bindposes = System.Array.Empty<Matrix4x4>();
                var size = new Bounds();
                bool first = true;
                foreach (int vertex in mesh.triangles)
                {
                    if (first)
                    {
                        size = new Bounds(vertices[vertex], Vector3.zero);
                        first = false;
                    }

                    size.Encapsulate(vertices[vertex]); // Solo la cabeza: el resto del cuerpo sigue en la malla, sin dibujarse.
                }

                mesh.bounds = size;
                mesh.RecalculateNormals();
                var block = new MaterialPropertyBlock();
                skin.GetPropertyBlock(block);
                var head = new GameObject("Cabeza (vídeo)");
                head.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = head.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = skin.sharedMaterials;
                Vector4 grey = block.GetVector("_Grey");
                block.SetVector("_Grey", new Vector4(grey.x * 0.25f, grey.y, grey.z, grey.w)); // Conserva casi todo su color: que se le vea.
                renderer.SetPropertyBlock(block);

                GameObject hat = null;
                foreach (MeshRenderer part in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    // El primer sombrero que haya a mano: el bombín, si lo hay.
                    var filter = part.GetComponent<MeshFilter>();
                    if (filter != null && filter.sharedMesh != null && part.GetComponentInParent<CrowdRagdoll>() != null && part.GetComponent<Rigidbody>() != null
                        && (hat == null || filter.sharedMesh.name.IndexOf("bomb", System.StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        Destroy(hat);
                        hat = new GameObject("Sombrero (vídeo) " + filter.sharedMesh.name);
                        hat.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                        var copy = hat.AddComponent<MeshRenderer>();
                        copy.sharedMaterials = part.sharedMaterials;
                        hat.transform.localScale = part.transform.lossyScale;
                        hat.SetActive(false);
                    }
                }

                Mesh bowler = System.Array.Find(Resources.FindObjectsOfTypeAll<Mesh>(), m => m.name.IndexOf("bomb", System.StringComparison.OrdinalIgnoreCase) >= 0 && m.name.StartsWith("Sombrero"));
                if (hat != null && bowler != null)
                {
                    hat.GetComponent<MeshFilter>().sharedMesh = bowler;
                }

                StartCoroutine(Roll(head.transform, hat != null ? hat.transform : null, mesh.bounds, distance, travel, seconds, faceTurn, drop));
                return $"cabeza de {body.name}, gris {grey}, corte {block.GetVector("_Cut")}, {mesh.bounds.size}, sombrero {(hat != null ? hat.GetComponent<MeshFilter>().sharedMesh.name + " " + hat.GetComponent<MeshFilter>().sharedMesh.bounds : "ninguno")}";
            }

            return "nadie con el cuello cortado";
        }

        private static IEnumerator Roll(Transform head, Transform hat, Bounds bounds, float distance, float travel, float seconds, float faceTurn, float drop)
        {
            Transform view = Camera.main.transform;
            Vector3 forward = Vector3.ProjectOnPlane(view.forward, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            Vector3 stop = view.position + forward * distance;
            float ground = Physics.Raycast(stop + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 10f, ~(1 << CrowdRagdoll.BodyLayer)) ? hit.point.y : 0f;
            float radius = 0.5f * bounds.size.y;
            Quaternion face = Quaternion.LookRotation(-forward, Vector3.up) * Quaternion.Euler(0f, faceTurn, 0f);
            float hatFall = 0f;
            Light lamp = new GameObject("Foco (vídeo)").AddComponent<Light>();
            lamp.type = LightType.Spot;
            lamp.spotAngle = 62f;
            lamp.innerSpotAngle = 22f;
            lamp.range = 9f;
            lamp.intensity = 38f;
            lamp.color = new Color(1f, 0.86f, 0.62f);
            lamp.shadows = LightShadows.Soft;
            lamp.transform.position = new Vector3(stop.x, ground + 2.6f, stop.z) - forward * 1.5f - right * 1.2f;
            lamp.transform.LookAt(new Vector3(stop.x, ground + 0.2f, stop.z));

            // Una mancha de sombra bajo la cabeza: el suelo no recibe la del foco y parecía flotar.
            var spot = new Texture2D(64, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 64; y++)
            {
                for (int x = 0; x < 64; x++)
                {
                    float far = new Vector2(x - 31.5f, y - 31.5f).magnitude / 31.5f;
                    spot.SetPixel(x, y, new Color(0.03f, 0.01f, 0.06f, 0.85f * Mathf.SmoothStep(1f, 0f, far)));
                }
            }

            spot.Apply();
            Transform shade = new GameObject("Sombra (vídeo)").transform;
            var sprite = shade.gameObject.AddComponent<SpriteRenderer>();
            sprite.sprite = Sprite.Create(spot, new Rect(0f, 0f, 64f, 64f), new Vector2(0.5f, 0.5f), 64f);
            shade.localScale = new Vector3(radius * 2.6f, radius * 1.7f, 1f);
            for (float time = 0f; ; time += Time.deltaTime)
            {
                float t = Mathf.Clamp01(time / seconds);
                float left = travel * Mathf.Pow(1f - t, 1.9f);
                float after = Mathf.Max(0f, time - seconds * 0.93f);
                float rock = after > 0f ? 0.075f * Mathf.Exp(-2.6f * after) * Mathf.Sin(after * 7f) : 0f; // Se pasa un poco y se balancea.
                float offset = left - rock;
                float angle = offset / radius * Mathf.Rad2Deg;
                float hop = 0.05f * Mathf.Abs(Mathf.Sin(offset / radius * 1.5f)) * Mathf.Clamp01(left);
                head.SetPositionAndRotation(new Vector3(stop.x, ground + radius + hop, stop.z) - right * offset,
                    Quaternion.AngleAxis(angle, forward) * face);
                shade.SetPositionAndRotation(new Vector3(head.position.x, ground + 0.012f, head.position.z) + right * 0.03f, Quaternion.LookRotation(Vector3.down, forward));
                if (hat != null && time > seconds + drop)
                {
                    hat.gameObject.SetActive(true);
                    hatFall += Time.deltaTime;
                    float height = Mathf.Max(0f, 1.6f - 4.9f * hatFall * hatFall);
                    float landed = Mathf.Max(0f, hatFall - 0.571f);
                    float bounce = landed > 0f ? 0.05f * Mathf.Exp(-9f * landed) * Mathf.Abs(Mathf.Sin(landed * 16f)) : 0f;
                    float tilt = -9f + (landed > 0f ? 10f * Mathf.Exp(-6f * landed) * Mathf.Sin(landed * 18f) : 14f * height);
                    hat.SetPositionAndRotation(head.position + head.up * (radius * 0.8f) + Vector3.up * (height + bounce),
                        Quaternion.AngleAxis(tilt, forward) * face);
                }

                yield return null;
            }
        }
    }
}
#endif
