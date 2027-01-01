// El agujero negro del lanzagranadas (ver BlackHole.cs). Un cuadrado que mira siempre a la cámara; en cada píxel se sigue un rayo de luz
// que la gravedad tuerce. De ahí sale todo: la calle se deforma alrededor, el disco de tinta se ve también por encima y por debajo de la
// bola aunque esté detrás, y el canto lleva un aro de luz.
// Las medidas van en radios del horizonte (_Radius metros). La bola negra se ve 2,6 veces mayor que él.
Shader "GranVia/Arsenal/BlackHole"
{
    Properties
    {
        _Radius("Radio del horizonte (m)", Float) = 0.25
        _Lens("Cuánto tuerce la calle", Range(0, 1)) = 1
        _DiskOuter("Hasta dónde llega el disco (radios)", Float) = 7.5
        _DiskNormal("Eje del disco", Vector) = (0.2, 1, 0.1, 0)
        _Spin("Giro del disco (rad)", Float) = 0
        _Flow("Lo que ha caído hacia dentro", Float) = 0
        _Flash("Destello del aro", Float) = 0
        _HotColor("Disco, por dentro", Color) = (0.95, 0.88, 1, 1)
        _MidColor("Disco, en medio", Color) = (0.45, 0.24, 1, 1)
        _InkColor("Disco, tinta", Color) = (0.045, 0.02, 0.085, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+20" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha, Zero One
            ZTest LEqual
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _HotColor, _MidColor, _InkColor;
                float4 _DiskNormal;
                float _Radius, _Lens, _DiskOuter, _Spin, _Flow, _Flash;
            CBUFFER_END

            #define REACH 12.0       // Hasta aquí (radios) tuerce la luz.
            #define SHADOW 2.598     // Lo que ocupa la bola negra.
            #define DISK_INNER 2.3
            #define STEPS 44
            #define BEHIND 7.0       // Metros a los que se supone la calle de detrás.

            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 world : TEXCOORD0;
            };

            Varyings Vertex(float4 position : POSITION)
            {
                // Cuadrado de 1 × 1, orientado aquí: así vale para cualquier cámara.
                float3 center = TransformObjectToWorld(float3(0, 0, 0));
                float3 toEye = _WorldSpaceCameraPos - center;
                float distance = max(length(toEye), 0.01);
                float3 forward = toEye / distance;
                float3 right = normalize(cross(abs(forward.y) > 0.98 ? float3(0, 0, 1) : float3(0, 1, 0), forward));
                float3 up = cross(forward, right);
                float sphere = REACH * _Radius;
                float share = saturate(sphere / distance);
                float halfSize = sphere * min(2.5, rsqrt(max(1e-3, 1.0 - share * share)));

                Varyings output;
                output.world = center + (right * position.x + up * position.y) * (2.0 * halfSize);
                output.position = TransformWorldToHClip(output.world);
                return output;
            }

            float Hash(float2 cell)
            {
                uint n = (uint)(int)cell.x * 73856093u ^ (uint)(int)cell.y * 19349663u;
                n = (n ^ (n >> 13)) * 1274126177u;
                return ((n ^ (n >> 16)) & 0xffffu) / 65535.0;
            }

            // Ruido que se repite cada «wrap» en x, para que el disco no tenga costura.
            float Noise(float2 p, float wrap)
            {
                float2 cell = floor(p), f = p - cell;
                f = f * f * (3.0 - 2.0 * f);
                float x0 = cell.x - wrap * floor(cell.x / wrap);
                float x1 = x0 + 1.0 >= wrap ? 0.0 : x0 + 1.0;
                return lerp(lerp(Hash(float2(x0, cell.y)), Hash(float2(x1, cell.y)), f.x),
                            lerp(Hash(float2(x0, cell.y + 1.0)), Hash(float2(x1, cell.y + 1.0)), f.x), f.y);
            }

            // El disco donde lo cruza el rayo: pinceladas en espiral que caen hacia dentro. Color ya multiplicado por su alfa.
            float4 Disk(float3 hit, float3 ray, float3 normal, float3 side, float3 ahead)
            {
                float radius = length(hit);
                float outer = max(_DiskOuter, DISK_INNER + 0.01);
                float across = (radius - DISK_INNER) / (outer - DISK_INNER);
                if (across <= 0.0 || across >= 1.0)
                {
                    return 0;
                }

                float turn = atan2(dot(hit, ahead), dot(hit, side)) + 2.4 * log(radius) + _Spin;
                float around = turn / TWO_PI;
                float depth = log(radius) * 5.0 + _Flow;
                float broad = Noise(float2(around * 9.0, depth * 0.9), 9.0);
                float fine = Noise(float2(around * 22.0 + broad * 1.5, depth * 2.6), 22.0);
                float stroke = broad * 0.58 + fine * 0.42;

                // Por fuera se deshilacha; por dentro es casi macizo.
                float edge = smoothstep(0.0, 0.07, across);
                float threshold = lerp(0.14, 0.68, across * across);
                float body = smoothstep(threshold, threshold + 0.16, stroke) * edge;
                float bright = smoothstep(0.42, 0.72, stroke + 0.32 * (1.0 - across));

                float heat = pow(1.0 - across, 2.2);
                float3 glow = lerp(_MidColor.rgb * 0.9, _HotColor.rgb * 2.6, heat) * (0.25 + 1.6 * heat + 0.35 * (1.0 - across));

                // El lado que viene hacia la cámara brilla más que el que se va.
                float toward = dot(normalize(cross(normal, hit)), -ray);
                glow *= 1.0 + 0.55 * toward;

                float3 color = lerp(_InkColor.rgb, glow, bright * saturate(1.15 - across));
                float alpha = body * lerp(0.95, 0.8, across);
                return float4(color * alpha, alpha);
            }

            float4 Fragment(Varyings input) : SV_Target
            {
                float3 center = TransformObjectToWorld(float3(0, 0, 0));
                float3 eye = (_WorldSpaceCameraPos - center) / _Radius;
                float3 straight = normalize(input.world - _WorldSpaceCameraPos);

                float along = dot(eye, straight);
                float miss = length(eye - straight * along); // A cuánto pasaría el rayo si fuera recto.
                clip(REACH - miss);
                float enter = max(0.0, -along - sqrt(max(0.0, REACH * REACH - miss * miss)));

                float3 normal = normalize(_DiskNormal.xyz);
                float3 side = normalize(cross(normal, float3(0.31, 0.12, 0.94)));
                float3 ahead = cross(normal, side);

                float3 p = eye + straight * enter;
                float3 ray = straight;
                float3 moment = cross(p, ray);
                float pull = 1.5 * dot(moment, moment);
                float closest = length(p);
                float4 disk = 0;
                float height = dot(p, normal);

                [loop] for (int i = 0; i < STEPS; i++)
                {
                    float r2 = dot(p, p), r = sqrt(r2);
                    if (r < 1.0 || (r > REACH + 0.5 && dot(p, ray) > 0.0) || disk.a > 0.98)
                    {
                        break;
                    }

                    float stride = clamp(r * 0.13, 0.08, 1.4);
                    ray = ray - p * (pull * stride / (r2 * r2 * r));
                    float3 next = p + ray * stride;
                    float nextHeight = dot(next, normal);
                    if (height * nextHeight < 0.0)
                    {
                        float3 hit = lerp(p, next, height / (height - nextHeight));
                        disk += Disk(hit, normalize(ray), normal, side, ahead) * (1.0 - disk.a);
                    }

                    p = next;
                    height = nextHeight;
                    closest = min(closest, length(p));
                }

                // La calle, vista por donde sale el rayo.
                float screenDepth = -TransformWorldToView(center).z;
                float2 here = GetNormalizedScreenSpaceUV(input.position);
                float sceneHere = LinearEyeDepth(SampleSceneDepth(here), _ZBufferParams);
                float bend = _Lens * smoothstep(REACH, SHADOW * 1.4, miss);
                float3 leaving = normalize(lerp(straight, normalize(ray), bend));
                float3 from = input.world; // El plano del agujero.
                float4 clipAt = TransformWorldToHClip(from + leaving * BEHIND);
                float4 clipStraight = TransformWorldToHClip(from + straight * BEHIND);
                float2 shift = 0;
                if (clipAt.w > 0.1 && clipStraight.w > 0.1)
                {
                    shift = clipAt.xy / clipAt.w - clipStraight.xy / clipStraight.w;
                    shift *= float2(0.5, 0.5 * _ProjectionParams.x);
                }

                // Sin salirse de la pantalla y sin coger a los que están por delante del agujero.
                float2 there = here + shift;
                there = abs(frac(there * 0.5) * 2.0 - 1.0);
                there = 1.0 - there; // Al salirse por un borde, vuelve como en un espejo.
                if (LinearEyeDepth(SampleSceneDepth(there), _ZBufferParams) < screenDepth - 0.1)
                {
                    there = here;
                }

                float3 street = SampleSceneColor(there);
                float shade = smoothstep(SHADOW * 2.9, SHADOW, miss);
                street *= lerp(float3(1, 1, 1), float3(0.2, 0.14, 0.32), shade * shade * _Lens); // Cerca de la bola se traga la luz.

                float blur = max(fwidth(miss), 0.02);
                float black = smoothstep(SHADOW + blur, SHADOW - blur, miss);
                float ring = exp(-max(0.0, miss - SHADOW) * 5.5) * (1.0 - black);
                float halo = exp(-max(0.0, miss - SHADOW) * 1.1) * (1.0 - black);

                // La calle torcida se funde con la de verdad en el borde, y donde el suelo corta el agujero.
                float lens = smoothstep(REACH, REACH * 0.72, miss) * saturate((sceneHere - screenDepth) / 0.7) * saturate(_Lens * 4.0);
                float cover = max(lens, black);
                float3 color = street * (1.0 - black) * cover;
                color += (_HotColor.rgb * (1.3 + 2.5 * _Flash) * ring + _MidColor.rgb * (0.16 + 0.9 * _Flash) * halo) * saturate(_Lens * 2.0);

                color = color * (1.0 - disk.a) + disk.rgb;
                cover = cover + disk.a - cover * disk.a;

                // Con la cabeza metida dentro se quita de en medio: si no, la pantalla se quedaría negra.
                float apart = saturate((length(eye) * _Radius - 0.8) / 0.9);
                return float4(color, cover) * lerp(0.15, 1.0, apart);
            }
            ENDHLSL
        }
    }
}
