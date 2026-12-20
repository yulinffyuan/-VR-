Shader "Hidden/Exhibit/CannabisPerception"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            ZTest Always ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float4 _Focus; // full blur, peripheral blur, central radius, contrast reduction
            float4 _Wave;  // displacement, phase, aspect, overall strength

            half4 SampleSceneColorAt(float2 uv)
            {
                return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float2 aspect = float2(max(.1, _Wave.z), 1);
                float2 q = (uv - .5) * aspect;
                float edge = smoothstep(_Focus.z, _Focus.z + .29, length(q));
                // Low-frequency bending, with a stable centre and no change of FOV.
                if (_Wave.x > 0)
                {
                    // Cross-axis offsets bow vertical frames and horizontal floor seams.
                    float2 bend = sin(q.yx * float2(12, 9) + _Wave.y * float2(1, -.79));
                    bend += .32 * sin(q * 7.1 - _Wave.y * .51 + q.yx * 5.0);
                    float2 border = min(uv, 1.0 - uv) * aspect;
                    float2 delta = bend * (_Wave.x * _Wave.w / 1.32) * smoothstep(.045, .29, length(q));
                    // Keep samples inside the image without stretching its outermost texels.
                    uv += delta * smoothstep(0.0, .08, border) / aspect;
                }
                half4 col = SampleSceneColorAt(uv);
                float radius = max(_Focus.x, _Focus.y * edge) * _Wave.w;
                if (radius > .05)
                {
                    float2 r = radius / (1080.0 * aspect);
                    half4 sum = col * 4;
                    sum += 2 * (SampleSceneColorAt(uv + float2(r.x*.55,0)) + SampleSceneColorAt(uv - float2(r.x*.55,0))
                              + SampleSceneColorAt(uv + float2(0,r.y*.55)) + SampleSceneColorAt(uv - float2(0,r.y*.55)));
                    sum += SampleSceneColorAt(uv + r*.71) + SampleSceneColorAt(uv - r*.71);
                    sum += SampleSceneColorAt(uv + r*float2(.71,-.71)) + SampleSceneColorAt(uv - r*float2(.71,-.71));
                    col = sum * .0625;
                }
                col.rgb = lerp(col.rgb, half3(.18,.18,.18), _Focus.w * _Wave.w);
                return col;
            }
            ENDHLSL
        }
    }
}
