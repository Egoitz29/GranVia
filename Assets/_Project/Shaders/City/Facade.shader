// Fachadas: un solo material para todo el edificio. El alfa del color de vértice dice de qué es cada cara
// (revoco, piedra, hierro, pizarra, ventana, escaparate, rótulo, toldo, barandilla, reloj) y el rgb es su color
// de la paleta (Docs/GuiaDeEstilo.md). Sin texturas escaneadas: color plano con un degradado suave de abajo
// arriba, juntas limpias donde hacen falta y el bisel de la geometría para atrapar la luz.
// Las ventanas tienen una habitación fingida detrás y de noche se encienden; cada una se apaga cuando la
// ciudad pierde a su vecino (_CityAlive).
Shader "GranVia/City/Facade"
{
    Properties
    {
        [NoScaleOffset] _Signs("Rótulos", 2D) = "black" {}
        _WindowGlow("Brillo de ventanas", Float) = 1.6
        _SignGlow("Brillo de rótulos", Float) = 1.2
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float _WindowGlow, _SignGlow;
        CBUFFER_END
        TEXTURE2D(_Signs); SAMPLER(sampler_Signs);
        #include "CityCore.hlsl"

        // Los mismos números que FacadeMaterial en C#.
        #define M_WALL 0
        #define M_STONE 1
        #define M_IRON 2
        #define M_ROOF 3
        #define M_WINDOW 4
        #define M_SHOP 5
        #define M_SIGN 6
        #define M_AWNING 7
        #define M_RAIL 8
        #define M_CLOCK 9
        #define M_NEON 10
        #define M_GOLD 11

        // Paleta (sRGB → lineal; el compilador lo resuelve con las constantes).
        #define PAL(hex) SRGBToLinear(float3(((hex) >> 16 & 0xFF) / 255.0, ((hex) >> 8 & 0xFF) / 255.0, ((hex) & 0xFF) / 255.0))
        #define C_CORNISA PAL(0xF3EAD8)
        #define C_CREMA PAL(0xEBD9BA)
        #define C_OCRE PAL(0xCF9B5C)
        #define C_TERRACOTA PAL(0xC9805F)
        #define C_PIZARRA PAL(0x4F5866)
        #define C_VERDE_FORJA PAL(0x3E5248)
        #define C_MADERA PAL(0xA8754B)
        #define C_MADERA_OSCURA PAL(0x7A5236)
        #define C_TOLDO_CRUDO PAL(0xEFE3C8)
        #define C_TOLDO_ROJO PAL(0xC8453A)
        #define C_TOLDO_VERDE PAL(0x3F7A5A)
        #define C_CRISTAL PAL(0x8FB8C9)
        #define C_CARTEL_AZUL PAL(0x2F5E9E)
        #define C_CARTEL_AMARILLO PAL(0xF0C04A)
        #define C_VENTANA PAL(0xFFD08A)
        #define C_TINTA PAL(0x171112)
        #define C_BRASA PAL(0xFF4D1F)

        int FacadeMaterial(CityVaryings input) { return (int)round(input.color.a * 15.0); }

        // Banda de ancho w centrada en 0, suavizada según lo que ocupa un píxel.
        float Band(float x, float halfWidth, float pixel)
        {
            return saturate((halfWidth - abs(x)) / max(pixel, 1e-4) + 0.5);
        }

        // Cuánto del píxel tapa (0..1): barandillas (forja o balaustres) y el faldón ondulado de los toldos.
        float FacadeCoverage(CityVaryings input)
        {
            int material = FacadeMaterial(input);
            float2 uv = input.uv; // Metros a lo largo; 0..1 en altura.
            float w = max(fwidth(uv.x), 1e-4);
            float2 uvDx = ddx(uv), uvDy = ddy(uv);
            if (material == M_NEON)
            {
                // Neón de azotea: solo las letras (alfa del atlas). La pantalla LED (uv1.y = 2) es opaca.
                if (input.uv1.y > 1.5) return 1;
                float a = SAMPLE_TEXTURE2D_GRAD(_Signs, sampler_Signs, uv, uvDx, uvDy).a;
                return saturate((a - 0.5) * 4.0 + 0.5);
            }

            if (material == M_AWNING)
            {
                if (input.uv1.x < 0.5) return 1;
                // Ondas de 50 cm: medio círculo por abajo.
                float x = frac(uv.x / 0.5) * 2.0 - 1.0;
                float edge = 0.55 * x * x;
                return saturate((uv.y - edge) / max(fwidth(uv.y), 1e-4) + 0.5);
            }

            if (material != M_RAIL) return 1;
            float near = saturate(0.05 / w - 0.4); // De lejos, el recorte se vuelve un velo del mismo color.
            float rails, bars;
            if (input.uv1.x > 0.5)
            {
                // Balaustrada: balaustres gordos con panza y cuello cada 30 cm.
                float x = (frac(uv.x / 0.3) - 0.5) * 0.3;
                float t = saturate((uv.y - 0.1) / 0.78);
                float profile = 0.035 + 0.045 * sin(3.14159 * t) * (1.0 - 0.55 * smoothstep(0.62, 0.8, t)) + 0.02 * step(0.82, t);
                bars = Band(x, profile, w);
                rails = step(uv.y, 0.1) + step(0.88, uv.y);
                return saturate(lerp(0.45, max(bars, rails), near));
            }

            // Forja: barrotes de 4,5 cm cada 16 cm, pasamanos, una franja alta y una voluta cada 64 cm.
            float xb = (frac(uv.x / 0.16) - 0.5) * 0.16;
            bars = Band(xb, 0.0225, w);
            rails = step(0.9, uv.y) + step(uv.y, 0.08) + Band(uv.y - 0.76, 0.025, fwidth(uv.y));
            float2 s = float2((frac(uv.x / 0.64) - 0.5) * 0.64, (uv.y - 0.44));
            float ring = Band(length(s) - 0.15, 0.022, w);
            return saturate(lerp(0.22, max(max(bars, rails), ring), near));
        }
        void FacadeClip(CityVaryings input)
        {
            clip(FacadeCoverage(input) - lerp(0.08, 0.92, InterleavedGradientNoise(input.positionCS.xy, 0)));
        }
        #define CITY_CLIP(input) FacadeClip(input)
        #include "CityPasses.hlsl"

        // Un color de la paleta para el género de los escaparates y las paredes de las habitaciones.
        float3 GoodsColor(float h)
        {
            int i = (int)floor(h * 7.0);
            return i == 0 ? C_TOLDO_ROJO : i == 1 ? C_OCRE : i == 2 ? C_TOLDO_VERDE : i == 3 ? C_CRISTAL
                 : i == 4 ? C_CARTEL_AZUL : i == 5 ? C_CARTEL_AMARILLO : C_CREMA;
        }

        // Habitación fingida detrás del cristal, en colores planos. uv 0..1 en la ventana, size en metros,
        // viewTS hacia dentro (-z). Devuelve el color de lo que se ve y, en w, cuánto le llega de la lámpara.
        float4 Room(float2 uv, float2 size, float3 viewTS, float seed, float depth)
        {
            float3 pos = float3((uv - 0.5) * size, 0);
            float3 room = float3(max(size.x * 1.5, 2.6), max(size.y * 1.15, 2.9), depth);
            float3 dir = normalize(viewTS);
            dir.z = min(dir.z, -0.05);
            float safeX = abs(dir.x) < 1e-4 ? 1e-4 : dir.x;
            float safeY = abs(dir.y) < 1e-4 ? 1e-4 : dir.y;
            float tx = (sign(safeX) * room.x * 0.5 - pos.x) / safeX;
            float ty = (sign(safeY) * room.y * 0.5 - pos.y) / safeY;
            float tz = -room.z / dir.z;
            float t = min(min(tx, ty), tz);
            float3 hit = pos + dir * t;
            float3 wall = lerp(C_CREMA, GoodsColor(frac(seed * 17.3)), 0.35);
            float3 c = wall * 0.85; // Paredes laterales, algo más oscuras que el fondo.
            if (ty <= tx && ty <= tz) c = dir.y > 0 ? C_CORNISA * 0.9 : C_MADERA * 0.7;
            else if (tz <= tx)
            {
                // Pared del fondo: un cuadro y un mueble, en bloques limpios.
                c = wall;
                float ox = (frac(seed * 31.7) - 0.5) * 1.1;
                float2 q = abs(hit.xy - float2(ox, 0.35));
                if (q.x < 0.4 && q.y < 0.3) c = q.x < 0.32 && q.y < 0.22 ? GoodsColor(frac(seed * 5.1)) : C_MADERA_OSCURA;
                if (abs(hit.x + ox * 1.1 + 0.5) < 0.45 && hit.y < 0.5) c = C_MADERA_OSCURA;
            }

            // La lámpara del techo: un charco de luz de paso suave, no un degradado continuo.
            float d = distance(hit, float3(0, 1.0, -room.z * 0.45));
            float lamp = lerp(0.55, 1.25, smoothstep(2.2, 1.2, d));
            return float4(c, lamp);
        }

        float4 FacadeShade(CityVaryings input)
        {
            int material = FacadeMaterial(input);
            float3 tint = input.color.rgb;
            float3 N = normalize(input.normalWS);
            bool horizontal = abs(N.y) > 0.8;
            float3 T = horizontal ? float3(1, 0, 0) : normalize(cross(N, float3(0, 1, 0)));
            float3 B = horizontal ? float3(0, 0, 1) : cross(T, N);
            float3 V = GetWorldSpaceNormalizeViewDir(input.positionWS);
            float3 normalWS = N;

            SurfaceData surface = (SurfaceData)0;
            surface.alpha = 1;
            surface.occlusion = 1;
            surface.normalTS = float3(0, 0, 1);
            surface.smoothness = 0.15;

            // Derivadas fuera de las ramas.
            float2 uvDx = ddx(input.uv), uvDy = ddy(input.uv);
            float2 meters = input.uv * input.uv1.yz;
            float2 metersW = fwidth(meters) + 1e-4;
            float heightW = fwidth(input.positionWS.y) + 1e-4;

            // Degradado de la guía: abajo un 20 % más oscuro, arriba el color tal cual.
            float rise = lerp(0.8, 1.0, smoothstep(-1.0, 24.0, input.positionWS.y));

            [branch] if (material == M_WALL)
            {
                surface.albedo = tint * rise;
            }
            else if (material == M_STONE)
            {
                surface.albedo = tint * lerp(0.9, 1.0, rise);
                // En la cara de arriba de cornisas y alféizares, un poco más de luz: se lee el canto.
                surface.albedo *= N.y > 0.6 ? 1.05 : 1.0;
            }
            else if (material == M_IRON || material == M_RAIL)
            {
                surface.albedo = tint;
                surface.smoothness = 0.4; // Satinado.
            }
            else if (material == M_GOLD)
            {
                surface.albedo = tint;
                surface.metallic = 0.55;
                surface.smoothness = 0.55;
                surface.emission = tint * 0.2 * _CityNight * _CityAlive;
            }
            else if (material == M_ROOF)
            {
                // Pizarra o zinc en hiladas de 45 cm con juntas limpias y escamas contrapeadas.
                float y = input.positionWS.y / 0.45;
                float row = floor(y);
                float along = dot(input.positionWS.xz, normalize(float2(-N.z, N.x) + 1e-5)) / 0.6 + 0.5 * frac(row * 0.5);
                float near = saturate(0.08 / heightW - 0.5);
                float joint = Band(frac(y) - 0.04, 0.04, heightW / 0.45) * near;
                float scale = (1.0 - 0.1 * smoothstep(0.0, 1.0, frac(y))) ; // Cada escama, más clara abajo.
                float seam = Band(frac(along) - 0.5, 0.025, fwidth(along)) * step(0.2, frac(y)) * near;
                surface.albedo = tint * lerp(1.0, scale, near) * (1.0 - 0.22 * max(joint, seam * 0.6));
                surface.smoothness = 0.4;
            }
            else if (material == M_AWNING)
            {
                // Rayas anchas de lona con un color de la paleta y crudo; la luz pasa a través.
                float stripe = Band(frac(input.uv.x / 0.6) - 0.5, 0.25, fwidth(input.uv.x / 0.6));
                surface.albedo = lerp(C_TOLDO_CRUDO, tint, input.uv1.x > 0.5 ? 1.0 : stripe);
                surface.smoothness = 0.1;
                Light sun = GetMainLight();
                surface.emission = surface.albedo * (sun.color * 0.08 * saturate(sun.direction.y) + C_VENTANA * 0.12 * _CityNight * _CityAlive);
            }
            else if (material == M_SIGN || material == M_NEON)
            {
                float3 c = SAMPLE_TEXTURE2D_GRAD(_Signs, sampler_Signs, input.uv, uvDx, uvDy).rgb;
                float on = step(input.uv1.x, _CityAlive * 0.98);
                if (material == M_SIGN)
                {
                    surface.albedo = c;
                    surface.smoothness = 0.4;
                    surface.emission = c * (0.03 + on * _CityNight * _SignGlow);
                }
                else
                {
                    // Cuando queda poca gente, el neón falla.
                    float flicker = lerp(step(0.35, frac(sin(floor(_Time.y * 11.0 + input.uv1.x * 50.0)) * 437.5)), 1, saturate(_CityAlive * 2.5 - 0.2));
                    float mode = input.uv1.y; // 0: letras por delante, 1: su espalda de chapa, 2: pantalla LED.
                    if (mode > 1.5)
                    {
                        // Pantalla de la torre: rejilla de diodos redondos (256x128 en un panel 2:1, 4x2 texels cada uno; su región del
                        // atlas va de 0 a 0.5 en u y de 0 a 0.125 en v). Cada diodo toma el color del centro de su
                        // celda; de lejos, cuando la celda baja de un par de píxeles, se funde con la imagen continua
                        // para no hacer moiré. Brilla también de día y una onda lenta recorre las franjas.
                        const float2 ledCells = float2(256.0 / 0.5, 128.0 / 0.125);
                        float2 cell = input.uv * ledCells;
                        float cellPx = max(length(fwidth(cell)), 1e-4); // Celdas por píxel.
                        float near = saturate(1.6 - cellPx * 2.0);
                        float3 cq = SAMPLE_TEXTURE2D_LOD(_Signs, sampler_Signs, (floor(cell) + 0.5) / ledCells, 0).rgb;
                        c = lerp(c, cq, near);
                        float d = length(frac(cell) - 0.5);
                        float diode = 1.0 - smoothstep(0.36 - cellPx, 0.36 + cellPx, d);
                        // El disco cubre ~40 % de la celda: se compensa para que de cerca y de lejos brille igual.
                        float led = lerp(1.0, diode * 2.4, near);
                        float wave = 0.82 + 0.18 * sin(_Time.y * 1.7 - input.uv.x * 38.0);
                        surface.albedo = c * 0.3 * lerp(1.0, 0.35 + diode, near);
                        surface.smoothness = 0.6;
                        surface.emission = c * led * (0.03 + on * flicker * wave * (0.75 + 2.6 * _CityNight));
                    }
                    else if (mode > 0.5)
                    {
                        surface.albedo = tint;
                        surface.smoothness = 0.4;
                    }
                    else
                    {
                        surface.albedo = c * 0.6;
                        surface.smoothness = 0.4;
                        surface.emission = c * c * (0.18 + 4.5 * _CityNight * on * flicker);
                    }
                }
            }
            else if (material == M_CLOCK)
            {
                // Esfera de crema con números romanos insinuados por marcas gordas y agujas de tinta. Al
                // acercarse la medianoche, la esfera se enciende de brasa.
                float2 q = input.uv * 2 - 1;
                float r = length(q), a = atan2(q.x, q.y);
                float px = fwidth(r) + 1e-4;
                float hour = _CityClock * 12.0;
                float ha = hour * 0.5236, ma = frac(hour) * 6.2832;
                float marks = Band(abs(frac(a / 0.5236 + 0.5) - 0.5) * 0.5236 * r, 0.035, px) * step(0.72, r) * step(r, 0.88);
                marks = max(marks, Band(abs(frac(a / 1.5708 + 0.5) - 0.5) * 1.5708 * r, 0.065, px) * step(0.64, r) * step(r, 0.88));
                float2 hd = float2(sin(ha), cos(ha)), md = float2(sin(ma), cos(ma));
                float hh = dot(q, hd), mm = dot(q, md);
                float hand = Band(dot(q, float2(hd.y, -hd.x)), 0.07 * (1.1 - hh), px) * step(-0.14, hh) * step(hh, 0.52);
                hand = max(hand, Band(dot(q, float2(md.y, -md.x)), 0.045 * (1.1 - mm), px) * step(-0.18, mm) * step(mm, 0.8));
                float ring = Band(r - 0.95, 0.05, px);
                float ink = saturate(max(max(marks, hand), ring) + step(r, 0.07));
                float3 face = lerp(C_CORNISA, C_BRASA, smoothstep(0.55, 1.0, _CityClock));
                surface.albedo = lerp(face, C_TINTA, ink);
                surface.smoothness = 0.4;
                surface.emission = face * (1 - ink) * (0.2 + 2.4 * _CityNight);
            }
            else // Ventana o escaparate.
            {
                bool shop = material == M_SHOP;
                float seed = input.uv1.x;
                float2 size = input.uv1.yz;
                float2 uv = input.uv;

                // Carpintería gruesa: marco, montante central y travesaño (escaparates: lunas de 1,45 m).
                float2 edge = min(meters, size - meters);
                float bar = min(edge.x, edge.y);
                if (shop)
                {
                    float pane = frac(meters.x / 1.45) * 1.45;
                    bar = min(bar, min(abs(meters.y - (size.y - 0.62)), min(pane, 1.45 - pane)) + 0.03);
                }
                else
                {
                    bar = min(bar, min(abs(meters.x - size.x * 0.5) + 0.03, abs(meters.y - size.y * 0.72) + 0.035));
                }

                float isFrame = saturate(((shop ? 0.07 : 0.09) - bar) / max(metersW.x, metersW.y) + 0.5);
                float3 viewTS = float3(dot(-V, T), dot(-V, B), dot(-V, N));

                // Encendida: solo si sigue vivo quien vive ahí; unas pocas no se encienden nunca.
                float turnOn = saturate((_CityNight - 0.55 * frac(seed * 5.3)) * 6.0);
                float lit = step(seed, _CityAlive * 0.98) * turnOn * (shop ? 1 : step(0.22, frac(seed * 91.7)));
                float3 lampColor = lerp(C_VENTANA, PAL(0xFFB86B), frac(seed * 43.1));
                if (!shop && frac(seed * 23.9) > 0.94)
                {
                    lampColor = C_CRISTAL * (0.8 + 0.2 * step(0.5, frac(_Time.y * 1.3 + seed * 9.0))); // Una tele.
                }

                float4 room = Room(uv, size, viewTS, seed, shop ? 4.5 : 3.6);
                float3 interior = room.rgb;
                float lamp = room.w;
                if (shop)
                {
                    // Género en el escaparate: estantes y bultos de colores de la paleta.
                    float2 cell = floor(float2(meters.x / 0.42, meters.y / 0.62));
                    float2 inCell = float2(frac(meters.x / 0.42), frac(meters.y / 0.62));
                    float h = CityHash(cell + seed * 77.0);
                    float item = step(abs(inCell.x - 0.5), 0.2 + 0.18 * h) * step(inCell.y, 0.25 + 0.55 * frac(h * 9.1)) * step(0.14, inCell.y) * step(meters.y, 1.86) * step(0.25, h);
                    float shelf = step(abs(inCell.y - 0.08), 0.06) * step(meters.y, 1.9);
                    float near = saturate(1.6 - metersW.x * 10.0);
                    interior = lerp(interior, GoodsColor(frac(h * 3.7)), item * near);
                    interior = lerp(interior, C_MADERA_OSCURA, shelf * near);
                }
                else
                {
                    // Cortinas de tela cruda o persiana a medio bajar, en bloques.
                    float open = 0.14 + 0.26 * frac(seed * 13.7);
                    float fold = 0.88 + 0.12 * step(0.5, frac(meters.x / 0.18 + seed)) * saturate(1.5 - metersW.x * 15.0);
                    float curtain = step(0.4, frac(seed * 61.3)) * step(min(uv.x, 1 - uv.x), open);
                    interior = lerp(interior, C_TOLDO_CRUDO * fold, curtain);
                    float blind = frac(seed * 29.1) < 0.35 ? 0.2 + 0.7 * frac(seed * 53.0) : 0;
                    float3 slats = frac(seed * 3.3) < 0.5 ? C_VERDE_FORJA : C_OCRE;
                    slats *= lerp(0.92, 0.75 + 0.25 * step(0.3, frac(meters.y / 0.1)), saturate(1.5 - metersW.y * 25.0));
                    float down = step(1 - blind, uv.y);
                    interior = lerp(interior, slats, down);
                    lit *= 1 - 0.85 * down;
                }

                // Reflejo estilizado: cielo arriba, la fachada de enfrente abajo, y un brillo diagonal limpio.
                float fresnel = 0.06 + 0.94 * pow(1 - saturate(dot(V, N)), 4);
                float3 R = reflect(-V, N);
                float skyline = 0.14 + 0.1 * CityHash(float2(floor(R.x * 6.0 + seed * 9.0), seed));
                float3 opposite = lerp(C_TERRACOTA, C_CREMA, step(0.5, CityHash(float2(floor(R.x * 4.0), 3.0)))) * 0.35 * dot(_CitySkyHorizon.rgb, 0.333);
                float3 mirrored = lerp(opposite, CitySkyReflection(R), smoothstep(skyline, skyline + 0.02, R.y));
                float dayLight = saturate(dot(_CitySkyHorizon.rgb, 0.333) * 1.5);
                float sheenX = uv.x + uv.y * 0.55 - 0.3 - 0.4 * frac(seed * 7.1);
                float sheen = (Band(sheenX, 0.07, fwidth(sheenX)) + 0.5 * Band(sheenX - 0.17, 0.025, fwidth(sheenX))) * saturate(1.6 - metersW.x * 8.0);

                float3 dark = C_PIZARRA * 0.35;
                float3 glass = lerp(dark, interior * 0.35, 0.35) * (0.15 + 0.5 * dayLight);
                glass += interior * lampColor * lamp * lit * _WindowGlow * (shop ? 1.15 : 1.0);
                glass += mirrored * (shop ? 0.1 + fresnel * 0.7 : 0.22 + fresnel * 0.6) * (1 - 0.6 * lit);
                glass += C_CRISTAL * sheen * (0.25 * dayLight + 0.05) * (1 - lit);

                float3 frameColor = shop ? tint : lerp(C_CORNISA, C_VERDE_FORJA, step(0.5, input.uv1.w));
                surface.albedo = lerp(C_TINTA, frameColor, isFrame);
                surface.smoothness = lerp(0.9, 0.35, isFrame);
                surface.emission = glass * (1 - isFrame);
            }

            return CityShade(input, normalWS, surface);
        }

        // La cobertura va en el alfa: con MSAA las barandillas salen suaves en vez de punteadas.
        float4 CityForwardFragment(CityVaryings input) : SV_Target
        {
            float coverage = FacadeCoverage(input);
            clip(coverage - 0.06);
            return float4(FacadeShade(input).rgb, coverage);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Back
            AlphaToMask On
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex CityVertex
            #pragma fragment CityForwardFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #pragma multi_compile_instancing
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            Cull Back
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex CityShadowVertex
            #pragma fragment CityDepthFragment
            #pragma multi_compile_instancing
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            Cull Back
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex CityVertex
            #pragma fragment CityDepthFragment
            #pragma multi_compile_instancing
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Back
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex CityVertex
            #pragma fragment CityDepthNormalsFragment
            #pragma multi_compile_instancing
            ENDHLSL
        }
    }
}
