#ifndef GRANVIA_BLOOD_LIGHT
#define GRANVIA_BLOOD_LIGHT

// Luz de la sangre (charcos y gotas): dos tonos, como la calle. La sombra se tiñe con _CityShadowTint. Sin brillos.
float4 _CityShadowTint; // rgb: tinte de la sombra; a = 1 si está puesto.

half3 BloodLight(half3 albedo, float3 positionWS, float3 normalWS, float4 positionCS)
{
    Light mainLight = GetMainLight(TransformWorldToShadowCoord(positionWS));
    float shadow = smoothstep(0.3, 0.7, mainLight.shadowAttenuation);
    float lit = smoothstep(-0.12, 0.12, dot(normalWS, mainLight.direction) - 0.04) * shadow;
    float3 tint = _CityShadowTint.a > 0 ? _CityShadowTint.rgb : float3(0.71, 0.64, 0.93);
    half3 ambient = SampleSH(normalWS);
    half3 light = mainLight.color * lit * 0.7 + ambient * 1.35 * lerp(tint, 1.0, lit);

    // Farolas y fogonazos.
#if defined(_ADDITIONAL_LIGHTS)
    InputData inputData = (InputData)0;
    inputData.positionWS = positionWS;
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(positionCS);
    uint lightCount = GetAdditionalLightsCount();
    LIGHT_LOOP_BEGIN(lightCount)
        Light lamp = GetAdditionalLight(lightIndex, positionWS);
        light += lamp.color * lamp.distanceAttenuation * smoothstep(-0.2, 0.2, dot(normalWS, lamp.direction));
    LIGHT_LOOP_END
#endif

    return albedo * light;
}

float BloodHash(float n)
{
    return frac(sin(n) * 43758.5453);
}

#endif
