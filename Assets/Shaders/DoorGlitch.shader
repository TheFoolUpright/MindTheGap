Shader "MindTheGap/DoorGlitch"
{
    Properties
    {
        [MainTexture] _BaseMap ("Wall Texture", 2D) = "white" {}
        [MainColor] _BaseColor ("Wall Color", Color) = (1, 1, 1, 1)
        _GoldFringe ("Gold Fringe", Color) = (1, 0.83, 0.35, 1)
        _PurpleFringe ("Purple Fringe", Color) = (0.62, 0.51, 0.97, 1)
        _GlitchBands ("Coverage, Bands, Distortion, Seed", Vector) = (0, 10, 0.65, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _GoldFringe;
            half4 _PurpleFringe;
            float4 _GlitchBands;
            float4x4 _DoorWorldToLocal;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float2 uv : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            half3 normalWS : TEXCOORD1;
            float2 uv : TEXCOORD2;
            half fogFactor : TEXCOORD3;
            UNITY_VERTEX_OUTPUT_STEREO
        };

        Varyings Vert(Attributes input)
        {
            Varyings output = (Varyings)0;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
            VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
            output.positionCS = position.positionCS;
            output.positionWS = position.positionWS;
            output.normalWS = TransformObjectToWorldNormal(input.normalOS);
            output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
            output.fogFactor = ComputeFogFactor(position.positionCS.z);
            return output;
        }

        float BandNoise(float band)
        {
            return frac(sin(band * 12.9898 + _GlitchBands.w * 1.173) * 43758.5453);
        }

        float GlitchMask(float3 positionWS, out float bandPosition)
        {
            float3 doorSpace = mul(_DoorWorldToLocal, float4(positionWS, 1)).xyz;
            float row = saturate(doorSpace.y + 0.5) * _GlitchBands.y;
            bandPosition = frac(row);
            float noise = BandNoise(floor(row));
            // Some strips also break into horizontal blocks as the wall assembles or tears away.
            float block = floor((doorSpace.x + 0.5) * 7 + noise);
            float threshold = lerp(noise, BandNoise(floor(row) + block * 3.42), 0.28 * _GlitchBands.z);
            clip(_GlitchBands.x - threshold - 0.0001);
            return noise;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float bandPosition;
                float noise = GlitchMask(input.positionWS, bandPosition);
                half distortion = _GlitchBands.z * (1 - smoothstep(0.65, 1, _GlitchBands.x));
                float2 shear = float2((noise - 0.5) * 0.028 * distortion, 0);
                half edge = (1 - smoothstep(0.035, 0.15, min(bandPosition, 1 - bandPosition))) * distortion;

                InputData lighting = (InputData)0;
                lighting.positionWS = input.positionWS;
                lighting.positionCS = input.positionCS;
                lighting.normalWS = NormalizeNormalPerPixel(input.normalWS);
                lighting.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                lighting.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                lighting.vertexLighting = VertexLighting(input.positionWS, lighting.normalWS);
                lighting.bakedGI = SampleSH(lighting.normalWS);
                lighting.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                lighting.shadowMask = half4(1, 1, 1, 1);

                SurfaceData wall = (SurfaceData)0;
                wall.albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv + shear).rgb * _BaseColor.rgb;
                wall.emission = lerp(_GoldFringe.rgb, _PurpleFringe.rgb, noise) * edge * 0.65;
                wall.occlusion = 1;
                wall.alpha = 1;
                half4 color = UniversalFragmentPBR(lighting, wall);
                color.rgb = MixFog(color.rgb, input.fogFactor);
                return color;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing

            half DepthFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float bandPosition;
                GlitchMask(input.positionWS, bandPosition);
                return input.positionCS.z;
            }
            ENDHLSL
        }
    }
}
