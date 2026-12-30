// The 蓮を散歩 mirror's Bloom Garden Party pieces (FieldStage, tools/make_bgp.py): each vertex's colour, the site's day
// light and its viewer's tone curve already in it (the screen's colour). With _Picture, a picture lit by the vertex's
// colour (the light, halved): the picture taken to linear, lit, and toned as the viewer tones it. With _Lit, a placed
// prop's own colour (at gamma 2.2) lit here by the site's day light on its normal where it stands, then toned. Cut where
// the picture's alpha is under _Cutoff (without _Picture, the picture gives only the alpha: the stall signs' backs, grey
// as the site draws them). Both sides, as the site's.
Shader "HasuCampus/MirrorUnlit"
{
    Properties
    {
        _BaseMap ("Picture", 2D) = "white" {}
        _Cutoff ("Alpha cut", Float) = 0
        _Picture ("Lit picture", Float) = 0
        _Lit ("Lit by its normal", Float) = 0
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
            float _Picture;
            float _Lit;
            CBUFFER_END

            // (the mirror viewer's tone(): a shoulder over 0.78, then gamma 2.2)
            float3 Tone(float3 c)
            {
                c = lerp(c, 0.78 + 0.30 * (1 - exp(-(c - 0.78) / 0.30)), step(0.78, c));
                return pow(max(c, 0), 1 / 2.2);
            }

            // (the site's light() by day without shadows, its uniforms in Unity's space: x mirrored)
            float3 DayLight(float3 n)
            {
                const float3 sunDir = float3(0.561782, 0.724880, 0.398684);
                float d = smoothstep(-0.08, 0.42, dot(n, sunDir));
                float3 light = lerp(float3(0.25, 0.287, 0.263), float3(0.325, 0.426, 0.57), n.y * 0.5 + 0.5);
                light += (1 - abs(n.y)) * (1 - d) * float3(0.078, 0.093, 0.117);
                return light + float3(0.86, 0.8, 0.66) * d;
            }

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                float fog : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float3 positionWS : TEXCOORD3;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.color = input.color;
                output.uv = input.uv;
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half4 t = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                if (_Cutoff > 0) clip(t.a - _Cutoff);
                half3 c = input.color.rgb;
                if (_Picture > 0.5) c = Tone(pow(t.rgb, 2.2) * input.color.rgb * 2);
                else if (_Lit > 0.5)
                {
                    // (the face turned to the eye, as the site's shader turns it)
                    float3 n = normalize(input.normalWS);
                    if (dot(n, input.positionWS - GetCameraPositionWS()) > 0) n = -n;
                    c = Tone(pow(input.color.rgb, 2.2) * DayLight(n));
                }
                return half4(MixFog(c, input.fog), 1);
            }
            ENDHLSL
        }
    }
}
