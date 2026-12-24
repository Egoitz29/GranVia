// Suelo de la avenida con el estilo de Docs/GuiaDeEstilo.md: color plano de la paleta y juntas limpias, sin
// texturas escaneadas. Losas en las aceras, dibujo de losa clara y oscura en el paseo central, asfalto liso con
// pintura vial, bordillos de granito con el canto biselado, estrías en las rampas, tapas de registro y charcos
// de borde limpio cuando llueve. Todo se decide por la posición en el mundo (z respecto al eje de la calle).
Shader "GranVia/City/Street Ground"
{
    Properties
    {
        _StreetAxis("Eje z, medio ancho, medio paseo, inicio acera", Vector) = (-1.1, 50, 10, 30)
        _Crossings("Pasos de cebra (x)", Vector) = (-330, -160, 40, 160)
        _SideStreets("Calles laterales: x1, x2, medio ancho", Vector) = (-160, 160, 8, 0)
        _SideStreets2("Más calles laterales: x3, x4", Vector) = (100000, 100000, 0, 0)
        _Theme("Ciudad: 0 Gran Vía, 1 Campos Elíseos, 2 Times Square", Float) = 0
        _ThemeParams("Ciudad: fin del jardín, torre Eiffel, fin transitable -X, fin transitable +X", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _StreetAxis, _Crossings, _SideStreets, _SideStreets2, _ThemeParams;
            float _Theme;
        CBUFFER_END
        #include "CityCore.hlsl"
        #include "CityPasses.hlsl"

        // Paleta (sRGB → lineal; el compilador lo resuelve con las constantes).
        #define PAL(hex) SRGBToLinear(float3(((hex) >> 16 & 0xFF) / 255.0, ((hex) >> 8 & 0xFF) / 255.0, ((hex) & 0xFF) / 255.0))
        #define C_LOSA PAL(0xD2C3A7)
        #define C_LOSA_OSCURA PAL(0xB4A386)
        #define C_BORDILLO PAL(0x9C958A)
        #define C_ASFALTO PAL(0x4B4A55)
        #define C_ASFALTO_CLARO PAL(0x615F6A)
        #define C_PINTURA PAL(0xEFE8D8)
        #define C_TAPA PAL(0x3E3A38)
        #define C_CORNISA PAL(0xF3EAD8)
        #define C_TERRACOTA PAL(0xC9805F)
        #define C_VENTANA PAL(0xFFD08A)
        #define C_FAROLA PAL(0xFFB86B)

        // Banda con borde suavizado según la distancia (no parpadea a lo lejos).
        float Band(float value, float w, float halfWidth)
        {
            w = w * 0.75 + 1e-4;
            return saturate((halfWidth - abs(value)) / w + 0.5) * saturate(halfWidth * 2.0 / w);
        }

        // Junta de un enlosado de celdas size (con hiladas contrapeadas si stagger): 0 = losa, 1 = junta.
        // cell devuelve la losa, para darle un tono propio.
        float Joints(float2 p, float2 size, float stagger, float halfWidth, float2 footprint, out float2 cell)
        {
            float row = floor(p.y / size.y);
            float2 q = float2(p.x / size.x + stagger * 0.5 * (row - 2.0 * floor(row * 0.5)), p.y / size.y);
            cell = floor(q);
            float2 f = (frac(q) - 0.5) * size;
            float2 d = 0.5 * size - abs(f);
            float2 w = footprint * 0.75 + 1e-4;
            float2 line_ = saturate((halfWidth - d) / w + 0.5) * saturate(halfWidth * 2.0 / w);
            return max(line_.x, line_.y);
        }

        // Colores de las otras ciudades (de la misma paleta: hoja, arena, granito, neones).
        #define C_HOJA PAL(0x6E9A4B)
        #define C_HOJA_CLARA PAL(0x8DB359)
        #define C_OTONO PAL(0xC9773E)
        #define C_ARENA_CLARA PAL(0xE3CFA6)
        #define C_ARENA_OSCURA PAL(0xC9A97C)
        #define C_ADOQUIN PAL(0x9C958A)
        #define C_ADOQUIN_OSCURO PAL(0x7D776F)
        #define C_ADOQUIN_CALIDO PAL(0xA8957C)
        #define C_PLAZA PAL(0x5C616B)
        #define C_HORMIGON PAL(0xBDB6AA)
        #define C_NEON_ROSA PAL(0xFF5C8A)
        #define C_NEON_CIAN PAL(0x5CE1FF)
        #define C_CARTEL_AMARILLO PAL(0xF0C04A)

        // Césped segado en franjas anchas; al morir la ciudad amarillea, como las copas.
        float3 Lawn(float2 p, float2 footprint)
        {
            float stripe = Band(frac(p.x / 6.0) - 0.25, footprint.x / 6.0, 0.25);
            float3 grass = lerp(C_HOJA, C_HOJA_CLARA, 0.2 + 0.25 * stripe) * (0.94 + 0.12 * CityNoise(p * 0.35));
            float dry = saturate((1 - _CityAlive) * 1.3 - 0.25);
            return lerp(grass, lerp(C_OTONO, C_ARENA_OSCURA, 0.4), dry * 0.75);
        }

        // Arena estabilizada de los paseos del jardín: grano fino que solo se ve de cerca.
        float3 Sand(float2 p, float2 footprint)
        {
            float grain = CityHash(floor(p * 9.0)) * saturate(1.5 - (footprint.x + footprint.y) * 12.0);
            return C_ARENA_CLARA * (0.95 + 0.07 * grain) * (0.97 + 0.06 * CityNoise(p * 0.2));
        }

        // Adoquines de granito en hiladas a lo ancho de la calzada, cada uno de un tono.
        float3 Cobbles(float2 p, float2 footprint, out float joint)
        {
            float2 c;
            joint = Joints(float2(p.y, p.x), float2(0.21, 0.15), 1, 0.016, footprint.yx, c);
            float h = CityHash(c + 11.0);
            float3 stone = h < 0.45 ? C_ADOQUIN : h < 0.8 ? C_ADOQUIN_OSCURO : C_ADOQUIN_CALIDO;
            stone *= 0.94 + 0.1 * CityHash(c + 3.0);
            return stone * (1.0 - 0.32 * joint);
        }

        float4 CityForwardFragment(CityVaryings input) : SV_Target
        {
            float2 p = input.positionWS.xz;
            float2 footprint = fwidth(p);
            float across = abs(p.y - _StreetAxis.x);
            float side = p.y - _StreetAxis.x;

            float sideStreet = min(min(abs(p.x - _SideStreets.x), abs(p.x - _SideStreets.y)), min(abs(p.x - _SideStreets2.x), abs(p.x - _SideStreets2.y)));
            bool inSideStreet = across > _StreetAxis.w && sideStreet < _SideStreets.z - 2.2;
            bool promenade = across < _StreetAxis.z;
            bool sidewalk = across > _StreetAxis.w && !inSideStreet;
            bool road = !promenade && !sidewalk;

            float4 crossing4 = abs(p.x - _Crossings);
            float crossing = min(min(crossing4.x, crossing4.y), min(crossing4.z, crossing4.w));

            float3 N = normalize(input.normalWS);
            bool kerbFace = abs(N.y) < 0.5; // La cara vertical del bordillo.
            float slope = 1.0 - N.y;        // Rampas del relieve.

            float3 albedo;
            float smoothness = 0.15;
            float occlusion = 1;
            float2 cell;

            float3 themeGlow = 0;
            if (_Theme > 1.5)
            {
                // ------------------------------------------------ Times Square
                if (promenade)
                {
                    // Plaza: losetas largas de hormigón oscuro con discos de acero que recogen la luz de las pantallas.
                    float joint = Joints(float2(p.x, across), float2(1.0, 0.25), 1, 0.008, footprint, cell);
                    albedo = C_PLAZA * (0.94 + 0.12 * CityHash(cell + 5.0));
                    float2 discCell = floor(p / 0.75);
                    float2 discCenter = (discCell + 0.5 + (float2(CityHash(discCell + 1.0), CityHash(discCell + 2.0)) - 0.5) * 0.4) * 0.75;
                    float disc = step(0.55, CityHash(discCell + 9.0)) * Band(distance(p, discCenter), footprint.x + footprint.y, 0.075);
                    float border = Band(across - (_StreetAxis.z - 0.55), footprint.y, 0.45);
                    albedo *= 1.0 - 0.14 * joint;
                    albedo = lerp(albedo, C_BORDILLO * 1.05, border);
                    albedo = lerp(albedo, C_CORNISA * 0.8, disc);
                    smoothness = lerp(0.2, 0.9, disc);
                    float3 neonDisc = lerp(C_NEON_ROSA, C_NEON_CIAN, step(0.5, CityHash(discCell + 4.0)));
                    themeGlow += neonDisc * disc * (0.15 + 1.6 * _CityNight) * saturate(_CityAlive * 2.0);
                }
                else if (sidewalk)
                {
                    // Acera de Nueva York: losas de hormigón de 1,5 m, cada una de su tono, alguna repuesta con otra mezcla, junta
                    // de dilatación cada 6 m y franja de granito junto al bordillo y a las fachadas. Trampillas y rejillas del metro.
                    float joint = Joints(float2(p.x, across), float2(1.5, 1.5), 0, 0.018, footprint, cell);
                    float tone = CityHash(cell + 7.0);
                    albedo = C_HORMIGON * (0.88 + 0.14 * tone);
                    albedo = lerp(albedo, C_LOSA_OSCURA, 0.35 * step(0.86, frac(tone * 7.3)));
                    float edge = max(Band(across - _StreetAxis.w - 0.85, footprint.y, 0.4), Band(across - 47.6, footprint.y, 0.35));
                    albedo = lerp(albedo, C_BORDILLO, edge * 0.8);
                    joint = max(joint, 1.5 * Band((frac(p.x / 6.0 + 0.5) - 0.5) * 6.0, footprint.x, 0.035));
                    albedo *= 1.0 - 0.22 * joint;
                    float2 hatchCell = floor(float2(p.x / 9.0, across / 5.0));
                    float hatchKind = CityHash(hatchCell + side * 0.01 + 31.0);
                    float2 hatchCenter = (hatchCell + 0.5) * float2(9.0, 5.0);
                    float2 hd = abs(float2(p.x, across) - hatchCenter);
                    float hatchW = (footprint.x + footprint.y) * 0.75 + 1e-4;
                    float hatchIn = min(1.05 - hd.x, 0.9 - hd.y); // Metros hasta el borde, por dentro.
                    float hatch = step(0.72, hatchKind) * step(hatchCenter.y, 47.0) * step(_StreetAxis.w + 2.0, hatchCenter.y)
                        * saturate(hatchIn / hatchW + 0.5) * step(8.0, sideStreet);
                    // Lo menudo se funde con su media al alejarse: de lejos queda gris, no un agujero.
                    float bars = lerp(Band(frac(p.x / 0.21) - 0.5, footprint.x / 0.21, 0.3), 0.6, saturate(footprint.x * 9.0 - 0.6));
                    bars = max(bars, Band(hd.y - 0.3, footprint.y, 0.05));
                    float studs = step(0.6, frac((p.x + across) / 0.2)) * step(0.6, frac((p.x - across) / 0.2));
                    studs = lerp(studs, 0.16, saturate((footprint.x + footprint.y) * 9.0 - 0.6));
                    float3 plate = C_PLAZA * (1.1 + 0.5 * studs) * (1.0 - 0.55 * Band(hd.x, footprint.x, 0.025)); // Dos hojas.
                    float3 steel = hatchKind > 0.86 ? lerp(C_TAPA * 0.9, C_PLAZA * 1.35, bars) : plate;
                    steel = lerp(C_TAPA * 1.1, steel, saturate((hatchIn - 0.12) / hatchW + 0.5)); // Marco.
                    albedo = lerp(albedo, steel, hatch);
                    smoothness = lerp(smoothness, 0.45, hatch);
                }
                else
                {
                    // Calzada: asfalto, carriles de 3,5 m, línea amarilla junto a la plaza y pasos de cebra anchos.
                    float fromPlaza = across - _StreetAxis.z;
                    albedo = lerp(C_ASFALTO, C_ASFALTO_CLARO, 0.12 * CityNoise(p * 0.3));
                    float paint = 0;
                    float yellow = 0;
                    if (!inSideStreet)
                    {
                        float dash = Band(frac(p.x / 6.0) - 0.3, footprint.x / 6.0, 0.2);
                        for (int i = 1; i < 4; i++)
                        {
                            paint = max(paint, Band(fromPlaza - 3.5 * i, footprint.y, 0.07) * dash);
                        }

                        paint = max(paint, Band(_StreetAxis.w - across - 0.5, footprint.y, 0.08));
                        yellow = max(Band(fromPlaza - 0.45, footprint.y, 0.07), Band(fromPlaza - 0.75, footprint.y, 0.07));
                        float bar = Band(frac(p.x / 1.0) * 1.0 - 0.5, footprint.x, 0.28);
                        float zebra = bar * Band(crossing, footprint.x, 2.4);
                        paint = max(paint * step(3.0, crossing), zebra);
                        yellow *= step(3.0, crossing);
                    }

                    albedo = lerp(albedo, C_PINTURA, paint);
                    albedo = lerp(albedo, C_CARTEL_AMARILLO, yellow);
                    smoothness = lerp(0.12, 0.3, max(paint, yellow));
                }

                // Las pantallas tiñen la calle: rosa, cian y ámbar que se mueven por las fachadas.
                float wave = sin(p.x * 0.045 + _Time.y * 0.5 + sign(side) * 1.3) * 0.5 + 0.5;
                float3 neon = lerp(lerp(C_NEON_ROSA, C_NEON_CIAN, wave), C_CARTEL_AMARILLO, 0.3 * step(0.7, frac(p.x / 47.0 + _Time.y * 0.02)));
                float nearScreens = smoothstep(30.0, 50.0, across) + 0.35 * smoothstep(_ThemeParams.w - 30.0, _ThemeParams.w + 10.0, p.x);
                themeGlow += neon * nearScreens * (0.03 + 0.55 * _CityNight) * saturate(_CityAlive * 1.5);
            }
            else if (_Theme > 0.5)
            {
                // ------------------------------------------------ Campos Elíseos
                bool garden = p.x < _ThemeParams.x;
                bool beyondWest = p.x < _ThemeParams.z;
                bool beyondEast = p.x > _ThemeParams.w;
                bool outside = across > _StreetAxis.y + 0.5;
                float2 towerOffset = abs(float2(p.x - _ThemeParams.y, side));
                if (beyondWest && !(across < 18.0 || max(towerOffset.x, towerOffset.y) < 58.0))
                {
                    albedo = Lawn(p, footprint);
                }
                else if (beyondWest || (garden && !road && !outside))
                {
                    // Arena de los jardines: grano fino, más oscura junto al césped.
                    albedo = Sand(p, footprint);
                    float edge = Band(_StreetAxis.y - across - 0.4, footprint.y, 0.4);
                    albedo = lerp(albedo, C_ARENA_OSCURA, edge * (beyondWest ? 0 : 1));
                }
                else if (garden && outside)
                {
                    albedo = Lawn(p, footprint);
                }
                else if (road || beyondEast)
                {
                    // Adoquines (los de la plaza de la Estrella también), carriles y pasos de cebra.
                    float joint;
                    albedo = Cobbles(p, footprint, joint);
                    float paint = 0;
                    if (!inSideStreet && !beyondEast)
                    {
                        float dash = Band(frac(p.x / 8.0) - 0.25, footprint.x / 8.0, 0.2);
                        for (int i = 1; i < 4; i++)
                        {
                            paint = max(paint, Band(across - 4.25 * i, footprint.y, 0.075) * dash);
                        }

                        paint = max(paint, Band(across, footprint.y, 0.1) * dash);
                        float bar = Band(frac(across / 1.1) * 1.1 - 0.55, footprint.y, 0.3);
                        paint = max(paint * step(3.4, crossing), bar * Band(crossing, footprint.x, 2.1));
                    }

                    albedo = lerp(albedo, C_PINTURA * 0.95, paint);
                    smoothness = lerp(0.22, 0.3, paint);
                }
                else
                {
                    // Acera ancha de losas claras, con alcorques de fundición en las dos hileras de árboles.
                    float joint = Joints(float2(p.x, across), float2(1.0, 0.75), 1, 0.01, footprint, cell);
                    albedo = lerp(C_LOSA, C_CORNISA, 0.3) * (0.975 + 0.05 * CityHash(cell + 7.0));
                    albedo *= 1.0 - 0.12 * joint;
                    float band = Band(across - 47.6, footprint.y, 0.35);
                    albedo = lerp(albedo, C_LOSA_OSCURA, band);
                    float tx = abs(frac((p.x - 4.0) / 8.0 + 0.5) - 0.5) * 8.0;
                    float tz = min(abs(across - 21.0), abs(across - 29.5));
                    float pit = max(tx, tz);
                    float grate = Band(pit, footprint.x + footprint.y, 0.85) * step(8.5, sideStreet);
                    float rings = Band(frac(length(float2(tx, tz)) / 0.16) - 0.5, (footprint.x + footprint.y) / 0.16, 0.2);
                    float3 iron = C_TAPA * lerp(1.0, 1.6, rings * saturate(1.6 - footprint.x * 20.0));
                    iron = lerp(iron, C_TAPA * 1.8, Band(pit - 0.8, footprint.x + footprint.y, 0.06));
                    albedo = lerp(albedo, iron, grate);
                    smoothness = lerp(smoothness, 0.35, grate);
                }
            }
            else if (promenade)
            {
                // Paseo: losas grandes claras con una cenefa oscura a lo largo y rombos en el centro.
                float joint = Joints(float2(p.x, across), float2(1.2, 1.2), 0, 0.012, footprint, cell);
                albedo = lerp(C_LOSA, C_CORNISA, 0.25) * (0.975 + 0.05 * CityHash(cell + 3.0));
                float zigzag = abs(frac(p.x / 6.0) - 0.5) * 6.0;
                float diamond = Band(zigzag + across - 2.2, footprint.x + footprint.y, 0.22);
                float border = max(Band(across - 5.2, footprint.y, 0.2), Band(across - 5.75, footprint.y, 0.08));
                float edge = Band(across - (_StreetAxis.z - 0.75), footprint.y, 0.3);
                albedo = lerp(albedo, C_LOSA_OSCURA, max(max(diamond, border), edge));
                albedo *= 1.0 - 0.12 * joint;
            }
            else if (sidewalk)
            {
                // Acera: losas de 60 × 40 a matajunta y una franja oscura junto al bordillo y junto a las fachadas.
                float joint = Joints(float2(p.x, across), float2(0.6, 0.4), 1, 0.01, footprint, cell);
                albedo = C_LOSA * (0.975 + 0.05 * CityHash(cell + 7.0));
                float band = max(Band(across - _StreetAxis.w - 0.85, footprint.y, 0.4), Band(across - 47.6, footprint.y, 0.35));
                albedo = lerp(albedo, C_LOSA_OSCURA, band);
                albedo *= 1.0 - 0.12 * joint;

                // Tapas de registro de vez en cuando: chapa gris con surcos (de lejos se pierden y queda gris, no un agujero).
                float2 lidCell = floor(float2(p.x / 13.0, across / 6.0));
                float2 lidCenter = (lidCell + float2(0.5, 0.5)) * float2(13.0, 6.0);
                float lidR = distance(float2(p.x, across), lidCenter);
                float lidOn = step(0.62, CityHash(lidCell + side * 0.01)) * step(_StreetAxis.w + 2.0, lidCenter.y) * step(lidCenter.y, 46.0);
                float lid = Band(lidR, footprint.x + footprint.y, 0.36) * lidOn;
                float ring = Band(lidR - 0.36, footprint.x + footprint.y, 0.045) * lidOn;
                float ribs = Band(frac((p.x - lidCenter.x) / 0.14) - 0.5, footprint.x / 0.14, 0.2) * lid;
                albedo = lerp(albedo, C_ASFALTO_CLARO * (1.3 - 0.75 * ribs), lid);
                albedo = lerp(albedo, C_TAPA, ring);
                smoothness = lerp(smoothness, 0.3, lid);
            }
            else
            {
                // Calzada: asfalto liso, con las rodadas apenas más claras en el centro de cada carril.
                float lane = frac((across - _StreetAxis.z) / 4.0);
                albedo = lerp(C_ASFALTO, C_ASFALTO_CLARO, 0.18 * smoothstep(0.25, 0.0, abs(abs(lane - 0.5) - 0.22)));

                float paint = 0;
                if (!inSideStreet)
                {
                    float bar = Band(frac(across / 1.1) * 1.1 - 0.55, footprint.y, 0.3);
                    float zebra = bar * Band(crossing, footprint.x, 2.1);
                    float dash = Band(frac(p.x / 9.0) - 0.25, footprint.x / 9.0, 0.22);
                    float lanes = 0;
                    for (int i = 1; i < 5; i++)
                    {
                        lanes = max(lanes, Band(across - (_StreetAxis.z + 4.0 * i), footprint.y, i == 4 ? 0.14 : 0.08) * (i == 4 ? 1 : dash));
                    }

                    lanes = max(lanes, Band(across - _StreetAxis.z - 0.45, footprint.y, 0.07));
                    paint = max(zebra, lanes * step(3.4, crossing));
                    paint = max(paint, Band(crossing - 4.2, footprint.x, 0.25)); // Línea de detención.
                }

                albedo = lerp(albedo, C_PINTURA, paint);
                smoothness = lerp(0.12, 0.3, paint);
            }

            // Rampas: estrías gruesas a lo ancho de la pendiente, en las zonas de a pie.
            if (!kerbFace && !road && slope > 0.002)
            {
                float2 downhill = normalize(N.xz + 1e-6);
                float t = dot(p, downhill) / 0.35;
                float groove = Band(frac(t) - 0.5, fwidth(t), 0.14);
                float onRamp = smoothstep(0.002, 0.006, slope);
                albedo = lerp(albedo, albedo * 0.86, groove * onRamp);
            }

            // Bordillo de granito: canto biselado claro, cara vertical algo más oscura y juntas cada 1,2 m.
            bool kerbTop = (promenade && across > _StreetAxis.z - 0.32) || (sidewalk && across < _StreetAxis.w + 0.32);
            if (kerbTop || kerbFace)
            {
                float joint = Band(frac(p.x / 1.2) * 1.2 - 0.6, footprint.x, 0.012);
                float lip = kerbTop ? min(abs(across - _StreetAxis.z), abs(across - _StreetAxis.w)) : 1.0;
                float bevel = Band(lip, footprint.y, 0.045);
                albedo = C_BORDILLO * (kerbFace ? 0.86 : 1.0);
                albedo = lerp(albedo, C_BORDILLO * 1.28, bevel);
                albedo *= 1.0 - 0.3 * joint;
                smoothness = 0.2;
            }
            else if (road && !inSideStreet)
            {
                // Sombra de contacto al pie del bordillo.
                float kerbDistance = min(abs(across - _StreetAxis.z), abs(across - _StreetAxis.w));
                occlusion = lerp(0.6, 1.0, smoothstep(0.0, 0.35, kerbDistance));
            }

            // Charcos: manchas de borde limpio que crecen con la humedad; el resto se oscurece un poco.
            float puddleShape = CityFbm(p * 0.11 + 70.0);
            float rim = 0.80 - 0.22 * _CityWet;
            float puddle = saturate((puddleShape - rim) / (fwidth(puddleShape) * 1.5 + 1e-4)) * step(0.02, _CityWet) * (kerbFace ? 0 : 1);
            albedo *= lerp(1, 0.7, _CityWet * 0.6);
            albedo = lerp(albedo, albedo * 0.45, puddle);
            smoothness = lerp(lerp(smoothness, 0.55, _CityWet * 0.6), 0.95, puddle);

            SurfaceData surface = (SurfaceData)0;
            surface.albedo = albedo;
            surface.smoothness = smoothness;
            surface.occlusion = occlusion;
            surface.alpha = 1;
            surface.normalTS = float3(0, 0, 1);

            // El cielo y las fachadas en los charcos: franjas planas, como pintadas.
            float3 V = GetWorldSpaceNormalizeViewDir(input.positionWS);
            float fresnel = 0.04 + 0.96 * pow(1 - saturate(dot(V, N)), 5);
            float3 R = reflect(-V, N);
            float facade = (sign(R.z) * 51.0 - side) / (abs(R.z) < 0.02 ? 0.02 * sign(R.z + 1e-5) : R.z);
            float height = R.y * facade;
            float along = p.x + R.x * facade;
            float roof = (_Theme > 1.5 ? 70.0 + 70.0 * CityHash(float2(floor(along / 31.0), 7.0)) : 27.0) + 8.0 * CityHash(float2(floor(along / 23.0), sign(R.z)));
            float3 sky = CitySkyReflection(R);
            float2 window = float2(frac(along / 3.4), frac(height / 3.55));
            float litWindow = step(abs(window.x - 0.5), 0.2) * step(abs(window.y - 0.5), 0.3)
                * step(CityHash(floor(float2(along / 3.4, height / 3.55)) + 5.0), _CityAlive * 0.7) * saturate(_CityNight * 1.5 - 0.5);
            float3 houses = lerp(C_TERRACOTA, C_CORNISA, step(0.5, CityHash(float2(floor(along / 23.0), 1.0)))) * 0.25 * dot(_CitySkyHorizon.rgb, 0.333)
                + C_VENTANA * litWindow * 0.9;
            sky = lerp(houses, sky, step(roof, height));
            surface.emission = sky * fresnel * max(puddle, 0.12 * _CityWet);

            // Lo que se derrama de los escaparates encendidos sobre la acera: un charco de luz de paso suave.
            float shop = p.x / 8.5 + 40.0;
            float2 shopCell = float2(floor(shop), side > 0 ? 1 : 2);
            float shopOn = step(CityHash(shopCell), _CityAlive * 1.3) * step(8.5, sideStreet)
                * step(_Theme, 1.5) * (_Theme > 0.5 && p.x < _ThemeParams.x ? 0 : 1); // En Times Square ya lo hacen las pantallas; en los jardines no hay tiendas.
            float spill = smoothstep(40.0, 44.0, across) * smoothstep(0.05, 0.2, frac(shop)) * smoothstep(0.95, 0.8, frac(shop));
            float3 shopColor = lerp(C_FAROLA, C_VENTANA, CityHash(shopCell + 9.0));
            surface.emission += albedo * shopColor * spill * shopOn * _CityNight * 0.9;
            surface.emission += themeGlow * (_Theme > 1.5 ? albedo * 1.6 + 0.02 : 1.0);
            return CityShade(input, N, surface);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Back
            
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
