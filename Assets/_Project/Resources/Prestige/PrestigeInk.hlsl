// La tinta de la página de prestigio (PrestigeStage.shader): lo que comparten el pergamino y el arma que lleva encima.
#ifndef PRESTIGE_INK
#define PRESTIGE_INK

#include "UnityCG.cginc"

sampler2D _MainTex; // El arma, con su hueco transparente.
sampler2D _SoftTex; // Lo mismo a la mitad, con sus copias cada vez más pequeñas: borroso.
float4 _Sheet; // xy: medio tamaño de la página, en puntos; z: píxeles por punto; w: el radio de las esquinas.
float4 _SheetFace; // rgb: el color del pergamino; a: lo que se ve todo.
float4 _SheetRim; // rgb: el color del borde; a: lo que se ve.
float4 _SheetEdge; // a: cuánto tiene ya de página, con el borde tostado y su filete; 0, una ficha del dial.
float4 _Spot; // xy: el centro del arma en la página, en puntos; z: puntos por unidad; w: el tiempo.
float4 _Area; // xy: medio ancho y medio alto de la imagen del arma, en unidades; zw: los de lo que se puede inundar.
float4 _Stain; // x: la mancha de alrededor del arma; y: la inundación; z: lo que ya ha despejado el tajo; w: cuánto se separan las dos mitades.
float4 _Cut; // xy: el centro del arco del tajo, en unidades desde el del arma; z: su radio.
float4 _Swing; // El tajo. x: hacia dónde mira su lomo, desde arriba y en el sentido del reloj; y: medio arco, en radianes; z: cuánto lleva dado; w: cuánto se ha deshecho.
float4 _Cover; // x: hasta qué altura la cubre la tinta; y: hasta dónde ha llegado el color; z: de icono (0) a arma (1); w: lo que se levanta de la página.

static const float3 InkColor = float3(0.090, 0.067, 0.071);
static const float3 InkSoft = float3(0.215, 0.175, 0.285);
static const float3 VioletColor = float3(0.678, 0.541, 1.000);

struct Attributes
{
    float4 vertex : POSITION;
    float2 place : TEXCOORD0;
};

struct Varyings
{
    float4 position : SV_POSITION;
    float2 place : TEXCOORD0;
};

Varyings Vert(Attributes input)
{
    Varyings output;
    output.position = UnityObjectToClipPos(input.vertex);
    output.place = input.place;
    return output;
}

float Hash(float2 p)
{
    float3 q = frac(p.xyx * 0.1031);
    q += dot(q, q.yzx + 33.33);
    return frac((q.x + q.y) * q.z);
}

float Noise(float2 p)
{
    float2 c = floor(p), f = p - c;
    f = f * f * (3 - 2 * f);
    return lerp(lerp(Hash(c), Hash(c + float2(1, 0)), f.x), lerp(Hash(c + float2(0, 1)), Hash(c + 1), f.x), f.y);
}

// Un borde limpio, de un par de píxeles.
float Step(float distance)
{
    return saturate(distance * _Spot.z * _Sheet.z * 0.6 + 0.5);
}

// El borde deshilachado de la tinta, de -0.5 a 0.5. Lo fino cambia doce veces por segundo, como dibujado a mano fotograma a fotograma.
float Ragged(float2 q)
{
    float beat = floor(_Spot.w * 12) * 3.7;
    return Noise(q * 2.7 + 5.2) * 0.50 + Noise(q * 6.9 + 1.7) * 0.28 + Noise(q * 17 + beat) * 0.22 - 0.5;
}

float4 Weapon(float2 q)
{
    return tex2Dlod(_MainTex, float4(q / _Area.xy * 0.5 + 0.5, 0, 0));
}

// Lo que tapa el arma por ahí. Con cada nivel, el doble de difuminada.
float Blurred(float2 q, float level)
{
    return tex2Dlod(_SoftTex, float4(q / _Area.xy * 0.5 + 0.5, 0, level)).a;
}

// La tinta que hay en el papel, de 0 a 1. fringe: el filo violeta por el que se retira.
float Inked(float2 q, float ragged, out float fringe)
{
    fringe = 0;
    float ink = 0;
    if (_Stain.x > 0.001) // Empapa el papel alrededor del arma, siguiendo su forma.
    {
        float near = Blurred(q, 2);
        [unroll]
        for (int i = 0; i < 24; i++) // Cuánta arma hay alrededor, en un disco: así el borde sale redondo, como el de un líquido.
        {
            float turn = i * 2.3999632;
            near += Blurred(q + 0.18 * sqrt((i + 1) / 24.0) * float2(cos(turn), sin(turn)), 3.5);
        }

        near = 1 - exp(-0.30 * near); // Lo fino mancha casi como lo ancho.
        float soft = Noise(q * 3.3 + 8.1) * 0.6 + Noise(q * 8.3 + 2.9) * 0.4 - 0.5;
        float wet = near + 0.50 * soft * saturate(5 * near) - lerp(1.30, 0.22, _Stain.x);
        ink = saturate(wet / max(fwidth(wet), 1e-4) + 0.5);
    }

    if (_Stain.y > 0.001)
    {
        float2 e = abs(q) - _Area.zw;
        float box = length(max(e, 0)) + min(max(e.x, e.y), 0);
        float away = length(q * float2(0.72, 1.45));
        ink = max(ink, Step(_Stain.y * 2.4 - away + 0.70 * ragged) * Step(-box - 0.10 + 0.17 * ragged));
    }

    if (_Stain.z > 0.001)
    {
        float front = abs(length(q - _Cut.xy) - _Cut.z) - _Stain.z + 0.30 * ragged;
        fringe = ink * Step(front) * Step(0.022 - front);
        ink *= Step(front);
    }

    return ink;
}

#endif
