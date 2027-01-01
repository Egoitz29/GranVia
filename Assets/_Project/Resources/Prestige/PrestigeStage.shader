// La página del menú de prestigio (PrestigeStage.cs): el arma, pintada aparte con colores planos, y el pergamino en el que la tinta la cambia.
// No pasa por URP ni por ninguna cámara: todo lo que necesita se lo da el código. Los colores van tal cual se ven (en gamma), como en el resto de
// la interfaz (TreeQuad.shader).
Shader "GranVia/Prestige/PrestigeStage"
{
    Properties
    {
        [HideInInspector] _MainTex("", 2D) = "black" {}
        [HideInInspector] _SoftTex("", 2D) = "black" {}
        [HideInInspector] _GlyphTex("", 2D) = "black" {}
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "PreviewType" = "Plane" }

        Pass // 0: las piezas del arma, en su propia imagen.
        {
            Name "Arma"
            ZWrite On
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            float4x4 _StageVP;
            float4x4 _Object;
            float4 _StageEye;
            float4 _Look; // x: color de la submalla; y: cuánto luce lo violeta; z: lo que le queda del fogonazo de brotar.
            float4 _ToneColor[24]; // rgb: color; a: brillo.
            float4 _ToneGlow[24]; // rgb: color de lo que luce; a: 1 si luce.

            static const float3 KeyFrom = float3(-0.3988, 0.7026, 0.5894);

            struct Attributes
            {
                float3 position : POSITION;
                float3 normal : NORMAL;
                float4 color : COLOR;
            };

            struct Varyings
            {
                float4 clip : SV_POSITION;
                float3 spot : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float open : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.spot = mul(_Object, float4(input.position, 1)).xyz;
                output.clip = mul(_StageVP, float4(output.spot, 1));
                output.normal = mul((float3x3)_Object, input.normal);
                output.open = input.color.g;
                return output;
            }

            // Como en la mano: un color liso por material, con la sombra hacia el lila y un paso de luz ancho, distinto en cada cara.
            float4 Frag(Varyings input) : SV_Target
            {
                float3 n = normalize(input.normal);
                float3 v = normalize(_StageEye.xyz - input.spot);
                int tone = (int)_Look.x;
                float4 base = _ToneColor[tone], glow = _ToneGlow[tone];
                float light = smoothstep(-0.25, 0.95, dot(n, KeyFrom)) * 0.80 + 0.20 * saturate(0.5 + 0.5 * n.y);
                float3 color = base.rgb * lerp(float3(0.56, 0.51, 0.70), float3(1.34, 1.28, 1.18), light);
                float shine = smoothstep(0.62, 0.92, dot(reflect(-v, n), KeyFrom));
                color += shine * base.a * float3(0.42, 0.41, 0.46);
                color *= lerp(0.66, 1, saturate(input.open));
                float3 lit = lerp(glow.rgb * (0.90 + 0.10 * light), 1, saturate(0.30 * (_Look.y - 1)));
                color = lerp(color, lit, glow.a);
                color = lerp(color, float3(0.80, 0.68, 1.00), saturate(_Look.z));
                return float4(saturate(color), 1);
            }
            ENDHLSL
        }

        Pass // 1: la página, con la sombra del arma y la tinta que se derrama en ella.
        {
            Name "Pagina"
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off

            CGPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include_with_pragmas "PrestigeInk.hlsl"

            float4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.place; // En puntos, desde el centro de la página y con la Y hacia arriba.
                float2 e = abs(p) - _Sheet.xy + _Sheet.w;
                float inside = _Sheet.w - length(max(e, 0)) - min(max(e.x, e.y), 0);
                float cover = saturate(inside * _Sheet.z + 0.5);
                if (cover <= 0)
                {
                    return 0;
                }

                // Pergamino, como la ficha del árbol: grano, el borde tostado y su filete.
                float worn = Noise(p * 0.021 + 3.1) * 0.5 + Noise(p * 0.063) * 0.3 + Noise(p * 0.21) * 0.2;
                float shade = 1 + 0.10 * (worn - 0.5);
                shade *= 1 + 0.035 * (Noise(p * float2(0.42, 1.9)) - 0.5);
                shade *= 1 - 0.20 * _SheetEdge.a * pow(saturate(1 - inside / (46 + 40 * (worn - 0.5))), 2);
                shade *= 1 - 0.42 * _SheetEdge.a * saturate(1 - abs(inside - 15) * _Sheet.z / 0.9);
                float3 color = _SheetFace.rgb * shade;

                float2 q = (p - _Spot.xy) / _Spot.z;
                float shadow = Blurred(q - _Cover.w * float2(0.050, -0.078), 0.5) * saturate(_Cover.w) * 0.30;
                color = lerp(color, color * float3(0.46, 0.38, 0.42), shadow);

                float fringe;
                float ink = Inked(q, Ragged(q), fringe);
                color = lerp(color, InkColor + 0.030 * (worn - 0.5), ink);
                color = lerp(color, VioletColor, fringe);

                color = lerp(color, _SheetRim.rgb, _SheetRim.a * saturate((4.2 - inside) * _Sheet.z + 0.5));
                float alpha = cover * _SheetFace.a;
                return float4(color * alpha, alpha);
            }
            ENDCG
        }

        Pass // 2: el arma sobre la página, con su contorno: el icono que se vuelve arma, la tinta que la cubre y el tajo que la destapa.
        {
            Name "Tinta"
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off

            CGPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include_with_pragmas "PrestigeInk.hlsl"

            sampler2D _GlyphTex;
            float4 _GlyphCell; // xy: su casilla en el atlas; zw: lo que mide.
            float4 _GlyphSize; // x: medio lado del icono, en unidades; y: el contorno, en unidades; z: cuánto luce lo violeta a través de la tinta.

            float4 Frag(Varyings input) : SV_Target
            {
                float2 q = (input.place - _Spot.xy) / _Spot.z;
                float2 away = q - _Cut.xy;
                float aside = length(away) - _Cut.z;
                q -= normalize(float2(away.y, -away.x)) * (aside > 0 ? _Stain.w : -_Stain.w); // Partida en dos.

                float4 here = Weapon(q);
                float solid = here.a, outer = here.a;
                float wide = _GlyphSize.y;
                [unroll]
                for (int i = 0; i < 12; i++)
                {
                    float angle = i * 0.5235988;
                    outer = max(outer, Weapon(q + wide * float2(cos(angle), sin(angle))).a);
                }

                float ragged = Ragged(q);
                float morph = _Cover.z;
                if (morph < 1) // La tinta del icono se encoge, se junta y se vuelve la del arma.
                {
                    float melt = sin(3.14159 * morph);
                    float2 g = q / _GlyphSize.x * 0.5 + 0.5;
                    float glyph = 0;
                    if (all(g > 0.01) && all(g < 0.99))
                    {
                        glyph = tex2Dlod(_GlyphTex, float4(_GlyphCell.xy + g * _GlyphCell.zw, 0, 2.2 * melt)).a;
                    }

                    float field = lerp(glyph, lerp(here.a, Blurred(q, 3 * melt), saturate(4 * melt)), morph) + melt * (0.30 + 0.16 * ragged); // A medio camino, las dos formas juntas.
                    float shape = saturate((field - 0.5) / max(fwidth(field), 1e-4) + 0.5);
                    outer = lerp(shape, outer, smoothstep(0.82, 1, morph));
                }

                if (outer <= 0.002)
                {
                    return 0;
                }

                float fringe;
                float night = Inked(q, ragged, fringe); // Con la página inundada, el arma se queda en sus líneas violetas.
                float3 plain = here.rgb / max(solid, 0.004);
                float covered = max(Step(_Cover.x - q.y + 0.40 * ragged), 1 - Step(_Cover.y * 3.9 - 1.95 - q.x + 0.55 * ragged));
                covered *= Step(abs(aside) - _Stain.z + 0.30 * ragged);

                float value = dot(plain, float3(0.35, 0.45, 0.20));
                float3 wet = lerp(InkColor, InkSoft, smoothstep(0.16, 0.70, value) * smoothstep(0.55, 1, morph));
                float own = smoothstep(0.10, 0.26, plain.b - max(plain.r, plain.g)) * _GlyphSize.z;
                wet = lerp(wet, plain, own);
                if (night > 0.001)
                {
                    float2 dx = float2(0.0045, 0), dy = float2(0, 0.0045);
                    float3 grey = float3(0.35, 0.45, 0.20);
                    float lines = abs(dot(Weapon(q + dx).rgb - Weapon(q - dx).rgb, grey)) + abs(dot(Weapon(q + dy).rgb - Weapon(q - dy).rgb, grey));
                    wet = lerp(wet, VioletColor, smoothstep(0.06, 0.20, lines) * night * 0.85);
                }

                float3 color = lerp(plain, wet, covered);
                float3 edge = lerp(InkColor, VioletColor, night * covered);
                float3 drawn = lerp(edge, color, saturate(solid / max(outer, 0.004)));
                drawn = lerp(drawn, VioletColor, fringe * covered);
                float alpha = outer * _SheetFace.a;
                return float4(drawn * alpha, alpha);
            }
            ENDCG
        }

        Pass // 3: el tajo. Es la pincelada de la onda de la guadaña (Arsenal/MoonWave), puesta en la página.
        {
            Name "Tajo"
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off

            CGPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include_with_pragmas "PrestigeInk.hlsl"

            float Crisp(float value, float edge)
            {
                return saturate((value - edge) / max(fwidth(value), 1e-4) + 0.5);
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float2 away = (input.place - _Spot.xy) / _Spot.z - _Cut.xy;
                float u = (atan2(away.x, away.y) - _Swing.x) / _Swing.y; // De la punta izquierda (-1) a la derecha (1).
                float taper = pow(saturate(1 - u * u), 0.75);
                float v = (_Cut.z + 0.07 * taper - length(away)) / max(0.44 * taper, 1e-3); // Del filo (0) a la cola (1).
                if (abs(u) > 0.995 || v < -0.2 || v > 1.3)
                {
                    return 0;
                }

                float2 along = float2(u * 2.0 + 3.1, v * 9 + 9.3);
                float bristle = Noise(along) * 0.62 + Noise(along * float2(2.3, 2.6) + 7) * 0.38;
                float clump = Noise(float2(u * 4 + 15.5, v * 2.2));
                float paint = 1 - v + (bristle - 0.5) * 1.1 * smoothstep(0.08, 0.6, v) + (clump - 0.5) * 0.35 * v;
                float gone = _Swing.w, limit = 0.2 + gone * (1.25 + 0.5 * u * u);
                float left = paint - (bristle - 0.5) * gone * 0.8;
                float alpha = Crisp(left, limit) * step(0, v) * Crisp(_Swing.z * 1.16 - (1 - u) * 0.5 - (bristle - 0.5) * 0.16, 0); // Nace a la derecha y corre a la izquierda.
                float pixel = max(fwidth(v), 1e-4), rim = max(0.07 * taper + 0.015, 1.5 * pixel);
                float edge = 1 - smoothstep(rim - pixel, rim + pixel, v);
                float glow = Crisp(0.30 + (bristle - 0.5) * 0.5 - v, 0);
                float3 color = lerp(InkColor, VioletColor * float3(0.86, 0.74, 0.98), 0.8 * (1 - Crisp(left, limit + 0.07)));
                color = lerp(color, float3(0.45, 0.29, 0.77), Crisp(0.60 + (bristle - 0.5) * 0.6 - v, 0));
                color = lerp(color, lerp(float3(0.58, 0.42, 1.00), float3(0.73, 0.58, 1.00), Crisp(bristle, 0.47)), glow);
                color = lerp(color, float3(0.98, 0.95, 1.00), edge * (1 - 0.6 * gone));
                alpha *= _SheetFace.a;
                return float4(color * alpha, alpha);
            }
            ENDCG
        }
    }
}
