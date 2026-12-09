Shader "Hidden/Custom/VisualAfterimage"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            ZWrite Off Cull Off ZTest Always

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            TEXTURE2D(_HistoryTex);
            SAMPLER(sampler_HistoryTex);

            float _TrailPersistence;
            float _ChromaticTrail;

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                // 1. 取得當前乾淨畫面
                half4 current = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, input.texcoord);

                // 2. 讓殘影帶有極微幅的擴散與色散偏移，營造迷幻視覺暫留拖尾
                float2 centeredUV = input.texcoord - 0.5;
                float2 baseTrailUV = clamp(0.5 + centeredUV * (1.0 - _ChromaticTrail * 0.008), 0.001, 0.999);
                float2 redUV = clamp(baseTrailUV + float2(_ChromaticTrail * 0.004, 0.0), 0.001, 0.999);
                float2 blueUV = clamp(baseTrailUV - float2(_ChromaticTrail * 0.004, 0.0), 0.001, 0.999);

                half3 historyRGB;
                historyRGB.r = SAMPLE_TEXTURE2D(_HistoryTex, sampler_HistoryTex, redUV).r;
                historyRGB.g = SAMPLE_TEXTURE2D(_HistoryTex, sampler_HistoryTex, baseTrailUV).g;
                historyRGB.b = SAMPLE_TEXTURE2D(_HistoryTex, sampler_HistoryTex, blueUV).b;

                // 3. 高亮處殘影更明顯（符合視網膜視覺暫留特性），並透過凸組合避免無限疊加過曝
                half3 ghostHighlight = max(historyRGB, lerp(current.rgb, historyRGB, 0.65));
                half3 finalRGB = lerp(current.rgb, ghostHighlight, _TrailPersistence);

                return half4(finalRGB, current.a);
            }
            ENDHLSL
        }
    }
}