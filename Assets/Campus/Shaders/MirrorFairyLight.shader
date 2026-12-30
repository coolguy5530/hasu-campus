// The 蓮を散歩 mirror's fairy lights (FieldStage, tools/make_bgp.py), as its site draws them at night: each a square
// turned to the eye, a little bigger further off, a white core in a teal halo, twinkling, toned for the screen and added
// onto what's behind (TEXCOORD1: the corner, its twinkle's phase).
Shader "HasuCampus/MirrorFairyLight"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }

        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 corner : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 q : TEXCOORD0;
                float twinkle : TEXCOORD1;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                float3 v = TransformWorldToView(TransformObjectToWorld(input.positionOS.xyz));
                // (Unity's view looks down −z, as three.js's)
                float size = 0.068 + 0.0010 * -v.z;
                v.xy += input.corner.xy * size;
                v.z += 0.12;
                output.positionCS = TransformWViewToHClip(v);
                output.q = input.corner.xy;
                output.twinkle = 0.78 + 0.22 * sin(_Time.y * (1.2 + input.corner.z * 1.7) + input.corner.z * 40);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float r = length(input.q);
                float core = smoothstep(0.30, 0.16, r), halo = pow(max(0, 1 - r), 2.6);
                float3 c = (float3(0.95, 1.15, 1.05) * core * 1.9 + float3(0.30, 0.78, 0.72) * halo * 0.75) * input.twinkle;
                // (toned for the screen as the mirror's viewer tones its frame, here light by light)
                c = lerp(c, 0.78 + 0.30 * (1 - exp(-(c - 0.78) / 0.30)), step(0.78, c));
                return half4(pow(max(c, 0), 1 / 2.2), 1);
            }
            ENDHLSL
        }
    }
}
