// Manchas de sangre (T12, en prueba). Todas en una sola llamada (Graphics.RenderPrimitives):
// cada instancia es un quad que se construye en el vértice a partir de un StructuredBuffer.
// La forma es procedural (sin textura): un charco irregular con gotas alrededor.
Shader "GranVia/BloodStain"
{
    Properties
    {
        _ColorCenter ("Centro", Color) = (0.20, 0.008, 0.010, 1)
        _ColorEdge ("Borde", Color) = (0.30, 0.016, 0.016, 1)
        _Opacity ("Opacidad", Range(0, 1)) = 0.96
        _GrowTime ("Segundos en extenderse", Float) = 1.6
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-50" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "BloodStain"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Stain
            {
                float3 position;
                float size;
                float3 normal;
                float spawnTime;
                float seed;
                float3 padding;
            };

            StructuredBuffer<Stain> _Stains;
            float _BloodTime;
            int _Head;
            int _Capacity;
            int _Full;

            float4 _CitySkyTop; // Cielo que se refleja (lo pone CityAtmosphere).
            float4 _CitySkyHorizon;

            CBUFFER_START(UnityPerMaterial)
                float4 _ColorCenter;
                float4 _ColorEdge;
                float _Opacity;
                float _GrowTime;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 data : TEXCOORD2; // seed, alpha, fog
                float3 positionWS : TEXCOORD3;
                nointerpolation float seed : TEXCOORD4; // Interpolada bailaba en los decimales y rompía las gotas en rayas.
            };

            Varyings Vert(uint vertexID : SV_VertexID, uint instanceID : SV_InstanceID)
            {
                static const float2 corners[6] =
                {
                    float2(-1, -1), float2(1, -1), float2(1, 1),
                    float2(-1, -1), float2(1, 1), float2(-1, 1)
                };

                Stain stain = _Stains[instanceID];
                float2 corner = corners[vertexID];

                // Base sobre el suelo (normal) con un giro al azar.
                float3 n = normalize(stain.normal);
                float3 helper = abs(n.y) < 0.99 ? float3(0, 1, 0) : float3(1, 0, 0);
                float3 t = normalize(cross(helper, n));
                float3 b = cross(n, t);
                float angle = stain.seed * 6.2831853;
                float s, c;
                sincos(angle, s, c);
                float3 axisX = t * c + b * s;
                float3 axisY = -t * s + b * c;

                // El charco se extiende al aparecer.
                float grow = saturate((_BloodTime - stain.spawnTime) / max(_GrowTime, 0.01));
                grow = 1.0 - (1.0 - grow) * (1.0 - grow);
                float size = stain.size * (0.25 + 0.75 * grow);

                float3 positionWS = stain.position + n * 0.025 + (axisX * corner.x + axisY * corner.y) * size;

                // Las más viejas se desvanecen cuando el anillo está a punto de reutilizarlas.
                float alpha = 1.0;
                if (_Full != 0)
                {
                    int age = (_Head - (int)instanceID - 1 + _Capacity) % _Capacity; // 0 = la más nueva
                    alpha = 1.0 - saturate((age - _Capacity * 0.9) / (_Capacity * 0.1));
                }

                Varyings output;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.uv = corner;
                output.positionWS = positionWS;
                output.seed = stain.seed;
                output.normalWS = n;
                output.data = float4(stain.seed, alpha, ComputeFogFactor(output.positionCS.z), 0);
                return output;
            }

            float Hash(float n)
            {
                return frac(sin(n) * 43758.5453);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float seed = input.seed * 97.0;
                float2 uv = input.uv;
                float r = length(uv);
                float a = atan2(uv.y, uv.x);

                // Borde irregular del charco.
                float edge = 0.62
                    + 0.09 * sin(a * 3.0 + seed)
                    + 0.05 * sin(a * 7.0 + seed * 1.7)
                    + 0.025 * sin(a * 13.0 + seed * 2.3);
                float pool = smoothstep(edge, edge - 0.04, r);

                // Unas gotas sueltas alrededor.
                float drops = 0.0;
                [unroll]
                for (int i = 0; i < 5; i++)
                {
                    float da = Hash(seed + i * 3.1) * 6.2831853;
                    float dr = 0.68 + 0.25 * Hash(seed + i * 5.7);
                    float radius = 0.025 + 0.05 * Hash(seed + i * 8.3);
                    float2 center = float2(cos(da), sin(da)) * dr;
                    drops = max(drops, smoothstep(radius, radius * 0.6, length(uv - center)));
                }

                float coverage = max(pool, drops);
                clip(coverage - 0.01);

                half3 albedo = lerp(_ColorCenter.rgb, _ColorEdge.rgb, saturate(r / max(edge, 0.01)));

                // Es un charco: oscuro de por sí, con el borde abombado y el cielo reflejado encima. Recibe la
                // sombra de árboles y edificios; sin ella parecía encenderse al atardecer.
                float bulge = pool * smoothstep(edge - 0.16, edge - 0.01, r);
                float3 outward = normalize(ddx(input.positionWS) * ddx(r) + ddy(input.positionWS) * ddy(r) + 1e-5);
                float3 normal = normalize(input.normalWS + outward * bulge * 0.3);
                float3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                Light mainLight = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                half3 sun = mainLight.color * mainLight.shadowAttenuation;
                half3 color = albedo * (sun * saturate(dot(normal, mainLight.direction)) * 0.55 + SampleSH(normal) * 0.6);

                float fresnel = 0.02 + 0.22 * pow(1.0 - saturate(dot(normal, view)), 5.0);
                float3 mirrored = reflect(-view, normal);
                half3 sky = lerp(_CitySkyHorizon.rgb, _CitySkyTop.rgb, pow(saturate(mirrored.y), 0.55));
                color += sky * fresnel * coverage * 0.7;
                color += sun * pow(saturate(dot(normal, normalize(view + mainLight.direction))), 220.0) * 0.5 * pool;

                color = MixFog(color, input.data.z);
                return half4(color, coverage * _Opacity * input.data.y);
            }
            ENDHLSL
        }
    }
}
