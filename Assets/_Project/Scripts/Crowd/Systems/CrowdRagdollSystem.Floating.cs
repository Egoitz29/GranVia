using System.Collections.Generic;
using System.Text;
using GranVia.Core;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace GranVia.Crowd
{
    /// <summary>
    /// Pruebas (orden «flotan» de DevCapture): cuántos cuerpos se quedan en el aire, al soltar la física y al ceder su
    /// ragdoll. Apagado no hace nada.
    /// </summary>
    public partial class CrowdRagdollSystem
    {
        /// <summary>Separación (m) del suelo a partir de la que un cuerpo quieto cuenta como en el aire.</summary>
        private const float FloatingGap = 0.12f;

        /// <summary>Medir los cuerpos que se paran (gasta rayos: solo en pruebas).</summary>
        public static bool MeasureFloating { get; set; }

        private int _heldCount;
        private int _heldFloating;
        private int _heldMoving;
        private float _heldWorst;
        private readonly List<string> _heldSamples = new List<string>();

        /// <summary>Al quitarle la física: cada trozo suelto del cuerpo tiene que tener algo pegado al suelo.</summary>
        private void MeasureHold(Slot slot, bool confirmed)
        {
            Rigidbody[] bodies = slot.Ragdoll.Bodies;
            var group = new Dictionary<Rigidbody, Rigidbody>();
            Rigidbody Root(Rigidbody body)
            {
                while (group[body] != body)
                {
                    body = group[body];
                }

                return body;
            }

            foreach (Rigidbody body in bodies)
            {
                group[body] = body;
            }

            foreach (Rigidbody body in bodies)
            {
                foreach (Joint joint in body.GetComponents<Joint>())
                {
                    if (joint.connectedBody != null && group.ContainsKey(joint.connectedBody))
                    {
                        group[Root(body)] = Root(joint.connectedBody);
                    }
                }
            }

            var gaps = new Dictionary<Rigidbody, float>();
            foreach (Rigidbody body in bodies)
            {
                float gap = float.PositiveInfinity;
                foreach (Collider piece in body.GetComponentsInChildren<Collider>())
                {
                    if (piece.enabled && piece.attachedRigidbody == body)
                    {
                        Vector3 center = piece.bounds.center;
                        gap = Physics.Raycast(center + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit, 50f,
                            ~(1 << CrowdRagdoll.BodyLayer), QueryTriggerInteraction.Ignore)
                            ? Mathf.Min(gap, piece.bounds.min.y - hit.point.y) : gap;
                    }
                }

                Rigidbody root = Root(body);
                gaps[root] = gaps.TryGetValue(root, out float lowest) ? Mathf.Min(lowest, gap) : gap;
            }

            float worst = 0f;
            foreach (float gap in gaps.Values)
            {
                worst = float.IsInfinity(gap) ? worst : Mathf.Max(worst, gap);
            }

            float speed = slot.Ragdoll.MaxSpeed();
            _heldCount++;
            _heldMoving += speed > 1f ? 1 : 0;
            if (worst > FloatingGap)
            {
                _heldFloating++;
                _heldWorst = Mathf.Max(_heldWorst, worst);
                if (_heldSamples.Count < 12)
                {
                    _heldSamples.Add($"{worst:0.00} m a {speed:0.0} m/s, {slot.SimulationTime:0.0} s, roto {slot.Ragdoll.IsBroken}, "
                        + $"reposo {confirmed}, en {slot.Ragdoll.Hips.position}");
                }
            }
        }

        /// <summary>Lo medido desde la última vez, y las mallas tumbadas que no están a la altura de su suelo.</summary>
        public string ReportFloating()
        {
            var text = new StringBuilder();
            text.Append($"parados {_heldCount}: en el aire {_heldFloating} (peor {_heldWorst:0.00} m), aún moviéndose {_heldMoving}; ");
            ref WalkableHeightField street = ref SystemAPI.GetSingleton<CrowdEnvironment>().HeightField.Value;
            using NativeArray<LocalTransform> lying = _lyingQuery.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            int yielded = 0, above = 0, below = 0;
            float highest = 0f, lowest = 0f;
            float3 where = default;
            using NativeArray<AgentDeath> deaths = _lyingQuery.ToComponentDataArray<AgentDeath>(Allocator.Temp);
            for (int i = 0; i < lying.Length; i++)
            {
                LocalTransform body = lying[i];
                int clip = math.clamp(deaths[i].DeathClip, 0, math.max(_lying.Count - 1, 0));
                if (deaths[i].Elapsed < 999f || _lying.Count == 0)
                {
                    continue; // No cedió ningún ragdoll: cayó con la animación horneada.
                }

                yielded++;
                float3 center = body.TransformPoint(_lying.Center(clip)); // A la altura del suelo de su animación.
                float gap = center.y - street.SampleHeight(center.xz);
                above += gap > FloatingGap ? 1 : 0;
                below += gap < -FloatingGap ? 1 : 0;
                where = gap > highest ? center : where;
                highest = math.max(highest, gap);
                lowest = math.min(lowest, gap);
            }

            text.Append($"enteros tal como cayeron {Corpses.WholeCount}; tumbados sin ragdoll {yielded}: en el aire {above} (peor {highest:0.00} m en {where}), hundidos {below} (peor {lowest:0.00} m)");
            foreach (string sample in _heldSamples)
            {
                text.Append("\n    ").Append(sample);
            }

            _heldCount = _heldFloating = _heldMoving = 0;
            _heldWorst = 0f;
            _heldSamples.Clear();
            return text.ToString();
        }
    }
}
