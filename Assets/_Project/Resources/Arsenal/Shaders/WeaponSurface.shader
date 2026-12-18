// Superficie de las armas y de los brazos: acero, madera, hueso, tela y cuero sin una sola textura.
// Los modelos (Tools/Blender) traen en cada vértice las coordenadas de la veta en metros (UV0 y UV1),
// los cantos que se gastan (color R) y la luz que llega a los rincones (color G).
Shader "GranVia/Arsenal/WeaponSurface"
{
    Properties
    {
        [MainColor] _BaseColor("Color", Color) = (1, 1, 1, 1)
        _WearColor("Color del canto gastado", Color) = (0.6, 0.6, 0.62, 1)
        _GrimeColor("Color de la mugre", Color) = (0.05, 0.04, 0.03, 1)
        _Metallic("Metálico", Range(0, 1)) = 0
        _Smoothness("Brillo", Range(0, 1)) = 0.5
        _Wear("Desgaste", Range(0, 1)) = 0.6
        _Grime("Mugre", Range(0, 1)) = 0.6
        [Enum(Acero, 0, Madera, 1, Hueso, 2, Tela, 3, Cuero, 4, Liso, 5)] _Kind("Material", Float) = 0
        [HDR] _EmissionColor("Emisión", Color) = (0, 0, 0, 1)
        [HideInInspector] _BaseMap("", 2D) = "white" {}
        [HideInInspector] _Cutoff("", Float) = 0.5
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ REFLECTION_PROBE_ROTATION
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor, _WearColor, _GrimeColor, _EmissionColor;
                half _Metallic, _Smoothness, _Wear, _Grime, _Cutoff;
                float _Kind;
            CBUFFER_END

            // Toque de la mano (DeathArmView): un pulso de tinta con filo violeta recorre el brazo hasta la punta del
            // índice, como la mancha de los muertos (CrowdVatInput.hlsl). Global, porque solo lo usa la mano suelta.
            // _HandInk: xyz = de dónde sale (mundo), w = radio del frente (m); 0 = nada. _HandInkBand: metros de tinta
            // por detrás del frente (más atrás el brazo vuelve a su color).
            // _HandInkDir: hacia dónde avanza (del codo a la punta del dedo, unitario). Solo avanza a lo largo del brazo:
            // nada por detrás del codo (al estirar mucho la mano, la parte alta del brazo entra en pantalla).
            float4 _HandInk;
            float4 _HandInkDir;
            float _HandInkBand;

            struct Attributes
            {
                float4 position : POSITION;
                float3 normal : NORMAL;
                float4 color : COLOR;
                float2 grain0 : TEXCOORD0;
                float2 grain1 : TEXCOORD1;
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 grain : TEXCOORD2;
                float2 tint : TEXCOORD3;
                float fog : TEXCOORD4;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.world = TransformObjectToWorld(input.position.xyz);
                output.position = TransformWorldToHClip(output.world);
                output.normal = TransformObjectToWorldNormal(input.normal);
                output.grain = float3(input.grain0, input.grain1.x);
                output.tint = input.color.rg;
                output.fog = ComputeFogFactor(output.position.z);
                return output;
            }

            float Hash(int3 cell)
            {
                uint n = (uint)cell.x * 73856093u ^ (uint)cell.y * 19349663u ^ (uint)cell.z * 83492791u;
                n = (n ^ (n >> 13)) * 1274126177u;
                return ((n ^ (n >> 16)) & 0xffffu) / 65535.0;
            }

            float Noise(float3 p)
            {
                float3 base = floor(p), f = p - base;
                int3 c = (int3)base;
                f = f * f * (3 - 2 * f);
                float4 low = float4(Hash(c), Hash(c + int3(1, 0, 0)), Hash(c + int3(0, 1, 0)), Hash(c + int3(1, 1, 0)));
                float4 high = float4(Hash(c + int3(0, 0, 1)), Hash(c + int3(1, 0, 1)), Hash(c + int3(0, 1, 1)), Hash(c + int3(1, 1, 1)));
                float4 z = lerp(low, high, f.z);
                float2 y = lerp(z.xy, z.zw, f.y);
                return lerp(y.x, y.y, f.x);
            }

            float Clouds(float3 p)
            {
                return Noise(p) * 0.55 + Noise(p * 2.13 + 7.1) * 0.3 + Noise(p * 4.31 + 3.7) * 0.15;
            }

            // Un detalle de tantos ciclos por metro se borra cuando ya no cabe en un píxel.
            float Visible(float3 footprint, float3 frequency)
            {
                float cycles = max(footprint.x * frequency.x, max(footprint.y * frequency.y, footprint.z * frequency.z));
                return saturate(1.6 - 2.2 * cycles);
            }

            float3 Bump(float3 world, float3 normal, float height)
            {
                float3 dx = ddx(world), dy = ddy(world);
                float3 r1 = cross(dy, normal), r2 = cross(normal, dx);
                float area = dot(dx, r1);
                float3 slope = sign(area) * (ddx(height) * r1 + ddy(height) * r2);
                return normalize(abs(area) * normal - slope);
            }

            // Ruido de manchas: suma de senos girados (el mismo que la mancha de los muertos).
            float InkBlotch(float3 p)
            {
                float n = sin(p.x * 1.0 + p.y * 1.7) * sin(p.z * 1.3 - p.y * 0.9);
                n += 0.55 * sin(p.y * 2.3 + p.x * 1.1 - p.z * 0.7) * sin(p.x * 1.9 + p.z * 2.2);
                n += 0.30 * sin(p.z * 4.1 + p.y * 3.3) * sin(p.x * 3.7 - p.y * 2.9);
                return n;
            }

            float InkCrisp(float value)
            {
                return saturate(value / max(fwidth(value) * 0.8, 1e-4) + 0.5);
            }

            // Cuánto es tinta este píxel (x) y cuánto filo violeta (y).
            float2 HandInk(float3 world)
            {
                if (_HandInk.w <= 0)
                {
                    return 0;
                }

                // El ruido va atado al brazo: medido desde el codo (que avanza con él al estirarse) y girado con la
                // cámara (el brazo gira con ella). Así la mancha no resbala ni al andar ni al estirar la mano.
                float3 view = mul((float3x3)UNITY_MATRIX_V, world - _HandInk.xyz);
                float blotch = InkBlotch(view * 45.0);
                float spikes = pow(saturate(InkBlotch(view * 110.0 + 3.1) * 0.6), 3.0);
                float distanceToStart = dot(world - _HandInk.xyz, _HandInkDir.xyz);
                float front = distanceToStart + blotch * 0.010 + spikes * 0.022 - _HandInk.w;
                float inside = (1 - InkCrisp(front)) * InkCrisp(distanceToStart);
                float rim = inside * InkCrisp(front + 0.009);
                float tail = distanceToStart + InkBlotch(view * 35.0 + 7.7) * 0.014 - (_HandInk.w - _HandInkBand);
                return float2(inside * max(InkCrisp(tail), rim), rim);
            }

            half4 Fragment(Varyings input, bool front : SV_IsFrontFace) : SV_Target
            {
                float3 p = input.grain;
                float3 footprint = fwidth(p);
                float wear = saturate(input.tint.r);
                float open = saturate(input.tint.g);
                float corner = 1 - smoothstep(0.25, 0.95, open);
                float patches = Clouds(p * 70);
                float3 albedo = _BaseColor.rgb;
                float metallic = _Metallic, smoothness = _Smoothness, height = 0;
                float edge = smoothstep(0.45, 0.8, wear * (0.55 + 0.9 * patches)) * _Wear;

                if (_Kind < 0.5) // Acero y latón: cepillado, arañazos largos y cantos pelados.
                {
                    float3 brushScale = float3(1500, 1500, 35);
                    float brush = (Noise(p * brushScale) - 0.5) * Visible(footprint, brushScale);
                    float3 scratchScale = float3(420, 420, 14);
                    float scratch = smoothstep(0.74, 0.86, Noise(p * scratchScale + 11)) * smoothstep(0.38, 0.62, Clouds(p * 38 + 5)) * Visible(footprint, scratchScale);
                    float3 crossScale = float3(40, 60, 520);
                    scratch = max(scratch, 0.7 * smoothstep(0.80, 0.89, Noise(p * crossScale + 23)) * Visible(footprint, crossScale) * smoothstep(0.5, 0.7, patches));
                    albedo *= 1 + 0.22 * brush + 0.30 * (patches - 0.5);
                    float bare = saturate(edge + scratch * 0.8 * _Wear);
                    albedo = lerp(albedo, _WearColor.rgb, bare);
                    metallic = lerp(metallic, 1, bare);
                    smoothness += 0.22 * brush - 0.26 * smoothstep(0.42, 0.68, patches) + 0.10 * edge;
                    height = brush * 0.000012 - scratch * 0.00006;
                }
                else if (_Kind < 1.5) // Madera: veta que ondula, poros y barniz gastado donde roza la mano.
                {
                    float drift = Clouds(float3(p.xy * 45, p.z * 7));
                    float rings = sin((p.x * 1.3 + p.y * 0.7 + drift * 0.030) * 1500);
                    float3 poreScale = float3(1700, 1700, 60);
                    float pores = smoothstep(0.62, 0.85, Noise(p * poreScale)) * Visible(footprint, poreScale);
                    albedo *= lerp(0.62, 1.45, saturate(0.5 + 0.28 * rings + 0.9 * (drift - 0.5))) * (1 - 0.45 * pores);
                    albedo = lerp(albedo, _WearColor.rgb * (0.8 + 0.4 * drift), edge);
                    smoothness += 0.08 * rings - 0.25 * pores - 0.2 * edge;
                    height = rings * 0.000035 - pores * 0.00010;
                }
                else if (_Kind < 2.5) // Hueso: manchas de marfil viejo, grietas finas y poros en las cabezas.
                {
                    float stain = Clouds(float3(p.xy * 110, p.z * 45) + 3);
                    float crackNoise = Noise(float3(p.xy * 190, p.z * 42) + 9) * 0.7 + Noise(float3(p.xy * 420, p.z * 110)) * 0.3;
                    float crack = (1 - smoothstep(0.0, 0.028, abs(crackNoise - 0.5))) * smoothstep(0.52, 0.66, Clouds(p * 55 + 31)) * Visible(footprint, float3(700, 700, 300));
                    float3 poreScale = float3(1300, 1300, 1300);
                    float pores = smoothstep(0.66, 0.84, Noise(p * poreScale)) * wear * Visible(footprint, poreScale);
                    albedo = lerp(albedo, albedo * float3(0.80, 0.68, 0.50), saturate(smoothstep(0.42, 0.78, stain) * 0.75));
                    albedo = lerp(albedo, albedo * float3(1.06, 1.04, 1.0), wear);
                    albedo = lerp(albedo, _GrimeColor.rgb, saturate(0.62 * crack + 0.35 * pores));
                    smoothness += 0.12 * (wear - 0.4) - 0.2 * stain * 0.5 - 0.2 * pores;
                    height = -crack * 0.00011 - pores * 0.00008 + stain * 0.00022;
                }
                else if (_Kind < 3.5) // Tela de saco: trama, bolas y polvo en el bajo.
                {
                    float warp = sin(p.x * 4600), weft = sin(p.z * 4600);
                    float weave = warp * weft * Visible(footprint, float3(2600, 0, 2600));
                    float dust = Clouds(float3(p.xy * 26, p.z * 26));
                    float fuzz = lerp(0.5, Noise(p * 420), Visible(footprint, 420));
                    albedo *= 1 + 0.10 * weave + 0.9 * (dust - 0.5) + 0.35 * (fuzz - 0.5);
                    albedo = lerp(albedo, _WearColor.rgb, saturate(wear * smoothstep(0.25, 0.7, dust) * _Wear + 0.12 * smoothstep(0.6, 0.8, dust)));
                    height = weave * 0.00003 + dust * 0.0016;
                }
                else if (_Kind < 4.5) // Cuero enrollado: arrugas a lo ancho y borde rozado.
                {
                    float crease = Noise(float3(p.xy * 260, p.z * 420)) * Visible(footprint, 420);
                    float fold = Clouds(float3(p.xy * 90, p.z * 120));
                    albedo *= 0.72 + 0.55 * fold + 0.20 * crease;
                    albedo = lerp(albedo, _WearColor.rgb, edge * 0.8);
                    smoothness += 0.12 * (fold - 0.5);
                    height = crease * 0.00012 + fold * 0.00022;
                }

                else // Liso: el canto es un ribete de otro color, sin desgaste.
                {
                    albedo = lerp(albedo, _WearColor.rgb, step(0.5, wear) * _Wear);
                }

                // En los rincones se junta la mugre y no llega la luz.
                float dirt = corner * _Grime * (0.65 + 0.7 * patches);
                albedo = lerp(albedo, _GrimeColor.rgb, saturate(dirt * 0.8));
                metallic *= 1 - 0.6 * saturate(dirt);
                smoothness = saturate(smoothness * (1 - 0.6 * saturate(dirt)));

                // Tinta del toque: negra y mate; el filo brilla violeta (InkFx.ShadowViolet en lineal).
                float2 ink = HandInk(input.world);
                albedo = lerp(albedo, float3(0.0080, 0.0056, 0.0060), ink.x);
                metallic *= 1 - ink.x;
                smoothness = lerp(smoothness, 0.25, ink.x);

                float3 normal = normalize(input.normal) * (front ? 1 : -1);
                normal = Bump(input.world, normal, height);

                // Donde la normal cambia mucho en un píxel (cantos, estrías lejanas) el brillo se abre para no parpadear.
                float3 nx = ddx(normal), ny = ddy(normal);
                float roughness = 1 - smoothness;
                smoothness = 1 - saturate(sqrt(roughness * roughness + min(0.5 * (dot(nx, nx) + dot(ny, ny)), 0.18)));

                InputData lighting = (InputData)0;
                lighting.positionWS = input.world;
                lighting.positionCS = input.position;
                lighting.normalWS = normal;
                lighting.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.world);
                lighting.shadowCoord = TransformWorldToShadowCoord(input.world);
                lighting.fogCoord = input.fog;
                lighting.bakedGI = SampleSH(normal);
                lighting.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.position);
                lighting.shadowMask = half4(1, 1, 1, 1);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = saturate(albedo);
                surface.metallic = saturate(metallic);
                surface.smoothness = smoothness;
                surface.occlusion = lerp(0.35, 1, open);
                // Reborde: de noche la silueta se recorta con la luz que haya en el cielo.
                float rim = pow(1 - saturate(dot(normal, lighting.viewDirectionWS)), 3);
                surface.emission = _EmissionColor.rgb * (1 - ink.x) + rim * open * 0.22 * (lighting.bakedGI + 0.012)
                    + float3(0.42, 0.25, 1.0) * 1.8 * ink.y;
                surface.alpha = 1;

                half4 color = UniversalFragmentPBR(lighting, surface);
                color.rgb = MixFog(color.rgb, input.fog);
                return color;
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
