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
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _StreetAxis, _Crossings, _SideStreets;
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

        float4 CityForwardFragment(CityVaryings input) : SV_Target
        {
            float2 p = input.positionWS.xz;
            float2 footprint = fwidth(p);
            float across = abs(p.y - _StreetAxis.x);
            float side = p.y - _StreetAxis.x;

            float sideStreet = min(abs(p.x - _SideStreets.x), abs(p.x - _SideStreets.y));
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

            if (promenade)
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

                // Tapas de registro de vez en cuando.
                float2 lidCell = floor(float2(p.x / 13.0, across / 6.0));
                float2 lidCenter = (lidCell + float2(0.5, 0.5)) * float2(13.0, 6.0);
                float lidR = distance(float2(p.x, across), lidCenter);
                float lidOn = step(0.62, CityHash(lidCell + side * 0.01)) * step(_StreetAxis.w + 2.0, lidCenter.y) * step(lidCenter.y, 46.0);
                float lid = Band(lidR, footprint.x + footprint.y, 0.36) * lidOn;
                float ring = Band(lidR - 0.36, footprint.x + footprint.y, 0.035) * lidOn;
                float ribs = Band(frac((p.x - lidCenter.x) / 0.12) - 0.5, footprint.x / 0.12, 0.12) * lid;
                albedo = lerp(albedo, C_TAPA * (1.0 + 0.25 * ribs), lid);
                albedo = lerp(albedo, C_BORDILLO, ring);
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
            float roof = 27.0 + 8.0 * CityHash(float2(floor(along / 23.0), sign(R.z)));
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
            float shopOn = step(CityHash(shopCell), _CityAlive * 1.3) * step(8.5, sideStreet);
            float spill = smoothstep(40.0, 44.0, across) * smoothstep(0.05, 0.2, frac(shop)) * smoothstep(0.95, 0.8, frac(shop));
            float3 shopColor = lerp(C_FAROLA, C_VENTANA, CityHash(shopCell + 9.0));
            surface.emission += albedo * shopColor * spill * shopOn * _CityNight * 0.9;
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
