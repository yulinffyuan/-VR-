// ==========================================
// Toon Shader with Outline
// Copyright (c) 2026 156Forge
// ==========================================

Shader "Toon/BuiltIn_Toon_Outline"
{
    Properties
    {
        _Color ("Main Color", Color) = (1, 1, 1, 1)
        _MainTex ("Base (RGB)", 2D) = "clear" {} 
        
        [Toggle] _ReceiveCastShadows ("Receive Cast Shadows", Float) = 1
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
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 200

        Pass
        {
            Name "OUTLINE"
            Tags { "LightMode" = "Always" }
            Cull Front
            ZWrite On

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
            };

            float _OutlineWidth;
            float4 _OutlineColor;

            v2f vert(appdata v)
            {
                v2f o;
                float3 posVS = UnityObjectToViewPos(v.vertex).xyz;
                float3 normalVS = mul((float3x3)UNITY_MATRIX_IT_MV, v.normal);
                normalVS = normalize(normalVS);
                posVS += normalVS * _OutlineWidth;
                o.pos = mul(UNITY_MATRIX_P, float4(posVS, 1.0));
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                return _OutlineColor;
            }
            ENDCG
        }

        CGPROGRAM
        #pragma surface surf Toon fullforwardshadows
        #pragma shader_feature_local _SHADOW2_ON
        #pragma shader_feature_local _HIGHLIGHT_ON
        #pragma shader_feature_local _ANGEL_RING_ON

        sampler2D _MainTex;
        fixed4 _Color;
        
        half _ReceiveCastShadows;
        half _CastShadowSmoothness;

        fixed4 _ShadowColor;
        half _Threshold;
        half _Smoothness;

        fixed4 _ShadowColor2;
        half _Threshold2;
        half _Smoothness2;

        half4 _HighlightColor;
        half _HighlightThreshold;
        half _HighlightSmoothness;

        half4 _AngelRingColor;
        half _AngelRingThreshold;
        half _AngelRingWidth;
        half _AngelRingSmoothness;

        struct Input
        {
            float2 uv_MainTex;
        };

        half4 LightingToon(SurfaceOutput s, half3 lightDir, half atten)
        {
            half shadowAtten = lerp(1.0, atten, _ReceiveCastShadows);
            half castSmooth = max(_CastShadowSmoothness, 0.001);
            half castShadowStep = smoothstep(0.5 - castSmooth, 0.5 + castSmooth, shadowAtten);

            half NdotL = dot(s.Normal, lightDir) * 0.5 + 0.5;
            half3 litColor = s.Albedo * _LightColor0.rgb;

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
            float3 normalOS = normalize(mul(s.Normal, (float3x3)unity_ObjectToWorld));
            half dAngel = normalOS.y * 0.5 + 0.5;

            half ringDist = abs(dAngel - _AngelRingThreshold);
            half angelRing = 1.0 - smoothstep(_AngelRingWidth - smoothA, _AngelRingWidth + smoothA, ringDist);
            
            half3 ringColor = _AngelRingColor.rgb * s.Albedo;
            finalColor = lerp(finalColor, finalColor + ringColor, angelRing);
            #endif

            half4 c;
            c.rgb = finalColor;
            c.a = s.Alpha;
            return c;
        }

        void surf(Input IN, inout SurfaceOutput o)
        {
            fixed4 tex = tex2D(_MainTex, IN.uv_MainTex);
            float3 combinedColor = lerp(_Color.rgb, tex.rgb, tex.a);
            
            o.Albedo = combinedColor;
            o.Alpha = 1.0;
        }
        ENDCG
    }
    FallBack "Diffuse"
}