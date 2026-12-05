Shader "MindTheGap/Metro Tunnel Fog"
{
    Properties
    {
        [HideInInspector] _FogColor ("Fog Color", Color) = (0.06, 0.29, 0.22, 1)
        [HideInInspector] _FogSettings ("Tunnel Density, Clear Distance, Edge Fade, Maze Density", Vector) = (0.085, 2, 1.5, 0)
        [HideInInspector] _FogBoxMin ("Fog Box Minimum", Vector) = (0, 0, 0, 0)
        [HideInInspector] _FogBoxMax ("Fog Box Maximum", Vector) = (0, 0, 0, 0)
        [HideInInspector] _MazeFogColor ("Maze Fog Color", Color) = (0.15, 0.20, 0.22, 1)
        [HideInInspector] _MazeBoxMin ("Maze Box Minimum", Vector) = (0, 0, 0, 0)
        [HideInInspector] _MazeBoxMax ("Maze Box Maximum", Vector) = (0, 0, 0, 0)
        [HideInInspector] _CabinBoxMin ("Cabin Box Minimum and Enabled", Vector) = (0, 0, 0, 0)
        [HideInInspector] _CabinBoxMax ("Cabin Box Maximum", Vector) = (0, 0, 0, 0)
        [HideInInspector] _CabinFogColor ("Cabin Fog Color", Color) = (0.082, 0.098, 0.12, 1)
        [HideInInspector] _CabinFogSettings ("Cabin Density and Clear Distance", Vector) = (0, 0.35, 0, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Metro Tunnel Fog"
            ZWrite Off
            ZTest Always
            Cull Off
            Blend One OneMinusSrcAlpha, Zero One

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _FogColor;
                float4 _FogSettings;
                float4 _FogBoxMin;
                float4 _FogBoxMax;
                half4 _MazeFogColor;
                float4 _MazeBoxMin;
                float4 _MazeBoxMax;
                float4 _CabinBoxMin;
                float4 _CabinBoxMax;
                half4 _CabinFogColor;
                float4 _CabinFogSettings;
            CBUFFER_END

            float2 IntersectFogBox(float3 origin, float3 direction, float3 inverseDirection,
                                   float3 boxMin, float3 boxMax)
            {
                bool3 parallel = abs(direction) < 0.00001;
                if ((parallel.x && (origin.x < boxMin.x || origin.x > boxMax.x)) ||
                    (parallel.y && (origin.y < boxMin.y || origin.y > boxMax.y)) ||
                    (parallel.z && (origin.z < boxMin.z || origin.z > boxMax.z)))
                    return 0;

                float3 lo = (boxMin - origin) * inverseDirection;
                float3 hi = (boxMax - origin) * inverseDirection;
                float3 entry = lerp(min(lo, hi), -1e20, (float3)parallel);
                float3 exitDistances = lerp(max(lo, hi), 1e20, (float3)parallel);
                return float2(max(entry.x, max(entry.y, entry.z)),
                              min(exitDistances.x, min(exitDistances.y, exitDistances.z)));
            }

            float DistanceOutsideCabin(float2 segment, float2 cabin)
            {
                float distance = max(0, segment.y - segment.x);
                // Remove only the part of the ray inside the carriage. Rays looking
                // through a window can still accumulate fog beyond the carriage wall.
                return distance - max(0, min(segment.y, cabin.y) - max(segment.x, cabin.x));
            }

            half4 FogFromDepth(float opticalDepth, half3 color)
            {
                half opacity = 1 - exp(-opticalDepth);
                return half4(color * opacity, opacity);
            }

            half4 FogOver(half4 front, half4 behind)
            {
                return front + behind * (1 - front.a);
            }

            half4 Fog(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = GetNormalizedScreenSpaceUV(input.positionCS);
                float depth = SampleSceneDepth(uv);
                #if UNITY_REVERSED_Z
                    depth = max(depth, 0.00001);
                    const float nearDepth = 1.0;
                #else
                    depth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, min(depth, 0.99999));
                    const float nearDepth = UNITY_NEAR_CLIP_VALUE;
                #endif
                float3 scenePoint = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);
                float3 origin = GetCameraPositionWS();
                if (unity_OrthoParams.w > 0.5)
                    origin = ComputeWorldSpacePosition(uv, nearDepth, UNITY_MATRIX_I_VP);

                float3 ray = scenePoint - origin;
                float sceneDistance = max(length(ray), 0.0001);
                float3 direction = ray / sceneDistance;
                float3 inverseDirection = lerp(-1.0, 1.0, step(0, direction))
                    / max(abs(direction), 0.00001);
                float2 tunnel = IntersectFogBox(origin, direction, inverseDirection, _FogBoxMin.xyz, _FogBoxMax.xyz);
                float2 maze = IntersectFogBox(origin, direction, inverseDirection, _MazeBoxMin.xyz, _MazeBoxMax.xyz);
                float2 cabin = 0;
                if (_CabinBoxMin.w > 0.5)
                    cabin = IntersectFogBox(origin, direction, inverseDirection, _CabinBoxMin.xyz, _CabinBoxMax.xyz);

                tunnel = float2(max(tunnel.x, _FogSettings.y), min(tunnel.y, sceneDistance));
                maze = float2(max(maze.x, _FogSettings.y), min(maze.y, sceneDistance));
                float tunnelDistance = DistanceOutsideCabin(tunnel, cabin);
                float tunnelRate = _FogSettings.x * smoothstep(0, _FogSettings.z, tunnelDistance);
                float cabinDistance = max(0, min(cabin.y, sceneDistance) - max(cabin.x, _CabinFogSettings.y));
                half4 tunnelFog;
                if (_CabinFogSettings.x > 0 && cabinDistance > 0)
                {
                    // A ray entering the carriage from the tunnel can see fog on both sides.
                    float nearDistance = clamp(cabin.x - tunnel.x, 0, tunnelDistance);
                    half4 nearFog = FogFromDepth(nearDistance * tunnelRate, _FogColor.rgb);
                    half4 cabinFog = FogFromDepth(cabinDistance * _CabinFogSettings.x, _CabinFogColor.rgb);
                    half4 farFog = FogFromDepth((tunnelDistance - nearDistance) * tunnelRate, _FogColor.rgb);
                    tunnelFog = FogOver(nearFog, FogOver(cabinFog, farFog));
                }
                else
                {
                    tunnelFog = FogFromDepth(tunnelDistance * tunnelRate, _FogColor.rgb);
                }

                float mazeDistance = DistanceOutsideCabin(maze, cabin);
                float mazeDepth = mazeDistance * _FogSettings.w * smoothstep(0, _FogSettings.z, mazeDistance);
                half4 mazeFog = FogFromDepth(mazeDepth, _MazeFogColor.rgb);
                return tunnel.x <= maze.x ? FogOver(tunnelFog, mazeFog) : FogOver(mazeFog, tunnelFog);
            }
            ENDHLSL
        }
    }
}
