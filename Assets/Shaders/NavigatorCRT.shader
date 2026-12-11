Shader "MindTheGap/Navigator CRT"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _ScanlineCount ("Horizontal Scanlines", Range(40, 260)) = 150
        _ScanlineStrength ("Scanline Strength", Range(0, 0.4)) = 0.16
        _Curvature ("Tube Curvature", Range(0, 0.1)) = 0.035
        _EdgeShade ("Edge Shading", Range(0, 0.45)) = 0.19
        _PhosphorStrength ("Phosphor Strength", Range(0, 0.15)) = 0.026
        _GlassTint ("Glass Tint", Color) = (0.32, 0.59, 0.72, 1)
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" }
        Cull Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            #include "Include/NavigatorCRTOptics.cginc"

            static const float Tau = 6.28318530718;

            struct Attributes
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 canvasPosition : TEXCOORD1;
                half alpha : TEXCOORD2;
            };

            float _ScanlineCount;
            float _ScanlineStrength;
            float _Curvature;
            float _EdgeShade;
            float _PhosphorStrength;
            half4 _GlassTint;
            float4 _ClipRect;

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(input.vertex);
                output.uv = input.uv;
                output.canvasPosition = input.vertex.xy;
                output.alpha = input.color.a;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = NavigatorCRTDeflect(input.uv, _Curvature);
                float2 p = input.uv * 2.0 - 1.0;
                float tube = NavigatorCRTGlassMask(uv);
                float row = uv.y * _ScanlineCount;
                // Soften the fine patterns as the camera angle or distance makes them subpixel.
                float rowDetail = 1.0 - smoothstep(0.28, 0.58, fwidth(row));
                float scan = 0.5 + 0.5 * cos(row * Tau);
                float shade = scan * scan * rowDetail * _ScanlineStrength;

                float edge = smoothstep(0.59, 1.28, length(p * float2(0.70, 0.84)));
                float2 corner = max(abs(p) - 0.91, 0.0);
                float cornerShade = smoothstep(0.06, 0.13, length(corner)) * 0.38;
                shade = lerp(0.34, saturate(shade + edge * _EdgeShade + cornerShade), tube);

                float column = uv.x * _ScanlineCount;
                float columnDetail = 1.0 - smoothstep(0.18, 0.48, fwidth(column));
                float3 phosphor = 0.5 + 0.5 * cos((column + float3(0.0, 0.3333, 0.6667)) * Tau);
                float glass = smoothstep(0.08, 1.0, p.y) * (1.0 - abs(p.x) * 0.45);
                half3 glow = phosphor * columnDetail * _PhosphorStrength * (1.0 - shade);
                glow += _GlassTint.rgb * glass * 0.022;

                float coverage = input.alpha;
                #ifdef UNITY_UI_CLIP_RECT
                coverage *= UnityGet2DClipping(input.canvasPosition, _ClipRect);
                #endif
                return half4(glow * tube, shade) * coverage;
            }
            ENDCG
        }
    }
}
