using System.Collections.Generic;
using GranVia.Crowd;
using GranVia.Gameplay.Lab;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using Random = UnityEngine.Random;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Los que vuelven (<see cref="PrestigeSkill.Risen"/>): de cada muerto por el rayo del báculo se levanta su sombra, corre hacia los
    /// vivos y mata a unos cuantos antes de caer. Van adonde pega el último rayo (<see cref="Order"/>), y uno de cada diez se levanta
    /// gigante y pisotea a varios de una vez. Los que matan las sombras no se levantan. El cuerpo se queda donde cayó.
    /// </summary>
    internal sealed class RisenSkill
    {
        private const float Wait = 0.7f; // Lo que tarda en levantarse desde que muere.
        private const float RiseTime = 0.7f;
        private const float FallTime = 0.8f;
        private const float MaxLife = 14f;
        private const float SeekRadius = 20f;
        private const float OrderRadius = 9f;
        private const float OrderTime = 4f;
        private const float OrderRush = 1.5f; // Lo que corren de más cuando se les manda lejos.
        private const float Touch = 0.95f;
        private const float RestAfterKill = 0.22f;
        private const int SeeksPerFrame = 3;
        private const float GiantSize = 2.3f;
        private const float GiantTouch = 1.9f;
        private const float GiantStomp = 2.6f;
        private const float GiantRest = 0.5f;
        private const int GiantKills = 6; // De cada pisotón.
        private const int GiantStomps = 5;

        private enum Stage
        {
            Waiting,
            Rising,
            Hunting,
            Falling,
        }

        private sealed class Shade
        {
            public CrowdDouble Double;
            public CrowdDouble.Person Person;
            public SmokeTrail Trail;
            public bool Giant;
            public float Scale;
            public Vector3 Feet;
            public Vector3 Heading;
            public Entity Prey;
            public Stage Stage;
            public float Clock;
            public float Life;
            public float Walked;
            public float Rest;
            public int Clip;
            public int Kills; // El gigante cuenta pisotones.
        }

        // Por encima de 1, para que brillen y se distingan de los vivos y de los cuerpos negros.
        private readonly CrowdDouble.Cast _cast = new CrowdDouble.Cast("Levantado", new Vector4(0.8f, 0.42f, 1.5f, 1f), new Vector4(0.17f, 0.07f, 0.42f, 0f));
        private readonly List<Shade> _shades = new List<Shade>();
        private readonly HashSet<Entity> _hunted = new HashSet<Entity>();
        private readonly List<CrowdCommands.NearAgent> _near = new List<CrowdCommands.NearAgent>();
        private Vector3 _order;
        private Vector3 _eye;
        private float _orderUntil;
        private int _taken;
        private int _raised;

        public string Status => $"Levantados: {_shades.Count} · han matado a {_taken} · gigante en {Every - _raised % Every}";

        private static int Every => Mathf.Max(1, Mathf.RoundToInt(Prestige.Values.RisenGiant));

        private bool Ordered => Time.time < _orderUntil;

        public void Drop()
        {
            _shades.ForEach(Remove);
            _shades.Clear();
            _hunted.Clear();
            _taken = _raised = 0;
            _orderUntil = 0f;
        }

        /// <summary>El rayo acaba de matar a este.</summary>
        public void Raise(Entity agent, Vector3 feet)
        {
            if (!Prestige.Has(PrestigeSkill.Risen) || _shades.Count >= Mathf.RoundToInt(Prestige.Values.RisenMax) || !_cast.Ready())
            {
                return;
            }

            Vector3 away = Vector3.ProjectOnPlane(Random.insideUnitSphere, Vector3.up);
            CrowdDouble.Person person = _cast.Of(agent);
            bool giant = ++_raised % Every == 0;
            _shades.Add(new Shade
            {
                Person = person,
                Giant = giant,
                Scale = giant ? GiantSize : person.Scale,
                Feet = feet,
                Heading = away.sqrMagnitude > 1e-4f ? away.normalized : Vector3.forward,
                Clip = Random.Range(0, _cast.Falls),
            });
        }

        /// <summary>El rayo ha pegado ahí: toda la horda va para allá.</summary>
        public void Order(Vector3 point)
        {
            if (!Prestige.Has(PrestigeSkill.Risen))
            {
                return;
            }

            if (Prestige.SolidDistance(point + Vector3.up * 0.5f, Vector3.down, 8f, out RaycastHit floor) < 8f)
            {
                point = floor.point;
            }

            _order = point;
            _orderUntil = Time.time + OrderTime;
            bool any = false;
            foreach (Shade shade in _shades)
            {
                if (shade.Stage != Stage.Hunting)
                {
                    continue;
                }

                any = true;
                if (Flat(shade.Feet - point) > OrderRadius)
                {
                    Release(shade); // Deja al que perseguía.
                }
            }

            if (any)
            {
                InkFx.Instance.Enso(point, 2.6f, 0.9f, 0.24f, InkFx.ShadowViolet, 0.25f, 0.5f, 0.4f);
                PrestigeFx.Wisps(point + Vector3.up * 2.2f, 4, 0.3f, Vector3.up * 0.8f, 0.4f, 0.8f, 0.6f);
            }
        }

        public void Tick(Arsenal arsenal)
        {
            _eye = arsenal.View.Eye.position;
            int seeks = 0;
            for (int i = _shades.Count - 1; i >= 0; i--)
            {
                Shade shade = _shades[i];
                shade.Clock += Time.deltaTime;
                shade.Life += Time.deltaTime;
                switch (shade.Stage)
                {
                    case Stage.Waiting when shade.Clock >= Wait:
                        Build(arsenal, shade);
                        Enter(shade, Stage.Rising);
                        break;

                    case Stage.Rising:
                        // La caída, al revés. El gigante crece mientras se levanta.
                        float up = Mathf.Clamp01(shade.Clock / RiseTime);
                        Pose(shade, CrowdDouble.Cast.FallPhase(shade.Clip, 1f - up), 1f, shade.Giant ? Mathf.Lerp(shade.Person.Scale, shade.Scale, Mathf.SmoothStep(0f, 1f, up)) : shade.Scale);
                        if (up >= 1f)
                        {
                            Enter(shade, Stage.Hunting);
                            shade.Trail.Emitting = true;
                        }

                        break;

                    case Stage.Hunting:
                        Hunt(arsenal, shade, ref seeks);
                        break;

                    case Stage.Falling:
                        float down = shade.Clock / FallTime;
                        Pose(shade, CrowdDouble.Cast.FallPhase(shade.Clip, down), 1f - Mathf.Clamp01((down - 0.45f) / 0.55f), shade.Scale);
                        if (down >= 1f)
                        {
                            Remove(shade);
                            _shades.RemoveAt(i);
                        }

                        break;
                }
            }
        }

        private static void Enter(Shade shade, Stage stage)
        {
            shade.Stage = stage;
            shade.Clock = 0f;
        }

        private void Hunt(Arsenal arsenal, Shade shade, ref int seeks)
        {
            int most = shade.Giant ? GiantStomps : Mathf.RoundToInt(Prestige.Values.RisenKills);
            if (shade.Kills >= most || shade.Life > MaxLife)
            {
                Release(shade);
                Enter(shade, Stage.Falling);
                shade.Trail.Emitting = false;
                // Se deshace en humo y tinta.
                Vector3 middle = shade.Feet + Vector3.up * shade.Scale;
                PrestigeFx.Wisps(middle, shade.Giant ? 14 : 4, 0.35f * shade.Scale, Vector3.up * 1.2f, 0.32f * shade.Scale, 0.8f, 0.5f);
                InkFx.Instance.Splash(middle, Vector3.up, shade.Giant ? 24 : 6, new Vector2(2f, 6f), new Vector2(0.04f, 0.1f) * Mathf.Sqrt(shade.Scale), InkFx.Ink, 0.9f);
                return;
            }

            shade.Rest -= Time.deltaTime;
            if (!CrowdCommands.TryGetLivingAgentPosition(shade.Prey, out float3 prey))
            {
                Release(shade);
                if (seeks < SeeksPerFrame)
                {
                    seeks++;
                    if (!Seek(shade))
                    {
                        shade.Life += 0.5f; // No queda nadie a tiro: no se queda dando vueltas hasta el final.
                    }
                }

                Pose(shade, _cast.WalkPhase(shade.Walked / shade.Scale), 1f, shade.Scale);
                return;
            }

            Vector3 to = (Vector3)prey - shade.Feet;
            var flat = new Vector3(to.x, 0f, to.z);
            float distance = flat.magnitude;
            float touch = shade.Giant ? GiantTouch : Touch;
            if (distance <= touch)
            {
                if (shade.Rest <= 0f)
                {
                    Strike(arsenal, shade, prey, distance > 0.01f ? flat / distance : shade.Heading);
                }
            }
            else
            {
                float speed = Prestige.Values.RisenSpeed * (Ordered && distance > 4f ? OrderRush : 1f);
                float step = Mathf.Min(distance - touch * 0.8f, speed * Time.deltaTime);
                shade.Heading = Vector3.Slerp(shade.Heading, flat / distance, 1f - Mathf.Exp(-12f * Time.deltaTime));
                shade.Feet += flat / distance * step + Vector3.up * (to.y * Mathf.Clamp01(step / distance));
                shade.Walked += step;
            }

            Pose(shade, _cast.WalkPhase(shade.Walked / shade.Scale), 1f, shade.Scale);
        }

        private void Strike(Arsenal arsenal, Shade shade, Vector3 prey, Vector3 push)
        {
            if (!shade.Giant)
            {
                if (CrowdCommands.KillWithImpact(shade.Prey, prey + Vector3.up * 1.2f, push * 4.5f + Vector3.up, massive: true))
                {
                    LabBolt.Hit(prey + Vector3.up * 1.2f, 0.6f);
                    shade.Kills++;
                    shade.Rest = RestAfterKill;
                    _taken++;
                    Release(shade);
                }

                return;
            }

            // El pisotón: los de alrededor saltan hacia fuera.
            Vector3 foot = shade.Feet + push * 1.1f;
            CrowdCommands.CollectNearestAgents(foot, GiantStomp, _near);
            int crushed = 0;
            foreach (CrowdCommands.NearAgent near in _near)
            {
                Vector3 away = Vector3.ProjectOnPlane((Vector3)near.Position - shade.Feet, Vector3.up).normalized;
                if (CrowdCommands.KillWithImpact(near.Agent, (Vector3)near.Position + Vector3.up, away * 6f + Vector3.up * 4.5f, massive: true) && ++crushed >= GiantKills)
                {
                    break;
                }
            }

            _taken += crushed;
            shade.Kills++;
            shade.Rest = GiantRest;
            Release(shade);
            float far = Vector3.Distance(arsenal.View.Eye.position, foot);
            InkFx.Instance.Enso(foot, 0.5f, GiantStomp * 1.15f, 0.32f, InkFx.ShadowViolet, 0.14f, 0.05f, 0.35f);
            InkFx.Instance.Splash(foot + Vector3.up * 0.2f, Vector3.up, 14, new Vector2(3f, 7f), new Vector2(0.05f, 0.13f), InkFx.Ink, 1f);
            PrestigeFx.Wisps(foot + Vector3.up * 1.6f, 4, 0.9f, Vector3.up, 0.4f, 0.7f, 0.45f);
            arsenal.Sounds.BodyImpact(far);
            arsenal.Player.AddShake(Mathf.Clamp(1.6f / Mathf.Max(3f, far), 0.02f, 0.4f));
        }

        private bool Seek(Shade shade)
        {
            // Mandados, buscan alrededor de donde pegó el rayo; si allí ya no queda nadie, cada uno a lo suyo.
            return (Ordered && Seek(shade, _order, OrderRadius)) || Seek(shade, shade.Feet, SeekRadius);
        }

        private bool Seek(Shade shade, Vector3 around, float radius)
        {
            CrowdCommands.CollectNearestAgents(around, radius, _near);
            int looked = 0;
            foreach (CrowdCommands.NearAgent near in _near)
            {
                if (_hunted.Contains(near.Agent))
                {
                    continue;
                }

                if (++looked > 6)
                {
                    break;
                }

                if (PlagueChain.Clear(shade.Feet + Vector3.up * 1.6f, (Vector3)near.Position + Vector3.up * 1.6f))
                {
                    shade.Prey = near.Agent;
                    _hunted.Add(near.Agent);
                    return true;
                }
            }

            return false;
        }

        private void Release(Shade shade)
        {
            if (shade.Prey != Entity.Null)
            {
                _hunted.Remove(shade.Prey);
                shade.Prey = Entity.Null;
            }
        }

        private void Build(Arsenal arsenal, Shade shade)
        {
            shade.Double = _cast.Build(shade.Person);
            shade.Double.Body.position = shade.Feet;
            var back = new GameObject("Estela").transform; // A la espalda, a la altura del pecho.
            back.SetParent(shade.Double.Body, false);
            back.localPosition = new Vector3(0f, 1.25f, -0.15f);
            shade.Trail = PrestigeFx.AddTrail(back, shade.Giant ? 0.5f : 0.2f, shade.Giant ? 0.5f : 0.35f, 0.8f);
            shade.Trail.Emitting = false;

            float size = shade.Giant ? 2.2f : 1f;
            LabBolt.Hit(shade.Feet + Vector3.up * 0.5f, 0.9f * size);
            InkFx ink = InkFx.Instance;
            ink.Enso(shade.Feet, 0.2f, 0.9f * size, 0.22f * size, InkFx.ShadowViolet, 0.25f, 0.3f, 0.4f);
            ink.Splash(shade.Feet + Vector3.up * 0.1f, Vector3.up, shade.Giant ? 26 : 6, new Vector2(2f, 5f) * Mathf.Sqrt(size), new Vector2(0.04f, 0.1f) * Mathf.Sqrt(size), InkFx.Ink, 0.7f);
            PrestigeFx.Wisps(shade.Feet + Vector3.up * size, shade.Giant ? 12 : 3, 0.35f * size, Vector3.up * 1.5f, 0.32f * size, 0.8f, 0.5f);
            if (shade.Giant)
            {
                ink.Smoke(shade.Feet + Vector3.up * 0.8f, 4, 0.8f, new Vector2(0.7f, 1.3f), new Vector2(0.5f, 0.8f), Vector3.up * 1.6f, InkFx.Hex(0x6A54B0));
                arsenal.Sounds.SmallBlast(Vector3.Distance(arsenal.View.Eye.position, shade.Feet));
            }
        }

        private static float Flat(Vector3 offset) => new Vector2(offset.x, offset.z).magnitude;

        private void Pose(Shade shade, float phase, float fade, float scale)
        {
            // Pegado a la cara taparía media pantalla: se deshace.
            float close = Flat(shade.Feet - _eye) / Mathf.Max(1f, scale * 0.75f);
            shade.Double.Pose(shade.Feet, Quaternion.LookRotation(shade.Heading), scale, phase, Mathf.Min(fade, Mathf.Clamp01((close - 0.9f) / 1.1f)));
        }

        private static void Remove(Shade shade)
        {
            shade.Trail?.Release();
            shade.Double?.Remove();
        }
    }
}
