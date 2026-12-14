// Entrada del material de peatones animados por Vertex Animation Textures (VAT).
//
// Sustituye a SimpleLitInput.hlsl (usa su misma guarda de inclusión) para añadir las
// propiedades VAT al CBUFFER UnityPerMaterial, requisito del SRP Batcher y de Entities
// Graphics, y la fase de animación por instancia (_AnimPhase) que escribe el ECS.
// Así se reutilizan tal cual los pases de iluminación, sombras y profundidad de Simple Lit.

#ifndef UNIVERSAL_SIMPLE_LIT_INPUT_INCLUDED
#define UNIVERSAL_SIMPLE_LIT_INPUT_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/DebugMipmapStreamingMacros.hlsl"
#include "Packages/com.unity.render-pipelines.universal/Shaders/Utils/SurfaceType.hlsl"

CBUFFER_START(UnityPerMaterial)
    float4 _BaseMap_ST;
    float4 _BaseMap_TexelSize;
    half4 _BaseColor;
    half4 _SpecColor;
    half4 _EmissionColor;
    half _Cutoff;
    float _VatFrameCount;
    float _VatTextureWidth;
    float _VatRowsPerFrame;
    float _VatDeathClipCount;
    float4 _VatDeathStartFrames;
    float4 _VatDeathFrameCounts;
    float _AnimPhase;
    float _Fade;
    UNITY_TEXTURE_STREAMING_DEBUG_VARS;
CBUFFER_END

#ifdef UNITY_DOTS_INSTANCING_ENABLED
UNITY_DOTS_INSTANCING_START(MaterialPropertyMetadata)
    UNITY_DOTS_INSTANCED_PROP(float4, _BaseColor)
    UNITY_DOTS_INSTANCED_PROP(float4, _SpecColor)
    UNITY_DOTS_INSTANCED_PROP(float4, _EmissionColor)
    UNITY_DOTS_INSTANCED_PROP(float , _Cutoff)
    UNITY_DOTS_INSTANCED_PROP(float , _AnimPhase)
    UNITY_DOTS_INSTANCED_PROP(float , _Fade)
UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)

static float4 unity_DOTS_Sampled_BaseColor;
static float4 unity_DOTS_Sampled_SpecColor;
static float4 unity_DOTS_Sampled_EmissionColor;
static float  unity_DOTS_Sampled_Cutoff;
static float  unity_DOTS_Sampled_AnimPhase;
static float  unity_DOTS_Sampled_Fade;

void SetupDOTSCrowdVatMaterialPropertyCaches()
{
    unity_DOTS_Sampled_BaseColor     = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _BaseColor);
    unity_DOTS_Sampled_SpecColor     = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _SpecColor);
    unity_DOTS_Sampled_EmissionColor = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _EmissionColor);
    unity_DOTS_Sampled_Cutoff        = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _Cutoff);
    unity_DOTS_Sampled_AnimPhase     = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _AnimPhase);
    unity_DOTS_Sampled_Fade          = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _Fade);
}

#undef UNITY_SETUP_DOTS_MATERIAL_PROPERTY_CACHES
#define UNITY_SETUP_DOTS_MATERIAL_PROPERTY_CACHES() SetupDOTSCrowdVatMaterialPropertyCaches()

#define _BaseColor          unity_DOTS_Sampled_BaseColor
#define _SpecColor          unity_DOTS_Sampled_SpecColor
#define _EmissionColor      unity_DOTS_Sampled_EmissionColor
#define _Cutoff             unity_DOTS_Sampled_Cutoff
#define _AnimPhase          unity_DOTS_Sampled_AnimPhase
#define _Fade               unity_DOTS_Sampled_Fade
#endif

TEXTURE2D(_SpecGlossMap);       SAMPLER(sampler_SpecGlossMap);
TEXTURE2D(_VatPositionTex);
TEXTURE2D(_VatNormalTex);

half4 SampleSpecularSmoothness(float2 uv, half alpha, half4 specColor, TEXTURE2D_PARAM(specMap, sampler_specMap))
{
    half4 specularSmoothness = half4(0, 0, 0, 1);
#ifdef _SPECGLOSSMAP
    specularSmoothness = SAMPLE_TEXTURE2D(specMap, sampler_specMap, uv) * specColor;
#elif defined(_SPECULAR_COLOR)
    specularSmoothness = specColor;
#endif

#ifdef _GLOSSINESS_FROM_BASE_ALPHA
    specularSmoothness.a = alpha;
#endif

    return specularSmoothness;
}

inline void InitializeSimpleLitSurfaceData(float2 uv, out SurfaceData outSurfaceData)
{
    outSurfaceData = (SurfaceData)0;

    // La UV0 guarda el índice de vértice VAT, no coordenadas de textura: material sin textura.
    outSurfaceData.alpha = _BaseColor.a;
    outSurfaceData.albedo = _BaseColor.rgb;

    half4 specularSmoothness = SampleSpecularSmoothness(uv, outSurfaceData.alpha, _SpecColor, TEXTURE2D_ARGS(_SpecGlossMap, sampler_SpecGlossMap));
    outSurfaceData.metallic = 0.0;
    outSurfaceData.specular = specularSmoothness.rgb;
    outSurfaceData.smoothness = specularSmoothness.a;
    outSurfaceData.normalTS = half3(0.0, 0.0, 1.0);
    outSurfaceData.occlusion = 1.0;
    outSurfaceData.emission = _EmissionColor.rgb;
}

// ---------------------------------------------------------------------------- VAT

// Posición en la textura VAT de un vértice en un fotograma. Cada fotograma ocupa
// _VatRowsPerFrame filas de _VatTextureWidth texels.
int2 VatTexel(uint vertexIndex, uint frame)
{
    uint width = (uint)_VatTextureWidth;
    return int2(vertexIndex % width, frame * (uint)_VatRowsPerFrame + vertexIndex / width);
}

// Reemplaza la posición y la normal de reposo por las del fotograma actual,
// interpolando entre los dos fotogramas más cercanos. _AnimPhase va de 0 a 1 por ciclo.
void ApplyVertexAnimation(float2 vatCoordinates, inout float3 positionOS, inout float3 normalOS)
{
    uint vertexIndex = (uint)(vatCoordinates.x + 0.5);
    uint frame0;
    uint frame1;
    float blend;
    if (_AnimPhase >= 1.0 && _VatDeathClipCount >= 1.0)
    {
        // Muerte: _AnimPhase = 1 + 2 * clip + progreso (0..1). Se reproduce una sola vez y
        // se queda en el último fotograma (tumbado).
        float deathValue = _AnimPhase - 1.0;
        uint deathClipIndex = (uint)min(floor(deathValue * 0.5), _VatDeathClipCount - 1.0);
        float progress = saturate(deathValue - 2.0 * deathClipIndex);
        float4 selector = float4(deathClipIndex == 0, deathClipIndex == 1, deathClipIndex == 2, deathClipIndex == 3);
        float deathStart = dot(_VatDeathStartFrames, selector);
        float deathLast = max(dot(_VatDeathFrameCounts, selector) - 1.0, 1.0);
        float deathPosition = progress * deathLast;
        uint deathFrame = (uint)min(floor(deathPosition), deathLast - 1.0);
        frame0 = (uint)deathStart + deathFrame;
        frame1 = frame0 + 1;
        blend = saturate(deathPosition - deathFrame);
    }
    else
    {
        // Andar: ciclo en bucle.
        uint frameCount = (uint)max(_VatFrameCount, 1.0);
        float framePosition = frac(_AnimPhase) * frameCount;
        frame0 = (uint)framePosition % frameCount;
        frame1 = (frame0 + 1) % frameCount;
        blend = frac(framePosition);
    }

    float3 position0 = LOAD_TEXTURE2D_LOD(_VatPositionTex, VatTexel(vertexIndex, frame0), 0).xyz;
    float3 position1 = LOAD_TEXTURE2D_LOD(_VatPositionTex, VatTexel(vertexIndex, frame1), 0).xyz;
    float3 normal0 = LOAD_TEXTURE2D_LOD(_VatNormalTex, VatTexel(vertexIndex, frame0), 0).xyz;
    float3 normal1 = LOAD_TEXTURE2D_LOD(_VatNormalTex, VatTexel(vertexIndex, frame1), 0).xyz;

    positionOS = lerp(position0, position1, blend);

    // Normalización segura: una normal nula daría NaN, y el bloom y el SSAO lo extenderían por la imagen.
    float3 normal = lerp(normal0, normal1, blend);
    float lengthSquared = dot(normal, normal);
    normalOS = lengthSquared > 1e-8 ? normal * rsqrt(lengthSquared) : float3(0.0, 1.0, 0.0);
}

// Fundido de aparición/desaparición por tramado (dither): sigue siendo geometría opaca,
// sin ordenación ni mezcla, y funciona igual en sombras y profundidad. _Fade = 1 es totalmente visible.
void ApplyCrowdFade(float4 positionCS)
{
    if (_Fade >= 1.0)
    {
        return;
    }

    static const float bayer[16] =
    {
         0.0,  8.0,  2.0, 10.0,
        12.0,  4.0, 14.0,  6.0,
         3.0, 11.0,  1.0,  9.0,
        15.0,  7.0, 13.0,  5.0
    };
    uint2 pixel = (uint2)positionCS.xy & 3u;
    float threshold = (bayer[pixel.y * 4u + pixel.x] + 0.5) / 16.0;
    clip(_Fade - threshold);
}

void ApplyVertexAnimationPosition(float2 vatCoordinates, inout float3 positionOS)
{
    float3 unusedNormal = float3(0.0, 1.0, 0.0);
    ApplyVertexAnimation(vatCoordinates, positionOS, unusedNormal);
}

#endif
