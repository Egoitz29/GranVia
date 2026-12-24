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
    float4 _Section;      // Partido por la guadaña: centro de la sección (mundo); w = +1 mitad de abajo, -1 la de arriba, 0 entero.
    float4 _SectionRight; // Semieje de la sección hacia la derecha del cuerpo (mundo, m).
    float4 _SectionFront; // Semieje de la sección hacia delante del cuerpo (mundo, m).
    float4 _SectionRim0;  // Contorno real del corte: su radio (en semiejes) en 16 direcciones, de 4 en 4.
    float4 _SectionRim1;
    float4 _SectionRim2;
    float4 _SectionRim3;
    float4 _SectionSkin0; // Hasta dónde llega la piel bajo la ropa en esas 16 direcciones.
    float4 _SectionSkin1;
    float4 _SectionSkin2;
    float4 _SectionSkin3;
    float4 _SectionCloth0; // Columna del atlas de la ropa cortada por fuera de la piel (-1: no hay) en esas direcciones.
    float4 _SectionCloth1;
    float4 _SectionCloth2;
    float4 _SectionCloth3;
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

// De otro de los que van en el mismo lote: dónde está (la última columna de su matriz, un float3x4 por columnas) y su _AnimPhase.
float3 CrowdPlaceOf(uint instance)
{
    return asfloat(DOTSInstanceData_Load3((UNITY_DOTS_INSTANCED_METADATA_NAME(float3x4, unity_ObjectToWorld) & kAddressMask) + instance * 48u + 36u));
}

float CrowdPhaseOf(uint instance)
{
    return asfloat(DOTSInstanceData_Load((UNITY_DOTS_INSTANCED_METADATA_NAME(float, _AnimPhase) & kAddressMask) + instance * 4u));
}

// La matriz de un hueso (tres filas) en la postura que empieza en esa fila de la memoria (ver ApplyCrowdPose).
float3x4 CrowdBonePose(uint pose, uint bone)
{
    uint address = (pose + bone * 3u) * 16u;
    return float3x4(
        asfloat(DOTSInstanceData_Load4(address)),
        asfloat(DOTSInstanceData_Load4(address + 16u)),
        asfloat(DOTSInstanceData_Load4(address + 32u)));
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

// ---------------------------------------------------------------------------- Cadáveres

// Los desmembrados que ya se han quedado en el suelo (CrowdCorpses.cs): todos los que se han roto igual comparten malla, la
// del muñeco, y cada uno guarda en la memoria de su lote la postura en la que quedó, una matriz por hueso (tres filas).
// _AnimPhase dice en qué fila empieza. En lo demás son como el muñeco (_SKINNED).
#ifdef _CROWD_POSE
    #define _SKINNED 1

    // Qué huesos mueven un vértice, y cuánto cada uno. En una malla desmembrada (CrowdCutMesh), además, lo lejos que está del
    // corte de su trozo (x; ver CrowdInkFromCuts) y qué trozo es (y; ver CrowdJoltPivot). En las demás, 0.
    struct CrowdSkin
    {
        float4 weights : BLENDWEIGHTS;
        uint4 bones : BLENDINDICES;
        float2 cut : TEXCOORD3;
    };

    static CrowdSkin CrowdVertexSkin;
    #define CROWD_SKIN_INPUT , CrowdSkin skinInput
    #define CROWD_SETUP_SKIN() CrowdVertexSkin = skinInput
    #define CROWD_CUT_DISTANCE CrowdVertexSkin.cut.x

    void ApplyCrowdPose(inout float3 positionOS, inout float3 normalOS)
    {
    #ifdef UNITY_DOTS_INSTANCING_ENABLED // Solo se dibujan así.
        float3x4 pose = 0.0;
        [unroll] for (uint i = 0; i < 4; i++)
        {
            [branch] if (CrowdVertexSkin.weights[i] > 0.0)
            {
                pose += CrowdVertexSkin.weights[i] * CrowdBonePose((uint)_AnimPhase, CrowdVertexSkin.bones[i]);
            }
        }

        positionOS = mul(pose, float4(positionOS, 1.0));
        normalOS = mul((float3x3)pose, normalOS);
    #endif
    }
#else
    #define CROWD_SKIN_INPUT
    #define CROWD_SETUP_SKIN()
    #define CROWD_CUT_DISTANCE 0.0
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
// Sombra: borde ondulado y limpio con un filo violeta que brilla; por detrás va directamente el
// gris de los muertos, así que cuando cubre a alguien ya es el muerto de siempre.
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

// Normal de largo 1; si viene nula (un vértice de una malla cortada), hacia arriba: normalize(0) da NaN y el bloom lo
// convierte en una bola de luz.
float3 CrowdSafeNormal(float3 normal)
{
    float lengthSquared = dot(normal, normal);
    return lengthSquared > 1e-8 ? normal * rsqrt(lengthSquared) : float3(0.0, 1.0, 0.0);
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

// Cuerpo desmembrado (lo fija el fragment con _CROWD_CAPS): la tinta no se mide desde _Grey sino desde los cortes de
// cada trozo, que la malla lleva en cada vértice; así va pegada a los trozos que salen volando, como la del sombrero.
static bool CrowdInkFromCuts = false;
static float CrowdInkCutDistance = 0;

// Cuánta tinta queda: 1 mientras se abre; al cubrirle entero (AgentGrey.MaxRadius = 1,9 m) se suelta en
// AgentGrey.SettleDuration (0,8 s, hasta 2,14 m) hacia el gris del todo, que ya lleva en _BaseColor.
half CrowdGreyKeep(float radius)
{
    float t = saturate((radius - 1.9) / 0.24);
    return 1.0 - t * t * (3.0 - 2.0 * t);
}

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
    if (_Cut.w > 1.5) // AgentCut.TouchMode: el dedo de la Muerte.
    {
        // Sin mancha: todo el cuerpo pasa a la vez al gris (el radio solo marca el tiempo: hasta 0,8 m, ~1,2 s) y,
        // al acabar, un pulso violeta lo recorre entero: sube rápido y se apaga despacio.
        CrowdGreyAmount = smoothstep(0.0, 1.0, saturate(radius / 0.8)) * CrowdGreyKeep(radius);
        float pulse = saturate((radius - 0.62) / 0.6);
        half glow = smoothstep(0.0, 0.2, pulse) * (1.0 - smoothstep(0.2, 1.0, pulse));
        // Un poco de grano de tinta para que el brillo no sea plano.
        return glow * (0.42 + 0.08 * CrowdInkBlotch(positionWS * 7.0));
    }

    // Desde los cortes empieza como el tajo: una raya recta con su destello que luego se abre.
    bool cut = _Cut.w > 0.5 || CrowdInkFromCuts;
    float distanceToTouch = CrowdInkFromCuts ? CrowdInkCutDistance
        : cut ? abs(dot(positionWS - _Grey.xyz, _Cut.xyz)) : distance(positionWS, _Grey.xyz);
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
    float rimWidth = lerp(0.0275, 0.015, saturate(radius / 1.2)) * fadeOut; // Mitad del grosor de antes (0,055 → 0,03).
    half rim = inside * CrowdCrisp(front + rimWidth, pixel);

    // Sin banda de tinta fresca: detrás del filo violeta va directamente el gris de los muertos.
    CrowdGreyAmount = inside * CrowdGreyKeep(radius);
    CrowdInkAmount = inside * rim;
    return rim;
}

// ---------------------------------------------------------------------------- Color

// Color del atlas del peatón. _BaseColor (AgentTint) es blanco en los vivos; al marcar o morir se
// vuelve gris: la ropa pierde el color y se apaga.
// El tinte que lleva de verdad este píxel: el suyo o, donde ya llegó la tinta, el gris de los muertos.
half3 CrowdTintNow()
{
    half3 deathTint = _CrowdDeathTint.a > 0 ? _CrowdDeathTint.rgb : half3(0.27, 0.27, 0.31);
    return lerp(_BaseColor.rgb, deathTint, CrowdGreyAmount);
}

half3 CrowdAlbedo(float2 uv)
{
    half3 tint = CrowdTintNow();
    half3 color = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).rgb;
    half alive = saturate(dot(tint, half3(0.2126, 0.7152, 0.0722)));
    half grey = dot(color, half3(0.2126, 0.7152, 0.0722));
    color = lerp(grey.xxx, color, saturate(alive * 1.6 - 0.6));
    return lerp(color * tint, CrowdInkColor, CrowdInkAmount);
}

// ---------------------------------------------------------------------------- Sección del tajo

// Partido por la guadaña (CrowdRagdoll.Split, palabra clave _CROWD_SECTION): cada mitad acaba recta en el plano del
// corte y, por el hueco, en vez de ver el cuerpo hueco por dentro se ve su sección, como un corte de anatomía low poly:
// carne en caras planas, la columna y las tripas, con bordes de tinta. Es el punto de impacto:
// se queda gris en cuanto empieza la tinta de la Muerte, que desde ahí se abre por fuera.

// Hacia el hueco: sale de esta mitad por el corte.
float3 CrowdSectionOut()
{
    return normalize(cross(_SectionFront.xyz, _SectionRight.xyz)) * _Section.w;
}

// Coordenadas en la sección: x a la derecha del cuerpo, y hacia delante; ±1 en el borde del tronco.
float2 CrowdSectionCoordinates(float3 positionWS)
{
    float3 offset = positionWS - _Section.xyz;
    return float2(dot(offset, _SectionRight.xyz) / dot(_SectionRight.xyz, _SectionRight.xyz),
                  dot(offset, _SectionFront.xyz) / dot(_SectionFront.xyz, _SectionFront.xyz));
}

// Polígono regular de lados planos (distancia con signo, < 0 dentro): las formas son facetadas, como los modelos.
float CrowdFacets(float2 p, float2 center, float apothem, float sides, float turn)
{
    float2 q = p - center;
    float angle = atan2(q.y, q.x) + turn;
    float step = 6.2831853 / sides;
    float k = angle - step * floor(angle / step + 0.5);
    return length(q) * cos(k) - apothem;
}

// Hasta dónde llega el cuerpo en la dirección de p (en semiejes): el contorno real del corte, medido al partir la malla
// (CrowdRagdoll.Halves) en 16 direcciones y suavizado entre ellas.
// Un valor por dirección (16, de 4 en 4) en la dirección de p: suavizado entre direcciones o el de la más cercana.
float CrowdSectionTable(float4 v0, float4 v1, float4 v2, float4 v3, float2 p, bool smooth)
{
    float values[16] =
    {
        v0.x, v0.y, v0.z, v0.w, v1.x, v1.y, v1.z, v1.w,
        v2.x, v2.y, v2.z, v2.w, v3.x, v3.y, v3.z, v3.w,
    };
    float sector = (atan2(p.y, p.x) + PI) / (2.0 * PI) * 16.0 - 0.5;
    float first = floor(sector);
    int a = ((int)first + 16) % 16;
    int b = (a + 1) % 16;
    float blend = sector - first;
    return smooth ? lerp(values[a], values[b], blend) : (blend < 0.5 ? values[a] : values[b]);
}

float CrowdSectionRim(float2 p)
{
    float rim = CrowdSectionTable(_SectionRim0, _SectionRim1, _SectionRim2, _SectionRim3, p, true);
    return rim > 0.0 ? rim : 1.25; // Sin contorno: el óvalo de la sección, con margen (como antes).
}

// Si en p el corte pasa por la ropa (por fuera de la piel), la columna del atlas de esa prenda; si es carne, -1.
float CrowdSectionCloth(float2 p)
{
    float skin = CrowdSectionTable(_SectionSkin0, _SectionSkin1, _SectionSkin2, _SectionSkin3, p, true);
    float column = CrowdSectionTable(_SectionCloth0, _SectionCloth1, _SectionCloth2, _SectionCloth3, p, false);
    return skin > 0.0 && column >= 0.0 && length(p) > skin ? column : -1.0;
}

half3 CrowdLinear(half3 srgb)
{
    return pow(srgb, 2.2);
}

// Color de la sección en el punto p (coordenadas de CrowdSectionCoordinates).
half3 CrowdSectionAlbedo(float2 p, out half ink)
{
    const half3 muscle = CrowdLinear(half3(0.54, 0.11, 0.13));     // #8A1C22, algo más oscuro que la sangre del suelo
    const half3 deepMuscle = CrowdLinear(half3(0.42, 0.07, 0.10)); // #6A1219
    const half3 bone = CrowdLinear(half3(0.93, 0.85, 0.66));       // InkFx.BoneWarm (#EDD9A8)
    const half3 liver = CrowdLinear(half3(0.37, 0.12, 0.16));      // #5E1F2A
    const half3 stomach = CrowdLinear(half3(0.78, 0.42, 0.45));    // #C76A73
    const half3 gut = CrowdLinear(half3(0.88, 0.60, 0.58));        // #E09A93
    const half3 gutInside = CrowdLinear(half3(0.61, 0.23, 0.27));  // #9C3B45
    const half3 artery = CrowdLinear(half3(0.76, 0.09, 0.14));     // #C21824

    float aa = max(fwidth(p.x) + fwidth(p.y), 1e-4);
    float lines = 1e3; // Distancia al borde más cercano: ahí va la raya de tinta.

    // Carne en gajos planos que salen del centro, como las caras de un modelo low poly.
    float sector = floor((atan2(p.y, p.x) + 3.14159) / 0.6981);
    half3 color = muscle * (1.0 + (frac(sin(sector * 12.9898) * 43758.5453) - 0.5) * 0.16);

    // Lomos a los lados de la columna (la carne llega hasta la piel, sin borde de grasa).
    float d = min(CrowdFacets(p, float2(-0.30, -0.58), 0.20, 6.0, 0.3), CrowdFacets(p, float2(0.30, -0.58), 0.20, 6.0, -0.3));
    color = lerp(color, deepMuscle, 1.0 - CrowdCrisp(d, aa));
    lines = min(lines, abs(d));

    // Vértebra con el canal de la médula.
    d = CrowdFacets(p, float2(0.0, -0.60), 0.18, 6.0, 0.52);
    color = lerp(color, bone, 1.0 - CrowdCrisp(d, aa));
    lines = min(lines, abs(d));
    d = CrowdFacets(p, float2(0.0, -0.58), 0.055, 5.0, 0.0);
    color = lerp(color, CrowdInkColor, 1.0 - CrowdCrisp(d, aa));

    // Aorta, delante de la columna.
    d = CrowdFacets(p, float2(-0.10, -0.30), 0.075, 6.0, 0.0);
    color = lerp(color, artery, 1.0 - CrowdCrisp(d, aa));
    lines = min(lines, abs(d));
    color = lerp(color, CrowdInkColor, 1.0 - CrowdCrisp(d + 0.04, aa));

    // Hígado a la derecha y estómago a la izquierda.
    d = CrowdFacets(p, float2(0.36, 0.02), 0.32, 7.0, 0.2);
    color = lerp(color, liver, 1.0 - CrowdCrisp(d, aa));
    lines = min(lines, abs(d));
    d = CrowdFacets(p, float2(-0.36, 0.12), 0.25, 6.0, 0.7);
    color = lerp(color, stomach, 1.0 - CrowdCrisp(d, aa));
    lines = min(lines, abs(d));

    // Tripas: tubos cortados de través, cada uno con su luz más oscura.
    const float3 loops[5] =
    {
        float3(-0.06, 0.50, 0.12), float3(0.20, 0.52, 0.11), float3(-0.30, 0.48, 0.10),
        float3(0.06, 0.73, 0.10), float3(-0.18, 0.70, 0.09)
    };
    [unroll] for (int i = 0; i < 5; i++)
    {
        d = CrowdFacets(p, loops[i].xy, loops[i].z, 6.0, i * 1.3);
        color = lerp(color, gut, 1.0 - CrowdCrisp(d, aa));
        lines = min(lines, abs(d));
        color = lerp(color, gutInside, 1.0 - CrowdCrisp(d + loops[i].z * 0.55, aa));
    }

    // Rayas de tinta en los bordes, como el contorno de la ciudad (en ink: se ponen después de secar el color).
    ink = (1.0 - CrowdCrisp(lines - max(0.016, aa * 0.75), aa)) * 0.9;
    return color;
}

// Lo que la tinta de la Muerte ya ha secado de la sección (0..1). El tajo es el punto de impacto: la tinta sale de ahí,
// así que la sección es lo primero en quedarse gris y desde ella crece el gris por fuera. Sin tinta en curso, gris si el
// cuerpo ya lo es.
half CrowdSectionDry()
{
    if (_Grey.w > 0)
    {
        return 1.0;
    }

    half alive = saturate(dot(_BaseColor.rgb, half3(0.2126, 0.7152, 0.0722)) * 1.6 - 0.6);
    return 1.0 - alive;
}

// ---------------------------------------------------------------------------- Sección de un miembro

// La tapa de un miembro cortado (CrowdRagdoll.AddCaps: brazos, piernas, cuello; el disco y la granada), del mismo
// estilo que la sección del tajo: carne en gajos planos, el hueso en el centro con su médula, una arteria, la piel por
// el borde y rayas de tinta. p va del centro del corte (0) a su borde (longitud 1).
half3 CrowdLimbSectionAlbedo(float2 p, out half ink)
{
    const half3 muscle = CrowdLinear(half3(0.54, 0.11, 0.13));     // Como la sección del tajo.
    const half3 deepMuscle = CrowdLinear(half3(0.42, 0.07, 0.10));
    const half3 bone = CrowdLinear(half3(0.93, 0.85, 0.66));       // InkFx.BoneWarm (#EDD9A8)
    const half3 marrow = CrowdLinear(half3(0.62, 0.24, 0.22));     // #9E3D38
    const half3 artery = CrowdLinear(half3(0.76, 0.09, 0.14));     // #C21824
    const half3 skin = CrowdLinear(half3(0.86, 0.62, 0.52));       // #DB9E85, la piel y la grasa del borde

    float aa = max(fwidth(p.x) + fwidth(p.y), 1e-4);
    float lines = 1e3;

    // Carne en gajos planos que salen del centro.
    float sector = floor((atan2(p.y, p.x) + 3.14159) / 0.8976);
    half3 color = muscle * (1.0 + (frac(sin(sector * 12.9898) * 43758.5453) - 0.5) * 0.18);

    // Dos paquetes de músculo más oscuros.
    float d = min(CrowdFacets(p, float2(0.38, 0.30), 0.21, 6.0, 0.4), CrowdFacets(p, float2(-0.34, -0.36), 0.19, 6.0, -0.2));
    color = lerp(color, deepMuscle, 1.0 - CrowdCrisp(d, aa));
    lines = min(lines, abs(d));

    // Piel por el borde.
    d = 0.86 - length(p);
    color = lerp(color, skin, 1.0 - CrowdCrisp(d, aa));
    lines = min(lines, abs(d));

    // El hueso con su médula.
    d = CrowdFacets(p, float2(0.0, 0.0), 0.30, 6.0, 0.52);
    color = lerp(color, bone, 1.0 - CrowdCrisp(d, aa));
    lines = min(lines, abs(d));
    d = CrowdFacets(p, float2(0.0, 0.0), 0.12, 6.0, 0.0);
    color = lerp(color, marrow, 1.0 - CrowdCrisp(d, aa));
    lines = min(lines, abs(d));

    // Arteria, a un lado del hueso.
    d = CrowdFacets(p, float2(0.16, -0.50), 0.075, 6.0, 0.0);
    color = lerp(color, artery, 1.0 - CrowdCrisp(d, aa));
    lines = min(lines, abs(d));
    color = lerp(color, CrowdInkColor, 1.0 - CrowdCrisp(d + 0.04, aa));

    ink = (1.0 - CrowdCrisp(lines - max(0.016, aa * 0.75), aa)) * 0.9;
    return color;
}

float _CityNight; // 0 = de día, 1 = de noche (lo pone CityAtmosphere).

// Contraluz de luna en el contorno de los vivos: de noche la multitud se sigue leyendo, y quien no lo
// tiene ya está muerto o marcado.
half3 CrowdMoonRim(float3 positionWS, half3 normalWS)
{
    float3 toCamera = _WorldSpaceCameraPos - positionWS;
    float distance = length(toCamera);
    half rim = pow(1.0 - saturate(dot(normalWS, toCamera / max(distance, 1e-3))), 3.0);
    half alive = saturate(dot(CrowdTintNow(), half3(0.2126, 0.7152, 0.0722)) * 1.6 - 0.6);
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
    half alive = saturate(dot(CrowdTintNow(), half3(0.2126, 0.7152, 0.0722)) * 1.6 - 0.3);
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
    float3 normal = CrowdSafeNormal(normalWS);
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
    half alive = saturate(dot(CrowdTintNow(), half3(0.2126, 0.7152, 0.0722)) * 1.6 - 0.3);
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

#ifdef _CROWD_BONES
// Los cameos (CrowdCameoBaker.cs): en vez de cada vértice, la textura guarda por fotograma la matriz de cada mezcla de
// huesos, en tres texels seguidos (una fila de la matriz cada uno). La UV0.x del vértice dice cuál es la suya y su
// posición es la de reposo. Así cien personajes únicos ocupan un par de megas y no cien.
float3x4 CrowdBoneMatrix(float2 vatCoordinates, uint frame)
{
    uint first = (uint)(vatCoordinates.x + 0.5) * 3u;
    return float3x4(
        LOAD_TEXTURE2D_LOD(_VatPositionTex, VatTexel(first, frame), 0),
        LOAD_TEXTURE2D_LOD(_VatPositionTex, VatTexel(first + 1u, frame), 0),
        LOAD_TEXTURE2D_LOD(_VatPositionTex, VatTexel(first + 2u, frame), 0));
}
#endif

#include "CrowdActions.hlsl"

// Las acciones (mirar el móvil, hacerse un selfie...) solo están en la textura de huesos, que es la de cerca. Con las
// otras se ve lo más parecido: andar con el mismo paso, mirar de pie o estar sentado.
float CrowdShownPhase()
{
#ifndef _CROWD_BONES
    float action = -_AnimPhase - 2.0;
    if (action >= CROWD_FIRST_ACTION)
    {
        return action < CROWD_FIRST_STANDING_ACTION ? frac(action)
            : -(2.0 + (action < CROWD_FIRST_SEATED_ACTION ? 5.0 : 1.0) + frac(action)); // CrowdGesture.StandLook y SitLook.
    }
#endif
    return _AnimPhase;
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
    float phase = CrowdShownPhase();
    if (phase >= 1.0 && _VatDeathClipCount >= 1.0)
    {
        // Muerte: _AnimPhase = 1 + 2 * clip + progreso (0..1). Se reproduce una sola vez y
        // se queda en el último fotograma (tumbado).
        float deathValue = phase - 1.0;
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
    else if (phase < -1.5 && _VatGestureFrames >= 1.0)
    {
        // Gesto (sentarse, charlar...): _AnimPhase = -(2 + gesto + progreso). Todos duran los mismos fotogramas.
        float gestureValue = -phase - 2.0;
        float gesture = floor(gestureValue);
        uint gestureFrames = (uint)_VatGestureFrames;
        uint gestureStart = (uint)_VatGestureStart + (uint)gesture * gestureFrames;
        float gesturePosition = (gestureValue - gesture) * gestureFrames;
        uint gestureFrame = (uint)gesturePosition % gestureFrames;
        frame0 = gestureStart + gestureFrame;
        // Los que no acaban como empiezan (subir el café, por ejemplo) se quedan en su último fotograma.
        frame1 = gestureStart + (CROWD_ENDS_ELSEWHERE(gesture) ? min(gestureFrame + 1, gestureFrames - 1) : (gestureFrame + 1) % gestureFrames);
        blend = frac(gesturePosition);
    }
    else
    {
        // Andar: ciclo en bucle.
        uint frameCount = (uint)max(_VatFrameCount, 1.0);
        float framePosition = frac(phase) * frameCount;
        frame0 = (uint)framePosition % frameCount;
        frame1 = (frame0 + 1) % frameCount;
        blend = frac(framePosition);
    }

#ifdef _CROWD_BONES
    float3x4 bones = CrowdBoneMatrix(vatCoordinates, frame0) * (1.0 - blend) + CrowdBoneMatrix(vatCoordinates, frame1) * blend;
    positionOS = mul(bones, float4(positionOS, 1.0));
    float3 normal = mul((float3x3)bones, normalOS);
#else
    float3 position0 = LOAD_TEXTURE2D_LOD(_VatPositionTex, VatTexel(vertexIndex, frame0), 0).xyz;
    float3 position1 = LOAD_TEXTURE2D_LOD(_VatPositionTex, VatTexel(vertexIndex, frame1), 0).xyz;
    float3 normal0 = LOAD_TEXTURE2D_LOD(_VatNormalTex, VatTexel(normalIndex, frame0), 0).xyz;
    float3 normal1 = LOAD_TEXTURE2D_LOD(_VatNormalTex, VatTexel(normalIndex, frame1), 0).xyz;

    positionOS = lerp(position0, position1, blend);

    // Normalización segura: una normal nula daría NaN, y el bloom y el SSAO lo extenderían por la imagen.
    float3 normal = lerp(normal0, normal1, blend);
#endif
    float lengthSquared = dot(normal, normal);
    normalOS = lengthSquared > 1e-8 ? normal * rsqrt(lengthSquared) : float3(0.0, 1.0, 0.0);
#else
  #ifdef _CROWD_POSE
    ApplyCrowdPose(positionOS, normalOS);
  #endif
    // Lo mismo con las mallas que no pasan por la textura (ragdolls, objetos caídos).
    normalOS = dot(normalOS, normalOS) > 1e-8 ? normalOS : float3(0.0, 1.0, 0.0);
#endif
}

// Dónde mide la tinta de la Muerte (CrowdGreyTouch) este vértice, en espacio de objeto. La mancha se abre desde un
// punto fijo del mundo durante varios segundos; si cae con una animación de muerte (sin ragdoll, de 2 a 4 s), el
// cuerpo salía de la mancha: lo ya gris recuperaba el color y la tinta lo volvía a alcanzar (se veía dos veces).
// Mientras cae se mide sobre la pose del primer fotograma de la caída, así que la mancha va pegada al cuerpo.
// restOS: la posición de la malla sin animar (solo la usan los cameos, _CROWD_BONES).
float3 CrowdInkPositionOS(float2 vatCoordinates, float3 positionOS, float3 restOS)
{
#ifndef _SKINNED
    if (_Grey.w > 0 && _AnimPhase >= 1.0 && _VatDeathClipCount >= 1.0)
    {
        uint vertexIndex = (uint)(vatCoordinates.x + 0.5);
        uint deathClipIndex = (uint)min(floor((_AnimPhase - 1.0) * 0.5), _VatDeathClipCount - 1.0);
        float4 selector = float4(deathClipIndex == 0, deathClipIndex == 1, deathClipIndex == 2, deathClipIndex == 3);
        uint deathStart = (uint)dot(_VatDeathStartFrames, selector);
    #ifdef _CROWD_BONES
        return mul(CrowdBoneMatrix(vatCoordinates, deathStart), float4(restOS, 1.0));
    #else
        return LOAD_TEXTURE2D_LOD(_VatPositionTex, VatTexel(vertexIndex, deathStart), 0).xyz;
    #endif
    }
#endif
    return positionOS;
}

// ---------------------------------------------------------------------------- La onda de las explosiones

// Una explosión hace saltar a los muertos que tiene cerca (CrowdJolts.cs), caigan aún o lleven ya un rato en el suelo: más
// cuanto más cerca, y todo vuelve a caer donde estaba, con un rebote pequeño. Solo cambia dónde se dibuja. Los números, los
// mismos que allí.
#define CROWD_MAX_JOLTS 16
float4 _CrowdJoltArea;                   // xy: el centro (x, z) de la zona con alguna; z: su radio al cuadrado; w: cuántas (0, ninguna).
float4 _CrowdJolts[CROWD_MAX_JOLTS];     // xyz: dónde ha sido; w: 1 / alcance al cuadrado.
float4 _CrowdJoltTimes[CROWD_MAX_JOLTS]; // x: hace cuánto (s); y: con qué velocidad levanta en el centro (m/s).

// Cada cuerpo salta entero: lo que sube se mide en un solo punto (CrowdJoltPivot), el mismo para todos sus vértices y para lo que
// lleva encima. Medido en cada vértice, los pies y la cabeza subían distinto y el cuerpo se doblaba y se estiraba en el aire.
//   Un muerto, o media persona: la cadera.
//   Los trozos que ha soltado: cada uno, la articulación de la que se soltó.
//   Uno caído con la animación: el centro del cuerpo tumbado (el origen son sus pies).
//   El sombrero, las gafas y los huesos que asoman: lo que el cuerpo, o el trozo, con el que van.
// Y cada uno un poco distinto (ripple): si no, los cuerpos juntos subían todos a una, como una alfombra. Va con su ropa (_Look) y no con
// el sitio: el que sale volando iría dando botes por el camino.
#define CROWD_PIECES 11
float4 _CrowdPieces[CROWD_PIECES]; // Por trozo (CrowdCutMesh.SharePieces): xyz, esa articulación en la malla, en reposo; w, su hueso. El 0 es el cuerpo.
float4 _CrowdLyingX;               // De cada animación de muerte (CrowdLyingPoses): el centro del cuerpo tumbado, desde los pies.
float4 _CrowdLyingZ;

float3 CrowdJoltPivot(out float ripple)
{
#if !defined(_SKINNED) || defined(UNITY_DOTS_INSTANCING_ENABLED)
    ripple = 0.8125 + 0.4 * frac(_Look / 16.0); // De 0,8 a 1,2.
#endif
#ifndef _SKINNED
    uint fall = (uint)clamp((_AnimPhase - 1.0) * 0.5, 0.0, 3.0);
    return TransformObjectToWorld(float3(_CrowdLyingX[fall], 0.0, _CrowdLyingZ[fall]));
#elif defined(UNITY_DOTS_INSTANCING_ENABLED)
  #ifdef _CROWD_POSE
    uint body = GetDOTSInstanceIndex();
    uint piece = (uint)CrowdVertexSkin.cut.y;
    float3 pivot = GetObjectToWorldMatrix()._m03_m13_m23;
  #else
    // Algo que lleva un cuerpo: cuántos sitios detrás de él va en el lote y, de 32 en 32, con qué trozo (CrowdDolls.Link).
    uint link = (uint)_AnimPhase;
    uint body = GetDOTSInstanceIndex() - link % 32u;
    uint piece = link / 32u;
    float3 pivot = CrowdPlaceOf(body);
  #endif
    [branch] if (piece > 0u)
    {
        float4 joint = _CrowdPieces[piece];
        pivot += mul(CrowdBonePose((uint)CrowdPhaseOf(body), (uint)joint.w), float4(joint.xyz, 1.0));
    }

    return pivot;
#else
    // Un objeto de la escena: su origen o, si es un hueso que asoma, lo de su trozo, que lleva apuntado (CrowdStump.Follow).
    uint own = unity_RendererUserValue >> 27;
    ripple = own > 0u ? 0.7875 + 0.025 * own : 1.0;
    int3 pivot = asint(unity_RendererUserValue << uint3(23, 14, 5)) >> 23;
    return TransformObjectToWorld(pivot / 8.0);
#endif
}

void ApplyCrowdJolts(inout float3 positionOS)
{
    [branch] if (_CrowdJoltArea.w <= 0.0)
    {
        return;
    }

#ifndef _SKINNED
    if (_AnimPhase < 1.0) // Vivo.
    {
        return;
    }
#endif

    float ripple;
    float3 pivot = CrowdJoltPivot(ripple);
    float2 fromArea = pivot.xz - _CrowdJoltArea.xy;
    [branch] if (dot(fromArea, fromArea) >= _CrowdJoltArea.z)
    {
        return;
    }

    float lift = 0.0;
    uint count = min((uint)_CrowdJoltArea.w, CROWD_MAX_JOLTS);
    for (uint i = 0; i < count; i++)
    {
        float3 away = pivot - _CrowdJolts[i].xyz;
        float reach = dot(away.xz, away.xz) * _CrowdJolts[i].w; // 0 en el centro, 1 en el borde.
        float near = saturate(1.0 - reach);
        float speed = _CrowdJoltTimes[i].y * near * saturate(1.5 - 0.5 * abs(away.y)) * ripple; // Otro piso, nada.
        float time = _CrowdJoltTimes[i].x - 0.1 * reach; // La onda va del centro hacia fuera.
        float bounce = time - speed / 4.9;
        lift = max(lift, max(time * (speed - 4.9 * time), bounce * (0.3 * speed - 4.9 * bounce)));
    }

    positionOS += mul((float3x3)GetWorldToObjectMatrix(), float3(0.0, lift, 0.0));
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
