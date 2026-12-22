// Base común de los shaders de la calle: estructuras, ruido e iluminación estilizada (Forward+).
// El estilo (luz en dos tonos con paso suave, sombras teñidas de tinta) se explica en Docs/GuiaDeEstilo.md.
// Orden en cada shader: CityCore.hlsl, funciones propias (y CITY_VERTEX / CITY_CLIP si hacen falta), CityPasses.hlsl.
#ifndef GRANVIA_CITY_CORE_INCLUDED
#define GRANVIA_CITY_CORE_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

// Estado de la ciudad (lo pone CityState desde C#).
float _CityNight;       // 0 = de día, 1 = luces encendidas.
float _CityAlive;       // 1 = todos vivos, 0 = no queda nadie.
float _CityWet;         // 0 = seco, 1 = mojado.
float _CityClock;       // 0 = las doce del mediodía, 1 = medianoche.
float4 _CitySkyTop;     // Cielo que se refleja en los cristales y en los charcos.
float4 _CitySkyHorizon;

// Estilo (lo pone CityAtmosphere). Sin poner (en el editor, fuera de Play) valen los de día.
float4 _CityShadowTint;   // rgb: tinte de la parte en sombra; a = 1 si está puesto.
float _CityRampSoftness;  // Ancho del paso de luz a sombra: 0,04 = duro, 0,3 = muy suave.
float _CityInk;           // 0 = ciudad viva, 1 = toda tinta: refuerza el borde de tinta de los objetos.

#define CITY_DEFAULT_SHADOW_TINT float3(0.71, 0.64, 0.93) // #DBD1F7 en lineal: el de día.
#define CITY_INK_COLOR float3(0.0080, 0.0056, 0.0060) // #171112 en lineal.

struct CityAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float2 uv : TEXCOORD0;
    float4 uv1 : TEXCOORD1;
    float4 color : COLOR;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct CityVaryings
{
    float4 positionCS : SV_POSITION;
    float3 positionWS : TEXCOORD0;
    float3 normalWS : TEXCOORD1;
    float2 uv : TEXCOORD2;
    float4 uv1 : TEXCOORD3;
    float4 color : TEXCOORD4;
    float fogFactor : TEXCOORD5;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

// Con enteros: con decimales, la misma celda vista desde dos vecinas daba valores distintos y salían cortes.
float CityHash(float2 p)
{
    uint2 q = uint2(int2(floor(p * 64.0 + 0.5)));
    q *= uint2(1597334677u, 3812015801u);
    uint n = (q.x ^ q.y) * 1597334677u;
    n ^= n >> 15;
    return float(n) * (1.0 / 4294967295.0);
}

float CityNoise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(CityHash(i), CityHash(i + float2(1, 0)), f.x),
                lerp(CityHash(i + float2(0, 1)), CityHash(i + float2(1, 1)), f.x), f.y);
}

float CityFbm(float2 p)
{
    return 0.5 * CityNoise(p) + 0.3 * CityNoise(p * 2.07 + 11.3) + 0.2 * CityNoise(p * 4.13 + 37.1);
}

float3 CityUnpackNormal(float4 packed, float strength)
{
    float3 n = UnpackNormal(packed);
    n.xy *= strength;
    return normalize(n);
}

// Normal de textura sobre una cara cuya U sigue T y cuya V sigue B.
float3 CityApplyNormal(float3 normalTS, float3 T, float3 B, float3 N)
{
    return normalize(T * normalTS.x + B * normalTS.y + N * normalTS.z);
}

// El cielo visto en un cristal: horizonte abajo, cénit arriba.
float3 CitySkyReflection(float3 direction)
{
    return lerp(_CitySkyHorizon.rgb, _CitySkyTop.rgb, pow(saturate(direction.y), 0.55));
}

// Paso de luz a sombra: suave pero claro, no el degradado continuo de Lambert.
float CityRamp(float x, float softness)
{
    return smoothstep(-softness, softness, x);
}

// Tono de cada cara según hacia dónde mira (norma de la casa: arriba y al sol, un pelo más clara). Es lo que separa
// los planos de un modelo de pocas caras cuando está entero en sombra. Igual en edificios y mobiliario.
float CityFaceTone(float3 normalWS)
{
    return lerp(0.88, 1.06, saturate(dot(normalWS, float3(-0.36, 0.80, 0.48)) * 0.5 + 0.5));
}

// Sombreado de la ciudad. inkRim: cuánto se oscurece el borde de la silueta hacia la tinta (0 = nada). Se usa
// en objetos sueltos; en el suelo y las fachadas no, que de lejos se verían negros. sunSoftness: cuántas veces más
// suave es el paso de sol a sombra (la gente usa 3: así cada faceta tiene su luz).
float4 CityShadeStyled(CityVaryings input, float3 normalWS, SurfaceData surface, float inkRim, float sunSoftness)
{
    InputData inputData = (InputData)0;
    inputData.positionWS = input.positionWS;
    inputData.positionCS = input.positionCS;
    inputData.normalWS = normalWS;
    inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
    inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
    inputData.fogCoord = InitializeInputDataFog(float4(input.positionWS, 1.0), input.fogFactor);
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
    // Ambiente algo aplanado hacia arriba: las caras de un mismo objeto no se ensucian entre sí.
    inputData.bakedGI = lerp(SampleSH(normalWS), SampleSH(float3(0, 1, 0)), 0.3);
    inputData.shadowMask = half4(1, 1, 1, 1);

    float3 tint = _CityShadowTint.a > 0 ? _CityShadowTint.rgb : CITY_DEFAULT_SHADOW_TINT;
    float softness = _CityRampSoftness > 0 ? _CityRampSoftness : 0.12;

    BRDFData brdf;
    InitializeBRDFData(surface, brdf);
    AmbientOcclusionFactor ao = CreateAmbientOcclusionFactor(inputData, surface);
    Light sun = GetMainLight(inputData, inputData.shadowMask, ao);
    float3 V = inputData.viewDirectionWS;

    // Sol en dos tonos; la sombra arrojada también se escalona para que no quede borrosa.
    float shadow = smoothstep(0.3, 0.7, sun.shadowAttenuation) * sun.distanceAttenuation;
    float lit = CityRamp(dot(normalWS, sun.direction) - 0.04, softness * sunSoftness) * shadow;
    // Una franja cálida en el terminador, como la luz de tarde.
    float band = saturate(4.0 * lit * (1.0 - lit));
    float3 color = brdf.diffuse * sun.color * lit * lerp(1.0, float3(1.10, 0.97, 0.86), band);

    // Brillo recortado: una mancha limpia, no un degradado.
    float spec = min(DirectBRDFSpecular(brdf, normalWS, sun.direction, V), 8.0);
    color += brdf.specular * sun.color * lit * spec * smoothstep(0.4, 1.0, spec);

    // Ambiente y reflejos; en la parte en sombra, teñidos de tinta.
    float3 gi = GlobalIllumination(brdf, inputData.bakedGI, ao.indirectAmbientOcclusion, inputData.positionWS, normalWS, V);
    color += gi * lerp(tint, 1.0, lit);

#if defined(_ADDITIONAL_LIGHTS)
    // Farolas y escaparates: charcos de luz con el paso el doble de suave que el del sol.
    uint lightCount = GetAdditionalLightsCount();
    #if USE_CLUSTER_LIGHT_LOOP
    [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
    {
        CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
        Light light = GetAdditionalLight(lightIndex, inputData, inputData.shadowMask, ao);
        color += brdf.diffuse * light.color * CityRamp(dot(normalWS, light.direction), softness * 2.0) * light.distanceAttenuation * light.shadowAttenuation;
    }
    #endif
    LIGHT_LOOP_BEGIN(lightCount)
        Light light = GetAdditionalLight(lightIndex, inputData, inputData.shadowMask, ao);
        color += brdf.diffuse * light.color * CityRamp(dot(normalWS, light.direction), softness * 2.0) * light.distanceAttenuation * light.shadowAttenuation;
    LIGHT_LOOP_END
#endif

    color += surface.emission;

    // Borde de tinta: más marcado cuanto más apagada está la ciudad.
    float rim = pow(1.0 - saturate(dot(normalWS, V)), 3.0) * inkRim * (0.45 + 0.55 * _CityInk);
    color = lerp(color, CITY_INK_COLOR, saturate(rim));

    color = MixFog(color, inputData.fogCoord);
    return float4(color, 1);
}

float4 CityShadeStyled(CityVaryings input, float3 normalWS, SurfaceData surface, float inkRim)
{
    return CityShadeStyled(input, normalWS, surface, inkRim, 1);
}

float4 CityShade(CityVaryings input, float3 normalWS, SurfaceData surface)
{
    return CityShadeStyled(input, normalWS, surface, 0);
}

#endif
