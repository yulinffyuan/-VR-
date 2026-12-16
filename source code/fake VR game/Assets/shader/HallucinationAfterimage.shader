Shader "Hidden/Perception/HallucinationAfterimage"
{
    Properties
    {
        _MainTex ("Source", 2D) = "white" {}
        _Tint ("Source tint", Color) = (1,1,1,1)
        _Portrait ("Portrait", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-50" "RenderType"="Transparent" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_MainTex);
        SAMPLER(sampler_MainTex);
        TEXTURE2D(_Portrait);
        SAMPLER(sampler_Portrait);
        CBUFFER_START(UnityPerMaterial)
            float4x4 _PortraitVP;
            float4 _MainTex_ST;
            half4 _Tint;
            float4 _Echo;
        CBUFFER_END
        struct Attributes
        {
            float3 positionOS : POSITION;
            float2 uv : TEXCOORD0;
            float3 normalOS : NORMAL;
        };
        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv : TEXCOORD0;
            half light : TEXCOORD1;
        };
        ENDHLSL

        // 只透過 DrawRenderer 指定此 pass。深度測試會保留皮膚、眼睛和牙齒的遮擋關係。
        Pass
        {
            Name "Portrait"
            Tags { "LightMode"="HallucinationCapture" }
            Cull Off ZWrite On ZTest LEqual
            HLSLPROGRAM
            #pragma vertex CaptureVertex
            #pragma fragment CaptureFragment
            Varyings CaptureVertex(Attributes input)
            {
                Varyings output;
                output.positionCS = mul(_PortraitVP, float4(TransformObjectToWorld(input.positionOS), 1));
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                output.light = 0.55h + 0.45h * TransformObjectToWorldNormal(input.normalOS).y;
                return output;
            }
            half4 CaptureFragment(Varyings input) : SV_Target
            {
                half4 color = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv) * _Tint;
                clip(color.a - 0.01h);
                return half4(color.rgb * input.light, color.a);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Echo"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma vertex EchoVertex
            #pragma fragment EchoFragment
            Varyings EchoVertex(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.uv = input.uv;
                output.light = 1;
                return output;
            }
            half2 ReadPortrait(float2 uv)
            {
                half4 color = SAMPLE_TEXTURE2D(_Portrait, sampler_Portrait, uv);
                half luma = dot(color.rgb, half3(0.2126h, 0.7152h, 0.0722h));
                // 壓低中間調，讓眼睛和牙齒在明亮展牆前仍能和臉部區分。
                half value = smoothstep(0.16h, 0.48h, sqrt(max(luma, 0.0h)));
                float2 edge = saturate((0.5 - abs(uv - 0.5)) * 16.0);
                return half2(value, color.a * edge.x * edge.y);
            }
            half4 EchoFragment(Varyings input) : SV_Target
            {
                float fade = _Echo.x;
                float2 uv = (input.uv - 0.5) * (1.0 - 0.07 * fade) + 0.5;
                float2 shift = float2(0.012 + 0.05 * fade, 0.004);
                half2 mid = ReadPortrait(uv);
                half2 left = ReadPortrait(uv - shift);
                half2 right = ReadPortrait(uv + shift);
                half3 split = half3(left.x * left.y, mid.x * mid.y, right.x * right.y);
                half3 color = lerp(mid.x * mid.y, split, 0.62h) * half3(0.51h, 1.0h, 0.81h);
                color += half3(0.002h, 0.014h, 0.012h);
                half coverage = max(mid.y, max(left.y, right.y) * 0.62h);
                half opacity = _Echo.y * coverage * lerp(1.0h, 0.18h, _Echo.z);
                return half4(color, opacity);
            }
            ENDHLSL
        }
    }
}
