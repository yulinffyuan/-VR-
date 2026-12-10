Shader "Hidden/Custom/Akinetopsia"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off Cull Off ZTest Always

        Pass
        {
            Name "Akinetopsia_StrobeGhostPass"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragAkinetopsia

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            TEXTURE2D(_FrozenFrameTex);
            SAMPLER(sampler_FrozenFrameTex);

            TEXTURE2D(_GhostFrameTex);
            SAMPLER(sampler_GhostFrameTex);

            float _Intensity;
            float _GhostWeight;

            half4 FragAkinetopsia(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = input.texcoord;
                half4 liveColor = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
                half4 frozenColor = SAMPLE_TEXTURE2D(_FrozenFrameTex, sampler_FrozenFrameTex, uv);
                half4 ghostColor = SAMPLE_TEXTURE2D(_GhostFrameTex, sampler_GhostFrameTex, uv);

                // 將「當前定格快照」與「上一個定格位置的離散殘影」混合，模擬運動盲的多重曝光定格感
                half3 akinetopsiaRGB = lerp(frozenColor.rgb, ghostColor.rgb, _GhostWeight);

                // 依 _Intensity 平滑過渡（從正常連續視覺過渡到完全運動盲）
                half3 finalRGB = lerp(liveColor.rgb, akinetopsiaRGB, _Intensity);
                return half4(finalRGB, liveColor.a);
            }
            ENDHLSL
        }
    }
}