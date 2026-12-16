// Efectos de la Muerte y de las armas: tinta, humo pintado, fuego, fogonazos, estelas y manchas en el suelo.
// Lo usan WeaponEffects, InkFx (Sombra, aura, sangre) y la estela de la guadaña. Alfa premultiplicado: con
// _Additive = 1 solo suma luz, con 0 también tapa.
//
// Dos maneras de dibujar la forma:
//  - Difuminada (_Paint = 0): el alfa de la textura por el alfa del color, como siempre (brillos, estelas).
//  - Pintada (_Paint = 1): la textura guarda una densidad (r) y la forma es lo que pasa de un umbral, con el
//    borde limpio. El alfa del color no transparenta: sube el umbral, así que al apagarse la mancha se
//    come desde el borde y se rompe en gotas, como tinta o humo de dibujo. g es la densidad desplazada hacia
//    abajo a la derecha: lo que no llega al umbral en g es la sombra en media luna de cada bocanada.
Shader "GranVia/Arsenal/WeaponFx"
{
    Properties
    {
        _MainTex("Forma", 2D) = "white" {}
        _Intensity("Intensidad", Float) = 1
        _Additive("Aditivo", Range(0, 1)) = 1
        _Lit("Se oscurece de noche", Range(0, 1)) = 0
        _Soft("Metros para fundirse con lo que toca", Float) = 0
        _SrgbVertex("Color de vértice en sRGB (colores de la paleta tal cual)", Range(0, 1)) = 0
        _Tint("Tinte (el alfa también se come la forma)", Color) = (1, 1, 1, 1)

        [Header(Pintado)]
        _Paint("Pintado (borde limpio que se come al apagarse)", Range(0, 1)) = 0
        _Floor("Umbral con el alfa a 1", Range(0, 0.5)) = 0.06
        _Opacity("Opacidad", Range(0, 1)) = 1
        _Shade("Sombra en media luna", Range(0, 1)) = 0
        _ShadeColor("Color de la sombra", Color) = (0.62, 0.55, 0.82, 1)
        _Edge("Borde", Range(0, 1)) = 0
        _EdgeColor("Color del borde", Color) = (0.09, 0.067, 0.071, 1)
        _EdgeWidth("Ancho del borde (en densidad)", Range(0, 0.5)) = 0.08
        _EdgeGlow("Brillo del borde", Float) = 1
        _EdgeFromVertex("Color de vértice al borde (el cuerpo es _BodyColor)", Range(0, 1)) = 0
        _BodyColor("Cuerpo (con color de vértice al borde)", Color) = (0.09, 0.067, 0.071, 1)

        [Header(Fuego)]
        _Fire("Rampa de fuego", Range(0, 1)) = 0
        _FireEdge("Fuego: borde", Color) = (0.86, 0.2, 0.14, 1)
        _FireMid("Fuego: medio", Color) = (1, 0.3, 0.12, 1)
        _FireCore("Fuego: corazón", Color) = (0.93, 0.85, 0.66, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float _Intensity, _Additive, _Lit, _Soft, _SrgbVertex;
                float4 _Tint;
                float _Paint, _Floor, _Opacity, _Shade, _Edge, _EdgeWidth, _EdgeGlow, _Fire, _EdgeFromVertex;
                float4 _ShadeColor, _EdgeColor, _FireEdge, _FireMid, _FireCore, _BodyColor;
            CBUFFER_END
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);

            struct Attributes { float4 position : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 position : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                float depth : TEXCOORD1;
                float fog : TEXCOORD2;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.position = TransformObjectToHClip(input.position.xyz);
                float4 color = input.color;
                #if !defined(UNITY_COLORSPACE_GAMMA)
                color.rgb = lerp(color.rgb, SRGBToLinear(color.rgb), _SrgbVertex);
                #endif
                output.color = color * _Tint;
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                output.depth = -TransformWorldToView(TransformObjectToWorld(input.position.xyz)).z;
                output.fog = ComputeFogFactor(output.position.z);
                return output;
            }

            // Paso limpio con antialias: 0 por debajo de edge, 1 por encima, el ancho de un píxel.
            float Crisp(float value, float edge, float width)
            {
                return saturate((value - edge) / width + 0.5);
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float4 shape = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                float3 rgb;
                float alpha;
                float lit = 1.0;

                // Lo que no brilla toma la luz de la escena: el lado en sombra solo el ambiente (de noche, casi nada).
                float3 sun = GetMainLight().color;
                float3 ambient = SampleSH(float3(0, 1, 0));

                if (_Paint > 0.5)
                {
                    float density = shape.r;
                    float threshold = lerp(1.0, _Floor, saturate(input.color.a));
                    float pixel = max(fwidth(density) * 0.8, 0.003);
                    alpha = Crisp(density, threshold, pixel) * _Opacity;
                    lit = Crisp(shape.g, threshold + 0.015, max(fwidth(shape.g) * 0.8, 0.003));

                    // Con _EdgeFromVertex el cuerpo es _BodyColor (tinta) y el color de cada partícula va al filo.
                    float3 body = lerp(input.color.rgb, _BodyColor.rgb, _EdgeFromVertex);
                    float3 edgeColor = lerp(_EdgeColor.rgb, input.color.rgb, _EdgeFromVertex) * _EdgeGlow;
                    rgb = body;
                    if (_Fire > 0.5)
                    {
                        // Del borde al corazón: brasa, oro y hueso. Al apagarse se encoge y se queda en el borde.
                        float depth = saturate((density - threshold) / max(1.0 - threshold, 0.08));
                        float3 fire = lerp(_FireEdge.rgb, _FireMid.rgb, Crisp(depth, 0.22, pixel * 3.0));
                        fire = lerp(fire, _FireCore.rgb, Crisp(depth, 0.55, pixel * 3.0));
                        rgb *= fire;
                    }

                    rgb *= lerp(1.0, lerp(_ShadeColor.rgb, 1.0, lit), _Shade);
                    float3 light = lerp(saturate(ambient * 0.85 + sun * 0.15), saturate(sun * 0.8 + ambient * 0.6), lit);
                    rgb *= lerp(1.0, light, _Lit);
                    // El filo: de tinta, o de color que brilla (no se apaga con la noche).
                    float edge = 1.0 - Crisp(density, threshold + _EdgeWidth, pixel);
                    edgeColor *= lerp(lerp(1.0, light, _Lit), 1.0, _EdgeFromVertex);
                    rgb = lerp(rgb, edgeColor, edge * _Edge);
                }
                else
                {
                    alpha = shape.a * input.color.a;
                    rgb = input.color.rgb;
                    rgb *= lerp(1.0, saturate(sun * 0.5 + ambient * 0.8), _Lit);
                }

                if (_Soft > 0.0)
                {
                    float scene = LinearEyeDepth(SampleSceneDepth(GetNormalizedScreenSpaceUV(input.position)), _ZBufferParams);
                    alpha *= saturate((scene - input.depth) / _Soft);
                }

                rgb *= _Intensity;

                rgb = MixFogColor(rgb, _Additive > 0.5 ? float3(0, 0, 0) : unity_FogColor.rgb, input.fog);
                return half4(rgb * alpha, alpha * (1.0 - _Additive));
            }
            ENDHLSL
        }
    }
}
