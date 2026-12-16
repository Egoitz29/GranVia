// Cristales de farola, marquesinas y carteles con luz: apagados de día, encendidos de noche. Cada pieza se
// funde cuando la ciudad pierde su parte de vecinos (la misma cuenta que CityLights.SeedAt en C#).
Shader "GranVia/City/Glow"
{
    Properties
    {
        [MainTexture] _BaseMap("Imagen", 2D) = "white" {}
        [MainColor] _BaseColor("Color", Color) = (1, 1, 1, 1)
        _GlowColor("Luz", Color) = (1, 0.72, 0.4, 1)
        _DayGlow("Brillo de día", Float) = 0
        _NightGlow("Brillo de noche", Float) = 5
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST, _BaseColor, _GlowColor;
            float _DayGlow, _NightGlow;
        CBUFFER_END
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        #include "CityCore.hlsl"

        void GlowVertex(inout CityVaryings o)
        {
            float2 root = float2(UNITY_MATRIX_M._m03, UNITY_MATRIX_M._m23);
            float seed = frac(abs(root.x * 0.6180 + root.y * 0.7548));
            float alive = step(seed, max(_CityAlive * 1.6, 0.34 * saturate(_CityAlive * 30.0)));
            // Al encenderse parpadea; si queda poca gente, falla de vez en cuando.
            float on = saturate((_CityNight - 0.3 * seed) * 8.0);
            float shaky = step(0.5, frac(seed * 37.0)) * (1 - smoothstep(0.1, 0.45, _CityAlive));
            float blink = step(0.12, frac(sin(floor(_Time.y * 9.0) + seed * 91.0) * 437.5));
            o.uv1 = float4(alive * on * lerp(1, blink, saturate(shaky + on * (1 - on) * 4.0)), 0, 0, 0);
        }
        #define CITY_VERTEX(o) GlowVertex(o)
        #include "CityPasses.hlsl"

        float4 CityForwardFragment(CityVaryings input) : SV_Target
        {
            // La uv de las piezas va en metros: cada metro, un cartel entero de su hueco del atlas.
            float2 uv = clamp(frac(input.uv), 0.01, 0.99) * _BaseMap_ST.xy + _BaseMap_ST.zw;
            float3 c = SAMPLE_TEXTURE2D_GRAD(_BaseMap, sampler_BaseMap, uv, ddx(input.uv) * _BaseMap_ST.xy, ddy(input.uv) * _BaseMap_ST.xy).rgb * _BaseColor.rgb;
            SurfaceData surface = (SurfaceData)0;
            surface.albedo = c;
            surface.smoothness = 0.6;
            surface.occlusion = 1;
            surface.alpha = 1;
            surface.normalTS = float3(0, 0, 1);
            surface.emission = c * _GlowColor.rgb * (_DayGlow + _NightGlow * input.uv1.x);
            return CityShade(input, normalize(input.normalWS), surface);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Back
            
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
