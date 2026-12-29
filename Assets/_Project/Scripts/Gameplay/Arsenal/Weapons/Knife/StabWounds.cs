using System.Collections.Generic;
using GranVia.Crowd;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Las puñaladas del <see cref="Knife"/> en los cuerpos: un punto de la malla del muñeco (<see cref="SkinRaycast"/>)
    /// que va con él y echa sangre a latidos mientras cae, cada vez más flojo, y luego gotea. En el cuerpo no se dibuja
    /// ninguna marca.
    /// La puñalada que mata sangra más y más rato que las que se ensañan con el cuerpo.
    ///
    /// El muñeco aparece un instante después de la muerte, así que la herida se queda esperando hasta encontrarlo
    /// cerca del punto. Los muñecos vuelven a un pool para otros peatones: la herida se quita cuando el suyo se
    /// apaga, salta de sitio o pasa demasiado tiempo.
    /// </summary>
    internal sealed class StabWounds : MonoBehaviour
    {
        private const float SearchTime = 0.5f;
        private const float SearchRadius = 0.45f;
        private const float KillBleed = 4.5f;
        private const float BodyBleed = 2f;
        private const float Heartbeat = 0.42f;
        private const float WoundLife = 60f;
        private const int MaxWounds = 80;

        /// <summary>Si en este rato (s) no ha aparecido el muñeco, la sangre sale del punto del golpe.</summary>
        private const float BleedPatience = 0.1f;

        /// <summary>Desde cuánto antes del punto (m) se busca por dónde entra la hoja, y hasta cuánto después.</summary>
        private const float EntryBack = 0.45f;

        private const float EntryReach = 1f;

        private sealed class Pending
        {
            public Vector3 Point;
            public Vector3 Direction;
            public bool Kill;
            public float Since;
            public bool Bled;
            public System.Action<Transform> Found;
        }

        private sealed class Wound
        {
            public Transform Mark;
            public CrowdRagdoll Body;
            public Vector3 LocalNormal;
            public Vector3 LastPosition;
            public float Born;
            public float Bleed;
            public float NextPulse;
            public float NextDrip;
        }

        private static StabWounds _instance;
        private readonly List<Pending> _pending = new List<Pending>();
        private readonly List<Wound> _wounds = new List<Wound>();
        private readonly Collider[] _found = new Collider[16];

        /// <summary>
        /// Una puñalada en <paramref name="point"/>, entrando hacia <paramref name="direction"/>. La sangre y la tinta
        /// salen de donde la hoja toca de verdad el cuerpo; <paramref name="found"/> recibe ese punto, que va con él.
        /// </summary>
        public static void Open(Vector3 point, Vector3 direction, bool kill, System.Action<Transform> found = null)
        {
            if (_instance == null)
            {
                _instance = new GameObject("Puñaladas").AddComponent<StabWounds>();
            }

            _instance._pending.Add(new Pending { Point = point, Direction = direction.normalized, Kill = kill, Found = found });
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
            }
        }

        private void LateUpdate()
        {
            float now = Time.time;
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                Pending pending = _pending[i];
                pending.Since += Time.deltaTime;
                if (TryAttach(pending, now) || pending.Since > SearchTime)
                {
                    _pending.RemoveAt(i);
                }
                else if (pending.Since > BleedPatience)
                {
                    Bleed(pending, pending.Point, -pending.Direction);
                }
            }

            bool blood = BloodStains.Instance == null || BloodStains.Instance.BloodEnabled;
            for (int i = _wounds.Count - 1; i >= 0; i--)
            {
                Wound wound = _wounds[i];
                if (wound.Mark == null || wound.Body == null || !wound.Body.gameObject.activeInHierarchy || now - wound.Born > WoundLife
                    || (wound.Mark.position - wound.LastPosition).sqrMagnitude > 2.25f)
                {
                    Remove(i);
                    continue;
                }

                wound.LastPosition = wound.Mark.position;
                if (blood)
                {
                    Spurt(wound, now);
                }
            }
        }

        /// <summary>El primer golpe de sangre, una sola vez: hacia fuera de la herida.</summary>
        private static void Bleed(Pending pending, Vector3 wound, Vector3 normal)
        {
            BloodStains blood = BloodStains.Instance;
            if (pending.Bled || blood == null)
            {
                return;
            }

            pending.Bled = true;
            float amount = pending.Kill ? 4.5f : 2.4f;
            blood.Spray(wound, (normal + Vector3.up * 0.4f).normalized, amount);
            blood.Spray(wound, (normal + Vector3.down * 0.5f).normalized, amount * 0.7f);
            if (pending.Kill)
            {
                blood.SplashFrom(wound, normal);
                blood.SplashFrom(wound, normal);
            }
        }

        /// <summary>Por dónde entra la hoja en la malla del muñeco; si pasa de largo, se la lleva hacia <paramref name="piece"/>.</summary>
        private static bool TryEnter(CrowdRagdoll ragdoll, Collider piece, Pending pending, out Vector3 point, out Vector3 normal, out Transform bone)
        {
            point = normal = default;
            bone = null;
            Vector3 origin = pending.Point - pending.Direction * EntryBack;
            SkinnedMeshRenderer[] skins = ragdoll.GetComponentsInChildren<SkinnedMeshRenderer>();
            for (int attempt = 0; attempt < 2; attempt++)
            {
                Vector3 direction = attempt == 0 ? pending.Direction : (piece.bounds.center - origin).normalized;
                float distance = EntryReach;
                foreach (SkinnedMeshRenderer skin in skins)
                {
                    if (skin.sharedMesh != null
                        && SkinRaycast.Raycast(skin, origin, direction, ref distance, out Vector3 at, out Vector3 facing, out Transform owner))
                    {
                        point = at;
                        normal = facing;
                        bone = owner;
                    }
                }

                if (bone != null)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Busca el muñeco junto al punto y le pone la herida en la superficie del hueso más cercano.</summary>
        private bool TryAttach(Pending pending, float now)
        {
            int count = Physics.OverlapSphereNonAlloc(pending.Point, SearchRadius, _found, 1 << CrowdRagdoll.BodyLayer, QueryTriggerInteraction.Ignore);
            Collider best = null;
            Vector3 bestPoint = default;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                Collider piece = _found[i];
                var body = piece.attachedRigidbody != null ? piece.GetComponentInParent<CrowdRagdoll>() : null;
                if (body == null || !body.IsSimulating)
                {
                    continue;
                }

                Vector3 point = piece.ClosestPoint(pending.Point);
                float distance = (point - pending.Point).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestPoint = point;
                    best = piece;
                }
            }

            if (best == null)
            {
                return false;
            }

            // La herida mira hacia fuera del hueso, hacia quien apuñala (por donde entró la hoja).
            Vector3 normal = bestPoint - best.bounds.center;
            normal = normal.sqrMagnitude > 1e-6f ? normal.normalized : -pending.Direction;
            if (Vector3.Dot(normal, -pending.Direction) < -0.2f)
            {
                normal = -pending.Direction;
            }

            CrowdRagdoll ragdoll = best.GetComponentInParent<CrowdRagdoll>();
            Transform bone = best.transform;
            if (TryEnter(ragdoll, best, pending, out Vector3 entry, out Vector3 facing, out Transform owner))
            {
                bestPoint = entry;
                normal = facing;
                bone = owner;
            }

            var mark = new GameObject("Puñalada");
            mark.layer = best.gameObject.layer;
            mark.transform.SetParent(bone, false);
            mark.transform.SetPositionAndRotation(bestPoint, Quaternion.LookRotation(normal));

            if (pending.Kill)
            {
                // La tinta de la Muerte empieza en la herida, no en el punto del golpe (que queda por delante del pecho).
                ragdoll.AnchorInk(bone, bestPoint);
            }

            Bleed(pending, mark.transform.position, normal);
            pending.Found?.Invoke(mark.transform);
            if (_wounds.Count >= MaxWounds)
            {
                Remove(0);
            }

            _wounds.Add(new Wound
            {
                Mark = mark.transform,
                Body = ragdoll,
                LocalNormal = Vector3.forward,
                LastPosition = bestPoint,
                Born = now,
                Bleed = pending.Kill ? KillBleed : BodyBleed,
                NextPulse = now,
                NextDrip = now,
            });
            return true;
        }

        /// <summary>El chorro: a latidos, cada vez más flojo; entre latido y latido, y al acabar, gotea.</summary>
        private static void Spurt(Wound wound, float now)
        {
            float age = now - wound.Born;
            Vector3 normal = wound.Mark.TransformDirection(wound.LocalNormal).normalized;
            Vector3 mouth = wound.Mark.position + normal * 0.015f;
            BloodStains blood = BloodStains.Instance;
            if (blood == null)
            {
                return;
            }

            // La misma sangre que el resto de muertes: las gotas rojas de BloodStains, que manchan el suelo al caer.
            if (age < wound.Bleed && now >= wound.NextPulse)
            {
                float strength = 1f - age / wound.Bleed;
                wound.NextPulse = now + Heartbeat * Random.Range(0.85f, 1.15f);
                Vector3 jet = (normal + Vector3.up * 0.35f).normalized;
                int drops = 4 + Mathf.RoundToInt(8f * strength);
                Vector2 speed = new Vector2(1.6f, 4.2f) * (0.45f + 0.55f * strength);
                blood.Jet(mouth, jet, drops, speed, 0.18f, new Vector2(0.024f, 0.06f));

                // Otras tantas sin mancha: dan cuerpo al chorro sin gastar las del suelo, que son contadas.
                blood.Jet(mouth, jet, drops, speed, 0.12f, new Vector2(0.02f, 0.05f), false);
            }

            if (age < wound.Bleed + 6f && now >= wound.NextDrip)
            {
                wound.NextDrip = now + (age < wound.Bleed ? 0.09f : 0.4f);
                blood.Jet(mouth, normal, 1, new Vector2(0.1f, 0.5f), 0.5f, new Vector2(0.012f, 0.022f), Random.value < 0.35f);
            }
        }

        private void Remove(int index)
        {
            if (_wounds[index].Mark != null)
            {
                Destroy(_wounds[index].Mark.gameObject);
            }

            _wounds.RemoveAt(index);
        }
    }
}
