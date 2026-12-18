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
    float _VatGestureStart;
    float _VatGestureFrames;
    float _AnimPhase;
    float _Fade;
    float _Look;
    float _LookRows;
    float4 _Grey;
    float4 _Cut;
    half _InkInside;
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
    UNITY_DOTS_INSTANCED_PROP(float , _Look)
    UNITY_DOTS_INSTANCED_PROP(float4, _Grey)
    UNITY_DOTS_INSTANCED_PROP(float4, _Cut)
UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)

static float4 unity_DOTS_Sampled_BaseColor;
static float4 unity_DOTS_Sampled_SpecColor;
static float4 unity_DOTS_Sampled_EmissionColor;
static float  unity_DOTS_Sampled_Cutoff;
static float  unity_DOTS_Sampled_AnimPhase;
static float  unity_DOTS_Sampled_Fade;
static float  unity_DOTS_Sampled_Look;
static float4 unity_DOTS_Sampled_Grey;
static float4 unity_DOTS_Sampled_Cut;

void SetupDOTSCrowdVatMaterialPropertyCaches()
{
    unity_DOTS_Sampled_BaseColor     = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _BaseColor);
    unity_DOTS_Sampled_SpecColor     = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _SpecColor);
    unity_DOTS_Sampled_EmissionColor = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _EmissionColor);
    unity_DOTS_Sampled_Cutoff        = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _Cutoff);
    unity_DOTS_Sampled_AnimPhase     = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _AnimPhase);
    unity_DOTS_Sampled_Fade          = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _Fade);
    unity_DOTS_Sampled_Look          = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float , _Look);
    unity_DOTS_Sampled_Grey          = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _Grey);
    unity_DOTS_Sampled_Cut           = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _Cut);
}

#undef UNITY_SETUP_DOTS_MATERIAL_PROPERTY_CACHES
#define UNITY_SETUP_DOTS_MATERIAL_PROPERTY_CACHES() SetupDOTSCrowdVatMaterialPropertyCaches()

#define _BaseColor          unity_DOTS_Sampled_BaseColor
#define _SpecColor          unity_DOTS_Sampled_SpecColor
#define _EmissionColor      unity_DOTS_Sampled_EmissionColor
#define _Cutoff             unity_DOTS_Sampled_Cutoff
#define _AnimPhase          unity_DOTS_Sampled_AnimPhase
#define _Fade               unity_DOTS_Sampled_Fade
#define _Look               unity_DOTS_Sampled_Look
#define _Grey               unity_DOTS_Sampled_Grey
#define _Cut                unity_DOTS_Sampled_Cut
#endif

TEXTURE2D(_SpecGlossMap);       SAMPLER(sampler_SpecGlossMap);
TEXTURE2D(_DetailMap);          SAMPLER(sampler_DetailMap);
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

// ---------------------------------------------------------------------------- Color

// ---------------------------------------------------------------------------- Toque de la Muerte

// Al tocar con el dedo se abre una mancha de tinta desde ese punto (AgentGrey), en el estilo del charco de la
// Sombra: cuerpo de tinta, borde ondulado y limpio, filo violeta que brilla. Por detrás la tinta se seca al
// gris de los muertos (con otro borde limpio), así que cuando cubre a alguien ya es el muerto de siempre.
// _Grey: xyz = punto en el mundo, w = radio (m); 0 = sin toque.
float4 _CrowdDeathTint; // El color de los muertos (lo pone CrowdRagdollSystem).
static half CrowdGreyAmount = 0; // Lo que este píxel ya es gris seco (lo fija CrowdGreyTouch).
static half CrowdInkAmount = 0;  // Lo que este píxel es tinta fresca o filo (lo fija CrowdGreyTouch).
static const half3 CrowdInkColor = half3(0.0080, 0.0056, 0.0060);  // InkFx.Ink (#171112) en lineal.
static const half3 CrowdGreyAuraColor = half3(0.42, 0.25, 1.0) * 1.6; // InkFx.ShadowViolet (#AD8AFF) en lineal, brillando.

// Ruido de manchas: suma de senos girados, con picos (puntas de salpicadura) al elevarlo.
float CrowdInkBlotch(float3 p)
{
    float n = sin(p.x * 1.0 + p.y * 1.7) * sin(p.z * 1.3 - p.y * 0.9);
    n += 0.55 * sin(p.y * 2.3 + p.x * 1.1 - p.z * 0.7) * sin(p.x * 1.9 + p.z * 2.2);
    n += 0.30 * sin(p.z * 4.1 + p.y * 3.3) * sin(p.x * 3.7 - p.y * 2.9);
    return n; // ~ -1,8 .. 1,8
}

// Paso limpio con antialias de un píxel (como Crisp de Arsenal/WeaponFx).
half CrowdCrisp(float value, float width)
{
    return saturate(value / max(width, 1e-4) + 0.5);
}

// Tajo de la guadaña (_Cut: xyz = normal del plano del barrido en el mundo, w = 1). La tinta no sale de un punto sino
// de la raya donde el plano cruza el cuerpo, que pasa por _Grey.xyz: primero se ve un corte recto y limpio, con un
// destello de hueso al rojo en el centro y el filo violeta a los lados; luego la tinta se abre hacia arriba y hacia
// abajo y se seca al gris igual que la del dedo.
static half3 CrowdCutGlint = 0; // Destello del corte recién hecho (lo fija CrowdGreyTouch; se suma tal cual).
static const half3 CrowdCutGlintColor = half3(0.85, 0.69, 0.40) * 3.0; // InkFx.BoneWarm (#EDD9A8) en lineal, al rojo.

// Fija CrowdGreyAmount, CrowdInkAmount y CrowdCutGlint, y devuelve cuánto brilla aquí el filo (0..1).
half CrowdGreyTouch(float3 positionWS)
{
    CrowdGreyAmount = 0;
    CrowdInkAmount = 0;
    CrowdCutGlint = 0;
    if (_Grey.w <= 0)
    {
        return 0;
    }

    float radius = _Grey.w;
    bool cut = _Cut.w > 0.5;
    float distanceToTouch = cut ? abs(dot(positionWS - _Grey.xyz, _Cut.xyz)) : distance(positionWS, _Grey.xyz);
    // El borde ondula como el de un charco, más cuanto más se ha abierto (al salir del dedo es una gota). El tajo
    // empieza recto como una regla y se va deshilachando al abrirse.
    float blotch = CrowdInkBlotch(positionWS * 7.0);
    float spikes = pow(saturate(CrowdInkBlotch(positionWS * 15.0 + 3.1) * 0.6), 3.0);
    float wave = (blotch * 0.045 + spikes * 0.12) * (cut ? saturate(radius * 1.6) * 0.8 : saturate(radius * 2.5));
    float front = distanceToTouch + wave - radius; // < 0 dentro de la mancha.

    if (cut)
    {
        // El destello: una línea fina (1,5 cm) justo donde pasó la hoja, que se apaga mientras la tinta se abre.
        float glintFade = saturate(1.0 - radius / 0.4);
        float core = distanceToTouch - 0.0075;
        half glint = 1.0 - CrowdCrisp(core, max(fwidth(core) * 0.8, 0.0015));
        CrowdCutGlint = CrowdCutGlintColor * glint * glintFade * glintFade;
    }

    float pixel = max(fwidth(front) * 0.8, 0.002);
    half inside = 1.0 - CrowdCrisp(front, pixel);

    // El filo: una línea limpia en el borde, más gruesa al principio. Al cubrirlo todo se come hasta desaparecer.
    float fadeOut = saturate((1.9 - radius) * 3.0); // AgentGrey.MaxRadius = 1,9 m.
    float rimWidth = lerp(0.055, 0.03, saturate(radius / 1.2)) * fadeOut;
    half rim = inside * CrowdCrisp(front + rimWidth, pixel);

    // La tinta fresca va por detrás del filo y se seca al gris desde el punto del toque, con su propio borde ondulado.
    float dryBlotch = CrowdInkBlotch(positionWS * 5.0 + 7.7) * 0.06;
    float inkBand = 0.32 + 0.12 * saturate(radius);
    float dry = distanceToTouch + dryBlotch - (radius - inkBand);
    half wet = CrowdCrisp(dry, max(fwidth(dry) * 0.8, 0.002));

    CrowdGreyAmount = inside;
    CrowdInkAmount = inside * max(wet, rim);
    return rim;
}

// ---------------------------------------------------------------------------- Color

// Color del atlas del peatón. _BaseColor (AgentTint) es blanco en los vivos; al marcar o morir se
// vuelve gris: la ropa pierde el color y se apaga.
half3 CrowdAlbedo(float2 uv)
{
    half3 deathTint = _CrowdDeathTint.a > 0 ? _CrowdDeathTint.rgb : half3(0.27, 0.27, 0.31);
    half3 tint = lerp(_BaseColor.rgb, deathTint, CrowdGreyAmount);
    half3 color = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).rgb;
    half alive = saturate(dot(tint, half3(0.2126, 0.7152, 0.0722)));
    half grey = dot(color, half3(0.2126, 0.7152, 0.0722));
    color = lerp(grey.xxx, color, saturate(alive * 1.6 - 0.6));
    return lerp(color * tint, CrowdInkColor, CrowdInkAmount);
}

float _CityNight; // 0 = de día, 1 = de noche (lo pone CityAtmosphere).

// Contraluz de luna en el contorno de los vivos: de noche la multitud se sigue leyendo, y quien no lo
// tiene ya está muerto o marcado.
half3 CrowdMoonRim(float3 positionWS, half3 normalWS)
{
    float3 toCamera = _WorldSpaceCameraPos - positionWS;
    float distance = length(toCamera);
    half rim = pow(1.0 - saturate(dot(normalWS, toCamera / max(distance, 1e-3))), 3.0);
    half alive = saturate(dot(_BaseColor.rgb, half3(0.2126, 0.7152, 0.0722)) * 1.6 - 0.6);
    half above = saturate(normalWS.y * 0.5 + 0.6); // Viene del cielo.
    return half3(0.11, 0.17, 0.31) * rim * above * alive * _CityNight * saturate(1.0 - distance / 140.0);
}

inline void InitializeSimpleLitSurfaceData(float2 uv, out SurfaceData outSurfaceData)
{
    outSurfaceData = (SurfaceData)0;

    // La UV0 de la malla guarda el índice de vértice VAT; la del atlas va en la UV1 y el vértice del
    // pase de color la pone en su sitio (ver CrowdVatForwardVertex).
    outSurfaceData.alpha = _BaseColor.a;
    outSurfaceData.albedo = CrowdAlbedo(uv);

#ifdef _CROWD_DETAIL
    // Brillo propio de cada material (B = pulido, A = fuerza), normalizado: el cuero concentra el reflejo y la tela lo reparte.
    half2 gloss = SAMPLE_TEXTURE2D(_DetailMap, sampler_DetailMap, uv).ba;
    half alive = saturate(dot(_BaseColor.rgb, half3(0.2126, 0.7152, 0.0722)) * 1.6 - 0.3);
    half4 specularSmoothness = half4((gloss.y * (0.25 + gloss.x * gloss.x * 2.2) * alive).xxx, gloss.x * 0.85);
#else
    half4 specularSmoothness = SampleSpecularSmoothness(uv, outSurfaceData.alpha, _SpecColor, TEXTURE2D_ARGS(_SpecGlossMap, sampler_SpecGlossMap));
#endif
    outSurfaceData.metallic = 0.0;
    outSurfaceData.specular = specularSmoothness.rgb;
    outSurfaceData.smoothness = specularSmoothness.a;
    outSurfaceData.normalTS = half3(0.0, 0.0, 1.0);
    outSurfaceData.occlusion = 1.0;
    outSurfaceData.emission = _EmissionColor.rgb;
}

#ifdef _CROWD_DETAIL
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

// Relieve de cerca: pliegues, costuras, trama y poros. La malla VAT no tiene tangentes; el marco se saca de
// las derivadas en pantalla de la posición y de la UV del atlas. Se apaga antes de cambiar de nivel de detalle.
half3 CrowdDetailNormal(float2 uv, float3 positionWS, half3 normalWS)
{
    float3 normal = normalize((float3)normalWS);
    float2 packed = SAMPLE_TEXTURE2D(_DetailMap, sampler_DetailMap, uv).rg * 2.0 - 1.0;
    float3 dpx = ddx(positionWS);
    float3 dpy = ddy(positionWS);
    float2 duvx = ddx(uv);
    float2 duvy = ddy(uv);
    float3 dpyPerp = cross(dpy, normal);
    float3 dpxPerp = cross(normal, dpx);
    float3 tangent = dpyPerp * duvx.x + dpxPerp * duvy.x;
    float3 bitangent = dpyPerp * duvx.y + dpxPerp * duvy.y;
    float lengthSquared = max(dot(tangent, tangent), dot(bitangent, bitangent));
    if (lengthSquared < 1e-20)
    {
        return (half3)normal;
    }

    // El signo depende de la orientación de la pantalla (y hacia abajo en DX): que la tangente siga a la U.
    float facing = dot(cross(dpx, dpy), normal) < 0.0 ? -1.0 : 1.0;
    float strength = facing * rsqrt(lengthSquared) * (1.0 - smoothstep(9.0, 15.0, distance(positionWS, _WorldSpaceCameraPos)));
    float up = sqrt(saturate(1.0 - dot(packed, packed)));
    return (half3)normalize((tangent * packed.x + bitangent * packed.y) * strength + normal * up);
}

// Reflejo del cielo en los bordes: zapatos, ojos y, muy poco, la tela.
half3 CrowdSkyRim(float2 uv, float3 positionWS, half3 normalWS)
{
    half2 gloss = SAMPLE_TEXTURE2D(_DetailMap, sampler_DetailMap, uv).ba;
    half3 view = (half3)normalize(_WorldSpaceCameraPos - positionWS);
    half rim = pow(1.0 - saturate(dot(normalWS, view)), 4.0);
    half alive = saturate(dot(_BaseColor.rgb, half3(0.2126, 0.7152, 0.0722)) * 1.6 - 0.3);
    return SampleSH(reflect(-view, normalWS)) * gloss.y * (0.04 + 0.6 * rim) * alive;
}
#endif

// ---------------------------------------------------------------------------- VAT

// Colores propios de cada peatón: el atlas tiene una columna por zona (piel, pelo, chaqueta...) y una fila por
// conjunto de colores (CrowdLookPalette.cs). La malla trae la columna y aquí se elige la fila: un float por
// instancia y nada más en el píxel. Con _LookRows = 0 el atlas es una textura normal.
float2 CrowdLookUv(float2 atlasUv)
{
    return _LookRows > 0.5 ? float2(atlasUv.x, (_Look + 0.5) / _LookRows) : atlasUv;
}

// Posición en la textura VAT de un vértice en un fotograma. Cada fotograma ocupa
// _VatRowsPerFrame filas de _VatTextureWidth texels.
int2 VatTexel(uint vertexIndex, uint frame)
{
    uint width = (uint)_VatTextureWidth;
    return int2(vertexIndex % width, frame * (uint)_VatRowsPerFrame + vertexIndex / width);
}

// Reemplaza la posición y la normal de reposo por las del fotograma actual,
// interpolando entre los dos fotogramas más cercanos. _AnimPhase va de 0 a 1 por ciclo.
// Con _SKINNED (ragdolls) la malla ya llega deformada por sus huesos: no se toca.
void ApplyVertexAnimation(float2 vatCoordinates, inout float3 positionOS, inout float3 normalOS)
{
#ifndef _SKINNED
    uint vertexIndex = (uint)(vatCoordinates.x + 0.5);
    // Por piezas, posiciones y normales se guardan sin repetir y cada una tiene su índice (Y = índice + 1).
    uint normalIndex = vatCoordinates.y > 0.5 ? (uint)(vatCoordinates.y - 0.5) : vertexIndex;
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
    else if (_AnimPhase < -1.5 && _VatGestureFrames >= 1.0)
    {
        // Gesto (sentarse, charlar...): _AnimPhase = -(2 + gesto + progreso). Todos duran los mismos fotogramas.
        float gestureValue = -_AnimPhase - 2.0;
        float gesture = floor(gestureValue);
        uint gestureFrames = (uint)_VatGestureFrames;
        uint gestureStart = (uint)_VatGestureStart + (uint)gesture * gestureFrames;
        float gesturePosition = (gestureValue - gesture) * gestureFrames;
        uint gestureFrame = (uint)gesturePosition % gestureFrames;
        frame0 = gestureStart + gestureFrame;
        frame1 = gestureStart + (gestureFrame + 1) % gestureFrames;
        blend = frac(gesturePosition);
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
    float3 normal0 = LOAD_TEXTURE2D_LOD(_VatNormalTex, VatTexel(normalIndex, frame0), 0).xyz;
    float3 normal1 = LOAD_TEXTURE2D_LOD(_VatNormalTex, VatTexel(normalIndex, frame1), 0).xyz;

    positionOS = lerp(position0, position1, blend);

    // Normalización segura: una normal nula daría NaN, y el bloom y el SSAO lo extenderían por la imagen.
    float3 normal = lerp(normal0, normal1, blend);
    float lengthSquared = dot(normal, normal);
    normalOS = lengthSquared > 1e-8 ? normal * rsqrt(lengthSquared) : float3(0.0, 1.0, 0.0);
#endif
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
