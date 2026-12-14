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

            // Adapted from kishimisu, "An introduction to Shader Art Coding"
            // https://www.shadertoy.com/view/mtyGWy
            // Cosine palette by Inigo Quilez: https://iquilezles.org/articles/palettes/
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
                [unroll]
                for (int i = 0; i < 4; ++i)
                {
                    if (i >= _Iterations) break;
                    uv = frac(uv * 1.5) - 0.5;
                    float d = length(uv) * falloff;
                    float3 col = 0.5 + 0.5 * cos(6.28318 *
                        (radius + i * 0.4 + t * 0.4 + float3(0.263, 0.416, 0.557)));
                    d = abs(sin(d * 8.0 + t) / 8.0);
                    color += col * pow(0.01 / max(d, 0.0001), 1.2);
                }
                color = saturate(color);
                #ifndef UNITY_COLORSPACE_GAMMA
                    color = SRGBToLinear(color);
                #endif
                return half4(color, _Settings.w);
            }
            ENDHLSL
        }
    }
}
