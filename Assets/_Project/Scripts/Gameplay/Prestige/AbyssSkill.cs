using System.Collections.Generic;
using GranVia.Crowd;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Tierra, trágame (<see cref="PrestigeSkill.Abyss"/>): donde pega el rayo del báculo se abre un charco de tinta sin fondo. Atrae a los de
    /// alrededor, y de él salen manos de hueso que agarran a la gente por la cabeza y se la llevan abajo. Al cerrarse, una mano enorme
    /// se lleva a los que quedan. No deja cuerpos. Lo abre <see cref="Lab.PlagueChain"/>.
    /// </summary>
    internal sealed class AbyssSkill
    {
        private const float OpenTime = 0.35f;
        private const float CloseTime = 0.45f;
        private const float Nearest = 7f; // Más cerca, la mano grande taparía la pantalla.
        private const float GrabTime = 0.2f; // La mano sale y agarra...
        private const float SinkTime = 0.55f; // ...y se lo lleva.
        private const float GiantRise = 0.34f;
        private const float GiantShut = 0.16f;
        private const float GiantSink = 0.6f;
        private const float GiantSize = 6f;
        private const float PullSpeed = 3.4f;
        private const int GrabsPerFrame = 2;
        private const int GiantGrabsPerFrame = 4;
        private const float HandClear = 3f; // Más cerca de la cámara, sin mano: taparía media pantalla.
        private const int MostSinking = 60;

        private sealed class Pit
        {
            public Vector3 Ground;
            public float Radius;
            public float Age;
            public float Closing = -1f; // Desde cuándo está fuera la mano grande; -1, aún no.
            public float Due; // Los que le toca llevarse ya.
            public float NextWisp;
            public bool Shut;
            public int Crushed; // Los que se ha llevado la grande.
            public Transform Pool;
            public InkRing Ring;
            public BoneHand Giant;
            public Quaternion Facing;
        }

        private sealed class Victim
        {
            public CrowdDouble Double;
            public Transform Hand;
            public Vector3 Feet;
            public Quaternion Rotation;
            public Vector3 Side;
            public float Scale;
            public float Age;
            public float Seed;
            public bool Quick; // Se lo lleva la grande.
        }

        private readonly CrowdDouble.Cast _cast = new CrowdDouble.Cast("Tragado", new Vector4(0.62f, 0.52f, 0.95f, 1f), new Vector4(0.03f, 0.01f, 0.1f, 0f));
        private readonly List<Pit> _pits = new List<Pit>();
        private readonly List<Victim> _victims = new List<Victim>();
        private readonly List<CrowdCommands.NearAgent> _near = new List<CrowdCommands.NearAgent>();
        private int _taken;
        private float _nextThud;

        public string Status => _pits.Count > 0 ? $"Pozos abiertos: {_pits.Count} · se han llevado a {_taken}" : $"Apunta a la gente · tragados: {_taken}";

        public void Drop()
        {
            _pits.ForEach(End);
            _pits.Clear();
            _victims.ForEach(End);
            _victims.Clear();
            _taken = 0;
        }

        /// <summary>El rayo ha pegado ahí.</summary>
        public void Open(Arsenal arsenal, Vector3 at)
        {
            if (!_cast.Ready())
            {
                return;
            }

            Vector3 eye = arsenal.View.Eye.position;
            Vector3 away = Vector3.ProjectOnPlane(at - eye, Vector3.up);
            if (away.magnitude < Nearest)
            {
                Vector3 look = Vector3.ProjectOnPlane(arsenal.View.Eye.forward, Vector3.up).normalized;
                Prestige.SolidDistance(eye, look, Nearest, out RaycastHit wall);
                if (wall.collider == null)
                {
                    at = new Vector3(eye.x, at.y, eye.z) + look * Nearest;
                }
            }

            if (Prestige.SolidDistance(at + Vector3.up * 0.6f, Vector3.down, 8f, out RaycastHit floor) < 8f)
            {
                at = floor.point;
            }

            int open = 0;
            Pit oldest = null;
            foreach (Pit other in _pits)
            {
                if (other.Closing < 0f)
                {
                    open++;
                    oldest ??= other;
                }
            }

            if (open >= Mathf.Max(1, Mathf.RoundToInt(Prestige.Values.AbyssMax) + arsenal.MagicPower / 2))
            {
                oldest.Closing = 0f; // La más vieja se cierra ya.
            }

            var pit = new Pit { Ground = at, Radius = Prestige.Values.AbyssRadius + 0.25f * arsenal.MagicPower };
            var pool = new GameObject("Pozo de tinta");
            pool.AddComponent<MeshFilter>().sharedMesh = InkFx.FloorQuad;
            var renderer = pool.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = InkFx.Instance.PoolMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            pit.Pool = pool.transform;
            pit.Pool.SetPositionAndRotation(at + Vector3.up * 0.035f, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            pit.Pool.localScale = Vector3.one * 0.01f;
            pit.Ring = InkFx.Instance.Enso(at, pit.Radius * 0.35f, pit.Radius * 1.06f, 0.3f, InkFx.ShadowViolet, 0.3f, float.PositiveInfinity, 0.4f);
            Vector3 toEye = Vector3.ProjectOnPlane(arsenal.View.Eye.position - at, Vector3.up);
            pit.Facing = Quaternion.LookRotation(toEye.sqrMagnitude > 0.01f ? toEye.normalized : Vector3.forward);
            _pits.Add(pit);

            InkFx.Instance.Splash(at + Vector3.up * 0.2f, Vector3.up, 20, new Vector2(3f, 7f), new Vector2(0.06f, 0.15f), InkFx.Ink, 0.9f);
            PrestigeFx.Wisps(at + Vector3.up * 2f, 8, pit.Radius * 0.5f, Vector3.up * 1.1f, 0.4f, 0.8f, 0.5f);
            arsenal.Sounds.ScytheThrow();
        }

        public void Tick(Arsenal arsenal)
        {
            for (int i = _pits.Count - 1; i >= 0; i--)
            {
                if (!Run(arsenal, _pits[i]))
                {
                    End(_pits[i]);
                    _pits.RemoveAt(i);
                }
            }

            for (int i = _victims.Count - 1; i >= 0; i--)
            {
                if (!Sink(_victims[i]))
                {
                    End(_victims[i]);
                    _victims.RemoveAt(i);
                }
            }
        }

        private bool Run(Arsenal arsenal, Pit pit)
        {
            pit.Age += Time.deltaTime;
            float shut = pit.Closing - GiantRise - GiantShut - GiantSink * 0.6f;
            float open = Mathf.SmoothStep(0f, 1f, pit.Age / OpenTime) * (1f - Mathf.Clamp01(shut / CloseTime));
            float size = 2f * pit.Radius / InkFx.PoolInnerEdge * open * (1f + 0.025f * Mathf.Sin(pit.Age * 5f));
            pit.Pool.localScale = new Vector3(Mathf.Max(0.01f, size), 1f, Mathf.Max(0.01f, size));
            pit.Pool.Rotate(0f, 22f * Time.deltaTime, 0f, Space.World);

            if (pit.Age >= pit.NextWisp && shut < 0f)
            {
                pit.NextWisp = pit.Age + 0.05f;
                float a = Random.value * Mathf.PI * 2f;
                Vector3 edge = pit.Ground + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (pit.Radius * Random.Range(0.5f, 1f));
                PrestigeFx.Wisps(edge + Vector3.up * Random.Range(0.6f, 2f), 1, 0.1f, Vector3.up * 0.9f, 0.4f, 0.8f, 0.5f);
            }

            if (pit.Closing < 0f)
            {
                CrowdVortexSystem.Request(pit.Ground, pit.Radius + Prestige.Values.AbyssPull, PullSpeed, 0f);
                pit.Due = Mathf.Min(pit.Due + Prestige.Values.AbyssRate * (1f + 0.25f * arsenal.MagicPower) * Time.deltaTime, 4f);
                if (pit.Age > OpenTime * 0.6f && pit.Due >= 1f)
                {
                    pit.Due -= Grab(arsenal, pit, pit.Radius * 0.95f, Mathf.Min(GrabsPerFrame, Mathf.FloorToInt(pit.Due)), false);
                }

                if (pit.Age >= Prestige.Values.AbyssTime)
                {
                    pit.Closing = 0f;
                }

                return true;
            }

            pit.Closing += Time.deltaTime;
            Giant(arsenal, pit);
            return shut < CloseTime;
        }

        /// <summary>La mano grande: sube abierta por encima de la gente, se cierra y se hunde con los que quedaban.</summary>
        private void Giant(Arsenal arsenal, Pit pit)
        {
            InkFx ink = InkFx.Instance;
            if (pit.Giant == null)
            {
                pit.Giant = BoneHand.Build();
                ink.Splash(pit.Ground + Vector3.up * 0.3f, Vector3.up, 26, new Vector2(5f, 11f), new Vector2(0.07f, 0.18f), InkFx.Ink, 0.6f);
                ink.Smoke(pit.Ground + Vector3.up * 1.2f, 4, pit.Radius * 0.3f, new Vector2(0.7f, 1.3f), new Vector2(0.4f, 0.7f), Vector3.up * 1.8f, InkFx.Hex(0x6A54B0));
                arsenal.Sounds.SmallBlast(Vector3.Distance(arsenal.View.Eye.position, pit.Ground));
                CrowdCommands.Scare(pit.Ground, pit.Radius * 3f);
            }

            float t = pit.Closing;
            float rise = Mathf.Clamp01(t / GiantRise);
            rise = 1f - (1f - rise) * (1f - rise) * (1f - rise);
            float grip = Mathf.Clamp01((t - GiantRise) / GiantShut);
            float sink = Mathf.Clamp01((t - GiantRise - GiantShut) / GiantSink);
            float size = GiantSize * pit.Radius / 4.2f;
            float height = Mathf.Lerp(-0.75f, 0.36f, rise) - 0.12f * grip - 1.05f * sink * sink;
            pit.Giant.Root.localScale = Vector3.one * size;
            // La mano mira arriba y los dedos se cierran hacia quien la ha llamado.
            pit.Giant.Root.SetPositionAndRotation(pit.Ground + Vector3.up * (height * size), pit.Facing * Quaternion.Euler(-90f + 8f * grip, 0f, 4f * Mathf.Sin(t * 17f)));
            pit.Giant.Curl(Mathf.Lerp(0.02f, 0.85f, grip * grip));

            if (grip > 0f && sink < 0.35f)
            {
                int left = Mathf.RoundToInt(Prestige.Values.AbyssGiant) + 6 * arsenal.MagicPower - pit.Crushed;
                pit.Crushed += left > 0 ? Grab(arsenal, pit, pit.Radius, Mathf.Min(GiantGrabsPerFrame, left), true) : 0;
            }

            if (grip >= 1f && !pit.Shut)
            {
                pit.Shut = true;
                arsenal.Player.AddShake(Mathf.Clamp(7f / Mathf.Max(4f, Vector3.Distance(arsenal.View.Eye.position, pit.Ground)), 0.1f, 0.8f));
                Rumble.Pulse(0.6f, 0.5f, 0.2f);
                arsenal.Sounds.ScytheFlesh();
                ink.Enso(pit.Ground, pit.Radius * 0.4f, pit.Radius * 1.5f, 0.4f, InkFx.ShadowViolet, 0.16f, 0.05f, 0.35f);
                ink.Splash(pit.Ground + Vector3.up * (size * 0.55f), Vector3.up, 16, new Vector2(3f, 8f), new Vector2(0.05f, 0.13f), InkFx.Ink, 1f);
                PrestigeFx.Wisps(pit.Ground + Vector3.up * (size * 0.5f), 12, size * 0.2f, Vector3.up * 0.8f, 0.6f, 0.9f, 0.55f);
                pit.Ring?.Release();
                pit.Ring = null;
            }
        }

        /// <summary>Agarra a unos cuantos de los que tiene encima. Devuelve a cuántos.</summary>
        private int Grab(Arsenal arsenal, Pit pit, float reach, int most, bool quick)
        {
            CrowdCommands.CollectNearestAgents(pit.Ground, reach, _near);
            int got = 0;
            for (int tries = 0; got < most && tries < most * 4 && _near.Count > 0; tries++)
            {
                int index = Random.Range(0, _near.Count);
                CrowdCommands.NearAgent near = _near[index];
                _near.RemoveAt(index);
                CrowdDouble.Person person = _cast.Of(near.Agent);
                Vector3 facing = CrowdCommands.GetAgentForward(near.Agent);
                Vector3 feet = near.Position;
                if (!CrowdCommands.Swallow(near.Agent))
                {
                    continue;
                }

                got++;
                _taken++;
                if (_victims.Count >= MostSinking)
                {
                    continue; // Demasiados hundiéndose: este se va sin que se vea.
                }

                feet.y = pit.Ground.y;
                facing.y = 0f;
                float turn = Random.value * 360f;
                var victim = new Victim
                {
                    Double = _cast.Build(person),
                    Feet = feet,
                    Rotation = Quaternion.LookRotation(facing.sqrMagnitude > 1e-4f ? facing : Vector3.forward),
                    Side = Quaternion.Euler(0f, turn, 0f) * Vector3.forward,
                    Scale = person.Scale,
                    Seed = Random.value,
                    Quick = quick,
                };
                if (!quick && Vector3.ProjectOnPlane(arsenal.View.Eye.position - feet, Vector3.up).magnitude > HandClear)
                {
                    var hand = new GameObject("Mano que agarra");
                    hand.AddComponent<MeshFilter>().sharedMesh = BoneHand.Grip;
                    hand.AddComponent<MeshRenderer>().sharedMaterial = PrestigeFx.Bone;
                    victim.Hand = hand.transform;
                    InkFx.Instance.Splash(feet + victim.Side * 0.4f + Vector3.up * 0.1f, Vector3.up, 4, new Vector2(2.5f, 5.5f), new Vector2(0.04f, 0.1f), InkFx.Ink, 0.4f);
                }

                Sink(victim);
                _victims.Add(victim);
                if (Time.time >= _nextThud)
                {
                    _nextThud = Time.time + 0.07f;
                    arsenal.Sounds.PlagueHop(_taken % 8, Vector3.Distance(arsenal.View.Eye.position, feet));
                }
            }

            return got;
        }

        private static bool Sink(Victim victim)
        {
            victim.Age += Time.deltaTime;
            float grab = Mathf.Clamp01(victim.Age / GrabTime);
            float down = Mathf.Clamp01((victim.Age - (victim.Quick ? 0.05f : GrabTime)) / SinkTime);
            float drop = 2.3f * victim.Scale * down * down;
            // Patalea mientras baja.
            float wobble = Mathf.Sin((victim.Age + victim.Seed) * 38f) * 9f * (1f - down);
            victim.Double.Pose(victim.Feet + Vector3.down * drop, victim.Rotation * Quaternion.Euler(wobble, 0f, wobble * 0.7f), victim.Scale, Mathf.Repeat(victim.Age * 3.5f + victim.Seed, 1f));
            if (victim.Hand != null)
            {
                // Sale por un lado, se dobla sobre la cabeza y baja con él.
                const float Size = 1.9f;
                float up = 1f - (1f - grab) * (1f - grab);
                float wrist = Mathf.Lerp(-0.9f, 1.5f * victim.Scale, up) - drop;
                Vector3 at = victim.Feet + victim.Side * 0.42f + Vector3.up * wrist;
                victim.Hand.SetPositionAndRotation(at, Quaternion.LookRotation(Vector3.up * 1.2f - victim.Side * (0.8f * grab), victim.Side + Vector3.up * 0.3f));
                victim.Hand.localScale = Vector3.one * Size;
            }

            return down < 1f;
        }

        private static void End(Victim victim)
        {
            victim.Double.Remove();
            if (victim.Hand != null)
            {
                Object.Destroy(victim.Hand.gameObject);
            }
        }

        private static void End(Pit pit)
        {
            pit.Ring?.Release();
            if (pit.Pool != null)
            {
                Object.Destroy(pit.Pool.gameObject);
            }

            if (pit.Giant != null && pit.Giant.Root != null)
            {
                Object.Destroy(pit.Giant.Root.gameObject);
            }
        }
    }
}
