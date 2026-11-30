// ==========================================
// Toon Shader with Outline
// Copyright (c) 2026 156Forge
// ==========================================

Shader "Toon/URP_Toon_Outline"
{
    Properties
    {
        _Color ("Main Color", Color) = (1, 1, 1, 1)
        _MainTex ("Base (RGB)", 2D) = "clear" {} 
        
        [Toggle] _ReceiveCastShadows ("Receive Cast Shadows", Float) = 1
        _CastShadowBias ("Cast Shadow Bias", Range(0, 0.05)) = 0.015
        _CastShadowSmoothness ("Cast Shadow Edge Smoothness", Range(0.001, 0.5)) = 0.1

        [HDR] _ShadowColor ("1st Shadow Color", Color) = (0.6, 0.6, 0.7, 1)
        _Threshold ("1st Shadow Threshold", Range(0, 1)) = 0.5
        _Smoothness ("1st Shadow Smoothness", Range(0, 0.1)) = 0.02
        
        [Toggle(_SHADOW2_ON)] _UseShadow2 ("Use 2nd Shadow", Float) = 1
        [HDR] _ShadowColor2 ("2nd Shadow Color", Color) = (0.3, 0.3, 0.4, 1)
        _Threshold2 ("2nd Shadow Threshold", Range(0, 1)) = 0.25
        _Smoothness2 ("2nd Shadow Smoothness", Range(0, 0.1)) = 0.02

        [Toggle(_HIGHLIGHT_ON)] _UseHighlight ("Use Highlight", Float) = 0
        [HDR] _HighlightColor ("Highlight Color", Color) = (1.5, 1.5, 1.5, 1)
        _HighlightThreshold ("Highlight Threshold", Range(0, 1)) = 0.8
        _HighlightSmoothness ("Highlight Smoothness", Range(0, 0.1)) = 0.02

        [Toggle(_ANGEL_RING_ON)] _UseAngelRing ("Use Angel Ring", Float) = 0
        [HDR] _AngelRingColor ("Angel Ring Color", Color) = (2, 2, 2, 1)
        _AngelRingThreshold ("Angel Ring Position", Range(0, 1)) = 0.75
        _AngelRingWidth ("Angel Ring Width", Range(0.001, 0.3)) = 0.04
        _AngelRingSmoothness ("Angel Ring Smoothness", Range(0, 0.1)) = 0.01

        _OutlineColor ("Outline Color", Color) = (0, 0, 0, 1)
        _OutlineWidth ("Outline Width", Range(0, 0.05)) = 0.003
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        LOD 100

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            
            #pragma shader_feature_local _SHADOW2_ON
            #pragma shader_feature_local _HIGHLIGHT_ON
            #pragma shader_feature_local _ANGEL_RING_ON

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS   : POSITION;
                float3 normalOS     : NORMAL;
                float2 uv           : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS   : SV_POSITION;
                float3 positionWS   : TEXCOORD0;
                float3 normalWS     : TEXCOORD1;
                float2 uv           : TEXCOORD2;
                float3 normalOS     : TEXCOORD3;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Color;
                
                half _ReceiveCastShadows;
                float _CastShadowBias;
                half _CastShadowSmoothness;

                half4 _ShadowColor;
                half _Threshold;
                half _Smoothness;
                
                half _UseShadow2;
                half4 _ShadowColor2;
                half _Threshold2;
                half _Smoothness2;

                half _UseHighlight;
                half4 _HighlightColor;
                half _HighlightThreshold;
                half _HighlightSmoothness;

                half _UseAngelRing;
                half4 _AngelRingColor;
                half _AngelRingThreshold;
                half _AngelRingWidth;
                half _AngelRingSmoothness;

                half4 _OutlineColor;
                float _OutlineWidth;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs vertexInput = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normalInput = GetVertexNormalInputs(input.normalOS);

                output.positionCS = vertexInput.positionCS;
                output.positionWS = vertexInput.positionWS;
                output.normalWS = normalInput.normalWS;
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                output.normalOS = input.normalOS;

                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                half3 combinedColor = lerp(_Color.rgb, tex.rgb, tex.a);
                
                float3 shadowPosWS = input.positionWS + input.normalWS * _CastShadowBias;
                float4 shadowCoord = TransformWorldToShadowCoord(shadowPosWS);
                Light mainLight = GetMainLight(shadowCoord);
                
                half3 lightDir = mainLight.direction;
                half3 lightColor = mainLight.color;
                
                half atten = lerp(1.0, mainLight.shadowAttenuation, _ReceiveCastShadows);
                half castSmooth = max(_CastShadowSmoothness, 0.001);
                half castShadowStep = smoothstep(0.5 - castSmooth, 0.5 + castSmooth, atten);

                half NdotL = dot(normalize(input.normalWS), lightDir) * 0.5 + 0.5;
                half3 litColor = combinedColor * lightColor;

                half smooth1 = max(_Smoothness, 0.0001);
                half toonShadow1 = smoothstep(_Threshold - smooth1, _Threshold + smooth1, NdotL);
                toonShadow1 = min(toonShadow1, castShadowStep);
                half3 shadowColor1 = litColor * _ShadowColor.rgb;
                half3 finalColor = lerp(shadowColor1, litColor, toonShadow1);
                
                #if defined(_SHADOW2_ON)
                half smooth2 = max(_Smoothness2, 0.0001);
                half toonShadow2 = smoothstep(_Threshold2 - smooth2, _Threshold2 + smooth2, NdotL);
                toonShadow2 = min(toonShadow2, castShadowStep);
                half3 shadowColor2 = litColor * _ShadowColor2.rgb;
                finalColor = lerp(shadowColor2, finalColor, toonShadow2);
                #endif

                #if defined(_HIGHLIGHT_ON)
                half smoothH = max(_HighlightSmoothness, 0.0001);
                half toonHighlight = smoothstep(_HighlightThreshold - smoothH, _HighlightThreshold + smoothH, NdotL) * castShadowStep;
                half3 highlightColor = litColor * _HighlightColor.rgb;
                finalColor = lerp(finalColor, highlightColor, toonHighlight);
                #endif

                #if defined(_ANGEL_RING_ON)
                half smoothA = max(_AngelRingSmoothness, 0.0001);
                float3 normOS = normalize(input.normalOS);
                half dAngel = normOS.y * 0.5 + 0.5;

                half ringDist = abs(dAngel - _AngelRingThreshold);
                half angelRing = 1.0 - smoothstep(_AngelRingWidth - smoothA, _AngelRingWidth + smoothA, ringDist);
                
                half3 ringColor = _AngelRingColor.rgb * combinedColor;
                finalColor = lerp(finalColor, finalColor + ringColor, angelRing);
                #endif

                return half4(finalColor, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Outline"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Front
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS   : POSITION;
                float3 normalOS     : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS   : SV_POSITION;
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Color;
                
                half _ReceiveCastShadows;
                float _CastShadowBias;
                half _CastShadowSmoothness;

                half4 _ShadowColor;
                half _Threshold;
                half _Smoothness;
                
                half _UseShadow2;
                half4 _ShadowColor2;
                half _Threshold2;
                half _Smoothness2;

                half _UseHighlight;
                half4 _HighlightColor;
                half _HighlightThreshold;
                half _HighlightSmoothness;

                half _UseAngelRing;
                half4 _AngelRingColor;
                half _AngelRingThreshold;
                half _AngelRingWidth;
                half _AngelRingSmoothness;

                half4 _OutlineColor;
                float _OutlineWidth;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                float3 positionVS = TransformWorldToView(positionWS);
                float3 normalVS = TransformWorldToViewDir(normalWS);
                positionVS += normalVS * _OutlineWidth;
                output.positionCS = mul(GetViewToHClipMatrix(), float4(positionVS, 1.0));
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                return _OutlineColor;
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS   : POSITION;
                float3 normalOS     : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS   : SV_POSITION;
            };

            float3 _LightDirection;

            Varyings ShadowPassVertex(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, _LightDirection));
                
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif

                output.positionCS = positionCS;
                return output;
            }

            half4 ShadowPassFragment(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS   : POSITION;
            };

            struct Varyings
            {
                float4 positionCS   : SV_POSITION;
            };

            Varyings DepthOnlyVertex(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half4 DepthOnlyFragment(Varyings input) : SV_Target
            {
                return input.positionCS.z;
            }
            ENDHLSL
        }
    }
}