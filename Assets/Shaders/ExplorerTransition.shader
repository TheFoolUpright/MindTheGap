Shader "MindTheGap/Explorer Transition"
{
    Properties
    {
        [HideInInspector] _Tint ("Warning Tint", Color) = (1, 1, 1, 0)
        [HideInInspector] _Amounts ("Warning, Spin, White", Vector) = (0, 0, 0, 0)
        [HideInInspector] _TintShape ("Tint Intensity and Squared Radii", Vector) = (0.75, 0.04, 0.81, 0)
        [HideInInspector] _FisheyeShape ("Fisheye Intensity and Squared Radius", Vector) = (0.22, 0.9025, 0, 0)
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
            float4 _Amounts;
            float4 _TintShape;
            float4 _FisheyeShape;
        CBUFFER_END

        half4 CompositeWarning(float radiusSquared, half4 effect, float white)
        {
            float tintFalloff = smoothstep(_TintShape.y, _TintShape.z, radiusSquared);
            float tintWeight = _Tint.a * _Amounts.x * _TintShape.x * lerp(0.26, 1.0, tintFalloff);
            effect = lerp(effect, half4(_Tint.rgb, 1), tintWeight);
            return lerp(effect, half4(1, 1, 1, 1), white);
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
                return CompositeWarning(dot(centered, centered), half4(0, 0, 0, 0), _Amounts.z);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Spin Distortion"

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Distort

            half4 Distort(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 scale = _BlitScaleBias.xy;
                float2 uv = (input.texcoord - _BlitScaleBias.zw) / scale;
                float2 centered = uv * 2.0 - 1.0;
                float radiusSquared = dot(centered, centered);
                float edge = smoothstep(0.12, 1.25, radiusSquared);

                // Hold the frame still initially, then build the twist and pull.
                float morph = _Amounts.y;
                float fisheyeFalloff = saturate(radiusSquared / _FisheyeShape.y);
                centered *= 1.0 - _FisheyeShape.x * _Amounts.x * fisheyeFalloff * smoothstep(0.0, 0.35, morph);
                float angle = morph * morph * (4.8 + edge * 1.9);
                float sine, cosine;
                sincos(angle, sine, cosine);
                centered = float2(cosine * centered.x - sine * centered.y,
                                  sine * centered.x + cosine * centered.y);
                centered /= lerp(1.0, 0.12, smoothstep(0.0, 1.0, morph));

                float2 warpedUV = saturate(centered * 0.5 + 0.5) * scale + _BlitScaleBias.zw;
                half3 warpedScene = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, warpedUV).rgb;
                float extent = max(abs(centered.x), abs(centered.y));
                float outside = smoothstep(0.88, 1.12, extent) * smoothstep(0.0, 0.55, morph);
                warpedScene *= lerp(1.0, 0.12, outside);
                return CompositeWarning(radiusSquared, half4(warpedScene, 1), _Amounts.z);
            }
            ENDHLSL
        }
    }
}
