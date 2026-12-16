// Cielo de Madrid: degradado con tres colores, sol con halo, nubes que pasan, y de noche luna y estrellas.
// CityAtmosphere mueve los colores según se apaga la ciudad.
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

            float Density(float2 p, int octaves)
            {
                float shape = Fbm(p + 0.35 * Fbm(p * 0.6 + 3.0, 2), octaves);
                float edge = lerp(0.72, 0.24, _CloudCover);
                return smoothstep(edge, edge + 0.24, shape);
            }

            float4 Fragment(Varyings input) : SV_Target
            {
                float3 d = normalize(input.direction);
                float3 sunDirection = _MainLightPosition.xyz;
                float up = saturate(d.y);

                float3 sky = lerp(_SkyHorizon.rgb, _SkyMiddle.rgb, smoothstep(0.0, 0.22, up));
                sky = lerp(sky, _SkyTop.rgb, smoothstep(0.12, 0.85, up));

                // Sol: disco, halo corto y resplandor ancho en el horizonte.
                float cosine = dot(d, sunDirection);
                float day = saturate(1 - _Moon * 25.0); // En cuanto hay luna, la luz principal ya no es el sol.
                float glow = pow(saturate(cosine), 24) * 0.35 + pow(saturate(cosine), 5) * 0.16 + pow(saturate(cosine), 300) * 0.8;
                sky += _SunGlow.rgb * glow * day * (1 + 0.8 * (1 - up));
                float disc = smoothstep(cos(_SunSize * 1.25), cos(_SunSize), cosine);

                // Estrellas.
                if (_Stars > 0.01 && d.y > 0)
                {
                    float3 cell = floor(d * 190.0);
                    float h = Hash3(cell);
                    float3 inCell = frac(d * 190.0) - 0.5;
                    float star = step(0.9935, h) * smoothstep(0.42, 0.0, length(inCell));
                    star *= 0.55 + 0.45 * sin(_Time.y * (1.0 + 3.0 * frac(h * 913.0)) + h * 400.0);
                    sky += star * _Stars * smoothstep(0.02, 0.3, d.y) * lerp(float3(0.8, 0.88, 1), float3(1, 0.85, 0.7), frac(h * 77.0)) * 1.6;
                }

                // Luna con mares y halo.
                float moonDisc = 0;
                if (_Moon > 0.001)
                {
                    float3 m = normalize(_MoonDirection.xyz);
                    float3 side = normalize(cross(float3(0, 1, 0), m));
                    float3 top = cross(m, side);
                    float2 q = float2(dot(d, side), dot(d, top)) / 0.055;
                    float r = length(q);
                    float facing = step(0, dot(d, m));
                    moonDisc = smoothstep(1.0, 0.96, r) * facing;
                    float maria = 0.72 + 0.4 * Fbm(q * 1.6 + 4.0, 4);
                    float limb = sqrt(saturate(1 - r * r));
                    sky = lerp(sky, float3(1.0, 0.97, 0.88) * maria * (0.5 + 0.5 * limb) * 1.5, moonDisc * _Moon);
                    sky += float3(0.35, 0.42, 0.6) * _Moon * facing * (0.35 * exp(-max(r - 1, 0) * 0.9) + 0.12 * exp(-r * 0.12)) * (1 - moonDisc);
                }

                sky += _SunGlow.rgb * disc * _SunDisc * day;

                // Nubes en dos capas: cúmulos con luz del lado del sol y velos altos.
                if (d.y > 0.015)
                {
                    float2 plane = d.xz / (d.y + 0.11);
                    float2 drift = _Time.y * float2(0.0045, 0.0018);
                    float2 p = plane * 0.62 + drift;
                    float density = Density(p, 5);
                    float2 toSun = normalize(sunDirection.xz + 1e-4) * 0.11;
                    float shaded = saturate(0.55 * Density(p + toSun, 3) + 0.55 * Density(p + toSun * 2.2, 3));
                    float3 cloud = lerp(_CloudLit.rgb, _CloudShade.rgb, shaded * 0.85);
                    cloud += _SunGlow.rgb * pow(saturate(cosine), 8) * (1 - density) * 1.1 * day; // Borde de plata.
                    float fade = smoothstep(0.015, 0.16, d.y);
                    sky = lerp(sky, cloud, density * fade * 0.93);

                    float veil = smoothstep(0.45, 0.85, Fbm(plane * float2(0.25, 0.9) + drift * 2.0 + 20.0, 4));
                    sky = lerp(sky, _CloudLit.rgb, veil * 0.22 * fade * (1 - density));
                }

                sky = lerp(sky, _GroundColor.rgb, smoothstep(0.0, -0.06, d.y));
                return float4(sky, 1);
            }
            ENDHLSL
        }
    }
}
