Shader "Hidden/Gallery/HomonymousHemianopia"
{
    Properties { _Average ("Visible field", 2D) = "gray" {} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        ZWrite Off ZTest Always Cull Off
        Blend SrcAlpha OneMinusSrcAlpha
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _Field, _Adapt, _Fill, _Guide;
            float _Blend;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "Field"
            Tags { "LightMode"="SRPDefaultUnlit" }
            ColorMask RGB
            HLSLPROGRAM
            #pragma vertex FieldVertex
            #pragma fragment FieldFragment
            TEXTURE2D(_Average);
            SAMPLER(sampler_Average);
            struct VertexOut { float4 positionCS : SV_POSITION; float x : TEXCOORD0; };
            VertexOut FieldVertex(float2 uv : TEXCOORD0)
            {
                VertexOut o;
                o.positionCS = float4(uv * 2 - 1, 0.5, 1);
                o.x = uv.x - 0.5;
                return o;
            }

            half4 FieldFragment(VertexOut i) : SV_Target
            {
                float d = _Field.x * i.x;
                float w = max(0.000001, _Field.y * .5);
                float coverage = smoothstep(-w, w, d);
                float guideWeight = _Field.w * (1 - smoothstep(.5, 1.5, abs(i.x) / max(fwidth(i.x), 0.000001)));
                clip(max(coverage, guideWeight) - 0.00001);
                half3 rgb = SAMPLE_TEXTURE2D(_Average, sampler_Average, float2(.5, .5)).rgb;
                half luma = dot(rgb, half3(.2126, .7152, .0722));
                half3 tint = lerp(_Fill.rgb, lerp(luma.xxx, rgb, _Adapt.y), _Adapt.x);
                return half4(lerp(tint, _Guide.rgb, guideWeight), max(coverage, guideWeight) * _Field.z);
            }
            ENDHLSL
        }

        Pass
        {
            Name "VisibleLight"
            Tags { "LightMode"="HemianopiaLight" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment AverageLight
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            half4 AverageLight(Varyings i) : SV_Target
            {
                // 避開中心柔邊與畫面邊緣，只使用健側 24 個取樣點。
                float3 sum = 0;
                [unroll] for (int y = 0; y < 4; ++y)
                [unroll] for (int x = 0; x < 6; ++x)
                {
                    float2 uv = float2(.5 - _Field.x * (.07 + x * .075), .125 + y * .25);
                    sum += saturate(SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0).rgb);
                }
                return half4(sum / 24, _Blend);
            }
            ENDHLSL
        }
    }
}
