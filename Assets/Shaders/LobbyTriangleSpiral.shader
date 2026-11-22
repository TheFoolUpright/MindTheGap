Shader "MindTheGap/Lobby Triangle Spiral"
{
    Properties
    {
        _Background ("Background", Color) = (0.09019608, 0.09019608, 0.09019608, 1)
        _BandDark ("Dark Band", Color) = (0.18823529, 0.18823529, 0.18823529, 1)
        _BandMid ("Middle Band", Color) = (0.25882353, 0.25882353, 0.25882353, 1)
        _BandLight ("Light Band", Color) = (0.52156863, 0.52156863, 0.52156863, 1)
        _BandWidth ("Band Group Width", Range(0.05, 0.95)) = 0.64
        _BandGap ("Gap Between Bands", Range(0, 0.65)) = 0.3
        _ZoomSpeed ("Zoom Speed", Range(-2, 2)) = 0.36
        _Contrast ("Contrast", Range(0, 1)) = 0.7
        [HideInInspector] _PhaseOffset ("Countdown Phase Offset", Float) = 0
        [HideInInspector] _BlackRadius ("Countdown Black Radius", Float) = -1
        _Aspect ("Plane Width / Height", Float) = 1.7647059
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
                half4 _Background;
                half4 _BandDark;
                half4 _BandMid;
                half4 _BandLight;
                float _BandWidth;
                float _BandGap;
                float _ZoomSpeed;
                float _Contrast;
                float _Aspect;
                float _PhaseOffset;
                float _BlackRadius;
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
                float2 p = (input.uv - 0.5) * float2(_Aspect, 1.0);
                float radius = max(-p.y, 0.5 * p.y + 0.8660254 * abs(p.x));
                float angle = atan2(p.y, p.x + 0.000001) / TWO_PI;
                float phase = 2.0 * log2(max(radius, 0.002)) + angle - _Time.y * _ZoomSpeed - _PhaseOffset;

                // Estimate the pixel footprint without differentiating across the angle seam.
                float edge = clamp(length(fwidth(p)) / max(radius, 0.002) * 1.6, 0.001, 0.25);
                float bandPosition = frac(phase + 0.5) - 0.5;
                float spacing = _BandWidth / 3.0;
                float halfWidth = 0.5 * spacing * (1.0 - _BandGap);
                float dark = 1.0 - smoothstep(halfWidth - edge, halfWidth + edge, abs(bandPosition + spacing));
                float middle = 1.0 - smoothstep(halfWidth - edge, halfWidth + edge, abs(bandPosition));
                float light = 1.0 - smoothstep(halfWidth - edge, halfWidth + edge, abs(bandPosition - spacing));

                half4 bands = (_BandDark - _Background) * dark
                            + (_BandMid - _Background) * middle
                            + (_BandLight - _Background) * light;
                float fade = smoothstep(0.035, 0.22, length(p));
                half4 tunnel = _Background + bands * fade * _Contrast;
                float blackout = 1.0 - smoothstep(_BlackRadius - 0.012, _BlackRadius + 0.012, radius);
                return lerp(tunnel, half4(0, 0, 0, 1), blackout);
            }
            ENDHLSL
        }
    }
}
