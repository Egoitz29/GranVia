// Gotas de sangre facetadas. Todas en una sola llamada (Graphics.RenderPrimitives): cada instancia es un icosaedro
// deforme que se construye en el vértice. El vuelo es una parábola que depende solo del tiempo, así que la CPU no
// las mueve: al nacer ya se sabe cuándo y dónde caen (BloodStains deja ahí su mancha).
Shader "GranVia/BloodDrop"
{
    Properties
    {
        _ColorLight ("Cara clara", Color) = (0.86, 0.10, 0.08, 1)
        _ColorDeep ("Cara oscura", Color) = (0.66, 0.055, 0.055, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Transparent-40" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "BloodDrop"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #pragma multi_compile_fog
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "BloodLight.hlsl"

            struct Drop
            {
                float3 start;
                float size;
                float3 velocity;
                float spawnTime;
                float flightTime;
                float seed;
                float gravity;
                float padding;
            };

            StructuredBuffer<Drop> _Drops;
            float _BloodTime;

            CBUFFER_START(UnityPerMaterial)
                float4 _ColorLight;
                float4 _ColorDeep;
            CBUFFER_END

            static const float3 Corners[12] =
            {
                float3(-0.526, 0.851, 0), float3(0.526, 0.851, 0), float3(-0.526, -0.851, 0), float3(0.526, -0.851, 0),
                float3(0, -0.526, 0.851), float3(0, 0.526, 0.851), float3(0, -0.526, -0.851), float3(0, 0.526, -0.851),
                float3(0.851, 0, -0.526), float3(0.851, 0, 0.526), float3(-0.851, 0, -0.526), float3(-0.851, 0, 0.526)
            };

            static const uint3 Faces[20] =
            {
                uint3(0, 11, 5), uint3(0, 5, 1), uint3(0, 1, 7), uint3(0, 7, 10), uint3(0, 10, 11),
                uint3(1, 5, 9), uint3(5, 11, 4), uint3(11, 10, 2), uint3(10, 7, 6), uint3(7, 1, 8),
                uint3(3, 9, 4), uint3(3, 4, 2), uint3(3, 2, 6), uint3(3, 6, 8), uint3(3, 8, 9),
                uint3(4, 9, 5), uint3(2, 4, 11), uint3(6, 2, 10), uint3(8, 6, 7), uint3(9, 8, 1)
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                nointerpolation float3 normalWS : TEXCOORD1;
                nointerpolation float tone : TEXCOORD2;
                float fog : TEXCOORD3;
            };

            // Esquina de la gota: bulto irregular, estirado en la dirección del vuelo y con la cola más fina.
            float3 Corner(uint index, float seed, float stretch)
            {
                float3 p = Corners[index] * (0.75 + 0.5 * BloodHash(seed * 91.7 + index * 3.7));
                float tail = saturate(-p.z) * saturate(stretch - 1.0);
                p.xy *= 1.0 - 0.6 * tail;
                p.z *= stretch;
                return p;
            }

            Varyings Vert(uint vertexID : SV_VertexID, uint instanceID : SV_InstanceID)
            {
                Varyings output = (Varyings)0;
                Drop drop = _Drops[instanceID];
                float age = _BloodTime - drop.spawnTime;
                if (age < 0.0 || age > drop.flightTime)
                {
                    output.positionCS = float4(2, 2, 2, 1); // Aún no ha salido o ya ha caído: fuera de la pantalla.
                    return output;
                }

                float3 velocity = drop.velocity - float3(0, drop.gravity * age, 0);
                float3 center = drop.start + drop.velocity * age - float3(0, 0.5 * drop.gravity * age * age, 0);
                float speed = length(velocity);
                float3 forward = velocity / max(speed, 0.01);
                float3 side = normalize(cross(abs(forward.y) < 0.95 ? float3(0, 1, 0) : float3(1, 0, 0), forward));
                float3 up = cross(forward, side);
                float stretch = 1.0 + min(speed * 0.09, 0.8);

                // Pegadas a la cámara encogen, para no tapar la pantalla al matar a bocajarro.
                float nearby = clamp((distance(center, _WorldSpaceCameraPos) - 0.4) / 2.6, 0.0, 1.0);

                uint face = vertexID / 3;
                uint3 corners = Faces[face];
                float3 a = Corner(corners.x, drop.seed, stretch);
                float3 b = Corner(corners.y, drop.seed, stretch);
                float3 c = Corner(corners.z, drop.seed, stretch);
                float3 normal = normalize(cross(b - a, c - a));
                normal *= dot(normal, a + b + c) < 0.0 ? -1.0 : 1.0;
                float3 local = (vertexID % 3 == 0 ? a : vertexID % 3 == 1 ? b : c) * drop.size * saturate(age * 14.0 + 0.3) * nearby;

                output.positionWS = center + side * local.x + up * local.y + forward * local.z;
                output.normalWS = side * normal.x + up * normal.y + forward * normal.z;
                output.tone = BloodHash(drop.seed * 37.1 + face * 1.9);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half3 albedo = lerp(_ColorDeep.rgb, _ColorLight.rgb, input.tone);
                half3 color = BloodLight(albedo, input.positionWS, input.normalWS, input.positionCS);
                return half4(MixFog(color, input.fog), 1);
            }
            ENDHLSL
        }
    }
}
