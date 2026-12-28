Shader "HasuCampus/Invisible"
{
    // Draws nothing. The web build (M12w) gives it to the materials whose game shader has no GLES3 programs in the game's
    // Android bundles (tools/package_web.py lists them in web_shaders.json; WebShaders), which a WebGL player would
    // otherwise draw with Unity's magenta error shader: the eyes' highlight (Character/ToonShader_CharacterHighlight).
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode" = "UniversalForward" }
            ColorMask 0
            ZWrite Off
            ZTest Always

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 vert(float4 positionOS : POSITION) : SV_POSITION { return float4(2, 2, 2, 1); } // (outside the clip volume)
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
