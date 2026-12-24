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
        #define M_SCREEN 12
        #define M_LATTICE 13
        #define M_CURTAIN 14
        #define M_HEDGE 15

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
        #define C_FAROLA PAL(0xFFB86B)
        #define C_LATON PAL(0xC9A15A)
        #define C_NEON_ROSA PAL(0xFF5C8A)
        #define C_NEON_CIAN PAL(0x5CE1FF)
        #define C_HOJA PAL(0x6E9A4B)
        #define C_HOJA_CLARA PAL(0x8DB359)
        #define C_OTONO PAL(0xC9773E)
        #define C_HUESO PAL(0xDECFAD)
        #define C_GRANITO PAL(0xA9A39A)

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
                // Ondas de 40 cm, una por raya: medio círculo por abajo.
                float x = frac(uv.x / 0.4) * 2.0 - 1.0;
                float edge = 0.55 * x * x;
                return saturate((uv.y - edge) / max(fwidth(uv.y), 1e-4) + 0.5);
            }

            if (material == M_LATTICE)
            {
                if (input.uv1.z > 0.5) return 1; // Vigas y plataformas: macizas, pero se encienden como la celosía.
                // Celosía de la Torre Eiffel: marco de cada celda y sus dos diagonales, gruesos (uv en metros).
                float2 q = uv / max(input.uv1.y, 0.2);
                float2 px = fwidth(q) + 1e-4;
                float2 f = frac(q) - 0.5;
                float2 edge = 0.5 - abs(f);
                float frame = max(saturate((0.1 - edge.x) / px.x + 0.5), saturate((0.1 - edge.y) / px.y + 0.5));
                float pd = max(px.x, px.y);
                float diagonal = max(Band((f.x - f.y) * 0.7071, 0.075, pd), Band((f.x + f.y) * 0.7071, 0.075, pd));
                float nearLattice = saturate(0.24 / pd - 0.5); // De lejos, un velo: se sigue leyendo la silueta.
                return saturate(lerp(0.62, max(frame, diagonal), nearLattice));
            }

            if (material != M_RAIL) return 1;
            float near = saturate(0.09 / w - 0.4); // De lejos, el recorte se vuelve un velo del mismo color.
            float rails, bars;
            if (input.uv1.x > 0.5)
            {
                // Balaustrada: balaustres muy gordos, con panza y cuello, cada 52 cm.
                float x = (frac(uv.x / 0.52) - 0.5) * 0.52;
                float t = saturate((uv.y - 0.1) / 0.78);
                float profile = 0.07 + 0.09 * sin(3.14159 * t) * (1.0 - 0.6 * smoothstep(0.62, 0.8, t)) + 0.05 * step(0.82, t);
                bars = Band(x, profile, w);
                rails = step(uv.y, 0.1) + step(0.88, uv.y);
                return saturate(lerp(0.5, max(bars, rails), near));
            }

            // Forja de dibujo animado: barrotes de 8 cm cada 34 cm, pasamanos y zócalo gruesos y un aro cada tres huecos.
            float xb = (frac(uv.x / 0.34) - 0.5) * 0.34;
            bars = Band(xb, 0.04, w);
            rails = step(0.88, uv.y) + step(uv.y, 0.13);
            float2 s = float2((frac(uv.x / 1.02) - 0.5) * 1.02, uv.y - 0.5);
            float r = length(s);
            float ring = Band(r - 0.2, 0.045, w);
            bars *= step(0.2, r); // El hueco del aro queda limpio.
            return saturate(lerp(0.34, max(max(bars, rails), ring), near));
        }
        void FacadeClip(CityVaryings input)
        {
            clip(FacadeCoverage(input) - lerp(0.08, 0.92, InterleavedGradientNoise(input.positionCS.xy, 0)));
        }
        #define CITY_CLIP(input) FacadeClip(input)
        #include "CityPasses.hlsl"

        // Paño cortado en triángulos grandes e irregulares, como un modelo de pocas caras: cada uno, un pelo más claro
        // u oscuro. p en metros sobre la pared.
        float FacetTone(float2 p, float2 size, float amount)
        {
            float2 g = p / size;
            float row = floor(g.y);
            g.x += CityHash(float2(row, 3.7));
            float2 c = float2(floor(g.x), row), f = frac(g);
            float tri = CityHash(c + 7.3) < 0.5 ? step(1.0, f.x + f.y) : 2.0 + step(f.x, f.y);
            return 1.0 + amount * (CityHash(c * 1.7 + tri * 0.61) * 2.0 - 1.0);
        }

        // Grupos sueltos de sillares gordos que asoman del revoco. Devuelve cuánto hay de sillar.
        float StonePatch(float2 p, float pixel)
        {
            const float2 block = float2(0.86, 0.42);
            float row = floor(p.y / block.y);
            float x = p.x / block.x + 0.5 * frac(row * 0.5);
            float2 id = float2(floor(x), row);
            float2 f = float2(frac(x), frac(p.y / block.y)) * block;
            float cluster = step(0.84, CityHash(floor(id / float2(3.0, 4.0)) + 1.9)) * step(0.38, CityHash(id + 9.3));
            float2 e = min(f, block - f);
            return cluster * saturate((min(e.x, e.y) - 0.035) / pixel + 0.5) * saturate(0.16 / pixel - 0.6);
        }

        // Cristal de dibujo animado: dos tonos planos partidos en diagonal y, en algunas ventanas, dos brillos gordos.
        // Sale del cielo de la hora que es, así que cambia con el día.
        float3 FlatGlass(float2 p, float seed, float grazing, float pixel, float3 deep, float dayLight)
        {
            float3 sky = lerp(_CitySkyHorizon.rgb, _CitySkyTop.rgb, 0.45);
            float d = p.x * 0.8 + p.y;
            float split = saturate((d - (1.1 + 0.9 * frac(seed * 7.1))) / pixel + 0.5);
            float3 glass = deep * (0.25 + 0.75 * dayLight) + sky * lerp(0.10, 0.24, split) + sky * 0.35 * grazing;
            float shine = step(0.45, frac(seed * 23.3));
            float s = d - 1.5 - 0.7 * frac(seed * 3.7);
            float band = saturate((0.17 - abs(s)) / pixel + 0.5) + saturate((0.06 - abs(s - 0.42)) / pixel + 0.5);
            return glass + (sky * 0.35 + 0.10 * dayLight) * saturate(band) * shine;
        }

        // Un color de la paleta para el género de los escaparates y las paredes de las habitaciones.
        float3 GoodsColor(float h)
        {
            int i = (int)floor(h * 7.0);
            return i == 0 ? C_TOLDO_ROJO : i == 1 ? C_OCRE : i == 2 ? C_TOLDO_VERDE : i == 3 ? C_CRISTAL
                 : i == 4 ? C_CARTEL_AZUL : i == 5 ? C_CARTEL_AMARILLO : C_CREMA;
        }

        // Parte de los vecinos con la luz dada: algo más que los vivos, para que la noche no se quede a oscuras de golpe;
        // con la calle vacía, ninguna. La misma cuenta en ventanas, escaparates y rascacielos de las tres ciudades.
        float LightsAlive() { return min(_CityAlive * 1.35, 0.98); }

        // ¿Encendida? order (0..1): cuándo se enciende al caer la tarde, cada una a su hora entre el ocaso y la noche;
        // resident (0..1): su vecino, que al faltar la apaga para siempre.
        float WindowOn(float order, float resident)
        {
            return saturate((_CityNight - 0.08 - 0.55 * order) * 6.0) * step(resident, LightsAlive());
        }

        // Luz de una habitación (h 0..1): del amarillo de ventana al de farola y, unas pocas, el azul de una tele.
        float3 LampColor(float h) { return h > 0.94 ? C_CRISTAL : lerp(C_VENTANA, C_FAROLA, frac(h * 6.7)); }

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

        // ---------------------------------------------------------------- Pantallas de Times Square
        // Anuncios hechos con lo que ya hay: los carteles y neones del atlas de rótulos y formas planas de la
        // paleta (soles con rayos, franjas, cintas de letras). Cada pantalla cambia de anuncio cada 9 a 14 s,
        // a su paso, con un barrido; al morir la ciudad se van apagando, fallan y acaban enseñando calaveras.

        float ScreenHash(float a, float b) { return CityHash(float2(a * 0.731 + b * 0.117, b * 0.293 + a * 0.071)); }

        float3 ScreenPalette(float h)
        {
            int i = (int)floor(frac(h) * 8.0);
            return i == 0 ? C_TOLDO_ROJO : i == 1 ? C_CARTEL_AMARILLO : i == 2 ? C_CARTEL_AZUL : i == 3 ? C_NEON_ROSA
                 : i == 4 ? C_NEON_CIAN : i == 5 ? C_TOLDO_VERDE : i == 6 ? C_OCRE : C_CORNISA;
        }

        static float _ScreenLod;
        float3 SampleSigns(float2 uv) { return SAMPLE_TEXTURE2D_LOD(_Signs, sampler_Signs, uv, _ScreenLod).rgb; }

        // Cartel vertical (1:2) del atlas: los ocho de la fila de 1024..1536 px. Los de calavera son el 3 y el 6.
        float3 Poster(float2 uv, float index)
        {
            float2 inner = lerp(float2(0.02, 0.01), float2(0.98, 0.99), saturate(uv));
            return SampleSigns(float2((index + inner.x) / 8.0, 0.25 + 0.25 * inner.y));
        }

        // Cinta de titulares del atlas: una tira de 4096 x 64 px partida en cuatro renglones de 1024 (x 1024..2047,
        // y 1792..2047). x se mide en alturas de renglón (la tira mide 64) y da la vuelta; ly va de 0 (abajo) a 1.
        // Letra blanca sobre negro: devuelve cuánta letra hay.
        float TickerText(float x, float ly)
        {
            float s = frac(x / 64.0);
            float line_ = floor(s * 4.0);
            float lx = clamp(frac(s * 4.0), 0.0005, 0.9995);
            float v = 1.0 - (1792.0 + line_ * 64.0 + (1.0 - clamp(ly, 0.04, 0.96)) * 64.0) / 2048.0;
            return SampleSigns(float2(0.5 + lx * 0.5, v)).r;
        }

        float3 ScreenProgram(int program, float2 uv, float2 size, float seed, float first, float t)
        {
            float aspect = size.x / max(size.y, 0.01);
            float3 a = ScreenPalette(seed * 3.1);
            float3 b = ScreenPalette(seed * 5.7 + 0.37);
            if (program == 0)
            {
                // Uno o varios carteles del atlas, uno junto a otro, con un vaivén lento.
                float n = max(1.0, round(aspect * 2.0));
                float slot = floor(uv.x * n);
                float2 local = float2(frac(uv.x * n), uv.y);
                local = (local - 0.5) * (0.96 - 0.03 * sin(t * 0.4 + slot)) + 0.5;
                // Seguidos desde el que le toca a su torre. El de Lethe Cola (1) no entra: ya tiene su pantalla (programa 4).
                float index = fmod(first + slot, 7.0);
                return Poster(local, index + step(0.5, index));
            }

            if (program == 1)
            {
                // Sol de anuncio: degradado, rayos que giran y un disco con franjas que sube y baja.
                float2 q = (uv - 0.5) * float2(aspect, 1.0);
                float2 c = q - float2(0.0, 0.06 * sin(t * 1.7));
                float r = length(c);
                float angle = atan2(c.y, c.x) + t * 0.25;
                float rays = step(0.5, frac(angle * 2.546));
                float3 col = lerp(a, a * 0.7, rays * 0.55) * lerp(0.8, 1.0, uv.y);
                float disc = step(r, 0.3);
                float stripes = step(0.62, frac((c.y + 0.3) * 6.0)) * step(c.y, -0.02);
                col = lerp(col, lerp(b, a * 0.4, stripes), disc);
                float ring = step(abs(r - 0.36), 0.02);
                return lerp(col, C_CORNISA, ring);
            }

            if (program == 2)
            {
                // Cinta de noticias: los titulares del atlas corren en varias líneas, sobre un fondo oscuro con franjas.
                float rows = max(2.0, round(size.y / max(size.x / 14.0, 0.6)));
                float row = floor(uv.y * rows);
                float speed = 1.6 + 1.2 * ScreenHash(row, seed); // Todas hacia la izquierda, cada una a su paso.
                float x = uv.x * aspect * rows + t * speed + ScreenHash(row, seed + 2.0) * 64.0;
                float glyph = TickerText(x, (frac(uv.y * rows) - 0.08) / 0.8);
                float band = step(0.9, frac(uv.y * rows)) + step(frac(uv.y * rows), 0.06);
                float3 ink = row < 0.5 ? C_CARTEL_AMARILLO : ScreenPalette(seed * 9.0 + row * 0.13);
                float3 col = lerp(C_CARTEL_AZUL * 0.25, C_TINTA, 0.5);
                col = lerp(col, a * 0.6, band);
                return lerp(col, ink, glyph);
            }

            if (program == 3)
            {
                // Franjas de colores en diagonal que avanzan y una banda con el nombre en grande (los titulares, despacio).
                float diagonal = uv.x * aspect + uv.y * 0.6 - t * 0.35;
                float3 col = ScreenPalette(floor(diagonal * 7.0) * 0.137 + seed);
                float band = step(abs(uv.y - 0.5), 0.19);
                _ScreenLod = max(_ScreenLod - 2.0, 0.0);
                float glyph = TickerText(uv.x * aspect / 0.38 + t * 0.9 + seed * 64.0, (uv.y - 0.31) / 0.38);
                glyph = saturate((glyph - 0.5) * 5.0 + 0.5); // Letras enormes: se recortan, no se emborronan.
                col = lerp(col, C_CORNISA, band);
                return lerp(col, C_TINTA, glyph * band);
            }

            // Neones y rótulos del atlas en grande: los rótulos de tienda (4:1) o la cinta de neón del tambor.
            if (aspect > 2.6 && ScreenHash(seed, 4.0) > 0.4)
            {
                float n = max(1.0, round(aspect / 4.0));
                float cell = floor(ScreenHash(floor(uv.x * n), seed) * 32.0);
                float2 local = float2(frac(uv.x * n), uv.y);
                float column = fmod(cell, 4.0), line_ = floor(cell / 4.0);
                local = lerp(0.02, 0.98, local);
                return SampleSigns(float2((column + local.x) * 0.25, 1.0 - (line_ + 1.0 - local.y) * 0.0625));
            }

            float2 wide = float2(frac(uv.x - t * 0.03), uv.y);
            return SampleSigns(float2(wide.x * 0.5, 0.01 + wide.y * 0.115));
        }

        // Color de la pantalla en este punto (sin luz): x 0..1 a lo ancho, y 0..1 a lo alto.
        float3 ScreenColor(float2 uv, float2 size, float seed, float hint, float t)
        {
            float period = 9.0 + 5.0 * frac(seed * 23.7); // Cada una con su compás: nunca cambian todas a la vez.
            float clock = t + seed * 41.0;
            float slot = floor(clock / period);
            float local = clock - slot * period;
            float pick = ScreenHash(slot, seed * 17.0);
            // Los decimales de hint traen el turno de la torre y su primer cartel (TimesBlocks.Ad): dos pantallas cercanas
            // no enseñan el mismo anuncio. Turno 1: Lethe Cola y rótulos; 2: franjas; 3: titulares; y todas, sus carteles.
            int ad = (int)round(frac(hint) * 64.0);
            float turn = floor(ad / 8.0);
            int own = turn < 0.5 ? (int)floor(pick * 4.0) : turn < 1.5 ? 4 : turn < 2.5 ? 3 : 2;
            bool posters = pick < 0.35 && size.x < size.y * 1.2; // Dos carteles como mucho: con más, se repiten entre vecinas.
            int program = hint > 0.99 ? (int)floor(hint + 0.01) - 1 : posters && turn > 0.5 ? 0 : own;

            // Al morir la ciudad, cada vez más pantallas enseñan una calavera.
            float dead = 1.0 - _CityAlive;
            bool skull = ScreenHash(slot + 7.0, seed) < dead * 0.9 - 0.15;
            float3 c;
            if (skull)
            {
                float n = max(1.0, round(size.x / max(size.y, 0.01) * 2.0));
                c = Poster(float2(frac(uv.x * n), uv.y), ScreenHash(floor(uv.x * n), slot) < 0.5 ? 3.0 : 6.0);
            }
            else
            {
                c = ScreenProgram(program, uv, size, seed, ad - turn * 8.0, local);
            }

            // Barrido al cambiar: una cortina de color que cruza la pantalla.
            float wipe = saturate(local / 0.45);
            float curtain = step(abs(uv.x - wipe), 0.06) * step(local, 0.45);
            return lerp(c * step(uv.x, wipe + 0.06), ScreenPalette(seed * 2.3 + slot * 0.1), curtain);
        }

        // ---------------------------------------------------------------- Muro cortina de los rascacielos

        float3 CurtainShade(CityVaryings input, float3 N, float3 V, float3 tint, inout SurfaceData surface)
        {
            float2 meters = input.uv;
            float seed = input.uv1.x;
            float2 bay = max(input.uv1.yz, float2(0.5, 1.0));
            bool masonry = input.uv1.w > 0.5;
            float2 cellId = floor(meters / bay);
            float2 local = frac(meters / bay) * bay; // Metros dentro de la celda.
            float2 px = fwidth(meters) + 1e-4;
            float pixel = max(px.x, px.y);
            float h = CityHash(cellId + seed * 31.0);
            float hFloor = CityHash(float2(cellId.y, seed * 7.0));

            // Hueco de la ventana dentro de la celda (en la obra, un hueco con marco; en el cristal, casi todo).
            float2 open = masonry ? float2(bay.x * 0.24, bay.y * 0.26) : float2(0.13, bay.y * 0.24);
            float2 openTop = masonry ? float2(bay.x * 0.76, bay.y * 0.82) : float2(bay.x - 0.13, bay.y - 0.1);
            float2 inside = saturate((local - open) / px + 0.5) * saturate((openTop - local) / px + 0.5);
            float glassMask = inside.x * inside.y;
            float far = saturate(max(px.x / bay.x, px.y / bay.y) * 3.0 - 0.6); // Lejos, la rejilla se funde.

            // Lo que no es cristal, en bloques de color: obra en facetas con marcos claros y una imposta cada cuatro
            // plantas, o montantes gordos y antepechos del tono del edificio.
            float3 frame;
            if (masonry)
            {
                frame = tint * FacetTone(meters, float2(6.5, 5.0), 0.05);
                float2 ring = saturate((local - open + float2(0.26, 0.34)) / px + 0.5) * saturate((openTop + float2(0.26, 0.3) - local) / px + 0.5);
                frame = lerp(frame, lerp(tint, C_CORNISA, 0.62), ring.x * ring.y * (1.0 - far));
                float belt = step(fmod(cellId.y + 400.0, 4.0), 0.5) * saturate((0.5 - local.y) / px.y + 0.5);
                frame = lerp(frame, lerp(tint, C_CORNISA, 0.7), belt);
            }
            else
            {
                float spandrel = saturate((open.y - local.y) / px.y + 0.5);
                frame = lerp(tint * 0.62, tint * lerp(0.86, 1.0, step(0.5, hFloor)), spandrel);
            }

            // Cristal plano: cada paño, uno de tres tonos, y brillos diagonales enormes que cruzan la fachada entera.
            float dayLight = saturate(dot(_CitySkyHorizon.rgb, 0.333) * 1.5);
            float grazing = pow(1 - saturate(dot(V, N)), 3);
            float3 sky = lerp(_CitySkyHorizon.rgb, _CitySkyTop.rgb, 0.45);
            float tone = floor(h * 3.0) * 0.5;
            float3 glass;
            if (masonry)
            {
                glass = lerp(C_PIZARRA, C_CARTEL_AZUL, 0.25) * 0.42 * (0.25 + 0.75 * dayLight) + sky * (lerp(0.06, 0.16, tone) + 0.25 * grazing);
            }
            else
            {
                float3 deep = lerp(tint, C_CARTEL_AZUL, 0.4) * 0.5;
                glass = deep * (0.25 + 0.75 * dayLight) + sky * (lerp(0.12, 0.26, tone) + 0.4 * grazing);
                float d = (meters.x * 0.75 + meters.y) / 46.0 + seed * 5.0;
                float dp = pixel / 40.0 + 1e-4;
                float gleam = Band(frac(d) - 0.5, 0.11, dp) + Band(frac(d) - 0.68, 0.035, dp);
                glass += (sky * 0.22 + 0.04 * dayLight) * gleam;
            }

            // De lejos, cuando la rejilla se funde, la media de todas en vez de un azar por píxel que parpadearía.
            float lit = step(h, 0.62) * step(0.12, hFloor) * WindowOn(frac(h * 157.3), frac(h * 91.7 + seed));
            lit = lerp(lit, 0.55 * saturate((_CityNight - 0.08) * 1.6) * LightsAlive(), far);
            float3 office = lerp(LampColor(frac(h * 43.1)), lerp(C_VENTANA, C_FAROLA, 0.5), far) * (masonry ? 1.0 : 0.85);
            glass += office * lit * _WindowGlow * 0.9;

            float mask = lerp(glassMask, masonry ? 0.32 : 0.7, far);
            surface.albedo = lerp(frame, C_TINTA, mask);
            surface.smoothness = lerp(0.15, 0.6, mask);
            return glass * mask;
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
            float2 metersWall = float2(length(fwidth(input.positionWS.xz)), heightW) + 1e-4;

            // Degradado de la guía: abajo un 20 % más oscuro, arriba el color tal cual.
            float rise = lerp(0.8, 1.0, smoothstep(-1.0, 24.0, input.positionWS.y));

            [branch] if (material == M_WALL)
            {
                float2 p = float2(dot(input.positionWS, T), input.positionWS.y);
                surface.albedo = tint * rise * FacetTone(p, float2(3.4, 2.8), 0.075) * lerp(1.0, 0.84, StonePatch(p, max(metersWall.x, metersWall.y)));
                surface.smoothness = 0.1;
            }
            else if (material == M_STONE)
            {
                surface.albedo = tint * lerp(0.9, 1.0, rise);
                // En la cara de arriba de cornisas y alféizares, un poco más de luz: se lee el canto.
                surface.albedo *= CityFaceTone(N);
                if (input.uv1.w > 0.5)
                {
                    // Monumentos: sillería de bloques de 3 x 1,5 m, cada uno de su tono.
                    float2 block = float2(dot(input.positionWS, T) / 3.0, input.positionWS.y / 1.5);
                    block.x += 0.5 * frac(floor(block.y) * 0.5) * 2.0 * 0.5;
                    surface.albedo *= lerp(0.92, 1.05, CityHash(floor(block) + 4.7));
                }

                // Monumentos (uv1.w = 1): focos cálidos de noche, más fuertes abajo, donde están los proyectores.
                float flood = input.uv1.w * smoothstep(0.2, 0.7, _CityNight) * saturate(_CityAlive * 2.0 + 0.15);
                surface.emission = surface.albedo * C_FAROLA * flood * (0.55 - 0.3 * saturate(input.positionWS.y / 55.0));
            }
            else if (material == M_IRON || material == M_RAIL)
            {
                surface.albedo = tint * CityFaceTone(N);
                surface.smoothness = 0.3; // Satinado.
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
                // Escamas gordas de 1,1 x 0,85 m, redondeadas y contrapeadas; cada una, un tono.
                float y = input.positionWS.y / 0.85;
                float row = floor(y);
                float along = dot(input.positionWS.xz, normalize(float2(-N.z, N.x) + 1e-5)) / 1.1 + 0.5 * frac(row * 0.5);
                float near = saturate(0.17 / heightW - 0.5);
                float2 f = float2(frac(along) - 0.5, frac(y));
                float edge = f.y - 0.62 * f.x * f.x * 2.0; // Borde de abajo en arco: por debajo asoma la hilada anterior.
                float below = saturate(-edge / (heightW / 0.85) + 0.5);
                float2 id = float2(floor(along), row);
                float2 idBelow = float2(floor(along + 0.5 - frac(row * 0.5)), row - 1.0);
                float tone = lerp(CityHash(id + 2.1), CityHash(idBelow + 2.1), below);
                float shade = lerp(1.0, 0.8, below) * lerp(0.92, 1.08, tone);
                surface.albedo = tint * lerp(1.0, shade, near) * CityFaceTone(N);
                surface.smoothness = 0.25;
            }
            else if (material == M_AWNING)
            {
                // Rayas anchas de lona con un color de la paleta y crudo; la luz pasa a través.
                float stripe = Band(frac(input.uv.x / 0.8) - 0.5, 0.25, fwidth(input.uv.x / 0.8));
                surface.albedo = lerp(C_TOLDO_CRUDO, tint, max(stripe, step(0.5, input.uv1.y))); // uv1.y = 1: los costados, lisos.
                surface.albedo *= input.uv1.x > 0.5 ? 0.94 : 1.0;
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
            else if (material == M_SCREEN)
            {
                // Pantalla de LED: se ve de día y deslumbra de noche. Se apaga con su vecino (la semilla).
                float seed = input.uv1.x;
                float2 size = max(input.uv1.yz, float2(0.1, 0.1));
                float2 uv = input.uv;
                _ScreenLod = clamp(log2(max(fwidth(uv.x), fwidth(uv.y)) * 400.0 + 1e-5), 0.0, 7.0);
                float alive = _CityAlive;
                float on = step(frac(seed * 7.13), alive * 1.35); // Como las ventanas: se van con la gente, sueltas.
                bool tube = input.uv1.w > 8.5; // Tubo de neón del marco: color liso, el del vértice.
                // Respira despacio, cada una a su paso.
                float pulse = 1.0 + (tube ? 0.22 : 0.1) * sin(_Time.y * (0.5 + 0.4 * frac(seed * 3.7)) + seed * 41.0);
                // Cuando queda poca gente, la imagen se rompe en franjas que se desplazan.
                float glitch = (1 - smoothstep(0.08, 0.35, alive)) * step(0.7, CityHash(float2(floor(uv.y * 14.0), floor(_Time.y * 6.0) + seed * 9.0)));
                uv.x = frac(uv.x + glitch * 0.13);
                float3 c = tube ? C_TINTA : ScreenColor(uv, size, seed, input.uv1.w, _Time.y);
                // Puntos del LED, que solo se ven de cerca.
                float2 dots = frac(input.uv * size / 0.06) - 0.5;
                float nearDots = saturate(1.5 - max(fwidth(input.uv.x) * size.x, fwidth(input.uv.y) * size.y) * 25.0);
                c *= lerp(1.0, 0.55 + 0.45 * step(length(dots), 0.42), nearDots);
                float flicker = lerp(step(0.3, frac(sin(floor(_Time.y * 13.0) + seed * 50.0) * 437.5)), 1, saturate(alive * 3.0));
                float3 V2 = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float fresnelScreen = 0.04 + 0.6 * pow(1 - saturate(dot(V2, N)), 5);
                surface.albedo = C_TINTA;
                surface.smoothness = 0.85;
                // El color de vértice manda: blanco, a plena luz; gris, las que van detrás.
                float3 light = tube ? tint * (0.55 + 1.9 * _CityNight) : c * c * tint * (0.95 + 2.4 * _CityNight);
                surface.emission = light * pulse * on * flicker
                    + CitySkyReflection(reflect(-V2, N)) * fresnelScreen * 0.4;
            }
            else if (material == M_LATTICE)
            {
                // Hierro de la torre: de noche se enciende en oro y, a ratos, centellea. uv1.w trae la luz de cada cara
                // (ParisLandmarks.Lit): lo de fuera, claro; lo que mira hacia dentro, casi apagado. Nace abajo y se apaga al subir.
                surface.albedo = tint * rise * CityFaceTone(N);
                surface.smoothness = 0.3;
                surface.metallic = 0.25;
                float lights = input.uv1.w * saturate(_CityAlive * 2.5 + 0.12) * smoothstep(0.15, 0.6, _CityNight); // Como los focos: se apaga de las últimas.
                float2 cell = floor(input.uv / max(input.uv1.y, 0.2) * 2.0);
                float sparkleTime = step(frac(_Time.y / 50.0), 0.24);
                float sparkle = step(0.965, CityHash(cell + floor(_Time.y * 9.0) * 0.37 + input.uv1.x * 13.0)) * sparkleTime;
                surface.emission = lerp(C_LATON, C_FAROLA, 0.35) * lights * (1.75 - 0.95 * saturate(input.positionWS.y / 200.0))
                    + C_CORNISA * sparkle * lights * 7.0;
            }
            else if (material == M_CURTAIN)
            {
                float3 V2 = GetWorldSpaceNormalizeViewDir(input.positionWS);
                surface.emission = CurtainShade(input, N, V2, tint * lerp(0.9, 1.0, rise), surface);
            }
            else if (material == M_HEDGE)
            {
                // Seto en facetas grandes, como las copas de los árboles, más claras arriba; al morir la ciudad se secan.
                float2 p = horizontal ? input.positionWS.xz : float2(dot(input.positionWS, T), input.positionWS.y);
                float3 leaf = tint * FacetTone(p, float2(0.95, 0.7), 0.16) * lerp(0.85, 1.08, saturate(N.y));
                float dry = saturate((1 - _CityAlive) * 1.4 - 0.3);
                surface.albedo = lerp(leaf, dot(leaf, float3(0.35, 0.5, 0.15)) * 2.0 * C_OTONO, dry * 0.8);
                surface.smoothness = 0.1;
            }
            else // Ventana o escaparate.
            {
                bool shop = material == M_SHOP;
                float seed = input.uv1.x;
                float2 size = input.uv1.yz;
                float2 uv = input.uv;

                // Carpintería gruesa: marco, montante central y travesaño (escaparates: lunas de 1,8 m).
                float2 edge = min(meters, size - meters);
                float bar = min(edge.x, edge.y);
                float pixel = max(metersW.x, metersW.y);
                if (shop)
                {
                    float panes = max(1.0, round(size.x / 1.8));
                    float pane = frac(uv.x * panes) * size.x / panes;
                    bar = min(bar, min(abs(meters.y - (size.y - 0.72)), min(pane, size.x / panes - pane)) + 0.05);
                }
                else
                {
                    bar = min(bar, abs(meters.x - size.x * 0.5) + 0.07);
                    if (size.y > 1.5) bar = min(bar, abs(meters.y - size.y * 0.7) + 0.08);
                }

                float isFrame = saturate(((shop ? 0.12 : 0.14) - bar) / pixel + 0.5);

                // Encendida: solo si sigue vivo quien vive ahí; unas pocas no se encienden nunca.
                // Los escaparates abren la noche: se encienden en la primera mitad.
                float lit = WindowOn(frac(seed * 157.3) * (shop ? 0.5 : 1.0), seed) * (shop ? 1 : step(0.22, frac(seed * 91.7)));
                float lampPick = frac(seed * 43.1);
                float3 lampColor = LampColor(shop ? lampPick * 0.94 : lampPick);
                if (shop && frac(seed * 23.9) > 0.8)
                {
                    lampColor = lerp(lampColor, lampPick < 0.5 ? C_NEON_ROSA : C_NEON_CIAN, 0.7); // Una de cada cinco tiendas, con luz de neón.
                }
                else if (!shop && lampPick > 0.94)
                {
                    lampColor *= 0.8 + 0.2 * step(0.5, frac(_Time.y * 1.3 + seed * 9.0)); // Una tele.
                }

                float dayLight = saturate(dot(_CitySkyHorizon.rgb, 0.333) * 1.5);
                float grazing = pow(1 - saturate(dot(V, N)), 4);
                float3 interior;
                float lamp, seen; // seen: cuánto se ve lo de dentro a la luz del día.
                if (shop)
                {
                    // Habitación fingida y, delante, el género: bultos gordos de colores en dos baldas.
                    float4 room = Room(uv, size, float3(dot(-V, T), dot(-V, B), dot(-V, N)), seed, 4.5);
                    interior = room.rgb;
                    lamp = room.w;
                    float2 slot = float2(meters.x / 0.62, meters.y / 0.95);
                    float2 cell = floor(slot), inCell = frac(slot);
                    float h = CityHash(cell + seed * 77.0);
                    float wide = 0.24 + 0.16 * frac(h * 5.3), tall = 0.4 + 0.42 * frac(h * 9.1);
                    float2 q = float2(abs(inCell.x - 0.5), inCell.y - 0.12);
                    float round_ = h > 0.55 ? step(q.x * q.x / (wide * wide) + (q.y - tall * 0.5) * (q.y - tall * 0.5) / (tall * tall * 0.25), 1.0)
                                            : step(q.x, wide) * step(q.y, tall);
                    float item = round_ * step(0.0, q.y) * step(meters.y, 1.9) * step(0.14, h);
                    float shelf = step(inCell.y, 0.12) * step(meters.y, 1.95);
                    float near = saturate(1.8 - metersW.x * 7.0);
                    interior = lerp(interior, GoodsColor(frac(h * 3.7)), item * near);
                    interior = lerp(interior, C_MADERA_OSCURA, shelf * near);
                    seen = lerp(0.3, 0.55, max(item, shelf) * near);
                }
                else
                {
                    // Un color plano detrás y, en bloques, cortinas o persiana: se leen también de día.
                    interior = lerp(C_CREMA, GoodsColor(frac(seed * 17.3)), 0.35);
                    lamp = lerp(0.62, 1.1, step(uv.y, 0.72)); // La luz de la lámpara, cortada en dos tonos.
                    seen = 0.0;
                    float open = 0.16 + 0.2 * frac(seed * 13.7);
                    float side = min(uv.x, 1 - uv.x);
                    float slope = open + 0.12 * step(uv.y, 0.35) * step(0.5, frac(seed * 3.9)); // Recogida por abajo.
                    float curtain = step(0.45, frac(seed * 61.3)) * step(side, slope);
                    float3 cloth = frac(seed * 71.9) < 0.7 ? C_TOLDO_CRUDO : lerp(C_TOLDO_CRUDO, GoodsColor(frac(seed * 37.7)), 0.6);
                    interior = lerp(interior, cloth, curtain);
                    float blind = frac(seed * 29.1) < 0.35 ? 0.2 + 0.6 * frac(seed * 53.0) : 0;
                    float3 slats = frac(seed * 3.3) < 0.5 ? C_TOLDO_VERDE : C_OCRE;
                    slats *= lerp(0.9, lerp(0.76, 1.0, step(0.25, frac(meters.y / 0.24))), saturate(2.0 - metersW.y * 14.0));
                    float down = step(1 - blind, uv.y);
                    interior = lerp(interior, slats, down);
                    lit *= 1 - 0.85 * down;
                    seen = max(curtain, down) * 0.62;
                }

                float3 deep = lerp(C_PIZARRA, C_CARTEL_AZUL, 0.4) * 0.45;
                float3 glass = FlatGlass(meters, seed, grazing, pixel * 1.5, deep, dayLight);
                glass = lerp(glass, interior * (0.08 + 0.62 * dayLight), seen);
                // Sombra del hueco: una franja plana bajo el dintel y junto a una jamba.
                glass *= lerp(1.0, 0.72, step(size.y - 0.3, meters.y) * step(0.5, dayLight) * (shop ? 0.5 : 1.0));
                glass *= 1 - 0.75 * lit;
                glass += interior * lampColor * lamp * lit * _WindowGlow * (shop ? 1.15 : 1.0);

                float carpentry = input.uv1.w;
                float3 frameColor = shop ? tint : carpentry < 0.5 ? C_CORNISA : carpentry < 1.5 ? C_VERDE_FORJA : C_MADERA;
                surface.albedo = lerp(C_TINTA, frameColor, isFrame);
                surface.smoothness = lerp(0.55, 0.2, isFrame);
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
