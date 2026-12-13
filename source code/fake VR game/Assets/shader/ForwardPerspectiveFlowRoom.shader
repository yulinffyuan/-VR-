Shader "ChatGPT/Forward Perspective Flow Room"
{
    Properties
    {
        _BaseColor ("Background", Color) = (1, 1, 1, 1)
        _GuideColor ("Guide Color", Color) = (0.78, 0.78, 0.78, 1)
        _FlowColor ("Moving Flow Color", Color) = (0, 0, 0, 1)
        _VanishingPoint ("Fixed World Vanishing Point", Vector) = (0, 1.6, 0, 1)
        _RoomRadius ("Room Radius", Float) = 5
        _OriginRadius ("Emission Circle Radius", Range(0, 8)) = 0.25
        _RayCount ("Angular Guide Count", Range(4, 96)) = 32
        _RayWidth ("Guide Width", Range(0.005, 0.2)) = 0.035
        _GuideStrength ("Guide Strength", Range(0, 1)) = 0
        _StarsPerDirection ("Streaks Per Angular Sector", Range(1, 8)) = 5
        _FlowSpeed ("Outward Flow Speed", Range(0, 8)) = 0.7
        _StarCoreSize ("Star Core Size", Range(0.001, 0.05)) = 0.009
        _StarTrailLength ("Streak Length", Range(0, 3)) = 3
        _StarTrailWidth ("Streak Width", Range(0.005, 0.2)) = 0.06
        _FlowRange ("Outward Travel Distance", Range(0.5, 6)) = 6
        _RandomSeed ("Random Seed", Float) = 13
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

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _GuideColor;
                float4 _FlowColor;
                float4 _VanishingPoint;
                float _RoomRadius;
                float _OriginRadius;
                float _RayCount;
                float _RayWidth;
                float _GuideStrength;
                float _StarsPerDirection;
                float _FlowSpeed;
                float _StarCoreSize;
                float _StarTrailLength;
                float _StarTrailWidth;
                float _FlowRange;
                float _RandomSeed;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                VertexPositionInputs positions = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = positions.positionCS;
                output.positionWS = positions.positionWS;
                return output;
            }

            float Hash12(float2 p)
            {
                return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float3 fromOrigin = input.positionWS - _VanishingPoint.xyz;
                float3 surfaceNormal = normalize(cross(ddx(input.positionWS), ddy(input.positionWS)));
                float3 onSurface = fromOrigin - surfaceNormal * dot(fromOrigin, surfaceNormal);
                float surfaceDistance = length(onSurface);
                float ringEdgeAA = max(fwidth(surfaceDistance), 0.005);
                float outsideEmitter = smoothstep(_OriginRadius - ringEdgeAA, _OriginRadius + ringEdgeAA, surfaceDistance);
                float radialPosition = max(surfaceDistance - _OriginRadius, 0.0) / max(_RoomRadius, 0.01);

                // Project the one shared world origin onto this face, then build
                // streaks along that face so the whole wall displays each trail.
                float3 referenceAxis = abs(surfaceNormal.y) < 0.95 ? float3(0, 1, 0) : float3(0, 0, 1);
                float3 axisU = normalize(cross(referenceAxis, surfaceNormal));
                float3 axisV = cross(surfaceNormal, axisU);
                float2 planeVector = float2(dot(onSurface, axisU), dot(onSurface, axisV));
                float angle = atan2(planeVector.y, planeVector.x);
                int sectorCount = max(4, (int)round(_RayCount));
                float sectorWidth = 6.28318530718 / sectorCount;
                int baseSector = (int)floor(frac(angle / 6.28318530718 + 0.5) * sectorCount);

                float starMask = 0.0;
                float angularAA = max(fwidth(angle) * max(radialPosition, 0.01), 0.001);
                float radialAA = max(fwidth(radialPosition), 0.001);

                [unroll(3)]
                for (int sectorOffset = -1; sectorOffset <= 1; sectorOffset++)
                {
                    int sector = (baseSector + sectorOffset + sectorCount) % sectorCount;
                    float sectorSeed = (float)sector + _RandomSeed;

                    [unroll(8)]
                    for (int starIndex = 0; starIndex < 8; starIndex++)
                    {
                        if (starIndex >= (int)_StarsPerDirection) continue;
                        float angleJitter = Hash12(float2(sectorSeed, starIndex + 17.31));
                        float starAngle = (sector + angleJitter) * sectorWidth - 3.14159265359;
                        float angleDifference = atan2(sin(angle - starAngle), cos(angle - starAngle));
                        float crossTrackDistance = abs(angleDifference) * max(radialPosition, 0.01);
                        float launchPhase = Hash12(float2(sectorSeed + 9.2, starIndex + 81.3));
                        float travelPhase = frac(_Time.y * _FlowSpeed + launchPhase);
                        float starRadius = pow(travelPhase, 1.7) * _FlowRange;
                        float behindStar = starRadius - radialPosition;
                        float alongTrail = smoothstep(0.0, max(radialAA, 0.001), behindStar)
                            * (1.0 - smoothstep(_StarTrailLength, _StarTrailLength + max(radialAA, 0.001), behindStar));
                        float trailHalfWidth = max(_StarTrailWidth * max(radialPosition, 0.08), angularAA);
                        float acrossTrail = 1.0 - smoothstep(trailHalfWidth, trailHalfWidth + angularAA, crossTrackDistance);
                        float trailTaper = smoothstep(0.0, 0.12, 1.0 - behindStar / max(_StarTrailLength, 0.001));
                        float tail = alongTrail * acrossTrail * trailTaper;

                        // A compact bright head makes each long tapered streak read as a meteor.
                        float headDistance = sqrt(behindStar * behindStar + crossTrackDistance * crossTrackDistance);
                        float head = 1.0 - smoothstep(_StarCoreSize, _StarCoreSize + max(radialAA, angularAA), headDistance);
                        starMask = max(starMask, max(tail, head) * outsideEmitter);
                    }
                }

                float rayCoordinate = angle * (_RayCount / 6.28318530718);
                float distanceToRay = abs(frac(rayCoordinate + 0.5) - 0.5);
                float guideAA = max(fwidth(rayCoordinate), 0.0005);
                float guideMask = 1.0 - smoothstep(_RayWidth, _RayWidth + guideAA, distanceToRay);
                guideMask *= smoothstep(0.015, 0.06, radialPosition);

                half3 color = lerp(_BaseColor.rgb, _GuideColor.rgb, guideMask * _GuideStrength);
                color = lerp(color, _FlowColor.rgb, saturate(starMask));
                return half4(color, _BaseColor.a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
