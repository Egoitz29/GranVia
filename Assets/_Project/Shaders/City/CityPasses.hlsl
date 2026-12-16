// Vértices y pases auxiliares (sombras, profundidad y normales para el SSAO) de los shaders de la calle.
#ifndef GRANVIA_CITY_PASSES_INCLUDED
#define GRANVIA_CITY_PASSES_INCLUDED

CityVaryings CityVertex(CityAttributes input)
{
    CityVaryings output = (CityVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
    output.normalWS = TransformObjectToWorldNormal(input.normalOS);
    output.uv = input.uv;
    output.uv1 = input.uv1;
    output.color = input.color;
#ifdef CITY_VERTEX
    CITY_VERTEX(output);
#endif
    output.positionCS = TransformWorldToHClip(output.positionWS);
    output.fogFactor = ComputeFogFactor(output.positionCS.z);
    return output;
}

float3 _LightDirection;

CityVaryings CityShadowVertex(CityAttributes input)
{
    CityVaryings output = CityVertex(input);
    float4 positionCS = TransformWorldToHClip(ApplyShadowBias(output.positionWS, output.normalWS, _LightDirection));
    output.positionCS = ApplyShadowClamping(positionCS);
    return output;
}

half4 CityDepthFragment(CityVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
#ifdef CITY_CLIP
    CITY_CLIP(input);
#endif
    return input.positionCS.z;
}

half4 CityDepthNormalsFragment(CityVaryings input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
#ifdef CITY_CLIP
    CITY_CLIP(input);
#endif
    return half4(normalize(input.normalWS), 0);
}

#endif
