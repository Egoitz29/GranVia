// Cielo de cúmulos volumétricos (referencia: el cielo de Unharvest). Cénit de azul hondo, horizonte cálido y
// brumoso con el resplandor del sol, cúmulos altos marchados en volumen (bases planas y oscuras, cabezas de
// coliflor encendidas por el sol, ribete plateado a contraluz), cirros finos muy altos y una bandada de pájaros.
// La luz de las nubes es la luz principal de la escena, así que de noche las alumbra la luna.
// CityAtmosphere mueve los colores según se apaga la ciudad: mediodía, tarde dorada, ocaso, hora azul y noche.
Shader "GranVia/City/SkyVolumetric"
{
    Properties
    {
        _SkyTop("Cénit", Color) = (0.10, 0.26, 0.62, 1)
        _SkyMiddle("Medio", Color) = (0.34, 0.56, 0.86, 1)
        _SkyHorizon("Horizonte", Color) = (0.86, 0.84, 0.78, 1)
        _CloudLit("Nube al sol", Color) = (1, 0.97, 0.92, 1)
        _CloudShade("Nube en sombra", Color) = (0.42, 0.45, 0.52, 1)
        _CloudCover("Nubosidad", Range(0, 1)) = 0.45
        _CloudDensity("Densidad de las nubes", Range(0.5, 30)) = 12
        _CloudScale("Escala de los cúmulos", Range(0.02, 1)) = 0.3
        _CloudDetail("Escala del detalle", Range(0.1, 4)) = 1.8
        _CloudSteps("Pasos del volumen", Range(12, 64)) = 44
        _CloudWind("Viento (km/s, xz)", Vector) = (0.012, 0.004, 0, 0)
        _Cirrus("Cirros", Range(0, 1)) = 0.55
        _Haze("Bruma en el horizonte", Range(0, 0.1)) = 0.028
        _SunGlow("Halo del sol", Color) = (1, 0.85, 0.6, 1)
        _SunDisc("Disco del sol", Float) = 14
        _SunSize("Tamaño del sol", Float) = 0.03
        _Birds("Pájaros", Range(0, 1)) = 0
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
                float _CloudCover, _CloudDensity, _CloudScale, _CloudDetail, _CloudSteps, _Cirrus, _Haze;
                float _SunDisc, _SunSize, _Birds, _Stars, _Moon;
            CBUFFER_END

            #define PAL(hex) SRGBToLinear(float3(((hex) >> 16 & 0xFF) / 255.0, ((hex) >> 8 & 0xFF) / 255.0, ((hex) & 0xFF) / 255.0))

            // Geometría del cielo, en kilómetros: el que mira está sobre una Tierra curva, y los cúmulos viven en
            // una capa entre CLOUD_BOTTOM y CLOUD_TOP. La curvatura hace que las nubes se junten en el horizonte.
            #define EARTH_RADIUS 6371.0
            #define CLOUD_BOTTOM 1.0
            #define CLOUD_TOP 2.9
            #define CIRRUS_HEIGHT 9.0
            #define MAX_MARCH 40.0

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
                [loop] for (int i = 0; i < octaves; i++)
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
                [loop] for (int i = 0; i < octaves; i++)
                {
                    value += amplitude * Noise(p);
                    total += amplitude;
                    p = p.yzx * 2.03 + float3(3.1, 7.7, 1.9);
                    amplitude *= 0.5;
                }

                return value / total;
            }

            // Henyey-Greenstein normalizada para que la dispersión uniforme valga 1.
            float Phase(float cosine, float g)
            {
                float g2 = g * g;
                return (1.0 - g2) / pow(max(1.0 + g2 - 2.0 * g * cosine, 1e-4), 1.5);
            }

            // Distancia hasta salir por arriba de una esfera de radio EARTH_RADIUS + height (el que mira está dentro).
            float RayToShell(float3 d, float height)
            {
                float b = d.y * EARTH_RADIUS;
                float c = 2.0 * EARTH_RADIUS * height + height * height;
                return -b + sqrt(b * b + c);
            }

            float HeightOf(float3 p)
            {
                return length(p + float3(0, EARTH_RADIUS, 0)) - EARTH_RADIUS;
            }

            // ---------- Cúmulos ----------

            // Forma en planta: dónde hay nube y lo alta que sube la torre (0..1).
            float Column(float2 xz)
            {
                float2 w = xz * _CloudScale + _Time.y * _CloudWind.xy * _CloudScale;
                w += 0.6 * float2(Noise(w * 0.6 + 5.2), Noise(w * 0.6 + 1.3)) - 0.3; // Torcer el ruido: formas menos de manchas.
                float shape = Fbm(w, 4);
                shape = saturate((shape - 0.5) * 2.4 + 0.5); // El fbm de valor se queda cerca de 0.5: estirarlo.
                float threshold = lerp(0.72, 0.08, _CloudCover);
                return saturate((shape - threshold) / 0.5);
            }

            // Altura (0..1 de la capa) a la que empieza cada nube: no todas comparten el mismo plano de base.
            // Las pequeñas (columna baja) arrancan más arriba; el ruido la sube o la baja un poco (puede caer bajo 0).
            float BaseLift(float2 xz, float column)
            {
                return 0.08 * (Noise(xz * 0.8 + 3.7) * 2.0 - 1.0) + 0.2 * (1.0 - column);
            }

            // Campo de la nube: base casi plana, cabeza redonda; > 0 dentro.
            float Field(float column, float h, float lift)
            {
                // sqrt: la cabeza sale redonda (cúpula) en vez de en cono. La base sube con pendiente suave para
                // redondearse en vez de cortarse a regla.
                float field = sqrt(column) * 1.05 - h - 0.12;
                return min(field, (h - lift) * 3.0);
            }

            float Density(float3 p, float h, out float columnOut)
            {
                float column = Column(p.xz);
                columnOut = column;
                float field = Field(column, h, BaseLift(p.xz, column));
                if (field <= -0.3) return 0; // Lejos de cualquier nube: ni se mira el detalle.

                // Coliflor: bultos redondos (ruido "billow") que se comen y abomban el borde, más arriba que abajo.
                float3 q = p * _CloudDetail + float3(_Time.y * _CloudWind.x, -_Time.y * 0.004, _Time.y * _CloudWind.y) * _CloudDetail;
                float detail = Fbm(q, 4);
                float billow = 1.0 - abs(detail * 2.0 - 1.0);
                float bump = billow - 0.62;
                // Lo que abomba solo cuenta dentro de la planta de una nube: si no, las crestas del ruido dibujan hilos sueltos.
                bump = min(bump, 0.0) + max(bump, 0.0) * saturate(column * 3.0);
                // Abajo también pesa: los bultos desgastan la base y rompen la línea recta.
                field += bump * lerp(0.5, 0.6, saturate(h));
                return saturate(field * 7.0);
            }

            float DensityCheap(float3 p)
            {
                float h = (HeightOf(p) - CLOUD_BOTTOM) / (CLOUD_TOP - CLOUD_BOTTOM);
                if (h < -0.1 || h > 1.0) return 0;
                float column = Column(p.xz);
                return saturate(Field(column, h, BaseLift(p.xz, column)) * 4.0);
            }

            // Marcha por la capa de nubes. Devuelve la luz dispersada (rgb) y la transmitancia (a).
            float4 MarchClouds(float3 d, float3 sunDirection, float3 sunColor, float3 skyBehind, float jitter, out float hitDistance)
            {
                // Un poco por debajo de la capa: ahí caben las bases que BaseLift baja.
                float t0 = RayToShell(d, CLOUD_BOTTOM - 0.16);
                float t1 = min(RayToShell(d, CLOUD_TOP), t0 + MAX_MARCH);
                hitDistance = t0;

                // Pasos de 60 m como mucho (si no, rayas en los bordes al mirar bajo), con _CloudSteps de mínimo.
                int steps = (int)clamp(ceil((t1 - t0) / 0.06), _CloudSteps, 96.0);
                float dt = (t1 - t0) / steps;
                float t = t0 + dt * jitter;

                float cosine = dot(d, sunDirection);
                float phase = min(lerp(Phase(cosine, 0.62), Phase(cosine, -0.2), 0.35), 6.0);
                float3 sunLight = sunColor * 0.75;

                float3 scattered = 0;
                float transmittance = 1.0;
                float weightedDistance = 0, weight = 0;

                [loop] for (int i = 0; i < steps; i++)
                {
                    float3 p = d * t;
                    float h = (HeightOf(p) - CLOUD_BOTTOM) / (CLOUD_TOP - CLOUD_BOTTOM);
                    float column;
                    float density = Density(p, h, column);

                    if (density > 0.001)
                    {
                        // Sombra hacia el sol: pocos pasos cada vez más largos, con la forma barata.
                        float lightDepth = 0;
                        float stepLength = 0.12;
                        float3 lp = p;
                        [unroll] for (int j = 0; j < 5; j++)
                        {
                            lp += sunDirection * stepLength;
                            lightDepth += DensityCheap(lp) * stepLength;
                            stepLength *= 1.8;
                        }

                        lightDepth *= _CloudDensity;
                        // Beer con un poco de dispersión múltiple (las sombras no se van a negro) y "polvo":
                        // los bordes que dan la espalda al sol se oscurecen, como la coliflor de un cúmulo.
                        float beer = exp(-lightDepth) + 0.3 * exp(-lightDepth * 0.18);
                        float powder = 1.0 - exp(-density * _CloudDensity * 0.35 - 0.15);
                        float3 direct = sunLight * _CloudLit.rgb * beer * lerp(1.0, powder, 0.6) * phase;

                        // Luz del cielo: la base, plana y gris; la cabeza, con un toque del azul de arriba.
                        float3 ambient = lerp(_CloudShade.rgb * 0.55, lerp(_CloudShade.rgb, _SkyMiddle.rgb, 0.35) * 1.1, saturate(h));

                        float sigma = density * _CloudDensity;
                        float stepTransmittance = exp(-sigma * dt);
                        scattered += transmittance * (direct + ambient) * (1.0 - stepTransmittance);
                        weightedDistance += t * transmittance * (1.0 - stepTransmittance);
                        weight += transmittance * (1.0 - stepTransmittance);
                        transmittance *= stepTransmittance;

                        if (transmittance < 0.02) break;
                    }

                    t += dt;
                }

                if (weight > 0) hitDistance = weightedDistance / weight;

                // Perspectiva aérea: las nubes lejanas se pierden en la bruma del horizonte.
                float haze = 1.0 - exp(-hitDistance * _Haze);
                scattered = lerp(scattered, skyBehind * (1.0 - transmittance), haze);
                return float4(scattered, transmittance);
            }

            // ---------- Pájaros ----------

            float Segment(float2 p, float2 a, float2 b)
            {
                float2 pa = p - a, ba = b - a;
                float k = saturate(dot(pa, ba) / dot(ba, ba));
                return length(pa - ba * k);
            }

            float Birds(float3 d)
            {
                float time = _Time.y;
                float azimuth = atan2(d.x, d.z);
                float2 center = float2(1.3 + 0.35 * sin(time * 0.009), 0.32 + 0.05 * sin(time * 0.013));
                float2 local = (float2(azimuth, d.y) - center) * float2(45.0 * sqrt(saturate(1 - d.y * d.y)), 45.0);
                local.x += time * 0.25; // La bandada avanza.
                float2 flock = (float2(azimuth, d.y) - center) * 45.0 / float2(14.0, 4.0);
                float pixel = max(length(fwidth(local)), 1e-4);

                float2 cell = floor(local);
                float h = Hash(cell + 31.0);
                float present = step(h, 0.45 * smoothstep(1.0, 0.35, length(flock)));
                if (present <= 0) return 0;

                float2 at = 0.5 + (float2(Hash(cell + 7.0), Hash(cell + 13.0)) - 0.5) * 0.35;
                at += 0.05 * float2(sin(time * (0.7 + h) + h * 40.0), cos(time * (0.9 + h) + h * 17.0));
                float size = lerp(0.16, 0.26, Hash(cell + 3.0));
                float2 q = (frac(local) - at) / size;
                q.x = abs(q.x);

                float flap = sin(time * (6.0 + 5.0 * h) + h * 60.0);
                float2 elbow = float2(0.5, 0.18 + flap * 0.22);
                float2 tip = float2(1.0, 0.1 + flap * 0.55);
                float dist = min(Segment(q, float2(0, 0), elbow), Segment(q, elbow, tip)) * size;
                return 1.0 - smoothstep(0.03, 0.03 + pixel, dist);
            }

            // ---------- Cielo ----------

            float4 Fragment(Varyings input) : SV_Target
            {
                float3 d = normalize(input.direction);
                float3 sunDirection = normalize(_MainLightPosition.xyz);
                float up = saturate(d.y);
                float day = saturate(1 - _Moon * 25.0); // En cuanto hay luna, la luz principal ya no es el sol.
                float cosine = dot(d, sunDirection);

                // Degradado continuo: azul hondo arriba, que se aclara y se calienta hacia la bruma del horizonte.
                float3 sky = lerp(_SkyHorizon.rgb, _SkyMiddle.rgb, smoothstep(0.0, 0.32, pow(up, 0.8)));
                sky = lerp(sky, _SkyTop.rgb, smoothstep(0.12, 0.95, up));
                sky *= lerp(1.0, 0.82, smoothstep(0.55, 1.0, up)); // El cénit, más oscuro y saturado.

                // Resplandor del sol: halo de Mie alrededor y una franja cálida pegada al horizonte de su lado.
                float2 toSun = normalize(sunDirection.xz + 1e-4);
                float facing = saturate(dot(normalize(d.xz + 1e-4), toSun) * 0.5 + 0.5);
                float horizonGlow = pow(facing, 4.0) * exp(-up * 6.0);
                float mie = Phase(cosine, 0.8) * 0.012 + pow(saturate(cosine), 24.0) * 0.35;
                sky += _SunGlow.rgb * (horizonGlow * 0.55 + mie) * day;
                float3 skyClear = sky;

                // Estrellas: puntos y, las más brillantes, cruces de cuatro puntas que titilan.
                if (_Stars > 0.01 && d.y > 0)
                {
                    float3 cellPos = d * 150.0;
                    float h = Hash(cellPos);
                    float3 inCell = frac(cellPos) - 0.5;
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

                // Luna: disco de hueso con mares lisos y un halo suave.
                if (_Moon > 0.001)
                {
                    float3 m = normalize(_MoonDirection.xyz);
                    float3 side = normalize(cross(float3(0, 1, 0), m));
                    float3 top = cross(m, side);
                    float2 q = float2(dot(d, side), dot(d, top)) / 0.06;
                    float r = length(q);
                    float front = step(0, dot(d, m));
                    float px = fwidth(r) + 1e-4;
                    float moonDisc = saturate((1.0 - r) / px + 0.5) * front;
                    float maria = step(length(q - float2(-0.3, 0.25)), 0.32) + step(length(q - float2(0.28, -0.2)), 0.22) + step(length(q - float2(0.1, 0.45)), 0.14);
                    float3 moon = lerp(PAL(0xEDDEBD), PAL(0xC9BFA8), saturate(maria));
                    moon *= 1.0 - 0.12 * step(0.55, dot(q, normalize(float2(0.7, -0.7))));
                    sky = lerp(sky, moon * 1.6, moonDisc * _Moon);
                    sky += PAL(0x94ADFF) * 0.12 * exp(-max(r - 1.0, 0) * 0.9) * _Moon * front * (1 - moonDisc);
                }

                // Disco del sol, suave, detrás de las nubes.
                float size = max(_SunSize, 0.005);
                float angle = acos(clamp(cosine, -1.0, 1.0));
                float disc = 1.0 - smoothstep(size * 0.8, size, angle);
                sky += _SunGlow.rgb * disc * _SunDisc * 0.12 * day * (1 - smoothstep(0.0, -0.02, d.y));

                if (d.y > 0.0)
                {
                    float3 sunColor = _MainLightColor.rgb;
                    float fade = smoothstep(0.0, 0.05, d.y);

                    // Cirros: pinceladas largas y deshilachadas muy altas, por detrás de los cúmulos.
                    if (_Cirrus > 0.01)
                    {
                        float2 c = d.xz * RayToShell(d, CIRRUS_HEIGHT) * 0.035 + _Time.y * _CloudWind.xy * 0.05;
                        float2 streak = float2(c.x * 0.35 + c.y * 0.2, c.y * 1.6 - c.x * 0.3);
                        float wisp = Fbm(streak + 0.8 * Fbm(c * 0.8 + 11.0, 3), 5);
                        wisp = smoothstep(0.52, 0.85, wisp) * smoothstep(0.35, 0.6, Fbm(c * 0.25 + 40.0, 2));
                        float3 cirrusColor = _CloudLit.rgb * sunColor * 0.55 * (1.0 + Phase(cosine, 0.7) * 0.25) + _CloudShade.rgb * 0.35;
                        float cirrusHaze = exp(-RayToShell(d, CIRRUS_HEIGHT) * _Haze * 0.35);
                        sky = lerp(sky, cirrusColor, wisp * _Cirrus * 0.55 * fade * cirrusHaze);
                    }

                    // Cúmulos en volumen.
                    float jitter = InterleavedGradientNoise(input.positionCS.xy, 0);
                    float hitDistance;
                    float4 clouds = MarchClouds(d, sunDirection, sunColor, lerp(skyClear, _SkyHorizon.rgb, 0.4), jitter, hitDistance);
                    sky = sky * lerp(1.0, clouds.a, fade) + clouds.rgb * fade;
                }

                // Bandada a lo lejos, de día, por delante de todo (fuera de ramas: usa derivadas de pantalla).
                if (_Birds > 0.01 && day > 0.01)
                {
                    float bird = Birds(d) * _Birds * day * (1 - _Stars) * step(0.02, d.y);
                    sky = lerp(sky, lerp(skyClear, PAL(0x1E1A1E), 0.8), bird);
                }

                sky = lerp(sky, _GroundColor.rgb, smoothstep(0.0, -0.05, d.y));
                return float4(sky, 1);
            }
            ENDHLSL
        }
    }
}
