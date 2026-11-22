Shader "MindTheGap/Metro Spin"
{
    Properties
    {
        [PerRendererData] _MainTex ("UI Texture", 2D) = "white" {}
        _Dark ("Near Black", Color) = (0.09, 0.09, 0.09, 1)
        _Mid ("Charcoal Gray", Color) = (0.26, 0.26, 0.26, 1)
        _Light ("Medium Gray", Color) = (0.52, 0.52, 0.52, 1)
        _Groups ("Three-Ray Groups", Range(2, 14)) = 8
        _Speed ("Turns Per Minute", Range(-10, 10)) = 1.5
        _Aspect ("Panel Aspect Ratio", Float) = 2
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-10" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Dark;
                half4 _Mid;
                half4 _Light;
                float _Groups;
                float _Speed;
                float _Aspect;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 offset = (input.uv - 0.5) * float2(_Aspect, 1.0);
                float angle = atan2(offset.y, offset.x + 0.000001);
                float rotation = _Time.y * (_Speed / 60.0);
                float radius = length(offset);
                float groups = round(_Groups);
                float phase = frac((angle / TWO_PI - rotation) * groups + 0.5) - 0.5;
                float pixel = length(fwidth(offset));
                float edge = clamp(pixel * groups / (TWO_PI * max(radius, pixel)), 0.001, 0.08);
                float mid = smoothstep(-edge, edge, phase);
                float light = smoothstep(1.0 / 3.0 - edge, 1.0 / 3.0 + edge, phase)
                            + 1.0 - smoothstep(-1.0 / 3.0 - edge, -1.0 / 3.0 + edge, phase);
                half4 rayColor = lerp(lerp(_Dark, _Mid, mid), _Light, saturate(light));
                float falloff = smoothstep(0.07, 0.22, radius)
                              * (1.0 - smoothstep(0.38, 0.72, radius));
                return lerp(_Dark, rayColor, falloff * 0.65);
            }
            ENDHLSL
        }
    }
}
