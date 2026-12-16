// Fachadas low poly: un color liso por pieza. Los mismos materiales en el alfa del vértice que Facade.
// Los cristales son planos, con un brillo en diagonal, y de noche se encienden; cada uno se apaga cuando la
// ciudad pierde a su vecino (_CityAlive), con la misma cuenta que en Facade.
Shader "GranVia/City/Facade Toon"
{
    Properties
    {
        [NoScaleOffset] _Signs("Rótulos", 2D) = "black" {}
        _RoofTint("Tejados", Color) = (0.50, 0.50, 0.66, 1)
        _WindowGlow("Brillo de ventanas", Float) = 1.3
        _SignGlow("Brillo de rótulos", Float) = 1.2
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _RoofTint;
            float _WindowGlow, _SignGlow;
        CBUFFER_END
        TEXTURE2D(_Signs); SAMPLER(sampler_Signs);
        #include "CityCore.hlsl"

        // Los mismos números que FacadeMaterial en C#.
        #define M_WALL 0
        #define M_STONE 1
        #define M_IRON 2
        #define M_ROOF 3
        #define M_WINDOW 4
        #define M_SHOP 5
        #define M_SIGN 6
        #define M_AWNING 7
        #define M_RAIL 8
        #define M_CLOCK 9
        #define M_NEON 10
        #define M_GOLD 11

        int FacadeMaterial(CityVaryings input) { return (int)round(input.color.a * 15.0); }

        // Barandilla: pocos barrotes y gordos (el pasamanos es geometría).
        float FacadeCoverage(CityVaryings input)
        {
            float2 uv = input.uv; // Metros a lo largo; 0..1 en altura.
            float w = max(fwidth(uv.x), 1e-4);
            if (FacadeMaterial(input) != M_RAIL) return 1;
            float x = abs(frac(uv.x / 0.36) - 0.5) * 0.36;
            float bars = lerp(0.22, saturate((0.04 - x) / w + 0.5), saturate(0.16 / w - 0.3));
            return saturate(max(bars, step(uv.y, 0.09)));
        }
        void FacadeClip(CityVaryings input)
        {
            clip(FacadeCoverage(input) - lerp(0.08, 0.92, InterleavedGradientNoise(input.positionCS.xy, 0)));
        }
        #define CITY_CLIP(input) FacadeClip(input)
        #include "CityPasses.hlsl"

        float4 FacadeShade(CityVaryings input)
        {
            int material = FacadeMaterial(input);
            float3 tint = input.color.rgb;
            float3 N = normalize(input.normalWS);

            SurfaceData surface = (SurfaceData)0;
            surface.alpha = 1;
            surface.occlusion = 1;
            surface.smoothness = 0.05;
            surface.normalTS = float3(0, 0, 1);
            surface.albedo = tint;

            // Fuera de las ramas (las derivadas lo piden).
            float2 uvDx = ddx(input.uv), uvDy = ddy(input.uv);
            float2 meters = input.uv * input.uv1.yz;
            float2 metersW = fwidth(meters) + 1e-4;
            float stripeW = fwidth(input.uv.x) + 1e-4;

            [branch] if (material == M_GOLD)
            {
                surface.smoothness = 0.35;
                surface.emission = tint * (0.08 + 0.25 * _CityNight * _CityAlive);
            }
            else if (material == M_ROOF)
            {
                surface.albedo = tint * _RoofTint.rgb;
            }
            else if (material == M_STONE)
            {
                surface.albedo = tint * 0.88; // Las molduras claras se quemaban al sol.
            }
            else if (material == M_AWNING)
            {
                float stripe = saturate((abs(frac(input.uv.x / 1.0) - 0.5) - 0.25) / stripeW + 0.5);
                surface.albedo = lerp(float3(0.92, 0.88, 0.78), tint * 1.25, stripe);
                Light sun = GetMainLight();
                surface.emission = surface.albedo * (sun.color * 0.10 * saturate(sun.direction.y) + float3(1, 0.7, 0.4) * 0.12 * _CityNight * _CityAlive);
            }
            else if (material == M_SIGN || material == M_NEON)
            {
                float3 c = SAMPLE_TEXTURE2D_GRAD(_Signs, sampler_Signs, input.uv, uvDx, uvDy).rgb;
                float on = step(input.uv1.x, _CityAlive * 0.98);
                if (material == M_SIGN)
                {
                    surface.albedo = c;
                    surface.emission = c * (0.03 + on * _CityNight * _SignGlow);
                }
                else
                {
                    // Cuando queda poca gente, el neón falla.
                    float flicker = lerp(step(0.35, frac(sin(floor(_Time.y * 11.0 + input.uv1.x * 50.0)) * 437.5)), 1, saturate(_CityAlive * 2.5 - 0.2));
                    surface.albedo = float3(0.03, 0.03, 0.045) + c * 0.12;
                    surface.emission = c * c * (0.18 + 4.5 * _CityNight * on * flicker);
                }
            }
            else if (material == M_CLOCK)
            {
                float2 q = input.uv * 2 - 1;
                float r = length(q), a = atan2(q.x, q.y);
                float hour = _CityClock * 12.0;
                float ha = hour * 0.5236, ma = frac(hour) * 6.2832;
                float marks = step(abs(frac(a / 1.5708 + 0.5) - 0.5) * 1.5708 * r, 0.06) * step(0.66, r) * step(r, 0.9);
                marks = max(marks, step(abs(frac(a / 0.5236 + 0.5) - 0.5) * 0.5236 * r, 0.03) * step(0.76, r) * step(r, 0.9));
                float2 hd = float2(sin(ha), cos(ha)), md = float2(sin(ma), cos(ma));
                float hh = dot(q, hd), mm = dot(q, md);
                float hand = step(abs(dot(q, float2(hd.y, -hd.x))), 0.07) * step(-0.12, hh) * step(hh, 0.5);
                hand = max(hand, step(abs(dot(q, float2(md.y, -md.x))), 0.045) * step(-0.16, mm) * step(mm, 0.8));
                float ink = saturate(max(max(marks, hand), step(0.94, r)) + step(r, 0.09));
                float3 face = lerp(float3(0.95, 0.90, 0.76), float3(1.0, 0.25, 0.12), smoothstep(0.5, 1.0, _CityClock));
                surface.albedo = lerp(face, 0.02, ink);
                surface.emission = face * (1 - ink) * (0.25 + 2.6 * _CityNight);
            }
            else if (material == M_WINDOW || material == M_SHOP)
            {
                bool shop = material == M_SHOP;
                float seed = input.uv1.x;
                float2 size = input.uv1.yz;
                float2 uv = input.uv;

                // Carpintería gruesa: marco, montante y travesaño.
                float2 edge = min(meters, size - meters);
                float bar = min(edge.x, edge.y);
                if (!shop)
                {
                    bar = min(bar, min(abs(meters.x - size.x * 0.5) + 0.05, abs(meters.y - size.y * 0.66) + 0.05));
                }

                float isFrame = saturate(((shop ? 0.12 : 0.11) - bar) / max(metersW.x, metersW.y) + 0.5);

                // Encendida: solo si sigue vivo quien vive ahí; unas pocas no se encienden nunca.
                float turnOn = saturate((_CityNight - 0.55 * frac(seed * 5.3)) * 6.0);
                float lit = step(seed, _CityAlive * 0.98) * turnOn * (shop ? 1 : step(0.22, frac(seed * 91.7)));
                float3 lampColor = lerp(float3(1.0, 0.50, 0.16), float3(1.0, 0.72, 0.34), frac(seed * 43.1)) * 0.8;
                if (!shop && frac(seed * 23.9) > 0.93)
                {
                    lampColor = float3(0.35, 0.55, 1.0) * (0.75 + 0.25 * sin(_Time.y * 7.0 + seed * 90.0)); // Una tele.
                }

                float day = dot(_CitySkyHorizon.rgb, 0.333);
                float3 glass = lerp(_CitySkyHorizon.rgb * 0.30, _CitySkyTop.rgb, 0.55) * 0.55 + 0.012;
                glass *= 0.85 + 0.3 * frac(seed * 17.3);

                // Brillo de dibujo: dos franjas en diagonal.
                float diagonal = meters.x * 0.75 + meters.y - size.y * (0.55 + 0.5 * frac(seed * 71.0));
                float diagonalW = metersW.x + metersW.y;
                float glint = saturate((0.20 - abs(diagonal)) / diagonalW + 0.5);
                glint = max(glint, saturate((0.06 - abs(diagonal - 0.42)) / diagonalW + 0.5));
                glass = lerp(glass, _CitySkyHorizon.rgb * 0.75, glint * 0.5 * (1 - lit));
                glass = lerp(glass, lampColor * _WindowGlow * (shop ? 1.1 : 1.0), lit);

                float3 inside = 0;
                float covered = 0;
                if (shop)
                {
                    // Género: bultos de colores sobre un estante.
                    float2 cell = floor(float2(meters.x / 0.75, 0.0));
                    float h = CityHash(cell + floor(seed * 777.0));
                    float x = abs(frac(meters.x / 0.75) - 0.5) * 0.75;
                    float tall = 0.35 + 0.75 * frac(h * 9.1);
                    covered = step(x, 0.18 + 0.12 * h) * step(meters.y, 0.45 + tall);
                    covered = max(covered, step(meters.y, 0.45));
                    inside = 0.5 + 0.5 * cos(6.2832 * (h * 3.0 + float3(0.0, 0.35, 0.62)));
                    inside = lerp(inside, tint, 0.5) * (meters.y < 0.45 ? 0.25 : 0.6);
                }
                else if (frac(seed * 29.1) < 0.3)
                {
                    // Persiana a medio bajar.
                    covered = step(1 - (0.25 + 0.6 * frac(seed * 53.0)), uv.y);
                    inside = lerp(float3(0.20, 0.36, 0.28), float3(0.62, 0.50, 0.34), step(0.5, frac(seed * 3.3)));
                    lit *= 1 - 0.9 * covered;
                }
                else if (frac(seed * 61.3) > 0.45)
                {
                    // Cortinas recogidas a los lados.
                    covered = step(min(uv.x, 1 - uv.x), 0.10 + 0.24 * uv.y);
                    inside = float3(0.86, 0.80, 0.68);
                }

                float3 insideLight = inside * (0.45 * day + 0.02) + inside * lampColor * lit * 0.9;
                glass = lerp(glass, insideLight, covered);

                float3 woodColor = shop ? tint * 0.6 : lerp(float3(0.90, 0.87, 0.80), float3(0.16, 0.30, 0.24), step(0.5, input.uv1.w));
                surface.albedo = lerp(0.02, woodColor, isFrame);
                surface.emission = glass * (1 - isFrame);
            }

            return CityShade(input, N, surface);
        }

        // La cobertura va en el alfa: con MSAA las barandillas salen suaves en vez de punteadas.
        float4 CityForwardFragment(CityVaryings input) : SV_Target
        {
            float coverage = FacadeCoverage(input);
            clip(coverage - 0.06);
            return float4(FacadeShade(input).rgb, coverage);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Back
            AlphaToMask On
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex CityVertex
            #pragma fragment CityForwardFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #pragma multi_compile_instancing
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            Cull Back
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex CityShadowVertex
            #pragma fragment CityDepthFragment
            #pragma multi_compile_instancing
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            Cull Back
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex CityVertex
            #pragma fragment CityDepthFragment
            #pragma multi_compile_instancing
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Back
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex CityVertex
            #pragma fragment CityDepthNormalsFragment
            #pragma multi_compile_instancing
            ENDHLSL
        }
    }
}
