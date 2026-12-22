// Modelos hechos con Tools/Blender/estilo.py (mobiliario, edificios singulares, árboles...). Color del atlas de
// paleta (Assets/_Project/Art/Estilo/Paleta.png): cada cara apunta a una celda y la v dentro de la celda da el
// degradado suave de abajo arriba. El alfa de la celda dice el acabado: hasta 0,5 = no metal con
// suavidad 2a; más de 0,5 = metal con suavidad 2(a - 0,5).
// Color de vértice: r = oclusión horneada, g = luz propia (se enciende de noche), b = libre (viento, en árboles).
// Contorno de tinta opcional (casco invertido): solo en lo que es de la Muerte; en la ciudad va a 0.
Shader "GranVia/City/Prop"
{
    Properties
    {
        [MainTexture] _BaseMap("Paleta", 2D) = "white" {}
        [MainColor] _BaseColor("Tinte", Color) = (1, 1, 1, 1)
        _InkRim("Borde de tinta", Range(0, 1)) = 0.35
        _SunSoftness("Suavidad del sol (x la de la ciudad; la gente, 3)", Range(1, 4)) = 1
        _FaceTone("Tono por cara", Range(0, 1)) = 0
        _GlowColor("Luz propia", Color) = (1, 0.72, 0.42, 1)
        _DayGlow("Luz propia de día", Float) = 0
        _NightGlow("Luz propia de noche", Float) = 4
        _OutlineWidth("Contorno (cm a 10 m; 1 = casi 1 px a 1080p)", Range(0, 8)) = 0
        _OutlineColor("Color del contorno", Color) = (0.09, 0.065, 0.07, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST, _BaseColor, _GlowColor, _OutlineColor;
            float _InkRim, _DayGlow, _NightGlow, _OutlineWidth, _SunSoftness, _FaceTone;
        CBUFFER_END
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        #include "CityCore.hlsl"
        #include "CityPasses.hlsl"

        float4 CityForwardFragment(CityVaryings input) : SV_Target
        {
            UNITY_SETUP_INSTANCE_ID(input);
            float4 cell = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
            float metal = step(0.502, cell.a);
            SurfaceData surface = (SurfaceData)0;
            float3 normalWS = normalize(input.normalWS);
            surface.albedo = cell.rgb * _BaseColor.rgb * lerp(1.0, CityFaceTone(normalWS), _FaceTone);
            // En la calle, el metal es un color plano con brillo, no un espejo: de metal entero, el latón se veía negro.
            surface.metallic = metal * lerp(1.0, 0.3, _FaceTone);
            surface.smoothness = metal > 0 ? 2.0 * (cell.a - 0.5) : 2.0 * cell.a;
            surface.occlusion = input.color.r;
            surface.alpha = 1;
            surface.normalTS = float3(0, 0, 1);
            surface.emission = surface.albedo * _GlowColor.rgb * input.color.g * lerp(_DayGlow, _NightGlow, _CityNight);
            return CityShadeStyled(input, normalWS, surface, _InkRim, _SunSoftness);
        }

        // Casco invertido: la malla, inflada por la normal y vista por detrás, de color tinta. El grosor se
        // da en cm a 10 m y crece con la distancia hasta un tope, para que de lejos no se coma el objeto.
        // Si la malla trae en la tangente (w = 2) la normal suavizada por posición (la pone ContornoModelImporter
        // en la mano y las armas), el casco se infla con ella y no se abre en las aristas vivas.
        struct OutlineAttributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float4 tangentOS : TANGENT;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct OutlineVaryings
        {
            float4 positionCS : SV_POSITION;
            float fogFactor : TEXCOORD0;
        };

        OutlineVaryings OutlineVertex(OutlineAttributes input)
        {
            OutlineVaryings output = (OutlineVaryings)0;
            UNITY_SETUP_INSTANCE_ID(input);
            if (_OutlineWidth <= 0)
            {
                output.positionCS = float4(0, 0, -2, 1); // Sin contorno: fuera del volumen de recorte.
                return output;
            }

            float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
            float3 normalOS = input.tangentOS.w > 1.5 ? input.tangentOS.xyz : input.normalOS;
            float3 normalWS = TransformObjectToWorldNormal(normalOS);
            float distance = length(GetCameraPositionWS() - positionWS);
            float width = _OutlineWidth * 0.001 * clamp(distance, 0.5, 25.0);
            positionWS += normalWS * width;
            output.positionCS = TransformWorldToHClip(positionWS);
            output.fogFactor = ComputeFogFactor(output.positionCS.z);
            return output;
        }

        float4 OutlineFragment(OutlineVaryings input) : SV_Target
        {
            return float4(MixFog(_OutlineColor.rgb, input.fogFactor), 1);
        }
        ENDHLSL

        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            ZWrite On
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex OutlineVertex
            #pragma fragment OutlineFragment
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Back
            
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex CityVertex
            #pragma fragment CityForwardFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #pragma multi_compile_instancing
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            Cull Back
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex CityShadowVertex
            #pragma fragment CityDepthFragment
            #pragma multi_compile_instancing
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            Cull Back
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex CityVertex
            #pragma fragment CityDepthFragment
            #pragma multi_compile_instancing
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Back
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex CityVertex
            #pragma fragment CityDepthNormalsFragment
            #pragma multi_compile_instancing
            ENDHLSL
        }
    }
}
