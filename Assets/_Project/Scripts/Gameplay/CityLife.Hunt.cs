using System.Collections.Generic;
using GranVia.Crowd;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using Random = UnityEngine.Random;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La bandada de la Muerte (la mejora «Bandada de la Muerte» del árbol; en el <see cref="Laboratorio"/>, también con su
    /// casilla): las tres primeras bandadas se vuelven
    /// cuervos de tinta que hacen corro sobre el jugador y, cada <see cref="HuntInterval"/> segundos, uno caza a un peatón de
    /// cualquier punto de la calle, empezando por los que están más solos; una de cada <see cref="NearEvery"/> cazas es delante de
    /// la cámara, si hay alguien, para que se las vea trabajar. Para que se entienda qué pasa:
    ///  1. aviso: un aro de tinta violeta a los pies de la presa y un graznido que suena desde el cuervo;
    ///  2. picado: el cuervo baja en curva con las alas recogidas;
    ///  3. caza: la presa sale despedida con una salpicadura de tinta y el cuervo vuelve al corro;
    ///  4. HUD: una ficha con el contador de la bandada que se ilumina con cada caza.
    /// </summary>
    public sealed partial class CityLife
    {
        /// <summary>Bandadas que se vuelven cuervos cazadores (las mismas que siguen a la Muerte con la ciudad medio muerta).</summary>
        private const int HuntFlocks = 3;

        private const float MarkDuration = 0.5f;
        private const float ReturnDuration = 1.7f;
        private const float HuntHeight = 13f;

        /// <summary>Hasta dónde (m) de la presa caen los de más.</summary>
        private const float ExtraPreyRadius = 2.5f;

        /// <summary>Una de cada tantas cazas busca delante del jugador; las demás, por toda la calle.</summary>
        private const int NearEvery = 3;

        /// <summary>Entre cuántos al azar se elige al más solo.</summary>
        private const int LonelySamples = 48;

        /// <summary>A partir de estos metros es una caza lejana: vuela por alto y más deprisa, y sin aro ni humo, que no se verían.</summary>
        private const float FarHunt = 60f;
        private const float FarSpeed = 70f;
        private const float FarMaxDuration = 6f;
        private const float FarRise = 14f;

        private static readonly List<Vector4> _nearPrey = new List<Vector4>();

        /// <summary>Espera (s) para volver a mirar cuando no hay a quién cazar.</summary>
        private const float RetryDelay = 0.25f;

        /// <summary>Encendida: en la partida, si se ha comprado la mejora; en el laboratorio, también desde el panel F1.</summary>
        public static bool HuntEnabled;

        public static float HuntInterval = 1.2f;
        public static float HuntRange = 25f;
        public static float HuntDiveSpeed = 25f;

        /// <summary>Segundos entre cazas que da la mejora del árbol (0 = sin comprar).</summary>
        private static float _upgradeInterval;

        /// <summary>Gente de más que cae junto a cada presa (la mejora de zona de la magia).</summary>
        private static int _extraPrey;

        /// <summary>Peatones cazados por la bandada (el contador del HUD; se guarda con la partida).</summary>
        public static int HuntKills { get; private set; }

        private enum HuntState
        {
            Flock,
            Mark,
            Dive,
            Return,
        }

        private struct Hunter
        {
            public HuntState State;
            public float Time;
            public float Duration;
            public Vector3 From;
            public Vector3 Point;
            public Entity Prey;
        }

        private readonly Hunter[] _hunters = new Hunter[HuntFlocks * BirdsPerFlock];
        private float _huntBlend;
        private readonly List<Entity> _hunted = new List<Entity>();
        private int _huntTurn;
        private float _nextHunt;
        private float _killPulse;
        private AudioSource _cawSource;
        private AudioClip _caw;

        /// <summary>0..1: cuánto se han vuelto cuervos cazadores (sube y baja en dos segundos al encender o apagar).</summary>
        private float HuntBlend => _huntBlend;

        /// <summary>
        /// Lo que manda el árbol de mejoras: <paramref name="interval"/> segundos entre cazas (0 = sin bandada). Se llama con
        /// cada compra: en el laboratorio solo cuenta si ha cambiado, para no pisar la casilla ni los ajustes del panel.
        /// </summary>
        public static void ApplyUpgrade(float interval, int extraPrey = 0)
        {
            _extraPrey = extraPrey;
            if (Laboratorio.Active && Mathf.Approximately(interval, _upgradeInterval))
            {
                return;
            }

            _upgradeInterval = interval;
            HuntEnabled = interval > 0f;
            if (HuntEnabled)
            {
                HuntInterval = interval;
            }
        }

        /// <summary>Al cargar una partida: los que ya había cazado la bandada.</summary>
        public static void RestoreHuntKills(int kills) => HuntKills = Mathf.Max(0, kills);

        private void UpdateHuntBlend()
        {
            _huntBlend = Mathf.MoveTowards(_huntBlend, HuntEnabled ? 1f : 0f, Time.deltaTime / 2f);
            _killPulse = Mathf.MoveTowards(_killPulse, 0f, Time.deltaTime * 1.6f);
        }

        private void CreateHunters()
        {
            HuntKills = 0;
            for (int i = 0; i < _hunters.Length; i++)
            {
                _hunters[i] = new Hunter { State = HuntState.Flock };
            }
        }

        /// <summary>Busca presa y la asigna al cuervo libre más cercano.</summary>
        private void StartHunts(Transform eye)
        {
            if (_charging || _huntBlend < 0.95f || Time.time < _nextHunt || Time.timeScale <= 0f)
            {
                return;
            }

            // Como el aura: con el árbol abierto o en una escena del final no caza (el panel del laboratorio sí deja, para probar).
            if (GameInput.Cinematic || (GameInput.MenuOpen && !Laboratorio.Active))
            {
                return;
            }

            _nextHunt = Time.time + Mathf.Min(HuntInterval, RetryDelay); // Sin presa, se vuelve a mirar pronto.
            if (!FindPrey(eye, out Entity prey, out float3 feet))
            {
                return;
            }

            if (Vector3.Distance(feet, eye.position) < 4f)
            {
                return; // Demasiado cerca: el picado pasaría por la cara de la cámara.
            }

            int best = -1;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < _hunters.Length; i++)
            {
                if (_hunters[i].State != HuntState.Flock)
                {
                    continue;
                }

                float distance = Vector3.SqrMagnitude(_birds[i].Body.position - (Vector3)feet);
                if (distance < bestDistance)
                {
                    best = i;
                    bestDistance = distance;
                }
            }

            if (best < 0)
            {
                return;
            }

            _huntTurn++;
            _nextHunt = Time.time + HuntInterval * Random.Range(0.75f, 1.25f);
            Hunter hunter = _hunters[best];
            hunter.State = HuntState.Mark;
            hunter.Time = 0f;
            hunter.Duration = MarkDuration;
            hunter.Prey = prey;
            hunter.Point = (Vector3)feet + Vector3.up * 1.1f;
            hunter.From = _birds[best].Body.position;
            _hunters[best] = hunter;

            if (Vector3.Distance(feet, eye.position) < FarHunt)
            {
                InkFx.Instance?.Enso((Vector3)feet + Vector3.up * 0.05f, 0.25f, 1.1f, 0.16f, InkFx.ShadowViolet, 0.3f, 0.7f, 0.5f);
            }

            Caw(hunter.From);
        }

        /// <summary>A por quién va el siguiente: cada <see cref="NearEvery"/>, alguien de delante; si no, uno de los más solos de toda la calle.</summary>
        private bool FindPrey(Transform eye, out Entity prey, out float3 feet)
        {
            _hunted.Clear();
            foreach (Hunter hunter in _hunters)
            {
                if (hunter.State == HuntState.Mark || hunter.State == HuntState.Dive)
                {
                    _hunted.Add(hunter.Prey);
                }
            }

            var seed = (uint)Random.Range(1, int.MaxValue);
            if (_huntTurn % NearEvery == 0)
            {
                Vector3 forward = Vector3.ProjectOnPlane(eye.forward, Vector3.up);
                forward = forward.sqrMagnitude > 1e-4f ? forward.normalized : Vector3.forward;
                Vector3 center = eye.position + forward * (HuntRange * 0.55f);
                if (CrowdCommands.TryFindRandomAgentInRadius(center, HuntRange * 0.5f, seed, out prey, out feet)
                    && !_hunted.Contains(prey) && Vector3.Distance(feet, eye.position) >= 4f)
                {
                    return true;
                }
            }

            return CrowdCommands.TryFindLonelyAgent(seed, LonelySamples, _hunted, out prey, out feet);
        }

        /// <summary>Lo que tarda un vuelo de <paramref name="distance"/> metros: los lejanos van más deprisa y con un tope.</summary>
        private static float FlightDuration(float distance) => distance < FarHunt
            ? Mathf.Clamp(distance / HuntDiveSpeed, 0.45f, FarHunt / HuntDiveSpeed)
            : Mathf.Min(FarHunt / HuntDiveSpeed + (distance - FarHunt) / FarSpeed, FarMaxDuration);

        /// <summary>0..1: lo lejana que es una caza; sube el vuelo para pasar por encima de la calle.</summary>
        private static float Farness(Vector3 from, Vector3 to) => Mathf.InverseLerp(FarHunt * 0.5f, FarHunt * 2f, Vector3.Distance(from, to));

        /// <summary>
        /// Dónde va el cuervo <paramref name="index"/> si está cazando (si no, devuelve <paramref name="flockPosition"/>).
        /// <paramref name="flap"/>: aleteo forzado (NaN = el de la bandada).
        /// </summary>
        private Vector3 HuntPosition(int index, Vector3 flockPosition, out float flap)
        {
            flap = float.NaN;
            if (index >= _hunters.Length)
            {
                return flockPosition;
            }

            Hunter hunter = _hunters[index];
            if (hunter.State == HuntState.Flock)
            {
                return flockPosition;
            }

            hunter.Time += Time.deltaTime;
            Vector3 position = flockPosition;
            switch (hunter.State)
            {
                case HuntState.Mark:
                {
                    // Se para en el aire, aleteando rápido, y sube un poco: el aviso.
                    float t = Mathf.Clamp01(hunter.Time / hunter.Duration);
                    position = Vector3.Lerp(hunter.From, hunter.From + Vector3.up * 1.5f, Mathf.SmoothStep(0f, 1f, t));
                    flap = Mathf.Sin(Time.time * 34f + index) * 1f;
                    if (t >= 1f)
                    {
                        hunter.State = HuntState.Dive;
                        hunter.Time = 0f;
                        hunter.From = position;
                        hunter.Duration = FlightDuration(Vector3.Distance(position, hunter.Point));
                    }

                    break;
                }

                case HuntState.Dive:
                {
                    if (CrowdCommands.TryGetLivingAgentPosition(hunter.Prey, out float3 feet))
                    {
                        hunter.Point = (Vector3)feet + Vector3.up * 1.1f; // La sigue si corre.
                    }

                    float t = Mathf.Clamp01(hunter.Time / hunter.Duration);
                    float eased = t * t * (1.6f - 0.6f * t); // Acelera al bajar.
                    // Curva: primero avanza alto y luego cae encima, como un ave de presa.
                    // De lejos, va casi todo el camino por alto y solo cae al final.
                    float far = Farness(hunter.From, hunter.Point);
                    Vector3 control = Vector3.Lerp(hunter.From, new Vector3(hunter.Point.x, hunter.From.y, hunter.Point.z), Mathf.Lerp(0.55f, 0.8f, far))
                        + Vector3.up * (FarRise * far);
                    position = Bezier(hunter.From, control, hunter.Point, eased);
                    flap = far > 0f && t < 0.7f ? Mathf.Sin(Time.time * 22f + index) * 0.9f : 0.45f; // Al caer, alas recogidas en uve.
                    if (t >= 1f)
                    {
                        Strike(hunter, position);
                        hunter.State = HuntState.Return;
                        hunter.Time = 0f;
                        hunter.Duration = Mathf.Max(ReturnDuration, FlightDuration(Vector3.Distance(position, flockPosition)));
                        hunter.From = position;
                    }

                    break;
                }

                case HuntState.Return:
                {
                    float t = Mathf.Clamp01(hunter.Time / hunter.Duration);
                    Vector3 rise = hunter.From + Vector3.up * 3f + (hunter.From - hunter.Point).normalized * 2f;
                    float far = Farness(hunter.From, flockPosition);
                    rise = Vector3.Lerp(rise, Vector3.Lerp(hunter.From, flockPosition, 0.3f) + Vector3.up * (HuntHeight + FarRise), far);
                    position = Bezier(hunter.From, rise, flockPosition, Mathf.SmoothStep(0f, 1f, t));
                    flap = Mathf.Sin(Time.time * 22f + index) * 0.9f;
                    if (t >= 1f)
                    {
                        hunter.State = HuntState.Flock;
                    }

                    break;
                }
            }

            _hunters[index] = hunter;
            return position;
        }

        private void Strike(Hunter hunter, Vector3 point)
        {
            Vector3 dive = hunter.Point - hunter.From;
            Vector3 push = Vector3.ProjectOnPlane(dive, Vector3.up).normalized * 6f + Vector3.up * 2.5f;
            if (!CrowdCommands.TryGetLivingAgentPosition(hunter.Prey, out _) || !CrowdCommands.KillWithImpact(hunter.Prey, point, push))
            {
                return; // Ya estaba muerta: el cuervo pasa de largo.
            }

            HuntKills++;
            if (_extraPrey > 0)
            {
                HuntKills += Mathf.Min(_extraPrey, CrowdCommands.CollectLivingInRadius(point, ExtraPreyRadius, _nearPrey));
                CrowdCommands.KillInRadius(point, ExtraPreyRadius, bloodless: true, maxVictims: _extraPrey);
            }

            _killPulse = 1f;
            Camera view = Camera.main;
            if (view != null && Vector3.Distance(point, view.transform.position) > FarHunt)
            {
                return;
            }

            InkFx.Instance?.Smoke(point, 3, 0.25f, new Vector2(0.25f, 0.5f), new Vector2(0.5f, 0.9f), Vector3.up * 0.6f, InkFx.Hex(0x6A5A86));
        }

        private static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, float t)
        {
            float u = 1f - t;
            return u * u * a + 2f * u * t * b + t * t * c;
        }

        // ------------------------------------------------------------ Graznido

        private void Caw(Vector3 position)
        {
            if (_cawSource == null)
            {
                var host = new GameObject("Graznido");
                host.transform.SetParent(transform, false);
                _cawSource = host.AddComponent<AudioSource>();
                _cawSource.playOnAwake = false;
                _cawSource.spatialBlend = 0.85f;
                _cawSource.rolloffMode = AudioRolloffMode.Linear;
                _cawSource.minDistance = 6f;
                _cawSource.maxDistance = 90f;
                _caw = CawClip();
            }

            _cawSource.transform.position = position;
            _cawSource.pitch = Random.Range(0.88f, 1.12f);
            _cawSource.PlayOneShot(_caw, 0.75f);
        }

        /// <summary>Dos «craa» roncos hechos por código: diente de sierra que baja de tono, con carraspeo y algo de ruido.</summary>
        private static AudioClip CawClip()
        {
            const int rate = 44100;
            const float call = 0.24f;
            const float gap = 0.09f;
            int length = Mathf.CeilToInt(rate * (call * 2f + gap));
            var samples = new float[length];
            var random = new System.Random(7);
            float phase = 0f;
            for (int i = 0; i < length; i++)
            {
                float time = i / (float)rate;
                int which = time < call ? 0 : time >= call + gap ? 1 : -1;
                if (which < 0)
                {
                    continue;
                }

                float local = time - which * (call + gap);
                float k = local / call;
                float pitch = Mathf.Lerp(which == 0 ? 780f : 700f, 520f, k);
                phase += pitch / rate;
                float saw = 2f * (phase - Mathf.Floor(phase)) - 1f;
                float rasp = 0.6f + 0.4f * Mathf.Sin(2f * Mathf.PI * 72f * local); // carraspeo
                float noise = (float)random.NextDouble() * 2f - 1f;
                float envelope = Mathf.Clamp01(local / 0.015f) * Mathf.Pow(1f - k, 0.7f);
                samples[i] = (saw * 0.75f * rasp + noise * 0.25f) * envelope * 0.6f;
            }

            AudioClip clip = AudioClip.Create("Graznido", length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        // ------------------------------------------------------------ HUD

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || _huntBlend <= 0.01f || GameInput.MenuOpen || GameInput.Cinematic)
            {
                return;
            }

            float u = HudPainter.Unit;
            float alpha = _huntBlend;
            var center = new Vector2(70f * u, Screen.height - 190f * u);
            if (!HudPainter.Begin())
            {
                return;
            }

            HudPainter.InkBacking(center + new Vector2(50f * u, 0f), new Vector2(320f * u, 140f * u), 0.7f * alpha, new Vector2(0f, Screen.height));
            if (_killPulse > 0f)
            {
                HudPainter.Glow(center, new Vector2(120f, 120f) * u * (1f + 0.4f * _killPulse), HudPainter.WithAlpha(HudPainter.Violet, 0.8f * _killPulse * alpha), 1f);
            }

            HudPainter.Tile(center, 58f * u, HudPainter.WithAlpha(HudPainter.MedalFace, alpha), HudPainter.WithAlpha(HudPainter.Violet, alpha));
            // Un cuervo en dos pinceladas: alas en uve abierta.
            Color ink = HudPainter.WithAlpha(Color.Lerp(HudPainter.Bone, HudPainter.Violet, _killPulse), alpha);
            Vector2 body = center + new Vector2(0f, 4f * u);
            HudPainter.Taper(body, body + new Vector2(-20f, -10f) * u, 6f * u, 1.5f * u, ink);
            HudPainter.Taper(body + new Vector2(-20f, -10f) * u, body + new Vector2(-24f, 2f) * u, 2f * u, 0.8f * u, ink);
            HudPainter.Taper(body, body + new Vector2(20f, -10f) * u, 6f * u, 1.5f * u, ink);
            HudPainter.Taper(body + new Vector2(20f, -10f) * u, body + new Vector2(24f, 2f) * u, 2f * u, 0.8f * u, ink);
            if (ChargeUnlocked)
            {
                DrawCharge(center, alpha, u);
            }

            HudPainter.End();
            if (ChargeUnlocked)
            {
                DrawChargeText(center, alpha, u);
            }

            HudPainter.Text(new Rect(center.x + 40f * u, center.y - 30f * u, 200f * u, 24f * u), Loc.T("Bandada", "Flock"), 16f, TextAnchor.MiddleLeft,
                HudPainter.WithAlpha(HudPainter.BoneDim, alpha));
            HudPainter.Text(new Rect(center.x + 40f * u, center.y - 8f * u, 200f * u, 40f * u), HuntKills.ToString(), 32f, TextAnchor.MiddleLeft,
                HudPainter.WithAlpha(Color.Lerp(HudPainter.Bone, HudPainter.Violet, _killPulse), alpha), FontStyle.Bold);
        }
    }
}
