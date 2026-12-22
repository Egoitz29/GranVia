// Silueta de lo que queda tapado: solo se pinta donde hay algo por delante (la guadaña búmeran entre la gente).
// Va después de todo lo opaco y antes que la propia pieza (ver ScytheBoomerangFlight), que así no se tapa a sí misma.
// Con _ZTest a 8 (siempre) se pinta por delante de todo: el arco que deja la hoja al girar.
// El stencil deja pintar cada píxel una sola vez: las piezas que se pisan no se suman.
Shader "GranVia/Arsenal/WeaponXray"
{
    Properties
    {
        [HDR] _BaseColor("Color (alfa: cuánto tapa)", Color) = (0.42, 0.25, 1, 0.8)
        _VertexFade("Alfa del vértice", Range(0, 1)) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest("Prueba de fondo", Float) = 5
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "AlphaTest+30" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZTest [_ZTest]
            ZWrite Off
            Cull Off
            Stencil
            {
                Ref 32
                ReadMask 32
                WriteMask 32
                Comp NotEqual
                Pass Replace
            }

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _VertexFade;
            CBUFFER_END

            struct Varyings
            {
                float4 position : SV_POSITION;
                half fade : TEXCOORD0;
            };

            Varyings Vertex(float4 position : POSITION, half4 color : COLOR)
            {
                Varyings output;
                output.position = TransformObjectToHClip(position.xyz);
                output.fade = lerp(1.0, color.a, _VertexFade);
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                return half4(_BaseColor.rgb, _BaseColor.a * input.fade);
            }
            ENDHLSL
        }
    }
}
