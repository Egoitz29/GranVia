using System;
using GranVia.Crowd;
using UnityEngine;
using UnityEngine.Rendering;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La granada en el aire: rebota con la física del mundo, deja una pincelada de tinta con filo de brasa y
    /// chispas (que laten más deprisa cuando se acaba la mecha) y estalla al acabarse la mecha.
    /// </summary>
    internal sealed class GrenadeProjectile : MonoBehaviour
    {
        private const float EmberInterval = 0.035f;

        private Action<Vector3> _exploded;
        private Action<float> _bounced;
        private WeaponEffects _effects;
        private float _fuse;
        private float _fuseTotal;
        private float _nextEmber;

        public void Launch(Vector3 velocity, float fuse, WeaponEffects effects, Action<Vector3> exploded, Action<float> bounced)
        {
            _fuse = fuse;
            _fuseTotal = Mathf.Max(fuse, 0.01f);
            _effects = effects;
            _exploded = exploded;
            _bounced = bounced;
            var sphere = gameObject.AddComponent<SphereCollider>();
            sphere.radius = 0.05f;
            sphere.excludeLayers = 1 << CrowdRagdoll.BodyLayer; // Los muertos no estorban: no rebota en ellos.
            sphere.sharedMaterial = new PhysicsMaterial { bounciness = 0.36f, dynamicFriction = 0.6f, staticFriction = 0.6f };
            var body = gameObject.AddComponent<Rigidbody>();
            body.mass = 0.5f;
            body.angularDamping = 1.5f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.linearVelocity = velocity;
            body.angularVelocity = UnityEngine.Random.insideUnitSphere * 14f;
            AddInkTrail(gameObject, _effects, 0.085f);
        }

        /// <summary>
        /// Pincelada de tinta que se seca por la cola (el alfa del material pintado come la forma). También la lleva la
        /// granada del lanzagranadas (<see cref="LauncherShell"/>).
        /// </summary>
        internal static void AddInkTrail(GameObject target, WeaponEffects effects, float width, float time = 0.32f)
        {
            if (effects == null || effects.InkTrailMaterial == null)
            {
                return;
            }

            var trail = target.AddComponent<TrailRenderer>();
            trail.sharedMaterial = effects.InkTrailMaterial;
            trail.time = time;
            trail.minVertexDistance = 0.04f;
            trail.widthMultiplier = width;
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.6f, 0.55f), new Keyframe(1f, 0.1f));
            trail.textureMode = LineTextureMode.Stretch;
            trail.numCapVertices = 2;
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.receiveShadows = false;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(InkFx.Ink, 0f), new GradientColorKey(InkFx.InkBrown, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0.15f, 1f) });
            trail.colorGradient = gradient;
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
                _effects.Ember(transform.position, 1f - _fuse / _fuseTotal);
            }
        }

        private void OnCollisionEnter(Collision collision)
        {
            _bounced?.Invoke(collision.relativeVelocity.magnitude / 9f);
        }
    }
}
