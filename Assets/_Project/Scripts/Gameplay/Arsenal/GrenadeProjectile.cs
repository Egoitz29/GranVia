using System;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>La granada en el aire: rebota con la física del mundo, deja brasas y estalla al acabarse la mecha.</summary>
    internal sealed class GrenadeProjectile : MonoBehaviour
    {
        private const float EmberInterval = 0.035f;

        private Action<Vector3> _exploded;
        private Action<float> _bounced;
        private WeaponEffects _effects;
        private float _fuse;
        private float _nextEmber;

        public void Launch(Vector3 velocity, float fuse, WeaponEffects effects, Action<Vector3> exploded, Action<float> bounced)
        {
            _fuse = fuse;
            _effects = effects;
            _exploded = exploded;
            _bounced = bounced;
            var sphere = gameObject.AddComponent<SphereCollider>();
            sphere.radius = 0.05f;
            sphere.sharedMaterial = new PhysicsMaterial { bounciness = 0.36f, dynamicFriction = 0.6f, staticFriction = 0.6f };
            var body = gameObject.AddComponent<Rigidbody>();
            body.mass = 0.5f;
            body.angularDamping = 1.5f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.linearVelocity = velocity;
            body.angularVelocity = UnityEngine.Random.insideUnitSphere * 14f;
        }

        private void Update()
        {
            _fuse -= Time.deltaTime;
            if (_fuse <= 0f || transform.position.y < -60f)
            {
                Vector3 position = transform.position;
                Destroy(gameObject);
                _exploded?.Invoke(position);
                return;
            }

            _nextEmber -= Time.deltaTime;
            if (_nextEmber <= 0f)
            {
                _nextEmber = EmberInterval;
                _effects.Ember(transform.position);
            }
        }

        private void OnCollisionEnter(Collision collision)
        {
            _bounced?.Invoke(collision.relativeVelocity.magnitude / 9f);
        }
    }
}
