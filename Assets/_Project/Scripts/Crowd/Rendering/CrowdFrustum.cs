using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace GranVia.Crowd
{
    /// <summary>
    /// Lo que se ve desde una cámara, o lo que da sombra en cada cascada de una luz. Hace las mismas cuentas que
    /// Entities Graphics (EntitiesGraphicsCulling.cs), para que se dibuje exactamente lo mismo.
    /// </summary>
    public struct CrowdFrustum
    {
        private const int MaxSplits = 8;

        /// <summary>Cuatro planos a la vez.</summary>
        private struct Planes4
        {
            public float4 Xs;
            public float4 Ys;
            public float4 Zs;
            public float4 Distances;
        }

        private FixedList4096Bytes<Planes4> _planes;
        private FixedList64Bytes<int> _ends; // Por cascada, dónde acaban sus planos en _planes.

        // Solo sombras con cascadas esféricas: cada una es una esfera y basta con que quien da sombra la pueda alcanzar.
        private bool _spheres;
        private float4 _centerX, _centerY, _centerZ;
        private float4 _lightCenterX, _lightCenterY, _lightCenterZ;
        private float4 _radius, _coreRadius;
        private float3 _lightX, _lightY, _lightZ;
        private FixedList512Bytes<Plane> _receivers;

        public CrowdFrustum(in BatchCullingContext context, ShadowProjection shadowProjection)
        {
            this = default;
            NativeArray<Plane> planes = context.cullingPlanes;
            NativeArray<CullingSplit> splits = context.cullingSplits;

            // En las sombras, también los planos de lo que ve la cámara que dan la espalda a la luz: más allá de ellos, la
            // sombra no cae en nada que se vea.
            var facingAway = new FixedList512Bytes<Plane>();
            if (context.viewType == BatchCullingViewType.Light)
            {
                bool parallel = context.projectionType == BatchCullingProjectionType.Orthographic;
                float3 lightDirection = ((float4)context.localToWorldMatrix.GetColumn(2)).xyz;
                Vector3 lightPosition = context.localToWorldMatrix.GetPosition();
                for (int i = 0; i < context.receiverPlaneCount; i++)
                {
                    Plane plane = planes[context.receiverPlaneOffset + i];
                    _receivers.Add(plane);
                    if (parallel ? math.dot(plane.normal, lightDirection) < -1e-12f : plane.GetSide(lightPosition))
                    {
                        facingAway.Add(plane);
                    }
                }
            }

            bool allSpheres = context.viewType == BatchCullingViewType.Light
                && shadowProjection == ShadowProjection.StableFit && splits.Length <= 4;
            for (int i = 0; i < math.min(splits.Length, MaxSplits); i++)
            {
                CullingSplit split = splits[i];
                int count = split.cullingPlaneCount + facingAway.Length;
                for (int first = 0; first < count; first += 4)
                {
                    var packet = new Planes4 { Xs = new float4(1f, 1f, 1f, 1f), Distances = 1e9f }; // De relleno: planos que no quitan nada.
                    for (int k = first; k < math.min(first + 4, count); k++)
                    {
                        Plane plane = k < split.cullingPlaneCount ? planes[split.cullingPlaneOffset + k] : facingAway[k - split.cullingPlaneCount];
                        packet.Xs[k - first] = plane.normal.x;
                        packet.Ys[k - first] = plane.normal.y;
                        packet.Zs[k - first] = plane.normal.z;
                        packet.Distances[k - first] = plane.distance;
                    }

                    _planes.Add(packet);
                }

                _ends.Add(_planes.Length);
                allSpheres &= split.sphereRadius > 0f;
            }

            if (!allSpheres)
            {
                return;
            }

            _spheres = true;
            _centerX = _centerY = _centerZ = _lightCenterX = _lightCenterY = _lightCenterZ = float.PositiveInfinity;
            _lightX = ((float4)context.localToWorldMatrix.GetColumn(0)).xyz;
            _lightY = ((float4)context.localToWorldMatrix.GetColumn(1)).xyz;
            _lightZ = ((float4)context.localToWorldMatrix.GetColumn(2)).xyz;
            for (int i = 0; i < splits.Length; i++)
            {
                CullingSplit split = splits[i];
                float3 center = split.sphereCenter;
                _centerX[i] = center.x;
                _centerY[i] = center.y;
                _centerZ[i] = center.z;
                _lightCenterX[i] = math.dot(center, _lightX);
                _lightCenterY[i] = math.dot(center, _lightY);
                _lightCenterZ[i] = math.dot(center, _lightZ);
                _radius[i] = split.sphereRadius;
                _coreRadius[i] = split.sphereRadius * split.cascadeBlendCullingFactor;
            }
        }

        /// <summary>En qué cascadas está (un bit por cada una; en una cámara, solo el primero). 0 = no se ve.</summary>
        public readonly int Test(float3 center, float3 extents)
        {
            int mask = 0, packet = 0;
            for (int split = 0; split < _ends.Length; split++)
            {
                bool4 outside = false;
                for (; packet < _ends[split]; packet++)
                {
                    Planes4 planes = _planes[packet];
                    float4 distance = planes.Xs * center.x + planes.Ys * center.y + planes.Zs * center.z + planes.Distances;
                    float4 reach = math.abs(planes.Xs) * extents.x + math.abs(planes.Ys) * extents.y + math.abs(planes.Zs) * extents.z;
                    outside |= distance + reach <= 0f;
                }

                mask |= math.any(outside) ? 0 : 1 << split;
            }

            return _spheres && mask != 0 ? mask & TestSpheres(center, math.length(extents)) : mask;
        }

        /// <summary>Las cascadas a las que puede llegar su sombra. Si cae entera dentro de una, las siguientes sobran.</summary>
        private readonly int TestSpheres(float3 center, float radius)
        {
            float4 reach = radius + _radius;
            float4 reachSquared = reach * reach;
            float4 acrossX = math.dot(center, _lightX) - _lightCenterX;
            float4 acrossY = math.dot(center, _lightY) - _lightCenterY;
            float4 acrossSquared = acrossX * acrossX + acrossY * acrossY;
            bool4 touches = acrossSquared <= reachSquared
                & math.dot(center, _lightZ) <= _lightCenterZ + math.sqrt(reachSquared - acrossSquared);

            float3 end = center + ShadowLength(center, radius) * _lightZ;
            bool4 covers = Contains(center, radius) & Contains(end, radius);
            int upTo = math.any(covers) ? (2 << math.tzcnt(math.bitmask(covers))) - 1 : 0b1111;
            return math.bitmask(touches) & upTo;
        }

        private readonly bool4 Contains(float3 center, float radius)
        {
            float4 x = _centerX - center.x, y = _centerY - center.y, z = _centerZ - center.z;
            float4 room = _coreRadius - radius;
            return radius < _coreRadius & x * x + y * y + z * z < room * room;
        }

        /// <summary>Hasta dónde puede llegar su sombra dentro de lo que ve la cámara.</summary>
        private readonly float ShadowLength(float3 center, float radius)
        {
            int nearest = -1;
            float length = float.PositiveInfinity;
            for (int i = 0; i < _receivers.Length; i++)
            {
                Plane plane = _receivers[i];
                float toward = math.dot(_lightZ, plane.normal);
                if (toward > 0f || Mathf.Approximately(toward, 0f))
                {
                    continue;
                }

                float distance = (-math.dot(center, plane.normal) - plane.distance) / toward;
                if (distance > 0f && distance < length)
                {
                    length = distance;
                    nearest = i;
                }
            }

            if (nearest < 0)
            {
                return 0f;
            }

            float sin = math.abs(_receivers[nearest].GetDistanceToPoint(center)) / (length + 0.0001f);
            float tan = sin / math.sqrt(1f - sin * sin);
            return length + radius / (tan + 0.0001f);
        }
    }
}
