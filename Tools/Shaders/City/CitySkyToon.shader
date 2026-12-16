// El cielo en low poly: degradado limpio, nubes de bolas facetadas (como las copas de los árboles), sol y luna
// de pocos lados y estrellas en rombo. Las mismas propiedades que CitySky: CityAtmosphere mueve los colores igual.
Shader "GranVia/City/Sky Toon"
{
    Properties
    {
        _SkyTop("Cénit", Color) = (0.16, 0.34, 0.68, 1)
        _SkyMiddle("Medio", Color) = (0.42, 0.62, 0.86, 1)
        _SkyHorizon("Horizonte", Color) = (0.88, 0.86, 0.78, 1)
        _CloudLit("Nube al sol", Color) = (1, 0.97, 0.92, 1)
        _CloudShade("Nube en sombra", Color) = (0.62, 0.68, 0.78, 1)
        _CloudCover("Nubosidad", Range(0, 1)) = 0.42
        _SunGlow("Halo del sol", Color) = (1, 0.85, 0.6, 1)
        _SunDisc("Disco del sol", Float) = 5
        _SunSize("Tamaño del sol", Float) = 0.055
        _Stars("Estrellas", Range(0, 1)) = 0
        _Moon("Luna", Range(0, 1)) = 0
        _MoonDirection("Dirección de la luna", Vector) = (0.8, 0.42, 0.25, 0)
        _GroundColor("Bajo el horizonte", Color) = (0.7, 0.68, 0.64, 1)
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _SkyTop, _SkyMiddle, _SkyHorizon, _CloudLit, _CloudShade, _SunGlow, _MoonDirection, _GroundColor;
                float _CloudCover, _SunDisc, _SunSize, _Stars, _Moon;
            CBUFFER_END

            #define CLOUDS 20
            #define PUFFS 6
            #define FACES 16

            // Caras de la bola, por parejas opuestas: 10 de un icosaedro y 6 que le matan los picos (w = distancia al centro).
            static const float4 Faces[FACES] =
            {
                float4(0.5774, 0.5774, 0.5774, 1), float4(-0.5774, 0.5774, 0.5774, 1),
                float4(0.5774, -0.5774, 0.5774, 1), float4(0.5774, 0.5774, -0.5774, 1),
                float4(0, 0.3568, 0.9342, 1), float4(0, -0.3568, 0.9342, 1),
                float4(0.3568, 0.9342, 0, 1), float4(-0.3568, 0.9342, 0, 1),
                float4(0.9342, 0, 0.3568, 1), float4(0.9342, 0, -0.3568, 1),
                float4(0, 0.8507, 0.5257, 1.04), float4(0, 0.8507, -0.5257, 1.04),
                float4(0.8507, 0.5257, 0, 1.04), float4(-0.8507, 0.5257, 0, 1.04),
                float4(0.5257, 0, 0.8507, 1.04), float4(-0.5257, 0, 0.8507, 1.04),
            };

            // Las bolas de una nube: x, y, radio, adelanto hacia quien mira. La nube mide 1 de medio ancho.
            static const float4 Puffs[PUFFS] =
            {
                float4(-0.84, 0.00, 0.24, 0.02), float4(-0.46, 0.14, 0.36, 0.00), float4(0.00, 0.26, 0.47, -0.05),
                float4(0.47, 0.12, 0.37, 0.00), float4(0.86, -0.01, 0.23, 0.03), float4(0.18, 0.02, 0.36, 0.26),
            };

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 direction : TEXCOORD0; };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.direction = input.positionOS.xyz;
                return output;
            }

            float Hash(float n)
            {
                uint q = uint(n + 1.0) * 1597334677u;
                q ^= q >> 15;
                q *= 3812015801u;
                q ^= q >> 13;
                return float(q) * (1.0 / 4294967295.0);
            }

            float Hash3(float3 p)
            {
                uint3 q = uint3(int3(p)) * uint3(1597334677u, 3812015801u, 2798796415u);
                uint n = (q.x ^ q.y ^ q.z) * 1597334677u;
                n ^= n >> 15;
                return float(n) * (1.0 / 4294967295.0);
            }

            // "Radio" dentro de un polígono regular: 1 en el borde.
            float Polygon(float2 q, float sides, float turn)
            {
                float wedge = TWO_PI / sides;
                float angle = atan2(q.y, q.x) + turn;
                angle -= wedge * round(angle / wedge);
                return length(q) * cos(angle) / cos(wedge * 0.5);
            }

            // Ejes para mirar hacia c: x a la derecha, y arriba.
            void Frame(float3 c, out float3 side, out float3 top)
            {
                side = normalize(cross(float3(0, 1, 0), c));
                top = cross(c, side);
            }

            // Pone encima del cielo la nube del rayo que cae en q. w = lo que mide un píxel en la nube.
            float4 Cloud(float2 q, float w, float seed, float3 sunLocal)
            {
                float4 result = 0; // rgb = luz (en x), a = cobertura.
                float nearest = -10;
                float base = -0.14;
                float cut = saturate((q.y - base) / w + 0.5); // Panza plana.
                if (cut <= 0) return 0;

                for (int i = 0; i < PUFFS; i++)
                {
                    float4 puff = Puffs[i];
                    float h = Hash(seed * 17.0 + i);
                    float radius = puff.z * (0.84 + 0.32 * h);
                    float2 local = (q - puff.xy) / radius;
                    if (dot(local, local) > 1.6) continue;

                    // Cada bola, girada a su manera.
                    float s, c;
                    sincos(h * TWO_PI, s, c);
                    float3 ray = float3(s, 0, c);
                    float3 origin = float3(local.x * c, local.y, -local.x * s);
                    float enter = -10, leave = 10;
                    float3 normal = float3(0, 0, -1);
                    for (int f = 0; f < FACES; f++)
                    {
                        float facing = dot(Faces[f].xyz, ray);
                        facing = abs(facing) < 1e-3 ? 1e-3 : facing;
                        float middle = -dot(Faces[f].xyz, origin) / facing;
                        float reach = Faces[f].w / abs(facing);
                        if (middle - reach > enter)
                        {
                            enter = middle - reach;
                            normal = -sign(facing) * Faces[f].xyz;
                        }

                        leave = min(leave, middle + reach);
                    }

                    float cover = saturate((leave - enter) * radius / (w * 4.0));
                    if (cover <= 0) continue;
                    float depth = puff.w - enter * radius; // Mayor = más cerca.
                    normal = float3(normal.x * c + normal.z * s, normal.y, -normal.x * s + normal.z * c);
                    float light = saturate(0.42 + 0.40 * dot(normal, sunLocal) + 0.30 * normal.y);
                    if (depth > nearest)
                    {
                        result.x = lerp(result.a > 0 ? result.x : light, light, cover);
                        nearest = cover > 0.5 ? depth : nearest;
                    }

                    result.a = max(result.a, cover);
                }

                result.a *= cut;
                return result;
            }

            float4 Fragment(Varyings input) : SV_Target
            {
                float3 d = normalize(input.direction);
                float pixel = max(length(fwidth(d)), 1e-5) * 0.7;
                float3 sunDirection = _MainLightPosition.xyz;
                float up = saturate(d.y);

                float3 sky = lerp(_SkyHorizon.rgb, _SkyMiddle.rgb, smoothstep(0.0, 0.26, up));
                sky = lerp(sky, _SkyTop.rgb, smoothstep(0.12, 0.85, up));

                // Estrellas: pocas, grandes y en rombo. Cada una cabe entera en su celda.
                if (_Stars > 0.01 && d.y > 0)
                {
                    const float cells = 46.0;
                    float3 cell = floor(d * cells);
                    float h = Hash3(cell);
                    float3 center = normalize(cell + 0.5);
                    float3 inside = abs(center * cells - cell - 0.5);
                    if (h > 0.90 && max(inside.x, max(inside.y, inside.z)) < 0.3)
                    {
                        float3 side, top;
                        Frame(center, side, top);
                        float2 q = float2(dot(d, side), dot(d, top)) * cells;
                        float size = 0.06 + 0.10 * frac(h * 917.0);
                        float star = saturate((size - abs(q.x) * 1.5 - abs(q.y)) / (pixel * cells) + 0.5);
                        star *= 0.65 + 0.35 * sin(_Time.y * (0.8 + 2.0 * frac(h * 313.0)) + h * 4000.0);
                        sky += star * _Stars * smoothstep(0.02, 0.25, d.y) * lerp(float3(0.8, 0.88, 1), float3(1, 0.85, 0.65), frac(h * 77.0)) * 0.9;
                    }
                }

                // Sol: un polígono con dos coronas, y el resplandor del horizonte.
                float day = saturate(1 - _Moon * 25.0); // En cuanto hay luna, la luz principal ya no es el sol.
                float cosine = dot(d, sunDirection);
                if (day > 0 && cosine > 0)
                {
                    float3 side, top;
                    Frame(sunDirection, side, top);
                    float2 q = float2(dot(d, side), dot(d, top)) / _SunSize;
                    float w = pixel / _SunSize;
                    float turn = _Time.y * 0.02;
                    sky += _SunGlow.rgb * (pow(cosine, 5) * 0.16 + pow(cosine, 24) * 0.12) * day * (1 + 0.8 * (1 - up));
                    sky += _SunGlow.rgb * saturate((3.3 - Polygon(q, 10, -turn)) / w + 0.5) * 0.10 * day;
                    sky += _SunGlow.rgb * saturate((1.9 - Polygon(q, 10, turn)) / w + 0.5) * 0.20 * day;
                    sky = lerp(sky, _SunGlow.rgb * _SunDisc, saturate((1 - Polygon(q, 10, 0)) / w + 0.5) * day);
                }

                // Luna: un polígono con cráteres planos y un lado algo más oscuro.
                if (_Moon > 0.001)
                {
                    float3 m = normalize(_MoonDirection.xyz);
                    float3 side, top;
                    Frame(m, side, top);
                    float2 q = float2(dot(d, side), dot(d, top)) / 0.07;
                    if (dot(d, m) > 0)
                    {
                        float w = pixel / 0.07;
                        sky += float3(0.35, 0.42, 0.6) * _Moon * saturate((2.5 - Polygon(q, 12, 0.1)) / w + 0.5) * 0.06;
                        sky += float3(0.35, 0.42, 0.6) * _Moon * saturate((1.6 - Polygon(q, 12, 0.2)) / w + 0.5) * 0.09;
                        float tone = 1.0;
                        tone -= 0.16 * saturate((0.34 - 0.34 * Polygon((q - float2(-0.32, 0.30)) / 0.34, 7, 0.3)) / w + 0.5);
                        tone -= 0.16 * saturate((0.24 - 0.24 * Polygon((q - float2(0.36, -0.10)) / 0.24, 6, 0.8)) / w + 0.5);
                        tone -= 0.16 * saturate((0.18 - 0.18 * Polygon((q - float2(-0.18, -0.46)) / 0.18, 6, 0.1)) / w + 0.5);
                        tone -= 0.12 * saturate((0.11 - 0.11 * Polygon((q - float2(0.28, 0.52)) / 0.11, 5, 0.5)) / w + 0.5);
                        tone *= lerp(0.82, 1, saturate((1.02 - Polygon(q - float2(-0.16, 0.12), 12, 0)) / w + 0.5));
                        sky = lerp(sky, float3(1.0, 0.95, 0.80) * tone * 1.25, saturate((1 - Polygon(q, 12, 0)) / w + 0.5) * _Moon);
                    }
                }

                // Nubes: tres alturas, repartidas en círculo, que derivan despacio. Más nubosidad = más nubes y más grandes.
                if (d.y > 0)
                {
                    for (int i = 0; i < CLOUDS; i++)
                    {
                        float h = Hash(i), h2 = Hash(i + 50.0), h3 = Hash(i + 100.0);
                        float present = saturate((_CloudCover * 1.9 - h3) * 8.0); // Crecen desde nada: no aparecen de golpe.
                        if (present <= 0.01) continue;

                        int row = i < 9 ? 0 : i < 16 ? 1 : 2;
                        float inRow = row == 0 ? i / 9.0 : row == 1 ? (i - 9) / 7.0 : (i - 16) / 4.0;
                        float turn = (inRow + 0.07 * h) * TWO_PI + row * 0.5 + _Time.y * (0.0022 + 0.0010 * row);
                        float height = (row == 0 ? 0.30 : row == 1 ? 0.58 : 0.95) + 0.14 * (h2 - 0.5);
                        float3 c = float3(cos(height) * cos(turn), sin(height), cos(height) * sin(turn));
                        float size = (0.20 + 0.11 * h) * (0.8 + 0.5 * _CloudCover) * present;
                        float along = dot(d, c);
                        if (along < cos(min(size * 1.35, 1.2))) continue;

                        float3 side, top;
                        Frame(c, side, top);
                        float2 q = float2(dot(d, side), dot(d, top)) / (along * size);
                        q.x *= h2 > 0.5 ? 1 : -1;
                        float3 sunLocal = float3(dot(sunDirection, side) * (h2 > 0.5 ? 1 : -1), dot(sunDirection, top), dot(sunDirection, c));
                        float4 cloud = Cloud(q, pixel / size, i, sunLocal);
                        float3 color = lerp(_CloudShade.rgb, _CloudLit.rgb, cloud.x);
                        color += _SunGlow.rgb * pow(saturate(cosine), 10) * 0.25 * day;
                        sky = lerp(sky, color, cloud.a);
                    }
                }

                sky = lerp(sky, _GroundColor.rgb, smoothstep(0.0, -0.06, d.y));
                return float4(sky, 1);
            }
            ENDHLSL
        }
    }
}
