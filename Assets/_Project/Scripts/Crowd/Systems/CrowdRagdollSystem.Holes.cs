using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>
    /// Un agujero negro abierto (<see cref="CrowdRagdollSystem.OpenHole"/>): los muñecos que caen dentro se quedan sin peso y dan vueltas
    /// a su alrededor, cada vez más cerca, hasta que revienta (<see cref="Burst"/>) o se cierra (<see cref="Close"/>). Quien lo abre lo mueve.
    /// </summary>
    public sealed class CrowdHole
    {
        /// <summary>El agujero, en el aire.</summary>
        public Vector3 Center;

        /// <summary>El suelo de debajo.</summary>
        public float Ground;

        /// <summary>Hasta dónde (m, en el plano) atrapa a los que caen.</summary>
        public float Radius;

        /// <summary>De 0, recién abierto, a 1, a punto de reventar.</summary>
        public float Progress;

        /// <summary>A cuántos ha atrapado ya: con cada uno crece.</summary>
        public int Caught { get; internal set; }

        internal bool IsOpen = true;

        /// <summary>
        /// Los lanza a todos hacia fuera y, sobre todo, hacia arriba (m/s). Con <paramref name="gib"/> salen en trozos, como los que
        /// pilla de cerca una granada. Devuelve cuántos.
        /// </summary>
        public int Burst(float outward, float upward, bool gib) => CrowdRagdollSystem.CloseHole(this, outward, upward, gib);

        /// <summary>Los suelta sin más: caen donde estén.</summary>
        public void Close() => CrowdRagdollSystem.CloseHole(this, 0f, 0f, false);
    }

    /// <summary>
    /// Los cuerpos que se lleva un agujero negro. Llevan el ragdoll de siempre y siguen vivos hasta que los suelta (<see cref="AgentLimp"/>); mientras el agujero está abierto no pesan y
    /// su velocidad la lleva <see cref="Carry"/>: suben, giran alrededor ondulando y se van acercando. No se dan por quietos hasta que los suelta.
    /// </summary>
    public sealed partial class CrowdRagdollSystem
    {
        /// <summary>
        /// Como <see cref="MaxFallingForMassDeaths"/>, para los que atrapa un agujero lejos de la cámara: caer allí con la animación
        /// horneada, junto a otros que flotan, se nota más.
        /// </summary>
        private const int MaxFallingForSwallowed = 120;

        /// <summary>Hasta aquí (m) van interpolados: giran despacio y a la vista varios segundos, y sin interpolar se veían a tirones.</summary>
        private const float HoleInterpolatedDistance = 35f;

        /// <summary>Segundos que tarda el agujero en poder del todo con un cuerpo: primero se afloja y luego sale volando.</summary>
        private const float CatchTime = 1.1f;

        /// <summary>A cuánto (m/s) giran a <see cref="OrbitReference"/> metros. Más cerca, más deprisa, como en una órbita.</summary>
        private const float OrbitSpeed = 2.6f;
        private const float OrbitReference = 2f;

        /// <summary>Lo más cerca (m) que acaba girando un cuerpo.</summary>
        private const float InnerOrbit = 0.9f;

        /// <summary>Lo que sube y baja (m) cada uno mientras gira.</summary>
        private const float WaveHeight = 0.45f;

        /// <summary>A cuánto (rad/s) voltea cada cuerpo sobre sí mismo.</summary>
        private const float Tumble = 1.2f;

        /// <summary>
        /// Cuántos de los que suelta un agujero se rompen por fotograma: puede llevar más de cien, y todos a la vez pararían el juego. Los
        /// demás, en los siguientes, aún dentro del fogonazo.
        /// </summary>
        private const int MaxHoleBreaksPerFrame = 16;

        private readonly List<CrowdHole> _holes = new List<CrowdHole>();

        /// <summary>Los que ha lanzado un agujero al reventar y aún hay que romper, con su velocidad (ver <see cref="GibThrown"/>).</summary>
        private readonly Queue<(Slot Slot, Entity Agent, Vector3 Velocity)> _thrown = new Queue<(Slot, Entity, Vector3)>();

        /// <summary>Cada fotograma mientras se puedan abrir agujeros: va dejando hechos los cuerpos de quienes flotarán en ellos.</summary>
        public static void PrepareForHoles() => Current?._looks?.PrepareLimpBody();

        /// <summary>Abre un agujero negro, o null si no hay ragdolls. No atrapa a nadie: eso es <see cref="CrowdCommands.Swallow"/>.</summary>
        public static CrowdHole OpenHole(Vector3 center, float ground, float radius)
        {
            CrowdRagdollSystem ragdolls = Current;
            if (ragdolls?._config == null)
            {
                return null;
            }

            var hole = new CrowdHole { Center = center, Ground = ground, Radius = radius };
            ragdolls._holes.Add(hole);
            return hole;
        }

        internal static int CloseHole(CrowdHole hole, float outward, float upward, bool gib)
        {
            if (!hole.IsOpen)
            {
                return 0;
            }

            hole.IsOpen = false;
            CrowdRagdollSystem ragdolls = Current;
            if (ragdolls == null || !ragdolls._holes.Remove(hole))
            {
                return 0;
            }

            int thrown = 0;
            for (int index = ragdolls._fallingSlots.Next(-1); index >= 0; index = ragdolls._fallingSlots.Next(index))
            {
                Slot slot = ragdolls._slots[index];
                if (slot.Hole != hole)
                {
                    continue;
                }

                ragdolls.LetGo(slot);
                slot.Freed = true; // Si seguía vivo, muere en la próxima actualización.
                if (upward > 0f)
                {
                    Vector3 velocity = Throw(slot, hole, outward, upward);
                    if (gib)
                    {
                        ragdolls._thrown.Enqueue((slot, slot.Agent, velocity));
                    }
                }

                thrown++;
            }

            return thrown;
        }

        /// <summary>Revienta en trozos a los que acaba de lanzar un agujero. Los que ya iban rotos se quedan como están.</summary>
        private void GibThrown()
        {
            for (int left = MaxHoleBreaksPerFrame; left > 0 && _thrown.Count > 0;)
            {
                (Slot slot, Entity agent, Vector3 velocity) = _thrown.Dequeue();
                if (slot.State != SlotState.Falling || slot.Agent != agent || slot.Ragdoll == null || slot.Ragdoll.IsBroken)
                {
                    continue; // Su ragdoll ya es de otro, o no hay nada que romper.
                }

                uint seed = math.hash(new int2(agent.Index, agent.Version));
                PlanBreak(slot, DismemberCause.Blast, slot.Ragdoll.Center(), Vector3.zero, velocity, seed);
                slot.TintFinal = false; // Que se tiña una vez más: el corte le cambia el material.
                left--;
            }
        }

        /// <summary>
        /// Muere uno que llevaba vivo el agujero (ver <see cref="AgentLimp"/>): desde ahora cuenta como muerto y la tinta se abre desde
        /// el centro de su cuerpo, donde esté.
        /// </summary>
        private void Die(Slot slot)
        {
            slot.Limp = false;
            if (!EntityManager.Exists(slot.Agent))
            {
                return;
            }

            EntityManager.SetComponentEnabled<AgentLimp>(slot.Agent, false);
            if (_looks != null && EntityManager.HasComponent<AgentSilhouette>(slot.Agent))
            {
                // Hasta ahora llevaba sus ojos de vivo. Antes de romperlo: los cortes están hechos para el cuerpo de muerto.
                slot.Ragdoll.ChangeBody(_looks.FallenBody(EntityManager.GetComponentData<AgentSilhouette>(slot.Agent).Index));
            }

            if (EntityManager.HasComponent<AgentGrey>(slot.Agent))
            {
                EntityManager.SetComponentData(slot.Agent, new AgentGrey { Value = new float4(slot.Ragdoll.Center(), 0.01f) });
                StartGrey(slot, slot.Agent);
            }
        }

        /// <summary>Vuelve a pesar y a caer como cualquier otro.</summary>
        private void LetGo(Slot slot)
        {
            if (slot.Hole == null)
            {
                return;
            }

            slot.Hole = null;
            slot.Ragdoll.SetWeightless(false);
            slot.SimulationTime = 0f;
            slot.RestTime = 0f;
            slot.DriftTime = 0f;
            slot.Unchecked = 0f;
            slot.Settled = false;
        }

        private static Vector3 Throw(Slot slot, CrowdHole hole, float outward, float upward)
        {
            var random = new Unity.Mathematics.Random(math.hash(new int2(slot.Agent.Index, slot.Agent.Version)) | 1u);
            Vector3 center = slot.Ragdoll.Center();
            float2 away = math.normalizesafe(new float2(center.x - hole.Center.x, center.z - hole.Center.z), random.NextFloat2Direction());
            float planar = outward * random.NextFloat(0.5f, 1.2f);
            var velocity = new Vector3(away.x * planar, upward * random.NextFloat(0.7f, 1.25f), away.y * planar);
            Vector3 spin = (Vector3)random.NextFloat3Direction() * random.NextFloat(1.5f, 4f);
            foreach (Rigidbody body in slot.Ragdoll.Bodies)
            {
                body.linearVelocity = velocity + Vector3.Cross(spin, body.worldCenterOfMass - center) + body.linearVelocity * 0.25f;
            }

            return velocity;
        }

        /// <summary>
        /// Lleva un cuerpo que cae si lo tiene un agujero, o si acaba de entrar en uno. False si no: que siga su caída. A los ya quietos en
        /// el suelo no les hace nada.
        /// </summary>
        private bool Carry(Slot slot, float deltaTime)
        {
            if (slot.Hole == null)
            {
                Vector3 hips = slot.Ragdoll.Hips.position;
                foreach (CrowdHole open in _holes)
                {
                    float2 apart = new float2(hips.x - open.Center.x, hips.z - open.Center.z);
                    if (math.lengthsq(apart) < open.Radius * open.Radius && hips.y > open.Ground - 1f && hips.y < open.Center.y + 4f)
                    {
                        slot.Hole = open;
                        open.Caught++;
                        slot.HoleTime = 0f;
                        slot.Ragdoll.SetWeightless(true);
                        break;
                    }
                }

                if (slot.Hole == null)
                {
                    return false;
                }
            }

            CrowdHole hole = slot.Hole;
            slot.HoleTime += deltaTime;
            float hold = math.smoothstep(0f, CatchTime, slot.HoleTime);

            // Lo de cada uno: a qué distancia y altura acaba, cuándo sube y cuándo baja, y hacia dónde voltea.
            var random = new Unity.Mathematics.Random(math.hash(new int2(slot.Agent.Index, slot.Agent.Version)) | 1u);
            float ownOrbit = random.NextFloat();
            float ownHeight = random.NextFloat(-1f, 1.2f);
            float phase = random.NextFloat(0f, 2f * math.PI);
            float3 axis = random.NextFloat3Direction();

            float3 center = slot.Ragdoll.Center();
            float3 offset = center - (float3)hole.Center;
            float distance = math.length(offset.xz);
            float2 outward = math.normalizesafe(offset.xz, new float2(math.cos(phase), math.sin(phase)));
            float widest = math.max(2.6f, hole.Radius * 0.4f);
            float orbit = math.lerp(InnerOrbit, widest, ownOrbit) * math.lerp(1f, 0.6f, hole.Progress);
            float pull = math.clamp((distance - orbit) * 1.2f, -2f, math.max(3f, hole.Radius * 0.6f)) * hold;
            float around = OrbitSpeed * math.sqrt(OrbitReference / math.max(distance, 0.8f)) * math.lerp(0.9f, 1.5f, hole.Progress) * hold;

            float wave = WaveHeight * math.sin(slot.HoleTime * 2.1f + phase);
            float height = math.max(hole.Center.y + ownHeight * math.saturate(distance / OrbitReference) + wave, hole.Ground + 0.8f);
            float rise = math.clamp((height - center.y) * 1.8f, -3f, 3f) * hold;

            var velocity = new float3(-outward.x * pull - outward.y * around, rise, -outward.y * pull + outward.x * around);

            // Gira con la órbita (de ahí el menos: va de X a Z) y además voltea. El tronco obedece y los brazos y las piernas van a remolque.
            float3 spin = (axis * Tumble - new float3(0f, around / math.max(distance, 0.8f), 0f)) * hold;
            float grip = math.lerp(1.5f, 6f, hold) * deltaTime;
            foreach (Rigidbody body in slot.Ragdoll.Bodies)
            {
                float3 arm = (float3)body.worldCenterOfMass - center;
                float follow = 1f - math.exp(-grip * math.lerp(1f, 0.4f, math.saturate(math.length(arm) / 0.8f)));
                body.linearVelocity = math.lerp(body.linearVelocity, velocity + math.cross(spin, arm), follow);
            }

            return true;
        }
    }
}
