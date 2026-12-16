#!/bin/bash
# Une el cuerpo de cada shader con los pases comunes.
cd "$(dirname "$0")/City"
aux() { # nombre lightmode estado vertice fragmento cull
cat <<P
        Pass
        {
            Name "$1"
            Tags { "LightMode" = "$1" }
            $2
            Cull $5
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex $3
            #pragma fragment $4
            #pragma multi_compile_instancing
            ENDHLSL
        }
P
}
# Tras editar City/*.body o *.hlsl, ejecutar este script: escribe los .shader en Assets.
for n in StreetGround:Back StreetGroundToon:Back Facade:Back FacadeToon:Back Foliage:Off Glow:Back PropToon:Back Bird:Off; do
f=${n%%:*}; c=${n##*:}
# Los que tienen recortes usan el alfa como cobertura de MSAA.
case $f in Facade|FacadeToon|Foliage) a="AlphaToMask On";; *) a="";; esac
{ cat $f.body; cat <<P
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull $c
            $a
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

P
aux ShadowCaster "ZWrite On ZTest LEqual ColorMask 0" CityShadowVertex CityDepthFragment $c; echo
aux DepthOnly "ZWrite On ColorMask R" CityVertex CityDepthFragment $c; echo
aux DepthNormals "ZWrite On" CityVertex CityDepthNormalsFragment $c
echo "    }"; echo "}"; } > $f.shader; done
D=../../../Assets/_Project/Shaders/City; mkdir -p $D; cp *.shader *.hlsl $D/
