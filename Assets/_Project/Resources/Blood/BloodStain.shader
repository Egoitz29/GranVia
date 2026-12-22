// Manchas de sangre. Todas en una sola llamada (Graphics.RenderPrimitives): cada instancia es un quad que se construye
// en el vértice a partir de un StructuredBuffer. La forma es procedural (sin textura): un charco de contorno ondulado
// con lenguas redondeadas (72 esquinas), partido en caritas irregulares de tono parecido, y gotas alrededor. Sin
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

            // Lo que define el contorno de una mancha; igual para todas las esquinas.
            struct Outline
            {
                float count;     // Esquinas.
                float4 phase;    // Giro de cada onda.
                float base;      // Radio medio.
                float4 wave;     // Altura de cada onda (2, 3, 5 y 9 por vuelta).
                float4 tongueAt; // Lenguas: hacia dónde salen, cuánto y cómo de anchas.
                float4 tongueLength;
                float4 tongueWidth;
                float spread;    // Cuánto se ha extendido.
            };

            float4 BloodHash4(float n)
            {
                return frac(sin(n + float4(0.0, 3.7, 7.9, 12.3)) * 43758.5453);
            }

            Outline MakeOutline(float seed, float drip, float spread)
            {
                Outline o;
                o.count = drip > 0.5 ? 32.0 : 72.0;
                o.phase = BloodHash4(seed + 1.0) * TAU;
                o.base = lerp(0.49, 0.44, drip);
                o.wave = lerp(float4(0.06, 0.045, 0.026, 0.011), float4(0.05, 0.05, 0.03, 0.0), drip)
                    * (0.5 + BloodHash4(seed + 21.0));
                o.tongueAt = BloodHash4(seed + 43.0) * TAU;
                float4 reach = BloodHash4(seed + 67.0);
                o.tongueLength = reach * reach * lerp(0.26, 0.42, drip);
                o.tongueWidth = lerp(0.16, 0.38, BloodHash4(seed + 89.0));
                o.spread = spread;
                return o;
            }

            // Esquina k del contorno: ángulo (algo irregular) y radio. Las lenguas avanzan después que el cuerpo.
            float2 PoolCorner(float k, Outline o, float seed)
            {
                float wrapped = k - o.count * floor(k / o.count);
                float angle = (k + 0.5 * (BloodHash(seed + wrapped * 7.3) - 0.5)) / o.count * TAU;
                float4 waves = sin(angle * float4(2.0, 3.0, 5.0, 9.0) + o.phase);
                float4 away = abs(frac((angle - o.tongueAt) / TAU + 0.5) - 0.5) * TAU / o.tongueWidth;
                float4 tongues = exp(-away * away) * o.tongueLength;
                float radius = (o.base + dot(waves, o.wave)) * o.spread
                    + max(max(tongues.x, tongues.y), max(tongues.z, tongues.w)) * o.spread * o.spread;
                return float2(angle, min(radius, 0.96));
            }

            // Caritas: celdas irregulares de lados rectos. Devuelve el centro de la que contiene el punto (xy) y su azar (z).
            float3 Facet(float2 p, float seed)
            {
                float2 cell = floor(p);
                float best = 1e6;
                float3 result = 0.0;
                [unroll]
                for (int y = -1; y <= 1; y++)
                {
                    [unroll]
                    for (int x = -1; x <= 1; x++)
                    {
                        float2 id = cell + float2(x, y);
                        float4 random = BloodHash4(seed + dot(id, float2(17.13, 59.71)));
                        float2 center = id + 0.12 + 0.76 * random.xy;
                        float2 d = center - p;
                        float squared = dot(d, d);
                        if (squared < best)
                        {
                            best = squared;
                            result = float3(center, random.z);
                        }
                    }
                }

                return result;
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

                // Charco: polígono de muchos lados. Se busca el lado que le toca al píxel y la distancia a él.
                Outline outline = MakeOutline(seed, drip, spread);
                float count = outline.count;
                float angle = atan2(uv.y, uv.x);
                angle += angle < 0.0 ? TAU : 0.0;
                float k = floor(angle / TAU * count);
                float2 p0 = PoolCorner(k, outline, seed);
                float2 p1 = PoolCorner(k + 1.0, outline, seed);
                if (angle < p0.x)
                {
                    k -= 1.0;
                    p1 = p0;
                    p0 = PoolCorner(k, outline, seed);
                }
                else if (angle > p1.x)
                {
                    k += 1.0;
                    p0 = p1;
                    p1 = PoolCorner(k + 1.0, outline, seed);
                }

                float2 a = float2(cos(p0.x), sin(p0.x)) * p0.y;
                float2 b = float2(cos(p1.x), sin(p1.x)) * p1.y;
                float2 side = b - a;
                float2 outward = normalize(float2(side.y, -side.x));
                float pool = Crisp(dot(a - uv, outward), pixel);

                // Gotas sueltas alrededor, alargadas hacia fuera: unas pocas gordas y el resto menudas. Caen mientras el
                // charco crece.
                float drops = 0.0;
                float dropTone = 0.0;
                if (drip < 0.5 && pool < 1.0)
                {
                    [unroll]
                    for (int i = 0; i < 7; i++)
                    {
                        float4 random = BloodHash4(seed + 131.0 + i * 19.1);
                        float2 direction;
                        sincos(random.x * TAU, direction.y, direction.x);
                        float size = (0.012 + 0.05 * random.z * random.z) * saturate((grow - 0.02 * i) * 6.0);
                        float2 d = uv - direction * (0.62 + 0.28 * random.y);
                        float2 local = float2(dot(d, direction) / (1.1 + 0.7 * random.w), dot(d, float2(-direction.y, direction.x)));
                        float inside = Crisp(size - length(local), pixel) * step(0.001, size);
                        dropTone = inside > drops ? random.w : dropTone;
                        drops = max(drops, inside);
                    }
                }

                float coverage = max(pool, drops);
                clip(coverage - 0.01);

                // Cada carita, un tono, algo más oscuro hacia el centro (más sangre). De lejos se funden, para que no bailen.
                float facets = drip > 0.5 ? 2.2 : 6.5; // Caritas por radio.
                float3 facet = Facet(uv * facets, seed);
                float tone = 0.65 * facet.z + 0.35 * saturate(length(facet.xy) / facets * 1.8);
                tone = lerp(tone, 0.5, smoothstep(0.15, 0.6, pixel * facets));
                half3 albedo = lerp(_ColorDeep.rgb, _ColorLight.rgb, pool > 0.5 ? tone : dropTone);
                albedo = lerp(albedo, _ColorDry.rgb, input.data.z * 0.92);

                half3 color = BloodLight(albedo, input.positionWS, input.normalWS, input.positionCS);
                return half4(MixFog(color, input.fog), coverage * input.data.y);
            }
            ENDHLSL
        }
    }
}
