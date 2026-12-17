// Cielo pixelado (referencia: el cielo de How to Fish). Degradado azul limpio que se blanquea en la bruma del
// horizonte, nubes en volumen (marchadas en 3D, con sombra propia) y un sol de píxeles con halo escalonado,
// luna también de píxeles y estrellas cuadradas.
//
// La bóveda es curva: las nubes viven en una cáscara sobre un mundo pequeño (radio _Curvature, en alturas de
// nube), así que bajan hacia el horizonte como una cúpula en vez de como un techo plano. Los píxeles del cielo
// son bloques sobre esa cúpula: cada bloque lanza un solo rayo, así que se ven bloques nítidos con el volumen
// de la nube sombreado dentro, y se aplastan hacia el horizonte.
//
// CityAtmosphere mueve los colores según se apaga la ciudad: mediodía, tarde dorada, ocaso, hora azul y noche.
// El cielo volumétrico realista sigue en CitySkyVolumetric.shader (GranVia/City/SkyVolumetric), con las mismas
// propiedades de color: basta con cambiar el shader de Sky.mat para volver a él.
Shader "GranVia/City/Sky"
{
    Properties
    {
        _SkyTop("Cénit", Color) = (0.24, 0.47, 0.76, 1)
        _SkyMiddle("Medio", Color) = (0.45, 0.68, 0.89, 1)
        _SkyHorizon("Horizonte", Color) = (0.78, 0.87, 0.94, 1)
        _CloudLit("Nube al sol", Color) = (0.96, 0.98, 1, 1)
        _CloudShade("Nube en sombra", Color) = (0.56, 0.70, 0.86, 1)
        _CloudCover("Nubosidad", Range(0, 1)) = 0.44
        _CloudOpacity("Opacidad de las nubes", Range(0, 1)) = 0.9
        _CloudScale("Escala de las nubes", Range(0.3, 8)) = 1.8
        _CloudDetail("Escala del detalle 3D", Range(1, 30)) = 9
        _CloudDensity("Densidad de las nubes", Range(5, 120)) = 45
        _CloudSteps("Pasos del volumen", Range(8, 48)) = 24
        _CloudTones("Tonos de sombra", Range(2, 16)) = 7
        _CloudWind("Viento (xz)", Vector) = (0.006, 0.002, 0, 0)
        _Curvature("Radio de la cúpula", Range(2, 40)) = 6
        _Pixel("Bloques por unidad de la cúpula", Range(20, 400)) = 150
        _SunPixel("Tamaño de bloque del sol (rad)", Range(0.001, 0.03)) = 0.0035
        _Grain("Grano de bloque", Range(0, 0.1)) = 0.02
        _Haze("Bruma del horizonte", Range(0, 1)) = 0.75
        _SunGlow("Halo del sol", Color) = (1, 0.92, 0.75, 1)
        _SunDisc("Disco del sol", Float) = 14
        _SunSize("Tamaño del sol", Float) = 0.04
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
                float4 _CloudWind;
                float _CloudCover, _CloudOpacity, _CloudScale, _CloudDetail, _CloudDensity, _CloudSteps, _CloudTones;
                float _Curvature, _Pixel, _SunPixel, _Grain, _Haze;
                float _SunDisc, _SunSize, _Stars, _Moon;
            CBUFFER_END

            #define PAL(hex) SRGBToLinear(float3(((hex) >> 16 & 0xFF) / 255.0, ((hex) >> 8 & 0xFF) / 255.0, ((hex) & 0xFF) / 255.0))

            // Capa de nubes, en alturas de nube: la base a 1 y la cima a 1 + CLOUD_THICKNESS.
            #define CLOUD_BOTTOM 1.0
            #define CLOUD_THICKNESS 0.38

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

            // ---------- Ruido ----------

            uint Mix(uint n)
            {
                n ^= n >> 16; n *= 0x7FEB352Du;
                n ^= n >> 15; n *= 0x846CA68Bu;
                n ^= n >> 16;
                return n;
            }

            float Hash(float2 p)
            {
                uint2 q = uint2(int2(floor(p)));
                return float(Mix(q.x * 1597334677u ^ q.y * 3812015801u)) * (1.0 / 4294967295.0);
            }

            float Hash(float3 p)
            {
                uint3 q = uint3(int3(floor(p)));
                return float(Mix(q.x * 1597334677u ^ q.y * 3812015801u ^ q.z * 2798796415u)) * (1.0 / 4294967295.0);
            }

            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
            }

            float Noise(float3 p)
            {
                float3 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = lerp(lerp(Hash(i), Hash(i + float3(1, 0, 0)), f.x), lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y);
                float b = lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x), lerp(Hash(i + float3(0, 1, 1)), Hash(i + float3(1, 1, 1)), f.x), f.y);
                return lerp(a, b, f.z);
            }

            float Fbm(float2 p, int octaves)
            {
                float value = 0, amplitude = 0.5, total = 0;
                const float2x2 turn = float2x2(0.8, 0.6, -0.6, 0.8);
                for (int i = 0; i < octaves; i++)
                {
                    value += amplitude * Noise(p);
                    total += amplitude;
                    p = mul(turn, p) * 2.02 + 7.1;
                    amplitude *= 0.5;
                }

                return value / total;
            }

            float Fbm(float3 p, int octaves)
            {
                float value = 0, amplitude = 0.5, total = 0;
                for (int i = 0; i < octaves; i++)
                {
                    value += amplitude * Noise(p);
                    total += amplitude;
                    p = p.yzx * 2.03 + float3(3.1, 7.7, 1.9);
                    amplitude *= 0.5;
                }

                return value / total;
            }

            // ---------- Cúpula ----------

            // Distancia hasta la cáscara de altura h sobre un mundo de radio _Curvature (el que mira, en el suelo).
            float RayToShell(float3 d, float h)
            {
                float b = d.y * _Curvature;
                return -b + sqrt(b * b + 2.0 * _Curvature * h + h * h);
            }

            float HeightOf(float3 p)
            {
                return length(p + float3(0, _Curvature, 0)) - _Curvature;
            }

            // Disco de píxeles: coordenadas angulares alrededor de una dirección, redondeadas al centro del bloque.
            float PixelRadius(float3 d, float3 center, float block, out float2 q)
            {
                float3 side = normalize(cross(abs(center.y) > 0.99 ? float3(1, 0, 0) : float3(0, 1, 0), center));
                float3 top = cross(center, side);
                q = (floor(float2(dot(d, side), dot(d, top)) / block) + 0.5) * block;
                return dot(d, center) > 0 ? length(q) : 1e3;
            }

            // ---------- Nubes ----------

            // Planta de las nubes: dónde hay nube y lo gorda que es (0..1). Algo tumbadas en la dirección del viento.
            float Column(float2 xz)
            {
                float2 s = xz * _CloudScale + _Time.y * _CloudWind.xy * _CloudScale;
                s = float2(s.x * 0.75 + s.y * 0.2, s.y * 1.5 - s.x * 0.25);
                s += 0.6 * float2(Noise(s * 0.7 + 3.7), Noise(s * 0.7 + 9.1)) - 0.3;
                float shape = Fbm(s, 4);
                float threshold = lerp(0.66, 0.40, _CloudCover);
                return saturate((shape - threshold) / 0.2);
            }

            // Base algo plana, lomo redondo; > 0 dentro.
            float Field(float column, float h)
            {
                return min(column * 1.05 - h - 0.06, h * 6.0);
            }

            float Density(float3 p, float h)
            {
                float field = Field(Column(p.xz), h);
                if (field <= -0.2) return 0;
                float3 q = p * _CloudDetail + float3(_CloudWind.x, -0.002, _CloudWind.y) * _Time.y * _CloudDetail;
                float detail = Fbm(q, 2);
                field -= (1.0 - detail) * lerp(0.16, 0.34, saturate(h));
                return saturate(field * 6.0);
            }

            float DensityCheap(float3 p)
            {
                float h = (HeightOf(p) - CLOUD_BOTTOM) / CLOUD_THICKNESS;
                if (h < 0.0 || h > 1.0) return 0;
                return saturate(Field(Column(p.xz), h) * 5.0);
            }

            // Un rayo por bloque a través de la capa. Devuelve el color de la nube (rgb, ya multiplicado por su
            // opacidad) y la transmitancia (a).
            float4 MarchClouds(float3 d, float3 sunDirection, float3 skyBehind)
            {
                float t0 = RayToShell(d, CLOUD_BOTTOM);
                float t1 = min(RayToShell(d, CLOUD_BOTTOM + CLOUD_THICKNESS), t0 + 2.5);
                int steps = (int)_CloudSteps;
                float dt = (t1 - t0) / steps;
                float t = t0 + dt * 0.5;

                float lum = Luminance(_MainLightColor.rgb);
                float3 tint = lerp(1.0, _MainLightColor.rgb / max(lum, 1e-3), 0.5);
                float sunStrength = saturate(lum * 2.0);
                float forward = pow(saturate(dot(d, sunDirection)), 8.0);
                float tones = max(_CloudTones, 2.0) - 1.0;

                float3 color = 0;
                float transmittance = 1.0;
                float hitDistance = t0;
                bool hit = false;

                [loop] for (int i = 0; i < steps; i++)
                {
                    float3 p = d * t;
                    float h = (HeightOf(p) - CLOUD_BOTTOM) / CLOUD_THICKNESS;
                    float density = Density(p, h);

                    if (density > 0.001)
                    {
                        if (!hit) { hitDistance = t; hit = true; }

                        // Sombra propia: unos pocos pasos hacia el sol.
                        float lightDepth = 0;
                        float stepLength = 0.03;
                        float3 lp = p;
                        [unroll] for (int j = 0; j < 4; j++)
                        {
                            lp += sunDirection * stepLength;
                            lightDepth += DensityCheap(lp) * stepLength;
                            stepLength *= 2.0;
                        }

                        float beer = saturate(exp(-lightDepth * _CloudDensity) + 0.25 * exp(-lightDepth * _CloudDensity * 0.2));
                        beer = floor(beer * tones + 0.5) / tones; // Sombra en escalones, como un modelo de pocos tonos.

                        float3 ambient = _CloudShade.rgb * lerp(0.82, 1.05, saturate(h));
                        float3 lit = _CloudLit.rgb * tint * (1.0 + forward * 0.6);
                        float3 sampleColor = lerp(ambient, lit, beer * sunStrength);

                        float stepTransmittance = exp(-density * _CloudDensity * dt);
                        color += transmittance * sampleColor * (1.0 - stepTransmittance);
                        transmittance *= stepTransmittance;
                        if (transmittance < 0.03) break;
                    }

                    t += dt;
                }

                // Opacidad y bruma: hacia el horizonte (más lejos en la cúpula) se funden con el cielo.
                float coverage = (1.0 - transmittance) * _CloudOpacity;
                color *= _CloudOpacity;
                float horizonDistance = sqrt(2.0 * _Curvature + 1.0);
                float haze = pow(saturate((hitDistance - 1.0) / max(horizonDistance - 1.0, 1e-3)), 1.6) * _Haze;
                color = lerp(color, skyBehind * coverage, haze);
                return float4(color, 1.0 - coverage);
            }

            // ---------- Cielo ----------

            float4 Fragment(Varyings input) : SV_Target
            {
                float3 d = normalize(input.direction);
                float3 sunDirection = normalize(_MainLightPosition.xyz);
                float day = saturate(1 - _Moon * 25.0); // En cuanto hay luna, la luz principal ya no es el sol.

                // Bloque de la cúpula: se toma el punto donde el rayo toca la base de las nubes, se redondea al
                // centro de su bloque y se rehace la dirección. Cielo y nubes se calculan con esa dirección.
                float3 dq = d;
                float2 cell = 0;
                if (d.y > 0.0)
                {
                    float2 hitXZ = d.xz * RayToShell(d, CLOUD_BOTTOM);
                    cell = floor(hitXZ * _Pixel);
                    float2 q = (cell + 0.5) / _Pixel;
                    float outer = _Curvature + CLOUD_BOTTOM;
                    float y = sqrt(max(outer * outer - dot(q, q), 0.0)) - _Curvature;
                    dq = normalize(float3(q.x, max(y, 1e-4), q.y));
                }

                float up = saturate(dq.y);

                // Degradado limpio: azul arriba que se aclara hasta la bruma blanquecina del horizonte.
                float3 sky = lerp(_SkyHorizon.rgb, _SkyMiddle.rgb, smoothstep(0.0, 0.35, up));
                sky = lerp(sky, _SkyTop.rgb, smoothstep(0.25, 1.0, up));

                // Lado del sol, un poco más claro y cálido.
                float2 toSun = normalize(sunDirection.xz + 1e-4);
                float facing = saturate(dot(normalize(dq.xz + 1e-4), toSun) * 0.5 + 0.5);
                sky = lerp(sky, _SunGlow.rgb, pow(facing, 4.0) * exp(-up * 7.0) * 0.35 * day);

                // Grano de bloque en toda la bóveda (se apaga cerca del horizonte, donde los bloques ya no se ven).
                float grain = (Hash(cell + 91.0) - 0.5) * _Grain * smoothstep(0.02, 0.2, up);
                sky *= 1.0 + grain;
                float3 skyClear = sky;

                // Estrellas: píxeles cuadrados que titilan.
                if (_Stars > 0.01 && d.y > 0)
                {
                    float h = Hash(d * 220.0);
                    float twinkle = 0.6 + 0.4 * sin(_Time.y * (1.0 + 2.5 * frac(h * 913.0)) + h * 400.0);
                    float star = step(0.9965, h) * twinkle;
                    float3 starColor = lerp(PAL(0xF3EAD8), PAL(0xFFD08A), frac(h * 77.0));
                    sky = lerp(sky, starColor * 1.5, saturate(star * _Stars * smoothstep(0.03, 0.25, d.y)));
                }

                // Sol de píxeles: disco lleno que satura (el bloom le pone el brillo) y dos anillos de halo escalonados.
                float sunSize = max(_SunSize, 0.01);
                float2 sq;
                float sr = PixelRadius(d, sunDirection, _SunPixel, sq);
                float sunDiscMask = step(sr, sunSize);
                float halo = 0.16 * step(sr, sunSize * 1.45) + 0.08 * step(sr, sunSize * 2.1) + 0.12 * exp(-sr / (sunSize * 3.0));
                sky = lerp(sky, _SunGlow.rgb, saturate(halo) * day * (1 - sunDiscMask));
                float3 sunColor = lerp(_SunGlow.rgb, float3(1, 1, 1), 0.65) * (1.0 + _SunDisc * 0.18);
                sky = lerp(sky, sunColor, sunDiscMask * day);

                // Luna de píxeles: hueso con mares y un halo azulado escalonado.
                if (_Moon > 0.001)
                {
                    float3 m = normalize(_MoonDirection.xyz);
                    float2 mq;
                    float mr = PixelRadius(d, m, _SunPixel, mq);
                    float moonSize = 0.045;
                    float moonDisc = step(mr, moonSize);
                    float2 u = mq / moonSize;
                    float maria = step(length(u - float2(-0.3, 0.25)), 0.32) + step(length(u - float2(0.28, -0.2)), 0.22) + step(length(u - float2(0.1, 0.45)), 0.14);
                    float3 moon = lerp(PAL(0xEDDEBD), PAL(0xC9BFA8), saturate(maria)) * 1.6;
                    float glow = 0.12 * step(mr, moonSize * 1.5) + 0.06 * step(mr, moonSize * 2.2);
                    sky = lerp(sky, PAL(0x94ADFF), glow * _Moon * (1 - moonDisc));
                    sky = lerp(sky, moon, moonDisc * _Moon);
                }

                // Nubes en volumen, por delante del sol y la luna.
                if (d.y > 0.0)
                {
                    float4 clouds = MarchClouds(dq, sunDirection, lerp(skyClear, _SkyHorizon.rgb, 0.5));
                    clouds.rgb *= 1.0 + grain;
                    float fade = smoothstep(0.0, 0.04, up);
                    sky = sky * lerp(1.0, clouds.a, fade) + clouds.rgb * fade;
                }

                // Bruma pegada al horizonte, blanquecina y suave.
                sky = lerp(sky, lerp(_SkyHorizon.rgb, float3(1, 1, 1), 0.15 * day), exp(-up * 22.0) * _Haze * 0.6);
                sky = lerp(sky, _GroundColor.rgb, smoothstep(0.0, -0.05, d.y));
                return float4(sky, 1);
            }
            ENDHLSL
        }
    }
}
