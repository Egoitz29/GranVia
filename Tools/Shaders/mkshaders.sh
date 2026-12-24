#!/bin/bash
# Une el cuerpo de cada shader (City/*.body) con los pases comunes y lo lleva a Assets, junto con los .hlsl y el cielo.
#
#   mkshaders.sh                  solo compara: dice si lo de Assets es lo que sale de aqui. No escribe nada.
#   mkshaders.sh Facade Bird      escribe esos (sin extension). Se para si el de Assets es mas nuevo que su fuente.
#   mkshaders.sh --pisar Facade   lo escribe aunque el de Assets sea mas nuevo: lo que solo este alli se pierde.
#
# Tras editar un City/*.body o *.hlsl, ejecutarlo con su nombre. Si alguien cambio el .shader de Assets a mano, pasar
# antes ese cambio a su fuente. O escribe todos los pedidos o, si algo no cuadra, ninguno.
set -euo pipefail
cd "$(dirname "$0")/City"
D=../../../Assets/_Project/Shaders/City
[ -d "$D" ] || { echo "No encuentro $D"; exit 2; }

aux() { # nombre estado vertice fragmento cull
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

shader() { # nombre cull
local c=$2 a=""
# Las fachadas tienen recortes: usan el alfa como cobertura de MSAA.
case $1 in Facade) a="AlphaToMask On";; esac
cat "$1.body"; cat <<P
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
echo "    }"; echo "}"
}

force=0; asked=" "
for x in "$@"; do
  case $x in
    --pisar) force=1;;
    -*) echo "No conozco $x (mira el principio de este script)"; exit 2;;
    *) x=${x##*/}; asked="$asked${x%%.*} ";;
  esac
done
[ $force = 0 ] || [ "$asked" != " " ] || { echo "--pisar necesita el nombre de lo que se quiere pisar"; exit 2; }

# Primero todo aparte, con los finales de linea que ya tenga el de Assets (o, si no existe, los de su fuente).
t=$(mktemp -d); trap 'rm -rf "$t"' EXIT
known=" "; todo=(); differ=0; stop=0
make_one() { # archivo fuente cull ("" = se copia tal cual)
  local f=$1 source=$2 cull=$3 name=${1%%.*} model="$D/$1"
  known="$known$name "
  [ -f "$model" ] || model=$source
  if [ -n "$cull" ]; then shader "$name" "$cull"; else cat "$source"; fi | tr -d '\r' > "$t/$f"
  if [ "$(head -n 1 "$model" | tr -cd '\r' | wc -c)" -gt 0 ]; then sed 's/$/\r/' "$t/$f" > "$t/crlf"; mv "$t/crlf" "$t/$f"; fi
  if cmp -s "$t/$f" "$D/$f"; then echo "  igual     $f"; return; fi
  differ=$((differ+1))
  local what="no esta en Assets"
  if [ -f "$D/$f" ]; then
    what="$(diff "$D/$f" "$t/$f" | grep -c '^<' || true) lineas de Assets se perderian"
    [ "$D/$f" -nt "$source" ] && what="$what; el de Assets es MAS NUEVO que $source"
  fi
  echo "  DISTINTO  $f: $what"
  case "$asked" in *" $name "*) ;; *) return;; esac
  if [ -f "$D/$f" ] && [ "$D/$f" -nt "$source" ] && [ $force = 0 ]; then stop=1; else todo+=("$f"); fi
}
for n in StreetGround:Back Facade:Back Foliage:Back Glow:Back Bird:Off Prop:Back; do make_one "${n%%:*}.shader" "${n%%:*}.body" "${n##*:}"; done
make_one CitySky.shader CitySky.shader ""
for f in *.hlsl; do make_one "$f" "$f" ""; done

for n in $asked; do case "$known" in *" $n "*) ;; *) echo "No hay fuente de $n"; stop=1;; esac; done
if [ $stop = 1 ]; then
  echo "PARADO: no se ha escrito nada. Pasa a la fuente lo que solo este en Assets o, para perderlo, usa --pisar."; exit 1
fi
if [ "$asked" = " " ]; then
  [ $differ = 0 ] && { echo "Assets es justo lo que sale de aqui."; exit 0; }
  echo "PARADO: no se ha escrito nada. Para escribir, di cuales: mkshaders.sh NOMBRE..."; exit 1
fi
for f in ${todo[@]+"${todo[@]}"}; do
  cp "$t/$f" "$D/$f"
  if [ -f "${f%.shader}.body" ]; then cp "$t/$f" "$f"; fi # La copia de aqui, que git no guarda.
  echo "Escrito: $f"
done
