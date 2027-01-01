// La onda de la guadaña (ver MoonWave): una pincelada en media luna, tendida en el plano del tajo. La malla es una rejilla
// (x = de la punta izquierda a la derecha, -1..1; y = del filo, 0, a la cola, 1) y aquí se le da la forma, así todas comparten malla.
// De delante atrás: el filo casi blanco, la luz violeta y la tinta, que se rasga en cerdas. Alfa premultiplicado, bordes limpios.
Shader "GranVia/Arsenal/MoonWave"
{
    Properties
    {
        _Half("Media anchura (m)", Float) = 1
        _Curve("Lo que se quedan atrás las puntas (partes de la media anchura)", Float) = 0.6
        _Tail("Lo que mide hacia atrás en el centro (m)", Float) = 1
        _Rise("Lo que se levanta la cola (m)", Float) = 0.5
        _Drawn("Trazo dado, de derecha a izquierda", Range(0, 1)) = 1
        _Gone("Deshecha", Range(0, 1)) = 0
        _Seed("Semilla", Float) = 0
        _Run("Metros recorridos", Float) = 0
        _Ahead("Metros por delante de los que aún se la ve", Float) = 2.5
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+100" "RenderPipeline" = "UniversalPipeline" }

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

            CBUFFER_START(UnityPerMaterial)
                float _Half, _Curve, _Tail, _Rise, _Drawn, _Gone, _Seed, _Run, _Ahead;
            CBUFFER_END

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 at : TEXCOORD0; // x -1..1, y 0..1
                float fog : TEXCOORD1;
            };

            float Taper(float u) { return pow(saturate(1.0 - u * u), 0.75); }

            Varyings Vertex(float4 input : POSITION)
            {
                float u = input.x, v = input.y, taper = Taper(u);
                // La cola se levanta desde el mismo filo, como la cara de una hoja: plana, se vería de canto.
                float3 local = float3(u * _Half, _Rise * taper * pow(v, 0.85), -_Curve * _Half * u * u - _Tail * taper * v);
                Varyings output;
                float3 world = TransformObjectToWorld(local);
                output.position = TransformWorldToHClip(world);
                // A los que acaba de cortar, que aún están de pie, les pasa por delante: se prueba el fondo como si estuviera algo más cerca.
                float3 toEye = GetCameraPositionWS() - world;
                float away = length(toEye);
                float4 nearer = TransformWorldToHClip(world + toEye / max(away, 1e-3) * min(_Ahead, away * 0.35));
                output.position.z = nearer.z / nearer.w * output.position.w;
                output.at = float2(u, v);
                output.fog = ComputeFogFactor(output.position.z);
                return output;
            }

            float Hash(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1.0), f.x), f.y);
            }

            float Crisp(float value, float edge)
            {
                return saturate((value - edge) / max(fwidth(value), 1e-4) + 0.5);
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float u = input.at.x, v = input.at.y, taper = Taper(u);
                float metres = u * _Half;
                // Cerdas: muy largas a lo ancho (por donde ha ido la hoja) y finas hacia atrás. Corren hacia la izquierda, con el golpe.
                float2 along = float2(metres * 0.55 + _Run * 0.22 + _Seed, v * 9.0 + _Seed * 3.0);
                float bristle = Noise(along) * 0.62 + Noise(along * float2(2.3, 2.6) + 7.0) * 0.38;
                float clump = Noise(float2(metres * 1.1 + _Run * 0.3 + _Seed * 5.0, v * 2.2 - _Run * 0.12));

                // Cuánta pintura queda aquí: toda en el filo, cada vez menos hacia la cola.
                float paint = 1.0 - v + (bristle - 0.5) * 1.1 * smoothstep(0.08, 0.6, v) + (clump - 0.5) * 0.35 * v;
                // Al deshacerse se abre desde las puntas y desde la cola.
                float worn = _Gone * (1.25 + 0.5 * u * u);
                float limit = 0.2 + worn;
                float alpha = Crisp(paint - (bristle - 0.5) * _Gone * 0.8, limit);

                // El trazo nace en la punta derecha y corre a la izquierda con la hoja; su frente va rasgado en cerdas.
                float stroke = (1.0 - u) * 0.5 + (bristle - 0.5) * 0.16;
                alpha *= _Drawn >= 1.0 ? 1.0 : Crisp(_Drawn * 1.1 - stroke, 0.0);

                // Bandas limpias, como el resto de la tinta del juego. El filo nunca baja de píxel y medio.
                float pixel = fwidth(v);
                float edgeWidth = max(0.07 * taper + 0.015, pixel * 1.5);
                float edge = 1.0 - smoothstep(edgeWidth - pixel, edgeWidth + pixel, v);
                float glow = Crisp(0.25 + (bristle - 0.5) * 0.5 - v, 0.0);
                float mid = Crisp(0.56 + (bristle - 0.5) * 0.6 - v, 0.0);
                float rim = 1.0 - Crisp(paint - (bristle - 0.5) * _Gone * 0.8, limit + 0.07);

                float3 color = float3(0.012, 0.007, 0.02);
                color = lerp(color, float3(0.30, 0.13, 0.95), rim * 0.8);
                color = lerp(color, float3(0.17, 0.065, 0.55), mid);
                color = lerp(color, lerp(float3(0.30, 0.13, 1.25), float3(0.50, 0.27, 1.9), Crisp(bristle, 0.47)), glow); // Dos tonos: se ven las cerdas.
                color = lerp(color, float3(2.1, 1.6, 3.6), edge * (1.0 - 0.6 * _Gone));

                float cover = lerp(0.86, 1.0, max(edge, glow));
                color = MixFog(color, input.fog);
                alpha *= cover;
                return half4(color * alpha, alpha);
            }
            ENDHLSL
        }
    }
}
