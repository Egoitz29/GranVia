// Manchas de sangre (T12; estilo B7). Todas en una sola llamada (Graphics.RenderPrimitives): cada instancia es
// un quad que se construye en el vértice a partir de un StructuredBuffer. La forma es procedural (sin textura) y
// de la familia de la tinta de la Muerte: un charco de borde limpio y ondulado, unas puntas que salen hacia fuera,
// gotas sueltas que van cayendo mientras se extiende y un cerco más oscuro donde la sangre se seca. Con los
// segundos el carmesí se va volviendo tinta (la ciudad se mancha de la Muerte). Luz en dos tonos como la calle:
// la sombra se tiñe con _CityShadowTint y el brillo es una mancha recortada, no un degradado.
Shader "GranVia/BloodStain"
{
    Properties
    {
        _ColorCenter ("Centro (fresca)", Color) = (0.478, 0.11, 0.102, 1)   // #7A1C1A
        _ColorEdge ("Cerco", Color) = (0.306, 0.071, 0.082, 1)             // #4E1215
        _ColorDry ("Seca: tinta parda", Color) = (0.165, 0.09, 0.09, 1)     // #2A1717
        _ColorInk ("Borde de tinta", Color) = (0.09, 0.067, 0.071, 1)      // #171112
        _Opacity ("Opacidad", Range(0, 1)) = 0.97
        _GrowTime ("Segundos en extenderse", Float) = 1.4
        _DryTime ("Segundos en secarse", Float) = 45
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
            float4 _CityShadowTint; // rgb: tinte de la sombra; a = 1 si está puesto.
            float _CityInk;

            CBUFFER_START(UnityPerMaterial)
                float4 _ColorCenter;
                float4 _ColorEdge;
                float4 _ColorDry;
                float4 _ColorInk;
                float _Opacity;
                float _GrowTime;
                float _DryTime;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 data : TEXCOORD2; // crecimiento, alfa, niebla, secado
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

                // El quad ya tiene el tamaño final: el charco crece dentro (en el fragmento), y las gotas de fuera
                // pueden caer antes de que llegue.
                float age = _BloodTime - stain.spawnTime;
                float grow = saturate(age / max(_GrowTime, 0.01));
                float3 positionWS = stain.position + n * 0.025 + (axisX * corner.x + axisY * corner.y) * stain.size;

                // Las más viejas se desvanecen cuando el anillo está a punto de reutilizarlas.
                float alpha = 1.0;
                if (_Full != 0)
                {
                    int ringAge = (_Head - (int)instanceID - 1 + _Capacity) % _Capacity; // 0 = la más nueva
                    alpha = 1.0 - saturate((ringAge - _Capacity * 0.9) / (_Capacity * 0.1));
                }

                Varyings output;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.uv = corner;
                output.positionWS = positionWS;
                output.seed = stain.seed;
                output.normalWS = n;
                output.data = float4(grow, alpha, ComputeFogFactor(output.positionCS.z), saturate(age / max(_DryTime, 1.0)));
                return output;
            }

            float Hash(float n)
            {
                return frac(sin(n) * 43758.5453);
            }

            // Paso limpio de un píxel de ancho.
            float Crisp(float value, float width)
            {
                return saturate(value / max(width, 1e-4) + 0.5);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float seed = input.seed * 97.0;
                float2 uv = input.uv;
                float r = length(uv);
                float a = atan2(uv.y, uv.x);
                float pixel = fwidth(r) * 0.9;

                // Se extiende deprisa y se asienta con un leve rebote.
                float grow = input.data.x;
                float spread = 1.0 - pow(1.0 - grow, 3.0);
                spread *= 1.0 + 0.05 * sin(grow * 3.14159);

                // Charco: borde ondulado y gordo, como una mancha de tinta.
                float edge = 0.5
                    + 0.08 * sin(a * 3.0 + seed)
                    + 0.045 * sin(a * 5.0 + seed * 1.7)
                    + 0.02 * sin(a * 11.0 + seed * 2.3);
                // Puntas: chorretones cortos que salen del charco y acaban en gota.
                float spikes = 0.0;
                [unroll]
                for (int k = 0; k < 5; k++)
                {
                    float direction = Hash(seed + k * 4.7) * 6.2831853;
                    float delta = abs(frac((a - direction) / 6.2831853 + 0.5) - 0.5) * 6.2831853;
                    spikes += (0.1 + 0.14 * Hash(seed + k * 2.9)) * exp(-delta * delta * 140.0);
                }
                edge = (edge + spikes) * (0.3 + 0.7 * spread);
                float poolDistance = edge - r;
                float pool = Crisp(poolDistance, pixel);

                // Gotas sueltas alrededor: cada una cae cuando el charco aún está creciendo.
                float drops = 0.0;
                [unroll]
                for (int i = 0; i < 6; i++)
                {
                    float da = Hash(seed + i * 3.1) * 6.2831853;
                    float dr = 0.64 + 0.3 * Hash(seed + i * 5.7);
                    float radius = (0.02 + 0.05 * Hash(seed + i * 8.3)) * (1.1 - 0.6 * (dr - 0.64) / 0.3);
                    float appear = saturate((grow - 0.05 - 0.12 * i / 6.0) * 6.0);
                    float2 center = float2(cos(da), sin(da)) * dr;
                    // Algo alargadas hacia fuera, como gotas que han volado.
                    float2 d = uv - center;
                    float2 outward = float2(cos(da), sin(da));
                    float along = dot(d, outward);
                    float side = dot(d, float2(-outward.y, outward.x));
                    float dist = length(float2(along * 0.65, side));
                    drops = max(drops, Crisp(radius * appear - dist, pixel));
                }

                float coverage = max(pool, drops);
                clip(coverage - 0.01);

                // Color: carmesí hundido en el centro, cerco más oscuro y un filo de tinta. Se seca hacia la tinta.
                float dry = smoothstep(0.0, 1.0, input.data.w);
                float rim = 1.0 - Crisp(poolDistance - 0.07, pixel);
                float inkLine = 1.0 - Crisp(poolDistance - 0.022, pixel);
                half3 fresh = lerp(_ColorCenter.rgb, _ColorEdge.rgb, rim * pool + drops * (1.0 - pool) * 0.6);
                half3 albedo = lerp(fresh, _ColorDry.rgb, dry * 0.85);
                albedo = lerp(albedo, _ColorInk.rgb, inkLine * pool * (0.55 + 0.35 * dry));
                albedo = lerp(albedo, _ColorInk.rgb, 0.35 * _CityInk * dry);

                // Es un charco abombado en el borde: la luz en dos tonos (como la calle) y el cielo reflejado.
                float bulge = pool * smoothstep(-0.16, -0.01, -poolDistance);
                float3 outward3 = normalize(ddx(input.positionWS) * ddx(r) + ddy(input.positionWS) * ddy(r) + 1e-5);
                float3 normal = normalize(input.normalWS + outward3 * bulge * 0.35);
                float3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                Light mainLight = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                float shadow = smoothstep(0.3, 0.7, mainLight.shadowAttenuation);
                float lit = smoothstep(-0.12, 0.12, dot(input.normalWS, mainLight.direction) - 0.04) * shadow;
                float3 tint = _CityShadowTint.a > 0 ? _CityShadowTint.rgb : float3(0.71, 0.64, 0.93);
                half3 ambient = SampleSH(input.normalWS) * 0.75;
                half3 color = albedo * (mainLight.color * lit * 0.62 + ambient * lerp(tint, 1.0, lit));

                // Reflejo del cielo solo al rasante, y un brillo recortado: una mancha limpia en el lado de la luz.
                float wet = (1.0 - dry * 0.8) * pool;
                float fresnel = 0.03 + 0.25 * pow(1.0 - saturate(dot(normal, view)), 5.0);
                float3 mirrored = reflect(-view, normal);
                half3 sky = lerp(_CitySkyHorizon.rgb, _CitySkyTop.rgb, pow(saturate(mirrored.y), 0.55));
                color += sky * fresnel * wet * 0.7;
                float spec = pow(saturate(dot(normal, normalize(view + mainLight.direction))), 120.0);
                color += mainLight.color * smoothstep(0.35, 0.5, spec) * 0.55 * wet * lit;

                color = MixFog(color, input.data.z);
                return half4(color, coverage * _Opacity * input.data.y);
            }
            ENDHLSL
        }
    }
}
