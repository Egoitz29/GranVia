// Suelo de la avenida: losas en las aceras, adoquín en el paseo central, asfalto con marcas viales,
// bordillos de granito y charcos. Todo se decide por la posición en el mundo (z respecto al eje de la calle).
Shader "GranVia/City/Street Ground"
{
    Properties
    {
        [NoScaleOffset] _SidewalkColor("Acera", 2D) = "grey" {}
        [NoScaleOffset] _SidewalkNormal("Acera normal", 2D) = "bump" {}
        [NoScaleOffset] _SidewalkMask("Acera máscara", 2D) = "grey" {}
        [NoScaleOffset] _PromenadeColor("Paseo", 2D) = "grey" {}
        [NoScaleOffset] _PromenadeNormal("Paseo normal", 2D) = "bump" {}
        [NoScaleOffset] _PromenadeMask("Paseo máscara", 2D) = "grey" {}
        [NoScaleOffset] _AsphaltColor("Asfalto", 2D) = "grey" {}
        [NoScaleOffset] _AsphaltNormal("Asfalto normal", 2D) = "bump" {}
        [NoScaleOffset] _AsphaltMask("Asfalto máscara", 2D) = "grey" {}
        _SidewalkTint("Tono acera", Color) = (0.95, 0.92, 0.88, 1)
        _PromenadeTint("Tono paseo", Color) = (1, 0.95, 0.88, 1)
        _AsphaltTint("Tono asfalto", Color) = (0.75, 0.76, 0.8, 1)
        _PaintColor("Pintura vial", Color) = (0.78, 0.77, 0.72, 1)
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
            float4 _SidewalkTint, _PromenadeTint, _AsphaltTint, _PaintColor, _StreetAxis, _Crossings, _SideStreets;
        CBUFFER_END
        TEXTURE2D(_SidewalkColor); TEXTURE2D(_SidewalkNormal); TEXTURE2D(_SidewalkMask);
        TEXTURE2D(_PromenadeColor); TEXTURE2D(_PromenadeNormal); TEXTURE2D(_PromenadeMask);
        TEXTURE2D(_AsphaltColor); TEXTURE2D(_AsphaltNormal); TEXTURE2D(_AsphaltMask);
        SAMPLER(sampler_SidewalkColor);
        #include "CityCore.hlsl"
        #include "CityPasses.hlsl"

        // Banda con borde suavizado según la distancia (no parpadea a lo lejos).
        float Band(float value, float w, float halfWidth)
        {
            w = w * 0.75 + 1e-4;
            return saturate((halfWidth - abs(value)) / w + 0.5) * saturate(halfWidth * 2.0 / w);
        }

        // Las fotos del pavimento son muy anaranjadas: se quedan con su relieve y parte de su color.
        float3 Pavement(float3 c, float keep, float3 tint)
        {
            return lerp(dot(c, float3(0.3, 0.55, 0.15)).xxx, c, keep) * tint;
        }

        float4 CityForwardFragment(CityVaryings input) : SV_Target
        {
            float2 p = input.positionWS.xz;
            float2 footprint = fwidth(p);
            float across = abs(p.y - _StreetAxis.x);
            float broad = CityFbm(p * 0.045);
            float fine = CityFbm(p * 0.7 + 5.0);

            float sideStreet = min(abs(p.x - _SideStreets.x), abs(p.x - _SideStreets.y));
            bool inSideStreet = across > _StreetAxis.w && sideStreet < _SideStreets.z - 2.2;
            bool promenade = across < _StreetAxis.z;
            bool sidewalk = across > _StreetAxis.w && !inSideStreet;

            float4 crossing4 = abs(p.x - _Crossings);
            float crossing = min(min(crossing4.x, crossing4.y), min(crossing4.z, crossing4.w));

            // Derivadas fuera de las ramas: cada zona tiene su escala.
            float2 uvP = p / 2.4, uvS = p.yx / 3.2, uvA = p / 4.5;
            float2 dx = ddx(p), dy = ddy(p);
            float3 albedo, nTS;
            float4 mask;

            [branch] if (promenade)
            {
                albedo = SAMPLE_TEXTURE2D_GRAD(_PromenadeColor, sampler_SidewalkColor, uvP, dx / 2.4, dy / 2.4).rgb;
                albedo = Pavement(albedo, 0.42, _PromenadeTint.rgb * float3(1.28, 1.16, 1.08));
                nTS = CityUnpackNormal(SAMPLE_TEXTURE2D_GRAD(_PromenadeNormal, sampler_SidewalkColor, uvP, dx / 2.4, dy / 2.4), 1);
                mask = SAMPLE_TEXTURE2D_GRAD(_PromenadeMask, sampler_SidewalkColor, uvP, dx / 2.4, dy / 2.4);
                // Cenefas oscuras a lo largo y rombos en el centro del paseo.
                float zigzag = abs(frac(p.x / 6.0) - 0.5) * 6.0;
                float diamond = Band(zigzag + across - 2.2, footprint.x + footprint.y, 0.16);
                float border = max(Band(across - 5.2, footprint.y, 0.14), Band(across - 5.7, footprint.y, 0.07));
                albedo *= lerp(1, float3(0.34, 0.3, 0.3), max(diamond, border) * 0.85);
            }
            else if (sidewalk)
            {
                albedo = SAMPLE_TEXTURE2D_GRAD(_SidewalkColor, sampler_SidewalkColor, uvS, dx.yx / 3.2, dy.yx / 3.2).rgb;
                albedo = Pavement(albedo, 0.22, _SidewalkTint.rgb * 1.5);
                nTS = CityUnpackNormal(SAMPLE_TEXTURE2D_GRAD(_SidewalkNormal, sampler_SidewalkColor, uvS, dx.yx / 3.2, dy.yx / 3.2), 1);
                nTS.xy = nTS.yx;
                mask = SAMPLE_TEXTURE2D_GRAD(_SidewalkMask, sampler_SidewalkColor, uvS, dx.yx / 3.2, dy.yx / 3.2);
                float border = max(Band(across - _StreetAxis.w - 2.2, footprint.y, 0.2), Band(across - 47.5, footprint.y, 0.2));
                albedo *= lerp(1, float3(0.42, 0.4, 0.42), border * 0.8);
            }
            else
            {
                albedo = SAMPLE_TEXTURE2D_GRAD(_AsphaltColor, sampler_SidewalkColor, uvA, dx / 4.5, dy / 4.5).rgb * _AsphaltTint.rgb;
                nTS = CityUnpackNormal(SAMPLE_TEXTURE2D_GRAD(_AsphaltNormal, sampler_SidewalkColor, uvA, dx / 4.5, dy / 4.5), 1);
                mask = SAMPLE_TEXTURE2D_GRAD(_AsphaltMask, sampler_SidewalkColor, uvA, dx / 4.5, dy / 4.5);

                // Rodadas más claras, remiendos y manchas de aceite en el centro de cada carril.
                float lane = frac((across - _StreetAxis.z) / 4.0);
                albedo *= 1.0 - 0.06 * cos(lane * 12.566);
                albedo *= lerp(1, 0.72, smoothstep(0.62, 0.8, fine) * saturate(1 - abs(lane - 0.5) * 5));
                float2 patchCell = floor(p / float2(7.0, 4.0) + 0.5 * broad);
                albedo *= lerp(1, 0.84, step(0.86, CityHash(patchCell)));

                float paint = 0;
                if (!inSideStreet)
                {
                    float bar = Band(frac(across / 1.1) * 1.1 - 0.55, footprint.y, 0.27);
                    float zebra = bar * Band(crossing, footprint.x, 2.1);
                    float dash = step(frac(p.x / 9.0), 0.42);
                    float lanes = 0;
                    for (int i = 1; i < 5; i++)
                    {
                        lanes = max(lanes, Band(across - (_StreetAxis.z + 4.0 * i), footprint.y, i == 4 ? 0.12 : 0.07) * (i == 4 ? 1 : dash));
                    }

                    lanes = max(lanes, Band(across - _StreetAxis.z - 0.45, footprint.y, 0.06));
                    paint = max(zebra, lanes * step(3.4, crossing));
                    paint = max(paint, Band(crossing - 4.2, footprint.x, 0.22)); // Línea de detención.
                }

                paint *= saturate(1.15 - smoothstep(0.45, 0.85, fine) * 0.9);
                albedo = lerp(albedo, _PaintColor.rgb * (0.85 + 0.3 * mask.g), paint * 0.88);
                mask.a = lerp(mask.a, 0.35, paint);
            }

            // Bordillo de granito y la sombra de la junta en la calzada.
            float kerbDistance = min(abs(across - _StreetAxis.z), abs(across - _StreetAxis.w));
            bool kerb = (promenade && across > _StreetAxis.z - 0.32) || (sidewalk && across < _StreetAxis.w + 0.32);
            bool kerbFace = abs(input.normalWS.y) < 0.5; // La cara vertical del bordillo.
            kerb = kerb || kerbFace;
            if (kerb)
            {
                float joint = Band(frac(p.x / 1.2) * 1.2 - 0.6, footprint.x, 0.01);
                albedo = float3(0.50, 0.49, 0.47) * (0.8 + 0.35 * CityNoise(p * 40.0)) * (1 - 0.6 * joint);
                nTS = float3(0, 0, 1);
                mask = float4(0, 1, 0, 0.35);
            }
            else if (!promenade && !sidewalk && !inSideStreet)
            {
                mask.g *= 0.45 + 0.55 * smoothstep(0.0, 0.35, kerbDistance);
                albedo *= 0.6 + 0.4 * smoothstep(0.0, 0.5, kerbDistance);
            }

            // Suciedad a gran escala: rompe la repetición de las texturas.
            albedo *= 0.82 + 0.36 * broad;

            // Charcos: se agrandan con la humedad, primero donde más hondo.
            float puddleNoise = CityFbm(p * 0.11 + 70.0) + 0.12 * fine;
            float puddle = smoothstep(0.80 - 0.22 * _CityWet, 0.84 - 0.22 * _CityWet, puddleNoise) * step(0.02, _CityWet);
            float damp = max(_CityWet * 0.65, puddle);
            albedo *= lerp(1, 0.48, damp);
            float smoothness = lerp(mask.a, 0.62, _CityWet * 0.65);
            smoothness = lerp(smoothness, 0.95, puddle);
            nTS.xy *= 1 - 0.95 * puddle;

            float3 N = normalize(input.normalWS);
            float3 T = normalize(float3(1, 0, 0) - N * N.x);
            float3 B = kerbFace ? float3(0, 1, 0) : normalize(float3(0, 0, 1) - N * N.z);
            float3 normalWS = CityApplyNormal(nTS, T, B, N);

            SurfaceData surface = (SurfaceData)0;
            surface.albedo = albedo;
            surface.smoothness = smoothness;
            surface.occlusion = mask.g;
            surface.alpha = 1;
            surface.normalTS = float3(0, 0, 1);

            // El cielo en los charcos (el reflejo por defecto es el del día y no cambia).
            float3 V = GetWorldSpaceNormalizeViewDir(input.positionWS);
            float fresnel = 0.03 + 0.97 * pow(1 - saturate(dot(V, normalWS)), 5);
            float3 R = reflect(-V, normalWS);
            // Las fachadas tapan el cielo bajo: dónde cortaría el rayo la línea de edificios.
            float side = p.y - _StreetAxis.x;
            float facade = (sign(R.z) * 51.0 - side) / (abs(R.z) < 0.02 ? 0.02 * sign(R.z + 1e-5) : R.z);
            float height = R.y * facade;
            float along = p.x + R.x * facade;
            float roof = 27.0 + 8.0 * CityHash(float2(floor(along / 23.0), sign(R.z)));
            float3 sky = CitySkyReflection(R);
            float2 window = float2(frac(along / 3.4), frac(height / 3.55));
            float litWindow = step(abs(window.x - 0.5), 0.2) * step(abs(window.y - 0.5), 0.32)
                * step(CityHash(floor(float2(along / 3.4, height / 3.55)) + 5.0), _CityAlive * 0.7) * saturate(_CityNight * 1.5 - 0.5);
            float3 houses = _CitySkyHorizon.rgb * 0.16 + float3(1.0, 0.55, 0.22) * litWindow * 0.9;
            sky = lerp(houses, sky, smoothstep(roof - 1.0, roof + 1.0, height));
            surface.emission = sky * fresnel * max(puddle, 0.16 * _CityWet);

            // Lo que se derrama de los escaparates encendidos sobre la acera.
            float shop = p.x / 8.5 + 40.0;
            float2 shopCell = float2(floor(shop), side > 0 ? 1 : 2);
            float shopOn = step(CityHash(shopCell), _CityAlive * 1.3) * step(8.5, sideStreet);
            float spill = smoothstep(37.0, 50.0, across) * smoothstep(0.0, 0.3, frac(shop)) * smoothstep(1.0, 0.7, frac(shop));
            float3 shopColor = lerp(float3(1.0, 0.50, 0.18), float3(1.0, 0.74, 0.42), CityHash(shopCell + 9.0));
            surface.emission += albedo * shopColor * spill * shopOn * _CityNight * 1.1;
            return CityShade(input, normalWS, surface);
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
