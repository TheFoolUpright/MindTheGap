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
            #include "Include/NavigatorCRTOptics.cginc"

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

            float RowNoise(float row, float tick)
            {
                float first = floor(row);
                float blend = smoothstep(0.0, 1.0, frac(row));
                return lerp(Hash(float2(first, tick)), Hash(float2(first + 1.0, tick)), blend);
            }

            half3 SignalPattern(float2 uv, float tick)
            {
                float row = floor(uv.y * 29.0);
                float rowNoise = Hash(float2(row, tick));
                float start = Hash(float2(row + 11.0, tick + 5.0)) * 0.64;
                float end = min(1.0, start + 0.19 + rowNoise * 0.70);
                float bar = step(0.55, rowNoise) * step(start, uv.x) * step(uv.x, end);
                half3 bandColor = lerp(_Cyan.rgb, _Magenta.rgb, step(0.73, rowNoise));
                return _Purple.rgb * (0.10 + rowNoise * 0.12) + bandColor * bar * 0.67;
            }

            fixed4 Frag(Varyings input) : SV_Target
            {
                float time = _Signal.x;
                float strength = _Signal.y;
                float2 uv = NavigatorCRTDeflect(input.uv, 0.045 + 0.035 * strength);
                float tube = NavigatorCRTGlassMask(uv);

                // Analog tearing combines a rolling wave with irregular horizontal displacement.
                float analogTick = floor(time * 21.0);
                float tear = (RowNoise(uv.y * 18.0, analogTick) - 0.5) * 0.30;
                float rollDistance = abs(frac(uv.y - time * 1.45 + 0.5) - 0.5);
                float roll = 1.0 - smoothstep(0.006, 0.064, rollDistance);
                tear += roll * 0.14;

                // Digital corruption alternates between wide dropped blocks and short displaced strips.
                float digitalTick = floor(time * 27.0);
                float2 block = floor(uv * float2(12.0, 21.0));
                float blockNoise = Hash(block + float2(digitalTick * 3.0, digitalTick));
                float corrupt = step(0.88 - strength * 0.18, blockNoise);
                float shift = (Hash(block + digitalTick + 27.0) - 0.5) * corrupt * 0.48;
                float2 signalUV = float2(frac(uv.x + (tear + shift) * strength), uv.y);

                // Sample the interference at separate offsets for each colour channel.
                float split = strength * (0.012 + abs(tear) * 0.16 + corrupt * 0.025);
                half3 red = SignalPattern(float2(frac(signalUV.x + split), signalUV.y), analogTick);
                half3 centre = SignalPattern(signalUV, analogTick);
                half3 blue = SignalPattern(float2(frac(signalUV.x - split), signalUV.y), analogTick);
                half3 color = half3(red.r, centre.g, blue.b);
                color *= lerp(1.0, lerp(0.22, 1.4, step(0.81, blockNoise)), corrupt * strength);

                float grain = Hash(floor(uv * float2(320.0, 200.0)) + digitalTick);
                float row = uv.y * 146.0 - time * 1.7;
                float scan = (0.5 + 0.5 * cos(row * 6.2831853)) * (1.0 - smoothstep(0.25, 0.6, fwidth(row)));
                color += (grain - 0.42) * (0.07 + 0.13 * strength);
                color += (_Cyan.rgb * 0.12 + _Purple.rgb * 0.06) * roll * strength;
                color *= 1.0 - scan * 0.28;
                float2 centred = input.uv * 2.0 - 1.0;
                color *= (1.0 - 0.34 * smoothstep(0.39, 1.56, dot(centred, centred))) * tube;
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
