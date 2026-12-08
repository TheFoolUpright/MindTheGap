Shader "MindTheGap/Navigator Map Glitch"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _Signal ("Time, Interference, and Coverage", Vector) = (0, 0, 0, 0)
        _Purple ("Purple", Color) = (0.6157, 0.5098, 0.9686, 1)
        _Cyan ("Cyan", Color) = (0.0118, 0.7569, 0.9961, 1)
        _Magenta ("Magenta", Color) = (0.9529, 0.0941, 0.4941, 1)
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" }
        Cull Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct Attributes
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 canvasPosition : TEXCOORD1;
                fixed4 color : COLOR;
            };

            float4 _Signal;
            float4 _ClipRect;
            fixed4 _Purple;
            fixed4 _Cyan;
            fixed4 _Magenta;

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(input.vertex);
                output.uv = input.uv;
                output.canvasPosition = input.vertex.xy;
                output.color = input.color;
                return output;
            }

            float Hash(float2 p)
            {
                return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
            }

            fixed4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float tick = floor(_Signal.x * 17.0);
                float row = floor(uv.y * 34.0);
                float rowNoise = Hash(float2(row, tick));
                float bandStart = Hash(float2(row + 11.0, tick + 5.0)) * 0.72;
                float bandEnd = bandStart + 0.18 + rowNoise * 0.72;
                float distortedX = frac(uv.x + (rowNoise - 0.5) * 0.37 * _Signal.y);
                float bar = step(0.79 - _Signal.y * 0.32, rowNoise)
                    * step(bandStart, distortedX) * step(distortedX, bandEnd);
                float scan = 1.0 - smoothstep(0.005, 0.13, abs(uv.y - frac(_Signal.x * 1.8)));
                float grain = Hash(floor(uv * float2(320.0, 180.0)) + tick);
                float stripe = 1.0 - step(0.35, frac(uv.y * 158.0));
                float block = Hash(float2(floor(distortedX * 25.0), floor(uv.y * 46.0)) + tick);
                float edge = smoothstep(0.68, 0.98, frac(uv.y * 34.0 + distortedX * 0.06));
                float3 split = lerp(_Cyan.rgb, _Magenta.rgb, edge);
                float3 color = lerp(_Purple.rgb * 0.13, _Magenta.rgb * 0.23, rowNoise);
                color += split * bar * (0.32 + stripe * 0.24 + edge * 0.28) * _Signal.y;
                color += _Cyan.rgb * scan * (0.13 + stripe * 0.15);
                color += _Purple.rgb * (step(0.88, block) * 0.13 + grain * 0.09);
                color *= 0.80 + 0.20 * stripe;
                float opacity = _Signal.z;

                #ifdef UNITY_UI_CLIP_RECT
                opacity *= UnityGet2DClipping(input.canvasPosition, _ClipRect);
                #endif
                return fixed4(saturate(color) * input.color.rgb, opacity * input.color.a);
            }
            ENDCG
        }
    }
}
