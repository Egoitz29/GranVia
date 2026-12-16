// Base común de los shaders de la calle: estructuras, ruido e iluminación PBR de URP (Forward+).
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

float4 CityShade(CityVaryings input, float3 normalWS, SurfaceData surface)
{
    InputData data = (InputData)0;
    data.positionWS = input.positionWS;
    data.positionCS = input.positionCS;
    data.normalWS = normalWS;
    data.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
    data.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
    data.fogCoord = InitializeInputDataFog(float4(input.positionWS, 1.0), input.fogFactor);
    data.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
    data.bakedGI = SampleSH(normalWS);
    data.shadowMask = half4(1, 1, 1, 1);
    float4 color = UniversalFragmentPBR(data, surface);
    color.rgb = MixFog(color.rgb, data.fogCoord);
    color.a = 1;
    return color;
}

#endif
