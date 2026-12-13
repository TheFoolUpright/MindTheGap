Shader "MindTheGap/WallPulse"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-20" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Offset -1, -1
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4x4 _WallSpace;
                float4 _Grid;
                float _Elapsed, _Strength, _Strips;
            CBUFFER_END

            struct Input
            {
                float3 pos : POSITION;
                float3 normal : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Output
            {
                float4 pos : SV_POSITION;
                float3 local : TEXCOORD0;
                float facing : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Output Vert(Input v)
            {
                Output o = (Output)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 world = TransformObjectToWorld(v.pos);
                o.pos = TransformWorldToHClip(world);
                o.local = mul(_WallSpace, float4(world, 1)).xyz;
                float3 normal = TransformObjectToWorldNormal(v.normal);
                o.facing = abs(dot(normal, normalize(_WallSpace[2].xyz)));
                return o;
            }

            half3 Palette(float index)
            {
                float id = floor(frac(index / 5.0 + 0.001) * 5.0);
                if (id < 1) return half3(0.973,0.658,0.100);
                if (id < 2) return half3(0.337,0.223,0.930);
                if (id < 3) return half3(0.001,0.533,0.991);
                if (id < 4) return half3(0.913,0.332,0.008);
                return half3(0.896,0.009,0.209);
            }

            half4 Frag(Output i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 uv = i.local.xy + 0.5;
                float2 grid = uv * _Grid.xy;
                float wave = 0;
                if (_Strips > 0.5)
                {
                    grid.y *= 1.6;
                    grid.x = grid.x * 0.55 + frac(floor(grid.y) * 0.618);
                    wave = uv.y * 3.0;
                }
                float2 cell = floor(grid);
                float noise = frac(dot(cell, float2(0.38197,0.72361)) + _Grid.z);
                float phase = _Elapsed * _Grid.w - wave * 0.47 + noise * 0.65 + _Grid.z;
                float pulse = sin(frac(phase) * 3.141593);
                float2 border = min(frac(grid), 1.0 - frac(grid));
                float mask = smoothstep(0.01,0.075,min(border.x,border.y));
                mask *= smoothstep(0.75,0.96,i.facing);
                mask *= 1.0 - smoothstep(0.46,0.50,abs(i.local.x));
                half3 tint = Palette(floor(noise * 5) + floor(phase));
                if (_Strips < 0.5)
                {
                    // Tiles at the same distance light up together.
                    float2 center = (cell + 0.5) / _Grid.xy;
                    float radius = length((center - 0.5) * float2(2.0, 3.0));
                    float time = _Elapsed * _Grid.w;
                    float front = time - radius * 1.15;
                    float ring = frac(front / 2.65);
                    float glow = 1.0 - smoothstep(0.06, 0.46, abs(ring * 2.65 - 0.46));
                    glow *= step(0.0, front);
                    float hue = time * 0.86 - radius * 0.45 + noise * 0.24;
                    tint = lerp(Palette(floor(hue)), Palette(floor(hue) + 1), smoothstep(0, 1, frac(hue)));
                    return half4(tint, mask * glow * _Strength);
                }
                return half4(tint, mask * pulse * pulse * _Strength);
            }
            ENDHLSL
        }
    }
}
