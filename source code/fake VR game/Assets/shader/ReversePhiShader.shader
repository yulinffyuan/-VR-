Shader "Hidden/Custom/ReversePhi"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off Cull Off ZTest Always

        Pass
        {
            Name "ReversePhi_LocalContrastPass"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragReversePhi

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            TEXTURE2D(_HeldTex);
            SAMPLER(sampler_HeldTex);

            float _Blend;
            float _PolaritySign;
            float _SampleRadius;

            half4 FragReversePhi(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = input.texcoord;
                half4 held = SAMPLE_TEXTURE2D(_HeldTex, sampler_HeldTex, uv);

                // 跨一個光柵週期採樣局部平均亮度，確保平均亮度恆定、不造成全螢幕閃爍
                float r = _SampleRadius;
                half3 sum = held.rgb;
                sum += SAMPLE_TEXTURE2D(_HeldTex, sampler_HeldTex, clamp(uv + float2(-r, 0.0), 0.001, 0.999)).rgb;
                sum += SAMPLE_TEXTURE2D(_HeldTex, sampler_HeldTex, clamp(uv + float2( r, 0.0), 0.001, 0.999)).rgb;
                sum += SAMPLE_TEXTURE2D(_HeldTex, sampler_HeldTex, clamp(uv + float2(-r * 0.5, 0.0), 0.001, 0.999)).rgb;
                sum += SAMPLE_TEXTURE2D(_HeldTex, sampler_HeldTex, clamp(uv + float2( r * 0.5, 0.0), 0.001, 0.999)).rgb;
                sum += SAMPLE_TEXTURE2D(_HeldTex, sampler_HeldTex, clamp(uv + float2(0.0, -r * 0.5), 0.001, 0.999)).rgb;
                sum += SAMPLE_TEXTURE2D(_HeldTex, sampler_HeldTex, clamp(uv + float2(0.0,  r * 0.5), 0.001, 0.999)).rgb;

                half3 localMean = sum / 7.0;
                half3 localContrast = held.rgb - localMean;

                // _PolaritySign = +1 維持原極性；-1 翻轉局部明暗極性（黑變白、白變黑）
                half3 invertedLocal = saturate(localMean - localContrast);
                half3 targetRGB = (_PolaritySign < 0.0) ? invertedLocal : held.rgb;

                half3 finalRGB = lerp(held.rgb, targetRGB, _Blend);
                return half4(finalRGB, held.a);
            }
            ENDHLSL
        }
    }
}