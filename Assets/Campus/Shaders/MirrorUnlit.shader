// The 蓮を散歩 mirror's Bloom Garden Party pieces (FieldStage, tools/make_bgp.py): each vertex's colour, the site's day
// light and its viewer's tone curve already in it (the screen's colour). With _Picture, a picture lit by the vertex's
// colour (the light, halved): the picture taken to linear, lit, and toned as the viewer tones it. Cut where the
// picture's alpha is under _Cutoff; with _AlphaOnly the picture gives only the alpha (the stall signs' backs, grey as the
// site draws them). Both sides, as the site's.
Shader "HasuCampus/MirrorUnlit"
{
    Properties
    {
        _BaseMap ("Picture", 2D) = "white" {}
        _Cutoff ("Alpha cut", Float) = 0
        _Picture ("Lit picture", Float) = 0
        _AlphaOnly ("Picture's alpha only", Float) = 0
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
            float _Cutoff;
            float _Picture;
            float _AlphaOnly;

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
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                float fog : TEXCOORD1;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color;
                output.uv = input.uv;
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half4 t = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                if (_Cutoff > 0) clip(t.a - _Cutoff);
                half3 c = _Picture > 0.5 ? Tone(pow(t.rgb, 2.2) * input.color.rgb * 2) : input.color.rgb;
                return half4(MixFog(c, input.fog), 1);
            }
            ENDHLSL
        }
    }
}
