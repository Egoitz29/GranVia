// Peatón animado en GPU mediante Vertex Animation Textures, compatible con Entities Graphics.
// Reutiliza los pases de URP Simple Lit (iluminación, sombras, profundidad y normales para SSAO);
// La palabra clave _SKINNED lo usa con mallas con huesos (ragdolls), para que se vean igual que los demás.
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
        [HideInInspector] _InkInside("Partido por la guadaña: las caras de dentro son tinta (con Cull 0)", Float) = 0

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
            #pragma shader_feature_local_vertex _SKINNED
            #pragma vertex CrowdVatForwardVertex
            #pragma fragment CrowdVatForwardFragment

            #pragma shader_feature_local_fragment _CROWD_DETAIL
            #pragma shader_feature_local_fragment _CROWD_STYLED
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

                float3 normalWS = normalize(input.normalWS);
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

            Varyings CrowdVatForwardVertex(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                ApplyVertexAnimation(input.texcoord, input.positionOS.xyz, input.normalOS);
            #ifndef _SKINNED
                input.texcoord = input.staticLightmapUV; // La UV1: coordenadas del atlas.
            #endif
                input.texcoord = CrowdLookUv(input.texcoord);
                return LitPassVertexSimple(input);
            }

            void CrowdVatForwardFragment(
                Varyings input
                , FRONT_FACE_TYPE isFrontFace : FRONT_FACE_SEMANTIC
                , out half4 outColor : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                ApplyCrowdFade(input.positionCS);
            #ifdef _WRITE_RENDERING_LAYERS
                outRenderingLayers = EncodeMeshRenderingLayer();
            #endif
                // Partido por la guadaña (CrowdRagdoll.Split): por el corte se ven las caras de dentro, y son tinta lisa
                // con un velo violeta, sin luz. Por fuera, la tinta de la Muerte se abre desde ese borde.
                if (_InkInside > 0.5 && !IS_FRONT_VFACE(isFrontFace, true, false))
                {
                    outColor = half4(CrowdInkColor + CrowdGreyAuraColor * 0.025, 1.0);
                    return;
                }

                half greyAura = CrowdGreyTouch(input.positionWS);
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
                outColor.rgb += CrowdMoonRim(input.positionWS, normalize(input.normalWS));
                outColor.rgb += CrowdGreyAuraColor * greyAura + CrowdCutGlint;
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
            #pragma shader_feature_local_vertex _SKINNED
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

            Varyings CrowdVatShadowVertex(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                ApplyVertexAnimation(input.texcoord, input.positionOS.xyz, input.normalOS);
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
            #pragma shader_feature_local_vertex _SKINNED
            #pragma vertex CrowdVatDepthVertex
            #pragma fragment CrowdVatDepthFragment

            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "CrowdVatInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"

            Varyings CrowdVatDepthVertex(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                ApplyVertexAnimationPosition(input.texcoord, input.position.xyz);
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
            #pragma shader_feature_local_vertex _SKINNED
            #pragma vertex CrowdVatDepthNormalsVertex
            #pragma fragment CrowdVatDepthNormalsFragment

            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "CrowdVatInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/SimpleLitDepthNormalsPass.hlsl"

            Varyings CrowdVatDepthNormalsVertex(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                ApplyVertexAnimation(input.texcoord, input.positionOS.xyz, input.normal);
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
