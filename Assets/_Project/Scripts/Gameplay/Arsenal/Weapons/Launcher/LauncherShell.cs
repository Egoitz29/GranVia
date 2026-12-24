using System;
using System.Collections.Generic;
using GranVia.Crowd;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La granada del lanzagranadas en el aire: vuela en arco (sin rebotar) dejando la pincelada de tinta de la granada
    /// de mano y unas brasas, y estalla en cuanto toca algo: el suelo, una pared, un cuerpo caído o un peatón. Si no
    /// toca nada en <see cref="LauncherMotion.shellFuse"/> segundos, estalla en el aire.
    /// </summary>
    internal sealed class LauncherShell : MonoBehaviour
    {
        private const float EmberInterval = 0.03f;

        private static readonly RaycastHit[] Hits = new RaycastHit[12];
        private static readonly List<CrowdCommands.RayHit> Agents = new List<CrowdCommands.RayHit>();

        private Vector3 _velocity;
        private float _gravity;
        private float _fuse;
        private float _nextEmber;
        private float _armed;
        private Transform _shooter;
        private WeaponEffects _effects;
        private Action<Vector3, bool> _exploded;

        /// <param name="shooter">Lo que no la para (el jugador que dispara).</param>
        /// <param name="exploded">Dónde estalla y si es en el suelo (con su onda de polvo).</param>
        /// <param name="unarmed">Segundos en los que atraviesa a la gente sin estallar (las que saltan de otra explosión).</param>
        public void Launch(Vector3 velocity, float gravity, float fuse, Transform shooter, WeaponEffects effects, Action<Vector3, bool> exploded, float unarmed = 0f)
        {
            _armed = unarmed;
            _velocity = velocity;
            _gravity = gravity;
            _fuse = fuse;
            _shooter = shooter;
            _effects = effects;
            _exploded = exploded;
            transform.rotation = Quaternion.LookRotation(velocity);
            GrenadeProjectile.AddInkTrail(gameObject, effects, 0.07f, 0.4f);
        }

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            if (deltaTime <= 0f)
            {
                return;
            }

            _fuse -= deltaTime;
            _armed -= deltaTime;
            Vector3 from = transform.position;
            _velocity += Physics.gravity * (_gravity * deltaTime);
            Vector3 step = _velocity * deltaTime;
            float distance = step.magnitude;
            if (_fuse <= 0f || from.y < -60f)
            {
                Explode(from, false);
                return;
            }

            if (distance > 1e-5f)
            {
                var ray = new Ray(from, step / distance);
                float solid = distance;
                bool hitSolid = false;
                Vector3 normal = Vector3.up;
                int count = Physics.RaycastNonAlloc(ray, Hits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                {
                    RaycastHit hit = Hits[i];
                    if (hit.distance < solid && (_shooter == null || !hit.transform.IsChildOf(_shooter)))
                    {
                        solid = hit.distance;
                        normal = hit.normal;
                        hitSolid = true;
                    }
                }

                RaycastHit falling = default;
                if (CrowdRagdollSystem.RaycastApart(ray, ref falling, solid))
                {
                    solid = falling.distance;
                    normal = falling.normal;
                    hitSolid = true;
                }

                CrowdCommands.PickAgentsAlongRay(ray, solid, Agents);
                if (Agents.Count > 0 && _armed <= 0f)
                {
                    Explode(Arsenal.IntoCrowd(ray.GetPoint(Agents[0].Distance), ray.direction), true);
                    return;
                }

                if (hitSolid)
                {
                    // En el suelo, la explosión de siempre; en una pared, separada un poco para que el fuego no se meta dentro.
                    bool grounded = normal.y > 0.7f;
                    Explode(grounded ? ray.GetPoint(solid) : ray.GetPoint(solid) + normal * 0.25f, grounded);
                    return;
                }

                transform.SetPositionAndRotation(from + step, Quaternion.LookRotation(_velocity));
            }

            _nextEmber -= deltaTime;
            if (_nextEmber <= 0f && _effects != null)
            {
                _nextEmber = EmberInterval;
                _effects.Ember(transform.position, 0.6f);
            }
        }

        private void Explode(Vector3 point, bool grounded)
        {
            Destroy(gameObject);
            Action<Vector3, bool> exploded = _exploded;
            _exploded = null;
            exploded?.Invoke(point, grounded);
        }
    }
}
