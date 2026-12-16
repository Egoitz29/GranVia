// Fachadas: un solo material para todo el edificio. El alfa del color de vértice dice de qué es cada cara
// (piedra, hierro, pizarra, ventana, escaparate, rótulo, toldo, barandilla, reloj).
// Las ventanas tienen una habitación fingida detrás (interior mapping) y de noche se encienden; cada una se
// apaga cuando la ciudad pierde a su vecino (_CityAlive).
Shader "GranVia/City/Facade"
{
    Properties
    {
        [NoScaleOffset] _WallColor("Revoco", 2D) = "grey" {}
        [NoScaleOffset] _WallNormal("Revoco normal", 2D) = "bump" {}
        [NoScaleOffset] _StoneColor("Piedra", 2D) = "grey" {}
        [NoScaleOffset] _StoneNormal("Piedra normal", 2D) = "bump" {}
        [NoScaleOffset] _RoofColor("Pizarra", 2D) = "grey" {}
        [NoScaleOffset] _RoofNormal("Pizarra normal", 2D) = "bump" {}
        [NoScaleOffset] _Signs("Rótulos", 2D) = "black" {}
        _WindowGlow("Brillo de ventanas", Float) = 1.5
        _SignGlow("Brillo de rótulos", Float) = 1.2
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float _WindowGlow, _SignGlow;
        CBUFFER_END
        TEXTURE2D(_WallColor); TEXTURE2D(_WallNormal);
        TEXTURE2D(_StoneColor); TEXTURE2D(_StoneNormal);
        TEXTURE2D(_RoofColor); TEXTURE2D(_RoofNormal);
        TEXTURE2D(_Signs); SAMPLER(sampler_WallColor); SAMPLER(sampler_Signs);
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

        // Barandilla: barrotes, pasamanos y una voluta en medio. Cuánto del píxel tapa (0..1).
        float FacadeCoverage(CityVaryings input)
        {
            float2 uv = input.uv; // Metros a lo largo; 0..1 en altura.
            float w = max(fwidth(uv.x), 1e-4);
            if (FacadeMaterial(input) != M_RAIL) return 1;
            float x = abs(frac(uv.x / 0.125) - 0.5) * 0.125;
            float bars = lerp(0.17, saturate((0.010 - x) / w + 0.5), saturate(0.06 / w - 0.3));
            float rails = step(0.94, uv.y) + step(uv.y, 0.06) + step(abs(uv.y - 0.82), 0.015);
            float2 s = float2((frac(uv.x / 0.5) - 0.5) * 0.5, (uv.y - 0.44) * 0.95);
            float ring = step(abs(length(s) - 0.12), 0.012) * step(w, 0.03);
            return saturate(max(max(bars, rails), ring));
        }
        void FacadeClip(CityVaryings input)
        {
            clip(FacadeCoverage(input) - lerp(0.08, 0.92, InterleavedGradientNoise(input.positionCS.xy, 0)));
        }
        #define CITY_CLIP(input) FacadeClip(input)
        #include "CityPasses.hlsl"

        // Habitación fingida detrás del cristal. uv 0..1 en la ventana, size en metros, viewTS hacia dentro (-z).
        float3 Room(float2 uv, float2 size, float3 viewTS, float seed, float depth)
        {
            float3 pos = float3((uv - 0.5) * size, 0);
            float3 room = float3(max(size.x * 1.5, 2.6), max(size.y * 1.15, 2.9), depth);
            float3 dir = normalize(viewTS);
            dir.z = min(dir.z, -0.05);
            float safeX = abs(dir.x) < 1e-4 ? 1e-4 : dir.x;
            float safeY = abs(dir.y) < 1e-4 ? 1e-4 : dir.y;
            float tx = (sign(safeX) * room.x * 0.5 - pos.x) / safeX;
            float ty = (sign(safeY) * room.y * 0.5 - pos.y) / safeY;
            float tz = -room.z / dir.z;
            float t = min(min(tx, ty), tz);
            float3 hit = pos + dir * t;
            float tone = frac(seed * 17.3);
            float3 c = lerp(float3(0.62, 0.52, 0.38), tone < 0.35 ? float3(0.42, 0.5, 0.46) : float3(0.62, 0.42, 0.34), step(0.45, frac(seed * 7.7)));
            if (ty <= tx && ty <= tz) c = dir.y > 0 ? float3(0.72, 0.7, 0.66) : float3(0.3, 0.19, 0.12);
            else if (tz <= tx)
            {
                // Pared del fondo: un cuadro y un armario.
                float ox = (frac(seed * 31.7) - 0.5) * 1.1;
                float2 q = abs(hit.xy - float2(ox, 0.35));
                if (q.x < 0.38 && q.y < 0.28) c = q.x < 0.33 && q.y < 0.23 ? float3(0.2, 0.26, 0.3) : float3(0.45, 0.33, 0.12);
                if (abs(hit.x + ox * 1.1 + 0.5) < 0.42 && hit.y < 0.55) c *= 0.45;
            }

            float d = distance(hit, float3(0, 1.0, -room.z * 0.45)); // Lámpara del techo.
            return c * 1.6 / (1.0 + 0.55 * d * d);
        }

        float4 FacadeShade(CityVaryings input)
        {
            int material = FacadeMaterial(input);
            float3 tint = input.color.rgb;
            float3 N = normalize(input.normalWS);
            bool horizontal = abs(N.y) > 0.8;
            float3 T = horizontal ? float3(1, 0, 0) : normalize(cross(N, float3(0, 1, 0)));
            float3 B = horizontal ? float3(0, 0, 1) : cross(T, N);
            float3 V = GetWorldSpaceNormalizeViewDir(input.positionWS);
            float3 normalWS = N;
            float2 world = horizontal ? input.positionWS.xz : float2(dot(input.positionWS, T), input.positionWS.y);

            SurfaceData surface = (SurfaceData)0;
            surface.alpha = 1;
            surface.occlusion = 1;
            surface.normalTS = float3(0, 0, 1);

            // Muestras fuera de las ramas (las derivadas lo piden).
            float2 worldDx = ddx(world), worldDy = ddy(world);
            float2 uvDx = ddx(input.uv), uvDy = ddy(input.uv);
            float2 meters = input.uv * input.uv1.yz;
            float2 metersW = fwidth(meters) + 1e-4;
            float grime = 0.80 + 0.32 * CityFbm(float2(world.x * 1.7, world.y * 0.16)); // Churretones.

            [branch] if (material == M_WALL)
            {
                float3 c = SAMPLE_TEXTURE2D_GRAD(_WallColor, sampler_WallColor, world / 3.0, worldDx / 3.0, worldDy / 3.0).rgb;
                float3 n = CityUnpackNormal(SAMPLE_TEXTURE2D_GRAD(_WallNormal, sampler_WallColor, world / 3.0, worldDx / 3.0, worldDy / 3.0), 1.1);
                surface.albedo = tint * (0.55 + 0.75 * dot(c, 0.333)) * grime;
                surface.smoothness = 0.12;
                normalWS = CityApplyNormal(n, T, B, N);
            }
            else if (material == M_STONE)
            {
                float3 c = SAMPLE_TEXTURE2D_GRAD(_StoneColor, sampler_WallColor, world / 2.6, worldDx / 2.6, worldDy / 2.6).rgb;
                float3 n = CityUnpackNormal(SAMPLE_TEXTURE2D_GRAD(_StoneNormal, sampler_WallColor, world / 2.6, worldDx / 2.6, worldDy / 2.6), 1);
                surface.albedo = tint * (0.45 + 0.85 * dot(c, 0.333)) * grime;
                surface.smoothness = 0.22;
                normalWS = CityApplyNormal(n, T, B, N);
            }
            else if (material == M_IRON || material == M_RAIL)
            {
                surface.albedo = tint;
                surface.metallic = 0.35;
                surface.smoothness = 0.45;
            }
            else if (material == M_GOLD)
            {
                surface.albedo = tint;
                surface.metallic = 0.6;
                surface.smoothness = 0.6;
                surface.emission = tint * 0.25 * _CityNight * _CityAlive;
            }
            else if (material == M_ROOF)
            {
                surface.albedo = SAMPLE_TEXTURE2D_GRAD(_RoofColor, sampler_WallColor, world / 2.2, worldDx / 2.2, worldDy / 2.2).rgb * tint * 1.25;
                normalWS = CityApplyNormal(CityUnpackNormal(SAMPLE_TEXTURE2D_GRAD(_RoofNormal, sampler_WallColor, world / 2.2, worldDx / 2.2, worldDy / 2.2), 1), T, B, N);
                surface.smoothness = 0.4;
            }
            else if (material == M_AWNING)
            {
                float stripe = smoothstep(0.46, 0.54, abs(frac(input.uv.x / 0.5) - 0.5) * 2.0);
                surface.albedo = lerp(float3(0.82, 0.79, 0.72), tint, stripe);
                surface.smoothness = 0.08;
                // La luz pasa a través de la lona.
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
                    surface.smoothness = 0.5;
                    surface.emission = c * (0.03 + on * _CityNight * _SignGlow);
                }
                else
                {
                    // Cuando queda poca gente, el neón falla.
                    float flicker = lerp(step(0.35, frac(sin(floor(_Time.y * 11.0 + input.uv1.x * 50.0)) * 437.5)), 1, saturate(_CityAlive * 2.5 - 0.2));
                    surface.albedo = float3(0.03, 0.03, 0.035) + c * 0.12;
                    surface.smoothness = 0.4;
                    surface.emission = c * c * (0.18 + 4.5 * _CityNight * on * flicker);
                }
            }
            else if (material == M_CLOCK)
            {
                float2 q = input.uv * 2 - 1;
                float r = length(q), a = atan2(q.x, q.y);
                float hour = _CityClock * 12.0;
                float ha = hour * 0.5236, ma = frac(hour) * 6.2832;
                float marks = step(abs(frac(a / 0.5236 + 0.5) - 0.5) * 0.5236 * r, 0.025) * step(0.74, r) * step(r, 0.9);
                marks = max(marks, step(abs(frac(a / 1.5708 + 0.5) - 0.5) * 1.5708 * r, 0.045) * step(0.68, r) * step(r, 0.9));
                float2 hd = float2(sin(ha), cos(ha)), md = float2(sin(ma), cos(ma));
                float hh = dot(q, hd), mm = dot(q, md);
                float hand = step(abs(dot(q, float2(hd.y, -hd.x))), 0.055 * (1.1 - hh)) * step(-0.12, hh) * step(hh, 0.55);
                hand = max(hand, step(abs(dot(q, float2(md.y, -md.x))), 0.035 * (1.1 - mm)) * step(-0.16, mm) * step(mm, 0.82));
                float ink = saturate(max(max(marks, hand), step(0.94, r)) + step(r, 0.05));
                float3 face = lerp(float3(0.92, 0.88, 0.76), float3(1.0, 0.25, 0.12), smoothstep(0.5, 1.0, _CityClock));
                surface.albedo = lerp(face, 0.02, ink);
                surface.smoothness = 0.4;
                surface.emission = face * (1 - ink) * (0.25 + 2.6 * _CityNight);
            }
            else // Ventana o escaparate.
            {
                bool shop = material == M_SHOP;
                float seed = input.uv1.x;
                float2 size = input.uv1.yz;
                float2 uv = input.uv;

                // Carpintería: marco, montante central y travesaño.
                float2 edge = min(meters, size - meters);
                float bar = min(edge.x, edge.y);
                if (shop)
                {
                    float pane = frac(meters.x / 1.45) * 1.45;
                    bar = min(bar, min(abs(meters.y - (size.y - 0.62)), min(pane, 1.45 - pane)) + 0.02);
                }
                else
                {
                    bar = min(bar, min(abs(meters.x - size.x * 0.5) + 0.015, abs(meters.y - size.y * 0.72) + 0.02));
                }

                float isFrame = saturate(((shop ? 0.05 : 0.07) - bar) / max(metersW.x, metersW.y) + 0.5);
                float3 viewTS = float3(dot(-V, T), dot(-V, B), dot(-V, N));

                // Encendida: solo si sigue vivo quien vive ahí; unas pocas no se encienden nunca.
                float turnOn = saturate((_CityNight - 0.55 * frac(seed * 5.3)) * 6.0);
                float lit = step(seed, _CityAlive * 0.98) * turnOn * (shop ? 1 : step(0.22, frac(seed * 91.7)));
                float3 lampColor = lerp(float3(1.0, 0.46, 0.14), float3(1.0, 0.70, 0.36), frac(seed * 43.1)) * 0.85;
                if (!shop && frac(seed * 23.9) > 0.93)
                {
                    lampColor = float3(0.35, 0.55, 1.0) * (0.75 + 0.25 * sin(_Time.y * 7.0 + seed * 90.0)); // Una tele.
                }

                float3 interior = Room(uv, size, viewTS, seed, shop ? 4.5 : 3.6);
                if (shop)
                {
                    // Género en el escaparate: estantes y bultos de colores.
                    float2 cell = floor(float2(meters.x / 0.34, meters.y / 0.62));
                    float2 inCell = float2(frac(meters.x / 0.34), frac(meters.y / 0.62));
                    float h = CityHash(cell + seed * 77.0);
                    float item = step(abs(inCell.x - 0.5), 0.18 + 0.2 * h) * step(inCell.y, 0.2 + 0.6 * frac(h * 9.1)) * step(0.12, inCell.y) * step(meters.y, 1.86) * step(0.25, h);
                    float shelf = step(abs(inCell.y - 0.08), 0.05) * step(meters.y, 1.9);
                    float3 goods = 0.5 + 0.5 * cos(6.2832 * (h * 3.0 + float3(0.0, 0.35, 0.62)));
                    goods = lerp(goods, tint, 0.45) * (0.45 + 0.5 * inCell.y);
                    float near = saturate(1.6 - metersW.x * 12.0);
                    interior = lerp(interior, goods * 0.8, item * 0.85 * near);
                    interior = lerp(interior, float3(0.2, 0.15, 0.1), shelf * 0.8 * near);
                }
                else
                {
                    // Cortinas o persiana a medio bajar.
                    float open = 0.12 + 0.28 * frac(seed * 13.7);
                    float fold = 0.75 + 0.25 * sin(meters.x * 46.0 + seed * 40.0) * saturate(1.5 - metersW.x * 20.0);
                    float curtain = step(0.4, frac(seed * 61.3)) * step(min(uv.x, 1 - uv.x), open);
                    interior = lerp(interior, float3(0.78, 0.74, 0.66) * fold, curtain * 0.92);
                    float blind = frac(seed * 29.1) < 0.35 ? 0.2 + 0.7 * frac(seed * 53.0) : 0;
                    float3 slats = lerp(float3(0.22, 0.32, 0.25), float3(0.55, 0.5, 0.42), step(0.5, frac(seed * 3.3)));
                    slats *= lerp(0.9, 0.6 + 0.4 * step(0.25, frac(meters.y / 0.07)), saturate(1.5 - metersW.y * 30.0));
                    float down = step(1 - blind, uv.y);
                    interior = lerp(interior, slats * 0.55, down);
                    lit *= 1 - 0.9 * down;
                }

                float fresnel = 0.05 + 0.95 * pow(1 - saturate(dot(V, N)), 5);
                // Cada cristal está un poco torcido: el reflejo del cielo no es una lámina perfecta.
                float3 wobble = normalize(N + 0.04 * (T * (frac(seed * 71.0) - 0.5) + B * (frac(seed * 37.0) - 0.5)) + 0.01 * (CityNoise(world * 2.0) - 0.5));
                float3 R = reflect(-V, wobble);
                // Enfrente hay edificios: la parte baja del reflejo es fachada, no cielo.
                float skyline = 0.16 + 0.08 * CityNoise(float2(R.x * 9.0, seed * 3.0));
                float along = R.x / max(abs(R.z) + abs(R.x) * 0.2, 0.05);
                float3 opposite = float3(0.34, 0.28, 0.23) * (0.35 + 1.1 * CityNoise(float2(along * 5.0 + seed, R.y * 22.0))) * dot(_CitySkyHorizon.rgb, 0.333);
                float3 mirrored = lerp(opposite, CitySkyReflection(R), smoothstep(skyline, skyline + 0.06, R.y));
                float dayLight = dot(_CitySkyHorizon.rgb, 0.333);
                float3 glass = interior * (0.02 + 0.10 * dayLight) + interior * lampColor * lit * _WindowGlow * (shop ? 1.15 : 1.0);
                glass += mirrored * (shop ? 0.10 + fresnel * 0.8 : 0.30 + fresnel * 0.7);

                float3 woodColor = shop ? tint * 0.35 : lerp(float3(0.75, 0.73, 0.68), float3(0.16, 0.24, 0.18), step(0.5, input.uv1.w));
                surface.albedo = lerp(0.02, woodColor, isFrame);
                surface.smoothness = lerp(0.93, 0.35, isFrame);
                surface.emission = glass * (1 - isFrame);
            }

            return CityShade(input, normalWS, surface);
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
