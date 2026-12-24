// Palomas y cuervos, y las hojas que caen. El color va en el color de vértice, en sRGB: el de cada pieza de la
// paloma o el de cada hoja (el color de la partícula). _Flap sube el ala según uv.x y la punta (uv.y = 1) va
// con _FlapTip, que lleva retraso: el ala se dobla como un látigo y se recoge al subir, sin estirarse.
// En un picado (_Wings.w) las alas se recogen hacia atrás.
// _Dark las vuelve cuervos de tinta. Las aves se dibujan todas de una vez y cada una trae lo suyo en _Wings (CityLife.Birds.cs).
Shader "GranVia/City/Bird"
{
    Properties
    {
        [MainColor] _BaseColor("Color", Color) = (1, 1, 1, 1)
        _Flap("Aleteo", Float) = 0
        _FlapTip("Aleteo de la punta", Float) = 0
        _Dark("Cuervo", Range(0, 1)) = 0
        _InkRim("Borde de tinta", Range(0, 1)) = 0.35
        _Warm("Color propio de noche (hojas)", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor;
            float _Flap, _FlapTip, _Dark, _InkRim, _Warm;
        CBUFFER_END
        #include "CityCore.hlsl"

        #if defined(UNITY_INSTANCING_ENABLED)
        UNITY_INSTANCING_BUFFER_START(Birds)
            UNITY_DEFINE_INSTANCED_PROP(float4, _Wings)
        UNITY_INSTANCING_BUFFER_END(Birds)
        #define BIRD_WINGS UNITY_ACCESS_INSTANCED_PROP(Birds, _Wings)
        #else
        #define BIRD_WINGS float4(_Flap, _FlapTip, _Dark, 0)
        #endif

        void BirdVertex(inout CityVaryings o)
        {
            float4 wings = BIRD_WINGS;
            float reach = o.uv.x;
            if (reach > 0)
            {
                // Gira alrededor del hombro: sube lo que dice el aleteo y se acerca al cuerpo lo que haga falta.
                float lift = clamp(reach * lerp(wings.x, wings.y, o.uv.y) * 1.1, -reach, reach);
                float fold = reach - sqrt(max(reach * reach - lift * lift, 0));
                float side = sign(TransformWorldToObject(o.positionWS).x);
                float tuck = wings.w; // La punta se va atrás y se pega al cuerpo.
                float inward = tuck * (reach - fold) * lerp(0.15, 0.45, o.uv.y);
                float back = tuck * reach * lerp(0.2, 0.6, o.uv.y);
                o.positionWS += TransformObjectToWorldDir(float3(-side * (fold + inward), lift, -back), false);
            }
        }
        #define CITY_VERTEX(o) BirdVertex(o)
        #include "CityPasses.hlsl"

        float4 CityForwardFragment(CityVaryings input) : SV_Target
        {
            UNITY_SETUP_INSTANCE_ID(input);
            float dark = BIRD_WINGS.z;
            SurfaceData surface = (SurfaceData)0;
            float3 albedo = _BaseColor.rgb * SRGBToLinear(saturate(input.color.rgb));
            surface.albedo = lerp(albedo, CITY_INK_COLOR * 1.8, dark);
            surface.smoothness = lerp(0.25, 0.45, dark);
            surface.occlusion = 1;
            surface.alpha = 1;
            surface.normalTS = float3(0, 0, 1);
            // Las hojas guardan algo de su color de noche: contra el cielo no se quedan negras como los cuervos.
            surface.emission = albedo * (_Warm * _CityNight);
            return CityShadeStyled(input, normalize(input.normalWS), surface, _InkRim);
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
