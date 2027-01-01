// El arco de luz que deja la hoja de la guadaña búmeran al girar (ver ScytheBoomerangFlight) y los haces del cuchillo
// (ver ShadowBeam). La gente que tiene delante lo tapa. Con _ZTest a 8 (siempre) se vería a través de todo: queda muy raro.
// El stencil deja pintar cada píxel una sola vez: las piezas que se pisan no se suman. Los haces se cruzan y se apagan
// por la cola: van sin él (_StencilComp a 8), o la cola transparente de uno haría un hueco en otro.
Shader "GranVia/Arsenal/WeaponXray"
{
    Properties
    {
        [HDR] _BaseColor("Color (alfa: cuánto tapa)", Color) = (0.42, 0.25, 1, 0.8)
        _VertexFade("Alfa del vértice", Range(0, 1)) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest("Prueba de fondo", Float) = 4
        [Enum(UnityEngine.Rendering.CompareFunction)] _StencilComp("Prueba de una sola vez", Float) = 6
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
                Comp [_StencilComp]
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
