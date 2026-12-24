// Peatón animado en GPU mediante Vertex Animation Textures, compatible con Entities Graphics.
// Reutiliza los pases de URP Simple Lit (iluminación, sombras, profundidad y normales para SSAO);
// La palabra clave _SKINNED lo usa con mallas con huesos (ragdolls), para que se vean igual que los demás.
// _CROWD_BONES, con los cameos: se animan con una matriz por hueso en vez de vértice a vértice.
// _CROWD_POSE, con los cadáveres desmembrados: cada uno, en la postura en la que quedó. Su material se crea al jugar
// (CrowdCorpses.cs), así que estas palabras no pueden ser shader_feature: la suya se quitaría del build.
// Solo cambia la entrada del material (CrowdVatInput.hlsl) y desplaza los vértices antes de cada pase.
Shader "GranVia/Crowd Vertex Animation"
{
    Properties
    {
        [NoScaleOffset] [MainTexture] _BaseMap("Atlas del peatón", 2D) = "white" {}
        [NoScaleOffset] _DetailMap("Relieve y brillo (RG normal, B pulido, A fuerza)", 2D) = "gray" {}
        [MainColor] _BaseColor("Base Color", Color) = (0.93, 0.93, 0.94, 1)
        _SpecColor("Specular Color", Color) = (0.2, 0.2, 0.2, 0.3)

        [Header(Vertex Animation)]
        [NoScaleOffset] _VatPositionTex("Positions (VAT)", 2D) = "black" {}
        [NoScaleOffset] _VatNormalTex("Normals (VAT)", 2D) = "black" {}
        _VatFrameCount("Frame Count", Float) = 1
        _VatTextureWidth("Texture Width", Float) = 1
        _VatRowsPerFrame("Rows Per Frame", Float) = 1
        _VatDeathClipCount("Death Clip Count", Float) = 0
        _VatDeathStartFrames("Death Start Frames (por clip)", Vector) = (0, 0, 0, 0)
        _VatDeathFrameCounts("Death Frame Counts (por clip)", Vector) = (0, 0, 0, 0)
        _VatGestureStart("Gesture Start Frame", Float) = 0
        _VatGestureFrames("Gesture Frames (cada gesto)", Float) = 0
        _AnimPhase("Animation Phase (por instancia)", Float) = 0
        _Fade("Fade (por instancia)", Range(0, 1)) = 1
        _Look("Fila de colores (por instancia)", Float) = 0
        _LookRows("Filas de colores del atlas (0 = atlas normal)", Float) = 0
        _Grey("Gris del toque: punto (mundo) y radio (por instancia)", Vector) = (0, 0, 0, 0)
        _Cut("Tajo de la guadaña: normal del plano y 1 (por instancia)", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Section("Partido por la guadaña: centro de la sección y mitad (+1 abajo, -1 arriba)", Vector) = (0, 0, 0, 0)
        [HideInInspector] _SectionRight("Semieje de la sección a la derecha (mundo)", Vector) = (0, 0, 0, 0)
        [HideInInspector] _SectionFront("Semieje de la sección hacia delante (mundo)", Vector) = (0, 0, 0, 0)
        [HideInInspector] _SectionRim0("Contorno del corte 0-3", Vector) = (0, 0, 0, 0)
        [HideInInspector] _SectionRim1("Contorno del corte 4-7", Vector) = (0, 0, 0, 0)
        [HideInInspector] _SectionRim2("Contorno del corte 8-11", Vector) = (0, 0, 0, 0)
        [HideInInspector] _SectionRim3("Contorno del corte 12-15", Vector) = (0, 0, 0, 0)
        [HideInInspector] _SectionSkin0("Piel en el corte 0-3", Vector) = (0, 0, 0, 0)
        [HideInInspector] _SectionSkin1("Piel en el corte 4-7", Vector) = (0, 0, 0, 0)
        [HideInInspector] _SectionSkin2("Piel en el corte 8-11", Vector) = (0, 0, 0, 0)
        [HideInInspector] _SectionSkin3("Piel en el corte 12-15", Vector) = (0, 0, 0, 0)
        [HideInInspector] _SectionCloth0("Ropa en el corte 0-3", Vector) = (0, 0, 0, 0)
        [HideInInspector] _SectionCloth1("Ropa en el corte 4-7", Vector) = (0, 0, 0, 0)
        [HideInInspector] _SectionCloth2("Ropa en el corte 8-11", Vector) = (0, 0, 0, 0)
        [HideInInspector] _SectionCloth3("Ropa en el corte 12-15", Vector) = (0, 0, 0, 0)

        // Requeridos por los pases de Simple Lit.
        [HideInInspector] _Cutoff("Alpha Cutoff", Float) = 0.5
        [HideInInspector] _EmissionColor("Emission", Color) = (0, 0, 0, 1)
        [HideInInspector] _Cull("Cull", Float) = 2
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "UniversalMaterialType" = "SimpleLit"
            "IgnoreProjector" = "True"
        }
        LOD 300

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            ZWrite On
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma multi_compile_local_vertex _ _SKINNED _CROWD_BONES _CROWD_POSE
            #pragma vertex CrowdVatForwardVertex
            #pragma fragment CrowdVatForwardFragment

            #pragma shader_feature_local_fragment _CROWD_DETAIL
            #pragma shader_feature_local_fragment _CROWD_STYLED
            // Partido por la guadaña: material creado en tiempo de ejecución (CrowdRagdoll.InsideMaterial), por eso no es
            // shader_feature (se quitaría del build). Escribe la profundidad, así que solo la llevan las dos mitades.
            #pragma multi_compile_local_fragment _ _CROWD_SECTION
            // Miembros sueltos o en trozos: sus tapas (UV0.x > 2,5, ver CrowdRagdoll.AddCaps) se pintan como una sección.
            // También es de tiempo de ejecución (CrowdRagdoll.ShardMaterial).
            #pragma multi_compile_local_fragment _ _CROWD_CAPS
            #ifdef _CROWD_DETAIL
                #define _SPECULAR_COLOR 1
            #endif

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ProbeVolumeVariants.hlsl"

            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #define BUMP_SCALE_NOT_SUPPORTED 1
            #include "CrowdVatInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/SimpleLitForwardPass.hlsl"

            // Estilo de la ciudad (lo pone CityAtmosphere; ver CityShadeStyled en City/CityCore.hlsl).
            float4 _CityShadowTint;
            float _CityRampSoftness;
            float _CityInk;

            // El mismo sombreado que la calle (Docs/GuiaDeEstilo.md, punto 7): sol en dos tonos con paso suave,
            // sombras teñidas, franja cálida en el terminador, brillo recortado y borde de tinta. El acabado es mate:
            // el atlas del peatón low poly solo trae color.
            half4 CrowdShadeStyled(Varyings input)
            {
                SurfaceData surface = (SurfaceData)0;
                surface.albedo = CrowdAlbedo(input.uv);
                surface.metallic = 0.0;
                surface.smoothness = 0.15;
                surface.occlusion = 1.0;
                surface.alpha = 1.0;

                float3 normalWS = CrowdSafeNormal(input.normalWS);
                InputData inputData;
                InitializeInputData(input, half3(0, 0, 1), inputData);
                inputData.normalWS = normalWS;
                inputData.bakedGI = lerp(SampleSH(normalWS), SampleSH(float3(0, 1, 0)), 0.3);
                inputData.shadowMask = half4(1, 1, 1, 1);

                float3 tint = _CityShadowTint.a > 0 ? _CityShadowTint.rgb : float3(0.71, 0.64, 0.93);
                float softness = _CityRampSoftness > 0 ? _CityRampSoftness : 0.12;
                // Más ancho que en la calle: la gente se balancea al andar y sus caras planas, con el paso estrecho,
                // saltaban enteras de luz a sombra en dos o tres fotogramas (parpadeaban).
                float sunSoftness = softness * 3.0;

                BRDFData brdf;
                InitializeBRDFData(surface, brdf);
                AmbientOcclusionFactor ao = CreateAmbientOcclusionFactor(inputData, surface);
                Light sun = GetMainLight(inputData, inputData.shadowMask, ao);
                float3 V = inputData.viewDirectionWS;

                float shadow = smoothstep(0.3, 0.7, sun.shadowAttenuation) * sun.distanceAttenuation;
                float lit = smoothstep(-sunSoftness, sunSoftness, dot(normalWS, sun.direction) - 0.04) * shadow;
                float band = saturate(4.0 * lit * (1.0 - lit));
                float3 color = brdf.diffuse * sun.color * lit * lerp(1.0, float3(1.10, 0.97, 0.86), band);
                float spec = min(DirectBRDFSpecular(brdf, normalWS, sun.direction, V), 8.0);
                color += brdf.specular * sun.color * lit * spec * smoothstep(0.4, 1.0, spec);
                float3 gi = GlobalIllumination(brdf, inputData.bakedGI, ao.indirectAmbientOcclusion, inputData.positionWS, normalWS, V);
                color += gi * lerp(tint, 1.0, lit);

            #if defined(_ADDITIONAL_LIGHTS)
                uint lightCount = GetAdditionalLightsCount();
                #if USE_CLUSTER_LIGHT_LOOP
                [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
                {
                    CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
                    Light light = GetAdditionalLight(lightIndex, inputData, inputData.shadowMask, ao);
                    color += brdf.diffuse * light.color * smoothstep(-2.0 * softness, 2.0 * softness, dot(normalWS, light.direction))
                             * light.distanceAttenuation * light.shadowAttenuation;
                }
                #endif
                LIGHT_LOOP_BEGIN(lightCount)
                    Light light = GetAdditionalLight(lightIndex, inputData, inputData.shadowMask, ao);
                    color += brdf.diffuse * light.color * smoothstep(-2.0 * softness, 2.0 * softness, dot(normalWS, light.direction))
                             * light.distanceAttenuation * light.shadowAttenuation;
                LIGHT_LOOP_END
            #endif

                // Borde de tinta, como _InkRim = 0,35 de los objetos de la calle.
                float rim = pow(1.0 - saturate(dot(normalWS, V)), 3.0) * 0.35 * (0.45 + 0.55 * _CityInk);
                color = lerp(color, float3(0.0080, 0.0056, 0.0060), saturate(rim));
                color = MixFog(color, inputData.fogCoord);
                return half4(color, 1);
            }

            // Lo de SimpleLit más dónde mide la tinta de la Muerte (ver CrowdInkPositionOS).
            struct CrowdVaryings
            {
                Varyings base;
                float3 inkPositionWS : TEXCOORD10;
                // Tapa de un corte (CrowdCutMesh): xy en la sección (±1 en el borde), z = 1 en un miembro y 2 en el torso;
                // si no, 0. capRing: x lo lejos que está del centro (0..1) e y, si el borde es ropa, 1 + su columna del atlas.
                // w: en un cuerpo desmembrado, lo lejos que está el vértice del corte de su trozo (la UV3.x; ver CrowdInkFromCuts).
                float4 capCoord : TEXCOORD11;
                float2 capRing : TEXCOORD12;
            };

            // La UV3 solo la llevan las mallas desmembradas (CrowdCutMesh): ahí, lo lejos que está cada vértice del corte.
            struct CrowdAttributes
            {
                Attributes base;
                float4 inkUv : TEXCOORD3;
            };

            CrowdVaryings CrowdVatForwardVertex(CrowdAttributes crowdInput CROWD_SKIN_INPUT)
            {
                CROWD_SETUP_SKIN();
                Attributes input = crowdInput.base;
                UNITY_SETUP_INSTANCE_ID(input);
                float2 vatCoordinates = input.texcoord;
                float3 restOS = input.positionOS.xyz;
                ApplyVertexAnimation(vatCoordinates, input.positionOS.xyz, input.normalOS);
                CrowdVaryings output;
                output.inkPositionWS = TransformObjectToWorld(CrowdInkPositionOS(vatCoordinates, input.positionOS.xyz, restOS));
                ApplyCrowdJolts(input.positionOS.xyz); // Después de la tinta: la mancha salta con el cuerpo.
            #ifndef _SKINNED
                input.texcoord = input.staticLightmapUV; // La UV1: coordenadas del atlas.
            #endif
                // Las tapas de los cortes llevan en la UV su sitio en la sección, corrido 4 en x en un miembro y 10 en el
                // torso (el atlas va de 0 a 1), y en la UV1 su anillo (ver CrowdCutMesh).
                float capKind = input.texcoord.x > 7.0 ? 2.0 : input.texcoord.x > 2.5 ? 1.0 : 0.0;
                output.capCoord = float4(capKind > 0.5 ? float3(input.texcoord.x - (capKind > 1.5 ? 10.0 : 4.0), input.texcoord.y, capKind) : 0.0,
                    crowdInput.inkUv.x);
                output.capRing = capKind > 0.5 ? input.staticLightmapUV : 0.0;
                input.texcoord = CrowdLookUv(input.texcoord);
                output.base = LitPassVertexSimple(input);
                return output;
            }

        #ifdef _CROWD_SECTION
            // La sección del tajo vista por el hueco (ver CrowdSectionAlbedo). Por el corte solo se ven caras de dentro:
            // se sigue el rayo de la cámara hasta el plano del corte y se pinta lo que hay ahí, a esa profundidad, como
            // si el cuerpo estuviera tapado por una cara plana. Con la luz del sol en dos tonos, como lo demás.
            half4 CrowdSectionShade(float3 positionWS, inout float depth)
            {
                // Lo de dentro que no se ve por el corte (mangas, cuello, rendijas): tinta lisa, como siempre.
                const half4 insideInk = half4(CrowdInkColor + CrowdGreyAuraColor * 0.025, 1.0);
                if (abs(_Section.w) < 0.5)
                {
                    return insideInk;
                }

                float3 outward = CrowdSectionOut();
                float3 camera = _WorldSpaceCameraPos;
                float3 ray = positionWS - camera;
                float facing = dot(ray, outward);
                float t = facing < -1e-6 ? dot(_Section.xyz - camera, outward) / facing : -1.0;
                if (t <= 0.0 || t >= 1.0)
                {
                    return insideInk;
                }

                float3 hit = camera + ray * t;
                float2 p = CrowdSectionCoordinates(hit);
                // El rayo cruza el plano fuera del cuerpo: no ha entrado por el corte sino por un costado (que ya lo tapa).
                if (length(p) > CrowdSectionRim(p) * 1.04)
                {
                    return insideInk;
                }

                float4 hitCS = TransformWorldToHClip(hit);
                depth = hitCS.z / hitCS.w;
                half ink;
                half3 albedo = CrowdSectionAlbedo(p, ink);
                half dry = CrowdSectionDry();
                // Seca, del mismo gris que el cuerpo, con las formas aún marcadas por su claridad.
                half3 deathTint = _CrowdDeathTint.a > 0 ? _CrowdDeathTint.rgb : half3(0.27, 0.27, 0.31);
                half luminance = dot(albedo, half3(0.2126, 0.7152, 0.0722));
                albedo = lerp(albedo, deathTint * (0.75 + luminance * 1.6), dry);
                albedo = lerp(albedo, CrowdInkColor, ink);

                // La ropa cortada (entre la piel y el borde) es tela: del color de su prenda, gris como el resto de la
                // ropa del muerto, sin carne ni órganos.
                float cloth = CrowdSectionCloth(p);
                if (cloth >= 0.0)
                {
                    CrowdGreyAmount = dry;
                    CrowdInkAmount = 0;
                    albedo = CrowdAlbedo(CrowdLookUv(float2(cloth, 0.5)));
                }

                // Raya de tinta entre la tela y la carne, como los demás bordes de la sección.
                float skin = CrowdSectionTable(_SectionSkin0, _SectionSkin1, _SectionSkin2, _SectionSkin3, p, true);
                float seam = abs(length(p) - skin);
                float seamWidth = max(fwidth(length(p)), 1e-4);
                half seamInk = (1.0 - CrowdCrisp(seam - max(0.016, seamWidth * 0.75), seamWidth)) * 0.9;
                albedo = lerp(albedo, CrowdInkColor, CrowdSectionCloth(p * (skin + 0.05) / max(skin, 1e-4)) >= 0.0 ? seamInk : 0.0);

                float3 tint = _CityShadowTint.a > 0 ? _CityShadowTint.rgb : float3(0.71, 0.64, 0.93);
                float softness = _CityRampSoftness > 0 ? _CityRampSoftness : 0.12;
                Light sun = GetMainLight(TransformWorldToShadowCoord(hit));
                float shadow = smoothstep(0.3, 0.7, sun.shadowAttenuation) * sun.distanceAttenuation;
                float lit = smoothstep(-softness * 3.0, softness * 3.0, dot(outward, sun.direction) - 0.04) * shadow;
                float3 color = albedo * (sun.color * lit + SampleSH(outward) * lerp(tint, 1.0, lit));
                color = MixFog(color, ComputeFogFactor(TransformWorldToHClip(hit).z));
                return half4(color, 1.0);
            }
        #endif

        #ifdef _CROWD_CAPS
            // La tapa de un corte (CrowdCutMesh): una cara de verdad, con su normal, así que no hace falta seguir el rayo
            // como en la sección del tajo. En el torso, la sección con órganos (CrowdSectionAlbedo); en un miembro, la del
            // miembro (CrowdLimbSectionAlbedo). Si el corte pasa por la ropa, la franja de fuera es tela del color de su
            // prenda, con una raya de tinta contra la carne. Se seca al gris igual que la sección.
            half4 CrowdCapShade(float2 p, float kind, float2 ring, float3 positionWS, float3 normalWS)
            {
                half ink;
                bool torso = kind > 1.5;
                half3 albedo = torso ? CrowdSectionAlbedo(p, ink) : CrowdLimbSectionAlbedo(p, ink);
                half dry = CrowdSectionDry();
                half3 deathTint = _CrowdDeathTint.a > 0 ? _CrowdDeathTint.rgb : half3(0.27, 0.27, 0.31);
                half luminance = dot(albedo, half3(0.2126, 0.7152, 0.0722));
                albedo = lerp(albedo, deathTint * (0.75 + luminance * 1.6), dry);
                albedo = lerp(albedo, CrowdInkColor, ink);

                if (ring.y > 0.5)
                {
                    float band = torso ? 0.88 : 0.82;
                    if (ring.x > band)
                    {
                        CrowdGreyAmount = dry;
                        CrowdInkAmount = 0;
                        albedo = CrowdAlbedo(CrowdLookUv(float2(ring.y - 1.0, 0.5)));
                    }

                    float seamWidth = max(fwidth(ring.x), 1e-4);
                    half seamInk = (1.0 - CrowdCrisp(abs(ring.x - band) - max(0.016, seamWidth * 0.75), seamWidth)) * 0.9;
                    albedo = lerp(albedo, CrowdInkColor, seamInk);
                }

                float3 tint = _CityShadowTint.a > 0 ? _CityShadowTint.rgb : float3(0.71, 0.64, 0.93);
                float softness = _CityRampSoftness > 0 ? _CityRampSoftness : 0.12;
                Light sun = GetMainLight(TransformWorldToShadowCoord(positionWS));
                float shadow = smoothstep(0.3, 0.7, sun.shadowAttenuation) * sun.distanceAttenuation;
                float lit = smoothstep(-softness * 3.0, softness * 3.0, dot(normalWS, sun.direction) - 0.04) * shadow;
                float3 color = albedo * (sun.color * lit + SampleSH(normalWS) * lerp(tint, 1.0, lit));
                color = MixFog(color, ComputeFogFactor(TransformWorldToHClip(positionWS).z));
                return half4(color, 1.0);
            }
        #endif

            void CrowdVatForwardFragment(
                CrowdVaryings crowdInput
                , FRONT_FACE_TYPE isFrontFace : FRONT_FACE_SEMANTIC
                , out half4 outColor : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
            #endif
            #ifdef _CROWD_SECTION
                , out float outDepth : SV_Depth
            #endif
            )
            {
                Varyings input = crowdInput.base;
                UNITY_SETUP_INSTANCE_ID(input);
                ApplyCrowdFade(input.positionCS);
            #ifdef _WRITE_RENDERING_LAYERS
                outRenderingLayers = EncodeMeshRenderingLayer();
            #endif
            #ifdef _CROWD_SECTION
                // Partido por la guadaña (CrowdRagdoll.Split): recto por el corte y, por el hueco, la sección del cuerpo.
                // Por fuera, la tinta de la Muerte se abre desde ese borde.
                outDepth = input.positionCS.z;
                if (!IS_FRONT_VFACE(isFrontFace, true, false))
                {
                    outColor = CrowdSectionShade(input.positionWS, outDepth);
                    outColor.rgb = min(max(outColor.rgb, 0.0), 16.0);
                    return;
                }
            #endif
            #ifdef _CROWD_CAPS
                if (crowdInput.capCoord.z > 0.5)
                {
                    float3 capNormal = CrowdSafeNormal(input.normalWS);
                    outColor = CrowdCapShade(crowdInput.capCoord.xy, crowdInput.capCoord.z, crowdInput.capRing, input.positionWS,
                        IS_FRONT_VFACE(isFrontFace, true, false) ? capNormal : -capNormal);
                    outColor.rgb = min(max(outColor.rgb, 0.0), 16.0);
                    return;
                }
            #endif

            #ifdef _CROWD_CAPS
                // Desmembrado: la tinta sale de los cortes de cada trozo (ver CrowdCutMesh.AddInkDistances).
                CrowdInkFromCuts = true;
                CrowdInkCutDistance = crowdInput.capCoord.w;
            #endif
                half greyAura = CrowdGreyTouch(crowdInput.inkPositionWS);
            #ifdef _CROWD_DETAIL
                input.normalWS = CrowdDetailNormal(input.uv, input.positionWS, input.normalWS);
            #endif
            #ifdef _CROWD_STYLED
                outColor = CrowdShadeStyled(input);
              #ifdef _WRITE_RENDERING_LAYERS
                outRenderingLayers = EncodeMeshRenderingLayer();
              #endif
            #else
                LitPassFragmentSimple(input, outColor
            #ifdef _WRITE_RENDERING_LAYERS
                    , outRenderingLayers
            #endif
                );
            #endif
            #ifdef _CROWD_DETAIL
                outColor.rgb += CrowdSkyRim(input.uv, input.positionWS, input.normalWS);
            #endif
                outColor.rgb += CrowdMoonRim(input.positionWS, CrowdSafeNormal(input.normalWS));
                outColor.rgb += CrowdGreyAuraColor * greyAura + CrowdCutGlint;
                outColor.rgb = min(max(outColor.rgb, 0.0), 16.0); // Un solo píxel roto (NaN) lo haría el bloom una bola de luz.
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma multi_compile_local_vertex _ _SKINNED _CROWD_BONES _CROWD_POSE
            #pragma vertex CrowdVatShadowVertex
            #pragma fragment CrowdVatShadowFragment

            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "CrowdVatInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"

            // URP mete el cuerpo hacia dentro por su normal tanto como mide un punto del mapa de sombras. Lejos eso es
            // más que un brazo o una pierna: la malla se da la vuelta y la sombra aparece y desaparece al andar. Aquí solo
            // se mete un poco y el resto del margen va en la dirección de la luz, que no cambia la silueta.
            float4 CrowdShadowPosition(float3 positionOS, float3 normalOS)
            {
                const float maxInset = 0.008;
                float3 positionWS = TransformObjectToWorld(positionOS);
                float3 normalWS = TransformObjectToWorldNormal(normalOS);
                float wanted = (1.0 - saturate(dot(_LightDirection, normalWS))) * -_ShadowBias.y;
                float inset = min(wanted, maxInset);
                positionWS += _LightDirection * (_ShadowBias.x - (wanted - inset)) - normalWS * inset;
                return ApplyShadowClamping(TransformWorldToHClip(positionWS));
            }

            Varyings CrowdVatShadowVertex(Attributes input CROWD_SKIN_INPUT)
            {
                CROWD_SETUP_SKIN();
                UNITY_SETUP_INSTANCE_ID(input);
                ApplyVertexAnimation(input.texcoord, input.positionOS.xyz, input.normalOS);
                ApplyCrowdJolts(input.positionOS.xyz);
                Varyings output = ShadowPassVertex(input);
            #if !_CASTING_PUNCTUAL_LIGHT_SHADOW
                output.positionCS = CrowdShadowPosition(input.positionOS.xyz, input.normalOS);
            #endif
                return output;
            }

            half4 CrowdVatShadowFragment(Varyings input) : SV_TARGET
            {
                UNITY_SETUP_INSTANCE_ID(input);
                ApplyCrowdFade(input.positionCS);
                return ShadowPassFragment(input);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma multi_compile_local_vertex _ _SKINNED _CROWD_BONES _CROWD_POSE
            #pragma vertex CrowdVatDepthVertex
            #pragma fragment CrowdVatDepthFragment

            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "CrowdVatInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"

            Varyings CrowdVatDepthVertex(Attributes input CROWD_SKIN_INPUT)
            {
                CROWD_SETUP_SKIN();
                UNITY_SETUP_INSTANCE_ID(input);
                ApplyVertexAnimationPosition(input.texcoord, input.position.xyz);
                ApplyCrowdJolts(input.position.xyz);
                return DepthOnlyVertex(input);
            }

            half CrowdVatDepthFragment(Varyings input) : SV_TARGET
            {
                UNITY_SETUP_INSTANCE_ID(input);
                ApplyCrowdFade(input.positionCS);
                return DepthOnlyFragment(input);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma multi_compile_local_vertex _ _SKINNED _CROWD_BONES _CROWD_POSE
            #pragma vertex CrowdVatDepthNormalsVertex
            #pragma fragment CrowdVatDepthNormalsFragment

            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "CrowdVatInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/SimpleLitDepthNormalsPass.hlsl"

            Varyings CrowdVatDepthNormalsVertex(Attributes input CROWD_SKIN_INPUT)
            {
                CROWD_SETUP_SKIN();
                UNITY_SETUP_INSTANCE_ID(input);
                ApplyVertexAnimation(input.texcoord, input.positionOS.xyz, input.normal);
                ApplyCrowdJolts(input.positionOS.xyz);
                return DepthNormalsVertex(input);
            }

            void CrowdVatDepthNormalsFragment(
                Varyings input
                , out half4 outNormalWS : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                ApplyCrowdFade(input.positionCS);
                DepthNormalsFragment(input, outNormalWS
            #ifdef _WRITE_RENDERING_LAYERS
                    , outRenderingLayers
            #endif
                );
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
