// Palomas y cuervos: el aleteo (_Flap) dobla las alas según la uv; _Dark las vuelve negras.
Shader "GranVia/City/Bird"
{
    Properties
    {
        [MainColor] _BaseColor("Color", Color) = (0.62, 0.64, 0.70, 1)
        _Flap("Aleteo", Float) = 0
        _Dark("Cuervo", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor;
            float _Flap, _Dark;
        CBUFFER_END
        #include "CityCore.hlsl"

        void BirdVertex(inout CityVaryings o)
        {
            o.positionWS += TransformObjectToWorldDir(float3(0, 1, 0), false) * (o.uv.x * _Flap * 1.1);
        }
        #define CITY_VERTEX(o) BirdVertex(o)
        #include "CityPasses.hlsl"

        float4 CityForwardFragment(CityVaryings input) : SV_Target
        {
            SurfaceData surface = (SurfaceData)0;
            surface.albedo = lerp(_BaseColor.rgb * (1 - 0.6 * smoothstep(0.2, 0.36, input.uv.x)), float3(0.012, 0.012, 0.016), _Dark);
            surface.smoothness = 0.35;
            surface.occlusion = 1;
            surface.alpha = 1;
            surface.normalTS = float3(0, 0, 1);
            return CityShade(input, normalize(input.normalWS), surface);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Off
            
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
