Shader "Hidden/Gallery/Riddoch"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _MaskInfo, _Response, _Assistance;
            half4 _Background, _MotionTint;
        CBUFFER_END

        float DepthAt(float2 uv)
        {
            return LinearEyeDepth(SampleSceneDepth(saturate(uv)), _ZBufferParams);
        }
        ENDHLSL

        Pass
        {
            Name "Nearby"
            HLSLPROGRAM
            #pragma vertex Full
            #pragma fragment Nearby
            float4 Full(uint id : SV_VertexID) : SV_POSITION { return GetFullScreenTriangleVertexPosition(id); }

            // 空間上只保留少數深度取樣，不重現招牌、牆面或家具的細節。
            float Sense(float2 uv)
            {
                float z = DepthAt(uv);
                return _Assistance.x * (1 - smoothstep(.35, 6, z))
                     + _Assistance.y * (1 - smoothstep(.1, _Assistance.z, z));
            }
            half4 Nearby(float4 p : SV_POSITION) : SV_Target
            {
                if (_Assistance.x + _Assistance.y <= 0) return 0;
                float2 grid = float2(10, 7);
                float2 xy = p.xy * _MaskInfo.xy * grid;
                float2 a = floor(xy) / grid;
                float2 t = smoothstep(0, 1, frac(xy));
                float2 b = rcp(grid);
                float v = lerp(lerp(Sense(a), Sense(a + float2(b.x,0)), t.x),
                               lerp(Sense(a + float2(0,b.y)), Sense(a+b), t.x), t.y);
                return half4(v,v,v,1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Motion"
            Blend One One
            BlendOp Max
            HLSLPROGRAM
            #pragma vertex MotionVert
            #pragma fragment MotionFrag
            struct Source
            {
                float3 world : POSITION;
                float4 shape : TEXCOORD0;
                float4 signal : COLOR;
            };
            struct Blob
            {
                float4 position : SV_POSITION;
                float4 box : TEXCOORD0;
                float4 shape : TEXCOORD1;
                float4 response : TEXCOORD2;
            };
            Blob MotionVert(Source input)
            {
                Blob o;
                float4 p = TransformWorldToHClip(input.world);
                float z = max(.01,p.w);
                float2 scale = abs(float2(UNITY_MATRIX_P._m00, UNITY_MATRIX_P._m11));
                float2 halfSize = min(scale * input.shape.z / z, 1.3);
                float2 delta = max(_MaskInfo.xy * 1.5, scale * input.shape.w / z);
                // 頂點以世界座標投影到各眼，遮罩取樣依渲染目標的像素方向對齊。
                float2 center = p.xy / z;
                #if UNITY_UV_STARTS_AT_TOP
                    center.y = -center.y;
                #endif
                o.box = float4(center * .5 + .5, delta);
                o.shape = float4(input.shape.xy, z, input.shape.w);
                o.response = input.signal;
                p.xy += input.shape.xy * halfSize * z;
                o.position = p;
                return o;
            }
            half4 MotionFrag(Blob i) : SV_Target
            {
                float r2 = dot(i.shape.xy,i.shape.xy);
                clip(1-r2);
                float2 uv = i.position.xy * _MaskInfo.xy;
                float2 center = saturate(i.box.xy);
                float surface = i.shape.z - i.shape.w - .055;
                // 中心被牆擋住時也去除外圍光暈；邊緣再逐像素作一次深度測試。
                clip(DepthAt(center) - surface);
                clip(DepthAt(uv) - surface);
                half3 objectColor = SampleSceneColor(center);
                float2 dx = float2(i.box.z,0), dy = float2(0,i.box.w);
                half3 surround = .25h * (SampleSceneColor(saturate(center+dx)) +
                    SampleSceneColor(saturate(center-dx)) + SampleSceneColor(saturate(center+dy)) +
                    SampleSceneColor(saturate(center-dy)));
                half a = Luminance(objectColor);
                half b = Luminance(surround);
                float contrast = abs(a-b) / max(.05h, a+b);
                float weight = lerp(_Response.y, 1, saturate(contrast * _Response.x));
                weight = lerp(weight, 1, i.response.y);
                float soft = 1 - smoothstep(lerp(.58,.005,_MaskInfo.z),1,r2);
                float value = i.response.x * weight * soft * soft;
                half3 color = lerp(half3(1,1,1), saturate(objectColor / max(.05h, a)), _Response.z);
                return half4(color * value,1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Composite"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Composite
            half3 SampleMask(float2 uv)
            {
                return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb;
            }
            half4 Composite(Varyings i) : SV_Target
            {
                float2 uv = i.texcoord;
                float2 d = _MaskInfo.xy * (_MaskInfo.z * 1.6);
                half3 m = SampleMask(uv) * .4h;
                m += .15h * (SampleMask(uv+d) + SampleMask(uv-d) +
                    SampleMask(uv+float2(d.x,-d.y)) + SampleMask(uv+float2(-d.x,d.y)));
                return half4(lerp(_Background.rgb, _MotionTint.rgb, saturate(m * _MaskInfo.w)), 1);
            }
            ENDHLSL
        }
    }
}
