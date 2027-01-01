// Un arma hecha de sombra («El coro»): se ve la calle a través, la tinta se le mueve por dentro como humo y el canto brilla en violeta.
// Se pinta en dos veces con el mismo shader (ver WeaponView.CloneSmg): primero solo el fondo (_Mask 0, _Write 1) y después el color.
// Así de cada arma se ve solo lo de delante, sin que se transparenten sus propias tripas.
Shader "GranVia/Arsenal/WeaponGhost"
{
    Properties
    {
        [MainColor] _BaseColor("Color a la luz", Color) = (0.35, 0.3, 0.47, 1)
        _DarkColor("Color en sombra", Color) = (0.1, 0.08, 0.15, 1)
        _GlowColor("Canto y vetas", Color) = (0.68, 0.54, 1, 1)
        _Thin("Opacidad en los claros", Range(0, 1)) = 0.34
        _Thick("Opacidad en lo espeso", Range(0, 1)) = 0.74
        _Glow("Brillo del canto", Range(0, 3)) = 0.9
        [HideInInspector] _Mask("", Float) = 15
        [HideInInspector] _Write("", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha, Zero One
            ZTest LEqual
            ZWrite [_Write]
            ColorMask [_Mask]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor, _DarkColor, _GlowColor;
                half _Thin, _Thick, _Glow;
                float _Mask, _Write;
            CBUFFER_END

            struct Attributes
            {
                float4 position : POSITION;
                float3 normal : NORMAL;
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 local : TEXCOORD2; // Metros desde el centro de la pieza, con los ejes del mundo: el humo sube siempre hacia arriba.
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.world = TransformObjectToWorld(input.position.xyz);
                output.position = TransformWorldToHClip(output.world);
                output.normal = TransformObjectToWorldNormal(input.normal);
                output.local = output.world - TransformObjectToWorld(float3(0, 0, 0));
                return output;
            }

            float Hash(int3 cell)
            {
                uint n = (uint)cell.x * 73856093u ^ (uint)cell.y * 19349663u ^ (uint)cell.z * 83492791u;
                n = (n ^ (n >> 13)) * 1274126177u;
                return ((n ^ (n >> 16)) & 0xffffu) / 65535.0;
            }

            float Noise(float3 p)
            {
                float3 base = floor(p), f = p - base;
                int3 c = (int3)base;
                f = f * f * (3 - 2 * f);
                float4 low = float4(Hash(c), Hash(c + int3(1, 0, 0)), Hash(c + int3(0, 1, 0)), Hash(c + int3(1, 1, 0)));
                float4 high = float4(Hash(c + int3(0, 0, 1)), Hash(c + int3(1, 0, 1)), Hash(c + int3(0, 1, 1)), Hash(c + int3(1, 1, 1)));
                float4 z = lerp(low, high, f.z);
                float2 y = lerp(z.xy, z.zw, f.y);
                return lerp(y.x, y.y, f.x);
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float3 normal = normalize(input.normal);
                float3 view = GetWorldSpaceNormalizeViewDir(input.world);

                // Humo por dentro: manchas grandes que suben, torcidas por otras más pequeñas.
                float3 p = input.local * 16;
                p.y -= _Time.y * 0.9;
                float warp = Noise(p * 0.7 + 17.3);
                float smoke = Noise(p + warp * 1.8) * 0.68 + Noise(p * 2.3 - warp + 5.1) * 0.32;
                float thick = smoothstep(0.38, 0.6, smoke);
                float vein = 1 - smoothstep(0.015, 0.055, abs(smoke - 0.47)); // El filo entre lo espeso y lo claro, como en las bocanadas.

                Light sun = GetMainLight();
                float facing = smoothstep(-0.15, 0.55, dot(normal, sun.direction)) * 0.6 + 0.4 * saturate(normal.y * 0.5 + 0.5);
                float3 light = saturate(sun.color * 0.6 + SampleSH(normal) * 0.7);
                float3 color = lerp(_DarkColor.rgb, _BaseColor.rgb, facing * lerp(1, 0.55, thick));
                color *= lerp(1, light, 0.5); // La mitad, como el humo: de noche no se apaga del todo.

                float rim = pow(1 - saturate(dot(normal, view)), 2.2);
                color += _GlowColor.rgb * (_Glow * (rim * 0.8 + vein * 0.16));
                float alpha = saturate(lerp(_Thin, _Thick, thick) + rim * 0.4 + vein * 0.12);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
