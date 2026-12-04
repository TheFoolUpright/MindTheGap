Shader "MindTheGap/Explorer Transition"
{
    Properties
    {
        [HideInInspector] _Tint ("Warning Tint", Color) = (1, 1, 1, 0)
        [HideInInspector] _Amounts ("Warning, Spin, White", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Explorer Transition"
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                float4 _Amounts;
            CBUFFER_END

            half4 Fragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                if (_Amounts.z >= 1.0)
                    return half4(1, 1, 1, 1);

                float2 scale = _BlitScaleBias.xy;
                float2 uv = (input.texcoord - _BlitScaleBias.zw) / scale;
                float2 centered = uv * 2.0 - 1.0;
                float radiusSquared = dot(centered, centered);
                float edge = smoothstep(0.12, 1.25, radiusSquared);

                // Keep the centre readable during the warning, then twist and shrink the view.
                centered *= 1.0 - 0.12 * _Amounts.x * min(radiusSquared, 2.0);
                float angle = _Amounts.y * (0.18 + edge * 0.65);
                float sine, cosine;
                sincos(angle, sine, cosine);
                centered = float2(cosine * centered.x - sine * centered.y,
                                  sine * centered.x + cosine * centered.y);
                centered /= lerp(1.0, 0.25, _Amounts.y);

                float2 warpedUV = saturate(centered * 0.5 + 0.5) * scale + _BlitScaleBias.zw;
                half4 scene = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, warpedUV);
                scene.rgb = lerp(scene.rgb, scene.rgb * 0.72h + _Tint.rgb * 0.28h,
                                 _Tint.a * _Amounts.x * edge);

                float extent = max(abs(centered.x), abs(centered.y));
                float outside = smoothstep(0.87, 1.12, extent) * _Amounts.y;
                return lerp(scene, half4(1, 1, 1, 1), max(outside, _Amounts.z));
            }
            ENDHLSL
        }
    }
}
