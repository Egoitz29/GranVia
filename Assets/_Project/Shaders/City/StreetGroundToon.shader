// Suelo de la avenida en low poly: colores lisos, baldosas grandes, pintura gruesa y charcos de bordes rectos.
// El mismo trazado que StreetGround (todo se decide por la posición en el mundo), sin texturas.
Shader "GranVia/City/Street Ground Toon"
{
    Properties
    {
        _PromenadeColor("Paseo", Color) = (0.78, 0.63, 0.47, 1)
        _PatternColor("Cenefas del paseo", Color) = (0.60, 0.34, 0.27, 1)
        _SidewalkColor("Acera", Color) = (0.70, 0.68, 0.66, 1)
        _AsphaltColor("Asfalto", Color) = (0.30, 0.32, 0.40, 1)
        _KerbColor("Bordillo", Color) = (0.88, 0.86, 0.80, 1)
        _PaintColor("Pintura vial", Color) = (0.96, 0.94, 0.86, 1)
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
            float4 _PromenadeColor, _PatternColor, _SidewalkColor, _AsphaltColor, _KerbColor, _PaintColor, _StreetAxis, _Crossings, _SideStreets;
        CBUFFER_END
        #include "CityCore.hlsl"
        #include "CityPasses.hlsl"

        // Banda con borde suavizado según la distancia (no parpadea a lo lejos).
        float Band(float value, float w, float halfWidth)
        {
            w = w * 0.75 + 1e-4;
            return saturate((halfWidth - abs(value)) / w + 0.5) * saturate(halfWidth * 2.0 / w);
        }

        // Baldosas a matajunta: cada una con su tono (1 = el medio) y la junta algo más oscura.
        float Tiles(float2 p, float2 size, float joint, float variation)
        {
            float2 w = fwidth(p);
            float row = floor(p.y / size.y);
            p.x += 0.5 * size.x * frac(row * 0.5) * 2.0;
            float2 cell = float2(floor(p.x / size.x), row);
            float2 inCell = (frac(p / size) - 0.5) * size;
            float line01 = max(Band(0.5 * size.x - abs(inCell.x), w.x, joint), Band(0.5 * size.y - abs(inCell.y), w.y, joint));
            float seen = saturate(1.6 - 2.0 * max(w.x / size.x, w.y / size.y)); // De lejos se funden en un solo tono.
            return (1 + variation * (CityHash(cell + 0.5) * 2 - 1) * seen) * (1 - 0.22 * line01);
        }

        // En qué triángulo de una rejilla cae p: xy = celda, z = cuál de los dos.
        float3 TriangleCell(float2 p)
        {
            float2 i = floor(p), f = p - i;
            return float3(i, step(f.x, f.y));
        }

        // Ruido con interpolación recta dentro de cada triángulo: sus curvas de nivel son polígonos.
        float FacetNoise(float2 p)
        {
            float2 i = floor(p), f = p - i;
            float a = CityHash(i), c = CityHash(i + 1);
            if (f.x > f.y)
            {
                float b = CityHash(i + float2(1, 0));
                return a + (b - a) * f.x + (c - b) * f.y;
            }

            float d = CityHash(i + float2(0, 1));
            return a + (d - a) * f.y + (c - d) * f.x;
        }

        float4 CityForwardFragment(CityVaryings input) : SV_Target
        {
            float2 p = input.positionWS.xz;
            float2 footprint = fwidth(p);
            float across = abs(p.y - _StreetAxis.x);

            float sideStreet = min(abs(p.x - _SideStreets.x), abs(p.x - _SideStreets.y));
            bool inSideStreet = across > _StreetAxis.w && sideStreet < _SideStreets.z - 2.2;
            bool promenade = across < _StreetAxis.z;
            bool sidewalk = across > _StreetAxis.w && !inSideStreet;

            float4 crossing4 = abs(p.x - _Crossings);
            float crossing = min(min(crossing4.x, crossing4.y), min(crossing4.z, crossing4.w));

            // Fuera de las ramas: llevan derivadas.
            float promenadeTiles = Tiles(p, float2(3.0, 1.5), 0.03, 0.10);
            float sidewalkTiles = Tiles(p.yx, float2(2.5, 2.5), 0.03, 0.09);
            float3 facet = TriangleCell(p / float2(7.0, 5.0));

            float3 albedo;
            if (promenade)
            {
                // Dos cenefas a lo largo y rombos en el centro.
                float zigzag = abs(frac(p.x / 6.0) - 0.5) * 6.0;
                float diamond = Band(zigzag + across - 2.2, footprint.x + footprint.y, 0.3);
                float border = Band(across - 5.4, footprint.y, 0.3);
                albedo = lerp(_PromenadeColor.rgb, _PatternColor.rgb, max(diamond, border) * 0.85) * promenadeTiles;
            }
            else if (sidewalk)
            {
                float border = max(Band(across - _StreetAxis.w - 2.2, footprint.y, 0.28), Band(across - 47.5, footprint.y, 0.28));
                albedo = _SidewalkColor.rgb * lerp(1, 0.66, border) * sidewalkTiles;
            }
            else
            {
                // Asfalto en facetas grandes, apenas distintas.
                float seen = saturate(1.5 - max(footprint.x, footprint.y) * 0.35);
                albedo = _AsphaltColor.rgb * (1 + 0.07 * (CityHash(facet.xy + facet.z * 31.0) * 2 - 1) * seen);

                float paint = 0;
                if (!inSideStreet)
                {
                    float bar = Band(frac(across / 1.4) * 1.4 - 0.7, footprint.y, 0.38);
                    float zebra = bar * Band(crossing, footprint.x, 2.1);
                    float dash = Band(frac(p.x / 9.0) * 9.0 - 2.0, footprint.x, 1.7);
                    float lanes = 0;
                    for (int i = 1; i < 5; i++)
                    {
                        lanes = max(lanes, Band(across - (_StreetAxis.z + 4.0 * i), footprint.y, i == 4 ? 0.16 : 0.12) * (i == 4 ? 1 : dash));
                    }

                    paint = max(zebra, lanes * step(3.4, crossing));
                    paint = max(paint, Band(crossing - 4.2, footprint.x, 0.28)); // Línea de detención.
                }

                albedo = lerp(albedo, _PaintColor.rgb, paint);
            }

            // Bordillo en bloques grandes y una franja de sombra en la calzada.
            float kerbDistance = min(abs(across - _StreetAxis.z), abs(across - _StreetAxis.w));
            bool kerbFace = abs(input.normalWS.y) < 0.5;
            bool kerb = kerbFace || (promenade && across > _StreetAxis.z - 0.45) || (sidewalk && across < _StreetAxis.w + 0.45);
            if (kerb)
            {
                float block = saturate(1.5 - footprint.x * 0.6);
                albedo = _KerbColor.rgb * (1 + 0.07 * (CityHash(float2(floor(p.x / 2.4), promenade ? 3 : 9)) * 2 - 1) * block);
                albedo *= 1 - 0.25 * Band(frac(p.x / 2.4) * 2.4 - 1.2, footprint.x, 0.025);
            }
            else if (!promenade && !sidewalk && !inSideStreet)
            {
                albedo *= lerp(0.78, 1, saturate((kerbDistance - 0.45) / (footprint.y + 1e-4) + 0.5));
            }

            // Charcos: manchas de bordes rectos que crecen con la humedad.
            float depth = 0.72 * FacetNoise(p / 4.2 + 70.0) + 0.28 * FacetNoise(p / 1.9 + 11.0);
            float shore = lerp(0.80, 0.585, _CityWet);
            float puddle = saturate((depth - shore) / (fwidth(depth) + 1e-4) + 0.5) * step(0.02, _CityWet) * (kerbFace ? 0 : 1);
            albedo *= lerp(1, 0.7, _CityWet) * lerp(1, 0.5, puddle);

            SurfaceData surface = (SurfaceData)0;
            surface.albedo = albedo;
            surface.smoothness = lerp(0.05 + 0.3 * _CityWet, 0.82, puddle);
            surface.occlusion = 1;
            surface.alpha = 1;
            surface.normalTS = float3(0, 0, 1);

            // El charco es un trozo de cielo, más claro cuanto más de lado se mira.
            float3 N = normalize(input.normalWS);
            float3 V = GetWorldSpaceNormalizeViewDir(input.positionWS);
            float grazing = pow(1 - saturate(dot(V, N)), 3);
            float3 sky = CitySkyReflection(reflect(-V, N));
            surface.emission = sky * puddle * (0.10 + 0.50 * grazing);

            // Lo que se derrama de los escaparates encendidos sobre la acera.
            float shop = p.x / 8.5 + 40.0;
            float2 shopCell = float2(floor(shop), p.y - _StreetAxis.x > 0 ? 1 : 2);
            float shopOn = step(CityHash(shopCell), _CityAlive * 1.3) * step(8.5, sideStreet);
            float spill = smoothstep(37.0, 50.0, across) * smoothstep(0.0, 0.3, frac(shop)) * smoothstep(1.0, 0.7, frac(shop));
            float3 shopColor = lerp(float3(1.0, 0.50, 0.18), float3(1.0, 0.74, 0.42), CityHash(shopCell + 9.0));
            surface.emission += albedo * shopColor * spill * shopOn * _CityNight * 1.1;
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
