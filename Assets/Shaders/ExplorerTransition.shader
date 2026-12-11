Shader "MindTheGap/Explorer Transition"
{
    Properties
    {
        [HideInInspector] _Tint ("Warning Tint", Color) = (1, 1, 1, 0)
        [HideInInspector] _Amounts ("Warning, Curl, Fade", Vector) = (0, 0, 0, 0)
        [HideInInspector] _TintShape ("Tint Intensity and Squared Radii", Vector) = (0.75, 0.04, 0.81, 0)
        [HideInInspector] _Wisps ("Wisp Intensity and Phase", Vector) = (0.52, 0, 0, 0)
        [HideInInspector] _CurlStrength ("Maximum UV Offset", Float) = 0.085
        [HideInInspector] _FadeColor ("Fade Color", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off
        ZTest Always
        Cull Off
        Blend One OneMinusSrcAlpha, Zero One

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _Tint;
            half4 _FadeColor;
            float4 _Amounts;
            float4 _TintShape;
            float4 _Wisps;
            float _CurlStrength;
        CBUFFER_END

        float Wisp(float2 p, float baseline, float phase)
        {
            float spine = baseline + 0.075 * sin(p.x * 5.2 - phase)
                + 0.028 * sin(p.x * 10.1 + phase * 0.65);
            float distance = abs(p.y - spine);
            float core = 1.0 - smoothstep(0.005, 0.038, distance);
            float haze = 1.0 - smoothstep(0.012, 0.125, distance);
            float ends = smoothstep(-1.0, -0.44, p.x) * (1.0 - smoothstep(0.34, 1.0, p.x));
            return (core * 0.54 + haze * 0.46) * ends;
        }

        half4 CompositeWarning(float2 centered, half4 effect, float fade)
        {
            float radiusSquared = dot(centered, centered);
            float tintFalloff = smoothstep(_TintShape.y, _TintShape.z, radiusSquared);
            float tintWeight = _Tint.a * _Amounts.x * _TintShape.x * lerp(0.26, 1.0, tintFalloff);
            effect = lerp(effect, half4(_Tint.rgb, 1), tintWeight);

            if (_Tint.a * _Amounts.x * _Wisps.x > 0.0 && radiusSquared > 0.25)
            {
                float phase = _Wisps.y;
                float wisps = Wisp(centered, 0.79, phase);
                wisps += Wisp(centered + float2(-0.15, 0.0), 0.91, phase * 0.77 + 1.6) * 0.72;
                wisps += Wisp(-centered, 0.82, phase * 0.91 + 3.1) * 0.88;
                wisps += Wisp(float2(centered.y, -centered.x), 0.87, phase * 0.83 + 4.7) * 0.72;
                wisps += Wisp(float2(-centered.y, centered.x), 0.89, phase * 0.73 + 2.4) * 0.67;
                float wispWeight = saturate(wisps) * smoothstep(0.25, 0.58, radiusSquared)
                    * _Wisps.x * _Tint.a * _Amounts.x * _Amounts.x;
                half3 wispColor = lerp(_Tint.rgb, half3(1, 1, 1), 0.52);
                effect = lerp(effect, half4(wispColor, 1), wispWeight);
            }

            return lerp(effect, half4(_FadeColor.rgb, 1), fade);
        }
        ENDHLSL

        Pass
        {
            Name "Warning and Fade Overlay"

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Overlay

            half4 Overlay(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 centered = input.texcoord * 2.0 - 1.0;
                return CompositeWarning(centered, half4(0, 0, 0, 0), _Amounts.z);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Curl Distortion"

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Distort

            float NoiseCorner(float2 cell)
            {
                return frac(sin(dot(cell, float2(127.1, 311.7))) * 43758.5453);
            }

            // Rotating the analytic gradient of a smooth noise field gives local circulation.
            float2 CurlNoise(float2 p)
            {
                float2 cell = floor(p);
                float2 f = frac(p);
                float2 blend = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
                float2 slope = 30.0 * f * f * (1.0 - f) * (1.0 - f);
                float a = NoiseCorner(cell);
                float b = NoiseCorner(cell + float2(1.0, 0.0));
                float c = NoiseCorner(cell + float2(0.0, 1.0));
                float d = NoiseCorner(cell + 1.0);
                float2 gradient = slope * float2(lerp(b - a, d - c, blend.y), lerp(c - a, d - b, blend.x));
                return float2(gradient.y, -gradient.x);
            }

            half4 Distort(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 scale = _BlitScaleBias.xy;
                float2 uv = (input.texcoord - _BlitScaleBias.zw) / scale;
                float2 centered = uv * 2.0 - 1.0;
                float radiusSquared = dot(centered, centered);
                float morph = _Amounts.y;
                float peripheral = smoothstep(0.14, 0.63, radiusSquared);
                float2 nearestEdge = min(uv, 1.0 - uv);
                float borderMask = smoothstep(0.0, 0.09, min(nearestEdge.x, nearestEdge.y));
                float2 field = uv * 5.0 + float2(0.6, -0.46) * morph;
                float2 curl = CurlNoise(field) + CurlNoise(field * 1.9 + float2(7.5, 2.0)) * 0.24;
                curl /= max(1.0, length(curl));
                float strength = _CurlStrength * smoothstep(0.0, 0.63, morph) * peripheral * borderMask;
                float2 warpedUV = saturate(uv + curl * strength) * scale + _BlitScaleBias.zw;
                half3 warpedScene = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, warpedUV).rgb;
                return CompositeWarning(centered, half4(warpedScene, 1), _Amounts.z);
            }
            ENDHLSL
        }
    }
}
