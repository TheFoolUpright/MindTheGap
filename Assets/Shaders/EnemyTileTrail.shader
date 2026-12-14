Shader "MindTheGap/EnemyTileTrail"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+15" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back
            Offset -1, -1
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4x4 _ToCell;
                float4 _Settings;
                float _Iterations;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 cell : TEXCOORD0;
                float3 normalCell : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 world = TransformObjectToWorld(v.positionOS);
                o.positionCS = TransformWorldToHClip(world);
                o.cell = mul(_ToCell, float4(world, 1)).xyz;
                o.normalCell = mul((float3x3)_ToCell, TransformObjectToWorldNormal(v.normalOS));
                return o;
            }

            // Flat sRGB swatches from MTG_atlas.png, also used by MTGWallPulse.
            float3 MTGPalette(float phase)
            {
                const float3 yellow = float3(252, 212, 89) / 255.0;
                const float3 orange = float3(245, 156, 22) / 255.0;
                const float3 pink   = float3(243, 24, 126) / 255.0;
                const float3 violet = float3(157, 130, 247) / 255.0;
                const float3 cyan   = float3(3, 193, 254) / 255.0;

                float band = frac(phase) * 5.0;
                float blend = smoothstep(0.0, 1.0, frac(band));
                if (band < 1.0) return lerp(yellow, orange, blend);
                if (band < 2.0) return lerp(orange, pink, blend);
                if (band < 3.0) return lerp(pink, violet, blend);
                if (band < 4.0) return lerp(violet, cyan, blend);
                return lerp(cyan, yellow, blend);
            }

            // Adapted from kishimisu, "An introduction to Shader Art Coding"
            // https://www.shadertoy.com/view/mtyGWy
            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float3 p = input.cell * (2.0 / _Settings.x);
                clip(1.0001 - max(abs(p.x), abs(p.z)));
                float3 n = abs(input.normalCell);
                float2 uv = p.xz;
                if (max(n.x, n.z) > n.y)
                {
                    uv = p.xy;
                    if (n.x > n.z) uv = p.zy;
                }
                uv *= _Settings.y;
                float t = _Settings.z;
                float radius = length(uv);
                float falloff = exp(-radius);
                float3 color = 0;
                float totalWeight = 0;
                [unroll]
                for (int i = 0; i < 4; ++i)
                {
                    if (i >= _Iterations) break;
                    uv = frac(uv * 1.5) - 0.5;
                    float d = length(uv) * falloff;
                    float3 col = MTGPalette(radius + i * 0.4 + t * 0.4);
                    d = abs(sin(d * 8.0 + t) / 8.0);
                    float weight = pow(0.01 / max(d, 0.0001), 1.2);
                    color += col * weight;
                    totalWeight += weight;
                }
                // Preserve dim areas and prevent bright overlaps from clipping to white.
                color /= max(1.0, totalWeight);
                #ifndef UNITY_COLORSPACE_GAMMA
                    color = SRGBToLinear(color);
                #endif
                return half4(color, _Settings.w);
            }
            ENDHLSL
        }
    }
}
