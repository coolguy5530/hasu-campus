Shader "HasuCampus/Field Stage"
{
    Properties { _Curtain ("Curtain", Float) = 0 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            // Seen from both the audience and the landing. Give the night set its own warm
            // footlights without changing the scene's lights or the materials of the game.
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Curtain;
            CBUFFER_END

            struct Varyings
            {
                float4 position : SV_POSITION;
                half3 color : COLOR;
                float2 uv : TEXCOORD0;
                float3 local : TEXCOORD1;
                half3 normal : TEXCOORD2;
            };

            Varyings Vert(float3 pos : POSITION, half3 normal : NORMAL, half4 color : COLOR, float2 uv : TEXCOORD0)
            {
                Varyings o;
                o.position = TransformObjectToHClip(pos);
                o.local = pos;
                o.normal = normal;
                o.color = color.rgb;
                o.uv = uv;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half3 color = i.color;
                if (_Curtain > 0.5)
                {
                    float edge = abs(i.uv.x - 0.5);
                    float fold = edge * 109 + 0.5 * sin(edge * 56 + i.uv.y * 3);
                    float light = 0.5 + 0.36 * cos(fold) + 0.14 * cos(2 * fold + 1.1);
                    color = lerp(half3(0.36, 0.012, 0.12), half3(0.87, 0.085, 0.29), light);
                    color += half3(0.24, 0.095, 0.04) * pow(saturate(1 - i.uv.y), 4);
                    if (edge < 0.004 || i.uv.y < 0.019) color = half3(1, 0.77, 0.33);
                }
                else
                {
                    half key = abs(dot(normalize(i.normal), half3(-0.32, 0.76, 0.56)));
                    color *= 0.72 + 0.36 * key;
                    float pool = saturate(1 - length(i.local.xz - float2(0, 3)) / 11);
                    color += half3(0.11, 0.048, 0.046) * pool * pool;
                }
                #ifndef UNITY_COLORSPACE_GAMMA
                    color = SRGBToLinear(color);
                #endif
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
