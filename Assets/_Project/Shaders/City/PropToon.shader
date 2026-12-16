// Mobiliario low poly: el color va en el vértice (lineal) y su alfa dice el acabado: 1 = mate, 0.6 = esmaltado, 0.2 = agua.
// Lo escribe Tools/Blender/City/props_toon.py.
Shader "GranVia/City/Prop Toon"
{
    Properties
    {
        _Tint("Tinte", Color) = (1, 1, 1, 1)
        _Gloss("Brillo del esmalte", Range(0, 1)) = 0.45
        _FoamColor("Espuma", Color) = (0.80, 0.93, 0.95, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _Tint, _FoamColor;
            float _Gloss;
        CBUFFER_END
        #include "CityCore.hlsl"
        #include "CityPasses.hlsl"

        float4 CityForwardFragment(CityVaryings input) : SV_Target
        {
            float3 N = normalize(input.normalWS);
            float finish = input.color.a;

            SurfaceData surface = (SurfaceData)0;
            surface.albedo = input.color.rgb * _Tint.rgb;
            surface.smoothness = finish > 0.8 ? lerp(0.05, 0.4, _CityWet) : _Gloss;
            surface.occlusion = 1;
            surface.alpha = 1;
            surface.normalTS = float3(0, 0, 1);

            // Agua: un trozo de cielo con manchas de espuma de bordes rectos, que se paran cuando muere la ciudad.
            float2 p = input.positionWS.xz;
            float2 cell = p / 1.1;
            float2 footprint = fwidth(cell);
            if (finish < 0.4 && N.y > 0.5)
            {
                float2 i = floor(cell), f = cell - i;
                float triangleSeed = CityHash(i + step(f.x, f.y) * 31.0);
                float beat = frac(triangleSeed + _Time.y * 0.25 * saturate(_CityAlive * 2.5));
                float seen = saturate(1.5 - max(footprint.x, footprint.y) * 1.5);
                surface.albedo *= 1 + 0.16 * (abs(beat * 2 - 1) * 2 - 1) * seen;
                surface.albedo = lerp(surface.albedo, _FoamColor.rgb, step(0.93, triangleSeed) * seen * saturate(_CityAlive * 2.5) * 0.6);
                float3 V = GetWorldSpaceNormalizeViewDir(input.positionWS);
                surface.emission = CitySkyReflection(reflect(-V, N)) * (0.06 + 0.4 * pow(1 - saturate(dot(V, N)), 3));
                surface.smoothness = 0.8;
            }

            return CityShade(input, N, surface);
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
