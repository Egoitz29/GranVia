// Copas de los árboles (Tools/Blender/City/landmarks.py): volúmenes redondeados y facetados con el color del atlas de
// paleta, como el resto de piezas de estilo.py. Se mecen con el viento, dejan pasar algo de sol, y al morir la
// ciudad se secan y caen volumen a volumen: cada uno se encoge hacia su centro y deja ver las ramas.
// Color de vértice: r = oclusión, g = orden en que cae su volumen (lo alto cae lo último; por encima de _Shed no
// cae), b = viento, a = distancia al centro de su volumen / 4 m. La normal de la malla apunta desde ese centro:
// con ella y la distancia se sabe dónde está el centro. La luz se facetea con las derivadas de la posición.
Shader "GranVia/City/Foliage"
{
    Properties
    {
        [MainTexture] [NoScaleOffset] _BaseMap("Paleta", 2D) = "white" {}
        _Tint("Tono", Color) = (1, 1, 1, 1)
        _DryTint("Tono seco", Color) = (0.79, 0.47, 0.24, 1)
        _Facets("Facetas (0 = redondo)", Range(0, 1)) = 0.75
        _InkRim("Borde de tinta", Range(0, 1)) = 0.3
        _Wind("Viento", Range(0, 1)) = 0.3
        _Shed("Cuántos volúmenes caen", Range(0, 1)) = 0.85
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _Tint, _DryTint;
            float _Facets, _InkRim, _Wind, _Shed;
        CBUFFER_END
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        #include "CityCore.hlsl"

        void FoliageVertex(inout CityVaryings o)
        {
            float3 root = float3(UNITY_MATRIX_M._m03, UNITY_MATRIX_M._m13, UNITY_MATRIX_M._m23);
            float scale = length(float3(UNITY_MATRIX_M._m00, UNITY_MATRIX_M._m10, UNITY_MATRIX_M._m20));
            float3 normal = normalize(o.normalWS);
            float3 center = o.positionWS - normal * o.color.a * 4.0 * scale;
            float order = o.color.g;

            // Cae: se encoge hacia su centro y baja un poco. Cada volumen a su hora (g) y en un rato corto.
            float dead = 1 - _CityAlive;
            float reach = dead * _Shed * smoothstep(0.1, 1.0, dead) * step(0.01, _Shed);
            float fall = saturate((reach - order) / 0.06 + 1);
            float keep = 1 - fall;
            o.positionWS = lerp(center, o.positionWS, keep) - float3(0, 1.2 * fall * keep, 0);

            // Viento: el volumen entero se mece (con su fase) y se deforma un poco.
            float sway = o.color.b * _Wind * keep;
            float t = _Time.y;
            float gust = 0.6 + 0.4 * sin(t * 0.37 + root.x * 0.05);
            float phase = order * 17.0 + root.x + root.z;
            o.positionWS.x += sway * gust * (sin(t * 1.3 + phase) * 0.22 + sin(t * 3.9 + phase + o.positionWS.y) * 0.05);
            o.positionWS.z += sway * gust * (cos(t * 1.1 + phase * 0.7) * 0.18 + cos(t * 3.4 + phase) * 0.05);
            o.positionWS.y += sway * gust * sin(t * 2.7 + phase) * 0.05;

            // Cada árbol, un verde algo distinto.
            o.uv1 = float4(CityHash(root.xz * 0.37), CityHash(root.zx * 0.71 + 3.0), fall, 0);
        }
        #define CITY_VERTEX(o) FoliageVertex(o)
        #include "CityPasses.hlsl"

        float4 CityForwardFragment(CityVaryings input) : SV_Target
        {
            UNITY_SETUP_INSTANCE_ID(input);
            float3 smoothN = normalize(input.normalWS);
            float3 facetN = normalize(cross(ddy(input.positionWS), ddx(input.positionWS)));
            facetN *= dot(facetN, smoothN) < 0 ? -1 : 1;
            float3 normalWS = normalize(lerp(smoothN, facetN, _Facets));

            float3 cell = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb;
            float3 albedo = cell * _Tint.rgb * lerp(0.9, 1.1, input.uv1.x) * lerp(float3(1, 1, 1), float3(1.08, 1.03, 0.86), input.uv1.y * 0.6);
            // Se seca antes de caer: lo que va a caer antes, antes amarillea.
            float dry = saturate((1 - _CityAlive) * 1.7 - 0.45 * input.color.g + input.uv1.z);
            albedo = lerp(albedo, dot(albedo, float3(0.35, 0.5, 0.15)) * 2.2 * _DryTint.rgb, dry * 0.85);

            SurfaceData surface = (SurfaceData)0;
            surface.albedo = albedo;
            surface.smoothness = 0.15;
            surface.occlusion = input.color.r;
            surface.alpha = 1;
            surface.normalTS = float3(0, 0, 1);

            // Contraluz: el sol atraviesa los bordes de la copa.
            Light sun = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
            float3 V = GetWorldSpaceNormalizeViewDir(input.positionWS);
            float through = pow(saturate(dot(V, -sun.direction)), 4) * pow(1 - saturate(dot(smoothN, V)), 2);
            surface.emission = albedo * float3(1.0, 1.1, 0.5) * sun.color * through * 0.6 * sun.shadowAttenuation;
            return CityShadeStyled(input, normalWS, surface, _InkRim);
        }
        ENDHLSL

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
