// Manchas de sangre. Todas en una sola llamada (Graphics.RenderPrimitives): cada instancia es un quad que se construye
// en el vértice a partir de un StructuredBuffer. La forma es procedural (sin textura) y low poly, como recortada en
// papel: un charco de lados rectos con picos, partido en caras de tono parecido, y unas salpicaduras en rombo. Sin
// borde oscuro, para que los charcos vecinos se junten en uno. Rojo vivo mientras está fresca; al cabo de un par de
// minutos se vuelve tinta (la ciudad se mancha de la Muerte). Las manchas pequeñas son las de cada gota que cae.
Shader "GranVia/BloodStain"
{
    Properties
    {
        _ColorLight ("Cara clara", Color) = (0.80, 0.085, 0.07, 1)
        _ColorDeep ("Cara oscura", Color) = (0.69, 0.06, 0.06, 1)
        _ColorDry ("Seca: tinta parda", Color) = (0.165, 0.09, 0.09, 1) // #2A1717
        _GrowTime ("Segundos en extenderse", Float) = 1.4
        _FreshTime ("Segundos en rojo vivo", Float) = 100
        _DryTime ("Segundos hasta ser tinta", Float) = 160
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-50" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "BloodStain"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #pragma multi_compile_fog
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "BloodLight.hlsl"

            #define TAU 6.2831853

            struct Stain
            {
                float3 position;
                float size;
                float3 normal;
                float spawnTime;
                float seed;
                float drip;       // 0 = charco de un cuerpo, 1 = la mancha de una gota.
                float2 direction; // Hacia dónde iba la gota (XZ): la mancha se alarga hacia allí.
            };

            StructuredBuffer<Stain> _Stains;
            float _BloodTime;
            int _Head;
            int _Capacity;
            int _Full;

            CBUFFER_START(UnityPerMaterial)
                float4 _ColorLight;
                float4 _ColorDeep;
                float4 _ColorDry;
                float _GrowTime;
                float _FreshTime;
                float _DryTime;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
                float fog : TEXCOORD3;
                nointerpolation float4 data : TEXCOORD4; // crecimiento, alfa, secado, gota
                nointerpolation float seed : TEXCOORD5;  // Interpolada bailaba en los decimales y rompía las gotas en rayas.
            };

            Varyings Vert(uint vertexID : SV_VertexID, uint instanceID : SV_InstanceID)
            {
                static const float2 corners[6] =
                {
                    float2(-1, -1), float2(1, -1), float2(1, 1),
                    float2(-1, -1), float2(1, 1), float2(-1, 1)
                };

                Varyings output = (Varyings)0;
                Stain stain = _Stains[instanceID];
                float age = _BloodTime - stain.spawnTime;
                if (age < 0.0)
                {
                    output.positionCS = float4(2, 2, 2, 1); // Su gota aún está en el aire.
                    return output;
                }

                // Base sobre el suelo (normal): girada al azar, o con el vuelo de la gota.
                float2 corner = corners[vertexID];
                float3 n = normalize(stain.normal);
                float3 helper = abs(n.y) < 0.99 ? float3(0, 1, 0) : float3(1, 0, 0);
                float3 t = normalize(cross(helper, n));
                float3 b = cross(n, t);
                float s, c;
                sincos(stain.seed * TAU, s, c);
                float3 axisX = t * c + b * s;
                float2 stretch = 1.0;
                if (stain.drip > 0.5 && dot(stain.direction, stain.direction) > 0.01)
                {
                    float3 along = float3(stain.direction.x, 0, stain.direction.y);
                    axisX = normalize(along - n * dot(along, n));
                    stretch = float2(1.35, 0.8);
                }

                float3 axisY = cross(n, axisX);

                // El quad ya tiene el tamaño final: el charco crece dentro (en el fragmento), y las salpicaduras de
                // fuera pueden caer antes de que llegue.
                float3 positionWS = stain.position + n * 0.025
                    + (axisX * corner.x * stretch.x + axisY * corner.y * stretch.y) * stain.size;

                // Las más viejas se desvanecen cuando el anillo está a punto de reutilizarlas.
                float alpha = 1.0;
                if (_Full != 0)
                {
                    int ringAge = (_Head - (int)instanceID - 1 + _Capacity) % _Capacity; // 0 = la más nueva
                    alpha = 1.0 - saturate((ringAge - _Capacity * 0.9) / (_Capacity * 0.1));
                }

                output.positionCS = TransformWorldToHClip(positionWS);
                output.uv = corner;
                output.positionWS = positionWS;
                output.normalWS = n;
                output.fog = ComputeFogFactor(output.positionCS.z);
                output.data = float4(saturate(age / (stain.drip > 0.5 ? 0.12 : max(_GrowTime, 0.01))), alpha,
                    smoothstep(_FreshTime, _DryTime, age), stain.drip);
                output.seed = stain.seed;
                return output;
            }

            // Paso limpio de un píxel de ancho.
            float Crisp(float value, float width)
            {
                return saturate(value / max(width, 1e-4) + 0.5);
            }

            // Esquina k del charco: ángulo repartido a trompicones y radio suelto; una de cada tres es un pico.
            float2 PoolCorner(float k, float count, float seed, float drip)
            {
                float wrapped = k - count * floor(k / count);
                float angle = (k + 0.6 * (BloodHash(seed + wrapped * 7.3) - 0.5)) / count * TAU;
                float loose = BloodHash(seed + wrapped * 4.1 + 1.0);
                float spike = step(0.68, BloodHash(seed + wrapped * 2.9 + 5.0));
                float pool = lerp(0.42, 0.56, loose) + spike * (0.1 + 0.28 * loose);
                float splat = lerp(0.3, 0.5, loose) + spike * 0.45;
                float radius = lerp(pool, splat, drip);
                return float2(angle, radius);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float seed = floor(input.seed * 4096.0) * 0.137;
                float drip = input.data.w;
                float2 uv = input.uv;
                float pixel = max(length(ddx(uv)), length(ddy(uv)));

                // Se extiende deprisa y se asienta.
                float grow = input.data.x;
                float spread = 0.25 + 0.75 * (1.0 - pow(1.0 - grow, 3.0));

                // Charco: polígono irregular. Se busca la cara (cuña) en la que cae el píxel y la distancia a su lado.
                float count = drip > 0.5 ? 9.0 : 15.0 + floor(BloodHash(seed + 11.0) * 5.0);
                float angle = atan2(uv.y, uv.x);
                angle += angle < 0.0 ? TAU : 0.0;
                float k = floor(angle / TAU * count);
                float2 p0 = PoolCorner(k, count, seed, drip);
                float2 p1 = PoolCorner(k + 1.0, count, seed, drip);
                if (angle < p0.x)
                {
                    k -= 1.0;
                    p1 = p0;
                    p0 = PoolCorner(k, count, seed, drip);
                }
                else if (angle > p1.x)
                {
                    k += 1.0;
                    p0 = p1;
                    p1 = PoolCorner(k + 1.0, count, seed, drip);
                }

                float2 a = float2(cos(p0.x), sin(p0.x)) * p0.y * spread;
                float2 b = float2(cos(p1.x), sin(p1.x)) * p1.y * spread;
                float2 side = b - a;
                float2 outward = normalize(float2(side.y, -side.x));
                float pool = Crisp(dot(a - uv, outward), pixel);

                // Salpicaduras sueltas en rombo, apuntando hacia fuera. Caen mientras el charco crece.
                float drops = 0.0;
                float dropTone = 0.0;
                if (drip < 0.5)
                {
                    [unroll]
                    for (int i = 0; i < 6; i++)
                    {
                        float at = BloodHash(seed + i * 3.1) * TAU;
                        float distance = 0.66 + 0.26 * BloodHash(seed + i * 5.7);
                        float size = (0.025 + 0.05 * BloodHash(seed + i * 8.3)) * saturate((grow - 0.02 * i) * 6.0);
                        float2 direction = float2(cos(at), sin(at));
                        float2 d = uv - direction * distance;
                        float along = abs(dot(d, direction)) * 0.6;
                        float across = abs(dot(d, float2(-direction.y, direction.x)));
                        float inside = Crisp(size - along - across, pixel) * step(0.001, size);
                        dropTone = inside > drops ? BloodHash(seed + i * 1.3) : dropTone;
                        drops = max(drops, inside);
                    }
                }

                float coverage = max(pool, drops);
                clip(coverage - 0.01);

                // Cada cuña, un tono: se ve facetado sin marcar el borde.
                float wedge = BloodHash(seed + (k - count * floor(k / count)) * 6.1 + 3.0);
                half3 albedo = lerp(_ColorDeep.rgb, _ColorLight.rgb, pool > 0.5 ? wedge : dropTone);
                albedo = lerp(albedo, _ColorDry.rgb, input.data.z * 0.92);

                half3 color = BloodLight(albedo, input.positionWS, input.normalWS, input.positionCS);
                return half4(MixFog(color, input.fog), coverage * input.data.y);
            }
            ENDHLSL
        }
    }
}
