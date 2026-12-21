Shader "ChatGPT/Forward Perspective Flow Image"
{
    Properties
    {
        [HideInInspector] _MotionSampleHz ("Motion Sample Hz", Float) = 0
        _BaseMap ("Hallway Image", 2D) = "white" {}
        _BaseColor ("Image Tint", Color) = (1, 1, 1, 1)
        _FocusUV ("Fallback Focus UV", Vector) = (0.5, 0.52, 0, 0)
        _ImageAspect ("Image Aspect Ratio", Float) = 1.7778
        _OriginRadius ("Emission Circle Radius", Range(0, 0.5)) = 0.04
        _FlowIntensity ("Dynamic Blur Strength", Range(0, 1)) = 0.8
        _FlowSpeed ("Blur Pulse Speed", Range(0, 2)) = 0.65
        _BlurRadius ("Backward Trail Length", Range(0, 0.12)) = 0.035
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" "UniversalMaterialType"="Unlit" }
        Pass
        {
            Name "ForwardUnlit"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            ZWrite On
            ZTest LEqual
            Blend One Zero

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _BaseColor;
                float4 _FocusUV;
                float _ImageAspect;
                float _OriginRadius;
                float _FlowIntensity;
                float _FlowSpeed;
                float _BlurRadius;
                float _MotionSampleHz;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.uv;
                float2 focus = saturate(_FocusUV.xy);
                float2 focusVector = (uv - focus) * float2(max(_ImageAspect, 0.01), 1.0);
                float imageRadius = length(focusVector);
                float ringAA = max(fwidth(imageRadius), 0.0005);
                // Keep the source UV fixed. Blend only samples behind each pixel along
                // the radial motion vector, back toward the vanishing point.
                float outsideOrigin = smoothstep(_OriginRadius - ringAA, _OriginRadius + ringAA, imageRadius);
                float clock = _Time.y;
                if (_MotionSampleHz > 0) clock = floor(clock * _MotionSampleHz) / _MotionSampleHz;
                float pulse = 0.5 + 0.5 * sin(clock * _FlowSpeed * 6.28318530718);
                float blurAmount = _BlurRadius * lerp(0.2, 1.0, pulse) * _FlowIntensity * outsideOrigin;
                float2 radialUV = normalize(focusVector + float2(1e-6, 1e-6)) * float2(1.0 / max(_ImageAspect, 0.01), 1.0);

                half3 sharp = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, saturate(uv)).rgb;
                half3 trailBlur = 0;
                [unroll]
                for (int tap = 0; tap <= 8; tap++)
                {
                    float trailOffset = (float)tap / 8.0;
                    float2 sampleUV = saturate(uv - radialUV * blurAmount * trailOffset);
                    trailBlur += SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, sampleUV).rgb;
                }
                trailBlur *= (1.0 / 9.0);
                half3 color = lerp(sharp, trailBlur, outsideOrigin) * _BaseColor.rgb;
                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
