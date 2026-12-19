Shader "Hidden/Custom/HyperopiaBlur"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        ZWrite Off
        Cull Off
        ZTest Always

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

        TEXTURE2D_X_FLOAT(_HyperopiaDepthTex);

        float _Intensity;
        float _FarBlurRadius;
        float _NearBlurRadius;
        float _NearDistance;
        float _FarDistance;

        float ComputeBlurRadiusPx(float2 uv)
        {
            float rawDepth = SAMPLE_TEXTURE2D_X(_HyperopiaDepthTex, sampler_PointClamp, uv).r;
            #if UNITY_REVERSED_Z
                bool isSky = rawDepth <= 0.00001;
            #else
                bool isSky = rawDepth >= 0.99999;
            #endif

            float nearD = max(_NearDistance, 0.1);
            float farD = max(_FarDistance, nearD + 0.1);
            float eyeDepth = isSky ? farD : LinearEyeDepth(rawDepth, _ZBufferParams);
            float clampedD = clamp(eyeDepth, nearD, farD);

            // 依遠視光學散焦特性（反距離 1/d）：遠處保留基礎模糊，越靠近鏡頭越模糊
            float invNear = 1.0 / nearD;
            float invFar = 1.0 / farD;
            float invD = 1.0 / clampedD;
            float nearFactor = saturate((invD - invFar) / max(invNear - invFar, 1e-5));
            nearFactor = pow(nearFactor, 0.72);

            float farR = max(0.0, _FarBlurRadius);
            float nearR = max(farR, _NearBlurRadius);
            return lerp(farR, nearR, nearFactor) * _Intensity;
        }

        half4 BlurAlongAxis(Varyings input, float2 axis)
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

            float2 uv = input.texcoord;
            float aspect = _ScreenParams.x / max(_ScreenParams.y, 1.0);
            float2 stepUnitUV = axis * float2(1.0 / (1080.0 * aspect), 1.0 / 1080.0);

            float centerRadius = ComputeBlurRadiusPx(uv);

            // 讓近處強散焦光暈自然外溢到相鄰背景，避免近物輪廓與背景間出現生硬切線
            float maxNearPx = max(_FarBlurRadius, _NearBlurRadius) * _Intensity;
            float effectiveRadius = centerRadius;
            [unroll]
            for (int p = -2; p <= 2; p++)
            {
                if (p == 0) continue;
                float offsetPx = abs((float)p) * 0.42 * maxNearPx;
                float2 probeUV = clamp(uv + stepUnitUV * ((float)p * 0.42 * maxNearPx), 0.001, 0.999);
                float probeRadius = ComputeBlurRadiusPx(probeUV);
                if (probeRadius > effectiveRadius && probeRadius >= offsetPx)
                {
                    effectiveRadius = max(effectiveRadius, lerp(centerRadius, probeRadius, 0.75));
                }
            }

            if (effectiveRadius <= 0.05)
            {
                return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
            }

            half4 accum = 0.0;
            float weightSum = 0.0;
            const int HALF_TAPS = 10;

            [unroll]
            for (int i = -HALF_TAPS; i <= HALF_TAPS; i++)
            {
                float t = (float)i / (float)HALF_TAPS;
                float w = exp(-3.0 * t * t);
                float2 sampleUV = clamp(uv + stepUnitUV * (t * effectiveRadius), 0.001, 0.999);
                accum += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, sampleUV) * w;
                weightSum += w;
            }

            return accum / max(weightSum, 1e-5);
        }
        ENDHLSL

        Pass
        {
            Name "HyperopiaBlur_Horizontal"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragHorizontal

            half4 FragHorizontal(Varyings input) : SV_Target
            {
                return BlurAlongAxis(input, float2(1.0, 0.0));
            }
            ENDHLSL
        }

        Pass
        {
            Name "HyperopiaBlur_Vertical"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragVertical

            half4 FragVertical(Varyings input) : SV_Target
            {
                return BlurAlongAxis(input, float2(0.0, 1.0));
            }
            ENDHLSL
        }
    }
}
