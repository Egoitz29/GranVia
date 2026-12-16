// Copas low poly (Tools/Blender/City/trees_toon.py): bolas facetadas de color liso. Se mecen enteras, se secan y,
// según muere la ciudad, encogen de una en una hasta dejar la rama pelada.
// Vértice: color r = cuánto se mece, g = su turno para caerse, b = luz que le llega; uv0 y uv1.x = centro de la bola.
Shader "GranVia/City/Foliage Toon"
{
    Properties
    {
        _Color("Color de abajo", Color) = (0.2, 0.42, 0.14, 1)
        _TopColor("Color de arriba", Color) = (0.5, 0.7, 0.25, 1)
        _DryColor("Color seco de abajo", Color) = (0.42, 0.2, 0.08, 1)
        _DryTopColor("Color seco de arriba", Color) = (0.85, 0.5, 0.16, 1)
        _Wind("Viento", Range(0, 1)) = 0.3
        _Shed("Cuántas bolas caen", Range(0, 1)) = 0.85
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _Color, _TopColor, _DryColor, _DryTopColor;
            float _Wind, _Shed;
        CBUFFER_END
        #include "CityCore.hlsl"

        void FoliageVertex(inout CityVaryings o)
        {
            float3 root = float3(UNITY_MATRIX_M._m03, UNITY_MATRIX_M._m13, UNITY_MATRIX_M._m23);
            float3 center = TransformObjectToWorld(float3(o.uv, o.uv1.x));
            float turn = 0.1 + 0.9 * o.color.g;
            float dead = 1 - _CityAlive;
            float falling = dead * _Shed * smoothstep(0.1, 1.0, dead);
            float size = smoothstep(0.0, 0.07, turn - falling);
            o.positionWS = lerp(center, o.positionWS, size);

            float sway = o.color.r * _Wind;
            float t = _Time.y;
            float gust = 0.6 + 0.4 * sin(t * 0.37 + root.x * 0.05);
            float phase = o.color.g * 20.0;
            o.positionWS.x += sway * gust * (sin(t * 1.3 + root.x) * 0.24 + sin(t * 2.3 + phase) * 0.10);
            o.positionWS.z += sway * gust * (cos(t * 1.1 + root.z) * 0.20 + cos(t * 2.1 + phase) * 0.10);
            o.positionWS.y += sway * gust * sin(t * 1.9 + phase) * 0.10;
            // Cada árbol, un verde algo distinto.
            o.uv1 = float4(CityHash(root.xz * 0.37), CityHash(root.zx * 0.71 + 3.0), 0, 0);
        }
        #define CITY_VERTEX(o) FoliageVertex(o)
        #include "CityPasses.hlsl"

        float4 CityForwardFragment(CityVaryings input) : SV_Target
        {
            float3 normal = normalize(input.normalWS);
            // Un color por cara: más claro cuanto más arriba mira, y cada bola un poco distinta.
            float up = saturate(0.45 * input.color.b + 0.55 * saturate(0.5 + 0.6 * normal.y));
            float3 alive = lerp(_Color.rgb, _TopColor.rgb, up) * lerp(float3(1, 1, 1), float3(1.2, 1.02, 0.75), input.uv1.y * 0.8);
            float3 dried = lerp(_DryColor.rgb, _DryTopColor.rgb, up);
            float dry = saturate((1 - _CityAlive) * 1.6 - 0.35 * input.color.g);
            float3 albedo = lerp(alive, dried, dry * step(0.01, _Shed)) * lerp(0.86, 1.12, input.uv1.x) * lerp(0.93, 1.07, frac(input.color.g * 7.3));

            SurfaceData surface = (SurfaceData)0;
            surface.albedo = albedo;
            surface.smoothness = 0.05;
            surface.occlusion = lerp(0.55, 1, input.color.b);
            surface.alpha = 1;
            surface.normalTS = float3(0, 0, 1);

            // Un poco de contraluz para que la copa no quede negra vista desde abajo.
            Light sun = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
            float through = saturate(-dot(normal, sun.direction) * 0.7 + 0.3);
            surface.emission = albedo * sun.color * through * 0.16 * (0.5 + 0.5 * sun.shadowAttenuation);
            return CityShade(input, normal, surface);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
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
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex CityVertex
            #pragma fragment CityDepthNormalsFragment
            #pragma multi_compile_instancing
            ENDHLSL
        }
    }
}
