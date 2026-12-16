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
        _AnimPhase("Animation Phase (por instancia)", Float) = 0
        _Fade("Fade (por instancia)", Range(0, 1)) = 1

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

            Varyings CrowdVatForwardVertex(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                ApplyVertexAnimation(input.texcoord, input.positionOS.xyz, input.normalOS);
            #ifndef _SKINNED
                input.texcoord = input.staticLightmapUV; // La UV1: coordenadas del atlas.
            #endif
                return LitPassVertexSimple(input);
            }

            void CrowdVatForwardFragment(
                Varyings input
                , out half4 outColor : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                ApplyCrowdFade(input.positionCS);
            #ifdef _CROWD_DETAIL
                input.normalWS = CrowdDetailNormal(input.uv, input.positionWS, input.normalWS);
            #endif
                LitPassFragmentSimple(input, outColor
            #ifdef _WRITE_RENDERING_LAYERS
                    , outRenderingLayers
            #endif
                );
            #ifdef _CROWD_DETAIL
                outColor.rgb += CrowdSkyRim(input.uv, input.positionWS, input.normalWS);
            #endif
                outColor.rgb += CrowdMoonRim(input.positionWS, normalize(input.normalWS));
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

            Varyings CrowdVatShadowVertex(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                ApplyVertexAnimation(input.texcoord, input.positionOS.xyz, input.normalOS);
                return ShadowPassVertex(input);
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
