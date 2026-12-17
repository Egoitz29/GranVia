// Cielo pintado (Docs/GuiaDeEstilo.md): degradado en franjas suaves, como dado a brocha, sol y luna planos con
// halos escalonados, nubes gordas en dos tonos con borde limpio y estrellas en cruz. CityAtmosphere mueve los
// colores según se apaga la ciudad: del azul de mediodía al ocaso, la hora azul y la medianoche de tinta.
Shader "GranVia/City/Sky"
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
        _SunDisc("Disco del sol", Float) = 14
        _SunSize("Tamaño del sol", Float) = 0.03
        _Stars("Estrellas", Range(0, 1)) = 0
        _Moon("Luna", Range(0, 1)) = 0
        _MoonDirection("Dirección de la luna", Vector) = (0.8, 0.42, 0.25, 0)
        _GroundColor("Bajo el horizonte", Color) = (0.7, 0.68, 0.64, 1)
        _Bands("Franjas del degradado", Float) = 7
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
                float _CloudCover, _SunDisc, _SunSize, _Stars, _Moon, _Bands;
            CBUFFER_END

            #define PAL(hex) SRGBToLinear(float3(((hex) >> 16 & 0xFF) / 255.0, ((hex) >> 8 & 0xFF) / 255.0, ((hex) & 0xFF) / 255.0))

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

            float Hash(float2 p)
            {
                uint2 q = uint2(int2(p)) * uint2(1597334677u, 3812015801u);
                uint n = (q.x ^ q.y) * 1597334677u;
                n ^= n >> 15;
                return float(n) * (1.0 / 4294967295.0);
            }
            float Hash3(float3 p) { p = frac(p * 0.3183 + 0.1); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }

            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
            }

            float Fbm(float2 p, int octaves)
            {
                float value = 0, amplitude = 0.5;
                float2x2 turn = float2x2(0.8, 0.6, -0.6, 0.8);
                for (int i = 0; i < octaves; i++)
                {
                    value += amplitude * Noise(p);
                    p = mul(turn, p) * 2.03 + 7.1;
                    amplitude *= 0.5;
                }

                return value;
            }

            // Escalón suave: t en franjas de 1/bands con el paso entre una y otra difuminado (pincelada).
            float Paint(float t, float bands)
            {
                float x = t * bands;
                return (floor(x) + smoothstep(0.35, 0.65, frac(x))) / bands;
            }

            // Nubes gordas: pocas octavas (formas redondas, sin ruido fino) y un umbral estrecho (borde limpio).
            float Cloud(float2 p, float edgeWidth)
            {
                float shape = Fbm(p + 0.25 * Fbm(p * 0.5 + 3.0, 2), 3);
                float edge = lerp(0.68, 0.34, _CloudCover);
                return smoothstep(edge, edge + edgeWidth, shape);
            }

            float4 Fragment(Varyings input) : SV_Target
            {
                float3 d = normalize(input.direction);
                float3 sunDirection = _MainLightPosition.xyz;
                float up = saturate(d.y);
                float bands = max(_Bands, 1.0);

                // Degradado pintado: horizonte, medio y cénit, cada tramo en franjas suaves.
                float low = Paint(smoothstep(0.0, 0.25, up), bands * 0.5);
                float high = Paint(smoothstep(0.12, 0.9, up), bands);
                float3 sky = lerp(_SkyHorizon.rgb, _SkyMiddle.rgb, low);
                sky = lerp(sky, _SkyTop.rgb, high);

                // Resplandor del sol pegado al horizonte: una mancha ancha y cálida, también en franjas.
                float cosine = dot(d, sunDirection);
                float day = saturate(1 - _Moon * 25.0); // En cuanto hay luna, la luz principal ya no es el sol.
                float2 toSun = normalize(sunDirection.xz + 1e-4);
                float facing = saturate(dot(normalize(d.xz + 1e-4), toSun) * 0.5 + 0.5);
                float horizonGlow = Paint(pow(facing, 3.0) * smoothstep(0.45, 0.0, up), 4.0);
                sky = lerp(sky, _SunGlow.rgb, horizonGlow * 0.45 * day);

                // Sol: disco plano y dos halos escalonados.
                float size = max(_SunSize, 0.005);
                float angle = acos(clamp(cosine, -1.0, 1.0));
                float disc = 1.0 - smoothstep(size * 0.92, size, angle);
                float halo = 0.22 * (1.0 - smoothstep(size * 2.3, size * 2.45, angle)) + 0.12 * (1.0 - smoothstep(size * 4.0, size * 4.2, angle));
                sky = lerp(sky, _SunGlow.rgb, halo * day);

                // Estrellas: puntos y, las más brillantes, cruces de cuatro puntas que titilan.
                if (_Stars > 0.01 && d.y > 0)
                {
                    float3 cell = floor(d * 150.0);
                    float h = Hash3(cell);
                    float3 inCell = frac(d * 150.0) - 0.5;
                    float3 axisA = normalize(cross(d, float3(0, 1, 0.001)));
                    float3 axisB = cross(d, axisA);
                    float2 s = float2(dot(inCell, axisA), dot(inCell, axisB));
                    float bright = step(0.997, h);
                    float twinkle = 0.65 + 0.35 * sin(_Time.y * (1.0 + 2.5 * frac(h * 913.0)) + h * 400.0);
                    float dot_ = step(0.991, h) * smoothstep(0.16, 0.08, length(s));
                    float cross_ = bright * max(smoothstep(0.05, 0.0, abs(s.x)) * smoothstep(0.45, 0.0, abs(s.y)),
                                                smoothstep(0.05, 0.0, abs(s.y)) * smoothstep(0.45, 0.0, abs(s.x))) * twinkle;
                    float star = max(dot_, cross_);
                    float3 starColor = lerp(PAL(0xF3EAD8), PAL(0xFFD08A), frac(h * 77.0));
                    sky = lerp(sky, starColor * 1.4, saturate(star * _Stars * smoothstep(0.03, 0.25, d.y)));
                }

                // Luna: disco plano de hueso con mares lisos, borde limpio y halos escalonados.
                float moonDisc = 0;
                if (_Moon > 0.001)
                {
                    float3 m = normalize(_MoonDirection.xyz);
                    float3 side = normalize(cross(float3(0, 1, 0), m));
                    float3 top = cross(m, side);
                    float2 q = float2(dot(d, side), dot(d, top)) / 0.06;
                    float r = length(q);
                    float front = step(0, dot(d, m));
                    float px = fwidth(r) + 1e-4;
                    moonDisc = saturate((1.0 - r) / px + 0.5) * front;
                    float maria = step(length(q - float2(-0.3, 0.25)), 0.32) + step(length(q - float2(0.28, -0.2)), 0.22) + step(length(q - float2(0.1, 0.45)), 0.14);
                    float3 moon = lerp(PAL(0xEDDEBD), PAL(0xC9BFA8), saturate(maria));
                    moon *= 1.0 - 0.12 * step(0.55, dot(q, normalize(float2(0.7, -0.7)))) ; // Una cara en sombra, recortada.
                    sky = lerp(sky, moon * 1.6, moonDisc * _Moon);
                    float glow = 0.16 * smoothstep(1.62, 1.58, r) + 0.08 * smoothstep(2.25, 2.2, r) + 0.035 * smoothstep(3.0, 2.9, r);
                    sky = lerp(sky, PAL(0x94ADFF), glow * _Moon * front * (1 - moonDisc));
                }

                // Nubes en el plano del cielo: cúmulos redondos en dos tonos y un borde claro del lado del sol.
                if (d.y > 0.01)
                {
                    float2 plane = d.xz / (d.y + 0.12);
                    float2 drift = _Time.y * float2(0.004, 0.0015);
                    float2 p = plane * 0.45 + drift;
                    float density = Cloud(p, 0.05);
                    float2 sunStep = toSun * 0.09;
                    float shaded = Cloud(p + sunStep, 0.05);
                    float3 cloud = lerp(_CloudLit.rgb, _CloudShade.rgb, step(0.5, shaded) * 0.85);
                    float rimLight = saturate(density - Cloud(p - sunStep * 0.6, 0.05));
                    cloud = lerp(cloud, _SunGlow.rgb * 1.1, rimLight * 0.6 * day);
                    float fade = smoothstep(0.01, 0.12, d.y);
                    sky = lerp(sky, cloud, density * fade * 0.95);

                    // Velos altos: pinceladas largas y lisas.
                    float veil = smoothstep(0.58, 0.64, Fbm(plane * float2(0.18, 0.7) + drift * 2.0 + 20.0, 3));
                    sky = lerp(sky, _CloudLit.rgb, veil * 0.18 * fade * (1 - density));
                }

                sky += _SunGlow.rgb * disc * _SunDisc * 0.12 * day * (1 - smoothstep(0.0, -0.02, d.y));
                sky = lerp(sky, _GroundColor.rgb, smoothstep(0.0, -0.05, d.y));
                return float4(sky, 1);
            }
            ENDHLSL
        }
    }
}
