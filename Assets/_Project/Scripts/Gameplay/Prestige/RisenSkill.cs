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
    /// vivos y mata a unos cuantos antes de caer. Los que matan las sombras no se levantan. El cuerpo se queda donde cayó.
    ///
    /// Se mueven con esqueleto (<see cref="CrowdPuppet"/>) y animaciones propias (Tools/Blender/Levantados): se despegan del cuerpo desde la
    /// postura en la que quedó, cada zancada va con los metros que avanzan y el zarpazo se da sin dejar de correr.
    /// </summary>
    internal sealed class RisenSkill
    {
        private const float Wait = 0.55f; // Lo que tarda en levantarse desde que muere, si el cuerpo ya está quieto...
        private const float MaxWait = 1.5f; // ...y si no lo está.
        private const float StillSpeed = 0.5f;
        private const float MaxLife = 14f;
        private const float SeekRadius = 20f;

        // Busca a la víctima a unos metros, no a la de al lado: en plena multitud, si no, mataría sin llegar a correr.
        private const float BestRun = 5.5f;
        private const float CrowdedPath = 1.2f; // Metros de más que cuenta cada persona que haya en medio.
        private const float PathWidth = 0.5f;
        private const int Looks = 4;

        private const float Touch = 0.95f; // A esta distancia llega la mano.
        private const float HitReach = 1.7f; // El golpe vale hasta aquí: la víctima también se mueve.
        private const float HitWindow = 0.15f; // Lo que dura el golpe, en partes del zarpazo: después la mano ya ha pasado.
        private const float Acceleration = 11f;
        private const float Braking = 16f;
        private const float TurnRate = 460f; // Grados por segundo.
        private const float LevelRate = 3f; // Metros por segundo a los que sigue los desniveles: un bordillo no lo sube de golpe.
        private const float LeanAngle = 13f; // Lo que se inclina en las curvas.
        private const float LoseGrip = 0.45f; // Segundos que resbala al caer.
        private const float FadeTime = 0.45f;
        private const int SeeksPerFrame = 3;

        private static readonly int FadeId = Shader.PropertyToID("_Fade");
        private static readonly int LookId = Shader.PropertyToID("_Look");

        private enum Stage
        {
            Waiting,
            Rising,
            Hunting,
            Falling,
        }

        private sealed class Shade
        {
            public Entity Agent;
            public CrowdPuppet Puppet;
            public Vector3 Feet;
            public Vector3 Heading;
            public Entity Prey;
            public Stage Stage;
            public float Clock;
            public float Life;
            public float Rate; // Cada uno, a su ritmo.
            public float Scale = 1f;
            public float Speed;
            public float Stride; // Ciclos de carrera que lleva.
            public float Lurk;
            public float Lean;
            public float Swipe = -1f; // Lo que lleva de zarpazo (0..1); -1, ninguno.
            public bool Struck;
            public bool SwipeMirrored;
            public CrowdPuppetClip Run;
            public CrowdPuppetClip Rise;
            public bool Mirrored;
            public float Look;
            public int Kills;
        }

        private readonly List<Shade> _shades = new List<Shade>();
        private readonly Stack<CrowdPuppet> _free = new Stack<CrowdPuppet>();
        private readonly HashSet<Entity> _hunted = new HashSet<Entity>();
        private readonly List<CrowdCommands.NearAgent> _near = new List<CrowdCommands.NearAgent>();
        private MaterialPropertyBlock _block; // Unity no deja crearlo antes de Awake.
        private CrowdRagdoll _prefab;
        private CrowdPuppetClips _clips;
        private Material _material;
        private CrowdLookBook _looks;
        private int _taken;

        public string Status => $"Levantados: {_shades.Count} · han matado a {_taken}";

        public void Drop()
        {
            foreach (Shade shade in _shades)
            {
                Remove(shade);
            }

            _shades.Clear();
            _hunted.Clear();
            _taken = 0;
        }

        /// <summary>El rayo acaba de matar a este.</summary>
        public void Raise(Entity agent, Vector3 feet)
        {
            if (!Prestige.Has(PrestigeSkill.Risen) || _shades.Count >= Mathf.RoundToInt(Prestige.Values.RisenMax) || !FindModel())
            {
                return;
            }

            Vector2 away = Random.insideUnitCircle;
            _shades.Add(new Shade
            {
                Agent = agent,
                Feet = feet,
                Heading = away.sqrMagnitude > 1e-4f ? new Vector3(away.x, 0f, away.y).normalized : Vector3.forward,
                Rate = Random.Range(0.93f, 1.07f),
                Run = (CrowdPuppetClip)Random.Range((int)CrowdPuppetClip.RunReaching, (int)CrowdPuppetClip.RunLimping + 1),
                Mirrored = Random.value < 0.5f,
                Stride = Random.value,
                Lurk = Random.value,
            });
        }

        private bool FindModel()
        {
            if (_clips != null && _material != null)
            {
                return true;
            }

            var bootstrap = Object.FindAnyObjectByType<CrowdSimulationBootstrap>();
            CrowdRenderConfig config = bootstrap != null ? bootstrap.RenderConfig : null;
            if (config == null || !config.UsesRagdolls || !config.UsesWardrobe || bootstrap.Looks == null)
            {
                return false;
            }

            _prefab = config.RagdollPrefab;
            _clips = CrowdPuppetClips.Load(_prefab);
            if (_clips == null)
            {
                return false;
            }

            _looks = bootstrap.Looks;
            _material = new Material(_looks.Colorize(_prefab.BaseMaterial)) { name = "Sombra levantada" };
            // SetVector: valores tal cual, por encima de 1, para que brillen y se distingan de los vivos y de los cuerpos negros.
            _material.SetVector("_BaseColor", new Vector4(0.6f, 0.25f, 1.7f, 1f));
            _material.SetVector("_EmissionColor", new Vector4(0.16f, 0.03f, 0.6f, 0f));
            return true;
        }

        public void Tick()
        {
            int seeks = 0;
            for (int i = _shades.Count - 1; i >= 0; i--)
            {
                Shade shade = _shades[i];
                shade.Clock += Time.deltaTime;
                shade.Life += Time.deltaTime;
                switch (shade.Stage)
                {
                    case Stage.Waiting:
                        if (shade.Clock >= MaxWait || (shade.Clock >= Wait && CrowdRagdollSystem.SpeedOf(shade.Agent) < StillSpeed))
                        {
                            Rise(shade);
                        }

                        break;

                    case Stage.Rising:
                        float up = shade.Clock * shade.Rate / _clips[shade.Rise, false].Duration;
                        Show(shade, shade.Rise, up);
                        if (up >= 1f)
                        {
                            shade.Lurk = 0f; // Se levanta justo hasta la postura en la que empieza a acechar.
                            Enter(shade, Stage.Hunting);
                        }

                        break;

                    case Stage.Hunting:
                        Hunt(shade, ref seeks);
                        break;

                    case Stage.Falling:
                        Fall(shade);
                        if (shade.Clock >= _clips[CrowdPuppetClip.Collapse, false].Duration + FadeTime)
                        {
                            Remove(shade);
                            _shades.RemoveAt(i);
                        }

                        break;
                }
            }
        }

        /// <summary>Se despega de su cuerpo: empieza justo en la postura en la que ha quedado, boca arriba o boca abajo.</summary>
        private void Rise(Shade shade)
        {
            EntityManager entities = World.DefaultGameObjectInjectionWorld.EntityManager;
            int silhouette = 0;
            float look = 0f;
            if (entities.Exists(shade.Agent) && entities.HasComponent<AgentSilhouette>(shade.Agent) && entities.HasComponent<AgentLook>(shade.Agent))
            {
                silhouette = entities.GetComponentData<AgentSilhouette>(shade.Agent).Index;
                look = entities.GetComponentData<AgentLook>(shade.Agent).Value;
                shade.Scale = CrowdCommands.GetAgentScale(shade.Agent);
            }

            CrowdPuppet puppet = shade.Puppet = _free.Count > 0 ? _free.Pop() : new CrowdPuppet(_prefab, _clips, _material);
            puppet.Dress(_looks.FallenBody(silhouette), _looks.LooseHat(silhouette), _looks.LooseGlasses(silhouette), shade.Scale);
            puppet.Show(true);

            CrowdRagdoll fallen = CrowdRagdollSystem.RagdollOf(shade.Agent);
            shade.Rise = CrowdPuppetClip.RiseFaceUp;
            if (fallen != null)
            {
                Vector3 hips = fallen.Hips.position;
                Vector3 along = Vector3.ProjectOnPlane(fallen.Head.position - hips, Vector3.up); // De la cadera a la cabeza.
                bool faceDown = fallen.Front.y < 0f;
                shade.Rise = faceDown ? CrowdPuppetClip.RiseFaceDown : CrowdPuppetClip.RiseFaceUp;
                if (along.sqrMagnitude > 1e-3f)
                {
                    shade.Heading = (faceDown ? along : -along).normalized;
                }

                // Los pies, donde la cadera del principio de la animación cae sobre la del cuerpo.
                Vector3 start = Quaternion.LookRotation(shade.Heading) * puppet.HipsAtStart(shade.Rise, shade.Mirrored);
                shade.Feet = new Vector3(hips.x - start.x, Ground(hips, shade.Feet.y), hips.z - start.z);
                puppet.Place(shade.Feet, Quaternion.LookRotation(shade.Heading));
                puppet.TakePose(fallen);
                puppet.Blend(0.5f);
            }
            else
            {
                shade.Feet.y = Ground(shade.Feet, shade.Feet.y);
                puppet.Snap(shade.Rise, shade.Mirrored, 0f);
            }

            _block ??= new MaterialPropertyBlock();
            _block.SetFloat(LookId, look);
            _block.SetFloat(FadeId, 1f);
            puppet.Tint(_block);
            shade.Look = look;
            Enter(shade, Stage.Rising);
            Show(shade, shade.Rise, 0f);
        }

        /// <summary>Lo que hay debajo del cuerpo (la calle, un banco...), sin contar los demás cuerpos: no se levanta encima de ellos.</summary>
        private static float Ground(Vector3 from, float otherwise)
        {
            const int solid = Physics.DefaultRaycastLayers & ~(1 << CrowdRagdoll.BodyLayer);
            return Physics.Raycast(from + Vector3.up * 0.4f, Vector3.down, out RaycastHit hit, 2f, solid, QueryTriggerInteraction.Ignore) && hit.normal.y > 0.6f
                ? hit.point.y
                : CrowdCommands.TryGetStreetHeight(from, out float street) ? street : otherwise;
        }

        /// <summary>Avanza por la calle y atraviesa los cadáveres, sin subirse a ellos como hacen los vivos.</summary>
        private static void Advance(Shade shade, float step)
        {
            shade.Feet += shade.Heading * step;
            if (CrowdCommands.TryGetStreetHeight(shade.Feet, out float street))
            {
                shade.Feet.y = Mathf.MoveTowards(shade.Feet.y, street, LevelRate * Time.deltaTime);
            }
        }

        private static void Enter(Shade shade, Stage stage)
        {
            shade.Stage = stage;
            shade.Clock = 0f;
        }

        private void Hunt(Shade shade, ref int seeks)
        {
            bool swiping = shade.Swipe >= 0f;
            if (!swiping && (shade.Kills >= Mathf.RoundToInt(Prestige.Values.RisenKills) || shade.Life > MaxLife))
            {
                Release(shade);
                shade.Puppet.Blend(0.16f);
                Enter(shade, Stage.Falling);
                Fall(shade);
                return;
            }

            float top = 0f, turn = 0f;
            bool chasing = CrowdCommands.TryGetLivingAgentPosition(shade.Prey, out float3 prey);
            if (!chasing)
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

                top = swiping ? Prestige.Values.RisenSpeed * 0.7f : 0f; // Acaba el gesto con la carrera que lleva.
            }
            else
            {
                Vector3 to = (Vector3)prey - shade.Feet;
                var flat = new Vector3(to.x, 0f, to.z);
                float distance = flat.magnitude;
                float off = distance > 0.05f ? Vector3.SignedAngle(shade.Heading, flat, Vector3.up) : 0f;
                turn = Mathf.Clamp(off * 9f, -TurnRate, TurnRate);
                // De espaldas a la víctima primero se vuelve: si no, a esa velocidad daría vueltas a su alrededor.
                float facing = Mathf.Clamp01(Mathf.Cos(off * Mathf.Deg2Rad));
                top = Prestige.Values.RisenSpeed * shade.Rate * Mathf.Lerp(0.18f, 1f, facing * facing);

                CrowdPuppetClips.Clip swipe = _clips[CrowdPuppetClip.Swipe, false];
                if (!swiping && facing > 0.6f && distance - Touch <= Mathf.Max(shade.Speed, 1f) * swipe.Hit * swipe.Duration)
                {
                    shade.Swipe = 0f; // Empieza antes de llegar: el golpe cae al alcanzarla.
                    shade.Struck = false;
                    shade.SwipeMirrored = !shade.SwipeMirrored; // Una vez con cada mano.
                }

                if (shade.Swipe >= swipe.Hit && shade.Swipe <= swipe.Hit + HitWindow && !shade.Struck && distance <= HitReach)
                {
                    shade.Struck = true;
                    Vector3 chest = (Vector3)prey + Vector3.up * 1.2f;
                    Vector3 side = Vector3.Cross(Vector3.up, shade.Heading) * (shade.SwipeMirrored ? 1f : -1f); // Hacia donde barre la mano.
                    if (CrowdCommands.KillWithImpact(shade.Prey, chest, shade.Heading * 3.8f + side * 2.2f + Vector3.up, massive: true))
                    {
                        LabBolt.Hit(chest, 0.6f);
                        shade.Kills++;
                        _taken++;
                        Release(shade);
                    }
                }
            }

            if (shade.Swipe >= 0f)
            {
                shade.Swipe += Time.deltaTime / _clips[CrowdPuppetClip.Swipe, false].Duration;
                if (shade.Swipe >= 1f)
                {
                    shade.Swipe = -1f;
                }
            }

            shade.Heading = Quaternion.Euler(0f, turn * Time.deltaTime, 0f) * shade.Heading;
            Run(shade, top, turn);
        }

        /// <summary>Avanza hacia donde mira. La zancada va con los metros, así que los pies no patinan; parado, acecha.</summary>
        private void Run(Shade shade, float top, float turn)
        {
            shade.Speed = Mathf.MoveTowards(shade.Speed, top, (top > shade.Speed ? Acceleration : Braking) * Time.deltaTime);
            float step = shade.Speed * Time.deltaTime;
            Advance(shade, step);
            float running = Mathf.SmoothStep(0f, 1f, shade.Speed / 2.6f);
            shade.Stride = Mathf.Repeat(shade.Stride + step / (_clips.StrideLength * shade.Scale * Mathf.Lerp(0.5f, 1f, running)), 1f);
            shade.Lurk = Mathf.Repeat(shade.Lurk + Time.deltaTime * shade.Rate / _clips[CrowdPuppetClip.Lurk, false].Duration, 1f);
            shade.Lean = Mathf.Lerp(shade.Lean, Mathf.Clamp(turn / 200f, -1f, 1f) * LeanAngle * running, 1f - Mathf.Exp(-9f * Time.deltaTime));
            float weight = shade.Swipe < 0f ? 0f : Mathf.SmoothStep(0f, 1f, shade.Swipe / 0.18f) * Mathf.SmoothStep(0f, 1f, (1f - shade.Swipe) / 0.3f);
            shade.Puppet.Place(shade.Feet, Quaternion.LookRotation(shade.Heading) * Quaternion.Euler(0f, 0f, -shade.Lean));
            shade.Puppet.Pose(Time.deltaTime, shade.Mirrored, CrowdPuppetClip.Lurk, shade.Lurk, shade.Run, shade.Stride, running,
                CrowdPuppetClip.Swipe, shade.SwipeMirrored, Mathf.Max(shade.Swipe, 0f), weight);
        }

        /// <summary>La magia lo suelta en plena carrera: cae con el impulso que llevaba y se deshace.</summary>
        private void Fall(Shade shade)
        {
            float duration = _clips[CrowdPuppetClip.Collapse, false].Duration;
            shade.Speed = Mathf.MoveTowards(shade.Speed, 0f, Prestige.Values.RisenSpeed / LoseGrip * Time.deltaTime);
            Advance(shade, shade.Speed * Time.deltaTime);
            shade.Lean *= Mathf.Exp(-8f * Time.deltaTime);
            Show(shade, CrowdPuppetClip.Collapse, shade.Clock / duration);
            float gone = Mathf.Clamp01((shade.Clock - duration) / FadeTime);
            if (gone > 0f)
            {
                _block.SetFloat(LookId, shade.Look);
                _block.SetFloat(FadeId, 1f - gone);
                shade.Puppet.Tint(_block);
            }
        }

        private static void Show(Shade shade, CrowdPuppetClip clip, float progress)
        {
            shade.Puppet.Place(shade.Feet, Quaternion.LookRotation(shade.Heading) * Quaternion.Euler(0f, 0f, -shade.Lean));
            shade.Puppet.Pose(Time.deltaTime, shade.Mirrored, clip, progress);
        }

        /// <summary>La siguiente víctima: a unos metros, hacia donde ya corre y con el camino despejado.</summary>
        private bool Seek(Shade shade)
        {
            CrowdCommands.CollectNearestAgents(shade.Feet, SeekRadius, _near);
            float2 feet = ((float3)shade.Feet).xz, ahead = ((float3)shade.Heading).xz;
            for (int look = 0; look < Looks; look++)
            {
                int best = -1;
                float bestCost = float.MaxValue;
                for (int i = 0; i < _near.Count; i++)
                {
                    float distance = math.sqrt(_near[i].DistanceSq);
                    float cost = distance < BestRun ? (BestRun - distance) * 1.5f : distance - BestRun;
                    if (cost >= bestCost || _hunted.Contains(_near[i].Agent))
                    {
                        continue;
                    }

                    float2 way = (_near[i].Position.xz - feet) / math.max(distance, 0.1f);
                    cost += (1f - math.dot(way, ahead)) * 2.5f; // Sin medias vueltas si hay alguien delante.
                    if (cost < bestCost)
                    {
                        cost += Between(feet, way, distance, bestCost - cost) * CrowdedPath;
                    }

                    if (cost < bestCost)
                    {
                        best = i;
                        bestCost = cost;
                    }
                }

                if (best < 0)
                {
                    return false;
                }

                CrowdCommands.NearAgent prey = _near[best];
                if (PlagueChain.Clear(shade.Feet + Vector3.up, (Vector3)prey.Position + Vector3.up))
                {
                    shade.Prey = prey.Agent;
                    _hunted.Add(prey.Agent);
                    return true;
                }

                _near.RemoveAt(best); // Hay una pared en medio.
            }

            return false;
        }

        /// <summary>Cuánta gente hay en medio (deja de contar cuando ya sale más caro que <paramref name="budget"/>).</summary>
        private int Between(float2 feet, float2 way, float distance, float budget)
        {
            int count = 0;
            foreach (CrowdCommands.NearAgent other in _near) // Del más cercano al más lejano.
            {
                if (other.DistanceSq >= (distance - 0.3f) * (distance - 0.3f) || count * CrowdedPath > budget)
                {
                    break;
                }

                float2 to = other.Position.xz - feet;
                if (math.dot(to, way) > 0f && math.abs(to.x * way.y - to.y * way.x) < PathWidth)
                {
                    count++;
                }
            }

            return count;
        }

        private void Release(Shade shade)
        {
            if (shade.Prey != Entity.Null)
            {
                _hunted.Remove(shade.Prey);
                shade.Prey = Entity.Null;
            }
        }

        private void Remove(Shade shade)
        {
            if (shade.Puppet != null)
            {
                shade.Puppet.Show(false);
                _free.Push(shade.Puppet);
                shade.Puppet = null;
            }
        }
    }
}
