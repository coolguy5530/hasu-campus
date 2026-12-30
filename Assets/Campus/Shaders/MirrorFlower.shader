// The 蓮を散歩 mirror's flowers (FieldStage, tools/make_bgp.py), as its site's flower shader draws them: a cell of its
// atlas (4 × 3, each channel a mask: r the petals' shading, g the heart, b the leaves), its tint the vertex colour, the
// roses (cells 0 and 1) and the hand-drawn roses (8 up) with their own shading, the leaves green, and the site's day light
// on it (TEXCOORD1: light rgb, cell), toned for the screen as the mirror's viewer tones it. The tint comes at gamma 2.2.
// They sway a little, as the site's do.
Shader "HasuCampus/MirrorFlower"
{
    Properties
    {
        _BaseMap ("Atlas", 2D) = "white" {}
        _Cutoff ("Alpha cut", Float) = 0.4
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "AlphaTest" }

        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float _Cutoff;
            CBUFFER_END

            // (the mirror viewer's tone(): a shoulder over 0.78, then gamma 2.2)
            float3 Tone(float3 c)
            {
                c = lerp(c, 0.78 + 0.30 * (1 - exp(-(c - 0.78) / 0.30)), step(0.78, c));
                return pow(max(c, 0), 1 / 2.2);
            }

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                float4 lightCell : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 tint : COLOR;
                float2 uv : TEXCOORD0;
                float4 lightCell : TEXCOORD1;
                float fog : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                float3 p = TransformObjectToWorld(input.positionOS.xyz);
                // (the site's sway: 8 mm, by where the flower is)
                p += 0.008 * sin(_Time.y * 1.4 + p.x * 2 + p.y * 1.7 + p.z * 1.3);
                output.positionCS = TransformWorldToHClip(p);
                output.tint = pow(input.color.rgb, 2.2);
                output.uv = input.uv;
                output.lightCell = input.lightCell;
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float4 t = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                clip(t.a - _Cutoff);
                float3 tint = input.tint;
                float cell = input.lightCell.w;
                float leaf = step(0.5, t.b);
                float3 c = tint * lerp(float3(0.50, 0.42, 0.58), float3(1.04, 1.04, 1.04), smoothstep(0.16, 0.66, t.r));
                c = lerp(c, float3(1, 0.98, 0.93), smoothstep(0.72, 1, t.r) * 0.42);
                c = lerp(c, float3(0.93, 0.62, 0.10), smoothstep(0.55, 0.95, t.g) * 0.8);
                if (cell < 1.5)
                {
                    // (roses: the outer petals light, the heart deep, the gaps darker in their own colour)
                    float petal = smoothstep(0.30, 0.92, t.r), heart = smoothstep(0.22, 0.62, t.g);
                    c = tint * lerp(float3(0.50, 0.40, 0.48), float3(1.10, 1.08, 1.06), petal) * lerp(1, 0.80, heart);
                    c = lerp(c, tint * tint * 0.9, heart * 0.35);
                    c += tint * 0.16 * smoothstep(0.55, 0.75, t.r) * (1 - heart);
                }
                if (cell > 7.5)
                {
                    // (hand-drawn roses: deep gaps, a light edge to the petals, the bud near white)
                    float3 lo = tint * tint * 0.55 + tint * 0.22;
                    c = lerp(lo, tint * 0.98, smoothstep(0.06, 0.52, t.r));
                    c = lerp(c, lerp(tint, float3(1, 0.97, 0.90), 0.58) * 1.06, smoothstep(0.70, 0.98, t.r));
                    c = lerp(c, float3(0.93, 0.95, 0.84) * (0.62 + 0.4 * t.r), smoothstep(0.45, 0.75, t.g));
                }
                float3 g = lerp(float3(0.030, 0.110, 0.045), lerp(float3(0.105, 0.330, 0.060), float3(0.400, 0.640, 0.160), smoothstep(0.40, 0.85, t.r)), smoothstep(0.10, 0.46, t.r));
                c = lerp(c, g, leaf);
                return half4(MixFog(Tone(c * input.lightCell.rgb), input.fog), 1);
            }
            ENDHLSL
        }
    }
}
