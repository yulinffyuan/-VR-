Shader "Gallery/LSD West Passage"
{
    Properties
    {
        [PerRendererData] _MainTex ("Painting", 2D) = "white" {}
        [HideInInspector] _Kind ("Surface", Float) = 0
        [HideInInspector] _Amber ("Amber", Color) = (1,.65,.055,1)
        [HideInInspector] _Azure ("Azure", Color) = (.02,.68,1,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off ZWrite Off ZTest LEqual
            Offset -1, -2
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _Motion, _Layout, _Trail, _Reach, _Wash;
                half4 _Amber, _Azure;
                float _Kind;
            CBUFFER_END
            struct Attr { float4 positionOS:POSITION; float2 uv:TEXCOORD0; };
            struct Vary { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; float3 world:TEXCOORD1; };
            Vary Vert(Attr i)
            {
                Vary o;
                float3 v = i.positionOS.xyz;
                if (_Kind == 1) v.xy *= 1 - _Reach.x;
                o.world = TransformObjectToWorld(v);
                o.positionCS = TransformWorldToHClip(o.world);
                o.uv = i.uv;
                return o;
            }

            half4 picture(float2 uv)
            {
                return SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,clamp(uv,.001,.999));
            }

            half4 breathe(float2 uv)
            {
                float2 p = uv-.5;
                float t = _Motion.x;
                float edge = saturate(1-4*p.x*p.x)*saturate(1-4*p.y*p.y);
                half3 base = picture(uv).rgb;
                float pulse = sin(t + base.b*1.7) + .34*sin(1.48*t + p.y*7);
                float2 drift = float2(sin(13*p.y + t + base.r), cos(p.x*17 - .73*t + base.b));
                return picture(uv + edge*_Motion.w*(p*pulse*_Motion.y*3 + drift*_Motion.z));
            }

            half4 mane(float2 uv)
            {
                float2 p = uv-float2(.422,.548);
                float2 a = (uv-float2(.259,.55))*float2(1,1.5);
                float2 b = (uv-float2(.567,.577))*float2(1,1.5);
                float eyes = smoothstep(.038,.135,min(length(a),length(b)));
                float t = _Motion.x;
                float r = length(p);
                float2 radial = p/max(.001,r);
                float wave = sin(32*r-2*t + 4*radial.x) + .45*sin(55*p.y-t);
                float2 d = radial*wave + float2(-radial.y,radial.x)*.46*cos(34*p.x + t);
                float pulse = smoothstep(0,.09,_Reach.y)*(1-smoothstep(.09,.29,_Reach.y));
                float2 shift = d * _Motion.y * _Motion.w * smoothstep(.03,.44,r) - radial*.045*pulse;
                float edge = smoothstep(.0,.05,min(min(uv.x,uv.y),min(1-uv.x,1-uv.y)));
                return picture(uv + shift*lerp(1,eyes,_Motion.z)*edge);
            }

            // 世界座標以公尺計算，兩眼共用同一圖形，固定在走廊上。
            half4 hall(float3 p)
            {
                float z = p.z - _Layout.w;
                float width = abs(z);
                clip(min(2.51-width,min(-26.52-p.x,p.x-_Layout.z+.09)));
                float t = _Motion.x;
                float d = _Layout.x - p.x;
                float front = _Motion.y;
                // 未通過的區段不做整條走廊的三角函數與取樣。先求導數，再分支。
                float bandAA = min(.23, fwidth(p.x)*.38);
                bool trailVisible = _Wash.x < 1 && p.y < .70 && d > -.9 &&
                    p.x > _Trail.x - _Motion.z && d < front + 1.2;
                bool tunnelVisible = _Reach.w > 0 && p.x < _Reach.x + 1 && p.x > _Reach.y - 4;
                if (_Wash.x <= 0 && !trailVisible && !tunnelVisible) return 0;
                half3 color = _Azure.rgb;
                float alpha = 0;
                UNITY_BRANCH if (trailVisible)
                {
                    float floorMask = 1-smoothstep(.10,.25,p.y);
                    float seal = length(float2(p.x-_Trail.x,z));
                    // 從第一幅畫下緣流至牆腳，再彎向長廊中心。
                    float wall = smoothstep(2.1,2.29,z)*(1-smoothstep(.60,.69,p.y));
                    float drip = abs(d + .045*sin(p.y*13+t));
                    float dripMask = wall * (1-smoothstep(.36,.84,drip)) * smoothstep(.5-p.y,.9-p.y,front);
                    float pathZ = (_Layout.y-_Layout.w)*exp(-max(0,d)*.77) + .28*sin(1.1*d);
                    float across = abs(z-pathZ);
                    float reach = smoothstep(d+.28,d+1.35,front);
                    float band = (1-smoothstep(_Trail.y*.45,_Trail.y,across))*smoothstep(-.85,0,d)
                               * smoothstep(_Trail.x-.35,_Trail.x+.08,p.x);
                    float2 tile = abs(frac(float2(d,z-pathZ)*_Trail.z*.72+.5)-.5);
                    float diamond = tile.x+tile.y;
                    float lines = 1-smoothstep(.018,.066,abs(diamond-.38));
                    float moving = .5+.5*cos(d*4.8-t*2.7+across*3);
                    float flower = 1-smoothstep(.015,.065,abs(seal-_Motion.z*.80));
                    float medallion = (1-smoothstep(_Motion.z*.86,_Motion.z,seal))*
                        (.6+.4*cos(17*seal-t*2)*cos(5*z)*cos(5*(p.x-_Trail.x)));
                    float glyph = max(flower,medallion)*smoothstep(_Layout.x-_Trail.x,_Layout.x-_Trail.x+.8,front);
                    float foot = 1-smoothstep(.15,1.2,length(float2(d,z-2.25)));
                    float paint = max(dripMask,max(foot*smoothstep(.5,1.3,front),
                        max(glyph,band*reach*(.36+.64*max(lines,moving))))*floorMask);
                    color = lerp(_Azure.rgb,_Amber.rgb,saturate(moving*.8+lines*.36+glyph*.33));
                    alpha = paint*_Trail.w;
                }
                UNITY_BRANCH if (tunnelVisible)
                {
                    // 縱向線索只隨玩家實際前進位移變化。停止移動時相位保持不變。
                    float lane = width>2.25 ? p.y : z;
                    float stripe = abs(frac((p.x-_Reach.z)*.66)-.5);
                    float rib = (1-smoothstep(.012,.04+bandAA,stripe)) * (.04/(.04+bandAA));
                    float rail = 1-smoothstep(.015,.045,abs(frac(lane*1.55)-.5));
                    float zone = smoothstep(_Reach.y-4,_Reach.y,p.x)*(1-smoothstep(_Reach.x,_Reach.x+1,p.x));
                    float speed = _Reach.w*zone*(.14+.72*rib+.4*rail);
                    half3 glow = lerp(_Azure.rgb,_Amber.rgb,.5+.4*cos(d*4.8-t*2.7+width*3));
                    color = lerp(glow,lerp(_Azure.rgb,half3(.055,.075,.17),rail),saturate(speed*3));
                    alpha = max(alpha,speed);
                }

                if (_Wash.x > 0)
                {
                    // 以獅子畫為源頭，先向端牆四角散開，接著沿側牆、地面和天花板回流。
                    float depth = max(0,p.x-_Layout.z);
                    float2 q = float2(z,p.y-1.90);
                    float radius = length(q);
                    float2 dir = q / max(.01,radius);
                    float clock = t*_Wash.w;
                    float dist = depth + radius + .24*sin(5*z+clock) + .18*sin(p.y*6);
                    float flood = 1-smoothstep(_Wash.x*71-1.8,_Wash.x*71+.05,dist);
                    float strand = sin((dir.x*21+dir.y*15)*_Wash.z+depth*.27-clock);
                    float wave = sin(dir.y*31*_Wash.z+dist*1.4-clock*1.3+strand);
                    float2 tex = float2(.422,.548)+.355*dir;
                    tex += float2(.06*strand,.065*wave);
                    half3 dye = picture(tex).rgb;
                    dye = lerp(dye,lerp(_Azure.rgb,_Amber.rgb,.5+.5*wave),.20);
                    dye *= 1.06 + .28*strand + .31*wave;
                    // 遠處的密集細紋逐步融成色帶，減少長廊盡頭的閃點。
                    float farFade = smoothstep(12,40,abs(_WorldSpaceCameraPos.x-p.x));
                    half3 distant = lerp(_Azure.rgb,_Amber.rgb,.5+.47*sin(dir.y*6+dir.x*4-clock*.4));
                    dye = lerp(dye,distant,farFade*.94);
                    color = lerp(color,dye,flood);
                    alpha = lerp(alpha,_Wash.y,flood);
                }
                return half4(color,saturate(alpha));
            }
            half4 Frag(Vary i):SV_Target
            {
                if (_Kind == 0) return breathe(i.uv);
                if (_Kind == 1) return mane(i.uv);
                return hall(i.world);
            }
            ENDHLSL
        }
    }
}
