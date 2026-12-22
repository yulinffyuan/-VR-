Shader "Hidden/Gallery/Simultanagnosia"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _SimFog, _SimParams, _SimShape;
        CBUFFER_END
        TEXTURE2D_X(_SimAttentionMask);

        float DepthAt(float2 uv)
        {
            return LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
        }

        half3 WorldAt(float2 uv)
        {
            return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb;
        }
        ENDHLSL

        Pass
        {
            Name "Environment"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Environment
            // RGB 存低頻環境資訊，A 留給目前物件的實際輪廓。
            half4 Environment(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                float2 d = _SimShape.xy * _SimShape.z * .36;
                half3 c = (WorldAt(uv+d) + WorldAt(uv-d) +
                    WorldAt(uv+float2(d.x,-d.y)) + WorldAt(uv+float2(-d.x,d.y))) * .25h;
                half nearWall = 1 - smoothstep(.25, 7, DepthAt(uv));
                half lum = saturate(Luminance(c));
                half3 fog = _SimFog.rgb + (lum - .5h) * _SimParams.y - nearWall * _SimParams.z;
                return half4(saturate(lerp(fog, saturate(c), _SimParams.x)),0);
            }
            ENDHLSL
        }
        Pass
        {
            Name "VisibleObject"
            ColorMask A
            HLSLPROGRAM
            #pragma vertex ObjectVertex
            #pragma fragment ObjectFragment
            float4 ObjectVertex(float3 positionOS : POSITION) : SV_POSITION
            {
                return TransformObjectToHClip(positionOS);
            }
            half4 ObjectFragment(float4 p : SV_POSITION) : SV_Target
            {
                float z = LinearEyeDepth(p.z, _ZBufferParams);
                float scene = DepthAt(p.xy * _SimShape.xy);
                clip(scene - z + _SimShape.w + .0003 * z);
                return 1;
            }
            ENDHLSL
        }
        Pass
        {
            Name "Attention"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Composite
            half4 SampleMask(float2 uv)
            {
                return SAMPLE_TEXTURE2D_X(_SimAttentionMask, sampler_LinearClamp, uv);
            }
            half4 Composite(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                float2 d = _SimShape.xy * _SimShape.z;
                half4 mask = SampleMask(uv);
                half3 env = .32h * mask.rgb + .17h * (SampleMask(uv+float2(d.x,0)).rgb +
                    SampleMask(uv-float2(d.x,0)).rgb + SampleMask(uv+float2(0,d.y)).rgb +
                    SampleMask(uv-float2(0,d.y)).rgb);
                return half4(lerp(env, WorldAt(uv), smoothstep(.05h,.95h,mask.a) * _SimParams.w),1);
            }
            ENDHLSL
        }
    }
}
