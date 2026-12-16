// Hojas de los árboles y setos: se mecen con el viento, dejan pasar la luz y se secan y caen según muere la
// ciudad. Color de vértice: r = cuánto se mece, g = azar de cada ramillete, b = cuánta luz le llega.
Shader "GranVia/City/Foliage"
{
    Properties
    {
        [MainTexture] [NoScaleOffset] _BaseMap("Hojas", 2D) = "white" {}
        _Tint("Tono", Color) = (1, 1, 1, 1)
        _DryTint("Tono seco", Color) = (1.5, 0.85, 0.35, 1)
        _Cutoff("Recorte", Range(0, 1)) = 0.42
        _Wind("Viento", Range(0, 1)) = 0.3
        _Shed("Cuántas hojas caen", Range(0, 1)) = 0.85
    }

    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _Tint, _DryTint;
            float _Cutoff, _Wind, _Shed;
        CBUFFER_END
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        #include "CityCore.hlsl"

        void FoliageVertex(inout CityVaryings o)
        {
            float3 root = float3(UNITY_MATRIX_M._m03, UNITY_MATRIX_M._m13, UNITY_MATRIX_M._m23);
            float sway = o.color.r * _Wind;
            float t = _Time.y;
            float gust = 0.6 + 0.4 * sin(t * 0.37 + root.x * 0.05);
            o.positionWS.x += sway * gust * (sin(t * 1.3 + root.x) * 0.28 + sin(t * 4.1 + o.color.g * 20.0 + o.positionWS.y) * 0.10);
            o.positionWS.z += sway * gust * (cos(t * 1.1 + root.z) * 0.22 + cos(t * 3.7 + o.color.g * 31.0) * 0.10);
            o.positionWS.y += sway * gust * sin(t * 3.1 + o.color.g * 17.0) * 0.06;
            // Cada árbol, un verde algo distinto.
            o.uv1 = float4(CityHash(root.xz * 0.37), CityHash(root.zx * 0.71 + 3.0), 0, 0);
            // Los ramilletes caídos se esconden bajo tierra.
            float fallen = step(o.color.g, (1 - _CityAlive) * _Shed * smoothstep(0.1, 1.0, 1 - _CityAlive));
            o.positionWS.y -= fallen * 100.0 * step(0.01, _Shed);
        }
        #define CITY_VERTEX(o) FoliageVertex(o)

        void FoliageClip(CityVaryings input)
        {
            clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a - _Cutoff);
        }
        #define CITY_CLIP(input) FoliageClip(input)
        #include "CityPasses.hlsl"

        float4 CityForwardFragment(CityVaryings input) : SV_Target
        {
            float4 leaf = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
            // El borde de la hoja, en el alfa: con MSAA sale suave en vez de dentado.
            float coverage = saturate((leaf.a - _Cutoff) / max(fwidth(leaf.a), 1e-3) + 0.5);
            clip(coverage - 0.06);
            float3 albedo = lerp(dot(leaf.rgb, float3(0.3, 0.6, 0.1)).xxx, leaf.rgb, 0.78) * float3(0.80, 0.78, 0.82) * _Tint.rgb * lerp(0.8, 1.2, input.uv1.x) * lerp(float3(1, 1, 1), float3(1.18, 1.02, 0.7), input.uv1.y * 0.7);
            float dry = saturate((1 - _CityAlive) * 1.6 - 0.35 * input.color.g);
            albedo = lerp(albedo, dot(albedo, float3(0.4, 0.5, 0.1)) * _DryTint.rgb, dry * 0.9);

            SurfaceData surface = (SurfaceData)0;
            surface.albedo = albedo;
            surface.smoothness = 0.22;
            surface.occlusion = lerp(0.35, 1, input.color.b);
            surface.alpha = 1;
            surface.normalTS = float3(0, 0, 1);

            // Contraluz: el sol atraviesa las hojas.
            Light sun = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
            float3 V = GetWorldSpaceNormalizeViewDir(input.positionWS);
            float through = pow(saturate(dot(V, -sun.direction)), 3) * 1.2 + 0.28 * saturate(-dot(normalize(input.normalWS), sun.direction) + 0.4);
            surface.emission = albedo * float3(1.1, 1.15, 0.55) * sun.color * through * (0.35 + 0.65 * sun.shadowAttenuation) * input.color.b;
            return float4(CityShade(input, normalize(input.normalWS), surface).rgb, coverage);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Off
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
            Cull Off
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
            Cull Off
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
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex CityVertex
            #pragma fragment CityDepthNormalsFragment
            #pragma multi_compile_instancing
            ENDHLSL
        }
    }
}
